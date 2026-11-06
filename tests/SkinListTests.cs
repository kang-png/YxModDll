using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Mod;

// 执行生产 SkinModule，统计实际访问的条目、缩略图读取次数和引用收支。
static class SkinListTests
{
    static int checks;
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    static object Call(SkinModule module, string name) => typeof(SkinModule).GetMethod(name, Private).Invoke(module, null);
    static void Set(SkinModule module, string name, object value) => typeof(SkinModule).GetField(name, Private).SetValue(module, value);
    static int CacheCount(SkinModule module) => ((IList)typeof(SkinModule).GetField("_skinPreviews", Private).GetValue(module)).Count;
    static RagdollPresetMetadata[] skins;
    static SkinModule module;
    static Human target;
    static int Loads => skins.Sum(s => s.Loads);

    static void Begin(int count)
    {
        Time.frameCount = 0;
        GUI.enabled = true;
        GUI.ScrollDepth = 0;
        UI.Click = null;
        UI.ThrowOnButton = false;
        Debug.Warnings.Clear();
        skins = Enumerable.Range(0, count).Select(i => new RagdollPresetMetadata { title = "skin " + i, folder = "skin/" + i }).ToArray();
        WorkshopRepository.instance = new WorkshopRepository();
        WorkshopRepository.instance.presetRepo.Items.AddRange(skins);
        NetGame.isLocal = true;
        NetGame.isServer = false;
        NetGame.isClient = false;
        NetGame.instance = new NetGame { local = new NetHost() };
        target = new Human { player = new NetPlayer { isLocalPlayer = true } };
        SkinSync.Busy = false;
        SkinSync.Selected = null;
        SkinSync.Cloned = null;
        module = new SkinModule();
        Call(module, "Awake");
        Set(module, "_skinListExpanded", true);
    }

    static int Draw(EventType type = EventType.Repaint)
    {
        Event.current.type = type;
        WorkshopRepository.instance.presetRepo.Reads = 0;
        module.DrawEmbeddedSkinManager(target);
        Check(GUI.ScrollDepth == 0, "scroll view must close after drawing");
        return WorkshopRepository.instance.presetRepo.Reads;
    }

    static void Frame()
    {
        Time.frameCount++;
        int before = Loads;
        Call(module, "Update");
        Check(Loads - before <= 1, "at most one thumbnail read per frame");
        Draw();
    }

    static void Ranges()
    {
        foreach (int count in new[] { 0, 1, 4, 5, 60, 10000 })
        foreach (float requested in new[] { 0f, 1f, 101f, 102f, 4500f, count * 102f })
        {
            float scroll = Math.Max(0f, Math.Min(requested, count * 102f - 420f));
            SkinModule.GetVisibleSkinRange(count, scroll, 420f, out int first, out int end);
            int[] expected = Enumerable.Range(0, count).Where(i => i * 102f < scroll + 420f && (i + 1) * 102f > scroll).ToArray();
            Check(Enumerable.Range(first, end - first).SequenceEqual(expected), "range must include partial rows without skipping boundaries");
            Check(end - first <= 6, "visible row count must stay bounded independently of library size");
        }
        Begin(10000);
        Check(Draw() == 5 && Loads == 0, "opening a large library draws only five initial rows and performs no I/O");
        Check(Draw(EventType.Layout) == 1 && Loads == 0, "layout dummy rects never load thumbnails");
        for (int i = 0; i < 8; i++) Frame();
        Check(Loads == 5 && skins.Take(5).All(s => s.References == 1), "visible previews load once across multiple GUI passes");
        for (int i = 0; i < 20; i++) { Draw(EventType.Layout); Draw(); Frame(); }
        Check(Loads == 5, "repainting must neither reread nor acquire more references");

        Set(module, "_skinListScrollPos", new Vector2(0, 102f * 500 + 101f));
        Check(Draw() == 6, "partial rows at both edges remain visible");
        Frame();
        Check(skins[500].Loads == 1 && skins[5].Loads == 0, "jumping scroll skips all intermediate thumbnails");
        Set(module, "_skinListScrollPos", new Vector2(0, float.MaxValue));
        Check(Draw() == 5, "overscroll clamps to the last rows");
        Frame();
        Check(skins[9995].Loads == 1, "bottom scroll addresses the correct preset");
        WorkshopRepository.instance.presetRepo.Items.RemoveRange(2, 9998);
        Check(Draw() == 2, "shrinking a library clamps the old scroll offset");
        Call(module, "OnDestroy");
        Check(skins.All(s => s.References == 0), "destroy releases every acquired reference");
        Console.WriteLine("PASS: large-library viewport, partial rows, GUI passes, scrolling and shrink");
    }

