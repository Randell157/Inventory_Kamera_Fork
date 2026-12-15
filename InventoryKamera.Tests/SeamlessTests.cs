using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Drawing;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.9.0 step 7c (mockup "transitions", pick A): looks and zoom changes appear fully drawn, without white boxes.
	// A flash of a tenth of a second can't be seen by a test; these check the window ends up normal afterwards.
	[TestClass]
	public sealed class SeamlessTests
	{
		private static Form Window()
		{
			var form = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false, Size = new Size(300, 200) };
			form.Controls.Add(new CheckBox { Text = "Weapons", Location = new Point(10, 10) });
			form.Controls.Add(new GroupBox { Text = "Artifacts", Location = new Point(10, 40), Size = new Size(200, 80) });
			form.Controls.Add(new Button { Text = "Scan", Location = new Point(10, 130) });
			return form;
		}

		[TestMethod]
		public void AShownLookIsOnScreenAndNotLeftHidden()
		{
			using (var form = Window())
			{
				Seamless.Show(form);
				Assert.IsTrue(form.Visible, "shown");
				Assert.IsFalse(Seamless.IsCloaked(form), "not left hidden from the screen");

				// A look switched away from and back to is the same window shown again.
				form.Hide();
				Seamless.Show(form);
				Assert.IsTrue(form.Visible);
				Assert.IsFalse(Seamless.IsCloaked(form), "shown again");
				Assert.IsFalse(Seamless.IsComposited(form));
			}
		}

		[TestMethod]
		public void TheLooksOwnUpdateIsDoneBeforeItAppears()
		{
			using (var form = Window())
			{
				bool? hiddenWhileUpdating = null, visibleToWinForms = null;
				Seamless.Show(form, () => { hiddenWhileUpdating = Seamless.IsCloaked(form); visibleToWinForms = form.Visible; });
				Assert.AreEqual(true, hiddenWhileUpdating, "still hidden from the screen while the look updates itself");
				Assert.AreEqual(true, visibleToWinForms, "but shown as far as WinForms knows");
				Assert.IsFalse(Seamless.IsCloaked(form), "then revealed");
			}
		}

		[TestMethod]
		public void AZoomChangesOwnUpdateIsInTheSameRepaint()
		{
			using (var form = Window())
			{
				Seamless.Show(form);
				int runs = 0, seen = 0;
				Zoom.Set(form, 150, () => { runs++; seen = Zoom.Current(form); });
				Assert.AreEqual(1, runs);
				Assert.AreEqual(150, seen, "the new zoom is known to it");
				Zoom.Set(form, 150, () => runs++);
				Assert.AreEqual(2, runs, "also when the zoom stays the same (Classic still re-fits its status line)");
				Zoom.Set(form, 100);
			}
		}

		[TestMethod]
		public void AZoomChangeLeavesTheWindowDrawingNormally()
		{
			using (var form = Window())
			{
				Seamless.Show(form);
				foreach (int percent in new[] { 150, 175, 100 })
				{
					Zoom.Set(form, percent);
					Assert.AreEqual(percent, Zoom.Current(form));
					// Composited drawing only for the repaint: left on, drop-downs and text boxes can misbehave.
					Assert.IsFalse(Seamless.IsComposited(form), $"composited drawing ended after {percent} %");
					Assert.IsFalse(Seamless.IsCloaked(form));
					Assert.IsTrue(form.Visible);
				}
			}
		}
	}
}
