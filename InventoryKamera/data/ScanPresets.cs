using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Configuration;
using System.Linq;

namespace InventoryKamera
{
	// 1.10.0: a named set of every scan setting (what to scan and how much). Values are kept by setting name,
	// as the settings' own invariant strings converted to their types, so a preset applies exactly like
	// ticking the boxes by hand.
	internal sealed class ScanPreset
	{
		internal string Name { get; }
		internal bool BuiltIn { get; }
		internal IReadOnlyDictionary<string, object> Values { get; }

		internal ScanPreset(string name, bool builtIn, IDictionary<string, object> values)
		{
			Name = name;
			BuiltIn = builtIn;
			Values = new Dictionary<string, object>(values);
		}
	}

	// 1.10.0 scan presets (vault plan "Version 1.10.0 plan", step 1; no UI yet). Four built-ins defined here,
	// your own presets saved in the ScanPresets setting (JSON text), and the one picked in SelectedPreset
	// ("Custom" = boxes set by hand). The export folder, scan speed, Log all screenshots, keys and custom
	// names are not part of a preset.
	internal static class ScanPresets
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		internal const string Custom = "Custom";
		internal const string Standard = "Standard scan";
		internal const string Full = "Full complete scan";
		internal const string Optimizer = "Genshin Optimizer update";
		internal const string Nothing = "Nothing";
		internal const int MaxNameLength = 40;
		private const string EditedSuffix = "(edited)";

		internal static readonly string[] Sections = {
			"ScanWeapons", "ScanArtifacts", "ScanCharacters", "ScanCharDevItems", "ScanMaterials",
			"ReadObtainDates", "CountCurrency",
		};

		/// <summary>Every setting a preset holds: the section boxes, then their limits.</summary>
		internal static readonly string[] Names = Sections.Concat(new[] {
			"MinimumWeaponRarity", "MinimumWeaponLevel", "EquipWeapons",
			"MinimumArtifactRarity", "MinimumArtifactLevel", "SortByObtained", "EquipArtifacts",
			"NumOfCharToScan",
		}).ToArray();

		// The lowest and highest each number can be set to in the windows (0 pages / characters = all of them;
		// pages stop at 10 and characters at 100 in Classic and Advanced). A saved preset outside these would
		// break Classic's bound box or be clamped by Advanced's, so it falls back to Standard's.
		private static readonly Dictionary<string, (decimal Min, decimal Max)> Ranges = new Dictionary<string, (decimal, decimal)>
		{
			["MinimumWeaponRarity"] = (1, 5),
			["MinimumWeaponLevel"] = (1, 90),
			["MinimumArtifactRarity"] = (1, 5),
			["MinimumArtifactLevel"] = (0, 20),
			["SortByObtained"] = (0, 10),
			["NumOfCharToScan"] = (0, 100),
		};

		private static Type TypeOf(ApplicationSettingsBase settings, string name) => settings.Properties[name].PropertyType;

		private static object Default(ApplicationSettingsBase settings, string name) => StandardSettings.Default(settings, name);

		/// <summary>The four built-ins, in drop-down order. Standard scan is the new-install defaults (read from
		/// the settings themselves, like "Use standard settings", so the two can't drift apart).</summary>
		internal static IReadOnlyList<ScanPreset> BuiltIns(ApplicationSettingsBase settings)
		{
			var standard = Names.ToDictionary(name => name, name => Default(settings, name));

			var full = new Dictionary<string, object>(standard);
			foreach (var name in Sections) full[name] = true;
			full["MinimumWeaponRarity"] = 1m;
			full["MinimumWeaponLevel"] = 1m;
			full["MinimumArtifactRarity"] = 1m;
			full["MinimumArtifactLevel"] = 0m;
			full["SortByObtained"] = 0;
			full["NumOfCharToScan"] = 0;
			full["EquipWeapons"] = full["EquipArtifacts"] = true;

			var optimizer = new Dictionary<string, object>(standard);
			foreach (var name in Sections) optimizer[name] = false;
			optimizer["ScanWeapons"] = optimizer["ScanArtifacts"] = optimizer["ScanCharacters"] = true;

			var nothing = new Dictionary<string, object>(standard);
			foreach (var name in Sections) nothing[name] = false;

			return new[] {
				new ScanPreset(Standard, true, standard),
				new ScanPreset(Full, true, full),
				new ScanPreset(Optimizer, true, optimizer),
				new ScanPreset(Nothing, true, nothing),
			};
		}

		/// <summary>The scan settings as they are now, as a preset with the given name.</summary>
		internal static ScanPreset Capture(string name, ApplicationSettingsBase settings) =>
			new ScanPreset(name, false, Names.ToDictionary(n => n, n => settings[n]));

		internal static bool Matches(ScanPreset preset, ApplicationSettingsBase settings) =>
			Names.All(name => Equals(settings[name], preset.Values[name]));

		// ---- Your own presets (the ScanPresets setting) ----

