using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Reflection;
using WindowsInput.Native;

namespace InventoryKamera.Tests
{
	// 1.9.0 step 7: the scan sends input only while Genshin is the window in front. No real input is sent here:
	// every guard below has a fake foreground window, and the ones wired to the live input never see the game in front.
	[TestClass]
	public sealed class ForegroundGuardTests
	{
		private static readonly IntPtr Game = new IntPtr(0x1234);
		private static readonly IntPtr Other = new IntPtr(0x9999);
		private static bool IsGame(IntPtr window) => window == Game;

		private sealed class Recorder : IRawInput
		{
			internal readonly List<string> Sent = new List<string>();
			public void Key(VirtualKeyCode key) => Sent.Add("key " + key);
			public void LeftClick() => Sent.Add("left");
			public void RightClick() => Sent.Add("right");
			public void VerticalScroll(int ticks) => Sent.Add("v" + ticks);
			public void HorizontalScroll(int ticks) => Sent.Add("h" + ticks);
		}

		private sealed class Stopped : Exception { }

		// A stop records itself in the static ForegroundGuard.LastStop; don't leave it for the next test.
		[TestCleanup]
		public void ClearLastStop() => ForegroundGuard.LastStop = null;

		private static void SendAll(GuardedInput input)
		{
			input.Keyboard.KeyPress(VirtualKeyCode.ESCAPE);
			input.Mouse.LeftButtonClick();
			input.Mouse.RightButtonClick();
			input.Mouse.VerticalScroll(-1);
			input.Mouse.HorizontalScroll(1);
		}

		[TestMethod]
		public void GameInFrontLetsEveryInputThrough()
		{
			int stops = 0, sleeps = 0;
			var guard = new ForegroundGuard(() => Game, IsGame, 500, _ => sleeps++, () => stops++);
			var raw = new Recorder();
			SendAll(new GuardedInput(() => guard, raw));

			CollectionAssert.AreEqual(new[] { "key ESCAPE", "left", "right", "v-1", "h1" }, raw.Sent);
			Assert.AreEqual(0, stops);
			Assert.AreEqual(0, sleeps, "no wait when the game is already in front");
			Assert.IsNull(guard.StoppedAt);
		}

		[TestMethod]
		public void AnotherWindowInFrontStopsBeforeTheInputAndSendsNothingMore()
		{
			int stops = 0, slept = 0;
			var guard = new ForegroundGuard(() => Other, IsGame, ForegroundGuard.GraceMs, ms => slept += ms, () => stops++);
			var raw = new Recorder();
			try { SendAll(new GuardedInput(() => guard, raw)); }
			finally { ForegroundGuard.LastStop = null; }

			Assert.AreEqual(0, raw.Sent.Count, "nothing is sent to the other window, even after the stop (it may unwind slowly)");
			Assert.AreEqual(1, stops, "stopped once");
			Assert.AreEqual("press Escape", guard.StoppedAt);
			Assert.AreEqual(ForegroundGuard.GraceMs, slept, "waited the whole grace time first");
		}

		[TestMethod]
		public void TheStopEndsTheScanBeforeTheInput()
		{
			// Live, stop aborts the scan thread; here it throws, and the click after it must not have been sent.
			var guard = new ForegroundGuard(() => Other, IsGame, 100, _ => { }, () => throw new Stopped());
			var raw = new Recorder();
			var input = new GuardedInput(() => guard, raw);
			Assert.ThrowsException<Stopped>(() => input.Mouse.LeftButtonClick());
			Assert.AreEqual(0, raw.Sent.Count);
			Assert.AreEqual("click", guard.StoppedAt);
		}

		[TestMethod]
		public void GameBackInFrontWithinTheGraceTimeGoesOn()
		{
			int checks = 0, stops = 0;
			// Not in front for the first three checks (0, 50, 100 ms), back at 150 ms.
			var guard = new ForegroundGuard(() => ++checks <= 3 ? Other : Game, IsGame, ForegroundGuard.GraceMs, _ => { }, () => stops++);
			var raw = new Recorder();
			new GuardedInput(() => guard, raw).Mouse.VerticalScroll(-1);

			CollectionAssert.AreEqual(new[] { "v-1" }, raw.Sent);
			Assert.AreEqual(0, stops);
			Assert.IsNull(guard.StoppedAt);
		}

		[TestMethod]
		public void WaitForFrontChecksForTheWholeGraceTimeOnly()
		{
			var sleeps = new List<int>();
			Assert.IsFalse(ForegroundGuard.WaitForFront(() => false, 500, 50, sleeps.Add));
			Assert.AreEqual(10, sleeps.Count);
			Assert.IsTrue(sleeps.TrueForAll(ms => ms == 50));

			sleeps.Clear();
			Assert.IsTrue(ForegroundGuard.WaitForFront(() => true, 500, 50, sleeps.Add));
			Assert.AreEqual(0, sleeps.Count);

			int n = 0;
			Assert.IsTrue(ForegroundGuard.WaitForFront(() => ++n == 10, 500, 50, _ => { }), "the last check, at 500 ms, still counts");
		}

		[TestMethod]
		public void OffGuardLetsEverythingThrough()
		{
			var raw = new Recorder();
			SendAll(new GuardedInput(() => ForegroundGuard.Off, raw));
			Assert.AreEqual(5, raw.Sent.Count);
			Assert.IsNull(ForegroundGuard.Off.StoppedAt);
		}

