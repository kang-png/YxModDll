using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    internal class UI_QinQin
    {
        private static Vector2 wuti_scrollPosition;
        public static int humanID = -1;
        public static int yuan_humanID = 1;

        public static void CreatUI()
        {
            float kehuquHeight = UI_Main.qinqinUI_gao - UI_Windows.biaotiUiheight;
            float kehuquWeith = UI_Main.qinqinUI_kuan;

            Rect humanlistRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(humanlistRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(humanlistRect);
            UI.CreatAnNiu("取消亲亲", false, QuXiaoQinQin);

            GUILayout.Space(10);

            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandWidth(true));

            int i = UI.CreatHumanList(humanID, false);
            if (humanID != i)
            {
                humanID = i;
                QinQin(yuan_humanID, humanID);
                humanID = -1;
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        public static void QinQin(int yuanhuman, int inthuman)
        {
            Human sourceHuman = UI.GetHumanByListIndex(yuanhuman, true);
            Human targetHuman = UI.GetHumanByListIndex(inthuman, false);
            if (sourceHuman == null || targetHuman == null)
            {
                return;
            }
            if (NetGame.isServer)
            {
                if (!UI_GongNeng.qianshouxitong_KaiGuan)
                {
                    UI_GongNeng.qianshouxitong_KaiGuan = true;
                    UI_GongNeng.QianShouXiTong();
                }
                YxMod.SetQinQin(sourceHuman, targetHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qq"), $"{Chat.GetHumanTargetToken(sourceHuman)}|{Chat.GetHumanTargetToken(targetHuman)}");
            }
            UI_Main.ShowQinQinUI = false;
            UI_CaiDan.JiXu();
        }

        public static void QuXiaoQinQin()
        {
            Human sourceHuman = UI.GetHumanByListIndex(yuan_humanID, true);
            if (sourceHuman == null)
            {
                return;
            }
            if (NetGame.isServer)
            {
                YxMod.QuXiaoQinQin(sourceHuman);
            }
            else if (NetGame.isClient && YxMod.YxModServer)
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qxqq"), Chat.GetHumanTargetToken(sourceHuman));
            }
            UI_Main.ShowQinQinUI = false;
            UI_CaiDan.JiXu();
        }
    }
}
