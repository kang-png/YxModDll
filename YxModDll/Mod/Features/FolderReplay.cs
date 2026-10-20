using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using YxModDll.Patches;

namespace YxModDll.Mod.Features
{
    internal struct ReplayFrame
    {
        public float walkForward;
        public float walkRight;
        public bool jump;
        public float leftExtend;
        public float rightExtend;
        public float cameraPitch;
        public float cameraYaw;
        public bool unconscious;
    }

    public static class FolderReplay
    {
        private const int MaxSlot = 9;
        private const string FolderName = "YxMod录制";
        private const string RemoteFolderName = "YxMod录制";
        private static readonly KeyCode ReplayModifierKey = KeyCode.U;
        private static readonly KeyCode RecordModifierKey = KeyCode.J;  // 录制修饰键

        private static readonly char[] SplitChars = new char[] { ' ', '	', ',' };
        private static readonly List<ReplayFrame> currentFrames = new List<ReplayFrame>();
        private static readonly HashSet<int> downloadingSlots = new HashSet<int>();
        private static readonly Dictionary<int, string[]> fileDownloadUrls = BuildDownloadUrls();

        // 录制相关字段
        private static bool isRecording = false;
        private static int recordingSlot = -1;
        private static List<ReplayFrame> recordingFrames = new List<ReplayFrame>();

        private static int currentSlot = -1;
        private static int currentFrameIndex = 0;
        private static int lastRequestedSlot = -1;
        private static bool hasPlaybackYawOffset;
        private static float playbackYawOffset;
        private static Human unconsciousHuman;

        public static bool IsPlaying
        {
            get { return currentSlot > 0 && currentFrames.Count > 0; }
        }

        public static bool IsRecording
        {
            get { return isRecording; }
        }