		[TestMethod]
		public void NavigationsInputAndCursorGoThroughTheGuard()
		{
			// The scan's only ways to send input: Navigation.sim and Navigation.SetCursor (the raw call is private).
			Assert.AreEqual(typeof(GuardedInput), typeof(Navigation).GetField("sim", BindingFlags.Static | BindingFlags.NonPublic).FieldType);
			var setCursorPos = typeof(Navigation).GetMethod("SetCursorPos", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			Assert.IsNotNull(setCursorPos);
			Assert.IsFalse(setCursorPos.IsPublic, "a public SetCursorPos would let code move the cursor past the guard");

			var before = Navigation.Guard;
			try
			{
				// Never in front, and the stop throws: the live input below is never reached.
				Navigation.Guard = new ForegroundGuard(() => Other, IsGame, 0, _ => { }, () => throw new Stopped());
				Assert.ThrowsException<Stopped>(() => Navigation.SetCursor(1, 1));
				Assert.AreEqual("move the cursor", Navigation.Guard.StoppedAt);

				Navigation.Guard = new ForegroundGuard(() => Other, IsGame, 0, _ => { }, () => throw new Stopped());
				Assert.ThrowsException<Stopped>(() => Navigation.sim.Keyboard.KeyPress(VirtualKeyCode.VK_B));
				Assert.AreEqual("press B", Navigation.Guard.StoppedAt);

				Navigation.Guard = new ForegroundGuard(() => Other, IsGame, 0, _ => { }, () => throw new Stopped());
				Assert.ThrowsException<Stopped>(() => Navigation.Click(1, 1));
				Assert.AreEqual("move the cursor", Navigation.Guard.StoppedAt, "a click moves the cursor first, and that is already checked");

				Navigation.Reset();
				Assert.AreSame(ForegroundGuard.Off, Navigation.Guard, "between scans the guard is off");
			}
			finally
			{
				Navigation.Guard = before;
				ForegroundGuard.LastStop = null;
			}
		}

		[TestMethod]
		public void TheStopIsKeptWhereTheEnterKeysResetCantClearIt()
		{
			try
			{
				ForegroundGuard.LastStop = null;
				var guard = new ForegroundGuard(() => Other, IsGame, 0, _ => { }, () => { });
				guard.Allow("scroll");
				Assert.AreEqual("scroll", ForegroundGuard.LastStop);
				Navigation.Reset();
				Assert.AreEqual("scroll", ForegroundGuard.LastStop, "ScanSession reads it after Enter's Reset may have run");
			}
			finally
			{
				ForegroundGuard.LastStop = null;
			}
		}

		[TestMethod]
		public void AnyWindowTheGameCountsAsItsOwnKeepsTheScanGoing()
		{
			// Live, every window of Genshin's process counts (a window of its own, or its window recreated).
			var gameWindows = new[] { Game, new IntPtr(0x5678) };
			int i = 0, stops = 0;
			var guard = new ForegroundGuard(() => gameWindows[i++ % 2], w => Array.IndexOf(gameWindows, w) >= 0, 0, _ => { }, () => stops++);
			var raw = new Recorder();
			SendAll(new GuardedInput(() => guard, raw));
			Assert.AreEqual(5, raw.Sent.Count);
			Assert.AreEqual(0, stops);
		}

		[TestMethod]
		public void TheEnterStopSaysItWasEnterAndNothingWasSaved()
		{
			// Step 7b: the Enter key's stop gets a popup too, with its own text.
			StringAssert.Contains(ScanSession.EnterStoppedMessage, "with Enter");
			StringAssert.Contains(ScanSession.EnterStoppedMessage, "Nothing was saved");
			Assert.AreEqual("Scan stopped", ScanSession.EnterStoppedStatus);
			Assert.AreNotEqual(ForegroundGuard.StoppedStatus, ScanSession.EnterStoppedStatus, "the two stops read differently");
		}

		[TestMethod]
		public void EnterStopsOnlyWhileTheScanSendsInput()
		{
			Assert.IsTrue(ScanSession.EnterStops(guardStopped: false, scanEnding: false, stopRequested: false), "a normal scan");
			Assert.IsFalse(ScanSession.EnterStops(guardStopped: true, scanEnding: false, stopRequested: false), "already stopping: the guard's popup says why");
			Assert.IsFalse(ScanSession.EnterStops(guardStopped: false, scanEnding: true, stopRequested: false), "saving or reporting an error: files may already be written");
			Assert.IsFalse(ScanSession.EnterStops(guardStopped: false, scanEnding: false, stopRequested: true), "a second press while the first stop is under way");
			Assert.IsFalse(ScanSession.EnterStops(guardStopped: true, scanEnding: true, stopRequested: true));
		}

		[TestMethod]
		public void TheMessageSaysWhyAndWhere()
		{
			string text = ForegroundGuard.Message("the weapon scan", "press Escape");
			StringAssert.Contains(text, "during the weapon scan");
			StringAssert.Contains(text, "before it could press Escape");
			StringAssert.Contains(text, "Genshin wasn't the window in front");
			StringAssert.Contains(text, "Nothing was saved");
			Assert.AreEqual("Escape", GuardedInput.KeyName(VirtualKeyCode.ESCAPE));
			Assert.AreEqual("1", GuardedInput.KeyName(VirtualKeyCode.VK_1));
		}
	}
}
