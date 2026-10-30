using Multiplayer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using YxModDll.Mod.Features;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    internal static class ItemPendantMenu
    {
        [Serializable, Obfuscation(Exclude = true, ApplyToMembers = true)]
        internal sealed class Row
        {
            public int id;
            public bool player;
            public string name, avatar;
            public uint humanId, scope, scene;
            [NonSerialized] public Rigidbody source;
        }

        [Serializable, Obfuscation(Exclude = true, ApplyToMembers = true)]
        internal sealed class SnapshotData
        {
            public uint owner;
            public Row[] rows;
        }

        private static readonly ReplayWheelGesture gesture = new ReplayWheelGesture();
        private static readonly float[] hover = new float[9];
        private static Row[] rows = Array.Empty<Row>(), remoteRows = Array.Empty<Row>();
        private static Human owner;
        private static KuaiJieJian_Type key;
        private static int page, closedFrame;
        private static float openedAt;
        private static bool suppressInput, loading;
        private static NetHost capabilityServer;
        private static bool serverSupportsMenu;
        private static GUIStyle nameStyle, titleStyle, hintStyle;
        internal static bool IsOpen => gesture.Visible;
        internal static bool BlockGameplayInput => IsOpen || suppressInput;
        internal static bool ServerSupportsMenu => NetGame.isClient && NetGame.instance != null && NetGame.instance.server != null
            && capabilityServer == NetGame.instance.server && serverSupportsMenu;

        internal static void SetServerCapability(bool supported)
        {
            capabilityServer = NetGame.instance != null ? NetGame.instance.server : null;
            serverSupportsMenu = supported;
            if (!supported) { Close(); remoteRows = Array.Empty<Row>(); }
        }
        private static float Scale => Mathf.Min(1f, (UI.GuiScreenWidth - 24) / 560f, (UI.GuiScreenHeight - 24) / 670f);
        private static Vector2 Center => new Vector2(UI.GuiScreenWidth / 2, UI.GuiScreenHeight / 2 - 15 * Scale);
        private static Vector2 Pointer => (UI.ScreenToGuiPoint(Input.mousePosition) - Center) / Scale;

        internal static SnapshotData Snapshot(Human human)
        {
            HumanStateExt ext;
            var items = HumanStateExtHelper.TryGetExt(human, out ext) ? ext.wutiGuajian : new List<WuTiGuaJian.Attachment>();
            return new SnapshotData {
                owner = human.player != null ? human.player.netId : 0,
                rows = items.Where(item => item.body != null).Select(item => {
                    Human player = item.human;
                    NetIdentity identity = item.body.GetComponent<NetIdentity>();
                    NetScope scope = identity != null ? identity.GetComponentInParent<NetScope>() : null;
                    string name = player != null && player.player != null && player.player.host != null
                        ? player.player.host.name + (player.player.localCoopIndex > 0 ? " ·分身" + player.player.localCoopIndex : "")
                        : item.body.name;
                    return new Row { id = item.id, player = player != null, name = CleanName(name), source = item.body,
                        humanId = player != null && player.player != null ? player.player.netId : 0,
                        avatar = player != null && player.player != null ? PausePlayerList.ResolveSteamId(player, player.player.skinUserId) : "",
                        scope = scope != null ? scope.netId : 0, scene = identity != null ? identity.sceneId : 0 };
                }).ToArray()
            };
        }

        internal static string CleanName(string name)
        {
            name = (name ?? "").Replace("(Clone)", "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (name.Length == 0) return "未命名物体";
            return name.Length > 80 ? name.Substring(0, 80) : name;
        }

        // Unity 2017 JsonUtility silently drops arrays of external nested DTO types.
        // An explicit wire format also keeps engine references out of network messages.
        internal static string Encode(SnapshotData data)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)1); writer.Write(data.owner);
                Row[] entries = data.rows ?? Array.Empty<Row>(); writer.Write(entries.Length);
                foreach (var row in entries)
                {
                    writer.Write(row.id); writer.Write(row.player); writer.Write(row.name ?? ""); writer.Write(row.avatar ?? "");
                    writer.Write(row.humanId); writer.Write(row.scope); writer.Write(row.scene);
                }
                writer.Flush(); return Convert.ToBase64String(stream.ToArray());
            }
        }

        internal static SnapshotData Decode(string payload)
        {
            try
            {
                using (var stream = new MemoryStream(Convert.FromBase64String(payload)))
                using (var reader = new BinaryReader(stream))
                {
                    if (reader.ReadByte() != 1) return null;
                    var data = new SnapshotData { owner = reader.ReadUInt32() };
                    int count = reader.ReadInt32();
                    if (count < 0 || count > (stream.Length - stream.Position) / 19) return null;
                    data.rows = new Row[count];
                    for (int i = 0; i < count; i++)
                        data.rows[i] = new Row { id = reader.ReadInt32(), player = reader.ReadBoolean(), name = CleanName(reader.ReadString()), avatar = reader.ReadString(),
                            humanId = reader.ReadUInt32(), scope = reader.ReadUInt32(), scene = reader.ReadUInt32() };
                    return stream.Position == stream.Length ? data : null;
                }
            }
            catch (FormatException) { return null; }
            catch (IOException) { return null; }
        }

        internal static void ReceiveSnapshot(string payload)
        {
            if (!NetGame.isClient) return;
            SnapshotData data = Decode(payload);
            Human local = Human.Localplayer;
            if (data == null || local == null || local.player == null || data.owner != local.player.netId) return;
            SetServerCapability(true);
            remoteRows = (data.rows ?? Array.Empty<Row>()).Where(row => row != null && row.id > 0).ToArray();
            foreach (var row in remoteRows) row.name = CleanName(row.name);
            loading = false;
            // Keep an already displayed selection stable if another attachment disappears.
            if (IsOpen && rows.Length == 0) rows = remoteRows.ToArray();
        }

        internal static Rigidbody Resolve(Row row)
        {
            if (row.source != null) return row.source;
            if (row.humanId != 0)
            {
                Human human = Human.all.FirstOrDefault(h => h.player != null && h.player.netId == row.humanId);
                return row.source = human != null ? human.GetComponent<Rigidbody>() : null;
            }
            NetScope scope = NetScope.Find(row.scope);
            if (scope == null || row.scene == 0) return null;
            foreach (var identity in scope.GetComponentsInChildren<NetIdentity>(true))
                if (identity.sceneId == row.scene) return row.source = identity.GetComponent<Rigidbody>();
            return null;
        }

        internal static void Update()
        {
            bool held = key != null && HotKey.IsHotKeyHeld(key);
            if (suppressInput && Time.frameCount > closedFrame + 1 && !held && !Input.GetMouseButton(0) && !Input.GetMouseButton(1)) suppressInput = false;
            Human human = Human.Localplayer;
            if (owner != human)
            {
                Close(); owner = human; remoteRows = Array.Empty<Row>(); ItemPendantPreview.Clear();
            }
            bool allowed = Application.isFocused && Game.instance != null && human != null && human.ragdoll != null
                && FeatureManager.enableHotkeys && !NetChat.typing && !Shell.visible
                && MenuSystem.keyboardState == KeyboardState.None && MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.Inactive
                && !HotKeyEditor.BlockGameplayInput && !ReplayMenu.IsOpen && !MiniMap.IsWorldMapOpen && !FreeRoamCam.allowFreeRoam;
            if (!allowed || Input.GetKeyDown(KeyCode.Escape) || (IsOpen && Input.GetMouseButtonDown(1))) { Close(); return; }
            if (suppressInput) return;
            bool down = HotKey.Is(HotKey.WuPinGuaJian);
            if (NetGame.isClient && !ServerSupportsMenu)
            {
                // Older hosts understand only the original single-item M request.
                // Execute once on key-down; holding it must not open an empty wheel.
                Close(); key = null;
                if (down) WuTiGuaJian.SetWuTiGuaJian(human);
                return;
            }
            if (down)
            {
                key = HotKey.WuPinGuaJian.FirstOrDefault(binding => binding != null && HotKey.IsHotKeyHeld(binding));
                held = key != null;
                if (human.ragdoll.partLeftHand.sensor.grabObject != null)
                {
                    gesture.Cancel(); key = null; WuTiGuaJian.SetWuTiGuaJian(human); return;
                }
                if (NetGame.isClient) { loading = true; WuTiGuaJian.RequestAction(human, "list"); }
            }
            bool up = key != null && !held;
            if (IsOpen)
            {
                if (up)
                {
                    int index = IndexAt(Pointer, page, rows.Length);
                    int id = index >= 0 ? rows[index].id : 0;
                    Close(); key = null;
                    if (id > 0) Drop(id);
                    return;
                }
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (scroll != 0) ChangePage(scroll > 0 ? -1 : 1);
                PreparePreview();
                return;
            }
            if (!down && human.ragdoll.partLeftHand.sensor.grabObject != null) { gesture.Cancel(); key = null; return; }
            gesture.Update(down, up, held, allowed, false, Time.unscaledTime);
            if (gesture.Visible) Enter();
            else if (gesture.Tapped) { key = null; WuTiGuaJian.SetWuTiGuaJian(human); }
            else if (up) key = null;
        }

        private static void Enter()
        {
            rows = NetGame.isClient ? remoteRows.ToArray() : Snapshot(owner).rows;
            ItemPendantPreview.Retain(rows);
            page = 0; openedAt = Time.unscaledTime; Array.Clear(hover, 0, hover.Length);
            if (MenuSystem.instance != null) MenuSystem.instance.EnterMenuInputMode();
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        internal static int IndexAt(Vector2 pointer, int page, int count)
        {
            int slot = ReplayWheelGesture.SlotAt(pointer.x, pointer.y);
            int index = page * 9 + slot - 1;
            return slot > 0 && index >= 0 && index < count ? index : -1;
        }

        private static void ChangePage(int direction)
        {
            int pages = Math.Max(1, (rows.Length + 8) / 9);
            page = (page + direction + pages) % pages;
            Array.Clear(hover, 0, hover.Length);
        }

        private static void Drop(int id)
        {
            if (NetGame.isClient) WuTiGuaJian.RequestAction(owner, "drop|" + id);
            else WuTiGuaJian.Drop(owner, id);
        }

        private static void DropAll()
        {
            if (NetGame.isClient) WuTiGuaJian.RequestAction(owner, "all");
            else WuTiGuaJian.QuXiaoWuTiGuaJian(owner);
            Close();
        }

        internal static void Close()
        {
            bool open = IsOpen;
            gesture.Cancel();
            if (!open) return;
            suppressInput = true; closedFrame = Time.frameCount;
            if (MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.Inactive && !UI_Main.ShowShuBiao)
                MenuSystem.instance.ExitMenuInputMode();
        }

        private static void PreparePreview()
        {
            for (int index = page * 9; index < Math.Min(rows.Length, page * 9 + 9); index++)
                if (ItemPendantPreview.Prepare(rows[index])) break; // One model render per frame.
        }

        private static string Short(string value, int max) => value.Length <= max ? value : value.Substring(0, max - 1) + "…";
        private static void Label(float x, float y, float w, float h, string text, GUIStyle style)
        {
            GUI.Label(new Rect(x, y, w, h), text, style);
        }

        internal static void Draw()
        {
            if (!IsOpen) return;
            using (UI.BeginGuiScale())
            {
                UI.EnsureStyles();
                if (nameStyle == null)
                {
                    nameStyle = new GUIStyle(UI.styleChatNativeLabel()) { alignment = TextAnchor.MiddleCenter, fontSize = 15, fontStyle = FontStyle.Bold, richText = false, wordWrap = false, clipping = TextClipping.Clip };
                    titleStyle = new GUIStyle(nameStyle) { fontSize = 22 };
                    hintStyle = new GUIStyle(nameStyle) { fontSize = 12, fontStyle = FontStyle.Normal };
                }
                Matrix4x4 matrix = GUI.matrix; Color color = GUI.color; int depth = GUI.depth;
                GUI.depth = -110;
                GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(Center.x, Center.y, 0), Quaternion.identity, new Vector3(Scale, Scale, 1));
                try
                {
                    Vector2 pointer = Pointer;
                    int selected = IndexAt(pointer, page, rows.Length);
                    float appear = Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.14f);
                    ReplayMenu.DrawWheelChrome(pointer, appear, hover);
                    GUI.color = color * new Color(1, 1, 1, appear);
                    for (int slot = 0; slot < 9; slot++)
                    {
                        int index = page * 9 + slot;
                        if (index >= rows.Length) continue;
                        Row row = rows[index]; float angle = slot * 40 * Mathf.Deg2Rad;
                        float x = Mathf.Sin(angle) * (177 + hover[slot] * 3), y = -Mathf.Cos(angle) * (177 + hover[slot] * 3);
                        Texture2D icon = ItemPendantPreview.Get(row);
                        if (icon != null) GUI.DrawTexture(new Rect(x - 24, y - 38, 48, 48), icon, ScaleMode.ScaleToFit, true);
                        else Label(x - 26, y - 34, 52, 42, row.player ? "人" : "物", titleStyle);
                        Label(x - 56, y + 10, 112, 24, Short(row.name, 7), nameStyle);
                        Label(x - 30, y + 34, 60, 16, (index + 1).ToString("00"), hintStyle);
                    }
                    string chosen = selected >= 0 ? rows[selected].name : "选择挂件";
                    Label(-92, -76, 184, 25, "挂件轮盘", hintStyle);
                    Label(-94, -43, 188, 44, rows.Length == 0 ? (loading ? "正在读取…" : "暂无挂件") : Short(chosen, 7), titleStyle);
                    Label(-92, 5, 184, 24, "第 " + (page + 1) + " / " + Math.Max(1, (rows.Length + 8) / 9) + " 页", hintStyle);
                    string binding = HotKey.GetKeyName(HotKey.WuPinGuaJian);
                    Label(-92, 37, 184, 24, selected >= 0 ? "松开 " + binding + " 放下此项" : "指向挂件后松开 " + binding, hintStyle);
                    Label(-92, 65, 184, 24, "中心 / Esc 取消", hintStyle);
                    Label(-270, 263, 540, 30, selected >= 0 ? (selected + 1) + " · " + chosen : "短按 " + binding + " 放下最后一个  ·  滚轮翻页", hintStyle);
                    var rect = new Rect(-85, 307, 170, 38);
                    if (rows.Length > 0 && UI.ButtonAt(ref rect, "全部放下", false)) DropAll();
                    if (Event.current.isMouse || Event.current.type == EventType.ScrollWheel) Event.current.Use();
                }
                finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
            }
        }

        internal static void Release()
        {
            Close(); key = null; owner = null; rows = remoteRows = Array.Empty<Row>();
            capabilityServer = null; serverSupportsMenu = false;
            ItemPendantPreview.Clear();
        }
    }
}
