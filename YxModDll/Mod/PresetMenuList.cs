using HumanAPI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Button = UnityEngine.UI.Button;
using YxModDll.Mod.Emoji;

namespace YxModDll.Mod
{
    // 原生 ListView 保留逻辑索引和轮播导航，只创建视口附近的卡片。
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    public sealed class PresetMenuList : MonoBehaviour
    {
        private const float ModelIdleDelay = 0.4f;
        private const int ConcurrentImages = 2;
        private const int PreviewSize = 256;
        private const int PreviewLimit = 48;
        private ListView list;
        private IList data;
        private List<Button> buttons;
        private RectTransform viewport, content;
        private HorizontalLayoutGroup layout;
        private ContentSizeFitter fitter;
        private bool layoutEnabled, fitterEnabled;
        private float width, step, idleAfter;
        private Vector2 previousPosition;
        private int startIndex, first, end;
        private readonly Dictionary<int, CustomizationPresetMenuItem> live = new Dictionary<int, CustomizationPresetMenuItem>();
        private readonly Stack<CustomizationPresetMenuItem> pool = new Stack<CustomizationPresetMenuItem>();
        private readonly List<int> recycle = new List<int>();
        private Action<ListViewItem> onSelect;
        private int pendingSelection = -1;
        private readonly List<Preview> previews = new List<Preview>();
        private readonly List<ImageJob> imageJobs = new List<ImageJob>();

        private sealed class Preview
        {
            public RagdollPresetMetadata Preset;
            public RenderTexture Texture;
        }

        private sealed class ImageJob
        {
            public RagdollPresetMetadata Preset;
            public Task<DecodedImage> Work;
        }

        private sealed class DecodedImage
        {
            public int Width, Height;
            public byte[] Pixels, NativeBytes;
            public string Error;
        }

        internal bool IsBound => data != null;

        internal void Bind(ListView owner, IList items, List<Button> slots, int screenItems)
        {
            list = owner; data = items; buttons = slots;
            viewport = (RectTransform)owner.transform;
            content = (RectTransform)owner.itemContainer.transform;
            layout = content.GetComponent<HorizontalLayoutGroup>();
            fitter = content.GetComponent<ContentSizeFitter>();
            layoutEnabled = layout.enabled;
            fitterEnabled = fitter != null && fitter.enabled;
            layout.enabled = false;
            if (fitter != null) fitter.enabled = false;
            // 卡片变化只重建列表自己的 Canvas，不牵连整个原生菜单。
            if (owner.GetComponent<Canvas>() == null)
            {
                Canvas parentCanvas = owner.GetComponentInParent<Canvas>();
                GraphicRaycaster parentRaycaster = owner.GetComponentInParent<GraphicRaycaster>();
                Canvas canvas = owner.gameObject.AddComponent<Canvas>();
                if (parentCanvas != null) canvas.additionalShaderChannels = parentCanvas.additionalShaderChannels;
                if (owner.GetComponent<GraphicRaycaster>() == null)
                {
                    GraphicRaycaster raycaster = owner.gameObject.AddComponent<GraphicRaycaster>();
                    if (parentRaycaster != null)
                    {
                        raycaster.ignoreReversedGraphics = parentRaycaster.ignoreReversedGraphics;
                        raycaster.blockingObjects = parentRaycaster.blockingObjects;
                    }
                }
            }
            width = owner.itemTemplate.GetComponent<LayoutElement>().preferredWidth;
            step = width + owner.itemSpacing;
            startIndex = items.Count > screenItems ? Math.Max(items.Count - screenItems, 0) : 0;
            int count = items.Count > screenItems ? items.Count + screenItems : items.Count;
            for (int i = 0; i < count; i++) buttons.Add(null);
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                Mathf.Max(viewport.rect.width, count * step - owner.itemSpacing + layout.padding.horizontal));
            previousPosition = content.anchoredPosition;
            idleAfter = Time.unscaledTime + ModelIdleDelay;
            onSelect = list.onSelect;
            list.onSelect = QueueSelection;
            UpdateVisible();
        }

        internal Button EnsureSlot(int index)
        {
            if (index < 0 || index >= buttons.Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (buttons[index] != null) return buttons[index];
            CustomizationPresetMenuItem item = pool.Count != 0 ? pool.Pop()
                : Instantiate(list.itemTemplate.gameObject, content, false).GetComponent<CustomizationPresetMenuItem>();
            RectTransform rect = (RectTransform)item.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, Mathf.Max(1f, viewport.rect.height - layout.padding.vertical));
            rect.anchoredPosition = new Vector2(layout.padding.left + index * step, -layout.padding.top);
            item.SetActive(false);
            item.Bind(index, data[(startIndex + index) % data.Count]);
            Preview preview = FindPreview(item.data as RagdollPresetMetadata);
            item.image.texture = preview?.Texture;
            item.image.uvRect = new Rect(0f, 0f, 1f, 1f);
            item.image.enabled = item.image.texture != null;
            live.Add(index, item);
            Button button = item.GetComponent<Button>();
            buttons[index] = button;
            item.gameObject.SetActive(true);
            return button;
        }

