using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.7.3: the Help menu in Simple and Advanced (mockup pick A): the links Classic shows on its window
	// ("Github Mainpage", "Latest Releases", "Issue Page"), in the new looks' words. Each link's Tag is the
	// page it opens.
	// 1.10.2 (mockup "help-window", 1A): in Classic too, with the Help window's two tabs on top (Tag: the tab).
	internal static class HelpMenu
	{
		internal const string GitHubPage = "GitHub page", LatestReleases = "Latest releases", ReportProblem = "Report a problem (Issue page)";

		internal static ToolStripMenuItem Build(Form app)
		{
			var help = new ToolStripMenuItem("Help");
			var quickStart = Page(HelpText.QuickStartItem, HelpTab.QuickStart, app);
			var about = Page(HelpText.AboutItem, HelpTab.About, app);
			help.DropDownItems.Add(quickStart);
			help.DropDownItems.Add(about);
			help.DropDownItems.Add(new ToolStripSeparator());
			help.DropDownItems.Add(Link(GitHubPage, ForkRepository.Url));
			help.DropDownItems.Add(Link(LatestReleases, ForkRepository.ReleasesUrl));
			help.DropDownItems.Add(new ToolStripSeparator());
			help.DropDownItems.Add(Link(ReportProblem, ForkRepository.IssuesUrl));
			help.DropDownOpening += (s, e) => quickStart.Enabled = about.Enabled = !ScanSession.IsRunning;   // no window over the game
			return help;
		}

		private static ToolStripMenuItem Page(string text, HelpTab tab, Form app)
		{
			var item = new ToolStripMenuItem(text) { Tag = tab };
			item.Click += (s, e) => HelpWindow.ShowFor(app, tab);
			return item;
		}

		private static ToolStripMenuItem Link(string text, string url)
		{
			var item = new ToolStripMenuItem(text) { Tag = url };
			item.Click += (s, e) => HelpWindow.OpenPage(url);
			return item;
		}
	}
}
