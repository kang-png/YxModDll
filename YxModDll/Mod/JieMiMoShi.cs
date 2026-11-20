using HumanAPI;
using Multiplayer;
using System.Collections.Generic;
using System.Text.RegularExpressions;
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
        private readonly List<PasswordDigit> passwordDigits = new List<PasswordDigit>();
        private readonly List<PasswordDial> passwordDials = new List<PasswordDial>();
        private readonly HashSet<TriggerVolume> passwordTriggers = new HashSet<TriggerVolume>();
        private static readonly Regex PasswordSocket = new Regex(@"^(?:密码|password|code)\s*(\d+)\s*[-_:]\s*([0-9])$", RegexOptions.IgnoreCase);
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

        private sealed class PasswordDigit
        {
            public int index;
            public int required;
            public NodeGraph graph;
            public NodeGraphOutput expectedOutput;
            public Transform control;
            public Collider[] colliders;
        }

        private sealed class PasswordDial
        {
            public Transform panel;
            public DialRing letters;
            public DialRing digits;
        }

        private sealed class DialRing
        {
            public Collider target;
            public NetSignal expected;
            public readonly List<NetSignal> options = new List<NetSignal>();
        }

        // 读取 AND 门实际要求的拨码输出；物体名中的旧密码不能作为答案。
        private static bool TryReadPassword(HumanAPI.SignalCombine combine, out List<PasswordDigit> digits)
        {
            digits = new List<PasswordDigit>();
            if (combine.invert || combine.operation != SignalBoolOperation.And || combine.inputs == null || combine.inputs.Length < 2) return false;
            foreach (NodeInput input in combine.inputs)
            {
                if (input == null || !(input.connectedNode is NodeGraph graph)) return false;
                Match match = PasswordSocket.Match(input.connectedSocket ?? "");
                if (!match.Success || !int.TryParse(match.Groups[1].Value, out int index) || index < 1) return false;
                foreach (PasswordDigit existing in digits)
                    if (existing.index == index || existing.graph == graph) return false;
                NodeGraphOutput expected = null;
                int options = 0;
                foreach (NodeGraphOutput output in graph.outputs)
                {
                    Match option = PasswordSocket.Match(output.name ?? "");
                    if (option.Success && option.Groups[1].Value == match.Groups[1].Value) options++;
                    if (output.name == input.connectedSocket) expected = output;
                }
                if (expected == null || options < 2) return false;
                Transform control = graph.transform;
                foreach (NodeGraphInput graphInput in graph.inputs)
                    if (graphInput.input?.connectedNode != null) { control = graphInput.input.connectedNode.transform; break; }
                digits.Add(new PasswordDigit { index = index, required = int.Parse(match.Groups[2].Value), graph = graph,
                    expectedOutput = expected, control = control, colliders = control.GetComponentsInChildren<Collider>() });
            }
            digits.Sort((left, right) => left.index.CompareTo(right.index));
            return true;
        }

        private static TriggerVolume GetPasswordTrigger(NodeInput socket)
        {
            // 此类拨码器通过 NetSignal 同步物理感应区；也允许图的输出转接。
            for (int depth = 0; socket != null && depth < 8; depth++)
            {
                Node node = socket.connectedNode;
                if (node is TriggerVolume trigger) return trigger;
                if (node is NetSignal signal) { socket = signal.input; continue; }
                if (node is NodeGraph graph)
                {
                    NodeInput next = null;
                    foreach (NodeGraphOutput output in graph.outputs)
                        if (output.name == socket.connectedSocket) { next = output.outputSocket; break; }
                    socket = next;
                    continue;
                }
                break;
            }
            return null;
        }

        private static string PasswordHint(PasswordDigit digit)
        {
            string current = "?";
            int activeOutputs = 0;
            foreach (NodeGraphOutput output in digit.graph.outputs)
            {
                Match match = PasswordSocket.Match(output.name ?? "");
                if (!match.Success || int.Parse(match.Groups[1].Value) != digit.index || output.output == null || Mathf.Abs(output.output.value) < 0.5f) continue;
                current = match.Groups[2].Value;
                activeOutputs++;
            }
            // 物理拨码切换过程中可能暂时没有或同时存在两个信号，避免报错数字。
            if (activeOutputs != 1) current = "?";
            return $"第{digit.index}位\n{current} → {digit.required}";
        }

        private static bool IsDialCharacter(string name, char first, char last)
            => name.Length == 1 && name[0] >= first && name[0] <= last;

        private static bool IsDialTrigger(TriggerVolume trigger)
            => trigger != null && trigger.colliderToCheckFor != null &&
                (trigger.additionalColliders == null || trigger.additionalColliders.Length == 0) &&
                trigger.outputValueInside == 1f && trigger.outputValueOutside == 0f;

        private static DialRing ReadDialRing(Collider target, Collider sensor, char first, char last)
        {
            Transform slots = target.transform.parent;
            if (slots == null || !IsDialCharacter(target.name, first, last)) return null;
            var ring = new DialRing { target = target };
            foreach (TriggerVolume trigger in slots.GetComponentsInChildren<TriggerVolume>())
            {
                if (!IsDialTrigger(trigger) || trigger.colliderToCheckFor != sensor || !IsDialCharacter(trigger.name, first, last)) continue;
                NetSignal signal = trigger.GetComponent<NetSignal>();
                if (signal == null || signal.input?.connectedNode != trigger || signal.input.connectedSocket != "output") continue;
                ring.options.Add(signal);
                if (signal.gameObject == target.gameObject) ring.expected = signal;
            }
            return ring.expected != null && ring.options.Count > 1 ? ring : null;
        }

        private void ScanPasswordDial(HumanAPI.SignalCombine combine)
        {
            if (combine.invert || combine.operation != SignalBoolOperation.And || combine.inputs?.Length != 2) return;
            // 固定感应区用两条接线指定目标，两个转盘上的各个槽位也检测同一个感应区。
            TriggerVolume first = GetPasswordTrigger(combine.inputs[0]);
            TriggerVolume second = GetPasswordTrigger(combine.inputs[1]);
            if (!IsDialTrigger(first) || !IsDialTrigger(second) || first.gameObject != second.gameObject ||
                !first.transform.IsChildOf(combine.transform)) return;
            Collider sensor = first.GetComponent<Collider>();
            if (sensor == null || !sensor.isTrigger) return;
            Collider letter = first.colliderToCheckFor;
            Collider digit = second.colliderToCheckFor;
            if (!letter.transform.IsChildOf(combine.transform) || !digit.transform.IsChildOf(combine.transform)) return;
            if (IsDialCharacter(digit.name, 'A', 'Z')) (letter, digit) = (digit, letter);
            DialRing letters = ReadDialRing(letter, sensor, 'A', 'Z');
            DialRing digits = ReadDialRing(digit, sensor, '0', '9');
            if (letters == null || digits == null) return;

            passwordDials.Add(new PasswordDial { panel = combine.transform, letters = letters, digits = digits });
            passwordTriggers.Add(first);
            passwordTriggers.Add(second);
            foreach (NetSignal signal in letters.options) passwordTriggers.Add((TriggerVolume)signal.input.connectedNode);
            foreach (NetSignal signal in digits.options) passwordTriggers.Add((TriggerVolume)signal.input.connectedNode);
        }

        private static NetSignal GetSelectedDialSignal(DialRing ring)
        {
            NetSignal selected = null;
            foreach (NetSignal signal in ring.options)
            {
                if (signal == null || signal.output == null || Mathf.Abs(signal.output.value) < 0.5f) continue;
                // 转动时可能同时碰到两个槽位，也可能暂时没有信号。
                if (selected != null) return null;
                selected = signal;
            }
            return selected;
        }

        private void ScanPasswords(Human human)
        {
            // 在方法内取坐标，避免保护版在旧 Mono 中代理传递 Vector3。
            Vector3 position = human.transform.position;
            passwordDigits.Clear();
            passwordDials.Clear();
            passwordTriggers.Clear();
            foreach (HumanAPI.SignalCombine combine in level.GetComponentsInChildren<HumanAPI.SignalCombine>())
            {
                if (!IsInRange(position, combine.transform.position, DecryptRange + 3f)) continue;
                if (!TryReadPassword(combine, out List<PasswordDigit> digits))
                {
                    ScanPasswordDial(combine);
                    continue;
                }
                passwordDigits.AddRange(digits);
                foreach (PasswordDigit digit in digits)
                    foreach (NodeGraphOutput output in digit.graph.outputs)
                    {
                        TriggerVolume trigger = GetPasswordTrigger(output.outputSocket);
                        if (trigger != null) passwordTriggers.Add(trigger);
                    }
            }
            capturedTriggers.RemoveAll(target => passwordTriggers.Contains(target.trigger));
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

        private void DrawLabel(Transform target, string text, float distance, bool active, bool brackets, bool showDistance = true)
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
            GUIContent content = new GUIContent(showDistance ? $"{name} 距离:{Mathf.RoundToInt(distance)}m" : name);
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
                foreach (PasswordDigit digit in passwordDigits)
                    if (digit.graph != null && digit.control != null && IsInRange(position, digit.control.position, DecryptRange) && IsInView(digit.control.position))
                        DrawLabel(digit.control, PasswordHint(digit), Vector3.Distance(position, digit.control.position),
                            digit.expectedOutput.output != null && Mathf.Abs(digit.expectedOutput.output.value) >= 0.5f, false, false);
                foreach (PasswordDial dial in passwordDials)
                {
                    if (dial.panel == null || !IsInRange(position, dial.panel.position, DecryptRange) || !IsInView(dial.panel.position)) continue;
                    NetSignal letter = GetSelectedDialSignal(dial.letters);
                    NetSignal digit = GetSelectedDialSignal(dial.digits);
                    string hint = $"字母 {letter?.name ?? "?"} → {dial.letters.target.name}\n数字 {digit?.name ?? "?"} → {dial.digits.target.name}";
                    DrawLabel(dial.panel, hint, Vector3.Distance(position, dial.panel.position),
                        letter == dial.letters.expected && digit == dial.digits.expected, false, false);
                }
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
            foreach (PasswordDigit digit in passwordDigits)
                if (digit.graph != null && digit.control != null && IsInRange(position, digit.control.position, DecryptRange))
                    foreach (Collider collider in digit.colliders)
                        AddOutline(collider, digit.expectedOutput.output != null && Mathf.Abs(digit.expectedOutput.output.value) >= 0.5f);
            foreach (PasswordDial dial in passwordDials)
                if (dial.panel != null && IsInRange(position, dial.panel.position, DecryptRange))
                {
                    AddOutline(dial.letters.target, GetSelectedDialSignal(dial.letters) == dial.letters.expected);
                    AddOutline(dial.digits.target, GetSelectedDialSignal(dial.digits) == dial.digits.expected);
                }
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
                passwordDigits.Clear();
                passwordDials.Clear();
                passwordTriggers.Clear();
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
                passwordDigits.Clear();
                passwordDials.Clear();
                passwordTriggers.Clear();
                nextScanTime = 0f;
            }
            if (!IsDecrypt) { nearbyTriggers.Clear(); capturedTriggers.Clear(); passwordDigits.Clear(); passwordDials.Clear(); passwordTriggers.Clear(); }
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
                ScanPasswords(human);
                nearbyTriggers.Clear();
                foreach (TriggerVolume trigger in level.GetComponentsInChildren<TriggerVolume>())
                    // 多缓存显示范围外 3 米，移动进入范围时不必等待下一轮扫描。
                    if (HasDecryptTarget(trigger) && !passwordTriggers.Contains(trigger) && IsInRange(position, trigger.transform.position, DecryptRange + 3f))
                        nearbyTriggers.Add(new DecryptTarget { trigger = trigger, colliders = trigger.GetComponents<Collider>() });
            }
        }
    }
}
