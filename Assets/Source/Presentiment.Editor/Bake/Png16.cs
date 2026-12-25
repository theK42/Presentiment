using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Presentiment.EditorTools
{
    // PNGs with 16 bits a channel. Unity's encoder takes such data but writes 8, and toon shading shows every one of
    // those steps in a normal map as a jagged edge.
    internal static class Png16
    {
        private static readonly uint[] Table = MakeTable();

        // Rows from the bottom up, as in a Texture2D. Values are 0 to 1.
        public static void Write(string path, int size, Vector4[] pixels)
        {
            const int pixel = 8;
            var stride = size * pixel;
            var raw = new byte[size * (stride + 1)];
            var row = new byte[stride];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                    for (var k = 0; k < 4; k++)
                    {
                        var value = (ushort)Mathf.RoundToInt(Mathf.Clamp01(pixels[(size - 1 - y) * size + x][k]) * 65535f);
                        row[x * pixel + 2 * k] = (byte)(value >> 8);
                        row[x * pixel + 2 * k + 1] = (byte)value;
                    }

                // The "Sub" filter: each byte less the one a pixel before.
                var at = y * (stride + 1);
                raw[at++] = 1;
                for (var i = 0; i < stride; i++) raw[at + i] = (byte)(row[i] - (i >= pixel ? row[i - pixel] : 0));
            }

            using var data = new MemoryStream();
            data.WriteByte(0x78);
            data.WriteByte(0x9c);
            using (var deflate = new DeflateStream(data, System.IO.Compression.CompressionLevel.Optimal, true)) deflate.Write(raw, 0, raw.Length);
            uint a = 1, b = 0;
            foreach (var value in raw)
            {
                a = (a + value) % 65521;
                b = (b + a) % 65521;
            }

            data.Write(Big(b << 16 | a), 0, 4);

            using var file = File.Create(path);
            file.Write(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }, 0, 8);
            var header = new byte[13];
            Big((uint)size).CopyTo(header, 0);
            Big((uint)size).CopyTo(header, 4);
            header[8] = 16; // bits a channel
            header[9] = 6;  // RGBA
            Chunk(file, "IHDR", header);
            Chunk(file, "IDAT", data.ToArray());
            Chunk(file, "IEND", Array.Empty<byte>());
        }

        private static void Chunk(Stream file, string type, byte[] data)
        {
            var body = new byte[4 + data.Length];
            for (var i = 0; i < 4; i++) body[i] = (byte)type[i];
            data.CopyTo(body, 4);
            var crc = 0xffffffff;
            foreach (var value in body) crc = Table[(crc ^ value) & 0xff] ^ (crc >> 8);
            file.Write(Big((uint)data.Length), 0, 4);
            file.Write(body, 0, body.Length);
            file.Write(Big(~crc), 0, 4);
        }

        private static byte[] Big(uint value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

        private static uint[] MakeTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                var c = n;
                for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1;
                table[n] = c;
            }

            return table;
        }
    }
}
