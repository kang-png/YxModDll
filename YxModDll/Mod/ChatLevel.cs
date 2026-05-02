using System;
using System.Collections.Generic;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public static class ChatLevel
    {
        [System.Serializable]
        public class StageConfig
        {
            public string name;
            public float minMinutes;
            public string color;
        }

        private class StagePreset
        {
            public StageConfig[] stages;
        }

        public const int CustomPresetIndex = 4;
        public const string DefaultCustomStages = "萌新#A9A9A9|熟手#FFFFFF|高手#00FF00|大神#00BFFF|传说#AA00FF";

        private static readonly StagePreset[] Presets = new StagePreset[]
        {
            new StagePreset
            {
                stages = new StageConfig[]
                {
                    new StageConfig() { name = "练气", minMinutes = 0, color = "#A9A9A9" },
                    new StageConfig() { name = "筑基", minMinutes = 5, color = "#FFFFFF" },
                    new StageConfig() { name = "金丹", minMinutes = 10, color = "#00FF00" },
                    new StageConfig() { name = "元婴", minMinutes = 20, color = "#00BFFF" },
                    new StageConfig() { name = "化神", minMinutes = 30, color = "#AA00FF" },
                    new StageConfig() { name = "炼虚", minMinutes = 45, color = "#FF69B4" },
                    new StageConfig() { name = "合体", minMinutes = 60, color = "#FFA500" },
                    new StageConfig() { name = "大乘", minMinutes = 75, color = "#FF0000" }
                }
            },
            new StagePreset
            {
                stages = new StageConfig[]
                {
                    new StageConfig() { name = "初入江湖", minMinutes = 0, color = "#A9A9A9" },
                    new StageConfig() { name = "小有名气", minMinutes = 5, color = "#FFFFFF" },
                    new StageConfig() { name = "一方豪杰", minMinutes = 10, color = "#00FF00" },
                    new StageConfig() { name = "武林高手", minMinutes = 20, color = "#00BFFF" },
                    new StageConfig() { name = "宗师", minMinutes = 30, color = "#AA00FF" },
                    new StageConfig() { name = "大宗师", minMinutes = 45, color = "#FF69B4" },
                    new StageConfig() { name = "武林神话", minMinutes = 60, color = "#FFA500" },
                    new StageConfig() { name = "天下无双", minMinutes = 75, color = "#FF0000" }
                }
            },
            new StagePreset
            {
                stages = new StageConfig[]
                {
                    new StageConfig() { name = "实习船员", minMinutes = 0, color = "#A9A9A9" },
                    new StageConfig() { name = "领航员", minMinutes = 5, color = "#FFFFFF" },
                    new StageConfig() { name = "机甲驾驶员", minMinutes = 10, color = "#00FF00" },
                    new StageConfig() { name = "星舰舰长", minMinutes = 20, color = "#00BFFF" },
                    new StageConfig() { name = "深空指挥官", minMinutes = 30, color = "#AA00FF" },
                    new StageConfig() { name = "银河先驱", minMinutes = 45, color = "#FF69B4" },
                    new StageConfig() { name = "星河领主", minMinutes = 60, color = "#FFA500" },
                    new StageConfig() { name = "宇宙传说", minMinutes = 75, color = "#FF0000" }
                }
            },
            new StagePreset
            {
                stages = new StageConfig[]
                {
                    new StageConfig() { name = "路过的", minMinutes = 0, color = "#A9A9A9" },
                    new StageConfig() { name = "会走路的", minMinutes = 5, color = "#FFFFFF" },
                    new StageConfig() { name = "熟练摔跤", minMinutes = 10, color = "#00FF00" },
                    new StageConfig() { name = "专业整活", minMinutes = 20, color = "#00BFFF" },
                    new StageConfig() { name = "重量级选手", minMinutes = 30, color = "#AA00FF" },
                    new StageConfig() { name = "人形BUG", minMinutes = 45, color = "#FF69B4" },
                    new StageConfig() { name = "房间显眼包", minMinutes = 60, color = "#FFA500" },
                    new StageConfig() { name = "全场最佳", minMinutes = 75, color = "#FF0000" }
                }
            }
        };

        public static bool Enabled;
        public static int PresetIndex = 0;
        public static string CustomStagesText = DefaultCustomStages;

        public static StageConfig[] stages = Presets[0].stages;

        public static string[] GetPresetNames()
        {
            return new string[] { "修仙", "江湖", "科幻", "搞怪", "自定义" };
        }

        public static int NormalizePresetIndex(int index)
        {
            return Math.Max(0, Math.Min(index, CustomPresetIndex));
        }

        public static void ApplySettings(bool enabled, int presetIndex, string customStagesText)
        {
            Enabled = enabled;
            PresetIndex = NormalizePresetIndex(presetIndex);
            CustomStagesText = string.IsNullOrWhiteSpace(customStagesText) ? DefaultCustomStages : customStagesText;
            stages = PresetIndex == CustomPresetIndex ? BuildCustomStages(CustomStagesText) : Presets[PresetIndex].stages;
        }

        public static string GetPreviewText()
        {
            List<string> names = new List<string>();
            for (int i = 0; i < stages.Length; i++)
            {
                names.Add($"<color={stages[i].color}>[{stages[i].name}]</color>");
            }
            return string.Join(" ", names.ToArray());
        }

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
            if (!Enabled)
            {
                return string.Empty;
            }

            float minutes = GetCurrentPlayMinutes(human);
            for (int i = stages.Length - 1; i >= 0; i--)
            {
                if (minutes >= stages[i].minMinutes)
                {
                    return $"<color={stages[i].color}>[{stages[i].name}]</color>";
                }
            }

            return $"<color={stages[0].color}>[{stages[0].name}]</color>";
        }

        public static string GetCurrentStageByTime(DateTime startTime)
        {
            if (!Enabled)
            {
                return string.Empty;
            }

            TimeSpan playedTime = DateTime.Now - startTime;
            float minutes = (float)playedTime.TotalMinutes;
            for (int i = stages.Length - 1; i >= 0; i--)
            {
                if (minutes >= stages[i].minMinutes)
                {
                    return $"<color={stages[i].color}>[{stages[i].name}]</color>";
                }
            }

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

        private static StageConfig[] BuildCustomStages(string customStagesText)
        {
            List<StageConfig> result = new List<StageConfig>();
            string[] parts = customStagesText.Split(new[] { '|', '\n', '\r', '，', ',' }, StringSplitOptions.RemoveEmptyEntries);

            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i].Trim();
                if (string.IsNullOrEmpty(part))
                {
                    continue;
                }

                string name = part;
                string color = GetDefaultColor(result.Count);
                int colorIndex = part.LastIndexOf('#');
                if (colorIndex >= 0)
                {
                    name = part.Substring(0, colorIndex).Trim();
                    string colorText = part.Substring(colorIndex).Trim();
                    if (IsValidHexColor(colorText))
                    {
                        color = colorText;
                    }
                }

                if (!string.IsNullOrEmpty(name))
                {
                    result.Add(new StageConfig
                    {
                        name = name,
                        minMinutes = GetDefaultMinute(result.Count),
                        color = color
                    });
                }
            }

            return result.Count > 0 ? result.ToArray() : Presets[0].stages;
        }

        private static float GetDefaultMinute(int index)
        {
            float[] minutes = new float[] { 0, 5, 10, 20, 30, 45, 60, 75 };
            return index < minutes.Length ? minutes[index] : minutes[minutes.Length - 1] + (index - minutes.Length + 1) * 15;
        }

        private static string GetDefaultColor(int index)
        {
            string[] colors = new string[] { "#A9A9A9", "#FFFFFF", "#00FF00", "#00BFFF", "#AA00FF", "#FF69B4", "#FFA500", "#FF0000" };
            return colors[index % colors.Length];
        }

        private static bool IsValidHexColor(string color)
        {
            if (string.IsNullOrEmpty(color) || color.Length != 7 || color[0] != '#')
            {
                return false;
            }

            for (int i = 1; i < color.Length; i++)
            {
                char c = color[i];
                bool isDigit = c >= '0' && c <= '9';
                bool isUpperHex = c >= 'A' && c <= 'F';
                bool isLowerHex = c >= 'a' && c <= 'f';
                if (!isDigit && !isUpperHex && !isLowerHex)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
