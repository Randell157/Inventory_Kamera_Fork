using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace InventoryKamera
{
	internal enum ThemeChoice { Light = 0, Dark = 1, MatchWindows = 2 }

	// 1.8.0 step 5 (mockup "dark-mode", palette A "Windows grey"): dark mode for Simple, Advanced and the app's
	// own windows (Updates, the update prompt, Update Executables). Classic keeps its own look in both themes,
	// and Windows' message boxes and folder picker stay as Windows draws them.
	//
	// How it works: a themed window is attached once. In dark, each control's colours that are one of the
	// light colours below are swapped for their dark partner, and the light one is remembered so Light puts
	// it back. Colours the code sets later (the status, the Scan button, a name clash) are swapped the same
	// way as they're set. The parts Windows draws light whatever the colours say are drawn by the app:
	// check boxes (ZoomCheckBox), round buttons (ThemedRadioButton), group borders (ThemedGroupBox), menus
	// (ZoomMenuRenderer with DarkMenuColors), tooltips (owner-drawn) and the title bar (Windows' own dark
	// title bar). Text boxes, drop-downs and scrollbars use Windows' built-in dark style.
	internal static class Theme
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		// ---------------------------------------------------------------- the palette (dark partners)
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

		// Light colours used for text and lines, each with its dark partner.
		private static readonly (Color Light, Color Dark)[] ForePairs =
		{
			(SystemColors.ControlText, Dark.Text), (Color.Black, Dark.Text),
			(SystemColors.WindowText, Dark.Text),
			(SystemColors.GrayText, Dark.Gray),
			(Color.FromArgb(0, 110, 0), Dark.Ok),              // UserInterface.OkColor, UpdatesForm.Green
			(Color.FromArgb(192, 0, 0), Dark.Error),           // UserInterface.ErrorColor, UpdatesForm.Red
			(Color.FromArgb(0, 103, 192), Dark.Link),          // links, "Ready", the Change links
			(Color.FromArgb(0, 84, 166), Dark.Hint),           // UserInterface.HintColor
			(Color.FromArgb(146, 64, 14), Dark.Amber),         // UserInterface.PreparingColor
			(Color.FromArgb(31, 58, 110), Dark.Heading),
			(Color.FromArgb(0, 51, 153), Dark.Heading),
			(Color.FromArgb(51, 51, 51), Dark.Note),
			(Color.FromArgb(0, 0, 255), Dark.Link),            // a link label's own colours (Windows' link blue,
			(Color.FromArgb(128, 0, 128), Dark.Link),          // visited purple, active red)
			(Color.FromArgb(255, 0, 0), Dark.Error),
			(Color.FromArgb(133, 133, 133), Dark.Gray),        // a link label's greyed colour
		};

		// Light backgrounds, each with its dark partner.
		private static readonly (Color Light, Color Dark)[] BackPairs =
		{
			(SystemColors.Control, Dark.Back), (Color.FromArgb(240, 240, 240), Dark.Back), (SystemColors.Menu, Dark.Back),
			(SystemColors.Window, Dark.Surface), (Color.White, Dark.Surface), (Color.FromArgb(251, 251, 251), Dark.Surface),
			(Color.FromArgb(234, 230, 230), Dark.Surface),
			(Color.FromArgb(220, 220, 220), Dark.ButtonOff),   // the greyed Scan and Update buttons
			(Color.Yellow, Dark.Clash),
			(Color.FromArgb(229, 240, 251), Dark.Highlight),
		};

		internal static Color? DarkFore(Color light) => Find(ForePairs, light);

		internal static Color? DarkBack(Color light, Control control)
		{
			// A text box's read-only grey is still a box to read from.
			if (control is TextBoxBase && (Same(light, SystemColors.Control) || Same(light, Color.FromArgb(240, 240, 240)))) return Dark.Surface;
			return Find(BackPairs, light);
		}

		private static Color? Find((Color Light, Color Dark)[] pairs, Color c)
		{
			if (c.IsEmpty || c.A < 255) return null;
			foreach (var (light, dark) in pairs) if (Same(c, light)) return dark;
			return null;
		}

		private static bool Same(Color a, Color b) => a.ToArgb() == b.ToArgb();

		// Every pair the tests check for contrast: (what, text, background).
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

		internal static IEnumerable<Color> LightColours => ForePairs.Select(p => p.Light).Concat(BackPairs.Select(p => p.Light));

		// ---------------------------------------------------------------- the choice and the Windows setting
		internal static ThemeChoice Stored(int saved, bool hadSettings) =>
			saved >= (int)ThemeChoice.Light && saved <= (int)ThemeChoice.MatchWindows ? (ThemeChoice)saved
			: hadSettings ? ThemeChoice.Light : ThemeChoice.MatchWindows;

		internal static ThemeChoice Choice
		{
			get
			{
				int saved = Properties.Settings.Default.Theme;
				return saved >= 0 && saved <= 2 ? (ThemeChoice)saved : ThemeChoice.Light;
			}
		}

		internal static string MenuText(ThemeChoice choice) => choice == ThemeChoice.MatchWindows ? "Match Windows" : choice.ToString();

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
			choice == ThemeChoice.Dark || (choice == ThemeChoice.MatchWindows && windowsDark);

		private static bool isDark;
		internal static bool IsDark => isDark;

		// Raised on the thread that changed it, after IsDark changed.
		internal static event Action Changed;

		// Works out IsDark again (after the setting or the Windows app mode changed).
		internal static void Refresh()
		{
			bool now = IsDarkFor(Choice, WindowsIsDark());
			if (now == isDark) return;
			isDark = now;
			Logger.Info("Theme: {0} ({1})", now ? "dark" : "light", MenuText(Choice));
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
			isDark = IsDarkFor(Choice, WindowsIsDark());
			if (watching) return;
			watching = true;
			// Windows tells on its own thread; the windows are recoloured on the UI thread.
			var ui = System.Threading.SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
			SystemEvents.UserPreferenceChanged += (s, e) =>
			{
				if (e.Category == UserPreferenceCategory.General) ui.Post(_ => Refresh(), null);
			};
		}

		// ---------------------------------------------------------------- attaching windows
		// Each attached window, with whether it follows the theme right now (a popup doesn't while Classic is open).
		private static readonly ConditionalWeakTable<Form, Func<bool>> attached = new ConditionalWeakTable<Form, Func<bool>>();

		// True when this control's window follows the theme and the theme is dark.
		internal static bool IsDarkFor(Control control)
		{
			if (!isDark || control == null) return false;
			var form = control as Form ?? control.FindForm();
			return form != null && attached.TryGetValue(form, out var follows) && follows();
		}

		// Colours a window now and whenever the theme changes. "after" runs after each recolouring (for
		// colours a window works out itself, such as the Scan button).
		internal static void Attach(Form form, Action after = null) => Attach(form, () => true, after, followsLook: false);

		// The app's own popups follow the theme while Simple or Advanced is open; while Classic is open they're
		// light like Classic, also one that stays open across a switch of look.
		internal static void AttachPopup(Form form) =>
			Attach(form, () => Properties.Settings.Default.Look != (int)Look.Classic, null, followsLook: true);

		private static void Attach(Form form, Func<bool> follows, Action after, bool followsLook)
		{
			if (attached.TryGetValue(form, out _)) return;
			attached.Add(form, follows);
			bool Dark() => isDark && follows();
			void Recolour()
			{
				if (form.IsDisposed) return;
				Apply(form, Dark());
				after?.Invoke();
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
			form.HandleCreated += (s, e) => TitleBar(form, Dark());
			if (Dark()) Recolour();
		}

		// ---------------------------------------------------------------- recolouring
		private sealed class Saved
		{
			internal readonly Dictionary<string, (Color Original, Color Applied)> Colours = new Dictionary<string, (Color, Color)>();
			internal FlatStyle? ButtonStyle;
			internal bool ButtonVisualBack;
			internal Color ButtonBorder;
			internal bool Hooked;
		}
		private static readonly ConditionalWeakTable<Control, Saved> saved = new ConditionalWeakTable<Control, Saved>();
		[ThreadStatic] private static bool applying;

		private static bool linkGreyKnown;

		internal static void Apply(Control control, bool dark)
		{
			// 1.10.0: Windows Forms works out the greyed link colour once for the whole app (LinkLabel's static
			// iedisabledLinkColor), from the background of the first link asked. Asked first here, the link's
			// background was already dark, and every link in the app, light ones too, got a near-black greyed
			// colour. So a plain light link is asked first.
			if (dark && !linkGreyKnown)
			{
				linkGreyKnown = true;
				using (var plain = new LinkLabel()) _ = plain.DisabledLinkColor;
			}
			bool was = applying;
			applying = true;
			try
			{
				ApplyOne(control, dark);
				foreach (Control child in control.Controls) Apply(child, dark);
			}
			finally { applying = was; }
			if (!was) control.Invalidate(true);
		}

		private static void ApplyOne(Control c, bool dark)
		{
			var s = saved.GetValue(c, _ => new Saved());
			if (!s.Hooked)
			{
				s.Hooked = true;
				c.BackColorChanged += (o, e) => ColourSetLater(c, "BackColor");
				c.ForeColorChanged += (o, e) => ColourSetLater(c, "ForeColor");
				c.ControlAdded += (o, e) => { if (IsDarkFor(c)) Apply(e.Control, true); };
				c.HandleCreated += (o, e) => WindowsStyle(c, IsDarkFor(c));
				// Greyed buttons and links: drawn over in plain grey (Greyed) while dark.
				if (c is Button button && button.Image == null && button.BackgroundImage == null)
					c.Paint += (o, e) => { if (!c.Enabled && IsDarkFor(c)) Greyed.PaintButton(button, e.Graphics); };
				else if (c is LinkLabel link)
					c.Paint += (o, e) => { if (!c.Enabled && IsDarkFor(c)) Greyed.PaintLabel(link, e.Graphics); };
			}
			if (c is ThemedRadioButton round) round.Refit();

			if (c is Form form) TitleBar(form, dark);

			if (dark)
			{
				Swap(c, s, "BackColor");
				Swap(c, s, "ForeColor");
				if (c is LinkLabel)
					foreach (var p in new[] { "LinkColor", "ActiveLinkColor", "VisitedLinkColor", "DisabledLinkColor" }) Swap(c, s, p);
				if (c is ProgressBar bar) SetSaved(c, s, "ForeColor", bar.ForeColor, Dark.Accent);
				if (c is Button button && button.FlatStyle != FlatStyle.Flat)
				{
					s.ButtonStyle = button.FlatStyle;
					s.ButtonVisualBack = button.UseVisualStyleBackColor;
					s.ButtonBorder = button.FlatAppearance.BorderColor;
					button.FlatStyle = FlatStyle.Flat;
					button.FlatAppearance.BorderColor = Dark.ButtonBorder;
					// A plain button takes its window's colour; Empty puts that back in Light.
					SetSaved(c, s, "BackColor", s.Colours.TryGetValue("BackColor", out var b) ? b.Original : Color.Empty, Dark.ButtonBack);
				}
			}
			else
			{
				foreach (var kv in s.Colours.ToList()) Set(c, kv.Key, kv.Value.Original);
				s.Colours.Clear();
				if (c is Button button && s.ButtonStyle is FlatStyle style)
				{
					button.FlatStyle = style;
					button.UseVisualStyleBackColor = s.ButtonVisualBack;
					button.FlatAppearance.BorderColor = s.ButtonBorder;
					s.ButtonStyle = null;
				}
			}
			if (c is ToolStrip strip) Menus(strip, dark);
			WindowsStyle(c, dark);
		}

		private static void Swap(Control c, Saved s, string property)
		{
			var now = Get(c, property);
			var dark = property == "BackColor" ? DarkBack(now, c) : DarkFore(now);
			if (dark is Color d) SetSaved(c, s, property, now, d);
		}

		private static void SetSaved(Control c, Saved s, string property, Color original, Color dark)
		{
			if (!s.Colours.ContainsKey(property)) s.Colours[property] = (original, dark);
			else s.Colours[property] = (s.Colours[property].Original, dark);
			Set(c, property, dark);
		}

		// The code set a colour while the window is dark: swap it if it's a light one; forget the saved light
		// colour if the code chose a new colour of its own.
		private static void ColourSetLater(Control c, string property)
		{
			if (applying || !IsDarkFor(c) || !saved.TryGetValue(c, out var s)) return;
			var now = Get(c, property);
			var dark = property == "BackColor" ? DarkBack(now, c) : DarkFore(now);
			bool was = applying;
			applying = true;
			try
			{
				if (dark is Color d) { s.Colours[property] = (now, d); Set(c, property, d); }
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
		private static ZoomMenuRenderer darkMenus;
		internal static ToolStripRenderer DarkMenus => darkMenus ?? (darkMenus = new ZoomMenuRenderer(dark: true));

		private static void Menus(ToolStrip strip, bool dark)
		{
			if (dark)
			{
				// Setting the renderer it last had does nothing after Light, so let go of it first.
				if (strip.RenderMode == ToolStripRenderMode.ManagerRenderMode) strip.RenderMode = ToolStripRenderMode.System;
				strip.Renderer = DarkMenus;
			}
			else strip.RenderMode = ToolStripRenderMode.ManagerRenderMode;   // back to the app's light renderer
			foreach (ToolStripItem item in strip.Items) MenuItem(item, dark);
		}

		private static void MenuItem(ToolStripItem item, bool dark)
		{
			if (item is ToolStripControlHost host)
			{
				// The key boxes in Options: a text box inside the menu.
				var box = host.Control;
				box.BackColor = dark ? Dark.Surface : SystemColors.Window;
				box.ForeColor = dark ? Dark.Text : SystemColors.WindowText;
			}
			if (item is ToolStripDropDownItem drop)
			{
				Menus(drop.DropDown, dark);
				if (!drop.HasDropDownItems) return;
			}
		}

		// ---------------------------------------------------------------- tooltips
		// Windows draws tooltips light; a registered one is drawn by the app while its window is dark.
		// 1.9.1: Windows fades a tooltip in, and draws the fade's frames itself, in its light style; the app's
		// dark drawing came only once the fade ended. So every dark tooltip flashed white first, most of all
		// the scan speed list's, which shows a new one for each choice pointed at. A dark tooltip appears at
		// once, on a dark background; a light one keeps Windows' fade.
		internal static void Register(ToolTip tip, Control owner)
		{
			bool animate = tip.UseAnimation, fade = tip.UseFading;
			Color lightBack = tip.BackColor, lightFore = tip.ForeColor;
			// Just before a tip shows: only what is safe then (changing the fade remakes the tip's window).
			void Show()
			{
				bool dark = IsDarkFor(owner);
				tip.OwnerDraw = dark;
				tip.BackColor = dark ? Dark.Surface : lightBack;
				tip.ForeColor = dark ? Dark.Text : lightFore;
			}
			// When the theme changes, when the owner's window is made, and once now.
			void Follow()
			{
				bool dark = IsDarkFor(owner);
				tip.UseAnimation = !dark && animate;
				tip.UseFading = !dark && fade;
				Show();
			}
			tip.Draw += (s, e) =>
			{
				using (var back = new SolidBrush(Dark.Surface)) e.Graphics.FillRectangle(back, e.Bounds);
				using (var border = new Pen(Dark.ButtonBorder)) e.Graphics.DrawRectangle(border, new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1));
				// Windows sized the tip for its own text margins; the text keeps its own line breaks (no wrapping, so
				// a line never moves) and sits in the middle of the height Windows gave.
				const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
				var size = TextRenderer.MeasureText(e.Graphics, e.ToolTipText, e.Font, Size.Empty, flags);
				var at = new Point(e.Bounds.X + Math.Max(2, Math.Min(5, (e.Bounds.Width - size.Width) / 2)), e.Bounds.Y + Math.Max(1, (e.Bounds.Height - size.Height) / 2));
				TextRenderer.DrawText(e.Graphics, e.ToolTipText, e.Font, at, Dark.Text, flags);
			};
			tip.Popup += (s, e) => Show();
			Changed += Follow;
			owner.Disposed += (s, e) => Changed -= Follow;
			// A window registers its tips before Attach themes it, so it isn't dark yet here; by the time its
			// window is made (as it is first shown) it is. Not followed: a popup's darkness changing with the look
			// (AttachPopup); no popup registers a tip, so one that does needs that too.
			owner.HandleCreated += (s, e) => Follow();
			Follow();
		}

		// ---------------------------------------------------------------- what Windows draws
		private static void WindowsStyle(Control c, bool dark)
		{
			if (!c.IsHandleCreated) return;   // done when the handle is made
			string style = null;
			if (c is TextBoxBase box) style = box.Multiline ? "DarkMode_Explorer" : "DarkMode_CFD";
			else if (c is ComboBox) style = "DarkMode_CFD";
			else if (c is NumericUpDown || c is ListBox || c is ScrollableControl && ((ScrollableControl)c).AutoScroll) style = "DarkMode_Explorer";
			else if (c is ProgressBar) { SetWindowTheme(c.Handle, dark ? "" : null, dark ? "" : null); return; }   // unthemed, so its colours apply
			if (style == null) return;
			try
			{
				if (dark) SetWindowTheme(c.Handle, style, null);
				else SetWindowTheme(c.Handle, null, null);
			}
			catch (Exception) { }   // older Windows: left light
			if (c is NumericUpDown updown)
				foreach (Control part in updown.Controls) if (part.IsHandleCreated) SetWindowTheme(part.Handle, dark ? "DarkMode_Explorer" : null, null);
		}

		private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;

		// Windows 10 20H1 and later (19 on earlier Windows 10 builds); nothing on older Windows.
		private static void TitleBar(Form form, bool dark)
		{
			if (!form.IsHandleCreated) return;
			int on = dark ? 1 : 0;
			try
			{
				if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
					DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));
				// Windows repaints the title bar on the next frame change.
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
