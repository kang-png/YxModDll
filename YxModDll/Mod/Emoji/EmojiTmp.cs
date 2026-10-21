using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace YxModDll.Mod.Emoji
{
    // TMP still owns shaping, wrapping, auto-size, materials, masking and input
    // scrolling. Only its private parse buffer uses temporary sprite codes;
    // TMP_Text.text and every input/network/save value retain the original text.
    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EmojiTmp
    {
        // Internal TMP codes above the Unicode range cannot collide with user
        // text or controller glyphs. Their low 16 bits avoid control characters
        // in this old TMP version's char-based caret/selection metadata.
        private const int PrivateBase = 0x11E000;
        private sealed class State
        {
            internal readonly Dictionary<int[], int[]> Maps = new Dictionary<int[], int[]>();
            internal TMP_SpriteAsset Original, Root;
            internal int Depth;
        }
        private static readonly Dictionary<TMP_Text, State> states = new Dictionary<TMP_Text, State>();
        private static readonly Dictionary<int, TMP_SpriteAsset> pages = new Dictionary<int, TMP_SpriteAsset>();
        private static readonly FieldInfo bufferField = AccessTools.Field(typeof(TMP_Text), "m_char_buffer");
        private static readonly FieldInfo spriteField = AccessTools.Field(typeof(TMP_Text), "m_spriteAsset");
        private static bool installed;
        internal static void ResourcesChanged()
        {
            foreach (var page in pages.Values) page.UpdateLookupTables();
            foreach (var text in UnityEngine.Resources.FindObjectsOfTypeAll<TMP_Text>())
            { text.havePropertiesChanged = true; text.SetVerticesDirty(); }
        }
        internal static void Install()
        {
            if (installed) return;
            var harmony = new Harmony("YxMod.EmojiTmp");
            foreach (Type type in new[] { typeof(TextMeshProUGUI), typeof(TextMeshPro) })
            {
                harmony.Patch(AccessTools.Method(type, "SetArraySizes"), new HarmonyMethod(typeof(EmojiTmp), nameof(Parse)));
                harmony.Patch(AccessTools.Method(type, "GenerateTextMesh"), new HarmonyMethod(typeof(EmojiTmp), nameof(BeginMesh)), new HarmonyMethod(typeof(EmojiTmp), nameof(EndMesh)));
                harmony.Patch(AccessTools.Method(type, "OnDestroy"), new HarmonyMethod(typeof(EmojiTmp), nameof(Destroy)));
            }
            EmojiTmpInput.Install(harmony);
            installed = true;
        }
        private static int Code(EmojiUnicode.Image image)
        { return PrivateBase + image.Page * 676 + ((image.Y - 2) / 76) * 26 + (image.X - 2) / 76; }
        private static TMP_SpriteAsset Page(int page)
        {
            TMP_SpriteAsset asset;
            if (pages.TryGetValue(page, out asset)) return asset;
            asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>(); asset.name = "YxEmojiTMP-" + page;
            asset.spriteSheet = EmojiAtlas.Get(page); asset.spriteInfoList = new List<TMP_Sprite>();
            asset.fallbackSpriteAssets = new List<TMP_SpriteAsset>();
            Shader shader = Shader.Find("TextMeshPro/Sprite");
            if (shader == null) shader = Shader.Find("UI/Default");
            asset.material = new Material(shader); asset.material.name = asset.name; asset.material.mainTexture = asset.spriteSheet;
            var seen = new HashSet<int>();
            foreach (var image in EmojiUnicode.Images)
            {
                int code = Code(image);
                if (image.Page != page || !seen.Add(code)) continue;
                asset.spriteInfoList.Add(new TMP_Sprite { id = asset.spriteInfoList.Count, name = "emoji" + code,
                    hashCode = code, unicode = code, x = image.X, y = 2048 - image.Y - 72,
                    width = 72, height = 72, xOffset = 0, yOffset = 65, xAdvance = 72, scale = 1 });
            }
            asset.UpdateLookupTables(); pages.Add(page, asset); return asset;
        }
        private static State Get(TMP_Text text)
        {
            State state;
            if (!states.TryGetValue(text, out state)) { state = new State(); states.Add(text, state); }
            return state;
        }
        private static void Fallback(TMP_Text text, State state, HashSet<int> used)
        {
            if (state.Root == null || text.spriteAsset != state.Root)
            {
                if (state.Root != null) UnityEngine.Object.Destroy(state.Root);
                state.Original = text.spriteAsset;
                TMP_SpriteAsset basis = state.Original != null ? state.Original : TMP_Settings.defaultSpriteAsset;
                state.Root = basis != null ? UnityEngine.Object.Instantiate(basis) : ScriptableObject.CreateInstance<TMP_SpriteAsset>();
                state.Root.name = "YxEmojiTMPFallback";
                state.Root.spriteInfoList = basis != null ? new List<TMP_Sprite>(basis.spriteInfoList) : new List<TMP_Sprite>();
                state.Root.fallbackSpriteAssets = basis != null && basis.fallbackSpriteAssets != null
                    ? new List<TMP_SpriteAsset>(basis.fallbackSpriteAssets) : new List<TMP_SpriteAsset>();
                state.Root.UpdateLookupTables();
                // Setting the public property marks parsing dirty while already
                // parsing. Preserve the native dirty-state instead.
                spriteField.SetValue(text, state.Root);
            }
            foreach (int page in used)
            {
                var asset = Page(page);
                if (!state.Root.fallbackSpriteAssets.Contains(asset)) state.Root.fallbackSpriteAssets.Add(asset);
            }
        }
        private static void Parse(TMP_Text __instance, ref int[] __0)
        {
            if (__0 == null) return;
            State previous;
            states.TryGetValue(__instance, out previous);
            var raw = new StringBuilder();
            bool convertedAlready = false;
            for (int i = 0; i < __0.Length && __0[i] != 0; i++)
            {
                int cp = __0[i];
                if (cp >= PrivateBase && cp < PrivateBase + 4056) convertedAlready = true;
                if (cp < 0 || cp > 0x10FFFF) cp = 0xFFFD;
                raw.Append(cp > 0xFFFF ? char.ConvertFromUtf32(cp) : ((char)cp).ToString());
            }
            string text = raw.ToString();
            if (!EmojiModGui.ContainsEmoji(text))
            { if (!convertedAlready && previous != null) previous.Maps.Remove(__0); return; }
            var converted = new List<int>(); var map = new List<int>(); var used = new HashSet<int>();
            int offset = 0, tagEnd = -1;
            foreach (string element in EmojiUnicode.TextElements(text))
            {
                if (__instance.richText && offset >= tagEnd && text[offset] == '<')
                { int end = text.IndexOf('>', offset); if (end >= 0) tagEnd = end + 1; }
                EmojiUnicode.Image image;
                if (offset >= tagEnd && EmojiUnicode.TryImage(element, out image))
                { converted.Add(Code(image)); map.Add(offset); used.Add(image.Page); }
                else for (int j = 0; j < element.Length;)
                {
                    int cp = EmojiUnicode.Scalar(element, j); converted.Add(cp); map.Add(offset + j); j += cp > 0xFFFF ? 2 : 1;
                }
                offset += element.Length;
            }
            if (used.Count == 0) return;
            converted.Add(0); map.Add(text.Length);
            var state = Get(__instance); Fallback(__instance, state, used);
            if (state.Maps.Count >= 4) state.Maps.Clear();
            // SetArraySizes receives the array by value. Keep its identity:
            // GenerateTextMesh later reads the owning m_char_buffer field.
            // Replacing only the argument would size one text and render another.
            for (int i = 0; i < converted.Count; i++) __0[i] = converted[i];
            state.Maps[__0] = map.ToArray();
        }
        private static void BeginMesh(TMP_Text __instance) { State state; if (states.TryGetValue(__instance, out state)) state.Depth++; }
        private static void EndMesh(TMP_Text __instance)
        {
            State state;
            if (!states.TryGetValue(__instance, out state) || --state.Depth > 0) return;
            state.Depth = 0;
            int[] map;
            var buffer = (int[])bufferField.GetValue(__instance);
            if (buffer == null || !state.Maps.TryGetValue(buffer, out map)) return;
            var info = __instance.textInfo; bool colors = false;
            for (int i = 0; i < info.characterCount; i++)
            {
                var ch = info.characterInfo[i];
                if (ch.index >= 0 && ch.index < map.Length) info.characterInfo[i].index = map[ch.index];
                if (ch.elementType != TMP_TextElementType.Sprite || ch.spriteAsset == null || !pages.ContainsValue(ch.spriteAsset) || !ch.isVisible) continue;
                var rgba = info.meshInfo[ch.materialReferenceIndex].colors32;
                for (int j = 0; j < 4 && ch.vertexIndex + j < rgba.Length; j++)
                { Color32 c = rgba[ch.vertexIndex + j]; c.r = c.g = c.b = 255; rgba[ch.vertexIndex + j] = c; }
                colors = true;
            }
            if (colors) __instance.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
        }
        private static void Destroy(TMP_Text __instance)
        {
            State state;
            if (!states.TryGetValue(__instance, out state)) return;
            if (state.Root != null) UnityEngine.Object.Destroy(state.Root);
            states.Remove(__instance);
        }
        internal static void Release()
        {
            foreach (var asset in pages.Values) { UnityEngine.Object.Destroy(asset.material); UnityEngine.Object.Destroy(asset); }
            pages.Clear();
        }
    }

    [Obfuscation(Exclude = true, Feature = "renaming,hidemethods", ApplyToMembers = true)]
    internal static class EmojiTmpInput
    {
        private static readonly FieldInfo raw = AccessTools.Field(typeof(TMP_InputField), "m_Text");
        private static readonly FieldInfo anchor = AccessTools.Field(typeof(TMP_InputField), "m_StringPosition");
        private static readonly FieldInfo focus = AccessTools.Field(typeof(TMP_InputField), "m_StringSelectPosition");
        private static readonly MethodInfo changed = AccessTools.Method(typeof(TMP_InputField), "SendOnValueChangedAndUpdateLabel");
        private static readonly MethodInfo caretIndex = AccessTools.Method(typeof(TMP_InputField), "GetCaretPositionFromStringIndex");
        private static readonly FieldInfo caret = AccessTools.Field(typeof(TMP_InputField), "m_CaretPosition");
        private static readonly FieldInfo caretFocus = AccessTools.Field(typeof(TMP_InputField), "m_CaretSelectPosition");
        private static readonly Dictionary<TMP_InputField, char> high = new Dictionary<TMP_InputField, char>();
        private static readonly Dictionary<TMP_InputField, int> composingFrames = new Dictionary<TMP_InputField, int>();
        private static bool Free(TMP_InputField field)
        { return field.characterValidation == TMP_InputField.CharacterValidation.None && field.onValidateInput == null && field.inputType != TMP_InputField.InputType.Password; }
        internal static void Install(Harmony harmony)
        {
            foreach (string name in new[] { "MoveLeft", "MoveRight", "Backspace", "ForwardSpace", "Delete" })
                harmony.Patch(AccessTools.Method(typeof(TMP_InputField), name), new HarmonyMethod(typeof(EmojiTmpInput), name));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "Append", new[] { typeof(string) }), new HarmonyMethod(typeof(EmojiTmpInput), nameof(AppendString)));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "Append", new[] { typeof(char) }), new HarmonyMethod(typeof(EmojiTmpInput), nameof(AppendChar)));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "KeyPressed"), new HarmonyMethod(typeof(EmojiTmpInput), nameof(Key)), new HarmonyMethod(typeof(EmojiTmpInput), nameof(Snap)));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "OnPointerDown"), postfix: new HarmonyMethod(typeof(EmojiTmpInput), nameof(Snap)));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "OnDrag"), postfix: new HarmonyMethod(typeof(EmojiTmpInput), nameof(Snap)));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "OnDisable"), postfix: new HarmonyMethod(typeof(EmojiTmpInput), nameof(Disabled)));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "IsValidChar"), new HarmonyMethod(typeof(EmojiTmpInput), nameof(Valid)));
            harmony.Patch(AccessTools.PropertySetter(typeof(TMP_InputField), "text"), new HarmonyMethod(typeof(EmojiTmpInput), nameof(Bounded)));
            harmony.Patch(AccessTools.Method(typeof(TMP_InputField), "UpdateLabel"), postfix: new HarmonyMethod(typeof(EmojiTmpInput), nameof(Composition)));
        }
        private static int A(TMP_InputField field) { return (int)anchor.GetValue(field); }
        private static int F(TMP_InputField field) { return (int)focus.GetValue(field); }
        private static int Floor(string text, int position)
        { int result = 0; foreach (int n in EmojiUnicode.Boundaries(text)) { if (n > position) break; result = n; } return result; }
        private static int Ceil(string text, int position)
        { foreach (int n in EmojiUnicode.Boundaries(text)) if (n >= position) return n; return text.Length; }
        private static void Set(TMP_InputField field, int a, int f)
        {
            anchor.SetValue(field, a); focus.SetValue(field, f);
            caret.SetValue(field, (int)caretIndex.Invoke(field, new object[] { a }));
            caretFocus.SetValue(field, (int)caretIndex.Invoke(field, new object[] { f }));
        }
        private static void Snap(TMP_InputField __instance)
        { if (Free(__instance) && string.IsNullOrEmpty(Input.compositionString)) Set(__instance, Floor(__instance.text, A(__instance)), Floor(__instance.text, F(__instance))); }
        private static bool MoveLeft(TMP_InputField __instance, bool __0, bool __1) { return Move(__instance, __0, __1, false); }
        private static bool MoveRight(TMP_InputField __instance, bool __0, bool __1) { return Move(__instance, __0, __1, true); }
        private static bool Move(TMP_InputField field, bool shift, bool ctrl, bool right)
        {
            if (!Free(field) || ctrl) return true;
            int a = A(field), f = F(field); string text = field.text;
            if (a != f && !shift) f = right ? Math.Max(a, f) : Math.Min(a, f);
            else f = right ? Ceil(text, f + 1) : Floor(text, f - 1);
            Set(field, shift ? a : f, f); return false;
        }
        private static void Range(TMP_InputField field, out int start, out int end)
        { start = Floor(field.text, Math.Min(A(field), F(field))); end = Ceil(field.text, Math.Max(A(field), F(field))); }
        private static bool Backspace(TMP_InputField __instance) { return Remove(__instance, -1, true); }
        private static bool ForwardSpace(TMP_InputField __instance) { return Remove(__instance, 1, true); }
        private static bool Delete(TMP_InputField __instance) { return Remove(__instance, 0, false); }
        private static bool Remove(TMP_InputField field, int direction, bool notify)
        {
            if (!Free(field)) return true;
            if (field.readOnly) return false;
            int start, end; Range(field, out start, out end);
            if (start == end)
            { if (direction < 0) start = Floor(field.text, start - 1); else if (direction > 0) end = Ceil(field.text, end + 1); }
            if (start != end) { raw.SetValue(field, field.text.Remove(start, end - start)); Set(field, start, start); if (notify) changed.Invoke(field, null); }
            return false;
        }
        private static bool AppendString(TMP_InputField __instance, string __0)
        {
            if (!Free(__instance)) return true;
            Snap(__instance);
            high.Remove(__instance); Insert(__instance, __0); return false;
        }
        private static bool AppendChar(TMP_InputField __instance, char __0)
        {
            if (!Free(__instance)) return true;
            if (__instance.readOnly) return false;
            if (char.IsHighSurrogate(__0)) { high[__instance] = __0; return false; }
            char first;
            if (char.IsLowSurrogate(__0))
            { if (high.TryGetValue(__instance, out first)) { high.Remove(__instance); Insert(__instance, new string(new[] { first, __0 })); } return false; }
            high.Remove(__instance); Insert(__instance, __0.ToString()); return false;
        }
        private static void Insert(TMP_InputField field, string value)
        {
            if (field.readOnly || string.IsNullOrEmpty(value)) return;
            value = EmojiUnicode.CleanInput(value, field.lineType != TMP_InputField.LineType.SingleLine);
            int start, end; Range(field, out start, out end);
            string text = field.text.Remove(start, end - start);
            if (field.characterLimit > 0)
            {
                int available = Math.Max(0, field.characterLimit - text.Length);
                value = value.Substring(0, Floor(value, available));
            }
            if (value.Length == 0) return;
            text = text.Insert(start, value); raw.SetValue(field, text); int endPosition = Ceil(text, start + value.Length); Set(field, endPosition, endPosition); changed.Invoke(field, null);
        }
        private static bool Key(TMP_InputField __instance, Event __0)
        {
            if (!Free(__instance)) return true;
            Snap(__instance);
            int last;
            bool composing = !string.IsNullOrEmpty(Input.compositionString) || composingFrames.TryGetValue(__instance, out last) && last >= Time.frameCount - 1;
            if (composing && (__0.keyCode == KeyCode.Return || __0.keyCode == KeyCode.KeypadEnter))
            { return false; } // native EditState.Continue is zero
            if (__0.character == '\0' && __0.keyCode != KeyCode.None) high.Remove(__instance);
            return true;
        }
        private static bool Valid(TMP_InputField __instance, char __0, ref bool __result)
        {
            if (!Free(__instance)) return true;
            EmojiUnicode.Image image;
            if (char.IsSurrogate(__0) || __0 == '\u200D' || EmojiUnicode.Has("Extend", __0) || EmojiUnicode.TryImage(__0.ToString(), out image))
            { __result = true; return false; }
            return true;
        }
        private static void Bounded(TMP_InputField __instance, ref string __0)
        {
            if (!Free(__instance) || __0 == null) return;
            __0 = EmojiUnicode.CleanInput(__0, __instance.lineType != TMP_InputField.LineType.SingleLine);
            if (__instance.characterLimit > 0 && __0.Length > __instance.characterLimit) __0 = __0.Substring(0, Floor(__0, __instance.characterLimit));
        }
        private static void Composition(TMP_InputField __instance)
        { if (Free(__instance) && !string.IsNullOrEmpty(Input.compositionString)) composingFrames[__instance] = Time.frameCount; }
        private static void Disabled(TMP_InputField __instance) { high.Remove(__instance); composingFrames.Remove(__instance); }
    }
}
