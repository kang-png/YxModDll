// Opt-in single-player diagnostic. Never creates or joins a multiplayer room.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Security.Cryptography;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static string Output;
        internal static string Mode;
        internal static bool WithMod;
        internal static bool EngineDiagnosis;
        internal static int ExpectedWorkers;
        internal static bool AutoCamera;
        internal static ulong MapId = 3575850864;
        internal static Assembly Product;
        private static bool started;
        public static void Start()
        {
            string game = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            string[] settings = File.ReadAllLines(Path.Combine(game, "YxModDenseMapProbePath.txt"));
            Output = settings[0].Trim();
            Mode = settings[1].Trim();
            WithMod = settings[2].Trim() == "mod";
            EngineDiagnosis = settings[4].Trim() == "engine-diagnosis";
            MapId = ulong.Parse(settings[5].Trim());
            ExpectedWorkers = int.Parse(settings[6].Trim());
            AutoCamera = Mode.Contains("-auto-camera");
            Directory.CreateDirectory(Output);
            File.WriteAllText(LogPath, "ENTRY\n");
            if (WithMod)
            {
                Product = Assembly.LoadFrom(Path.Combine(Output, settings[3].Trim()));
                Product.GetType("Doorstop.Entrypoint", true).GetMethod("Start").Invoke(null, null);
                File.AppendAllText(LogPath, "PRODUCT " + Product.FullName + "\n");
            }
            SceneManager.sceneLoaded += (a, b) =>
            {
                if (started) return;
                started = true;
                var host = new GameObject("DenseMapRenderProbe");
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<DenseMapRenderProbe>();
            };
        }
        internal static string LogPath { get { return Path.Combine(Output, "dense-map-" + Mode + ".txt"); } }
    }
}

