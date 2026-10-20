using Multiplayer;
using System;
using System.Collections.Generic;
using UnityEngine;
using YxModDll.Mod;


namespace YxModDll.Mod
{
    internal class HotKey : MonoBehaviour
    {
        private static bool initialized;
        private static readonly Dictionary<KuaiJieJian_Type, int> pendingNumber1 = new Dictionary<KuaiJieJian_Type, int>();

        public static List<KuaiJieJian_Type> CaiDan;
        public static List<KuaiJieJian_Type> WanJiaKongZhi;
        public static List<KuaiJieJian_Type> GongNengKaiGuan;
        public static List<KuaiJieJian_Type> WuTiKongZhi;
        public static List<KuaiJieJian_Type> HuanTu;
        public static List<KuaiJieJian_Type> SheZhi;
        public static List<KuaiJieJian_Type> ChuanSongChuangKou;
        public static List<KuaiJieJian_Type> XuanFuChuangKou;
        public static List<KuaiJieJian_Type> QianShouChuangKou;
        public static List<KuaiJieJian_Type> QinQinChuangKou;

        public static List<KuaiJieJian_Type> CunDian;
        public static List<KuaiJieJian_Type> UP;
        public static List<KuaiJieJian_Type> IFG;
        public static List<KuaiJieJian_Type> ZaiRuZiJi;
        public static List<KuaiJieJian_Type> JiHe;
        public static List<KuaiJieJian_Type> ChongZhiWuPin;
        public static List<KuaiJieJian_Type> ShangYiGuan;
        public static List<KuaiJieJian_Type> XiaYiGuan;
        public static List<KuaiJieJian_Type> ChuangJianFangJian;
        public static List<KuaiJieJian_Type> QuanYuanFeiTian;
        public static List<KuaiJieJian_Type> QuanYuanChaoRen;
        public static List<KuaiJieJian_Type> QuanYuanShanXian;
        public static List<KuaiJieJian_Type> QuanJiZiShi;
        public static List<KuaiJieJian_Type> WuPinGuaJian;
        public static List<KuaiJieJian_Type> AutoReach;
        public static List<KuaiJieJian_Type> QieHuanShiJiao;
        public static List<KuaiJieJian_Type> GuanZhanShangYiWanJia;
        public static List<KuaiJieJian_Type> GuanZhanXiaYiWanJia;
        public static List<KuaiJieJian_Type> DaDiTu;

        // 一个数字键
        public static List<KuaiJieJian_Type> KongZhiFenShen;
        public static List<KuaiJieJian_Type> QieHuanFenShen;
        public static List<KuaiJieJian_Type> ZhiDingFeiTian;
        public static List<KuaiJieJian_Type> ZhiDingChaoRen;
        public static List<KuaiJieJian_Type> ZhiDingShanXian;

        // 两个数字键
        public static List<KuaiJieJian_Type> ChuanSong;
        public static List<KuaiJieJian_Type> XuanFu;
        public static List<KuaiJieJian_Type> QianShou;
        public static List<KuaiJieJian_Type> QinQin;
        public static List<KuaiJieJian_Type> Bei;

        private void Start()
        {
            EnsureLoaded();
        }

        private static List<KuaiJieJian_Type> KJ(params object[] keys)
        {
            var list = new List<KuaiJieJian_Type>();
            foreach (var item in keys)
            {
                if (item is KeyCode k)
                {
                    list.Add(new KuaiJieJian_Type(k));
                }
                else if (item is ValueTuple<KeyCode, KeyCode> pair)
                {
                    list.Add(new KuaiJieJian_Type(pair.Item1, pair.Item2));
                }
            }
            return list;
            //使用示例：ZaiRuZiJi = INI.GetKuaiJieJianList("载入自己", KJ((KeyCode.LeftControl, KeyCode.F), (KeyCode.RightControl, KeyCode.F)));
        }
        public static void EnsureLoaded()
        {
            if (initialized)
            {
                return;
            }

            DuQuKuaiJieJian();
        }

