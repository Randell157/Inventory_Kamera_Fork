using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Drawing;
using NLog;
using NLog.Config;
using NLog.Targets;
using System.IO;
using System.Linq;

namespace InventoryKamera.Tests
{
	// 1.9.0 step 4: Primogems, Fates, Starglitter and Stardust from the Wish screen (F3).
	[TestClass]
	public sealed class WishReaderTests
	{
		[TestMethod]
		public void CountsAreDigitsOnly()
		{
			Assert.IsTrue(WishReader.TryParseCount("19789", out int n, out _));
			Assert.AreEqual(19789, n);
			Assert.IsTrue(WishReader.TryParseCount(" 25 \n", out n, out _));
			Assert.AreEqual(25, n);
			Assert.IsTrue(WishReader.TryParseCount("0", out n, out _), "an empty wallet is 0");
			Assert.AreEqual(0, n);
			Assert.IsTrue(WishReader.TryParseCount("1 19", out n, out _), "a space read inside a number");
			Assert.AreEqual(119, n);

			Assert.IsFalse(WishReader.TryParseCount("", out _, out string problem));
			StringAssert.Contains(problem, "nothing");
			Assert.IsFalse(WishReader.TryParseCount(null, out _, out _));
			Assert.IsFalse(WishReader.TryParseCount("19,789", out _, out problem), "the game shows no separators");
			StringAssert.Contains(problem, "digits");
			Assert.IsFalse(WishReader.TryParseCount("l9789", out _, out _), "a letter for a digit");
			Assert.IsFalse(WishReader.TryParseCount("+25", out _, out _));
			Assert.IsFalse(WishReader.TryParseCount("025", out _, out problem), "a stray 0 in front");
			StringAssert.Contains(problem, "zero");
			Assert.IsFalse(WishReader.TryParseCount("12345678", out _, out _), "more digits than any wallet");
			Assert.IsFalse(WishReader.TryParseCount("123456", WishReader.OtherDigits, out _, out problem), "Fates never reach 6 digits");
			StringAssert.Contains(problem, "digits");
			Assert.IsFalse(WishReader.TryParseCount("\u0661\u0662", out _, out _), "other scripts' digits aren't read as numbers");
			Assert.IsFalse(WishReader.TryParseCount(WishReader.CutOff, out _, out problem));
			StringAssert.Contains(problem, "cut off");
			Assert.IsFalse(WishReader.TryParseCount("19789" + WishReader.Disagree + "1978g", out _, out problem));
			StringAssert.Contains(problem, "disagree");
		}

		// A number that runs past its area would be read short ("2580" as "258"), so it isn't read.
		[TestMethod]
		public void TextAtTheRightEdgeCountsAsCutOff()
		{
			using (var mask = new Bitmap(40, 20))
			{
				using (var g = Graphics.FromImage(mask)) g.Clear(Color.White);
				int margin = WishReader.EdgeMargin(1080);
				Assert.IsTrue(margin > 3, "wider than the gap between two digits at 1080p");
				Assert.AreEqual(2 * margin, WishReader.EdgeMargin(2160), "scales with the screen");
				mask.SetPixel(20, 10, Color.Black);
				Assert.IsFalse(WishReader.TouchesRightEdge(mask, margin));
				mask.SetPixel(40 - margin, 10, Color.Black);   // a cut that left a digit-gap's worth of white
				Assert.IsTrue(WishReader.TouchesRightEdge(mask, margin));
				Assert.AreEqual(WishReader.CutOff, WishReader.ReadNumber(mask, margin), "no OCR for a cut-off number");
			}
		}

		[TestMethod]
		public void LookAlikeLettersInTheFreeReadStillAgree()
		{
			Assert.IsTrue(WishReader.SameReading("19789", "19789"));
			Assert.IsTrue(WishReader.SameReading("1050", "lO5O"), "1 as l, 0 as O");
			Assert.IsTrue(WishReader.SameReading("158", "ISB"));
			Assert.IsFalse(WishReader.SameReading("4", "+"), "the + button read as a digit");
			Assert.IsFalse(WishReader.SameReading("19789", "1978"), "a digit lost");
			Assert.IsFalse(WishReader.SameReading("25", "26"));
			Assert.IsFalse(WishReader.SameReading("1", "g"));
		}

