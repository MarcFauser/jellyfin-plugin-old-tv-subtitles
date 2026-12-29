using System;
using System.IO;
using System.Linq;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OldTVSubtitles.Pictures;
using Jellyfin.Plugin.OldTVSubtitles.Playback;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using Jellyfin.Plugin.OldTVSubtitles.Web;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.OldTVSubtitles.Controllers;

/// <summary>
/// The addresses that <see cref="PlaybackInfoFilter"/> hands out.
/// </summary>
/// <param name="libraryManager">Finds the video.</param>
/// <param name="mediaSourceManager">Finds the file of the video.</param>
/// <param name="subtitleEncoder">Gets the subtitle file, also out of the video file.</param>
[ApiController]
[Route("OldTVSubtitles")]
public sealed class OldTVSubtitlesController(
    ILibraryManager libraryManager,
    IMediaSourceManager mediaSourceManager,
    ISubtitleEncoder subtitleEncoder) : ControllerBase
{
    /// <summary>
    /// Gets a styled subtitle track in a form that an old browser can show.
    /// </summary>
    /// <param name="itemId">The id of the video.</param>
    /// <param name="mediaSourceId">The id of its file.</param>
    /// <param name="index">The number of the subtitle track.</param>
    /// <param name="form">What to send: <c>pictures</c> or <c>text</c>.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <response code="200">The list of what to show when.</response>
    /// <response code="404">There is no such track.</response>
    /// <returns>The list, in the shape of Jellyfin's own subtitles.</returns>
    [HttpGet("{itemId}/{mediaSourceId}/{index}/{form:regex(^(pictures|text)$)}.js")]
    [Authorize]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubtitleTrackInfo>> GetSubtitles(
        [FromRoute] Guid itemId,
        [FromRoute] string mediaSourceId,
        [FromRoute] int index,
        [FromRoute] string form,
        CancellationToken cancellationToken)
    {
        // Empty for an API key, which may see everything.
        _ = Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var userId);
        if (libraryManager.GetItemById<Video>(itemId, userId) is not { } video)
        {
            return NotFound();
        }

        var sources = await mediaSourceManager.GetPlaybackMediaSources(video, null, true, false, cancellationToken).ConfigureAwait(false);
        var source = sources.FirstOrDefault(source => string.Equals(source.Id, mediaSourceId, StringComparison.OrdinalIgnoreCase));
        var track = source?.MediaStreams.FirstOrDefault(stream => stream.Type == MediaStreamType.Subtitle && stream.Index == index);
        if (source is null || track?.Codec is not { } codec || !IsStyled(codec))
        {
            return NotFound();
        }

        string script;
        var file = await subtitleEncoder.GetSubtitles(video, source.Id, index, "ass", 0, 0, true, cancellationToken).ConfigureAwait(false);
        await using (file.ConfigureAwait(false))
        {
            using var reader = new StreamReader(file);
            script = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(form, nameof(SubtitleForm.Pictures), StringComparison.OrdinalIgnoreCase))
        {
            var pictures = HttpContext.RequestServices.GetRequiredService<PictureService>();
            if (await pictures.GetAsync(script, source, cancellationToken).ConfigureAwait(false) is { } drawn)
            {
                return SubtitleEvents.FromPictures(drawn.Set, $"{Root()}OldTVSubtitles/Pictures/{drawn.Key}/");
            }
        }

        return SubtitleEvents.FromText(StyledScript.Read(script));
    }

    /// <summary>
    /// Gets a picture. The browser asks for it without a login, like for every picture in a page.
    /// </summary>
    /// <param name="key">The key of the track, which nobody can guess.</param>
    /// <param name="number">The number of the picture.</param>
    /// <response code="200">The picture.</response>
    /// <response code="404">There is no such picture.</response>
    /// <returns>The picture as WebP.</returns>
    [HttpGet("Pictures/{key:regex(^[[0-9a-f]]{{32}}$)}/{number:int:min(0)}.webp")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult GetPicture([FromRoute] string key, [FromRoute] int number)
    {
        if (HttpContext.RequestServices.GetRequiredService<PictureStore>().ReadPicture(key, number) is not { } picture)
        {
            return NotFound();
        }

        // A changed picture has another key.
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(picture, "image/webp");
    }

    private static bool IsStyled(string codec)
    {
        return string.Equals(codec, "ass", StringComparison.OrdinalIgnoreCase)
            || string.Equals(codec, "ssa", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Finds out how the page gets to the server. A page that the server delivers itself is
    /// <c>.../web/index.html</c>, and going one folder up works behind every proxy. A page from
    /// elsewhere sends its origin and needs the full address.
    /// </summary>
    private string Root()
    {
        return Request.Headers.Origin.Count == 0 ? "../" : $"{Request.Scheme}://{Request.Host}{Request.PathBase}/";
    }
}
