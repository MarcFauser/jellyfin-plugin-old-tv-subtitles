using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OldTVSubtitles.Pictures;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using MediaBrowser.Model.Entities;
using SkiaSharp;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

/// <summary>
/// Drawing with the real ffmpeg. Boxes instead of letters where the place counts, so that no font matters.
/// </summary>
public sealed class DrawingTests : IDisposable
{
    private const string Box = "\\an7\\bord0\\shad0\\p1}m 0 0 l 192 0 192 108 0 108";

    private readonly TestFolder _folder = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task APictureHasThePlaceTheSizeAndTheColorOfWhatIsDrawn()
    {
        var (set, pictures) = await Draw(Script.Of("0:00:01.00,0:00:02.00", "{\\pos(960,540)\\1c&H0000FF&" + Box));

        var moment = Assert.Single(set.Moments);
        Assert.Equal((1000, 2000), (moment.Start, moment.End));
        AssertPlace(960, 540, Assert.Single(moment.Parts));
        using var picture = SKBitmap.Decode(Assert.Single(pictures));
        Assert.InRange(picture.Width, 192, 194);
        Assert.InRange(picture.Height, 108, 110);
        var color = picture.GetPixel(96, 54);
        Assert.InRange(color.Red, 250, 255);
        Assert.InRange(color.Green, 0, 5);
        Assert.Equal(255, color.Alpha);
    }

    /// <summary>Neither too faint nor mixed with the background it was drawn on.</summary>
    [Theory]
    [InlineData("&HFFFFFF&", 255)]
    [InlineData("&H000000&", 0)]
    [InlineData("&H0000C8&", 200)]
    public async Task HalfTransparentIsHalfTransparent(string color, int red)
    {
        var (_, pictures) = await Draw(Script.Of("0:00:01.00,0:00:02.00", "{\\pos(960,540)\\1a&H80&\\1c" + color + Box));

        using var picture = SKBitmap.Decode(Assert.Single(pictures));
        var pixel = picture.GetPixel(96, 54);
        Assert.InRange(pixel.Alpha, 124, 130);
        Assert.InRange(pixel.Red, red - 5, red + 5);
    }

    [Fact]
    public async Task OneThingOverAnotherAddsUp()
    {
        var half = "{\\pos(960,540)\\1a&H80&" + Box;

        var (_, pictures) = await Draw(Script.Of(("0:00:01.00,0:00:02.00", half), ("0:00:01.00,0:00:02.00", half)));

        using var picture = SKBitmap.Decode(Assert.Single(pictures));
        Assert.InRange(picture.GetPixel(96, 54).Alpha, 188, 194);
    }

    [Fact]
    public async Task WhatIsFarApartBecomesTwoPicturesAndTheSameOneIsKeptOnce()
    {
        var (set, pictures) = await Draw(Script.Of(
            ("0:00:01.00,0:00:04.00", "{\\pos(0,0)" + Box),
            ("0:00:02.00,0:00:03.00", "{\\pos(0,972)\\1c&H0000FF&" + Box)));

        Assert.Equal([1, 2, 1], set.Moments.Select(moment => moment.Parts.Count));
        Assert.Equal([0, 0, 1, 0], set.Moments.SelectMany(moment => moment.Parts).Select(part => part.Picture));
        AssertPlace(0, 0, set.Moments[1].Parts[0]);
        AssertPlace(0, 972, set.Moments[1].Parts[1]);
        Assert.Equal(2, pictures.Count);
    }

    /// <summary>More moments than one start of ffmpeg takes, each with a place that tells which one it is.</summary>
    [Fact]
    public async Task EveryMomentGetsItsOwnPicture()
    {
        const int Count = 650;
        var lines = Enumerable.Range(0, Count)
            .Select(i => (TimeSpan.FromSeconds(i).ToString(@"h\:mm\:ss\.ff", null) + "," + TimeSpan.FromSeconds(i + 1).ToString(@"h\:mm\:ss\.ff", null), $"{{\\pos({i},{i})" + Box));

        var (set, _) = await Draw(Script.Of(lines.ToArray()));

        Assert.Equal(Count, set.Moments.Count);
        for (var i = 0; i < Count; i++)
        {
            Assert.Equal(i * 1000, set.Moments[i].Start);
            AssertPlace(i, i, Assert.Single(set.Moments[i].Parts));
        }
    }

    [Fact]
    public async Task ALineThatMovesIsDrawnStepByStep()
    {
        var (set, _) = await Draw(Script.Of("0:00:00.00,0:00:02.00", "{\\move(0,0,1600,0)" + Box));

        var lefts = set.Moments.Select(moment => Assert.Single(moment.Parts).Left).ToList();
        Assert.Equal(8, lefts.Count);
        Assert.Equal(lefts.Order(), lefts);
        Assert.InRange(lefts[0], 4, 6.5);
    }

