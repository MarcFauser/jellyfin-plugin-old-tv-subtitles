using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// Gets the pictures of a subtitle track: from the cache, or drawn now.
/// </summary>
/// <param name="store">Keeps what was drawn.</param>
/// <param name="drawer">Draws.</param>
/// <param name="fonts">Gets the fonts out of the video file.</param>
/// <param name="paths">Knows where the fonts are put.</param>
/// <param name="lifetime">Says when the server stops.</param>
/// <param name="logger">Takes note of what was drawn and what failed.</param>
internal sealed class PictureService(
    PictureStore store,
    PictureDrawer drawer,
    IAttachmentExtractor fonts,
    IPathManager paths,
    IHostApplicationLifetime lifetime,
    ILogger<PictureService> logger) : IDisposable
{
    /// <summary>
    /// The most moments of a track. An episode has 200 to 600. A film full of moving signs gets longer
    /// steps instead of more pictures.
    /// </summary>
    private const int MostMoments = 2000;

    /// <summary>How long a TV waits for pictures before it gets plain text.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    /// <summary>How long drawing may take at all. It goes on after a TV has given up, for the next time.</summary>
    private static readonly TimeSpan _limit = TimeSpan.FromMinutes(5);

    /// <summary>One drawing keeps the processor busy enough. It also means that two TVs that ask for the same track share it.</summary>
    private readonly SemaphoreSlim _oneAtATime = new(1);

    /// <summary>The keys that could not be drawn. Only read and changed by the one that draws.</summary>
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the pictures of a track and draws them if necessary.
    /// </summary>
    /// <param name="script">The subtitle file.</param>
    /// <param name="source">The video it belongs to.</param>
    /// <param name="cancellationToken">Stops waiting, but not the drawing.</param>
    /// <returns>The key of the track and its pictures, or <c>null</c> when there are none.</returns>
    public async Task<(string Key, PictureSet Set)?> GetAsync(string script, MediaSourceInfo source, CancellationToken cancellationToken)
    {
        var canvas = Canvas.For(source.VideoStream);
        var key = KeyOf(script, source, canvas);
        if (store.Read(key) is { } stored)
        {
            return (key, stored);
        }

        try
        {
            var set = await DrawAsync(key, script, source, canvas).WaitAsync(_patience, cancellationToken).ConfigureAwait(false);
            return set is null ? null : (key, set);
        }
        catch (TimeoutException)
        {
            logger.LogWarning("Drawing the subtitles of {Path} takes too long. The TV gets plain text this time", source.Path);
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _oneAtATime.Dispose();

    /// <summary>
    /// Makes a key that changes with everything the pictures depend on. The version of the plugin stands
    /// for the drawing itself. The key is also what keeps the pictures private: their address needs no
    /// login, and nobody can guess it.
    /// </summary>
    private static string KeyOf(string script, MediaSourceInfo source, Canvas canvas)
    {
        var parts = string.Create(
            CultureInfo.InvariantCulture,
            $"{typeof(PictureService).Assembly.GetName().Version}|{source.Path}|{File.GetLastWriteTimeUtc(source.Path).Ticks}|{canvas.Width}x{canvas.Height}|{canvas.OriginalSize}|{script}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(parts)).AsSpan(0, 16));
    }

    private async Task<PictureSet?> DrawAsync(string key, string script, MediaSourceInfo source, Canvas canvas)
    {
        await _oneAtATime.WaitAsync(lifetime.ApplicationStopping).ConfigureAwait(false);
        try
        {
            // Somebody else may have done it, or failed, in the meantime.
            if (store.Read(key) is { } stored)
            {
                return stored;
            }

            if (_failed.Contains(key))
            {
                return null;
            }

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
            stop.CancelAfter(_limit);
            return await DrawNowAsync(key, script, source, canvas, stop.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (!lifetime.ApplicationStopping.IsCancellationRequested)
        {
            // Whatever it was, the viewer still gets plain text.
            logger.LogError(ex, "The subtitles of {Path} could not be drawn. Until the next start of the server they are sent as plain text", source.Path);
            _failed.Add(key);
            return null;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task<PictureSet> DrawNowAsync(string key, string script, MediaSourceInfo source, Canvas canvas, CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetTimestamp();
        string? fontFolder = null;
        if (source.MediaAttachments.Count > 0)
        {
            await fonts.ExtractAllAttachments(source.Path, source, cancellationToken).ConfigureAwait(false);
            fontFolder = paths.GetAttachmentFolderPath(source.Id);
        }

        var moments = Timeline.Cut(StyledScript.Read(script), true, MostMoments);
        Directory.CreateDirectory(store.Folder);
        var scriptPath = Path.Combine(store.Folder, key + ".ass");
        try
        {
            await File.WriteAllTextAsync(scriptPath, StyledScript.WithoutFades(script), cancellationToken).ConfigureAwait(false);
            var (set, pictures) = await drawer.DrawAsync(new DrawingOrder(scriptPath, fontFolder, canvas, moments), cancellationToken).ConfigureAwait(false);
            store.Write(key, set, pictures);
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Drew the subtitles of {Path}: {Count} pictures, {Size:N0} KB, {Seconds:N1} s",
                    source.Path,
                    pictures.Count,
                    pictures.Sum(static picture => (long)picture.Length) / 1024,
                    TimeProvider.System.GetElapsedTime(started).TotalSeconds);
            }

            return set;
        }
        finally
        {
            File.Delete(scriptPath);
        }
    }
}
