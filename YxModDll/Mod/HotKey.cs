using Multiplayer;
using System;
using System.Collections.Generic;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Mod.Features;


namespace YxModDll.Mod
{
    internal class HotKey : MonoBehaviour
    {
        private static bool initialized;
        internal static readonly List<HotKeyBinding> Bindings = new List<HotKeyBinding>();
        private static readonly Dictionary<KuaiJieJian_Type, int> pendingNumber1 = new Dictionary<KuaiJieJian_Type, int>();
        private static readonly Dictionary<List<KuaiJieJian_Type>, KeyNameCache> keyNameCache = new Dictionary<List<KuaiJieJian_Type>, KeyNameCache>();

        private sealed class KeyNameCache
        {
            private KeyCode[] codes;
            internal readonly string[] Names = new string[3];

            internal void Refresh(List<KuaiJieJian_Type> keys)
            {
                bool same = codes != null && codes.Length == keys.Count * 2;
                if (same)
                    for (int i = 0; i < keys.Count; i++)
                        if (codes[i * 2] != keys[i].keyCode1 || codes[i * 2 + 1] != keys[i].keyCode2) { same = false; break; }
                if (same) return;
                if (codes == null || codes.Length != keys.Count * 2) codes = new KeyCode[keys.Count * 2];
                for (int i = 0; i < keys.Count; i++) { codes[i * 2] = keys[i].keyCode1; codes[i * 2 + 1] = keys[i].keyCode2; }
                Array.Clear(Names, 0, Names.Length);
            }
        }

        internal static List<KuaiJieJian_Type> EmoteMenu;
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
        public static List<KuaiJieJian_Type> WuTiJingTouGenSui;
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

        private void Update()
        {
            HotKeyEditor.Update();
            HumanAnimator.EmoteWheel.Update();
            ReplayMenu.Update();
        }

        private void LateUpdate()
        {
            useGUILayout = HotKeyEditor.IsOpen || ReplayMenu.IsOpen;
        }

        private void OnGUI()
        {
            HotKeyEditor.Draw();
            ReplayMenu.Draw();
            HumanAnimator.EmoteWheel.Draw();
        }

        internal static void ResetNumberInput() => pendingNumber1.Clear();

        private void OnDestroy()
        {
            HotKeyEditor.Close();
            HumanAnimator.EmoteWheel.Close();
            ReplayMenu.Release();
            KeyboardVisual.Release();
        }

