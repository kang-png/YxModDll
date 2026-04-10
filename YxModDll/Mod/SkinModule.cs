using HumanAPI;
using Multiplayer;
using System;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Mod
{
    /// <summary>
    /// 皮肤分身管理模块
    /// 提供皮肤分身的添加和管理功能
    /// </summary>
    public class SkinModule : MonoBehaviour
    {
        private static SkinModule _instance;
        public static SkinModule Instance => _instance;

        /// <summary>
        /// 皮肤分身UI是否开启
        /// </summary>
        public bool SkinUiOn { get; set; }

        /// <summary>
        /// 换肤界面滚动位置
        /// </summary>
        private Vector2 _huanfuScrollPos;

        /// <summary>
        /// UI窗口位置
        /// </summary>
        private const float UI_X = 1695f;
        private const float UI_Y = 330f;
        private const float UI_WIDTH = 160f;
        private const float BTN_HEIGHT = 36f;
        private const float BTN_WIDTH = 120f;

        private void Awake()
        {
            _instance = this;
            SkinUiOn = false;
            _huanfuScrollPos = Vector2.zero;
        }

        private void OnGUI()
        {
            if (SkinUiOn)
            {
                DrawSkinUI();
            }
        }

        /// <summary>
        /// 绘制皮肤分身UI
        /// </summary>
        private void DrawSkinUI()
        {
            GUI.BeginGroup(new Rect(UI_X, UI_Y, UI_WIDTH, 300f));
            GUI.Box(new Rect(0, 0, UI_WIDTH, 300f), "皮肤分身");

            float yPos = 30f;

            // 刷新皮肤按钮
            if (GUI.Button(new Rect(20f, yPos, BTN_WIDTH, BTN_HEIGHT), "刷新皮肤"))
            {
                WorkshopRepository.instance.ReloadLocalModels();
                WorkshopRepository.instance.ReloadLocalPresets();
                WorkshopRepository.instance.presetRepo.ResetPresets();
                Chat.TiShi("皮肤已刷新");
            }
            yPos += BTN_HEIGHT + 5f;

            // 添加皮肤唯一分身按钮
            if (GUI.Button(new Rect(20f, yPos, BTN_WIDTH, BTN_HEIGHT), "添加唯一分身"))
            {
                OpenSkinSelector();
            }
            yPos += BTN_HEIGHT + 5f;

            // 关闭按钮
            if (GUI.Button(new Rect(20f, yPos, BTN_WIDTH, BTN_HEIGHT), "关闭"))
            {
                SkinUiOn = false;
            }

            GUI.EndGroup();

            // 绘制换肤选择面板
            if (_showSkinSelector)
            {
                DrawSkinSelector();
            }
        }

        private bool _showSkinSelector = false;

        /// <summary>
        /// 打开皮肤选择器
        /// </summary>
        public void OpenSkinSelector()
        {
            _showSkinSelector = true;
            _huanfuScrollPos = Vector2.zero;
        }

        /// <summary>
        /// 绘制皮肤选择面板 - 滚动显示所有Workshop皮肤
        /// </summary>
        private void DrawSkinSelector()
        {
            float panelX = UI_X - 400f;
            float panelY = UI_Y;
            float panelWidth = 387f;
            float panelHeight = 505f;

            GUI.BeginGroup(new Rect(panelX, panelY, panelWidth, panelHeight + 50f));
            GUI.Box(new Rect(0, 0, panelWidth, panelHeight + 50f), "选择皮肤");

            int skinCount = WorkshopRepository.instance.presetRepo.Count;
            float contentHeight = Math.Max((skinCount - 2) * 140f, panelHeight);

            _huanfuScrollPos = GUI.BeginScrollView(
                new Rect(5f, 25f, panelWidth - 10f, panelHeight),
                _huanfuScrollPos,
                new Rect(0f, 0f, panelWidth - 35f, contentHeight));

            for (int i = 2; i < skinCount; i++)
            {
                float itemY = (i - 2) * 140f;

                var preset = WorkshopRepository.instance.presetRepo[i];
                if (preset == null) continue;

                // 缩略图
                if (preset.thumbnailTexture != null)
                {
                    GUI.Label(new Rect(0f, itemY, 140f, 140f), preset.thumbnailTexture);
                }

                // 皮肤名称
                string title = preset.title ?? $"皮肤 {i + 1}";
                if (title.Length > 15) title = title.Substring(0, 15) + "...";
                GUI.Label(new Rect(145f, itemY, 215f, 30f), $"{i + 1}: {title}");

                // 添加皮肤唯一分身按钮 - 核心功能
                if (GUI.Button(new Rect(145f, itemY + 35f, 215f, 40f), "添加皮肤唯一分身"))
                {
                    AddSkinOnlyClone(preset);
                }
            }

            GUI.EndScrollView();

            // 关闭按钮
            if (GUI.Button(new Rect(panelWidth - 100f, panelHeight + 15f, 90f, 30f), "关闭"))
            {
                _showSkinSelector = false;
            }

            // 单人模式重置皮肤路径
            if (!NetGame.isClient && !NetGame.isServer)
            {
                PresetRepository.skinPaths[0] = "pr:MainCharacter";
                PresetRepository.skinPaths[1] = "pr:CoopCharacter";
            }

            GUI.EndGroup();
        }

        /// <summary>
        /// 添加皮肤唯一分身 - 清除所有玩家后只保留一个指定皮肤的玩家
        /// </summary>
        public void AddSkinOnlyClone(RagdollPresetMetadata preset)
        {
            if (preset == null)
            {
                Chat.TiShi("皮肤数据无效");
                return;
            }

            if (NetGame.instance == null || NetGame.instance.local == null)
            {
                Chat.TiShi("游戏未正确初始化");
                return;
            }

            try
            {
                // 设置皮肤路径
                PresetRepository.skinPaths[0] = preset.folder;
                PresetRepository.skinPaths[1] = preset.folder;

                // 清除所有现有玩家（包括本体）
                int currentCount = NetGame.instance.local.players.Count;
                while (currentCount > 0)
                {
                    NetGame.instance.RemoveLocalPlayer(
                        NetGame.instance.local.players[currentCount - 1]);
                    currentCount--;
                }

                // 添加一个新的玩家（使用指定皮肤）
                NetGame.instance.AddLocalPlayer();

                Chat.TiShi($"已添加皮肤唯一分身: {preset.title}");
                _showSkinSelector = false;
            }
            catch (Exception ex)
            {
                Chat.TiShi("添加分身失败: " + ex.Message);
            }
        }
    }
}
