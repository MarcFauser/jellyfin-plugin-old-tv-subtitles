using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OldTVSubtitles.Controllers;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Session;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

/// <summary>
/// The plugin behind a web server that is set up like Jellyfin's, with one video.
/// </summary>
internal sealed class TestServer : IAsyncDisposable
{
    public const string Token = "0123456789abcdef";

    public static readonly Guid VideoId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    public static readonly Guid UserId = Guid.Parse("99999999-8888-7777-6666-555555555555");

    private IHost? _host;

    public TestFolder Folder { get; } = new();

    /// <summary>Gets or sets the content of the styled subtitles, which are track 2.</summary>
    public string Script { get; set; } = Tests.Script.Of("0:00:01.00,0:00:02.00", "Hello");

    /// <summary>Gets or sets the program the server says is ffmpeg.</summary>
    public string? Program { get; set; }

    public MediaSourceInfo Source { get; } = new()
    {
        Id = VideoId.ToString("N"),
        Path = Path.Combine(AppContext.BaseDirectory, "video.mkv"),
        MediaStreams =
        [
            new MediaStream { Type = MediaStreamType.Video, Index = 0, Codec = "h264", Width = 1920, Height = 1080 },
            new MediaStream { Type = MediaStreamType.Audio, Index = 1, Codec = "aac" },
            new MediaStream { Type = MediaStreamType.Subtitle, Index = 2, Codec = "ass", DeliveryMethod = SubtitleDeliveryMethod.External },
            new MediaStream { Type = MediaStreamType.Subtitle, Index = 3, Codec = "subrip", DeliveryMethod = SubtitleDeliveryMethod.External }
        ],
        MediaAttachments = []
    };

    public ConcurrentQueue<string> FontsFrom { get; } = new();

    public HttpClient Client => _host!.GetTestClient();

    public async Task<TestServer> StartAsync(CancellationToken cancellationToken)
    {
        _host = new HostBuilder().ConfigureWebHost(web => web
            .UseTestServer()
            .ConfigureLogging(logging => logging.AddProvider(Folder.Log))
            .ConfigureServices(services =>
            {
                services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TokenHandler>("test", null);
                services.AddAuthorization();
                services.AddSingleton(Folder.Paths);
                services.AddSingleton(TestFolder.Encoder(Program));
                services.AddSingleton(this);
                services.AddSingleton(Fake.Of<ILibraryManager>(("GetItemById", FindVideo)));
                services.AddSingleton(Fake.Of<IMediaSourceManager>(("GetPlaybackMediaSources", _ => Task.FromResult<IReadOnlyList<MediaSourceInfo>>([Source]))));
                services.AddSingleton(Fake.Of<ISubtitleEncoder>(("GetSubtitles", a =>
                    a[3] is "ass" && a[1] as string == Source.Id && a[2] is 2
                        ? Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(Script)))
                        : throw new NotSupportedException())));
                services.AddSingleton(Fake.Of<IAttachmentExtractor>(("ExtractAllAttachments", a =>
                {
                    FontsFrom.Enqueue((string)a[0]!);
                    return Task.CompletedTask;
                })));
                services.AddSingleton(Fake.Of<IPathManager>(("GetAttachmentFolderPath", _ => Folder.Path)));

                // As in ApiServiceCollectionExtensions.cs, v12.4.
                services.AddMvc(options => options.RespectBrowserAcceptHeader = true)
                    .AddApplicationPart(typeof(OldTVSubtitlesController).Assembly)
                    .AddApplicationPart(typeof(TestServer).Assembly)
                    .AddJsonOptions(options => options.JsonSerializerOptions.PropertyNamingPolicy = null)
                    .AddControllersAsServices();
                new ServiceRegistrator().RegisterServices(services, null!);
            })
            .Configure(app => app.Map("/base", Pipeline).Use((context, next) => next(context)).UseRouting().UseAuthentication().UseAuthorization().UseEndpoints(endpoints => endpoints.MapControllers())))
            .Build();
        await _host.StartAsync(cancellationToken);
        return this;

        static void Pipeline(IApplicationBuilder app)
        {
            app.UseRouting().UseAuthentication().UseAuthorization().UseEndpoints(endpoints => endpoints.MapControllers());
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        Folder.Dispose();
    }

    private static Video? FindVideo(object?[] arguments)
    {
        return arguments is [Guid id, Guid user] && id == VideoId && (user == UserId || user == Guid.Empty) ? new Video { Id = VideoId } : null;
    }

    private sealed class TokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (Request.Query["ApiKey"] != Token)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var user = Request.Headers.TryGetValue("X-Test-User", out var other) ? other.ToString() : UserId.ToString("N");
            var identity = new ClaimsIdentity([new Claim("Jellyfin-UserId", user)], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}

/// <summary>
/// Answers like Jellyfin's own route. The addresses come from Jellyfin's code.
/// </summary>
[ApiController]
[Route("Items/{itemId}/PlaybackInfo")]
public sealed class PlaybackInfoController : ControllerBase
{
    [HttpGet]
    [HttpPost]
    public ActionResult<PlaybackInfoResponse> Get([FromRoute] Guid itemId)
    {
        // Jellyfin works on a copy as well (MediaInfoHelper.cs, v12.4, line 114).
        var source = JsonSerializer.Deserialize<MediaSourceInfo>(JsonSerializer.SerializeToUtf8Bytes(HttpContext.RequestServices.GetRequiredService<TestServer>().Source))!;
        var profile = new DeviceProfile
        {
            SubtitleProfiles =
            [
                new SubtitleProfile { Format = "ass", Method = SubtitleDeliveryMethod.External },
                new SubtitleProfile { Format = "subrip", Method = SubtitleDeliveryMethod.External }
            ]
        };
        var stream = new StreamInfo { ItemId = itemId, MediaSource = source, PlayMethod = PlayMethod.DirectPlay, DeviceProfile = profile };
        foreach (var track in stream.GetSubtitleProfiles(Fake.Of<ITranscoderSupport>(("CanExtractSubtitles", _ => true)), false, "-", TestServer.Token))
        {
            var target = source.MediaStreams[track.Index];
            target.DeliveryMethod = track.DeliveryMethod;
            target.DeliveryUrl = track.Url?.TrimStart('-');
        }

        return new PlaybackInfoResponse { MediaSources = [source], PlaySessionId = "session" };
    }
}
