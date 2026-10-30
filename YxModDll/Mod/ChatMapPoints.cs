using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public partial class Chat
    {
        internal static bool IsMapPointCommand(string message)
        {
            string[] parts = (message ?? "").Trim().TrimStart('/').Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;
            switch (parts[0].ToLowerInvariant())
            {
                case "pos": case "tppos": case "warp": case "warps": case "setwarp": case "delwarp": case "pointgoto": return true;
                default: return false;
            }
        }

        internal static bool RequestMapPointCommand(string command, out string result)
        {
            Human local = Human.Localplayer;
            if (local == null && NetGame.instance != null && NetGame.instance.local != null)
                local = NetGame.instance.local.players.FirstOrDefault(p => p.human != null)?.human;
            if (local == null) { result = "当前没有可操作的玩家。"; return false; }
            if (SessionMapPoints.IsAuthority)
                return ExecuteMapPointCommand(command, NetGame.instance.local, local, out result);
            if (command.Trim().TrimStart('/').Equals("pos", StringComparison.OrdinalIgnoreCase))
            { result = "坐标 X Y Z：" + SessionMapPoints.Coordinates(local.transform.position); return true; }
            if (!NetGame.isClient || !SessionMapPoints.ServerSupported)
            { result = "此功能需要房主使用支持公共点的 YxMod。"; return false; }
            SendYxModMsgClient(YxModMsgStr("mappointcmd"), command);
            result = "已发送请求，由房主处理。";
            return true;
        }

        internal static bool TryHandleMapPointCommand(string message, NetHost requester, Human actor)
        {
            if (!IsMapPointCommand(message)) return false;
            ExecuteMapPointCommand(message, requester, actor, out string result);
            TiShi(requester, result, TiShiMsgId.Null);
            return true;
        }

        internal static bool CanUsePointTeleport(NetHost requester, Human actor, out string reason)
        {
            if (!UI_GongNeng.chuansongxitong_KaiGuan) { reason = "传送系统已关闭。"; return false; }
            bool host = NetGame.instance != null && requester == NetGame.instance.local;
            if (!host && (!UI_GongNeng.liaotiankuangquanxian_KaiGuan || actor == null || !actor.GetExt().liaotiankuangquanxian))
            { reason = "使用传送需要聊天框权限。"; return false; }
            reason = ""; return true;
        }

        private static bool ExecuteMapPointCommand(string message, NetHost requester, Human actor, out string result)
        {
            result = "命令格式无效。";
            if (!SessionMapPoints.IsAuthority || actor == null || requester == null) return false;
            SessionMapPoints.Tick();
            if (Game.currentLevel == null) { result = "关卡尚未加载完成。"; return false; }
            string[] parts = (message ?? "").Trim().TrimStart('/').Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;
            string verb = parts[0].ToLowerInvariant();
            bool host = requester == NetGame.instance.local;
            if (verb == "pos")
            {
                if (parts.Length != 1) { result = "格式：pos"; return false; }
                result = "坐标 X Y Z：" + SessionMapPoints.Coordinates(actor.transform.position); return true;
            }
            if (verb == "warps")
            {
                if (parts.Length != 1) { result = "格式：warps"; return false; }
                string[] names = SessionMapPoints.Points.Where(p => p.kind == MapPointKind.Warp).Select(p => p.name).ToArray();
                result = names.Length == 0 ? "本局还没有公共 warp 点。" : "公共 warp：" + string.Join("、", names); return true;
            }
            if (verb == "setwarp" || verb == "delwarp")
            {
                if (!host) { result = "只有房主可以创建或删除公共 warp。"; return false; }
                string name = string.Join(" ", parts.Skip(1));
                if (verb == "setwarp")
                {
                    Vector3 position = actor.transform.position;
                    return SessionMapPoints.Add(MapPointKind.Warp, name, ref position, actor.controls.cameraYawAngle, out result);
                }
                if (parts.Length < 2) { result = "格式：delwarp 名称"; return false; }
                MapPoint point = SessionMapPoints.FindWarp(name);
                if (point == null) { result = "找不到这个 warp。"; return false; }
                return SessionMapPoints.Delete(point, out result);
            }
            if (!CanUsePointTeleport(requester, actor, out result)) return false;
            Human source = actor;
            Vector3 destination;
            float? yaw = null;
            if (verb == "tppos")
            {
                int start = 1;
                if (parts.Length == 5)
                {
                    if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                    { result = "玩家序号无效。"; return false; }
                    source = UI.GetHumanByListIndex(index, true);
                    if (source == null) { result = "玩家序号不存在。"; return false; }
                    start = 2;
                    if (!host && source.player.host != requester)
                    {
                        bool developer = IsDeveloper(actor.player.skinUserId);
                        if (!developer && (!UI_GongNeng.kejiquanxian_KaiGuan || !actor.GetExt().kejiquanxian))
                        { result = "控制其他玩家需要客机权限。"; return false; }
                        if (!CanControlTarget(requester, actor, source, developer)) { result = "无权控制目标玩家。"; return false; }
                    }
                }
                if (!SessionMapPoints.TryCoordinates(parts, start, source.transform.position, out destination))
                { result = "格式：tppos [玩家序号] X Y Z；支持小数、负数和 ~ 相对坐标。"; return false; }
            }
            else if (verb == "warp" || verb == "pointgoto")
            {
                MapPoint point = null;
                if (verb == "warp" && parts.Length > 1) point = SessionMapPoints.FindWarp(string.Join(" ", parts.Skip(1)));
                if (verb == "pointgoto" && parts.Length == 2 && int.TryParse(parts[1], out int id))
                    point = id < 0 ? SessionMapPoints.GetOriginals().Find(p => p.id == id) : SessionMapPoints.Points.Find(p => p.id == id);
                if (point == null) { result = verb == "warp" ? "格式：warp 名称；使用 warps 查看本局公共点。" : "这个点已不存在，请刷新地图。"; return false; }
                destination = point.position; yaw = point.yaw;
            }
            else { result = "未知公共点命令。"; return false; }

            // 使用现有传送实现；先解除会把人物持续拉回原位的跟随、背人和挂头状态。
            ShadowFollowManager.StopFollow(source);
            YxMod.QuXiaoGuaJian(source);
            if (source.GetExt().bei_human != null) c_BeiRen.QuXiaoBeiRen(source);
            source.ReleaseGrab();
            source.StartCoroutine(TeleportToMapPoint(source, destination));
            if (yaw.HasValue) source.controls.cameraYawAngle = yaw.Value;
            result = "已传送到 " + SessionMapPoints.Coordinates(destination);
            return true;
        }

        private static IEnumerator TeleportToMapPoint(Human source, Vector3 destination)
        {
            SessionMapPoints.BeginTeleport(source);
            try
            {
                yield return source.StartCoroutine(YxMod.SmoothMove(source, destination, 0.3f));
                yield return new WaitForFixedUpdate();
            }
            finally { SessionMapPoints.EndTeleport(source); }
        }
    }
}
