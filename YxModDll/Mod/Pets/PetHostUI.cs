using System;
using System.IO;
using System.Text;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class PetPaths
    {
        internal static string TestRoot;
        private static string root, account;
        internal static string BepInExRoot => TestRoot ?? (root ?? (root = Path.Combine(RuntimeComponents.Root, ".yxmod-x64")));
        internal static string PetSaveDir => Path.Combine(BepInExRoot, "pets", "saves", Account);
        internal static string PetPlayerFile => Path.Combine(PetSaveDir, "player.dat");
        internal static bool TryBindLocalAccount()
        {
            if (TestRoot != null || account != null) return true;
            var game = NetGame.instance;
            if (game == null || game.local == null || game.local.players.Count == 0) return false;
            string id = Chat.NormalizeSteamId(game.local.players[0].skinUserId);
            if (!ulong.TryParse(id, out ulong value) || value == 0) return false;
            account = id;
            return true;
        }
        internal static string Account
        {
            get
            {
                if (TestRoot != null) return "test";
                // Same local NetPlayer.skinUserId used by command targeting. Keep the
                // bound account through teardown; never query a separate Steam identity.
                if (!TryBindLocalAccount()) throw new InvalidOperationException("本地玩家身份尚未准备好");
                return account;
            }
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class PetHostUI
    {
        internal static bool petWindowOn;
        internal static int petDisplayMode;
        internal static string Private(string text) => text;
        private static GUIStyle buttonStyle, labelStyle;
        private static int TextSize(string text, int fallback)
        {
            int start = 0, size = fallback;
            while (text != null && (start = text.IndexOf("<size=", start, StringComparison.Ordinal)) >= 0)
            {
                start += 6; int number = 0;
                while (start < text.Length && text[start] >= '0' && text[start] <= '9') number = number * 10 + text[start++] - '0';
                if (number > 0) size = Math.Min(size, number);
            }
            return size;
        }
        internal static bool Button(Rect rect, string text)
        {
            if (buttonStyle == null) buttonStyle = new GUIStyle(UI.styleButton()) { padding = new RectOffset(2, 2, 0, 0), fixedHeight = 0 };
            buttonStyle.fontSize = TextSize(text, 12);
            return UI.ButtonAt(ref rect, text, buttonStyle);
        }
        internal static void Label(Rect rect, string text, GUIStyle style = null)
        {
            if (labelStyle == null) labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, wordWrap = true, padding = new RectOffset(), richText = true };
            style = style ?? labelStyle;
            style.fontSize = TextSize(text, 11);
            style.padding = labelStyle.padding;
            UI.LabelAt(ref rect, text, style);
        }
        internal static void Print(string text)
        {
            if (NetGame.instance != null && NetGame.instance.local != null) Chat.TiShi(NetGame.instance.local, text);
            else Debug.Log("[YxMod 宠物] " + text);
        }
        internal static void Toggle()
        {
            PetSystem.EnsureInstance();
            petWindowOn = !petWindowOn;
        }
        internal static void DrawPanelBg(Rect rect)
        {
            UI.CreatUiBox(rect, UI_Windows.WindowsTexture);
            UI.CreatUiBox(new Rect(5, 30, rect.width - 10, rect.height - 66), UI_Windows.gongnengquTexture);
        }
    }

    internal static class PetAssets
    {
        internal static bool Ready { get; private set; }
        internal static bool Ensure()
        {
            if (Ready) return false;
            using (Stream source = Emoji.EmojiAssetBundle.Open("pets.pack"))
            {
                if (source == null) return false;
                string root = Path.GetFullPath(Path.Combine(PetPaths.BepInExRoot, "pets")) + Path.DirectorySeparatorChar;
                Directory.CreateDirectory(root);
                using (var reader = new BinaryReader(source, Encoding.UTF8))
                {
                    if (reader.ReadUInt32() != 0x59585041) throw new InvalidDataException("Invalid pet asset bundle");
                    int count = reader.ReadUInt16();
                    if (count > 256) throw new InvalidDataException("Invalid pet asset count");
                    for (int i = 0; i < count; i++)
                    {
                        int pathLength = reader.ReadUInt16(), size = reader.ReadInt32();
                        if (pathLength > 256 || size <= 0 || size > 8 * 1024 * 1024) throw new InvalidDataException("Invalid pet asset length");
                        string name = Encoding.UTF8.GetString(reader.ReadBytes(pathLength));
                        byte[] data = reader.ReadBytes(size);
                        if (data.Length != size) throw new EndOfStreamException();
                        string path = Path.GetFullPath(Path.Combine(root, name));
                        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Invalid bundled pet asset: " + name);
                        if (File.Exists(path)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllBytes(path, data);
                    }
                }
            }
            Ready = true;
            return true;
        }
    }
}
