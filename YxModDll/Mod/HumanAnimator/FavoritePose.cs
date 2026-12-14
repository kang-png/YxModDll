using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace YxModDll.Mod.HumanAnimator
{
    internal sealed class FavoritePose
    {
        internal const int FrameBytes = 12 * (int)BoneId.Count;
        internal static readonly List<FavoritePose> Items = new List<FavoritePose>();
        private const int ScaleCount = 7;
        private const int ScaledFileBytes = FrameBytes + ScaleCount * sizeof(ushort);
        private static readonly BoneId[] ScaleBones = { BoneId.Head, BoneId.Waist, BoneId.LeftArm, BoneId.RightArm, BoneId.LeftThigh, BoneId.RightThigh };
        internal float[] Scales { get; private set; }
        private static string Folder => Path.Combine(Path.GetDirectoryName(Application.dataPath), "YxMod", "Poses");
        private int id;
        internal string Name => "姿势 " + id;
        internal byte[] Data { get; private set; }

        internal static void Refresh()
        {
            Items.Clear();
            try
            {
                if (!Directory.Exists(Folder)) return;
                foreach (var file in new DirectoryInfo(Folder).GetFiles("*.pose"))
                {
                    if ((file.Length != FrameBytes && file.Length != ScaledFileBytes) || !int.TryParse(Path.GetFileNameWithoutExtension(file.Name),
                        NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1 || file.Name != number + ".pose") continue;
                    var data = File.ReadAllBytes(file.FullName);
                    var item = ReadFile(number, data);
                    if (item != null) Items.Add(item);
                }
                Items.Sort((a, b) => a.id.CompareTo(b.id));
            }
            catch (Exception ex) { Debug.LogWarning("[YxMod] 读取收藏姿势失败：" + ex.Message); }
        }

        internal static string Save(ScreenshotPose photo, ScreenshotPose.Player person)
        {
            try
            {
                var view = photo.HasMapInfo ? photo.CameraRotation : Quaternion.identity;
                var side = view * (person.Positions[(int)BoneId.RightThigh] - person.Positions[(int)BoneId.LeftThigh]);
                var forward = Vector3.Cross(side, Vector3.up);
                if (forward.sqrMagnitude < 0.0001f)
                    forward = Vector3.ProjectOnPlane(view * person.Rotations[0] * Vector3.forward, Vector3.up);
                var basis = forward.sqrMagnitude > 0.0001f ? Quaternion.Inverse(Quaternion.LookRotation(forward)) * view : view;
                var offsets = person.Positions.Select(p => basis * (p - person.Positions[0])).ToArray();
                float minY = offsets.Min(v => v.y);
                float floor = minY - 0.08f;
                // The released host bounds its 192-byte motion frame to four metres.
                // For an oversized avatar, retain the existing hip-normalized frame if it fits.
                float unit = offsets.Any(v => (v - Vector3.up * floor).sqrMagnitude > 16f)
                    ? Mathf.Max(1f, Mathf.Abs(person.Scales[0].y)) : 1f;
                floor = minY / unit - 0.08f;
                using var stream = new MemoryStream();
                using var writer = new BinaryWriter(stream);
                for (int i = 0; i < offsets.Length; i++)
                {
                    Vector3 pos = offsets[i] / unit - Vector3.up * floor;
                    if (!(pos.sqrMagnitude <= 16f)) return "这个姿势超出角色可播放的尺寸";
                    writer.Write((short)Mathf.RoundToInt(pos.x * 1000));
                    writer.Write((short)Mathf.RoundToInt(pos.y * 1000));
                    writer.Write((short)Mathf.RoundToInt(pos.z * 1000));
                    ScreenshotPose.WriteRotation(writer, basis * person.Rotations[i]);
                }
                // Keep the old motion packet intact; only the local file carries these extra fields.
                var actor = Human.Localplayer;
                if (actor == null || actor.ragdoll == null) return "角色骨架尚未加载";
                var bones = ScreenshotPose.Bones(actor.ragdoll);
                float ballScale = person.BallScale;
                foreach (var bone in ScaleBones)
                {
                    int index = (int)bone;
                    // The photo stores world scale, the existing body-scale protocol expects local scale.
                    float value = person.Scales[index].x;
                    for (var parent = bones[index].parent; parent != null; parent = parent.parent)
                    {
                        int ancestor = Array.IndexOf(bones, parent);
                        if (ancestor < 0) continue;
                        value /= person.Scales[ancestor].x;
                        break;
                    }
                    if (!(value >= 0.099f && value <= 5.001f)) return "照片中的体型超出当前缩放范围";
                    writer.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(value * 1000f), 100, 5000));
                    if (bone == BoneId.Waist && ballScale == 0 &&
                        bones[(int)BoneId.Hips].IsChildOf(actor.ragdoll.partBall.transform))
                    {
                        // Older photos include the ball's inherited scale in the hips.
                        float inferred = person.Scales[(int)BoneId.Hips].x / value;
                        if (inferred >= 0.099f && inferred <= 5.001f)
                            ballScale = Mathf.Clamp(inferred, 0.1f, 5f);
                    }
                }
                writer.Write((ushort)Mathf.RoundToInt(ballScale * 1000f));
                byte[] bytes = stream.ToArray();
                var item = ReadFile(0, bytes);
                if (item == null) return "姿势数据无效";
                Refresh();
                var duplicate = Items.Find(p => p.Scales != null && p.Data.SequenceEqual(item.Data) && p.Scales.SequenceEqual(item.Scales));
                if (duplicate != null) return "已收藏为" + duplicate.Name;
                Directory.CreateDirectory(Folder);
                int id = Items.Count == 0 ? 1 : checked(Items[Items.Count - 1].id + 1);
                while (File.Exists(Path.Combine(Folder, id + ".pose"))) id = checked(id + 1);
                string path = Path.Combine(Folder, id + ".pose");
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { File.WriteAllBytes(temp, bytes); File.Move(temp, path); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                item.id = id;
                Items.Add(item);
                return "已收藏姿势 " + id;
            }
            catch (Exception ex) { return "收藏失败：" + ex.GetBaseException().Message; }
        }

        private static FavoritePose ReadFile(int id, byte[] bytes)
        {
            if (bytes.Length != FrameBytes && bytes.Length != ScaledFileBytes) return null;
            byte[] motion = bytes;
            float[] scales = null;
            if (bytes.Length == ScaledFileBytes)
            {
                motion = new byte[FrameBytes];
                Array.Copy(bytes, motion, FrameBytes);
                scales = new float[ScaleCount];
                using var reader = new BinaryReader(new MemoryStream(bytes, FrameBytes, bytes.Length - FrameBytes));
                for (int i = 0; i < scales.Length; i++)
                {
                    int value = reader.ReadUInt16();
                    if (i == 6 && value == 0) continue;
                    if (value < 100 || value > 5000) return null;
                    scales[i] = value / 1000f;
                }
            }
            return Decode(motion) == null ? null : new FavoritePose { id = id, Data = motion, Scales = scales };
        }

        internal string Delete()
        {
            try
            {
                File.Delete(Path.Combine(Folder, id + ".pose"));
                Items.Remove(this);
                return "已删除" + Name;
            }
            catch (Exception ex) { return "删除失败：" + ex.GetBaseException().Message; }
        }

        internal static BoneFrameData[] Decode(byte[] data, int start = 0)
        {
            if (data == null || start < 0 || data.Length - start != FrameBytes) return null;
            using var reader = new BinaryReader(new MemoryStream(data, start, FrameBytes, false));
            var frame = new BoneFrameData[(int)BoneId.Count];
            for (int i = 0; i < frame.Length; i++)
            {
                var pos = new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) / 1000f;
                var rot = ScreenshotPose.ReadRotation(reader);
                if (pos.sqrMagnitude > 16.01f || pos.y < 0 || Mathf.Abs(Quaternion.Dot(rot, rot) - 1) > 0.001f) return null;
                if (i == 0 && (Mathf.Abs(pos.x) > 0.001f || Mathf.Abs(pos.z) > 0.001f)) return null;
                frame[i] = new BoneFrameData { Bone = (BoneId)i, Position = pos, Rotation = rot };
            }
            return frame;
        }
    }
}
