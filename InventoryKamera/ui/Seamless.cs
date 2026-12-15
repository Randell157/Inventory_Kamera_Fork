using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InventoryKamera
{
	// 1.9.0 (mockup "transitions", pick A for both): no white boxes when a look is switched or the zoom changes.
	// Each checkbox, box and button is a window of its own and used to paint itself after the window was already on
	// screen, so for a moment their empty white backgrounds showed (most visible in dark mode).
	internal static class Seamless
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		/// <summary>
		/// Shows a window only once it's completely drawn: it's hidden from the screen (DWM "cloak") while it's shown and
		/// painted, then appears in one step. Where cloaking isn't available it's shown as before.
		/// beforeReveal runs once it's shown but still hidden, so what it changes is in the first picture too.
		/// </summary>
		internal static void Show(Form window, Action beforeReveal = null)
		{
			IntPtr handle = window.Handle;   // creates the window if needed; it stays invisible
			bool cloaked = Cloak(handle, true);
			try
			{
				window.Show();
				beforeReveal?.Invoke();
				if (!window.IsDisposed) PaintNow(window);
			}
			finally
			{
				// The handle from before: reading Handle again could throw for a window closed while opening.
				if (cloaked && !window.IsDisposed) Cloak(handle, false);
			}
		}

		/// <summary>
		/// Paints a window and every control in it at once, drawn together into one picture (WS_EX_COMPOSITED, only
		/// for this paint) instead of one control after another. For a window that's on screen, after a zoom.
		/// </summary>
		internal static void Repaint(Control window)
		{
			IntPtr handle = window.Handle;
			int style = GetWindowLong(handle, GWL_EXSTYLE);
			bool added = (style & WS_EX_COMPOSITED) == 0;
			if (added) SetWindowLong(handle, GWL_EXSTYLE, style | WS_EX_COMPOSITED);
			try { PaintNow(window); }
			finally { if (added) SetWindowLong(handle, GWL_EXSTYLE, GetWindowLong(handle, GWL_EXSTYLE) & ~WS_EX_COMPOSITED); }
		}

		// Everything invalidated and painted before returning, children included.
		private static void PaintNow(Control window) =>
			RedrawWindow(window.Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN | RDW_UPDATENOW);

		private static bool Cloak(IntPtr handle, bool on)
		{
			try
			{
				int value = on ? 1 : 0;
				return DwmSetWindowAttribute(handle, DWMWA_CLOAK, ref value, sizeof(int)) == 0;
			}
			catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
			{
				Logger.Debug("Window cloaking isn't available: {0}", ex.Message);
				return false;
			}
		}

		// For tests: whether the window is still hidden from the screen by a cloak.
		internal static bool IsCloaked(Form window)
		{
			int value = 0;
			return DwmGetWindowAttribute(window.Handle, DWMWA_CLOAKED, out value, sizeof(int)) == 0 && value != 0;
		}

		// For tests: whether the window still draws its controls composited.
		internal static bool IsComposited(Control window) => (GetWindowLong(window.Handle, GWL_EXSTYLE) & WS_EX_COMPOSITED) != 0;

		private const int GWL_EXSTYLE = -20;
		private const int WS_EX_COMPOSITED = 0x02000000;
		private const uint RDW_INVALIDATE = 0x0001, RDW_ERASE = 0x0004, RDW_ALLCHILDREN = 0x0080, RDW_UPDATENOW = 0x0100, RDW_FRAME = 0x0400;
		private const int DWMWA_CLOAK = 13, DWMWA_CLOAKED = 14;

		[DllImport("user32.dll")]
		private static extern int GetWindowLong(IntPtr hWnd, int index);

		[DllImport("user32.dll")]
		private static extern int SetWindowLong(IntPtr hWnd, int index, int value);

		[DllImport("user32.dll")]
		private static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr region, uint flags);

		[DllImport("dwmapi.dll")]
		private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

		[DllImport("dwmapi.dll")]
		private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
	}
}
