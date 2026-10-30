using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    internal enum MapPointKind : byte { Original, Warp, Checkpoint }

    internal sealed class MapPoint
    {
        public int id;
        public MapPointKind kind;
        public string name;
        public Vector3 position;
        public float yaw;
    }

    // 只保留房间当前这一局的数据，不写 PlayerPrefs，也不扩展原版检查点编号。
    internal static class SessionMapPoints
    {
        internal const int MaxPoints = 64;
        internal const float TriggerRadius = 1.5f;
        internal static readonly List<MapPoint> Points = new List<MapPoint>();
        private static readonly List<MapPoint> originals = new List<MapPoint>();
        private static readonly Dictionary<int, GameObject> triggers = new Dictionary<int, GameObject>();
        private static readonly Dictionary<Human, int> teleports = new Dictionary<Human, int>();
        private static Level level;
        private static int levelInstance;
        private static int nextId = 1;
        private static int highestCheckpoint;
        internal static int ActiveId { get; private set; }
        private static int anchorCheckpoint, anchorSubObjectives;
        private static Transform spawn;
        private static bool requestPending;
        internal static bool ServerSupported { get; private set; }
        internal static bool IsAuthority => NetGame.isServer || NetGame.isLocal;
        internal static bool CanManage => IsAuthority && Game.currentLevel != null;

        internal static void Clear()
        {
            foreach (GameObject trigger in triggers.Values)
                if (trigger != null) { trigger.SetActive(false); UnityEngine.Object.Destroy(trigger); }
            triggers.Clear();
            teleports.Clear();
            if (spawn != null) UnityEngine.Object.Destroy(spawn.gameObject);
            spawn = null;
            Points.Clear(); originals.Clear();
            ActiveId = highestCheckpoint = 0;
            nextId = 1;
        }

        internal static void Tick()
        {
            EnsureSession();
            if (level == null)
            {
                if (Points.Count != 0) Clear();
                if (!NetGame.isClient) ServerSupported = false;
                return;
            }
            if (requestPending && ServerSupported && NetGame.instance != null && NetGame.instance.server != null && NetGame.instance.server.isReady)
            {
                requestPending = false;
                RequestSnapshot();
            }
        }

        private static void EnsureSession()
        {
            Level current = (NetGame.isServer || NetGame.isLocal || NetGame.isClient) ? Game.currentLevel : null;
            int instance = (int)NetGame.currentLevelInstanceID;
            if (level != current || levelInstance != instance)
            {
                Clear();
                level = current;
                levelInstance = instance;
                requestPending = current != null && NetGame.isClient;
            }
        }

        internal static void SetServerCapability(bool supported)
        {
            bool changed = ServerSupported != supported;
            ServerSupported = supported;
            if (!supported && !IsAuthority) Clear();
            if (changed) requestPending = supported;
        }

        internal static void RequestSnapshot()
        {
            if (NetGame.isClient && ServerSupported)
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("mappointlist"));
        }

        internal static List<MapPoint> GetOriginals()
        {
            Tick();
            originals.Clear();
            if (level == null || level.checkpoints == null) return originals;
            for (int i = 0; i < level.checkpoints.Length; i++)
            {
                Transform point = level.checkpoints[i];
                if (point != null) originals.Add(new MapPoint { id = -i - 1, kind = MapPointKind.Original,
                    name = "原版存档 " + (i + 1), position = point.position, yaw = point.eulerAngles.y });
            }
            return originals;
        }

        internal static bool IsActive(MapPoint point)
        {
            return point.kind == MapPointKind.Checkpoint ? point.id == ActiveId
                : point.kind == MapPointKind.Original && ActiveId == 0 && Game.instance != null && -point.id - 1 == Game.instance.currentCheckpointNumber;
        }

        internal static bool ValidPosition(Vector3 position)
        {
            return Finite(position.x) && Finite(position.y) && Finite(position.z)
                && Math.Abs(position.x) <= 1000000f && Math.Abs(position.y) <= 1000000f && Math.Abs(position.z) <= 1000000f;
        }

        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static string Coordinates(Vector3 position) => string.Format(CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###}", position.x, position.y, position.z);

        internal static bool TryCoordinates(string[] parts, int start, Vector3 origin, out Vector3 result)
        {
            result = Vector3.zero;
            if (parts.Length != start + 3) return false;
            float[] values = { origin.x, origin.y, origin.z };
            for (int i = 0; i < 3; i++)
            {
                string token = parts[start + i];
                bool relative = token.StartsWith("~", StringComparison.Ordinal);
                string number = relative ? token.Substring(1) : token;
                float value = 0f;
                if ((number.Length == 0 && !relative) || (number.Length != 0 && !float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value))) return false;
                values[i] = relative ? values[i] + value : value;
                if (!Finite(values[i])) return false;
            }
            result = new Vector3(values[0], values[1], values[2]);
            return ValidPosition(result);
        }

        internal static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 32 && !name.Any(char.IsControl);

        internal static MapPoint FindWarp(string name) => Points.Find(p => p.kind == MapPointKind.Warp && string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase));

        private static string AllocateName(MapPointKind kind)
        {
            string prefix = kind == MapPointKind.Warp ? "warp" : "存档点";
            int number = 1;
            while (Points.Any(p => p.kind == kind && string.Equals(p.name, prefix + number, StringComparison.OrdinalIgnoreCase))) number++;
            return prefix + number;
        }

        internal static bool Add(MapPointKind kind, string name, ref Vector3 position, float yaw, out string result)
        {
            Tick();
            if (!CanManage) { result = "只有房主可以创建公共点。"; return false; }
            name = (name ?? "").Trim();
            if (name.Length == 0) name = AllocateName(kind);
            if (!ValidName(name) || !ValidPosition(position) || !Finite(yaw) || kind == MapPointKind.Original)
            { result = "名称需为 1～32 个字符，坐标必须是有效数字。"; return false; }
            if (Points.Any(p => p.kind == kind && string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase)))
            { result = "同名点已存在，请更换名称或先删除旧点。"; return false; }
            if (Points.Count >= MaxPoints) { result = "本局最多创建 " + MaxPoints + " 个公共点。"; return false; }
            var point = new MapPoint { id = nextId++, kind = kind, name = name, position = position, yaw = yaw };
            Points.Add(point);
            if (kind == MapPointKind.Checkpoint) CreateTrigger(point);
            Broadcast();
            result = "已创建 " + name + "（仅本局有效）。";
            return true;
        }

        internal static bool Rename(MapPoint point, string name, out string result)
        {
            name = (name ?? "").Trim();
            if (!CanManage || !Points.Contains(point)) { result = "只有房主可以修改本局公共点。"; return false; }
            if (!ValidName(name) || Points.Any(p => p != point && p.kind == point.kind && string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase)))
            { result = "名称无效或已有同名点。"; return false; }
            point.name = name;
            Broadcast(); result = "已改名为 " + name; return true;
        }

        internal static bool Delete(MapPoint point, out string result)
        {
            if (!CanManage || !Points.Remove(point)) { result = "只有房主可以删除本局公共点。"; return false; }
            if (triggers.TryGetValue(point.id, out GameObject trigger))
            { trigger.SetActive(false); UnityEngine.Object.Destroy(trigger); triggers.Remove(point.id); }
            if (point.id == ActiveId) ActiveId = 0;
            Broadcast(); result = "已删除 " + point.name; return true;
        }

        private static void CreateTrigger(MapPoint point)
        {
            var obj = new GameObject("YxModCheckpoint_" + point.id);
            obj.transform.position = point.position;
            var collider = obj.AddComponent<SphereCollider>(); collider.isTrigger = true; collider.radius = TriggerRadius;
            var body = obj.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            obj.AddComponent<SessionCheckpointTrigger>().pointId = point.id;
            triggers.Add(point.id, obj);
        }

        internal static void Touch(int id, Human human)
        {
            if (!IsAuthority || human == null || IsTeleporting(human) || Game.instance == null || Game.instance.state != GameState.PlayingLevel) return;
            MapPoint point = Points.Find(p => p.id == id && p.kind == MapPointKind.Checkpoint);
            if (point == null || point.id <= highestCheckpoint) return;
            Activate(point, out _);
        }

        internal static bool IsTeleporting(Human human) => human != null && teleports.ContainsKey(human);

        internal static void BeginTeleport(Human human)
        {
            teleports.TryGetValue(human, out int count); teleports[human] = count + 1;
        }

        internal static void EndTeleport(Human human)
        {
            if (!teleports.TryGetValue(human, out int count)) return;
            if (count > 1) teleports[human] = count - 1;
            else teleports.Remove(human);
        }

        internal static bool Activate(MapPoint point, out string result)
        {
            if (!CanManage || Game.instance == null) { result = "只有房主可以激活存档点。"; return false; }
            if (point.kind == MapPointKind.Warp || (point.kind == MapPointKind.Checkpoint && !Points.Contains(point)))
            { result = "存档点已不存在。"; return false; }
            if (point.kind == MapPointKind.Original)
            {
                int index = -point.id - 1;
                if (index < 0 || index >= level.checkpoints.Length) { result = "存档点已不存在。"; return false; }
                ActiveId = 0;
                Game.instance.currentCheckpointNumber = index;
                Game.instance.currentCheckpointSubObjectives = 0;
                if (NetGame.isServer) NetSceneManager.EnterCheckpoint(index, 0);
            }
            else
            {
                ActiveId = point.id;
                highestCheckpoint = point.id;
                anchorCheckpoint = Game.instance.currentCheckpointNumber;
                anchorSubObjectives = Game.instance.currentCheckpointSubObjectives;
                if (spawn == null) spawn = new GameObject("YxModCustomSpawn").transform;
                spawn.position = point.position;
                spawn.rotation = Quaternion.Euler(0f, point.yaw, 0f);
            }
            Broadcast();
            result = "已保存：" + point.name;
            Chat.TiShi(result);
            return true;
        }

        internal static void OnOriginalSaveChanged()
        {
            if (!IsAuthority || ActiveId == 0 || Game.instance == null) return;
            if (Game.instance.currentCheckpointNumber == anchorCheckpoint && Game.instance.currentCheckpointSubObjectives == anchorSubObjectives) return;
            ActiveId = 0;
            Broadcast();
        }

        internal static void CancelActive()
        {
            if (ActiveId == 0) return;
            ActiveId = 0;
            Broadcast();
        }

        internal static Transform GetSpawn(Level current, int checkpoint)
        {
            return IsAuthority && current == level && ActiveId != 0 && spawn != null && checkpoint == anchorCheckpoint
                && Game.instance != null && Game.instance.currentCheckpointSubObjectives == anchorSubObjectives ? spawn : null;
        }

        internal static void SendSnapshot(NetHost host)
        {
            if (!NetGame.isServer) return;
            Tick();
            Chat.SendYxModMsgServer(host, Chat.YxModMsgStr("mappointcaps"), "1");
            Chat.SendYxModMsgServer(host, Chat.YxModMsgStr("mappointlist"), Encode((int)NetGame.currentLevelInstanceID, ActiveId, Points));
        }

        internal static void Broadcast()
        {
            if (!NetGame.isServer || NetGame.instance == null) return;
            foreach (NetHost host in NetGame.instance.readyclients)
                if (host.players.Any(p => p.human != null && p.human.GetExt().isClient)) SendSnapshot(host);
        }

        internal static string Encode(int instance, int active, IList<MapPoint> points)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)1); writer.Write(instance); writer.Write(active); writer.Write(points.Count);
                foreach (MapPoint point in points)
                {
                    writer.Write(point.id); writer.Write((byte)point.kind); writer.Write(point.name);
                    writer.Write(point.position.x); writer.Write(point.position.y); writer.Write(point.position.z); writer.Write(point.yaw);
                }
                writer.Flush(); return Convert.ToBase64String(stream.ToArray());
            }
        }

        internal static bool TryDecode(string payload, int expectedInstance, out int active, out List<MapPoint> points)
        {
            active = 0; points = null;
            if (string.IsNullOrEmpty(payload) || payload.Length > 16384) return false;
            try
            {
                using (var stream = new MemoryStream(Convert.FromBase64String(payload)))
                using (var reader = new BinaryReader(stream))
                {
                    if (reader.ReadByte() != 1 || reader.ReadInt32() != expectedInstance) return false;
                    int selected = reader.ReadInt32(), count = reader.ReadInt32();
                    if (count < 0 || count > MaxPoints) return false;
                    var rows = new List<MapPoint>(count);
                    for (int i = 0; i < count; i++)
                    {
                        var point = new MapPoint { id = reader.ReadInt32(), kind = (MapPointKind)reader.ReadByte(), name = reader.ReadString(),
                            position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()), yaw = reader.ReadSingle() };
                        if (point.id <= 0 || rows.Any(p => p.id == point.id) || (point.kind != MapPointKind.Warp && point.kind != MapPointKind.Checkpoint)
                            || !ValidName(point.name) || !ValidPosition(point.position) || !Finite(point.yaw)) return false;
                        rows.Add(point);
                    }
                    if (stream.Position != stream.Length || (selected != 0 && !rows.Any(p => p.id == selected && p.kind == MapPointKind.Checkpoint))) return false;
                    active = selected; points = rows; return true;
                }
            }
            catch (FormatException) { return false; }
            catch (IOException) { return false; }
            catch (ArgumentException) { return false; }
        }

        internal static void ReceiveSnapshot(string payload)
        {
            if (!NetGame.isClient || IsAuthority) return;
            EnsureSession();
            if (level == null) return;
            if (!TryDecode(payload, (int)NetGame.currentLevelInstanceID, out int active, out List<MapPoint> rows)) return;
            Points.Clear(); Points.AddRange(rows); ActiveId = active;
            requestPending = false;
        }
    }

    internal sealed class SessionCheckpointTrigger : MonoBehaviour
    {
        internal int pointId;
        private void OnTriggerEnter(Collider other) => SessionMapPoints.Touch(pointId, other.GetComponentInParent<Human>());
    }

    [HarmonyPatch]
    internal static class SessionMapPointPatches
    {
        // 原版 GetCheckpointTransform 只有一条数组读取，Mono 会内联它。
        // 直接替换 Respawn 内的调用，确保已编译过的重生流程也确实使用自定义点。
        [HarmonyTranspiler, HarmonyPatch(typeof(Game), nameof(Game.Respawn))]
        private static IEnumerable<CodeInstruction> Respawn(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(Level), nameof(Level.GetCheckpointTransform));
            var replacement = AccessTools.Method(typeof(SessionMapPointPatches), nameof(ResolveSpawn));
            bool replaced = false;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(original)) { instruction.opcode = OpCodes.Call; instruction.operand = replacement; replaced = true; }
                yield return instruction;
            }
            if (!replaced) throw new InvalidOperationException("未找到 Game.Respawn 的存档位置读取调用。");
        }

        private static Transform ResolveSpawn(Level current, int checkpoint) => SessionMapPoints.GetSpawn(current, checkpoint) ?? current.GetCheckpointTransform(checkpoint);

        [HarmonyPostfix, HarmonyPatch(typeof(Game), nameof(Game.EnterCheckpoint))]
        private static void Saved() => SessionMapPoints.OnOriginalSaveChanged();

        [HarmonyPrefix, HarmonyPatch(typeof(Game), nameof(Game.RestartCheckpoint), new[] { typeof(int), typeof(int) })]
        private static void RestartCheckpoint(Game __instance, int __0, int __1)
        {
            if (Game.currentLevel == null || Game.currentLevel.respawnLocked) return;
            // 显式切换原版关卡时恢复原版出生点；正常重载当前存档仍使用自定义点。
            if (__instance.currentCheckpointNumber != __0 || __instance.currentCheckpointSubObjectives != __1)
                SessionMapPoints.CancelActive();
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Game), nameof(Game.RestartLevel))]
        private static void Restart()
        {
            if (Game.currentLevel != null && !Game.currentLevel.respawnLocked) { SessionMapPoints.Clear(); SessionMapPoints.Broadcast(); }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Game), nameof(Game.BeforeLoad))]
        private static void BeforeLoad() => SessionMapPoints.Clear();
    }
}
