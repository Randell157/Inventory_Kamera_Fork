using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Drawing;
using System.IO;
using Choice = InventoryKamera.WeaponScraper.CardChoice;

namespace InventoryKamera.Tests
{
	// 1.8.0 step 1: a character holding a weapon below the minimum rarity or level got a made-up starter
	// weapon in the export (seen in the 22 Nov scan: 19 characters, ids 306-324). Held weapons are now read
	// when characters are scanned with weapons equipped; spare ones are still left out.
	[TestClass]
	public sealed class WeaponFilterTests
	{
		// belowRarity, belowLevel, sortByLevel, keepHeld, equipped
		[TestMethod]
		public void WeaponsAboveTheFiltersAreAlwaysScanned()
		{
			foreach (bool sortByLevel in new[] { false, true })
				foreach (bool keepHeld in new[] { false, true })
					foreach (bool equipped in new[] { false, true })
						Assert.AreEqual(Choice.Scan, WeaponScraper.Choose(false, false, sortByLevel, keepHeld, equipped));
		}

		[TestMethod]
		public void WithoutCharactersTheScanStopsAtTheCutoffAsBefore()
		{
			// Sorted by rarity: the first card below the minimum rarity ends the scan, held or not.
			Assert.AreEqual(Choice.Stop, WeaponScraper.Choose(true, false, false, false, equipped: true));
			Assert.AreEqual(Choice.Stop, WeaponScraper.Choose(true, true, false, false, false));
			// A low-level card in a rarity-sorted list is skipped, not the end of the list.
			Assert.AreEqual(Choice.Skip, WeaponScraper.Choose(false, true, false, false, false));
			// Sorted by level: the other way round.
			Assert.AreEqual(Choice.Stop, WeaponScraper.Choose(false, true, true, false, false));
			Assert.AreEqual(Choice.Skip, WeaponScraper.Choose(true, false, true, false, true));
		}

		[TestMethod]
		public void WithCharactersHeldWeaponsBelowTheFiltersAreRead()
		{
			Assert.AreEqual(Choice.Scan, WeaponScraper.Choose(true, false, false, true, equipped: true), "a held 1-2★ weapon");
			Assert.AreEqual(Choice.Scan, WeaponScraper.Choose(false, true, true, true, equipped: true), "a held low-level weapon");
			Assert.AreEqual(Choice.Skip, WeaponScraper.Choose(true, false, false, true, equipped: false), "a spare 1-2★ weapon is left out");
			Assert.AreEqual(Choice.Skip, WeaponScraper.Choose(true, true, true, true, equipped: false), "and the scan goes on to find the held ones");
		}

		// Crops saved by the 2 Dec rescan (account data, so not in the repo): a Dull Blade held by a character
		// (1★, equipped) and a spare Messenger (3★, not equipped). The two reads Choose depends on.
		private static Bitmap RealCrop(string file)
		{
			var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
			if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
			var path = Path.Combine(folder, file);
			if (!File.Exists(path)) Assert.Inconclusive($"{path} is missing.");
			return new Bitmap(path);
		}

		[TestMethod]
		public void RealHeldOneStarCardIsReadAsHeldBelowTheMinimum()
		{
			using (var name = RealCrop("weapon-held-1star-name-1920x1080.png"))
			using (var equipped = RealCrop("weapon-held-1star-equipped-1920x1080.png"))
			{
				int rarity = InventoryScraper.GetQuality(name);
				Assert.AreEqual(1, rarity, "Dull Blade is 1★");
				Assert.IsTrue(InventoryScraper.LooksEquipped(equipped), "held by a character");
				Assert.AreEqual(Choice.Scan, WeaponScraper.Choose(rarity < 3, false, false, true, InventoryScraper.LooksEquipped(equipped)));
			}
		}

		[TestMethod]
		public void RealSpareThreeStarCardIsAboveTheMinimumAndNotHeld()
		{
			using (var name = RealCrop("weapon-spare-3star-name-1920x1080.png"))
			using (var equipped = RealCrop("weapon-spare-3star-equipped-1920x1080.png"))
			{
				Assert.AreEqual(3, InventoryScraper.GetQuality(name), "Messenger is 3★");
				Assert.IsFalse(InventoryScraper.LooksEquipped(equipped), "nobody holds it");
			}
		}
	}
}
