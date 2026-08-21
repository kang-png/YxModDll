using HumanAPI;
using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using YxModDll.Mod.Features;
using static SteelSeriesHFF;



namespace YxModDll.Mod
{
    internal class UI_CaiDan
    {
        private static Vector2 scrollPosition;
        private static bool confirmLeaveGame;
        public static float gaodu;

        public static bool TouDeng;
        public static GameObject TouDengObject;
        public static bool QuanJuDeng;
        public static bool ZhenJiaTiChu;
        public static bool JieMiMoShi;
        public static bool ZhaoBuTongMoShi;
        public static bool JieSuoChengJiu;
        public static bool HuaBing;
        public static int chuansongzhiTop;
        public static int xuanfuyuTop;
        public static int qianshouTop;
        public static int qinqinTop;
        public static bool ChuFaQiXianShi;
        public static bool ZiDongShenShou;
        public static bool WuPinKongZhi;
        public static GameObject selectedObject;
        public static Human selectedHuman; // 存储选中的玩家人物
        public static GameObject controlLineObject;
        public static float controlDistance = 15f;
        public static bool hasSelectedObject = false; // 标记是否已经选中过物体
        public static bool IsClosingChuanSong = false; // 标记：是否正在关闭传送UI
        public static bool ShuBiaoChuanSong; // 鼠标点击传送开关

        public static List<GameObject> 碰撞真渲染无 = new List<GameObject>();
        public static List<GameObject> 碰撞真渲染假 = new List<GameObject>();
        public static List<GameObject> 渲染真碰撞无 = new List<GameObject>();
        public static List<GameObject> 渲染真碰撞假 = new List<GameObject>();
        public static List<GameObject> 渲染真碰撞真触发真 = new List<GameObject>();
        public static List<GameObject> 渲染真碰撞真图层非碰撞图层 = new List<GameObject>();
        public static List<GameObject> 解密模式已修改 = new List<GameObject>();
        public static GameObject boxGameObject;
        public static GameObject sphereGameObject;