        internal void EnsureCarouselSlot(ListViewItem item, int screenItems)
        {
            if (!list.isCarousel || (item.index < screenItems + data.Count - 1 && item.index > 0)) return;
            int direction = item.index > 0 ? 1 : -1;
            EnsureSlot(item.index - data.Count * direction);
        }

        private void QueueSelection(ListViewItem item)
        {
            pendingSelection = item.index;
            idleAfter = Time.unscaledTime + ModelIdleDelay;
        }

        internal void CancelSelection() => pendingSelection = -1;

        internal void FlushSelection()
        {
            int index = pendingSelection;
            pendingSelection = -1;
            if (index >= 0 && index < buttons.Count) onSelect?.Invoke(EnsureSlot(index).GetComponent<ListViewItem>());
        }

        private void UpdateVisible()
        {
            // 在视口坐标中计算首项的位置；不扫描整个模板集合。
            Vector3 left = viewport.InverseTransformPoint(content.TransformPoint(
                new Vector3(content.rect.xMin + layout.padding.left, 0f, 0f)));
            float stride = viewport.InverseTransformVector(content.TransformVector(new Vector3(step, 0f, 0f))).x;
            first = Mathf.Clamp(Mathf.FloorToInt((viewport.rect.xMin - left.x) / stride) - 1, 0, buttons.Count);
            end = Mathf.Clamp(Mathf.CeilToInt((viewport.rect.xMax - left.x) / stride) + 1, first, buttons.Count);
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            recycle.Clear();
            foreach (var pair in live)
                if ((pair.Key < first || pair.Key >= end) && pair.Value.gameObject != selected)
                    recycle.Add(pair.Key);
            foreach (int index in recycle)
            {
                CustomizationPresetMenuItem item = live[index];
                item.gameObject.SetActive(false);
                item.image.texture = null;
                buttons[index] = null;
                live.Remove(index);
                pool.Push(item);
            }
            for (int i = first; i < end; i++) EnsureSlot(i);
        }

        private Preview FindPreview(RagdollPresetMetadata preset)
        {
            if (preset == null) return null;
            for (int i = 0; i < previews.Count; i++)
            {
                Preview value = previews[i];
                if (!ReferenceEquals(value.Preset, preset)) continue;
                previews.RemoveAt(i); previews.Add(value);
                return value;
            }
            return null;
        }

        private void LateUpdate()
        {
            if (!IsBound) return;
            Vector2 position = content.anchoredPosition;
            if ((position - previousPosition).sqrMagnitude > 0.01f)
            {
                previousPosition = position;
                idleAfter = Time.unscaledTime + ModelIdleDelay;
            }
            UpdateVisible();
            CompleteImages();
            // 图片不等停稳：可见项优先，空余并发准备两侧的相邻卡片。
            int requested = 0;
            for (int pass = 0; pass < 2 && imageJobs.Count < ConcurrentImages && requested < ConcurrentImages; pass++)
                for (int i = first; i < end && imageJobs.Count < ConcurrentImages && requested < ConcurrentImages; i++)
                    if (IsVisible(live[i]) == (pass == 0) && RequestImage(live[i].data as RagdollPresetMetadata)) requested++;
            bool visibleImagesPending = false;
            for (int i = first; i < end; i++)
            {
                CustomizationPresetMenuItem item = live[i];
                var preset = item.data as RagdollPresetMetadata;
                if (preset == null) continue;
                Preview preview = FindPreview(preset);
                if (preview == null && IsVisible(item)) visibleImagesPending = true;
                Texture texture = preview?.Texture;
                if (item.image.texture != texture) item.image.texture = texture;
                if (item.image.enabled != (texture != null)) item.image.enabled = texture != null;
            }
            if (Time.unscaledTime >= idleAfter && !visibleImagesPending) FlushSelection();
        }

        private bool RequestImage(RagdollPresetMetadata preset)
        {
            if (preset == null || FindPreview(preset) != null) return false;
            foreach (ImageJob job in imageJobs) if (ReferenceEquals(job.Preset, preset)) return false;
            if (preset.cachedThumbnail != null || (preset.thumbPath != null && preset.thumbPath.StartsWith("res:", StringComparison.Ordinal)))
            {
                LoadPreview(preset);
                return true;
            }
            try
            {
                byte[] bytes = preset.cachedThumbnailBytes;
                string path = null;
                if (bytes == null && !string.IsNullOrEmpty(preset.folder))
                {
                    // Steam 云存档接口必须在主线程读取；本地文件和图像解码交给工作线程。
                    if (preset.thumbPath.StartsWith("pr:", StringComparison.Ordinal)) bytes = FileTools.ReadAllBytes(preset.thumbPath);
                    else path = FileTools.ToLocalPath(preset.thumbPath);
                }
                imageJobs.Add(new ImageJob { Preset = preset, Work = Task.Run(() => DecodeImage(bytes, path)) });
            }
            catch (Exception error) { AddPreview(preset, null, error.Message); }
            return true;
        }