		[TestMethod]
		public void OtherScreenShapesAreNotRead()
		{
			Assert.IsTrue(WishReader.IsSixteenByNine(new Size(1920, 1080)));
			Assert.IsTrue(WishReader.IsSixteenByNine(new Size(2560, 1440)));
			Assert.IsTrue(WishReader.IsSixteenByNine(new Size(1366, 768)));
			Assert.IsFalse(WishReader.IsSixteenByNine(new Size(1920, 1200)), "16:10");
			Assert.IsFalse(WishReader.IsSixteenByNine(new Size(3440, 1440)), "21:9");
			using (var screen = new Bitmap(1920, 1200))
			{
				var c = WishReader.Read(screen);   // returns before any OCR
				Assert.AreEqual(WishReader.Banner.Unknown, c.Banner);
				Assert.IsNull(c.Primogems);
				Assert.IsNull(c.Fates);
				Assert.IsNull(c.Starglitter);
				Assert.IsNull(c.Stardust);
			}
		}

		[TestMethod]
		public void BannerLabelsAreTold()
		{
			Assert.AreEqual(WishReader.Banner.Standard, WishReader.ParseBanner("Standard Wi"));
			Assert.AreEqual(WishReader.Banner.Standard, WishReader.ParseBanner("Standard Wish"));
			Assert.AreEqual(WishReader.Banner.Event, WishReader.ParseBanner("Character Event"));
			Assert.AreEqual(WishReader.Banner.Event, WishReader.ParseBanner("Weapon Event W"));
			Assert.AreEqual(WishReader.Banner.Event, WishReader.ParseBanner("Chronicled Wish"));
			Assert.AreEqual(WishReader.Banner.Unknown, WishReader.ParseBanner(""));
			Assert.AreEqual(WishReader.Banner.Unknown, WishReader.ParseBanner("Wish"), "a label that names no banner");
		}

		[TestMethod]
		public void AreasScaleWithTheScreen()
		{
			Assert.AreEqual(Rectangle.FromLTRB(1360, 30, 1790, 66), WishReader.Scale(WishReader.TopStrip, new Size(1920, 1080)));
			Assert.AreEqual(Rectangle.FromLTRB(1813, 40, 2387, 88), WishReader.Scale(WishReader.TopStrip, new Size(2560, 1440)));
		}

		// ---- 1.9.5: numbers found next to their "+" buttons -----------------------------------------------
		// Live scan 16 Dec 2026: 136 primogems were read as 4136 (the star icon) and 0 fates as "+0" (the fate
		// icon), because the counters shrink to the right and the old fixed areas were measured at 19789 and 25.

		// One counter as the game draws it at 1080p, in strip coordinates: [icon] digits [+], ending at plusEnd.
		// Sizes measured on the 13 and 16 Dec screenshots: digits 14 px each, 27 px before the "+", icon 19 px
		// wide 19 px before the digits. Returns the digits' (start, end) and the counter's left end.
		private static (int Start, int End, int Left) AddCounter(System.Collections.Generic.List<WishReader.Run> runs, int plusEnd, int digits)
		{
			int plusStart = plusEnd - 31, end = plusStart - 27, start = end - 14 * digits + 3, iconEnd = start - 19;
			runs.Insert(0, new WishReader.Run(plusStart, plusEnd, 3, 32));
			runs.Insert(0, new WishReader.Run(start, end, 8, 26));
			runs.Insert(0, new WishReader.Run(iconEnd - 19, iconEnd, 4, 20));
			return (start, end, iconEnd - 19 - 12);
		}

		[TestMethod]
		public void EachNumberIsTheDigitsBeforeItsPlusButtonWhateverTheirLength()
		{
			for (int primo = 1; primo <= 7; primo++)
				for (int fates = 1; fates <= 4; fates++)
				{
					var runs = new System.Collections.Generic.List<WishReader.Run>();
					var f = AddCounter(runs, 411, fates);            // the Fate counter's "+" stays put
					var p = AddCounter(runs, f.Left - 14, primo);    // the Primogem counter sits left of it
					runs.Insert(0, new WishReader.Run(1, 34, 21, 35)); // the banner card's "E" key hint
					var picked = WishReader.PickTopNumbers(runs, 1);
					string seen = $"{primo} + {fates} digits: " + string.Join(" ", runs);
					Assert.AreEqual((p.Start, p.End, (string)null), picked[0], seen);
					Assert.AreEqual((f.Start, f.End, (string)null), picked[1], seen);
				}
		}

