using System;
using System.Collections;
using System.Collections.Generic;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod.Features
{
    public class AutomaticHand : MonoBehaviour
    {
        private sealed class ScanMem
        {
            public Vector3 pos;
            public Vector3 shoulder;
            public Vector3 hand;
            public float grabTime;
            public float grabAngle;
        }

        public float maxLiftForce = 500f;
        public float maxPushForce = 200f;
        public float liftDampSqr = 0.1f;
        public float liftDamp = 0.1f;
        public float armMass = 20f;
        public float bodyMass = 50f;
        public float maxForce = 300f;
        public float grabMaxForce = 450f;
        public float climbMaxForce = 800f;
        public float gravityForce = 100f;

        public static AutomaticHand ins;

        private readonly Collider[] colliders = new Collider[20];
        public readonly List<Human> autoHuman = new List<Human>();
        public HandMuscles.TargetingMode targetingMode = HandMuscles.TargetingMode.Chest;
        public HandMuscles.TargetingMode grabTargetingMode = HandMuscles.TargetingMode.Ball;

        private readonly ScanMem leftMem = new ScanMem();
        private readonly ScanMem rightMem = new ScanMem();
        private readonly Collider[] groundCheckBuffer = new Collider[32];
        private static readonly string[] LocalColliderNames =
        {
            "Head", "Chest", "Waist", "Hips", "LeftArm", "LeftForearm", "LeftHand", "LeftThigh", "LeftLeg", "LeftFoot",
            "RightArm", "RightForearm", "RightHand", "RightThigh", "RightLeg", "RightFoot", "Ball"
        };
        private static bool AutoHandCamera;

        private void Awake()
        {
            if (ins != null && ins != this)
            {
                Destroy(this);
                return;
            }

            ins = this;
        }

        private void OnDestroy()
        {
            if (ins == this)
            {
                ins = null;
            }
        }

        private static bool CanRun()
        {
            return NetGame.instance != null && !NetGame.isClient;
        }

        private static void EnsureInstance()
        {
            if (!CanRun())
            {
                return;
            }

            if (ins == null)
            {
                NetGame.instance.gameObject.AddComponent<AutomaticHand>();
                Debug.Log("[YxMod] 自动伸手组件已创建");
            }
        }

        private static void DestroyIfIdle()
        {
            if (ins != null && ins.autoHuman.Count == 0)
            {
                Debug.Log("[YxMod] 自动伸手组件已销毁");
                Destroy(ins);
            }
        }

        public static bool Contains(Human human)
        {
            return ins != null && human != null && ins.autoHuman.Contains(human);
        }

        public static void Add(Human human)
        {
            if (human == null)
            {
                return;
            }

            var ext = human.GetExt();
            ext.autoHandEnabled = true;
            ext.autoHandUp = false;
            ext.autoHandOldYawAngle = human.controls.cameraYawAngle;
            ext.autoHandOldTime = Time.time;
            ext.autoHandOldLargeYaw = false;
            ext.autoHandHasSmoothedAim = false;
            ext.autoHandSmoothedPitchAngle = human.controls.targetPitchAngle;
            ext.autoHandSmoothedYawAngle = human.controls.targetYawAngle;

            if (!CanRun())
            {
                return;
            }

            EnsureInstance();
            if (ins == null)
            {
                return;
            }

            if (!ins.autoHuman.Contains(human))
            {
                ins.autoHuman.Add(human);
            }

            Debug.Log("[YxMod] 玩家 " + GetHumanName(human) + " 已进入自动伸手");
        }

        public static void Remove(Human human)
        {
            if (human == null)
            {
                return;
            }

            var ext = human.GetExt();
            ext.autoHandEnabled = false;
            ext.autoHandUp = false;
            ext.autoHandOldLargeYaw = false;
            ext.autoHandHasSmoothedAim = false;

            if (human.controls != null)
            {
                human.controls.leftGrab = false;
                human.controls.rightGrab = false;
            }

            if (human.ragdoll != null)
            {
                if (human.ragdoll.partLeftHand != null && human.ragdoll.partLeftHand.sensor != null)
                {
                    human.ragdoll.partLeftHand.sensor.grab = false;
                }

                if (human.ragdoll.partRightHand != null && human.ragdoll.partRightHand.sensor != null)
                {
                    human.ragdoll.partRightHand.sensor.grab = false;
                }
            }

            if (ins != null)
            {
                ins.autoHuman.Remove(human);
            }

            Debug.Log("[YxMod] 玩家 " + GetHumanName(human) + " 已退出自动伸手");
            DestroyIfIdle();
        }

        public void FixedUpdate()
        {
            if (!CanRun())
            {
                return;
            }

            for (int i = autoHuman.Count - 1; i >= 0; i--)
            {
                Human human = autoHuman[i];
                if (human == null)
                {
                    autoHuman.RemoveAt(i);
                    continue;
                }

                var ext = human.GetExt();
                if (ext == null || !ext.autoHandEnabled)
                {
                    autoHuman.RemoveAt(i);
                    continue;
                }

                try
                {
                    float leftExtend = ext.autoHandUp ? 1f : 0f;
                    float rightExtend = ext.autoHandUp ? 1f : 0f;
                    bool autoGrab = ext.autoHandUp;

                    human.controls.leftGrab = autoGrab;
                    human.controls.rightGrab = autoGrab;

                    OnFixedUpdate(human, leftExtend, rightExtend, autoGrab, autoGrab);
                    JurgeColloder(human);
                }
                catch (Exception ex)
                {
                    Debug.LogError("[YxMod] 自动伸手执行失败: " + ex);
                }
            }

            DestroyIfIdle();
        }

        private static string GetHumanName(Human human)
        {
            if (human == null)
            {
                return "<null>";
            }

            if (human.player != null && human.player.host != null && !string.IsNullOrEmpty(human.player.host.name))
            {
                return human.player.host.name;
            }

            return human.name;
        }

        private float AverageVelcityy(Human human)
        {
            if (human.ragdoll.partBall.rigidbody.velocity.y < 0f)
            {
                return human.ragdoll.partBall.rigidbody.velocity.y;
            }
            if (human.ragdoll.partChest.rigidbody.velocity.y < 0f)
            {
                return human.ragdoll.partChest.rigidbody.velocity.y;
            }
            if (human.ragdoll.partWaist.rigidbody.velocity.y < 0f)
            {
                return human.ragdoll.partWaist.rigidbody.velocity.y;
            }
            return 0f;
        }

        private bool isLocalCollider(Collider collider)
        {
            string name = collider.name;
            for (int i = 0; i < LocalColliderNames.Length; i++)
            {
                string localName = LocalColliderNames[i];
                if (localName.Equals(name) || name.StartsWith(localName, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        private IEnumerator enLargeYaw(Human human)
        {
            yield return null;
        }

        private void JurgeColloder(Human human)
        {
            var ext = human.GetExt();

            Rigidbody val = human.rigidbodies[0];
            Rigidbody[] rigidbodies = human.rigidbodies;
            foreach (Rigidbody val2 in rigidbodies)
            {
                if (val2.transform.position.y < val.transform.position.y)
                {
                    val = val2;
                }
            }

            if (GetGroundManager(human).onGround && !ext.autoHandOldLargeYaw)
            {
                StartCoroutine(handdownGround2(human));
                return;
            }

            float num = AverageVelcityy(human);
            if (num < 0f && num > -0.5f)
            {
                int colliderCount = Physics.OverlapSphereNonAlloc(val.transform.position, 0.5f, groundCheckBuffer);
                int num2 = 0;
                for (int j = 0; j < colliderCount; j++)
                {
                    Collider collider = groundCheckBuffer[j];
                    if (collider != null && !isLocalCollider(collider))
                    {
                        num2++;
                    }
                }
                if (num2 != 0)
                {
                    ext.autoHandUp = true;
                }
            }

            if (AutoHandCamera)
            {
                float num3 = Time.time - ext.autoHandOldTime;
                if (num3 > 0.0001f && Math.Abs(human.controls.cameraYawAngle - ext.autoHandOldYawAngle) / num3 > 140f)
                {
                    ext.autoHandUp = true;
                    ext.autoHandOldLargeYaw = true;
                    StartCoroutine(enLargeYaw(human));
                }
                ext.autoHandOldYawAngle = human.controls.cameraYawAngle;
                ext.autoHandOldTime = Time.time;
            }
        }

        public IEnumerator handdownGround2(Human human)
        {
            yield return new WaitForSeconds(0.005f);
            var ext = human.GetExt();
            if (ext != null)
            {
                ext.autoHandUp = false;
            }
        }

        public void OnFixedUpdate(Human human, float leftExtend, float rightExtend, bool leftGrab, bool rightGrab)
        {
            var ext = human.GetExt();
            float targetPitchAngle = human.controls.targetPitchAngle;
            float targetYawAngle = human.controls.targetYawAngle;
            if (!human.IsLocalPlayer && ext != null)
            {
                if (!ext.autoHandHasSmoothedAim)
                {
                    ext.autoHandHasSmoothedAim = true;
                    ext.autoHandSmoothedPitchAngle = targetPitchAngle;
                    ext.autoHandSmoothedYawAngle = targetYawAngle;
                }

                float smoothing = 1f - Mathf.Exp(-18f * Time.fixedDeltaTime);
                ext.autoHandSmoothedPitchAngle = Mathf.Lerp(ext.autoHandSmoothedPitchAngle, targetPitchAngle, smoothing);
                ext.autoHandSmoothedYawAngle = Mathf.LerpAngle(ext.autoHandSmoothedYawAngle, targetYawAngle, smoothing);
                targetPitchAngle = ext.autoHandSmoothedPitchAngle;
                targetYawAngle = ext.autoHandSmoothedYawAngle;
            }

            bool grab = leftGrab;
            bool grab2 = rightGrab;
            bool onGround = human.onGround;
            Vector3 val = human.ragdoll.partLeftHand.transform.position - human.ragdoll.partChest.transform.position;
            if (val.sqrMagnitude > 6f)
            {
                grab = false;
            }
            val = human.ragdoll.partRightHand.transform.position - human.ragdoll.partChest.transform.position;
            if (val.sqrMagnitude > 6f)
            {
                grab2 = false;
            }
            Quaternion val2 = Quaternion.Euler(targetPitchAngle, targetYawAngle, 0f);
            Quaternion val3 = Quaternion.Euler(0f, targetYawAngle, 0f);
            Vector3 worldPos = Vector3.zero;
            Vector3 worldPos2 = Vector3.zero;
            float num = 0f;
            float num2 = 0f;
            if (targetPitchAngle > 0f && onGround)
            {
                num2 = 0.4f * targetPitchAngle / 90f;
            }
            HandMuscles.TargetingMode targetingMode = (human.ragdoll.partLeftHand.sensor.grabJoint == null) ? this.targetingMode : grabTargetingMode;
            HandMuscles.TargetingMode targetingMode2 = (human.ragdoll.partRightHand.sensor.grabJoint == null) ? this.targetingMode : grabTargetingMode;
            switch (targetingMode)
            {
                case HandMuscles.TargetingMode.Shoulder:
                    worldPos = human.ragdoll.partLeftArm.transform.position + val2 * new Vector3(0f, 0f, leftExtend * human.ragdoll.handLength);
                    break;
                case HandMuscles.TargetingMode.Chest:
                    worldPos = human.ragdoll.partChest.transform.position + val3 * new Vector3(-0.2f, 0.15f, 0f) + val2 * new Vector3(0f, 0f, leftExtend * human.ragdoll.handLength);
                    break;
                case HandMuscles.TargetingMode.Hips:
                    if (targetPitchAngle > 0f)
                    {
                        num = -0.3f * targetPitchAngle / 90f;
                    }
                    worldPos = human.ragdoll.partHips.transform.position + val3 * new Vector3(-0.2f, 0.65f + num, num2) + val2 * new Vector3(0f, 0f, leftExtend * human.ragdoll.handLength);
                    break;
                case HandMuscles.TargetingMode.Ball:
                    if (targetPitchAngle > 0f)
                    {
                        num = -0.2f * targetPitchAngle / 90f;
                    }
                    if (human.ragdoll.partLeftHand.sensor.grabJoint != null)
                    {
                        num2 = (!human.isClimbing) ? 0f : (-0.2f);
                    }
                    worldPos = human.ragdoll.partBall.transform.position + val3 * new Vector3(-0.2f, 0.7f + num, num2) + val2 * new Vector3(0f, 0f, leftExtend * human.ragdoll.handLength);
                    break;
            }
            switch (targetingMode2)
            {
                case HandMuscles.TargetingMode.Shoulder:
                    worldPos2 = human.ragdoll.partRightArm.transform.position + val2 * new Vector3(0f, 0f, rightExtend * human.ragdoll.handLength);
                    break;
                case HandMuscles.TargetingMode.Chest:
                    worldPos2 = human.ragdoll.partChest.transform.position + val3 * new Vector3(0.2f, 0.15f, 0f) + val2 * new Vector3(0f, 0f, rightExtend * human.ragdoll.handLength);
                    break;
                case HandMuscles.TargetingMode.Hips:
                    if (targetPitchAngle > 0f)
                    {
                        num = -0.3f * targetPitchAngle / 90f;
                    }
                    worldPos2 = human.ragdoll.partHips.transform.position + val3 * new Vector3(0.2f, 0.65f + num, num2) + val2 * new Vector3(0f, 0f, rightExtend * human.ragdoll.handLength);
                    break;
                case HandMuscles.TargetingMode.Ball:
                    if (targetPitchAngle > 0f)
                    {
                        num = -0.2f * targetPitchAngle / 90f;
                    }
                    if (human.ragdoll.partRightHand.sensor.grabJoint != null)
                    {
                        num2 = (!human.isClimbing) ? 0f : (-0.2f);
                    }
                    worldPos2 = human.ragdoll.partBall.transform.position + val3 * new Vector3(0.2f, 0.7f + num, num2) + val2 * new Vector3(0f, 0f, rightExtend * human.ragdoll.handLength);
                    break;
            }
            ProcessHand(human, leftMem, human.ragdoll.partLeftArm, human.ragdoll.partLeftForearm, human.ragdoll.partLeftHand, worldPos, leftExtend, grab, human.motionControl2.legs.legPhase + 0.5f, false);
            ProcessHand(human, rightMem, human.ragdoll.partRightArm, human.ragdoll.partRightForearm, human.ragdoll.partRightHand, worldPos2, rightExtend, grab2, human.motionControl2.legs.legPhase, true);
        }

        private void ProcessHand(Human human, ScanMem mem, HumanSegment arm, HumanSegment forearm, HumanSegment hand, Vector3 worldPos, float extend, bool grab, float animationPhase, bool right)
        {
            double num = 0.1 + 0.14f * Mathf.Abs(human.controls.targetPitchAngle - mem.grabAngle) / 80f;
            double num2 = num * 2.0;
            if (CheatCodes.climbCheat)
            {
                num2 = (num /= 4.0);
            }
            if (grab && !hand.sensor.grab)
            {
                if (mem.grabTime > num)
                {
                    mem.pos = arm.transform.position;
                }
                else
                {
                    grab = false;
                }
            }
            if (hand.sensor.grab && !grab)
            {
                mem.grabTime = 0f;
                mem.grabAngle = human.controls.targetPitchAngle;
            }
            else
            {
                mem.grabTime += Time.fixedDeltaTime;
            }
            hand.sensor.grab = mem.grabTime > num2 && grab;
            if (extend > 0.2f)
            {
                hand.sensor.targetPosition = worldPos;
                mem.shoulder = arm.transform.position;
                mem.hand = hand.transform.position;
                if (hand.sensor.grabJoint == null)
                {
                    worldPos = FindTarget(mem, worldPos, out hand.sensor.grabFilter, human.motionControl2);
                }
                // Unity Mono x64 下，混淆生成的调用代理会传错按值传递的坐标。
                PlaceHand(arm, hand, in worldPos, true, hand.sensor.grabJoint != null, hand.sensor.grabBody, human);
                if (hand.sensor.grabBody != null)
                {
                    LiftBody(human, hand, hand.sensor.grabBody);
                }
                hand.sensor.grabPosition = worldPos;
                return;
            }
            hand.sensor.grabFilter = null;
            if (human.state == HumanState.Walk)
            {
                AnimateHand(human, arm, forearm, hand, animationPhase, 1f, right);
            }
            else if (human.state == HumanState.FreeFall)
            {
                Vector3 targetDirection = human.targetDirection;
                targetDirection.y = 0f;
                HumanMotion2.AlignToVector(arm, arm.transform.up, -targetDirection, 2f);
                HumanMotion2.AlignToVector(forearm, forearm.transform.up, targetDirection, 2f);
            }
            else
            {
                Vector3 targetDirection2 = human.targetDirection;
                targetDirection2.y = 0f;
                HumanMotion2.AlignToVector(arm, arm.transform.up, -targetDirection2, 20f);
                HumanMotion2.AlignToVector(forearm, forearm.transform.up, targetDirection2, 20f);
            }
        }

        private void AnimateHand(Human human, HumanSegment arm, HumanSegment forearm, HumanSegment hand, float phase, float tonus, bool right)
        {
            tonus *= 50f * human.controls.walkSpeed;
            phase -= Mathf.Floor(phase);
            Vector3 val = Quaternion.Euler(0f, human.controls.targetYawAngle, 0f) * Vector3.forward;
            Vector3 val2 = Quaternion.Euler(0f, human.controls.targetYawAngle, 0f) * Vector3.right;
            if (!right)
            {
                val2 = -val2;
            }
            if (phase < 0.5f)
            {
                HumanMotion2.AlignToVector(arm, arm.transform.up, Vector3.down + val2 / 2f, 3f * tonus);
                HumanMotion2.AlignToVector(forearm, forearm.transform.up, val / 2f - val2, 3f * tonus);
            }
            else
            {
                HumanMotion2.AlignToVector(arm, arm.transform.up, -val + val2 / 2f, 3f * tonus);
                HumanMotion2.AlignToVector(forearm, forearm.transform.up, val + Vector3.down, 3f * tonus);
            }
        }

        private void LiftBody(Human human, HumanSegment hand, Rigidbody body)
        {
            if (GetGroundManager(human).IsStanding(body.gameObject) || body.tag == "NoLift")
            {
                return;
            }
            float num = 0.5f + 0.5f * Mathf.InverseLerp(0f, 100f, body.mass);
            Vector3 val = (human.targetLiftDirection.ZeroY() * maxPushForce).SetY(Mathf.Max(0f, human.targetLiftDirection.y) * maxLiftForce);
            Vector3 val2 = hand.transform.position - body.worldCenterOfMass;
            float magnitude = val2.magnitude;
            float num2 = num;
            float num3 = 1f;
            float num4 = 1f;
            Carryable component = body.GetComponent<Carryable>();
            if (component != null)
            {
                num2 *= component.liftForceMultiplier;
                num3 = component.forceHalfDistance;
                num4 = component.damping;
                if (num3 <= 0f)
                {
                    throw new InvalidOperationException("halfdistance cant be 0 or less!");
                }
            }
            float num5 = num3 / (num3 + magnitude);
            val *= num2;
            val *= num5;
            body.SafeAddForce(val, ForceMode.Force);
            hand.rigidbody.SafeAddForce(-val * 0.5f, ForceMode.Force);
            human.ragdoll.partChest.rigidbody.SafeAddForce(-val * 0.5f, ForceMode.Force);
            body.SafeAddTorque(-body.angularVelocity * liftDamp * num4, ForceMode.Acceleration);
            val2 = body.angularVelocity;
            Vector3 val3 = -val2.normalized;
            val2 = body.angularVelocity;
            body.SafeAddTorque(val3 * val2.sqrMagnitude * liftDampSqr * num4, ForceMode.Acceleration);
            if (component == null || component.aiming == CarryableAiming.None)
            {
                return;
            }
            Vector3 val4 = human.targetLiftDirection;
            if (component.limitAlignToHorizontal)
            {
                val4.y = 0f;
                val4.Normalize();
            }
            Vector3 val5;
            if (component.aiming == CarryableAiming.ForwardAxis)
            {
                val5 = body.transform.forward;
            }
            else
            {
                val2 = body.worldCenterOfMass - hand.transform.position;
                val5 = val2.normalized;
            }
            Vector3 val6 = val5;
            float aimSpring = component.aimSpring;
            float num6 = (component.aimTorque >= float.PositiveInfinity) ? aimSpring : component.aimTorque;
            if (!component.alwaysForward)
            {
                float num7 = Vector3.Dot(val6, val4);
                if (num7 < 0f)
                {
                    val4 = -val4;
                    num7 = 0f - num7;
                }
                num6 *= Mathf.Pow(num7, component.aimAnglePower);
            }
            else
            {
                float num8 = Vector3.Dot(val6, val4);
                num8 = 0.5f + num8 / 2f;
                num6 *= Mathf.Pow(num8, component.aimAnglePower);
            }
            if (component.aimDistPower != 0f)
            {
                float num9 = num6;
                val2 = body.worldCenterOfMass - hand.transform.position;
                num6 = num9 * Mathf.Pow(val2.magnitude, component.aimDistPower);
            }
            HumanMotion2.AlignToVector(body, val6, val4, aimSpring, num6);
        }

        private void PlaceHand(HumanSegment arm, HumanSegment hand, in Vector3 worldPos, bool active, bool grabbed, Rigidbody grabbedBody, Human human)
        {
            if (!active)
            {
                return;
            }
            Rigidbody rigidbody = hand.rigidbody;
            Vector3 worldCenterOfMass = rigidbody.worldCenterOfMass;
            Vector3 val = worldPos - worldCenterOfMass;
            Vector3 velocity = rigidbody.velocity - human.ragdoll.partBall.rigidbody.velocity;
            float num = armMass;
            float num2 = maxForce;
            if (grabbed)
            {
                if (grabbedBody != null)
                {
                    num += Mathf.Clamp(grabbedBody.mass / 2f, 0f, bodyMass);
                    num2 = Mathf.Lerp(grabMaxForce, climbMaxForce, (human.controls.targetPitchAngle - 50f) / 30f);
                }
                else
                {
                    num += bodyMass;
                    num2 = Mathf.Lerp(grabMaxForce, climbMaxForce, (human.controls.targetPitchAngle - 50f) / 30f);
                }
            }
            float maxAcceleration = num2 / num;
            Vector3 val2 = ConstantAccelerationControl.Solve(val, velocity, maxAcceleration, 0.1f);
            int num3 = 600;
            Vector3 val3 = val2 * num + Vector3.up * gravityForce;
            if (human.grabbedByHuman != null && human.grabbedByHuman.state == HumanState.Climb)
            {
                val3 *= 1.7f;
                num3 *= 2;
            }
            if (!grabbed)
            {
                rigidbody.SafeAddForce(val3, ForceMode.Force);
                human.ragdoll.partHips.rigidbody.SafeAddForce(-val3, ForceMode.Force);
                return;
            }
            Vector3 val4 = human.targetDirection.ZeroY();
            Vector3 normalized = val4.normalized;
            Vector3 val5 = Mathf.Min(0f, Vector3.Dot(normalized, val3)) * normalized;
            Vector3 val6 = val3 - val5;
            Vector3 val7 = val3.SetX(0f).SetZ(0f);
            Vector3 val8 = -val3 * 0.25f;
            Vector3 val9 = -val3 * 0.75f;
            Vector3 val10 = -val3 * 0.1f - val7 * 0.5f - val6 * 0.25f;
            Vector3 val11 = -val7 * 0.2f - val6 * 0.4f;
            if (grabbedBody != null)
            {
                Carryable component = grabbedBody.GetComponent<Carryable>();
                if (component != null)
                {
                    val8 *= component.handForceMultiplier;
                    val9 *= component.handForceMultiplier;
                }
            }
            float num4 = (human.state != HumanState.Climb) ? 1f : Mathf.Clamp01((human.controls.targetPitchAngle - 10f) / 60f);
            Vector3 val12 = Vector3.Lerp(val10, val8, val.y + 0.5f) * num4;
            Vector3 val13 = Vector3.Lerp(val11, val9, val.y + 0.5f) * num4;
            float num5 = Mathf.Abs(val12.y + val13.y);
            if (num5 > num3)
            {
                val12 *= num3 / num5;
                val13 *= num3 / num5;
            }
            human.ragdoll.partChest.rigidbody.SafeAddForce(val12, ForceMode.Force);
            human.ragdoll.partBall.rigidbody.SafeAddForce(val13, ForceMode.Force);
            rigidbody.SafeAddForce(-val12 - val13, ForceMode.Force);
        }

        private Vector3 FindTarget(ScanMem mem, Vector3 worldPos, out Collider targetCollider, HumanMotion2 motion)
        {
            targetCollider = null;
            Vector3 val = worldPos - mem.shoulder;
            Ray val2 = new Ray(mem.shoulder, val.normalized);
            int num = Physics.OverlapCapsuleNonAlloc(val2.origin, worldPos, 0.5f, colliders, motion.grabLayers, QueryTriggerInteraction.Collide);
            int num2 = 0;
            Vector3 val5;
            while (num2 < num)
            {
                Collider val3 = colliders[num2];
                TargetHelper componentInChildren = val3.GetComponentInChildren<TargetHelper>();
                if (componentInChildren != null)
                {
                    Vector3 val4 = componentInChildren.transform.position - worldPos;
                    val5 = Math3d.ProjectPointOnLineSegment(val2.origin, worldPos, componentInChildren.transform.position) - componentInChildren.transform.position;
                    float magnitude = val5.magnitude;
                    if (magnitude < 0.3f)
                    {
                        val5 = componentInChildren.transform.position - mem.hand;
                        if (val5.magnitude < 0.3f)
                        {
                            worldPos = componentInChildren.transform.position;
                            targetCollider = val3;
                            goto IL_0120;
                        }
                    }
                    worldPos += val4 * Mathf.InverseLerp(0.5f, 0.3f, magnitude);
                    goto IL_0120;
                }
                num2++;
                continue;
                IL_0120:
                return worldPos;
            }
            Vector3 val6 = mem.hand + Vector3.ClampMagnitude(worldPos - mem.hand, 0.3f);
            targetCollider = null;
            Vector3 val7 = val6 - mem.pos;
            Ray val8 = new Ray(mem.pos, val7.normalized);
            Debug.DrawRay(val8.origin, val8.direction * val7.magnitude, Color.yellow, 0.2f);
            float num3 = float.PositiveInfinity;
            Vector3 val9 = val6;
            RaycastHit val10 = default(RaycastHit);
            for (float num4 = 0.05f; num4 <= 0.5f; num4 += 0.05f)
            {
                if (!Physics.SphereCast(val8, num4, out val10, val7.magnitude, motion.grabLayers, QueryTriggerInteraction.Collide))
                {
                    continue;
                }
                val5 = val6 - val10.point;
                float magnitude2 = val5.magnitude;
                magnitude2 += num4 / 10f;
                if (val10.collider.tag == "Target")
                {
                    magnitude2 /= 100f;
                }
                else
                {
                    if (num4 > 0.2f)
                    {
                        continue;
                    }
                    val5 = worldPos - mem.shoulder;
                    Vector3 normalized = val5.normalized;
                    val5 = val10.point - mem.shoulder;
                    Vector3 normalized2 = val5.normalized;
                    if (Vector3.Dot(normalized, normalized2) < 0.7f)
                    {
                        continue;
                    }
                }
                if (magnitude2 < num3)
                {
                    num3 = magnitude2;
                    val9 = val10.point;
                    targetCollider = val10.collider;
                }
            }
            if (targetCollider != null)
            {
                Vector3 val11 = val9 - val6;
                val5 = Math3d.ProjectPointOnLineSegment(val8.origin, val6, val9) - val9;
                float magnitude3 = val5.magnitude;
                if (targetCollider.tag == "Target")
                {
                    if (magnitude3 < 0.2f)
                    {
                        val5 = mem.hand - val9;
                        if (val5.magnitude < 0.5f)
                        {
                            worldPos = val9;
                            goto IL_037a;
                        }
                    }
                    worldPos = val6 + val11 * Mathf.InverseLerp(0.5f, 0.2f, magnitude3);
                    targetCollider = null;
                }
                else if (magnitude3 < 0.1f && val11.magnitude < 0.1f)
                {
                    worldPos = val9;
                }
                else
                {
                    worldPos = val6 + val11 * Mathf.InverseLerp(0.2f, 0.1f, magnitude3);
                    targetCollider = null;
                }
            }
            IL_037a:
            mem.pos = val6;
            return worldPos;
        }

        public static GroundManager GetGroundManager(Human human)
        {
            var ext = human.GetExt();
            ext.autoHandGroundManagerTick++;
            if (ext.autoHandGroundManagerTick > 10)
            {
                ext.autoHandGroundManagerTick = 0;
                ext.autoHandGroundManager = human.GetComponent<GroundManager>();
            }
            if (ext.autoHandGroundManager == null)
            {
                ext.autoHandGroundManager = human.GetComponent<GroundManager>();
            }
            return ext.autoHandGroundManager;
        }
    }
}
