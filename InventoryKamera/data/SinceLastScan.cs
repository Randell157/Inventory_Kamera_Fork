using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace InventoryKamera
{
	// 1.9.0 (mockup "currency-popup", 4A): the scan-complete window's "Since 3 Dec, 19:33: +3 weapons, −4 artifacts"
	// lines. Each new file is compared with the newest earlier file of its kind in the same folder, found by the
	// date in its name. Nothing is written: the earlier exports are the record.
	internal static class SinceLastScan
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		internal const string Good = "GOOD", Currency = "currency";

		// One "since" line: when the earlier file was written, and what changed, in order. Up is true for a rise.
		internal sealed class Line
		{
			internal DateTime When;
			internal readonly List<(string Text, bool Up)> Changes = new List<(string, bool)>();
			// Sections or counts both files have that didn't change ("characters and materials: no change").
			internal readonly List<string> Same = new List<string>();
			// The change in pulls, shown after the currency changes in brackets ("(+12 pulls)").
			internal int? Pulls;

			internal string Heading(DateTime now) =>
				"Since " + When.ToString(When.Year == now.Year ? "d MMM, HH:mm" : "d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

			// The whole line as plain text (the log, the tests); the window colours each change.
			internal string Text => string.Join("", Parts().Select(p => p.Text));

			// The line in pieces: each change (rises and falls coloured), then the pulls and what didn't change.
			internal IEnumerable<(string Text, bool? Up)> Parts()
			{
				if (Changes.Count == 0 && (Pulls ?? 0) == 0)
				{
					yield return ("No change", null);
					yield break;
				}
				for (int i = 0; i < Changes.Count; i++)
					yield return ((i > 0 ? ", " : "") + Changes[i].Text, Changes[i].Up);
				if (Pulls is int pulls && pulls != 0)
					yield return ((Changes.Count > 0 ? " " : "") + "(" + Signed(pulls, "pull", "pulls") + ")", pulls > 0);
				if (Same.Count > 0)
					yield return ("; " + JoinAnd(Same) + ": no change", null);
			}
		}

		// "genshinData_GOOD_2026_12_03_19_33.json" → 3 Dec 2026, 19:33. Null for any other name. The names are
		// written in the current culture's calendar; new and earlier files are compared the same way, so the order holds.
		internal static DateTime? NameDate(string fileName, string kind)
		{
			var m = Regex.Match(Path.GetFileName(fileName ?? ""), $@"^genshinData_{Regex.Escape(kind)}_(\d{{4}})_(\d{{2}})_(\d{{2}})_(\d{{2}})_(\d{{2}})\.json$", RegexOptions.IgnoreCase);
			if (!m.Success) return null;
			int Part(int i) => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
			try { return new DateTime(Part(1), Part(2), Part(3), Part(4), Part(5), 0); }
			catch (ArgumentOutOfRangeException) { return null; }
		}

		// The newest file of that kind written before the new one (by the dates in their names). Null if none.
		internal static string Earlier(IEnumerable<string> files, string kind, string newFile)
		{
			var before = NameDate(newFile, kind);
			if (before == null) return null;
			return files
				.Select(f => (File: f, When: NameDate(f, kind)))
				.Where(f => f.When < before)
				.OrderByDescending(f => f.When)
				.Select(f => f.File)
				.FirstOrDefault();
		}

		// Which sections of the new export were read whole (weapons always are: their filters only change what's kept).
		internal struct Whole
		{
			internal bool Characters, Artifacts, Materials;

			internal static Whole Of(bool characters, int characterCount, bool artifacts, int artifactPages, bool materials, bool devItems) =>
				new Whole { Characters = characters && characterCount == 0, Artifacts = artifacts && artifactPages == 0, Materials = materials && devItems };

			internal static Whole Of(ScanSettings s) =>
				Of(s.ScanCharacters, s.NumOfCharToScan, s.ScanArtifacts, s.SortByObtained, s.ScanMaterials, s.ScanCharDevItems);

			internal static readonly Whole All = new Whole { Characters = true, Artifacts = true, Materials = true };
		}

		// What a GOOD file holds, counted the way the scan-complete window counts its own export.
		internal sealed class GoodCounts
		{
			internal int Characters, Weapons, Artifacts, Materials;

			// A section the scan read only part of counts as 0, so it isn't compared: "Only the first 5 characters"
			// isn't "−93 characters", and the export's materials hold both Materials and Character development items,
			// so they're compared only when both were scanned. (The earlier file can't say how it was made; its date in
			// the heading is the clue.)
			internal static GoodCounts Of(GOOD good, Whole whole) => new GoodCounts
			{
				Characters = whole.Characters ? good.Characters?.Count ?? 0 : 0,
				Weapons = good.Weapons?.Count ?? 0,
				Artifacts = whole.Artifacts ? good.Artifacts?.Count ?? 0 : 0,
				Materials = whole.Materials ? good.Materials?.Count ?? 0 : 0,
			};

			internal static GoodCounts Parse(string json)
			{
				var o = JObject.Parse(json);
				int Count(string key) => o[key] is JContainer c ? c.Count : 0;
				return new GoodCounts { Characters = Count("characters"), Weapons = Count("weapons"), Artifacts = Count("artifacts"), Materials = Count("materials") };
			}
		}

		// Only sections both files have: a scan of characters alone isn't "−325 weapons". Null with none in common.
		internal static Line CompareGood(DateTime when, GoodCounts before, GoodCounts now)
		{
			var line = new Line { When = when };
			bool any = false;
			foreach (var (was, @is, one, many) in new[] {
				(before.Characters, now.Characters, "character", "characters"),
				(before.Weapons, now.Weapons, "weapon", "weapons"),
				(before.Artifacts, now.Artifacts, "artifact", "artifacts"),
				(before.Materials, now.Materials, "material", "materials") })
			{
				if (was <= 0 || @is <= 0) continue;
				any = true;
				if (@is == was) line.Same.Add(many);
				else line.Changes.Add((Signed(@is - was, one, many), @is > was));
			}
			return any ? line : null;
		}

		// Only numbers both files have (a number not read is null). Pulls go last, in brackets. Null with none in common.
		internal static Line CompareCurrency(DateTime when, Currency before, Currency now)
		{
			var line = new Line { When = when };
			bool any = false;
			foreach (var (was, @is, one, many) in new[] {
				(before.Primogems, now.Primogems, "primogem", "primogems"),
				(before.IntertwinedFate, now.IntertwinedFate, "Intertwined Fate", "Intertwined Fates"),
				(before.AcquaintFate, now.AcquaintFate, "Acquaint Fate", "Acquaint Fates"),
				(before.Starglitter, now.Starglitter, "Starglitter", "Starglitter"),
				(before.Stardust, now.Stardust, "Stardust", "Stardust") })
			{
				if (was == null || @is == null) continue;
				any = true;
				if (@is != was) line.Changes.Add((Signed(@is.Value - was.Value, one, many), @is > was));
			}
			if (before.PullsAvailable is int p0 && now.PullsAvailable is int p1) line.Pulls = p1 - p0;
			return any ? line : null;
		}

		// "+1,600 primogems", "−1 weapon" (a real minus sign).
		internal static string Signed(int change, string one, string many) =>
			(change > 0 ? "+" : "−") + Math.Abs(change).ToString("N0", CultureInfo.InvariantCulture) + " " + (Math.Abs(change) == 1 ? one : many);

		private static string JoinAnd(List<string> items) =>
			items.Count == 1 ? items[0] : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[items.Count - 1];

		// The lines for a finished scan, from the files in the export folder. A file that can't be read is
		// skipped (and logged): the window is still shown, just without that line.
		internal static List<Line> For(string goodFile, GOOD good, Whole whole, string currencyFile, Currency currency)
		{
			var lines = new List<Line>();
			// A dates-only scan writes neither (live scan 14 Dec 2026: Path.GetDirectoryName("") threw, and the scan
			// ended with an error popup although its dates file was saved).
			if (string.IsNullOrEmpty(goodFile)) goodFile = null;
			if (string.IsNullOrEmpty(currencyFile)) currencyFile = null;
			if (goodFile == null && currencyFile == null) return lines;
			string folder = Path.GetDirectoryName(goodFile ?? currencyFile);
			if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return lines;
			string[] files;
			try { files = Directory.GetFiles(folder, "genshinData_*.json"); }
			catch (Exception ex) { Logger.Warn(ex, "Couldn't list {0} to compare with the last scan", folder); return lines; }

			if (goodFile != null && good != null)
				Add(Earlier(files, Good, goodFile), Good, path => CompareGood(NameDate(path, Good).Value, GoodCounts.Parse(File.ReadAllText(path)), GoodCounts.Of(good, whole)));
			if (currencyFile != null && currency != null)
				Add(Earlier(files, Currency, currencyFile), Currency, path => CompareCurrency(NameDate(path, Currency).Value, JsonConvert.DeserializeObject<Currency>(File.ReadAllText(path)), currency));
			return lines;

			void Add(string earlier, string kind, Func<string, Line> compare)
			{
				if (earlier == null) return;
				try
				{
					var line = compare(earlier);
					if (line == null) return;
					lines.Add(line);
					Logger.Info("Since {0}: {1}", Path.GetFileName(earlier), line.Text);
				}
				catch (Exception ex) { Logger.Warn(ex, "Couldn't compare with {0}", Path.GetFileName(earlier)); }
			}
		}
	}
}
