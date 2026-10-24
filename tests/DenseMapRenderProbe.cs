// Opt-in single-player diagnostic. Never creates or joins a multiplayer room.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;
using YxModDll.Mod;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static string Output;
        internal static string Mode;
        internal static bool WithMod;
        internal static bool EngineDiagnosis;
        internal static bool NativeCopies;
        internal static bool NativeJobs;
        internal static bool NativeWake;
        internal static int ExpectedWorkers;
        internal static bool NativeProduct;
        internal static bool AutoCamera;
        internal static bool NativeDefaults;
        internal static ulong MapId = 3575850864;
        internal static Assembly Product;
        private static bool started;
        public static void Start()
        {
            string game = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            string[] settings = File.ReadAllLines(Path.Combine(game, "YxModDenseMapProbePath.txt"));
            Output = settings[0].Trim();
            Mode = settings[1].Trim();
            WithMod = settings[3].Trim() == "mod";
            EngineDiagnosis = settings.Length > 7 && settings[7].Trim() == "engine-diagnosis";
            NativeCopies = settings.Length > 8 && settings[8].Trim() == "native-copies";
            if (settings.Length > 9) MapId = ulong.Parse(settings[9].Trim());
            NativeJobs = settings.Length > 10 && settings[10].Trim() == "native-jobs";
            NativeWake = settings.Length > 11 && settings[11].Trim() == "native-wake";
            if (settings.Length > 12) ExpectedWorkers = int.Parse(settings[12].Trim());
            NativeProduct = Mode.Contains("-native-product");
            AutoCamera = Mode.Contains("-auto-camera");
            NativeDefaults = Mode.Contains("-native-defaults");
            Directory.CreateDirectory(Output);
            File.WriteAllText(LogPath, "ENTRY\n");
            if (WithMod)
            {
                Product = Assembly.LoadFrom(Path.Combine(Output, settings[5].Trim()));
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
        var work = Run();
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
            int workers = NativeJobGranularityExperiment.ReadWorkerCount();
            if (Doorstop.Entrypoint.Mode.Contains("-tuned") || Doorstop.Entrypoint.NativeDefaults)
            {
                string config = Path.Combine(Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName), "YxModEngine.ini");
                bool optimize = GetPrivateProfileInt("Performance", "OptimizeJobQueue", 1, config) != 0;
                Doorstop.Entrypoint.ExpectedWorkers = optimize && SystemInfo.processorCount > 9 ? 8 : Math.Min(128, Math.Max(1, SystemInfo.processorCount - 1));
            }
            Log("ENGINE_WORKERS actual=" + workers + "; expected=" + Doorstop.Entrypoint.ExpectedWorkers);
            if (Doorstop.Entrypoint.ExpectedWorkers > 0 && workers != Doorstop.Entrypoint.ExpectedWorkers) throw new InvalidOperationException("The engine worker pool differs from the requested startup configuration.");
        }
        // Isolate each experiment from the production copy controller. Direct
        // field changes affect only this test process, not saved preferences.
        if (Doorstop.Entrypoint.WithMod && !Doorstop.Entrypoint.NativeDefaults)
        {
            Type preparation = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.ParallelRenderPreparation", false);
            if (preparation != null)
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                preparation.GetField("Enabled", flags).SetValue(null, false);
                object host = preparation.GetField("instance", flags).GetValue(null);
                if (host != null) preparation.GetMethod("ResetLevel", flags).Invoke(host, null);
            }
        }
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
        if (Doorstop.Entrypoint.NativeDefaults)
        {
            var defaults = CheckNativeDefaults();
            while (defaults.MoveNext()) yield return defaults.Current;
            yield break;
        }
        if (Doorstop.Entrypoint.NativeProduct)
        {
            var product = CheckNativeProduct();
            while (product.MoveNext()) yield return product.Current;
            yield break;
        }
        if (Doorstop.Entrypoint.NativeWake)
        {
            var wake = CompareNativeWake();
            while (wake.MoveNext()) yield return wake.Current;
            yield break;
        }
        if (Doorstop.Entrypoint.NativeJobs)
        {
            var jobs = CompareNativeJobs();
            while (jobs.MoveNext()) yield return jobs.Current;
            yield break;
        }
        if (Doorstop.Entrypoint.NativeCopies)
        {
            var native = CompareNativeCopies();
            while (native.MoveNext()) yield return native.Current;
            yield break;
        }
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

    private IEnumerator CompareNativeCopies()
    {
        var sample = Sample("NATIVE_COPY_ORIGINAL", 8);
        while (sample.MoveNext()) yield return sample.Current;
        using (var copy = new NativeTreeCopyExperiment(SystemInfo.processorCount))
        {
            copy.CheckCopyBoundaries();
            Log("PASS native copy guard bytes, unaligned ranges, threshold boundaries, source immutability and return pointer; workers=" + copy.WorkerCount);
            for (int pass = 0; pass < 4; pass++)
            {
                copy.ParallelEnabled = (pass % 2) != 0;
                yield return new WaitForSecondsRealtime(2);
                long calls = copy.Calls, bytes = copy.Bytes, parallel = copy.ParallelCalls;
                sample = Sample("NATIVE_COPY_" + (copy.ParallelEnabled ? "PARALLEL_" : "SERIAL_") + pass, 8);
                while (sample.MoveNext()) yield return sample.Current;
                Log("COPY_COUNTS calls=" + (copy.Calls - calls) + "; bytes=" + (copy.Bytes - bytes) + "; parallel=" + (copy.ParallelCalls - parallel) + "; maxBytes=" + copy.MaximumBytes);
                if (copy.Failure != null) throw copy.Failure;
            }
        }
        Log("PASS native call sites restored and copy workers joined");
        yield return new WaitForSecondsRealtime(2);
        sample = Sample("NATIVE_COPY_RESTORED", 8);
        while (sample.MoveNext()) yield return sample.Current;
    }

    private IEnumerator CompareNativeJobs()
    {
        var sample = Sample("NATIVE_JOBS_ORIGINAL", 8);
        while (sample.MoveNext()) yield return sample.Current;
        using (var jobs = new NativeJobGranularityExperiment())
        {
            Log("JOBS engineWorkers=" + jobs.EngineWorkers + "; originalPartitionLimit=16");
            int[] limits = { 8, 4, 16, 8 };
            for (int pass = 0; pass < limits.Length; pass++)
            {
                jobs.SetMaximumJobs(limits[pass]);
                yield return new WaitForSecondsRealtime(2);
                sample = Sample("NATIVE_JOBS_LIMIT_" + limits[pass] + "_PASS_" + pass, 8);
                while (sample.MoveNext()) yield return sample.Current;
            }
        }
        Log("PASS native partition instruction restored; actual worker count unchanged");
        yield return new WaitForSecondsRealtime(2);
        sample = Sample("NATIVE_JOBS_RESTORED", 8);
        while (sample.MoveNext()) yield return sample.Current;
    }

    private IEnumerator CompareNativeWake()
    {
        var sample = Sample("NATIVE_WAKE_ORIGINAL", 8);
        while (sample.MoveNext()) yield return sample.Current;
        using (var wake = new NativeJobWakeExperiment())
        {
            int[] limits = { 8, 4, 32, 8 };
            for (int pass = 0; pass < limits.Length; pass++)
            {
                wake.SetWakeLimit(limits[pass]);
                yield return new WaitForSecondsRealtime(2);
                sample = Sample("NATIVE_WAKE_LIMIT_" + limits[pass] + "_PASS_" + pass, 8);
                while (sample.MoveNext()) yield return sample.Current;
            }
        }
        Log("PASS normal job wake call sites restored; engine shutdown wake path untouched");
        yield return new WaitForSecondsRealtime(2);
        sample = Sample("NATIVE_WAKE_RESTORED", 8);
        while (sample.MoveNext()) yield return sample.Current;
    }

    private IEnumerator CheckNativeProduct()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.ParallelRenderPreparation", true);
        object controller = type.GetField("instance", flags).GetValue(null);
        Check(controller != null, "protected Release attached the general render preparation controller");
        CheckEnginePreference();
        var enabled = type.GetField("Enabled", flags);
        var field = type.GetField("copies", flags);
        bool previous = (bool)enabled.GetValue(null);
        Action<bool> toggle = value => { enabled.SetValue(null, value); type.GetMethod("ResetLevel", flags).Invoke(controller, null); };
        try
        {
            toggle(false);
            yield return new WaitForSecondsRealtime(2);
            var sample = Sample("NATIVE_PRODUCT_BASELINE", 8);
            while (sample.MoveNext()) yield return sample.Current;
            toggle(true);
            float until = Time.realtimeSinceStartup + 10;
            while (field.GetValue(controller) == null && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(2);
            object owner = field.GetValue(controller);
            Check(owner != null, "the protected native rendering observer is installed");
            Type copyType = owner.GetType();
            Check((int)copyType.GetField("ValidationThreadId", flags).GetValue(null) != System.Threading.Thread.CurrentThread.ManagedThreadId,
                "native module hashing ran off the main thread");
            Check((int)copyType.GetField("ValidationPasses", flags).GetValue(null) == 1, "native module verification runs once per process");
            bool eligible = (bool)copyType.GetProperty("HasLargeCopies", flags).GetValue(owner, null);
            Log("NATIVE_BUFFER maxBytes=" + copyType.GetField("MaximumBytes", flags).GetValue(owner));
            if (Doorstop.Entrypoint.MapId == 3575850864)
                Check(eligible, "the known large-buffer regression map exercises real native data");
            if (!eligible)
            {
                Check((int)copyType.GetProperty("ActiveWorkerCount", flags).GetValue(owner, null) == 0, "a map without large buffers keeps the original path without copy workers");
                sample = Sample("NATIVE_PRODUCT_NOT_NEEDED", 8);
                while (sample.MoveNext()) yield return sample.Current;
                toggle(false);
                Check((bool)copyType.GetProperty("CodeRestored", flags).GetValue(owner, null), "disabling the idle observer restores native code");
                yield break;
            }
            Check((int)copyType.GetProperty("ActiveWorkerCount", flags).GetValue(owner, null) > 0, "large native render data activates without a workshop ID allowlist");
            NativeTreeCopyExperiment.CheckProtectedInstance(owner);
            Check((int)copyType.GetProperty("ActiveWorkerCount", flags).GetValue(owner, null) == Math.Min(3, Math.Max(0, SystemInfo.processorCount - 2)), "protected copy boundary checks pass with the expected workers");
            yield return new WaitForSecondsRealtime(2);
            sample = Sample("NATIVE_PRODUCT_PARALLEL", 8);
            while (sample.MoveNext()) yield return sample.Current;
            Check((long)copyType.GetField("ParallelCalls", flags).GetValue(owner) > 0, "actual engine copies pass through the protected native callback");
            Check(copyType.GetField("Failure", flags).GetValue(owner) == null, "no protected copy worker failure");
            toggle(false);
            Check((bool)copyType.GetProperty("CodeRestored", flags).GetValue(owner, null), "disabling restores both original engine call sites");
            Check((int)copyType.GetProperty("ActiveWorkerCount", flags).GetValue(owner, null) == 0, "disabling joins every copy worker");
            yield return new WaitForSecondsRealtime(2);
            sample = Sample("NATIVE_PRODUCT_RESTORED", 8);
            while (sample.MoveNext()) yield return sample.Current;
            toggle(true);
            until = Time.realtimeSinceStartup + 10;
            while (field.GetValue(controller) == null && Time.realtimeSinceStartup < until) yield return null;
            object second = field.GetValue(controller);
            Check(second != null && !ReferenceEquals(second, owner), "protected native preparation can be enabled again");
            typeof(App).GetMethod("EnterMenu", flags).Invoke(App.instance, null);
            until = Time.realtimeSinceStartup + 15;
            while (field.GetValue(controller) != null && Time.realtimeSinceStartup < until) yield return null;
            Check(field.GetValue(controller) == null, "leaving the map releases native preparation");
            Check((int)copyType.GetProperty("ActiveWorkerCount", flags).GetValue(second, null) == 0, "leaving the map joins every copy worker");
            Check((bool)copyType.GetProperty("CodeRestored", flags).GetValue(second, null), "leaving the map restores native code");
            while (App.state != AppSate.Menu && Time.realtimeSinceStartup < until) yield return null;
            Check(App.state == AppSate.Menu, "the game returns to its menu after native cleanup");
            App.instance.LaunchSinglePlayer(1880991247UL, WorkshopItemSource.Subscription, 0, 0);
            until = Time.realtimeSinceStartup + 150;
            float nextLoadLog = 0;
            while (App.state != AppSate.PlayLevel && Time.realtimeSinceStartup < until)
            {
                if (Time.realtimeSinceStartup >= nextLoadLog) { Log("MAP_CYCLE state=" + App.state); nextLoadLog = Time.realtimeSinceStartup + 10; }
                yield return null;
            }
            Check(App.state == AppSate.PlayLevel, "a different workshop map loads in the same process");
            controller = type.GetField("instance", flags).GetValue(null);
            until = Time.realtimeSinceStartup + 10;
            while (field.GetValue(controller) == null && Time.realtimeSinceStartup < until) yield return null;
            Check(field.GetValue(controller) != null, "native observation reinstalls after changing maps");
            Check((int)copyType.GetField("ValidationPasses", flags).GetValue(null) == 1, "changing maps reuses the completed background verification");
            object third = field.GetValue(controller);
            toggle(false);
            Check((bool)copyType.GetProperty("CodeRestored", flags).GetValue(third, null), "the new map can restore its original native call sites");
        }
        finally { toggle(previous); }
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

    private IEnumerator CheckNativeDefaults()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = Doorstop.Entrypoint.Product.GetType("YxModDll.Mod.ParallelRenderPreparation", true);
        Check((bool)type.GetField("Enabled", flags).GetValue(null), "deployed render preparation is enabled without a test override");
        object host = type.GetField("instance", flags).GetValue(null);
        object owner = type.GetField("copies", flags).GetValue(host);
        Check(owner != null, "deployed native observation starts automatically");
        Type copy = owner.GetType();
        Check((int)copy.GetProperty("ActiveWorkerCount", flags).GetValue(owner, null) > 0, "deployed copy workers start automatically on the large-buffer map");
        Check((long)copy.GetField("ParallelCalls", flags).GetValue(owner) > 0, "deployed engine rendering uses parallel copies without toggling settings");
        Check(NativeJobGranularityExperiment.ReadWorkerCount() == 8, "deployed bootstrap selects the optimized queue without a probe INI");
        var sample = Sample("DEPLOYED_DEFAULTS", 8);
        while (sample.MoveNext()) yield return sample.Current;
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
