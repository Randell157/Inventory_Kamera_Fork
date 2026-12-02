using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.8.0 step 1c: the empty Traveler box shows the name last read from the game as grey hint text
	// (mockup "traveler-hint", pick A). Offline; windows are created but never shown.
	[TestClass]
	public sealed class TravelerHintTests
	{
		[TestMethod]
		public void HintWording()
		{
			Assert.AreEqual("Read from the game", TravelerHint.Text(null));
			Assert.AreEqual("Read from the game", TravelerHint.Text("  "));
			Assert.AreEqual("Aether (from the game)", TravelerHint.Text("aether"));
			Assert.AreEqual("Lumine (from the game)", TravelerHint.Text(" Lumine "));
			Assert.AreEqual("X (from the game)", TravelerHint.Text("x"));
		}

		private const int EM_GETCUEBANNER = 0x1502;

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, StringBuilder lParam);

		// The hint as the box carries it: its accessible description always, and the Windows hint text too
		// where this process has the version 6 common controls (the app does; the test host may not).
		private static string CueBanner(TextBox box)
		{
			var text = new StringBuilder(256);
			bool banner = SendMessage(box.Handle, EM_GETCUEBANNER, (IntPtr)text.Capacity, text) != IntPtr.Zero;
			if (banner) Assert.AreEqual(box.AccessibleDescription, text.ToString(), box.Name + ": hint text and description agree");
			return box.AccessibleDescription;
		}

		[TestMethod]
		public void EveryLookShowsTheLastNameReadAndTheSettingStaysEmpty()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			try
			{
				AppStartup.PrepareSettings();
				var settings = Properties.Settings.Default;
				settings.TravelerName = "";
				settings.LastTravelerName = "";

				using (var simple = new SimpleForm())
				using (var advanced = new AdvancedForm())
				using (var classic = new MainForm())
				{
					var classicBox = (TextBox)typeof(MainForm).GetField("travelerNameTextBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(classic);
					var boxes = new[] { ("Simple", simple.TravelerName), ("Advanced", advanced.TravelerName), ("Classic", classicBox) };
					foreach (var form in new Form[] { simple, advanced, classic }) SimpleLookTests.Bind(form);

					foreach (var (look, box) in boxes)
						Assert.AreEqual("Read from the game", CueBanner(box), look + ": before any scan");

					var scan = new System.Threading.Thread(() => TravelerHint.Remember("paimonfan"));   // a scan reads it on its own thread
					scan.Start();
					scan.Join();
					Assert.AreEqual("paimonfan", settings.LastTravelerName, "kept for after a restart");
					Assert.AreEqual("", settings.TravelerName, "the Traveler setting stays empty, so the next scan reads it again");

					simple.ScanStopped(false);
					advanced.ScanStopped(false);
					classic.BecameShown();
					Application.DoEvents();   // the scan-ended updates are posted to the window
					foreach (var (look, box) in boxes)
						Assert.AreEqual("Paimonfan (from the game)", CueBanner(box), look + ": after a scan");

					Zoom.Set(advanced, 175);   // a zoom can recreate the box; the hint must survive it
					Assert.AreEqual("Paimonfan (from the game)", CueBanner(advanced.TravelerName), "Advanced at 175 %");
					Zoom.Set(advanced, 100);

					TravelerHint.Remember("  ");
					Assert.AreEqual("paimonfan", settings.LastTravelerName, "a failed read keeps the last name");
				}
			}
			finally
			{
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
				UserInterface.Init(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
			}
		}
	}
}
