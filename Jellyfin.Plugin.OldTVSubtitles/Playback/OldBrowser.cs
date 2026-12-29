using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.OldTVSubtitles.Playback;

/// <summary>
/// Recognizes browsers without WebAssembly by the name they send. Jellyfin's subtitle renderer then
/// runs as plain JavaScript and needs several hundred MB, more than an old TV has.
/// </summary>
internal static partial class OldBrowser
{
    /// <summary>The first version of Chrome with WebAssembly.</summary>
    private const int FirstCapableChrome = 57;

    /// <summary>
    /// Finds out what a browser has to get instead of styled subtitles.
    /// </summary>
    /// <remarks>
    /// Pictures are for LG only. The web client writes subtitles into an element of its own there, and
    /// an <c>img</c> in it is shown. On other old TVs it uses the browser's text track, where only the
    /// text of a line survives (<c>subtitleStyles.ts</c>, v12.4). It recognizes LG by the same two words.
    /// </remarks>
    /// <param name="userAgent">The name the browser sends.</param>
    /// <returns>The form, or <c>null</c> when the browser can draw them itself.</returns>
    public static SubtitleForm? FormFor(string? userAgent)
    {
        if (string.IsNullOrEmpty(userAgent))
        {
            return null;
        }

        var isLG = userAgent.Contains("Web0S", StringComparison.OrdinalIgnoreCase)
            || userAgent.Contains("NetCast", StringComparison.OrdinalIgnoreCase);
        var chrome = ChromeVersion().Match(userAgent);

        // The first two webOS versions do not name a Chrome version, all later ones do.
        var isOld = chrome.Success
            ? int.Parse(chrome.Groups[1].Value, CultureInfo.InvariantCulture) < FirstCapableChrome
            : isLG;
        if (!isOld)
        {
            return null;
        }

        return isLG ? SubtitleForm.Pictures : SubtitleForm.Text;
    }

    // LG's own browser is said to write it with a zero.
    [GeneratedRegex(@"\bChr[o0]me/([0-9]{1,4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChromeVersion();
}
