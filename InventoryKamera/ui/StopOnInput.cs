using System;
using System.ComponentModel;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.10.2 (mockup "stop-on-input"): the words for stopping a scan by touching the keyboard or mouse.
	internal static class StopText
	{
		internal const string Label = "Keyboard or mouse stops the scan";

		internal const string Tip =
			"While a scan runs, press a key, click, scroll or\n" +
			"move the mouse to stop it, the same as Enter.\n" +
			"A tiny bump of the mouse doesn't count.\n" +
			"When this is off, only Enter stops it.";

		// The line by the Scan button, with the switch on and off. Classic's column is narrow.
		internal const string HintOn = "Don't touch the keyboard or mouse during a scan", HintOff = "Press Enter in the game to stop a scan";
		internal const string ClassicHintOn = "Hands off keys and mouse", ClassicHintOff = "Press 'ENTER' to cancel";

		private static string Did(UserInput input)
		{
			switch (input)
			{
				case UserInput.Key: return "you pressed a key";
				case UserInput.Click: return "you clicked the mouse";
				case UserInput.Wheel: return "you scrolled the wheel";
				case UserInput.Move: return "you moved the mouse";
				default: throw new ArgumentOutOfRangeException(nameof(input));
			}
		}

		/// <summary>The status line of a scan the user stopped. None: with Enter.</summary>
		internal static string Status(UserInput input) =>
			input == UserInput.None ? ScanSession.EnterStoppedStatus : "Stopped: " + Did(input);

		/// <summary>The popup of a scan the user stopped. None: with Enter.</summary>
		internal static string Message(UserInput input) =>
			input == UserInput.None ? ScanSession.EnterStoppedMessage
			: $"The scan stopped because {Did(input)}. Nothing was saved." + Environment.NewLine + Environment.NewLine + "To change this, see Options.";
	}

	// The switch at the bottom of Options and the line by the Scan button, the same in every look.
	internal static class StopSwitch
	{
		private static Properties.Settings Settings => Properties.Settings.Default;

		internal static ToolStripMenuItem AddTo(ToolStripMenuItem options, Form owner)
		{
			var item = new ToolStripMenuItem(StopText.Label)
			{
				ToolTipText = StopText.Tip,
				AccessibleDescription = StopText.Tip.Replace("\n", " "),   // screen readers don't read a menu's tooltip
			};
			item.Click += (s, e) =>
			{
				if (ScanSession.IsRunning) return;
				Settings.StopOnInput = !Settings.StopOnInput;
				Settings.Save();
			};
			Follow(owner, () => item.Checked = Settings.StopOnInput);
			options.DropDownOpening += (s, e) => item.Enabled = !ScanSession.IsRunning;
			options.DropDownItems.Add(item);
			if (Theme.MenuTip(options.DropDown) is ToolTip tip) tip.AutoPopDelay = TipText.ShowMs;   // four lines: longer than Windows' 5 seconds
			return item;
		}

		internal static void ShowHint(Label line, Form owner, string on, string off) =>
			Follow(owner, () => line.Text = Settings.StopOnInput ? on : off);

		// Now, and whenever the switch changes in any look, until the window is gone.
		private static void Follow(Form owner, Action show)
		{
			PropertyChangedEventHandler changed = (s, e) => { if (e.PropertyName == "StopOnInput" && !owner.IsDisposed) show(); };
			Settings.PropertyChanged += changed;
			owner.Disposed += (s, e) => Settings.PropertyChanged -= changed;
			show();
		}
	}
}