		[TestMethod]
		public void AnIconOrAGapIsNeverTakenForTheNumber()
		{
			var plusA = new WishReader.Run(212, 243, 3, 32);
			var plusB = new WishReader.Run(380, 411, 3, 32);
			var icon = new WishReader.Run(292, 312, 4, 20);
			var digits = new WishReader.Run(146, 185, 8, 26);

			var noFateDigits = WishReader.PickTopNumbers(new[] { digits, plusA, icon, plusB }, 1);
			Assert.AreEqual(WishReader.NotFound, noFateDigits[1].Problem, "the icon before the + isn't a number");
			Assert.IsNull(noFateDigits[0].Problem, "the other counter is still read");

			var tooFar = WishReader.PickTopNumbers(new[] { new WishReader.Run(100, 140, 8, 26), plusA, new WishReader.Run(330, 345, 8, 26), plusB }, 1);
			Assert.AreEqual(WishReader.NotFound, tooFar[0].Problem, "digits 72 px before the + belong to something else");

			var onePlus = WishReader.PickTopNumbers(new[] { digits, plusA }, 1);
			Assert.IsTrue(onePlus.All(n => n.Problem == WishReader.NotFound), "not the Wish screen's two counters");

			var split = WishReader.PickTopNumbers(new[] { new WishReader.Run(140, 150, 8, 26), new WishReader.Run(160, 185, 8, 26), plusA, new WishReader.Run(334, 349, 8, 26), plusB }, 1);
			Assert.AreEqual((140, 185, (string)null), split[0], "a number split at a wide gap is read whole, never short");

			var atEdge = WishReader.PickTopNumbers(new[] { new WishReader.Run(2, 185, 8, 26), plusA, new WishReader.Run(334, 349, 8, 26), plusB }, 1);
			Assert.AreEqual(WishReader.CutOff, atEdge[0].Problem, "digits from the strip's edge may go on past it");
			var nearEdge = WishReader.PickTopNumbers(new[] { new WishReader.Run(10, 185, 8, 26), plusA, new WishReader.Run(334, 349, 8, 26), plusB }, 1);
			Assert.AreEqual(WishReader.CutOff, nearEdge[0].Problem, "10 px in: a digit could hide in the 12 px join gap beyond the edge");
		}

		[TestMethod]
		public void TheMarkersAreReasonsNotCounts()
		{
			Assert.IsFalse(WishReader.TryParseCount(WishReader.NotFound, out _, out string problem));
			Assert.AreEqual("no number found next to its + button", problem);
		}

		// Real Wish screens from 13 Dec (account data, so not in the repo).
		private MemoryTarget log;

