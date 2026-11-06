using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    internal class UI_XuanFu
    {
        private static Vector2 wuti_scrollPosition;
        public static int humanID = -1;
        public static int yuan_humanID = 1;
        public static string yuan_humanToken = "";
        public static int left = UI_Main.xuanfuUI_left;
        public static int top = UI_Main.xuanfuUI_top;

        public static void SetSourceHuman(Human sourceHuman, int fallbackIndex)
        {
            yuan_humanID = fallbackIndex;
            yuan_humanToken = Chat.GetHumanTargetToken(sourceHuman);
            humanID = -1;
            wuti_scrollPosition = Vector2.zero;
        }

        public static void SetSourceHumanByListIndex(int sourceIndex)
        {
            SetSourceHuman(UI.GetHumanByListIndex(sourceIndex, true), sourceIndex);
        }

        public static void CreatUI()
        {
            CreatUI(UI_Main.xuanfuUI_kuan, UI_Main.xuanfuUI_gao - UI_Windows.biaotiUiheight);
        }

        internal static void CreatUI(float kehuquWeith, float kehuquHeight)
        {

            Rect humanlistRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(humanlistRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(humanlistRect);
            UI.CreatAnNiu("取消悬浮", false, QuXiaoXuanFu);
            GUILayout.Space(10);

            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandWidth(true)); //开始滚动视图区域

            int i = humanID;
            string targetToken;
            if (UI.TryCreatHumanListTargetToken(ref i, false, out targetToken) && humanID != i)
            {
                humanID = i;
                XuanFuYu(yuan_humanToken, targetToken, yuan_humanID, humanID);
                humanID = -1;

            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        public static void XuanFuYu(int yuanhuman,int inthuman)//悬浮于 human编号
        {
            XuanFuYu(UI.GetHumanTargetTokenByListIndex(yuanhuman, true), UI.GetHumanTargetTokenByListIndex(inthuman, false), yuanhuman, inthuman);
        }

        private static void XuanFuYu(string sourceToken, string targetToken, int sourceIndex, int targetIndex)
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(sourceToken, sourceIndex, true);
            Human targetHuman = UI.GetHumanByTargetTokenOrListIndex(targetToken, targetIndex, false);
            if (sourceHuman == null || targetHuman == null)
            {
                return;
            }
            if (sourceHuman == targetHuman)
            {
                Chat.TiShi(NetGame.instance.local, "不能当自己的头部挂件");
                return;
            }
            if (WorldMapActions.UseChatCommands)
            {
                if (!WorldMapActions.TryExecute(WorldMapAction.Head, sourceHuman, targetHuman, out string result))
                {
                    Chat.TiShi(NetGame.instance.local, result);
                    return;
                }
            }
            else if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.guajianxitong_KaiGuan)
                {
                    UI_GongNeng.guajianxitong_KaiGuan = true;
                    UI_GongNeng.GuaJianXiTong();
                }
                YxMod.SetGuaJian(targetHuman, sourceHuman);
            }
            else if (NetGame.isClient && (YxMod.YxModServer || ModNetwork.HumanHostControls))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("xfy"), $"{Chat.GetHumanTargetToken(sourceHuman)}|{Chat.GetHumanTargetToken(targetHuman)}");//传送至
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.XuanFu)) return;
            UI_Main.ShowXuanFuUI = false;
            UI_CaiDan.JiXu();
        }
        public static void QuXiaoXuanFu()//取消悬浮
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(yuan_humanToken, yuan_humanID, true);
            if (sourceHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                YxMod.QuXiaoGuaJian(sourceHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qxxf"), Chat.GetHumanTargetToken(sourceHuman));//取消挂件
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.XuanFu)) return;
            UI_Main.ShowXuanFuUI = false;
            UI_CaiDan.JiXu();
        }
    }
}
