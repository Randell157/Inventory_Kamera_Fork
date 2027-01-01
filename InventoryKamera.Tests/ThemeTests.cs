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
	// 1.8.0 step 5: dark mode for Simple and Advanced (mockup "dark-mode", palette A). Offline; windows are
	// created but never shown, and the Windows app mode is stubbed.
	[TestClass]
	public sealed class ThemeTests
	{
		private static double Contrast(Color a, Color b) => StatusColorTests.Contrast(a, b);

		[TestMethod]
		public void EveryDarkTextColourIsReadable()
		{
			foreach (var (what, text, back) in Theme.ContrastPairs())
				Assert.IsTrue(Contrast(text, back) >= 4.5, $"{what}: {Contrast(text, back):0.00}:1");
		}

		[TestMethod]
		public void EveryLightColourHasADarkPartner()
		{
			foreach (var light in Theme.LightColours)
			{
				var dark = Theme.DarkFore(light) ?? Theme.DarkBack(light, new Label());
				Assert.IsNotNull(dark, $"{light} has no dark partner");
			}
			// The colours a link label starts with, which the windows don't set themselves.
			var link = new LinkLabel();
			foreach (var c in new[] { link.LinkColor, link.ActiveLinkColor, link.VisitedLinkColor, link.DisabledLinkColor })
				Assert.IsNotNull(Theme.DarkFore(c), $"a link label's {c}");
			foreach (var c in new[] { UserInterface.OkColor, UserInterface.ErrorColor, UserInterface.HintColor, UserInterface.PreparingColor })
				Assert.IsNotNull(Theme.DarkFore(c), $"the status colour {c}");
			Assert.IsNull(Theme.DarkFore(Color.White), "white text (on the blue Scan button) stays white");
			Assert.IsNull(Theme.DarkBack(Color.FromArgb(0, 103, 192), new Button()), "the blue Scan button stays blue");
		}

		[TestMethod]
		public void NewInstallsMatchWindowsAndExistingOnesStayLight()
		{
			Assert.AreEqual(ThemeChoice.MatchWindows, Theme.Stored(-1, hadSettings: false));
			Assert.AreEqual(ThemeChoice.Light, Theme.Stored(-1, hadSettings: true));
			Assert.AreEqual(ThemeChoice.Dark, Theme.Stored(1, hadSettings: true));
			Assert.AreEqual(ThemeChoice.Light, Theme.Stored(7, hadSettings: true), "a broken value");
			Assert.IsTrue(Theme.IsDarkFor(ThemeChoice.Dark, windowsDark: false));
			Assert.IsFalse(Theme.IsDarkFor(ThemeChoice.Light, windowsDark: true));
			Assert.IsTrue(Theme.IsDarkFor(ThemeChoice.MatchWindows, windowsDark: true));
			Assert.IsFalse(Theme.IsDarkFor(ThemeChoice.MatchWindows, windowsDark: false));
			Assert.AreEqual("Match Windows", Theme.MenuText(ThemeChoice.MatchWindows));
		}

		// 1.10.2: NumericUpDown child controls (UpDownButtons, UpDownEdit) create their handles after the
		// parent's HandleCreated fires, so WindowsThemeFor must match c.Parent is NumericUpDown for fresh dark starts.
		[TestMethod]
		public void NumericUpDownPartsUseDarkExplorerTheme()
		{
			using (var nud = new NumericUpDown())
			{
				Assert.AreEqual("DarkMode_Explorer", Theme.WindowsThemeFor(nud));
				Assert.IsTrue(nud.Controls.Count >= 2, "NumericUpDown has UpDownButtons and UpDownEdit children");
				foreach (Control part in nud.Controls)
					Assert.AreEqual("DarkMode_Explorer", Theme.WindowsThemeFor(part), $"{part.GetType().Name} should be styled on HandleCreated");
			}
		}

		private static T Field<T>(object form, string name) =>
			(T)form.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).GetValue(form);

		// Every control's colours, to check that Light puts back exactly what was there.
		private static Dictionary<string, string> Colours(Control root)
		{
			var all = new Dictionary<string, string>();
			int n = 0;
			void Walk(Control c, string path)
			{
				string key = path + "/" + c.GetType().Name + "#" + (n++);
				string links = c is LinkLabel l ? $" {l.LinkColor.ToArgb()} {l.DisabledLinkColor.ToArgb()}" : "";
				string flat = c is ButtonBase b ? $" {b.FlatStyle} {b.FlatAppearance.BorderColor.ToArgb()}" : "";
				all[key] = $"{c.BackColor.ToArgb()} {c.ForeColor.ToArgb()}{links}{flat}";
				foreach (Control child in c.Controls) Walk(child, key);
			}
			Walk(root, "");
			return all;
		}

		// Found in 1.10.0 (a test order made it show): Windows Forms works out a link label's greyed colour once for
		// the whole app, from the first link asked. A window going dark before any link was asked made it
		// near-black (10, 10, 10) for every link afterwards, in light too.
		[TestMethod]
		public void GoingDarkFirstLeavesTheAppsGreyedLinkColourAlone()
		{
			var cache = typeof(LinkLabel).GetField("iedisabledLinkColor", BindingFlags.Static | BindingFlags.NonPublic);
			Assert.IsNotNull(cache, "the .NET Framework field this guards");
			var before = cache.GetValue(null);
			Color expected;
			using (var probe = new LinkLabel()) { cache.SetValue(null, Color.Empty); expected = probe.DisabledLinkColor; }
			try
			{
				cache.SetValue(null, Color.Empty);   // as at app start: nothing asked yet
				typeof(Theme).GetField("linkGreyKnown", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, false);
				using (var form = new Form())
				{
					form.Controls.Add(new LinkLabel { Text = "link" });
					Theme.Apply(form, true);
					Theme.Apply(form, false);
				}
				using (var fresh = new LinkLabel())
					Assert.AreEqual(expected.ToArgb(), fresh.DisabledLinkColor.ToArgb(), "a new link's greyed colour is the light one");
			}
			finally { cache.SetValue(null, before); }
		}

		[TestMethod]
		public void SwitchingRecoloursOpenWindowsAndLightPutsEverythingBack()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			bool windowsDark = false;
			Theme.WindowsIsDark = () => windowsDark;
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				settings.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					SimpleLookTests.Bind(simple);
					SimpleLookTests.Bind(advanced);
					SimpleLookTests.Bind(classic);
					var lightSimple = Colours(simple);
					var lightAdvanced = Colours(advanced);
					var lightClassic = Colours(classic);

					void ExpectDark(string when)
					{
						Assert.IsTrue(Theme.IsDark, when);
						foreach (var form in new Form[] { simple, advanced })
						{
							string name = form.GetType().Name;
							Assert.AreEqual(Theme.Dark.Back.ToArgb(), form.BackColor.ToArgb(), $"{when}: {name} window");
							Assert.AreEqual(Theme.Dark.Text.ToArgb(), form.ForeColor.ToArgb(), $"{when}: {name} text");
							var path = Field<TextBox>(form, "OutputPath");
							Assert.AreEqual(Theme.Dark.Surface.ToArgb(), path.BackColor.ToArgb(), $"{when}: {name} text box");
							var status = Field<LinkLabel>(form, "Status");
							Assert.AreEqual(Theme.Dark.Link.ToArgb(), status.LinkColor.ToArgb(), $"{when}: {name} status link");
							var browse = form.Controls.OfType<Control>().SelectMany(Descendants).OfType<Button>().First(b => b.Text == "Browse…");
							Assert.AreEqual(FlatStyle.Flat, browse.FlatStyle, $"{when}: {name} buttons are drawn flat");
							Assert.AreEqual(Theme.Dark.ButtonBack.ToArgb(), browse.BackColor.ToArgb(), $"{when}: {name} button");
							Assert.IsTrue(Theme.IsDarkFor(path), $"{when}: {name} follows the theme");
							var menu = form.MainMenuStrip;
							Assert.AreSame(Theme.DarkMenus, menu.Renderer, $"{when}: {name} menu bar");
							var view = menu.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "View");
							Assert.AreSame(Theme.DarkMenus, view.DropDown.Renderer, $"{when}: {name} View menu");
						}
						foreach (var form in new Form[] { simple, advanced })
							foreach (var c in Descendants(form))
							{
								// Nothing is left with a light colour: every background is dark (but the blue
								// Scan button), and every text colour reads on the window.
								string what = $"{when}: {form.GetType().Name} {c.GetType().Name} \"{c.Text}\"";
								bool blue = c.BackColor.ToArgb() == Color.FromArgb(0, 103, 192).ToArgb();
								if (c.BackColor.A == 255 && !blue)
									Assert.IsTrue(Contrast(c.BackColor, Color.White) >= 7, $"{what} background {c.BackColor}");
								if (!blue)
									Assert.IsTrue(Contrast(c.ForeColor, Theme.Dark.Back) >= 4.5, $"{what} text {c.ForeColor}");
							}
						var round = Field<HowManyControl>(advanced, "CharacterCount").AllChoice;
						Assert.IsTrue(round.Width >= round.GetPreferredSize(Size.Empty).Width, $"{when}: the round button has room for its text ({round.Width})");
						Assert.IsFalse(Theme.IsDarkFor(classic), $"{when}: Classic keeps its own look");
						CollectionAssert.AreEquivalent(lightClassic.ToList(), Colours(classic).ToList(), $"{when}: Classic unchanged");
						var scan = Field<Button>(advanced, "scan");
						Assert.AreEqual(Color.FromArgb(0, 103, 192).ToArgb(), scan.BackColor.ToArgb(), $"{when}: the Scan button stays blue");
						Assert.AreEqual(Color.White.ToArgb(), scan.ForeColor.ToArgb(), $"{when}: with white text");
					}

					void ExpectLight(string when)
					{
						Assert.IsFalse(Theme.IsDark, when);
						foreach (var (before, after) in new[] { (lightSimple, Colours(simple)), (lightAdvanced, Colours(advanced)) })
							foreach (var kv in before)
								Assert.AreEqual(kv.Value, after.TryGetValue(kv.Key, out var now) ? now : "(gone)", $"{when}: {kv.Key}");
						CollectionAssert.AreEquivalent(lightSimple.ToList(), Colours(simple).ToList(), $"{when}: Simple back to its light colours");
						CollectionAssert.AreEquivalent(lightAdvanced.ToList(), Colours(advanced).ToList(), $"{when}: Advanced back to its light colours");
					}

					Theme.Set(ThemeChoice.Dark);   // as View → Theme → Dark does
					ExpectDark("Dark");

					// Colours the code sets while dark get their dark partner too.
					UserInterface.SetProgramStatus("Scanning", ok: true);
					var grey = Field<Label>(advanced, "obtainDatesHint");
					grey.ForeColor = SystemColors.GrayText;
					Assert.AreEqual(Theme.Dark.Gray.ToArgb(), grey.ForeColor.ToArgb(), "a grey set while dark");
					settings.ScanWeapons = settings.ScanArtifacts = settings.ScanCharacters = settings.ScanCharDevItems = settings.ScanMaterials = settings.ReadObtainDates = false;
					var advancedScan = Field<Button>(advanced, "scan");
					Assert.AreEqual(Theme.Dark.ButtonOff.ToArgb(), advancedScan.BackColor.ToArgb(), "the greyed Scan button in dark");
					settings.ScanWeapons = true;
					Assert.AreEqual(Color.FromArgb(0, 103, 192).ToArgb(), advancedScan.BackColor.ToArgb(), "blue again");
					advanced.Mannequin2Name.BackColor = Color.Yellow;   // as CheckName does for a name clash
					Assert.AreEqual(Theme.Dark.Clash.ToArgb(), advanced.Mannequin2Name.BackColor.ToArgb(), "a name clash in dark");
					advanced.Mannequin2Name.BackColor = SystemColors.Window;
					Assert.AreEqual(Theme.Dark.Surface.ToArgb(), advanced.Mannequin2Name.BackColor.ToArgb(), "no clash");
					grey.ForeColor = UserInterface.OkColor;

					// Greyed buttons and links are drawn in plain grey, not in a shade of the background.
					var greyButton = Descendants(simple).OfType<Button>().First(b => b.Text == "Browse…");
					var greyLink = Field<LinkLabel>(simple, "Status");
					string linkWas = greyLink.Text;
					greyLink.Text = "Ready";
					foreach (var greyed in new Control[] { greyButton, greyLink })
					{
						greyed.Enabled = false;
						Assert.IsTrue(GreyPixels(greyed) > 10, $"greyed {greyed.GetType().Name} text is drawn in grey");
						greyed.Enabled = true;
					}
					greyLink.Text = linkWas;

					// Simple's "Change" lights a box in Advanced: the dark fill and an accent outline the box draws.
					advanced.Highlight(AdvancedForm.Section.Weapons);
					var lit = advanced.Highlighted;
					Assert.AreEqual(Theme.Dark.Highlight.ToArgb(), lit.BackColor.ToArgb(), "the lit box's dark fill");
					using (var picture = new Bitmap(lit.Width, lit.Height))
					{
						lit.DrawToBitmap(picture, new Rectangle(Point.Empty, lit.Size));
						var edge = picture.GetPixel(1, lit.Height / 2);
						Assert.IsTrue(Math.Abs(edge.B - Theme.Dark.Accent.B) < 40 && Math.Abs(edge.G - Theme.Dark.Accent.G) < 40, $"the lit box's outline ({edge})");
					}
					advanced.EndHighlight();
					Assert.AreEqual(Theme.Dark.Back.ToArgb(), lit.BackColor.ToArgb(), "back to the window's colour");

					// A popup follows the theme while Simple or Advanced is open, and goes light for Classic.
					using (var popup = new Form())
					{
						popup.Controls.Add(new Label { Text = "x" });
						settings.Look = (int)Look.Simple;
						Theme.AttachPopup(popup);
						Assert.AreEqual(Theme.Dark.Back.ToArgb(), popup.BackColor.ToArgb(), "a popup from Simple is dark");
						settings.Look = (int)Look.Classic;
						Assert.AreEqual(SystemColors.Control.ToArgb(), popup.BackColor.ToArgb(), "light once Classic is open");
						Assert.IsFalse(Theme.IsDarkFor(popup.Controls[0]), "its controls too");
						settings.Look = (int)Look.Advanced;
						Assert.AreEqual(Theme.Dark.Back.ToArgb(), popup.BackColor.ToArgb(), "dark again from Advanced");
					}

					Theme.Set(ThemeChoice.Light);
					ExpectLight("Light");

					// At 175 %: switching still recolours everything, and back.
					Zoom.Set(simple, 175);
					Zoom.Set(advanced, 175);
					lightSimple = Colours(simple);
					lightAdvanced = Colours(advanced);
					Theme.Set(ThemeChoice.Dark);
					ExpectDark("Dark at 175 %");
					Theme.Set(ThemeChoice.Light);
					ExpectLight("Light at 175 %");
					Zoom.Set(simple, 100);
					Zoom.Set(advanced, 100);

					// Match Windows follows the Windows app mode, also when it changes while the app runs.
					Theme.Set(ThemeChoice.MatchWindows);
					Assert.IsFalse(Theme.IsDark, "Windows light");
					windowsDark = true;
					Theme.Refresh();   // what Windows' "app mode changed" message does
					Assert.IsTrue(Theme.IsDark, "Windows dark");
					Assert.AreEqual(Theme.Dark.Back.ToArgb(), simple.BackColor.ToArgb(), "the open window followed");
					windowsDark = false;
					Theme.Refresh();
					Assert.IsFalse(Theme.IsDark, "Windows light again");

					string shots = Environment.GetEnvironmentVariable("IK_THEME_SHOTS");
					if (!string.IsNullOrEmpty(shots)) SaveShots(shots, simple, advanced);
				}
			}
			finally
			{
				// Back to light while the sandbox settings are still in place, so the user's own Theme setting
				// can't leave the next tests dark.
				windowsDark = false;
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		// 1.9.1: a dark tooltip appears at once on a dark background. Windows' fade drew its frames light, so
		// each tip (above all the scan speed list's, one per choice pointed at) flashed white before going dark.
		[TestMethod]
		public void DarkTooltipsDontFadeInLight()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			Theme.WindowsIsDark = () => false;
			try
			{
				AppStartup.PrepareSettings();
				Properties.Settings.Default.Theme = (int)ThemeChoice.Dark;   // the app starts dark
				Theme.Refresh();

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				{
					SimpleLookTests.Bind(simple);
					SimpleLookTests.Bind(advanced);
					var speed = advanced.SpeedTips;
					var tips = new (string, ToolTip, Control)[]
					{
						("Simple", Field<ToolTip>(simple, "tips"), simple),
						("Advanced", Field<ToolTip>(advanced, "tips"), advanced),
						("speed (chosen)", Field<ToolTip>(speed, "current"), Field<ComboBox>(advanced, "ScanSpeed")),
						("speed (pointed at)", Field<ToolTip>(speed, "choice"), Field<ComboBox>(advanced, "ScanSpeed")),
					};
					// As when the windows are first shown: their windows are made after Attach themed them.
					foreach (var (_, _, owner) in tips) { var made = owner.FindForm().Handle; made = owner.Handle; }

					void Expect(bool dark, string when)
					{
						foreach (var (name, tip, _) in tips)
						{
							Assert.AreEqual(dark, tip.OwnerDraw, $"{when}: {name} drawn by the app");
							Assert.AreEqual(!dark, tip.UseFading, $"{when}: {name} fades");
							Assert.AreEqual(!dark, tip.UseAnimation, $"{when}: {name} slides");
							Assert.AreEqual((dark ? Theme.Dark.Surface : SystemColors.Info).ToArgb(), tip.BackColor.ToArgb(), $"{when}: {name} background");
							Assert.AreEqual((dark ? Theme.Dark.Text : SystemColors.InfoText).ToArgb(), tip.ForeColor.ToArgb(), $"{when}: {name} text");
						}
					}

					Expect(true, "started dark");
					Theme.Set(ThemeChoice.Light);
					Expect(false, "Light");
					Theme.Set(ThemeChoice.Dark);
					Expect(true, "Dark again");
				}
			}
			finally
			{
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		// Pixels close to the dark palette's grey text colour in a picture of the control.
		private static int GreyPixels(Control c)
		{
			if (c.Width == 0 || c.Height == 0) c.Size = c.GetPreferredSize(Size.Empty);
			using (var picture = new Bitmap(c.Width, c.Height))
			{
				c.DrawToBitmap(picture, new Rectangle(Point.Empty, c.Size));
				int n = 0;
				for (int x = 0; x < picture.Width; x++)
					for (int y = 0; y < picture.Height; y++)
					{
						var p = picture.GetPixel(x, y);
						if (Math.Abs(p.R - Theme.Dark.Gray.R) < 25 && Math.Abs(p.G - Theme.Dark.Gray.G) < 25 && Math.Abs(p.B - Theme.Dark.Gray.B) < 25) n++;
					}
				return n;
			}
		}

		private static IEnumerable<Control> Descendants(Control c) => new[] { c }.Concat(c.Controls.OfType<Control>().SelectMany(Descendants));

		// Pictures of both looks in both themes, for a person to look at (only when IK_THEME_SHOTS names a folder).
		private static void SaveShots(string folder, Form simple, Form advanced)
		{
			Directory.CreateDirectory(folder);
			foreach (var choice in new[] { ThemeChoice.Dark, ThemeChoice.Light })
			{
				Theme.Set(choice);
				foreach (var form in new[] { simple, advanced })
					using (var picture = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
					{
						form.DrawToBitmap(picture, new Rectangle(Point.Empty, form.ClientSize));
						picture.Save(Path.Combine(folder, $"{form.GetType().Name}-{choice}.png"));
					}
			}
			Theme.Set(ThemeChoice.Light);
		}

		// ---------------------------------------------------------------- 1.10.0 step 4: Gacha Savior themes

		private static bool SetVisible(Control c) =>
			(bool)typeof(Control).GetMethod("GetState", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(c, new object[] { 2 });

		private static Dictionary<string, string> FontFamilies(Control root)
		{
			var all = new Dictionary<string, string>();
			int n = 0;
			void Walk(Control c, string path)
			{
				string key = path + "/" + c.GetType().Name + "#" + (n++);
				all[key] = c.Font.FontFamily.Name;
				foreach (Control child in c.Controls) Walk(child, key);
			}
			Walk(root, "");
			return all;
		}

		private static UpdateResult SampleUpdateResult(bool appNew, bool dataNew) => new UpdateResult
		{
			CheckedAt = new DateTime(2026, 12, 19, 10, 0, 0),
			Current = new Version(1, 10, 0),
			LatestTag = appNew ? "v1.10.1" : "v1.10.0",
			Published = new DateTime(2026, 12, 18),
			Notes = "• Added Gacha Savior themes\n• Fixed a contrast detail\n• Tightened spacing",
			ReleaseUrl = "https://github.com/Randell157/Inventory_Kamera_Fork/releases/latest",
			AssetSize = 24_000_000,
			DataLocal = new Version(7, 3),
			DataRemote = dataNew ? new Version(7, 4) : new Version(7, 3),
		};

		private static ScanReport SampleScanReport() => new ScanReport
		{
			Exported = "Exported: 98 characters, 328 weapons, 1503 artifacts.",
			Files = new List<string> { @"C:\Exports\genshinData_GOOD_2026_12_19_10_00.json", @"C:\Exports\genshinData_currency_2026_12_19_10_00.json" },
			Errors = 2,
			Currency = new Currency { Primogems = 19789, IntertwinedFate = 25, AcquaintFate = 119, Starglitter = 42, Stardust = 50 },
			Since = new List<SinceLastScan.Line>
			{
				SinceLastScan.CompareGood(new DateTime(2026, 12, 3, 19, 33, 0),
					new SinceLastScan.GoodCounts { Characters = 97, Weapons = 328, Artifacts = 1505, Materials = 628 },
					new SinceLastScan.GoodCounts { Characters = 98, Weapons = 328, Artifacts = 1503, Materials = 628 }),
			},
			Now = new DateTime(2026, 12, 19, 10, 0, 0),
		};

		private static int PixelDifferences(string text, Font a, Font b)
		{
			var size = new Size(260, 48);
			using (var bmpA = new Bitmap(size.Width, size.Height))
			using (var bmpB = new Bitmap(size.Width, size.Height))
			{
				using (var g = Graphics.FromImage(bmpA)) { g.Clear(Color.White); TextRenderer.DrawText(g, text, a, new Rectangle(Point.Empty, size), Color.Black, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); }
				using (var g = Graphics.FromImage(bmpB)) { g.Clear(Color.White); TextRenderer.DrawText(g, text, b, new Rectangle(Point.Empty, size), Color.Black, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); }
				int diff = 0;
				for (int x = 0; x < size.Width; x++)
					for (int y = 0; y < size.Height; y++)
						if (bmpA.GetPixel(x, y).ToArgb() != bmpB.GetPixel(x, y).ToArgb()) diff++;
				return diff;
			}
		}

		[TestMethod]
		public void EveryGachaSaviorPairMeetsWcagAa()
		{
			foreach (var p in new[] { Theme.Palettes.GachaSaviorLight, Theme.Palettes.GachaSaviorDark })
			{
				var pairs = Theme.ContrastPairsFor(p).ToList();
				Assert.AreEqual(53, pairs.Count, $"{p.Name} pair count");
				foreach (var (what, text, back, minRatio) in pairs)
				{
					double ratio = Contrast(text, back);
					Assert.IsTrue(ratio >= minRatio, $"{p.Name} — {what}: {ratio:0.00}:1 < {minRatio:0.0}:1");
				}
			}
		}

		[TestMethod]
		public void ThemeChoiceHandlesAllFiveValuesAndUpgradesSafely()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			try
			{
				AppStartup.PrepareSettings();
				Assert.AreEqual(ThemeChoice.MatchWindows, Theme.Stored(-1, hadSettings: false));
				Assert.AreEqual(ThemeChoice.Light, Theme.Stored(-1, hadSettings: true));
				for (int i = 0; i <= 4; i++)
					Assert.AreEqual((ThemeChoice)i, Theme.Stored(i, hadSettings: true));
				Assert.AreEqual(ThemeChoice.Light, Theme.Stored(5, hadSettings: true));
				Assert.AreEqual(ThemeChoice.Light, Theme.Stored(99, hadSettings: true));

				Assert.AreEqual("Light", Theme.MenuText(ThemeChoice.Light));
				Assert.AreEqual("Dark", Theme.MenuText(ThemeChoice.Dark));
				Assert.AreEqual("Match Windows", Theme.MenuText(ThemeChoice.MatchWindows));
				Assert.AreEqual("Gacha Savior light", Theme.MenuText(ThemeChoice.GachaSaviorLight));
				Assert.AreEqual("Gacha Savior dark", Theme.MenuText(ThemeChoice.GachaSaviorDark));

				Assert.IsNull(Theme.Resolve(ThemeChoice.Light, windowsDark: true));
				Assert.AreSame(Theme.Palettes.WinDark, Theme.Resolve(ThemeChoice.Dark, windowsDark: false));
				Assert.IsNull(Theme.Resolve(ThemeChoice.MatchWindows, windowsDark: false));
				Assert.AreSame(Theme.Palettes.WinDark, Theme.Resolve(ThemeChoice.MatchWindows, windowsDark: true));
				Assert.AreSame(Theme.Palettes.GachaSaviorLight, Theme.Resolve(ThemeChoice.GachaSaviorLight, windowsDark: true));
				Assert.AreSame(Theme.Palettes.GachaSaviorDark, Theme.Resolve(ThemeChoice.GachaSaviorDark, windowsDark: false));

				Assert.IsFalse(Theme.IsDarkFor(ThemeChoice.GachaSaviorLight, windowsDark: true));
				Assert.IsTrue(Theme.IsDarkFor(ThemeChoice.GachaSaviorDark, windowsDark: false));

				foreach (var look in new[] { Look.Simple, Look.Advanced, Look.Classic })
				{
					using (var form = new Form())
					{
						var view = LookMenu.Build(look, form);
						var theme = view.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "Theme");
						Assert.IsNotNull(theme, $"{look}: Theme submenu present");
						var labels = theme.DropDownItems.Cast<ToolStripItem>()
							.Select(i => i is ToolStripSeparator ? "—" : i.Text).ToArray();
						string expectedDark = look == Look.Classic ? "Dark (Simple and Advanced only)" : "Dark";
						CollectionAssert.AreEqual(
							new[] { "Light", expectedDark, "Match Windows", "—", "Gacha Savior light", "Gacha Savior dark" },
							labels, $"{look}: Theme submenu items");
						var items = theme.DropDownItems.OfType<ToolStripMenuItem>().ToDictionary(i => (ThemeChoice)i.Tag);
						Assert.AreEqual(look != Look.Classic, items[ThemeChoice.Dark].Enabled, $"{look}: Dark enabled state");
						Assert.IsTrue(items[ThemeChoice.Light].Enabled, $"{look}: Light enabled");
						Assert.IsTrue(items[ThemeChoice.MatchWindows].Enabled, $"{look}: Match Windows enabled");
						Assert.IsTrue(items[ThemeChoice.GachaSaviorLight].Enabled, $"{look}: Gacha Savior light enabled");
						Assert.IsTrue(items[ThemeChoice.GachaSaviorDark].Enabled, $"{look}: Gacha Savior dark enabled");
					}
				}

				// 1.10.2 Step 4b: a saved Dark theme shows Light ticked in Classic (not the greyed Dark item),
				// and stays saved when returning to Simple or Advanced.
				Theme.Set(ThemeChoice.Dark);
				Assert.AreEqual(ThemeChoice.Dark, Theme.Choice);
				Assert.IsTrue(Theme.IsDark);
				using (var classic = new Form())
				{
					Theme.AttachClassic(classic);
					var view = LookMenu.Build(Look.Classic, classic);
					var theme = view.DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == "Theme");
					theme.ShowDropDown();
					try
					{
						var lightItem = theme.DropDownItems.OfType<ToolStripMenuItem>().First(i => (ThemeChoice)i.Tag == ThemeChoice.Light);
						var darkItem = theme.DropDownItems.OfType<ToolStripMenuItem>().First(i => (ThemeChoice)i.Tag == ThemeChoice.Dark);
						Assert.IsTrue(lightItem.Checked, "Classic: Light is shown ticked when Dark is saved");
						Assert.IsFalse(darkItem.Enabled, "Classic: Dark stays disabled when opened");
						Assert.IsFalse(darkItem.Checked, "Classic: greyed Dark is not ticked");
						Assert.AreEqual(ThemeChoice.Dark, Theme.Choice, "Classic does not overwrite saved Dark");
						Assert.IsNull(Theme.PaletteFor(classic), "Classic stays light under Dark");
					}
					finally { theme.HideDropDown(); }
				}
				using (var simple = new Form())
				{
					Theme.Attach(simple);
					Assert.AreEqual(ThemeChoice.Dark, Theme.Choice, "Dark stays saved after visiting Classic");
					Assert.AreSame(Theme.Palettes.WinDark, Theme.PaletteFor(simple), "Simple is still dark after visiting Classic");
				}

				// Swatch placement stays inside the visible drop-down width when item padding overshoots it.
				Assert.AreEqual(182, ZoomMenuRenderer.SwatchLeft(itemWidth: 200, itemLeft: 1, stripClientWidth: 210, swatchSize: 10));
				Assert.AreEqual(191, ZoomMenuRenderer.SwatchLeft(itemWidth: 226, itemLeft: 1, stripClientWidth: 210, swatchSize: 10));
			}
			finally
			{
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
			}
		}

		[System.Runtime.InteropServices.DllImport("gdi32.dll")]
		private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

		[System.Runtime.InteropServices.DllImport("gdi32.dll")]
		private static extern bool DeleteObject(IntPtr obj);

		[System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
		private static extern int GetTextFaceW(IntPtr hdc, int count, System.Text.StringBuilder face);

		private static string GdiFaceName(Font font)
		{
			using (var bmp = new Bitmap(10, 10))
			using (var g = Graphics.FromImage(bmp))
			{
				var hdc = g.GetHdc();
				var hFont = font.ToHfont();
				var old = SelectObject(hdc, hFont);
				try
				{
					var sb = new System.Text.StringBuilder(128);
					GetTextFaceW(hdc, sb.Capacity, sb);
					return sb.ToString();
				}
				finally
				{
					SelectObject(hdc, old);
					DeleteObject(hFont);
					g.ReleaseHdc(hdc);
				}
			}
		}

		[TestMethod]
		public void PrivateFontsLoadAndRenderViaGdiWithFallback()
		{
			string tempEmpty = Path.Combine(Path.GetTempPath(), "IK_EmptyFonts_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(tempEmpty);
			try
			{
				ThemeFonts.FolderForTests = null;
				ThemeFonts.ReloadForTests();
				Assert.IsTrue(ThemeFonts.Loaded, "bundled fonts loaded");
				Assert.IsNotNull(ThemeFonts.HeadingFamily, "heading family loaded");
				Assert.AreEqual("Cinzel", ThemeFonts.HeadingFamily.Name);
				Assert.IsNotNull(ThemeFonts.BodyFamily, "body family loaded");
				Assert.AreEqual("Nunito Sans", ThemeFonts.BodyFamily.Name);

				var gsHeading = ThemeFonts.Heading(11f);
				var gsBody = ThemeFonts.Body(9f);
				var gsBodyBold = ThemeFonts.Body(9f, FontStyle.Bold);
				Assert.AreEqual("Cinzel", GdiFaceName(gsHeading), "Win32 GDI resolves Cinzel");
				Assert.AreEqual("Nunito Sans", GdiFaceName(gsBody), "Win32 GDI resolves Nunito Sans");
				Assert.AreEqual("Nunito Sans", GdiFaceName(gsBodyBold), "Win32 GDI resolves Nunito Sans Bold");

				using (var segoeHeading = new Font("Segoe UI", 11f, FontStyle.Bold))
				using (var arialHeading = new Font("Arial", 11f, FontStyle.Bold))
				using (var segoeBody = new Font("Segoe UI", 9f, FontStyle.Regular))
				using (var arialBody = new Font("Arial", 9f, FontStyle.Regular))
				{
					Assert.IsTrue(PixelDifferences("What to scan 123", gsHeading, segoeHeading) > 50, "GDI heading differs from Segoe UI Bold");
					Assert.IsTrue(PixelDifferences("What to scan 123", gsHeading, arialHeading) > 50, "GDI heading differs from Arial Bold");
					Assert.IsTrue(PixelDifferences("What to scan 123", gsBody, segoeBody) > 50, "GDI body differs from Segoe UI Regular");
					Assert.IsTrue(PixelDifferences("What to scan 123", gsBody, arialBody) > 50, "GDI body differs from Arial Regular");
				}

				ThemeFonts.FolderForTests = tempEmpty;
				ThemeFonts.ReloadForTests();
				Assert.IsFalse(ThemeFonts.Loaded, "missing folder falls back");
				var fallbackHeading = ThemeFonts.Heading(10f);
				var fallbackBody = ThemeFonts.Body(9f);
				Assert.IsNotNull(fallbackHeading);
				Assert.IsNotNull(fallbackBody);
				Assert.IsTrue(fallbackHeading.FontFamily.Name == "Segoe UI" || fallbackHeading.FontFamily.Name == FontFamily.GenericSansSerif.Name,
					$"fallback heading font: {fallbackHeading.FontFamily.Name}");
				Assert.IsTrue(fallbackBody.FontFamily.Name == "Segoe UI" || fallbackBody.FontFamily.Name == FontFamily.GenericSansSerif.Name,
					$"fallback body font: {fallbackBody.FontFamily.Name}");
			}
			finally
			{
				ThemeFonts.FolderForTests = null;
				ThemeFonts.ReloadForTests();
				try { Directory.Delete(tempEmpty, true); } catch (IOException) { }
			}
		}

		[TestMethod]
		public void GachaSaviorThemesRecolourAllLooksAndPopupsAndLightRestoresEverything()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			Theme.WindowsIsDark = () => false;
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				settings.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Assert.IsNull(ScanPresets.SaveAs(settings, "Weekly"));
				ScanPresets.Apply(ScanPresets.Find(settings, "Weekly"), settings);
				settings.NumOfCharToScan = 4;   // enables Advanced toolbar Save & Delete

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					SimpleLookTests.Bind(simple);
					SimpleLookTests.Bind(advanced);
					SimpleLookTests.Bind(classic);

					var lightSimple = Colours(simple);
					var lightAdvanced = Colours(advanced);
					var lightClassic = Colours(classic);
					var lightSimpleFonts = FontFamilies(simple);
					var lightAdvancedFonts = FontFamilies(advanced);
					var lightClassicFonts = FontFamilies(classic);

					void CheckGachaSavior(ThemeChoice choice, ThemePalette p)
					{
						Theme.Set(choice);
						string when = Theme.MenuText(choice);
						foreach (var form in new Form[] { simple, advanced })
						{
							string name = form.GetType().Name;
							Assert.AreEqual(p.Back.ToArgb(), form.BackColor.ToArgb(), $"{when}: {name} BackColor");
							Assert.AreEqual(p.Text.ToArgb(), form.ForeColor.ToArgb(), $"{when}: {name} ForeColor");
							Assert.AreEqual(p.MenuBack.ToArgb(), form.MainMenuStrip.BackColor.ToArgb(), $"{when}: {name} MenuBack");
							foreach (ToolStripDropDownItem item in form.MainMenuStrip.Items.OfType<ToolStripDropDownItem>())
							{
								Assert.AreEqual(p.MenuDrop.ToArgb(), item.DropDown.BackColor.ToArgb(), $"{when}: {name} {item.Text} DropDown BackColor");
								Assert.AreEqual(p.Text.ToArgb(), item.DropDown.ForeColor.ToArgb(), $"{when}: {name} {item.Text} DropDown ForeColor");
							}
							Assert.AreEqual("Nunito Sans", form.Font.FontFamily.Name, $"{when}: {name} body font");
							Assert.IsNotNull(form.MainMenuStrip.Items.Find(UpdateMark.ButtonName, false).FirstOrDefault(), $"{when}: {name} UpdateMark button present");
							var scan = Field<Button>(form, "scan");
							bool wasEnabled = scan.Enabled;
							scan.Enabled = true;
							Assert.AreEqual(p.Primary.ToArgb(), scan.BackColor.ToArgb(), $"{when}: {name} Scan BackColor");
							Assert.AreEqual(p.PrimaryText.ToArgb(), scan.ForeColor.ToArgb(), $"{when}: {name} Scan ForeColor");
							scan.Enabled = false;
							Assert.AreEqual(p.ButtonOff.ToArgb(), scan.BackColor.ToArgb(), $"{when}: {name} disabled Scan BackColor");
							Assert.AreEqual(p.DisabledText.ToArgb(), scan.ForeColor.ToArgb(), $"{when}: {name} disabled Scan ForeColor");
							Assert.AreEqual(1, scan.FlatAppearance.BorderSize, $"{when}: {name} disabled Scan border size");
							Assert.AreEqual(p.Border.ToArgb(), scan.FlatAppearance.BorderColor.ToArgb(), $"{when}: {name} disabled Scan border color");
							scan.Enabled = wasEnabled;
						}

						foreach (var line in new[] { simple.WeaponsLine, simple.ArtifactsLine, simple.CharactersLine })
							Assert.AreEqual(AdvancedText.StarTextFont, line.Font.FontFamily.Name, $"{when}: {line.Name} keeps Segoe UI Symbol");

						// Advanced toolbar Save/Delete outlined; static helper hints in Gray.
						var saveBtn = advanced.Presets.SaveButton;
						var deleteBtn = advanced.Presets.DeleteButton;
						Assert.AreEqual(1, saveBtn.FlatAppearance.BorderSize, $"{when}: toolbar Save outlined");
						Assert.AreEqual(p.ButtonBack.ToArgb(), saveBtn.BackColor.ToArgb(), $"{when}: enabled Save ButtonBack");
						Assert.AreEqual(1, deleteBtn.FlatAppearance.BorderSize, $"{when}: toolbar Delete outlined");
						Assert.AreEqual(p.ButtonBack.ToArgb(), deleteBtn.BackColor.ToArgb(), $"{when}: enabled Delete ButtonBack");
						saveBtn.Enabled = false;
						deleteBtn.Enabled = false;
						Assert.AreEqual(p.ButtonOff.ToArgb(), saveBtn.BackColor.ToArgb(), $"{when}: disabled Save ButtonOff");
						Assert.AreEqual(p.ButtonOff.ToArgb(), deleteBtn.BackColor.ToArgb(), $"{when}: disabled Delete ButtonOff");
						saveBtn.Enabled = true;
						deleteBtn.Enabled = true;

						foreach (var note in new[]
						{
							Field<Label>(advanced, "scanSpeedHint"),
							advanced.WeaponLevelNote,
							advanced.ArtifactLevelNote,
							Field<Label>(advanced, "obtainDatesHint"),
							Field<Label>(advanced, "currencyHint"),
						})
							Assert.AreEqual(p.Gray.ToArgb(), note.ForeColor.ToArgb(), $"{when}: static hint {note.Name} uses Gray");

						// Classic takes Gacha Savior colours only and keeps Microsoft Sans Serif.
						Assert.AreEqual(p.Back.ToArgb(), classic.BackColor.ToArgb(), $"{when}: Classic BackColor");
						var panel = Field<Panel>(classic, "ScannerOutput_Panel");
						Assert.AreEqual(p.ClassicPanel.ToArgb(), panel.BackColor.ToArgb(), $"{when}: Classic panel");
						Assert.AreEqual(p.ClassicPanelText.ToArgb(), Field<Label>(classic, "Character_Label").ForeColor.ToArgb(), $"{when}: Classic panel text");
						Assert.AreEqual(p.ClassicPanelLink.ToArgb(), Field<LinkLabel>(classic, "IssuesPage_Label").LinkColor.ToArgb(), $"{when}: Classic panel link");
						Assert.AreEqual(p.ClassicErrorLabel.ToArgb(), Field<Label>(classic, "ErrorLog_Label").ForeColor.ToArgb(), $"{when}: Classic error label");
						Assert.AreEqual("Microsoft Sans Serif", classic.Font.FontFamily.Name, $"{when}: Classic keeps Microsoft Sans Serif");
						CollectionAssert.AreEquivalent(lightClassicFonts.ToList(), FontFamilies(classic).ToList(), $"{when}: Classic fonts unchanged");

						// Popups follow Gacha Savior with Simple, Advanced, AND Classic.
						foreach (var look in new[] { Look.Simple, Look.Advanced, Look.Classic })
						{
							settings.Look = (int)look;
							var report = SampleScanReport();
							using (var complete = new ScanCompleteWindow(report))
							using (var updates = new UpdatesForm(() => System.Threading.Tasks.Task.FromResult(SampleUpdateResult(true, true)), _ => System.Threading.Tasks.Task.FromResult((true, "")), () => new DateTime(2026, 12, 19, 10, 0, 0)))
							using (var prompt = new UpdatePrompt(SampleUpdateResult(true, true), true, true))
							using (var saveAs = PresetDialog.ForSaveAs())
							using (var delete = PresetDialog.ForDelete("Weekly"))
							using (var execs = new ui.ExecutablesForm())
							{
								foreach (var popup in new Form[] { complete, updates, prompt, saveAs, delete, execs })
								{
									Assert.AreSame(p, Theme.PaletteFor(popup), $"{when}/{look}: {popup.GetType().Name} palette");
									Assert.AreEqual("Nunito Sans", popup.Font.FontFamily.Name, $"{when}/{look}: {popup.GetType().Name} body font");
								}
								Assert.AreEqual(p.DeleteFill.ToArgb(), delete.Ok.BackColor.ToArgb(), $"{when}/{look}: Delete dialog keeps solid fill");
								Assert.AreEqual(p.DeleteText.ToArgb(), delete.Ok.ForeColor.ToArgb(), $"{when}/{look}: Delete dialog text");
								saveAs.NameBox.Text = "Weekly";
								Assert.IsFalse(saveAs.TryAccept());
								Assert.IsFalse(saveAs.Ok.Enabled, $"{when}/{look}: Name taken disables Save");
								saveAs.NameBox.Text = "FreshName";
								Assert.IsTrue(saveAs.Ok.Enabled, $"{when}/{look}: editing re-enables Save");

								var colored = Descendants(complete).OfType<ColoredLine>().First();
								Assert.AreEqual(p.Ok.ToArgb(), colored.ColorFor(true).ToArgb(), $"{when}/{look}: ColoredLine up");
								Assert.AreEqual(p.Error.ToArgb(), colored.ColorFor(false).ToArgb(), $"{when}/{look}: ColoredLine down");
								var pullHeading = Descendants(complete).OfType<Label>().First(l => l.Text.Contains("pulls available"));
								StringAssert.StartsWith(pullHeading.Font.FontFamily.Name, "Cinzel", $"{when}/{look}: ScanComplete pulls headline Cinzel");
								var errLink = Descendants(complete).OfType<LinkLabel>().FirstOrDefault(l => l.Text == report.ErrorText);
								Assert.IsNotNull(errLink, $"{when}/{look}: ScanComplete error line is a LinkLabel");
							}
						}
						settings.Look = (int)Look.Simple;
					}

					CheckGachaSavior(ThemeChoice.GachaSaviorDark, Theme.Palettes.GachaSaviorDark);
					CheckGachaSavior(ThemeChoice.GachaSaviorLight, Theme.Palettes.GachaSaviorLight);

					// Under plain Dark: Classic stays completely light, and popups stay light with Classic open.
					Theme.Set(ThemeChoice.Dark);
					CollectionAssert.AreEquivalent(lightClassic.ToList(), Colours(classic).ToList(), "Dark: Classic stays light");
					CollectionAssert.AreEquivalent(lightClassicFonts.ToList(), FontFamilies(classic).ToList(), "Dark: Classic fonts untouched");
					settings.Look = (int)Look.Classic;
					using (var popup = new ScanCompleteWindow(SampleScanReport()))
						Assert.IsNull(Theme.PaletteFor(popup), "Dark + Classic: popup stays light");
					settings.Look = (int)Look.Simple;

					// Back to Light: every colour and font family matches the original snapshot.
					Theme.Set(ThemeChoice.Light);
					foreach (var (name, before, after) in new[]
					{
						("Simple", lightSimple, Colours(simple)),
						("Advanced", lightAdvanced, Colours(advanced)),
						("Classic", lightClassic, Colours(classic)),
					})
						foreach (var kv in before)
							Assert.AreEqual(kv.Value, after.TryGetValue(kv.Key, out var now) ? now : "(gone)", $"Light restore colours {name}: {kv.Key}");

					CollectionAssert.AreEquivalent(lightSimpleFonts.ToList(), FontFamilies(simple).ToList(), "Light restore Simple fonts");
					CollectionAssert.AreEquivalent(lightAdvancedFonts.ToList(), FontFamilies(advanced).ToList(), "Light restore Advanced fonts");
					CollectionAssert.AreEquivalent(lightClassicFonts.ToList(), FontFamilies(classic).ToList(), "Light restore Classic fonts");
				}
			}
			finally
			{
				Properties.Settings.Default.Look = (int)Look.Simple;
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		[TestMethod]
		public void GachaSaviorFitsAllLooksAndDialogsAt100_175_300AndSurvivesZoomRoundTrip()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			Theme.WindowsIsDark = () => false;
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				settings.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Assert.IsNull(ScanPresets.SaveAs(settings, "Mine"));
				Assert.IsNull(ScanPresets.SaveAs(settings, new string('W', ScanPresets.MaxNameLength)));
				ScanPresets.Apply(ScanPresets.Find(settings, "Mine"), settings);
				settings.NumOfCharToScan = 4;

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					SimpleLookTests.Bind(simple);
					SimpleLookTests.Bind(advanced);
					SimpleLookTests.Bind(classic);

					Assert.AreEqual(new Size(344, 556), simple.ClientSize, "Simple 100% size");
					Assert.AreEqual(new Size(864, 561), advanced.ClientSize, "Advanced 100% size");
					Assert.AreEqual(175, Zoom.Usable(300, Zoom.Measure(simple), new Rectangle(0, 0, 1920, 1032)), "Simple fits 175% on 1080p");
					Assert.AreEqual(175, Zoom.Usable(300, Zoom.Measure(advanced), new Rectangle(0, 0, 1920, 1032)), "Advanced fits 175% on 1080p");

					foreach (var theme in new[] { ThemeChoice.GachaSaviorLight, ThemeChoice.GachaSaviorDark })
					{
						Theme.Set(theme);
						string tName = Theme.MenuText(theme);
						foreach (int zoom in new[] { 100, 175, 300 })
						{
							foreach (var (form, picker) in new (Form, PresetPicker)[] { (simple, simple.Presets), (advanced, advanced.Presets) })
							{
								Zoom.Set(form, zoom);
								string at = $"{form.GetType().Name} {zoom}% {tName}";
								var group = picker.Box.Parent;
								var inside = new Rectangle(Point.Empty, group.Size);
								var row = new Control[] { picker.Caption, picker.Box, picker.More, picker.SaveAsButton, picker.SaveButton, picker.ResetButton, picker.RenameButton, picker.DeleteButton }.Where(c => c != null).ToList();
								foreach (var c in row)
								{
									Assert.IsTrue(inside.Contains(c.Bounds), $"{at}: {c.Text} {c.Bounds} inside {group.Size}");
									foreach (Control other in group.Controls)
										if (other != c && SetVisible(other))
											Assert.IsFalse(c.Bounds.IntersectsWith(other.Bounds), $"{at}: {c.Text} {c.Bounds} over {other.Text} {other.Bounds}");
								}
								for (int i = 1; i < row.Count; i++)
									Assert.IsTrue(row[i - 1].Right <= row[i].Left, $"{at}: {row[i - 1].Text} before {row[i].Text}");
								foreach (var button in row.OfType<Button>())
								{
									int need = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty, TextFormatFlags.SingleLine).Width;
									int pad = button == picker.SaveAsButton || button == picker.SaveButton
										? (int)Math.Ceiling(12 * zoom / 100.0)
										: 4;
									Assert.IsTrue(need + pad <= button.Width, $"{at}: \"{button.Text}\" needs {need}+{pad} px, button {button.Width}");
								}
								var expectedClient = form == simple
									? new Rectangle(0, 0, 344 * zoom / 100, 556 * zoom / 100)
									: new Rectangle(0, 0, 864 * zoom / 100, 561 * zoom / 100);
								foreach (var g in form.Controls.OfType<GroupBox>())
								{
									var limit = zoom <= 175 ? form.ClientRectangle : expectedClient;
									Assert.IsTrue(limit.Contains(g.Bounds), $"{at}: group {g.Text} {g.Bounds} inside window {limit}");
									foreach (var other in form.Controls.OfType<GroupBox>())
										Assert.IsTrue(g == other || !g.Bounds.IntersectsWith(other.Bounds), $"{at}: group {g.Text} overlaps {other.Text}");
								}
							}

							var bar = classic.MainMenuStrip ?? classic.Controls.OfType<MenuStrip>().First();
							if (zoom == 100 || zoom == Zoom.Usable(300, Zoom.Measure(classic), new Rectangle(0, 0, 1920, 1032)))
							{
								Zoom.Set(classic, zoom);
								bar.PerformLayout();
								Assert.IsTrue(bar.Items.Cast<ToolStripItem>().All(i => !i.Available || i.Placement == ToolStripItemPlacement.Main), $"{tName} Classic {zoom}%: menu bar items fit");
								Assert.IsTrue(classic.Presets.Bounds.Right <= bar.Width, $"{tName} Classic {zoom}%: preset item fits");
							}

							// UpdatesForm (both app-new and up-to-date states).
							foreach (bool isNew in new[] { true, false })
							{
								var res = SampleUpdateResult(appNew: isNew, dataNew: isNew);
								using (var w = new UpdatesForm(() => System.Threading.Tasks.Task.FromResult(res), _ => System.Threading.Tasks.Task.FromResult((true, "")), () => new DateTime(2026, 12, 19, 10, 0, 0)))
								{
									SimpleLookTests.Bind(w);
									w.ShowResult(res);
									Zoom.Apply(w, zoom);
									string at = $"UpdatesForm({(isNew ? "new" : "current")}) {zoom}% {tName}";
									var appHeading = Field<Label>(w, "appHeading");
									Assert.IsTrue(w.AppBadge.Left >= appHeading.Left + appHeading.PreferredWidth, $"{at}: AppBadge clears heading ({w.AppBadge.Left} vs {appHeading.Left + appHeading.PreferredWidth})");
									if (!isNew)
									{
										int linkEnd = w.DownloadAgain.Left + w.DownloadAgain.PreferredWidth;
										Assert.IsTrue(linkEnd <= w.DownloadAgainNote.Left, $"{at}: DownloadAgain ({linkEnd}) clears note ({w.DownloadAgainNote.Left})");
										int noteWidth = TextRenderer.MeasureText(w.DownloadAgainNote.Text, w.DownloadAgainNote.Font).Width;
										Assert.IsTrue(w.DownloadAgainNote.Left + noteWidth <= w.DownloadAgainNote.Parent.ClientSize.Width, $"{at}: DownloadAgainNote fits inside box");
									}
									foreach (var b in Descendants(w).OfType<Button>().Where(SetVisible))
										Assert.IsTrue(TextRenderer.MeasureText(b.Text, b.Font).Width <= b.Width, $"{at}: button \"{b.Text}\" fits ({b.Width})");
								}
							}

							// UpdatePrompt, ScanCompleteWindow, and all 5 PresetDialogs.
							var standard = ScanPresets.BuiltIns(settings)[0];
							var own = ScanPresets.Find(settings, new string('W', ScanPresets.MaxNameLength));
							var dialogs = new List<Func<Form>>
							{
								() => new UpdatePrompt(SampleUpdateResult(true, true), true, true),
								() => new ScanCompleteWindow(SampleScanReport()),
								() => PresetDialog.ForSaveAs(),
								() => PresetDialog.ForRename(own.Name),
								() => PresetDialog.ForDelete("Weekly"),
								() => PresetDialog.ForSwitch(standard, "Genshin Optimizer"),
								() => PresetDialog.ForSwitch(own, "Genshin Optimizer"),
							};
							foreach (var make in dialogs)
								using (var d = make())
								{
									Zoom.Apply(d, zoom);
									SimpleLookTests.Bind(d);
									if (d is PresetDialog pd && pd.NameBox != null) { pd.NameBox.Text = "standard scan"; pd.TryAccept(); }
									string at = $"{d.Text} {zoom}% {tName}";
									var visible = Descendants(d).Where(c => c != d && !(c is Panel) && SetVisible(c)).ToList();
									foreach (var c in visible)
									{
										var rc = d.RectangleToClient(c.Parent.RectangleToScreen(c.Bounds));
										Assert.IsTrue(d.ClientRectangle.Contains(rc), $"{at}: {c.GetType().Name} \"{c.Text}\" {rc} inside {d.ClientSize}");
										if (c is Button button)
											Assert.IsTrue(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{at}: \"{button.Text}\" fits ({button.Width})");
									}
									foreach (var parent in new Control[] { d }.Concat(Descendants(d).OfType<Panel>()))
									{
										var kids = parent.Controls.Cast<Control>().Where(c => !(c is Panel) && SetVisible(c)).ToList();
										for (int i = 0; i < kids.Count; i++)
											for (int j = i + 1; j < kids.Count; j++)
												Assert.IsFalse(kids[i].Bounds.IntersectsWith(kids[j].Bounds), $"{at}: \"{kids[i].Text}\" {kids[i].Bounds} overlaps \"{kids[j].Text}\" {kids[j].Bounds}");
									}
								}
						}
						Zoom.Set(simple, 100);
						Zoom.Set(advanced, 100);
						Zoom.Set(classic, 100);
					}

					// Round-trip 1: start 100% Light -> GS Dark -> 175% -> GS Light -> 100% -> Light.
					Theme.Set(ThemeChoice.Light);
					var baseSimple = Colours(simple);
					var baseAdvanced = Colours(advanced);
					Theme.Set(ThemeChoice.GachaSaviorDark);
					Zoom.Set(simple, 175);
					Zoom.Set(advanced, 175);
					Assert.AreEqual(15.75F, advanced.Presets.SaveButton.Font.Size, 0.05F, "Round-trip 1 GS Dark 175% SaveButton font size");
					Theme.Set(ThemeChoice.GachaSaviorLight);
					Zoom.Set(simple, 100);
					Zoom.Set(advanced, 100);
					Assert.AreEqual(9F, advanced.Presets.SaveButton.Font.Size, 0.05F, "Round-trip 1 GS Light 100% SaveButton font size");
					Theme.Set(ThemeChoice.Light);
					Assert.AreEqual(new Size(344, 556), simple.ClientSize);
					Assert.AreEqual(new Size(864, 561), advanced.ClientSize);
					Assert.AreEqual("Segoe UI", simple.Font.FontFamily.Name);
					Assert.AreEqual("Segoe UI", advanced.Font.FontFamily.Name);
					Assert.AreEqual(9F, simple.Font.Size, 0.01F);
					Assert.AreEqual(9F, advanced.Font.Size, 0.01F);
					Assert.AreEqual("Segoe UI", advanced.Presets.SaveButton.Font.FontFamily.Name, "Round-trip 1 SaveButton restored Segoe UI");
					Assert.AreEqual(9F, advanced.Presets.SaveButton.Font.Size, 0.05F, "Round-trip 1 SaveButton restored 9pt");
					CollectionAssert.AreEquivalent(baseSimple.ToList(), Colours(simple).ToList(), "Round-trip 1 Simple colours");
					CollectionAssert.AreEquivalent(baseAdvanced.ToList(), Colours(advanced).ToList(), "Round-trip 1 Advanced colours");
				}

				// Round-trip 2: first Zoom.Set happens while Gacha Savior dark is already active -> Light -> 100%.
				Theme.Set(ThemeChoice.GachaSaviorDark);
				using (var simple2 = new SimpleForm())
				using (var advanced2 = new AdvancedForm())
				using (var updates2 = new UpdatesForm(() => System.Threading.Tasks.Task.FromResult(SampleUpdateResult(true, true)), _ => System.Threading.Tasks.Task.FromResult((true, "")), () => new DateTime(2026, 12, 19, 10, 0, 0)))
				{
					SimpleLookTests.Bind(simple2);
					SimpleLookTests.Bind(advanced2);
					SimpleLookTests.Bind(updates2);
					updates2.ShowResult(SampleUpdateResult(true, true));
					StringAssert.StartsWith(updates2.AppLatest.Font.FontFamily.Name, "Nunito Sans", "UpdatesForm AppLatest uses Nunito Sans in GS Dark");
					Zoom.Set(simple2, 175);
					Zoom.Set(advanced2, 175);
					Theme.Set(ThemeChoice.Light);
					Zoom.Set(simple2, 100);
					Zoom.Set(advanced2, 100);
					Assert.AreEqual("Segoe UI", simple2.Font.FontFamily.Name, "Round-trip 2 Simple restored Segoe UI");
					Assert.AreEqual("Segoe UI", advanced2.Font.FontFamily.Name, "Round-trip 2 Advanced restored Segoe UI");
					Assert.AreEqual(9F, simple2.Font.Size, 0.01F);
					Assert.AreEqual(9F, advanced2.Font.Size, 0.01F);
					Assert.AreEqual("Segoe UI", advanced2.Presets.SaveButton.Font.FontFamily.Name, "Round-trip 2 SaveButton restored Segoe UI");
					Assert.AreEqual(9F, advanced2.Presets.SaveButton.Font.Size, 0.05F, "Round-trip 2 SaveButton restored 9pt");
					Assert.AreEqual("Segoe UI", updates2.AppLatest.Font.FontFamily.Name, "UpdatesForm AppLatest restored Segoe UI");
					Assert.IsTrue(updates2.AppLatest.Font.Bold, "UpdatesForm AppLatest stays Bold");
					Assert.AreEqual("Segoe UI", updates2.DataNewest.Font.FontFamily.Name, "UpdatesForm DataNewest restored Segoe UI");
					Assert.IsTrue(updates2.DataNewest.Font.Bold, "UpdatesForm DataNewest stays Bold");
				}
			}
			finally
			{
				Properties.Settings.Default.Look = (int)Look.Simple;
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		[TestMethod]
		public void ClassicDisabledLabelsReadInGachaSaviorDarkAndFileLocationClearsArtifactPages()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var windowsWas = Theme.WindowsIsDark;
			Theme.WindowsIsDark = () => false;
			try
			{
				var settings = Properties.Settings.Default;
				settings.ScanWeapons = false;
				settings.ScanArtifacts = false;
				settings.ScanCharacters = false;
				settings.ReadObtainDates = true;
				settings.Look = (int)Look.Classic;
				Theme.Set(ThemeChoice.GachaSaviorDark);

				using (var classic = new MainForm())
				{
					SimpleLookTests.Bind(classic);
					classic.ShowSections();

					Label Field(string name) => (Label)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(classic);
					var pages = Field("SortByObtained");
					var fileLoc = Field("FileLocation_Label");
					var man2 = Field("label7");
					var weaponRarity = Field("label2");

					Assert.IsFalse(weaponRarity.Enabled, "unticked weapons disables its label");
					Assert.IsFalse(pages.Enabled, "unticked artifacts disables its label");

					// Render disabled Classic label under Gacha Savior dark: must draw bright theme Gray pixels, not near-black.
					var expectedGray = Theme.Palettes.GachaSaviorDark.Gray;
					using (var bmp = new Bitmap(Math.Max(1, weaponRarity.Width), Math.Max(1, weaponRarity.Height)))
					{
						weaponRarity.DrawToBitmap(bmp, new Rectangle(Point.Empty, bmp.Size));
						int grayPixels = 0;
						for (int y = 0; y < bmp.Height; y++)
							for (int x = 0; x < bmp.Width; x++)
							{
								var px = bmp.GetPixel(x, y);
								if (Math.Abs(px.R - expectedGray.R) <= 25 && Math.Abs(px.G - expectedGray.G) <= 25 && Math.Abs(px.B - expectedGray.B) <= 25)
									grayPixels++;
							}
						Assert.IsTrue(grayPixels > 20, $"disabled Classic label should paint in Gacha Savior dark Gray ({expectedGray}), found {grayPixels} matching pixels");
					}

					// At every zoom (including round-trip back to 100%), Classic's labels must clear their neighbouring controls.
					Control Ctrl(string name) => (Control)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(classic);
					var pairs = new[] {
						(Field("label2"), Ctrl("WeaponRarityControl"), "Minimum Weapon Rarity"),
						(Field("MinimumWeaponLevelLabel"), Ctrl("MinimumWeaponLevelControl"), "Minimum Weapon Level"),
						(Field("label3"), Ctrl("ArtifactRarityControl"), "Minimum Artifact Rarity"),
						(Field("MinimumArtifactLevelLabel"), Ctrl("numericUpDown1"), "Minimum Artifact Level"),
						(Field("label1"), Ctrl("travelerNameTextBox"), "Traveler's Name"),
						(Field("label4"), Ctrl("wandererNameTextBox"), "Wanderer's Name"),
						(Field("label6"), Ctrl("textBox1"), "Mannequin (f) Name"),
						(Field("label7"), Ctrl("textBox2"), "Mannequin (m) Name"),
					};
					foreach (int zoom in new[] { 100, 150, 175, 300, 100 })
					{
						Zoom.Set(classic, zoom);
						int pagesRight = pages.Left + Math.Max(pages.Width, pages.PreferredWidth);
						Assert.IsTrue(fileLoc.Left >= pagesRight + 2, $"zoom {zoom}%: FileLocation_Label.Left ({fileLoc.Left}) overlaps SortByObtained right ({pagesRight})");
						Assert.IsTrue(fileLoc.Right <= man2.Left, $"zoom {zoom}%: FileLocation_Label.Right ({fileLoc.Right}) overlaps label7.Left ({man2.Left})");
						foreach (var (lbl, box, name) in pairs)
						{
							int labelRight = lbl.Left + Math.Max(lbl.Width, lbl.PreferredWidth);
							Assert.IsTrue(labelRight + 2 <= box.Left, $"zoom {zoom}%: {name} right ({labelRight}) overlaps box left ({box.Left})");
						}
					}
				}
			}
			finally
			{
				Properties.Settings.Default.Look = (int)Look.Simple;
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}
	}
}
