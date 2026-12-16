using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;


namespace InventoryKamera
{
    public class DatabaseManager
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        private string _listdir = @".\inventorylists\";

        public string ListsDir
        {
            get
            {
                Directory.CreateDirectory(_listdir);
                return _listdir;
            }
            set { _listdir = value; }
        }

        private const string WeaponsJson = "weapons.json";
        private const string ArtifactsJson = "artifacts.json";
        private const string CharactersJson = "characters.json";
        private const string MaterialsJson = "materials.json";

        private readonly string NewVersion = "version.txt";

        private const string commitsAPIURL = "https://gitlab.com/api/v4/projects/83871005/repository/commits";
        private const string repoBaseURL = "https://gitlab.com/Dimbreath/AnimeGameData2/-/raw/main/";
        private const string TextMapEnURL = repoBaseURL + "TextMap/TextMapEN.json";
        private const string TextMapMediumEnURL = repoBaseURL + "TextMap/TextMap_MediumEN.json";
        private const string CharactersURL = repoBaseURL + "ExcelBinOutput/AvatarExcelConfigData.json";
        private const string ConstellationsURL = repoBaseURL + "ExcelBinOutput/FetterInfoExcelConfigData.json";
        private const string TalentsURL = repoBaseURL + "ExcelBinOutput/AvatarTalentExcelConfigData.json";
        private const string SkillsURL = repoBaseURL + "ExcelBinOutput/AvatarSkillExcelConfigData.json";
        private const string SkillDepotsURL = repoBaseURL + "ExcelBinOutput/AvatarSkillDepotExcelConfigData.json";

        private const string ArtifactsDisplayItemURL = repoBaseURL + "ExcelBinOutput/DisplayItemExcelConfigData.json";
        private const string ArtifactsCodex = repoBaseURL + "ExcelBinOutput/ReliquaryCodexExcelConfigData.json";
        private const string ArtifactSetConfig = repoBaseURL + "ExcelBinOutput/ReliquaryExcelConfigData.json";

        private const string WeaponsURL = repoBaseURL + "ExcelBinOutput/WeaponExcelConfigData.json";
        private const string MaterialsURL = repoBaseURL + "ExcelBinOutput/MaterialExcelConfigData.json";

        private ConcurrentDictionary<string, string> Mappings = new ConcurrentDictionary<string, string>();

        internal Version LocalVersion = new Version();
        internal Version RemoteVersion = new Version();

        private static readonly List<string> elements = new List<string>
        {
            "Pyro",
            "Hydro",
            "Dendro",
            "Electro",
            "Anemo",
            "Cryo",
            "Geo",
        };

        private static readonly List<string> slots = new List<string>
        {
            "flower of life",
            "plume of death",
            "sands of eon",
            "goblet of eonothem",
            "circlet of logos",
        };

        public DatabaseManager()
        {
            Directory.CreateDirectory(ListsDir);


            if (!File.Exists(ListsDir + NewVersion)) File.WriteAllText(ListsDir + NewVersion, new Version().ToString());


            LocalVersion = new Version(File.ReadAllText(ListsDir + NewVersion));

            // Missing tables are no longer downloaded here: this ran while the window was being built,
            // so a new install waited with nothing on screen, and a failed download crashed the startup.
            // The main window downloads them once it's shown (AppStartup.DownloadMissingTablesAsync).
        }

        private static readonly string[] TableFiles = { WeaponsJson, ArtifactsJson, CharactersJson, MaterialsJson };

        // True when any of the four lookup tables is missing or empty (a new install, or a failed download).
        public bool TablesMissing => TableFiles.Any(f =>
        {
            var path = ListsDir + f;
            return !File.Exists(path) || File.ReadAllText(path).Trim().Length <= 2;   // "" or "{}"
        });

        // How many entries each saved table has, for the "New game data" message.
        public (int Characters, int Weapons, int ArtifactSets, int Materials) TableCounts()
        {
            int Count(string file) => JObject.Parse(File.ReadAllText(ListsDir + file)).Count;
            return (Count(CharactersJson), Count(WeaponsJson), Count(ArtifactsJson), Count(MaterialsJson));
        }

        // Tests replace this so nothing asks GitLab. Null means the real commits API.
        internal static Func<Version> RemoteVersionLookup;

        private Version LookUpRemoteVersion() => RemoteVersionLookup != null ? RemoteVersionLookup() : CheckRemoteVersion();

        private static bool Unknown(Version v) => v == null || v == new Version();

        // 1.9.3: an update that wasn't forced never looked up the newest version, because the Updates window checks
        // with its own DatabaseManager. So version.txt kept the old number (7.2 with 7.3 tables) and the window kept
        // offering an update that came back "already up to date". Look it up whenever this instance doesn't know it.
        // A forced update (first download, Download again) still fails when the lookup does, as before: otherwise a first
        // download would save version 0.0. An unforced one goes on and keeps the old version.
        internal void EnsureRemoteVersion(bool force)
        {
            if (!force && !Unknown(RemoteVersion)) return;
            try { RemoteVersion = LookUpRemoteVersion(); }
            catch (Exception ex)
            {
                if (force) throw;
                Logger.Warn(ex, "Couldn't look up the newest game version");
                RemoteVersion = null;
            }
            if (force && Unknown(RemoteVersion))
                throw new InvalidOperationException("Could not get the newest game version.");
        }

