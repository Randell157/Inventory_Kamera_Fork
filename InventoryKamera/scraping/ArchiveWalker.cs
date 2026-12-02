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
		private static readonly Point GridMiddle = new Point(413, 530);
		// Paimon menu: 4 slate tiles a row, 143 px wide; the label is in the lower part of the tile.
		internal static readonly int[] MenuLefts = { 124, 280, 436, 592 };
		internal const int MenuTileWidth = 143, MenuTop = 330, MenuBottom = 1075;
		private static readonly Point MenuMiddle = new Point(430, 700);
		// The archive's title at the top left, gold on dark.
		internal static readonly Rectangle Header = Rectangle.FromLTRB(135, 25, 400, 72);

		private const string ArchiveLetters = "characterarchive";
		internal const int OpenLimitMs = 4000, CardLimitMs = 2500, ScrollSettleMs = 1500, MaxPasses = 300;

		internal enum Card { Owned, Grey, Empty }

		/// <summary>The game as the walk sees it; <see cref="Live"/> for the real one, a fake in tests.</summary>
		internal sealed class Game
		{
			internal Func<Bitmap> Capture;                 // the whole window
			internal Func<Rectangle, Bitmap> CaptureArea;  // part of it
			internal Action<Point> Click;
			internal Action<Point, int> Scroll;            // with the mouse at the point; ticks > 0 scroll down
			internal Action Escape;
			internal Action WaitUi;                        // after opening or closing a screen
			internal Action<int> Wait;
			internal Func<long> Now;                       // ms
		}

		internal sealed class Result
		{
			// GOOD key ("Vesna"; "Traveler" for every Traveler) → the date they joined.
			internal readonly Dictionary<string, DateTime> Dates = new Dictionary<string, DateTime>(StringComparer.Ordinal);
			internal readonly List<string> Unmatched = new List<string>();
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
				Scroll = (p, ticks) =>
				{
					Navigation.SetCursor(p);
					Navigation.Wait(50);
					Navigation.Scroll(ticks > 0 ? Navigation.Direction.DOWN : Navigation.Direction.UP, Math.Abs(ticks), 20);
				},
				Escape = () => Navigation.sim.Keyboard.KeyPress(Navigation.escapeKey),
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
				"{5} not yet obtained, {6} mannequins, {7} cards didn't respond, {8} rows skipped, {9} cards clicked",
				result.Dates.Count, result.Grey, result.Unmatched.Count,
				result.Unmatched.Count == 0 ? "" : " (" + string.Join(", ", result.Unmatched) + ")",
				result.Unreadable, result.NotObtained, result.Mannequins, result.NoResponse, result.RowsSkipped, result.Clicked);
			return result;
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
				return MenuTiles(p).Count >= 4 ? Place.Menu : Place.Other;
		}

		private static Place Where(Game game)
		{
			using (var screen = game.Capture()) return Where(screen);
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

		private static bool WaitUntil(Game game, int limitMs, Func<Bitmap, bool> test)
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
						if (LooksLike(read, ArchiveLetters)) return tile;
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

		internal static bool LooksLike(string text, string letters)
		{
			string read = Regex.Replace((text ?? "").ToLowerInvariant(), "[^a-z]", "");
			return read.Length > 0 && Navigation.EditDistance(read, letters) <= 3;
		}

		#endregion Opening

		#region Grid

		private static void WalkGrid(Game game, DateTime today, Result result)
		{
			Size size = CurrentSize(game);
			Point grid = Scale(GridMiddle, size);
			double pitch = RowPitch * size.Height / 1080.0;

			// To the top of the list.
			Pixels screen = Settled(game);
			for (int i = 0; i < 30; i++)
			{
				game.Scroll(grid, -15);
				Pixels after = Settled(game);
				bool moved = ScrollShift(screen, after) != 0;   // unknown (null) counts as moved
				screen.Dispose();
				screen = after;
				if (!moved) break;
			}

			var nameAndDate = Rectangle.Union(ArchiveReader.Scale(ArchiveReader.NameArea, size), ArchiveReader.Scale(ArchiveReader.DateArea, size));
			var done = new HashSet<int>();
			var namesSeen = new HashSet<string>(StringComparer.Ordinal);
			int? firstBottom = null;
			long scrolled = 0;
			double pxPerTick = 0;
			int backSteps = 0, lastTicks = 0, maxTicks = int.MaxValue;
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
					if (firstBottom == null) firstBottom = bottoms[0];
					int RowOf(int bottom) => (int)Math.Round((scrolled + bottom - firstBottom.Value) / pitch);

					// Scrolled too far (the game may scroll faster when ticks come quickly): go back a tick at a
					// time until the first row not read yet is on screen.
					int nextRow = done.Count == 0 ? 0 : done.Max() + 1;
					if (RowOf(bottoms[0]) > nextRow && backSteps < 20)
					{
						if (backSteps == 0)
						{
							// That scroll went further per tick than measured before (the game may speed up when
							// ticks come quickly): send fewer ticks from now on.
							maxTicks = Math.Max(1, lastTicks - 1);
							Logger.Debug("Obtain dates: scrolled past row {0}; scrolling back, then at most {1} ticks at a time", nextRow, maxTicks);
						}
						backSteps++;
						game.Scroll(grid, -1);
						Pixels back = Settled(game);
						int? moved = ScrollShift(screen, back);
						screen.Dispose();
						screen = back;
						if (moved == null) { Logger.Warn("Obtain dates: couldn't tell how far the list scrolled; stopping here"); return; }
						scrolled += moved.Value;
						continue;
					}
					backSteps = 0;

					int newRows = 0;
					foreach (int bottom in bottoms)
					{
						int row = RowOf(bottom);
						if (!done.Add(row)) continue;
						newRows++;
						foreach (var card in RowCards(screen, bottom))
						{
							if (card.Item2 == Card.Grey) { result.Grey++; continue; }
							if (card.Item2 == Card.Empty) continue;
							ReadCard(game, card.Item1, nameAndDate, today, result, namesSeen);
						}
					}
					Logger.Debug("Obtain dates: pass {0}, {1} full rows on screen, {2} new", pass + 1, bottoms.Count, newRows);

					// Aim two rows short of the rows on screen, so the last ones read stay in view even if a
					// scroll goes further than the last one did.
					int ticks = pxPerTick <= 0 ? 1 : Math.Max(1, (int)(Math.Max(1, bottoms.Count - 2) * pitch / pxPerTick));
					// One tick more than last time at most: a fast scroll then still stays within a screen, where
					// its distance can be measured.
					ticks = Math.Min(ticks, Math.Min(maxTicks, lastTicks + 1));
					lastTicks = ticks;
					game.Scroll(grid, ticks);
					Pixels next = Settled(game);
					int? shift = ScrollShift(screen, next);
					screen.Dispose();
					screen = next;
					if (shift == 0) { result.ReachedEnd = true; Logger.Debug("Obtain dates: end of the list"); return; }
					if (shift == null)
					{
						Logger.Warn("Obtain dates: couldn't tell how far the list scrolled; stopping here");
						SaveScreenshot(game, "archive-scroll-unknown");
						return;
					}
					// The furthest a tick has gone: overestimating sends fewer ticks, which only costs time.
					if (shift > 0) pxPerTick = Math.Max(pxPerTick, shift.Value / (double)ticks);
					scrolled += shift.Value;
				}
			}
			finally
			{
				screen.Dispose();
				if (!result.ReachedEnd && result.Passes >= MaxPasses)
					Logger.Warn("Obtain dates: stopped after {0} scrolls without reaching the end of the list; characters further down weren't read", MaxPasses);
				if (done.Count > 0)
				{
					result.RowsSkipped = done.Max() + 1 - done.Count;
					if (result.RowsSkipped > 0) Logger.Warn("Obtain dates: {0} rows of cards were never on screen whole and weren't read", result.RowsSkipped);
				}
			}
		}

		private static void ReadCard(Game game, Rectangle card, Rectangle nameAndDate, DateTime today, Result result, HashSet<string> namesSeen)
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
			using (var screen = game.Capture()) entry = ArchiveReader.Read(screen, today);

			string name = entry.Character;
			if (name == "")
			{
				string text = entry.NameText.Trim();
				if (text == "") text = "(nothing read)";
				if (!result.Unmatched.Contains(text)) result.Unmatched.Add(text);
				return;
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
				return;
			}
			if (Character.IsMannequin(name)) { result.Mannequins++; Logger.Info("Obtain dates: {0} skipped (mannequin)", name); return; }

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
					break;
			}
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

			var strips = Runs(top, bottom, Strip, SY(6, size), SY(15, size));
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

		private static void SaveScreenshot(Game game, string name)
		{
			try
			{
				Directory.CreateDirectory("./logging/characters");
				using (var screen = game.Capture()) screen.Save($"./logging/characters/{name}.png");
			}
			catch (Exception ex) { Logger.Warn(ex, "Could not save the {0} screenshot", name); }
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