		/// <summary>Your presets as saved. An unreadable list reads as none (logged); a missing or bad value in
		/// one preset takes Standard scan's value, so a preset saved before a setting existed still loads.</summary>
		internal static IReadOnlyList<ScanPreset> Customs(ApplicationSettingsBase settings)
		{
			var text = settings["ScanPresets"] as string;
			if (string.IsNullOrWhiteSpace(text)) return new ScanPreset[0];
			JArray array;
			try { array = JArray.Parse(text); }
			catch (JsonReaderException e)
			{
				Logger.Warn("Saved scan presets couldn't be read, so none are shown: {0}", e.Message);
				return new ScanPreset[0];
			}

			var presets = new List<ScanPreset>();
			foreach (var item in array.OfType<JObject>())
			{
				var token = item["name"];   // a hand-edited name that isn't text is skipped, never a crash at startup
				var name = token?.Type == JTokenType.String ? ((string)token).Trim() : "";
				if (name.Length == 0 || IsReserved(name) || presets.Any(p => SameName(p.Name, name)))
				{
					Logger.Warn("Saved scan preset skipped: name \"{0}\" is empty, built-in or repeated", name);
					continue;
				}
				var saved = item["values"] as JObject ?? new JObject();
				var values = new Dictionary<string, object>();
				foreach (var setting in Names)
				{
					if (TryParse(settings, setting, saved[setting], out object value)) values[setting] = value;
					else
					{
						values[setting] = Default(settings, setting);
						if (saved[setting] != null)
							Logger.Warn("Scan preset \"{0}\": {1} value \"{2}\" isn't usable, using {3}", name, setting, saved[setting], values[setting]);
					}
				}
				presets.Add(new ScanPreset(name, false, values));
			}
			return presets;
		}

		private static bool TryParse(ApplicationSettingsBase settings, string name, JToken token, out object value)
		{
			value = null;
			if (token == null || token.Type == JTokenType.Null) return false;
			try { value = TypeDescriptor.GetConverter(TypeOf(settings, name)).ConvertFromInvariantString(token.ToString()); }
			catch (Exception) { return false; }   // converters throw plain Exception for bad text
			if (value == null) return false;
			if (Ranges.TryGetValue(name, out var range))
			{
				var number = Convert.ToDecimal(value);
				if (number < range.Min || number > range.Max || number != decimal.Truncate(number)) return false;
			}
			return true;
		}

		private static void SaveCustoms(ApplicationSettingsBase settings, IEnumerable<ScanPreset> presets)
		{
			var array = new JArray(presets.Select(p => new JObject
			{
				["name"] = p.Name,
				["values"] = new JObject(Names.Select(n =>
					new JProperty(n, TypeDescriptor.GetConverter(TypeOf(settings, n)).ConvertToInvariantString(p.Values[n])))),
			}));
			settings["ScanPresets"] = array.ToString(Formatting.None);
			settings.Save();
		}

		/// <summary>Built-ins first, then yours in the order you saved them.</summary>
		internal static IReadOnlyList<ScanPreset> All(ApplicationSettingsBase settings) =>
			BuiltIns(settings).Concat(Customs(settings)).ToList();

		internal static ScanPreset Find(ApplicationSettingsBase settings, string name) =>
			All(settings).FirstOrDefault(p => SameName(p.Name, name));

		// ---- The picked preset (the SelectedPreset setting) ----

		/// <summary>The picked preset's name, or Custom.</summary>
		internal static string Selected(ApplicationSettingsBase settings)
		{
			var name = settings["SelectedPreset"] as string;
			return string.IsNullOrEmpty(name) ? Custom : name;
		}

		/// <summary>Sets every scan setting to the preset's values and remembers it as picked.</summary>
		internal static void Apply(ScanPreset preset, ApplicationSettingsBase settings)
		{
			var changed = Names.Where(name => !Equals(settings[name], preset.Values[name])).ToList();
			foreach (var name in changed) settings[name] = preset.Values[name];
			settings["SelectedPreset"] = preset.Name;
			settings.Save();
			Logger.Info("Scan preset \"{0}\" picked ({1})", preset.Name, changed.Count == 0 ? "nothing changed" : string.Join(", ", changed));
		}

		/// <summary>Picks Custom: the boxes stay as they are.</summary>
		internal static void PickCustom(ApplicationSettingsBase settings)
		{
			settings["SelectedPreset"] = Custom;
			settings.Save();
		}

		/// <summary>True when a preset is picked and a box has been changed since ("Standard scan (edited)").
		/// Custom is never edited. Changing a box back makes this false again.</summary>
		internal static bool IsEdited(ApplicationSettingsBase settings)
		{
			var name = Selected(settings);
			if (SameName(name, Custom)) return false;
			var preset = Find(settings, name);
			return preset != null && !Matches(preset, settings);
		}

		/// <summary>The built-in the settings match exactly, or Custom.</summary>
		internal static string MatchingBuiltIn(ApplicationSettingsBase settings) =>
			BuiltIns(settings).FirstOrDefault(p => Matches(p, settings))?.Name ?? Custom;

