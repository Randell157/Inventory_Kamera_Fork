using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using WindowsInput.Native;

namespace InventoryKamera.Tests
{
	// 1.9.0 step 5: the currency pass (Wish screen) and its file.
	[TestClass]
	public sealed class CurrencyTests
	{
		private static Currency Full() => new Currency { Primogems = 19789, IntertwinedFate = 25, AcquaintFate = 119, Starglitter = 42, Stardust = 50 };

		[TestMethod]
		public void PullsAreSummedOnlyFromWhatWasRead()
		{
			// 19789 / 160 = 123, + 25 Intertwined, + 42 / 5 = 8 → 156. Acquaint Fates aren't event pulls.
			Assert.AreEqual(156, Full().PullsAvailable);
			Assert.AreEqual(0, new Currency { Primogems = 159, IntertwinedFate = 0, Starglitter = 4 }.PullsAvailable, "rounded down, never up");
			Assert.AreEqual(2, new Currency { Primogems = 160, IntertwinedFate = 0, Starglitter = 5 }.PullsAvailable);

			var noStarglitter = Full(); noStarglitter.Starglitter = null;
			Assert.IsNull(noStarglitter.PullsAvailable, "a sum without Starglitter would be too low and look right");
			var noPrimogems = Full(); noPrimogems.Primogems = null;
			Assert.IsNull(noPrimogems.PullsAvailable);
			var noIntertwined = Full(); noIntertwined.IntertwinedFate = null;
			Assert.IsNull(noIntertwined.PullsAvailable);
			var noAcquaint = Full(); noAcquaint.AcquaintFate = null;
			Assert.AreEqual(156, noAcquaint.PullsAvailable, "Acquaint isn't part of the sum");
		}

		[TestMethod]
		public void FileHasEveryFieldInOrderWithNulls()
		{
			var c = Full(); c.Stardust = null;
			var previous = Thread.CurrentThread.CurrentCulture;
			try
			{
				Thread.CurrentThread.CurrentCulture = new CultureInfo("ar-SA");   // digits and separators of another culture
				string json = CurrencyFile.ToJson(c);
				var o = JObject.Parse(json);
				CollectionAssert.AreEqual(new[] { "primogems", "intertwinedFate", "acquaintFate", "masterlessStarglitter", "masterlessStardust", "pullsAvailable" },
					o.Properties().Select(p => p.Name).ToArray());
				Assert.AreEqual(19789, (int)o["primogems"]);
				Assert.AreEqual(JTokenType.Null, o["masterlessStardust"].Type);
				Assert.AreEqual(156, (int)o["pullsAvailable"], "Stardust isn't part of the sum");
				StringAssert.Contains(json, "19789");
			}
			finally { Thread.CurrentThread.CurrentCulture = previous; }

			c.Primogems = null;
			Assert.AreEqual(JTokenType.Null, JObject.Parse(CurrencyFile.ToJson(c))["pullsAvailable"].Type);
		}

		[TestMethod]
		public void FileNameAndWrite()
		{
			var when = new DateTime(2026, 12, 14, 9, 5, 0);
			Assert.AreEqual("genshinData_currency_2026_12_14_09_05.json", CurrencyFile.FileName(when));
			string dir = Path.Combine(Path.GetTempPath(), "ik-currency-" + Guid.NewGuid().ToString("N"));
			try
			{
				string file = CurrencyFile.Write(dir, Full(), when);
				Assert.AreEqual(Path.Combine(dir, "genshinData_currency_2026_12_14_09_05.json"), file);
				Assert.AreEqual(156, (int)JObject.Parse(File.ReadAllText(file))["pullsAvailable"]);
			}
			finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
		}

