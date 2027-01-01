using System;

namespace InventoryKamera
{
	// The GitHub repository this build comes from. The update check and the GitHub / Releases / Issues
	// links all use it, so they never point at a different fork.
	internal static class ForkRepository
	{
		public const string Owner = "Randell157";
		public const string Name = "Inventory_Kamera_Fork";

		public static string Url => $"https://github.com/{Owner}/{Name}/";
		public static string ReleasesUrl => Url + "releases";
		public static string IssuesUrl => Url + "issues";

		// True only for a page of this repository on GitHub, so a link from GitHub's reply is never opened
		// as something else (a local program, another site).
		public static bool IsOwnPage(string url) =>
			!string.IsNullOrEmpty(url) && url.StartsWith(Url, StringComparison.Ordinal) && !url.Contains("..") &&
			Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == "github.com";
	}
}
