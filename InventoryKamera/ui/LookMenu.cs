using System;
using System.Linq;
using System.Windows.Forms;

namespace InventoryKamera
{
	// The View menu every look shares: Simple / Advanced / Classic (the open one ticked), then Zoom.
	// Nothing in it works during a scan (the scan reports to the open window).
	internal static class LookMenu
	{
		internal static ToolStripMenuItem Build(Look current, Form window)
		{
			var view = new ToolStripMenuItem("View");
			foreach (var look in new[] { Look.Simple, Look.Advanced, Look.Classic })
			{
				var item = new ToolStripMenuItem(Looks.MenuText(look))
				{
					Checked = look == current,
					Tag = look,
					ToolTipText = Looks.IsBuilt(look) ? null : Looks.NotBuiltTip(look),
				};
				item.Click += (s, e) => LookContext.Current?.SwitchTo(look);
				view.DropDownItems.Add(item);
			}
			view.DropDownItems.Add(new ToolStripSeparator());

			var zoom = new ToolStripMenuItem("Zoom");
			foreach (int step in Zoom.Steps)
			{
				var item = new ToolStripMenuItem(Zoom.MenuText(step)) { Tag = step };
				item.Click += (s, e) => LookContext.Current?.SetZoom(step);
				zoom.DropDownItems.Add(item);
			}
			view.DropDownItems.Add(zoom);

			// 1.8.0: Light / Dark / Match Windows.
			// 1.10.0: Gacha Savior light and dark added in all three looks (Classic takes their colours only).
			// 1.11.0: Classic stays light under Dark, so Dark is greyed there with the reason in its text (greyed items show no tooltip).
			var theme = new ToolStripMenuItem("Theme");
			foreach (var choice in new[] { ThemeChoice.Light, ThemeChoice.Dark, ThemeChoice.MatchWindows })
			{
				bool unavailable = current == Look.Classic && choice == ThemeChoice.Dark;
				string label = unavailable ? Theme.MenuText(choice) + " (Simple and Advanced only)" : Theme.MenuText(choice);
				var item = new ToolStripMenuItem(label) { Tag = choice, Enabled = !unavailable };
				item.Click += (s, e) => Theme.Set(choice);
				theme.DropDownItems.Add(item);
			}
			theme.DropDownItems.Add(new ToolStripSeparator());
			foreach (var choice in new[] { ThemeChoice.GachaSaviorLight, ThemeChoice.GachaSaviorDark })
			{
				var item = new ToolStripMenuItem(Theme.MenuText(choice)) { Tag = choice, Padding = new Padding(0, 0, 14, 0) };
				item.Click += (s, e) => Theme.Set(choice);
				theme.DropDownItems.Add(item);
			}
			theme.DropDownOpening += (s, e) =>
			{
				int padRight = (int)Math.Round(16 * Zoom.Current(window) / 100f);
				// Classic stays light under Dark, so show Light ticked there while keeping Dark saved for Simple and Advanced.
				var shown = current == Look.Classic && Theme.Choice == ThemeChoice.Dark ? ThemeChoice.Light : Theme.Choice;
				foreach (var item in theme.DropDownItems.OfType<ToolStripMenuItem>())
				{
					var choice = (ThemeChoice)item.Tag;
					item.Checked = choice == shown;
					if (choice == ThemeChoice.GachaSaviorLight || choice == ThemeChoice.GachaSaviorDark)
						item.Padding = new Padding(0, 0, padRight, 0);
				}
			};
			view.DropDownItems.Add(new ToolStripSeparator());
			view.DropDownItems.Add(theme);

			view.DropDownOpening += (s, e) =>
			{
				foreach (var item in view.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Tag is Look))
					item.Enabled = Looks.IsBuilt((Look)item.Tag) && !ScanSession.IsRunning;
				zoom.Enabled = !ScanSession.IsRunning;
			};
			zoom.DropDownOpening += (s, e) =>
			{
				int shown = Zoom.Current(window);
				var measured = Zoom.Measure(window);
				var area = Screen.FromControl(window).WorkingArea;
				foreach (ToolStripMenuItem item in zoom.DropDownItems)
				{
					int step = (int)item.Tag;
					bool fits = Zoom.Fits(measured, step, area);
					item.Checked = step == shown;
					item.Enabled = fits;
					item.Text = Zoom.MenuText(step) + (fits ? "" : "  (too big for this screen)");   // greyed items show no tooltip
				}
			};
			return view;
		}
	}
}