		private void WithEngines(Action test)
		{
			var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
			if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();   // also restores the logging set here
			log = new MemoryTarget("wish") { Layout = "${level}|${message}" };
			var configuration = new LoggingConfiguration();
			configuration.AddRule(LogLevel.Debug, LogLevel.Fatal, log);
			LogManager.Configuration = configuration;
			try { test(); }
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		private static Bitmap Screen(string file)
		{
			var path = Path.Combine(Environment.GetEnvironmentVariable("IK_TEST_IMAGES"), file);
			if (!File.Exists(path)) Assert.Inconclusive($"{path} is missing.");
			return new Bitmap(path);
		}

		[TestMethod]
		public void RealEventBannerIsRead() => WithEngines(() =>
		{
			using (var screen = Screen("wish-event-banner-zibai-1920x1080.jpg"))
			{
				var c = WishReader.Read(screen);
				Assert.AreEqual(WishReader.Banner.Event, c.Banner, c.LabelText);
				Assert.AreEqual(19789, c.Primogems, c.PrimogemText);
				Assert.AreEqual(25, c.Fates, c.FateText);
				Assert.AreEqual(42, c.Starglitter, c.BottomText);
				Assert.AreEqual(50, c.Stardust, c.BottomText);
				Assert.IsFalse(log.Logs.Any(l => l.StartsWith("Warn|")), string.Join("\n", log.Logs));
			}
		});

		[TestMethod]
		public void RealStandardBannerIsRead() => WithEngines(() =>
		{
			using (var screen = Screen("wish-standard-banner-1920x1080.jpg"))
			{
				var c = WishReader.Read(screen);
				Assert.AreEqual(WishReader.Banner.Standard, c.Banner, c.LabelText);
				Assert.AreEqual(19789, c.Primogems, c.PrimogemText);
				Assert.AreEqual(119, c.Fates, c.FateText);
				Assert.AreEqual(42, c.Starglitter, c.BottomText);
				Assert.AreEqual(50, c.Stardust, c.BottomText);
			}
		});

		// 1.9.5, 16 Dec 2026: fewer digits, so both counters are narrower and further right than on 13 Dec.
		[TestMethod]
		public void RealEventBannerWithFewPrimogemsIsRead() => WithEngines(() =>
		{
			using (var screen = Screen("wish-event-banner-136-primogems-0-fates-1920x1080.jpg"))
			{
				var c = WishReader.Read(screen);
				Assert.AreEqual(WishReader.Banner.Event, c.Banner, c.LabelText);
				Assert.AreEqual(136, c.Primogems, c.PrimogemText + " (was read as 4136: the star icon)");
				Assert.AreEqual(0, c.Fates, c.FateText + " (was read as +0: the fate icon)");
				Assert.AreEqual(14, c.Starglitter, c.BottomText);
				Assert.AreEqual(1835, c.Stardust, c.BottomText);
				Assert.IsFalse(log.Logs.Any(l => l.StartsWith("Warn|")), string.Join("\n", log.Logs));
			}
		});

		[TestMethod]
		public void RealStandardBannerWithFewPrimogemsIsRead() => WithEngines(() =>
		{
			using (var screen = Screen("wish-standard-banner-136-primogems-1920x1080.jpg"))
			{
				var c = WishReader.Read(screen);
				Assert.AreEqual(WishReader.Banner.Standard, c.Banner, c.LabelText);
				Assert.AreEqual(136, c.Primogems, c.PrimogemText + " (was cut off)");
				Assert.AreEqual(127, c.Fates, c.FateText);
				Assert.AreEqual(14, c.Starglitter, c.BottomText);
				Assert.AreEqual(1835, c.Stardust, c.BottomText);
				Assert.IsFalse(log.Logs.Any(l => l.StartsWith("Warn|")), string.Join("\n", log.Logs));
			}
		});

		// A number the reader can't see (here painted over with the pill's own colour) is left out, not guessed.
		[TestMethod]
		public void BlankNumbersAreNotUsed() => WithEngines(() =>
		{
			using (var screen = Screen("wish-standard-banner-1920x1080.jpg"))
			{
				var size = screen.Size;
				using (var g = Graphics.FromImage(screen))
				{
					// Where the two numbers sit on this screenshot (19789 and 119), up to their "+" buttons.
					foreach (var r in new[] { Rectangle.FromLTRB(1464, 30, 1564, 66), Rectangle.FromLTRB(1670, 30, 1738, 66) })
					{
						using (var b = new SolidBrush(screen.GetPixel(r.Left + 2, r.Top + 2))) g.FillRectangle(b, r);
					}
					var line = WishReader.Scale(WishReader.BottomLine, size);
					using (var b = new SolidBrush(screen.GetPixel(line.Right - 2, line.Top + 2))) g.FillRectangle(b, line);
				}
				var c = WishReader.Read(screen);
				Assert.AreEqual(WishReader.Banner.Standard, c.Banner, c.LabelText);
				Assert.IsNull(c.Primogems, c.PrimogemText);
				Assert.IsNull(c.Fates, c.FateText);
				Assert.IsNull(c.Starglitter, c.BottomText);
				Assert.IsNull(c.Stardust, c.BottomText);
				string warnings = string.Join("\n", log.Logs.Where(l => l.StartsWith("Warn|")));
				StringAssert.Contains(warnings, "Primogems not used");
				StringAssert.Contains(warnings, "Acquaint Fates not used");
				StringAssert.Contains(warnings, "Starglitter and Stardust not used");
			}
		});

		// Not the Wish screen at all: no banner, so no Fates, whatever the number areas hold.
		[TestMethod]
		public void AnotherScreenGivesNoFates() => WithEngines(() =>
		{
			using (var screen = Screen("paimon-menu-1920x1080.jpg"))
			{
				var c = WishReader.Read(screen);
				Assert.AreEqual(WishReader.Banner.Unknown, c.Banner, c.LabelText);
				Assert.IsNull(c.Fates, c.FateText);
			}
		});
	}
}
