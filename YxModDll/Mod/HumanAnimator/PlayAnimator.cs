using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using YxModDll.Patches;

namespace YxModDll.Mod.HumanAnimator
{
    internal class PlayAnimator : MonoBehaviour
    {
        private static string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Animator");
        public static Dictionary<DONGZUO_State, List<BoneFrameData[]>> cache = new();
        private static readonly HashSet<DONGZUO_State> loadingStates = new HashSet<DONGZUO_State>();
        public static PlayAnimator instance;

        // 骨骼名称映射
        private static readonly Dictionary<string, BoneId> BoneNameToId = new(StringComparer.OrdinalIgnoreCase)
        {
            { "Hips", BoneId.Hips },
            { "Waist", BoneId.Waist },
            { "Chest", BoneId.Chest },
            { "Head", BoneId.Head },

            { "LeftArm", BoneId.LeftArm },
            { "LeftForearm", BoneId.LeftForearm },
            { "LeftHand", BoneId.LeftHand },

            { "RightArm", BoneId.RightArm },
            { "RightForearm", BoneId.RightForearm },
            { "RightHand", BoneId.RightHand },

            { "LeftThigh", BoneId.LeftThigh },
            { "LeftLeg", BoneId.LeftLeg },
            { "LeftFoot", BoneId.LeftFoot },

            { "RightThigh", BoneId.RightThigh },
            { "RightLeg", BoneId.RightLeg },
            { "RightFoot", BoneId.RightFoot },
        };

        private void Awake()
        {
            instance = this;
            HffMod.Interop.ModChannel.Message += EmoteWheelProtocol.Receive;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += SceneChanged;
        }

        private static void SceneChanged(UnityEngine.SceneManagement.Scene previous, UnityEngine.SceneManagement.Scene next)
        {
            foreach (Human human in Human.all)
            {
                if (human == null) continue;
                if (human.GetExt().wheelEmote) StopWheel(human, false);
                else if (NetGame.isClient) PoseScalePlayback.End(human);
            }
        }

        private void OnDestroy()
        {
            foreach (Human human in Human.all)
                if (human != null && human.GetExt().wheelEmote) StopWheel(human, false);
            HffMod.Interop.ModChannel.Message -= EmoteWheelProtocol.Receive;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= SceneChanged;
            if (instance == this) instance = null;
        }

        // 从二进制文件加载动作
        public bool LoadFromBinary(DONGZUO_State state)
        {
            string dhpath = GetPath(state);
            if (!File.Exists(dhpath))
                return false;

            var frames = new List<BoneFrameData[]>();
            using (BinaryReader reader = new(File.Open(dhpath, FileMode.Open)))
            {
                SortedDictionary<int, BoneFrameData[]> frameDict = new();

                while (reader.BaseStream.Position < reader.BaseStream.Length)
                {
                    try
                    {
                        int frameIndex = reader.ReadInt32();
                        string boneName = reader.ReadString();

                        float x = reader.ReadSingle();
                        float y = reader.ReadSingle();
                        float z = reader.ReadSingle();
                        float qx = reader.ReadSingle();
                        float qy = reader.ReadSingle();
                        float qz = reader.ReadSingle();
                        float qw = reader.ReadSingle();

                        if (!BoneNameToId.TryGetValue(boneName, out BoneId boneId))
                            continue; // 未知骨骼，直接丢弃

                        if (!frameDict.TryGetValue(frameIndex, out var arr))
                        {
                            arr = new BoneFrameData[(int)BoneId.Count];
                            frameDict[frameIndex] = arr;
                        }

                        arr[(int)boneId] = new BoneFrameData
                        {
                            Bone = boneId,
                            Position = new Vector3(x, y, z),
                            Rotation = new Quaternion(qx, qy, qz, qw)
                        };
                    }
                    catch { break; }
                }

                foreach (var kv in frameDict)
                    frames.Add(kv.Value);
            }

            cache[state] = frames;
            return true;
        }

