using System.Collections.Generic;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod.HumanAnimator
{
    public class SmoothAnimator : MonoBehaviour
    {
        public Human human;

        private List<BoneFrameData[]> _frameBoneArray;

        private float gaodu;
       
        public float playbackSpeed = 1.0f;
        public bool loop = false;

        private Vector3 JiZhunPos = new Vector3();
        private Quaternion JiZhunRot = new Quaternion();
        private Rigidbody[] boneRigidbodies = new Rigidbody[(int)BoneId.Count];
        private float playbackTime = 0f;
        private float expressionTime;
        private SpringJoint hipSpring;
        private float savedSpringRange;
        private float savedBallAngularLimit;
        private float ballRadius;
        private bool jumpHeld;
        private struct LimbState
        {
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal bool Kinematic, Collisions;
        }
        private LimbState[] entryPose;
        internal bool MovingPose => entryPose != null;
        private const float ExpressionBlend = 0.25f;
        private const float NormalWalkSpeed = 3f;

        // 总帧数
        private int _totalFrameCount;
        // 每帧的时间间隔
        private float _frameInterval;
        private bool _holdFinalPose;
        internal bool Layered { get; set; }

        private DONGZUO_State _state;
        public DONGZUO_State state
        {
            get
            {
                return _state;
            }
            set
            {
                _state = value;

                PlayAnimator.EnsureStateLoaded(state);
                PlayAnimator.cache.TryGetValue(state, out _frameBoneArray);
                isPlaying = BindFrames();
            }
        }

        internal void SetPose(BoneFrameData[] frame)
        {
            _frameBoneArray = new List<BoneFrameData[]> { frame };
            _totalFrameCount = 1;
            _frameInterval = Time.fixedDeltaTime;
            _holdFinalPose = true;
            gaodu = 0;
            isPlaying = true;
            if (!Layered)
            {
                var ball = human.ragdoll.partBall;
                JiZhunPos = ball.rigidbody.position - Vector3.up * ball.collider.bounds.extents.y;
                JiZhunRot = Facing;
            }
        }

        private bool BindFrames()
        {
            _totalFrameCount = _frameBoneArray?.Count ?? 0;
            if (_totalFrameCount == 0)
                return false;

            _frameInterval = (state == DONGZUO_State.YaoBaiWuBu || state == DONGZUO_State.BaWangLong)
                ? 1f / 24f : Time.fixedDeltaTime;
            bool isPeak = state >= DONGZUO_State.PeakSalute && state <= DONGZUO_State.PeakCinema;
            if (isPeak)
                _frameInterval = 1f / 60f;
            _holdFinalPose = isPeak && !loop;
            gaodu = isPeak ? -0.2f : GetStateHeightOffset(state);
            return true;
        }

        private bool _isPlaying;
        public bool isPlaying
        {
            get { return _isPlaying; }
            set
            {
                if (!_isPlaying && value)
                {
                    Play();
                }
                if (_isPlaying && !value)
                {
                    Stop();
                }
                _isPlaying = value;
            }
        }
        private void BindBodies()
        {
            if (human == null)
            {
                Debug.LogError("没有绑定 Human，脚本停用");
                enabled = false;
                return;
            }
            var ragdoll = human.ragdoll;
            hipSpring = ragdoll.partBall.rigidbody.GetComponent<SpringJoint>();
            boneRigidbodies[(int)BoneId.Hips] = ragdoll.partHips.rigidbody;
            boneRigidbodies[(int)BoneId.Waist] = ragdoll.partWaist.rigidbody;
            boneRigidbodies[(int)BoneId.Chest] = ragdoll.partChest.rigidbody;
            boneRigidbodies[(int)BoneId.Head] = ragdoll.partHead.rigidbody;

            boneRigidbodies[(int)BoneId.LeftArm] = ragdoll.partLeftArm.rigidbody;
            boneRigidbodies[(int)BoneId.LeftForearm] = ragdoll.partLeftForearm.rigidbody;
            boneRigidbodies[(int)BoneId.LeftHand] = ragdoll.partLeftHand.rigidbody;

            boneRigidbodies[(int)BoneId.RightArm] = ragdoll.partRightArm.rigidbody;
            boneRigidbodies[(int)BoneId.RightForearm] = ragdoll.partRightForearm.rigidbody;
            boneRigidbodies[(int)BoneId.RightHand] = ragdoll.partRightHand.rigidbody;

            boneRigidbodies[(int)BoneId.LeftThigh] = ragdoll.partLeftThigh.rigidbody;
            boneRigidbodies[(int)BoneId.LeftLeg] = ragdoll.partLeftLeg.rigidbody;
            boneRigidbodies[(int)BoneId.LeftFoot] = ragdoll.partLeftFoot.rigidbody;

            boneRigidbodies[(int)BoneId.RightThigh] = ragdoll.partRightThigh.rigidbody;
            boneRigidbodies[(int)BoneId.RightLeg] = ragdoll.partRightLeg.rigidbody;
            boneRigidbodies[(int)BoneId.RightFoot] = ragdoll.partRightFoot.rigidbody;
        }

        private Vector3[] now_rigi_positions ;
        private Quaternion[] now_rigi_rotations ;

        public void Play()
        {
            playbackTime = 0f;
            expressionTime = 0f;
            if (boneRigidbodies[(int)BoneId.Hips] == null) BindBodies();
            if (Layered)
            {
                BeginMovingPose();
                return;
            }
            JiZhunPos = human.transform.position + new Vector3(0, gaodu, 0) ;
            JiZhunRot = human.ragdoll.partHead.transform.rotation;


            now_rigi_positions = new Vector3[human.rigidbodies.Length];
            now_rigi_rotations = new Quaternion[human.rigidbodies.Length];
            
            for (int i = 0; i < human.rigidbodies.Length; i++)
            {
                now_rigi_positions[i] = human.rigidbodies[i].transform.position;
                now_rigi_rotations[i] = human.rigidbodies[i].transform.rotation;
                human.rigidbodies[i].isKinematic = true;
            }

        }
        internal void FinishWheel(bool restorePose)
        {
            if (!_isPlaying) return;
            Stop(restorePose);
            _isPlaying = false;
        }

        private void Stop(bool restorePose = true)
        {
            if (Layered)
            {
                EndMovingPose();
                return;
            }

            for (int i = 0; i < human.rigidbodies.Length; i++)
            {
                Rigidbody rb = human.rigidbodies[i];
                if (restorePose)
                {
                    rb.position = now_rigi_positions[i];
                    rb.rotation = now_rigi_rotations[i];
                }
                
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;

                rb.isKinematic = false;
            }
            now_rigi_positions = null;
            now_rigi_rotations = null;
        }
        private float GetStateHeightOffset(DONGZUO_State s)
        {
            switch (s)
            {
                case DONGZUO_State.TuoMaSi: return -0.1f;
                case DONGZUO_State.PiLiWuDongJie: return -0.2f;
                case DONGZUO_State.JiaoChaTiaoYue: return -0.3f;
                case DONGZUO_State.YangWoQiZuo: return -0.2f;
                case DONGZUO_State.FuWoCheng: return -0.1f;
                case DONGZUO_State.XiHaWu: return -0.3f;
                case DONGZUO_State.XiHaWu2: return -0.3f;
                case DONGZUO_State.XiHaWu3: return -0.2f;
                case DONGZUO_State.TouXuan: return -0.1f;
                case DONGZUO_State.MuMaTi: return -0.2f;
                case DONGZUO_State.KaiHeTiao: return -0.2f;
                case DONGZUO_State.YaoBaiWu: return -0.2f;
                case DONGZUO_State.SangBaWu: return -0.2f;
                case DONGZUO_State.SangBaWu2: return -0.2f;
                case DONGZUO_State.DianTunWu: return -0.2f;
                case DONGZUO_State.QuanJi: return -0.2f;
                case DONGZUO_State.QiMaWu: return -0.2f;
                case DONGZUO_State.HeiYingTaoWuBu: return -0.3f;
                case DONGZUO_State.YaoBaiWuBu:
                case DONGZUO_State.BaWangLong:
                case DONGZUO_State.ManPao: return -0.2f;
                default: return 0f;
            }
        }

        private Quaternion Facing => Quaternion.Euler(0f, human.controls.targetYawAngle, 0f);

        private void BeginMovingPose()
        {
            var ball = human.ragdoll.partBall.rigidbody;
            ballRadius = human.ragdoll.partBall.collider.bounds.extents.y;
            savedBallAngularLimit = ball.maxAngularVelocity;
            if (ballRadius > 0f)
                ball.maxAngularVelocity = Mathf.Max(savedBallAngularLimit, NormalWalkSpeed / ballRadius);
            var inverse = Quaternion.Inverse(Facing);
            entryPose = new LimbState[boneRigidbodies.Length];
            for (int i = 0; i < boneRigidbodies.Length; i++)
            {
                var body = boneRigidbodies[i];
                entryPose[i] = new LimbState
                {
                    Position = inverse * (body.position - ball.position),
                    Rotation = inverse * body.rotation,
                    Kinematic = body.isKinematic,
                    Collisions = body.detectCollisions
                };
                body.isKinematic = true;
                body.detectCollisions = false;
            }
            if (hipSpring != null)
            {
                savedSpringRange = hipSpring.maxDistance;
                // Leave slack for the animated hips, while the ball collides with the level.
                hipSpring.maxDistance = Mathf.Max(8f, savedSpringRange);
            }
            jumpHeld = false;
        }

        private void EndMovingPose()
        {
            if (!MovingPose) return;
            var saved = entryPose;
            entryPose = null;
            var ball = human.ragdoll.partBall.rigidbody;
            ball.maxAngularVelocity = savedBallAngularLimit;
            Quaternion facing = Facing;
            for (int i = 0; i < saved.Length; i++)
            {
                var body = boneRigidbodies[i];
                if (body == null) continue;
                body.position = ball.position + facing * saved[i].Position;
                body.rotation = facing * saved[i].Rotation;
                body.isKinematic = saved[i].Kinematic || HumanPhysicsState.KinematicRequired(human, body);
                body.detectCollisions = saved[i].Collisions;
                if (!body.isKinematic)
                {
                    body.velocity = ball.velocity;
                    body.angularVelocity = Vector3.zero;
                }
            }
            if (hipSpring != null) hipSpring.maxDistance = savedSpringRange;
        }

        private void OnDisable()
        {
            if (MovingPose) FinishWheel(false);
        }

        internal void MoveBall()
        {
            var root = human.ragdoll.partBall.rigidbody;
            if (root.isKinematic) return;
            Vector3 horizontal = Vector3.ProjectOnPlane(root.velocity, Vector3.up);
            Vector3 desired = Vector3.ClampMagnitude(human.controls.walkDirection, Mathf.Clamp01(human.controls.walkSpeed)) * NormalWalkSpeed;
            if (human.onGround || desired.sqrMagnitude > 0f)
            {
                float acceleration = human.onGround ? 20f : 5f;
                Vector3 change = Vector3.ClampMagnitude(desired - horizontal, acceleration * Time.fixedDeltaTime);
                root.AddForce(change, ForceMode.VelocityChange);
                if (human.onGround && ballRadius > 0f)
                    root.angularVelocity = Vector3.Cross(Vector3.up, horizontal + change) / ballRadius;
            }
            if (human.controls.jump && !jumpHeld && human.onGround)
                root.AddForce(Vector3.up * 5f, ForceMode.VelocityChange);
            jumpHeld = human.controls.jump;
            human.jump = false;
        }

        private void FixedUpdate()
        {
            var ext = human.GetExt();
            if (ext.wheelEmote && !EmoteWheelProtocol.IsHostRoom)
                PlayAnimator.StopWheel(human, false);
            bool requested = ext.bofangdonghua;
            if (requested && _totalFrameCount == 0 && PlayAnimator.cache.TryGetValue(state, out _frameBoneArray))
                BindFrames();

            isPlaying = requested && _totalFrameCount > 0;
            if (!isPlaying) return;
            playbackTime += Time.fixedDeltaTime * playbackSpeed;
            if (_holdFinalPose)
                playbackTime = Mathf.Min(playbackTime, (_totalFrameCount - 1) * _frameInterval);
            // The backflip ends in a landing pose. Give it six source frames to return
            // to its takeoff pose so the loop boundary does not look like a second, faster turn.
            int returnFrames = loop && state == DONGZUO_State.PeakBackFlip ? 6 : 1;
            float duration = (_totalFrameCount - 1 + returnFrames) * _frameInterval;
            if (playbackTime >= duration)
            {
                if (!loop)
                {
                    isPlaying = false;
                    return;
                }
                playbackTime %= duration;
            }
            float frameTime = playbackTime / _frameInterval;
            int prevIndex = Mathf.Min(Mathf.FloorToInt(frameTime), _totalFrameCount - 1);
            int nextIndex = prevIndex + 1;
            float t = frameTime - prevIndex;
            if (nextIndex == _totalFrameCount)
            {
                nextIndex = loop ? 0 : prevIndex;
                t /= returnFrames;
            }
            var prevFrame = _frameBoneArray[prevIndex];
            var nextFrame = _frameBoneArray[nextIndex];
            float poseWeight = 1f;
            if (Layered)
            {
                expressionTime = Mathf.Min(expressionTime + Time.fixedDeltaTime, ExpressionBlend);
                var ball = human.ragdoll.partBall;
                JiZhunPos = ball.rigidbody.position - Vector3.up * ball.collider.bounds.extents.y;
                JiZhunRot = Facing;
                poseWeight = expressionTime / ExpressionBlend;
            }
            for (int i = 0; i < (int)BoneId.Count; i++)
            {
                Rigidbody rb = boneRigidbodies[i];
                if (rb == null) continue;
                var prevData = prevFrame[i];
                var nextData = nextFrame[i];
                Vector3 localPos = Vector3.Lerp(prevData.Position, nextData.Position, t);
                Quaternion localRot = Quaternion.Lerp(prevData.Rotation, nextData.Rotation, t);
                Vector3 worldPos = JiZhunPos + JiZhunRot * localPos;
                Quaternion worldRot = JiZhunRot * localRot;
                if (MovingPose && poseWeight < 1f)
                {
                    var start = entryPose[i];
                    worldPos = Vector3.Lerp(human.ragdoll.partBall.rigidbody.position + JiZhunRot * start.Position, worldPos, poseWeight);
                    worldRot = Quaternion.Slerp(JiZhunRot * start.Rotation, worldRot, poseWeight);
                }
                rb.MovePosition(worldPos);
                rb.MoveRotation(worldRot);

            }
            
        }
    }
}
