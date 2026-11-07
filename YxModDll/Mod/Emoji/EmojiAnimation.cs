using System;
using System.Reflection;
using UnityEngine;

namespace YxModDll.Mod.Emoji
{
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class EmojiAnimation : IDisposable
    {
        private readonly GifDecoder decoder;
        private readonly byte[] rgba;
        internal readonly Texture2D Texture;
        private int frame, loops;
        private float nextFrame;
        private bool stopped;
        internal EmojiAnimation(byte[] data, int maxSize = 512)
        {
            decoder = new GifDecoder(data, true, maxSize);
            try
            {
                rgba = new byte[decoder.Pixels.Length];
                Texture = new Texture2D(decoder.Width, decoder.Height, TextureFormat.RGBA32, false, false);
                Texture.filterMode = FilterMode.Bilinear;
                UploadFrame(); nextFrame = Time.unscaledTime + decoder.Delays[0];
            }
            catch { Dispose(); throw; }
        }
        internal void Update()
        {
            float now = Time.unscaledTime;
            if (stopped || decoder.FrameCount < 2 || now < nextFrame) return;
            // Decode sequentially: GDI+ composes transparency and disposal against previous frames.
            // Limit catch-up work after a paused/hidden application.
            int advanced = 0;
            while (now >= nextFrame && advanced++ < 5)
            {
                if (frame + 1 == decoder.FrameCount)
                {
                    if (decoder.LoopCount != 0 && ++loops > decoder.LoopCount) { stopped = true; break; }
                    frame = 0;
                }
                else frame++;
                decoder.ReadFrame(frame); nextFrame += decoder.Delays[frame];
            }
            if (now >= nextFrame) nextFrame = now + decoder.Delays[frame];
            UploadFrame();
        }
        internal void Resume() { if (!stopped) nextFrame = Time.unscaledTime + decoder.Delays[frame]; }
        private void UploadFrame()
        { UrlImage.CopyBgraToRgba(decoder.Pixels, rgba); Texture.LoadRawTextureData(rgba); Texture.Apply(false, false); }
        public void Dispose() { if (Texture != null) UnityEngine.Object.Destroy(Texture); if (decoder != null) decoder.Dispose(); }
    }
}
