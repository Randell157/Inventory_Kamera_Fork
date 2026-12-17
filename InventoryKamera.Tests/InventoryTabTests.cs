using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryKamera.Tests
{
    // Inventory tab check: after clicking a tab, the scanner reads the tab's name at the top left
    // and retries until it shows the expected tab, or gives up so that section is skipped.
    [TestClass]
    public sealed class InventoryTabTests
    {
        private static readonly InventoryPage[] Tabs =
        {
            InventoryPage.Weapons, InventoryPage.Artifacts, InventoryPage.CharacterDevelopmentItems, InventoryPage.Materials,
        };

        // ---- Name check -------------------------------------------------------------------

        [DataTestMethod]
        [DataRow("Weapons", InventoryPage.Weapons)]
        [DataRow("Artifacts", InventoryPage.Artifacts)]
        [DataRow("Character Development\nItems", InventoryPage.CharacterDevelopmentItems)]
        [DataRow("Character Development Items", InventoryPage.CharacterDevelopmentItems)]
        [DataRow("Materials", InventoryPage.Materials)]
        // One- or two-letter OCR slips are still accepted.
        [DataRow("Matenals", InventoryPage.Materials)]
        [DataRow("Weapon", InventoryPage.Weapons)]
        [DataRow("Artfacts", InventoryPage.Artifacts)]
        [DataRow("Character Deve1opment\nltems", InventoryPage.CharacterDevelopmentItems)]
        public void HeaderNamesOnlyItsOwnTab(string header, InventoryPage expected)
        {
            foreach (var tab in Tabs)
                Assert.AreEqual(tab == expected, Navigation.HeaderShowsTab(header, tab),
                    $"header \"{header}\" checked as {tab}");
        }

        [DataTestMethod]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow("Inventory capacity 1527/2600")]
        [DataRow("Food")]
        [DataRow("Gadgets")]
        public void UnrelatedTextNamesNoTab(string header)
        {
            foreach (var tab in Tabs)
                Assert.IsFalse(Navigation.HeaderShowsTab(header, tab), $"\"{header}\" must not count as {tab}");
        }

        [DataTestMethod]
        [DataRow("materials", "materials", 0)]
        [DataRow("matenals", "materials", 2)]
        [DataRow("weapon", "weapons", 1)]
        [DataRow("", "abc", 3)]
        [DataRow("kitten", "sitting", 3)]
        public void EditDistanceCountsLetterChanges(string a, string b, int expected)
        {
            Assert.AreEqual(expected, Navigation.EditDistance(a, b));
            Assert.AreEqual(expected, Navigation.EditDistance(b, a));
        }

        // ---- Click, check, retry ------------------------------------------------------------

        [TestMethod]
        public void WrongTabThenRightTabClicksTwiceAndSucceeds()
        {
            var headers = new[] { "Weapons", "Materials" };
            int clicks = 0;
            var waits = new List<int>();

            // The header read after each click: first the old tab, then the requested one.
            bool ok = Navigation.SelectInventoryTab(InventoryPage.Materials,
                () => clicks++, () => headers[clicks - 1], waits.Add);

            Assert.IsTrue(ok);
            Assert.AreEqual(2, clicks);
            CollectionAssert.AreEqual(new[] { 1 }, waits, "one growing wait before the second click");
        }

        [TestMethod]
        public void RightTabFirstTimeClicksOnce()
        {
            int clicks = 0;
            var waits = new List<int>();
            Assert.IsTrue(Navigation.SelectInventoryTab(InventoryPage.CharacterDevelopmentItems,
                () => clicks++, () => "Character Development\nItems", waits.Add));
            Assert.AreEqual(1, clicks);
            Assert.AreEqual(0, waits.Count);
        }

        [TestMethod]
        public void TabThatNeverAppearsGivesUpAfterFiveTries()
        {
            int clicks = 0;
            var waits = new List<int>();

            bool ok = Navigation.SelectInventoryTab(InventoryPage.Materials,
                () => clicks++, () => "Weapons", waits.Add);

            Assert.IsFalse(ok, "the caller skips the section when this is false");
            Assert.AreEqual(5, clicks);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, waits, "waits grow and there is none after the last try");
        }

        // 1.9.5, live scan 16 Dec 2026: started in the open world, the inventory never opened and the tab was
        // clicked five times under "Scanning". Now each retry is named on screen, and after two failed tries the
        // inventory is opened again from the Paimon menu.
        [TestMethod]
        public void InventoryThatDidNotOpenIsOpenedAgainAfterTwoTries()
        {
            bool open = false;
            var steps = new List<string>();
            var beforeRetry = Navigation.BeforeRetry(InventoryPage.Weapons,
                wait => steps.Add("wait " + wait), () => { steps.Add("reopen"); open = true; }, status => steps.Add(status));

            bool ok = Navigation.SelectInventoryTab(InventoryPage.Weapons,
                () => steps.Add("click"), () => open ? "Weapons" : "", beforeRetry);

            Assert.IsTrue(ok);
            CollectionAssert.AreEqual(new[]
            {
                "click",
                "Finding Weapons tab, try 2 of 5…", "wait 1", "click",
                "Finding Weapons tab, try 3 of 5…", "reopen", "wait 2", "click",
            }, steps, string.Join(" | ", steps));
        }

        [TestMethod]
        public void TabNotFoundRetriesShowEachTryAndReopenOnce()
        {
            var statuses = new List<string>();
            int reopens = 0;
            var beforeRetry = Navigation.BeforeRetry(InventoryPage.CharacterDevelopmentItems, wait => { }, () => reopens++, statuses.Add);

            Assert.IsFalse(Navigation.SelectInventoryTab(InventoryPage.CharacterDevelopmentItems, () => { }, () => "", beforeRetry));
            Assert.AreEqual(1, reopens, "opened again once, not before every try");
            CollectionAssert.AreEqual(new[]
            {
                "Finding Development Items tab, try 2 of 5…",
                "Finding Development Items tab, try 3 of 5…",
                "Finding Development Items tab, try 4 of 5…",
                "Finding Development Items tab, try 5 of 5…",
            }, statuses);
        }

        // 1.9.5, live test 16 Dec 2026: after five failed tries the game was left in the open world, and the
        // section's double Esc opened and closed the menu again. Now: back to the menu first, then the error.
        [TestMethod]
        public void ASkippedTabGoesBackToThePaimonMenuBeforeSayingSo()
        {
            var steps = new List<string>();
            bool opened = global::InventoryKamera.InventoryKamera.OpenTabOrReport(InventoryPage.Weapons, "Weapons",
                page => { steps.Add("open " + page); return false; }, () => steps.Add("back to menu"), error => steps.Add(error));

            Assert.IsFalse(opened, "the caller then skips the scan and its double Esc");
            CollectionAssert.AreEqual(new[]
            {
                "open Weapons",
                "back to menu",
                "Couldn't switch to the Weapons tab, so it was skipped. See logging\\tab-check-failed-Weapons.png",
            }, steps);
        }

        [TestMethod]
        public void AnOpenedTabNeitherGoesBackNorReports()
        {
            var steps = new List<string>();
            Assert.IsTrue(global::InventoryKamera.InventoryKamera.OpenTabOrReport(InventoryPage.Materials, "Materials",
                page => true, () => steps.Add("back to menu"), error => steps.Add(error)));
            Assert.AreEqual(0, steps.Count, string.Join(" | ", steps));
        }

        // 1.9.5, live test 16 Dec 2026 (wrong Inventory Key): every try clicked the tab button in the open world,
        // where a click is a normal attack. The tab is now clicked only while the inventory is showing.
        [TestMethod]
        public void NoClickWhileTheInventoryIsNotShowing()
        {
            int clicks = 0, reopens = 0;
            var beforeRetry = Navigation.BeforeRetry(InventoryPage.Weapons, wait => { }, () => reopens++, status => { });

            bool ok = Navigation.SelectInventoryTab(InventoryPage.Weapons, () => clicks++, () => "", beforeRetry, inventoryShowing: () => false);

            Assert.IsFalse(ok);
            Assert.AreEqual(0, clicks, "nothing clicked in the game world");
            Assert.AreEqual(1, reopens, "still opened again once after two tries");
        }

        [TestMethod]
        public void AnInventoryThatAppearsLateIsClickedOnceItShows()
        {
            int clicks = 0, checks = 0;
            var waits = new List<int>();

            // Still opening at the first try, showing (on another tab) from the second.
            bool ok = Navigation.SelectInventoryTab(InventoryPage.Weapons, () => clicks++,
                () => clicks > 0 ? "Weapons" : "", waits.Add, inventoryShowing: () => ++checks >= 2);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, clicks, "one click, once the inventory showed");
            CollectionAssert.AreEqual(new[] { 1 }, waits, "one wait while it was opening");
        }

        [DataTestMethod]
        [DataRow("tab-weapons-1920x1080.png", true)]
        [DataRow("tab-artifacts-1920x1080.png", true)]
        [DataRow("tab-materials-1920x1080.png", true)]
        [DataRow("tab-chardev-1920x1080.png", true)]
        [DataRow("open-world-blue-stone-1920x1080.jpg", false)]
        [DataRow("paimon-menu-1920x1080.jpg", false)]
        [DataRow("paimon-menu-scrolled-character-archive-1920x1080.png", false)]
        [DataRow("archive-vesna-1920x1080.jpg", false)]
        [DataRow("wish-event-banner-zibai-1920x1080.jpg", false)]
        [DataRow("wish-standard-banner-136-primogems-1920x1080.jpg", false)]
        [DataRow("shop-recommended-welkin-1920x1080.png", false)]
        [DataRow("character-screen-kazuha-1920x1080.png", false)]
        [DataRow("character-attributes-ganyu-1920x1080.png", false)]
        [DataRow("talents-zhongli-1920x1080.png", false)]
        [DataRow("constellation-collei-c6-1920x1080.png", false)]
        [DataRow("constellation-dehya-c3-1920x1080.png", false)]
        public void TheInventoryIsToldApartByItsKeyHints(string file, bool showing)
        {
            var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
            if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
            var path = Path.Combine(folder, file);
            if (!File.Exists(path)) Assert.Inconclusive("Missing " + path);
            using (var window = new Bitmap(path))
                Assert.AreEqual(showing, Navigation.InventoryShowing(window), file);
        }

        // Review: a darker picture (game brightness, HDR) must not hide the key hints, or no tab would be clicked.
        [DataTestMethod]
        [DataRow("tab-weapons-1920x1080.png")]
        [DataRow("tab-materials-1920x1080.png")]
        public void ADarkerInventoryStillCounts(string file)
        {
            var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
            if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
            var path = Path.Combine(folder, file);
            if (!File.Exists(path)) Assert.Inconclusive("Missing " + path);
            using (var window = new Bitmap(path))
            using (var darker = new Bitmap(window.Width, window.Height))
            {
                var dim = new System.Drawing.Imaging.ColorMatrix { Matrix00 = 0.7f, Matrix11 = 0.7f, Matrix22 = 0.7f };
                using (var attributes = new System.Drawing.Imaging.ImageAttributes())
                using (var g = Graphics.FromImage(darker))
                {
                    attributes.SetColorMatrix(dim);
                    g.DrawImage(window, new Rectangle(0, 0, window.Width, window.Height), 0, 0, window.Width, window.Height, GraphicsUnit.Pixel, attributes);
                }
                Assert.IsTrue(Navigation.InventoryShowing(darker), file + " at 70 % brightness");
            }
        }

        [TestMethod]
        public void AHeaderNamingATabCountsAsTheInventoryShowing()
        {
            // The key-box check misjudges this screen, but the first read names another inventory tab.
            int clicks = 0;
            var headers = new[] { "Materials", "Weapons" };
            int reads = 0;
            bool ok = Navigation.SelectInventoryTab(InventoryPage.Weapons, () => clicks++,
                () => headers[Math.Min(reads++, 1)], w => { }, inventoryShowing: () => false);
            Assert.IsTrue(ok);
            Assert.AreEqual(1, clicks, "clicked on try 2, after the header proved the inventory open");
        }

        [TestMethod]
        public void ScreensNotMeasuredKeepClickingAsBefore()
        {
            using (var wide = new Bitmap(2560, 1080))   // 21:9, never measured
                Assert.IsTrue(Navigation.InventoryShowing(wide));
            using (var nearly = new Bitmap(1366, 768))  // almost 16:9, but not to GetAspectRatio
                Assert.IsTrue(Navigation.InventoryShowing(nearly));
            using (var blank = new Bitmap(1920, 1080))
                Assert.IsFalse(Navigation.InventoryShowing(blank), "16:9 without the key hints");
        }

        // ---- Real screenshots ----------------------------------------------------------------
        // Full-window captures from a real scan (account data, so not in the repo). Set IK_TEST_IMAGES
        // to the folder that holds them; otherwise these report Inconclusive (skipped).

        [DataTestMethod]
        [DataRow("tab-weapons-1920x1080.png", InventoryPage.Weapons)]
        [DataRow("tab-artifacts-1920x1080.png", InventoryPage.Artifacts)]
        [DataRow("tab-materials-1920x1080.png", InventoryPage.Materials)]
        [DataRow("tab-chardev-1920x1080.png", InventoryPage.CharacterDevelopmentItems)]
        public void RealScreenshotIsRecognisedAsItsTab(string file, InventoryPage expected)
        {
            var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
            if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
            var path = Path.Combine(folder, file);
            if (!File.Exists(path)) Assert.Inconclusive("Missing " + path);

            var isolation = new MaterialQuantityTests();   // isolated settings, logs and OCR data
            isolation.IsolateSettingsDataAndLogs();
            try
            {
                using (var window = new Bitmap(path))
                {
                    var region = Navigation.GetInventoryHeaderRegion(window.Width, window.Height);
                    using (var header = window.Clone(new Rectangle(region.Left, region.Top, region.Width, region.Height), window.PixelFormat))
                    {
                        string text = Navigation.ReadHeaderText(header);
                        Console.WriteLine($"{file}: header read as \"{text.Trim()}\"");
                        foreach (var tab in Tabs)
                            Assert.AreEqual(tab == expected, Navigation.HeaderShowsTab(text, tab), $"{file} checked as {tab}; read \"{text.Trim()}\"");
                    }
                }
            }
            finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
        }
    }
}
