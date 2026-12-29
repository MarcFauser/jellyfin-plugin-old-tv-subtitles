using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// Keeps drawn subtitles in a folder below Jellyfin's cache, one ZIP file for each track.
/// </summary>
/// <remarks>
/// Jellyfin's daily task deletes every file in its cache that was not written for 30 days
/// (<c>DeleteCacheFileTask</c>, v12.4). With a file per picture it could take some of a track and leave
/// the rest. A track that is watched again counts as written, so it stays.
/// </remarks>
/// <param name="paths">Knows the cache folder.</param>
/// <param name="logger">Takes note of damaged files.</param>
internal sealed class PictureStore(IApplicationPaths paths, ILogger<PictureStore> logger)
{
    private const string ListName = "moments.json";

    /// <summary>
    /// Gets the folder, which may not exist yet.
    /// </summary>
    public string Folder => Path.Combine(paths.CachePath, "old-tv-subtitles");

    /// <summary>
    /// Reads what is on the screen when.
    /// </summary>
    /// <param name="key">The key of the track.</param>
    /// <returns>The set, or <c>null</c> when it has to be drawn.</returns>
    public PictureSet? Read(string key)
    {
        var path = PathOf(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            PictureSet? set;
            using (var archive = ZipFile.OpenRead(path))
            {
                var entry = archive.GetEntry(ListName) ?? throw new InvalidDataException($"{ListName} is missing.");
                using var list = entry.Open();
                set = JsonSerializer.Deserialize<PictureSet>(list);
            }

            if (File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-1))
            {
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            }

            return set;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException or UnauthorizedAccessException)
        {
            // Nothing is lost: the pictures are drawn again and replace the file.
            logger.LogWarning(ex, "The stored subtitle pictures in {Path} cannot be read and are drawn again", path);
            return null;
        }
    }

    /// <summary>
    /// Reads one picture.
    /// </summary>
    /// <param name="key">The key of the track.</param>
    /// <param name="number">The number of the picture.</param>
    /// <returns>The picture as WebP, or <c>null</c> when there is no such picture.</returns>
    public byte[]? ReadPicture(string key, int number)
    {
        try
        {
            using var archive = ZipFile.OpenRead(PathOf(key));
            if (archive.GetEntry(NameOf(number)) is not { } entry)
            {
                return null;
            }

            using var stream = entry.Open();
            var picture = new byte[entry.Length];
            stream.ReadExactly(picture);
            return picture;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Stores a track.
    /// </summary>
    /// <param name="key">The key of the track.</param>
    /// <param name="set">What is on the screen when.</param>
    /// <param name="pictures">The pictures by their number.</param>
    public void Write(string key, PictureSet set, IReadOnlyList<byte[]> pictures)
    {
        Directory.CreateDirectory(Folder);

        // Written next to it and moved into place, so nobody ever sees half a file.
        var path = PathOf(key);
        var pending = path + ".tmp";
        using (var file = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create, true))
            {
                using (var list = archive.CreateEntry(ListName, CompressionLevel.Fastest).Open())
                {
                    JsonSerializer.Serialize(list, set);
                }

                for (var number = 0; number < pictures.Count; number++)
                {
                    using var entry = archive.CreateEntry(NameOf(number), CompressionLevel.NoCompression).Open();
                    entry.Write(pictures[number]);
                }
            }

            file.Flush(true);
        }

        File.Move(pending, path, true);
    }

    private static string NameOf(int number) => number.ToString(CultureInfo.InvariantCulture) + ".webp";

    private string PathOf(string key) => Path.Combine(Folder, key + ".zip");
}
