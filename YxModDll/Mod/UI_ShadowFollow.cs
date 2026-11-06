using Multiplayer;
using System.Collections.Generic;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public class ShadowFollow
    {
        public Human source;
        public Human target;
        public float delay = 2f;
        public bool followRotation = true;

        private Queue<List<Vector3>> positionHistory;
        private Queue<List<Quaternion>> rotationHistory;
        private Queue<float> timeBuffer;

        public ShadowFollow(Human source, Human target, float delay)
        {
            this.source = source;
            this.target = target;
            this.delay = delay;
            this.positionHistory = new Queue<List<Vector3>>();
            this.rotationHistory = new Queue<List<Quaternion>>();
            this.timeBuffer = new Queue<float>();
        }

        public void Update()
        {
            if (source == null || target == null) return;
            if (source.rigidbodies == null || target.rigidbodies == null) return;
            if (source.rigidbodies.Length == 0 || target.rigidbodies.Length == 0) return;

            float currentTime = Time.time;

            // 记录目标所有骨骼的位置和旋转到缓冲区
            List<Vector3> positions = new List<Vector3>();
            List<Quaternion> rotations = new List<Quaternion>();
            for (int i = 0; i < target.rigidbodies.Length; i++)
            {
                if (target.rigidbodies[i] != null)
                {
                    positions.Add(target.rigidbodies[i].position);
                    rotations.Add(target.rigidbodies[i].rotation);
                }
                else
                {
                    positions.Add(Vector3.zero);
                    rotations.Add(Quaternion.identity);
                }
            }
            positionHistory.Enqueue(positions);
            rotationHistory.Enqueue(rotations);
            timeBuffer.Enqueue(currentTime);

            // 移除过期数据
            while (timeBuffer.Count > 0 && currentTime - timeBuffer.Peek() > delay)
            {
                positionHistory.Dequeue();
                rotationHistory.Dequeue();
                timeBuffer.Dequeue();
            }

            // 应用延迟后的位置和旋转
            if (positionHistory.Count > 0)
            {
                List<Vector3> delayedPositions = positionHistory.Peek();
                List<Quaternion> delayedRotations = rotationHistory.Peek();

                for (int i = 0; i < source.rigidbodies.Length && i < delayedPositions.Count; i++)
                {
                    if (source.rigidbodies[i] != null)
                    {
                        source.rigidbodies[i].MovePosition(delayedPositions[i]);
                        if (followRotation)
                            source.rigidbodies[i].MoveRotation(delayedRotations[i]);
                    }
                }
            }
        }

        public void Clean()
        {
            if (source != null && source.rigidbodies != null)
            {
                foreach (Rigidbody rb in source.rigidbodies)
                {
                    if (rb != null)
                        rb.isKinematic = HumanPhysicsState.KinematicRequired(source, rb);
                }
            }
            // 恢复碰撞体
            if (source != null && source.ragdoll != null)
            {
                YxMod.enThrowing(source, true);
            }
        }

        public void DisableColliders()
        {
            // 禁用碰撞体
            if (source != null && source.ragdoll != null)
            {
                YxMod.enThrowing(source, false);
            }
        }
    }

    public class ShadowFollowManager
    {
        private static List<ShadowFollow> follows = new List<ShadowFollow>();

        public static void StartFollow(Human source, Human target, float delay = 2f)
        {
            StopFollow(source);

            var follow = new ShadowFollow(source, target, delay);
            follows.Add(follow);

            // 禁用物理
            if (source.rigidbodies != null)
            {
                foreach (Rigidbody rb in source.rigidbodies)
                {
                    if (rb != null)
                    {
                        rb.isKinematic = true;
                    }
                }
            }
            // 禁用碰撞体
            follow.DisableColliders();
        }

        public static void StopFollow(Human source)
        {
            var follow = GetFollow(source);
            if (follow != null)
            {
                follows.Remove(follow);
                follow.Clean();
            }
        }

        public static bool IsFollowing(Human human)
        {
            return GetFollow(human) != null;
        }

        public static ShadowFollow GetFollow(Human human)
        {
            for (int i = 0; i < follows.Count; i++)
                if (follows[i].source == human) return follows[i];
            return null;
        }

        public static void UpdateAll()
        {
            for (int i = follows.Count - 1; i >= 0; i--)
            {
                if (follows[i].source == null || follows[i].target == null)
                {
                    var follow = follows[i];
                    follows.RemoveAt(i);
                    follow.Clean();
                }
                else
                {
                    follows[i].Update();
                }
            }
        }
    }

    internal class UI_ShadowFollow
    {
        private static Vector2 wuti_scrollPosition;
        private static string delayInput = "2.0";
        public static int humanID = -1;
        public static int yuan_humanID = 1;
        public static string yuan_humanToken = "";
        public static int left = UI_Main.shadowFollowUI_left;
        public static int top = UI_Main.shadowFollowUI_top;

        public static void SetSourceHuman(Human sourceHuman, int fallbackIndex)
        {
            yuan_humanID = fallbackIndex;
            yuan_humanToken = Chat.GetHumanTargetToken(sourceHuman);
            humanID = -1;
            wuti_scrollPosition = Vector2.zero;
        }

        public static void SetSourceHumanByListIndex(int sourceIndex)
        {
            SetSourceHuman(UI.GetHumanByListIndex(sourceIndex, true), sourceIndex);
        }

        public static void CreatUI()
        {
            CreatUI(UI_Main.shadowFollowUI_kuan, UI_Main.shadowFollowUI_gao - UI_Windows.biaotiUiheight);
        }

        internal static void CreatUI(float kehuquWeith, float kehuquHeight)
        {

            Rect humanlistRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(humanlistRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(humanlistRect);

            // 延迟设置（加减按钮）
            float delayValue = float.TryParse(delayInput, out float dv) ? dv : 2f;
            GUILayout.BeginHorizontal();
            UI.Label("延迟:", GUILayout.Width(40));
            if (UI.Button("-", GUILayout.Width(25)))
            {
                delayValue = Mathf.Max(0.1f, delayValue - 0.1f);
                delayInput = delayValue.ToString("F1");
            }
            UI.Label($"{delayValue:F1}秒", GUILayout.Width(50));
            if (UI.Button("+", GUILayout.Width(25)))
            {
                delayValue = Mathf.Min(10f, delayValue + 0.1f);
                delayInput = delayValue.ToString("F1");
            }
            if (UI.Button("重置", GUILayout.Width(45)))
            {
                delayValue = 2f;
                delayInput = "2.0";
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(5);

            // 状态显示
            var yuanHuman = UI.GetHumanByTargetTokenOrListIndex(yuan_humanToken, yuan_humanID, true);
            var currentFollow = yuanHuman != null ? ShadowFollowManager.GetFollow(yuanHuman) : null;

            if (currentFollow != null && currentFollow.target != null)
            {
                string targetName = currentFollow.target.player != null ? currentFollow.target.player.host.name : currentFollow.target.name;
                UI.Label($"跟随中: {targetName}", UI.styleLabel());
                // 实时更新延迟
                if (float.TryParse(delayInput, out float d))
                {
                    currentFollow.delay = Mathf.Clamp(d, 0.1f, 10f);
                }
            }
            else
            {
                UI.Label("选择目标开始跟随:", UI.styleLabel());
            }

            GUILayout.Space(5);

            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandWidth(true));

            int i = humanID;
            string targetToken;
            if (UI.TryCreatHumanListTargetToken(ref i, false, out targetToken) && humanID != i)
            {
                humanID = i;
                YingZiGenSui(yuan_humanToken, targetToken, yuan_humanID, humanID);
                humanID = -1;
            }

            GUILayout.EndScrollView();
            GUILayout.Space(5);
            UI.CreatAnNiu("取消跟随", false, QuXiaoYingZiGenSui);
            GUILayout.EndArea();
        }

        public static void YingZiGenSui(int yuanhuman, int inthuman)
        {
            YingZiGenSui(UI.GetHumanTargetTokenByListIndex(yuanhuman, true), UI.GetHumanTargetTokenByListIndex(inthuman, false), yuanhuman, inthuman);
        }

        private static void YingZiGenSui(string sourceToken, string targetToken, int sourceIndex, int targetIndex)
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(sourceToken, sourceIndex, true);
            Human targetHuman = UI.GetHumanByTargetTokenOrListIndex(targetToken, targetIndex, false);
            if (sourceHuman == null || targetHuman == null)
            {
                return;
            }
            float delay = float.TryParse(delayInput, out float d) ? Mathf.Clamp(d, 0.1f, 10f) : 2f;

            if (NetGame.isServer || NetGame.isLocal)
            {
                ShadowFollowManager.StartFollow(sourceHuman, targetHuman, delay);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("syf"), $"{Chat.GetHumanTargetToken(sourceHuman)}|{Chat.GetHumanTargetToken(targetHuman)}|{delay}");
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.ShadowFollow)) return;
            UI_Main.ShowShadowFollowUI = false;
            UI_CaiDan.JiXu();
        }

        public static void QuXiaoYingZiGenSui()
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(yuan_humanToken, yuan_humanID, true);
            if (sourceHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                ShadowFollowManager.StopFollow(sourceHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qsyf"), Chat.GetHumanTargetToken(sourceHuman));
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.ShadowFollow)) return;
            UI_Main.ShowShadowFollowUI = false;
            UI_CaiDan.JiXu();
        }
    }
}
