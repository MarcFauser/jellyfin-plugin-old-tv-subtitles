using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

/// <summary>
/// The whole way a TV goes: ask how to play a video, get the subtitles, get the pictures.
/// </summary>
public sealed partial class WebTests : IAsyncDisposable
{
    private const string LG = "Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/53.0.2785.34 Safari/537.36 WebAppManager";
    private const string Samsung = "Mozilla/5.0 (SMART-TV; LINUX; Tizen 4.0) AppleWebKit/538.1 (KHTML, like Gecko) Version/4.0 Chrome/56.0.2924.0 TV Safari/538.1";
    private const string New = "Mozilla/5.0 (Web0S; Linux/SmartTV) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/87.0.4280.88 Safari/537.36 WebAppManager";

    private static readonly string _video = TestServer.VideoId.ToString("N");

    private readonly TestServer _server = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Theory]
    [InlineData("GET", "")]
    [InlineData("POST", "")]
    [InlineData("POST", "/base")]
    public async Task AnOldLGGetsPicturesThatExist(string method, string root)
    {
        await _server.StartAsync(Cancel);

        var stream = await Track(LG, method, root);
        Assert.Equal("vtt", stream.GetProperty("Codec").GetString());
        var events = await Events(root + AsTheClientAsks(stream));

        Assert.Equal(2, events.Count);
        Assert.Contains("Hello", events[1].Text, StringComparison.Ordinal);
        var picture = Picture().Match(events[1].Text).Groups[1].Value;
        Assert.StartsWith("../OldTVSubtitles/Pictures/", picture, StringComparison.Ordinal);

        // The page is /web/index.html, and the picture is fetched without the token.
        using var response = await _server.Client.GetAsync(new Uri(new Uri($"http://localhost{root}/web/index.html"), picture), Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/webp", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("immutable", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        using var bitmap = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync(Cancel));
        Assert.InRange(bitmap.Width, 100, 300);
    }

    [Fact]
    public async Task AnotherOldTVGetsText()
    {
        await _server.StartAsync(Cancel);

        var events = await Events(AsTheClientAsks(await Track(Samsung)));

        Assert.Equal("Hello", Assert.Single(events).Text);
        Assert.False(Directory.Exists(_server.Folder.Store.Folder));
    }

    [Fact]
    public async Task ANewTVNoticesNothing()
    {
        await _server.StartAsync(Cancel);

        var stream = await Track(New);

        Assert.Equal("ass", stream.GetProperty("Codec").GetString());
        Assert.Equal($"/Videos/{TestServer.VideoId}/{_video}/Subtitles/2/0/Stream.ass?ApiKey={TestServer.Token}", stream.GetProperty("DeliveryUrl").GetString());
    }

    [Fact]
    public async Task OtherSubtitlesAreLeftAlone()
    {
        await _server.StartAsync(Cancel);

        var stream = await Track(LG, index: 3);

        Assert.Equal("subrip", stream.GetProperty("Codec").GetString());
        Assert.StartsWith("/Videos/", stream.GetProperty("DeliveryUrl").GetString(), StringComparison.Ordinal);
    }

    /// <summary>A page from another server cannot use an address that starts with a folder.</summary>
    [Fact]
    public async Task APageFromElsewhereGetsFullAddresses()
    {
        await _server.StartAsync(Cancel);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/base" + AsTheClientAsks(await Track(LG, root: "/base")));
        request.Headers.Add("Origin", "http://elsewhere");

        using var response = await _server.Client.SendAsync(request, Cancel);

        Assert.StartsWith(
            "http://localhost/base/OldTVSubtitles/Pictures/",
            Picture().Match(Read(await response.Content.ReadAsStringAsync(Cancel))[1].Text).Groups[1].Value,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutATokenThereAreNoSubtitles()
    {
        await _server.StartAsync(Cancel);

        using var response = await _server.Client.GetAsync($"/OldTVSubtitles/{_video}/{_video}/2/pictures.js", Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AUserWhoMayNotSeeTheVideoGetsNothing()
    {
        await _server.StartAsync(Cancel);
        using var request = new HttpRequestMessage(HttpMethod.Get, Address(_video, _video, "2", "pictures"));
        request.Headers.Add("X-Test-User", Guid.NewGuid().ToString("N"));

        using var response = await _server.Client.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("00000000000000000000000000000001", null, "2", "pictures")]
    [InlineData(null, "00000000000000000000000000000001", "2", "pictures")]
    [InlineData(null, null, "1", "pictures")]
    [InlineData(null, null, "3", "text")]
    [InlineData(null, null, "9", "text")]
    [InlineData(null, null, "2", "else")]
    public async Task WhatDoesNotExistIsNotFound(string? video, string? source, string index, string form)
    {
        await _server.StartAsync(Cancel);

        using var response = await _server.Client.GetAsync(Address(video ?? _video, source ?? _video, index, form), Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef/0.webp")]
    [InlineData("0123456789abcdef0123456789abcdef/-1.webp")]
    [InlineData("..%2F..%2Fsecret/0.webp")]
    [InlineData("0123456789ABCDEF/0.webp")]
    public async Task OtherPicturesAreNotFound(string address)
    {
        await _server.StartAsync(Cancel);

        using var response = await _server.Client.GetAsync("/OldTVSubtitles/Pictures/" + address, Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task WhenDrawingFailsThereIsText()
    {
        _server.Program = Path.Combine(AppContext.BaseDirectory, "no-ffmpeg-here");
        await _server.StartAsync(Cancel);

        Assert.Equal("Hello", Assert.Single(await Events(Address(_video, _video, "2", "pictures"))).Text);
        Assert.Equal("Hello", Assert.Single(await Events(Address(_video, _video, "2", "pictures"))).Text);

        // Said once, and not tried again.
        Assert.Contains("video.mkv", Assert.Single(_server.Folder.Log.Of(LogLevel.Error)), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_server.Folder.Store.Folder));
    }

    [Fact]
    public async Task TwoTVsAtOnceShareOneDrawing()
    {
        await _server.StartAsync(Cancel);

        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Events(Address(_video, _video, "2", "pictures"))));
        var later = await Events(Address(_video, _video, "2", "pictures"));

        Assert.All(answers, events => Assert.Equal(later[1].Text, events[1].Text));
        Assert.Single(Drawings());
        Assert.Single(Directory.GetFiles(_server.Folder.Store.Folder));
    }

    [Fact]
    public async Task AChangedFileIsDrawnAgain()
    {
        await _server.StartAsync(Cancel);
        var before = await Events(Address(_video, _video, "2", "pictures"));
        _server.Script = Script.Of("0:00:01.00,0:00:02.00", "Hello again");

        var after = await Events(Address(_video, _video, "2", "pictures"));

        Assert.NotEqual(Picture().Match(before[1].Text).Groups[1].Value, Picture().Match(after[1].Text).Groups[1].Value);
        Assert.Equal(2, Drawings().Count());
    }

    /// <summary>A viewer who goes back to the menu does not waste what was drawn.</summary>
    [Fact]
    public async Task DrawingGoesOnWhenTheTVHangsUp()
    {
        _server.Script = Script.Of(Enumerable.Range(0, 120).Select(i => ($"0:{i / 60:00}:{i % 60:00}.00,0:{(i + 1) / 60:00}:{(i + 1) % 60:00}.00", $"Line {i}")).ToArray());
        await _server.StartAsync(Cancel);
        using var hangUp = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        hangUp.CancelAfter(300);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _server.Client.GetAsync(Address(_video, _video, "2", "pictures"), hangUp.Token));
        Assert.Empty(Drawings());
        var events = await Events(Address(_video, _video, "2", "pictures"));

        Assert.Equal(120, events.Count);
        Assert.Single(Drawings());
    }

    [Fact]
    public async Task FontsComeOutOfTheVideo()
    {
        await _server.StartAsync(Cancel);
        await Events(Address(_video, _video, "2", "pictures"));
        Assert.Empty(_server.FontsFrom);

        _server.Source.MediaAttachments = [new MediaAttachment { Index = 4, FileName = "font.ttf" }];
        _server.Script += "\n";
        await Events(Address(_video, _video, "2", "pictures"));

        Assert.Equal(_server.Source.Path, Assert.Single(_server.FontsFrom));
    }

    private static string Address(string video, string source, string index, string form)
    {
        return $"/OldTVSubtitles/{video}/{source}/{index}/{form}.js?ApiKey={TestServer.Token}";
    }

    /// <summary>Does what <c>getTextTrackUrl</c> does in <c>htmlVideoPlayer/plugin.js</c>, v12.4: replace the first <c>.vtt</c>.</summary>
    private static string AsTheClientAsks(JsonElement stream)
    {
        var address = stream.GetProperty("DeliveryUrl").GetString()!;
        var at = address.IndexOf(".vtt", StringComparison.Ordinal);
        Assert.True(at > 0, address);
        return string.Concat(address.AsSpan(0, at), ".js", address.AsSpan(at + 4));
    }

    private static List<(long Start, long End, string Text)> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("TrackEvents").EnumerateArray()
            .Select(entry => (entry.GetProperty("StartPositionTicks").GetInt64(), entry.GetProperty("EndPositionTicks").GetInt64(), entry.GetProperty("Text").GetString()!))
            .ToList();
    }

    [GeneratedRegex("<img src=\"([^\"]*)\" style=\"position")]
    private static partial Regex Picture();

    private IEnumerable<string> Drawings() => _server.Folder.Log.Of(LogLevel.Information).Where(message => message.StartsWith("Drew the subtitles", StringComparison.Ordinal));

    private async Task<JsonElement> Track(string userAgent, string method = "POST", string root = "", int index = 2)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), $"{root}/Items/{_video}/PlaybackInfo");
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        using var response = await _server.Client.SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        return document.RootElement.GetProperty("MediaSources")[0].GetProperty("MediaStreams")[index].Clone();
    }

    private async Task<List<(long Start, long End, string Text)>> Events(string address)
    {
        using var response = await _server.Client.GetAsync(address, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Read(await response.Content.ReadAsStringAsync(Cancel));
    }
}
