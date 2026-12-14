using NHotkey;
using NHotkey.WindowsForms;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace InventoryKamera
{
	// The window a scan was started from, whatever its look. Called from the scan thread, so each
	// method marshals to the window's own thread.
	internal interface IScanWindow
	{
		// The window's control to marshal onto (the form itself).
		Control Invoker { get; }

		// Flash the taskbar and show the end-of-scan summary (OK only): a stopped or failed scan.
		void ScanEnded(string title, string message, MessageBoxIcon icon);

		// Flash the taskbar and show the scan-complete window (1.9.0).
		void ScanCompleted(ScanReport report);

		// The scan thread has finished, however it ended: re-enable what a scan disables.
		void ScanStopped(bool hasData);
	}

	// Starting and stopping a scan, shared by every look. Moved out of MainForm for 1.7; the steps,
	// messages and log lines are unchanged.
	internal static class ScanSession
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		private static Thread scannerThread;
		private static volatile bool running;

		// The last scan's data (empty until a scan has run). The "Open Genshin Optimizer" button exports it.
		internal static InventoryKamera Data { get; private set; } = new InventoryKamera();

		internal static bool IsRunning => running;

		public static void UnexpectedError(string error)
		{
			if (scannerThread != null && scannerThread.IsAlive)
			{
				UserInterface.AddError(error);
			}
		}

		// Called on the window's thread (the Scan button).
		internal static void Start(string outputPath, IScanWindow window)
		{
			GC.Collect();

			if (AppStartup.Database.TablesMissing)
			{
				Logger.Warn("Scan not started: the lookup tables are missing");
				UserInterface.SetProgramStatus(FirstDownload.MissingStatus, ok: false);
				MessageBox.Show(FirstDownload.FailTextFor(DatabaseManager.RetryAfterUtc), FirstDownload.FailTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
				return;
			}

			// 1.8.0: the buttons are greyed then, but this also covers any other way in.
			if (!ScanSections.AnythingToScan(Properties.Settings.Default))
			{
				Logger.Info("Scan not started: nothing is ticked");
				UserInterface.SetProgramStatus("Nothing selected to scan", ok: false);
				return;
			}

			UserInterface.ResetAll();

			UserInterface.SetProgramStatus("Scanning");
			Logger.Info("Starting scan");

			if (string.IsNullOrWhiteSpace(outputPath))
			{
				UserInterface.AddError("Please set an output directory");
				return;
			}
			if (!(Directory.Exists(outputPath) || Directory.CreateDirectory(outputPath).Exists))
			{
				UserInterface.AddError($"{outputPath} is not a valid directory");
				return;
			}

			if (running)
			{
				Logger.Debug("Already running");
				return;
			}
			running = true;

			HotkeyManager.Current.AddOrReplace("Stop", Keys.Enter, Hotkey_Pressed);
			Logger.Info("Hotkey registered");
			var gameVersion = new DatabaseManager().LocalVersion.ToString(2);
			// 1.9.0: the scan works from a copy taken now, so ticks changed during the scan apply to the next one.
			// Released in the scan thread's finally (after Stop has shut the OCR workers down).
			var settings = ScanSettings.Freeze();
			var options =
				$"\n\tGame Version Data:\t\t\t {gameVersion}\n" +
				$"\tWeapons:\t\t\t\t {settings.ScanWeapons}\n" +
				$"\tArtifacts:\t\t\t\t {settings.ScanArtifacts}\n" +
				$"\tCharacters:\t\t\t\t {settings.ScanCharacters}\n" +
				$"\tObtain Dates:\t\t\t {settings.ReadObtainDates}\n" +
				$"\tCurrency:\t\t\t\t {settings.CountCurrency}\n" +
				$"\tDev Items:\t\t\t\t {settings.ScanCharDevItems}\n" +
				$"\tMaterials:\t\t\t\t {settings.ScanMaterials}\n" +
				$"\tMin Weapon Rarity:\t\t {settings.MinimumWeaponRarity}\n" +
				$"\tMin Weapon Level:\t\t {settings.MinimumWeaponLevel}\n" +
				$"\tEquip Weapons:\t\t\t {settings.EquipWeapons}\n" +
				$"\tMin Artifact Rarity:\t {settings.MinimumArtifactRarity}\n" +
				$"\tMin Artifact Level:\t\t {settings.MinimumArtifactLevel}\n" +
				$"\tEquip Artifacts:\t\t {settings.EquipArtifacts}\n" +
				$"\tScan speed:\t\t\t\t {ScanSpeeds.LogText(settings.ScanSpeed)}";

			Logger.Info("Scan settings: {0}", options);

			scannerThread = new Thread(() =>
			{
				try
				{
					// Get Screen Location and Size
					Navigation.Initialize();

					List<Size> sizes = new List<Size>
					{
						new Size(16,9),
						new Size(8,5),
					};

					if (!sizes.Contains(Navigation.GetAspectRatio()))
					{
						throw new NotImplementedException($"{Navigation.GetSize().Width}x{Navigation.GetSize().Height} is an unsupported resolution.");
					}

					if (Navigation.GetSize() != Navigation.CaptureWindow().Size) throw new FormatException("Window size and screenshot size mismatch. Please make sure the game is not in a fullscreen mode.");

					Data = new InventoryKamera();

					Logger.Info("Resolution: {0}x{1}", Navigation.GetSize().Width, Navigation.GetSize().Height);

					// Add navigation delay
					Navigation.SetDelay(ScanSpeeds.Factor(settings.ScanSpeed));
					Navigation.AutoItemWait = ScanSpeeds.IsAuto(settings.ScanSpeed);

					// The Data object of json object
					Data.GatherData();

					// Covert to GOOD
					GOOD good = new GOOD(Data, settings);
					Logger.Info("Data converted to GOOD");

					// Obtain dates read without the character scan go to a file of their own (1.8.0), and so do
					// dates the export can't carry because their characters weren't read (1.9.0). An empty GOOD
					// file isn't written next to it.
					string datesFile = null;
					ObtainDatesFile.Files(settings.ScanCharacters, settings.ReadObtainDates, Data.ObtainDates.Count, ObtainDatesFile.NotExported(Data.ObtainDates, good.Characters), good.IsEmpty, out bool writeDates, out bool writeGood);
					if (writeDates)
					{
						datesFile = ObtainDatesFile.Write(outputPath, Data.ObtainDates, DateTime.Now);
						Logger.Info("Exported obtain dates to {0}", datesFile);
					}

					// 1.9.0: primogems and fates go to a file of their own too.
					string currencyFile = null;
					bool writeCurrency = CurrencyFile.Needed(settings.CountCurrency, Data.Currency);
					// Nothing read: the pass (or the 16:9 check) has already said why in the error log.
					if (writeCurrency)
					{
						currencyFile = CurrencyFile.Write(outputPath, Data.Currency, DateTime.Now);
						Logger.Info("Exported primogems and fates to {0}", currencyFile);
					}
					writeGood = writeGood && CurrencyFile.GoodNeeded(good.IsEmpty, writeDates, writeCurrency);

					// Make Json File
					string outputFile = writeGood ? good.WriteToJSON(outputPath) : null;
					if (writeGood) Logger.Info("Exported data to {0}", outputFile);
					else Logger.Info("GOOD file skipped: nothing in it besides the obtain dates or currency");

					UserInterface.SetProgramStatus("Finished");
					// No "upload to Genshin Optimizer?" prompt after a scan. The
					// "Open Genshin Optimizer" button still does it on request.
					Logger.Info("Scan complete:{0}{1}", Environment.NewLine,
						good.CompletionSummary(outputFile, UserInterface.ErrorCount, datesFile, Data.ObtainDates.Count, currencyFile, Data.Currency));
					var report = new ScanReport
					{
						Exported = good.ExportedLine(datesFile != null, Data.ObtainDates.Count, currencyFile != null, Data.Currency, pullsInLine: false),
						Errors = UserInterface.ErrorCount,
						Currency = currencyFile != null ? Data.Currency : null,
						// 1.9.0: compared with the newest earlier export and currency file in the same folder.
						Since = SinceLastScan.For(outputFile, writeGood ? good : null, SinceLastScan.Whole.Of(settings), currencyFile, Data.Currency),
						// The headings' "this year" in the file names' own calendar (they're written in the current culture's).
						Now = SinceLastScan.NameDate(outputFile, SinceLastScan.Good) ?? SinceLastScan.NameDate(currencyFile, SinceLastScan.Currency) ?? DateTime.Now,
					};
					foreach (var file in new[] { outputFile, datesFile, currencyFile }) if (file != null) report.Files.Add(file);
					window.ScanCompleted(report);
				}
				catch (ThreadAbortException)
				{
					// Workers can get stuck if the thread is aborted or an exception is raised
					Data?.StopImageProcessorWorkers();
					UserInterface.SetProgramStatus("Scan stopped");
				}
				catch (NotImplementedException ex)
				{
					UserInterface.AddError(ex.ToString());
				}
				catch (Exception ex)
				{
					// Workers can get stuck if the thread is aborted or an exception is raised
					Data?.StopImageProcessorWorkers();
					while (ex.InnerException != null) ex = ex.InnerException;
					UserInterface.AddError(ex.ToString());
					UserInterface.SetProgramStatus("Scan aborted", ok: false);
					window.ScanEnded("Scan stopped",
						"The scan stopped because of an error:" + Environment.NewLine + ex.Message +
						Environment.NewLine + Environment.NewLine + "See the error log in the window for details.",
						MessageBoxIcon.Error);
				}
				finally
				{
					Navigation.Reset();
					ScanSettings.Release();
					// Need to invoke method from the UI's handle, not the worker thread
					window.Invoker.BeginInvoke((MethodInvoker)RemoveHotkey);
					Logger.Info("Hotkey removed");
					running = false;
					window.ScanStopped(Data.HasData);
				}
			})
			{
				IsBackground = true
			};
			scannerThread.Start();
		}

		private static void Hotkey_Pressed(object sender, HotkeyEventArgs e)
		{
			Logger.Info("Hotkey pressed");
			e.Handled = true;
			// Check if scanner is running
			if (scannerThread != null && scannerThread.IsAlive)
			{
				// Stop navigating weapons/artifacts
				scannerThread.Abort();

				UserInterface.SetProgramStatus("Scan Stopped");

				Navigation.Reset();
			}
		}

		internal static void RemoveHotkey()
		{
			HotkeyManager.Current.Remove("Stop");
		}
	}
}
