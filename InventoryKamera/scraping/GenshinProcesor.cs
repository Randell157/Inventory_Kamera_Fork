using Accord.Imaging;
using Accord.Imaging.Filters;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Tesseract;

namespace InventoryKamera
{
    public static class GenshinProcesor
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		private const int numEngines = 8;

		private static readonly string tesseractDatapath = $".\\tessdata";
		private static readonly string tesseractLanguage = "genshin_fast_09_04_21";

		internal static Dictionary<string, string> Stats = new Dictionary<string, string>
		{
			["hp"] = "hp",
			["hp%"] = "hp_",
			["atk"] = "atk",
			["atk%"] = "atk_",
			["def"] = "def",
			["def%"] = "def_",
			["energyrecharge"] = "enerRech_",
			["elementalmastery"] = "eleMas",
			["healingbonus"] = "heal_",
			["critrate"] = "critRate_",
			["critdmg"] = "critDMG_",
			["physicaldmgbonus"] = "physical_dmg_",
		};

		internal static readonly List<string> gearSlots = new List<string>
		{
			"flower",
			"plume",
			"sands",
			"goblet",
			"circlet",
		};

		private static readonly List<string> elements = new List<string>
		{
			"pyro",
			"hydro",
			"dendro",
			"electro",
			"anemo",
			"cryo",
			"geo",
		};

		internal static readonly HashSet<string> enhancementMaterials = new HashSet<string>
		{
			"enhancementore",
			"fineenhancementore",
			"mysticenhancementore",
			"sanctifyingunction",
			"sanctifyingessence",
		};

		internal static ConcurrentBag<TesseractEngine> engines;

		internal static Dictionary<string, string> Weapons, DevItems, Materials, Elements;

		internal static Dictionary<string, JObject> Characters, Artifacts;

		static GenshinProcesor()
        {
            InitEngines();

			ReloadData();

			Elements = new Dictionary<string, string>();
			foreach (var element in elements)
			{
				Stats.Add($"{element.ToLower()}dmgbonus", $"{element.ToLower()}_dmg_");  // ["anemodmgbonus"] = "anemo_dmg_"
				Elements.Add(element, char.ToUpper(element[0]) + element.Substring(1));
			}

			Logger.Info("Scraper initialized");
        }

		internal static void ReloadData()
        {
			var listManager = new DatabaseManager();

			if (listManager.TablesMissing)
			{
				// A new install before its first download (or after a failed one): empty lists keep the
				// window working; the main window downloads the tables and calls this again.
				Logger.Warn("Lookup tables are missing; starting with empty lists until they are downloaded");
				Characters = new Dictionary<string, JObject>();
				AddMannequins(Characters);
				Artifacts = new Dictionary<string, JObject>();
				Weapons = new Dictionary<string, string>();
				DevItems = new Dictionary<string, string>();
				Materials = new Dictionary<string, string>();
				return;
			}

			Characters = listManager.LoadCharacters();
			AddMannequins(Characters);
			Artifacts = listManager.LoadArtifacts();
			Weapons = listManager.LoadWeapons();
			DevItems = listManager.LoadDevItems();
			Materials = listManager.LoadMaterials();

		}

		// Mannequins are playable characters whose names the player chooses. Genshin Optimizer
		// doesn't support them, so the character scan skips them, but it needs entries to
		// recognize their custom names. The game data has none, so they're added in memory here.
		// (This used to edit characters.json as text and restart the whole scan.)
		internal static void AddMannequins(Dictionary<string, JObject> characters)
		{
			foreach (var good in new[] { "Manequin1", "Manequin2" })
			{
				string key = good.ToLower();
				if (characters.ContainsKey(key)) continue;
				characters[key] = new JObject
				{
					["GOOD"] = good,
					["ConstellationName"] = new JArray("Mannequin: skipped by the scan, Genshin Optimizer doesn't support mannequins"),
					["ConstellationOrder"] = new JArray("burst", "skill"),
					["Element"] = new JArray("anemo", "geo", "electro", "dendro", "hydro", "pyro", "cryo"),
					["WeaponType"] = 0,
				};
			}
		}

