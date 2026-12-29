using System;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.OldTVSubtitles.Pictures;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

public sealed class PictureStoreTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef";

    private static readonly PictureSet _set = new(16.0 / 9, [
        new DrawnMoment(1000, 2000, "Größer & <b>", [new PicturePart(0, 12.345, 80.5, 40, 9.259), new PicturePart(1, 0, 0, 1, 1)]),
        new DrawnMoment(2000, 3000, string.Empty, [new PicturePart(1, 0, 0, 1, 1)])
    ]);

    private readonly TestFolder _folder = new();

    private string File => Path.Combine(_folder.Store.Folder, Key + ".zip");

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void WhatIsStoredComesBack()
    {
        _folder.Store.Write(Key, _set, [[1, 2, 3], [4]]);

        var set = _folder.Store.Read(Key);
        Assert.Equal(_set.AspectRatio, set!.AspectRatio);
        Assert.Equal(_set.Moments.Select(moment => (moment.Start, moment.End, moment.Text)), set.Moments.Select(moment => (moment.Start, moment.End, moment.Text)));
        Assert.Equal(_set.Moments.SelectMany(moment => moment.Parts), set.Moments.SelectMany(moment => moment.Parts));
        Assert.Equal([1, 2, 3], _folder.Store.ReadPicture(Key, 0));
        Assert.Equal([4], _folder.Store.ReadPicture(Key, 1));
        Assert.Equal([File], Directory.GetFiles(_folder.Store.Folder));
    }

    [Fact]
    public void WhatWasNeverStoredIsNotThere()
    {
        Assert.Null(_folder.Store.Read(Key));
        Assert.Null(_folder.Store.ReadPicture(Key, 0));

        _folder.Store.Write(Key, _set, [[1]]);

        Assert.Null(_folder.Store.ReadPicture(Key, 1));
        Assert.Null(_folder.Store.ReadPicture(Key.Replace('0', '1'), 0));
        Assert.Empty(_folder.Log.Entries);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void ADamagedFileIsReplaced(int length)
    {
        _folder.Store.Write(Key, _set, [new byte[500], [4]]);
        using (var file = System.IO.File.OpenWrite(File))
        {
            file.SetLength(length);
        }

        Assert.Null(_folder.Store.Read(Key));
        Assert.Contains("drawn again", Assert.Single(_folder.Log.Of(LogLevel.Warning)), StringComparison.Ordinal);

        _folder.Store.Write(Key, _set, [[1], [4]]);
        Assert.NotNull(_folder.Store.Read(Key));
    }

    /// <summary>Jellyfin deletes what was not written for 30 days.</summary>
    [Fact]
    public void WhatIsWatchedStays()
    {
        _folder.Store.Write(Key, _set, [[1]]);
        System.IO.File.SetLastWriteTimeUtc(File, DateTime.UtcNow.AddDays(-29));

        Assert.NotNull(_folder.Store.Read(Key));

        Assert.InRange(System.IO.File.GetLastWriteTimeUtc(File), DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
    }
}
