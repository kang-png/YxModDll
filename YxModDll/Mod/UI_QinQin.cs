using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    internal class UI_QinQin
    {
        private static Vector2 wuti_scrollPosition;
        public static int humanID = -1;
        public static int yuan_humanID = 1;
        public static string yuan_humanToken = "";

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
            CreatUI(UI_Main.qinqinUI_kuan, UI_Main.qinqinUI_gao - UI_Windows.biaotiUiheight);
        }

        internal static void CreatUI(float kehuquWeith, float kehuquHeight)
        {

            Rect humanlistRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(humanlistRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(humanlistRect);
            UI.CreatAnNiu("取消亲亲", false, QuXiaoQinQin);

            GUILayout.Space(10);

            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandWidth(true));

            int i = humanID;
            string targetToken;
            if (UI.TryCreatHumanListTargetToken(ref i, false, out targetToken) && humanID != i)
            {
                humanID = i;
                QinQin(yuan_humanToken, targetToken, yuan_humanID, humanID);
                humanID = -1;
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        public static void QinQin(int yuanhuman, int inthuman)
        {
            QinQin(UI.GetHumanTargetTokenByListIndex(yuanhuman, true), UI.GetHumanTargetTokenByListIndex(inthuman, false), yuanhuman, inthuman);
        }

        private static void QinQin(string sourceToken, string targetToken, int sourceIndex, int targetIndex)
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(sourceToken, sourceIndex, true);
            Human targetHuman = UI.GetHumanByTargetTokenOrListIndex(targetToken, targetIndex, false);
            if (sourceHuman == null || targetHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.qinqinxitong_KaiGuan)
                {
                    UI_GongNeng.qinqinxitong_KaiGuan = true;
                    UI_GongNeng.QinQinXiTong();
                }
                YxMod.SetQinQin(sourceHuman, targetHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qq"), $"{Chat.GetHumanTargetToken(sourceHuman)}|{Chat.GetHumanTargetToken(targetHuman)}");
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.QinQin)) return;
            UI_Main.ShowQinQinUI = false;
            UI_CaiDan.JiXu();
        }

        public static void QuXiaoQinQin()
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(yuan_humanToken, yuan_humanID, true);
            if (sourceHuman == null)
            {
                return;
            }
            if (NetGame.isServer || NetGame.isLocal)
            {
                YxMod.QuXiaoQinQin(sourceHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qxqq"), Chat.GetHumanTargetToken(sourceHuman));
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.QinQin)) return;
            UI_Main.ShowQinQinUI = false;
            UI_CaiDan.JiXu();
        }
    }
}
