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
		private static readonly string[] Triggers = { "ScanWeapons", "ScanArtifacts", "ScanCharacters", "EquipWeapons", "EquipArtifacts" };

		internal static bool Affects(string setting) => Array.IndexOf(Triggers, setting) >= 0;

		// The custom names feed the character list, which the character scan reads and which matches
		// equipped weapons and artifacts to their owners. So they're needed while any of those runs.
		internal static bool NamesUsed(bool characters, bool weapons, bool equipWeapons, bool artifacts, bool equipArtifacts) =>
			characters || (weapons && equipWeapons) || (artifacts && equipArtifacts);

		internal static bool NamesUsed(Properties.Settings s) =>
			NamesUsed(s.ScanCharacters, s.ScanWeapons, s.EquipWeapons, s.ScanArtifacts, s.EquipArtifacts);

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
