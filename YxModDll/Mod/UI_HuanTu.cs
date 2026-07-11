using HumanAPI;
using Multiplayer;
using Steamworks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    internal class UI_HuanTu
    {
        private enum HuanTuTab
        {
            Map = 0,
            Workshop,
        }

        private enum ActiveRegisterPurpose
        {
            None,
            SequentialMapChange,
            RequestedMapQueue,
        }

        private class PendingLevelInfo
        {
            public string Title;
            public ulong FileSize;
        }

        public const int CompactWindowWidth = 1280;
        public const int CompactWindowHeight = 720;

        private const int DefaultMapSizeLimitMb = 500;
        private const string MapSizeLimitPrefsKey = "YxMod_HuanTu_MapSizeLimitMb";
        private const string SelectedLevelsPrefsKey = "YxMod_HuanTu_SelectedLevels";
        private const string AllowClientMapChangePrefsKey = "YxMod_HuanTu_AllowClientMapChange";
        private const string AutoChangeAtMapEndPrefsKey = "YxMod_HuanTu_AutoChangeAtMapEnd";
        private const string LargeSizeColor = "#FF6B6B";
        private const string NormalSizeColor = "#98FF98";
        private const string MissingMapColor = "#B0B0B0";
        private const float MapChangeCooldownSeconds = 10f;
        private const float AutoChangeAfterLastCheckpointDelaySeconds = 30f;
        private const float RequestedMapDownloadPollSeconds = 5f;
        private const float RequestedMapDownloadTimeoutSeconds = 600f;
        private const float MapPreviewWidth = 160f;
        private const float MapPreviewHeight = 90f;

        private static float kuan = CompactWindowWidth;
        private static float gao = CompactWindowHeight;
        public static Rect windowRect = new Rect((Screen.width - kuan) / 2f, (Screen.height - gao) / 2f, kuan, gao);
        private static Vector2 subscribedScrollPosition;
        private static Vector2 selectedScrollPosition;
        public static List<WorkshopLevelMetadata> subscribedLevels = new List<WorkshopLevelMetadata>();
        private static readonly List<ulong> selectedLevelIds = new List<ulong>();
        private static readonly Dictionary<ulong, ulong> installedSizeCache = new Dictionary<ulong, ulong>();
        private static readonly Dictionary<ulong, PendingLevelInfo> pendingLevelInfos = new Dictionary<ulong, PendingLevelInfo>();
        private static WorkshopLevelMetadata nextlevel;
        public static Texture2D texture2D;

        private static bool huantu = false;
        private static bool selectedLevelsLoaded;
        private static bool mapSizeLimitLoaded;
        private static int mapSizeLimitMb = DefaultMapSizeLimitMb;
        private static float nextAutoRefreshTime;
        private static GUIStyle mapRowLabelStyle;
        private static System.Random mapRandom;
        private static bool allowClientMapChange = true;
        private static bool autoChangeAtMapEnd;
        private static bool audioRiskScanEnabled = true;
        private static bool backgroundMusicCullEnabled;
        private static bool mapVideoCullEnabled;
        private static bool allowClientMapChangeLoaded;
        private static bool autoChangeAtMapEndLoaded;
        private static bool audioRiskScanEnabledLoaded;
        private static bool backgroundMusicCullEnabledLoaded;
        private static bool mapVideoCullEnabledLoaded;
        private static float queuedMapStartTime = -1f;
        private static bool queuedLobbyWaitNoticeShown;
        private static string lastAutoChangeLevelKey;
        private static int lastAutoChangeCheckpoint = -1;
        private static float lastAutoChangeTriggerTime = -999f;
        private static bool pendingAutoChangeAtMapEnd;
        private static float pendingAutoChangeTime;
        private static string pendingAutoChangeLevelKey;
        private static int pendingAutoChangeCheckpoint = -1;
        private static HuanTuTab currentTab = HuanTuTab.Map;
        private static CallResult<SteamUGCQueryCompleted_t> activeRegisterCallResult;
        private static UGCQueryHandle_t activeRegisterQueryHandle;
        private static ulong activeRegisterLevelId;
        private static NetHost activeRegisterRequester;
        private static ActiveRegisterPurpose activeRegisterPurpose;
        private static MethodInfo workshopDownloadItemMethod;
        private static bool workshopDownloadItemMethodResolved;
        private static ulong pendingRequestedMapId;
        private static NetHost pendingRequestedMapRequester;
        private static float pendingRequestedMapStartedAt;
        private static float nextRequestedMapDownloadPollTime;

        private static GUIStyle MapRowLabelStyle
        {
            get
            {
                if (mapRowLabelStyle == null)
                {
                    mapRowLabelStyle = new GUIStyle(GUI.skin.label)
                    {
                        richText = true,
                        wordWrap = true,
                        alignment = TextAnchor.MiddleLeft,
                        fontSize = 16,
                        padding = new RectOffset(6, 6, 6, 6)
                    };
                }
                return mapRowLabelStyle;
            }
        }

        private static System.Random MapRandom => mapRandom ?? (mapRandom = new System.Random());

        public static bool IsWorkshopTabActive => currentTab == HuanTuTab.Workshop;

        public static bool UseExpandedWindowLayout => IsWorkshopTabActive;

        public static void OpenMapTab()
        {
            currentTab = HuanTuTab.Map;
        }

        public static void OpenWorkshopTab()
        {
            currentTab = HuanTuTab.Workshop;
        }

        public static int MapSizeLimitMb
        {
            get
            {
                EnsureMapSizeLimitLoaded();
                return mapSizeLimitMb;
            }
            set
            {
                int clamped = Mathf.Clamp(value, 128, 4096);
                mapSizeLimitMb = clamped;
                mapSizeLimitLoaded = true;
                PlayerPrefs.SetInt(MapSizeLimitPrefsKey, clamped);
                PlayerPrefs.Save();
            }
        }


        public static bool AllowClientMapChange
        {
            get
            {
                EnsureToggleSettingsLoaded();
                return allowClientMapChange;
            }
            set
            {
                allowClientMapChange = value;
                allowClientMapChangeLoaded = true;
                PlayerPrefs.SetInt(AllowClientMapChangePrefsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static bool AutoChangeAtMapEnd
        {
            get
            {
                EnsureToggleSettingsLoaded();
                return autoChangeAtMapEnd;
            }
            set
            {
                autoChangeAtMapEnd = value;
                autoChangeAtMapEndLoaded = true;
                PlayerPrefs.SetInt(AutoChangeAtMapEndPrefsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        private static void EnsureMapSizeLimitLoaded()
        {
            if (mapSizeLimitLoaded)
            {
                return;
            }

            mapSizeLimitLoaded = true;
            mapSizeLimitMb = Mathf.Clamp(PlayerPrefs.GetInt(MapSizeLimitPrefsKey, DefaultMapSizeLimitMb), 128, 4096);
        }

        private static void EnsureToggleSettingsLoaded()
        {
            if (!allowClientMapChangeLoaded)
            {
                allowClientMapChangeLoaded = true;
                allowClientMapChange = PlayerPrefs.GetInt(AllowClientMapChangePrefsKey, 1) > 0;
            }

            if (!autoChangeAtMapEndLoaded)
            {
                autoChangeAtMapEndLoaded = true;
                autoChangeAtMapEnd = PlayerPrefs.GetInt(AutoChangeAtMapEndPrefsKey, 0) > 0;
            }

            if (!audioRiskScanEnabledLoaded)
            {
                audioRiskScanEnabledLoaded = true;
                audioRiskScanEnabled = WorkshopAudioRiskScanner.Enabled;
            }

            if (!backgroundMusicCullEnabledLoaded)
            {
                backgroundMusicCullEnabledLoaded = true;
                backgroundMusicCullEnabled = WorkshopAudioRiskScanner.BackgroundMusicCullEnabled;
            }

            if (!mapVideoCullEnabledLoaded)
            {
                mapVideoCullEnabledLoaded = true;
                mapVideoCullEnabled = WorkshopAudioRiskScanner.MapVideoCullEnabled;
            }
        }

        private static void OnAllowClientMapChangeChanged()
        {
            AllowClientMapChange = allowClientMapChange;
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, $"允许客机换图已{(allowClientMapChange ? "开启" : "关闭")}");
            }
        }

        private static void OnAutoChangeAtMapEndChanged()
        {
            AutoChangeAtMapEnd = autoChangeAtMapEnd;
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, $"地图结束自动换图已{(autoChangeAtMapEnd ? "开启" : "关闭")}");
            }
        }

        private static void OnAudioRiskScanChanged()
        {
            WorkshopAudioRiskScanner.Enabled = audioRiskScanEnabled;
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, $"音频风险扫描已{(audioRiskScanEnabled ? "开启" : "关闭")}");
            }
        }

        private static void OnBackgroundMusicCullChanged()
        {
            WorkshopAudioRiskScanner.BackgroundMusicCullEnabled = backgroundMusicCullEnabled;
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                string message = backgroundMusicCullEnabled
                    ? "剔除背景音乐已开启：实验性功能，可能损坏地图或导致不稳定；只建议在换图经常炸房、怀疑长音频/BGM导致崩溃时临时开启。"
                    : "剔除背景音乐已关闭";
                Chat.TiShi(NetGame.instance.local, message);
            }
        }

        private static void OnMapVideoCullChanged()
        {
            WorkshopAudioRiskScanner.MapVideoCullEnabled = mapVideoCullEnabled;
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                string message = mapVideoCullEnabled
                    ? "剔除地图视频已开启：实验性功能，可能损坏地图或导致不稳定；只建议在换图经常炸房、怀疑地图视频导致崩溃时临时开启。"
                    : "剔除地图视频已关闭";
                Chat.TiShi(NetGame.instance.local, message);
            }
        }

        public static bool CancelPendingMapChange(NetHost requester = null)
        {
            bool hadPending = false;
            string pendingTitle = nextlevel != null ? nextlevel.title : null;

            if (huantu || nextlevel != null || queuedMapStartTime >= 0f || queuedLobbyWaitNoticeShown)
            {
                hadPending = true;
                huantu = false;
                nextlevel = null;
                queuedMapStartTime = -1f;
                queuedLobbyWaitNoticeShown = false;
            }

            if (pendingAutoChangeAtMapEnd)
            {
                hadPending = true;
                pendingAutoChangeAtMapEnd = false;
                pendingAutoChangeTime = 0f;
                pendingAutoChangeLevelKey = null;
                pendingAutoChangeCheckpoint = -1;
            }

            if (pendingRequestedMapId != 0UL)
            {
                hadPending = true;
                ClearPendingRequestedMapChange();
            }

            if (activeRegisterCallResult != null)
            {
                hadPending = true;
                activeRegisterCallResult.Cancel();
                activeRegisterCallResult = null;
                activeRegisterLevelId = 0UL;
                activeRegisterRequester = null;
                activeRegisterPurpose = ActiveRegisterPurpose.None;
                ReleaseActiveRegisterQueryHandle();
            }

            if (!hadPending)
            {
                TipMapChange(requester, "当前没有等待中的换图");
                return false;
            }

            string message = string.IsNullOrEmpty(pendingTitle) ? "已中断等待中的换图" : "已中断换图：" + pendingTitle;
            TipMapChange(requester, message);
            if (requester != null && NetGame.instance != null && NetGame.instance.local != null && requester != NetGame.instance.local)
            {
                Chat.TiShi(NetGame.instance.local, $"玩家 {requester.name} 中断了等待中的换图");
            }
            return true;
        }


        public static void Update()
        {
            EnsureSelectedLevelsLoaded();
            EnsureMapSizeLimitLoaded();
            EnsureToggleSettingsLoaded();
            WorkshopAutoMap.Update();
            ProcessPendingAutoChangeAtMapEnd();
            ProcessPendingRequestedMapChange();

            if (subscribedLevels.Count == 0 && pendingLevelInfos.Count == 0 && Time.unscaledTime >= nextAutoRefreshTime)
            {
                if (App.state == AppSate.Startup || App.state == AppSate.Menu || App.state == AppSate.ServerLobby || App.state == AppSate.ServerPlayLevel)
                {
                    nextAutoRefreshTime = Time.unscaledTime + 3f;
                    RefreshSubscriptions();
                }
            }

            if (huantu && App.state == AppSate.ServerLobby && nextlevel != null)
            {
                if (queuedMapStartTime < 0f)
                {
                    queuedMapStartTime = Time.unscaledTime + MapChangeCooldownSeconds;
                    if (!queuedLobbyWaitNoticeShown && NetGame.instance != null && NetGame.instance.local != null)
                    {
                        queuedLobbyWaitNoticeShown = true;
                        Chat.TiShi(NetGame.instance.local, $"已回到大厅，等待 {MapChangeCooldownSeconds:0} 秒释放上一张地图资源后，再加载：{nextlevel.title}");
                    }
                    return;
                }

                if (Time.unscaledTime < queuedMapStartTime)
                {
                    return;
                }

                WorkshopLevelMetadata levelToStart = nextlevel;
                huantu = false;
                nextlevel = null;
                queuedMapStartTime = -1f;
                queuedLobbyWaitNoticeShown = false;
                StartGameServer(levelToStart.workshopId, levelToStart.levelType);
            }
        }

        public static void CreatUI()
        {
            float kehuquHeight = UI_Main.huantuUI_gao - UI_Windows.biaotiUiheight;
            float kehuquWeith = UI_Main.huantuUI_kuan;

            Rect listRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(listRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(listRect);
            DrawWindow();
            GUILayout.EndArea();
        }

        public static void RefreshSubscriptions()
        {
            try
            {
                WorkshopRepository.instance.ReloadSubscriptions();
                List<WorkshopLevelMetadata> levels = WorkshopRepository.instance.levelRepo.BySource(WorkshopItemSource.Subscription);
                subscribedLevels = levels ?? new List<WorkshopLevelMetadata>();

                for (int i = 0; i < subscribedLevels.Count; i++)
                {
                    CacheLevelSize(subscribedLevels[i]);
                    if (subscribedLevels[i] != null)
                    {
                        pendingLevelInfos.Remove(subscribedLevels[i].workshopId);
                    }
                }
            }
            catch
            {
            }
        }

        public static void EnsureSelectedLevelsLoaded()
        {
            if (selectedLevelsLoaded)
            {
                return;
            }

            selectedLevelsLoaded = true;
            selectedLevelIds.Clear();
            string raw = PlayerPrefs.GetString(SelectedLevelsPrefsKey, string.Empty);
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            string[] split = raw.Split('|');
            for (int i = 0; i < split.Length; i++)
            {
                if (ulong.TryParse(split[i], out ulong id) && !selectedLevelIds.Contains(id))
                {
                    selectedLevelIds.Add(id);
                }
            }
        }

        private static void SaveSelectedLevels()
        {
            if (selectedLevelIds.Count == 0)
            {
                PlayerPrefs.DeleteKey(SelectedLevelsPrefsKey);
            }
            else
            {
                string[] ids = new string[selectedLevelIds.Count];
                for (int i = 0; i < selectedLevelIds.Count; i++)
                {
                    ids[i] = selectedLevelIds[i].ToString();
                }
                PlayerPrefs.SetString(SelectedLevelsPrefsKey, string.Join("|", ids));
            }
            PlayerPrefs.Save();
        }

        private static void AddToSelectedList(WorkshopLevelMetadata level)
        {
            AddToSelectedList(level, false);
        }

        private static void AddToSelectedList(WorkshopLevelMetadata level, bool silent)
        {
            if (level == null)
            {
                return;
            }

            EnsureSelectedLevelsLoaded();
            if (selectedLevelIds.Contains(level.workshopId))
            {
                if (!silent)
                {
                    Chat.TiShi(NetGame.instance.local, "这张地图已经在换图列表里了");
                }
                return;
            }

            selectedLevelIds.Add(level.workshopId);
            CacheLevelSize(level);
            SaveSelectedLevels();
            if (!silent)
            {
                Chat.TiShi(NetGame.instance.local, $"已添加到换图列表：{level.title}");
            }
        }

        private static bool PutLevelAtFront(ulong workshopId, string title, ulong fileSize)
        {
            if (workshopId == 0UL)
            {
                return false;
            }

            EnsureSelectedLevelsLoaded();
            CachePendingLevelInfo(workshopId, title, fileSize);
            selectedLevelIds.Remove(workshopId);
            selectedLevelIds.Insert(0, workshopId);
            SaveSelectedLevels();
            return true;
        }

        public static bool TryAddSubscribedLevelToSelectedList(ulong workshopId, bool silent)
        {
            EnsureSelectedLevelsLoaded();
            if (selectedLevelIds.Contains(workshopId))
            {
                return true;
            }

            WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
            if (level == null)
            {
                return false;
            }

            AddToSelectedList(level, silent);
            return selectedLevelIds.Contains(workshopId);
        }

        public static bool TryAddLevelIdToSelectedList(ulong workshopId)
        {
            return TryAddLevelIdToSelectedList(workshopId, null, 0UL);
        }

        public static bool TryAddLevelIdToSelectedList(ulong workshopId, string title, ulong fileSize)
        {
            if (workshopId == 0UL)
            {
                return false;
            }

            EnsureSelectedLevelsLoaded();
            CachePendingLevelInfo(workshopId, title, fileSize);
            if (selectedLevelIds.Contains(workshopId))
            {
                return true;
            }

            selectedLevelIds.Add(workshopId);
            SaveSelectedLevels();
            return true;
        }

        private static void CachePendingLevelInfo(ulong workshopId, string title, ulong fileSize)
        {
            if (workshopId == 0UL || (string.IsNullOrEmpty(title) && fileSize == 0UL))
            {
                return;
            }

            pendingLevelInfos[workshopId] = new PendingLevelInfo
            {
                Title = title,
                FileSize = fileSize
            };
        }

        public static bool IsLevelReservedForMapChange(ulong workshopId)
        {
            EnsureSelectedLevelsLoaded();
            if (selectedLevelIds.Contains(workshopId))
            {
                return true;
            }

            if (nextlevel != null && nextlevel.workshopId == workshopId)
            {
                return true;
            }

            return NetGame.instance != null && NetGame.instance.currentLevel == workshopId;
        }

        private static void RemoveFromSelectedList(ulong workshopId)
        {
            EnsureSelectedLevelsLoaded();
            if (selectedLevelIds.Remove(workshopId))
            {
                SaveSelectedLevels();
            }
        }

        private static void ClearSelectedList()
        {
            EnsureSelectedLevelsLoaded();
            selectedLevelIds.Clear();
            SaveSelectedLevels();
            Chat.TiShi(NetGame.instance.local, "换图列表已清空");
        }

        public static WorkshopLevelMetadata FindSubscribedLevelById(ulong workshopId)
        {
            for (int i = 0; i < subscribedLevels.Count; i++)
            {
                if (subscribedLevels[i] != null && subscribedLevels[i].workshopId == workshopId)
                {
                    return subscribedLevels[i];
                }
            }
            return null;
        }

        private static void AddRegisteredLevel(WorkshopLevelMetadata level)
        {
            if (level == null || level.workshopId == 0UL)
            {
                return;
            }

            for (int i = subscribedLevels.Count - 1; i >= 0; i--)
            {
                if (subscribedLevels[i] == null || subscribedLevels[i].workshopId == level.workshopId)
                {
                    subscribedLevels.RemoveAt(i);
                }
            }
            subscribedLevels.Add(level);
            pendingLevelInfos.Remove(level.workshopId);
            CacheLevelSize(level);

            try
            {
                if (WorkshopRepository.instance != null && WorkshopRepository.instance.levelRepo != null)
                {
                    WorkshopRepository.instance.levelRepo.AddItem(WorkshopItemSource.Subscription, level);
                }
            }
            catch
            {
            }
        }

        private static void DrawWindow()
        {
            texture2D = null;

            GUILayout.BeginVertical();
            if (DrawRootTabs())
            {
                GUILayout.EndVertical();
                return;
            }

            GUILayout.Space(6f);

            if (currentTab == HuanTuTab.Map)
            {
                DrawMapWindow();
            }
            else
            {
                UI_WorkShop.CreatUI();
            }

            GUILayout.EndVertical();
        }

        private static bool DrawRootTabs()
        {
            bool tabChanged = false;

            GUILayout.BeginHorizontal();
            if (DrawRootTabButton("换图", currentTab == HuanTuTab.Map))
            {
                OpenMapTab();
                tabChanged = true;
            }
            if (DrawRootTabButton("创意工坊", currentTab == HuanTuTab.Workshop))
            {
                OpenWorkshopTab();
                tabChanged = true;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            return tabChanged;
        }

        private static bool DrawRootTabButton(string text, bool active)
        {
            float width = GetTranslatedButtonWidth(text, 110f);
            return UI.TabButton(text, active, GUILayout.Width(width), GUILayout.Height(32f)) && !active;
        }

        private static void DrawMapWindow()
        {
            EnsureSelectedLevelsLoaded();
            EnsureToggleSettingsLoaded();
            GUILayout.Label($"<b>提示：</b>32位游戏建议地图尽量不要超过 <color={LargeSizeColor}>{MapSizeLimitMb}MB</color>。地图过大、玩家过多或高分辨率皮肤过多时都更容易爆内存。", UI.SetLabelStyle_JuZhong());
            //GUILayout.Label($"<b>提示：</b>换图会先回大厅，再等待 {MapChangeCooldownSeconds:0} 秒释放旧地图资源，然后才加载下一张图。", UI.SetLabelStyle_JuZhong());
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.BeginVertical();
            GUILayout.Label(ColorfulSpeek.colorshows(UI.TranslateButtonText("换图设置")), UI.SetLabelStyle_JuZhong());
            GUILayout.BeginHorizontal();
            bool canEditHostOptions = !NetGame.isClient || NetGame.isLocal || NetGame.isServer;
            GUI.enabled = canEditHostOptions;
            UI.CreatAnNiu_AnXia("允许客机换图", ref allowClientMapChange, false, OnAllowClientMapChangeChanged, UI.Tip.HostMapPermission);
            UI.CreatAnNiu_AnXia("地图结束自动换图", ref autoChangeAtMapEnd, false, OnAutoChangeAtMapEndChanged, UI.Tip.AutoMapAtEnd);
            UI.CreatAnNiu_AnXia("换图后30秒禁止加入", ref UI_SheZhi.blockJoinAfterMapLoad, false, UI_SheZhi.SetBlockJoinAfterMapLoad,
                "新图加载完成后临时关闭加入30秒，降低换图后玩家皮肤加载的内存峰值。");
            GUI.enabled = true;
            UI.CreatAnNiu_AnXia("剔除背景音乐", ref backgroundMusicCullEnabled, false, OnBackgroundMusicCullChanged,
                "默认关闭。实验性功能，可能损坏地图或导致不稳定，也可能降低换图炸房几率。建议只在某些地图因 BGM/长音频疑似炸房时临时开启；会为 data 留备份。");
            UI.CreatAnNiu_AnXia("剔除地图视频", ref mapVideoCullEnabled, false, OnMapVideoCullChanged,
                "默认关闭。实验性功能，可能损坏地图或导致不稳定，也可能降低换图炸房几率。建议只在某些地图因视频解码疑似炸房时临时开启；会为 data 留备份。");
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            if (NetGame.isClient && !NetGame.isLocal && !NetGame.isServer)
            {
                GUILayout.Label("换图权限、自动换图和换图后禁止加入以房主设置为准，客机本地切换不会生效。", UI.SetLabelStyle_JuZhong());
            }
            GUILayout.Space(6f);

            GUILayout.BeginHorizontal();

            DrawSubscribedColumn();
            GUILayout.Space(8f);
            DrawSelectedColumn();

            GUILayout.EndHorizontal();
        }

        private static float GetTranslatedButtonWidth(string text, float minWidth)
        {
            string translated = UI.TranslateButtonText(text);
            float calculated = UI.styleButton().CalcSize(new GUIContent(translated)).x + 20f;
            return Mathf.Max(minWidth, calculated);
        }

        private static void DrawSubscribedColumn()
        {
            float columnWidth = (UI_Main.huantuUI_kuan - 18f) * 0.5f;
            GUILayout.BeginVertical(GUILayout.Width(columnWidth));
            GUILayout.Label(ColorfulSpeek.colorshows($"{UI.TranslateButtonText("订阅地图")}：{subscribedLevels.Count}{UI.TranslateButtonText("个")}"), UI.SetLabelStyle_JuZhong());

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu("刷新订阅", false, () =>
            {
                RefreshSubscriptions();
                Chat.TiShi(NetGame.instance.local, $"已刷新订阅地图，共 {subscribedLevels.Count} 张");
            }, UI.Tip.RefreshSubscribedMaps);
            GUILayout.EndHorizontal();

            subscribedScrollPosition = GUILayout.BeginScrollView(subscribedScrollPosition, GUILayout.Height(UI_Main.huantuUI_gao - 240));
            if (subscribedLevels.Count == 0)
            {
                GUILayout.Label(UI.TranslateButtonText("当前没有读到订阅地图，点上面的刷新试试。"), UI.SetLabelStyle_JuZhong());
            }
            else
            {
                for (int i = 0; i < subscribedLevels.Count; i++)
                {
                    DrawSubscribedLevelRow(subscribedLevels[i]);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private static void DrawSelectedColumn()
        {
            float columnWidth = (UI_Main.huantuUI_kuan - 18f) * 0.5f;
            GUILayout.BeginVertical(GUILayout.Width(columnWidth));
            GUILayout.Label(ColorfulSpeek.colorshows($"{UI.TranslateButtonText("换图列表")}：{selectedLevelIds.Count}{UI.TranslateButtonText("个")}"), UI.SetLabelStyle_JuZhong());

            GUILayout.BeginHorizontal();
            string sequentialText = NetGame.isClient ? "顺序请求" : "顺序换图";
            string randomText = NetGame.isClient ? "随机请求" : "随机换图";
            UI.CreatAnNiu(sequentialText, false, TriggerSequentialSelectedLevel, UI.Tip.SequentialMap);
            UI.CreatAnNiu(randomText, false, TriggerRandomSubscribedLevel, UI.RandomMapUnderSizeTip(MapSizeLimitMb));
            UI.CreatAnNiu("中断换图", false, TriggerCancelMapChange, "取消正在等待加载的换图、最后一关自动换图倒计时和队首主动登记。");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu("清空列表", false, ClearSelectedList, UI.Tip.ClearMapList);
            GUI.enabled = !WorkshopAutoMap.IsWorking;
            UI.CreatAnNiu("清理临时订阅", false, () => WorkshopAutoMap.CleanupTemporarySubscriptions(true), UI.Tip.ClearTemporarySubscriptions);
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.enabled = !WorkshopAutoMap.IsWorking;
            UI.CreatAnNiu("100-300M", false, () => WorkshopAutoMap.StartPreset(WorkshopAutoMap.Preset.Maps100To300), UI.Tip.AutoSubscribe100To300);
            UI.CreatAnNiu("300-500M", false, () => WorkshopAutoMap.StartPreset(WorkshopAutoMap.Preset.Maps300To500), UI.Tip.AutoSubscribe300To500);
            UI.CreatAnNiu("100-500M", false, () => WorkshopAutoMap.StartPreset(WorkshopAutoMap.Preset.Maps100To500), UI.Tip.AutoSubscribe100To500);
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(WorkshopAutoMap.StatusText))
            {
                GUILayout.Label(WorkshopAutoMap.StatusText, UI.SetLabelStyle_JuZhong());
            }

            selectedScrollPosition = GUILayout.BeginScrollView(selectedScrollPosition, GUILayout.Height(UI_Main.huantuUI_gao - 300));
            if (selectedLevelIds.Count == 0)
            {
                GUILayout.Label(UI.TranslateButtonText("左边点“添加”后，这里会变成你的常用换图列表。"), UI.SetLabelStyle_JuZhong());
            }
            else
            {
                for (int i = 0; i < selectedLevelIds.Count; i++)
                {
                    DrawSelectedLevelRow(selectedLevelIds[i], i);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private static void DrawSubscribedLevelRow(WorkshopLevelMetadata level)
        {
            if (level == null)
            {
                return;
            }

            ulong sizeBytes = CacheLevelSize(level);
            bool alreadyAdded = !NetGame.isClient && selectedLevelIds.Contains(level.workshopId);

            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(BuildLevelLabel(level, sizeBytes), MapRowLabelStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            string actionName = NetGame.isClient ? "请求" : "换图";
            if (UI.Button(actionName, GUILayout.Width(GetTranslatedButtonWidth(actionName, 70f))))
            {
                TriggerLevelAction(level);
            }
            GUI.enabled = !alreadyAdded;
            string addButtonText = alreadyAdded ? "已添加" : "添加";
            if (UI.Button(addButtonText, GUILayout.Width(GetTranslatedButtonWidth(addButtonText, 70f))))
            {
                TriggerAddLevel(level);
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.Space(4f);
        }

        private static void DrawSelectedLevelRow(ulong workshopId, int index)
        {
            WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
            ulong sizeBytes = level != null ? CacheLevelSize(level) : 0UL;
            bool isMissing = level == null;
            PendingLevelInfo pendingInfo = null;
            if (isMissing)
            {
                pendingLevelInfos.TryGetValue(workshopId, out pendingInfo);
            }

            GUILayout.BeginVertical(GUI.skin.box);
            string label;
            if (!isMissing)
            {
                label = $"<b>#{index + 1}</b> {BuildLevelLabel(level, sizeBytes)}";
            }
            else if (pendingInfo != null)
            {
                label = BuildPendingLevelLabel(index, workshopId, pendingInfo);
            }
            else
            {
                label = $"<color={MissingMapColor}>#{index + 1} 未读到此地图\nID: {workshopId}</color>";
            }
            GUILayout.Label(label, MapRowLabelStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            if (!isMissing)
            {
                string actionName = NetGame.isClient ? "请求换图" : "换图";
                if (UI.Button(actionName, GUILayout.Width(GetTranslatedButtonWidth(actionName, 90f))))
                {
                    TriggerLevelAction(level);
                }
            }
            else if (pendingInfo != null)
            {
                GUI.enabled = false;
                UI.Button("等待下载", GUILayout.Width(GetTranslatedButtonWidth("等待下载", 90f)));
                GUI.enabled = true;
            }
            if (UI.Button("移除", GUILayout.Width(GetTranslatedButtonWidth("移除", 70f))))
            {
                RemoveFromSelectedList(workshopId);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.Space(4f);
        }

        private static string BuildPendingLevelLabel(int index, ulong workshopId, PendingLevelInfo pendingInfo)
        {
            string title = string.IsNullOrEmpty(pendingInfo.Title) ? workshopId.ToString() : pendingInfo.Title;
            string safeTitle = EscapeRichText(title);
            string sizeText = pendingInfo.FileSize > 0UL ? FormatMapSize(pendingInfo.FileSize) : "大小未知";
            return $"<b>#{index + 1}</b> <size=16><b>{safeTitle}</b></size>\n<size=14><color={MissingMapColor}>{sizeText}，等待 Steam 下载/登记</color></size>";
        }

        private static void TriggerSequentialSelectedLevel()
        {
            if (NetGame.isClient)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("huantushunxu"), "1");
                Chat.TiShi(NetGame.instance.local, "已向房主发送顺序换图请求");
                return;
            }

            if (!TryRequestOrStartSequentialMap(null))
            {
                Chat.TiShi(NetGame.instance.local, "右边列表里没有可用地图，先检查换图列表或刷新订阅");
            }
        }

        private static void TriggerRandomSubscribedLevel()
        {
            if (NetGame.isClient)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("huantusuiji"), "1");
                Chat.TiShi(NetGame.instance.local, $"已向房主发送随机换图请求（仅抽取不超过 {MapSizeLimitMb}MB 的地图）");
                return;
            }

            if (!TryRequestOrStartRandomSubscribedMap(null))
            {
                Chat.TiShi(NetGame.instance.local, $"没有找到已订阅且不超过 {MapSizeLimitMb}MB 的可用地图，先点左边刷新订阅试试");
            }
        }

        private static void TriggerCancelMapChange()
        {
            if (NetGame.isClient)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("huantuquxiao"), "1");
                Chat.TiShi(NetGame.instance.local, "已向房主发送中断换图请求");
                return;
            }

            CancelPendingMapChange(null);
        }

        private static void TriggerLevelAction(WorkshopLevelMetadata level)
        {
            if (level == null)
            {
                return;
            }

            if (NetGame.isClient)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("huantu"), level.workshopId.ToString());
                Chat.TiShi(NetGame.instance.local, $"已向房主发送换图请求：{level.title}");
                WarnIfMapLarge(level, NetGame.instance.local);
            }
            else
            {
                ChangeToLevel(level, null, false);
            }
        }

        private static void TriggerAddLevel(WorkshopLevelMetadata level)
        {
            if (level == null)
            {
                return;
            }

            if (NetGame.isClient)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("huantutianjia"), level.workshopId.ToString());
                Chat.TiShi(NetGame.instance.local, $"已申请添加到房主换图列表末尾：{level.title}");
                return;
            }

            AddToSelectedList(level);
        }

        public static bool TryRequestOrStartMapById(ulong workshopId, NetHost requester)
        {
            if (workshopId == 0UL)
            {
                return false;
            }

            EnsureSelectedLevelsLoaded();
            WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
            if (level == null)
            {
                RefreshSubscriptions();
                level = FindSubscribedLevelById(workshopId);
            }

            bool alreadyQueued = selectedLevelIds.Contains(workshopId);
            string title = level != null ? level.title : "请求地图 " + workshopId;
            ulong fileSize = level != null ? CacheLevelSize(level) : 0UL;
            PutLevelAtFront(workshopId, title, fileSize);

            if (pendingRequestedMapId != 0UL)
            {
                if (pendingRequestedMapId != workshopId)
                {
                    TipMapChange(pendingRequestedMapRequester, "新的换图请求已替换上一张等待下载的地图");
                }
                ClearPendingRequestedMapChange();
            }

            PublishedFileId_t fileId = new PublishedFileId_t(workshopId);
            if (level != null && IsWorkshopInstalled(fileId))
            {
                TipRequestedMapQueued(requester, level.title, workshopId, alreadyQueued, false, true, true);
                if (ChangeToLevel(level, requester, requester != null))
                {
                    return true;
                }

                TipRequestedMapAutoChangeFailed(requester, level.title);
                return false;
            }

            bool subscribedNow = false;
            if (!TrySubscribeRequestedMap(workshopId, out subscribedNow))
            {
                TipMapChange(requester, "Steam 未运行或订阅失败，自动换图未能开始。可以稍等 Steam 下载完成后，再手动点“请求”申请换图：" + workshopId);
                return false;
            }

            TipRequestedMapQueued(requester, level != null ? level.title : null, workshopId, alreadyQueued, subscribedNow, true, false);
            BeginPendingRequestedMapChange(workshopId, requester);
            TryRegisterRequestedMapDetails(workshopId, requester);
            return true;
        }

        public static bool TryAddClientMapToQueue(ulong workshopId, NetHost requester)
        {
            if (workshopId == 0UL)
            {
                return false;
            }

            EnsureSelectedLevelsLoaded();
            WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
            if (level == null)
            {
                RefreshSubscriptions();
                level = FindSubscribedLevelById(workshopId);
            }

            bool alreadyQueued = selectedLevelIds.Contains(workshopId);
            bool subscribedNow = false;
            if ((level == null || !IsWorkshopInstalled(new PublishedFileId_t(workshopId))) &&
                !TrySubscribeRequestedMap(workshopId, out subscribedNow))
            {
                TipMapChange(requester, "Steam 未运行或订阅失败，无法添加到房主换图列表：" + workshopId);
                return false;
            }

            if (!alreadyQueued)
            {
                TryAddLevelIdToSelectedList(
                    workshopId,
                    level != null ? level.title : "客机添加地图 " + workshopId,
                    level != null ? CacheLevelSize(level) : 0UL);
            }

            TipRequestedMapQueued(requester, level != null ? level.title : null, workshopId, alreadyQueued, subscribedNow, false, false);
            if (level == null)
            {
                TryRegisterRequestedMapDetails(workshopId, requester);
            }
            return true;
        }

        public static bool TryRequestOrStartSequentialMap(NetHost requester)
        {
            EnsureSelectedLevelsLoaded();

            for (int i = 0; i < selectedLevelIds.Count; i++)
            {
                ulong workshopId = selectedLevelIds[i];
                WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
                if (level != null && !IsCurrentLevel(level))
                {
                    if (TrySkipAudioRiskLevel(level, requester))
                    {
                        i--;
                        continue;
                    }
                    return ChangeToLevel(level, requester, requester != null);
                }
                if (level == null)
                {
                    return TryRegisterLevelForSequentialMap(workshopId, requester);
                }
            }

            RefreshSubscriptions();
            for (int i = 0; i < selectedLevelIds.Count; i++)
            {
                ulong workshopId = selectedLevelIds[i];
                WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
                if (level != null && !IsCurrentLevel(level))
                {
                    if (TrySkipAudioRiskLevel(level, requester))
                    {
                        i--;
                        continue;
                    }
                    return ChangeToLevel(level, requester, requester != null);
                }
                if (level == null)
                {
                    return TryRegisterLevelForSequentialMap(workshopId, requester);
                }
            }

            if (requester != null)
            {
                Chat.TiShi(requester, "房主的换图列表里没有可用地图，先让房主检查右侧列表并刷新订阅");
            }
            return false;
        }

        private static bool TrySkipAudioRiskLevel(WorkshopLevelMetadata level, NetHost requester)
        {
            if (!WorkshopAudioRiskScanner.ShouldBlockLevel(level, out string audioRiskMessage))
            {
                return false;
            }

            Chat.TiShi(NetGame.instance.local, audioRiskMessage, TiShiMsgId.XiTongTiShi);
            Chat.TiShi(NetGame.instance.local, $"队列已跳过风险地图：{level.title}");
            if (requester != null && requester != NetGame.instance.local)
            {
                Chat.TiShi(requester, $"队列已跳过风险地图：{level.title}");
            }
            RemoveFromSelectedList(level.workshopId);
            return true;
        }

        private static bool TryRegisterLevelForSequentialMap(ulong workshopId, NetHost requester)
        {
            if (workshopId == 0UL)
            {
                return false;
            }

            if (!SteamAPI.IsSteamRunning())
            {
                TipMapChange(requester, "Steam 未运行，无法主动登记队首地图");
                return false;
            }

            if (activeRegisterCallResult != null && activeRegisterLevelId == workshopId)
            {
                TipMapChange(requester, "队首地图正在主动登记，请稍候再点一次顺序换图");
                return true;
            }

            if (activeRegisterCallResult != null)
            {
                activeRegisterCallResult.Cancel();
                activeRegisterCallResult = null;
                activeRegisterPurpose = ActiveRegisterPurpose.None;
                ReleaseActiveRegisterQueryHandle();
            }

            try
            {
                PublishedFileId_t[] ids = { new PublishedFileId_t(workshopId) };
                UGCQueryHandle_t handle = SteamUGC.CreateQueryUGCDetailsRequest(ids, 1u);
                SteamAPICall_t apiCall = SteamUGC.SendQueryUGCRequest(handle);

                activeRegisterLevelId = workshopId;
                activeRegisterRequester = requester;
                activeRegisterQueryHandle = handle;
                activeRegisterPurpose = ActiveRegisterPurpose.SequentialMapChange;
                activeRegisterCallResult = CallResult<SteamUGCQueryCompleted_t>.Create(OnActiveRegisterCompleted);
                activeRegisterCallResult.Set(apiCall);
                TipMapChange(requester, "队首地图未登记，正在主动登记：" + workshopId);
                return true;
            }
            catch (Exception ex)
            {
                activeRegisterLevelId = 0UL;
                activeRegisterRequester = null;
                activeRegisterCallResult = null;
                activeRegisterPurpose = ActiveRegisterPurpose.None;
                ReleaseActiveRegisterQueryHandle();
                Debug.LogWarning("[UI_HuanTu] 主动登记队首地图失败: " + workshopId + " " + ex.Message);
                TipMapChange(requester, "主动登记队首地图失败：" + workshopId);
                return false;
            }
        }

        private static void OnActiveRegisterCompleted(SteamUGCQueryCompleted_t result, bool bIOFailure)
        {
            ulong workshopId = activeRegisterLevelId;
            NetHost requester = activeRegisterRequester;
            ActiveRegisterPurpose purpose = activeRegisterPurpose;
            activeRegisterCallResult = null;
            activeRegisterLevelId = 0UL;
            activeRegisterRequester = null;
            activeRegisterPurpose = ActiveRegisterPurpose.None;
            activeRegisterQueryHandle = default(UGCQueryHandle_t);

            try
            {
                if (bIOFailure || result.m_eResult != EResult.k_EResultOK)
                {
                    TipActiveRegisterFailed(purpose, requester, workshopId);
                    return;
                }

                SteamUGCDetails_t details;
                if (!SteamUGC.GetQueryUGCResult(result.m_handle, 0u, out details))
                {
                    TipActiveRegisterFailed(purpose, requester, workshopId);
                    return;
                }

                WorkshopLevelMetadata level = new BuiltinLevelMetadata
                {
                    folder = "ws:" + workshopId + "/",
                    workshopId = workshopId,
                    itemType = WorkshopItemType.Level,
                    levelType = WorkshopItemSource.Subscription,
                    title = string.IsNullOrEmpty(details.m_rgchTitle) ? workshopId.ToString() : details.m_rgchTitle,
                    description = details.m_rgchDescription
                };

                if (purpose == ActiveRegisterPurpose.RequestedMapQueue)
                {
                    ulong fileSize = details.m_nFileSize > 0 ? (ulong)details.m_nFileSize : 0UL;
                    TryAddLevelIdToSelectedList(workshopId, level.title, fileSize);
                    if (IsWorkshopSubscribed(new PublishedFileId_t(workshopId)))
                    {
                        AddRegisteredLevel(level);
                    }
                    return;
                }

                AddRegisteredLevel(level);
                TipMapChange(requester, "队首地图已主动登记，准备换图：" + level.title);
                ChangeToLevel(level, requester, requester != null);
            }
            finally
            {
                try
                {
                    SteamUGC.ReleaseQueryUGCRequest(result.m_handle);
                }
                catch
                {
                }
            }
        }

        private static bool TryRegisterRequestedMapDetails(ulong workshopId, NetHost requester)
        {
            if (workshopId == 0UL || !SteamAPI.IsSteamRunning())
            {
                return false;
            }

            if (activeRegisterCallResult != null && activeRegisterLevelId == workshopId)
            {
                TipMapChange(requester, "主机正在读取这张地图的信息，请稍候：" + workshopId);
                return true;
            }

            if (activeRegisterCallResult != null)
            {
                activeRegisterCallResult.Cancel();
                activeRegisterCallResult = null;
                activeRegisterPurpose = ActiveRegisterPurpose.None;
                ReleaseActiveRegisterQueryHandle();
            }

            try
            {
                PublishedFileId_t[] ids = { new PublishedFileId_t(workshopId) };
                UGCQueryHandle_t handle = SteamUGC.CreateQueryUGCDetailsRequest(ids, 1u);
                SteamAPICall_t apiCall = SteamUGC.SendQueryUGCRequest(handle);

                activeRegisterLevelId = workshopId;
                activeRegisterRequester = requester;
                activeRegisterQueryHandle = handle;
                activeRegisterPurpose = ActiveRegisterPurpose.RequestedMapQueue;
                activeRegisterCallResult = CallResult<SteamUGCQueryCompleted_t>.Create(OnActiveRegisterCompleted);
                activeRegisterCallResult.Set(apiCall);
                return true;
            }
            catch (Exception ex)
            {
                activeRegisterLevelId = 0UL;
                activeRegisterRequester = null;
                activeRegisterCallResult = null;
                activeRegisterPurpose = ActiveRegisterPurpose.None;
                ReleaseActiveRegisterQueryHandle();
                Debug.LogWarning("[UI_HuanTu] 读取请求地图信息失败: " + workshopId + " " + ex.Message);
                return false;
            }
        }

        private static bool TrySubscribeRequestedMap(ulong workshopId, out bool subscribedNow)
        {
            subscribedNow = false;
            if (!SteamAPI.IsSteamRunning())
            {
                return false;
            }

            PublishedFileId_t fileId = new PublishedFileId_t(workshopId);
            try
            {
                if (!IsWorkshopSubscribed(fileId))
                {
                    SteamUGC.SubscribeItem(fileId);
                    subscribedNow = true;
                }
                TryDownloadWorkshopItem(fileId);
                RefreshSubscriptions();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UI_HuanTu] 订阅请求地图失败: " + workshopId + " " + ex.Message);
                return false;
            }
        }

        private static bool IsWorkshopSubscribed(PublishedFileId_t fileId)
        {
            try
            {
                uint state = SteamUGC.GetItemState(fileId);
                return (state & (uint)EItemState.k_EItemStateSubscribed) != 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsWorkshopInstalled(PublishedFileId_t fileId)
        {
            try
            {
                uint state = SteamUGC.GetItemState(fileId);
                return (state & (uint)EItemState.k_EItemStateInstalled) != 0;
            }
            catch
            {
                return false;
            }
        }

        private static void BeginPendingRequestedMapChange(ulong workshopId, NetHost requester)
        {
            if (pendingRequestedMapId != 0UL && pendingRequestedMapId != workshopId)
            {
                TipMapChange(pendingRequestedMapRequester, "新的换图请求已替换上一张等待下载的地图");
            }

            pendingRequestedMapId = workshopId;
            pendingRequestedMapRequester = requester;
            pendingRequestedMapStartedAt = Time.unscaledTime;
            nextRequestedMapDownloadPollTime = Time.unscaledTime + RequestedMapDownloadPollSeconds;
        }

        private static void ProcessPendingRequestedMapChange()
        {
            if (pendingRequestedMapId == 0UL || Time.unscaledTime < nextRequestedMapDownloadPollTime)
            {
                return;
            }

            nextRequestedMapDownloadPollTime = Time.unscaledTime + RequestedMapDownloadPollSeconds;
            ulong workshopId = pendingRequestedMapId;
            NetHost requester = pendingRequestedMapRequester;
            if (Time.unscaledTime - pendingRequestedMapStartedAt >= RequestedMapDownloadTimeoutSeconds)
            {
                ClearPendingRequestedMapChange();
                TipRequestedMapAutoChangeFailed(requester, workshopId.ToString());
                return;
            }

            PublishedFileId_t fileId = new PublishedFileId_t(workshopId);
            if (!IsWorkshopInstalled(fileId))
            {
                return;
            }

            RefreshSubscriptions();
            WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
            if (level == null)
            {
                return;
            }

            ClearPendingRequestedMapChange();
            Chat.TiShi("Steam 已下载完成，正在自动换图：" + level.title);
            if (!ChangeToLevel(level, requester, requester != null))
            {
                TipRequestedMapAutoChangeFailed(requester, level.title);
            }
        }

        private static void ClearPendingRequestedMapChange()
        {
            pendingRequestedMapId = 0UL;
            pendingRequestedMapRequester = null;
            pendingRequestedMapStartedAt = 0f;
            nextRequestedMapDownloadPollTime = 0f;
        }

        private static void TipRequestedMapAutoChangeFailed(NetHost requester, string mapName)
        {
            TipMapChange(requester, "自动换图失败：" + mapName + "。可以稍等 Steam 下载完成后，再手动点“请求”申请换图");
        }

        private static void TryDownloadWorkshopItem(PublishedFileId_t fileId)
        {
            try
            {
                MethodInfo method = GetWorkshopDownloadItemMethod();
                if (method != null)
                {
                    method.Invoke(null, new object[] { fileId, true });
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[UI_HuanTu] DownloadItem 调用失败: " + fileId + " " + ex.Message);
            }
        }

        private static MethodInfo GetWorkshopDownloadItemMethod()
        {
            if (workshopDownloadItemMethodResolved)
            {
                return workshopDownloadItemMethod;
            }

            workshopDownloadItemMethodResolved = true;
            workshopDownloadItemMethod = typeof(SteamUGC).GetMethod(
                "DownloadItem",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(PublishedFileId_t), typeof(bool) },
                null);
            return workshopDownloadItemMethod;
        }

        private static void TipActiveRegisterFailed(ActiveRegisterPurpose purpose, NetHost requester, ulong workshopId)
        {
            if (purpose == ActiveRegisterPurpose.RequestedMapQueue)
            {
                TipMapChange(requester, "地图已加入主机换图列表，但读取地图信息失败：" + workshopId);
                return;
            }

            TipMapChange(requester, "主动登记队首地图失败：" + workshopId);
        }

        private static void TipRequestedMapQueued(NetHost requester, string title, ulong workshopId, bool alreadyQueued, bool subscribedNow, bool moveToFront, bool downloadReady)
        {
            string mapName = string.IsNullOrEmpty(title) ? workshopId.ToString() : title;
            string requesterName = requester != null ? requester.name : null;
            string result;
            if (moveToFront)
            {
                result = alreadyQueued ? "已移到主机换图列表最前面" : "已加入主机换图列表最前面";
            }
            else
            {
                result = alreadyQueued ? "已在主机换图列表中" : "已添加到主机换图列表末尾";
            }
            if (subscribedNow)
            {
                result += "，主机已开始订阅";
            }
            if (moveToFront)
            {
                result += downloadReady ? "，正在自动换图" : "，下载完成后会自动换图";
            }

            if (requester != null)
            {
                string prefix = string.IsNullOrEmpty(requesterName) ? "客机" : "玩家 " + requesterName;
                string action = moveToFront ? " 请求的地图" : " 添加的地图";
                Chat.TiShi(prefix + action + result + "：" + mapName);
            }
            else
            {
                Chat.TiShi(result + "：" + mapName);
            }
        }

        private static void ReleaseActiveRegisterQueryHandle()
        {
            if (activeRegisterQueryHandle == default(UGCQueryHandle_t))
            {
                return;
            }

            try
            {
                SteamUGC.ReleaseQueryUGCRequest(activeRegisterQueryHandle);
            }
            catch
            {
            }
            activeRegisterQueryHandle = default(UGCQueryHandle_t);
        }

        private static void TipMapChange(NetHost target, string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            if (target != null)
            {
                Chat.TiShi(target, message);
            }
            else if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, message);
            }
            else
            {
                Debug.Log("[UI_HuanTu] " + message);
            }
        }

        public static bool TryRequestOrStartRandomSubscribedMap(NetHost requester)
        {
            if (subscribedLevels.Count == 0)
            {
                RefreshSubscriptions();
            }

            List<WorkshopLevelMetadata> candidates = new List<WorkshopLevelMetadata>();
            for (int i = 0; i < subscribedLevels.Count; i++)
            {
                WorkshopLevelMetadata level = subscribedLevels[i];
                if (level == null)
                {
                    continue;
                }

                ulong sizeBytes = CacheLevelSize(level);
                if (sizeBytes == 0)
                {
                    continue;
                }

                if (sizeBytes <= GetMapSizeLimitBytes() && !IsCurrentLevel(level))
                {
                    candidates.Add(level);
                }
            }

            if (candidates.Count == 0)
            {
                if (requester != null)
                {
                    Chat.TiShi(requester, $"房主没找到已订阅且不超过 {MapSizeLimitMb}MB 的地图");
                }
                return false;
            }

            WorkshopLevelMetadata randomLevel = candidates[MapRandom.Next(candidates.Count)];
            return ChangeToLevel(randomLevel, requester, requester != null);
        }

        private static bool ChangeToLevel(WorkshopLevelMetadata level, NetHost requester, bool requestedByClient)
        {
            if (level == null)
            {
                return false;
            }

            if (IsCurrentLevel(level))
            {
                if (requester != null)
                {
                    Chat.TiShi(requester, "当前地图已经是这张了");
                }
                else
                {
                    Chat.TiShi(NetGame.instance.local, "当前地图已加载");
                }
                return false;
            }

            if (WorkshopAudioRiskScanner.ShouldBlockLevel(level, out string audioRiskMessage))
            {
                Chat.TiShi(NetGame.instance.local, audioRiskMessage, TiShiMsgId.XiTongTiShi);
                if (requester != null && requester != NetGame.instance.local)
                {
                    Chat.TiShi(requester, audioRiskMessage);
                }
                return false;
            }

            if (NetGame.isLocal)
            {
                if (!TryEnterMapChangeCooldown(requester))
                {
                    return false;
                }
                if (requestedByClient)
                {
                    Chat.TiShi($"玩家 {requester.name} 请求切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
                }
                else
                {
                    Chat.TiShi($"准备切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
                }
                WarnIfMapLarge(level, requester);
                RemoveFromSelectedList(level.workshopId);
                nextlevel = level;
                queuedMapStartTime = -1f;
                queuedLobbyWaitNoticeShown = false;
                huantu = true;
                Chat.TiShi($"换图将先回大厅，再等待 {MapChangeCooldownSeconds:0} 秒释放旧地图资源，然后加载：{level.title}");
                YxMod.ChuangJianFangJian();
                return true;
            }

            if (!NetGame.isServer)
            {
                Chat.TiShi(NetGame.instance.local, "当前状态不能换图");
                return false;
            }

            if (App.state == AppSate.ServerLobby)
            {
                if (!TryEnterMapChangeCooldown(requester))
                {
                    return false;
                }
                if (requestedByClient)
                {
                    Chat.TiShi($"玩家 {requester.name} 请求切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
                }
                else
                {
                    Chat.TiShi($"准备切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
                }
                WarnIfMapLarge(level, requester);
                if (requester != null && requester != NetGame.instance.local)
                {
                    WarnIfMapLarge(level, NetGame.instance.local);
                }
                RemoveFromSelectedList(level.workshopId);
                nextlevel = level;
                queuedMapStartTime = -1f;
                queuedLobbyWaitNoticeShown = false;
                huantu = true;
                Chat.TiShi($"已在大厅，等待 {MapChangeCooldownSeconds:0} 秒释放旧地图资源后，再加载：{level.title}");
                return true;
            }
            if (App.state == AppSate.ServerPlayLevel)
            {
                if (!TryEnterMapChangeCooldown(requester))
                {
                    return false;
                }
                if (requestedByClient)
                {
                    Chat.TiShi($"玩家 {requester.name} 请求切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
                }
                else
                {
                    Chat.TiShi($"准备切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
                }
                WarnIfMapLarge(level, requester);
                if (requester != null && requester != NetGame.instance.local)
                {
                    WarnIfMapLarge(level, NetGame.instance.local);
                }
                RemoveFromSelectedList(level.workshopId);
                nextlevel = level;
                queuedMapStartTime = -1f;
                queuedLobbyWaitNoticeShown = false;
                huantu = true;
                Chat.TiShi($"换图将先回大厅，再等待 {MapChangeCooldownSeconds:0} 秒释放旧地图资源，然后加载：{level.title}");
                TuiDaoDaTing();
                return true;
            }

            Chat.TiShi(NetGame.instance.local, "当前状态不能换图");
            return false;
        }

        private static bool IsCurrentLevel(WorkshopLevelMetadata level)
        {
            if (level == null || NetGame.instance == null)
            {
                return false;
            }

            return App.state == AppSate.ServerPlayLevel && level.workshopId == NetGame.instance.currentLevel;
        }

        private static bool TryEnterMapChangeCooldown(NetHost requester)
        {
            if (huantu && nextlevel != null)
            {
                string tip = $"已有排队中的换图：{nextlevel.title}。当前会先回大厅并等待 {MapChangeCooldownSeconds:0} 秒，再加载下一张图。";
                if (requester != null)
                {
                    Chat.TiShi(requester, tip);
                }
                else if (NetGame.instance != null && NetGame.instance.local != null)
                {
                    Chat.TiShi(NetGame.instance.local, tip);
                }
                return false;
            }

            return true;
        }

        public static void OnCheckpointTriggeredForAutoMapChange(Checkpoint checkpoint, Human activator)
        {
            EnsureToggleSettingsLoaded();
            if (!AutoChangeAtMapEnd)
            {
                return;
            }
            if (!(NetGame.isServer || NetGame.isLocal))
            {
                return;
            }
            if (checkpoint == null || Game.currentLevel == null || Game.currentLevel.checkpoints == null)
            {
                return;
            }

            int checkpointCount = Game.currentLevel.checkpoints.Length;
            // 单关地图也允许在触发最后一个检查点后自动换图。
            // if (checkpointCount <= 1)
            // {
            //     return;
            // }
            if (checkpoint.number < checkpointCount - 1)
            {
                return;
            }

            string currentLevelKey = $"{NetGame.instance?.currentLevel}:{Game.currentLevel.name}";
            if (pendingAutoChangeAtMapEnd && pendingAutoChangeLevelKey == currentLevelKey && pendingAutoChangeCheckpoint == checkpoint.number)
            {
                return;
            }

            if (lastAutoChangeLevelKey == currentLevelKey && lastAutoChangeCheckpoint == checkpoint.number && Time.unscaledTime - lastAutoChangeTriggerTime < 5f)
            {
                return;
            }
            lastAutoChangeLevelKey = currentLevelKey;
            lastAutoChangeCheckpoint = checkpoint.number;
            lastAutoChangeTriggerTime = Time.unscaledTime;

            pendingAutoChangeAtMapEnd = true;
            pendingAutoChangeTime = Time.unscaledTime + AutoChangeAfterLastCheckpointDelaySeconds;
            pendingAutoChangeLevelKey = currentLevelKey;
            pendingAutoChangeCheckpoint = checkpoint.number;

            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, $"已保存最后一关，{AutoChangeAfterLastCheckpointDelaySeconds:0} 秒后自动换图");
            }
        }

        private static void ProcessPendingAutoChangeAtMapEnd()
        {
            if (!pendingAutoChangeAtMapEnd)
            {
                return;
            }

            EnsureToggleSettingsLoaded();
            if (!AutoChangeAtMapEnd)
            {
                pendingAutoChangeAtMapEnd = false;
                return;
            }
            if (!(NetGame.isServer || NetGame.isLocal))
            {
                pendingAutoChangeAtMapEnd = false;
                return;
            }
            if (Time.unscaledTime < pendingAutoChangeTime)
            {
                return;
            }

            string currentLevelKey = $"{NetGame.instance?.currentLevel}:{Game.currentLevel?.name}";
            if (pendingAutoChangeLevelKey != currentLevelKey)
            {
                pendingAutoChangeAtMapEnd = false;
                return;
            }

            pendingAutoChangeAtMapEnd = false;
            if (!TryAutoChangeAtMapEnd())
            {
                Chat.TiShi(NetGame.instance.local, $"已到最后一关，但自动换图失败：右侧换图列表为空，且没有找到已订阅且不超过 {MapSizeLimitMb}MB 的可用地图");
            }
        }

        private static bool TryAutoChangeAtMapEnd()
        {
            EnsureSelectedLevelsLoaded();
            bool selectedListEmpty = selectedLevelIds.Count == 0;

            if (!selectedListEmpty && TryRequestOrStartSequentialMap(null))
            {
                return true;
            }

            if (selectedListEmpty && NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, "右侧换图列表为空，自动随机兜底换图");
            }

            return TryRequestOrStartRandomSubscribedMap(null);
        }

        private static void WarnIfMapLarge(WorkshopLevelMetadata level, NetHost target)
        {
            ulong sizeBytes = CacheLevelSize(level);
            if (!IsLargeMap(sizeBytes))
            {
                return;
            }

            string tip = $"注意：{level.title} 约 {FormatMapSize(sizeBytes)}。32位游戏建议地图尽量不要超过 {MapSizeLimitMb}MB，地图太大时更容易爆内存崩溃。";
            if (target != null)
            {
                Chat.TiShi(target, tip);
            }
            else
            {
                Chat.TiShi(NetGame.instance.local, tip);
            }
        }

        private static ulong CacheLevelSize(WorkshopLevelMetadata level)
        {
            if (level == null)
            {
                return 0;
            }

            if (installedSizeCache.TryGetValue(level.workshopId, out ulong cached))
            {
                return cached;
            }

            ulong sizeBytes = 0;
            if (TryGetWorkshopInstallSize(level.workshopId, out ulong installSize))
            {
                sizeBytes = installSize;
            }
            installedSizeCache[level.workshopId] = sizeBytes;
            return sizeBytes;
        }

        private static bool TryGetWorkshopInstallSize(ulong workshopId, out ulong sizeBytes)
        {
            sizeBytes = 0;
            string folderPath = null;

            try
            {
                MethodInfo[] methods = typeof(SteamUGC).GetMethods(BindingFlags.Public | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    MethodInfo method = methods[i];
                    if (method.Name != "GetItemInstallInfo")
                    {
                        continue;
                    }

                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length < 3)
                    {
                        continue;
                    }

                    object[] args = new object[parameters.Length];
                    args[0] = new PublishedFileId_t(workshopId);
                    for (int p = 1; p < parameters.Length; p++)
                    {
                        args[p] = CreateDefaultArgument(parameters[p].ParameterType);
                    }

                    object result = method.Invoke(null, args);
                    if (!(result is bool) || !(bool)result)
                    {
                        continue;
                    }

                    for (int p = 1; p < args.Length; p++)
                    {
                        if (args[p] is ulong ulongValue && ulongValue > sizeBytes)
                        {
                            sizeBytes = ulongValue;
                        }
                        else if (args[p] is string stringValue && !string.IsNullOrEmpty(stringValue))
                        {
                            folderPath = stringValue;
                        }
                        else if (args[p] is StringBuilder builder)
                        {
                            string builderPath = builder.ToString();
                            if (!string.IsNullOrEmpty(builderPath))
                            {
                                folderPath = builderPath;
                            }
                        }
                    }

                    if (sizeBytes > 0)
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }

            if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
            {
                try
                {
                    sizeBytes = GetDirectorySize(new DirectoryInfo(folderPath));
                    return sizeBytes > 0;
                }
                catch
                {
                }
            }

            return false;
        }

        private static object CreateDefaultArgument(Type parameterType)
        {
            bool isByRef = parameterType.IsByRef;
            Type actualType = isByRef ? parameterType.GetElementType() : parameterType;

            if (!isByRef && actualType == typeof(StringBuilder))
            {
                return new StringBuilder(1024);
            }

            if (!isByRef && actualType == typeof(uint))
            {
                return (uint)1024;
            }

            if (actualType == typeof(ulong))
            {
                return 0UL;
            }
            if (actualType == typeof(uint))
            {
                return 0U;
            }
            if (actualType == typeof(int))
            {
                return 0;
            }
            if (actualType == typeof(string))
            {
                return string.Empty;
            }
            if (actualType == typeof(StringBuilder))
            {
                return new StringBuilder(1024);
            }
            if (actualType.IsValueType)
            {
                return Activator.CreateInstance(actualType);
            }
            return null;
        }

        private static ulong GetDirectorySize(DirectoryInfo directoryInfo)
        {
            ulong size = 0;
            FileInfo[] files = directoryInfo.GetFiles("*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                size += (ulong)files[i].Length;
            }
            return size;
        }

        private static bool IsLargeMap(ulong sizeBytes)
        {
            if (sizeBytes == 0)
            {
                return false;
            }
            return sizeBytes >= GetMapSizeLimitBytes();
        }

        private static ulong GetMapSizeLimitBytes()
        {
            return (ulong)MapSizeLimitMb * 1024UL * 1024UL;
        }

        private static string BuildLevelLabel(WorkshopLevelMetadata level, ulong sizeBytes)
        {
            string safeTitle = EscapeRichText(level.title);
            string sizeColor = IsLargeMap(sizeBytes) ? LargeSizeColor : NormalSizeColor;
            return $"<size=16><b>{safeTitle}</b></size>\n<size=14><color={sizeColor}>{FormatMapSize(sizeBytes)}</color></size>";
        }

        private static string FormatMapSize(ulong sizeBytes)
        {
            if (sizeBytes == 0)
            {
                return "大小未知";
            }

            float sizeMb = sizeBytes / (1024f * 1024f);
            return $"{sizeMb:0.#} MB";
        }

        private static string EscapeRichText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        private static void TuiDaoDaTing()
        {
            App.instance.PauseLeave();
            NetGame.instance.transport.SetLobbyStatus(status: false);
        }

        public void StartGameClick(ulong level, WorkshopItemSource levelType)
        {
            Options.multiplayerLobbyLevelStore = level;
            StartGameServer(level, levelType);
            NetGame.instance.transport.SetLobbyStatus(status: true);
        }

        public static void StartGameServer(ulong level, WorkshopItemSource levelType)
        {
            if (WorkshopAudioRiskScanner.ShouldBlockLevel(level, levelType, out string audioRiskMessage))
            {
                Chat.TiShi(NetGame.instance.local, audioRiskMessage, TiShiMsgId.XiTongTiShi);
                return;
            }

            App.instance.startedCheckpoint = 0;
            lock (App.stateLock)
            {
                if (App.state == AppSate.ServerLobby)
                {
                    Patcher_App.instance.ExitLobby(startingGame: true);
                }

                NetGame.instance.ServerLoadLevel(level, levelType, start: true, 0u);
                Patcher_App.instance.LaunchGame(level, levelType, 0, 0, delegate
                {
                    App.instance.LevelLoadedServer(level, levelType, Game.currentLevel.netHash);
                });
            }
        }
    }
}
