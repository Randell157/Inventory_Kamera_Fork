using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace InventoryKamera
{
	// What every look's window does around a scan: flash the taskbar when it ends, open the export
	// folder, send the scan to Genshin Optimizer. Moved out of MainForm for 1.7, unchanged.
	internal static class ScanWindows
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		// The game usually has focus when a scan ends, and Windows won't let the window jump in front
		// of it. So flash the taskbar button until the window is brought forward, and show a summary
		// popup (OK only, no questions).
		internal static void ShowScanEnded(Form window, string title, string message, MessageBoxIcon icon)
		{
			window.BeginInvoke((MethodInvoker)delegate
			{
				FlashTaskbar(window.Handle);
				MessageBox.Show(window, message, title, MessageBoxButtons.OK, icon);
			});
		}

		// 1.9.0: a finished scan gets the app's own window (mockup "currency-popup", 3A): pulls, what changed since the
		// last scan, the files, and an Open folder button. Stopped and failed scans keep the message box.
		internal static void ShowScanComplete(Form window, ScanReport report)
		{
			window.BeginInvoke((MethodInvoker)delegate
			{
				FlashTaskbar(window.Handle);
				using (var complete = new ScanCompleteWindow(report))
				{
					Zoom.Apply(complete, Zoom.Current(window));
					complete.ShowDialog(window);
				}
			});
		}

		// The files that can be selected in Explorer: those that exist in the first one's folder (Explorer selects
		// items of one folder). Null folder when none exists.
		internal static (string Folder, List<string> Files) Selection(IEnumerable<string> files)
		{
			var existing = (files ?? Enumerable.Empty<string>()).Where(f => !string.IsNullOrEmpty(f) && File.Exists(f)).ToList();
			if (existing.Count == 0) return (null, existing);
			string folder = Path.GetDirectoryName(Path.GetFullPath(existing[0]));
			return (folder, existing.Where(f => string.Equals(Path.GetDirectoryName(Path.GetFullPath(f)), folder, StringComparison.OrdinalIgnoreCase)).ToList());
		}

		// Opens the folder in Explorer with the files selected (Windows' own call; "explorer /select" takes only one).
		internal static void ShowInExplorer(IEnumerable<string> files)
		{
			var (folder, selected) = Selection(files);
			if (folder == null) { OpenFolder(Path.GetDirectoryName(files?.FirstOrDefault() ?? "")); return; }
			var pidls = new List<IntPtr>();
			IntPtr folderPidl = IntPtr.Zero;
			try
			{
				if (SHParseDisplayName(folder, IntPtr.Zero, out folderPidl, 0, out _) != 0) throw new InvalidOperationException("folder not parsed");
				foreach (var file in selected)
					if (SHParseDisplayName(Path.GetFullPath(file), IntPtr.Zero, out IntPtr pidl, 0, out _) == 0) pidls.Add(pidl);
				int result = SHOpenFolderAndSelectItems(folderPidl, (uint)pidls.Count, pidls.ToArray(), 0);
				if (result != 0) throw new InvalidOperationException("SHOpenFolderAndSelectItems: 0x" + result.ToString("X8"));
			}
			catch (Exception ex)
			{
				Logger.Warn(ex, "Couldn't select the files in Explorer; opening it with the first one selected");
				try { Process.Start("explorer.exe", $"/select,\"{selected[0]}\""); }
				catch (Exception ex2) { Logger.Warn(ex2, "Couldn't open Explorer"); }
			}
			finally
			{
				foreach (var pidl in pidls) Marshal.FreeCoTaskMem(pidl);
				if (folderPidl != IntPtr.Zero) Marshal.FreeCoTaskMem(folderPidl);
			}
		}

		[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
		private static extern int SHParseDisplayName(string name, IntPtr bindingContext, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

		[DllImport("shell32.dll")]
		private static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] items, uint flags);

		[StructLayout(LayoutKind.Sequential)]
		private struct FLASHWINFO
		{
			public uint cbSize;
			public IntPtr hwnd;
			public uint dwFlags;
			public uint uCount;
			public uint dwTimeout;
		}

		[DllImport("user32.dll")]
		private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

		private const uint FLASHW_ALL = 3;        // flash the caption and the taskbar button
		private const uint FLASHW_TIMERNOFG = 12; // keep flashing until the window comes to the foreground

		private static void FlashTaskbar(IntPtr handle)
		{
			var info = new FLASHWINFO
			{
				cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO)),
				hwnd = handle,
				dwFlags = FLASHW_ALL | FLASHW_TIMERNOFG,
				uCount = uint.MaxValue,
				dwTimeout = 0,
			};
			FlashWindowEx(ref info);
		}

		internal static void OpenFolder(string path)
		{
			if (!string.IsNullOrWhiteSpace(path) && (Directory.Exists(path) || Directory.CreateDirectory(path).Exists))
				Process.Start($@"{path}");
			else
				Process.Start("explorer.exe");
		}

		internal static void OpenLog()
		{
			var log = Path.Combine("logging", "InventoryKamera.log");
			try { Process.Start(File.Exists(log) ? log : "logging"); }
			catch (Exception ex) { Logger.Warn(ex, "Couldn't open the log"); }
		}

		// White on blue (5.6:1), or Gacha Savior primary CTA; greyed while a scan runs or nothing is ticked.
		internal static void StyleScanButton(Button scan, Control owner)
		{
			var p = Theme.PaletteFor(owner);
			if (p != null && p.IsGachaSavior)
			{
				scan.BackColor = scan.Enabled ? p.Primary : p.ButtonOff;
				scan.ForeColor = scan.Enabled ? p.PrimaryText : p.DisabledText;
				scan.FlatAppearance.BorderSize = scan.Enabled ? 0 : 1;
				scan.FlatAppearance.BorderColor = p.Border;
				scan.FlatAppearance.MouseOverBackColor = p.PrimaryHover;
				scan.FlatAppearance.MouseDownBackColor = p.PrimaryDown;
				return;
			}
			scan.FlatAppearance.BorderSize = 0;
			scan.FlatAppearance.BorderColor = Color.Empty;
			scan.FlatAppearance.MouseOverBackColor = Color.FromArgb(25, 117, 197);
			scan.FlatAppearance.MouseDownBackColor = Color.FromArgb(0, 84, 166);
			scan.BackColor = scan.Enabled ? Color.FromArgb(0, 103, 192) : Color.FromArgb(220, 220, 220);
			scan.ForeColor = scan.Enabled ? Color.White : SystemColors.GrayText;
		}

		// The Optimizer button is on when the last scan has data and none is running. A window checks this when
		// it's shown again, since a scan in another look ended while it was hidden.
		internal static bool CanOpenOptimizer => !ScanSession.IsRunning && ScanSession.Data?.HasData == true;

		// Copies the scan to the clipboard and opens Genshin Optimizer. Only used by the button.
		internal static void OpenOptimizer(GOOD data)
		{
			var t = new Thread(() => Clipboard.SetText(data.ToString()));
			t.SetApartmentState(ApartmentState.STA);
			t.Start();
			t.Join();
			MessageBox.Show("Content copied to your clipboard! Paste the content into the textbox when prompted.", "Data Copied", MessageBoxButtons.OK);
			Process.Start(new ProcessStartInfo("https://frzyc.github.io/genshin-optimizer/#/setting") { UseShellExecute = true });
		}

		// The folder picker both looks use for the export folder. Null when cancelled.
		internal static string PickFolder(string current)
		{
			var d = new Microsoft.WindowsAPICodePack.Dialogs.CommonOpenFileDialog
			{
				InitialDirectory = !Directory.Exists(current) ? Directory.GetCurrentDirectory() : current,
				IsFolderPicker = true
			};
			return d.ShowDialog() == Microsoft.WindowsAPICodePack.Dialogs.CommonFileDialogResult.Ok ? d.FileName : null;
		}
	}
}
