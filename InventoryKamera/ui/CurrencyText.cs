namespace InventoryKamera
{
	// 1.9.0 (mockup "currency-popup", 1A): the "Count primogems and fates" checkbox, the same in all three looks.
	internal static class CurrencyText
	{
		internal const string Label = "Count primogems and fates";
		// Classic's Scan Items list names things, without a verb ("Weapons", "Materials").
		internal const string ClassicLabel = "Primogems and fates";
		internal const string GroupTitle = "Primogems and fates";
		internal const string Hint = "= opens the Wish screen (F3) at the end";
		// Short lines, one idea each, like the obtain-dates tip.
		internal const string Tip =
			"At the end of the scan, opens the Wish screen (F3)\n" +
			"and reads your Primogems, Fates, Starglitter and Stardust.\n" +
			"\n" +
			"They're saved next to the export,\n" +
			"in genshinData_currency_<date>.json,\n" +
			"with the pulls you have for the event banners.\n" +
			"\n" +
			"Works on its own too, with nothing else ticked.";
	}
}
