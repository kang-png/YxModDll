using HumanAPI;
using Multiplayer;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    /// <summary>
    /// 换肤模块：负责皮肤列表绘制、刷新，以及基于“唯一分身”原理的换肤逻辑。
    /// 不再使用独立 OnGUI 悬浮窗，而是嵌入到原玩家面板的“皮肤管理”位置。
    /// </summary>
    public class SkinModule : MonoBehaviour
    {
        private static SkinModule _instance;
        public static SkinModule Instance => _instance;

        private Vector2 _skinListScrollPos;
        private bool _skinListExpanded;
        private const float SkinItemThumbSize = 90f;
        private const float SkinListHeight = 420f;
        private const string TempSkinFolderRootName = "YxModTempSkins";
        private const string TempSkinFolderCompleteMarkerSuffix = ".complete";

        private void Awake()
        {
            _instance = this;
            _skinListScrollPos = Vector2.zero;
        }

        private static void LocalTip(string message)
        {
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, message);
            }
            else
            {
                Debug.Log("[YxMod SkinModule] " + message);
            }
        }

        public static bool CanLocalChangeSkin()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                return true;
            }

            return NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian;
        }

        public void RefreshSkins()
        {
            try
            {
                if (WorkshopRepository.instance == null)
                {
                    LocalTip("皮肤仓库未加载");
                    return;
                }

                WorkshopRepository.instance.ReloadLocalModels();
                WorkshopRepository.instance.ReloadLocalPresets();
                WorkshopRepository.instance.presetRepo.ResetPresets();
                LocalTip("皮肤已刷新");
            }
            catch (Exception ex)
            {
                LocalTip("刷新皮肤失败: " + ex.Message);
            }
        }

        /// <summary>
        /// 在原“皮肤列表”位置绘制嵌入式皮肤管理 UI。
        /// </summary>
        public void DrawEmbeddedSkinManager(Human human)
        {
            UI.CreatAnNiu_AnXia("皮肤列表", ref _skinListExpanded, false);
            if (!_skinListExpanded)
            {
                return;
            }

            if (WorkshopRepository.instance == null || WorkshopRepository.instance.presetRepo == null)
            {
                GUILayout.Label("皮肤仓库未加载", UI.SetLabelStyle_JuZhong());
                return;
            }

            int skinCount = WorkshopRepository.instance.presetRepo.Count;
            GUILayout.Label($"已读取皮肤：{skinCount} 个", UI.SetLabelStyle_JuZhong());

            using (UI.ScrollView(ref _skinListScrollPos, GUILayout.Height(SkinListHeight), GUILayout.ExpandWidth(true)))
            {
                if (skinCount <= 0)
                {
                    GUILayout.Label("当前没有可用皮肤，先点上面的“刷新皮肤”试试。", UI.SetLabelStyle_JuZhong());
                    return;
                }

                for (int i = 0; i < skinCount; i++)
                {
                    RagdollPresetMetadata preset = WorkshopRepository.instance.presetRepo[i];
                    if (preset == null)
                    {
                        continue;
                    }

                    DrawSkinItem(human, preset, i);
                }
            }
        }

        private void DrawSkinItem(Human human, RagdollPresetMetadata preset, int index)
        {
            string title = string.IsNullOrEmpty(preset.title) ? $"皮肤 {index + 1}" : preset.title;
            using (UI.Horizontal())
            {
                Texture previewTexture = preset.thumbnailTexture;
                if (previewTexture != null)
                {
                    GUILayout.Box(previewTexture, GUILayout.Width(SkinItemThumbSize), GUILayout.Height(SkinItemThumbSize));
                }
                else
                {
                    GUILayout.Box("无预览", GUILayout.Width(SkinItemThumbSize), GUILayout.Height(SkinItemThumbSize));
                }

                using (UI.Vertical(GUILayout.ExpandWidth(true), GUILayout.MinHeight(SkinItemThumbSize)))
                {
                    GUILayout.Label($"{index + 1}. {title}", UI.SetLabelStyle_JuZhong(), GUILayout.ExpandWidth(true));
                    GUILayout.Space(4);

                    using (UI.Horizontal())
                    {
                        if (CanChangeSkinForTarget(human, preset))
                        {
                            UI.CreatAnNiu("换肤", false, () => ChangeSkin(human, preset), GetSkinButtonTip(human));
                        }
                        else
                        {
                            GUI.enabled = false;
                            UI.CreatAnNiu("换肤", false, null, GetDisabledSkinTip(human, preset));
                            GUI.enabled = true;
                        }

                        if (CanCreateCloneFromSkin(preset))
                        {
                            UI.CreatAnNiu("创建分身", false, () => CreateCloneFromSkin(preset), "以这个皮肤新增一个本地分身");
                        }
                        else
                        {
                            GUI.enabled = false;
                            UI.CreatAnNiu("创建分身", false, null, GetDisabledCloneTip(preset));
                            GUI.enabled = true;
                        }
                    }

                    if (!string.IsNullOrEmpty(preset.folder))
                    {
                        GUILayout.Label($"路径: {preset.folder}", UI.SetLabelStyle_JuZhong(), GUILayout.ExpandWidth(true));
                    }
                }
            }

            GUILayout.Space(4);
            UI.CreatFenGeXian();
            GUILayout.Space(4);
        }

        public void ChangeSkin(Human human, RagdollPresetMetadata preset)
        {
            NetPlayer targetPlayer = human?.player;
            if (targetPlayer == null)
            {
                LocalTip("目标玩家未加载");
                return;
            }

            if (targetPlayer.isLocalPlayer)
            {
                ChangeSkinByClone(preset);
                return;
            }

            if (NetGame.isServer && !NetGame.isLocal)
            {
                ChangeRemoteSkinFromServer(targetPlayer, preset);
                return;
            }

            LocalTip("只有房主可以给其他玩家换肤");
        }

        /// <summary>
        /// 通过“唯一分身”流程换肤：清除当前本地玩家后，只保留一个指定皮肤的新本地玩家。
        /// </summary>
        public void ChangeSkinByClone(RagdollPresetMetadata preset)
        {
            if (!CanLocalChangeSkin())
            {
                LocalTip("你没有客机权限，不能换肤");
                return;
            }

            if (preset == null)
            {
                LocalTip("皮肤数据无效");
                return;
            }

            if (string.IsNullOrEmpty(preset.folder))
            {
                LocalTip("该皮肤没有可用路径，不能换肤");
                return;
            }

            if (NetGame.instance == null || NetGame.instance.local == null)
            {
                LocalTip("游戏未正确初始化");
                return;
            }

            try
            {
                string skinFolder = PrepareSkinFolderForClone(preset.folder);
                string[] oldSkinPaths = SetTemporarySkinPaths(skinFolder);

                int currentCount = NetGame.instance.local.players.Count;
                try
                {
                    while (currentCount > 0)
                    {
                        NetGame.instance.RemoveLocalPlayer(NetGame.instance.local.players[currentCount - 1]);
                        currentCount--;
                    }

                    NetGame.instance.AddLocalPlayer();
                }
                finally
                {
                    RestoreSkinPaths(oldSkinPaths);
                }

                LocalTip($"已换肤: {(string.IsNullOrEmpty(preset.title) ? preset.folder : preset.title)}");
            }
            catch (Exception ex)
            {
                LocalTip("换肤失败: " + ex.Message);
            }
        }

        public void CreateCloneFromSkin(RagdollPresetMetadata preset)
        {
            if (!CanLocalChangeSkin())
            {
                LocalTip("你没有客机权限，不能创建分身");
                return;
            }

            if (preset == null)
            {
                LocalTip("皮肤数据无效");
                return;
            }

            if (string.IsNullOrEmpty(preset.folder))
            {
                LocalTip("该皮肤没有可用路径，不能创建分身");
                return;
            }

            if (NetGame.instance == null || NetGame.instance.local == null)
            {
                LocalTip("游戏未正确初始化");
                return;
            }

            try
            {
                string skinFolder = PrepareSkinFolderForClone(preset.folder);
                string[] oldSkinPaths = SetTemporarySkinPaths(skinFolder);
                int beforeCount = NetGame.instance.local.players.Count;

                try
                {
                    NetGame.instance.AddLocalPlayer();
                }
                finally
                {
                    RestoreSkinPaths(oldSkinPaths);
                }

                int afterCount = NetGame.instance.local.players.Count;
                if (afterCount <= beforeCount)
                {
                    LocalTip("创建分身失败，可能已达到本地玩家上限");
                    return;
                }

                NetPlayer newPlayer = NetGame.instance.local.players[afterCount - 1];
                if (beforeCount == 0 && newPlayer != null && newPlayer.cameraController != null && newPlayer.cameraController.gameCam != null)
                {
                    newPlayer.cameraController.gameCam.gameObject.SetActive(true);
                }

                string skinName = string.IsNullOrEmpty(preset.title) ? preset.folder : preset.title;
                string cloneIndex = newPlayer == null ? afterCount.ToString() : newPlayer.localCoopIndex.ToString();
                LocalTip($"已用 {skinName} 创建分身 {cloneIndex}");
            }
            catch (Exception ex)
            {
                LocalTip("创建分身失败: " + ex.Message);
            }
        }

        private static void ChangeRemoteSkinFromServer(NetPlayer targetPlayer, RagdollPresetMetadata preset)
        {
            if (NetGame.instance == null || NetGame.instance.local == null)
            {
                LocalTip("游戏未正确初始化");
                return;
            }
            if (targetPlayer == null)
            {
                LocalTip("目标玩家未加载");
                return;
            }
            if (targetPlayer.isLocalPlayer)
            {
                LocalTip("本地玩家换肤请使用当前换肤流程");
                return;
            }
            if (preset == null)
            {
                LocalTip("皮肤数据无效");
                return;
            }

            byte[] skinBytes = preset.GetSerialized();
            if (skinBytes == null || skinBytes.Length == 0)
            {
                LocalTip("皮肤序列化数据为空");
                return;
            }

            NetStream netStream = NetGame.BeginMessage(NetMsgId.SendSkin);
            try
            {
                targetPlayer.skin = preset;
                targetPlayer.ApplyPreset(preset, bake: false);
                FeatureManager.SaveNetSkinMultiCache(targetPlayer, skinBytes);

                netStream.WriteNetId(targetPlayer.localCoopIndex);
                netStream.Write(targetPlayer.skinUserId);
                netStream.WriteArray(skinBytes, 32);

                int sentCount = 0;
                for (int i = 0; i < NetGame.instance.readyclients.Count; i++)
                {
                    NetHost netHost = NetGame.instance.readyclients[i];
                    if (netHost == null || netHost == NetGame.instance.local || netHost.connection == null)
                    {
                        continue;
                    }

                    NetGame.instance.SendReliable(netHost, netStream);
                    sentCount++;
                }

                string targetName = targetPlayer.host == null || string.IsNullOrEmpty(targetPlayer.host.name)
                    ? "目标玩家"
                    : targetPlayer.host.name;
                string skinName = string.IsNullOrEmpty(preset.title) ? "所选皮肤" : preset.title;
                LocalTip($"已给 {targetName} 换肤: {skinName}");
                Debug.Log($"[YxMod SkinModule] 主机已给远端玩家换肤。target={targetName}, skinUserId={targetPlayer.skinUserId}, localCoopIndex={targetPlayer.localCoopIndex}, bytes={skinBytes.Length}, clients={sentCount}");
            }
            catch (Exception ex)
            {
                Debug.LogError("[YxMod SkinModule] 主机给远端玩家换肤失败: " + ex);
                LocalTip("皮肤改变失败");
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }

        private static bool CanChangeSkinForTarget(Human human, RagdollPresetMetadata preset)
        {
            NetPlayer targetPlayer = human?.player;
            if (targetPlayer == null || preset == null)
            {
                return false;
            }

            if (targetPlayer.isLocalPlayer)
            {
                return CanLocalChangeSkin() && !string.IsNullOrEmpty(preset.folder);
            }

            return NetGame.isServer && !NetGame.isLocal;
        }

        private static bool CanCreateCloneFromSkin(RagdollPresetMetadata preset)
        {
            return CanLocalChangeSkin() && preset != null && !string.IsNullOrEmpty(preset.folder);
        }

        private static string GetSkinButtonTip(Human human)
        {
            NetPlayer targetPlayer = human?.player;
            if (targetPlayer != null && !targetPlayer.isLocalPlayer && NetGame.isServer && !NetGame.isLocal)
            {
                return "房主给目标玩家换肤，会同步给房间内其他玩家";
            }

            return UI.Tip.SkinByClone;
        }

        private static string GetDisabledSkinTip(Human human, RagdollPresetMetadata preset)
        {
            NetPlayer targetPlayer = human?.player;
            if (targetPlayer == null)
            {
                return "目标玩家未加载";
            }
            if (targetPlayer.isLocalPlayer && (preset == null || string.IsNullOrEmpty(preset.folder)))
            {
                return UI.Tip.SkinNoPath;
            }
            if (!targetPlayer.isLocalPlayer)
            {
                return "只有房主可以给其他玩家换肤";
            }

            return "当前不能换肤";
        }

        private static string GetDisabledCloneTip(RagdollPresetMetadata preset)
        {
            if (preset == null || string.IsNullOrEmpty(preset.folder))
            {
                return UI.Tip.SkinNoPath;
            }

            return "当前不能创建分身";
        }

        private static string[] SetTemporarySkinPaths(string skinFolder)
        {
            if (PresetRepository.skinPaths == null || PresetRepository.skinPaths.Length == 0)
            {
                throw new InvalidOperationException("皮肤路径未初始化");
            }

            string[] oldSkinPaths = new string[PresetRepository.skinPaths.Length];
            for (int i = 0; i < PresetRepository.skinPaths.Length; i++)
            {
                oldSkinPaths[i] = PresetRepository.skinPaths[i];
                PresetRepository.skinPaths[i] = skinFolder;
            }
            return oldSkinPaths;
        }

        private static void RestoreSkinPaths(string[] oldSkinPaths)
        {
            if (oldSkinPaths == null || PresetRepository.skinPaths == null)
            {
                return;
            }

            int count = Math.Min(oldSkinPaths.Length, PresetRepository.skinPaths.Length);
            for (int i = 0; i < count; i++)
            {
                PresetRepository.skinPaths[i] = oldSkinPaths[i];
            }
        }

        private static string PrepareSkinFolderForClone(string sourceFolder)
        {
            if (!UI_SheZhi.skinCheckEnabled)
            {
                return sourceFolder;
            }

            int maxSize = UI_SheZhi.GetSkinMaxTextureSize();
            if (maxSize <= 0 || !Directory.Exists(sourceFolder))
            {
                return sourceFolder;
            }

            string cacheRoot = Path.Combine(Application.temporaryCachePath, TempSkinFolderRootName);
            Directory.CreateDirectory(cacheRoot);

            string targetFolder = Path.Combine(cacheRoot, BuildTempSkinFolderKey(sourceFolder, maxSize));
            string completeMarkerPath = targetFolder + TempSkinFolderCompleteMarkerSuffix;
            if (Directory.Exists(targetFolder) && File.Exists(completeMarkerPath))
            {
                return targetFolder;
            }

            if (Directory.Exists(targetFolder))
            {
                Directory.Delete(targetFolder, true);
            }
            if (File.Exists(completeMarkerPath))
            {
                File.Delete(completeMarkerPath);
            }
            Directory.CreateDirectory(targetFolder);

            CopySkinFolderWithDownscaledTextures(sourceFolder, targetFolder, maxSize);
            File.WriteAllText(completeMarkerPath, DateTime.UtcNow.Ticks.ToString());
            return targetFolder;
        }

        private static string BuildTempSkinFolderKey(string sourceFolder, int maxSize)
        {
            string sourceKey = Path.GetFullPath(sourceFolder) + "|" + maxSize + "|" + GetDirectoryLastWriteTicks(sourceFolder);
            using (SHA1 sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(sourceKey));
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    builder.Append(hash[i].ToString("x2"));
                }
                return builder.ToString();
            }
        }

        private static long GetDirectoryLastWriteTicks(string folder)
        {
            long ticks = Directory.GetLastWriteTimeUtc(folder).Ticks;
            string[] files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                long fileTicks = File.GetLastWriteTimeUtc(files[i]).Ticks;
                if (fileTicks > ticks)
                {
                    ticks = fileTicks;
                }
            }
            return ticks;
        }

        private static void CopySkinFolderWithDownscaledTextures(string sourceFolder, string targetFolder, int maxSize)
        {
            string[] directories = Directory.GetDirectories(sourceFolder, "*", SearchOption.AllDirectories);
            for (int i = 0; i < directories.Length; i++)
            {
                string relativeDirectory = GetRelativePath(sourceFolder, directories[i]);
                Directory.CreateDirectory(Path.Combine(targetFolder, relativeDirectory));
            }

            string[] files = Directory.GetFiles(sourceFolder, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string sourceFile = files[i];
                string relativeFile = GetRelativePath(sourceFolder, sourceFile);
                string targetFile = Path.Combine(targetFolder, relativeFile);
                Directory.CreateDirectory(Path.GetDirectoryName(targetFile));

                if (IsPngFile(sourceFile) && TryWriteDownscaledPng(sourceFile, targetFile, maxSize))
                {
                    continue;
                }

                File.Copy(sourceFile, targetFile, true);
            }
        }

        private static bool TryWriteDownscaledPng(string sourceFile, string targetFile, int maxSize)
        {
            byte[] bytes = File.ReadAllBytes(sourceFile);
            Texture2D sourceTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Texture2D resizedTexture = null;
            RenderTexture rt = null;
            RenderTexture previousActive = RenderTexture.active;

            try
            {
                if (!sourceTexture.LoadImage(bytes))
                {
                    return false;
                }

                int max = Mathf.Max(sourceTexture.width, sourceTexture.height);
                if (max <= maxSize)
                {
                    return false;
                }

                float scale = (float)maxSize / max;
                int newW = Mathf.Max(1, Mathf.RoundToInt(sourceTexture.width * scale));
                int newH = Mathf.Max(1, Mathf.RoundToInt(sourceTexture.height * scale));

                rt = RenderTexture.GetTemporary(newW, newH, 0);
                Graphics.Blit(sourceTexture, rt);
                RenderTexture.active = rt;

                resizedTexture = new Texture2D(newW, newH, TextureFormat.RGBA32, false);
                resizedTexture.ReadPixels(new Rect(0, 0, newW, newH), 0, 0);
                resizedTexture.Apply(false);

                File.WriteAllBytes(targetFile, resizedTexture.EncodeToPNG());
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod SkinModule] 临时皮肤贴图压缩失败: " + sourceFile + " " + ex.Message);
                return false;
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (rt != null)
                {
                    RenderTexture.ReleaseTemporary(rt);
                }
                if (sourceTexture != null)
                {
                    UnityEngine.Object.Destroy(sourceTexture);
                }
                if (resizedTexture != null)
                {
                    UnityEngine.Object.Destroy(resizedTexture);
                }
            }
        }

        private static bool IsPngFile(string path)
        {
            return string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetRelativePath(string root, string path)
        {
            Uri rootUri = new Uri(AppendDirectorySeparatorChar(Path.GetFullPath(root)));
            Uri pathUri = new Uri(Path.GetFullPath(path));
            return Uri.UnescapeDataString(rootUri.MakeRelativeUri(pathUri).ToString()).Replace('/', Path.DirectorySeparatorChar);
        }

        private static string AppendDirectorySeparatorChar(string path)
        {
            if (!path.EndsWith(Path.DirectorySeparatorChar.ToString()) && !path.EndsWith(Path.AltDirectorySeparatorChar.ToString()))
            {
                return path + Path.DirectorySeparatorChar;
            }
            return path;
        }
    }
}
