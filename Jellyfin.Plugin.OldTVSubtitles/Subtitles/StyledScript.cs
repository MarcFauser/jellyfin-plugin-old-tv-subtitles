using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.OldTVSubtitles.Subtitles;

/// <summary>
/// Reads what the plugin needs to know from an ASS or SSA file: when something changes on the screen,
/// and the bare text.
/// </summary>
internal static partial class StyledScript
{
    /// <summary>The order of the fields in a file that does not name it.</summary>
    private const string UsualFormat = "Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text";

    /// <summary>
    /// Reads the lines of a file.
    /// </summary>
    /// <param name="script">The content of the file.</param>
    /// <returns>The lines that are visible at some time, sorted by start.</returns>
    public static IReadOnlyList<StyledLine> Read(string script)
    {
        var lines = new List<StyledLine>();
        var fields = FieldNames(UsualFormat);
        var inEvents = false;
        foreach (var row in script.EnumerateLines())
        {
            var line = row.TrimStart('\uFEFF').TrimStart();
            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                inEvents = line.StartsWith("[Events]", StringComparison.OrdinalIgnoreCase);
            }
            else if (inEvents && line.StartsWith("Format:", StringComparison.OrdinalIgnoreCase))
            {
                fields = FieldNames(line["Format:".Length..].ToString());
            }
            else if (inEvents
                && line.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase)
                && ReadLine(line["Dialogue:".Length..].ToString(), fields) is { } dialogue)
            {
                lines.Add(dialogue);
            }
        }

        // Stable, so lines that start together keep the order of the file.
        return lines.OrderBy(static line => line.Start).ToList();
    }

    /// <summary>
    /// Removes fades. The pictures change four times a second at most, which is too slow for one, and
    /// a picture taken in the middle of a fade would stay half transparent.
    /// </summary>
    /// <param name="script">The content of a file.</param>
    /// <returns>The content with lines that are fully there from their start to their end.</returns>
    public static string WithoutFades(string script) => Fade().Replace(script, string.Empty);

    private static string[] FieldNames(string format) => format.Split(',', StringSplitOptions.TrimEntries);

    private static StyledLine? ReadLine(string content, string[] names)
    {
        // The text is the last field and the only one that may contain commas.
        var values = content.Split(',', names.Length);
        if (values.Length < names.Length
            || ReadTime(Value("Start")) is not { } start
            || ReadTime(Value("End")) is not { } end
            || end <= start)
        {
            return null;
        }

        var styled = Value("Text");
        var (from, to) = Motion(styled, Value("Effect"), end - start);
        return new StyledLine(start, end, BareText(styled), Place().IsMatch(styled), start + from, start + to);

        string Value(string name)
        {
            var at = Array.FindIndex(names, field => string.Equals(field, name, StringComparison.OrdinalIgnoreCase));
            return at < 0 ? string.Empty : values[at];
        }
    }

    private static long? ReadTime(string value)
    {
        var time = Time().Match(value);
        if (!time.Success)
        {
            return null;
        }

        return ((((Part(1) * 60) + Part(2)) * 60000) + (Part(3) * 1000)) + (Part(4) * 10);

        long Part(int group) => long.Parse(time.Groups[group].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Finds out from when to when a line changes while it is visible.
    /// </summary>
    /// <returns>Both times in milliseconds from the start of the line.</returns>
    private static (long From, long To) Motion(string styled, string effect, long length)
    {
        if (AlwaysChanging().IsMatch(styled) || !string.IsNullOrWhiteSpace(effect))
        {
            return (0, length);
        }

        long from = length;
        long to = 0;
        foreach (Match change in Change().Matches(styled))
        {
            // \t(t1,t2,...) and \move(x1,y1,x2,y2,t1,t2) may name their times, otherwise they last as long as the line.
            var first = string.Equals(change.Groups["name"].Value, "move", StringComparison.OrdinalIgnoreCase) ? 4 : 0;
            var numbers = change.Groups["arguments"].Value.Split(',', StringSplitOptions.TrimEntries);
            if (numbers.Length > first + 1
                && long.TryParse(numbers[first], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var start)
                && long.TryParse(numbers[first + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var end)
                && end > 0)
            {
                from = Math.Min(from, Math.Clamp(start, 0, length));
                to = Math.Max(to, Math.Clamp(end, 0, length));
            }
            else
            {
                return (0, length);
            }
        }

        return to > from ? (from, to) : (0, 0);
    }

    /// <summary>
    /// Takes the tags and the drawings out of a line. A drawing is written as a list of coordinates in
    /// place of the text.
    /// </summary>
    private static string BareText(string styled)
    {
        var text = new StringBuilder(styled.Length);
        var isDrawing = false;
        var at = 0;
        foreach (Match block in Tags().Matches(styled))
        {
            Append(at, block.Index);
            at = block.Index + block.Length;
            foreach (Match drawing in DrawingMode().Matches(block.Value))
            {
                isDrawing = drawing.Groups[1].ValueSpan.TrimStart('0').Length > 0;
            }
        }

        Append(at, styled.Length);

        var rows = text.Replace("\\N", "\n").Replace("\\n", "\n").Replace("\\h", " ").ToString()
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return string.Join('\n', rows);

        void Append(int from, int to)
        {
            if (!isDrawing)
            {
                text.Append(styled, from, to - from);
            }
        }
    }

    [GeneratedRegex(@"^\s*([0-9]{1,3}):([0-9]{1,2}):([0-9]{1,2})[.:]([0-9]{1,2})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Time();

    [GeneratedRegex(@"\{[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex Tags();

    [GeneratedRegex(@"\\p([0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex DrawingMode();

    [GeneratedRegex(@"\{[^}]*\\(pos|move)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex Place();

    // Karaoke, and the long form of a fade.
    [GeneratedRegex(@"\\([kK][fo]?[0-9]|fade\s*\()", RegexOptions.CultureInvariant)]
    private static partial Regex AlwaysChanging();

    [GeneratedRegex(@"\\fad\s*\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex Fade();

    [GeneratedRegex(@"\\(?<name>t|move)\s*\((?<arguments>[^()\\]*)", RegexOptions.CultureInvariant)]
    private static partial Regex Change();
}
