using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.8.0 (mockup "traveler-hint", pick A): an empty Traveler box means "read the name from the game at the
	// start of each scan". The box shows, as grey hint text, the last name read ("Aether (from the game)"),
	// or "Read from the game" before the first scan. The Traveler setting itself stays empty, so every scan
	// reads the name again; typing a name hides the hint and is used instead, as before.
	internal static class TravelerHint
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
		private const int EM_SETCUEBANNER = 0x1501;

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

		internal static string Text(string lastRead)
		{
			if (string.IsNullOrWhiteSpace(lastRead)) return "Read from the game";
			string name = lastRead.Trim();
			// The game's name is read in lowercase; show it with a capital first letter.
			return char.ToUpperInvariant(name[0]) + name.Substring(1) + " (from the game)";
		}

		// Called with the name read from the game; kept for the hint, even after a restart.
		// Runs on the scan thread at scan start; setting it saves settings.json, and a locked file (another
		// save, antivirus, OneDrive) must never stop the scan for a hint.
		internal static void Remember(string readName)
		{
			if (string.IsNullOrWhiteSpace(readName)) return;
			try
			{
				var settings = Properties.Settings.Default;
				if (settings.LastTravelerName != readName) settings.LastTravelerName = readName;
			}
			catch (Exception ex)
			{
				Logger.Warn(ex, "Couldn't save the Traveler name read from the game for the hint");
			}
		}

		// Shows the hint in this box now and whenever Windows recreates it (zoom, look switch).
		internal static void Attach(TextBox box)
		{
			box.HandleCreated += (s, e) => Show(box);
			Show(box);
		}

		internal static void Show(TextBox box)
		{
			if (box == null || box.IsDisposed) return;
			string text = Text(Properties.Settings.Default.LastTravelerName);
			box.AccessibleDescription = text;   // screen readers don't always read hint text out
			if (!box.IsHandleCreated) return;
			// wParam 1: keep the hint while the empty box has focus; Windows hides it as soon as there's text.
			SendMessage(box.Handle, EM_SETCUEBANNER, (IntPtr)1, text);
		}
	}
}
