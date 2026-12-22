using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.10.0 step 3 (mockup "presets", picks 1A / 2A / 3B) and 3b (your changes: no Custom entry, "Default" and
	// "Custom" headings, Reset, ask before losing edits, a summary on hover, Advanced's own buttons (4A), blue
	// Save and red Delete): the words of the scan presets UI.
	internal static class PresetText
	{
		internal const string Label = "Preset";
		internal const string BoxName = "Scan preset", MoreName = "Preset options";
		internal const string BoxTip = "Sets what to scan and how much in one go: the section boxes and their limits.\nChange one and it shows (edited); the scan uses what's ticked.\nPoint at a preset in the open list to see what it scans.";
		internal const string MoreTip = "Save, reset, rename or delete presets";
		internal const string SaveAs = "Save as preset…";
		internal const string DefaultLocked = "Default presets can't be changed";
		internal const string Edited = "(edited)";
		internal const string SaveAsTitle = "Save as preset", RenameTitle = "Rename preset", DeleteTitle = "Delete preset", SwitchTitle = "Unsaved changes";
		internal const string NamePrompt = "Name";
		internal const string SaveAsNote = "Saves what's ticked now and its limits. Not the export folder, scan speed, Log all screenshots or names.";
		internal const string DeleteNote = "The boxes stay as they are now, shown as “" + ScanPresets.Standard + " (edited)”.";
		internal const string Save = "Save", Rename = "Rename", Delete = "Delete", Cancel = "Cancel", Switch = "Switch", SaveChangesButton = "Save changes";
		internal const string SwitchNoteDefault = "Default presets can't be changed; Save as preset… keeps your changes as a new one.";

		// Advanced's buttons (4A: always all five, greyed when they don't apply).
		internal const string SaveAsButton = "Save as…", SaveButton = "Save", ResetButton = "Reset", RenameButton = "Rename…", DeleteButton = "Delete";
		internal const string SaveAsTip = "Save the boxes as they are now as a new preset", SaveTip = "Save your changes to this preset",
			ResetTip = "Put this preset's boxes back", RenameTip = "Rename this preset", DeleteTip = "Delete this preset";

		/// <summary>A preset's name as menu text: a single &amp; is a shortcut mark there and isn't shown.</summary>
		internal static string InMenu(string name) => name.Replace("&", "&&");
		internal static string SaveChanges(string name) => $"Save changes to “{InMenu(name)}”";
		internal static string ResetItem(string name) => $"Reset to “{InMenu(name)}”";
		internal static string RenameItem(string name) => $"Rename “{InMenu(name)}”…";
		internal static string DeleteItem(string name) => $"Delete “{InMenu(name)}”…";
		internal static string RenamePrompt(string name) => $"New name for “{name}”";
		internal static string DeletePrompt(string name) => $"Delete the preset “{name}”?";
		internal static string SwitchPrompt(string from, string to) => $"You changed some boxes since picking “{from}”. Switch to “{to}” and lose those changes?";
		internal static string SwitchNoteOwn(string from) => $"Save changes keeps them in “{from}” first.";

		// Classic's menu bar has room for about 24 characters of name (a 40-character one pushed the item off the
		// bar); a longer name is cut with "…" and shown whole in the tooltip.
		internal const int ClassicNameMax = 24;
		internal static string ClassicTitle(string name, bool edited) =>
			"Preset: " + InMenu(name.Length > ClassicNameMax ? name.Substring(0, ClassicNameMax - 1).TrimEnd() + "…" : name) + (edited ? " " + Edited : "") + " ▾";

		/// <summary>Short description for each built-in preset, or null for custom presets.</summary>
		internal static string BuiltInDescription(ScanPreset preset)
		{
			if (preset == null || !preset.BuiltIn) return null;
			if (ScanPresets.SameName(preset.Name, ScanPresets.Standard))
				return "The app's everyday defaults: weapons, artifacts,\ncharacters, and materials, without obtain dates or\nprimogem and fate counts.";
			if (ScanPresets.SameName(preset.Name, ScanPresets.Full))
				return "Scans everything the app can read, with no rarity\nor level filters, including obtain dates and\nprimogem and fate counts.";
			if (ScanPresets.SameName(preset.Name, ScanPresets.Optimizer))
				return "Scans only weapons, artifacts, and characters —\nthe gear and roster Genshin Optimizer uses.";
			if (ScanPresets.SameName(preset.Name, ScanPresets.Nothing))
				return "Unticks every section so you can start from scratch\nand pick only what you want.";
			return null;
		}

		/// <summary>What a preset scans, one section a line (the hover summary). Built-in presets lead with a
		/// short description of what they are for.</summary>
		internal static string Summary(ScanPreset preset)
		{
			var v = preset.Values;
			bool On(string name) => (bool)v[name];
			int Int(string name) => Convert.ToInt32(v[name]);
			var lines = new List<string>();
			if (On("ScanWeapons")) lines.Add("Weapons: " + SimpleText.WeaponsSummary(Int("MinimumWeaponRarity"), Int("MinimumWeaponLevel")));
			if (On("ScanArtifacts")) lines.Add("Artifacts: " + SimpleText.ArtifactsSummary(Int("MinimumArtifactRarity"), Int("MinimumArtifactLevel"), Int("SortByObtained")));
			if (On("ScanCharacters")) lines.Add("Characters: " + SimpleText.CharactersSummary(Int("NumOfCharToScan")));
			if (On("ReadObtainDates")) lines.Add("Obtain dates");
			if (On("ScanCharDevItems")) lines.Add("Character development items");
			if (On("ScanMaterials")) lines.Add("Materials");
			if (On("CountCurrency")) lines.Add("Primogems and fates");
			string description = BuiltInDescription(preset);
			if (lines.Count == 0) return description ?? "Unticks every section";
			if (On("ScanWeapons") && On("EquipWeapons") || On("ScanArtifacts") && On("EquipArtifacts")) lines.Add("Equipped items kept on their owners");
			string details = string.Join("\n", lines);
			return description != null ? description + "\n\n" + details : details;
		}
	}

	// Picking and the actions, shared by every look: picking another preset while the boxes are edited asks
	// first; the menus (Simple's ⋯, Classic's menu bar) list only what applies. Nothing works during a scan.
	internal static class PresetMenu
	{
		private static Properties.Settings Settings => Properties.Settings.Default;

		// Save is blue and Delete red (your pick); the dark menus turn them into their dark partners.
		internal static readonly Color SaveColour = UpdatesForm.Blue, DeleteColour = UserInterface.ErrorColor;

		/// <summary>Picks a preset; while the boxes are edited, asks first (Save changes or Save as preset… /
		/// Switch / Cancel). The picked one again does nothing (Reset puts its boxes back). False when not picked.</summary>
		internal static bool Pick(Form owner, ScanPreset target)
		{
			if (ScanSession.IsRunning || target == null) return false;
			var picked = ScanPresets.Picked(Settings);
			if (ScanPresets.SameName(picked.Name, target.Name)) return false;
			if (ScanPresets.IsEdited(Settings))
			{
				DialogResult answer;
				using (var dialog = PresetDialog.ForSwitch(picked, target.Name)) answer = PresetDialog.Answer(dialog, owner);
				if (answer == DialogResult.Cancel) return false;
				if (answer == DialogResult.Yes)
				{
					if (!picked.BuiltIn) ScanPresets.Overwrite(Settings, picked.Name);
					else if (!PresetDialog.SaveAs(owner)) return false;
				}
			}
			var current = ScanPresets.Find(Settings, target.Name);   // Classic's menu may hold one deleted since it opened
			if (current == null) return false;
			ScanPresets.Apply(current, Settings);
			return true;
		}

		internal static ToolStripItem[] ManageItems(Form owner)
		{
			bool idle = !ScanSession.IsRunning;
			var picked = ScanPresets.Picked(Settings);
			bool edited = ScanPresets.IsEdited(Settings);
			string name = picked.Name;
			var items = new List<ToolStripItem>();
			var saveAs = new ToolStripMenuItem(PresetText.SaveAs) { Enabled = idle };
			saveAs.Click += (s, e) => PresetDialog.SaveAs(owner);
			items.Add(saveAs);
			if (edited)
			{
				var reset = new ToolStripMenuItem(PresetText.ResetItem(name)) { Enabled = idle };
				reset.Click += (s, e) => ScanPresets.Reset(Settings);
				items.Add(reset);
			}
			if (!picked.BuiltIn)
			{
				var save = new ToolStripMenuItem(PresetText.SaveChanges(name)) { Enabled = idle && edited, Tag = "bold" };
				if (save.Enabled) save.ForeColor = SaveColour;
				save.Click += (s, e) => ScanPresets.Overwrite(Settings, name);
				var rename = new ToolStripMenuItem(PresetText.RenameItem(name)) { Enabled = idle };
				rename.Click += (s, e) => PresetDialog.Rename(owner, name);
				var delete = new ToolStripMenuItem(PresetText.DeleteItem(name)) { Enabled = idle };
				if (delete.Enabled) delete.ForeColor = DeleteColour;
				delete.Click += (s, e) => PresetDialog.Delete(owner, name);
				items.AddRange(new ToolStripItem[] { save, rename, new ToolStripSeparator(), delete });
			}
			else items.Add(new ToolStripMenuItem(PresetText.DefaultLocked) { Enabled = false });
			return items.ToArray();
		}

		// Classic (3B): "Default" and the built-ins, "Custom" and yours, then the ⋯ items. The picked one is ticked.
		internal static void Fill(ToolStripItemCollection items, Form owner)
		{
			bool idle = !ScanSession.IsRunning;
			var picked = ScanPresets.Picked(Settings);
			ToolStripMenuItem Item(ScanPreset preset)
			{
				var item = new ToolStripMenuItem(PresetText.InMenu(preset.Name)) { Checked = picked.Name == preset.Name, Enabled = idle, ToolTipText = PresetText.Summary(preset) };
				item.Click += (s, e) => Pick(owner, preset);
				return item;
			}
			items.Clear();
			items.Add(new ToolStripMenuItem(ScanPresets.DefaultHeading) { Enabled = false });
			foreach (var preset in ScanPresets.BuiltIns(Settings)) items.Add(Item(preset));
			var customs = ScanPresets.Customs(Settings);
			if (customs.Count > 0)
			{
				items.Add(new ToolStripMenuItem(ScanPresets.CustomHeading) { Enabled = false });
				foreach (var preset in customs) items.Add(Item(preset));
			}
			items.Add(new ToolStripSeparator());
			items.AddRange(ManageItems(owner));
		}

		// Classic's menu-bar item: titled with the picked preset; filled each time it opens.
		internal static ToolStripMenuItem ClassicItem(Form owner)
		{
			var item = new ToolStripMenuItem { AccessibleName = PresetText.BoxName };
			Fill(item.DropDownItems, owner);   // filled now too, so the zoom finds a drop-down to scale
			// Windows hides a menu's tooltip after 5 seconds, too soon for a preset's summary. The menu's ToolTip
			// isn't public; without it the tips still show, only for less time.
			if (typeof(ToolStrip).GetProperty("ToolTip", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(item.DropDown) is ToolTip tip)
				tip.AutoPopDelay = TipText.ShowMs;
			item.DropDownOpening += (s, e) =>
			{
				Fill(item.DropDownItems, owner);
				if (item.DropDown is ToolStripDropDownMenu menu) ZoomMenuRenderer.ScaleMenu(menu, Zoom.Current(owner));
			};
			void Retitle()
			{
				if (owner.IsDisposed) return;
				item.Text = PresetText.ClassicTitle(ScanPresets.Picked(Settings).Name, ScanPresets.IsEdited(Settings));
				item.ToolTipText = ScanPresets.ShownName(Settings);
			}
			Retitle();
			Action changed = () => { if (!owner.IsDisposed && owner.InvokeRequired) owner.BeginInvoke((MethodInvoker)Retitle); else Retitle(); };
			PropertyChangedEventHandler setting = (s, e) => { if (!ScanPresets.Applying && PresetPicker.Shows(e.PropertyName)) changed(); };
			ScanPresets.Changed += changed;
			Settings.PropertyChanged += setting;
			owner.Disposed += (s, e) => { ScanPresets.Changed -= changed; Settings.PropertyChanged -= setting; };
			return item;
		}
	}

	// Simple and Advanced (1A): "Preset" and the drop-down on one row at the top of the box the preset fills in.
	// Simple has the ⋯ button (2A); Advanced has the actions as buttons (4A: Save as…, Save in blue, Reset,
	// Rename…, Delete in red, greyed when they don't apply). The drop-down shows "(edited)" in grey once a box
	// differs from the picked preset; its list has grey "Default" and "Custom" headings, and pointing at a
	// preset shows what it scans. Greyed during a scan (the scan uses its own copy).
	internal sealed class PresetPicker : IDisposable
	{
		private static Properties.Settings Settings => Properties.Settings.Default;

		internal readonly Label Caption = new ThemedLabel();
		internal readonly ComboBox Box = new ComboBox();
		internal readonly Button More;   // Simple
		internal readonly Button SaveAsButton, SaveButton, ResetButton, RenameButton, DeleteButton;   // Advanced
		internal readonly ContextMenuStrip Menu = new ContextMenuStrip();
		private readonly ToolTip summaryTip = new ToolTip();
		private readonly Form owner;
		private List<(string Text, bool Heading)> entries = new List<(string, bool)>();
		private bool edited;
		private int shownSummary = -1;
		private bool choosing;   // a choice is queued or its question is open

		internal PresetPicker(Form owner, Control parent, int x, int y, int width, ToolTip tips, bool buttons = false)
		{
			this.owner = owner;
			Caption.Text = PresetText.Label;
			Caption.AutoSize = true;
			Caption.Location = new Point(x, y + 4);
			Box.DropDownStyle = ComboBoxStyle.DropDownList;
			Box.DrawMode = DrawMode.OwnerDrawFixed;
			Box.MaxDropDownItems = 16;
			Box.AccessibleName = PresetText.BoxName;
			Box.DrawItem += DrawItem;
			// The user's choice only, never Refresh's. Run once Windows has finished the selection (review): the
			// "Unsaved changes" question is a modal window, which shouldn't open while the list is closing.
			// Once per choice: after an arrow key (which sets SelectedIndex below), Enter raises this twice, and a
			// second question over the first could save the other preset's boxes over yours (release review).
			Box.SelectionChangeCommitted += (s, e) =>
			{
				if (choosing) return;
				choosing = true;
				int chosen = Box.SelectedIndex;
				void ChooseOnce()
				{
					try { Choose(chosen); }
					finally { choosing = false; }
				}
				if (Box.IsHandleCreated) Box.BeginInvoke((MethodInvoker)ChooseOnce);
				else ChooseOnce();
			};
			Box.DropDownClosed += (s, e) =>
			{
				summaryTip.Hide(Box);
				shownSummary = -1;
				// Closed without a choice (Esc): End, Home or a typed letter may have moved the box to another line,
				// so show the picked preset again.
				if (Box.IsHandleCreated) Box.BeginInvoke((MethodInvoker)(() => { if (!choosing && !Box.DroppedDown) Refresh(); }));
			};
			// Review: on a closed box, arrow keys, typing and the mouse wheel would pick the next preset at once.
			// Closed, they do nothing; the list opens with a click, Alt+Down or F4, and a choice there applies.
			Box.KeyDown += (s, e) =>
			{
				if (Box.DroppedDown && !e.Alt && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
				{
					// In the open list the arrows step over the headings (review: a heading shows no highlight).
					int step = e.KeyCode == Keys.Down ? 1 : -1, next = Box.SelectedIndex + step;
					while (next >= 0 && next < entries.Count && entries[next].Heading) next += step;
					if (next >= 0 && next < entries.Count) Box.SelectedIndex = next;
					e.Handled = e.SuppressKeyPress = true;
					return;
				}
				if (Box.DroppedDown || e.Alt) return;
				if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown || e.KeyCode == Keys.Home || e.KeyCode == Keys.End)
					e.Handled = e.SuppressKeyPress = true;
			};
			Box.KeyPress += (s, e) => { if (!Box.DroppedDown) e.Handled = true; };
			Box.MouseWheel += (s, e) => { if (!Box.DroppedDown && e is HandledMouseEventArgs wheel) wheel.Handled = true; };
			Box.FontChanged += (s, e) => { FitItemHeight(); FitDropDownWidth(); ApplyActionStyles(); };
			tips.SetToolTip(Box, PresetText.BoxTip);
			Theme.Register(summaryTip, Box);
			parent.Controls.AddRange(new Control[] { Caption, Box });

			const int boxLeft = 46;
			if (!buttons)
			{
				More = new Button { Text = "⋯", AccessibleName = PresetText.MoreName };
				Box.SetBounds(x + boxLeft, y + 1, width - boxLeft - 32, 23);
				More.SetBounds(Box.Right + 4, y, 28, 25);
				More.Click += (s, e) => ShowMenu();
				Menu.Opened += (s, e) => { var p = Theme.PaletteFor(More); if (p != null) { More.BackColor = p.MenuHover; More.FlatAppearance.BorderColor = p.Accent; } };
				Menu.Closed += (s, e) => { var p = Theme.PaletteFor(More); if (p != null) { More.BackColor = p.ButtonBack; More.FlatAppearance.BorderColor = p.ButtonBorder; } else { More.ResetBackColor(); More.FlatAppearance.BorderColor = Color.Empty; } };
				tips.SetToolTip(More, PresetText.MoreTip);
				parent.Controls.Add(More);
			}
			else
			{
				// Right to left from the row's end; the drop-down takes what's left.
				// Save as… and Save need extra room in Nunito Sans (Save as… word-wraps on space; Save is Bold).
				// Rename… needs 67 px as a Windows button (Light); at 66 the "…" wrapped out of sight.
				// Keeps the drop-down >= 172 px so "Genshin Optimizer" still fits at 100%.
				var specs = new (string Text, int Width, string Tip, Action Click)[] {
					(PresetText.SaveAsButton, 72, PresetText.SaveAsTip, () => PresetDialog.SaveAs(owner)),
					(PresetText.SaveButton, 50, PresetText.SaveTip, () => ScanPresets.Overwrite(Settings, ScanPresets.Picked(Settings).Name)),
					(PresetText.ResetButton, 46, PresetText.ResetTip, () => ScanPresets.Reset(Settings)),
					(PresetText.RenameButton, 70, PresetText.RenameTip, () => PresetDialog.Rename(owner, ScanPresets.Picked(Settings).Name)),
					(PresetText.DeleteButton, 52, PresetText.DeleteTip, () => PresetDialog.Delete(owner, ScanPresets.Picked(Settings).Name)),
				};
				const int gap = 2;
				int right = x + width, total = specs.Sum(b => b.Width) + gap * (specs.Length - 1);
				int left = right - total;
				var made = new List<Button>();
				foreach (var spec in specs)
				{
					var button = new Button { Text = spec.Text, AccessibleName = spec.Tip };
					button.SetBounds(left, y, spec.Width, 25);
					left += spec.Width + gap;
					var click = spec.Click;
					button.Click += (s, e) => { if (!ScanSession.IsRunning) click(); };
					tips.SetToolTip(button, spec.Tip);
					parent.Controls.Add(button);
					made.Add(button);
				}
				SaveAsButton = made[0]; SaveButton = made[1]; ResetButton = made[2]; RenameButton = made[3]; DeleteButton = made[4];
				SaveButton.FlatStyle = FlatStyle.Flat;
				DeleteButton.FlatStyle = FlatStyle.Flat;
				SaveButton.EnabledChanged += (s, e) => ApplyActionStyles();
				DeleteButton.EnabledChanged += (s, e) => ApplyActionStyles();
				ApplyActionStyles();
				Box.SetBounds(x + boxLeft, y + 1, right - total - 4 - (x + boxLeft), 23);
			}
			FitItemHeight();

			Settings.PropertyChanged += SettingChanged;
			ScanPresets.Changed += OnChanged;
			Refresh();
		}

		// Windows' own red (white on it 5.4:1), for Advanced's Delete button; the menus use the app's error red.
		internal static readonly Color DeleteRed = Color.FromArgb(196, 43, 28);

		internal void ApplyTheme()
		{
			if (Box.IsDisposed) return;
			ApplyActionStyles();
			FitItemHeight();
			FitDropDownWidth();
			Box.Invalidate();
		}

		// In Gacha Savior themes Advanced's toolbar Save/Delete are outlined/accented so Scan Genshin stays the
		// single primary CTA; in Light/Dark they keep their solid blue/red fills.
		private void ApplyActionStyles()
		{
			if (SaveButton == null || DeleteButton == null) return;
			var p = Theme.PaletteFor(SaveButton);
			if (p != null && p.OutlinedToolbarActions)
			{
				SaveButton.FlatAppearance.BorderSize = 1;
				SaveButton.FlatAppearance.BorderColor = SaveButton.Enabled ? p.Accent : p.Border;
				SaveButton.FlatAppearance.MouseOverBackColor = p.MenuHover;
				SaveButton.FlatAppearance.MouseDownBackColor = p.Surface;
				SaveButton.BackColor = SaveButton.Enabled ? p.ButtonBack : p.ButtonOff;
				SaveButton.ForeColor = SaveButton.Enabled ? p.Accent : p.DisabledText;
				if (SaveButton.Enabled)
					SaveButton.Font = ThemeFonts.Body(Box.Font.Size, FontStyle.Bold, Box.Font.Unit);
				else
					SaveButton.ResetFont();

				DeleteButton.FlatAppearance.BorderSize = 1;
				DeleteButton.FlatAppearance.BorderColor = DeleteButton.Enabled ? p.Error : p.Border;
				DeleteButton.FlatAppearance.MouseOverBackColor = p.MenuHover;
				DeleteButton.FlatAppearance.MouseDownBackColor = p.Surface;
				DeleteButton.BackColor = DeleteButton.Enabled ? p.ButtonBack : p.ButtonOff;
				DeleteButton.ForeColor = DeleteButton.Enabled ? p.Error : p.DisabledText;
				return;
			}
			SaveButton.FlatAppearance.BorderSize = 0;
			SaveButton.FlatAppearance.BorderColor = Color.Empty;
			SaveButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(25, 117, 197);
			SaveButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 84, 166);
			SaveButton.BackColor = SaveButton.Enabled ? PresetMenu.SaveColour : (p != null ? p.ButtonOff : Color.FromArgb(220, 220, 220));
			SaveButton.ForeColor = SaveButton.Enabled ? Color.White : (p != null ? p.Gray : SystemColors.GrayText);
			SaveButton.ResetFont();

			DeleteButton.FlatAppearance.BorderSize = 0;
			DeleteButton.FlatAppearance.BorderColor = Color.Empty;
			DeleteButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(212, 64, 48);
			DeleteButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(170, 34, 22);
			DeleteButton.BackColor = DeleteButton.Enabled ? DeleteRed : (p != null ? p.ButtonOff : Color.FromArgb(220, 220, 220));
			DeleteButton.ForeColor = DeleteButton.Enabled ? Color.White : (p != null ? p.Gray : SystemColors.GrayText);
		}

		/// <summary>Whether a change to this setting can change what a picker shows.</summary>
		internal static bool Shows(string setting) =>
			setting == "ScanPresets" || setting == "SelectedPreset" || ScanPresets.Names.Contains(setting);

		internal bool Edited => edited;
		/// <summary>The presets in the list, without the headings.</summary>
		internal IReadOnlyList<string> Names => entries.Where(e => !e.Heading).Select(e => e.Text).ToList();
		/// <summary>Every line of the list, headings too.</summary>
		internal IReadOnlyList<string> Lines => entries.Select(e => e.Heading ? "[" + e.Text + "]" : e.Text).ToList();
		internal string Shown => Box.SelectedIndex < 0 ? "" : entries[Box.SelectedIndex].Text + (edited ? " " + PresetText.Edited : "");
		internal int IndexOf(string name) => entries.FindIndex(e => !e.Heading && e.Text == name);

		private void FitItemHeight() => Box.ItemHeight = Box.Font.Height + 2;

		// The open list is as wide as its longest line (Advanced's box is narrower than a 40-character name).
		// Again after a zoom, when the font changes.
		internal void FitDropDownWidth()
		{
			if (entries.Count == 0) return;
			int widest = entries.Max(e => TextRenderer.MeasureText(e.Text, Box.Font).Width) + 14 + SystemInformation.VerticalScrollBarWidth + 8;
			Box.DropDownWidth = Math.Max(Box.Width, widest);
		}

		private void SettingChanged(object sender, PropertyChangedEventArgs e)
		{
			if (ScanPresets.Applying || !Shows(e.PropertyName)) return;
			OnChanged();
		}

		private void OnChanged()
		{
			if (Box.IsDisposed) return;
			if (Box.IsHandleCreated && Box.InvokeRequired) Box.BeginInvoke((MethodInvoker)Refresh);
			else Refresh();
		}

		/// <summary>The list, the picked one, "(edited)", which actions apply, and greyed during a scan.</summary>
		internal void Refresh()
		{
			if (Box.IsDisposed) return;
			bool idle = !ScanSession.IsRunning;
			Box.Enabled = idle;
			if (More != null) More.Enabled = idle;
			if (ScanPresets.Applying) return;   // a look redrawing mid-pick: the rest waits for ScanPresets.Changed
			var now = new List<(string, bool)> { (ScanPresets.DefaultHeading, true) };
			now.AddRange(ScanPresets.BuiltIns(Settings).Select(p => (p.Name, false)));
			var customs = ScanPresets.Customs(Settings);
			if (customs.Count > 0)
			{
				now.Add((ScanPresets.CustomHeading, true));
				now.AddRange(customs.Select(p => (p.Name, false)));
			}
			if (!now.SequenceEqual(entries))
			{
				entries = now;
				Box.BeginUpdate();
				Box.Items.Clear();
				Box.Items.AddRange(entries.Select(e => (object)e.Text).ToArray());
				Box.EndUpdate();
			}
			var picked = ScanPresets.Picked(Settings);
			int index = IndexOf(picked.Name);
			if (Box.SelectedIndex != index) Box.SelectedIndex = index;
			edited = !ScanPresets.Matches(picked, Settings);
			FitDropDownWidth();
			if (SaveAsButton != null)
			{
				SaveAsButton.Enabled = idle;
				SaveButton.Enabled = idle && !picked.BuiltIn && edited;
				ResetButton.Enabled = idle && edited;
				RenameButton.Enabled = DeleteButton.Enabled = idle && !picked.BuiltIn;
			}
			Box.AccessibleDescription = Shown;
			Box.Invalidate();
		}

		/// <summary>What picking a line does (the user's choice; tests call it too). A heading picks nothing.</summary>
		internal void Choose(int index)
		{
			if (Box.IsDisposed) return;
			if (index < 0 || index >= entries.Count || entries[index].Heading || ScanSession.IsRunning) { Refresh(); return; }
			var preset = ScanPresets.Find(Settings, entries[index].Text);
			Refresh();   // the box shows the current pick (with "(edited)") while a question is open, not the chosen one
			if (!PresetMenu.Pick(owner, preset)) Refresh();   // cancelled, the same one, or deleted meanwhile: show the pick again
		}

		private void ShowMenu()
		{
			Menu.Items.Clear();
			Menu.Items.AddRange(PresetMenu.ManageItems(owner));
			var p = Theme.PaletteFor(More);
			if (p != null) { Menu.RenderMode = ToolStripRenderMode.System; Menu.Renderer = Theme.MenusFor(p); }
			else Menu.RenderMode = ToolStripRenderMode.ManagerRenderMode;
			Menu.Font = Box.Font;   // zoomed with the window
			ZoomMenuRenderer.ScaleMenu(Menu, Zoom.Current(owner));
			Menu.Show(More, new Point(More.Width, More.Height), ToolStripDropDownDirection.BelowLeft);
		}

		// In the box: the name, then "(edited)" in grey. In the open list: grey headings, the presets indented
		// under them, and what the one pointed at scans in a tooltip beside the list.
		private void DrawItem(object sender, DrawItemEventArgs e)
		{
			if (e.Index < 0 || e.Index >= entries.Count) return;
			bool inBox = (e.State & DrawItemState.ComboBoxEdit) != 0;
			var (text, heading) = entries[e.Index];
			var p = Theme.PaletteFor(Box);
			var grey = p != null ? p.Gray : SystemColors.GrayText;
			const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
			if (heading && !inBox)
			{
				using (var back = new SolidBrush(p != null ? p.MenuDrop : Box.BackColor)) e.Graphics.FillRectangle(back, e.Bounds);   // never highlighted
				TextRenderer.DrawText(e.Graphics, text, e.Font, new Rectangle(e.Bounds.X + 2, e.Bounds.Y, e.Bounds.Width - 2, e.Bounds.Height), grey, flags);
				if ((e.State & DrawItemState.Selected) != 0 && shownSummary >= 0) { summaryTip.Hide(Box); shownSummary = -1; }   // pointing at a heading
				return;
			}
			bool selected = (e.State & DrawItemState.Selected) != 0;   // also the closed box while it has the focus
			if (p != null)
			{
				var bg = inBox ? Box.BackColor : (selected ? p.MenuHover : p.MenuDrop);
				using (var back = new SolidBrush(bg)) e.Graphics.FillRectangle(back, e.Bounds);
				if (!inBox && selected && p.IsGachaSavior)
					using (var accent = new SolidBrush(p.Accent)) e.Graphics.FillRectangle(accent, new Rectangle(e.Bounds.X, e.Bounds.Y, 2, e.Bounds.Height));
			}
			else e.DrawBackground();
			var fore = !Box.Enabled ? grey : p != null ? p.Text : e.ForeColor;
			string extra = inBox && edited ? PresetText.Edited : "";
			int indent = inBox ? 2 : 14;
			var bounds = new Rectangle(e.Bounds.X + indent, e.Bounds.Y, e.Bounds.Width - indent, e.Bounds.Height);
			int extraWidth = extra.Length == 0 ? 0 : TextRenderer.MeasureText(e.Graphics, " " + extra, e.Font, Size.Empty, flags | TextFormatFlags.NoPadding).Width;
			var nameBounds = new Rectangle(bounds.X, bounds.Y, Math.Max(0, bounds.Width - extraWidth), bounds.Height);
			TextRenderer.DrawText(e.Graphics, text, e.Font, nameBounds, fore, flags | TextFormatFlags.EndEllipsis);
			if (extra.Length > 0)
			{
				int used = Math.Min(nameBounds.Width, TextRenderer.MeasureText(e.Graphics, text, e.Font, Size.Empty, flags).Width);
				TextRenderer.DrawText(e.Graphics, " " + extra, e.Font, new Rectangle(bounds.X + used, bounds.Y, bounds.Width - used, bounds.Height), p != null ? grey : (selected ? fore : grey), flags);
			}
			if (p == null) e.DrawFocusRectangle();
			else if (selected && Box.Focused && inBox && (e.State & DrawItemState.NoFocusRect) == 0)
				ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, p.IsGachaSavior ? p.Accent : p.Text, Box.BackColor);

			if (!inBox && Box.DroppedDown && selected && e.Index != shownSummary)
			{
				// As the scan speed list (1.9.1): hide the last tip first, so Windows never repaints it light.
				int previous = shownSummary;
				shownSummary = e.Index;
				if (previous >= 0) summaryTip.Hide(Box);
				var preset = ScanPresets.Find(Settings, text);
				if (preset != null) summaryTip.Show(PresetText.Summary(preset), Box, Math.Max(Box.Width, Box.DropDownWidth) + 6, Box.Height + e.Bounds.Top);   // beside the list, which may be wider than the box
			}
		}

		public void Dispose()
		{
			Settings.PropertyChanged -= SettingChanged;
			ScanPresets.Changed -= OnChanged;
			Menu.Dispose();
			summaryTip.Dispose();
		}
	}

	// Save as, Rename, Delete and "Unsaved changes" (mockup "Dialogs"): the app's own small windows, dark with
	// Simple and Advanced. A name that can't be used keeps the window open with the reason in red under the box.
	internal sealed class PresetDialog : Form, IZoomed
	{
		private static Properties.Settings Settings => Properties.Settings.Default;
		private const int Width_ = 360, Edge = 16;

		internal readonly Label Prompt = new ThemedLabel(), Problem = new ThemedLabel(), Note = new ThemedLabel();
		internal readonly TextBox NameBox;
		internal readonly Button Ok = new Button(), CancelButton_ = new Button();
		internal readonly Button Extra;   // the switch question's Save changes / Save as preset…, on the left
		private readonly Func<string, string> problemOf;
		private bool showProblem;   // kept apart from Visible, which reads false until the window is on screen
		private readonly bool showNote;
		internal bool ShowsProblem => showProblem;

		/// <summary>How a dialog is shown; tests answer it instead.</summary>
		internal static Func<PresetDialog, IWin32Window, DialogResult> Shower = (dialog, owner) => dialog.ShowDialog(owner);

		internal string Value => (NameBox?.Text ?? "").Trim();

		private PresetDialog(string title, string prompt, string initial, string note, string ok, Func<string, string> problemOf, string extra = null, Color? okColour = null)
		{
			this.problemOf = problemOf;
			SuspendLayout();
			AutoScaleDimensions = new SizeF(96F, 96F);
			AutoScaleMode = AutoScaleMode.Dpi;
			Font = new Font("Segoe UI", 9F);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = MinimizeBox = false;
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			Text = title;

			Prompt.Text = prompt;
			Prompt.AutoSize = true;
			Prompt.UseMnemonic = false;
			Controls.Add(Prompt);
			if (initial != null)
			{
				NameBox = new TextBox { Text = initial, MaxLength = ScanPresets.MaxNameLength, AccessibleName = PresetText.NamePrompt };
				NameBox.TextChanged += (s, e) => { if (showProblem) { showProblem = false; Ok.Enabled = true; Arrange(Zoom.Current(this) / (float)Zoom.Normal); } };
				Controls.Add(NameBox);
			}
			Problem.AutoSize = true;
			Problem.UseMnemonic = false;
			Problem.ForeColor = UserInterface.ErrorColor;
			Controls.Add(Problem);
			Note.Text = note ?? "";
			Note.AutoSize = true;
			Note.UseMnemonic = false;
			Note.ForeColor = SystemColors.GrayText;
			showNote = !string.IsNullOrEmpty(note);
			Controls.Add(Note);

			this.okColour = okColour;
			Ok.Text = ok;
			Ok.Click += (s, e) => { if (TryAccept()) DialogResult = DialogResult.OK; };
			if (okColour is Color colour)
			{
				Ok.FlatStyle = FlatStyle.Flat;
				Ok.FlatAppearance.BorderSize = 0;
				Ok.BackColor = colour;
				Ok.ForeColor = Color.White;
				Ok.EnabledChanged += (s, e) => StyleOkButton();
			}
			CancelButton_.Text = PresetText.Cancel;
			CancelButton_.DialogResult = DialogResult.Cancel;
			Controls.Add(Ok);
			Controls.Add(CancelButton_);
			if (extra != null)
			{
				Extra = new Button { Text = extra, DialogResult = DialogResult.Yes };
				Controls.Add(Extra);
			}
			AcceptButton = Ok;
			CancelButton = CancelButton_;
			Arrange(1f);
			ResumeLayout(true);
			Theme.AttachDialogChrome(this);
			Theme.AttachPopup(this, StyleOkButton);   // dark/Gacha Savior with Simple and Advanced, light with Classic (Gacha Savior with Classic)
			// Delete starts on Cancel (review), so Enter doesn't delete at once.
			// The switch question too: both lose something, so Enter only does that on purpose.
			bool startOnCancel = NameBox == null && (title == PresetText.DeleteTitle || title == PresetText.SwitchTitle);
			Shown += (s, e) => { if (NameBox != null) { NameBox.Focus(); NameBox.SelectAll(); } else if (startOnCancel) CancelButton_.Focus(); };
			if (startOnCancel) ActiveControl = CancelButton_;
		}

		private readonly Color? okColour;

		private void StyleOkButton()
		{
			if (!(okColour is Color colour)) return;
			var p = Theme.PaletteFor(this);
			if (p != null && p.IsGachaSavior)
			{
				bool isDelete = colour.ToArgb() == PresetPicker.DeleteRed.ToArgb();
				Ok.BackColor = Ok.Enabled ? (isDelete ? p.DeleteFill : p.SaveFill) : p.ButtonOff;
				Ok.ForeColor = Ok.Enabled ? (isDelete ? p.DeleteText : p.SaveText) : p.DisabledText;
				Ok.FlatAppearance.BorderSize = Ok.Enabled ? 0 : 1;
				Ok.FlatAppearance.BorderColor = Ok.Enabled ? Color.Empty : p.Border;
				Ok.FlatAppearance.MouseOverBackColor = Color.Empty;
				Ok.FlatAppearance.MouseDownBackColor = Color.Empty;
			}
			else
			{
				Ok.FlatAppearance.BorderSize = 0;
				Ok.FlatAppearance.BorderColor = Color.Empty;
				Ok.FlatAppearance.MouseOverBackColor = Color.Empty;
				Ok.FlatAppearance.MouseDownBackColor = Color.Empty;
				Ok.BackColor = Ok.Enabled ? colour : (p != null ? p.ButtonOff : Color.FromArgb(220, 220, 220));
				Ok.ForeColor = Ok.Enabled ? Color.White : (p != null ? p.Gray : SystemColors.GrayText);
			}
		}

		/// <summary>What OK does: false (and the reason shown, OK disabled until edited) when the name can't be used.</summary>
		internal bool TryAccept()
		{
			string problem = problemOf?.Invoke(Value);
			if (problem == null) return true;
			Problem.Text = problem;
			showProblem = true;
			Ok.Enabled = false;
			Arrange(Zoom.Current(this) / (float)Zoom.Normal);
			NameBox?.Focus();
			return false;
		}

		// Top-down: prompt, name box, the reason (if any), the note; buttons on the right (Extra on the left).
		// Again after a zoom.
		private void Arrange(float f)
		{
			int S(int px) => (int)Math.Round(px * f);
			int width = S(Width_ + (Extra != null ? 40 : 0)), inner = width - 2 * S(Edge), y = S(14);
			void Line(Control c, int before)
			{
				bool on = c == Problem ? showProblem : c == Note ? showNote : true;
				c.Visible = on;
				if (!on) return;
				y += S(before);
				if (c is Label label) { label.MaximumSize = new Size(inner, 0); label.Size = label.PreferredSize; }
				else c.Width = inner;
				c.Location = new Point(S(Edge), y);
				y += c.Height;
			}
			Line(Prompt, 0);
			if (NameBox != null) Line(NameBox, 4);
			Line(Problem, 3);
			Line(Note, 6);
			y += S(16);
			Size Fit(Button button) => new Size(Math.Max(S(80), TextRenderer.MeasureText(button.Text, button.Font).Width + S(24)), Math.Max(S(28), button.Font.Height + S(10)));
			int x = width - S(12), height = 0;
			foreach (var button in new[] { CancelButton_, Ok })
			{
				button.AutoSize = false;
				button.Size = Fit(button);
				x -= button.Width;
				button.Location = new Point(x, y);
				x -= S(8);
				height = Math.Max(height, button.Height);
			}
			if (Extra != null)
			{
				Extra.AutoSize = false;
				Extra.Size = Fit(Extra);
				Extra.Location = new Point(S(12), y);
			}
			ClientSize = new Size(width, y + height + S(12));
		}

		void IZoomed.Zoomed(int percent) => Arrange(percent / (float)Zoom.Normal);

		internal static PresetDialog ForSaveAs() =>
			new PresetDialog(PresetText.SaveAsTitle, PresetText.NamePrompt, "", PresetText.SaveAsNote, PresetText.Save, name => ScanPresets.NameProblem(Settings, name), okColour: PresetMenu.SaveColour);

		internal static PresetDialog ForRename(string name) =>
			new PresetDialog(PresetText.RenameTitle, PresetText.RenamePrompt(name), name, null, PresetText.Rename, n => ScanPresets.NameProblem(Settings, n, renaming: name));

		internal static PresetDialog ForDelete(string name) =>
			new PresetDialog(PresetText.DeleteTitle, PresetText.DeletePrompt(name), null, PresetText.DeleteNote, PresetText.Delete, null, okColour: PresetPicker.DeleteRed);

		/// <summary>Switch (OK), Save changes or Save as preset… (Yes), or Cancel.</summary>
		internal static PresetDialog ForSwitch(ScanPreset from, string to) =>
			new PresetDialog(PresetText.SwitchTitle, PresetText.SwitchPrompt(from.Name, to), null,
				from.BuiltIn ? PresetText.SwitchNoteDefault : PresetText.SwitchNoteOwn(from.Name), PresetText.Switch, null,
				extra: from.BuiltIn ? PresetText.SaveAs : PresetText.SaveChangesButton);

		internal static DialogResult Answer(PresetDialog dialog, Form owner)
		{
			Zoom.Apply(dialog, Zoom.Current(owner));
			return Shower(dialog, owner);
		}

		private static bool Ask(PresetDialog dialog, Form owner) => Answer(dialog, owner) == DialogResult.OK;

		/// <summary>True when a preset was saved (and picked).</summary>
		internal static bool SaveAs(Form owner)
		{
			using (var dialog = ForSaveAs())
				return Ask(dialog, owner) && ScanPresets.SaveAs(Settings, dialog.Value) == null;
		}

		internal static void Rename(Form owner, string name)
		{
			using (var dialog = ForRename(name))
				if (Ask(dialog, owner) && dialog.Value != name) ScanPresets.Rename(Settings, name, dialog.Value);   // a new case counts
		}

		internal static void Delete(Form owner, string name)
		{
			using (var dialog = ForDelete(name))
				if (Ask(dialog, owner)) ScanPresets.Delete(Settings, name);
		}
	}
}
