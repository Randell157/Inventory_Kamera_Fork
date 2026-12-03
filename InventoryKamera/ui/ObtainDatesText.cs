namespace InventoryKamera
{
	// 1.8.0 (mockup "obtain-dates", wording A): the "Read obtain dates" checkbox, the same in all three looks.
	internal static class ObtainDatesText
	{
		internal const string Label = "Read obtain dates";
		internal const string Hint = "= opens the Character Archive";
		// Short lines, one idea each (the first wording was one long sentence chain, hard to follow).
		internal const string Tip =
			"Finds the date each character joined your party,\n" +
			"from the Character Archive in the Paimon menu.\n" +
			"\n" +
			"• With Characters ticked: the dates go into the export file.\n" +
			"• Without Characters: the dates are saved next to it,\n" +
			"   in genshinData_obtained_<date>.json.\n" +
			"\n" +
			"The Traveler has no archive card, so it gets Amber's date\n" +
			"(she joins at the very start of the game).";

		// Long enough to read the tip (Windows hides a tooltip after 5 seconds by default).
		internal const int TipShowMs = 20000;
	}
}
