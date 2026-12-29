using System.Collections.Generic;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// What is on the screen during a stretch of time. Both times are milliseconds from the start of the
/// video.
/// </summary>
/// <param name="Start">The start.</param>
/// <param name="End">The end.</param>
/// <param name="Text">The same as plain text.</param>
/// <param name="Parts">The pictures, at least one.</param>
internal sealed record DrawnMoment(long Start, long End, string Text, IReadOnlyList<PicturePart> Parts);
