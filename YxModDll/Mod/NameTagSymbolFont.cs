using System.Collections.Generic;
using TMPro;
using UnityEngine;
using YxModDll.Mod.Emoji;
using Object = UnityEngine.Object;

namespace YxModDll.Mod
{
    // Unity 2017 TMP fonts have baked atlases. For characters only the original
    // TextMesh font covers, build a small SDF atlas for this nameplate.
    internal sealed class NameTagSymbolFont
    {
        private const int Radius = 6;
        private const int Border = Radius + 2;
        private TMP_FontAsset privateFont, symbols;
        private HashSet<char> requested;

        internal TMP_FontAsset ForName(TMP_FontAsset primary, Font legacy, string visibleText)
        {
            var missing = new HashSet<char>();
            foreach (string cluster in EmojiUnicode.TextElements(visibleText))
            {
                if (EmojiUnicode.TryImage(cluster, out _)) continue;
                foreach (char ch in cluster)
                {
                    if (char.IsSurrogate(ch) || char.IsControl(ch) || ch == '\u200d' || ch == '\ufe0e' || ch == '\ufe0f') continue;
                    if (TMP_FontUtilities.SearchForGlyph(primary, ch, out _) == null &&
                        TMP_FontUtilities.SearchForGlyph(TMP_Settings.fallbackFontAssets, ch, out _) == null &&
                        TMP_FontUtilities.SearchForGlyph(TMP_Settings.defaultFontAsset, ch, out _) == null)
                        missing.Add(ch);
                }
            }
            if (requested != null && missing.IsSubsetOf(requested)) return privateFont != null ? privateFont : primary;
            Release();
            requested = missing;
            if (missing.Count == 0) return primary;

            int size = Mathf.RoundToInt(primary.fontInfo.PointSize);
            string chars = string.Concat(missing);
            legacy.RequestCharactersInTexture(chars, size);
            var metrics = new List<CharacterInfo>();
            var glyphs = new List<TMP_Glyph>();
            int cellWidth = 0, cellHeight = 0;
            foreach (char ch in chars)
            {
                if (!legacy.GetCharacterInfo(ch, out CharacterInfo info, size) || info.glyphWidth <= 0 || info.glyphHeight <= 0) continue;
                metrics.Add(info);
                glyphs.Add(new TMP_Glyph { id = ch, width = info.glyphWidth, height = info.glyphHeight,
                    xOffset = info.minX, yOffset = info.maxY, xAdvance = info.advance, scale = 1f });
                cellWidth = Mathf.Max(cellWidth, info.glyphWidth + Border * 2);
                cellHeight = Mathf.Max(cellHeight, info.glyphHeight + Border * 2);
            }
            if (glyphs.Count == 0) return primary;

            int columns = Mathf.CeilToInt(Mathf.Sqrt(glyphs.Count));
            int width = columns * cellWidth, height = ((glyphs.Count + columns - 1) / columns) * cellHeight;
            var pixels = new Color32[width * height];
            Texture source = legacy.material.mainTexture;
            Color32[] raster = ReadAtlas(source);
            for (int i = 0; i < glyphs.Count; i++)
            {
                int x = i % columns * cellWidth, y = i / columns * cellHeight;
                DrawDistanceField(metrics[i], raster, source.width, source.height, pixels, width, x, y);
                glyphs[i].x = x + Border;
                glyphs[i].y = height - y - Border - glyphs[i].height;
            }

            symbols = Object.Instantiate(primary);
            symbols.name = "YxNameSymbols";
            symbols.fallbackFontAssets = new List<TMP_FontAsset>();
            symbols.atlas = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            symbols.atlas.wrapMode = TextureWrapMode.Clamp;
            symbols.atlas.SetPixels32(pixels);
            symbols.atlas.Apply(false, true);
            symbols.material = new Material(primary.material);
            symbols.material.mainTexture = symbols.atlas;
            symbols.material.SetFloat(ShaderUtilities.ID_TextureWidth, width);
            symbols.material.SetFloat(ShaderUtilities.ID_TextureHeight, height);
            symbols.material.SetFloat(ShaderUtilities.ID_GradientScale, Radius);
            symbols.fontInfo.AtlasWidth = width;
            symbols.fontInfo.AtlasHeight = height;
            symbols.fontInfo.Padding = Radius - 1;
            symbols.AddGlyphInfo(glyphs.ToArray());
            symbols.AddKerningInfo(new KerningTable());
            symbols.ReadFontDefinition();

            privateFont = Object.Instantiate(primary);
            privateFont.fallbackFontAssets = primary.fallbackFontAssets != null
                ? new List<TMP_FontAsset>(primary.fallbackFontAssets) : new List<TMP_FontAsset>();
            privateFont.fallbackFontAssets.Add(symbols);
            return privateFont;
        }

        private static Color32[] ReadAtlas(Texture source)
        {
            var previous = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
                return copy.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(copy);
            }
        }

        private static void DrawDistanceField(CharacterInfo info, Color32[] source, int sourceWidth, int sourceHeight,
            Color32[] target, int stride, int left, int bottom)
        {
            int w = info.glyphWidth + Border * 2, h = info.glyphHeight + Border * 2;
            var alpha = new byte[w * h];
            for (int y = 0; y < info.glyphHeight; y++)
                for (int x = 0; x < info.glyphWidth; x++)
                {
                    // A Unity dynamic atlas may pack the glyph rotated.
                    Vector2 uv = info.uvBottomLeft + (info.uvBottomRight - info.uvBottomLeft) * ((x + .5f) / info.glyphWidth)
                        + (info.uvTopLeft - info.uvBottomLeft) * ((y + .5f) / info.glyphHeight);
                    alpha[(y + Border) * w + x + Border] = source[(int)(uv.y * sourceHeight) * sourceWidth + (int)(uv.x * sourceWidth)].a;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int coverage = alpha[y * w + x];
                    bool inside = coverage >= 128;
                    float distance = Radius;
                    for (int j = Mathf.Max(0, y - Radius); j <= Mathf.Min(h - 1, y + Radius); j++)
                        for (int i = Mathf.Max(0, x - Radius); i <= Mathf.Min(w - 1, x + Radius); i++)
                        {
                            if ((alpha[j * w + i] >= 128) == inside) continue;
                            int dx = x - i, dy = y - j;
                            int squared = dx * dx + dy * dy;
                            if (squared < distance * distance) distance = Mathf.Sqrt(squared);
                        }
                    float signed = coverage > 0 && coverage < 255 ? coverage / 255f - .5f
                        : (inside ? 1f : -1f) * (distance - .5f);
                    byte sdf = (byte)Mathf.Clamp(Mathf.RoundToInt(127.5f + signed * 255f / Radius), 0, 255);
                    target[(bottom + y) * stride + left + x] = new Color32(255, 255, 255, sdf);
                }
        }

        internal void Release()
        {
            if (symbols != null)
            {
                Object.Destroy(symbols.material);
                Object.Destroy(symbols.atlas);
                Object.Destroy(symbols);
            }
            if (privateFont != null) Object.Destroy(privateFont);
            privateFont = symbols = null;
            requested = null;
        }
    }
}
