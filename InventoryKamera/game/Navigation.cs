using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using WindowsInput;
using WindowsInput.Native;

namespace InventoryKamera
{
    public static class Navigation
	{
		private static NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		// 1.9.0: every key, click and scroll a scan sends goes through here and is checked by Guard first.
		internal static readonly GuardedInput sim = new GuardedInput(() => Guard, new LiveInput());

		// Armed by Initialize for the scan's game window; Off between scans.
		internal static volatile ForegroundGuard Guard = ForegroundGuard.Off;
		private static RECT WindowSize;
		private static RECT WindowPosition;
		private static Size AspectRatio;
		public static bool IsNormal { get; private set; }

        private static double delay = 1;
        // Auto scan speed: no fixed wait after clicking a weapon or artifact; the card check waits instead.
        public static bool AutoItemWait { get; set; }

		public static VirtualKeyCode escapeKey = VirtualKeyCode.ESCAPE;
		public static VirtualKeyCode characterKey = VirtualKeyCode.VK_C;
		public static VirtualKeyCode inventoryKey = VirtualKeyCode.VK_B;
		public static VirtualKeyCode slotOneKey = VirtualKeyCode.VK_1;

		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool GetClientRect(IntPtr hWnd, ref RECT Rect);

		[DllImport("user32.dll", SetLastError = true)]
		private static extern bool ClientToScreen(IntPtr hWnd, ref RECT Rect);

		public static void Initialize()
		{
			var executables = Properties.Settings.Default.Executables;
			foreach (var processName in executables)
			{
				Logger.Debug("Checking for {0}.exe", processName);
				if (InitializeProcess(processName, out IntPtr handle))
				{
					// Get area and position
					ClientToScreen(handle, ref WindowPosition);
					GetClientRect(handle, ref WindowSize);
					
					try
					{
						AspectRatio = GetAspectRatio();
					}
					catch (DivideByZeroException)
					{
						throw new NotImplementedException("Genshin window could not be focused. Please make sure the game is visible.");
					}
					catch (Exception)
					{
						throw;
					}

					Guard = ForegroundGuard.For(handle);
					Logger.Debug("Found {0}.exe", processName);
					Logger.Debug("Window location ({0}x{1}): x={2}, y={3}", WindowSize.Width, WindowSize.Height, WindowPosition.Left, WindowPosition.Top);
					return;
				}
				Logger.Debug("Could not find {0}.exe", processName);
			}

			throw new NullReferenceException("Cannot find Genshin Impact process");
		}

		public static void Reset()
		{
			WindowSize = new RECT();
			WindowPosition = new RECT();
			AspectRatio = new Size();
			Guard = ForegroundGuard.Off;
		}

		#region Window Capturing

		public static Bitmap CaptureWindow(PixelFormat format = PixelFormat.Format24bppRgb)
		{
			Bitmap bmp = new Bitmap(GetWidth(), GetHeight(), format);
			using (Graphics gfxBmp = Graphics.FromImage(bmp))
			{
				gfxBmp.CopyFromScreen(GetPosition().Left, GetPosition().Top, 0, 0, bmp.Size);

				var uidRegion = new RECT(
					Left: (int)( 1070 / 1280.0 * bmp.Width ),
					Top: (int)( 695 / 720.0 * bmp.Height ),
					Right: bmp.Width,
					Bottom: bmp.Height);
				gfxBmp.FillRectangle(new SolidBrush(Color.Black), uidRegion);
			}
			return bmp;
		}

		public static Bitmap CaptureRegion(RECT region, PixelFormat format = PixelFormat.Format24bppRgb)
		{
			Bitmap bmp = new Bitmap(region.Width, region.Height, format);
			using (Graphics gfxBmp = Graphics.FromImage(bmp))
			{
				gfxBmp.CopyFromScreen(GetPosition().Left + region.Left, GetPosition().Top + region.Top, 0, 0, bmp.Size);
			}
			return bmp;
		}

		public static Bitmap CaptureRegion(int x, int y, int width, int height, PixelFormat format = PixelFormat.Format24bppRgb)
		{
			return CaptureRegion(new Rectangle(x, y, width, height), format);
		}

		#endregion Window Capturing

		#region Image Displaying

