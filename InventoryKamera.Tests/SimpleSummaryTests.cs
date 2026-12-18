using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Reflection;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.7: Simple says what its hidden options will scan. 1.10.0: the Standard scan preset puts them back
	// (it replaced "Use standard settings").
	// Offline; the window is created but never shown.
	[TestClass]
	public sealed class SimpleSummaryTests
	{
		[TestMethod]
		public void SummaryText()
		{
			Assert.AreEqual("3★ and up, any level", SimpleText.WeaponsSummary(3, 1));
			Assert.AreEqual("4★ and up, level 40 and up", SimpleText.WeaponsSummary(4, 40));
			Assert.AreEqual("4★ and up, any level, every page", SimpleText.ArtifactsSummary(4, 0, 0));
			Assert.AreEqual("5★ and up, +16 and up, newest 2 pages", SimpleText.ArtifactsSummary(5, 16, 2));
			Assert.AreEqual("5★ and up, any level, newest page", SimpleText.ArtifactsSummary(5, 0, 1));
			Assert.AreEqual("every character", SimpleText.CharactersSummary(0));
			Assert.AreEqual("first character", SimpleText.CharactersSummary(1));
			Assert.AreEqual("first 5 characters", SimpleText.CharactersSummary(5));
		}

		// 1.9.0 step 3 (mockup "star-175", A): the summary lines are drawn in Segoe UI Symbol, which has the ★, instead
		// of Segoe UI, where Windows borrowed the ★ from a fallback font. Still the symbol font after zooming, and the
		// longest lines still fit at every zoom.
		[TestMethod]
		public void SummaryLinesUseAFontWithTheStarAndFit()
		{
			using (var probe = new System.Drawing.Font(SimpleForm.SummaryFontName, 8.25F))
				Assert.AreEqual(SimpleForm.SummaryFontName, probe.Name, "installed (Windows swaps a missing font for another without saying so)");
			Isolated(s =>
			{
				s.MinimumWeaponRarity = 5; s.MinimumWeaponLevel = 90; s.MinimumArtifactRarity = 5; s.MinimumArtifactLevel = 20; s.SortByObtained = 99; s.NumOfCharToScan = 99;
				using (var form = new SimpleForm())
				{
					SimpleLookTests.Bind(form);
					foreach (int zoom in new[] { 100, 125, 150, 175 })
					{
						Zoom.Set(form, zoom);
						foreach (var line in new[] { form.WeaponsLine, form.ArtifactsLine, form.CharactersLine })
						{
							Assert.AreEqual(SimpleForm.SummaryFontName, line.Font.Name, $"{zoom} %: {line.Text}");
							var size = TextRenderer.MeasureText(line.Text, line.Font);
							Assert.IsTrue(size.Width <= line.Width, $"{zoom} %: \"{line.Text}\" needs {size.Width} px, has {line.Width}");
							// Segoe UI Symbol measures a little taller (more room above the letters), so check the ink
							// instead: its letters reach no pixel row that Segoe UI's didn't, so nothing new is cut off.
							var (top, bottom) = InkRows(line);
							var symbolFont = line.Font;
							using (var plain = new System.Drawing.Font("Segoe UI", symbolFont.Size))
							{
								line.Font = plain;
								var (plainTop, plainBottom) = InkRows(line);
								line.Font = symbolFont;
								Assert.IsTrue(top >= plainTop && bottom <= plainBottom, $"{zoom} %: ink rows {top}-{bottom}, Segoe UI's {plainTop}-{plainBottom}");
							}
						}
						Assert.AreNotEqual(SimpleForm.SummaryFontName, form.Presets.Caption.Font.Name, "only the lines with a ★ change");
					}
					Zoom.Set(form, 100);
				}
			});
		}

		// The first and last pixel rows where a label draws anything other than its background.
		private static (int, int) InkRows(Control c)
		{
			using (var bmp = new System.Drawing.Bitmap(c.Width, c.Height))
			{
				c.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, c.Width, c.Height));
				var back = bmp.GetPixel(0, 0);
				int top = -1, bottom = -1;
				for (int y = 0; y < bmp.Height; y++)
					for (int x = 0; x < bmp.Width; x++)
					{
						var p = bmp.GetPixel(x, y);
						if (Math.Abs(p.R - back.R) + Math.Abs(p.G - back.G) + Math.Abs(p.B - back.B) <= 60) continue;
						if (top < 0) top = y;
						bottom = y;
						break;
					}
				return (top, bottom);
			}
		}

		private static void Isolated(Action<Properties.Settings> test)
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				test(Properties.Settings.Default);
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		private static void Leave(Properties.Settings s)
		{
			// What the Advanced test scan left behind, plus things Standard scan must not touch.
			s.MinimumWeaponRarity = 4; s.MinimumArtifactRarity = 5; s.SortByObtained = 2; s.NumOfCharToScan = 5; s.ScanCharDevItems = false;
			s.TravelerName = "Aether"; s.OutputPath = @"D:\Exports"; s.ScanSpeed = 1; s.WandererName = "Kunikuzushi";
		}

		[TestMethod]
		public void StandardIsTheAppsOwnDefaultsAndLeavesTheRestAlone()
		{
			Isolated(s =>
			{
				var standard = ScanPresets.BuiltIns(s)[0];
				Assert.IsTrue(ScanPresets.Matches(standard, s), "a new install is standard");
				Assert.AreEqual(3m, ScanPresets.Default(s, "MinimumWeaponRarity"));
				Assert.AreEqual(4m, ScanPresets.Default(s, "MinimumArtifactRarity"));
				Assert.AreEqual(0, ScanPresets.Default(s, "NumOfCharToScan"));
				Assert.AreEqual(true, ScanPresets.Default(s, "ScanCharDevItems"));

				Leave(s);
				Assert.IsFalse(ScanPresets.Matches(standard, s));
				ScanPresets.Apply(standard, s);
				Assert.IsTrue(ScanPresets.Matches(standard, s));
				Assert.AreEqual((3m, 4m, 0, 0, true), (s.MinimumWeaponRarity, s.MinimumArtifactRarity, s.SortByObtained, s.NumOfCharToScan, s.ScanCharDevItems));
				Assert.AreEqual(("Aether", @"D:\Exports", 1, "Kunikuzushi"), (s.TravelerName, s.OutputPath, s.ScanSpeed, s.WandererName), "names, folder and speed untouched");

				s.TravelerName = "Lumine";
				Assert.IsTrue(ScanPresets.Matches(standard, s), "names don't count");
			});
		}

		// Whether a control is set to show (Visible reads false for every control of a window that isn't on screen).
		private static bool Shown(Control control) =>
			(bool)typeof(Control).GetMethod("GetState", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(control, new object[] { 2 });

		[TestMethod]
		public void SimpleShowsWhatItWillScanAndCanReset()
		{
			Isolated(s =>
			{
				using (var form = new SimpleForm())
				{
					SimpleLookTests.Bind(form);
					Assert.AreEqual("3★ and up, any level · Change", form.WeaponsLine.Text);
					Assert.AreEqual("4★ and up, any level, every page · Change", form.ArtifactsLine.Text);
					Assert.AreEqual("every character · Change", form.CharactersLine.Text);
					Assert.AreEqual("Standard scan", form.Presets.Shown, "a new install is on Standard scan");

					Leave(s);   // as if changed in Advanced
					Assert.AreEqual("4★ and up, any level · Change", form.WeaponsLine.Text);
					Assert.AreEqual("5★ and up, any level, newest 2 pages · Change", form.ArtifactsLine.Text);
					Assert.AreEqual("first 5 characters · Change", form.CharactersLine.Text);
					Assert.AreEqual("Standard scan (edited)", form.Presets.Shown);
					Assert.AreEqual("Change", form.WeaponsLine.Text.Substring(form.WeaponsLine.LinkArea.Start, form.WeaponsLine.LinkArea.Length), "only Change is the link");

					s.ScanArtifacts = false;
					Assert.IsFalse(Shown(form.ArtifactsLine), "an unticked item has no line");
					form.Artifacts.Checked = true;
					Assert.IsTrue(Shown(form.ArtifactsLine));

					ScanPresets.Apply(ScanPresets.BuiltIns(s)[0], s);   // picking Standard scan
					Assert.AreEqual("3★ and up, any level · Change", form.WeaponsLine.Text);
					Assert.AreEqual("every character · Change", form.CharactersLine.Text);
					Assert.AreEqual("Standard scan", form.Presets.Shown);
					Assert.IsTrue(form.DevItems.Checked);
					Assert.AreEqual("Aether", form.TravelerName.Text);
				}
			});
		}
	}
}
