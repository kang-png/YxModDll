using System;
using System.Reflection;
using HarmonyLib;
using HumanAPI;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    [Obfuscation(Exclude = true, ApplyToMembers = true)]
    public sealed class PetSystem : MonoBehaviour
    {
        public static PetSystem instance;
        private readonly Pet2D pet = new Pet2D();
        private readonly PetPanelUI panel = new PetPanelUI();
        private readonly PetQuickMenu quickMenu = new PetQuickMenu();
        private PetSnapshot pendingCatalog;
        private bool pendingCache, pendingAssets;
        public Pet2D Pet => pet;
        internal bool ShowsPetInPanel => PetHostUI.petWindowOn && panel.ShowsPet;
        private Rect window = new Rect(0, 0, PetPanelUI.WinW, PetPanelUI.WinH);
        private float saveTime, tuneTime, pollTime, idleTime, lastIdle = -60;
        private Human lastHuman;
        private Vector3 lastPosition;
        private float yaw, pitch;
        private int checkpoint = -1, playerCount;
        private bool wasOpen, initialized;
        private const int WindowId = 0x594D08;

        public static void EnsureInstance()
        {
            if (instance != null) return;
            GameObject host = YxMod.GetHostObject();
            if (host != null) host.AddComponent<PetSystem>();
        }
        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(this); return; }
            // GUI.Window needs Unity's layout pass even though its contents use fixed rectangles.
            instance = this;
            PetChannel.Install();
            var harmony = new Harmony("yxmod.pet-events");
            harmony.Patch(AccessTools.Method(typeof(Game), "Fall"), postfix: new HarmonyMethod(typeof(PetSystem), nameof(AfterFall)));
        }
        private void Start()
        {
            UI.UI_ChuShiHua();
            PetAssets.Ensure();
            PetManifest.LoadLocal();
            TryInitialize();
            if (PetPaths.TestRoot == null) StartCoroutine(PetResources.DownloadMissing());
        }
        private bool TryInitialize()
        {
            if (initialized) return true;
            if (!PetPaths.TryBindLocalAccount()) return false;
            PetGrowth.Init();
            pet.InitAssets(PetGrowth.Def);
            PetGrowth.SyncToPet();
            PetHostUI.LoadPreferences();
            initialized = true;
            return true;
        }
        public void OnPetAssetsDownloaded()
        {
            pendingAssets = true;
        }
        internal void QueueCatalog(PetSnapshot snapshot, bool cache, bool assets) { pendingCatalog=snapshot; pendingCache=cache; pendingAssets |= assets; }
        internal void OpenQuickMenu(Vector2 screenPoint)
        {
            PetHostUI.petWindowOn = false;
            pet.CancelInteraction();
            quickMenu.Show(screenPoint / UI.GuiScale);
        }
        internal void CloseQuickMenu() { quickMenu.Close(); }
        internal void OpenManagement(PetPanelPage page)
        {
            Vector2 point = quickMenu.Open ? new Vector2(quickMenu.Bounds.x, quickMenu.Bounds.y) : UI.ScreenToGuiPoint(Input.mousePosition);
            window.x = point.x; window.y = point.y;
            FitManagementToScreen();
            quickMenu.Close();
            PetHostUI.petWindowOn = true;
            panel.Navigate(page);
            pet.CancelInteraction();
        }
        internal void ShowQuickMenuFromManagement()
        {
            PetHostUI.petWindowOn = false;
            pet.CancelInteraction();
            quickMenu.Show(new Vector2(window.x, window.y));
        }
        private void FitManagementToScreen()
        {
            window.x = Mathf.Clamp(window.x, 0, Mathf.Max(0, UI.GuiScreenWidth - window.width));
            window.y = Mathf.Clamp(window.y, 0, Mathf.Max(0, UI.GuiScreenHeight - window.height));
        }
        private void OnApplicationFocus(bool focus) { if (!focus) { pet.CancelInteraction(); quickMenu.Close(); } }
        private static void AfterFall(HumanBase __0)
        {
            if (!NetGame.isClient && __0 != null && __0 == Human.Localplayer) PetEvents.Notify(PetEventKind.Respawn);
        }
        private void Update()
        {
            if (!TryInitialize()) return;
            if (PetAssets.Ensure()) pendingAssets=true;
            if ((pendingCatalog != null || pendingAssets) && !pet.IsDragging && !pet.IsHatching && !PetCloudSync.Busy)
            {
                if (pendingCatalog != null)
                {
                    PetManifest.Apply(pendingCatalog);
                    if (pendingCache) { try { PetManifest.Cache(pendingCatalog); } catch (System.IO.IOException e) { PetHostUI.Print("清单缓存失败：" + e.Message); } }
                    PetGrowth.RebindCatalog();
                }
                panel.ClearAssetCaches(); RemotePetManager.OnAssetsChanged();
                pet.InitAssets(PetGrowth.Def); PetGrowth.SyncToPet(); PetChannel.Publish();
                pendingCatalog=null; pendingAssets=pendingCache=false;
            }
            // Hidden/following pets do not need the screen pet's motion simulation.
            // Finish an in-flight hatch even if its window was closed.
            if (PetHostUI.petDisplayMode == 1 || ShowsPetInPanel || pet.IsHatching)
            {
                Rect area = Area;
                pet.fullscreenMode = PetHostUI.petDisplayMode == 1 && !ShowsPetInPanel;
                pet.Tick(Mathf.RoundToInt(area.width), Mathf.RoundToInt(area.height));
            }
            if (PetGrowth.SaveDirty) { saveTime += Time.unscaledDeltaTime; if (saveTime >= 3) { PetGrowth.Save(); saveTime = 0; } } else saveTime = 0;
            if (Pet2D.TuningDirty) { tuneTime += Time.unscaledDeltaTime; if (tuneTime >= 1) { Pet2D.SaveTuning(); tuneTime = 0; } } else tuneTime = 0;
            pollTime += Time.unscaledDeltaTime;
            if (pollTime >= 1) { PollEvents(pollTime); pollTime = 0; }
            PetChannel.Tick();
        }
        private void PollEvents(float dt)
        {
            PetGrowth.MoodRecoverTick();
            Human human = Human.Localplayer;
            if (human == null || human.controls == null) { lastHuman = null; idleTime = 0; checkpoint = -1; return; }
            Vector3 position = human.ragdoll.partHips.transform.position;
            int cp = Game.instance != null ? Game.instance.currentCheckpointNumber : -1;
            int count = Human.all != null ? Human.all.Count : 0;
            if (lastHuman != human)
            {
                lastHuman = human; lastPosition = position; checkpoint = cp; playerCount = count;
                yaw = human.controls.cameraYawAngle; pitch = human.controls.cameraPitchAngle;
                idleTime = 0; lastIdle = -60; return;
            }
            float speed = (position - lastPosition).magnitude / Mathf.Max(dt, 0.001f);
            if (speed >= 100 && speed <= 200) PetEvents.Notify(PetEventKind.OverSpeed);
            if (cp > checkpoint && Game.currentLevel != null && Game.currentLevel.checkpoints != null
                && cp >= 0 && cp < Game.currentLevel.checkpoints.Length
                && Vector3.Distance(position, Game.currentLevel.checkpoints[cp].position) <= 25f) PetEvents.Notify(PetEventKind.Checkpoint);
            if (count > playerCount) PetEvents.Notify(PetEventKind.PlayerJoin);
            checkpoint = cp; playerCount = count; lastPosition = position;
            var controls = human.controls;
            bool idle = !controls.leftGrab && !controls.rightGrab && controls.walkLocalDirection.sqrMagnitude == 0
                && !controls.jump && !controls.shootingFirework && controls.cameraYawAngle == yaw && controls.cameraPitchAngle == pitch;
            if (idle)
            {
                idleTime += dt;
                if (idleTime >= 30 && idleTime - lastIdle >= 60) { lastIdle = idleTime; PetEvents.Notify(PetEventKind.Idle); }
            }
            else { idleTime = 0; lastIdle = -60; }
            yaw = controls.cameraYawAngle; pitch = controls.cameraPitchAngle;
        }
        private Rect Area => PetHostUI.petDisplayMode == 1 && !ShowsPetInPanel
            ? new Rect(0, 0, UI.GuiScreenWidth, UI.GuiScreenHeight)
            : PetPanelUI.StageLocal;
        private void LateUpdate()
        {
            useGUILayout = initialized && PetHostUI.petWindowOn;
        }

        private void OnGUI()
        {
            if (!initialized) return;
            if (!PetHostUI.petWindowOn && wasOpen) { GUIUtility.keyboardControl = 0; pet.CancelInteraction(); }
            wasOpen = PetHostUI.petWindowOn;
            if (!PetHostUI.petWindowOn && PetHostUI.petDisplayMode != 1 && PetHostUI.petDisplayMode != 2 && !quickMenu.Open) return;
            using (UI.BeginGuiScale())
            {
                UI.EnsureStyles();
                if (quickMenu.Open) { quickMenu.FitToScreen(); quickMenu.HandleInput(); }
                else if (PetHostUI.petDisplayMode == 2 && !ShowsPetInPanel && Event.current.type == EventType.MouseDown && Event.current.button == 1
                    && RemotePetManager.HitLocal(Event.current.mousePosition))
                {
                    OpenQuickMenu(GUIUtility.GUIToScreenPoint(Event.current.mousePosition)); Event.current.Use();
                }
                    if (PetHostUI.petDisplayMode == 1 && !ShowsPetInPanel)
                    {
                        Rect excluded = quickMenu.Open ? quickMenu.Bounds : PetHostUI.petWindowOn ? window : new Rect();
                        pet.DrawAndInteract(Area, excluded);
                    }
                    if (PetHostUI.petWindowOn)
                    {
                        FitManagementToScreen();
                        window = GUI.Window(WindowId, window, DrawWindow, GUIContent.none, GUIStyle.none);
                    }
                if (quickMenu.Open)
                {
                    int depth = GUI.depth;
                    GUI.depth = -100;
                    try { quickMenu.Draw(this, panel); }
                    finally { GUI.depth = depth; }
                }
            }
        }
        private void DrawWindow(int id) => panel.DrawWindow(pet);
        private void OnDestroy()
        {
            if (instance != this) return;
            quickMenu.Close();
            if (initialized) { PetGrowth.Save(); PetEconomy.Save(); }
            panel.ClearAssetCaches(); pet.Dispose(); PetChannel.Reset(); instance = null;
        }
    }
}
