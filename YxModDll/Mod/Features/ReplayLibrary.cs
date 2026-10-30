using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace YxModDll.Mod.Features
{
    // Slot assignments are separate from recordings; existing numbered files remain defaults.
    internal sealed class ReplayLibrary
    {
        internal readonly string Root;
        private readonly string[] bindings = new string[10];
        private string ConfigPath => Path.Combine(Root, "动作绑定.ini");

        internal ReplayLibrary(string root)
        {
            Root = root;
            for (int i = 1; i <= 9; i++) bindings[i] = i + ".txt";
            if (!File.Exists(ConfigPath)) return;
            foreach (string line in File.ReadAllLines(ConfigPath))
            {
                int separator = line.IndexOf('=');
                int slot;
                if (separator <= 0 || !int.TryParse(line.Substring(0, separator).Trim(), out slot) || slot < 1 || slot > 9) continue;
                string file = line.Substring(separator + 1).Trim();
                if (file.Length == 0 || IsFileName(file)) bindings[slot] = file;
            }
        }

        internal static bool IsFileName(string file)
        {
            return !string.IsNullOrWhiteSpace(file) && file.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
                && file == Path.GetFileName(file)
                && file.IndexOf('/') < 0 && file.IndexOf('\\') < 0
                && file.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
        }

        internal string GetBinding(int slot)
        {
            if (slot < 1 || slot > 9) throw new ArgumentOutOfRangeException(nameof(slot));
            return bindings[slot];
        }

        internal string[] Files()
        {
            Directory.CreateDirectory(Root);
            var files = new List<string>();
            foreach (string path in Directory.GetFiles(Root, "*.txt")) files.Add(Path.GetFileName(path));
            files.Sort(StringComparer.CurrentCultureIgnoreCase);
            return files.ToArray();
        }

        internal void Bind(int slot, string file)
        {
            GetBinding(slot);
            if (file != "" && !IsFileName(file)) throw new ArgumentException("请选择录制目录内的 txt 文件。");
            var next = (string[])bindings.Clone();
            next[slot] = file;
            Directory.CreateDirectory(Root);
            string temporary = ConfigPath + ".tmp";
            try
            {
                using (var writer = new StreamWriter(temporary, false, Encoding.UTF8))
                {
                    writer.WriteLine("# U+数字对应的动作文件，可在动作管理中修改。空值为未绑定。");
                    for (int i = 1; i <= 9; i++) writer.WriteLine(i + "=" + next[i]);
                }
                if (File.Exists(ConfigPath)) File.Replace(temporary, ConfigPath, null);
                else File.Move(temporary, ConfigPath);
                Array.Copy(next, bindings, next.Length);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        internal FileStream CreateRecording(int slot, out string file)
        {
            Directory.CreateDirectory(Root);
            string stem = "录制_" + slot + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            for (int suffix = 0; ; suffix++)
            {
                file = stem + (suffix == 0 ? "" : "_" + suffix) + ".txt";
                string path = Path.Combine(Root, file);
                try { return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read); }
                catch (IOException) { if (!File.Exists(path)) throw; }
            }
        }
    }

    // Pure input state, shared by the wheel and regression tests.
    internal sealed class ReplayWheelGesture
    {
        internal bool Visible { get; private set; }
        internal bool Tapped { get; private set; }
        private bool held, consumed;
        private float pressedAt;
        internal void Update(bool down, bool up, bool isHeld, bool allowed, bool shortcut, float now)
        {
            Tapped = false;
            if (!allowed) { Visible = false; held = false; consumed = true; return; }
            if (down) { held = true; consumed = false; pressedAt = now; }
            if (shortcut) { consumed = true; Visible = false; }
            if (held && isHeld && !consumed && now - pressedAt >= 0.3f) Visible = true;
            if (up || !isHeld) { Tapped = up && held && !consumed && !Visible && now - pressedAt < 0.3f; Visible = false; held = false; }
        }
        internal void Cancel() { Visible = false; Tapped = false; held = false; consumed = true; }

        // GUI coordinates, clockwise from twelve o'clock. Center and outside cancel.
        internal static int SlotAt(float x, float y, float innerRadius = 106f, float outerRadius = 244f)
        {
            float square = x * x + y * y;
            if (square < innerRadius * innerRadius || square > outerRadius * outerRadius) return 0;
            double angle = (Math.Atan2(x, -y) * 180 / Math.PI + 380) % 360;
            return (int)(angle / 40) + 1;
        }
    }
}
