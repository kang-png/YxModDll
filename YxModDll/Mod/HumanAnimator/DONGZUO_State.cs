using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace YxModDll.Mod.HumanAnimator
{
    public enum DONGZUO_State
    {
        TuoMaSi,
        PiLiWuDongJie,
        JiaoChaTiaoYue,
        YangWoQiZuo,
        FuWoCheng,
        XiHaWu,
        XiHaWu2,
        XiHaWu3,
        TouXuan,
        MuMaTi,
        KaiHeTiao,
        YaoBaiWu,
        SangBaWu,
        SangBaWu2,
        DianTunWu,
        QuanJi,
        QiMaWu,
        HeiYingTaoWuBu,
        ManPao,
        YaoBaiWuBu,
        BaWangLong,
        PeakSalute,
        PeakDance1,
        PeakCrossedArms,
        PeakShrug,
        PeakNono,
        PeakThink,
        PeakThumbsUp,
        PeakImHere,
        PeakFist,
        PeakDespair,
        PeakCrashout,
        PeakBackFlip,
        PeakFlex,
        PeakDance2,
        PeakCinema,

    }
    internal static class PeakEmotes
    {
        internal const int FirstNumber = 32;
        internal static readonly (DONGZUO_State State, string Name)[] Entries =
        {
            (DONGZUO_State.PeakSalute, "敬礼"),
            (DONGZUO_State.PeakDance1, "跳舞一"),
            (DONGZUO_State.PeakCrossedArms, "抱臂"),
            (DONGZUO_State.PeakShrug, "耸肩"),
            (DONGZUO_State.PeakNono, "不行"),
            (DONGZUO_State.PeakThink, "思考"),
            (DONGZUO_State.PeakThumbsUp, "点赞"),
            (DONGZUO_State.PeakImHere, "挥手"),
            (DONGZUO_State.PeakFist, "击掌心"),
            (DONGZUO_State.PeakDespair, "沮丧"),
            (DONGZUO_State.PeakCrashout, "抓狂"),
            (DONGZUO_State.PeakBackFlip, "后空翻"),
            (DONGZUO_State.PeakFlex, "秀肌肉"),
            (DONGZUO_State.PeakDance2, "跳舞二"),
            (DONGZUO_State.PeakCinema, "绝对电影"),
        };

        internal static int LastNumber => FirstNumber + Entries.Length - 1;
    }

    internal static class EmoteCatalog
    {
        private static readonly (DONGZUO_State State, string Name)[] legacy =
        {
            (DONGZUO_State.TuoMaSi, "托马斯"),
            (DONGZUO_State.PiLiWuDongJie, "霹雳舞冻结"),
            (DONGZUO_State.JiaoChaTiaoYue, "交叉跳跃"),
            (DONGZUO_State.YangWoQiZuo, "仰卧起坐"),
            (DONGZUO_State.FuWoCheng, "俯卧撑"),
            (DONGZUO_State.XiHaWu, "嘻哈舞"),
            (DONGZUO_State.XiHaWu2, "嘻哈舞2"),
            (DONGZUO_State.XiHaWu3, "嘻哈舞3"),
            (DONGZUO_State.TouXuan, "头旋"),
            (DONGZUO_State.MuMaTi, "姆玛踢"),
            (DONGZUO_State.KaiHeTiao, "开合跳"),
            (DONGZUO_State.YaoBaiWu, "摇摆舞"),
            (DONGZUO_State.SangBaWu, "桑巴舞"),
            (DONGZUO_State.SangBaWu2, "桑巴舞2"),
            (DONGZUO_State.DianTunWu, "电臀舞"),
            (DONGZUO_State.QuanJi, "拳击"),
            (DONGZUO_State.QiMaWu, "骑马舞"),
            (DONGZUO_State.HeiYingTaoWuBu, "黑鹰舞步"),
            (DONGZUO_State.ManPao, "慢跑"),
            (DONGZUO_State.YaoBaiWuBu, "摇摆舞步"),
            (DONGZUO_State.BaWangLong, "霸王龙"),
        };

        internal static int Count => PeakEmotes.Entries.Length + legacy.Length;

        // Show the PEAK wheel first, followed by the two imported poses and the classic dances.
        internal static int NumberAt(int index)
        {
            int offset = index - PeakEmotes.Entries.Length;
            if (offset < 0) return PeakEmotes.FirstNumber + index;
            return offset < 2 ? 30 + offset : 10 + offset - 2;
        }

        internal static bool TryGet(int number, out (DONGZUO_State State, string Name) clip)
        {
            if (number >= PeakEmotes.FirstNumber && number <= PeakEmotes.LastNumber)
            {
                clip = PeakEmotes.Entries[number - PeakEmotes.FirstNumber];
                return true;
            }
            if ((number >= 10 && number <= 28) || number == 30 || number == 31)
            {
                var entry = legacy[number <= 28 ? number - 10 : number - 11];
                clip = entry;
                return true;
            }
            clip = default;
            return false;
        }
    }

    public enum BoneId : byte
    {
        Hips,
        Waist,
        Chest,
        Head,

        LeftArm,
        LeftForearm,
        LeftHand,

        RightArm,
        RightForearm,
        RightHand,

        LeftThigh,
        LeftLeg,
        LeftFoot,

        RightThigh,
        RightLeg,
        RightFoot,

        Count // 总数
    }

    public struct BoneFrameData
    {
        public BoneId Bone;        
        public Vector3 Position;
        public Quaternion Rotation;
    }
}
