using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

namespace YxModDll.Mod
{
    internal sealed class MapAudioRouter : MonoBehaviour
    {
        private AudioMixer mixer;
        private AudioMixerGroup effects;
        private float nextScan;
        private readonly Dictionary<VideoPlayer, List<DirectTrack>> directVideos = new Dictionary<VideoPlayer, List<DirectTrack>>();
        private readonly List<VideoPlayer> removedVideos = new List<VideoPlayer>();

        private sealed class DirectTrack
        {
            internal float Original;
            internal float Applied;

            internal float Scale(float current, float gain)
            {
                // 地图仍可调整自身音量；只在读回值是上次结果时沿用原值，避免逐帧相乘。
                if (current != Applied) Original = current;
                Applied = Original * gain;
                return Applied;
            }

            internal DirectTrack(float volume) { Original = Applied = volume; }
        }

        private void OnEnable() { SceneManager.sceneLoaded += SceneLoaded; }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            foreach (var entry in directVideos)
            {
                VideoPlayer video = entry.Key;
                if (video == null || video.audioOutputMode != VideoAudioOutputMode.Direct || !video.canSetDirectAudioVolume) continue;
                int count = Mathf.Min(entry.Value.Count, Mathf.Min(video.audioTrackCount, video.controlledAudioTrackCount));
                for (ushort i = 0; i < count; i++)
                    if (video.GetDirectAudioVolume(i) == entry.Value[i].Applied)
                        video.SetDirectAudioVolume(i, entry.Value[i].Original);
            }
            directVideos.Clear();
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode) { nextScan = 0f; }

        private static bool IsSceneObject(Component component)
        {
            Scene scene = component.gameObject.scene;
            return scene.IsValid() && scene.isLoaded;
        }

        private void Refresh()
        {
            nextScan = Time.unscaledTime + 1f;
            if (effects == null || effects.audioMixer != mixer)
            {
                effects = null;
                foreach (AudioMixerGroup group in mixer.FindMatchingGroups("Effects"))
                    if (group.name == "Effects") { effects = group; break; }
            }
            if (effects != null)
            {
                foreach (AudioSource source in Resources.FindObjectsOfTypeAll<AudioSource>())
                {
                    if (source == null || !IsSceneObject(source)) continue;
                    AudioMixerGroup group = source.outputAudioMixerGroup;
                    if (group != null && group.audioMixer == mixer) continue;
                    // 与原版一致，优先保留同名分类；未知分类按地图音效处理。
                    AudioMixerGroup target = effects;
                    if (group != null)
                        foreach (AudioMixerGroup candidate in mixer.FindMatchingGroups(group.name))
                            if (candidate.name == group.name) { target = candidate; break; }
                    source.outputAudioMixerGroup = target;
                }
            }
            foreach (VideoPlayer video in Resources.FindObjectsOfTypeAll<VideoPlayer>())
                if (video != null && IsSceneObject(video) && video.audioOutputMode == VideoAudioOutputMode.Direct
                    && !directVideos.ContainsKey(video)) directVideos.Add(video, new List<DirectTrack>());
        }

        private void LateUpdate()
        {
            GameAudio audio = GameAudio.instance;
            if (audio == null || audio.mainMixer == null) return;
            if (mixer != audio.mainMixer) { mixer = audio.mainMixer; nextScan = 0f; }
            if (Time.unscaledTime >= nextScan) Refresh();
            if (!mixer.GetFloat("MasterVolume", out float decibels)) return;
            // Direct 视频绕过混音器；使用同一分贝曲线，零音量明确静音。
            float gain = Options.audioMaster <= 0 ? 0f : Mathf.Clamp01(Mathf.Pow(10f, decibels / 20f));
            removedVideos.Clear();
            foreach (var entry in directVideos)
            {
                VideoPlayer video = entry.Key;
                if (video == null || !IsSceneObject(video))
                { removedVideos.Add(video); continue; }
                if (video.audioOutputMode != VideoAudioOutputMode.Direct || !video.canSetDirectAudioVolume) continue;
                int count = Mathf.Min(video.audioTrackCount, video.controlledAudioTrackCount);
                List<DirectTrack> tracks = entry.Value;
                for (ushort i = 0; i < count; i++)
                {
                    float current = video.GetDirectAudioVolume(i);
                    if (i == tracks.Count) tracks.Add(new DirectTrack(current));
                    float volume = tracks[i].Scale(current, gain);
                    if (current != volume) video.SetDirectAudioVolume(i, volume);
                }
            }
            foreach (VideoPlayer video in removedVideos) directVideos.Remove(video);
        }
    }
}
