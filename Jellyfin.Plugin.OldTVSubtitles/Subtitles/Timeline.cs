using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.OldTVSubtitles.Subtitles;

/// <summary>
/// Cuts the lines of a subtitle file into moments that follow each other.
/// </summary>
/// <remarks>
/// The web client shows only the first of several lines at the same time (<c>updateSubtitleText</c> in
/// <c>htmlVideoPlayer/plugin.js</c>, v12.4), so everything that is visible together has to be one.
/// </remarks>
internal static class Timeline
{
    /// <summary>
    /// The shortest time between two changes in milliseconds. The web client looks for a new line
    /// whenever the browser reports the time, which Chrome does four times a second.
    /// </summary>
    private const long ShortestStep = 250;

    /// <summary>
    /// Cuts the time into moments.
    /// </summary>
    /// <param name="lines">The lines, sorted by start.</param>
    /// <param name="withMotion">Whether a line that moves gets a moment for each step.</param>
    /// <param name="limit">The most moments wanted. With more than that the steps become longer.</param>
    /// <returns>The moments in which something is visible.</returns>
    public static IReadOnlyList<Moment> Cut(IReadOnlyList<StyledLine> lines, bool withMotion, int limit)
    {
        var step = ShortestStep;
        while (true)
        {
            var moments = Fill(ChangeTimes(lines, withMotion, step), lines);
            if (moments.Count <= limit)
            {
                return moments;
            }

            step *= 2;
        }
    }

    /// <summary>
    /// Collects the times at which something changes, without those that follow too closely.
    /// </summary>
    private static List<long> ChangeTimes(IReadOnlyList<StyledLine> lines, bool withMotion, long step)
    {
        var all = new SortedSet<long>();
        foreach (var line in lines)
        {
            all.Add(line.Start);
            all.Add(line.End);
            if (withMotion && line.MotionEnd > line.MotionStart)
            {
                // The end of the motion as well: from there on the line stands still.
                all.Add(line.MotionEnd);
                for (var time = line.MotionStart; time < line.MotionEnd; time += step)
                {
                    all.Add(time);
                }
            }
        }

        var times = new List<long>(all.Count);
        foreach (var time in all)
        {
            if (times.Count == 0 || time - times[^1] >= step)
            {
                times.Add(time);
            }
        }

        // The last one always counts, otherwise a single short line would have no end.
        if (all.Count > 0 && times[^1] != all.Max)
        {
            times.Add(all.Max);
        }

        return times;
    }

    private static List<Moment> Fill(List<long> times, IReadOnlyList<StyledLine> lines)
    {
        var moments = new List<Moment>();
        var visible = new List<StyledLine>();
        var next = 0;
        foreach (var (start, end) in times.Zip(times.Skip(1)))
        {
            var middle = Moment.Between(start, end);
            while (next < lines.Count && lines[next].Start <= middle)
            {
                visible.Add(lines[next++]);
            }

            visible.RemoveAll(line => line.End <= middle);
            if (visible.Count > 0)
            {
                moments.Add(new Moment(start, end, visible.ToArray()));
            }
        }

        return moments;
    }
}
