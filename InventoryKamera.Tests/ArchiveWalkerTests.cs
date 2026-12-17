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
			Menu = "paimon-menu-1920x1080.jpg",
			// 1.9.0 full scan, 14 Dec 2026: the menu's new layout puts the tile in the first column, where its picture
			// spoils the label read (failed both before and after scrolling; this is after).
			ScrolledMenu = "paimon-menu-scrolled-character-archive-1920x1080.png",
			// 1.9.5: the open world the scan was started from on 16 Dec 2026; its blue-grey stone looked like menu tiles.
			OpenWorld = "open-world-blue-stone-1920x1080.jpg";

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
  ""mitya"": { ""GOOD"": ""Mitya"", ""Element"": [""electro""], ""WeaponType"": 0 },
" + string.Join(",\n", CardWords.SelectMany(w => CardEnds.Select(e => $"  \"{(w + e).ToLowerInvariant()}\": {{ \"GOOD\": \"{w + e}\", \"Element\": [\"anemo\"], \"WeaponType\": 0 }}"))) + @"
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
		public void ArchiveTileIsFoundWhenItsPictureSpoilsTheLabel() => WithCharacters(() =>
		{
			using (var menu = Screen(ScrolledMenu))
			{
				Assert.IsFalse(ArchiveWalker.IsArchiveOpen(menu));
				var tile = ArchiveWalker.FindMenuTile(menu);
				Assert.IsNotNull(tile, "Character Archive tile on the scrolled menu");
				var middle = new Point(tile.Value.Left + tile.Value.Width / 2, tile.Value.Top + tile.Value.Height / 2);
				Assert.IsTrue(Rectangle.FromLTRB(124, 740, 268, 868).Contains(middle), $"clicks the Character Archive tile, not Character or Archive: {tile}");
			}
		});

		[TestMethod]
		public void ArchiveTileLabelMayHaveJunkInFront()
		{
			// Reads from the 14 Dec 2026 log.
			foreach (var read in new[] { "Character Archive", "beongs// Character Archive", "begs] Character Archive", "Characler Archlve" })
				Assert.IsTrue(ArchiveWalker.IsArchiveTileLabel(read), read);
			foreach (var read in new[] { "WW Character", "Character", "bh Archive", "Archive", "H Popular Miliastra Wonderlands", "Adventurer Handbook", "beongs// WW Character", "xxxxxxxxxx Archive", "", null })
				Assert.IsFalse(ArchiveWalker.IsArchiveTileLabel(read), read ?? "null");
		}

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
			internal enum Place { World, Menu, Archive, Inventory }
			internal Place At;
			internal readonly Bitmap MenuScreen, ArchiveBase, List;
			internal Bitmap WorldScreen;   // a real open-world screenshot; null draws a plain colour
			internal int Offset, PxPerTick = 100, Escapes, ScrollDelayMs;
			private int pendingOffset = -1;
			private long pendingAt;
			internal double Burst = 1;
			// The name a clicked card shows at the bottom right (as in the game, each card its own); null keeps
			// the archive screenshot's own name.
			internal Func<int, int, string> Title = CardTitle;
			internal string Shown;
			internal readonly List<Point> Clicks = new List<Point>(), Hovers = new List<Point>();
			internal readonly Dictionary<Tuple<int, int>, int> CardClicks = new Dictionary<Tuple<int, int>, int>();
			private long now;

			internal FakeGame(Bitmap menu, Bitmap archive, Bitmap list, Place start)
			{
				MenuScreen = menu; ArchiveBase = archive; List = list; At = start;
			}

			internal int MaxOffset => List == null ? 0 : Math.Max(0, List.Height - (ArchiveWalker.GridBottom - ArchiveWalker.GridTop));

			private Bitmap Render()
			{
				if (pendingOffset >= 0 && now >= pendingAt) { Offset = pendingOffset; pendingOffset = -1; }
				if (At == Place.World && WorldScreen != null) return (Bitmap)WorldScreen.Clone();
				if (At == Place.World || At == Place.Inventory)
				{
					var world = new Bitmap(1920, 1080);
					using (var g = Graphics.FromImage(world)) g.Clear(At == Place.World ? Color.DarkOliveGreen : Color.Wheat);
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
					if (Shown != null)
						using (var dark = new SolidBrush(Color.FromArgb(30, 30, 70)))
						using (var font = new Font("Arial", 34, FontStyle.Bold))
						{
							var area = Rectangle.FromLTRB(1300, 866, 1890, 936);
							g.FillRectangle(dark, area);
							g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
							g.DrawString(Shown, font, Brushes.White, area, new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center });
						}
				}
				return screen;
			}

			internal ArchiveWalker.Game Game => new ArchiveWalker.Game
			{
				Capture = Render,
				CaptureArea = r => { using (var all = Render()) return all.Clone(r, all.PixelFormat); },
				Move = p => Hovers.Add(p),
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
					Shown = Title?.Invoke(row, col);
				},
				Scroll = (p, ticks) =>
				{
					if (At != Place.Archive) return;
					double px = ticks * PxPerTick * (Math.Abs(ticks) >= 3 ? Burst : 1);
					int from = pendingOffset >= 0 ? pendingOffset : Offset;
					int to = Math.Max(0, Math.Min(MaxOffset, from + (int)px));
					if (ScrollDelayMs <= 0) Offset = to;
					else { pendingOffset = to; pendingAt = now + ScrollDelayMs; }   // the game starts the scroll late
				},
				Escape = () =>
				{
					Escapes++;
					// Archive → menu, menu → world, world → menu, inventory → world.
					At = At == Place.Menu || At == Place.Inventory ? Place.World : Place.Menu;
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
		private static Bitmap TallList(Bitmap vesna, Bitmap amber, int rows = 8, bool names = true)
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
			// Each card gets a name of its own on its strip, as in the game, where no two cards share one.
			for (int k = 0; k < rows && names; k++)
			{
				int bottom = ListPad + (int)Math.Round(k * ArchiveWalker.RowPitch) + 8 + ArchiveWalker.CardHeight;
				for (int col = 0; col < 5; col++)
				{
					int left = ArchiveWalker.CardLefts[col];
					Color strip = list.GetPixel(left + 10, bottom - 5);
					if (strip.B > strip.R + 30) continue;   // no card here (the blue background)
					using (var g = Graphics.FromImage(list))
					using (var fill = new SolidBrush(strip))
					using (var ink = new SolidBrush(strip.GetBrightness() > 0.5 ? Color.FromArgb(70, 55, 45) : Color.FromArgb(45, 45, 45)))
					using (var font = new Font("Georgia", 11, FontStyle.Bold))
					{
						var area = Rectangle.FromLTRB(left + 6, bottom - 25, left + 127, bottom - 2);
						g.FillRectangle(fill, area);
						g.DrawString(CardWords[k % CardWords.Length] + CardEnds[col], font, ink, area, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
					}
				}
			}
			return list;
		}

		private static readonly string[] CardWords = { "Alder", "Birch", "Cedar", "Dogwood", "Ember", "Fennel", "Garlic", "Hazel", "Indigo", "Juniper",
			"Kelp", "Larch", "Maple", "Nutmeg", "Olive", "Pepper", "Quince", "Rowan", "Spruce", "Thyme", "Umber", "Violet", "Willow", "Yarrow" };
		private static readonly string[] CardEnds = { "pa", "ke", "mi", "so", "tu" };

		// The name on the card at (row, column) of the tall list, as on its strip.
		private static string CardTitle(int row, int column) => CardWords[row % CardWords.Length] + CardEnds[column];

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
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Menu);   // the archive opens at the top
				var result = ArchiveWalker.Walk(fake.Game, Today);

				Assert.IsTrue(result.Opened);
				AssertEveryOwnedCardClickedOnce(fake, result);
				Assert.AreEqual(29, result.Clicked);
				Assert.AreEqual(0, result.NoResponse);
				// The test font's l can read as | ; such a name is unmatched, but still read once.
				Assert.AreEqual(29, result.Dates.Count + result.Unmatched.Count, "each card its own character, read once: read " + string.Join(" ", result.Dates.Keys) + "; unmatched " + string.Join(" | ", result.Unmatched) + $"; not obtained {result.NotObtained}, unreadable {result.Unreadable}, no response {result.NoResponse}");
				Assert.AreEqual(new DateTime(2026, 9, 29), result.Dates["Alderso"], "the date shown is Vesna's throughout");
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
				// Said in every message, so a rare failure (once in 7 full Release runs, 2 Dec) shows which check misread.
				string seen = $"opened {result.Opened}, at {onMenu.At}, clicks [{string.Join(" ", onMenu.Clicks)}], escapes {onMenu.Escapes}, " +
					$"read again now: menu as {ArchiveWalker.Where(menu)}, archive header {ArchiveWalker.IsArchiveOpen(menu)}, tile {ArchiveWalker.FindMenuTile(menu)}";
				Assert.IsFalse(result.Opened, seen);
				Assert.AreEqual(0, result.Dates.Count, seen);
				Assert.AreEqual(0, onMenu.Clicks.Count, "nothing clicked when the tile isn't found; " + seen);
				Assert.AreEqual(0, onMenu.Escapes, "Esc on the menu would close it; " + seen);
				Assert.AreEqual(FakeGame.Place.Menu, onMenu.At);

				var inWorld = new FakeGame(menu, vesna, null, FakeGame.Place.World);
				ArchiveWalker.Walk(inWorld.Game, Today);
				Assert.AreEqual(1, inWorld.Escapes, "one Esc to open the menu from the world");
				Assert.AreEqual(FakeGame.Place.Menu, inWorld.At, "and it stays open for the next scans");
			}
		});

		// Live scan 2 Dec: cards are told apart by the names on their strips, read without clicking.
		[TestMethod]
		public void CardNamesAreReadFromTheirStrips() => WithCharacters(() =>
		{
			foreach (var file in new[] { Vesna, Amber })
				using (var screen = Screen(file))
				using (var p = new Pixels(screen))
				{
					var names = ArchiveWalker.FullRowBottoms(p).SelectMany(b => ArchiveWalker.RowCards(p, b))
						.Where(c => c.Item2 != ArchiveWalker.Card.Empty).Select(c => ArchiveWalker.CardName(p, c.Item1)).ToList();
					string all = string.Join(", ", names.Select(n => n ?? "(null)"));
					Assert.IsTrue(names.All(n => n != null), $"{file}: every strip read: {all}");
					Assert.AreEqual(names.Count, names.Distinct().Count(), $"{file}: no two cards alike: {all}");
					Assert.IsTrue(names.Contains(file == Vesna ? "vesna" : "amber"), $"{file}: {all}");
				}
		});

		[TestMethod]
		public void TheScanStartsOnThePaimonMenu() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			{
				var onMenu = new FakeGame(menu, vesna, null, FakeGame.Place.Menu);
				Assert.IsTrue(ArchiveWalker.EnsurePaimonMenu(onMenu.Game));
				Assert.AreEqual(0, onMenu.Escapes, "Esc on the menu would close it");

				var inWorld = new FakeGame(menu, vesna, null, FakeGame.Place.World);
				Assert.IsTrue(ArchiveWalker.EnsurePaimonMenu(inWorld.Game));
				Assert.AreEqual(1, inWorld.Escapes);
				Assert.AreEqual(FakeGame.Place.Menu, inWorld.At);

				var inInventory = new FakeGame(menu, vesna, null, FakeGame.Place.Inventory);
				Assert.IsTrue(ArchiveWalker.EnsurePaimonMenu(inInventory.Game), "found by the review: Inventory → world → menu");
				Assert.AreEqual(2, inInventory.Escapes);
				Assert.AreEqual(FakeGame.Place.Menu, inInventory.At);

				var inArchive = new FakeGame(menu, vesna, null, FakeGame.Place.Archive);
				Assert.IsTrue(ArchiveWalker.EnsurePaimonMenu(inArchive.Game));
				Assert.AreEqual(FakeGame.Place.Menu, inArchive.At);

				// A menu that isn't recognised: false, and a second Esc so a real menu isn't left closed.
				using (var other = MenuWithoutTiles(menu))
				{
					var unknown = new FakeGame(other, vesna, null, FakeGame.Place.Menu);
					Assert.IsFalse(ArchiveWalker.EnsurePaimonMenu(unknown.Game));
					Assert.AreEqual(2, unknown.Escapes);
					Assert.AreEqual(FakeGame.Place.Menu, unknown.At);
				}
			}
		});

		// 1.9.5, live scan 16 Dec 2026: blue-grey stone in the open world passed the old "4 slate blocks" rule, so
		// the scan didn't press Esc for the menu and never reached the inventory. The menu is found by its grid now.
		[DataTestMethod]
		[DataRow(Menu, true)]
		[DataRow(ScrolledMenu, true)]
		[DataRow("paimon-menu-shop-selected-1920x1080.jpg", true)]
		[DataRow(OpenWorld, false)]
		[DataRow("shop-recommended-welkin-1920x1080.png", false)]
		[DataRow("shop-paimons-bargains-starglitter-1920x1080.png", false)]
		[DataRow(Vesna, false)]
		[DataRow("tab-materials-1920x1080.png", false)]
		[DataRow("wish-standard-banner-1920x1080.jpg", false)]
		public void ThePaimonMenuIsToldApartFromOtherScreens(string file, bool isMenu) => WithCharacters(() =>
		{
			using (var screen = Screen(file))
			using (var p = new Pixels(screen))
			{
				var tiles = ArchiveWalker.MenuTiles(p);
				string seen = $"{file}: {tiles.Count} slate blocks " + string.Join(" ", tiles.Select(t => $"[{t.Left},{t.Top},h{t.Height}]"));
				Assert.AreEqual(isMenu, ArchiveWalker.Where(screen) == ArchiveWalker.Place.Menu, seen);
			}
		});

		[TestMethod]
		public void TheScanOpensTheMenuFromTheRealOpenWorld() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var world = Screen(OpenWorld))
			{
				var game = new FakeGame(menu, vesna, null, FakeGame.Place.World) { WorldScreen = world };
				Assert.IsTrue(ArchiveWalker.EnsurePaimonMenu(game.Game));
				Assert.AreEqual(1, game.Escapes, "the stone isn't taken for the menu, so Esc is pressed once");
				Assert.AreEqual(FakeGame.Place.Menu, game.At);
			}
		});

		// The grid rule without screenshots: blocks at the menu's columns, 128 px tall unless said otherwise.
		private static List<Rectangle> Blocks(params (int column, int top, int height)[] blocks) =>
			blocks.Select(b => new Rectangle(ArchiveWalker.MenuLefts[b.column], b.top, ArchiveWalker.MenuTileWidth, b.height)).ToList();

		[TestMethod]
		public void TheMenuGridNeedsTwoRowsOfThreeLinedUpTiles()
		{
			var size = new Size(1920, 1080);
			Assert.IsTrue(ArchiveWalker.LooksLikeMenuGrid(Blocks((0, 354, 128), (1, 354, 128), (2, 356, 128), (0, 494, 130), (1, 494, 130), (3, 492, 129)), size));
			Assert.IsFalse(ArchiveWalker.LooksLikeMenuGrid(Blocks((0, 354, 128), (1, 354, 128), (2, 356, 128)), size), "one row");
			Assert.IsFalse(ArchiveWalker.LooksLikeMenuGrid(Blocks((0, 354, 128), (1, 354, 128), (0, 494, 130), (1, 494, 130)), size), "two columns");
			Assert.IsFalse(ArchiveWalker.LooksLikeMenuGrid(Blocks((0, 912, 103), (1, 841, 148), (2, 583, 186), (2, 798, 121), (3, 625, 130)), size), "the open world's stone");
			Assert.IsFalse(ArchiveWalker.LooksLikeMenuGrid(Blocks((0, 330, 400), (1, 330, 400), (2, 330, 400), (0, 750, 300), (1, 750, 300), (2, 750, 300)), size), "lined up but not tile-sized");
			Assert.IsTrue(ArchiveWalker.LooksLikeMenuGrid(Blocks((0, 236, 85), (1, 236, 85), (2, 238, 85), (0, 329, 87), (1, 329, 87), (2, 329, 87)), new Size(1280, 720)), "scaled to a 1280x720 window");
		}

		private static Bitmap MenuWithoutTiles(Bitmap menu)
		{
			var copy = (Bitmap)menu.Clone();
			using (var g = Graphics.FromImage(copy)) g.Clear(Color.DarkSlateBlue);
			return copy;
		}

		[TestMethod]
		public void TheWalkScrollsWithTheMouseBetweenCards() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber))
			{
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive);
				ArchiveWalker.Walk(fake.Game, Today);
				Assert.IsTrue(fake.Hovers.Count > 0);
				foreach (var p in fake.Hovers)
					Assert.IsFalse(ArchiveWalker.CardLefts.Any(l => p.X >= l && p.X < l + ArchiveWalker.CardWidth), $"{p} is over a card");
			}
		});

		// The user's five archive pages of 2 Dec 2026 (game 7.2, sorted Default), in scroll order.
		private static readonly string[] Pages = { "archive-page-1-mitya-vesna-nefer-1920x1080.jpg", "archive-page-2-dahlia-iansan-arlecchino-1920x1080.jpg", "archive-page-3-furina-wriothesley-cyno-1920x1080.jpg",
			"archive-page-4-yelan-shenhe-rosaria-1920x1080.jpg", "archive-page-5-xinyan-jean-razor-1920x1080.jpg" };

		private static List<ArchiveWalker.StripName> Strips(Pixels p) =>
			ArchiveWalker.FullRowBottoms(p).SelectMany(b => ArchiveWalker.RowCards(p, b).Select((c, col) => new ArchiveWalker.StripName
			{ Bottom = b, Card = c.Item1, Kind = c.Item2, Column = col, Name = c.Item2 == ArchiveWalker.Card.Empty ? null : ArchiveWalker.CardName(p, c.Item1) })).ToList();

		[TestMethod]
		public void EveryPageOfTheRealArchiveHasItsNamesRead() => WithCharacters(() =>
		{
			var expected = new[] { new[] { "mitya", "vesna", "nefer" }, new[] { "dahlia", "iansan", "arlecchino" }, new[] { "furina", "wriothesley", "cyno" },
				new[] { "yelan", "shenhe", "rosaria" }, new[] { "xinyan", "jean", "razor" } };
			for (int i = 0; i < Pages.Length; i++)
				using (var screen = Screen(Pages[i]))
				using (var p = new Pixels(screen))
				{
					var strips = Strips(p);
					string all = string.Join(", ", strips.Select(c => c.Name ?? "(null)"));
					Assert.AreEqual(20, strips.Count, $"page {i + 1}: 4 full rows of 5: {all}");
					Assert.IsTrue(strips.All(c => c.Name != null), $"page {i + 1}: every strip read: {all}");
					foreach (var name in expected[i])
						Assert.IsTrue(strips.Any(c => Navigation.EditDistance(c.Name, name) <= 1), $"page {i + 1}: {name} (a letter off is fine: the walk matches so) in {all}");
				}
		});

		[TestMethod]
		public void AScrollIsMeasuredFromTheNames() => WithCharacters(() =>
		{
			foreach (var page in new[] { Pages[0], Pages[3] })   // page 4 has "Kamisato .." twice
				using (var screen = Screen(page))
				using (var before = new Pixels(screen))
				{
					var was = Strips(before).Where(c => c.Name != null).ToList();
					using (var same = new Pixels(screen)) Assert.AreEqual(0, ArchiveWalker.ShiftFromNames(was, Strips(same)));
					foreach (int d in new[] { 177, 355, 532 })
						using (var moved = Shifted(screen, d))
						using (var after = new Pixels(moved))
						{
							int? shift = ArchiveWalker.ShiftFromNames(was, Strips(after));
							Assert.IsNotNull(shift, $"{page}: moved {d}");
							Assert.IsTrue(Math.Abs(shift.Value - d) <= 3, $"{page}: moved {d}, measured {shift}");
						}
				}
			using (var first = Screen(Pages[0]))
			using (var second = Screen(Pages[1]))
			using (var a = new Pixels(first))
			using (var b = new Pixels(second))
				Assert.IsNull(ArchiveWalker.ShiftFromNames(Strips(a).Where(c => c.Name != null).ToList(), Strips(b)), "no card in common: a scroll too far");
		});

		// Found by the step 4b review: a scroll the game starts late mustn't look like the end of the list.
		[TestMethod]
		public void AScrollThatStartsLateIsWaitedFor() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber))
			{
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive) { ScrollDelayMs = 500 };
				var result = ArchiveWalker.Walk(fake.Game, Today);
				AssertEveryOwnedCardClickedOnce(fake, result);
			}
		});

		// Found by the step 4b review: strips that can't be read left nothing to compare and crashed the walk,
		// losing the dates already read.
		[TestMethod]
		public void UnreadableStripsDontStopTheWalk() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber, 8, names: false))
			{
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive);
				var result = ArchiveWalker.Walk(fake.Game, Today);
				Assert.IsTrue(result.ReachedEnd, "walked to the end");
				Assert.AreEqual(new DateTime(2026, 9, 29), result.Dates["Alderso"], "the dates read are kept");
				Assert.AreEqual(FakeGame.Place.Menu, fake.At);
			}
		});

		[TestMethod]
		public void ImpossibleScrollDistancesAreRejected()
		{
			ArchiveWalker.StripName Strip(int column, string name, int bottom) => new ArchiveWalker.StripName { Column = column, Name = name, Bottom = bottom };
			var before = new List<ArchiveWalker.StripName> { Strip(0, "kamisato", 300), Strip(1, "yelan", 300), Strip(0, "kamisato", 650) };
			// After scrolling 355 px the lower "Kamisato .." (at 650) is at 295, and the upper one is gone; matched
			// against the upper one too, it would give 5 px.
			var after = new List<ArchiveWalker.StripName> { Strip(0, "kamisato", 295) };
			Assert.AreEqual(355, ArchiveWalker.ShiftFromNames(before, after, 1, 865, 340, 177), "the match nearest the distance expected");
			after = new List<ArchiveWalker.StripName> { Strip(1, "yelan", 300) };
			Assert.IsNull(ArchiveWalker.ShiftFromNames(before, after, 1, 865, 355, 177), "0 px after a scroll that moved is a wrong match");
			after = new List<ArchiveWalker.StripName> { Strip(1, "yelan", 200) };
			Assert.IsNull(ArchiveWalker.ShiftFromNames(before, after, 1, 865, 355, 177), "one match at 100 px, far from the 355 expected, is too far off");
			Assert.AreEqual(100, ArchiveWalker.ShiftFromNames(before, after, 1, 865, 0, 177), "but taken when nothing is expected yet");
		}

		// Live scan 2 Dec: sorted Default, Amber is the last card; the walk ends with her and goes back to the menu.
		[TestMethod]
		public void TheWalkEndsWithAmber() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber, 24))
			{
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive);
				fake.Title = (row, col) => row == 9 && col == 3 ? "Amber" : CardTitle(row, col);   // row 9 is like row 1: column 3 is yours
				var result = ArchiveWalker.Walk(fake.Game, Today);
				Assert.IsTrue(result.ReachedEnd);
				Assert.IsTrue(result.Dates.ContainsKey("Amber") && result.Dates.ContainsKey("Traveler"), "read " + string.Join(" ", result.Dates.Keys) + "; unmatched " + string.Join(" | ", result.Unmatched));
				var after = fake.CardClicks.Keys.Where(k => k.Item1 > 9 || (k.Item1 == 9 && k.Item2 > 3)).ToList();
				Assert.AreEqual(0, after.Count, "nothing clicked after Amber: " + string.Join(" ", after));
				Assert.IsTrue(fake.Offset < fake.MaxOffset, "stopped before the end of the list");
				Assert.AreEqual(FakeGame.Place.Menu, fake.At, "back on the Paimon menu");

				// Amber in the first row: the list is sorted the other way round, so the walk goes on.
				var reversed = new FakeGame(menu, vesna, list, FakeGame.Place.Archive);
				reversed.Title = (row, col) => row == 0 && col == 3 ? "Amber" : CardTitle(row, col);
				var all = ArchiveWalker.Walk(reversed.Game, Today);
				AssertEveryOwnedCardClickedOnce(reversed, all, 24);
			}
		});

		// Live scan 2 Dec: a walk that lost its place went round the last pages; pages with no new character end it.
		[TestMethod]
		public void PagesWithNoNewCharacterEndTheWalk() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber, 24))
			{
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive) { Title = (row, col) => "Birchpa" };
				var result = ArchiveWalker.Walk(fake.Game, Today);
				Assert.IsFalse(result.ReachedEnd);
				Assert.IsTrue(fake.Offset < fake.MaxOffset, "stopped early");
				Assert.IsTrue(result.Passes <= 5, $"{result.Passes} passes");
				Assert.AreEqual(FakeGame.Place.Menu, fake.At);
			}
		});

		// Found by the review: an account without the newest characters has pages of grey cards only at the top
		// of the list; they mustn't end the walk.
		[TestMethod]
		public void PagesOfOnlyGreyCardsDontEndTheWalk() => WithCharacters(() =>
		{
			using (var menu = Screen(Menu))
			using (var vesna = Screen(Vesna))
			using (var amber = Screen(Amber))
			using (var list = TallList(vesna, amber, 24))
			{
				// The first 14 rows grey, as the game shows a character you don't have: no colour, half as bright
				// (the strip ~100, its name still darker).
				for (int k = 0; k < 14; k++)
					for (int col = 0; col < 5; col++)
					{
						int bottom = ListPad + (int)Math.Round(k * ArchiveWalker.RowPitch) + 8 + ArchiveWalker.CardHeight;
						int left = ArchiveWalker.CardLefts[col];
						for (int y = bottom - ArchiveWalker.CardHeight; y < bottom; y++)
							for (int x = left; x < left + ArchiveWalker.CardWidth; x++)
							{
								Color c = list.GetPixel(x, y);
								int v = (c.R + c.G * 2 + c.B) / 8;
								list.SetPixel(x, y, Color.FromArgb(v, v, v));
							}
					}
				var fake = new FakeGame(menu, vesna, list, FakeGame.Place.Archive);
				var result = ArchiveWalker.Walk(fake.Game, Today);
				Assert.IsTrue(result.ReachedEnd, $"walked to the end; {result.Passes} passes, {fake.CardClicks.Count} cards clicked, {result.Grey} grey");
				Assert.IsTrue(fake.CardClicks.Keys.Any(k => k.Item1 >= 20), "cards in the last rows were read");
			}
		});
	}
}
