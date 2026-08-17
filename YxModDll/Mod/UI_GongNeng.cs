using Multiplayer;
using Steamworks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    internal class UI_GongNeng
    {
        public static bool wujiasi_KaiGuan;
        public static bool dingdian_KaiGuan ;
        public static bool ifg_KaiGuan;
        public static bool up_KaiGuan;
        public static bool wupengzhuang_KaiGuan;
        public static bool kejiquanxian_KaiGuan;
        public static bool liaotiankuangquanxian_KaiGuan;
        public static bool feitianxitong_KaiGuan;
        public static bool shanxianxitong_KaiGuan;
        public static bool guajianxitong_KaiGuan;
        public static bool chuansongxitong_KaiGuan;
        public static bool yulexitong_KaiGuan;
        public static bool jifeixitong_KaiGuan;
        public static bool qianshouxitong_KaiGuan;
        public static bool qinqinxitong_KaiGuan;
        public static bool chaojitiao_KaiGuan;
        public static bool wutiguajian_KaiGuan;
        public static bool Y_KaiGuan;
        public static bool y7jiasu_KaiGuan;
        public static bool cundangdian_KaiGuan;
        public static bool guoguantishi_KaiGuan;
        public static bool aiBot_KaiGuan;

        public static void CreatUI()//创建菜单功能区
        {
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("爬墙代码", ref CheatCodes.climbCheat, false, CheatClimb);
            UI.CreatAnNiu_AnXia("漂浮代码", ref CheatCodes.throwCheat, false, CheatThrow);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("无假死", ref wujiasi_KaiGuan, false, WuJiaSi);
            UI.CreatAnNiu_AnXia("无碰撞系统", ref wupengzhuang_KaiGuan, false, WuPengZhuang);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("定点系统", ref dingdian_KaiGuan, false, DingDian);
            UI.CreatAnNiu_AnXia("击飞系统", ref jifeixitong_KaiGuan, false, JiFeiXiTong);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("UP", ref up_KaiGuan, false, Up);
            UI.CreatAnNiu_AnXia("IFG", ref ifg_KaiGuan, false, Ifg);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("客机权限", ref kejiquanxian_KaiGuan, false, KeJiQuanXian, UI.Tip.GuestPermission);
            UI.CreatAnNiu_AnXia("聊天框权限", ref liaotiankuangquanxian_KaiGuan, false, LiaoTianKuangQuanXian, UI.Tip.ChatPermission);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("飞天系统", ref feitianxitong_KaiGuan, false, FeiTianXiTong);
            UI.CreatAnNiu_AnXia("闪现系统", ref shanxianxitong_KaiGuan, false, ShanXianXiTong);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("玩家挂件", ref guajianxitong_KaiGuan, false, GuaJianXiTong);
            UI.CreatAnNiu_AnXia("物体挂件", ref wutiguajian_KaiGuan, false, WuTiGuaJianXiTong);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("娱乐系统", ref yulexitong_KaiGuan, false, YuLeXiTong);
            UI.CreatAnNiu_AnXia("挂机提醒", ref UI_SheZhi.guajitixing, false, UI_SheZhi.SetGuaJiTiXing);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("牵手系统", ref qianshouxitong_KaiGuan, false, QianShouXiTong);
            UI.CreatAnNiu_AnXia("亲亲系统", ref qinqinxitong_KaiGuan, false, QinQinXiTong);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("传送系统", ref chuansongxitong_KaiGuan, false, ChuanSongXiTong);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("Y系统", ref Y_KaiGuan, false, YXiTong);
            UI.CreatAnNiu_AnXia("Y7加速", ref y7jiasu_KaiGuan, false, Y7JiaSu);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            UI.CreatAnNiu_AnXia("存档点", ref cundangdian_KaiGuan, false, CunDangDian);
            UI.CreatAnNiu_AnXia("过关提示", ref guoguantishi_KaiGuan, false, GuoGuanTiShi);
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
        }

        public static void ChuShiHua()
        {
            CheatCodes.climbCheat = PlayerPrefs.GetInt("cheatClimb", 1) > 0;
            CheatCodes.throwCheat = PlayerPrefs.GetInt("cheatThrow", 0) > 0;
            wujiasi_KaiGuan = PlayerPrefs.GetInt("wujiasi_KaiGuan", 1) > 0;
            wupengzhuang_KaiGuan = PlayerPrefs.GetInt("wupengzhuang_KaiGuan", 0) > 0;
            dingdian_KaiGuan = PlayerPrefs.GetInt("dingdian_KaiGuan", 1) > 0;
            jifeixitong_KaiGuan = PlayerPrefs.GetInt("jifeixitong_KaiGuan", 1) > 0;
            up_KaiGuan = PlayerPrefs.GetInt("up_KaiGuan", 1) > 0;
            ifg_KaiGuan = PlayerPrefs.GetInt("ifg_KaiGuan", 1) > 0;
            kejiquanxian_KaiGuan = PlayerPrefs.GetInt("kejiquanxian_KaiGuan", 1) > 0;
            liaotiankuangquanxian_KaiGuan = PlayerPrefs.GetInt("liaotiankuangquanxian_KaiGuan", 0) > 0;
            feitianxitong_KaiGuan = PlayerPrefs.GetInt("feitianxitong_KaiGuan", 1) > 0;
            shanxianxitong_KaiGuan = PlayerPrefs.GetInt("shanxianxitong_KaiGuan", 1) > 0;
            chuansongxitong_KaiGuan = PlayerPrefs.GetInt("chuansongxitong_KaiGuan", 1) > 0;
            guajianxitong_KaiGuan = PlayerPrefs.GetInt("guajianxitong_KaiGuan", 1) > 0;
            wutiguajian_KaiGuan = PlayerPrefs.GetInt("wutiguajian_KaiGuan", 1) > 0;
            yulexitong_KaiGuan = PlayerPrefs.GetInt("yulexitong_KaiGuan", 1) > 0;
            qianshouxitong_KaiGuan = PlayerPrefs.GetInt("qianshouxitong_KaiGuan", 1) > 0;
            qinqinxitong_KaiGuan = PlayerPrefs.GetInt("qinqinxitong_KaiGuan", 1) > 0;
            chaojitiao_KaiGuan = PlayerPrefs.GetInt("chaojitiao_KaiGuan", 1) > 0;
            Y_KaiGuan = PlayerPrefs.GetInt("Y_KaiGuan", 1) > 0;
            y7jiasu_KaiGuan = PlayerPrefs.GetInt("y7jiasu_KaiGuan", 1) > 0;
            cundangdian_KaiGuan = PlayerPrefs.GetInt("cundangdian_KaiGuan", 1) > 0;
            guoguantishi_KaiGuan = PlayerPrefs.GetInt("guoguantishi_KaiGuan", 1) > 0;
            aiBot_KaiGuan = PlayerPrefs.GetInt("aiBot_KaiGuan", 0) > 0;
        }

        public static bool TryRequestDeveloperFeatureSwitch(string key, bool enabled)
        {
            return TryRequestDeveloperSwitch(key, enabled);
        }

        public static bool TryApplyDeveloperSwitchMessage(string msg, string operatorName)
        {
            if (!TryParseDeveloperSwitchMessage(msg, out string key, out bool enabled))
            {
                return false;
            }

            return TryApplyDeveloperSwitch(key, enabled, operatorName);
        }

        public static bool TryApplyDeveloperSwitch(string key, bool enabled, string operatorName = null, bool announce = true)
        {
            if (!TryApplySwitchState(key, enabled, out string label))
            {
                return false;
            }

            if (announce)
            {
                Chat.TiShi(BuildDeveloperSwitchMessage(label, enabled, operatorName), TiShiMsgId.XiTongTiShi);
            }
            return true;
        }

        internal static void ApplySwitchFromCurrentState(string key, bool enabled)
        {
            if (TryRequestDeveloperSwitch(key, enabled))
            {
                return;
            }

            if (!TryApplySwitchState(key, enabled, out string label))
            {
                return;
            }

            string msg = BuildSwitchMessage(label, enabled);
            if (NetGame.isServer)
            {
                Chat.TiShi(msg, TiShiMsgId.XiTongTiShi);
            }
            else if (NetGame.isClient)
            {
                Chat.TiShi(NetGame.instance.local, $"{msg}，仅房主有效");
            }
        }

        private static bool TryRequestDeveloperSwitch(string key, bool enabled)
        {
            if (!(NetGame.isClient && !NetGame.isServer && !NetGame.isLocal && YxMod.YxModServer && UI_SheZhi.HasDeveloperUiPrivileges()))
            {
                return false;
            }

            if (!TryGetSwitchLabel(key, out string label))
            {
                return false;
            }

            Chat.SendYxModMsgClient(Chat.YxModMsgStr("devgongneng"), $"{key}|{(enabled ? "1" : "0")}");
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, $"已请求主机{(enabled ? "打开" : "关闭")}{label}");
            }
            return true;
        }

        private static bool TryParseDeveloperSwitchMessage(string msg, out string key, out bool enabled)
        {
            key = string.Empty;
            enabled = false;

            if (string.IsNullOrEmpty(msg))
            {
                return false;
            }

            string[] parts = msg.Split('|');
            if (parts.Length != 2)
            {
                return false;
            }

            key = parts[0];
            if (parts[1] == "1")
            {
                enabled = true;
                return true;
            }
            if (parts[1] == "0")
            {
                enabled = false;
                return true;
            }

            return bool.TryParse(parts[1], out enabled);
        }

        private static bool TryGetSwitchLabel(string key, out string label)
        {
            switch (key)
            {
                case "cheatClimb":
                    label = "爬墙代码";
                    return true;
                case "cheatThrow":
                    label = "漂浮代码";
                    return true;
                case "wujiasi_KaiGuan":
                    label = "无假死系统";
                    return true;
                case "dingdian_KaiGuan":
                    label = "定点系统";
                    return true;
                case "jifeixitong_KaiGuan":
                    label = "Y键击飞系统";
                    return true;
                case "Y_KaiGuan":
                    label = "Y键自定义系统";
                    return true;
                case "y7jiasu_KaiGuan":
                    label = "Y7加速";
                    return true;
                case "cundangdian_KaiGuan":
                    label = "存档点";
                    return true;
                case "guoguantishi_KaiGuan":
                    label = "过关提示";
                    return true;
                case "aiBot_KaiGuan":
                    label = "聊天机器人";
                    return true;
                case "up_KaiGuan":
                    label = "up系统";
                    return true;
                case "ifg_KaiGuan":
                    label = "ifg系统";
                    return true;
                case "wupengzhuang_KaiGuan":
                    label = "无碰撞系统";
                    return true;
                case "kejiquanxian_KaiGuan":
                    label = "客机权限";
                    return true;
                case "liaotiankuangquanxian_KaiGuan":
                    label = "聊天框权限";
                    return true;
                case "feitianxitong_KaiGuan":
                    label = "飞天系统";
                    return true;
                case "shanxianxitong_KaiGuan":
                    label = "闪现系统";
                    return true;
                case "chuansongxitong_KaiGuan":
                    label = "传送系统";
                    return true;
                case "guajianxitong_KaiGuan":
                    label = "挂件系统";
                    return true;
                case "wutiguajian_KaiGuan":
                    label = "物体挂件系统";
                    return true;
                case "yulexitong_KaiGuan":
                    label = "娱乐系统";
                    return true;
                case "quanjiDasai_KaiGuan":
                    label = "拳击大赛";
                    return true;
                case "tituiDasai_KaiGuan":
                    label = "踢腿大赛";
                    return true;
                case "qianshouxitong_KaiGuan":
                    label = "牵手系统";
                    return true;
                case "qinqinxitong_KaiGuan":
                    label = "亲亲系统";
                    return true;
                case "chaojitiao_KaiGuan":
                    label = "超级跳";
                    return true;
                case "guajitixing":
                    label = "挂机提醒";
                    return true;
                default:
                    label = null;
                    return false;
            }
        }

        private static bool TryApplySwitchState(string key, bool enabled, out string label)
        {
            if (!TryGetSwitchLabel(key, out label))
            {
                return false;
            }

            switch (key)
            {
                case "cheatClimb":
                    CheatCodes.climbCheat = enabled;
                    PlayerPrefs.SetInt("cheatClimb", enabled ? 1 : 0);
                    break;
                case "cheatThrow":
                    CheatCodes.throwCheat = enabled;
                    PlayerPrefs.SetInt("cheatThrow", enabled ? 1 : 0);
                    break;
                case "wujiasi_KaiGuan":
                    wujiasi_KaiGuan = enabled;
                    PlayerPrefs.SetInt("wujiasi_KaiGuan", enabled ? 1 : 0);
                    break;
                case "dingdian_KaiGuan":
                    dingdian_KaiGuan = enabled;
                    PlayerPrefs.SetInt("dingdian_KaiGuan", enabled ? 1 : 0);
                    break;
                case "jifeixitong_KaiGuan":
                    jifeixitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("jifeixitong_KaiGuan", enabled ? 1 : 0);
                    break;
                case "Y_KaiGuan":
                    Y_KaiGuan = enabled;
                    PlayerPrefs.SetInt("Y_KaiGuan", enabled ? 1 : 0);
                    break;
                case "y7jiasu_KaiGuan":
                    y7jiasu_KaiGuan = enabled;
                    PlayerPrefs.SetInt("y7jiasu_KaiGuan", enabled ? 1 : 0);
                    break;
                case "cundangdian_KaiGuan":
                    cundangdian_KaiGuan = enabled;
                    PlayerPrefs.SetInt("cundangdian_KaiGuan", enabled ? 1 : 0);
                    break;
                case "guoguantishi_KaiGuan":
                    guoguantishi_KaiGuan = enabled;
                    PlayerPrefs.SetInt("guoguantishi_KaiGuan", enabled ? 1 : 0);
                    break;
                case "aiBot_KaiGuan":
                    aiBot_KaiGuan = enabled;
                    PlayerPrefs.SetInt("aiBot_KaiGuan", enabled ? 1 : 0);
                    if (enabled)
                    {
                        YxMod.EnsureAiBot();
                    }
                    break;
                case "up_KaiGuan":
                    up_KaiGuan = enabled;
                    PlayerPrefs.SetInt("up_KaiGuan", enabled ? 1 : 0);
                    break;
                case "ifg_KaiGuan":
                    ifg_KaiGuan = enabled;
                    PlayerPrefs.SetInt("ifg_KaiGuan", enabled ? 1 : 0);
                    break;
                case "wupengzhuang_KaiGuan":
                    wupengzhuang_KaiGuan = enabled;
                    PlayerPrefs.SetInt("wupengzhuang_KaiGuan", enabled ? 1 : 0);
                    break;
                case "kejiquanxian_KaiGuan":
                    kejiquanxian_KaiGuan = enabled;
                    PlayerPrefs.SetInt("kejiquanxian_KaiGuan", enabled ? 1 : 0);
                    break;
                case "liaotiankuangquanxian_KaiGuan":
                    liaotiankuangquanxian_KaiGuan = enabled;
                    PlayerPrefs.SetInt("liaotiankuangquanxian_KaiGuan", enabled ? 1 : 0);
                    break;
                case "feitianxitong_KaiGuan":
                    feitianxitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("feitianxitong_KaiGuan", enabled ? 1 : 0);
                    break;
                case "shanxianxitong_KaiGuan":
                    shanxianxitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("shanxianxitong_KaiGuan", enabled ? 1 : 0);
                    break;
                case "chuansongxitong_KaiGuan":
                    chuansongxitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("chuansongxitong_KaiGuan", enabled ? 1 : 0);
                    break;
                case "guajianxitong_KaiGuan":
                    guajianxitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("guajianxitong_KaiGuan", enabled ? 1 : 0);
                    break;
                case "wutiguajian_KaiGuan":
                    wutiguajian_KaiGuan = enabled;
                    PlayerPrefs.SetInt("wutiguajian_KaiGuan", enabled ? 1 : 0);
                    break;
                case "yulexitong_KaiGuan":
                    yulexitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("yulexitong_KaiGuan", enabled ? 1 : 0);
                    if (NetGame.isServer)
                    {
                        foreach (Human human in Human.all)
                        {
                            if (human != null && human.GetExt().dishu)
                            {
                                YxMod.DiShu(human, false);
                            }
                        }
                    }
                    break;
                case "quanjiDasai_KaiGuan":
                    UI_SheZhi.quanjiDasai_KaiGuan = enabled;
                    PlayerPrefs.SetInt("quanjiDasai_KaiGuan", enabled ? 1 : 0);
                    if (enabled)
                    {
                        UI_SheZhi.tituiDasai_KaiGuan = false;
                        PlayerPrefs.SetInt("tituiDasai_KaiGuan", 0);
                    }
                    BoxingGame.SyncEnabledFromSettings();
                    break;
                case "tituiDasai_KaiGuan":
                    UI_SheZhi.tituiDasai_KaiGuan = enabled;
                    PlayerPrefs.SetInt("tituiDasai_KaiGuan", enabled ? 1 : 0);
                    if (enabled)
                    {
                        UI_SheZhi.quanjiDasai_KaiGuan = false;
                        PlayerPrefs.SetInt("quanjiDasai_KaiGuan", 0);
                    }
                    BoxingGame.SyncEnabledFromSettings();
                    break;
                case "qianshouxitong_KaiGuan":
                    qianshouxitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("qianshouxitong_KaiGuan", enabled ? 1 : 0);
                    break;
                case "qinqinxitong_KaiGuan":
                    qinqinxitong_KaiGuan = enabled;
                    PlayerPrefs.SetInt("qinqinxitong_KaiGuan", enabled ? 1 : 0);
                    break;
                case "chaojitiao_KaiGuan":
                    chaojitiao_KaiGuan = enabled;
                    PlayerPrefs.SetInt("chaojitiao_KaiGuan", enabled ? 1 : 0);
                    break;
                case "guajitixing":
                    UI_SheZhi.guajitixing = enabled;
                    PlayerPrefs.SetInt("guajitixing", enabled ? 1 : 0);
                    break;
            }

            return true;
        }

        private static string BuildSwitchMessage(string label, bool enabled)
        {
            if (label == "拳击大赛" && enabled)
            {
                return "拳击大赛已打开，输入“拳击”加入比赛";
            }
            if (label == "踢腿大赛" && enabled)
            {
                return "踢腿大赛已打开，输入“踢腿”加入比赛";
            }

            return $"{label}已{(enabled ? "打开" : "关闭")}";
        }

        private static string BuildDeveloperSwitchMessage(string label, bool enabled, string operatorName)
        {
            if (string.IsNullOrEmpty(operatorName))
            {
                return BuildSwitchMessage(label, enabled);
            }

            return $"开发者 {operatorName} 已将{label}{(enabled ? "打开" : "关闭")}";
        }


        private static void CheatClimb()
        {
            ApplySwitchFromCurrentState("cheatClimb", CheatCodes.climbCheat);
        }
        private static void CheatThrow()
        {
            ApplySwitchFromCurrentState("cheatThrow", CheatCodes.throwCheat);
        }
        public static void WuJiaSi()
        {
            ApplySwitchFromCurrentState("wujiasi_KaiGuan", wujiasi_KaiGuan);
        }
        public static void DingDian()
        {
            ApplySwitchFromCurrentState("dingdian_KaiGuan", dingdian_KaiGuan);
        }
        private static void JiFeiXiTong()
        {
            ApplySwitchFromCurrentState("jifeixitong_KaiGuan", jifeixitong_KaiGuan);
        }
        public static void YXiTong()
        {
            ApplySwitchFromCurrentState("Y_KaiGuan", Y_KaiGuan);
        }

        private static void Y7JiaSu()
        {
            ApplySwitchFromCurrentState("y7jiasu_KaiGuan", y7jiasu_KaiGuan);
        }

        public static void CunDangDian()
        {
            ApplySwitchFromCurrentState("cundangdian_KaiGuan", cundangdian_KaiGuan);
        }

        public static void GuoGuanTiShi()
        {
            ApplySwitchFromCurrentState("guoguantishi_KaiGuan", guoguantishi_KaiGuan);
        }

        public static void AiBot()
        {
            ApplySwitchFromCurrentState("aiBot_KaiGuan", aiBot_KaiGuan);
        }
        private static void Up()
        {
            ApplySwitchFromCurrentState("up_KaiGuan", up_KaiGuan);
        }
        private static void Ifg()
        {
            ApplySwitchFromCurrentState("ifg_KaiGuan", ifg_KaiGuan);
        }
        public static void WuPengZhuang()
        {
            ApplySwitchFromCurrentState("wupengzhuang_KaiGuan", wupengzhuang_KaiGuan);
        }
        private static void KeJiQuanXian()
        {
            ApplySwitchFromCurrentState("kejiquanxian_KaiGuan", kejiquanxian_KaiGuan);
        }
        private static void LiaoTianKuangQuanXian()
        {
            ApplySwitchFromCurrentState("liaotiankuangquanxian_KaiGuan", liaotiankuangquanxian_KaiGuan);
        }
        public static void FeiTianXiTong()
        {
            ApplySwitchFromCurrentState("feitianxitong_KaiGuan", feitianxitong_KaiGuan);
        }
        public static void ShanXianXiTong()
        {
            ApplySwitchFromCurrentState("shanxianxitong_KaiGuan", shanxianxitong_KaiGuan);
        }
        public static void ChuanSongXiTong()
        {
            ApplySwitchFromCurrentState("chuansongxitong_KaiGuan", chuansongxitong_KaiGuan);
        }
        public static void GuaJianXiTong()
        {
            ApplySwitchFromCurrentState("guajianxitong_KaiGuan", guajianxitong_KaiGuan);
        }
        public static void WuTiGuaJianXiTong()
        {
            ApplySwitchFromCurrentState("wutiguajian_KaiGuan", wutiguajian_KaiGuan);
        }
        public static void YuLeXiTong()
        {
            ApplySwitchFromCurrentState("yulexitong_KaiGuan", yulexitong_KaiGuan);
        }
        public static void QianShouXiTong()
        {
            ApplySwitchFromCurrentState("qianshouxitong_KaiGuan", qianshouxitong_KaiGuan);
        }

        public static void QinQinXiTong()
        {
            ApplySwitchFromCurrentState("qinqinxitong_KaiGuan", qinqinxitong_KaiGuan);
        }
        public static void ChaoJiTiao()
        {
            ApplySwitchFromCurrentState("chaojitiao_KaiGuan", chaojitiao_KaiGuan);
        }
    }
}
