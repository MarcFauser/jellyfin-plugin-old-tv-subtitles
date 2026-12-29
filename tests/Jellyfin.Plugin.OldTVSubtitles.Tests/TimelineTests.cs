using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

public class TimelineTests
{
    [Fact]
    public void LinesAtTheSameTimeBecomeOneMoment()
    {
        var moments = Cut(Line(1000, 5000, "a"), Line(2000, 3000, "b"), Line(7000, 8000, "c"));

        Assert.Equal(
            [(1000, 2000, "a"), (2000, 3000, "a+b"), (3000, 5000, "a"), (7000, 8000, "c")],
            moments);
    }

    /// <summary>A gap too short to be shown does not make the next line late.</summary>
    [Fact]
    public void ALineRightAfterAnotherOneIsNotLost()
    {
        Assert.Equal([(1000, 3000, "a"), (3000, 6000, "b")], Cut(Line(1000, 3000, "a"), Line(3040, 6000, "b")));
    }

    [Fact]
    public void AShortLineAloneIsNotLost()
    {
        Assert.Equal([(1000, 1040, "a")], Cut(Line(1000, 1040, "a")));
    }

    [Fact]
    public void ChangesThatFollowTooCloselyAreJoined()
    {
        // One line per picture of the video, as signs that follow the camera are made.
        var lines = Enumerable.Range(0, 100).Select(i => Line(i * 40, (i + 1) * 40, "a")).ToArray();

        var moments = Timeline.Cut(lines, true, 1000);

        Assert.All(moments.SkipLast(1), moment => Assert.InRange(moment.End - moment.Start, 250, 290));
        Assert.Equal(0, moments[0].Start);
        Assert.Equal(4000, moments[^1].End);
        Assert.All(moments, moment => Assert.Single(moment.Lines));
    }

    [Fact]
    public void MotionIsCutIntoStepsOnlyWhereItHappens()
    {
        var line = Line(0, 10_000, "a") with { MotionStart = 2000, MotionEnd = 3000 };

        Assert.Equal([0, 2000, 2250, 2500, 2750, 3000], Timeline.Cut([line], true, 1000).Select(moment => moment.Start));
        Assert.Equal([0], Timeline.Cut([line], false, 1000).Select(moment => moment.Start));
    }

    [Fact]
    public void TooManyMomentsBecomeLonger()
    {
        var line = Line(0, 100_000, "a") with { MotionStart = 0, MotionEnd = 100_000 };

        Assert.Equal(400, Timeline.Cut([line], true, 400).Count);
        Assert.Equal(200, Timeline.Cut([line], true, 399).Count);
    }

    [Fact]
    public void NothingComesOfNothing()
    {
        Assert.Empty(Timeline.Cut([], true, 10));
    }

    private static StyledLine Line(long start, long end, string text) => new(start, end, text, false, 0, 0);

    private static IEnumerable<(long Start, long End, string Text)> Cut(params StyledLine[] lines)
    {
        return Timeline.Cut(lines, true, 1000).Select(moment => (moment.Start, moment.End, string.Join('+', moment.Lines.Select(line => line.Text))));
    }
}
