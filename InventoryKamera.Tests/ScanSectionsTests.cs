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
			Assert.IsTrue(ScanSections.NamesUsed(false, false, false, false, false, obtainDates: true), "obtain dates match archive names to them");

			// ScanCharDevItems and ScanMaterials too: they decide whether Scan is greyed.
			foreach (var name in new[] { "ScanWeapons", "ScanArtifacts", "ScanCharacters", "EquipWeapons", "EquipArtifacts", "ReadObtainDates",
				"ScanCharDevItems", "ScanMaterials" })
				Assert.IsTrue(ScanSections.Affects(name), name);
			Assert.IsFalse(ScanSections.Affects("TravelerName"));
			Assert.IsFalse(ScanSections.Affects(null));
		}

		[TestMethod]
		public void AnyOneTickIsEnoughToScan()
		{
			// weapons, artifacts, characters, devItems, materials, obtainDates
			Assert.IsFalse(ScanSections.AnythingToScan(false, false, false, false, false, false), "nothing ticked");
			for (int i = 0; i < 6; i++)
			{
				var on = new bool[6];
				on[i] = true;
				Assert.IsTrue(ScanSections.AnythingToScan(on[0], on[1], on[2], on[3], on[4], on[5]), $"only option {i} ticked");
			}
		}

		[TestMethod]
		public void ScanIsGreyedInEveryLookWhileNothingIsTicked()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				void Set(bool weapons, bool artifacts, bool characters, bool devItems, bool materials, bool obtainDates)
				{
					settings.ScanWeapons = weapons; settings.ScanArtifacts = artifacts; settings.ScanCharacters = characters;
					settings.ScanCharDevItems = devItems; settings.ScanMaterials = materials; settings.ReadObtainDates = obtainDates;
				}
				Set(true, true, true, true, true, false);

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					SimpleLookTests.Bind(simple);
					SimpleLookTests.Bind(advanced);
					SimpleLookTests.Bind(classic);
					var buttons = new[] { Field<Button>(simple, "scan"), Field<Button>(advanced, "scan"), Field<Button>(classic, "StartScan_Button") };
					void Expect(bool on, string when)
					{
						foreach (var b in buttons)
						{
							Assert.AreEqual(on, b.Enabled, $"{when}: {b.FindForm().GetType().Name}");
							Assert.AreEqual(on ? "Scan Genshin" : ScanSections.NothingSelected, b.Text, $"{when}: {b.FindForm().GetType().Name} text");
						}
					}

					foreach (var tip in new[] { Field<ToolTip>(simple, "tips"), Field<ToolTip>(advanced, "tips"), Field<ToolTip>(classic, "ZeroMeansAllTooltips") })
						Assert.AreEqual(ObtainDatesText.TipShowMs, tip.AutoPopDelay, "the obtain-dates tip stays up long enough to read");

					// The reworded tips (TipText) are the ones shown, the same in every look.
					var advancedTips = Field<ToolTip>(advanced, "tips");
					Assert.AreEqual(TipText.DevItems, advancedTips.GetToolTip(advanced.DevItems));
					Assert.AreEqual(TipText.EquipWeapons, advancedTips.GetToolTip(advanced.EquipWeapons));
					Assert.AreEqual(TipText.EquipArtifacts, advancedTips.GetToolTip(advanced.EquipArtifacts));
					Assert.AreEqual(TipText.DevItems, Field<ToolTip>(classic, "ZeroMeansAllTooltips").GetToolTip(Field<Control>(classic, "CharDevItems_CheckBox")));
					Assert.AreEqual(TipText.TravelerNameEmpty, Field<ToolTip>(classic, "customNameToolTip").GetToolTip(Field<Control>(classic, "travelerNameTextBox")),
						"Classic's empty Traveler box says what empty means, as in Advanced");
					Assert.AreEqual(TipText.OpenOptimizer, advancedTips.GetToolTip(Field<Control>(advanced, "OpenOptimizer")));
					Assert.AreEqual(TipText.OpenOptimizer, Field<ToolTip>(simple, "tips").GetToolTip(Field<Control>(simple, "OpenOptimizer")));
					foreach (var (tip, control, text) in new[] {
						("equipWeaponToolTip", "EquipWeaponsCheckBox", TipText.EquipWeapons),
						("equipArtifactsToolTip", "EquipArtifactsCheckBox", TipText.EquipArtifacts),
						("screenshotsToolTip", "LogScreenshotsCheckBox", TipText.LogScreenshots),
						("ZeroMeansAllTooltips", "NumOfCharToScanControl", TipText.CharacterCountZeroAll),
						("ZeroMeansAllTooltips", "SortByObtainedControl", TipText.ArtifactPagesZeroAll) })
					{
						var t = Field<ToolTip>(classic, tip);
						Assert.AreEqual(text, t.GetToolTip(Field<Control>(classic, control)), $"Classic {control}");
						Assert.AreEqual(TipText.ShowMs, t.AutoPopDelay, $"Classic {tip} stays up long enough to read");
					}
					Assert.AreEqual(TipText.InventoryKey, Field<ToolStripTextBox>(classic, "inventoryToolStripTextBox").ToolTipText);
					StringAssert.StartsWith(TipText.NameClash("Amber"), "Amber is already another character's name.");

					Expect(true, "everything ticked");
					Set(false, false, false, false, false, false);
					Expect(false, "nothing ticked");
					settings.ReadObtainDates = true;
					Expect(true, "only obtain dates");
					settings.ReadObtainDates = false;
					settings.ScanCharDevItems = true;
					Expect(true, "only dev items");
					settings.ScanCharDevItems = false;
					settings.ScanMaterials = true;
					Expect(true, "only materials");
					settings.ScanMaterials = false;
					Expect(false, "unticked again");
					advanced.Weapons.Checked = true;   // through the tick, as a click would
					Expect(true, "weapons ticked in Advanced");
				}
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		[TestMethod]
		public void TheObtainDatesTipIsShortLines()
		{
			// The first wording was one long run of sentences; now one idea per short line, shown long enough to read.
			foreach (var line in ObtainDatesText.Tip.Split('\n'))
				Assert.IsTrue(line.Length <= 70, $"line too long ({line.Length}): {line}");
			StringAssert.Contains(ObtainDatesText.Tip, "Character Archive");
			StringAssert.Contains(ObtainDatesText.Tip, "With Characters ticked");
			StringAssert.Contains(ObtainDatesText.Tip, "Without Characters");
			StringAssert.Contains(ObtainDatesText.Tip, "genshinData_obtained_");
			Assert.IsTrue(ObtainDatesText.TipShowMs >= 15000);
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
