using System;
using System.Runtime.InteropServices;
using System.Threading;
using WindowsInput;
using WindowsInput.Native;

namespace InventoryKamera
{
	// 1.9.0: a scan sends input only while Genshin is the window in front. Before each click, cursor move,
	// scroll and key press it checks; if another window is in front it re-checks for a short while (nothing is
	// sent meanwhile), then stops the scan the way the Enter key does and sends nothing more.
	internal sealed class ForegroundGuard
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		internal const int GraceMs = 500;
		internal const int PollMs = 50;

		internal const string StoppedStatus = "Stopped: Genshin isn't the window in front";

		private readonly Func<IntPtr> foreground;
		private readonly Func<IntPtr, bool> isGame;
		private readonly bool armed;
		private readonly int graceMs;
		private readonly Action<int> sleep;
		private readonly Action stop;
		private volatile string stoppedAt;

		// isGame = null: not armed (no scan running), everything is let through.
		internal ForegroundGuard(Func<IntPtr> foreground, Func<IntPtr, bool> isGame, int graceMs, Action<int> sleep, Action stop)
		{
			this.foreground = foreground;
			this.isGame = isGame;
			armed = isGame != null;
			this.graceMs = graceMs;
			this.sleep = sleep;
			this.stop = stop;
		}

		internal static readonly ForegroundGuard Off = new ForegroundGuard(() => IntPtr.Zero, null, 0, _ => { }, () => { });

		/// <summary>
		/// The live guard for a scan, made on the scan thread (Navigation.Initialize). Any window of the game's process
		/// counts as the game (Genshin may bring up a window of its own, or recreate its window); the scan thread is the
		/// one aborted on a stop, whichever thread notices it.
		/// </summary>
		internal static ForegroundGuard For(IntPtr game)
		{
			GetWindowThreadProcessId(game, out uint gamePid);
			var scanThread = Thread.CurrentThread;
			LastStop = null;
			return new ForegroundGuard(GetForegroundWindow,
				window => window == game || (gamePid != 0 && window != IntPtr.Zero && GetWindowThreadProcessId(window, out uint pid) != 0 && pid == gamePid),
				GraceMs, Thread.Sleep, () => scanThread.Abort());
		}

		// The last scan's stop by this check ("press Escape"), or null. Kept apart from Navigation.Guard, which the
		// Enter key's Navigation.Reset can clear before the scan thread reports the stop. Cleared when a scan starts.
		internal static volatile string LastStop;

		// What the scan was about to do when it stopped ("press Escape"), or null while it hasn't.
		internal string StoppedAt => stoppedAt;

		// Which part of the scan is running, for the stop message ("weapons"). Set by the scan.
		internal static volatile string Section = "the first steps of the scan";

		/// <summary>
		/// True when the input may be sent. False once the game wasn't in front for the whole grace time: the scan
		/// is stopped then, and every later call is false too, so nothing more is sent even while the stop unwinds.
		/// Callers skip their input on false; the abort normally ends the scan at once.
		/// </summary>
		internal bool Allow(string what)
		{
			if (!armed) return true;
			if (stoppedAt != null) return false;
			if (WaitForFront(() => isGame(foreground()), graceMs, PollMs, sleep)) return true;

			stoppedAt = what;
			LastStop = what;
			Logger.Warn("Scan stopped during {0}, before it could {1}: Genshin isn't the window in front (foreground window 0x{2:X})",
				Section, what, foreground().ToInt64());
			stop();
			return false;
		}

		// Checks now, then every pollMs until graceMs have passed. Pure: the clock is the sleeps it makes.
		internal static bool WaitForFront(Func<bool> inFront, int graceMs, int pollMs, Action<int> sleep)
		{
			if (inFront()) return true;
			for (int waited = 0; waited < graceMs; waited += pollMs)
			{
				sleep(pollMs);
				if (inFront()) return true;
			}
			return false;
		}

		[DllImport("user32.dll")]
		private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

		// The error log line and popup text for a scan this guard stopped.
		internal static string Message(string section, string what) =>
			$"The scan stopped during {section}, before it could {what}, because Genshin wasn't the window in front. " +
			"Nothing was saved. Keep Genshin in front until the scan finishes (don't Alt-Tab or click other windows), then scan again.";

		[DllImport("user32.dll")]
		private static extern IntPtr GetForegroundWindow();
	}

	// The keys, clicks and scrolls a scan can send. Kept this small on purpose: anything the scan sends goes
	// through GuardedInput, which checks ForegroundGuard first.
	internal interface IRawInput
	{
		void Key(VirtualKeyCode key);
		void LeftClick();
		void RightClick();
		void VerticalScroll(int ticks);
		void HorizontalScroll(int ticks);
	}

	internal sealed class LiveInput : IRawInput
	{
		private readonly InputSimulator sim = new InputSimulator();
		public void Key(VirtualKeyCode key) => sim.Keyboard.KeyPress(key);
		public void LeftClick() => sim.Mouse.LeftButtonClick();
		public void RightClick() => sim.Mouse.RightButtonClick();
		public void VerticalScroll(int ticks) => sim.Mouse.VerticalScroll(ticks);
		public void HorizontalScroll(int ticks) => sim.Mouse.HorizontalScroll(ticks);
	}

	// Navigation.sim. Same shape as InputSimulator's calls the scan uses (sim.Keyboard.KeyPress,
	// sim.Mouse.LeftButtonClick, …), each checked by the guard first.
	internal sealed class GuardedInput
	{
		internal GuardedInput(Func<ForegroundGuard> guard, IRawInput raw)
		{
			Keyboard = new KeyboardPart(guard, raw);
			Mouse = new MousePart(guard, raw);
		}

		internal KeyboardPart Keyboard { get; }
		internal MousePart Mouse { get; }

		internal sealed class KeyboardPart
		{
			private readonly Func<ForegroundGuard> guard;
			private readonly IRawInput raw;
			internal KeyboardPart(Func<ForegroundGuard> guard, IRawInput raw) { this.guard = guard; this.raw = raw; }

			internal void KeyPress(VirtualKeyCode key)
			{
				if (guard().Allow("press " + KeyName(key))) raw.Key(key);
			}
		}

		internal sealed class MousePart
		{
			private readonly Func<ForegroundGuard> guard;
			private readonly IRawInput raw;
			internal MousePart(Func<ForegroundGuard> guard, IRawInput raw) { this.guard = guard; this.raw = raw; }

			internal void LeftButtonClick() { if (guard().Allow("click")) raw.LeftClick(); }
			internal void RightButtonClick() { if (guard().Allow("click")) raw.RightClick(); }
			internal void VerticalScroll(int ticks) { if (guard().Allow("scroll")) raw.VerticalScroll(ticks); }
			internal void HorizontalScroll(int ticks) { if (guard().Allow("scroll")) raw.HorizontalScroll(ticks); }
		}

		internal static string KeyName(VirtualKeyCode key)
		{
			switch (key)
			{
				case VirtualKeyCode.ESCAPE: return "Escape";
				case VirtualKeyCode.RETURN: return "Enter";
				default:
					var name = key.ToString();
					return name.StartsWith("VK_") ? name.Substring(3) : name;
			}
		}
	}
}
