using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using I2.Loc;
using HumanAPI;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    // yxPS is a private ancillary PNG chunk. The payload uses little-endian numbers.
    internal sealed class ScreenshotPose
    {
        private const string Chunk = "yxPS";
        private const int BoneCount = 16;
        internal const string DefaultBody = "builtin:HumanDefaultBody";
        internal Matrix4x4 Projection;
        internal bool HasMapInfo;
        internal Vector3 CameraPosition;
        internal Quaternion CameraRotation;
        internal WorkshopItemSource MapSource;
        internal int LevelNumber = -1;
        internal ulong WorkshopId;
        internal string MapTitle;
        internal long CaptureUnixSeconds;
        private const ushort HasWorldFrame = 0x8000;
        private const ushort HasCaption = 0x4000;
        internal readonly List<Player> Players = new List<Player>();

        internal sealed class Player
        {
            internal ulong SteamId;
            internal float BallScale; // Zero for photos recorded before ball scale was captured.
            internal string LegacyName;
            internal readonly string[] Models = new string[4];
            internal readonly Vector3[] Positions = new Vector3[BoneCount];
            internal readonly Quaternion[] Rotations = new Quaternion[BoneCount];
            internal readonly Vector3[] Scales = new Vector3[BoneCount];
        }

        internal static Transform[] Bones(Ragdoll r) => new[] {
            r.partHips.transform, r.partWaist.transform, r.partChest.transform, r.partHead.transform,
            r.partLeftArm.transform, r.partLeftForearm.transform, r.partLeftHand.transform,
            r.partRightArm.transform, r.partRightForearm.transform, r.partRightHand.transform,
            r.partLeftThigh.transform, r.partLeftLeg.transform, r.partLeftFoot.transform,
            r.partRightThigh.transform, r.partRightLeg.transform, r.partRightFoot.transform };

        internal static byte[] TryCapture(Camera camera)
        {
            try
            {
                var shot = new ScreenshotPose();
                var origin = camera.transform.position;
                var rotation = camera.transform.rotation;
                shot.CameraPosition = origin;
                shot.CameraRotation = rotation;
                shot.HasMapInfo = true;
                shot.CaptureMap();
                shot.CaptureUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                shot.MapTitle = shot.ResolveMapTitle();
                var cameraFrame = Matrix4x4.TRS(origin, rotation, Vector3.one);
                shot.Projection = camera.projectionMatrix * camera.worldToCameraMatrix * cameraFrame
                    * Matrix4x4.Scale(new Vector3(1, 1, -1));
                var planes = GeometryUtility.CalculateFrustumPlanes(camera);
                foreach (var human in Human.all)
                {
                    if (human == null || human.ragdoll == null || human.ragdoll.partHips == null) continue;
                    bool inFrame = human.ragdoll.GetComponentsInChildren<Renderer>().Any(r => r.enabled
                        && (camera.cullingMask & (1 << r.gameObject.layer)) != 0
                        && GeometryUtility.TestPlanesAABB(planes, r.bounds));
                    if (!inFrame) continue;
                    var bodyScale = human.GetComponent<BodyScaleVisual>();
                    ulong.TryParse(PausePlayerList.ResolveSteamId(human, human.player?.skinUserId), out ulong steamId);
                    shot.Players.Add(Sample(human.ragdoll, human.player?.customization?.preset,
                        steamId, origin, Quaternion.Inverse(rotation), bodyScale));
                }
                return shot.Encode();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod] 截图已跳过姿势记录：" + ex.Message);
                return null;
            }
        }

        private void CaptureMap()
        {
            if (App.state == AppSate.ServerLobby || App.state == AppSate.ClientLobby)
            {
                ulong lobby = Game.multiplayerLobbyLevel;
                bool workshop = lobby > 32 && lobby != ulong.MaxValue;
                MapSource = workshop ? WorkshopItemSource.SubscriptionLobbies : WorkshopItemSource.BuiltInLobbies;
                if (workshop)
                {
                    WorkshopId = lobby;
                    string lobbyTitle = NetGame.instance?.lobbyTitle;
                    if (!string.IsNullOrWhiteSpace(lobbyTitle) && !char.IsControl(lobbyTitle[0])) MapTitle = lobbyTitle;
                }
                else if (lobby <= 32) LevelNumber = (int)lobby;
                return;
            }
            var game = Game.instance;
            MapSource = WorkshopItemSource.NotSpecified;
            if (game == null || Game.currentLevel == null) return;
            MapSource = game.currentLevelType;
            MapTitle = game.workshopLevel?.title;
            if (MapSource == WorkshopItemSource.BuiltIn || MapSource == WorkshopItemSource.EditorPick)
                LevelNumber = game.currentLevelNumber;
            if (MapSource == WorkshopItemSource.Subscription || MapSource == WorkshopItemSource.LocalWorkshop)
                WorkshopId = game.workshopLevel?.workshopId ?? 0UL;
        }

        internal string ResolveMapTitle()
        {
            if (!string.IsNullOrWhiteSpace(MapTitle)) return DisplayTitle(MapTitle);
            if (!HasMapInfo) return null;
            var repository = WorkshopRepository.instance;
            if (WorkshopId != 0)
                return repository?.levelRepo.FirstOrDefault(m => m.workshopId == WorkshopId)?.title;
            if (LevelNumber < 0 || repository == null) return null;
            string path;
            switch (MapSource)
            {
                case WorkshopItemSource.BuiltIn:
                    path = "builtin:" + LevelNumber;
                    if (repository.levelRepo.GetItem(path) == null) repository.LoadBuiltinLevels();
                    string builtin = repository.levelRepo.GetItem(path)?.title;
                    if (!string.IsNullOrWhiteSpace(builtin)) return DisplayTitle(builtin);
                    var levels = Game.instance?.levels;
                    if (levels != null && LevelNumber < levels.Length)
                    {
                        string key = "LEVEL/" + levels[LevelNumber];
                        string title = ScriptLocalization.Get(key);
                        if (!string.IsNullOrWhiteSpace(title) && title != key) return title;
                    }
                    break;
                case WorkshopItemSource.EditorPick:
                    path = "editorpick:" + LevelNumber;
                    if (repository.levelRepo.GetItem(path) == null) repository.LoadEditorPickLevels();
                    break;
                case WorkshopItemSource.BuiltInLobbies:
                    path = "builtinlobby:" + LevelNumber;
                    if (repository.levelRepo.GetItem(path) == null) repository.LoadBuiltinLevels(true);
                    break;
                default: return null;
            }
            return DisplayTitle(repository.levelRepo.GetItem(path)?.title);
        }

        private string DisplayTitle(string title)
        {
            if (title == null) return null;
            if ((MapSource == WorkshopItemSource.BuiltIn || MapSource == WorkshopItemSource.EditorPick)
                && title.StartsWith("LEVEL/", StringComparison.Ordinal)) return title.Substring(6);
            if (MapSource == WorkshopItemSource.BuiltInLobbies && title.StartsWith("LOBBY/", StringComparison.Ordinal))
                return title.Substring(6);
            return title;
        }

        internal static Player Sample(Ragdoll ragdoll, RagdollPresetMetadata skin, ulong steamId,
            Vector3 origin, Quaternion inverseView, BodyScaleVisual visual)
        {
            var player = new Player { SteamId = steamId, BallScale = ragdoll.partBall.transform.localScale.x };
            var parts = new[] { skin?.main, skin?.head, skin?.upperBody, skin?.lowerBody };
            for (int i = 0; i < parts.Length; i++)
                player.Models[i] = RagdollPresetPartMetadata.IsEmpty(parts[i]) ? "" : parts[i].modelPath;
            if (player.Models[0] == DefaultBody) player.Models[0] = "";
            var bones = Bones(ragdoll);
            for (int i = 0; i < bones.Length; i++)
            {
                var t = visual != null ? visual.RenderBone(bones[i]) : bones[i];
                player.Positions[i] = inverseView * (t.position - origin);
                player.Rotations[i] = inverseView * t.rotation;
                player.Scales[i] = t.lossyScale;
            }
            return player;
        }

        internal byte[] Encode()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write((byte)1);
            w.Write((ushort)(HasWorldFrame | HasCaption | checked((ushort)Players.Count)));
            WriteVector(w, CameraPosition);
            WriteRotation(w, CameraRotation);
            w.Write((byte)MapSource);
            w.Write(LevelNumber);
            w.Write(WorkshopId);
            w.Write(CaptureUnixSeconds);
            w.Write(MapTitle ?? string.Empty);
            if (Players.Count == 0) return stream.ToArray();
            for (int i = 0; i < 16; i++) w.Write(Projection[i]);
            foreach (var p in Players)
            {
                w.Write(p.SteamId);
                foreach (var model in p.Models) w.Write(model);
                var hip = p.Positions[0];
                WriteVector(w, hip);
                float extent = p.Positions.Max(v => (v - hip).magnitude);
                bool wide = extent > 32f;
                bool scaled = p.Scales.Any(s => (s - Vector3.one).sqrMagnitude > 0.000001f);
                // Bits 2..7 are ignored by earlier readers. The ball slider uses tenths from 0.1 to 5.
                int ball = p.BallScale >= 0.1f && p.BallScale <= 5f ? Mathf.RoundToInt(p.BallScale * 10f) : 0;
                w.Write((byte)((wide ? 1 : 0) | (scaled ? 2 : 0) | (ball << 2)));
                float step = wide ? extent / 32766f : 0.001f;
                if (wide) w.Write(step);
                for (int i = 0; i < BoneCount; i++)
                {
                    if (i > 0)
                    {
                        var d = (p.Positions[i] - hip) / step;
                        for (int k = 0; k < 3; k++) w.Write((short)Mathf.RoundToInt(d[k]));
                    }
                    WriteRotation(w, p.Rotations[i]);
                    if (scaled) WriteVector(w, p.Scales[i]);
                }
            }
            return stream.ToArray();
        }

        // The largest quaternion component is implicit. Two index bits + 3 x 15 bits.
        private const float RotationRange = 0.70710678f;
        internal static void WriteRotation(BinaryWriter w, Quaternion q)
        {
            int largest = 0;
            for (int i = 1; i < 4; i++)
                if (Mathf.Abs(q[i]) > Mathf.Abs(q[largest])) largest = i;
            ulong bits = (uint)largest;
            int shift = 2;
            for (int i = 0; i < 4; i++)
            {
                if (i == largest) continue;
                float v = q[largest] < 0 ? -q[i] : q[i];
                bits |= (ulong)Mathf.RoundToInt(Mathf.Clamp01(0.5f + v / (2f * RotationRange)) * 32767) << shift;
                shift += 15;
            }
            for (int i = 0; i < 6; i++) w.Write((byte)(bits >> (i * 8)));
        }

        internal static Quaternion ReadRotation(BinaryReader r)
        {
            ulong bits = 0;
            for (int i = 0; i < 6; i++) bits |= (ulong)r.ReadByte() << (i * 8);
            int largest = (int)(bits & 3);
            bits >>= 2;
            var q = new Quaternion();
            float sum = 0;
            for (int i = 0; i < 4; i++)
            {
                if (i == largest) continue;
                q[i] = (((bits & 32767) / 32767f) * 2f - 1f) * RotationRange;
                sum += q[i] * q[i];
                bits >>= 15;
            }
            q[largest] = Mathf.Sqrt(Mathf.Max(0, 1f - sum));
            return q;
        }

        private static void WriteVector(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        private static float ReadFloat(BinaryReader r)
        {
            float value = r.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("姿势数值无效");
            return value;
        }
        private static Vector3 ReadVector(BinaryReader r) => new Vector3(ReadFloat(r), ReadFloat(r), ReadFloat(r));

        internal static void WritePng(Stream output, byte[] png, byte[] payload)
        {
            if (payload == null) { output.Write(png, 0, png.Length); return; }
            int end = png.Length - 12; // Unity's encoded PNG ends with the empty IEND chunk.
            output.Write(png, 0, end);
            PanoramaScreenshot.WritePngChunk(output, Chunk, payload, 0, payload.Length);
            output.Write(png, end, 12);
        }

        private static uint ReadBigEndian(BinaryReader r) =>
            ((uint)r.ReadByte() << 24) | ((uint)r.ReadByte() << 16) | ((uint)r.ReadByte() << 8) | r.ReadByte();

        internal static ScreenshotPose ReadPng(byte[] png)
        {
            using var stream = new MemoryStream(png, false);
            return ReadPng(stream);
        }

        internal static ScreenshotPose ReadPng(Stream input)
        {
            using var reader = new BinaryReader(input, System.Text.Encoding.UTF8, true);
            if (input.Length < 8 || reader.ReadUInt64() != 0x0a1a0a0d474e5089UL) return null;
            while (input.Length - input.Position >= 12)
            {
                uint size = ReadBigEndian(reader);
                uint type = ReadBigEndian(reader);
                if (size > input.Length - input.Position - 4) throw new InvalidDataException("PNG 数据块长度无效");
                if (type == 0x49454e44) return null; // IEND
                if (type != 0x79785053) // Skip compressed pixels without decoding or reading them.
                {
                    input.Seek((long)size + 4, SeekOrigin.Current);
                    continue;
                }
                if (size > 1024 * 1024) throw new InvalidDataException("姿势数据过大");
                byte[] data = reader.ReadBytes((int)size);
                uint crc = PanoramaScreenshot.UpdateCrc(uint.MaxValue, System.Text.Encoding.ASCII.GetBytes(Chunk), 0, 4);
                if ((PanoramaScreenshot.UpdateCrc(crc, data, 0, data.Length) ^ uint.MaxValue) != ReadBigEndian(reader))
                    throw new InvalidDataException("姿势数据校验失败");
                return Decode(data);
            }
            return null;
        }

        internal static ScreenshotPose Decode(byte[] data)
        {
            using var stream = new MemoryStream(data, false);
            using var r = new BinaryReader(stream);
            if (r.ReadByte() != 1) throw new InvalidDataException("不支持的姿势版本");
            int count = r.ReadUInt16();
            bool hasWorldFrame = (count & HasWorldFrame) != 0;
            bool hasCaption = (count & HasCaption) != 0;
            count &= ~(HasWorldFrame | HasCaption);
            if (count > 256) throw new InvalidDataException("玩家数量超出范围");
            var shot = new ScreenshotPose();
            if (hasWorldFrame)
            {
                shot.HasMapInfo = true;
                shot.CameraPosition = ReadVector(r);
                shot.CameraRotation = ReadRotation(r);
                shot.MapSource = (WorkshopItemSource)r.ReadByte();
                shot.LevelNumber = r.ReadInt32();
                shot.WorkshopId = r.ReadUInt64();
            }
            if (hasCaption)
            {
                shot.CaptureUnixSeconds = r.ReadInt64();
                if (shot.CaptureUnixSeconds < 0 || shot.CaptureUnixSeconds > 253402300799L)
                    throw new InvalidDataException("拍摄时间无效");
                shot.MapTitle = r.ReadString();
            }
            if (count != 0)
                for (int k = 0; k < 16; k++) shot.Projection[k] = ReadFloat(r);
            for (int j = 0; j < count; j++)
            {
                var p = new Player();
                if (hasWorldFrame) p.SteamId = r.ReadUInt64();
                else p.LegacyName = r.ReadString();
                for (int k = 0; k < 4; k++) p.Models[k] = r.ReadString();
                Vector3 hip = ReadVector(r);
                int flags = r.ReadByte();
                p.BallScale = (flags >> 2) <= 50 ? (flags >> 2) / 10f : 0f;
                float step = (flags & 1) != 0 ? ReadFloat(r) : 0.001f;
                for (int k = 0; k < BoneCount; k++)
                {
                    p.Positions[k] = k == 0 ? hip : hip + new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) * step;
                    p.Rotations[k] = ReadRotation(r);
                    p.Scales[k] = (flags & 2) != 0 ? ReadVector(r) : Vector3.one;
                }
                shot.Players.Add(p);
            }
            if (stream.Position != stream.Length) throw new InvalidDataException("姿势长度不匹配");
            return shot;
        }
    }
}