        public static void CreatUI()//创建菜单功能区
        {
            gaodu = 0;
            //scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandWidth(true)); //开始滚动视图区域
            scrollPosition = GUILayout.BeginScrollView(scrollPosition); //开始滚动视图区域
            //UI.CreatAnNiu("继续", false, JiXu);
            //gaodu += UI.buttonHeight;

            if (NetGame.isServer || NetGame.isLocal || (NetGame.isClient))
            {
                UI.CreatAnNiu("载点(Ctrl+F)", false, ZaiRuCunDangDian_CaiDan);
                gaodu += UI.buttonHeight;
            }

            if (NetGame.isServer || NetGame.isLocal || (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian))
            {
                UI.CreatAnNiu("重新开始", false, ChongXinKaiShi_CaiDan);
                gaodu += UI.buttonHeight;
                UI.CreatAnNiu("上一关(PgUp)", false, ShangYiGuan_CaiDan);
                gaodu += UI.buttonHeight;
                UI.CreatAnNiu("下一关(PgDn)", false, XiaYiGuan_CaiDan);
                gaodu += UI.buttonHeight;
                UI.CreatAnNiu("重置物品(F3)", false, ChongZhiWuPin_CaiDan);
                gaodu += UI.buttonHeight;
                UI.CreatAnNiu("重置动画", false, ResetAllAnimations_CaiDan);
                gaodu += UI.buttonHeight;
                UI.CreatAnNiu("召集(F2)", false, JiHe_CaiDan);
                gaodu += UI.buttonHeight;
            }

            if (NetGame.isServer || (NetGame.isClient && YxMod.YxModServer))
            {
                UI.CreatAnNiu("传送至(C)", false, ChuanSongZhi);
                gaodu += UI.buttonHeight;
                chuansongzhiTop = (int)gaodu;

                UI.CreatAnNiu("悬浮于(X)", false, XuanFuYu);
                gaodu += UI.buttonHeight;
                xuanfuyuTop = (int)gaodu;

                UI.CreatAnNiu("牵手(Z)", false, QianShou);
                gaodu += UI.buttonHeight;
                qianshouTop = (int)gaodu;

                UI.CreatAnNiu("亲亲(G)", false, QinQin);
                gaodu += UI.buttonHeight;
                qinqinTop = (int)gaodu;

                // 新增：鼠标点击传送开关按钮（无提示文本）
                UI.CreatAnNiu_AnXia("鼠标点击传送", ref ShuBiaoChuanSong, false, null, "");
                gaodu += UI.buttonHeight;
            }

            if (NetGame.isServer || (NetGame.isClient))
            {
                UI.CreatAnNiu("邀请好友", false, YaoQingHaoYou);
                gaodu += UI.buttonHeight;
                UI.CreatAnNiu("邀请链接", false, () =>
                {
                    var transport = (NetTransportSteam)NetGame.instance.transport;

                    // 处理 lobbyID 的两种类型：CSteamID or ulong
                    ulong lobbyId;
                    if (transport.lobbyID is CSteamID cid)
                        lobbyId = cid.m_SteamID;
                    else
                        lobbyId = (ulong)transport.lobbyID;

                    // 当前玩家 SteamID
                    ulong myId = SteamUser.GetSteamID().m_SteamID;

                    // 当前游戏的 AppID（动态）
                    uint appId = (uint)SteamUtils.GetAppID();   // 自动获得当前 Steam 游戏的 AppID

                    // 拼 HTTPS 跳转链接（GitHub Pages）
                    string httpUrl = $"https://yxmod.cc/invite.html?app={appId}&lobby={lobbyId}&user={myId}";

                    // 给玩家复制一个更友好、易懂、可点击的内容
                    GUIUtility.systemCopyBuffer =
                    "我正在玩《人类一败涂地》！\n" +
                    "点下面这个链接就能直接进房：\n" +
                    httpUrl + "\n" +
                    "打不开的话，用浏览器打开试试～";

                    //Debug.Log("[YxMod] Invite link copied: " + httpUrl);
                },"复制邀请链接，让好友直接点击加入《人类一败涂地》房间");
                gaodu += UI.buttonHeight;
            }
            //if (NetGame.isServer || (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian))
            //{
            //    UI.CreatAnNiu("换图", false);
            //gaodu += UI.buttonHeight;
            //}
            if (NetGame.isServer && App.state == AppSate.ServerPlayLevel)
            {
                UI.CreatAnNiu("返回大厅", false, FanHuiDaTing);
                gaodu += UI.buttonHeight;
            }
            else if ((NetGame.isServer && App.state == AppSate.ServerLobby) || NetGame.isClient)//在大厅
            {
                if (confirmLeaveGame)
                {
                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("确认离开", false, ConfirmLeaveGame);
                    UI.CreatAnNiu("取消", false, CancelLeaveGame);
                    GUILayout.EndHorizontal();
                }
                else
                {
                    UI.CreatAnNiu("离开游戏", false, RequestLeaveGame);
                }
                gaodu += UI.buttonHeight;
            }
            else
            {
                confirmLeaveGame = false;
            }
            GUILayout.Space(10);
            gaodu += 10;

            if (NetGame.isServer || NetGame.isLocal || (NetGame.isClient))
            {
                GUILayout.BeginHorizontal();
                UI.CreatAnNiu("分身+1", false, AddFenShen);
                UI.CreatAnNiu("分身-1", false, JianFenShen);
                GUILayout.EndHorizontal();
                gaodu += UI.buttonHeight;

                GUILayout.BeginHorizontal();
                UI.CreatAnNiu("平滑+1", false, AddSmooth);
                UI.CreatAnNiu("平滑-1", false, JianSmooth);
                GUILayout.EndHorizontal();
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("自动伸手", ref FeatureManager.autoReach, false, null, UI.Tip.AutoReachFall);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("自动爬墙", ref FeatureManager.autoClimb, false, FeatureManager.TryInitAutoClimb, UI.Tip.AutoClimb);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("自动海豚跳", ref FeatureManager.autoBhop, false, null, UI.Tip.AutoBhop);
                gaodu += UI.buttonHeight;

                GUILayout.BeginHorizontal();
                UI.CreatAnNiu_AnXia("头灯", ref TouDeng, false, OnTouDeng_CaiDan);
                UI.CreatAnNiu_AnXia("全局灯", ref QuanJuDeng, false, OnQuanJuDeng_CaiDan);
                GUILayout.EndHorizontal();
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("真假剔除", ref ZhenJiaTiChu, false, ZhenJiaTiChu_Mod, UI.Tip.FakeCullConflict);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu("关闭鬼图", false, GuanBiGuiTu);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("触发器显示", ref FeatureManager.showAirWall, false, FeatureManager.instance.RenderAirWalls, UI.Tip.Triggers);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("存档点显示", ref FeatureManager.showZoneVisuals, false, FeatureManager.instance.RenderZoneVisuals, UI.Tip.ZoneVisuals);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("解密模式", ref JieMi_ZhaoBuTong.IsDecrypt, false, null, UI.Tip.DecryptNearby);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("找不同模式", ref JieMi_ZhaoBuTong.FindDifferent, false, null, UI.Tip.FindDifferentNearby);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("物品控制", ref WuPinKongZhi, false, OnWuPinKongZhi_CaiDan, UI.Tip.ItemControl);
                gaodu += UI.buttonHeight;

                UI.CreatAnNiu_AnXia("解锁成就", ref JieSuoChengJiu, false, JieSuoChengJiu_CaiDan);
                gaodu += UI.buttonHeight;
            }

            if (NetGame.isServer || (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian))
            {
                UI.CreatAnNiu_AnXia("滑冰图", ref HuaBing, false, HuaBingTu);
                gaodu += UI.buttonHeight;
                //UI.CreatAnNiu_AnXia("蹦迪图", ref BengDi, false);
            }
            GUILayout.Space(10);
            gaodu += 10;

            UI.CreatAnNiu("设置>>", false, CaiDan_DingDianSheZhi);
            //gaodu += UI.buttonHeight;
            //UI.CreatAnNiu("开房设置>>", false, CaiDan_KaiFangSheZhi);
            //gaodu += UI.buttonHeight;
            //UI.CreatAnNiu("聊天设置>>", false, CaiDan_LiaoTianSheZhi);
            //gaodu += UI.buttonHeight;
            //UI.CreatAnNiu("UI显示设置>>", false, CaiDan_UISheZhi);
            //gaodu += UI.buttonHeight;
            //UI.CreatAnNiu("游戏设置>>", false, CaiDan_YouXiSheZhi);
            //gaodu += UI.buttonHeight;
            //UI.CreatAnNiu("YxMod设置>>", false, CaiDan_YxModSheZhi);
            gaodu += UI.buttonHeight;

            GUILayout.EndScrollView();
            //GUILayout.FlexibleSpace();
        }


        private static void CaiDan_DingDianSheZhi()
        {
            UI_SheZhi.shezhiID = 0;
            UI_Main.ShowSheZhiUI=true;
        }
        private static void CaiDan_KaiFangSheZhi()
        {
            UI_SheZhi.shezhiID = 1;
            UI_Main.ShowSheZhiUI = true;
        }
        private static void CaiDan_LiaoTianSheZhi()
        {
            UI_SheZhi.shezhiID = 2;
            UI_Main.ShowSheZhiUI = true;
        }
        private static void CaiDan_UISheZhi()
        {
            UI_SheZhi.shezhiID = 3;
            UI_Main.ShowSheZhiUI = true;
        }
        private static void CaiDan_YouXiSheZhi()
        {
            UI_SheZhi.shezhiID = 4;
            UI_Main.ShowSheZhiUI = true;
        }
        private static void CaiDan_YxModSheZhi()
        {
            UI_SheZhi.shezhiID = 5;
            UI_Main.ShowSheZhiUI = true;
        }

