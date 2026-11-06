using System.Reflection;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    internal static class PlayerIceSkate
    {
        private static readonly FieldInfo BallFriction = typeof(LegMuscles).GetField("ballFriction", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FootFriction = typeof(LegMuscles).GetField("footFriction", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo BallMaterial = typeof(LegMuscles).GetField("ballMaterial", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo FootMaterial = typeof(LegMuscles).GetField("footMaterial", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static void SetEnabled(Human human, bool enabled)
        {
            human.GetExt().iceSkate = enabled;
            Refresh(human);
        }

        internal static void Refresh(Human human, bool reapply = false)
        {
            var ext = human.GetExt();
            // 滑冰和蹦迪共用接触面的无摩擦状态，最后一个关闭时才恢复基准值。
            bool enabled = ext.iceSkate || ext.bengdi;
            LegMuscles legs = human.motionControl2?.legs;
            if (legs == null || (enabled ? !reapply && ext.iceSkateLegs == legs : ext.iceSkateLegs == null))
            {
                return;
            }

            if (!enabled)
            {
                legs = ext.iceSkateLegs;
            }
            PhysicMaterial ball = (PhysicMaterial)BallMaterial.GetValue(legs);
            PhysicMaterial foot = (PhysicMaterial)FootMaterial.GetValue(legs);
            if (enabled && ext.iceSkateLegs != legs)
            {
                ext.iceSkateLegs = legs;
                ext.iceSkateBallFriction = (float)BallFriction.GetValue(legs);
                ext.iceSkateFootFriction = (float)FootFriction.GetValue(legs);
                ext.iceSkateBallMaterialState = new HumanPhysicsState.MaterialState(ball);
                ext.iceSkateFootMaterialState = new HumanPhysicsState.MaterialState(foot);
            }

            float ballValue = enabled ? 0f : ext.iceSkateBallFriction;
            float footValue = enabled ? 0f : ext.iceSkateFootFriction;
            // 原版每帧从这两个字段重写材质摩擦，必须同时修改基准值和个人材质。
            BallFriction.SetValue(legs, ballValue);
            FootFriction.SetValue(legs, footValue);
            if (enabled)
            {
                ball.staticFriction = ball.dynamicFriction = 0f;
                foot.staticFriction = foot.dynamicFriction = 0f;
                ball.frictionCombine = foot.frictionCombine = PhysicMaterialCombine.Minimum;
            }
            else
            {
                ext.iceSkateBallMaterialState.RestoreFriction(ball);
                ext.iceSkateFootMaterialState.RestoreFriction(foot);
            }
            human.ragdoll.partBall.collider.sharedMaterial = ball;
            human.ragdoll.partLeftFoot.collider.sharedMaterial = foot;
            human.ragdoll.partRightFoot.collider.sharedMaterial = foot;
            if (!enabled)
            {
                ext.iceSkateLegs = null;
                ext.iceSkateBallMaterialState = null;
                ext.iceSkateFootMaterialState = null;
            }
        }
    }
}
