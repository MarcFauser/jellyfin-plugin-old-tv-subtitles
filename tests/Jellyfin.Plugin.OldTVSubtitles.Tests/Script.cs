using System.Linq;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

/// <summary>
/// Writes small ASS files. Their coordinates go from 0 to 1920 and 1080.
/// </summary>
internal static class Script
{
    public const string Head = """
        [Script Info]
        ScriptType: v4.00+
        PlayResX: 1920
        PlayResY: 1080
        WrapStyle: 2
        ScaledBorderAndShadow: yes

        [V4+ Styles]
        Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
        Style: Default,Arial,60,&H00FFFFFF,&H000000FF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,3,0,2,20,20,40,1

        [Events]
        Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text

        """;

    public static string Of(string times, string text) => Of((times, text));

    public static string Of(params (string Times, string Text)[] lines)
    {
        return Head + string.Concat(lines.Select(line => $"Dialogue: 0,{line.Times},Default,,0,0,0,,{line.Text}\n"));
    }
}
