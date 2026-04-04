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
        private const int DefaultMapSizeLimitMb = 500;
        private const string MapSizeLimitPrefsKey = "YxMod_HuanTu_MapSizeLimitMb";
        private const string SelectedLevelsPrefsKey = "YxMod_HuanTu_SelectedLevels";
        private const string LargeSizeColor = "#FF6B6B";
        private const string NormalSizeColor = "#98FF98";
        private const string MissingMapColor = "#B0B0B0";

        private static float kuan = 260f;
        private static float gao = 400f;
        public static Rect windowRect = new Rect(0, Screen.height - gao, kuan, gao);
        private static Vector2 subscribedScrollPosition;
        private static Vector2 selectedScrollPosition;
        public static List<WorkshopLevelMetadata> subscribedLevels = new List<WorkshopLevelMetadata>();
        private static readonly List<ulong> selectedLevelIds = new List<ulong>();
        private static readonly Dictionary<ulong, ulong> installedSizeCache = new Dictionary<ulong, ulong>();
        private static WorkshopLevelMetadata nextlevel;
        public static Texture2D texture2D;

        private static bool huantu = false;
        private static bool selectedLevelsLoaded;
        private static bool mapSizeLimitLoaded;
        private static int mapSizeLimitMb = DefaultMapSizeLimitMb;
        private static float nextAutoRefreshTime;
        private static GUIStyle mapRowLabelStyle;
        private static System.Random mapRandom;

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

        private static void EnsureMapSizeLimitLoaded()
        {
            if (mapSizeLimitLoaded)
            {
                return;
            }

            mapSizeLimitLoaded = true;
            mapSizeLimitMb = Mathf.Clamp(PlayerPrefs.GetInt(MapSizeLimitPrefsKey, DefaultMapSizeLimitMb), 128, 4096);
        }


        public static void Update()
        {
            EnsureSelectedLevelsLoaded();
            EnsureMapSizeLimitLoaded();

            if (subscribedLevels.Count == 0 && Time.unscaledTime >= nextAutoRefreshTime)
            {
                if (App.state == AppSate.Startup || App.state == AppSate.Menu || App.state == AppSate.ServerLobby || App.state == AppSate.ServerPlayLevel)
                {
                    nextAutoRefreshTime = Time.unscaledTime + 3f;
                    RefreshSubscriptions();
                }
            }

            if (huantu && App.state == AppSate.ServerLobby && nextlevel != null)
            {
                StartGameServer(nextlevel.workshopId, nextlevel.levelType);
                huantu = false;
                nextlevel = null;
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
                Options.multiplayerLobbyLevelStore = 0;
                WorkshopRepository.instance.ReloadSubscriptions();
                List<WorkshopLevelMetadata> levels = WorkshopRepository.instance.levelRepo.BySource(WorkshopItemSource.Subscription);
                subscribedLevels = levels ?? new List<WorkshopLevelMetadata>();

                for (int i = 0; i < subscribedLevels.Count; i++)
                {
                    CacheLevelSize(subscribedLevels[i]);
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
            if (level == null)
            {
                return;
            }

            EnsureSelectedLevelsLoaded();
            if (selectedLevelIds.Contains(level.workshopId))
            {
                Chat.TiShi(NetGame.instance.local, "这张地图已经在换图列表里了");
                return;
            }

            selectedLevelIds.Add(level.workshopId);
            CacheLevelSize(level);
            SaveSelectedLevels();
            Chat.TiShi(NetGame.instance.local, $"已添加到换图列表：{level.title}");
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

        private static void DrawWindow()
        {
            EnsureSelectedLevelsLoaded();

            GUILayout.BeginVertical();
            GUILayout.Label($"<b>提示：</b>32位游戏建议地图尽量不要超过 <color={LargeSizeColor}>{MapSizeLimitMb}MB</color>。地图过大、玩家过多或高分辨率皮肤过多时都更容易爆内存。", UI.SetLabelStyle_JuZhong());
            GUILayout.Space(6f);

            GUILayout.BeginHorizontal();

            DrawSubscribedColumn();
            GUILayout.Space(8f);
            DrawSelectedColumn();

            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private static void DrawSubscribedColumn()
        {
            float columnWidth = (UI_Main.huantuUI_kuan - 18f) * 0.5f;
            GUILayout.BeginVertical(GUILayout.Width(columnWidth));
            GUILayout.Label(ColorfulSpeek.colorshows($"订阅地图：{subscribedLevels.Count}个"), UI.SetLabelStyle_JuZhong());

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu("刷新订阅", false, () =>
            {
                RefreshSubscriptions();
                Chat.TiShi(NetGame.instance.local, $"已刷新订阅地图，共 {subscribedLevels.Count} 张");
            }, "重新读取当前已订阅的 Workshop 地图列表");
            GUILayout.EndHorizontal();

            subscribedScrollPosition = GUILayout.BeginScrollView(subscribedScrollPosition, GUILayout.Height(UI_Main.huantuUI_gao - 130));
            if (subscribedLevels.Count == 0)
            {
                GUILayout.Label("当前没有读到订阅地图，点上面的刷新试试。", UI.SetLabelStyle_JuZhong());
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
            GUILayout.Label(ColorfulSpeek.colorshows($"换图列表：{selectedLevelIds.Count}个"), UI.SetLabelStyle_JuZhong());

            GUILayout.BeginHorizontal();
            string sequentialText = NetGame.isClient ? "顺序请求" : "顺序换图";
            string randomText = NetGame.isClient ? "随机请求" : "随机换图";
            UI.CreatAnNiu(sequentialText, false, TriggerSequentialSelectedLevel, "按主机右侧换图列表的顺序切到下一张图，成功后会自动从列表移除");
            UI.CreatAnNiu(randomText, false, TriggerRandomSubscribedLevel, $"从主机已订阅的地图里随机选择一张不超过 {MapSizeLimitMb}MB 的地图");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            UI.CreatAnNiu("清空列表", false, ClearSelectedList, "清空右侧自定义换图列表");
            GUILayout.EndHorizontal();

            selectedScrollPosition = GUILayout.BeginScrollView(selectedScrollPosition, GUILayout.Height(UI_Main.huantuUI_gao - 130));
            if (selectedLevelIds.Count == 0)
            {
                GUILayout.Label("左边点“添加”后，这里会变成你的常用换图列表。", UI.SetLabelStyle_JuZhong());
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
            bool alreadyAdded = selectedLevelIds.Contains(level.workshopId);

            GUILayout.BeginVertical(GUI.skin.box);
            Rect hoverRect = GUILayoutUtility.GetRect(new GUIContent(BuildLevelLabel(level, sizeBytes)), MapRowLabelStyle, GUILayout.ExpandWidth(true));
            GUI.Label(hoverRect, BuildLevelLabel(level, sizeBytes), MapRowLabelStyle);
            if (hoverRect.Contains(Event.current.mousePosition))
            {
                texture2D = level.thumbnailTexture;
            }

            GUILayout.BeginHorizontal();
            GUI.enabled = !alreadyAdded;
            if (GUILayout.Button(alreadyAdded ? "已添加" : "添加", UI.styleButton(), GUILayout.Width(80)))
            {
                AddToSelectedList(level);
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

            GUILayout.BeginVertical(GUI.skin.box);
            string label = isMissing
                ? $"<color={MissingMapColor}>#{index + 1} 已取消订阅 / 未读到此地图\nID: {workshopId}</color>"
                : $"<b>#{index + 1}</b> {BuildLevelLabel(level, sizeBytes)}";
            Rect hoverRect = GUILayoutUtility.GetRect(new GUIContent(label), MapRowLabelStyle, GUILayout.ExpandWidth(true));
            GUI.Label(hoverRect, label, MapRowLabelStyle);
            if (!isMissing && hoverRect.Contains(Event.current.mousePosition))
            {
                texture2D = level.thumbnailTexture;
            }

            GUILayout.BeginHorizontal();
            if (!isMissing)
            {
                string actionName = NetGame.isClient ? "请求换图" : "换图";
                if (GUILayout.Button(actionName, UI.styleButton(), GUILayout.Width(90)))
                {
                    TriggerLevelAction(level);
                }
            }
            if (GUILayout.Button("移除", UI.styleButton(), GUILayout.Width(70)))
            {
                RemoveFromSelectedList(workshopId);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.Space(4f);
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

        public static bool TryRequestOrStartMapById(ulong workshopId, NetHost requester)
        {
            WorkshopLevelMetadata level = FindSubscribedLevelById(workshopId);
            if (level == null)
            {
                RefreshSubscriptions();
                level = FindSubscribedLevelById(workshopId);
            }

            if (level == null)
            {
                if (requester != null)
                {
                    Chat.TiShi(requester, $"房主没找到 ID={workshopId} 对应的已订阅地图，先让房主在换图页点一次刷新");
                }
                return false;
            }

            ChangeToLevel(level, requester, requester != null);
            return true;
        }

        public static bool TryRequestOrStartSequentialMap(NetHost requester)
        {
            EnsureSelectedLevelsLoaded();

            for (int i = 0; i < selectedLevelIds.Count; i++)
            {
                WorkshopLevelMetadata level = FindSubscribedLevelById(selectedLevelIds[i]);
                if (level != null)
                {
                    ChangeToLevel(level, requester, requester != null);
                    return true;
                }
            }

            RefreshSubscriptions();
            for (int i = 0; i < selectedLevelIds.Count; i++)
            {
                WorkshopLevelMetadata level = FindSubscribedLevelById(selectedLevelIds[i]);
                if (level != null)
                {
                    ChangeToLevel(level, requester, requester != null);
                    return true;
                }
            }

            if (requester != null)
            {
                Chat.TiShi(requester, "房主的换图列表里没有可用地图，先让房主检查右侧列表并刷新订阅");
            }
            return false;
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

                if (sizeBytes <= GetMapSizeLimitBytes())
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
            ChangeToLevel(randomLevel, requester, requester != null);
            return true;
        }

        private static void ChangeToLevel(WorkshopLevelMetadata level, NetHost requester, bool requestedByClient)
        {
            if (level == null)
            {
                return;
            }

            if (requestedByClient)
            {
                Chat.TiShi($"玩家 {requester.name} 请求切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
            }
            else if (NetGame.isServer || NetGame.isLocal)
            {
                Chat.TiShi($"准备切换地图：{level.title} ({FormatMapSize(CacheLevelSize(level))})");
            }

            WarnIfMapLarge(level, requester);
            if (requester != null && (!NetGame.isLocal && requester != NetGame.instance.local))
            {
                WarnIfMapLarge(level, NetGame.instance.local);
            }

            if (NetGame.isLocal)
            {
                RemoveFromSelectedList(level.workshopId);
                nextlevel = level;
                YxMod.ChuangJianFangJian();
                huantu = true;
                return;
            }

            if (!NetGame.isServer)
            {
                return;
            }

            if (App.state == AppSate.ServerLobby)
            {
                RemoveFromSelectedList(level.workshopId);
                StartGameServer(level.workshopId, level.levelType);
            }
            else if (App.state == AppSate.ServerPlayLevel)
            {
                if (level.workshopId == NetGame.instance.currentLevel)
                {
                    if (requester != null)
                    {
                        Chat.TiShi(requester, "当前地图已经是这张了");
                    }
                    else
                    {
                        Chat.TiShi(NetGame.instance.local, "当前地图已加载");
                    }
                    return;
                }

                RemoveFromSelectedList(level.workshopId);
                nextlevel = level;
                huantu = true;
                TuiDaoDaTing();
            }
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
            Options.multiplayerLobbyLevelStore = 0;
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