        private static DecodedImage DecodeImage(byte[] bytes, string path)
        {
            try
            {
                if (bytes == null && path != null && File.Exists(path)) bytes = File.ReadAllBytes(path);
                if (bytes == null) return new DecodedImage();
                // 原版 RAWX 已是原始纹理数据，无须 Windows 图片解码。
                if (bytes.Length >= 32 && BitConverter.ToInt32(bytes, 0) == 1482113362)
                    return new DecodedImage { NativeBytes = bytes };
                using (var decoded = new GifDecoder(bytes, false, PreviewSize * 2))
                {
                    var pixels = new byte[decoded.Pixels.Length];
                    UrlImage.CopyBgraToRgba(decoded.Pixels, pixels);
                    return new DecodedImage { Width = decoded.Width, Height = decoded.Height, Pixels = pixels };
                }
            }
            catch (Exception error) { return new DecodedImage { Error = error.Message }; }
        }

        private void CompleteImages()
        {
            for (int i = imageJobs.Count - 1; i >= 0; i--)
            {
                ImageJob job = imageJobs[i];
                if (!job.Work.IsCompleted) continue;
                imageJobs.RemoveAt(i);
                bool needed = false;
                for (int slot = first; slot < end; slot++)
                    if (ReferenceEquals(live[slot].data, job.Preset)) { needed = true; break; }
                // 快速滚过的任务只丢弃 CPU 结果，不创建已经用不到的 GPU 纹理。
                if (!needed) continue;
                DecodedImage decoded = job.Work.Result;
                Texture2D source = null;
                RenderTexture texture = null;
                try
                {
                    if (decoded.NativeBytes != null) source = FileTools.NativeTextureDecode(decoded.NativeBytes, true);
                    else if (decoded.Pixels != null)
                    {
                        source = new Texture2D(decoded.Width, decoded.Height, TextureFormat.RGBA32, false, false);
                        source.LoadRawTextureData(decoded.Pixels);
                        source.Apply(false, true);
                    }
                    if (source != null) texture = CreatePreview(source);
                }
                catch (Exception error) { decoded.Error = error.Message; }
                finally { if (source != null) Destroy(source); }
                AddPreview(job.Preset, texture, decoded.Error);
            }
        }

        private Preview AddPreview(RagdollPresetMetadata preset, RenderTexture texture, string error)
        {
            if (error != null) Debug.LogWarning("[YxMod Presets] 预览加载失败: " + preset.folder + ": " + error);
            var preview = new Preview { Preset = preset, Texture = texture };
            previews.Add(preview);
            if (previews.Count > PreviewLimit)
            {
                if (previews[0].Texture != null) Destroy(previews[0].Texture);
                previews.RemoveAt(0);
            }
            return preview;
        }

        private bool IsVisible(CustomizationPresetMenuItem item)
        {
            RectTransform rect = (RectTransform)item.transform;
            Vector3 min = viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            Vector3 max = viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.max));
            return max.x > viewport.rect.xMin && min.x < viewport.rect.xMax;
        }

        private Preview LoadPreview(RagdollPresetMetadata preset)
        {
            var preview = new Preview { Preset = preset };
            try
            {
                if (!string.IsNullOrEmpty(preset.folder))
                {
                    Texture source = preset.thumbnailTexture;
                    try { if (source != null) preview.Texture = CreatePreview(source); }
                    finally { preset.ReleaseThumbnailReference(); }
                }
            }
            catch (Exception error) { Debug.LogWarning("[YxMod Presets] 预览加载失败: " + preset.folder + ": " + error.Message); }
            return AddPreview(preset, preview.Texture, null);
        }

        internal static Rect CenterSquare(int width, int height)
        {
            float side = Math.Min(width, height);
            float u = side / width, v = side / height;
            return new Rect((1f - u) / 2f, (1f - v) / 2f, u, v);
        }

        internal static RenderTexture CreatePreview(Texture source)
        {
            Rect uv = CenterSquare(source.width, source.height);
            var result = new RenderTexture(PreviewSize, PreviewSize, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                { name = "Preset menu preview", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                Graphics.Blit(source, result, new Vector2(uv.width, uv.height), new Vector2(uv.x, uv.y));
                return result;
            }
            catch { Destroy(result); throw; }
            finally { RenderTexture.active = previous; GL.sRGBWrite = previousSrgb; }
        }

        internal void Clear()
        {
            if (data == null) return;
            if (list.onSelect == QueueSelection) list.onSelect = onSelect;
            foreach (var item in live.Values) if (item != null) Destroy(item.gameObject);
            foreach (var item in pool) if (item != null) Destroy(item.gameObject);
            foreach (var preview in previews) if (preview.Texture != null) Destroy(preview.Texture);
            live.Clear(); pool.Clear(); previews.Clear(); buttons.Clear(); imageJobs.Clear();
            pendingSelection = -1; data = null;
            layout.enabled = layoutEnabled;
            if (fitter != null) fitter.enabled = fitterEnabled;
        }

        private void OnDestroy() => Clear();
    }
}
