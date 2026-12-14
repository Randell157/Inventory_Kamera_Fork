using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using WindowsInput.Native;
using static InventoryKamera.ArchiveWalker;

namespace InventoryKamera
{
	// 1.9.0 step 5: the currency pass, run last in a scan. From the Paimon menu: Esc to the open world, F3 for
	// the Wish screen, read the banner that opens (the game reopens the one last viewed), press Q until the other
	// kind shows (Standard ↔ event), read again, then Esc back to the Paimon menu. Never throws for a screen it
	// doesn't recognise: it logs, saves a screenshot in logging\currency, and returns what it has.
	internal static class WishPass
	{
		private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

		internal const VirtualKeyCode WishKey = VirtualKeyCode.F3;          // the game's default; fixed (your pick)
		internal const VirtualKeyCode PreviousBannerKey = VirtualKeyCode.VK_Q;
		internal const int OpenLimitMs = 5000;   // the Wish screen fades in; the first open after login is slower
		internal const int SettleMs = 400;       // after the label shows, the numbers finish drawing
		internal const int MaxBannerPresses = 8; // there are 4-6 banners; Q wraps round

		internal sealed class Result
		{
			internal readonly Currency Currency = new Currency();
			internal bool Opened, OtherBannerFound, BackOnMenu;
			internal readonly List<string> Problems = new List<string>();   // each one becomes a UI error
		}

		internal static Result Run(Game game, Action<string> status = null)
		{
			status = status ?? (s => { });
			var result = new Result();

			// Every pass before this one ends on the Paimon menu; from there one Esc reaches the open world,
			// where F3 works. EnsurePaimonMenu also covers a scan that left the game in the open world.
			// Without the menu the game's state is unknown (or it isn't in front), so no F3 is sent.
			if (!EnsurePaimonMenu(game, "Currency", "currency/menu-not-found"))
			{
				result.Problems.Add("Couldn't find the Paimon menu before the Wish screen, so primogems and fates weren't counted. See logging\\currency.");
				return result;
			}
			game.Escape();
			game.WaitUi();

			status("Opening the Wish screen…");
			game.Press(WishKey);
			WishReader.Banner first = WishReader.Banner.Unknown;
			result.Opened = WaitUntil(game, OpenLimitMs, s => (first = WishReader.ReadBanner(s)) != WishReader.Banner.Unknown);
			if (!result.Opened)
			{
				result.Problems.Add("The Wish screen didn't open (F3), or opened on a banner Inventory Kamera can't read (Beginners' Wish, or a game language other than English), so primogems and fates weren't counted. See logging\\currency.");
				Logger.Warn("Currency: no banner label after F3");
				SaveScreenshotAs(game, "currency/wish-not-open");
				result.BackOnMenu = EndOnMenu(game, result);
				return result;
			}

			status(first == WishReader.Banner.Standard ? "Reading the Standard banner…" : "Reading the event banner…");
			WishReader.Counts a = ReadSettled(game, first);

			WishReader.Counts? b = null;
			WishReader.Banner want = first == WishReader.Banner.Standard ? WishReader.Banner.Event : WishReader.Banner.Standard;
			status(want == WishReader.Banner.Standard ? "Finding the Standard banner…" : "Finding an event banner…");
			for (int i = 0; i < MaxBannerPresses && b == null; i++)
			{
				game.Press(PreviousBannerKey);
				game.WaitUi();
				WishReader.Banner shown;
				using (var screen = game.Capture()) shown = WishReader.ReadBanner(screen);
				Logger.Debug("Currency: Q {0} shows {1}", i + 1, shown);
				if (shown == want)
				{
					status(want == WishReader.Banner.Standard ? "Reading the Standard banner…" : "Reading the event banner…");
					b = ReadSettled(game, shown);
				}
			}
			result.OtherBannerFound = b != null;
			if (b == null)
			{
				string missing = want == WishReader.Banner.Standard ? "Acquaint Fates (Standard banner)" : "Intertwined Fates (an event banner)";
				result.Problems.Add($"Couldn't find the {(want == WishReader.Banner.Standard ? "Standard" : "event")} banner after {MaxBannerPresses} presses of Q, so {missing} weren't counted. See logging\\currency.");
				Logger.Warn("Currency: no {0} banner after {1} presses of Q", want, MaxBannerPresses);
				SaveScreenshotAs(game, "currency/wish-banner-not-found");
			}

			Combine(a, b, result);
			Logger.Info("Currency: primogems {0}, intertwined {1}, acquaint {2}, starglitter {3}, stardust {4}, pulls {5}",
				Show(result.Currency.Primogems), Show(result.Currency.IntertwinedFate), Show(result.Currency.AcquaintFate),
				Show(result.Currency.Starglitter), Show(result.Currency.Stardust), Show(result.Currency.PullsAvailable));

			status("Back to the Paimon menu…");
			result.BackOnMenu = EndOnMenu(game, result);
			return result;
		}

		// The two reads merged: each Fate from its own banner; Primogems, Starglitter and Stardust are shown on
		// both and used only when the reads agree (when one banner gave no number, the other's is used).
		internal static void Combine(WishReader.Counts a, WishReader.Counts? b, Result result)
		{
			var c = result.Currency;
			foreach (var read in b.HasValue ? new[] { a, b.Value } : new[] { a })
			{
				if (read.Banner == WishReader.Banner.Standard) c.AcquaintFate = read.Fates;
				else if (read.Banner == WishReader.Banner.Event) c.IntertwinedFate = read.Fates;
			}
			c.Primogems = Agree("Primogems", a.Primogems, b?.Primogems, result);
			c.Starglitter = Agree("Masterless Starglitter", a.Starglitter, b?.Starglitter, result);
			c.Stardust = Agree("Masterless Stardust", a.Stardust, b?.Stardust, result);

			void Missing(string what, int? value) { if (!value.HasValue) result.Problems.Add($"{what} couldn't be read on the Wish screen, so it's left empty in the currency file. See the log."); }
			Missing("Primogems", c.Primogems);
			if (a.Banner == WishReader.Banner.Event || (b.HasValue && b.Value.Banner == WishReader.Banner.Event)) Missing("Intertwined Fates", c.IntertwinedFate);
			if (a.Banner == WishReader.Banner.Standard || (b.HasValue && b.Value.Banner == WishReader.Banner.Standard)) Missing("Acquaint Fates", c.AcquaintFate);
			Missing("Masterless Starglitter", c.Starglitter);
			Missing("Masterless Stardust", c.Stardust);
		}

		internal static int? Agree(string what, int? first, int? second, Result result)
		{
			if (first.HasValue && second.HasValue && first != second)
			{
				Logger.Warn("Currency: {0} read as {1} on one banner and {2} on the other; not used", what, first, second);
				result.Problems.Add($"{what} read differently on the two banners ({first} and {second}), so it's left empty in the currency file.");
				return null;
			}
			return first ?? second;
		}

		private static WishReader.Counts ReadSettled(Game game, WishReader.Banner banner)
		{
			game.Wait(SettleMs);
			using (var screen = game.Capture()) return WishReader.Read(screen, banner);
		}

		// Esc closes the Wish screen to the open world; EnsurePaimonMenu then opens the menu (one more Esc).
		private static bool EndOnMenu(Game game, Result result)
		{
			if (EnsurePaimonMenu(game, "Currency", "currency/wish-no-menu-after")) return true;
			result.Problems.Add("The Paimon menu isn't showing after the Wish screen. See logging\\currency.");
			return false;
		}

		private static string Show(int? n) => n.HasValue ? n.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "not read";
	}
}
