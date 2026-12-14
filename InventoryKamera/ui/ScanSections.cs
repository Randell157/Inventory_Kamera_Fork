using System;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.8.0 (mockup "section-greying", pick A): in Advanced and Classic, a section's options are greyed and
	// locked while its scan is unticked, the standard Windows way. Values are kept, so ticking the scan
	// again brings them back unchanged. Simple already hides the summary line of a scan that's off.
	internal static class ScanSections
	{
		// The settings that decide which sections are on.
		private static readonly string[] Triggers = { "ScanWeapons", "ScanArtifacts", "ScanCharacters", "EquipWeapons", "EquipArtifacts", "ReadObtainDates",
			"ScanCharDevItems", "ScanMaterials", "CountCurrency" };

		internal static bool Affects(string setting) => Array.IndexOf(Triggers, setting) >= 0;

		// The custom names feed the character list, which the character scan reads, which matches equipped
		// weapons and artifacts to their owners, and which the obtain-date reader matches archive names to.
		// So they're needed while any of those runs.
		internal static bool NamesUsed(bool characters, bool weapons, bool equipWeapons, bool artifacts, bool equipArtifacts, bool obtainDates = false) =>
			characters || (weapons && equipWeapons) || (artifacts && equipArtifacts) || obtainDates;

		internal static bool NamesUsed(Properties.Settings s) =>
			NamesUsed(s.ScanCharacters, s.ScanWeapons, s.EquipWeapons, s.ScanArtifacts, s.EquipArtifacts, s.ReadObtainDates);

		// 1.8.0: Scan is greyed while nothing is ticked, so a click can't start a scan that reads nothing
		// (an empty scan used to write an empty GOOD file over the last one in the same minute).
		internal static bool AnythingToScan(bool weapons, bool artifacts, bool characters, bool devItems, bool materials, bool obtainDates, bool currency = false) =>
			weapons || artifacts || characters || devItems || materials || obtainDates || currency;

		internal static bool AnythingToScan(Properties.Settings s) =>
			AnythingToScan(s.ScanWeapons, s.ScanArtifacts, s.ScanCharacters, s.ScanCharDevItems, s.ScanMaterials, s.ReadObtainDates, s.CountCurrency);

		// What a greyed Scan button says (Windows shows no tooltip on a disabled button).
		internal const string NothingSelected = "Nothing selected";

		// Greys a box's contents but not the box itself, so its title stays readable.
		internal static void EnableContents(Control box, bool on)
		{
			foreach (Control c in box.Controls) c.Enabled = on;
		}

		internal static void Enable(bool on, params Control[] controls)
		{
			foreach (var c in controls) c.Enabled = on;
		}
	}
}
