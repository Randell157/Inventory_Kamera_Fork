using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace InventoryKamera
{
	// 1.8.0 step 3: opens the Character Archive (Paimon menu → "Character Archive") and clicks every owned
	// character's card, reading the date it joined the party with ArchiveReader. Grey cards (characters you
	// don't have) are skipped by their colour. The game is reached only through ArchiveGame, so the walk is
	// tested offline on screenshots.
	internal static class ArchiveWalker
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		// Measured on 1920x1080 screenshots (16:9, 2 Dec 2026) and scaled to the window. Other screen shapes
		// are untested: the menu and the grid may sit elsewhere there.
		// Archive grid: 5 cards a row, 133 x 160 px, rows 177.5 px apart; the list shows y 95-960.
		internal static readonly int[] CardLefts = { 49, 198, 346, 495, 644 };
		internal const int CardWidth = 133, CardHeight = 160, GridTop = 95, GridBottom = 960;
		internal const double RowPitch = 177.5;
		// Between the first two columns of cards: scrolling there lights up no card.
		private static readonly Point ScrollPoint = new Point(190, 530);
		// Paimon menu: 4 slate tiles a row, 143 px wide; the label is in the lower part of the tile.
		internal static readonly int[] MenuLefts = { 124, 280, 436, 592 };
		internal const int MenuTileWidth = 143, MenuTop = 330, MenuBottom = 1075;
		private static readonly Point MenuMiddle = new Point(430, 700);
		// The archive's title at the top left, gold on dark.
		internal static readonly Rectangle Header = Rectangle.FromLTRB(135, 25, 400, 72);

		private const string ArchiveLetters = "characterarchive";
		internal const int OpenLimitMs = 4000, CardLimitMs = 2500, ScrollSettleMs = 1500, ScrollStartMs = 1000, MaxPasses = 300;

		internal enum Card { Owned, Grey, Empty }

		/// <summary>The game as the walk sees it; <see cref="Live"/> for the real one, a fake in tests.</summary>
		internal sealed class Game
		{
			internal Func<Bitmap> Capture;                 // the whole window
			internal Func<Rectangle, Bitmap> CaptureArea;  // part of it
			internal Action<Point> Click;
			internal Action<Point> Move;                   // the mouse, without clicking
			internal Action<Point, int> Scroll;            // with the mouse at the point; ticks > 0 scroll down
			internal Action Escape;
			internal Action<WindowsInput.Native.VirtualKeyCode> Press;   // any other key (1.9.0: F3 and Q)
			internal Action WaitUi;                        // after opening or closing a screen
			internal Action<int> Wait;
			internal Func<long> Now;                       // ms
		}

		internal sealed class Result
		{
			// GOOD key ("Vesna"; "Traveler" for every Traveler) → the date they joined.
			internal readonly Dictionary<string, DateTime> Dates = new Dictionary<string, DateTime>(StringComparer.Ordinal);
			internal readonly List<string> Unmatched = new List<string>();
			// 1.10.2: owned characters whose card was named, but whose date couldn't be read.
			internal readonly List<string> UnreadableNames = new List<string>();
			internal bool Opened;
			internal int Clicked, Grey, NotObtained, Unreadable, Mannequins, NoResponse, RowsSkipped, Passes;
			internal bool ReachedEnd;
		}

		internal static Game Live()
		{
			var clock = Stopwatch.StartNew();
			return new Game
			{
				Capture = () => Navigation.CaptureWindow(),
				CaptureArea = r => Navigation.CaptureRegion(r),
				Click = p => Navigation.Click(p),
				Move = p => Navigation.SetCursor(p),
				Scroll = (p, ticks) =>
				{
					Navigation.SetCursor(p);
					Navigation.Wait(50);
					Navigation.Scroll(ticks > 0 ? Navigation.Direction.DOWN : Navigation.Direction.UP, Math.Abs(ticks), 20);
				},
				Escape = () => Navigation.sim.Keyboard.KeyPress(Navigation.escapeKey),
				Press = key => Navigation.sim.Keyboard.KeyPress(key),
				WaitUi = () => Navigation.SystemWait(Navigation.Speed.UI),
				Wait = ms => Navigation.Wait(ms),
				Now = () => clock.ElapsedMilliseconds,
			};
		}

		/// <summary>
		/// Opens the archive, reads every owned character's date and closes it again, back to the Paimon menu.
		/// Never throws for a screen it doesn't recognise: it logs, saves a screenshot and returns what it has.
		/// </summary>
		internal static Result Walk(Game game, DateTime today)
		{
			var result = new Result();
			Size size;
			using (var first = game.Capture()) size = first.Size;
			if (Math.Abs(size.Width / (double)size.Height - 16 / 9.0) > 0.01)
				Logger.Warn("Obtain dates: positions were measured on 16:9 screens; this window is {0}x{1}, so dates may be missed", size.Width, size.Height);

			if (!Open(game))
			{
				Logger.Error("Obtain dates: couldn't open the Character Archive from the Paimon menu; no dates read");
				SaveScreenshot(game, "archive-open-failed");
				EndOnMenu(game);
				return result;
			}
			result.Opened = true;
			Logger.Info("Obtain dates: Character Archive open");

			try
			{
				WalkGrid(game, today, result);
			}
			catch (ThreadAbortException) { throw; }
			catch (Exception)
			{
				EndOnMenu(game);
				throw;
			}
			EndOnMenu(game);   // back to the Paimon menu, where the other scans also leave the game

			ApplyTraveler(result.Dates);
			Logger.Info("Obtain dates: {0} read, {1} grey cards skipped, {2} names not matched{3}, {4} dates unreadable, " +
				"{5} not yet obtained, {6} mannequins, {7} cards didn't respond, {8} scrolls estimated, {9} cards clicked",
				result.Dates.Count, result.Grey, result.Unmatched.Count,
				result.Unmatched.Count == 0 ? "" : " (" + string.Join(", ", result.Unmatched) + ")",
				result.Unreadable, result.NotObtained, result.Mannequins, result.NoResponse, result.RowsSkipped, result.Clicked);
			return result;
		}

		/// <summary>Puts each scanned character's date on it for the export, logs any left without one, and returns their names.</summary>
		internal static List<string> AddDates(IEnumerable<Character> characters, IDictionary<string, DateTime> dates)
		{
			var missing = new List<string>();
			foreach (var character in characters ?? Enumerable.Empty<Character>())
			{
				string key = character.LocationGOOD;
				if (key != null && dates.TryGetValue(key, out DateTime date))
					character.Obtained = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
				else
				{
					character.Obtained = null;
					missing.Add(key ?? "?");
				}
			}
			// No dates at all: the walk already said why (archive not opened); don't list every character too.
			if (missing.Count > 0 && dates.Count > 0)
			{
				Logger.Warn("Obtain dates: no date for {0} scanned characters: {1}", missing.Count, string.Join(", ", missing));
				return missing;
			}
			return new List<string>();
		}

		/// <summary>1.10.2: characters whose archive date was unreadable when other dates were read.</summary>
		internal static List<string> UnreadableMissing(Result walk)
		{
			if (walk == null || walk.Dates.Count == 0) return new List<string>();
			var missing = walk.UnreadableNames.Where(name => !walk.Dates.ContainsKey(name)).ToList();
			// Traveler has no archive card and borrows Amber's date (ApplyTraveler), so missing Amber misses Traveler too.
			if (missing.Contains("Amber", StringComparer.Ordinal) && !walk.Dates.ContainsKey("Traveler") && !missing.Contains("Traveler", StringComparer.Ordinal))
				missing.Add("Traveler");
			return missing;
		}

		/// <summary>1.10.2: combines missing dates on scanned characters with any unreadable archive cards (e.g. partial character scan or dates-only).</summary>
		internal static List<string> MissingDates(bool scanCharacters, IEnumerable<Character> characters, Result walk)
		{
			var unreadable = UnreadableMissing(walk);
			if (!scanCharacters) return unreadable;
			var scannedMissing = AddDates(characters, walk?.Dates ?? new Dictionary<string, DateTime>());
			return scannedMissing.Union(unreadable, StringComparer.Ordinal).ToList();
		}

		/// <summary>The Traveler has no archive card; they joined when Amber did, the first character everyone gets.</summary>
		internal static void ApplyTraveler(Dictionary<string, DateTime> dates)
		{
			if (dates.TryGetValue("Amber", out DateTime amber))
			{
				dates["Traveler"] = amber;
				Logger.Info("Obtained: Traveler {0:yyyy-MM-dd} (Amber's date)", amber);
			}
			else Logger.Warn("Obtain dates: no date for Amber, so none for the Traveler");
		}

		#region Opening

		// Looks for the archive or its menu tile; between looks it scrolls the menu down (the tile may be
		// below), opens the menu with Esc only if the game shows neither the menu nor the archive (Esc on the
		// menu would close it), and scrolls again.
		private static bool Open(Game game)
		{
			var between = new Action[]
			{
				null,
				() => game.Scroll(Scale(MenuMiddle, CurrentSize(game)), 5),
				() => { if (Where(game) == Place.Other) { Logger.Debug("Obtain dates: not on the Paimon menu; pressing Esc"); game.Escape(); game.WaitUi(); } },
				() => game.Scroll(Scale(MenuMiddle, CurrentSize(game)), 5),
			};
			for (int look = 0; look < between.Length; look++)
			{
				if (between[look] != null) { between[look](); game.Wait(300); }
				Rectangle? tile;
				using (var screen = game.Capture())
				{
					if (IsArchiveOpen(screen)) return true;
					tile = FindMenuTile(screen);
				}
				if (tile == null)
				{
					Logger.Debug("Obtain dates: no Character Archive tile on screen (look {0})", look + 1);
					continue;
				}
				var t = tile.Value;
				game.Click(new Point(t.Left + t.Width / 2, t.Top + t.Height / 2));
				if (WaitUntil(game, OpenLimitMs, s => IsArchiveOpen(s))) return true;
				Logger.Warn("Obtain dates: clicked the Character Archive tile but the archive didn't open");
			}
			return false;
		}

		internal enum Place { Archive, Menu, Other }

		internal static Place Where(Bitmap screen)
		{
			if (IsArchiveOpen(screen)) return Place.Archive;
			using (var p = new Pixels(screen))
				return LooksLikeMenuGrid(MenuTiles(p), screen.Size) ? Place.Menu : Place.Other;
		}

		/// <summary>
		/// 1.9.5: true when the slate blocks form the menu's grid: at least 2 rows where 3 or more of the 4 columns
		/// have a tile-sized block starting at the same height. Counting blocks alone (4 or more) passed in the open
		/// world (live scan 16 Dec 2026: blue-grey stone gave 5 blocks at random heights) and on the shop's Welkin
		/// page (6), so the scan skipped opening the menu and never reached the inventory. Real menus give
		/// 17-18 blocks, 107-141 px tall, in rows across all 4 columns.
		/// </summary>
		internal static bool LooksLikeMenuGrid(List<Rectangle> tiles, Size size)
		{
			int minHeight = SY(95, size), maxHeight = SY(155, size), sameRow = SY(12, size);
			var sized = tiles.Where(t => t.Height >= minHeight && t.Height <= maxHeight).ToList();
			var rowTops = new List<int>();
			foreach (var tile in sized.OrderBy(t => t.Top))
			{
				if (rowTops.Any(top => Math.Abs(top - tile.Top) <= sameRow)) continue;
				int columns = sized.Where(t => Math.Abs(t.Top - tile.Top) <= sameRow).Select(t => t.Left).Distinct().Count();
				if (columns >= 3) rowTops.Add(tile.Top);
			}
			return rowTops.Count >= 2;
		}

		private static Place Where(Game game)
		{
			using (var screen = game.Capture()) return Where(screen);
		}

		/// <summary>
		/// 1.8.0: every scan starts on the Paimon menu (the Traveler's name is read there first). From the open
		/// world one Esc opens it; from the archive one Esc goes back to it; from another screen it takes two.
		/// False if it still isn't showing after two presses.
		/// </summary>
		/// <param name="context">Log prefix ("Start", "Currency").</param>
		/// <param name="screenshot">Where a failure's screenshot goes, under logging.</param>
		internal static bool EnsurePaimonMenu(Game game, string context = "Start", string screenshot = "characters/start-no-menu")
		{
			Place at = Where(game);
			if (at == Place.Menu) return true;
			Logger.Info("{0}: {1}; pressing Esc for the Paimon menu", context, at == Place.Archive ? "in the Character Archive" : "not on the Paimon menu");
			game.Escape();
			game.WaitUi();
			if (Where(game) == Place.Menu) return true;
			// From another screen (the Inventory) the first Esc goes to the open world; a second opens the menu.
			// If the menu just wasn't recognised, the second Esc opens it again rather than leaving it closed.
			game.Escape();
			game.WaitUi();
			if (Where(game) == Place.Menu) return true;
			Logger.Warn("{0}: the Paimon menu isn't showing after two Esc presses", context);
			SaveScreenshotAs(game, screenshot);
			return false;
		}

		// Leaves the game on the Paimon menu, where the following scans expect it (they press Esc, then B):
		// Esc out of the archive, or Esc to open the menu from the game. At most two presses, each checked.
		private static void EndOnMenu(Game game)
		{
			for (int i = 0; i < 2; i++)
			{
				if (Where(game) == Place.Menu) return;
				game.Escape();
				game.WaitUi();
			}
			if (Where(game) != Place.Menu) Logger.Warn("Obtain dates: the Paimon menu isn't showing after the archive; the next scans may not find their tabs");
		}

		internal static bool WaitUntil(Game game, int limitMs, Func<Bitmap, bool> test)
		{
			long start = game.Now();
			while (game.Now() - start < limitMs)
			{
				game.Wait(150);
				using (var screen = game.Capture())
					if (test(screen)) return true;
			}
			return false;
		}

		private static Size CurrentSize(Game game)
		{
			using (var s = game.Capture()) return s.Size;
		}

		internal static bool IsArchiveOpen(Bitmap screen)
		{
			var area = Scale(Header, screen.Size);
			using (var p = new Pixels(screen))
			using (var text = Threshold(p, area, (r, g, b) => Math.Max(r, Math.Max(g, b)) >= 170 && (r + g) / 2 >= 150))
				return LooksLike(GenshinProcesor.AnalyzeText(text), ArchiveLetters);
		}

		/// <summary>The "Character Archive" tile of the Paimon menu, or null. "Character" and "Archive" are tiles too.</summary>
		internal static Rectangle? FindMenuTile(Bitmap screen)
		{
			using (var p = new Pixels(screen))
			{
				foreach (var tile in MenuTiles(p))
				{
					var label = Rectangle.FromLTRB(tile.Left, tile.Top + (int)(tile.Height * 0.55), tile.Right, tile.Bottom - 2);
					using (var text = Threshold(p, label, (r, g, b) => Math.Min(r, Math.Min(g, b)) >= 170))
					{
						string read = GenshinProcesor.AnalyzeText(text, Tesseract.PageSegMode.SingleBlock);
						Logger.Debug("Obtain dates: menu tile at {0},{1} reads \"{2}\"", tile.Left, tile.Top, Regex.Replace(read, @"\s+", " ").Trim());
						if (IsArchiveTileLabel(read)) return tile;
					}
				}
			}
			return null;
		}

		// Slate tiles found down a line just inside each column's left edge, clear of the icons.
		internal static List<Rectangle> MenuTiles(Pixels p)
		{
			var tiles = new List<Rectangle>();
			Size size = new Size(p.Width, p.Height);
			int top = SY(MenuTop, size), bottom = Math.Min(p.Height - 1, SY(MenuBottom, size));
			foreach (int left in MenuLefts)
			{
				int x = SX(left + 6, size), l = SX(left, size), r = SX(left + MenuTileWidth, size);
				foreach (var run in Runs(top, bottom, y => { p.Get(x, y, out int R, out int G, out int B); return IsSlate(R, G, B); }, SY(4, size), SY(90, size)))
					tiles.Add(Rectangle.FromLTRB(l, run.Item1, r, run.Item2 + 1));
			}
			return tiles;
		}

		private static bool IsSlate(int r, int g, int b) =>
			r >= 55 && r <= 110 && g >= 65 && g <= 120 && b >= 85 && b <= 135 && b - r >= 10;

		/// <summary>
		/// The Character Archive tile's label. 1.9.0 (live scan 14 Dec 2026): its card picture reaches into the label,
		/// so bright bits of it can be read as letters in front ("beongs// Character Archive"). So the end of the read
		/// counts too. The "Character" and "Archive" tiles still don't match: neither ends in both words.
		/// </summary>
		internal static bool IsArchiveTileLabel(string read)
		{
			if (LooksLike(read, ArchiveLetters)) return true;
			string letters = Regex.Replace((read ?? "").ToLowerInvariant(), "[^a-z]", "");
			return letters.Length > ArchiveLetters.Length
				&& Navigation.EditDistance(letters.Substring(letters.Length - ArchiveLetters.Length), ArchiveLetters) <= 3;
		}

		internal static bool LooksLike(string text, string letters)
		{
			string read = Regex.Replace((text ?? "").ToLowerInvariant(), "[^a-z]", "");
			return read.Length > 0 && Navigation.EditDistance(read, letters) <= 3;
		}

		#endregion Opening

		#region Grid

		// Live scan 2 Dec 2026: the archive opens at the top of the list, so the walk starts there. Cards are
		// kept apart by their place in the list (row, column). How far each scroll went is found from the names
		// on the card strips (read without clicking): a card of the last screen is found again in its column,
		// lower down. Then it scrolls a page: every full row but the last, which stays on screen to find again.
		// (Pixel matching lost track on the 5th scroll of the live scan; names don't depend on what's lit up.)
		private static void WalkGrid(Game game, DateTime today, Result result)
		{
			Size size = CurrentSize(game);
			// Scrolls with the mouse in the gap between the first two columns, so no card is lit up by hovering.
			Point park = Scale(ScrollPoint, size);
			double pitch = RowPitch * size.Height / 1080.0;
			int gridHeight = SY(GridBottom, size) - SY(GridTop, size);

			var nameAndDate = Rectangle.Union(ArchiveReader.Scale(ArchiveReader.NameArea, size), ArchiveReader.Scale(ArchiveReader.DateArea, size));
			var done = new HashSet<Tuple<int, int>>();                     // (row, column) of cards handled
			var namesSeen = new HashSet<string>(StringComparer.Ordinal);  // characters read after a click
			List<StripName> last = null;                                   // the last screen's readable strips
			int? firstBottom = null;
			long scrolled = 0;                                             // px from the top of the list to the last screen
			double pxPerTick = 0;
			int lastTicks = 0, maxTicks = int.MaxValue, backSteps = 0, idlePages = 0;
			bool measure = false;

			Pixels screen = Settled(game);
			try
			{
				for (int pass = 0; pass < MaxPasses; pass++)
				{
					result.Passes = pass + 1;
					var bottoms = FullRowBottoms(screen);
					if (bottoms.Count == 0)
					{
						Logger.Warn("Obtain dates: no rows of cards found in the archive");
						SaveScreenshot(game, "archive-no-rows");
						return;
					}
					var cards = new List<StripName>();
					foreach (int bottom in bottoms)
						foreach (var card in RowCards(screen, bottom))
							if (card.Item2 != Card.Empty)
								cards.Add(new StripName { Bottom = bottom, Card = card.Item1, Kind = card.Item2, Column = Column(card.Item1, size), Name = CardName(screen, card.Item1) });

					if (last != null)
					{
						// A forward scroll moves the list up by 1 px to a screen at most; anything else is a wrong match
						// (two cards with the same cut-off name, "Kamisato ..", in one column).
						// After scrolling back, the list may be right where it was (0 px).
						double expected = measure && pxPerTick > 0 ? lastTicks * pxPerTick : 0;
						int? shift = last.Count == 0 ? null : ShiftFromNames(last, cards, backSteps > 0 ? 0 : 1, gridHeight, expected, pitch);
						// Scrolling back only tells an overshoot from a misread when this screen's names could be read;
						// with fewer than 3 the same scroll would look like an overshoot each time.
						bool readable = cards.Count(c => c.Name != null) >= 3;
						if (shift == null && last.Count > 0 && readable && backSteps < lastTicks + 2)
						{
							// None of the last screen's cards is on this one: the scroll went past rows not read yet, or
							// the names were misread. First undo the whole scroll (the game may scroll further per tick
							// when ticks come quickly, both ways), then back a tick at a time while the list still moves.
							int back = backSteps == 0 ? lastTicks : 1;
							screen = ScrollAndSettle(game, park, -back, screen, out bool movedBack);
							if (movedBack)
							{
								backSteps += back;
								measure = false;
								continue;
							}
						}
						if (shift == null)
						{
							// Nothing to check against (no readable names, or not found again): estimate from the ticks
							// sent, on the high side (a tick not measured yet counts as a row). Too high only numbers the
							// rows on screen past where they are, so cards are clicked again; too low would put new
							// cards on places already read, and skip them. After back-steps it can be negative.
							double perTick = pxPerTick > 0 ? pxPerTick : pitch;
							shift = (int)Math.Round(lastTicks * perTick * 1.25 - backSteps * perTick * 0.8);   // high both ways
							result.RowsSkipped++;
							Logger.Warn("Obtain dates: couldn't check a scroll against the cards read before; going on from an estimate ({0} px), so some cards may be clicked twice or missed", shift);
							SaveScreenshot(game, "archive-scroll-lost");
						}
						else if (backSteps > 0)
						{
							// An overshoot, confirmed by finding the cards again: fewer ticks from now on.
							// Undone whole: half as many; stepped back part way: the ticks that would have stayed in view.
							maxTicks = Math.Max(1, backSteps >= lastTicks ? lastTicks / 2 : lastTicks - backSteps);
							Logger.Debug("Obtain dates: scrolled past cards not read yet; back {0} ticks, at most {1} ticks a scroll from now on", backSteps, maxTicks);
						}
						else if (measure && lastTicks > 0)
							// The furthest a tick has gone: overestimating sends fewer ticks, which only costs time.
							pxPerTick = Math.Max(pxPerTick, shift.Value / (double)lastTicks);
						scrolled += shift.Value;
					}
					backSteps = 0;
					if (firstBottom == null) firstBottom = bottoms[0];

					int fresh = 0, clicked = 0, charactersBefore = namesSeen.Count, unmatchedBefore = result.Unmatched.Count;
					foreach (var card in cards)
					{
						int row = (int)Math.Round((scrolled + card.Bottom - firstBottom.Value) / pitch);
						if (!done.Add(Tuple.Create(row, card.Column))) continue;
						fresh++;
						if (card.Kind == Card.Grey) { result.Grey++; continue; }
						clicked++;
						string read = ReadCard(game, card.Card, nameAndDate, today, result, namesSeen);
						// Live scan 2 Dec: sorted Default (newest first), Amber, the first character everyone gets, is
						// always the last card; the walk ends with her. In the first row she means the list is sorted
						// the other way round, so the walk goes on.
						if (read == "Amber" && row > 0)
						{
							result.ReachedEnd = true;
							Logger.Info("Obtain dates: Amber read, the last character in the list; done after {0} scrolls", pass);
							return;
						}
					}
					Logger.Debug("Obtain dates: pass {0}, {1} full rows, {2} cards not seen before, {3} px down the list", pass + 1, bottoms.Count, fresh, scrolled);
					// A backstop for a walk that has lost its place (live scan 2 Dec: it went round the last pages
					// re-reading them): three pages in a row whose clicks only showed characters read before end
					// it. Pages without clicks (only grey cards: characters you don't have) don't count either way.
					bool learned = namesSeen.Count > charactersBefore || result.Unmatched.Count > unmatchedBefore;
					if (learned) idlePages = 0;
					else if (clicked > 0) idlePages++;
					if (idlePages >= 3)
					{
						Logger.Warn("Obtain dates: three pages in a row brought no new character; stopping here");
						SaveScreenshot(game, "archive-no-new");
						return;
					}
					last = cards.Where(c => c.Name != null).ToList();

					// A page: every full row but the last.
					double page = Math.Max(1, bottoms.Count - 1) * pitch;
					int ticks = pxPerTick <= 0 ? 2 : Math.Max(1, (int)(page / pxPerTick));
					ticks = Math.Min(ticks, maxTicks);
					screen = ScrollAndSettle(game, park, ticks, screen, out bool moved);
					measure = true;
					if (!moved)
					{
						// The end of the list, or a scroll the game missed: one more try. Its distance isn't measured,
						// as the first scroll may still have landed late.
						screen = ScrollAndSettle(game, park, 1, screen, out moved);
						if (!moved) { result.ReachedEnd = true; Logger.Info("Obtain dates: end of the list after {0} scrolls", pass); return; }
						ticks += 1;
						measure = false;
					}
					lastTicks = ticks;
				}
				Logger.Warn("Obtain dates: stopped after {0} scrolls without reaching the end of the list; characters further down weren't read", MaxPasses);
			}
			finally
			{
				screen.Dispose();
				if (result.RowsSkipped > 0) Logger.Warn("Obtain dates: {0} scrolls were estimated, not checked against the cards read before; some cards may have been clicked twice or missed", result.RowsSkipped);
			}
		}

		internal sealed class StripName
		{
			internal int Bottom, Column;
			internal Rectangle Card;
			internal Card Kind;
			internal string Name;   // null when the strip couldn't be read
		}

		/// <summary>
		/// How far the list moved up since <paramref name="before"/>, from cards found again in the same column
		/// (a name read a letter differently at another height still counts); the most common distance, so a
		/// name that appears twice in a column ("Kamisato ..") doesn't throw it off. Null if no card is found.
		/// </summary>
		internal static int? ShiftFromNames(List<StripName> before, List<StripName> after) =>
			ShiftFromNames(before, after, int.MinValue, int.MaxValue, 0, 0);

		/// <summary>
		/// As above, keeping only distances from <paramref name="min"/> to <paramref name="max"/>; and when only
		/// one card was found again, only within <paramref name="slack"/> of <paramref name="expected"/> (if known).
		/// </summary>
		internal static int? ShiftFromNames(List<StripName> before, List<StripName> after, int min, int max, double expected, double slack)
		{
			var shifts = new List<int>();
			foreach (var a in after)
			{
				if (a.Name == null) continue;
				foreach (var b in before)
					if (b.Column == a.Column && (b.Name == a.Name || (a.Name.Length >= 5 && Navigation.EditDistance(b.Name, a.Name) <= 1)))
						shifts.Add(b.Bottom - a.Bottom);
			}
			shifts.RemoveAll(d => d < min || d > max);
			if (shifts.Count == 0) return null;
			// Bottoms are found within a few px: group distances that close and take the biggest group's middle.
			// Equal groups (two cards with the same cut-off name): the one nearest the distance expected.
			var best = shifts.Select(s => shifts.Where(t => Math.Abs(t - s) <= 6).OrderBy(t => t).ToList())
				.OrderByDescending(g => g.Count).ThenBy(g => expected > 0 ? Math.Abs(g[g.Count / 2] - expected) : 0).First();
			if (best.Count == 1 && expected > 0 && Math.Abs(best[0] - expected) > slack) return null;
			return best[best.Count / 2];
		}

		private static int Column(Rectangle card, Size size)
		{
			int best = 0;
			for (int c = 1; c < CardLefts.Length; c++)
				if (Math.Abs(SX(CardLefts[c], size) - card.Left) < Math.Abs(SX(CardLefts[best], size) - card.Left)) best = c;
			return best;
		}

		// Scrolls with the mouse parked, and returns the settled screen. Compared with a fresh screen taken just
		// before (after the clicks, which light up the selected card), so only the scroll differs.
		private static Pixels ScrollAndSettle(Game game, Point park, int ticks, Pixels old, out bool moved)
		{
			old.Dispose();
			game.Move(park);
			Pixels before = Settled(game);
			game.Scroll(park, ticks);
			// The game can start a scroll late: wait up to a second for the list to start moving, then for it to stop.
			moved = false;
			long start = game.Now();
			while (!moved && game.Now() - start < ScrollStartMs)
			{
				game.Wait(100);
				using (var s = game.Capture())
				using (var now = new Pixels(s))
					moved = MeanDiff(before, now, 0) >= 3;
			}
			Pixels after = Settled(game);
			if (!moved) moved = MeanDiff(before, after, 0) >= 3;
			before.Dispose();
			return after;
		}

		/// <summary>
		/// The name printed on a card's strip, as lower-case letters, or null if too little was read. Read
		/// without clicking, to tell cards apart: on yours dark text on cream, on grey cards darker grey on grey.
		/// </summary>
		internal static string CardName(Pixels p, Rectangle card)
		{
			Size size = new Size(p.Width, p.Height);
			var strip = Rectangle.FromLTRB(card.Left + SX(6, size), card.Bottom - SY(25, size), card.Right - SX(6, size), card.Bottom - SY(2, size));
			strip.Intersect(new Rectangle(0, 0, p.Width, p.Height));
			if (strip.Width < 4 || strip.Height < 4) return null;
			var lums = new List<int>();
			for (int y = strip.Top; y < strip.Bottom; y++)
				for (int x = strip.Left; x < strip.Right; x++)
					lums.Add(p.Lum(x, y));
			lums.Sort();
			int background = lums[lums.Count * 3 / 4];   // most of the strip is background
			int cut = background * 72 / 100;
			string read;
			using (var text = Threshold(p, strip, (r, g, b) => (r + g * 2 + b) / 4 < cut))
			using (var big = new Bitmap(text, text.Width * 2, text.Height * 2))
				read = GenshinProcesor.AnalyzeText(big, Tesseract.PageSegMode.SingleLine);
			string letters = Regex.Replace((read ?? "").ToLowerInvariant(), "[^a-z]", "");
			return letters.Length >= 3 ? letters : null;
		}

		// Returns the character read (GOOD key), or null.
		private static string ReadCard(Game game, Rectangle card, Rectangle nameAndDate, DateTime today, Result result, HashSet<string> namesSeen)
		{
			bool gaveUp;
			using (var before = game.CaptureArea(nameAndDate))
			{
				var at = new Point(card.Left + card.Width / 2, card.Top + (int)(card.Height * 0.45));
				game.Click(at);
				ScreenSettle.WaitForChange(before, () => game.CaptureArea(nameAndDate), CardLimitMs, game.Wait, game.Now,
					out gaveUp, () => game.Click(at), out _);
			}
			result.Clicked++;

			ArchiveReader.Entry entry;
			using (var screen = game.Capture())
			{
				entry = ArchiveReader.Read(screen, today);
				// Shown in the window's Character panel (Advanced and Classic) as each card is read.
				string joined = entry.Status == ArchiveReader.Status.Obtained ? entry.Joined.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
					: entry.Status == ArchiveReader.Status.NotObtained ? "not yet obtained" : "unreadable";
				using (var shown = screen.Clone(Rectangle.Intersect(nameAndDate, new Rectangle(Point.Empty, screen.Size)), screen.PixelFormat))
					UserInterface.SetCharacter_Obtained(shown, entry.Character == "" ? entry.NameText.Trim() : entry.Character, joined);
			}

			string name = entry.Character;
			if (name == "")
			{
				string text = entry.NameText.Trim();
				if (text == "") text = "(nothing read)";
				if (!result.Unmatched.Contains(text)) result.Unmatched.Add(text);
				return null;
			}
			if (!namesSeen.Add(name))
			{
				// Still the character before: the card didn't respond (an already-selected card shows no change,
				// but that one is read the first time, so it never gets here).
				if (gaveUp)
				{
					result.NoResponse++;
					Logger.Warn("Obtain dates: the card at {0},{1} didn't respond to clicks; {2} was still showing", card.Left, card.Top, name);
				}
				return null;
			}
			if (Character.IsMannequin(name)) { result.Mannequins++; Logger.Info("Obtain dates: {0} skipped (mannequin)", name); return null; }

			switch (entry.Status)
			{
				case ArchiveReader.Status.Obtained:
					result.Dates[name] = entry.Joined;
					Logger.Info("Obtained: {0} {1:yyyy-MM-dd}", name, entry.Joined);
					break;
				case ArchiveReader.Status.NotObtained:
					result.NotObtained++;
					Logger.Debug("Obtain dates: {0} shows \"Not yet obtained\" though its card isn't grey", name);
					break;
				default:
					result.Unreadable++;
					if (!result.UnreadableNames.Contains(name, StringComparer.Ordinal))
						result.UnreadableNames.Add(name);
					break;
			}
			return name;
		}

		// Waits for the list to stop moving after a scroll, then returns it.
		private static Pixels Settled(Game game)
		{
			game.Wait(150);
			Pixels last;
			using (var s = game.Capture()) last = new Pixels(s);
			long start = game.Now();
			while (game.Now() - start < ScrollSettleMs)
			{
				game.Wait(100);
				Pixels next;
				using (var s = game.Capture()) next = new Pixels(s);
				bool still = MeanDiff(last, next, 0) < 3;
				last.Dispose();
				last = next;
				if (still) break;
			}
			return last;
		}

		/// <summary>
		/// Bottoms (in window pixels) of the rows of cards that are wholly on screen, top to bottom. Each card
		/// ends in a light name strip (cream, or grey for characters you don't have) across its width; rows
		/// are found from those strips and then placed every <see cref="RowPitch"/>, so a last row with only
		/// one or two cards is found too.
		/// </summary>
		internal static List<int> FullRowBottoms(Pixels p)
		{
			Size size = new Size(p.Width, p.Height);
			int top = SY(GridTop, size), bottom = SY(GridBottom, size);
			double pitch = RowPitch * size.Height / 1080.0;

			bool Strip(int y)
			{
				int columns = 0;
				foreach (int left in CardLefts)
				{
					int n = 0, light = 0;
					for (int x = SX(left + 8, size); x < SX(left + 126, size); x += 3)
					{
						p.Get(x, y, out int r, out int g, out int b);
						int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
						n++;
						if (max - min < 30 && max > 80) light++;
					}
					if (light > n * 3 / 4) columns++;
				}
				return columns >= 2;
			}

			// The name's letters break a strip into an upper and a lower part (~7 px apart at 1080p); a gap of
			// 10 keeps it whole, so its end is the card's bottom even under a light portrait that joins the upper
			// part (found 2 Dec: the row was put 16 px too high).
			var strips = Runs(top, bottom, Strip, SY(10, size), SY(15, size));
			var rows = new List<int>();
			if (strips.Count == 0) return rows;
			int b0 = strips[0].Item2;
			double phase = b0 + strips.Average(s => (s.Item2 - b0) - Math.Round((s.Item2 - b0) / pitch) * pitch);
			for (int k = -12; k <= 12; k++)
			{
				double b = phase + k * pitch;
				if (b - CardHeight * size.Height / 1080.0 >= top - SY(3, size) && b <= bottom + SY(2, size))
					rows.Add((int)Math.Round(b));
			}
			return rows;
		}

		/// <summary>The cards of the row ending at <paramref name="bottom"/>: where each is, and whether it's yours.</summary>
		internal static List<Tuple<Rectangle, Card>> RowCards(Pixels p, int bottom)
		{
			Size size = new Size(p.Width, p.Height);
			var cards = new List<Tuple<Rectangle, Card>>();
			int height = SY(CardHeight, size), width = SX(CardWidth, size);
			foreach (int left in CardLefts)
			{
				int l = SX(left, size);
				cards.Add(Tuple.Create(new Rectangle(l, bottom - height, width, height), Classify(p, l, bottom)));
			}
			return cards;
		}

		// The name strip at the card's bottom: cream for yours (brightness ~185-217), grey for one you don't
		// have (~96-105), the blue background where there's no card (saturation ~70).
		private static Card Classify(Pixels p, int left, int bottom)
		{
			Size size = new Size(p.Width, p.Height);
			long sat = 0, val = 0, n = 0;
			for (int y = bottom - SY(18, size); y < bottom - SY(2, size); y += 2)
				for (int x = left + SX(5, size); x < left + SX(128, size); x += 3)
				{
					p.Get(x, y, out int r, out int g, out int b);
					int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
					sat += max - min; val += max; n++;
				}
			if (n == 0) return Card.Empty;
			if (sat / n >= 30) return Card.Empty;
			return val / n >= 145 ? Card.Owned : Card.Grey;
		}

		/// <summary>
		/// How many pixels the list moved up between two screens (negative: down), 0 if it didn't, null if
		/// it can't be told. Compares the grid's brightness, shifted, and takes the best match.
		/// </summary>
		internal static int? ScrollShift(Pixels before, Pixels after)
		{
			Size size = new Size(before.Width, before.Height);
			if (after.Width != before.Width || after.Height != before.Height) return null;
			int top = SY(GridTop, size), bottom = SY(GridBottom, size), most = bottom - top - SY(100, size);
			// Every 3rd shift first, then every shift around the best of those.
			int best = 0;
			double bestDiff = double.MaxValue;
			for (int d = -most; d <= most; d += 3)
			{
				double diff = MeanDiff(before, after, d);
				if (diff < bestDiff) { bestDiff = diff; best = d; }
			}
			int coarse = best;
			for (int d = Math.Max(-most, coarse - 2); d <= Math.Min(most, coarse + 2); d++)
			{
				double diff = MeanDiff(before, after, d);
				if (diff < bestDiff) { bestDiff = diff; best = d; }
			}
			if (bestDiff >= 12) return null;   // a different screen (a popup, loading), not a scroll
			if (MeanDiff(before, after, 0) <= bestDiff) best = 0;   // standing still wins a tie
			return best;
		}

		// Mean brightness difference between after's grid row y and before's row y + d, where both are in the list.
		private static double MeanDiff(Pixels before, Pixels after, int d)
		{
			Size size = new Size(before.Width, before.Height);
			int top = SY(GridTop, size), bottom = SY(GridBottom, size);
			int x0 = SX(55, size), x1 = SX(775, size), stepX = Math.Max(1, SX(8, size));
			long sum = 0, n = 0;
			for (int y = Math.Max(top, top - d); y + d < bottom && y < bottom; y += 2)
				for (int x = x0; x < x1; x += stepX)
				{
					sum += Math.Abs(after.Lum(x, y) - before.Lum(x, y + d));
					n++;
				}
			return n == 0 ? double.MaxValue : sum / (double)n;
		}

		#endregion Grid

		#region Helpers

		internal static int SX(int x, Size size) => (int)Math.Round(x * size.Width / 1920.0);
		internal static int SY(int y, Size size) => (int)Math.Round(y * size.Height / 1080.0);
		private static Point Scale(Point p, Size size) => new Point(SX(p.X, size), SY(p.Y, size));
		private static Rectangle Scale(Rectangle r, Size size) => Rectangle.FromLTRB(SX(r.Left, size), SY(r.Top, size), SX(r.Right, size), SY(r.Bottom, size));

		// Runs of consecutive y where test is true, allowing gaps up to maxGap; only runs at least minLength long.
		private static List<Tuple<int, int>> Runs(int from, int to, Func<int, bool> test, int maxGap, int minLength)
		{
			var runs = new List<Tuple<int, int>>();
			int start = -1, last = -1;
			for (int y = from; y <= to; y++)
			{
				if (!test(y)) continue;
				if (start >= 0 && y - last > maxGap + 1)
				{
					if (last - start + 1 >= minLength) runs.Add(Tuple.Create(start, last));
					start = -1;
				}
				if (start < 0) start = y;
				last = y;
			}
			if (start >= 0 && last - start + 1 >= minLength) runs.Add(Tuple.Create(start, last));
			return runs;
		}

		// Black text on white for OCR: pixels that pass the test become black.
		private static Bitmap Threshold(Pixels p, Rectangle area, Func<int, int, int, bool> text)
		{
			area.Intersect(new Rectangle(0, 0, p.Width, p.Height));
			var result = new Bitmap(Math.Max(1, area.Width), Math.Max(1, area.Height), PixelFormat.Format24bppRgb);
			for (int y = 0; y < area.Height; y++)
				for (int x = 0; x < area.Width; x++)
				{
					p.Get(area.Left + x, area.Top + y, out int r, out int g, out int b);
					result.SetPixel(x, y, text(r, g, b) ? Color.Black : Color.White);
				}
			return result;
		}

		private static void SaveScreenshot(Game game, string name) => SaveScreenshotAs(game, "characters/" + name);

		// path: under logging, without .png ("currency/wish-not-open").
		internal static void SaveScreenshotAs(Game game, string path)
		{
			try
			{
				string file = Path.Combine("logging", path + ".png");
				Directory.CreateDirectory(Path.GetDirectoryName(file));
				using (var screen = game.Capture()) screen.Save(file);
			}
			catch (ThreadAbortException) { throw; }
			catch (Exception ex) { Logger.Warn(ex, "Could not save the {0} screenshot", path); }
		}

		#endregion Helpers
	}

	/// <summary>A copy of a bitmap's pixels for fast reading (GetPixel is far too slow for a whole screen).</summary>
	internal sealed class Pixels : IDisposable
	{
		internal readonly int Width, Height;
		private readonly byte[] data;
		private readonly int stride;

		internal Pixels(Bitmap bitmap)
		{
			Width = bitmap.Width;
			Height = bitmap.Height;
			var bits = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
			try
			{
				stride = Math.Abs(bits.Stride);
				data = new byte[stride * Height];
				Marshal.Copy(bits.Scan0, data, 0, data.Length);
			}
			finally { bitmap.UnlockBits(bits); }
		}

		internal void Get(int x, int y, out int r, out int g, out int b)
		{
			int i = y * stride + x * 3;
			b = data[i]; g = data[i + 1]; r = data[i + 2];
		}

		internal int Lum(int x, int y)
		{
			int i = y * stride + x * 3;
			return (data[i] + data[i + 1] * 2 + data[i + 2]) >> 2;
		}

		public void Dispose() { }
	}
}