        private static void DuQuKuaiJieJian()
        {
            pendingNumber1.Clear();
            initialized = true;
            CaiDan = INI.GetKuaiJieJianList("菜单", new KuaiJieJian_Type(KeyCode.Tab));
            WanJiaKongZhi = INI.GetKuaiJieJianList("玩家控制", new KuaiJieJian_Type(KeyCode.P));
            GongNengKaiGuan = INI.GetKuaiJieJianList("功能开关", new KuaiJieJian_Type(KeyCode.K));
            WuTiKongZhi = INI.GetKuaiJieJianList("物体控制", new KuaiJieJian_Type(KeyCode.I));
            HuanTu = INI.GetKuaiJieJianList("换图", new KuaiJieJian_Type(KeyCode.H));
            SheZhi = INI.GetKuaiJieJianList("设置", new KuaiJieJian_Type(KeyCode.O));
            ChuanSongChuangKou = INI.GetKuaiJieJianList("传送界面", new KuaiJieJian_Type(KeyCode.C));
            XuanFuChuangKou = INI.GetKuaiJieJianList("悬浮界面", new KuaiJieJian_Type(KeyCode.X));
            QianShouChuangKou = INI.GetKuaiJieJianList("牵手界面", new KuaiJieJian_Type(KeyCode.Z));
            QinQinChuangKou = INI.GetKuaiJieJianList("亲亲界面", new KuaiJieJian_Type(KeyCode.G));

            CunDian = INI.GetKuaiJieJianList("存点", new KuaiJieJian_Type(KeyCode.Q));
            UP = INI.GetKuaiJieJianList("UP", KJ(KeyCode.Mouse2, KeyCode.Mouse3));
            IFG = INI.GetKuaiJieJianList("IFG", KJ(KeyCode.B, KeyCode.Mouse4));
            ZaiRuZiJi = INI.GetKuaiJieJianList("载入自己", new KuaiJieJian_Type(KeyCode.LeftControl, KeyCode.F));
            JiHe = INI.GetKuaiJieJianList("召集玩家", new KuaiJieJian_Type(KeyCode.F2));
            ChongZhiWuPin = INI.GetKuaiJieJianList("重置物品", new KuaiJieJian_Type(KeyCode.F3));
            ShangYiGuan = INI.GetKuaiJieJianList("上一关", new KuaiJieJian_Type(KeyCode.PageUp));
            XiaYiGuan = INI.GetKuaiJieJianList("下一关", new KuaiJieJian_Type(KeyCode.PageDown));
            ChuangJianFangJian = INI.GetKuaiJieJianList("创建房间", new KuaiJieJian_Type(KeyCode.F7));
            QuanYuanFeiTian = INI.GetKuaiJieJianList("全员飞天", new KuaiJieJian_Type(KeyCode.F4));
            QuanYuanChaoRen = INI.GetKuaiJieJianList("全员超人", new KuaiJieJian_Type(KeyCode.F5));
            QuanYuanShanXian = INI.GetKuaiJieJianList("全员闪现", new KuaiJieJian_Type(KeyCode.F6));
            QuanJiZiShi = INI.GetKuaiJieJianList("拳击姿势", new KuaiJieJian_Type(KeyCode.R));
            WuPinGuaJian = INI.GetKuaiJieJianList("物品挂件", new KuaiJieJian_Type(KeyCode.M));
            AutoReach = INI.GetKuaiJieJianList("自动伸手", new KuaiJieJian_Type(KeyCode.L));
            QieHuanShiJiao = INI.GetKuaiJieJianList("切换视角", new KuaiJieJian_Type(KeyCode.None));
            GuanZhanShangYiWanJia = INI.GetKuaiJieJianList("观察上一玩家", new KuaiJieJian_Type(KeyCode.LeftBracket));
            GuanZhanXiaYiWanJia = INI.GetKuaiJieJianList("观察下一玩家", new KuaiJieJian_Type(KeyCode.RightBracket));
            DaDiTu = INI.GetKuaiJieJianList("大地图", new KuaiJieJian_Type(KeyCode.F10));

            KongZhiFenShen = INI.GetKuaiJieJianList("控制分身", new KuaiJieJian_Type(KeyCode.LeftAlt));
            QieHuanFenShen = INI.GetKuaiJieJianList("切换分身", new KuaiJieJian_Type(KeyCode.LeftControl));
            ZhiDingFeiTian = INI.GetKuaiJieJianList("指定飞", new KuaiJieJian_Type(KeyCode.F));
            ZhiDingChaoRen = INI.GetKuaiJieJianList("指定超人", new KuaiJieJian_Type(KeyCode.C));
            ZhiDingShanXian = INI.GetKuaiJieJianList("指定闪现", new KuaiJieJian_Type(KeyCode.B));

            ChuanSong = INI.GetKuaiJieJianList("传送至", new KuaiJieJian_Type(KeyCode.Mouse0));
            XuanFu = INI.GetKuaiJieJianList("悬浮于", new KuaiJieJian_Type(KeyCode.Mouse1));
            QianShou = INI.GetKuaiJieJianList("牵手", new KuaiJieJian_Type(KeyCode.Z));
            QinQin = INI.GetKuaiJieJianList("亲亲", new KuaiJieJian_Type(KeyCode.G));
            Bei = INI.GetKuaiJieJianList("背人", new KuaiJieJian_Type(KeyCode.N));
        }
        public static ShuZi_Type Is1(List<KuaiJieJian_Type> kuaijiejianList)
        {
            EnsureLoaded();
            if (kuaijiejianList == null)
            {
                return new ShuZi_Type();
            }

            foreach (var kuaijiejian in kuaijiejianList)
            {
                if (kuaijiejian != null && IsHotKeyHeld(kuaijiejian))
                {
                    return ShuZiZuHe1();
                }
            }
            return new ShuZi_Type();
        }