		public static void DisplayBitmap(Bitmap bm, string text = "Image")
		{
			Form form = new Form();
			
			int padding = 5;

			form.StartPosition = FormStartPosition.Manual;
			form.Location = Screen.PrimaryScreen.WorkingArea.Location;
			form.Size = new Size(bm.Width + 5*padding, bm.Height + 10*padding);
			form.Text = text;
			form.BackColor = Color.Black;

			PictureBox pb = new PictureBox
			{
				Dock = DockStyle.Fill,
				Image = bm,
				Padding = new Padding(5),
				//Size = new Size(bm.Width + 2*padding, bm.Height + 2*padding),
			};

			form.Controls.Add(pb);
			Application.Run(form);
			
		}

		#endregion Image Displaying

		#region Game Menu Navigation

		public static void SelectWeaponInventory()
		{
			int buttonX = (int)(385 / 1280.0 * GetWidth());
			int buttonY = (int)(35  / 720.0 * GetHeight());
			SetCursor(buttonX, buttonY);
			Click();
			SystemWait(Speed.UI);
		}

		public static void SelectArtifactInventory()
		{
			int buttonX = (int)(448 / 1280.0 * GetWidth());
			int buttonY = (int)(31 / 720.0 * GetHeight());
			SetCursor(buttonX, buttonY);
			Click();
			SystemWait(Speed.UI);
		}

		public static void SelectCharacterDevelopmentInventory()
		{
			int buttonX = (int)(512 / 1280.0 * GetWidth());
			int buttonY = (int)(40  / 720.0 * GetHeight());
			SetCursor(buttonX, buttonY);
			Click();
			SystemWait(Speed.UI);
		}

		public static void SelectMaterialInventory()
		{
			int buttonX = (int)(636 / 1280.0 * GetWidth());
			int buttonY = (int)(30  / 720.0 * GetHeight());
			SetCursor(buttonX, buttonY);
			Click();
			SystemWait(Speed.UI);
		}

		#region Inventory tab check

		// A tab click can be lost while the inventory is still opening, which left the game on
		// its last-used tab and made the scanner scan the wrong items. Each tab shows its name at
		// the top left ("Weapons", "Artifacts", "Character Development Items", "Materials"), so
		// after clicking, read that name and retry until it is the expected tab.

		private const int TabAttempts = 5;

		// One distinctive word per tab name, matched against each word OCR reads from the header.
		private static readonly Dictionary<InventoryPage, string> TabNames = new Dictionary<InventoryPage, string>
		{
			{ InventoryPage.Weapons, "weapons" },
			{ InventoryPage.Artifacts, "artifacts" },
			{ InventoryPage.CharacterDevelopmentItems, "development" },
			{ InventoryPage.Materials, "materials" },
		};

		/// <summary>
		/// Opens the inventory on the given tab and confirms the tab by its name.
		/// Returns false (after saving a screenshot to the logging folder) if the tab never appears.
		/// </summary>
		public static bool OpenInventoryTab(InventoryPage page)
		{
			InventoryScreen();
			bool retried = false;
			// Retry waits are fixed real time (1 s, 2 s, ...) so they don't shrink at the Fast delay setting.
			var beforeRetry = BeforeRetry(page, attempt => Wait(attempt * 1000), ReopenInventory,
				status => { retried = true; UserInterface.SetProgramStatus(status, UserInterface.PreparingColor); });
			bool confirmed = SelectInventoryTab(page, () => ClickInventoryTab(page), ReadInventoryHeader, beforeRetry, inventoryShowing: InventoryShowingNow);
			if (retried) UserInterface.SetProgramStatus("Scanning");
			if (!confirmed)
			{
				try
				{
					Directory.CreateDirectory("./logging");
					using (var window = CaptureWindow())
						window.Save($"./logging/tab-check-failed-{page}.png");
				}
				catch (Exception ex) { Logger.Warn(ex, "Could not save the tab check screenshot"); }
			}
			return confirmed;
		}

		// 1.9.5 (live scan 16 Dec 2026): started in the open world, the scan thought the menu was showing, so Esc
		// opened the menu and B did nothing; five clicks on a tab that wasn't there followed, with "Scanning" on
		// screen. After this many failed tries the inventory is opened again from the Paimon menu.
		internal const int ReopenAfterTry = 2;

		// Short, because the status line has two lines of 148 px at 11 pt (UserInterface.FitStatus).
		internal static string TabTitle(InventoryPage page)
		{
			switch (page)
			{
				case InventoryPage.Weapons: return "Weapons";
				case InventoryPage.Artifacts: return "Artifacts";
				case InventoryPage.CharacterDevelopmentItems: return "Development Items";
				case InventoryPage.Materials: return "Materials";
				default: return page.ToString();
			}
		}

