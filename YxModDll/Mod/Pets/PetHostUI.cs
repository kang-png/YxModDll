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
        private static int lastMode = 1;
        internal static bool Enabled => petDisplayMode != 0;
        internal static bool FollowUnlocked => PetGrowth.CurrentStage == PetGrowth.StageMature && PetGrowth.BondLevel >= PetGrowth.PetSyncLevel;
        internal static void LoadPreferences()
        {
            if (PetPaths.TestRoot != null) return;
            petDisplayMode = 0;
            lastMode = 1;
            int mode;
            if (int.TryParse(SteamScopedPrefs.GetStringForAccount("YxMod_PetMode", PetPaths.Account), out mode) && mode >= 0 && mode <= 2) petDisplayMode = mode;
            if (int.TryParse(SteamScopedPrefs.GetStringForAccount("YxMod_PetLastMode", PetPaths.Account), out mode) && mode >= 1 && mode <= 2) lastMode = mode;
            ValidateMode();
        }
        internal static void ValidateMode()
        {
            if (petDisplayMode == 2 && !FollowUnlocked) { SetMode(1); Print("当前伙伴尚未解锁脚边跟随，已回到屏幕散养"); }
        }
        internal static void SetMode(int mode)
        {
            if (mode < 0 || mode > 2 || mode == 2 && !FollowUnlocked) return;
            if (mode != 0) lastMode = mode;
            petDisplayMode = mode;
            if (mode == 0) petWindowOn = false;
            PetSystem.instance?.CloseQuickMenu();
            PetSystem.instance?.Pet.CancelInteraction();
            if (PetPaths.TestRoot == null && PetPaths.TryBindLocalAccount())
            {
                SteamScopedPrefs.SetStringForAccount("YxMod_PetMode", PetPaths.Account, mode.ToString());
                SteamScopedPrefs.SetStringForAccount("YxMod_PetLastMode", PetPaths.Account, lastMode.ToString());
            }
            PetChannel.Publish();
        }
        internal static string Private(string text) => text;
        private static readonly Color32 PanelBorder = new Color32(69, 77, 86, 255);
        private static readonly Color32 PanelBackground = new Color32(28, 32, 38, 255);
        private static GUIStyle buttonStyle, selectedStyle, labelStyle, captionStyle, inputStyle;
        private static Font panelFont;
        internal static Font TextFont { get { EnsureStyles(); return panelFont; } }
        internal static GUIStyle TextStyle { get { EnsureStyles(); return labelStyle; } }
        private static void EnsureStyles()
        {
            if (labelStyle != null) return;
            UI.EnsureStyles();
            panelFont = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 20);
            labelStyle = new GUIStyle(UI.styleLabel())
            {
                font = panelFont, fontSize = 20, fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft, wordWrap = true,
                padding = new RectOffset(), richText = true
            };
            captionStyle = new GUIStyle(labelStyle) { fontSize = 18 };
            captionStyle.normal.textColor = new Color32(184, 196, 214, 255);
            buttonStyle = new GUIStyle(UI.styleButton())
            {
                font = panelFont, fontSize = 20, fontStyle = FontStyle.Normal,
                padding = new RectOffset(8, 8, 0, 0), fixedHeight = 0,
                contentOffset = Vector2.zero, richText = true,
                border = new RectOffset(RoundedUI.Radius, RoundedUI.Radius, RoundedUI.Radius, RoundedUI.Radius)
            };
            buttonStyle.normal.background = RoundedUI.Texture(57, 65, 74);
            buttonStyle.hover.background = RoundedUI.Texture(66, 87, 91);
            buttonStyle.active.background = RoundedUI.Texture(0, 140, 112);
            buttonStyle.focused.background = buttonStyle.hover.background;
            buttonStyle.normal.textColor = buttonStyle.hover.textColor = buttonStyle.active.textColor = buttonStyle.focused.textColor = Color.white;
            selectedStyle = new GUIStyle(buttonStyle);
            selectedStyle.normal.background = RoundedUI.Texture(0, 140, 112);
            selectedStyle.hover.background = RoundedUI.Texture(0, 165, 130);
            inputStyle = new GUIStyle(GUI.skin.textField)
            {
                font = panelFont, fontSize = 20, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 2, 2)
            };
            RoundedUI.InputStyle(inputStyle);
            inputStyle.normal.textColor = inputStyle.focused.textColor = Color.white;
        }
        internal static bool Button(Rect rect, string text, bool selected = false)
        {
            EnsureStyles();
            return GUI.Button(rect, UI.TranslateButtonText(text), selected ? selectedStyle : buttonStyle);
        }
        internal static void Label(Rect rect, string text, GUIStyle style = null)
        {
            EnsureStyles();
            style = style ?? labelStyle;
            // The menu's per-character gradient splits existing <size>/<b> tags.
            // Pet copy already defines its emphasis and colors; preserve it intact.
            GUI.Label(rect, UI.TranslateButtonText(text), style);
        }
        internal static void Surface(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = previous * color;
            RoundedUI.Panel(ref rect);
            GUI.color = previous;
        }
        internal static void Frame(Rect rect)
        {
            Surface(rect, PanelBorder);
            Surface(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), PanelBackground);
        }
        internal static void Divider(Rect rect)
        {
            Color previous = GUI.color;
            GUI.color = previous * PanelBorder;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
        internal static void Caption(Rect rect, string text)
        {
            EnsureStyles();
            Label(rect, text, captionStyle);
        }
        internal static void Card(Rect rect) => Surface(rect, new Color32(39, 46, 54, 255));
        internal static string TextField(Rect rect, string value, int maxLength)
        {
            EnsureStyles();
            return GUI.TextField(rect, value, maxLength, inputStyle);
        }
        internal static void Print(string text)
        {
            if (NetGame.instance != null && NetGame.instance.local != null) Chat.TiShi(NetGame.instance.local, text);
            else Debug.Log("[YxMod 宠物] " + text);
        }
        internal static void Toggle()
        {
            PetSystem.EnsureInstance();
            SetMode(Enabled ? 0 : lastMode == 2 && !FollowUnlocked ? 1 : lastMode);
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
