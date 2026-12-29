namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// A picture and its place. The place is in percent of the video picture, without black bars.
/// </summary>
/// <param name="Picture">The number of the picture within its set.</param>
/// <param name="Left">The distance from the left edge.</param>
/// <param name="Top">The distance from the top.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal sealed record PicturePart(int Picture, double Left, double Top, double Width, double Height);
