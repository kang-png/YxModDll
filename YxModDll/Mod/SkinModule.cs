using HumanAPI;
using Multiplayer;
using System;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    /// <summary>
    /// 换肤列表与入口；联机同步和原版房间的角色重建由 SkinSync 处理。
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

        private void Awake()
        {
            _instance = this;
            _skinListScrollPos = Vector2.zero;
        }

        private void Update() => SkinSync.Tick();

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

            return NetGame.isClient;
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
                    Rect previewRect = GUILayoutUtility.GetRect(SkinItemThumbSize, SkinItemThumbSize,
                        GUILayout.Width(SkinItemThumbSize), GUILayout.Height(SkinItemThumbSize));
                    GUI.Box(previewRect, GUIContent.none);
                    previewRect = new Rect(previewRect.x + 4f, previewRect.y + 4f, previewRect.width - 8f, previewRect.height - 8f);
                    UI.DrawImage(ref previewRect, previewTexture, ScaleMode.ScaleToFit);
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
                try { SkinSync.ChangeLocal(targetPlayer, preset); }
                catch (Exception ex) { LocalTip("换肤失败: " + ex.Message); }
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
        /// 保留旧入口，使用按房主能力自动选择的换肤流程。
        /// </summary>
        public void ChangeSkinByClone(RagdollPresetMetadata preset)
        {
            if (NetGame.instance?.local == null || NetGame.instance.local.players.Count == 0) return;
            ChangeSkin(NetGame.instance.local.players[0].human, preset);
        }

        public void CreateCloneFromSkin(RagdollPresetMetadata preset)
        {
            if (!(NetGame.isServer || NetGame.isLocal || (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)))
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
                SkinSync.CreateClone(preset);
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

            try
            {
                SkinSync.ApplyAndSend(targetPlayer, preset);
                preset.SaveNetSkin(targetPlayer.localCoopIndex, targetPlayer.skinUserId);
                FeatureManager.SaveNetSkinMultiCache(targetPlayer, skinBytes);

                string targetName = targetPlayer.host == null || string.IsNullOrEmpty(targetPlayer.host.name)
                    ? "目标玩家"
                    : targetPlayer.host.name;
                string skinName = string.IsNullOrEmpty(preset.title) ? "所选皮肤" : preset.title;
                LocalTip($"已给 {targetName} 换肤: {skinName}");
            }
            catch (Exception ex)
            {
                Debug.LogError("[YxMod SkinModule] 主机给远端玩家换肤失败: " + ex);
                LocalTip("皮肤改变失败");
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
                return CanLocalChangeSkin() && !SkinSync.Busy;
            }

            return NetGame.isServer && !NetGame.isLocal;
        }

        private static bool CanCreateCloneFromSkin(RagdollPresetMetadata preset)
        {
            return !SkinSync.Busy && preset != null && !string.IsNullOrEmpty(preset.folder)
                && (NetGame.isServer || NetGame.isLocal || (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian));
        }

        private static string GetSkinButtonTip(Human human)
        {
            NetPlayer targetPlayer = human?.player;
            if (targetPlayer != null && !targetPlayer.isLocalPlayer && NetGame.isServer && !NetGame.isLocal)
            {
                return "房主给目标玩家换肤，会同步给房间内其他玩家";
            }

            return "自动选择换肤方式，房主支持时直接同步，其他房间重建当前角色";
        }

        private static string GetDisabledSkinTip(Human human, RagdollPresetMetadata preset)
        {
            NetPlayer targetPlayer = human?.player;
            if (targetPlayer == null)
            {
                return "目标玩家未加载";
            }
            if (SkinSync.Busy) return "正在更换角色，请等待完成";
            if (targetPlayer.isLocalPlayer && preset == null)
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

        internal static string[] SetTemporarySkinPaths(string skinFolder)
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

        internal static void RestoreSkinPaths(string[] oldSkinPaths)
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

    }
}
