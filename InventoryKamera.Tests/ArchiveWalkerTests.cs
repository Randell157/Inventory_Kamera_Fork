using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace InventoryKamera.Tests
{
	// 1.8.0 step 3: walking the Character Archive, offline on real screenshots (account data, not in the repo).
	[TestClass]
	public sealed class ArchiveWalkerTests
	{
		private static readonly DateTime Today = new DateTime(2026, 12, 2);

		private static string Folder()
		{
			var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
			if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
			return folder;
		}

		private static Bitmap Screen(string file)
		{
			var path = Path.Combine(Folder(), file);
			if (!File.Exists(path)) Assert.Inconclusive($"{path} is missing.");
			using (var loaded = new Bitmap(path))
				return loaded.Clone(new Rectangle(Point.Empty, loaded.Size), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
		}

		private const string Vesna = "archive-vesna-1920x1080.jpg", Amber = "archive-amber-grid-bottom-1920x1080.jpg",
			Menu = "paimon-menu-1920x1080.jpg";

		private static void WithCharacters(Action test)
		{
			Folder();
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				File.WriteAllText(Path.Combine("inventorylists", "characters.json"), @"{
  ""traveler"": { ""GOOD"": ""Traveler"", ""Element"": [""anemo""], ""WeaponType"": 0 },
  ""amber"": { ""GOOD"": ""Amber"", ""Element"": [""pyro""], ""WeaponType"": 4 },
  ""vesna"": { ""GOOD"": ""Vesna"", ""Element"": [""dendro""], ""WeaponType"": 0 },
  ""mitya"": { ""GOOD"": ""Mitya"", ""Element"": [""electro""], ""WeaponType"": 0 }
}");
				GenshinProcesor.ReloadData();
				test();
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		// Measured by hand on the screenshots: card tops 110/287/464/642 (Vesna, top of the list) and
		// 203/381/558/736 (Amber, bottom of the list; its top row is cut off, its last row has 4 cards).
		[TestMethod]
		public void RowsThatAreWhollyOnScreenAreFound()
		{
			using (var vesna = Screen(Vesna))
			using (var p = new Pixels(vesna))
				CollectionAssert.AreEqual(new[] { 270, 447, 625, 802 }, Near(ArchiveWalker.FullRowBottoms(p), new[] { 270, 447, 625, 802 }));
			using (var amber = Screen(Amber))
			using (var p = new Pixels(amber))
				CollectionAssert.AreEqual(new[] { 363, 541, 718, 896 }, Near(ArchiveWalker.FullRowBottoms(p), new[] { 363, 541, 718, 896 }));
		}

		// Each found bottom, replaced by the expected one when within 3 px, so a list of the wrong length still fails.
		private static int[] Near(List<int> found, int[] expected) =>
			found.Select(f => { int near = expected.FirstOrDefault(e => Math.Abs(e - f) <= 3); return near != 0 ? near : f; }).ToArray();

		[TestMethod]
		public void GreyCardsAreToldApartByColour()
		{
			using (var vesna = Screen(Vesna))
			using (var p = new Pixels(vesna))
			{
				var rows = ArchiveWalker.FullRowBottoms(p).Select(b => ArchiveWalker.RowCards(p, b).Select(c => c.Item2).ToArray()).ToArray();
				var O = ArchiveWalker.Card.Owned; var G = ArchiveWalker.Card.Grey;
				CollectionAssert.AreEqual(new[] { G, G, G, O, G }, rows[0], "Mitya, Valeriy, Vodyanitsa grey; Vesna yours; Odette grey");
				CollectionAssert.AreEqual(new[] { O, O, G, O, O }, rows[1], "Lohen grey");
				CollectionAssert.AreEqual(new[] { O, G, G, O, O }, rows[2], "Varka, Zibai grey");
				CollectionAssert.AreEqual(new[] { G, O, O, G, G }, rows[3], "Durin and both mannequins grey");
			}
			using (var amber = Screen(Amber))
			using (var p = new Pixels(amber))
			{
				var last = ArchiveWalker.RowCards(p, ArchiveWalker.FullRowBottoms(p).Last()).Select(c => c.Item2).ToArray();
				CollectionAssert.AreEqual(new[] { ArchiveWalker.Card.Owned, ArchiveWalker.Card.Owned, ArchiveWalker.Card.Owned, ArchiveWalker.Card.Owned, ArchiveWalker.Card.Empty }, last,
					"Barbara, Lisa, Kaeya, Amber, then no card");
			}
		}

		[TestMethod]
		public void ScrollDistanceIsMeasured()
		{
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var before = new Pixels(vesna))
			{
				using (var same = new Pixels(vesna)) Assert.AreEqual(0, ArchiveWalker.ScrollShift(before, same));
				foreach (int d in new[] { 60, 177, 355 })
					using (var moved = Shifted(vesna, d))
					using (var after = new Pixels(moved))
						Assert.AreEqual(-d, ArchiveWalker.ScrollShift(after, before), $"moved down {d} px");
				foreach (int d in new[] { 60, 177, 355 })
					using (var moved = Shifted(vesna, d))
					using (var after = new Pixels(moved))
						Assert.AreEqual(d, ArchiveWalker.ScrollShift(before, after), $"moved up {d} px");
				using (var other = new Pixels(amber))
					Assert.IsNull(ArchiveWalker.ScrollShift(before, other), "a different part of the list can't be matched");
			}
		}

		// The screen with the list moved up by d px (the rows below filled with the background blue).
		private static Bitmap Shifted(Bitmap screen, int d)
		{
			var result = (Bitmap)screen.Clone();
			using (var g = Graphics.FromImage(result))
			{
				var list = Rectangle.FromLTRB(0, ArchiveWalker.GridTop, 800, ArchiveWalker.GridBottom);
				g.FillRectangle(new SolidBrush(Color.FromArgb(40, 45, 110)), list);
				g.DrawImage(screen, new Rectangle(0, list.Top, 800, list.Height - d), new Rectangle(0, list.Top + d, 800, list.Height - d), GraphicsUnit.Pixel);
			}
			return result;
		}

		[TestMethod]
		public void ArchiveAndItsMenuTileAreRecognised() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			{
				Assert.IsTrue(ArchiveWalker.IsArchiveOpen(vesna));
				Assert.IsFalse(ArchiveWalker.IsArchiveOpen(menu));
				var tile = ArchiveWalker.FindMenuTile(menu);
				Assert.IsNotNull(tile, "Character Archive tile");
				var middle = new Point(tile.Value.Left + tile.Value.Width / 2, tile.Value.Top + tile.Value.Height / 2);
				Assert.IsTrue(Rectangle.FromLTRB(272, 913, 431, 1055).Contains(middle), $"clicks the Character Archive tile, not Character or Archive: {tile}");
				Assert.IsNull(ArchiveWalker.FindMenuTile(vesna), "no tile in the archive itself");
			}
		});

		[TestMethod]
		public void TravelerGetsAmbersDate()
		{
			var dates = new Dictionary<string, DateTime> { ["Amber"] = new DateTime(2021, 3, 4), ["Lisa"] = new DateTime(2022, 5, 6) };
			ArchiveWalker.ApplyTraveler(dates);
			Assert.AreEqual(new DateTime(2021, 3, 4), dates["Traveler"]);
			var noAmber = new Dictionary<string, DateTime> { ["Lisa"] = new DateTime(2022, 5, 6) };
			ArchiveWalker.ApplyTraveler(noAmber);
			Assert.IsFalse(noAmber.ContainsKey("Traveler"));
		}

		/// <summary>
		/// A game with three places: the open world (blank), the Paimon menu and the archive. Esc moves between
		/// them as in Genshin. The archive's list is <paramref name="list"/> (taller than the screen), shown
		/// through the grid and moved <c>PxPerTick</c> per scroll tick (<c>Burst</c> times that for 3+ ticks at
		/// once). Each click paints a different colour patch beside the name, so the name area changes as in
		/// the game; the name and date themselves stay Vesna's or Amber's. Time passes only when the walk waits.
		/// </summary>
		private sealed class FakeGame
		{
			internal enum Place { World, Menu, Archive }
			internal Place At;
			internal readonly Bitmap MenuScreen, ArchiveBase, List;
			internal int Offset, PxPerTick = 100, Escapes;
			internal double Burst = 1;
			internal readonly List<Point> Clicks = new List<Point>();
			internal readonly Dictionary<Tuple<int, int>, int> CardClicks = new Dictionary<Tuple<int, int>, int>();
			private long now;

			internal FakeGame(Bitmap menu, Bitmap archive, Bitmap list, Place start)
			{
				MenuScreen = menu; ArchiveBase = archive; List = list; At = start;
			}

			internal int MaxOffset => List == null ? 0 : Math.Max(0, List.Height - (ArchiveWalker.GridBottom - ArchiveWalker.GridTop));

			private Bitmap Render()
			{
				if (At == Place.World)
				{
					var world = new Bitmap(1920, 1080);
					using (var g = Graphics.FromImage(world)) g.Clear(Color.DarkOliveGreen);
					return world;
				}
				if (At == Place.Menu) return (Bitmap)MenuScreen.Clone();
				var screen = (Bitmap)ArchiveBase.Clone();
				using (var g = Graphics.FromImage(screen))
				{
					int h = ArchiveWalker.GridBottom - ArchiveWalker.GridTop;
					if (List != null)
						g.DrawImage(List, new Rectangle(0, ArchiveWalker.GridTop, 800, h), new Rectangle(0, Offset, 800, h), GraphicsUnit.Pixel);
					int n = Clicks.Count;
					using (var patch = new SolidBrush(Color.FromArgb(230, (n * 37) % 150, (n * 71) % 60)))
						g.FillRectangle(patch, Rectangle.FromLTRB(1300, 870, 1420, 975));
				}
				return screen;
			}

			internal ArchiveWalker.Game Game => new ArchiveWalker.Game
			{
				Capture = Render,
				CaptureArea = r => { using (var all = Render()) return all.Clone(r, all.PixelFormat); },
				Click = p =>
				{
					Clicks.Add(p);
					if (At == Place.Menu && Rectangle.FromLTRB(272, 913, 431, 1055).Contains(p)) { At = Place.Archive; return; }
					if (At != Place.Archive || List == null || p.X >= 800 || p.Y < ArchiveWalker.GridTop || p.Y >= ArchiveWalker.GridBottom) return;
					double y = Offset + p.Y - ArchiveWalker.GridTop - ListPad;
					int row = (int)Math.Floor(y / ArchiveWalker.RowPitch);
					double inRow = y - row * ArchiveWalker.RowPitch;
					int col = Array.FindIndex(ArchiveWalker.CardLefts, l => p.X >= l && p.X < l + ArchiveWalker.CardWidth);
					if (col < 0 || inRow < 8 || inRow > 8 + ArchiveWalker.CardHeight) return;
					var key = Tuple.Create(row, col);
					CardClicks[key] = CardClicks.TryGetValue(key, out int c) ? c + 1 : 1;
				},
				Scroll = (p, ticks) =>
				{
					if (At != Place.Archive) return;
					double px = ticks * PxPerTick * (Math.Abs(ticks) >= 3 ? Burst : 1);
					Offset = Math.Max(0, Math.Min(MaxOffset, Offset + (int)px));
				},
				Escape = () =>
				{
					Escapes++;
					// Archive → menu, menu → world, world → menu.
					At = At == Place.Menu ? Place.World : Place.Menu;
				},
				WaitUi = () => now += 500,
				Wait = ms => now += ms,
				Now = () => now,
			};
		}

		// The list's first card starts 15 px below the top of the grid; each row strip starts 8 px above its card.
		private const int ListPad = 7;

		// A list of rows: the 4 whole rows of the Vesna screen, then the 4 of the Amber screen (its last row
		// has 4 cards), repeated to <paramref name="rows"/>, on the archive's blue.
		private static Bitmap TallList(Bitmap vesna, Bitmap amber, int rows = 8)
		{
			var list = new Bitmap(800, ListPad + (int)Math.Round(rows * ArchiveWalker.RowPitch) + 40, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
			using (var g = Graphics.FromImage(list))
			{
				g.Clear(Color.FromArgb(40, 45, 110));
				var sources = new[] { Tuple.Create(vesna, 110), Tuple.Create(vesna, 287), Tuple.Create(vesna, 464), Tuple.Create(vesna, 642),
					Tuple.Create(amber, 203), Tuple.Create(amber, 381), Tuple.Create(amber, 558), Tuple.Create(amber, 736) };
				for (int k = 0; k < rows; k++)
				{
					int y = ListPad + (int)Math.Round(k * ArchiveWalker.RowPitch);
					var source = sources[k % sources.Length];
					g.DrawImage(source.Item1, new Rectangle(0, y, 800, 177), new Rectangle(0, source.Item2 - 8, 800, 177), GraphicsUnit.Pixel);
					// A mark of its own in the gap after the first card, so a repeated row isn't the same picture.
					using (var mark = new SolidBrush(Color.FromArgb(40 + 9 * k, 45, 110)))
						g.FillRectangle(mark, 183, y, 13, 177);
				}
			}
			return list;
		}

		// Your cards in the tall list: row → columns.
		private static readonly int[][] Owned =
		{
			new[] { 3 }, new[] { 0, 1, 3, 4 }, new[] { 0, 3, 4 }, new[] { 1, 2 },
			new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 3 },
		};

		private static void AssertEveryOwnedCardClickedOnce(FakeGame fake, ArchiveWalker.Result result, int rows = 8)
		{
			var expected = Enumerable.Range(0, rows).SelectMany(row => Owned[row % Owned.Length].Select(c => Tuple.Create(row, c))).ToList();
			foreach (var card in expected)
				Assert.AreEqual(1, fake.CardClicks.TryGetValue(card, out int n) ? n : 0, $"row {card.Item1} card {card.Item2} clicked once");
			Assert.AreEqual(expected.Count, fake.CardClicks.Count, "no grey or empty card clicked: " +
				string.Join(" ", fake.CardClicks.Keys.Except(expected).Select(k => $"{k.Item1}/{k.Item2}")));
			Assert.AreEqual(10 * ((rows + 7) / 8), result.Grey, "the 10 grey cards of each set of Vesna rows, each counted once");
			Assert.AreEqual(0, result.RowsSkipped);
			Assert.IsTrue(result.ReachedEnd);
			Assert.AreEqual(fake.MaxOffset, fake.Offset, "walked to the end of the list");
		}

		[TestMethod]
		public void WalkScrollsThroughTheWholeListReadingEachRowOnce() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber))
			{
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Menu) { Offset = 200 };   // left mid-list last time
				var result = ArchiveWalker.Walk(fake.Game, Today);

				Assert.IsTrue(result.Opened);
				AssertEveryOwnedCardClickedOnce(fake, result);
				Assert.AreEqual(29, result.Clicked);
				Assert.AreEqual(0, result.NoResponse);
				Assert.AreEqual(new DateTime(2026, 9, 29), result.Dates["Vesna"], "the name and date shown are Vesna's throughout");
				Assert.AreEqual(FakeGame.Place.Menu, fake.At, "back on the Paimon menu");
				Assert.AreEqual(1, fake.Escapes);
			}
		});

		[TestMethod]
		public void AScrollThatGoesFurtherThanExpectedIsCaughtAndUndone() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber))
			{
				// One tick moves 60 px, but 3 or more at once move 4 times as far each: the second scroll overshoots.
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive) { PxPerTick = 60, Burst = 4 };
				var result = ArchiveWalker.Walk(fake.Game, Today);
				AssertEveryOwnedCardClickedOnce(fake, result);
			}
		});

		// Found by the step 3 review: an overshoot must lead to smaller scrolls, not bigger ones, on a list as
		// long as a real archive.
		[TestMethod]
		public void ALongListWithFastScrollsIsWalkedInFewScrolls() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber, 24))
			{
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive) { PxPerTick = 60, Burst = 4 };
				var result = ArchiveWalker.Walk(fake.Game, Today);
				AssertEveryOwnedCardClickedOnce(fake, result, 24);
				Assert.IsTrue(result.Passes < 60, $"{result.Passes} passes for 24 rows");
			}
		});

		[TestMethod]
		public void WalkAtTheBottomOfTheListGivesTheTravelerAmbersDate() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var amber = Screen(Amber))
			{
				var fake = new FakeGame(menu, amber, null, FakeGame.Place.Archive);
				var result = ArchiveWalker.Walk(fake.Game, Today);

				Assert.AreEqual(19, result.Clicked, "4 whole rows: 5 + 5 + 5 + 4 cards, all yours; the cut-off top row isn't clicked");
				Assert.AreEqual(0, result.Grey);
				Assert.AreEqual(new DateTime(2020, 9, 27), result.Dates["Amber"]);
				Assert.AreEqual(new DateTime(2020, 9, 27), result.Dates["Traveler"]);
				Assert.AreEqual(FakeGame.Place.Menu, fake.At);
			}
		});

		// A Paimon menu without the Character Archive tile (another layout or language).
		private static Bitmap MenuWithoutTile(Bitmap menu)
		{
			var copy = (Bitmap)menu.Clone();
			using (var g = Graphics.FromImage(copy))
			using (var slate = new SolidBrush(Color.FromArgb(80, 88, 107)))
				g.FillRectangle(slate, Rectangle.FromLTRB(272, 913, 431, 1055));
			return copy;
		}

		[TestMethod]
		public void NoTileLeavesTheGameOnThePaimonMenu() => WithCharacters(() =>
		{
			using (var real = Screen(Menu))
			using (var menu = MenuWithoutTile(real))
			using (var vesna = Screen(Vesna))
			{
				var onMenu = new FakeGame(menu, vesna, null, FakeGame.Place.Menu);
				var result = ArchiveWalker.Walk(onMenu.Game, Today);
				Assert.IsFalse(result.Opened);
				Assert.AreEqual(0, result.Dates.Count);
				Assert.AreEqual(0, onMenu.Clicks.Count, "nothing clicked when the tile isn't found");
				Assert.AreEqual(0, onMenu.Escapes, "Esc on the menu would close it");
				Assert.AreEqual(FakeGame.Place.Menu, onMenu.At);

				var inWorld = new FakeGame(menu, vesna, null, FakeGame.Place.World);
				ArchiveWalker.Walk(inWorld.Game, Today);
				Assert.AreEqual(1, inWorld.Escapes, "one Esc to open the menu from the world");
				Assert.AreEqual(FakeGame.Place.Menu, inWorld.At, "and it stays open for the next scans");
			}
		});
	}
}