		/// <summary>Shown while the tab is retried, so the retries don't look like the app is stuck.</summary>
		internal static string RetryStatus(InventoryPage page, int nextTry, int attempts = TabAttempts) =>
			$"Finding {TabTitle(page)} tab, try {nextTry} of {attempts}…";

		/// <summary>
		/// What happens between two tries of <see cref="SelectInventoryTab"/>: say which try comes next, open the
		/// inventory again after <see cref="ReopenAfterTry"/> failed tries, then wait. Separated for testing.
		/// </summary>
		internal static Action<int> BeforeRetry(InventoryPage page, Action<int> wait, Action reopen, Action<string> setStatus, int attempts = TabAttempts)
		{
			return attempt =>
			{
				setStatus(RetryStatus(page, attempt + 1, attempts));
				if (attempt == ReopenAfterTry) reopen();
				wait(attempt);
			};
		}

		// From the inventory (wrong tab) or the open world, EnsurePaimonMenu ends on the menu; Esc then B opens
		// the inventory from there. The menu check was measured on 16:9 only, so other shapes just press Esc, B.
		private static void ReopenInventory()
		{
			Logger.Info("Opening the inventory again from the Paimon menu");
			if (GetAspectRatio() == new Size(16, 9))
				ArchiveWalker.EnsurePaimonMenu(ArchiveWalker.Live(), "Tab check", "tab-check-no-menu");
			InventoryScreen();
		}

		/// <summary>
		/// After a skipped tab: back to the Paimon menu, checked on 16:9 (from the inventory or the open world).
		/// Other screen shapes keep the old double Esc, since the menu check was measured on 16:9 only.
		/// </summary>
		internal static void BackToPaimonMenu()
		{
			if (GetAspectRatio() == new Size(16, 9))
				ArchiveWalker.EnsurePaimonMenu(ArchiveWalker.Live(), "Skipped tab", "tab-skipped-no-menu");
			else
				MainMenuScreen();
		}

		// 1.9.5 (live test 16 Dec 2026, wrong Inventory Key): every try clicked the tab button although the inventory
		// never opened, and in the open world a click is a normal attack. Every inventory tab shows the white Q and E
		// key hints at the same spots in its tab bar (measured on the Weapons, Artifacts, Character Development Items
		// and Materials tabs at 1920x1080); character screens show them elsewhere, the world and menus not at all.
		internal static readonly Rectangle[] InventoryKeyBoxes = { Rectangle.FromLTRB(494, 35, 526, 61), Rectangle.FromLTRB(1394, 35, 1426, 61) };

		// Light grey or white. The boxes measure 196+ (most 255) on the four tab screenshots, and just outside them
		// at most 41, so the bar sits far below white: a darker picture (game brightness, HDR) must not hide them.
		private static bool IsKeyBoxWhite(Color c)
		{
			int min = Math.Min(c.R, Math.Min(c.G, c.B)), max = Math.Max(c.R, Math.Max(c.G, c.B));
			return min >= 140 && max - min <= 40;
		}

		private static double WhiteShare(Bitmap screen, Rectangle r)
		{
			r.Intersect(new Rectangle(Point.Empty, screen.Size));
			if (r.Width <= 0 || r.Height <= 0) return 0;
			int white = 0;
			for (int y = r.Top; y < r.Bottom; y++)
				for (int x = r.Left; x < r.Right; x++)
					if (IsKeyBoxWhite(screen.GetPixel(x, y))) white++;
			return white / (double)(r.Width * r.Height);
		}

		/// <summary>
		/// True when the inventory is showing: both key boxes white inside and not just outside (so a white area or
		/// a key hint somewhere else doesn't count). Other screen shapes than 16:9 weren't measured: there it says
		/// true, and tabs are clicked as before.
		/// </summary>
		internal static bool InventoryShowing(Bitmap screen)
		{
			// Exactly 16:9, like GetAspectRatio (1366x768 isn't): elsewhere the boxes weren't measured.
			if (screen.Height == 0 || screen.Width * 9 != screen.Height * 16) return true;
			double s = screen.Height / 1080.0;
			int S(int v) => (int)Math.Round(v * s);
			foreach (var box in InventoryKeyBoxes)
			{
				var inside = Rectangle.FromLTRB(S(box.Left + 3), S(box.Top + 3), S(box.Right - 3), S(box.Bottom - 3));
				var left = Rectangle.FromLTRB(S(box.Left - 8), S(box.Top + 3), S(box.Left - 3), S(box.Bottom - 3));
				var right = Rectangle.FromLTRB(S(box.Right + 3), S(box.Top + 3), S(box.Right + 8), S(box.Bottom - 3));
				if (WhiteShare(screen, inside) < 0.55 || WhiteShare(screen, left) > 0.15 || WhiteShare(screen, right) > 0.15) return false;
			}
			return true;
		}

