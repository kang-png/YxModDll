using System;
using Multiplayer;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public partial class Chat
    {
        // 普通聊天兼容命令，序号与 F10 / 玩家列表一致，按执行时的列表解析。
        internal static bool TryHandlePlayerInteractionCommand(string message, NetHost requestHost, Human actor)
        {
            string[] parts = (message ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;
            bool head = string.Equals(parts[0], "ntp", StringComparison.OrdinalIgnoreCase);
            if (!head && !string.Equals(parts[0], "tp", StringComparison.OrdinalIgnoreCase)) return false;

            if (parts.Length != 3 || !int.TryParse(parts[1], out int sourceIndex) || !int.TryParse(parts[2], out int targetIndex)
                || sourceIndex <= 0 || targetIndex <= 0 || sourceIndex == targetIndex)
            {
                TiShi(requestHost, "格式：" + (head ? "ntp" : "tp") + " 来源序号 目标序号，请选择不同玩家。");
                return true;
            }
            if (!UI_GongNeng.liaotiankuangquanxian_KaiGuan)
            {
                TiShi(requestHost, "聊天框权限系统已关闭");
                return true;
            }
            if (actor == null || !actor.GetExt().liaotiankuangquanxian)
            {
                TiShi(requestHost, "你没有聊天框权限");
                return true;
            }
            if (head ? !UI_GongNeng.guajianxitong_KaiGuan : !UI_GongNeng.chuansongxitong_KaiGuan)
            {
                TiShi(requestHost, head ? "挂件系统已关闭" : "传送系统已关闭");
                return true;
            }

            Human source = UI.GetHumanByListIndex(sourceIndex, true);
            Human target = UI.GetHumanByListIndex(targetIndex, true);
            if (source == null || target == null)
            {
                TiShi(requestHost, "玩家序号不存在，请查看当前玩家列表。");
                return true;
            }

            bool isHost = NetGame.instance != null && requestHost == NetGame.instance.local;
            bool ownSource = source.player != null && source.player.host == requestHost;
            if (!isHost && !ownSource)
            {
                bool isDev = actor.player != null && IsDeveloper(actor.player.skinUserId);
                if (!isDev && (!UI_GongNeng.kejiquanxian_KaiGuan || !actor.GetExt().kejiquanxian))
                {
                    TiShi(requestHost, "控制其他玩家需要客机权限");
                    return true;
                }
                if (!CanControlTarget(requestHost, actor, source, isDev)) return true;
            }

            if (head) YxMod.SetGuaJian(target, source);
            else YxMod.ChuanSong(source, target);
            return true;
        }
    }
}
