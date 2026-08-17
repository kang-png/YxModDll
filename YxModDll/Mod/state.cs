namespace YxModDll.Mod
{
    public enum UiState
    {
        Null = 0,
        Main,
        CaiDan,
        GongNengKaiGuan,
        WanJiaKongZhi,
        WuTiKongZhi,
        SheZhi,
        ChuanSong,
        XuanFu,
        QianShou,
        QinQin,
        Bei,
        HuanTu,
        WorkShop,
        ShadowFollow,
    }
    /// <summary>
    /// 全局/个人提示的显示类别。类别会在 Chat.TiShi 中映射到开关和颜色，新增提示不要默认使用 XiTongTiShi。
    ///
    /// 选择规则：
    /// Join = 玩家进场、离场或加入/退出某个活动；
    /// GongNengBianGeng = 功能、模式开关或配置发生变化；
    /// XiTongTiShi = 普通的全局运行事件、倒计时、战斗过程消息；
    /// GeRenTiShi = 只回复一个玩家（通过带 NetHost 的 TiShi 重载发送）；
    /// JinPai/YinPai/TongPai = 比赛冠军、亚军、季军等排名结果；
    /// Null = 不需要分类颜色的普通文本/帮助文本；AiTiShi = AI 回复。
    /// </summary>
    public enum TiShiMsgId
    {
        Null = 0,
        Hello,
        Help,
        Join,
        GongNengBianGeng,
        XiTongTiShi,
        GeRenTiShi,
        JinPaiTiShi,
        YinPaiTiShi,
        TongPaiTiShi,
        AiTiShi,
    }
    public enum YxModMsgID
    {
        Null = 0,
        Q=1,
        FeiTian,
    }

}
