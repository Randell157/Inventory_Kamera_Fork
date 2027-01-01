using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.8.0 step 5: Windows draws a group box's border and a round button light whatever their colours say.
	// 1.10.0 step 4: parameterized by ThemePalette (Gacha Savior 1A gold outline + Cinzel titles, plus WinDark).
	internal sealed class ThemedGroupBox : GroupBox
	{
		public ThemedGroupBox()
		{
			SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
		}

		// Advanced's highlight outline (Simple's "Change" links) while themed; Empty draws the normal border.
		internal Color Outline { get; set; } = Color.Empty;

		protected override void OnPaint(PaintEventArgs e)
		{
			var p = Theme.PaletteFor(this);
			if (p == null) { base.OnPaint(e); return; }
			var g = e.Graphics;
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
			var titleFont = Theme.HeadingFontFor(this, Font);
			var flags = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
			var text = TextRenderer.MeasureText(g, Text, titleFont, Size.Empty, flags);
			int top = text.Height / 2;
			int left = (int)Math.Round(7 * DeviceDpi / 96f * Font.Size / 9f);
			var smoothing = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			bool lit = !Outline.IsEmpty;
			using (var pen = new Pen(lit ? Outline : p.Border, lit ? 2 : 1))
			using (var path = RoundedRect(lit ? new RectangleF(1, top + 1, Width - 2.5f, Height - top - 2.5f) : new RectangleF(0.5f, top + 0.5f, Width - 1.5f, Height - top - 1.5f), 3))
				g.DrawPath(pen, path);
			g.SmoothingMode = smoothing;
			if (Text.Length == 0) return;
			var title = new Rectangle(left - 2, 0, text.Width + 4, text.Height);
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, title);
			var titleColor = !Enabled ? p.Gray : p.IsGachaSavior ? p.Heading : ForeColor;
			TextRenderer.DrawText(g, Text, titleFont, new Point(left, 0), titleColor, flags);
		}

		internal static GraphicsPath RoundedRect(RectangleF r, float radius)
		{
			var path = new GraphicsPath();
			if (radius <= 0) { path.AddRectangle(r); return path; }
			float d = radius * 2;
			path.AddArc(r.Left, r.Top, d, d, 180, 90);
			path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
			path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
			path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
			path.CloseFigure();
			return path;
		}
	}

	// Windows draws a greyed label embossed (a light copy under a dark one), which reads badly on themed windows.
	internal class ThemedLabel : Label
	{
		protected override void OnPaint(PaintEventArgs e)
		{
			var p = Theme.PaletteFor(this);
			if (Enabled || p == null) { base.OnPaint(e); return; }
			Greyed.PaintLabel(this, e.Graphics, p);
		}
	}

	// Greyed text when themed (WinDark, Gacha Savior light, Gacha Savior dark).
	internal static class Greyed
	{
		internal static void PaintLabel(Label label, Graphics g, ThemePalette p = null)
		{
			p = p ?? Theme.Palettes.WinDark;
			using (var back = new SolidBrush(label.BackColor)) g.FillRectangle(back, label.ClientRectangle);
			var area = new Rectangle(label.Padding.Left, label.Padding.Top, label.ClientSize.Width - label.Padding.Horizontal, label.ClientSize.Height - label.Padding.Vertical);
			var flags = TextFormatFlags.TextBoxControl | (label.AutoSize && !label.Text.Contains("\n") ? TextFormatFlags.SingleLine : TextFormatFlags.WordBreak) | (label.UseMnemonic ? 0 : TextFormatFlags.NoPrefix) | (label.AutoEllipsis ? TextFormatFlags.EndEllipsis : 0);
			TextRenderer.DrawText(g, label.Text, label.Font, area, p.Gray, flags | Align(label.TextAlign));
		}

		internal static void PaintButton(Button button, Graphics g, ThemePalette p = null)
		{
			p = p ?? Theme.Palettes.WinDark;
			var all = button.ClientRectangle;
			var fill = p.IsGachaSavior ? p.ButtonOff : button.BackColor;
			using (var back = new SolidBrush(fill)) g.FillRectangle(back, all);
			// In Gacha Savior themes disabled buttons (including borderless Scanning…) always keep a 1 px silhouette.
			int border = p.IsGachaSavior ? Math.Max(1, button.FlatAppearance.BorderSize) : button.FlatAppearance.BorderSize;
			if (border > 0)
			{
				var borderColor = p.IsGachaSavior ? p.Border : (button.FlatAppearance.BorderColor.IsEmpty ? p.ButtonBorder : button.FlatAppearance.BorderColor);
				using (var pen = new Pen(borderColor, border))
					g.DrawRectangle(pen, new Rectangle(all.X + border / 2, all.Y + border / 2, all.Width - border, all.Height - border));
			}
			var area = Rectangle.Inflate(all, -(border + button.Padding.Left + 2), -(border + button.Padding.Top + 2));
			var flags = TextFormatFlags.WordBreak | (button.UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix) | Align(button.TextAlign);
			TextRenderer.DrawText(g, button.Text, button.Font, area, p.DisabledText, flags);
		}

		internal static TextFormatFlags Align(ContentAlignment alignment)
		{
			int align = (int)alignment;
			const int top = 0x7, middle = 0x70, center = 0x222, right = 0x444;
			var flags = TextFormatFlags.Default;
			if ((align & middle) != 0) flags |= TextFormatFlags.VerticalCenter;
			else if ((align & top) == 0) flags |= TextFormatFlags.Bottom;
			if ((align & center) != 0) flags |= TextFormatFlags.HorizontalCenter;
			else if ((align & right) != 0) flags |= TextFormatFlags.Right;
			return flags;
		}
	}

	internal sealed class ThemedRadioButton : RadioButton
	{
		private bool hot;

		protected override void OnPaint(PaintEventArgs e)
		{
			var p = Theme.PaletteFor(this);
			if (p == null) { base.OnPaint(e); return; }
			var g = e.Graphics;
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

			int side = Side;
			var circle = new Rectangle(Padding.Left + 1, (Height - side) / 2, side - 1, side - 1);
			var smoothing = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			var ring = !Enabled ? p.Disabled : Checked ? p.Accent : hot ? p.CheckBorderHot : p.CheckBorder;
			using (var fill = new SolidBrush(p.CheckBack)) g.FillEllipse(fill, circle);
			using (var pen = new Pen(ring, Math.Max(1f, side / 12f))) g.DrawEllipse(pen, circle);
			if (Checked)
			{
				var dot = Rectangle.Inflate(circle, -side / 4, -side / 4);
				using (var brush = new SolidBrush(ring)) g.FillEllipse(brush, dot);
			}
			g.SmoothingMode = smoothing;

			int textLeft = circle.Right + Gap;
			var area = new Rectangle(textLeft, 0, Math.Max(0, Width - textLeft), Height);
			var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
			TextRenderer.DrawText(g, Text, Font, area, Enabled ? ForeColor : p.Gray, flags);
			if (Focused && ShowFocusCues)
			{
				var used = TextRenderer.MeasureText(g, Text, Font, area.Size, flags);
				ControlPaint.DrawFocusRectangle(g, new Rectangle(textLeft, (Height - used.Height) / 2, Math.Min(used.Width, area.Width), used.Height), p.IsGachaSavior ? p.Accent : p.Text, BackColor);
			}
		}

		private int Side => Math.Max(11, (int)Math.Round(Font.Height * 0.8));
		private int Gap => (int)Math.Round(4 * DeviceDpi / 96f);

		public override Size GetPreferredSize(Size proposedSize)
		{
			if (Theme.PaletteFor(this) == null) return base.GetPreferredSize(proposedSize);
			var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine);
			return new Size(Padding.Horizontal + 1 + Side + Gap + text.Width, Padding.Vertical + Math.Max(Side, text.Height));
		}

		internal void Refit()
		{
			if (!AutoSize) return;
			AutoSize = false;
			AutoSize = true;
		}

		protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); if (Theme.IsThemed(this)) Invalidate(); }
		protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); if (Theme.IsThemed(this)) Invalidate(); }
	}
}
