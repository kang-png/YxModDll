using Multiplayer;
using System;
using System.IO;
using UnityEngine;

namespace YxModDll.Mod.Features
{
    internal static class ReplayMenu
    {
        private static readonly ReplayWheelGesture gesture = new ReplayWheelGesture();
        internal static bool EditorOpen { get; private set; }
        internal static bool IsOpen => EditorOpen || gesture.Visible;
        internal static bool BlockGameplayInput => IsOpen || suppressInput || ItemPendantMenu.BlockGameplayInput || HumanAnimator.EmoteWheel.BlockGameplayInput;
        private static bool suppressInput;
        private static int closedFrame, selectedSlot = 1;
        private static Vector2 fileScroll;
        private static string[] files = Array.Empty<string>();
        private static string search = "", status = "选择左侧数字，再点击右侧文件进行绑定。";
        private static Texture2D ring, centerPlate, shadow;
        private static readonly Texture2D[] highlights = new Texture2D[9];
        private static readonly float[] hover = new float[9];
        private static float wheelOpenedAt;
        private static GUIStyle label, number, note;
        private static GUIStyle wheelNumber, wheelName, wheelTitle, wheelHint;
        private static float WheelScale => Mathf.Min(1f, (UI.GuiScreenWidth - 24) / 560f, (UI.GuiScreenHeight - 24) / 670f);
        private static Vector2 WheelCenter => new Vector2(UI.GuiScreenWidth / 2, UI.GuiScreenHeight / 2 - 15 * WheelScale);
        internal static Vector2 WheelPointer => (UI.ScreenToGuiPoint(Input.mousePosition) - WheelCenter) / WheelScale;
        internal static Matrix4x4 WheelMatrix
        {
            get
            {
                float scale = WheelScale;
                return Matrix4x4.TRS(WheelCenter, Quaternion.identity, new Vector3(scale, scale, 1f));
            }
        }

