using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.8.0 step 4: the "Read obtain dates" checkbox (mockup "obtain-dates", A/A) and the "obtained" field
	// in the GOOD export. Offline; windows are created but never shown.
	[TestClass]
	public sealed class ObtainDatesTests
	{
		private static Character Made(string name, string element = null) => new Character { NameGOOD = name, Element = element, Level = 1 };

		[TestMethod]
		public void ExportHasTheFieldOnlyForCharactersWithADate()
		{
			var lisa = Made("Lisa");
			var traveler = Made("Traveler", "Anemo");
			var kaeya = Made("Kaeya");
			Assert.IsFalse(JsonConvert.SerializeObject(lisa).Contains("obtained"), "box off: the character is exported as before");

			var dates = new Dictionary<string, DateTime> { ["Lisa"] = new DateTime(2022, 5, 6), ["Traveler"] = new DateTime(2021, 3, 4) };
			ArchiveWalker.AddDates(new[] { lisa, traveler, kaeya }, dates);

			StringAssert.Contains(JsonConvert.SerializeObject(lisa), "\"obtained\":\"2022-05-06\"");
			Assert.AreEqual("TravelerAnemo", traveler.NameGOOD);
			Assert.AreEqual("2021-03-04", traveler.Obtained, "every Traveler key gets the Traveler's date");
			Assert.IsNull(kaeya.Obtained);
			Assert.IsFalse(JsonConvert.SerializeObject(kaeya).Contains("obtained"), "no date read: no field, not an empty one");
			ArchiveWalker.AddDates(null, dates);   // no characters scanned
		}

		// The user's request: obtain dates without the character scan go to a file of their own.
		[TestMethod]
		public void DatesAloneGoToTheirOwnFileSortedByKey()
		{
			Assert.IsTrue(ObtainDatesFile.Needed(scanCharacters: false, readObtainDates: true, datesRead: 3, datesNotExported: 3));
			Assert.IsFalse(ObtainDatesFile.Needed(true, true, 3, 0), "with Characters, every date in GOOD: no extra file");
			Assert.IsFalse(ObtainDatesFile.Needed(false, true, 0, 0), "nothing read: no empty file");
			Assert.IsFalse(ObtainDatesFile.Needed(false, false, 3, 3), "box off");
			// 1.9.0 step 2: Characters ticked but none (or only some) read used to drop the other dates.
			Assert.IsTrue(ObtainDatesFile.Needed(true, true, 3, 3), "Characters ticked, none read: the dates get their own file");
			Assert.IsTrue(ObtainDatesFile.Needed(true, true, 40, 35), "only the first 5 characters read: the other dates aren't lost");
			Assert.IsFalse(ObtainDatesFile.Needed(true, true, 0, 0), "Characters ticked, nothing read at all: no empty file");

			// Which dates the export can't carry, matched by GOOD key like ArchiveWalker.AddDates.
			var datesRead = new Dictionary<string, DateTime> { ["Amber"] = new DateTime(2020, 9, 27), ["Lisa"] = new DateTime(2022, 5, 6), ["Traveler"] = new DateTime(2020, 9, 27) };
			Assert.AreEqual(3, ObtainDatesFile.NotExported(datesRead, null), "no characters exported");
			Assert.AreEqual(1, ObtainDatesFile.NotExported(datesRead, new[] { Made("Amber"), Made("Traveler", "Anemo") }), "Lisa not exported");
			Assert.AreEqual(0, ObtainDatesFile.NotExported(datesRead, new[] { Made("Amber"), Made("Lisa"), Made("Traveler", "Anemo"), Made("Kaeya") }), "all carried; a character without a date doesn't count");
			// A full scan: the Wanderer under its GOOD key, a mannequin read but never dated (the walk skips them).
			datesRead["Wanderer"] = new DateTime(2023, 1, 18);
			Assert.AreEqual(0, ObtainDatesFile.NotExported(datesRead, new[] { Made("Amber"), Made("Lisa"), Made("Traveler", "Anemo"), Made("Wanderer"), Made("Manequin1") }),
				"a normal full scan writes no extra dates file");

			Assert.IsTrue(ObtainDatesFile.Walks(scanCharacters: false, readObtainDates: true), "the walk runs without the character scan");
			Assert.IsTrue(ObtainDatesFile.Walks(true, true));
			Assert.IsFalse(ObtainDatesFile.Walks(true, false), "box off: no walk");
			void Files(bool characters, int read, bool goodEmpty, bool dates, bool good, string when, int notExported = -1)
			{
				if (notExported < 0) notExported = characters ? 0 : read;
				ObtainDatesFile.Files(characters, true, read, notExported, goodEmpty, out bool d, out bool g);
				Assert.AreEqual(dates, d, when + ": dates file");
				Assert.AreEqual(good, g, when + ": GOOD file");
			}
			Files(false, 3, true, true, false, "dates alone: only their file, no empty GOOD");
			Files(false, 3, false, true, true, "dates with weapons: both files");
			Files(true, 3, false, false, true, "with Characters: dates go into GOOD");
			Files(false, 0, true, false, true, "nothing read: GOOD as before, no empty dates file");
			Files(true, 3, true, true, false, "Characters ticked, none read, nothing else: only the dates file", notExported: 3);
			Files(true, 3, false, true, true, "Characters ticked, none read, weapons read: both files", notExported: 3);
			Files(true, 40, false, true, true, "only some characters read: GOOD with their dates, plus the dates file", notExported: 35);

			string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "IK_obtained_" + Guid.NewGuid().ToString("N"));
			try
			{
				var dates = new Dictionary<string, DateTime> { ["Lisa"] = new DateTime(2022, 5, 6), ["Amber"] = new DateTime(2020, 9, 27), ["Traveler"] = new DateTime(2020, 9, 27) };
				string file = ObtainDatesFile.Write(dir, dates, new DateTime(2026, 12, 2, 9, 5, 0));
				Assert.AreEqual(System.IO.Path.Combine(dir, "genshinData_obtained_2026_12_02_09_05.json"), file);
				string json = System.IO.File.ReadAllText(file);
				var back = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
				CollectionAssert.AreEqual(new[] { "Amber", "Lisa", "Traveler" }, new List<string>(back.Keys), "sorted by key");
				Assert.AreEqual("2022-05-06", back["Lisa"]);
				Assert.AreEqual("2020-09-27", back["Traveler"]);

				// Found by the review: the dates are Gregorian whatever the Windows region (th-TH counts years from 543 BC).
				var culture = System.Threading.Thread.CurrentThread.CurrentCulture;
				try
				{
					System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("th-TH");
					StringAssert.Contains(ObtainDatesFile.ToJson(dates), "\"2022-05-06\"");
				}
				finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
			}
			finally
			{
				if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
			}
		}

		private static T Field<T>(object form, string name) =>
			(T)form.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public).GetValue(form);

		// Whether the control itself is set to show (Visible is false for every control of a window not on screen).
		private static bool SetVisible(Control c) =>
			(bool)typeof(Control).GetMethod("GetState", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(c, new object[] { 2 });

		[TestMethod]
		public void EveryLookHasTheBoxOffByDefaultAndTheyAgree()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				Assert.IsFalse(settings.ReadObtainDates, "off by default");
				settings.ScanCharacters = true;
				settings.EquipWeapons = settings.EquipArtifacts = false;   // so only characters and obtain dates use the names

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					foreach (var form in new Form[] { simple, advanced, classic }) SimpleLookTests.Bind(form);
					var boxes = new[] { ("Simple", simple.ObtainDates), ("Advanced", advanced.ObtainDates), ("Classic", classic.ObtainDates) };
					foreach (var (look, box) in boxes)
					{
						Assert.AreEqual("Read obtain dates", box.Text, look);
						Assert.IsFalse(box.Checked, look + ": off");
						Assert.IsTrue(box.Enabled, look + ": usable while Characters is scanned");
					}
					Assert.IsTrue(SetVisible(simple.ObtainDates), "Simple: shown under Characters");

					// Advanced (the user's pick, 2026-12-03): its own box under Characters, not inside it.
					var characters = Field<GroupBox>(advanced, "charactersGroup");
					var own = Field<GroupBox>(advanced, "obtainDatesGroup");
					Assert.AreSame(own, advanced.ObtainDates.Parent, "Advanced: in its own box");
					Assert.AreSame(own, Field<Label>(advanced, "obtainDatesHint").Parent, "Advanced: its note too");
					Assert.AreEqual("Obtain dates", own.Text);
					Assert.IsTrue(own.Top > characters.Bottom, "Advanced: under the Characters box");
					var groups = advanced.Controls.OfType<GroupBox>().ToList();
					foreach (var g in groups)
					{
						Assert.IsTrue(advanced.ClientRectangle.Contains(g.Bounds), g.Text + " inside the window");
						foreach (var other in groups)
							Assert.IsTrue(g == other || !g.Bounds.IntersectsWith(other.Bounds), g.Text + " overlaps " + other.Text);
						foreach (Control c in g.Controls)
							Assert.IsTrue(new Rectangle(Point.Empty, g.Size).Contains(c.Bounds), $"{g.Text}: {c.Text} fits in its box");
					}

					advanced.ObtainDates.Checked = true;   // as a click would
					Assert.IsTrue(settings.ReadObtainDates);
					Assert.IsTrue(simple.ObtainDates.Checked && classic.ObtainDates.Checked, "the other looks follow the setting");

					// The dates can be read on their own (the user's request), so Characters off doesn't grey or hide it.
					simple.Characters.Checked = false;
					Assert.IsTrue(SetVisible(simple.ObtainDates) && simple.ObtainDates.Enabled, "Simple: still shown and usable");
					Assert.IsTrue(advanced.ObtainDates.Enabled, "Advanced: usable while the rest of the Characters box is greyed");
					Assert.IsFalse(advanced.CharacterCount.Enabled, "Advanced: the rest of the box is greyed");
					Assert.IsTrue(Field<Label>(advanced, "obtainDatesHint").Enabled, "Advanced: its note isn't greyed");
					Assert.IsTrue(classic.ObtainDates.Enabled, "Classic: usable without Characters to scan");
					Assert.IsTrue(advanced.TravelerName.Enabled && advanced.WandererName.Enabled, "the custom names match archive names, so they stay usable");

					settings.ReadObtainDates = false;
					Assert.IsFalse(advanced.WandererName.Enabled, "nothing uses the names now");
					Assert.IsTrue(advanced.ObtainDates.Enabled && classic.ObtainDates.Enabled, "the box itself stays usable");

					settings.ScanCharacters = true;
					Assert.IsTrue(SetVisible(simple.ObtainDates) && advanced.ObtainDates.Enabled && classic.ObtainDates.Enabled, "with Characters");
				}
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		// Found by the step 4 review: a zoom puts the controls back where they were at the first zoom; the
		// "Use standard settings" link, outside the flow, must still end up on the Materials row.
		[TestMethod]
		public void UseStandardStaysOnTheMaterialsRowThroughZoomsAndChanges()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				settings.MinimumWeaponRarity = 4;   // not standard, so the link shows
				using (var simple = new SimpleForm())
				{
					SimpleLookTests.Bind(simple);
					// No ShowSummaries here: setting changes place the link themselves, and after a zoom only the
					// window's own Zoomed does, which is what this checks.
					void Check(string when)
					{
						var link = simple.UseStandard;
						var group = link.Parent;
						var materials = group.RectangleToClient(simple.Materials.Parent.RectangleToScreen(simple.Materials.Bounds));
						int linkMiddle = link.Top + link.Height / 2, rowMiddle = materials.Top + materials.Height / 2;
						Assert.IsTrue(Math.Abs(linkMiddle - rowMiddle) <= 2, $"{when}: link {link.Bounds} on the Materials row {materials}");
						Assert.IsFalse(link.Bounds.IntersectsWith(materials), $"{when}: link {link.Bounds} clear of the Materials box {materials}");
						foreach (Control c in simple.Materials.Parent.Controls)
						{
							if (c == simple.Materials || !SetVisible(c)) continue;
							var r = group.RectangleToClient(c.Parent.RectangleToScreen(c.Bounds));
							Assert.IsFalse(link.Bounds.IntersectsWith(r), $"{when}: link {link.Bounds} over {c.Text} {r}");
						}
					}

					Check("at first");
					settings.ScanCharacters = false;
					Check("Characters unticked");
					Zoom.Set(simple, 125);
					Check("zoomed with Characters unticked");
					settings.ScanCharacters = true;
					Check("Characters ticked again");
					Zoom.Set(simple, 150);
					Check("zoomed again with Characters ticked");
					Zoom.Set(simple, 100);
					Check("back to 100%");
				}
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}
	}
}
