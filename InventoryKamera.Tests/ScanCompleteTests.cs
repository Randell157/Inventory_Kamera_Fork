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
	// 1.9.0 step 6: the "Count primogems and fates" box in every look, the "since last scan" lines and the
	// scan-complete window. Offline: windows are created but never shown.
	[TestClass]
	public sealed class ScanCompleteTests
	{
		private static Currency Full() => new Currency { Primogems = 19789, IntertwinedFate = 25, AcquaintFate = 119, Starglitter = 42, Stardust = 50 };

		#region Since last scan (pure)

		[TestMethod]
		public void FileNamesGiveTheirDate()
		{
			Assert.AreEqual(new DateTime(2026, 12, 3, 19, 33, 0), SinceLastScan.NameDate(@"C:\x\genshinData_GOOD_2026_12_03_19_33.json", "GOOD"));
			Assert.AreEqual(new DateTime(2026, 12, 10, 21, 40, 0), SinceLastScan.NameDate("genshinData_currency_2026_12_10_21_40.json", "currency"));
			Assert.IsNull(SinceLastScan.NameDate("genshinData_obtained_2026_12_03_19_33.json", "GOOD"), "another kind");
			Assert.IsNull(SinceLastScan.NameDate("genshinData_GOOD_2026_12_03_19_33 (1).json", "GOOD"), "a copy");
			Assert.IsNull(SinceLastScan.NameDate("genshinData_GOOD_2026_13_03_19_33.json", "GOOD"), "no such date");
			Assert.IsNull(SinceLastScan.NameDate(null, "GOOD"));
		}

		[TestMethod]
		public void EarlierIsTheNewestFileOfItsKindBeforeTheNewOne()
		{
			var files = new[]
			{
				"genshinData_GOOD_2026_12_02_22_54.json",
				"genshinData_GOOD_2026_12_03_19_33.json",
				"genshinData_obtained_2026_12_14_00_06.json",   // another kind, newer
				"genshinData_currency_2026_12_13_10_00.json",   // another kind, newer
				"genshinData_GOOD_2026_12_14_20_05.json",       // the new file itself
				"genshinData_GOOD_2026_12_15_08_00.json",       // later (a clock change, a copied file): never "earlier"
				"notes.json",
			};
			Assert.AreEqual("genshinData_GOOD_2026_12_03_19_33.json", SinceLastScan.Earlier(files, "GOOD", "genshinData_GOOD_2026_12_14_20_05.json"));
			Assert.AreEqual("genshinData_currency_2026_12_13_10_00.json", SinceLastScan.Earlier(files, "currency", "genshinData_currency_2026_12_14_20_05.json"));
			Assert.IsNull(SinceLastScan.Earlier(files, "GOOD", "genshinData_GOOD_2026_12_02_22_54.json"), "no earlier file: first count");
			Assert.IsNull(SinceLastScan.Earlier(files, "GOOD", "something.json"));
		}

		[TestMethod]
		public void GoodComparesOnlySectionsBothFilesHave()
		{
			var when = new DateTime(2026, 12, 3, 19, 33, 0);
			var before = new SinceLastScan.GoodCounts { Characters = 98, Weapons = 325, Artifacts = 2255, Materials = 630 };
			var now = new SinceLastScan.GoodCounts { Characters = 98, Weapons = 328, Artifacts = 2251, Materials = 630 };
			var line = SinceLastScan.CompareGood(when, before, now);
			Assert.AreEqual("+3 weapons, \u22124 artifacts; characters and materials: no change", line.Text);
			CollectionAssert.AreEqual(new bool?[] { true, false, null }, line.Parts().Select(p => p.Up).ToArray(), "rises green, falls red");

			// Characters alone now: no "−325 weapons".
			var charactersOnly = SinceLastScan.CompareGood(when, before, new SinceLastScan.GoodCounts { Characters = 99 });
			Assert.AreEqual("+1 character", charactersOnly.Text);
			Assert.IsNull(SinceLastScan.CompareGood(when, new SinceLastScan.GoodCounts { Characters = 98 }, new SinceLastScan.GoodCounts { Weapons = 3 }), "nothing in common: no line");
			var same = SinceLastScan.CompareGood(when, before, before);
			Assert.AreEqual("No change", same.Text);
			CollectionAssert.AreEqual(new[] { "characters", "weapons", "artifacts", "materials" }, same.Same);
		}

		// Found by the review: part of a section isn't the whole of it.
		[TestMethod]
		public void SectionsReadOnlyInPartArentCompared()
		{
			var whole = SinceLastScan.Whole.Of(characters: true, characterCount: 0, artifacts: true, artifactPages: 0, materials: true, devItems: true);
			Assert.IsTrue(whole.Characters && whole.Artifacts && whole.Materials);
			var part = SinceLastScan.Whole.Of(characters: true, characterCount: 5, artifacts: true, artifactPages: 2, materials: false, devItems: true);
			Assert.IsFalse(part.Characters, "Only the first 5 characters");
			Assert.IsFalse(part.Artifacts, "only the newest pages");
			Assert.IsFalse(part.Materials, "dev items alone: the export's materials are only part of them");
			Assert.IsFalse(SinceLastScan.Whole.Of(true, 0, true, 0, true, false).Materials, "materials without dev items");

			var isolation = new MaterialQuantityTests();   // GOOD reads the settings
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				var scan = new global::InventoryKamera.InventoryKamera();
				scan.Inventory.Materials.Add(new Material("Mora", 5));
				var now = SinceLastScan.GoodCounts.Of(new GOOD(scan), part);
				Assert.AreEqual(0, now.Materials, "not compared");
				Assert.AreEqual(1, SinceLastScan.GoodCounts.Of(new GOOD(scan), SinceLastScan.Whole.All).Materials);
				var before = new SinceLastScan.GoodCounts { Characters = 98, Materials = 630 };
				Assert.IsNull(SinceLastScan.CompareGood(DateTime.Now, before, now), "no '−629 materials'");
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		[TestMethod]
		public void NothingChangedSaysSo()
		{
			var c = Full();
			Assert.AreEqual("No change", SinceLastScan.CompareCurrency(DateTime.Now, c, Full()).Text);
			var counts = new SinceLastScan.GoodCounts { Weapons = 3 };
			Assert.AreEqual("No change", SinceLastScan.CompareGood(DateTime.Now, counts, counts).Text, "the sections that didn't change aren't listed when nothing did");
		}

		[TestMethod]
		public void CurrencyComparesNumbersBothFilesHaveAndAddsPulls()
		{
			var before = new Currency { Primogems = 18189, IntertwinedFate = 23, AcquaintFate = 119, Starglitter = 42, Stardust = 50 };
			var line = SinceLastScan.CompareCurrency(new DateTime(2026, 12, 10, 21, 40, 0), before, Full());
			Assert.AreEqual("+1,600 primogems, +2 Intertwined Fates (+12 pulls)", line.Text);
			Assert.AreEqual(12, line.Pulls);

			var fewer = Full(); fewer.Starglitter = 37; fewer.AcquaintFate = 118;
			Assert.AreEqual("\u22121 Acquaint Fate, \u22125 Starglitter (\u22121 pull)", SinceLastScan.CompareCurrency(DateTime.Now, Full(), fewer).Text);

			var missing = Full(); missing.Primogems = null;
			var noPrimogems = SinceLastScan.CompareCurrency(DateTime.Now, before, missing);
			Assert.AreEqual("+2 Intertwined Fates", noPrimogems.Text, "a number not read isn't compared, and no pulls without the sum");
			Assert.IsNull(SinceLastScan.CompareCurrency(DateTime.Now, new Currency(), Full()), "nothing in common: no line");
		}

		[TestMethod]
		public void HeadingsGiveTheYearOnlyWhenItDiffers()
		{
			var line = new SinceLastScan.Line { When = new DateTime(2026, 12, 3, 19, 33, 0) };
			Assert.AreEqual("Since 3 Dec, 19:33", line.Heading(new DateTime(2026, 12, 14)));
			Assert.AreEqual("Since 3 Dec 2026, 19:33", line.Heading(new DateTime(2027, 1, 2)));
		}

		[TestMethod]
		public void LinesComeFromTheFilesInTheExportFolder()
		{
			string dir = Path.Combine(Path.GetTempPath(), "ik-since-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			var isolation = new MaterialQuantityTests();   // GOOD reads the settings: never the user's own
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				string Write(string name, string json) { var p = Path.Combine(dir, name); File.WriteAllText(p, json); return p; }
				string newGood = Path.Combine(dir, "genshinData_GOOD_2026_12_14_20_05.json");
				string newCurrency = Path.Combine(dir, "genshinData_currency_2026_12_14_20_05.json");
				var scan = new global::InventoryKamera.InventoryKamera();
				scan.Inventory.Materials.Add(new Material("Mora", 5));
				scan.Inventory.Materials.Add(new Material("Medaka", 2));
				var good = new GOOD(scan);
				Write(Path.GetFileName(newGood), "{}");
				Write(Path.GetFileName(newCurrency), "{}");

				// First count: nothing earlier, no lines.
				Assert.AreEqual(0, SinceLastScan.For(newGood, good, SinceLastScan.Whole.All, newCurrency, Full()).Count);

				Write("genshinData_GOOD_2026_12_03_19_33.json", "{\"format\":\"GOOD\",\"materials\":{\"Mora\":1},\"weapons\":[{}]}");
				Write("genshinData_currency_2026_12_10_21_40.json", CurrencyFile.ToJson(new Currency { Primogems = 18189, IntertwinedFate = 23, AcquaintFate = 119, Starglitter = 42, Stardust = 50 }));
				var lines = SinceLastScan.For(newGood, good, SinceLastScan.Whole.All, newCurrency, Full());
				Assert.AreEqual(2, lines.Count);
				Assert.AreEqual(new DateTime(2026, 12, 3, 19, 33, 0), lines[0].When);
				Assert.AreEqual("+1 material", lines[0].Text, "weapons only in the earlier file aren't compared");
				Assert.AreEqual("+1,600 primogems, +2 Intertwined Fates (+12 pulls)", lines[1].Text);

				// A newer earlier file that can't be read: no line for it, no crash; the other line stays.
				Write("genshinData_GOOD_2026_12_05_10_00.json", "{ not json");
				lines = SinceLastScan.For(newGood, good, SinceLastScan.Whole.All, newCurrency, Full());
				Assert.AreEqual(1, lines.Count);
				Assert.AreEqual(new DateTime(2026, 12, 10, 21, 40, 0), lines[0].When);

				// Currency only (no GOOD written): only the currency line.
				lines = SinceLastScan.For(null, null, SinceLastScan.Whole.All, newCurrency, Full());
				Assert.AreEqual(1, lines.Count);
				StringAssert.Contains(lines[0].Text, "primogems");
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				Directory.Delete(dir, true);
			}
		}

		#endregion

		#region The window's text and Open folder

		[TestMethod]
		public void PullsLineAndHowItWasCounted()
		{
			Assert.AreEqual("156 pulls available", ScanReport.PullsHeadline(Full()));
			Assert.AreEqual("1 pull available", ScanReport.PullsHeadline(new Currency { Primogems = 160, IntertwinedFate = 0, Starglitter = 0 }));
			Assert.AreEqual("19,789 primogems (123) + 25 Intertwined Fates + 42 Starglitter (8). Standard banner: 119 Acquaint Fates.", ScanReport.PullsDetail(Full()));

			var missing = Full(); missing.Starglitter = null; missing.AcquaintFate = null;
			Assert.AreEqual("Pulls available: not known", ScanReport.PullsHeadline(missing));
			Assert.AreEqual("Read: 19,789 primogems, 25 Intertwined Fates. A number wasn't read: see the error log.", ScanReport.PullsDetail(missing));
		}

		[TestMethod]
		public void MissingObtainDatesFormattingAndWindow()
		{
			Assert.IsNull(ScanReport.MissingDatesText(null));
			Assert.IsNull(ScanReport.MissingDatesText(new string[0]));
			Assert.AreEqual("No date read for: Beidou", ScanReport.MissingDatesText(new[] { "Beidou" }));
			Assert.AreEqual("No date read for: Beidou, Diluc, Jean", ScanReport.MissingDatesText(new[] { "Beidou", "Diluc", "Jean" }));
			Assert.AreEqual("No date read for 4 characters: Beidou, Diluc, Jean, and 1 more (see the log).",
				ScanReport.MissingDatesText(new[] { "Beidou", "Diluc", "Jean", "Kaeya" }));
			Assert.AreEqual("No date read for 5 characters: Beidou, Diluc, Jean, and 2 more (see the log).",
				ScanReport.MissingDatesText(new[] { "Beidou", "Diluc", "Jean", "Kaeya", "Lisa" }));

			// ArchiveWalker.AddDates returns missing names when some dates were read, and empty when none were read.
			var chars = new[] { new Character { NameGOOD = "Amber" }, new Character { NameGOOD = "Beidou" } };
			var dates = new Dictionary<string, DateTime>(StringComparer.Ordinal) { ["Amber"] = new DateTime(2020, 9, 28) };
			CollectionAssert.AreEqual(new[] { "Beidou" }, ArchiveWalker.AddDates(chars, dates));
			CollectionAssert.AreEqual(new string[0], ArchiveWalker.AddDates(chars, new Dictionary<string, DateTime>()));

			// Partial character scan + obtain dates: unreadable dates for characters outside the scanned subset still show.
			var partialWalk = new ArchiveWalker.Result();
			partialWalk.Dates["Amber"] = new DateTime(2020, 9, 28);
			partialWalk.UnreadableNames.Add("Beidou");
			CollectionAssert.AreEqual(new[] { "Beidou" },
				ArchiveWalker.MissingDates(scanCharacters: true, new[] { new Character { NameGOOD = "Amber" } }, partialWalk));

			// Dates-only scan: unreadable names show, and missing Amber includes Traveler too; empty walk returns none.
			var datesOnlyWalk = new ArchiveWalker.Result();
			datesOnlyWalk.Dates["Jean"] = new DateTime(2021, 1, 10);
			datesOnlyWalk.UnreadableNames.Add("Amber");
			datesOnlyWalk.UnreadableNames.Add("Beidou");
			CollectionAssert.AreEqual(new[] { "Amber", "Beidou", "Traveler" },
				ArchiveWalker.MissingDates(scanCharacters: false, null, datesOnlyWalk));
			var emptyWalk = new ArchiveWalker.Result();
			emptyWalk.UnreadableNames.Add("Beidou");
			CollectionAssert.AreEqual(new string[0], ArchiveWalker.UnreadableMissing(emptyWalk));

			// Window layout & themes: isolated settings so the test never depends on real settings.json.
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				Properties.Settings.Default.Look = (int)Look.Simple;
				Theme.Set(ThemeChoice.Light);

				var clean = Report(currency: false, errors: 0, since: false);
				using (var w = new ScanCompleteWindow(clean))
				{
					SimpleLookTests.Bind(w);
					Assert.IsFalse(w.Controls.Cast<Control>().Any(c => c.Text == "Obtain dates"), "omitted when no dates missed");
				}

				var missed = Report(currency: true, errors: 0, since: true);
				missed.MissingObtainDates = new List<string> { "Beidou", "Diluc", "Jean", "Kaeya", "Lisa" };
				foreach (var pair in new[]
				{
					(ThemeChoice.Light, UserInterface.PreparingColor),
					(ThemeChoice.Dark, Theme.Palettes.WinDark.Amber),
					(ThemeChoice.GachaSaviorDark, Theme.Palettes.GachaSaviorDark.Amber),
				})
				{
					Theme.Set(pair.Item1);
					using (var w = new ScanCompleteWindow(missed))
					{
						SimpleLookTests.Bind(w);
						var heading = w.Controls.Cast<Control>().Single(c => c.Text == "Obtain dates");
						var line = w.Controls.Cast<Control>().Single(c => c.Text.StartsWith("No date read for 5 characters:"));
						var errors = w.Controls.Cast<Control>().Single(c => c.Text == "Errors");
						Assert.AreEqual(pair.Item2, line.ForeColor, $"{pair.Item1}: warning uses theme amber");
						Assert.IsTrue(heading.Bottom <= line.Top, $"{pair.Item1}: warning sits under Obtain dates heading");
						Assert.IsTrue(line.Bottom <= errors.Top, $"{pair.Item1}: Obtain dates section sits above Errors");
						foreach (int zoom in new[] { 100, 175, 300 })
						{
							Zoom.Apply(w, zoom);
							Assert.IsTrue(line.Right <= w.ClientSize.Width - 8, $"{pair.Item1} {zoom}%: warning fits inside width");
							Assert.IsTrue(line.GetPreferredSize(new Size(line.Width, 0)).Height <= line.Height, $"{pair.Item1} {zoom}%: warning not cut off vertically");
							Assert.IsTrue(line.Bottom <= errors.Top, $"{pair.Item1} {zoom}%: warning stays above Errors");
						}
					}
				}
			}
			finally
			{
				Theme.Set(ThemeChoice.Light);
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
			}
		}

		[TestMethod]
		public void OpenFolderSelectsTheNewFilesThatExist()
		{
			string dir = Path.Combine(Path.GetTempPath(), "ik-select-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(dir);
			try
			{
				string a = Path.Combine(dir, "genshinData_GOOD_2026_12_14_20_05.json"), b = Path.Combine(dir, "genshinData_currency_2026_12_14_20_05.json");
				File.WriteAllText(a, "{}");
				File.WriteAllText(b, "{}");
				var (folder, files) = ScanWindows.Selection(new[] { a, Path.Combine(dir, "gone.json"), b });
				Assert.AreEqual(dir.TrimEnd('\\'), folder.TrimEnd('\\'));
				CollectionAssert.AreEqual(new[] { a, b }, files, "both new files selected; one that doesn't exist is left out");
				Assert.IsNull(ScanWindows.Selection(new[] { Path.Combine(dir, "gone.json") }).Folder);
				Assert.IsNull(ScanWindows.Selection(null).Folder);
			}
			finally { Directory.Delete(dir, true); }
		}

		#endregion

		#region Windows (isolated settings)

		private static bool SetVisible(Control c) =>
			(bool)typeof(Control).GetMethod("GetState", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(c, new object[] { 2 });

		private static T Field<T>(object form, string name) =>
			(T)form.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).GetValue(form);

		private static Rectangle InForm(Control c, Form form) => form.RectangleToClient(c.Parent.RectangleToScreen(c.Bounds));

		[TestMethod]
		public void EveryLookHasTheBoxOffByDefaultUsableAlone()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				Assert.IsFalse(settings.CountCurrency, "off by default");

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					foreach (var form in new Form[] { simple, advanced, classic }) SimpleLookTests.Bind(form);
					Assert.AreEqual("Count primogems and fates", simple.Currency.Text);
					Assert.AreEqual("Count primogems and fates", advanced.Currency.Text);
					Assert.AreEqual("Primogems and fates", classic.Currency.Text, "Classic's list names things");
					foreach (var box in new[] { simple.Currency, advanced.Currency, classic.Currency })
						Assert.IsFalse(box.Checked);
					Assert.AreEqual(CurrencyText.Tip, Field<ToolTip>(simple, "tips").GetToolTip(simple.Currency));
					Assert.AreEqual(CurrencyText.Tip, Field<ToolTip>(advanced, "tips").GetToolTip(advanced.Currency));
					Assert.AreEqual(CurrencyText.Tip, Field<ToolTip>(classic, "ZeroMeansAllTooltips").GetToolTip(classic.Currency));

					// Simple (mockup): its own row under Materials, inside the What to scan box.
					Assert.IsTrue(SetVisible(simple.Currency));
					var simpleCurrency = InForm(simple.Currency, simple);
					Assert.IsTrue(simpleCurrency.Top >= InForm(simple.Materials, simple).Bottom, "under Materials");
					Assert.IsTrue(simple.Currency.Bottom <= simple.Currency.Parent.Height, "fits in the flow");
					Assert.AreEqual(new Size(344, 556), simple.ClientSize, "Simple keeps its height, so 175 % still fits a 1080p screen");
					var simpleControls = new Control[] { Field<Control>(simple, "scan"), simple.Status, Field<Control>(simple, "openFolder"), simple.OpenOptimizer };
					foreach (var c in simpleControls)
						Assert.IsTrue(simple.ClientRectangle.Contains(InForm(c, simple)), c.Text + " inside Simple");
					var whatBox = simple.Currency.Parent.Parent;
					Assert.IsTrue(InForm(whatBox, simple).Bottom < InForm(simple.TravelerName.Parent, simple).Top, "What to scan above Your game, no overlap");

					// Advanced (2A): its own box right of Obtain dates; nothing overlaps (all groups).
					var own = Field<GroupBox>(advanced, "currencyGroup");
					var dates = Field<GroupBox>(advanced, "obtainDatesGroup");
					Assert.AreSame(own, advanced.Currency.Parent);
					Assert.AreSame(own, Field<Label>(advanced, "currencyHint").Parent);
					Assert.AreEqual("Primogems and fates", own.Text);
					Assert.AreEqual(dates.Top, own.Top, "beside Obtain dates");
					Assert.IsTrue(own.Left > dates.Right);
					var groups = advanced.Controls.OfType<GroupBox>().ToList();
					foreach (var g in groups)
					{
						Assert.IsTrue(advanced.ClientRectangle.Contains(g.Bounds), g.Text + " inside the window");
						foreach (var other in groups)
							Assert.IsTrue(g == other || !g.Bounds.IntersectsWith(other.Bounds), g.Text + " overlaps " + other.Text);
						foreach (Control c in g.Controls)
							Assert.IsTrue(new Rectangle(Point.Empty, g.Size).Contains(c.Bounds), $"{g.Text}: {c.Text} fits in its box");
					}

					// Classic: under Materials; the artifact-pages rows moved down, still clear of Log All Screenshots.
					var materials = Field<Control>(classic, "Materials_CheckBox");
					var pages = Field<Control>(classic, "SortByObtained");
					var pagesBox = Field<Control>(classic, "SortByObtainedControl");
					var log = Field<Control>(classic, "LogScreenshotsCheckBox");
					Assert.AreEqual(materials.Left, classic.Currency.Left);
					Assert.IsTrue(classic.Currency.Top >= materials.Bottom - 1, "under Materials");
					Assert.IsTrue(pages.Top >= classic.Currency.Bottom - 1, "pages caption under it");
					Assert.IsTrue(pagesBox.Bottom < log.Top, "pages box clear of Log All Screenshots");
					Assert.IsTrue(Field<Label>(classic, "artifactPagesHint").Top >= pagesBox.Top, "the hint moved with its box");
					var fileLocation = Field<Control>(classic, "FileLocation_Label");
					foreach (var c in new[] { pages, pagesBox, Field<Control>(classic, "artifactPagesHint"), classic.Currency })
						Assert.IsFalse(c.Bounds.IntersectsWith(fileLocation.Bounds), $"{c.Text} {c.Bounds} clear of File Location {fileLocation.Bounds}");

					// Usable alone: only this box ticked enables Scan in every look.
					settings.ScanWeapons = settings.ScanArtifacts = settings.ScanCharacters = settings.ScanCharDevItems = settings.ScanMaterials = settings.ReadObtainDates = false;
					var buttons = new[] { Field<Button>(simple, "scan"), Field<Button>(advanced, "scan"), Field<Button>(classic, "StartScan_Button") };
					Assert.IsTrue(buttons.All(b => !b.Enabled), "nothing ticked");
					advanced.Currency.Checked = true;   // as a click would
					Assert.IsTrue(settings.CountCurrency);
					Assert.IsTrue(simple.Currency.Checked && classic.Currency.Checked, "the other looks follow the setting");
					Assert.IsTrue(buttons.All(b => b.Enabled && b.Text == "Scan Genshin"), "the currency box alone is something to scan");
					Assert.IsTrue(simple.Currency.Enabled && advanced.Currency.Enabled && classic.Currency.Enabled, "never greyed with the other sections");
				}
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		private static ScanReport Report(bool currency, int errors, bool since)
		{
			var report = new ScanReport
			{
				Exported = "Exported: 98 characters, 328 weapons, 2,251 artifacts, 630 materials" + (currency ? ", primogems and fates" : ""),
				Errors = errors,
				Currency = currency ? Full() : null,
				Now = new DateTime(2026, 12, 14, 20, 5, 0),
			};
			report.Files.Add(@"C:\Exports\genshinData_GOOD_2026_12_14_20_05.json");
			if (currency) report.Files.Add(@"C:\Exports\genshinData_currency_2026_12_14_20_05.json");
			if (since)
			{
				report.Since.Add(SinceLastScan.CompareGood(new DateTime(2026, 12, 3, 19, 33, 0),
					new SinceLastScan.GoodCounts { Characters = 98, Weapons = 325, Artifacts = 2255, Materials = 630 },
					new SinceLastScan.GoodCounts { Characters = 98, Weapons = 328, Artifacts = 2251, Materials = 630 }));
				if (currency)
					report.Since.Add(SinceLastScan.CompareCurrency(new DateTime(2026, 12, 10, 21, 40, 0), new Currency { Primogems = 18189, IntertwinedFate = 23, AcquaintFate = 119, Starglitter = 42, Stardust = 50 }, Full()));
			}
			return report;
		}

		private static List<string> Texts(Form w) =>
			w.Controls.Cast<Control>().Where(c => !(c is Panel)).OrderBy(c => c.Top).Select(c => c.Text.Replace("\u200B", "")).ToList();

		[TestMethod]
		public void WindowShowsPullsFirstThenWhatChangedFilesAndErrors()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				using (var w = new ScanCompleteWindow(Report(currency: true, errors: 2, since: true)))
				{
					SimpleLookTests.Bind(w);
					CollectionAssert.AreEqual(new[]
					{
						"156 pulls available",
						"19,789 primogems (123) + 25 Intertwined Fates + 42 Starglitter (8). Standard banner: 119 Acquaint Fates.",
						"Exported: 98 characters, 328 weapons, 2,251 artifacts, 630 materials, primogems and fates",
						"Since 3 Dec, 19:33", "+3 weapons, \u22124 artifacts; characters and materials: no change",
						"Since 10 Dec, 21:40", "+1,600 primogems, +2 Intertwined Fates (+12 pulls)",
						"Files", "genshinData_GOOD_2026_12_14_20_05.json", "genshinData_currency_2026_12_14_20_05.json", @"in C:\Exports",
						"Errors", "2 errors: see the error log in the window.",
					}, Texts(w));
					Assert.AreEqual("Scan complete", w.Text);
					Assert.AreSame(w.Ok, w.AcceptButton);
					Assert.AreSame(w.Ok, w.CancelButton, "Esc closes it");
					Assert.IsTrue(w.OpenFolder.Enabled);
					Assert.IsTrue(w.OpenFolder.Left < w.Ok.Left, "Open folder left, OK right");
					Assert.AreSame(w.Ok, w.ActiveControl, "Enter is OK");
					Assert.IsTrue(w.Controls.OfType<ColoredLine>().All(l => !l.TabStop), "the since lines aren't Tab stops");
				}

				using (var w = new ScanCompleteWindow(Report(currency: false, errors: 0, since: false)))
				{
					SimpleLookTests.Bind(w);
					var texts = Texts(w);
					Assert.AreEqual("Exported: 98 characters, 328 weapons, 2,251 artifacts, 630 materials", texts[0], "no pulls line without currency");
					Assert.IsFalse(texts.Any(t => t.StartsWith("Since")), "first count: no since lines");
					CollectionAssert.Contains(texts, "File");
					CollectionAssert.Contains(texts, "No errors.");
					Assert.AreSame(w.Ok, w.ActiveControl, "first count too: Enter is OK, not Open folder");
				}
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		[TestMethod]
		public void DatesOnlyScanHasNoSinceLines()
		{
			// Live scan 14 Dec 2026: with no GOOD or currency file, the since lines threw "The path is not of a legal form".
			Assert.AreEqual(0, SinceLastScan.For(null, null, SinceLastScan.Whole.All, null, null).Count);
			Assert.AreEqual(0, SinceLastScan.For("", null, SinceLastScan.Whole.All, "", null).Count);
			Assert.AreEqual(0, SinceLastScan.For("", null, SinceLastScan.Whole.All, Path.Combine(Path.GetTempPath(), "no-such-folder-ik", "genshinData_currency_2026_12_14_17_32.json"), null).Count, "an empty GOOD name next to a currency file");
		}

		// The window x of the leftmost pixel that isn't the background, in a picture of the control.
		private static int FirstInkX(Control c, Color back)
		{
			using (var picture = new Bitmap(c.Width, c.Height))
			{
				using (var g = Graphics.FromImage(picture)) g.Clear(back);
				c.DrawToBitmap(picture, new Rectangle(Point.Empty, c.Size));
				// The first line of text only: a wrapped line's later lines start at the same x, but needn't with the same letter.
				int rows = Math.Min(picture.Height, c.Font.Height);
				for (int x = 0; x < picture.Width; x++)
					for (int y = 0; y < rows; y++)
					{
						var p = picture.GetPixel(x, y);
						if (Math.Abs(p.R - back.R) + Math.Abs(p.G - back.G) + Math.Abs(p.B - back.B) > 120) return c.Left + x;
					}
				return int.MaxValue;
			}
		}

		[TestMethod]
		public void WindowFitsItsTextAtEveryZoomInBothThemes()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				Properties.Settings.Default.Look = (int)Look.Simple;
				foreach (var dark in new[] { false, true })
				{
					Theme.Set(dark ? ThemeChoice.Dark : ThemeChoice.Light);
					foreach (int zoom in new[] { 100, 150, 175 })
						using (var w = new ScanCompleteWindow(Report(currency: true, errors: 1, since: true)))
						{
							SimpleLookTests.Bind(w);
							Zoom.Apply(w, zoom);
							string at = $"{zoom}% {(dark ? "dark" : "light")}";
							Control footer = w.Controls.OfType<Panel>().Single();
							foreach (Control c in w.Controls)
							{
								Assert.IsTrue(w.ClientRectangle.Contains(c.Bounds), $"{at}: '{c.Text}' {c.Bounds} inside {w.ClientSize}");
								if (c != footer) Assert.IsTrue(c.Bottom <= footer.Top, $"{at}: '{c.Text}' above the buttons");
								if (c is Label label && c.Text.Length > 0)
									Assert.IsTrue(c.GetPreferredSize(new Size(c.Width, 0)).Height <= c.Height, $"{at}: '{c.Text}' not cut off ({c.GetPreferredSize(new Size(c.Width, 0))} in {c.Size})");
							}
							foreach (var b in new[] { w.OpenFolder, w.Ok })
								Assert.IsTrue(new Rectangle(Point.Empty, footer.Size).Contains(b.Bounds), $"{at}: {b.Text} in the footer");
							foreach (Control c in w.Controls)
								if (c.Text.StartsWith("Exported:") || c.Text.StartsWith("genshinData_") || c is ColoredLine)
									Assert.AreEqual(9f * zoom / 100, c.Font.Size, 0.05, $"{at}: '{c.Text}' text zoomed with the window");
							var since = w.Controls.OfType<ColoredLine>().First();
							Assert.AreEqual(dark ? Theme.Dark.Ok : UserInterface.OkColor, since.ColorFor(true), at + ": rises green");
							Assert.AreEqual(dark ? Theme.Dark.Error : UserInterface.ErrorColor, since.ColorFor(false), at + ": falls red");
							Assert.AreEqual(dark, w.BackColor.GetBrightness() < 0.5f, at + ": window follows the theme");
							// Live scan 14 Dec 2026: the since lines' text started about 4 px left of the other lines'.
							// Compared with a label like the others, at the same x, showing the same text (letters differ in spacing).
							using (var same = new ThemedLabel { Text = since.Text, Font = since.Font, AutoSize = true, UseMnemonic = false, Left = since.Left, ForeColor = since.ForeColor, BackColor = w.BackColor })
							{
								w.Controls.Add(same);
								int sinceX = FirstInkX(since, w.BackColor), labelX = FirstInkX(same, w.BackColor);
								w.Controls.Remove(same);
								// Within a pixel at 100 %, two above it (labels pad a little less than DrawText at bigger sizes; before the fix: 3-4 px).
								Assert.IsTrue(Math.Abs(sinceX - labelX) <= (zoom > 100 ? 2 : 1), $"{at}: since text starts at x {sinceX}, a label's at {labelX}");
							}
						}
				}

				// Found by review round 2: a long folder without spaces wraps between folders, inside the window.
				var longPath = Report(currency: false, errors: 0, since: false);
				longPath.Files[0] = @"C:\Users\Paimonfan\Documents\Inventory_Kamera_exports_for_Genshin_Optimizer\account_one_backups_2026\December\genshinData_GOOD_2026_12_14_20_05.json";
				using (var w = new ScanCompleteWindow(longPath))
				{
					SimpleLookTests.Bind(w);
					var folder = w.Controls.Cast<Control>().Single(c => c.Text.StartsWith("in "));
					Assert.IsTrue(folder.Right <= w.ClientSize.Width - 8, $"{folder.Bounds} inside {w.ClientSize}");
					Assert.IsTrue(folder.Height > 2 * w.Font.Height, "wrapped onto more lines");
					Assert.IsTrue(folder.GetPreferredSize(new Size(folder.Width, 0)).Height <= folder.Height, "not cut off");
					Assert.AreEqual("in " + Path.GetDirectoryName(longPath.Files[0]), folder.Text.Replace("\u200B", ""), "the same path, only with break points");
				}

				// Classic's popups stay light while the theme is dark (as the update popup does).
				Properties.Settings.Default.Look = (int)Look.Classic;
				using (var w = new ScanCompleteWindow(Report(currency: true, errors: 0, since: true)))
				{
					SimpleLookTests.Bind(w);
					Assert.IsTrue(w.BackColor.GetBrightness() > 0.5f);
					Assert.AreEqual(UserInterface.OkColor, w.Controls.OfType<ColoredLine>().First().ColorFor(true));
				}
			}
			finally
			{
				Theme.Set(ThemeChoice.Light);
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
			}
		}

		#endregion
	}
}