        internal static void Update()
        {
            if (suppressInput && Time.frameCount > closedFrame + 1 && !Input.GetMouseButton(0) && !Input.GetMouseButton(1)) suppressInput = false;
            if (EditorOpen)
            {
                if (!Application.isFocused || NetChat.typing || HotKeyEditor.IsOpen || Game.instance == null || Input.GetKeyDown(KeyCode.Escape)) Close();
                return;
            }
            bool allowed = Application.isFocused && Game.instance != null && Human.Localplayer != null
                && FeatureManager.enableHotkeys && !NetChat.typing && !Shell.visible
                && MenuSystem.keyboardState == KeyboardState.None && MenuSystem.instance.state == MenuSystemState.Inactive
                && !HumanAnimator.EmoteWheel.BlockGameplayInput && !HotKeyEditor.BlockGameplayInput && !ItemPendantMenu.BlockGameplayInput && !MiniMap.IsWorldMapOpen && !FreeRoamCam.allowFreeRoam;
            bool wasVisible = gesture.Visible;
            int shortcut = 0;
            if (allowed && Input.GetKey(KeyCode.U))
                for (int i = 1; i <= 9; i++)
                    if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i - 1)) || Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + i - 1))) { shortcut = i; break; }
            if (!allowed || Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                if (wasVisible) Close();
                gesture.Cancel();
                return;
            }
            if (shortcut > 0)
            {
                if (wasVisible) Close();
                gesture.Cancel(); // A direct shortcut must never open or retrigger the wheel on release.
                FolderReplay.ToggleSlot(shortcut);
                return;
            }
            if (wasVisible && Input.GetKeyUp(KeyCode.U))
            {
                int slot = ReplayWheelGesture.SlotAt(WheelPointer.x, WheelPointer.y);
                Close();
                if (slot > 0) FolderReplay.ToggleSlot(slot);
                return;
            }
            gesture.Update(Input.GetKeyDown(KeyCode.U), Input.GetKeyUp(KeyCode.U), Input.GetKey(KeyCode.U), allowed,
                Input.GetKey(KeyCode.J), Time.unscaledTime);
            if (!wasVisible && gesture.Visible) Enter();
            if (wasVisible && !gesture.Visible) Close();
            if (!IsOpen && !suppressInput) FolderReplay.TryHandleHotkeys();
        }

        private static void Enter()
        {
            if (gesture.Visible)
            {
                wheelOpenedAt = Time.unscaledTime;
                Array.Clear(hover, 0, hover.Length);
            }
            if (MenuSystem.instance != null) MenuSystem.instance.EnterMenuInputMode();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        internal static void OpenEditor()
        {
            gesture.Cancel();
            HotKeyEditor.Close();
            EditorOpen = true;
            Refresh();
            Enter();
        }

        internal static void Close()
        {
            bool open = IsOpen;
            gesture.Cancel();
            EditorOpen = false;
            if (!open) return;
            suppressInput = true;
            closedFrame = Time.frameCount;
            if (MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.Inactive && !UI_Main.ShowShuBiao)
                MenuSystem.instance.ExitMenuInputMode();
        }

        private static void Refresh()
        {
            try { files = FolderReplay.Library.Files(); }
            catch (Exception ex) { files = Array.Empty<string>(); status = "读取动作目录失败：" + ex.Message; }
        }

        private static void Bind(string file)
        {
            try
            {
                FolderReplay.Library.Bind(selectedSlot, file);
                status = file.Length == 0 ? $"已清空 U+{selectedSlot} 的绑定。" : $"已保存：U+{selectedSlot} → {file}";
            }
            catch (Exception ex) { status = "保存绑定失败：" + ex.Message; }
        }

        private static string Binding(int slot)
        {
            try { return FolderReplay.Library.GetBinding(slot); }
            catch (Exception ex) { status = "读取绑定失败：" + ex.Message; return ""; }
        }

        private static void Styles()
        {
            UI.EnsureStyles();
            if (label != null) return;
            label = new GUIStyle(UI.styleLabel()) { alignment = TextAnchor.MiddleCenter, fontSize = 15, richText = true, wordWrap = false, clipping = TextClipping.Clip };
            number = new GUIStyle(label) { fontSize = 23, fontStyle = FontStyle.Bold };
            note = new GUIStyle(label) { fontSize = 14, wordWrap = true };
            wheelNumber = new GUIStyle(label) { fontSize = 13, fontStyle = FontStyle.Bold };
            wheelName = new GUIStyle(label) { fontSize = 17, fontStyle = FontStyle.Bold };
            wheelTitle = new GUIStyle(label) { fontSize = 24, fontStyle = FontStyle.Bold };
            wheelHint = new GUIStyle(label) { fontSize = 12 };
        }

        private static void Label(float x, float y, float width, float height, string text, GUIStyle style)
        {
            var rect = new Rect(x, y, width, height);
            UI.LabelAt(ref rect, text, style);
        }

        private static bool Button(float x, float y, float width, float height, string text, bool selected = false)
        {
            var rect = new Rect(x, y, width, height);
            return UI.ButtonAt(ref rect, text, selected);
        }

        private static string ActionName(int slot, int maxLength)
        {
            string file = Binding(slot);
            if (file.Length == 0) return "未绑定";
            string name = Path.GetFileNameWithoutExtension(file);
            if (name == slot.ToString()) return "动作 " + slot;
            if (name.StartsWith("录制_", StringComparison.Ordinal)) return "录制动作";
            return name.Length <= maxLength ? name : name.Substring(0, maxLength - 1) + "…";
        }

        internal static void Draw()
        {
            if (!IsOpen) return;
            using (UI.BeginGuiScale())
            {
                Styles();
                int depth = GUI.depth;
                GUI.depth = -100;
                try
                {
                    if (EditorOpen) DrawEditor();
                    else DrawWheel();
                }
                finally { GUI.depth = depth; }
            }
        }

        private static void DrawWheel()
        {
            EnsureRing();
            Matrix4x4 previous = GUI.matrix;
            Color previousColor = GUI.color;
            GUI.matrix = previous * WheelMatrix;
            try
            {
                Vector2 pointer = WheelPointer;
                int selected = ReplayWheelGesture.SlotAt(pointer.x, pointer.y);
                float appear = Mathf.Clamp01((Time.unscaledTime - wheelOpenedAt) / 0.14f);
                GUI.color = previousColor * new Color(1, 1, 1, appear);
                GUI.DrawTexture(new Rect(-270, -270, 540, 540), shadow);
                GUI.DrawTexture(new Rect(-250, -250, 500, 500), ring);
                for (int slot = 1; slot <= 9; slot++)
                {
                    int index = slot - 1;
                    if (Event.current.type == EventType.Repaint)
                        hover[index] = Mathf.MoveTowards(hover[index], slot == selected ? 1 : 0, Time.unscaledDeltaTime * 9);
                    float angle = (slot - 1) * 40 * Mathf.Deg2Rad;
                    float dx = Mathf.Sin(angle), dy = -Mathf.Cos(angle);
                    float lift = 3 * hover[index];
                    if (hover[index] > 0)
                    {
                        GUI.color = previousColor * new Color(1, 1, 1, appear * hover[index]);
                        GUI.DrawTexture(new Rect(-250 + dx * lift, -250 + dy * lift, 500, 500), highlights[index]);
                    }
                    GUI.color = previousColor * new Color(1, 1, 1, appear);
                    float x = dx * (177 + lift), y = dy * (177 + lift);
                    Label(x - 38, y - 30, 76, 24, slot.ToString("00"), wheelNumber);
                    Label(x - 64, y - 1, 128, 30, ActionName(slot, 7), wheelName);
                }
                GUI.DrawTexture(new Rect(-104, -104, 208, 208), centerPlate);
                Label(-92, -73, 184, 25, "动作轮盘", wheelHint);
                Label(-94, -37, 188, 43, selected == 0 ? "选择动作" : ActionName(selected, 6), wheelTitle);
                Label(-70, 10, 140, 25, selected == 0 ? "长按 U" : "U + " + selected, wheelNumber);
                Label(-92, 42, 184, 24, selected == 0 ? "指向动作后松开 U" : "松开 U 播放", wheelHint);
                Label(-92, 70, 184, 20, "中心 / Esc 取消", wheelHint);
                string chosen = selected == 0 ? "鼠标选择  ·  U+数字直接播放" : Binding(selected);
                Label(-260, 263, 520, 30, chosen, wheelHint);
                if (Button(-85, 307, 170, 38, "管理动作")) OpenEditor();
            }
            finally { GUI.matrix = previous; GUI.color = previousColor; }
        }

        // Shared chrome keeps the M selector visually identical to the U action wheel.
        internal static void DrawWheelChrome(Vector2 pointer, float appear, float[] animation)
        {
            EnsureRing();
            Color previous = GUI.color;
            int selected = ReplayWheelGesture.SlotAt(pointer.x, pointer.y);
            GUI.color = previous * new Color(1, 1, 1, appear);
            GUI.DrawTexture(new Rect(-270, -270, 540, 540), shadow);
            GUI.DrawTexture(new Rect(-250, -250, 500, 500), ring);
            for (int i = 0; i < 9; i++)
            {
                if (Event.current.type == EventType.Repaint)
                    animation[i] = Mathf.MoveTowards(animation[i], i + 1 == selected ? 1 : 0, Time.unscaledDeltaTime * 9);
                if (animation[i] <= 0) continue;
                float angle = i * 40 * Mathf.Deg2Rad;
                GUI.color = previous * new Color(1, 1, 1, appear * animation[i]);
                GUI.DrawTexture(new Rect(-250 + Mathf.Sin(angle) * 3 * animation[i], -250 - Mathf.Cos(angle) * 3 * animation[i], 500, 500), highlights[i]);
            }
            GUI.color = previous * new Color(1, 1, 1, appear);
            GUI.DrawTexture(new Rect(-104, -104, 208, 208), centerPlate);
            GUI.color = previous;
        }

        private static void DrawEditor()
        {
            const float width = 1000, height = 740;
            float scale = Mathf.Min(1f, (UI.GuiScreenWidth - 24) / width, (UI.GuiScreenHeight - 24) / height);
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = previous * Matrix4x4.TRS(new Vector3((UI.GuiScreenWidth - width * scale) / 2,
                (UI.GuiScreenHeight - height * scale) / 2, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            try { GUI.ModalWindow(0x594D07, new Rect(0, 0, width, height), DrawEditorWindow, GUIContent.none, GUIStyle.none); }
            finally { GUI.matrix = previous; }
        }

        private static void DrawEditorWindow(int id)
        {
            UI.CreatUiBox(new Rect(0, 0, 1000, 740), UI_Windows.WindowsTexture);
            UI.CreatUiBox(new Rect(12, 88, 976, 568), UI_Windows.gongnengquTexture);
            Label(24, 8, 810, 30, "动作管理", number);
            Label(24, 38, 810, 44, "长按 U：轮盘选择    U+数字：直接播放    J+数字：开始 / 结束录制", note);
            if (Button(884, 30, 92, 38, "关闭 ×")) Close();
            Label(24, 92, 280, 30, "1. 选择数字槽位", label);
            Label(334, 92, 640, 30, "2. 点击文件绑定到 U+" + selectedSlot, label);
            for (int slot = 1; slot <= 9; slot++)
            {
                string file = Binding(slot);
                if (Button(24, 130 + (slot - 1) * 52, 280, 46, slot + "    " + (file.Length == 0 ? "未绑定" : file), slot == selectedSlot)) selectedSlot = slot;
            }
            Label(334, 128, 58, 34, "搜索", label);
            search = GUI.TextField(new Rect(400, 128, 442, 34), search, UI.SetTxtStyle());
            if (Button(854, 128, 120, 34, "刷新文件")) Refresh();
            GUILayout.BeginArea(new Rect(334, 174, 640, 420));
            fileScroll = GUILayout.BeginScrollView(fileScroll);
            foreach (string file in files)
            {
                if (search.Length > 0 && file.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                bool assigned = string.Equals(Binding(selectedSlot), file, StringComparison.OrdinalIgnoreCase);
                if (UI.TabButton((assigned ? "✓  " : "绑定  ") + file, assigned, GUILayout.MinHeight(42))) Bind(file);
            }
            if (files.Length == 0) UI.Label("暂无本地文件。J+数字录制后会自动出现在这里。\n默认编号动作首次播放时仍可自动下载。");
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (Button(24, 612, 136, 38, "恢复本槽默认")) Bind(selectedSlot + ".txt");
            if (Button(168, 612, 136, 38, "清空本槽绑定")) Bind("");
            if (Button(334, 612, 304, 38, FolderReplay.IsRecording ? "结束录制并另存" : "录制新动作到数字 " + selectedSlot))
            {
                FolderReplay.ToggleRecordSlot(FolderReplay.IsRecording ? FolderReplay.RecordingSlot : selectedSlot);
                if (FolderReplay.IsRecording) Close();
                else Refresh();
            }
            if (Button(650, 612, 154, 38, "停止当前回放")) FolderReplay.Stop("已停止回放");
            if (Button(816, 612, 158, 38, "打开动作文件夹"))
                Application.OpenURL(new Uri(FolderReplay.GetFolderPath() + Path.DirectorySeparatorChar).AbsoluteUri);
            Label(24, 662, 950, 32, status, note);
            Label(24, 698, 950, 26, "录制自动另存并绑定，原文件保留；数字绑定重启后仍然有效。", note);
        }

        private static void EnsureRing()
        {
            if (ring != null) return;
            const int size = 512;
            var pixels = new Color32[size * size];
            var centerPixels = new Color32[size * size];
            var shadowPixels = new Color32[size * size];
            var sectors = new Color32[9][];
            for (int i = 0; i < 9; i++) sectors[i] = new Color32[pixels.Length];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - size / 2) * 500 / size;
                    float dy = -(y + 0.5f - size / 2) * 500 / size;
                    float radius = Mathf.Sqrt(dx * dx + dy * dy);
                    int index = y * size + x;
                    float centerRadius = radius * 208 / 500;
                    float centerAlpha = Mathf.Clamp01(101 - centerRadius);
                    byte centerShade = centerRadius > 98.5f ? (byte)85 : (byte)43;
                    centerPixels[index] = new Color32(centerShade, centerShade, centerShade, (byte)(246 * centerAlpha));
                    float shadowRadius = radius * 540 / 500;
                    shadowPixels[index] = new Color32(0, 0, 0, (byte)(68 * Mathf.Clamp01((265 - shadowRadius) / 24)));
                    int slot = ReplayWheelGesture.SlotAt(dx, dy);
                    if (slot == 0) continue;
                    float angle = (float)((Math.Atan2(dx, -dy) * 180 / Math.PI + 380) % 40) - 20;
                    float side = (18.5f - Mathf.Abs(angle)) * Mathf.Deg2Rad * radius;
                    float radialEdge = Mathf.Min(radius - 106, 244 - radius);
                    float edge = Mathf.Min(radialEdge, side);
                    const float corner = 7;
                    if (radialEdge < corner && side < corner)
                        edge = corner - Mathf.Sqrt((corner - radialEdge) * (corner - radialEdge) + (corner - side) * (corner - side));
                    float alpha = Mathf.Clamp01(edge + 0.5f);
                    float light = Mathf.Clamp01((244 - radius) / 138f) * 11 + Mathf.Clamp01((120 - dy) / 360) * 5;
                    byte shade = (byte)(55 + light);
                    if (edge < 1.5f) shade += 16;
                    pixels[index] = new Color32(shade, shade, shade, (byte)(236 * alpha));
                    bool accent = 244 - radius < 3.5f;
                    sectors[slot - 1][index] = accent
                        ? new Color32(0, 190, 146, (byte)(255 * alpha))
                        : new Color32((byte)(30 + light), (byte)(86 + light), (byte)(74 + light), (byte)(247 * alpha));
                }
            ring = Texture(size, pixels);
            centerPlate = Texture(size, centerPixels);
            shadow = Texture(size, shadowPixels);
            for (int i = 0; i < 9; i++) highlights[i] = Texture(size, sectors[i]);
        }

        private static Texture2D Texture(int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        internal static void Release()
        {
            Close();
            if (ring != null) UnityEngine.Object.Destroy(ring);
            if (centerPlate != null) UnityEngine.Object.Destroy(centerPlate);
            if (shadow != null) UnityEngine.Object.Destroy(shadow);
            ring = null;
            centerPlate = shadow = null;
            for (int i = 0; i < highlights.Length; i++) { if (highlights[i] != null) UnityEngine.Object.Destroy(highlights[i]); highlights[i] = null; }
        }
    }
}
