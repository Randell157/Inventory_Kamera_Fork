using InventoryKamera.ui;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace InventoryKamera
{
    // The Classic look: the 1.6 window. Scanning and the startup checks are shared with the other
    // looks (ScanSession, AppStartup); this window only shows and edits the settings.
    public partial class MainForm : Form, ILookWindow, IScanWindow, IZoomed
    {
        internal readonly GameDataLine GameData = new GameDataLine(twoLines: true);

        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

        public MainForm()
        {
            // Blank Wanderer and mannequin names were already refilled by AppStartup.PrepareSettings,
            // before the boxes bind to the settings.
            InitializeComponent();

            // 1.7.1: the game data version, above Scan Genshin in the status area while the status is empty;
            // two short lines so it stays inside the left column.
            GameData.TextAlign = ContentAlignment.BottomLeft;
            GameData.Name = "GameData_Label";
            GameData.Bounds = new Rectangle(10, 321, 142, 32);   // ends 1 px before the dark panel, so rounding never reaches it
            Controls.Add(GameData);
            GameData.Beside(ProgramStatus_Label, atRowEnd: false);
            AlignSelectButton();

            // Leaving one of these boxes empty fills its default back in (not the Traveler's:
            // empty there means "read the name from the game").
            foreach (var (box, setting) in new[] { (wandererNameTextBox, "WandererName"), (textBox1, "Manequin1Name"), (textBox2, "Manequin2Name") })
                box.Leave += (s, e) => { if (string.IsNullOrWhiteSpace(box.Text)) box.Text = CustomNames.OrDefault(setting, box.Text); };

            Language_ComboBox.SelectedItem = "ENG";

            Text = $"Inventory Kamera V{LookContext.VersionText}";   // the version is logged by LookContext

            PointUserInterfaceHere();

            AddZeroMeansAllHints();
            AddObtainDates();
            AddCurrency();
            Properties.Settings.Default.PropertyChanged += SettingChanged;
            Disposed += (s, e) => Properties.Settings.Default.PropertyChanged -= SettingChanged;
            ShowSections();
            TravelerHint.Attach(travelerNameTextBox);
            // View -> Simple / Advanced / Classic and Zoom, between File and Options.
            menuStrip1.Items.Insert(menuStrip1.Items.IndexOf(fileToolStripMenuItem) + 1, LookMenu.Build(Look.Classic, this));
            // 1.10.0 (mockup "presets", 3B): after Options, titled with the picked preset ("Preset: Standard scan ▾").
            Presets = PresetMenu.ClassicItem(this);
            menuStrip1.Items.Insert(menuStrip1.Items.IndexOf(keysToolStripMenuItem) + 1, Presets);
            menuStrip1.Items.Insert(menuStrip1.Items.IndexOf(Presets) + 1, HelpMenu.Build(this));   // 1.11.0 (mockup "help-window")
            menuStrip1.ShowItemToolTips = true;   // a long preset name is cut in the bar; its tooltip has it whole
            DatabaseUpdateMenuItem.Text = "Updates…";
            UpdateMark.Attach(this, menuStrip1, DatabaseUpdateMenuItem);
            // 1.11.0 (mockup "stop-on-input"): under Scan Speed Control, and the line under Scan Genshin.
            StopItem = StopSwitch.AddTo(keysToolStripMenuItem, this);
            StopSwitch.ShowHint(ScannerCancelInstructions_Label, this, StopText.ClassicHintOn, StopText.ClassicHintOff);
            foreach (var tip in new[] { ZeroMeansAllTooltips, equipWeaponToolTip, equipArtifactsToolTip, screenshotsToolTip, customNameToolTip })
                Theme.Register(tip, this);
            Theme.RegisterMenus(menuStrip1, this);
            Theme.AttachClassic(this, StyleClassicExtras);   // 1.10.0: Gacha Savior colours only (keeps font & layout)
        }

        private void StyleClassicExtras()
        {
            foreach (var box in new[] { travelerNameTextBox, wandererNameTextBox, textBox1, textBox2 })
                ValidateCustomName(box, EventArgs.Empty);
        }

        // The status, counters, images and error log of a scan show in this window's controls.
        private void PointUserInterfaceHere()
        {
            UserInterface.Init(
                GearPictureBox,
                ArtifactOutput_TextBox,
                CharacterName_PictureBox,
                CharacterLevel_PictureBox,
                new[] { CharacterTalent1_PictureBox, CharacterTalent2_PictureBox, CharacterTalent3_PictureBox },
                CharacterOutput_TextBox,
                WeaponsScannedCount_Label,
                WeaponsMax_Labell,
                ArtifactsScanned_Label,
                ArtifactsMax_Label,
                CharactersScanned_Label,
                ProgramStatus_Label,
                ErrorLog_TextBox,
                Navigation_Image);
        }

        // ILookWindow: this window is on screen again (or was zoomed). Its controls show the scan from now on;
        // the status line is redrawn at its new size.
        public void BecameShown()
        {
            PointUserInterfaceHere();
            UpdateKeyTextBoxes();   // Advanced may have changed them, and the scan speed
            int choice = ScanSpeeds.ChoiceOf(ScanSpeeds.Valid(Properties.Settings.Default.ScanSpeed));
            if (ScanSpeed_ComboBox.Items.Count > choice && ScanSpeed_ComboBox.SelectedIndex != choice) ScanSpeed_ComboBox.SelectedIndex = choice;
            UserInterface.RefitStatus();
            GameData.ShowData();
            ShowSections();
            TravelerHint.Show(travelerNameTextBox);
            ManualExportButton.Enabled = ScanWindows.CanOpenOptimizer;   // a scan in another look may have ended
        }

        #region Greyed sections (1.8.0)

        private void SettingChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (!IsDisposed && ScanSections.Affects(e.PropertyName)) ShowSections();
        }

        // A scan's options are greyed and locked while it's unticked (Classic has no boxes, so each control).
        internal void ShowSections()
        {
            var settings = Properties.Settings.Default;
            ScanSections.Enable(settings.ScanWeapons,
                label2, WeaponRarityControl, MinimumWeaponLevelLabel, MinimumWeaponLevelControl, EquipWeaponsCheckBox);
            ScanSections.Enable(settings.ScanArtifacts,
                label3, ArtifactRarityControl, MinimumArtifactLevelLabel, numericUpDown1, EquipArtifactsCheckBox,
                SortByObtained, SortByObtainedControl, artifactPagesHint);
            ScanSections.Enable(settings.ScanCharacters, label5, NumOfCharToScanControl, charactersHint);
            // Obtain dates stay usable without the character scan: they can be read on their own.
            ScanSections.Enable(ScanSections.NamesUsed(settings),
                label1, travelerNameTextBox, label4, wandererNameTextBox, label6, textBox1, label7, textBox2);
            foreach (var box in new[] { travelerNameTextBox, wandererNameTextBox, textBox1, textBox2 })
                ValidateCustomName(box, EventArgs.Empty);   // field colour follows Enabled
            bool any = ScanSections.AnythingToScan(settings);   // greyed while nothing is ticked
            StartScan_Button.Enabled = any;
            StartScan_Button.Text = any ? "Scan Genshin" : ScanSections.NothingSelected;
        }

        #endregion Greyed sections (1.8.0)

        public void BecameHidden() { }

        // ILookWindow: the lookup tables were reloaded; re-check the custom-name boxes against them.
        public void LookupTablesReloaded()
        {
            foreach (var box in new[] { travelerNameTextBox, wandererNameTextBox, textBox1, textBox2 })
                ValidateCustomName(box, EventArgs.Empty);
            GameData.ShowData();
        }

        // IScanWindow
        public Control Invoker => this;

        public void ScanStopped(bool hasData)
        {
            ManualExportButton.Invoke((MethodInvoker)delegate
            {
                ManualExportButton.Enabled = hasData;
                TravelerHint.Show(travelerNameTextBox);
            });
            MainForm_Activate();
        }

        #region "0 = all" hints

        // 0 means "all" for both of these settings, but that was only in a hover tooltip.
        // Say it in the labels, and show what the current number will do next to each box.
        private Label charactersHint, artifactPagesHint;

        internal ToolStripMenuItem Presets, StopItem;

        // 1.8.0 (mockup "obtain-dates", A): under "Characters to scan", left of the Mannequin name.
        internal CheckBox ObtainDates;

        private void AddObtainDates()
        {
            ObtainDates = new ZoomCheckBox
            {
                Text = ObtainDatesText.Label,
                AutoSize = true,
                Location = new Point(NumOfCharToScanControl.Left - 1, NumOfCharToScanControl.Bottom + 7),
                UseVisualStyleBackColor = true,
            };
            ObtainDates.DataBindings.Add(new Binding("Checked", Properties.Settings.Default, "ReadObtainDates", true, DataSourceUpdateMode.OnPropertyChanged));
            ZeroMeansAllTooltips.SetToolTip(ObtainDates, ObtainDatesText.Tip);
            // 1.8.0: the reworded tips (TipText), shown long enough to read a few lines. They replace the Designer's texts.
            foreach (var tip in new[] { ZeroMeansAllTooltips, equipWeaponToolTip, equipArtifactsToolTip, screenshotsToolTip, customNameToolTip })
                tip.AutoPopDelay = TipText.ShowMs;
            equipWeaponToolTip.SetToolTip(EquipWeaponsCheckBox, TipText.EquipWeapons);
            equipArtifactsToolTip.SetToolTip(EquipArtifactsCheckBox, TipText.EquipArtifacts);
            screenshotsToolTip.SetToolTip(LogScreenshotsCheckBox, TipText.LogScreenshots);
            ZeroMeansAllTooltips.SetToolTip(CharDevItems_CheckBox, TipText.DevItems);
            ZeroMeansAllTooltips.SetToolTip(NumOfCharToScanControl, TipText.CharacterCountZeroAll);
            ZeroMeansAllTooltips.SetToolTip(SortByObtainedControl, TipText.ArtifactPagesZeroAll);
            inventoryToolStripTextBox.ToolTipText = TipText.InventoryKey;
            characterToolStripTextBox.ToolTipText = TipText.CharacterKey;
            slot1StripTextBox.ToolTipText = TipText.SlotOneKey;
            Controls.Add(ObtainDates);
            ObtainDates.BringToFront();
        }

        // 1.9.0 (mockup "currency-popup"): under Materials in the Scan Items list. The artifact-pages rows
        // below it move down one row, into the empty space above "Log All Screenshots".
        internal CheckBox Currency;

        private void AddCurrency()
        {
            int row = Materials_CheckBox.Top - CharDevItems_CheckBox.Top;
            Currency = new ZoomCheckBox
            {
                Text = CurrencyText.ClassicLabel,
                AutoSize = true,
                Location = new Point(Materials_CheckBox.Left, Materials_CheckBox.Top + row),
                UseVisualStyleBackColor = true,
            };
            Currency.DataBindings.Add(new Binding("Checked", Properties.Settings.Default, "CountCurrency", true, DataSourceUpdateMode.OnPropertyChanged));
            ZeroMeansAllTooltips.SetToolTip(Currency, CurrencyText.Tip);
            foreach (Control below in new Control[] { SortByObtained, SortByObtainedControl, artifactPagesHint })
                below.Top += row;
            // The pages caption now shares its row with "File Location:", which started under its end: move it right.
            AlignClassicLabels();
            Controls.Add(Currency);
            Currency.BringToFront();
        }

        private void AddZeroMeansAllHints()
        {
            label5.Text = "Characters to scan (0 = all)";
            SortByObtained.Text = "Artifact pages to scan (0 = all)";
            ZeroMeansAllTooltips.SetToolTip(label5, TipText.CharacterCountZeroAll);
            ZeroMeansAllTooltips.SetToolTip(SortByObtained, TipText.ArtifactPagesZeroAll);

            charactersHint = AddHint(NumOfCharToScanControl);
            artifactPagesHint = AddHint(SortByObtainedControl);

            NumOfCharToScanControl.ValueChanged += (s, e) => UpdateZeroMeansAllHints();
            SortByObtainedControl.ValueChanged += (s, e) => UpdateZeroMeansAllHints();
            UpdateZeroMeansAllHints();
        }

        private Label AddHint(Control numberBox)
        {
            var hint = new Label
            {
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Location = new Point(numberBox.Right + 4, numberBox.Top + 3),
            };
            Controls.Add(hint);
            hint.BringToFront();
            return hint;
        }

        private void UpdateZeroMeansAllHints()
        {
            int characters = (int)NumOfCharToScanControl.Value;
            charactersHint.Text = ZeroMeansAllHint(characters, "all characters", characters == 1 ? "first character" : $"first {characters} characters");

            int pages = (int)SortByObtainedControl.Value;
            artifactPagesHint.Text = ZeroMeansAllHint(pages, "all artifacts", pages == 1 ? "newest page" : $"newest {pages} pages");
        }

        internal static string ZeroMeansAllHint(int value, string all, string some) => "= " + (value == 0 ? all : some);

        #endregion "0 = all" hints

        private void MainForm_Load(object sender, EventArgs e)
        {
            // Settings upgrade, key repairs and the scan speed default: AppStartup.PrepareSettings.
            UpdateKeyTextBoxes();

            LoadScanSpeed();
            AlignClassicLabels();

            ProgramStatus_Label.Text = "";
            if (string.IsNullOrWhiteSpace(OutputPath_TextBox.Text))
            {
                OutputPath_TextBox.Text = Directory.GetCurrentDirectory() + @"\GenshinData";
            }

            // Someone upgrading from 1.6 is told once that the new looks exist.
            var settings = Properties.Settings.Default;
            if (Looks.ShowHint(settings.LooksHintShown, Look.Classic))
            {
                UserInterface.SetProgramStatus(Looks.HintText, UserInterface.HintColor);
                settings.LooksHintShown = true;
                settings.Save();
                Logger.Info("Showed the new-looks hint");
            }
        }

        private void UpdateKeyTextBoxes()
        {
            inventoryToolStripTextBox.Text = GameKeys.Display((Keys)Navigation.inventoryKey);
            characterToolStripTextBox.Text = GameKeys.Display((Keys)Navigation.characterKey);
            slot1StripTextBox.Text = GameKeys.Display((Keys)Navigation.slotOneKey);
        }

        // Yellow only when a box holds another character's name; its own default
        // ("Wanderer", "Manequin1"...) and an empty box stay white.
        private void ValidateCustomName(object sender, EventArgs e)
        {
            var textbox = sender as TextBox;
            if (textbox == null) return;

            string ownKey;
            if (textbox == travelerNameTextBox) ownKey = "traveler";
            else if (textbox == wandererNameTextBox) ownKey = "wanderer";
            else if (textbox == textBox1) ownKey = "manequin1";
            else if (textbox == textBox2) ownKey = "manequin2";
            else return;

            bool clash = GenshinProcesor.NameBelongsToAnotherCharacter(textbox.Text, ownKey);
            // Greyed (1.8.0): the standard disabled field colour, since a set BackColor would stay white or yellow.
            textbox.BackColor = !textbox.Enabled ? SystemColors.Control : clash ? Color.Yellow : Color.White;
            // One shared tooltip: Windows shows it while hovering and hides it on leaving,
            // so it can't stack (a new ToolTip per hover used to pile up copies).
            customNameToolTip.SetToolTip(textbox, clash
                ? TipText.NameClash(textbox.Text)
                : textbox == travelerNameTextBox ? TipText.TravelerNameEmpty : null);
        }

        // Created with the form (field initializers run before InitializeComponent, whose
        // ParentChanged events already call ValidateCustomName).
        private readonly ToolTip customNameToolTip = new ToolTip();

        private void StartButton_Clicked(object sender, EventArgs e)
        {
            ScanSession.Start(OutputPath_TextBox.Text, this);
        }

        // Flashes the taskbar and shows the end-of-scan summary (shared with Simple: ScanWindows).
        public void ScanEnded(string title, string message, MessageBoxIcon icon) =>
            ScanWindows.ShowScanEnded(this, title, message, icon);

        void IScanWindow.ScanCompleted(ScanReport report) => ScanWindows.ShowScanComplete(this, report);

        private void Github_Label_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start(ForkRepository.Url);
        }

        private void Releases_Label_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start(ForkRepository.ReleasesUrl);
        }

        private void IssuesPage_Label_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start(ForkRepository.IssuesUrl);
        }

        private void FileSelectButton_Click(object sender, EventArgs e)
        {
            var folder = ScanWindows.PickFolder(OutputPath_TextBox.Text);
            if (folder != null) OutputPath_TextBox.Text = folder;
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            SaveSettings();
            ScanSession.RemoveHotkey();
        }

        private void SaveSettings()
        {
            Properties.Settings.Default.Save();
        }

        #region Scan speed drop-down

        private ToolTip scanSpeedToolTip;   // hovering the closed box or its heading: the current setting
        private ToolTip scanChoiceToolTip;  // pointing at a choice in the open list: that choice
        private int shownChoiceTip = -1;

        // Fills the drop-down and selects the saved speed (its first-launch default is set by
        // AppStartup.PrepareSettings: Auto for a new install, the old slider's speed for an upgrade).
        private void LoadScanSpeed()
        {
            var settings = Properties.Settings.Default;
            int step = ScanSpeeds.Valid(settings.ScanSpeed);

            scanSpeedToolTip = new ToolTip(components) { AutoPopDelay = 30000 };
            scanChoiceToolTip = new ToolTip(components);
            Theme.Register(scanSpeedToolTip, ScanSpeed_ComboBox);
            Theme.Register(scanChoiceToolTip, ScanSpeed_ComboBox);
            ScanSpeed_ComboBox.Items.Clear();
            for (int i = 0; i < ScanSpeeds.ChoiceCount; i++) ScanSpeed_ComboBox.Items.Add(ScanSpeeds.ItemText(ScanSpeeds.StepAt(i)));
            // The slider has one step per drop-down choice, in the same order (Auto, Fastest … Slowest).
            ScanSpeed_TrackBar.Maximum = ScanSpeeds.SliderMax;
            ScanSpeedStart_Label.Text = ScanSpeeds.SliderStartLabel;
            ScanSpeedEnd_Label.Text = ScanSpeeds.SliderEndLabel;
            ScanSpeedEnd_Label.Left = ScanSpeed_TrackBar.Right - 6 - ScanSpeedEnd_Label.PreferredWidth;
            ScanSpeed_ComboBox.SelectedIndex = ScanSpeeds.ChoiceOf(step);   // raises SelectedIndexChanged, which fills the hint, slider and tooltip
            ShowScanSpeedControl(settings.ScanSpeedControl);
        }

        private void ScanSpeed_ComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ScanSpeed_ComboBox.SelectedIndex < 0) return;
            int step = ScanSpeeds.StepAt(ScanSpeed_ComboBox.SelectedIndex);
            Properties.Settings.Default.ScanSpeed = step;
            if (ScanSpeed_TrackBar.Value != ScanSpeed_ComboBox.SelectedIndex) ScanSpeed_TrackBar.Value = ScanSpeed_ComboBox.SelectedIndex;
            ScanSpeedHint_Label.Text = ScanSpeeds.HintText(step);
            UpdateScanSpeedHeading();
            string tip = ScanSpeeds.TooltipText(step);
            foreach (Control c in new Control[] { ScanSpeed_ComboBox, ScannerDelay_Label, ScanSpeedHint_Label, ScanSpeed_TrackBar, ScanSpeedStart_Label, ScanSpeedEnd_Label })
                scanSpeedToolTip.SetToolTip(c, tip);
        }

        // Dragging the slider, or clicking beside the knob (one step: LargeChange is 1), picks the same
        // choice in the drop-down, which saves it.
        private void ScanSpeed_TrackBar_Scroll(object sender, EventArgs e)
        {
            if (ScanSpeed_ComboBox.SelectedIndex != ScanSpeed_TrackBar.Value) ScanSpeed_ComboBox.SelectedIndex = ScanSpeed_TrackBar.Value;
        }

        // Options → Scan Speed Control → Drop-down / Slider. Both change the same saved speed.
        private void ScanSpeedControlMenuItem_Click(object sender, EventArgs e)
        {
            int control = sender == scanSpeedSliderMenuItem ? ScanSpeeds.Slider : ScanSpeeds.DropDown;
            Properties.Settings.Default.ScanSpeedControl = control;
            Properties.Settings.Default.Save();
            ShowScanSpeedControl(control);
        }

        private void ShowScanSpeedControl(int control)
        {
            bool slider = ScanSpeeds.IsSlider(control);
            ScanSpeed_ComboBox.Visible = ScanSpeedHint_Label.Visible = !slider;
            ScanSpeed_TrackBar.Visible = ScanSpeedStart_Label.Visible = ScanSpeedEnd_Label.Visible = slider;
            scanSpeedDropDownMenuItem.Checked = !slider;
            scanSpeedSliderMenuItem.Checked = slider;
            UpdateScanSpeedHeading();
        }

        // The drop-down names each choice itself; above the slider the heading names the step.
        private void UpdateScanSpeedHeading()
        {
            ScannerDelay_Label.Text = ScanSpeed_TrackBar.Visible && ScanSpeed_ComboBox.SelectedIndex >= 0
                ? ScanSpeeds.SliderHeading(ScanSpeeds.StepAt(ScanSpeed_ComboBox.SelectedIndex))
                : "Delay per item";
            FitScanSpeedHeading();
        }

        #region After a zoom (1.7.1)

        void IZoomed.Zoomed(int percent)
        {
            FitScanSpeedHeading();
            // The speed drop-down draws its own items (OwnerDrawFixed) at a fixed 15 px; zoomed, its text was cut off.
            ScanSpeed_ComboBox.ItemHeight = Math.Max(15 * percent / Zoom.Normal, ScanSpeed_ComboBox.Font.Height + 2);
            AlignSelectButton();
            AlignClassicLabels();
        }

        // Keeps Classic's labels clear of their neighbouring controls after DPI scaling and at every zoom.
        private void AlignClassicLabels()
        {
            int gap = Math.Max(4, (int)Math.Round(4 * DeviceDpi / 96f));
            int RightOf(Control c) => c.Left + Math.Max(c.Width, c.PreferredSize.Width);
            void PlaceBefore(Label label, Control rightOfLabel, int minLeft)
            {
                int width = Math.Max(label.Width, label.PreferredWidth);
                label.Left = Math.Max(minLeft, rightOfLabel.Left - gap - width);
            }

            FileLocation_Label.Left = Math.Max(ScannerOutput_Panel.Left, RightOf(SortByObtained) + gap);

            int leftColumnEnd = Math.Max(RightOf(Language_ComboBox), RightOf(ScanItemsList_Label)) + gap;
            PlaceBefore(label2, WeaponRarityControl, leftColumnEnd);
            PlaceBefore(MinimumWeaponLevelLabel, MinimumWeaponLevelControl, leftColumnEnd);

            int weaponBoxEnd = Math.Max(WeaponRarityControl.Right, MinimumWeaponLevelControl.Right) + gap;
            PlaceBefore(label3, ArtifactRarityControl, weaponBoxEnd);
            PlaceBefore(MinimumArtifactLevelLabel, numericUpDown1, weaponBoxEnd);

            PlaceBefore(label1, travelerNameTextBox, RightOf(label5) + gap);
            PlaceBefore(label4, wandererNameTextBox, RightOf(charactersHint) + gap);
            PlaceBefore(label6, textBox1, RightOf(ObtainDates) + gap);
            PlaceBefore(label7, textBox2, RightOf(FileLocation_Label) + gap);
        }

        // Zoomed, the path box got taller than the scaled button and covered its right edge, so the button
        // matches the box's height and ends where the box starts. At every zoom, 100 % too: a window opened
        // zoomed remembers its zoomed sizes as the starting point, so a "zoomed only" fix came back too small
        // at 100 % (live 2026-11-22: "Select" cut off after 175 % → 100 %).
        private void AlignSelectButton()
        {
            if (OutputPath_TextBox.Top < 0) OutputPath_TextBox.Top = 0;
            FileSelectButton.Top = OutputPath_TextBox.Top;
            FileSelectButton.Height = OutputPath_TextBox.Height;
            FileSelectButton.Width = OutputPath_TextBox.Left - FileSelectButton.Left;
            // In Gacha Savior themes Theme sets FlatStyle.Flat; UseCompatibleTextRendering keeps "Select"
            // vertically centered without bottom clipping at the button's 18 px height.
            FileSelectButton.UseCompatibleTextRendering = true;
        }

        // The heading's box ends where the dark panel starts (it used to size itself and ran 6 px under it).
        // "Speed: Auto (recommended)" just fits at 100 %; zoomed, text grows faster than the layout, so the
        // font gets just small enough for the text to fit.
        private void FitScanSpeedHeading()
        {
            var label = ScannerDelay_Label;
            label.ResetFont();
            label.Width = ScannerOutput_Panel.Left - label.Left;
            var font = Font;
            for (float size = font.Size - 0.25f; TextRenderer.MeasureText(label.Text, label.Font).Width > label.Width && size >= 6; size -= 0.25f)
                label.Font = new Font(font.FontFamily, size, font.Style, font.Unit);
        }

        #endregion

        // Drawn by the form (DrawMode.OwnerDrawFixed) only so it can tell which choice is under the pointer:
        // while the list is open, Windows highlights that choice, and its tooltip is shown beside the list.
        private void ScanSpeed_ComboBox_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var p = Theme.PaletteFor(ScanSpeed_ComboBox);
            if (p != null)
            {
                bool selected = (e.State & DrawItemState.Selected) != 0;
                bool inBox = (e.State & DrawItemState.ComboBoxEdit) != 0;
                using (var back = new SolidBrush(inBox ? ScanSpeed_ComboBox.BackColor : (selected ? p.MenuHover : p.MenuDrop)))
                    e.Graphics.FillRectangle(back, e.Bounds);
                if (!inBox && selected && p.IsGachaSavior)
                    using (var accent = new SolidBrush(p.Accent)) e.Graphics.FillRectangle(accent, new Rectangle(e.Bounds.X, e.Bounds.Y, 2, e.Bounds.Height));
                TextRenderer.DrawText(e.Graphics, ScanSpeed_ComboBox.Items[e.Index].ToString(), e.Font, e.Bounds, ScanSpeed_ComboBox.Enabled ? p.Text : p.Gray,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else
            {
                e.DrawBackground();
                TextRenderer.DrawText(e.Graphics, ScanSpeed_ComboBox.Items[e.Index].ToString(), e.Font, e.Bounds, e.ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                e.DrawFocusRectangle();
            }

            bool inOpenList = ScanSpeed_ComboBox.DroppedDown && (e.State & DrawItemState.ComboBoxEdit) == 0;
            if (inOpenList && (e.State & DrawItemState.Selected) != 0 && e.Index != shownChoiceTip)
            {
                shownChoiceTip = e.Index;
                // Beside the list, level with the choice. The list opens right under the box.
                scanChoiceToolTip.Show(ScanSpeeds.TooltipText(ScanSpeeds.StepAt(e.Index), forChoice: true), ScanSpeed_ComboBox,
                    ScanSpeed_ComboBox.Width + 6, ScanSpeed_ComboBox.Height + e.Bounds.Top);
            }
        }

        private void ScanSpeed_ComboBox_DropDownClosed(object sender, EventArgs e)
        {
            scanChoiceToolTip.Hide(ScanSpeed_ComboBox);
            shownChoiceTip = -1;
        }

        #endregion Scan speed drop-down

        private void Exit_MenuItem_Click(object sender, EventArgs e)
        {
            Application.Exit();
        }

        // Options -> Inventory / Character Screen / Character Slot 1 key (shared with Advanced: GameKeys).
        private void OptionsMenuItem_KeyDown(object sender, KeyEventArgs e) => GameKeys.KeyDown(sender, e);

        // Options -> Updates... (1.7): the app and the game data in one window.
        private void DatabaseUpdateMenuItem_Click(object sender, EventArgs e) => UpdatesForm.ShowFor(this);


        private void ExportFolderMenuItem_Click(object sender, EventArgs e)
        {
            ScanWindows.OpenFolder(OutputPath_TextBox.Text);
        }

        private void Export_Button_Click(object sender, EventArgs e)
        {
            ScanWindows.OpenOptimizer(new GOOD(ScanSession.Data, ScanSettings.LastScan));
        }

        private void MainForm_Activate()
        {
            BeginInvoke((MethodInvoker)delegate { Activate(); });
        }

        private void ErrorLog_Label_Click(object sender, EventArgs e)
        {
            Process.Start($@"logging");
        }

        private void updateExecutablesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            new ExecutablesForm().Show();
        }
    }
}