using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace InventoryKamera
{
	// What Verify files found.
	internal sealed class FileCheck
	{
		internal int Total;   // files on the list
		internal readonly List<(bool Missing, string Name)> Problems = new List<(bool, string)>();   // not missing: damaged
		internal List<string> Moved = new List<string>();   // files no longer used, moved to the Remove folder
	}

	// 1.11.0: the app's own files (mockup "verify-files", approved 2026-12-31).
	// - Files an older version left behind (the updater only adds and replaces) go to the "Remove" folder next to
	//   the app. Only the names in Unused are ever moved or deleted; anything else in the folder is the user's.
	// - Check compares the app's files with the SHA-256 list the build writes next to the exe (files.sha256).
	//   Settings, lookup tables, logs and exports aren't on the list.
	internal static class AppFiles
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		internal const string RemoveFolder = "Remove";
		internal const string ListName = "files.sha256";

		// Shipped up to 1.10.1 and no longer used. Never add a name this version still ships.
		internal static readonly string[] Unused =
		{
			"Octokit.dll",
			"System.Diagnostics.DiagnosticSource.dll",
			@"tessdata\genshin_best_eng.traineddata",
		};

		internal static bool AnyUnused(string appDir) => Unused.Any(name => File.Exists(Path.Combine(appDir, name)));

		// Returns the names moved. A file that can't be moved (in use) stays for the next start.
		internal static List<string> MoveUnused(string appDir)
		{
			var moved = new List<string>();
			foreach (string name in Unused)
			{
				string from = Path.Combine(appDir, name), to = Path.Combine(appDir, RemoveFolder, name);
				if (!File.Exists(from)) continue;
				try
				{
					Directory.CreateDirectory(Path.GetDirectoryName(to));
					if (File.Exists(to)) File.Delete(to);   // the same file, moved before
					File.Move(from, to);
					moved.Add(name);
				}
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Logger.Warn(ex, "Couldn't move {0} to the Remove folder yet", name); }
			}
			if (moved.Count > 0) Logger.Info("Moved files this version doesn't use to the Remove folder: {0}", string.Join(", ", moved));
			return moved;
		}

		internal static long RemovedBytes(string appDir) =>
			Unused.Select(name => new FileInfo(Path.Combine(appDir, RemoveFolder, name))).Where(f => f.Exists).Sum(f => f.Length);

		// Deletes what MoveUnused put there, then the folders if nothing else is in them. False: a file is still there.
		internal static bool DeleteRemoved(string appDir)
		{
			string folder = Path.Combine(appDir, RemoveFolder);
			bool all = true;
			foreach (string name in Unused)
			{
				string file = Path.Combine(folder, name);
				try { if (File.Exists(file)) File.Delete(file); }
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
				{
					Logger.Warn(ex, "Couldn't delete {0} from the Remove folder", name);
					all = false;
				}
			}
			foreach (string dir in Unused.Select(name => Path.GetDirectoryName(Path.Combine(folder, name))).Distinct().OrderByDescending(d => d.Length))
				try { if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
				catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Logger.Warn(ex, "Couldn't delete the folder {0}", dir); }   // open in Explorer: empty, so harmless
			if (all) Logger.Info("Deleted the unused files from the Remove folder");
			return all;
		}

		// "<sha256> *<path>" per line, as sha256sum writes it. Null when a line is anything else.
		internal static List<(string Hash, string Name)> ParseList(IEnumerable<string> lines)
		{
			var files = new List<(string, string)>();
			foreach (string line in lines.Where(l => l.Trim().Length > 0))
			{
				var match = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64}) \*([^:*?""<>|]+)$");
				string name = match.Groups[2].Value.Replace('/', '\\');
				if (!match.Success || name.StartsWith(@"\") || name.Split('\\').Contains("..")) return null;
				files.Add((match.Groups[1].Value.ToLowerInvariant(), name));
			}
			return files.Count > 0 ? files : null;
		}

		internal static FileCheck Check(string appDir)
		{
			var result = new FileCheck();
			string list = Path.Combine(appDir, ListName);
			var files = File.Exists(list) ? ParseList(File.ReadAllLines(list)) : null;
			if (files == null) result.Problems.Add((!File.Exists(list), ListName));
			else
			{
				result.Total = files.Count;
				foreach (var (hash, name) in files)
				{
					string path = Path.Combine(appDir, name);
					if (!File.Exists(path)) result.Problems.Add((true, name));
					else if (HashOrNull(path) != hash) result.Problems.Add((false, name));
				}
			}
			// With problems the window shows those; the unused files are moved by the next check or start.
			if (result.Problems.Count == 0) result.Moved = MoveUnused(appDir);
			Logger.Info("Verify files: {0} on the list, {1} missing, {2} damaged{3}", result.Total, result.Problems.Count(p => p.Missing), result.Problems.Count(p => !p.Missing),
				result.Problems.Count == 0 ? "" : ": " + string.Join(", ", result.Problems.Select(p => p.Name)));
			return result;
		}

		private static string HashOrNull(string path)
		{
			try { return SelfUpdate.Sha256Of(path); }
			catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
			{
				Logger.Warn(ex, "Couldn't read {0}", path);
				return null;
			}
		}

		// Shows the Remove folder in Explorer.
		internal static void OpenRemoveFolder(string appDir)
		{
			string folder = Path.Combine(appDir, RemoveFolder);
			if (!Directory.Exists(folder)) return;
			try { System.Diagnostics.Process.Start("explorer.exe", "\"" + folder + "\""); }
			catch (Exception ex) { Logger.Warn(ex, "Couldn't open {0}", folder); }
		}
	}
}
