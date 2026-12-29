using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using SkiaSharp;

namespace Jellyfin.Plugin.OldTVSubtitles.Pictures;

/// <summary>
/// Cuts what was drawn out of full, mostly empty pictures and packs it. A TV would otherwise have to
/// unpack a whole screen for every line. Safe to use from several threads.
/// </summary>
/// <remarks>
/// Everything is drawn twice, on black and on white. What differs between the two is how much of the
/// background shines through, so this gives the exact opacity. ffmpeg can draw on a transparent
/// background too, but then something that is half transparent comes out with a quarter of the opacity.
/// </remarks>
/// <param name="canvas">The size of the full pictures.</param>
internal sealed class PictureCutter(Canvas canvas)
{
    /// <summary>
    /// The empty rows between two parts that become pictures of their own. A sign at the top and spoken
    /// text at the bottom would otherwise be one picture as large as the screen, and it would be a new
    /// one with each step the sign moves.
    /// </summary>
    private const int Gap = 24;

    /// <summary>Half the size of a picture without loss, and no difference to see on a TV.</summary>
    private const int Quality = 80;

    private const uint Black = 0xFF000000;
    private const uint White = 0xFFFFFFFF;

    private readonly ConcurrentDictionary<string, Lazy<byte[]>> _packed = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the number of bytes of one picture: four for each pixel, on black and on white.
    /// </summary>
    public int FrameSize => canvas.Width * canvas.Height * 2 * sizeof(uint);

    /// <summary>
    /// Cuts one picture.
    /// </summary>
    /// <param name="frame">The picture on black, and right behind it the same on white, as BGRA.</param>
    /// <returns>The parts from top to bottom, none when the picture is empty.</returns>
    public IReadOnlyList<Cutting> Cut(ReadOnlySpan<byte> frame)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(frame);
        var half = canvas.Width * canvas.Height;
        var onBlack = pixels[..half];
        var onWhite = pixels.Slice(half, half);

        var cuttings = new List<Cutting>();
        foreach (var place in FindParts(onBlack, onWhite))
        {
            var part = Compose(onBlack, onWhite, place);

            // The same text is on the screen over many moments while something else moves.
            var fingerprint = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes<uint>(part))) + place.Width;
            var packed = _packed.GetOrAdd(fingerprint, _ => new Lazy<byte[]>(() => Pack(part, place.Size)));
            cuttings.Add(new Cutting(place, packed.Value));
        }

        return cuttings;
    }

    private static byte[] Pack(uint[] pixels, SKSizeI size)
    {
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var picture = SKImage.FromPixelCopy(info, MemoryMarshal.AsBytes<uint>(pixels));
        using var data = picture?.Encode(SKEncodedImageFormat.Webp, Quality)
            ?? throw new InvalidOperationException("A picture could not be packed as WebP.");
        return data.ToArray();
    }

    private List<SKRectI> FindParts(ReadOnlySpan<uint> onBlack, ReadOnlySpan<uint> onWhite)
    {
        var parts = new List<SKRectI>();
        var part = SKRectI.Empty;
        for (var y = 0; y < canvas.Height; y++)
        {
            // Black text does not show on black, nor white text on white.
            var (blackLeft, blackRight) = Extent(onBlack.Slice(y * canvas.Width, canvas.Width), Black);
            var (whiteLeft, whiteRight) = Extent(onWhite.Slice(y * canvas.Width, canvas.Width), White);
            var left = Math.Min(blackLeft, whiteLeft);
            var right = Math.Max(blackRight, whiteRight);
            if (left >= right)
            {
                continue;
            }

            if (part.IsEmpty)
            {
                part = new SKRectI(left, y, right, y + 1);
            }
            else if (y - part.Bottom >= Gap)
            {
                parts.Add(part);
                part = new SKRectI(left, y, right, y + 1);
            }
            else
            {
                part = new SKRectI(Math.Min(part.Left, left), part.Top, Math.Max(part.Right, right), y + 1);
            }
        }

        if (!part.IsEmpty)
        {
            parts.Add(part);
        }

        return parts;

        (int Left, int Right) Extent(ReadOnlySpan<uint> row, uint background)
        {
            var left = row.IndexOfAnyExcept(background);
            return left < 0 ? (canvas.Width, 0) : (left, row.LastIndexOfAnyExcept(background) + 1);
        }
    }

    /// <summary>
    /// Puts a part together from both pictures. On black, the colors are already multiplied by their
    /// opacity, which is what Skia expects.
    /// </summary>
    private uint[] Compose(ReadOnlySpan<uint> onBlack, ReadOnlySpan<uint> onWhite, SKRectI place)
    {
        var part = new uint[place.Width * place.Height];
        var at = 0;
        for (var y = place.Top; y < place.Bottom; y++)
        {
            for (var x = place.Left; x < place.Right; x++)
            {
                var color = onBlack[(y * canvas.Width) + x];
                var green = Green(color);
                var opacity = 255 - Math.Max(Green(onWhite[(y * canvas.Width) + x]) - green, 0);
                part[at++] = opacity == 0 ? 0 : ((uint)opacity << 24) | (color & 0x00FFFFFF);
            }
        }

        return part;

        static int Green(uint pixel) => (int)(pixel >> 8) & 0xFF;
    }
}
