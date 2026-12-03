using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace StudioQoL
{
    /// <summary>
    /// Decodes a PNG into pixels without Unity, so it can run on a worker thread, and shrinks it while doing so.
    /// Only the common 8-bit, non-interlaced formats are handled; anything else is left to Texture2D.LoadImage.
    /// </summary>
    internal static class PngDecoder
    {
        /// <summary>Pixels bottom row first, as Texture2D.SetPixels32 takes them.</summary>
        public static bool TryDecode(byte[] data, int maxWidth, out int outWidth, out int outHeight, out Color32[] pixels)
        {
            outWidth = outHeight = 0;
            pixels = null;

            int width = 0, height = 0, bitDepth = 0, colorType = 0, interlace = 0;
            byte[] palette = null, transparency = null;
            var compressed = new MemoryStream();

            var pos = 8;
            while (pos + 8 <= data.Length)
            {
                var length = BigEndian(data, pos);
                var start = pos + 8;
                if (length < 0 || start + length > data.Length) return false;

                var type = (char)data[pos + 4] + "" + (char)data[pos + 5] + (char)data[pos + 6] + (char)data[pos + 7];
                if (type == "IHDR")
                {
                    width = BigEndian(data, start);
                    height = BigEndian(data, start + 4);
                    bitDepth = data[start + 8];
                    colorType = data[start + 9];
                    interlace = data[start + 12];
                }
                else if (type == "PLTE") palette = Copy(data, start, length);
                else if (type == "tRNS") transparency = Copy(data, start, length);
                else if (type == "IDAT") compressed.Write(data, start, length);
                else if (type == "IEND") break;

                pos = start + length + 4;
            }

            if (bitDepth != 8 || interlace != 0 || width <= 0 || height <= 0 || compressed.Length < 2) return false;

            int channels;
            switch (colorType)
            {
                case 0: channels = 1; break;
                case 2: channels = 3; break;
                case 3: channels = 1; break;
                case 4: channels = 2; break;
                case 6: channels = 4; break;
                default: return false;
            }
            if (colorType == 3 && palette == null) return false;

            var stride = width * channels;
            var raw = new byte[(stride + 1) * height];
            // Skip the 2-byte zlib header, DeflateStream reads the raw deflate data
            using (var inflate = new DeflateStream(new MemoryStream(compressed.GetBuffer(), 2, (int)compressed.Length - 2), CompressionMode.Decompress))
            {
                var total = 0;
                int read;
                while (total < raw.Length && (read = inflate.Read(raw, total, raw.Length - total)) > 0) total += read;
                if (total != raw.Length) return false;
            }

            if (!Unfilter(raw, stride, height, channels)) return false;

            // Box filter by a whole factor, enough for thumbnails
            var factor = Math.Max(1, (width + maxWidth - 1) / maxWidth);
            outWidth = Math.Max(1, width / factor);
            outHeight = Math.Max(1, height / factor);
            pixels = new Color32[outWidth * outHeight];

            if (colorType == 2 || colorType == 6)
            {
                ShrinkRgb(raw, width, height, channels, factor, pixels, outWidth, outHeight);
                return true;
            }

            for (var oy = 0; oy < outHeight; oy++)
            {
                for (var ox = 0; ox < outWidth; ox++)
                {
                    int r = 0, g = 0, b = 0, a = 0, n = 0;
                    for (var sy = oy * factor; sy < (oy + 1) * factor && sy < height; sy++)
                    {
                        var row = sy * (stride + 1) + 1;
                        for (var sx = ox * factor; sx < (ox + 1) * factor && sx < width; sx++)
                        {
                            var p = row + sx * channels;
                            switch (colorType)
                            {
                                case 0:
                                    r += raw[p]; g += raw[p]; b += raw[p];
                                    a += transparency != null && transparency.Length >= 2 && raw[p] == transparency[1] ? 0 : 255;
                                    break;
                                case 2:
                                    r += raw[p]; g += raw[p + 1]; b += raw[p + 2]; a += 255;
                                    break;
                                case 3:
                                    var index = raw[p];
                                    if (index * 3 + 2 < palette.Length)
                                    {
                                        r += palette[index * 3]; g += palette[index * 3 + 1]; b += palette[index * 3 + 2];
                                    }
                                    a += transparency != null && index < transparency.Length ? transparency[index] : 255;
                                    break;
                                case 4:
                                    r += raw[p]; g += raw[p]; b += raw[p]; a += raw[p + 1];
                                    break;
                                default:
                                    r += raw[p]; g += raw[p + 1]; b += raw[p + 2]; a += raw[p + 3];
                                    break;
                            }
                            n++;
                        }
                    }
                    pixels[(outHeight - 1 - oy) * outWidth + ox] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
                }
            }
            return true;
        }

        // One switch per row and pointer loops: the game's old Mono runs per-byte array code several times slower than .NET
        private static unsafe bool Unfilter(byte[] raw, int stride, int height, int bpp)
        {
            fixed (byte* data = raw)
            {
                for (var y = 0; y < height; y++)
                {
                    var filter = data[y * (stride + 1)];
                    var cur = data + y * (stride + 1) + 1;
                    var up = cur - (stride + 1);
                    var first = y == 0;

                    switch (filter)
                    {
                        case 0:
                            break;
                        case 1:
                            for (var x = bpp; x < stride; x++) cur[x] = (byte)(cur[x] + cur[x - bpp]);
                            break;
                        case 2:
                            if (first) break;
                            for (var x = 0; x < stride; x++) cur[x] = (byte)(cur[x] + up[x]);
                            break;
                        case 3:
                            if (first)
                            {
                                for (var x = bpp; x < stride; x++) cur[x] = (byte)(cur[x] + (cur[x - bpp] >> 1));
                                break;
                            }
                            for (var x = 0; x < bpp; x++) cur[x] = (byte)(cur[x] + (up[x] >> 1));
                            for (var x = bpp; x < stride; x++) cur[x] = (byte)(cur[x] + ((cur[x - bpp] + up[x]) >> 1));
                            break;
                        case 4:
                            if (first)
                            {
                                // Up and up-left are 0, Paeth picks left
                                for (var x = bpp; x < stride; x++) cur[x] = (byte)(cur[x] + cur[x - bpp]);
                                break;
                            }
                            for (var x = 0; x < bpp; x++) cur[x] = (byte)(cur[x] + up[x]);
                            for (var x = bpp; x < stride; x++)
                            {
                                int left = cur[x - bpp], above = up[x], upLeft = up[x - bpp];
                                var pa = above - upLeft;
                                var pb = left - upLeft;
                                var pc = pa + pb;
                                if (pa < 0) pa = -pa;
                                if (pb < 0) pb = -pb;
                                if (pc < 0) pc = -pc;
                                cur[x] = (byte)(cur[x] + (pa <= pb && pa <= pc ? left : pb <= pc ? above : upLeft));
                            }
                            break;
                        default:
                            return false;
                    }
                }
            }
            return true;
        }

        /// <summary>Box filter for RGB / RGBA, the formats thumbnails come in, without a per-pixel switch.</summary>
        private static unsafe void ShrinkRgb(byte[] raw, int width, int height, int channels, int factor, Color32[] pixels, int outWidth, int outHeight)
        {
            var stride = width * channels;
            fixed (byte* data = raw)
            fixed (Color32* output = pixels)
            {
                for (var oy = 0; oy < outHeight; oy++)
                {
                    var target = output + (outHeight - 1 - oy) * outWidth;
                    var yEnd = Math.Min((oy + 1) * factor, height);
                    for (var ox = 0; ox < outWidth; ox++)
                    {
                        var xStart = ox * factor;
                        var xEnd = Math.Min(xStart + factor, width);
                        int r = 0, g = 0, b = 0, a = 0, n = 0;
                        for (var sy = oy * factor; sy < yEnd; sy++)
                        {
                            var p = data + sy * (stride + 1) + 1 + xStart * channels;
                            for (var sx = xStart; sx < xEnd; sx++, p += channels)
                            {
                                r += p[0];
                                g += p[1];
                                b += p[2];
                                a += channels == 4 ? p[3] : 255;
                                n++;
                            }
                        }
                        target[ox] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
                    }
                }
            }
        }

        private static int BigEndian(byte[] data, int at)
        {
            return (data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3];
        }

        private static byte[] Copy(byte[] data, int start, int length)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(data, start, copy, 0, length);
            return copy;
        }
    }
}
