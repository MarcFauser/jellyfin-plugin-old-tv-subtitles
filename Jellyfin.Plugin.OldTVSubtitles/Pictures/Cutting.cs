using SkiaSharp;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// A part cut out of a full picture.
/// </summary>
/// <param name="Place">Where it was, in pixels.</param>
/// <param name="Picture">The part as WebP. Equal parts share the same array.</param>
internal sealed record Cutting(SKRectI Place, byte[] Picture);
