using System.Linq;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

public class StyledScriptTests
{
    [Fact]
    public void ALineHasItsTimesAndItsText()
    {
        var line = Assert.Single(StyledScript.Read(Script.Of("0:01:02.34,1:00:00.00", "Hello, {\\i1}you{\\i0}, there")));

        Assert.Equal(62_340, line.Start);
        Assert.Equal(3_600_000, line.End);
        Assert.Equal("Hello, you, there", line.Text);
        Assert.False(line.IsSign);
        Assert.Equal(line.MotionStart, line.MotionEnd);
    }

    [Theory]
    [InlineData("one\\Ntwo\\nthree\\hfour", "one\ntwo\nthree four")]
    [InlineData("\\N  one \\N\\N two\\N", "one\ntwo")]
    [InlineData("{\\p1}m 0 0 l 100 0 100 100{\\p0}box", "box")]
    [InlineData("a{\\p1}m 0 0 l 100 0{\\p0}b{\\p4}m 1 1{\\p0\\i1}c", "abc")]
    [InlineData("{\\an7\\pos(10,10)\\p1}m 0 0 l 100 0 100 100", "")]
    [InlineData("{\\pos(10,10)\\pbo5}still text", "still text")]
    [InlineData("{a note by the translator}said", "said")]
    [InlineData("a { without an end", "a { without an end")]
    public void OnlyWhatIsWrittenRemains(string styled, string text)
    {
        Assert.Equal(text, Assert.Single(StyledScript.Read(Script.Of("0:00:01.00,0:00:02.00", styled))).Text);
    }

    [Theory]
    [InlineData("{\\pos(320,20)}SIGN", true)]
    [InlineData("{\\an8\\move(1,2,3,4)}SIGN", true)]
    [InlineData("{\\an8}said at the top", false)]
    [InlineData("\\pos(1,2) is written here", false)]
    public void ASignHasAPlaceOfItsOwn(string styled, bool isSign)
    {
        Assert.Equal(isSign, Assert.Single(StyledScript.Read(Script.Of("0:00:01.00,0:00:02.00", styled))).IsSign);
    }

    [Theory]
    [InlineData("still", 0, 0)]
    [InlineData("{\\fad(200,200)}still, a fade is taken out", 0, 0)]
    [InlineData("{\\move(0,0,100,100)}all the time", 1000, 5000)]
    [InlineData("{\\move(0,0,100,100,500,1500)}for a second", 1500, 2500)]
    [InlineData("{\\move(0,0,100,100,0,0)}all the time", 1000, 5000)]
    [InlineData("{\\t(1000,2000,\\fscx120)}for a second", 2000, 3000)]
    [InlineData("{\\t(1000,2000,0.5,\\fscx120)\\t(3000,9000,\\fscx100)}to the end", 2000, 5000)]
    [InlineData("{\\t(\\fscx120)}all the time", 1000, 5000)]
    [InlineData("{\\t(2,\\fscx120)}all the time", 1000, 5000)]
    [InlineData("{\\k20}ka{\\kf30}ra", 1000, 5000)]
    [InlineData("{\\fade(255,0,255,0,200,800,1000)}all the time", 1000, 5000)]
    public void MotionIsFound(string styled, long start, long end)
    {
        var line = Assert.Single(StyledScript.Read(Script.Of("0:00:01.00,0:00:05.00", styled)));

        Assert.Equal((start, end), line.MotionEnd > line.MotionStart ? (line.MotionStart, line.MotionEnd) : (0, 0));
    }

    [Fact]
    public void AnEffectMoves()
    {
        var script = Script.Head + "Dialogue: 0,0:00:01.00,0:00:05.00,Default,,0,0,0,Banner;20;0;50,runs through\n";

        var line = Assert.Single(StyledScript.Read(script));

        Assert.Equal((1000, 5000), (line.MotionStart, line.MotionEnd));
        Assert.Equal("runs through", line.Text);
    }

    [Fact]
    public void WhatIsNoVisibleLineIsLeftOut()
    {
        const string Script = """
            [Script Info]
            Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,before the events
            [Events]
            Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
            Comment: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,a comment
            Dialogue: 0,0:00:03.00,0:00:03.00,Default,,0,0,0,,without a length
            Dialogue: 0,0:00:05.00,0:00:04.00,Default,,0,0,0,,backwards
            Dialogue: 0,abc,0:00:04.00,Default,,0,0,0,,without a time
            Dialogue: 0,0:00:01.00
            Dialogue: 0,0:00:07.00,0:00:08.00,Default,,0,0,0,,second
            Dialogue: 0,0:00:06.00,0:00:09.00,Default,,0,0,0,,first
            [Fonts]
            Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,after the events
            """;

        Assert.Equal(["first", "second"], StyledScript.Read(Script).Select(line => line.Text));
    }

    /// <summary>The old format has other fields, and a file may order them as it likes.</summary>
    [Fact]
    public void TheFieldsAreReadByTheirNames()
    {
        const string Script = "\uFEFF[Events]\r\nFormat: Marked, Text2, End, Start, Text\r\nDialogue: Marked=0,x,0:00:02.00,0:00:01.00,Hello, you\r\n";

        var line = Assert.Single(StyledScript.Read(Script));

        Assert.Equal((1000, 2000, "Hello, you"), (line.Start, line.End, line.Text));
    }

    [Fact]
    public void OnlySimpleFadesAreRemoved()
    {
        Assert.Equal(
            "{\\an8}a {\\fade(255,0,255,0,200,800,1000)}b {\\i1}c",
            StyledScript.WithoutFades("{\\fad(200,300)\\an8}a {\\fade(255,0,255,0,200,800,1000)}b {\\i1\\fad(0, 100)}c"));
    }
}
