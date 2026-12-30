using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace InventoryKamera
{
	// What the user did that stopped a scan.
	internal enum UserInput { None, Key, Click, Wheel, Move }

	// 1.10.2: which keyboard and mouse events stop a scan. Pure: InputWatcher feeds it what Windows reports, and
	// tests feed it made-up events. Times are Windows' event times in ms, which wrap around every 49 days.
	internal sealed class InputRules
	{
		// After Scan Genshin is clicked, the hand is still leaving the mouse: movement counts only after this.
		internal const int MoveGraceMs = 2000;
		// A clear move is this far in one direction within the window. Less is a nudge, and shaking on the spot cancels out.
		internal const int MovePixels = 60;
		internal const int MoveWindowMs = 1000;

		private const int VK_RETURN = 0x0D;

		private readonly uint start;
		private readonly int doubleClickMs;
		private readonly HashSet<int> held;
		private readonly System.Collections.Generic.Queue<(uint Time, int X, int Y)> moves = new System.Collections.Generic.Queue<(uint, int, int)>();
		private int sumX, sumY;

		/// <summary>heldKeys: the keys down when the scan starts. They repeat while held, so each counts only after it was let go.</summary>
		internal InputRules(uint start, int doubleClickMs, IEnumerable<int> heldKeys)
		{
			this.start = start;
			this.doubleClickMs = doubleClickMs;
			held = new HashSet<int>(heldKeys);
		}

		private int SinceStart(uint time) => unchecked((int)(time - start));

		/// <summary>injected: sent by a program (the scan's own keys), not by a keyboard. Enter has its own hotkey and message.</summary>
		internal UserInput Key(int key, bool down, bool injected)
		{
			if (injected) return UserInput.None;
			if (!down) { held.Remove(key); return UserInput.None; }
			return key == VK_RETURN || held.Contains(key) ? UserInput.None : UserInput.Key;
		}

		/// <summary>A button going down. The second half of a double-click on Scan Genshin doesn't count.</summary>
		internal UserInput Click(bool injected, uint time) =>
			injected || SinceStart(time) < doubleClickMs ? UserInput.None : UserInput.Click;

		internal UserInput Wheel(bool injected) => injected ? UserInput.None : UserInput.Wheel;

		/// <summary>A move by x, y pixels.</summary>
		internal UserInput Move(int x, int y, bool injected, uint time)
		{
			if (injected || SinceStart(time) < MoveGraceMs) return UserInput.None;
			moves.Enqueue((time, x, y));
			sumX += x;
			sumY += y;
			while (unchecked((int)(time - moves.Peek().Time)) >= MoveWindowMs)
			{
				var old = moves.Dequeue();
				sumX -= old.X;
				sumY -= old.Y;
			}
			return (long)sumX * sumX + (long)sumY * sumY >= MovePixels * MovePixels ? UserInput.Move : UserInput.None;
		}

		/// <summary>
		/// How far the mouse moved. Windows reports where the cursor is about to go, so that's measured from where it is.
		/// The scan may have moved the cursor between the report and the look, which would read as a big jump; then the
		/// place it was before the scan's move is the right start. So the shorter of the two counts.
		/// </summary>
		internal static Size Moved(Point to, Point cursor, Point? beforeOwnMove)
		{
			var moved = new Size(to.X - cursor.X, to.Y - cursor.Y);
			if (!(beforeOwnMove is Point before)) return moved;
			var other = new Size(to.X - before.X, to.Y - before.Y);
			long Length(Size s) => (long)s.Width * s.Width + (long)s.Height * s.Height;
			return Length(other) < Length(moved) ? other : moved;
		}
	}

	// 1.10.2: watches the keyboard and mouse while a scan runs, and says once when the user touched them. Windows
	// calls its low-level hooks on the thread that set them, before the input goes on, so they get a thread of their
	// own that does nothing else. Nothing is blocked, changed or logged: every event goes on to the game.
	//
	// The scan's keys, clicks and scrolls (SendInput) come with Windows' "injected" flag. Its cursor moves
	// (SetCursorPos) don't come at all (checked on Windows 11, 2026-12-26); if a Windows version reports them, they
	// carry the flag too.
	internal sealed class InputWatcher : IDisposable
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		private readonly uint start;
		private readonly Action<UserInput> touched;
		private readonly ManualResetEventSlim ready = new ManualResetEventSlim();
		private readonly HookProc keyProc, mouseProc;   // kept here, or the garbage collector frees them while Windows calls them
		private InputRules rules;
		private uint threadId;
		private bool told;
		private volatile bool watching;
		internal Thread Thread { get; private set; }

		/// <summary>touched is called once at most, on a thread-pool thread.</summary>
		private InputWatcher(uint start, Action<UserInput> touched)
		{
			this.start = start;
			this.touched = touched;
			keyProc = KeyEvent;
			mouseProc = MouseEvent;
		}

		/// <summary>Starts watching a scan started at that time (Environment.TickCount). Null when Windows refuses the hooks; the scan runs without them, and Enter still stops it.</summary>
		internal static InputWatcher Start(uint start, Action<UserInput> touched)
		{
			var watcher = new InputWatcher(start, touched);
			var thread = new Thread(watcher.Run) { IsBackground = true, Name = "Input watcher", Priority = ThreadPriority.Highest };
			watcher.Thread = thread;
			thread.Start();
			watcher.ready.Wait();
			if (watcher.watching) return watcher;
			Logger.Warn("Couldn't watch the keyboard and mouse; only Enter stops this scan");
			return null;
		}

		private void Run()
		{
			IntPtr keys = IntPtr.Zero, mouse = IntPtr.Zero;
			try
			{
				UsePhysicalPixels();
				threadId = GetCurrentThreadId();
				PeekMessage(out _, IntPtr.Zero, 0, 0, 0);   // makes the thread's message queue, so Dispose can post to it
				var module = GetModuleHandle(null);
				keys = SetWindowsHookEx(WH_KEYBOARD_LL, keyProc, module, 0);
				if (keys != IntPtr.Zero) mouse = SetWindowsHookEx(WH_MOUSE_LL, mouseProc, module, 0);
				if (keys == IntPtr.Zero || mouse == IntPtr.Zero)
				{
					Logger.Warn("SetWindowsHookEx failed: error {0}", Marshal.GetLastWin32Error());
					return;
				}
				// After the hooks are set: no key can go down unseen in between.
				rules = new InputRules(start, GetDoubleClickTime(), HeldKeys());
				ownMove = null;
				watching = true;
				ready.Set();
				while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
			}
			catch (Exception ex) { Logger.Warn(ex, "The input watcher failed"); }
			finally
			{
				watching = false;
				if (keys != IntPtr.Zero) UnhookWindowsHookEx(keys);
				if (mouse != IntPtr.Zero) UnhookWindowsHookEx(mouse);
				ready.Set();
			}
		}

		/// <summary>Stops watching. Doesn't wait for the hooks to be gone (a moment later); nothing is reported after this.</summary>
		public void Dispose()
		{
			if (!watching) return;   // ended already: Windows may have given its thread number to another thread
			watching = false;
			PostThreadMessage(threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
		}

		private static IEnumerable<int> HeldKeys()
		{
			for (int key = 1; key < 255; key++)
				if ((GetAsyncKeyState(key) & 0x8000) != 0) yield return key;
		}

		private IntPtr KeyEvent(int code, IntPtr message, IntPtr data)
		{
			if (code >= 0 && watching && !told)
			{
				var e = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(data);
				Tell(rules.Key((int)e.vkCode, (e.flags & LLKHF_UP) == 0, (e.flags & LLKHF_INJECTED) != 0));
			}
			return CallNextHookEx(IntPtr.Zero, code, message, data);
		}

		private IntPtr MouseEvent(int code, IntPtr message, IntPtr data)
		{
			if (code >= 0 && watching && !told)
			{
				var e = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(data);
				bool injected = (e.flags & LLMHF_INJECTED) != 0;
				switch ((int)message)
				{
					case WM_MOUSEMOVE:
						if (GetCursorPos(out var cursor))
						{
							var moved = InputRules.Moved(new Point(e.pt.X, e.pt.Y), new Point(cursor.X, cursor.Y), RecentOwnMove());
							Tell(rules.Move(moved.Width, moved.Height, injected, e.time));
						}
						break;
					case WM_LBUTTONDOWN: case WM_RBUTTONDOWN: case WM_MBUTTONDOWN: case WM_XBUTTONDOWN:
						Tell(rules.Click(injected, e.time));
						break;
					case WM_MOUSEWHEEL: case WM_MOUSEHWHEEL:
						Tell(rules.Wheel(injected));
						break;
				}
			}
			return CallNextHookEx(IntPtr.Zero, code, message, data);
		}

		// Off this thread: Windows drops a hook that takes too long to answer.
		private void Tell(UserInput input)
		{
			if (input == UserInput.None) return;
			told = true;
			ThreadPool.QueueUserWorkItem(_ => { if (watching) touched(input); });
		}

		#region The scan's own cursor moves

		private const int OwnMoveMs = 250;   // long enough for a report made just before the move to arrive

		private sealed class OwnMove { internal Point From; internal int Time; }
		private static volatile OwnMove ownMove;

		/// <summary>Called right before the scan moves the cursor (see InputRules.Moved).</summary>
		internal static void BeforeOwnMove()
		{
			var was = UsePhysicalPixels();
			try { if (GetCursorPos(out var at)) ownMove = new OwnMove { From = new Point(at.X, at.Y), Time = Environment.TickCount }; }
			finally { RestorePixels(was); }
		}

		private static Point? RecentOwnMove()
		{
			var own = ownMove;
			return own != null && unchecked(Environment.TickCount - own.Time) < OwnMoveMs ? own.From : (Point?)null;
		}

		// The hook reports real pixels. GetCursorPos gives the thread's own, which differ on a second screen with
		// another scale, so the thread asks for real ones too. Windows 10 1607 and later; before that they stay as they are.
		private static IntPtr UsePhysicalPixels()
		{
			try { return SetThreadDpiAwarenessContext(new IntPtr(-3)); }   // per-monitor aware
			catch (EntryPointNotFoundException) { return IntPtr.Zero; }
		}

		private static void RestorePixels(IntPtr was)
		{
			if (was != IntPtr.Zero) SetThreadDpiAwarenessContext(was);
		}

		#endregion

		#region Windows

		private const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
		private const uint LLKHF_INJECTED = 0x10, LLKHF_UP = 0x80, LLMHF_INJECTED = 0x1;
		private const int WM_QUIT = 0x12, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207,
			WM_MOUSEWHEEL = 0x20A, WM_XBUTTONDOWN = 0x20B, WM_MOUSEHWHEEL = 0x20E;

		private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

		[StructLayout(LayoutKind.Sequential)]
		private struct POINT { public int X, Y; }

		[StructLayout(LayoutKind.Sequential)]
		private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

		[StructLayout(LayoutKind.Sequential)]
		private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

		[StructLayout(LayoutKind.Sequential)]
		private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

		[DllImport("user32.dll", SetLastError = true)]
		private static extern IntPtr SetWindowsHookEx(int hook, HookProc proc, IntPtr module, uint thread);

		[DllImport("user32.dll")]
		private static extern bool UnhookWindowsHookEx(IntPtr hook);

		[DllImport("user32.dll")]
		private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

		[DllImport("user32.dll")]
		private static extern int GetMessage(out MSG message, IntPtr window, uint first, uint last);

		[DllImport("user32.dll")]
		private static extern bool PeekMessage(out MSG message, IntPtr window, uint first, uint last, uint remove);

		[DllImport("user32.dll")]
		private static extern bool PostThreadMessage(uint thread, uint message, IntPtr wParam, IntPtr lParam);

		[DllImport("user32.dll")]
		private static extern bool GetCursorPos(out POINT point);

		[DllImport("user32.dll")]
		private static extern short GetAsyncKeyState(int key);

		[DllImport("user32.dll")]
		private static extern int GetDoubleClickTime();

		[DllImport("user32.dll")]
		private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

		[DllImport("kernel32.dll")]
		private static extern uint GetCurrentThreadId();

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
		private static extern IntPtr GetModuleHandle(string name);

		#endregion
	}
}
