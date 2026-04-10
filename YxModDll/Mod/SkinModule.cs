using HumanAPI;
using Multiplayer;
using System;
using UnityEngine;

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
        private const float SkinItemThumbSize = 90f;
        private const float SkinListHeight = 420f;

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
            bool canAddClone = !string.IsNullOrEmpty(preset.folder);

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
                        if (canAddClone)
                        {
                            UI.CreatAnNiu("换肤", false, () => ChangeSkinByClone(preset), "通过分身换肤，并只保留当前这一套皮肤");
                        }
                        else
                        {
                            GUI.enabled = false;
                            UI.CreatAnNiu("换肤", false, null, "该皮肤没有可用路径，不能换肤");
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

        /// <summary>
        /// 通过“唯一分身”流程换肤：清除当前本地玩家后，只保留一个指定皮肤的新本地玩家。
        /// </summary>
        public void ChangeSkinByClone(RagdollPresetMetadata preset)
        {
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
                PresetRepository.skinPaths[0] = preset.folder;
                PresetRepository.skinPaths[1] = preset.folder;

                int currentCount = NetGame.instance.local.players.Count;
                while (currentCount > 0)
                {
                    NetGame.instance.RemoveLocalPlayer(NetGame.instance.local.players[currentCount - 1]);
                    currentCount--;
                }

                NetGame.instance.AddLocalPlayer();
                LocalTip($"已换肤: {(string.IsNullOrEmpty(preset.title) ? preset.folder : preset.title)}");
            }
            catch (Exception ex)
            {
                LocalTip("换肤失败: " + ex.Message);
            }
        }
    }
}
