using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using YxMod64;

internal static class X64UpdateUiTests
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        ++checks;
    }
    public static int Main(string[] args)
    {
        var type = typeof(Core).Assembly.GetType("YxMod64.ProgressWindow", true);
        using (var fast = (IDisposable)Activator.CreateInstance(type, new object[] { true }))
        {
            Thread.Sleep(100);
            Check(Application.OpenForms.Count == 0, "fast update must not flash a window");
        }
        using (var progress = (IDisposable)Activator.CreateInstance(type, new object[] { true }))
        {
            var report = type.GetMethod("Report");
            var token = (CancellationToken)type.GetProperty("Token").GetValue(progress, null);
            report.Invoke(progress, new object[] { new UpdateProgress("正在下载 YxMod", 6 * 1048576, 12 * 1048576) });
            Form form = null;
            for (int attempt = 0; attempt < 50; ++attempt)
            {
                Thread.Sleep(50);
                if (Application.OpenForms.Count > 0) { form = Application.OpenForms[0]; break; }
            }
            Check(form != null, "slow update must display a window");
            form.Invoke((Action)(() =>
            {
                var bar = form.Controls.OfType<ProgressBar>().Single();
                Check(bar.Value == 50 && bar.Style == ProgressBarStyle.Continuous, "progress bar must display 50 percent");
                Check(form.Controls.OfType<Label>().Any(label => label.Text.Contains("6.00 / 12.00 MB")), "downloaded and total bytes must be visible");
                using (var bitmap = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                    bitmap.Save(Path.Combine(args[0], "update-progress.png"));
                }
                form.Close();
                Check(token.IsCancellationRequested && !form.IsDisposed, "closing the window cancels downloading and waits for safe completion");
            }));
        }
        Check(Application.OpenForms.Count == 0, "progress window must close after the worker finishes");
        Console.WriteLine("PASS: " + checks + " x64 update UI checks");
        return 0;
    }
}
