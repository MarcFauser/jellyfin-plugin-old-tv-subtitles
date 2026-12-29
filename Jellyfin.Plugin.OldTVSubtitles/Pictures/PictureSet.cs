using System.Collections.Generic;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// A subtitle track as pictures.
/// </summary>
/// <param name="AspectRatio">Width by height of the video picture.</param>
/// <param name="Moments">What is on the screen when.</param>
internal sealed record PictureSet(double AspectRatio, IReadOnlyList<DrawnMoment> Moments);