		[TestMethod]
		public void WhichFilesTheScanWrites()
		{
			Assert.IsFalse(CurrencyFile.Needed(false, Full()), "box off");
			Assert.IsTrue(CurrencyFile.Needed(true, Full()));
			Assert.IsTrue(CurrencyFile.Needed(true, new Currency { Stardust = 50 }), "one number is worth a file");
			Assert.IsFalse(CurrencyFile.Needed(true, new Currency()), "nothing read: an error, not a file of nulls");
			Assert.IsFalse(CurrencyFile.Needed(true, null), "the pass didn't run");

			Assert.IsTrue(CurrencyFile.GoodNeeded(goodEmpty: false, datesWritten: false, currencyWritten: true), "a normal scan plus currency");
			Assert.IsFalse(CurrencyFile.GoodNeeded(goodEmpty: true, datesWritten: false, currencyWritten: true), "currency alone: no empty GOOD");
			Assert.IsFalse(CurrencyFile.GoodNeeded(goodEmpty: true, datesWritten: true, currencyWritten: false), "dates alone, as in 1.8.0");
			Assert.IsTrue(CurrencyFile.GoodNeeded(goodEmpty: true, datesWritten: false, currencyWritten: false), "nothing read anywhere: GOOD as before");
		}

		[TestMethod]
		public void ScanButtonCountsTheCurrencyBox()
		{
			Assert.IsTrue(ScanSections.AnythingToScan(false, false, false, false, false, false, currency: true));
			Assert.IsFalse(ScanSections.AnythingToScan(false, false, false, false, false, false, currency: false));
			Assert.IsTrue(ScanSections.Affects("CountCurrency"));
		}

		private static WishReader.Counts Counts(WishReader.Banner banner, int? primo, int? fates, int? glitter, int? dust) =>
			new WishReader.Counts { Banner = banner, Primogems = primo, Fates = fates, Starglitter = glitter, Stardust = dust };

		[TestMethod]
		public void EachFateComesFromItsOwnBanner()
		{
			var r = new WishPass.Result();
			WishPass.Combine(Counts(WishReader.Banner.Standard, 19789, 119, 42, 50), Counts(WishReader.Banner.Event, 19789, 25, 42, 50), r);
			Assert.AreEqual(119, r.Currency.AcquaintFate);
			Assert.AreEqual(25, r.Currency.IntertwinedFate);
			Assert.AreEqual(19789, r.Currency.Primogems);
			Assert.AreEqual(0, r.Problems.Count, string.Join("; ", r.Problems));
		}

		[TestMethod]
		public void BannersThatDisagreeLeaveTheNumberEmpty()
		{
			var r = new WishPass.Result();
			WishPass.Combine(Counts(WishReader.Banner.Event, 19789, 25, 42, 50), Counts(WishReader.Banner.Standard, 19780, 119, 42, null), r);
			Assert.IsNull(r.Currency.Primogems, "19789 vs 19780: one is a misread, and which one isn't known");
			Assert.IsNull(r.Currency.PullsAvailable);
			Assert.AreEqual(50, r.Currency.Stardust, "read on one banner only: that read is used");
			Assert.AreEqual(42, r.Currency.Starglitter);
			Assert.IsTrue(r.Problems.Any(p => p.Contains("Primogems read differently")), string.Join("; ", r.Problems));
		}

		[TestMethod]
		public void AnUnreadNumberIsAnError()
		{
			var r = new WishPass.Result();
			WishPass.Combine(Counts(WishReader.Banner.Event, 19789, null, 42, 50), null, r);
			Assert.IsNull(r.Currency.IntertwinedFate);
			Assert.IsNull(r.Currency.AcquaintFate, "no Standard banner was read");
			Assert.IsTrue(r.Problems.Any(p => p.StartsWith("Intertwined Fates couldn't be read")), string.Join("; ", r.Problems));
			Assert.IsFalse(r.Problems.Any(p => p.StartsWith("Acquaint")), "the missing banner is reported once, by the pass");
		}

		// ---- The pass against a fake game showing the real screenshots ----

		/// <summary>
		/// The open world (blank), the Paimon menu and the Wish screen. Banners in the game's order; F3 opens the
		/// one last viewed, Q shows the one before it (wrapping round), Esc closes the Wish screen to the world.
		/// </summary>
		private sealed class FakeGame
		{
			internal enum Place { World, Menu, Wish }
			internal Place At = Place.Menu;
			internal readonly Bitmap Menu, Event, Standard;
			internal char[] Banners = { 'E', 'E', 'E', 'E', 'S' };
			internal int Shown;           // index into Banners
			internal bool F3Works = true;
			internal bool EscWorks = true;   // false: stuck somewhere Esc doesn't leave
			internal readonly List<string> Keys = new List<string>();
			private long now;