    static void CacheLifecycle()
    {
        Begin(80);
        Draw();
        for (int i = 0; i < 6; i++) Frame();
        for (int page = 1; page <= 10; page++)
        {
            Set(module, "_skinListScrollPos", new Vector2(0, page * 5 * 102f));
            Draw();
            for (int frame = 0; frame < 6; frame++)
            {
                Frame();
                Check(CacheCount(module) <= 16 && skins.Sum(s => s.References) <= 16, "browsing keeps at most sixteen thumbnail references");
            }
        }
        Check(skins[0].Releases == 1 && skins[50].References == 1, "old previews are released while visible previews survive");
        Set(module, "_skinListScrollPos", Vector2.zero);
        Draw();
        Frame();
        Check(skins[0].Loads == 2 && skins[0].References == 1, "returning to an evicted preview reacquires exactly one reference");
        WorkshopRepository.instance.OnReload = () => Check(skins.All(s => s.References == 0), "refresh releases old references before rebuilding the repository");
        module.RefreshSkins();
        Check(CacheCount(module) == 0, "refresh clears the preview cache");
        int before = Loads;
        Call(module, "Update");
        Check(Loads == before, "refresh drops stale queued previews");
        Check(Draw() == 5, "refresh returns to the top of the library");
        Frame();
        Time.frameCount += 2;
        Call(module, "Update");
        Check(CacheCount(module) == 0 && skins.All(s => s.References == 0), "closing the containing panel stops work and releases cached previews");
        Draw();
        Frame();
        Set(module, "_skinListExpanded", false);
        Draw();
        Check(skins.All(s => s.References == 0), "collapsing the list releases previews immediately");
        Set(module, "_skinListExpanded", true);
        Draw();
        Frame();
        Call(module, "OnDisable");
        Call(module, "OnDestroy");
        Check(skins.All(s => s.References == 0 && s.Loads == s.Releases), "disable and destroy are idempotent and balance acquisitions");
        Console.WriteLine("PASS: bounded cache, eviction, refresh, collapse, hide and destruction");
    }

    static void MissingAndActions()
    {
        Begin(4);
        skins[0].Missing = true;
        skins[1].Broken = true;
        skins[2].folder = null;
        Draw();
        for (int i = 0; i < 12; i++) Frame();
        Check(skins[0].Loads == 1 && skins[1].Loads == 1 && skins[2].Loads == 0 && skins[3].Loads == 1,
            "missing, corrupt and pathless previews do not retry every frame or block later previews");
        Check(Debug.Warnings.Count == 1, "a corrupt thumbnail logs once while cached");
        Call(module, "OnDestroy");
        Check(skins.All(s => s.References == 0), "missing previews still balance successful getter references");

        Begin(80);
        Set(module, "_skinListScrollPos", new Vector2(0, 30 * 102));
        UI.Click = "换肤";
        Draw();
        Check(ReferenceEquals(SkinSync.Selected, skins[30]), "visible change-skin button targets the scrolled preset");
        UI.Click = "创建分身";
        Draw();
        Check(ReferenceEquals(SkinSync.Cloned, skins[30]), "visible clone button targets the scrolled preset");
        SkinSync.Busy = true;
        SkinSync.Selected = null;
        UI.Click = "换肤";
        Draw();
        Check(SkinSync.Selected == null, "skin change remains disabled while a previous change is busy");
        GUI.enabled = false;
        Draw();
        Check(!GUI.enabled, "row drawing preserves a disabled parent GUI");
        GUI.enabled = true;
        UI.ThrowOnButton = true;
        try { Draw(); throw new Exception("expected button failure"); }
        catch (InvalidOperationException) { }
        Check(GUI.enabled && GUI.ScrollDepth == 0, "button errors restore GUI state and close the scroll view");
        Call(module, "OnDestroy");
        Console.WriteLine("PASS: missing/corrupt previews, scrolled actions, permissions and GUI state");
    }

