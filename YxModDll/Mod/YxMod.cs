
using HumanAPI;
using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;
using YxModDll.Mod.Emoji;
using YxModDll.Mod.Features;
using YxModDll.Mod.HumanAnimator;
using YxModDll.Patches;
using YxMod测试;

////////修改的内容///////
///Human                             主要功能 <summary>
///NetGame.Awake/OnClientHelo        增加YxMod类,欢迎词/消息处理函数
///NetPlayer.PreFixedUpdate          人物不动/F8自由视角/显示菜单的时候
///
///MenuSystem.BindCursor             显示光标
///NameTag                           一直显示名字


///NetChat                           发言修改
/// OnLobbyCreated                   创建房间信息修改
///
/// App.LevelLoadedClient     服务器版本与此关卡不同
///PlayerManager.OnLocalPlayerAdded  本地玩家加入时  1  2  改为100 200   分身
///MenuCameraEffects.AddHuman/RemoveHuman        分身不分屏
///LevelRepository.OnDownloadThumbnail  去除文件加载失败
///LevelInformationBox.GetNewLevel      关闭大厅下载
///NetTransportSteam.OnLobbyList     显示私密房间
///MultiplayerSelectLobbyMenu.Update F键    单页显示
/// </summary>

namespace YxModDll.Mod
{
    public class YxMod : MonoBehaviour
    {
        public static Dictionary<Human, HumanAttribute> humans = new Dictionary<Human, HumanAttribute>();
        public static InfectMod infectMod;
        public static AiBot aiBot;
        public static HideAndSeek hideAndSeek;
        public static YxMod instance;
        public static readonly Dictionary<GameObject, Human> wutiHuman = new Dictionary<GameObject, Human>();
        private const float HumanCleanupInterval = 10f;
        private const float HumanSyncInterval = 0.5f;
        private const float BlacklistCheckInterval = 1f;
        private static float lastHumanCleanupTime;
        private static float lastHumanSyncTime;
        private static float lastBlacklistCheckTime;
        private static int lastSyncedHumanCount = -1;
        private static bool lastWasHostOrLocal;
        private static Human lastClientFlaggedHuman;
        private static readonly List<Human> staleHumans = new List<Human>();
        private static readonly HashSet<Human> activeHumans = new HashSet<Human>();

        public static DateTime startTime = DateTime.Now;

        public static bool YxModServer = false;
        private static bool keJiQuanXian;
        public static bool KeJiQuanXian
        {
            get
            {
                return keJiQuanXian || (NetGame.isClient && UI_SheZhi.HasDeveloperUiPrivileges());
            }
            set { keJiQuanXian = value; }
        }
        public static bool IsHideAndSeek = false;
        public static int fenshen_cam;//分身相机
        public static bool SuperJumpEnabled = false; // 超级跳是否启用

        private static readonly HashSet<string> heatVisionActiveVisualTokens = new HashSet<string>();
        private static readonly Dictionary<string, bool> heatVisionServerVisualStates = new Dictionary<string, bool>();
        private static readonly Dictionary<string, bool> heatVisionObservedVisualStates = new Dictionary<string, bool>();
        private static readonly Dictionary<string, float> heatVisionObservedVisualSince = new Dictionary<string, float>();
        private static readonly Dictionary<string, Vector3> websLeftVisualAnchors = new Dictionary<string, Vector3>();
        private static readonly Dictionary<string, Vector3> websRightVisualAnchors = new Dictionary<string, Vector3>();
        private static readonly Dictionary<Human, LineRenderer> websVisualLeftLines = new Dictionary<Human, LineRenderer>();
        private static readonly Dictionary<Human, LineRenderer> websVisualRightLines = new Dictionary<Human, LineRenderer>();
        private const float HeatVisionVisualOffDebounceSeconds = 0.08f;
        private bool isGListQueryRunning;


        //public static bool YanZheng_OK;
        //public static string YanZheng_Str = "";

        //public static bool KeYong;

        public static float BanBenHao = 4.0f;//当前版本号,每次更新需要手动修改

        //public static float newBanBenHao;
        //public static bool QiangZhiGengXin;
        //public static string dllurl;
        //public static bool downOK;//下载成功
        //public static bool downNO;//下载失败
        //public static long dllSize;
        //public static bool dllSizeOK;//文件大小网络验证

        // public static bool One;

        private static string SubstringBetween(string source, string startMarker, string endMarker)
        {
            // 找到开始标记的位置
            int startIndex = source.IndexOf(startMarker) + startMarker.Length;

            // 如果开始标记未找到，则返回空字符串或抛出异常（根据实际需求）
            if (startIndex == -1)
            {
                return "";
                // 或者 throw new ArgumentException("开始标记未在源字符串中找到");
            }

            // 找到结束标记的位置
            int endIndex = source.IndexOf(endMarker, startIndex);

            // 如果结束标记未找到，则返回空字符串或抛出异常（根据实际需求）
            if (endIndex == -1)
            {
                return "";
                // 或者 throw new ArgumentException("结束标记未在源字符串中找到");
            }

            // 截取并返回中间的子串
            return source.Substring(startIndex, endIndex - startIndex);
        }


        //IEnumerator JianChaGengXin()
        //{
        //    Debug.Log("准备检查 doorstop_config.ini...");

        //    string configPath = Path.Combine(Application.dataPath, "../doorstop_config.ini");
        //    if (!File.Exists(configPath))
        //    {
        //        Debug.LogError("找不到 doorstop_config.ini，取消更新操作");
        //        yield break;
        //    }

        //    // 读取当前 DLL 路径
        //    string[] lines = File.ReadAllLines(configPath);
        //    string currentDll = null;
        //    for (int i = 0; i < lines.Length; i++)
        //    {
        //        if (lines[i].StartsWith("target_assembly="))
        //        {
        //            currentDll = lines[i].Substring("target_assembly=".Length).Trim();
        //            break;
        //        }
        //    }

        //    if (string.IsNullOrEmpty(currentDll))
        //    {
        //        Debug.LogError("doorstop_config.ini 中未指定 target_assembly");
        //        yield break;
        //    }

        //    Debug.Log("开始下载更新 DLL...");

        //    UnityWebRequest www = UnityWebRequest.Get(updateUrl);
        //    yield return www.SendWebRequest();

        //    if (www.isNetworkError || www.isHttpError)
        //    {
        //        Debug.LogError("下载失败: " + www.error);
        //        yield break;
        //    }

        //    // 计算目标 DLL 文件路径（A <-> B 轮换）
        //    string nextDll = currentDll.Contains("_A") ? "YxModDll_B.dll" : "YxModDll_A.dll";
        //    string targetDllPath = Path.Combine(Application.dataPath, "..", nextDll);

        //    File.WriteAllBytes(targetDllPath, www.downloadHandler.data);
        //    Debug.Log($"DLL 已写入: {targetDllPath}");

        //    // 更新 config 文件
        //    for (int i = 0; i < lines.Length; i++)
        //    {
        //        if (lines[i].StartsWith("target_assembly="))
        //        {
        //            lines[i] = $"target_assembly={nextDll}";
        //        }
        //    }
        //    File.WriteAllLines(configPath, lines);
        //    Debug.Log("已更新 doorstop_config.ini，准备下次启动使用新 DLL");

        //    Debug.Log("更新完成，请重启游戏！");
        //}




        private void Awake()
        {
            instance = this;


            //StartCoroutine(JianChaGengXin());//检查更新
            //YanZheng_OK = true;

            //StartCoroutine(DelayPatchAll());

        }
        //private IEnumerator DelayPatchAll()
        //{
        //    // 等待直到 Human 类加载且至少有一个实例
        //    while (Human.all.Count == 0)
        //    {
        //        yield return null;
        //    }

        //    Debug.Log("[YxMod] Patching...");
        //    new Harmony("com.yxmod.patch").PatchAll();
        //    Debug.Log("[YxMod] PatchAll done.");
        //}
        private void Start()
        {
            if (Chat.Isblacklist(SteamUser.GetSteamID().m_SteamID.ToString()))
            {
                Application.Quit();
                return;
            }

            //Debug.Log("[YxMod] 1111111");
            // 注册编码支持（只需调用一次）
            // System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            //var go = NetGame.instance.gameObject;
            gameObject.AddComponent<UI_Main>();
            gameObject.AddComponent<KeyDisplayUI>();//键盘UI
            gameObject.AddComponent<ChatRecordsUI>();//聊天记录与表情扩展
            gameObject.AddComponent<ColorfulSpeek>();//颜色发言
            gameObject.AddComponent<SteamRecentlyPlayedWith>();//记录近期共同游戏玩家
            gameObject.AddComponent<SteamOverlayScreenshotBootstrap>();//首次F12时判断Steam覆盖层，再决定是否启用相机截图
            HeiMingDan.Initialize();
            KeJiQuanXianJiYi.Initialize();
            gameObject.AddComponent<FPSCounter>();//FPS
            gameObject.AddComponent<YxModDll.Mod.Features.FeatureManager>();
            gameObject.AddComponent<PanoramaScreenshot>();
            gameObject.AddComponent<FreeRoamSpectator>();
            gameObject.AddComponent<ViewModeController>();

            gameObject.AddComponent<Patcher_App>();
            gameObject.AddComponent<Patcher_LevelInformationBox>();
            gameObject.AddComponent<Patcher_LevelRepository>();
            gameObject.AddComponent<Patcher_MenuSystem>();
            gameObject.AddComponent<Patcher_NameTag>();
            gameObject.AddComponent<Patcher_NetChat>();
            gameObject.AddComponent<Patcher_NetTransportSteam>();
            gameObject.AddComponent<Patcher_PlayerManager>();

            gameObject.AddComponent<Patcher_Human>();
            gameObject.AddComponent<Patcher_NetGame>();
            gameObject.AddComponent<Patcher_NetPlayer>();

            gameObject.AddComponent<DiTuSuoLueTu>();
            gameObject.AddComponent<JieMi_ZhaoBuTong>();
            gameObject.AddComponent<SkinModule>();//皮肤管理模块
            gameObject.AddComponent<WuTiGuaJian>();
            //Debug.Log($"{SteamUser.GetSteamID().m_SteamID}");
            //if (Chat.IsDeveloper(SteamUser.GetSteamID().m_SteamID.ToString()))
            //{
            //    gameObject.AddComponent<YxModScriptManager.YxModScriptManager>();
            //}

            //gameObject.AddComponent<AssetBundleLoader>();
            gameObject.AddComponent<c_BeiRen>();
            gameObject.AddComponent<Patcher_YanHua>();

            gameObject.AddComponent<PlayAnimator>();

            gameObject.AddComponent<Patcher_LegMuscles>();

            gameObject.AddComponent<HideAndSeekChange>();
            gameObject.AddComponent<WutiChange>();

            gameObject.AddComponent<HookNetChat>();
            gameObject.AddComponent<EmojiManager>();

            // 启动协程下载并解压
            //StartCoroutine(JianChaGengXin());

            NetChat.RegisterCommand(true, true, "say", new Action<string>(this.CmdSay), null);
            NetChat.RegisterCommand(true, true, "shuo", new Action<string>(this.CmdSay), null);
            NetChat.RegisterCommand(true, true, "说", new Action<string>(this.CmdSay), null);
            NetChat.RegisterCommand(true, true, "glist", new Action(this.CmdGList), null);



        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        public static GameObject GetHostObject()
        {
            if (instance != null)
            {
                return instance.gameObject;
            }

            return NetGame.instance != null ? NetGame.instance.gameObject : null;
        }

        public static AiBot EnsureAiBot()
        {
            if (aiBot == null)
            {
                GameObject hostObject = GetHostObject();
                if (hostObject == null)
                {
                    return null;
                }

                aiBot = hostObject.GetComponent<AiBot>();
                if (aiBot == null)
                {
                    aiBot = hostObject.AddComponent<AiBot>();
                }
            }

            aiBot.onResponseReceived -= Chat.OnAiBotResponse;
            aiBot.onResponseReceived += Chat.OnAiBotResponse;
            return aiBot;
        }

        //public void OnGUI()
        //{
        //    if (App.state == AppSate.Startup)
        //    {
        //        if (YxMod.YanZheng_Str.Length != 0)
        //        {
        //            GUIStyle style = new GUIStyle(GUI.skin.GetStyle("label"));
        //            style.fontSize = 30;
        //            style.fontStyle = FontStyle.BoldAndItalic;
        //            style.normal.textColor = Color.red;
        //            style.alignment = TextAnchor.MiddleCenter;
        //            Rect rect = new Rect(0, 0, Screen.width, 100);
        //            GUI.Label(rect, YxMod.YanZheng_Str, style);
        //        }
        //    }
        //}
        public static InfectMod EnsureInfectMod()
        {
            if (infectMod == null)
            {
                infectMod = UnityEngine.Object.FindObjectOfType<InfectMod>();
                if (infectMod == null && NetGame.instance != null)
                {
                    infectMod = NetGame.instance.gameObject.AddComponent<InfectMod>();
                }
            }

            return infectMod;
        }

        public static HideAndSeek EnsureHideAndSeek()
        {
            if (hideAndSeek == null)
            {
                hideAndSeek = UnityEngine.Object.FindObjectOfType<HideAndSeek>();
                if (hideAndSeek == null)
                {
                    YxMod yxMod = UnityEngine.Object.FindObjectOfType<YxMod>();
                    GameObject hostObject = yxMod != null ? yxMod.gameObject : (NetGame.instance != null ? NetGame.instance.gameObject : null);
                    if (hostObject != null)
                    {
                        hideAndSeek = hostObject.AddComponent<HideAndSeek>();
                    }
                }
            }

            if (hideAndSeek != null)
            {
                hideAndSeek.enabled = true;
            }

            return hideAndSeek;
        }

        public static void DisableHideAndSeek()
        {
            if (hideAndSeek == null)
            {
                hideAndSeek = UnityEngine.Object.FindObjectOfType<HideAndSeek>();
            }

            if (hideAndSeek != null)
            {
                hideAndSeek.enabled = false;
            }
        }

        private static void CleanupHumanCache()
        {
            if (Time.unscaledTime - lastHumanCleanupTime < HumanCleanupInterval)
            {
                return;
            }

            lastHumanCleanupTime = Time.unscaledTime;
            activeHumans.Clear();
            if (Human.all != null)
            {
                for (int i = 0; i < Human.all.Count; i++)
                {
                    Human human = Human.all[i];
                    if (human != null)
                    {
                        activeHumans.Add(human);
                    }
                }
            }

            staleHumans.Clear();

            foreach (KeyValuePair<Human, HumanAttribute> pair in humans)
            {
                if (pair.Key == null || !activeHumans.Contains(pair.Key))
                {
                    staleHumans.Add(pair.Key);
                }
            }

            for (int i = 0; i < staleHumans.Count; i++)
            {
                humans.Remove(staleHumans[i]);
            }

            staleHumans.Clear();
            activeHumans.Clear();
        }

        private static void SyncHumanAttributesIfNeeded()
        {
            if (Game.instance == null || Human.all == null)
            {
                return;
            }

            int humanCount = Human.all.Count;
            float now = Time.unscaledTime;
            if (humanCount == lastSyncedHumanCount && now - lastHumanSyncTime < HumanSyncInterval)
            {
                return;
            }

            lastSyncedHumanCount = humanCount;
            lastHumanSyncTime = now;

            for (int i = 0; i < humanCount; i++)
            {
                Human human = Human.all[i];
                if (human != null && !humans.ContainsKey(human))
                {
                    humans[human] = new HumanAttribute();
                }
            }
        }

        private static void UpdateNetworkModeFlags()
        {
            bool hostOrLocal = NetGame.isLocal || NetGame.isServer;
            if (hostOrLocal)
            {
                YxModServer = false;
                KeJiQuanXian = false;
                if (!lastWasHostOrLocal)
                {
                    ClearHeatVisionVisualCache();
                    ClearWebsVisualCache();
                }
            }
            lastWasHostOrLocal = hostOrLocal;

            if (!NetGame.isClient)
            {
                lastClientFlaggedHuman = null;
                return;
            }

            try
            {
                if (NetGame.instance == null || NetGame.instance.local == null || NetGame.instance.local.players == null || NetGame.instance.local.players.Count == 0)
                {
                    return;
                }

                Human localHuman = NetGame.instance.local.players[0]?.human;
                if (localHuman == null)
                {
                    return;
                }

                if (!ReferenceEquals(localHuman, lastClientFlaggedHuman) || !localHuman.GetExt().isClient)
                {
                    localHuman.GetExt().isClient = true;
                    lastClientFlaggedHuman = localHuman;
                }
            }
            catch
            {
            }
        }

        private static void CheckBlacklistPlayersIfNeeded()
        {
            if (NetGame.instance == null || NetGame.instance.readyclients == null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (now - lastBlacklistCheckTime < BlacklistCheckInterval)
            {
                return;
            }

            lastBlacklistCheckTime = now;
            List<NetHost> hosts = NetGame.instance.readyclients;
            for (int i = 0; i < hosts.Count; i++)
            {
                NetHost host = hosts[i];
                if (host == null || host.players == null)
                {
                    continue;
                }

                for (int j = 0; j < host.players.Count; j++)
                {
                    NetPlayer player = host.players[j];
                    if (player == null || player.human == null)
                    {
                        continue;
                    }

                    if (Chat.Isblacklist(player.skinUserId))
                    {
                        UI_WanJia.TiChuFangJian(player.human, false);
                    }
                }
            }
        }
        public void Update()
        {
            //if (!YanZheng_OK)//验证失败
            //{
            //    if (KeYong)
            //    {
            //        if (newBanBenHao == BanBenHao) // && dllSizeOK
            //        {
            //            YanZheng_Str = "";
            //            YanZheng_OK = true;
            //        }
            //        else
            //        {
            //            if (downOK)
            //            {
            //                if (QiangZhiGengXin)
            //                {
            //                    YanZheng_Str = $"YxMod {newBanBenHao} 更新成功,请重启游戏,否则无法使用!";
            //                    YanZheng_OK = false;
            //                }
            //                else
            //                {
            //                    YanZheng_Str = $"YxMod {newBanBenHao} 更新成功,当前使用的是旧版本,重启游戏后新版本生效";
            //                    YanZheng_OK = true;
            //                }
            //            }
            //            else if (downNO)
            //            {
            //                if (QiangZhiGengXin)
            //                {
            //                    YanZheng_Str = $"YxMod {newBanBenHao} 更新失败,请重启游戏再次尝试更新,否则无法使用!";
            //                    YanZheng_OK = false;
            //                }
            //                else
            //                {
            //                    YanZheng_Str = $"YxMod {newBanBenHao} 更新失败,当前使用的是旧版本,重启游戏后重新尝试更新";
            //                    YanZheng_OK = true;
            //                }

            //            }
            //        }
            //    }
            //    else
            //    {
            //        YanZheng_OK = false;
            //    }
            //    return;
            //}

            CleanupHumanCache();
            BoxingGame.SyncEnabledFromSettings();

            //if (!One)
            //{
            //    One = true;
            //    //Debug.Log("验证成功");
            //    NetGame.instance.gameObject.AddComponent<UI_Main>();
            //    NetGame.instance.gameObject.AddComponent<KeyDisplayUI>();//键盘UI
            //    NetGame.instance.gameObject.AddComponent<MiniMap>();//小地图
            //    NetGame.instance.gameObject.AddComponent<FPSCounter>();//FPS
            //    //NetGame.instance.gameObject.AddComponent<DingDian>();//FPS
            //}

            SyncHumanAttributesIfNeeded();

            if (UI_SheZhi.quchuqidonghuamian)
            {
                UI_SheZhi.Skip_Start();
            }

            DingDian.Update();//个人定点
            KuaiJieJian_Update();//up ifg 快捷键
            if (NetGame.isLocal)
            {
                UI_CaiDan.ZhenJiaTiChu = false;
            }
            UpdateNetworkModeFlags();
            CheckBlacklistPlayersIfNeeded();
        }
        private void KuaiJieJian_Update()
        {
            //if (Game.GetKeyDown(KeyCode.F7))///软趴趴 创建房间
            if (HotKey.Is(HotKey.ChuangJianFangJian))
            {
                ChuangJianFangJian();
            }
            if ((!NetGame.isServer && !NetGame.isLocal && !NetGame.isClient) || NetChat.typing || Shell.visible)
            {
                return;
            }
            //if (Game.GetKeyDown(KeyCode.Mouse3) || Game.GetKeyDown(KeyCode.Mouse2) || Game.GetKeyDown(KeyCode.U))
            if (HotKey.Is(HotKey.UP))
            {
                if (NetGame.isServer || NetGame.isLocal)
                {
                    Up(Human.all[0]);
                }
                else if (NetGame.isClient)
                {
                    if (YxMod.YxModServer)
                    {
                        Chat.SendYxModMsgClient(Chat.YxModMsgStr("up"));
                    }
                    else
                    {
                        //NetGame.instance.SendChatMessage("up");
                        Chat.Send("up", false);
                    }

                }

            }
            //if (Game.GetKeyDown(KeyCode.Mouse4) || Game.GetKeyDown(KeyCode.B))
            if (HotKey.Is(HotKey.IFG))
            {
                if (NetGame.isServer || NetGame.isLocal)
                {
                    Ifg(Human.all[0]);
                }
                else if (NetGame.isClient)
                {
                    if (YxMod.YxModServer)
                    {
                        Chat.SendYxModMsgClient(Chat.YxModMsgStr("ifg"));
                    }
                    else
                    {
                        Chat.Send("ifg", false);
                    }

                }
            }

            //bool Ctrl = Game.GetKey(KeyCode.LeftControl) || Game.GetKey(KeyCode.RightControl);
            //if (Ctrl)
            //{
            //    if (Game.GetKeyDown(KeyCode.F))//载入存档点
            //    {
            //        UI_CaiDan.ZaiRuCunDangDian();
            //    }
            //}
            if (HotKey.Is(HotKey.ZaiRuZiJi))
            {
                UI_CaiDan.ZaiRuCunDangDian();
            }
            //if (Game.GetKeyDown(KeyCode.F2))//集合
            if (HotKey.Is(HotKey.JiHe))
            {
                UI_CaiDan.JiHe();
            }
            //if (Game.GetKeyDown(KeyCode.F3))//重置物品  ///软趴趴跳过启动画面
            if (HotKey.Is(HotKey.ChongZhiWuPin))
            {
                UI_CaiDan.ChongZhiWuPin();
            }
            //if (Game.GetKeyDown(KeyCode.F4))///软趴趴 全体飞天
            if (HotKey.Is(HotKey.QuanYuanFeiTian))
            {
                if (NetGame.isServer || NetGame.isLocal)
                {
                    if (!UI_GongNeng.feitianxitong_KaiGuan)
                    {
                        UI_GongNeng.feitianxitong_KaiGuan = true;
                        UI_GongNeng.FeiTianXiTong();
                    }
                    UI_WanJia.allfeitian = !UI_WanJia.allfeitian;
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().feitian = UI_WanJia.allfeitian;
                        YxMod.SetFeiTian(Human.all[i]);
                        if (Human.all[i].GetExt().feitian)
                        {
                            Chat.TiShi(Human.all[i].player.host, "普通情况下是正常飞天。按住左键，W，空格，保持两秒，可进入超人状态。");
                        }
                    }
                    Chat.TiShi($"所有玩家 都 {(UI_WanJia.allfeitian ? "学会了" : "忘记了")} 飞天");
                }
                //Debug.Log("按了F4");
            }

            // F8自由视角   F9游戏截图
            //if (Game.GetKeyDown(KeyCode.F10))///软趴趴  全员闪现   ///我的 全员超人
            if (HotKey.Is(HotKey.QuanYuanChaoRen))
            {
                if (NetGame.isServer || NetGame.isLocal)
                {
                    if (!UI_GongNeng.feitianxitong_KaiGuan)
                    {
                        UI_GongNeng.feitianxitong_KaiGuan = true;
                        UI_GongNeng.FeiTianXiTong();
                    }

                    UI_WanJia.allchaoren = !UI_WanJia.allchaoren;
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().chaoren = UI_WanJia.allchaoren;
                    }
                    Chat.TiShi($"所有玩家 都 {(UI_WanJia.allchaoren ? "变成了 超人" : "恢复为人类")}");
                }
                //Debug.Log("按了F10");
            }
            //if (Game.GetKeyDown(KeyCode.F11))///软趴趴  全员三级跳    ///我的  全员闪现
            if (HotKey.Is(HotKey.QuanYuanShanXian))
            {
                if (NetGame.isServer || NetGame.isLocal)
                {
                    if (!UI_GongNeng.shanxianxitong_KaiGuan)
                    {
                        UI_GongNeng.shanxianxitong_KaiGuan = true;
                        UI_GongNeng.ShanXianXiTong();
                    }
                    UI_WanJia.allshanxian = !UI_WanJia.allshanxian;
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().shanxian = UI_WanJia.allshanxian;
                    }
                    Chat.TiShi($"所有玩家 都 {(UI_WanJia.allshanxian ? "学会了" : "忘记了")} 闪现");
                }
                //Debug.Log("按了F11");
            }
            if (Game.GetKeyDown(KeyCode.K))///软趴趴  控制物体
            {

            }
            //if (Game.GetKeyDown(KeyCode.PageUp))///上一关
            if (HotKey.Is(HotKey.ShangYiGuan))
            {
                UI_CaiDan.ShangYiGuan();
            }
            //if (Game.GetKeyDown(KeyCode.PageDown))///下一关
            if (HotKey.Is(HotKey.XiaYiGuan))
            {
                UI_CaiDan.XiaYiGuan();
            }


            //bool Alt = Game.GetKey(KeyCode.LeftAlt) || Game.GetKey(KeyCode.RightAlt);

            /////分身控制

            int num1 = HotKey.Is1(HotKey.KongZhiFenShen).num1;
            if (num1 > -1)
            {
                Local_Control(string.Concat(num1 + 1)); //控制分身
            }

            num1 = HotKey.Is1(HotKey.QieHuanFenShen).num1;
            if (num1 > -1)
            {
                Change_Local_Cam(string.Concat(num1 + 1));//切换主体
            }