			internal FakeGame(Bitmap menu, Bitmap ev, Bitmap standard) { Menu = menu; Event = ev; Standard = standard; }

			private Bitmap Render()
			{
				if (At == Place.Menu) return (Bitmap)Menu.Clone();
				if (At == Place.Wish) return (Bitmap)(Banners[Shown] == 'S' ? Standard : Event).Clone();
				var world = new Bitmap(1920, 1080);
				using (var g = Graphics.FromImage(world)) g.Clear(Color.DarkOliveGreen);
				return world;
			}

			internal ArchiveWalker.Game Game => new ArchiveWalker.Game
			{
				Capture = Render,
				CaptureArea = r => { using (var all = Render()) return all.Clone(r, all.PixelFormat); },
				Click = p => Keys.Add("click"),
				Move = p => { },
				Scroll = (p, t) => { },
				Escape = () =>
				{
					Keys.Add("Esc");
					if (EscWorks) At = At == Place.World ? Place.Menu : Place.World;   // menu → world, Wish → world, world → menu
				},
				Press = key =>
				{
					Keys.Add(key == VirtualKeyCode.F3 ? "F3" : key == VirtualKeyCode.VK_Q ? "Q" : key.ToString());
					if (key == VirtualKeyCode.F3 && At == Place.World && F3Works) At = Place.Wish;
					else if (key == VirtualKeyCode.VK_Q && At == Place.Wish) Shown = (Shown + Banners.Length - 1) % Banners.Length;
				},
				WaitUi = () => now += 500,
				Wait = ms => now += ms,
				Now = () => now,
			};
		}

		private MaterialQuantityTests isolation;

