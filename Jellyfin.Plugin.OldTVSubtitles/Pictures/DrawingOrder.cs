using System.Collections.Generic;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// Everything needed to draw a subtitle track.
/// </summary>
/// <param name="ScriptPath">The subtitle file.</param>
/// <param name="FontFolder">The folder with the fonts of the video, if it has any.</param>
/// <param name="Canvas">The size to draw in.</param>
/// <param name="Moments">What to draw, one picture for each.</param>
internal sealed record DrawingOrder(string ScriptPath, string? FontFolder, Canvas Canvas, IReadOnlyList<Moment> Moments);