        private void Start()
        {
            // 改为按需加载，避免启动时一次性把全部动作读入内存。
        }
        public static bool EnsureStateLoaded(DONGZUO_State stateEnum)
        {
            if (cache.TryGetValue(stateEnum, out var frames) && frames != null && frames.Count > 0)
            {
                return true;
            }

            if (instance == null)
            {
                return false;
            }

            string dzpath = GetPath(stateEnum);
            if (File.Exists(dzpath))
            {
                return instance.LoadFromBinary(stateEnum);
            }

            if (!loadingStates.Contains(stateEnum))
            {
                loadingStates.Add(stateEnum);
                instance.StartCoroutine(instance.PreloadState(stateEnum));
            }

            return cache.TryGetValue(stateEnum, out frames) && frames != null && frames.Count > 0;
        }

        // 预缓存每个动作
        private IEnumerator PreloadState(DONGZUO_State stateEnum)
        {
            try
            {
                string dzpath = GetPath(stateEnum);
                if (File.Exists(dzpath))
                {
                    LoadFromBinary(stateEnum);
                }
                else
                {
                    string filename = stateEnum.ToString();
                    if (Enum.IsDefined(typeof(DONGZUO_State), stateEnum))
                    {
                        Debug.Log($"📥 动画 {filename} 不存在，开始下载...");

                        string[] urls = {
                            "https://gitee.com/feiyuuy2019/YxModDll-mirror/raw/master/Animator/" + filename,
                            "https://cdn.jsdelivr.net/gh/kang-png/YxModDll-Static@main/Animator/" + filename,
                            "https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/Animator/" + filename
                        };
                        bool success = false;
                        foreach (var url in urls)
                        {
                            yield return DownloadFile(url, dzpath);
                            if (File.Exists(dzpath))
                            {
                                success = true;
                                break;
                            }
                        }

                        if (success)
                        {
                            LoadFromBinary(stateEnum);
                            Debug.Log($"✅ {filename} 下载并缓存完成");
                        }
                        else
                        {
                            Debug.LogWarning($"⚠ 下载 {filename} 失败，尝试了所有 URL");
                        }
                    }
                    else
                    {
                        Debug.LogWarning($"⚠ 没有 {filename} 的下载地址");
                    }
                }
            }
            finally
            {
                loadingStates.Remove(stateEnum);
            }
        }

