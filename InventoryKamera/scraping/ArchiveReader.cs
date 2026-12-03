using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace InventoryKamera
{
	// 1.8.0 step 2: reads the Character Archive (Paimon menu → Character Archive). The selected character's
	// name is shown large at the bottom right, and under it "Joined party on M/D/YYYY", or "Not yet obtained"
	// for a character you don't have. Offline logic only; walking the grid is step 3.
	internal static class ArchiveReader
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		// Measured on 1920x1080 screenshots (16:9). Not yet checked on 16:10 or ultrawide screens, or below
		// 1920x1080 (at 1280x720 the date text is ~15 px tall); step 3's live check covers the user's 16:9.
		// Both lines are right-aligned and end near x 1872. The date line
		// starts at x ~1588 ("Not yet obtained" at ~1692), so its area starts right of where a character
		// model's feet can reach (~1420); the name area is wider for long names.
		internal static readonly RectangleF NameArea = new RectangleF(1300 / 1920f, 866 / 1080f, 590 / 1920f, 70 / 1080f);
		internal static readonly RectangleF DateArea = new RectangleF(1480 / 1920f, 934 / 1080f, 410 / 1920f, 44 / 1080f);

		// The game's first release; an earlier date (or one after today) is a misread.
		internal static readonly DateTime FirstPossible = new DateTime(2020, 9, 1);

		internal enum Status { Obtained, NotObtained, Unreadable }

		internal struct Entry
		{
			internal string Character;   // GOOD key, or "" when the name didn't match
			internal Status Status;
			internal DateTime Joined;     // only for Obtained
			internal string NameText, DateText;   // as read, for the log
		}

		internal static Rectangle Scale(RectangleF area, Size screen) =>
			Rectangle.FromLTRB(
				(int)Math.Round(area.Left * screen.Width), (int)Math.Round(area.Top * screen.Height),
				(int)Math.Round(area.Right * screen.Width), (int)Math.Round(area.Bottom * screen.Height));

		// The text is near-white over a starry background: keep only bright, unsaturated pixels, as black on white.
		internal static Bitmap TextOnly(Bitmap screen, Rectangle area)
		{
			var result = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
			for (int y = 0; y < area.Height; y++)
				for (int x = 0; x < area.Width; x++)
				{
					Color c = screen.GetPixel(area.Left + x, area.Top + y);
					int min = Math.Min(c.R, Math.Min(c.G, c.B)), max = Math.Max(c.R, Math.Max(c.G, c.B));
					bool text = min >= 165 && max - min <= 70;
					result.SetPixel(x, y, text ? Color.Black : Color.White);
				}
			return result;
		}

		internal static string ReadLine(Bitmap screen, RectangleF area)
		{
			using (var text = TextOnly(screen, Scale(area, screen.Size)))
				return GenshinProcesor.AnalyzeText(text).Trim();
		}

		// Slashes can be misread as l, I, | or \. No digit may touch the date, so a stray digit
		// ("1/5/20251", "112/1/2026") makes it unreadable rather than a different date.
		private static readonly Regex JoinedDate = new Regex(@"(?<!\d)(\d{1,2})\s*[/lI|\\]\s*(\d{1,2})\s*[/lI|\\]\s*(\d{4})(?!\d)");

		// "Joined party on 9/29/2026" → 2026-09-29. False for anything that isn't a real date in range.
		internal static bool TryParseJoined(string text, DateTime today, out DateTime date) =>
			TryParseJoined(text, today, out date, out _);

		internal static bool TryParseJoined(string text, DateTime today, out DateTime date, out string problem)
		{
			date = default(DateTime);
			problem = null;
			if (string.IsNullOrWhiteSpace(text)) { problem = "nothing read"; return false; }
			var m = JoinedDate.Match(text);
			if (!m.Success) { problem = "no M/D/YYYY date"; return false; }
			int month = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
			int day = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
			int year = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
			if (year < FirstPossible.Year || year > today.Year + 1) { problem = $"year {year} out of range"; return false; }
			if (month < 1 || month > 12) { problem = $"month {month}"; return false; }
			if (day < 1 || day > DateTime.DaysInMonth(year, month)) { problem = $"day {day} in month {month}"; return false; }
			var read = new DateTime(year, month, day);
			if (read < FirstPossible) { problem = "before the game came out"; return false; }
			if (read > today.Date.AddDays(1)) { problem = "in the future"; return false; }   // +1: the game's day can be ahead of yours
			date = read;
			return true;
		}

		internal static bool IsNotObtained(string text)
		{
			string letters = Regex.Replace(text ?? "", @"[^a-z]", "", RegexOptions.IgnoreCase).ToLowerInvariant();
			return letters.Contains("notyet") || letters.EndsWith("obtained");
		}

		// A short scrap of text (a sparkle, a cut-off read) mustn't pick some character that merely contains it:
		// names under 5 letters (Ifa, Lisa, Xiao) must match a character exactly.
		internal static string MatchName(string letters)
		{
			if (string.IsNullOrEmpty(letters) || letters.Length < 3) return "";
			string match = GenshinProcesor.FindClosestCharacterName(letters) ?? "";
			if (letters.Length < 5 && !string.Equals(match, letters, StringComparison.OrdinalIgnoreCase)) return "";
			return match;
		}

		// The character model can reach into the name area, and its edge is read as a stray letter or two in
		// front of the name ("J Amber", "| Amber"). Try the whole line, then without such leading scraps.
		internal static string MatchNameLine(string line)
		{
			var words = Regex.Split(line ?? "", "[^A-Za-z]+").Where(w => w.Length > 0).ToList();
			for (int skip = 0; skip < words.Count; skip++)
			{
				string match = MatchName(string.Concat(words.Skip(skip)).ToLowerInvariant());
				if (match != "") return match;
				if (words[skip].Length > 2) break;
			}
			// A three-letter scrap ("ver Prune", live scan 2 Dec): dropped only when an exact name follows, so a
			// word of a two-word name is never dropped for a near match, and a whole name in front ("Jean") stays.
			if (words.Count > 1 && words[0].Length <= 3)
			{
				string rest = string.Concat(words.Skip(1)).ToLowerInvariant();
				string match = MatchName(rest);
				if (match != "" && string.Equals(match, rest, StringComparison.OrdinalIgnoreCase)) return match;
			}
			return "";
		}

		internal static Entry Read(Bitmap screen, DateTime today)
		{
			var entry = new Entry { NameText = ReadLine(screen, NameArea), DateText = ReadLine(screen, DateArea) };
			entry.Character = MatchNameLine(entry.NameText);
			if (entry.Character == "") Logger.Warn("Archive: name \"{0}\" matched no character", entry.NameText);

			if (TryParseJoined(entry.DateText, today, out DateTime joined, out string problem)) { entry.Status = Status.Obtained; entry.Joined = joined; }
			else if (IsNotObtained(entry.DateText)) entry.Status = Status.NotObtained;
			else
			{
				entry.Status = Status.Unreadable;
				Logger.Warn("Archive: date for {0} not used (\"{1}\": {2})", entry.Character == "" ? entry.NameText : entry.Character, entry.DateText, problem);
			}

			Logger.Debug("Archive: \"{0}\" → {1}; \"{2}\" → {3}", entry.NameText, entry.Character, entry.DateText,
				entry.Status == Status.Obtained ? entry.Joined.ToString("yyyy-MM-dd") : entry.Status.ToString());
			return entry;
		}
	}
}
