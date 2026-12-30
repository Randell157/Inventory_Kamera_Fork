using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.7.3: menu tick marks (View → Simple / Advanced / Classic, View → Zoom, Options …) grow with View → Zoom.
	// 1.8.0: dark mode renderer (DarkMenuColors).
	// 1.10.0 step 4: parameterized by ThemePalette (supports Gacha Savior light/dark top bar, 1 px gold hairline,
	// 2 px left accent bar on selected drop-down items, theme swatches in View → Theme, bold Save changes).
	internal sealed class ZoomMenuRenderer : ToolStripProfessionalRenderer
	{
		private readonly ThemePalette palette;

		internal ZoomMenuRenderer() { }

		internal ZoomMenuRenderer(bool dark) : this(dark ? Theme.Palettes.WinDark : null) { }

		internal ZoomMenuRenderer(ThemePalette palette) : base(palette != null ? (ProfessionalColorTable)new PaletteMenuColors(palette) : new ProfessionalColorTable())
		{
			this.palette = palette;
			RoundedEdges = false;
		}

		protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
		{
			if (palette != null && palette.IsGachaSavior && e.ToolStrip is MenuStrip)
			{
				using (var pen = new Pen(palette.MenuBarLine))
					e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
				return;
			}
			base.OnRenderToolStripBorder(e);
		}

		protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
		{
			if (palette == null) { base.OnRenderMenuItemBackground(e); return; }
			var rect = new Rectangle(Point.Empty, e.Item.Size);
			bool topLevel = e.ToolStrip is MenuStrip;
			if (topLevel)
			{
				var fill = (e.Item.Selected || e.Item.Pressed) && e.Item.Enabled ? palette.MenuBarHover : palette.MenuBack;
				using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, rect);
				return;
			}
			if (e.Item.Selected && e.Item.Enabled)
			{
				using (var brush = new SolidBrush(palette.MenuHover)) e.Graphics.FillRectangle(brush, rect);
				if (palette.IsGachaSavior)
				{
					using (var accent = new SolidBrush(palette.Accent))
						e.Graphics.FillRectangle(accent, new Rectangle(rect.X, rect.Y, 2, rect.Height));
				}
			}
			else
			{
				using (var brush = new SolidBrush(palette.MenuDrop)) e.Graphics.FillRectangle(brush, rect);
			}
		}

		protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
		{
			var box = e.ImageRectangle;
			int normal = (int)Math.Round(16 * e.Graphics.DpiX / 96f);
			if (palette == null && (box.Width <= normal + 1 || !(e.Item is ToolStripMenuItem)))
			{
				base.OnRenderItemCheck(e);
				return;
			}
			if (palette == null)
			{
				base.OnRenderItemCheck(new ToolStripItemImageRenderEventArgs(e.Graphics, e.Item, null, box));
				DrawTick(e.Graphics, box, e.Item.Enabled ? e.Item.ForeColor : SystemColors.GrayText);
				return;
			}
			var tickColor = !e.Item.Enabled ? palette.Gray : palette.IsGachaSavior ? palette.Accent : palette.Text;
			if (!palette.IsGachaSavior)
				base.OnRenderItemCheck(new ToolStripItemImageRenderEventArgs(e.Graphics, e.Item, null, box));
			DrawTick(e.Graphics, box, tickColor);
		}

		protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
		{
			bool topLevel = e.ToolStrip is MenuStrip;
			if (palette != null)
			{
				if (topLevel)
					e.TextColor = e.Item.Enabled ? palette.MenuBarText : palette.MenuBarDisabledText;
				else
					e.TextColor = !e.Item.Enabled ? palette.Gray
						: e.Item.ForeColor.ToArgb() == PresetMenu.SaveColour.ToArgb() ? palette.Link
						: e.Item.ForeColor.ToArgb() == PresetMenu.DeleteColour.ToArgb() ? palette.Error
						: palette.Text;
			}
			bool makeBold = e.Item.Tag is string tag && tag == "bold" && e.Item.Enabled && e.TextFont != null && !e.TextFont.Bold;
			if (makeBold)
			{
				using (var bold = new Font(e.TextFont, e.TextFont.Style | FontStyle.Bold))
				{
					e.TextFont = bold;
					base.OnRenderItemText(e);
				}
			}
			else base.OnRenderItemText(e);

			// Small 2-color swatch on Gacha Savior theme menu choices (right side, leaving check column untouched).
			if (!topLevel && e.Item.Tag is ThemeChoice choice && (choice == ThemeChoice.GachaSaviorLight || choice == ThemeChoice.GachaSaviorDark))
			{
				var sw = choice == ThemeChoice.GachaSaviorLight ? Theme.Palettes.GachaSaviorLight : Theme.Palettes.GachaSaviorDark;
				int s = Math.Max(10, (int)Math.Round(e.TextFont != null ? e.TextFont.Height * 0.62f : 10 * e.Graphics.DpiX / 96f));
				int x = SwatchLeft(e.Item.Width, e.Item.Bounds.Left, e.ToolStrip?.ClientSize.Width, s);
				int y = (e.Item.Height - s) / 2;
				var border = palette != null ? palette.Border : Color.FromArgb(140, 140, 140);
				using (var b1 = new SolidBrush(sw.SwatchBack)) e.Graphics.FillRectangle(b1, x, y, s / 2, s);
				using (var b2 = new SolidBrush(sw.SwatchAccent)) e.Graphics.FillRectangle(b2, x + s / 2, y, s - s / 2, s);
				using (var pen = new Pen(border)) e.Graphics.DrawRectangle(pen, x, y, s - 1, s - 1);
			}
		}

		// Keeps the swatch 8 px inside the menu's visible right edge even when an item's right padding makes
		// its Bounds wider than a drop-down sized to a longer sibling item (e.g. Classic's Theme menu).
		internal static int SwatchLeft(int itemWidth, int itemLeft, int? stripClientWidth, int swatchSize)
		{
			int right = stripClientWidth.HasValue ? Math.Min(itemWidth, stripClientWidth.Value - itemLeft) : itemWidth;
			return right - swatchSize - 8;
		}

		protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
		{
			if (palette != null)
			{
				bool topLevel = e.Item?.Owner is MenuStrip;
				e.ArrowColor = e.Item == null || e.Item.Enabled
					? (topLevel ? palette.MenuBarText : palette.Text)
					: (topLevel ? palette.MenuBarDisabledText : palette.Gray);
			}
			base.OnRenderArrow(e);
		}

		private sealed class PaletteMenuColors : ProfessionalColorTable
		{
			private readonly ThemePalette p;
			internal PaletteMenuColors(ThemePalette palette) { p = palette; }
			public override Color MenuStripGradientBegin => p.MenuBack;
			public override Color MenuStripGradientEnd => p.MenuBack;
			public override Color ToolStripDropDownBackground => p.MenuDrop;
			public override Color ImageMarginGradientBegin => p.MenuDrop;
			public override Color ImageMarginGradientMiddle => p.MenuDrop;
			public override Color ImageMarginGradientEnd => p.MenuDrop;
			public override Color MenuBorder => p.Border;
			public override Color MenuItemBorder => p.MenuHover;
			public override Color MenuItemSelected => p.MenuHover;
			public override Color MenuItemSelectedGradientBegin => p.MenuHover;
			public override Color MenuItemSelectedGradientEnd => p.MenuHover;
			public override Color MenuItemPressedGradientBegin => p.MenuDrop;
			public override Color MenuItemPressedGradientMiddle => p.MenuDrop;
			public override Color MenuItemPressedGradientEnd => p.MenuDrop;
			public override Color SeparatorDark => p.Border;
			public override Color SeparatorLight => p.Border;
			public override Color CheckBackground => p.MenuHover;
			public override Color CheckSelectedBackground => p.Border;
			public override Color CheckPressedBackground => p.Border;
			public override Color ButtonSelectedHighlight => p.MenuHover;
			public override Color ButtonSelectedBorder => p.MenuHover;
			public override Color ToolStripBorder => p.MenuBack;
			public override Color ToolStripGradientBegin => p.MenuBack;
			public override Color ToolStripGradientMiddle => p.MenuBack;
			public override Color ToolStripGradientEnd => p.MenuBack;
		}

		internal static void DrawTick(Graphics g, Rectangle box, Color color)
		{
			float x = box.X, y = box.Y, w = box.Width, h = box.Height;
			var points = new[]
			{
				new PointF(x + w * 0.28f, y + h * 0.52f),
				new PointF(x + w * 0.43f, y + h * 0.67f),
				new PointF(x + w * 0.72f, y + h * 0.35f),
			};
			var smoothing = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (var pen = new Pen(color, Math.Max(1.5f, w / 10.5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
				g.DrawLines(pen, points);
			g.SmoothingMode = smoothing;
		}

		private static readonly System.Reflection.MethodInfo resetScaling = typeof(ToolStripDropDownMenu).GetMethod(
			"ResetScaling", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(int) }, null);

		internal static bool CanScaleMenus => resetScaling != null;

		internal static void ScaleMenu(ToolStripDropDownMenu menu, int percent)
		{
			if (resetScaling == null) return;
			int dpi;
			using (var screen = Graphics.FromHwnd(IntPtr.Zero)) dpi = (int)Math.Round(screen.DpiX);
			resetScaling.Invoke(menu, new object[] { (int)Math.Round(dpi * percent / 100f) });
		}
	}
}
