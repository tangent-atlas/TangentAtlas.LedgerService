// <copyright file="PngPictureTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    using System;
    using System.Buffers.Binary;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Text;
    using AtlasLedger.Model;
    using Xunit;

    /// <summary>The PNG reader, on pictures it should read and files made to hurt it.</summary>
    public sealed class PngPictureTests
    {
        [Fact]
        public void APictureIsReadBackAsItWasWritten()
        {
            var picture = Picture(5, 3);
            var read = PngPicture.Decode(picture.Encode());
            Assert.NotNull(read);
            Assert.Equal((5, 3), (read.Width, read.Height));
            Assert.Equal(picture.Rgba, read.Rgba);
        }

        [Fact]
        public void EveryRowFilterIsUndone()
        {
            // RGB, 2 wide and 5 high, a row for each filter; every pixel byte is 10 more than the last in its row's own terms.
            byte[] raw =
            [
                0, 10, 20, 30, 40, 50, 60,
                1, 10, 20, 30, 30, 30, 30,
                2, 0, 0, 0, 0, 0, 0,
                3, 5, 10, 15, 15, 15, 15,
                4, 0, 0, 0, 0, 0, 0,
            ];
            var read = PngPicture.Decode(File(Chunk("IHDR", Header(2, 5, colour: 2)), Chunk("IDAT", Deflate(raw)), Chunk("IEND", [])));
            Assert.NotNull(read);
            byte[] row = [10, 20, 30, 255, 40, 50, 60, 255];
            Assert.Equal(row, read.Rgba[..8]);
            Assert.Equal(row, read.Rgba[8..16]);
            Assert.Equal(row, read.Rgba[16..24]);
            Assert.Equal(row, read.Rgba[24..32]);
            Assert.Equal(row, read.Rgba[32..40]);
        }

        [Fact]
        public void WhateverElseTheFileCarriedIsDropped()
        {
            var secret = Encoding.ASCII.GetBytes("Comment\0taken at home");
            var read = PngPicture.Decode(File(Chunk("IHDR", Header(1, 1)), Chunk("tEXt", secret), Chunk("IDAT", Deflate([0, 1, 2, 3, 4])), Chunk("IEND", [])));
            Assert.NotNull(read);
            Assert.DoesNotContain("taken at home", Encoding.Latin1.GetString(read.Encode()), StringComparison.Ordinal);
        }

        [Fact]
        public void ASizeThatIsNotAllowedIsRefused() =>
            Assert.Null(PngPicture.Decode(Picture(5, 3).Encode(), (width, height) => width == 256 && height == 256));

        [Fact]
        public void ASecondHeaderIsRefused() =>
            Assert.Null(PngPicture.Decode(File(Chunk("IHDR", Header(1, 1)), Chunk("IHDR", Header(4096, 4096)), Chunk("IDAT", Deflate([0, 1, 2, 3, 4])), Chunk("IEND", []))));

        [Fact]
        public void DamagedAndMislabelledFilesAreRefused()
        {
            var good = Picture(5, 3).Encode();
            Assert.Null(PngPicture.Decode([]));
            Assert.Null(PngPicture.Decode(Encoding.ASCII.GetBytes("<svg onload='alert(1)'></svg>")));
            for (var length = 0; length < good.Length; length++)
            {
                Assert.Null(PngPicture.Decode(good[..length]));
            }

            for (var index = 0; index < good.Length; index++)
            {
                var damaged = good.ToArray();
                damaged[index] ^= 0x55;
                Assert.Null(PngPicture.Decode(damaged));
            }
        }

        [Fact]
        public void KindsItDoesNotReadAreRefused()
        {
            var data = Chunk("IDAT", Deflate(new byte[64]));
            Assert.Null(PngPicture.Decode(File(Chunk("IHDR", Header(1, 1, depth: 16)), data, Chunk("IEND", []))));
            Assert.Null(PngPicture.Decode(File(Chunk("IHDR", Header(1, 1, colour: 3)), data, Chunk("IEND", []))));
            Assert.Null(PngPicture.Decode(File(Chunk("IHDR", Header(1, 1, interlace: 1)), data, Chunk("IEND", []))));
            Assert.Null(PngPicture.Decode(File(Chunk("IHDR", Header(0, 1)), data, Chunk("IEND", []))));
            Assert.Null(PngPicture.Decode(File(Chunk("IHDR", Header(1, 1)), Chunk("IDAT", Deflate([9, 1, 2, 3, 4])), Chunk("IEND", []))));   // no such filter
            Assert.Null(PngPicture.Decode(File(Chunk("IHDR", Header(9, 9)), Chunk("IDAT", Deflate([0, 1, 2, 3, 4])), Chunk("IEND", []))));   // too few pixels
        }

        private static PngPicture Picture(int width, int height) =>
            new(width, height, [.. Enumerable.Range(0, width * height * 4).Select(index => (byte)(index * 7))]);

        private static byte[] Header(int width, int height, byte depth = 8, byte colour = 6, byte interlace = 0)
        {
            var header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
            (header[8], header[9], header[12]) = (depth, colour, interlace);
            return header;
        }

        private static byte[] Deflate(byte[] raw)
        {
            using var compressed = new MemoryStream();
            using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflate.Write(raw);
            }

            return compressed.ToArray();
        }

        private static byte[] Chunk(string type, byte[] body)
        {
            byte[] typed = [.. Encoding.ASCII.GetBytes(type), .. body];
            var length = new byte[4];
            var check = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, body.Length);
            BinaryPrimitives.WriteUInt32BigEndian(check, Crc(typed));
            return [.. length, .. typed, .. check];
        }

        private static byte[] File(params byte[][] chunks) => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, .. chunks.SelectMany(chunk => chunk)];

        /// <summary>The PNG checksum, bit by bit: worked out apart from the code under test.</summary>
        private static uint Crc(byte[] bytes)
        {
            var crc = uint.MaxValue;
            foreach (var value in bytes)
            {
                crc ^= value;
                for (var bit = 0; bit < 8; bit++)
                {
                    crc = (crc >> 1) ^ ((crc & 1) * 0xEDB88320u);
                }
            }

            return ~crc;
        }
    }
}
