using System;
using System.Text.RegularExpressions;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OldTVSubtitles.Playback;

/// <summary>
/// Gives styled subtitles another address in the answer to <c>/Items/{id}/PlaybackInfo</c>, when the
/// device that asks cannot draw them.
/// </summary>
/// <remarks>
/// <para>
/// Only the answer can be changed. A device that does not claim to draw ASS in its request gets a video
/// with the subtitles burned in, because the server never converts ASS for playback
/// (<c>MediaStream.SupportsSubtitleConversionTo</c>, v12.4).
/// </para>
/// <para>
/// The answer is a copy made for this request (<c>MediaInfoHelper.cs</c>, v12.4, line 114), so changing
/// it affects nobody else.
/// </para>
/// </remarks>
/// <param name="logger">Takes note of what was changed for whom.</param>
internal sealed partial class PlaybackInfoFilter(ILogger<PlaybackInfoFilter> logger) : IResultFilter
{
    /// <inheritdoc />
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult { Value: PlaybackInfoResponse playback })
        {
            return;
        }

        var userAgent = context.HttpContext.Request.Headers.UserAgent.ToString();
        if (OldBrowser.FormFor(userAgent) is not { } form)
        {
            return;
        }

        var changed = 0;
        foreach (var source in playback.MediaSources)
        {
            foreach (var stream in source.MediaStreams)
            {
                changed += Redirect(stream, form) ? 1 : 0;
            }
        }

        if (changed > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("{Count} styled subtitle(s) are sent as {Form} to {UserAgent}", changed, form, userAgent);
        }
    }

    /// <inheritdoc />
    public void OnResultExecuted(ResultExecutedContext context)
    {
    }

    /// <summary>
    /// Points a stream to the plugin's own subtitles.
    /// </summary>
    /// <remarks>
    /// The web client asks for the address with <c>.js</c> in place of <c>.vtt</c>, and decides by the
    /// codec which renderer it starts.
    /// </remarks>
    private static bool Redirect(MediaStream stream, SubtitleForm form)
    {
        if (stream.Type != MediaStreamType.Subtitle
            || stream.DeliveryMethod != SubtitleDeliveryMethod.External
            || stream.DeliveryUrl is not { } address)
        {
            return false;
        }

        var own = StyledSubtitle().Replace(address, $"/OldTVSubtitles/${{item}}/${{source}}/${{index}}/{form}.vtt");
        if (string.Equals(own, address, StringComparison.Ordinal))
        {
            return false;
        }

        stream.DeliveryUrl = own;
        stream.Codec = "vtt";
        return true;
    }

    // The query stays: it holds the key that lets the device in.
    [GeneratedRegex(@"^/Videos/(?<item>[^/?]+)/(?<source>[^/?]+)/Subtitles/(?<index>[0-9]+)/[0-9]+/Stream\.(ass|ssa)(?=\?|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StyledSubtitle();
}