    public static int Main()
    {
        try { Ranges(); CacheLifecycle(); MissingAndActions(); Console.WriteLine("PASS: " + checks + " skin-list checks"); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}

namespace UnityEngine
{
    public class MonoBehaviour { }
    public class Texture { }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public static Vector2 zero => new Vector2(); }
    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public bool Contains(Vector2 p) => p.x >= x && p.x < x + width && p.y >= y && p.y < y + height;
    }
    public enum EventType { Layout, Repaint }
    public enum ScaleMode { ScaleToFit }
    public class Event { public static Event current = new Event(); public EventType type; public Vector2 mousePosition = new Vector2(-1, -1); }
    public enum TextClipping { Clip }
    public class GUIStyle
    {
        public float fixedWidth = 16; public bool wordWrap; public TextClipping clipping;
        public GUIStyle() { }
        public GUIStyle(GUIStyle source) { }
    }
    public class GUISkin { public GUIStyle verticalScrollbar = new GUIStyle(); }
    public class GUIContent { public static readonly GUIContent none = new GUIContent(); }
    public static class GUI
    {
        public static GUISkin skin = new GUISkin(); public static bool enabled = true; public static int ScrollDepth;
        public static void Box(Rect rect, string text) { }
        public static void Box(Rect rect, GUIContent content) { }
        public static Vector2 BeginScrollView(Rect viewport, Vector2 scroll, Rect content, bool horizontal, bool vertical) { ScrollDepth++; return scroll; }
        public static void EndScrollView() { ScrollDepth--; }
    }
    public class GUILayoutOption { }
    public static class GUILayout
    {
        public static GUILayoutOption Height(float height) => null;
        public static GUILayoutOption ExpandWidth(bool expand) => null;
    }
    public static class GUILayoutUtility
    {
        public static Rect GetRect(float width, float height, params GUILayoutOption[] options)
            => Event.current.type == EventType.Layout ? new Rect(0, 0, 1, 1) : new Rect(0, 0, 400, height);
    }
    public static class Mathf
    {
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));
    }
    public static class Time { public static int frameCount; }
    public static class Debug
    {
        public static readonly List<string> Warnings = new List<string>();
        public static void Log(string text) { }
        public static void LogError(string text) { }
        public static void LogWarning(string text) { Warnings.Add(text); }
    }
}

namespace HumanAPI
{
    public class RagdollPresetMetadata
    {
        public string title, folder; public bool Missing, Broken; public int Loads, References, Releases;
        public Texture thumbnailTexture
        {
            get { Loads++; if (Broken) throw new InvalidOperationException("corrupt image"); References++; return Missing ? null : new Texture(); }
        }
        public void ReleaseThumbnailReference() { Releases++; if (--References < 0) throw new Exception("reference underflow"); }
        public byte[] GetSerialized() => new byte[] { 1 };
        public void SaveNetSkin(uint index, string user) { }
    }
}

public class Human { public NetPlayer player; }
public class PresetRepository
{
    public static string[] skinPaths = new[] { "main", "coop" };
    public readonly List<RagdollPresetMetadata> Items = new List<RagdollPresetMetadata>();
    public int Reads; public int Count => Items.Count;
    public RagdollPresetMetadata this[int i] { get { Reads++; return Items[i]; } }
    public void ResetPresets() { }
}
public class WorkshopRepository
{
    public static WorkshopRepository instance; public PresetRepository presetRepo = new PresetRepository(); public Action OnReload;
    public void ReloadLocalModels() { OnReload?.Invoke(); }
    public void ReloadLocalPresets() { }
}
namespace Multiplayer
{
    public class NetPlayer { public bool isLocalPlayer; public uint localCoopIndex; public string skinUserId; public NetHost host; public Human human; }
    public class NetHost { public string name; public List<NetPlayer> players = new List<NetPlayer>(); }
    public class NetGame { public static NetGame instance; public static bool isLocal, isServer, isClient; public NetHost local; }
}
namespace YxModDll.Mod.Features { public static class FeatureManager { public static void SaveNetSkinMultiCache(NetPlayer player, byte[] bytes) { } } }
namespace YxModDll.Mod
{
    public static class YxMod { public static bool YxModServer, KeJiQuanXian; }
    public static class Chat { public static void TiShi(NetHost host, string text) { } }
    public static class SkinSync
    {
        public static bool Busy; public static RagdollPresetMetadata Selected, Cloned;
        public static void Tick() { }
        public static void ChangeLocal(NetPlayer player, RagdollPresetMetadata preset) { Selected = preset; }
        public static void CreateClone(RagdollPresetMetadata preset) { Cloned = preset; }
        public static void ApplyAndSend(NetPlayer player, RagdollPresetMetadata preset) { Selected = preset; }
    }
    public static class UI
    {
        public static string currentTooltip, Click; public static bool ThrowOnButton;
        public static class Tip { public const string SkinNoPath = "no path"; }
        public static void CreatAnNiu_AnXia(string name, ref bool expanded, bool centered) { }
        public static GUIStyle SetLabelStyle_JuZhong() => null;
        public static void Label(string text, GUIStyle style) { }
        public static void LabelAt(ref Rect rect, string text, GUIStyle style) { }
        public static void DrawImage(ref Rect rect, Texture texture, ScaleMode mode) { }
        public static bool ButtonAt(ref Rect rect, string name)
        {
            if (rect.width <= 0 || rect.height <= 0) throw new Exception("invalid button size");
            if (ThrowOnButton) throw new InvalidOperationException("button failure");
            if (!GUI.enabled || Click != name) return false;
            Click = null;
            return true;
        }
    }
}
