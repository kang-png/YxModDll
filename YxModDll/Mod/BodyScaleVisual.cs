using System.Collections.Generic;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    // NetPlayer sends positions for the ball, hips and head. Clients retain
    // prefab offsets elsewhere; PhysX changes those offsets on the host after
    // scaling. Use a separate render skeleton to reproduce the client pose.
    [DefaultExecutionOrder(1000)]
    internal sealed class BodyScaleVisual : MonoBehaviour
    {
        private sealed class Bone
        {
            internal Transform source, visual;
            internal Vector3 position;
            internal Quaternion rotation;
            internal NetBody network;
        }

        private sealed class MeshBinding
        {
            internal SkinnedMeshRenderer renderer;
            internal Transform[] bones;
            internal Transform root;
        }

        private sealed class PartBinding
        {
            internal Transform part, parent;
            internal Vector3 position;
            internal Quaternion rotation;
            internal Vector3 scale;
        }

        private Human human;
        private Ragdoll ragdoll;
        private Transform visualRoot;
        private readonly Dictionary<Transform, Transform> visuals = new Dictionary<Transform, Transform>();
        private readonly Dictionary<Transform, Transform> template = new Dictionary<Transform, Transform>();
        private readonly List<Bone> bones = new List<Bone>();
        private readonly List<MeshBinding> meshes = new List<MeshBinding>();
        private readonly List<PartBinding> parts = new List<PartBinding>();
        private readonly RagdollModel[] models = new RagdollModel[4];

        internal Transform RenderBone(Transform source) =>
            visuals.TryGetValue(source, out var visual) ? visual : source;

        internal static void Sync(Human human)
        {
            var visual = human.GetComponent<BodyScaleVisual>();
            var ext = human.GetExt();
            bool active = !NetGame.isClient && !ReplayRecorder.isPlaying &&
                (ext.scaleHead != 1f || ext.scaleTorso != 1f || ext.scaleLeftArm != 1f ||
                 ext.scaleRightArm != 1f || ext.scaleLeftLeg != 1f || ext.scaleRightLeg != 1f || ext.scaleBall != 1f);
            if (!active)
            {
                if (visual != null) visual.enabled = false;
                return;
            }
            if (visual == null) visual = human.gameObject.AddComponent<BodyScaleVisual>();
            visual.human = human;
            visual.enabled = true;
            visual.UpdateVisual();
        }

        private void LateUpdate()
        {
            if (NetGame.isClient || ReplayRecorder.isPlaying) { enabled = false; return; }
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (human == null || human.ragdoll == null) return;
            if (visualRoot == null) CreateBones();
            var customization = human.player != null ? human.player.customization : null;
            if (customization != null &&
                (models[0] != customization.main || models[1] != customization.head ||
                 models[2] != customization.upper || models[3] != customization.lower))
                BindModels(customization);
            foreach (var bone in bones)
            {
                bone.visual.localScale = bone.source.localScale;
                if (bone.network != null && bone.network.syncPosition != NetBodySyncPosition.None)
                    bone.visual.position = bone.source.position;
                else
                    bone.visual.localPosition = bone.position;
                if (bone.network != null && bone.network.syncRotation != NetBodySyncRotation.None)
                    bone.visual.rotation = bone.source.rotation;
                else
                    bone.visual.localRotation = bone.rotation;
            }
        }

        private void CreateBones()
        {
            ragdoll = human.ragdoll;
            visualRoot = new GameObject("YxModBodyScaleVisual").transform;
            visualRoot.SetParent(ragdoll.transform, false);
            visuals.Add(ragdoll.transform, visualRoot);
            Transform[] original = ragdoll.bones;
            Transform[] prefab = Game.instance.ragdollPrefab.bones;
            for (int i = 0; i < original.Length; i++) template.Add(original[i], prefab[i]);
            foreach (Transform bone in original) CloneBone(bone);
        }

        private Transform CloneBone(Transform source)
        {
            Transform result;
            if (visuals.TryGetValue(source, out result)) return result;
            if (!source.IsChildOf(ragdoll.transform)) return source;
            Transform parent = CloneBone(source.parent);
            result = new GameObject(source.name).transform;
            result.SetParent(parent, false);
            visuals.Add(source, result);
            Transform reference;
            if (!template.TryGetValue(source, out reference)) reference = source;
            bones.Add(new Bone { source = source, visual = result, position = reference.localPosition,
                rotation = reference.localRotation, network = source.GetComponent<NetBody>() });
            return result;
        }

        private void BindModels(RagdollCustomization customization)
        {
            RestoreModels();
            models[0] = customization.main; models[1] = customization.head;
            models[2] = customization.upper; models[3] = customization.lower;
            foreach (var model in models)
            {
                if (model == null) continue;
                foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Transform[] original = renderer.bones;
                    Transform[] replacement = (Transform[])original.Clone();
                    for (int i = 0; i < replacement.Length; i++)
                        if (original[i] != null && visuals.TryGetValue(original[i], out Transform bone)) replacement[i] = bone;
                    meshes.Add(new MeshBinding { renderer = renderer, bones = original, root = renderer.rootBone });
                    renderer.bones = replacement;
                    if (renderer.rootBone != null && visuals.TryGetValue(renderer.rootBone, out Transform root)) renderer.rootBone = root;
                }
                foreach (var part in new[] { model.partHead, model.partChest, model.partWaist, model.partHips,
                    model.partLeftArm, model.partLeftForearm, model.partLeftHand, model.partLeftThigh, model.partLeftLeg, model.partLeftFoot,
                    model.partRightArm, model.partRightForearm, model.partRightHand, model.partRightThigh, model.partRightLeg, model.partRightFoot })
                {
                    if (part == null || part.parent == null || !visuals.TryGetValue(part.parent, out Transform parent)) continue;
                    parts.Add(new PartBinding { part = part, parent = part.parent, position = part.localPosition,
                        rotation = part.localRotation, scale = part.localScale });
                    part.SetParent(parent, false);
                }
            }
        }

        private void RestoreModels()
        {
            foreach (var binding in meshes)
                if (binding.renderer != null) { binding.renderer.bones = binding.bones; binding.renderer.rootBone = binding.root; }
            foreach (var binding in parts)
                if (binding.part != null && binding.parent != null)
                {
                    binding.part.SetParent(binding.parent, false);
                    binding.part.localPosition = binding.position;
                    binding.part.localRotation = binding.rotation;
                    binding.part.localScale = binding.scale;
                }
            meshes.Clear(); parts.Clear();
            for (int i = 0; i < models.Length; i++) models[i] = null;
        }

        private void OnDisable()
        {
            RestoreModels();
            if (visualRoot != null) Destroy(visualRoot.gameObject);
            visualRoot = null;
            bones.Clear(); visuals.Clear(); template.Clear();
        }
    }
}
