using InventoryKamera.ui.main;
using NLog;
using System;
using System.Windows.Forms;

namespace InventoryKamera
{
	internal static class Program
	{
		private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
		/// <summary>
		/// The main entry point for the application.
		/// </summary>
		[STAThread]
		private static void Main()
		{
			ConfigureLogging();
            try
            {
				UseOwnFolder();
				if (Environment.OSVersion.Version.Major >= 6)
					SetProcessDPIAware();

				Application.EnableVisualStyles();
				Application.SetCompatibleTextRenderingDefault(false);
				ToolStripManager.Renderer = new ZoomMenuRenderer();   // 1.7.3: menu ticks that grow with View → Zoom
				// One window at a time in the chosen look (1.7: Simple, Advanced or Classic).
				Application.Run(new LookContext());
            }
            catch (Exception ex)
            {
				Logger.Fatal(ex, "Main application crashed");
				MessageBox.Show("Inventory Kamera has encountered an error it was not meant to handle." +
					" Please check the application's log and/or upload it to GitHub when reporting your issue. Thanks!",
					"Application Crashed",
					MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
			Logger.Info("Application closed");
			LogManager.Shutdown();   // was in the window's FormClosing; switching looks closes windows too
		}

		/// <summary>
		/// 1.9.5: the OCR data (tessdata), lookup tables (inventorylists), the default export folder, the scan's
		/// screenshots under ./logging and the "open logs" buttons all use paths relative to the current folder.
		/// Started from another folder (a shortcut or a command line elsewhere), the app crashed because the OCR
		/// engine found no tessdata, and downloaded the tables into that folder (16 Dec 2026). Only the two log
		/// files already used the exe's folder: NLog resolves its own "./logging" paths from it.
		/// </summary>
		internal static void UseOwnFolder() => System.IO.Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

        private static void ConfigureLogging()
        {
            var config = new NLog.Config.LoggingConfiguration();

			var debugFile = new NLog.Targets.FileTarget("logfile")
			{
				Layout = "${date:format=yyyy-MM-dd HH\\:mm\\:ss.fff}|${level:uppercase=true}|${logger:shortName=True}|${message:withexception=true}",
				FileName = "./logging/InventoryKamera.debug.log",
				ArchiveFileName = "logging/archives/InventoryKamera.{####}.debug.log",
				ArchiveNumbering = NLog.Targets.ArchiveNumberingMode.Date,
				ArchiveDateFormat = "yyyyMMddHHmmss",
				MaxArchiveFiles = 4,
				ConcurrentWrites = true,
				KeepFileOpen = true,
				ArchiveOldFileOnStartup = true,
				ArchiveFileKind = NLog.Targets.FilePathKind.Relative
			};

			var logFile = new NLog.Targets.FileTarget("logfile")
			{
				Layout = "${date:format=yyyy-MM-dd HH\\:mm\\:ss.fff}|${level:uppercase=true}|${logger:shortName=True}|${message:withexception=true}",
				FileName = "./logging/InventoryKamera.log",
				ArchiveFileName = "logging/archives/InventoryKamera.{####}.log",
				ArchiveNumbering = NLog.Targets.ArchiveNumberingMode.Date,
				ArchiveDateFormat = "yyyyMMddHHmmss",
				MaxArchiveFiles = 4,
				ConcurrentWrites = true,
				KeepFileOpen = true,
				ArchiveOldFileOnStartup = true,
				ArchiveFileKind = NLog.Targets.FilePathKind.Relative
			};

			var logConsole = new NLog.Targets.ConsoleTarget("logconsole")
			{
				Layout = "${date:format=yyyy-MM-dd HH\\:mm\\:ss.fff}|${level:uppercase=true}|${logger:shortName=True}|${message:withexception=true}",
			};

			config.AddRule(LogLevel.Debug, LogLevel.Fatal, logConsole);
			config.AddRule(LogLevel.Debug, LogLevel.Fatal, debugFile);
			config.AddRule(LogLevel.Info, LogLevel.Fatal, logFile);

            LogManager.Configuration = config;
        }

        // ***also dllimport of that function***
        [System.Runtime.InteropServices.DllImport("user32.dll")]
		private static extern bool SetProcessDPIAware();
	}
}