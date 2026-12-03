using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.8.0 step 5: Windows draws a group box's border and a round button light whatever their colours say.
	// In dark mode (Theme) these draw themselves in palette A; in light they're the normal Windows controls.

	internal sealed class ThemedGroupBox : GroupBox
	{
		public ThemedGroupBox()
		{
			SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
		}

		// Advanced's highlight outline (Simple's "Change" links) while dark; Empty draws the normal border.
		// In light, Advanced draws its outline from the Paint event, which this dark drawing doesn't raise.
		internal Color Outline { get; set; } = Color.Empty;

		protected override void OnPaint(PaintEventArgs e)
		{
			if (!Theme.IsDarkFor(this)) { base.OnPaint(e); return; }
			var g = e.Graphics;
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);
			var flags = TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
			var text = TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags);
			int top = text.Height / 2;
			int left = (int)Math.Round(7 * DeviceDpi / 96f * Font.Size / 9f);   // where Windows puts the title, grown with the font
			var smoothing = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			bool lit = !Outline.IsEmpty;
			using (var pen = new Pen(lit ? Outline : Theme.Dark.Border, lit ? 2 : 1))
			using (var path = Rounded(lit ? new RectangleF(1, top + 1, Width - 2.5f, Height - top - 2.5f) : new RectangleF(0.5f, top + 0.5f, Width - 1.5f, Height - top - 1.5f), 3))
				g.DrawPath(pen, path);
			g.SmoothingMode = smoothing;
			if (Text.Length == 0) return;
			var title = new Rectangle(left - 2, 0, text.Width + 4, text.Height);
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, title);
			TextRenderer.DrawText(g, Text, Font, new Point(left, 0), Enabled ? ForeColor : Theme.Dark.Gray, flags);
		}

		private static GraphicsPath Rounded(RectangleF r, float radius)
		{
			var path = new GraphicsPath();
			float d = radius * 2;
			path.AddArc(r.Left, r.Top, d, d, 180, 90);
			path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
			path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
			path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
			path.CloseFigure();
			return path;
		}
	}

	// Windows draws a greyed label embossed (a light copy under a dark one), which reads badly on a dark
	// window. In dark mode a greyed label is drawn in plain grey instead.
	internal class ThemedLabel : Label
	{
		protected override void OnPaint(PaintEventArgs e)
		{
			if (Enabled || !Theme.IsDarkFor(this)) { base.OnPaint(e); return; }
			Greyed.PaintLabel(this, e.Graphics);
		}
	}

	// Greyed text in dark mode. Windows draws a greyed label or link embossed, and a greyed flat button's
	// text in a shade of its own background, which is nearly invisible on a dark window. These draw it in
	// plain grey instead (Theme hooks them onto every button and link label of a dark window).
	internal static class Greyed
	{
		internal static void PaintLabel(Label label, Graphics g)
		{
			using (var back = new SolidBrush(label.BackColor)) g.FillRectangle(back, label.ClientRectangle);
			var area = new Rectangle(label.Padding.Left, label.Padding.Top, label.ClientSize.Width - label.Padding.Horizontal, label.ClientSize.Height - label.Padding.Vertical);
			// The flags Label itself draws with, so the text sits where it would when not greyed.
			var flags = TextFormatFlags.TextBoxControl | (label.AutoSize && !label.Text.Contains("\n") ? TextFormatFlags.SingleLine : TextFormatFlags.WordBreak) | (label.UseMnemonic ? 0 : TextFormatFlags.NoPrefix) | (label.AutoEllipsis ? TextFormatFlags.EndEllipsis : 0);
			TextRenderer.DrawText(g, label.Text, label.Font, area, Theme.Dark.Gray, flags | Align(label.TextAlign));
		}

		internal static void PaintButton(Button button, Graphics g)
		{
			var all = button.ClientRectangle;
			using (var back = new SolidBrush(button.BackColor)) g.FillRectangle(back, all);
			int border = button.FlatAppearance.BorderSize;
			if (border > 0)
				using (var pen = new Pen(button.FlatAppearance.BorderColor.IsEmpty ? Theme.Dark.ButtonBorder : button.FlatAppearance.BorderColor, border))
					g.DrawRectangle(pen, new Rectangle(all.X + border / 2, all.Y + border / 2, all.Width - border, all.Height - border));
			var area = Rectangle.Inflate(all, -(border + button.Padding.Left + 2), -(border + button.Padding.Top + 2));
			var flags = TextFormatFlags.WordBreak | (button.UseMnemonic ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix) | Align(button.TextAlign);
			TextRenderer.DrawText(g, button.Text, button.Font, area, Theme.Dark.Gray, flags);
		}

		internal static TextFormatFlags Align(ContentAlignment alignment)
		{
			int align = (int)alignment;
			const int top = 0x7, middle = 0x70, center = 0x222, right = 0x444;   // ContentAlignment bit groups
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
			if (!Theme.IsDarkFor(this)) { base.OnPaint(e); return; }
			var g = e.Graphics;
			using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

			int side = Side;
			var circle = new Rectangle(Padding.Left + 1, (Height - side) / 2, side - 1, side - 1);
			var smoothing = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			var ring = !Enabled ? Theme.Dark.Disabled : Checked ? Theme.Dark.Accent : hot ? Theme.Dark.CheckBorderHot : Theme.Dark.CheckBorder;
			using (var fill = new SolidBrush(Theme.Dark.CheckBack)) g.FillEllipse(fill, circle);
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
			TextRenderer.DrawText(g, Text, Font, area, Enabled ? ForeColor : Theme.Dark.Gray, flags);
			if (Focused && ShowFocusCues)
			{
				var used = TextRenderer.MeasureText(g, Text, Font, area.Size, flags);
				ControlPaint.DrawFocusRectangle(g, new Rectangle(textLeft, (Height - used.Height) / 2, Math.Min(used.Width, area.Width), used.Height), Theme.Dark.Text, BackColor);
			}
		}

		// The circle is sized from the font, so it grows with View → Zoom like the text.
		private int Side => Math.Max(11, (int)Math.Round(Font.Height * 0.8));
		private int Gap => (int)Math.Round(4 * DeviceDpi / 96f);

		// Windows sizes a round button for its own fixed-size circle; in dark the circle grows with the font,
		// so the text needs the room it takes.
		public override Size GetPreferredSize(Size proposedSize)
		{
			if (!Theme.IsDarkFor(this)) return base.GetPreferredSize(proposedSize);
			var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine);
			return new Size(Padding.Horizontal + 1 + Side + Gap + text.Width, Padding.Vertical + Math.Max(Side, text.Height));
		}

		// Called when the theme changes, so an AutoSize button takes its new size.
		internal void Refit()
		{
			if (!AutoSize) return;
			AutoSize = false;
			AutoSize = true;
		}

		protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); if (Theme.IsDarkFor(this)) Invalidate(); }
		protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); if (Theme.IsDarkFor(this)) Invalidate(); }
	}
}
