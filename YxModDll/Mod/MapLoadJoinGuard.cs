using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    public static class MapLoadJoinGuard
    {
        private const float BlockSeconds = 30f;

        private static float blockUntilRealtime;
        private static bool joinBlockActive;

        public static int RemainingSeconds
        {
            get
            {
                float remain = blockUntilRealtime - Time.realtimeSinceStartup;
                return remain > 0f ? Mathf.CeilToInt(remain) : 0;
            }
        }

        public static void StartBlockBeforeLevelLoad()
        {
            if (App.state != AppSate.ServerLoadLevel)
            {
                return;
            }

            if (!CanUseGuard())
            {
                joinBlockActive = false;
                return;
            }

            blockUntilRealtime = Time.realtimeSinceStartup + BlockSeconds;
            joinBlockActive = true;
            SetJoinable(false);
            Chat.TiShi("开始换图，30秒内禁止玩家进入", TiShiMsgId.XiTongTiShi);
        }

        public static void CancelActiveBlock()
        {
            blockUntilRealtime = 0f;
            if (!joinBlockActive)
            {
                return;
            }

            joinBlockActive = false;
            RestoreJoinable();
        }

        public static void Update()
        {
            if (!joinBlockActive)
            {
                return;
            }

            if (ShouldBlockJoin())
            {
                SetJoinable(false);
                return;
            }

            joinBlockActive = false;
            RestoreJoinable();
        }

        public static bool ShouldBlockJoin(NetHost client = null)
        {
            if (!CanUseGuard())
            {
                return false;
            }

            return Time.realtimeSinceStartup < blockUntilRealtime;
        }

        public static void RejectClient(NetHost client)
        {
            if (client == null || NetGame.instance == null)
            {
                return;
            }

            string playerName = string.IsNullOrEmpty(client.name) ? "玩家" : client.name;
            Chat.TiShi($"换图保护中，已拒绝 {playerName} 进入，剩余 {RemainingSeconds} 秒", TiShiMsgId.XiTongTiShi);
            SendTemporaryKick(client);
            if (client.connection != null)
            {
                NetGame.instance.OnDisconnect(client.connection, suppressMessage: false);
            }
        }

        private static bool CanUseGuard()
        {
            return UI_SheZhi.blockJoinAfterMapLoad
                && NetGame.isServer
                && NetGame.instance != null
                && NetGame.instance.transport != null;
        }

        private static void RestoreJoinable()
        {
            if (!NetGame.isServer || NetGame.instance == null || NetGame.instance.transport == null)
            {
                return;
            }

            bool joinable = !UI_SheZhi.jinzhijiaru && Options.lobbyJoinInProgress != 0;
            SetJoinable(joinable);
        }

        private static void SetJoinable(bool joinable)
        {
            try
            {
                if (NetGame.instance != null && NetGame.instance.transport != null)
                {
                    NetGame.instance.transport.SetJoinable(joinable, haveStarted: true);
                }
            }
            catch
            {
            }
        }

        private static void SendTemporaryKick(NetHost client)
        {
            NetStream stream = NetGame.BeginMessage(NetMsgId.Kick);
            try
            {
                NetGame.instance.SendReliable(client, stream);
            }
            finally
            {
                if (stream != null)
                {
                    stream = stream.Release();
                }
            }
        }
    }
}
