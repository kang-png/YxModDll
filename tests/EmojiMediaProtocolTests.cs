using System;
using System.IO;
using YxModDll.Mod.Emoji;

internal static class EmojiMediaProtocolTests
{
    private static int checks;
    private static void Check(bool ok, string label)
    { if (!ok) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }
    private static byte[] Png(int size)
    {
        var bytes = new byte[size]; byte[] signature = {137,80,78,71,13,10,26,10};
        Array.Copy(signature, bytes, 8); bytes[18] = 1; bytes[22] = 1;
        return bytes;
    }
    private static int Main()
    {
        try
        {
            string url;
            Check(EmojiMediaProtocol.TryImageUrl("[pic]https\\://gitee.com/hr-test/emojis/raw/master/upload/abc.png[/pic]", out url)
                && url == "https://gitee.com/hr-test/emojis/raw/master/upload/abc.png", "兼容聊天日志中的转义冒号和 pic 格式");
            Check(EmojiMediaProtocol.TryImageUrl("https://gitee.com/owner/repo/blob/master/a%20b.png?raw=true", out url)
                && url.Contains("/raw/master/a%20b.png?raw=true"), "Gitee 文件页转换为直链并保留编码");
            foreach (string value in new[] { "file:///C:/test.png", "javascript:alert(1)", "https://user:secret@gitee.com/a.png", "https://a/x\n.png", "[pic]http://a/x[/pic][pic]http://b/x[/pic]", "" })
                Check(!EmojiMediaProtocol.TryImageUrl(value, out url), "拒绝非法链接 " + value.Split(':')[0]);
            Check(EmojiMediaProtocol.ValidPng(Png(24)), "接受正常尺寸 PNG 头");
            Check(!EmojiMediaProtocol.ValidPng(Png(EmojiMediaProtocol.MaxBytes + 1)), "拒绝超过 256 KiB 的图片");
            byte[] giant = Png(24); giant[16] = 127;
            Check(!EmojiMediaProtocol.ValidPng(giant), "解码前拒绝巨幅 PNG");
            Console.WriteLine("DONE " + checks + " checks"); return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
