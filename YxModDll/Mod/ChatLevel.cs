using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public static class ChatLevel
    {
        // 境界配置（分钟）
        [System.Serializable]
        public class StageConfig
        {
            public string name;
            public float minMinutes;
            public string color;  // 添加颜色字段
        }

        public static StageConfig[] stages = new StageConfig[]
        {
            new StageConfig() { name = "练气", minMinutes = 0, color = "#A9A9A9" },    // 深灰色
            new StageConfig() { name = "筑基", minMinutes = 5, color = "#FFFFFF" },    // 纯白
            new StageConfig() { name = "金丹", minMinutes = 10, color = "#00FF00" },   // 亮绿
            new StageConfig() { name = "元婴", minMinutes = 20, color = "#00BFFF" },   // 深蓝
            new StageConfig() { name = "化神", minMinutes = 30, color = "#AA00FF" },   // 紫罗兰
            new StageConfig() { name = "炼虚", minMinutes = 45, color = "#FF69B4" },   // 亮粉
            new StageConfig() { name = "合体", minMinutes = 60, color = "#FFA500" },   // 橙色
            new StageConfig() { name = "大乘", minMinutes = 75, color = "#FF0000" }     // 鲜红
        };

        public static float GetCurrentPlayMinutes(Human human)
        {
            if (human == null)
            {
                return 0;
            }
            TimeSpan playedTime = DateTime.Now - human.GetExt().startTime;
            return (float)playedTime.TotalMinutes;
        }

        public static string GetCurrentStage(Human human)
        {
            float minutes = GetCurrentPlayMinutes(human);

            // 从后往前找，找到最后一个满足条件的境界
            for (int i = stages.Length - 1; i >= 0; i--)
            {
                if (minutes >= stages[i].minMinutes)
                {
                    // 返回带颜色的格式
                    return $"<color={stages[i].color}>[{stages[i].name}]</color>";
                }
            }

            // 默认练气（灰色）
            return $"<color={stages[0].color}>[{stages[0].name}]</color>";
        }

        public static string GetCurrentStageByTime(DateTime startTime)
        {

            TimeSpan playedTime = DateTime.Now - startTime;
            float minutes = (float)playedTime.TotalMinutes;

            // 从后往前找，找到最后一个满足条件的境界
            for (int i = stages.Length - 1; i >= 0; i--)
            {
                if (minutes >= stages[i].minMinutes)
                {
                    // 返回带颜色的格式
                    return $"<color={stages[i].color}>[{stages[i].name}]</color>";
                }
            }

            // 默认练气（灰色）
            return $"<color={stages[0].color}>[{stages[0].name}]</color>";
        }

        public static string GetCurrentStageName(Human human)
        {
            float minutes = GetCurrentPlayMinutes(human);

            for (int i = stages.Length - 1; i >= 0; i--)
            {
                if (minutes >= stages[i].minMinutes)
                {
                    return stages[i].name;
                }
            }

            return stages[0].name;
        }

        public static string GetCurrentStageColor(Human human)
        {
            if (human == null)
            {
                return stages[0].color;
            }
            float minutes = GetCurrentPlayMinutes(human);

            for (int i = stages.Length - 1; i >= 0; i--)
            {
                if (minutes >= stages[i].minMinutes)
                {
                    return stages[i].color;
                }
            }

            return stages[0].color;
        }
    }
}
