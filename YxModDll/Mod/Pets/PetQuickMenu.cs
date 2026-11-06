using System.Globalization;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "hidemethods", ApplyToMembers = true)]
    internal sealed class PetQuickMenu
    {
        internal bool Open { get; private set; }
        internal Rect Bounds => rect;
        private Rect rect;
        private int dragControlId;
        private bool dragging;
        private Vector2 dragOffset;
        private int cachedSnacks = -1, cachedBond = -1, cachedIncubators = -1, cachedStage = -1, cachedRevision = -1;
        private string moodText, bondText, hatchText, followHint;

        internal void Show(Vector2 point)
        {
            EndDrag();
            rect = new Rect(point.x, point.y, 360f, 0f);
            Open = true;
            FitToScreen();
        }
        internal void Close() { EndDrag(); Open = false; }
        private void EndDrag()
        {
            dragging = false;
            if (dragControlId != 0 && GUIUtility.hotControl == dragControlId) GUIUtility.hotControl = 0;
        }
        internal bool Blocks(Vector2 point) => Open && rect.Contains(point);
        internal void FitToScreen()
        {
            if (!Open) return;
            rect.height = NavigationY + 170f;
            rect.x = Mathf.Clamp(rect.x, 0, Mathf.Max(0, UI.GuiScreenWidth - rect.width));
            rect.y = Mathf.Clamp(rect.y, 0, Mathf.Max(0, UI.GuiScreenHeight - rect.height));
        }
        private static float DisplayY => PetGrowth.CurrentStage == PetGrowth.StageEgg ? 330f : 278f;
        private static float NavigationY => DisplayY + (PetHostUI.FollowUnlocked ? 86f : 116f);

        internal void HandleInput()
        {
            if (!Open) return;
            Event e = Event.current;
            dragControlId = GUIUtility.GetControlID(0x594D09, FocusType.Passive);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                Close();
                e.Use();
                return;
            }
            if (dragging && GUIUtility.hotControl != dragControlId) EndDrag();
            if (dragging)
            {
                if (e.rawType == EventType.MouseUp && e.button == 0) { EndDrag(); e.Use(); }
                else if (e.type == EventType.MouseDrag && e.button == 0)
                {
                    rect.x = e.mousePosition.x - dragOffset.x;
                    rect.y = e.mousePosition.y - dragOffset.y;
                    FitToScreen();
                    e.Use();
                }
                return;
            }
            if (e.type != EventType.MouseDown) return;
            if (!rect.Contains(e.mousePosition)) { Close(); e.Use(); return; }
            Rect title = new Rect(rect.x, rect.y, rect.width - 64f, 76f);
            if (e.button == 0 && GUI.enabled && GUIUtility.hotControl == 0 && title.Contains(e.mousePosition))
            {
                dragging = true;
                dragOffset = e.mousePosition - new Vector2(rect.x, rect.y);
                GUIUtility.hotControl = dragControlId;
                GUIUtility.keyboardControl = 0;
                e.Use();
            }
        }

        internal void Draw(PetSystem system, PetPanelUI panel)
        {
            if (!Open) return;
            UpdateText();
            PetHostUI.Frame(rect);
            GUI.BeginGroup(rect);
            try
            {
                panel.DrawSummary(new Rect(16f, 8f, 280f, 62f));
                if (PetHostUI.Button(new Rect(312f, 16f, 32f, 36f), "×")) Close();
                PetHostUI.Divider(new Rect(16f, 80f, 328f, 1f));
                PetHostUI.Caption(new Rect(16f, 92f, 328f, 26f), "日常照料");
                DrawFood(panel, 126f, "snack", moodText,
                    PetEconomy.SnackCount > 0 && PetGrowth.CurrentStage != PetGrowth.StageEgg && PetGrowth.Mood < 100f, false);
                bool bondUsable = PetGrowth.CurrentStage == PetGrowth.StageMature ? !PetGrowth.BondMaxed
                    : PetGrowth.CurrentStage == PetGrowth.StageEgg ? !PetGrowth.HatchReady && !PetGrowth.Hatching : PetGrowth.StageProgress < 1f;
                DrawFood(panel, 200f, "bond_l", bondText, PetEconomy.BondSnackLCount > 0 && bondUsable, true);
                if (PetGrowth.CurrentStage == PetGrowth.StageEgg)
                {
                    bool enabled = GUI.enabled;
                    GUI.enabled = enabled && PetGrowth.HatchReady && !PetGrowth.Hatching && PetEconomy.IncubatorCount > 0;
                    if (PetHostUI.Button(new Rect(16f, 278f, 328f, 40f), hatchText)) PetGrowth.TriggerHatch();
                    GUI.enabled = enabled;
                }

                float displayY = DisplayY;
                PetHostUI.Caption(new Rect(16f, displayY, 328f, 26f), "显示方式");
                if (PetHostUI.Button(new Rect(16f, displayY + 34f, 158f, 40f), "屏幕散养", PetHostUI.petDisplayMode == 1)) PetHostUI.SetMode(1);
                bool previous = GUI.enabled;
                GUI.enabled = previous && PetHostUI.FollowUnlocked;
                if (PetHostUI.Button(new Rect(186f, displayY + 34f, 158f, 40f), "脚边跟随", PetHostUI.petDisplayMode == 2)) PetHostUI.SetMode(2);
                GUI.enabled = previous;
                if (!PetHostUI.FollowUnlocked)
                    PetHostUI.Caption(new Rect(16f, displayY + 80f, 328f, 26f), followHint);

                float navY = NavigationY;
                if (PetHostUI.Button(new Rect(16f, navY, 158f, 44f), "完整管理", true)) system.OpenManagement(PetPanelPage.Home);
                if (PetHostUI.Button(new Rect(186f, navY, 158f, 44f), "商城")) system.OpenManagement(PetPanelPage.Shop);
                if (PetHostUI.Button(new Rect(16f, navY + 52f, 158f, 40f), "伙伴 / 换装")) system.OpenManagement(PetPanelPage.Pets);
                if (PetHostUI.Button(new Rect(186f, navY + 52f, 158f, 40f), "设置")) system.OpenManagement(PetPanelPage.Settings);
                PetHostUI.Divider(new Rect(16f, navY + 104f, 328f, 1f));
                if (PetHostUI.Button(new Rect(16f, navY + 118f, 328f, 36f), "收起宠物")) PetHostUI.SetMode(0);
            }
            finally { GUI.EndGroup(); }
            Event e = Event.current;
            if (e.type == EventType.MouseDown && rect.Contains(e.mousePosition)) e.Use();
        }

        private void UpdateText()
        {
            int snacks = PetEconomy.SnackCount, bond = PetEconomy.BondSnackLCount, incubators = PetEconomy.IncubatorCount, stage = PetGrowth.CurrentStage;
            if (snacks == cachedSnacks && bond == cachedBond && incubators == cachedIncubators && stage == cachedStage && PetManifest.Revision == cachedRevision) return;
            cachedSnacks = snacks; cachedBond = bond; cachedIncubators = incubators; cachedStage = stage; cachedRevision = PetManifest.Revision;
            string mood = PetManifest.Current.Rules.SnackMood.ToString("0.##", CultureInfo.InvariantCulture);
            string progress = PetManifest.Current.Rules.BondSnackProgress.ToString("0.##", CultureInfo.InvariantCulture);
            string effect = stage == PetGrowth.StageEgg ? "孵化" : stage == PetGrowth.StageBaby ? "成长" : "亲密度";
            moodText = "<size=20><b>" + ShopCatalog.Find("snack").name + "</b></size>\n<size=16><color=#B8C4D6>心情+" + mood + " · 库存" + snacks + "</color></size>";
            bondText = "<size=20><b>" + ShopCatalog.Find("bond_l").name + "</b></size>\n<size=16><color=#B8C4D6>" + effect + "+" + progress + " · 库存" + bond + "</color></size>";
            hatchText = "孵化 · 器具 ×" + incubators;
            followHint = "成熟且 Lv." + PetGrowth.PetSyncLevel + " 解锁脚边跟随";
        }

        private static void DrawFood(PetPanelUI panel, float y, string icon, string text, bool usable, bool bond)
        {
            PetHostUI.Card(new Rect(16f, y, 328f, 66f));
            panel.DrawConsumableIcon(icon, new Rect(26f, y + 8f, 36f, 50f));
            PetHostUI.Label(new Rect(74f, y + 6f, 162f, 54f), text);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && usable;
            if (PetHostUI.Button(new Rect(248f, y + 16f, 80f, 34f), "喂食"))
            {
                if (bond) PetEconomy.UseBondSnack(); else PetEconomy.UseSnack();
            }
            GUI.enabled = enabled;
        }
    }
}
