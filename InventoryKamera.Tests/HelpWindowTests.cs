using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.10.2 step 4d: the Help window (Quick Start and About), opened from Help in every look.
	[TestClass]
	public sealed class HelpWindowTests
	{
		private static readonly Rectangle FullHd = new Rectangle(0, 0, 1920, 1040), Laptop = new Rectangle(0, 0, 1366, 728);
		private static readonly ThemeChoice[] Themes = { ThemeChoice.Light, ThemeChoice.Dark, ThemeChoice.GachaSaviorLight, ThemeChoice.GachaSaviorDark };
		private static readonly Look[] AllLooks = { Look.Simple, Look.Advanced, Look.Classic };

		private static void Isolated(Action test)
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			var pageWas = HelpWindow.OpenPage;
			Theme.WindowsIsDark = () => false;
			HelpWindow.OpenPage = url => Assert.Fail("opened " + url);   // never a real browser
			try
			{
				AppStartup.PrepareSettings();
				Theme.Set(ThemeChoice.Light);
				Theme.Refresh();
				test();
			}
			finally
			{
				HelpWindow.CloseOpen();
				HelpWindow.OpenPage = pageWas;
				Running(false);
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		private static void Running(bool on) =>
			typeof(ScanSession).GetField("running", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, on);

		private static Form Make(Look look) => look == Look.Simple ? new SimpleForm() : look == Look.Advanced ? (Form)new AdvancedForm() : new MainForm();

		private static ToolStripMenuItem HelpOf(Form app) =>
			MenuOf(app).Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Help");
		private static MenuStrip MenuOf(Form app) => app.MainMenuStrip ?? app.Controls.OfType<MenuStrip>().First();
		private static ToolStripMenuItem Item(Form app, string text) => HelpOf(app).DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == text);

		private static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(All(child)));

		private static bool Press(HelpWindow window, Keys keys)
		{
			var message = new Message();
			var args = new object[] { message, keys };
			return (bool)typeof(HelpWindow).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, args);
		}

		[TestMethod]
		public void EveryLooksHelpMenuOpensTheOneWindowOnItsTab() => Isolated(() =>
		{
			foreach (var look in AllLooks)
				using (var app = Make(look))
				{
					SimpleLookTests.Bind(app);
					Item(app, "Quick Start Guide").PerformClick();
					var window = HelpWindow.Current;
					Assert.IsNotNull(window, $"{look}: opened");
					Assert.IsFalse(window.Modal, $"{look}: the app stays usable");
					Assert.AreSame(app, window.Owner, $"{look}");
					Assert.AreEqual(HelpTab.QuickStart, window.Tab, $"{look}");

					Item(app, "About / Credits").PerformClick();
					Assert.AreSame(window, HelpWindow.Current, $"{look}: no second window");
					Assert.AreEqual(1, app.OwnedForms.Length, $"{look}: one copy");
					Assert.AreEqual(HelpTab.About, window.Tab, $"{look}: moved to About");
					Assert.IsTrue(window.About.Checked && !window.QuickStart.Checked, $"{look}");

					window.Close_.PerformClick();
					Assert.IsNull(HelpWindow.Current, $"{look}: Close closes it");
					Assert.IsTrue(window.IsDisposed, $"{look}");

					Item(app, "About / Credits").PerformClick();
					Assert.AreEqual(HelpTab.About, HelpWindow.Current.Tab, $"{look}: opens on About too");
					HelpWindow.CloseOpen();
				}
		});

		[TestMethod]
		public void AStartingScanClosesItAndItStaysClosedWhileScanning() => Isolated(() =>
		{
			using (var app = new SimpleForm())
			{
				SimpleLookTests.Bind(app);
				HelpWindow.ShowFor(app, HelpTab.QuickStart);
				Assert.IsNotNull(HelpWindow.Current);
				ScanSession.MarkStarted();   // what Start does once the scan goes ahead
				Assert.IsTrue(ScanSession.IsRunning);
				Assert.IsNull(HelpWindow.Current, "closed");

				HelpWindow.ShowFor(app, HelpTab.QuickStart);
				Assert.IsNull(HelpWindow.Current, "not opened during a scan");
				var open = typeof(ToolStripDropDownItem).GetMethod("OnDropDownShow", BindingFlags.Instance | BindingFlags.NonPublic);
				open.Invoke(HelpOf(app), new object[] { EventArgs.Empty });
				Assert.IsFalse(Item(app, "Quick Start Guide").Enabled || Item(app, "About / Credits").Enabled, "greyed during a scan");
				Assert.IsTrue(Item(app, "GitHub page").Enabled, "links still work");
				Running(false);
				open.Invoke(HelpOf(app), new object[] { EventArgs.Empty });
				Assert.IsTrue(Item(app, "Quick Start Guide").Enabled && Item(app, "About / Credits").Enabled, "back after it");
			}
		});

		[TestMethod]
		public void KeysCloseItSwitchTabsAndScroll() => Isolated(() =>
		{
			using (var app = new SimpleForm())
			{
				SimpleLookTests.Bind(app);
				HelpWindow.ShowFor(app, HelpTab.QuickStart);
				var window = HelpWindow.Current;
				Assert.IsTrue(Press(window, Keys.Control | Keys.Tab));
				Assert.AreEqual(HelpTab.About, window.Tab);
				Assert.IsTrue(Press(window, Keys.Control | Keys.Shift | Keys.Tab));
				Assert.AreEqual(HelpTab.QuickStart, window.Tab);

				// Tab reaches the open tab, its page's links and Close, and nothing on the hidden page.
				foreach (var tab in new[] { HelpTab.QuickStart, HelpTab.About })
				{
					window.Select(tab);
					var stops = new List<Control>();
					for (Control c = window.GetNextControl(null, true); c != null; c = window.GetNextControl(c, true))
						if (c.CanSelect && c.TabStop && !(c is Panel)) stops.Add(c);
					Assert.AreSame(tab == HelpTab.About ? window.About : window.QuickStart, stops.First(), $"{tab}");
					Assert.AreSame(window.Close_, stops.Last(), $"{tab}");
					Assert.AreEqual(tab == HelpTab.About ? 5 : 2, stops.OfType<LinkLabel>().Count(), $"{tab}: its links");
				}
				Assert.IsTrue(Press(window, Keys.Escape));
				Assert.IsNull(HelpWindow.Current, "Esc closes it");
			}

			using (var window = new HelpWindow(null, HelpTab.QuickStart, Look.Simple, 300, FullHd))
			{
				SimpleLookTests.Bind(window);
				Assert.IsTrue(window.Scrolls, "300 % is too tall for 1080p");
				Assert.IsTrue(Press(window, Keys.PageDown));
				Assert.IsTrue(window.Content.AutoScrollPosition.Y < 0, "Page Down scrolls");
				Press(window, Keys.End);
				Assert.AreEqual(window.Content.Height, window.ShownPage.Bottom, "End shows the last line");
				Press(window, Keys.Home);
				Assert.AreEqual(0, window.Content.AutoScrollPosition.Y, "Home goes back");
			}
		});

		[TestMethod]
		public void EveryLinkOpensItsPage() => Isolated(() =>
		{
			var opened = new List<string>();
			HelpWindow.OpenPage = opened.Add;
			using (var window = new HelpWindow(null, HelpTab.QuickStart, Look.Simple, 100, FullHd))
			{
				var click = typeof(LinkLabel).GetMethod("OnLinkClicked", BindingFlags.Instance | BindingFlags.NonPublic);
				var links = new List<string>();
				foreach (var label in All(window).OfType<LinkLabel>())
				{
					Assert.AreEqual(1, label.Links.Count, label.Text);
					var link = label.Links[0];
					links.Add(label.Text.Substring(link.Start, link.Length));
					click.Invoke(label, new object[] { new LinkLabelLinkClickedEventArgs(link) });
				}
				CollectionAssert.AreEqual(new[]
				{
					"Gacha Savior", "Report a problem",
					"Gacha Savior website", "Gacha Savior on GitHub",
					"GitHub page", "Latest releases", "Report a problem (Issue page)",
				}, links);
				CollectionAssert.AreEqual(new[]
				{
					"https://gacha-savior-updated.vercel.app/", ForkRepository.IssuesUrl,
					"https://gacha-savior-updated.vercel.app/", "https://github.com/Randell157/gacha-savior-updated",
					ForkRepository.Url, ForkRepository.ReleasesUrl, ForkRepository.IssuesUrl,
				}, opened);
			}
		});

		[TestMethod]
		public void AboutShowsTheRunningVersionAndTheLoadedGameData() => Isolated(() =>
		{
			Assert.AreEqual("Version 1.2.3 · Game data: Genshin 7.3", HelpText.VersionLine("1.2.3", false, new Version(7, 3, 0)));
			Assert.AreEqual("Version 1.2.3 · Game data missing", HelpText.VersionLine("1.2.3", true, new Version(7, 3, 0)));
			using (var window = new HelpWindow(null, HelpTab.About, Look.Simple, 100, FullHd))
				Assert.AreEqual(HelpText.VersionLine(LookContext.VersionText, AppStartup.Database?.TablesMissing ?? true, AppStartup.Database?.LocalVersion), window.VersionShown);
		});

		[TestMethod]
		public void FollowsTheAppsLookAndZoomOnTheSameTab() => Isolated(() =>
		{
			HelpWindow.Follow(null);
			Assert.IsNull(HelpWindow.Current, "never opens by itself");
			using (var simple = new SimpleForm())
			using (var classic = new MainForm())
			{
				SimpleLookTests.Bind(simple);
				SimpleLookTests.Bind(classic);
				HelpWindow.Follow(simple);
				Assert.IsNull(HelpWindow.Current, "never opens by itself");

				HelpWindow.ShowFor(simple, HelpTab.About);
				int width = HelpWindow.Current.ClientSize.Width;
				Zoom.Set(simple, 125);
				HelpWindow.Follow(simple);
				Assert.AreEqual(HelpTab.About, HelpWindow.Current.Tab);
				Assert.AreEqual(width * 1.25, HelpWindow.Current.ClientSize.Width, 2, "zoomed with the app");
				Assert.AreEqual(1, simple.OwnedForms.Length);

				HelpWindow.Follow(classic);
				Assert.AreSame(classic, HelpWindow.Current.Owner);
				Assert.AreEqual(0, simple.OwnedForms.Length, "not left with the hidden look");
				Assert.AreEqual("Microsoft Sans Serif", HelpWindow.Current.Font.FontFamily.Name);
				Assert.AreEqual(HelpTab.About, HelpWindow.Current.Tab);
			}
		});

		[TestMethod]
		public void OpensBesideTheAppAndOnTheScreen()
		{
			var size = new Size(476, 500);
			Assert.AreEqual(new Point(708, 100), HelpWindow.Beside(new Rectangle(300, 100, 400, 600), size, FullHd), "right");
			Assert.AreEqual(new Point(1016, 100), HelpWindow.Beside(new Rectangle(1500, 100, 400, 600), size, FullHd), "left when the right has no room");
			var over = HelpWindow.Beside(new Rectangle(100, 900, 1700, 600), size, FullHd);
			Assert.IsTrue(FullHd.Contains(new Rectangle(over, size)), "neither side: still on the screen");
		}

		// Every look, theme and zoom, both tabs, on a 1080p and a small laptop screen.
		[TestMethod]
		public void FitsTheScreenAndItsTextInEveryLookThemeAndZoom() => Isolated(() =>
		{
			var shots = Environment.GetEnvironmentVariable("IK_HELP_SHOTS");   // a folder, to look at the pictures
			foreach (var theme in Themes)
			{
				Theme.Set(theme);
				foreach (var look in AllLooks)
					foreach (int zoom in new[] { 100, 175, 300 })
						foreach (var tab in new[] { HelpTab.QuickStart, HelpTab.About })
							foreach (var area in new[] { FullHd, Laptop })
								using (var window = new HelpWindow(null, tab, look, zoom, area))
								{
									SimpleLookTests.Bind(window);
									string at = $"{theme}, {look}, {zoom} %, {tab}, {area.Width}x{area.Height}";
									CheckFits(window, area, at);

									bool gacha = theme == ThemeChoice.GachaSaviorLight || theme == ThemeChoice.GachaSaviorDark;
									bool light = theme == ThemeChoice.Light || (look == Look.Classic && !gacha);
									Assert.AreEqual(light, Theme.PaletteFor(window) == null, at + ": Classic stays light under Dark");
									Assert.AreEqual(look == Look.Classic ? "Microsoft Sans Serif" : gacha ? "Nunito Sans" : "Segoe UI", window.Font.FontFamily.Name, at);
									var heading = window.ShownPage.Controls[0];
									Assert.AreEqual(look == Look.Classic ? "Microsoft Sans Serif" : gacha ? "Cinzel" : "Segoe UI", heading.Font.FontFamily.Name, at);

									if (shots != null && area == FullHd)
										using (var picture = new Bitmap(window.ClientSize.Width, window.ClientSize.Height))
										{
											Directory.CreateDirectory(shots);
											using (var g = Graphics.FromImage(picture)) g.Clear(window.BackColor);
											foreach (Control part in window.Controls) part.DrawToBitmap(picture, part.Bounds);
											picture.Save(Path.Combine(shots, $"{theme}-{look}-{zoom}-{tab}.png"));
										}
								}
			}
		});

		// Changing the theme while it's open: other fonts, so everything is placed again.
		[TestMethod]
		public void FitsAfterAThemeChangeWhileOpen() => Isolated(() =>
		{
			foreach (var look in AllLooks)
				using (var window = new HelpWindow(null, HelpTab.About, look, 175, FullHd))
				{
					SimpleLookTests.Bind(window);
					var before = window.ClientSize;
					foreach (var theme in Themes.Skip(1).Concat(new[] { ThemeChoice.Light }))
					{
						Theme.Set(theme);
						CheckFits(window, FullHd, $"{look}, switched to {theme}");
					}
					Assert.AreEqual(before, window.ClientSize, $"{look}: the same as before in Light");
				}
		});

		// Found by the review: game data downloaded while About is open changes the version line's length.
		[TestMethod]
		public void ALongerVersionLineMovesTheTextBelowIt() => Isolated(() =>
		{
			using (var window = new HelpWindow(null, HelpTab.About, Look.Simple, 100, FullHd))
			{
				SimpleLookTests.Bind(window);
				var before = window.ClientSize;
				string text = window.VersionShown;
				window.ShowVersion(text + string.Concat(Enumerable.Repeat(" · Game data: Genshin 7.3", 4)));
				CheckFits(window, FullHd, "two lines");
				Assert.IsTrue(window.ClientSize.Height > before.Height, "it wraps, and the window grows with it");
				window.ShowVersion(text);
				CheckFits(window, FullHd, "one line again");
				Assert.AreEqual(before, window.ClientSize);
			}
		});

		private static void CheckFits(HelpWindow window, Rectangle area, string at)
		{
			Assert.IsTrue(window.Width <= area.Width && window.Height <= area.Height, $"{at}: {window.Size} is bigger than the screen");
			var inside = new Rectangle(Point.Empty, window.ClientSize);
			var parts = window.Controls.Cast<Control>().ToList();
			foreach (var part in parts) Assert.IsTrue(inside.Contains(part.Bounds), $"{at}: {part.Bounds} outside {inside}");
			Assert.IsTrue(window.Close_.Parent.ClientRectangle.Contains(window.Close_.Bounds), $"{at}: Close");
			Assert.AreEqual(window.ClientSize.Height, window.Close_.Parent.Bottom, $"{at}: Close stays at the bottom");
			foreach (var tab in new Control[] { window.QuickStart, window.About })
			{
				Assert.IsTrue(tab.Parent.ClientRectangle.Contains(tab.Bounds), $"{at}: tab {tab.Text}");
				Assert.IsTrue(tab.Width >= tab.GetPreferredSize(Size.Empty).Width, $"{at}: tab {tab.Text} is cut");
			}

			var page = window.ShownPage;
			Assert.IsFalse(window.Content.HorizontalScroll.Visible, $"{at}: no sideways scrolling");
			Assert.AreEqual(window.Scrolls, window.Content.VerticalScroll.Visible, $"{at}: scroll bar");
			Assert.IsTrue(page.Width <= window.Content.ClientSize.Width, $"{at}: text under the scroll bar");
			var controls = page.Controls.Cast<Control>().ToList();
			foreach (var c in controls)
			{
				Assert.IsTrue(page.ClientRectangle.Contains(c.Bounds), $"{at}: \"{c.Text}\" {c.Bounds} outside {page.ClientRectangle}");
				if (c is Label) Assert.AreEqual(c.PreferredSize, c.Size, $"{at}: \"{c.Text}\" is cut");
				foreach (var other in controls)
					if (other != c) Assert.IsFalse(c.Bounds.IntersectsWith(other.Bounds), $"{at}: \"{c.Text}\" {c.Bounds} over \"{other.Text}\" {other.Bounds}");
			}
		}
	}
}
