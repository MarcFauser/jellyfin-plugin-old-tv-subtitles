using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OldTVSubtitles.Subtitles;
using MediaBrowser.Controller.MediaEncoding;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// Draws subtitles with ffmpeg, which contains the same renderer (libass) as the web client.
/// </summary>
/// <remarks>
/// ffmpeg draws only the moments in which something changes, not the whole length of the video, and
/// hands over plain pixels. Cutting and packing happens here, where the place of each part is needed
/// anyway. That took 2 to 4 seconds for an episode on four cores. Letting ffmpeg write full pictures
/// at a fixed rate took 41.
/// </remarks>
/// <param name="encoder">Knows where ffmpeg is.</param>
internal sealed class PictureDrawer(IMediaEncoder encoder)
{
    /// <summary>
    /// Where Jellyfin's packages for Debian and Ubuntu and its container image put ffmpeg. It comes
    /// first, because the configured one can be a stand-in that sends every job over the network to
    /// another machine, with other fonts.
    /// </summary>
    private const string PackagedProgram = "/usr/lib/jellyfin-ffmpeg/ffmpeg";

    /// <summary>
    /// The most moments for one start of ffmpeg. Their times are twice in the command, and Windows
    /// allows 32,767 characters for it.
    /// </summary>
    private const int MostPerRun = 300;

    /// <summary>
    /// How much is read at once. Windows sets aside as much memory as is asked for, each time, and asking
    /// for whole pictures took four times as long.
    /// </summary>
    private const int ReadSize = 32 * 1024;

    /// <summary>Enough for a few seconds per episode, while other work on the server goes on.</summary>
    private static readonly int _workers = Math.Clamp(Environment.ProcessorCount - 1, 1, 4);

    /// <summary>
    /// Draws a subtitle track.
    /// </summary>
    /// <param name="order">What to draw.</param>
    /// <param name="cancellationToken">Stops the drawing.</param>
    /// <returns>The moments and the pictures they refer to.</returns>
    public async Task<(PictureSet Set, IReadOnlyList<byte[]> Pictures)> DrawAsync(DrawingOrder order, CancellationToken cancellationToken)
    {
        var cutter = new PictureCutter(order.Canvas);
        var drawn = new IReadOnlyList<Cutting>[order.Moments.Count];

        for (var first = 0; first < drawn.Length; first += MostPerRun)
        {
            var start = first;
            var moments = order.Moments.Skip(start).Take(MostPerRun).ToList();
            await RunAsync(order, moments, cutter, (index, cuttings) => drawn[start + index] = cuttings, cancellationToken).ConfigureAwait(false);
        }

        return Arrange(order, drawn);
    }

    /// <summary>
    /// Numbers the pictures and joins moments that look the same.
    /// </summary>
    private static (PictureSet Set, IReadOnlyList<byte[]> Pictures) Arrange(DrawingOrder order, IReadOnlyList<Cutting>[] drawn)
    {
        var canvas = order.Canvas;
        var numbers = new Dictionary<byte[], int>(ReferenceEqualityComparer.Instance);
        var pictures = new List<byte[]>();
        var moments = new List<DrawnMoment>();
        foreach (var (moment, cuttings) in order.Moments.Zip(drawn))
        {
            var parts = cuttings.Select(Place).ToList();
            if (parts.Count == 0)
            {
                continue;
            }

            if (moments.Count > 0 && moments[^1].End == moment.Start && moments[^1].Parts.SequenceEqual(parts))
            {
                moments[^1] = moments[^1] with { End = moment.End };
            }
            else
            {
                moments.Add(new DrawnMoment(moment.Start, moment.End, PlainText.Of(moment.Lines), parts));
            }
        }

        if (moments.Count == 0)
        {
            throw new InvalidOperationException("Nothing is visible in the pictures. The server may have no font for these subtitles.");
        }

        return (new PictureSet((double)canvas.Width / canvas.Height, moments), pictures);

        PicturePart Place(Cutting cutting)
        {
            if (!numbers.TryGetValue(cutting.Picture, out var number))
            {
                number = pictures.Count;
                numbers.Add(cutting.Picture, number);
                pictures.Add(cutting.Picture);
            }

            var place = cutting.Place;
            return new PicturePart(
                number,
                Percent(place.Left, canvas.Width),
                Percent(place.Top, canvas.Height),
                Percent(place.Width, canvas.Width),
                Percent(place.Height, canvas.Height));
        }

        static double Percent(int length, int whole) => Math.Round(100.0 * length / whole, 3);
    }