    [Fact]
    public async Task AFadeIsNotCaughtHalfway()
    {
        var script = StyledScript.WithoutFades(Script.Of("0:00:01.00,0:00:01.40", "{\\fad(400,0)\\pos(960,540)" + Box));

        var (_, pictures) = await Draw(script);

        using var picture = SKBitmap.Decode(Assert.Single(pictures));
        Assert.Equal(255, picture.GetPixel(96, 54).Alpha);
    }

    [Fact]
    public async Task LettersAreDrawnToo()
    {
        var (set, _) = await Draw(Script.Of("0:00:01.00,0:00:02.00", "Hello"));

        var part = Assert.Single(Assert.Single(set.Moments).Parts);
        Assert.InRange(part.Left + (part.Width / 2), 48, 52);
        Assert.InRange(part.Top, 85, 95);
        Assert.Equal("Hello", set.Moments[0].Text);
    }

    [Fact]
    public async Task ALineThatShowsNothingHasNoMoment()
    {
        var (set, _) = await Draw(Script.Of(("0:00:01.00,0:00:02.00", "{\\alpha&HFF&}Hidden"), ("0:00:03.00,0:00:04.00", "{\\pos(0,0)" + Box)));

        Assert.Equal(3000, Assert.Single(set.Moments).Start);
    }

    [Fact]
    public async Task NothingAtAllIsAnError()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Draw(Script.Of("0:00:01.00,0:00:02.00", "{\\alpha&HFF&}Hidden")));

        Assert.Contains("font", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatFfmpegSaysIsPassedOn()
    {
        var order = Order(Script.Of("0:00:01.00,0:00:02.00", "Hello")) with { ScriptPath = Path.Combine(_folder.Path, "missing.ass") };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new PictureDrawer(TestFolder.Encoder()).DrawAsync(order, Cancel));

        Assert.Contains("missing.ass", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DrawingCanBeStopped()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var order = Order(Script.Of("0:00:00.00,1:00:00.00", "{\\move(0,0,1600,0)" + Box));
        stop.CancelAfter(500);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new PictureDrawer(TestFolder.Encoder()).DrawAsync(order, stop.Token));
    }

    [Theory]
    [InlineData(1920, 1080, false, "16:9", 1920, 1080, "1920x1080")]
    [InlineData(3840, 2160, false, "16:9", 1920, 1080, "3840x2160")]
    [InlineData(1280, 720, false, "16:9", 1920, 1080, "1280x720")]
    [InlineData(1920, 800, false, "2.35:1", 1920, 800, "1920x800")]
    [InlineData(1440, 1080, false, "4:3", 1440, 1080, "1440x1080")]
    [InlineData(1080, 1920, false, "9:16", 608, 1080, "1080x1920")]
    [InlineData(720, 576, true, "16:9", 1920, 1080, null)]
    [InlineData(720, 576, true, "4:3", 1440, 1080, null)]
    [InlineData(720, 576, true, null, 1350, 1080, "720x576")]
    public void TheCanvasHasTheShapeOfTheVideo(int width, int height, bool isStretched, string? ratio, int canvasWidth, int canvasHeight, string? original)
    {
        var video = new MediaStream { Type = MediaStreamType.Video, Width = width, Height = height, IsAnamorphic = isStretched, AspectRatio = ratio };

        Assert.Equal(new Canvas(canvasWidth, canvasHeight, original), Canvas.For(video));
    }

    [Fact]
    public void AVideoWithoutASizeGetsTheWholeScreen()
    {
        Assert.Equal(new Canvas(1920, 1080, null), Canvas.For(null));
        Assert.Equal(new Canvas(1920, 1080, null), Canvas.For(new MediaStream()));
    }

    /// <summary>Compares the place of a box with where it was drawn. libass covers one more pixel at each edge.</summary>
    private static void AssertPlace(int left, int top, PicturePart part)
    {
        Assert.InRange(part.Left, 100.0 * (left - 1.1) / 1920, 100.0 * (left + 0.1) / 1920);
        Assert.InRange(part.Top, 100.0 * (top - 1.1) / 1080, 100.0 * (top + 0.1) / 1080);
        Assert.InRange(part.Width, 9.9, 10.2);
        Assert.InRange(part.Height, 9.9, 10.3);
    }

    private Task<(PictureSet Set, IReadOnlyList<byte[]> Pictures)> Draw(string script)
    {
        return new PictureDrawer(TestFolder.Encoder()).DrawAsync(Order(script), Cancel);
    }

    private DrawingOrder Order(string script)
    {
        // A name that needs escaping, on every system.
        var path = _folder.Write("it's a test, [1]/script.ass", script);
        return new DrawingOrder(path, Path.GetDirectoryName(path), new Canvas(1920, 1080, "1920x1080"), Timeline.Cut(StyledScript.Read(script), true, 2000));
    }
}
