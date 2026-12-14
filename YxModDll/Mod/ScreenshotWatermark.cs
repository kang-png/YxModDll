using System;
using System.IO;
using System.IO.Compression;

namespace YxModDll.Mod
{
    // YXJ1. The same yxPS bytes travel in the image luminance, independently of PNG metadata.
    // Unity stores RGB rows bottom-up. JPEG blocks start at the top, including for heights like 900.
    internal static class ScreenshotWatermark
    {
        private const int Header = 12, Bits = 12, Copies = 3, HeaderCopies = 5;
        private const int HeaderSlots = Header * Bits * HeaderCopies;
        private const int Bands = 5, Step = 12;
        private static readonly float[] Basis = BuildBasis();
        private static readonly int[] Codes = BuildCodes();

        internal static bool Embed(byte[] rgb, int width, int height, byte[] pose)
        {
            if (pose.Length == 0 || pose.Length > ushort.MaxValue || !Valid(rgb, width, height)) return false;
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(0x314a5859); // YXJ1
            writer.Write((ushort)pose.Length);
            writer.Write((ushort)0);
            writer.Write(~PanoramaScreenshot.UpdateCrc(uint.MaxValue, pose, 0, pose.Length));
            using (var deflate = new DeflateStream(stream, CompressionLevel.Fastest, true))
                deflate.Write(pose, 0, pose.Length);
            int size = (int)stream.Length - Header;
            int capacity = width / 8 * (height / 8) * Bands;
            if (size > ushort.MaxValue || HeaderSlots + size * Bits * Copies > capacity) return false;
            stream.Position = 6;
            writer.Write((ushort)size);
            var packet = stream.GetBuffer();
            var slots = Shuffle(capacity);
            var marks = new sbyte[capacity];
            Place(packet, 0, Header, HeaderCopies, slots, 0, marks);
            Place(packet, Header, size, Copies, slots, HeaderSlots, marks);
            Transform(rgb, width, height, marks, null);
            return true;
        }

        internal static byte[] Read(byte[] rgb, int width, int height)
        {
            if (!Valid(rgb, width, height)) return null;
            int capacity = width / 8 * (height / 8) * Bands;
            if (capacity < HeaderSlots) return null;
            var values = new float[capacity];
            Transform(rgb, width, height, null, values);
            var slots = Shuffle(capacity);
            var header = Recover(values, slots, 0, Header, HeaderCopies);
            if (BitConverter.ToInt32(header, 0) != 0x314a5859) return null;
            int length = BitConverter.ToUInt16(header, 4);
            int size = BitConverter.ToUInt16(header, 6);
            if (length == 0 || size == 0 || HeaderSlots + size * Bits * Copies > capacity) return null;
            var compressed = Recover(values, slots, HeaderSlots, size, Copies);
            using var input = new MemoryStream(compressed, false);
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            var data = new byte[length];
            try
            {
                for (int offset = 0; offset < length;)
                {
                    int n = deflate.Read(data, offset, length - offset);
                    if (n == 0) return null;
                    offset += n;
                }
                if (deflate.ReadByte() != -1) return null;
            }
            catch (InvalidDataException) { return null; }
            return ~PanoramaScreenshot.UpdateCrc(uint.MaxValue, data, 0, length) == BitConverter.ToUInt32(header, 8)
                ? data : null;
        }

        private static bool Valid(byte[] rgb, int width, int height) =>
            width >= 8 && height >= 8 && (rgb.LongLength == (long)width * height * 3 ||
                                         rgb.LongLength == (long)width * height * 4);

        // Fixed PRNG across Mono/.NET versions. Different copies of a bit land in unrelated blocks.
        private static int[] Shuffle(int count)
        {
            uint state = 0x594a5031;
            var slots = new int[count];
            for (int i = 0; i < count; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                int j = (int)(state % (uint)(i + 1));
                slots[i] = slots[j];
                slots[j] = i;
            }
            return slots;
        }

        // Systematic Hamming(12,8), with four parity bits following the data byte.
        private static int[] BuildCodes()
        {
            var codes = new int[256];
            int[] masks = { 0x5b, 0x6d, 0x8e, 0xf0 };
            for (int i = 0; i < 256; i++)
            {
                int code = i;
                for (int p = 0; p < masks.Length; p++)
                    for (int v = i & masks[p]; v != 0; v &= v - 1) code ^= 1 << (8 + p);
                codes[i] = code;
            }
            return codes;
        }

        private static void Place(byte[] data, int start, int size, int copies, int[] slots, int pos, sbyte[] marks)
        {
            for (int i = 0; i < size; i++)
                for (int k = 0; k < Bits; k++)
                {
                    int bit = (Codes[data[start + i]] >> k) & 1;
                    for (int j = 0; j < copies; j++) marks[slots[pos++]] = (sbyte)(1 + bit);
                }
        }

