using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.OldTVSubtitles.Pictures;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.MediaEncoding;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

/// <summary>
/// A cache folder for one test, and the real ffmpeg.
/// </summary>
internal sealed class TestFolder : IDisposable
{
    /// <summary>
    /// The drawing is only worth testing with the program that does it. It is not part of the
    /// repository, and a test that skips itself would not be noticed.
    /// </summary>
    private static readonly string _ffmpeg = Candidates().FirstOrDefault(File.Exists)
        ?? throw new FileNotFoundException("The tests need ffmpeg: in the PATH, or as tmp/ffmpeg/ffmpeg(.exe) in the repository.");

    public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(AppContext.BaseDirectory, "data", Guid.NewGuid().ToString("N"))).FullName;

    public CollectingLogger Log { get; } = new();

    public IApplicationPaths Paths => Fake.Of<IApplicationPaths>(("get_CachePath", _ => Path));

    public PictureStore Store => new(Paths, Log.For<PictureStore>());

    public static IMediaEncoder Encoder(string? program = null)
    {
        return Fake.Of<IMediaEncoder>(
            ("get_EncoderPath", _ => program ?? _ffmpeg),
            // As in MediaEncoder.cs, v12.4.
            ("EscapeSubtitleFilterPath", path => ((string)path[0]!).Replace('\\', '/')
                .Replace(":", "\\:", StringComparison.Ordinal)
                .Replace("'", @"'\\\''", StringComparison.Ordinal)
                .Replace("\"", "\\\"", StringComparison.Ordinal)));
    }

    public string Write(string name, string content)
    {
        var path = System.IO.Path.Combine(Path, name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose() => Directory.Delete(Path, true);

    private static IEnumerable<string> Candidates()
    {
        var name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            yield return System.IO.Path.Combine(folder.FullName, "tmp", "ffmpeg", name);
        }

        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(System.IO.Path.PathSeparator))
        {
            yield return System.IO.Path.Combine(folder, name);
        }
    }
}