        public static void Update()
        {
            if (!NetGame.isServer && !NetGame.isClient)
            {
                return;
            }
            if (TouDeng && TouDengObject != null)
            {
                TouDengObject.transform.position = GameObject.Find("Listener").transform.position + new Vector3(0f, 1f, 0f);
            }

            // 新增：鼠标点击传送核心逻辑
            // 修复点1：仅鼠标可见（显示）且开关开启时，才检测点击
            if (ShuBiaoChuanSong && Cursor.visible && Input.GetMouseButtonDown(0))
            {
                // 权限校验（和现有传送功能保持一致）
                if (!(NetGame.isServer || (NetGame.isClient && YxMod.YxModServer)))
                {
                    ShuBiaoChuanSong = false; // 无权限自动关闭开关（无提示）
                    return;
                }

                // 射线检测：获取鼠标点击的世界坐标（必须点击到实体才能传送）
                Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
                // 排除玩家自身和触发器，避免传送到触发区域
                int mask = ~LayerMask.GetMask("ragdoll", "character", "Triggers");
                RaycastHit[] hits = Physics.RaycastAll(ray, Mathf.Infinity, mask, QueryTriggerInteraction.Ignore);

                if (hits.Length > 0)
                {
                    // 获取本地玩家对象
                    Human localHuman = NetGame.instance.local?.players?[0]?.human;
                    if (localHuman == null)
                    {
                        return; // 无玩家，直接返回（无提示）
                    }

                    // 找到最近的碰撞点
                    RaycastHit closestHit = hits[0];
                    float closestDist = closestHit.distance;
                    for (int i = 1; i < hits.Length; i++)
                    {
                        if (hits[i].distance < closestDist)
                        {
                            closestDist = hits[i].distance;
                            closestHit = hits[i];
                        }
                    }

                    // 传送位置（点击位置上方1.1米）
                    Vector3 targetPos = closestHit.point + new Vector3(0, 1.1f, 0);

                    // 服务器端直接传送 | 客户端同步到服务器
                    if (NetGame.isServer || NetGame.isLocal)
                    {
                        localHuman.transform.position = targetPos;
                    }
                    else if (NetGame.isClient && YxMod.YxModServer)
                    {
                        localHuman.transform.position = targetPos;
                    }
                }
                // 未命中地面时无提示，直接返回
            }

            // 物品控制功能
            if (WuPinKongZhi)
            {
                UpdateWuPinKongZhi();
            }
        }
        // UI_CaiDan.cs 中 JiXu() 方法（原有代码+新增2行）
        public static void JiXu()
        {
            confirmLeaveGame = false;

            // 新增1：标记「正在关闭」，阻断传送
            IsClosingChuanSong = true;

            UI_Main.XianShiCaiDan(false);

            // 新增2：延迟重置标记（避免影响后续正常传送）
            MonoBehaviour.print("获取主实例执行协程");
            GameObject.FindObjectOfType<MonoBehaviour>().StartCoroutine(ResetCloseFlag());
        }
        // UI_CaiDan.cs 中，JiXu()方法下方新增
        // 新增：协程 - 延迟重置关闭标记
        private static IEnumerator ResetCloseFlag()
        {
            yield return new WaitForEndOfFrame(); // 等当前点击事件结束
            IsClosingChuanSong = false; // 重置标记，不影响后续传送
        }
        public static void ZaiRuCunDangDian_CaiDan()
        {
            JiXu();
            ZaiRuCunDangDian();
        }
        public static void ZaiRuCunDangDian()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                Game.instance.Respawn(NetGame.instance.local.players[0].human, Vector3.zero);
                //Game.instance.RestartCheckpoint();//全部
            }
            else if (NetGame.isClient)
            {
                NetGame.instance.SendRequestRespawn();
                Game.instance.Resume();
            }
        }
        private static void ChongXinKaiShi_CaiDan()
        {
            JiXu();
            ChongXinKaiShi();
        }
        public static void ChongXinKaiShi()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                Game.instance.RestartLevel();
                Game.instance.Resume();
                Chat.TiShi($"玩家 {NetGame.instance.local.name} 重新开始了游戏");
            }
            else if (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("cxks"));//重新开始
            
            }
        
        }
        private static void ShangYiGuan_CaiDan()
        {
            JiXu();
            ShangYiGuan();
        }
        public static void ShangYiGuan()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                YxMod.ShangYiGuan();
                Chat.TiShi($"玩家 {NetGame.instance.local.name} 使游戏进入到第 {Game.instance.currentCheckpointNumber + 1} 关");
            }
            else if (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("syg"));//上一关
            }
        }

        private static void XiaYiGuan_CaiDan()
        {
            JiXu();
            XiaYiGuan();
        }
        public static void XiaYiGuan()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                YxMod.XiaYiGuan();
                Chat.TiShi($"玩家 {NetGame.instance.local.name} 使游戏进入到第 {Game.instance.currentCheckpointNumber + 1} 关");
            }
            else if (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("xyg"));//下一关
            }
        
        }
        private static void ChongZhiWuPin_CaiDan()
        {
            JiXu();
            ChongZhiWuPin();
        }
        public static void ChongZhiWuPin()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                YxMod.ChongZhiWuPin();
                Chat.TiShi($"玩家 {NetGame.instance.local.name} 重置了所有物品");
            }
            else if (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("czwp"));
            
            }
        
        }
        public static void ResetAllAnimations_CaiDan()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                ResetAllAnimations();
                Chat.TiShi($"玩家 {NetGame.instance.local.name} 重置了所有动画");
            }
            else if (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("czdh"));
            
            }
        }
        public static void ResetAllAnimations()
        {
            int countAnimator = 0;
            int countAnimation = 0;

            // 处理 Animator
            Animator[] animators = GameObject.FindObjectsOfType<Animator>();
            foreach (var animator in animators)
            {
                if (!animator.enabled)
                    continue;

                animator.Rebind();
                countAnimator++;
            }

            // 处理 Animation
            Animation[] animations = GameObject.FindObjectsOfType<Animation>();
            foreach (var animation in animations)
            {
                if (!animation.enabled)
                    continue;

                animation.Rewind();
                countAnimation++;
            }

            //Debug.Log($"已重置 {countAnimator} 个 Animator，{countAnimation} 个 Animation 组件");
            Chat.TiShi(NetGame.instance.local, $"已重置 {countAnimator} 个 Animator，{countAnimation} 个 Animation 组件");
        }
        private static void JiHe_CaiDan()
        {
            JiXu();
            JiHe();
        }
        public static void JiHe()
        {
            if (NetGame.isServer)
            {
                Human human = NetGame.instance.local.players[0].human;
                YxMod.JiHe(human);
                Chat.TiShi($"玩家 {NetGame.instance.local.name} 召集了所有玩家");
            }
            else if (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("jihe"));//集合
            
            }
        
        }
        private static void ChuanSongZhi()
        {
            // 同样放在UI_ChuanSong传送方法开头
            if (EventSystem.current.IsPointerOverGameObject()) return; // 点击在UI上则不传送
            UI_Main.ShowChuanSongUI =true;
            if (UI_Main.ShowChuanSongUI)
            {
                UI_Main.ShowXuanFuUI = UI_Main.ShowQianShouUI = UI_Main.ShowQinQinUI = false;

                UI_Main.chuansongUiRect.yMin = UI_Main.caidanUiRect.yMin + chuansongzhiTop + 35;

                if (NetGame.isServer)
                {
                    UI_ChuanSong.SetSourceHumanByListIndex(1);
                }
                else if (NetGame.isClient)
                {
                    UI_ChuanSong.SetSourceHumanByListIndex(UI_WanJia.GetClientHumanID());
                }

            }
        }
        private static void XuanFuYu()
        {
            UI_Main.ShowXuanFuUI=true;
            if (UI_Main.ShowXuanFuUI)
            {
                UI_Main.ShowChuanSongUI = UI_Main.ShowQianShouUI = UI_Main.ShowQinQinUI = false;
                UI_Main.xuanfuUiRect.yMin = UI_Main.caidanUiRect.yMin + xuanfuyuTop + 35;
                if (NetGame.isServer)
                {
                    UI_XuanFu.SetSourceHumanByListIndex(1);
                }
                else if (NetGame.isClient)
                {
                    UI_XuanFu.SetSourceHumanByListIndex(UI_WanJia.GetClientHumanID());
                }
            }
        }
        private static void QianShou()
        {
            UI_Main.ShowQianShouUI = true;
            if (UI_Main.ShowQianShouUI)
            {
                UI_Main.ShowChuanSongUI = UI_Main.ShowXuanFuUI = UI_Main.ShowQinQinUI = false;
                UI_Main.qianshouUiRect.yMin = UI_Main.caidanUiRect.yMin + qianshouTop + 35;
                if (NetGame.isServer)
                {
                    UI_QianShou.SetSourceHumanByListIndex(1);
                }
                else if (NetGame.isClient)
                {
                    UI_QianShou.SetSourceHumanByListIndex(UI_WanJia.GetClientHumanID());
                }
            }
        }
        private static void QinQin()
        {
            UI_Main.ShowQinQinUI = true;
            if (UI_Main.ShowQinQinUI)
            {
                UI_Main.ShowChuanSongUI = UI_Main.ShowXuanFuUI = UI_Main.ShowQianShouUI = false;
                UI_Main.qinqinUiRect.yMin = UI_Main.caidanUiRect.yMin + qinqinTop + 35;
                if (NetGame.isServer)
                {
                    UI_QinQin.SetSourceHumanByListIndex(1);
                }
                else if (NetGame.isClient)
                {
                    UI_QinQin.SetSourceHumanByListIndex(UI_WanJia.GetClientHumanID());
                }
            }
        }
        private static void YaoQingHaoYou()
        {
            JiXu();
            NetGame.instance.transport.SendInvite();
        }
        private static void RequestLeaveGame()
        {
            confirmLeaveGame = true;
        }
        private static void CancelLeaveGame()
        {
            confirmLeaveGame = false;
        }
        private static void ConfirmLeaveGame()
        {
            JiXu();
            LiKaiYouXi();
        }
        public static void LiKaiYouXi()
        {
            if (App.state == AppSate.ClientLoadLevel || App.state == AppSate.ClientLoadLobby || App.state == AppSate.ServerLoadLevel || App.state == AppSate.ServerLoadLobby)
            {
                NetGame.instance.LeaveGame();
                Game.instance.singleRun = false;
                SteamUGC.StopPlaytimeTrackingForAllItems();
                Game.instance.UnloadLevel();
                //EnterMenu();
                MenuSystem.instance.ShowMainMenu<MainMenu>(true);
                return;
            }
            if (App.state == AppSate.PlayLevel || App.state == AppSate.ClientPlayLevel || App.state == AppSate.ServerPlayLevel || App.state == AppSate.ClientWaitServerLoad)
            {
                App.instance.PauseLeave(instantLeave: true);
            }
            if (App.isClient)
            {
                App.instance.LeaveLobby();
            }
            else if (App.isServer)
            {
                App.instance.StopServer();
            }

            //            NetGame.instance.LeaveGame();
            //            EnterMenu();
            //            MenuSystem.instance.ShowMainMenu();
        }
        private static void FanHuiDaTing()
        {
            JiXu();
            App.instance.PauseLeave(instantLeave: false);
        }
        private static void AddFenShen()
        {
            YxMod.Add_Local_Player("1");
        }
        private static void JianFenShen()
        {
            YxMod.Remove_Local_Player("1");
        }
        private static void AddSmooth()
        {
            OnCameraSmooth(((Options.cameraSmoothing / 20) + 1.0).ToString());
        }
        private static void JianSmooth()
        {
            OnCameraSmooth(((Options.cameraSmoothing / 20) - 1.0).ToString());
        }
        private static void OnCameraSmooth(string param)
        {
            if (!string.IsNullOrEmpty(param))
            {
                param = param.ToLowerInvariant();
                if (float.TryParse(param, out var result))
                {
                    Options.cameraSmoothing = (int)(result * 20f);
                }
                else if ("off".Equals(param))
                {
                    Options.cameraSmoothing = 0;
                }
                else if ("on".Equals(param))
                {
                    Options.cameraSmoothing = 20;
                }
                Chat.TiShi(NetGame.instance.local , "smooth变更为" + Options.cameraSmoothing / 20);
            }
        }
        private static void OnTouDeng_CaiDan()
        {
            OnTouDeng(TouDeng);
        }

        private static void OnTouDeng(bool DaKai = true)///头顶灯光源
        {
            TouDengObject = GameObject.Find("TouDeng");
            if (DaKai)
            {
                if(TouDengObject == null)
                {
                    TouDengObject = new GameObject("TouDeng");
                    TouDengObject.AddComponent<Light>();
                    TouDengObject.GetComponent<Light>().range = 20f;
                    TouDengObject.GetComponent<Light>().intensity = 1f;
                }
                //TouDengObject.transform.position = GameObject.Find("Listener").transform.position + new Vector3(0f, 1f, 0f);
                return;
            }
            //gameObject.transform.position = new Vector3(0f, 0f, 0f);
            UnityEngine.Object.Destroy(TouDengObject);
        }
        private static void OnQuanJuDeng_CaiDan()
        {
            OnQuanJuDeng(QuanJuDeng);
        }
        private static void OnQuanJuDeng(bool DaKai = true)///全局灯光源
        {
            GameObject gameObject = GameObject.Find("QuanJuDeng");
            if (DaKai)
            {
                if (gameObject == null)
                {
                    gameObject = new GameObject("QuanJuDeng");
                    gameObject.AddComponent<Light>();
                    gameObject.GetComponent<Light>().type = LightType.Directional;
                    gameObject.transform.rotation = Quaternion.Euler(60f, 30f, 0f);
                }
                return;
            }
            UnityEngine.Object.Destroy(gameObject);
        }
        public static void ZhenJiaTiChu_Mod()///真假剔除
        {
            if (YxMod.IsHideAndSeek)
            {
                return;
            }
            if (ZhenJiaTiChu)
            {
                if (碰撞真渲染假.Count <= 0 && 碰撞真渲染无.Count <= 0 && 渲染真碰撞假.Count <= 0 && 渲染真碰撞无.Count <= 0 && 渲染真碰撞真触发真.Count <= 0 && 渲染真碰撞真图层非碰撞图层.Count <= 0)
                {
                    //ZhenJiaTiChu=true;
                    MeshRenderer[] componentsInChildren = (UnityEngine.Object.FindObjectOfType<BuiltinLevel>()).gameObject.GetComponentsInChildren<MeshRenderer>();
                    foreach (MeshRenderer meshRenderer in componentsInChildren)
                    {
                        if (meshRenderer.enabled && meshRenderer.gameObject.GetComponent<Collider>() == null)
                        {
                            meshRenderer.enabled = false;
                            渲染真碰撞无.Add(meshRenderer.gameObject);
                        }
                        else if (meshRenderer.enabled && !meshRenderer.gameObject.GetComponent<Collider>().enabled)
                        {
                            meshRenderer.enabled = false;
                            渲染真碰撞假.Add(meshRenderer.gameObject);
                        }
                        else if (meshRenderer.enabled && meshRenderer.gameObject.GetComponent<Collider>().enabled && meshRenderer.gameObject.GetComponent<Collider>().isTrigger)
                        {
                            meshRenderer.enabled = false;
                            渲染真碰撞真触发真.Add(meshRenderer.gameObject);
                        }
                        else if (meshRenderer.enabled && meshRenderer.gameObject.GetComponent<Collider>().enabled && !meshRenderer.gameObject.GetComponent<Collider>().isTrigger && !GameObjectLayerTest(meshRenderer.gameObject))
                        {
                            meshRenderer.enabled = false;
                            渲染真碰撞真触发真.Add(meshRenderer.gameObject);
                        }
                    }
                    Collider[] componentsInChildren2 = UnityEngine.Object.FindObjectOfType<BuiltinLevel>().gameObject.GetComponentsInChildren<Collider>(includeInactive: true);
                    foreach (Collider collider in componentsInChildren2)
                    {
                        if (!collider.enabled || collider.isTrigger || !GameObjectLayerTest(collider.gameObject))
                        {
                            continue;
                        }
                        if (collider.gameObject.GetComponent<MeshRenderer>() != null)
                        {
                            if (!collider.GetComponent<MeshRenderer>().enabled)
                            {
                                collider.GetComponent<MeshRenderer>().enabled = true;
                                碰撞真渲染假.Add(collider.gameObject);
                            }
                            continue;
                        }
                        if (collider.gameObject.GetComponent<MeshRenderer>() == null)
                        {
                            collider.gameObject.AddComponent<MeshRenderer>();
                        }
                        if (collider.gameObject.GetComponent<MeshFilter>() == null)
                        {
                            collider.gameObject.AddComponent<MeshFilter>();
                        }
                        if (collider as MeshCollider)
                        {
                            collider.gameObject.GetComponent<MeshFilter>().sharedMesh = ((MeshCollider)collider).sharedMesh;
                        }
                        if (collider as BoxCollider)
                        {
                            if (boxGameObject == null)
                            {
                                boxGameObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            }
                            collider.gameObject.GetComponent<MeshFilter>().sharedMesh = boxGameObject.GetComponent<MeshFilter>().sharedMesh;
                        }
                        if (collider as SphereCollider)
                        {
                            if (sphereGameObject == null)
                            {
                                sphereGameObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                            }
                            collider.gameObject.GetComponent<MeshFilter>().sharedMesh = sphereGameObject.GetComponent<MeshFilter>().sharedMesh;
                        }
                        碰撞真渲染无.Add(collider.gameObject);
                    }
                    //Debug.Log(string.Concat(new object[12]
                    //{
                    //"碰撞真渲染假=", 碰撞真渲染假.Count, " 碰撞真渲染无=", 碰撞真渲染无.Count, " 渲染真碰撞假=", 渲染真碰撞假.Count, " 渲染真碰撞无=", 渲染真碰撞无.Count, " 渲染真碰撞真触发真=", 渲染真碰撞真触发真.Count,
                    //" 渲染真碰撞真图层非碰撞图层=", 渲染真碰撞真图层非碰撞图层.Count
                    //}));
                }

                Chat.TiShi(NetGame.instance.local, "真假剔除已打开");
                return;
            }
            //ZhenJiaTiChu = false;
            Chat.TiShi(NetGame.instance.local, "真假剔除已关闭");
            foreach (GameObject item in 碰撞真渲染假)
            {
                try
                {
                    item.GetComponent<MeshRenderer>().enabled = false;
                }
                catch
                {
                    break;
                }
            }
            碰撞真渲染假.Clear();
            foreach (GameObject item2 in 碰撞真渲染无)
            {
                try
                {
                    item2.GetComponent<MeshRenderer>().enabled = false;
                }
                catch
                {
                    break;
                }
            }
            碰撞真渲染无.Clear();
            foreach (GameObject item3 in 渲染真碰撞假)
            {
                try
                {
                    item3.GetComponent<MeshRenderer>().enabled = true;
                }
                catch
                {
                    break;
                }
            }
            渲染真碰撞假.Clear();
            foreach (GameObject item4 in 渲染真碰撞无)
            {
                try
                {
                    item4.GetComponent<MeshRenderer>().enabled = true;
                }
                catch
                {
                    break;
                }
            }
            渲染真碰撞无.Clear();
            foreach (GameObject item5 in 渲染真碰撞真触发真)
            {
                try
                {
                    item5.GetComponent<MeshRenderer>().enabled = true;
                }
                catch
                {
                    break;
                }
            }
            渲染真碰撞真触发真.Clear();
            foreach (GameObject item6 in 渲染真碰撞真图层非碰撞图层)
            {
                try
                {
                    item6.GetComponent<MeshRenderer>().enabled = true;
                }
                catch
                {
                    break;
                }
            }
            渲染真碰撞真图层非碰撞图层.Clear();
            //Debug.Log(string.Concat(new object[12]
            //{
            //    "碰撞真渲染假=", 碰撞真渲染假.Count, " 碰撞真渲染无=", 碰撞真渲染无.Count, " 渲染真碰撞假=", 渲染真碰撞假.Count, " 渲染真碰撞无=", 渲染真碰撞无.Count, " 渲染真碰撞真触发真=", 渲染真碰撞真触发真.Count,
            //    " 渲染真碰撞真图层非碰撞图层=", 渲染真碰撞真图层非碰撞图层.Count
            //}));
        }
        public static void JieMiMoShi_Mod()
        {
            if (JieMiMoShi)
            {
                if (解密模式已修改.Count == 0)
                {
                    // 找到场景里的 Level 对象
                    GameObject levelObject = GameObject.Find("Level");
                    if (levelObject == null)
                    {
                        Chat.TiShi(NetGame.instance.local, "未找到 Level 对象");
                        return;
                    }

                    // 获取所有 TriggerVolume 组件
                    TriggerVolume[] allTriggers = levelObject.GetComponentsInChildren<TriggerVolume>();
                    if (allTriggers == null || allTriggers.Length == 0)
                    {
                        Chat.TiShi(NetGame.instance.local, "未找到任何触发器");
                        return;
                    }

                    // 获取玩家当前坐标
                    var player = NetGame.instance.local?.players?[0]?.human;
                    if (player == null)
                    {
                        Chat.TiShi(NetGame.instance.local, "未找到玩家");
                        return;
                    }

                    Vector3 playerPosition = player.transform.position;

                    foreach (TriggerVolume trigger in allTriggers)
                    {
                        float distance = Vector3.Distance(playerPosition, trigger.transform.position);
                        if (Camera.main != null)
                        {
                            Vector3 toTarget = (trigger.transform.position - Camera.main.transform.position).normalized;
                            Vector3 forward = Camera.main.transform.forward;
                            Vector3 viewportPos = Camera.main.WorldToViewportPoint(trigger.transform.position);

                            bool inFront = Vector3.Dot(forward, toTarget) > 0f;
                            bool inViewport = viewportPos.x >= 0f && viewportPos.x <= 1f && viewportPos.y >= 0f && viewportPos.y <= 1f;

                            if (inFront && inViewport && distance < 150f)
                            {
                                string color = (trigger.output != null && trigger.output.value != 0f) ? "#00EC00" : "#FF0000";
                                Vector3 screenPos = Camera.main.WorldToScreenPoint(trigger.transform.position);
                                Vector2 guiPos = UI.ScreenToGuiPoint(screenPos);
                                GUI.Label(
                                    new Rect(guiPos.x - 50f, guiPos.y, 200f, 35f),
                                    $"<size=10><color={color}><{trigger.colliderToCheckFor?.name ?? "Trigger"}> 距离:{Convert.ToInt32(Math.Round(distance, 2))}m</color></size>"
                                );
                            }
                        }
                    }

                    Chat.TiShi(NetGame.instance.local, $"解密模式开启，处理了 {解密模式已修改.Count} 个触发器");
                }
                else
                {
                    Chat.TiShi(NetGame.instance.local, "解密模式已重复开启，无需再次处理");
                }
            }
            else
            {
                // 关闭逻辑：恢复所有之前修改过的
                foreach (GameObject go in 解密模式已修改)
                {
                    try
                    {
                        if (go != null)
                            go.SetActive(true);
                    }
                    catch { }
                }
                解密模式已修改.Clear();
                Chat.TiShi(NetGame.instance.local, "解密模式已关闭，已还原所有修改");
            }
        }

        private static void GuanBiGuiTu()
        {
            int disabledImages = 0;
            int disabledCanvases = 0;
            HashSet<Canvas> disabledCanvasSet = new HashSet<Canvas>();

            foreach (Image image in FeatureManager.FindObjects<Image>())
            {
                if (image == null || FeatureManager.exceptScenes.Contains(image.gameObject.scene.name))
                {
                    continue;
                }

                if (image.enabled)
                {
                    image.enabled = false;
                    disabledImages++;
                }

                Canvas canvas = image.GetComponentInParent<Canvas>();
                if (canvas != null && canvas.enabled && disabledCanvasSet.Add(canvas))
                {
                    canvas.enabled = false;
                    disabledCanvases++;
                }
            }

            Chat.TiShi(NetGame.instance.local, $"已关闭鬼图UI：{disabledImages} 个图片，{disabledCanvases} 个画布");
        }

        public static bool GameObjectLayerTest(GameObject gameObject)
        {
            if (gameObject.layer != 1 && gameObject.layer != 1 && gameObject.layer != 4 && gameObject.layer != 8 && gameObject.layer != 11 && gameObject.layer != 12 && gameObject.layer != 15 && gameObject.layer != 17)
            {
                return gameObject.layer != 19;
            }
            return false;
        }
        private static void JieSuoChengJiu_CaiDan()
        {
            if(JieSuoChengJiu)
            {
                unlock();
            }
            //else
            //{
            //    StatsAndAchievements.ResetAchievements();
            //    Chat.TiShi(NetGame.instance.local, "成就已重置");
            //}
        }
        public static void unlock()//解锁成就
        {
            IEnumerator enumerator = Enum.GetValues(Type.GetTypeFromHandle(typeof(Achievement).TypeHandle)).GetEnumerator();
            try
            {
                while (enumerator.MoveNext())
                {
                    StatsAndAchievements.UnlockAchievement((Achievement)enumerator.Current);
                }
            }
            finally
            {
                if (enumerator is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
        }
        private static void HuaBingTu()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                HuaBingTu_Fun(HuaBing);
                if(HuaBing)
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把地图变成了滑冰蹦迪地图");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把地图恢复了原状");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && YxMod.KeJiQuanXian)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("huabing"));//集合
            }
        }

        public static void HuaBingTu_Fun(bool DaKai=true)
        {
            GameObject[] array = UnityEngine.Object.FindObjectsOfType<GameObject>();
            foreach (GameObject gameObject in array)
            {
                if (!(Vector3.Distance(gameObject.transform.position, NetGame.instance.local.players[0].human.transform.position) < 1000f) || !(gameObject.GetComponentInParent<Human>() == null))
                {
                    continue;
                }
                Collider component = gameObject.GetComponent<Collider>();
                try
                {
                    if (component != null)
                    {
                        if (!DaKai)
                        {
                            component.material.bounceCombine = PhysicMaterialCombine.Minimum;
                            component.material.bounciness = 0f;
                            component.material.frictionCombine = PhysicMaterialCombine.Average;
                            component.material.staticFriction = 0.5f;
                            component.material.dynamicFriction = 0.5f;
                            component.sharedMaterial.staticFriction = 0.5f;
                            component.sharedMaterial.dynamicFriction = 0.5f;
                        }
                        else
                        {
                            component.material.bounceCombine = PhysicMaterialCombine.Maximum;
                            component.material.bounciness = 1f;
                            component.material.frictionCombine = PhysicMaterialCombine.Minimum;
                            component.material.staticFriction = 0f;
                            component.material.dynamicFriction = 0f;
                            component.sharedMaterial.staticFriction = 0f;
                            component.sharedMaterial.dynamicFriction = 0f;
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private static void OnWuPinKongZhi_CaiDan()
        {
            OnWuPinKongZhi(WuPinKongZhi);
        }

        private static void OnWuPinKongZhi(bool DaKai = true)
        {
            if(DaKai)
            {
                Debug.Log("[物品控制] 功能已开启");
                Chat.TiShi(NetGame.instance.local, "物品控制已打开 - 右键瞄准物品，按住右键+J控制，滚轮调整距离");
            }
            else
            {
                Debug.Log("[物品控制] 功能已关闭");
                if(selectedObject != null)
                {
                    selectedObject = null;
                }
                if(controlLineObject != null)
                {
                    UnityEngine.Object.Destroy(controlLineObject);
                    controlLineObject = null;
                }
                Chat.TiShi(NetGame.instance.local, "物品控制已关闭");
            }
        }

        private static void UpdateWuPinKongZhi()
        {
            if(NetGame.instance.local?.players?[0]?.human == null || Camera.main == null)
            {
                return;
            }

            Human player = NetGame.instance.local.players[0].human;
            bool isRightMousePressed = Input.GetMouseButton(1);
            bool isJPressed = Input.GetKey(KeyCode.J);

            // 从右手发出线
            Vector3 handPos = GetRightHandPosition();
            Vector3 cameraForward = Camera.main.transform.forward;

            if(isRightMousePressed)
            {
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if(Mathf.Abs(scroll) > 0.01f)
                {
                    controlDistance += scroll * 5f;
                    controlDistance = Mathf.Clamp(controlDistance, 0f, 200f);
                    Debug.Log($"[物品控制] 控制距离: {controlDistance:F2}");
                }

                // 始终显示线并实时更新
                if(controlLineObject == null)
                {
                    CreateControlLine();
                }

                Vector3 lineEnd = handPos + cameraForward * controlDistance;

                if(selectedObject == null)
                {
                    Ray ray = new Ray(handPos, cameraForward);
                    RaycastHit[] hits = Physics.RaycastAll(ray, 500f);


                    if(hits.Length > 0)
                    {
                        // 找到最近的可控制物体
                        RaycastHit closestHit = new RaycastHit();
                        float closestDistance = float.MaxValue;
                        bool foundValidObject = false;

                        foreach(RaycastHit hit in hits)
                        {
                            Human hitHuman = hit.collider.gameObject.GetComponentInParent<Human>();
                            Human localHuman = player;
                            bool isLocalPlayer = (hitHuman == localHuman);
                            bool hasRigidbody = hit.collider.gameObject.GetComponent<Rigidbody>() != null;

                            // 只考虑可控制的物体：其他玩家或有Rigidbody的物品
                            if((hitHuman != null && !isLocalPlayer) || (hitHuman == null && hasRigidbody))
                            {
                                float distance = hit.distance;
                                if(distance < closestDistance)
                                {
                                    closestDistance = distance;
                                    closestHit = hit;
                                    foundValidObject = true;
                                }
                            }
                        }

                        if(foundValidObject)
                        {
                            if(isJPressed)
                            {
                                Human hitHuman = closestHit.collider.gameObject.GetComponentInParent<Human>();
                                selectedObject = closestHit.collider.gameObject;

                                if(hitHuman != null)
                                {
                                    selectedHuman = hitHuman;
                                    // 清空Rigidbody，防止位置冲突
                                    Rigidbody humanRb = hitHuman.GetComponent<Rigidbody>();
                                    if(humanRb != null)
                                    {
                                        humanRb.isKinematic = true;
                                    }
                                }
                                else
                                {
                                    selectedHuman = null;
                                }

                                // 只在第一次选中时设置控制距离
                                if(!hasSelectedObject)
                                {
                                    controlDistance = closestHit.distance;
                                    hasSelectedObject = true;
                                }
                                // 不显示物品名称提示
                                Debug.Log($"[物品控制] 已选中物品");
                            }
                        }
                    }
                }

                // 控制已选中的物体或人物
                if(selectedObject != null || selectedHuman != null)
                {
                    // 按住J时控制物品/人物，否则只调整控制距离
                    if(isJPressed)
                    {
                        Vector3 targetPos = handPos + cameraForward * controlDistance;

                        // 控制物体或玩家人物
                        if(selectedHuman != null)
                        {
                            // 玩家人物，直接设置位置到人物本身
                            selectedHuman.transform.position = targetPos;
                            // 清零速度
                            Rigidbody humanRb = selectedHuman.GetComponent<Rigidbody>();
                            if(humanRb != null)
                            {
                                humanRb.velocity = Vector3.zero;
                            }
                        }
                        else
                        {
                            // 普通物品，控制碰撞器对象
                            Rigidbody rb = selectedObject.GetComponent<Rigidbody>();
                            if(rb != null)
                            {
                                selectedObject.transform.position = targetPos;
                                rb.velocity = Vector3.zero;
                            }
                        }
                    }
                }

                // 始终显示线用于瞄准
                Vector3 displayEnd = (selectedObject != null || selectedHuman != null) ? lineEnd : handPos + cameraForward * 100f;
                UpdateControlLine(handPos, displayEnd);
                LineRenderer lr = controlLineObject.GetComponent<LineRenderer>();
                if(lr != null)
                {
                    lr.enabled = true;
                    lr.startWidth = 0.02f;
                    lr.endWidth = 0.02f;
                }

                return;
            }

            // 不按右键时关闭线
            if(!isRightMousePressed)
            {
                if(controlLineObject != null)
                {
                    UnityEngine.Object.Destroy(controlLineObject);
                    controlLineObject = null;
                }
                if(selectedObject != null || selectedHuman != null)
                {
                    Debug.Log("[物品控制] 释放物品");

                    // 释放人物时恢复Rigidbody状态（先恢复再清空）
                    if(selectedHuman != null)
                    {
                        Rigidbody humanRb = selectedHuman.GetComponent<Rigidbody>();
                        if(humanRb != null)
                        {
                            humanRb.isKinematic = false;
                            humanRb.velocity = new Vector3(0f, -2f, 0f); // 添加一点下落速度
                        }
                        selectedHuman = null;
                    }

                    selectedObject = null;
                    hasSelectedObject = false; // 重置选中标记
                }
            }
        }

        private static Vector3 GetRightHandPosition()
        {
            Human human = NetGame.instance.local?.players?[0]?.human;
            if(human == null || Camera.main == null)
            {
                return Camera.main.transform.position + Camera.main.transform.right * 0.3f + Camera.main.transform.forward * 0.5f;
            }

            try
            {
                Transform[] allTransforms = human.GetComponentsInChildren<Transform>();
                foreach(Transform t in allTransforms)
                {
                    string name = t.name.ToLower();
                    if(name.Contains("right") && name.Contains("hand"))
                    {
                        return t.position;
                    }
                }
            }
            catch
            {
            }

            return Camera.main.transform.position + Camera.main.transform.right * 0.3f + Camera.main.transform.forward * 0.5f;
        }

        private static void CreateControlLine()
        {
            if(controlLineObject != null)
            {
                UnityEngine.Object.Destroy(controlLineObject);
            }
            controlLineObject = new GameObject("ControlItemLine");
            LineRenderer lineRenderer = controlLineObject.AddComponent<LineRenderer>();
            Shader shader = Shader.Find("Unlit/Color");
            if(shader != null)
            {
                lineRenderer.material = new Material(shader);
                lineRenderer.material.color = new UnityEngine.Color(1f, 1f, 0f, 1f);
            }
            else
            {
                // 如果找不到shader，使用默认颜色
                lineRenderer.startColor = UnityEngine.Color.yellow;
                lineRenderer.endColor = UnityEngine.Color.yellow;
            }
            lineRenderer.startWidth = 0.02f;
            lineRenderer.endWidth = 0.02f;
            lineRenderer.positionCount = 2;
            lineRenderer.useWorldSpace = true;
            lineRenderer.loop = false;
        }

        private static void UpdateControlLine(Vector3 startPos, Vector3 endPos)
        {
            if (controlLineObject == null)
            {
                return;
            }

            LineRenderer lineRenderer = controlLineObject.GetComponent<LineRenderer>();
            if (lineRenderer != null)
            {
                lineRenderer.SetPosition(0, startPos);
                lineRenderer.SetPosition(1, endPos);
            }
        }
    }
}