        public static ShuZi_Type Is2(List<KuaiJieJian_Type> kuaijiejianList)
        {
            EnsureLoaded();
            if (kuaijiejianList == null)
            {
                return new ShuZi_Type();
            }

            foreach (var kuaijiejian in kuaijiejianList)
            {
                if (kuaijiejian == null)
                {
                    continue;
                }

                if (kuaijiejian.keyCode1 == KeyCode.None)
                {
                    pendingNumber1.Remove(kuaijiejian);
                    continue;
                }

                if (!IsHotKeyHeld(kuaijiejian))
                {
                    // 组合键松开后，下一次按下主键应从第一个数字重新开始。
                    pendingNumber1.Remove(kuaijiejian);
                    continue;
                }

                ShuZi_Type combination = ShuZiZuHe2(kuaijiejian);
                if (combination.num1 > -1 && combination.num2 > -1)
                {
                    return combination;
                }
            }
            return new ShuZi_Type();
        }

        private static ShuZi_Type ShuZiZuHe1()
        {
            ShuZi_Type shuZi_Type = new ShuZi_Type();
            for (int i = 0; i < 10; i++)
            {
                if (IsNumberKeyDown(i) && IsHumanIndexValid(i))
                {
                    shuZi_Type.num1 = i;
                    return shuZi_Type;
                }
            }
            return shuZi_Type;
        }

        private static ShuZi_Type ShuZiZuHe2(KuaiJieJian_Type kuaijiejian)
        {
            ShuZi_Type shuZi_Type = new ShuZi_Type();
            if (!pendingNumber1.TryGetValue(kuaijiejian, out int firstNumber))
            {
                GetNumberKeyDowns(out int firstPressed, out int secondPressed);
                if (firstPressed < 0)
                {
                    return shuZi_Type;
                }

                if (secondPressed >= 0)
                {
                    shuZi_Type.num1 = firstPressed;
                    shuZi_Type.num2 = secondPressed;
                    return shuZi_Type;
                }

                pendingNumber1[kuaijiejian] = firstPressed;
                return shuZi_Type;
            }

            int secondNumber = GetNumberKeyDownExcept(firstNumber);
            if (secondNumber >= 0)
            {
                pendingNumber1.Remove(kuaijiejian);
                shuZi_Type.num1 = firstNumber;
                shuZi_Type.num2 = secondNumber;
            }
            return shuZi_Type;
        }

        private static bool IsHotKeyHeld(KuaiJieJian_Type kuaijiejian)
        {
            if (kuaijiejian.keyCode1 == KeyCode.None)
            {
                return false;
            }

            if (kuaijiejian.keyCode2 == KeyCode.None)
            {
                return Input.GetKey(kuaijiejian.keyCode1);
            }

            return Input.GetKey(kuaijiejian.keyCode1) && Input.GetKey(kuaijiejian.keyCode2);
        }