        // Writes the newest version to version.txt. Returns false, leaving the old number, when it isn't known
        // or is older than the saved one (the lookup takes the first version-like commit title).
        internal bool SaveRemoteVersion()
        {
            if (Unknown(RemoteVersion))
            {
                Logger.Warn("The newest game version is unknown, so version.txt stays at {0}", LocalVersion);
                return false;
            }
            if (RemoteVersion.CompareTo(LocalVersion) < 0)
            {
                Logger.Warn("The game version found ({0}) is older than the saved one, so version.txt stays at {1}", RemoteVersion, LocalVersion);
                return false;
            }
            LocalVersion = RemoteVersion;
            File.WriteAllText(ListsDir + NewVersion, LocalVersion.ToString());
            return true;
        }

        public bool UpdateAvailable()
        {
            Logger.Info("Checking for newer game data...");
            RemoteVersion = LookUpRemoteVersion();
            return RemoteVersion == null
                ? throw new NullReferenceException("Could not get current Genshin version.")
                : RemoteVersion.CompareTo(LocalVersion) > 0;
        }

        private Version CheckRemoteVersion()
        { 
            using (var response = new HttpClient().GetAsync(commitsAPIURL))
            {
                string pattern = @"(\d+\.\d+\.\d+)";

                string body = response.Result.Content.ReadAsStringAsync().Result;
                var commits = JsonConvert.DeserializeObject<List<JObject>>(body);
                foreach (var commit in commits)
                {
                    var c = commit.ToObject<Dictionary<string, object>>();
                    var match = Regex.Match(c["title"].ToString(), pattern);
                    if (match.Success)
                    {
                        var v = match.Groups[1].Value;
                        Debug.WriteLine("Latest version found {0}", v);
                        return new Version(v);
                    }
                }
            }
            return null;
        }

        public Dictionary<string, JObject> LoadCharacters()
        {
            return GetList(ListType.Characters).ToObject<Dictionary<string, JObject>>();
        }

        public Dictionary<string, string> LoadWeapons()
        {
            return GetList(ListType.Weapons).ToObject<Dictionary<string, string>>();
        }

        public Dictionary<string, JObject> LoadArtifacts()
        {
            return GetList(ListType.Artifacts).ToObject<Dictionary<string, JObject>>();
        }

        public Dictionary<string, string> LoadMaterials()
        {
            return GetList(ListType.Materials).ToObject<Dictionary<string, string>>();
        }

        public Dictionary<string, string> LoadDevItems()
        {
            return GetList(ListType.CharacterDevelopmentItems).ToObject<Dictionary<string, string>>();
        }

        private JToken GetList(ListType list)
        {
            string file = "";
            switch (list)
            {
                case ListType.Weapons:
                    file = WeaponsJson;
                    break;

                case ListType.Artifacts:
                    file = ArtifactsJson;
                    break;

                case ListType.Characters:
                    file = CharactersJson;
                    break;

                case ListType.CharacterDevelopmentItems:
                case ListType.Materials:
                    file = MaterialsJson;
                    break;

                default:
                    break;
            }

            if (!File.Exists(ListsDir + file)) throw new FileNotFoundException($"Data file does not exist for {list}.");
            string json = LoadJsonFromFile(file);
            return json == "{}"
                ? throw new FormatException($"Data file for {list} is invalid. Please try running the auto updater and try again.")
                : JToken.Parse(json);
        }

        public UpdateStatus UpdateGameData(bool force = false)
        {
            try
            {
                UpdateStatus overallStatus = UpdateStatus.Skipped;
                var statusLock = new object();
                LoadMappings();

                if (force)
                {
                    Logger.Info("Forcing update for game data");
                    Properties.Settings.Default.LastUpdateCheck = DateTime.MinValue;
                    Properties.Settings.Default.LastDataCheck = DateTime.MinValue;   // 1.9.2: game data has its own day
                }
                EnsureRemoteVersion(force);

                var lists = Enum.GetValues(typeof(ListType)).Cast<ListType>().ToList();

                lists.RemoveAll(e => e == ListType.CharacterDevelopmentItems);

                lists.AsParallel().ForAll(e =>
                {
                    var status = UpdateList(e, force);

                    lock (statusLock) 
                    {
                        switch (status)
                        {
                            case UpdateStatus.Fail:
                                overallStatus = UpdateStatus.Fail;
                                Logger.Error("Failed to update {0} data", e);
                                break;
                            case UpdateStatus.Success:
                                if (overallStatus != UpdateStatus.Fail)
                                    overallStatus = UpdateStatus.Success;
                                break;
                            default:
                                if (overallStatus == UpdateStatus.Skipped)
                                    overallStatus = UpdateStatus.Skipped;
                                break;
                        }
                    }
                });

                if (overallStatus != UpdateStatus.Fail)
                    SaveRemoteVersion();
                else
                    Logger.Error($"Could not update all information for version {RemoteVersion}");

                ReleaseMappings();
                return overallStatus;
            }
            catch (Exception e)
            {
                ReleaseMappings();
                Logger.Error(e);
                return UpdateStatus.Fail;
            }
            
        }