		private static bool InventoryShowingNow()
		{
			using (var window = CaptureWindow()) return InventoryShowing(window);
		}

		/// <summary>
		/// Click, read the tab name, and retry with growing waits. The tab is only clicked while the inventory is
		/// showing (<paramref name="inventoryShowing"/>; null: always). Separated from the game for testing.
		/// </summary>
		internal static bool SelectInventoryTab(InventoryPage page, Action clickTab, Func<string> readHeader, Action<int> waitBeforeRetry, int attempts = TabAttempts, Func<bool> inventoryShowing = null)
		{
			// A header that named an inventory tab on the last try proves the inventory is open, whatever the key-box
			// check says (a safety net, so the scan never stops clicking on a screen the check misjudges).
			bool headerNamedATab = false;
			for (int attempt = 1; attempt <= attempts; attempt++)
			{
				if (inventoryShowing == null || headerNamedATab || inventoryShowing()) clickTab();
				else Logger.Warn("Inventory tab check {0}/{1}: the inventory isn't showing, so no click (it could hit the game world)", attempt, attempts);
				string header = readHeader() ?? string.Empty;
				headerNamedATab = TabNames.Keys.Any(tab => HeaderShowsTab(header, tab));
				if (HeaderShowsTab(header, page))
				{
					Logger.Info("Inventory tab {0} confirmed (try {1})", page, attempt);
					return true;
				}
				Logger.Warn("Inventory tab check {0}/{1}: expected {2}, header reads \"{3}\"", attempt, attempts, page, Regex.Replace(header, @"\s+", " ").Trim());
				if (attempt < attempts) waitBeforeRetry(attempt);
			}
			Logger.Error("Could not switch to the {0} inventory tab after {1} tries", page, attempts);
			return false;
		}

		/// <summary>
		/// True when the header text names <paramref name="page"/> and no other tab.
		/// Allows OCR slips: 1 letter for short names, 2 for names of 9+ letters.
		/// </summary>
		internal static bool HeaderShowsTab(string header, InventoryPage page)
		{
			if (!TabNames.ContainsKey(page)) throw new ArgumentException($"No tab name known for {page}", nameof(page));

			// OCR often reads "l" as "1" and "o" as "0"; undo that so a word isn't split at the digit.
			string text = (header ?? string.Empty).ToLowerInvariant().Replace('1', 'l').Replace('0', 'o');
			var words = Regex.Matches(text, "[a-z]+").Cast<Match>().Select(m => m.Value).ToList();

			bool Names(string tabName) => words.Any(word =>
				EditDistance(word, tabName) <= (tabName.Length >= 9 ? 2 : 1));

			return Names(TabNames[page]) && TabNames.Where(t => t.Key != page).All(t => !Names(t.Value));
		}

		/// <summary>
		/// Number of single-letter insertions, deletions or substitutions between two words.
		/// Kept here, not borrowed from GenshinProcesor, because using that class first loads the
		/// lookup tables, which this check doesn't need.
		/// </summary>
		internal static int EditDistance(string a, string b)
		{
			var previous = new int[b.Length + 1];
			var current = new int[b.Length + 1];
			for (int j = 0; j <= b.Length; j++) previous[j] = j;
			for (int i = 1; i <= a.Length; i++)
			{
				current[0] = i;
				for (int j = 1; j <= b.Length; j++)
				{
					int substitute = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
					current[j] = Math.Min(substitute, Math.Min(previous[j] + 1, current[j - 1] + 1));
				}
				var swap = previous; previous = current; current = swap;
			}
			return previous[b.Length];
		}

