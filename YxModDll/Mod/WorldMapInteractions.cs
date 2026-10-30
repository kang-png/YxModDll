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
        private readonly List<Human> contextCandidates = new List<Human>();
        private Human mapFollowTarget;
        private Human contextTarget;
        private bool contextOpen;
        private Rect contextRect;
        private Vector2 contextScroll;
        private WorldMapAction? pendingAction;
        private bool pendingReverse;
        private bool leftHandTakenOver;
        private bool rightHandTakenOver;
        private string mapNotice;
        private float noticeUntil;

        public static bool MapInputActive => IsWorldMapOpen && instance != null && !pointTextFocused && !NetChat.typing && !Shell.visible
            && MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.Inactive;

        private void ResetMapInteraction()
        {
            ResetPointInteraction();
            contextOpen = false;
            contextTarget = null;
            pendingAction = null;
            contextCandidates.Clear();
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
            if (IsWorldMapOpen && pointTextFocused)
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
            contextCandidates.Clear();
            pendingAction = null;
            contextScroll = Vector2.zero;
            for (int i = 0; i < playerMarkers.Count; i++)
            {
                PlayerMarker marker = playerMarkers[i];
                if (marker.human == null) continue;
                Rect nameRect = new Rect(), bodyRect = new Rect();
                GetPlayerHitRects(ref marker, ref image, ref nameRect, ref bodyRect);
                if (PlayerMarkerHit(ref marker, ref image, ref nameRect, ref bodyRect))
                    contextCandidates.Add(marker.human);
            }
            if (contextCandidates.Count == 0)
            {
                contextOpen = false;
                contextTarget = null;
                return;
            }
            contextTarget = contextCandidates.Count == 1 ? contextCandidates[0] : null;
            float height = Mathf.Min(WorldMapActions.UseChatCommands ? 400f : 580f, UI.GuiScreenHeight - 80f);
            contextRect = new Rect(Mathf.Clamp(Event.current.mousePosition.x, 8f, UI.GuiScreenWidth - 328f),
                Mathf.Clamp(Event.current.mousePosition.y, 52f, UI.GuiScreenHeight - height - 16f), 320f, height);
            contextOpen = true;
            dragging = false;
            if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
        }

        private void DrawMapContextMenu()
        {
            if (!contextOpen) return;
            if (contextPoint != null || groundContext) { DrawPointContextMenu(); return; }
            Human local = GetLocalHuman();
            if (local == null) { contextOpen = false; return; }
            Color previous = GUI.color;
            GUI.color = new Color(0.09f, 0.1f, 0.12f, 0.97f);
            RoundedUI.Panel(ref contextRect);
            GUI.color = previous;
            GUILayout.BeginArea(contextRect);
            contextScroll = GUILayout.BeginScrollView(contextScroll);
            UI.Label(contextTarget != null ? MapPlayerName(contextTarget) : "重叠玩家：请选择");
            if (UI.Button("关闭菜单", buttonStyle)) contextOpen = false;
            if (pendingAction.HasValue)
            {
                UI.Label("选择另一名玩家");
                if (UI.Button("返回", buttonStyle)) pendingAction = null;
                else
                {
                    foreach (Human other in Human.all)
                    {
                        if (other == null || other == local || other.player == null) continue;
                        if (UI.Button(MapPlayerName(other), buttonStyle))
                        {
                            ExecuteMapAction(pendingAction.Value, pendingReverse ? other : local, pendingReverse ? local : other);
                            break;
                        }
                    }
                }
            }
            else if (contextTarget == null)
            {
                foreach (Human candidate in contextCandidates)
                {
                    if (candidate != null && UI.Button(MapPlayerName(candidate), buttonStyle)) contextTarget = candidate;
                }
            }
            else
            {
                if (UI.Button("地图软跟随此人", buttonStyle)) { StartMapFollow(contextTarget); contextOpen = false; }
                if (mapFollowTarget != null && UI.Button("停止地图软跟随", buttonStyle)) { mapFollowTarget = null; contextOpen = false; }
                string reason;
                bool allowed = WorldMapActions.CanRequest(out reason);
                if (!allowed) UI.Label(reason);
                bool previousEnabled = GUI.enabled;
                GUI.enabled = previousEnabled && allowed;
                if (contextTarget == local)
                {
                    ChoosePlayerButton("传送到玩家…", WorldMapAction.Teleport, false);
                    if (!WorldMapActions.UseChatCommands)
                        ChoosePlayerButton("人物跟随玩家…", WorldMapAction.Follow, false);
                    ChoosePlayerButton("挂到玩家头上…", WorldMapAction.Head, false);
                    if (!WorldMapActions.UseChatCommands)
                    {
                        ChoosePlayerButton("上玩家的背…", WorldMapAction.Carry, false);
                        ChoosePlayerButton("我来背其他玩家…", WorldMapAction.Carry, true);
                    }
                    ChoosePlayerButton("让玩家挂我头上…", WorldMapAction.Head, true);
                    if (!WorldMapActions.UseChatCommands)
                        ChoosePlayerButton("让玩家跟随我…", WorldMapAction.Follow, true);
                    ChoosePlayerButton("把玩家传送过来…", WorldMapAction.Teleport, true);
                }
                else
                {
                    MapActionButton("我传送到他身边", WorldMapAction.Teleport, local, contextTarget);
                    if (!WorldMapActions.UseChatCommands)
                        MapActionButton("人物跟随他", WorldMapAction.Follow, local, contextTarget);
                    MapActionButton("挂到他头上", WorldMapAction.Head, local, contextTarget);
                    if (!WorldMapActions.UseChatCommands)
                    {
                        MapActionButton("上他的背", WorldMapAction.Carry, local, contextTarget);
                        MapActionButton("我来背他", WorldMapAction.Carry, contextTarget, local);
                    }
                    MapActionButton("让他挂我头上", WorldMapAction.Head, contextTarget, local);
                    if (!WorldMapActions.UseChatCommands)
                        MapActionButton("让他跟随我", WorldMapAction.Follow, contextTarget, local);
                    MapActionButton("把他传送过来", WorldMapAction.Teleport, contextTarget, local);
                    if (!WorldMapActions.UseChatCommands)
                    {
                        MapActionButton("让他从背上下来", WorldMapAction.StopCarry, contextTarget, null);
                        MapActionButton("取消他的挂头", WorldMapAction.StopHead, contextTarget, null);
                        MapActionButton("取消他的人物跟随", WorldMapAction.StopFollow, contextTarget, null);
                    }
                }
                if (!WorldMapActions.UseChatCommands)
                {
                    MapActionButton("取消我的人物跟随", WorldMapAction.StopFollow, local, null);
                    MapActionButton("取消我的挂头", WorldMapAction.StopHead, local, null);
                    MapActionButton("从别人背上下来", WorldMapAction.StopCarry, local, null);
                }
                else UI.Label("发送 ntp / tp 聊天命令，需房主支持。");
                GUI.enabled = previousEnabled;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void ChoosePlayerButton(string text, WorldMapAction action, bool reverse)
        {
            if (!UI.Button(text, buttonStyle)) return;
            pendingAction = action;
            pendingReverse = reverse;
            contextScroll = Vector2.zero;
        }

        private void MapActionButton(string text, WorldMapAction action, Human source, Human target)
        {
            if (UI.Button(text, buttonStyle)) ExecuteMapAction(action, source, target);
        }

        private void ExecuteMapAction(WorldMapAction action, Human source, Human target)
        {
            string result;
            bool success = WorldMapActions.TryExecute(action, source, target, out result);
            mapNotice = result;
            noticeUntil = Time.unscaledTime + 5f;
            if (success) contextOpen = false;
            nextRender = 0f;
        }
    }

    internal enum WorldMapAction { Teleport, Head, Carry, Follow, StopFollow, StopHead, StopCarry }

    // YxMod 房主沿用玩家菜单协议；其他房主通过普通聊天接收 ntp / tp 命令。
    internal static class WorldMapActions
    {
        public static bool UseChatCommands => NetGame.isClient && !NetGame.isServer && !NetGame.isLocal && !YxMod.YxModServer;

        public static bool CanRequest(out string reason)
        {
            if (NetGame.isServer || NetGame.isLocal) { reason = ""; return true; }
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
                Chat.SendPlainChatMessage(command);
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
