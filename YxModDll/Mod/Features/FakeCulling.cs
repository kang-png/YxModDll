using HumanAPI;
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace YxModDll.Mod.Features
{
    internal static class FakeCulling
    {
        internal static Level ActiveLevel { get; private set; }
        private static readonly List<MeshRenderer> hidden = new();
        private static readonly List<MeshRenderer> shown = new();
        private static readonly List<GameObject> visuals = new();
        private static readonly List<TerrainState> terrains = new();

        private static bool IsSolid(Collider collider)
        {
            return collider.enabled && !collider.isTrigger &&
                collider.gameObject.layer is not (1 or 4 or 8 or 11 or 12 or 15 or 17 or 19) &&
                !(collider is MeshCollider mesh && mesh.sharedMesh == null);
        }

        internal static void Apply(Level level)
        {
            if (ActiveLevel == level) return;
            Restore();
            FeatureManager.EnsureVisualResources();
            ActiveLevel = level;

            MeshRenderer[] renderers = level.GetComponentsInChildren<MeshRenderer>();
            var solidObjects = new HashSet<GameObject>();
            var ground = new List<TerrainCollider>();
            foreach (Collider collider in level.GetComponentsInChildren<Collider>(true))
            {
                if (!IsSolid(collider)) continue;
                if (collider is TerrainCollider surface)
                {
                    // 地形由 Terrain 或另一个物体上的分块绘制，不能给碰撞体挂空网格。
                    if (surface.gameObject.activeInHierarchy && surface.terrainData != null)
                    {
                        ground.Add(surface);
                        solidObjects.Add(surface.gameObject);
                    }
                    continue;
                }
                if (!solidObjects.Add(collider.gameObject)) continue;
                MeshRenderer renderer = collider.GetComponent<MeshRenderer>();
                if (renderer == null)
                    ShowCollider(collider);
                else if (!renderer.enabled)
                {
                    shown.Add(renderer);
                    renderer.enabled = true;
                }
            }

            var vertices = new List<Vector3>();
            foreach (MeshRenderer renderer in renderers)
            {
                if (!renderer.enabled || solidObjects.Contains(renderer.gameObject)) continue;
                if (ground.Count != 0 && IsTerrainMesh(renderer, ground, vertices)) continue;
                hidden.Add(renderer);
                renderer.enabled = false;
            }

            foreach (Terrain terrain in level.GetComponentsInChildren<Terrain>())
            {
                if (!terrain.enabled || terrain.terrainData == null) continue;
                bool solid = ground.Exists(c => c.terrainData == terrain.terrainData &&
                    c.transform.position == terrain.transform.position);
                var state = new TerrainState(terrain);
                terrains.Add(state);
                state.Apply(solid);
            }
        }

        // Terrain2Mesh 的每个分块都是方阵。按实际坐标和高度图识别，避免放过同一区域的装饰物。
        private static bool IsTerrainMesh(MeshRenderer renderer, List<TerrainCollider> ground, List<Vector3> vertices)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null || !mesh.isReadable || mesh.subMeshCount != 1) return false;
            int side = Mathf.RoundToInt(Mathf.Sqrt(mesh.vertexCount));
            if (side < 2 || side * side != mesh.vertexCount || mesh.GetIndexCount(0) != 6 * (side - 1) * (side - 1))
                return false;

            Vector3 span = renderer.bounds.size;
            if (span.x <= 0 || span.z <= 0) return false;
            foreach (TerrainCollider surface in ground)
            {
                TerrainData data = surface.terrainData;
                Vector3 size = data.size;
                Vector3 step = data.heightmapScale;
                // 导出工具沿两轴各切 1~5 份，不能整除时边界会补一个高度图采样点。
                int tiles = Mathf.RoundToInt(size.x / span.x);
                if (tiles < 1 || tiles > 5 || Mathf.Abs(span.x - size.x / tiles) > step.x ||
                    Mathf.Abs(span.z - size.z / tiles) > step.z) continue;

                mesh.GetVertices(vertices);
                Matrix4x4 matrix = renderer.localToWorldMatrix;
                Vector3 origin = surface.transform.position;
                bool matches = true;
                for (int i = 0; i < 9; i++)
                {
                    int row = i / 3 * (side - 1) / 2;
                    int col = i % 3 * (side - 1) / 2;
                    Vector3 point = matrix.MultiplyPoint3x4(vertices[row * side + col]) - origin;
                    int x = Mathf.RoundToInt(point.x / step.x);
                    int z = Mathf.RoundToInt(point.z / step.z);
                    if (x < 0 || z < 0 || x >= data.heightmapResolution || z >= data.heightmapResolution ||
                        Mathf.Abs(point.x - x * step.x) > 0.02f || Mathf.Abs(point.z - z * step.z) > 0.02f ||
                        Mathf.Abs(point.y - data.GetHeight(x, z)) > 0.05f)
                    {
                        matches = false;
                        break;
                    }
                }
                if (matches) return true;
            }
            return false;
        }

        private sealed class TerrainState
        {
            private readonly Terrain terrain;
            private readonly TerrainData original;
            private readonly bool heightmap, foliage;
            private readonly float detailDistance;
            private TerrainData filtered;

            internal TerrainState(Terrain terrain)
            {
                this.terrain = terrain;
                original = terrain.terrainData;
                heightmap = terrain.drawHeightmap;
                foliage = terrain.drawTreesAndFoliage;
                detailDistance = terrain.detailObjectDistance;
            }

            internal void Apply(bool solid)
            {
                if (!solid) terrain.drawHeightmap = false;
                if (!foliage) return;

                // 刷树工具也能种草。按原型（含子物体）判断碰撞，Detail 草始终无碰撞。
                if (!solid || original.treeInstanceCount == 0)
                {
                    terrain.drawTreesAndFoliage = false;
                    return;
                }
                bool[] keep = Array.ConvertAll(original.treePrototypes, p =>
                    p.prefab != null && Array.Exists(p.prefab.GetComponentsInChildren<Collider>(), IsSolid));
                TreeInstance[] trees = Array.IndexOf(keep, true) < 0 ? Array.Empty<TreeInstance>() :
                    Array.FindAll(original.treeInstances, tree => keep[tree.prototypeIndex]);
                if (trees.Length == 0)
                {
                    terrain.drawTreesAndFoliage = false;
                    return;
                }
                if (trees.Length != original.treeInstanceCount)
                {
                    // 仅混种时复制渲染数据。TerrainCollider 和共享原数据始终不动。
                    filtered = Object.Instantiate(original);
                    filtered.treeInstances = trees;
                    terrain.terrainData = filtered;
                }
                terrain.detailObjectDistance = 0;
            }

            internal void Restore()
            {
                if (terrain != null)
                {
                    if (filtered != null && terrain.terrainData == filtered) terrain.terrainData = original;
                    terrain.drawHeightmap = heightmap;
                    terrain.drawTreesAndFoliage = foliage;
                    terrain.detailObjectDistance = detailDistance;
                }
                if (filtered != null) Object.Destroy(filtered);
            }
        }

        // 仅在剔除期间显示隐藏的实体，不覆盖关卡已有的 MeshFilter。
        private static void ShowCollider(Collider collider)
        {
            Mesh mesh = collider switch
            {
                MeshCollider m => m.sharedMesh,
                BoxCollider => Resources.GetBuiltinResource<Mesh>("Cube.fbx"),
                SphereCollider => Resources.GetBuiltinResource<Mesh>("Sphere.fbx"),
                _ => null
            };
            if (mesh == null) return;
            var visual = new GameObject("Visual") { layer = collider.gameObject.layer };
            visual.transform.SetParent(collider.transform, false);
            if (collider is BoxCollider box)
            {
                visual.transform.localPosition = box.center;
                visual.transform.localScale = box.size;
            }
            else if (collider is SphereCollider sphere)
            {
                visual.transform.localPosition = sphere.center;
                visual.transform.localScale = Vector3.one * (2 * sphere.radius);
            }
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            // 共用已有的半透明碰撞材质，避免缺失材质的实色块挡住地表。
            visual.AddComponent<MeshRenderer>().sharedMaterial = FeatureManager.translucentMaterial;
            visuals.Add(visual);
        }

        internal static void Restore()
        {
            foreach (TerrainState terrain in terrains) terrain.Restore();
            foreach (MeshRenderer renderer in hidden)
                if (renderer != null) renderer.enabled = true;
            foreach (MeshRenderer renderer in shown)
                if (renderer != null) renderer.enabled = false;
            foreach (GameObject visual in visuals)
            {
                if (visual == null) continue;
                visual.SetActive(false);
                Object.Destroy(visual);
            }
            terrains.Clear();
            hidden.Clear();
            shown.Clear();
            visuals.Clear();
            ActiveLevel = null;
        }
    }
}