		private void WithScreens(Action<FakeGame> test)
		{
			var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
			if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
			string Path_(string f)
			{
				var p = Path.Combine(folder, f);
				if (!File.Exists(p)) Assert.Inconclusive($"{p} is missing.");
				return p;
			}
			isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				using (var menu = new Bitmap(Path_("paimon-menu-1920x1080.jpg")))
				using (var ev = new Bitmap(Path_("wish-event-banner-zibai-1920x1080.jpg")))
				using (var standard = new Bitmap(Path_("wish-standard-banner-1920x1080.jpg")))
					test(new FakeGame(menu, ev, standard));
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		private static void AssertRead(WishPass.Result r)
		{
			string problems = string.Join("; ", r.Problems);
			Assert.AreEqual(0, r.Problems.Count, problems);
			Assert.AreEqual(19789, r.Currency.Primogems, problems);
			Assert.AreEqual(25, r.Currency.IntertwinedFate, problems);
			Assert.AreEqual(119, r.Currency.AcquaintFate, problems);
			Assert.AreEqual(42, r.Currency.Starglitter, problems);
			Assert.AreEqual(50, r.Currency.Stardust, problems);
			Assert.AreEqual(156, r.Currency.PullsAvailable);
			Assert.IsTrue(r.BackOnMenu);
		}

		[TestMethod]
		public void OpensOnAnEventBannerAndFindsStandard() => WithScreens(game =>
		{
			game.Shown = 0;   // the first event banner; one Q wraps round to Standard, as in the game
			var statuses = new List<string>();
			var r = WishPass.Run(game.Game, statuses.Add);
			AssertRead(r);
			Assert.AreEqual(FakeGame.Place.Menu, game.At);
			Assert.AreEqual("Esc F3 Q Esc Esc", string.Join(" ", game.Keys));
			CollectionAssert.Contains(statuses, "Opening the Wish screen…");
			CollectionAssert.Contains(statuses, "Reading the Standard banner…");
			Assert.AreEqual("Back to the Paimon menu…", statuses.Last());
		});

		[TestMethod]
		public void OpensOnStandardAndFindsAnEventBanner() => WithScreens(game =>
		{
			game.Shown = 4;   // F3 reopens the Standard banner when it was viewed last
			var r = WishPass.Run(game.Game);
			AssertRead(r);
			Assert.AreEqual(FakeGame.Place.Menu, game.At);
			Assert.AreEqual("Esc F3 Q Esc Esc", string.Join(" ", game.Keys));
		});

		[TestMethod]
		public void StartsFromTheOpenWorldToo() => WithScreens(game =>
		{
			game.At = FakeGame.Place.World;
			var r = WishPass.Run(game.Game);
			AssertRead(r);
			Assert.AreEqual(FakeGame.Place.Menu, game.At);
			Assert.AreEqual("Esc Esc F3 Q Esc Esc", string.Join(" ", game.Keys), "Esc opens the menu first, then closes it, as from any start");
		});

		[TestMethod]
		public void AWishScreenThatDoesntOpenIsReported() => WithScreens(game =>
		{
			game.F3Works = false;   // in a domain or a cutscene F3 does nothing
			var r = WishPass.Run(game.Game);
			Assert.IsFalse(r.Opened);
			Assert.IsFalse(r.Currency.AnythingRead);
			Assert.IsTrue(r.Problems.Single().Contains("didn't open"), string.Join("; ", r.Problems));
			Assert.IsFalse(game.Keys.Contains("Q"), "no Q without the Wish screen");
			Assert.AreEqual(FakeGame.Place.Menu, game.At);
			Assert.IsTrue(r.BackOnMenu);
			Assert.IsTrue(File.Exists(Path.Combine("logging", "currency", "wish-not-open.png")));
		});

		[TestMethod]
		public void NoF3WithoutThePaimonMenu() => WithScreens(game =>
		{
			game.At = FakeGame.Place.World;
			game.EscWorks = false;   // the menu never shows: the game's state is unknown, or it isn't in front
			var r = WishPass.Run(game.Game);
			Assert.IsFalse(game.Keys.Contains("F3"), string.Join(" ", game.Keys));
			Assert.IsFalse(r.Currency.AnythingRead);
			Assert.IsTrue(r.Problems.Single().Contains("Paimon menu"), string.Join("; ", r.Problems));
			Assert.IsTrue(File.Exists(Path.Combine("logging", "currency", "menu-not-found.png")));
		});

		// The pass knows the banner before it reads the numbers; a label misread on that second capture
		// mustn't drop the Fate number.
		[TestMethod]
		public void AKnownBannerKeepsItsFate() => WithScreens(game =>
		{
			using (var screen = (Bitmap)game.Standard.Clone())
			{
				var label = WishReader.Scale(WishReader.LabelArea, screen.Size);
				using (var g = Graphics.FromImage(screen)) g.FillRectangle(Brushes.Black, label);   // label unreadable
				Assert.AreEqual(WishReader.Banner.Unknown, WishReader.ReadBanner(screen));
				Assert.IsNull(WishReader.Read(screen).Fates, "unknown banner: no Fates");
				var c = WishReader.Read(screen, WishReader.Banner.Standard);
				Assert.AreEqual(WishReader.Banner.Standard, c.Banner);
				Assert.AreEqual(119, c.Fates, c.FateText);
			}
		});

		[TestMethod]
		public void NoStandardBannerFoundKeepsTheRest() => WithScreens(game =>
		{
			game.Banners = new[] { 'E', 'E', 'E' };
			var r = WishPass.Run(game.Game);
			Assert.IsFalse(r.OtherBannerFound);
			Assert.AreEqual(WishPass.MaxBannerPresses, game.Keys.Count(k => k == "Q"), "gives up after the limit");
			Assert.IsNull(r.Currency.AcquaintFate);
			Assert.AreEqual(25, r.Currency.IntertwinedFate);
			Assert.AreEqual(19789, r.Currency.Primogems);
			Assert.AreEqual(156, r.Currency.PullsAvailable, "Acquaint isn't needed for the sum");
			Assert.IsTrue(r.Problems.Single().Contains("Standard"), string.Join("; ", r.Problems));
			Assert.AreEqual(FakeGame.Place.Menu, game.At);
			Assert.IsTrue(File.Exists(Path.Combine("logging", "currency", "wish-banner-not-found.png")));
		});
	}
}
