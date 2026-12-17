using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace InventoryKamera
{
	// 1.9.0 step 4: reads the Wish screen (F3). Top right: Primogems and the shown banner's Fate (Intertwined on
	// event banners, Acquaint on the Standard banner). Bottom left: Masterless Starglitter and Stardust. The card's
	// top-left label says which banner is shown ("Standard Wish", "Character Event Wish", ...).
	// Offline logic only; the scan pass that opens the screen is step 5.
	internal static class WishReader
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		// Measured on 1920x1080 screenshots (16:9), like ArchiveReader; other aspect ratios aren't checked.
		// 1.9.5: the two counters at the top right ([icon] number [+]) are pinned to the right and shrink with
		// fewer digits. Fixed areas measured at 19789 primogems and 25 fates read 136 as "4136" (the star icon slid
		// into the area) and 0 fates as "+0" (live scan 16 Dec 2026). So the strip holding both counters is read
		// whole: the "+" buttons are found (30 px circles, y 33-62), and each number is the run of digit-shaped text
		// (y 38-56) just left of its button (25-31 px before it). Icons are 18-20 px at y 33-50, so never digit-shaped.
		internal static readonly RectangleF TopStrip = new RectangleF(1360 / 1920f, 30 / 1080f, 430 / 1920f, 36 / 1080f);
		// Starglitter and Stardust share one line; Stardust's icon moves right as Starglitter gets more digits,
		// so the line is read whole (to x 560, room for 4 digits each) and split at the gap the Stardust icon leaves.
		internal static readonly RectangleF BottomLine = new RectangleF(100 / 1920f, 950 / 1080f, 460 / 1920f, 38 / 1080f);
		// Only the label's left part: the card's cream background starts right after "Standard Wish".
		internal static readonly RectangleF LabelArea = new RectangleF(312 / 1920f, 218 / 1080f, 192 / 1920f, 30 / 1080f);

		internal enum Banner { Unknown, Event, Standard }

		internal struct Counts
		{
			internal Banner Banner;
			internal int? Primogems, Fates, Starglitter, Stardust;   // null = not read (misread or missing)
			internal string LabelText, PrimogemText, FateText, BottomText;   // as read, for the log
		}

		internal static Rectangle Scale(RectangleF area, Size screen) => ArchiveReader.Scale(area, screen);

		// The digits are white; the pills behind the top numbers are dark and the sky behind the bottom ones is a
		// light blue, so keep only near-white pixels, as black on white.
		internal static bool IsText(Color c)
		{
			int min = Math.Min(c.R, Math.Min(c.G, c.B)), max = Math.Max(c.R, Math.Max(c.G, c.B));
			return min >= 200 && max - min <= 45;
		}

		internal static Bitmap TextOnly(Bitmap screen, Rectangle area, Func<Color, bool> isText)
		{
			var result = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
			for (int y = 0; y < area.Height; y++)
				for (int x = 0; x < area.Width; x++)
					result.SetPixel(x, y, isText(screen.GetPixel(area.Left + x, area.Top + y)) ? Color.Black : Color.White);
			return result;
		}

		// A count is digits only (no separators: 19789). Anything else is a misread and isn't used.
		// Primogems can run to 7 digits; Fates, Starglitter and Stardust stay far below 5.
		internal const int PrimogemDigits = 7, OtherDigits = 5;
		private static readonly Regex Digits = new Regex(@"^[0-9]+$");

		internal static bool TryParseCount(string text, out int count, out string problem) =>
			TryParseCount(text, PrimogemDigits, out count, out problem);

		internal static bool TryParseCount(string text, int maxDigits, out int count, out string problem)
		{
			count = 0;
			problem = null;
			string t = Regex.Replace(text ?? "", @"\s+", "");
			if (t.Length == 0) { problem = "nothing read"; return false; }
			if (t == Regex.Replace(CutOff, @"\s+", "")) { problem = "cut off at the area's edge"; return false; }
			if (t == Regex.Replace(NotFound, @"\s+", "")) { problem = "no number found next to its + button"; return false; }
			if (t.Contains(Disagree)) { problem = "the two reads disagree"; return false; }
			if (!Digits.IsMatch(t)) { problem = "not only digits"; return false; }
			if (t.Length > maxDigits) { problem = $"more than {maxDigits} digits"; return false; }
			if (t.Length > 1 && t[0] == '0') { problem = "leading zero"; return false; }
			count = int.Parse(t, CultureInfo.InvariantCulture);
			return true;
		}

		internal static Banner ParseBanner(string label)
		{
			string letters = Regex.Replace(label ?? "", @"[^a-z]", "", RegexOptions.IgnoreCase).ToLowerInvariant();
			if (letters.Contains("standard")) return Banner.Standard;
			// "Character Event Wish", "Weapon Event Wish", "Chronicled Wish": only the label's left part is read.
			if (letters.Contains("event") || letters.Contains("character") || letters.Contains("weapon") || letters.Contains("chronicled"))
				return Banner.Event;
			return Banner.Unknown;
		}

		// Columns that hold text pixels, grouped into runs; gaps up to maxGap columns stay inside one run
		// (the space between two digits). Returns (start, end) pairs, end exclusive.
		internal static List<(int Start, int End)> TextRuns(Bitmap mask, int maxGap, int minHeight)
		{
			var runs = new List<(int, int)>();
			int start = -1, lastText = -1;
			for (int x = 0; x < mask.Width; x++)
			{
				int top = -1, bottom = -1;
				for (int y = 0; y < mask.Height; y++)
					if (mask.GetPixel(x, y).R == 0) { if (top < 0) top = y; bottom = y; }
				bool text = top >= 0;
				if (!text) continue;
				if (start >= 0 && x - lastText - 1 > maxGap) { runs.Add((start, lastText + 1)); start = -1; }
				if (start < 0) start = x;
				lastText = x;
			}
			if (start >= 0) runs.Add((start, lastText + 1));
			return runs.Where(r => RunHeight(mask, r.Item1, r.Item2) >= minHeight).ToList();
		}

		private static int RunHeight(Bitmap mask, int start, int end)
		{
			int top = int.MaxValue, bottom = -1;
			for (int x = start; x < end; x++)
				for (int y = 0; y < mask.Height; y++)
					if (mask.GetPixel(x, y).R == 0) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
			return bottom < 0 ? 0 : bottom - top + 1;
		}

		// Markers TryParseCount turns into a reason. None can be part of a count.
		internal const string CutOff = "[cut off]", Disagree = "≠", NotFound = "[not found]";

		// Text in the crop's last columns means the number may go on past the area: "2580" cut to "258"
		// would still look like a count, so it isn't read at all. The margin is wider than the ~3 px gap between
		// two digits at 1080p, so a cut that falls in a gap is caught too.
		internal static int EdgeMargin(int screenHeight) => (int)Math.Ceiling(6 * screenHeight / 1080.0);

		internal static bool TouchesRightEdge(Bitmap mask, int margin)
		{
			for (int x = Math.Max(0, mask.Width - margin); x < mask.Width; x++)
				for (int y = 0; y < mask.Height; y++)
					if (mask.GetPixel(x, y).R == 0) return true;
			return false;
		}

		// Read twice: digits only, and with no character list. A digits-only read can only give digits, so a
		// misread there (a glint read as "1") would look like a count; the free read shows it as a letter or a
		// different digit, and the two then disagree.
		// edgeMargin 0: no edge check (a run cut out of the bottom line ends on text by definition; the line's
		// own edge was checked before).
		internal static string ReadNumber(Bitmap mask, int edgeMargin)
		{
			if (edgeMargin > 0 && TouchesRightEdge(mask, edgeMargin)) return CutOff;
			// A margin helps Tesseract with text that starts at the crop's left edge.
			using (var padded = new Bitmap(mask.Width + 20, mask.Height + 20, PixelFormat.Format24bppRgb))
			{
				using (var g = Graphics.FromImage(padded))
				{
					g.Clear(Color.White);
					g.DrawImageUnscaled(mask, 10, 10);
				}
				string digits = Regex.Replace(GenshinProcesor.AnalyzeText(padded, Tesseract.PageSegMode.SingleLine, numbersOnly: true), @"\s+", "");
				string free = Regex.Replace(GenshinProcesor.AnalyzeText(padded, Tesseract.PageSegMode.SingleLine), @"\s+", "");
				return SameReading(digits, free) ? digits : digits + Disagree + free;
			}
		}

		// Without a character list Tesseract may read 0 as O, 1 as l or I, 5 as S, 8 as B. Those count as the
		// same digit; anything else ("+", another letter, another digit) makes the reads disagree.
		internal static bool SameReading(string digits, string free)
		{
			if (digits.Length != free.Length) return false;
			for (int i = 0; i < digits.Length; i++)
			{
				char f = free[i];
				char asDigit = f == 'O' || f == 'o' ? '0' : f == 'l' || f == 'I' || f == '|' ? '1' : f == 'S' ? '5' : f == 'B' ? '8' : f;
				if (asDigit != digits[i]) return false;
			}
			return true;
		}

		/// <summary>A run of text columns in the top strip, with the rows its pixels reach (strip coordinates).</summary>
		internal struct Run
		{
			internal int Start, End, Top, Bottom;   // End exclusive, Bottom inclusive
			internal Run(int start, int end, int top, int bottom) { Start = start; End = end; Top = top; Bottom = bottom; }
			internal int Width => End - Start;
			internal int Height => Bottom - Top + 1;
			public override string ToString() => $"{Start}-{End} y{Top}-{Bottom}";
		}

		// In strip coordinates at 1080p (the strip starts at y 30): digits y 8-26, "+" buttons y 3-32.
		private const int DigitTop = 8, DigitBottom = 26;

		internal static bool IsPlusButton(Run r, double s) =>
			r.Height >= 24 * s && r.Width >= 24 * s && r.Width <= 38 * s;

		internal static bool IsDigitShaped(Run r, double s) =>
			Math.Abs(r.Top - DigitTop * s) <= 3 * s && Math.Abs(r.Bottom - DigitBottom * s) <= 3 * s;

		/// <summary>
		/// The two numbers of the top strip, primogems first: for each of the two "+" buttons, the digit-shaped
		/// runs just left of it (25-31 px before it at 1080p; allowed 15-40). Digits further apart than a normal
		/// gap are joined, so a wide "1" can't cut a number short. Returns (start, end) per number, or a marker
		/// (<see cref="NotFound"/>, <see cref="CutOff"/>) as its reason. Separated for testing.
		/// </summary>
		internal static (int Start, int End, string Problem)[] PickTopNumbers(IList<Run> runs, double s)
		{
			var pluses = runs.Where(r => IsPlusButton(r, s)).ToList();
			if (pluses.Count != 2)
				return new[] { (0, 0, NotFound), (0, 0, NotFound) };
			return pluses.Select(plus =>
			{
				int i = runs.ToList().FindLastIndex(r => r.End <= plus.Start);
				if (i < 0 || !IsDigitShaped(runs[i], s)) return (0, 0, NotFound);
				int gap = plus.Start - runs[i].End;
				if (gap < 15 * s || gap > 40 * s) return (0, 0, NotFound);
				int start = runs[i].Start, end = runs[i].End;
				for (int j = i - 1; j >= 0 && IsDigitShaped(runs[j], s) && start - runs[j].End <= 12 * s; j--)
					start = runs[j].Start;
				// Digits from the strip's left edge may go on past it: a number that long isn't read short.
				// The margin matches the join above: a cut in a gap of up to 12 px could hide digits further left.
				if (start <= 12 * s) return (0, 0, CutOff);
				return (start, end, (string)null);
			}).ToArray();
		}

		/// <summary>Primogems and the shown banner's Fates, as read (or a marker saying why not).</summary>
		internal static (string Primogems, string Fates) ReadTopNumbers(Bitmap screen)
		{
			var area = Scale(TopStrip, screen.Size);
			double s = screen.Height / 1080.0;
			using (var mask = TextOnly(screen, area, IsText))
			{
				var runs = TextRuns(mask, maxGap: (int)Math.Ceiling(7 * s), minHeight: (int)Math.Round(10 * s))
					.Select(r => RunWithRows(mask, r.Start, r.End)).ToList();
				var picked = PickTopNumbers(runs, s);
				if (picked.Any(p => p.Problem != null))
					Logger.Debug("Wish screen: top strip runs {0}", string.Join(" ", runs));
				string Read((int Start, int End, string Problem) p)
				{
					if (p.Problem != null) return p.Problem;
					using (var part = mask.Clone(new Rectangle(p.Start, 0, p.End - p.Start, mask.Height), mask.PixelFormat))
						return ReadNumber(part, edgeMargin: 0);
				}
				return (Read(picked[0]), Read(picked[1]));
			}
		}

		private static Run RunWithRows(Bitmap mask, int start, int end)
		{
			int top = int.MaxValue, bottom = -1;
			for (int x = start; x < end; x++)
				for (int y = 0; y < mask.Height; y++)
					if (mask.GetPixel(x, y).R == 0) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
			return new Run(start, end, top, bottom);
		}

		// Starglitter and Stardust: the two digit groups on the bottom line, left to right.
		internal static string[] ReadBottomLine(Bitmap screen)
		{
			var area = Scale(BottomLine, screen.Size);
			using (var mask = TextOnly(screen, area, IsText))
			{
				double s = screen.Height / 1080.0;
				var runs = TextRuns(mask, maxGap: (int)Math.Ceiling(8 * s), minHeight: (int)Math.Round(14 * s));
				var parts = new List<string>();
				foreach (var r in runs)
				{
					if (IsIcon(screen, area, r.Start, r.End)) continue;
					if (r.End > mask.Width - EdgeMargin(screen.Height)) { parts.Add(CutOff); continue; }   // may run on past the line's end
					using (var part = mask.Clone(new Rectangle(r.Start, 0, r.End - r.Start, mask.Height), mask.PixelFormat))
						parts.Add(ReadNumber(part, edgeMargin: 0));
				}
				return parts.ToArray();
			}
		}

		// The Stardust icon's white rim is kept by the text filter, but the icon also holds deep blue and dark
		// pixels. Measured on the 13 Dec shots: icon saturation 146-150, digits and sky 82 at most.
		internal const int IconSaturation = 115;

		internal static bool IsIcon(Bitmap screen, Rectangle area, int start, int end)
		{
			for (int x = area.Left + start; x < area.Left + end; x++)
				for (int y = area.Top; y < area.Bottom; y++)
				{
					Color c = screen.GetPixel(x, y);
					int min = Math.Min(c.R, Math.Min(c.G, c.B)), max = Math.Max(c.R, Math.Max(c.G, c.B));
					if (max - min > IconSaturation) return true;
				}
			return false;
		}

		// The areas are measured on 16:9; on any other shape they'd land on the wrong spots and could still
		// find digits there, so nothing is read.
		internal static bool IsSixteenByNine(Size screen) =>
			screen.Height > 0 && Math.Abs(screen.Width / (double)screen.Height - 16 / 9.0) < 0.01;

		// White label text over the orange or purple tag: the archive's bright, unsaturated filter.
		// Labels in other game languages, or the Beginners' Wish, give Unknown: then no Fates are used.
		internal static string ReadLabel(Bitmap screen)
		{
			using (var mask = TextOnly(screen, Scale(LabelArea, screen.Size), ArchiveReader.IsBrightText))
				return GenshinProcesor.AnalyzeText(mask).Trim();
		}

		/// <summary>Which banner is showing; Unknown when it isn't the Wish screen (or not 16:9).</summary>
		internal static Banner ReadBanner(Bitmap screen) =>
			IsSixteenByNine(screen.Size) ? ParseBanner(ReadLabel(screen)) : Banner.Unknown;

		/// <param name="known">The banner already recognised on this screen (the Wish pass checks it first), so a
		/// label misread on this capture can't drop the Fate number. Unknown: read the label here.</param>
		internal static Counts Read(Bitmap screen, Banner known = Banner.Unknown)
		{
			if (!IsSixteenByNine(screen.Size))
			{
				Logger.Warn("Wish screen: {0}x{1} isn't 16:9; counts not read", screen.Width, screen.Height);
				return new Counts();
			}
			string label = known == Banner.Unknown ? ReadLabel(screen) : "(" + known + ", recognised before)";
			var top = ReadTopNumbers(screen);
			var counts = new Counts
			{
				LabelText = label,
				Banner = known != Banner.Unknown ? known : ParseBanner(label),
				PrimogemText = top.Primogems,
				FateText = top.Fates,
			};
			string[] bottom = ReadBottomLine(screen);
			counts.BottomText = string.Join(" | ", bottom);

			counts.Primogems = Use("Primogems", counts.PrimogemText, PrimogemDigits);
			// Which Fate the number counts depends on the banner, so with no banner it isn't used at all.
			if (counts.Banner != Banner.Unknown)
				counts.Fates = Use(counts.Banner == Banner.Standard ? "Acquaint Fates" : "Intertwined Fates", counts.FateText, OtherDigits);
			if (bottom.Length == 2)
			{
				counts.Starglitter = Use("Masterless Starglitter", bottom[0], OtherDigits);
				counts.Stardust = Use("Masterless Stardust", bottom[1], OtherDigits);
			}
			else Logger.Warn("Wish screen: Starglitter and Stardust not used (expected 2 numbers, read {0}: \"{1}\")", bottom.Length, counts.BottomText);
			if (counts.Banner == Banner.Unknown) Logger.Warn("Wish screen: banner label \"{0}\" not recognised; Fates \"{1}\" not used", label, counts.FateText);

			Logger.Debug("Wish screen: label \"{0}\" → {1}; primogems \"{2}\", fates \"{3}\", bottom \"{4}\"",
				label, counts.Banner, counts.PrimogemText, counts.FateText, counts.BottomText);
			return counts;
		}

		private static int? Use(string what, string text, int maxDigits)
		{
			if (TryParseCount(text, maxDigits, out int count, out string problem)) return count;
			Logger.Warn("Wish screen: {0} not used (\"{1}\": {2})", what, text, problem);
			return null;
		}
	}
}
