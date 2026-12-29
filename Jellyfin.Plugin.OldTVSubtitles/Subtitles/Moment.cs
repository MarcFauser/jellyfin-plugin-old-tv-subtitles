using System.Collections.Generic;

namespace Jellyfin.Plugin.OldTVSubtitles.Subtitles;

/// <summary>
/// A stretch of time in which the same thing is on the screen. Both times are milliseconds from the
/// start of the video.
/// </summary>
/// <param name="Start">The start.</param>
/// <param name="End">The end.</param>
/// <param name="Lines">The lines that are visible in the middle of it, at least one.</param>
internal sealed record Moment(long Start, long End, IReadOnlyList<StyledLine> Lines)
{
    /// <summary>Gets the time that stands for the whole moment.</summary>
    public long Middle => Between(Start, End);

    /// <summary>
    /// Finds the time that stands for a stretch.
    /// </summary>
    /// <param name="start">The start.</param>
    /// <param name="end">The end.</param>
    /// <returns>The middle.</returns>
    public static long Between(long start, long end) => (start + end) / 2;
}
