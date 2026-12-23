// <copyright file="PngPicture.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Buffers.Binary;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Text;

    /// <summary>
    /// Reads and writes the PNGs our own pages make and serve: 8 bits a channel, RGB or RGBA, not interlaced.  Written here
    /// rather than taken from an image package because a decoder of strangers' files is worth keeping this small.
    /// </summary>
    /// <param name="Width">The width in pixels.</param>
    /// <param name="Height">The height in pixels.</param>
    /// <param name="Rgba">The pixels: red, green, blue and opacity, a byte each, row by row.</param>
    public sealed record PngPicture(int Width, int Height, byte[] Rgba)
    {
        /// <summary>The largest side read, whatever a caller allows.</summary>
        public const int LargestSide = 4096;

        private const int HeaderLength = 13;

        private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
        {
            var c = (uint)n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            return c;
        }).ToArray();

        private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

        /// <summary>
        /// Reads a PNG.  Its size is checked from its header before anything is unpacked, and unpacking stops at the bytes that
        /// size needs, so a small file can't expand into a large one.
        /// </summary>
        /// <param name="png">The file.</param>
        /// <param name="isAllowedSize">Whether to go on with a picture this wide and high; any up to <see cref="LargestSide"/> when null.</param>
        /// <returns>The picture; null if it isn't one this reads, is damaged, or isn't an allowed size.</returns>
        public static PngPicture? Decode(byte[] png, Func<int, int, bool>? isAllowedSize = null)
        {
            ArgumentNullException.ThrowIfNull(png);
            if (!png.AsSpan().StartsWith(Signature))
            {
                return null;
            }

            int width = 0, height = 0, channels = 0;
            var ended = false;
            using var data = new MemoryStream();
            for (var offset = Signature.Length; !ended;)
            {
                if (png.Length - offset < 12)
                {
                    return null;
                }

                var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
                if (length < 0 || length > png.Length - offset - 12)
                {
                    return null;
                }

                var typed = png.AsSpan(offset + 4, 4 + length);
                if (BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8 + length)) != Crc(typed))
                {
                    return null;
                }

                var type = Encoding.ASCII.GetString(typed[..4]);
                var body = typed[4..];

                // The header is first and only once: a second one could change the size after it was checked.
                if ((type == "IHDR") != (channels == 0))
                {
                    return null;
                }

                switch (type)
                {
                    case "IHDR":
                        if (length != HeaderLength)
                        {
                            return null;
                        }

                        width = BinaryPrimitives.ReadInt32BigEndian(body);
                        height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                        var (depth, colour, interlace) = (body[8], body[9], body[12]);
                        channels = colour switch { 6 => 4, 2 => 3, _ => 0 };
                        if (depth != 8 || channels == 0 || interlace != 0 || width is <= 0 or > LargestSide || height is <= 0 or > LargestSide || isAllowedSize?.Invoke(width, height) == false)
                        {
                            return null;
                        }

                        break;
                    case "IDAT":
                        data.Write(body);
                        break;
                    case "IEND":
                        ended = true;
                        break;
                }

                offset += 12 + length;
            }

            var stride = width * channels;
            var raw = new byte[(stride + 1) * height];
            data.Position = 0;
            using (var inflate = new ZLibStream(data, CompressionMode.Decompress))
            {
                try
                {
                    inflate.ReadExactly(raw);
                }
                catch (Exception exception) when (exception is EndOfStreamException or InvalidDataException)
                {
                    return null;
                }
            }

            return Unfilter(raw, stride, height, channels) is { } rows ? new PngPicture(width, height, ToRgba(rows, channels)) : null;
        }

        /// <summary>Writes the picture as a PNG: its pixels and nothing else, whatever the file it came from carried.</summary>
        /// <returns>The file.</returns>
        public byte[] Encode()
        {
            var stride = this.Width * 4;
            using var compressed = new MemoryStream();
            using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                for (var y = 0; y < this.Height; y++)
                {
                    deflate.WriteByte(0);
                    deflate.Write(this.Rgba, y * stride, stride);
                }
            }

            var header = new byte[HeaderLength];
            BinaryPrimitives.WriteInt32BigEndian(header, this.Width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), this.Height);
            header[8] = 8;
            header[9] = 6;

            using var png = new MemoryStream();
            png.Write(Signature);
            WriteChunk(png, "IHDR", header);
            WriteChunk(png, "IDAT", compressed.ToArray());
            WriteChunk(png, "IEND", []);
            return png.ToArray();
        }

        /// <summary>Undoes each row's filter (PNG specification, section 9).</summary>
        private static byte[]? Unfilter(byte[] raw, int stride, int height, int channels)
        {
            var rows = new byte[stride * height];
            var before = new byte[stride];
            for (var y = 0; y < height; y++)
            {
                var filter = raw[y * (stride + 1)];
                if (filter > 4)
                {
                    return null;
                }

                var source = raw.AsSpan((y * (stride + 1)) + 1, stride);
                var row = rows.AsSpan(y * stride, stride);
                var above = y > 0 ? rows.AsSpan((y - 1) * stride, stride) : before;
                for (var x = 0; x < stride; x++)
                {
                    int a = x >= channels ? row[x - channels] : 0, b = above[x], c = x >= channels ? above[x - channels] : 0;
                    row[x] = (byte)(source[x] + filter switch
                    {
                        1 => a,
                        2 => b,
                        3 => (a + b) / 2,
                        4 => Paeth(a, b, c),
                        _ => 0,
                    });
                }
            }

            return rows;
        }

        private static byte[] ToRgba(byte[] rows, int channels)
        {
            if (channels == 4)
            {
                return rows;
            }

            var rgba = new byte[rows.Length / channels * 4];
            for (int from = 0, to = 0; from < rows.Length; from += channels, to += 4)
            {
                rows.AsSpan(from, 3).CopyTo(rgba.AsSpan(to));
                rgba[to + 3] = 255;
            }

            return rgba;
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        private static void WriteChunk(MemoryStream png, string type, ReadOnlySpan<byte> body)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
            png.Write(number);
            var typed = new byte[4 + body.Length];
            Encoding.ASCII.GetBytes(type, typed);
            body.CopyTo(typed.AsSpan(4));
            png.Write(typed);
            BinaryPrimitives.WriteUInt32BigEndian(number, Crc(typed));
            png.Write(number);
        }

        private static uint Crc(ReadOnlySpan<byte> bytes)
        {
            var c = 0xFFFFFFFFu;
            foreach (var b in bytes)
            {
                c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
            }

            return c ^ 0xFFFFFFFFu;
        }
    }
}
