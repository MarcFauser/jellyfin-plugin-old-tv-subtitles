using System.Linq;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

public class PlainTextTests
{
    [Fact]
    public void SpokenTextStaysBelowSigns()
    {
        Assert.Equal("EXIT\nHello\nyou", PlainText.Of([Spoken("Hello\nyou"), Sign("EXIT")]));
    }

    [Fact]
    public void LayersOfTheSameTextAreOne()
    {
        Assert.Equal("EXIT\nHello", PlainText.Of([Sign("EXIT"), Sign("EXIT"), Spoken("Hello"), Spoken("Hello"), Sign(string.Empty)]));
    }

    [Fact]
    public void LettersThatMoveOneByOneAreLeftOut()
    {
        var letters = "karaoke".Select(letter => Sign(letter.ToString() + "!"));

        Assert.Equal("Hello", PlainText.Of([.. letters, .. "xyz".Select(letter => Sign(letter.ToString())), Spoken("Hello")]));
    }

    [Fact]
    public void AFewSignsAreEnough()
    {
        Assert.Equal("1\n2\nHello", PlainText.Of([Sign("1"), Sign("2"), Sign("3"), Spoken("Hello")]));
    }

    [Fact]
    public void TextCannotBecomeMarkup()
    {
        Assert.Equal("&lt;b&gt; R&amp;D", PlainText.Of([Spoken("<b> R&D")]));
    }

    private static StyledLine Spoken(string text) => new(0, 1, text, false, 0, 0);

    private static StyledLine Sign(string text) => new(0, 1, text, true, 0, 0);
}
