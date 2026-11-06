using System;
using System.IO;
using YxModDll.Mod.Emoji;

internal static class GifDecoderTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { if (!value) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }
    private static int Main(string[] args)
    {
        try
        {
            foreach (string name in new[] { "timing", "disposal2", "disposal3" })
            using (var gif = new GifDecoder(File.ReadAllBytes(Path.Combine(args[0], name + ".gif"))))
            {
                Check(gif.Width == 48 && gif.Height == 32 && gif.FrameCount == 3, name + " 尺寸和帧数");
                Check(Math.Abs(gif.Delays[0] - .04f) < .001 && Math.Abs(gif.Delays[1] - .12f) < .001
                    && Math.Abs(gif.Delays[2] - .08f) < .001 && gif.LoopCount == 2, name + " 独立帧延时和循环次数");
                for (int loop = 0; loop < 2; loop++)
                for (int frame = 0; frame < gif.FrameCount; frame++)
                {
                    gif.ReadFrame(frame);
                    byte[] expected = File.ReadAllBytes(Path.Combine(args[0], name + "-" + frame + ".rgba"));
                    for (int y = 0; y < gif.Height; y++)
                    for (int x = 0; x < gif.Width; x++)
                    {
                        int top = (y * gif.Width + x) * 4, bottom = ((gif.Height - y - 1) * gif.Width + x) * 4;
                        if (expected[top + 3] != gif.Pixels[bottom + 3]
                            || expected[top + 3] > 0 && (expected[top] != gif.Pixels[bottom + 2]
                            || expected[top + 1] != gif.Pixels[bottom + 1] || expected[top + 2] != gif.Pixels[bottom]))
                            throw new Exception(name + " 帧 " + frame + " 像素 " + x + "," + y + " 与 Pillow 合成结果不同");
                    }
                    Check(true, name + " 循环 " + loop + " 帧 " + frame + " 透明度、颜色、方向和 disposal");
                }
            }
            bool rejected = false;
            using (var gif = new GifDecoder(File.ReadAllBytes(Path.Combine(args[0], "once.gif"))))
                Check(gif.LoopCount == -1, "没有循环扩展时保持单次播放");
            using (var longer = new GifDecoder(File.ReadAllBytes(Path.Combine(args[0], "too-many.gif"))))
                Check(longer.FrameCount == 301, "在线 GIF 接受超过原 300 帧限制的完整动画");
            using (var wider = new GifDecoder(File.ReadAllBytes(Path.Combine(args[0], "loose-wide.gif"))))
                Check(wider.Width == 512 && wider.Height == 16, "在线 GIF 接受 4096 像素源图并在解码阶段缩至预览大小");
            using (var larger = new GifDecoder(File.ReadAllBytes(Path.Combine(args[0], "loose-bytes.gif"))))
                Check(larger.FrameCount == 2, "在线 GIF 接受超过原 8 MiB 限制的文件");
            rejected = false;
            try { using (var invalid = new GifDecoder(new byte[20])) { } }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "拒绝无效 GIF");
            Console.WriteLine("DONE " + checks + " GIF checks"); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
