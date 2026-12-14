using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HumanAPI;
using UnityEngine;

namespace YxModDll.Mod
{
    [HarmonyPatch(typeof(RagdollCustomization), "RebindLower")]
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    internal static class SpacemanWaist
    {
        // Reskin2 为每个角色创建独立网格。只写入这个副本，不碰预制件或皮肤数据。
        private sealed class Shape
        {
            internal readonly Vector3[] points, normals;
            internal readonly BoneWeight[] weights;

            internal Shape(Mesh mesh)
            {
                points = mesh.vertices;
                normals = mesh.normals;
                weights = mesh.boneWeights;
            }

            internal void Apply(Mesh mesh)
            {
                mesh.vertices = points;
                mesh.normals = normals;
                mesh.boneWeights = weights;
                mesh.RecalculateBounds();
            }
        }

        private static readonly ConditionalWeakTable<RagdollModel, Shape> originals = new ConditionalWeakTable<RagdollModel, Shape>();
        private static Shape fitted;

        // 所有玩家都会绑定下装，且此时身体尚未被下装的 RigClipVolume 裁切。
        [HarmonyPostfix]
        private static void Postfix(RagdollCustomization __instance)
        {
            var lower = __instance.lower;
            var preset = __instance.preset;
            if (lower == null || preset?.lowerBody?.modelPath != "builtin:SpacemanPants") return;
            bool match = __instance.main != null && preset.main?.modelPath == "builtin:HumanDefaultBody";
            // 自定义界面单独切换身体时，游戏会复用旧裤子。
            bool alreadyFitted = originals.TryGetValue(lower, out Shape original);
            if (alreadyFitted == match) return;
            Mesh pants = lower.GetComponentInChildren<SkinnedMeshRenderer>()?.sharedMesh;
            if (pants == null || pants.vertexCount != 1156) return;
            if (!match)
            {
                original.Apply(pants);
                originals.Remove(lower);
                return;
            }

            Mesh body = __instance.main.GetComponentInChildren<SkinnedMeshRenderer>()?.sharedMesh;
            if (body == null || body.vertexCount != 4788) return;
            if (fitted == null)
            {
                var shape = new Shape(pants);
                if (!Fit(shape, new Shape(body), body.triangles, body.bindposes.Length)) return;
                fitted = shape;
            }
            originals.Add(lower, new Shape(pants));
            fitted.Apply(pants);
        }

        // 两个内置网格的局部 Z 轴朝上。腰口 48 个位置含顶盖、UV 分缝共 98 个顶点。
        // 保留下一圈的厚度，给弯腰时腹部的形变留出空间。
        private static bool Fit(Shape pants, Shape body, int[] triangles, int boneCount)
        {
            var weights = new float[boneCount];
            for (int i = 0; i < pants.points.Length; i++)
            {
                Vector3 point = pants.points[i];
                if (point.z < 0.48f) continue;
                // 两侧和后腰与身体网格一一对应，直接共用位置、光照法线和骨骼权重。
                if (point.y > -0.09f)
                {
                    int nearest = -1;
                    float best = 0.02f * 0.02f;
                    for (int k = 0; k < body.points.Length; k++)
                    {
                        float distance = (point - body.points[k]).sqrMagnitude;
                        if (distance >= best) continue;
                        best = distance;
                        nearest = k;
                    }
                    if (nearest < 0) return false;
                    pants.points[i] = body.points[nearest] + body.normals[nearest] * 0.0003f;
                    pants.normals[i] = body.normals[nearest];
                    pants.weights[i] = body.weights[nearest];
                    continue;
                }

                // 腹部的网格间距较大，沿水平半径投到三角形，避免拉高腰线遮住衣服。
                Vector3 radial = new Vector3(point.x, point.y, 0).normalized;
                bool hit = false;
                for (int j = 0; j < triangles.Length; j += 3)
                {
                    int a = triangles[j], b = triangles[j + 1], c = triangles[j + 2];
                    Vector3 start = body.points[a];
                    if (Mathf.Abs(start.z - point.z) > 0.10f) continue;
                    Vector3 e1 = body.points[b] - start, e2 = body.points[c] - start;
                    Vector3 h = Vector3.Cross(radial, e2);
                    float det = Vector3.Dot(e1, h);
                    if (Mathf.Abs(det) < 1e-8f) continue;
                    Vector3 offset = point - start;
                    float u = Vector3.Dot(offset, h) / det;
                    if (u < -0.0001f || u > 1.0001f) continue;
                    Vector3 q = Vector3.Cross(offset, e1);
                    float v = Vector3.Dot(radial, q) / det;
                    if (v < -0.0001f || u + v > 1.0001f) continue;
                    float gap = -Vector3.Dot(e2, q) / det;
                    if (gap < 0 || gap > 0.03f) continue;

                    const float clearance = 0.0012f;
                    pants.points[i] = point - radial * (gap - clearance);
                    float w = 1 - u - v;
                    Vector3 normal = body.normals[a] * w + body.normals[b] * u + body.normals[c] * v;
                    pants.normals[i] = normal.normalized;
                    Array.Clear(weights, 0, weights.Length);
                    Add(weights, body.weights[a], w);
                    Add(weights, body.weights[b], u);
                    Add(weights, body.weights[c], v);
                    pants.weights[i] = BoneWeightUtils.FindBestBones(weights);
                    hit = true;
                    break;
                }
                if (!hit) return false;
            }
            return true;
        }

        private static void Add(float[] weights, BoneWeight bone, float factor)
        {
            weights[bone.boneIndex0] += bone.weight0 * factor;
            weights[bone.boneIndex1] += bone.weight1 * factor;
            weights[bone.boneIndex2] += bone.weight2 * factor;
            weights[bone.boneIndex3] += bone.weight3 * factor;
        }
    }
}
