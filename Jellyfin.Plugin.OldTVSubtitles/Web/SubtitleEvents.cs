using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Jellyfin.Plugin.OldTVSubtitles.Pictures;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using MediaBrowser.Model.MediaInfo;

namespace Jellyfin.Plugin.OldTVSubtitles.Web;

/// <summary>
/// Writes subtitles the way the web client reads them.
/// </summary>
/// <remarks>
/// The client gets the whole list once. About four times a second it takes the first entry that fits the
/// time and writes its text into the page as HTML (<c>updateSubtitleText</c> in
/// <c>htmlVideoPlayer/plugin.js</c>, v12.4), cleaned of scripts by DOMPurify.
/// </remarks>
internal static class SubtitleEvents
{
    /// <summary>
    /// How many moments are loaded ahead. That is one second while something moves. One moment is not
    /// enough: the client looks at the time about every 250 ms, and now and then it misses a moment.
    /// </summary>
    private const int Ahead = 4;

    /// <summary>
    /// Makes the list for plain text.
    /// </summary>
    /// <param name="lines">The lines of the subtitle file.</param>
    /// <returns>The list.</returns>
    public static SubtitleTrackInfo FromText(IReadOnlyList<StyledLine> lines)
    {
        var events = new List<SubtitleTrackEvent>();
        foreach (var moment in Timeline.Cut(lines, false, int.MaxValue))
        {
            var text = PlainText.Of(moment.Lines);
            if (text.Length > 0)
            {
                Add(events, moment.Start, moment.End, text);
            }
        }

        return new SubtitleTrackInfo { TrackEvents = events };
    }

    /// <summary>
    /// Makes the list for pictures.
    /// </summary>
    /// <param name="set">The pictures and when they are visible.</param>
    /// <param name="address">What stands before the number of a picture in its address.</param>
    /// <returns>The list. It has an entry for the time between two lines too, to load what comes next.</returns>
    public static SubtitleTrackInfo FromPictures(PictureSet set, string address)
    {
        var moments = set.Moments;
        var frame = Frame(set.AspectRatio);
        var events = new List<SubtitleTrackEvent>();
        long time = 0;
        for (var i = 0; i < moments.Count; i++)
        {
            var moment = moments[i];
            if (moment.Start > time)
            {
                Add(events, time, moment.Start, Preload(moments, i, address, []));
            }

            var html = new StringBuilder(frame);
            foreach (var part in moment.Parts)
            {
                html.Append(
                    CultureInfo.InvariantCulture,
                    $"<img src=\"{address}{part.Picture}.webp\" style=\"position:absolute;left:{part.Left}%;top:{part.Top}%;width:{part.Width}%;height:{part.Height}%\">");
            }

            // With the setting "native" for subtitles the browser's text track shows them. It ignores all
            // of the HTML but not the text in it, so the viewer gets plain text there.
            html.Append("</div>")
                .Append(Preload(moments, i + 1, address, moment.Parts))
                .Append("<span style=\"display:none\">").Append(moment.Text).Append("</span>");
            Add(events, moment.Start, moment.End, html.ToString());
            time = moment.End;
        }

        return new SubtitleTrackInfo { TrackEvents = events };
    }

    /// <summary>
    /// Opens an element that covers exactly the video picture. The browser fits the picture into the
    /// screen and leaves black bars, this does the same. <c>min()</c> would say it shorter, but came
    /// with Chrome 79.
    /// </summary>
    private static string Frame(double aspectRatio)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"<div style=\"position:fixed;top:0;right:0;bottom:0;left:0;margin:auto;width:100vw;max-width:{100 * aspectRatio:0.###}vh;height:{100 / aspectRatio:0.###}vw;max-height:100vh\">");
    }

    /// <summary>
    /// Names the next pictures without showing them. The browser fetches them and has them at hand when
    /// they are due.
    /// </summary>
    private static string Preload(IReadOnlyList<DrawnMoment> moments, int from, string address, IReadOnlyList<PicturePart> shown)
    {
        var next = moments.Skip(from).Take(Ahead)
            .SelectMany(static moment => moment.Parts)
            .Select(static part => part.Picture)
            .Distinct()
            .Except(shown.Select(static part => part.Picture));
        return string.Concat(next.Select(picture =>
            string.Create(CultureInfo.InvariantCulture, $"<img src=\"{address}{picture}.webp\" style=\"display:none\">")));
    }

    private static void Add(List<SubtitleTrackEvent> events, long start, long end, string text)
    {
        // The same text over several moments is one entry.
        if (events.Count > 0
            && events[^1].EndPositionTicks == start * TimeSpan.TicksPerMillisecond
            && string.Equals(events[^1].Text, text, StringComparison.Ordinal))
        {
            events[^1].EndPositionTicks = end * TimeSpan.TicksPerMillisecond;
            return;
        }

        events.Add(new SubtitleTrackEvent((events.Count + 1).ToString(CultureInfo.InvariantCulture), text)
        {
            StartPositionTicks = start * TimeSpan.TicksPerMillisecond,
            EndPositionTicks = end * TimeSpan.TicksPerMillisecond
        });
    }
}
