using System;
using System.Linq;
using System.Reflection;
using Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using YxModDll.Mod.Emoji;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class ChatMessageView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        internal EmojiText Label;
        internal RichChatMessage Message;
        internal NetHost Sender;
        private static ChatMessageView hovered;
        private static string pendingUrl;
        private static NetHost pendingPlayer;
        private static Rect popup;
        internal static bool HasPopup => pendingUrl != null || pendingPlayer != null;

        internal static void ClosePopup()
        {
            pendingUrl = null; pendingPlayer = null;
            Refocus();
        }
        internal static void Refocus()
        {
            if (NetChat.typing && NetChat.instance != null && NetChat.instance.input != null)
                NetChat.instance.input.ActivateInputField();
        }

        public void OnPointerEnter(PointerEventData data) { hovered = this; }
        public void OnPointerExit(PointerEventData data) { if (hovered == this) hovered = null; }
        private void OnDisable() { if (hovered == this) hovered = null; }

        private RichChatSpan Hit(Vector2 pointer)
        {
            if (Label == null || Message == null || HookNetChat.instance == null || !HookNetChat.instance.ContainsPointer(pointer)) return null;
            Canvas canvas = Label.canvas;
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Label.rectTransform, pointer, camera, out Vector2 point)) return null;
            foreach (EmojiLayout.Unit unit in Label.Layout.Units)
            {
                if (unit.Newline || unit.Width <= 0) continue;
                Vector2 top = Label.LocalCaret(unit.Start);
                if (point.x < top.x || point.x >= top.x + unit.Width || point.y > top.y || point.y < top.y - unit.Height) continue;
                // Explicit actions win over an inherited hover-only range.
                return Message.SpanAt(unit.Start);
            }
            return null;
        }

        public void OnPointerClick(PointerEventData data)
        {
            if (!NetChat.typing || EmojiManager.IsOpen || HasPopup) return;
            if (data.button == PointerEventData.InputButton.Right)
            { GUIUtility.systemCopyBuffer = Message.PlainText; Refocus(); return; }
            if (data.button != PointerEventData.InputButton.Left) return;
            RichChatSpan span = Hit(data.position);
            if (span == null) { Refocus(); return; }
            switch (span.Action)
            {
                case "open_url":
                    if (RichChatMessage.TryUrl(span.Value, out string url)) { pendingUrl = url; PlacePopup(data.position); }
                    break;
                case "player":
                    if (Current(Sender)) { pendingPlayer = Sender; PlacePopup(data.position); }
                    break;
                case "suggest_command": EmojiChatInput.SetChatText(span.Value); break;
                case "copy_to_clipboard": GUIUtility.systemCopyBuffer = span.Value; break;
                case "run_command":
                    if (RichChatMessage.IsInvitationCommand(span.Value)) RichChatService.TrySendCommand(span.Value);
                    break;
            }
            Refocus();
        }

        private static bool Current(NetHost host)
        {
            return host != null && NetGame.instance != null && ReferenceEquals(NetGame.instance.FindAnyHost(host.hostId), host);
        }

        internal static string PlayerHover(NetHost host)
        {
            if (host == null) return null;
            NetPlayer player = host.players.FirstOrDefault(p => p != null && p.human != null)
                ?? host.players.FirstOrDefault(p => p != null);
            string index = player != null && player.human != null ? UI.GetHumanListIndex(player.human, true).ToString() : "-";
            string steamId = ChatRecordManager.ResolvePlayerSteamId(host, player);
            return Chat.QuDiaoDaiMa(ChatRecordManager.ResolvePlayerName(host, player), "") + "/" + index
                + (!string.IsNullOrEmpty(steamId) ? "\nSteam ID：" + steamId : "") + "\n点击打开玩家操作";
        }

        private static void PlacePopup(Vector2 pointer)
        {
            Vector2 point = UI.ScreenToGuiPoint(pointer);
            float width = Mathf.Min(440, Screen.width / UI.GuiScale - 16);
            popup = new Rect(Mathf.Clamp(point.x, 8, Screen.width / UI.GuiScale - width - 8),
                Mathf.Clamp(point.y, 8, Mathf.Max(8, Screen.height / UI.GuiScale - 278)), width, 270);
        }

        internal static void DrawOverlay()
        {
            if (!NetChat.typing || !NetChat.visible) { pendingUrl = null; pendingPlayer = null; hovered = null; return; }
            if (EmojiManager.IsOpen) return;
            using (UI.BeginGuiScale())
            {
                if (HasPopup)
                {
                    popup = GUI.Window(77180617, popup, DrawPopup, pendingUrl != null ? "打开链接" : "玩家操作");
                    return;
                }
                RichChatSpan span = hovered != null ? hovered.Hit(Input.mousePosition) : null;
                if (span == null || string.IsNullOrEmpty(span.Hover)) return;
                string tooltip = span.Action == "player" ? PlayerHover(hovered.Sender) : span.Hover;
                if (tooltip == null) return;
                var style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, wordWrap = true, richText = false, fontSize = 16, padding = new RectOffset(10, 10, 8, 8) };
                float width = Mathf.Min(380, Screen.width / UI.GuiScale - 16);
                float height = Mathf.Min(Screen.height / UI.GuiScale - 16, style.CalcHeight(new GUIContent(tooltip), width));
                Vector2 point = UI.ScreenToGuiPoint(Input.mousePosition);
                GUI.Box(new Rect(Mathf.Clamp(point.x + 16, 8, Screen.width / UI.GuiScale - width - 8),
                    Mathf.Clamp(point.y + 20, 8, Screen.height / UI.GuiScale - height - 8), width, height), tooltip, style);
            }
        }

        private static void DrawPopup(int id)
        {
            GUILayout.Space(8);
            if (pendingUrl != null)
            {
                var text = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
                GUILayout.Label(pendingUrl, text, GUILayout.Height(140));
                if (GUILayout.Button("打开", GUILayout.Height(28)))
                {
                    string url = pendingUrl; ClosePopup();
                    if (RichChatMessage.TryUrl(url, out string checkedUrl)) Application.OpenURL(checkedUrl);
                }
                if (GUILayout.Button("复制链接", GUILayout.Height(28))) { GUIUtility.systemCopyBuffer = pendingUrl; ClosePopup(); }
            }
            else if (Current(pendingPlayer))
            {
                GUILayout.Label(Chat.QuDiaoDaiMa(pendingPlayer.name, ""), new GUIStyle(GUI.skin.label) { richText = false });
                if (GUILayout.Button("请求传送到他身边", GUILayout.Height(30))) PlayerCommand("tpa");
                if (GUILayout.Button("邀请他传送到我身边", GUILayout.Height(30))) PlayerCommand("tpahere");
                if (GUILayout.Button("复制名字", GUILayout.Height(30))) { GUIUtility.systemCopyBuffer = Chat.QuDiaoDaiMa(pendingPlayer.name, ""); ClosePopup(); }
                if (GUILayout.Button("复制 Steam ID", GUILayout.Height(30)))
                {
                    GUIUtility.systemCopyBuffer = ChatRecordManager.ResolvePlayerSteamId(pendingPlayer, pendingPlayer.players.FirstOrDefault(p => p != null));
                    ClosePopup();
                }
            }
            else { GUILayout.Label("玩家已离开房间。"); }
            if (GUILayout.Button("关闭", GUILayout.Height(28))) ClosePopup();
        }

        private static void PlayerCommand(string verb)
        {
            NetPlayer player = pendingPlayer.players.FirstOrDefault(p => p != null && p.human != null);
            string token = player != null ? Chat.GetHumanTargetToken(player.human) : null;
            ClosePopup();
            if (!string.IsNullOrEmpty(token)) RichChatService.TrySendCommand(verb + " @" + token);
        }
    }
}
