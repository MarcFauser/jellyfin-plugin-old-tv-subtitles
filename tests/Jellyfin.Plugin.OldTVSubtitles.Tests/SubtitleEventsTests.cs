using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.OldTVSubtitles.Pictures;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using Jellyfin.Plugin.OldTVSubtitles.Web;
using MediaBrowser.Model.MediaInfo;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

public partial class SubtitleEventsTests
{
    [Fact]
    public void TextIsListedWithoutOverlaps()
    {
        var events = SubtitleEvents.FromText(StyledScript.Read(Script.Of(
            ("0:00:01.00,0:00:05.00", "Hello"),
            ("0:00:02.00,0:00:03.00", "{\\pos(1,1)}EXIT"),
            ("0:00:03.00,0:00:04.00", "{\\pos(1,1)\\p1}m 0 0 l 1 1"),
            ("0:00:06.00,0:00:07.00", "Bye")))).TrackEvents;

        Assert.Equal(["1000-2000 Hello", "2000-3000 EXIT\nHello", "3000-5000 Hello", "6000-7000 Bye"], events.Select(Describe));
        Assert.Equal(["1", "2", "3", "4"], events.Select(entry => entry.Id));
    }

    [Fact]
    public void PicturesAreShownAtTheirTimeAndPlace()
    {
        var events = SubtitleEvents.FromPictures(Set(Moment(1000, 2000, 0), Moment(2000, 3000, 1, 2)), "../x/").TrackEvents;

        Assert.Equal([(0, 1000), (1000, 2000), (2000, 3000)], events.Select(Times));
        Assert.Equal([], Shown(events[0]));
        Assert.Equal(["../x/0.webp"], Shown(events[1]));
        Assert.Equal(["../x/1.webp", "../x/2.webp"], Shown(events[2]));
        Assert.Contains("<img src=\"../x/0.webp\" style=\"position:absolute;left:12.5%;top:80%;width:40.125%;height:9%\">", events[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNextPicturesAreLoadedAhead()
    {
        // Picture 0 stays while the others change.
        var moments = Enumerable.Range(1, 9).Select(i => Moment(i * 1000, (i + 1) * 1000, 0, i)).Append(Moment(20_000, 21_000, 10)).ToArray();

        var events = SubtitleEvents.FromPictures(Set(moments), string.Empty).TrackEvents;

        Assert.Equal(["0.webp", "1.webp", "2.webp", "3.webp", "4.webp"], Loaded(events[0]));
        Assert.Equal(["2.webp", "3.webp", "4.webp", "5.webp"], Loaded(events[1]));
        Assert.Equal((10_000, 20_000), Times(events[10]));
        Assert.Equal(["10.webp"], Loaded(events[10]));
        Assert.Empty(Loaded(events[11]));
        Assert.Equal(12, events.Count);
    }

    /// <summary>Without a gap there is no entry for one: the client takes the first that fits.</summary>
    [Fact]
    public void ThereIsNeverMoreThanOneAtATime()
    {
        var events = SubtitleEvents.FromPictures(Set(Moment(0, 1000, 0), Moment(1000, 2000, 1), Moment(5000, 6000, 2)), string.Empty).TrackEvents;

        Assert.Equal([(0, 1000), (1000, 2000), (2000, 5000), (5000, 6000)], events.Select(Times));
    }

    [Theory]
    [InlineData(16.0 / 9, "max-width:177.778vh;height:56.25vw")]
    [InlineData(4.0 / 3, "max-width:133.333vh;height:75vw")]
    [InlineData(2.4, "max-width:240vh;height:41.667vw")]
    public void TheFrameHasTheShapeOfTheVideo(double aspectRatio, string style)
    {
        var events = SubtitleEvents.FromPictures(new PictureSet(aspectRatio, [Moment(0, 1000, 0)]), string.Empty).TrackEvents;

        Assert.Contains(style, Assert.Single(events).Text, StringComparison.Ordinal);
    }

    /// <summary>What a text track makes of it: tags go, text stays.</summary>
    [Fact]
    public void WithoutPicturesTheTextIsLeft()
    {
        var events = SubtitleEvents.FromPictures(Set(Moment(1000, 2000, 0) with { Text = "R&amp;D\nHello" }), "../x/").TrackEvents;

        Assert.Equal(["", "R&amp;D\nHello"], events.Select(entry => Tag().Replace(entry.Text, string.Empty)));
        Assert.EndsWith("<span style=\"display:none\">R&amp;D\nHello</span>", events[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingComesOfNothing()
    {
        Assert.Empty(SubtitleEvents.FromText([]).TrackEvents);
    }

    private static PictureSet Set(params DrawnMoment[] moments) => new(16.0 / 9, moments);

    private static DrawnMoment Moment(long start, long end, params int[] pictures)
    {
        return new DrawnMoment(start, end, string.Empty, pictures.Select(picture => new PicturePart(picture, 12.5, 80, 40.125, 9)).ToArray());
    }

    private static (long Start, long End) Times(SubtitleTrackEvent entry) => (entry.StartPositionTicks / 10_000, entry.EndPositionTicks / 10_000);

    private static string Describe(SubtitleTrackEvent entry) => $"{Times(entry).Start}-{Times(entry).End} {entry.Text}";

    private static IEnumerable<string> Shown(SubtitleTrackEvent entry) => Pictures(entry, "position:absolute");

    private static IEnumerable<string> Loaded(SubtitleTrackEvent entry) => Pictures(entry, "display:none");

    private static IEnumerable<string> Pictures(SubtitleTrackEvent entry, string style)
    {
        return Picture().Matches(entry.Text)
            .Where(picture => picture.Groups["style"].Value.StartsWith(style, StringComparison.Ordinal))
            .Select(picture => picture.Groups["src"].Value);
    }

    [GeneratedRegex("<img src=\"(?<src>[^\"]*)\" style=\"(?<style>[^\"]*)\">")]
    private static partial Regex Picture();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();
}