        private static bool IsNumberKeyDown(int index)
        {
            KeyCode alphaKey = index == 9
                ? KeyCode.Alpha0
                : (KeyCode)((int)KeyCode.Alpha1 + index);
            KeyCode keypadKey = index == 9
                ? KeyCode.Keypad0
                : (KeyCode)((int)KeyCode.Keypad1 + index);
            return Input.GetKeyDown(alphaKey) || Input.GetKeyDown(keypadKey);
        }

        private static bool IsHumanIndexValid(int index)
        {
            return index >= 0 && Human.all != null && index < Human.all.Count;
        }

        private static void GetNumberKeyDowns(out int first, out int second)
        {
            first = -1;
            second = -1;

            for (int i = 0; i < 10; i++)
            {
                if (!IsNumberKeyDown(i) || !IsHumanIndexValid(i))
                {
                    continue;
                }

                if (first < 0)
                {
                    first = i;
                }
                else if (second < 0)
                {
                    second = i;
                }
            }
        }

        private static int GetNumberKeyDownExcept(int excluded)
        {
            for (int i = 0; i < 10; i++)
            {
                if (i != excluded && IsNumberKeyDown(i) && IsHumanIndexValid(i))
                {
                    return i;
                }
            }

            return -1;
        }
        public static bool Is(List<KuaiJieJian_Type> list)
        {
            EnsureLoaded();
            if (list == null) return false;
            foreach (var kjj in list)
            {
                if (kjj.keyCode1 == KeyCode.None)
                    continue;

                if (kjj.keyCode2 == KeyCode.None && Input.GetKeyDown(kjj.keyCode1))
                    return true;

                if (Input.GetKey(kjj.keyCode1) && Input.GetKeyDown(kjj.keyCode2))
                    return true;
            }
            return false;
        }
        public static string GetKeyName(List<KuaiJieJian_Type> keycodes, int shuzi = 0)
        {
            EnsureLoaded();
            if (keycodes == null || keycodes.Count == 0)
                return "无快捷键";

            List<string> keyStrings = new List<string>();

            foreach (var keycode in keycodes)
            {
                if (keycode.keyCode1 == KeyCode.None) continue;

                string keystring = FormatKeyCodeName(keycode.keyCode1);

                if (keycode.keyCode2 != KeyCode.None)
                    keystring += $" + {FormatKeyCodeName(keycode.keyCode2)}";

                if (shuzi == 1)
                    keystring += " + Num";
                else if (shuzi == 2)
                    keystring += " + Num + Num";

                keyStrings.Add(keystring);
            }

            if (keyStrings.Count == 0)
                return "无快捷键";

            return string.Join(" | ", keyStrings);
        }

        private static string FormatKeyCodeName(KeyCode keyCode)
        {
            return keyCode switch
            {
                KeyCode.LeftControl => "Ctrl",
                KeyCode.RightControl => "RightCtrl",
                KeyCode.LeftShift => "Shift",
                KeyCode.RightShift => "RightShift",
                KeyCode.LeftAlt => "Alt",
                KeyCode.RightAlt => "RightAlt",
                KeyCode.PageUp => "PgUp",
                KeyCode.PageDown => "PgDn",
                KeyCode.LeftBracket => "[",
                KeyCode.RightBracket => "]",
                KeyCode.Mouse0 => "LMB",
                KeyCode.Mouse1 => "RMB",
                KeyCode.Mouse2 => "MMB",
                KeyCode.Keypad0 => "Num0",
                KeyCode.Keypad1 => "Num1",
                KeyCode.Keypad2 => "Num2",
                KeyCode.Keypad3 => "Num3",
                KeyCode.Keypad4 => "Num4",
                KeyCode.Keypad5 => "Num5",
                KeyCode.Keypad6 => "Num6",
                KeyCode.Keypad7 => "Num7",
                KeyCode.Keypad8 => "Num8",
                KeyCode.Keypad9 => "Num9",
                KeyCode.Alpha0 => "0",
                KeyCode.Alpha1 => "1",
                KeyCode.Alpha2 => "2",
                KeyCode.Alpha3 => "3",
                KeyCode.Alpha4 => "4",
                KeyCode.Alpha5 => "5",
                KeyCode.Alpha6 => "6",
                KeyCode.Alpha7 => "7",
                KeyCode.Alpha8 => "8",
                KeyCode.Alpha9 => "9",
                _ => keyCode.ToString()
            };
        }


