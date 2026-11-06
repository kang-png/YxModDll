using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using YxModDll.Mod.Emoji;

internal static class FunBoxProtocolTests
{
    private static int checks;
    private static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
    private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
    private static void Reject(Action action, string name)
    {
        try { action(); } catch (Exception e) when (e is InvalidDataException || e is ArgumentException || e is System.Security.Cryptography.CryptographicException)
        { Check(true, name); return; }
        throw new Exception(name);
    }
    private static int Main(string[] args)
    {
        try
        {
            Check(Hex(FunBoxProtocol.Sm3(Encoding.ASCII.GetBytes("abc"))) == "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0", "SM3 standard vector");
            Check(Hex(FunBoxProtocol.Sm3(Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("abcd", 16)))))
                == "debe9ff92275b8a138604889c18e5a4d6fdb70e5387e5765293dcba39c0c5732", "SM3 multi-block padding vector");
            const string key = "0123456789abcdef0123456789abcdef";
            byte[] input = Encoding.ASCII.GetBytes("FunBox\0\x01").Concat(new byte[] { 255 }).ToArray();
            byte[] encrypted = FunBoxProtocol.Tea(key, input, true);
            Check(Hex(encrypted) == "c4d929042b0d3726773445a8e67e9c3a", "signed TEA independent Python vector");
            Check(FunBoxProtocol.Tea(key, encrypted, false).Take(input.Length).SequenceEqual(input), "TEA restores data and zero padding");
            Check(Hex(FunBoxProtocol.EncryptKey(Encoding.ASCII.GetBytes(key), new BigInteger(2))) ==
                "0456cefd60d7c87c000d58ef57fa73ba4d9c0dfa08c08a7331495c2e1da3f2bd5231b7e7e6cc8189f668535ce0f8eaf1bd6de84c182f6c8e716f780d3a970a23c3d0986e6f535041fef5c71aa883a93285488de0b8f631a6b151bb6e4064233b93ee381efc8982390dea98a8bd82a264d98c08f183db1f9082914861ee57248946", "SM2 server wire variant independent point/KDF/C3 vector");
            var reader = new FunBoxProtocol.Reader(Bytes(
                "8080808080808080808080808080808080808080808080808080808080808080d6fefdfc0c0200020c0a080a060d0e0f783138761315600f00214a1b1c1d9e9f808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f808182838485868788898a8b8c8d"));
            Check(reader.Int() == -42 && reader.Long() == 0x102030405060708 && reader.String() == "表情🐱"
                && reader.Bytes().SequenceEqual(Enumerable.Range(0, 80).Select(n => (byte)n)), "independent binary vector, UTF-8 and key wrapping");
            var writer = new FunBoxProtocol.Writer(); writer.Int(int.MinValue); writer.Long(long.MaxValue); writer.String(""); writer.String("汉字😀");
            reader = new FunBoxProtocol.Reader(writer.Build());
            Check(reader.Int() == int.MinValue && reader.Long() == long.MaxValue && reader.String() == "" && reader.String() == "汉字😀", "binary integer boundaries and empty strings");
            var inner = new FunBoxProtocol.Writer(); inner.String("ok");
            writer = new FunBoxProtocol.Writer(); writer.Bytes(FunBoxProtocol.Tea(key, inner.Build(), true)); writer.Int(0);
            Check(FunBoxProtocol.Response(writer.Build(), key).String() == "ok", "response envelope and payload decryption");
            writer = new FunBoxProtocol.Writer(); writer.Bytes(new byte[8]); writer.Int(7);
            Reject(() => FunBoxProtocol.Response(writer.Build(), key), "server error status rejected");
            Reject(() => new FunBoxProtocol.Reader(new byte[31]), "truncated object header rejected");
            writer = new FunBoxProtocol.Writer(); writer.Int(int.MaxValue);
            Reject(() => new FunBoxProtocol.Reader(writer.Build()).Bytes(), "oversized field rejected before allocation");
            writer = new FunBoxProtocol.Writer(); writer.Int(-1);
            Reject(() => new FunBoxProtocol.Reader(writer.Build()).Bytes(), "negative field rejected");
            writer = new FunBoxProtocol.Writer(); writer.Int(10001);
            Reject(() => new FunBoxProtocol.Reader(writer.Build()).List(r => r.String()), "oversized object list rejected");
            writer = new FunBoxProtocol.Writer(); writer.Bytes(new byte[] { 255 });
            Reject(() => new FunBoxProtocol.Reader(writer.Build()).String(), "invalid UTF-8 rejected");
            Check(Encoding.ASCII.GetString(FunBoxProtocol.DecryptObject(Bytes("8bd491232823a8368b9cf162b389a5dfcf6f5905edcf5e018c341d6b1e1908a7"), "0123456789abcdef"))
                == "FunBox object sample", "AES-CBC/PKCS7 independent object vector");
            Reject(() => FunBoxProtocol.DecryptObject(new byte[16], "short"), "invalid image header key rejected");
            Reject(() => FunBoxProtocol.DecryptObject(new byte[17], "0123456789abcdef"), "truncated image ciphertext rejected");
            byte[] fixture = Convert.FromBase64String("UklGRi4AAABXRUJQVlA4TCEAAAAvAUAAEB8w/wKCIv9HExAU+T+agKDouuUCeGfCOkT0PwIA");
            int width, height; byte[] pixels = WebpDecoder.Decode(fixture, out width, out height);
            Check(width == 2 && height == 2 && pixels.Take(4).SequenceEqual(new byte[] { 255, 0, 0, 255 })
                && pixels.Skip(8).Take(4).SequenceEqual(new byte[] { 0, 0, 255, 255 }) && pixels[7] == 0 && pixels[15] == 128,
                "Windows WebP decoding preserves BGRA, transparency and Unity row order");
            if (args.Length > 0)
            {
                pixels = WebpDecoder.Decode(File.ReadAllBytes(args[0]), out width, out height);
                Check(width > 0 && height > 0 && pixels.Length == width * height * 4, "real FunBox WebP thumbnail decoded");
            }
            Console.WriteLine("DONE " + checks + " FunBox checks"); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
