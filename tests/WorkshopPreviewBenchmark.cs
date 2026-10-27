using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

// Measures the production local decoder and cache, with only the capacity changed
// in isolated copies. Steam install-directory lookup and network requests are excluded.
public static class WorkshopPreviewBenchmark
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const int VisibleCount = 8;
    static string output;

    sealed class Policy
    {
        public string Name;
        public Type UI;
        public IDictionary Cache;
        public MethodInfo Load, Store, Get, Release;
        public Type IdType;
        public bool ClearOnClose;
        public int LoadsPerFrame;

        public Policy(string runtime, string assemblyName, string name, bool clearOnClose, int loadsPerFrame)
        {
            Name = name; ClearOnClose = clearOnClose; LoadsPerFrame = loadsPerFrame;
            UI = Assembly.LoadFrom(Path.Combine(runtime, assemblyName + ".dll")).GetType("YxModDll.Mod.UI_WorkShop", true);
            Cache = (IDictionary)UI.GetField("previewTextureCache", Static).GetValue(null);
            Load = UI.GetMethod("LoadLocalPreview", Static);
            Store = UI.GetMethod("CachePreview", Static);
            Get = UI.GetMethod("GetOrRequestPreviewTexture", Static);
            Release = UI.GetMethod("ReleaseRuntimeResources", Static);
            IdType = Get.GetParameters()[0].ParameterType;
        }
        public object Id(int index) { return Activator.CreateInstance(IdType, new object[] { (ulong)(index + 1) }); }
        public void Close(bool all) { Release.Invoke(null, new object[] { all }); }
    }

    [Serializable]
    sealed class Sample
    {
        public string policy, phase;
        public int trial, dataset, loads, hits, views, peakCached, endCached;
        public double workMs, readyMs, peakEstimatedTextureMiB, endEstimatedTextureMiB, maxFrameWorkMs, p95FrameWorkMs;
        [NonSerialized] public List<double> frameWork = new List<double>();
    }

    // This release Unity player reports zero through Profiler.GetRuntimeMemorySizeLong.
    // Estimate RGBA32 GPU storage from actual decoded dimensions; exclude driver overhead,
    // temporary render targets and full-size source textures pending destruction.
    static double TextureEstimateMiB(Policy policy)
    {
        long bytes = 0;
        foreach (Texture2D texture in policy.Cache.Values)
            if (texture != null) bytes += (long)texture.width * texture.height * 4;
        return bytes / 1048576.0;
    }

    static IEnumerator View(Policy policy, string[] folders, int first, Sample sample)
    {
        Stopwatch ready = Stopwatch.StartNew();
        int batchLoads = 0;
        double batchWork = 0;
        int last = Math.Min(first + VisibleCount, folders.Length);
        for (int index = first; index < last; index++)
        {
            object id = policy.Id(index);
            Stopwatch work = Stopwatch.StartNew();
            Texture2D texture;
            bool loaded = !policy.Cache.Contains(id);
            if (loaded)
            {
                texture = (Texture2D)policy.Load.Invoke(null, new object[] { folders[index] });
                if (texture == null) throw new Exception("Cannot decode " + folders[index]);
                policy.Store.Invoke(null, new object[] { id, texture });
                sample.loads++; batchLoads++;
            }
            else
            {
                texture = (Texture2D)policy.Get.Invoke(null, new[] { id });
                if (texture == null) throw new Exception("Cache hit lost its texture");
                sample.hits++;
            }
            work.Stop();
            sample.workMs += work.Elapsed.TotalMilliseconds;
            batchWork += work.Elapsed.TotalMilliseconds;
            if (policy.LoadsPerFrame > 0 && batchLoads >= policy.LoadsPerFrame && index + 1 < last)
            {
                sample.frameWork.Add(batchWork);
                float idleSeconds = Mathf.Max(0f, 1f / 60f - (float)(batchWork / 1000.0));
                batchWork = 0; batchLoads = 0;
                // Batchmode ignores targetFrameRate. Model the unused part of a 60 Hz
                // frame explicitly, while allowing slow decoding frames to overrun it.
                yield return new WaitForSecondsRealtime(idleSeconds);
            }
        }
        ready.Stop();
        sample.readyMs += ready.Elapsed.TotalMilliseconds;
        sample.frameWork.Add(batchWork);
        sample.views++;
        sample.peakCached = Math.Max(sample.peakCached, policy.Cache.Count);
        sample.peakEstimatedTextureMiB = Math.Max(sample.peakEstimatedTextureMiB, TextureEstimateMiB(policy));
        yield return null; // Let Unity finish deferred texture destruction between viewports.
    }

    static void Save(Policy policy, Sample sample)
    {
        sample.endCached = policy.Cache.Count;
        sample.endEstimatedTextureMiB = TextureEstimateMiB(policy);
        double[] frames = sample.frameWork.OrderBy(x => x).ToArray();
        sample.maxFrameWorkMs = frames.Length == 0 ? 0 : frames[frames.Length - 1];
        sample.p95FrameWorkMs = frames.Length == 0 ? 0 : frames[(int)Math.Ceiling(frames.Length * 0.95) - 1];
        File.AppendAllText(Path.Combine(output, "benchmark.jsonl"), JsonUtility.ToJson(sample) + "\n");
        File.AppendAllText(Path.Combine(output, "progress.txt"), sample.trial + " " + sample.policy + " " + sample.phase + " loads=" + sample.loads + "\n");
    }

    static Sample NewSample(Policy policy, string phase, int trial, int count)
    { return new Sample { policy = policy.Name, phase = phase, trial = trial, dataset = count }; }

    static IEnumerator Trial(Policy policy, string[] folders, int trial)
    {
        policy.Close(true);
        yield return null;
        Sample first = NewSample(policy, "first_open", trial, folders.Length);
        yield return View(policy, folders, 0, first);
        Save(policy, first);

        Sample reopen = NewSample(policy, "reopen_5", trial, folders.Length);
        for (int cycle = 0; cycle < 5; cycle++)
        {
            policy.Close(policy.ClearOnClose);
            yield return null;
            yield return View(policy, folders, 0, reopen);
        }
        Save(policy, reopen);

        Sample browse = NewSample(policy, "browse_all", trial, folders.Length);
        for (int firstIndex = 0; firstIndex < folders.Length; firstIndex += VisibleCount)
            yield return View(policy, folders, firstIndex, browse);
        Save(policy, browse);

        Sample back = NewSample(policy, "browse_back", trial, folders.Length);
        int lastPage = ((folders.Length - 1) / VisibleCount) * VisibleCount;
        for (int firstIndex = lastPage; firstIndex >= 0; firstIndex -= VisibleCount)
            yield return View(policy, folders, firstIndex, back);
        Save(policy, back);
        policy.Close(policy.ClearOnClose);
        Sample closed = NewSample(policy, "closed", trial, folders.Length);
        Save(policy, closed);
        policy.Close(true);
        yield return null;
        yield return null;
    }

    public static IEnumerator Run(string runtime)
    {
        output = Path.GetFullPath(Path.Combine(runtime, ".."));
        string[] folders = File.ReadAllLines(Path.Combine(runtime, "benchmark-folders.txt")).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
        if (folders.Length < VisibleCount) throw new Exception("Not enough installed map thumbnails");
        var policies = new[] {
            new Policy(runtime, "WorkshopPreviewTarget", "keep128", false, 0),
            new Policy(runtime, "WorkshopPreviewTarget16", "keep16", false, 0),
            new Policy(runtime, "WorkshopPreviewTarget8", "clear8", true, 0),
            new Policy(runtime, "WorkshopPreviewTarget", "keep128_batch2", false, 2)
        };
        // Warm decoding, shader creation and filesystem cache equally for all policies.
        foreach (string folder in folders)
        {
            Texture2D texture = (Texture2D)policies[0].Load.Invoke(null, new object[] { folder });
            if (texture == null) throw new Exception("Cannot decode fixture " + folder);
            UnityEngine.Object.Destroy(texture);
            yield return null;
        }
        for (int trial = 0; trial < 3; trial++)
            for (int offset = 0; offset < policies.Length; offset++)
                yield return Trial(policies[(trial + offset) % policies.Length], folders, trial);
        File.WriteAllText(Path.Combine(output, "results.txt"), "DONE Unity=" + Application.unityVersion + "; local maps=" + folders.Length + "; trials=3; visible=8; warm filesystem; no network; RGBA32 memory estimate; 60Hz batch pacing\n");
    }
}
