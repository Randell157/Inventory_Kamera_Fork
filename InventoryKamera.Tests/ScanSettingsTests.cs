using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;

namespace InventoryKamera.Tests
{
	// 1.9.0 step 1: a scan works from the settings as they were when Scan was pressed. Before, ticks changed
	// mid-scan changed the rest of the scan and which files it wrote (a 1.8.0 known limit). Offline.
	[TestClass]
	public sealed class ScanSettingsTests
	{
		[TestMethod]
		public void ChangesDuringAScanApplyToTheNextScanOnly()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var live = Properties.Settings.Default;
				live.ScanCharacters = false;
				live.ReadObtainDates = true;
				live.EquipWeapons = true;
				live.MinimumWeaponRarity = 4;
				live.LogScreenshots = false;
				live.TravelerName = "Aether";

				var copy = ScanSettings.Freeze();

				// The user changes boxes while the scan runs.
				live.ScanCharacters = true;
				live.ReadObtainDates = false;
				live.EquipWeapons = false;
				live.MinimumWeaponRarity = 1;
				live.LogScreenshots = true;
				live.TravelerName = "Lumine";

				var now = ScanSettings.Current;
				Assert.AreSame(copy, now, "the scan keeps using the copy taken at Scan");
				Assert.IsFalse(now.ScanCharacters);
				Assert.IsTrue(now.ReadObtainDates);
				Assert.IsTrue(now.EquipWeapons);
				Assert.AreEqual(4m, now.MinimumWeaponRarity);
				Assert.IsFalse(now.LogScreenshots);
				Assert.AreEqual("Aether", now.TravelerName);

				// The end of the scan picks its files from the copy: dates-only, so the dates file and no GOOD file,
				// although Characters is ticked by now.
				ObtainDatesFile.Files(now.ScanCharacters, now.ReadObtainDates, 5, 5, goodEmpty: true, out bool dates, out bool good);
				Assert.IsTrue(dates, "dates file written, as set when Scan was pressed");
				Assert.IsFalse(good, "no empty GOOD file");

				ScanSettings.Release();
				Assert.AreSame(copy, ScanSettings.LastScan, "the scan's copy is kept for Open Genshin Optimizer");
				var after = ScanSettings.Current;
				Assert.IsTrue(after.ScanCharacters && !after.ReadObtainDates && !after.EquipWeapons, "after the scan: the live settings again");
				Assert.AreEqual(1m, after.MinimumWeaponRarity);
				Assert.AreEqual("Lumine", after.TravelerName);
			}
			finally
			{
				ScanSettings.Release();
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
			}
		}

		// Found by the step 1 review: Open Genshin Optimizer after a scan rebuilt the export from the live
		// settings, so unticking Equip weapons afterwards uploaded something other than the file.
		[TestMethod]
		public void OptimizerExportUsesTheScansSettings()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var live = Properties.Settings.Default;
				live.EquipWeapons = true;
				var copy = ScanSettings.Freeze();
				ScanSettings.Release();
				live.EquipWeapons = false;   // after the scan

				GOOD Built(ScanSettings settings)
				{
					var data = new global::InventoryKamera.InventoryKamera();
					data.Inventory.Weapons.Add(new Weapon("DullBlade", 90, true, 1, false, "Amber", 0, 5));
					return new GOOD(data, settings);
				}
				Assert.AreEqual("Amber", Built(copy).Weapons.Single().EquippedCharacter, "the scan's settings: equipped as in the file");
				Assert.AreEqual("", Built(null).Weapons.Single().EquippedCharacter, "no copy given: the current settings");
			}
			finally
			{
				ScanSettings.Release();
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
			}
		}

		[TestMethod]
		public void OutsideAScanCurrentFollowsTheLiveSettings()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				ScanSettings.Release();
				var live = Properties.Settings.Default;
				live.MinimumArtifactLevel = 8;
				Assert.AreEqual(8m, ScanSettings.Current.MinimumArtifactLevel);
				live.MinimumArtifactLevel = 12;
				Assert.AreEqual(12m, ScanSettings.Current.MinimumArtifactLevel, "no stale copy when no scan is running");
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
			}
		}
	}
}
