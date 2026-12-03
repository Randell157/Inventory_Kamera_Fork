namespace InventoryKamera
{
	// 1.8.0: the tooltip texts shared by the looks, reworded to say plainly what each option does,
	// one idea per line, and the same in every look. (Obtain dates: ObtainDatesText; standard settings:
	// StandardSettings.Tip; scan speed: ScanSpeeds.TooltipText.)
	internal static class TipText
	{
		// Windows hides a tooltip after 5 seconds by default, too soon for a few lines.
		internal const int ShowMs = ObtainDatesText.TipShowMs;

		internal const string DevItems =
			"Scans the Character Development Items tab of your inventory\n" +
			"(EXP books, talent books, ascension materials and more).";

		internal const string LogScreenshots =
			"Saves every screenshot the scan takes, not just the ones it couldn't read.\n" +
			"Use it when reporting a problem; it makes the scan slower.\n" +
			"They go in the logging folder and are cleared when the next scan starts.";

		internal const string ArtifactPages = "Scans only this many pages of artifacts, starting with your newest.";
		internal const string CharacterCount = "Scans only this many characters, starting from the first in your character list.";

		// Classic's number boxes, where 0 means all.
		internal const string ArtifactPagesZeroAll =
			"0 = all artifacts.\nAny other number scans only that many pages, starting with your newest.";
		internal const string CharacterCountZeroAll =
			"0 = all characters.\nAny other number scans only that many, starting from the first in your list.";

		internal const string TravelerNameEmpty = "Leave empty to use the Traveler's name from the game.";

		internal static string NameClash(string name) =>
			$"{name} is already another character's name.\n" +
			"This isn't fully supported, so weapons and artifacts may be put on the wrong character.";

		internal const string OpenOptimizer =
			"Copies your last scan to the clipboard and opens Genshin Optimizer in your browser,\n" +
			"where you paste it.\n" +
			"Available after a scan.";

		internal const string EquipWeapons = "Records who has each weapon equipped, so the export keeps it on the right character.";
		internal const string EquipArtifacts = "Records who has each artifact equipped, so the export keeps it on the right character.";

		internal const string InventoryKey = "Set this to the key you use in the game to open your Inventory (B by default).";
		internal const string CharacterKey = "Set this to the key you use in the game to open the character screen (C by default).";
		internal const string SlotOneKey = "Set this to the key you use in the game to switch to party slot 1 (1 by default).";
	}
}