        public static void Draw()
        {

            using (UI.Vertical())
            {
                using (UI.Horizontal())
                {
                    UI.CreatAnNiu("修改快捷键", false, () =>
                    {
                        INI.OpenIni();
                    });
                    UI.CreatAnNiu("重新读取快捷键", false, () =>
                    {
                        DuQuKuaiJieJian();
                    });
                }
                ;

                //using (UI.ScrollView(ref scrollPosition, GUILayout.ExpandWidth(true)))
                //{
                UI.CreateHotKey("菜单", ref CaiDan);
                UI.CreateHotKey("玩家控制", ref WanJiaKongZhi);
                UI.CreateHotKey("功能开关", ref GongNengKaiGuan);
                UI.CreateHotKey("物体控制", ref WuTiKongZhi);
                UI.CreateHotKey("换图", ref HuanTu);
                UI.CreateHotKey("设置", ref SheZhi);
                UI.CreateHotKey("传送界面", ref ChuanSongChuangKou);
                UI.CreateHotKey("悬浮界面", ref XuanFuChuangKou);
                UI.CreateHotKey("牵手界面", ref QianShouChuangKou);
                UI.CreateHotKey("亲亲界面", ref QinQinChuangKou);
                UI.CreateHotKey("存点", ref CunDian);
                UI.CreateHotKey("创建房间", ref ChuangJianFangJian);
                UI.CreateHotKey("UP", ref UP);
                    UI.CreateHotKey("IFG", ref IFG);
                UI.CreateHotKey("载入自己", ref ZaiRuZiJi);
                UI.CreateHotKey("召集玩家", ref JiHe);
                UI.CreateHotKey("重置物品", ref ChongZhiWuPin);
                UI.CreateHotKey("全员飞天", ref QuanYuanFeiTian);
                UI.CreateHotKey("全员超人", ref QuanYuanChaoRen);
                UI.CreateHotKey("全员闪现", ref QuanYuanShanXian);
                UI.CreateHotKey("上一关", ref ShangYiGuan);
                UI.CreateHotKey("下一关", ref XiaYiGuan);
                UI.CreateHotKey("拳击姿势", ref QuanJiZiShi);
                UI.CreateHotKey("物体挂件", ref WuPinGuaJian);
                UI.CreateHotKey("自动伸手", ref AutoReach);
                UI.CreateHotKey("切换视角", ref QieHuanShiJiao);
                UI.CreateHotKey("观察上一玩家", ref GuanZhanShangYiWanJia);
                UI.CreateHotKey("观察下一玩家", ref GuanZhanXiaYiWanJia);
                UI.CreateHotKey("大地图", ref DaDiTu);

                //一个数字键
                UI.CreateHotKey("控制分身", ref KongZhiFenShen, 1);
                UI.CreateHotKey("切换分身", ref QieHuanFenShen, 1);
                UI.CreateHotKey("指定飞天", ref ZhiDingFeiTian, 1);
                UI.CreateHotKey("指定超人", ref ZhiDingChaoRen, 1);
                UI.CreateHotKey("指定闪现", ref ZhiDingShanXian, 1);
                //两个数字键
                UI.CreateHotKey("传送至", ref ChuanSong, 2);
                UI.CreateHotKey("悬浮于", ref XuanFu, 2);
                UI.CreateHotKey("牵手", ref QianShou, 2);
                UI.CreateHotKey("亲亲", ref QinQin, 2);
                UI.CreateHotKey("背人", ref Bei, 2);

            }
            ;

        }
    }


    public class KuaiJieJian_Type
    {
        public KeyCode keyCode1;
        public KeyCode keyCode2;
        public KuaiJieJian_Type()
        {
            keyCode1 = KeyCode.None;
            keyCode2 = KeyCode.None;
        }
        public KuaiJieJian_Type(KeyCode key)
        {
            keyCode1 = key;
            keyCode2 = KeyCode.None;
        }
        public KuaiJieJian_Type(KeyCode key1, KeyCode key2)
        {
            keyCode1 = key1;
            keyCode2 = key2;
        }
    }

    public class ShuZi_Type
    {
        public int num1;
        public int num2;
        public ShuZi_Type()
        {
            num1 = -1;
            num2 = -1;
        }

    }

}
