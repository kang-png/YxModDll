using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace YxModDll.Mod
{
    internal class UI_WorkShop
    {
        private static bool isInit;

        private static GUIStyle labelSmallLeft;
        private static GUIStyle darkBoxStyle;
        private static GUIStyle labelNameStyle;
        private static GUIStyle detailLabelStyle;
        private static GUIStyle detailValueStyle;
        private static GUIStyle previewPlaceholderStyle;
        private static Texture2D darkBoxBackgroundTexture;

        private const float ItemPreviewWidth = 160f;
        private const float ItemPreviewHeight = 90f;
        private const float PreviewPanelWidth = 360f;
        private const float FocusedPreviewWidth = 320f;
        private const float FocusedPreviewHeight = 180f;
        private const int MaxCachedPreviews = 128;
        private const int MaxPreviewDownloads = 4;

        private static int currentTab = 0;

        private static bool showDetail = false;
        private static SteamUGCDetails_t currentDetail;
        private static Texture2D currentDetailThumbnail;

        private static List<PublishedFileId_t> subscribedIds = new List<PublishedFileId_t>();
        private static List<SteamUGCDetails_t> subscribedItems = new List<SteamUGCDetails_t>();
        private static int subscribedTotalCount = 0;
        private static int subscribedCurrentPage = 1;
        private static int subscribedPageSize = 10;
        private static bool isLoadingSubscribed = false;
        private static bool isRefreshingSubscribedPage = false;
        private static bool subscribedTabLoaded = false;

        private static string searchText = "";
        private static int selectedSortIndex = 0;
        private static int trendDays = 7;
        private static readonly string[] sortOptions = {
            "按投票排序", "按发布日期", "按趋势排序", "好友收藏的", "好友创建的",
            "按举报量", "关注的用户创建", "未评分的", "按总投票升序", "按点赞数",
            "按文本相关性", "按总订阅数", "按游玩趋势", "按总游玩时间", "按平均游玩趋势",
            "按历史平均游玩", "按游玩会话趋势", "按历史会话数"
        };
        private static readonly EUGCQuery[] sortTypes = {
            EUGCQuery.k_EUGCQuery_RankedByVote,
            EUGCQuery.k_EUGCQuery_RankedByPublicationDate,
            EUGCQuery.k_EUGCQuery_RankedByTrend,
            EUGCQuery.k_EUGCQuery_FavoritedByFriendsRankedByPublicationDate,
            EUGCQuery.k_EUGCQuery_CreatedByFriendsRankedByPublicationDate,
            EUGCQuery.k_EUGCQuery_RankedByNumTimesReported,
            EUGCQuery.k_EUGCQuery_CreatedByFollowedUsersRankedByPublicationDate,
            EUGCQuery.k_EUGCQuery_NotYetRated,
            EUGCQuery.k_EUGCQuery_RankedByTotalVotesAsc,
            EUGCQuery.k_EUGCQuery_RankedByVotesUp,
            EUGCQuery.k_EUGCQuery_RankedByTextSearch,
            EUGCQuery.k_EUGCQuery_RankedByTotalUniqueSubscriptions,
            EUGCQuery.k_EUGCQuery_RankedByPlaytimeTrend,
            EUGCQuery.k_EUGCQuery_RankedByTotalPlaytime,
            EUGCQuery.k_EUGCQuery_RankedByAveragePlaytimeTrend,
            EUGCQuery.k_EUGCQuery_RankedByLifetimeAveragePlaytime,
            EUGCQuery.k_EUGCQuery_RankedByPlaytimeSessionsTrend,
            EUGCQuery.k_EUGCQuery_RankedByLifetimePlaytimeSessions,
        };
        private static List<SteamUGCDetails_t> browseResults = new List<SteamUGCDetails_t>();
        private static int browseTotalCount = 0;
        private static int browseCurrentPage = 1;
        private static int browsePageSize = 10;
        private static bool isLoadingBrowse = false;
        private static bool isSearching = false;
        private static bool browseTabLoaded = false;

        private static CallResult<SteamUGCQueryCompleted_t> subscribedQueryCallResult;
        private static CallResult<SteamUGCQueryCompleted_t> browseQueryCallResult;
        private static CallResult<SteamUGCQueryCompleted_t> detailQueryCallResult;
        private static CallResult<RemoteStorageSubscribePublishedFileResult_t> subscribeCallResult;
        private static CallResult<RemoteStorageUnsubscribePublishedFileResult_t> unsubscribeCallResult;

        private static Dictionary<PublishedFileId_t, string> previewUrlCache = new Dictionary<PublishedFileId_t, string>();
        private static readonly Dictionary<PublishedFileId_t, Texture2D> previewTextureCache = new Dictionary<PublishedFileId_t, Texture2D>();
        private static readonly HashSet<PublishedFileId_t> previewDownloadsInFlight = new HashSet<PublishedFileId_t>();
        private static readonly HashSet<PublishedFileId_t> localPreviewsChecked = new HashSet<PublishedFileId_t>();
        private static readonly LinkedList<PublishedFileId_t> previewLru = new LinkedList<PublishedFileId_t>();
        private static readonly Dictionary<PublishedFileId_t, float> previewRetryAt = new Dictionary<PublishedFileId_t, float>();
        private static readonly HashSet<PublishedFileId_t> pendingPreviewIds = new HashSet<PublishedFileId_t>();
        private static CallResult<SteamUGCQueryCompleted_t> previewQueryCallResult;
        private static UGCQueryHandle_t previewQueryHandle = UGCQueryHandle_t.Invalid;
        private static bool previewQueryRunning;
        private static bool previewQueryWaiting;
        private static ulong selectedPreviewFileId;
        private static bool wasVisibleLastFrame;

        private static Vector2 subscribedScrollPos;
        private static Vector2 browseScrollPos;
        private static Vector2 detailScrollPos;

        private static CoroutineRunner coroutineRunner;

        private static string AppendImageParams(string url)
        {
            if (string.IsNullOrEmpty(url))
                return url;

            string paramString = "?ima=fit&impolicy=Letterbox&imcolor=%23000000&imw=512&imh=288&letterbox=true";
            if (url.Contains("?"))
                return url + "&" + paramString.Substring(1);
            else
                return url + paramString;
        }

        private static void Initialize()
        {
            subscribedQueryCallResult = CallResult<SteamUGCQueryCompleted_t>.Create(OnSubscribedQueryCompleted);
            browseQueryCallResult = CallResult<SteamUGCQueryCompleted_t>.Create(OnBrowseQueryCompleted);
            detailQueryCallResult = CallResult<SteamUGCQueryCompleted_t>.Create(OnDetailQueryCompleted);
            subscribeCallResult = CallResult<RemoteStorageSubscribePublishedFileResult_t>.Create(OnSubscribeCompleted);
            unsubscribeCallResult = CallResult<RemoteStorageUnsubscribePublishedFileResult_t>.Create(OnUnsubscribeCompleted);

            if (coroutineRunner == null)
            {
                GameObject go = new GameObject("CoroutineRunner");
                go.hideFlags = HideFlags.HideAndDontSave;
                coroutineRunner = go.AddComponent<CoroutineRunner>();
            }

            labelSmallLeft = new GUIStyle(GUI.skin.label);
            labelSmallLeft.fontSize = 15;
            labelSmallLeft.alignment = TextAnchor.UpperLeft;
            labelSmallLeft.normal.textColor = GUI.skin.label.normal.textColor;

            darkBoxStyle = new GUIStyle(GUI.skin.box);
            darkBoxBackgroundTexture = RoundedUI.Texture(31, 31, 31, 179);
            darkBoxStyle.normal.background = darkBoxBackgroundTexture;

            labelNameStyle = new GUIStyle(UI.SetLabelStyle_JuZhong());
            labelNameStyle.fontSize = 18;
            labelNameStyle.fontStyle = FontStyle.Bold;

            detailLabelStyle = new GUIStyle(GUI.skin.label);
            detailLabelStyle.fontSize = 15;
            detailLabelStyle.alignment = TextAnchor.UpperLeft;
            detailLabelStyle.normal.textColor = GUI.skin.label.normal.textColor;

            detailValueStyle = new GUIStyle(GUI.skin.label);
            detailValueStyle.fontSize = 15;
            detailValueStyle.wordWrap = true;
            detailValueStyle.alignment = TextAnchor.UpperLeft;
            detailValueStyle.padding = new RectOffset(5, 5, 2, 2);

            previewPlaceholderStyle = new GUIStyle(GUI.skin.box);
            previewPlaceholderStyle.alignment = TextAnchor.MiddleCenter;
            previewPlaceholderStyle.wordWrap = true;
        }

        private static bool EnsureInitialized()
        {
            if (isInit)
            {
                return true;
            }

            if (!SteamAPI.IsSteamRunning())
            {
                Debug.LogWarning("Steam 未运行，创意工坊功能不可用");
                return false;
            }

            Initialize();
            isInit = true;
            return true;
        }

        public static void UpdateVisibility(bool visible)
        {
            if (visible)
            {
                wasVisibleLastFrame = true;
                return;
            }

            if (wasVisibleLastFrame)
            {
                ReleaseRuntimeResources(false);
            }

            wasVisibleLastFrame = false;
        }

        public static void ReleaseRuntimeResources(bool releasePreviewCache = true)
        {
            if (coroutineRunner != null)
            {
                coroutineRunner.StopAllCoroutines();
            }
            if (previewQueryCallResult != null)
            {
                previewQueryCallResult.Cancel();
                previewQueryCallResult = null;
            }
            if (previewQueryHandle != UGCQueryHandle_t.Invalid)
            {
                SteamUGC.ReleaseQueryUGCRequest(previewQueryHandle);
                previewQueryHandle = UGCQueryHandle_t.Invalid;
            }
            pendingPreviewIds.Clear();
            previewRetryAt.Clear();
            previewQueryRunning = false;
            previewQueryWaiting = false;
            if (subscribedQueryCallResult != null)
            {
                subscribedQueryCallResult.Cancel();
                subscribedQueryCallResult = null;
            }

            if (browseQueryCallResult != null)
            {
                browseQueryCallResult.Cancel();
                browseQueryCallResult = null;
            }

            if (detailQueryCallResult != null)
            {
                detailQueryCallResult.Cancel();
                detailQueryCallResult = null;
            }

            if (subscribeCallResult != null)
            {
                subscribeCallResult.Cancel();
                subscribeCallResult = null;
            }

            if (unsubscribeCallResult != null)
            {
                unsubscribeCallResult.Cancel();
                unsubscribeCallResult = null;
            }

            // Closing the menu cancels work, but keeps downloaded previews for the next opening.
            // The existing LRU limit still bounds texture memory; plugin shutdown releases it all.
            if (releasePreviewCache)
            {
                foreach (Texture2D texture in previewTextureCache.Values)
                {
                    if (texture != null)
                    {
                        UnityEngine.Object.Destroy(texture);
                    }
                }

                previewTextureCache.Clear();
                previewUrlCache.Clear();
                previewLru.Clear();
            }

            previewDownloadsInFlight.Clear();
            localPreviewsChecked.Clear();
            subscribedIds.Clear();
            subscribedItems.Clear();
            browseResults.Clear();

            currentDetail = default(SteamUGCDetails_t);
            currentDetailThumbnail = null;
            selectedPreviewFileId = 0UL;
            subscribedTotalCount = 0;
            browseTotalCount = 0;
            subscribedTabLoaded = false;
            browseTabLoaded = false;
            isLoadingSubscribed = false;
            isRefreshingSubscribedPage = false;
            isLoadingBrowse = false;
            isSearching = false;
            showDetail = false;
            subscribedScrollPos = Vector2.zero;
            browseScrollPos = Vector2.zero;
            detailScrollPos = Vector2.zero;

            if (coroutineRunner != null)
            {
                UnityEngine.Object.Destroy(coroutineRunner.gameObject);
                coroutineRunner = null;
            }

            if (darkBoxBackgroundTexture != null)
            {
                darkBoxBackgroundTexture = null;
            }

            labelSmallLeft = null;
            darkBoxStyle = null;
            labelNameStyle = null;
            detailValueStyle = null;
            previewPlaceholderStyle = null;
            isInit = false;
        }

        private static void EnsureActiveTabLoaded()
        {
            if (currentTab == 0)
            {
                if (!subscribedTabLoaded && !isLoadingSubscribed && !isRefreshingSubscribedPage)
                {
                    subscribedTabLoaded = true;
                    LoadSubscribedIds();
                }
            }
            else
            {
                if (!browseTabLoaded && !isLoadingBrowse && !isSearching)
                {
                    browseTabLoaded = true;
                    PerformBrowseSearch();
                }
            }
        }

        private static void SwitchTab(int newTab)
        {
            if (currentTab == newTab)
            {
                return;
            }

            currentTab = newTab;
            showDetail = false;
            currentDetailThumbnail = null;
            detailScrollPos = Vector2.zero;
            EnsureActiveTabLoaded();
        }

        private static void SetSelectedPreviewItem(PublishedFileId_t fileId)
        {
            selectedPreviewFileId = fileId.m_PublishedFileId;
            TrimPreviewTextureCache(selectedPreviewFileId);
        }

        private static void EnsureSelectedPreviewItem(List<SteamUGCDetails_t> items)
        {
            if (items == null || items.Count == 0)
            {
                selectedPreviewFileId = 0UL;
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].m_nPublishedFileId.m_PublishedFileId == selectedPreviewFileId)
                {
                    return;
                }
            }

            selectedPreviewFileId = items[0].m_nPublishedFileId.m_PublishedFileId;
        }

        private static bool TryGetSelectedPreviewItem(List<SteamUGCDetails_t> items, out SteamUGCDetails_t selectedItem)
        {
            selectedItem = default(SteamUGCDetails_t);
            if (items == null || items.Count == 0)
            {
                return false;
            }

            EnsureSelectedPreviewItem(items);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].m_nPublishedFileId.m_PublishedFileId == selectedPreviewFileId)
                {
                    selectedItem = items[i];
                    return true;
                }
            }

            selectedItem = items[0];
            selectedPreviewFileId = selectedItem.m_nPublishedFileId.m_PublishedFileId;
            return true;
        }

        private static bool ShouldKeepPreviewTexture(PublishedFileId_t fileId)
        {
            if (fileId.m_PublishedFileId == selectedPreviewFileId)
            {
                return true;
            }

            return showDetail && currentDetail.m_nPublishedFileId.m_PublishedFileId == fileId.m_PublishedFileId;
        }

        private static void TrimPreviewTextureCache(ulong keepFileId)
        {
            while (TryEvictPreview(keepFileId, out Texture2D texture))
            {
                if (texture != null)
                    UnityEngine.Object.Destroy(texture);
            }
        }

        private static bool TryEvictPreview(ulong keepFileId, out Texture2D texture)
        {
            texture = null;
            if (previewTextureCache.Count <= MaxCachedPreviews)
                return false;
            LinkedListNode<PublishedFileId_t> node = previewLru.Last;
            while (node != null)
            {
                LinkedListNode<PublishedFileId_t> previous = node.Previous;
                PublishedFileId_t fileId = node.Value;
                if (fileId.m_PublishedFileId != keepFileId && !ShouldKeepPreviewTexture(fileId))
                {
                    previewTextureCache.TryGetValue(fileId, out texture);
                    previewTextureCache.Remove(fileId);
                    localPreviewsChecked.Remove(fileId);
                    previewLru.Remove(node);
                    return true;
                }
                node = previous;
            }
            return false;
        }

        private static void TouchPreview(PublishedFileId_t fileId)
        {
            previewLru.Remove(fileId);
            previewLru.AddFirst(fileId);
        }

        public static void CreatUI()
        {
            if (!SteamAPI.IsSteamRunning())
            {
                GUILayout.Label(UI.TranslateButtonText("Steam 未运行，创意工坊功能不可用"));
                return;
            }

            if (!EnsureInitialized())
            {
                return;
            }

            if (!showDetail)
            {
                EnsureActiveTabLoaded();
            }

            if (!showDetail)
            {
                GUILayout.BeginHorizontal();
                GUI.color = (currentTab == 0) ? Color.green : Color.white;
                if (UI.Button("已订阅", GUILayout.Height(40), GUILayout.Width(200)))
                {
                    SwitchTab(0);
                }
                GUI.color = (currentTab == 1) ? Color.green : Color.white;
                if (UI.Button("浏览工坊", GUILayout.Height(40), GUILayout.Width(200)))
                {
                    SwitchTab(1);
                }
                GUI.color = Color.white;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.Space(10);
            }

            if (showDetail)
                DisplayDetailView();
            else
            {
                if (currentTab == 0)
                    DisplaySubscribedItems();
                else
                    DisplayBrowsePanel();
            }
        }

        private static void LoadSubscribedIds()
        {
            if (isLoadingSubscribed) return;
            isLoadingSubscribed = true;

            subscribedTotalCount = (int)SteamUGC.GetNumSubscribedItems();
            if (subscribedTotalCount == 0)
            {
                subscribedIds.Clear();
                subscribedItems.Clear();
                selectedPreviewFileId = 0UL;
                isLoadingSubscribed = false;
                return;
            }

            PublishedFileId_t[] allIds = new PublishedFileId_t[subscribedTotalCount];
            uint retrieved = SteamUGC.GetSubscribedItems(allIds, (uint)subscribedTotalCount);
            subscribedIds.Clear();
            for (int i = 0; i < retrieved; i++)
                subscribedIds.Add(allIds[i]);

            isLoadingSubscribed = false;
            RefreshCurrentSubscribedPage();
        }

        private static void RefreshCurrentSubscribedPage()
        {
            if (isRefreshingSubscribedPage) return;
            if (subscribedIds.Count == 0)
            {
                subscribedItems.Clear();
                return;
            }

            int startIndex = (subscribedCurrentPage - 1) * subscribedPageSize;
            if (startIndex >= subscribedIds.Count)
            {
                subscribedCurrentPage = Mathf.Max(1, Mathf.CeilToInt((float)subscribedIds.Count / subscribedPageSize));
                startIndex = (subscribedCurrentPage - 1) * subscribedPageSize;
            }

            int count = Math.Min(subscribedPageSize, subscribedIds.Count - startIndex);
            if (count <= 0) return;

            PublishedFileId_t[] pageIds = new PublishedFileId_t[count];
            for (int i = 0; i < count; i++)
                pageIds[i] = subscribedIds[startIndex + i];

            isRefreshingSubscribedPage = true;
            UGCQueryHandle_t queryHandle = SteamUGC.CreateQueryUGCDetailsRequest(pageIds, (uint)count);
            if (queryHandle == UGCQueryHandle_t.Invalid)
            {
                isRefreshingSubscribedPage = false;
                Debug.LogError("创建已订阅详情查询失败");
                return;
            }
            SteamAPICall_t apiCall = SteamUGC.SendQueryUGCRequest(queryHandle);
            subscribedQueryCallResult.Set(apiCall);
        }

        private static void OnSubscribedQueryCompleted(SteamUGCQueryCompleted_t result, bool bIOFailure)
        {
            isRefreshingSubscribedPage = false;
            if (bIOFailure || result.m_eResult != EResult.k_EResultOK)
            {
                Debug.LogError($"已订阅详情查询失败: {result.m_eResult}");
                return;
            }

            subscribedItems.Clear();
            for (uint i = 0; i < result.m_unNumResultsReturned; i++)
            {
                if (SteamUGC.GetQueryUGCResult(result.m_handle, i, out SteamUGCDetails_t details))
                {
                    subscribedItems.Add(details);
                    if (SteamUGC.GetQueryUGCPreviewURL(result.m_handle, i, out string url, 1024))
                        previewUrlCache[details.m_nPublishedFileId] = AppendImageParams(url);
                }
            }
            EnsureSelectedPreviewItem(subscribedItems);
            SteamUGC.ReleaseQueryUGCRequest(result.m_handle);
        }

        private static void DisplaySubscribedItems()
        {
            if (isLoadingSubscribed || isRefreshingSubscribedPage)
            {
                GUILayout.Label(UI.TranslateButtonText("加载中..."), UI.SetLabelStyle_JuZhong());
                return;
            }

            if (subscribedIds.Count == 0)
            {
                GUILayout.Label(UI.TranslateButtonText("你还没有订阅任何创意工坊物品"), UI.SetLabelStyle_JuZhong());
                return;
            }

            int totalPages = Mathf.CeilToInt((float)subscribedIds.Count / subscribedPageSize);
            EnsureSelectedPreviewItem(subscribedItems);

            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));

            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            DisplayPagination(ref subscribedCurrentPage, totalPages, subscribedIds.Count, "订阅物品",
                () => RefreshCurrentSubscribedPage());

            subscribedScrollPos = GUILayout.BeginScrollView(subscribedScrollPos, GUILayout.Height(500));
            for (int i = 0; i < subscribedItems.Count; i++)
            {
                SteamUGCDetails_t item = subscribedItems[i];
                DisplayItemCard(ref item, subscribedScrollPos.y, 500f);
                GUILayout.Space(5);
            }
            GUILayout.EndScrollView();

            DisplayPagination(ref subscribedCurrentPage, totalPages, subscribedIds.Count, "订阅物品",
                () => RefreshCurrentSubscribedPage());
            GUILayout.EndVertical();

            GUILayout.Space(10f);
            DisplayFocusedPreviewPanel(subscribedItems);

            GUILayout.EndHorizontal();
        }

        private static void PerformBrowseSearch()
        {
            if (isSearching) return;
            isSearching = true;
            isLoadingBrowse = true;

            UGCQueryHandle_t queryHandle = SteamUGC.CreateQueryAllUGCRequest(
                sortTypes[selectedSortIndex],
                EUGCMatchingUGCType.k_EUGCMatchingUGCType_All,
                AppId_t.Invalid,
                SteamUtils.GetAppID(),
                (uint)browseCurrentPage
            );

            if (queryHandle == UGCQueryHandle_t.Invalid)
            {
                isSearching = false;
                isLoadingBrowse = false;
                Debug.LogError("创建全物品查询失败");
                return;
            }

            SteamUGC.AddRequiredTag(queryHandle, "Levels");

            if (!string.IsNullOrEmpty(searchText))
                SteamUGC.SetSearchText(queryHandle, searchText);
            SteamUGC.SetReturnLongDescription(queryHandle, true);
            SteamUGC.SetReturnMetadata(queryHandle, true);
            SteamUGC.SetReturnKeyValueTags(queryHandle, true);

            if (trendDays >= 1 && trendDays <= 365)
                SteamUGC.SetRankedByTrendDays(queryHandle, (uint)trendDays);
            else
                SteamUGC.SetRankedByTrendDays(queryHandle, 7);

            SteamUGC.SetLanguage(queryHandle, "schinese");

            SteamAPICall_t apiCall = SteamUGC.SendQueryUGCRequest(queryHandle);
            browseQueryCallResult.Set(apiCall);
        }

        private static void OnBrowseQueryCompleted(SteamUGCQueryCompleted_t result, bool bIOFailure)
        {
            isSearching = false;
            isLoadingBrowse = false;
            if (bIOFailure || result.m_eResult != EResult.k_EResultOK)
            {
                Debug.LogError($"浏览查询失败: {result.m_eResult}");
                return;
            }

            browseTotalCount = (int)result.m_unTotalMatchingResults;
            browseResults.Clear();
            for (uint i = 0; i < result.m_unNumResultsReturned; i++)
            {
                if (SteamUGC.GetQueryUGCResult(result.m_handle, i, out SteamUGCDetails_t details))
                {
                    browseResults.Add(details);
                    if (SteamUGC.GetQueryUGCPreviewURL(result.m_handle, i, out string url, 1024))
                        previewUrlCache[details.m_nPublishedFileId] = AppendImageParams(url);
                }
            }
            EnsureSelectedPreviewItem(browseResults);
            SteamUGC.ReleaseQueryUGCRequest(result.m_handle);
        }

        private static void DisplayBrowsePanel()
        {
            GUILayout.BeginHorizontal();
            searchText = GUILayout.TextField(searchText, GUILayout.Width(200));
            if (UI.Button("搜索", GUILayout.Width(80)))
            {
                browseCurrentPage = 1;
                PerformBrowseSearch();
            }
            GUILayout.Space(10);
            GUILayout.Label(UI.TranslateButtonText("趋势天数") + ":", GUILayout.Width(80));
            string trendStr = GUILayout.TextField(trendDays.ToString(), GUILayout.Width(40));
            if (int.TryParse(trendStr, out int newDays))
            {
                newDays = Mathf.Clamp(newDays, 1, 365);
                if (newDays != trendDays)
                {
                    trendDays = newDays;
                }
            }
            GUILayout.Space(20);
            int newSortIndex = GUILayout.SelectionGrid(selectedSortIndex, UI.TranslateButtonTexts(sortOptions, true), 4, UI.styleSelectionGrid(), GUILayout.Width(700));
            if (newSortIndex != selectedSortIndex)
            {
                selectedSortIndex = newSortIndex;
                browseCurrentPage = 1;
                PerformBrowseSearch();
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            if (isLoadingBrowse || isSearching)
            {
                GUILayout.Label(UI.TranslateButtonText("搜索中..."), UI.SetLabelStyle_JuZhong());
                return;
            }

            if (browseResults.Count == 0 && !isLoadingBrowse)
            {
                GUILayout.Label(UI.TranslateButtonText("未找到符合条件的物品"), UI.SetLabelStyle_JuZhong());
                return;
            }

            int totalPages = Mathf.CeilToInt((float)browseTotalCount / browsePageSize);
            EnsureSelectedPreviewItem(browseResults);

            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));

            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            DisplayPagination(ref browseCurrentPage, totalPages, browseTotalCount, "搜索结果",
                () => PerformBrowseSearch());

            browseScrollPos = GUILayout.BeginScrollView(browseScrollPos, GUILayout.ExpandHeight(true));
            for (int i = 0; i < browseResults.Count; i++)
            {
                SteamUGCDetails_t item = browseResults[i];
                DisplayItemCard(ref item, browseScrollPos.y, UI_Main.huantuUI_gao);
                GUILayout.Space(5);
            }
            GUILayout.EndScrollView();

            DisplayPagination(ref browseCurrentPage, totalPages, browseTotalCount, "搜索结果",
                () => PerformBrowseSearch());
            GUILayout.EndVertical();

            GUILayout.Space(10f);
            DisplayFocusedPreviewPanel(browseResults);

            GUILayout.EndHorizontal();
        }

        private static void DisplayPagination(ref int currentPage, int totalPages, int totalCount, string label, Action onPageChange)
        {
            if (totalPages <= 0) return;

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            GUI.enabled = (currentPage > 1);
            if (UI.Button("上一页", GUILayout.Width(80)))
            {
                currentPage--;
                onPageChange?.Invoke();
            }
            GUI.enabled = true;
            GUILayout.Label($"第 {currentPage} / {totalPages} 页，共 {totalCount} 条 {label}", UI.SetLabelStyle_JuZhong());
            GUI.enabled = (currentPage < totalPages);
            if (UI.Button("下一页", GUILayout.Width(80)))
            {
                currentPage++;
                onPageChange?.Invoke();
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private static void DisplayItemCard(ref SteamUGCDetails_t item, float scrollY, float viewportHeight)
        {
            bool isSelected = item.m_nPublishedFileId.m_PublishedFileId == selectedPreviewFileId;
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.BeginHorizontal();
            DrawListPreview(item.m_nPublishedFileId.m_PublishedFileId, ItemPreviewWidth, ItemPreviewHeight, scrollY, viewportHeight);
            GUILayout.Space(8f);
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.Label($"名称: {item.m_rgchTitle}", labelNameStyle);
            GUILayout.Label($"点赞: {item.m_unVotesUp}    点踩: {item.m_unVotesDown}", labelSmallLeft);
            float sizeMB = item.m_nFileSize / (1024f * 1024f);
            GUILayout.Label($"文件大小: {sizeMB:F2} MB", labelSmallLeft);

            bool isSubscribed = (SteamUGC.GetItemState(item.m_nPublishedFileId) & (uint)EItemState.k_EItemStateSubscribed) != 0;
            GUI.color = isSubscribed ? Color.green : Color.white;
            GUILayout.Label($"状态: {(isSubscribed ? "已订阅" : "未订阅")}", labelSmallLeft);
            GUI.color = Color.white;
            GUILayout.Label(isSelected ? "当前右侧预览：此物品" : "当前右侧预览：未选中", labelSmallLeft);
            GUILayout.Space(4f);

            GUILayout.BeginHorizontal();
            if (UI.Button(isSelected ? "当前预览" : "设为预览", GUILayout.Width(100), GUILayout.Height(40)))
                SetSelectedPreviewItem(item.m_nPublishedFileId);
            if (UI.Button("查看详情", GUILayout.Width(100), GUILayout.Height(40)))
            {
                SetSelectedPreviewItem(item.m_nPublishedFileId);
                LoadItemDetail(item.m_nPublishedFileId);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        internal static void DrawListPreview(ulong workshopId, float width, float height, float scrollY, float viewportHeight)
        {
            Rect rect = GUILayoutUtility.GetRect(width, height, GUILayout.Width(width), GUILayout.Height(height));
            // GUILayout still reserves space for offscreen rows; only visible rows request images.
            if (Event.current.type != EventType.Repaint || !IsPreviewVisible(rect.y, rect.height, scrollY, viewportHeight))
                return;
            Texture2D texture = workshopId != 0UL && EnsureInitialized()
                ? GetOrRequestPreviewTexture(new PublishedFileId_t(workshopId)) : null;
            if (texture != null)
                UI.DrawImage(ref rect, texture, ScaleMode.ScaleToFit);
            else
            {
                PublishedFileId_t fileId = new PublishedFileId_t(workshopId);
                string status = previewRetryAt.ContainsKey(fileId) && !previewQueryWaiting ? "无预览" : "加载预览...";
                GUI.Box(rect, UI.TranslateButtonText(status), previewPlaceholderStyle ?? GUI.skin.box);
            }
        }

        internal static bool IsPreviewVisible(float y, float height, float scrollY, float viewportHeight)
        {
            return y + height >= scrollY && y <= scrollY + viewportHeight;
        }

        private static void DisplayFocusedPreviewPanel(List<SteamUGCDetails_t> items)
        {
            GUILayout.BeginVertical(darkBoxStyle, GUILayout.Width(PreviewPanelWidth), GUILayout.ExpandHeight(true));
            GUILayout.Label(UI.TranslateButtonText("右下角单图预览"), labelNameStyle);

            if (!TryGetSelectedPreviewItem(items, out SteamUGCDetails_t selectedItem))
            {
                GUILayout.FlexibleSpace();
                GUILayout.Box(UI.TranslateButtonText("当前页暂无可预览物品"), previewPlaceholderStyle, GUILayout.Width(FocusedPreviewWidth), GUILayout.Height(FocusedPreviewHeight));
                GUILayout.FlexibleSpace();
                GUILayout.EndVertical();
                return;
            }

            bool isSubscribed = (SteamUGC.GetItemState(selectedItem.m_nPublishedFileId) & (uint)EItemState.k_EItemStateSubscribed) != 0;
            float sizeMB = selectedItem.m_nFileSize / (1024f * 1024f);
            GUILayout.Label(selectedItem.m_rgchTitle, labelNameStyle);
            GUILayout.Label($"文件大小: {sizeMB:F2} MB", labelSmallLeft);
            GUILayout.Label($"点赞: {selectedItem.m_unVotesUp}    点踩: {selectedItem.m_unVotesDown}", labelSmallLeft);
            GUI.color = isSubscribed ? Color.green : Color.white;
            GUILayout.Label($"状态: {(isSubscribed ? "已订阅" : "未订阅")}", labelSmallLeft);
            GUI.color = Color.white;

            if (!string.IsNullOrEmpty(selectedItem.m_rgchDescription))
            {
                GUILayout.Space(6f);
                GUILayout.Label(selectedItem.m_rgchDescription, detailValueStyle, GUILayout.Height(120));
            }

            GUILayout.FlexibleSpace();

            Texture2D previewTexture = GetOrRequestPreviewTexture(selectedItem.m_nPublishedFileId);
            if (previewTexture != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                Rect rect = GUILayoutUtility.GetRect(FocusedPreviewWidth, FocusedPreviewHeight, GUILayout.Width(FocusedPreviewWidth), GUILayout.Height(FocusedPreviewHeight));
                UI.DrawImage(ref rect, previewTexture, ScaleMode.ScaleToFit);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            else
            {
                string placeholderText = UI.TranslateButtonText(previewUrlCache.ContainsKey(selectedItem.m_nPublishedFileId) ? "加载预览..." : "无预览");
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                GUILayout.Box(placeholderText, previewPlaceholderStyle, GUILayout.Width(FocusedPreviewWidth), GUILayout.Height(FocusedPreviewHeight));
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(10f);
            GUILayout.BeginHorizontal();
            if (UI.Button("查看详情", GUILayout.Width(100), GUILayout.Height(36)))
            {
                LoadItemDetail(selectedItem.m_nPublishedFileId);
            }

            if (isSubscribed)
            {
                if (UI.Button("取消订阅", GUILayout.Width(100), GUILayout.Height(36)))
                {
                    SteamAPICall_t apiCall = SteamUGC.UnsubscribeItem(selectedItem.m_nPublishedFileId);
                    unsubscribeCallResult.Set(apiCall);
                }
            }
            else
            {
                if (UI.Button("订阅", GUILayout.Width(100), GUILayout.Height(36)))
                {
                    SteamAPICall_t apiCall = SteamUGC.SubscribeItem(selectedItem.m_nPublishedFileId);
                    subscribeCallResult.Set(apiCall);
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private static Texture2D GetOrRequestPreviewTexture(PublishedFileId_t fileId)
        {
            if (previewTextureCache.TryGetValue(fileId, out Texture2D cachedTexture) && cachedTexture != null)
            {
                TouchPreview(fileId);
                return cachedTexture;
            }

            if (localPreviewsChecked.Add(fileId)
                && SteamUGC.GetItemInstallInfo(fileId, out ulong sizeOnDisk, out string installFolder, 1024u, out uint timeStamp))
            {
                Texture2D localTexture = LoadLocalPreview(installFolder);
                if (localTexture != null)
                {
                    CachePreview(fileId, localTexture);
                    return localTexture;
                }
            }

            if (previewRetryAt.TryGetValue(fileId, out float retryAt) && Time.unscaledTime < retryAt)
                return null;

            if (!previewUrlCache.TryGetValue(fileId, out string previewUrl) || string.IsNullOrEmpty(previewUrl))
            {
                pendingPreviewIds.Add(fileId);
                if (!previewQueryRunning && coroutineRunner != null)
                {
                    previewQueryRunning = true;
                    coroutineRunner.StartCoroutine(QueryMissingPreviewUrls());
                }
                return null;
            }

            if (coroutineRunner != null && previewDownloadsInFlight.Count < MaxPreviewDownloads && !previewDownloadsInFlight.Contains(fileId))
            {
                previewDownloadsInFlight.Add(fileId);
                coroutineRunner.StartCoroutine(DownloadListThumbnailCoroutine(previewUrl, fileId));
            }

            return null;
        }

        private static Texture2D LoadLocalPreview(string installFolder)
        {
            if (string.IsNullOrEmpty(installFolder))
                return null;
            string path = Path.Combine(installFolder, "thumbnail.png");
            if (!File.Exists(path))
                return null;

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(path);
            }
            catch (IOException error)
            {
                Debug.LogWarning("[YxMod] 读取地图预览失败: " + path + " - " + error.Message);
                return null;
            }
            catch (UnauthorizedAccessException error)
            {
                Debug.LogWarning("[YxMod] 读取地图预览失败: " + path + " - " + error.Message);
                return null;
            }

            Texture2D source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!source.LoadImage(bytes, true))
            {
                UnityEngine.Object.Destroy(source);
                return null;
            }

            Texture2D thumbnail = Emoji.UrlImage.ResizeToMaxSize(source, 512);
            if (thumbnail != source)
            {
                UnityEngine.Object.Destroy(source);
                if (thumbnail != null)
                    thumbnail.Apply(false, true);
            }
            return thumbnail;
        }

        private static void CachePreview(PublishedFileId_t fileId, Texture2D texture)
        {
            if (previewTextureCache.TryGetValue(fileId, out Texture2D oldTexture) && oldTexture != null && oldTexture != texture)
                UnityEngine.Object.Destroy(oldTexture);
            previewTextureCache[fileId] = texture;
            previewRetryAt.Remove(fileId);
            TouchPreview(fileId);
            TrimPreviewTextureCache(fileId.m_PublishedFileId);
            if (currentDetail.m_nPublishedFileId == fileId)
                currentDetailThumbnail = texture;
        }

        private static IEnumerator QueryMissingPreviewUrls()
        {
            yield return null; // Collect visible IDs from both map columns before querying Steam.
            while (pendingPreviewIds.Count > 0)
            {
                PublishedFileId_t[] ids = pendingPreviewIds.Take(50).ToArray();
                foreach (PublishedFileId_t id in ids)
                {
                    pendingPreviewIds.Remove(id);
                    previewRetryAt[id] = Time.unscaledTime + 30f;
                }
                previewQueryHandle = SteamUGC.CreateQueryUGCDetailsRequest(ids, (uint)ids.Length);
                if (previewQueryHandle == UGCQueryHandle_t.Invalid)
                {
                    Debug.LogWarning("[YxMod] 创建地图预览查询失败");
                    break;
                }
                previewQueryWaiting = true;
                previewQueryCallResult = CallResult<SteamUGCQueryCompleted_t>.Create(OnPreviewQueryCompleted);
                previewQueryCallResult.Set(SteamUGC.SendQueryUGCRequest(previewQueryHandle));
                while (previewQueryWaiting)
                    yield return null;
            }
            previewQueryRunning = false;
        }

        private static void OnPreviewQueryCompleted(SteamUGCQueryCompleted_t result, bool ioFailure)
        {
            try
            {
                if (ioFailure || result.m_eResult != EResult.k_EResultOK)
                {
                    Debug.LogWarning("[YxMod] 地图预览查询失败: " + result.m_eResult);
                    return;
                }
                for (uint i = 0; i < result.m_unNumResultsReturned; i++)
                {
                    if (SteamUGC.GetQueryUGCResult(result.m_handle, i, out SteamUGCDetails_t details)
                        && SteamUGC.GetQueryUGCPreviewURL(result.m_handle, i, out string url, 2048)
                        && !string.IsNullOrEmpty(url))
                    {
                        previewUrlCache[details.m_nPublishedFileId] = AppendImageParams(url);
                        previewRetryAt.Remove(details.m_nPublishedFileId);
                    }
                }
            }
            finally
            {
                SteamUGC.ReleaseQueryUGCRequest(previewQueryHandle);
                previewQueryHandle = UGCQueryHandle_t.Invalid;
                previewQueryWaiting = false;
            }
        }

        private static void LoadItemDetail(PublishedFileId_t fileId)
        {
            SetSelectedPreviewItem(fileId);
            PublishedFileId_t[] ids = new PublishedFileId_t[] { fileId };
            UGCQueryHandle_t queryHandle = SteamUGC.CreateQueryUGCDetailsRequest(ids, 1);
            if (queryHandle == UGCQueryHandle_t.Invalid) return;
            SteamAPICall_t apiCall = SteamUGC.SendQueryUGCRequest(queryHandle);
            detailQueryCallResult.Set(apiCall);
        }

        private static void OnDetailQueryCompleted(SteamUGCQueryCompleted_t result, bool bIOFailure)
        {
            if (bIOFailure || result.m_eResult != EResult.k_EResultOK)
            {
                Debug.LogError($"详情查询失败: {result.m_eResult}");
                return;
            }

            if (SteamUGC.GetQueryUGCResult(result.m_handle, 0, out SteamUGCDetails_t details))
            {
                currentDetail = details;
                currentDetailThumbnail = null;

                if (SteamUGC.GetQueryUGCPreviewURL(result.m_handle, 0, out string url, 1024))
                {
                    string fullUrl = AppendImageParams(url);
                    previewUrlCache[details.m_nPublishedFileId] = fullUrl;
                    if (previewTextureCache.TryGetValue(details.m_nPublishedFileId, out Texture2D cachedTexture) && cachedTexture != null)
                    {
                        currentDetailThumbnail = cachedTexture;
                    }
                    else
                    {
                        GetOrRequestPreviewTexture(details.m_nPublishedFileId);
                    }
                }
                showDetail = true;
            }
            SteamUGC.ReleaseQueryUGCRequest(result.m_handle);
        }

        private static IEnumerator DownloadListThumbnailCoroutine(string url, PublishedFileId_t fileId)
        {
            using (UnityWebRequest request = UnityWebRequest.Get(url))
            {
                request.timeout = 20;
                request.downloadHandler = new DownloadHandlerTexture(false);
                yield return request.SendWebRequest();

                previewDownloadsInFlight.Remove(fileId);

                if (request.isNetworkError || request.isHttpError)
                {
                    previewRetryAt[fileId] = Time.unscaledTime + 30f;
                    Debug.LogError($"下载工坊列表缩略图失败: {request.error} - URL: {url}");
                    yield break;
                }

                Texture2D texture = ((DownloadHandlerTexture)request.downloadHandler).texture;
                if (texture == null)
                {
                    previewRetryAt[fileId] = Time.unscaledTime + 30f;
                    yield break;
                }

                CachePreview(fileId, texture);
            }
        }

        private static void DisplayDetailView()
        {
            GUILayout.BeginVertical();

            if (UI.Button("← 返回列表", GUILayout.Width(100), GUILayout.Height(30)))
            {
                showDetail = false;
                currentDetailThumbnail = null;
                if (currentTab == 0)
                    RefreshCurrentSubscribedPage();
                else
                    PerformBrowseSearch();
                return;
            }

            GUILayout.Space(10);

            GUILayout.BeginVertical(darkBoxStyle);
            detailScrollPos = GUILayout.BeginScrollView(detailScrollPos, GUILayout.Height(600));

            if (currentDetailThumbnail == null)
                currentDetailThumbnail = GetOrRequestPreviewTexture(currentDetail.m_nPublishedFileId);

            if (currentDetailThumbnail != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                Rect rect = GUILayoutUtility.GetRect(684, 486, GUILayout.Width(684), GUILayout.Height(486));
                UI.DrawImage(ref rect, currentDetailThumbnail, ScaleMode.StretchToFill);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.Space(10);
            }

            DrawDetailRow("物品ID", currentDetail.m_nPublishedFileId.ToString());
            DrawDetailRow("操作结果", currentDetail.m_eResult.ToString());
            DrawDetailRow("文件类型", currentDetail.m_eFileType.ToString());
            DrawDetailRow("创建者AppID", currentDetail.m_nCreatorAppID.ToString());
            DrawDetailRow("消费者AppID", currentDetail.m_nConsumerAppID.ToString());
            DrawDetailRow("标题", currentDetail.m_rgchTitle);
            DrawDetailRow("描述", currentDetail.m_rgchDescription);
            DrawDetailRow("所有者SteamID", currentDetail.m_ulSteamIDOwner.ToString());
            DrawDetailRow("创建时间", UnixTimeStampToDateTime(currentDetail.m_rtimeCreated).ToString("yyyy-MM-dd HH:mm:ss"));
            DrawDetailRow("更新时间", UnixTimeStampToDateTime(currentDetail.m_rtimeUpdated).ToString("yyyy-MM-dd HH:mm:ss"));
            DrawDetailRow("添加到用户列表时间", UnixTimeStampToDateTime(currentDetail.m_rtimeAddedToUserList).ToString("yyyy-MM-dd HH:mm:ss"));
            DrawDetailRow("可见性", currentDetail.m_eVisibility.ToString());
            DrawDetailRow("是否被封禁", currentDetail.m_bBanned ? "是" : "否");
            DrawDetailRow("是否被官方接受", currentDetail.m_bAcceptedForUse ? "是" : "否");
            DrawDetailRow("标签被截断", currentDetail.m_bTagsTruncated ? "是" : "否");
            DrawDetailRow("标签", currentDetail.m_rgchTags);
            DrawDetailRow("主文件句柄", currentDetail.m_hFile.ToString());
            DrawDetailRow("预览文件句柄", currentDetail.m_hPreviewFile.ToString());
            DrawDetailRow("主文件名", currentDetail.m_pchFileName);
            DrawDetailRow("主文件大小", $"{currentDetail.m_nFileSize} bytes ({currentDetail.m_nFileSize / 1024f:F2} KB)");
            DrawDetailRow("预览文件大小", $"{currentDetail.m_nPreviewFileSize} bytes ({currentDetail.m_nPreviewFileSize / 1024f:F2} KB)");
            DrawDetailRow("URL", currentDetail.m_rgchURL);
            DrawDetailRow("点赞数", currentDetail.m_unVotesUp.ToString());
            DrawDetailRow("点踩数", currentDetail.m_unVotesDown.ToString());
            DrawDetailRow("评分", currentDetail.m_flScore.ToString("F4"));
            DrawDetailRow("子物品数量", currentDetail.m_unNumChildren.ToString());

            GUILayout.Space(20);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            bool isSubscribed = (SteamUGC.GetItemState(currentDetail.m_nPublishedFileId) & (uint)EItemState.k_EItemStateSubscribed) != 0;
            if (isSubscribed)
            {
                if (UI.Button("取消订阅", GUILayout.Width(150), GUILayout.Height(40)))
                {
                    SteamAPICall_t apiCall = SteamUGC.UnsubscribeItem(currentDetail.m_nPublishedFileId);
                    unsubscribeCallResult.Set(apiCall);
                    showDetail = false;
                }
            }
            else
            {
                if (UI.Button("订阅", GUILayout.Width(150), GUILayout.Height(40)))
                {
                    SteamAPICall_t apiCall = SteamUGC.SubscribeItem(currentDetail.m_nPublishedFileId);
                    subscribeCallResult.Set(apiCall);
                    showDetail = false;
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndVertical();
        }

        private static void DrawDetailRow(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUI.backgroundColor = new Color(0.8f, 0.8f, 0.8f);
            GUILayout.Label(label, detailLabelStyle, GUILayout.Width(180), GUILayout.Height(28));
            GUI.backgroundColor = Color.white;
            GUILayout.Label(value, detailValueStyle, GUILayout.ExpandHeight(true));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(2);
        }

        private static DateTime UnixTimeStampToDateTime(uint unixTimeStamp)
        {
            DateTime dtDateTime = new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Utc);
            dtDateTime = dtDateTime.AddSeconds(unixTimeStamp).ToLocalTime();
            return dtDateTime;
        }

        private static void OnSubscribeCompleted(RemoteStorageSubscribePublishedFileResult_t result, bool bIOFailure)
        {
            if (bIOFailure || result.m_eResult != EResult.k_EResultOK)
                Debug.LogError($"订阅失败: {result.m_eResult}");
            else
                Debug.Log($"订阅成功: {result.m_nPublishedFileId}");

            LoadSubscribedIds();
            if (currentTab == 0)
                RefreshCurrentSubscribedPage();
        }

        private static void OnUnsubscribeCompleted(RemoteStorageUnsubscribePublishedFileResult_t result, bool bIOFailure)
        {
            if (bIOFailure || result.m_eResult != EResult.k_EResultOK)
                Debug.LogError($"取消订阅失败: {result.m_eResult}");
            else
                Debug.Log($"取消订阅成功: {result.m_nPublishedFileId}");

            LoadSubscribedIds();
            if (currentTab == 0)
                RefreshCurrentSubscribedPage();
        }

        private class CoroutineRunner : MonoBehaviour { }
    }
}
