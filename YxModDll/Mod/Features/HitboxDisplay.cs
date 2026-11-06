using HumanAPI;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace YxModDll.Mod.Features
{
    public partial class FeatureManager
    {
        public enum HitboxDisplayMode { Material, Outline, Both }
        private enum HitboxColorType { AirWall, Trigger, Inactive, Wind, Special, Checkpoint, Exit, Death }

        public static HitboxDisplayMode hitboxDisplayMode;
        private const string HitboxDisplayPreference = "yxmodHitboxDisplayMode";
        private const string HitboxColorPreference = "yxmodHitboxColor";
        private const string HitboxOpacityPreference = "yxmodHitboxOpacity";
        private const int DefaultHitboxOpacity = 40;
        private static readonly string[] HitboxColorNames = { "空气墙", "触发器", "未启用区域", "风力区域", "交互 / 路径点", "存档点", "过关区域", "死亡区域" };
        // 保留原版分类配色，填充改用不受光照、反射和雾影响的材质。
        private static readonly Color[] DefaultHitboxColors = {
            new Color(0f, 0f, 1f), new Color(1f, 0f, 1f), Color.white, Color.cyan,
            new Color(0.5f, 0f, 1f), new Color(1f, 0.66f, 0f), Color.green, Color.red
        };
        private static readonly Color[] hitboxColors = (Color[])DefaultHitboxColors.Clone();
        private static int hitboxOpacity = DefaultHitboxOpacity;
        private static bool hitboxColorsExpanded;
        private static int selectedHitboxColor;
        private static string hitboxColorInput = "#0000FF";
        private const float HitboxDisplayRange = 100f;
        private static readonly string[] HitboxDisplayNames = { "材质", "GL描边", "叠加" };
        private readonly List<HitboxDisplayEntry> airWallEntries = new List<HitboxDisplayEntry>();
        private readonly List<HitboxDisplayEntry> zoneEntries = new List<HitboxDisplayEntry>();
        private Coroutine autoRefreshCoroutine;
        private Coroutine zoneRefreshCoroutine;
        private Material hitboxLineMaterial;
        private static readonly Vector2[] HitboxCircle = CreateHitboxCircle();

        private sealed class HitboxDisplayEntry
        {
            public Transform target;
            public Collider collider;
            public float sphereRadius;
            public Color color;
            public GameObject fill;
        }

        private void InitializeHitboxDisplay()
        {
            hitboxDisplayMode = (HitboxDisplayMode)Mathf.Clamp(PlayerPrefs.GetInt(HitboxDisplayPreference, 0), 0, 2);
            LoadHitboxColors();
            Camera.onPostRender += DrawHitboxOutlines;
        }

        private static void LoadHitboxColors()
        {
            for (int i = 0; i < hitboxColors.Length; i++)
            {
                string saved = PlayerPrefs.GetString(HitboxColorPreference + (HitboxColorType)i, "");
                hitboxColors[i] = TryParseHitboxColor(saved, out Color color) ? color : DefaultHitboxColors[i];
            }
            hitboxOpacity = Mathf.Clamp(PlayerPrefs.GetInt(HitboxOpacityPreference, DefaultHitboxOpacity), 0, 100);
            hitboxColorInput = "#" + ColorUtility.ToHtmlStringRGB(hitboxColors[selectedHitboxColor]);
        }

        private static bool TryParseHitboxColor(string value, out Color color)
        {
            color = Color.white;
            if (string.IsNullOrEmpty(value)) return false;
            value = value.Trim();
            if (!value.StartsWith("#")) value = "#" + value;
            return value.Length == 7 && ColorUtility.TryParseHtmlString(value, out color);
        }

        private static Color GetHitboxColor(HitboxColorType type)
        {
            Color color = hitboxColors[(int)type];
            color.a = hitboxOpacity / 100f;
            return color;
        }

        private static void SaveHitboxColors()
        {
            for (int i = 0; i < hitboxColors.Length; i++)
                PlayerPrefs.SetString(HitboxColorPreference + (HitboxColorType)i, "#" + ColorUtility.ToHtmlStringRGB(hitboxColors[i]));
            PlayerPrefs.SetInt(HitboxOpacityPreference, hitboxOpacity);
            PlayerPrefs.Save();
            instance.RenderAirWalls();
            instance.RenderZoneVisuals();
        }

        private static void ResetHitboxColors()
        {
            DefaultHitboxColors.CopyTo(hitboxColors, 0);
            hitboxOpacity = DefaultHitboxOpacity;
            hitboxColorInput = "#" + ColorUtility.ToHtmlStringRGB(hitboxColors[selectedHitboxColor]);
            SaveHitboxColors();
        }

        private static void ConfigureHitboxMaterial(Material material, Color color, bool doubleSided = false)
        {
            material.shader = Shader.Find("Hidden/Internal-Colored");
            material.color = color;
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            // 存档/过关区域内外均可见；大型死亡区仍剔除背面，避免整屏染色。
            material.SetInt("_Cull", (int)(doubleSided ? CullMode.Off : CullMode.Back));
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            material.renderQueue = 3000;
        }

        public static void DrawHitboxDisplaySettings()
        {
            UI.Label("触发器 / 存档点显示方式", UI.SetLabelStyle_JuZhong());
            int mode = UI.SelectionGrid((int)hitboxDisplayMode, HitboxDisplayNames, 3);
            if (mode != (int)hitboxDisplayMode)
            {
                hitboxDisplayMode = (HitboxDisplayMode)mode;
                PlayerPrefs.SetInt(HitboxDisplayPreference, mode);
                PlayerPrefs.Save();
                instance.RenderAirWalls();
                instance.RenderZoneVisuals();
            }
            UI.Label("显示范围：自身周围100米", UI.SetLabelStyle_JuZhong());
            UI.CreatAnNiu_AnXia("区域颜色设置 >>", ref hitboxColorsExpanded, false, tooltip:
                "叠加模式同时显示材质和GL描边。输入6位颜色代码（如 #0000FF），填充和描边共用颜色。");
            if (!hitboxColorsExpanded) return;
            int selected = UI.SelectionGrid(selectedHitboxColor, HitboxColorNames, 2);
            if (selected != selectedHitboxColor)
            {
                selectedHitboxColor = selected;
                hitboxColorInput = "#" + ColorUtility.ToHtmlStringRGB(hitboxColors[selected]);
            }
            string hex = ColorUtility.ToHtmlStringRGB(hitboxColors[selectedHitboxColor]);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            UI.Label("<color=#" + hex + ">██</color>", UI.SetLabelStyle_JuZhong(), GUILayout.Width(44f));
            hitboxColorInput = GUILayout.TextField(hitboxColorInput, 7, UI.SetTxtStyle(), GUILayout.Width(112f));
            bool valid = TryParseHitboxColor(hitboxColorInput, out Color inputColor);
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && valid;
            if (UI.Button("应用", UI.styleButton(), GUILayout.Width(60f)))
            {
                hitboxColors[selectedHitboxColor] = inputColor;
                SaveHitboxColors();
            }
            GUI.enabled = wasEnabled;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (!valid) UI.Label("请输入6位颜色代码", UI.SetLabelStyle_JuZhong());
            UI.CreatShuZhi("填充不透明度 %", ref hitboxOpacity, 0, 100, 5, SaveHitboxColors, DefaultHitboxOpacity,
                "数值越大颜色越明显；描边始终不透明。颜色不受地图光照和雾影响。修改后立即生效并保存。");
            UI.CreatAnNiu("恢复默认颜色", false, ResetHitboxColors);
        }

        private static bool IsInHitboxRange(Transform target)
        {
            return target != null && Human.Localplayer != null &&
                (target.position - Human.Localplayer.transform.position).sqrMagnitude <= HitboxDisplayRange * HitboxDisplayRange;
        }

        private static void ClearHitboxEntries(List<HitboxDisplayEntry> entries, params List<GameObject>[] visuals)
        {
            entries.Clear();
            foreach (List<GameObject> group in visuals)
            {
                foreach (GameObject visual in group)
                {
                    if (visual == null) continue;
                    visual.SetActive(false);
                    // 每个填充物的材质由原来的 GenerateHitboxVisual 独立创建。
                    foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
                    {
                        foreach (Material material in renderer.sharedMaterials) Object.Destroy(material);
                    }
                    Object.Destroy(visual);
                }
                group.Clear();
            }
        }

        private void AddHitboxEntry(List<HitboxDisplayEntry> entries, List<GameObject> visuals, Collider collider, Color color)
        {
            if (collider == null || !IsInHitboxRange(collider.transform)) return;
            if (collider is MeshCollider mesh && mesh.sharedMesh == null) return;
            // 同一物体可能同时带有多种存档组件，只登记一次。
            if (entries == zoneEntries && entries.Any(entry => entry.collider == collider)) return;
            GameObject fill = hitboxDisplayMode == HitboxDisplayMode.Outline ? null : GenerateHitboxVisual(collider, ref color);
            if (fill != null) visuals.Add(fill);
            entries.Add(new HitboxDisplayEntry { target = collider.transform, collider = collider, color = color, fill = fill });
        }

        private void AddHitboxSphere(Transform target, float radius)
        {
            if (!IsInHitboxRange(target)) return;
            Color color = GetHitboxColor(HitboxColorType.Special);
            GameObject fill = null;
            if (hitboxDisplayMode != HitboxDisplayMode.Outline)
            {
                fill = Object.Instantiate(spherePrimitive, target);
                fill.transform.localPosition = Vector3.zero;
                fill.transform.localScale = Vector3.one * radius * 2f;
                ConfigureHitboxMaterial(fill.GetComponent<Renderer>().material, color);
                fill.name = "Visual";
                fill.SetActive(true);
                airWallVisuals.Add(fill);
            }
            airWallEntries.Add(new HitboxDisplayEntry { target = target, sphereRadius = radius, color = color, fill = fill });
        }

        public void RenderAirWalls()
        {
            if (autoRefreshCoroutine != null) StopCoroutine(autoRefreshCoroutine);
            autoRefreshCoroutine = null;
            ClearHitboxEntries(airWallEntries, airWallVisuals);
            if (showAirWall) autoRefreshCoroutine = StartCoroutine(AutoRefreshAirWalls());
        }

        private IEnumerator AutoRefreshAirWalls()
        {
            while (showAirWall)
            {
                ClearHitboxEntries(airWallEntries, airWallVisuals);
                yield return RenderAirWallsCoroutine();
                if (airWallRefreshWait == null) airWallRefreshWait = new WaitForSeconds(AirWallRefreshInterval);
                yield return airWallRefreshWait;
            }
        }

        public IEnumerator RenderAirWallsCoroutine()
        {
            EnsureVisualResources();
            int counter = 0;
            foreach (Collider collider in FindObjects<Collider>())
            {
                if (IsInHitboxRange(collider.transform) && IsInvisible(collider, advanced: false) &&
                    !exceptScenes.Contains(collider.gameObject.scene.name) &&
                    AirWallExcludedComponents.All(type => collider.GetComponent(type) == null))
                {
                    Color color = AirWallWindComponents.Any(type => collider.GetComponent(type) != null)
                        ? GetHitboxColor(HitboxColorType.Wind)
                        : collider.isTrigger ? GetHitboxColor(HitboxColorType.Trigger)
                        : collider.gameObject.activeInHierarchy && collider.enabled ? GetHitboxColor(HitboxColorType.AirWall)
                        : GetHitboxColor(HitboxColorType.Inactive);
                    AddHitboxEntry(airWallEntries, airWallVisuals, collider, color);
                }
                if (++counter % 1000 == 0) yield return null;
            }
            foreach (EasterGrab easterGrab in FindObjects<EasterGrab>())
                AddHitboxSphere(easterGrab.transform, easterGrab.dist);
            HashSet<Transform> waypoints = new HashSet<Transform>();
            foreach (FollowWaypoints path in FindObjects<FollowWaypoints>())
            {
                if (path.waypoints == null) continue;
                foreach (Transform waypoint in path.waypoints)
                    if (waypoints.Add(waypoint)) AddHitboxSphere(waypoint, 0.25f);
                if (++counter % 1000 == 0) yield return null;
            }
        }

        public void RenderZoneVisuals()
        {
            if (zoneRefreshCoroutine != null) StopCoroutine(zoneRefreshCoroutine);
            zoneRefreshCoroutine = null;
            ClearHitboxEntries(zoneEntries, checkpointVisuals, loadingZoneVisuals, deathZoneVisuals);
            if (showZoneVisuals) zoneRefreshCoroutine = StartCoroutine(AutoRefreshZoneVisuals());
        }

        private IEnumerator AutoRefreshZoneVisuals()
        {
            while (showZoneVisuals)
            {
                ClearHitboxEntries(zoneEntries, checkpointVisuals, loadingZoneVisuals, deathZoneVisuals);
                foreach (Component checkpoint in FindObjects<Checkpoint>().Cast<Component>().Concat(FindObjects<SignalTriggerCheckpoint>()))
                {
                    if (checkpoint is Checkpoint { number: 0 }) continue;
                    foreach (Collider collider in checkpoint.GetComponents<Collider>())
                        AddHitboxEntry(zoneEntries, checkpointVisuals, collider, GetHitboxColor(HitboxColorType.Checkpoint));
                }
                foreach (LevelPassTrigger zone in FindObjects<LevelPassTrigger>())
                    foreach (Collider collider in zone.GetComponents<Collider>())
                        AddHitboxEntry(zoneEntries, loadingZoneVisuals, collider, GetHitboxColor(HitboxColorType.Exit));
                foreach (FallTrigger zone in FindObjects<FallTrigger>())
                    foreach (Collider collider in zone.GetComponents<Collider>())
                        AddHitboxEntry(zoneEntries, deathZoneVisuals, collider, GetHitboxColor(HitboxColorType.Death));
                if (airWallRefreshWait == null) airWallRefreshWait = new WaitForSeconds(AirWallRefreshInterval);
                yield return airWallRefreshWait;
            }
        }

        private void UpdateHitboxVisibility()
        {
            UpdateHitboxVisibility(airWallEntries, showAirWall);
            UpdateHitboxVisibility(zoneEntries, showZoneVisuals);
        }

        private static void UpdateHitboxVisibility(List<HitboxDisplayEntry> entries, bool enabled)
        {
            foreach (HitboxDisplayEntry entry in entries)
            {
                if (entry.fill == null) continue;
                bool visible = enabled && IsInHitboxRange(entry.target);
                if (entry.fill.activeSelf != visible) entry.fill.SetActive(visible);
            }
        }

        private void DrawHitboxOutlines(Camera camera)
        {
            if (hitboxDisplayMode == HitboxDisplayMode.Material || (!showAirWall && !showZoneVisuals) ||
                Human.Localplayer == null || camera != MainCamera) return;
            if (hitboxLineMaterial == null)
            {
                hitboxLineMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                hitboxLineMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                hitboxLineMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                hitboxLineMaterial.SetInt("_Cull", (int)CullMode.Off);
                hitboxLineMaterial.SetInt("_ZWrite", 0);
                hitboxLineMaterial.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            }
            GL.PushMatrix();
            try
            {
                GL.LoadProjectionMatrix(camera.projectionMatrix);
                GL.modelview = camera.worldToCameraMatrix;
                if (showAirWall) DrawHitboxEntries(airWallEntries);
                if (showZoneVisuals) DrawHitboxEntries(zoneEntries);
            }
            finally { GL.PopMatrix(); }
        }

        private void DrawHitboxEntries(List<HitboxDisplayEntry> entries)
        {
            hitboxLineMaterial.color = Color.white;
            hitboxLineMaterial.SetPass(0);
            GL.Begin(GL.LINES);
            try
            {
                foreach (HitboxDisplayEntry entry in entries)
                {
                    if (!IsInHitboxRange(entry.target) || entry.collider is MeshCollider) continue;
                    Color color = entry.color;
                    color.a = 1f;
                    GL.Color(color);
                    if (entry.collider != null) DrawColliderLines(entry.collider);
                    else DrawHitboxSphere(entry.target.localToWorldMatrix, entry.sphereRadius);
                }
            }
            finally { GL.End(); }

            // 直接绘制碰撞网格，不读取 CPU 顶点，也无需生成材质覆盖物。
            bool wireframe = GL.wireframe;
            try
            {
                GL.wireframe = true;
                foreach (HitboxDisplayEntry entry in entries)
                {
                    if (!IsInHitboxRange(entry.target) || !(entry.collider is MeshCollider mesh) || mesh.sharedMesh == null) continue;
                    Color color = entry.color;
                    color.a = 1f;
                    hitboxLineMaterial.color = color;
                    hitboxLineMaterial.SetPass(0);
                    for (int submesh = 0; submesh < mesh.sharedMesh.subMeshCount; submesh++)
                        Graphics.DrawMeshNow(mesh.sharedMesh, entry.target.localToWorldMatrix, submesh);
                }
            }
            finally { GL.wireframe = wireframe; }
        }

        // 调用方负责 GL.LINES、材质和深度测试；解密模式与区域显示共用碰撞体几何。
        internal static void DrawColliderLines(Collider collider)
        {
            if (collider is BoxCollider box)
                DrawHitboxBox(box.transform.localToWorldMatrix, box.center, box.size * 0.5f);
            else if (collider is SphereCollider sphere)
                DrawHitboxSphere(Matrix4x4.TRS(sphere.transform.TransformPoint(sphere.center), Quaternion.identity, Vector3.one),
                    sphere.radius * MaxHitboxScale(sphere.transform.lossyScale));
            else if (collider is CapsuleCollider capsule) DrawHitboxCapsule(capsule);
            else DrawHitboxBox(Matrix4x4.identity, collider.bounds.center, collider.bounds.extents);
        }

        private static float MaxHitboxScale(Vector3 scale) => Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));

        private static Vector2[] CreateHitboxCircle()
        {
            Vector2[] circle = new Vector2[33];
            for (int i = 0; i < circle.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / (circle.Length - 1);
                circle[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return circle;
        }

        private static void HitboxLine(Matrix4x4 matrix, Vector3 from, Vector3 to)
        {
            GL.Vertex(matrix.MultiplyPoint3x4(from));
            GL.Vertex(matrix.MultiplyPoint3x4(to));
        }

        private static void DrawHitboxBox(Matrix4x4 matrix, Vector3 center, Vector3 extents)
        {
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = center + new Vector3((i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y, (i & 4) == 0 ? -extents.z : extents.z);
                if ((i & 1) == 0) HitboxLine(matrix, corner, corner + Vector3.right * extents.x * 2f);
                if ((i & 2) == 0) HitboxLine(matrix, corner, corner + Vector3.up * extents.y * 2f);
                if ((i & 4) == 0) HitboxLine(matrix, corner, corner + Vector3.forward * extents.z * 2f);
            }
            // 每个面补一条三角剖分对角线，保持与碰撞网格线框一致。
            for (int axis = 0; axis < 3; axis++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 from = -extents, to = extents;
                    from[axis] = to[axis] = extents[axis] * side;
                    HitboxLine(matrix, center + from, center + to);
                }
            }
        }

        private static void DrawHitboxSphere(Matrix4x4 matrix, float radius)
        {
            for (int i = 0; i < HitboxCircle.Length - 1; i++)
            {
                Vector2 a = HitboxCircle[i] * radius, b = HitboxCircle[i + 1] * radius;
                HitboxLine(matrix, new Vector3(a.x, a.y, 0f), new Vector3(b.x, b.y, 0f));
                HitboxLine(matrix, new Vector3(a.x, 0f, a.y), new Vector3(b.x, 0f, b.y));
                HitboxLine(matrix, new Vector3(0f, a.x, a.y), new Vector3(0f, b.x, b.y));
            }
        }

        private static void DrawHitboxCapsule(CapsuleCollider capsule)
        {
            Vector3 scale = capsule.transform.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            float axisScale = capsule.direction == 0 ? scale.x : capsule.direction == 2 ? scale.z : scale.y;
            float radiusScale = capsule.direction == 0 ? Mathf.Max(scale.y, scale.z)
                : capsule.direction == 2 ? Mathf.Max(scale.x, scale.y) : Mathf.Max(scale.x, scale.z);
            float radius = capsule.radius * radiusScale;
            float half = Mathf.Max(0f, capsule.height * axisScale * 0.5f - radius);
            Quaternion rotation = capsule.direction == 0 ? Quaternion.Euler(0f, 0f, 90f)
                : capsule.direction == 2 ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            Matrix4x4 matrix = Matrix4x4.TRS(capsule.transform.TransformPoint(capsule.center), capsule.transform.rotation * rotation, Vector3.one);
            for (int i = 0; i < HitboxCircle.Length - 1; i++)
            {
                Vector2 a = HitboxCircle[i] * radius, b = HitboxCircle[i + 1] * radius;
                HitboxLine(matrix, new Vector3(a.x, half, a.y), new Vector3(b.x, half, b.y));
                HitboxLine(matrix, new Vector3(a.x, -half, a.y), new Vector3(b.x, -half, b.y));
                float ay = a.y + (a.y >= 0f ? half : -half), by = b.y + (a.y >= 0f ? half : -half);
                HitboxLine(matrix, new Vector3(a.x, ay, 0f), new Vector3(b.x, by, 0f));
                HitboxLine(matrix, new Vector3(0f, ay, a.x), new Vector3(0f, by, b.x));
            }
            HitboxLine(matrix, new Vector3(radius, -half, 0f), new Vector3(radius, half, 0f));
            HitboxLine(matrix, new Vector3(-radius, -half, 0f), new Vector3(-radius, half, 0f));
            HitboxLine(matrix, new Vector3(0f, -half, radius), new Vector3(0f, half, radius));
            HitboxLine(matrix, new Vector3(0f, -half, -radius), new Vector3(0f, half, -radius));
        }

        private void DisposeHitboxDisplay()
        {
            Camera.onPostRender -= DrawHitboxOutlines;
            StopAllCoroutines();
            ClearHitboxEntries(airWallEntries, airWallVisuals);
            ClearHitboxEntries(zoneEntries, checkpointVisuals, loadingZoneVisuals, deathZoneVisuals);
            Object.Destroy(hitboxLineMaterial);
        }
    }
}
