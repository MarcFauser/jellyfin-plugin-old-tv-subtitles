using Jellyfin.Plugin.OldTVSubtitles.Playback;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

public class OldBrowserTests
{
    [Theory]
    // LG names these for apps (webostv.developer.lge.com, "Web API and Web Engine").
    [InlineData("Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/53.0.2785.34 Safari/537.36 WebAppManager")]
    [InlineData("Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/38.0.2125.122 Safari/537.36 WebAppManager")]
    [InlineData("Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/538.2 (KHTML, like Gecko) Large Screen Safari/538.2 WebAppManager")]
    [InlineData("Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chr0me/53.0.2785.34 Safari/537.36 DMOST/1.0.1")]
    [InlineData("Mozilla/5.0 (webOS; Linux/NetCast.TV-2013) AppleWebKit/537.41 (KHTML, like Gecko) Large Screen Safari/537.41")]
    public void AnOldLGGetsPictures(string userAgent)
    {
        Assert.Equal(SubtitleForm.Pictures, OldBrowser.FormFor(userAgent));
    }

    [Theory]
    [InlineData("Mozilla/5.0 (SMART-TV; LINUX; Tizen 3.0) AppleWebKit/538.1 (KHTML, like Gecko) Version/3.0 Chrome/47.0.2526.69 TV Safari/538.1")]
    [InlineData("Mozilla/5.0 (SMART-TV; LINUX; Tizen 4.0) AppleWebKit/538.1 (KHTML, like Gecko) Version/4.0 Chrome/56.0.2924.0 TV Safari/538.1")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/56.0.2924.87 Safari/537.36")]
    public void AnotherOldBrowserGetsText(string userAgent)
    {
        Assert.Equal(SubtitleForm.Text, OldBrowser.FormFor(userAgent));
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/68.0.3440.106 Safari/537.36 WebAppManager")]
    [InlineData("Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.6099.270 Safari/537.36 WebAppManager")]
    [InlineData("Mozilla/5.0 (SMART-TV; LINUX; Tizen 5.0) AppleWebKit/537.36 (KHTML, like Gecko) Version/5.0 TV Chrome/63.0.3239.84 Safari/537.36")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/57.0.2987.98 Safari/537.36")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36 Edg/143.0.0.0")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:146.0) Gecko/20100101 Firefox/146.0")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/50.0.1 Mobile/15E148 Safari/604.1")]
    [InlineData("Jellyfin-Android-TV/0.18.3")]
    [InlineData("")]
    [InlineData(null)]
    public void EverythingElseIsLeftAlone(string? userAgent)
    {
        Assert.Null(OldBrowser.FormFor(userAgent));
    }
}
