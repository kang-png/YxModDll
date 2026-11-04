using UnityEngine;

namespace YxModDll.Mod.Pets
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "hidemethods", ApplyToMembers = true)]
    internal sealed class PetQuickMenu
    {
        internal bool Open { get; private set; }
        private Rect rect;
        private int section;
        private Vector2 scroll;
        internal void Show(Vector2 point) { rect = new Rect(point.x, point.y, 292, 350); section = 0; Open = true; }
        internal void Close() { Open = false; }
        internal bool Blocks(Vector2 point) => Open && rect.Contains(point);
        internal void Draw(PetSystem system)
        {
            if (!Open) return;
            rect.height = section == 2 ? 410 : 350;
            rect.x = Mathf.Clamp(rect.x, 0, Mathf.Max(0, UI.GuiScreenWidth - rect.width));
            rect.y = Mathf.Clamp(rect.y, 0, Mathf.Max(0, UI.GuiScreenHeight - rect.height));
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape || e.type == EventType.MouseDown && !rect.Contains(e.mousePosition)) { Close(); e.Use(); return; }
            PetHostUI.Surface(rect, new Color32(24,29,38,255));
            GUI.BeginGroup(rect);
            try
            {
                PetHostUI.Label(new Rect(12,8,268,36), PetGrowth.DisplayName + " · " + (PetGrowth.CurrentStage == 2 ? "Lv." + PetGrowth.BondLevel : PetGrowth.CurrentStage == 0 ? "蛋期" : "幼崽"));
                if (section != 0 && PetHostUI.Button(new Rect(12,48,268,36), "返回")) section = 0;
                if (section == 0)
                {
                    if (PetHostUI.Button(new Rect(12,48,268,36), "喂食 / 孵化")) section = 1;
                    if (PetHostUI.Button(new Rect(12,90,268,36), "换宠")) section = 2;
                    if (PetHostUI.Button(new Rect(12,132,268,36), "显示方式")) section = 3;
                    if (PetHostUI.Button(new Rect(12,174,268,36), "完整管理")) { Close(); system.OpenManagement(PetPanelPage.Home); }
                    if (PetHostUI.Button(new Rect(12,216,268,36), "商城")) { Close(); system.OpenManagement(PetPanelPage.Shop); }
                    if (PetHostUI.Button(new Rect(12,258,268,36), "收起宠物")) PetHostUI.SetMode(0);
                    PetHostUI.Label(new Rect(12,304,268,36), "<size=18>左键玩耍 · 右键操作</size>");
                }
                else if (section == 1)
                {
                    bool enabled = GUI.enabled;
                    GUI.enabled = enabled && PetEconomy.SnackCount > 0 && PetGrowth.CurrentStage != 0;
                    if (PetHostUI.Button(new Rect(12,96,268,38), "心情零食 ×" + PetEconomy.SnackCount)) PetEconomy.UseSnack();
                    bool bondUsable = PetGrowth.CurrentStage == PetGrowth.StageMature ? !PetGrowth.BondMaxed
                        : PetGrowth.CurrentStage == PetGrowth.StageEgg ? !PetGrowth.HatchReady && !PetGrowth.Hatching : PetGrowth.StageProgress < 1f;
                    GUI.enabled = enabled && PetEconomy.BondSnackLCount > 0 && bondUsable;
                    if (PetHostUI.Button(new Rect(12,142,268,38), "亲密度零食 ×" + PetEconomy.BondSnackLCount)) PetEconomy.UseBondSnack();
                    GUI.enabled = enabled && PetGrowth.HatchReady && !PetGrowth.Hatching;
                    if (PetHostUI.Button(new Rect(12,188,268,38), "孵化（器具 ×" + PetEconomy.IncubatorCount + "）")) PetGrowth.TriggerHatch();
                    GUI.enabled = enabled;
                    if (PetHostUI.Button(new Rect(12,250,268,38), "前往商城")) { Close(); system.OpenManagement(PetPanelPage.Shop); }
                }
                else if (section == 2)
                {
                    int count = 0; foreach (var pet in PetCatalog.All) if (PetEconomy.OwnsPet(pet.PetId)) count++;
                    scroll = GUI.BeginScrollView(new Rect(12,94,268,300), scroll, new Rect(0,0,248,count*46));
                    int row = 0;
                    foreach (var pet in PetCatalog.All)
                    {
                        if (!PetEconomy.OwnsPet(pet.PetId)) continue;
                        if (PetHostUI.Button(new Rect(0,row++*46,244,40), pet.DisplayName, pet.PetId == PetGrowth.Def.PetId)) { PetGrowth.ActivatePet(pet.PetId); Close(); }
                    }
                    GUI.EndScrollView();
                }
                else
                {
                    if (PetHostUI.Button(new Rect(12,104,268,42), "屏幕散养", PetHostUI.petDisplayMode == 1)) PetHostUI.SetMode(1);
                    bool enabled = GUI.enabled; GUI.enabled = enabled && PetHostUI.FollowUnlocked;
                    if (PetHostUI.Button(new Rect(12,158,268,42), "脚边跟随", PetHostUI.petDisplayMode == 2)) PetHostUI.SetMode(2);
                    GUI.enabled = enabled;
                    PetHostUI.Label(new Rect(12,216,268,80), "<size=18>成熟且亲密度 Lv." + PetGrowth.PetSyncLevel + " 解锁脚边跟随与联机展示</size>");
                }
            }
            finally { GUI.EndGroup(); }
            if (Open && e.type == EventType.MouseDown && rect.Contains(e.mousePosition)) e.Use();
        }
    }
}
