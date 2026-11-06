using HumanAPI;
using Multiplayer;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    public class JieMi_ZhaoBuTong : MonoBehaviour
    {
        private const float DecryptRange = 30f;
        private const float FindDifferentRange = 8f;
        private const float DecryptItemRange = 150f;
        private const float ScanInterval = 0.5f;

        private GameObject level;
        private readonly List<NodeGraph> differences = new List<NodeGraph>();
        private readonly List<DecryptTarget> nearbyTriggers = new List<DecryptTarget>();
        private readonly List<DecryptTarget> capturedTriggers = new List<DecryptTarget>();
        private readonly Dictionary<Collider, bool> outlineColliders = new Dictionary<Collider, bool>();
        private Material outlineMaterial;
        private GUIStyle labelStyle;
        private float nextScanTime;
        private float decryptHoldTime;
        private bool decryptTargetsCaptured;

        private sealed class DecryptTarget
        {
            public TriggerVolume trigger;
            public Collider[] colliders;
        }

        public static bool IsDecrypt;
        public static bool FindDifferent;
        public static JieMi_ZhaoBuTong instance;

        private void Awake()
        {
            useGUILayout = false;
            instance = this;
        }

        private void OnEnable() => Camera.onPostRender += DrawDecryptOutlines;

        private void OnDisable()
        {
            Camera.onPostRender -= DrawDecryptOutlines;
            Object.Destroy(outlineMaterial);
            outlineMaterial = null;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        public static bool IsInView(Vector3 worldPos)
        {
            Camera camera = Camera.main;
            if (camera == null) return false;
            Vector3 viewport = camera.WorldToViewportPoint(worldPos);
            return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
        }

        private static Human GetLocalHuman()
        {
            if (NetGame.instance?.local?.players == null || NetGame.instance.local.players.Count == 0) return null;
            return NetGame.instance.local.players[NetGame.instance.local.players.Count - 1]?.human;
        }

        private static bool IsInRange(Vector3 playerPosition, Vector3 targetPosition, float range)
            => (targetPosition - playerPosition).sqrMagnitude < range * range;

        private static bool IsActive(TriggerVolume trigger) => trigger.output != null && trigger.output.value != 0f;

        // TriggerVolume 未配置物品或附加对象时只检测人物；解密模式不显示这类区域。
        private static bool HasDecryptTarget(TriggerVolume trigger)
            => trigger != null && (trigger.colliderToCheckFor != null ||
                (trigger.additionalColliders != null && trigger.additionalColliders.Length != 0));

        private void DrawLabel(Transform target, string text, float distance, bool active, bool brackets)
        {
            Camera camera = Camera.main;
            if (camera == null) return;
            if (labelStyle == null)
                labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperCenter,
                    wordWrap = false,
                    richText = false
                };
            // 近处 20 号，5～30 米逐渐缩至 12 号；高分辨率沿用现有 UI 缩放放大。
            float fontSize = Mathf.Lerp(20f, 12f, Mathf.InverseLerp(5f, DecryptRange, distance));
            labelStyle.fontSize = Mathf.RoundToInt(fontSize * Mathf.Max(1f, UI.GuiScale));
            Vector3 screenPos = camera.WorldToScreenPoint(target.position);
            Vector2 guiPos = new Vector2(screenPos.x, Screen.height - screenPos.y);
            string name = brackets ? $"<{text}>" : text;
            GUIContent content = new GUIContent($"{name} 距离:{Mathf.RoundToInt(distance)}m");
            Vector2 size = labelStyle.CalcSize(content);
            Rect rect = new Rect(guiPos.x - size.x * 0.5f, guiPos.y, size.x, size.y);
            labelStyle.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), content, labelStyle);
            labelStyle.normal.textColor = active ? new Color(0f, 0.93f, 0f) : Color.red;
            GUI.Label(rect, content, labelStyle);
        }

        private void OnGUI()
        {
            if ((!NetGame.isServer && !NetGame.isClient) || level == null || (!IsDecrypt && !FindDifferent)) return;
            Human human = GetLocalHuman();
            if (human == null) return;
            Vector3 position = human.transform.position;
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            try
            {
                if (FindDifferent)
                    foreach (NodeGraph graph in differences)
                        if (graph != null && graph.outputs.Count != 0 && IsInRange(position, graph.transform.position, FindDifferentRange) && IsInView(graph.transform.position))
                            DrawLabel(graph.transform, graph.name, Vector3.Distance(position, graph.transform.position), graph.outputs[0].output.value != 0f, true);
                if (!IsDecrypt) return;
                foreach (DecryptTarget target in nearbyTriggers)
                {
                    TriggerVolume trigger = target.trigger;
                    if (!HasDecryptTarget(trigger) || !IsInRange(position, trigger.transform.position, DecryptRange) || !IsInView(trigger.transform.position)) continue;
                    string name = trigger.colliderToCheckFor != null ? trigger.colliderToCheckFor.name : trigger.name;
                    DrawLabel(trigger.transform, name, Vector3.Distance(position, trigger.transform.position), IsActive(trigger), true);
                }
                foreach (DecryptTarget target in capturedTriggers)
                {
                    TriggerVolume trigger = target.trigger;
                    if (trigger == null || trigger.colliderToCheckFor == null) continue;
                    Transform item = trigger.colliderToCheckFor.transform;
                    if (IsInRange(position, item.position, DecryptItemRange) && IsInView(item.position))
                        DrawLabel(item, item.name, Vector3.Distance(position, item.position), IsActive(trigger), false);
                }
            }
            finally { GUI.matrix = previousMatrix; }
        }

        private void AddOutline(Collider collider, bool active)
        {
            if (collider == null) return;
            // 多个机关检测同一物品时只画一次，任一机关触发即显示绿色。
            outlineColliders.TryGetValue(collider, out bool previous);
            outlineColliders[collider] = previous || active;
        }

        private void CollectOutlines(Human human)
        {
            // 引用参数在方法内取坐标，兼容保护版在旧 Mono 中的调用代理。
            Vector3 position = human.transform.position;
            outlineColliders.Clear();
            foreach (DecryptTarget target in nearbyTriggers)
            {
                TriggerVolume trigger = target.trigger;
                if (!HasDecryptTarget(trigger) || !IsInRange(position, trigger.transform.position, DecryptRange)) continue;
                bool active = IsActive(trigger);
                foreach (Collider collider in target.colliders) AddOutline(collider, active);
                if (trigger.colliderToCheckFor != null && IsInRange(position, trigger.colliderToCheckFor.transform.position, DecryptItemRange))
                    AddOutline(trigger.colliderToCheckFor, active);
            }
            foreach (DecryptTarget target in capturedTriggers)
            {
                TriggerVolume trigger = target.trigger;
                if (trigger != null && trigger.colliderToCheckFor != null && IsInRange(position, trigger.colliderToCheckFor.transform.position, DecryptItemRange))
                    AddOutline(trigger.colliderToCheckFor, IsActive(trigger));
            }
        }

        private void DrawDecryptOutlines(Camera camera)
        {
            if (!IsDecrypt || (!NetGame.isServer && !NetGame.isClient) || camera == null || camera != Camera.main) return;
            Human human = GetLocalHuman();
            if (human == null || level == null) return;
            CollectOutlines(human);
            if (outlineColliders.Count == 0) return;
            if (outlineMaterial == null)
            {
                outlineMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                outlineMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                outlineMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                outlineMaterial.SetInt("_Cull", (int)CullMode.Off);
                outlineMaterial.SetInt("_ZWrite", 0);
                outlineMaterial.SetInt("_ZTest", (int)CompareFunction.Always);
            }
            GL.PushMatrix();
            try
            {
                GL.LoadProjectionMatrix(camera.projectionMatrix);
                GL.modelview = camera.worldToCameraMatrix;
                foreach (KeyValuePair<Collider, bool> pair in outlineColliders)
                {
                    outlineMaterial.color = pair.Value ? Color.green : Color.red;
                    outlineMaterial.SetPass(0);
                    if (pair.Key is MeshCollider mesh)
                    {
                        if (mesh.sharedMesh == null) continue;
                        bool wireframe = GL.wireframe;
                        try
                        {
                            GL.wireframe = true;
                            for (int submesh = 0; submesh < mesh.sharedMesh.subMeshCount; submesh++)
                                Graphics.DrawMeshNow(mesh.sharedMesh, mesh.transform.localToWorldMatrix, submesh);
                        }
                        finally { GL.wireframe = wireframe; }
                    }
                    else
                    {
                        GL.Begin(GL.LINES);
                        try
                        {
                            GL.Color(Color.white);
                            FeatureManager.DrawColliderLines(pair.Key);
                        }
                        finally { GL.End(); }
                    }
                }
            }
            finally { GL.PopMatrix(); }
        }

        private void FixedUpdate()
        {
            if (!NetGame.isServer && !NetGame.isClient)
            {
                FindDifferent = false;
                IsDecrypt = false;
            }
            UpdateObj2();
            UpdateDecryptTargetCapture();
        }

        private void UpdateDecryptTargetCapture()
        {
            if (!Input.GetKey(KeyCode.Z) || (!NetGame.isServer && !NetGame.isClient) || !IsDecrypt)
            {
                decryptHoldTime = 0f;
                decryptTargetsCaptured = false;
                return;
            }
            decryptHoldTime += Time.fixedDeltaTime;
            if (decryptHoldTime <= 2f || decryptTargetsCaptured) return;
            Human human = GetLocalHuman();
            if (human == null) return;
            decryptTargetsCaptured = true;
            capturedTriggers.Clear();
            foreach (DecryptTarget target in nearbyTriggers)
            {
                TriggerVolume trigger = target.trigger;
                if (trigger != null && trigger.colliderToCheckFor != null && IsInRange(human.transform.position, trigger.transform.position, DecryptRange) && IsInView(trigger.transform.position))
                    capturedTriggers.Add(target);
            }
            Chat.TiShi(NetGame.instance.local, $"已获取视野内 {capturedTriggers.Count} 个解密目标");
        }

        private void UpdateObj2()
        {
            if (!NetGame.isServer && !NetGame.isClient)
            {
                level = null;
                differences.Clear();
                nearbyTriggers.Clear();
                capturedTriggers.Clear();
                outlineColliders.Clear();
                nextScanTime = 0f;
                return;
            }
            if (level == null)
            {
                level = GameObject.Find("Level");
                differences.Clear();
                nearbyTriggers.Clear();
                capturedTriggers.Clear();
                nextScanTime = 0f;
            }
            if (!IsDecrypt) { nearbyTriggers.Clear(); capturedTriggers.Clear(); }
            if (!FindDifferent) differences.Clear();
            if (!IsDecrypt && !FindDifferent) { nextScanTime = 0f; return; }
            Human human = GetLocalHuman();
            if (level == null || human == null || Time.unscaledTime < nextScanTime) return;
            nextScanTime = Time.unscaledTime + ScanInterval;
            Vector3 position = human.transform.position;
            if (FindDifferent)
            {
                differences.Clear();
                foreach (NodeGraph graph in level.GetComponentsInChildren<NodeGraph>())
                    if (graph.outputs.Count != 0 && IsInRange(position, graph.transform.position, FindDifferentRange)) differences.Add(graph);
            }
            if (IsDecrypt)
            {
                nearbyTriggers.Clear();
                foreach (TriggerVolume trigger in level.GetComponentsInChildren<TriggerVolume>())
                    // 多缓存显示范围外 3 米，移动进入范围时不必等待下一轮扫描。
                    if (HasDecryptTarget(trigger) && IsInRange(position, trigger.transform.position, DecryptRange + 3f))
                        nearbyTriggers.Add(new DecryptTarget { trigger = trigger, colliders = trigger.GetComponents<Collider>() });
            }
        }
    }
}
