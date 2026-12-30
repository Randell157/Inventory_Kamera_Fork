using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.9.0: what the scan-complete window shows. Built on the scan thread, shown on the window's.
	internal sealed class ScanReport
	{
		internal string Exported;                  // "Exported: 98 characters, …" or "Nothing was exported."
		internal List<string> Files = new List<string>();   // full paths, in the order written
		internal int Errors;
		internal Currency Currency;                // null when no currency file was written
		internal List<string> MissingObtainDates = new List<string>();   // 1.10.2: characters whose obtain date wasn't read
		internal List<SinceLastScan.Line> Since = new List<SinceLastScan.Line>();
		internal DateTime Now = DateTime.Now;

		internal string Folder => Files.Count > 0 ? Path.GetDirectoryName(Files[0]) : null;

		// "in C:\…\GenshinData", with an invisible break after each "\" so a long path without spaces wraps
		// between folders instead of running off the window.
		internal string FolderLine => Folder == null ? null : "in " + Folder.Replace("\\", "\\\u200B");

		private static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

		// "156 pulls available" (mockup 3A: the first thing shown when currency was counted).
		internal static string PullsHeadline(Currency c) =>
			c.PullsAvailable is int pulls ? $"{N(pulls)} {(pulls == 1 ? "pull" : "pulls")} available" : "Pulls available: not known";

		// How the pulls were counted: "19,789 primogems (123) + 25 Intertwined Fates + 42 Starglitter (8)." When one of
		// the three wasn't read, the numbers that were and why there's no sum. The Standard banner's fates on their own.
		internal static string PullsDetail(Currency c)
		{
			string text;
			if (c.PullsAvailable != null)
				text = $"{N(c.Primogems.Value)} primogems ({N(c.Primogems.Value / 160)}) + {N(c.IntertwinedFate.Value)} Intertwined {(c.IntertwinedFate == 1 ? "Fate" : "Fates")} + {N(c.Starglitter.Value)} Starglitter ({N(c.Starglitter.Value / 5)}).";
			else
			{
				var read = new List<string>();
				if (c.Primogems is int p) read.Add($"{N(p)} primogems");
				if (c.IntertwinedFate is int f) read.Add($"{N(f)} Intertwined {(f == 1 ? "Fate" : "Fates")}");
				if (c.Starglitter is int s) read.Add($"{N(s)} Starglitter");
				text = (read.Count > 0 ? "Read: " + string.Join(", ", read) + ". " : "") + "A number wasn't read: see the error log.";
			}
			if (c.AcquaintFate is int a) text += $" Standard banner: {N(a)} Acquaint {(a == 1 ? "Fate" : "Fates")}.";
			return text;
		}

		internal string ErrorText => Errors == 0 ? "No errors." : $"{Errors} {(Errors == 1 ? "error" : "errors")}: see the error log in the window.";

		// 1.10.2 Step 4c: shown under an "Obtain dates" heading above Errors when any character's date wasn't read.
		internal static string MissingDatesText(IReadOnlyList<string> names)
		{
			if (names == null || names.Count == 0) return null;
			if (names.Count <= 3) return "No date read for: " + string.Join(", ", names);
			return $"No date read for {names.Count} characters: {string.Join(", ", names.Take(3))}, and {names.Count - 3} more (see the log).";
		}
	}

	// The scan-complete window (mockup "currency-popup", 3A/4A), replacing Windows' message box, which can't hold an
	// Open folder button or follow dark mode. Laid out like the update popup: white text area, grey footer with the
	// buttons, the main one blue.
	internal sealed class ScanCompleteWindow : Form, IZoomed
	{
		private const int Width_ = 430, Edge = 16;

		internal static readonly Color Heading = Color.FromArgb(31, 58, 110);   // dark partner: Theme.Dark.Heading

		internal readonly ScanReport Report;
		internal readonly Button OpenFolder, Ok;
		private readonly List<(Control Line, int Before)> lines = new List<(Control, int)>();
		private readonly Panel footer = new Panel { BackColor = Color.FromArgb(240, 240, 240) };

		internal ScanCompleteWindow(ScanReport report)
		{
			Report = report;
			SuspendLayout();
			AutoScaleDimensions = new SizeF(96F, 96F);
			AutoScaleMode = AutoScaleMode.Dpi;
			Font = new Font("Segoe UI", 9F);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = MinimizeBox = false;
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			Text = "Scan complete";
			BackColor = Color.White;

			var bold = new Font("Segoe UI", 9F, FontStyle.Bold);
			fonts.Add(bold);
			void Add(string text, Color color, int before, Font font = null, bool heading = false)
			{
				var label = new ThemedLabel { Text = text, ForeColor = color, AutoSize = true, UseMnemonic = false };
				if (font != null) label.Font = font;
				if (heading) Theme.MarkHeading(label);
				Controls.Add(label);
				lines.Add((label, before));
			}

			if (report.Currency != null)
			{
				var big = new Font("Segoe UI Semibold", 16F);
				fonts.Add(big);
				Add(ScanReport.PullsHeadline(report.Currency), SystemColors.ControlText, 12, big, heading: true);
				Add(ScanReport.PullsDetail(report.Currency), SystemColors.GrayText, 2);
			}
			Add(report.Exported, SystemColors.ControlText, report.Currency != null ? 10 : 14);
			foreach (var since in report.Since)
			{
				Add(since.Heading(report.Now), Heading, 10, bold, heading: true);
				var line = new ColoredLine(since.Parts());
				Controls.Add(line);
				lines.Add((line, 2));
			}
			Add(report.Files.Count > 1 ? "Files" : "File", Heading, 10, bold, heading: true);
			foreach (var file in report.Files) Add(Path.GetFileName(file), SystemColors.ControlText, 2);
			if (report.Folder != null) Add(report.FolderLine, SystemColors.GrayText, 1);
			string missingDates = ScanReport.MissingDatesText(report.MissingObtainDates);
			if (missingDates != null)
			{
				Add("Obtain dates", Heading, 10, bold, heading: true);
				Add(missingDates, UserInterface.PreparingColor, 2, bold);
			}
			Add("Errors", Heading, 10, bold, heading: true);
			if (report.Errors == 0)
			{
				Add(report.ErrorText, SystemColors.ControlText, 2);
			}
			else
			{
				var link = new LinkLabel { Text = report.ErrorText, AutoSize = true, UseMnemonic = false, ForeColor = UserInterface.ErrorColor, LinkColor = UserInterface.ErrorColor, ActiveLinkColor = UserInterface.ErrorColor, VisitedLinkColor = UserInterface.ErrorColor };
				link.LinkClicked += (s, e) =>
				{
					var log = Path.Combine("logging", "InventoryKamera.log");
					try { System.Diagnostics.Process.Start(File.Exists(log) ? log : "logging"); }
					catch (Exception ex) { NLog.LogManager.GetCurrentClassLogger().Warn(ex, "Couldn't open the log"); }
				};
				Controls.Add(link);
				lines.Add((link, 2));
			}

			Controls.Add(footer);
			OpenFolder = new Button { Text = "Open folder", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 0, 6, 0), Enabled = report.Files.Count > 0 };
			OpenFolder.Click += (s, e) => ScanWindows.ShowInExplorer(report.Files);
			Ok = new Button { Text = "OK", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18, 0, 18, 0), DialogResult = DialogResult.OK };
			Ok.FlatStyle = FlatStyle.Flat;
			Ok.FlatAppearance.BorderSize = 0;
			Ok.BackColor = UpdatesForm.Blue;
			Ok.ForeColor = Color.White;
			Ok.Font = bold;
			footer.Controls.Add(OpenFolder);
			footer.Controls.Add(Ok);
			AcceptButton = CancelButton = Ok;
			ActiveControl = Ok;   // Enter is OK, never Open folder (a focused button becomes the default one)
			Ok.TabIndex = 0;
			OpenFolder.TabIndex = 1;
			Arrange(1f);
			ResumeLayout(true);
			Theme.AttachDialogChrome(this, footer);
			Theme.AttachPopup(this, StylePrimary);   // dark/Gacha Savior with Simple and Advanced (Gacha Savior with Classic)
		}

		private void StylePrimary()
		{
			var p = Theme.PaletteFor(this);
			if (p != null && p.IsGachaSavior)
			{
				Ok.BackColor = p.Primary;
				Ok.ForeColor = p.PrimaryText;
				Ok.FlatAppearance.MouseOverBackColor = p.PrimaryHover;
				Ok.FlatAppearance.MouseDownBackColor = p.PrimaryDown;
			}
			else
			{
				Ok.BackColor = UpdatesForm.Blue;
				Ok.ForeColor = Color.White;
				Ok.FlatAppearance.MouseOverBackColor = Color.Empty;
				Ok.FlatAppearance.MouseDownBackColor = Color.Empty;
			}
		}

		// Top-down, wrapping at the window's width; again after each zoom (zoomed text may wrap differently).
		private void Arrange(float f)
		{
			int S(int px) => (int)Math.Round(px * f);
			int width = S(Width_), y = 0, textWidth = width - 2 * S(Edge);
			foreach (var (line, before) in lines)
			{
				y += S(before);
				line.Location = new Point(S(Edge), y);
				if (line is ColoredLine colored) colored.Size = colored.Measure(textWidth);
				else
				{
					((Label)line).MaximumSize = new Size(textWidth, 0);
					line.Size = line.PreferredSize;
				}
				y += line.Height;
			}
			y += S(18);
			int top = S(10);
			foreach (var b in new[] { OpenFolder, Ok })
			{
				b.MinimumSize = new Size(0, S(28));
				b.Size = b.PreferredSize;
			}
			OpenFolder.Location = new Point(S(12), top);
			Ok.Location = new Point(width - S(12) - Ok.Width, top);
			footer.Bounds = new Rectangle(0, y, width, top + Math.Max(OpenFolder.Height, Ok.Height) + S(10));
			ClientSize = new Size(width, footer.Bottom);
		}

		void IZoomed.Zoomed(int percent) => Arrange(percent / (float)Zoom.Normal);

		private readonly List<Font> fonts = new List<Font>();

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			if (disposing) foreach (var font in fonts) font.Dispose();   // after the labels that use them
		}
	}

	// A line of text in pieces of different colours, wrapping between words: the "since" lines, with rises green and
	// falls red (mockup 4A). Pieces with no direction use the control's own text colour.
	internal sealed class ColoredLine : Control
	{
		internal readonly List<(string Text, bool? Up)> Parts;

		internal ColoredLine(IEnumerable<(string Text, bool? Up)> parts)
		{
			Parts = parts.ToList();
			Text = string.Join("", Parts.Select(p => p.Text));   // for screen readers and tests
			SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
			BackColor = Color.Transparent;
			SetStyle(ControlStyles.Selectable, false);   // text, not a stop for Tab or the focus
			TabStop = false;
		}

		private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
		private const TextFormatFlags DrawFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

		// Each word and where it goes, for a given width. A word's x is the width of the text before it on its line,
		// measured as one string, so the spacing is the font's own (word by word, the padding added up).
		private List<(string Word, bool? Up, Point At)> PlaceWords(int width, out int height)
		{
			var placed = new List<(string, bool?, Point)>();
			// Measured with a mark after it, less the mark alone: a run ending in a space measures too wide on its own.
			int mark = TextRenderer.MeasureText("|", Font, Size.Empty, Flags).Width;
			int Width(string text) => text.Length == 0 ? 0 : TextRenderer.MeasureText(text + "|", Font, Size.Empty, Flags).Width - mark;
			int lineHeight = TextRenderer.MeasureText("Ag", Font, Size.Empty, Flags).Height, y = 0;
			// Room for the padding each word is drawn with (see OnPaint), so the last word on a line isn't clipped.
			int padding = 2 * (int)Math.Ceiling(Font.Height / 6.0);   // TextRenderer's glyph-overhang padding, each side
			string line = "";
			foreach (var (text, up) in Parts)
				foreach (var word in System.Text.RegularExpressions.Regex.Split(text, @"(?<= )").Where(w => w.Length > 0))
				{
					if (line.Length > 0 && padding + Width(line + word.TrimEnd()) > width) { line = ""; y += lineHeight; }
					if (line.Length == 0 && word.Trim().Length == 0) continue;   // no space at the start of a line
					placed.Add((word, up, new Point(Width(line), y)));
					line += word;
				}
			height = y + lineHeight;
			return placed;
		}

		internal Size Measure(int width)
		{
			PlaceWords(width, out int height);
			return new Size(width, height);
		}

		internal Color ColorFor(bool? up)
		{
			if (up == null) return ForeColor;
			var p = Theme.PaletteFor(this);
			if (p != null) return up.Value ? p.Ok : p.Error;
			return up.Value ? UserInterface.OkColor : UserInterface.ErrorColor;
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			foreach (var (word, up, at) in PlaceWords(Width, out _))
				// Drawn with the padding a label's text gets (measured without it), so every word moves by the same inset
				// as the window's other lines and they all start at the same x (live scan 14 Dec 2026: these sat ~4 px left).
				TextRenderer.DrawText(e.Graphics, word.TrimEnd(), Font, new Rectangle(at, new Size(Width - at.X, Height - at.Y)), ColorFor(up), DrawFlags);
		}
	}
}
