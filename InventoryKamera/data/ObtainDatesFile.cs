using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace InventoryKamera
{
	// 1.8.0: "Read obtain dates" without the character scan. The GOOD export has no characters to put the
	// dates on then, so they go to a file of their own next to it: {"Amber": "2020-09-27", ...}, keyed by
	// the GOOD character key and sorted by it.
	internal static class ObtainDatesFile
	{
		internal static string FileName(DateTime now) => $"genshinData_obtained_{now:yyyy_MM_dd_HH_mm}.json";

		internal static string ToJson(IDictionary<string, DateTime> dates)
		{
			var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
			foreach (var pair in dates) sorted[pair.Key] = pair.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
			return JsonConvert.SerializeObject(sorted, Formatting.Indented);
		}

		/// <summary>Writes the dates and returns the full path of the file.</summary>
		internal static string Write(string outputDirectory, IDictionary<string, DateTime> dates, DateTime now)
		{
			Directory.CreateDirectory(outputDirectory);
			string outputFile = Path.Combine(outputDirectory, FileName(now));
			File.WriteAllText(outputFile, ToJson(dates));
			return outputFile;
		}

		// The walk runs whenever the box is on, with or without the character scan (the user's request).
		internal static bool Walks(bool scanCharacters, bool readObtainDates) => readObtainDates;

		// Whether this scan's dates need their own file: read, and some of them not carried by the export. Before
		// 1.9.0 only a scan without Characters wrote it; now also one whose character scan read no characters or
		// only some (e.g. "only the first 5"), which used to lose the other dates. The file then holds every date.
		internal static bool Needed(bool scanCharacters, bool readObtainDates, int datesRead, int datesNotExported) =>
			readObtainDates && datesRead > 0 && (!scanCharacters || datesNotExported > 0);

		// Dates whose character isn't in the export (matched the way ArchiveWalker.AddDates matches them).
		internal static int NotExported(IDictionary<string, DateTime> dates, IEnumerable<Character> exported)
		{
			var keys = new HashSet<string>((exported ?? Enumerable.Empty<Character>()).Select(c => c.LocationGOOD).Where(k => k != null));
			return (dates ?? new Dictionary<string, DateTime>()).Keys.Count(k => !keys.Contains(k));
		}

		// Which files the end of a scan writes. The GOOD file is left out only when the dates file is
		// written and GOOD would be empty (obtain dates alone).
		internal static void Files(bool scanCharacters, bool readObtainDates, int datesRead, int datesNotExported, bool goodEmpty, out bool dates, out bool good)
		{
			dates = Needed(scanCharacters, readObtainDates, datesRead, datesNotExported);
			good = !(dates && goodEmpty);
		}
	}
}
