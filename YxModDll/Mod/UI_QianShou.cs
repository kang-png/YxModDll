using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    internal class UI_QianShou
    {
        private static Vector2 wuti_scrollPosition;
        public static int humanID = -1;
        public static int yuan_humanID = 1;
        public static string yuan_humanToken = "";
        public static int left = UI_Main.qianshouUI_left;
        public static int top = UI_Main.qianshouUI_top;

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
            CreatUI(UI_Main.qianshouUI_kuan, UI_Main.qianshouUI_gao - UI_Windows.biaotiUiheight);
        }

        internal static void CreatUI(float kehuquWeith, float kehuquHeight)
        {

            Rect humanlistRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(humanlistRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(humanlistRect);
            UI.CreatAnNiu("取消牵手", false, QuXiaoQianShou);

            GUILayout.Space(10);

            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandWidth(true)); //开始滚动视图区域

            int i = humanID;
            string targetToken;
            if (UI.TryCreatHumanListTargetToken(ref i, false, out targetToken) && humanID != i)
            {
                humanID = i;
                QianShou(yuan_humanToken, targetToken, yuan_humanID, humanID);
                humanID = -1;

            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        public static void QianShou(int yuanhuman,int inthuman)//牵手 human编号
        {
            QianShou(UI.GetHumanTargetTokenByListIndex(yuanhuman, true), UI.GetHumanTargetTokenByListIndex(inthuman, false), yuanhuman, inthuman);
        }

        private static void QianShou(string sourceToken, string targetToken, int sourceIndex, int targetIndex)
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(sourceToken, sourceIndex, true);
            Human targetHuman = UI.GetHumanByTargetTokenOrListIndex(targetToken, targetIndex, false);
            if (sourceHuman == null || targetHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.qianshouxitong_KaiGuan)
                {
                    UI_GongNeng.qianshouxitong_KaiGuan = true;
                    UI_GongNeng.QianShouXiTong();
                }
                YxMod.SetQianShou(sourceHuman, targetHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qs"), $"{Chat.GetHumanTargetToken(sourceHuman)}|{Chat.GetHumanTargetToken(targetHuman)}");//
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.QianShou)) return;
            UI_Main.ShowQianShouUI = false;
            UI_CaiDan.JiXu();
        }
        public static void QuXiaoQianShou()//取消
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(yuan_humanToken, yuan_humanID, true);
            if (sourceHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                YxMod.QuXiaoQianShou(sourceHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qxqs"), Chat.GetHumanTargetToken(sourceHuman));//取消挂件
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.QianShou)) return;
            UI_Main.ShowQianShouUI = false;
            UI_CaiDan.JiXu();
        }
    }
}