        private static byte[] Recover(float[] values, int[] slots, int pos, int size, int copies)
        {
            var result = new byte[size];
            var scores = new float[Bits];
            for (int i = 0; i < size; i++)
            {
                int code = 0;
                for (int k = 0; k < Bits; k++)
                {
                    float sum = 0;
                    for (int j = 0; j < copies; j++)
                        sum += (float)Math.Cos(values[slots[pos++]] * (Math.PI / Step));
                    scores[k] = Math.Abs(sum);
                    if (sum < 0) code |= 1 << k;
                }
                // Use confidence from all copies to choose the nearest valid codeword.
                int best = code & 255;
                if (Codes[best] != code)
                {
                    float min = float.MaxValue;
                    for (int b = 0; b < 256; b++)
                    {
                        int diff = Codes[b] ^ code;
                        float cost = 0;
                        for (int k = 0; diff != 0; k++, diff >>= 1)
                            if ((diff & 1) != 0) cost += scores[k];
                        if (cost < min) { min = cost; best = b; }
                    }
                }
                result[i] = (byte)best;
            }
            return result;
        }

        // Only the five lowest non-DC coefficients are needed: (1,0), (0,1), (1,1), (2,0), (0,2).
        private static float[] BuildBasis()
        {
            var basis = new float[64 * Bands];
            for (int y = 0, i = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    double u = (2 * x + 1) * Math.PI / 16, v = (2 * y + 1) * Math.PI / 16;
                    basis[i++] = (float)(Math.Cos(u) / Math.Sqrt(32));
                    basis[i++] = (float)(Math.Cos(v) / Math.Sqrt(32));
                    basis[i++] = (float)(Math.Cos(u) * Math.Cos(v) / 4);
                    basis[i++] = (float)(Math.Cos(2 * u) / Math.Sqrt(32));
                    basis[i++] = (float)(Math.Cos(2 * v) / Math.Sqrt(32));
                }
            return basis;
        }

        private static void Transform(byte[] rgb, int width, int height, sbyte[] marks, float[] values)
        {
            int pixel = rgb.Length / (width * height), stride = width * pixel;
            var basis = Basis;
            var coeff = new float[Bands];
            int slot = 0;
            for (int y = height - 1; y >= 7; y -= 8)
                for (int x = 0; x <= width - 8; x += 8, slot += Bands)
                {
                    if (marks != null && (marks[slot] | marks[slot+1] | marks[slot+2] | marks[slot+3] | marks[slot+4]) == 0)
                        continue;
                    int origin = y * stride + x * pixel;
                    float a = 0, b = 0, c = 0, d = 0, e = 0;
                    int sum = 0, t = 0;
                    for (int row = 0; row < 8; row++)
                    {
                        int p = origin - stride * row;
                        for (int col = 0; col < 8; col++, p += pixel)
                        {
                            int luma = (77 * rgb[p] + 150 * rgb[p+1] + 29 * rgb[p+2] + 128) >> 8;
                            sum += luma;
                            a += luma * basis[t++]; b += luma * basis[t++]; c += luma * basis[t++];
                            d += luma * basis[t++]; e += luma * basis[t++];
                        }
                    }
                    if (marks == null)
                    {
                        values[slot] = a; values[slot+1] = b; values[slot+2] = c;
                        values[slot+3] = d; values[slot+4] = e;
                        continue;
                    }
                    coeff[0] = a; coeff[1] = b; coeff[2] = c; coeff[3] = d; coeff[4] = e;
                    for (int k = 0; k < Bands; k++)
                    {
                        int bit = marks[slot + k] - 1;
                        float v = coeff[k];
                        coeff[k] = bit < 0 ? 0 : (float)((Math.Round((v / Step - bit) / 2) * 2 + bit) * Step - v);
                    }
                    // Leave headroom for the AC signal in near-black and near-white blocks.
                    int bias = sum < 4 * 64 ? 4 : sum > 251 * 64 ? -4 : 0;
                    t = 0;
                    for (int row = 0; row < 8; row++)
                    {
                        int p = origin - stride * row;
                        for (int col = 0; col < 8; col++, p += pixel)
                        {
                            float delta = coeff[0] * basis[t++] + coeff[1] * basis[t++] + coeff[2] * basis[t++]
                                        + coeff[3] * basis[t++] + coeff[4] * basis[t++];
                            int change = (int)(delta + (delta < 0 ? -0.5f : 0.5f)) + bias;
                            rgb[p] = Clamp(rgb[p] + change);
                            rgb[p+1] = Clamp(rgb[p+1] + change);
                            rgb[p+2] = Clamp(rgb[p+2] + change);
                        }
                    }
                }
        }

        private static byte Clamp(int v) => v < 0 ? (byte)0 : v > 255 ? (byte)255 : (byte)v;
    }
}
