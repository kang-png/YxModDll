using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Multiplayer;
using UnityEngine;
using UnityEngine.UI;

namespace YxModDll.Mod.Emoji
{
    [Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal static class EmojiNameTags
    {
        private static bool installed;
        private static readonly FieldInfo playerField = AccessTools.Field(typeof(NameTag), "player");
        private static readonly FieldInfo playerTagField = AccessTools.Field(typeof(NetPlayer), "nametag");
        private static readonly MethodInfo overheadWidth = AccessTools.PropertyGetter(typeof(OverheadNameTag), "getChildWidth");
        private static readonly Regex styleTag = new Regex(@"<(\/?)(b|i|color|size)(?:=[^>]*)?>", RegexOptions.IgnoreCase);
        private static readonly Dictionary<long, Material> materials = new Dictionary<long, Material>();

        internal static void Install()
        {
            if (installed) return;
            var harmony = new Harmony("YxMod.EmojiNameTags");
            harmony.Patch(AccessTools.Method(typeof(NameTag), "TruncateName"), new HarmonyMethod(typeof(EmojiNameTags), nameof(LegacyNamePrefix)));
            harmony.Patch(AccessTools.Method(typeof(NameTag), "CalculateStringWidth"), new HarmonyMethod(typeof(EmojiNameTags), nameof(LegacyWidthPrefix)));
            harmony.Patch(AccessTools.Method(typeof(OverheadNameTag), "UpdateNameTag"), new HarmonyMethod(typeof(EmojiNameTags), nameof(OverheadNamePrefix)));
            harmony.Patch(AccessTools.Method(typeof(OverheadNameTag), "AdjustTagWidth"), new HarmonyMethod(typeof(EmojiNameTags), nameof(OverheadWidthPrefix)));
            installed = true;
        }

        internal static string Truncate(string source, int count, string suffix, bool rich)
        {
            source = source ?? string.Empty;
            var layout = EmojiLayout.Build(source, new EmojiStyle { Size = 16, Color = 0xFFFFFFFF }, float.MaxValue, false, rich, (text, style) => 0);
            if (layout.Units.Count <= count) return source;
            int end = count > 0 ? layout.Units[count - 1].Start + layout.Units[count - 1].Length : 0;
            string prefix = source.Substring(0, end);
            if (!rich) return prefix + suffix;
            var open = new Stack<string>();
            foreach (Match match in styleTag.Matches(prefix))
            {
                string tag = match.Groups[2].Value.ToLowerInvariant();
                if (match.Groups[1].Value.Length == 0) open.Push(tag);
                else if (open.Count > 0 && open.Peek() == tag) open.Pop();
            }
            var result = new StringBuilder(prefix).Append(suffix);
            while (open.Count > 0) result.Append("</").Append(open.Pop()).Append('>');
            return result.ToString();
        }

        internal static bool HasEmoji(string source)
        {
            foreach (string element in EmojiUnicode.TextElements(source ?? string.Empty))
            {
                EmojiUnicode.Image image;
                if (EmojiUnicode.TryImage(element, out image)) return true;
            }
            return false;
        }

        private static bool LegacyNamePrefix(NameTag __instance)
        {
            NetPlayer player = (NetPlayer)playerField.GetValue(__instance);
            if (player == null || player.host == null || __instance.textMesh == null) return true;
            playerTagField.SetValue(player, __instance);
            SetLegacyName(__instance, player.host.name);
            return false;
        }

        private static bool LegacyWidthPrefix(NameTag __instance, ref int __result)
        {
            var state = __instance.GetComponent<EmojiNameTagState>();
            if (state == null || !state.HasEmoji) return true;
            __result = state.Width; return false;
        }

        internal static void SetLegacyName(NameTag tag, string source)
        {
            TextMesh text = tag.textMesh;
            var state = tag.GetComponent<EmojiNameTagState>();
            bool rich = state != null ? state.RichText : text.richText;
            source = Truncate(source, 16, "...", rich);
            if (!HasEmoji(source))
            {
                text.richText = rich;
                text.text = source;
                if (state != null)
                {
                    state.HasEmoji = false;
                    text.GetComponent<Renderer>().sharedMaterials = new[] { state.FontMaterial };
                }
                return;
            }
            // TextMesh's native <quad> keeps its anchor, billboard, visibility
            // and distance scaling. Only the inline emoji use atlas materials.
            var renderer = text.GetComponent<Renderer>();
            if (state == null)
            {
                state = tag.gameObject.AddComponent<EmojiNameTagState>();
                state.RichText = rich; state.FontMaterial = renderer.sharedMaterial;
            }
            state.HasEmoji = true;
            int fontSize = text.fontSize > 0 ? text.fontSize : Math.Max(1, text.font.fontSize);
            var initial = new EmojiStyle { Size = fontSize, Color = 0xFFFFFFFF,
                Bold = text.fontStyle == FontStyle.Bold || text.fontStyle == FontStyle.BoldAndItalic,
                Italic = text.fontStyle == FontStyle.Italic || text.fontStyle == FontStyle.BoldAndItalic };
            var layout = EmojiLayout.Build(source, initial, float.MaxValue, false, rich,
                (value, style) => EmojiFont.Measure(text.font, value, style), units => EmojiFont.Prime(text.font, units));
            state.Width = Mathf.CeilToInt(layout.Width * Math.Max(1, text.font.fontSize) / fontSize);
            var slots = new Dictionary<int, int>();
            var palette = new List<Material> { state.FontMaterial };
            var output = new StringBuilder();
            int offset = 0;
            foreach (var unit in layout.Units)
            {
                if (unit.Image == null) continue;
                AppendText(output, source.Substring(offset, unit.Start - offset), rich);
                int material;
                if (!slots.TryGetValue(unit.Image.Page, out material))
                {
                    material = palette.Count; slots.Add(unit.Image.Page, material);
                    int queue = tag.textShader != null ? tag.textShader.renderQueue : renderer.sharedMaterial.renderQueue;
                    palette.Add(GetMaterial(unit.Image.Page, queue));
                }
                string alpha = ((byte)unit.Style.Color).ToString("x2");
                output.Append("<color=#ffffff").Append(alpha).Append("><quad material=").Append(material)
                    .Append(" size=").Append(unit.Style.Size)
                    .Append(" x=").Append((unit.Image.X / 2048f).ToString("R", CultureInfo.InvariantCulture))
                    .Append(" y=").Append((1 - (unit.Image.Y + 72) / 2048f).ToString("R", CultureInfo.InvariantCulture))
                    .Append(" width=").Append((72 / 2048f).ToString("R", CultureInfo.InvariantCulture))
                    .Append(" height=").Append((72 / 2048f).ToString("R", CultureInfo.InvariantCulture)).Append(" /></color>");
                offset = unit.Start + unit.Length;
            }
            AppendText(output, source.Substring(offset), rich);
            // Unity's quad syntax requires rich text even for a plain-name
            // TextMesh. Escape pre-existing markup when richText was disabled.
            text.richText = true;
            text.text = output.ToString();
            renderer.sharedMaterials = palette.ToArray();
        }

        private static void AppendText(StringBuilder output, string value, bool rich)
        { output.Append(rich ? value : value.Replace("<", "<\u200B")); }

        private static Material GetMaterial(int page, int queue)
        {
            long key = ((long)queue << 32) | (uint)page;
            Material material;
            if (materials.TryGetValue(key, out material)) return material;
            material = new Material(Shader.Find("UI/Default"));
            material.name = "EmojiNameTag-" + page;
            material.mainTexture = EmojiAtlas.Get(page);
            material.renderQueue = queue;
            material.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
            materials.Add(key, material);
            return material;
        }

        internal static void Release()
        {
            foreach (var material in materials.Values) UnityEngine.Object.Destroy(material);
            materials.Clear();
        }

        private static void OverheadNamePrefix(OverheadNameTag __instance, ChatUser user)
        {
            if (user != null && HasEmoji(user.GamerTag)) Upgrade(__instance);
        }

        private static bool OverheadWidthPrefix(OverheadNameTag __instance)
        {
            if (__instance.textMesh == null || __instance.Child == null) return true;
            string source = __instance.textMesh.text;
            if (HasEmoji(source)) Upgrade(__instance);
            __instance.textMesh.text = Truncate(source, 16, "…", __instance.textMesh.supportRichText);
            var rt = __instance.Child.GetComponent<RectTransform>();
            float width = (float)overheadWidth.Invoke(__instance, null);
            rt.sizeDelta = new Vector2(Mathf.Max(width, __instance.MinimumBgWidth), rt.rect.height);
            return false;
        }

        private static void Upgrade(OverheadNameTag tag)
        {
            Text old = tag.textMesh;
            if (old == null || old is EmojiText) return;
            var go = new GameObject("EmojiOverheadName", typeof(RectTransform));
            go.transform.SetParent(old.transform.parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = old.rectTransform.anchorMin; rt.anchorMax = old.rectTransform.anchorMax;
            rt.pivot = old.rectTransform.pivot; rt.sizeDelta = old.rectTransform.sizeDelta;
            rt.anchoredPosition3D = old.rectTransform.anchoredPosition3D;
            rt.localScale = old.transform.localScale; rt.localRotation = old.transform.localRotation;
            var text = go.AddComponent<EmojiText>();
            text.font = old.font; text.fontSize = old.fontSize; text.fontStyle = old.fontStyle;
            text.color = old.color; text.alignment = old.alignment; text.supportRichText = old.supportRichText;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false; text.text = old.text;
            var outline = old.GetComponent<Outline>();
            if (outline != null) { var copy = go.AddComponent<Outline>(); copy.effectColor = outline.effectColor; copy.effectDistance = outline.effectDistance; copy.useGraphicAlpha = outline.useGraphicAlpha; }
            old.enabled = false; tag.textMesh = text;
            go.SetActive(old.gameObject.activeSelf);
        }
    }

    [Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal sealed class EmojiNameTagState : MonoBehaviour
    {
        internal int Width;
        internal bool HasEmoji, RichText;
        internal Material FontMaterial;
    }
}
