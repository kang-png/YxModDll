using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace YxModDll.Mod
{
    internal sealed class KeyboardKey
    {
        internal readonly KeyCode Code;
        internal readonly float X, Y, Width, Height;
        internal KeyboardKey(KeyCode code, float x, float y, float width = 1, float height = 1)
        { Code = code; X = x; Y = y; Width = width; Height = height; }
    }

    internal static class KeyboardVisual
    {
        internal static readonly List<KeyboardKey> Layout = CreateLayout();
        private static readonly Dictionary<KeyCode, List<HotKeyBinding>> bindings = new Dictionary<KeyCode, List<HotKeyBinding>>();
        private static bool bindingsReady;
        private static Texture2D rounded;
        private static GUIStyle face, title, keyName, keyHint;
        internal static GUIStyle Note, SmallButton, ActionButton;

        private static List<KeyboardKey> CreateLayout()
        {
            var keys = new List<KeyboardKey>();
            keys.Add(new KeyboardKey(KeyCode.Escape, 0, 0));
            for (int i = 0; i < 12; i++) keys.Add(new KeyboardKey((KeyCode)((int)KeyCode.F1 + i), 2 + i + i / 4 * 0.5f, 0));
            AddRow(keys, 1, new[] { KeyCode.BackQuote, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
                KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0, KeyCode.Minus, KeyCode.Equals, KeyCode.Backspace },
                new[] { 1f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2 });
            AddRow(keys, 2, new[] { KeyCode.Tab, KeyCode.Q, KeyCode.W, KeyCode.E, KeyCode.R, KeyCode.T, KeyCode.Y, KeyCode.U,
                KeyCode.I, KeyCode.O, KeyCode.P, KeyCode.LeftBracket, KeyCode.RightBracket, KeyCode.Backslash },
                new[] { 1.5f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1.5f });
            AddRow(keys, 3, new[] { KeyCode.CapsLock, KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.F, KeyCode.G, KeyCode.H,
                KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.Semicolon, KeyCode.Quote, KeyCode.Return },
                new[] { 1.75f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2.25f });
            AddRow(keys, 4, new[] { KeyCode.LeftShift, KeyCode.Z, KeyCode.X, KeyCode.C, KeyCode.V, KeyCode.B, KeyCode.N,
                KeyCode.M, KeyCode.Comma, KeyCode.Period, KeyCode.Slash, KeyCode.RightShift },
                new[] { 2.25f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 2.75f });
            AddRow(keys, 5, new[] { KeyCode.LeftControl, KeyCode.LeftWindows, KeyCode.LeftAlt, KeyCode.Space, KeyCode.RightAlt,
                KeyCode.RightWindows, KeyCode.Menu, KeyCode.RightControl }, new[] { 1.5f, 1, 1.5f, 6, 1.5f, 1, 1, 1.5f });
            KeyCode[] nav = { KeyCode.Print, KeyCode.ScrollLock, KeyCode.Pause, KeyCode.Insert, KeyCode.Home, KeyCode.PageUp,
                KeyCode.Delete, KeyCode.End, KeyCode.PageDown };
            for (int i = 0; i < nav.Length; i++) keys.Add(new KeyboardKey(nav[i], 15.5f + i % 3, i / 3));
            keys.Add(new KeyboardKey(KeyCode.UpArrow, 16.5f, 4));
            keys.Add(new KeyboardKey(KeyCode.LeftArrow, 15.5f, 5));
            keys.Add(new KeyboardKey(KeyCode.DownArrow, 16.5f, 5));
            keys.Add(new KeyboardKey(KeyCode.RightArrow, 17.5f, 5));
            KeyCode[] pad = { KeyCode.Numlock, KeyCode.KeypadDivide, KeyCode.KeypadMultiply, KeyCode.KeypadMinus,
                KeyCode.Keypad7, KeyCode.Keypad8, KeyCode.Keypad9, KeyCode.KeypadPlus,
                KeyCode.Keypad4, KeyCode.Keypad5, KeyCode.Keypad6, KeyCode.None,
                KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.KeypadEnter,
                KeyCode.Keypad0, KeyCode.None, KeyCode.KeypadPeriod, KeyCode.None };
            for (int i = 0; i < pad.Length; i++)
            {
                if (pad[i] == KeyCode.None) continue;
                keys.Add(new KeyboardKey(pad[i], 19 + i % 4, 1 + i / 4,
                    pad[i] == KeyCode.Keypad0 ? 2 : 1, pad[i] == KeyCode.KeypadPlus || pad[i] == KeyCode.KeypadEnter ? 2 : 1));
            }
            return keys;
        }

        private static void AddRow(List<KeyboardKey> keys, int y, KeyCode[] codes, float[] widths)
        {
            float x = 0;
            for (int i = 0; i < codes.Length; i++) { keys.Add(new KeyboardKey(codes[i], x, y, widths[i])); x += widths[i]; }
        }

        internal static void RefreshBindings()
        {
            bindings.Clear();
            foreach (var binding in HotKey.Bindings)
            {
                foreach (var code in binding.Keys.SelectMany(k => new[] { k.keyCode1, k.keyCode2 }).Distinct())
                {
                    if (code == KeyCode.None) continue;
                    if (!bindings.TryGetValue(code, out var items)) bindings[code] = items = new List<HotKeyBinding>();
                    items.Add(binding);
                }
            }
            bindingsReady = true;
        }

        internal static void EnsureStyles()
        {
            if (rounded != null) return;
            rounded = RoundedUI.Texture(255, 255, 255);
            face = new GUIStyle { border = new RectOffset(8, 8, 8, 8), normal = { background = rounded } };
            title = TextStyle(26, TextAnchor.MiddleLeft, true);
            Note = TextStyle(20, TextAnchor.MiddleLeft, false); Note.wordWrap = true;
            keyName = TextStyle(18, TextAnchor.UpperLeft, true);
            keyHint = TextStyle(13, TextAnchor.MiddleLeft, false);
            SmallButton = new GUIStyle(GUI.skin.button) { fontSize = 19, fixedHeight = 40, richText = false, wordWrap = true };
            ActionButton = new GUIStyle(SmallButton) { fixedHeight = 0, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 10, 8, 8) };
        }

        private static GUIStyle TextStyle(int size, TextAnchor anchor, bool bold)
        {
            return new GUIStyle(GUI.skin.label) { fontSize = size, alignment = anchor, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                richText = false, clipping = TextClipping.Clip, normal = { textColor = new Color(0.91f, 0.95f, 1) } };
        }

        internal static void Release()
        {
            rounded = null; bindingsReady = false;
        }

        // ref Rect is required by the protected x64 build on the game's old Mono runtime.
        internal static void Box(ref Rect rect, int color)
        {
            Color saved = GUI.color;
            GUI.color = color switch
            {
                0 => new Color(0.01f, 0.02f, 0.04f, 0.88f),
                1 => new Color(0.055f, 0.075f, 0.11f, 0.98f),
                2 => new Color(0.10f, 0.13f, 0.18f, 0.98f),
                3 => new Color(0.20f, 0.26f, 0.33f, 0.94f),
                4 => new Color(0.16f, 0.35f, 0.55f, 0.98f),
                5 => new Color(0.10f, 0.38f, 0.35f, 0.98f),
                6 => new Color(0.32f, 0.25f, 0.49f, 0.98f),
                7 => new Color(0.51f, 0.34f, 0.13f, 0.98f),
                8 => new Color(0.20f, 0.79f, 0.88f, 1),
                _ => new Color(0.65f, 0.92f, 1, 1)
            };
            GUI.Box(rect, GUIContent.none, face);
            GUI.color = saved;
        }

        internal static void Label(float x, float y, float width, float height, string text, int style)
            => GUI.Label(new Rect(x, y, width, height), text, style == 0 ? title : Note);

        internal static bool Button(float x, float y, float width, float height, string text)
            => GUI.Button(new Rect(x, y, width, height), text, SmallButton);

        private static string KeyLabel(KeyCode key) => key switch
        {
            KeyCode.Backspace => "Backspace", KeyCode.Escape => "Esc", KeyCode.LeftWindows => "Win", KeyCode.RightWindows => "Win",
            KeyCode.RightControl => "R Ctrl", KeyCode.RightAlt => "R Alt", KeyCode.RightShift => "R Shift",
            KeyCode.CapsLock => "Caps", KeyCode.ScrollLock => "ScrLk", KeyCode.Print => "PrtSc", KeyCode.PageDown => "PgDn",
            KeyCode.KeypadDivide => "/", KeyCode.KeypadMultiply => "*", KeyCode.KeypadMinus => "-", KeyCode.KeypadPlus => "+",
            KeyCode.KeypadEnter => "Enter", KeyCode.KeypadPeriod => ".", KeyCode.Numlock => "Num",
            KeyCode.UpArrow => "↑", KeyCode.DownArrow => "↓", KeyCode.LeftArrow => "←", KeyCode.RightArrow => "→",
            _ => HotKey.FormatKeyCodeName(key).Replace("Num", "")
        };

        internal static void DrawKeyboard(float left, float top, ref KeyCode selected)
        {
            if (!bindingsReady) RefreshBindings();
            foreach (var key in Layout)
            {
                var rect = new Rect(left + key.X * 60, top + key.Y * 76, key.Width * 60 - 5, key.Height * 76 - 7);
                DrawKey(ref rect, key.Code, ref selected, false);
            }
            for (int i = 0; i < 7; i++)
            {
                var rect = new Rect(left + i * 196, top + 468, 184, 36);
                DrawKey(ref rect, (KeyCode)((int)KeyCode.Mouse0 + i), ref selected, true);
            }
        }

        private static void DrawKey(ref Rect rect, KeyCode code, ref KeyCode selected, bool mouse)
        {
            bindings.TryGetValue(code, out var items);
            bool pressed = Input.GetKey(code);
            bool chosen = code == selected;
            Box(ref rect, chosen ? 9 : 0);
            var inner = new Rect(rect.x + 2, rect.y + (pressed ? 4 : 1), rect.width - 4, rect.height - (pressed ? 5 : 7));
            int color = pressed ? 8 : items == null ? 3 : items.Count > 1 ? 7 : 4 + items[0].Group;
            Box(ref inner, color);
            Color saved = GUI.contentColor;
            if (pressed) GUI.contentColor = new Color(0.06f, 0.15f, 0.20f);
            GUI.Label(new Rect(inner.x + 6, inner.y + 3, inner.width - 10, mouse ? 29 : 28), KeyLabel(code), keyName);
            if (items != null)
            {
                string label = mouse ? items[0].Name : items[0].Name.Length > 2 ? items[0].Name.Substring(0, 2) + "…" : items[0].Name;
                if (items.Count > 1 && !mouse)
                    GUI.Label(new Rect(inner.xMax - 18, inner.y + 3, 16, 22), "+", keyHint);
                var labelRect = mouse ? new Rect(inner.x + 68, inner.y, inner.width - 74, inner.height)
                    : new Rect(inner.x + 6, inner.y + 31, inner.width - 10, inner.height - 34);
                GUI.Label(labelRect, label, keyHint);
            }
            GUI.contentColor = saved;
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none)) selected = code;
        }

        internal static void HudKey(ref Rect rect, KeyCode code, string label)
        {
            bool pressed = Input.GetKey(code);
            Box(ref rect, 0);
            var inner = new Rect(rect.x + 2, rect.y + (pressed ? 4 : 1), rect.width - 4, rect.height - (pressed ? 5 : 7));
            Box(ref inner, pressed ? 8 : 3);
            GUI.Label(new Rect(inner.x + 8, inner.y + 8, inner.width - 12, inner.height - 10), label, Note);
        }
    }
}
