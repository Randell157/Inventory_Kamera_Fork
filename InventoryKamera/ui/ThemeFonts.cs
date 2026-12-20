using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace InventoryKamera
{
	// 1.10.0 step 4: loads the bundled static desktop TTFs (Cinzel Bold for headings, Nunito Sans
	// Regular/Bold for controls and body text) into memory for both GDI+ (LinkLabel / PrivateFontCollection)
	// and Win32 GDI (TextRenderer / native TextBox, ComboBox, MenuStrip, Label via AddFontMemResourceEx).
	// Cinzel Bold is used because its Win32 name[1] is "Cinzel" / "Bold", matching GDI+ PrivateFontCollection
	// so TextRenderer.DrawText never falls back to Arial. Falls back to Segoe UI if the fonts folder or a TTF is missing.
	internal static class ThemeFonts
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		internal const string HeadingFile = "Cinzel-Bold.ttf";
		internal const string BodyRegularFile = "NunitoSans-Regular.ttf";
		internal const string BodyBoldFile = "NunitoSans-Bold.ttf";

		[DllImport("gdi32.dll")]
		private static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, ref uint pcFonts);

		[DllImport("gdi32.dll")]
		private static extern bool RemoveFontMemResourceEx(IntPtr fh);

		private static readonly object Gate = new object();
		private static bool initialized;
		private static bool exitHooked;
		private static PrivateFontCollection collection;
		private static readonly List<IntPtr> loadedHandles = new List<IntPtr>();
		private static readonly List<IntPtr> fontBuffers = new List<IntPtr>();
		private static readonly Dictionary<(string Family, float Size, FontStyle Style, GraphicsUnit Unit), Font> cache
			= new Dictionary<(string, float, FontStyle, GraphicsUnit), Font>();

		// Seam for unit tests (e.g. pointing at an empty directory to verify the Segoe UI fallback).
		internal static string FolderForTests;

		private static FontFamily headingFamily;
		private static FontStyle headingStyle = FontStyle.Bold;
		private static FontFamily bodyFamily;
		private static bool loaded;

		internal static bool Loaded
		{
			get { EnsureLoaded(); return loaded; }
		}

		internal static FontFamily HeadingFamily
		{
			get { EnsureLoaded(); return headingFamily; }
		}

		internal static FontStyle HeadingStyle
		{
			get { EnsureLoaded(); return headingStyle; }
		}

		internal static FontFamily BodyFamily
		{
			get { EnsureLoaded(); return bodyFamily; }
		}

		internal static string FontsFolder =>
			!string.IsNullOrEmpty(FolderForTests)
				? FolderForTests
				: Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts");

		internal static void ReloadForTests()
		{
			lock (Gate)
			{
				ReleaseLoaded();
				initialized = false;
			}
			EnsureLoaded();
		}

		internal static Font Heading(float size, GraphicsUnit unit = GraphicsUnit.Point)
		{
			EnsureLoaded();
			if (loaded && headingFamily != null)
				return Cached(headingFamily, size, headingStyle, unit);
			return Cached(FontFamily.GenericSansSerif.Name == "Segoe UI" ? FontFamily.GenericSansSerif : SafeFamily("Segoe UI"), size, FontStyle.Bold, unit);
		}

		internal static Font Body(float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
		{
			EnsureLoaded();
			if (loaded && bodyFamily != null)
				return Cached(bodyFamily, size, style, unit);
			return Cached(SafeFamily("Segoe UI"), size, style, unit);
		}

		private static FontFamily SafeFamily(string name)
		{
			try { return new FontFamily(name); }
			catch (ArgumentException) { return FontFamily.GenericSansSerif; }
		}

		private static Font Cached(FontFamily family, float size, FontStyle style, GraphicsUnit unit)
		{
			float rounded = (float)Math.Round(size, 2);
			var key = (family.Name, rounded, style, unit);
			lock (Gate)
			{
				if (cache.TryGetValue(key, out var existing)) return existing;
				Font created;
				try { created = new Font(family, rounded, style, unit); }
				catch (ArgumentException) { created = new Font(family, rounded, FontStyle.Regular, unit); }
				cache[key] = created;
				return created;
			}
		}

		private static void EnsureLoaded()
		{
			lock (Gate)
			{
				if (initialized) return;
				initialized = true;
				if (!exitHooked)
				{
					exitHooked = true;
					AppDomain.CurrentDomain.ProcessExit += (s, e) => { lock (Gate) ReleaseLoaded(); };
				}

				string folder = FontsFolder;
				string headingPath = Path.Combine(folder, HeadingFile);
				string bodyRegPath = Path.Combine(folder, BodyRegularFile);
				string bodyBoldPath = Path.Combine(folder, BodyBoldFile);
				if (!File.Exists(headingPath) || !File.Exists(bodyRegPath) || !File.Exists(bodyBoldPath))
				{
					Logger.Warn("Gacha Savior fonts not found in {0}; falling back to Segoe UI", folder);
					loaded = false;
					return;
				}

				try
				{
					collection = new PrivateFontCollection();
					foreach (var path in new[] { headingPath, bodyRegPath, bodyBoldPath })
					{
						byte[] data = File.ReadAllBytes(path);
						IntPtr mem = Marshal.AllocCoTaskMem(data.Length);
						bool ownedByCollection = false;
						try
						{
							Marshal.Copy(data, 0, mem, data.Length);
							uint count = 0;
							IntPtr handle = AddFontMemResourceEx(mem, (uint)data.Length, IntPtr.Zero, ref count);
							if (handle == IntPtr.Zero || count == 0)
							{
								Logger.Warn("AddFontMemResourceEx failed for {0}; falling back to Segoe UI", path);
								ReleaseLoaded();
								return;
							}
							loadedHandles.Add(handle);
							// GDI+ PrivateFontCollection.AddMemoryFont reads from this buffer without guaranteeing a copy,
							// so keep mem alive until ReleaseLoaded() disposes the collection.
							collection.AddMemoryFont(mem, data.Length);
							fontBuffers.Add(mem);
							ownedByCollection = true;
						}
						finally
						{
							if (!ownedByCollection) Marshal.FreeCoTaskMem(mem);
						}
					}

					headingFamily = FindFamily(collection, "Cinzel");
					headingStyle = FontStyle.Bold;
					bodyFamily = FindFamily(collection, "Nunito Sans");

					loaded = headingFamily != null && bodyFamily != null;
					if (!loaded)
					{
						Logger.Warn("Could not resolve Cinzel / Nunito Sans families from {0}; falling back to Segoe UI", folder);
						ReleaseLoaded();
					}
					else
					{
						Logger.Info("Loaded theme fonts: heading={0} ({1}), body={2}", headingFamily.Name, headingStyle, bodyFamily.Name);
					}
				}
				catch (Exception ex)
				{
					Logger.Warn(ex, "Failed to load Gacha Savior fonts from {0}; falling back to Segoe UI", folder);
					ReleaseLoaded();
				}
			}
		}

		private static FontFamily FindFamily(PrivateFontCollection pfc, string name) =>
			pfc.Families.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

		private static void ReleaseLoaded()
		{
			// Do not dispose cached Font objects while controls may still hold references in tests;
			// clear cache references only when unloading between test runs.
			cache.Clear();
			headingFamily = null;
			bodyFamily = null;
			loaded = false;
			foreach (var handle in loadedHandles)
			{
				try { RemoveFontMemResourceEx(handle); }
				catch (Exception) { }
			}
			loadedHandles.Clear();
			try { collection?.Dispose(); }
			catch (Exception) { }
			collection = null;
			foreach (var buffer in fontBuffers)
			{
				try { Marshal.FreeCoTaskMem(buffer); }
				catch (Exception) { }
			}
			fontBuffers.Clear();
		}
	}
}