		/// <summary>Where the tab name sits, on the same 1280x720 scale as the tab buttons. It can wrap to two lines.</summary>
		internal static RECT GetInventoryHeaderRegion(int width, int height)
		{
			return new RECT(
				Left:   (int)(85  / 1280.0 * width),
				Top:    (int)(12  / 720.0  * height),
				Right:  (int)(325 / 1280.0 * width),
				Bottom: (int)(55  / 720.0  * height));
		}

		internal static string ReadInventoryHeader()
		{
			using (var header = CaptureRegion(GetInventoryHeaderRegion(GetWidth(), GetHeight())))
				return ReadHeaderText(header);
		}

		/// <summary>OCR of the tab name: light text on a dark bar, so grayscale and invert first.</summary>
		internal static string ReadHeaderText(Bitmap header)
		{
			Bitmap n = GenshinProcesor.ConvertToGrayscale(header);
			try
			{
				GenshinProcesor.SetInvert(ref n);
				return GenshinProcesor.AnalyzeText(n, Tesseract.PageSegMode.SingleBlock);
			}
			finally { n.Dispose(); }
		}

		private static void ClickInventoryTab(InventoryPage page)
		{
			switch (page)
			{
				case InventoryPage.Weapons: SelectWeaponInventory(); break;
				case InventoryPage.Artifacts: SelectArtifactInventory(); break;
				case InventoryPage.CharacterDevelopmentItems: SelectCharacterDevelopmentInventory(); break;
				case InventoryPage.Materials: SelectMaterialInventory(); break;
				default: throw new ArgumentException($"No tab button known for {page}", nameof(page));
			}
		}

		#endregion Inventory tab check

		public static void SelectCharacterAttributes()
		{
			int xOffset = (int)(170 / 1280.0 * GetWidth());
			int yOffset = (int)(105 / 720.0 * GetHeight());

			if (GetAspectRatio() == new Size(8, 5))
			{
				yOffset = (int)( 105 / 800.0 * GetHeight() );
			}

			SetCursor(xOffset, yOffset);
			ScreenSettle.Run("open attributes", ScreenSettle.Area.Attributes, Click, BaseWait(Speed.CharacterUI), clickAgain: true);
		}

		/// <summary>
		/// Opens the constellation screen. Returns false on Auto when it did not open ("Constellation" is
		/// not the highlighted menu entry), so no nodes are clicked on the wrong screen and the scan is
		/// still on the character screen.
		/// </summary>
		public static bool SelectCharacterConstellation()
		{
			int xOffset = (int)(170 / 1280.0 * GetWidth());
			int yOffset = (int)(245 / 720.0 * GetHeight());

			if (GetAspectRatio() == new Size(8, 5))
			{
				yOffset = (int)( 245 / 800.0 * GetHeight() );
			}

			SetCursor(xOffset, yOffset);
			if (!AutoItemWait)
			{
				ScreenSettle.Run("open constellation", ScreenSettle.Area.ConstellationList, Click, BaseWait(Speed.CharacterUI));
				return true;
			}
			// Comparing with "before" was fooled twice (Clorinde's loading panel, snowflakes over Ganyu's
			// name bar, 2026-11-21), and the X button stays on the just-opened screen; the highlighted
			// menu entry is either "Constellation" or not.
			var menu = ScreenSettle.AreaRect(ScreenSettle.Area.CharacterMenu, new Size(GetWidth(), GetHeight()));
			bool Opened() { using (Bitmap b = CaptureRegion(menu)) return ScreenSettle.ConstellationTabSelected(b); }
			var clock = System.Diagnostics.Stopwatch.StartNew();
			return ScreenSettle.ClickUntil("open constellation", Click, Opened, (int)(BaseWait(Speed.CharacterUI) * GetDelay()),
				ms => Wait(ms), () => clock.ElapsedMilliseconds);
		}

		public static void SelectCharacterTalents()
		{
			int xOffset = (int)(135 / 1280.0 * GetWidth());
			int yOffset = (int)(290 / 720.0 * GetHeight());

			if (GetAspectRatio() == new Size(8, 5))
			{
				yOffset = (int)( 290 / 800.0 * GetHeight() );
			}

			SetCursor(xOffset, yOffset);
			ScreenSettle.Run("open talents", ScreenSettle.Area.TalentList, Click, BaseWait(Speed.CharacterUI), clickAgain: true);
		}

