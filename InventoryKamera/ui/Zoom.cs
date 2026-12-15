using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.7: View → Zoom makes the whole window bigger (text and layout), for every look. One saved
	// setting ("Zoom", in percent). A step that wouldn't fit on the screen is greyed out.
	internal static class Zoom
	{
		internal const int Normal = 100;
		internal static readonly int[] Steps = { 100, 125, 150, 175, 200, 250, 300 };

		internal static int Valid(int saved) => Steps.Contains(saved) ? saved : Normal;

		internal static string MenuText(int percent) => percent + "%";

		// What decides whether a zoom fits: the inside of the window (which zooms) and the title bar and borders
		// around it (which don't), both in screen pixels, the inside as it would be at 100 %.
		internal struct WindowSize
		{
			internal readonly Size Client, Chrome;
			internal WindowSize(Size client, Size chrome) { Client = client; Chrome = chrome; }
		}

		internal static Size SizeAt(WindowSize size, int percent) =>
			new Size(size.Client.Width * percent / 100 + size.Chrome.Width, size.Client.Height * percent / 100 + size.Chrome.Height);

		// The window still fits in the screen's work area (without the taskbar) at percent. 100 % always "fits".
		internal static bool Fits(WindowSize size, int percent, Rectangle workArea)
		{
			if (percent == Normal) return true;
			var at = SizeAt(size, percent);
			return at.Width <= workArea.Width && at.Height <= workArea.Height;
		}

		// The saved zoom, or the biggest smaller step that fits (on a smaller screen, say). The setting is kept.
		internal static int Usable(int saved, WindowSize size, Rectangle workArea) =>
			Steps.Where(step => step <= Valid(saved) && Fits(size, step, workArea)).DefaultIfEmpty(Normal).Max();

		// Measures a window at its current zoom. Before it's first shown its sizes are still the designed ones,
		// so Windows' own DPI scaling is added; after that they're real screen pixels.
		internal static WindowSize Measure(Form window)
		{
			var chrome = window.Size - window.ClientSize;
			if (!windowsShown.TryGetValue(window, out _))
			{
				float dpi;
				using (var screen = Graphics.FromHwnd(IntPtr.Zero)) dpi = screen.DpiX;
				Size Dpi(Size s) => new Size((int)Math.Round(s.Width * dpi / 96f), (int)Math.Round(s.Height * dpi / 96f));
				return new WindowSize(Dpi(new Size(window.ClientSize.Width * Normal / Current(window), window.ClientSize.Height * Normal / Current(window))), Dpi(chrome));
			}
			int now = Current(window);
			return new WindowSize(new Size(window.ClientSize.Width * Normal / now, window.ClientSize.Height * Normal / now), chrome);
		}

		// Windows that have been on screen (their sizes include Windows' DPI scaling).
		private static readonly ConditionalWeakTable<Form, object> windowsShown = new ConditionalWeakTable<Form, object>();
		internal static void MarkShown(Form window) { if (!windowsShown.TryGetValue(window, out _)) windowsShown.Add(window, new object()); }

		private sealed class Percent { internal int Value = Normal; }
		private static readonly ConditionalWeakTable<Form, Percent> percents = new ConditionalWeakTable<Form, Percent>();

		// The zoom a window is at now.
		internal static int Current(Form window) => percents.TryGetValue(window, out var p) ? p.Value : Normal;

		// Scales a new window that is still at 100 % (before it's shown, so Windows' own DPI scaling comes after).
		internal static void Apply(Form window, int percent)
		{
			if (percent != Normal) Scale(window, Take(window, Normal), percent);
			percents.GetOrCreateValue(window).Value = percent;
		}

		// Changes the zoom of a window in place (shown or hidden). Its sizes and fonts are remembered the first
		// time and every later zoom is worked out from those, so going back and forth never drifts.
		// whileHidden (1.9.0): runs after the rescale, before the repaint, so its changes are in the same picture. While
		// drawing is paused Windows reports the window as not visible (IsWindowVisible); WinForms' Visible is unaffected.
		internal static void Set(Form window, int percent, Action whileHidden = null)
		{
			int now = Current(window);
			if (percent == now) { whileHidden?.Invoke(); return; }
			if (!snapshots.TryGetValue(window, out var snapshot))
			{
				snapshot = Take(window, now);
				snapshots.Add(window, snapshot);
			}

			bool redraw = window.IsHandleCreated && window.Visible;
			if (redraw) SendMessage(window.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);   // no half-drawn frames
			try
			{
				Scale(window, snapshot, percent);
				percents.GetOrCreateValue(window).Value = percent;
				whileHidden?.Invoke();
			}
			finally
			{
				if (redraw)
				{
					SendMessage(window.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
					Seamless.Repaint(window);   // all controls drawn together, not one by one (1.9.0)
				}
			}
		}

		// Every control's size, position and own font at one zoom.
		private sealed class Snapshot
		{
			internal int Percent;
			internal Size ClientSize;
			internal Font FormFont;
			internal readonly List<(Control Control, Rectangle Bounds, Padding Padding, Padding Margin)> Bounds = new List<(Control, Rectangle, Padding, Padding)>();
			internal readonly List<(ToolStripItem Item, Padding Padding, Padding Margin)> Items = new List<(ToolStripItem, Padding, Padding)>();
			internal readonly List<(Control Control, Font Font)> OwnFonts = new List<(Control, Font)>();
			internal readonly List<(ToolStrip Strip, Size Size)> Images = new List<(ToolStrip, Size)>();
		}
		private static readonly ConditionalWeakTable<Form, Snapshot> snapshots = new ConditionalWeakTable<Form, Snapshot>();

		private static Snapshot Take(Form window, int percent)
		{
			var snapshot = new Snapshot { Percent = percent, ClientSize = window.ClientSize, FormFont = window.Font };
			void Collect(Control parent)
			{
				foreach (Control child in parent.Controls)
				{
					snapshot.Bounds.Add((child, child.Bounds, child.Padding, child.Margin));   // Scale() scales the spacing too
					// Fonts set on a control itself; the rest inherit them. Menus and tool strips don't take
					// their parent's font, so they're always scaled.
					if (child is ToolStrip || !child.Font.Equals(parent.Font)) snapshot.OwnFonts.Add((child, child.Font));
					if (child is ToolStrip strip)
					{
						snapshot.Images.Add((strip, strip.ImageScalingSize));
						foreach (ToolStripItem item in strip.Items) snapshot.Items.Add((item, item.Padding, item.Margin));
						CollectDropDowns(strip.Items);
					}
					Collect(child);
				}
			}
			// 1.7.3: the drop-down menus (View, Zoom, Options …) too, so their tick column grows with the zoom;
			// ZoomMenuRenderer.ScaleMenu moves the text over to make room and draws the tick to fill it.
			void CollectDropDowns(ToolStripItemCollection items)
			{
				if (!ZoomMenuRenderer.CanScaleMenus) return;   // a bigger tick area alone would cover the text
				foreach (var drop in items.OfType<ToolStripDropDownItem>().Where(i => i.HasDropDownItems))
				{
					snapshot.Images.Add((drop.DropDown, drop.DropDown.ImageScalingSize));
					CollectDropDowns(drop.DropDownItems);
				}
			}
			Collect(window);
			return snapshot;
		}

		// Puts the window back as it was in the snapshot and scales it from there to percent.
		private static void Scale(Form window, Snapshot snapshot, int percent)
		{
			float factor = percent / (float)snapshot.Percent;
			window.SuspendLayout();
			// Before the fonts change, so a checkbox's new size is worked out with its new square.
			foreach (var (control, _, _, _) in snapshot.Bounds)
				if (control is ZoomCheckBox box) box.ZoomPercent = percent;
			window.Font = Scaled(snapshot.FormFont, factor);
			foreach (var (control, font) in snapshot.OwnFonts) control.Font = Scaled(font, factor);
			foreach (var (strip, size) in snapshot.Images)
			{
				strip.ImageScalingSize = new Size((int)Math.Round(size.Width * factor), (int)Math.Round(size.Height * factor));
				if (strip is ToolStripDropDownMenu dropDown) ZoomMenuRenderer.ScaleMenu(dropDown, percent);
			}
			foreach (var (control, bounds, padding, margin) in snapshot.Bounds)
			{
				control.Bounds = bounds;
				control.Padding = padding;
				control.Margin = margin;
			}
			foreach (var (item, padding, margin) in snapshot.Items)
			{
				item.Padding = padding;
				item.Margin = margin;
			}
			window.ClientSize = snapshot.ClientSize;
			if (factor != 1) window.Scale(new SizeF(factor, factor));
			window.ResumeLayout(true);
			// A menu measures its items again only when told to; otherwise it keeps the height of the last zoom.
			foreach (var (strip, _) in snapshot.Images) strip.PerformLayout();
			window.PerformLayout();
			(window as IZoomed)?.Zoomed(percent);
		}

		private static Font Scaled(Font font, float factor) =>
			factor == 1 ? font : new Font(font.FontFamily, font.Size * factor, font.Style, font.Unit);

		private const int WM_SETREDRAW = 0x000B;

		[DllImport("user32.dll")]
		private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
	}

	// 1.7.1: a window that fixes a few controls after each zoom. Text grows a little faster than the layout
	// (the font changes from bitmap to smooth past 100 %), so a tight fit at 100 % can overflow when zoomed.
	internal interface IZoomed
	{
		void Zoomed(int percent);
	}

	// Where a window goes when it replaces another or changes size.
	internal static class Placement
	{
		// Keeps the top-left corner where it was (the menus stay under the mouse), moved only as far as needed
		// to keep the window on the screen; never above or left of the work area.
		internal static Point KeepTopLeft(Point topLeft, Size size, Rectangle area) =>
			new Point(
				Math.Max(area.Left, Math.Min(topLeft.X, area.Right - size.Width)),
				Math.Max(area.Top, Math.Min(topLeft.Y, area.Bottom - size.Height)));

		// The first window of a launch: centered on the screen.
		internal static Point Centered(Size size, Rectangle area) =>
			new Point(area.Left + Math.Max(0, (area.Width - size.Width) / 2), area.Top + Math.Max(0, (area.Height - size.Height) / 2));
	}
}
