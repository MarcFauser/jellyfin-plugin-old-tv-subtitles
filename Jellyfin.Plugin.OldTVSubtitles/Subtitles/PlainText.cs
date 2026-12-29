using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.OldTVSubtitles.Subtitles;

/// <summary>
/// Puts what is visible at the same time into one plain text.
/// </summary>
internal static class PlainText
{
    /// <summary>The most spoken lines at a time.</summary>
    private const int MostSpoken = 4;

    /// <summary>The most signs at a time.</summary>
    private const int MostSigns = 2;

    /// <summary>More signs than this at a time are single letters that move, as in a song.</summary>
    private const int MostSignsToRead = 6;

    /// <summary>
    /// Writes signs above and spoken text below, so that the spoken text stays in its place.
    /// </summary>
    /// <param name="lines">The lines that are visible at the same time.</param>
    /// <returns>The text with entities in place of the characters HTML reserves, empty when there is none.</returns>
    public static string Of(IReadOnlyList<StyledLine> lines)
    {
        // Shadows and outlines are often further lines with the same text.
        var signs = lines.Where(static line => line.IsSign && line.Text.Length > 0).Select(static line => line.Text).Distinct().ToList();
        var spoken = lines.Where(static line => !line.IsSign && line.Text.Length > 0).Select(static line => line.Text).Distinct().Take(MostSpoken);
        var shown = signs.Count > MostSignsToRead ? [] : signs.Take(MostSigns);

        // The web client writes this into the page as HTML. Quotes are no danger there.
        return string.Join('\n', shown.Concat(spoken))
            .Replace("&", "&amp;", System.StringComparison.Ordinal)
            .Replace("<", "&lt;", System.StringComparison.Ordinal)
            .Replace(">", "&gt;", System.StringComparison.Ordinal);
    }
}