        private static List<KuaiJieJian_Type> Bind(string configKey, string name, int group, int numbers, params KuaiJieJian_Type[] defaults)
        {
            var keys = INI.GetKuaiJieJianList(configKey, new List<KuaiJieJian_Type>(defaults));
            Bindings.Add(new HotKeyBinding(configKey, name, group, numbers, keys, defaults));
            // Only registered bindings are retained, sharing their existing lifetime.
            keyNameCache[keys] = new KeyNameCache();
            return keys;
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

        internal static void DuQuKuaiJieJian()
        {
            pendingNumber1.Clear();
            Bindings.Clear();
            initialized = true;
            CaiDan = Bind("菜单", "菜单", 0, 0, new KuaiJieJian_Type(KeyCode.Tab));
            WanJiaKongZhi = Bind("玩家控制", "玩家控制", 0, 0, new KuaiJieJian_Type(KeyCode.P));
            GongNengKaiGuan = Bind("功能开关", "功能开关", 0, 0, new KuaiJieJian_Type(KeyCode.K));
            WuTiKongZhi = Bind("物体控制", "物体控制", 0, 0, new KuaiJieJian_Type(KeyCode.I));
            HuanTu = Bind("换图", "换图", 0, 0, new KuaiJieJian_Type(KeyCode.H));
            SheZhi = Bind("设置", "设置", 0, 0, new KuaiJieJian_Type(KeyCode.O));
            ChuanSongChuangKou = Bind("传送界面", "传送界面", 0, 0, new KuaiJieJian_Type(KeyCode.C));
            XuanFuChuangKou = Bind("悬浮界面", "悬浮界面", 0, 0, new KuaiJieJian_Type(KeyCode.X));
            QianShouChuangKou = Bind("牵手界面", "牵手界面", 0, 0, new KuaiJieJian_Type(KeyCode.Z));
            QinQinChuangKou = Bind("亲亲界面", "亲亲界面", 0, 0, new KuaiJieJian_Type(KeyCode.G));
            CunDian = Bind("存点", "存点", 1, 0, new KuaiJieJian_Type(KeyCode.Q));
            UP = Bind("UP", "UP", 1, 0, new KuaiJieJian_Type(KeyCode.Mouse2), new KuaiJieJian_Type(KeyCode.Mouse3));
            IFG = Bind("IFG", "IFG", 1, 0, new KuaiJieJian_Type(KeyCode.B), new KuaiJieJian_Type(KeyCode.Mouse4));
            ZaiRuZiJi = Bind("载入自己", "载入自己", 1, 0, new KuaiJieJian_Type(KeyCode.LeftControl, KeyCode.F));
            JiHe = Bind("召集玩家", "召集玩家", 1, 0, new KuaiJieJian_Type(KeyCode.F2));
            ChongZhiWuPin = Bind("重置物品", "重置物品", 1, 0, new KuaiJieJian_Type(KeyCode.F3));
            ShangYiGuan = Bind("上一关", "上一关", 1, 0, new KuaiJieJian_Type(KeyCode.PageUp));
            XiaYiGuan = Bind("下一关", "下一关", 1, 0, new KuaiJieJian_Type(KeyCode.PageDown));
            ChuangJianFangJian = Bind("创建房间", "创建房间", 1, 0, new KuaiJieJian_Type(KeyCode.F7));
            QuanYuanFeiTian = Bind("全员飞天", "全员飞天", 1, 0, new KuaiJieJian_Type(KeyCode.F4));
            QuanYuanChaoRen = Bind("全员超人", "全员超人", 1, 0, new KuaiJieJian_Type(KeyCode.F5));
            QuanYuanShanXian = Bind("全员闪现", "全员闪现", 1, 0, new KuaiJieJian_Type(KeyCode.F6));
            QuanJiZiShi = Bind("拳击姿势", "拳击姿势", 1, 0, new KuaiJieJian_Type(KeyCode.R));
            EmoteMenu = Bind("表情轮盘", "表情轮盘", 1, 0, new KuaiJieJian_Type(KeyCode.Comma));
            WuPinGuaJian = Bind("物品挂件", "物品挂件", 1, 0, new KuaiJieJian_Type(KeyCode.M));
            WuTiJingTouGenSui = Bind("物体镜头跟随", "物体镜头跟随", 1, 0, new KuaiJieJian_Type(KeyCode.None));
            AutoReach = Bind("自动伸手", "自动伸手", 1, 0, new KuaiJieJian_Type(KeyCode.L));
            QieHuanShiJiao = Bind("切换视角", "切换视角", 1, 0, new KuaiJieJian_Type(KeyCode.None));
            GuanZhanShangYiWanJia = Bind("观察上一玩家", "观察上一玩家", 1, 0, new KuaiJieJian_Type(KeyCode.LeftBracket));
            GuanZhanXiaYiWanJia = Bind("观察下一玩家", "观察下一玩家", 1, 0, new KuaiJieJian_Type(KeyCode.RightBracket));
            DaDiTu = Bind("大地图", "大地图", 1, 0, new KuaiJieJian_Type(KeyCode.F10));
            KongZhiFenShen = Bind("控制分身", "控制分身", 2, 1, new KuaiJieJian_Type(KeyCode.LeftAlt));
            QieHuanFenShen = Bind("切换分身", "切换分身", 2, 1, new KuaiJieJian_Type(KeyCode.LeftControl));
            ZhiDingFeiTian = Bind("指定飞", "指定飞天", 2, 1, new KuaiJieJian_Type(KeyCode.F));
            ZhiDingChaoRen = Bind("指定超人", "指定超人", 2, 1, new KuaiJieJian_Type(KeyCode.C));
            ZhiDingShanXian = Bind("指定闪现", "指定闪现", 2, 1, new KuaiJieJian_Type(KeyCode.B));
            ChuanSong = Bind("传送至", "传送至", 2, 2, new KuaiJieJian_Type(KeyCode.Mouse0));
            XuanFu = Bind("悬浮于", "悬浮于", 2, 2, new KuaiJieJian_Type(KeyCode.Mouse1));
            QianShou = Bind("牵手", "牵手", 2, 2, new KuaiJieJian_Type(KeyCode.Z));
            QinQin = Bind("亲亲", "亲亲", 2, 2, new KuaiJieJian_Type(KeyCode.G));
            Bei = Bind("背人", "背人", 2, 2, new KuaiJieJian_Type(KeyCode.N));
        }
        public static ShuZi_Type Is1(List<KuaiJieJian_Type> kuaijiejianList)
        {
            EnsureLoaded();
            if (HotKeyEditor.BlockGameplayInput || ReplayMenu.BlockGameplayInput || kuaijiejianList == null)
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
            if (HotKeyEditor.BlockGameplayInput || ReplayMenu.BlockGameplayInput || kuaijiejianList == null)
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

        internal static bool IsHotKeyHeld(KuaiJieJian_Type kuaijiejian)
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
            if (HotKeyEditor.BlockGameplayInput || ReplayMenu.BlockGameplayInput || list == null) return false;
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

            int mode = shuzi == 1 ? 1 : shuzi == 2 ? 2 : 0;
            if (!keyNameCache.TryGetValue(keycodes, out KeyNameCache cached)) return FormatKeyName(keycodes, mode);
            // The editor mutates lists in place, including individual key fields.
            cached.Refresh(keycodes);
            return cached.Names[mode] ?? (cached.Names[mode] = FormatKeyName(keycodes, mode));
        }

        private static string FormatKeyName(List<KuaiJieJian_Type> keycodes, int shuzi)
        {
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

        internal static string FormatKeyCodeName(KeyCode keyCode)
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
                KeyCode.Mouse3 => "侧键1",
                KeyCode.Mouse4 => "侧键2",
                KeyCode.Mouse5 => "侧键3",
                KeyCode.Mouse6 => "侧键4",
                KeyCode.Space => "Space",
                KeyCode.Return => "Enter",
                KeyCode.BackQuote => "`",
                KeyCode.Minus => "-",
                KeyCode.Equals => "=",
                KeyCode.Backslash => "\\",
                KeyCode.Semicolon => ";",
                KeyCode.Quote => "'",
                KeyCode.Comma => ",",
                KeyCode.Period => ".",
                KeyCode.Slash => "/",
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
            EnsureLoaded();
            UI.CreatAnNiu("键盘布局 / 游戏内改键", false, HotKeyEditor.Open);
            GUILayout.Label("查看每个按键绑定的功能，点击功能即可改键。更改自动保存，下次启动仍然有效。", UI.SetLabelStyle_JuZhong());
            UI.CreatAnNiu("重新读取快捷键", false, DuQuKuaiJieJian);
            foreach (var binding in Bindings)
            {
                var keys = binding.Keys;
                UI.CreateHotKey(binding.Name, ref keys, binding.Numbers);
            }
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
