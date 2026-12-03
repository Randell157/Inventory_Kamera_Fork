using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.8.0 (live scan 2 Dec): the window's Character panel text.
	[TestClass]
	public sealed class CharacterPanelTests
	{
		private static void WithPanel(PictureBox[] talents, Action<TextBox> test)
		{
			using (var text = new TextBox { Multiline = true })
			{
				var handle = text.Handle;   // Invoke needs one
				UserInterface.Init(null, null, null, null, talents, text, null, null, null, null, null, null, null, null);
				try { test(text); }
				finally { UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null); }
			}
		}

		[TestMethod]
		public void TalentLinesShowInALookWithoutTalentPictures() => WithPanel(null, text =>
		{
			using (var crop = new Bitmap(4, 4))
			{
				UserInterface.SetCharacter_Constellation(2);
				for (int i = 0; i < 3; i++) UserInterface.SetCharacter_Talent(crop, (i + 8).ToString(), i);
			}
			StringAssert.Contains(text.Text, "Constellation: 2" + Environment.NewLine + "Talent 1: 8" + Environment.NewLine + "Talent 2: 9" + Environment.NewLine + "Talent 3: 10");
		});

		[TestMethod]
		public void EachArchiveCardShowsItsDate() => WithPanel(null, text =>
		{
			using (var crop = new Bitmap(4, 4))
			{
				UserInterface.SetCharacter_Obtained(crop, "Vesna", "2026-09-29");
				Assert.AreEqual("Name: Vesna" + Environment.NewLine + "Joined party: 2026-09-29" + Environment.NewLine, text.Text);
				UserInterface.SetCharacter_Obtained(crop, "Amber", "2020-09-27");
				Assert.AreEqual("Name: Amber" + Environment.NewLine + "Joined party: 2020-09-27" + Environment.NewLine, text.Text, "one card at a time");
			}
		});
	}
}