        private void LoadMappings()
        {
            lock (Mappings)
            {
                if (!Mappings.Any())
                {
                    var mapping = JObject.Parse(LoadJsonFromURLAsync(TextMapEnURL))
                        .ToObject<Dictionary<string, string>>()
                        .Where(e => !string.IsNullOrWhiteSpace(e.Value)) // Remove any mapping with empty
                        .ToDictionary(i => i.Key, i => i.Value);

                    var mediumMapping = JObject.Parse(LoadJsonFromURLAsync(TextMapMediumEnURL))
                        .ToObject<Dictionary<string, string>>()
                        .Where(e => !string.IsNullOrWhiteSpace(e.Value)) // Remove any mapping with empty
                        .ToDictionary(i => i.Key, i => i.Value);

                    foreach (var entry in mediumMapping)
                    {
                        mapping[entry.Key] = entry.Value; // Should be no overlap
                    }

                    Mappings = new ConcurrentDictionary<string, string>(mapping);
                }
            }
        }

        private void ReleaseMappings()
        {
            Mappings.Clear();
        }

        private string LoadJsonFromURLAsync(string url)
        {
            string json = "";

            try
            {
                using (WebClient client = new WebClient())
                {
                    client.Encoding = System.Text.Encoding.UTF8;
                    json = client.DownloadString(url);
                }
            }
            catch (WebException e) when (e.Response is HttpWebResponse response && (int)response.StatusCode == 429)
            {
                // GitLab's limit for downloads without an account. Its answer says how long to wait.
                var retry = RetryTime(response.Headers["Retry-After"], DateTime.UtcNow);
                if (retry != null)
                {
                    RetryAfterUtc = retry;
                    Logger.Warn("GitLab asked to wait until {0:t} ({1}) before downloading again", FirstDownload.RoundUpToMinute(retry.Value.ToLocalTime()), response.Headers["ratelimit-name"]);
                }
                throw;
            }

            return json;
        }

        // When GitLab last asked to wait until (UTC), from a 429 answer's Retry-After; null when it hasn't.
        public static DateTime? RetryAfterUtc { get; set; }