		public static void SelectNextCharacter()
		{
			int xOffset = (int)(1230 / 1280.0 * GetWidth());
			int yOffset = (int)(350 / 720.0 * GetHeight());

			if (GetAspectRatio() == new Size(8, 5))
			{
				yOffset = (int)( 400 / 800.0 * GetHeight() );
			}

			SetCursor(xOffset, yOffset);
			ScreenSettle.Run("next character", ScreenSettle.Area.Name, Click, BaseWait(Speed.SelectNextCharacter));
		}

		public static void CharacterScreen()
		{
			sim.Keyboard.KeyPress(escapeKey);
			SystemWait(Speed.UI);
			sim.Keyboard.KeyPress(slotOneKey);
			SystemWait(Speed.UI);
			sim.Keyboard.KeyPress(characterKey);
			SystemWait(Speed.UI);
		}

		public static void InventoryScreen()
		{
			sim.Keyboard.KeyPress(escapeKey);
			SystemWait(Speed.UI);
			sim.Keyboard.KeyPress(inventoryKey);
			SystemWait(Speed.UI);
		}

		public static void MainMenuScreen()
		{
			sim.Keyboard.KeyPress(escapeKey);
			SystemWait(Speed.UI);
			sim.Keyboard.KeyPress(escapeKey);
			SystemWait(Speed.UI);
		}

		#endregion Game Menu Navigation

		#region Window Size Accessing

		public static Size GetSize()
		{
			return WindowSize.Size;
		}

		public static Size GetAspectRatio()
		{
			if (!AspectRatio.IsEmpty) return AspectRatio;

			if (WindowSize.Width == 0) throw new DivideByZeroException("Genshin's window width cannot be 0");
			if (WindowSize.Height == 0) throw new DivideByZeroException("Genshin's window height cannot be 0");
			int x = WindowSize.Width/GCD(WindowSize.Width, WindowSize.Height);
			int y = WindowSize.Height/GCD(WindowSize.Width, WindowSize.Height);
			var size = new Size(x, y);
			
			IsNormal = size == new Size(16, 9);

			return size;
		}

		private static int GCD(int a, int b)
		{
			int r;
			while (b != 0)
			{
				r = a % b;
				a = b;
				b = r;
			}
			return a;
		}

		public static int GetWidth()
		{
			return WindowSize.Width;
		}

		public static int GetHeight()
		{
			return WindowSize.Height;
		}

		public static RECT GetPosition()
		{
			return WindowPosition;
		}

		#endregion Window Size Accessing

		#region Window Focusing

		[DllImport("user32.dll")]
		private static extern int SetForegroundWindow(IntPtr hwnd);

		[DllImport("user32.dll")]
		private static extern bool GetWindowPlacement(IntPtr hWnd, ref WindowPlacement lpwndpl);
		
		[DllImport("user32.dll")]
		private static extern bool SetWindowPlacement(IntPtr hWnd, ref WindowPlacement lpwndpl);
		
		private struct WindowPlacement
		{
			public int length;
			public int flags;
			public ShowWindowEnum showCmd;
			public Point ptMinPosition;
			public Point ptMaxPosition;
			public Rectangle rcNormalPosition;
		}
		
		private enum ShowWindowEnum
		{
			Hide = 0,
			ShowNormal = 1, ShowMinimized = 2, ShowMaximized = 3,
			Maximize = 3, ShowNormalNoActivate = 4, Show = 5,
			Minimize = 6, ShowMinNoActivate = 7, ShowNoActivate = 8,
			Restore = 9, ShowDefault = 10, ForceMinimized = 11
		};

		public static bool InitializeProcess(string processName, out IntPtr handle)
		{
			handle = IntPtr.Zero;
			// Get process
			using (Process genshin = Process.GetProcessesByName(processName).FirstOrDefault())
			{
				// check if the process is running
				if (genshin != null)
				{
					handle = genshin.MainWindowHandle;
					
					var windowPlacement = new WindowPlacement{length = Marshal.SizeOf(typeof(WindowPlacement))};
					GetWindowPlacement(handle, ref windowPlacement);

					// Check if minimized
					if (windowPlacement.showCmd == ShowWindowEnum.ShowMinimized)
					{
						windowPlacement.showCmd = ShowWindowEnum.ShowNormal;
						SetWindowPlacement(handle, ref windowPlacement);
					}

					// Bring game to front. 1.9.0: logged, since a refusal now stops the scan at its first input.
					Logger.Debug("Bring {0}.exe to front: {1}", processName, SetForegroundWindow(handle) != 0 ? "ok" : "refused by Windows");
					return true;
				}
			}
			return false;
		}

