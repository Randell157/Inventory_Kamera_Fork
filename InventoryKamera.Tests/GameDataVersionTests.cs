using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;

namespace InventoryKamera.Tests
{
    // 1.9.3: "Update game data" (not forced) came back "already up to date (7.2)" while 7.3 was out. The tables had
    // the 7.3 data, but version.txt was never rewritten: the updater's DatabaseManager never looked up the newest
    // version, because the Updates window checks with its own instance. All offline: the lookup is replaced.
    [TestClass]
    public sealed class GameDataVersionTests
    {
        private MaterialQuantityTests isolation;
        private static string VersionFile => Path.Combine("inventorylists", "version.txt");

        [TestInitialize]
        public void Isolate()
        {
            isolation = new MaterialQuantityTests();   // temp folder; version.txt says 7.1.0
            isolation.IsolateSettingsDataAndLogs();
            File.WriteAllText(VersionFile, "7.2.0");
        }

        [TestCleanup]
        public void Restore()
        {
            DatabaseManager.RemoteVersionLookup = null;
            File.WriteAllText(VersionFile, "7.1.0");
            isolation?.RestoreGlobalsAndRemoveOwnSandbox();
        }

        [TestMethod]
        public void UnforcedUpdateLooksUpAndSavesTheNewestVersion()
        {
            int lookups = 0;
            DatabaseManager.RemoteVersionLookup = () => { lookups++; return new Version(7, 3, 0); };
            var database = new DatabaseManager();   // a fresh instance, like AppStartup.Database: never ran UpdateAvailable

            database.EnsureRemoteVersion(force: false);
            Assert.IsTrue(database.SaveRemoteVersion());

            Assert.AreEqual(1, lookups);
            Assert.AreEqual("7.3.0", File.ReadAllText(VersionFile));
            Assert.AreEqual(new Version(7, 3, 0), new DatabaseManager().LocalVersion);
        }

        [TestMethod]
        public void AKnownVersionIsNotLookedUpAgainUnlessForced()
        {
            int lookups = 0;
            DatabaseManager.RemoteVersionLookup = () => { lookups++; return new Version(7, 3, 0); };
            var database = new DatabaseManager();
            database.UpdateAvailable();
            Assert.AreEqual(1, lookups);

            database.EnsureRemoteVersion(force: false);
            Assert.AreEqual(1, lookups, "already known from UpdateAvailable");
            database.EnsureRemoteVersion(force: true);
            Assert.AreEqual(2, lookups, "forced: always asks again");
        }

        [TestMethod]
        public void AFailedLookupKeepsTheOldVersion()
        {
            DatabaseManager.RemoteVersionLookup = () => throw new InvalidOperationException("offline");
            var database = new DatabaseManager();
            database.EnsureRemoteVersion(force: false);
            Assert.IsFalse(database.SaveRemoteVersion());
            Assert.AreEqual("7.2.0", File.ReadAllText(VersionFile));

            DatabaseManager.RemoteVersionLookup = () => null;   // no version-like commit title
            database.EnsureRemoteVersion(force: false);
            Assert.IsFalse(database.SaveRemoteVersion());
            Assert.AreEqual("7.2.0", File.ReadAllText(VersionFile));
        }

        [TestMethod]
        public void AForcedUpdateStillFailsWhenTheLookupFails()
        {
            // A first download that can't learn the version must fail, not save version 0.0.
            var database = new DatabaseManager();
            DatabaseManager.RemoteVersionLookup = () => throw new InvalidOperationException("offline");
            Assert.ThrowsException<InvalidOperationException>(() => database.EnsureRemoteVersion(force: true));
            DatabaseManager.RemoteVersionLookup = () => null;
            Assert.ThrowsException<InvalidOperationException>(() => database.EnsureRemoteVersion(force: true));
            Assert.AreEqual("7.2.0", File.ReadAllText(VersionFile));
        }

        [TestMethod]
        public void AnOlderVersionIsNotSaved()
        {
            DatabaseManager.RemoteVersionLookup = () => new Version(7, 1, 0);
            var database = new DatabaseManager();
            database.EnsureRemoteVersion(force: false);
            Assert.IsFalse(database.SaveRemoteVersion());
            Assert.AreEqual("7.2.0", File.ReadAllText(VersionFile));
            Assert.AreEqual(new Version(7, 2, 0), database.LocalVersion);
        }

        [TestMethod]
        public void UnchangedTablesWithANewVersionCountAsAnUpdate()
        {
            Assert.IsTrue(AppStartup.AlreadyUpToDate(UpdateStatus.Skipped, new Version(7, 3), new Version(7, 3, 0)), "7.3 is 7.3.0");
            var v72 = new Version(7, 2, 0);
            var v73 = new Version(7, 3, 0);
            Assert.IsFalse(AppStartup.AlreadyUpToDate(UpdateStatus.Skipped, v72, v73), "only the version moved");
            Assert.IsFalse(AppStartup.AlreadyUpToDate(UpdateStatus.Success, v72, v72), "the tables changed");
            Assert.IsTrue(AppStartup.AlreadyUpToDate(UpdateStatus.Skipped, v72, v72), "nothing changed");
        }
    }
}
