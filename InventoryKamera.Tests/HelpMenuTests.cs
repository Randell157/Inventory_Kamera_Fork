using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.7.3: Classic's GitHub links ("Github Mainpage", "Latest Releases", "Issue Page") as a Help menu in
	// Simple and Advanced (mockup pick A). 1.11.0: in Classic too, with the Help window's items on top.
	[TestClass]
	public sealed class HelpMenuTests
	{
		[TestMethod]
		public void EveryLookHasHelpLastWithTheTwoPagesOnTopAndTheThreeLinks()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				foreach (var make in new Func<Form>[] { () => new SimpleForm(), () => new AdvancedForm(), () => new MainForm() })
					using (var form = make())
					{
						string look = form.GetType().Name;
						var menu = form.MainMenuStrip ?? form.Controls.OfType<MenuStrip>().First();
						var top = menu.Items.Cast<ToolStripItem>().Where(i => i.Name != UpdateMark.ButtonName).Select(i => i.Text).ToArray();
						var expected = form is MainForm ? new[] { "File", "View", "Options", "Preset: Standard scan ▾", "Help" } : new[] { "File", "View", "Options", "Help" };
						CollectionAssert.AreEqual(expected, top, $"{look}: {string.Join(", ", top)}");

						var help = (ToolStripMenuItem)menu.Items.Cast<ToolStripItem>().Single(i => i.Text == "Help");
						var all = help.DropDownItems.Cast<ToolStripItem>().Select(i => i is ToolStripSeparator ? "-" : i.Text).ToArray();
						CollectionAssert.AreEqual(new[] { "Quick Start Guide", "About / Credits", "-", "GitHub page", "Latest releases", "-", "Report a problem (Issue page)" }, all, $"{look}: {string.Join(", ", all)}");
						var links = help.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Tag is string).Select(i => (i.Text, i.Tag as string)).ToArray();
						CollectionAssert.AreEqual(new[]
						{
							("GitHub page", ForkRepository.Url),
							("Latest releases", ForkRepository.ReleasesUrl),
							("Report a problem (Issue page)", ForkRepository.IssuesUrl),
						}, links, $"{look}: {string.Join(", ", links)}");
						foreach (var (_, url) in links) Assert.IsTrue(ForkRepository.IsOwnPage(url), $"{look}: {url} is this fork's GitHub page");
					}
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		// Simple is narrow, and the blue update button shares the menu bar: nothing may drop into the overflow.
		[TestMethod]
		public void MenusStillFitNextToTheLongestUpdateButton()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				foreach (var make in new Func<Form>[] { () => new SimpleForm(), () => new AdvancedForm(), () => new MainForm() })
					foreach (int percent in new[] { 100, 175 })
						using (var form = make())
						{
							SimpleLookTests.Bind(form);
							Zoom.Set(form, percent);
							var menu = form.MainMenuStrip ?? form.Controls.OfType<MenuStrip>().First();
							var button = menu.Items[UpdateMark.ButtonName];
							foreach (var text in new[] { "⬆ New game data 10.10", "⬆ Update to 10.10.10", "⬆ 2 updates" })
							{
								button.Text = text;
								button.Visible = true;
								menu.PerformLayout();
								var hidden = menu.Items.Cast<ToolStripItem>().Where(i => i.Placement != ToolStripItemPlacement.Main).Select(i => i.Text).ToArray();
								Assert.AreEqual(0, hidden.Length, $"{form.GetType().Name} at {percent} % with \"{text}\": {string.Join(", ", hidden)} pushed off the menu bar");
							}
						}
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		// Classic's Preset menu is titled with the picked preset, so Help, after it, moves with the title's length. It
		// must stay on the bar with a long title (cut to 24 letters, plus "(edited)") and the longest update button.
		[TestMethod]
		public void ClassicsHelpStaysOnTheBarWithALongPresetName()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				using (var form = new MainForm())
				{
					SimpleLookTests.Bind(form);
					var menu = form.Controls.OfType<MenuStrip>().First();
					var help = menu.Items.Cast<ToolStripItem>().Single(i => i.Text == "Help");
					var button = menu.Items[UpdateMark.ButtonName];
					button.Text = "⬆ New game data 10.10";
					button.Visible = true;
					foreach (int percent in new[] { 100, 175, 300 })
					{
						Zoom.Set(form, percent);
						foreach (var (name, edited) in new[] { ("Nothing", false), ("Standard scan", false), ("Genshin Optimizer", true), ("Weapons and artifacts at 5 stars", true) })
						{
							form.Presets.Text = PresetText.ClassicTitle(name, edited);
							menu.PerformLayout();
							Console.WriteLine($"{percent} %, {form.Presets.Text}: Help at {help.Bounds.Left}, update button at {button.Bounds.Left}, bar {menu.Width}");
							Assert.IsTrue(menu.Items.Cast<ToolStripItem>().All(i => i.Placement == ToolStripItemPlacement.Main), $"{percent} %, {form.Presets.Text}: pushed off the bar");
						}
					}
				}
			}
			finally { isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		[TestMethod]
		public void HelpLinksAreTheSamePagesAsClassics()
		{
			Assert.AreEqual("https://github.com/Randell157/Inventory_Kamera_Fork/", ForkRepository.Url);
			Assert.AreEqual("https://github.com/Randell157/Inventory_Kamera_Fork/releases", ForkRepository.ReleasesUrl);
			Assert.AreEqual("https://github.com/Randell157/Inventory_Kamera_Fork/issues", ForkRepository.IssuesUrl);
		}
	}
}