		internal static void UpdateCharacterName(string target, string name)
        {
			target = target.ConvertToGood().ToLower();
			name = name.ConvertToGood().ToLower();

			if (target == name) return;

			if (Characters.TryGetValue(name, out _))
			{
				Logger.Error("{0} already exists as a character in the game. " +
					"This may wind up confusing Kamera when connecting items for {1}.", name, target);
			}

            if (Characters.TryGetValue(target, out _))
			{
				Characters[target]["CustomName"] = name;
				Logger.Info("Internally set {0} custom name to {1}", target, Characters[target]["CustomName"]);
			}
			else throw new KeyNotFoundException($"Could not find '{target}' entry in characters.json");
		}

		internal static void AssignTravelerName(string name)
		{
			bool fromGame = string.IsNullOrWhiteSpace(name);
			name = fromGame ? CharacterScraper.ScanMainCharacterName() : name.ToLower();
			if (!string.IsNullOrWhiteSpace(name))
			{
				if (fromGame) TravelerHint.Remember(name);   // shown in the empty Traveler box after the scan
				UpdateCharacterName("traveler", name);
				UserInterface.SetMainCharacterName(name);
			}
			else
			{
				UserInterface.AddError("Could not parse Traveler's username");
			}
		}

		#region OCR

		private static void InitEngines()
		{
			engines = new ConcurrentBag<TesseractEngine>();
			try
			{
				for (int i = 0; i < numEngines; i++)
				{
					engines.Add(new TesseractEngine(tesseractDatapath, tesseractLanguage, EngineMode.LstmOnly));
				}
			}
			catch (Exception ex)
			{
				Logger.Error(ex, "Failed to initialize Tesseract engines.");
				throw;
			}
		}

		internal static void RestartEngines()
		{
			
			if (engines is null) engines = new ConcurrentBag<TesseractEngine>();
			lock (engines)
			{
				while (!engines.IsEmpty)
				{
					if (engines.TryTake(out TesseractEngine e))
						e.Dispose();
				}

				for (int i = 0; i < numEngines; i++)
				{
					engines.Add(new TesseractEngine(tesseractDatapath, tesseractLanguage, EngineMode.LstmOnly));
				}
			}
			Logger.Debug("{numEngines} Engines restarted", numEngines);
		}

		/// <summary> Use Tesseract OCR to find words on picture to string </summary>
		internal static string AnalyzeText(Bitmap bitmap, PageSegMode pageMode = PageSegMode.SingleLine, bool numbersOnly = false)
		{
			string text = "";
			TesseractEngine e;
			while (!engines.TryTake(out e)) { Thread.Sleep(10); }

			// Engines are pooled and reused. Always set the whitelist (empty = all characters) so a
			// numbers-only read can't leak into the next caller, and always return the engine, even
			// on error, so the pool can't run dry and freeze the scan.
			// (Adapted from dmitry-shishkin/Inventory_Kamera 1.4.11, MIT.)
			try
			{
				e.SetVariable("tessedit_char_whitelist", numbersOnly ? "0123456789" : "");
				using (var page = e.Process(bitmap, pageMode))
				{
					using (var iter = page.GetIterator())
					{
						iter.Begin();
						do
						{
							text += iter.GetText(PageIteratorLevel.TextLine);
						}
						while (iter.Next(PageIteratorLevel.TextLine));
					}
				}
			}
			finally
			{
				engines.Add(e);
			}

			return text;
		}

		#endregion OCR

		#region Check valid parameters

		internal static bool IsValidSetName(string setName)
		{
			if (Artifacts.TryGetValue(setName, out var _) || Artifacts.TryGetValue(setName.ToLower(), out var _)) return true;
			foreach (var artifactSet in Artifacts.Values)
				foreach (var field in artifactSet)
					if (field.ToString() == setName) return true;
                
			return false;
		}

		internal static bool IsValidStat(string stat)
		{
			return Stats.ContainsValue(stat);
		}

		internal static bool IsValidSlot(string gearSlot)
		{
			return gearSlots.Contains(gearSlot);
		}

		internal static bool IsValidCharacter(string character)
		{
			return character.Contains("Traveler") || character == "Wanderer" || character == "Manequin1" || character == "Manequin2" || Characters.ContainsKey(character.ToLower());
		}

		// A custom name (Traveler, Wanderer, mannequins) is a problem only when it is another
		// character's name; the box's own character (ownKey, e.g. "wanderer") never counts.
		internal static bool NameBelongsToAnotherCharacter(string name, string ownKey)
		{
			if (string.IsNullOrWhiteSpace(name)) return false;
			var key = name.ConvertToGood().ToLower();
			return key != ownKey && Characters.ContainsKey(key);
		}

