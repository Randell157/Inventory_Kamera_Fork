using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InventoryKamera
{
	internal enum ThemeChoice { Light = 0, Dark = 1, MatchWindows = 2, GachaSaviorLight = 3, GachaSaviorDark = 4 }

	// Colour and behaviour tokens for every non-native theme (Windows dark, Gacha Savior light, Gacha Savior dark).
	internal sealed class ThemePalette
	{
		internal string Name;
		internal bool IsDarkWindow;          // DWM immersive dark mode & dark Win32 scrollbars/combos
		internal bool IsGachaSavior;         // Classic follows, gold menu hairline, dialog chrome, rounded panels
		internal bool UseCustomTitleBar;     // Windows 11 DWM caption/text colours (2A)
		internal bool UseGachaFonts;         // Cinzel headings + Nunito Sans body/controls
		internal bool OutlinedToolbarActions;// Advanced Save/Delete outlined in toolbar (solid crimson in Delete dialog)
		internal bool WarmStaticNotes;       // Advanced static "= ..." helper lines in Gray instead of green

		internal Color
			Back, Surface, Text, Gray, DisabledText, Border, ControlBorder,
			ButtonBack, ButtonBorder, ButtonOff,
			Link, Ok, Error, Hint, Amber, Heading, Note,
			Clash, Highlight, Accent, AccentText, ProgressFill,
			CheckBack, CheckBorder, CheckBorderHot, Disabled,
			MenuBack, MenuBarText, MenuBarDisabledText, MenuBarHover, MenuBarLine, MenuDrop, MenuHover,
			Primary, PrimaryText, PrimaryHover, PrimaryDown,
			SaveFill, SaveText, DeleteFill, DeleteText,
			BadgeBack, BadgeBorder, BadgeText,
			StarOn, StarOff, StarOnDisabled,
			DialogBack, DialogFooter,
			CaptionBack, CaptionText,
			ClassicPanel, ClassicPanelText, ClassicPic, ClassicPanelLink,
			ClassicErrorLabel, ClassicErrorLabelBack, ClassicPanelInputBack,
			SwatchBack, SwatchAccent;
	}

	// 1.8.0 step 5 (mockup "dark-mode", palette A "Windows grey"): dark mode for Simple, Advanced and the app's
	// own windows (Updates, the update prompt, Update Executables).
	// 1.10.0 step 4 (mockup "gacha-themes", picks 1A / 2A, Classic colours only, Cinzel headings only, plus all
	// accepted critique fixes): adds Gacha Savior light and dark palettes alongside the original themes.
	internal static class Theme
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		// ---------------------------------------------------------------- palettes
		internal static class Dark
		{
			internal static readonly Color
				Back = Color.FromArgb(32, 32, 32),            // #202020 window
				Surface = Color.FromArgb(43, 43, 43),         // #2b2b2b text boxes, lists, panels
				Text = Color.FromArgb(255, 255, 255),
				Gray = Color.FromArgb(180, 180, 180),         // #b4b4b4, 7.9:1 on Back
				Border = Color.FromArgb(69, 69, 69),          // #454545 group borders
				ButtonBack = Color.FromArgb(45, 45, 45),
				ButtonBorder = Color.FromArgb(85, 85, 85),
				ButtonOff = Color.FromArgb(58, 58, 58),       // the greyed Scan button
				Link = Color.FromArgb(96, 205, 255),          // #60cdff
				Ok = Color.FromArgb(108, 203, 95),            // #6ccb5f
				Error = Color.FromArgb(255, 153, 164),        // #ff99a4
				Hint = Color.FromArgb(153, 235, 255),         // #99ebff
				Amber = Color.FromArgb(255, 184, 107),        // "Downloading…", "Preparing"
				Heading = Color.FromArgb(159, 195, 255),      // the Updates window's headings
				Note = Color.FromArgb(214, 214, 214),
				Clash = Color.FromArgb(92, 79, 0),            // a name that's another character's
				Highlight = Color.FromArgb(31, 58, 82),       // Advanced's box lit by Simple's "Change"
				Accent = Color.FromArgb(76, 194, 255),        // ticked boxes, round buttons, progress
				CheckBack = Color.FromArgb(39, 39, 39),
				CheckBorder = Color.FromArgb(154, 154, 154),
				CheckBorderHot = Color.FromArgb(200, 200, 200),
				Disabled = Color.FromArgb(90, 90, 90),
				MenuBack = Color.FromArgb(32, 32, 32),
				MenuDrop = Color.FromArgb(43, 43, 43),
				MenuHover = Color.FromArgb(61, 61, 61),
				StarOn = Color.FromArgb(255, 200, 61),
				StarOff = Color.FromArgb(74, 74, 74),
				StarOnDisabled = Color.FromArgb(120, 100, 50);
		}

		internal static class Palettes
		{
			internal static readonly ThemePalette WinDark = new ThemePalette
			{
				Name = "Dark",
				IsDarkWindow = true,
				IsGachaSavior = false,
				UseCustomTitleBar = false,
				UseGachaFonts = false,
				OutlinedToolbarActions = false,
				WarmStaticNotes = false,
				Back = Dark.Back,
				Surface = Dark.Surface,
				Text = Dark.Text,
				Gray = Dark.Gray,
				DisabledText = Dark.Gray,
				Border = Dark.Border,
				ControlBorder = Dark.CheckBorder,
				ButtonBack = Dark.ButtonBack,
				ButtonBorder = Dark.ButtonBorder,
				ButtonOff = Dark.ButtonOff,
				Link = Dark.Link,
				Ok = Dark.Ok,
				Error = Dark.Error,
				Hint = Dark.Hint,
				Amber = Dark.Amber,
				Heading = Dark.Heading,
				Note = Dark.Note,
				Clash = Dark.Clash,
				Highlight = Dark.Highlight,
				Accent = Dark.Accent,
				AccentText = Dark.Back,
				ProgressFill = Dark.Accent,
				CheckBack = Dark.CheckBack,
				CheckBorder = Dark.CheckBorder,
				CheckBorderHot = Dark.CheckBorderHot,
				Disabled = Dark.Disabled,
				MenuBack = Dark.MenuBack,
				MenuBarText = Dark.Text,
				MenuBarDisabledText = Dark.Gray,
				MenuBarHover = Dark.MenuHover,
				MenuBarLine = Dark.Border,
				MenuDrop = Dark.MenuDrop,
				MenuHover = Dark.MenuHover,
				Primary = Color.FromArgb(0, 103, 192),
				PrimaryText = Color.White,
				PrimaryHover = Color.FromArgb(25, 117, 197),
				PrimaryDown = Color.FromArgb(0, 84, 166),
				SaveFill = Color.FromArgb(0, 103, 192),
				SaveText = Color.White,
				DeleteFill = Color.FromArgb(196, 43, 28),
				DeleteText = Color.White,
				BadgeBack = Color.FromArgb(0, 103, 192),
				BadgeBorder = Color.FromArgb(0, 103, 192),
				BadgeText = Color.White,
				StarOn = Dark.StarOn,
				StarOff = Dark.StarOff,
				StarOnDisabled = Dark.StarOnDisabled,
				DialogBack = Dark.Surface,
				DialogFooter = Dark.Back,
				CaptionBack = Dark.Back,
				CaptionText = Dark.Text,
				ClassicPanel = Dark.Surface,
				ClassicPanelText = Dark.Text,
				ClassicPic = Dark.ButtonBack,
				ClassicPanelLink = Dark.Link,
				ClassicErrorLabel = Dark.Error,
				ClassicErrorLabelBack = Dark.Surface,
				ClassicPanelInputBack = Dark.Back,
				SwatchBack = Dark.Back,
				SwatchAccent = Dark.Accent,
			};

			internal static readonly ThemePalette GachaSaviorLight = new ThemePalette
			{
				Name = "Gacha Savior light",
				IsDarkWindow = false,
				IsGachaSavior = true,
				UseCustomTitleBar = true,
				UseGachaFonts = true,
				OutlinedToolbarActions = true,
				WarmStaticNotes = true,
				Back = Color.FromArgb(235, 227, 209),           // #ebe3d1 parchment
				Surface = Color.FromArgb(247, 241, 227),        // #f7f1e3 cream
				Text = Color.FromArgb(51, 41, 29),              // #33291d ink
				Gray = Color.FromArgb(101, 87, 74),             // #65574a
				DisabledText = Color.FromArgb(101, 87, 74),     // #65574a
				Border = Color.FromArgb(148, 120, 64),          // #947840 >= 3:1 on parchment & cream
				ControlBorder = Color.FromArgb(133, 108, 61),   // #856c3d
				ButtonBack = Color.FromArgb(226, 215, 189),     // #e2d7bd
				ButtonBorder = Color.FromArgb(133, 108, 61),    // #856c3d
				ButtonOff = Color.FromArgb(231, 222, 203),      // #e7decb
				Link = Color.FromArgb(110, 82, 26),             // #6e521a antique bronze
				Ok = Color.FromArgb(59, 100, 22),               // #3b6416
				Error = Color.FromArgb(158, 53, 38),            // #9e3526 terracotta
				Hint = Color.FromArgb(122, 75, 18),             // #7a4b12 warm bronze-amber
				Amber = Color.FromArgb(156, 71, 11),            // #9c470b
				Heading = Color.FromArgb(110, 82, 26),          // #6e521a
				Note = Color.FromArgb(77, 65, 50),              // #4d4132
				Clash = Color.FromArgb(245, 216, 184),          // #f5d8b8 warm amber tint
				Highlight = Color.FromArgb(242, 228, 196),      // #f2e4c4 warm gold tint
				Accent = Color.FromArgb(110, 82, 26),           // #6e521a
				AccentText = Color.FromArgb(247, 241, 227),     // #f7f1e3
				ProgressFill = Color.FromArgb(154, 114, 16),    // #9a7210 antique gold
				CheckBack = Color.FromArgb(247, 241, 227),      // #f7f1e3
				CheckBorder = Color.FromArgb(133, 108, 61),     // #856c3d
				CheckBorderHot = Color.FromArgb(110, 82, 26),   // #6e521a
				Disabled = Color.FromArgb(133, 117, 90),        // #85755a >= 3:1 tick contrast
				MenuBack = Color.FromArgb(42, 34, 24),          // #2a2218 espresso bar
				MenuBarText = Color.FromArgb(241, 230, 204),    // #f1e6cc
				MenuBarDisabledText = Color.FromArgb(182, 169, 146), // #b6a992 muted parchment on espresso
				MenuBarHover = Color.FromArgb(74, 61, 41),      // #4a3d29
				MenuBarLine = Color.FromArgb(216, 182, 108),    // #d8b66c gold hairline
				MenuDrop = Color.FromArgb(247, 241, 227),       // #f7f1e3
				MenuHover = Color.FromArgb(226, 215, 189),      // #e2d7bd
				Primary = Color.FromArgb(51, 41, 29),           // #33291d espresso CTA
				PrimaryText = Color.FromArgb(247, 241, 227),    // #f7f1e3
				PrimaryHover = Color.FromArgb(74, 61, 41),      // #4a3d29
				PrimaryDown = Color.FromArgb(28, 22, 16),       // #1c1610
				SaveFill = Color.FromArgb(110, 82, 26),         // #6e521a
				SaveText = Color.FromArgb(247, 241, 227),       // #f7f1e3
				DeleteFill = Color.FromArgb(158, 53, 38),       // #9e3526
				DeleteText = Color.White,
				BadgeBack = Color.FromArgb(226, 215, 189),      // #e2d7bd
				BadgeBorder = Color.FromArgb(110, 82, 26),      // #6e521a
				BadgeText = Color.FromArgb(110, 82, 26),        // #6e521a
				StarOn = Color.FromArgb(154, 114, 16),          // #9a7210
				StarOff = Color.FromArgb(145, 128, 97),         // #918061 >= 3:1 on parchment
				StarOnDisabled = Color.FromArgb(133, 117, 90),  // #85755a >= 3:1
				DialogBack = Color.FromArgb(247, 241, 227),     // #f7f1e3
				DialogFooter = Color.FromArgb(235, 227, 209),   // #ebe3d1
				CaptionBack = Color.FromArgb(42, 34, 24),       // #2a2218 matches MenuBack
				CaptionText = Color.FromArgb(241, 230, 204),    // #f1e6cc
				ClassicPanel = Color.FromArgb(42, 34, 24),      // #2a2218
				ClassicPanelText = Color.FromArgb(241, 230, 204),// #f1e6cc
				ClassicPic = Color.FromArgb(74, 61, 41),        // #4a3d29
				ClassicPanelLink = Color.FromArgb(216, 182, 108),// #d8b66c
				ClassicErrorLabel = Color.FromArgb(242, 132, 112),// #f28470 readable on espresso
				ClassicErrorLabelBack = Color.FromArgb(42, 34, 24),// #2a2218
				ClassicPanelInputBack = Color.FromArgb(235, 227, 209),// #ebe3d1 recessed parchment
				SwatchBack = Color.FromArgb(235, 227, 209),
				SwatchAccent = Color.FromArgb(110, 82, 26),
			};

			internal static readonly ThemePalette GachaSaviorDark = new ThemePalette
			{
				Name = "Gacha Savior dark",
				IsDarkWindow = true,
				IsGachaSavior = true,
				UseCustomTitleBar = true,
				UseGachaFonts = true,
				OutlinedToolbarActions = true,
				WarmStaticNotes = true,
				Back = Color.FromArgb(19, 17, 26),              // #13111a deep violet-night
				Surface = Color.FromArgb(28, 25, 37),           // #1c1925
				Text = Color.FromArgb(239, 230, 210),           // #efe6d2
				Gray = Color.FromArgb(173, 162, 138),           // #ada28a
				DisabledText = Color.FromArgb(157, 146, 123),   // #9d927b
				Border = Color.FromArgb(122, 99, 57),           // #7a6339
				ControlBorder = Color.FromArgb(135, 112, 63),   // #87703f
				ButtonBack = Color.FromArgb(42, 37, 52),        // #2a2534
				ButtonBorder = Color.FromArgb(135, 112, 63),    // #87703f
				ButtonOff = Color.FromArgb(28, 25, 37),         // #1c1925
				Link = Color.FromArgb(216, 182, 108),           // #d8b66c gold
				Ok = Color.FromArgb(114, 184, 96),              // #72b860 sage-emerald
				Error = Color.FromArgb(242, 132, 112),          // #f28470
				Hint = Color.FromArgb(227, 194, 122),           // #e3c27a warm gold-amber
				Amber = Color.FromArgb(240, 156, 66),           // #f09c42
				Heading = Color.FromArgb(216, 182, 108),        // #d8b66c
				Note = Color.FromArgb(211, 200, 176),           // #d3c8b0
				Clash = Color.FromArgb(92, 51, 36),             // #5c3324 warm terracotta tint
				Highlight = Color.FromArgb(46, 38, 56),         // #2e2638 warm plum tint
				Accent = Color.FromArgb(216, 182, 108),         // #d8b66c
				AccentText = Color.FromArgb(19, 17, 26),        // #13111a
				ProgressFill = Color.FromArgb(216, 182, 108),   // #d8b66c
				CheckBack = Color.FromArgb(28, 25, 37),         // #1c1925
				CheckBorder = Color.FromArgb(135, 112, 63),     // #87703f
				CheckBorderHot = Color.FromArgb(216, 182, 108), // #d8b66c
				Disabled = Color.FromArgb(112, 99, 75),         // #70634b >= 3:1 tick contrast
				MenuBack = Color.FromArgb(12, 10, 16),          // #0c0a10
				MenuBarText = Color.FromArgb(241, 230, 204),    // #f1e6cc
				MenuBarDisabledText = Color.FromArgb(173, 162, 138), // #ada28a
				MenuBarHover = Color.FromArgb(42, 37, 52),      // #2a2534
				MenuBarLine = Color.FromArgb(122, 99, 57),      // #7a6339
				MenuDrop = Color.FromArgb(28, 25, 37),          // #1c1925
				MenuHover = Color.FromArgb(53, 46, 69),         // #352e45 stepped plum-slate
				Primary = Color.FromArgb(216, 182, 108),        // #d8b66c gold CTA
				PrimaryText = Color.FromArgb(19, 17, 26),       // #13111a
				PrimaryHover = Color.FromArgb(227, 194, 122),   // #e3c27a
				PrimaryDown = Color.FromArgb(184, 154, 92),     // #b89a5c
				SaveFill = Color.FromArgb(216, 182, 108),       // #d8b66c
				SaveText = Color.FromArgb(19, 17, 26),          // #13111a
				DeleteFill = Color.FromArgb(158, 53, 38),       // #9e3526
				DeleteText = Color.White,
				BadgeBack = Color.FromArgb(42, 37, 52),         // #2a2534
				BadgeBorder = Color.FromArgb(216, 182, 108),    // #d8b66c
				BadgeText = Color.FromArgb(216, 182, 108),      // #d8b66c
				StarOn = Color.FromArgb(230, 195, 92),          // #e6c35c
				StarOff = Color.FromArgb(112, 99, 75),          // #70634b >= 3:1
				StarOnDisabled = Color.FromArgb(138, 117, 69),  // #8a7545 >= 3:1
				DialogBack = Color.FromArgb(28, 25, 37),        // #1c1925
				DialogFooter = Color.FromArgb(19, 17, 26),      // #13111a
				CaptionBack = Color.FromArgb(12, 10, 16),       // #0c0a10 matches MenuBack
				CaptionText = Color.FromArgb(241, 230, 204),    // #f1e6cc
				ClassicPanel = Color.FromArgb(28, 25, 37),      // #1c1925
				ClassicPanelText = Color.FromArgb(239, 230, 210),// #efe6d2
				ClassicPic = Color.FromArgb(42, 37, 52),        // #2a2534
				ClassicPanelLink = Color.FromArgb(216, 182, 108),// #d8b66c
				ClassicErrorLabel = Color.FromArgb(242, 132, 112),// #f28470
				ClassicErrorLabelBack = Color.FromArgb(28, 25, 37),// #1c1925
				ClassicPanelInputBack = Color.FromArgb(19, 17, 26),// #13111a
				SwatchBack = Color.FromArgb(19, 17, 26),
				SwatchAccent = Color.FromArgb(216, 182, 108),
			};
		}

		// Known light colours used for text/backgrounds (kept for Light-to-palette lookup tests).
		private static readonly Color[] LightForeColours =
		{
			SystemColors.ControlText, Color.Black, SystemColors.WindowText, SystemColors.GrayText,
			Color.FromArgb(0, 110, 0),      // UserInterface.OkColor, UpdatesForm.Green
			Color.FromArgb(192, 0, 0),      // UserInterface.ErrorColor, UpdatesForm.Red
			Color.FromArgb(0, 103, 192),    // links, "Ready", Change links
			Color.FromArgb(0, 84, 166),     // UserInterface.HintColor
			Color.FromArgb(146, 64, 14),    // UserInterface.PreparingColor
			Color.FromArgb(31, 58, 110),
			Color.FromArgb(0, 51, 153),
			Color.FromArgb(51, 51, 51),
			Color.FromArgb(0, 0, 255),      // default LinkLabel colours
			Color.FromArgb(128, 0, 128),
			Color.FromArgb(255, 0, 0),
			Color.FromArgb(133, 133, 133),  // LinkLabel disabled colour
		};

		private static readonly Color[] LightBackColours =
		{
			SystemColors.Control, Color.FromArgb(240, 240, 240), SystemColors.Menu,
			SystemColors.Window, Color.White, Color.FromArgb(251, 251, 251),
			Color.FromArgb(234, 230, 230),
			Color.FromArgb(220, 220, 220),  // greyed Scan / Update buttons
			Color.Yellow,
			Color.FromArgb(229, 240, 251),  // Advanced HighlightFill
		};

		internal static IEnumerable<Color> LightColours => LightForeColours.Concat(LightBackColours);

		private static bool IsInsideClassicPanel(Control control)
		{
			for (var c = control; c != null; c = c.Parent)
				if (c.Name == "ScannerOutput_Panel") return true;
			return false;
		}

		internal static Color? MapFore(ThemePalette p, Color light, Control control)
		{
			if (p == null || light.IsEmpty || light.A < 255) return null;

			if (control != null && IsColorsOnly(control))
			{
				if (control.Name == "ErrorLog_Label" && Same(light, Color.Red)) return p.ClassicErrorLabel;
				if (control.Name == "IssuesPage_Label" && (Same(light, Color.FromArgb(134, 239, 172)) || Same(light, Color.FromArgb(0, 0, 255)) || Same(light, Color.FromArgb(128, 0, 128)) || Same(light, Color.FromArgb(255, 0, 0))))
					return p.ClassicPanelLink;
				if (IsInsideClassicPanel(control) && !(control is TextBoxBase) && !(control is Button) && Same(light, SystemColors.Control))
					return p.ClassicPanelText;
			}

			if (Same(light, SystemColors.ControlText) || Same(light, Color.Black) || Same(light, SystemColors.WindowText)) return p.Text;
			if (Same(light, SystemColors.GrayText) || Same(light, Color.FromArgb(133, 133, 133))) return p.Gray;
			if (Same(light, Color.FromArgb(0, 110, 0))) return p.Ok;
			if (Same(light, Color.FromArgb(192, 0, 0)) || Same(light, Color.FromArgb(255, 0, 0))) return p.Error;
			if (Same(light, Color.FromArgb(0, 103, 192)) || Same(light, Color.FromArgb(0, 0, 255)) || Same(light, Color.FromArgb(128, 0, 128))) return p.Link;
			if (Same(light, Color.FromArgb(0, 84, 166))) return p.Hint;
			if (Same(light, Color.FromArgb(146, 64, 14))) return p.Amber;
			if (Same(light, Color.FromArgb(31, 58, 110)) || Same(light, Color.FromArgb(0, 51, 153))) return p.Heading;
			if (Same(light, Color.FromArgb(51, 51, 51))) return p.Note;
			return null;
		}

		internal static Color? MapBack(ThemePalette p, Color light, Control control)
		{
			if (p == null || light.IsEmpty || light.A < 255) return null;

			if (control != null && IsColorsOnly(control))
			{
				if (control is Form && Same(light, Color.FromArgb(234, 230, 230))) return p.Back;
				if ((control.Name == "ScannerOutput_Panel" || control.Name == "WeaponArtifact_Label") && Same(light, Color.FromArgb(76, 86, 104)))
					return p.ClassicPanel;
				if (control.Name == "ErrorLog_Label" && Same(light, SystemColors.Desktop)) return p.ClassicErrorLabelBack;
				if (control is PictureBox && Same(light, SystemColors.AppWorkspace)) return p.ClassicPic;
				if (control is TextBoxBase && IsInsideClassicPanel(control) && (Same(light, Color.White) || Same(light, SystemColors.Window) || Same(light, SystemColors.Control)))
					return p.ClassicPanelInputBack;
			}

			if (control is TextBoxBase && (Same(light, SystemColors.Control) || Same(light, Color.FromArgb(240, 240, 240)))) return p.Surface;
			if (p.IsGachaSavior && control is Panel && IsDialogFooter(control) && Same(light, Color.FromArgb(240, 240, 240))) return p.DialogFooter;
			if (p.IsGachaSavior && (control is Form || control is Panel) && Same(light, Color.White)) return p.DialogBack;
			if (Same(light, SystemColors.Control) || Same(light, Color.FromArgb(240, 240, 240)) || Same(light, SystemColors.Menu)) return p.Back;
			if (Same(light, SystemColors.Window) || Same(light, Color.White) || Same(light, Color.FromArgb(251, 251, 251)) || Same(light, Color.FromArgb(234, 230, 230))) return p.Surface;
			if (Same(light, Color.FromArgb(220, 220, 220))) return p.ButtonOff;
			if (Same(light, Color.Yellow)) return p.Clash;
			if (Same(light, Color.FromArgb(229, 240, 251))) return p.Highlight;
			return null;
		}

		internal static Color? DarkFore(Color light) => MapFore(Palettes.WinDark, light, null);
		internal static Color? DarkBack(Color light, Control control) => MapBack(Palettes.WinDark, light, control);

		private static bool Same(Color a, Color b) => a.ToArgb() == b.ToArgb();

		private static readonly ConditionalWeakTable<Panel, object> dialogFooters = new ConditionalWeakTable<Panel, object>();
		private static bool IsDialogFooter(Control c) => c is Panel p && dialogFooters.TryGetValue(p, out _);

		// Existing Windows-dark 25-pair contrast list (kept for existing tests).
		internal static IEnumerable<(string What, Color Text, Color Back)> ContrastPairs()
		{
			yield return ("text", Dark.Text, Dark.Back);
			yield return ("text in boxes", Dark.Text, Dark.Surface);
			yield return ("grey text", Dark.Gray, Dark.Back);
			yield return ("grey text in boxes", Dark.Gray, Dark.Surface);
			yield return ("links", Dark.Link, Dark.Back);
			yield return ("green notes", Dark.Ok, Dark.Back);
			yield return ("errors", Dark.Error, Dark.Back);
			yield return ("error log", Dark.Error, Dark.Surface);
			yield return ("hints", Dark.Hint, Dark.Back);
			yield return ("amber", Dark.Amber, Dark.Back);
			yield return ("headings", Dark.Heading, Dark.Surface);
			yield return ("notes", Dark.Note, Dark.Surface);
			yield return ("name clash", Dark.Text, Dark.Clash);
			yield return ("lit box", Dark.Text, Dark.Highlight);
			yield return ("menus", Dark.Text, Dark.MenuDrop);
			yield return ("menu hover", Dark.Text, Dark.MenuHover);
			yield return ("buttons", Dark.Text, Dark.ButtonBack);
			yield return ("greyed buttons", Dark.Gray, Dark.ButtonBack);
			yield return ("links in boxes", Dark.Link, Dark.Surface);
			yield return ("green notes in boxes", Dark.Ok, Dark.Surface);
			yield return ("hints in boxes", Dark.Hint, Dark.Surface);
			yield return ("amber in boxes", Dark.Amber, Dark.Surface);
			yield return ("tooltips", Dark.Text, Dark.Surface);
			yield return ("Scan button", Color.White, Color.FromArgb(0, 103, 192));
			yield return ("greyed Scan button", Dark.Gray, Dark.ButtonOff);
		}

		// Exhaustive 53-pair contrast matrix for Gacha Savior themes (4.5:1 text, 3.0:1 active UI components).
		internal static IEnumerable<(string What, Color Text, Color Back, double MinRatio)> ContrastPairsFor(ThemePalette p)
		{
			yield return ("text / back", p.Text, p.Back, 4.5);
			yield return ("text / surface", p.Text, p.Surface, 4.5);
			yield return ("gray / back", p.Gray, p.Back, 4.5);
			yield return ("gray / surface", p.Gray, p.Surface, 4.5);
			yield return ("disabled text / button off", p.DisabledText, p.ButtonOff, 4.5);
			yield return ("disabled text / button", p.DisabledText, p.ButtonBack, 4.5);
			yield return ("heading / back", p.Heading, p.Back, 4.5);
			yield return ("heading / surface", p.Heading, p.Surface, 4.5);
			yield return ("link / back", p.Link, p.Back, 4.5);
			yield return ("link / surface", p.Link, p.Surface, 4.5);
			yield return ("link / menu hover", p.Link, p.MenuHover, 4.5);
			yield return ("ok / back", p.Ok, p.Back, 4.5);
			yield return ("ok / surface", p.Ok, p.Surface, 4.5);
			yield return ("error / back", p.Error, p.Back, 4.5);
			yield return ("error / surface", p.Error, p.Surface, 4.5);
			yield return ("error / menu hover", p.Error, p.MenuHover, 4.5);
			yield return ("error / button", p.Error, p.ButtonBack, 4.5);
			yield return ("hint / back", p.Hint, p.Back, 4.5);
			yield return ("hint / surface", p.Hint, p.Surface, 4.5);
			yield return ("amber / back", p.Amber, p.Back, 4.5);
			yield return ("amber / surface", p.Amber, p.Surface, 4.5);
			yield return ("note / surface", p.Note, p.Surface, 4.5);
			yield return ("menu bar text / menu bar", p.MenuBarText, p.MenuBack, 4.5);
			yield return ("menu bar disabled text / menu bar", p.MenuBarDisabledText, p.MenuBack, 4.5);
			yield return ("menu bar text / menu bar hover", p.MenuBarText, p.MenuBarHover, 4.5);
			yield return ("text / menu drop", p.Text, p.MenuDrop, 4.5);
			yield return ("text / menu hover", p.Text, p.MenuHover, 4.5);
			yield return ("text / button", p.Text, p.ButtonBack, 4.5);
			yield return ("primary text / primary", p.PrimaryText, p.Primary, 4.5);
			yield return ("delete text / delete", p.DeleteText, p.DeleteFill, 4.5);
			yield return ("text / clash", p.Text, p.Clash, 4.5);
			yield return ("text / highlight", p.Text, p.Highlight, 4.5);
			yield return ("badge text / badge back", p.BadgeText, p.BadgeBack, 4.5);
			yield return ("classic panel text / panel", p.ClassicPanelText, p.ClassicPanel, 4.5);
			yield return ("classic panel link / panel", p.ClassicPanelLink, p.ClassicPanel, 4.5);
			yield return ("accent text / accent", p.AccentText, p.Accent, 3.0);
			yield return ("accent text / disabled tick", p.AccentText, p.Disabled, 3.0);
			yield return ("border / back", p.Border, p.Back, 3.0);
			yield return ("border / surface", p.Border, p.Surface, 3.0);
			yield return ("button border / back", p.ButtonBorder, p.Back, 3.0);
			yield return ("button border / button", p.ButtonBorder, p.ButtonBack, 3.0);
			yield return ("control border / back", p.ControlBorder, p.Back, 3.0);
			yield return ("control border / surface", p.ControlBorder, p.Surface, 3.0);
			yield return ("checkbox border / back", p.CheckBorder, p.Back, 3.0);
			yield return ("checkbox border / check back", p.CheckBorder, p.CheckBack, 3.0);
			yield return ("star on / back", p.StarOn, p.Back, 3.0);
			yield return ("star on / surface", p.StarOn, p.Surface, 3.0);
			yield return ("star off / back", p.StarOff, p.Back, 3.0);
			yield return ("star disabled / back", p.StarOnDisabled, p.Back, 3.0);
			yield return ("accent / back", p.Accent, p.Back, 3.0);
			yield return ("accent / button", p.Accent, p.ButtonBack, 3.0);
			yield return ("progress fill / back", p.ProgressFill, p.Back, 3.0);
			yield return ("progress fill / surface", p.ProgressFill, p.Surface, 3.0);
		}

		// ---------------------------------------------------------------- the choice and the Windows setting
		internal static ThemeChoice Stored(int saved, bool hadSettings) =>
			saved >= (int)ThemeChoice.Light && saved <= (int)ThemeChoice.GachaSaviorDark ? (ThemeChoice)saved
			: hadSettings ? ThemeChoice.Light : ThemeChoice.MatchWindows;

		internal static ThemeChoice Choice
		{
			get
			{
				int saved = Properties.Settings.Default.Theme;
				return saved >= (int)ThemeChoice.Light && saved <= (int)ThemeChoice.GachaSaviorDark ? (ThemeChoice)saved : ThemeChoice.Light;
			}
		}

		internal static string MenuText(ThemeChoice choice)
		{
			switch (choice)
			{
				case ThemeChoice.Light: return "Light";
				case ThemeChoice.Dark: return "Dark";
				case ThemeChoice.MatchWindows: return "Match Windows";
				case ThemeChoice.GachaSaviorLight: return "Gacha Savior light";
				case ThemeChoice.GachaSaviorDark: return "Gacha Savior dark";
				default: return "Light";
			}
		}

		// Windows' "Choose your app mode" (Settings → Personalization → Colors). Light when it can't be read.
		internal static Func<bool> WindowsIsDark = ReadWindowsIsDark;

		private static bool ReadWindowsIsDark()
		{
			try
			{
				using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
					return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
			}
			catch (Exception) { return false; }
		}

		internal static bool IsDarkFor(ThemeChoice choice, bool windowsDark) =>
			choice == ThemeChoice.Dark || choice == ThemeChoice.GachaSaviorDark || (choice == ThemeChoice.MatchWindows && windowsDark);

		internal static ThemePalette Resolve(ThemeChoice choice, bool windowsDark)
		{
			switch (choice)
			{
				case ThemeChoice.Dark: return Palettes.WinDark;
				case ThemeChoice.MatchWindows: return windowsDark ? Palettes.WinDark : null;
				case ThemeChoice.GachaSaviorLight: return Palettes.GachaSaviorLight;
				case ThemeChoice.GachaSaviorDark: return Palettes.GachaSaviorDark;
				default: return null;
			}
		}

		private static ThemePalette currentPalette;
		internal static ThemePalette CurrentPalette => currentPalette;
		internal static bool IsDark => currentPalette != null && currentPalette.IsDarkWindow;

		// Raised on the thread that changed it, after CurrentPalette changed.
		internal static event Action Changed;

		// Works out CurrentPalette again (after the setting or the Windows app mode changed).
		internal static void Refresh()
		{
			var now = Resolve(Choice, WindowsIsDark());
			if (ReferenceEquals(now, currentPalette)) return;
			currentPalette = now;
			Logger.Info("Theme: {0} ({1})", now?.Name ?? "Light", MenuText(Choice));
			Changed?.Invoke();
		}

		internal static void Set(ThemeChoice choice)
		{
			var settings = Properties.Settings.Default;
			if (settings.Theme == (int)choice) return;
			settings.Theme = (int)choice;
			settings.Save();
			Refresh();
		}

		private static bool watching;

		// Called once at startup, on the UI thread: follows a change to the Windows app mode while the app runs.
		internal static void Watch()
		{
			currentPalette = Resolve(Choice, WindowsIsDark());
			if (watching) return;
			watching = true;
			var ui = System.Threading.SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
			SystemEvents.UserPreferenceChanged += (s, e) =>
			{
				if (e.Category == UserPreferenceCategory.General) ui.Post(_ => Refresh(), null);
			};
		}

		// ---------------------------------------------------------------- heading markers
		private static readonly ConditionalWeakTable<Control, object> headings = new ConditionalWeakTable<Control, object>();

		internal static void MarkHeading(Control control)
		{
			if (control != null && !headings.TryGetValue(control, out _)) headings.Add(control, new object());
		}

		internal static bool IsHeading(Control control) => control != null && headings.TryGetValue(control, out _);

		internal static Font HeadingFontFor(Control control, Font current)
		{
			var p = PaletteFor(control);
			if (p != null && p.UseGachaFonts && !IsColorsOnly(control))
				return ThemeFonts.Heading(current.Size, current.Unit);
			return current;
		}

		internal static Font ScaleFont(Control control, Font baseFont, float factor)
		{
			var origFamily = baseFont.FontFamily.Name;
			var origStyle = baseFont.Style;
			if (saved.TryGetValue(control, out var s) && s.FontCaptured)
			{
				origFamily = s.OriginalFontFamily;
				origStyle = s.OriginalFontStyle;
			}
			var p = PaletteFor(control);
			if (p != null && p.UseGachaFonts && !IsColorsOnly(control) && origFamily != AdvancedText.StarTextFont)
			{
				float size = baseFont.Size * factor;
				return IsHeading(control)
					? ThemeFonts.Heading(size, baseFont.Unit)
					: ThemeFonts.Body(size, origStyle, baseFont.Unit);
			}
			if (factor == 1 && baseFont.FontFamily.Name == origFamily && baseFont.Style == origStyle) return baseFont;
			return new Font(origFamily, baseFont.Size * factor, origStyle, baseFont.Unit);
		}

		// ---------------------------------------------------------------- attaching windows
		private sealed class Attachment
		{
			internal Func<ThemePalette> Palette;
			internal bool ColorsOnly;
		}

		private static readonly ConditionalWeakTable<Form, Attachment> attached = new ConditionalWeakTable<Form, Attachment>();

		internal static ThemePalette PaletteFor(Control control)
		{
			if (control == null) return null;
			var form = control as Form ?? control.FindForm();
			if (form != null && attached.TryGetValue(form, out var info)) return info.Palette();
			return null;
		}

		private static bool IsColorsOnly(Control control)
		{
			if (control == null) return false;
			var form = control as Form ?? control.FindForm();
			return form != null && attached.TryGetValue(form, out var info) && info.ColorsOnly;
		}

		internal static bool IsDarkFor(Control control) => PaletteFor(control)?.IsDarkWindow == true;

		internal static bool IsThemed(Control control) => PaletteFor(control) != null;

		internal static void Attach(Form form, Action after = null) =>
			Attach(form, () => currentPalette, after, followsLook: false, colorsOnly: false);

		// Classic takes Gacha Savior colours only (keeps Microsoft Sans Serif and layout), and stays light
		// under plain Light, Dark, and Match Windows.
		internal static void AttachClassic(Form form, Action after = null) =>
			Attach(form, () => currentPalette != null && currentPalette.IsGachaSavior ? currentPalette : null, after, followsLook: false, colorsOnly: true);

		// The app's own popups follow the theme while Simple or Advanced is open; while Classic is open they
		// follow Gacha Savior themes and stay light under Light / Dark / Match Windows.
		internal static void AttachPopup(Form form, Action after = null) =>
			Attach(form, () => Properties.Settings.Default.Look != (int)Look.Classic || (currentPalette != null && currentPalette.IsGachaSavior) ? currentPalette : null, after, followsLook: true, colorsOnly: false);

		// 1.10.0 critique fix 4: crisp 1 px gold top hairline under Windows 11 title bar + 1 px footer divider.
		internal static void AttachDialogChrome(Form form, Panel footer = null)
		{
			if (footer != null && !dialogFooters.TryGetValue(footer, out _))
			{
				dialogFooters.Add(footer, new object());
				footer.Paint += (s, e) =>
				{
					var p = PaletteFor(footer);
					if (p == null || !p.IsGachaSavior) return;
					using (var pen = new Pen(p.Border)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
				};
			}
			form.Paint += (s, e) =>
			{
				var p = PaletteFor(form);
				if (p == null || !p.IsGachaSavior) return;
				using (var pen = new Pen(p.MenuBarLine)) e.Graphics.DrawLine(pen, 0, 0, form.Width, 0);
			};
		}

		private static void Attach(Form form, Func<ThemePalette> palette, Action after, bool followsLook, bool colorsOnly)
		{
			if (attached.TryGetValue(form, out _)) return;
			attached.Add(form, new Attachment { Palette = palette, ColorsOnly = colorsOnly });
			void Recolour()
			{
				if (form.IsDisposed) return;
				var p = palette();
				Apply(form, p, colorsOnly);
				after?.Invoke();
				if (form.IsHandleCreated) form.PerformLayout();
				(form as IZoomed)?.Zoomed(Zoom.Current(form));
			}
			Action changed = () =>
			{
				if (form.IsDisposed) return;
				if (form.IsHandleCreated && form.InvokeRequired) form.BeginInvoke((MethodInvoker)Recolour);
				else Recolour();
			};
			Changed += changed;
			form.Disposed += (s, e) => Changed -= changed;
			if (followsLook)
			{
				System.ComponentModel.PropertyChangedEventHandler look = (s, e) => { if (e.PropertyName == "Look") changed(); };
				Properties.Settings.Default.PropertyChanged += look;
				form.Disposed += (s, e) => Properties.Settings.Default.PropertyChanged -= look;
			}
			form.HandleCreated += (s, e) => TitleBar(form, palette());
			if (palette() != null) Recolour();
		}

		// ---------------------------------------------------------------- recolouring & fonts
		private sealed class Saved
		{
			internal readonly Dictionary<string, (Color Original, Color Applied)> Colours = new Dictionary<string, (Color, Color)>();
			internal FlatStyle? ButtonStyle;
			internal bool ButtonVisualBack;
			internal Color ButtonBorder;
			internal int ButtonBorderSize;
			internal Color ButtonHover, ButtonDown;
			internal bool Hooked;
			internal bool FontCaptured;
			internal bool HadOwnFont;
			internal string OriginalFontFamily;
			internal FontStyle OriginalFontStyle;
			internal ThemePalette AppliedPalette;
		}
		private static readonly ConditionalWeakTable<Control, Saved> saved = new ConditionalWeakTable<Control, Saved>();
		[ThreadStatic] private static bool applying;

		private static bool linkGreyKnown;

		internal static void Apply(Control control, bool dark) => Apply(control, dark ? Palettes.WinDark : null, colorsOnly: false);

		internal static void Apply(Control control, ThemePalette palette, bool colorsOnly = false)
		{
			if (palette != null && !linkGreyKnown)
			{
				linkGreyKnown = true;
				using (var plain = new LinkLabel()) _ = plain.DisabledLinkColor;
			}
			bool was = applying;
			applying = true;
			try
			{
				// Capture original font inheritance before changing parent.Font.
				if (!colorsOnly) CaptureFonts(control, isRoot: control is Form);
				// Always restore original light state first when clearing or switching between palettes.
				var s = saved.GetValue(control, _ => new Saved());
				if (s.AppliedPalette != null && !ReferenceEquals(s.AppliedPalette, palette))
					RestoreRecursive(control, colorsOnly);
				ApplyRecursive(control, palette, colorsOnly, isRoot: control is Form);
			}
			finally { applying = was; }
			if (!was) control.Invalidate(true);
		}

		private static void CaptureFonts(Control c, bool isRoot)
		{
			var s = saved.GetValue(c, _ => new Saved());
			if (!s.FontCaptured)
			{
				s.FontCaptured = true;
				s.HadOwnFont = isRoot || c is ToolStrip || c.Parent == null || !c.Font.Equals(c.Parent.Font) || IsHeading(c);
				s.OriginalFontFamily = c.Font.FontFamily.Name;
				s.OriginalFontStyle = c.Font.Style;
			}
			foreach (Control child in c.Controls) CaptureFonts(child, isRoot: false);
		}

		private static void RestoreRecursive(Control c, bool colorsOnly)
		{
			if (saved.TryGetValue(c, out var s))
			{
				foreach (var kv in s.Colours.ToList()) Set(c, kv.Key, kv.Value.Original);
				s.Colours.Clear();
				if (c is Button button && s.ButtonStyle is FlatStyle style)
				{
					button.FlatStyle = style;
					button.UseVisualStyleBackColor = s.ButtonVisualBack;
					button.FlatAppearance.BorderColor = s.ButtonBorder;
					button.FlatAppearance.BorderSize = s.ButtonBorderSize;
					button.FlatAppearance.MouseOverBackColor = s.ButtonHover;
					button.FlatAppearance.MouseDownBackColor = s.ButtonDown;
					s.ButtonStyle = null;
				}
				if (!colorsOnly && s.FontCaptured && s.HadOwnFont && s.AppliedPalette != null && s.AppliedPalette.UseGachaFonts && s.OriginalFontFamily != AdvancedText.StarTextFont)
				{
					try
					{
						var restored = new Font(s.OriginalFontFamily, c.Font.Size, s.OriginalFontStyle, c.Font.Unit);
						if (!c.Font.Equals(restored)) c.Font = restored;
					}
					catch (ArgumentException) { }
				}
				s.AppliedPalette = null;
			}
			foreach (Control child in c.Controls) RestoreRecursive(child, colorsOnly);
		}

		private static void ApplyRecursive(Control c, ThemePalette palette, bool colorsOnly, bool isRoot)
		{
			ApplyOne(c, palette, colorsOnly, isRoot);
			foreach (Control child in c.Controls) ApplyRecursive(child, palette, colorsOnly, isRoot: false);
		}

		private static void ApplyOne(Control c, ThemePalette p, bool colorsOnly, bool isRoot)
		{
			var s = saved.GetValue(c, _ => new Saved());
			if (!s.Hooked)
			{
				s.Hooked = true;
				c.BackColorChanged += (o, e) => ColourSetLater(c, "BackColor");
				c.ForeColorChanged += (o, e) => ColourSetLater(c, "ForeColor");
				c.ControlAdded += (o, e) =>
				{
					var active = PaletteFor(c);
					if (active != null) Apply(e.Control, active, IsColorsOnly(c));
				};
				c.HandleCreated += (o, e) => WindowsStyle(c, PaletteFor(c));
				if (c is Button button && button.Image == null && button.BackgroundImage == null)
					c.Paint += (o, e) => { var active = PaletteFor(c); if (!c.Enabled && active != null) Greyed.PaintButton(button, e.Graphics, active); };
				else if (c is LinkLabel link)
					c.Paint += (o, e) => { var active = PaletteFor(c); if (!c.Enabled && active != null) Greyed.PaintLabel(link, e.Graphics, active); };
				else if (c is Label label && !(c is ThemedLabel) && label.Image == null)
					c.Paint += (o, e) => { var active = PaletteFor(c); if (!c.Enabled && active != null) Greyed.PaintLabel(label, e.Graphics, active); };
			}
			if (c is ThemedRadioButton round) round.Refit();

			if (c is Form form) TitleBar(form, p);

			if (p != null)
			{
				if (c is ProgressBar bar)
				{
					SetSaved(c, s, "BackColor", Color.Empty, p.Surface);
					SetSaved(c, s, "ForeColor", bar.ForeColor, p.ProgressFill);
				}
				else
				{
					Swap(c, s, p, "BackColor");
					Swap(c, s, p, "ForeColor");
				}
				if (c is LinkLabel)
					foreach (var prop in new[] { "LinkColor", "ActiveLinkColor", "VisitedLinkColor", "DisabledLinkColor" }) Swap(c, s, p, prop);
				if (c is Button button && button.FlatStyle != FlatStyle.Flat)
				{
					s.ButtonStyle = button.FlatStyle;
					s.ButtonVisualBack = button.UseVisualStyleBackColor;
					s.ButtonBorder = button.FlatAppearance.BorderColor;
					s.ButtonBorderSize = button.FlatAppearance.BorderSize;
					s.ButtonHover = button.FlatAppearance.MouseOverBackColor;
					s.ButtonDown = button.FlatAppearance.MouseDownBackColor;
					button.FlatStyle = FlatStyle.Flat;
					button.FlatAppearance.BorderColor = p.ButtonBorder;
					if (p.IsGachaSavior)
					{
						button.FlatAppearance.MouseOverBackColor = p.MenuHover;
						button.FlatAppearance.MouseDownBackColor = p.Surface;
					}
					SetSaved(c, s, "BackColor", s.Colours.TryGetValue("BackColor", out var b) ? b.Original : Color.Empty, p.ButtonBack);
				}
				if (!colorsOnly && p.UseGachaFonts && s.FontCaptured && s.HadOwnFont && s.OriginalFontFamily != AdvancedText.StarTextFont)
				{
					var target = IsHeading(c)
						? ThemeFonts.Heading(c.Font.Size, c.Font.Unit)
						: ThemeFonts.Body(c.Font.Size, s.OriginalFontStyle, c.Font.Unit);
					if (!c.Font.Equals(target)) c.Font = target;
				}
				s.AppliedPalette = p;
			}
			else
			{
				s.AppliedPalette = null;
			}

			if (c is ToolStrip strip) Menus(strip, p);
			WindowsStyle(c, p);
		}

		private static void Swap(Control c, Saved s, ThemePalette p, string property)
		{
			var now = Get(c, property);
			var mapped = property == "BackColor" ? MapBack(p, now, c) : MapFore(p, now, c);
			if (mapped is Color m) SetSaved(c, s, property, now, m);
		}

		private static void SetSaved(Control c, Saved s, string property, Color original, Color mapped)
		{
			if (!s.Colours.ContainsKey(property)) s.Colours[property] = (original, mapped);
			else s.Colours[property] = (s.Colours[property].Original, mapped);
			Set(c, property, mapped);
		}

		private static void ColourSetLater(Control c, string property)
		{
			var p = PaletteFor(c);
			if (applying || p == null || !saved.TryGetValue(c, out var s)) return;
			var now = Get(c, property);
			var mapped = property == "BackColor" ? MapBack(p, now, c) : MapFore(p, now, c);
			bool was = applying;
			applying = true;
			try
			{
				if (mapped is Color m) { s.Colours[property] = (now, m); Set(c, property, m); }
				else if (s.Colours.TryGetValue(property, out var known) && known.Applied.ToArgb() != now.ToArgb()) s.Colours.Remove(property);
			}
			finally { applying = was; }
		}

		private static Color Get(Control c, string property)
		{
			switch (property)
			{
				case "BackColor": return c.BackColor;
				case "ForeColor": return c.ForeColor;
				case "LinkColor": return ((LinkLabel)c).LinkColor;
				case "ActiveLinkColor": return ((LinkLabel)c).ActiveLinkColor;
				case "VisitedLinkColor": return ((LinkLabel)c).VisitedLinkColor;
				case "DisabledLinkColor": return ((LinkLabel)c).DisabledLinkColor;
				default: throw new ArgumentException(property);
			}
		}

		private static void Set(Control c, string property, Color value)
		{
			switch (property)
			{
				case "BackColor": c.BackColor = value; break;
				case "ForeColor": c.ForeColor = value; break;
				case "LinkColor": ((LinkLabel)c).LinkColor = value; break;
				case "ActiveLinkColor": ((LinkLabel)c).ActiveLinkColor = value; break;
				case "VisitedLinkColor": ((LinkLabel)c).VisitedLinkColor = value; break;
				case "DisabledLinkColor": ((LinkLabel)c).DisabledLinkColor = value; break;
			}
		}

		// ---------------------------------------------------------------- menus
		private static readonly Dictionary<ThemePalette, ZoomMenuRenderer> menuRenderers = new Dictionary<ThemePalette, ZoomMenuRenderer>();

		internal static ZoomMenuRenderer MenusFor(ThemePalette palette)
		{
			if (!menuRenderers.TryGetValue(palette, out var r))
			{
				r = new ZoomMenuRenderer(palette);
				menuRenderers[palette] = r;
			}
			return r;
		}

		internal static ToolStripRenderer DarkMenus => MenusFor(Palettes.WinDark);

		private static void Menus(ToolStrip strip, ThemePalette p)
		{
			if (p != null)
			{
				if (strip.RenderMode == ToolStripRenderMode.ManagerRenderMode) strip.RenderMode = ToolStripRenderMode.System;
				strip.Renderer = MenusFor(p);
				bool topLevel = strip is MenuStrip;
				strip.BackColor = topLevel ? p.MenuBack : p.MenuDrop;
				strip.ForeColor = topLevel ? p.MenuBarText : p.Text;
			}
			else
			{
				strip.RenderMode = ToolStripRenderMode.ManagerRenderMode;
				strip.ResetBackColor();
				strip.ResetForeColor();
			}
			foreach (ToolStripItem item in strip.Items) MenuItem(item, p);
		}

		private static void MenuItem(ToolStripItem item, ThemePalette p)
		{
			if (item is ToolStripControlHost host)
			{
				var box = host.Control;
				box.BackColor = p != null ? p.Surface : SystemColors.Window;
				box.ForeColor = p != null ? p.Text : SystemColors.WindowText;
			}
			if (item is ToolStripDropDownItem drop)
			{
				Menus(drop.DropDown, p);
				if (drop.HasDropDownItems)
					foreach (ToolStripItem child in drop.DropDownItems) MenuItem(child, p);
			}
		}

		// ---------------------------------------------------------------- tooltips
		internal static void Register(ToolTip tip, Control owner)
		{
			bool animate = tip.UseAnimation, fade = tip.UseFading;
			Color lightBack = tip.BackColor, lightFore = tip.ForeColor;
			void Show()
			{
				var p = PaletteFor(owner);
				bool themed = p != null;
				tip.OwnerDraw = themed;
				tip.BackColor = themed ? p.MenuDrop : lightBack;
				tip.ForeColor = themed ? p.Text : lightFore;
			}
			void Follow()
			{
				var p = PaletteFor(owner);
				bool dark = p != null && p.IsDarkWindow;
				tip.UseAnimation = !dark && animate;
				tip.UseFading = !dark && fade;
				Show();
			}
			tip.Draw += (s, e) =>
			{
				var p = PaletteFor(owner) ?? Palettes.WinDark;
				using (var back = new SolidBrush(p.MenuDrop)) e.Graphics.FillRectangle(back, e.Bounds);
				using (var border = new Pen(p.ButtonBorder)) e.Graphics.DrawRectangle(border, new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1));
				const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
				var size = TextRenderer.MeasureText(e.Graphics, e.ToolTipText, e.Font, Size.Empty, flags);
				var at = new Point(e.Bounds.X + Math.Max(2, Math.Min(5, (e.Bounds.Width - size.Width) / 2)), e.Bounds.Y + Math.Max(1, (e.Bounds.Height - size.Height) / 2));
				TextRenderer.DrawText(e.Graphics, e.ToolTipText, e.Font, at, p.Text, flags);
			};
			tip.Popup += (s, e) => Show();
			Changed += Follow;
			owner.Disposed += (s, e) => Changed -= Follow;
			owner.HandleCreated += (s, e) => Follow();
			Follow();
		}

		// 1.10.2 (mockup "stop-on-input", 1A / 5A): the menus' own tooltips follow the window's theme like its other ones.
		// Windows Forms gives the menu bar and each drop-down a ToolTip of its own, which isn't public; without it that
		// menu's tips stay as Windows draws them. Called once the window's menus are built.
		internal static void RegisterMenus(ToolStrip strip, Form owner)
		{
			if (MenuTip(strip) is ToolTip tip) Register(tip, owner);
			foreach (var item in strip.Items.OfType<ToolStripDropDownItem>())
				if (item.HasDropDownItems) RegisterMenus(item.DropDown, owner);
		}

		internal static ToolTip MenuTip(ToolStrip strip) =>
			typeof(ToolStrip).GetProperty("ToolTip", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(strip) as ToolTip;

		// Win32 theme name for a control's Windows-drawn parts (scrollbars, spin arrows, text/combo borders).
		// NumericUpDown's child controls (UpDownButtons, UpDownEdit) create their handles after the parent's
		// HandleCreated fires, so matching c.Parent is NumericUpDown ensures they get styled on first creation.
		internal static string WindowsThemeFor(Control c)
		{
			if (c is NumericUpDown || c.Parent is NumericUpDown || c is ListBox || c is ScrollableControl && ((ScrollableControl)c).AutoScroll) return "DarkMode_Explorer";
			if (c is TextBoxBase box) return box.Multiline ? "DarkMode_Explorer" : "DarkMode_CFD";
			if (c is ComboBox) return "DarkMode_CFD";
			return null;
		}

		// ---------------------------------------------------------------- what Windows draws
		private static void WindowsStyle(Control c, ThemePalette p)
		{
			if (!c.IsHandleCreated) return;
			bool dark = p != null && p.IsDarkWindow;
			if (c is ProgressBar)
			{
				SetWindowTheme(c.Handle, p != null ? "" : null, p != null ? "" : null);
				return;
			}
			string style = WindowsThemeFor(c);
			if (style == null) return;
			try
			{
				if (dark) SetWindowTheme(c.Handle, style, null);
				else SetWindowTheme(c.Handle, null, null);
			}
			catch (Exception) { }
			if (c is NumericUpDown updown)
				foreach (Control part in updown.Controls) if (part.IsHandleCreated) SetWindowTheme(part.Handle, dark ? "DarkMode_Explorer" : null, null);
		}

		private const int
			DWMWA_USE_IMMERSIVE_DARK_MODE = 20,
			DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19,
			DWMWA_CAPTION_COLOR = 35,
			DWMWA_TEXT_COLOR = 36,
			DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF);

		// Windows 10 20H1+ (19 on earlier Win10 builds); DWMWA_CAPTION_COLOR/TEXT_COLOR (35, 36) are Windows 11 only
		// and safely ignored on Windows 10.
		private static void TitleBar(Form form, ThemePalette p)
		{
			if (!form.IsHandleCreated) return;
			try
			{
				int cap = p != null && p.UseCustomTitleBar ? ColorTranslator.ToWin32(p.CaptionBack) : DWMWA_COLOR_DEFAULT;
				int txt = p != null && p.UseCustomTitleBar ? ColorTranslator.ToWin32(p.CaptionText) : DWMWA_COLOR_DEFAULT;
				bool captionApplied = DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref cap, sizeof(int)) == 0;
				DwmSetWindowAttribute(form.Handle, DWMWA_TEXT_COLOR, ref txt, sizeof(int));
				// On Windows 11, setting immersive dark mode when a dark custom caption is accepted keeps
				// minimize/maximize/close glyphs light on dark espresso; Windows 10 ignores attr 35 and keeps light chrome.
				int dark = (p != null && p.IsDarkWindow) || (captionApplied && p != null && p.UseCustomTitleBar && p.CaptionBack.GetBrightness() < 0.5f) ? 1 : 0;
				if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)) != 0)
					DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref dark, sizeof(int));
				SetWindowPos(form.Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
			}
			catch (Exception) { }
		}

		private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;

		[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
		private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

		[DllImport("dwmapi.dll")]
		private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

		[DllImport("user32.dll")]
		private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
	}
}
