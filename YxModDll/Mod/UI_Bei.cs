using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    internal class UI_Bei
    {
        private static Vector2 wuti_scrollPosition;
        public static int humanID = -1;
        public static int yuan_humanID = 1;
        public static string yuan_humanToken = "";
        public static int left = UI_Main.beiUI_left;
        public static int top = UI_Main.beiUI_top;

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
            CreatUI(UI_Main.beiUI_kuan, UI_Main.beiUI_gao - UI_Windows.biaotiUiheight);
        }

        internal static void CreatUI(float kehuquWeith, float kehuquHeight)
        {

            Rect humanlistRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(humanlistRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(humanlistRect);
            UI.CreatAnNiu("取消被背", false, QuXiaoBeiBei);

            GUILayout.Space(10);

            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandWidth(true)); //开始滚动视图区域

            int i = humanID;
            string targetToken;
            if (UI.TryCreatHumanListTargetToken(ref i, false, out targetToken) && humanID != i)
            {
                humanID = i;
                Bei(yuan_humanToken, targetToken, yuan_humanID, humanID);
                humanID = -1;

            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        public static void Bei(int yuanhuman,int inthuman)// human编号
        {
            Bei(UI.GetHumanTargetTokenByListIndex(yuanhuman, true), UI.GetHumanTargetTokenByListIndex(inthuman, false), yuanhuman, inthuman);
        }

        private static void Bei(string sourceToken, string targetToken, int sourceIndex, int targetIndex)
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(sourceToken, sourceIndex, true);
            Human targetHuman = UI.GetHumanByTargetTokenOrListIndex(targetToken, targetIndex, false);
            if (sourceHuman == null || targetHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.guajianxitong_KaiGuan)
                {
                    UI_GongNeng.guajianxitong_KaiGuan = true;
                    UI_GongNeng.GuaJianXiTong();
                }
                c_BeiRen.BeiRen(sourceHuman, targetHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("beiren"), $"{Chat.GetHumanTargetToken(sourceHuman)}|{Chat.GetHumanTargetToken(targetHuman)}");//
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.Bei)) return;
            UI_Main.ShowBeiUI = false;
            UI_CaiDan.JiXu();
        }
        public static void QuXiaoBeiBei()//取消
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(yuan_humanToken, yuan_humanID, true);
            if (sourceHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                c_BeiRen.QuXiaoBeiRen(sourceHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qxbeiren"), Chat.GetHumanTargetToken(sourceHuman));//取消挂件
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.Bei)) return;
            UI_Main.ShowBeiUI = false;
            UI_CaiDan.JiXu();
        }
    }
}