		internal static bool IsValidElement(string element)
		{
			return Elements.ContainsValue(element) || Elements.ContainsKey(element.ToLower());
		}

		internal static bool IsValidWeapon(string weapon)
		{
			return Weapons.ContainsValue(weapon) || Weapons.ContainsKey(weapon.ToLower());
		}

		#endregion Check valid parameters

		#region Element Searching

		internal static string FindClosestGearSlot(string input)
		{
			foreach (var slot in gearSlots)
			{
				if (input.Contains(slot))
				{
					return slot;
				}
			}
			return input;
		}

		internal static string FindClosestStat(string stat, int minConfidence = 90)
		{
			return FindClosestInDict(source: stat, targets: Stats, minConfidence: minConfidence);
		}

		internal static string FindElementByName(string name, int minConfidence = 90)
		{
			return FindClosestInDict(source: name, targets: Elements, minConfidence: minConfidence);
		}

		internal static string FindClosestWeapon(string name, int maxEdits = 90)
		{
			return FindClosestInDict(source: name, targets: Weapons, minConfidence: maxEdits);
		}
		
		internal static string FindClosestArtifactSetFromArtifactName(string name, int minConfidence = 90)
		{
			if (string.IsNullOrWhiteSpace(name)) return "";
			string closestMatch = null;
			double highestConfidence = 0;


            foreach (var artifactSet in Artifacts)
            {
                string currentSet = artifactSet.Value["GOOD"].ToString();

                foreach (var slot in artifactSet.Value["artifacts"].Values())
                {
                    string artifactName = slot["normalizedName"].ToString();
                    if (artifactName == name) return currentSet;

					double artifactSimilarity = StringSimilarity(name, artifactName);

					if ( artifactSimilarity > minConfidence && artifactSimilarity > highestConfidence)
					{
						highestConfidence = artifactSimilarity;
						closestMatch = currentSet;
					}
				}
			}

            return closestMatch;
		}

		internal static string FindClosestCharacterName(string name, int minConfidence = 90)
		{
			var temp = new Dictionary<string, JObject>();
			foreach (var character in Characters)
			{
				if (character.Value.TryGetValue("CustomName", out var CustomName)) temp.Add(((string)CustomName), character.Value);
				else temp.Add(character.Key, character.Value);
			}
			var n = FindClosestInDict(source: name, targets: temp, minConfidence: minConfidence);

			// The name area can cut off a long name's last letter, and OCR then misreads the
			// half-visible letter (Kaedehara Kazuh -> "kaedeharakazul"). Try once without it. A
			// shortened name still has to fit exactly one character (or pass the fuzzy match).
			if (string.IsNullOrWhiteSpace(n) && name != null && name.Length > 4)
			{
				n = FindClosestInDict(source: name.Substring(0, name.Length - 1), targets: temp, minConfidence: minConfidence);
				if (!string.IsNullOrWhiteSpace(n)) Logger.Debug("Matched {0} as {1} without its last letter (likely cut off)", name, n);
			}

            return n;
		}

		internal static string FindClosestDevelopmentName(string name, int minConfidence = 90)
		{
			return FindClosestInDict(source: name, targets: DevItems, minConfidence: minConfidence);
		}

		internal static string FindClosestMaterialName(string name, int minConfidence = 90)
		{
			return FindClosestInDict(source: name, targets: Materials, minConfidence: minConfidence);
		}

		private static string FindClosestInDict(string source, Dictionary<string, string> targets, int minConfidence)
		{
			if (string.IsNullOrWhiteSpace(source)) return "";
			if (targets.TryGetValue(source, out string value)) return value;

			HashSet<string> keys = new HashSet<string>(targets.Keys);

			if (keys.Where(key => key.Contains(source)).Count() == 1) return targets[keys.First(key => key.Contains(source))];

			source = FindClosestInList(source, keys, minConfidence);

			return targets.TryGetValue(source, out value) ? value : source;
		}

