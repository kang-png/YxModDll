using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    public class KeyDisplayUI : MonoBehaviour
    {
        public static bool showKeys;
        private const float Width = 208, Height = 246;
        private static readonly KeyCode[] Keys =
        {
            KeyCode.W, KeyCode.A, KeyCode.S, KeyCode.D,
            KeyCode.LeftShift, KeyCode.Space, KeyCode.Mouse0, KeyCode.Mouse1
        };
        private static readonly string[] Labels = { "W", "A", "S", "D", "SHIFT", "SPACE", "LMB", "RMB" };
        private static readonly Rect[] KeyRects =
        {
            new Rect(72, 0, 64, 60),
            new Rect(0, 68, 64, 60), new Rect(72, 68, 64, 60), new Rect(144, 68, 64, 60),
            new Rect(0, 136, 64, 50), new Rect(72, 136, 136, 50),
            new Rect(0, 194, 100, 48), new Rect(108, 194, 100, 48)
        };
        private readonly float[] keyLights = new float[Keys.Length];
        private Rect bounds;
        private Vector2 dragOffset;
        private bool dragging;
        private bool loadedPosition;
        private int dragControl;
        private GUIStyle letterStyle, compactStyle;

        private static bool IsVisible => showKeys && !MiniMap.IsWorldMapOpen && !HotKeyEditor.IsOpen;

        private void Awake()
        {
            useGUILayout = false;
        }

        private void Update()
        {
            for (int i = 0; i < Keys.Length; i++)
            {
                // Sample once per frame; IMGUI can repaint more than once. Keep brief taps visible.
                if (!IsVisible) keyLights[i] = 0;
                else if (Input.GetKey(Keys[i]) || Input.GetKeyDown(Keys[i])) keyLights[i] = 1;
                else keyLights[i] = Mathf.MoveTowards(keyLights[i], 0, Time.unscaledDeltaTime * 8);
            }
        }

        private void OnGUI()
        {
            if (!IsVisible) { EndDrag(); return; }
            using (UI.BeginGuiScale())
            {
                if (!loadedPosition)
                {
                    bounds = new Rect(PlayerPrefs.GetFloat("yxmod_keys_x", 32), PlayerPrefs.GetFloat("yxmod_keys_y", 230), Width, Height);
                    loadedPosition = true;
                }
                ClampPosition();
                HandleDrag();
                if (Event.current.type != EventType.Repaint) return;
                EnsureStyles();
                for (int i = 0; i < Keys.Length; i++) DrawKey(i);
            }
        }

        private void EnsureStyles()
        {
            if (letterStyle != null) return;
            letterStyle = new GUIStyle(UI.styleLabel())
            {
                fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                wordWrap = false, richText = false, padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };
            letterStyle.normal.textColor = Color.white;
            letterStyle.hover.textColor = Color.white;
            letterStyle.active.textColor = Color.white;
            compactStyle = new GUIStyle(letterStyle) { fontSize = 16 };
        }

        private void DrawKey(int index)
        {
            var rect = KeyRects[index];
            rect.x += bounds.x;
            rect.y += bounds.y;
            float light = keyLights[index];
            light = light * light * (3 - 2 * light);
            float r = index < 4 ? 0.32f : index < 6 ? 0.72f : 1f;
            float g = index < 4 ? 0.86f : index < 6 ? 0.63f : 0.73f;
            float b = index < 4 ? 0.98f : index < 6 ? 1f : 0.53f;

            if (light > 0)
            {
                var glow = new Rect(rect.x - 4, rect.y - 3, rect.width + 8, rect.height + 8);
                Fill(ref glow, r, g, b, light * 0.06f);
                glow = new Rect(rect.x - 2, rect.y - 1, rect.width + 4, rect.height + 4);
                Fill(ref glow, r, g, b, light * 0.13f);
            }
            var shadow = new Rect(rect.x, rect.y + 4, rect.width, rect.height);
            Fill(ref shadow, 0.015f, 0.025f, 0.04f, 0.35f);

            rect.y += light * 2.5f;
            Fill(ref rect, r, g, b, 0.22f + light * 0.65f);
            var face = new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2);
            Fill(ref face, Mathf.Lerp(0.065f, r * 0.24f, light), Mathf.Lerp(0.09f, g * 0.24f, light),
                Mathf.Lerp(0.14f, b * 0.24f, light), 0.76f + light * 0.1f);
            var indicator = new Rect(rect.x + rect.width * 0.35f, rect.yMax - 7, rect.width * 0.3f, 2);
            // A two-pixel light bar is too short for the rounded panel's nine-slice borders.
            Fill(ref indicator, r, g, b, 0.16f + light * 0.8f, false);

            Color saved = GUI.contentColor;
            try
            {
                GUI.contentColor = new Color(Mathf.Lerp(0.9f, r, light), Mathf.Lerp(0.94f, g, light), Mathf.Lerp(1, b, light), 1);
                var label = new Rect(rect.x, rect.y - 2, rect.width, rect.height);
                DrawLabel(ref label, Labels[index], index < 4 ? letterStyle : compactStyle);
            }
            finally { GUI.contentColor = saved; }
        }

        // Keep value-type GUI arguments by reference for the protected build on Unity 2017 Mono.
        private static void DrawLabel(ref Rect rect, string text, GUIStyle style)
        {
            // UI.LabelAt adds chat color/size markup, which must not enter these plain-text labels.
            GUI.Label(rect, text, style);
        }

        private static void Fill(ref Rect rect, float r, float g, float b, float alpha, bool rounded = true)
        {
            Color saved = GUI.color;
            try
            {
                GUI.color = new Color(r, g, b, alpha);
                if (rounded) RoundedUI.Panel(ref rect);
                else GUI.DrawTexture(rect, Texture2D.whiteTexture);
            }
            finally { GUI.color = saved; }
        }

        private void ClampPosition()
        {
            bounds.x = Mathf.Clamp(bounds.x, 0, Mathf.Max(0, UI.GuiScreenWidth - Width));
            bounds.y = Mathf.Clamp(bounds.y, 0, Mathf.Max(0, UI.GuiScreenHeight - Height));
        }

        private bool ContainsKey(float x, float y)
        {
            foreach (var rect in KeyRects)
                if (x >= rect.x && x < rect.xMax && y >= rect.y && y < rect.yMax) return true;
            return false;
        }

        private void HandleDrag()
        {
            int control = GUIUtility.GetControlID(FocusType.Passive);
            // Only actual keycaps capture the cursor. Empty space and gameplay clicks pass through.
            if (!UI_Main.ShowShuBiao) { EndDrag(); return; }
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && GUIUtility.hotControl == 0
                && ContainsKey(e.mousePosition.x - bounds.x, e.mousePosition.y - bounds.y))
            {
                dragging = true;
                dragControl = control;
                GUIUtility.hotControl = control;
                dragOffset = e.mousePosition - bounds.position;
                e.Use();
            }
            else if (dragging && GUIUtility.hotControl != dragControl) EndDrag();
            else if (e.type == EventType.MouseDrag && dragging)
            {
                bounds.position = e.mousePosition - dragOffset;
                ClampPosition();
                e.Use();
            }
            else if (e.type == EventType.MouseUp && e.button == 0 && dragging)
            {
                EndDrag();
                e.Use();
            }
        }

        private void EndDrag()
        {
            if (!dragging) return;
            dragging = false;
            if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            PlayerPrefs.SetFloat("yxmod_keys_x", bounds.x);
            PlayerPrefs.SetFloat("yxmod_keys_y", bounds.y);
        }

        private void OnDisable() => EndDrag();

        public static void ToggleKeyDisplay()
        {
            showKeys = !showKeys;
            UI_SheZhi.XianShiAnJian();
        }
    }
}
