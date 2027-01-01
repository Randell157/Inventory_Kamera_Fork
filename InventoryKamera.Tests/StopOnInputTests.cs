using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.11.0 (mockup "stop-on-input"): the user's own key press, click, wheel or clear mouse move stops a
	// scan; the switch and lines for it; and the menus' tooltips in the theme's colours. No input is sent here.
	[TestClass]
	public sealed class StopOnInputTests
	{
		private const uint Start = 100000;
		private const uint Later = Start + 60000;
		private const int DoubleClick = 500, KeyB = 0x42, Enter = 0x0D;

		private static InputRules Rules(params int[] held) => new InputRules(Start, DoubleClick, held);

		#region The rules

		[TestMethod]
		public void TheScansOwnInputNeverStopsIt()
		{
			var rules = Rules();
			Assert.AreEqual(UserInput.None, rules.Key(KeyB, down: true, injected: true));
			Assert.AreEqual(UserInput.None, rules.Click(injected: true, time: Later));
			Assert.AreEqual(UserInput.None, rules.Wheel(injected: true));
			Assert.AreEqual(UserInput.None, rules.Move(900, 500, injected: true, time: Later));
			Assert.AreEqual(UserInput.None, rules.Move(5, 0, injected: false, time: Later + 1), "the scan's jump isn't added to a nudge");
		}

		[TestMethod]
		public void TheUsersKeyClickAndWheelStopIt()
		{
			Assert.AreEqual(UserInput.Key, Rules().Key(KeyB, down: true, injected: false));
			Assert.AreEqual(UserInput.Key, Rules().Key(KeyB, down: true, injected: false), "keys count at once, with no wait at the start");
			Assert.AreEqual(UserInput.None, Rules().Key(KeyB, down: false, injected: false), "letting go isn't a press");
			Assert.AreEqual(UserInput.None, Rules().Key(Enter, down: true, injected: false), "Enter has its own hotkey and message");
			Assert.AreEqual(UserInput.Click, Rules().Click(injected: false, time: Later));
			Assert.AreEqual(UserInput.Wheel, Rules().Wheel(injected: false));
		}

		[TestMethod]
		public void AKeyHeldSinceTheStartCountsOnlyAfterItWasLetGo()
		{
			var rules = Rules(KeyB);
			for (int i = 0; i < 20; i++) Assert.AreEqual(UserInput.None, rules.Key(KeyB, down: true, injected: false), "it repeats while held");
			Assert.AreEqual(UserInput.None, rules.Key(KeyB, down: false, injected: false));
			Assert.AreEqual(UserInput.Key, rules.Key(KeyB, down: true, injected: false), "pressed again");
			Assert.AreEqual(UserInput.Key, Rules(KeyB).Key(0x43, down: true, injected: false), "another key");
		}

		[TestMethod]
		public void ADoubleClickOnScanGenshinDoesntStopIt()
		{
			Assert.AreEqual(UserInput.None, Rules().Click(injected: false, time: Start + DoubleClick - 1));
			Assert.AreEqual(UserInput.Click, Rules().Click(injected: false, time: Start + DoubleClick));
		}

		[TestMethod]
		public void ANudgeDoesntStopItAndAClearMoveDoes()
		{
			var rules = Rules();
			Assert.AreEqual(UserInput.None, rules.Move(InputRules.MovePixels - 1, 0, false, Later), "a nudge");
			Assert.AreEqual(UserInput.Move, rules.Move(1, 0, false, Later + 10), "moves add up");
			Assert.AreEqual(UserInput.None, Rules().Move(50, 0, false, Later), "a bigger bump (40 stopped the scan until the playtest)");
			Assert.AreEqual(UserInput.Move, Rules().Move(-45, 45, false, Later), "any direction");

			rules = Rules();
			for (uint i = 0; i < 200; i++)
				Assert.AreEqual(UserInput.None, rules.Move(i % 2 == 0 ? 6 : -6, 0, false, Later + i * 8), "shaking on the spot");

			rules = Rules();
			for (uint i = 0; i < 50; i++)
				Assert.AreEqual(UserInput.None, rules.Move(InputRules.MovePixels - 1, 0, false, Later + i * InputRules.MoveWindowMs), "nudges far apart don't add up");
		}

		[TestMethod]
		public void MovementCountsOnlyAfterTheShortWait()
		{
			var rules = Rules();
			Assert.AreEqual(UserInput.None, rules.Move(800, 600, false, Start + InputRules.MoveGraceMs - 1), "the hand leaving the Scan button");
			Assert.AreEqual(UserInput.None, rules.Move(1, 0, false, Start + InputRules.MoveGraceMs), "and it isn't added up later");
			Assert.AreEqual(UserInput.Move, rules.Move(InputRules.MovePixels, 0, false, Start + InputRules.MoveGraceMs + 1));
		}

		[TestMethod]
		public void AStopWhileTheWindowClosesIsCaughtWhicheverErrorWindowsGives()
		{
			Assert.IsTrue(ScanSession.WindowIsClosing(new InvalidOperationException()), "no window handle any more");
			Assert.IsTrue(ScanSession.WindowIsClosing(new ObjectDisposedException("label")));
			Assert.IsTrue(ScanSession.WindowIsClosing(new System.ComponentModel.InvalidAsynchronousStateException()), "its thread has ended");
			Assert.IsFalse(ScanSession.WindowIsClosing(new ArgumentException()), "a real mistake still shows");
		}

		[TestMethod]
		public void WindowsClockWrappingAroundChangesNothing()
		{
			uint start = uint.MaxValue - 100;
			var rules = new InputRules(start, DoubleClick, new int[0]);
			Assert.AreEqual(UserInput.None, rules.Move(800, 0, false, unchecked(start + 500)), "still in the wait");
			Assert.AreEqual(UserInput.None, rules.Click(false, unchecked(start + 200)));
			Assert.AreEqual(UserInput.Move, rules.Move(800, 0, false, unchecked(start + 3000)));
			Assert.AreEqual(UserInput.Click, rules.Click(false, unchecked(start + 3000)));
		}

		[TestMethod]
		public void AScanMoveInTheSameMomentIsntTakenForTheUsers()
		{
			var before = new Point(100, 100);
			var after = new Point(1500, 800);
			Assert.AreEqual(new Size(3, 2), InputRules.Moved(new Point(103, 102), before, null));
			Assert.AreEqual(new Size(3, 2), InputRules.Moved(new Point(103, 102), after, before), "reported before the scan's move, looked at after it");
			Assert.AreEqual(new Size(3, 2), InputRules.Moved(new Point(1503, 802), after, before), "reported after it");
			Assert.AreEqual(new Size(60, 0), InputRules.Moved(new Point(1560, 800), after, before), "a real move is still a real move");
		}

		#endregion

		#region The watcher and the stop

		private static FieldInfo Session(string name) => typeof(ScanSession).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);

		// Really sets the two hooks for a moment (any input meanwhile only reaches the callback here), then takes them away.
		[TestMethod]
		public void TheWatcherStartsAndEndsWithItsThread()
		{
			var watcher = InputWatcher.Start(unchecked((uint)Environment.TickCount), _ => { });
			Assert.IsNotNull(watcher, "Windows accepted both hooks");
			try { Assert.IsTrue(watcher.Thread.IsAlive); }
			finally { watcher.Dispose(); }
			Assert.IsTrue(watcher.Thread.Join(5000), "the hooks' thread ended");
			watcher.Dispose();   // twice is fine
		}

		// A stand-in for the scan thread; no scan runs.
		private static bool StopsAScan(UserInput input, bool saving, out UserInput stoppedBy)
		{
			var fields = new[] { "scannerThread", "scanEnding", "stopRequested", "stoppedBy" }.Select(Session).ToArray();
			var was = fields.Select(f => f.GetValue(null)).ToArray();
			var guardWas = ForegroundGuard.LastStop;
			bool aborted = false;
			var end = new ManualResetEvent(false);
			var started = new ManualResetEvent(false);
			var scan = new Thread(() =>
			{
				try { started.Set(); end.WaitOne(); }
				catch (ThreadAbortException) { aborted = true; Thread.ResetAbort(); }
			}) { IsBackground = true };
			try
			{
				ForegroundGuard.LastStop = null;
				scan.Start();
				started.WaitOne();
				fields[0].SetValue(null, scan);
				fields[1].SetValue(null, saving);
				fields[2].SetValue(null, false);
				fields[3].SetValue(null, UserInput.None);
				var stop = typeof(ScanSession).GetMethod("Stop", BindingFlags.Static | BindingFlags.NonPublic);
				stop.Invoke(null, new object[] { input });
				stop.Invoke(null, new object[] { UserInput.None });   // Enter right after: the first one's reason stays
				if (saving) { Thread.Sleep(100); end.Set(); }
				Assert.IsTrue(scan.Join(5000));
				stoppedBy = (UserInput)fields[3].GetValue(null);
				return aborted;
			}
			finally
			{
				end.Set();
				for (int i = 0; i < fields.Length; i++) fields[i].SetValue(null, was[i]);
				ForegroundGuard.LastStop = guardWas;
			}
		}

		[TestMethod]
		public void InputStopsTheScanLikeEnterAndNotOnceItSaves()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
				Assert.IsTrue(StopsAScan(UserInput.Move, saving: false, out var by));
				Assert.AreEqual(UserInput.Move, by);
				Assert.IsTrue(StopsAScan(UserInput.None, saving: false, out by), "Enter");
				Assert.AreEqual(UserInput.None, by);
				Assert.IsFalse(StopsAScan(UserInput.Key, saving: true, out _), "saving: nothing is cut off");
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		[TestMethod]
		public void TheMessageAndStatusSayWhy()
		{
			string end = " Nothing was saved." + Environment.NewLine + Environment.NewLine + "To change this, see Options.";
			foreach (var (input, did) in new[] { (UserInput.Key, "you pressed a key"), (UserInput.Click, "you clicked the mouse"), (UserInput.Wheel, "you scrolled the wheel"), (UserInput.Move, "you moved the mouse") })
			{
				Assert.AreEqual($"The scan stopped because {did}.{end}", StopText.Message(input));
				Assert.AreEqual("Stopped: " + did, StopText.Status(input));
			}
			Assert.AreEqual("You stopped the scan with Enter. Nothing was saved.", StopText.Message(UserInput.None), "Enter's message is unchanged");
			Assert.AreEqual("Scan stopped", StopText.Status(UserInput.None));
		}

		#endregion

		#region The windows

		private static void Isolated(Action<Properties.Settings, SimpleForm, AdvancedForm, MainForm> test)
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			Theme.WindowsIsDark = () => false;
			try
			{
				AppStartup.PrepareSettings();
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					foreach (var form in new Form[] { simple, advanced, classic }) SimpleLookTests.Bind(form);
					test(Properties.Settings.Default, simple, advanced, classic);
				}
			}
			finally
			{
				Session("running").SetValue(null, false);
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		private static MenuStrip Bar(Form form) => form.MainMenuStrip ?? form.Controls.OfType<MenuStrip>().First();
		private static ToolStripMenuItem Options(Form form) => Bar(form).Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Options");
		private static Label ClassicHint(MainForm form) => (Label)form.Controls["ScannerCancelInstructions_Label"];
		private static void Open(ToolStripMenuItem menu) =>
			typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[] { EventArgs.Empty });

		[TestMethod]
		public void TheSwitchIsLastInOptionsAndOneSettingInEveryLook()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				Assert.IsTrue(s.StopOnInput, "on by default");
				var looks = new (Form Form, ToolStripMenuItem Item)[] { (simple, simple.StopItem), (advanced, advanced.StopItem), (classic, classic.StopItem) };
				foreach (var (form, item) in looks)
				{
					string look = form.GetType().Name;
					Assert.AreSame(item, Options(form).DropDownItems.Cast<ToolStripItem>().Last(), look);
					Assert.AreEqual("Keyboard or mouse stops the scan", item.Text);
					Assert.IsTrue(item.Checked, look);
					Assert.AreEqual("While a scan runs, press a key, click, scroll or move the mouse to stop it, the same as Enter. A tiny bump of the mouse doesn't count. When this is off, only Enter stops it.", item.AccessibleDescription, look);
					Assert.AreEqual(item.AccessibleDescription, item.ToolTipText.Replace("\n", " "), look);
				}

				void Expect(bool on)
				{
					foreach (var (form, item) in looks) Assert.AreEqual(on, item.Checked, form.GetType().Name);
					string line = on ? "Don't touch the keyboard or mouse during a scan" : "Press Enter in the game to stop a scan";
					Assert.AreEqual(line, simple.StopHint.Text);
					Assert.AreEqual(line, advanced.StopHint.Text);
					Assert.AreEqual(on ? "Hands off keys and mouse" : "Press 'ENTER' to cancel", ClassicHint(classic).Text);
				}

				Expect(true);
				bool now = true;
				foreach (var (_, item) in looks)
				{
					item.PerformClick();
					now = !now;
					Assert.AreEqual(now, s.StopOnInput);
					Expect(now);
				}

				Session("running").SetValue(null, true);
				foreach (var (form, item) in looks)
				{
					Open(Options(form));
					Assert.IsFalse(item.Enabled, form.GetType().Name + ": greyed during a scan");
				}
				Session("running").SetValue(null, false);
				foreach (var (form, item) in looks)
				{
					Open(Options(form));
					Assert.IsTrue(item.Enabled, form.GetType().Name + ": back after it");
				}
			});
		}

		[TestMethod]
		public void TheLineAndTheStatusFitEveryLookThemeAndZoom()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				foreach (ThemeChoice theme in Enum.GetValues(typeof(ThemeChoice)))
				{
					Theme.Set(theme);
					foreach (int zoom in new[] { 100, 125, 150, 175, 200, 300 })
						foreach (bool on in new[] { true, false })
						{
							s.StopOnInput = on;
							foreach (var (form, line, status) in new (Form, Label, Label)[] { (simple, simple.StopHint, simple.Status), (advanced, advanced.StopHint, advanced.Status) })
							{
								Zoom.Set(form, zoom);
								string at = $"{form.GetType().Name} {theme} {zoom} %";
								int need = TextRenderer.MeasureText(line.Text, line.Font).Width;
								Assert.IsTrue(need <= line.Width, $"{at}: \"{line.Text}\" needs {need} px of {line.Width}");
								string longest = StopText.Status(UserInput.Wheel);
								need = TextRenderer.MeasureText(longest, status.Font).Width;
								Assert.IsTrue(need <= status.Width, $"{at}: \"{longest}\" needs {need} px of {status.Width}");
							}
							Zoom.Set(classic, zoom);
							UserInterface.StatusZoom = zoom / 100f;
							classic.BecameShown();   // points the status at Classic's label
							UserInterface.SetProgramStatus(StopText.Status(UserInput.Wheel), ok: false);
							var state = classic.Controls["ProgramStatus_Label"];
							var size = TextRenderer.MeasureText(state.Text, state.Font);
							Assert.IsTrue(state.Left + size.Width <= classic.Controls["ScannerOutput_Panel"].Left, $"Classic {theme} {zoom} %: the status {size} at {state.Location} runs under the panel");
							Assert.IsTrue(state.Top + size.Height <= classic.Controls["StartScan_Button"].Top, $"Classic {theme} {zoom} %: the status {size} at {state.Location} covers the Scan button at {classic.Controls["StartScan_Button"].Top}");
							var hint = ClassicHint(classic);
							int panel = classic.Controls["ScannerOutput_Panel"].Left;
							Assert.IsTrue(hint.Left + TextRenderer.MeasureText(hint.Text, hint.Font).Width <= panel, $"Classic {theme} {zoom} %: \"{hint.Text}\" {hint.Bounds} runs under the panel at {panel}");
						}
				}
			});
		}

		[TestMethod]
		public void EveryMenuTooltipFollowsTheThemeAndClassicOnlyGachaSavior()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				System.Collections.Generic.IEnumerable<ToolStrip> Menus(ToolStrip strip) =>
					new[] { strip }.Concat(strip.Items.OfType<ToolStripDropDownItem>().Where(i => i.HasDropDownItems).SelectMany(i => Menus(i.DropDown)));

				foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark, ThemeChoice.GachaSaviorLight, ThemeChoice.GachaSaviorDark, ThemeChoice.Light })
				{
					Theme.Set(theme);
					foreach (var form in new Form[] { simple, advanced, classic })
					{
						var p = Theme.CurrentPalette;
						if (form == classic && p != null && !p.IsGachaSavior) p = null;
						var menus = Menus(Bar(form)).ToList();
						Assert.IsTrue(menus.Count >= 5, "the bar, File, View with Zoom and Theme, Options…");
						foreach (var menu in menus)
						{
							string at = $"{form.GetType().Name} {theme}: {(menu as ToolStripDropDown)?.OwnerItem?.Text ?? "menu bar"}";
							var tip = Theme.MenuTip(menu);
							Assert.IsNotNull(tip, at);
							Assert.AreEqual(p != null, tip.OwnerDraw, at);
							Assert.AreEqual((p?.MenuDrop ?? SystemColors.Info).ToArgb(), tip.BackColor.ToArgb(), at);
							Assert.AreEqual((p?.Text ?? SystemColors.InfoText).ToArgb(), tip.ForeColor.ToArgb(), at);
							Assert.AreEqual(p?.IsDarkWindow != true, tip.UseFading, at + ": a fade would flash white on dark");
						}
						Assert.AreEqual(20000, Theme.MenuTip(Options(form).DropDown).AutoPopDelay, "the switch's four lines");
					}
					Assert.AreEqual(20000, Theme.MenuTip(classic.Presets.DropDown).AutoPopDelay, "Preset pop-ups stay 20 seconds");
				}

				// A window made while the theme is already dark, as when the app starts in it.
				Theme.Set(ThemeChoice.GachaSaviorDark);
				using (var fresh = new MainForm())
				{
					SimpleLookTests.Bind(fresh);
					var tip = Theme.MenuTip(fresh.Presets.DropDown);
					Assert.IsTrue(tip.OwnerDraw && !tip.UseFading, "started in Gacha Savior dark");
				}
			});
		}

		#endregion
	}
}
