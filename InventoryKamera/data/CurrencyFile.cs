using Newtonsoft.Json;
using System;
using System.IO;

namespace InventoryKamera
{
	// 1.9.0: what the Wish screen showed, in a file of its own next to the GOOD export (GOOD has no place for
	// it). A number that wasn't read is null, and then pullsAvailable is null too: a sum without it would be
	// too low and look right.
	internal sealed class Currency
	{
		[JsonProperty("primogems")] internal int? Primogems;
		[JsonProperty("intertwinedFate")] internal int? IntertwinedFate;
		[JsonProperty("acquaintFate")] internal int? AcquaintFate;
		[JsonProperty("masterlessStarglitter")] internal int? Starglitter;
		[JsonProperty("masterlessStardust")] internal int? Stardust;

		// Pulls on the event banners: a pull costs 160 Primogems or one Intertwined Fate, and 5 Starglitter buy
		// a Fate in the shop. Acquaint Fates only pull on the Standard banner, so they aren't counted.
		[JsonProperty("pullsAvailable")]
		internal int? PullsAvailable =>
			Primogems.HasValue && IntertwinedFate.HasValue && Starglitter.HasValue
				? Primogems / 160 + IntertwinedFate + Starglitter / 5
				: null;

		internal bool AnythingRead =>
			Primogems.HasValue || IntertwinedFate.HasValue || AcquaintFate.HasValue || Starglitter.HasValue || Stardust.HasValue;
	}

	internal static class CurrencyFile
	{
		internal static string FileName(DateTime now) => $"genshinData_currency_{now:yyyy_MM_dd_HH_mm}.json";

		// Every field is always written, in this order; nulls included.
		internal static string ToJson(Currency currency) =>
			JsonConvert.SerializeObject(currency, Formatting.Indented, new JsonSerializerSettings
			{
				NullValueHandling = NullValueHandling.Include,
				Culture = System.Globalization.CultureInfo.InvariantCulture,
			});

		/// <summary>Writes the file and returns its full path.</summary>
		internal static string Write(string outputDirectory, Currency currency, DateTime now)
		{
			Directory.CreateDirectory(outputDirectory);
			string outputFile = Path.Combine(outputDirectory, FileName(now));
			File.WriteAllText(outputFile, ToJson(currency));
			return outputFile;
		}

		// Written when the box is on and the Wish screen gave at least one number. With nothing read the scan
		// raises a UI error instead, and no file of nulls is written.
		internal static bool Needed(bool countCurrency, Currency currency) => countCurrency && currency != null && currency.AnythingRead;

		// The GOOD file is left out only when it would be empty and another file (obtain dates or currency) is
		// written instead. A scan that wrote nothing at all still writes GOOD, as before.
		internal static bool GoodNeeded(bool goodEmpty, bool datesWritten, bool currencyWritten) =>
			!goodEmpty || !(datesWritten || currencyWritten);
	}
}
