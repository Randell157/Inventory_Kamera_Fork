using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Drawing;
using System.IO;

namespace InventoryKamera.Tests
{
	// 1.8.0 step 2: the obtain date from the Character Archive ("Joined party on M/D/YYYY").
	[TestClass]
	public sealed class ArchiveReaderTests
	{
		private static readonly DateTime Today = new DateTime(2026, 12, 2);

		[TestMethod]
		public void JoinedDatesAreParsedAndChecked()
		{
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 9/29/2026", Today, out var d));
			Assert.AreEqual(new DateTime(2026, 9, 29), d);
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 12/1/2026", Today, out d));
			Assert.AreEqual(new DateTime(2026, 12, 1), d);
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 9 / 27 / 2020", Today, out d), "spaces read around the slashes");
			Assert.AreEqual(new DateTime(2020, 9, 27), d);
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 3l14l2024", Today, out d), "a slash read as l");
			Assert.AreEqual(new DateTime(2024, 3, 14), d);

			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 13/1/2025", Today, out _), "no month 13");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 2/30/2025", Today, out _), "no 30 February");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 9/27/2019", Today, out _), "before the game existed");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 1/5/2027", Today, out _), "in the future");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Not yet obtained", Today, out _));
			Assert.IsFalse(ArchiveReader.TryParseJoined("", Today, out _));
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 12/3/2026", Today, out _), "one day ahead: the game's day can be ahead of yours");
		}

		// Found by the step 2 review.
		[TestMethod]
		public void OcrSlipsAreRejectedNotMisread()
		{
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 1/1/0000", Today, out _, out string problem), "year 0 must not crash");
			StringAssert.Contains(problem, "year");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 1/5/20251", Today, out _), "a stray digit after the year");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 112/1/2026", Today, out _), "a stray digit before the month");
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 3I14\\2024", Today, out var d), "slashes read as I and \\");
			Assert.AreEqual(new DateTime(2024, 3, 14), d);
			// 1.11.0: a slash misread as { in a live scan (made-up date; no screenshot was saved, so text-only).
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 3/15{2022", Today, out d), "second slash read as {");
			Assert.AreEqual(new DateTime(2022, 3, 15), d);
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 3{15/2022", Today, out d), "first slash read as {");
			Assert.AreEqual(new DateTime(2022, 3, 15), d);
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 3/15{20221", Today, out _), "stray digit after year stays unreadable");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 3/15{202", Today, out _), "missing year digit stays unreadable");
			Assert.IsFalse(ArchiveReader.TryParseJoined("Joined party on 2/29/2025", Today, out _, out problem), "2025 isn't a leap year");
			StringAssert.Contains(problem, "day");
			Assert.IsTrue(ArchiveReader.TryParseJoined("Joined party on 2/29/2024", Today, out _), "2024 is");
		}

		[TestMethod]
		public void NotObtainedIsRecognised()
		{
			Assert.IsTrue(ArchiveReader.IsNotObtained("Not yet obtained"));
			Assert.IsTrue(ArchiveReader.IsNotObtained("Not yet obtalned".Replace("l", "i")));
			Assert.IsFalse(ArchiveReader.IsNotObtained("Joined party on 9/29/2026"));
			Assert.IsFalse(ArchiveReader.IsNotObtained(""));
		}

		[TestMethod]
		public void AreasScaleWithTheScreen()
		{
			var name = ArchiveReader.Scale(ArchiveReader.NameArea, new Size(1920, 1080));
			Assert.AreEqual(Rectangle.FromLTRB(1300, 866, 1890, 936), name);
			var date = ArchiveReader.Scale(ArchiveReader.DateArea, new Size(2560, 1440));
			Assert.AreEqual(Rectangle.FromLTRB(1973, 1245, 2520, 1304), date);
		}

		// Real archive screens from 2 Dec (account data, so not in the repo).
		private MaterialQuantityTests isolation;

		private void WithCharacters(Action test)
		{
			var folder = Environment.GetEnvironmentVariable("IK_TEST_IMAGES");
			if (string.IsNullOrWhiteSpace(folder)) Assert.Inconclusive("IK_TEST_IMAGES is not set; real screenshots skipped.");
			isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				File.WriteAllText(Path.Combine("inventorylists", "characters.json"), @"{
  ""traveler"": { ""GOOD"": ""Traveler"", ""Element"": [""anemo""], ""WeaponType"": 0 },
  ""amber"": { ""GOOD"": ""Amber"", ""Element"": [""pyro""], ""WeaponType"": 4 },
  ""vesna"": { ""GOOD"": ""Vesna"", ""Element"": [""dendro""], ""WeaponType"": 0 },
  ""mitya"": { ""GOOD"": ""Mitya"", ""Element"": [""electro""], ""WeaponType"": 0 },
  ""lisa"": { ""GOOD"": ""Lisa"", ""Element"": [""electro""], ""WeaponType"": 3 }
}");
				GenshinProcesor.ReloadData();
				test();
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		private static Bitmap Screen(string file)
		{
			var path = Path.Combine(Environment.GetEnvironmentVariable("IK_TEST_IMAGES"), file);
			if (!File.Exists(path)) Assert.Inconclusive($"{path} is missing.");
			return new Bitmap(path);
		}

		[TestMethod]
		public void ShortScrapsDontPickACharacter() => WithCharacters(() =>
		{
			Assert.AreEqual("Lisa", ArchiveReader.MatchName("lisa"), "a short name matching exactly");
			Assert.AreEqual("", ArchiveReader.MatchName("mbe"), "part of Amber");
			Assert.AreEqual("", ArchiveReader.MatchName("ves"), "part of Vesna");
			Assert.AreEqual("", ArchiveReader.MatchName("li"));
			Assert.AreEqual("", ArchiveReader.MatchName(""));
			Assert.AreEqual("Vesna", ArchiveReader.MatchName("vesna"));
		});

		// Found by the step 3 tests: the model's legs beside the name read as "J".
		[TestMethod]
		public void StrayLettersBeforeTheNameAreDropped() => WithCharacters(() =>
		{
			Assert.AreEqual("Amber", ArchiveReader.MatchNameLine("J Amber"));
			Assert.AreEqual("Amber", ArchiveReader.MatchNameLine("| Amber"));
			Assert.AreEqual("Amber", ArchiveReader.MatchNameLine("Ji Amber"));
			Assert.AreEqual("Vesna", ArchiveReader.MatchNameLine("Vesna"));
			Assert.AreEqual("", ArchiveReader.MatchNameLine("Jean Amber"), "a whole word in front isn't a scrap");
			// Live scan 2 Dec: a three-letter scrap, dropped because an exact name follows.
			Assert.AreEqual("Amber", ArchiveReader.MatchNameLine("ver Amber"));
			Assert.AreEqual("", ArchiveReader.MatchNameLine("ver Ambr"), "after a longer scrap only an exact name counts");
			Assert.AreEqual("", ArchiveReader.MatchNameLine("J"));
			Assert.AreEqual("", ArchiveReader.MatchNameLine(""));
		});

		[TestMethod]
		public void RealVesnaJoinedIsRead() => WithCharacters(() =>
		{
			using (var screen = Screen("archive-vesna-1920x1080.jpg"))
			{
				var e = ArchiveReader.Read(screen, Today);
				Assert.AreEqual("Vesna", e.Character, e.NameText);
				Assert.AreEqual(ArchiveReader.Status.Obtained, e.Status, e.DateText);
				Assert.AreEqual(new DateTime(2026, 9, 29), e.Joined);
			}
		});

		[TestMethod]
		public void RealAmberFirstCharacterIsRead() => WithCharacters(() =>
		{
			using (var screen = Screen("archive-amber-grid-bottom-1920x1080.jpg"))
			{
				var e = ArchiveReader.Read(screen, Today);
				Assert.AreEqual("Amber", e.Character, e.NameText);
				Assert.AreEqual(ArchiveReader.Status.Obtained, e.Status, e.DateText);
				Assert.AreEqual(new DateTime(2020, 9, 27), e.Joined);
			}
		});

		[TestMethod]
		public void RealNotObtainedHasNoDate() => WithCharacters(() =>
		{
			using (var screen = Screen("archive-not-obtained-mitya-1920x1080.jpg"))
			{
				var e = ArchiveReader.Read(screen, Today);
				Assert.AreEqual("Mitya", e.Character, e.NameText);
				Assert.AreEqual(ArchiveReader.Status.NotObtained, e.Status, e.DateText);
			}
		});
	}
}
