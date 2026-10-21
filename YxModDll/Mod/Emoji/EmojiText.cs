using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace YxModDll.Mod.Emoji
{
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal static class EmojiAtlas
    {
        private static readonly Dictionary<int, Texture2D> pages = new Dictionary<int, Texture2D>();
        internal static Texture2D Get(int page)
        {
            Texture2D texture;
            if (pages.TryGetValue(page, out texture)) return texture;
            using (var stream = EmojiAssetBundle.Open("atlas-" + page + ".png"))
            {
                if (stream == null)
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    texture.name = "YxEmojiAtlas-" + page;
                    texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Bilinear;
                    texture.SetPixels(new Color[4]); texture.Apply(); pages.Add(page, texture);
                    return texture;
                }
                var bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int count = stream.Read(bytes, read, bytes.Length - read);
                    if (count == 0) throw new EndOfStreamException();
                    read += count;
                }
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes, true))
                { UnityEngine.Object.Destroy(texture); throw new InvalidDataException("Cannot decode emoji atlas " + page); }
                texture.name = "YxEmojiAtlas-" + page;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                pages.Add(page, texture);
                return texture;
            }
        }
        internal static void Reload()
        {
            foreach (var page in pages)
                using (var stream = EmojiAssetBundle.Open("atlas-" + page.Key + ".png"))
                {
                    if (stream == null) continue;
                    using (var bytes = new MemoryStream())
                    {
                        stream.CopyTo(bytes);
                        if (!page.Value.LoadImage(bytes.ToArray(), true)) throw new InvalidDataException("Cannot decode emoji atlas " + page.Key);
                    }
                }
        }
        internal static void Release()
        {
            foreach (var texture in pages.Values) UnityEngine.Object.Destroy(texture);
            pages.Clear();
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EmojiFont
    {
        private static readonly Dictionary<Font, Font> renderFonts = new Dictionary<Font, Font>();
        private static readonly HashSet<Font> ownedFonts = new HashSet<Font>();
        internal static Font Rendering(Font source)
        {
            if (source == null || !source.dynamic || ownedFonts.Contains(source)) return source;
            Font result;
            if (renderFonts.TryGetValue(source, out result)) return result;
            string[] names = source.fontNames;
            if (names == null || names.Length == 0) return source;
            // Preserve the selected font families, but keep our atlas separate
            // from native game GUI/TextMesh requests made later in the frame.
            result = Font.CreateDynamicFontFromOSFont(names, Math.Max(1, source.fontSize));
            result.name = "YxEmoji-" + source.name;
            renderFonts.Add(source, result); ownedFonts.Add(result);
            return result;
        }
        internal static void Release()
        {
            requests.Clear(); renderFonts.Clear();
            foreach (var font in ownedFonts) UnityEngine.Object.Destroy(font);
            ownedFonts.Clear();
        }
        private sealed class Request
        {
            internal readonly HashSet<char> Characters = new HashSet<char>();
            internal readonly StringBuilder Text = new StringBuilder();
            internal string Cached = string.Empty;
            internal void Add(string value)
            {
                foreach (char c in value)
                    if (Characters.Add(c)) { Text.Append(c); Cached = null; }
            }
        }
        private static readonly Dictionary<Font, Dictionary<int, Request>> requests = new Dictionary<Font, Dictionary<int, Request>>();
        internal static int Revision;
        static EmojiFont() { Font.textureRebuilt += OnTextureRebuilt; }
        private static void OnTextureRebuilt(Font font) { Revision++; }
        internal static void Prime(Font font, List<EmojiLayout.Unit> units)
        {
            if (font == null) return;
            Dictionary<int, Request> groups;
            if (!requests.TryGetValue(font, out groups)) requests.Add(font, groups = new Dictionary<int, Request>());
            foreach (var unit in units)
            {
                if (unit.Newline || unit.Image != null) continue;
                int key = unit.Style.Size * 4 + (int)Style(unit.Style);
                Request request;
                if (!groups.TryGetValue(key, out request)) { groups.Add(key, request = new Request()); request.Add("\u25a1?"); }
                request.Add(unit.Text);
            }
            // Keep preceding controls' glyphs/styles alive when a late window
            // requests another font size, before reading metrics or UVs.
            foreach (var group in groups)
            {
                var request = group.Value;
                if (request.Cached == null) request.Cached = request.Text.ToString();
                font.RequestCharactersInTexture(request.Cached, group.Key / 4, (FontStyle)(group.Key % 4));
            }
        }
        internal static FontStyle Style(EmojiStyle style)
        { return style.Bold ? (style.Italic ? FontStyle.BoldAndItalic : FontStyle.Bold) : style.Italic ? FontStyle.Italic : FontStyle.Normal; }
        internal static Color32 Color(uint value) { return new Color32((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value); }
        internal static uint ColorValue(float r, float g, float b, float a)
        {
            Color32 c = new Color(r, g, b, a); return (uint)c.r << 24 | (uint)c.g << 16 | (uint)c.b << 8 | c.a;
        }
        internal static float Measure(Font font, string text, EmojiStyle style)
        {
            if (font == null) return style.Size;
            float width = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = EmojiUnicode.Scalar(text, i);
                if (cp > 0xFFFF) i++;
                if (cp == 0xFE0E || cp == 0xFE0F || cp == 0x200D || EmojiUnicode.Has("Extend", cp)) continue;
                CharacterInfo glyph;
                char ch = cp > 0xFFFF ? '\u25a1' : (char)cp;
                if (!font.GetCharacterInfo(ch, out glyph, style.Size, Style(style))) font.GetCharacterInfo('?', out glyph, style.Size, Style(style));
                width += glyph.advance;
            }
            return width;
        }
        // Submit complete same-style text runs to native IMGUI. Submitting one
        // character at a time makes the old font generator rebuild mid-run.
        internal static void DrawGui(Font font, List<EmojiLayout.Unit> units, ref int index, float left, float top)
        {
            var first = units[index];
            var text = new StringBuilder(first.Text);
            float width = first.Width;
            while (index + 1 < units.Count)
            {
                var next = units[index + 1];
                if (next.Newline || next.Image != null || next.Line != first.Line || next.Style.Size != first.Style.Size ||
                    next.Style.Color != first.Style.Color || next.Style.Bold != first.Style.Bold || next.Style.Italic != first.Style.Italic) break;
                index++; text.Append(next.Text); width += next.Width;
            }
            var glyph = new GUIStyle(GUIStyle.none) { font = font, fontSize = first.Style.Size, fontStyle = Style(first.Style),
                alignment = TextAnchor.UpperLeft, wordWrap = false, richText = false, clipping = TextClipping.Overflow };
            glyph.normal.textColor = UnityEngine.Color.white;
            GUI.Label(new Rect(left, top + first.Baseline - first.Style.Size, width + 4, first.Height), new GUIContent(text.ToString()), glyph);
        }
        internal static void Quad(VertexHelper vh, float left, float top, float right, float bottom, ref Vector2 uvBL, ref Vector2 uvTL, ref Vector2 uvTR, ref Vector2 uvBR, uint rgba)
        {
            Color32 color = Color(rgba);
            int index = vh.currentVertCount;
            vh.AddVert(new Vector3(left, bottom), color, uvBL);
            vh.AddVert(new Vector3(left, top), color, uvTL);
            vh.AddVert(new Vector3(right, top), color, uvTR);
            vh.AddVert(new Vector3(right, bottom), color, uvBR);
            vh.AddTriangle(index, index + 1, index + 2); vh.AddTriangle(index + 2, index + 3, index);
        }
    }

    // Keeps Text's public contract so existing layout fitters and InputField
    // references keep working. Emoji use separate, masked atlas batches.
    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class EmojiText : Text
    {
        private EmojiLayout layout;
        private string layoutText;
        private float layoutWidth;
        private int layoutSize;
        private Font layoutFont;
        private FontStyle layoutStyle;
        private bool layoutRich, layoutWrap;
        private uint layoutColor;
        private int layoutRevision;
        private float layoutSpacing;
        private readonly Dictionary<int, EmojiPageGraphic> graphics = new Dictionary<int, EmojiPageGraphic>();
        private Dictionary<int, List<EmojiLayout.Unit>> pendingBatches;
        internal float ScrollX;
        internal float ScrollY;
        internal bool GlyphsInOwner, ClipToRect;
        internal float SpriteAlpha = 1;

        internal EmojiLayout Layout
        {
            get
            {
                float width = Mathf.Max(1, rectTransform.rect.width);
                uint rgba = EmojiFont.ColorValue(color.r, color.g, color.b, color.a);
                bool wrap = horizontalOverflow == HorizontalWrapMode.Wrap;
                if (layout == null || layoutText != text || layoutWidth != width || layoutSize != fontSize || layoutFont != font ||
                    layoutStyle != fontStyle || layoutRich != supportRichText || layoutWrap != wrap || layoutColor != rgba || layoutSpacing != lineSpacing || layoutRevision != EmojiFont.Revision)
                {
                    layoutText = text; layoutWidth = width; layoutSize = fontSize; layoutFont = font;
                    layoutStyle = fontStyle; layoutRich = supportRichText; layoutWrap = wrap; layoutColor = rgba;
                    layoutSpacing = lineSpacing;
                    var initial = new EmojiStyle { Size = Math.Max(1, fontSize), Color = rgba,
                        Bold = fontStyle == FontStyle.Bold || fontStyle == FontStyle.BoldAndItalic,
                        Italic = fontStyle == FontStyle.Italic || fontStyle == FontStyle.BoldAndItalic };
                    m_DisableFontTextureRebuiltCallback = true;
                    try
                    {
                        layout = EmojiLayout.Build(text, initial, width, wrap, supportRichText, (value, style) => EmojiFont.Measure(font, value, style), units => EmojiFont.Prime(font, units));
                        if (lineSpacing != 1)
                        {
                            foreach (var row in layout.Lines) { row.Y *= lineSpacing; row.Height *= lineSpacing; }
                            foreach (var unit in layout.Units) { unit.Y *= lineSpacing; unit.Height *= lineSpacing; }
                            layout.Height *= lineSpacing;
                        }
                        layoutRevision = EmojiFont.Revision;
                    }
                    finally { m_DisableFontTextureRebuiltCallback = false; }
                }
                return layout;
            }
        }

        internal float TopOffset
        {
            get { int vertical = (int)alignment / 3; return vertical == 0 ? 0 : Mathf.Max(0, rectTransform.rect.height - Layout.Height) * (vertical == 1 ? .5f : 1); }
        }
        internal float LineOffset(int row)
        {
            int horizontal = (int)alignment % 3;
            return horizontal == 0 ? 0 : Mathf.Max(0, rectTransform.rect.width - Layout.Lines[row].Width) * (horizontal == 1 ? .5f : 1);
        }
        internal Vector2 LocalCaret(int index)
        {
            float x, y, height; Layout.Caret(index, out x, out y, out height);
            int line = 0;
            while (line + 1 < Layout.Lines.Count && y >= Layout.Lines[line + 1].Y) line++;
            return new Vector2(rectTransform.rect.xMin + x + LineOffset(line) - ScrollX, rectTransform.rect.yMax - TopOffset - y + ScrollY);
        }
        internal int Hit(ref Vector2 local)
        {
            float y = rectTransform.rect.yMax - TopOffset - local.y + ScrollY;
            int line = 0;
            while (line + 1 < Layout.Lines.Count && y >= Layout.Lines[line + 1].Y) line++;
            return Layout.Hit(local.x - rectTransform.rect.xMin - LineOffset(line) + ScrollX, y);
        }
        public override float preferredHeight { get { return Layout.Height; } }
        public override float preferredWidth { get { return Layout.Width; } }
        internal float NaturalWidth
        {
            get
            {
                float result = 0, row = 0;
                foreach (var unit in Layout.Units)
                { if (unit.Newline) { result = Math.Max(result, row); row = 0; } else row += unit.Width; }
                return Math.Max(result, row);
            }
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        { Populate(vh, !GlyphsInOwner); }

        internal void Populate(VertexHelper vh, bool glyphs)
        {
            vh.Clear();
            if (font == null) return;
            EmojiLayout current = Layout;
            // Font atlases can be rebuilt by another Text. Request every style
            // before reading any UVs, and suppress recursive rebuild callbacks.
            m_DisableFontTextureRebuiltCallback = true;
            try
            {
                EmojiFont.Prime(font, current.Units);
            }
            finally { m_DisableFontTextureRebuiltCallback = false; }
            var batches = new Dictionary<int, List<EmojiLayout.Unit>>();
            foreach (var unit in current.Units)
            {
                if (unit.Newline) continue;
                if (ClipToRect && unit.Y + unit.Baseline > rectTransform.rect.height + .01f) continue;
                if (unit.Image != null)
                {
                    List<EmojiLayout.Unit> batch;
                    if (!batches.TryGetValue(unit.Image.Page, out batch)) batches.Add(unit.Image.Page, batch = new List<EmojiLayout.Unit>());
                    batch.Add(unit); continue;
                }
                if (!glyphs) continue;
                float x = rectTransform.rect.xMin + unit.X + LineOffset(unit.Line) - ScrollX;
                float baseline = rectTransform.rect.yMax - TopOffset - unit.Y - unit.Baseline + ScrollY;
                for (int i = 0; i < unit.Text.Length; i++)
                {
                    int cp = EmojiUnicode.Scalar(unit.Text, i);
                    if (cp > 0xFFFF) i++;
                    if (cp == 0xFE0E || cp == 0xFE0F || cp == 0x200D) continue;
                    CharacterInfo info;
                    char ch = cp > 0xFFFF ? '\u25a1' : (char)cp;
                    if (!font.GetCharacterInfo(ch, out info, unit.Style.Size, EmojiFont.Style(unit.Style))) font.GetCharacterInfo('?', out info, unit.Style.Size, EmojiFont.Style(unit.Style));
                    Vector2 uvBL = info.uvBottomLeft, uvTL = info.uvTopLeft, uvTR = info.uvTopRight, uvBR = info.uvBottomRight;
                    EmojiFont.Quad(vh, x + info.minX, baseline + info.maxY, x + info.maxX, baseline + info.minY,
                        ref uvBL, ref uvTL, ref uvTR, ref uvBR, unit.Style.Color);
                    if (!EmojiUnicode.Has("Extend", cp)) x += info.advance;
                }
            }
            pendingBatches = batches;
        }

        private void LateUpdate()
        {
            Font renderFont = EmojiFont.Rendering(font);
            if (renderFont != font) font = renderFont;
            if (layout != null && layoutRevision != EmojiFont.Revision) SetAllDirty();
            if (pendingBatches == null) return;
            var batches = pendingBatches; pendingBatches = null;
            // Graphic objects must be created outside Canvas's mesh rebuild.
            foreach (var graphic in graphics.Values) graphic.SetUnits(null);
            foreach (var batch in batches)
            {
                EmojiPageGraphic graphic;
                if (!graphics.TryGetValue(batch.Key, out graphic))
                {
                    var go = new GameObject("EmojiPage-" + batch.Key, typeof(RectTransform));
                    go.transform.SetParent(transform, false);
                    var rt = (RectTransform)go.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                    rt.offsetMin = rt.offsetMax = Vector2.zero; rt.pivot = rectTransform.pivot;
                    graphic = go.AddComponent<EmojiPageGraphic>();
                    graphic.Owner = this; graphic.Page = batch.Key; graphic.raycastTarget = false;
                    graphics.Add(batch.Key, graphic);
                }
                graphic.SetUnits(batch.Value);
            }
        }
    }

    [System.Reflection.Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal sealed class EmojiPageGraphic : MaskableGraphic
    {
        internal EmojiText Owner;
        internal int Page;
        private List<EmojiLayout.Unit> units;
        public override Texture mainTexture { get { return EmojiAtlas.Get(Page); } }
        internal void SetUnits(List<EmojiLayout.Unit> value) { units = value; SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (units == null || Owner == null) return;
            foreach (var u in units)
            {
                float left = rectTransform.rect.xMin + u.X + Owner.LineOffset(u.Line) - Owner.ScrollX;
                float top = rectTransform.rect.yMax - Owner.TopOffset - u.Y - u.Baseline + u.Style.Size * .9f + Owner.ScrollY;
                float x = u.Image.X / 2048f, y = 1 - (u.Image.Y + 72) / 2048f, size = 72 / 2048f;
                Vector2 uvBL = new Vector2(x, y), uvTL = new Vector2(x, y + size), uvTR = new Vector2(x + size, y + size), uvBR = new Vector2(x + size, y);
                EmojiFont.Quad(vh, left, top, left + u.Style.Size, top - u.Style.Size,
                    ref uvBL, ref uvTL, ref uvTR, ref uvBR, 0xFFFFFF00u | (uint)Mathf.RoundToInt((byte)u.Style.Color * Owner.SpriteAlpha));
            }
        }
    }
}
