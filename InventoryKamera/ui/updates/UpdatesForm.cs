using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace InventoryKamera
{
	// Options → Updates… (1.7, mockup 1A): the app and the game data in one window. Inventory Kamera on top
	// (your version, the latest release and its notes; Skip this version / Remind me later / Update…), the
	// game data below (your tables' game version and the newest; Remind me later / Update game data, or
	// "Download again"); at the bottom when it last checked, "Check when the app starts" (1.9.2; was "Check once a day
	// by itself"), Check now, Close.
	public sealed class UpdatesForm : Form, IZoomed
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
		private static Properties.Settings Settings => Properties.Settings.Default;

		internal static readonly Color Blue = Color.FromArgb(0, 103, 192), Green = Color.FromArgb(0, 110, 0), Red = Color.FromArgb(192, 0, 0);

		private readonly Func<Task<UpdateResult>> check;
		private readonly Func<bool, Task<(bool Ok, string Message)>> updateGameData;
		private readonly Func<DateTime> now;
		private readonly Func<UpdateResult, IProgress<string>, Task> install;
		private readonly Func<string, bool> confirm;
		private readonly Action restart;

		// Inventory Kamera
		internal readonly Label AppBadge = Badge(), AppYouHave = new ThemedLabel(), AppLatest = new ThemedLabel(), AppMessage = new ThemedLabel();
		internal readonly LinkLabel AppHint = new LinkLabel();   // under the buttons: what Update does, then its progress or why it stopped
		internal readonly TextBox Notes = new TextBox();
		internal readonly Button Skip = new Button(), AppLater = new Button(), UpdateApp = new Button();
		// Game data
		internal readonly Label DataBadge = Badge(), DataHave = new ThemedLabel(), DataNewest = new ThemedLabel(), DataMessage = new ThemedLabel();
		internal readonly Button DataLater = new Button(), UpdateData = new Button();
		internal readonly LinkLabel DownloadAgain = new LinkLabel();
		internal readonly Label DownloadAgainNote = new ThemedLabel();   // GitLab's limit, beside Download again
		// Footer
		internal readonly Label LastChecked = new ThemedLabel();
		internal readonly CheckBox Daily = new ZoomCheckBox();
		internal readonly Button CheckNow = new Button(), Close_ = new Button();
		private Panel appPanel, dataPanel;
		private Label appHeading, dataHeading;
		// 1.11.0: Verify files (mockup "verify-files", 2A / 3A), in the Inventory Kamera part
		internal readonly LinkLabel VerifyLink = new LinkLabel(), VerifyText = new LinkLabel();
		internal readonly Label VerifyNote = new ThemedLabel(), VerifyHeading = new ThemedLabel();
		internal readonly TextBox VerifyList = new TextBox();
		internal readonly Button Repair = new Button();

		internal UpdateResult Result { get; private set; }
		internal bool Busy { get; private set; }

		public UpdatesForm() : this(() => UpdateNotice.CheckNowAsync(), AppStartup.UpdateGameDataAsync, () => DateTime.Now,
			(release, progress) => SelfUpdate.InstallAsync(release, Application.StartupPath, progress), null, RestartApp) { }

		internal UpdatesForm(Func<Task<UpdateResult>> check, Func<bool, Task<(bool Ok, string Message)>> updateGameData, Func<DateTime> now,
			Func<UpdateResult, IProgress<string>, Task> install = null, Func<string, bool> confirm = null, Action restart = null)
		{
			this.check = check;
			this.updateGameData = updateGameData;
			this.now = now;
			this.install = install;
			this.confirm = confirm ?? (text => MessageBox.Show(this, text, "Update Inventory Kamera", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK);
			this.restart = restart;

			SuspendLayout();
			AutoScaleDimensions = new SizeF(96F, 96F);
			AutoScaleMode = AutoScaleMode.Dpi;
			Font = new Font("Segoe UI", 9F);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = MinimizeBox = false;
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			ClientSize = new Size(504, 488);
			Text = "Updates";

			BuildApp();
			BuildData();
			BuildFooter();
			ResumeLayout(true);
			Theme.AttachDialogChrome(this);
			Theme.AttachPopup(this, ApplyThemeExtras);   // 1.8.0 / 1.10.0: follows dark and Gacha Savior themes
			PositionDynamic();

			// Close is greyed while busy, but Alt+F4 isn't: a download would go on and restart the app later. The restart itself closes with another reason.
			FormClosing += (s, e) => { if (Busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
			Shown += async (s, e) => { if (Result == null) await RunCheckAsync(); };
			ShowResult(UpdateNotice.Last);
			// 1.9.2 (your screenshot): the notes box was the first control that takes focus, and a text box
			// selects all its text when it gets focus that way, so the notes opened highlighted. The window opens
			// on Close instead (not Update…, so Enter can't start a download).
			ActiveControl = Close_;
		}

		// Opens the window over the open look (not during a scan), at the same zoom. startWith runs once it's
		// on screen: the launch popup's Update now / Update game data, already confirmed there.
		internal static void ShowFor(Form owner, Func<UpdatesForm, Task> startWith = null)
		{
			if (ScanSession.IsRunning) return;
			using (var window = new UpdatesForm())
			{
				Zoom.Apply(window, Zoom.Current(owner));
				if (startWith != null) window.Shown += async (s, e) => await startWith(window);
				window.ShowDialog(owner);
			}
		}

		// Set when the launch popup's Update now was clicked: the download starts without asking again.
		internal bool AlreadyConfirmed { get; set; }

		#region Building

		private static Label Badge()
		{
			var badge = new ThemedLabel { Text = "New", AutoSize = true, BackColor = Blue, ForeColor = Color.White, Padding = new Padding(4, 0, 4, 1), Visible = false };
			badge.Paint += (s, e) =>
			{
				var p = Theme.PaletteFor(badge);
				if (p == null || !p.IsGachaSavior) return;
				using (var pen = new Pen(p.BadgeBorder))
					e.Graphics.DrawRectangle(pen, 0, 0, badge.Width - 1, badge.Height - 1);
			};
			return badge;
		}

		private Panel Section(string title, Label badge, Rectangle bounds, out Label headingOut)
		{
			var panel = new Panel { Bounds = bounds, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
			panel.Paint += (s, e) =>
			{
				var p = Theme.PaletteFor(panel);
				if (p == null || !p.IsGachaSavior) return;
				using (var path = ThemedGroupBox.RoundedRect(new RectangleF(0.5f, 0.5f, panel.Width - 1.5f, panel.Height - 1.5f), 3))
				using (var pen = new Pen(p.Border))
				{
					e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
					e.Graphics.DrawPath(pen, path);
				}
			};
			var heading = headingOut = new ThemedLabel { Text = title, AutoSize = true, Font = new Font("Segoe UI", 10F, FontStyle.Bold), ForeColor = Color.FromArgb(31, 58, 110), Location = new Point(10, 8) };
			Theme.MarkHeading(heading);
			panel.Controls.Add(heading);
			badge.Location = new Point(10 + TextRenderer.MeasureText(title, heading.Font).Width + 6, 10);
			panel.Controls.Add(badge);
			Controls.Add(panel);
			return panel;
		}

		private static void Pair(Control parent, string caption, Label value, int y)
		{
			parent.Controls.Add(new ThemedLabel { Text = caption, Bounds = new Rectangle(10, y, 100, 18) });
			value.SetBounds(112, y, 370, 18);
			parent.Controls.Add(value);
		}

		private static void Primary(Button button)
		{
			button.FlatStyle = FlatStyle.Flat;
			button.FlatAppearance.BorderSize = 0;
			button.BackColor = Blue;
			button.ForeColor = Color.White;
			button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
			button.EnabledChanged += (s, e) => StylePrimary(button);
			StylePrimary(button);
		}

		private static void StylePrimary(Button button)
		{
			var p = Theme.PaletteFor(button);
			if (p != null && p.IsGachaSavior)
			{
				button.BackColor = button.Enabled ? p.Primary : p.ButtonOff;
				button.ForeColor = button.Enabled ? p.PrimaryText : p.DisabledText;
				button.FlatAppearance.BorderSize = button.Enabled ? 0 : 1;
				button.FlatAppearance.BorderColor = p.Border;
				button.FlatAppearance.MouseOverBackColor = p.PrimaryHover;
				button.FlatAppearance.MouseDownBackColor = p.PrimaryDown;
				return;
			}
			button.FlatAppearance.BorderSize = 0;
			button.FlatAppearance.BorderColor = Color.Empty;
			button.FlatAppearance.MouseOverBackColor = Color.Empty;
			button.FlatAppearance.MouseDownBackColor = Color.Empty;
			button.BackColor = button.Enabled ? Blue : (p != null ? p.ButtonOff : Color.FromArgb(220, 220, 220));
			button.ForeColor = button.Enabled ? Color.White : (p != null ? p.Gray : SystemColors.GrayText);
		}

		private void ApplyThemeExtras()
		{
			var p = Theme.PaletteFor(this);
			bool gs = p != null && p.IsGachaSavior;
			if (appPanel != null) appPanel.BorderStyle = gs ? BorderStyle.None : BorderStyle.FixedSingle;
			if (dataPanel != null) dataPanel.BorderStyle = gs ? BorderStyle.None : BorderStyle.FixedSingle;
			foreach (var badge in new[] { AppBadge, DataBadge })
			{
				badge.BackColor = gs ? p.BadgeBack : Blue;
				badge.ForeColor = gs ? p.BadgeText : Color.White;
				badge.Invalidate();
			}
			StylePrimary(UpdateApp);
			StylePrimary(UpdateData);
			StylePrimary(Repair);
			ApplyBoldFont(VerifyHeading, Checked != null && Checked.Problems.Count > 0);
			ApplyBoldFont(AppLatest, Result != null && Result.AppNewer);
			ApplyBoldFont(DataNewest, Result != null && Result.DataNewer);
			PositionDynamic();
		}

		private void ApplyBoldFont(Label label, bool bold)
		{
			if (label == null) return;
			if (!bold) { label.ResetFont(); return; }
			var p = Theme.PaletteFor(this);
			label.Font = p != null && p.UseGachaFonts
				? ThemeFonts.Body(Font.Size, FontStyle.Bold, Font.Unit)
				: new Font(Font, FontStyle.Bold);
		}

		// Keep badges and the GitLab note clear of Cinzel headings and Nunito Sans link text across themes/zooms.
		private void PositionDynamic()
		{
			int gap = (int)Math.Round(6 * Zoom.Current(this) / 100f);
			if (appHeading != null) AppBadge.Left = appHeading.Left + appHeading.PreferredWidth + gap;
			if (dataHeading != null) DataBadge.Left = dataHeading.Left + dataHeading.PreferredWidth + gap;
			if (DownloadAgain != null && DownloadAgainNote != null)
				DownloadAgainNote.Left = DownloadAgain.Left + DownloadAgain.PreferredWidth + (int)Math.Round(8 * Zoom.Current(this) / 100f);
			VerifyNote.Left = VerifyLink.Left + VerifyLink.PreferredWidth + (int)Math.Round(8 * Zoom.Current(this) / 100f);
			PlaceVerify();
		}

		void IZoomed.Zoomed(int percent) => PositionDynamic();

		private void BuildApp()
		{
			var app = appPanel = Section("Inventory Kamera", AppBadge, new Rectangle(10, 10, 484, 270), out appHeading);
			Pair(app, "You have", AppYouHave, 36);
			Pair(app, "Latest", AppLatest, 56);
			Notes.Multiline = true;
			Notes.ReadOnly = true;
			Notes.ScrollBars = ScrollBars.Vertical;
			Notes.BackColor = Color.FromArgb(251, 251, 251);
			Notes.SetBounds(10, 80, 462, 88);
			Notes.AccessibleName = "Release notes";
			app.Controls.Add(Notes);
			AppMessage.SetBounds(10, 80, 462, 40);
			app.Controls.Add(AppMessage);

			Skip.Text = "Skip this version";
			Skip.SetBounds(150, 198, 120, 28);
			Skip.Click += (s, e) => SkipVersion();
			AppLater.Text = "Remind me later";
			AppLater.SetBounds(276, 198, 110, 28);
			AppLater.Click += (s, e) => RemindApp();
			UpdateApp.Text = "Update…";
			UpdateApp.SetBounds(392, 198, 80, 28);
			Primary(UpdateApp);
			UpdateApp.Click += async (s, e) => await InstallAppAsync();
			app.Controls.AddRange(new Control[] { Skip, AppLater, UpdateApp });
			AppHint.SetBounds(10, 230, 462, 34);
			AppHint.LinkColor = AppHint.ActiveLinkColor = AppHint.VisitedLinkColor = Blue;
			AppHint.LinkClicked += (s, e) => OpenRelease();
			Hint(UpdateHint, SystemColors.GrayText);
			app.Controls.Add(AppHint);

			VerifyLink.Text = "Verify files";
			VerifyLink.AutoSize = true;
			VerifyLink.Location = new Point(10, 102);
			VerifyLink.LinkClicked += async (s, e) => await VerifyAsync();
			VerifyNote.Text = VerifyNoteText;
			VerifyNote.AutoSize = true;
			VerifyNote.ForeColor = SystemColors.GrayText;
			VerifyNote.Location = new Point(90, 102);
			VerifyHeading.SetBounds(10, 122, 462, 18);
			VerifyList.Multiline = true;
			VerifyList.ReadOnly = true;
			VerifyList.WordWrap = false;
			VerifyList.ScrollBars = ScrollBars.Vertical;
			VerifyList.BackColor = Color.FromArgb(251, 251, 251);
			VerifyList.SetBounds(10, 142, 462, 44);
			VerifyList.AccessibleName = "Files that need repair";
			VerifyText.SetBounds(10, 190, 462, 36);
			VerifyText.LinkColor = VerifyText.ActiveLinkColor = VerifyText.VisitedLinkColor = Blue;
			VerifyText.LinkClicked += (s, e) => verifyLink?.Invoke();
			Repair.Text = "Repair";
			Repair.SetBounds(392, 234, 80, 28);
			Primary(Repair);
			Repair.Click += async (s, e) => await RepairAsync();
			app.Controls.AddRange(new Control[] { VerifyLink, VerifyNote, VerifyHeading, VerifyList, VerifyText, Repair });
		}

		private void BuildData()
		{
			var data = dataPanel = Section("Game data", DataBadge, new Rectangle(10, 290, 484, 146), out dataHeading);
			Pair(data, "Lookup tables", DataHave, 36);
			Pair(data, "Newest", DataNewest, 56);
			DataMessage.SetBounds(10, 80, 462, 34);
			data.Controls.Add(DataMessage);
			DownloadAgain.Text = "Download again";
			DownloadAgain.AutoSize = true;
			DownloadAgain.Location = new Point(10, 114);
			DownloadAgain.LinkClicked += async (s, e) => await UpdateGameDataAsync(force: true);
			data.Controls.Add(DownloadAgain);
			// Download again fetches every file from GitLab, which refuses for a while after a few downloads (429).
			DownloadAgainNote.Text = DownloadAgainNoteText;
			DownloadAgainNote.AutoSize = true;
			DownloadAgainNote.ForeColor = SystemColors.GrayText;
			DownloadAgainNote.Location = new Point(DownloadAgain.Left + DownloadAgain.PreferredWidth + 8, DownloadAgain.Top);
			data.Controls.Add(DownloadAgainNote);
			DataLater.Text = "Remind me later";
			DataLater.SetBounds(232, 110, 110, 28);
			DataLater.Click += (s, e) => RemindData();
			UpdateData.Text = "Update game data";
			UpdateData.SetBounds(348, 110, 124, 28);
			Primary(UpdateData);
			UpdateData.Click += async (s, e) => await UpdateGameDataAsync(force: false);
			data.Controls.AddRange(new Control[] { DataLater, UpdateData });
		}

		private void BuildFooter()
		{
			LastChecked.SetBounds(10, 448, 170, 18);
			LastChecked.ForeColor = SystemColors.GrayText;
			Controls.Add(LastChecked);
			Daily.Text = "Check when the app starts";   // 1.9.2: the app version at every start, game data once a day
			Daily.AutoSize = true;
			Daily.Location = new Point(10, 466);
			Daily.DataBindings.Add(new Binding("Checked", Settings, "AutoCheckUpdates", true, DataSourceUpdateMode.OnPropertyChanged));
			Controls.Add(Daily);
			CheckNow.Text = "Check now";
			CheckNow.SetBounds(324, 450, 90, 28);
			CheckNow.Click += async (s, e) => await RunCheckAsync();
			Controls.Add(CheckNow);
			Close_.Text = "Close";
			Close_.SetBounds(420, 450, 74, 28);
			Close_.DialogResult = DialogResult.Cancel;
			Controls.Add(Close_);
			CancelButton = Close_;
		}

		#endregion Building

		// Fills both parts from a check's result (null: not checked yet this launch).
		internal void ShowResult(UpdateResult result)
		{
			Result = result;
			var current = result?.Current ?? new OnlineUpdateSource().Current;
			AppYouHave.Text = current.ToString(3);
			LastChecked.Text = Updates.LastCheckedText(Settings.LastUpdateCheck, now());

			bool appNew = result != null && result.AppNewer;
			bool skipped = appNew && Equals(Updates.TagVersion(Settings.SkippedAppVersion), result.Latest);
			AppBadge.Visible = appNew && !skipped;
			AppLatest.Text = result?.LatestTag == null ? "" : $"{result.Latest?.ToString(3) ?? result.LatestTag}" + (result.Published == null ? "" : " · released " + Updates.DateText(result.Published));
			ApplyBoldFont(AppLatest, appNew);
			Notes.Text = appNew ? result.Notes : "";
			Notes.Select(0, 0);   // never highlighted, even if it gets focus later (e.g. Check now greyed while focused)
			Notes.Visible = appNew;
			Skip.Visible = AppLater.Visible = UpdateApp.Visible = AppHint.Visible = appNew;
			if (appNew) Hint(UpdateHint, SystemColors.GrayText);
			Skip.Enabled = !skipped;
			AppMessage.Visible = !appNew;
			if (result == null) Message(AppMessage, "Checking…", SystemColors.GrayText);
			else if (result.AppError != null) Message(AppMessage, result.AppError, Red);
			else if (!appNew) Message(AppMessage, "✓ This is the latest version.", Green);
			offering = appNew;
			ShowVerify();

			var local = result?.DataLocal ?? AppStartup.Database?.LocalVersion;
			DataHave.Text = local == null ? "None yet" : "Genshin Impact " + local.ToString(2);
			bool dataNew = result != null && result.DataNewer;
			DataBadge.Visible = dataNew;
			DataNewest.Text = result?.DataRemote == null ? "" : result.DataRemote.ToString(2) +
				Updates.DataCheckedText(Settings.LastDataCheck, Settings.LastUpdateCheck, now());   // 1.9.2: game data may be from an earlier check
			ApplyBoldFont(DataNewest, dataNew);
			DataLater.Visible = UpdateData.Visible = dataNew;
			DownloadAgain.Visible = DownloadAgainNote.Visible = result != null && !dataNew && result.DataError == null;
			if (result == null) Message(DataMessage, "Checking…", SystemColors.GrayText);
			else if (result.DataError != null) Message(DataMessage, result.DataError, Red);
			else if (dataNew) Message(DataMessage, $"New characters, weapons and artifact sets for {result.DataRemote.ToString(2)}. Scans need it to name them. Downloaded from GitLab.", SystemColors.ControlText);
			else Message(DataMessage, "✓ Up to date.", Green);
		}

		private static void Message(Label label, string text, Color color)
		{
			label.Text = text;
			label.ForeColor = color;
		}

		private void SetBusy(bool busy)
		{
			Busy = busy;
			CheckNow.Enabled = Close_.Enabled = UpdateData.Enabled = DataLater.Enabled = DownloadAgain.Enabled = VerifyLink.Enabled = Repair.Enabled = !busy;
			ControlBox = !busy;
			// Greying Close while busy moved the focus to the next control (the notes, or the switch); back on Close.
			if (!busy) ActiveControl = Close_;
		}

		internal async Task RunCheckAsync()
		{
			SetBusy(true);
			CheckNow.Text = "Checking…";
			try { ShowResult(await check()); }
			catch (Exception ex) { Logger.Warn(ex, "Update check failed"); }
			finally
			{
				CheckNow.Text = "Check now";
				SetBusy(false);
			}
		}

		internal void SkipVersion()
		{
			if (Result?.LatestTag == null) return;
			Settings.SkippedAppVersion = Result.LatestTag;
			Settings.Save();
			Logger.Info("Skipped app version {0}", Result.LatestTag);
			ShowResult(Result);
			Message(AppMessage, $"Skipped {Result.Latest?.ToString(3)}. You'll be told about the next version.", SystemColors.ControlText);
			AfterChoice(app: true);
			UpdateNotice.Refresh();
		}

		internal void RemindApp()
		{
			Settings.AppRemindAfter = now() + Updates.Daily;
			Settings.Save();
			Logger.Info("App update: remind me later (after {0})", Settings.AppRemindAfter);
			Message(AppMessage, "OK, it'll be mentioned again tomorrow.", SystemColors.ControlText);
			AfterChoice(app: true);
			UpdateNotice.Refresh();
		}

		internal void RemindData()
		{
			Settings.DataRemindAfter = now() + Updates.Daily;
			Settings.Save();
			Logger.Info("Game data update: remind me later (after {0})", Settings.DataRemindAfter);
			Message(DataMessage, "OK, it'll be mentioned again tomorrow. Scans may not name the newest items until then.", SystemColors.ControlText);
			DataLater.Visible = UpdateData.Visible = false;
			UpdateNotice.Refresh();
		}

		// After Skip or Remind me later the notes and buttons give way to a one-line answer.
		private void AfterChoice(bool app)
		{
			if (!app) return;
			Notes.Visible = Skip.Visible = AppLater.Visible = AppHint.Visible = false;
			AppMessage.Visible = true;
			AppBadge.Visible = false;
			offering = false;
			Checked = null;
			ShowVerify();
		}

		#region Verify files and Repair (1.11.0)

		internal const string VerifyNoteText = "Checks for missing or damaged app files.", VerifyingText = "Checking files…";
		internal const string RepairFailed = "Repair didn’t work, so nothing was changed.";
		internal const string RestartFailed = "The files were replaced, but the app couldn’t restart. Close it and open it again.";
		private const string RepairedArgument = "--repaired";

		// Compares the app's files with its list, off the window's thread. Tests replace it.
		internal Func<Task<FileCheck>> CheckFiles = () => Task.Run(() => AppFiles.Check(Application.StartupPath));
		// The last check's result; null before one.
		internal FileCheck Checked { get; private set; }
		// How many files Repair is putting back, for the new app to say so.
		internal static string RestartArguments { get; private set; } = "";
		private bool offering;   // the newer version's notes and buttons are showing
		private bool Newer => Result != null && Result.AppNewer;   // also after Skip or Remind me later, when only Update… is left
		private Action verifyLink;

		internal static string RepairText(string version, long zipBytes) =>
			$"Repair downloads Inventory Kamera {version}{(zipBytes > 0 ? $" ({SelfUpdate.SizeText(zipBytes)})" : "")} from GitHub, replaces these files, and restarts the app. It keeps your settings, game data, logs, and exports.";

		internal static string ProblemsText(int count) => count == 1 ? "✕ 1 file needs repair" : $"✕ {count} files need repair";
		internal static string MovedText(int count) => $"Moved {count} unused {(count == 1 ? "file" : "files")} to the “Remove” folder. You can delete it.";
		internal static string RepairedText(int count) => $"✓ Repaired {count} {(count == 1 ? "file" : "files")}.";

		internal static int RepairedCount(string[] arguments)
		{
			int at = Array.IndexOf(arguments, RepairedArgument);
			return at >= 0 && at + 1 < arguments.Length && int.TryParse(arguments[at + 1], out int count) && count > 0 && count < 1000 ? count : 0;
		}

		internal async Task VerifyAsync()
		{
			if (Busy) return;
			SetBusy(true);
			VerifyNote.Text = VerifyingText;
			try { Checked = await CheckFiles(); }
			catch (Exception ex)
			{
				Logger.Error(ex, "Verify files failed");
				Checked = null;
			}
			finally
			{
				VerifyNote.Text = Checked == null ? "The check didn’t work. See the log." : VerifyNoteText;
				SetBusy(false);
			}
			ShowVerify();
		}

		// After Repair restarted the app: checked again, so it only says so when the files really are fine.
		internal async Task ShowRepairedAsync(int count)
		{
			while (Busy) await Task.Delay(50);   // the window's own update check
			if (IsDisposed) return;   // closed in between
			await VerifyAsync();
			if (Checked != null && Checked.Problems.Count == 0) Message(VerifyHeading, RepairedText(count), Green);
		}

		// The result under the link. A newer version fixes damaged files too, so then there's Update… and no Repair.
		private void ShowVerify()
		{
			bool shown = Checked != null, bad = shown && Checked.Problems.Count > 0;
			Notes.Visible = offering && !shown;
			AppMessage.Visible = !offering && !(shown && (Newer || Result?.AppError != null));   // the result takes its place
			VerifyHeading.Visible = shown;
			VerifyList.Visible = bad;
			VerifyText.Visible = bad || shown && Checked.Moved.Count > 0;
			Repair.Visible = bad && !Newer;
			if (bad)
			{
				Message(VerifyHeading, ProblemsText(Checked.Problems.Count), Red);
				VerifyList.Lines = Checked.Problems.ConvertAll(p => (p.Missing ? "Missing\t" : "Damaged\t") + p.Name).ToArray();
				VerifyList.Select(0, 0);
				if (Newer) Explain($"Updating to {Result.Latest?.ToString(3)} also fixes these files.", SystemColors.ControlText);
				else
				{
					var current = Result?.Current ?? new OnlineUpdateSource().Current;
					Explain(RepairText(current.ToString(3), SameVersion(Result) ? Result.AssetSize : 0), SystemColors.GrayText);
				}
			}
			else if (shown)
			{
				Message(VerifyHeading, $"✓ All {Checked.Total} files are fine.", Green);
				if (Checked.Moved.Count > 0) Explain(MovedText(Checked.Moved.Count), SystemColors.ControlText, "Open\u00A0folder", () => AppFiles.OpenRemoveFolder(Application.StartupPath));
			}
			ApplyBoldFont(VerifyHeading, bad);
			PlaceVerify();
		}

		private void Explain(string text, Color color, string link = null, Action clicked = null)
		{
			VerifyText.Text = link == null ? text : text + " " + link;
			VerifyText.LinkArea = link == null ? new LinkArea(0, 0) : new LinkArea(text.Length + 1, link.Length);
			VerifyText.ForeColor = color;
			verifyLink = clicked;
		}

		// The link goes under whatever is above it: the notes, a one-line message, or a check's error (two lines).
		// Measured from controls that never move, so it follows the zoom and Windows' scaling.
		private void PlaceVerify()
		{
			float f = Notes.Width / 462f;
			int S(int px) => (int)Math.Round(px * f);
			bool shown = Checked != null, error = !offering && Result?.AppError != null;
			AppMessage.Height = S(error ? 40 : 20);
			int y = offering && !shown ? 172 : shown && (Newer || error) ? 80 : error ? 122 : 102;
			VerifyLink.Top = VerifyNote.Top = S(y);
			VerifyHeading.Top = S(y + 23);
			VerifyList.Top = S(y + 43);
			VerifyText.Top = S(shown && Checked.Problems.Count > 0 ? y + 89 : y + 43);
			VerifyText.Height = S(Newer ? 20 : 36);   // Update… and its neighbours are right below
		}

		private static bool SameVersion(UpdateResult result) =>
			result?.Latest != null && result.Current != null && result.AppError == null && result.Latest.Equals(Updates.TagVersion(result.Current.ToString(3)));

		// Installs this same version again, with the updater's own checks, and restarts.
		internal async Task RepairAsync()
		{
			if (Busy || ScanSession.IsRunning || Checked == null || Checked.Problems.Count == 0) return;
			int count = Checked.Problems.Count;
			bool replaced = false;
			var amber = Color.FromArgb(146, 64, 14);
			SetBusy(true);
			Explain("Starting the download…", amber);
			try
			{
				// Opened without internet, or from a saved check that has no download in it: ask GitHub now.
				if (!SameVersion(Result) || Result.AssetUrl == null)
				{
					var found = await check();
					if (found != null && found.AppNewer) { ShowResult(found); return; }   // Update… instead
					if (!SameVersion(found)) throw new UpdateRefused(found?.AppError ?? "GitHub's latest release isn't this version.");
					ShowResult(found);
					Explain("Starting the download…", amber);
				}
				SelfUpdate.CheckRelease(Result);
				await install(Result, new OnWindow(this, text => Explain(text, amber)));
				replaced = true;
				Logger.Info("Repaired {0} files with {1}; restarting", count, Result.LatestTag);
				RestartArguments = RepairedArgument + " " + count;
				Restarting = true;
				restart?.Invoke();
			}
			catch (Exception ex)
			{
				Logger.Error(ex, "Repair failed");
				Restarting = false;   // the window can be closed
				RestartArguments = "";   // not for a later Update…
				if (replaced) Explain(RestartFailed, Red);
				else Explain(RepairFailed, Red, ReleasePageLink, OpenRelease);
			}
			finally { if (!Restarting) SetBusy(false); }
		}

		#endregion Verify files and Repair (1.11.0)

		#region One-click update (step 6)

		internal const string DownloadAgainNoteText = "GitLab allows only a few downloads an hour, so click once.";
		internal const string UpdateHint = "Downloads it from GitHub, checks it, installs it and restarts.";
		internal const string ReleasePageLink = "Open\u00A0the\u00A0release\u00A0page";

		internal static string ConfirmText(UpdateResult release) =>
			$"Download {release.Latest?.ToString(3) ?? release.LatestTag} ({SelfUpdate.SizeText(release.AssetSize)}), check it, replace this version and restart Inventory Kamera?" +
			Environment.NewLine + Environment.NewLine + "Your settings, game data, logs and exports are kept.";

		// The line under the buttons; a refusal ends with a link to the release page (manual download).
		private void Hint(string text, Color color, bool withReleaseLink = false)
		{
			AppHint.TextAlign = withReleaseLink ? ContentAlignment.TopLeft : ContentAlignment.TopRight;
			AppHint.Text = withReleaseLink ? text + " " + ReleasePageLink : text;
			AppHint.LinkArea = withReleaseLink ? new LinkArea(text.Length + 1, ReleasePageLink.Length) : new LinkArea(0, 0);
			AppHint.ForeColor = color;
		}

		internal bool Restarting { get; private set; }

		// Update…: confirm, then download, check, install and restart; or say why not (nothing replaced).
		internal async Task InstallAppAsync()
		{
			if (Result == null || ScanSession.IsRunning) return;
			try { SelfUpdate.CheckRelease(Result); }
			catch (UpdateRefused refused) { Refuse(refused.Message); return; }
			if (!AlreadyConfirmed && !confirm(ConfirmText(Result))) return;

			SetBusy(true);
			UpdateApp.Enabled = Skip.Enabled = AppLater.Enabled = false;
			Hint("Starting the download…", Color.FromArgb(146, 64, 14));
			var progress = new OnWindow(this, text => Hint(text, Color.FromArgb(146, 64, 14)));
			try
			{
				await install(Result, progress);
				Hint("Installed. Restarting…", Green);
				Logger.Info("Update to {0} installed; restarting", Result.LatestTag);
				Restarting = true;
				restart?.Invoke();
			}
			catch (UpdateRefused refused) { Refuse(refused.Message); }
			catch (Exception ex)
			{
				Logger.Error(ex, "Update failed");
				Refuse("The update didn't work (" + ex.Message + "). Nothing was changed.");
			}
			finally
			{
				if (!Restarting)
				{
					SetBusy(false);
					UpdateApp.Enabled = AppLater.Enabled = true;
					Skip.Enabled = !Equals(Updates.TagVersion(Settings.SkippedAppVersion), Result.Latest);
				}
			}
		}

		private void Refuse(string why)
		{
			Logger.Warn("Update not installed: {0}", why);
			Hint(why, Red, withReleaseLink: true);
		}

		// Progress reported from the download, shown on the window's thread.
		private sealed class OnWindow : IProgress<string>
		{
			private readonly Control window;
			private readonly Action<string> show;
			internal OnWindow(Control window, Action<string> show) { this.window = window; this.show = show; }
			public void Report(string value)
			{
				if (window.IsDisposed) return;
				if (window.InvokeRequired) window.BeginInvoke((MethodInvoker)(() => show(value)));
				else show(value);
			}
		}

		// Starts the new exe (it inherits this one's administrator rights, so no second prompt) and closes this one.
		private static void RestartApp()
		{
			Process.Start(new ProcessStartInfo(Path.Combine(Application.StartupPath, SelfUpdate.ExeName), RestartArguments) { WorkingDirectory = Application.StartupPath, UseShellExecute = false });
			Application.Exit();
		}

		#endregion One-click update (step 6)

		// GitHub's link when it's this repo's own page, otherwise the repo's releases list.
		internal static string ReleasePageUrl(string fromGitHub) =>
			ForkRepository.IsOwnPage(fromGitHub) ? fromGitHub : ForkRepository.ReleasesUrl;

		private void OpenRelease()
		{
			string url = ReleasePageUrl(Result?.ReleaseUrl);
			Logger.Info("Opening the release page for {0}: {1}", Result?.LatestTag, url);
			try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
			catch (Exception ex) { Logger.Warn(ex, "Couldn't open the release page"); }
		}

		internal async Task UpdateGameDataAsync(bool force)
		{
			SetBusy(true);
			Message(DataMessage, "Downloading game data… (this can take a minute)", Color.FromArgb(146, 64, 14));
			DownloadAgain.Visible = DownloadAgainNote.Visible = DataLater.Visible = UpdateData.Visible = false;
			try
			{
				var (ok, message) = await updateGameData(force);
				if (Result != null && ok) Result.DataLocal = AppStartup.Database?.LocalVersion ?? Result.DataRemote;
				ShowResult(Result);
				Message(DataMessage, message, ok ? Green : Red);
				UpdateNotice.Refresh();
			}
			finally { SetBusy(false); }
		}
	}
}
