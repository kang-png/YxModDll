using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace YxModDll.Mod.Emoji
{
    // Keep the original Graphic, so serialized references, Outline/Shadow,
    // layout groups, button transitions and native menu callbacks remain valid.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class EmojiGameUi : MonoBehaviour
    {
        private static readonly Dictionary<Text, EmojiNativeLabel> labels = new Dictionary<Text, EmojiNativeLabel>();
        private static readonly HashSet<Text> pending = new HashSet<Text>();
        private static bool installed;
        private float nextScan;
        private void Awake()
        {
            if (installed) return;
            var harmony = new Harmony("YxMod.EmojiGameUi");
            harmony.Patch(AccessTools.PropertySetter(typeof(Text), "text"), postfix: new HarmonyMethod(typeof(EmojiGameUi), nameof(Changed)));
            harmony.Patch(AccessTools.Method(typeof(Text), "OnEnable"), postfix: new HarmonyMethod(typeof(EmojiGameUi), nameof(Changed)));
            harmony.Patch(AccessTools.Method(typeof(Text), "OnPopulateMesh", new[] { typeof(VertexHelper) }), new HarmonyMethod(typeof(EmojiGameUi), nameof(Populate)));
            harmony.Patch(AccessTools.PropertyGetter(typeof(Text), "preferredWidth"), new HarmonyMethod(typeof(EmojiGameUi), nameof(Width)));
            harmony.Patch(AccessTools.PropertyGetter(typeof(Text), "preferredHeight"), new HarmonyMethod(typeof(EmojiGameUi), nameof(Height)));
            EmojiModGui.EnableGlobal(); EmojiTmp.Install();
            installed = true;
        }
        private static void Changed(Text __instance)
        {
            if (__instance is EmojiText || __instance == null) return;
            if (EmojiModGui.ContainsEmoji(__instance.text)) pending.Add(__instance);
        }
        private static bool Populate(Text __instance, VertexHelper __0)
        {
            EmojiNativeLabel label;
            if (!labels.TryGetValue(__instance, out label) || !label.Active) return true;
            label.Display.Populate(__0, true); return false;
        }
        private static bool Width(Text __instance, ref float __result)
        {
            EmojiNativeLabel label;
            if (!labels.TryGetValue(__instance, out label) || !label.Active) return true;
            __result = label.Display.NaturalWidth; return false;
        }
        private static bool Height(Text __instance, ref float __result)
        {
            EmojiNativeLabel label;
            if (!labels.TryGetValue(__instance, out label) || !label.Active) return true;
            __result = label.Display.preferredHeight; return false;
        }
        internal static void Forget(Text source) { if (!ReferenceEquals(source, null)) labels.Remove(source); }
        private void LateUpdate()
        {
            EmojiFont.FlushRebuilds();
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 1;
                foreach (Text text in UnityEngine.Object.FindObjectsOfType<Text>()) Changed(text);
                foreach (TextMesh text in UnityEngine.Object.FindObjectsOfType<TextMesh>())
                    if (text.GetComponent<EmojiLegacyLabel>() == null && text.GetComponentInParent<NameTag>() == null && EmojiModGui.ContainsEmoji(text.text))
                        text.gameObject.AddComponent<EmojiLegacyLabel>();
                // User-created maps can supply ordinary InputFields too.
                foreach (InputField field in UnityEngine.Object.FindObjectsOfType<InputField>())
                    if (field.characterValidation == InputField.CharacterValidation.None && field.onValidateInput == null && field.inputType != InputField.InputType.Password)
                        EmojiChatInput.AttachNative(field);
            }
            if (pending.Count == 0) return;
            Text[] work = new Text[pending.Count]; pending.CopyTo(work); pending.Clear();
            foreach (Text source in work)
            {
                if (source == null || !source.isActiveAndEnabled || source is EmojiText || labels.ContainsKey(source)) continue;
                if (source.GetComponentInParent<InputField>() != null) continue;
                var adapter = source.gameObject.AddComponent<EmojiNativeLabel>();
                labels.Add(source, adapter); adapter.Initialize(source);
            }
        }
        private void OnApplicationQuit() { EmojiTmp.Release(); EmojiLegacyLabel.Release(); }
    }

    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class EmojiNativeLabel : MonoBehaviour
    {
        private Text source;
        private EmojiLayout lastLayout;
        internal EmojiText Display;
        internal bool Active { get { return source != null && source.isActiveAndEnabled && Display != null && Display.gameObject.activeSelf; } }
        internal void Initialize(Text value)
        {
            source = value;
            var go = new GameObject("EmojiNativeText", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(source.transform, false); go.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)go.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero; rt.pivot = source.rectTransform.pivot;
            Display = go.AddComponent<EmojiText>(); Display.GlyphsInOwner = true; Display.raycastTarget = false;
            Sync();
        }
        private void LateUpdate() { if (source != null && Display != null) Sync(); }
        private void Sync()
        {
            bool active = source.enabled && EmojiModGui.ContainsEmoji(source.text);
            if (Display.gameObject.activeSelf != active) { Display.gameObject.SetActive(active); source.SetAllDirty(); }
            if (!active) return;
            Font font = EmojiFont.Rendering(source.font);
            if (source.font != font) source.font = font;
            Display.font = font; Display.fontStyle = source.fontStyle; Display.color = source.color;
            Display.alignment = source.alignment; Display.supportRichText = source.supportRichText;
            Display.horizontalOverflow = source.horizontalOverflow; Display.verticalOverflow = source.verticalOverflow;
            Display.lineSpacing = source.lineSpacing;
            Display.ClipToRect = source.verticalOverflow == VerticalWrapMode.Truncate;
            Display.rectTransform.pivot = source.rectTransform.pivot;
            Display.text = source.text;
            int size = source.fontSize;
            if (source.resizeTextForBestFit)
            {
                int low = Math.Max(1, source.resizeTextMinSize), high = Math.Max(low, source.resizeTextMaxSize);
                size = low;
                while (low <= high)
                {
                    int mid = (low + high) / 2; Display.fontSize = mid;
                    var layout = Display.Layout;
                    if (layout.Height <= source.rectTransform.rect.height && layout.Width <= source.rectTransform.rect.width)
                    { size = mid; low = mid + 1; } else high = mid - 1;
                }
            }
            Display.fontSize = Math.Max(1, size);
            float alpha = source.canvasRenderer.GetColor().a;
            if (Display.SpriteAlpha != alpha) { Display.SpriteAlpha = alpha; Display.SetVerticesDirty(); }
            // A font rebuild or a layout property change must also update the
            // original mesh that owns the normal text and its existing effects.
            var layoutNow = Display.Layout;
            if (!ReferenceEquals(lastLayout, layoutNow)) { lastLayout = layoutNow; source.SetVerticesDirty(); }
        }
        private void OnDestroy() { EmojiGameUi.Forget(source); }
    }

    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class EmojiLegacyLabel : MonoBehaviour
    {
        private TextMesh source;
        private Material original;
        private bool rich;
        private string rendered;
        private int size;
        private static readonly Dictionary<long, Material> materials = new Dictionary<long, Material>();
        private void Awake() { source = GetComponent<TextMesh>(); original = GetComponent<Renderer>().sharedMaterial; rich = source.richText; }
        private void LateUpdate()
        {
            if (source == null) return;
            string raw = source.text;
            if (raw == rendered && size == source.fontSize) return;
            if (raw == rendered) raw = saved;
            saved = raw; size = source.fontSize;
            if (!EmojiModGui.ContainsEmoji(raw)) { source.richText = rich; source.text = rendered = raw; GetComponent<Renderer>().sharedMaterials = new[] { original }; return; }
            int fontSize = size > 0 ? size : Math.Max(1, source.font.fontSize);
            var layout = EmojiLayout.Build(raw, new EmojiStyle { Size = fontSize, Color = 0xFFFFFFFF }, float.MaxValue, false, rich, (text, style) => 0);
            var output = new System.Text.StringBuilder(); var palette = new List<Material> { original }; var slots = new Dictionary<int, int>(); int offset = 0;
            foreach (var unit in layout.Units)
            {
                if (unit.Image == null) continue;
                output.Append(Escape(raw.Substring(offset, unit.Start - offset)));
                int slot;
                if (!slots.TryGetValue(unit.Image.Page, out slot))
                {
                    slot = palette.Count; slots.Add(unit.Image.Page, slot);
                    long key = ((long)original.renderQueue << 32) | (uint)unit.Image.Page;
                    Material material;
                    if (!materials.TryGetValue(key, out material))
                    {
                        material = new Material(Shader.Find("UI/Default")); material.mainTexture = EmojiAtlas.Get(unit.Image.Page);
                        material.renderQueue = original.renderQueue;
                        material.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual); materials.Add(key, material);
                    }
                    palette.Add(material);
                }
                output.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "<color=#ffffff{0:x2}><quad material={1} size={2} x={3:R} y={4:R} width={5:R} height={5:R} /></color>",
                    (byte)unit.Style.Color, slot, unit.Style.Size, unit.Image.X / 2048f, 1 - (unit.Image.Y + 72) / 2048f, 72 / 2048f);
                offset = unit.Start + unit.Length;
            }
            output.Append(Escape(raw.Substring(offset))); source.richText = true; source.text = rendered = output.ToString(); GetComponent<Renderer>().sharedMaterials = palette.ToArray();
        }
        private string saved;
        private string Escape(string text) { return rich ? text : text.Replace("<", "<\u200B"); }
        internal static void Release() { foreach (var m in materials.Values) UnityEngine.Object.Destroy(m); materials.Clear(); }
    }
}