		/// <summary>Once per launch, before any window: settings from before 1.10.0 (no SelectedPreset) open on
		/// the built-in they match exactly, else Custom, so nothing changes under them. A new install has the
		/// defaults, which are Standard scan. A picked preset that no longer exists becomes Custom. No scan
		/// setting is changed here. Returns what was picked, or null when the saved pick stays.</summary>
		internal static string PickAtStartup(ApplicationSettingsBase settings)
		{
			var saved = settings["SelectedPreset"] as string;
			string pick;
			if (string.IsNullOrEmpty(saved)) pick = MatchingBuiltIn(settings);
			else if (SameName(saved, Custom) || Find(settings, saved) != null) return null;
			else pick = Custom;
			settings["SelectedPreset"] = pick;
			settings.Save();
			return pick;
		}

		// ---- Names ----

		internal static bool SameName(string a, string b) =>
			string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

		private static bool IsReserved(string name) =>
			SameName(name, Custom) || new[] { Standard, Full, Optimizer, Nothing }.Any(b => SameName(b, name));

		/// <summary>Why a name can't be used for one of your presets, or null when it can. renaming: the preset
		/// being renamed, which may keep its own name in another case.</summary>
		internal static string NameProblem(ApplicationSettingsBase settings, string name, string renaming = null)
		{
			var trimmed = (name ?? "").Trim();
			if (trimmed.Length == 0) return "Type a name for the preset.";
			if (trimmed.Length > MaxNameLength) return $"Use {MaxNameLength} characters or fewer.";
			if (IsReserved(trimmed)) return $"\"{trimmed}\" is a built-in name. Pick another.";
			if (trimmed.EndsWith(EditedSuffix, StringComparison.OrdinalIgnoreCase)) return $"A name can't end in \"{EditedSuffix}\".";
			if (Customs(settings).Any(p => SameName(p.Name, trimmed) && !SameName(p.Name, renaming)))
				return $"You already have a preset named \"{trimmed}\".";
			return null;
		}

		/// <summary>Saves the scan settings as they are now under a new name and picks it. Returns the reason
		/// it can't, or null.</summary>
		internal static string SaveAs(ApplicationSettingsBase settings, string name)
		{
			var problem = NameProblem(settings, name);
			if (problem != null) return problem;
			var preset = Capture(name.Trim(), settings);
			SaveCustoms(settings, Customs(settings).Concat(new[] { preset }));
			settings["SelectedPreset"] = preset.Name;
			settings.Save();
			Logger.Info("Scan preset \"{0}\" saved", preset.Name);
			return null;
		}

		/// <summary>Replaces one of your presets with the scan settings as they are now and picks it.
		/// Returns the reason it can't (a built-in, or no such preset), or null.</summary>
		internal static string Overwrite(ApplicationSettingsBase settings, string name)
		{
			var customs = Customs(settings).ToList();
			int i = customs.FindIndex(p => SameName(p.Name, name));
			if (i < 0) return IsReserved(name) ? "Built-in presets can't be changed." : $"There's no preset named \"{name}\".";
			customs[i] = Capture(customs[i].Name, settings);
			SaveCustoms(settings, customs);
			settings["SelectedPreset"] = customs[i].Name;
			settings.Save();
			Logger.Info("Scan preset \"{0}\" overwritten", customs[i].Name);
			return null;
		}

		/// <summary>Renames one of your presets (the pick follows it). Returns the reason it can't, or null.</summary>
		internal static string Rename(ApplicationSettingsBase settings, string name, string newName)
		{
			var customs = Customs(settings).ToList();
			int i = customs.FindIndex(p => SameName(p.Name, name));
			if (i < 0) return IsReserved(name) ? "Built-in presets can't be renamed." : $"There's no preset named \"{name}\".";
			var problem = NameProblem(settings, newName, renaming: customs[i].Name);
			if (problem != null) return problem;
			var old = customs[i].Name;
			customs[i] = new ScanPreset(newName.Trim(), false, customs[i].Values.ToDictionary(kv => kv.Key, kv => kv.Value));
			SaveCustoms(settings, customs);
			if (SameName(Selected(settings), old))
			{
				settings["SelectedPreset"] = customs[i].Name;
				settings.Save();
			}
			Logger.Info("Scan preset \"{0}\" renamed to \"{1}\"", old, customs[i].Name);
			return null;
		}

		/// <summary>Deletes one of your presets. If it was picked, Custom is picked and the boxes stay as they
		/// are. Returns the reason it can't, or null.</summary>
		internal static string Delete(ApplicationSettingsBase settings, string name)
		{
			var customs = Customs(settings).ToList();
			int i = customs.FindIndex(p => SameName(p.Name, name));
			if (i < 0) return IsReserved(name) ? "Built-in presets can't be deleted." : $"There's no preset named \"{name}\".";
			var old = customs[i].Name;
			customs.RemoveAt(i);
			SaveCustoms(settings, customs);
			if (SameName(Selected(settings), old)) PickCustom(settings);
			Logger.Info("Scan preset \"{0}\" deleted", old);
			return null;
		}
	}
}
