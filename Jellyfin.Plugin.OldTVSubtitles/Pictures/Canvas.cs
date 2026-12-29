using System;
using System.Globalization;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// The size in which subtitles are drawn: the shape of the video picture, as large as it gets on a
/// Full HD screen. LG's apps have no more pixels than that, even on a 4K TV.
/// </summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="OriginalSize">
/// The size of the video as ffmpeg writes it. Some files measure blur and outlines in its pixels.
/// <c>null</c> when it is not known or its pixels are not square.
/// </param>
internal sealed record Canvas(int Width, int Height, string? OriginalSize)
{
    private const int ScreenWidth = 1920;
    private const int ScreenHeight = 1080;

    /// <summary>
    /// Finds the size for a video.
    /// </summary>
    /// <param name="video">The video stream, if there is one.</param>
    /// <returns>The size.</returns>
    public static Canvas For(MediaStream? video)
    {
        if (video is not { Width: > 0 and var width, Height: > 0 and var height })
        {
            return new Canvas(ScreenWidth, ScreenHeight, null);
        }

        // Jellyfin's ratio is rounded (2.35 for 2.4), so it only serves where the size does not say it.
        var ratio = (double)width / height;
        var isStretched = video.IsAnamorphic == true && ReadRatio(video.AspectRatio) is not null;
        if (isStretched)
        {
            ratio = ReadRatio(video.AspectRatio)!.Value;
        }

        var size = ratio > (double)ScreenWidth / ScreenHeight
            ? (Width: ScreenWidth, Height: (int)Math.Round(ScreenWidth / ratio))
            : (Width: (int)Math.Round(ScreenHeight * ratio), Height: ScreenHeight);
        return new Canvas(
            Math.Max(size.Width, 1),
            Math.Max(size.Height, 1),
            isStretched ? null : string.Create(CultureInfo.InvariantCulture, $"{width}x{height}"));
    }

    private static double? ReadRatio(string? text)
    {
        var parts = (text ?? string.Empty).Split(':');
        if (parts.Length == 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var height)
            && width > 0
            && height > 0)
        {
            return width / height;
        }

        return null;
    }
}
