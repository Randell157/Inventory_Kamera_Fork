using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace InventoryKamera.Tests
{
	// 1.11.0: the Remove folder, Verify files and Repair. Offline: temporary folders, and every answer from GitHub
	// is made up here.
	[TestClass]
	public sealed class AppFilesTests
	{
		private string root;

		[TestInitialize]
		public void MakeTemp() => Directory.CreateDirectory(root = Path.Combine(Path.GetTempPath(), "ik-appfiles-" + Guid.NewGuid().ToString("N")));

		[TestCleanup]
		public void RemoveTemp() { try { Directory.Delete(root, true); } catch { } }

		private string At(string relative) => Path.Combine(root, relative);

		private void Write(string relative, string text)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(At(relative)));
			File.WriteAllText(At(relative), text);
		}

		private void WriteList(params string[] names) =>
			File.WriteAllLines(At(AppFiles.ListName), names.Select(n => SelfUpdate.Sha256Of(At(n)).ToUpperInvariant() + " *" + n.Replace('\\', '/')));

		private void OldInstall()
		{
			foreach (string name in AppFiles.Unused) Write(name, "old " + name);
			Write("InventoryKamera.exe", "app");
			Write(@"tessdata\genshin_fast_09_04_21.traineddata", "in use");
			Write("Inventory.Kamera.v1.10.1.zip", "mine");
			Write(@"GenshinData\export.json", "mine");
		}

		#region The Remove folder

		[TestMethod]
		public void OnlyTheNamedOldFilesMove()
		{
			OldInstall();
			Assert.IsTrue(AppFiles.AnyUnused(root));
			CollectionAssert.AreEqual(AppFiles.Unused, AppFiles.MoveUnused(root));
			foreach (string name in AppFiles.Unused)
			{
				Assert.IsFalse(File.Exists(At(name)), name);
				Assert.AreEqual("old " + name, File.ReadAllText(At(@"Remove\" + name)));
			}
			foreach (string kept in new[] { "InventoryKamera.exe", @"tessdata\genshin_fast_09_04_21.traineddata", "Inventory.Kamera.v1.10.1.zip", @"GenshinData\export.json" })
				Assert.IsTrue(File.Exists(At(kept)), kept);
			Assert.AreEqual(AppFiles.Unused.Sum(n => ("old " + n).Length), AppFiles.RemovedBytes(root));

			Assert.IsFalse(AppFiles.AnyUnused(root));
			Assert.AreEqual(0, AppFiles.MoveUnused(root).Count, "nothing the second time");
		}

		[TestMethod]
		public void AFileInUseStaysForTheNextStart()
		{
			OldInstall();
			using (new FileStream(At("Octokit.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
				Assert.AreEqual(AppFiles.Unused.Length - 1, AppFiles.MoveUnused(root).Count);
			Assert.IsTrue(File.Exists(At("Octokit.dll")));
			CollectionAssert.AreEqual(new[] { "Octokit.dll" }, AppFiles.MoveUnused(root));
			Write("Octokit.dll", "again");   // an old zip unpacked over the app
			CollectionAssert.AreEqual(new[] { "Octokit.dll" }, AppFiles.MoveUnused(root));
			Assert.AreEqual("again", File.ReadAllText(At(@"Remove\Octokit.dll")));
		}

		[TestMethod]
		public void DeletingKeepsWhatTheUserPutThere()
		{
			OldInstall();
			AppFiles.MoveUnused(root);
			Write(@"Remove\mine.txt", "mine");
			Assert.IsTrue(AppFiles.DeleteRemoved(root));
			CollectionAssert.AreEqual(new[] { At(@"Remove\mine.txt") }, Directory.GetFileSystemEntries(At("Remove")), "only the user's own file is left");

			File.Delete(At(@"Remove\mine.txt"));
			Assert.IsTrue(AppFiles.DeleteRemoved(root));
			Assert.IsFalse(Directory.Exists(At("Remove")), "empty: gone too");
			Assert.IsTrue(AppFiles.DeleteRemoved(root), "nothing there");
			Assert.IsTrue(File.Exists(At("Inventory.Kamera.v1.10.1.zip")));
		}

		private static bool SetVisible(Control c) => (bool)typeof(Control).GetMethod("GetState", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(c, new object[] { 2 });

		private static IEnumerable<Control> All(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => new[] { c }.Concat(All(c)));

		[TestMethod]
		public void ThePopupDeletesOnlyWhenAskedAndSaysHowItWent()
		{
			OldInstall();
			AppFiles.MoveUnused(root);
			using (var prompt = new RemovePrompt(root, "1.11.0", 3))
			{
				SimpleLookTests.Bind(prompt);
				Assert.AreSame(prompt.Ok, prompt.AcceptButton, "Enter");
				Assert.AreSame(prompt.Ok, prompt.CancelButton, "Esc");
				Assert.AreSame(prompt.Ok, prompt.ActiveControl, "Space");
				Assert.IsTrue(prompt.Delete.Right < prompt.Open.Left && prompt.Open.Right < prompt.Ok.Left);
				StringAssert.StartsWith(prompt.Body.Text, "Version 1.11.0 no longer uses 3 files (");

				using (new FileStream(At(@"Remove\Octokit.dll"), FileMode.Open, FileAccess.Read, FileShare.None)) prompt.DeleteFiles();
				Assert.AreEqual(RemovePromptText.Failed, prompt.Body.Text);
				Assert.AreEqual("Try again", prompt.Delete.Text);
				Assert.IsTrue(SetVisible(prompt.Delete) && SetVisible(prompt.Open) && !SetVisible(prompt.Heading));

				prompt.DeleteFiles();
				StringAssert.StartsWith(prompt.Body.Text, "✓ Deleted the “Remove” folder (");
				Assert.IsFalse(SetVisible(prompt.Delete) || SetVisible(prompt.Open), "only OK");
				Assert.IsFalse(Directory.Exists(At("Remove")));
			}
			StringAssert.Contains(RemovePromptText.Text("1.11.0", 3, 16_867_609), "(17 MB)");
			StringAssert.Contains(RemovePromptText.Done(16_867_609, false), "was left alone");
		}

		#endregion The Remove folder

		#region Verify files

		[TestMethod]
		public void MissingAndDamagedFilesAreFound()
		{
			OldInstall();
			Write(@"fonts\a.ttf", "font");
			WriteList("InventoryKamera.exe", @"tessdata\genshin_fast_09_04_21.traineddata", @"fonts\a.ttf");
			File.Delete(At(@"fonts\a.ttf"));
			Write("InventoryKamera.exe", "broken");

			var check = AppFiles.Check(root);
			Assert.AreEqual(3, check.Total);
			CollectionAssert.AreEqual(new[] { (false, "InventoryKamera.exe"), (true, @"fonts\a.ttf") }, check.Problems);
			Assert.AreEqual(0, check.Moved.Count, "problems first");
			Assert.IsTrue(AppFiles.AnyUnused(root));

			Write("InventoryKamera.exe", "app");
			Write(@"fonts\a.ttf", "font");
			check = AppFiles.Check(root);
			Assert.AreEqual(0, check.Problems.Count);
			CollectionAssert.AreEqual(AppFiles.Unused, check.Moved);
			Assert.AreEqual("mine", File.ReadAllText(At("Inventory.Kamera.v1.10.1.zip")), "not on the list: not touched");
		}

		[TestMethod]
		public void AMissingOrBrokenListIsAProblemItself()
		{
			CollectionAssert.AreEqual(new[] { (true, AppFiles.ListName) }, AppFiles.Check(root).Problems);
			foreach (string bad in new[] { "", "nonsense", new string('a', 64) + @" *..\..\other.dll", new string('a', 64) + @" *C:\other.dll", new string('a', 64) + " */other.dll" })
			{
				File.WriteAllText(At(AppFiles.ListName), bad);
				CollectionAssert.AreEqual(new[] { (false, AppFiles.ListName) }, AppFiles.Check(root).Problems, bad);
			}
		}

		// The list the build wrote next to the real exe: every shipped file, with the right hash, and none of the old ones.
		[TestMethod]
		public void TheBuildsOwnListMatchesItsFiles()
		{
			string configuration = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).Parent.Name;
			string app = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\..\..\InventoryKamera\bin\x64", configuration));
			if (!File.Exists(Path.Combine(app, AppFiles.ListName))) Assert.Inconclusive("the app wasn't built for x64 here: " + app);
			var files = AppFiles.ParseList(File.ReadAllLines(Path.Combine(app, AppFiles.ListName)));
			Assert.IsNotNull(files);
			foreach (var (hash, name) in files) Assert.AreEqual(SelfUpdate.Sha256Of(Path.Combine(app, name)), hash, name);
			var names = files.Select(f => f.Name).ToList();
			CollectionAssert.AllItemsAreUnique(names);
			CollectionAssert.IsSubsetOf(new[] { "InventoryKamera.exe", "InventoryKamera.exe.config", "LICENSE", "NLog.dll", @"fonts\NunitoSans-Bold.ttf", @"tessdata\genshin_fast_09_04_21.traineddata", @"x64\tesseract50.dll", @"x86\tesseract50.dll" }, names);
			Assert.IsFalse(names.Intersect(AppFiles.Unused, StringComparer.OrdinalIgnoreCase).Any(), "a file can't be both shipped and unused");
			Assert.IsFalse(names.Any(n => n.EndsWith(".pdb") || n.StartsWith("logging") || n.StartsWith("inventorylists") || n.StartsWith("GenshinData")));
		}

		private static UpdateResult Release(string latest = "v1.11.0", bool download = true) => new UpdateResult
		{
			CheckedAt = DateTime.Now, Current = new Version(1, 11, 0, 5), LatestTag = latest, Notes = "• Something new", Published = new DateTime(2027, 1, 1),
			AssetUrl = download ? SelfUpdate.AllowedPrefix + latest + "/a.zip" : null, AssetSize = 11_700_000, AssetDigest = "sha256:" + new string('a', 64),
			DataLocal = new Version(7, 3), DataRemote = new Version(7, 3),
		};

		private static FileCheck Found(int problems, int moved = 0)
		{
			var check = new FileCheck { Total = 36, Moved = AppFiles.Unused.Take(moved).ToList() };
			for (int i = 0; i < problems; i++) check.Problems.Add((i % 2 == 0, i == 1 ? @"tessdata\genshin_fast_09_04_21.traineddata" : $"File{i}.dll"));
			return check;
		}

		private static async Task Window(Func<UpdatesForm, Task> test, Func<UpdateResult> release, FileCheck found, Func<UpdateResult, IProgress<string>, Task> install = null, Action restart = null)
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			UpdateNotice.Reset();
			try
			{
				using (var w = new UpdatesForm(() => Task.FromResult(release()), f => Task.FromResult((true, "")), () => DateTime.Now, install, text => true, restart))
				{
					SimpleLookTests.Bind(w);
					w.CheckFiles = () => Task.FromResult(found);   // no message loop here, so nothing may really wait
					await w.RunCheckAsync();
					await test(w);
				}
			}
			finally { UpdateNotice.Reset(); isolation.RestoreGlobalsAndRemoveOwnSandbox(); }
		}

		[TestMethod]
		public Task AllFineAndOldFilesMoved() => Window(async w =>
		{
			Assert.IsFalse(SetVisible(w.VerifyHeading) || SetVisible(w.VerifyList) || SetVisible(w.VerifyText) || SetVisible(w.Repair), "nothing before a check");
			await w.VerifyAsync();
			Assert.AreEqual("✓ All 36 files are fine.", w.VerifyHeading.Text);
			StringAssert.StartsWith(w.VerifyText.Text, "Moved 3 unused files to the “Remove” folder. You can delete it. Open");
			Assert.IsTrue(SetVisible(w.VerifyText) && !SetVisible(w.VerifyList) && !SetVisible(w.Repair) && SetVisible(w.VerifyLink));
			Assert.IsTrue(w.VerifyLink.Enabled, "can be checked again");
		}, () => Release(), Found(0, moved: 3));

		[TestMethod]
		public async Task RepairInstallsThisVersionAndRestarts()
		{
			int restarts = 0;
			string progress = null;
			UpdatesForm window = null;
			await Window(async w =>
			{
				window = w;
				await w.VerifyAsync();
				Assert.AreEqual("✕ 2 files need repair", w.VerifyHeading.Text);
				Assert.AreEqual(2, w.VerifyList.Lines.Length);
				StringAssert.StartsWith(w.VerifyText.Text, "Repair downloads Inventory Kamera 1.11.0 (11 MB) from GitHub");
				Assert.IsTrue(SetVisible(w.Repair));
				await w.RepairAsync();
				Assert.AreEqual(1, restarts);
				Assert.AreEqual("Downloading 1.11.0… 4 of 11 MB", progress);
				Assert.AreEqual("--repaired 2", UpdatesForm.RestartArguments);
			}, () => Release(), Found(2), (r, p) =>
			{
				Assert.AreEqual("v1.11.0", r.LatestTag);
				Assert.IsFalse(window.Repair.Enabled || window.VerifyLink.Enabled || window.Close_.Enabled || window.CheckNow.Enabled, "while it downloads");
				p.Report("Downloading 1.11.0… 4 of 11 MB");
				progress = window.VerifyText.Text;
				return Task.CompletedTask;
			}, () => restarts++);

			Assert.AreEqual(2, UpdatesForm.RepairedCount(new[] { "app.exe", "--repaired", "2" }));
			foreach (var none in new[] { new[] { "app.exe" }, new[] { "app.exe", "--repaired" }, new[] { "app.exe", "--repaired", "x" }, new[] { "app.exe", "--repaired", "-1" } })
				Assert.AreEqual(0, UpdatesForm.RepairedCount(none));
		}

		[TestMethod]
		public async Task AFailedRepairSaysSoAndCanBeTriedAgain()
		{
			int installs = 0;
			Func<UpdateResult, IProgress<string>, Task> refuse = (r, p) => { installs++; throw new UpdateRefused("The download didn't work."); };
			Func<UpdatesForm, Task> fails = async w =>
			{
				await w.VerifyAsync();
				await w.RepairAsync();
				StringAssert.StartsWith(w.VerifyText.Text, UpdatesForm.RepairFailed);
				StringAssert.EndsWith(w.VerifyText.Text, UpdatesForm.ReleasePageLink);
				Assert.IsTrue(w.Repair.Enabled && SetVisible(w.Repair) && SetVisible(w.VerifyList) && !w.Restarting);
			};
			await Window(fails, () => Release(), Found(2), refuse);
			Assert.AreEqual(1, installs);
			// No internet; a release that isn't this version (older than this build); one without a download.
			await Window(fails, () => new UpdateResult { Current = new Version(1, 11, 0), AppError = "Couldn't reach GitHub." }, Found(2), refuse);
			await Window(fails, () => Release("v1.10.1"), Found(2), refuse);
			await Window(fails, () => Release(download: false), Found(2), refuse);
			Assert.AreEqual(1, installs, "never installs another version");
		}

		[TestMethod]
		public Task ANewerVersionOffersUpdateInsteadOfRepair() => Window(async w =>
		{
			Assert.IsTrue(SetVisible(w.Notes) && SetVisible(w.VerifyLink));
			await w.VerifyAsync();
			Assert.AreEqual("Updating to 1.12.0 also fixes these files.", w.VerifyText.Text);
			Assert.IsTrue(SetVisible(w.UpdateApp) && !SetVisible(w.Repair) && !SetVisible(w.Notes));
			w.RemindApp();
			Assert.IsTrue(SetVisible(w.AppMessage) && !SetVisible(w.VerifyHeading), "the answer to Remind me later, not the old result");
			await w.VerifyAsync();
			Assert.AreEqual("Updating to 1.12.0 also fixes these files.", w.VerifyText.Text, "checked after Remind me later");
			Assert.IsTrue(SetVisible(w.UpdateApp) && !SetVisible(w.Repair));
			NoOverlaps(w.VerifyLink.Parent, "after Remind me later");
		}, () => Release("v1.12.0"), Found(2));

		[TestMethod]
		public async Task ARestartThatFailsSaysTheFilesWereReplaced()
		{
			await Window(async w =>
			{
				await w.VerifyAsync();
				await w.RepairAsync();
				Assert.AreEqual(UpdatesForm.RestartFailed, w.VerifyText.Text);
				Assert.AreEqual("", UpdatesForm.RestartArguments, "a later Update… mustn't say files were repaired");
				Assert.IsTrue(!w.Restarting && !w.Busy);
			}, () => Release(), Found(2), (r, p) => Task.CompletedTask, () => throw new System.ComponentModel.Win32Exception("blocked"));
		}

		[TestMethod]
		public async Task TheWindowStaysOpenWhileItDownloads()
		{
			UpdatesForm window = null;
			bool Cancels(CloseReason reason)
			{
				var closing = new FormClosingEventArgs(reason, false);
				typeof(Form).GetMethod("OnFormClosing", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(window, new object[] { closing });
				return closing.Cancel;
			}
			bool? user = null, restart = null;
			await Window(async w =>
			{
				window = w;
				Assert.IsFalse(Cancels(CloseReason.UserClosing), "not busy");
				await w.VerifyAsync();
				await w.RepairAsync();
			}, () => Release(), Found(1), (r, p) =>
			{
				user = Cancels(CloseReason.UserClosing);
				restart = Cancels(CloseReason.ApplicationExitCall);
				return Task.CompletedTask;
			});
			Assert.AreEqual((true, false), (user, restart), "Alt+F4 waits, the restart doesn't");
		}

		[TestMethod]
		public async Task AfterARepairItChecksAgainBeforeSayingSo()
		{
			await Window(async w =>
			{
				await w.ShowRepairedAsync(2);
				Assert.AreEqual("✓ Repaired 2 files.", w.VerifyHeading.Text);
			}, () => Release(), Found(0));
			await Window(async w =>
			{
				await w.ShowRepairedAsync(2);
				Assert.AreEqual("✕ 1 file needs repair", w.VerifyHeading.Text);
			}, () => Release(), Found(1));
		}

		// Every state of the Updates window's new part and of the popup: inside, no overlaps, all text readable.
		[TestMethod]
		public void EverythingFitsInEveryThemeAndZoom()
		{
			var isolation = new MaterialQuantityTests();
			isolation.IsolateSettingsDataAndLogs();
			UpdateNotice.Reset();
			string shots = Environment.GetEnvironmentVariable("IK_THEME_SHOTS");
			var offline = new UpdateResult { Current = new Version(1, 11, 0), AppError = "Couldn't reach GitHub to check for a new version. Check your internet connection and try again.", DataLocal = new Version(7, 3), DataRemote = new Version(7, 3) };
			try
			{
				AppStartup.PrepareSettings();
				Properties.Settings.Default.Look = (int)Look.Advanced;
				foreach (var theme in new[] { ThemeChoice.Light, ThemeChoice.Dark, ThemeChoice.GachaSaviorLight, ThemeChoice.GachaSaviorDark })
				{
					Theme.Set(theme);
					foreach (int zoom in new[] { 100, 175, 300 })
					{
						foreach (var (state, release, found) in new[]
						{
							("before", Release(), null), ("before-newer", Release("v1.12.0"), null), ("before-offline", offline, null),
							("fine", Release(), Found(0)), ("moved", Release(), Found(0, moved: 3)), ("bad", Release(), Found(2)), ("many", Release(), Found(14)),
							("newer", Release("v1.12.0"), Found(2)), ("newer-moved", Release("v1.12.0"), Found(0, moved: 3)),("offline", offline, Found(2)), ("failed", Release(download: false), Found(2)),
						})
							using (var w = new UpdatesForm(() => Task.FromResult(release), f => Task.FromResult((true, "")), () => DateTime.Now, (r, p) => Task.CompletedTask))
							{
								SimpleLookTests.Bind(w);
								w.ShowResult(release);
								Zoom.Apply(w, zoom);
								if (found != null) { w.CheckFiles = () => Task.FromResult(found); w.VerifyAsync().GetAwaiter().GetResult(); }
								if (state == "failed") w.RepairAsync().GetAwaiter().GetResult();
								string at = $"{state} {theme} {zoom}%";
								var box = w.VerifyLink.Parent;
								NoOverlaps(box, at);
								foreach (var text in new Control[] { w.VerifyText, w.VerifyHeading, w.AppMessage }.Where(SetVisible))
								{
									int needed = TextRenderer.MeasureText(text.Text, text.Font, new Size(text.Width, int.MaxValue), TextFormatFlags.WordBreak).Height;
									Assert.IsTrue(needed <= text.Height, $"{at}: \"{text.Text}\" needs {needed}, has {text.Height}");
								}
								Assert.IsTrue(w.VerifyNote.Left + w.VerifyNote.PreferredWidth <= box.ClientSize.Width, at + ": the note ends inside the box");
								Shot(w, shots, $"verify-{state}-{theme}-{zoom}");
							}

						foreach (string state in new[] { "ask", "failed", "done" })
						{
							OldInstall();
							AppFiles.MoveUnused(root);
							using (var prompt = new RemovePrompt(root, "1.11.0", 3))
							{
								SimpleLookTests.Bind(prompt);
								Zoom.Apply(prompt, zoom);
								if (state == "done") prompt.DeleteFiles();
								if (state == "failed") using (new FileStream(At(@"Remove\Octokit.dll"), FileMode.Open, FileAccess.Read, FileShare.None)) prompt.DeleteFiles();
								string at = $"popup {state} {theme} {zoom}%";
								NoOverlaps(prompt, at);
								NoOverlaps(prompt.Ok.Parent, at);
								Assert.IsTrue(prompt.ClientSize.Width >= 400 * zoom / 100 - 2, at);
								Shot(prompt, shots, $"popup-{state}-{theme}-{zoom}");
							}
						}
					}
				}
			}
			finally
			{
				Properties.Settings.Default.Theme = (int)ThemeChoice.Light;
				Theme.Refresh();
				UpdateNotice.Reset();
				isolation.RestoreGlobalsAndRemoveOwnSandbox();
			}
		}

		private static void NoOverlaps(Control parent, string at)
		{
			var shown = parent.Controls.Cast<Control>().Where(SetVisible).ToList();
			foreach (var c in shown)
			{
				Assert.IsTrue(parent.ClientRectangle.Contains(c.Bounds), $"{at}: {c.GetType().Name} \"{c.Text}\" {c.Bounds} inside {parent.ClientSize}");
				if (c is Button) Assert.IsTrue(TextRenderer.MeasureText(c.Text, c.Font).Width <= c.Width, $"{at}: \"{c.Text}\" fits");
				foreach (var other in shown.TakeWhile(o => o != c))
					Assert.IsFalse(c.Bounds.IntersectsWith(other.Bounds), $"{at}: \"{c.Text}\" {c.Bounds} overlaps \"{other.Text}\" {other.Bounds}");
			}
		}

		private static void Shot(Form window, string folder, string name)
		{
			if (string.IsNullOrEmpty(folder)) return;
			Directory.CreateDirectory(folder);
			using (var picture = new Bitmap(window.Width, window.Height))
			{
				window.DrawToBitmap(picture, new Rectangle(Point.Empty, window.Size));
				picture.Save(Path.Combine(folder, name + ".png"));
			}
		}

		#endregion Verify files
	}
}