		private static string FindClosestInDict(string source, Dictionary<string, JObject> targets, int minConfidence)
		{
			if (string.IsNullOrWhiteSpace(source)) return "";
			if (targets.TryGetValue(source, out JObject value)) return (string)value["GOOD"];

			HashSet<string> keys = new HashSet<string>(targets.Keys);

			if (keys.Where(key => key.Contains(source)).Count() == 1) return (string)targets[keys.First(key => key.Contains(source))]["GOOD"];

			source = FindClosestInList(source, keys, minConfidence);

			return targets.TryGetValue(source, out value) ? (string)value["GOOD"] : source;
		}

		private static string FindClosestInList(string source, HashSet<string> targets, double minConfidence)
		{
			if (targets.Contains(source)) return source;
			if (string.IsNullOrWhiteSpace(source)) return null;

			string mostSimilarString = "";
			double mostSimilarValue = 0;

			foreach (var target in targets)
			{
                double similarityValue = StringSimilarity(source, target);

				if (similarityValue > minConfidence && similarityValue > mostSimilarValue)
				{
					mostSimilarValue = similarityValue;
					mostSimilarString = target;
				}
			}

			if (!string.IsNullOrWhiteSpace(mostSimilarString) && !targets.Contains("critrate"))	// Only print this statement when not looking to match for a closest stat
				Logger.Debug("Most similar string found for {0} as {1} ({2}%)", source, mostSimilarString, mostSimilarValue);

			return mostSimilarString;
		}

		private static int LevenshteinDistance(string s1, string s2)
		{
            int m = s1.Length;
            int n = s2.Length;
            int[,] dp = new int[m + 1, n + 1];

            for (int i = 0; i <= m; i++)
            {
                for (int j = 0; j <= n; j++)
                {
                    if (i == 0)
                    {
                        dp[i, j] = j;
                    }
                    else if (j == 0)
                    {
                        dp[i, j] = i;
                    }
                    else if (s1[i - 1] == s2[j - 1])
                    {
                        dp[i, j] = dp[i - 1, j - 1];
                    }
                    else
                    {
                        dp[i, j] = 1 + Math.Min(Math.Min(dp[i - 1, j], dp[i, j - 1]), dp[i - 1, j - 1]);
                    }
                }
            }

            return dp[m, n];
        }

        private static double StringSimilarity(string s1, string s2)
        {
            int distance = LevenshteinDistance(s1, s2);
            int maxLength = Math.Max(s1.Length, s2.Length);
            double similarity = 1.0 - (distance / (double)maxLength);
            return similarity * 100.0;
        }

        #endregion Element Searching

        #region Image Operations

        internal static Bitmap ResizeImage(System.Drawing.Image image, int width, int height)
		{
			var destRect = new Rectangle(0, 0, width, height);
			var destImage = new Bitmap(width, height);

			destImage.SetResolution(image.HorizontalResolution, image.VerticalResolution);

			using (var graphics = Graphics.FromImage(destImage))
			{
				graphics.CompositingMode = CompositingMode.SourceCopy;
				graphics.CompositingQuality = CompositingQuality.HighQuality;
				graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
				graphics.SmoothingMode = SmoothingMode.HighQuality;
				graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

				using (var wrapMode = new ImageAttributes())
				{
					wrapMode.SetWrapMode(WrapMode.TileFlipXY);
					graphics.DrawImage(image, destRect, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, wrapMode);
				}
			}

			return destImage;
		}

		internal static Bitmap ScaleImage(System.Drawing.Image image, double factor)
		{
			return ResizeImage(image, (int)( image.Width * factor ), (int)( image.Height * factor ));
		}

		internal static bool CompareColors(Color a, Color b)
		{
			int[] diff = new int[3];
			diff[0] = Math.Abs(a.R - b.R);
			diff[1] = Math.Abs(a.G - b.G);
			diff[2] = Math.Abs(a.B - b.B);

			return diff[0] < 10 && diff[1] < 10 && diff[2] < 10;
		}

		internal static Color ClosestColor(List<Color> colors, ImageStatistics color)
		{
			var c2 = Color.FromArgb((int)color.Red.Mean, (int)color.Green.Mean, (int)color.Blue.Mean);
			var diff = colors.Select(x => new { Value = x, Diff = GetColorDifference(x, c2) }).ToList();

			foreach (var c in colors)
            {
                if (CompareColors(c, c2)) return c;
            }

            return diff.Find(x=> x.Diff == diff.Min(y=>y.Diff)).Value;
		}

