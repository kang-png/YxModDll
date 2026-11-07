using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using InControl;
using Multiplayer;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class ChatUiProbe
{
    struct PerfSample { public double Frame, Render, Action; public bool Event; }
    int perfGuiEvents;
    int perfFontRebuilds;
    bool perfActive;
    bool perfEnhanced;
    RenderTexture perfTarget;
    ScrollRect perfScroll;
    FieldInfo nativeContents;
    string perfFile;

    void OnGUI() { if (perfActive) perfGuiEvents++; }
    static double Milliseconds(long ticks) { return ticks * 1000.0 / Stopwatch.Frequency; }
    static string Number(double value) { return value.ToString("0.######", CultureInfo.InvariantCulture); }
    static string Quoted(string value) { return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\""; }
    static double Percentile(double[] sorted, double fraction) { return sorted[Math.Max(0, Math.Min(sorted.Length - 1, (int)Math.Ceiling(sorted.Length * fraction) - 1))]; }
    void PerformanceState(bool opened)
    {
        NetChat.visible = NetChat.typing = opened;
        phase.SetValue(chat, opened ? 1f : 0f); speed.SetValue(chat, 0f); dismissIn.SetValue(chat, 1000000f);
        nativeGroup.alpha = opened ? 1 : 0;
        chat.receivedUI.SetActive(opened); chat.typeUI.SetActive(opened);
        MenuSystem.keyboardState = opened ? KeyboardState.NetChat : KeyboardState.None;
        if (opened) chat.input.ActivateInputField(); else chat.input.DeactivateInputField();
    }
    void PerformanceClear()
    {
        if (perfEnhanced) Clear();
        nativeContents.SetValue(null, "");
        chat.text.text = "";
        chat.input.text = "";
    }
    void PerformanceMessage(int id, bool image = false)
    {
        string text = image ? "[pic]" + Arg("-probe-media", "http://127.0.0.1:18761") + (id % 2 == 0 ? "/test.png" : "/test.gif") + "[/pic]"
            : "消息 " + id + "：聊天帧率测试，中文 Emoji 😀 https://example.com/test；保持滚动与输入流畅。";
        NetChat.OnReceive(0, "测试玩家", text);
    }
    void PerformanceRender()
    {
        Canvas.ForceUpdateCanvases();
        renderCamera.Render();
    }
    void WritePerformance(string scenario, List<PerfSample> samples, int collections, int gui, int fontRebuilds, long memoryStart)
    {
        double[] times = samples.Select(s => s.Frame).OrderBy(v => v).ToArray();
        double[] render = samples.Select(s => s.Render).OrderBy(v => v).ToArray();
        double[] events = samples.Where(s => s.Event).Select(s => s.Frame).OrderBy(v => v).ToArray();
        double average = times.Average();
        var row = new StringBuilder("{");
        row.Append("\"variant\":").Append(Quoted(perfEnhanced ? "enhanced" : "vanilla")).Append(",\"scenario\":").Append(Quoted(scenario));
        row.Append(",\"width\":").Append(Screen.width).Append(",\"height\":").Append(Screen.height).Append(",\"frames\":").Append(times.Length);
        row.Append(",\"mean_ms\":").Append(Number(average)).Append(",\"median_ms\":").Append(Number(Percentile(times, .5)));
        row.Append(",\"p95_ms\":").Append(Number(Percentile(times, .95))).Append(",\"p99_ms\":").Append(Number(Percentile(times, .99))).Append(",\"max_ms\":").Append(Number(times[times.Length - 1]));
        row.Append(",\"render_mean_ms\":").Append(Number(render.Average())).Append(",\"render_p99_ms\":").Append(Number(Percentile(render, .99)));
        row.Append(",\"action_mean_ms\":").Append(Number(samples.Average(s => s.Action))).Append(",\"action_max_ms\":").Append(Number(samples.Max(s => s.Action)));
        row.Append(",\"event_window_p99_ms\":").Append(Number(events.Length == 0 ? 0 : Percentile(events, .99)));
        row.Append(",\"event_window_max_ms\":").Append(Number(events.Length == 0 ? 0 : events[events.Length - 1]));
        row.Append(",\"over_16_7ms\":").Append(times.Count(v => v > 16.7)).Append(",\"over_33_3ms\":").Append(times.Count(v => v > 33.3));
        row.Append(",\"gc_collections\":").Append(collections).Append(",\"gui_events\":").Append(gui);
        row.Append(",\"font_atlas_rebuilds\":").Append(fontRebuilds);
        row.Append(",\"retained\":").Append(perfEnhanced ? content.childCount : chat.text.cachedTextGeneratorForLayout.lineCount);
        row.Append(",\"managed_delta_bytes\":").Append(GC.GetTotalMemory(false) - memoryStart).Append('}');
        File.AppendAllText(perfFile, row + "\n");
        // Write the trace after measurement. File I/O must not enter frame timing.
        string trace = Path.Combine(output, scenario + ".frames.csv");
        File.WriteAllLines(trace, new[] { "frame,frame_ms,render_ms,action_ms,event_window" }.Concat(samples.Select((sample, index) =>
            index + "," + Number(sample.Frame) + "," + Number(sample.Render) + "," + Number(sample.Action) + "," + (sample.Event ? "1" : "0"))).ToArray());
        Log("PERF " + scenario + " mean=" + Number(average) + "ms p99=" + Number(Percentile(times, .99)) + "ms max=" + Number(times.Last()) + "ms gc=" + collections + " gui=" + gui);
    }
    IEnumerator Performance(string variant)
    {
        perfEnhanced = variant == "enhanced";
        Check(perfEnhanced || variant == "vanilla", "known benchmark variant");
        perfFile = Path.Combine(output, "performance.jsonl"); File.WriteAllText(perfFile, "");
        typeof(I2.Loc.LocalizationManager).GetField("_CurrentLanguage", All).SetValue(null, "Chinese Simplified");
        perfActive = true; useGUILayout = false;
        Font.textureRebuilt += font => perfFontRebuilds++;
        Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
        // Both variants get the same inactive menu state and real chat Update.
        var dummy = new GameObject("BenchmarkMenuContext"); dummy.SetActive(false);
        MenuSystem menu = dummy.AddComponent<MenuSystem>(); menu.enabled = false;
        typeof(MenuSystem).GetField("inputModule", All).SetValue(menu, dummy.AddComponent<InControlInputModule>());
        MenuSystem.instance = menu;
        phase = typeof(NetChat).GetField("phase", All); speed = typeof(NetChat).GetField("speed", All); dismissIn = typeof(NetChat).GetField("dismissIn", All);
        nativeContents = typeof(NetChat).GetField("contents", All);
        if (perfEnhanced)
        {
            AttachProduct(); yield return Frames(20);
            root = ((GameObject)Field("chatRoot")).GetComponent<RectTransform>();
            viewport = (RectTransform)root.Find("ChatViewport"); content = (RectTransform)viewport.Find("Content");
            perfScroll = root.GetComponent<ScrollRect>();
            new GameObject("ProtectedEmojiButtons").AddComponent(product.GetType("YxModDll.Mod.Emoji.EmojiManager", true));
            yield return Frames(20);
        }
        else { chat.enabled = true; yield return Frames(20); }
        ready = true;
        renderCamera.enabled = false; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = renderCamera;
        perfTarget = new RenderTexture(Screen.width, Screen.height, 24); perfTarget.Create(); renderCamera.targetTexture = perfTarget;
        PerformanceState(true); yield return Frames(10); PerformanceRender();
        Check(FindObjectsOfType<NetChat>().Count(c => c.enabled) == 1, "one active native chat Update in benchmark");
        File.WriteAllText(Path.Combine(output, "hardware.json"), "{\"cpu\":" + Quoted(SystemInfo.processorType) + ",\"gpu\":" + Quoted(SystemInfo.graphicsDeviceName)
            + ",\"unity\":" + Quoted(Application.unityVersion) + ",\"v_sync\":" + QualitySettings.vSyncCount + ",\"target_frame_rate\":" + Application.targetFrameRate + "}");
        string[] scenarios = { "closed_200", "open_10", "open_200", "scroll_200", "receive_200", "burst_200", "toggle_200", "media_200" };
        double duration = double.Parse(Arg("-perf-seconds", "5"), CultureInfo.InvariantCulture);
        foreach (string scenario in scenarios)
        {
            PerformanceState(true); PerformanceClear();
            int count = scenario == "open_10" ? 10 : 200;
            for (int i = 0; i < count; i++) PerformanceMessage(i, perfEnhanced && scenario == "media_200" && i >= 180);
            yield return Frames(10);
            if (scenario == "media_200")
            {
                float loadUntil = Time.unscaledTime + 2f; while (Time.unscaledTime < loadUntil) { PerformanceRender(); yield return null; }
            }
            PerformanceState(scenario != "closed_200");
            float warmUntil = Time.unscaledTime + .6f; while (Time.unscaledTime < warmUntil) { PerformanceRender(); yield return null; }
            GC.Collect(); yield return Frames(3);
            var samples = new List<PerfSample>(65536);
            Log("MEASURE " + scenario);
            int startGc = GC.CollectionCount(0), startGui = perfGuiEvents, startFonts = perfFontRebuilds, serial = 200, frame = 0, eventTail = 0;
            long memory = GC.GetTotalMemory(false), lastEnd = Stopwatch.GetTimestamp();
            double elapsed = 0, nextReceive = .2, nextToggle = .5;
            while (elapsed < duration || samples.Count < 1200)
            {
                yield return null;
                long actionStart = Stopwatch.GetTimestamp(); bool action = false;
                if (scenario == "scroll_200" && perfEnhanced)
                    perfScroll.verticalNormalizedPosition = .5f + .5f * Mathf.Sin((float)elapsed * 2f);
                if ((scenario == "receive_200" || scenario == "burst_200") && elapsed >= nextReceive)
                {
                    int batch = scenario == "burst_200" ? 12 : 1;
                    for (int i = 0; i < batch; i++) PerformanceMessage(serial++);
                    nextReceive += scenario == "burst_200" ? .5 : .2; action = true;
                }
                if (scenario == "toggle_200" && elapsed >= nextToggle)
                { PerformanceState(!NetChat.typing); nextToggle += .5; action = true; }
                if (scenario == "media_200" && perfEnhanced)
                    perfScroll.verticalNormalizedPosition = .1f * (1 + Mathf.Sin((float)elapsed));
                if (action) eventTail = 4;
                long renderStart = Stopwatch.GetTimestamp(); PerformanceRender(); long end = Stopwatch.GetTimestamp();
                double interval = Milliseconds(end - lastEnd); lastEnd = end; elapsed += interval / 1000;
                samples.Add(new PerfSample { Frame = interval, Render = Milliseconds(end - renderStart), Action = Milliseconds(renderStart - actionStart), Event = eventTail-- > 0 });
                frame++;
            }
            WritePerformance(scenario, samples, GC.CollectionCount(0) - startGc, perfGuiEvents - startGui, perfFontRebuilds - startFonts, memory);
            Check(errors == 0, scenario + ": benchmark has no engine errors");
        }
        Check(perfGuiEvents > 0, "benchmark exercised real OnGUI callbacks");
        PerformanceState(false); renderCamera.targetTexture = null; perfTarget.Release(); Destroy(perfTarget);
        perfActive = false;
    }
}
