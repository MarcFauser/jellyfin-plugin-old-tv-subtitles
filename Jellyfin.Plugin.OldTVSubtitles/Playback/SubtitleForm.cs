namespace Jellyfin.Plugin.OldTVSubtitles.Playback;

/// <summary>
/// What a device gets instead of styled subtitles. The names are part of the addresses.
/// </summary>
internal enum SubtitleForm
{
    /// <summary>Plain text without fonts, colors and positions.</summary>
    Text,

    /// <summary>Pictures drawn by the server.</summary>
    Pictures
}