        private static int GetColorDifference(Color c, Color c2)
        {
			int r = c.R - c2.R, g = c.G - c2.G, b = c.B - c2.B;
			return r*r + g*g + b*b;
		}

        internal static Bitmap ConvertToGrayscale(Bitmap bitmap)
		{
			return new Grayscale(0.2125, 0.7154, 0.0721).Apply(bitmap);
		}

		internal static void SetContrast(double contrast, ref Bitmap bitmap)
		{
			new ContrastCorrection((int)contrast).ApplyInPlace(bitmap);
		}

		internal static void SetGamma(double red, double green, double blue, ref Bitmap bitmap)
		{
			Bitmap temp = bitmap;
			Bitmap bmap = (Bitmap)temp.Clone();
			Color c;
			byte[] redGamma = CreateGammaArray(red);
			byte[] greenGamma = CreateGammaArray(green);
			byte[] blueGamma = CreateGammaArray(blue);
			for (int i = 0; i < bmap.Width; i++)
			{
				for (int j = 0; j < bmap.Height; j++)
				{
					c = bmap.GetPixel(i, j);
					bmap.SetPixel(i, j, Color.FromArgb(redGamma[c.R],
					   greenGamma[c.G], blueGamma[c.B]));
				}
			}
			bitmap = (Bitmap)bmap.Clone();
		}

		private static byte[] CreateGammaArray(double color)
		{
			byte[] gammaArray = new byte[256];
			for (int i = 0; i < 256; ++i)
			{
				gammaArray[i] = (byte)Math.Min(255,
		(int)( ( 255.0 * Math.Pow(i / 255.0, 1.0 / color) ) + 0.5 ));
			}
			return gammaArray;
		}

		internal static void SetInvert(ref Bitmap bitmap)
		{
			new Invert().ApplyInPlace(bitmap);
		}

		internal static void SetBrightness(int brightness, ref Bitmap bitmap)
		{
			if (brightness < -255) brightness = -255;
			if (brightness > 255) brightness = 255;

			Bitmap temp = bitmap;
			Bitmap bmap = (Bitmap)temp.Clone();
			Color c;
			for (int i = 0; i < bmap.Width; i++)
			{
				for (int j = 0; j < bmap.Height; j++)
				{
					c = bmap.GetPixel(i, j);
					int cR = c.R + brightness;
					int cG = c.G + brightness;
					int cB = c.B + brightness;

					if (cR < 0) cR = 1;
					if (cR > 255) cR = 255;

					if (cG < 0) cG = 1;
					if (cG > 255) cG = 255;

					if (cB < 0) cB = 1;
					if (cB > 255) cB = 255;

					bmap.SetPixel(i, j, Color.FromArgb((byte)cR, (byte)cG, (byte)cB));
				}
			}
			bitmap = (Bitmap)bmap.Clone();
		}

		internal static void SetThreshold(int threshold, ref Bitmap bitmap)
		{
			new Threshold(threshold).ApplyInPlace(bitmap);
		}

		internal static Bitmap CopyBitmap(Bitmap source, Rectangle region)
		{
			ClipToSource(source, ref region);
            return source.Clone(region, source.PixelFormat);

			void ClipToSource(Bitmap s, ref Rectangle r)
			{
				if (r.X + r.Width > source.Width) { r.Width = s.Width - r.X; }
				if (r.Y + r.Height > source.Height) { r.Height = s.Height - r.Y; }
			}
        }

		#endregion Image Operations

		internal static string ConvertToGood(this string text)
		{
            text = text.ToLower();
            var pascal = CultureInfo.GetCultureInfo("en-US").TextInfo.ToTitleCase(text);
            return Regex.Replace(pascal, @"[\W]", string.Empty);
        }

        internal static bool CharacterMatchesElement(string name, string element)
        {
            return !string.IsNullOrWhiteSpace(name.ToLower()) && GetCharactersElements(name.ToLower()).Contains(element.ToLower());
        }

        internal static List<string> GetCharactersElements(string name)
		{
            if (string.IsNullOrWhiteSpace(name.ToLower()))
            {
                return new List<string>();
            }
            else
            {
                if (Characters.TryGetValue(name.ToLower(), out var data))
                {
                    return data["Element"].ToObject<List<string>>();
                }
                else
                {
                    return null;
                }
            }
        }
    }
}