    /// <summary>
    /// Writes a list of times as an expression that finds the one for picture number N.
    /// </summary>
    private static string TimeOf(IReadOnlyList<Moment> moments, int from, int to)
    {
        if (to - from == 1)
        {
            return moments[from].Middle.ToString(CultureInfo.InvariantCulture);
        }

        var middle = (from + to) / 2;
        return string.Create(CultureInfo.InvariantCulture, $"if(lt(N,{middle}),{TimeOf(moments, from, middle)},{TimeOf(moments, middle, to)})");
    }

    /// <summary>
    /// Reads full pictures as ffmpeg delivers them, and cuts them.
    /// </summary>
    private static void Work(Stream pictures, int count, StrongBox<int> next, PictureCutter cutter, Action<int, IReadOnlyList<Cutting>> keep)
    {
        var frame = new byte[cutter.FrameSize];
        while (true)
        {
            int index;
            lock (next)
            {
                if (next.Value == count)
                {
                    return;
                }

                for (var at = 0; at < frame.Length; at += ReadSize)
                {
                    pictures.ReadExactly(frame, at, Math.Min(ReadSize, frame.Length - at));
                }

                index = next.Value++;
            }

            keep(index, cutter.Cut(frame));
        }
    }

    private async Task RunAsync(
        DrawingOrder order,
        List<Moment> moments,
        PictureCutter cutter,
        Action<int, IReadOnlyList<Cutting>> keep,
        CancellationToken cancellationToken)
    {
        using var ffmpeg = new Process();
        ffmpeg.StartInfo = new ProcessStartInfo(File.Exists(PackagedProgram) ? PackagedProgram : encoder.EncoderPath, Arguments(order, moments))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        ffmpeg.Start();
        try
        {
            var messages = ffmpeg.StandardError.ReadToEndAsync(CancellationToken.None);
            var isComplete = true;

            // Without ffmpeg there is nothing more to read, which ends the workers too.
            await using (cancellationToken.Register(() => ffmpeg.Kill(true)).ConfigureAwait(false))
            {
                // Threads of their own: these read hundreds of MB, one piece after the other, and would
                // keep the threads busy that answer requests.
                var next = new StrongBox<int>();
                var workers = Enumerable.Range(0, _workers).Select(_ => Task.Factory.StartNew(
                    () => Work(ffmpeg.StandardOutput.BaseStream, moments.Count, next, cutter, keep),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default));
                try
                {
                    await Task.WhenAll(workers).ConfigureAwait(false);
                }
                catch (EndOfStreamException)
                {
                    // What ffmpeg says about it is worth more than this exception.
                    isComplete = false;
                }

                await ffmpeg.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            var said = await messages.ConfigureAwait(false);
            if (!isComplete || ffmpeg.ExitCode != 0)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"ffmpeg ended with code {ffmpeg.ExitCode}: {said}"));
            }
        }
        finally
        {
            if (!ffmpeg.HasExited)
            {
                ffmpeg.Kill(true);
            }
        }
    }

    private string[] Arguments(DrawingOrder order, List<Moment> moments)
    {
        // One empty picture per moment, set to its time, for the subtitles to be drawn on, in black and
        // in white. The times after the drawing only keep the output in order. Drawing on BGRA right
        // away would be faster, but ffmpeg 8 and 9 then use the colors of a video, where white is 235.
        var canvas = order.Canvas;
        var original = canvas.OriginalSize is null ? string.Empty : ":original_size=" + canvas.OriginalSize;
        var fonts = order.FontFolder is null ? string.Empty : $":fontsdir='{encoder.EscapeSubtitleFilterPath(order.FontFolder)}'";
        var drawing = string.Create(
            CultureInfo.InvariantCulture,
            $":s={canvas.Width}x{canvas.Height}:r=1:d={moments.Count},format=yuv444p,settb=1/1000,setpts='{TimeOf(moments, 0, moments.Count)}',ass=f='{encoder.EscapeSubtitleFilterPath(order.ScriptPath)}'{fonts}{original}");
        var filters = $"color=black{drawing}[black];color=white{drawing}[white];[black][white]vstack,format=bgra,settb=1,setpts=N";
        return
        [
            "-hide_banner", "-loglevel", "error", "-nostdin",
            "-f", "lavfi", "-i", filters,
            "-fps_mode", "passthrough", "-f", "rawvideo", "-pix_fmt", "bgra", "pipe:1"
        ];
    }
}
