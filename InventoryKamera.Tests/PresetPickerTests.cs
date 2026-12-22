using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.10.0 step 3 (mockup "presets", picks 1A / 2A / 3B) and 3b (your changes: no Custom entry, "Default" and
	// "Custom" headings, Reset, ask before losing edits, a summary on hover, Advanced's buttons (4A), blue Save,
	// red Delete). Offline, with the isolated in-memory settings; windows are created but never shown.
	[TestClass]
	public sealed class PresetPickerTests
	{
		private static readonly FieldInfo Running = typeof(ScanSession).GetField("running", BindingFlags.Static | BindingFlags.NonPublic);

		private static void Isolated(Action<Properties.Settings, SimpleForm, AdvancedForm, MainForm> test)
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			var shower = PresetDialog.Shower;
			var windowsWas = Theme.WindowsIsDark;
			Theme.WindowsIsDark = () => false;   // as ThemeTests: the PC's own app mode never leaks in
			try
			{
				AppStartup.PrepareSettings();
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				PresetDialog.Shower = (d, o) => throw new AssertFailedException("unexpected dialog: " + d.Text);
				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					foreach (var form in new Form[] { simple, advanced, classic }) SimpleLookTests.Bind(form);
					test(Properties.Settings.Default, simple, advanced, classic);
				}
			}
			finally
			{
				PresetDialog.Shower = shower;
				Running.SetValue(null, false);
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;   // back to light while the sandbox settings are in place
				Theme.Refresh();
				Theme.WindowsIsDark = windowsWas;
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}

		private static string[] Texts(IEnumerable<ToolStripItem> items) =>
			items.Select(i => i is ToolStripSeparator ? "—" : i.Text + (i.Enabled ? "" : " [off]") + (i is ToolStripMenuItem m && m.Checked ? " ✓" : "")).ToArray();

		private static void Pick(PresetPicker picker, string name) => picker.Choose(picker.IndexOf(name));

		// Button.PerformClick does nothing on a window that isn't on screen; this is what a click raises.
		private static void Click(Button button)
		{
			Assert.IsTrue(button.Enabled, button.Text + " usable");
			typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(button, new object[] { EventArgs.Empty });
		}

		[TestMethod]
		public void PickingInOneLookSetsTheBoxesAndEveryLookShowsItAndEdited()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				CollectionAssert.AreEqual(new[] { "[Default]", "Standard scan", "Full complete scan", "Genshin Optimizer", "Nothing" }, simple.Presets.Lines.ToArray(), "no Custom entry");
				Assert.AreEqual("Standard scan", simple.Presets.Shown, "a new install");
				Assert.AreEqual("Standard scan", advanced.Presets.Shown);
				Assert.AreEqual("Preset: Standard scan ▾", classic.Presets.Text);
				Assert.AreEqual(PresetText.BoxName, simple.Presets.Box.AccessibleName);
				Assert.AreEqual(PresetText.MoreName, simple.Presets.More.AccessibleName);
				Assert.IsNull(advanced.Presets.More, "Advanced has buttons instead (4A)");

				// No "(edited)" partway through a pick: record what the pickers show at every setting change.
				var seen = new List<string>();
				System.ComponentModel.PropertyChangedEventHandler watch = (o, e) => seen.Add(simple.Presets.Shown + " | " + advanced.Presets.Shown + " | " + classic.Presets.Text);
				s.PropertyChanged += watch;
				Pick(simple.Presets, "Full complete scan");
				s.PropertyChanged -= watch;
				Assert.IsTrue(seen.Count > 3, "several boxes changed");
				Assert.IsFalse(seen.Any(t => t.Contains("(edited)")), string.Join("\n", seen));

				Assert.AreEqual("Full complete scan", simple.Presets.Shown);
				Assert.AreEqual("Full complete scan", advanced.Presets.Shown, "Advanced follows");
				Assert.AreEqual("Preset: Full complete scan ▾", classic.Presets.Text, "Classic follows");
				Assert.IsTrue(simple.ObtainDates.Checked && simple.Currency.Checked && advanced.Currency.Checked);
				Assert.AreEqual(1m, s.MinimumWeaponRarity);
				Assert.AreEqual("1★ and up, any level · Change", simple.WeaponsLine.Text);

				advanced.Materials.Checked = false;   // as a click would
				Assert.AreEqual("Full complete scan (edited)", simple.Presets.Shown);
				Assert.AreEqual("Full complete scan (edited)", advanced.Presets.Shown);
				Assert.AreEqual("Preset: Full complete scan (edited) ▾", classic.Presets.Text);
				simple.Materials.Checked = true;
				Assert.AreEqual("Full complete scan", advanced.Presets.Shown, "matches again");

				simple.Presets.Choose(0);   // the "Default" heading
				Assert.AreEqual("Full complete scan", simple.Presets.Shown, "a heading picks nothing");
				Assert.AreEqual(simple.Presets.IndexOf("Full complete scan"), simple.Presets.Box.SelectedIndex);

				// Classic's menu picks too.
				classic.Presets.DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == "Nothing").PerformClick();
				Assert.AreEqual("Nothing", simple.Presets.Shown);
				Assert.IsFalse(s.ScanWeapons || s.ScanArtifacts || s.ScanCharacters || s.ScanCharDevItems || s.ScanMaterials || s.ReadObtainDates || s.CountCurrency);
			});
		}

		[TestMethod]
		public void PickingAnotherPresetWhileEditedAsksFirst()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				var answers = new Queue<DialogResult>();
				var asked = new List<string>();
				PresetDialog.Shower = (dialog, owner) =>
				{
					asked.Add(dialog.Text + ": " + dialog.Prompt.Text + " | " + (dialog.Extra?.Text ?? "-"));
					if (dialog.Text == PresetText.SwitchTitle)
					{
						Assert.AreSame(dialog.CancelButton_, dialog.ActiveControl, "starts on Cancel, so Enter keeps the edits");
						Assert.AreEqual(simple.Presets.Shown, ScanPresets.ShownName(s), "the box shows the current pick while asking");
					}
					if (dialog.NameBox != null) { dialog.NameBox.Text = "Mine"; return dialog.TryAccept() ? DialogResult.OK : DialogResult.Cancel; }
					return answers.Dequeue();
				};

				s.ScanMaterials = false;   // Standard scan (edited)
				answers.Enqueue(DialogResult.Cancel);
				Pick(advanced.Presets, "Nothing");
				Assert.AreEqual("Unsaved changes: You changed some boxes since picking “Standard scan”. Switch to “Nothing” and lose those changes? | Save as preset…", asked.Single());
				Assert.AreEqual("Standard scan (edited)", advanced.Presets.Shown, "Cancel keeps the edits");
				Assert.AreEqual(advanced.Presets.IndexOf("Standard scan"), advanced.Presets.Box.SelectedIndex, "the list shows the pick again");
				Assert.IsFalse(s.ScanMaterials);

				// Save as preset… (a default preset can't be changed): saved under a name, then switched.
				answers.Enqueue(DialogResult.Yes);
				Pick(simple.Presets, "Nothing");
				Assert.AreEqual(PresetText.SaveAsTitle + ": Name | -", asked.Last());
				Assert.AreEqual("Nothing", simple.Presets.Shown);
				Assert.AreEqual(false, ScanPresets.Find(s, "Mine").Values["ScanMaterials"], "the edits were kept in “Mine”");
				Assert.IsTrue((bool)ScanPresets.Find(s, "Mine").Values["ScanWeapons"]);

				// Your own, edited: Save changes, then switched.
				Pick(simple.Presets, "Mine");
				s.NumOfCharToScan = 7;
				answers.Enqueue(DialogResult.Yes);
				Pick(advanced.Presets, "Standard scan");
				StringAssert.EndsWith(asked.Last(), "| " + PresetText.SaveChangesButton);
				Assert.AreEqual(7, ScanPresets.Find(s, "Mine").Values["NumOfCharToScan"]);
				Assert.AreEqual("Standard scan", simple.Presets.Shown);

				// Switch: edits dropped. Not edited: no question.
				s.NumOfCharToScan = 3;
				answers.Enqueue(DialogResult.OK);
				int before = asked.Count;
				Pick(simple.Presets, "Mine");
				Assert.AreEqual(before + 1, asked.Count);
				Assert.AreEqual(7, s.NumOfCharToScan);
				Pick(simple.Presets, "Nothing");
				Assert.AreEqual(before + 1, asked.Count, "nothing to lose, nothing asked");

				// Classic's menu holding a preset deleted since it opened: nothing happens.
				var stale = ScanPresets.Find(s, "Mine");
				Assert.IsNull(ScanPresets.Delete(s, "Mine"));
				Assert.IsFalse(PresetMenu.Pick(classic, stale));
				Assert.AreEqual("Nothing", ScanPresets.Selected(s));

				// The picked one again does nothing (Reset does that), even when edited.
				s.ScanWeapons = true;
				Pick(simple.Presets, "Nothing");
				Assert.IsTrue(s.ScanWeapons);
				Assert.AreEqual(before + 1, asked.Count);
			});
		}

		[TestMethod]
		public void TheMenusListOnlyWhatAppliesInColour()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				CollectionAssert.AreEqual(new[] { "Save as preset…", "Default presets can't be changed [off]" }, Texts(PresetMenu.ManageItems(simple)), "a default preset");
				s.ScanMaterials = false;
				CollectionAssert.AreEqual(new[] { "Save as preset…", "Reset to “Standard scan”", "Default presets can't be changed [off]" }, Texts(PresetMenu.ManageItems(simple)), "edited");
				PresetMenu.ManageItems(simple)[1].PerformClick();   // Reset
				Assert.IsTrue(s.ScanMaterials);
				Assert.AreEqual("Standard scan", simple.Presets.Shown);

				s.NumOfCharToScan = 8;
				Assert.IsNull(ScanPresets.SaveAs(s, "Weekly 5★"));
				CollectionAssert.AreEqual(new[] { "Save as preset…", "Save changes to “Weekly 5★” [off]", "Rename “Weekly 5★”…", "—", "Delete “Weekly 5★”…" },
					Texts(PresetMenu.ManageItems(simple)), "yours, not edited");
				s.NumOfCharToScan = 9;
				var items = PresetMenu.ManageItems(simple);
				CollectionAssert.AreEqual(new[] { "Save as preset…", "Reset to “Weekly 5★”", "Save changes to “Weekly 5★”", "Rename “Weekly 5★”…", "—", "Delete “Weekly 5★”…" },
					Texts(items), "yours, edited");
				Assert.AreEqual(PresetMenu.SaveColour.ToArgb(), items[2].ForeColor.ToArgb(), "Save changes in blue");
				Assert.AreEqual(PresetMenu.DeleteColour.ToArgb(), items[5].ForeColor.ToArgb(), "Delete in red");
				Assert.AreEqual(Theme.Dark.Link.ToArgb(), Theme.DarkFore(PresetMenu.SaveColour)?.ToArgb(), "dark partners exist");
				Assert.AreEqual(Theme.Dark.Error.ToArgb(), Theme.DarkFore(PresetMenu.DeleteColour)?.ToArgb());

				var menu = new ToolStripMenuItem().DropDownItems;
				PresetMenu.Fill(menu, classic);
				CollectionAssert.AreEqual(new[] { "Default [off]", "Standard scan", "Full complete scan", "Genshin Optimizer", "Nothing", "Custom [off]", "Weekly 5★ ✓", "—",
					"Save as preset…", "Reset to “Weekly 5★”", "Save changes to “Weekly 5★”", "Rename “Weekly 5★”…", "—", "Delete “Weekly 5★”…" }, Texts(menu.Cast<ToolStripItem>()));
				Assert.AreEqual(PresetText.Summary(ScanPresets.BuiltIns(s)[1]), menu[2].ToolTipText, "Classic: the summary on hover");
				var classicTip = (ToolTip)typeof(ToolStrip).GetProperty("ToolTip", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(PresetMenu.ClassicItem(classic).DropDown);
				Assert.AreEqual(TipText.ShowMs, classicTip.AutoPopDelay, "Classic: long enough to read");
				CollectionAssert.AreEqual(new[] { "[Default]", "Standard scan", "Full complete scan", "Genshin Optimizer", "Nothing", "[Custom]", "Weekly 5★" }, simple.Presets.Lines.ToArray());

				// Advanced's buttons (4A): all five always there, greyed when they don't apply; Save blue, Delete red.
				var p = advanced.Presets;
				void Buttons(string when, bool save, bool reset, bool renameDelete)
				{
					Assert.IsTrue(p.SaveAsButton.Enabled, when + ": Save as…");
					Assert.AreEqual(save, p.SaveButton.Enabled, when + ": Save");
					Assert.AreEqual(reset, p.ResetButton.Enabled, when + ": Reset");
					Assert.AreEqual(renameDelete, p.RenameButton.Enabled, when + ": Rename…");
					Assert.AreEqual(renameDelete, p.DeleteButton.Enabled, when + ": Delete");
					Assert.AreEqual((save ? PresetMenu.SaveColour : Color.FromArgb(220, 220, 220)).ToArgb(), p.SaveButton.BackColor.ToArgb(), when + ": Save's colour");
					Assert.AreEqual((renameDelete ? PresetPicker.DeleteRed : Color.FromArgb(220, 220, 220)).ToArgb(), p.DeleteButton.BackColor.ToArgb(), when + ": Delete's colour");
				}
				CollectionAssert.AreEqual(new[] { "Save as…", "Save", "Reset", "Rename…", "Delete" }, new[] { p.SaveAsButton, p.SaveButton, p.ResetButton, p.RenameButton, p.DeleteButton }.Select(b => b.Text).ToArray());
				Buttons("yours, edited", save: true, reset: true, renameDelete: true);
				Click(p.SaveButton);
				Assert.AreEqual("Weekly 5★", simple.Presets.Shown);
				Assert.AreEqual(9, ScanPresets.Find(s, "Weekly 5★").Values["NumOfCharToScan"]);
				Buttons("yours", save: false, reset: false, renameDelete: true);
				Pick(p, "Standard scan");
				Buttons("a default preset", save: false, reset: false, renameDelete: false);
				s.ScanMaterials = false;
				Buttons("a default preset, edited", save: false, reset: true, renameDelete: false);
				Click(p.ResetButton);
				Assert.IsTrue(s.ScanMaterials);

				// During a scan: greyed pickers and buttons, nothing in the menus works.
				Running.SetValue(null, true);
				simple.Presets.Refresh();
				p.Refresh();
				Assert.IsFalse(simple.Presets.Box.Enabled || simple.Presets.More.Enabled || p.Box.Enabled || p.SaveAsButton.Enabled || p.ResetButton.Enabled);
				Assert.IsTrue(PresetMenu.ManageItems(simple).All(i => !i.Enabled));
				PresetMenu.Fill(menu, classic);
				Assert.IsTrue(menu.OfType<ToolStripMenuItem>().All(i => !i.Enabled), "Classic's menu too");
				Pick(p, "Nothing");
				Assert.AreEqual("Standard scan", ScanPresets.Selected(s), "a pick during a scan does nothing");
				Running.SetValue(null, false);
				simple.Presets.Refresh();
				Assert.IsTrue(simple.Presets.Box.Enabled && simple.Presets.More.Enabled);
			});
		}

		[TestMethod]
		public void SummariesSayWhatEachPresetScans()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				var b = ScanPresets.BuiltIns(s);
				Assert.AreEqual(
					"The app's everyday defaults: weapons, artifacts,\ncharacters, and materials, without obtain dates or\nprimogem and fate counts.\n\n" +
					"Weapons: 3★ and up, any level\nArtifacts: 4★ and up, any level, every page\nCharacters: every character\nCharacter development items\nMaterials\nEquipped items kept on their owners",
					PresetText.Summary(b[0]));
				Assert.AreEqual(
					"Scans everything the app can read, with no rarity\nor level filters, including obtain dates and\nprimogem and fate counts.\n\n" +
					"Weapons: 1★ and up, any level\nArtifacts: 1★ and up, any level, every page\nCharacters: every character\nObtain dates\nCharacter development items\nMaterials\nPrimogems and fates\nEquipped items kept on their owners",
					PresetText.Summary(b[1]));
				Assert.AreEqual(
					"Scans only weapons, artifacts, and characters —\nthe gear and roster Genshin Optimizer uses.\n\n" +
					"Weapons: 3★ and up, any level\nArtifacts: 4★ and up, any level, every page\nCharacters: every character\nEquipped items kept on their owners",
					PresetText.Summary(b[2]));
				Assert.AreEqual(
					"Unticks every section so you can start from scratch\nand pick only what you want.",
					PresetText.Summary(b[3]));

				// Custom presets show their settings list only (no built-in description).
				Assert.IsNull(ScanPresets.SaveAs(s, "My scan"));
				var custom = ScanPresets.Find(s, "My scan");
				Assert.IsNull(PresetText.BuiltInDescription(custom));
				Assert.AreEqual(
					"Weapons: 3★ and up, any level\nArtifacts: 4★ and up, any level, every page\nCharacters: every character\nCharacter development items\nMaterials\nEquipped items kept on their owners",
					PresetText.Summary(custom));

				// An empty custom preset still falls back to "Unticks every section".
				ScanPresets.Apply(b[3], s);
				Assert.IsNull(ScanPresets.SaveAs(s, "Empty custom"));
				Assert.AreEqual("Unticks every section", PresetText.Summary(ScanPresets.Find(s, "Empty custom")));
			});
		}

		[TestMethod]
		public void TheClosedBoxIgnoresArrowsTypingAndTheWheel()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				s.MinimumWeaponLevel = 40;   // boxes set by hand, which a stray key must not lose
				var box = simple.Presets.Box;
				void Key(Keys key, bool alt = false)
				{
					var args = new KeyEventArgs(key | (alt ? Keys.Alt : Keys.None));
					typeof(Control).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(box, new object[] { args });
					Assert.AreEqual(!alt, args.Handled, $"{key}{(alt ? " with Alt" : "")} handled");
				}
				foreach (var key in new[] { Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.PageUp, Keys.PageDown, Keys.Home, Keys.End }) Key(key);
				Key(Keys.Down, alt: true);   // Alt+Down still opens the list
				var press = new KeyPressEventArgs('n');
				typeof(Control).GetMethod("OnKeyPress", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(box, new object[] { press });
				Assert.IsTrue(press.Handled, "typing a letter");
				var wheel = new HandledMouseEventArgs(MouseButtons.None, 0, 5, 5, -120);
				typeof(Control).GetMethod("OnMouseWheel", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(box, new object[] { wheel });
				Assert.IsTrue(wheel.Handled, "the wheel");
				Assert.AreEqual("Standard scan (edited)", simple.Presets.Shown);
				Assert.AreEqual(40m, s.MinimumWeaponLevel);
			});
		}

		[System.Runtime.InteropServices.DllImport("user32.dll")]
		private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

		// Release review: arrow keys then Enter in the open list raised the choice twice, so "Unsaved changes" opened
		// twice and Save changes in both saved the other preset's boxes over yours. Real keys, sent to a real list.
		[TestMethod]
		public void KeysInTheOpenListAskOnceAndEscShowsThePickAgain()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				s.ScanMaterials = false;
				Assert.IsNull(ScanPresets.SaveAs(s, "Mine"));

				int asked = 0;
				PresetDialog.Shower = (dialog, owner) =>
				{
					asked++;
					Application.DoEvents();   // a modal window pumps messages: a second queued choice would run here
					return DialogResult.Yes;  // Save changes
				};

				using (var window = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), ShowInTaskbar = false, Size = new Size(700, 200) })
				using (var tips = new ToolTip())
				using (var picker = new PresetPicker(window, window, 10, 10, 520, tips))
				{
					window.Show();
					void Keys_(params Keys[] keys)
					{
						picker.Box.Focus();
						picker.Box.DroppedDown = true;
						Application.DoEvents();
						Assert.IsTrue(picker.Box.DroppedDown, "the list is open");
						foreach (var key in keys)
						{
							SendMessage(picker.Box.Handle, 0x100, (IntPtr)(int)key, IntPtr.Zero);   // WM_KEYDOWN
							Application.DoEvents();
						}
						Assert.IsFalse(picker.Box.DroppedDown, "the list closed");
					}

					// "Mine" is the last line; Up steps over the "Custom" heading to "Nothing".
					s.NumOfCharToScan = 7;   // Mine (edited)
					Keys_(Keys.Up, Keys.Enter);
					Assert.AreEqual(1, asked, "arrow + Enter asks once");
					Assert.AreEqual("Nothing", picker.Shown);
					Assert.AreEqual("Nothing", ScanPresets.Selected(s));
					var mine = ScanPresets.Find(s, "Mine");
					Assert.AreEqual(7, mine.Values["NumOfCharToScan"], "the edit was saved in “Mine”");
					Assert.AreEqual(true, mine.Values["ScanWeapons"], "“Mine” didn't get Nothing's boxes");

					Keys_(Keys.End, Keys.Enter);
					Assert.AreEqual("Mine", ScanPresets.Selected(s), "End + Enter still picks");
					Keys_(Keys.Up, Keys.Enter);
					Assert.AreEqual("Nothing", ScanPresets.Selected(s), "and so does a second arrow + Enter");
					Assert.AreEqual(1, asked, "nothing edited, nothing asked");

					foreach (var key in new[] { Keys.End, Keys.Up })
					{
						Keys_(key, Keys.Escape);
						Assert.AreEqual("Nothing", ScanPresets.Selected(s), key + " + Esc picks nothing");
						Assert.AreEqual("Nothing", picker.Shown, key + " + Esc: the box shows the pick again");
						Assert.AreEqual(picker.IndexOf("Nothing"), picker.Box.SelectedIndex);
					}
				}
			});
		}

		// Windows takes a single & in a menu as a shortcut mark and hides it.
		[TestMethod]
		public void AnAmpersandInANameShowsInTheMenus()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				Assert.IsNull(ScanPresets.SaveAs(s, "R&D team"));
				s.NumOfCharToScan = 5;
				Assert.AreEqual("Preset: R&&D team (edited) ▾", classic.Presets.Text);
				Assert.AreEqual("R&D team (edited)", classic.Presets.ToolTipText, "tooltips show & as it is");
				CollectionAssert.AreEqual(new[] { "Save as preset…", "Reset to “R&&D team”", "Save changes to “R&&D team”", "Rename “R&&D team”…", "—", "Delete “R&&D team”…" },
					Texts(PresetMenu.ManageItems(simple)));
				var menu = new ToolStripMenuItem().DropDownItems;
				PresetMenu.Fill(menu, classic);
				var item = menu.OfType<ToolStripMenuItem>().Single(i => i.Checked);
				Assert.AreEqual("R&&D team", item.Text);
				Assert.AreEqual("R&D team (edited)", simple.Presets.Shown, "the drop-down draws & itself");

				PresetMenu.ManageItems(simple)[2].PerformClick();   // Save changes: the real name is used
				Assert.AreEqual(5, ScanPresets.Find(s, "R&D team").Values["NumOfCharToScan"]);
				Assert.AreEqual("Preset: " + new string('W', 22) + "&&… ▾", PresetText.ClassicTitle(new string('W', 22) + "&" + new string('W', 9), false), "cut by what shows, then escaped");
			});
		}

		[TestMethod]
		public void SaveRenameAndDeleteThroughTheDialogs()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				string type = null;
				var asked = new List<string>();
				PresetDialog.Shower = (dialog, owner) =>
				{
					asked.Add(dialog.Text);
					if (type != null) dialog.NameBox.Text = type;
					return dialog.TryAccept() ? DialogResult.OK : DialogResult.Cancel;
				};

				s.ScanMaterials = false;
				type = "  No materials ";
				PresetMenu.ManageItems(simple)[0].PerformClick();   // Save as preset…
				Assert.AreEqual("No materials", simple.Presets.Shown, "saved, trimmed and picked");
				Assert.AreEqual("Preset: No materials ▾", classic.Presets.Text);

				// A taken name: the dialog stays open with the reason; typing hides it.
				using (var dialog = PresetDialog.ForSaveAs())
				{
					Assert.AreEqual(PresetMenu.SaveColour.ToArgb(), dialog.Ok.BackColor.ToArgb(), "Save in blue");
					dialog.NameBox.Text = "no MATERIALS";
					Assert.IsFalse(dialog.TryAccept());
					Assert.IsTrue(dialog.ShowsProblem);
					Assert.IsFalse(dialog.Ok.Enabled, "Save disabled while name is taken");
					StringAssert.Contains(dialog.Problem.Text, "already have");
					dialog.NameBox.Text = "standard scan";
					Assert.IsFalse(dialog.ShowsProblem, "typing hides the reason");
					Assert.IsTrue(dialog.Ok.Enabled, "typing re-enables Save");
					Assert.IsFalse(dialog.TryAccept());
					Assert.IsFalse(dialog.Ok.Enabled, "Save disabled for built-in name");
					StringAssert.Contains(dialog.Problem.Text, "the app uses");
					dialog.NameBox.Text = "Fresh";
					Assert.IsTrue(dialog.Ok.Enabled, "typing re-enables Save");
					Assert.IsTrue(dialog.TryAccept());
				}

				type = "Weekly";
				Click(advanced.Presets.RenameButton);
				Assert.AreEqual("Weekly", advanced.Presets.Shown, "renamed; the pick follows");
				CollectionAssert.Contains(simple.Presets.Names.ToArray(), "Weekly");
				CollectionAssert.DoesNotContain(simple.Presets.Names.ToArray(), "No materials");

				type = null;
				Click(advanced.Presets.DeleteButton);
				Assert.AreEqual("Standard scan (edited)", simple.Presets.Shown, "deleted; Standard scan, edited (your pick)");
				Assert.IsFalse(s.ScanMaterials, "the boxes stay as they were");
				Assert.AreEqual(0, ScanPresets.Customs(s).Count);
				CollectionAssert.DoesNotContain(simple.Presets.Lines.ToArray(), "[Custom]", "no Custom heading without presets");
				CollectionAssert.AreEqual(new[] { PresetText.SaveAsTitle, PresetText.RenameTitle, PresetText.DeleteTitle }, asked.ToArray());

				using (var delete = PresetDialog.ForDelete("Weekly"))
				{
					Assert.IsNull(delete.NameBox, "Delete only asks");
					Assert.AreSame(delete.CancelButton_, delete.ActiveControl, "starts on Cancel, so Enter doesn't delete");
					Assert.AreEqual(PresetPicker.DeleteRed.ToArgb(), delete.Ok.BackColor.ToArgb(), "Delete in red");
					Assert.AreEqual("Delete the preset “Weekly”?", delete.Prompt.Text);
					Assert.AreEqual(PresetText.DeleteNote, delete.Note.Text);
				}
			});
		}

		private static Rectangle In(Control c, Control frame) => frame.RectangleToClient(c.Parent.RectangleToScreen(c.Bounds));

		private static bool SetVisible(Control c) =>
			(bool)typeof(Control).GetMethod("GetState", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(c, new object[] { 2 });

		[TestMethod]
		public void TheRowFitsEveryLookAtEveryZoomInBothThemes()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				Assert.AreEqual(new Size(344, 556), simple.ClientSize, "Simple keeps its size");
				Assert.AreEqual(new Size(864, 561), advanced.ClientSize, "Advanced keeps its size");
				Assert.AreEqual(175, Zoom.Usable(300, Zoom.Measure(simple), new Rectangle(0, 0, 1920, 1032)), "Simple: up to 175 % on 1080p");
				Assert.AreEqual(175, Zoom.Usable(300, Zoom.Measure(advanced), new Rectangle(0, 0, 1920, 1032)), "Advanced: up to 175 % on 1080p");
				Assert.IsNull(ScanPresets.SaveAs(s, "Mine"));
				Assert.IsNull(ScanPresets.SaveAs(s, new string('W', ScanPresets.MaxNameLength)));
				Pick(simple.Presets, "Mine");
				s.NumOfCharToScan = 4;   // "(edited)" in the box, every Advanced button usable

				foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
				{
					Theme.Set(theme);
					foreach (int zoom in new[] { 100, 175, 300 })
						foreach (var (form, picker) in new (Form, PresetPicker)[] { (simple, simple.Presets), (advanced, advanced.Presets) })
						{
							Zoom.Set(form, zoom);
							string at = $"{form.GetType().Name} {zoom} % {theme}";
							var group = picker.Box.Parent;
							var inside = new Rectangle(Point.Empty, group.Size);
							var row = new Control[] { picker.Caption, picker.Box, picker.More, picker.SaveAsButton, picker.SaveButton, picker.ResetButton, picker.RenameButton, picker.DeleteButton }.Where(c => c != null).ToList();
							foreach (var c in row)
							{
								Assert.IsTrue(inside.Contains(c.Bounds), $"{at}: {c.Text} {c.Bounds} inside its box {group.Size}");
								foreach (Control other in group.Controls)
									if (other != c && SetVisible(other))
										Assert.IsFalse(c.Bounds.IntersectsWith(other.Bounds), $"{at}: {c.Text} {c.Bounds} over {other.Text} {other.Bounds}");
							}
							for (int i = 1; i < row.Count; i++)
								Assert.IsTrue(row[i - 1].Right <= row[i].Left, $"{at}: {row[i - 1].Text} before {row[i].Text}");
							Assert.IsTrue(picker.Box.ItemHeight >= picker.Box.Font.Height, $"{at}: list lines tall enough");
							foreach (var line in picker.Names)
								Assert.IsTrue(TextRenderer.MeasureText(line, picker.Box.Font).Width + 14 <= picker.Box.DropDownWidth, $"{at}: \"{line}\" fits the open list ({picker.Box.DropDownWidth} px)");
							foreach (var button in row.OfType<Button>())
							{
								int need = TextRenderer.MeasureText(button.Text, button.Font).Width;
								Assert.IsTrue(need + 8 <= button.Width,   // a Windows button wraps its text with less (Rename… lost its "…")
									$"{at}: \"{button.Text}\" needs {need} px, button {button.Width}");
							}
							// Every default preset's name fits the box (the arrow takes about the box's height).
							using (var g = picker.Box.CreateGraphics())
								foreach (var name in ScanPresets.BuiltIns(s).Select(p => p.Name))
								{
									int need = TextRenderer.MeasureText(g, name, picker.Box.Font).Width;
									Assert.IsTrue(need <= picker.Box.Width - picker.Box.Height, $"{at}: \"{name}\" needs {need} px, box {picker.Box.Width}");
								}
							Assert.AreEqual(Theme.IsDark ? Theme.Dark.Text.ToArgb() : SystemColors.ControlText.ToArgb(), picker.Caption.ForeColor.ToArgb(), at + ": label follows the theme");
							if (picker.SaveButton != null)
							{
								Assert.AreEqual(PresetMenu.SaveColour.ToArgb(), picker.SaveButton.BackColor.ToArgb(), at + ": Save stays blue");
								Assert.AreEqual(PresetPicker.DeleteRed.ToArgb(), picker.DeleteButton.BackColor.ToArgb(), at + ": Delete stays red");
							}
						}
					foreach (var form in new Form[] { simple, advanced }) Zoom.Set(form, 100);
				}

				// Simple: the scan's lines (shown only during a scan) stay above the buttons; nothing leaves the window.
				var buttons = In(simple.OpenOptimizer, simple);
				foreach (Control c in new Control[] { simple.Status, simple.Progress, simple.Counts, simple.Errors })
				{
					Assert.IsTrue(In(c, simple).Bottom <= buttons.Top, $"{c.GetType().Name} {In(c, simple)} above the buttons {buttons}");
					Assert.IsTrue(simple.ClientRectangle.Contains(In(c, simple)));
				}
				Assert.IsTrue(In(simple.Presets.More, simple).Bottom < In(simple.Weapons, simple).Top, "the row is above Weapons");
				Assert.IsTrue(In(simple.Currency, simple).Bottom <= In(simple.Currency.Parent.Parent, simple).Bottom, "the last row fits its box");

				// Advanced: no box overlaps another, everything inside the window.
				var groups = advanced.Controls.OfType<GroupBox>().ToList();
				foreach (var g in groups)
				{
					Assert.IsTrue(advanced.ClientRectangle.Contains(g.Bounds), g.Text + " inside the window");
					foreach (var other in groups) Assert.IsTrue(g == other || !g.Bounds.IntersectsWith(other.Bounds), g.Text + " overlaps " + other.Text);
					foreach (Control c in g.Controls) Assert.IsTrue(new Rectangle(Point.Empty, g.Size).Contains(c.Bounds), $"{g.Text}: {c.Text} {c.Bounds} fits in its box");
				}

				// Classic: after Options; a 40-character name, edited, still fits its bar (a MenuStrip hides what doesn't fit).
				var bar = classic.MainMenuStrip ?? classic.Controls.OfType<MenuStrip>().First();
				var names = bar.Items.Cast<ToolStripItem>().Select(i => i.Text).ToList();
				Assert.AreEqual(names.IndexOf("Options") + 1, names.IndexOf(classic.Presets.Text), string.Join(", ", names));
				string longName = new string('W', ScanPresets.MaxNameLength);
				ScanPresets.Apply(ScanPresets.Find(s, longName), s);   // saved above
				s.ScanWeapons = !s.ScanWeapons;
				Assert.AreEqual("Preset: " + new string('W', 23) + "… (edited) ▾", classic.Presets.Text, "cut to 24 characters");
				Assert.AreEqual(longName + " (edited)", classic.Presets.ToolTipText, "the whole name in the tooltip");
				Assert.IsTrue(bar.ShowItemToolTips, "the menu bar shows that tooltip");
				foreach (int zoom in new[] { 100, Zoom.Usable(300, Zoom.Measure(classic), new Rectangle(0, 0, 1920, 1032)) })
				{
					Zoom.Set(classic, zoom);
					bar.PerformLayout();
					Assert.IsTrue(bar.Items.Cast<ToolStripItem>().All(i => !i.Available || i.Placement == ToolStripItemPlacement.Main), $"{zoom} %: every menu shows ({string.Join(", ", bar.Items.Cast<ToolStripItem>().Select(i => i.Text + " " + i.Placement))})");
					Assert.IsTrue(classic.Presets.Bounds.Right <= bar.Width, $"{zoom} %: {classic.Presets.Bounds} in a {bar.Width} px bar");
				}
				Zoom.Set(classic, 100);
			});
		}

		[TestMethod]
		public void DialogsFitAndFollowTheTheme()
		{
			Isolated((s, simple, advanced, classic) =>
			{
				var standard = ScanPresets.BuiltIns(s)[0];
				Assert.IsNull(ScanPresets.SaveAs(s, "A very long preset name of forty chars!"));
				var own = ScanPresets.Find(s, "A very long preset name of forty chars!");
				foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark })
				{
					Theme.Set(theme);
					foreach (int zoom in new[] { 100, 175, 300 })
						foreach (var make in new Func<PresetDialog>[] { PresetDialog.ForSaveAs, () => PresetDialog.ForRename(own.Name), () => PresetDialog.ForDelete("Weekly"),
							() => PresetDialog.ForSwitch(standard, "Genshin Optimizer"), () => PresetDialog.ForSwitch(own, "Genshin Optimizer") })
							using (var dialog = make())
							{
								Zoom.Apply(dialog, zoom);
								SimpleLookTests.Bind(dialog);
								if (dialog.NameBox != null) { dialog.NameBox.Text = "standard scan"; dialog.TryAccept(); }
								string at = $"{dialog.Text} {zoom} % {theme}";
								var all = new Control[] { dialog.Prompt, dialog.NameBox, dialog.Problem, dialog.Note, dialog.Ok, dialog.CancelButton_, dialog.Extra }.Where(c => c != null && SetVisible(c)).ToList();
								foreach (var c in all)
								{
									Assert.IsTrue(dialog.ClientRectangle.Contains(c.Bounds), $"{at}: {c.Text} {c.Bounds} inside {dialog.ClientSize}");
									foreach (var other in all) Assert.IsTrue(c == other || !c.Bounds.IntersectsWith(other.Bounds), $"{at}: {c.Text} over {other.Text}");
									if (c is Button button)
										Assert.IsTrue(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{at}: \"{button.Text}\" fits");
								}
								Assert.AreEqual(theme == ThemeChoice.Dark ? Theme.Dark.Back.ToArgb() : SystemColors.Control.ToArgb(), dialog.BackColor.ToArgb(), at + ": background");
								if (dialog.NameBox != null)
									Assert.AreEqual(theme == ThemeChoice.Dark ? Theme.Dark.Error.ToArgb() : UserInterface.ErrorColor.ToArgb(), dialog.Problem.ForeColor.ToArgb(), at + ": the reason in red");
							}
				}
			});
		}
	}
}
