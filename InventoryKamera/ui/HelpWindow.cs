using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace InventoryKamera
{
	internal enum HelpTab { QuickStart, About }

	// 1.10.2 step 4d: the Help window's words (mockup "help-window", approved 2026-12-30).
	internal static class HelpText
	{
		internal const string QuickStartItem = "Quick Start Guide", AboutItem = "About / Credits";
		internal const string QuickStartTab = "Quick Start", AboutTab = "About";

		internal const string FirstScan = "Your first scan";
		internal const string GachaSavior = "Gacha Savior";
		// Step 5's text has a link in it: {0} is GachaSavior.
		internal static readonly (string Title, string Text)[] Steps =
		{
			("Set up Genshin.", "In the Paimon menu, open Settings. Set Game Language to English and Control Type to Keyboard, and use a 16:9 or 16:10 resolution (windowed is fine). Turn HDR off in Windows. If you changed the B, C or 1 keys, set them under Options in Advanced or Classic."),
			("Pick a preset.", "\u201cStandard scan\u201d is a good start, or tick the boxes yourself."),
			("Start the scan.", "In Genshin, open the Paimon menu (Esc). Then click Scan Genshin."),
			("Hands off.", "Don\u2019t touch the mouse or keyboard, or switch windows, until \u201cScan complete\u201d shows. By default, doing so stops the scan and nothing is saved."),
			("Use your results.", "Click Open Genshin Optimizer to copy your data and open the site. You can also upload your export files to {0}. Open folder in the Scan complete window shows where they are."),
		};
		internal const string WentWrong = "Scan went wrong? {0}", Report = "Report a problem";

		internal const string App = "Inventory Kamera";
		internal const string What = "Scans your characters, weapons, artifacts and materials from Genshin Impact and saves them to a file.";
		internal const string WhoHeading = "Who made it";
		internal static readonly (string Name, string Did)[] Who =
		{
			("Andrewthe13th", "the original Inventory Kamera"),
			("taiwenlee", "the fork this one started from (1.4.5)"),
			("dmitry-shishkin", "code adapted from their 1.4.11 release"),
			(ForkRepository.Owner, "this fork"),
		};
		internal const string Ai = "This fork\u2019s changes were written with Claude Code and Google Antigravity.";
		internal const string ThemesHeading = "Themes and fonts";
		internal const string Themes = "The Gacha Savior themes use the colors and style of Gacha Savior, another project of mine (Randell157). You can upload your scan files there to browse your account.";
		internal const string GachaSaviorSite = "Gacha Savior website", GachaSaviorCode = "Gacha Savior on GitHub";
		internal const string Fonts = "Gacha Savior theme fonts: Cinzel and Nunito Sans (SIL Open Font License 1.1).";
		internal const string LinksHeading = "Links and license";
		internal const string License = "MIT License. This is a fan-made tool, not affiliated with or endorsed by HoYoverse.";

		internal const string GachaSaviorUrl = "https://gacha-savior-updated.vercel.app/";
		internal const string GachaSaviorCodeUrl = "https://github.com/Randell157/gacha-savior-updated";

		internal static string VersionLine(string app, bool tablesMissing, Version data) =>
			$"Version {app} · {(tablesMissing || data == null ? "Game data missing" : "Game data: Genshin " + data.ToString(2))}";
	}

	// Help → Quick Start Guide and About / Credits: one window with two tabs, in every look. It isn't modal: it stays
	// open next to the app, and closes when a scan starts. Only one is ever open.
	// It's built for one look at one zoom; when either changes it's built again (Follow), so it needs no rescaling.
	internal sealed class HelpWindow : Form
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
		private const int Width_ = 460, Edge = 18, StepIndent = 34;

		// The open window, or null.
		internal static HelpWindow Current { get; private set; }

		// Opens a page in the browser. Tests replace it.
		internal static Action<string> OpenPage = url =>
		{
			try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
			catch (Exception ex) { Logger.Warn(ex, "Couldn't open {0}", url); }
		};

		private readonly Rectangle? fixedArea;
		private readonly Form app;
		private readonly float scale;   // the zoom and Windows' own scaling; the fonts are in points, so Windows scales those
		private readonly float zoom;
		private bool quiet;

		internal readonly HelpTabButton QuickStart, About;
		internal readonly Button Close_ = new Button();
		internal readonly Panel Content = new Panel { AutoScroll = true, BackColor = Color.White };
		private readonly Panel tabs = new Panel { BackColor = Color.White };
		private readonly Panel footer = new Panel { BackColor = Color.FromArgb(240, 240, 240) };
		private readonly Page quickStartPage = new Page(), aboutPage = new Page();
		private readonly Label versionLine;
		private readonly List<Font> fonts = new List<Font>();
		private readonly Font bold, big, heading;

		internal HelpTab Tab { get; private set; }
		internal Panel ShownPage => Tab == HelpTab.About ? aboutPage : quickStartPage;
		internal string VersionShown => versionLine.Text;

		// area: the screen's work area it must fit in; left out, the one the app is on.
		internal HelpWindow(Form app, HelpTab tab, Look look, int zoomPercent, Rectangle? area = null)
		{
			this.app = app;
			fixedArea = area;
			zoom = zoomPercent / (float)Zoom.Normal;
			scale = zoom * DeviceDpi / 96f;

			SuspendLayout();
			AutoScaleMode = AutoScaleMode.None;   // Arrange does it all
			string family = look == Look.Classic ? "Microsoft Sans Serif" : "Segoe UI";
			Font Make(float size, FontStyle style) { var font = new Font(family, size * zoom, style); fonts.Add(font); return font; }
			Font = Make(9F, FontStyle.Regular);
			bold = Make(9F, FontStyle.Bold);
			big = Make(12F, FontStyle.Bold);
			heading = Make(10F, FontStyle.Bold);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = MinimizeBox = false;
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.Manual;
			Text = "Help";
			BackColor = Color.White;

			QuickStart = new HelpTabButton { Text = HelpText.QuickStartTab, Checked = tab == HelpTab.QuickStart };
			About = new HelpTabButton { Text = HelpText.AboutTab, Checked = tab == HelpTab.About };
			QuickStart.CheckedChanged += (s, e) => { if (QuickStart.Checked) ShowTab(HelpTab.QuickStart); };
			About.CheckedChanged += (s, e) => { if (About.Checked) ShowTab(HelpTab.About); };
			tabs.Controls.Add(QuickStart);
			tabs.Controls.Add(About);
			tabs.Paint += (s, e) => Line(e.Graphics, tabs.Height - 1, tabs.Width);
			tabs.TabIndex = 0;

			BuildQuickStart();
			versionLine = BuildAbout();
			Content.Controls.Add(quickStartPage);
			Content.Controls.Add(aboutPage);
			Content.TabIndex = 1;

			Close_.Text = "Close";
			Close_.DialogResult = DialogResult.Cancel;
			Close_.Click += (s, e) => Close();   // a window that isn't modal doesn't close by its DialogResult
			CancelButton = Close_;
			footer.Controls.Add(Close_);
			footer.Paint += (s, e) => Line(e.Graphics, 0, footer.Width);
			footer.TabIndex = 2;

			Controls.Add(tabs);
			Controls.Add(Content);
			Controls.Add(footer);
			ActiveControl = tab == HelpTab.About ? About : QuickStart;
			ShowData();
			ShowTab(tab);
			ResumeLayout(true);

			Theme.AttachDialogChrome(this, footer);
			// Classic: the Gacha Savior colours only, in its own font, and light under Dark. Like the app's window.
			if (look == Look.Classic) Theme.AttachClassic(this, Arrange);
			else Theme.Attach(this, Arrange);
		}

		// ---------------------------------------------------------------- the one open window

		internal static void ShowFor(Form app, HelpTab tab)
		{
			if (ScanSession.IsRunning) return;
			if (Current != null)
			{
				Current.Select(tab);
				Current.Activate();
				return;
			}
			Open(app, tab, quiet: false);
		}

		private static void Open(Form app, HelpTab tab, bool quiet)
		{
			var window = new HelpWindow(app, tab, LookOf(app), Zoom.Current(app)) { quiet = quiet };
			window.Location = Beside(app.Bounds, window.Size, Screen.FromControl(app).WorkingArea);
			window.FormClosed += (s, e) => { if (Current == window) Current = null; };
			Current = window;
			window.Show(app);
		}

		private static Look LookOf(Form app) => app is SimpleForm ? Look.Simple : app is AdvancedForm ? Look.Advanced : Look.Classic;

		// The app changed its look or zoom: an open Help window moves along, on the same tab, and leaves the focus alone.
		internal static void Follow(Form app)
		{
			var old = Current;
			if (old == null || app == null) return;
			old.Close();
			Open(app, old.Tab, quiet: true);
		}

		// A scan is starting: nothing of the app may stay in front of the game.
		internal static void CloseOpen() => Current?.Close();

		// Without activation when it only follows the app.
		protected override bool ShowWithoutActivation => quiet;

		// Right of the app, or left of it when there's no room; over the app's edge when neither side has any.
		internal static Point Beside(Rectangle app, Size size, Rectangle area)
		{
			const int gap = 8;
			int x = app.Right + gap;
			if (x + size.Width > area.Right && app.Left - gap - size.Width >= area.Left) x = app.Left - gap - size.Width;
			return Placement.KeepTopLeft(new Point(x, app.Top), size, area);
		}

		// ---------------------------------------------------------------- tabs and keys

		internal void Select(HelpTab tab)
		{
			var button = tab == HelpTab.About ? About : QuickStart;
			button.Checked = true;   // shows its page
			ActiveControl = button;
		}

		private void ShowTab(HelpTab tab)
		{
			Tab = tab;
			quickStartPage.Visible = tab == HelpTab.QuickStart;
			aboutPage.Visible = tab == HelpTab.About;
			Arrange();
		}

		// The version line again: the lookup tables may have been downloaded since.
		internal void ShowData()
		{
			var database = AppStartup.Database;
			bool missing = database?.TablesMissing ?? true;
			ShowVersion(HelpText.VersionLine(LookContext.VersionText, missing, missing ? null : database.LocalVersion));
		}

		internal void ShowVersion(string text)
		{
			if (versionLine.Text == text) return;
			versionLine.Text = text;
			Arrange();   // it may wrap onto another line, or no longer do
		}

		protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		{
			switch (keyData)
			{
				case Keys.Escape:
					Close();
					return true;
				case Keys.Control | Keys.Tab:
				case Keys.Control | Keys.Shift | Keys.Tab:
					Select(Tab == HelpTab.About ? HelpTab.QuickStart : HelpTab.About);
					return true;
			}
			if (Scrolls)
			{
				int line = Font.Height * 2, page = Math.Max(line, Content.Height - line);
				switch (keyData)
				{
					case Keys.Down: ScrollBy(line); return true;
					case Keys.Up: ScrollBy(-line); return true;
					case Keys.PageDown: ScrollBy(page); return true;
					case Keys.PageUp: ScrollBy(-page); return true;
					case Keys.Home: ScrollBy(-ShownPage.Height); return true;
					case Keys.End: ScrollBy(ShownPage.Height); return true;
				}
			}
			return base.ProcessCmdKey(ref msg, keyData);
		}

		// The text doesn't fit, so it scrolls between the tabs and Close.
		internal bool Scrolls => ShownPage.Height > Content.Height;

		private void ScrollBy(int pixels) =>
			Content.AutoScrollPosition = new Point(0, Math.Max(0, -Content.AutoScrollPosition.Y + pixels));

		// ---------------------------------------------------------------- the pages

		// A page's controls from top to bottom. Each part places itself at a width and height and gives the next height.
		private sealed class Page : Panel
		{
			internal readonly List<Func<int, int, int>> Parts = new List<Func<int, int, int>>();
			internal Page() { BackColor = Color.White; }

			internal int Place(int width)
			{
				int y = 0;
				foreach (var part in Parts) y = part(width, y);
				return y;
			}
		}

		private int S(int px) => (int)Math.Round(px * scale);

		private static Label Plain(string text, Color color, Font font = null)
		{
			var label = new ThemedLabel { Text = text, ForeColor = color, AutoSize = true, UseMnemonic = false };
			if (font != null) label.Font = font;
			return label;
		}

		// Text with one link in it, where {0} is.
		private static LinkLabel WithLink(string text, string link, string url, Color color)
		{
			var label = new LinkLabel
			{
				Text = string.Format(text, link),
				ForeColor = color,
				AutoSize = true,
				UseMnemonic = false,
				LinkBehavior = LinkBehavior.AlwaysUnderline,
				LinkColor = UpdatesForm.Blue,
				ActiveLinkColor = UpdatesForm.Blue,
				VisitedLinkColor = UpdatesForm.Blue,
			};
			label.Links.Clear();
			label.Links.Add(text.IndexOf("{0}", StringComparison.Ordinal), link.Length, url);
			label.LinkClicked += (s, e) => OpenPage((string)e.Link.LinkData);
			return label;
		}

		// Puts a label at x, wrapped to end at right, and gives its bottom.
		private static int Put(Label label, int x, int y, int right)
		{
			label.MaximumSize = new Size(Math.Max(1, right - x), 0);
			label.Location = new Point(x, y);
			label.Size = label.PreferredSize;
			return label.Bottom;
		}

		private void Add(Page page, Label label, int before, bool isHeading = false)
		{
			if (isHeading) Theme.MarkHeading(label);
			page.Controls.Add(label);
			page.Parts.Add((width, y) => Put(label, S(Edge), y + S(before), width - S(Edge)));
		}

		private void AddLinks(Page page, params (string Text, string Url)[] links)
		{
			var labels = new List<LinkLabel>();
			foreach (var (text, url) in links)
			{
				var label = WithLink("{0}", text, url, SystemColors.ControlText);
				page.Controls.Add(label);
				labels.Add(label);
			}
			page.Parts.Add((width, y) =>
			{
				int x = S(Edge), right = width - S(Edge), top = y + S(3), bottom = top;
				foreach (var label in labels)
				{
					label.MaximumSize = Size.Empty;
					if (x > S(Edge) && x + label.PreferredSize.Width > right) { x = S(Edge); top = bottom + S(2); }
					bottom = Math.Max(bottom, Put(label, x, top, right));
					x = label.Right + S(12);
				}
				return bottom;
			});
		}

		private void BuildQuickStart()
		{
			var page = quickStartPage;
			Add(page, Plain(HelpText.FirstScan, ScanCompleteWindow.Heading, big), 14, isHeading: true);
			for (int i = 0; i < HelpText.Steps.Length; i++)
			{
				var (title, text) = HelpText.Steps[i];
				var badge = new StepBadge(i + 1) { Font = bold };
				var name = Plain(title, SystemColors.ControlText, bold);
				var body = text.Contains("{0}") ? WithLink(text, HelpText.GachaSavior, HelpText.GachaSaviorUrl, SystemColors.ControlText) : Plain(text, SystemColors.ControlText);
				page.Controls.AddRange(new Control[] { badge, name, body });
				int before = i == 0 ? 8 : 10;
				page.Parts.Add((width, y) =>
				{
					y += S(before);
					badge.Bounds = new Rectangle(S(Edge), y, S(22), S(22));
					int x = S(Edge + StepIndent), right = width - S(Edge);
					return Put(body, x, Put(name, x, y, right), right);
				});
			}
			Add(page, WithLink(HelpText.WentWrong, HelpText.Report, ForkRepository.IssuesUrl, SystemColors.GrayText), 14);
			page.Parts.Add((width, y) => y + S(16));
		}

		private Label BuildAbout()
		{
			var page = aboutPage;
			Add(page, Plain(HelpText.App, ScanCompleteWindow.Heading, big), 14, isHeading: true);
			var version = Plain("", SystemColors.GrayText);
			Add(page, version, 6);
			Add(page, Plain(HelpText.What, SystemColors.ControlText), 4);

			Add(page, Plain(HelpText.WhoHeading, ScanCompleteWindow.Heading, heading), 12, isHeading: true);
			foreach (var (who, did) in HelpText.Who)
			{
				var dot = Plain("\u2022", SystemColors.ControlText);
				var name = Plain(who + ":", SystemColors.ControlText, bold);
				var what = Plain(did, SystemColors.ControlText);
				page.Controls.AddRange(new Control[] { dot, name, what });
				page.Parts.Add((width, y) =>
				{
					y += S(2);
					int right = width - S(Edge);
					Put(dot, S(Edge + 4), y, right);
					int bottom = Put(name, S(Edge + 16), y, right);
					return Math.Max(bottom, Put(what, name.Right, y, right));
				});
			}
			Add(page, Plain(HelpText.Ai, SystemColors.GrayText), 7);

			Add(page, Plain(HelpText.ThemesHeading, ScanCompleteWindow.Heading, heading), 12, isHeading: true);
			Add(page, Plain(HelpText.Themes, SystemColors.ControlText), 4);
			AddLinks(page, (HelpText.GachaSaviorSite, HelpText.GachaSaviorUrl), (HelpText.GachaSaviorCode, HelpText.GachaSaviorCodeUrl));
			Add(page, Plain(HelpText.Fonts, SystemColors.GrayText), 7);

			Add(page, Plain(HelpText.LinksHeading, ScanCompleteWindow.Heading, heading), 12, isHeading: true);
			Add(page, Plain(HelpText.License, SystemColors.ControlText), 4);
			AddLinks(page, (HelpMenu.GitHubPage, ForkRepository.Url), (HelpMenu.LatestReleases, ForkRepository.ReleasesUrl), (HelpMenu.ReportProblem, ForkRepository.IssuesUrl));
			page.Parts.Add((width, y) => y + S(16));
			return version;
		}

		// ---------------------------------------------------------------- layout

		private Rectangle WorkArea => fixedArea ?? Screen.FromControl(Visible || app == null ? this : app).WorkingArea;

		// As tall as the shown page, but never bigger than the screen: then only the text scrolls.
		private void Arrange()
		{
			var area = WorkArea;
			var chrome = Size - ClientSize;
			int width = Math.Min(S(Width_), area.Width - chrome.Width);

			int x = S(14), top = S(8), tabHeight = 0;
			foreach (var tab in new[] { QuickStart, About })
			{
				tab.Bar = S(3);
				tab.Size = tab.GetPreferredSize(Size.Empty) + new Size(S(32), S(10) + tab.Bar);
				tab.Location = new Point(x, top);
				x = tab.Right + S(2);
				tabHeight = Math.Max(tabHeight, tab.Height);
			}
			tabs.Bounds = new Rectangle(0, 1, width, top + tabHeight + 1);   // 1: the Gacha Savior themes' gold line

			Close_.Size = new Size(TextRenderer.MeasureText(Close_.Text, Close_.Font).Width + S(48), Math.Max(S(28), Close_.Font.Height + S(8)));
			Close_.Location = new Point(width - S(14) - Close_.Width, S(9));
			int footerHeight = Close_.Bottom + S(9);

			int room = Math.Max(1, area.Height - chrome.Height - tabs.Bottom - footerHeight);
			var page = (Page)ShownPage;
			page.SuspendLayout();
			int pageWidth = width, height = page.Place(pageWidth);
			if (height > room) height = page.Place(pageWidth = width - SystemInformation.VerticalScrollBarWidth);
			page.ResumeLayout();

			Content.AutoScrollPosition = Point.Empty;
			Content.Bounds = new Rectangle(0, tabs.Bottom, width, Math.Min(height, room));
			page.Bounds = new Rectangle(0, 0, pageWidth, height);
			footer.Bounds = new Rectangle(0, Content.Bottom, width, footerHeight);
			ClientSize = new Size(width, footer.Bottom);
			if (Visible) Location = Placement.KeepTopLeft(Location, Size, area);   // the other tab may be taller
			tabs.Invalidate(true);
			footer.Invalidate();
			page.Invalidate(true);
		}

		private void Line(Graphics g, int y, int width)
		{
			using (var pen = new Pen(Theme.PaletteFor(this)?.Border ?? Color.FromArgb(215, 215, 215))) g.DrawLine(pen, 0, y, width, y);
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			if (disposing) foreach (var font in fonts) font.Dispose();   // after the labels that use them
		}
	}

	// One of the Help window's tabs: a radio button underneath, so the arrow keys and Tab work as people expect.
	// Bold with a bar under it while it's the open one.
	internal sealed class HelpTabButton : RadioButton
	{
		internal int Bar = 3;
		private const TextFormatFlags Flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

		internal HelpTabButton()
		{
			SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
			AutoSize = false;
			AccessibleRole = AccessibleRole.PageTab;
			Cursor = Cursors.Hand;
		}

		// Room for the bold text, so the tabs don't move when another one opens.
		public override Size GetPreferredSize(Size proposedSize)
		{
			using (var bold = new Font(Font, FontStyle.Bold)) return TextRenderer.MeasureText(Text, bold, Size.Empty, Flags);
		}

		protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }

		protected override void OnPaint(PaintEventArgs e)
		{
			var p = Theme.PaletteFor(this);
			var g = e.Graphics;
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
			var area = new Rectangle(0, 0, Width, Height - Bar);
			var color = Checked ? p?.Text ?? SystemColors.ControlText : p?.Gray ?? SystemColors.GrayText;
			const TextFormatFlags center = Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
			if (Checked)
			{
				using (var bold = new Font(Font, FontStyle.Bold)) TextRenderer.DrawText(g, Text, bold, area, color, center);
				using (var bar = new SolidBrush(p?.Accent ?? UpdatesForm.Blue)) g.FillRectangle(bar, 0, Height - Bar, Width, Bar);
			}
			else TextRenderer.DrawText(g, Text, Font, area, color, center);
			if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(area, -2, -2), color, BackColor);
		}
	}

	// A step's number in a circle.
	internal sealed class StepBadge : Control
	{
		internal StepBadge(int number)
		{
			SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
			SetStyle(ControlStyles.Selectable, false);
			TabStop = false;
			Text = number.ToString();
			AccessibleName = "Step " + number;
			AccessibleRole = AccessibleRole.StaticText;
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			var g = e.Graphics;
			var color = Theme.PaletteFor(this)?.Accent ?? UpdatesForm.Blue;
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			float line = Math.Max(1f, Width / 22f);
			using (var pen = new Pen(color, line)) g.DrawEllipse(pen, line / 2, line / 2, Width - line - 1, Height - line - 1);
			TextRenderer.DrawText(g, Text, Font, ClientRectangle, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
		}
	}
}
