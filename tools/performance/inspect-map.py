"""Read-only inventory of a Unity map bundle. Requires UnityPy.

Counts scene instances separately from shared prefab/assets. These are serialized
counts, not visible objects or measured draw calls. No bundle is rewritten.
"""
import argparse
import collections
import hashlib
import json
from pathlib import Path

import UnityPy


def inspect(path):
    env = UnityPy.load(str(path))
    assets = {obj.assets_file.name: obj.assets_file for obj in env.objects}
    assets_by_name = {name.casefold(): asset for name, asset in assets.items()}
    scenes = [asset for asset in assets.values() if not asset.name.endswith(".sharedAssets")]
    with path.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    result = {
        "file": str(path.resolve()),
        "bytes": path.stat().st_size,
        "sha256": digest,
        "scope": "serialized scene counts; not runtime visibility or draw calls",
        "files": {name: {"unity": str(asset.unity_version), "objects": len(asset.objects)}
                  for name, asset in assets.items()},
        "scenes": [],
    }
    for scene in scenes:
        objects = scene.objects
        data = {}
        mesh_cache, shader_cache = {}, {}

        def tree(obj):
            key = (obj.assets_file.name, obj.path_id)
            if key not in data:
                # Some 2017 MonoScript records contain trailing metadata absent
                # from UnityPy's type tree. Only the script identity is needed.
                data[key] = obj.read_typetree(check_read=obj.type.name != "MonoScript")
            return data[key]

        def pointer(owner, ref):
            if not ref["m_PathID"]:
                return None
            asset = owner.assets_file
            if ref["m_FileID"]:
                name = asset.externals[ref["m_FileID"] - 1].path.split("/")[-1]
                asset = assets_by_name.get(name.casefold())
            return asset.objects.get(ref["m_PathID"]) if asset else None

        counts = collections.Counter(obj.type.name for obj in objects.values())
        names, active, transforms, filters = {}, {}, {}, {}
        scripts = collections.Counter()
        renderers = []
        lods = collections.Counter()
        lod_modes = collections.Counter()
        materials = collections.Counter()
        groups = collections.Counter()
        instances = collections.Counter()
        for obj in objects.values():
            kind = obj.type.name
            if kind not in {"GameObject", "Transform", "MeshFilter", "MeshRenderer", "LODGroup", "MonoBehaviour"}:
                continue
            d = tree(obj)
            if kind == "GameObject":
                names[obj.path_id] = d["m_Name"]
                active[obj.path_id] = d["m_IsActive"]
            elif kind == "Transform":
                transforms[obj.path_id] = (d["m_GameObject"]["m_PathID"], d["m_Father"]["m_PathID"])
            elif kind == "MeshFilter":
                mesh = pointer(obj, d["m_Mesh"])
                if mesh:
                    # read() avoids converting vertex buffers into Python integer lists.
                    key = (mesh.assets_file.name, mesh.path_id)
                    if key not in mesh_cache:
                        md = mesh.read()
                        mesh_cache[key] = (md.m_Name, len(md.m_SubMeshes), md.m_VertexData.m_VertexCount)
                    filters[d["m_GameObject"]["m_PathID"]] = mesh_cache[key]
            elif kind == "MeshRenderer":
                renderers.append((obj, d))
            elif kind == "LODGroup":
                lods["enabled" if d["m_Enabled"] else "disabled"] += 1
                lod_modes[str(d["m_FadeMode"])] += 1
            elif kind == "MonoBehaviour":
                script = pointer(obj, d["m_Script"])
                scripts[tree(script)["m_ClassName"] if script else "unresolved"] += 1

        parents = {go: transforms[parent][0] if parent in transforms else None
                   for go, parent in transforms.values()}
        active_cache = {}

        def active_in_hierarchy(go):
            if go not in active_cache:
                parent = parents.get(go)
                active_cache[go] = active.get(go, False) and (parent is None or active_in_hierarchy(parent))
            return active_cache[go]

        stats = collections.Counter()
        branches = collections.Counter()
        for obj, d in renderers:
            go = d["m_GameObject"]["m_PathID"]
            chain = []
            ancestor = go
            while ancestor is not None:
                chain.append(ancestor)
                ancestor = parents.get(ancestor)
            chain.reverse()
            for depth in range(1, min(4, len(chain)) + 1):
                branches[tuple(chain[:depth])] += 1
            stats["enabled"] += bool(d["m_Enabled"])
            stats["enabled_active_in_hierarchy"] += bool(d["m_Enabled"] and active_in_hierarchy(go))
            stats["already_static_batched"] += d["m_StaticBatchInfo"]["subMeshCount"] > 0
            stats["casts_shadows"] += d["m_CastShadows"] != 0
            stats["material_slots"] += len(d["m_Materials"])
            mesh_name, submeshes, vertices = filters.get(go, ("unresolved", 0, 0))
            instances[mesh_name] += 1
            slots = []
            for ref in d["m_Materials"]:
                material = pointer(obj, ref)
                if material:
                    material_data = tree(material)
                    shader = pointer(material, material_data["m_Shader"])
                    shader_key = (shader.assets_file.name, shader.path_id) if shader else None
                    if shader_key not in shader_cache:
                        sd = shader.read() if shader else None
                        shader_cache[shader_key] = (getattr(getattr(sd, "m_ParsedForm", None), "m_Name", None)
                                                    or getattr(sd, "m_Name", "unresolved"))
                    shader_name = shader_cache[shader_key]
                    key = (material_data["m_Name"], shader_name, bool(material_data.get("m_EnableInstancingVariants")))
                    materials[key] += 1
                    slots.append(material_data["m_Name"])
                else:
                    slots.append("unresolved")
            groups[(mesh_name, submeshes, vertices, tuple(slots))] += 1
        result["scenes"].append({
            "name": scene.name,
            "components": dict(counts),
            "mesh_renderers": dict(stats),
            "lod_groups": dict(lods),
            "lod_fade_modes": dict(lod_modes),
            "top_renderer_branches": [("/".join(names.get(go, "?") for go in ids), count)
                                      for ids, count in branches.most_common(25)],
            "scripts": scripts.most_common(),
            "top_meshes": instances.most_common(25),
            "top_materials": [{"material": k[0], "shader": k[1], "instancing": k[2], "slots": n}
                              for k, n in materials.most_common(25)],
            "top_draw_groups": [{"mesh": k[0], "submeshes": k[1], "vertices_per_instance": k[2],
                                 "materials": k[3], "instances": n} for k, n in groups.most_common(25)],
        })
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    report = inspect(args.bundle)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    for scene in report["scenes"]:
        print(json.dumps({"name": scene["name"], "mesh_renderers": scene["mesh_renderers"],
                          "lod_groups": scene["lod_groups"], "top_meshes": scene["top_meshes"][:5]}, ensure_ascii=True))