		#endregion Window Focusing

		#region Mouse

		[DllImport("user32.dll")]
		private static extern bool SetCursorPos(int X, int Y);

		public static bool SetCursor(int X, int Y)
        {
			if (!Guard.Allow("move the cursor")) return false;
			InputWatcher.BeforeOwnMove();
			return SetCursorPos(GetPosition().Left + X, GetPosition().Top + Y);
		}

		public static bool SetCursor(Point point)
		{
			return SetCursor(point.X, point.Y);
		}

		public static void Click()
		{
			if (SystemInformation.MouseButtonsSwapped)
				sim.Mouse.RightButtonClick();
			else
				sim.Mouse.LeftButtonClick();
		}

		public static void Click(int x, int y)
		{
			SetCursor(x, y);
			Click();
		}

		public static void Click(Point point)
		{
			Click(point.X, point.Y);
		}

		public static void Scroll(Direction direction, int scrolls, int delay = 1)
        {
			Action Scroll;
            switch (direction)
            {
                case Direction.UP:
					Scroll = () => sim.Mouse.VerticalScroll(1);
					break;
                case Direction.DOWN:
					Scroll = () => sim.Mouse.VerticalScroll(-1);
                    break;
                case Direction.LEFT:
					Scroll = () => sim.Mouse.HorizontalScroll(-1);
                    break;
                case Direction.RIGHT:
					Scroll = () => sim.Mouse.HorizontalScroll(1);
                    break;
                default:
                    return;
            }
            for (int i = 0; i < scrolls; i++)
            {
				Scroll();
				Wait(delay);
            }
        }

		public enum Direction
        {
			UP = 0,
			DOWN = 1,
			LEFT = 2,
			RIGHT = 3,
        }

        #endregion Mouse

        #region Delays

        public static void SystemWait(Speed speed = Speed.Normal)
		{
			Wait((int)(BaseWait(speed) * delay));
		}

		// Each wait before the Scanner Delay setting multiplies it (0.5 on Fast). The window shows
		// some of these next to the slider, so they come from here rather than a copy.
		internal static double BaseWait(Speed speed)
		{
			double value;
			switch (speed)
			{
				case Speed.Fastest:
					value = 10;
					break;

				case Speed.Faster:
					value = 75;
					break;

				case Speed.Fast:
					value = 100;
					break;

				case Speed.Normal:
					value = 500;
					break;

				case Speed.Slow:
					value = 750;
					break;

				case Speed.Slower:
					value = 1000;
					break;

				case Speed.Slowest:
					value = 2000;
					break;

				case Speed.CharacterUI:
					value = 2000;
					break;

				case Speed.ArtifactIgnore:
					value = 80;
					break;

				case Speed.UI:
					value = 2000;
					break;

				case Speed.SelectNextCharacter:
					value = 700;
					break;

				case Speed.InventoryScroll:
					value = 10;
					break;

				case Speed.SelectNextInventoryItem:
					value = 200;
					break;

				default:
					value = 1000;
					break;
			}
			return value;
		}

		public static void SystemWait(float ms)
        {
			Wait((int)(ms * delay));
        }

		public static void Wait(int ms = 1000)
		{
			Thread.Sleep(ms);
		}

		public static void SetDelay(double _delay)
		{
			delay = _delay;
		}

		public static double GetDelay()
		{
			return delay;
		}

        internal static void ClearArtifactFilters()
        {
            var x = (IsNormal ? 0.0875 : 0.0868) * GetWidth();
			var y = (IsNormal ? 0.9389 : 0.9444) * GetHeight();

			for (var i = 0; i < 2; ++i)
			{
				Click((int)x, (int)y);
				SystemWait(Speed.Normal);
			}
			sim.Keyboard.KeyPress(escapeKey);
			SystemWait(Speed.Fast);
        }

		internal static void ChangeArtifactSortObtained()
		{
            var x = 0.6437 * GetWidth();
            var y = (IsNormal ? 0.1278 : 0.1150) * GetHeight();

            Click((int)x, (int)y);

            SystemWait(Speed.Slow);
        }

        public enum Speed
		{
			Slowest,
			Slower,
			Slow,
			Normal,
			Fast,
			Faster,
			Fastest,
			UI,
			ArtifactIgnore,
			SelectNextCharacter,
			SelectNextInventoryItem,
			InventoryScroll,
			CharacterUI,
		}

		#endregion Delays
	}
}