[DefaultExecutionOrder(32000)]
public sealed class DenseMapRenderProbe : MonoBehaviour
{
    private static readonly bool Headless = Array.IndexOf(Environment.GetCommandLineArgs(), "-batchmode") >= 0;
    private Camera fixedCamera;
    private Vector3 fixedPosition;
    private Quaternion fixedRotation;
    private RenderTexture headlessTarget;
    private RenderTexture previousCameraTarget;
    private bool previousCameraEnabled, headlessRendering = true;
    private int diagnosticWidth = 1280, diagnosticHeight = 720;
    private long renderedFrames;
    private int previousWidth, previousHeight, previousVsync, previousTarget;
    private bool previousFullscreen, videoChanged;
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern uint GetPrivateProfileInt(string section, string key, int fallback, string path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool WritePrivateProfileString(string section, string key, string value, string path);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetThreadTimes(IntPtr thread, out long created, out long exited, out long kernel, out long user);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EngineWorkerCount();
    private static int ReadEngineWorkerCount()
    {
        using (var process = System.Diagnostics.Process.GetCurrentProcess())
        foreach (System.Diagnostics.ProcessModule module in process.Modules)
        {
            if (!module.ModuleName.Equals("UnityPlayer.dll", StringComparison.OrdinalIgnoreCase)) continue;
            using (var hash = SHA256.Create())
            using (var file = File.OpenRead(module.FileName))
                if (BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant() !=
                    "149e42435f9ee37d8bdc0e40a12a8d30c6818468e2d6925c736ed87ebeda6a97")
                    throw new NotSupportedException("The engine differs from the validated worker-count probe.");
            var read = (EngineWorkerCount)Marshal.GetDelegateForFunctionPointer(
                new IntPtr(module.BaseAddress.ToInt64() + 0x4a4030), typeof(EngineWorkerCount));
            return read();
        }
        throw new InvalidOperationException("UnityPlayer.dll is not loaded.");
    }

    private static double MainCpuSeconds()
    {
        long created, exited, kernel, user;
        if (!GetThreadTimes(GetCurrentThread(), out created, out exited, out kernel, out user))
            throw new System.ComponentModel.Win32Exception();
        return (kernel + user) / 10000000.0;
    }
    private static void Log(string message)
    { File.AppendAllText(Doorstop.Entrypoint.LogPath, message + "\n"); }

    private IEnumerator Start()
    {
        Log("START");
        Application.runInBackground = true;
        ReleaseDiagnosticCursor();
        var work = RunAndReturnToMenu();
        while (true)
        {
            bool more;
            try { more = work.MoveNext(); }
            catch (Exception ex) { Log("FAIL " + ex); RestoreVideo(); Application.Quit(); yield break; }
            if (!more) break;
            yield return work.Current;
        }
        Log("DONE");
        RestoreVideo();
        yield return null;
        Application.Quit();
    }

    private IEnumerator RunAndReturnToMenu()
    {
        var work = Run();
        while (work.MoveNext()) yield return work.Current;
        headlessRendering = false;
        Camera.onPreCull -= PinCamera;
        if (fixedCamera != null) fixedCamera.targetTexture = previousCameraTarget;
        typeof(App).GetMethod("EnterMenu", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(App.instance, null);
        float until = Time.realtimeSinceStartup + 30;
        while (App.state != AppSate.Menu && Time.realtimeSinceStartup < until) yield return null;
        Check(App.state == AppSate.Menu, "diagnostic unloads the map before quitting");
        yield return new WaitForSecondsRealtime(2);
    }

    private IEnumerator Run()
    {
        float until = Time.realtimeSinceStartup + 60;
        float nextStatus = 0;
        bool skippedStartup = false;
        while (App.instance == null || App.state != AppSate.Menu)
        {
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Main menu was not ready.");
            if (Time.realtimeSinceStartup >= nextStatus)
            {
                nextStatus = Time.realtimeSinceStartup + 10;
                Log("WAIT state=" + App.state + "; app=" + (App.instance != null) + "; game=" + (Game.instance != null));
            }
            if (!skippedStartup && App.state == AppSate.Startup && Game.instance != null &&
                StartupExperienceController.instance != null && UnityEngine.Object.FindObjectOfType<Human>() != null)
            {
                skippedStartup = true;
                StartupExperienceController.instance.SkipStartupExperience(null);
                Log("STARTUP skipped through game API");
            }
            yield return null;
        }
        Log("MENU Unity=" + Application.unityVersion + "; pointerBytes=" + IntPtr.Size +
            "; graphicsMultiThreaded=" + SystemInfo.graphicsMultiThreaded + "; instancing=" + SystemInfo.supportsInstancing);
        Log("HARDWARE cpu=" + SystemInfo.processorType + "; gpu=" + SystemInfo.graphicsDeviceName +
            "; args=" + string.Join(" ", Environment.GetCommandLineArgs()));
        Log("MAIN_THREAD id=" + GetCurrentThreadId());
        {
            int workers = ReadEngineWorkerCount();
            if (Doorstop.Entrypoint.Mode.Contains("-tuned"))
            {
                string config = Path.Combine(Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName), "YxModEngine.ini");
                bool optimize = GetPrivateProfileInt("Performance", "OptimizeJobQueue", 1, config) != 0;
                Doorstop.Entrypoint.ExpectedWorkers = optimize && SystemInfo.processorCount > 9 ? 8 : Math.Min(128, Math.Max(1, SystemInfo.processorCount - 1));
            }
            Log("ENGINE_WORKERS actual=" + workers + "; expected=" + Doorstop.Entrypoint.ExpectedWorkers);
            if (Doorstop.Entrypoint.ExpectedWorkers > 0 && workers != Doorstop.Entrypoint.ExpectedWorkers) throw new InvalidOperationException("The engine worker pool differs from the requested startup configuration.");
        }
        if (Doorstop.Entrypoint.WithMod && Doorstop.Entrypoint.EngineDiagnosis)
            CheckEnginePreference();
        var id = new PublishedFileId_t(Doorstop.Entrypoint.MapId);
        ulong bytes;
        string folder;
        uint timestamp;
        bool installed = SteamUGC.GetItemInstallInfo(id, out bytes, out folder, 4096, out timestamp);
        Log("INSTALL installed=" + installed + "; folder=" + folder + "; timestamp=" + timestamp);
        if (!installed || !File.Exists(Path.Combine(folder, "data")))
        {
            if (!SteamUGC.DownloadItem(id, true)) throw new IOException("Steam rejected DownloadItem.");
            Log("DOWNLOAD requested");
            until = Time.realtimeSinceStartup + 150;
            float nextDownloadStatus = 0;
            do
            {
                yield return new WaitForSecondsRealtime(1);
                installed = SteamUGC.GetItemInstallInfo(id, out bytes, out folder, 4096, out timestamp);
                if (Time.realtimeSinceStartup > nextDownloadStatus)
                {
                    nextDownloadStatus = Time.realtimeSinceStartup + 10;
                    ulong done, total;
                    SteamUGC.GetItemDownloadInfo(id, out done, out total);
                    Log("DOWNLOAD bytes=" + done + "/" + total);
                }
                if (Time.realtimeSinceStartup > until) throw new TimeoutException("Workshop download did not complete.");
            } while (!installed || !File.Exists(Path.Combine(folder, "data")));
        }
        Log("MAP folder=" + folder + "; bytes=" + bytes + "; timestamp=" + timestamp);
        previousWidth = Screen.width; previousHeight = Screen.height; previousFullscreen = Screen.fullScreen;
        previousVsync = QualitySettings.vSyncCount; previousTarget = Application.targetFrameRate;
        videoChanged = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        SetDiagnosticResolution(1280, 720);
        App.instance.LaunchSinglePlayer(id.m_PublishedFileId, WorkshopItemSource.Subscription, 0, 0);
        until = Time.realtimeSinceStartup + 150;
        float nextLoadStatus = 0;
        while (App.state != AppSate.PlayLevel)
        {
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Map did not finish loading.");
            if (Time.realtimeSinceStartup > nextLoadStatus)
            {
                nextLoadStatus = Time.realtimeSinceStartup + 10;
                Log("LOADING state=" + App.state);
            }
            yield return null;
        }
        yield return new WaitForSecondsRealtime(5);
        Log("LOADED state=" + App.state + "; level=" + Game.currentLevel.name + "; renderers=" +
            Game.currentLevel.GetComponentsInChildren<MeshRenderer>(true).Length + "; rigidbodies=" +
            Game.currentLevel.GetComponentsInChildren<Rigidbody>(true).Length + "; colliders=" +
            Game.currentLevel.GetComponentsInChildren<Collider>(true).Length);
        if (Game.instance.workshopLevel != null) Log("METADATA id=" + Game.instance.workshopLevel.workshopId + "; hash=" + Game.instance.workshopLevel.hash);
        var camera = Camera.main;
        fixedCamera = camera;
        if (fixedCamera != null) { fixedPosition = fixedCamera.transform.position; fixedRotation = fixedCamera.transform.rotation; }
        if (Doorstop.Entrypoint.MapId != 3575850864)
        {
            string rig = Path.Combine(Doorstop.Entrypoint.Output, "camera-rig-" + Doorstop.Entrypoint.MapId + ".txt");
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            if (File.Exists(rig))
            {
                string[] values = File.ReadAllLines(rig);
                fixedPosition = new Vector3(float.Parse(values[0], culture), float.Parse(values[1], culture), float.Parse(values[2], culture));
                fixedRotation = new Quaternion(float.Parse(values[3], culture), float.Parse(values[4], culture), float.Parse(values[5], culture), float.Parse(values[6], culture));
            }
            else File.WriteAllLines(rig, new[] { fixedPosition.x.ToString("R", culture), fixedPosition.y.ToString("R", culture), fixedPosition.z.ToString("R", culture),
                fixedRotation.x.ToString("R", culture), fixedRotation.y.ToString("R", culture), fixedRotation.z.ToString("R", culture), fixedRotation.w.ToString("R", culture) });
            Log("CAMERA_RIG " + rig);
        }
        if (Headless)
        {
            previousCameraTarget = fixedCamera.targetTexture;
            previousCameraEnabled = fixedCamera.enabled;
            Log("RENDER_PATH headless " + (Doorstop.Entrypoint.AutoCamera ? "normal enabled camera" : "manual Camera.Render") + " to RenderTexture; no desktop FPS claim");
        }
        Camera.onPreCull += PinCamera;
        PinCamera(camera);
        Log("CAMERA " + (camera == null ? "none" : camera.name + "; pos=" + camera.transform.position + "; rot=" + camera.transform.eulerAngles));
        if (Doorstop.Entrypoint.EngineDiagnosis)
        {
            var diagnosis = DiagnoseEngine();
            while (diagnosis.MoveNext()) yield return diagnosis.Current;
            yield break;
        }
        var sample = Sample("PLAY", 10);
        while (sample.MoveNext()) yield return sample.Current;
    }

    private void PinCamera(Camera camera)
    {
        if (camera == null || camera != fixedCamera) return;
        if (Headless) renderedFrames++;
        if (Doorstop.Entrypoint.MapId != 3575850864)
        { camera.transform.position = fixedPosition; camera.transform.rotation = fixedRotation; return; }
        camera.transform.position = new Vector3(826.1f, 507.8f, 412.2f);
        camera.transform.rotation = Quaternion.Euler(10, 0, 0);
    }

    private void OnDestroy()
    {
        Camera.onPreCull -= PinCamera;
        if (Headless && fixedCamera != null) { fixedCamera.targetTexture = previousCameraTarget; fixedCamera.enabled = previousCameraEnabled; }
        if (headlessTarget != null) { headlessTarget.Release(); Destroy(headlessTarget); }
    }

    private void LateUpdate()
    {
        ReleaseDiagnosticCursor();
        if (!Headless || fixedCamera == null || !headlessRendering) return;
        if (headlessTarget == null || headlessTarget.width != diagnosticWidth || headlessTarget.height != diagnosticHeight)
        {
            if (headlessTarget != null) { headlessTarget.Release(); Destroy(headlessTarget); }
            headlessTarget = new RenderTexture(diagnosticWidth, diagnosticHeight, 24);
            headlessTarget.Create();
            fixedCamera.targetTexture = headlessTarget;
        }
        if (!Doorstop.Entrypoint.AutoCamera) fixedCamera.Render();
    }

    private void SetDiagnosticResolution(int width, int height)
    {
        diagnosticWidth = width; diagnosticHeight = height;
        if (!Headless) Screen.SetResolution(width, height, false);
    }

    private static void ReleaseDiagnosticCursor()
    {
        if (!Headless) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private IEnumerator DiagnoseEngine()
    {
        // A diagnostic ablation only. Never applied by the shipped mod.
        var names = new List<string>();
        UnityEngine.Profiling.Sampler.GetNames(names);
        names.Sort(StringComparer.Ordinal);
        Log("SAMPLERS count=" + names.Count + "; names=" + string.Join("|", names.ToArray()));
        yield return new WaitForSecondsRealtime(30);
        var sample = Sample("ENGINE_BASELINE", 8);
        while (sample.MoveNext()) yield return sample.Current;
        if (Doorstop.Entrypoint.ExpectedWorkers > 0)
        {
            yield return new WaitForSecondsRealtime(2);
            sample = Sample("ENGINE_REPEAT", 8);
            while (sample.MoveNext()) yield return sample.Current;
            yield break;
        }
        SetDiagnosticResolution(640, 360);
        yield return new WaitForSecondsRealtime(2);
        sample = Sample("ENGINE_LOW_RESOLUTION", 8);
        while (sample.MoveNext()) yield return sample.Current;
        SetDiagnosticResolution(1280, 720);
        yield return new WaitForSecondsRealtime(2);
        var cameras = Camera.allCameras;
        var states = new bool[cameras.Length];
        try
        {
            headlessRendering = false;
            for (int i = 0; i < cameras.Length; i++)
            {
                states[i] = cameras[i].enabled;
                Log("CAMERA_ABLATION " + cameras[i].name + "; enabled=" + states[i]);
                cameras[i].enabled = false;
            }
            yield return new WaitForSecondsRealtime(2);
            sample = Sample("ENGINE_CAMERAS_DISABLED_SIMULATION_RUNNING", 8);
            while (sample.MoveNext()) yield return sample.Current;
        }
        finally
        {
            for (int i = 0; i < cameras.Length; i++) if (cameras[i] != null) cameras[i].enabled = states[i];
            headlessRendering = true;
        }
        yield return new WaitForSecondsRealtime(2);
        sample = Sample("ENGINE_RESTORED", 8);
        while (sample.MoveNext()) yield return sample.Current;
    }

    private static void CheckEnginePreference()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        Type type = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.EngineScheduling", true);
        var enabled = type.GetField("Enabled", flags);
        var apply = type.GetMethod("ApplySetting", flags);
        string path = (string)type.GetField("Config", flags).GetValue(null);
        bool previous = (bool)enabled.GetValue(null);
        byte[] original = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            enabled.SetValue(null, false); apply.Invoke(null, null);
            Check(GetPrivateProfileInt("Performance", "OptimizeJobQueue", 17, path) == 0, "protected settings callback persists the original engine mode");
            enabled.SetValue(null, true); apply.Invoke(null, null);
            Check(GetPrivateProfileInt("Performance", "OptimizeJobQueue", 17, path) == 1, "protected settings callback persists optimized engine mode");
        }
        finally
        {
            enabled.SetValue(null, previous); apply.Invoke(null, null);
            WritePrivateProfileString(null, null, null, path);
            if (original == null) File.Delete(path); else File.WriteAllBytes(path, original);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Log("PASS " + message);
    }

    private void RestoreVideo()
    {
        if (!videoChanged) return;
        videoChanged = false;
        if (!Headless) Screen.SetResolution(previousWidth, previousHeight, previousFullscreen);
        QualitySettings.vSyncCount = previousVsync;
        Application.targetFrameRate = previousTarget;
    }

    private IEnumerator Sample(string phase, float seconds)
    {
        var frames = new List<float>();
        long rendered = renderedFrames;
        double cpu = MainCpuSeconds();
        var process = System.Diagnostics.Process.GetCurrentProcess();
        double processCpu = process.TotalProcessorTime.TotalSeconds;
        float started = Time.realtimeSinceStartup;
        float until = started + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            yield return null;
            frames.Add(Time.unscaledDeltaTime * 1000);
        }
        frames.Sort();
        double sum = 0;
        foreach (float ms in frames) sum += ms;
        float wall = Time.realtimeSinceStartup - started;
        Log(phase + " frames=" + frames.Count + "; meanMs=" + (sum / frames.Count).ToString("F3") +
            "; medianMs=" + frames[frames.Count / 2].ToString("F3") + "; p95Ms=" + frames[(int)(frames.Count * .95)].ToString("F3") +
            "; mainCores=" + ((MainCpuSeconds() - cpu) / wall).ToString("F3") +
            "; processCores=" + ((process.TotalProcessorTime.TotalSeconds - processCpu) / wall).ToString("F3") +
            "; renderedFrames=" + (renderedFrames - rendered));
        if (Headless && headlessRendering && fixedCamera != null && renderedFrames == rendered)
            throw new InvalidOperationException("Headless sampling did not render any frames.");
        process.Dispose();
    }
}
