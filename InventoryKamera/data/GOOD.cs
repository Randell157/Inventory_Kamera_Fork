using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace InventoryKamera
{
    public class GOOD
    {
        [JsonProperty("format")]
        public string Format { get; private set; }

        [JsonProperty("version")]
        public int Version { get; private set; }

        [JsonProperty("kamera_version")]
        public string AppVersion { get; private set; }

        [JsonProperty("source")]
        public string Source { get; private set; }

        [JsonProperty("weapons", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public List<Weapon> Weapons { get; private set; }

        [JsonProperty("artifacts", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public List<Artifact> Artifacts { get; private set; }

        [JsonProperty("characters", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public List<Character> Characters { get; private set; }

        [JsonProperty("materials", DefaultValueHandling = DefaultValueHandling.Ignore)]
        public Dictionary<string, int> Materials { get; private set; }

        public GOOD()
        {
            Format = "EMPTY";
            Version = 0;
            Source = "NOT FILLED";
        }

        public GOOD(InventoryKamera genshinData) : this(genshinData, null) { }

        // 1.9.0: settings = the scan's own copy (ScanSettings.LastScan), so Open Genshin Optimizer after a scan
        // builds the same export the scan wrote even if boxes changed since. Null = the current settings.
        internal GOOD(InventoryKamera genshinData, ScanSettings settings) : this()
        {
            settings = settings ?? ScanSettings.Current;
            // Get rid of VS warning since we are converting this class to JSON
            Format = "GOOD";
            Version = 3;
            AppVersion = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            Source = "Inventory_Kamera";

            // Assign Characters
            if (genshinData.Characters.Count > 0)
            {
                Characters = new List<Character>(genshinData.Characters);

                if (!settings.EquipWeapons)
                {
                    foreach (Character character in Characters) character.Weapon = null;
                }
            }



            // Assign Weapons
            if (genshinData.Inventory.Weapons.Count > 0)
            {
                Weapons = new List<Weapon>(genshinData.Inventory.Weapons);

                if (!settings.EquipWeapons)
                {
                    foreach (Weapon weapon in Weapons) weapon.EquippedCharacter = "";
                }
            }

            // Assign Artifacts
            if (genshinData.Inventory.Artifacts.Count > 0)
            {
                Artifacts = new List<Artifact>(genshinData.Inventory.Artifacts);

                if (!settings.EquipArtifacts)
                {
                    foreach (Artifact artifact in Artifacts) artifact.EquippedCharacter = "";
                }
            }

            // Assign materials
            if (genshinData.Inventory.AllMaterials.Count > 0) Materials = new Dictionary<string, int>();
            // A count of 0 means the quantity couldn't be read (owned items are never 0 in the inventory).
            // Leave it out rather than tell importers the item is gone. The scan log still reports it.
            // (Adapted from dmitry-shishkin/Inventory_Kamera 1.4.11, MIT.)
            genshinData.Inventory.AllMaterials.Where(material => material.count > 0).ToList()
                .ForEach(material => Materials.Add(material.name, material.count));
        }

        /// <summary>
        /// Text for the scan-complete popup: what was exported, where, and how many errors were reported.
        /// </summary>
        // Nothing for the GOOD file: no section was scanned or read anything.
        internal bool IsEmpty => (Characters?.Count ?? 0) + (Weapons?.Count ?? 0) + (Artifacts?.Count ?? 0) + (Materials?.Count ?? 0) == 0;

        // outputFile is null when no GOOD file was written (1.8.0: obtain dates alone). datesFile is the
        // separate obtain dates file, when there is one.
        internal string CompletionSummary(string outputFile, int errorCount, string datesFile = null, int dateCount = 0, string currencyFile = null, Currency currency = null)
        {
            var lines = new List<string>
            {
                ExportedLine(datesFile != null, dateCount, currencyFile != null, currency, pullsInLine: true),
                "",
            };
            if (outputFile != null) lines.Add("File: " + Path.GetFileName(outputFile));
            if (datesFile != null) lines.Add((outputFile != null ? "Obtain dates file: " : "File: ") + Path.GetFileName(datesFile));
            if (currencyFile != null) lines.Add((outputFile != null || datesFile != null ? "Currency file: " : "File: ") + Path.GetFileName(currencyFile));
            lines.Add("Folder: " + Path.GetDirectoryName(outputFile ?? datesFile ?? currencyFile));
            lines.Add("");
            lines.Add(errorCount == 0 ? "No errors."
                : $"{errorCount} {(errorCount == 1 ? "error" : "errors")}: see the error log in the window.");
            return string.Join(Environment.NewLine, lines);
        }

        // "Exported: 98 characters, 325 weapons, …" or "Nothing was exported." The scan-complete window (1.9.0) shows
        // the pulls in a line of their own, so it leaves them out here.
        internal string ExportedLine(bool datesWritten, int dateCount, bool currencyWritten, Currency currency, bool pullsInLine)
        {
            var parts = new List<string>();
            void Add(int count, string one, string many) { if (count > 0) parts.Add($"{count.ToString("N0", CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}"); }
            Add(Characters?.Count ?? 0, "character", "characters");
            Add(Weapons?.Count ?? 0, "weapon", "weapons");
            Add(Artifacts?.Count ?? 0, "artifact", "artifacts");
            Add(Materials?.Count ?? 0, "material", "materials");
            if (datesWritten) Add(dateCount, "obtain date", "obtain dates");
            if (currencyWritten) parts.Add(pullsInLine && currency?.PullsAvailable is int pulls ? $"primogems and fates ({pulls} {(pulls == 1 ? "pull" : "pulls")} available)" : "primogems and fates");
            return parts.Count > 0 ? "Exported: " + string.Join(", ", parts) : "Nothing was exported.";
        }

        /// <summary>Writes the export and returns the full path of the file.</summary>
        internal string WriteToJSON(string outputDirectory)
        {
            // Creates directory if doesn't exist
            Directory.CreateDirectory(outputDirectory);

            // Create file with timestamp in name
            string fileName = $"genshinData_GOOD_{DateTime.Now.ToString("yyyy_MM_dd_HH_mm")}.json";
            string outputFile = Path.Combine(outputDirectory, fileName);

            // Write file
            WriteToJson(outputFile);


            if (!File.Exists(outputFile)) // did not make file
            {
                UserInterface.AddError($"Failed to output at : {outputDirectory}");
            }
            return outputFile;
        }

        private void WriteToJson(string outputFile)
        {
            using (var streamWriter = new StreamWriter(outputFile))
            {
                streamWriter.WriteLine(ToString());
            }
        }

        public override string ToString()
        {
            return JsonConvert.SerializeObject(this).ToString();
        }
    }
}