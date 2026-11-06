using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace YxModDll.Mod.Emoji
{
    // Wire format reference (independent implementation, no account or private key):
    // https://github.com/Ujhhgtg/WeKit/blob/650febaa3717eddd39f5f29a4dfa6dfd37875cb1/scripts/funbox_api_probe.py
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class FunBoxProtocol
    {
        internal const int MaxResponseBytes = 8 * 1024 * 1024;
        private static readonly BigInteger P = Hex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF");
        private static readonly BigInteger N = Hex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123");
        private static readonly Point Generator = new Point(
            Hex("32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7"),
            Hex("BC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0"));
        private static readonly Point ServerPublic = new Point(
            Hex("D185A433AA9DA51E898E8C32F4CB8EB4EB9F8A063E41588670F1789C79CD0142"),
            Hex("1228586967283B151A12D72A039B92C31D527FE0BC4CAA897C114A6AB0B47209"));

        internal sealed class Request
        {
            internal byte[] Body;
            internal string SessionKey;
        }

        internal static Request Prepare(int operation, byte[] payload)
        {
            string key = RandomText(32);
            var writer = new Writer();
            writer.Int(operation);
            writer.Bytes(Tea(key, payload, true));
            writer.Bytes(EncryptKey(Encoding.UTF8.GetBytes(key)));
            writer.Long((DateTime.UtcNow.Ticks - 621355968000000000L) / TimeSpan.TicksPerMillisecond);
            writer.String(RandomText(8));
            writer.Long(payload.Length);
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionMode.Compress, true))
                { byte[] bytes = writer.Build(); gzip.Write(bytes, 0, bytes.Length); }
                return new Request { Body = output.ToArray(), SessionKey = key };
            }
        }

        internal static string Proof(DateTimeOffset now)
        {
            DateTime local = now.LocalDateTime;
            return (((now.UtcDateTime.Ticks - 621355968000000000L) / TimeSpan.TicksPerSecond) * local.Hour + local.DayOfYear).ToString(CultureInfo.InvariantCulture);
        }

        internal static Reader Response(byte[] data, string key)
        {
            var envelope = new Reader(data);
            byte[] encrypted = envelope.Bytes();
            int status = envelope.Int();
            if (status != 0) throw new InvalidDataException("FunBox 服务器返回错误 " + status);
            if (encrypted.Length == 0 || encrypted.Length % 8 != 0) throw new InvalidDataException("FunBox 响应内容无效");
            return new Reader(Tea(key, encrypted, false));
        }

        internal static byte[] DecryptObject(byte[] data, string securityKey)
        {
            if (string.IsNullOrEmpty(securityKey)) return data;
            byte[] key = Encoding.UTF8.GetBytes(securityKey);
            if (key.Length != 16) throw new InvalidDataException("FunBox 图片密钥格式无效");
            using (var aes = new AesManaged { Key = key, IV = key, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7 })
            using (var decrypt = aes.CreateDecryptor()) return decrypt.TransformFinalBlock(data, 0, data.Length);
        }

        internal static byte[] RandomBytes(int length)
        {
            var bytes = new byte[length];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return bytes;
        }
        private static string RandomText(int length)
        {
            const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            byte[] bytes = RandomBytes(length); var result = new char[length];
            for (int i = 0; i < length; i++) result[i] = alphabet[bytes[i] % alphabet.Length];
            return new string(result);
        }

        // FunBox uses signed arithmetic shifts in this TEA variant.
        internal static byte[] Tea(string keyText, byte[] input, bool encrypt)
        {
            var key = new byte[16]; byte[] text = Encoding.UTF8.GetBytes(keyText);
            Array.Copy(text, key, Math.Min(text.Length, key.Length));
            var data = new byte[(input.Length + 7) / 8 * 8]; Array.Copy(input, data, input.Length);
            var k = new int[4]; for (int i = 0; i < 4; i++) k[i] = ReadBe(key, i * 4);
            unchecked
            {
                for (int offset = 0; offset < data.Length; offset += 8)
                {
                    int a = ReadBe(data, offset), b = ReadBe(data, offset + 4);
                    int sum = encrypt ? 0 : (int)0xc6ef3720;
                    for (int round = 0; round < 32; round++)
                    {
                        if (encrypt)
                        {
                            sum += (int)0x9e3779b9;
                            a += ((b << 4) + k[0]) ^ (b + sum) ^ ((b >> 5) + k[1]);
                            b += ((a << 4) + k[2]) ^ (a + sum) ^ ((a >> 5) + k[3]);
                        }
                        else
                        {
                            b -= ((a << 4) + k[2]) ^ (a + sum) ^ ((a >> 5) + k[3]);
                            a -= ((b << 4) + k[0]) ^ (b + sum) ^ ((b >> 5) + k[1]);
                            sum -= (int)0x9e3779b9;
                        }
                    }
                    WriteBe(data, offset, a); WriteBe(data, offset + 4, b);
                }
            }
            return data;
        }

        private struct Point
        {
            internal BigInteger X, Y;
            internal Point(BigInteger x, BigInteger y) { X = x; Y = y; }
        }
        private static BigInteger Hex(string value) => BigInteger.Parse("0" + value, NumberStyles.HexNumber);
        private static BigInteger Mod(BigInteger value) { value %= P; return value.Sign < 0 ? value + P : value; }
        private static Point Add(Point a, Point b)
        {
            BigInteger numerator = a.X == b.X ? 3 * a.X * a.X - 3 : b.Y - a.Y;
            BigInteger denominator = Mod(a.X == b.X ? 2 * a.Y : b.X - a.X);
            if (denominator.IsZero) throw new CryptographicException("SM2 无效曲线点");
            BigInteger slope = Mod(numerator * BigInteger.ModPow(denominator, P - 2, P));
            BigInteger x = Mod(slope * slope - a.X - b.X);
            return new Point(x, Mod(slope * (a.X - x) - a.Y));
        }
        private static Point Multiply(Point point, BigInteger scalar)
        {
            Point result = default(Point); bool hasPoint = false;
            while (scalar > 0)
            {
                if (!scalar.IsEven) { result = hasPoint ? Add(result, point) : point; hasPoint = true; }
                scalar >>= 1;
                if (scalar > 0) point = Add(point, point);
            }
            return result;
        }
        private static byte[] BigEndian(BigInteger value, int width = 0)
        {
            byte[] bytes = value.ToByteArray(); Array.Reverse(bytes);
            if (width == 0) return bytes; // Java BigInteger keeps its positive sign byte in C3.
            var result = new byte[width]; int count = Math.Min(bytes.Length, width);
            Array.Copy(bytes, bytes.Length - count, result, width - count, count); return result;
        }
        private static byte[] Join(params byte[][] parts)
        {
            using (var stream = new MemoryStream())
            { foreach (byte[] part in parts) stream.Write(part, 0, part.Length); return stream.ToArray(); }
        }
        private static byte[] EncodePoint(Point point) => Join(new byte[] { 4 }, BigEndian(point.X, 32), BigEndian(point.Y, 32));
        private static byte[] EncryptKey(byte[] data)
        {
            // Session keys are public-key encrypted; this is the server's public key, never a credential.
            BigInteger scalar;
            do { scalar = new BigInteger(Join(RandomBytes(32), new byte[1])); } while (scalar <= 0 || scalar >= N);
            return EncryptKey(data, scalar);
        }
        internal static byte[] EncryptKey(byte[] data, BigInteger scalar)
        {
            if (data.Length != 32 || scalar <= 0 || scalar >= N) throw new ArgumentException("SM2 输入无效");
            Point c1 = Multiply(Generator, scalar), shared = Multiply(ServerPublic, scalar);
            byte[] mask = Sm3(Join(EncodePoint(shared), new byte[] { 0, 0, 0, 1 }));
            var encrypted = new byte[data.Length];
            for (int i = 0; i < data.Length; i++) encrypted[i] = (byte)(data[i] ^ mask[i]);
            return Join(EncodePoint(c1), encrypted, Sm3(Join(BigEndian(shared.X), data, BigEndian(shared.Y))));
        }

        private static int ReadBe(byte[] data, int i) => data[i] << 24 | data[i + 1] << 16 | data[i + 2] << 8 | data[i + 3];
        private static void WriteBe(byte[] data, int i, int value)
        { for (int n = 0; n < 4; n++) data[i + n] = (byte)((uint)value >> (24 - n * 8)); }
        private static uint Rotate(uint x, int n) { n &= 31; return x << n | x >> ((32 - n) & 31); }
        internal static byte[] Sm3(byte[] input)
        {
            var data = new byte[(input.Length + 9 + 63) / 64 * 64]; Array.Copy(input, data, input.Length); data[input.Length] = 128;
            ulong bits = (ulong)input.Length * 8;
            for (int i = 0; i < 8; i++) data[data.Length - 1 - i] = (byte)(bits >> (i * 8));
            uint[] state = { 0x7380166f, 0x4914b2b9, 0x172442d7, 0xda8a0600, 0xa96f30bc, 0x163138aa, 0xe38dee4d, 0xb0fb0e4e };
            var w = new uint[68];
            unchecked
            {
                for (int offset = 0; offset < data.Length; offset += 64)
                {
                    for (int j = 0; j < 16; j++) w[j] = (uint)ReadBe(data, offset + j * 4);
                    for (int j = 16; j < 68; j++)
                    {
                        uint x = w[j - 16] ^ w[j - 9] ^ Rotate(w[j - 3], 15);
                        w[j] = x ^ Rotate(x, 15) ^ Rotate(x, 23) ^ Rotate(w[j - 13], 7) ^ w[j - 6];
                    }
                    uint a = state[0], b = state[1], c = state[2], d = state[3], e = state[4], f = state[5], g = state[6], h = state[7];
                    for (int j = 0; j < 64; j++)
                    {
                        uint ss1 = Rotate(Rotate(a, 12) + e + Rotate(j < 16 ? 0x79cc4519u : 0x7a879d8au, j), 7);
                        uint ff = j < 16 ? a ^ b ^ c : (a & b) | (a & c) | (b & c);
                        uint gg = j < 16 ? e ^ f ^ g : (e & f) | (~e & g);
                        uint t1 = ff + d + (ss1 ^ Rotate(a, 12)) + (w[j] ^ w[j + 4]);
                        uint t2 = gg + h + ss1 + w[j];
                        d = c; c = Rotate(b, 9); b = a; a = t1;
                        h = g; g = Rotate(f, 19); f = e; e = t2 ^ Rotate(t2, 9) ^ Rotate(t2, 17);
                    }
                    state[0] ^= a; state[1] ^= b; state[2] ^= c; state[3] ^= d;
                    state[4] ^= e; state[5] ^= f; state[6] ^= g; state[7] ^= h;
                }
            }
            var hash = new byte[32]; for (int i = 0; i < 8; i++) WriteBe(hash, i * 4, (int)state[i]); return hash;
        }

        [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
        internal sealed class Writer
        {
            private readonly byte[] key = RandomBytes(32);
            private readonly MemoryStream stream = new MemoryStream();
            private int index;
            private void Raw(byte[] bytes, bool field)
            {
                for (int i = 0; i < bytes.Length; i++)
                { stream.WriteByte((byte)(bytes[i] ^ key[index] ^ (field ? (i + 128) % 255 : 0))); index = (index + 1) % 32; }
            }
            internal void Int(int value) { Raw(BitConverter.GetBytes(value), false); }
            internal void Long(long value) { Raw(BitConverter.GetBytes(value), false); }
            internal void String(string value) { Bytes(Encoding.UTF8.GetBytes(value ?? "")); }
            internal void Bytes(byte[] value) { Int(value.Length); Raw(value, true); }
            internal byte[] Build()
            {
                byte[] bytes = stream.ToArray(), result = new byte[32 + bytes.Length];
                for (int i = 0; i < 32; i++) result[i] = (byte)(key[i] ^ (i + 128) % 255);
                Array.Copy(bytes, 0, result, 32, bytes.Length); return result;
            }
        }

        [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
        internal sealed class Reader
        {
            private readonly byte[] data, key = new byte[32];
            private int position = 32, index;
            internal Reader(byte[] value)
            {
                if (value == null || value.Length < 32 || value.Length > MaxResponseBytes) throw new InvalidDataException("FunBox 响应长度无效");
                data = value;
                for (int i = 0; i < 32; i++) key[i] = (byte)(data[i] ^ (i + 128) % 255);
            }
            private byte[] Raw(int length)
            {
                if (length < 0 || length > data.Length - position) throw new InvalidDataException("FunBox 响应不完整");
                var result = new byte[length];
                for (int i = 0; i < length; i++) { result[i] = (byte)(data[position++] ^ key[index]); index = (index + 1) % 32; }
                return result;
            }
            internal int Int() => BitConverter.ToInt32(Raw(4), 0);
            internal long Long() => BitConverter.ToInt64(Raw(8), 0);
            internal byte[] Bytes()
            {
                byte[] result = Raw(Int()); bool allZero = true;
                foreach (byte b in result) if (b != 0) { allZero = false; break; }
                if (!allZero) for (int i = 0; i < result.Length; i++) result[i] ^= (byte)((i + 128) % 255);
                return result;
            }
            internal string String() => new UTF8Encoding(false, true).GetString(Bytes());
            internal List<T> List<T>(Func<Reader, T> decode)
            {
                int count = Int();
                if (count < 0 || count > 10000 || count > (data.Length - position) / 36) throw new InvalidDataException("FunBox 列表数量无效");
                var result = new List<T>(count);
                for (int i = 0; i < count; i++) result.Add(decode(new Reader(Bytes())));
                return result;
            }
        }
    }
}
