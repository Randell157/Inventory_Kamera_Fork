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
		// 1.9.0 (see EnterStops): scanEnding is set when the scan has sent its last input and starts saving, or is
		// reporting an error; stopRequested when Enter (or 1.11.0: the watcher) has asked for the stop. Both are cleared in Start.
		private static volatile bool scanEnding;
		private static volatile bool stopRequested;
		// Held only for the decision: Enter's (stop or not) and the scan's switch to saving. Never while waiting.
		private static readonly object enterLock = new object();
		// 1.11.0: what the user did that stopped the scan; None is the Enter key. Set with stopRequested.
		private static volatile UserInput stoppedBy;
		// 1.11.0: watches for the user's own input while the scan reads the game; null when it isn't watching.
		private static InputWatcher watcher;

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

		// The scan is going ahead: nothing is left over from the last one, and the Help window doesn't cover the game (1.11.0).
		internal static void MarkStarted()
		{
			running = true;
			ForegroundGuard.LastStop = null;
			scanEnding = false;
			stopRequested = false;
			stoppedBy = UserInput.None;
			HelpWindow.CloseOpen();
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
			MarkStarted();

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
				$"\tScan speed:\t\t\t\t {ScanSpeeds.LogText(settings.ScanSpeed)}\n" +
				$"\tStop on input:\t\t\t {Properties.Settings.Default.StopOnInput}";

			Logger.Info("Scan settings: {0}", options);

			bool watch = Properties.Settings.Default.StopOnInput;
			uint started = unchecked((uint)Environment.TickCount);   // the click, which the watcher's short waits count from

			scannerThread = new Thread(() =>
			{
				try
				{
					// 1.11.0: from in here, so a stop always finds a running scan with its cleanup (finally) in place.
					// In a finally of its own: an abort waits for that, so the watcher can't be started and then lost.
					try { }
					finally { if (watch) watcher = InputWatcher.Start(started, UserTouched); }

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

					using (var screenshot = Navigation.CaptureWindow())
					{
						if (Navigation.GetSize() != screenshot.Size) throw new FormatException("Window size and screenshot size mismatch. Please make sure the game is not in a fullscreen mode.");
					}

					Data = new InventoryKamera();

					Logger.Info("Resolution: {0}x{1}", Navigation.GetSize().Width, Navigation.GetSize().Height);

					// Add navigation delay
					Navigation.SetDelay(ScanSpeeds.Factor(settings.ScanSpeed));
					Navigation.AutoItemWait = ScanSpeeds.IsAuto(settings.ScanSpeed);

					// The Data object of json object
					Data.GatherData();

					// 1.9.0: no more input from here on, only saving. Enter is ignored from now, so it can't cut a file
					// off halfway or report "Nothing was saved" after files were written.
					bool saving;
					lock (enterLock)
					{
						saving = !stopRequested;
						if (saving) scanEnding = true;
					}
					// Enter got in first: its stop is on the way, so wait for it here rather than start writing files.
					if (!saving) Thread.Sleep(Timeout.Infinite);
					StopWatching();
					Logger.Info("Scan input done; saving (Enter no longer stops the scan)");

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
						MissingObtainDates = Data.MissingObtainDates,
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
					scanEnding = true;
					// Workers can get stuck if the thread is aborted or an exception is raised
					Data?.StopImageProcessorWorkers();
					// 1.9.0: stopped by the foreground check rather than the Enter key.
					string stoppedAt = ForegroundGuard.LastStop;
					if (stoppedAt == null)
					{
						// The Enter key. 1.9.0: also a popup, like the stop above (easy to miss on the status line alone).
						// Enter is ignored once saving starts (scanEnding), so nothing has been written here.
						// 1.11.0: or another key or the mouse, which says so.
						var by = stoppedBy;
						UserInterface.SetProgramStatus(StopText.Status(by), ok: false);
						window.ScanEnded("Scan stopped", StopText.Message(by), MessageBoxIcon.Information);
					}
					else
					{
						string message = ForegroundGuard.Message(ForegroundGuard.Section, stoppedAt);
						UserInterface.AddError(message);
						UserInterface.SetProgramStatus(ForegroundGuard.StoppedStatus, ok: false);
						window.ScanEnded("Scan stopped", message, MessageBoxIcon.Warning);
					}
				}
				catch (NotImplementedException ex)
				{
					scanEnding = true;
					UserInterface.AddError(ex.ToString());
				}
				catch (Exception ex)
				{
					scanEnding = true;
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
					scanEnding = true;
					StopWatching();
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

		private static void StopWatching() => Interlocked.Exchange(ref watcher, null)?.Dispose();

		// 1.9.0: what a scan stopped with the Enter key says (status line and popup).
		internal const string EnterStoppedStatus = "Scan stopped";
		internal const string EnterStoppedMessage = "You stopped the scan with Enter. Nothing was saved.";

		// Whether Enter (or 1.11.0: other input) still stops the scan. Not after the foreground check stopped it (it's reporting why); not once
		// the scan is saving or reporting an error (nothing left to stop, and an abort could cut a file off halfway);
		// and only once (a double-tap or held key mustn't abort a scan that's already stopping).
		internal static bool EnterStops(bool guardStopped, bool scanEnding, bool stopRequested) => !guardStopped && !scanEnding && !stopRequested;

		private static void Hotkey_Pressed(object sender, HotkeyEventArgs e)
		{
			Logger.Info("Hotkey pressed");
			e.Handled = true;
			Stop(UserInput.None);
		}

		// 1.11.0: the user pressed another key or used the mouse. Called once at most per scan, on a thread-pool thread.
		private static void UserTouched(UserInput input)
		{
			Logger.Info("Input from the user: {0}", input);
			try { Stop(input); }
			catch (Exception ex) when (WindowIsClosing(ex)) { Logger.Warn(ex, "Couldn't show the stop: the window is closing"); }   // unhandled here, it would crash the app
		}

		// What Invoke throws once its window is gone: the second when the window's thread ended while it waited.
		internal static bool WindowIsClosing(Exception ex) => ex is InvalidOperationException || ex is System.ComponentModel.InvalidAsynchronousStateException;

		// Stops the scan for Enter (None) or other input, by the same rules.
		private static void Stop(UserInput by)
		{
			// Check if scanner is running
			var thread = scannerThread;
			if (thread != null && thread.IsAlive)
			{
				// 1.9.0: see EnterStops.
				lock (enterLock)
				{
					if (!EnterStops(ForegroundGuard.LastStop != null, scanEnding, stopRequested))
					{
						Logger.Info("{0} ignored: the scan is already stopping, saving or reporting an error", by == UserInput.None ? "Enter" : "Input");
						return;
					}
					stoppedBy = by;
					stopRequested = true;
				}

				// Stop navigating weapons/artifacts. 1.9.0: from another thread, since Abort can wait for the scan thread
				// to leave a catch or finally, and that may be waiting on this window (Invoke): the window would freeze.
				ThreadPool.QueueUserWorkItem(_ => thread.Abort());

				// The guard may have stopped it in the same moment; then its reason stays on the status line.
				if (ForegroundGuard.LastStop == null) UserInterface.SetProgramStatus(StopText.Status(by), ok: false);
				// No Navigation.Reset here (1.9.0): the abort lands a moment later, and until then the scan still needs the
				// window's size and the foreground check. The scan thread's finally resets it.
			}
		}

		internal static void RemoveHotkey()
		{
			HotkeyManager.Current.Remove("Stop");
		}
	}
}
