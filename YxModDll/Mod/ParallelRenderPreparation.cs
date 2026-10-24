using System;
using System.Reflection;
using System.Threading;
using Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace YxModDll.Mod
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class ParallelRenderPreparation : MonoBehaviour
    {
        private const string Preference = "ParallelRenderPreparation";
        internal static bool Enabled;
        private static ParallelRenderPreparation instance;
        private static int validation;
        private static Exception validationError;
        private bool validationReported;
        private NativeEngineCopies copies;
        private Transform level;
        private bool attempted;
        private float nextCheck;

        private void Awake()
        {
            instance = this;
            Enabled = PlayerPrefs.GetInt(Preference, 1) != 0;
            if (Enabled) BeginValidation();
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }
        private static void BeginValidation()
        {
            if (Interlocked.CompareExchange(ref validation, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(state =>
            {
                try { NativeEngineCopies.ValidateEngine(); Interlocked.Exchange(ref validation, 2); }
                catch (Exception error) { validationError = error; Interlocked.Exchange(ref validation, 3); }
            });
        }
        internal static void ApplySetting()
        {
            PlayerPrefs.SetInt(Preference, Enabled ? 1 : 0);
            if (instance != null) instance.ResetLevel();
        }
        private void Update()
        {
            if (!Enabled) { Release(); return; }
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + .5f;
            BeginValidation();
            int ready = Interlocked.CompareExchange(ref validation, 0, 0);
            if (ready != 2)
            {
                if (ready == 3 && !validationReported)
                {
                    validationReported = true;
                    Debug.LogWarning("[YxMod] 当前引擎沿用原渲染准备：" + validationError.Message);
                }
                return;
            }
            Transform current = Game.currentLevel == null ? null : Game.currentLevel.transform;
            if (current != level) { ResetLevel(); level = current; }
            if (copies != null && copies.Failure != null)
            {
                Debug.LogError("[YxMod] 并行渲染准备失败，已恢复原路径：" + copies.Failure);
                Release();
            }
            if (copies != null && copies.HasLargeCopies && copies.WorkerCount == 0)
            {
                try
                {
                    copies.StartWorkers();
                    Debug.Log("[YxMod] 大型渲染数据已启用并行准备，后台线程：" + copies.WorkerCount);
                }
                catch (Exception error)
                {
                    Debug.LogError("[YxMod] 无法启动渲染准备线程，已恢复原路径：" + error);
                    Release();
                }
            }
            if (attempted || level == null || SystemInfo.processorCount < 4) return;
            if (App.state != AppSate.PlayLevel && App.state != AppSate.ServerPlayLevel && App.state != AppSate.ClientPlayLevel) return;
            attempted = true;
            // Observe actual native buffer sizes. No scene scan, workshop ID,
            // object names, vegetation assumptions or additional idle workers.
            try
            {
                copies = new NativeEngineCopies(SystemInfo.processorCount, true) { ParallelEnabled = true };
            }
            catch (NotSupportedException error) { Debug.LogWarning("[YxMod] 当前引擎沿用原渲染准备：" + error.Message); }
        }
        private void Release()
        {
            if (copies == null) return;
            copies.Dispose(); copies = null;
        }
        private void ResetLevel() { Release(); level = null; attempted = false; nextCheck = 0; }
        private void OnSceneUnloaded(Scene scene) { if (level == null || level.gameObject.scene == scene) ResetLevel(); }
        private void OnDisable() { ResetLevel(); }
        private void OnDestroy()
        {
            SceneManager.sceneUnloaded -= OnSceneUnloaded; ResetLevel();
            if (instance == this) instance = null;
        }
    }
}
