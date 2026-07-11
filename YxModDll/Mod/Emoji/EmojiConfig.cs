using System.Collections.Generic;

namespace YxModDll.Mod.Emoji
{
    [System.Serializable]
    public class EmojiData
    {
        public string emojiName;    //悬浮提示名称
        public string emojiUrl;     //表情图片url
    }
    public class EmojiConfig
    {
        // 单例，全局调用 EmojiConfig.Instance
        private static EmojiConfig _instance;
        public static EmojiConfig instance
        {
            get
            {
                if (_instance == null)
                    _instance = new EmojiConfig();
                return _instance;
            }
        }

        /// <summary>
        /// 【在这里填写所有表情！】直接新增、删除条目
        /// </summary>
        public List<EmojiData> allEmojis;

        /// <summary>
        /// 运行动态记录最近使用表情
        /// </summary>
        public List<EmojiData> recentEmojis = new List<EmojiData>();

        private EmojiConfig()
        {
            //===========在这里写入你的全部表情，示例===========
            allEmojis = new List<EmojiData>()
            {
                new EmojiData(){emojiName = "嘿嘿", emojiUrl = "https://www.emojiall.com/images/60/apple/1f600.png"},
                new EmojiData(){emojiName = "哈哈", emojiUrl = "https://www.emojiall.com/images/60/apple/1f603.png"},
                new EmojiData(){emojiName = "大笑", emojiUrl = "https://www.emojiall.com/images/60/apple/1f604.png"},
                new EmojiData(){emojiName = "嘻嘻", emojiUrl = "https://www.emojiall.com/images/60/apple/1f601.png"},
                new EmojiData(){emojiName = "斜眼笑", emojiUrl = "https://www.emojiall.com/images/60/apple/1f606.png"},
                new EmojiData(){emojiName = "苦笑", emojiUrl = "https://www.emojiall.com/images/60/apple/1f605.png"},
                new EmojiData(){emojiName = "笑得满地打滚", emojiUrl = "https://www.emojiall.com/images/60/apple/1f923.png"},
                new EmojiData(){emojiName = "笑哭了", emojiUrl = "https://www.emojiall.com/images/60/apple/1f602.png"},
                new EmojiData(){emojiName = "呵呵", emojiUrl = "https://www.emojiall.com/images/60/apple/1f642.png"},
                new EmojiData(){emojiName = "呵呵", emojiUrl = "https://www.emojiall.com/images/60/apple/1f642.png"},
                new EmojiData(){emojiName = "倒脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f643.png"},
                new EmojiData(){emojiName = "融化", emojiUrl = "https://www.emojiall.com/images/60/apple/1fae0.png"},
                new EmojiData(){emojiName = "眨眼", emojiUrl = "https://www.emojiall.com/images/60/apple/1f609.png"},
                new EmojiData(){emojiName = "羞涩微笑", emojiUrl = "https://www.emojiall.com/images/60/apple/1f60a.png"},
                new EmojiData(){emojiName = "微笑天使", emojiUrl = "https://www.emojiall.com/images/60/apple/1f607.png"},

                new EmojiData(){emojiName = "喜笑颜开", emojiUrl = "https://www.emojiall.com/images/60/apple/1f970.png"},
                new EmojiData(){emojiName = "花痴", emojiUrl = "https://www.emojiall.com/images/60/apple/1f60d.png"},
                new EmojiData(){emojiName = "好崇拜哦", emojiUrl = "https://www.emojiall.com/images/60/apple/1f929.png"},
                new EmojiData(){emojiName = "飞吻", emojiUrl = "https://www.emojiall.com/images/60/apple/1f618.png"},
                new EmojiData(){emojiName = "亲亲", emojiUrl = "https://www.emojiall.com/images/60/apple/1f617.png"},
                new EmojiData(){emojiName = "微笑", emojiUrl = "https://www.emojiall.com/images/60/apple/263a.png"},
                new EmojiData(){emojiName = "羞涩亲亲", emojiUrl = "https://www.emojiall.com/images/60/apple/1f61a.png"},
                new EmojiData(){emojiName = "微笑亲亲", emojiUrl = "https://www.emojiall.com/images/60/apple/1f619.png"},
                new EmojiData(){emojiName = "含泪的笑脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f972.png"},
                new EmojiData(){emojiName = "好吃", emojiUrl = "https://www.emojiall.com/images/60/apple/1f60b.png"},
                new EmojiData(){emojiName = "吐舌", emojiUrl = "https://www.emojiall.com/images/60/apple/1f61b.png"},
                new EmojiData(){emojiName = "单眼吐舌", emojiUrl = "https://www.emojiall.com/images/60/apple/1f61c.png"},
                new EmojiData(){emojiName = "滑稽", emojiUrl = "https://www.emojiall.com/images/60/apple/1f92a.png"},
                new EmojiData(){emojiName = "眯眼吐舌", emojiUrl = "https://www.emojiall.com/images/60/apple/1f61d.png"},
                new EmojiData(){emojiName = "发财", emojiUrl = "https://www.emojiall.com/images/60/apple/1f911.png"},
                new EmojiData(){emojiName = "抱抱", emojiUrl = "https://www.emojiall.com/images/60/apple/1f917.png"},
                new EmojiData(){emojiName = "不说", emojiUrl = "https://www.emojiall.com/images/60/apple/1f92d.png"},
                new EmojiData(){emojiName = "睁眼捂嘴", emojiUrl = "https://www.emojiall.com/images/60/apple/1fae2.png"},
                new EmojiData(){emojiName = "偷看", emojiUrl = "https://www.emojiall.com/images/60/apple/1fae3.png"},

                new EmojiData(){emojiName = "安静的脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f92b.png"},
                new EmojiData(){emojiName = "想一想", emojiUrl = "https://www.emojiall.com/images/60/apple/1f914.png"},
                new EmojiData(){emojiName = "致敬", emojiUrl = "https://www.emojiall.com/images/60/apple/1fae1.png"},
                new EmojiData(){emojiName = "闭嘴", emojiUrl = "https://www.emojiall.com/images/60/apple/1f910.png"},
                new EmojiData(){emojiName = "挑眉", emojiUrl = "https://www.emojiall.com/images/60/apple/1f928.png"},
                new EmojiData(){emojiName = "冷漠", emojiUrl = "https://www.emojiall.com/images/60/apple/1f610.png"},
                new EmojiData(){emojiName = "无语", emojiUrl = "https://www.emojiall.com/images/60/apple/1f611.png"},
                new EmojiData(){emojiName = "沉默", emojiUrl = "https://www.emojiall.com/images/60/apple/1f636.png"},
                new EmojiData(){emojiName = "虚线脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1fae5.png"},
                new EmojiData(){emojiName = "得意", emojiUrl = "https://www.emojiall.com/images/60/apple/1f60f.png"},
                new EmojiData(){emojiName = "不高兴", emojiUrl = "https://www.emojiall.com/images/60/apple/1f612.png"},
                new EmojiData(){emojiName = "翻白眼", emojiUrl = "https://www.emojiall.com/images/60/apple/1f644.png"},
                new EmojiData(){emojiName = "龇牙咧嘴", emojiUrl = "https://www.emojiall.com/images/60/apple/1f62c.png"},
                new EmojiData(){emojiName = "叹气", emojiUrl = "https://www.emojiall.com/images/60/apple/1f62e-200d-1f4a8.png"},
                new EmojiData(){emojiName = "说谎", emojiUrl = "https://www.emojiall.com/images/60/apple/1f925.png"},
                new EmojiData(){emojiName = "松了口气", emojiUrl = "https://www.emojiall.com/images/60/apple/1f60c.png"},
                new EmojiData(){emojiName = "沉思", emojiUrl = "https://www.emojiall.com/images/60/apple/1f614.png"},
                new EmojiData(){emojiName = "困", emojiUrl = "https://www.emojiall.com/images/60/apple/1f62a.png"},
                new EmojiData(){emojiName = "流口水", emojiUrl = "https://www.emojiall.com/images/60/apple/1f924.png"},
                new EmojiData(){emojiName = "睡着了", emojiUrl = "https://www.emojiall.com/images/60/apple/1f634.png"},
                new EmojiData(){emojiName = "感冒", emojiUrl = "https://www.emojiall.com/images/60/apple/1f637.png"},
                new EmojiData(){emojiName = "发烧", emojiUrl = "https://www.emojiall.com/images/60/apple/1f912.png"},
                new EmojiData(){emojiName = "受伤", emojiUrl = "https://www.emojiall.com/images/60/apple/1f915.png"},
                new EmojiData(){emojiName = "恶心", emojiUrl = "https://www.emojiall.com/images/60/apple/1f922.png"},
                new EmojiData(){emojiName = "呕吐", emojiUrl = "https://www.emojiall.com/images/60/apple/1f92e.png"},
                new EmojiData(){emojiName = "打喷嚏", emojiUrl = "https://www.emojiall.com/images/60/apple/1f927.png"},
                new EmojiData(){emojiName = "脸发烧", emojiUrl = "https://www.emojiall.com/images/60/apple/1f975.png"},
                new EmojiData(){emojiName = "冷脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f976.png"},
                new EmojiData(){emojiName = "头昏眼花", emojiUrl = "https://www.emojiall.com/images/60/apple/1f974.png"},
                new EmojiData(){emojiName = "晕头转向", emojiUrl = "https://www.emojiall.com/images/60/apple/1f635.png"},
                new EmojiData(){emojiName = "晕", emojiUrl = "https://www.emojiall.com/images/60/apple/1f635-200d-1f4ab.png"},
                new EmojiData(){emojiName = "爆炸头", emojiUrl = "https://www.emojiall.com/images/60/apple/1f92f.png"},
                new EmojiData(){emojiName = "牛仔帽脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f920.png"},
                new EmojiData(){emojiName = "聚会笑脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f973.png"},
                new EmojiData(){emojiName = "伪装的脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f978.png"},
                new EmojiData(){emojiName = "墨镜笑脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f60e.png"},
                new EmojiData(){emojiName = "书呆子脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f913.png"},
                new EmojiData(){emojiName = "带单片眼镜的脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f9d0.png"},
                new EmojiData(){emojiName = "困扰", emojiUrl = "https://www.emojiall.com/images/60/apple/1f915.png"},

                new EmojiData(){emojiName = "郁闷", emojiUrl = "https://www.emojiall.com/images/60/apple/1fae4.png"},
                new EmojiData(){emojiName = "担心", emojiUrl = "https://www.emojiall.com/images/60/apple/1f61f.png"},
                new EmojiData(){emojiName = "微微不满", emojiUrl = "https://www.emojiall.com/images/60/apple/1f641.png"},
                new EmojiData(){emojiName = "不满", emojiUrl = "https://www.emojiall.com/images/60/apple/2639.png"},
                new EmojiData(){emojiName = "吃惊", emojiUrl = "https://www.emojiall.com/images/60/apple/1f62e.png"},
                new EmojiData(){emojiName = "缄默", emojiUrl = "https://www.emojiall.com/images/60/apple/1f62f.png"},
                new EmojiData(){emojiName = "震惊", emojiUrl = "https://www.emojiall.com/images/60/apple/1f632.png"},
                new EmojiData(){emojiName = "脸红", emojiUrl = "https://www.emojiall.com/images/60/apple/1f633.png"},

                new EmojiData(){emojiName = "恳求的脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f97a.png"},
                new EmojiData(){emojiName = "忍住泪水", emojiUrl = "https://www.emojiall.com/images/60/apple/1f979.png"},
                new EmojiData(){emojiName = "啊", emojiUrl = "https://www.emojiall.com/images/60/apple/1f626.png"},
                new EmojiData(){emojiName = "极度痛苦", emojiUrl = "https://www.emojiall.com/images/60/apple/1f627.png"},
                new EmojiData(){emojiName = "害怕", emojiUrl = "https://www.emojiall.com/images/60/apple/1f628.png"},
                new EmojiData(){emojiName = "冷汗", emojiUrl = "https://www.emojiall.com/images/60/apple/1f630.png"},
                new EmojiData(){emojiName = "失望但如释重负", emojiUrl = "https://www.emojiall.com/images/60/apple/1f625.png"},
                new EmojiData(){emojiName = "哭", emojiUrl = "https://www.emojiall.com/images/60/apple/1f622.png"},
                new EmojiData(){emojiName = "放声大哭", emojiUrl = "https://www.emojiall.com/images/60/apple/1f62d.png"},
                new EmojiData(){emojiName = "吓死了", emojiUrl = "https://www.emojiall.com/images/60/apple/1f631.png"},
                new EmojiData(){emojiName = "困惑", emojiUrl = "https://www.emojiall.com/images/60/apple/1f616.png"},
                new EmojiData(){emojiName = "痛苦", emojiUrl = "https://www.emojiall.com/images/60/apple/1f623.png"},
                new EmojiData(){emojiName = "失望", emojiUrl = "https://www.emojiall.com/images/60/apple/1f61e.png"},
                new EmojiData(){emojiName = "汗", emojiUrl = "https://www.emojiall.com/images/60/apple/1f613.png"},
                new EmojiData(){emojiName = "累死了", emojiUrl = "https://www.emojiall.com/images/60/apple/1f629.png"},
                new EmojiData(){emojiName = "累", emojiUrl = "https://www.emojiall.com/images/60/apple/1f62b.png"},
                new EmojiData(){emojiName = "打呵欠", emojiUrl = "https://www.emojiall.com/images/60/apple/1f971.png"},
                new EmojiData(){emojiName = "傲慢", emojiUrl = "https://www.emojiall.com/images/60/apple/1f624.png"},
                new EmojiData(){emojiName = "怒火中烧", emojiUrl = "https://www.emojiall.com/images/60/apple/1f621.png"},
                new EmojiData(){emojiName = "生气", emojiUrl = "https://www.emojiall.com/images/60/apple/1f620.png"},
                new EmojiData(){emojiName = "嘴上有符号的脸", emojiUrl = "https://www.emojiall.com/images/60/apple/1f92c.png"},
                new EmojiData(){emojiName = "恶魔微笑", emojiUrl = "https://www.emojiall.com/images/60/apple/1f608.png"},
                new EmojiData(){emojiName = "生气的恶魔", emojiUrl = "https://www.emojiall.com/images/60/apple/1f47f.png"},
                new EmojiData(){emojiName = "头骨", emojiUrl = "https://www.emojiall.com/images/60/apple/1f480.png"},

                new EmojiData(){emojiName = "骷髅", emojiUrl = "https://www.emojiall.com/images/60/apple/2620.png"},
                new EmojiData(){emojiName = "大便", emojiUrl = "https://www.emojiall.com/images/60/apple/1f4a9.png"},
                new EmojiData(){emojiName = "唇印", emojiUrl = "https://www.emojiall.com/images/60/apple/1f48b.png"},
                new EmojiData(){emojiName = "OK", emojiUrl = "https://www.emojiall.com/images/60/apple/1f44c.png"},
                new EmojiData(){emojiName = "捏手指", emojiUrl = "https://www.emojiall.com/images/60/apple/1f90c.png"},
                new EmojiData(){emojiName = "胜利手势", emojiUrl = "https://www.emojiall.com/images/60/apple/270c.png"},
                new EmojiData(){emojiName = "手指比心", emojiUrl = "https://www.emojiall.com/images/60/apple/1faf0.png"},
                new EmojiData(){emojiName = "爱你手势", emojiUrl = "https://www.emojiall.com/images/60/apple/1f91f.png"},

                new EmojiData(){emojiName = "摇滚", emojiUrl = "https://www.emojiall.com/images/60/apple/1f918.png"},
                new EmojiData(){emojiName = "给我打电话", emojiUrl = "https://www.emojiall.com/images/60/apple/1f919.png"},
                new EmojiData(){emojiName = "竖中指", emojiUrl = "https://www.emojiall.com/images/60/apple/1f595.png"},
                new EmojiData(){emojiName = "指向观察者的食指", emojiUrl = "https://www.emojiall.com/images/60/apple/1faf5.png"},
                new EmojiData(){emojiName = "拇指向上", emojiUrl = "https://www.emojiall.com/images/60/apple/1f44d.png"},
                new EmojiData(){emojiName = "拇指向下", emojiUrl = "https://www.emojiall.com/images/60/apple/1f44e.png"},
                new EmojiData(){emojiName = "举起拳头", emojiUrl = "https://www.emojiall.com/images/60/apple/270a.png"},

                new EmojiData(){emojiName = "鼓掌", emojiUrl = "https://www.emojiall.com/images/60/apple/1f44f.png"},
                new EmojiData(){emojiName = "比心", emojiUrl = "https://www.emojiall.com/images/60/apple/1faf6.png"},
                new EmojiData(){emojiName = "握手", emojiUrl = "https://www.emojiall.com/images/60/apple/1f91d.png"},
                new EmojiData(){emojiName = "祈祷", emojiUrl = "https://www.emojiall.com/images/60/apple/1f64f.png"},



                // 你继续无限往下复制这条格式添加表情
                // new EmojiData(){emojiName = "名称", emojiUrl = "你的链接"},
            };
            //=================================================
        }

        /// <summary>
        /// 点击表情，加入最近使用
        /// </summary>
        public void AddRecentEmoji(EmojiData emoji)
        {
            if (recentEmojis.Contains(emoji))
                recentEmojis.Remove(emoji);
            recentEmojis.Insert(0, emoji);
            //最多保存8个最近表情，和截图界面匹配
            if (recentEmojis.Count > 8)
                recentEmojis.RemoveAt(recentEmojis.Count - 1);
        }
    }
}