        internal static IEnumerator DownloadFile(string url, string savePath)
        {

            using (UnityWebRequest webRequest = UnityWebRequest.Get(url))
            {
                yield return webRequest.SendWebRequest();

                bool isError = false;
#if UNITY_2020_1_OR_NEWER
                isError = webRequest.result != UnityWebRequest.Result.Success;
#else
                isError = webRequest.isNetworkError || webRequest.isHttpError;
#endif

                if (isError)
                {
                    Debug.LogError($"❌ 下载失败：{webRequest.error}（URL：{url}）");
                    yield break;
                }

                try
                {
                    string dir = Path.GetDirectoryName(savePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    File.WriteAllBytes(savePath, webRequest.downloadHandler.data);
                    Debug.Log($"📥 文件下载成功（大小：{webRequest.downloadHandler.data.Length}字节）");
                }
                catch (Exception ex)
                {
                    Debug.LogError($"❌ 保存文件失败：{ex.Message}（路径：{savePath}）");
                }
            }
        }

        private static string GetPath(DONGZUO_State type)
        {
            return Path.Combine(path, type.ToString());
        }

        private void Update()
        {
            if (!NetGame.isServer) return;
            foreach (Human human in Human.all)
            {
                if (human == null || human.controls == null) continue;
                var ext = human.GetExt();
                int buttons = (human.controls.leftGrab ? 1 : 0) | (human.controls.rightGrab ? 2 : 0);
                bool pressed = (buttons & ~ext.previousEmoteGrabButtons) != 0;
                ext.previousEmoteGrabButtons = buttons;
                if (!human.controls.unconscious) ext.interruptedHeldY = false;
                if (ext.bofangdonghua && ext.animator != null && ext.animator.Layered)
                {
                    // Guests' grab presses arrive through normal player input. Also catch a
                    // local click shorter than a physics tick, outside menu input.
                    if (human == Human.Localplayer && !EmoteWheel.BlockGameplayInput && !NetChat.typing &&
                        !UI_Main.ShowShuBiao && MenuSystem.instance != null && MenuSystem.instance.state == MenuSystemState.Inactive)
                        pressed |= Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
                    if (pressed)
                    {
                        if (ext.wheelEmote) StopWheel(human);
                        else
                        {
                            ext.bofangdonghua = false;
                            ext.animator.isPlaying = false;
                        }
                        ext.interruptedHeldY = human.controls.unconscious;
                        continue;
                    }
                }
                if (ext.wheelEmote)
                {
                    bool inRoom = EmoteWheelProtocol.IsHostRoom;
                    if (inRoom && CanWheel(human) && !human.controls.unconscious &&
                        (ext.animator != null && ext.animator.Layered || !human.controls.jump && human.controls.walkSpeed < 0.1f))
                    {
                        if (ext.animator != null && (ext.animator.isPlaying || loadingStates.Contains(ext.animator.state)))
                            continue;
                        // A failed first download should release the pending request.
                        if (ext.animator != null && cache.TryGetValue(ext.animator.state, out var frames) && frames.Count > 0)
                            continue;
                    }
                    StopWheel(human, inRoom && human.state != HumanState.Dead && human.state != HumanState.Spawning);
                }

                if (!human.controls.unconscious)
                {
                    ext.bofangdonghua = false;
                    continue;
                }
                if (ext.ntp || ext.interruptedHeldY) continue;
                if (!UI_GongNeng.Y_KaiGuan)
                {
                    ext.numY = 0;
                    ext.bofangdonghua = false;
                    continue;
                }
                if (!ext.bofangdonghua) StartNumber(human, ext.numY, ext.layeredY && ext.ZiDingYiY);
            }
        }

        private bool StartNumber(Human human, int number, bool layered)
        {
            if (!EmoteCatalog.TryGet(number, out var clip)) return false;
            human.GetExt().bofangdonghua = true;
            float speed = clip.State == DONGZUO_State.PeakBackFlip ? 0.5f : number == 28 ? 1.5f : 1f;
            PlayAnimationFromFile(human, clip.State, speed, layered: layered);
            return true;
        }

        private static bool CanWheel(Human human)
        {
            var ext = human.GetExt();
            return UI_GongNeng.Y_KaiGuan && ext.ZiDingYiY && !ext.ntp &&
                human.ragdoll != null && human.state != HumanState.Dead && human.state != HumanState.Spawning;
        }

        internal static void RequestWheel(Human human, int number, bool layered, BoneFrameData[] frame = null, float[] scales = null)
        {
            if (!EmoteWheelProtocol.IsHostRoom || instance == null || human == null || human.controls == null) return;
            var ext = human.GetExt();
            if (number == EmoteWheelProtocol.SetYMode) { ext.layeredY = layered; return; }
            if (frame == null && number == 0) { StopWheel(human); return; }
            if (frame == null && !EmoteCatalog.TryGet(number, out _)) return;
            if (!CanWheel(human))
            {
                Chat.TiShi(human.player.host, "当前角色状态或房间的自定义 Y 权限不允许播放表情。");
                return;
            }
            if (human.controls.unconscious) return;
            StopWheel(human);
            if (ext.bofangdonghua) return;
            if (frame == null) ext.wheelEmote = instance.StartNumber(human, number, layered);
            else
            {
                ext.bofangdonghua = ext.wheelEmote = true;
                PrepareAnimator(human, layered, 1f, false).SetPose(frame);
                PoseScalePlayback.Begin(human, scales, layered);
            }
        }

        internal static void StopWheel(Human human, bool restorePose = true)
        {
            var ext = human.GetExt();
            if (!ext.wheelEmote) return;
            ext.wheelEmote = false;
            ext.bofangdonghua = false;
            if (ext.animator != null) ext.animator.FinishWheel(restorePose);
            PoseScalePlayback.End(human);
        }

        public void PlayAnimationFromFile(Human human, DONGZUO_State type, float speed = 1.0f, bool loop = true, bool layered = false)
        {
            if (human == null)
            {
                Debug.LogError("Human 为空！");
                return;
            }

            PrepareAnimator(human, layered, speed, loop).state = type;
        }

        private static SmoothAnimator PrepareAnimator(Human human, bool layered, float speed, bool loop)
        {
            SmoothAnimator animator = human.gameObject.GetComponent<SmoothAnimator>();
            if (animator == null) animator = human.gameObject.AddComponent<SmoothAnimator>();
            animator.human = human;
            HumanStateExt ext = human.GetExt();
            if (ext != null)
            {
                ext.animator = animator;
            }
            animator.isPlaying = false;
            animator.Layered = layered;
            animator.playbackSpeed = speed;
            animator.loop = loop;
            return animator;
        }

    }
}
