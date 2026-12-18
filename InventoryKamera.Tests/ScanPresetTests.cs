using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using System;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Reflection;
using JsonProvider = InventoryKamera.Properties.JsonUserSettingsProvider;

namespace InventoryKamera.Tests
{
	// 1.10.0 step 1: scan presets without UI. Every test reads and writes its own settings.json copy in %TEMP%
	// through the app's real JSON settings provider, never the user's own file.
	[TestClass]
	public sealed class ScanPresetTests
	{
		private static readonly FieldInfo HadSettings =
			typeof(JsonProvider).GetField("hadSettingsBeforeThisLaunch", BindingFlags.Static | BindingFlags.NonPublic);

		private string folder;
		private object hadSettings;

		[TestInitialize]
		public void UseOwnSettingsFolder()
		{
			folder = Path.Combine(Path.GetTempPath(), "InventoryKamera.Tests", "presets-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			hadSettings = HadSettings.GetValue(null);   // the first read of this run records it; keep it as it was
		}

		[TestCleanup]
		public void Restore()
		{
			JsonProvider.FileForTests = null;
			HadSettings.SetValue(null, hadSettings);
			try { Directory.Delete(folder, true); } catch (IOException) { }
		}

		private string FilePath => Path.Combine(folder, "settings.json");

		// A launch: fresh settings read from the test's file.
		private Properties.Settings Launch()
		{
			JsonProvider.FileForTests = FilePath;
			var settings = new Properties.Settings();
			_ = settings.ScanWeapons;   // read the file now
			return settings;
		}

		private static void AssertValues(ScanPreset preset, ApplicationSettingsBase settings)
		{
			foreach (var name in ScanPresets.Names)
				Assert.AreEqual(preset.Values[name], settings[name], $"{preset.Name}: {name}");
		}

		// A settings file as 1.9.5 writes it: every setting it knows, no preset settings.
		private void WriteOldFile(Action<JObject> change)
		{
			JsonProvider.FileForTests = FilePath;
			var defaults = new Properties.Settings();
			var json = new JObject();
			foreach (SettingsProperty property in defaults.Properties)
				if (property.Name != "ScanPresets" && property.Name != "SelectedPreset")
					json[property.Name] = (string)property.DefaultValue ?? "";
			change(json);
			File.WriteAllText(FilePath, json.ToString());
		}

		[TestMethod]
		public void BuiltInsHoldEveryScanSettingWithThePickedValues()
		{
			var settings = Launch();
			var builtIns = ScanPresets.BuiltIns(settings);
			CollectionAssert.AreEqual(new[] { "Standard scan", "Full complete scan", "Genshin Optimizer update", "Nothing" },
				builtIns.Select(p => p.Name).ToArray());
			Assert.AreEqual(15, ScanPresets.Names.Length);
			foreach (var preset in builtIns)
			{
				Assert.IsTrue(preset.BuiltIn);
				CollectionAssert.AreEquivalent(ScanPresets.Names, preset.Values.Keys.ToArray(), preset.Name);
				foreach (var name in ScanPresets.Names)
					Assert.AreEqual(settings.Properties[name].PropertyType, preset.Values[name].GetType(), $"{preset.Name}: {name} type");
			}

			var standard = builtIns[0].Values;
			foreach (var name in ScanPresets.Names)
				Assert.AreEqual(ScanPresets.Default(settings, name), standard[name], "Standard scan = new-install defaults: " + name);
			foreach (var name in new[] { "ScanWeapons", "ScanArtifacts", "ScanCharacters", "ScanCharDevItems", "ScanMaterials", "EquipWeapons", "EquipArtifacts" })
				Assert.AreEqual(true, standard[name], name);
			Assert.AreEqual(false, standard["ReadObtainDates"], "your pick: dates off");
			Assert.AreEqual(false, standard["CountCurrency"], "your pick: currency off");
			Assert.AreEqual(3m, standard["MinimumWeaponRarity"]);
			Assert.AreEqual(4m, standard["MinimumArtifactRarity"]);

			var full = builtIns[1].Values;
			foreach (var name in ScanPresets.Sections) Assert.AreEqual(true, full[name], "Full: " + name);
			Assert.AreEqual(1m, full["MinimumWeaponRarity"]);
			Assert.AreEqual(1m, full["MinimumWeaponLevel"]);
			Assert.AreEqual(1m, full["MinimumArtifactRarity"]);
			Assert.AreEqual(0m, full["MinimumArtifactLevel"]);
			Assert.AreEqual(0, full["SortByObtained"], "all pages");
			Assert.AreEqual(0, full["NumOfCharToScan"], "all characters");
			Assert.AreEqual(true, full["EquipWeapons"], "your pick: equip on");
			Assert.AreEqual(true, full["EquipArtifacts"]);

			var optimizer = builtIns[2].Values;
			foreach (var name in ScanPresets.Sections)
				Assert.AreEqual(name == "ScanWeapons" || name == "ScanArtifacts" || name == "ScanCharacters", optimizer[name], "Optimizer: " + name);
			foreach (var name in ScanPresets.Names.Except(ScanPresets.Sections))
				Assert.AreEqual(standard[name], optimizer[name], "Optimizer keeps Standard's limits: " + name);

			var nothing = builtIns[3].Values;
			foreach (var name in ScanPresets.Sections) Assert.AreEqual(false, nothing[name], "Nothing: " + name);
		}

		[TestMethod]
		public void ApplyingEachPresetSetsEveryValueAndEditedFollowsTheBoxes()
		{
			var settings = Launch();
			foreach (var preset in ScanPresets.BuiltIns(settings).Reverse())   // each starts from the one before
			{
				ScanPresets.Apply(preset, settings);
				AssertValues(preset, settings);
				Assert.AreEqual(preset.Name, ScanPresets.Selected(settings));
				Assert.IsFalse(ScanPresets.IsEdited(settings), preset.Name + " right after picking");

				settings.ScanMaterials = !settings.ScanMaterials;
				Assert.IsTrue(ScanPresets.IsEdited(settings), preset.Name + " after a box changed");
				settings.ScanMaterials = !settings.ScanMaterials;
				Assert.IsFalse(ScanPresets.IsEdited(settings), preset.Name + " after changing it back");

				settings.MinimumArtifactLevel = 20;
				Assert.IsTrue(ScanPresets.IsEdited(settings), preset.Name + " after a limit changed");
				Assert.AreEqual(preset.Name, ScanPresets.Selected(settings), "the pick stays; only the boxes changed");
				Assert.AreNotEqual(20m, ScanPresets.Find(settings, preset.Name).Values["MinimumArtifactLevel"], "the preset itself doesn't change");
			}

			// Reset puts the picked preset's boxes back.
			var nothing = ScanPresets.BuiltIns(settings)[3];
			ScanPresets.Apply(nothing, settings);
			settings.ScanWeapons = true;
			Assert.IsTrue(ScanPresets.IsEdited(settings));
			ScanPresets.Reset(settings);
			Assert.IsFalse(settings.ScanWeapons);
			Assert.IsFalse(ScanPresets.IsEdited(settings));
			Assert.AreEqual("Nothing", ScanPresets.ShownName(settings));
		}

		[TestMethod]
		public void NewInstallStartsOnStandardScanWithNothingChanged()
		{
			Assert.IsFalse(File.Exists(FilePath));
			var settings = Launch();
			Assert.AreEqual("Standard scan", ScanPresets.PickAtStartup(settings));
			Assert.AreEqual("Standard scan", ScanPresets.Selected(settings));
			AssertValues(ScanPresets.BuiltIns(settings)[0], settings);
			Assert.IsFalse(ScanPresets.IsEdited(settings));

			var next = Launch();
			Assert.AreEqual("Standard scan", next.SelectedPreset, "saved");
			Assert.IsNull(ScanPresets.PickAtStartup(next), "the next launch keeps it");
		}

		[TestMethod]
		public void OldSettingsFileLoadsUnchangedAndOpensOnStandardScanEdited()
		{
			WriteOldFile(json =>
			{
				json["ScanMaterials"] = "False";
				json["ReadObtainDates"] = "True";
				json["MinimumWeaponRarity"] = "4";
				json["MinimumArtifactLevel"] = "16";
				json["SortByObtained"] = "3";
				json["NumOfCharToScan"] = "12";
				json["Look"] = "2";
				json["TravelerName"] = "Aether";
			});
			var before = JObject.Parse(File.ReadAllText(FilePath));

			var settings = Launch();
			foreach (var property in before.Properties())
			{
				var setting = settings.Properties[property.Name];
				if (setting.SerializeAs != SettingsSerializeAs.String) continue;   // Executables (XML) isn't a scan setting
				var saved = System.ComponentModel.TypeDescriptor.GetConverter(setting.PropertyType).ConvertFromInvariantString(property.Value.ToString());
				Assert.AreEqual(saved, settings[property.Name], "loaded as saved: " + property.Name);
			}
			Assert.AreEqual("", settings.ScanPresets, "no presets in an old file");
			Assert.AreEqual("", settings.SelectedPreset, "no pick yet");

			Assert.AreEqual("Standard scan", ScanPresets.PickAtStartup(settings));
			Assert.AreEqual("Standard scan (edited)", ScanPresets.ShownName(settings), "no Custom (your pick): Standard scan, edited");
			Assert.AreEqual(false, settings.ScanMaterials);
			Assert.AreEqual(true, settings.ReadObtainDates);
			Assert.AreEqual(4m, settings.MinimumWeaponRarity);
			Assert.AreEqual(16m, settings.MinimumArtifactLevel);
			Assert.AreEqual(3, settings.SortByObtained);
			Assert.AreEqual(12, settings.NumOfCharToScan);
			Assert.AreEqual(0, ScanPresets.Customs(settings).Count);

			var after = JObject.Parse(File.ReadAllText(FilePath));
			foreach (var property in before.Properties())
				Assert.AreEqual(property.Value.ToString(), after[property.Name]?.ToString(), "unchanged on disk: " + property.Name);
			Assert.AreEqual("Standard scan", (string)after["SelectedPreset"]);
			Assert.IsNull(ScanPresets.PickAtStartup(Launch()), "the next launch keeps it");
		}

		[TestMethod]
		public void OldSettingsMatchingABuiltInExactlyOpenOnIt()
		{
			WriteOldFile(json => { json["ScanCharDevItems"] = "False"; json["ScanMaterials"] = "False"; });
			Assert.AreEqual("Genshin Optimizer update", ScanPresets.PickAtStartup(Launch()));

			WriteOldFile(json => { });   // a Simple user who clicked "Use standard settings"
			Assert.AreEqual("Standard scan", ScanPresets.PickAtStartup(Launch()));

			WriteOldFile(json => { foreach (var name in ScanPresets.Sections) json[name] = "False"; });
			Assert.AreEqual("Nothing", ScanPresets.PickAtStartup(Launch()));

			WriteOldFile(json => { foreach (var name in ScanPresets.Sections) json[name] = "False"; json["MinimumWeaponLevel"] = "40"; });
			Assert.AreEqual("Standard scan", ScanPresets.PickAtStartup(Launch()), "one limit off: not exactly Nothing, so Standard scan (edited)");
		}

		[TestMethod]
		public void APickThatNoLongerExistsBecomesStandardScan()
		{
			foreach (var gone in new[] { "Gone preset", "Custom" })   // "Custom" from a 1.10.0 test build
			{
				WriteOldFile(json => { json["SelectedPreset"] = gone; json["ScanMaterials"] = "False"; });
				var settings = Launch();
				Assert.AreEqual("Standard scan", ScanPresets.PickAtStartup(settings), gone);
				Assert.AreEqual(false, settings.ScanMaterials, "boxes left alone");
				Assert.IsTrue(ScanPresets.IsEdited(settings), "shown as Standard scan (edited)");
			}
		}

		[TestMethod]
		public void YourPresetsSurviveARestartAndCanBeRenamedOverwrittenAndDeleted()
		{
			var settings = Launch();
			ScanPresets.PickAtStartup(settings);
			settings.ScanCharDevItems = false;
			settings.MinimumArtifactRarity = 5;
			settings.MinimumArtifactLevel = 20;
			settings.NumOfCharToScan = 8;
			Assert.IsNull(ScanPresets.SaveAs(settings, "  Weekly 5★  "));
			Assert.AreEqual("Weekly 5★", ScanPresets.Selected(settings), "saved and picked, trimmed");
			var weekly = ScanPresets.Capture("Weekly 5★", settings);

			settings = Launch();
			Assert.IsNull(ScanPresets.PickAtStartup(settings), "the pick still exists");
			var customs = ScanPresets.Customs(settings);
			Assert.AreEqual(1, customs.Count);
			Assert.AreEqual("Weekly 5★", customs[0].Name);
			Assert.IsFalse(customs[0].BuiltIn);
			AssertValues(customs[0], settings);
			foreach (var name in ScanPresets.Names) Assert.AreEqual(weekly.Values[name], customs[0].Values[name], "after restart: " + name);
			Assert.IsFalse(ScanPresets.IsEdited(settings));
			CollectionAssert.AreEqual(new[] { "Standard scan", "Full complete scan", "Genshin Optimizer update", "Nothing", "Weekly 5★" },
				ScanPresets.All(settings).Select(p => p.Name).ToArray(), "built-ins first, then yours");

			// Picking another and coming back applies the saved values.
			ScanPresets.Apply(ScanPresets.BuiltIns(settings)[1], settings);
			ScanPresets.Apply(ScanPresets.Find(settings, "weekly 5★"), settings);
			AssertValues(customs[0], settings);

			// Overwrite with a change; rename (pick follows); a second one; delete the picked one → Standard scan.
			settings.NumOfCharToScan = 4;
			Assert.IsTrue(ScanPresets.IsEdited(settings));
			Assert.IsNull(ScanPresets.Overwrite(settings, "WEEKLY 5★"));
			Assert.IsFalse(ScanPresets.IsEdited(settings));
			Assert.IsNull(ScanPresets.Rename(settings, "Weekly 5★", "Sunday"));
			Assert.AreEqual("Sunday", ScanPresets.Selected(settings));
			Assert.IsNull(ScanPresets.Rename(settings, "Sunday", "sunday"), "your own name in another case");
			settings.ScanMaterials = false;
			Assert.IsNull(ScanPresets.SaveAs(settings, "No materials"));

			settings = Launch();
			CollectionAssert.AreEqual(new[] { "sunday", "No materials" }, ScanPresets.Customs(settings).Select(p => p.Name).ToArray());
			Assert.AreEqual(4, ScanPresets.Find(settings, "sunday").Values["NumOfCharToScan"], "overwrite kept");
			Assert.AreEqual("No materials", ScanPresets.Selected(settings));
			Assert.IsNull(ScanPresets.Delete(settings, "no MATERIALS"));
			Assert.AreEqual("Standard scan (edited)", ScanPresets.ShownName(settings), "deleting the picked one shows Standard scan (edited)");
			Assert.AreEqual(false, settings.ScanMaterials, "boxes stay as they are");
			Assert.AreEqual("sunday", ScanPresets.Customs(Launch()).Single().Name);
		}

		[TestMethod]
		public void BadNamesAreRefusedWithAReason()
		{
			var settings = Launch();
			Assert.IsNull(ScanPresets.SaveAs(settings, "My Preset"));
			var refused = new[] {
				("", "Type a name"), ("   ", "Type a name"), (null, "Type a name"),
				("standard SCAN", "the app uses"), ("custom", "the app uses"), ("DEFAULT", "the app uses"), ("NOTHING", "the app uses"),
				("Full complete scan ", "the app uses"), ("genshin optimizer update", "the app uses"),
				("my preset", "already have"), (" MY PRESET ", "already have"),
				(new string('a', 41), "40 characters"), ("Weekly (edited)", "(edited)"),
			};
			foreach (var (name, reason) in refused)
			{
				var problem = ScanPresets.NameProblem(settings, name);
				Assert.IsNotNull(problem, $"\"{name}\" refused");
				StringAssert.Contains(problem, reason, $"\"{name}\"");
				Assert.AreEqual(problem, ScanPresets.SaveAs(settings, name), "SaveAs gives the same reason");
			}
			Assert.IsNull(ScanPresets.NameProblem(settings, new string('a', 40)));
			Assert.AreEqual(1, ScanPresets.Customs(settings).Count, "nothing refused was saved");

			Assert.IsNull(ScanPresets.SaveAs(settings, "Other"));
			StringAssert.Contains(ScanPresets.Rename(settings, "Other", "MY PRESET"), "already have");
			StringAssert.Contains(ScanPresets.Rename(settings, "Other", "Nothing"), "the app uses");
			StringAssert.Contains(ScanPresets.Rename(settings, "Standard scan", "Mine"), "can't be renamed");
			StringAssert.Contains(ScanPresets.Delete(settings, "Nothing"), "can't be deleted");
			StringAssert.Contains(ScanPresets.Overwrite(settings, "Full complete scan"), "can't be changed");
			StringAssert.Contains(ScanPresets.Delete(settings, "Missing"), "no preset named");
			Assert.AreEqual(4, ScanPresets.BuiltIns(settings).Count);
		}

		[TestMethod]
		public void BadSavedPresetsLoadSafely()
		{
			var settings = Launch();
			settings.ScanPresets = "[{not json";
			Assert.AreEqual(0, ScanPresets.Customs(settings).Count, "broken JSON reads as none");

			settings.ScanPresets = new JArray(
				new JObject { ["name"] = "Odd", ["values"] = new JObject {
					["ScanWeapons"] = "False",
					["MinimumWeaponRarity"] = "9",      // out of range
					["MinimumArtifactLevel"] = "2.5",   // not a whole level
					["NumOfCharToScan"] = "101",        // more than the boxes allow (100)
					["SortByObtained"] = "50",          // more than the boxes allow (10)
					["EquipArtifacts"] = null,
					// the rest missing, as from an older or newer version
				} },
				new JObject { ["name"] = "odd" },           // repeated name
				new JObject { ["name"] = "Standard scan" }, // built-in name
				new JObject { ["name"] = "  " },
				new JObject { ["name"] = new JObject() },   // not text
				new JObject { ["name"] = new JArray("x") },
				new JObject { ["name"] = "Lots", ["values"] = new JObject { ["NumOfCharToScan"] = "lots", ["SortByObtained"] = "10" } },
				"not an object").ToString();
			settings.SelectedPreset = "Someone's";   // startup looks the pick up through the whole list
			Assert.AreEqual("Standard scan", ScanPresets.PickAtStartup(settings), "a bad list never crashes startup");

			var customs = ScanPresets.Customs(settings);
			CollectionAssert.AreEqual(new[] { "Odd", "Lots" }, customs.Select(p => p.Name).ToArray());
			Assert.AreEqual(10, customs[1].Values["SortByObtained"], "the highest the box allows is kept");
			Assert.AreEqual(0, customs[1].Values["NumOfCharToScan"], "not a number: Standard's (all)");
			var odd = customs[0].Values;
			var standard = ScanPresets.BuiltIns(settings)[0].Values;
			Assert.AreEqual(false, odd["ScanWeapons"], "a good value is kept");
			foreach (var name in ScanPresets.Names.Where(n => n != "ScanWeapons"))
				Assert.AreEqual(standard[name], odd[name], "falls back to Standard scan's: " + name);

			ScanPresets.Apply(customs[0], settings);   // and applies without a bad value
			Assert.AreEqual(3m, settings.MinimumWeaponRarity);
		}
	}
}