        public static bool IsReplayComboHeld()
        {
            if (!Input.GetKey(ReplayModifierKey))
            {
                return false;
            }

            for (int i = 1; i <= MaxSlot; i++)
            {
                if (Input.GetKey(GetAlphaKey(i)) || Input.GetKey(GetKeypadKey(i)))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsRecordComboHeld()
        {
            if (!Input.GetKey(RecordModifierKey))
            {
                return false;
            }

            for (int i = 1; i <= MaxSlot; i++)
            {
                if (Input.GetKey(GetAlphaKey(i)) || Input.GetKey(GetKeypadKey(i)))
                {
                    return true;
                }
            }

            return false;
        }

        public static void TryHandleHotkeys()
        {
            if (NetChat.typing || MenuSystem.keyboardState != KeyboardState.None)
            {
                return;
            }

            if (Input.GetKey(RecordModifierKey))
            {
                for (int i = 1; i <= MaxSlot; i++)
                {
                    if (Input.GetKeyDown(GetAlphaKey(i)) || Input.GetKeyDown(GetKeypadKey(i)))
                    {
                        ToggleRecordSlot(i);
                        break;
                    }
                }
                return;
            }

            // 处理回放快捷键 (U + 数字)
            if (Input.GetKey(ReplayModifierKey))
            {
                for (int i = 1; i <= MaxSlot; i++)
                {
                    if (Input.GetKeyDown(GetAlphaKey(i)) || Input.GetKeyDown(GetKeypadKey(i)))
                    {
                        ToggleSlot(i);
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// 切换录制槽位
        /// </summary>
        public static void ToggleRecordSlot(int slot)
        {
            if (slot < 1 || slot > MaxSlot)
            {
                return;
            }

            if (IsPlaying)
            {
                Tip("请先停止回放再开始录制");
                return;
            }

            if (isRecording)
            {
                if (recordingSlot == slot)
                {
                    // 停止录制并保存
                    StopRecordingAndSave();
                }
                else
                {
                    Tip($"正在录制动作 {recordingSlot}，请先停止当前录制");
                }
            }
            else
            {
                // 开始录制前检查文件是否存在，提示用户
                string folderPath = GetFolderPath();
                string filePath = Path.Combine(folderPath, slot.ToString() + ".txt");
                if (File.Exists(filePath))
                {
                    Tip($"动作 {slot} 已有录制文件，将覆盖保存");
                }
                StartRecording(slot);
            }
        }

        /// <summary>
        /// 开始录制
        /// </summary>
        private static void StartRecording(int slot)
        {
            recordingFrames.Clear();
            recordingSlot = slot;
            isRecording = true;
            Tip($"开始录制动作 {slot}，按 J+{slot} 停止录制");
        }

        /// <summary>
        /// 停止录制并保存到文件
        /// </summary>
        private static void StopRecordingAndSave()
        {
            if (!isRecording)
            {
                return;
            }

            isRecording = false;

            if (recordingFrames.Count == 0)
            {
                Tip($"动作 {recordingSlot} 录制失败：未录制到任何帧");
                recordingSlot = -1;
                return;
            }

            // 保存到文件
            string saveError;
            if (SaveRecordingToFile(recordingSlot, recordingFrames, out saveError))
            {
                Tip($"动作 {recordingSlot} 录制完成并保存，共 {recordingFrames.Count} 帧");
            }
            else
            {
                Tip($"动作 {recordingSlot} 保存失败：{saveError}");
            }

            recordingSlot = -1;
            recordingFrames.Clear();
        }

        /// <summary>
        /// 保存录制数据到文件
        /// </summary>
        private static bool SaveRecordingToFile(int slot, List<ReplayFrame> frames, out string error)
        {
            error = null;
            string folderPath = GetFolderPath();
            string filePath = Path.Combine(folderPath, slot.ToString() + ".txt");

            try
            {
                if (!Directory.Exists(folderPath))
                {
                    Directory.CreateDirectory(folderPath);
                }

                using (StreamWriter writer = new StreamWriter(filePath, false, Encoding.UTF8))
                {
                    foreach (ReplayFrame frame in frames)
                    {
                        // 最后一列为普通晕倒，不代表玩家当前绑定的 Y 键动作。
                        writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "{0} {1} {2} {3} {4} {5} {6} {7}",
                            frame.walkForward,
                            frame.walkRight,
                            frame.jump ? "True" : "False",
                            frame.leftExtend,
                            frame.rightExtend,
                            frame.cameraPitch,
                            frame.cameraYaw,
                            frame.unconscious ? "True" : "False"));
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 记录本次物理更新的操作输入。
        /// </summary>
        public static void RecordFrame(float walkForward, float walkRight, bool jump,
                                       float leftExtend, float rightExtend,
                                       float cameraPitch, float cameraYaw, bool unconscious)
        {
            if (!isRecording)
            {
                return;
            }

            ReplayFrame frame = new ReplayFrame
            {
                walkForward = walkForward,
                walkRight = walkRight,
                jump = jump,
                leftExtend = leftExtend,
                rightExtend = rightExtend,
                cameraPitch = cameraPitch,
                cameraYaw = cameraYaw,
                unconscious = unconscious
            };

            recordingFrames.Add(frame);
        }

        public static void ToggleSlot(int slot)
        {
            if (slot < 1 || slot > MaxSlot)
            {
                return;
            }

            if (isRecording)
            {
                Tip($"正在录制动作 {recordingSlot}，请先停止录制");
                return;
            }

            lastRequestedSlot = slot;

            if (currentSlot == slot && IsPlaying)
            {
                Stop($"已停止动作 {slot}");
                return;
            }

            if (downloadingSlots.Contains(slot))
            {
                Tip($"动作 {slot} 正在下载，请稍候");
                return;
            }

            string error;
            List<ReplayFrame> loadedFrames;
            if (TryLoadSlot(slot, out loadedFrames, out error))
            {
                StartPlayback(slot, loadedFrames, false);
                return;
            }

            if (ShouldTryDownload(error) && TryQueueDownload(slot, out string queueMessage))
            {
                Tip(queueMessage);
                return;
            }

            Tip(error);
        }

        public static void Stop(string message = null)
        {
            StopPlayback(message, true);
        }

        private static void StopPlayback(string message, bool releaseUnconscious)
        {
            if (releaseUnconscious)
            {
                SetRecordedUnconscious(unconsciousHuman, false);
            }
            currentFrames.Clear();
            currentSlot = -1;
            currentFrameIndex = 0;
            hasPlaybackYawOffset = false;
            playbackYawOffset = 0f;

            if (!string.IsNullOrEmpty(message))
            {
                Tip(message);
            }
        }

        /// <summary>
        /// 停止录制（不保存）
        /// </summary>
        public static void StopRecording()
        {
            if (isRecording)
            {
                isRecording = false;
                recordingFrames.Clear();
                Tip($"动作 {recordingSlot} 录制已取消");
                recordingSlot = -1;
            }
        }

        public static void ApplyCurrentFrame(ref float walkForward, ref float walkRight, ref float cameraPitch, ref float cameraYaw, ref float leftExtend, ref float rightExtend, ref bool jump, ref bool unconscious)
        {
            if (!IsPlaying)
            {
                return;
            }

            if (currentFrameIndex < 0 || currentFrameIndex >= currentFrames.Count)
            {
                int finishedSlot = currentSlot;
                Stop($"动作 {finishedSlot} 播放完成");
                return;
            }

            ReplayFrame frame = currentFrames[currentFrameIndex];
            if (!hasPlaybackYawOffset)
            {
                // 在首帧实际应用时取当前朝向，下载等待期间的转向也能生效。
                playbackYawOffset = Mathf.DeltaAngle(frame.cameraYaw, cameraYaw);
                hasPlaybackYawOffset = true;
            }
            walkForward = frame.walkForward;
            walkRight = frame.walkRight;
            jump = frame.jump;
            unconscious = frame.unconscious;
            leftExtend = frame.leftExtend;
            rightExtend = frame.rightExtend;
            cameraPitch = frame.cameraPitch;
            cameraYaw = Math2d.NormalizeAngleDeg(frame.cameraYaw + playbackYawOffset);

            currentFrameIndex++;
            if (currentFrameIndex >= currentFrames.Count)
            {
                int finishedSlot = currentSlot;
                // 本帧还要交给 Human 执行；晕倒由下一次输入更新释放。
                StopPlayback($"动作 {finishedSlot} 播放完成", false);
            }
        }

        public static void SetRecordedUnconscious(Human human, bool held)
        {
            if (human == null)
            {
                return;
            }

            var ext = human.GetExt();
            if (ext.folderReplayUnconscious == held)
            {
                return;
            }

            ext.folderReplayUnconscious = held;
            unconsciousHuman = held ? human : null;
            if (NetGame.isClient)
            {
                // 主机直接执行普通晕倒，不能把它当成可自定义的 Y 键。
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("replayunconscious"), held ? "1" : "0");
            }
        }

        public static string GetFolderPath()
        {
            try
            {
                string dataPath = Application.dataPath;
                string gameRoot = Path.GetDirectoryName(dataPath);
                if (string.IsNullOrEmpty(gameRoot))
                {
                    gameRoot = dataPath;
                }
                return Path.Combine(gameRoot, FolderName);
            }
            catch
            {
                return Path.Combine(".", FolderName);
            }
        }

        private static bool TryLoadSlot(int slot, out List<ReplayFrame> frames, out string error)
        {
            frames = new List<ReplayFrame>();
            error = null;

            string folderPath = GetFolderPath();
            string filePath = Path.Combine(folderPath, slot.ToString() + ".txt");

            try
            {
                if (!Directory.Exists(folderPath))
                {
                    Directory.CreateDirectory(folderPath);
                }
            }
            catch (Exception ex)
            {
                error = "创建动作文件夹失败: " + ex.Message;
                return false;
            }

            if (!File.Exists(filePath))
            {
                error = "未找到动作文件: " + filePath;
                return false;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(filePath);
            }
            catch (Exception ex)
            {
                error = "读取动作文件失败: " + ex.Message;
                return false;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                string trimmed = line.Trim();
                if (trimmed.StartsWith("#") || trimmed.StartsWith("//"))
                {
                    continue;
                }

                ReplayFrame frame;
                string parseError;
                if (!TryParseLine(trimmed, out frame, out parseError))
                {
                    error = $"{slot}.txt 第 {i + 1} 行解析失败: {parseError}";
                    return false;
                }

                frames.Add(frame);
            }

            if (frames.Count == 0)
            {
                error = $"{slot}.txt 没有可用动作帧";
                return false;
            }

            return true;
        }

        private static bool TryParseLine(string line, out ReplayFrame frame, out string error)
        {
            frame = default(ReplayFrame);
            error = null;

            string[] parts = line.Split(SplitChars, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 7)
            {
                error = "字段数量不足，至少需要 7 个字段";
                return false;
            }

            if (!TryParseFloat(parts[0], out frame.walkForward))
            {
                error = "walkForward 不是有效数字";
                return false;
            }

            if (!TryParseFloat(parts[1], out frame.walkRight))
            {
                error = "walkRight 不是有效数字";
                return false;
            }

            if (!TryParseBool(parts[2], out frame.jump))
            {
                error = "jump 不是有效布尔值";
                return false;
            }

            if (!TryParseFloat(parts[3], out frame.leftExtend))
            {
                error = "leftExtend 不是有效数字";
                return false;
            }

            if (!TryParseFloat(parts[4], out frame.rightExtend))
            {
                error = "rightExtend 不是有效数字";
                return false;
            }

            if (!TryParseFloat(parts[5], out frame.cameraPitch))
            {
                error = "cameraPitch 不是有效数字";
                return false;
            }

            if (!TryParseFloat(parts[6], out frame.cameraYaw))
            {
                error = "cameraYaw 不是有效数字";
                return false;
            }

            // 旧七列录制没有晕倒数据，按未晕倒处理。
            if (parts.Length >= 8 && !TryParseBool(parts[7], out frame.unconscious))
            {
                error = "unconscious 不是有效布尔值";
                return false;
            }

            return true;
        }

        private static bool TryParseFloat(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private static bool TryParseBool(string text, out bool value)
        {
            if (bool.TryParse(text, out value))
            {
                return true;
            }

            if (text == "1")
            {
                value = true;
                return true;
            }

            if (text == "0")
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        private static bool TryQueueDownload(int slot, out string message)
        {
            message = null;

            if (FeatureManager.instance == null)
            {
                return false;
            }

            if (!fileDownloadUrls.TryGetValue(slot, out string[] urls) || urls == null || urls.Length == 0)
            {
                return false;
            }

            string folderPath = GetFolderPath();
            string filePath = Path.Combine(folderPath, slot.ToString() + ".txt");
            FeatureManager.instance.StartCoroutine(DownloadSlotAndMaybePlay(slot, filePath, urls));
            message = $"本地未找到动作 {slot}，开始下载...";
            return true;
        }

        private static IEnumerator DownloadSlotAndMaybePlay(int slot, string savePath, string[] urls)
        {
            downloadingSlots.Add(slot);

            try
            {
                bool success = false;

                foreach (string url in urls)
                {
                    bool downloadOk = false;
                    yield return DownloadFile(url, savePath, result => downloadOk = result);
                    if (downloadOk && File.Exists(savePath))
                    {
                        success = true;
                        break;
                    }
                }

                if (!success)
                {
                    Tip($"动作 {slot} 下载失败，已尝试所有地址");
                    yield break;
                }

                List<ReplayFrame> loadedFrames;
                string error;
                if (!TryLoadSlot(slot, out loadedFrames, out error))
                {
                    Tip(error);
                    yield break;
                }

                if (lastRequestedSlot == slot)
                {
                    StartPlayback(slot, loadedFrames, true);
                }
                else
                {
                    Tip($"动作 {slot} 下载完成");
                }
            }
            finally
            {
                downloadingSlots.Remove(slot);
            }
        }

        private static IEnumerator DownloadFile(string url, string savePath, Action<bool> onComplete)
        {
            bool success = false;

            using (UnityWebRequest webRequest = UnityWebRequest.Get(url))
            {
                yield return webRequest.SendWebRequest();

                bool isError;
#if UNITY_2020_1_OR_NEWER
                isError = webRequest.result != UnityWebRequest.Result.Success;
#else
                isError = webRequest.isNetworkError || webRequest.isHttpError;
#endif
                if (!isError)
                {
                    try
                    {
                        string dir = Path.GetDirectoryName(savePath);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        {
                            Directory.CreateDirectory(dir);
                        }

                        File.WriteAllBytes(savePath, webRequest.downloadHandler.data);
                        success = true;
                        Debug.Log($"[FolderReplay] 下载成功: {url}");
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[FolderReplay] 保存失败: {ex.Message}（路径：{savePath}）");
                    }
                }
                else
                {
                    Debug.LogWarning($"[FolderReplay] 下载失败: {webRequest.error}（URL：{url}）");
                }
            }

            onComplete?.Invoke(success);
        }

        private static void StartPlayback(int slot, List<ReplayFrame> loadedFrames, bool downloaded)
        {
            currentFrames.Clear();
            currentFrames.AddRange(loadedFrames);
            currentSlot = slot;
            currentFrameIndex = 0;
            hasPlaybackYawOffset = false;
            playbackYawOffset = 0f;

            if (downloaded)
            {
                Tip($"动作 {slot} 下载完成，开始播放，共 {currentFrames.Count} 帧");
            }
            else
            {
                Tip($"开始播放动作 {slot}，共 {currentFrames.Count} 帧");
            }
        }

        private static bool ShouldTryDownload(string error)
        {
            return !string.IsNullOrEmpty(error) && error.StartsWith("未找到动作文件:", StringComparison.Ordinal);
        }

        private static Dictionary<int, string[]> BuildDownloadUrls()
        {
            var result = new Dictionary<int, string[]>();
            for (int i = 1; i <= MaxSlot; i++)
            {
                string fileName = i.ToString() + ".txt";
                string relativePath = RemoteFolderName + "/" + fileName;
                result[i] = new string[]
                {
                    "https://cdn.jsdelivr.net/gh/kang-png/YxModDll-Static@main/" + relativePath,
                    "https://raw.githubusercontent.com/kang-png/YxModDll-Static/main/" + relativePath,
                    "https://gitee.com/feiyuuy2019/YxModDll-mirror/raw/master/" + relativePath,
                };
            }
            return result;
        }

        private static void Tip(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, message);
            }
            else
            {
                Debug.Log("[FolderReplay] " + message);
            }
        }

        private static KeyCode GetAlphaKey(int slot)
        {
            switch (slot)
            {
                case 1: return KeyCode.Alpha1;
                case 2: return KeyCode.Alpha2;
                case 3: return KeyCode.Alpha3;
                case 4: return KeyCode.Alpha4;
                case 5: return KeyCode.Alpha5;
                case 6: return KeyCode.Alpha6;
                case 7: return KeyCode.Alpha7;
                case 8: return KeyCode.Alpha8;
                case 9: return KeyCode.Alpha9;
                default: return KeyCode.None;
            }
        }

        private static KeyCode GetKeypadKey(int slot)
        {
            switch (slot)
            {
                case 1: return KeyCode.Keypad1;
                case 2: return KeyCode.Keypad2;
                case 3: return KeyCode.Keypad3;
                case 4: return KeyCode.Keypad4;
                case 5: return KeyCode.Keypad5;
                case 6: return KeyCode.Keypad6;
                case 7: return KeyCode.Keypad7;
                case 8: return KeyCode.Keypad8;
                case 9: return KeyCode.Keypad9;
                default: return KeyCode.None;
            }
        }
    }
}
