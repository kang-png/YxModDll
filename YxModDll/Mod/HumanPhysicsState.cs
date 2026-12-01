using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    internal static class HumanPhysicsState
    {
        internal static bool GravityEnabled(Human human, Rigidbody body)
        {
            var ext = human.GetExt();
            return !AllGravityDisabled(human, ext) && LimbGravityEnabled(human, body, ext);
        }

        private static bool AllGravityDisabled(Human human, HumanStateExt ext)
        {
            bool airborne = UI_GongNeng.feitianxitong_KaiGuan &&
                ((ext.feitian && ext.flowing) || (ext.chaoren && ext.enshan));
            bool afk = UI_SheZhi.guajitixing && ext.YiGuaJi &&
                (UI_SheZhi.guajidongzuoID == 2 || UI_SheZhi.guajidongzuoID == 3);
            bool inverted = UI_GongNeng.yulexitong_KaiGuan && ext.daoli &&
                human.ragdoll.partLeftHand.sensor.grabObject != null &&
                human.ragdoll.partRightHand.sensor.grabObject != null;
            if (ext.ifgNoGravity || airborne || afk || inverted ||
                (UI_GongNeng.yulexitong_KaiGuan && ext.qiqiu)) return true;
            return false;
        }

        private static bool LimbGravityEnabled(Human human, Rigidbody body, HumanStateExt ext)
        {
            var ragdoll = human.ragdoll;
            if (body == ragdoll.partHead.rigidbody && ext.fanchibangY8) return false;
            bool arm = body == ragdoll.partLeftArm.rigidbody || body == ragdoll.partLeftForearm.rigidbody ||
                body == ragdoll.partLeftHand.rigidbody || body == ragdoll.partRightArm.rigidbody ||
                body == ragdoll.partRightForearm.rigidbody || body == ragdoll.partRightHand.rigidbody;
            return !(arm && (ext.fanchibangY8 || ext.naosini));
        }

        internal static void RestoreGravity(Human human)
        {
            var ext = human.GetExt();
            bool enabled = !AllGravityDisabled(human, ext);
            foreach (Rigidbody body in human.rigidbodies)
                if (body != null) body.useGravity = enabled && LimbGravityEnabled(human, body, ext);
        }

        internal static void ApplyGravityOverrides(Human human)
        {
            var ext = human.GetExt();
            if (AllGravityDisabled(human, ext))
            {
                foreach (Rigidbody body in human.rigidbodies)
                    if (body != null) body.useGravity = false;
                return;
            }
            if (!ext.fanchibangY8 && !ext.naosini) return;
            var ragdoll = human.ragdoll;
            if (ext.fanchibangY8) ragdoll.partHead.rigidbody.useGravity = false;
            ragdoll.partLeftArm.rigidbody.useGravity = false;
            ragdoll.partLeftForearm.rigidbody.useGravity = false;
            ragdoll.partLeftHand.rigidbody.useGravity = false;
            ragdoll.partRightArm.rigidbody.useGravity = false;
            ragdoll.partRightForearm.rigidbody.useGravity = false;
            ragdoll.partRightHand.rigidbody.useGravity = false;
        }

        internal static void ApplyDragOverrides(Human human)
        {
            var ext = human.GetExt();
            bool airborne = UI_GongNeng.feitianxitong_KaiGuan &&
                ((ext.feitian && ext.flowing) || (ext.chaoren && ext.enshan));
            bool afk = UI_SheZhi.guajitixing && ext.YiGuaJi;
            bool balloon = UI_GongNeng.yulexitong_KaiGuan && ext.qiqiu;
            float? drag = ext.serverDragEnabled ? ext.serverDragValue :
                (airborne || balloon) ? 4f : afk ? 0f : (float?)null;
            if (drag.HasValue)
                foreach (Rigidbody body in human.rigidbodies)
                    if (body != null) body.drag = drag.Value;
            if (!ext.serverDragEnabled && UI_GongNeng.yulexitong_KaiGuan && ext.diantun)
                human.ragdoll.partHead.rigidbody.drag = 2000000f;
        }

        internal static bool KinematicRequired(Human human, Rigidbody body)
        {
            var ext = human.GetExt();
            if (AllKinematicRequired(ext, ShadowFollowManager.IsFollowing(human))) return true;
            if (ext.animator != null && ext.animator.MovingPose && body != human.ragdoll.partBall.rigidbody) return true;
            return (body == human.ragdoll.partHead.rigidbody && (ext.fanchibangY8 || ext.touzhuan180)) ||
                (body == human.ragdoll.partRightLeg.rigidbody && ext.diaosigui);
        }

        internal static bool AllKinematicRequired(HumanStateExt ext, bool following)
        {
            return ext.dongjie || (ext.shiting && ext.shiting_active) || ext.ntp ||
                ext.wutiCarrier != null || ext.bei_human != null || following ||
                (ext.animator != null && ext.animator.isPlaying && !ext.animator.Layered);
        }

        internal sealed class MaterialState
        {
            private readonly float staticFriction, dynamicFriction, bounciness;
            private readonly PhysicMaterialCombine frictionCombine, bounceCombine;
            internal MaterialState(PhysicMaterial material)
            {
                staticFriction = material.staticFriction;
                dynamicFriction = material.dynamicFriction;
                bounciness = material.bounciness;
                frictionCombine = material.frictionCombine;
                bounceCombine = material.bounceCombine;
            }
            internal void Restore(PhysicMaterial material)
            {
                RestoreFriction(material);
                material.bounciness = bounciness;
                material.bounceCombine = bounceCombine;
            }
            internal void RestoreFriction(PhysicMaterial material)
            {
                material.staticFriction = staticFriction;
                material.dynamicFriction = dynamicFriction;
                material.frictionCombine = frictionCombine;
            }
        }
    }
}
