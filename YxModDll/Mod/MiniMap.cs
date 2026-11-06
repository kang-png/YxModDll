using System;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    public partial class MiniMap : MonoBehaviour
    {
        private const float DefaultWorldRange = 12f;
        public static bool SetMiniMap;
        public static MiniMap instance;
        public static bool IsWorldMapOpen { get; private set; }

        private static bool settingsExpanded;
        private static int mapSize = 300;
        private static int corner;
        private static int refreshRate = 10;
        private static float miniRange = 30f;
        private static float caveHeight = 3f;
        private static bool rotateWithPlayer;
        private static bool caveMode;
        private static bool showPosition = true;
        private static bool isometric = true;
        private static float worldYaw = 45f;
        private static float worldBackgroundOpacity;

        private Camera mapCamera;
        private RenderTexture mapTexture;
        private GameObject levelObject;
        private Bounds levelBounds;
        private bool hasBounds;
        private float nextRender;
        private Vector3 worldCenter;
        private float worldRange = DefaultWorldRange;
        private float worldAspect = 1f;
        private bool fitPending;
        private bool playerViewPending;
        private bool dragging;
        private int dragControl;
        private bool savePending;
        private Vector3 markerViewport;
        private bool hasMarker;
        private GUIStyle labelStyle;
        private GUIStyle buttonStyle;

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(this); return; }
            instance = this;
            LoadSettings();
            // 大地图快捷键独立于小地图开关。
            enabled = true;
        }

        private void OnDisable()
        {
            if (instance != this) return;
            CloseWorldMap();
            ReleaseCameraResources();
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            CloseWorldMap();
            ReleaseCameraResources();
            instance = null;
        }

        public static MiniMap EnsureInstance()
        {
            if (instance != null) return instance;
            GameObject host = YxMod.GetHostObject();
            return host == null ? null : host.AddComponent<MiniMap>();
        }

        public static void ApplyEnabledState(bool value)
        {
            SetMiniMap = value;
            MiniMap map = EnsureInstance();
            if (map == null) return;
            map.enabled = true;
            map.nextRender = 0f;
            if (!value && !IsWorldMapOpen) map.ReleaseCameraResources();
        }

        private static void LoadSettings()
        {
            mapSize = Mathf.Clamp(PlayerPrefs.GetInt("MiniMap.Size", 300), 180, 480);
            corner = Mathf.Clamp(PlayerPrefs.GetInt("MiniMap.Corner", 0), 0, 3);
            refreshRate = Mathf.Clamp(PlayerPrefs.GetInt("MiniMap.RefreshRate", 10), 5, 30);
            miniRange = MapViewMath.ClampZoom(PlayerPrefs.GetFloat("MiniMap.Range", 30f), 6f, 300f);
            caveHeight = MapViewMath.ClampZoom(PlayerPrefs.GetFloat("MiniMap.CaveHeight", 3f), 0.5f, 50f);
            rotateWithPlayer = PlayerPrefs.GetInt("MiniMap.Rotate", 0) != 0;
            caveMode = PlayerPrefs.GetInt("MiniMap.Cave", 0) != 0;
            showPosition = PlayerPrefs.GetInt("MiniMap.Position", 1) != 0;
            isometric = PlayerPrefs.GetInt("MiniMap.Isometric", 1) != 0;
            worldYaw = PlayerPrefs.GetFloat("MiniMap.WorldYaw", 45f);
            if (float.IsNaN(worldYaw) || float.IsInfinity(worldYaw)) worldYaw = 45f;
            worldYaw = Mathf.Repeat(worldYaw, 360f);
            worldBackgroundOpacity = MapViewMath.ClampZoom(PlayerPrefs.GetFloat("MiniMap.BackgroundOpacity", 0f), 0f, 1f);
        }

        private static void SaveSettings()
        {
            PlayerPrefs.SetInt("MiniMap.Size", mapSize);
            PlayerPrefs.SetInt("MiniMap.Corner", corner);
            PlayerPrefs.SetInt("MiniMap.RefreshRate", refreshRate);
            PlayerPrefs.SetFloat("MiniMap.Range", miniRange);
            PlayerPrefs.SetFloat("MiniMap.CaveHeight", caveHeight);
            PlayerPrefs.SetInt("MiniMap.Rotate", rotateWithPlayer ? 1 : 0);
            PlayerPrefs.SetInt("MiniMap.Cave", caveMode ? 1 : 0);
            PlayerPrefs.SetInt("MiniMap.Position", showPosition ? 1 : 0);
            PlayerPrefs.SetInt("MiniMap.Isometric", isometric ? 1 : 0);
            PlayerPrefs.SetFloat("MiniMap.WorldYaw", worldYaw);
            PlayerPrefs.SetFloat("MiniMap.BackgroundOpacity", worldBackgroundOpacity);
            PlayerPrefs.Save();
            if (instance != null) instance.nextRender = 0f;
        }

        public static void DrawSettingsUI()
        {
            UI.CreatAnNiu("打开大地图", false, ToggleWorldMap, "滚轮缩放、左键拖动、全图、定位、等距/俯视切换。默认 F10，可在快捷键设置中修改。");
            UI.CreatAnNiu_AnXia("地图设置 >>", ref settingsExpanded, false);
            if (!settingsExpanded) return;
            UI.CreatShuZhi("小地图窗口大小", ref mapSize, 180, 480, 30, SaveSettings, 300);
            UI.CreatShuZhi("小地图视野范围", ref miniRange, 6f, 300f, 5f, SaveSettings, 30f,
                "数值越大，看得越远；也可在小地图上用滚轮或 +/- 缩放。");
            UI.CreatShuZhi("地图位置", ref corner, 0, 3, 1, SaveSettings, 0, "0 左上，1 右上，2 左下，3 右下。");
            UI.CreatAnNiu_AnXia("小地图跟随视角旋转", ref rotateWithPlayer, false, SaveSettings);
            UI.CreatAnNiu_AnXia("地图显示自身位置", ref showPosition, false, SaveSettings);
            UI.CreatAnNiu_AnXia("地图洞穴模式", ref caveMode, false, SaveSettings);
            UI.CreatShuZhi("洞穴切片高度", ref caveHeight, 0.5f, 50f, 0.5f, SaveSettings, 3f,
                "从玩家上方此高度垂直向下看，忽略更高处的屋顶。低矮洞穴请调低；多层关卡按当前玩家高度切片。只影响地图。");
            UI.CreatShuZhi("地图每秒刷新", ref refreshRate, 5, 30, 5, SaveSettings, 10, "默认每秒刷新 10 次。较低数值可以减轻大型地图的渲染负担。");
            UI.CreatShuZhi("大地图背景不透明度", ref worldBackgroundOpacity, 0f, 1f, 0.1f, SaveSettings, 0f,
                "0 为透明，1 为不透明。关闭大地图后菜单和数值显示自动恢复。");
        }

        public static void ToggleWorldMap()
        {
            if (IsWorldMapOpen) { CloseWorldMap(); return; }
            MiniMap map = EnsureInstance();
            if (map == null || !map.HasLevel())
            {
                const string message = "大地图暂时无法打开：当前关卡尚未加载完成。";
                Debug.LogWarning("[YxMod] " + message);
                if (NetGame.instance != null && NetGame.instance.local != null)
                    Chat.TiShi(NetGame.instance.local, message, TiShiMsgId.Null);
                return;
            }
            IsWorldMapOpen = true;
            map.enabled = true;
            map.worldAspect = Mathf.Max(0.1f, (UI.GuiScreenWidth - 24f) / Mathf.Max(32f, UI.GuiScreenHeight - 152f));
            map.fitPending = false;
            map.nextRender = 0f;
            map.ResetMapInteraction();
            SessionMapPoints.RequestSnapshot();
            map.LocatePlayer();
        }

        public static void CloseWorldMap()
        {
            IsWorldMapOpen = false;
            if (instance == null) return;
            instance.dragging = false;
            instance.playerViewPending = false;
            instance.ResetMapInteraction();
            instance.nextRender = 0f;
            if (instance.dragControl != 0 && GUIUtility.hotControl == instance.dragControl) GUIUtility.hotControl = 0;
            if (!SetMiniMap) instance.ReleaseCameraResources();
        }

        private void Update()
        {
            SessionMapPoints.Tick();
            if (IsWorldMapOpen && (NetChat.typing || Shell.visible || (MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.PauseMenu)))
                CloseWorldMap();
            if (savePending && !Input.GetMouseButton(0))
            {
                savePending = false;
                SaveSettings();
            }
            if (!SetMiniMap && !IsWorldMapOpen)
            {
                // 不启用地图时只监听快捷键，不扫描场景。
                if (!NetChat.typing && !Shell.visible && HotKey.Is(HotKey.DaDiTu)) ToggleWorldMap();
                return;
            }
            if (!HasLevel())
            {
                CloseWorldMap();
                ReleaseCameraResources();
                return;
            }
            if (!NetChat.typing && !Shell.visible && HotKey.Is(HotKey.DaDiTu)) ToggleWorldMap();
            if (IsWorldMapOpen) UpdateMapInteraction();
        }

        private bool HasLevel()
        {
            // 工坊关卡根对象不一定叫 Level；使用游戏登记的关卡，同时识别切图。
            GameObject currentLevelObject = Game.currentLevel != null ? Game.currentLevel.gameObject : null;
            if (levelObject == currentLevelObject) return levelObject != null;
            levelObject = currentLevelObject;
            hasBounds = false;
            fitPending = false;
            playerViewPending = IsWorldMapOpen;
            nextRender = 0f;
            return levelObject != null;
        }

        private static Human GetLocalHuman()
        {
            if (Human.Localplayer != null) return Human.Localplayer;
            if (NetGame.instance == null || NetGame.instance.local == null || NetGame.instance.local.players.Count == 0) return null;
            return NetGame.instance.local.players[0].human;
        }

        private void RefreshBounds()
        {
            hasBounds = false;
            foreach (Renderer renderer in levelObject.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer
                    || renderer.GetComponentInParent<Human>() != null) continue;
                Bounds bounds = renderer.bounds;
                if (bounds.size.sqrMagnitude < 0.001f) continue;
                if (!hasBounds) { levelBounds = bounds; hasBounds = true; }
                else levelBounds.Encapsulate(bounds);
            }
            // Terrain 没有 Renderer；从碰撞体取范围，沿用现有程序集引用。
            foreach (Collider collider in levelObject.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.GetType().FullName != "UnityEngine.TerrainCollider") continue;
                Bounds bounds = collider.bounds;
                if (!hasBounds) { levelBounds = bounds; hasBounds = true; }
                else levelBounds.Encapsulate(bounds);
            }
            if (!hasBounds)
            {
                Human human = GetLocalHuman();
                levelBounds = new Bounds(human != null ? human.transform.position : levelObject.transform.position, Vector3.one * 100f);
                hasBounds = true;
            }
        }

        private void FitWorldMap()
        {
            playerViewPending = false;
            mapFollowTarget = null;
            RefreshBounds();
            worldCenter = levelBounds.center;
            Vector3 e = levelBounds.extents;
            worldRange = MapViewMath.FitRange(e.x, e.y, e.z, GetPitch(), worldYaw, worldAspect);
            fitPending = false;
            nextRender = 0f;
        }

        private static float GetPitch() { return caveMode || !isometric ? 90f : 35.26439f; }

        private void LocatePlayer()
        {
            Human human = GetLocalHuman();
            playerViewPending = human == null;
            if (human != null)
            {
                worldCenter = human.transform.position;
                worldRange = DefaultWorldRange;
                StartMapFollow(human);
            }
            nextRender = 0f;
        }

        private void EnsureCameraResources(int width, int height)
        {
            if (mapCamera == null)
            {
                GameObject host = new GameObject("YxModMapCamera");
                host.hideFlags = HideFlags.HideAndDontSave;
                host.transform.SetParent(transform, false);
                mapCamera = host.AddComponent<Camera>();
                mapCamera.enabled = false;
                mapCamera.orthographic = true;
                mapCamera.clearFlags = CameraClearFlags.SolidColor;
                mapCamera.backgroundColor = Color.clear;
                mapCamera.useOcclusionCulling = false;
                mapCamera.allowHDR = false;
                mapCamera.allowMSAA = false;
            }
            if (mapTexture != null && (mapTexture.width != width || mapTexture.height != height)) ReleaseTexture();
            if (mapTexture == null)
            {
                mapTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                mapTexture.name = "YxModMapTexture";
                mapTexture.hideFlags = HideFlags.HideAndDontSave;
                mapTexture.Create();
            }
            else if (!mapTexture.IsCreated()) mapTexture.Create();
            mapCamera.targetTexture = mapTexture;
        }

        private void ReleaseTexture()
        {
            if (mapCamera != null) mapCamera.targetTexture = null;
            if (mapTexture == null) return;
            mapTexture.Release();
            Destroy(mapTexture);
            mapTexture = null;
        }

        private void ReleaseCameraResources()
        {
            ReleaseTexture();
            if (mapCamera != null) Destroy(mapCamera.gameObject);
            mapCamera = null;
            hasMarker = false;
        }

        private void LateUpdate()
        {
            useGUILayout = IsWorldMapOpen && levelObject != null;
            if ((!SetMiniMap && !IsWorldMapOpen) || !HasLevel() || Time.unscaledTime < nextRender) return;
            Human human = GetLocalHuman();
            if (human == null) return;
            if (!hasBounds) RefreshBounds();
            if (IsWorldMapOpen && playerViewPending) LocatePlayer();
            if (IsWorldMapOpen && fitPending) FitWorldMap();
            int width = IsWorldMapOpen ? 1536 : (mapSize > 300 ? 512 : 256);
            int height = IsWorldMapOpen ? Mathf.Clamp(Mathf.RoundToInt(width / worldAspect), 256, 1536) : width;
            EnsureCameraResources(width, height);
            Camera source = Camera.main;
            if (source != null && source != mapCamera) mapCamera.cullingMask = source.cullingMask;
            mapCamera.aspect = IsWorldMapOpen ? worldAspect : 1f;
            mapCamera.orthographicSize = IsWorldMapOpen ? worldRange : miniRange;
            Vector3 center = IsWorldMapOpen ? worldCenter : human.transform.position;
            float yaw = IsWorldMapOpen ? worldYaw : (rotateWithPlayer ? human.controls.cameraYawAngle : 0f);
            Quaternion rotation = Quaternion.Euler(IsWorldMapOpen ? GetPitch() : 90f, yaw, 0f);
            float radius = Mathf.Max(100f, levelBounds.extents.magnitude);
            if (caveMode)
            {
                // 垂直俯视的近裁面就是水平切片，不修改场景材质或主摄像机。
                center.y = human.transform.position.y;
                mapCamera.transform.position = center + Vector3.up * caveHeight;
                mapCamera.farClipPlane = Mathf.Max(100f, center.y + caveHeight - levelBounds.min.y + 10f);
            }
            else
            {
                float distance = radius + Mathf.Abs(center.y - levelBounds.center.y) + 10f;
                mapCamera.transform.position = center - rotation * Vector3.forward * distance;
                mapCamera.farClipPlane = distance + radius * 2f + 10f;
            }
            mapCamera.transform.rotation = rotation;
            mapCamera.nearClipPlane = 0.03f;
            RenderTexture previousActive = RenderTexture.active;
            bool previousFog = RenderSettings.fog;
            try
            {
                // 远处全图相机不能沿用主视角的雾距离；只在本次同步渲染期间关闭雾。
                RenderSettings.fog = false;
                mapCamera.Render();
                markerViewport = mapCamera.WorldToViewportPoint(human.transform.position);
                hasMarker = true;
                if (IsWorldMapOpen) { CapturePlayerMarkers(); CapturePointMarkers(); }
            }
            finally
            {
                RenderSettings.fog = previousFog;
                RenderTexture.active = previousActive;
            }
            nextRender = Time.unscaledTime + 1f / refreshRate;
        }

        private void OnGUI()
        {
            if ((!SetMiniMap && !IsWorldMapOpen) || levelObject == null) return;
            int previousDepth = GUI.depth;
            Color previousColor = GUI.color;
            using (UI.BeginGuiScale())
            {
                try
                {
                    GUI.color = Color.white;
                    UI.EnsureStyles();
                    if (labelStyle == null)
                    {
                        labelStyle = UI.styleLabel();
                        buttonStyle = UI.styleButton();
                    }
                    if (IsWorldMapOpen)
                    {
                        GUI.depth = -100;
                        UI.currentTooltip = null;
                        DrawWorldMap();
                        UI.DrawTooltip();
                    }
                    else DrawMiniMap();
                }
                finally
                {
                    GUI.depth = previousDepth;
                    GUI.color = previousColor;
                }
            }
        }

        private void DrawMiniMap()
        {
            float size = Mathf.Min(mapSize, UI.GuiScreenWidth - 32f, UI.GuiScreenHeight - 100f);
            float x = corner % 2 == 0 ? 16f : UI.GuiScreenWidth - size - 16f;
            float y = corner < 2 ? 16f : UI.GuiScreenHeight - size - 84f;
            GUI.Box(new Rect(x, y, size, size + 68f), GUIContent.none);
            Rect title = new Rect(x + 8f, y + 3f, size - 16f, 28f);
            UI.LabelAt(ref title, caveMode ? "小地图 · 洞穴切片" : (rotateWithPlayer ? "小地图 · 跟随旋转" : "小地图 · 北向上"), labelStyle);
            Rect image = new Rect(x + 4f, y + 32f, size - 8f, size - 8f);
            DrawMapImage(ref image);
            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && Cursor.visible && !NetChat.typing && !Shell.visible;
            Rect zoomIn = new Rect(x + 4f, y + size + 28f, 36f, 32f);
            Rect zoomOut = new Rect(x + 44f, y + size + 28f, 36f, 32f);
            Rect open = new Rect(x + 84f, y + size + 28f, size - 88f, 32f);
            if (UI.ButtonAt(ref zoomIn, "+")) ZoomMiniMap(-1f);
            if (UI.ButtonAt(ref zoomOut, "−")) ZoomMiniMap(1f);
            if (UI.ButtonAt(ref open, "大地图")) ToggleWorldMap();
            GUI.enabled = previousEnabled;
            // 仅鼠标已显示且位于地图内时缩放，不截取游玩时的滚轮。
            Event current = Event.current;
            if (Cursor.visible && !NetChat.typing && !Shell.visible && image.Contains(current.mousePosition) && current.type == EventType.ScrollWheel)
            {
                ZoomMiniMap(current.delta.y);
                current.Use();
            }
        }

        private void ZoomMiniMap(float steps)
        {
            miniRange = MapViewMath.Zoom(miniRange, steps, 6f, 300f);
            savePending = true;
            nextRender = 0f;
        }

        private void DrawWorldMap()
        {
            float width = UI.GuiScreenWidth;
            float height = UI.GuiScreenHeight;
            Color previousColor = GUI.color;
            GUI.color = new Color(0.07f, 0.08f, 0.1f, worldBackgroundOpacity);
            GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
            GUI.color = previousColor;
            GUILayout.BeginArea(new Rect(12f, 8f, width - 24f, 42f));
            GUILayout.BeginHorizontal();
            UI.Label("大地图", GUILayout.Width(80f));
            if (UI.Button("+", buttonStyle, GUILayout.Width(40f))) ZoomWorldMap(-1f);
            if (UI.Button("−", buttonStyle, GUILayout.Width(40f))) ZoomWorldMap(1f);
            if (UI.Button("显示全图", buttonStyle)) { mapFollowTarget = null; playerViewPending = false; fitPending = true; }
            if (UI.Button("定位自己", buttonStyle)) LocatePlayer();
            bool previousEnabled = GUI.enabled;
            GUI.enabled = !caveMode;
            if (UI.Button(isometric ? "视角：等距" : "视角：俯视", buttonStyle))
            {
                isometric = !isometric;
                SaveSettings();
            }
            GUI.enabled = previousEnabled;
            if (UI.Button("左转 45°", buttonStyle)) RotateWorldMap(-45f);
            if (UI.Button("右转 45°", buttonStyle)) RotateWorldMap(45f);
            if (UI.Button(caveMode ? "洞穴模式" : "地表模式", buttonStyle))
            {
                caveMode = !caveMode;
                SaveSettings();
            }
            if (UI.Button("关闭", buttonStyle, GUILayout.Width(70f))) CloseWorldMap();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            if (!IsWorldMapOpen) return;

            Rect image = new Rect(12f, 56f, Mathf.Max(120f, width - 24f - (pointPanelOpen ? PointPanelWidth + 8f : 0f)), Mathf.Max(32f, height - 152f));
            float aspect = image.width / image.height;
            if (Mathf.Abs(worldAspect - aspect) > 0.001f) { worldAspect = aspect; nextRender = 0f; }
            DrawMapImage(ref image);

            GUILayout.BeginArea(new Rect(12f, height - 88f, width - 24f, 80f));
            UI.Label("WASD移动 · 空格跳 · Q/E抓取 · 滚轮缩放 · 左键拖图 · 右键玩家 / 路径点 / 地面 · " + HotKey.GetKeyName(HotKey.DaDiTu) + " 开关", GUILayout.Height(28f));
            GUILayout.BeginHorizontal();
            if (UI.Button(pointPanelOpen ? "收起路径点" : "路径点", buttonStyle, GUILayout.Width(140f))) pointPanelOpen = !pointPanelOpen;
            if (UI.Button(mapFollowTarget == null ? "软跟随：关闭" : "软跟随：" + MapPlayerName(mapFollowTarget), buttonStyle, GUILayout.Width(200f)))
            {
                if (mapFollowTarget != null) mapFollowTarget = null;
                else LocatePlayer();
            }
            if (UI.Button(worldBackgroundOpacity == 0f ? "背景：透明" : "背景：" + worldBackgroundOpacity.ToString("P0"), buttonStyle, GUILayout.Width(140f)))
            {
                worldBackgroundOpacity = worldBackgroundOpacity < 0.01f ? 0.35f : (worldBackgroundOpacity < 0.99f ? 1f : 0f);
                SaveSettings();
            }
            if (caveMode)
            {
                UI.Label("洞穴垂直切片 +" + caveHeight.ToString("0.0") + "m");
                if (UI.Button("降低切片", buttonStyle, GUILayout.Width(100f))) ChangeCaveHeight(-0.5f);
                if (UI.Button("升高切片", buttonStyle, GUILayout.Width(100f))) ChangeCaveHeight(0.5f);
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            DrawPointPanel();
            DrawMapContextMenu();
            pointTextFocused = GUI.GetNameOfFocusedControl().StartsWith("MapPoint", StringComparison.Ordinal);
            HandleWorldMapInput(ref image);
            Event current = Event.current;
            if (current.isMouse || current.type == EventType.ScrollWheel) current.Use();
        }

        private void ChangeCaveHeight(float delta)
        {
            caveHeight = Mathf.Clamp(caveHeight + delta, 0.5f, 50f);
            SaveSettings();
        }

        private void RotateWorldMap(float degrees)
        {
            worldYaw = Mathf.Repeat(worldYaw + degrees, 360f);
            SaveSettings();
        }

        private void ZoomWorldMap(float steps)
        {
            worldRange = MapViewMath.Zoom(worldRange, steps, 2f, 20000f);
            nextRender = 0f;
        }

        private void HandleWorldMapInput(ref Rect image)
        {
            Event current = Event.current;
            dragControl = GUIUtility.GetControlID(FocusType.Passive);
            if (NetChat.typing || Shell.visible) return;
            if (MapContextContains(current.mousePosition)) return;
            if (pointPanelOpen && PointPanelRect().Contains(current.mousePosition)) return;
            if (current.type == EventType.MouseDown && current.button == 1 && image.Contains(current.mousePosition))
            {
                if (!OpenPointContextAt(ref image))
                {
                    OpenPlayerContext(ref image);
                    if (!contextOpen) OpenGroundContext(ref image);
                }
                current.Use();
                return;
            }
            if (contextOpen && current.type == EventType.MouseDown)
            {
                contextOpen = false;
                playerSubMenu = UiState.Null;
                GUI.FocusControl(null);
                current.Use();
                return;
            }
            if (image.Contains(current.mousePosition) && current.type == EventType.ScrollWheel)
            {
                ZoomWorldMap(current.delta.y);
                current.Use();
            }
            if (current.type == EventType.MouseDown && current.button == 0 && image.Contains(current.mousePosition))
            {
                dragging = true;
                GUIUtility.hotControl = dragControl;
                current.Use();
            }
            if (dragging && current.type == EventType.MouseDrag)
            {
                mapFollowTarget = null;
                float unitsPerPixel = worldRange * 2f / image.height;
                Quaternion yaw = Quaternion.Euler(0f, worldYaw, 0f);
                float pitchScale = Mathf.Sin(GetPitch() * Mathf.Deg2Rad);
                worldCenter += yaw * new Vector3(-current.delta.x * unitsPerPixel, 0f, current.delta.y * unitsPerPixel / pitchScale);
                nextRender = 0f;
                current.Use();
            }
            if (dragging && (current.rawType == EventType.MouseUp || !Input.GetMouseButton(0)))
            {
                dragging = false;
                if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            }
        }

        // x64 Reactor/Unity Mono 动态 tail.call 对 Rect 值参数有已知 ABI 问题。
        private void DrawMapImage(ref Rect image)
        {
            if (mapTexture == null) return;
            UI.DrawImage(ref image, mapTexture, ScaleMode.StretchToFill);
            if (IsWorldMapOpen) { DrawPointMarkers(ref image); DrawPlayerMarkers(ref image); return; }
            if (!showPosition || !hasMarker || markerViewport.z <= 0f || markerViewport.x < 0f || markerViewport.x > 1f || markerViewport.y < 0f || markerViewport.y > 1f) return;
            float x = image.x + markerViewport.x * image.width;
            float y = image.y + (1f - markerViewport.y) * image.height;
            Color previous = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 6f, y - 6f, 12f, 12f), Texture2D.whiteTexture);
            GUI.color = Color.cyan;
            GUI.DrawTexture(new Rect(x - 4f, y - 4f, 8f, 8f), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }

    // 不调用 Unity 原生 API，可在 CLR 和游戏 Mono 下验证取景与缩放边界。
    internal static class MapViewMath
    {
        public static float ClampZoom(float value, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return min;
            return Math.Max(min, Math.Min(max, value));
        }

        public static float Zoom(float value, float steps, float min, float max)
        {
            return ClampZoom((float)(ClampZoom(value, min, max) * Math.Pow(1.15, Math.Max(-20f, Math.Min(20f, steps)))), min, max);
        }

        public static float FitRange(float x, float y, float z, float pitch, float yaw, float aspect)
        {
            double p = pitch * Math.PI / 180.0;
            double a = yaw * Math.PI / 180.0;
            double horizontal = Math.Abs(Math.Cos(a)) * x + Math.Abs(Math.Sin(a)) * z;
            double vertical = Math.Abs(Math.Sin(a) * Math.Sin(p)) * x + Math.Abs(Math.Cos(p)) * y + Math.Abs(Math.Cos(a) * Math.Sin(p)) * z;
            return ClampZoom((float)(Math.Max(vertical, horizontal / Math.Max(0.1f, aspect)) * 1.1), 2f, 20000f);
        }

        public static bool MarkerHit(float x, float y, float mouseX, float mouseY, float radius)
        {
            return MarkerDistanceSquared(x, y, mouseX, mouseY) <= radius * radius;
        }

        public static float MarkerDistanceSquared(float x, float y, float mouseX, float mouseY)
        {
            float dx = x - mouseX;
            float dy = y - mouseY;
            return dx * dx + dy * dy;
        }

        public static bool TryPlaceSubMenu(float parentX, float parentWidth, float menuWidth, float screenWidth, out float x)
        {
            x = parentX + parentWidth + 8f;
            if (x + menuWidth <= screenWidth - 8f) return true;
            x = parentX - menuWidth - 8f;
            if (x >= 8f) return true;
            x = parentX;
            return false;
        }

        public static float FollowBlend(float deltaTime)
        {
            return (float)(1.0 - Math.Exp(-6.0 * Math.Max(0.0, deltaTime)));
        }

        public static bool RectHit(float left, float top, float width, float height, float mouseX, float mouseY, float padding)
        {
            return width > 0f && height > 0f && mouseX >= left - padding && mouseX <= left + width + padding
                && mouseY >= top - padding && mouseY <= top + height + padding;
        }
    }
}
