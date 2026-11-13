using System;
using System.Collections.Generic;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public partial class MiniMap
    {
        private struct PlayerMarker
        {
            public Human human;
            public Vector3 viewport;
            public Rect bodyViewport;
            public bool hasBodyBounds;
        }

        private readonly List<PlayerMarker> playerMarkers = new List<PlayerMarker>();
        private Human mapFollowTarget;
        private Human contextTarget;
        private bool contextOpen;
        private Rect contextRect;
        private Vector2 contextScroll;
        private UiState playerSubMenu;
        private UiState playerSubMenuLayout;
        private Rect playerSubMenuRect;
        private bool leftHandTakenOver;
        private bool rightHandTakenOver;
        private string mapNotice;
        private float noticeUntil;

        internal static bool IsPlayerContextOpen => IsWorldMapOpen && instance != null && instance.contextOpen && instance.contextTarget != null;

        public static bool MapInputActive => IsWorldMapOpen && instance != null && !pointTextFocused && !IsPlayerContextOpen && !NetChat.typing && !Shell.visible
            && MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.Inactive;

        private void ResetMapInteraction()
        {
            ResetPointInteraction();
            contextOpen = false;
            contextTarget = null;
            playerSubMenu = UiState.Null;
            playerSubMenuLayout = UiState.Null;
            playerMarkers.Clear();
            mapFollowTarget = null;
            leftHandTakenOver = rightHandTakenOver = false;
            mapNotice = null;
        }

        // 原版在菜单输入模式中屏蔽跳跃并缓存手臂；这里只接管本地当前角色的地图操作。
        public static void ApplyCharacterInput(HumanControls controls, ref float walkForward, ref float walkRight,
            ref float cameraPitch, ref float cameraYaw, ref float leftExtend, ref float rightExtend,
            ref bool jump, ref bool playDead, ref bool shooting)
        {
            if (IsWorldMapOpen && (pointTextFocused || IsPlayerContextOpen))
            {
                Human editing = GetLocalHuman();
                if (editing != null && editing.controls == controls)
                {
                    walkForward = walkRight = 0f;
                    jump = playDead = shooting = false;
                    cameraYaw = controls.cameraYawAngle; cameraPitch = controls.cameraPitchAngle;
                    leftExtend = controls.leftExtend; rightExtend = controls.rightExtend;
                }
                return;
            }
            if (!MapInputActive) return;
            Human local = GetLocalHuman();
            if (local == null || local.controls != controls) return;
            walkForward = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
            walkRight = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            float magnitude = Mathf.Sqrt(walkForward * walkForward + walkRight * walkRight);
            if (magnitude > 1f) { walkForward /= magnitude; walkRight /= magnitude; }
            // 相对地图方向移动；鼠标移动不再转动人物镜头，右键也不会触发抓取。
            cameraYaw = worldYaw;
            cameraPitch = controls.cameraPitchAngle;
            jump = Input.GetKey(KeyCode.Space);
            playDead = false;
            shooting = false;
            // 进入时保留原有抓取，首次按 Q/E 后接管对应手，松键即放手。
            if (Input.GetKey(KeyCode.Q)) instance.leftHandTakenOver = true;
            if (Input.GetKey(KeyCode.E)) instance.rightHandTakenOver = true;
            if (instance.leftHandTakenOver) leftExtend = Input.GetKey(KeyCode.Q) ? 1f : 0f;
            if (instance.rightHandTakenOver) rightExtend = Input.GetKey(KeyCode.E) ? 1f : 0f;
        }

        private void UpdateMapInteraction()
        {
            if (mapFollowTarget != null && !Human.all.Contains(mapFollowTarget)) mapFollowTarget = null;
            if (mapFollowTarget != null && !dragging && !fitPending)
                worldCenter = Vector3.Lerp(worldCenter, mapFollowTarget.transform.position,
                    MapViewMath.FollowBlend(Time.unscaledDeltaTime));
            if (contextTarget != null && !Human.all.Contains(contextTarget)) contextOpen = false;
        }

        private void StartMapFollow(Human target)
        {
            if (target == null) return;
            mapFollowTarget = target;
            fitPending = false;
            nextRender = 0f;
        }

        private void CapturePlayerMarkers()
        {
            playerMarkers.Clear();
            foreach (Human human in Human.all)
            {
                if (human == null || human.player == null || !human.gameObject.activeInHierarchy) continue;
                Vector3 viewport = mapCamera.WorldToViewportPoint(human.transform.position);
                if (viewport.z <= 0f) continue;
                Rect bodyViewport = new Rect();
                bool hasBody = CapturePlayerBody(human, ref bodyViewport);
                bool rootVisible = viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
                if (rootVisible || hasBody)
                    playerMarkers.Add(new PlayerMarker { human = human, viewport = viewport, bodyViewport = bodyViewport, hasBodyBounds = hasBody });
            }
        }

        private bool CapturePlayerBody(Human human, ref Rect viewportRect)
        {
            Bounds bounds = new Bounds();
            bool found = false;
            foreach (Collider collider in human.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger || collider.GetComponentInParent<Human>() != human) continue;
                if (!found) { bounds = collider.bounds; found = true; }
                else bounds.Encapsulate(collider.bounds);
            }
            foreach (SkinnedMeshRenderer renderer in human.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled || renderer.GetComponentInParent<Human>() != human) continue;
                if (!found) { bounds = renderer.bounds; found = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            if (!found) return false;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            float left = float.PositiveInfinity, right = float.NegativeInfinity;
            float bottom = float.PositiveInfinity, top = float.NegativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                Vector3 point = mapCamera.WorldToViewportPoint(new Vector3(
                    (i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z));
                if (point.z <= 0f) continue;
                left = Mathf.Min(left, point.x);
                right = Mathf.Max(right, point.x);
                bottom = Mathf.Min(bottom, point.y);
                top = Mathf.Max(top, point.y);
            }
            if (left > 1f || right < 0f || bottom > 1f || top < 0f) return false;
            viewportRect = Rect.MinMaxRect(Mathf.Clamp01(left), Mathf.Clamp01(bottom), Mathf.Clamp01(right), Mathf.Clamp01(top));
            return true;
        }

        // 绘制、悬停和右键共用同一套标签/身体范围，缩放后也与当前地图图像对齐。
        private void GetPlayerHitRects(ref PlayerMarker marker, ref Rect image, ref Rect nameRect, ref Rect bodyRect)
        {
            float x = image.x + Mathf.Clamp01(marker.viewport.x) * image.width;
            float y = image.y + (1f - Mathf.Clamp01(marker.viewport.y)) * image.height;
            float nameWidth = Mathf.Min(260f, labelStyle.CalcSize(new GUIContent(ColorfulSpeek.colorshows(MapPlayerName(marker.human)))).x + 8f);
            nameRect = new Rect(Mathf.Clamp(x + 10f, image.x, image.xMax - nameWidth), Mathf.Clamp(y - 15f, image.y, image.yMax - 28f), nameWidth, 28f);
            if (!showPosition && marker.human == GetLocalHuman()) nameRect = new Rect();
            bodyRect = marker.hasBodyBounds ? new Rect(image.x + marker.bodyViewport.x * image.width,
                image.y + (1f - marker.bodyViewport.yMax) * image.height,
                marker.bodyViewport.width * image.width, marker.bodyViewport.height * image.height) : new Rect();
        }

        private static bool PlayerMarkerHit(ref PlayerMarker marker, ref Rect image, ref Rect nameRect, ref Rect bodyRect)
        {
            float x = image.x + Mathf.Clamp01(marker.viewport.x) * image.width;
            float y = image.y + (1f - Mathf.Clamp01(marker.viewport.y)) * image.height;
            Vector2 mouse = Event.current.mousePosition;
            return MapViewMath.MarkerHit(x, y, mouse.x, mouse.y, 32f)
                || MapViewMath.RectHit(nameRect.x, nameRect.y, nameRect.width, nameRect.height, mouse.x, mouse.y, 4f)
                || (marker.hasBodyBounds && MapViewMath.RectHit(bodyRect.x, bodyRect.y, bodyRect.width, bodyRect.height, mouse.x, mouse.y, 6f));
        }

        private static string MapPlayerName(Human human)
        {
            if (human == null) return "已离线";
            string name = human == GetLocalHuman() ? "自己" : (human.player != null && human.player.host != null ? human.player.host.name : human.name);
            return UI.GetHumanListIndex(human, true) + ". " + name;
        }

        private void DrawPlayerMarkers(ref Rect image)
        {
            Color previous = GUI.color;
            Human local = GetLocalHuman();
            for (int i = 0; i < playerMarkers.Count; i++)
            {
                PlayerMarker marker = playerMarkers[i];
                if (marker.human == null || (!showPosition && marker.human == local)) continue;
                float x = image.x + Mathf.Clamp01(marker.viewport.x) * image.width;
                float y = image.y + (1f - Mathf.Clamp01(marker.viewport.y)) * image.height;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(x - 7f, y - 7f, 14f, 14f), Texture2D.whiteTexture);
                GUI.color = marker.human == local ? Color.cyan : Color.yellow;
                GUI.DrawTexture(new Rect(x - 5f, y - 5f, 10f, 10f), Texture2D.whiteTexture);
                Rect nameRect = new Rect(), bodyRect = new Rect();
                GetPlayerHitRects(ref marker, ref image, ref nameRect, ref bodyRect);
                bool hover = PlayerMarkerHit(ref marker, ref image, ref nameRect, ref bodyRect);
                string name = MapPlayerName(marker.human);
                GUI.color = new Color(0f, 0f, 0f, hover ? 0.85f : 0.55f);
                RoundedUI.Panel(ref nameRect);
                GUI.color = previous;
                UI.LabelAt(ref nameRect, name, labelStyle);
            }
            GUI.color = previous;
            if (!string.IsNullOrEmpty(mapNotice) && Time.unscaledTime < noticeUntil)
            {
                Rect notice = new Rect(image.x + 8f, image.y + 8f, image.width - 16f, 32f);
                UI.LabelAt(ref notice, mapNotice, labelStyle);
            }
        }

        private void OpenPlayerContext(ref Rect image)
        {
            contextPoint = null;
            groundContext = false;
            contextTarget = null;
            playerSubMenu = UiState.Null;
            playerSubMenuLayout = UiState.Null;
            contextScroll = Vector2.zero;
            Vector2 mouse = Event.current.mousePosition;
            float nearest = float.MaxValue;
            for (int i = 0; i < playerMarkers.Count; i++)
            {
                PlayerMarker marker = playerMarkers[i];
                if (marker.human == null) continue;
                Rect nameRect = new Rect(), bodyRect = new Rect();
                GetPlayerHitRects(ref marker, ref image, ref nameRect, ref bodyRect);
                if (!PlayerMarkerHit(ref marker, ref image, ref nameRect, ref bodyRect)) continue;
                float x = image.x + Mathf.Clamp01(marker.viewport.x) * image.width;
                float y = image.y + (1f - Mathf.Clamp01(marker.viewport.y)) * image.height;
                float distance = MapViewMath.MarkerDistanceSquared(x, y, mouse.x, mouse.y);
                // 同距离保留列表中先命中的人，重叠时也直接确定一个目标。
                if (distance < nearest) { nearest = distance; contextTarget = marker.human; }
            }
            contextOpen = contextTarget != null;
            if (!contextOpen) return;
            contextRect = new Rect(mouse.x, mouse.y, 0f, 0f);
            SizePlayerContext();
            dragging = false;
            GUI.FocusControl(null);
            if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
        }

        internal static bool TryOpenPlayerSubMenu(UiState state)
        {
            if (!IsPlayerContextOpen) return false;
            instance.playerSubMenu = state;
            GUI.FocusControl(null);
            return true;
        }

        internal static bool TryCompletePlayerSubMenu(UiState state)
        {
            if (!IsPlayerContextOpen || instance.playerSubMenu != state) return false;
            instance.playerSubMenu = UiState.Null;
            instance.nextRender = 0f;
            return true;
        }

        private bool MapContextContains(Vector2 mouse)
        {
            if (contextOpen && playerSubMenuLayout != UiState.Null && playerSubMenuRect.Overlaps(contextRect))
                return playerSubMenuRect.Contains(mouse);
            return contextOpen && (contextRect.Contains(mouse)
                || (playerSubMenuLayout != UiState.Null && playerSubMenuRect.Contains(mouse)));
        }

        private void SizePlayerContext()
        {
            UI_Main.RefreshSharedLayout();
            contextRect.width = Mathf.Min(UI_WanJia.ControlAreaWidth + UI_Windows.biankuangsize * 2, UI.GuiScreenWidth - 16f);
            contextRect.height = Mathf.Min(UI_Main.wanjiaUI_gao, UI.GuiScreenHeight - 80f);
            contextRect.x = Mathf.Clamp(contextRect.x, 8f, UI.GuiScreenWidth - contextRect.width - 8f);
            contextRect.y = Mathf.Clamp(contextRect.y, 52f, UI.GuiScreenHeight - contextRect.height - 16f);
        }

        private bool PositionPlayerSubMenu()
        {
            float width, height;
            switch (playerSubMenuLayout)
            {
                case UiState.ChuanSong: width = UI_Main.chuansongUI_kuan; height = UI_Main.chuansongUI_gao; break;
                case UiState.XuanFu: width = UI_Main.xuanfuUI_kuan; height = UI_Main.xuanfuUI_gao; break;
                case UiState.ShadowFollow: width = UI_Main.shadowFollowUI_kuan; height = UI_Main.shadowFollowUI_gao; break;
                case UiState.QianShou: width = UI_Main.qianshouUI_kuan; height = UI_Main.qianshouUI_gao; break;
                case UiState.QinQin: width = UI_Main.qinqinUI_kuan; height = UI_Main.qinqinUI_gao; break;
                case UiState.Bei: width = UI_Main.beiUI_kuan; height = UI_Main.beiUI_gao; break;
                default: throw new ArgumentOutOfRangeException(nameof(playerSubMenuLayout));
            }
            width = Mathf.Min(width, UI.GuiScreenWidth - 16f);
            height = Mathf.Min(height, UI.GuiScreenHeight - 80f);
            bool beside = MapViewMath.TryPlaceSubMenu(contextRect.x, contextRect.width, width, UI.GuiScreenWidth, out float x);
            playerSubMenuRect = new Rect(Mathf.Clamp(x, 8f, UI.GuiScreenWidth - width - 8f),
                Mathf.Clamp(contextRect.y, 52f, UI.GuiScreenHeight - height - 16f), width, height);
            return beside;
        }

        private void DrawMapContextMenu()
        {
            if (!contextOpen) return;
            if (contextPoint != null || groundContext) { DrawPointContextMenu(); return; }
            if (contextTarget == null || !Human.all.Contains(contextTarget)) { contextOpen = false; return; }
            // 按钮点击只更新请求状态；新增/切换 GUILayout 区域等到下一次 Layout。
            if (Event.current.type == EventType.Layout)
            {
                SizePlayerContext();
                playerSubMenuLayout = playerSubMenu;
            }
            UiState subMenu = playerSubMenuLayout;
            if (subMenu != UiState.Null && !PositionPlayerSubMenu())
            {
                DrawPlayerSubMenu(subMenu);
                return;
            }
            UI.CreatUiBox(contextRect, UI_Windows.WindowsTexture);
            float border = UI_Windows.biankuangsize;
            Rect header = new Rect(contextRect.x + border, contextRect.y, contextRect.width - border * 2, UI_Windows.biaotiUiheight);
            GUILayout.BeginArea(header);
            GUILayout.BeginHorizontal();
            UI.Label(MapPlayerName(contextTarget), UI.styleTitle(), GUILayout.MinWidth(0f), GUILayout.ExpandWidth(true));
            if (UI.Button(mapFollowTarget == contextTarget ? "停止跟随" : "地图跟随", buttonStyle, GUILayout.Width(92f)))
            {
                if (mapFollowTarget == contextTarget) mapFollowTarget = null;
                else StartMapFollow(contextTarget);
            }
            if (UI.Button("━", buttonStyle, GUILayout.Width(25f))) { contextOpen = false; playerSubMenu = UiState.Null; GUI.FocusControl(null); }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            Rect body = new Rect(contextRect.x + border, header.yMax, contextRect.width - border * 2,
                contextRect.height - UI_Windows.biaotiUiheight - border);
            UI.CreatUiBox(body, UI_Windows.gongnengquTexture2);
            GUILayout.BeginArea(body);
            contextScroll = GUILayout.BeginScrollView(contextScroll, GUILayout.ExpandWidth(true));
            UI_WanJia.DrawContextControls(contextTarget);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (contextOpen && subMenu != UiState.Null)
            {
                PositionPlayerSubMenu();
                DrawPlayerSubMenu(subMenu);
            }
        }

        private string PlayerSubMenuTitle(UiState state)
        {
            switch (state)
            {
                case UiState.ChuanSong: return "传送至";
                case UiState.XuanFu: return "悬浮于";
                case UiState.ShadowFollow: return "影子跟随";
                case UiState.QianShou: return "牵手";
                case UiState.QinQin: return "亲亲";
                case UiState.Bei: return "被..背";
                default: throw new ArgumentOutOfRangeException(nameof(state));
            }
        }

        private void DrawPlayerSubMenu(UiState state)
        {
            UI.CreatUiBox(playerSubMenuRect, UI_Windows.WindowsTexture);
            float border = UI_Windows.biankuangsize;
            Rect header = new Rect(playerSubMenuRect.x + border, playerSubMenuRect.y,
                playerSubMenuRect.width - border * 2, UI_Windows.biaotiUiheight);
            GUILayout.BeginArea(header);
            GUILayout.BeginHorizontal();
            UI.Label(PlayerSubMenuTitle(state), UI.styleTitle(), GUILayout.ExpandWidth(true));
            bool back = UI.Button("返回", buttonStyle, GUILayout.Width(54f));
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            Rect body = new Rect(playerSubMenuRect.x + border, header.yMax, playerSubMenuRect.width - border * 2,
                Mathf.Max(1f, playerSubMenuRect.yMax - header.yMax - border));
            GUILayout.BeginArea(body);
            switch (state)
            {
                case UiState.ChuanSong: UI_ChuanSong.CreatUI(body.width, body.height); break;
                case UiState.XuanFu: UI_XuanFu.CreatUI(body.width, body.height); break;
                case UiState.ShadowFollow: UI_ShadowFollow.CreatUI(body.width, body.height); break;
                case UiState.QianShou: UI_QianShou.CreatUI(body.width, body.height); break;
                case UiState.QinQin: UI_QinQin.CreatUI(body.width, body.height); break;
                case UiState.Bei: UI_Bei.CreatUI(body.width, body.height); break;
            }
            GUILayout.EndArea();
            if (back) { playerSubMenu = UiState.Null; GUI.FocusControl(null); }
        }
    }

    internal enum WorldMapAction { Teleport, Head, Carry, Follow, StopFollow, StopHead, StopCarry }

    // YxMod 和已握手的兼容房主沿用功能协议；其他房主通过普通聊天接收 ntp / tp 命令。
    internal static class WorldMapActions
    {
        public static bool UseChatCommands => NetGame.isClient && !NetGame.isServer && !NetGame.isLocal && !YxMod.YxModServer && !ModNetwork.HumanHostControls;

        public static bool CanRequest(out string reason)
        {
            if (NetGame.isServer || NetGame.isLocal) { reason = ""; return true; }
            if (ModNetwork.HumanHostControls) { reason = ""; return true; }
            if (UseChatCommands) { reason = ""; return true; }
            if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || (Chat.IsLocalDeveloper() && !UI_SheZhi.developerNormalPlayerUi)))
            {
                reason = "";
                return true;
            }
            reason = "互动需要房主开启 YxMod 客机权限；地图软跟随不受影响。";
            return false;
        }

        public static string CommandName(WorldMapAction action)
        {
            switch (action)
            {
                case WorldMapAction.Teleport: return "csz";
                case WorldMapAction.Head: return "xfy";
                case WorldMapAction.Carry: return "beiren";
                case WorldMapAction.Follow: return "syf";
                case WorldMapAction.StopFollow: return "qsyf";
                case WorldMapAction.StopHead: return "qxxf";
                case WorldMapAction.StopCarry: return "qxbeiren";
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        public static bool NeedsTarget(WorldMapAction action)
        {
            return action == WorldMapAction.Teleport || action == WorldMapAction.Head || action == WorldMapAction.Carry || action == WorldMapAction.Follow;
        }

        public static string BuildPayload(WorldMapAction action, string source, string target)
        {
            if (string.IsNullOrEmpty(source)) throw new ArgumentException("缺少来源玩家");
            if (!NeedsTarget(action)) return source;
            if (string.IsNullOrEmpty(target) || source == target) throw new ArgumentException("请选择另一名玩家");
            return source + "|" + target + (action == WorldMapAction.Follow ? "|2" : "");
        }

        public static string BuildChatCommand(WorldMapAction action, int source, int target)
        {
            string command;
            switch (action)
            {
                case WorldMapAction.Teleport: command = "tp"; break;
                case WorldMapAction.Head: command = "ntp"; break;
                default: throw new ArgumentException("此互动没有兼容的聊天命令");
            }
            if (source <= 0 || target <= 0 || source == target) throw new ArgumentException("请选择有效的不同玩家");
            return command + " " + source + " " + target;
        }

        public static bool TryExecute(WorldMapAction action, Human source, Human target, out string result)
        {
            if (!CanRequest(out result)) return false;
            if (source == null || !Human.all.Contains(source) || (NeedsTarget(action) && (target == null || target == source || !Human.all.Contains(target))))
            {
                result = "玩家已离开或目标无效，请重新选择。";
                return false;
            }
            if (UseChatCommands)
            {
                if (action != WorldMapAction.Teleport && action != WorldMapAction.Head)
                {
                    result = "此互动没有兼容的聊天命令。";
                    return false;
                }
                int sourceIndex = UI.GetHumanListIndex(source, true);
                int targetIndex = UI.GetHumanListIndex(target, true);
                if (sourceIndex <= 0 || targetIndex <= 0)
                {
                    result = "玩家序号无效，请重新选择。";
                    return false;
                }
                string command = BuildChatCommand(action, sourceIndex, targetIndex);
                Chat.Send(command, false);
                result = "已发送聊天命令：" + command + "，由房主处理。";
                return true;
            }
            if (NetGame.isClient)
            {
                string payload = BuildPayload(action, Chat.GetHumanTargetToken(source), target != null ? Chat.GetHumanTargetToken(target) : null);
                Chat.SendYxModMsgClient(Chat.YxModMsgStr(CommandName(action)), payload);
                result = "已发送互动请求，由房主校验权限。";
                return true;
            }
            switch (action)
            {
                case WorldMapAction.Teleport:
                    if (!UI_GongNeng.chuansongxitong_KaiGuan) { UI_GongNeng.chuansongxitong_KaiGuan = true; UI_GongNeng.ChuanSongXiTong(); }
                    YxMod.ChuanSong(source, target);
                    break;
                case WorldMapAction.Head:
                case WorldMapAction.Carry:
                    if (!UI_GongNeng.guajianxitong_KaiGuan) { UI_GongNeng.guajianxitong_KaiGuan = true; UI_GongNeng.GuaJianXiTong(); }
                    if (action == WorldMapAction.Head) YxMod.SetGuaJian(target, source);
                    else c_BeiRen.BeiRen(source, target);
                    break;
                case WorldMapAction.Follow: ShadowFollowManager.StartFollow(source, target, 2f); break;
                case WorldMapAction.StopFollow: ShadowFollowManager.StopFollow(source); break;
                case WorldMapAction.StopHead: YxMod.QuXiaoGuaJian(source); break;
                case WorldMapAction.StopCarry:
                    if (source.GetExt().bei_human != null) c_BeiRen.QuXiaoBeiRen(source);
                    break;
            }
            result = "已执行玩家互动。";
            return true;
        }
    }
}
