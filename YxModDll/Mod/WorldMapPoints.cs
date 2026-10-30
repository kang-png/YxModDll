using System;
using System.Collections.Generic;
using System.Globalization;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    public partial class MiniMap
    {
        private const float PointPanelWidth = 280f;
        private bool pointPanelOpen;
        private static bool pointTextFocused;
        internal static bool IsPointTextEditing => IsWorldMapOpen && pointTextFocused;
        private readonly List<MapPoint> mapPoints = new List<MapPoint>();
        private MapPoint contextPoint;
        private bool groundContext, hasGround;
        private Vector3 groundPosition;
        private Vector2 pointScroll;
        private string pointName = "";
        private string renamePointName = "";
        private string coordinateX = "", coordinateY = "", coordinateZ = "";
        private GUIStyle pointTextStyle;
        private GUIStyle pointNoticeStyle;

        private void ResetPointInteraction()
        {
            pointPanelOpen = false;
            contextPoint = null; groundContext = hasGround = pointTextFocused = false;
            mapPoints.Clear();
        }

        private Rect PointPanelRect() => new Rect(UI.GuiScreenWidth - PointPanelWidth - 12f, 56f, PointPanelWidth, Mathf.Max(32f, UI.GuiScreenHeight - 152f));

        private void CapturePointMarkers()
        {
            mapPoints.Clear();
            mapPoints.AddRange(SessionMapPoints.GetOriginals());
            mapPoints.AddRange(SessionMapPoints.Points);
        }

        private static string PointLabel(MapPoint point)
        {
            string prefix = point.kind == MapPointKind.Warp ? "◆ " : point.kind == MapPointKind.Checkpoint ? "◇ " : "□ ";
            return (SessionMapPoints.IsActive(point) ? "★ " : prefix) + point.name;
        }

        private static Color PointColor(MapPoint point)
        {
            return SessionMapPoints.IsActive(point) ? Color.green : point.kind == MapPointKind.Warp
                ? new Color(1f, 0.55f, 0.9f) : point.kind == MapPointKind.Checkpoint ? new Color(1f, 0.7f, 0.2f) : new Color(0.5f, 0.8f, 1f);
        }

        private bool PointRects(MapPoint point, ref Rect image, ref Rect dot, ref Rect label)
        {
            if (mapCamera == null) return false;
            Vector3 viewport = mapCamera.WorldToViewportPoint(point.position);
            if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) return false;
            float x = image.x + viewport.x * image.width, y = image.y + (1f - viewport.y) * image.height;
            dot = new Rect(x - 7f, y - 7f, 14f, 14f);
            float textWidth = Mathf.Min(image.width, 260f, labelStyle.CalcSize(new GUIContent(ColorfulSpeek.colorshows(PointLabel(point)))).x + 8f);
            label = new Rect(Mathf.Clamp(x + 10f, image.x, image.xMax - textWidth), Mathf.Clamp(y + 8f, image.y, image.yMax - 28f), textWidth, 28f);
            return true;
        }

        private void DrawPointMarkers(ref Rect image)
        {
            Color previous = GUI.color;
            foreach (MapPoint point in mapPoints)
            {
                Rect dot = new Rect(), label = new Rect();
                if (!PointRects(point, ref image, ref dot, ref label)) continue;
                GUI.color = PointColor(point);
                GUI.DrawTexture(dot, Texture2D.whiteTexture);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                RoundedUI.Panel(ref label);
                GUI.color = previous;
                UI.LabelAt(ref label, PointLabel(point), labelStyle);
            }
            GUI.color = previous;
        }

        private bool OpenPointContextAt(ref Rect image)
        {
            MapPoint selected = null;
            float nearest = float.MaxValue;
            foreach (MapPoint point in mapPoints)
            {
                Rect dot = new Rect(), label = new Rect();
                if (!PointRects(point, ref image, ref dot, ref label)) continue;
                if (!dot.Contains(Event.current.mousePosition) && !label.Contains(Event.current.mousePosition)) continue;
                float distance = (dot.center - Event.current.mousePosition).sqrMagnitude;
                if (distance < nearest) { nearest = distance; selected = point; }
            }
            if (selected == null) return false;
            OpenPointContext(selected, Event.current.mousePosition);
            return true;
        }

        private void OpenPointContext(MapPoint point, Vector2 mouse)
        {
            contextPoint = point; groundContext = point == null; contextTarget = null;
            contextCandidates.Clear(); pendingAction = null; contextScroll = Vector2.zero;
            renamePointName = point != null && point.kind != MapPointKind.Original ? point.name : "";
            float height = Mathf.Min(510f, UI.GuiScreenHeight - 80f);
            contextRect = new Rect(Mathf.Clamp(mouse.x, 8f, UI.GuiScreenWidth - 328f),
                Mathf.Clamp(mouse.y, 52f, UI.GuiScreenHeight - height - 16f), 320f, height);
            contextOpen = true; dragging = false;
            GUI.FocusControl(null);
            if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
        }

        private void OpenGroundContext(ref Rect image)
        {
            hasGround = false;
            if (mapCamera != null)
            {
                Vector2 mouse = Event.current.mousePosition;
                Ray ray = mapCamera.ViewportPointToRay(new Vector3((mouse.x - image.x) / image.width, 1f - (mouse.y - image.y) / image.height, 0f));
                float closest = float.MaxValue;
                foreach (RaycastHit hit in Physics.RaycastAll(ray, mapCamera.farClipPlane, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.GetComponentInParent<Human>() != null || hit.normal.y < 0.25f || hit.distance >= closest) continue;
                    closest = hit.distance; groundPosition = hit.point + Vector3.up; hasGround = true;
                }
            }
            OpenPointContext(null, Event.current.mousePosition);
        }

        private string PointText(string control, string value)
        {
            if (pointTextStyle == null) pointTextStyle = new GUIStyle(UI.SetTxtStyle());
            GUI.SetNextControlName("MapPoint" + control);
            return GUILayout.TextField(value, pointTextStyle, GUILayout.MinWidth(0f));
        }

        private void PointNotice(string notice)
        {
            mapNotice = notice; noticeUntil = Time.unscaledTime + 6f; nextRender = 0f;
        }

        private void PointCommand(string command)
        {
            Chat.RequestMapPointCommand(command, out string result);
            PointNotice(result);
        }

        private void DrawPointNotice(float width)
        {
            if (pointNoticeStyle == null) pointNoticeStyle = new GUIStyle(labelStyle) { wordWrap = true };
            GUILayout.Label(ColorfulSpeek.colorshows(Time.unscaledTime < noticeUntil ? mapNotice ?? "" : ""), pointNoticeStyle,
                GUILayout.Height(48f), GUILayout.MaxWidth(width));
        }

        // 与 Rect 一样，Vector3 也不能按值跨越 Reactor / Unity Mono 的隐藏实例调用。
        private void CreatePoint(MapPointKind kind, ref Vector3 position)
        {
            Human local = GetLocalHuman();
            bool created = SessionMapPoints.Add(kind, pointName, ref position, local != null ? local.controls.cameraYawAngle : 0f, out string result);
            if (created) pointName = "";
            else Debug.LogWarning("[YxMod] 公共点创建失败：" + result);
            PointNotice(result);
        }

        private void CreatePointAtPlayer(MapPointKind kind)
        {
            Human local = GetLocalHuman();
            if (local == null) { PointNotice("当前没有可操作的玩家。"); return; }
            Vector3 position = local.transform.position;
            CreatePoint(kind, ref position);
        }

        private void LocatePoint(MapPoint point)
        {
            worldCenter = point.position; mapFollowTarget = null;
            fitPending = playerViewPending = false; nextRender = 0f;
        }

        private void DrawPointPanel()
        {
            if (!pointPanelOpen) return;
            Rect panel = PointPanelRect();
            Vector2 mouse = Event.current.mousePosition;
            Color previous = GUI.color;
            GUI.color = new Color(0.08f, 0.09f, 0.11f, 0.94f); RoundedUI.Panel(ref panel); GUI.color = previous;
            GUILayout.BeginArea(panel);
            pointScroll = GUILayout.BeginScrollView(pointScroll);
            UI.Label("本局路径点 · ★当前存档");
            if (NetGame.isClient && !SessionMapPoints.ServerSupported) UI.Label("公共点需要房主支持");
            if (UI.Button("刷新路径点", buttonStyle)) { SessionMapPoints.RequestSnapshot(); nextRender = 0f; }
            Human local = GetLocalHuman();
            if (local != null)
            {
                UI.Label("X Y Z：" + SessionMapPoints.Coordinates(local.transform.position));
                if (UI.Button("复制我的坐标", buttonStyle)) { GUIUtility.systemCopyBuffer = SessionMapPoints.Coordinates(local.transform.position); PointNotice("已复制坐标。"); }
                if (UI.Button("填入我的坐标", buttonStyle))
                {
                    Vector3 position = local.transform.position;
                    coordinateX = position.x.ToString("0.###", CultureInfo.InvariantCulture);
                    coordinateY = position.y.ToString("0.###", CultureInfo.InvariantCulture);
                    coordinateZ = position.z.ToString("0.###", CultureInfo.InvariantCulture);
                }
            }
            GUILayout.BeginHorizontal();
            coordinateX = PointText("X", coordinateX); coordinateY = PointText("Y", coordinateY); coordinateZ = PointText("Z", coordinateZ);
            GUILayout.EndHorizontal();
            if (UI.Button("按 X / Y / Z 传送", buttonStyle)) PointCommand("tppos " + coordinateX + " " + coordinateY + " " + coordinateZ);
            if (SessionMapPoints.CanManage && local != null)
            {
                UI.Label("名称（留空自动编号）");
                pointName = PointText("Name", pointName);
                if (UI.Button("在我这里创建 warp", buttonStyle)) CreatePointAtPlayer(MapPointKind.Warp);
                if (UI.Button("在我这里创建存档点", buttonStyle)) CreatePointAtPlayer(MapPointKind.Checkpoint);
            }
            DrawPointNotice(PointPanelWidth - 24f);
            UI.Label("点击定位 · 右键操作");
            foreach (MapPoint point in mapPoints)
            {
                if (UI.Button(PointLabel(point), buttonStyle)) LocatePoint(point);
                Rect row = GUILayoutUtility.GetLastRect();
                if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && row.Contains(Event.current.mousePosition))
                { OpenPointContext(point, mouse); Event.current.Use(); }
            }
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }

        private void DrawPointContextMenu()
        {
            if (contextPoint != null && contextPoint.kind != MapPointKind.Original && !SessionMapPoints.Points.Contains(contextPoint))
            { contextOpen = false; return; }
            Color previous = GUI.color;
            GUI.color = new Color(0.09f, 0.1f, 0.12f, 0.98f); RoundedUI.Panel(ref contextRect); GUI.color = previous;
            GUILayout.BeginArea(contextRect);
            contextScroll = GUILayout.BeginScrollView(contextScroll);
            UI.Label(contextPoint != null ? PointLabel(contextPoint) : hasGround ? "选中的地面" : "未选中地面");
            if (UI.Button("关闭菜单", buttonStyle)) contextOpen = false;
            DrawPointNotice(contextRect.width - 24f);
            if (contextPoint != null)
            {
                UI.Label(SessionMapPoints.Coordinates(contextPoint.position));
                if (UI.Button("复制坐标", buttonStyle)) { GUIUtility.systemCopyBuffer = SessionMapPoints.Coordinates(contextPoint.position); PointNotice("已复制坐标。"); }
                if (UI.Button("定位地图到这里", buttonStyle)) LocatePoint(contextPoint);
                if (UI.Button("传送到这里", buttonStyle)) PointCommand("pointgoto " + contextPoint.id);
                if (SessionMapPoints.CanManage)
                {
                    if (contextPoint.kind != MapPointKind.Warp && UI.Button("激活此存档", buttonStyle))
                    { SessionMapPoints.Activate(contextPoint, out string result); PointNotice(result); }
                    if (contextPoint.kind != MapPointKind.Original)
                    {
                        renamePointName = PointText("Rename", renamePointName);
                        if (UI.Button("改名", buttonStyle)) { SessionMapPoints.Rename(contextPoint, renamePointName, out string result); PointNotice(result); }
                        if (UI.Button("删除此点", buttonStyle)) { SessionMapPoints.Delete(contextPoint, out string result); PointNotice(result); contextOpen = false; }
                    }
                }
            }
            else
            {
                if (hasGround)
                {
                    UI.Label(SessionMapPoints.Coordinates(groundPosition));
                    if (UI.Button("复制落点坐标", buttonStyle)) GUIUtility.systemCopyBuffer = SessionMapPoints.Coordinates(groundPosition);
                    if (UI.Button("传送到选中地面", buttonStyle)) PointCommand("tppos " + SessionMapPoints.Coordinates(groundPosition));
                }
                if (SessionMapPoints.CanManage)
                {
                    UI.Label("名称（留空自动编号）");
                    pointName = PointText("CreateName", pointName);
                    if (hasGround)
                    {
                        if (UI.Button("在此创建 warp", buttonStyle)) CreatePoint(MapPointKind.Warp, ref groundPosition);
                        if (UI.Button("在此创建存档点", buttonStyle)) CreatePoint(MapPointKind.Checkpoint, ref groundPosition);
                    }
                    Human local = GetLocalHuman();
                    if (local != null)
                    {
                        if (UI.Button("在我这里创建 warp", buttonStyle)) CreatePointAtPlayer(MapPointKind.Warp);
                        if (UI.Button("在我这里创建存档点", buttonStyle)) CreatePointAtPlayer(MapPointKind.Checkpoint);
                    }
                }
            }
            GUILayout.EndScrollView(); GUILayout.EndArea();
        }
    }
}
