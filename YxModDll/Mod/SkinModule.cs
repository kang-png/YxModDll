using HumanAPI;
using Multiplayer;
using System;
using System.Collections.Generic;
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
        private const float SkinItemHeight = 102f;
        private const float SkinListHeight = 420f;
        private const int MaxCachedSkinPreviews = 16;
        private readonly List<RagdollPresetMetadata> _visibleSkins = new List<RagdollPresetMetadata>();
        private readonly List<SkinPreview> _skinPreviews = new List<SkinPreview>();
        private int _skinListDrawFrame = -2;
        private GUIStyle _skinItemLabelStyle;

        private sealed class SkinPreview
        {
            public RagdollPresetMetadata Preset;
            public Texture Texture;
            public bool HasReference;

            public void Release()
            {
                if (HasReference) Preset.ReleaseThumbnailReference();
            }
        }

        private void Awake()
        {
            _instance = this;
            _skinListScrollPos = Vector2.zero;
        }

        private void Update()
        {
            SkinSync.Tick();
            if (!_skinListExpanded || Time.frameCount - _skinListDrawFrame > 1)
            {
                ReleaseSkinPreviews();
                return;
            }

            LoadNextSkinPreview();
        }

        private void OnDisable() => ReleaseSkinPreviews();

        private void OnDestroy()
        {
            ReleaseSkinPreviews();
            if (_instance == this) _instance = null;
        }

        private void ReleaseSkinPreviews()
        {
            foreach (SkinPreview preview in _skinPreviews) preview.Release();
            _skinPreviews.Clear();
            _visibleSkins.Clear();
            _skinListDrawFrame = -2;
        }

        private SkinPreview FindSkinPreview(RagdollPresetMetadata preset)
        {
            for (int i = 0; i < _skinPreviews.Count; i++)
            {
                SkinPreview preview = _skinPreviews[i];
                if (!ReferenceEquals(preview.Preset, preset)) continue;
                if (i != _skinPreviews.Count - 1)
                {
                    _skinPreviews.RemoveAt(i);
                    _skinPreviews.Add(preview);
                }
                return preview;
            }
            return null;
        }

        // Unity 纹理解码留在主线程，每帧只处理当前可见条目中的一张。
        private void LoadNextSkinPreview()
        {
            foreach (RagdollPresetMetadata preset in _visibleSkins)
            {
                if (FindSkinPreview(preset) != null) continue;
                SkinPreview preview = new SkinPreview { Preset = preset };
                if (!string.IsNullOrEmpty(preset.folder))
                {
                    try
                    {
                        preview.Texture = preset.thumbnailTexture;
                        preview.HasReference = true;
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[YxMod SkinModule] 预览加载失败: " + preset.folder + ": " + ex.Message);
                    }
                }
                _skinPreviews.Add(preview);
                if (_skinPreviews.Count > MaxCachedSkinPreviews)
                {
                    _skinPreviews[0].Release();
                    _skinPreviews.RemoveAt(0);
                }
                return;
            }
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

                ReleaseSkinPreviews();
                _skinListScrollPos = Vector2.zero;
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
                ReleaseSkinPreviews();
                return;
            }

            if (WorkshopRepository.instance == null || WorkshopRepository.instance.presetRepo == null)
            {
                ReleaseSkinPreviews();
                UI.Label("皮肤仓库未加载", UI.SetLabelStyle_JuZhong());
                return;
            }

            int skinCount = WorkshopRepository.instance.presetRepo.Count;
            UI.Label($"已读取皮肤：{skinCount} 个", UI.SetLabelStyle_JuZhong());

            if (skinCount <= 0)
            {
                ReleaseSkinPreviews();
                UI.Label("当前没有可用皮肤，先点上面的“刷新皮肤”试试。", UI.SetLabelStyle_JuZhong());
                return;
            }

            Rect viewport = GUILayoutUtility.GetRect(0f, SkinListHeight, GUILayout.Height(SkinListHeight), GUILayout.ExpandWidth(true));
            float contentWidth = Mathf.Max(1f, viewport.width - Mathf.Max(16f, GUI.skin.verticalScrollbar.fixedWidth) - 4f);
            Rect content = new Rect(0f, 0f, contentWidth, skinCount * SkinItemHeight);
            _skinListScrollPos.y = Mathf.Clamp(_skinListScrollPos.y, 0f, Mathf.Max(0f, content.height - viewport.height));
            _skinListScrollPos = GUI.BeginScrollView(viewport, _skinListScrollPos, content, false, true);
            try
            {
                if (Event.current.type == EventType.Repaint)
                {
                    _visibleSkins.Clear();
                    _skinListDrawFrame = Time.frameCount;
                }

                GetVisibleSkinRange(skinCount, _skinListScrollPos.y, viewport.height, out int first, out int end);
                for (int i = first; i < end; i++)
                {
                    RagdollPresetMetadata preset = WorkshopRepository.instance.presetRepo[i];
                    if (preset == null) continue;
                    if (Event.current.type == EventType.Repaint) _visibleSkins.Add(preset);

                    Rect row = new Rect(0f, i * SkinItemHeight, contentWidth, SkinItemThumbSize);
                    DrawSkinItem(human, preset, i, ref row);
                }
            }
            finally { GUI.EndScrollView(); }
        }

        internal static void GetVisibleSkinRange(int count, float scrollY, float viewportHeight, out int first, out int end)
        {
            first = Math.Min(count, Math.Max(0, (int)Math.Floor(scrollY / SkinItemHeight)));
            end = Math.Min(count, Math.Max(first, (int)Math.Ceiling((scrollY + viewportHeight) / SkinItemHeight)));
        }

        private void DrawSkinItem(Human human, RagdollPresetMetadata preset, int index, ref Rect row)
        {
            string title = string.IsNullOrEmpty(preset.title) ? $"皮肤 {index + 1}" : preset.title;
            SkinPreview preview = FindSkinPreview(preset);
            Rect previewRect = new Rect(row.x, row.y, SkinItemThumbSize, SkinItemThumbSize);
            GUI.Box(previewRect, preview == null ? "加载中…" : preview.Texture == null ? "无预览" : "");
            if (preview != null && preview.Texture != null)
            {
                previewRect = new Rect(previewRect.x + 4f, previewRect.y + 4f, previewRect.width - 8f, previewRect.height - 8f);
                UI.DrawImage(ref previewRect, preview.Texture, ScaleMode.ScaleAndCrop);
            }

            float textX = row.x + SkinItemThumbSize + 8f;
            float textWidth = Mathf.Max(1f, row.width - SkinItemThumbSize - 8f);
            if (_skinItemLabelStyle == null)
                _skinItemLabelStyle = new GUIStyle(UI.SetLabelStyle_JuZhong()) { wordWrap = false, clipping = TextClipping.Clip };
            Rect titleRect = new Rect(textX, row.y, textWidth, 26f);
            UI.LabelAt(ref titleRect, $"{index + 1}. {title}", _skinItemLabelStyle);
            if (titleRect.Contains(Event.current.mousePosition)) UI.currentTooltip = title;
            float buttonWidth = Mathf.Max(1f, (textWidth - 4f) / 2f);
            Rect changeRect = new Rect(textX, row.y + 30f, buttonWidth, 30f);
            Rect cloneRect = new Rect(textX + buttonWidth + 4f, row.y + 30f, buttonWidth, 30f);
            bool wasEnabled = GUI.enabled;
            try
            {
                bool canChange = CanChangeSkinForTarget(human, preset);
                GUI.enabled = wasEnabled && canChange;
                if (UI.ButtonAt(ref changeRect, "换肤")) ChangeSkin(human, preset);
                if (changeRect.Contains(Event.current.mousePosition))
                    UI.currentTooltip = canChange ? GetSkinButtonTip(human) : GetDisabledSkinTip(human, preset);

                bool canClone = CanCreateCloneFromSkin(preset);
                GUI.enabled = wasEnabled && canClone;
                if (UI.ButtonAt(ref cloneRect, "创建分身")) CreateCloneFromSkin(preset);
                if (cloneRect.Contains(Event.current.mousePosition))
                    UI.currentTooltip = canClone ? "以这个皮肤新增一个本地分身" : GetDisabledCloneTip(preset);
            }
            finally { GUI.enabled = wasEnabled; }

            if (!string.IsNullOrEmpty(preset.folder))
            {
                Rect pathRect = new Rect(textX, row.y + 64f, textWidth, 26f);
                UI.LabelAt(ref pathRect, $"路径: {preset.folder}", _skinItemLabelStyle);
                if (pathRect.Contains(Event.current.mousePosition)) UI.currentTooltip = preset.folder;
            }
            Rect separator = new Rect(row.x, row.y + SkinItemThumbSize + 4f, row.width, 2f);
            GUI.Box(separator, GUIContent.none);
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
