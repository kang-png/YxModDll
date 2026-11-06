using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    internal class UI_ChuanSong
    {
        private static Vector2 wuti_scrollPosition;
        public static int humanID = -1;
        public static int yuan_humanID =1;
        public static string yuan_humanToken = "";
        public static int left = UI_Main.chuansongUI_left;
        public static int top = UI_Main.chuansongUI_top;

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
            CreatUI(UI_Main.chuansongUI_kuan, UI_Main.chuansongUI_gao - UI_Windows.biaotiUiheight);
        }

        internal static void CreatUI(float kehuquWeith, float kehuquHeight)
        {

            Rect humanlistRect = new Rect(0, 0, kehuquWeith, kehuquHeight);
            UI.CreatUiBox(humanlistRect, UI_Windows.gongnengquTexture);
            GUILayout.BeginArea(humanlistRect);
            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandWidth(true)); //开始滚动视图区域
            if (NetGame.isServer || NetGame.isClient || NetGame.isLocal)
            {
                int i = humanID;
                string targetToken;
                if (UI.TryCreatHumanListTargetToken(ref i, false, out targetToken) && humanID != i)
                {
                    humanID = i;
                    ChuanSongZhi(yuan_humanToken, targetToken, yuan_humanID, humanID);
                    humanID = -1;

                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
        public static void ChuanSongZhi(int yuanhuman, int inthuman)//传送至 human编号
        {
            ChuanSongZhi(UI.GetHumanTargetTokenByListIndex(yuanhuman, true), UI.GetHumanTargetTokenByListIndex(inthuman, false), yuanhuman, inthuman);
        }

        private static void ChuanSongZhi(string sourceToken, string targetToken, int sourceIndex, int targetIndex)
        {
            Human sourceHuman = UI.GetHumanByTargetTokenOrListIndex(sourceToken, sourceIndex, true);
            Human targetHuman = UI.GetHumanByTargetTokenOrListIndex(targetToken, targetIndex, false);
            if (sourceHuman == null || targetHuman == null)
            {
                return;
            }
            if (WorldMapActions.UseChatCommands)
            {
                if (!WorldMapActions.TryExecute(WorldMapAction.Teleport, sourceHuman, targetHuman, out string result))
                {
                    Chat.TiShi(NetGame.instance.local, result);
                    return;
                }
            }
            else if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.chuansongxitong_KaiGuan)
                {
                    UI_GongNeng.chuansongxitong_KaiGuan = true;
                    UI_GongNeng.ChuanSongXiTong();
                }
                YxMod.ChuanSong(sourceHuman, targetHuman);
            }
            else if (NetGame.isClient && (YxMod.YxModServer || ModNetwork.HumanHostControls))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("csz"), $"{Chat.GetHumanTargetToken(sourceHuman)}|{Chat.GetHumanTargetToken(targetHuman)}");//传送至
            }
            if (MiniMap.TryCompletePlayerSubMenu(UiState.ChuanSong)) return;
            UI_Main.ShowChuanSongUI = false;
            UI_CaiDan.JiXu();
        }

    }
}
