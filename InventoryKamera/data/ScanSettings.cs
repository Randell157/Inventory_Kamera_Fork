namespace InventoryKamera
{
	// 1.9.0: the settings a scan uses, copied when Scan is pressed. Before, the scan read the live settings, so
	// a box ticked or unticked mid-scan changed what the rest of the scan did and which files it wrote at the end.
	// Outside a scan (tests, previews) Current is a fresh copy of the live settings, as before.
	internal sealed class ScanSettings
	{
		private static volatile ScanSettings frozen;

		/// <summary>The copy the last scan used, kept after it ends, so a later Open Genshin Optimizer builds the
		/// same export the scan wrote. Null before the first scan.</summary>
		internal static ScanSettings LastScan { get; private set; }

		internal bool ScanWeapons { get; private set; }
		internal bool ScanArtifacts { get; private set; }
		internal bool ScanCharacters { get; private set; }
		internal bool ReadObtainDates { get; private set; }
		internal bool CountCurrency { get; private set; }
		internal bool ScanCharDevItems { get; private set; }
		internal bool ScanMaterials { get; private set; }
		internal decimal MinimumWeaponRarity { get; private set; }
		internal decimal MinimumWeaponLevel { get; private set; }
		internal bool EquipWeapons { get; private set; }
		internal decimal MinimumArtifactRarity { get; private set; }
		internal decimal MinimumArtifactLevel { get; private set; }
		internal bool EquipArtifacts { get; private set; }
		internal int SortByObtained { get; private set; }
		internal int NumOfCharToScan { get; private set; }
		internal bool LogScreenshots { get; private set; }
		internal int ScanSpeed { get; private set; }
		internal string TravelerName { get; private set; }
		internal string WandererName { get; private set; }
		internal string Manequin1Name { get; private set; }
		internal string Manequin2Name { get; private set; }

		internal static ScanSettings From(Properties.Settings s) => new ScanSettings
		{
			ScanWeapons = s.ScanWeapons,
			ScanArtifacts = s.ScanArtifacts,
			ScanCharacters = s.ScanCharacters,
			ReadObtainDates = s.ReadObtainDates,
			CountCurrency = s.CountCurrency,
			ScanCharDevItems = s.ScanCharDevItems,
			ScanMaterials = s.ScanMaterials,
			MinimumWeaponRarity = s.MinimumWeaponRarity,
			MinimumWeaponLevel = s.MinimumWeaponLevel,
			EquipWeapons = s.EquipWeapons,
			MinimumArtifactRarity = s.MinimumArtifactRarity,
			MinimumArtifactLevel = s.MinimumArtifactLevel,
			EquipArtifacts = s.EquipArtifacts,
			SortByObtained = s.SortByObtained,
			NumOfCharToScan = s.NumOfCharToScan,
			LogScreenshots = s.LogScreenshots,
			ScanSpeed = s.ScanSpeed,
			TravelerName = s.TravelerName,
			WandererName = s.WandererName,
			Manequin1Name = s.Manequin1Name,
			Manequin2Name = s.Manequin2Name,
		};

		/// <summary>The running scan's copy, or a fresh copy of the live settings when no scan is running.</summary>
		internal static ScanSettings Current => frozen ?? From(Properties.Settings.Default);

		/// <summary>Copies the live settings for the scan about to start; Current returns this copy until Release.</summary>
		internal static ScanSettings Freeze() => LastScan = frozen = From(Properties.Settings.Default);

		internal static void Release() => frozen = null;
	}
}
