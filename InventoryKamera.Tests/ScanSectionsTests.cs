using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Reflection;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.8.0 step 1b: a section's options are greyed and locked while its scan is unticked, in Advanced and
	// Classic (mockup "section-greying", pick A). Offline; windows are created but never shown.
	[TestClass]
	public sealed class ScanSectionsTests
	{
		[TestMethod]
		public void CustomNamesAreNeededWhileAnythingUsesThem()
		{
			// characters, weapons, equipWeapons, artifacts, equipArtifacts
			Assert.IsTrue(ScanSections.NamesUsed(true, false, false, false, false), "the character scan reads them");
			Assert.IsTrue(ScanSections.NamesUsed(false, true, true, false, false), "equipping weapons matches owners");
			Assert.IsTrue(ScanSections.NamesUsed(false, false, false, true, true), "equipping artifacts matches owners");
			Assert.IsFalse(ScanSections.NamesUsed(false, true, false, true, false), "scanning without equipping");
			Assert.IsFalse(ScanSections.NamesUsed(false, false, true, false, true), "equip ticked but nothing scanned");
			Assert.IsFalse(ScanSections.NamesUsed(false, false, false, false, false), "materials only");

			foreach (var name in new[] { "ScanWeapons", "ScanArtifacts", "ScanCharacters", "EquipWeapons", "EquipArtifacts" })
				Assert.IsTrue(ScanSections.Affects(name), name);
			Assert.IsFalse(ScanSections.Affects("ScanMaterials"));
			Assert.IsFalse(ScanSections.Affects(null));
		}

		private static T Field<T>(object form, string name) =>
			(T)form.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);

		[TestMethod]
		public void AdvancedAndClassicGreyWhatWontBeScanned()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				settings.ScanWeapons = settings.ScanArtifacts = settings.ScanCharacters = true;
				settings.EquipWeapons = settings.EquipArtifacts = true;
				settings.MinimumWeaponRarity = 4;
				settings.SortByObtained = 3;
				settings.NumOfCharToScan = 5;

				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					SimpleLookTests.Bind(advanced);
					SimpleLookTests.Bind(classic);
					var weaponsBox = Field<GroupBox>(advanced, "weaponsGroup");
					var classicWeapons = new[] { Field<Control>(classic, "label2"), Field<Control>(classic, "WeaponRarityControl"),
						Field<Control>(classic, "MinimumWeaponLevelControl"), Field<Control>(classic, "EquipWeaponsCheckBox") };
					var classicArtifacts = new[] { Field<Control>(classic, "ArtifactRarityControl"), Field<Control>(classic, "SortByObtainedControl"),
						Field<Control>(classic, "artifactPagesHint"), Field<Control>(classic, "EquipArtifactsCheckBox") };
					var classicCharacters = new[] { Field<Control>(classic, "NumOfCharToScanControl"), Field<Control>(classic, "charactersHint") };
					var classicNames = new[] { Field<Control>(classic, "travelerNameTextBox"), Field<Control>(classic, "textBox2"), Field<Control>(classic, "label7") };

					void Expect(bool weapons, bool artifacts, bool characters, bool names, string when)
					{
						Assert.AreEqual(weapons, advanced.WeaponRarity.Enabled && advanced.WeaponLevel.Enabled && advanced.EquipWeapons.Enabled, when + ": Advanced weapons");
						Assert.AreEqual(artifacts, advanced.ArtifactRarity.Enabled && advanced.ArtifactPages.Enabled && advanced.EquipArtifacts.Enabled, when + ": Advanced artifacts");
						Assert.AreEqual(characters, advanced.CharacterCount.Enabled, when + ": Advanced characters");
						Assert.AreEqual(names, advanced.TravelerName.Enabled && advanced.Mannequin2Name.Enabled, when + ": Advanced names");
						foreach (var c in classicWeapons) Assert.AreEqual(weapons, c.Enabled, $"{when}: Classic {c.Name}");
						foreach (var c in classicArtifacts) Assert.AreEqual(artifacts, c.Enabled, $"{when}: Classic {c.Name}");
						foreach (var c in classicCharacters) Assert.AreEqual(characters, c.Enabled, $"{when}: Classic {c.Name}");
						foreach (var c in classicNames) Assert.AreEqual(names, c.Enabled, $"{when}: Classic {c.Name}");
						foreach (var box in new[] { (Control)advanced.TravelerName, advanced.Mannequin2Name, classicNames[0], classicNames[1] })
							Assert.AreEqual(!names, box.BackColor == System.Drawing.SystemColors.Control, $"{when}: {box.Name} field colour");
						Assert.IsTrue(weaponsBox.Enabled, when + ": the box itself stays enabled, so its title stays readable");
						Assert.IsTrue(advanced.Weapons.Enabled && advanced.Artifacts.Enabled && advanced.Characters.Enabled, when + ": the scan ticks stay usable");
					}

					Expect(true, true, true, true, "all on");

					advanced.Weapons.Checked = false;   // through the tick, as a click would
					Expect(false, true, true, true, "weapons unticked in Advanced");

					settings.ScanArtifacts = false;
					settings.ScanCharacters = false;
					Expect(false, false, false, false, "materials only");

					settings.ScanWeapons = true;
					Expect(true, false, false, true, "weapons with equip");
					settings.EquipWeapons = false;
					Expect(true, false, false, false, "weapons without equip");
					settings.ScanArtifacts = true;
					Expect(true, true, false, true, "artifacts with equip");

					settings.ScanCharacters = true;
					settings.EquipWeapons = true;
					Expect(true, true, true, true, "all on again");
					Assert.AreEqual(4, advanced.WeaponRarity.Value, "values kept through greying");
					Assert.AreEqual(3, advanced.ArtifactPages.Value);
					Assert.AreEqual(5, advanced.CharacterCount.Value);
					Assert.AreEqual(4m, settings.MinimumWeaponRarity);

					// Shown again after a change made while hidden: still right.
					settings.ScanCharacters = false;
					advanced.BecameShown();
					advanced.BecameHidden();
					classic.BecameShown();
					Expect(true, true, false, true, "after switching looks");

					Zoom.Set(advanced, 175);
					Zoom.Set(classic, 175);
					Expect(true, true, false, true, "at 175 %");
					settings.ScanWeapons = false;
					Expect(false, true, false, true, "changed at 175 %");
					Zoom.Set(advanced, 100);
					Zoom.Set(classic, 100);
					Expect(false, true, false, true, "back at 100 %");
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
