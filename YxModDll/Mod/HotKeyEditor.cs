using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace YxModDll.Mod
{
    internal sealed class HotKeyBinding
    {
        internal readonly string ConfigKey, Name;
        internal readonly int Group, Numbers;
        internal readonly List<KuaiJieJian_Type> Keys;
        internal readonly KuaiJieJian_Type[] Defaults;

        internal HotKeyBinding(string configKey, string name, int group, int numbers,
            List<KuaiJieJian_Type> keys, KuaiJieJian_Type[] defaults)
        {
            ConfigKey = configKey; Name = name; Group = group; Numbers = numbers;
            Keys = keys; Defaults = defaults;
        }

        internal bool Uses(KeyCode key) => key != KeyCode.None && Keys.Any(k => k.keyCode1 == key || k.keyCode2 == key);

        internal List<KuaiJieJian_Type> WithKey(int slot, KuaiJieJian_Type key)
        {
            var next = Keys.Where(k => k.keyCode1 != KeyCode.None).ToList();
            if (slot >= 0 && slot < next.Count) next[slot] = key;
            else next.Add(key);
            return next.GroupBy(k => (k.keyCode1, k.keyCode2)).Select(g => g.First()).ToList();
        }

        internal void Save(List<KuaiJieJian_Type> next)
        {
            INI.SaveHotKeyList(ConfigKey, next);
            // Keep the public HotKey fields and registry pointing at the same list.
            Keys.Clear();
            Keys.AddRange(next);
        }
    }

    // Single key is committed on release, so a held modifier can also be bound by itself.
    // Two held keys keep the existing first-key + second-key trigger semantics.
    internal sealed class HotKeyCapture
    {
        internal KeyCode First;
        internal KuaiJieJian_Type Candidate;
        internal bool Armed;

        internal void Press(KeyCode key, KeyCode modifier)
        {
            if (!Armed || Candidate != null || key == KeyCode.None) return;
            if (modifier != KeyCode.None && modifier != key && !IsModifier(key))
                Candidate = new KuaiJieJian_Type(modifier, key);
            else if (First != KeyCode.None && First != key)
                Candidate = new KuaiJieJian_Type(First, key);
            else First = key;
        }

        internal void Release(KeyCode key)
        {
            if (Armed && Candidate == null && First == key && key != KeyCode.None)
                Candidate = new KuaiJieJian_Type(key);
        }

        internal static bool IsModifier(KeyCode key) => key == KeyCode.LeftControl || key == KeyCode.RightControl
            || key == KeyCode.LeftShift || key == KeyCode.RightShift || key == KeyCode.LeftAlt || key == KeyCode.RightAlt
            || key == KeyCode.LeftWindows || key == KeyCode.RightWindows || key == KeyCode.LeftCommand || key == KeyCode.RightCommand;
    }

    internal static class HotKeyEditor
    {
        internal static bool IsOpen { get; private set; }
        internal static bool BlockGameplayInput => IsOpen || waitForRelease;
        private static bool waitForRelease;
        private static int closedFrame, candidateFrame;
        private static HotKeyBinding selected;
        private static KeyCode selectedKey;
        private static int group;
        private static int slot;
        private static string status = "点击键盘查看绑定，或从右侧选择要修改的功能。";
        private static HotKeyCapture capture;
        private static Vector2 listScroll, bindingScroll;
        private static readonly KeyCode[] CaptureKeys = ((KeyCode[])Enum.GetValues(typeof(KeyCode)))
            .Where(k => k > KeyCode.None && k <= KeyCode.Mouse6).Distinct().ToArray();
        private static readonly KeyCode[] Modifiers = { KeyCode.LeftControl, KeyCode.RightControl,
            KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftWindows, KeyCode.RightWindows };
        private static readonly string[] Groups = { "全部", "菜单", "常用", "玩家" };

        internal static void Open()
        {
            HotKey.EnsureLoaded();
            IsOpen = true;
            selected = HotKey.Bindings.FirstOrDefault();
            selectedKey = KeyCode.None;
            group = 0; capture = null;
            HotKey.ResetNumberInput();
            KeyboardVisual.RefreshBindings();
            status = "点击键盘查看绑定，或从右侧选择要修改的功能。";
            if (MenuSystem.instance != null) MenuSystem.instance.EnterMenuInputMode();
        }

        internal static void Close()
        {
            if (!IsOpen) return;
            IsOpen = false; capture = null;
            waitForRelease = true; closedFrame = Time.frameCount;
        }

        internal static void Update()
        {
            // Delay unblocking until a later, entirely released frame, independent of Update order.
            if (waitForRelease && !Input.anyKey && Time.frameCount > closedFrame + 1) waitForRelease = false;
            if (!IsOpen) return;
            if (!Application.isFocused) { capture = null; return; }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (capture != null) { capture = null; status = "已取消改键，原绑定保留。"; }
                else Close();
                return;
            }
            if (capture == null || capture.Candidate != null) return;
            if (!capture.Armed)
            {
                if (!Input.anyKey) capture.Armed = true;
                return;
            }
            // A released first key must not form a chord with an unrelated next key.
            if (capture.First != KeyCode.None && Input.GetKeyUp(capture.First)) capture.Release(capture.First);
            KeyCode modifier = KeyCode.None;
            foreach (var key in Modifiers) if (Input.GetKey(key)) { modifier = key; break; }
            // Read modifiers first when both keys arrive in the same frame.
            foreach (var key in CaptureKeys.Where(HotKeyCapture.IsModifier))
                if (Input.GetKeyDown(key)) capture.Press(key, KeyCode.None);
            foreach (var key in CaptureKeys)
            {
                if (!HotKeyCapture.IsModifier(key) && Input.GetKeyDown(key)) capture.Press(key, modifier);
            }
            if (capture.Candidate != null) candidateFrame = Time.frameCount;
        }

        private static void StartCapture(int index)
        {
            slot = index; capture = new HotKeyCapture();
            GUI.FocusControl(null);
            status = "请先松开按键，再按新键；组合键请按住第一键再按第二键。Esc 取消。";
        }

        private static void Save(List<KuaiJieJian_Type> next)
        {
            try
            {
                selected.Save(next);
                HotKey.ResetNumberInput();
                capture = null;
                KeyboardVisual.RefreshBindings();
                status = "已保存「" + selected.Name + "」：" + HotKey.GetKeyName(selected.Keys, selected.Numbers);
            }
            catch (IOException error) { status = "保存失败，原绑定保留：" + error.Message; }
            catch (UnauthorizedAccessException error) { status = "无法写入快捷键.ini，原绑定保留：" + error.Message; }
        }

        internal static string Conflicts(HotKeyBinding binding, KuaiJieJian_Type candidate)
        {
            var names = new List<string>();
            foreach (var other in HotKey.Bindings)
            {
                if (other == binding) continue;
                if (other.Keys.Any(k => k.keyCode1 == candidate.keyCode1 && k.keyCode2 == candidate.keyCode2
                    || k.keyCode2 == KeyCode.None && candidate.keyCode2 != KeyCode.None && k.keyCode1 == candidate.keyCode2
                    || candidate.keyCode2 == KeyCode.None && k.keyCode2 != KeyCode.None && candidate.keyCode1 == k.keyCode2))
                    names.Add(other.Name + (other.Numbers > 0 ? "（+玩家编号）" : ""));
            }
            return string.Join("、", names.ToArray());
        }

        internal static void Draw()
        {
            if (!IsOpen) return;
            using (UI.BeginGuiScale())
            {
                KeyboardVisual.EnsureStyles();
                var dim = new Rect(0, 0, UI.GuiScreenWidth, UI.GuiScreenHeight);
                KeyboardVisual.Box(ref dim, 0);
                // Fit the whole keyboard on small screens and when custom UI scale is increased.
                float scale = Mathf.Min(1f, (UI.GuiScreenWidth - 24f) / 1820f, (UI.GuiScreenHeight - 24f) / 950f);
                Matrix4x4 previous = GUI.matrix;
                GUI.matrix = previous * Matrix4x4.TRS(new Vector3((UI.GuiScreenWidth - 1820f * scale) / 2f,
                    (UI.GuiScreenHeight - 950f * scale) / 2f, 0), Quaternion.identity, new Vector3(scale, scale, 1));
                try
                {
                    GUI.ModalWindow(0x594D06, new Rect(0, 0, 1820, 950), DrawWindow, GUIContent.none, GUIStyle.none);
                }
                finally { GUI.matrix = previous; }
            }
        }

        private static void DrawWindow(int windowId)
        {
            var panel = new Rect(0, 0, 1820, 950);
            KeyboardVisual.Box(ref panel, 1);
            KeyboardVisual.Label(28, 18, 1450, 40, "键盘与快捷键", 0);
            KeyboardVisual.Label(28, 63, 1500, 32, "YxMod 绑定总览   ·   彩色：已绑定   ·   亮色：当前按下   ·   点击键帽查看功能", 1);
            if (KeyboardVisual.Button(1660, 24, 132, 44, "关闭 ×")) Close();
            bool recording = capture != null && capture.Candidate == null;
            var current = Event.current;
            if ((recording || candidateFrame == Time.frameCount) && (current.isKey || current.isMouse || current.type == EventType.ScrollWheel)) current.Use();
            bool enabledBefore = GUI.enabled;
            GUI.enabled = enabledBefore && capture == null;
            KeyCode beforeKey = selectedKey;
            KeyboardVisual.DrawKeyboard(28, 125, ref selectedKey);
            if (selectedKey != beforeKey)
            {
                selected = HotKey.Bindings.FirstOrDefault(b => b.Uses(selectedKey));
                group = 0;
                listScroll = Vector2.zero;
            }
            DrawFunctionList();
            GUI.enabled = enabledBefore;
            DrawSelectedBinding();
            KeyboardVisual.Label(28, 904, 1764, 32, status, 1);
        }

        private static void DrawFunctionList()
        {
            const float left = 1438;
            KeyboardVisual.Label(left, 108, 350, 32, selectedKey == KeyCode.None ? "选择功能" : HotKey.FormatKeyCodeName(selectedKey) + " 的绑定", 0);
            var area = new Rect(left, 148, 354, 474);
            GUILayout.BeginArea(area);
            group = GUILayout.Toolbar(group, Groups, KeyboardVisual.SmallButton);
            if (selectedKey != KeyCode.None && GUILayout.Button("← 显示全部按键", KeyboardVisual.SmallButton)) selectedKey = KeyCode.None;
            listScroll = GUILayout.BeginScrollView(listScroll);
            int count = 0;
            foreach (var binding in HotKey.Bindings)
            {
                if (group != 0 && binding.Group != group - 1 || selectedKey != KeyCode.None && !binding.Uses(selectedKey)) continue;
                count++;
                string caption = binding.Name + "\n" + HotKey.GetKeyName(binding.Keys, binding.Numbers);
                Color saved = GUI.backgroundColor;
                if (binding == selected) GUI.backgroundColor = new Color(0.25f, 0.85f, 0.95f);
                if (GUILayout.Button(caption, KeyboardVisual.ActionButton, GUILayout.MinHeight(62))) selected = binding;
                GUI.backgroundColor = saved;
            }
            if (count == 0) GUILayout.Label("这个按键还没有 YxMod 绑定。\n点“显示全部按键”选择功能后可改键。", KeyboardVisual.Note);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private static void DrawSelectedBinding()
        {
            var rect = new Rect(28, 642, 1764, 244);
            KeyboardVisual.Box(ref rect, 2);
            if (selected == null)
            {
                KeyboardVisual.Label(48, 670, 1700, 70, "这个按键还没有 YxMod 绑定。点右侧“显示全部按键”，选择功能后即可设置。", 1);
                return;
            }
            KeyboardVisual.Label(48, 650, 1700, 36, selected.Name, 0);
            string hint = selected.Numbers == 0 ? "点击已有绑定更换，或添加备用键。更改自动保存到快捷键.ini。"
                : "只需修改前面的按键；使用时再" + (selected.Numbers == 1 ? "按一个玩家编号" : "依次按两个玩家编号") + "（1–9、0）。";
            KeyboardVisual.Label(48, 692, 1700, 30, hint, 1);
            if (capture == null)
            {
                var keys = selected.Keys.Where(k => k.keyCode1 != KeyCode.None).ToList();
                var bindingsArea = new Rect(48, 730, 1710, 78);
                GUILayout.BeginArea(bindingsArea);
                bindingScroll = GUILayout.BeginScrollView(bindingScroll, false, false);
                GUILayout.BeginHorizontal();
                for (int i = 0; i < keys.Count; i++)
                {
                    string text = HotKey.GetKeyName(new List<KuaiJieJian_Type> { keys[i] }, selected.Numbers);
                    if (GUILayout.Button(text, KeyboardVisual.SmallButton, GUILayout.Width(252))) StartCapture(i);
                    if (GUILayout.Button("×", KeyboardVisual.SmallButton, GUILayout.Width(40)))
                    {
                        var next = new List<KuaiJieJian_Type>(keys); next.RemoveAt(i); Save(next);
                    }
                }
                if (GUILayout.Button(keys.Count == 0 ? "设置按键" : "+ 备用键", KeyboardVisual.SmallButton, GUILayout.Width(200))) StartCapture(-1);
                GUILayout.EndHorizontal();
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                if (KeyboardVisual.Button(48, 814, 200, 44, "恢复本项默认")) Save(selected.Defaults.ToList());
                if (KeyboardVisual.Button(264, 814, 200, 44, "清除本项绑定")) Save(new List<KuaiJieJian_Type>());
                KeyboardVisual.Label(490, 814, 1250, 44, "Esc 关闭   ·   游戏原生设置中的移动、跳跃等按键请在原生菜单修改", 1);
                return;
            }
            if (capture.Candidate == null)
            {
                string pending = capture.First == KeyCode.None ? "等待按键…" : HotKey.FormatKeyCodeName(capture.First) + " …（松开保存单键，继续按可组成组合键）";
                KeyboardVisual.Label(48, 735, 1460, 45, pending, 0);
                KeyboardVisual.Label(48, 794, 1430, 64, "支持鼠标侧键与左右 Ctrl / Shift / Alt。录入期间暂停游戏按键操作。", 1);
                // Mouse clicks are themselves valid binding input; use Escape to cancel recording.
                return;
            }
            string candidate = HotKey.GetKeyName(new List<KuaiJieJian_Type> { capture.Candidate }, selected.Numbers);
            KeyboardVisual.Label(48, 730, 1200, 44, "新绑定：" + candidate, 0);
            string conflict = Conflicts(selected, capture.Candidate);
            KeyboardVisual.Label(48, 778, 1250, 92, conflict.Length == 0 ? "确认后立即生效，并在下次启动保留。"
                : "同时使用该按键的功能：" + conflict + "。功能可能在不同界面或编号条件下触发，请确认。", 1);
            if (KeyboardVisual.Button(1354, 739, 196, 48, "确认保存")) Save(selected.WithKey(slot, capture.Candidate));
            if (KeyboardVisual.Button(1568, 739, 196, 48, "重新录入")) StartCapture(slot);
            if (KeyboardVisual.Button(1568, 810, 196, 44, "取消")) capture = null;
        }
    }
}