            num1 = HotKey.Is1(HotKey.ZhiDingFeiTian).num1;//指定飞
            if (num1 > -1)
            {
                Human human = Human.all[num1];

                if (NetGame.isServer || NetGame.isLocal)
                {
                    if (!UI_GongNeng.feitianxitong_KaiGuan)
                    {
                        UI_GongNeng.feitianxitong_KaiGuan = true;
                        UI_GongNeng.FeiTianXiTong();
                    }
                    human.GetExt().feitian = !human.GetExt().feitian;
                    SetFeiTian(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().feitian ? "赋予" : "取消了")} {human.player.host.name} 飞天能力");
                    if (human.GetExt().feitian)
                    {
                        Chat.TiShi(human.player.host, "普通情况下是正常飞天。按住左键，W，空格，保持两秒，可进入超人状态。");
                    }

                }
                else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian))
                {
                    Chat.SendYxModMsgClient(Chat.YxModMsgStr("feitian"), Chat.GetHumanTargetToken(human));
                }
            }

            num1 = HotKey.Is1(HotKey.ZhiDingChaoRen).num1;//指定超人
            if (num1 > -1)
            {
                Human human = Human.all[num1];
                if (NetGame.isServer || NetGame.isLocal)
                {
                    if (!UI_GongNeng.feitianxitong_KaiGuan)
                    {
                        UI_GongNeng.feitianxitong_KaiGuan = true;
                        UI_GongNeng.FeiTianXiTong();
                    }

                    human.GetExt().chaoren = !human.GetExt().chaoren;
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().chaoren ? "赋予" : "取消了")} {human.player.host.name} 超人能力");

                }
                else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian))
                {
                    Chat.SendYxModMsgClient(Chat.YxModMsgStr("chaoren"), Chat.GetHumanTargetToken(human));
                }
            }
            num1 = HotKey.Is1(HotKey.ZhiDingShanXian).num1;//指定闪现
            if (num1 > -1)
            {
                Human human = Human.all[num1];
                if (NetGame.isServer || NetGame.isLocal)
                {
                    if (!UI_GongNeng.shanxianxitong_KaiGuan)
                    {
                        UI_GongNeng.shanxianxitong_KaiGuan = true;
                        UI_GongNeng.ShanXianXiTong();
                    }
                    human.GetExt().shanxian = !human.GetExt().shanxian;
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().shanxian ? "赋予" : "取消了")} {human.player.host.name} 闪现能力");

                }
                else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian))
                {
                    Chat.SendYxModMsgClient(Chat.YxModMsgStr("shanxian"), Chat.GetHumanTargetToken(human));
                }
            }

            ShuZi_Type chuanSongNumbers = HotKey.Is2(HotKey.ChuanSong);//传送
            num1 = chuanSongNumbers.num1;
            int num2 = chuanSongNumbers.num2;
            if (num1 > -1 && num2 > -1)
            {
                UI_ChuanSong.ChuanSongZhi(num1 + 1, num2);
            }

            ShuZi_Type xuanFuNumbers = HotKey.Is2(HotKey.XuanFu);//悬浮
            num1 = xuanFuNumbers.num1;
            num2 = xuanFuNumbers.num2;
            if (num1 > -1 && num2 > -1)
            {
                UI_XuanFu.XuanFuYu(num1 + 1, num2);
            }
            ShuZi_Type qianShouNumbers = HotKey.Is2(HotKey.QianShou);//牵手
            num1 = qianShouNumbers.num1;
            num2 = qianShouNumbers.num2;
            if (num1 > -1 && num2 > -1)
            {
                UI_QianShou.QianShou(num1 + 1, num2);
            }
            ShuZi_Type qinQinNumbers = HotKey.Is2(HotKey.QinQin);//亲亲
            num1 = qinQinNumbers.num1;
            num2 = qinQinNumbers.num2;
            if (num1 > -1 && num2 > -1)
            {
                UI_QinQin.QinQin(num1 + 1, num2);
            }
        }

        public static void ChuangJianFangJian()//快速创建房间
        {
            try
            {
                if (NetGame.isLocal)
                {
                    if (App.state == AppSate.Startup)
                    {
                        StartupExperienceController.instance.SkipStartupExperience(null);
                    }
                    Game.multiplayerLobbyLevel = Options.multiplayerLobbyLevelStore;
                    WorkshopRepository.instance.SetLobbyTitle(Game.multiplayerLobbyLevel);
                    NetGame.instance.transport.SetLobbyStatus(status: false);
                    RatingMenu.instance.LoadInit();
                    Dialogs.HideProgress();
                    App.instance.HostGame();
                    //Debug.Log("创建房间");
                    //Chat.TiShi(NetGame.instance.local , "快速创建房间");
                    //Custom_Messages(0u, ColorfulSpeek.colorshow("创建房间"), "");
                }
            }
            catch
            {
            }
        }

        public static void Add_Local_Player(string txt) //加分身
        {
            if (string.IsNullOrEmpty(txt))
            {
                return;
            }
            string[] array = txt.Split(new char[]
            {
                    ' '
            }, StringSplitOptions.RemoveEmptyEntries);
            if (array.Length != 1)
            {
                return;
            }
            int num = 0;
            if (!int.TryParse(array[0], out num))
            {
                return;
            }
            checked
            {
                if (!NetGame.instance.local.players.Count.Equals(0))
                {
                    //Shell.Print(string.Format("尝试添加{0}人，当前{1}人", num, NetGame.instance.local.players.Count));
                    //NetChat.Print(string.Format("尝试添加{0}人，当前{1}人", num, NetGame.instance.local.players.Count));
                    Chat.TiShi(NetGame.instance.local, $"尝试添加{num}人，当前{NetGame.instance.local.players.Count}人");
                    for (int i = 0; i < num; i++)
                    {
                        NetGame.instance.AddLocalPlayer();
                    }
                    return;
                }
                NetGame.instance.AddLocalPlayer();
                NetGame.instance.local.players[0].cameraController.gameCam.gameObject.SetActive(true);
                //Shell.Print(string.Format("尝试添加{0}人，当前玩家{1}人", num, NetGame.instance.local.players.Count));
                //NetChat.Print(string.Format("尝试添加{0}人，当前玩家{1}人", num, NetGame.instance.local.players.Count));
                Chat.TiShi(NetGame.instance.local, $"尝试添加{num}人，当前{NetGame.instance.local.players.Count}人");
            }
        }
        public static void Remove_Local_Player(string txt)//删除分身
        {
            if (NetGame.instance.local.players.Count < 2)
            {
                //NetChat.Print("分身数量为0,不能删除");
                Chat.TiShi(NetGame.instance.local, $"分身数量为0,不能删除");
                return;
            }
            checked
            {
                if (string.IsNullOrEmpty(txt))
                {
                    //NetChat.Print("正在全部删除!");
                    Chat.TiShi(NetGame.instance.local, $"正在全部删除!");
                    for (int i = 1; i < NetGame.instance.local.players.Count; i++)
                    {
                        try
                        {
                            NetGame.instance.RemoveLocalPlayer(NetGame.instance.local.players[i]);
                        }
                        catch
                        {
                        }
                    }
                    if (NetGame.instance.local.players.Count > 1)
                    {
                        Remove_Local_Player(txt);
                    }
                    NetGame.instance.local.players[0].cameraController.gameCam.gameObject.SetActive(true);
                    NetGame.instance.local.players[0].human.disableInput = false;
                    return;
                }
                string[] array = txt.Split(new char[]
                {
                        ' '
                }, StringSplitOptions.RemoveEmptyEntries);
                if (array.Length != 1)
                {
                    return;
                }
                int num = 0;
                if (!int.TryParse(array[0], out num))
                {
                    return;
                }
                if (num > NetGame.instance.local.players.Count)
                {
                    //NetChat.Print("超出本地玩家当前数量!当前玩家数量为" + NetGame.instance.local.players.Count);
                    Chat.TiShi(NetGame.instance.local, $"超出本地玩家当前数量!当前玩家数量为{NetGame.instance.local.players.Count}");
                    return;
                }
                int count = NetGame.instance.local.players.Count;
                for (int j = count - num; j < count; j++)
                {
                    NetGame.instance.RemoveLocalPlayer(NetGame.instance.local.players[j]);
                }
                if (NetGame.instance.local.players.Count != 0 && NetGame.instance.local.players.Count <= fenshen_cam + 1)
                {
                    NetGame.instance.local.players[0].cameraController.gameCam.gameObject.SetActive(true);
                    NetGame.instance.local.players[0].human.disableInput = false;
                }
                //("已经删除{0}人，当前玩家{1}人", num, NetGame.instance.local.players.Count));
                Chat.TiShi(NetGame.instance.local, $"已经删除{num}人，当前玩家{NetGame.instance.local.players.Count}人");
            }
        }
        public static void Change_Local_Cam(string txt)//切换分身
        {
            if (string.IsNullOrEmpty(txt))
            {
                return;
            }
            string[] array = txt.Split(new char[]
            {
                    ' '
            }, StringSplitOptions.RemoveEmptyEntries);
            if (array.Length != 1)
            {
                return;
            }
            int num = 0;
            if (!int.TryParse(array[0], out num))
            {
                return;
            }
            checked
            {
                if (num > 0 && num <= NetGame.instance.local.players.Count)
                {
                    if (NetGame.instance.local.players.Count >= num)
                    {
                        num--;
                        NetGame.instance.local.players[fenshen_cam].cameraController.gameCam.gameObject.SetActive(false);
                        //NetGame.instance.local.players[fenshen_cam].human.disableInput = true;
                        fenshen_cam = num;
                        NetGame.instance.local.players[num].cameraController.gameCam.gameObject.SetActive(true);
                        //NetGame.instance.local.players[num].human.disableInput = false;
                        //(" 转移主体到{0}号", num + 1)));
                        Chat.TiShi(NetGame.instance.local, $"转移主体到{num + 1}号分身");
                    }
                    return;
                }
                //("玩家编号错误!当前本地玩家总数", NetGame.instance.local.players.Count)));
                Chat.TiShi(NetGame.instance.local, $"分身编号错误!当前本地玩家总数{NetGame.instance.local.players.Count}");
            }
        }
        public static void Local_Control(string txt)
        {
            checked
            {
                if (!string.IsNullOrEmpty(txt))
                {
                    string[] array = txt.Split(new char[]
                    {
                            ' '
                    }, StringSplitOptions.RemoveEmptyEntries);
                    if (array.Length != 1)
                    {
                        //NetChat.Print(ColorfulSpeek.colorshow("格式错误!"));
                        Chat.TiShi(NetGame.instance.local, $"格式错误!");
                        return;
                    }
                    int num = 0;
                    if (!int.TryParse(array[0], out num))
                    {
                        //NetChat.Print(ColorfulSpeek.colorshow("格式错误!"));
                        Chat.TiShi(NetGame.instance.local, $"格式错误!");
                        return;
                    }
                    if (num < 0 || num > NetGame.instance.local.players.Count)
                    {
                        //NetChat.Print(ColorfulSpeek.colorshow(Host_Func.A_0加A_1("错误玩家编号!当前玩家总数", NetGame.instance.local.players.Count)));
                        Chat.TiShi(NetGame.instance.local, $"分身编号错误!当前本地玩家总数{NetGame.instance.local.players.Count}");
                        return;
                    }
                    num--;
                    if (NetGame.instance.local.players[num].human.disableInput)
                    {
                        NetGame.instance.local.players[num].human.disableInput = false;
                        //NetChat.Print(ColorfulSpeek.colorshow(("{0}号玩家已恢复控制!", num + 1)));
                        Chat.TiShi(NetGame.instance.local, $"{num + 1}号分身已被控制!");
                        return;
                    }
                    NetGame.instance.local.players[num].human.disableInput = true;
                    //NetChat.Print(ColorfulSpeek.colorshow(("{0}号分身已取消控制!", num + 1)));
                    Chat.TiShi(NetGame.instance.local, $"{num + 1}号分身已取消控制!");
                    return;
                }
                else
                {
                    bool flag = false;
                    for (int i = NetGame.instance.local.players.Count - 1; i >= 0; i--)
                    {
                        if (NetGame.instance.local.players[i].human.disableInput)
                        {
                            flag = true;
                        }
                    }
                    if (!flag)
                    {
                        for (int j = NetGame.instance.local.players.Count - 1; j >= 0; j--)
                        {
                            NetGame.instance.local.players[j].human.disableInput = true;
                            //NetChat.Print(ColorfulSpeek.colorshow("已取消所有分身控制!"));
                            Chat.TiShi(NetGame.instance.local, $"取消所有分身控制!");
                        }
                        return;
                    }
                    for (int k = NetGame.instance.local.players.Count - 1; k >= 0; k--)
                    {
                        NetGame.instance.local.players[k].human.disableInput = false;
                        //NetChat.Print(ColorfulSpeek.colorshow("已还原所有分身控制!"));
                        Chat.TiShi(NetGame.instance.local, $"控制所有分身!");
                    }
                    return;
                }
            }
        }//分身控制
        public static void ShangYiGuan()
        {
            int result = Game.instance.currentCheckpointNumber - 1;
            result = result >= 0 ? result : 0;
            if (GameSave.ProgressMoreOrEqual(Game.instance.currentLevelNumber, result) || Game.instance.workshopLevel != null)
            {
                Game.instance.RestartCheckpoint(result, 0);
            }
            //try
            //{
            //    int num2 = Game.instance.currentCheckpointNumber - 1;
            //    Game.instance.RestartCheckpoint(num2, 0);
            //    Shell.Print($"loading checkpoint {num2}");
            //}
            //catch
            //{
            //}
        }
        public static void XiaYiGuan()
        {
            int result = Game.instance.currentCheckpointNumber + 1;
            //Game.currentLevel.checkpoints.Length - 1
            result = result <= Game.currentLevel.checkpoints.Length - 1 ? result : Game.currentLevel.checkpoints.Length - 1;
            if (GameSave.ProgressMoreOrEqual(Game.instance.currentLevelNumber, result) || Game.instance.workshopLevel != null)
            {
                Game.instance.RestartCheckpoint(result, 0);
            }
            //try
            //{
            //    int num2 = Game.instance.currentCheckpointNumber + 1;
            //    Game.instance.RestartCheckpoint(num2, 0);
            //    Shell.Print($"loading checkpoint {num2}");
            //}
            //catch
            //{
            //}
        }
        public static void ChongZhiWuPin()
        {
            if (Game.currentLevel.respawnLocked)
            {
                return;
            }
            Game.instance.currentCheckpointNumber = Mathf.Min(Game.instance.currentCheckpointNumber, Game.currentLevel.checkpoints.Length - 1);
            //Game.instance.currentCheckpointSubObjectives = Game.instance.currentCheckpointSubObjectives;
            if (Game.currentLevel.prerespawn != null)
            {
                Game.currentLevel.prerespawn(Game.instance.currentCheckpointNumber, false);
            }
            Game.currentLevel.Reset(Game.instance.currentCheckpointNumber, Game.instance.currentCheckpointSubObjectives);
            if (NetGame.isServer || NetGame.isLocal)
            {
                NetSceneManager.ResetLevel(Game.instance.currentCheckpointNumber, Game.instance.currentCheckpointSubObjectives);
            }
            Game.currentLevel.BeginLevel();
            Game.instance.CheckpointLoaded(Game.instance.currentCheckpointNumber);
            SignalManager.EndReset();
            Game.currentLevel.PostEndReset(Game.instance.currentCheckpointNumber);

        }
        public static void BanShen(Human human)//半身不遂
        {
            if (human == null)
            {
                return;
            }
            if (human.GetExt().banshen)
            {
                //human.grabManager.grabbedObjects.Add(Human.all[1].gameObject);
                human.ragdoll.partLeftHand.sensor.grabObject = null;
                human.ragdoll.partLeftHand.sensor.grabObject = human.ragdoll.partRightHand.sensor.gameObject;
            }
            else
            {
                human.ragdoll.partLeftHand.sensor.grabObject = null;
            }
        }
        public static void QuXiaoBanShen(Human human)
        {
            if (human == null)
            {
                return;
            }
            if (human.GetExt().banshen && human.ragdoll.partLeftHand.sensor.grabObject != human.ragdoll.partRightHand.sensor.gameObject)
            {
                human.GetExt().banshen = false;
            }
        }

        public static void WuJiaSi_Fun(Human human)//无假死
        {
            if (human == null)
            {
                return;
            }
            if (!UI_GongNeng.wujiasi_KaiGuan)
            {
                return;
            }
            //Debug.Log(human.state);
            if (human.GetExt().wujiasi)
            {
                if (human.state == HumanState.Dead || human.state == HumanState.Spawning || human.state == HumanState.Unconscious)
                {
                    //Debug.Log("222");
                    human.state = HumanState.Idle;
                }
            }
        }
        public static void Up(Human human)
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.up_KaiGuan)
            {
                Chat.TiShi(human.player.host, "up系统已关闭");
                return;
            }
            human.SetPosition(human.transform.position + 3f * Vector3.up);
            for (int i = 0; i < human.rigidbodies.Length; i++)
            {
                Rigidbody rigidbody = human.rigidbodies[i];
                if (rigidbody == null)
                {
                    continue;
                }

                Vector3 velocity = rigidbody.velocity;
                if (velocity.y < 0f)
                {
                    rigidbody.velocity = new Vector3(velocity.x, 0f, velocity.z);
                }
            }
            //Chat.TiShi($"玩家 {human.player.host.name} 向上跳了3米");

        }
        public static void Ifg(Human human)
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.ifg_KaiGuan)
            {
                Chat.TiShi(human.player.host, "ifg系统已关闭");
                return;
            }

            for (int i = 0; i < human.rigidbodies.Length; i++)
            {
                human.rigidbodies[i].useGravity = !human.rigidbodies[i].useGravity;
            }
        }
        //public static void JiHe(Human human)//全体集合至
        //{
        //    for (int i = 0; i < Human.all.Count; i++)
        //    {
        //        if (Human.all[i] != human)
        //        {
        //            Human.all[i].SetPosition(human.transform.position + new Vector3(0f, (float)i+1, 0f));
        //        }
        //    }
        //}
        public static void DiShu(Human human)
        {
            if (human.GetExt().dishu)
            {
                for (int i = 0; i < human.rigidbodies.Length; i++)
                {
                    human.rigidbodies[i].detectCollisions = false;
                }
                human.ragdoll.partHead.rigidbody.detectCollisions = true;
                //human.SetPosition(human.transform.position - Vector3.up * 0.99F);

                return;
            }
            human.SetPosition(human.transform.position + Vector3.up * 1.3f);
            for (int i = 0; i < human.rigidbodies.Length; i++)
            {
                human.rigidbodies[i].detectCollisions = true;
            }

        }

        public static void DiShu(Human human, bool KaiGuan)
        {
            human.GetExt().dishu = KaiGuan;
            if (KaiGuan)
            {
                //human.SetPosition(human.transform.position - Vector3.up * 0.99F);
                for (int i = 0; i < human.rigidbodies.Length; i++)
                {
                    human.rigidbodies[i].detectCollisions = false;
                }
                human.ragdoll.partHead.rigidbody.detectCollisions = true;

            }
            else
            {
                human.SetPosition(human.transform.position + Vector3.up * 1.3f);
                for (int i = 0; i < human.rigidbodies.Length; i++)
                {
                    human.rigidbodies[i].detectCollisions = true;
                }

            }
        }

        public static void JiHe(Human centerHuman)
        {
            int count = Human.all.Count;
            float angleIncrement = 360f / count; // 计算每个单位的角度增量

            // 临时保护独立计时，不改原有无碰撞开关；重复召集延长到本次结束后。
            float noCollisionUntil = Time.time + 3f;
            foreach (Human human in Human.all)
            {
                human.GetExt().gatherNoCollisionUntil = noCollisionUntil;
            }

            for (int i = 0; i < count; i++)
            {
                Human currentHuman = Human.all[i];
                WuPengZhuang_Fun(currentHuman);

                if (currentHuman != centerHuman)
                {
                    // 计算当前位置的角度
                    float angle = i * angleIncrement;

                    // 将角度转换为弧度
                    float radians = angle * Mathf.Deg2Rad;

                    // 计算新的位置（以centerHuman为中心）
                    Vector3 newPosition = centerHuman.transform.position +
                                          new Vector3(Mathf.Cos(radians), 0.2f, Mathf.Sin(radians)) * 0.5f;

                    // 设置新位置
                    //currentHuman.SetPosition(newPosition);
                    currentHuman.StartCoroutine(SmoothMove(currentHuman, newPosition, 0.3f));
                }
            }
        }

        public static void WuPengZhuang_Fun(Human human)//无碰撞
        {
            if (human == null)
            {
                return;
            }
            if (!UI_GongNeng.wupengzhuang_KaiGuan)
            {
                human.GetExt().wupengzhuang = false;
                //return;
            }

            foreach (Human human2 in Human.all)
            {
                if (human2 != human)
                {
                    if (human.GetExt().wupengzhuang || human2.GetExt().wupengzhuang ||
                        Time.time < human.GetExt().gatherNoCollisionUntil ||
                        Time.time < human2.GetExt().gatherNoCollisionUntil)
                    {
                        IgnoreCollision.Ignore(human.transform, human2.transform);
                    }
                    else
                    {
                        IgnoreCollision.Unignore(human.transform, human2.transform);
                    }
                }
            }
        }
        public static void ZuoXia_Fun(Human human)//坐下
        {

            if (human.GetExt().zuoxia)
            {
                human.GetExt().zuoxiaTime -= Time.fixedDeltaTime;

                //human.onGround = true;
                human.jump = false;
                Vector3 b = Quaternion.Euler(0f, 0f, 0f) * Vector3.down;
                human.ragdoll.partHips.rigidbody.AddForce(b * 1500f * 1f, ForceMode.Force);


                if (human.GetExt().zuoxiaTime <= 0f)
                {
                    human.GetExt().zuoxia = false;
                    human.GetExt().yizuoxia = false;
                    human.ragdoll.partBall.collider.enabled = true;
                    human.GetExt().zuoxiaTime = 0f;
                }
            }
        }
        public static void ZuoXia(Human human, bool guixia = false)
        {
            var ext = HumanStateExtHelper.GetExt(human);
            ext.zuoxiaTime = 0.1f;////坐下的时间  3秒
            ext.zuoxia = true;
            human.state = HumanState.Idle;
            human.ragdoll.partBall.collider.enabled = false;
            if (!ext.yizuoxia)
            {
                ext.yizuoxia = true;

                Vector3 a = Quaternion.Euler(0f, human.controls.cameraYawAngle, 0f) * Vector3.forward;
                //human.ragdoll.partLeftThigh.rigidbody.AddForce(a * 1000f * 0.1f, ForceMode.Force);
                //human.ragdoll.partRightThigh.rigidbody.AddForce(a * 1000f * 0.1f, ForceMode.Force);
                //human.ragdoll.partLeftLeg.rigidbody.AddForce(a * 1000f * 0.2f, ForceMode.Force);
                //human.ragdoll.partRightLeg.rigidbody.AddForce(a * 1000f * 0.2f, ForceMode.Force);

                human.ragdoll.partLeftFoot.rigidbody.AddForce(a * 1000f * 2f * (guixia ? -1 : 1), ForceMode.Force);//Impulse
                human.ragdoll.partRightFoot.rigidbody.AddForce(a * 1000f * 2f * (guixia ? -1 : 1), ForceMode.Force);

                human.ragdoll.partHips.rigidbody.AddForce(a * 1000f * -4f * (guixia ? -1 : 1), ForceMode.Force);
            }

            //human.onGround = true;
            human.jump = false;
            Vector3 b = Quaternion.Euler(0f, 0f, 0f) * Vector3.down;
            human.ragdoll.partHips.rigidbody.AddForce(b * 1500f * 1f, ForceMode.Force);

        }
        public static void YiZiMa(Human human)
        {
            //human.yizima=!human.yizima;
            //if(human.yizima)
            //{
            human.GetExt().yizima = true;
            human.ragdoll.partBall.collider.enabled = false;
            //return;
            //}
            //human.ragdoll.partBall.collider.enabled = true;
        }
        public static void YiZiMa_Fun(Human human)
        {
            if (human.GetExt().yizima)
            {
                Vector3 forwardDirection = human.ragdoll.partHead.transform.right;//右
                Vector3 forwardDirection2 = human.ragdoll.partHead.transform.forward;//前

                human.ragdoll.partLeftHand.rigidbody.SafeAddForce(-forwardDirection * 1000f);
                human.ragdoll.partRightHand.rigidbody.SafeAddForce(forwardDirection * 1000f);

                human.ragdoll.partLeftFoot.rigidbody.SafeAddForce(-forwardDirection2 * 1500f);
                human.ragdoll.partRightFoot.rigidbody.SafeAddForce(forwardDirection2 * 1500f);


                human.GetExt().yizima = false;
                human.ragdoll.partBall.collider.enabled = true;
                //human.ragdoll.partBall.collider.enabled = true;
                //human.ragdoll.partHips .rigidbody.SafeAddForce(-human.ragdoll.partHead.transform.up * 1500f);
            }
        }

        public static void NinjaRunPose(Human human)
        {
            human.GetExt().ninjarun = true;
            human.ragdoll.partBall.collider.enabled = false;
        }

        public static void NinjaRunPose_Fun(Human human)
        {
            if (!human.GetExt().ninjarun) return;

            // 使用摄像机方向作为前进基准
            float cameraYaw = human.controls.cameraYawAngle;
            Vector3 forward = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward;
            Vector3 up = Vector3.up;

            // 姿态参数 - 控制忍者跑的前倾/后摆姿势
            float bodyForce = 900f;  // 身体力量
            float headForce = 650f;  // 头部力量
            float armForce = 350f;   // 手臂力量

            // 1. 胸部前倾 (100%向前 + 20%向下)
            human.ragdoll.partChest.rigidbody.AddForce(
                forward * bodyForce * 1.0f +
                up * bodyForce * -0.2f,
                ForceMode.Force
            );

            // 2. 头部前倾
            human.ragdoll.partHead.rigidbody.AddForce(
                forward * headForce * 0.8f +
                up * headForce * -0.1f,
                ForceMode.Force
            );

            // 3. 手臂后摆+抬高 (50%向后 + 50%向上)
            Vector3 armDirection =
                (-forward * 0.5f) +
                (up * 0.5f);

            human.ragdoll.partLeftHand.rigidbody.AddForce(armDirection * armForce, ForceMode.Force);
            human.ragdoll.partRightHand.rigidbody.AddForce(armDirection * armForce, ForceMode.Force);

            // 4. 髋部平衡。默认保留旧版 Y7 加速；关闭开关后完全抵消前进力。
            // 胸向前: bodyForce * 1.0, 头向前: headForce * 0.8, 手臂向后: armForce * (-0.5) * 2
            float balancedHipBackForce = bodyForce * 1.0f + headForce * 0.8f + armForce * (-0.5f) * 2f;
            float hipBackForce = UI_GongNeng.y7jiasu_KaiGuan ? bodyForce * 0.45f : balancedHipBackForce;
            human.ragdoll.partHips.rigidbody.AddForce(
                -forward * hipBackForce +
                up * bodyForce * -0.25f,
                ForceMode.Force
            );

            // 一次性执行后关闭状态
            human.GetExt().ninjarun = false;
            human.ragdoll.partBall.collider.enabled = true;
        }
        public static void FanChiBang(Human human)
        {
            var ext = human.GetExt();
            ext.fanchibang = true;
        }

        public static void FanChiBang_Fun(Human human)
        {
            var ext = human.GetExt();
            if (!ext.fanchibang) return;

            Vector3 left = Quaternion.Euler(human.controls.targetPitchAngle, human.controls.targetYawAngle, 0f) * Vector3.left;
            Vector3 right = Quaternion.Euler(human.controls.targetPitchAngle, human.controls.targetYawAngle, 0f) * Vector3.right;

            human.ragdoll.partLeftArm.rigidbody.velocity = Vector3.zero;
            human.ragdoll.partRightArm.rigidbody.velocity = Vector3.zero;
            human.ragdoll.partHead.rigidbody.velocity = Vector3.zero;
            human.ragdoll.partChest.rigidbody.velocity = Vector3.zero;
            human.ragdoll.partWaist.rigidbody.velocity = Vector3.zero;
            human.ragdoll.partHips.rigidbody.velocity = Vector3.zero;

            if (ext.baibiTime < 0.8f)
            {
                ext.baibiTime += Time.deltaTime;
                if (ext.baibiTime > 0.3f)
                {
                    human.ragdoll.partLeftHand.rigidbody.AddForce(left * 400f * ext.baibiTime);
                    human.ragdoll.partRightHand.rigidbody.AddForce(right * 400f * ext.baibiTime);
                    human.ragdoll.partLeftForearm.rigidbody.AddForce(left * 500f * ext.baibiTime);
                    human.ragdoll.partRightForearm.rigidbody.AddForce(right * 500f * ext.baibiTime);
                    human.ragdoll.partLeftHand.rigidbody.AddForce(left * 50f * ext.baibiTime);
                    human.ragdoll.partRightHand.rigidbody.AddForce(right * 50f * ext.baibiTime);
                    human.ragdoll.partLeftForearm.rigidbody.AddForce(left * 80f * ext.baibiTime);
                    human.ragdoll.partRightForearm.rigidbody.AddForce(right * 80f * ext.baibiTime);
                }

                human.ragdoll.partLeftArm.rigidbody.AddForce(Vector3.up * 200f);
                human.ragdoll.partRightArm.rigidbody.AddForce(Vector3.up * 200f);
                human.ragdoll.partHead.rigidbody.AddForce(Vector3.up * 180f);
                human.ragdoll.partChest.rigidbody.AddForce(Vector3.up * 180f);
                human.ragdoll.partWaist.rigidbody.AddForce(Vector3.up * 180f);
                human.ragdoll.partHips.rigidbody.AddForce(Vector3.up * 180f);
            }
            else
            {
                human.ragdoll.partLeftArm.rigidbody.AddForce(Vector3.up * 160f);
                human.ragdoll.partRightArm.rigidbody.AddForce(Vector3.up * 160f);
                human.ragdoll.partHead.rigidbody.AddForce(Vector3.up * 150f);
                human.ragdoll.partChest.rigidbody.AddForce(Vector3.up * 150f);
                human.ragdoll.partWaist.rigidbody.AddForce(Vector3.up * 150f);
                human.ragdoll.partHips.rigidbody.AddForce(Vector3.up * 150f);
                ext.baibiTime = 0f;
            }

            if (human.state == HumanState.Spawning || human.state == HumanState.Unconscious)
            {
                human.state = HumanState.Idle;
            }
        }

        public static void EndFanChiBang(Human human)
        {
            var ext = human.GetExt();
            ext.fanchibang = false;
            human.ragdoll.partBall.collider.enabled = true;
            ext.baibiTime = 0f;
        }

        public static void QianXing(Human human)
        {
            Vector3 forward = Quaternion.Euler(0f, human.controls.cameraYawAngle, 0f) * Vector3.forward;
            Vector3 back = Quaternion.Euler(0f, human.controls.cameraYawAngle, 0f) * Vector3.back;

            human.rigidbodies[6].AddForce(forward * 850f);
            human.rigidbodies[7].AddForce(forward * 550f);
            human.rigidbodies[11].AddForce(forward * 500f);
            human.rigidbodies[8].AddForce(forward * 500f);
            human.rigidbodies[2].AddForce(back * 200f);
            human.rigidbodies[14].AddForce(back * 200f);
            human.rigidbodies[3].AddForce(back * 150f);
            human.rigidbodies[15].AddForce(back * 150f);
            human.rigidbodies[4].AddForce(back * 150f);
            human.rigidbodies[16].AddForce(back * 150f);
            human.rigidbodies[9].AddForce(back * 400f);
            human.rigidbodies[12].AddForce(back * 400f);
            human.rigidbodies[10].AddForce(back * 300f);
            human.rigidbodies[13].AddForce(back * 300f);

            if (human.state == HumanState.Spawning || human.state == HumanState.Unconscious)
            {
                human.state = HumanState.Idle;
            }
        }
        public static void FanChiBangY8(Human human)
        {
            var ext = human.GetExt();
            ext.fanchibangY8 = true;

            // 把头固定在空中
            var head = human.ragdoll.partHead.rigidbody;
            head.useGravity = false;
            head.velocity = Vector3.zero;
            head.isKinematic = true;

            // ✅ 手臂不使用重力，保持扇动顺畅
            human.ragdoll.partLeftArm.rigidbody.useGravity = false;
            human.ragdoll.partLeftForearm.rigidbody.useGravity = false;
            human.ragdoll.partLeftHand.rigidbody.useGravity = false;

            human.ragdoll.partRightArm.rigidbody.useGravity = false;
            human.ragdoll.partRightForearm.rigidbody.useGravity = false;
            human.ragdoll.partRightHand.rigidbody.useGravity = false;
        }

        public static void FanChiBangY8_Fun(Human human)
        {
            var ext = human.GetExt();
            if (!ext.fanchibangY8) return;

            // ✅ 手臂扇动逻辑（不变）
            float angle = Mathf.Sin(Time.time * 8f) * 45f;
            Vector3 axis = Camera.main.transform.forward;
            Quaternion leftRot = Quaternion.AngleAxis(angle, axis);
            Quaternion rightRot = Quaternion.AngleAxis(-angle, axis);

            human.ragdoll.partLeftArm.rigidbody.MoveRotation(leftRot);
            human.ragdoll.partLeftForearm.rigidbody.MoveRotation(leftRot);
            human.ragdoll.partLeftHand.rigidbody.MoveRotation(leftRot);

            human.ragdoll.partRightArm.rigidbody.MoveRotation(rightRot);
            human.ragdoll.partRightForearm.rigidbody.MoveRotation(rightRot);
            human.ragdoll.partRightHand.rigidbody.MoveRotation(rightRot);

            // ✅ 让头自然“向后倒”
            // 添加一个向后小力，模拟后仰
            var head = human.ragdoll.partHead.rigidbody;
            Vector3 back = -Camera.main.transform.forward;
            head.AddForce(back * 50f);
        }

        public static void EndFanChiBangY8(Human human)
        {
            var ext = human.GetExt();
            ext.fanchibangY8 = false;

            // ✅ 恢复头部状态
            var head = human.ragdoll.partHead.rigidbody;
            head.isKinematic = false;
            head.useGravity = true;

            // ✅ 恢复手臂重力
            human.ragdoll.partLeftArm.rigidbody.useGravity = true;
            human.ragdoll.partLeftForearm.rigidbody.useGravity = true;
            human.ragdoll.partLeftHand.rigidbody.useGravity = true;

            human.ragdoll.partRightArm.rigidbody.useGravity = true;
            human.ragdoll.partRightForearm.rigidbody.useGravity = true;
            human.ragdoll.partRightHand.rigidbody.useGravity = true;
        }
        public static void NaoSiNi(Human human)
        {

            human.GetExt().naosini = true;

            //// 禁用左右臂重力
            // 右臂
            human.ragdoll.partRightHand.rigidbody.useGravity = false;
            human.ragdoll.partRightForearm.rigidbody.useGravity = false;
            human.ragdoll.partRightArm.rigidbody.useGravity = false;
            // 左臂
            human.ragdoll.partLeftHand.rigidbody.useGravity = false;
            human.ragdoll.partLeftForearm.rigidbody.useGravity = false;
            human.ragdoll.partLeftArm.rigidbody.useGravity = false;
        }
        public static void NaoSiNi_Fun(Human human)//Y9动作：挠死你
        {
            if (!human.GetExt().naosini) return;

            human.GetExt().naosini_zhuanquanTime += Time.deltaTime;
            float angle = -human.GetExt().naosini_zhuanquanTime * 8; // 右臂旋转角度（负号控制初始方向）
            float leftAngle = angle + Mathf.PI; // 左臂角度：与右臂相差180度（π弧度），实现反向

            //// 基础方向参考
            //Vector3 up = human.ragdoll.partHead.transform.up;
            ////Vector3 forward = human.ragdoll.partHead.transform.forward;
            //Vector3 forward = NetGame.instance.local.players[0].cameraController.gameCam.transform.forward;
            //Vector3 rightDir = NetGame.instance.local.players[0].cameraController.gameCam.transform.right; // 相机右侧方向（水平）
            // 使用摄像机方向作为前进基准
            float cameraYaw = human.controls.cameraYawAngle;
            Vector3 forward = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.forward;
            Vector3 rightDir = Quaternion.Euler(0f, cameraYaw, 0f) * Vector3.right; // 相机右侧方向（水平）
            Vector3 up = Vector3.up;

            // 圆心：右肩向右0.5米，左肩向左0.5米（基于相机水平方向）
            Vector3 rightShoulderPos = human.ragdoll.partRightArm.rigidbody.worldCenterOfMass + rightDir * 0.5f; // 右移0.5米
            Vector3 leftShoulderPos = human.ragdoll.partLeftArm.rigidbody.worldCenterOfMass - rightDir * 0.5f;   // 左移0.5米（-rightDir即左侧）


            float armLength = 1f; // 手臂长度（半径）


            // ===== 右臂转圈（原逻辑）=====
            Vector3 rightHandTargetPos = rightShoulderPos +
                                       forward * Mathf.Cos(angle) * armLength +
                                       up * Mathf.Sin(angle) * armLength;

            Vector3 rightToTarget = rightHandTargetPos - human.ragdoll.partRightHand.rigidbody.worldCenterOfMass;
            float forceMagnitude = 300f;
            human.ragdoll.partRightHand.rigidbody.SafeAddForce(rightToTarget.normalized * forceMagnitude);
            human.ragdoll.partRightHand.rigidbody.MoveRotation(Quaternion.LookRotation(forward, up));


            // ===== 左臂转圈（反向逻辑）=====
            Vector3 leftHandTargetPos = leftShoulderPos +
                                      forward * Mathf.Cos(leftAngle) * armLength + // 使用leftAngle实现反向
                                      up * Mathf.Sin(leftAngle) * armLength;

            Vector3 leftToTarget = leftHandTargetPos - human.ragdoll.partLeftHand.rigidbody.worldCenterOfMass;
            human.ragdoll.partLeftHand.rigidbody.SafeAddForce(leftToTarget.normalized * forceMagnitude);
            human.ragdoll.partLeftHand.rigidbody.MoveRotation(Quaternion.LookRotation(-forward, up)); // 左手朝向微调

        }
        public static void EndNaoSiNi(Human human)
        {
            human.GetExt().naosini = false;
            // 重置状态（恢复重力）
            human.GetExt().naosini_zhuanquanTime = 0f;
            // 右臂
            human.ragdoll.partRightHand.rigidbody.useGravity = true;
            human.ragdoll.partRightForearm.rigidbody.useGravity = true;
            human.ragdoll.partRightArm.rigidbody.useGravity = true;
            // 左臂
            human.ragdoll.partLeftHand.rigidbody.useGravity = true;
            human.ragdoll.partLeftForearm.rigidbody.useGravity = true;
            human.ragdoll.partLeftArm.rigidbody.useGravity = true;
        }


        public static void TiTui(Human human)
        {
            if (!human.GetExt().yititui)
            {
                human.GetExt().yititui = true;
                human.GetExt().titui = true;
                Vector3 forward = Quaternion.Euler(0f, human.controls.cameraYawAngle, 0f) * Vector3.forward;
                Vector3 right = Quaternion.Euler(0f, human.controls.cameraYawAngle, 0f) * Vector3.right;
                //human.ragdoll.partLeftThigh.rigidbody.AddForce(forward * 1000f * 1f, ForceMode.Force);//Impulse
                //human.ragdoll.partLeftLeg.rigidbody.AddForce(forward * 1000f * 5f, ForceMode.Force);//Impulse
                human.ragdoll.partLeftFoot.rigidbody.AddForce(forward * 1000f * 16f, ForceMode.Force);//Impulse
                human.ragdoll.partHips.rigidbody.AddForce(right * 1000f * 16f, ForceMode.Force);
                human.ragdoll.partHips.rigidbody.AddForce(right * 1000f * -16f, ForceMode.Force);
                human.ragdoll.partHips.rigidbody.AddForce(forward * 1000f * -10f, ForceMode.Force);
            }
        }
        public static void JiFei_Fun(Human human)//踢到
        {


            if (!human.GetExt().titui || human == null)
            {
                //Debug.Log($"{human.titui}");
                return;
            }
            if (!UI_GongNeng.jifeixitong_KaiGuan)
            {
                //Chat.TiShi(human.player.host, "Y键击飞系统已关闭");
                return;
            }
            foreach (Rigidbody rigidbody in UnityEngine.Object.FindObjectsOfType(Type.GetTypeFromHandle(typeof(Rigidbody).TypeHandle)))
            {
                JiFei(human, rigidbody);
            }
            human.GetExt().titui = false;

        }
        private static void JiFei(Human human, Rigidbody targetRigidbody)
        {

            // 获取踢腿部位的碰撞器
            Collider thighCollider = human.ragdoll.partLeftThigh.collider;
            Collider LegCollider = human.ragdoll.partLeftLeg.collider;
            Collider footCollider = human.ragdoll.partLeftFoot.collider;

            if (footCollider == null)
            {
                return;
            }

            // 获取目标刚体的所有碰撞器
            Collider[] targetColliders = targetRigidbody.GetComponents<Collider>();

            foreach (Collider targetCollider in targetColliders)
            {
                if (targetCollider.transform.name == "LightWoodMechLargeCatapult1")
                {
                    return;
                }
                // 检测踢腿部位的碰撞器是否与目标刚体的碰撞器相交
                if (thighCollider.bounds.Intersects(targetCollider.bounds) || LegCollider.bounds.Intersects(targetCollider.bounds) || footCollider.bounds.Intersects(targetCollider.bounds))
                {
                    // 如果碰撞器相交，执行踢击操作
                    Human componentInParent = targetCollider.GetComponentInParent<Human>();
                    if (componentInParent != null)
                    {
                        if (componentInParent != human)
                        {

                            for (int j = 0; j < componentInParent.rigidbodies.Length; j++)
                            {
                                //componentInParent.ragdoll.partBall.rigidbody.AddForce(targetRigidbody.mass * (human.ragdoll.partHead.transform.forward * 100f + Vector3.up * 50f) * 16.5f / 1, ForceMode.Impulse);
                                componentInParent.rigidbodies[j].AddForce(componentInParent.rigidbodies[j].mass * (human.ragdoll.partHead.transform.forward * 10f + Vector3.up * 5f) * 16.5f / componentInParent.rigidbodies.Length, ForceMode.Impulse);
                            }
                            //Debug.Log($"{targetCollider.transform.name}");
                            break;
                        }
                    }
                    else
                    {
                        //targetRigidbody = targetRigidbody.GetComponentInParent<Rigidbody>();
                        targetRigidbody.AddForce(targetRigidbody.mass * (human.ragdoll.partHead.transform.forward * 10f + Vector3.up * 5f) * 2f, ForceMode.Impulse);
                        //Debug.Log($"{targetCollider.transform.name}");
                        break;
                    }
                }
            }
        }
        public static void enThrowing(Human human, bool flag)//去掉各个部位的碰撞器
        {
            human.ragdoll.partHead.collider.enabled = flag;
            human.ragdoll.partChest.collider.enabled = flag;
            human.ragdoll.partWaist.collider.enabled = flag;
            human.ragdoll.partLeftArm.collider.enabled = flag;
            human.ragdoll.partLeftForearm.collider.enabled = flag;
            human.ragdoll.partLeftHand.collider.enabled = flag;
            human.ragdoll.partLeftThigh.collider.enabled = flag;
            human.ragdoll.partLeftLeg.collider.enabled = flag;
            human.ragdoll.partLeftFoot.collider.enabled = flag;
            human.ragdoll.partRightArm.collider.enabled = flag;
            human.ragdoll.partRightForearm.collider.enabled = flag;
            human.ragdoll.partRightHand.collider.enabled = flag;
            human.ragdoll.partRightThigh.collider.enabled = flag;
            human.ragdoll.partRightLeg.collider.enabled = flag;
            human.ragdoll.partRightFoot.collider.enabled = flag;
            human.ragdoll.partBall.collider.enabled = flag;
            human.ragdoll.partHips.collider.enabled = flag;
            Collider[] componentsInChildren = human.GetComponentsInChildren<Collider>();
            for (int i = 0; i < componentsInChildren.Length; i++)
            {
                if (componentsInChildren[i].name.Equals("LeftHip"))
                {
                    componentsInChildren[i].enabled = flag;
                }
                if (componentsInChildren[i].name.Equals("RightHip"))
                {
                    componentsInChildren[i].enabled = flag;
                }
            }
        }
        public static void GuaJian_Fun(Human human)
        {
            if (human == null)
            { return; }

            if (!UI_GongNeng.guajianxitong_KaiGuan)
            {
                if (human.GetExt().ntp || human.GetExt().ntp_human != null)
                {
                    human.GetExt().ntp = false;

                    foreach (Rigidbody rigidbody in human.rigidbodies)
                    {
                        rigidbody.position += new Vector3(0f, 1f, 0f);
                    }
                    human.GetExt().ntp_Offset = Vector3.zero;
                    human.GetExt().ntp_FormationOffset = Vector3.zero;
                    human.GetExt().ntp_UseFormationOffset = false;
                    human.GetExt().ntp_human = null;
                    enThrowing(human, true);
                }
                return;
            }

            if (human.GetExt().ntp)
            {
                if (!human.GetExt().ntp_UseFormationOffset)
                {
                    if (human.controls.walkSpeed != 0f && human.GetExt().ntp_Offset.sqrMagnitude < 25f)
                    {
                        human.GetExt().ntp_Offset = human.GetExt().ntp_Offset + human.controls.walkDirection * 0.1f;
                        if (human.GetExt().ntp_Offset.x > 3f)
                        {
                            human.GetExt().ntp_Offset.x = 3f;
                        }
                        else if (human.GetExt().ntp_Offset.x < -3f)
                        {
                            human.GetExt().ntp_Offset.x = -3f;
                        }
                        if (human.GetExt().ntp_Offset.z > 3f)
                        {
                            human.GetExt().ntp_Offset.z = 3f;
                        }
                        else if (human.GetExt().ntp_Offset.z < -3f)
                        {
                            human.GetExt().ntp_Offset.z = -3f;
                        }
                    }
                    if (human.controls.jump && human.GetExt().ntp_Offset.y < 5f)
                    {
                        human.GetExt().ntp_Offset.y = human.GetExt().ntp_Offset.y + 0.1f;
                    }
                    if (human.GetExt().ntp_Offset.y > -2f && human.controls.unconscious)
                    {
                        human.GetExt().ntp_Offset.y = human.GetExt().ntp_Offset.y - 0.1f;
                        if (human.GetExt().ntp_Offset.y < -2f)
                        {
                            human.GetExt().ntp_Offset.y = -2f;
                        }
                    }
                    if (human.controls.shootingFirework)
                    {
                        human.GetExt().ntp_Offset = Vector3.zero;
                    }
                }
                if (human.GetExt().ntp_human != null)
                {
                    for (int l = 0; l < human.rigidbodies.Length; l++)
                    {
                        human.rigidbodies[l].rotation = human.GetExt().ntp_human.rigidbodies[l].rotation;
                        Vector3 position = human.GetExt().ntp_human.rigidbodies[l].position + human.GetExt().ntp_Offset;
                        position.y += 2f;
                        if (human.GetExt().ntp_UseFormationOffset)
                        {
                            position += human.GetExt().ntp_FormationOffset;
                        }
                        human.rigidbodies[l].position = position;
                        human.rigidbodies[l].velocity = human.GetExt().ntp_human.rigidbodies[l].velocity;
                    }
                    return;
                }
                else
                {
                    QuXiaoGuaJian(human);
                }

            }
        }
        public static void SetGuaJian(Human human, Human ntphuman)//当human的头部挂件
        {
            if (human == null || ntphuman == null)
            {
                return;
            }
            if (human == ntphuman)
            {
                Chat.TiShi(ntphuman.player.host, "不能当自己的头部挂件");
                return;
            }

            if (ntphuman.GetExt().ntp)
            {
                if (ntphuman.GetExt().ntp_human == human)
                {
                    QuXiaoGuaJian(ntphuman);//如果已经是他的挂件了就取消
                    return;
                }
                if (human.GetExt().ntp && human.GetExt().ntp_human == ntphuman)
                {
                    human.GetExt().ntp_human = ntphuman.GetExt().ntp_human;
                }
            }
            else if (!ntphuman.GetExt().ntp)
            {
                if (human.GetExt().ntp && human.GetExt().ntp_human == ntphuman)
                {
                    human.GetExt().ntp = false;
                    human.GetExt().ntp_human = null;

                    foreach (Rigidbody rigidbody in human.rigidbodies)
                    {
                        //rigidbody.position += new Vector3(0f, 1f, 0f);
                        rigidbody.isKinematic = false;
                    }

                    enThrowing(human, true);
                }
            }
            //如果被背就取消背
            if (ntphuman.GetExt().bei_human == human)
            {
                c_BeiRen.QuXiaoBeiRen(ntphuman);
            }
            if (human.GetExt().bei_human == ntphuman)
            {
                c_BeiRen.QuXiaoBeiRen(human);
            }
            ntphuman.GetExt().ntp = true;
            ntphuman.GetExt().ntp_human = human;
            ntphuman.GetExt().ntp_FormationOffset = Vector3.zero;
            ntphuman.GetExt().ntp_UseFormationOffset = false;
            enThrowing(ntphuman, false);

            foreach (var rb in ntphuman.rigidbodies)
            {
                rb.isKinematic = true;
            }

            Chat.TiShi($"玩家 {ntphuman.player.host.name} 悬浮到了 {human.player.host.name} 的头上");
            Chat.TiShi(ntphuman.player.host, $"您成为了 {human.player.host.name} 的头部挂件，跳跃上升，按Y下降，可前后左右移动调整位置。");//，跳跃上升，按Y下降，可前后左右移动调整位置。
        }
        public static void QuXiaoGuaJian(Human human)//human放弃当头部挂件
        {
            if (human == null)
            {
                return;
            }
            if (human.GetExt().ntp || human.GetExt().ntp_human != null)
            {
                human.GetExt().ntp = false;

                foreach (Rigidbody rigidbody in human.rigidbodies)
                {
                    rigidbody.position += new Vector3(0f, 1f, 0f);
                    rigidbody.isKinematic = false;
                }
                human.GetExt().ntp_Offset = Vector3.zero;
                human.GetExt().ntp_FormationOffset = Vector3.zero;
                human.GetExt().ntp_UseFormationOffset = false;
                human.GetExt().ntp_human = null;
                enThrowing(human, true);
                //Chat.TiShi($"{human.player.host.name} 放弃了 当头部挂件");
            }
        }
        public static Human ChaHumanId(string txt)//查 Human
        {
            try
            {
                if (string.IsNullOrEmpty(txt))
                {
                    return null;
                }
                string[] array = txt.Split(new char[]
                {
                ' '
                }, StringSplitOptions.RemoveEmptyEntries);
                if (array.Length != 1)
                {
                    return null;
                }
                int num = 0;
                if (int.TryParse(array[0], out num))
                {
                    if (num == 1)
                    {
                        return NetGame.instance.server.players[NetGame.instance.server.players.Count - 1].human;
                    }
                    if (num - 2 < NetGame.instance.readyclients.Count)
                    {
                        return NetGame.instance.readyclients[num - 2].players[NetGame.instance.readyclients[num - 2].players.Count - 1].human;
                    }

                    // 本地分身（local.players 里多出来的）
                    if (num > NetGame.instance.readyclients.Count + 1)
                    {
                        int localCloneIndex = num - (NetGame.instance.readyclients.Count + 1); // 偏移修正、减去全员（本地玩家0号已经算在全员了）
                        if (localCloneIndex >= 0 && localCloneIndex < NetGame.instance.local.players.Count)
                        {
                            return NetGame.instance.local.players[localCloneIndex].human;
                        }
                    }
                }
                Chat.TiShi(NetGame.instance.local, $"{num}号玩家不存在!");
                return null;
            }
            catch
            {
                //Debug.Log("ChaHumanId 出错了");
                return null;
            }
        }
        public static void ChuanSong(Human human1, Human human2)//human1 传送到 human2
        {
            //human1.SetPosition(human2.transform.position + new Vector3(0.5f, 0.2f, 0f));
            human1.StartCoroutine(SmoothMove(human1, human2.transform.position + new Vector3(0.5f, 0.2f, 0f), 0.3f));


            Chat.TiShi($"玩家 {human1.player.host.name} 传送到了 {human2.player.host.name} 的身边");
        }


        public static IEnumerator SmoothMove(Human human, Vector3 targetRoot, float duration, float checkRadius = 1f)
        {
            int count = human.rigidbodies.Length;
            Vector3 rootStart = human.transform.position;

            // 1. 找到 human 身上的所有 Collider
            Collider[] humanColliders = human.GetComponentsInChildren<Collider>();

            // 2. 路径检测，找到路径上的所有物体
            Vector3 dir = targetRoot - rootStart;
            float distance = dir.magnitude;
            dir.Normalize();

            List<Collider> ignoredColliders = new List<Collider>();
            //RaycastHit[] hits = Physics.SphereCastAll(rootStart, checkRadius, dir, distance, mask, QueryTriggerInteraction.Ignore);
            // ⚠️ 不再传 mask，直接检测所有层
            RaycastHit[] hits = Physics.SphereCastAll(rootStart, checkRadius, dir, distance, ~0, QueryTriggerInteraction.Ignore);

            foreach (var hit in hits)
            {
                Collider hitCol = hit.collider;
                if (hitCol == null) continue;

                // 跳过自己
                bool isSelf = humanColliders.Any(hc => hc == hitCol);
                if (isSelf) continue;

                // 忽略 human 和路径上物体的碰撞
                foreach (var hc in humanColliders)
                {
                    Physics.IgnoreCollision(hc, hitCol, true);
                    //IgnoreCollision.Ignore(hc.transform, hitCol.transform);
                }

                ignoredColliders.Add(hitCol);
            }

            // 3. 平滑移动
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;

                // 根节点插值
                human.transform.position = Vector3.Lerp(rootStart, targetRoot, t);

                // 收尾阶段消除下落和旋转惯性，避免抵达时冲击载具。
                if (t >= 0.8f)
                {
                    ClearTeleportVelocity(human);
                }

                yield return new WaitForFixedUpdate(); // 跟物理帧对齐
            }

            // 最后精确对齐
            human.transform.position = targetRoot;
            ClearTeleportVelocity(human);

            //// 4. 恢复物理
            //for (int i = 0; i < count; i++)
            //{
            //    human.rigidbodies[i].useGravity = true;
            //}

            foreach (var hitCol in ignoredColliders)
            {
                foreach (var hc in humanColliders)
                {
                    Physics.IgnoreCollision(hc, hitCol, false);
                    //IgnoreCollision.Unignore(hc.transform, hitCol.transform);
                }
            }
            // 路径碰撞恢复后，继续保留召集保护或玩家原有的无碰撞状态。
            WuPengZhuang_Fun(human);
        }

        private static void ClearTeleportVelocity(Human human)
        {
            foreach (Rigidbody rb in human.rigidbodies)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }

        //public static IEnumerator SmoothMove(Human human, Vector3 targetRoot, float duration)
        //{
        //    int count = human.rigidbodies.Length;

        //    Vector3 rootStart = human.transform.position;

        //    for (int i = 0; i < human.rigidbodies.Length; i++)
        //    {
        //        human.rigidbodies[i].useGravity = false;
        //        human.rigidbodies[i].detectCollisions = false;
        //    }

        //    float elapsed = 0f;

        //    while (elapsed < duration)
        //    {
        //        elapsed += Time.deltaTime;
        //        float t = elapsed / duration;

        //        // 根节点插值
        //        human.transform.position = Vector3.Lerp(rootStart, targetRoot, t);
        //        //human.transform.p(Vector3.Lerp(rootStart, targetRoot, t));
        //        yield return new WaitForFixedUpdate(); // 跟物理帧对齐，更平滑
        //    }

        //    // 最后精确对齐 + 恢复物理
        //    //human.transform.position = targetRoot;
        //    for (int i = 0; i < human.rigidbodies.Length; i++)
        //    {
        //        human.rigidbodies[i].useGravity = true;
        //        human.rigidbodies[i].detectCollisions = true;
        //    }
        //}
        public static void ShanXian_Fun(Human human)
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.shanxianxitong_KaiGuan)
            {
                human.GetExt().shanxian = false;
                return;
            }
            if (human.GetExt().shanxian)
            {

                if (human.controls.walkSpeed > 0f)
                {
                    human.onGround = true;
                    human.state = HumanState.Walk;
                }
                else
                {
                    human.onGround = true;
                    human.state = HumanState.Idle;
                }
                if (human.controls.jump)
                {
                    human.state = HumanState.Jump;
                    human.onGround = true;
                    human.jump = true;
                }

                //float walkForward = human.player.walkForward;
                //float walkRight = human.player.walkRight;
                //bool jump = human.player.jump;
                //bool shooting = human.player.shooting;
                // playDead = human.player.GetAccessor().playDead;
                if (human.controls.walkSpeed != 0f)
                {
                    human.SetPosition(human.transform.position + human.player.controls.walkDirection * 0.3f + new Vector3(0f, 0.01f, 0f));
                }
                //if (playDead)
                //{
                //    human.SetPosition(human.transform.position + new Vector3(0f, -0.15f, 0f));
                //}
            }
        }
        public static void FeiTian_Fun(Human human)
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.feitianxitong_KaiGuan)
            {
                if (human.GetExt().feitian)
                {
                    Rigidbody[] rigidbodies = human.rigidbodies;
                    for (int i = 0; i < rigidbodies.Length; i++)
                    {
                        rigidbodies[i].useGravity = true;
                    }
                    human.GetExt().feitian = false;
                    human.GetExt().Fly = false;
                    HumanStateExt.RestoreGameplayDrag(human);
                    enThrowing(human, true);
                }
                return;
            }

            if (human.GetExt().Fly)
            {
                if (human.controls.walkSpeed > 0f)
                {
                    human.onGround = true;
                    human.state = HumanState.Walk;
                }
                else
                {
                    human.onGround = true;
                    human.state = HumanState.Idle;
                }
                if (human.controls.jump)
                {
                    human.state = HumanState.Jump;
                    human.onGround = true;
                    human.jump = true;
                }
            }
            if (human.GetExt().feitian)
            {
                if (human.GetExt().flowing && human.controls.jump)
                {
                    if (human.GetComponent<GrabManager>().grabbedObjects.Count == 0)
                    {
                        for (int i = 0; i < human.rigidbodies.Length; i++)
                        {
                            human.rigidbodies[i].AddForce(Vector3.up * 45f, ForceMode.Force);
                            human.rigidbodies[i].drag = 4f;
                            if (human.controls.walkSpeed != 0f)
                            {
                                human.rigidbodies[i].AddForce(human.controls.walkDirection * 300f / 1.75f, ForceMode.Force);
                            }
                        }
                    }
                    else
                    {
                        for (int j = 0; j < human.rigidbodies.Length; j++)
                        {
                            human.rigidbodies[j].AddForce(Vector3.up * 300f, ForceMode.Force);
                            human.rigidbodies[j].drag = 4f;
                            if (human.controls.walkSpeed != 0f)
                            {
                                human.rigidbodies[j].AddForce(human.controls.walkDirection * 300f / 1.75f, ForceMode.Force);
                            }
                        }
                    }
                }
                if (human.controls.walkSpeed == 0f)
                {
                    if (human.GetExt().flowing)
                    {
                        human.state = HumanState.Idle;
                    }
                    return;
                }
                if (!human.controls.leftGrab && !human.controls.rightGrab)
                {
                    if (!human.GetExt().flowing)
                    {
                        human.GetExt().extend_time_rush = 0f;
                        return;
                    }
                    if (human.GetExt().rush)
                    {
                        human.GetExt().rush = false;
                        enThrowing(human, true);
                    }
                    if (human.GetComponent<GroundManager>().onGround)
                    {
                        human.GetExt().flowing = false;
                        human.GetExt().Fly = true;
                        enThrowing(human, true);
                        if (!human.rigidbodies[0].useGravity)
                        {
                            for (int k = 0; k < human.rigidbodies.Length; k++)
                            {
                                human.rigidbodies[k].useGravity = true;
                            }
                            HumanStateExt.RestoreGameplayDrag(human);
                        }
                        return;
                    }
                    for (int l = 0; l < human.rigidbodies.Length; l++)
                    {
                        human.rigidbodies[l].drag = 4f;
                        human.rigidbodies[l].AddForce(human.controls.walkDirection * human.GetExt().flowing_speed / 1.75f, ForceMode.Force);
                    }
                    human.state = HumanState.Idle;
                    return;
                }
                else if (human.GetComponent<GrabManager>().grabbedObjects.Count == 0)
                {
                    if (!human.GetExt().rush)
                    {
                        human.GetExt().extend_time_rush += Time.fixedDeltaTime;
                        if (human.GetExt().extend_time_rush > 2f)
                        {
                            human.GetExt().rush = true;
                            human.GetExt().flowing = true;
                            human.GetExt().extend_time_rush = 0f;
                            human.GetExt().Fly = false;
                            enThrowing(human, false);
                            if (human.rigidbodies[0].useGravity)
                            {
                                for (int m = 0; m < human.rigidbodies.Length; m++)
                                {
                                    human.rigidbodies[m].drag = 4f;
                                    human.rigidbodies[m].useGravity = false;
                                }
                            }
                        }
                    }
                    if (human.GetExt().flowing)
                    {
                        if (human.GetExt().rush)
                        {
                            human.ReleaseGrab(1f);
                        }
                        Vector3 vector = human.targetDirection * human.GetExt().flowing_speed;
                        human.ragdoll.partBall.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partChest.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partHead.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partHips.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partLeftArm.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partLeftForearm.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partLeftHand.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partLeftThigh.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partRightArm.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partRightForearm.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partRightThigh.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partWaist.rigidbody.AddForce(vector, ForceMode.Force);
                        human.ragdoll.partBall.rigidbody.drag = 4f;
                        human.ragdoll.partChest.rigidbody.drag = 4f;
                        human.ragdoll.partHead.rigidbody.drag = 4f;
                        human.ragdoll.partHips.rigidbody.drag = 4f;
                        human.ragdoll.partLeftArm.rigidbody.drag = 4f;
                        human.ragdoll.partLeftForearm.rigidbody.drag = 4f;
                        human.ragdoll.partLeftHand.rigidbody.drag = 4f;
                        human.ragdoll.partLeftThigh.rigidbody.drag = 4f;
                        human.ragdoll.partRightArm.rigidbody.drag = 4f;
                        human.ragdoll.partRightForearm.rigidbody.drag = 4f;
                        human.ragdoll.partRightThigh.rigidbody.drag = 4f;
                        human.ragdoll.partWaist.rigidbody.drag = 4f;
                        human.state = HumanState.Fall;
                    }
                    return;
                }
            }
        }
        public static void SetFeiTian(Human human)
        {
            if (human == null)
            {
                return;
            }
            if (!UI_GongNeng.feitianxitong_KaiGuan)
            {
                //Chat.TiShi(human.player.host, $"飞天系统已关闭");
                return;
            }
            //human.supper_man = !human.supper_man;
            if (human.GetExt().feitian)
            {
                human.GetExt().flowing_speed = 300f;
                human.GetExt().Fly = true;
                return;
            }
            Rigidbody[] rigidbodies = human.rigidbodies;
            for (int i = 0; i < rigidbodies.Length; i++)
            {
                rigidbodies[i].useGravity = true;
            }
            human.GetExt().Fly = false;
            HumanStateExt.RestoreGameplayDrag(human);
            enThrowing(human, true);
        }
        public static void enShan(Human human, bool shan)
        {
            human.ragdoll.partBall.collider.enabled = !shan;
            human.ragdoll.partChest.collider.enabled = !shan;
            human.ragdoll.partHead.collider.enabled = !shan;
            human.ragdoll.partHips.collider.enabled = !shan;
            human.ragdoll.partLeftArm.collider.enabled = !shan;
            human.ragdoll.partLeftFoot.collider.enabled = !shan;
            human.ragdoll.partLeftForearm.collider.enabled = !shan;
            human.ragdoll.partLeftHand.collider.enabled = !shan;
            human.ragdoll.partLeftLeg.collider.enabled = !shan;
            human.ragdoll.partLeftThigh.collider.enabled = !shan;
            human.ragdoll.partRightArm.collider.enabled = !shan;
            human.ragdoll.partRightFoot.collider.enabled = !shan;
            human.ragdoll.partRightForearm.collider.enabled = !shan;
            human.ragdoll.partRightHand.collider.enabled = !shan;
            human.ragdoll.partRightLeg.collider.enabled = !shan;
            human.ragdoll.partRightThigh.collider.enabled = !shan;
            human.ragdoll.partWaist.collider.enabled = !shan;
            Collider[] componentsInChildren = human.GetComponentsInChildren<Collider>();
            for (int i = 0; i < componentsInChildren.Length; i++)
            {
                if (componentsInChildren[i].name.Equals("LeftHip"))
                {
                    componentsInChildren[i].enabled = !shan;
                }
                if (componentsInChildren[i].name.Equals("RightHip"))
                {
                    componentsInChildren[i].enabled = !shan;
                }
            }
            if (shan)
            {
                Rigidbody[] rigidbodies = human.rigidbodies;
                for (int j = 0; j < rigidbodies.Length; j++)
                {
                    rigidbodies[j].drag = 4f;
                }
                return;
            }
            HumanStateExt.RestoreGameplayDrag(human);
        }
        public static void ChaoRen_Fun(Human human)//咸蛋超人
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.feitianxitong_KaiGuan)
            {
                human.GetExt().chaoren = false;
                return;
            }
            if (human.GetExt().chaoren)
            {
                if (human.controls.walkSpeed != 0f && human.controls.walkLocalDirection.z >= 0f && human.controls.walkLocalDirection.x == 0f)
                {
                    if (human.GetExt().enshan)
                    {
                        human.GetExt().enshan = true;
                        enShan(human, true);
                        Rigidbody[] rigidbodies = human.rigidbodies;
                        for (int i = 0; i < rigidbodies.Length; i++)
                        {
                            rigidbodies[i].useGravity = false;
                        }
                        for (int j = 0; j < rigidbodies.Length; j++)
                        {
                            rigidbodies[j].velocity = Vector3.zero;
                        }
                    }
                    Vector3 b = human.ragdoll.partLeftHand.rigidbody.transform.position;
                    Vector3 b2 = human.ragdoll.partRightHand.rigidbody.transform.position;
                    human.ragdoll.partLeftFoot.rigidbody.AddForce(Human_Looking_Direction(human) * -600f, ForceMode.Force);
                    human.ragdoll.partRightHand.rigidbody.AddForce(Human_Looking_Direction(human) * 600f, ForceMode.Force);
                    human.ragdoll.partLeftHand.rigidbody.AddForce(Human_Looking_Direction(human) * 600f, ForceMode.Force);
                    human.ragdoll.partHead.rigidbody.AddForce(Human_Looking_Direction(human) * 600f, ForceMode.Force);
                    human.ragdoll.partRightFoot.rigidbody.AddForce(Human_Looking_Direction(human) * -600f, ForceMode.Force);
                    human.state = HumanState.Idle;
                    human.SetPosition(human.transform.position + ((human.controls.leftGrab && human.controls.rightGrab) ? 100f : 20f) * Time.fixedDeltaTime * (Human_Looking_Direction(human) + (human.controls.jump ? (2f * Vector3.up) : Vector3.zero)));
                    human.ragdoll.partLeftFoot.rigidbody.velocity = (((human.ragdoll.partLeftFoot.rigidbody.velocity / 2f).magnitude > 5f) ? (human.ragdoll.partLeftFoot.rigidbody.velocity / 2f) : Vector3.zero);
                    human.ragdoll.partRightFoot.rigidbody.velocity = (((human.ragdoll.partRightFoot.rigidbody.velocity / 2f).magnitude > 5f) ? (human.ragdoll.partRightFoot.rigidbody.velocity / 2f) : Vector3.zero);
                    Human human2 = null;
                    Rigidbody rigidbody = null;
                    if (human.ragdoll.partLeftHand.sensor.grabObject != null)
                    {
                        human2 = human.ragdoll.partLeftHand.sensor.grabObject.GetComponentInParent<Human>();
                        rigidbody = human.ragdoll.partLeftHand.sensor.grabObject.GetComponentInParent<Rigidbody>();
                        if (human2 != null)
                        {
                            Vector3 b3 = human.ragdoll.partLeftHand.rigidbody.transform.position - b;
                            human2.SetPosition(human2.transform.position + b3);
                        }
                        else if (rigidbody != null)
                        {
                            Vector3 b4 = human.ragdoll.partLeftHand.rigidbody.transform.position - b;
                            human.ragdoll.partLeftHand.sensor.grabObject.transform.position = human.ragdoll.partLeftHand.sensor.grabObject.transform.position + b4;
                        }
                    }
                    if (human.ragdoll.partRightHand.sensor.grabObject != null)
                    {
                        Human component = human.ragdoll.partRightHand.sensor.grabObject.GetComponent<Human>();
                        Rigidbody component2 = human.ragdoll.partRightHand.sensor.grabObject.GetComponent<Rigidbody>();
                        if (component != null && (human2 == null || !human2.Equals(component)))
                        {
                            Vector3 b5 = human.ragdoll.partRightHand.rigidbody.transform.position - b2;
                            component.SetPosition(component.transform.position + b5);
                            return;
                        }
                        if (component == null && component2 != null && (rigidbody == null || !component2.Equals(rigidbody)))
                        {
                            Vector3 b6 = human.ragdoll.partRightHand.rigidbody.transform.position - b2;
                            human.ragdoll.partRightHand.sensor.grabObject.transform.position = human.ragdoll.partRightHand.sensor.grabObject.transform.position + b6;
                            return;
                        }
                    }
                }
                else if (!human.GetExt().enshan)
                {
                    human.GetExt().enshan = false;
                    enShan(human, false);
                    Rigidbody[] rigidbodies2 = human.rigidbodies;
                    for (int k = 0; k < rigidbodies2.Length; k++)
                    {
                        rigidbodies2[k].useGravity = true;
                    }
                }
            }
        }
        public static void BengDi(Human human)
        {
            //human.bengdi = !human.bengdi;
            if (human.GetExt().bengdi)
            {
                Rigidbody[] rigidbodies = human.rigidbodies;
                for (int i = 0; i < rigidbodies.Length; i++)
                {
                    Collider component = rigidbodies[i].gameObject.GetComponent<Collider>();
                    if (component != null)
                    {
                        component.material.bounceCombine = PhysicMaterialCombine.Minimum;
                        component.material.frictionCombine = PhysicMaterialCombine.Average;
                        component.material.staticFriction = 0f;
                        component.material.dynamicFriction = 0f;
                        component.material.bounceCombine = PhysicMaterialCombine.Maximum;
                        component.material.bounciness = 1f;
                        component.material.frictionCombine = PhysicMaterialCombine.Minimum;
                        component.sharedMaterial.staticFriction = 0f;
                        component.sharedMaterial.dynamicFriction = 0f;
                    }
                }

                return;
            }
            Rigidbody[] rigidbodies2 = human.rigidbodies;
            for (int j = 0; j < rigidbodies2.Length; j++)
            {
                Collider component2 = rigidbodies2[j].gameObject.GetComponent<Collider>();
                if (component2 != null)
                {
                    component2.material.staticFriction = 0.5f;
                    component2.material.dynamicFriction = 0.5f;
                    component2.material.bounciness = 0f;
                    component2.sharedMaterial.staticFriction = 0.5f;
                    component2.sharedMaterial.dynamicFriction = 0.5f;
                }
            }

        }//蹦迪
        public static void DongJie(Human human)//冻结
        {
            Rigidbody[] rigidbodies = human.rigidbodies;
            foreach (Rigidbody rigidbody in rigidbodies)
            {
                if (human.GetExt().dongjie)
                {
                    rigidbody.isKinematic = true;
                }
                else
                {
                    rigidbody.isKinematic = false;
                }
            }
        }

        public static void ShiTing(Human human, bool enable)
        {
            if (human == null || human.GetExt() == null)
                return;

            var ext = human.GetExt();
            if (enable)
            {
                ext.shiting = true;
                ext.shiting_active = true;

                // 初始化速度存储数组
                if (ext.shiting_velocities == null || ext.shiting_velocities.Length != human.rigidbodies.Length)
                {
                    ext.shiting_velocities = new Vector3[human.rigidbodies.Length];
                    ext.shiting_angularVelocities = new Vector3[human.rigidbodies.Length];
                }

                Rigidbody[] rigidbodies = human.rigidbodies;
                for (int i = 0; i < rigidbodies.Length; i++)
                {
                    // 保存当前速度
                    ext.shiting_velocities[i] = rigidbodies[i].velocity;
                    ext.shiting_angularVelocities[i] = rigidbodies[i].angularVelocity;
                    rigidbodies[i].isKinematic = true;
                }
            }
            else
            {
                ext.shiting = false;
                ext.shiting_active = false;
                Rigidbody[] rigidbodies = human.rigidbodies;
                for (int i = 0; i < rigidbodies.Length; i++)
                {
                    rigidbodies[i].isKinematic = false;
                    // 恢复物理惯性
                    if (ext.shiting_guanxing && ext.shiting_velocities != null && i < ext.shiting_velocities.Length)
                    {
                        rigidbodies[i].velocity = ext.shiting_velocities[i];
                        rigidbodies[i].angularVelocity = ext.shiting_angularVelocities[i];
                    }
                }
            }
        }

        public static void ShiTing_Fun(Human human)
        {
            if (human == null || human.GetExt() == null)
                return;

            var ext = human.GetExt();
            if (!ext.shiting)
                return;

            bool hasAction = false;

            // 检测移动输入
            if (Mathf.Abs(human.controls.walkSpeed) > 0.01f ||
                Mathf.Abs(human.controls.walkLocalDirection.x) > 0.01f ||
                Mathf.Abs(human.controls.walkLocalDirection.z) > 0.01f)
            {
                hasAction = true;
            }

            // 检测跳跃输入
            if (human.controls.jump)
                hasAction = true;

            // 检测抓取输入
            if (human.controls.leftGrab || human.controls.rightGrab)
                hasAction = true;

            // 检测射击/发射烟花
            if (human.controls.shootingFirework)
                hasAction = true;

            if (hasAction)
            {
                if (ext.shiting_active)
                {
                    ext.shiting_active = false;
                    Rigidbody[] rigidbodies = human.rigidbodies;
                    for (int i = 0; i < rigidbodies.Length; i++)
                    {
                        rigidbodies[i].isKinematic = false;
                        // 恢复物理惯性
                        if (ext.shiting_guanxing && ext.shiting_velocities != null && i < ext.shiting_velocities.Length)
                        {
                            rigidbodies[i].velocity = ext.shiting_velocities[i];
                            rigidbodies[i].angularVelocity = ext.shiting_angularVelocities[i];
                        }
                    }
                }
            }
            else
            {
                if (!ext.shiting_active)
                {
                    ext.shiting_active = true;
                    Rigidbody[] rigidbodies = human.rigidbodies;

                    // 初始化速度存储数组
                    if (ext.shiting_velocities == null || ext.shiting_velocities.Length != rigidbodies.Length)
                    {
                        ext.shiting_velocities = new Vector3[rigidbodies.Length];
                        ext.shiting_angularVelocities = new Vector3[rigidbodies.Length];
                    }

                    for (int i = 0; i < rigidbodies.Length; i++)
                    {
                        // 保存当前速度
                        ext.shiting_velocities[i] = rigidbodies[i].velocity;
                        ext.shiting_angularVelocities[i] = rigidbodies[i].angularVelocity;
                        rigidbodies[i].isKinematic = true;
                    }
                }
            }
        }
        public static void DianTun_Fun(Human human)//电臀
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (human.GetExt().diantun)
            {
                human.GetExt().diantun_i++;
                if (human.GetExt().diantun_i > 7)
                {
                    human.GetExt().diantun_i = 0;
                    human.GetExt().Diantun_Mod = !human.GetExt().Diantun_Mod;
                }
                //human.ReleaseGrab(5f);

                Vector3 a = Quaternion.Euler(human.controls.targetPitchAngle, human.controls.targetYawAngle, 0f) * Vector3.forward;
                Vector3 b = Quaternion.Euler(Mathf.Clamp(human.controls.targetPitchAngle, -70f, 80f), human.controls.targetYawAngle, 0f) * Vector3.forward;
                if (human.GetExt().Diantun_Mod)
                {
                    human.ragdoll.partHips.rigidbody.AddForce((a + b) * 350f, ForceMode.Force);
                }
                else
                {
                    human.ragdoll.partHips.rigidbody.AddForce((a + b) * -350f / 2f, ForceMode.Force);
                }
            }
        }
        public static void DianTun(Human human)
        {

            //human.diantun = !human.diantun;
            if (human.GetExt().diantun)
            {
                human.ragdoll.partHead.rigidbody.drag = 2000000f;
                //"向您发起多人运动邀请"
                return;
            }

            HumanStateExt.RestoreGameplayDrag(human);

            //"玩累了多人运动"
        }
        public static void QiQiu_Fun(Human human)
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (human.GetExt().qiqiu)
            {
                Human grabbedByHuman = human.grabbedByHuman;
                if (grabbedByHuman != null)
                {
                    if (grabbedByHuman.ragdoll.partLeftHand.sensor.grabBody != null)
                    {
                        grabbedByHuman.ragdoll.partLeftHand.sensor.grabBody.AddForce(Vector3.up.normalized * 700f + grabbedByHuman.controls.walkSpeed * 350f * grabbedByHuman.controls.walkDirection, ForceMode.Force);
                    }
                    if (grabbedByHuman.ragdoll.partRightHand.sensor.grabBody != null)
                    {
                        grabbedByHuman.ragdoll.partRightHand.sensor.grabBody.AddForce(Vector3.up.normalized * 700f + grabbedByHuman.controls.walkSpeed * 350f * grabbedByHuman.controls.walkDirection, ForceMode.Force);
                    }
                }
            }
        }
        public static void QiQiu(Human human)
        {
            //human.qiqiu = !human.qiqiu;
            if (human.GetExt().qiqiu)
            {
                Rigidbody[] rigidbodies = human.rigidbodies;
                for (int i = 0; i < rigidbodies.Length; i++)
                {
                    rigidbodies[i].useGravity = false;
                    rigidbodies[i].drag = 4f;
                }
                return;
            }

            Rigidbody[] rigidbodies2 = human.rigidbodies;
            for (int j = 0; j < rigidbodies2.Length; j++)
            {
                rigidbodies2[j].useGravity = true;
            }
            HumanStateExt.RestoreGameplayDrag(human);
        }
        public static void QiQiuXiFa_Fun(Human human)//抓物飞
        {
            if (human == null)
            {
                return;
            }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (human.GetExt().qiqiuxifa)
            {
                float num = 0f;
                for (int j = 0; j < human.rigidbodies.Length; j++)
                {
                    num += human.rigidbodies[j].mass;
                }
                List<GameObject> grabbedObjects = GetGrabManager(human).grabbedObjects;
                for (int k = 0; k < grabbedObjects.Count; k++)
                {
                    Rigidbody component = grabbedObjects[k].GetComponent<Rigidbody>();
                    if (component != null)
                    {
                        Vector3 force = -1f * (component.mass + num + 1f) * Physics.gravity;
                        component.SafeAddForce(force, ForceMode.Force);
                    }
                }
            }
        }
        public static void KeTouGuai_Fun(Human human)//磕头怪
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (human.GetExt().ketouguai)
            {
                human.ragdoll.partHead.transform.localEulerAngles = new Vector3(180f, 0f, 0f) * Time.time * 10f;
            }
        }
        public static void TouZhuan180_Fun(Human human)//头转180度
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            var ext = human.GetExt();
            if (!ext.touzhuan180 && ext.touzhuan180_angle <= 0f)
            {
                return;
            }
            float targetAngle = ext.touzhuan180 ? 180f : 0f;
            ext.touzhuan180_angle = Mathf.MoveTowards(ext.touzhuan180_angle, targetAngle, Time.deltaTime * 360f);
            var headPart = human.ragdoll.partHead;

            if (ext.touzhuan180 && ext.touzhuan180_headJoint == null)
            {
                ext.touzhuan180_headJoint = headPart.rigidbody.gameObject.GetComponent<Joint>();
                if (ext.touzhuan180_headJoint != null)
                {
                    ext.touzhuan180_headJointConnectedBody = ext.touzhuan180_headJoint.connectedBody;
                    ext.touzhuan180_headJoint.connectedBody = null;
                }
            }

            if (ext.touzhuan180 || ext.touzhuan180_angle > 0f)
            {
                headPart.collider.enabled = false;
                headPart.rigidbody.isKinematic = true;
                headPart.rigidbody.velocity = Vector3.zero;
                headPart.rigidbody.angularVelocity = Vector3.zero;
                headPart.transform.localRotation = Quaternion.Euler(0f, ext.touzhuan180_angle, 0f);
            }
            else
            {
                headPart.collider.enabled = true;
                headPart.rigidbody.isKinematic = false;
                if (ext.touzhuan180_headJoint != null)
                {
                    ext.touzhuan180_headJoint.connectedBody = ext.touzhuan180_headJointConnectedBody;
                    ext.touzhuan180_headJoint = null;
                }
            }
        }
        public static void ToggleSuperJump()
        {
            YxMod.SuperJumpEnabled = !YxMod.SuperJumpEnabled;
            Debug.Log($"超级跳已{(YxMod.SuperJumpEnabled ? "启用" : "禁用")}");
        }
        public static void chaojitiao(Human human)//超级跳
        {
            if (human == null || !UI_GongNeng.yulexitong_KaiGuan)
                return;

            // 检查是否在地面上且按下了跳跃键
            bool isGrounded = human.GetExt().accessor.groundDelay <= 0f && human.onGround;
            bool canJump = human.GetExt().accessor.jumpDelay <= 0f;

            // 允许按住跳跃键连续跳跃
            if (isGrounded && canJump && human.controls.jump)
            {
                // 计算达到5米高度需要的初速度
                float jumpForce = Mathf.Sqrt(2f * 9.81f * 5f);

                // 为所有刚体设置向上的速度
                foreach (Rigidbody rb in human.rigidbodies)
                {
                    // 先清除垂直速度，保持水平速度
                    Vector3 horizontalVelocity = new Vector3(rb.velocity.x, 0f, rb.velocity.z);
                    rb.velocity = horizontalVelocity + Vector3.up * jumpForce;
                }

                // 设置较短的跳跃延迟，允许快速连续跳跃
                human.GetExt().accessor.jumpDelay = 0.1f;
                human.GetExt().accessor.groundDelay = 0.1f;
                human.state = HumanState.Jump;
            }
        }

        public static void ServerAttribute_Fun(Human human)
        {
            if (human == null)
            {
                return;
            }

            HumanStateExt ext = human.GetExt();
            if (ext == null)
            {
                return;
            }

            if (ext.serverHandForceEnabled && human.motionControl2?.hands != null)
            {
                human.motionControl2.hands.maxLiftForce = ext.serverHandForceValue;
            }

            if (ext.serverWeightEnabled)
            {
                human.weight = ext.serverWeightValue;
            }

            if (ext.serverMassEnabled)
            {
                human.mass = ext.serverMassValue;
            }

            if (ext.serverDragEnabled)
            {
                human.SetDrag(ext.serverDragValue, true);
                ext.accessor.overridenDrag = true;
            }

            if (ext.serverSpeedEnabled && human.controls.walkSpeed != 0f)
            {
                for (int i = 0; i < human.rigidbodies.Length; i++)
                {
                    human.rigidbodies[i].AddForce(human.controls.walkDirection * ext.serverSpeedValue, ForceMode.Force);
                }
            }

            if (ext.serverJumpEnabled && human.jump && !ext.serverJumpUsed)
            {
                ext.serverJumpUsed = true;
                for (int i = 0; i < human.rigidbodies.Length; i++)
                {
                    human.rigidbodies[i].AddForce(Vector3.up * ext.serverJumpValue, ForceMode.Impulse);
                }
            }
            else if (!human.controls.jump)
            {
                ext.serverJumpUsed = false;
            }
        }

        public static void HeiZhuan_Fun(Human human) //黑砖
        {
            if (human.disableInput != human.GetExt().heizhuan)
            {
                human.disableInput = human.GetExt().heizhuan;
            }
        }

        public static void WallRun(Human human)
        {
            if (human.GetExt().wallrun)
            {
                if (human.controls.jump)
                {
                    RaycastHit raycastHit2;
                    if (Physics.Raycast(human.ragdoll.partWaist.transform.position, human.controls.walkDirection, out raycastHit2, 1f, -1, QueryTriggerInteraction.Ignore) && Vector3.Angle(raycastHit2.normal, Vector3.up) >= 45f)
                    {
                        if (raycastHit2.rigidbody != null)
                        {
                            if (raycastHit2.rigidbody.GetComponentInParent<Human>() == null)
                            {
                                SetHumanGravity(human, false);
                                human.ragdoll.partBall.rigidbody.AddForce(-raycastHit2.normal * 1500f, ForceMode.Force);
                                if (human.controls.unsmoothedWalkSpeed < 0.5f)
                                {
                                    human.state = HumanState.Idle;
                                    human.ragdoll.partHead.rigidbody.AddForce(raycastHit2.normal * 500f, ForceMode.Force);
                                    human.ragdoll.partLeftFoot.rigidbody.AddForce(-raycastHit2.normal * 1000f, ForceMode.Force);
                                    human.ragdoll.partRightFoot.rigidbody.AddForce(-raycastHit2.normal * 1000f, ForceMode.Force);
                                    human.ragdoll.partBall.rigidbody.velocity = Vector3.zero;
                                }
                                else
                                {
                                    human.state = HumanState.Walk;
                                    human.ragdoll.partHead.rigidbody.AddForce(raycastHit2.normal * 500f, ForceMode.Force);
                                    human.ragdoll.partChest.rigidbody.AddForce(raycastHit2.normal * 500f, ForceMode.Force);
                                    human.ragdoll.partLeftFoot.rigidbody.AddForce(-raycastHit2.normal * 550f, ForceMode.Force);
                                    human.ragdoll.partRightFoot.rigidbody.AddForce(-raycastHit2.normal * 550f, ForceMode.Force);
                                    human.ragdoll.partBall.rigidbody.AddForce(Vector3.up * 1f, ForceMode.Force);
                                }
                            }
                        }
                        else
                        {
                            SetHumanGravity(human, false);
                            human.ragdoll.partBall.rigidbody.AddForce(-raycastHit2.normal * 1500f, ForceMode.Force);
                            if (human.controls.unsmoothedWalkSpeed < 0.5f)
                            {
                                human.state = HumanState.Idle;
                                human.ragdoll.partHead.rigidbody.AddForce(raycastHit2.normal * 500f, ForceMode.Force);
                                human.ragdoll.partLeftFoot.rigidbody.AddForce(-raycastHit2.normal * 1000f, ForceMode.Force);
                                human.ragdoll.partRightFoot.rigidbody.AddForce(-raycastHit2.normal * 1000f, ForceMode.Force);
                                human.ragdoll.partBall.rigidbody.velocity = Vector3.zero;
                            }
                            else
                            {
                                human.state = HumanState.Walk;
                                human.ragdoll.partHead.rigidbody.AddForce(raycastHit2.normal * 500f, ForceMode.Force);
                                human.ragdoll.partChest.rigidbody.AddForce(raycastHit2.normal * 500f, ForceMode.Force);
                                human.ragdoll.partLeftFoot.rigidbody.AddForce(-raycastHit2.normal * 550f, ForceMode.Force);
                                human.ragdoll.partRightFoot.rigidbody.AddForce(-raycastHit2.normal * 550f, ForceMode.Force);
                                human.ragdoll.partBall.rigidbody.AddForce(Vector3.up * 1f, ForceMode.Force);
                            }
                        }
                    }
                    else if (!human.ragdoll.partHead.rigidbody.useGravity)
                    {
                        SetHumanGravity(human, true);
                    }
                }
                else if (!human.ragdoll.partHead.rigidbody.useGravity && (!human.controls.unconscious))
                {
                    SetHumanGravity(human, true);
                }
            }
        }

        public static void SetHumanGravity(Human human, bool value)
        {
            Rigidbody[] componentsInChildren = human.GetComponentsInChildren<Rigidbody>();
            for (int i = 0; i < componentsInChildren.Length; i++)
            {
                componentsInChildren[i].useGravity = value;
            }
        }

        public static void Flips(Human human) // 空翻
        {
            if (human.GetExt().flips && Utils.groundManager.Invoke(human).onGround && !human.GetExt().canFlip)
            {
                human.GetExt().canFlip = true;
            }
            if (human.controls.jump && !human.GetExt().jumpChanged)
            {
                human.GetExt().jumpPressed = true;
                human.GetExt().jumpChanged = true;
            }
            if (human.GetExt().jumpPressed)
            {
                if (human.GetExt().flips)
                {
                    Vector3 vector = new Vector3(human.targetDirection.x, 0f, human.targetDirection.z);
                    Vector3 to = -vector;
                    Vector3 vector2 = Vector3.Cross(human.targetDirection, Vector3.up);
                    Vector3 to2 = -vector2;
                    if (!Utils.groundManager.Invoke(human).onGround && human.GetExt().canFlip)
                    {
                        if (human.controls.unsmoothedWalkSpeed < 0.5f)
                        {
                            Flips_DoubleJump(human);
                        }
                        else if (Vector3.Angle(human.controls.walkDirection, vector) <= 10f)
                        {
                            Flips_FrontFlip(human);
                        }
                        else if (Vector3.Angle(human.controls.walkDirection, to) <= 10f)
                        {
                            Flips_BackFlip(human);
                        }
                        else if (Vector3.Angle(human.controls.walkDirection, vector2) <= 10f)
                        {
                            Flips_LeftFlip(human);
                        }
                        else if (Vector3.Angle(human.controls.walkDirection, to2) <= 10f)
                        {
                            Flips_RightFlip(human);
                        }
                        else
                        {
                            Flips_DoubleJump(human);
                        }
                        human.GetExt().canFlip = false;
                    }
                }
            }
            human.GetExt().jumpPressed = false;
            if (!human.controls.jump)
            {
                human.GetExt().jumpChanged = false;
            }
        }

        public static void Flips_DoubleJump(Human human)
        {
            SetHumanVelocity(human, "x", "0", "z");
            AddForce(human, Vector3.up * 8f, ForceMode.VelocityChange);
            human.state = HumanState.Idle;
        }

        public static void Flips_FrontFlip(Human human)
        {
            human.StartCoroutine(FFF(human));
        }

        private static IEnumerator FFF(Human human)
        {
            Vector3 axis = Vector3.Cross(human.targetDirection, Vector3.up).normalized * -125f;
            Vector3 force = new Vector3(human.targetDirection.x * 3f, 8f, human.targetDirection.z * 3f);
            human.state = HumanState.Fall;
            float mAV = human.ragdoll.partWaist.rigidbody.maxAngularVelocity;
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = 10000f;
            SetHumanVelocity(human, "x", "0", "z");
            AddForce(human, force, ForceMode.VelocityChange);
            float timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                human.ragdoll.partWaist.rigidbody.angularVelocity = axis;
                yield return new WaitForFixedUpdate();
            }
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = mAV;
            timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                Rigidbody[] componentsInChildren = human.ragdoll.GetComponentsInChildren<Rigidbody>();
                for (int i = 0; i < componentsInChildren.Length; i++)
                {
                    componentsInChildren[i].angularVelocity = Vector3.zero;
                }
                yield return new WaitForFixedUpdate();
            }
            human.state = HumanState.Idle;
            if (human.controls.shootingFirework)
            {
                human.GetExt().canFlip = true;
            }
            yield break;
        }

        public static void Flips_BackFlip(Human human)
        {
            human.StartCoroutine(FBF(human));
        }

        private static IEnumerator FBF(Human human)
        {
            Vector3 axis = Vector3.Cross(human.targetDirection, Vector3.up).normalized * 125f;
            Vector3 force = new Vector3(human.targetDirection.x * -3f, 8f, human.targetDirection.z * -3f);
            human.state = HumanState.Fall;
            float mAV = human.ragdoll.partWaist.rigidbody.maxAngularVelocity;
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = 10000f;
            SetHumanVelocity(human, "x", "0", "z");
            AddForce(human, force, ForceMode.VelocityChange);
            float timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                human.ragdoll.partWaist.rigidbody.angularVelocity = axis;
                yield return new WaitForFixedUpdate();
            }
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = mAV;
            timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                Rigidbody[] componentsInChildren = human.ragdoll.GetComponentsInChildren<Rigidbody>();
                for (int i = 0; i < componentsInChildren.Length; i++)
                {
                    componentsInChildren[i].angularVelocity = Vector3.zero;
                }
                yield return new WaitForFixedUpdate();
            }
            human.state = HumanState.Idle;
            if (human.controls.shootingFirework)
            {
                human.GetExt().canFlip = true;
            }
            yield break;
        }

        public static void Flips_LeftFlip(Human human)
        {
            human.StartCoroutine(FLF(human));
        }

        private static IEnumerator FLF(Human human)
        {
            Vector3 axis = new Vector3(human.targetDirection.x, 0f, human.targetDirection.z).normalized * 100f;
            Vector3 force = Vector3.Cross(human.targetDirection, Vector3.up).normalized * 3f + Vector3.up * 8f;
            human.state = HumanState.Fall;
            float mAV = human.ragdoll.partWaist.rigidbody.maxAngularVelocity;
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = 10000f;
            SetHumanVelocity(human, "x", "0", "z");
            AddForce(human, force, ForceMode.VelocityChange);
            float timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                human.ragdoll.partWaist.rigidbody.angularVelocity = axis;
                yield return new WaitForFixedUpdate();
            }
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = mAV;
            timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                Rigidbody[] componentsInChildren = human.ragdoll.GetComponentsInChildren<Rigidbody>();
                for (int i = 0; i < componentsInChildren.Length; i++)
                {
                    componentsInChildren[i].angularVelocity = Vector3.zero;
                }
                yield return new WaitForFixedUpdate();
            }
            human.state = HumanState.Idle;
            if (human.controls.shootingFirework)
            {
                human.GetExt().canFlip = true;
            }
            yield break;
        }

        public static void Flips_RightFlip(Human human)
        {
            human.StartCoroutine(FRF(human));
        }

        private static IEnumerator FRF(Human human)
        {
            Vector3 axis = new Vector3(human.targetDirection.x, 0f, human.targetDirection.z).normalized * -100f;
            Vector3 force = Vector3.Cross(human.targetDirection, Vector3.up).normalized * -3f + Vector3.up * 8f;
            human.state = HumanState.Fall;
            float mAV = human.ragdoll.partWaist.rigidbody.maxAngularVelocity;
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = 10000f;
            SetHumanVelocity(human, "x", "0", "z");
            AddForce(human, force, ForceMode.VelocityChange);
            float timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                human.ragdoll.partWaist.rigidbody.angularVelocity = axis;
                yield return new WaitForFixedUpdate();
            }
            human.ragdoll.partWaist.rigidbody.maxAngularVelocity = mAV;
            timePassed = 0f;
            while (timePassed <= 0.5f)
            {
                timePassed += Time.deltaTime;
                Rigidbody[] componentsInChildren = human.ragdoll.GetComponentsInChildren<Rigidbody>();
                for (int i = 0; i < componentsInChildren.Length; i++)
                {
                    componentsInChildren[i].angularVelocity = Vector3.zero;
                }
                yield return new WaitForFixedUpdate();
            }
            human.state = HumanState.Idle;
            if (human.controls.shootingFirework)
            {
                human.GetExt().canFlip = true;
            }
            yield break;
        }

        public static void SetHumanVelocity(Human human, string x, string y, string z)
        {
            float num;
            if (float.TryParse(x, out num))
            {
                foreach (Rigidbody rigidbody in human.GetComponentsInChildren<Rigidbody>())
                {
                    rigidbody.velocity = new Vector3(num, rigidbody.velocity.y, rigidbody.velocity.z);
                }
            }
            if (float.TryParse(y, out num))
            {
                foreach (Rigidbody rigidbody2 in human.GetComponentsInChildren<Rigidbody>())
                {
                    rigidbody2.velocity = new Vector3(rigidbody2.velocity.x, num, rigidbody2.velocity.z);
                }
            }
            if (float.TryParse(z, out num))
            {
                foreach (Rigidbody rigidbody3 in human.GetComponentsInChildren<Rigidbody>())
                {
                    rigidbody3.velocity = new Vector3(rigidbody3.velocity.x, rigidbody3.velocity.y, num);
                }
            }
        }

        public static void AddForce(Human human, Vector3 force, ForceMode mode)
        {
            Rigidbody[] componentsInChildren = human.GetComponentsInChildren<Rigidbody>();
            for (int i = 0; i < componentsInChildren.Length; i++)
            {
                componentsInChildren[i].AddForce(force, mode);
            }
        }

        private static bool HasHeatVisionLines(Human human)
        {
            if (human == null || human.ragdoll == null || human.ragdoll.partHead == null)
            {
                return false;
            }

            Transform headTransform = human.ragdoll.partHead.transform;
            return headTransform.Find("LeftEye") != null || headTransform.Find("RightEye") != null;
        }

        private static string GetWebsVisualHandToken(bool leftHand)
        {
            return leftHand ? "L" : "R";
        }

        private static bool TryParseWebsVisualHandToken(string handToken, out bool leftHand)
        {
            leftHand = true;
            handToken = (handToken ?? string.Empty).Trim();
            if (string.Equals(handToken, "L", StringComparison.OrdinalIgnoreCase))
            {
                leftHand = true;
                return true;
            }

            if (string.Equals(handToken, "R", StringComparison.OrdinalIgnoreCase))
            {
                leftHand = false;
                return true;
            }

            return false;
        }

        private static bool TryGetWebsVisualAnchor(string token, bool leftHand, out Vector3 anchor)
        {
            Dictionary<string, Vector3> states = leftHand ? websLeftVisualAnchors : websRightVisualAnchors;
            return states.TryGetValue(token, out anchor);
        }

        private static void SetWebsVisualAnchor(string token, bool leftHand, Vector3 anchor)
        {
            if (leftHand)
            {
                websLeftVisualAnchors[token] = anchor;
            }
            else
            {
                websRightVisualAnchors[token] = anchor;
            }
        }

        private static void ClearWebsVisualAnchor(string token, bool leftHand)
        {
            if (leftHand)
            {
                websLeftVisualAnchors.Remove(token);
            }
            else
            {
                websRightVisualAnchors.Remove(token);
            }
        }

        private static void DestroyWebsVisualLine(ref LineRenderer lineRenderer)
        {
            if (lineRenderer != null)
            {
                UnityEngine.Object.Destroy(lineRenderer.gameObject);
                lineRenderer = null;
            }
        }

        private static Dictionary<Human, LineRenderer> GetWebsVisualLineCache(bool leftHand)
        {
            return leftHand ? websVisualLeftLines : websVisualRightLines;
        }

        private static void StopWebsVisual(Human human, bool leftHand)
        {
            if (human == null)
            {
                return;
            }

            Dictionary<Human, LineRenderer> cache = GetWebsVisualLineCache(leftHand);
            LineRenderer current;
            if (!cache.TryGetValue(human, out current))
            {
                return;
            }

            DestroyWebsVisualLine(ref current);
            cache.Remove(human);
        }

        public static void ClearWebsVisualCache()
        {
            websLeftVisualAnchors.Clear();
            websRightVisualAnchors.Clear();

            foreach (var pair in websVisualLeftLines.ToArray())
            {
                LineRenderer line = pair.Value;
                DestroyWebsVisualLine(ref line);
            }
            websVisualLeftLines.Clear();

            foreach (var pair in websVisualRightLines.ToArray())
            {
                LineRenderer line = pair.Value;
                DestroyWebsVisualLine(ref line);
            }
            websVisualRightLines.Clear();
        }

        public static void ClearHeatVisionVisualCache()
        {
            heatVisionActiveVisualTokens.Clear();
            heatVisionServerVisualStates.Clear();
            heatVisionObservedVisualStates.Clear();
            heatVisionObservedVisualSince.Clear();
        }

        public static void SetHeatVisionVisualStateByToken(string token, bool active)
        {
            token = (token ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(token) || token == Chat.AllTargetsToken)
            {
                return;
            }

            if (active)
            {
                heatVisionActiveVisualTokens.Add(token);
            }
            else
            {
                heatVisionActiveVisualTokens.Remove(token);
                Human target = Chat.ResolveRepresentativeHumanByTargetToken(token);
                if (target != null)
                {
                    StopHeatVision(target);
                }
            }
        }

        public static bool IsHeatVisionVisualActive(Human human)
        {
            string token = Chat.GetHumanTargetToken(human);
            return !string.IsNullOrEmpty(token) && heatVisionActiveVisualTokens.Contains(token);
        }

        private static bool HasHeatVisionVisualReceivers()
        {
            if (!NetGame.isServer || NetGame.instance == null)
            {
                return false;
            }

            foreach (NetHost host in NetGame.instance.readyclients)
            {
                if (host == null || host.players == null || host.players.Count == 0)
                {
                    continue;
                }

                Human remoteHuman = host.players[0].human;
                if (remoteHuman != null && remoteHuman.GetExt().isClient)
                {
                    return true;
                }
            }

            return false;
        }

        private static void BroadcastHeatVisionVisualState(string token, bool active)
        {
            if (!NetGame.isServer || string.IsNullOrEmpty(token) || NetGame.instance == null)
            {
                return;
            }

            string payload = $"{token};{(active ? 1 : 0)}";
            foreach (NetHost host in NetGame.instance.readyclients)
            {
                if (host == null || host.players == null || host.players.Count == 0)
                {
                    continue;
                }

                Human remoteHuman = host.players[0].human;
                if (remoteHuman == null || !remoteHuman.GetExt().isClient)
                {
                    continue;
                }

                Chat.SendYxModMsgServer(host, Chat.YxModMsgStr("heatVisionVisual"), payload);
            }
        }

        public static void SyncCurrentHeatVisionVisualStatesToClient(NetHost client)
        {
            if (!NetGame.isServer || client == null)
            {
                return;
            }

            foreach (Human onlineHuman in Human.all)
            {
                if (onlineHuman == null || onlineHuman.player == null)
                {
                    continue;
                }

                string token = Chat.GetHumanTargetToken(onlineHuman);
                if (string.IsNullOrEmpty(token))
                {
                    continue;
                }

                bool isActive = UI_GongNeng.yulexitong_KaiGuan
                    && onlineHuman.GetExt().heatVision
                    && onlineHuman.controls != null
                    && onlineHuman.controls.shootingFirework;

                Chat.SendYxModMsgServer(client, Chat.YxModMsgStr("heatVisionVisual"), $"{token};{(isActive ? 1 : 0)}");
                heatVisionServerVisualStates[token] = isActive;
                heatVisionObservedVisualStates[token] = isActive;
                heatVisionObservedVisualSince[token] = Time.unscaledTime;
            }
        }

        private static void SyncHeatVisionVisualState(Human human, bool active)
        {
            if (!NetGame.isServer || human == null)
            {
                return;
            }

            string token = Chat.GetHumanTargetToken(human);
            if (string.IsNullOrEmpty(token))
            {
                return;
            }

            bool observedState;
            if (!heatVisionObservedVisualStates.TryGetValue(token, out observedState) || observedState != active)
            {
                heatVisionObservedVisualStates[token] = active;
                heatVisionObservedVisualSince[token] = Time.unscaledTime;
            }

            bool lastState;
            if (heatVisionServerVisualStates.TryGetValue(token, out lastState) && lastState == active)
            {
                return;
            }

            if (!active)
            {
                float observedSince;
                if (!heatVisionObservedVisualSince.TryGetValue(token, out observedSince) ||
                    Time.unscaledTime - observedSince < HeatVisionVisualOffDebounceSeconds)
                {
                    return;
                }
            }

            heatVisionServerVisualStates[token] = active;

            if (!HasHeatVisionVisualReceivers())
            {
                return;
            }

            BroadcastHeatVisionVisualState(token, active);
        }

        public static void HeatVisionClientVisualFun(Human human)
        {
            if (human == null || human.ragdoll == null || human.ragdoll.partHead == null)
            {
                return;
            }

            if (!YxModServer || !UI_GongNeng.yulexitong_KaiGuan)
            {
                if (HasHeatVisionLines(human))
                {
                    StopHeatVision(human);
                }
                return;
            }

            if (IsHeatVisionVisualActive(human))
            {
                HeatVisionVisual(human, false, false);
            }
            else if (HasHeatVisionLines(human))
            {
                StopHeatVision(human);
            }
        }

        public static void ApplyWebsVisualStatePayload(string payload)
        {
            string[] split = (payload ?? string.Empty).Split(';');
            if (split.Length < 3)
            {
                return;
            }

            string token = (split[0] ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(token) || token == Chat.AllTargetsToken)
            {
                return;
            }

            bool leftHand;
            if (!TryParseWebsVisualHandToken(split[1], out leftHand))
            {
                return;
            }

            int activeInt;
            if (!int.TryParse(split[2], out activeInt))
            {
                return;
            }

            bool active = activeInt == 1;
            if (!active)
            {
                ClearWebsVisualAnchor(token, leftHand);
                Human target = Chat.ResolveRepresentativeHumanByTargetToken(token);
                if (target != null)
                {
                    StopWebsVisual(target, leftHand);
                }
                return;
            }

            if (split.Length < 6)
            {
                return;
            }

            float x;
            float y;
            float z;
            if (!float.TryParse(split[3], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                || !float.TryParse(split[4], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                || !float.TryParse(split[5], NumberStyles.Float, CultureInfo.InvariantCulture, out z))
            {
                return;
            }

            SetWebsVisualAnchor(token, leftHand, new Vector3(x, y, z));
        }

        private static bool HasWebsVisualReceivers()
        {
            if (!NetGame.isServer || NetGame.instance == null)
            {
                return false;
            }

            foreach (NetHost host in NetGame.instance.readyclients)
            {
                if (host == null || host.players == null || host.players.Count == 0)
                {
                    continue;
                }

                Human remoteHuman = host.players[0].human;
                if (remoteHuman != null && remoteHuman.GetExt().isClient)
                {
                    return true;
                }
            }

            return false;
        }

        private static string BuildWebsVisualPayload(string token, bool leftHand, bool active, Vector3 anchor)
        {
            string hand = GetWebsVisualHandToken(leftHand);
            if (!active)
            {
                return $"{token};{hand};0";
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0};{1};1;{2};{3};{4}",
                token,
                hand,
                anchor.x,
                anchor.y,
                anchor.z);
        }

        private static void BroadcastWebsVisualState(string token, bool leftHand, bool active, Vector3 anchor)
        {
            if (!NetGame.isServer || string.IsNullOrEmpty(token) || NetGame.instance == null)
            {
                return;
            }

            string payload = BuildWebsVisualPayload(token, leftHand, active, anchor);
            foreach (NetHost host in NetGame.instance.readyclients)
            {
                if (host == null || host.players == null || host.players.Count == 0)
                {
                    continue;
                }

                Human remoteHuman = host.players[0].human;
                if (remoteHuman == null || !remoteHuman.GetExt().isClient)
                {
                    continue;
                }

                Chat.SendYxModMsgServer(host, Chat.YxModMsgStr("websVisual"), payload);
            }
        }

        private static void SyncWebsVisualState(Human human, bool leftHand, bool active, Vector3 anchor)
        {
            if (!NetGame.isServer || human == null)
            {
                return;
            }

            string token = Chat.GetHumanTargetToken(human);
            if (string.IsNullOrEmpty(token))
            {
                return;
            }

            if (active)
            {
                SetWebsVisualAnchor(token, leftHand, anchor);
            }
            else
            {
                ClearWebsVisualAnchor(token, leftHand);
            }

            if (!HasWebsVisualReceivers())
            {
                return;
            }

            BroadcastWebsVisualState(token, leftHand, active, anchor);
        }

        private static bool TryGetSpringJointWorldAnchor(SpringJoint springJoint, out Vector3 anchor)
        {
            anchor = Vector3.zero;
            if (springJoint == null)
            {
                return false;
            }

            if (springJoint.connectedBody != null)
            {
                anchor = springJoint.connectedBody.transform.TransformPoint(springJoint.connectedAnchor);
            }
            else
            {
                anchor = springJoint.connectedAnchor;
            }

            return true;
        }

        private static bool TryGetActiveWebAnchor(Human human, bool leftHand, out Vector3 anchor)
        {
            anchor = Vector3.zero;
            if (human == null || human.ragdoll == null)
            {
                return false;
            }

            HumanSegment hand = leftHand ? human.ragdoll.partLeftHand : human.ragdoll.partRightHand;
            if (hand == null || hand.rigidbody == null)
            {
                return false;
            }

            foreach (LineRenderer lineRenderer in hand.rigidbody.gameObject.GetComponentsInChildren<LineRenderer>())
            {
                if (lineRenderer == null)
                {
                    continue;
                }

                SpringJoint springJoint;
                if (!human.GetExt().Webs.TryGetValue(lineRenderer, out springJoint) || springJoint == null)
                {
                    continue;
                }

                return TryGetSpringJointWorldAnchor(springJoint, out anchor);
            }

            return false;
        }

        public static void SyncCurrentWebsVisualStatesToClient(NetHost client)
        {
            if (!NetGame.isServer || client == null || Human.all == null)
            {
                return;
            }

            foreach (Human onlineHuman in Human.all)
            {
                if (onlineHuman == null || onlineHuman.player == null)
                {
                    continue;
                }

                string token = Chat.GetHumanTargetToken(onlineHuman);
                if (string.IsNullOrEmpty(token))
                {
                    continue;
                }

                Vector3 leftAnchor = Vector3.zero;
                bool leftActive = UI_GongNeng.yulexitong_KaiGuan && onlineHuman.GetExt().webs && TryGetActiveWebAnchor(onlineHuman, true, out leftAnchor);
                Chat.SendYxModMsgServer(client, Chat.YxModMsgStr("websVisual"), BuildWebsVisualPayload(token, true, leftActive, leftAnchor));
                if (leftActive)
                {
                    SetWebsVisualAnchor(token, true, leftAnchor);
                }
                else
                {
                    ClearWebsVisualAnchor(token, true);
                }

                Vector3 rightAnchor = Vector3.zero;
                bool rightActive = UI_GongNeng.yulexitong_KaiGuan && onlineHuman.GetExt().webs && TryGetActiveWebAnchor(onlineHuman, false, out rightAnchor);
                Chat.SendYxModMsgServer(client, Chat.YxModMsgStr("websVisual"), BuildWebsVisualPayload(token, false, rightActive, rightAnchor));
                if (rightActive)
                {
                    SetWebsVisualAnchor(token, false, rightAnchor);
                }
                else
                {
                    ClearWebsVisualAnchor(token, false);
                }
            }
        }

        private static LineRenderer EnsureWebsVisualLine(Human human, bool leftHand)
        {
            if (human == null || human.ragdoll == null)
            {
                return null;
            }

            Dictionary<Human, LineRenderer> cache = GetWebsVisualLineCache(leftHand);
            LineRenderer current;
            if (cache.TryGetValue(human, out current) && current != null)
            {
                return current;
            }

            HumanSegment hand = leftHand ? human.ragdoll.partLeftHand : human.ragdoll.partRightHand;
            if (hand == null || hand.rigidbody == null)
            {
                return null;
            }

            GameObject visualObject = new GameObject(leftHand ? "YxWebVisualLeft" : "YxWebVisualRight");
            visualObject.transform.SetParent(hand.rigidbody.gameObject.transform, false);
            LineRenderer lineRenderer = visualObject.AddComponent<LineRenderer>();
            lineRenderer.startColor = Color.white;
            lineRenderer.endColor = Color.white;
            lineRenderer.startWidth = 0.05f;
            lineRenderer.endWidth = 0.05f;
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            lineRenderer.receiveShadows = true;
            lineRenderer.shadowCastingMode = ShadowCastingMode.On;
            lineRenderer.positionCount = 2;

            cache[human] = lineRenderer;
            return lineRenderer;
        }

        public static void WebsClientVisualFun(Human human)
        {
            if (human == null || human.ragdoll == null || human.player == null)
            {
                return;
            }

            if (!YxModServer || !UI_GongNeng.yulexitong_KaiGuan)
            {
                StopWebsVisual(human, true);
                StopWebsVisual(human, false);
                return;
            }

            string token = Chat.GetHumanTargetToken(human);
            if (string.IsNullOrEmpty(token))
            {
                StopWebsVisual(human, true);
                StopWebsVisual(human, false);
                return;
            }

            Vector3 leftAnchor;
            if (TryGetWebsVisualAnchor(token, true, out leftAnchor))
            {
                LineRenderer leftLine = EnsureWebsVisualLine(human, true);
                if (leftLine != null && human.ragdoll.partLeftHand != null)
                {
                    leftLine.SetPosition(0, human.ragdoll.partLeftHand.transform.position);
                    leftLine.SetPosition(1, leftAnchor);
                }
            }
            else
            {
                StopWebsVisual(human, true);
            }

            Vector3 rightAnchor;
            if (TryGetWebsVisualAnchor(token, false, out rightAnchor))
            {
                LineRenderer rightLine = EnsureWebsVisualLine(human, false);
                if (rightLine != null && human.ragdoll.partRightHand != null)
                {
                    rightLine.SetPosition(0, human.ragdoll.partRightHand.transform.position);
                    rightLine.SetPosition(1, rightAnchor);
                }
            }
            else
            {
                StopWebsVisual(human, false);
            }
        }

        public static void HeatVisionFun(Human human)
        {
            if (human == null || human.ragdoll == null || human.ragdoll.partHead == null)
            {
                return;
            }

            bool hasHeatVisionLines = HasHeatVisionLines(human);

            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                if (NetGame.isServer)
                {
                    SyncHeatVisionVisualState(human, false);
                }

                if (hasHeatVisionLines)
                {
                    StopHeatVision(human);
                }
                return;
            }

            bool heatVisionEnabled = human.GetExt().heatVision;
            bool isShooting = human.controls != null && human.controls.shootingFirework;
            bool isActive = heatVisionEnabled && isShooting;

            if (NetGame.isServer)
            {
                SyncHeatVisionVisualState(human, isActive);
            }

            if (isActive)
            {
                HeatVisionVisual(human, true, true);
                return;
            }

            if (hasHeatVisionLines)
            {
                StopHeatVision(human);
            }
        }

        public static void StopHeatVision(Human human)
        {
            if (human == null || human.ragdoll == null || human.ragdoll.partHead == null)
            {
                return;
            }

            Transform headTransform = human.ragdoll.partHead.transform;

            Transform leftEye = headTransform.Find("LeftEye");
            if (leftEye != null)
            {
                UnityEngine.Object.Destroy(leftEye.gameObject);
            }

            Transform rightEye = headTransform.Find("RightEye");
            if (rightEye != null)
            {
                UnityEngine.Object.Destroy(rightEye.gameObject);
            }
        }

        private static Vector3 GetHeatVisionRayDirection(Human human)
        {
            if (human == null || human.ragdoll == null || human.ragdoll.partHead == null)
            {
                return Vector3.forward;
            }

            Transform headTransform = human.ragdoll.partHead.transform;
            Vector3 direction = human.targetDirection;

            // 远端玩家在客机本地的 controls.targetYawAngle / targetPitchAngle 可能并不可靠，
            // 继续直接用 human.targetDirection 会导致看到“别人”的激光方向偏掉。
            // 这里对“客机视角下的非本地玩家”改用头部骨骼朝向，和本地实际看到的人物朝向保持一致。
            if (NetGame.isClient && human.player != null && !human.player.isLocalPlayer)
            {
                direction = headTransform.forward;
            }

            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = headTransform.forward;
            }

            if (direction.sqrMagnitude < 0.0001f)
            {
                direction = Vector3.forward;
            }

            return direction.normalized;
        }

        private static void HeatVisionVisual(Human human, bool playAudio, bool applyForce)
        {
            LineRenderer[] componentsInChildren = human.ragdoll.partHead.rigidbody.GetComponentsInChildren<LineRenderer>();
            Transform headTransform = human.ragdoll.partHead.transform;
            Vector3 rayDirection = GetHeatVisionRayDirection(human);
            Vector3 vector = headTransform.TransformPoint(-0.1f, 0.3f, 0.1f);
            RaycastHit raycastHit;
            bool flag = Physics.Raycast(vector, rayDirection, out raycastHit, 500f, -1, QueryTriggerInteraction.Ignore);
            Vector3 vector2 = headTransform.TransformPoint(0.1f, 0.3f, 0.1f);
            RaycastHit raycastHit2;
            bool flag2 = Physics.Raycast(vector2, rayDirection, out raycastHit2, 500f, -1, QueryTriggerInteraction.Ignore);
            if (flag && flag2)
            {
                if (playAudio)
                {
                    HumanAudio audio = human.GetComponentInChildren<HumanAudio>();
                    if (audio != null && audio.underwater != null)
                    {
                        audio.underwater.PlayOneShot(human.ragdoll.partHead.transform.position, 1f, 20f, 0f);
                    }
                }

                if (componentsInChildren.Length == 0)
                {
                    LineRenderer lineRenderer = new GameObject
                    {
                        name = "LeftEye",
                        transform =
                        {
                            parent = human.ragdoll.partHead.transform,
                            position = vector
                        }
                    }.AddComponent<LineRenderer>();
                    lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
                    lineRenderer.startColor = Color.red;
                    lineRenderer.endColor = Color.red;
                    lineRenderer.startWidth = 0.05f;
                    lineRenderer.endWidth = 0.05f;
                    lineRenderer.SetPosition(0, vector);
                    lineRenderer.SetPosition(1, raycastHit.point);

                    LineRenderer lineRenderer2 = new GameObject
                    {
                        name = "RightEye",
                        transform =
                        {
                            parent = human.ragdoll.partHead.transform,
                            position = vector2
                        }
                    }.AddComponent<LineRenderer>();
                    lineRenderer2.material = new Material(Shader.Find("Sprites/Default"));
                    lineRenderer2.startColor = Color.red;
                    lineRenderer2.endColor = Color.red;
                    lineRenderer2.startWidth = 0.05f;
                    lineRenderer2.endWidth = 0.05f;
                    lineRenderer2.SetPosition(0, vector2);
                    lineRenderer2.SetPosition(1, raycastHit2.point);
                }
                else if (componentsInChildren.Length == 2)
                {
                    foreach (LineRenderer lineRenderer3 in componentsInChildren)
                    {
                        if (lineRenderer3.gameObject.name == "LeftEye")
                        {
                            lineRenderer3.SetPosition(0, vector);
                            lineRenderer3.SetPosition(1, raycastHit.point);
                        }
                        else if (lineRenderer3.gameObject.name == "RightEye")
                        {
                            lineRenderer3.SetPosition(0, vector2);
                            lineRenderer3.SetPosition(1, raycastHit2.point);
                        }
                    }
                }

                if (!applyForce)
                {
                    return;
                }

                if (raycastHit.rigidbody != null)
                {
                    Human componentInParent = raycastHit.rigidbody.GetComponentInParent<Human>();
                    if (componentInParent != null && componentInParent != human)
                    {
                        raycastHit.rigidbody.AddExplosionForce(1000f, raycastHit.point, 5f, 0f, ForceMode.Impulse);
                    }
                    else if (componentInParent == null)
                    {
                        raycastHit.rigidbody.AddExplosionForce(1000f, raycastHit.point, 5f, 0f, ForceMode.Impulse);
                    }
                }
                if (raycastHit2.rigidbody != null)
                {
                    Human componentInParent2 = raycastHit2.rigidbody.GetComponentInParent<Human>();
                    if (componentInParent2 != null && componentInParent2 != human)
                    {
                        raycastHit2.rigidbody.AddExplosionForce(1000f, raycastHit2.point, 5f, 0f, ForceMode.Impulse);
                    }
                    else if (componentInParent2 == null)
                    {
                        raycastHit2.rigidbody.AddExplosionForce(1000f, raycastHit2.point, 5f, 0f, ForceMode.Impulse);
                    }
                }
            }
            else
            {
                foreach (LineRenderer lineRenderer in componentsInChildren)
                {
                    UnityEngine.Object.Destroy(lineRenderer.gameObject);
                }
            }
        }

        public static void WebsFun(Human human)
        {
            if (human == null || human.ragdoll == null)
            {
                return;
            }

            bool featureEnabled = UI_GongNeng.yulexitong_KaiGuan && human.GetExt().webs;
            if (!featureEnabled)
            {
                bool hadWebs = human.ragdoll.GetComponentInChildren<SpringJoint>() != null;
                if (hadWebs)
                {
                    ReleaseLeftWebs(human);
                    ReleaseRightWebs(human);
                }

                human.GetExt().eChanged = false;
                human.GetExt().ePressed = false;
                return;
            }

            if (human.controls.unconscious && !human.GetExt().yChanged)
            {
                human.GetExt().yChanged = true;
                human.GetExt().yPressed = true;
            }
            if (human.GetExt().yPressed)
            {
                human.GetExt().websManual = !human.GetExt().websManual;
                human.GetExt().yPressed = false;
                Chat.TiShi(human.player.host, $"蛛丝 {(human.GetExt().websManual ? "" : "取消")} 附着物体");
            }
            if (!human.controls.unconscious && human.GetExt().yChanged)
            {
                human.GetExt().yChanged = false;
            }

            if (human.controls.shootingFirework && !human.GetExt().eChanged)
            {
                human.GetExt().eChanged = true;
                human.GetExt().ePressed = true;
            }
            if (human.GetExt().ePressed)
            {
                if (human.GetExt().websManual && human.controls.shootingFirework)
                {
                    // 待开发TODO
                    if (human.controls.leftGrab)
                    {
                        CreateLeftWeb(human);
                    }
                    if (human.controls.rightGrab)
                    {
                        CreateRightWeb(human);
                    }
                }
                else if (!human.GetExt().websManual && human.controls.shootingFirework)
                {
                    CreateSimpleWeb(human);
                }
                human.GetExt().ePressed = false;
            }

            if (!human.controls.shootingFirework && human.GetExt().eChanged)
            {
                human.GetExt().eChanged = false;
            }

            if (human.GetExt().websManual)
            {
                // 待开发TODO
            }
            if (human.controls.jump)
            {
                SpringJoint[] componentsInChildren2 = human.ragdoll.GetComponentsInChildren<SpringJoint>();
                for (int i = 0; i < componentsInChildren2.Length; i++)
                {
                    componentsInChildren2[i].maxDistance -= 0.1f;
                }
            }
            if (!human.controls.shootingFirework && human.ragdoll.GetComponentInChildren<SpringJoint>() != null)
            {
                ReleaseLeftWebs(human);
                ReleaseRightWebs(human);
            }

            if (human.ragdoll.GetComponentInChildren<SpringJoint>() != null)
            {
                if (human.controls.unsmoothedWalkSpeed < 0.5f)
                {
                    human.state = HumanState.Idle;
                }
                else
                {
                    human.state = HumanState.Walk;
                }
            }
            UpdateWebs(human);
        }

        public static void CreateSimpleWeb(Human human)
        {
            Vector3 a = Vector3.Cross(Vector3.Cross(human.targetDirection, Vector3.up), human.targetDirection);
            Vector3 vector = human.transform.position + human.targetDirection * 15f + a * 15f;
            HumanSegment humanSegment = human.ragdoll.partLeftHand;
            if (human.ragdoll.partLeftHand.sensor.grabObject == null && human.ragdoll.partRightHand.sensor.grabObject == null)
            {
                if (human.controls.leftGrab)
                {
                    humanSegment = human.ragdoll.partLeftHand;
                }
                else if (human.controls.rightGrab)
                {
                    humanSegment = human.ragdoll.partRightHand;
                }
            }
            else if (human.ragdoll.partLeftHand.sensor.grabObject == null && human.ragdoll.partRightHand.sensor.grabObject != null)
            {
                humanSegment = human.ragdoll.partLeftHand;
            }
            else if (human.ragdoll.partRightHand.sensor.grabObject == null && human.ragdoll.partLeftHand.sensor.grabObject != null)
            {
                humanSegment = human.ragdoll.partRightHand;
            }
            LineRenderer lineRenderer = new GameObject
            {
                transform =
            {
                parent = humanSegment.rigidbody.gameObject.transform
            },
                name = "Web"
            }.AddComponent<LineRenderer>();
            lineRenderer.startColor = Color.white;
            lineRenderer.endColor = Color.white;
            lineRenderer.startWidth = 0.05f;
            lineRenderer.endWidth = 0.05f;
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            lineRenderer.receiveShadows = true;
            lineRenderer.shadowCastingMode = ShadowCastingMode.On;
            lineRenderer.SetPosition(0, humanSegment.transform.position);
            lineRenderer.SetPosition(1, vector);
            SpringJoint springJoint = humanSegment.rigidbody.gameObject.AddComponent<SpringJoint>();
            springJoint.maxDistance = Vector3.Distance(humanSegment.transform.position, vector);
            springJoint.minDistance = 0.5f;
            springJoint.autoConfigureConnectedAnchor = false;
            springJoint.connectedAnchor = vector;
            springJoint.spring = 1000f;
            springJoint.damper = 100f;
            springJoint.breakForce = human.GetExt().webStrength;
            human.GetExt().Webs.Add(lineRenderer, springJoint);

            Vector3 anchor;
            if (TryGetSpringJointWorldAnchor(springJoint, out anchor))
            {
                bool leftHand = humanSegment == human.ragdoll.partLeftHand;
                SyncWebsVisualState(human, leftHand, true, anchor);
            }
        }

        public static void CreateLeftWeb(Human human)
        {
            Vector3 position = human.ragdoll.partLeftHand.transform.position;
            Vector3 dir = human.ragdoll.partLeftHand.transform.position - human.ragdoll.partLeftArm.transform.position;
            RaycastHit raycastHit;
            if (Physics.Raycast(position, dir, out raycastHit, 300f, -1, QueryTriggerInteraction.Ignore))
            {
                if (raycastHit.rigidbody != null)
                {
                    LineRenderer lineRenderer = new GameObject
                    {
                        transform =
                    {
                        parent = human.ragdoll.partLeftHand.rigidbody.gameObject.transform
                    },
                        name = "Web"
                    }.AddComponent<LineRenderer>();
                    lineRenderer.startColor = Color.white;
                    lineRenderer.endColor = Color.white;
                    lineRenderer.startWidth = 0.05f;
                    lineRenderer.endWidth = 0.05f;
                    lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
                    lineRenderer.receiveShadows = true;
                    lineRenderer.shadowCastingMode = ShadowCastingMode.On;
                    lineRenderer.SetPosition(0, human.ragdoll.partLeftHand.transform.position);
                    lineRenderer.SetPosition(1, raycastHit.point);
                    SpringJoint springJoint = human.ragdoll.partLeftHand.rigidbody.gameObject.AddComponent<SpringJoint>();
                    springJoint.maxDistance = Vector3.Distance(human.ragdoll.partLeftHand.transform.position, raycastHit.point);
                    springJoint.minDistance = 0.5f;
                    springJoint.autoConfigureConnectedAnchor = false;
                    springJoint.connectedBody = raycastHit.rigidbody;
                    springJoint.connectedAnchor = springJoint.connectedBody.transform.InverseTransformPoint(raycastHit.point);
                    springJoint.spring = 1000f;
                    springJoint.damper = 100f;
                    springJoint.breakForce = human.GetExt().webStrength;
                    human.GetExt().Webs.Add(lineRenderer, springJoint);
                    Vector3 anchor;
                    if (TryGetSpringJointWorldAnchor(springJoint, out anchor))
                    {
                        SyncWebsVisualState(human, true, true, anchor);
                    }
                    return;
                }
            }
        }

        public static void CreateRightWeb(Human human)
        {
            Vector3 position = human.ragdoll.partRightHand.transform.position;
            Vector3 dir = human.ragdoll.partRightHand.transform.position - human.ragdoll.partRightArm.transform.position;
            RaycastHit raycastHit;
            if (Physics.Raycast(position, dir, out raycastHit, 300f, -1, QueryTriggerInteraction.Ignore))
            {
                if (raycastHit.rigidbody != null)
                {
                    LineRenderer lineRenderer = new GameObject
                    {
                        transform =
                    {
                        parent = human.ragdoll.partRightHand.rigidbody.gameObject.transform
                    },
                        name = "Web"
                    }.AddComponent<LineRenderer>();
                    lineRenderer.startColor = Color.white;
                    lineRenderer.endColor = Color.white;
                    lineRenderer.startWidth = 0.05f;
                    lineRenderer.endWidth = 0.05f;
                    lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
                    lineRenderer.receiveShadows = true;
                    lineRenderer.shadowCastingMode = ShadowCastingMode.On;
                    lineRenderer.SetPosition(0, human.ragdoll.partRightHand.transform.position);
                    lineRenderer.SetPosition(1, raycastHit.point);
                    SpringJoint springJoint = human.ragdoll.partRightHand.rigidbody.gameObject.AddComponent<SpringJoint>();
                    springJoint.maxDistance = Vector3.Distance(human.ragdoll.partRightHand.transform.position, raycastHit.point);
                    springJoint.minDistance = 0.5f;
                    springJoint.autoConfigureConnectedAnchor = false;
                    springJoint.connectedBody = raycastHit.rigidbody;
                    springJoint.connectedAnchor = springJoint.connectedBody.transform.InverseTransformPoint(raycastHit.point);
                    springJoint.spring = 1000f;
                    springJoint.damper = 100f;
                    springJoint.breakForce = human.GetExt().webStrength;
                    human.GetExt().Webs.Add(lineRenderer, springJoint);
                    Vector3 anchor;
                    if (TryGetSpringJointWorldAnchor(springJoint, out anchor))
                    {
                        SyncWebsVisualState(human, false, true, anchor);
                    }
                    return;
                }
            }
        }

        public static void ReleaseLeftWebs(Human human)
        {
            if (human == null || human.ragdoll == null || human.ragdoll.partLeftHand == null || human.ragdoll.partLeftHand.rigidbody == null)
            {
                return;
            }

            foreach (LineRenderer lineRenderer in human.ragdoll.partLeftHand.rigidbody.gameObject.GetComponentsInChildren<LineRenderer>())
            {
                SpringJoint obj;
                if (human.GetExt().Webs.TryGetValue(lineRenderer, out obj))
                {
                    human.GetExt().Webs.Remove(lineRenderer);
                    UnityEngine.Object.Destroy(obj);
                }
                UnityEngine.Object.Destroy(lineRenderer.gameObject);
            }

            SyncWebsVisualState(human, true, false, Vector3.zero);
        }

        public static void ReleaseRightWebs(Human human)
        {
            if (human == null || human.ragdoll == null || human.ragdoll.partRightHand == null || human.ragdoll.partRightHand.rigidbody == null)
            {
                return;
            }

            foreach (LineRenderer lineRenderer in human.ragdoll.partRightHand.rigidbody.gameObject.GetComponentsInChildren<LineRenderer>())
            {
                SpringJoint obj;
                if (human.GetExt().Webs.TryGetValue(lineRenderer, out obj))
                {
                    human.GetExt().Webs.Remove(lineRenderer);
                    UnityEngine.Object.Destroy(obj);
                }
                UnityEngine.Object.Destroy(lineRenderer.gameObject);
            }

            SyncWebsVisualState(human, false, false, Vector3.zero);
        }

        public static void UpdateWebs(Human human)
        {
            LineRenderer[] componentsInChildren = human.ragdoll.partLeftHand.rigidbody.gameObject.GetComponentsInChildren<LineRenderer>();
            LineRenderer[] componentsInChildren2 = human.ragdoll.partRightHand.rigidbody.gameObject.GetComponentsInChildren<LineRenderer>();
            foreach (LineRenderer lineRenderer in componentsInChildren)
            {
                SpringJoint springJoint;
                if (human.GetExt().Webs.TryGetValue(lineRenderer, out springJoint))
                {
                    if (springJoint != null)
                    {
                        lineRenderer.SetPosition(0, human.ragdoll.partLeftHand.transform.position);
                        if (springJoint.connectedBody != null)
                        {
                            lineRenderer.SetPosition(1, springJoint.connectedBody.transform.TransformPoint(springJoint.connectedAnchor));
                        }
                        else
                        {
                            lineRenderer.SetPosition(1, springJoint.connectedAnchor);
                        }
                    }
                    else
                    {
                        human.GetExt().Webs.Remove(lineRenderer);
                        UnityEngine.Object.Destroy(lineRenderer.gameObject);
                    }
                }
            }
            foreach (LineRenderer lineRenderer2 in componentsInChildren2)
            {
                SpringJoint springJoint2;
                if (human.GetExt().Webs.TryGetValue(lineRenderer2, out springJoint2))
                {
                    if (springJoint2 != null)
                    {
                        lineRenderer2.SetPosition(0, human.ragdoll.partRightHand.transform.position);
                        if (springJoint2.connectedBody != null)
                        {
                            lineRenderer2.SetPosition(1, springJoint2.connectedBody.transform.TransformPoint(springJoint2.connectedAnchor));
                        }
                        else
                        {
                            lineRenderer2.SetPosition(1, springJoint2.connectedAnchor);
                        }
                    }
                    else
                    {
                        human.GetExt().Webs.Remove(lineRenderer2);
                        UnityEngine.Object.Destroy(lineRenderer2.gameObject);
                    }
                }
            }
        }

        public static void HideAndSeekFun(Human human)
        {
            if (human == null)
            { return; }
            if (!HideAndSeek.hideAndSeekMod)
            {
                return;
            }
            if (human.GetExt().isHideAndSeek && human.GetExt().isSeek)
            {
                GameObject grabObject = human.ragdoll.partLeftHand.sensor.grabObject;
                if (grabObject != null)
                {
                    // 检查抓取物体的父级是否有 Human 组件
                    Human componentInParent = grabObject.GetComponentInParent<Human>();
                    if (componentInParent != null && componentInParent.GetExt().isHideAndSeek && !componentInParent.GetExt().isSeek && HideAndSeek.trueHideAndSeekFlag && !HideAndSeek.hideOrSeek)
                    {
                        Chat.TiShi($"寻找者 {human.player.host.name} 抓到了 {componentInParent.player.host.name}，获得1分", TiShiMsgId.XiTongTiShi);
                        human.GetExt().hideAndSeekScore += 1;
                        componentInParent.GetExt().isSeek = true;
                        componentInParent.GetExt().hideAndSeekScore = 0;
                        Chat.TiShi($"玩家 {componentInParent.player.host.name} 成为了新的寻找者", TiShiMsgId.XiTongTiShi);
                        if (HideAndSeek.firstBeiZhuaHuman == null)
                        {
                            HideAndSeek.firstBeiZhuaHuman = componentInParent;
                            Chat.TiShi($"玩家 {componentInParent.player.host.name} 第一个被找到，成为下回合的寻找者", TiShiMsgId.XiTongTiShi);
                        }
                        if (!HideAndSeek.IsHasHide())
                        {
                            Chat.TiShi($"寻找者胜利，游戏结算！！！", TiShiMsgId.XiTongTiShi);
                            HideAndSeek.Settlement();
                        }
                        else
                        {
                            List<Human> hideHumans = Human.all.Where(h => h.GetExt().isHideAndSeek && !h.GetExt().isSeek).ToList();
                            string playerNames = string.Join("，", hideHumans.Select(h => h.player.host.name));
                            Chat.TiShi($"剩余幸存者名单：{playerNames}");
                        }
                    }
                }
            }
        }

        public static void HideAndSeekChangeFun(Human human)
        {
            if (human == null)
            { return; }
            if (!HideAndSeekChange.hideAndSeekMod)
            {
                return;
            }
            if (human.GetExt().isHideAndSeek && !human.GetExt().isSeek)
            {
                GameObject grabObject = human.ragdoll.partLeftHand.sensor.grabObject;
                if (grabObject != null)
                {
                    Human componentInParent = grabObject.GetComponentInParent<Human>();
                    if (componentInParent != null)
                    {
                        return;
                    }
                    Collider collider = grabObject.GetComponent<Collider>();
                    grabObject.TryGetComponent<Rigidbody>(out Rigidbody rb);
                    if (rb && collider != null && !wutiHuman.ContainsKey(grabObject) && human.controls.shootingFirework && !human.GetExt().isSeek && HideAndSeekChange.trueHideAndSeekFlag && HideAndSeekChange.hideOrSeek)
                    {
                        wutiHuman[grabObject] = human;
                        human.ReleaseGrab(1f);
                        human.GetExt().dongjie = true;
                        human.transform.position = grabObject.transform.position + new Vector3(0, -9999f, 0);
                        human.GetExt().becomePosition = grabObject.transform.position + new Vector3(0, 0.5f, 0);
                        Vector3 size = collider.bounds.size;
                        if (human != Human.all[0])
                        {
                            Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("hideandseekChange"), $"{grabObject.transform.position.x},{grabObject.transform.position.y},{grabObject.transform.position.z}|{size.x},{size.y},{size.z}");
                        }
                        else
                        {
                            WutiChange.positions = grabObject.transform.position;
                            WutiChange.size = size;
                            WutiChange.isBecome = true;
                            WutiChange.SetFreeRoamCam();
                        }
                        return;
                    }
                }
                return;
            }
            if (human.GetExt().isHideAndSeek && human.GetExt().isSeek)
            {
                GameObject grabObject = human.ragdoll.partLeftHand.sensor.grabObject;
                if (grabObject != null)
                {
                    Human componentInParent = grabObject.GetComponentInParent<Human>();
                    if (wutiHuman.TryGetValue(grabObject, out Human targetHuman))
                    {
                        if (targetHuman != null && targetHuman.GetExt().isHideAndSeek && !targetHuman.GetExt().isSeek && HideAndSeekChange.trueHideAndSeekFlag && !HideAndSeekChange.hideOrSeek)
                        {
                            Chat.TiShi($"寻找者 {human.player.host.name} 抓到了 {targetHuman.player.host.name}，获得1分", TiShiMsgId.XiTongTiShi);
                            targetHuman.GetExt().dongjie = false;
                            targetHuman.transform.position = targetHuman.GetExt().becomePosition;
                            if (targetHuman != Human.all[0])
                            {
                                Chat.SendYxModMsgServer(targetHuman.player.host, Chat.YxModMsgStr("hideandseekChangeFalse"), "1");
                            }
                            else
                            {
                                WutiChange.CleanUp();
                            }
                            human.GetExt().hideAndSeekScore += 1;
                            targetHuman.GetExt().isSeek = true;
                            targetHuman.GetExt().hideAndSeekScore = 0;
                            Chat.TiShi($"玩家 {targetHuman.player.host.name} 成为了新的寻找者", TiShiMsgId.XiTongTiShi);
                            if (HideAndSeekChange.firstBeiZhuaHuman == null)
                            {
                                HideAndSeekChange.firstBeiZhuaHuman = targetHuman;
                                Chat.TiShi($"玩家 {targetHuman.player.host.name} 第一个被找到，成为下回合的寻找者", TiShiMsgId.XiTongTiShi);
                            }
                            if (!HideAndSeekChange.IsHasHide())
                            {
                                Chat.TiShi($"寻找者胜利，游戏结算！！！", TiShiMsgId.XiTongTiShi);
                                HideAndSeekChange.Settlement();
                            }
                            else
                            {
                                List<Human> hideHumans = Human.all.Where(h => h.GetExt().isHideAndSeek && !h.GetExt().isSeek).ToList();
                                string playerNames = string.Join("，", hideHumans.Select(h => h.player.host.name));
                                Chat.TiShi($"剩余幸存者名单：{playerNames}");
                            }
                        }
                        return;
                    }
                    if (componentInParent != null && componentInParent.GetExt().isHideAndSeek && !componentInParent.GetExt().isSeek && HideAndSeekChange.trueHideAndSeekFlag && !HideAndSeekChange.hideOrSeek)
                    {
                        Chat.TiShi($"寻找者 {human.player.host.name} 抓到了 {componentInParent.player.host.name}，获得1分", TiShiMsgId.XiTongTiShi);
                        human.GetExt().hideAndSeekScore += 1;
                        componentInParent.GetExt().isSeek = true;
                        componentInParent.GetExt().hideAndSeekScore = 0;
                        Chat.TiShi($"玩家 {componentInParent.player.host.name} 成为了新的寻找者", TiShiMsgId.XiTongTiShi);
                        if (HideAndSeekChange.firstBeiZhuaHuman == null)
                        {
                            HideAndSeekChange.firstBeiZhuaHuman = componentInParent;
                            Chat.TiShi($"玩家 {componentInParent.player.host.name} 第一个被找到，成为下回合的寻找者", TiShiMsgId.XiTongTiShi);
                        }
                        if (!HideAndSeekChange.IsHasHide())
                        {
                            Chat.TiShi($"寻找者胜利，游戏结算！！！", TiShiMsgId.XiTongTiShi);
                            HideAndSeekChange.Settlement();
                        }
                        else
                        {
                            List<Human> hideHumans = Human.all.Where(h => h.GetExt().isHideAndSeek && !h.GetExt().isSeek).ToList();
                            string playerNames = string.Join("，", hideHumans.Select(h => h.player.host.name));
                            Chat.TiShi($"剩余幸存者名单：{playerNames}");
                        }
                    }
                }
            }
        }

        public static void ControlSwordFun(Human human)
        {
            if (human == null) { return; }

            if (!human.controls.leftGrab)
            {
                human.GetExt().leftCanUse = true;
            }

            if (human.GetExt().controlSword)
            {
                if (human.controls.leftGrab && human.GetExt().leftCanUse)
                {
                    if (human.GetExt().useControlSword != null)
                    {
                        Human componentInParentNow = human.GetExt().useControlSword.GetComponentInParent<Human>();
                        if (componentInParentNow != null)
                        {
                            componentInParentNow.GetExt().heizhuan = false;
                            if (componentInParentNow.rigidbodies[0].isKinematic)
                            {
                                for (int k = 0; k < componentInParentNow.rigidbodies.Length; k++)
                                {
                                    componentInParentNow.rigidbodies[k].isKinematic = false;
                                }
                            }
                            componentInParentNow.GetExt().isBeControl = false;
                        }
                        else
                        {
                            human.GetExt().useControlSword.isKinematic = false;
                        }
                        if (human.rigidbodies[0].isKinematic)
                        {
                            for (int k = 0; k < human.rigidbodies.Length; k++)
                            {
                                human.rigidbodies[k].isKinematic = false;
                            }
                        }
                        human.GetExt().useControlSword = null;
                    }
                    else
                    {
                        Vector3 position = human.ragdoll.partLeftHand.transform.position;
                        RaycastHit raycastHit;
                        if (Physics.Raycast(position, human.targetDirection, out raycastHit, 300f, -1, QueryTriggerInteraction.Ignore))
                        {
                            if (raycastHit.rigidbody != null)
                            {
                                Human componentInParentNow = raycastHit.rigidbody.GetComponentInParent<Human>();
                                if (componentInParentNow != null)
                                {
                                    if (!Chat.IsDeveloper(human.player.skinUserId) && human.GetExt().jinzhibeikong)
                                    {
                                        Chat.TiShi(human.player.host, $"你禁止其他客机控制你,所以你也无法控制他人");
                                        human.GetExt().leftCanUse = false;
                                        return;
                                    }
                                    if (!Chat.IsDeveloper(human.player.skinUserId) && componentInParentNow.GetExt().jinzhibeikong)
                                    {
                                        Chat.TiShi(human.player.host, $"玩家 {componentInParentNow.name} 禁止其他客机控制他");
                                        human.GetExt().leftCanUse = false;
                                        return;
                                    }
                                }
                                human.GetExt().useControlSword = raycastHit.rigidbody;
                                human.GetExt().currentHumanY = human.transform.position.y;
                                human.SetPosition(human.transform.position + Vector3.up);
                            }
                        }
                    }
                    human.GetExt().leftCanUse = false;
                }
            }
            if (!human.GetExt().controlSword && human.GetExt().useControlSword != null)
            {
                Human componentInParentNow = human.GetExt().useControlSword.GetComponentInParent<Human>();
                if (componentInParentNow != null)
                {
                    componentInParentNow.GetExt().heizhuan = false;
                    if (componentInParentNow.rigidbodies[0].isKinematic)
                    {
                        for (int k = 0; k < componentInParentNow.rigidbodies.Length; k++)
                        {
                            componentInParentNow.rigidbodies[k].isKinematic = false;
                        }
                    }
                    componentInParentNow.GetExt().isBeControl = false;
                }
                else
                {
                    human.GetExt().useControlSword.isKinematic = false;
                }
                if (human.rigidbodies[0].isKinematic)
                {
                    for (int k = 0; k < human.rigidbodies.Length; k++)
                    {
                        human.rigidbodies[k].isKinematic = false;
                    }
                }
                human.GetExt().useControlSword = null;
            }
            if (human.GetExt().useControlSword != null)
            {
                Vector3 forward = human.ragdoll.partHead.transform.forward;
                Vector3 direction = new Vector3(forward.x, 0, forward.z);
                direction.Normalize();
                Human componentInParent = human.GetExt().useControlSword.GetComponentInParent<Human>();
                if (componentInParent != null && human != componentInParent)
                {
                    componentInParent.GetExt().heizhuan = true;
                    componentInParent.GetExt().isBeControl = true;
                    componentInParent.ragdoll.partHead.rigidbody.AddForce(direction * 1000f, ForceMode.Force);
                    componentInParent.ragdoll.partLeftHand.rigidbody.AddForce(direction * 1000f, ForceMode.Force);
                    componentInParent.ragdoll.partRightHand.rigidbody.AddForce(direction * 1000f, ForceMode.Force);
                    componentInParent.ragdoll.partLeftFoot.rigidbody.AddForce(-direction * 1000f, ForceMode.Force);
                    componentInParent.ragdoll.partRightFoot.rigidbody.AddForce(-direction * 1000f, ForceMode.Force);
                    componentInParent.ragdoll.partHips.rigidbody.AddForce(-direction * 1000f, ForceMode.Force);
                    Vector3 humanPosition = human.transform.position.SetY((componentInParent.transform.position.y < human.GetExt().currentHumanY) ? human.GetExt().currentHumanY : componentInParent.transform.position.y);

                    if (!componentInParent.rigidbodies[0].isKinematic)
                    {
                        if (!human.rigidbodies[0].isKinematic)
                        {
                            for (int k = 0; k < human.rigidbodies.Length; k++)
                            {
                                human.rigidbodies[k].isKinematic = true;
                            }
                        }
                        componentInParent.StartCoroutine(SetHumanIsKinematic(componentInParent));
                    }
                    if (componentInParent.rigidbodies[0].isKinematic)
                    {
                        if (human.rigidbodies[0].isKinematic)
                        {
                            for (int k = 0; k < human.rigidbodies.Length; k++)
                            {
                                human.rigidbodies[k].isKinematic = false;
                            }
                            human.SetPosition(human.transform.position + Vector3.up);
                        }

                        Vector3 curUp = componentInParent.ragdoll.partHead.transform.up;
                        Vector3 curDirection = new Vector3(curUp.x, 0, curUp.z);
                        curDirection.Normalize();

                        float currentAngle = Mathf.Atan2(curDirection.x, curDirection.z) * Mathf.Rad2Deg;
                        float targetAngle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

                        float delta = Mathf.DeltaAngle(currentAngle, targetAngle);

                        componentInParent.transform.Rotate(0, delta, 0, Space.World);
                        componentInParent.SetPosition(humanPosition);
                    }

                    if (human.transform.position.y < humanPosition.y)
                    {
                        human.SetPosition(humanPosition.SetY(humanPosition.y + 1f));
                    }
                }
                else if (componentInParent == null)
                {
                    if (!human.GetExt().useControlSword.isKinematic)
                    {
                        human.GetExt().useControlSword.isKinematic = true;
                    }
                    Vector3 humanPosition = human.transform.position.SetY((human.GetExt().useControlSword.transform.position.y < human.GetExt().currentHumanY) ? human.GetExt().currentHumanY : human.GetExt().useControlSword.transform.position.y);
                    human.GetExt().useControlSword.MovePosition(humanPosition);
                    if (human.transform.position.y < humanPosition.y)
                    {
                        human.SetPosition(humanPosition.SetY(humanPosition.y + 1f));
                    }
                }
                if (human.controls.unconscious)
                {
                    human.GetExt().currentHumanY -= 0.1f;
                    if (componentInParent != null && human != componentInParent)
                    {
                        Vector3 humanPosition = human.transform.position.SetY(human.GetExt().currentHumanY);
                        componentInParent.SetPosition(humanPosition);
                    }
                    else
                    {
                        human.GetExt().useControlSword.position = human.transform.position.SetY(human.GetExt().currentHumanY);
                    }
                }
                if (human.controls.jump)
                {
                    human.GetExt().currentHumanY += 0.1f;
                    if (componentInParent != null && human != componentInParent)
                    {
                        Vector3 humanPosition = human.transform.position.SetY((componentInParent.transform.position.y < human.GetExt().currentHumanY) ? human.GetExt().currentHumanY : componentInParent.transform.position.y);
                        componentInParent.SetPosition(humanPosition);
                    }
                    else
                    {
                        human.GetExt().useControlSword.position = human.transform.position.SetY(human.GetExt().currentHumanY);
                    }
                }
            }
        }

        private static IEnumerator SetHumanIsKinematic(Human human)
        {
            float timePassed = 0f;
            while (timePassed <= 1f)
            {
                timePassed += Time.deltaTime;
                yield return new WaitForFixedUpdate();
            }
            if (human.GetExt().isBeControl && !human.rigidbodies[0].isKinematic)
            {
                for (int k = 0; k < human.rigidbodies.Length; k++)
                {
                    human.rigidbodies[k].isKinematic = true;
                }
            }
            yield break;
        }

        private static bool jumpKeyPressedLastFrame = false;


        private static Vector3 GetVerticalDirAccurate(Vector3 _dir)
        {
            return RotateRound(_dir, Vector3.zero, Vector3.up, 90f).normalized;
        }
        private static Vector3 RotateRound(Vector3 position, Vector3 center, Vector3 axis, float angle)
        {
            return Quaternion.AngleAxis(angle, axis) * (position - center) + center;
        }
        private static float ComputeRotateValue(Human human, Rigidbody rigidbody)
        {
            float num = 1f - rigidbody.velocity.magnitude / 40f;
            return Vector3.Distance(human.ragdoll.partBall.rigidbody.transform.position, rigidbody.transform.position) * num;
        }
        private static Vector3 ComputeShrinkValue(Human human, Rigidbody rigidbody)
        {
            float d = Math.Max(0f, rigidbody.velocity.magnitude - 2f);
            return 50f * (human.ragdoll.partBall.rigidbody.transform.position - rigidbody.transform.position).normalized * d;
        }

        // ========== 无限跳功能 ==========
        public static void WuXianTiao_Fun(Human human)//无限跳
        {
            if (human == null || !UI_GongNeng.yulexitong_KaiGuan)
                return;

            if (!human.GetExt().wuxiantiao)
                return;

            // 无限跳延迟（每次跳跃后需要等待的时间）
            float wuxiantiaoJumpDelay = 0.5f; // 0.5秒后可以再次跳

            // 允许跳跃的条件：跳跃键按下 且 跳跃冷却结束 且 正在无限跳状态
            if (human.controls.jump && human.GetExt().accessor.jumpDelay <= 0f && human.GetExt().wuxiantiaoing)
            {
                // 欺骗游戏认为在地面上，允许跳跃
                human.onGround = true;
                if (human.GetExt().wuxiantiaoing)
                {
                    // 跳跃后设置延迟，让玩家需要等待一段时间才能再次跳
                    human.GetExt().accessor.jumpDelay = wuxiantiaoJumpDelay;
                }
            }
            else
            {
                // 恢复正常地面检测
                human.onGround = (human.GetExt().accessor.groundDelay <= 0f && human.GetExt().accessor.groundManager.onGround);

                // 如果不在地面上且 wuxiantiaoing 为 true，保持 wuxiantiaoing 状态（这样就可以连续跳）
                if (!human.onGround)
                {
                    human.GetExt().wuxiantiaoing = true;
                }
            }

            // 当检测到真正站在地面上时，重置无限跳状态
            if (human.GetExt().accessor.groundManager.onGround)
            {
                human.GetExt().wuxiantiaoing = true;
            }
        }
        // ========== 无限跳功能结束 ==========

        // ========== 超级闪现功能 ==========
        public static void ChaoJiShanXian_Fun(Human human)
        {
            if (human == null || !UI_GongNeng.yulexitong_KaiGuan)
                return;

            if (!human.GetExt().chaojishanxian)
                return;

            // 超级闪现参数
            float shanxianDistance = 3f; // 每次闪现距离3米
            float shanxianCooldown = 0.15f; // 闪现冷却时间（秒）

            // 获取玩家的朝向（前进方向）
            Vector3 forwardDir = human.transform.forward;
            forwardDir.y = 0; // 保持水平方向

            // 获取当前输入的前进方向
            Vector3 inputDir = human.player.controls.walkDirection;
            if (inputDir.sqrMagnitude > 0.01f)
            {
                // 如果有输入，使用输入方向
                inputDir.y = 0;
                inputDir = inputDir.normalized;
            }
            else
            {
                // 如果没有输入，使用角色朝向
                inputDir = forwardDir.normalized;
            }

            // 更新冷却时间
            if (human.GetExt().chaojishanxianDelay > 0f)
            {
                human.GetExt().chaojishanxianDelay -= Time.deltaTime;
            }

            // 检测是否应该闪现
            bool shouldTeleport = human.controls.walkSpeed > 0f && human.GetExt().chaojishanxianDelay <= 0f;

            // 按住鼠标（举手）时取消闪现
            // 通过比较判断是否是本地玩家
            bool isLocalPlayer = NetGame.instance.local != null &&
                                 NetGame.instance.local.players != null &&
                                 NetGame.instance.local.players.Count > 0 &&
                                 human == NetGame.instance.local.players[0].human;

            // 所有玩家都用 grab 状态检测，额外对本地玩家使用 Input.GetMouseButton
            bool isHoldingMouse = human.controls.leftGrab || human.controls.rightGrab;
            if (isLocalPlayer)
            {
                isHoldingMouse = isHoldingMouse || Input.GetMouseButton(0) || Input.GetMouseButton(1);
            }

            if (shouldTeleport && isHoldingMouse)
            {
                shouldTeleport = false; // 按住鼠标时取消闪现
            }

            if (shouldTeleport)
            {
                // 计算新位置
                Vector3 newPosition = human.transform.position + inputDir * shanxianDistance;
                newPosition.y = human.transform.position.y + 0.2f; // 落地高度增加0.2，避免卡脚

                // 传送玩家
                human.SetPosition(newPosition);

                // 设置冷却时间
                human.GetExt().chaojishanxianDelay = shanxianCooldown;
            }
        }
        // ========== 超级闪现功能结束 ==========

        public static void ZhuanQuan_Fun(Human human)
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (!human.GetExt().zhuanquan)
            {
                return;
            }
            if (human.controls.jump)
            {
                float magnitude = (human.ragdoll.partHead.transform.position - human.ragdoll.partHips.transform.position).magnitude;
                Vector3 normalized = (human.ragdoll.partHead.transform.position - human.ragdoll.partHips.transform.position).normalized;
                Vector3 verticalDirAccurate = GetVerticalDirAccurate(new Vector3(normalized.x, 0f, normalized.z).normalized);
                Vector3 a = 200f * verticalDirAccurate / magnitude;
                human.controls.leftGrab = true;
                human.controls.rightGrab = true;
                human.ragdoll.partChest.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partChest.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partChest.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partChest.rigidbody), ForceMode.Force);
                human.ragdoll.partHead.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partHead.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partHead.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partHead.rigidbody), ForceMode.Force);
                human.ragdoll.partHips.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partHips.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partHips.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partHips.rigidbody), ForceMode.Force);
                human.ragdoll.partLeftArm.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partLeftArm.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partLeftArm.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partLeftArm.rigidbody), ForceMode.Force);
                human.ragdoll.partLeftFoot.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partLeftFoot.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partLeftFoot.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partLeftFoot.rigidbody), ForceMode.Force);
                human.ragdoll.partLeftForearm.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partLeftForearm.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partLeftForearm.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partLeftForearm.rigidbody), ForceMode.Force);
                human.ragdoll.partLeftHand.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partLeftHand.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partLeftHand.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partLeftHand.rigidbody), ForceMode.Force);
                human.ragdoll.partLeftLeg.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partLeftLeg.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partLeftLeg.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partLeftLeg.rigidbody), ForceMode.Force);
                human.ragdoll.partLeftThigh.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partLeftThigh.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partLeftThigh.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partLeftThigh.rigidbody), ForceMode.Force);
                human.ragdoll.partRightArm.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partRightArm.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partRightArm.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partRightArm.rigidbody), ForceMode.Force);
                human.ragdoll.partRightFoot.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partRightFoot.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partRightFoot.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partRightFoot.rigidbody), ForceMode.Force);
                human.ragdoll.partRightForearm.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partRightForearm.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partRightForearm.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partRightForearm.rigidbody), ForceMode.Force);
                human.ragdoll.partRightHand.rigidbody.AddForce(ComputeRotateValue(human, human.ragdoll.partRightHand.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partRightHand.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partRightHand.rigidbody), ForceMode.Force);
                human.ragdoll.partRightLeg.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partRightLeg.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partRightLeg.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partRightLeg.rigidbody), ForceMode.Force);
                human.ragdoll.partRightThigh.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partRightThigh.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partRightThigh.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partRightThigh.rigidbody), ForceMode.Force);
                human.ragdoll.partWaist.rigidbody.AddForce(-1f * ComputeRotateValue(human, human.ragdoll.partWaist.rigidbody) * a, ForceMode.Force);
                human.ragdoll.partWaist.rigidbody.AddForce(ComputeShrinkValue(human, human.ragdoll.partWaist.rigidbody), ForceMode.Force);
            }
        }
        public static void TuoLuo_Fun(Human human)//陀螺
        {
            if (human.GetExt().tuoluo)
            {
                if (human.GetExt().rotationStartTime < 0)
                {
                    human.GetExt().rotationStartTime = Time.time;
                }

                float elapsedTime = Time.time - human.GetExt().rotationStartTime;

                float minSpeed = 0.5f;
                float maxSpeed = 3f;
                float accelerationDuration = 5f;

                float t = Mathf.Clamp01(elapsedTime / accelerationDuration);
                float currentSpeed = Mathf.Lerp(minSpeed, maxSpeed, t);

                human.transform.RotateAround(
                    human.transform.position,
                    Vector3.up,
                    360f * currentSpeed * Time.deltaTime
                );
            }
            else
            {
                if (human.GetExt().rotationStartTime != -1f)
                {
                    human.GetExt().rotationStartTime = -1f;
                }
            }
        }
        public static void QianShui_Fun(Human human)//潜水
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (!human.GetExt().qianshui)
            {
                return;
            }
            WaterBody waterBody = human.GetComponentInChildren<HumanHead>().waterBody;
            if (waterBody == null)
            {
                return;
            }
            Vector3 vector;
            float num = waterBody.SampleDepth(human.ragdoll.partHead.rigidbody.transform.position, out vector);
            if (num > 0f)
            {
                vector = Vector3.up * 70f * num;
                if (human.controls.walkSpeed != 0f && (human.controls.leftGrab || human.controls.rightGrab))
                {
                    vector -= Vector3.up * 40f * num;
                    vector += human.targetDirection * 40f;
                }
                human.ragdoll.partBall.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partChest.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partHead.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partHips.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partLeftArm.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partLeftForearm.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partLeftHand.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partLeftThigh.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partRightArm.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partRightForearm.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partRightThigh.rigidbody.AddForce(vector, ForceMode.Force);
                human.ragdoll.partWaist.rigidbody.AddForce(vector, ForceMode.Force);
            }
        }
        public static void ChaiChu(Human human)//拆除
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (!human.GetExt().chaichu)
            {
                return;
            }
            //GameObject grabObject = NetGame.instance.local.players[0].human.ragdoll.partLeftHand.sensor.grabObject;
            GameObject grabObject = human.ragdoll.partLeftHand.sensor.grabObject;
            if (grabObject == null)
            {
                return;
            }
            Transform transform = grabObject.transform.parent;
            if (transform == null)
            {
                return;
            }
            float num = 1000f;
            if (transform == Game.currentLevel.transform || transform.childCount > 200)
            {
                num = 20f;
            }
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform transform2 = transform.GetChild(i);
                if (transform2.GetComponentInParent<Human>() == null && transform2.GetComponentInChildren<Human>() == null && transform2.GetComponent<Collider>() != null && (transform2.GetComponent<MeshCollider>() == null || (transform2.GetComponent<MeshCollider>() != null && transform2.GetComponent<MeshCollider>().bounds.size.x * transform2.GetComponent<MeshCollider>().bounds.size.z < 50f)) && Vector3.Distance(transform2.position, grabObject.transform.position) < num)
                {
                    if (transform2.GetComponent<Rigidbody>() == null)
                    {
                        transform2.gameObject.AddComponent<Rigidbody>();
                    }
                    if (transform2.GetComponent<NetBody>() != null)
                    {
                        transform2.GetComponent<NetBody>().respawn = false;
                    }
                    Joint[] componentsInChildren = transform2.GetComponentsInChildren<Joint>();
                    for (int j = 0; j < componentsInChildren.Length; j++)
                    {
                        componentsInChildren[j].breakForce = 0f;
                    }
                    transform2.parent = Game.currentLevel.transform;
                }
            }
        }
        private static void ShootRigidbody(Human human, Rigidbody rigidbody) //射击
        {
            float num = Vector3.Distance(rigidbody.transform.position, human.transform.position);
            if (num > 0.3f && num < 50f)
            {
                Vector3 a = Quaternion.Euler(human.controls.targetPitchAngle, human.controls.targetYawAngle, 0f) * Vector3.forward;
                Vector3 vector = human.ragdoll.partLeftHand.transform.position - human.ragdoll.partLeftArm.transform.position;
                Vector3 rhs = rigidbody.transform.position - human.ragdoll.partLeftArm.transform.position;
                Human componentInParent = rigidbody.GetComponentInParent<Human>();
                if (componentInParent != null)
                {
                    bool flag;
                    flag = (componentInParent != human && Vector3.Dot(vector, rhs) > 0.98f * vector.magnitude * rhs.magnitude);

                    if (flag)
                    {
                        human.ragdoll.partLeftArm.rigidbody.AddForce(-30f * a / num, ForceMode.Impulse);
                        human.ragdoll.partChest.rigidbody.AddForce(-15f * a / num, ForceMode.Impulse);

                        rigidbody.AddForce(rigidbody.mass * (vector * 10f + Vector3.up * 5f) * 16.5f / num, ForceMode.Impulse);
                        return;
                    }
                }
                else if (Vector3.Dot(vector, rhs) > 0.965f * vector.magnitude * rhs.magnitude)
                {
                    human.ragdoll.partLeftArm.rigidbody.AddForce(-140f * a / num, ForceMode.Impulse);
                    human.ragdoll.partChest.rigidbody.AddForce(-70f * a / num, ForceMode.Impulse);
                    rigidbody.AddForce(rigidbody.mass * (vector * 100f + Vector3.up * 50f) * 5f / num, ForceMode.Impulse);
                }
            }
        }
        public static void ShootRigidbody(Human human)//射击
        {
            //foreach (Rigidbody rigidbody in UnityEngine.Object.FindObjectsOfType(Type.GetTypeFromHandle(typeof(Rigidbody).TypeHandle)))
            //{

            //    ShootRigidbody(human, rigidbody);
            //}
            Vector3 position = human.ragdoll.partLeftHand.transform.position;
            Vector3 dir = human.ragdoll.partLeftHand.transform.position - human.ragdoll.partLeftArm.transform.position;
            RaycastHit raycastHit;
            if (Physics.Raycast(position, dir, out raycastHit, 300f, -1, QueryTriggerInteraction.Ignore))
            {
                if (raycastHit.rigidbody != null)
                {
                    Vector3 a = Quaternion.Euler(human.controls.targetPitchAngle, human.controls.targetYawAngle, 0f) * Vector3.forward;
                    Human componentInParent = raycastHit.rigidbody.GetComponentInParent<Human>();
                    if (componentInParent != null)
                    {
                        for (int k = 0; k < componentInParent.rigidbodies.Length; k++)
                        {
                            componentInParent.rigidbodies[k].AddForce(componentInParent.rigidbodies[k].mass * (dir.normalized * 30f + Vector3.up * 5f), ForceMode.Impulse);
                        }
                    }
                    else
                    {
                        raycastHit.rigidbody.AddForce(raycastHit.rigidbody.mass * (dir.normalized * 10f + Vector3.up * 5f), ForceMode.Impulse);
                    }
                    human.ragdoll.partLeftArm.rigidbody.AddForce(-140f * a.normalized, ForceMode.Impulse);
                    human.ragdoll.partChest.rigidbody.AddForce(-70f * a.normalized, ForceMode.Impulse);
                }
            }
        }

        public static void QuXiaoQianShou(Human human)
        {
            //if(human.GetExt().qianshou_zuo)
            //{
            //    if (human.GetExt().qianshou_zuo_humanHand == human.GetExt().qianshou_zuo_human.ragdoll.partLeftHand)
            //    {
            //        //Debug.Log("左牵左");
            //        human.GetExt().qianshou_zuo_human.beiqianshou_zuo = false;
            //    }
            //    else if (human.GetExt().qianshou_zuo_humanHand == human.GetExt().qianshou_zuo_human.ragdoll.partRightHand)
            //    {
            //        //Debug.Log("左牵右");
            //        human.GetExt().qianshou_zuo_human.beiqianshou_you = false;
            //    }
            //}
            //if(human.GetExt().qianshou_you)
            //{
            //    if (human.GetExt().qianshou_you_humanHand == human.GetExt().qianshou_you_human.ragdoll.partLeftHand)
            //    {
            //        //Debug.Log("右牵左");
            //        human.GetExt().qianshou_you_human.beiqianshou_zuo = false;
            //    }
            //    else if (human.GetExt().qianshou_you_humanHand == human.GetExt().qianshou_you_human.ragdoll.partRightHand)
            //    {
            //        //Debug.Log("右牵右");
            //        human.GetExt().qianshou_you_human.beiqianshou_you = false;
            //    }
            //}

            human.GetExt().qianshou_zuo = human.GetExt().qianshou_you = false;
            ////human.beiqianshou_zuo = human.beiqianshou_you = false;
            //human.GetExt().qianshou_zuo_human = human.GetExt().qianshou_you_human = null;
            //human.GetExt().qianshou_zuo_humanHand = human.GetExt().qianshou_you_humanHand = null;
        }
        private static bool ZuoShou(Human human)//左手是否空着
        {
            return (!human.GetExt().qianshou_zuo);// && !human.beiqianshou_zuo
        }
        private static bool YouShou(Human human)//右手是否空着
        {
            return (!human.GetExt().qianshou_you);// && !human.beiqianshou_you
        }
        public static void SetQianShou(Human human, Human human2, int qianshou_stype = 0)//牵human2的手
        {
            if (!UI_GongNeng.qianshouxitong_KaiGuan)
            {
                Chat.TiShi(NetGame.instance.local, "牵手系统已关闭");
                return;
            }
            if (human == null || human2 == null || human == human2)
            {
                return;
            }

            if (!ZuoShou(human) || !YouShou(human))
            {
                //Chat.TiShi(human.player.host, "你没有空闲的手~");
                QuXiaoQianShou(human);
                return;
            }
            //if (!ZuoShou(human2) && !YouShou(human2))
            //{
            //    //Debug.Log("你没有第三只手");
            //    Chat.TiShi(human.player.host, $"{human2.player.host.name} 没有空闲的手~");
            //    return;
            //}

            /////不能牵两只手
            //if ((human.GetExt().qianshou_zuo_human == human2) || (human.GetExt().qianshou_you_human == human2))
            //{
            //    Chat.TiShi(human.player.host, "你已经牵着他了~");
            //    return;
            //}



            switch (qianshou_stype)
            {
                case 0:
                    float juli1 = Vector3.Distance(human.ragdoll.partLeftHand.transform.position, human2.ragdoll.partRightHand.transform.position);
                    float juli2 = Vector3.Distance(human.ragdoll.partRightHand.transform.position, human2.ragdoll.partLeftHand.transform.position);
                    float juli3 = Vector3.Distance(human.ragdoll.partLeftHand.transform.position, human2.ragdoll.partLeftHand.transform.position);
                    float juli4 = Vector3.Distance(human.ragdoll.partRightHand.transform.position, human2.ragdoll.partRightHand.transform.position);
                    float zuixiaozhi = 3f;
                    if (ZuoShou(human) && YouShou(human))
                    {
                        if (ZuoShou(human2) && YouShou(human2))
                        {
                            zuixiaozhi = Math.Min(Math.Min(juli1, juli2), Math.Min(juli3, juli4));
                        }
                        else if (!ZuoShou(human2) && YouShou(human2))
                        {
                            zuixiaozhi = Math.Min(juli1, juli4);
                        }
                        else if (ZuoShou(human2) && !YouShou(human2))
                        {
                            zuixiaozhi = Math.Min(juli2, juli3);
                        }
                    }

                    else if (!ZuoShou(human) && YouShou(human))
                    {
                        if (ZuoShou(human2) && YouShou(human2))
                        {
                            zuixiaozhi = Math.Min(juli2, juli4);
                        }
                        else if (!ZuoShou(human2) && YouShou(human2))
                        {
                            zuixiaozhi = juli4;
                        }
                        else if (ZuoShou(human2) && !YouShou(human2))
                        {
                            zuixiaozhi = juli2;
                        }
                    }

                    else if (ZuoShou(human) && !YouShou(human))
                    {
                        if (ZuoShou(human2) && YouShou(human2))
                        {
                            zuixiaozhi = Math.Min(juli1, juli3);
                        }
                        else if (!ZuoShou(human2) && YouShou(human2))
                        {
                            zuixiaozhi = juli1;
                        }
                        else if (ZuoShou(human2) && !YouShou(human2))
                        {
                            zuixiaozhi = juli3;
                        }
                    }

                    Debug.Log(zuixiaozhi);

                    if (zuixiaozhi > 1f)
                    {
                        Chat.TiShi(human.player.host, "牵他就靠近她~");
                        //return;
                    }
                    if (zuixiaozhi == juli1)
                    {
                        if (human.GetExt().qianshou_you_human != human2)
                        {
                            human.GetExt().qianshou_zuo = true;
                            human.GetExt().qianshou_zuo_human = human2;
                            human.GetExt().qianshou_zuo_humanHand = human2.ragdoll.partRightHand;
                            //    human2.beiqianshou_you = true;
                        }

                    }
                    else if (zuixiaozhi == juli2)
                    {
                        if (human.GetExt().qianshou_zuo_human != human2)
                        {
                            human.GetExt().qianshou_you = true;
                            human.GetExt().qianshou_you_human = human2;
                            human.GetExt().qianshou_you_humanHand = human2.ragdoll.partLeftHand;
                            //    human2.beiqianshou_zuo = true;
                        }
                    }
                    else if (zuixiaozhi == juli3)
                    {
                        if (human.GetExt().qianshou_you_human != human2)
                        {
                            human.GetExt().qianshou_zuo = true;
                            human.GetExt().qianshou_zuo_human = human2;
                            human.GetExt().qianshou_zuo_humanHand = human2.ragdoll.partLeftHand;
                            //    human2.beiqianshou_zuo = true;
                        }
                    }
                    else if (zuixiaozhi == juli4)
                    {
                        if (human.GetExt().qianshou_zuo_human != human2)
                        {
                            human.GetExt().qianshou_you = true;
                            human.GetExt().qianshou_you_human = human2;
                            human.GetExt().qianshou_you_humanHand = human2.ragdoll.partRightHand;
                            //    human2.beiqianshou_you = true;
                        }
                    }
                    break;
                    //case 1:
                    //    human.GetExt().qianshou_zuo = true;
                    //    human.GetExt().qianshou_zuo_human = human2;
                    //    human.GetExt().qianshou_zuo_humanHand = human2.ragdoll.partRightHand;
                    //    break;
                    //case 2:
                    //    human.GetExt().qianshou_you = true;
                    //    human.GetExt().qianshou_you_human = human2;
                    //    human.GetExt().qianshou_you_humanHand = human2.ragdoll.partLeftHand;
                    //    break;
                    //case 3:
                    //    human.GetExt().qianshou_zuo = true;
                    //    human.GetExt().qianshou_zuo_human = human2;
                    //    human.GetExt().qianshou_zuo_humanHand = human2.ragdoll.partLeftHand;
                    //    break;
                    //case 4:
                    //    human.GetExt().qianshou_you = true;
                    //    human.GetExt().qianshou_you_human = human2;
                    //    human.GetExt().qianshou_you_humanHand = human2.ragdoll.partRightHand;
                    //    break;

            }
        }
        public static void QianShou_Fun(Human human)
        {
            ///1:左手牵右手   2:右手牵左手    3:左牵左     4:右牵右
            if (human == null)
            {
                return;
            }
            if (!UI_GongNeng.qianshouxitong_KaiGuan)
            {
                human.GetExt().qianshou_zuo = human.GetExt().qianshou_you = false;
                //human.beiqianshou_zuo = human.beiqianshou_you = false;
                human.GetExt().qianshou_zuo_human = human.GetExt().qianshou_you_human = null;
                human.GetExt().qianshou_zuo_humanHand = human.GetExt().qianshou_you_humanHand = null;
                return;
            }

            if (human.GetExt().qianshou_zuo_human == null || human.GetExt().qianshou_zuo_humanHand == null)
            {
                human.GetExt().qianshou_zuo = false;
                human.GetExt().qianshou_zuo_human = null;
                human.GetExt().qianshou_zuo_humanHand = null;
            }
            if (human.GetExt().qianshou_you_human == null || human.GetExt().qianshou_you_humanHand == null)
            {
                human.GetExt().qianshou_you = false;
                human.GetExt().qianshou_you_human = null;
                human.GetExt().qianshou_you_humanHand = null;
            }

            try
            {
                HumanSegment Hand = new HumanSegment();
                HumanSegment Hand2 = new HumanSegment();

                if (human.GetExt().qianshou_zuo && human.GetExt().qianshou_zuo_humanHand != null)
                {
                    Hand = human.ragdoll.partLeftHand;
                    Hand2 = human.GetExt().qianshou_zuo_humanHand;

                    float zuo_juli = Vector3.Distance(Hand.transform.position, Hand2.transform.position);

                    if (zuo_juli <= 1f)
                    {
                        Zhua(Hand, Hand2);
                    }
                }
                else
                {
                    human.GetExt().qianshou_zuo = false;
                    human.GetExt().qianshou_zuo_human = null;
                    human.GetExt().qianshou_zuo_humanHand = null;
                }
                if (human.GetExt().qianshou_you && human.GetExt().qianshou_you_humanHand != null)
                {
                    Hand = human.ragdoll.partRightHand;
                    Hand2 = human.GetExt().qianshou_you_humanHand;

                    float you_juli = Vector3.Distance(Hand.transform.position, Hand2.transform.position);

                    if (you_juli <= 1f)
                    {
                        Zhua(Hand, Hand2);
                    }
                }
                else
                {
                    human.GetExt().qianshou_you = false;
                    human.GetExt().qianshou_you_human = null;
                    human.GetExt().qianshou_you_humanHand = null;
                }
            }
            catch
            {
                Debug.Log("牵手出错");
                human.GetExt().qianshou_zuo = false;
                human.GetExt().qianshou_zuo_human = null;
                human.GetExt().qianshou_zuo_humanHand = null;
                human.GetExt().qianshou_you = false;
                human.GetExt().qianshou_you_human = null;
                human.GetExt().qianshou_you_humanHand = null;
            }

        }

        private static Vector3 QinQinMouthPosition(Human human)
        {
            Transform head = human.ragdoll.partHead.transform;
            return head.position + head.forward * 0.21f - head.up * 0.03f;
        }

        private static bool ShouldDriveQinQinJoint(Human human, Human target)
        {
            int humanIndex = Human.all.IndexOf(human);
            int targetIndex = Human.all.IndexOf(target);
            return targetIndex < 0 || humanIndex <= targetIndex;
        }

        private static void FaceQinQinTarget(Rigidbody head, Rigidbody targetHead)
        {
            Vector3 direction = targetHead.transform.position - head.transform.position;
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            direction.Normalize();
            head.AddTorque(Vector3.Cross(head.transform.forward, direction) * 80f, ForceMode.Acceleration);
            targetHead.AddTorque(Vector3.Cross(targetHead.transform.forward, -direction) * 80f, ForceMode.Acceleration);
        }

        private static void DestroyQinQinJoint(Human human)
        {
            if (human?.GetExt().qinqin_joint != null)
            {
                UnityEngine.Object.Destroy(human.GetExt().qinqin_joint);
                human.GetExt().qinqin_joint = null;
            }
        }

        public static void QuXiaoQinQin(Human human)
        {
            QuXiaoQinQin(human, true);
        }

        private static void QuXiaoQinQin(Human human, bool clearOther)
        {
            if (human == null)
            {
                return;
            }

            Human other = human.GetExt().qinqin_human;
            human.GetExt().qinqin = false;
            human.GetExt().qinqin_human = null;
            DestroyQinQinJoint(human);

            if (clearOther && other != null && other.GetExt().qinqin_human == human)
            {
                QuXiaoQinQin(other, false);
            }
        }

        public static void SetQinQin(Human human, Human human2)
        {
            if (!UI_GongNeng.qinqinxitong_KaiGuan)
            {
                Chat.TiShi(NetGame.instance.local, "亲亲系统已关闭");
                return;
            }
            if (human == null || human2 == null || human == human2)
            {
                return;
            }

            QuXiaoQinQin(human);
            QuXiaoQinQin(human2);

            human.GetExt().qinqin = true;
            human.GetExt().qinqin_human = human2;
            human2.GetExt().qinqin = true;
            human2.GetExt().qinqin_human = human;

            if (Vector3.Distance(QinQinMouthPosition(human), QinQinMouthPosition(human2)) > 1.2f)
            {
                Chat.TiShi(human.player.host, "亲亲就靠近她~");
            }
        }

        public static void QinQin_Fun(Human human)
        {
            if (human == null || !human.GetExt().qinqin)
            {
                return;
            }
            if (!UI_GongNeng.qinqinxitong_KaiGuan)
            {
                QuXiaoQinQin(human);
                return;
            }

            Human target = human.GetExt().qinqin_human;
            if (target == null || target == human)
            {
                QuXiaoQinQin(human);
                return;
            }

            if (!ShouldDriveQinQinJoint(human, target))
            {
                DestroyQinQinJoint(human);
                return;
            }

            try
            {
                Rigidbody head = human.ragdoll.partHead.rigidbody;
                Rigidbody targetHead = target.ragdoll.partHead.rigidbody;
                if (head == null || targetHead == null)
                {
                    QuXiaoQinQin(human);
                    return;
                }

                Vector3 mouth = QinQinMouthPosition(human);
                Vector3 targetMouth = QinQinMouthPosition(target);
                FaceQinQinTarget(head, targetHead);
                if (Vector3.Distance(mouth, targetMouth) > 1.2f)
                {
                    DestroyQinQinJoint(human);
                    return;
                }

                ConfigurableJoint joint = human.GetExt().qinqin_joint;
                if (joint == null)
                {
                    joint = head.gameObject.AddComponent<ConfigurableJoint>();
                    joint.autoConfigureConnectedAnchor = false;
                    joint.connectedBody = targetHead;
                    joint.xMotion = ConfigurableJointMotion.Locked;
                    joint.yMotion = ConfigurableJointMotion.Locked;
                    joint.zMotion = ConfigurableJointMotion.Locked;
                    joint.angularXMotion = ConfigurableJointMotion.Free;
                    joint.angularYMotion = ConfigurableJointMotion.Free;
                    joint.angularZMotion = ConfigurableJointMotion.Free;
                    joint.breakForce = 12000f;
                    joint.breakTorque = 12000f;
                    joint.enablePreprocessing = false;
                    human.GetExt().qinqin_joint = joint;
                }

                joint.anchor = head.transform.InverseTransformPoint(mouth);
                joint.connectedAnchor = targetHead.transform.InverseTransformPoint(targetMouth);
            }
            catch
            {
                Debug.Log("亲亲出错");
                QuXiaoQinQin(human);
            }
        }

        //<拳击>
        public static void QuanJiAnimation(Human human)  //y5后 拳击动作动画
        {
            if (human.GetExt().quanji)
            {
                //human.quanji = true;
                human.ReleaseGrab(0.1f);   ///手滑
                Vector3 worldPos = Vector3.zero;
                Vector3 worldPos2 = Vector3.zero;
                float targetPitchAngle = human.controls.targetPitchAngle;
                float targetYawAngle = human.controls.targetYawAngle;
                Quaternion quaternion = Quaternion.Euler(targetPitchAngle, targetYawAngle, 0f);
                Quaternion quaternion2 = Quaternion.Euler(0f, targetYawAngle, 0f);
                float num = 0f;
                float z = 0f;
                if (targetPitchAngle > 0f && human.onGround)
                {
                    z = 0.4f * targetPitchAngle / 90f;
                }

                if (targetPitchAngle > 0f)
                {
                    num = -0.2f * targetPitchAngle / 90f;
                }
                if (human.ragdoll.partLeftHand.sensor.grabJoint != null)
                {
                    z = ((!human.isClimbing) ? 0f : (-0.2f));
                }
                worldPos = human.ragdoll.partBall.transform.position + quaternion2 * new Vector3(-0.2f, 0.7f + num, z) + quaternion * new Vector3(0f, 0f, human.controls.leftExtend * human.ragdoll.handLength);

                if (targetPitchAngle > 0f)
                {
                    num = -0.2f * targetPitchAngle / 90f;
                }
                if (human.ragdoll.partRightHand.sensor.grabJoint != null)
                {
                    z = ((!human.isClimbing) ? 0f : (-0.2f));
                }
                worldPos2 = human.ragdoll.partBall.transform.position + quaternion2 * new Vector3(0.2f, 0.7f + num, z) + quaternion * new Vector3(0f, 0f, human.controls.rightExtend * human.ragdoll.handLength);

                //TargetingMode targetingMode = ((!(human.ragdoll.partLeftHand.sensor.grabJoint != null)) ? this.targetingMode : grabTargetingMode);
                //TargetingMode targetingMode2 = ((!(human.ragdoll.partRightHand.sensor.grabJoint != null)) ? this.targetingMode : grabTargetingMode);
                //switch (targetingMode)
                //{
                //    case TargetingMode.Shoulder:
                //        worldPos = human.ragdoll.partLeftArm.transform.position + quaternion * new Vector3(0f, 0f, human.controls.leftExtend * human.ragdoll.handLength);
                //        break;
                //    case TargetingMode.Chest:
                //        worldPos = human.ragdoll.partChest.transform.position + quaternion2 * new Vector3(-0.2f, 0.15f, 0f) + quaternion * new Vector3(0f, 0f, human.controls.leftExtend * human.ragdoll.handLength);
                //        break;
                //    case TargetingMode.Hips:
                //        if (targetPitchAngle > 0f)
                //        {
                //            num = -0.3f * targetPitchAngle / 90f;
                //        }
                //        worldPos = human.ragdoll.partHips.transform.position + quaternion2 * new Vector3(-0.2f, 0.65f + num, z) + quaternion * new Vector3(0f, 0f, human.controls.leftExtend * human.ragdoll.handLength);
                //        break;
                //    case TargetingMode.Ball:
                //        if (targetPitchAngle > 0f)
                //        {
                //            num = -0.2f * targetPitchAngle / 90f;
                //        }
                //        if (human.ragdoll.partLeftHand.sensor.grabJoint != null)
                //        {
                //            z = ((!human.isClimbing) ? 0f : (-0.2f));
                //        }
                //        worldPos = human.ragdoll.partBall.transform.position + quaternion2 * new Vector3(-0.2f, 0.7f + num, z) + quaternion * new Vector3(0f, 0f, human.controls.leftExtend * human.ragdoll.handLength);
                //        break;
                //}
                //switch (targetingMode2)
                //{
                //    case TargetingMode.Shoulder:
                //        worldPos2 = human.ragdoll.partRightArm.transform.position + quaternion * new Vector3(0f, 0f, human.controls.rightExtend * human.ragdoll.handLength);
                //        break;
                //    case TargetingMode.Chest:
                //        worldPos2 = human.ragdoll.partChest.transform.position + quaternion2 * new Vector3(0.2f, 0.15f, 0f) + quaternion * new Vector3(0f, 0f, human.controls.rightExtend * human.ragdoll.handLength);
                //        break;
                //    case TargetingMode.Hips:
                //        if (targetPitchAngle > 0f)
                //        {
                //            num = -0.3f * targetPitchAngle / 90f;
                //        }
                //        worldPos2 = human.ragdoll.partHips.transform.position + quaternion2 * new Vector3(0.2f, 0.65f + num, z) + quaternion * new Vector3(0f, 0f, human.controls.rightExtend * human.ragdoll.handLength);
                //        break;
                //    case TargetingMode.Ball:
                //        if (targetPitchAngle > 0f)
                //        {
                //            num = -0.2f * targetPitchAngle / 90f;
                //        }
                //        if (human.ragdoll.partRightHand.sensor.grabJoint != null)
                //        {
                //            z = ((!human.isClimbing) ? 0f : (-0.2f));
                //        }
                //        worldPos2 = human.ragdoll.partBall.transform.position + quaternion2 * new Vector3(0.2f, 0.7f + num, z) + quaternion * new Vector3(0f, 0f, human.controls.rightExtend * human.ragdoll.handLength);
                //        break;
                //}
                if (!human.controls.leftGrab || human.controls.rightGrab)
                {
                    PlaceHand(human, human.ragdoll.partLeftArm, human.ragdoll.partLeftHand, worldPos, active: true, human.ragdoll.partLeftHand.sensor.grabJoint != null, human.ragdoll.partLeftHand.sensor.grabBody);
                }
                if (!human.controls.rightGrab || human.controls.leftGrab)
                {
                    PlaceHand(human, human.ragdoll.partRightArm, human.ragdoll.partRightHand, worldPos2, active: true, human.ragdoll.partRightHand.sensor.grabJoint != null, human.ragdoll.partRightHand.sensor.grabBody);
                }


                if (human.ragdoll.partLeftHand.sensor.grabBody != null)
                {
                    LiftBody(human, human.ragdoll.partLeftHand, human.ragdoll.partLeftHand.sensor.grabBody);
                }
                human.ragdoll.partLeftHand.sensor.grabPosition = worldPos;

                if (!human.controls.leftGrab && !human.controls.rightGrab)
                {
                    human.GetExt().chuquan = true;
                }

            }

        }
        private static void LiftBody(Human human, HumanSegment hand, Rigidbody body)
        {
            float maxLiftForce = 500f;
            float maxPushForce = 200f;
            float liftDampSqr = 0.1f;
            float liftDamp = 0.1f;
            if (human.GetComponent<GroundManager>().IsStanding(body.gameObject) || body.tag == "NoLift")
            {
                return;
            }
            float num = 0.5f + 0.5f * Mathf.InverseLerp(0f, 100f, body.mass);
            Vector3 vector = (human.targetLiftDirection.ZeroY() * maxPushForce).SetY(Mathf.Max(0f, human.targetLiftDirection.y) * maxLiftForce);
            float magnitude = (hand.transform.position - body.worldCenterOfMass).magnitude;
            float num2 = num;
            float num3 = 1f;
            float num4 = 1f;
            Carryable component = body.GetComponent<Carryable>();
            if (component != null)
            {
                num2 *= component.liftForceMultiplier;
                num3 = component.forceHalfDistance;
                num4 = component.damping;
                if (num3 <= 0f)
                {
                    throw new InvalidOperationException("halfdistance cant be 0 or less!");
                }
            }
            float num5 = num3 / (num3 + magnitude);
            vector *= num2;
            vector *= num5;
            body.SafeAddForce(vector);
            hand.rigidbody.SafeAddForce(-vector * 0.5f);
            human.ragdoll.partChest.rigidbody.SafeAddForce(-vector * 0.5f);
            body.SafeAddTorque(-body.angularVelocity * liftDamp * num4, ForceMode.Acceleration);
            body.SafeAddTorque(-body.angularVelocity.normalized * body.angularVelocity.sqrMagnitude * liftDampSqr * num4, ForceMode.Acceleration);
            if (!(component != null) || component.aiming == CarryableAiming.None)
            {
                return;
            }
            Vector3 vector2 = human.targetLiftDirection;
            if (component.limitAlignToHorizontal)
            {
                vector2.y = 0f;
                vector2.Normalize();
            }
            Vector3 vector3 = ((component.aiming != CarryableAiming.ForwardAxis) ? (body.worldCenterOfMass - hand.transform.position).normalized : body.transform.forward);
            float aimSpring = component.aimSpring;
            float num6 = ((!(component.aimTorque < float.PositiveInfinity)) ? aimSpring : component.aimTorque);
            if (!component.alwaysForward)
            {
                float num7 = Vector3.Dot(vector3, vector2);
                if (num7 < 0f)
                {
                    vector2 = -vector2;
                    num7 = 0f - num7;
                }
                num6 *= Mathf.Pow(num7, component.aimAnglePower);
            }
            else
            {
                float num8 = Vector3.Dot(vector3, vector2);
                num8 = 0.5f + num8 / 2f;
                num6 *= Mathf.Pow(num8, component.aimAnglePower);
            }
            if (component.aimDistPower != 0f)
            {
                num6 *= Mathf.Pow((body.worldCenterOfMass - hand.transform.position).magnitude, component.aimDistPower);
            }
            HumanMotion2.AlignToVector(body, vector3, vector2, aimSpring, num6);
        }
        private static void PlaceHand(Human human, HumanSegment arm, HumanSegment hand, Vector3 worldPos, bool active, bool grabbed, Rigidbody grabbedBody)
        {
            if (!active)
            {
                return;
            }
            Rigidbody rigidbody = hand.rigidbody;
            Vector3 worldCenterOfMass = rigidbody.worldCenterOfMass;
            Vector3 offset = worldPos - worldCenterOfMass;
            Vector3 vector = new Vector3(0f, offset.y, 0f);
            Vector3 velocity = rigidbody.velocity - human.ragdoll.partBall.rigidbody.velocity;
            float armMass = 20f;
            float num = armMass;
            float maxForce = 300f;
            float num2 = maxForce;

            float bodyMass = 50f;
            float grabMaxForce = 450f;
            float climbMaxForce = 800f;
            float gravityForce = 100f;



            if (grabbed)
            {
                if (grabbedBody != null)
                {
                    num += Mathf.Clamp(grabbedBody.mass / 2f, 0f, bodyMass);
                    num2 = Mathf.Lerp(grabMaxForce, climbMaxForce, (human.controls.targetPitchAngle - 50f) / 30f);
                }
                else
                {
                    num += bodyMass;
                    num2 = Mathf.Lerp(grabMaxForce, climbMaxForce, (human.controls.targetPitchAngle - 50f) / 30f);
                }
            }
            float maxAcceleration = num2 / num;
            Vector3 vector2 = ConstantAccelerationControl.Solve(offset, velocity, maxAcceleration, 0.1f);
            int num3 = 600;
            Vector3 vector3 = vector2 * num + Vector3.up * gravityForce;
            if (human.grabbedByHuman != null && human.grabbedByHuman.state == HumanState.Climb)
            {
                vector3 *= 1.7f;
                num3 *= 2;
            }
            if (!grabbed)
            {
                rigidbody.SafeAddForce(vector3);
                human.ragdoll.partHips.rigidbody.SafeAddForce(-vector3);
                return;
            }
            Vector3 normalized = human.targetDirection.ZeroY().normalized;
            Vector3 vector4 = Mathf.Min(0f, Vector3.Dot(normalized, vector3)) * normalized;
            Vector3 vector5 = vector3 - vector4;
            Vector3 vector6 = vector3.SetX(0f).SetZ(0f);
            Vector3 b = -vector3 * 0.25f;
            Vector3 b2 = -vector3 * 0.75f;
            Vector3 a = -vector3 * 0.1f - vector6 * 0.5f - vector5 * 0.25f;
            Vector3 a2 = -vector6 * 0.2f - vector5 * 0.4f;
            if (grabbedBody != null)
            {
                Carryable component = grabbedBody.GetComponent<Carryable>();
                if (component != null)
                {
                    b *= component.handForceMultiplier;
                    b2 *= component.handForceMultiplier;
                }
            }
            float num4 = ((human.state != HumanState.Climb) ? 1f : Mathf.Clamp01((human.controls.targetPitchAngle - 10f) / 60f));
            Vector3 vector7 = Vector3.Lerp(a, b, offset.y + 0.5f) * num4;
            Vector3 vector8 = Vector3.Lerp(a2, b2, offset.y + 0.5f) * num4;
            float num5 = Mathf.Abs(vector7.y + vector8.y);
            if (num5 > (float)num3)
            {
                vector7 *= (float)num3 / num5;
                vector8 *= (float)num3 / num5;
            }
            human.ragdoll.partChest.rigidbody.SafeAddForce(vector7);
            human.ragdoll.partBall.rigidbody.SafeAddForce(vector8);
            rigidbody.SafeAddForce(-vector7 - vector8);
        }

        public static void QuanJi_Fun(Human human)//出拳打到
        {
            if (!human.GetExt().quanji || human == null)
            {
                //Debug.Log($"{human.titui}");
                return;
            }
            if (!human.GetExt().chuquan)
            { return; }
            if (!UI_GongNeng.jifeixitong_KaiGuan)
            {
                //Chat.TiShi(human.player.host, "Y键击飞系统已关闭");
                return;
            }
            //human.chuquan = true;
            foreach (Rigidbody rigidbody in UnityEngine.Object.FindObjectsOfType(Type.GetTypeFromHandle(typeof(Rigidbody).TypeHandle)))
            {
                QuanJi(human, rigidbody);
            }
            //human.chuquan = false;

        }
        private static void QuanJi(Human human, Rigidbody targetRigidbody)
        {
            //if (!human.chuquan)
            //{ return; }
            // 获取踢腿部位的碰撞器

            Collider leftHandCollider = human.ragdoll.partLeftHand.collider;
            Collider rightHandCollider = human.ragdoll.partRightHand.collider;

            if (leftHandCollider == null || rightHandCollider == null)
            {
                return;
            }

            // 获取目标刚体的所有碰撞器
            Collider[] targetColliders = targetRigidbody.GetComponents<Collider>();

            foreach (Collider targetCollider in targetColliders)
            {
                if (targetCollider.transform.name == "LightWoodMechLargeCatapult1" ||
                   targetCollider.transform.name == "LeftHand" ||
                   targetCollider.transform.name == "RightHand" ||
                   targetCollider.transform.name == "LeftForearm" ||
                   targetCollider.transform.name == "RightForearm")
                {
                    return;
                }

                // 检测踢腿部位的碰撞器是否与目标刚体的碰撞器相交
                if (leftHandCollider.bounds.Intersects(targetCollider.bounds) || rightHandCollider.bounds.Intersects(targetCollider.bounds))
                {
                    // 如果碰撞器相交，执行踢击操作
                    Human componentInParent = targetCollider.GetComponentInParent<Human>();
                    if (human.controls.leftGrab || human.controls.rightGrab)
                    {
                        float juli = 1;
                        if (human.controls.leftGrab)
                        {
                            //juli = Vector3.Distance(human.ragdoll.partLeftHand.transform.position, human.ragdoll.partHead.transform.position);
                            juli = Vector3.Distance(human.ragdoll.partLeftHand.transform.position, human.ragdoll.partLeftArm.transform.position);
                        }
                        else if (human.controls.rightGrab)
                        {
                            //juli = Vector3.Distance(human.ragdoll.partRightHand.transform.position, human.ragdoll.partHead.transform.position);
                            juli = Vector3.Distance(human.ragdoll.partLeftHand.transform.position, human.ragdoll.partRightArm.transform.position);
                        }

                        if (componentInParent != null)
                        {
                            if (componentInParent != human)
                            {
                                for (int j = 0; j < componentInParent.rigidbodies.Length; j++)
                                {
                                    //componentInParent.ragdoll.partBall.rigidbody.AddForce(targetRigidbody.mass * (human.ragdoll.partHead.transform.forward * 100f + Vector3.up * 50f) * 16.5f / 1, ForceMode.Impulse);
                                    componentInParent.rigidbodies[j].AddForce(componentInParent.rigidbodies[j].mass * (human.ragdoll.partHead.transform.forward * 10f + Vector3.up * 5f) * juli * 10f / componentInParent.rigidbodies.Length, ForceMode.Impulse);
                                }
                                human.GetExt().chuquan = false;
                                Debug.Log($" 击飞人 {targetCollider.transform.name}");
                                break;
                            }
                        }
                        else
                        {
                            //targetRigidbody = targetRigidbody.GetComponentInParent<Rigidbody>();
                            //targetRigidbody.AddForce(targetRigidbody.mass * (human.ragdoll.partHead.transform.forward * 10f + Vector3.up * 5f) * 2f, ForceMode.Impulse);
                            targetRigidbody.AddForce(targetRigidbody.mass * (human.ragdoll.partHead.transform.forward * 10f + Vector3.up * 5f) * juli * 1f, ForceMode.Impulse);
                            human.GetExt().chuquan = false;
                            //Debug.Log($"击飞物 {targetCollider.transform.name}");
                            break;
                        }
                    }
                }
            }
        }
        //</拳击> //
        private static void Zhua(HumanSegment Hand, HumanSegment Hand2)
        {
            //GameObject grabObject = Hand2.rigidbody.gameObject;
            Rigidbody targetRigidbody = Hand2.rigidbody;//grabObject.GetComponent<Rigidbody>();
            // 检查目标是否合法
            if (targetRigidbody != null)
            {
                Vector3 grabPosition = Hand2.transform.position;
                Vector3 position = Hand.transform.position;
                Vector3 vector = grabPosition - position;
                if (Hand.sensor.grabJoint == null)
                {
                    Hand.sensor.grabJoint = Hand.rigidbody.gameObject.AddComponent<ConfigurableJoint>();
                    Hand.sensor.grabJoint.autoConfigureConnectedAnchor = false;
                    Hand.sensor.grabJoint.anchor = Hand.rigidbody.transform.InverseTransformPoint(position + vector.normalized * 0.1f);//
                    if ((bool)targetRigidbody)
                    {
                        Hand.sensor.grabJoint.connectedBody = targetRigidbody;
                        Hand.sensor.grabJoint.connectedAnchor = targetRigidbody.transform.InverseTransformPoint(grabPosition);
                    }
                    else
                    {
                        Hand.sensor.grabJoint.connectedAnchor = grabPosition;
                    }
                    Hand.sensor.grabJoint.xMotion = ConfigurableJointMotion.Locked;
                    Hand.sensor.grabJoint.yMotion = ConfigurableJointMotion.Locked;
                    Hand.sensor.grabJoint.zMotion = ConfigurableJointMotion.Locked;
                    Hand.sensor.grabJoint.angularXMotion = ConfigurableJointMotion.Locked;
                    Hand.sensor.grabJoint.angularYMotion = ConfigurableJointMotion.Locked;
                    Hand.sensor.grabJoint.angularZMotion = ConfigurableJointMotion.Locked;
                    Hand.sensor.grabJoint.breakForce = 20000f;
                    Hand.sensor.grabJoint.breakTorque = 20000f;
                    Hand.sensor.grabJoint.enablePreprocessing = false;
                    Hand.sensor.grabBody = targetRigidbody;

                    // 触发抓取事件，通知系统等
                    //human.grabManager.ObjectGrabbed(human2.ragdoll.partRightHand.rigidbody.gameObject);

                }

            }
        }

        public static void SanJiTiao_Fun(Human human)//三级跳
        {
            //if (human.sanjitiao)
            //{
            if (human.controls.jump && human.GetExt().accessor.jumpDelay <= 0f && human.GetExt().tiaoing)
            {
                human.onGround = true;
                if (human.GetExt().tiaoing)
                {
                    human.GetExt().Jump_Times++;
                    if (human.GetExt().Jump_Times == 3)
                    {
                        human.onGround = false;
                        human.GetExt().Jump_Times = 0;
                        human.GetExt().tiaoing = false;
                    }
                }
            }
            else
            {
                human.onGround = (human.GetExt().accessor.groundDelay <= 0f && human.GetExt().accessor.groundManager.onGround);
            }
            if (human.GetExt().accessor.groundManager.onGround)
            {
                human.GetExt().tiaoing = true;
                human.GetExt().Jump_Times = 0;
            }
            //}
        }
        public static void KongQiPao_Fun(Human human)//射击空气炮
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (!human.GetExt().kongqipao)
            {
                return;
            }
            if (human.GetExt().cannon_used && !human.controls.leftGrab)
            {
                human.GetExt().cannon_used = false;
                human.GetExt().extend_time = 0f;
            }
            if (!human.GetExt().cannon_used && human.controls.leftGrab)
            {
                human.GetExt().extend_time += Time.fixedDeltaTime;
            }
            if (!human.GetExt().cannon_used && human.GetExt().extend_time > 0.5f)
            {
                human.GetExt().cannon_used = true;
                //Debug.Log("开火!");
                ShootRigidbody(human);
            }
        }
        public static void PangXie_Fun(Human human)//螃蟹
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (human.GetExt().pangxie)
            {
                Vector3 a = Quaternion.Euler(0f, human.controls.cameraYawAngle - 90f, 0f) * Vector3.forward;

                human.ragdoll.partLeftThigh.rigidbody.AddForce(a * 1000f, ForceMode.Force);
                human.ragdoll.partRightThigh.rigidbody.AddForce(a * 1000f * -1f, ForceMode.Force);

                human.ragdoll.partLeftLeg.rigidbody.AddForce(a * 1000f * 2f, ForceMode.Force);
                human.ragdoll.partRightLeg.rigidbody.AddForce(a * 1000f * -2f, ForceMode.Force);

                human.ragdoll.partLeftFoot.rigidbody.AddForce(a * 1000f * 3f, ForceMode.Force);
                human.ragdoll.partRightFoot.rigidbody.AddForce(a * 1000f * -3f, ForceMode.Force);
            }
        }

        public static void ShouHua_Fun(Human human)
        {
            if (human == null)
            {
                return;
            }

            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }

            if (human.GetExt().shouhua)
            {
                human.ReleaseGrab(1f); // 释放所有抓取
            }
        }

        private static GrabManager GetGrabManager(Human human)
        {
            var accessor = human.GetExt().accessor;

            if (accessor.grabManager == null)
            {
                accessor.grabManager = human.GetComponent<GrabManager>();
            }

            return accessor.grabManager;
        }

        public static void DaoLi_Fun(Human human)//倒立
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (human.GetExt().daoli)
            {
                if (human.ragdoll.partLeftHand.sensor.grabObject != null && human.ragdoll.partRightHand.sensor.grabObject != null)
                {
                    human.state = HumanState.Unconscious;
                    Rigidbody[] rigidbodies = human.rigidbodies;
                    for (int i = 0; i < rigidbodies.Length; i++)
                    {
                        rigidbodies[i].useGravity = false;
                    }
                    human.ragdoll.partLeftFoot.rigidbody.velocity = Vector3.up * 4f;
                    human.ragdoll.partRightFoot.rigidbody.velocity = Vector3.up * 4f;
                    return;
                }
                Rigidbody[] rigidbodies2 = human.rigidbodies;
                for (int j = 0; j < rigidbodies2.Length; j++)
                {
                    rigidbodies2[j].useGravity = true;
                }
            }
        }
        public static void DaoLi(Human human)
        {
            //human.daoli = !human.daoli;

            if (human.GetExt().daoli)
            {
                human.ReleaseGrab(1f);
                human.motionControl2.hands.maxPushForce = 200f;
                human.motionControl2.hands.maxForce = 1500f;
            }
            else
            {
                human.motionControl2.hands.maxForce = 300f;
                human.motionControl2.hands.maxPushForce = 500f;
            }
        }
        public static void DiaoSiGui_Fun(Human human)//吊死鬼
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if (human.GetExt().diaosigui)
            {
                human.state = HumanState.Unconscious;
                if (human.GetExt().diaosiguiTime < 0.5f)
                {
                    human.GetExt().diaosiguiTime += Time.deltaTime;
                    for (int i = 0; i < human.rigidbodies.Length; i++)
                    {
                        human.rigidbodies[i].velocity = Vector3.zero;
                    }
                    human.SetPosition(human.transform.position + 0.2f * Vector3.up);
                    return;
                }

            }


        }
        public static void DiaoSiGui(Human human)//吊死鬼
        {
            //human.diaosigui = !human.diaosigui;
            if (human.GetExt().diaosigui)
            {
                human.ragdoll.partRightLeg.rigidbody.isKinematic = true;
                return;
            }
            human.ragdoll.partRightLeg.rigidbody.isKinematic = false;
            human.GetExt().diaosiguiTime = 0f;
        }
        public static void TuiQue_Fun(Human human)
        {
            if (human == null)
            { return; }
            if (!UI_GongNeng.yulexitong_KaiGuan)
            {
                return;
            }
            if ((human.GetExt().tuique || human.GetExt().tuiguai) && human.state == HumanState.Jump)
            {
                human.state = HumanState.Idle;
            }
        }
        public static void TuiQue(Human human)
        {
            //human.GetExt().tuique = !human.GetExt().tuique;
            human.ragdoll.partLeftFoot.rigidbody.freezeRotation = human.GetExt().tuique;
            human.ragdoll.partRightFoot.rigidbody.freezeRotation = human.GetExt().tuique;
            human.ragdoll.partRightLeg.rigidbody.freezeRotation = human.GetExt().tuique;
            human.ragdoll.partLeftLeg.rigidbody.freezeRotation = human.GetExt().tuique;

        }
        public static void TuiGuai(Human human)
        {
            //human.GetExt().tuiguai = !human.GetExt().tuiguai;
            human.ragdoll.partLeftFoot.rigidbody.gameObject.SetActive(!human.GetExt().tuiguai);
            human.ragdoll.partLeftLeg.rigidbody.gameObject.SetActive(!human.GetExt().tuiguai);
            human.ragdoll.partRightLeg.rigidbody.freezeRotation = human.GetExt().tuiguai;
            human.ragdoll.partLeftLeg.rigidbody.freezeRotation = human.GetExt().tuiguai;

        }
        public static Vector3 Human_Looking_Direction(Human human)
        {
            return Quaternion.Euler(human.controls.targetPitchAngle, human.controls.targetYawAngle, 0f) * Vector3.forward;
        }

        public static Human ChaHumanId(string txt, Human whohuman)//查 Human
        {
            if (string.IsNullOrEmpty(txt))
            {
                return null;
            }
            string[] array = txt.Split(new char[]
            {
                ' '
            }, StringSplitOptions.RemoveEmptyEntries);
            if (array.Length != 1)
            {
                return null;
            }
            int num = 0;
            if (int.TryParse(array[0], out num))
            {
                if (num == 1)
                {
                    return NetGame.instance.server.players[NetGame.instance.server.players.Count - 1].human;
                }
                if (num - 2 < NetGame.instance.readyclients.Count)
                {
                    return NetGame.instance.readyclients[num - 2].players[NetGame.instance.readyclients[num - 2].players.Count - 1].human;
                }
            }
            Chat.TiShi(whohuman.player.host, $"{num}号玩家不存在!");
            return null;
        }
        private void CmdSay(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            Chat.Send(text, false);
        }

        private void CmdGList()
        {
            if (isGListQueryRunning)
            {
                IPUtils.LogTrace("本地执行 /glist 被忽略: 上一次查询仍在进行中");
                ShowLocalNotice("正在查询玩家归属地，请稍候...");
                return;
            }

            if (NetGame.instance == null || !NetGame.isNetStarted)
            {
                IPUtils.LogTrace($"本地执行 /glist 失败: NetGame.instance={(NetGame.instance != null)}, isNetStarted={NetGame.isNetStarted}");
                ShowLocalNotice("当前不在联机房间");
                return;
            }

            if (NetGame.isClient && YxMod.YxModServer && !NetGame.isServer && !NetGame.isLocal)
            {
                IPUtils.LogTrace($"客户端执行 /glist，准备请求主机: isClient={NetGame.isClient}, isServer={NetGame.isServer}, isLocal={NetGame.isLocal}, YxModServer={YxMod.YxModServer}");
                isGListQueryRunning = true;
                ShowLocalNotice("正在向主机请求玩家归属地...");
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("wjlb"));
                StartCoroutine(CmdGListClientTimeoutCoroutine());
                return;
            }

            bool includeIp = IsLocalDeveloper();
            IPUtils.LogTrace($"本地执行 /glist，直接在当前端查询: isClient={NetGame.isClient}, isServer={NetGame.isServer}, isLocal={NetGame.isLocal}, YxModServer={YxMod.YxModServer}, includeIp={includeIp}");
            StartCoroutine(CmdGListCoroutine(includeIp));
        }

        private IEnumerator CmdGListClientTimeoutCoroutine()
        {
            yield return new WaitForSeconds(8f);
            if (isGListQueryRunning)
            {
                IPUtils.LogTrace("客户端 /glist 等待主机响应超时");
                isGListQueryRunning = false;
                //ShowLocalNotice("玩家归属地请求超时");
            }
        }

        private IEnumerator CmdGListCoroutine(bool includeIp)
        {
            isGListQueryRunning = true;
            try
            {
                IPUtils.LogTrace($"开始在当前端执行 /glist 本地查询: includeIp={includeIp}");
                ShowLocalNotice("正在查询玩家归属地...");

                string result = null;
                yield return IPUtils.GetPlayerListStringAsync(text => result = text, includeIp);

                IPUtils.LogTrace($"当前端 /glist 查询完成: result={(string.IsNullOrWhiteSpace(result) ? "<empty>" : result)}");
                ShowLocalNotice(string.IsNullOrWhiteSpace(result) ? "玩家列表查询失败" : result);
            }
            finally
            {
                IPUtils.LogTrace("当前端 /glist 查询流程结束");
                isGListQueryRunning = false;
            }
        }

        private static bool IsLocalDeveloper()
        {
            try
            {
                return Chat.IsDeveloper(SteamUser.GetSteamID().m_SteamID.ToString());
            }
            catch (Exception ex)
            {
                IPUtils.LogTrace($"本地开发者身份检查失败: {ex.Message}");
                return false;
            }
        }

        public static void HandleRemoteGListResponse(string message)
        {
            IPUtils.LogTrace($"收到主机返回的 /glist 结果: message={(string.IsNullOrWhiteSpace(message) ? "<empty>" : message)}");
            YxMod yxMod = FindObjectOfType<YxMod>();
            if (yxMod != null)
            {
                yxMod.isGListQueryRunning = false;
            }

            ShowLocalNotice(string.IsNullOrWhiteSpace(message) ? "玩家列表查询失败" : message);
        }

        internal static void ShowLocalNotice(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, message);
                return;
            }

            Chat.TiShi(message, TiShiMsgId.Null);
        }

    }
}
