using HumanAPI;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Policy;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Voronoi2;
using YxModDll.Mod.Features;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public class UI_Main : MonoBehaviour
    {
        public static Texture2D mainUiBoxTexture = RoundedUI.Texture(100, 100, 100);
        public static Texture2D anniuTexture = new Texture2D(1, 1);
        public static Texture2D anniuTexture2 = new Texture2D(1, 1);
        public static Texture2D closeTexture = RoundedUI.Texture(234, 132, 123);

    
        public static bool ShowUI = true;
        public static bool ShowCaiDanUI;
        public static bool ShowGongNengUI;
        public static bool ShowWanJiaUI;
        public static bool ShowWuTiUI;
        //public static bool ShowYuLeUI;
        public static bool ShowSheZhiUI;
        public static bool ShowChuanSongUI;
        public static bool ShowXuanFuUI;
        public static bool ShowQianShouUI;
        public static bool ShowQinQinUI;
        public static bool ShowShadowFollowUI;
        public static bool ShowShadowFollowUI2;

        public static bool ShowUI2 = true;
        public static bool ShowCaiDanUI2 = true;
        public static bool ShowGongNengUI2;
        public static bool ShowWanJiaUI2;
        public static bool ShowWuTiUI2;
        public static bool ShowYuLeUI2;
        public static bool ShowSheZhiUI2;
        public static bool ShowChuanSongUI2;
        public static bool ShowXuanFuUI2;
        public static bool ShowQianShouUI2;
        public static bool ShowQinQinUI2;

        public static bool ShowShuBiao;

        private static int mainUI_kuan = 1100;
        private static int mainUI_gao = 35;
        private static int mainUI_left = Mathf.RoundToInt((UI.GuiScreenWidth - mainUI_kuan) / 2f);
        private static int mainUI_top = 0;

        private static int zhuangtaiUI_kuan = mainUI_kuan;
        private static int zhuangtaiUI_gao = mainUI_gao;

        private static int mainUI_juli = 20;//主界面下方空白
        private static int zhuangtaiUI_juli = 20;//状态栏下方空白
        private static int chuangtiUI_juli = 5;//窗体之间缝隙

        private static int caidanUI_kuan = 180;
        private static int caidanUI_gao = Mathf.RoundToInt(UI.GuiScreenHeight) - mainUI_gao - zhuangtaiUI_gao - mainUI_juli - zhuangtaiUI_juli;//550
        private static int caidanUI_left = mainUI_left;
        private static int caidanUI_top = mainUI_top + mainUI_gao + mainUI_juli;

        private static int gongnengUI_kuan = 240;//长度
        private static int gongnengUI_gao = caidanUI_gao / 2 - chuangtiUI_juli;//400;//高度
        private static int gongnengUI_left = mainUI_left + mainUI_kuan - gongnengUI_kuan;//长度
        private static int gongnengUI_top = caidanUI_top;//400;//高度

        public static int wutiUI_kuan = 400;
        public static int wutiUI_gao = gongnengUI_gao + chuangtiUI_juli;
        public static int wutiUI_left = gongnengUI_left;
        public static int wutiUI_top = gongnengUI_top + gongnengUI_gao + chuangtiUI_juli;

        public static int wanjiaUI_kuan = mainUI_kuan - caidanUI_kuan - gongnengUI_kuan - chuangtiUI_juli * 2;//400
        public static int wanjiaUI_gao = caidanUI_gao / 2 - chuangtiUI_juli;//350
        public static int wanjiaUI_left = caidanUI_left + caidanUI_kuan + chuangtiUI_juli;//400
        public static int wanjiaUI_top = caidanUI_top;//350

        public static int shezhiUI_kuan = wanjiaUI_kuan;//长度
        public static int shezhiUI_gao = wanjiaUI_gao + chuangtiUI_juli;//高度
        public static int shezhiUI_left = wanjiaUI_left;
        public static int shezhiUI_top = wanjiaUI_top + wanjiaUI_gao + chuangtiUI_juli;

        public static int chuansongUI_kuan = 230;
        public static int chuansongUI_gao =  caidanUI_gao / 2 - chuangtiUI_juli;//400
        public static int chuansongUI_left = caidanUI_left + caidanUI_kuan + chuangtiUI_juli;//caidanUI_left - chuansongUI_kuan - chuangtiUI_juli;
        public static int chuansongUI_top = caidanUI_top;

        public static int xuanfuUI_kuan = chuansongUI_kuan;//200
        public static int xuanfuUI_gao = chuansongUI_gao;//400
        public static int xuanfuUI_left = caidanUI_left + caidanUI_kuan + chuangtiUI_juli; //chuansongUI_left;
        public static int xuanfuUI_top = chuansongUI_top + chuansongUI_gao + chuangtiUI_juli;

        public static int qianshouUI_kuan = chuansongUI_kuan;
        public static int qianshouUI_gao = chuansongUI_gao;//400
        public static int qianshouUI_left = chuansongUI_left + chuansongUI_kuan + chuangtiUI_juli;//caidanUI_left - chuansongUI_kuan - chuangtiUI_juli;
        public static int qianshouUI_top = caidanUI_top;

        public static int qinqinUI_kuan = chuansongUI_kuan;
        public static int qinqinUI_gao = chuansongUI_gao;
        public static int qinqinUI_left = qianshouUI_left;
        public static int qinqinUI_top = qianshouUI_top + qianshouUI_gao + chuangtiUI_juli;

        public static Rect mainUiRect = new Rect(mainUI_left, mainUI_top, mainUI_kuan, mainUI_gao); // 主窗口尺寸
        public static Rect caidanUiRect = new Rect(caidanUI_left, caidanUI_top, caidanUI_kuan, caidanUI_gao);
        public static Rect gongnengUiRect = new Rect(gongnengUI_left, gongnengUI_top, gongnengUI_kuan, gongnengUI_gao);

        public static Rect wanjiaUiRect = new Rect(wanjiaUI_left, wanjiaUI_top, wanjiaUI_kuan, wanjiaUI_gao);
        public static Rect shezhiUiRect = new Rect(shezhiUI_left, shezhiUI_top, shezhiUI_kuan, shezhiUI_gao);

        public static Rect wutiUiRect = new Rect(wutiUI_left, wutiUI_top, wutiUI_kuan, wutiUI_gao);

        public static Rect chuansongUiRect = new Rect(chuansongUI_left, chuansongUI_top, chuansongUI_kuan, chuansongUI_gao);
        public static Rect xuanfuUiRect = new Rect(xuanfuUI_left, xuanfuUI_top, xuanfuUI_kuan, xuanfuUI_gao);
        public static Rect qianshouUiRect = new Rect(qianshouUI_left, qianshouUI_top, qianshouUI_kuan, qianshouUI_gao);
        public static Rect qinqinUiRect = new Rect(qinqinUI_left, qinqinUI_top, qinqinUI_kuan, qinqinUI_gao);

        public UI_Windows caidan = new UI_Windows("菜单(Tab)", caidanUiRect);
        public UI_Windows gongneng = new UI_Windows("功能开关(K)", gongnengUiRect);
        public UI_Windows wanjia = new UI_Windows("玩家控制(P)", wanjiaUiRect);
        public UI_Windows wuti = new UI_Windows("物体控制(I)", wutiUiRect);
        public UI_Windows huantu = new UI_Windows("换图(H)", huantuUiRect);
        public UI_Windows workshop = new UI_Windows("创意工坊", workshopUiRect);
        public UI_Windows shezhi = new UI_Windows("设置(O)", shezhiUiRect);

        public UI_Windows chuansong = new UI_Windows("传送至(C)", chuansongUiRect);
        public UI_Windows xuanfu = new UI_Windows("悬浮于(X)", xuanfuUiRect);
        public UI_Windows qianshou = new UI_Windows("牵手(Z)", qianshouUiRect);
        public UI_Windows qinqin = new UI_Windows("亲亲(G)", qinqinUiRect);

        //换图窗体
        public static bool ShowHuanTuUI;
        public static bool ShowHuanTuUI2;
        public static int huantuUI_kuan = 1280;
        public static int huantuUI_gao = 720;
        public static int huantuUI_left = Mathf.RoundToInt((UI.GuiScreenWidth - huantuUI_kuan) / 2f);
        public static int huantuUI_top = Mathf.RoundToInt((UI.GuiScreenHeight - huantuUI_gao) / 2f);

        public static Rect huantuUiRect = new Rect(huantuUI_left, huantuUI_top, huantuUI_kuan, huantuUI_gao);

        //创意工坊窗体
        public static bool ShowWorkShopUI;
        public static bool ShowWorkShopUI2;
        public static int workshopUI_kuan = 1280;
        public static int workshopUI_gao = 720;
        public static int workshopUI_left = Mathf.RoundToInt((UI.GuiScreenWidth - workshopUI_kuan) / 2f);
        public static int workshopUI_top = Mathf.RoundToInt((UI.GuiScreenHeight - workshopUI_gao) / 2f);

        public static Rect workshopUiRect = new Rect(workshopUI_left, workshopUI_top, workshopUI_kuan, workshopUI_gao);

        //背
        public static bool ShowBeiUI;
        public static bool ShowBeiUI2;
        public static int beiUI_kuan = chuansongUI_kuan;
        public static int beiUI_gao = chuansongUI_gao;//400
        public static int beiUI_left = chuansongUI_left + chuansongUI_kuan + chuangtiUI_juli;//caidanUI_left - chuansongUI_kuan - chuangtiUI_juli;
        public static int beiUI_top = chuansongUI_top + chuansongUI_gao + chuangtiUI_juli;
        public static Rect beiUiRect = new Rect(beiUI_left, beiUI_top, beiUI_kuan, beiUI_gao);
        public UI_Windows bei = new UI_Windows("被..背", beiUiRect);

        // 影子跟随UI
        public static int shadowFollowUI_kuan = 220;
        public static int shadowFollowUI_gao = 300;
        public static int shadowFollowUI_left = xuanfuUI_left + xuanfuUI_kuan + chuangtiUI_juli;
        public static int shadowFollowUI_top = xuanfuUI_top;
        public static Rect shadowFollowUiRect = new Rect(shadowFollowUI_left, shadowFollowUI_top, shadowFollowUI_kuan, shadowFollowUI_gao);
        public UI_Windows shadowFollow = new UI_Windows("影子跟随", shadowFollowUiRect);

        private const int BaseCaiDanWidth = 180;
        private const int BaseGongNengWidth = 240;
        // Leave more room for the right-side controls inside the player panel.
        private const int BaseWanjiaWidth = 560;
        private const int BaseWutiWidth = 400;
        private const int BaseChuanSongWidth = 230;
        private const int MainUiHomeButtonWidth = 64;
        private const int MainUiOuterPadding = 15;
        private const int MainUiTitlePadding = 20;
        private const int MainUiButtonSpacing = 6;
        private const int MainUiSafetyPadding = 16;
        private static GUIStyle mainUiTitleStyle;
        private static string MainUiTitleText => $"YxMod <i><color=grey>{YxMod.BanBenHao:0.0}</color></i>";

        private static GUIStyle GetMainUiTitleStyle()
        {
            if (mainUiTitleStyle == null)
            {
                mainUiTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    richText = true,
                    wordWrap = false,
                    stretchWidth = false,
                    fixedWidth = 0f,
                    fixedHeight = 0f,
                    alignment = TextAnchor.MiddleLeft
                };
            }
            return mainUiTitleStyle;
        }

        private static readonly string[] MainUiTabLabels =
        {
            "菜单(Tab)",
            "玩家控制(P)",
            "功能开关(K)",
            "物体控制(I)",
            "换图(H)",
            "设置(O)"
        };

        private static int GetWanJiaLanguageExtraWidth()
        {
            switch (UI.GetCurrentLanguageCode())
            {
                case "zh":
                case "cht":
                    return 0;
                case "en":
                    return 160;
                case "jp":
                case "kor":
                    return 80;
                case "de":
                case "ru":
                case "fra":
                case "spa":
                case "pt":
                case "it":
                    return 140;
                default:
                    return 120;
            }
        }

        private static int GetCaiDanLanguageExtraWidth()
        {
            switch (UI.GetCurrentLanguageCode())
            {
                case "zh":
                case "cht":
                    return 0;
                case "en":
                    return 45;
                case "jp":
                case "kor":
                    return 20;
                case "de":
                case "ru":
                case "fra":
                case "spa":
                case "pt":
                case "it":
                    return 55;
                default:
                    return 30;
            }
        }

        private static float GetControlWidth(GUIStyle style, string text)
        {
            if (style == null)
            {
                style = GUI.skin.button;
            }

            return style.CalcSize(new GUIContent(text)).x + style.margin.horizontal;
        }

        private int CalculateMainUiWidth(int caidanWidth, int minimumWanjiaWidth)
        {
            int minimumPanelWidth = caidanWidth + minimumWanjiaWidth + BaseGongNengWidth + chuangtiUI_juli * 2;

            GUIStyle tabStyle = UI.styleButton_Tab(false) ?? GUI.skin.button;
            GUIStyle titleStyle = GetMainUiTitleStyle();

            float contentWidth = MainUiOuterPadding + MainUiHomeButtonWidth + MainUiSafetyPadding;
            contentWidth += GetControlWidth(titleStyle, MainUiTitleText) + MainUiTitlePadding;

            for (int i = 0; i < MainUiTabLabels.Length; i++)
            {
                contentWidth += GetControlWidth(tabStyle, UI.TranslateButtonText(MainUiTabLabels[i]));

                if (i < MainUiTabLabels.Length - 1)
                {
                    contentWidth += MainUiButtonSpacing;
                }
            }

            return Mathf.CeilToInt(Mathf.Max(minimumPanelWidth, contentWidth));
        }

        private static int GetCenteredLeft(int width)
        {
            return Mathf.Max((Mathf.RoundToInt(UI.GuiScreenWidth) - width) / 2, 0);
        }

        private void RefreshHuanTuLayout()
        {
            int targetWidth = workshopUI_kuan;
            int targetHeight = workshopUI_gao;

            int targetLeft = Mathf.RoundToInt((UI.GuiScreenWidth - targetWidth) / 2f);
            int targetTop = Mathf.RoundToInt((UI.GuiScreenHeight - targetHeight) / 2f);

            if (Mathf.Approximately(huantuUiRect.width, targetWidth)
                && Mathf.Approximately(huantuUiRect.height, targetHeight)
                && huantuUiRect.x == targetLeft
                && huantuUiRect.y == targetTop)
            {
                return;
            }

            huantuUI_kuan = targetWidth;
            huantuUI_gao = targetHeight;
            huantuUI_left = targetLeft;
            huantuUI_top = targetTop;
            huantuUiRect = new Rect(huantuUI_left, huantuUI_top, huantuUI_kuan, huantuUI_gao);
            huantu.SetRect(huantuUiRect);
        }

        private static void NormalizeMergedWorkshopWindowState()
        {
            if (!ShowWorkShopUI)
            {
                return;
            }

            UI_HuanTu.OpenWorkshopTab();
            ShowHuanTuUI = true;
            ShowWorkShopUI = false;
            ShowWorkShopUI2 = false;
        }

        private static void ToggleMergedHuanTuWindow(bool openWorkshopTab)
        {
            bool wasSameTabOpen = ShowHuanTuUI && UI_HuanTu.IsWorkshopTabActive == openWorkshopTab;
            if (openWorkshopTab)
            {
                UI_HuanTu.OpenWorkshopTab();
            }
            else
            {
                UI_HuanTu.OpenMapTab();
            }

            ShowHuanTuUI = !wasSameTabOpen;
            ShowWorkShopUI = false;
            HideMouseWhenNoWindowOpen();
        }

        private static bool HasAnyManagedWindowOpen()
        {
            return ShowCaiDanUI || ShowGongNengUI || ShowWanJiaUI || ShowWuTiUI || ShowSheZhiUI || ShowChuanSongUI || ShowXuanFuUI || ShowQianShouUI || ShowQinQinUI || ShowBeiUI || ShowHuanTuUI || ShowWorkShopUI || ShowShadowFollowUI;
        }

        private static void HideMouseWhenNoWindowOpen()
        {
            if (!HasAnyManagedWindowOpen())
            {
                ShowShuBiao = false;
            }
        }

        private static void ToggleSimpleWindow(ref bool windowFlag)
        {
            windowFlag = !windowFlag;
            HideMouseWhenNoWindowOpen();
        }

        private static void ToggleChuanSongWindow()
        {
            ShowChuanSongUI = !ShowChuanSongUI;
            if (ShowChuanSongUI)
            {
                ShowXuanFuUI = ShowQianShouUI = ShowQinQinUI = ShowBeiUI = false;
                UI_ChuanSong.SetSourceHumanByListIndex(UI.GetLocalHumanListIndex(true));
            }

            HideMouseWhenNoWindowOpen();
        }

        private static void ToggleXuanFuWindow()
        {
            ShowXuanFuUI = !ShowXuanFuUI;
            if (ShowXuanFuUI)
            {
                ShowChuanSongUI = ShowQianShouUI = ShowQinQinUI = false;
                UI_XuanFu.SetSourceHumanByListIndex(UI.GetLocalHumanListIndex(true));
            }

            HideMouseWhenNoWindowOpen();
        }

        private static void ToggleQianShouWindow()
        {
            ShowQianShouUI = !ShowQianShouUI;
            if (ShowQianShouUI)
            {
                ShowChuanSongUI = ShowXuanFuUI = ShowQinQinUI = false;
                UI_QianShou.SetSourceHumanByListIndex(UI.GetLocalHumanListIndex(true));
            }

            HideMouseWhenNoWindowOpen();
        }

        private static void ToggleQinQinWindow()
        {
            ShowQinQinUI = !ShowQinQinUI;
            if (ShowQinQinUI)
            {
                ShowChuanSongUI = ShowXuanFuUI = ShowQianShouUI = ShowBeiUI = false;
                UI_QinQin.SetSourceHumanByListIndex(UI.GetLocalHumanListIndex(true));
            }

            HideMouseWhenNoWindowOpen();
        }

        private void RefreshDynamicLayout()
        {
            RefreshHuanTuLayout();

            int logicalScreenHeight = Mathf.Max(1, Mathf.RoundToInt(UI.GuiScreenHeight));
            int dynamicCaiDanWidth = BaseCaiDanWidth + GetCaiDanLanguageExtraWidth();
            int minimumWanJiaWidth = BaseWanjiaWidth + GetWanJiaLanguageExtraWidth();
            int dynamicMainWidth = CalculateMainUiWidth(dynamicCaiDanWidth, minimumWanJiaWidth);
            int dynamicMainLeft = GetCenteredLeft(dynamicMainWidth);
            int dynamicWanJiaWidth = dynamicMainWidth - dynamicCaiDanWidth - BaseGongNengWidth - chuangtiUI_juli * 2;
            int dynamicCaiDanLeft = dynamicMainLeft;
            int dynamicCaiDanTop = mainUI_top + mainUI_gao + mainUI_juli;
            int dynamicCaiDanHeight = Mathf.Max(1, logicalScreenHeight - mainUI_gao - zhuangtaiUI_gao - mainUI_juli - zhuangtaiUI_juli);
            int dynamicPanelHeight = Mathf.Max(1, dynamicCaiDanHeight / 2 - chuangtiUI_juli);
            int dynamicWanJiaLeft = dynamicCaiDanLeft + dynamicCaiDanWidth + chuangtiUI_juli;
            int dynamicGongNengLeft = dynamicMainLeft + dynamicMainWidth - BaseGongNengWidth;
            int dynamicWutiLeft = dynamicGongNengLeft;
            int dynamicSheZhiLeft = dynamicWanJiaLeft;
            int dynamicChuanSongLeft = dynamicWanJiaLeft;
            int dynamicXuanFuLeft = dynamicWanJiaLeft;
            int dynamicQianShouLeft = dynamicChuanSongLeft + BaseChuanSongWidth + chuangtiUI_juli;
            int dynamicQinQinLeft = dynamicQianShouLeft;
            int dynamicBeiLeft = dynamicQianShouLeft;
            int dynamicShadowFollowLeft = dynamicXuanFuLeft + BaseChuanSongWidth + chuangtiUI_juli;
            int dynamicWanjiaTop = dynamicCaiDanTop;
            int dynamicShezhiTop = dynamicWanjiaTop + dynamicPanelHeight + chuangtiUI_juli;
            int dynamicGongNengTop = dynamicCaiDanTop;
            int dynamicWutiTop = dynamicGongNengTop + dynamicPanelHeight + chuangtiUI_juli;
            int dynamicChuanSongTop = dynamicCaiDanTop;
            int dynamicXuanFuTop = dynamicChuanSongTop + dynamicPanelHeight + chuangtiUI_juli;
            int dynamicQianShouTop = dynamicCaiDanTop;
            int dynamicQinQinTop = dynamicXuanFuTop;
            int dynamicBeiTop = dynamicXuanFuTop;

            bool unchanged =
                mainUI_kuan == dynamicMainWidth &&
                mainUI_left == dynamicMainLeft &&
                caidanUI_kuan == dynamicCaiDanWidth &&
                caidanUI_left == dynamicCaiDanLeft &&
                caidanUI_top == dynamicCaiDanTop &&
                caidanUI_gao == dynamicCaiDanHeight &&
                wanjiaUI_kuan == dynamicWanJiaWidth &&
                wanjiaUI_gao == dynamicPanelHeight &&
                wanjiaUI_left == dynamicWanJiaLeft &&
                wanjiaUI_top == dynamicWanjiaTop &&
                gongnengUI_left == dynamicGongNengLeft &&
                gongnengUI_gao == dynamicPanelHeight &&
                gongnengUI_top == dynamicGongNengTop &&
                wutiUI_left == dynamicWutiLeft &&
                wutiUI_gao == dynamicPanelHeight + chuangtiUI_juli &&
                wutiUI_top == dynamicWutiTop &&
                shezhiUI_left == dynamicSheZhiLeft &&
                shezhiUI_gao == dynamicPanelHeight + chuangtiUI_juli &&
                shezhiUI_top == dynamicShezhiTop &&
                chuansongUI_left == dynamicChuanSongLeft &&
                chuansongUI_gao == dynamicPanelHeight &&
                chuansongUI_top == dynamicChuanSongTop &&
                xuanfuUI_left == dynamicXuanFuLeft &&
                xuanfuUI_gao == dynamicPanelHeight &&
                xuanfuUI_top == dynamicXuanFuTop &&
                qianshouUI_left == dynamicQianShouLeft &&
                qianshouUI_gao == dynamicPanelHeight &&
                qianshouUI_top == dynamicQianShouTop &&
                qinqinUI_left == dynamicQinQinLeft &&
                qinqinUI_gao == dynamicPanelHeight &&
                qinqinUI_top == dynamicQinQinTop &&
                beiUI_left == dynamicBeiLeft &&
                beiUI_gao == dynamicPanelHeight &&
                beiUI_top == dynamicBeiTop &&
                shadowFollowUI_left == dynamicShadowFollowLeft &&
                shadowFollowUI_top == dynamicXuanFuTop;

            if (unchanged)
            {
                return;
            }

            mainUI_kuan = dynamicMainWidth;
            mainUI_left = dynamicMainLeft;
            zhuangtaiUI_kuan = dynamicMainWidth;
            caidanUI_kuan = dynamicCaiDanWidth;
            caidanUI_gao = dynamicCaiDanHeight;
            wanjiaUI_kuan = dynamicWanJiaWidth;
            wanjiaUI_gao = dynamicPanelHeight;
            shezhiUI_kuan = dynamicWanJiaWidth;
            shezhiUI_gao = dynamicPanelHeight + chuangtiUI_juli;
            gongnengUI_kuan = BaseGongNengWidth;
            gongnengUI_gao = dynamicPanelHeight;
            wutiUI_kuan = BaseWutiWidth;
            wutiUI_gao = dynamicPanelHeight + chuangtiUI_juli;
            chuansongUI_kuan = BaseChuanSongWidth;
            chuansongUI_gao = dynamicPanelHeight;
            xuanfuUI_kuan = BaseChuanSongWidth;
            xuanfuUI_gao = dynamicPanelHeight;
            qianshouUI_kuan = BaseChuanSongWidth;
            qianshouUI_gao = dynamicPanelHeight;
            qinqinUI_kuan = BaseChuanSongWidth;
            qinqinUI_gao = dynamicPanelHeight;
            beiUI_kuan = BaseChuanSongWidth;
            beiUI_gao = dynamicPanelHeight;

            caidanUI_left = dynamicCaiDanLeft;
            caidanUI_top = dynamicCaiDanTop;
            gongnengUI_left = dynamicGongNengLeft;
            gongnengUI_top = dynamicGongNengTop;
            wutiUI_left = dynamicWutiLeft;
            wutiUI_top = dynamicWutiTop;
            wanjiaUI_left = dynamicWanJiaLeft;
            wanjiaUI_top = dynamicWanjiaTop;
            shezhiUI_left = dynamicSheZhiLeft;
            shezhiUI_top = dynamicShezhiTop;
            chuansongUI_left = dynamicChuanSongLeft;
            chuansongUI_top = dynamicChuanSongTop;
            xuanfuUI_left = dynamicXuanFuLeft;
            xuanfuUI_top = dynamicXuanFuTop;
            qianshouUI_left = dynamicQianShouLeft;
            qianshouUI_top = dynamicQianShouTop;
            qinqinUI_left = dynamicQinQinLeft;
            qinqinUI_top = dynamicQinQinTop;
            beiUI_left = dynamicBeiLeft;
            beiUI_top = dynamicBeiTop;
            shadowFollowUI_left = dynamicShadowFollowLeft;
            shadowFollowUI_top = dynamicXuanFuTop;

            mainUiRect = new Rect(mainUI_left, mainUI_top, mainUI_kuan, mainUI_gao);
            caidanUiRect = new Rect(caidanUI_left, caidanUI_top, caidanUI_kuan, caidanUI_gao);
            gongnengUiRect = new Rect(gongnengUI_left, gongnengUI_top, gongnengUI_kuan, gongnengUI_gao);
            wanjiaUiRect = new Rect(wanjiaUI_left, wanjiaUI_top, wanjiaUI_kuan, wanjiaUI_gao);
            shezhiUiRect = new Rect(shezhiUI_left, shezhiUI_top, shezhiUI_kuan, shezhiUI_gao);
            wutiUiRect = new Rect(wutiUI_left, wutiUI_top, wutiUI_kuan, wutiUI_gao);
            chuansongUiRect = new Rect(chuansongUI_left, chuansongUI_top, chuansongUI_kuan, chuansongUI_gao);
            xuanfuUiRect = new Rect(xuanfuUI_left, xuanfuUI_top, xuanfuUI_kuan, xuanfuUI_gao);
            qianshouUiRect = new Rect(qianshouUI_left, qianshouUI_top, qianshouUI_kuan, qianshouUI_gao);
            qinqinUiRect = new Rect(qinqinUI_left, qinqinUI_top, qinqinUI_kuan, qinqinUI_gao);
            beiUiRect = new Rect(beiUI_left, beiUI_top, beiUI_kuan, beiUI_gao);
            shadowFollowUiRect = new Rect(shadowFollowUI_left, shadowFollowUI_top, shadowFollowUI_kuan, shadowFollowUI_gao);

            caidan.SetRect(caidanUiRect);
            gongneng.SetRect(gongnengUiRect);
            wanjia.SetRect(wanjiaUiRect);
            shezhi.SetRect(shezhiUiRect);
            wuti.SetRect(wutiUiRect);
            chuansong.SetRect(chuansongUiRect);
            xuanfu.SetRect(xuanfuUiRect);
            qianshou.SetRect(qianshouUiRect);
            qinqin.SetRect(qinqinUiRect);
            bei.SetRect(beiUiRect);
            shadowFollow.SetRect(shadowFollowUiRect);
        }

        void Awake()
        {
            // 使用Debug.Log()方法来将文本输出到控制台
            //Debug.Log("Hello, world!");
            Debug.Log("YxMod 加载成功!");

        }

        // 在所有插件全部启动完成后会调用Start()方法，执行顺序在Awake()后面；
        void Start()
        {

            mainUiBoxTexture = RoundedUI.Texture(100, 100, 100);
            closeTexture = RoundedUI.Texture(234, 132, 123);
            UI.UI_ChuShiHua();
            UI_SheZhi.ChuShiHua();
            UI_GongNeng.ChuShiHua();
            YanSe.GetHumanHwnd();//获取游戏Hwnd
            gameObject.AddComponent<HotKey>(); 
            gameObject.AddComponent<UI_SheZhi>(); 


        }

        // 插件启动后会一直循环执行Update()方法，可用于监听事件或判断键盘按键，执行顺序在Start()后面

        void Update()
        {
            if (HotKeyEditor.BlockGameplayInput || YxModDll.Mod.Features.ReplayMenu.IsOpen || ItemPendantMenu.IsOpen)
            {
                if (MenuSystem.instance != null) MenuSystem.instance.EnterMenuInputMode();
                return;
            }
            if (!NetChat.typing && GUIUtility.keyboardControl == 0 && HotKey.Is(HotKey.Pets))
            {
                Pets.PetHostUI.Toggle();
                return;
            }
            

            if (Input.GetKeyDown(KeyCode.Home))
            {
                if (ShowUI)
                {
                    ShowCaiDanUI2 = ShowCaiDanUI; ShowCaiDanUI = false;
                    ShowGongNengUI2 = ShowGongNengUI; ShowGongNengUI = false;
                    ShowWanJiaUI2 = ShowWanJiaUI; ShowWanJiaUI = false;
                    ShowWuTiUI2 = ShowWuTiUI; ShowWuTiUI = false;
                    ShowSheZhiUI2 = ShowSheZhiUI; ShowSheZhiUI = false;
                    ShowChuanSongUI2 = ShowChuanSongUI; ShowChuanSongUI = false;
                    ShowXuanFuUI2 = ShowXuanFuUI; ShowXuanFuUI = false;
                    ShowQianShouUI2 = ShowQianShouUI; ShowQianShouUI = false;
                    ShowQinQinUI2 = ShowQinQinUI; ShowQinQinUI = false;
                    ShowBeiUI2 = ShowBeiUI; ShowBeiUI = false;
                    ShowHuanTuUI2 = ShowHuanTuUI; ShowHuanTuUI=false;
                    ShowWorkShopUI2 = ShowWorkShopUI; ShowWorkShopUI = false;
                    ShowShadowFollowUI2 = ShowShadowFollowUI; ShowShadowFollowUI = false;
                    ShowShuBiao = false;
                }
                else
                {
                    ShowCaiDanUI = ShowCaiDanUI2;
                    ShowGongNengUI = ShowGongNengUI2;
                    ShowWanJiaUI = ShowWanJiaUI2;
                    ShowWuTiUI = ShowWuTiUI2;
                    ShowSheZhiUI = ShowSheZhiUI2;
                    ShowChuanSongUI = ShowChuanSongUI2;
                    ShowXuanFuUI = ShowXuanFuUI2;
                    ShowQianShouUI = ShowQianShouUI2;
                    ShowQinQinUI = ShowQinQinUI2;
                    ShowBeiUI = ShowBeiUI2;
                    ShowHuanTuUI = ShowHuanTuUI2;
                    ShowWorkShopUI = ShowWorkShopUI2;
                    ShowShadowFollowUI = ShowShadowFollowUI2;
                    ShowShuBiao = true;
                }
                ShowUI = !ShowUI;
            }

            NormalizeMergedWorkshopWindowState();
            UI_WorkShop.UpdateVisibility(ShowWorkShopUI || ShowHuanTuUI);


            if (HotKey.Is(HotKey.CaiDan) && !NetChat.typing)
            {
                if (MiniMap.IsWorldMapOpen)
                {
                    MiniMap.CloseWorldMap();
                }
                else if (HasAnyManagedWindowOpen())
                {
                    XianShiCaiDan(false);
                }
                else
                {
                    XianShiCaiDan();
                }
            }
            if (ShowUI && !MiniMap.IsWorldMapOpen)
            {
                if (HotKey.Is(HotKey.WanJiaKongZhi) && !NetChat.typing)
                {
                    ToggleSimpleWindow(ref ShowWanJiaUI);
                }
                if (HotKey.Is(HotKey.HuanTu) && !NetChat.typing && !Human.Localplayer.hasGrabbed)
                {
                    ToggleMergedHuanTuWindow(false);
                }
                if (HotKey.Is(HotKey.SheZhi) && !NetChat.typing)
                {
                    ToggleSimpleWindow(ref ShowSheZhiUI);
                }
                if (HotKey.Is(HotKey.WuTiKongZhi) && !NetChat.typing)
                {
                    ToggleSimpleWindow(ref ShowWuTiUI);
                }
                if (HotKey.Is(HotKey.GongNengKaiGuan) && !NetChat.typing)
                {
                    ToggleSimpleWindow(ref ShowGongNengUI);
                }
                if (HotKey.Is(HotKey.ChuanSongChuangKou) && !NetChat.typing)
                {
                    ToggleChuanSongWindow();
                }
                if (HotKey.Is(HotKey.XuanFuChuangKou) && !NetChat.typing)
                {
                    ToggleXuanFuWindow();
                }
                if (HotKey.Is(HotKey.QianShouChuangKou) && !NetChat.typing)
                {
                    ToggleQianShouWindow();
                }
                if (HotKey.Is(HotKey.QinQinChuangKou) && !NetChat.typing)
                {
                    ToggleQinQinWindow();
                }
            }
            if ((Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift)) && !NetChat.typing && !MiniMap.IsWorldMapOpen)
            {
                //Debug.Log("按了shift");
                if(!HasAnyManagedWindowOpen() && UI_SheZhi.shift_xianshishubiao)
                {
                    //Debug.Log("显示鼠标");
                    ShowShuBiao = !ShowShuBiao;
                    if (ShowShuBiao)
                    {
                        Chat.TiShi(NetGame.instance.local, "你按下了Shift键，已显示鼠标");
                    }
                }

            }
            bool shouldShowMouse = ShowShuBiao || NetChat.typing || MiniMap.IsWorldMapOpen || Pets.PetHostUI.petWindowOn;
            bool isMouseShown = Utils.useMenuInput.Invoke(MenuSystem.instance);

            if (shouldShowMouse != isMouseShown)
            {
                if (shouldShowMouse)
                    MenuSystem.instance.EnterMenuInputMode();
                else
                    MenuSystem.instance.ExitMenuInputMode();
            }
            UI_CaiDan.Update();//更新头顶灯光跟随
            UI_WuTi.Update();
            UI_HuanTu.Update();//

            if (Input.GetKeyDown(KeyCode.F8) && !MiniMap.IsWorldMapOpen)
            {
                if (FreeRoamCam.allowFreeRoam)
                {
                    UI_Main.XianShiCaiDan(false);
                    ShowUI2 = UI_Main.ShowUI; UI_Main.ShowUI = false;
                }
                else
                {
                    UI_Main.ShowUI = ShowUI2;
                }
            }
        }
        public static void XianShiCaiDan(bool xianshi = true)
        {
            ShowUI = true;
            if (xianshi)
            {
                ShowCaiDanUI = true;
                ShowGongNengUI = ShowGongNengUI2;
                ShowWanJiaUI = ShowWanJiaUI2;
                ShowWuTiUI = ShowWuTiUI2;
                //ShowYuLeUI = ShowYuLeUI2;
                ShowSheZhiUI = ShowSheZhiUI2;
                ShowChuanSongUI = ShowChuanSongUI2;
                ShowXuanFuUI = ShowXuanFuUI2;
                ShowQianShouUI = ShowQianShouUI2;
                ShowQinQinUI = ShowQinQinUI2;
                ShowBeiUI = ShowBeiUI2;
                ShowHuanTuUI = ShowHuanTuUI2;
                ShowWorkShopUI = ShowWorkShopUI2;
                ShowShadowFollowUI = ShowShadowFollowUI2;
                ShowShuBiao = true;
            }
            else
            {
                ShowCaiDanUI2 = ShowCaiDanUI; ShowCaiDanUI = false;
                ShowGongNengUI2 = ShowGongNengUI; ShowGongNengUI = false;
                ShowWanJiaUI2 = ShowWanJiaUI; ShowWanJiaUI = false;
                ShowWuTiUI2 = ShowWuTiUI; ShowWuTiUI = false;
                //ShowYuLeUI2 = ShowYuLeUI; ShowYuLeUI = false;
                ShowSheZhiUI2 = ShowSheZhiUI; ShowSheZhiUI = false;
                ShowChuanSongUI2 = ShowChuanSongUI; ShowChuanSongUI = false;
                ShowXuanFuUI2 = ShowXuanFuUI; ShowXuanFuUI = false;
                ShowQianShouUI2 = ShowQianShouUI; ShowQianShouUI = false;
                ShowQinQinUI2 = ShowQinQinUI; ShowQinQinUI = false;
                ShowBeiUI2 = ShowBeiUI; ShowBeiUI = false;
                ShowHuanTuUI2 = ShowHuanTuUI; ShowHuanTuUI = false;
                ShowWorkShopUI2 = ShowWorkShopUI; ShowWorkShopUI = false;
                ShowShadowFollowUI2 = ShowShadowFollowUI; ShowShadowFollowUI = false;
                ShowShuBiao = false;
            }
        }

        // 在插件关闭时会调用OnDestroy()方法
        void OnDestroy()
        {
            UI_WorkShop.ReleaseRuntimeResources();
        }

        private void OnApplicationQuit() => RoundedUI.Release();


        void OnGUI()
        {
            if (HotKeyEditor.IsOpen || YxModDll.Mod.Features.ReplayMenu.IsOpen || ItemPendantMenu.IsOpen) return;
            if (MiniMap.IsWorldMapOpen) return;
            using (UI.BeginGuiScale())
            {
                UI.EnsureStyles();
                RefreshDynamicLayout();
                UI.currentTooltip = null;
                if (!UI_SheZhi.shift_xianshishubiao)
                {
                    ShowShuBiao = false;
                }
            //if (ShowShuBiao)
            //{
            //    GUI.Label(new Rect(10, Screen.height / 2 - 10, 200, 20), ColorfulSpeek.colorshows("按 Shift 键切换显示鼠标"));
            //}
            if (ShowUI)
            {
                //if (FreeRoamCam.allowFreeRoam) return;
                mainUi();//创建主界面
            }
            if (ShowCaiDanUI)
            {
                ShowUI = true; ShowShuBiao = true;
                //UI_Windows.biaotiUiweith = caidanUI_kuan;
                caidan.CreatWindowsUi(UiState.CaiDan);
            }

            if (ShowChuanSongUI || ShowXuanFuUI || ShowQianShouUI || ShowQinQinUI || ShowBeiUI)
            {
                if (ShowChuanSongUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    chuansong.CreatWindowsUi(UiState.ChuanSong);
                    //ShowXuanFuUI = false;
                }
                if (ShowXuanFuUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    xuanfu.CreatWindowsUi(UiState.XuanFu);
                    //ShowChuanSongUI = false;
                }
                if (ShowQianShouUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    qianshou.CreatWindowsUi(UiState.QianShou);
                    //ShowChuanSongUI = false;
                }
                if (ShowQinQinUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    qinqin.CreatWindowsUi(UiState.QinQin);
                }
                if (ShowBeiUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    bei.CreatWindowsUi(UiState.Bei);
                    //ShowChuanSongUI = false;
                }
            }

            else
            {
                if (ShowGongNengUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    //UI_Windows.biaotiUiweith = gongnengUI_kuan;
                    gongneng.CreatWindowsUi(UiState.GongNengKaiGuan);
                }
                if (ShowWanJiaUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    //UI_Windows.biaotiUiweith = wanjiaUI_kuan;
                    wanjia.CreatWindowsUi(UiState.WanJiaKongZhi);
                }
                if (ShowSheZhiUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    //UI_Windows.biaotiUiweith = shezhiUI_kuan;
                    shezhi.CreatWindowsUi(UiState.SheZhi);
                }
                if(ShowHuanTuUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    huantu.CreatWindowsUi(UiState.HuanTu);
                }
                if (ShowShadowFollowUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    shadowFollow.CreatWindowsUi(UiState.ShadowFollow);
                }
            }
                if (ShowWuTiUI)
                {
                    ShowUI = true; ShowShuBiao = true;
                    wuti.CreatWindowsUi(UiState.WuTiKongZhi);
                }
                UI.DrawTooltip();
            }

        }

        private void mainUi()//创建主界面
        {
            // 判断是否有任意子菜单打开
            bool hasAnySubMenuOpen = ShowCaiDanUI || ShowWanJiaUI || ShowGongNengUI || ShowWuTiUI || ShowSheZhiUI || ShowChuanSongUI || ShowXuanFuUI || ShowQianShouUI || ShowQinQinUI || ShowBeiUI || ShowHuanTuUI || ShowWorkShopUI;

            // 判断鼠标是否在主界面区域内
            Vector2 mousePos = Event.current.mousePosition;
            bool isMouseInside = mainUiRect.Contains(mousePos);

            // 满足条件才透明（没有子菜单，鼠标也不在界面内）
            float alpha = (!hasAnySubMenuOpen && !isMouseInside) ? 0.3f : 1.0f;

            // 设置 GUI 颜色
            Color oldColor = GUI.color;
            try
            {
                GUI.color = new Color(1f, 1f, 1f, alpha);

                UI.CreatUiBox(mainUiRect, mainUiBoxTexture);
                //mainUiBox();
                GUILayout.BeginArea(mainUiRect);
                GUILayout.BeginHorizontal();
                GUILayout.Space(10);

                mainUiBox_BiaoTi();
                mainUiBox_Tabs();
                mainUiBox_Close();

                GUILayout.Space(5);
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
            }
            finally { GUI.color = oldColor; }
        }
        //private void mainUiBox()//创建主界面Box
        //{
        //    GUIStyle myGuiStyle = new GUIStyle(GUI.skin.box)
        //    {
        //        normal = { background = mainUiBoxTexture },
        //    };
        //    GUI.Box(mainUiRect, GUIContent.none, myGuiStyle);
        //}
        private void mainUiBox_BiaoTi()//创建主界面标题
        {
            GUIStyle titleStyle = GetMainUiTitleStyle();
            string title = MainUiTitleText;
            // 与主栏宽度计算使用同一内容和样式，避免缩放后版本号换行并被裁掉。
            Vector2 titleSize = titleStyle.CalcSize(new GUIContent(title));
            GUILayout.BeginVertical(GUILayout.Width(Mathf.Ceil(titleSize.x) + titleStyle.margin.horizontal));
            GUILayout.FlexibleSpace();
            GUILayout.Label(title, titleStyle, GUILayout.Width(Mathf.Ceil(titleSize.x)), GUILayout.Height(Mathf.Ceil(titleSize.y)));
            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
        }

        private void mainUiBox_Tabs()//创建主界面按钮集合
        {
            UI.CreatAnNiu_AnXia("菜单(Tab)", ref ShowCaiDanUI);
            UI.CreatAnNiu_AnXia("玩家控制(P)", ref ShowWanJiaUI);
            UI.CreatAnNiu_AnXia("功能开关(K)", ref ShowGongNengUI);
            UI.CreatAnNiu_AnXia("物体控制(I)", ref ShowWuTiUI);
            DrawMergedHuanTuButton();
            UI.CreatAnNiu_AnXia("设置(O)", ref ShowSheZhiUI);
        }

        private void DrawMergedHuanTuButton()
        {
            GUILayout.BeginVertical();
            GUILayout.FlexibleSpace();
            if (UI.TabButton("换图(H)", ShowHuanTuUI))
            {
                ToggleMergedHuanTuWindow(false);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();
        }



        private void mainUiBox_Close()//关闭按钮
        {
            GUIStyle styleButton = new GUIStyle(GUI.skin.button);
            styleButton.normal.background = closeTexture; // 按钮的背景纹理
            //styleButton.active.background = anniuTexture2; // 假设按下时的纹理
            styleButton.hover.background = styleButton.normal.background;
            styleButton.normal.textColor = new Color32(220, 220, 220, 255);// Color.white;
            styleButton.hover.textColor = Color.white;
            styleButton.alignment = TextAnchor.MiddleCenter;
            styleButton.fontSize = 20;

            GUILayout.FlexibleSpace();
            GUILayout.BeginVertical();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Home", styleButton, GUILayout.Width(64)))
            {
                ShowCaiDanUI2 = ShowCaiDanUI; ShowCaiDanUI = false;
                ShowGongNengUI2 = ShowGongNengUI; ShowGongNengUI = false;
                ShowWanJiaUI2 = ShowWanJiaUI; ShowWanJiaUI = false;
                ShowWuTiUI2 = ShowWuTiUI; ShowWuTiUI = false;
                ShowWorkShopUI2 = ShowWorkShopUI; ShowWorkShopUI = false;
                //ShowYuLeUI2 = ShowYuLeUI; ShowYuLeUI = false;
                ShowSheZhiUI2 = ShowSheZhiUI; ShowSheZhiUI = false;
                ShowChuanSongUI2 = ShowChuanSongUI; ShowChuanSongUI = false;
                ShowXuanFuUI2 = ShowXuanFuUI; ShowXuanFuUI = false;
                ShowQianShouUI2 = ShowQianShouUI; ShowQianShouUI = false;
                ShowQinQinUI2 = ShowQinQinUI; ShowQinQinUI = false;
                ShowBeiUI2 = ShowBeiUI; ShowBeiUI = false;

                ShowUI = false;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndVertical();

        }
        //void Update()
        //{
        //    // 确保窗口不会超出屏幕范围
        //    //Rect screenRect = new Rect(0, 0, Screen.width, Screen.height);
        //    //windowRect2 = GUI.Window(0, windowRect, DrawWindowContent, "", GUIStyle.none, GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false));
        //    //windowRect2 = GUIUtility.ClampRect(windowRect, screenRect);
        //}




    }
}
