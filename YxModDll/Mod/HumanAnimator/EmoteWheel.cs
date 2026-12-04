using System;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod.Features;
using YxModDll.Patches;

namespace YxModDll.Mod.HumanAnimator
{
    internal static class EmoteWheel
    {
        private static KuaiJieJian_Type heldKey;
        private static Human owner;
        private static NetHost room;
        private static int page;
        private static bool layered = true;
        private static int closedFrame = -10;
        private static float openedAt;
        private static readonly float[] hover = new float[9];
        private static GUIStyle title, name, hint;
        internal static bool IsOpen => heldKey != null;
        internal static bool BlockGameplayInput => IsOpen || Time.frameCount - closedFrame <= 1;
        private const int FirstFavorite = 256;
        private static int Count => EmoteCatalog.Count + FavoritePose.Items.Count;
        private static int Pages => (Count + 8) / 9;

        internal static void Update()
        {
            if (!IsOpen && !HotKey.Is(HotKey.EmoteMenu)) return;
            Human human = Human.Localplayer;
            if (!Application.isFocused || human == null || human.player == null || human.ragdoll == null ||
                !FeatureManager.enableHotkeys || NetChat.typing || Shell.visible || HotKeyEditor.BlockGameplayInput ||
                ReplayMenu.IsOpen || ItemPendantMenu.BlockGameplayInput || MiniMap.IsWorldMapOpen || FreeRoamCam.allowFreeRoam ||
                MenuSystem.instance == null || MenuSystem.instance.state != MenuSystemState.Inactive ||
                (!IsOpen && MenuSystem.keyboardState != KeyboardState.None))
            {
                Close();
                return;
            }
            if (!IsOpen)
            {
                if (!EmoteWheelProtocol.Available)
                {
                    if (NetGame.isClient) RichChatService.Notice(NetGame.instance.local, "表情轮盘需要房主使用支持此功能的 YxMod。");
                    return;
                }
                heldKey = HotKey.EmoteMenu.Find(k => k != null && HotKey.IsHotKeyHeld(k));
                if (heldKey == null) return;
                FavoritePose.Refresh();
                page = Mathf.Clamp(page, 0, Pages - 1);
                owner = human;
                room = NetGame.isClient ? NetGame.instance.server : NetGame.instance.local;
                openedAt = Time.unscaledTime;
                Array.Clear(hover, 0, hover.Length);
                MenuSystem.instance.EnterMenuInputMode();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }
            if (owner != human || !EmoteWheelProtocol.Available || room != (NetGame.isClient ? NetGame.instance.server : NetGame.instance.local) ||
                Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                Close();
                return;
            }
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (scroll != 0) page = (page + (scroll > 0 ? -1 : 1) + Pages) % Pages;
            int number = Choice(ReplayMenu.WheelPointer);
            if (number >= FirstFavorite && Input.GetKeyDown(KeyCode.Delete))
            {
                string notice = FavoritePose.Items[number - FirstFavorite].Delete();
                page = Mathf.Min(page, Pages - 1);
                Close();
                RichChatService.Notice(NetGame.instance.local, notice);
                return;
            }
            if (HotKey.IsHotKeyHeld(heldKey)) return;
            Close();
            if (number >= FirstFavorite) EmoteWheelProtocol.SelectPose(human, FavoritePose.Items[number - FirstFavorite], layered);
            else if (number >= 0) EmoteWheelProtocol.Select(human, number, layered);
        }

        private static int Choice(Vector2 pointer)
        {
            if (pointer.sqrMagnitude < 106f * 106f) return 0;
            int slot = ReplayWheelGesture.SlotAt(pointer.x, pointer.y);
            int index = page * 9 + slot - 1;
            return slot > 0 && index < Count ? NumberAt(index) : -1;
        }

        private static int NumberAt(int index) => index < EmoteCatalog.Count ? EmoteCatalog.NumberAt(index) :
            FirstFavorite + index - EmoteCatalog.Count;

        private static string Name(int number)
        {
            if (number >= FirstFavorite) return FavoritePose.Items[number - FirstFavorite].Name;
            return EmoteCatalog.TryGet(number, out var clip) ? clip.Name : number == 0 ? "停止动作" : "取消";
        }

        internal static void Close()
        {
            if (!IsOpen) return;
            heldKey = null;
            owner = null;
            room = null;
            closedFrame = Time.frameCount;
            if (MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.Inactive && !UI_Main.ShowShuBiao)
                MenuSystem.instance.ExitMenuInputMode();
        }

        internal static void Draw()
        {
            if (!IsOpen) return;
            using (UI.BeginGuiScale())
            {
                UI.EnsureStyles();
                if (name == null)
                {
                    name = new GUIStyle(UI.styleLabel()) { alignment = TextAnchor.MiddleCenter, fontSize = 17, fontStyle = FontStyle.Bold };
                    title = new GUIStyle(name) { fontSize = 22 };
                    hint = new GUIStyle(name) { fontSize = 13, fontStyle = FontStyle.Normal };
                }
                Matrix4x4 matrix = GUI.matrix;
                Color color = GUI.color;
                int depth = GUI.depth;
                try
                {
                    GUI.depth = -110;
                    GUI.matrix = matrix * ReplayMenu.WheelMatrix;
                    Vector2 pointer = ReplayMenu.WheelPointer;
                    ReplayMenu.DrawWheelChrome(pointer, Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.12f), hover);
                    for (int i = 0; i < 9 && page * 9 + i < Count; i++)
                    {
                        int number = NumberAt(page * 9 + i);
                        float angle = i * 40 * Mathf.Deg2Rad;
                        float x = 177 * Mathf.Sin(angle), y = -177 * Mathf.Cos(angle);
                        UI.LabelAt(x - 60, y - 25, 120, 30, Name(number), name);
                        UI.LabelAt(x - 35, y + 4, 70, 21, number >= FirstFavorite ? "收藏姿势" : "Y" + number, hint);
                    }
                    int choice = Choice(pointer);
                    string selected = Name(choice);
                    UI.LabelAt(-90, -60, 180, 25, "表情轮盘", hint);
                    UI.LabelAt(-96, -25, 192, 45, selected, title);
                    UI.LabelAt(-86, 26, 172, 26, $"第 {page + 1} / {Pages} 页", hint);
                    var wheelMode = new Rect(-178, 260, 170, 36);
                    var yMode = new Rect(8, 260, 170, 36);
                    if (UI.ButtonAt(ref wheelMode, layered ? "轮盘：叠加" : "轮盘：整身", layered))
                        layered = !layered;
                    bool layeredY = owner != null && owner.GetExt().layeredY;
                    if (UI.ButtonAt(ref yMode, layeredY ? "Y 键：叠加" : "Y 键：整身", layeredY))
                        EmoteWheelProtocol.Select(owner, EmoteWheelProtocol.SetYMode, !layeredY);
                    UI.LabelAt(-300, 302, 600, 32, choice >= FirstFavorite ? "松开播放姿势　·　Delete 删除收藏　·　右键取消" : "点击切换模式　·　滚轮翻页　·　松开选择　·　右键取消", hint);
                    if (Event.current.isMouse || Event.current.type == EventType.ScrollWheel) Event.current.Use();
                }
                finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
            }
        }
    }
}
