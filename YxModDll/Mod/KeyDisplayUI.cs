using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    public class KeyDisplayUI : MonoBehaviour
    {
        public static bool showKeys;
        private Rect panel;
        private Vector2 dragOffset;
        private bool dragging;
        private bool loadedPosition;

        private void OnGUI()
        {
            if (!showKeys || MiniMap.IsWorldMapOpen || HotKeyEditor.IsOpen) return;
            using (UI.BeginGuiScale())
            {
                KeyboardVisual.EnsureStyles();
                if (!loadedPosition)
                {
                    panel = new Rect(PlayerPrefs.GetFloat("yxmod_keys_x", 32), PlayerPrefs.GetFloat("yxmod_keys_y", 230), 314, 332);
                    loadedPosition = true;
                }
                panel.x = Mathf.Clamp(panel.x, 0, Mathf.Max(0, UI.GuiScreenWidth - panel.width));
                panel.y = Mathf.Clamp(panel.y, 0, Mathf.Max(0, UI.GuiScreenHeight - panel.height));
                HandleDrag();
                KeyboardVisual.Box(ref panel, 1);
                KeyboardVisual.Label(panel.x + 18, panel.y + 8, 280, 36, "按键", 1);
                DrawKey(122, 56, 64, 62, KeyCode.W, "W");
                DrawKey(50, 124, 64, 62, KeyCode.A, "A");
                DrawKey(122, 124, 64, 62, KeyCode.S, "S");
                DrawKey(194, 124, 64, 62, KeyCode.D, "D");
                DrawKey(18, 192, 90, 54, KeyCode.LeftShift, "Shift");
                DrawKey(114, 192, 182, 54, KeyCode.Space, "Space");
                DrawKey(18, 252, 136, 58, KeyCode.Mouse0, "鼠标左键");
                DrawKey(160, 252, 136, 58, KeyCode.Mouse1, "鼠标右键");
            }
        }

        private void DrawKey(float x, float y, float width, float height, KeyCode code, string name)
        {
            var rect = new Rect(panel.x + x, panel.y + y, width, height);
            KeyboardVisual.HudKey(ref rect, code, name);
        }

        private void HandleDrag()
        {
            // Only the header consumes mouse input, and only while the menu cursor is shown.
            if (!UI_Main.ShowShuBiao) { dragging = false; return; }
            var e = Event.current;
            var header = new Rect(panel.x, panel.y, panel.width, 44);
            if (e.type == EventType.MouseDown && e.button == 0 && header.Contains(e.mousePosition))
            { dragging = true; dragOffset = e.mousePosition - panel.position; e.Use(); }
            else if (e.type == EventType.MouseDrag && dragging)
            { panel.position = e.mousePosition - dragOffset; e.Use(); }
            else if (e.type == EventType.MouseUp && e.button == 0 && dragging)
            {
                dragging = false;
                PlayerPrefs.SetFloat("yxmod_keys_x", panel.x);
                PlayerPrefs.SetFloat("yxmod_keys_y", panel.y);
                e.Use();
            }
        }

        public static void ToggleKeyDisplay()
        {
            showKeys = !showKeys;
            UI_SheZhi.XianShiAnJian();
        }
    }
}
