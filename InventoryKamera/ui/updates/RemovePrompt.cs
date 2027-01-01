using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace InventoryKamera
{
	internal static class RemovePromptText
	{
		internal const string Title = "Old files moved", Heading = "You can delete the “Remove” folder";
		internal const string Delete = "Delete it for me", Again = "Try again", Open = "Open folder", Ok = "OK";
		internal const string Failed = "Couldn’t delete some files. Close anything that’s using the “Remove” folder, then try again.";

		internal static string Text(string version, int files, long bytes) => files == 1
			? $"Version {version} no longer uses 1 file ({Size(bytes)}). It moved it to the “Remove” folder inside the app’s folder. It’s safe to delete."
			: $"Version {version} no longer uses {files} files ({Size(bytes)}). It moved them to the “Remove” folder inside the app’s folder. They’re safe to delete.";

		// The folder itself stays when the user keeps something of their own in it.
		internal static string Done(long bytes, bool folderGone) =>
			folderGone ? $"✓ Deleted the “Remove” folder ({Size(bytes)} freed)." : $"✓ Deleted the old files ({Size(bytes)} freed). Anything else in “Remove” was left alone.";

		private static string Size(long bytes) => $"{Math.Max(1, (int)Math.Round(bytes / 1e6))} MB";
	}

	// 1.11.0 (mockup "verify-files", 1B): after an update moved unused files to the Remove folder. Shown once, when
	// they're moved. Enter and Esc mean OK, so a quick key press never deletes anything; Delete it for me keeps the
	// window open and says how it went.
	internal sealed class RemovePrompt : Form, IZoomed
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
		private const int Width_ = 400, Edge = 16;

		internal readonly Label Heading = new ThemedLabel(), Body = new ThemedLabel();
		internal readonly Button Delete = new Button(), Open = new Button(), Ok = new Button();
		private readonly Panel footer = new Panel { BackColor = Color.FromArgb(240, 240, 240) };
		private readonly string appDir;
		private bool headingShown = true, deleteShown = true, openShown = true;   // Visible reads false until the window shows

		internal RemovePrompt(string appDir, string version, int files)
		{
			this.appDir = appDir;
			SuspendLayout();
			AutoScaleDimensions = new SizeF(96F, 96F);
			AutoScaleMode = AutoScaleMode.Dpi;
			Font = new Font("Segoe UI", 9F);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = MinimizeBox = false;
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			Text = RemovePromptText.Title;
			BackColor = Color.White;
			ClientSize = new Size(Width_, 150);

			Heading.Text = RemovePromptText.Heading;
			Heading.Font = new Font("Segoe UI", 11.5F);
			Heading.ForeColor = Color.FromArgb(0, 51, 153);
			Theme.MarkHeading(Heading);
			Body.Text = RemovePromptText.Text(version, files, AppFiles.RemovedBytes(appDir));
			foreach (var label in new[] { Heading, Body })
			{
				label.AutoSize = true;
				((ThemedLabel)label).UseMnemonic = false;
				Controls.Add(label);
			}

			// Tab order: OK first, the delete button last.
			Controls.Add(footer);
			foreach (var (button, text) in new[] { (Ok, RemovePromptText.Ok), (Open, RemovePromptText.Open), (Delete, RemovePromptText.Delete) })
			{
				button.Text = text;
				button.AutoSize = true;
				button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
				button.Padding = new Padding(6, 0, 6, 0);
				footer.Controls.Add(button);
			}
			Ok.FlatStyle = FlatStyle.Flat;
			Ok.FlatAppearance.BorderSize = 0;
			Ok.BackColor = UpdatesForm.Blue;
			Ok.ForeColor = Color.White;
			Ok.Font = new Font(Font, FontStyle.Bold);
			Ok.DialogResult = DialogResult.OK;
			AcceptButton = CancelButton = Ok;
			ActiveControl = Ok;
			Open.Click += (s, e) => AppFiles.OpenRemoveFolder(appDir);
			Delete.Click += (s, e) => DeleteFiles();

			Arrange();
			ResumeLayout(true);
			Theme.AttachDialogChrome(this, footer);
			Theme.AttachPopup(this, StyleOk);
		}

		private void StyleOk()
		{
			var p = Theme.PaletteFor(this);
			bool gs = p != null && p.IsGachaSavior;
			Ok.BackColor = gs ? p.Primary : UpdatesForm.Blue;
			Ok.ForeColor = gs ? p.PrimaryText : Color.White;
			Ok.FlatAppearance.MouseOverBackColor = gs ? p.PrimaryHover : Color.Empty;
			Ok.FlatAppearance.MouseDownBackColor = gs ? p.PrimaryDown : Color.Empty;
		}

		internal void DeleteFiles()
		{
			long bytes = AppFiles.RemovedBytes(appDir);
			bool deleted = AppFiles.DeleteRemoved(appDir);
			Body.Text = deleted ? RemovePromptText.Done(bytes, !System.IO.Directory.Exists(System.IO.Path.Combine(appDir, AppFiles.RemoveFolder))) : RemovePromptText.Failed;
			Body.ForeColor = deleted ? UpdatesForm.Green : UpdatesForm.Red;
			Heading.Visible = headingShown = false;
			Delete.Text = RemovePromptText.Again;
			ActiveControl = Ok;   // before the buttons that had the focus go
			Delete.Visible = deleteShown = Open.Visible = openShown = !deleted;
			Arrange();
		}

		// Top-down text, then the buttons: OK and Open folder on the right, Delete it for me apart on the left.
		// The factor is the window's own (the zoom and Windows' scaling together).
		private void Arrange()
		{
			float f = ClientSize.Width / (float)Width_;
			int S(int px) => (int)Math.Round(px * f);
			int width = ClientSize.Width, y = S(12);
			foreach (var label in new[] { Heading, Body })
			{
				if (label == Heading && !headingShown) continue;
				label.MaximumSize = new Size(width - 2 * S(Edge), 0);
				label.Location = new Point(S(Edge), y);
				label.Size = label.PreferredSize;
				y += label.Height + S(4);
			}
			y += S(14);
			foreach (var button in new[] { Ok, Open, Delete })
			{
				button.MinimumSize = new Size(0, S(28));
				button.Size = button.PreferredSize;
			}
			Ok.Location = new Point(width - S(12) - Ok.Width, S(10));
			Open.Location = new Point(Ok.Left - S(8) - Open.Width, S(10));
			Delete.Location = new Point(S(12), S(10));
			int height = Math.Max(Ok.Height, Math.Max(openShown ? Open.Height : 0, deleteShown ? Delete.Height : 0));
			footer.Bounds = new Rectangle(0, y, width, S(10) + height + S(10));
			ClientSize = new Size(width, footer.Bottom);
		}

		void IZoomed.Zoomed(int percent) => Arrange();

		// Once per launch, after the update check. Waits until the version before has closed (it may still hold its
		// files), and while a scan or another window of the app is open, then moves the files and says so.
		internal static async Task ShowWhenReadyAsync(Func<Form> owner, string appDir)
		{
			if (!AppFiles.AnyUnused(appDir)) return;
			Form window;
			do
			{
				await Task.Delay(3000);
				window = owner();
				if (window == null || window.IsDisposed) return;
			}
			// CanFocus: Windows disables the app's window under any dialog, its own message boxes included.
			while (ScanSession.IsRunning || !window.CanFocus);
			var moved = AppFiles.MoveUnused(appDir);
			if (moved.Count == 0) return;
			using (var prompt = new RemovePrompt(appDir, LookContext.VersionText, moved.Count))
			{
				Zoom.Apply(prompt, Zoom.Current(window));
				Logger.Info("Remove folder popup shown");
				prompt.ShowDialog(window);
			}
		}
	}
}
