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
                    if (file.Length != FrameBytes || !int.TryParse(Path.GetFileNameWithoutExtension(file.Name),
                        NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1 || file.Name != number + ".pose") continue;
                    var data = File.ReadAllBytes(file.FullName);
                    if (Decode(data) != null) Items.Add(new FavoritePose { id = number, Data = data });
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
                // Remove the photographed avatar's uniform body scale before applying the frame to another player.
                float scale = Mathf.Abs(person.Scales[0].y);
                if (scale < 0.001f) scale = 1f;
                var offsets = person.Positions.Select(p => basis * (p - person.Positions[0]) / scale).ToArray();
                float floor = offsets.Min(v => v.y) - 0.08f;
                using var stream = new MemoryStream();
                using var writer = new BinaryWriter(stream);
                for (int i = 0; i < offsets.Length; i++)
                {
                    Vector3 pos = offsets[i] - Vector3.up * floor;
                    if (!(pos.sqrMagnitude <= 16f)) return "这个姿势超出角色可播放的尺寸";
                    writer.Write((short)Mathf.RoundToInt(pos.x * 1000));
                    writer.Write((short)Mathf.RoundToInt(pos.y * 1000));
                    writer.Write((short)Mathf.RoundToInt(pos.z * 1000));
                    ScreenshotPose.WriteRotation(writer, basis * person.Rotations[i]);
                }
                byte[] bytes = stream.ToArray();
                if (Decode(bytes) == null) return "姿势数据无效";
                Refresh();
                var duplicate = Items.Find(p => p.Data.SequenceEqual(bytes));
                if (duplicate != null) return "已收藏为" + duplicate.Name;
                Directory.CreateDirectory(Folder);
                int id = Items.Count == 0 ? 1 : checked(Items[Items.Count - 1].id + 1);
                while (File.Exists(Path.Combine(Folder, id + ".pose"))) id = checked(id + 1);
                string path = Path.Combine(Folder, id + ".pose");
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { File.WriteAllBytes(temp, bytes); File.Move(temp, path); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                Items.Add(new FavoritePose { id = id, Data = bytes });
                return "已收藏姿势 " + id;
            }
            catch (Exception ex) { return "收藏失败：" + ex.GetBaseException().Message; }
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