        // Retry-After is either a number of seconds or an HTTP date. Null when missing or unreadable.
        internal static DateTime? RetryTime(string retryAfter, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(retryAfter)) return null;
            if (int.TryParse(retryAfter.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds))
                return nowUtc.AddSeconds(seconds);
            if (DateTime.TryParseExact(retryAfter.Trim(), "r", CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime date))
                return date;
            return null;
        }

        private UpdateStatus UpdateList(ListType list, bool force = false)
        {
            UpdateStatus status = UpdateStatus.Success;

            Logger.Info("Updating {0}", list);

            try
            {
                switch (list)
                {
                    case ListType.Weapons:
                        status = UpdateWeapons(force);
                        break;

                    case ListType.Artifacts:
                        status = UpdateArtifacts(force);
                        break;

                    case ListType.Characters:
                        status = UpdateCharacters(force);
                        break;

                    case ListType.Materials:
                        status = UpdateMaterials(force);
                        break;

                    default:
                        break;
                }
                Logger.Info("Finished updating {0} ({1})", list, status);
            }
            catch (Exception e)
            {
                Logger.Error("Failed to update {0} data", list);
                Logger.Error(e);
                return UpdateStatus.Fail;
            }

            return status;
        }

        private UpdateStatus UpdateCharacters(bool force)
        {
            var status = UpdateStatus.Skipped;

            // Load existing data (or empty dict if file doesn't exist or force mode)
            var data = force
                ? new ConcurrentDictionary<string, JObject>()
                : JToken.Parse(LoadJsonFromFile(CharactersJson)).ToObject<ConcurrentDictionary<string, JObject>>();

            var newData = new ConcurrentDictionary<string, JObject>(data);
            var refreshed = new List<string>();

            try
            {
                var characters = JArray.Parse(LoadJsonFromURLAsync(CharactersURL)).ToObject<List<JObject>>();
                var constellations = JArray.Parse(LoadJsonFromURLAsync(ConstellationsURL)).ToObject<List<JObject>>();
                var talents = JArray.Parse(LoadJsonFromURLAsync(TalentsURL)).ToObject<List<JObject>>();
                var skills = JArray.Parse(LoadJsonFromURLAsync(SkillsURL)).ToObject<List<JObject>>();
                var skillDepots = JArray.Parse(LoadJsonFromURLAsync(SkillDepotsURL)).ToObject<List<JObject>>();

                characters.RemoveAll(c => !c.ContainsKey("useType") || c["useType"].ToString() != "AVATAR_FORMAL");
                // Fixed order (and the sequential loop below) makes the output independent of source row order.
                characters = characters.OrderBy(c => (int)c["id"]).ToList();
                talents = talents.OrderBy(t => (int)t["talentId"]).ToList();
                skills = skills.OrderBy(s => (int)s["id"]).ToList();

                // Alternate Traveler avatars share icons but can have different weapons.
                // Keep exactly one Traveler row so they can't race to write the entry.
                // (Adapted from dmitry-shishkin/Inventory_Kamera 1.4.11, MIT.)
                var traveler = characters.FirstOrDefault(c => (string)c["iconName"] == "UI_AvatarIcon_PlayerBoy");
                characters.RemoveAll(c => (string)c["iconName"] == "UI_AvatarIcon_PlayerGirl" ||
                    ((string)c["iconName"] == "UI_AvatarIcon_PlayerBoy" && c != traveler));

                Logger.Debug("Found {0} playable characters available", characters.Count);
                characters.ForEach(character =>
                {
                    string name = Mappings[character["nameTextMapHash"].ToString()].ToString();
                    bool isTraveler = character == traveler;

                    try
                    {

                        if (name.ToLower() == "PlayerGirl".ToLower()) return; // Both travelers are listed but are essentially identical

                        string PascalCase = CultureInfo.GetCultureInfo("en").TextInfo.ToTitleCase(name);
                        string nameGOOD = Regex.Replace(PascalCase, @"[\W]", string.Empty);
                        string nameKey = nameGOOD.ToLower();
                        int characterID = (int)character["id"];

                        if (characterID > 10000900) return; // Not playable characters

                        string const3Description = "";
                        string const5Description = "";
                        string skill = "";
                        string auto = "Normal Attack";

                        var value = new JObject();

                        // Every character is rebuilt, so new Traveler elements and corrected data
                        // (like an old wrong ConstellationOrder) reach existing tables.
                        {
                            value.Add("GOOD", nameGOOD);

                            // Some characters have different internal names.
                            // Ex: Jean -> Qin, Yanfei -> Feiyan, etc.
                            name = character["iconName"].ToString().Split('_').Last(); // UI_AvatarIcon_[Qin] -> Qin

                            if (name.ToLower() == "PlayerBoy".ToLower()) // Handle traveler elements separately
                            {
                                var constellationNames = new JArray { "Viator", "Viatrix" };
                                var constellationOrder = new JObject();
                                value.Add("ConstellationName", constellationNames);

                                // Keys are the game's internal element names ("Ice" is Cryo).
                                var playerElements = new Dictionary<string, string>
                                {
                                    { "Electric", "electro" },
                                    { "Fire", "pyro" },
                                    { "Grass", "dendro" },
                                    { "Ice", "cryo" },
                                    { "Rock", "geo"},
                                    { "Water", "hydro"},
                                    { "Wind", "anemo"}
                                };

                                // Only elements whose skills exist in the game data are listed.
                                var availableElements = new JArray();

                                foreach (var element in playerElements)
                                {
                                    var elementSkill = skills.FirstOrDefault(entry => entry.Value<string>("skillIcon")?.Contains($"Player{element.Key}") == true && !entry.ContainsKey("costElemType"));


                                    if (elementSkill == null) continue;

                                    skill = Mappings[elementSkill["nameTextMapHash"].ToString()].ToString();
                                    var elementBurst = skills.First(entry => entry.Value<string>("skillIcon")?.Contains($"Player{element.Key}") == true && entry.ContainsKey("costElemType"));
                                    var burst = Mappings[elementBurst["nameTextMapHash"].ToString()];

                                    // Read C3 and C5 separately; each names the talent it raises.
                                    var order = new JArray();
                                    foreach (var constellationNumber in new[] { 3, 5 })
                                    {
                                        var talent = talents.Single(entry => entry.Value<string>("openConfig") == $"Player_{element.Key}_Constellation_{constellationNumber}");
                                        var description = Mappings[talent["descTextMapHash"].ToString()];
                                        if (description.Contains(skill)) order.Add("skill");
                                        else if (description.Contains(burst)) order.Add("burst");
                                        else throw new InvalidDataException($"Cannot identify Traveler {element.Value} constellation {constellationNumber} talent.");
                                    }
                                    availableElements.Add(element.Value);
                                    constellationOrder.Add(element.Value, order);
                                }
                                value.Add("Element", availableElements);
                                value.Add("ConstellationOrder", constellationOrder);
                            }
                            else // Any other character that isn't traveler
                            {

                                var characterSkill = skills
                                    .Where(entry => entry.Value<string>("skillIcon")?.Contains($"Skill_S_{name}") == true)
                                    .OrderBy(entry => entry.Value<string>("skillIcon"), StringComparer.Ordinal)
                                    .FirstOrDefault();

                                if (characterSkill == null)
                                {
                                    Logger.Debug("Skipping {0} - no skill data available", name);
                                    return;
                                }

                                skill = characterSkill["nameTextMapHash"].ToString();
                                skill = Mappings[skill].ToString();

                                value.Add("ConstellationName", new JArray
                                {
                                    GetConstellationNameFromId(characterID)
                                });

                                var depot = skillDepots.FirstOrDefault(d => d["id"] != null && character["skillDepotId"] != null && (int)d["id"] == (int)character["skillDepotId"]);

                                // Which talent a constellation raises: the skill it links to, looked up in the
                                // character's skill depot. Without a link, fall back to the names in the text
                                // (that misses a renamed Normal Attack, like Sandrone's).
                                string RaisedTalent(string description)
                                {
                                    var link = Regex.Match(description, @"\{LINK#S(\d+)\}");
                                    if (depot != null && link.Success)
                                    {
                                        int id = int.Parse(link.Groups[1].Value);
                                        var depotSkills = depot["skills"] as JArray;
                                        if (depotSkills != null && depotSkills.Count > 0 && (int)depotSkills[0] == id) return "auto";
                                        if (depotSkills != null && depotSkills.Count > 1 && (int)depotSkills[1] == id) return "skill";
                                        if (depot["energySkill"] != null && (int)depot["energySkill"] == id) return "burst";
                                    }
                                    if (description.Contains(auto)) return "auto";
                                    if (description.Contains(skill)) return "skill";
                                    return "burst";
                                }

                                var constellationTalents = talents.Where(entry => entry.Value<string>("icon")?.Contains(name) == true).ToList();
                                const3Description = Mappings[constellationTalents.ElementAt(2)["descTextMapHash"].ToString()].ToString();
                                const5Description = Mappings[constellationTalents.ElementAt(4)["descTextMapHash"].ToString()].ToString();

                                value.Add("ConstellationOrder", new JArray(RaisedTalent(const3Description), RaisedTalent(const5Description)));

                                value.Add("Element", new JArray(GetElementFromID(characterID)));
                            }

                            var weaponArchetype = character["weaponType"].ToString();
                            WeaponType weaponType;
                            if (weaponArchetype.Contains("SWORD_ONE_HAND")) weaponType = WeaponType.Sword;
                            else if (weaponArchetype.Contains("CLAYMORE")) weaponType = WeaponType.Claymore;
                            else if (weaponArchetype.Contains("POLE")) weaponType = WeaponType.Polearm;
                            else if (weaponArchetype.Contains("BOW")) weaponType = WeaponType.Bow;
                            else if (weaponArchetype.Contains("CATALYST")) weaponType = WeaponType.Catalyst;
                            else throw new IndexOutOfRangeException($"{name} uses unknown weapon type {weaponArchetype}");

                            value.Add("WeaponType", (int)weaponType);

                            // Replace a saved entry only when the rebuilt one differs.
                            bool existed = newData.TryGetValue(nameKey, out var existing);
                            if (!existed || !JToken.DeepEquals(existing, value))
                            {
                                newData[nameKey] = value;
                                if (existed) refreshed.Add(nameKey);
                                if (status != UpdateStatus.Fail) status = UpdateStatus.Success;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn("Problem when generating character information for {0}", name);
                        Logger.Warn(ex);
                        // A broken Traveler entry fails the update, so the saved table is kept as it was.
                        if (isTraveler) status = UpdateStatus.Fail;
                    }
                });

                string GetConstellationNameFromId(int targetID)
                {
                    foreach (var constellation in from constellation in constellations
                                                  where (((int)constellation["avatarId"]) == targetID)
                                                  select constellation)
                    {
                        return Mappings[constellation["avatarConstellationBeforTextMapHash"].ToString()].ToString();
                    }

                    return "";
                }

                string GetElementFromID(int targetID)
                {
                    foreach (var element in from constellation in constellations
                                            where (((int)constellation["avatarId"]) == targetID)
                                            select constellation)
                    {
                        return Mappings[element["avatarVisionBeforTextMapHash"].ToString()].ToString().ToLower();
                    }
                    return "";
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex);
                status = UpdateStatus.Fail;
            }

            // Validate the new data before saving
            if (status == UpdateStatus.Success)
            {
                if (ValidateCharacterData(newData))
                {
                    Logger.Info("Character data validation passed. Saving {0} characters.", newData.Count);
                    if (refreshed.Count > 0)
                        Logger.Info("Refreshed {0} existing character {1}: {2}", refreshed.Count, refreshed.Count == 1 ? "entry" : "entries", string.Join(", ", refreshed));
                    SaveJsonToFile(JsonConvert.SerializeObject(new SortedDictionary<string, JObject>(newData)), CharactersJson);
                }
                else
                {
                    Logger.Error("Character data validation failed. Keeping existing data.");
                    status = UpdateStatus.Fail;
                }
            }

            return status;
        }

        private bool ValidateCharacterData(ConcurrentDictionary<string, JObject> data)
        {
            // Sanity checks to prevent saving corrupt/empty data
            if (data == null || data.Count == 0)
            {
                Logger.Error("Validation failed: Character data is null or empty");
                return false;
            }

            // Expect at least 50 characters (as of 6.5.0 there are 90+)
            if (data.Count < 50)
            {
                Logger.Error("Validation failed: Only {0} characters found (expected at least 50)", data.Count);
                return false;
            }

            // Check that critical characters exist (sanity check for complete data)
            string[] criticalCharacters = { "traveler", "amber", "kaeya", "lisa" };
            foreach (var charKey in criticalCharacters)
            {
                if (!data.ContainsKey(charKey))
                {
                    Logger.Error("Validation failed: Missing critical character '{0}'", charKey);
                    return false;
                }
            }

            // Validate structure of a sample character
            foreach (var kvp in data.Take(5))
            {
                var charData = kvp.Value;
                if (!charData.ContainsKey("GOOD") ||
                    !charData.ContainsKey("Element") ||
                    !charData.ContainsKey("WeaponType"))
                {
                    Logger.Error("Validation failed: Character '{0}' missing required fields", kvp.Key);
                    return false;
                }

                // Check ConstellationOrder exists (except for traveler which has element-specific)
                if (kvp.Key != "traveler" && !charData.ContainsKey("ConstellationOrder"))
                {
                    Logger.Error("Validation failed: Character '{0}' missing ConstellationOrder", kvp.Key);
                    return false;
                }
            }

            Logger.Debug("Character data validation passed: {0} characters, all checks OK", data.Count);
            return true;
        }

        private UpdateStatus UpdateArtifacts(bool force)
        {
            var status = UpdateStatus.Skipped;

            // Load existing data (or empty dict if file doesn't exist or force mode)
            var data = force
                ? new ConcurrentDictionary<string, JObject>()
                : JToken.Parse(LoadJsonFromFile(ArtifactsJson)).ToObject<ConcurrentDictionary<string, JObject>>();

            var newData = new ConcurrentDictionary<string, JObject>(data);

            var artifactDisplays = JArray.Parse(LoadJsonFromURLAsync(ArtifactsDisplayItemURL)).ToObject<List<JObject>>();
            artifactDisplays.RemoveAll(a => a.TryGetValue("icon", out var icon) && !icon.ToString().Contains("RelicIcon"));

            var codex = JArray.Parse(LoadJsonFromURLAsync(ArtifactsCodex)).ToObject<List<JObject>>();
            var sets = JArray.Parse(LoadJsonFromURLAsync(ArtifactSetConfig)).ToObject<List<JObject>>();

            artifactDisplays.AsParallel().ForAll(artifactDisplay =>
            {
                if (Mappings.ContainsKey(artifactDisplay["nameTextMapHash"].ToString()))
                {
                    string setName = Mappings[artifactDisplay["nameTextMapHash"].ToString()];                  // Archaic Petra
                    try
                    {
                        var setNamePascalCase = CultureInfo.GetCultureInfo("en").TextInfo.ToTitleCase(setName); // Archaic Petra
                        var setNameGOOD = Regex.Replace(setNamePascalCase, @"[\W]", string.Empty);              // ArchaicPetra
                        var setNameKey = setNameGOOD.ToLower();                                                 // archaicpetra
                        var setNameNormalized = setName;
                        var setID = (int)artifactDisplay["param"];

                        if (!newData.ContainsKey(setNameKey))
                        {
                            foreach (var set in codex)
                            {
                                var artifacts = new JObject();

                                if ((int)set["suitId"] == setID)
                                {
                                    var artifactIDs = new Dictionary<string, JToken>()
                                    {
                                        { "flower", set["flowerId"]},
                                        { "plume", set["leatherId"] },
                                        { "sands" , set["sandId"] },
                                        { "goblet", set["cupId"] },
                                        { "circlet", set["capId"] },
                                    };
                                    
                                    foreach (var artifact in sets.Where(s => artifactIDs.Values.Contains((int)s["id"])))
                                    {
                                        var slot = artifactIDs.First(x => x.Value != null && (int)x.Value == (int)artifact["id"]).Key;
                                        var artifactName = Mappings[artifact["nameTextMapHash"].ToString()];                                  // Goblet of the Sojourner
                                        string artifactNamePascalCase = CultureInfo.GetCultureInfo("en").TextInfo.ToTitleCase(artifactName);  // Goblet Of The Sojourner
                                        string artifactNameGOOD = Regex.Replace(artifactNamePascalCase, @"[\W]", string.Empty);               // GobletOfTheSojourner
                                        string artifactNormalized = artifactNameGOOD.ToLower();                                               // gobletofthesojourner

                                        artifacts.Add(slot, new JObject
                                        {
                                            { "artifactName", artifactName },
                                            { "GOOD", artifactNameGOOD },
                                            { "normalizedName", artifactNormalized },
                                        });
                                    }
                                }

                                if (artifacts.Count < 1) continue;
                                var value = new JObject
                                {
                                    { "setName", setName },
                                    { "GOOD", setNameGOOD },
                                    { "normalizedName", setNameGOOD.ToLower() },
                                    { "artifacts", artifacts }
                                };
                                if (newData.TryAdd(setNameKey, value) && status != UpdateStatus.Fail) status = UpdateStatus.Success;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Error("An error was encountered when gathering information for the artifact set {0}", setName);
                        Logger.Error(ex);
                        status = UpdateStatus.Fail;
                    }
                }
            });

            // Validate the new data before saving
            if (status == UpdateStatus.Success)
            {
                if (ValidateArtifactData(newData))
                {
                    Logger.Info("Artifact data validation passed. Saving {0} artifact sets.", newData.Count);
                    SaveJsonToFile(JsonConvert.SerializeObject(new SortedDictionary<string, JObject>(newData)), ArtifactsJson);
                }
                else
                {
                    Logger.Error("Artifact data validation failed. Keeping existing data.");
                    status = UpdateStatus.Fail;
                }
            }

            return status;
        }

        private bool ValidateArtifactData(ConcurrentDictionary<string, JObject> data)
        {
            if (data == null || data.Count == 0)
            {
                Logger.Error("Validation failed: Artifact data is null or empty");
                return false;
            }

            // Expect at least 30 artifact sets (as of 6.5.0 there are 40+)
            if (data.Count < 30)
            {
                Logger.Error("Validation failed: Only {0} artifact sets found (expected at least 30)", data.Count);
                return false;
            }

            // Check that critical artifact sets exist
            string[] criticalSets = { "gladiatorsfinale", "wandererstroupe", "noblesseoblige" };
            foreach (var setKey in criticalSets)
            {
                if (!data.ContainsKey(setKey))
                {
                    Logger.Error("Validation failed: Missing critical artifact set '{0}'", setKey);
                    return false;
                }
            }

            // Validate structure of a sample set
            foreach (var kvp in data.Take(3))
            {
                var setData = kvp.Value;
                if (!setData.ContainsKey("GOOD") ||
                    !setData.ContainsKey("artifacts"))
                {
                    Logger.Error("Validation failed: Artifact set '{0}' missing required fields", kvp.Key);
                    return false;
                }
            }

            Logger.Debug("Artifact data validation passed: {0} sets, all checks OK", data.Count);
            return true;
        }

        private UpdateStatus UpdateWeapons(bool force)
        {
            var status = UpdateStatus.Skipped;

            // Load existing data (or empty dict if file doesn't exist or force mode)
            var data = force
                ? new ConcurrentDictionary<string, string>()
                : JToken.Parse(LoadJsonFromFile(WeaponsJson)).ToObject<ConcurrentDictionary<string, string>>();

            var newData = new ConcurrentDictionary<string, string>(data);

            try
            {
                List<JObject> weapons = JArray.Parse(LoadJsonFromURLAsync(WeaponsURL)).ToObject<List<JObject>>();

                weapons.AsParallel().ForAll(weapon =>
                {
                    try
                    {
                        if (Mappings.ContainsKey(weapon["nameTextMapHash"].ToString()))
                        {
                            var name = Mappings[weapon["nameTextMapHash"].ToString()];
                            string PascalCase = CultureInfo.GetCultureInfo("en").TextInfo.ToTitleCase(name); // Dull Blade
                            string nameGOOD = Regex.Replace(PascalCase, @"[\W]", string.Empty);              // DullBlade
                            string nameKey = nameGOOD.ToLower();                                             // dullblade

                            if (newData.TryAdd(nameKey, nameGOOD)) status = UpdateStatus.Success;
                        }
                        else Logger.Warn("Weapon hash {0} not found in Mappings. It's likely unreleased.", weapon["nameTextMapHash"].ToString());
                    }
                    catch (Exception ex) { Logger.Warn(ex, weapon["nameTextMapHash"].ToString()); }
                });
            }
            catch (Exception ex)
            {
                Logger.Warn(ex);
                status = UpdateStatus.Fail;
            }

            // Validate the new data before saving
            if (status == UpdateStatus.Success)
            {
                if (ValidateWeaponData(newData))
                {
                    Logger.Info("Weapon data validation passed. Saving {0} weapons.", newData.Count);
                    SaveJsonToFile(JsonConvert.SerializeObject(new SortedDictionary<string, string>(newData)), WeaponsJson);
                }
                else
                {
                    Logger.Error("Weapon data validation failed. Keeping existing data.");
                    status = UpdateStatus.Fail;
                }
            }

            return status;
        }

        private bool ValidateWeaponData(ConcurrentDictionary<string, string> data)
        {
            if (data == null || data.Count == 0)
            {
                Logger.Error("Validation failed: Weapon data is null or empty");
                return false;
            }

            // Expect at least 100 weapons (as of 6.5.0 there are 150+)
            if (data.Count < 100)
            {
                Logger.Error("Validation failed: Only {0} weapons found (expected at least 100)", data.Count);
                return false;
            }

            // Check that critical weapons exist
            string[] criticalWeapons = { "dullblade", "silversword", "beginnersprotector" };
            foreach (var weaponKey in criticalWeapons)
            {
                if (!data.ContainsKey(weaponKey))
                {
                    Logger.Error("Validation failed: Missing critical weapon '{0}'", weaponKey);
                    return false;
                }
            }

            Logger.Debug("Weapon data validation passed: {0} weapons, all checks OK", data.Count);
            return true;
        }

        private UpdateStatus UpdateMaterials(bool force)
        {
            var status = UpdateStatus.Skipped;

            var materialCategories = new List<string>
            {
                "MATERIAL_EXP_FRUIT",
                "MATERIAL_AVATAR_MATERIAL",
                "MATERIAL_EXCHANGE",
                "MATERIAL_WOOD",
                "MATERIAL_FISH_BAIT",
                "MATERIAL_WEAPON_EXP_STONE",
            };

            // Load existing data (or empty dict if file doesn't exist or force mode)
            var data = force
                ? new ConcurrentDictionary<string, string>()
                : JToken.Parse(LoadJsonFromFile(MaterialsJson)).ToObject<ConcurrentDictionary<string, string>>();

            var newData = new ConcurrentDictionary<string, string>(data);

            var materials = JArray.Parse(LoadJsonFromURLAsync(MaterialsURL)).ToObject<List<JObject>>();
            materials.RemoveAll(material => !(material.TryGetValue("materialType", out var materialType) && materialCategories.Contains(materialType.ToString())));

            materials.AsParallel().ForAll(material =>
            {
                try
                {
                    JToken jToken = material["nameTextMapHash"];
                    if (Mappings.TryGetValue(jToken.ToString(), out var name))
                    {
                        var PascalCase = CultureInfo.GetCultureInfo("en").TextInfo.ToTitleCase(name);
                        var nameGood = Regex.Replace(PascalCase, @"[\W]", string.Empty);
                        var nameKey = nameGood.ToLower();

                        if (newData.TryAdd(nameKey, nameGood) && status != UpdateStatus.Fail) status = UpdateStatus.Success;
                    }
                    else
                    {
                        Logger.Warn("Material hash {0} not found in Mappings.", material["nameTextMapHash"].ToString());
                    }
                }
                catch (Exception ex) { Logger.Warn(ex); }
            });

            // Validate the new data before saving
            if (status == UpdateStatus.Success)
            {
                if (ValidateMaterialData(newData))
                {
                    Logger.Info("Material data validation passed. Saving {0} materials.", newData.Count);
                    SaveJsonToFile(JsonConvert.SerializeObject(new SortedDictionary<string, string>(newData)), MaterialsJson);
                }
                else
                {
                    Logger.Error("Material data validation failed. Keeping existing data.");
                    status = UpdateStatus.Fail;
                }
            }

            return status;
        }

        private bool ValidateMaterialData(ConcurrentDictionary<string, string> data)
        {
            if (data == null || data.Count == 0)
            {
                Logger.Error("Validation failed: Material data is null or empty");
                return false;
            }

            // Expect at least 50 materials (as of 6.5.0 there are 100+)
            if (data.Count < 50)
            {
                Logger.Error("Validation failed: Only {0} materials found (expected at least 50)", data.Count);
                return false;
            }

            Logger.Debug("Material data validation passed: {0} materials, all checks OK", data.Count);
            return true;
        }

        private string LoadJsonFromFile(string fileName)
        {
            lock (this)
            {
                try
                {
                    using (StreamReader file = File.OpenText(ListsDir + fileName))
                    using (JsonTextReader reader = new JsonTextReader(file))
                    {
                        return JToken.ReadFrom(reader).ToString();
                    }
                }
                catch (Exception)
                {
                    File.Create(ListsDir + fileName).Close();
                    return "{}";
                }
            }
        }

        private bool SaveJsonToFile(string json, string fileName)
        {
            lock (this)
            {
                try
                {
                    using (StreamWriter file = new StreamWriter(ListsDir + fileName))
                    using (JsonTextWriter writer = new JsonTextWriter(file))
                    {
                        writer.Formatting = Formatting.Indented;
                        JToken.Parse(json).WriteTo(writer);
                    }
                    return true;
                }
                catch (Exception ex) { Logger.Warn(ex); return false; }
            }
        }

        private string ConvertToGOOD(string text)
        {
            foreach (Match match in Regex.Matches(text, @"&#\d*;"))
            {
                if (int.TryParse(Regex.Replace(match.Value, @"\D", string.Empty), out int dec))
                    text = text.Replace(match.Value, Char.ToString(Convert.ToChar(dec)));

                else
                    Logger.Warn("Failed to parse decimal value {0} from string {1}", match.Value, text);
            }
            var pascal = CultureInfo.GetCultureInfo("en-US").TextInfo.ToTitleCase(text);
            return Regex.Replace(pascal, @"[\W]", string.Empty);
        }
    }

    public enum ListType
    {
        Characters,
        Weapons,
        Artifacts,
        CharacterDevelopmentItems,
        Materials,
    }

    public enum UpdateStatus
    {
        Fail,
        Skipped,
        Success,
    }
}
