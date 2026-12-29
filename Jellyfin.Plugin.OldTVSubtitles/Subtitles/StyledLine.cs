namespace Jellyfin.Plugin.OldTVSubtitles.Subtitles;

/// <summary>
/// One line of a styled subtitle file. All times are milliseconds from the start of the video.
/// </summary>
/// <param name="Start">When the line appears.</param>
/// <param name="End">When it disappears.</param>
/// <param name="Text">What is written, without tags and drawings. Empty for a line that only draws.</param>
/// <param name="IsSign">Whether the line has a place of its own in the picture, unlike spoken text.</param>
/// <param name="MotionStart">When the line starts to move or to change.</param>
/// <param name="MotionEnd">When it stops. The same as <paramref name="MotionStart"/> for a line that stands still.</param>
internal sealed record StyledLine(long Start, long End, string Text, bool IsSign, long MotionStart, long MotionEnd);
