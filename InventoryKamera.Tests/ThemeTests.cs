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
		private static double Contrast(Color a, Color b)
		{
			double L(Color c)
			{
				double Channel(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
				return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
			}
			double x = L(a), y = L(b);
			return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
		}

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
	}
}
