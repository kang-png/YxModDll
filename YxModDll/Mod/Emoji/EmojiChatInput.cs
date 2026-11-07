using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace YxModDll.Mod.Emoji
{
    // Native activation/IME ownership stays with InputField. Only this one field
    // routes editing, hit testing and drawing through the shared Unicode layout.
    [Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal sealed class EmojiChatInput : MonoBehaviour
    {
        private static readonly Dictionary<InputField, EmojiChatInput> attached = new Dictionary<InputField, EmojiChatInput>();
        private static readonly FieldInfo nativeText = AccessTools.Field(typeof(InputField), "m_Text");
        private static readonly FieldInfo nativeCaret = AccessTools.Field(typeof(InputField), "m_CachedInputRenderer");
        private static readonly MethodInfo valueChanged = AccessTools.Method(typeof(InputField), "SendOnValueChanged");
        private static bool patched;
        private static readonly ChatInputHistory history = new ChatInputHistory();
        private InputField input;
        internal EmojiText Display;
        private EmojiInputSelection selection;
        private readonly Event processing = new Event();
        private char pendingHigh;
        private int anchor, focus, lastCompositionFrame = -10, pendingClick = -1;
        private string shown;
        private int shownAnchor = -1, shownFocus = -1;
        private bool wasFocused;
        private bool nativeEditor;

        internal static void BeginChat() { history.Reset(); }
        internal static void RememberChat(string text) { history.Remember(text); }
        internal static void SetChatText(string text)
        {
            if (NetChat.instance == null || NetChat.instance.input == null) return;
            InputField field = NetChat.instance.input;
            field.text = text ?? string.Empty;
            if (attached.TryGetValue(field, out EmojiChatInput bridge))
            {
                bridge.anchor = bridge.focus = field.text.Length;
                if (!field.isFocused) bridge.pendingClick = field.text.Length;
                bridge.pendingHigh = '\0'; bridge.SyncSelection(); bridge.Refresh();
            }
            field.ActivateInputField();
        }

        internal static void AttachNative(InputField field)
        {
            if (field == null || attached.ContainsKey(field) || field.GetComponentInParent<NetChat>() != null) return;
            Attach(field);
            EmojiChatInput bridge;
            if (attached.TryGetValue(field, out bridge))
            {
                bridge.nativeEditor = true;
                bridge.Display.horizontalOverflow = field.multiLine ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
                bridge.Refresh();
            }
        }

        internal static void Attach(InputField field)
        {
            if (field == null || field.textComponent == null || attached.ContainsKey(field)) return;
            InstallPatches();
            var bridge = field.gameObject.AddComponent<EmojiChatInput>();
            bridge.input = field;
            attached.Add(field, bridge);
            Text old = field.textComponent;
            var viewport = new GameObject("EmojiInputViewport", typeof(RectTransform), typeof(RectMask2D));
            viewport.transform.SetParent(old.transform.parent, false);
            var vp = (RectTransform)viewport.transform;
            var original = old.rectTransform;
            vp.anchorMin = original.anchorMin; vp.anchorMax = original.anchorMax;
            vp.pivot = original.pivot; vp.sizeDelta = original.sizeDelta; vp.anchoredPosition = original.anchoredPosition;
            vp.localRotation = original.localRotation; vp.localScale = original.localScale;
            var highlight = new GameObject("EmojiSelection", typeof(RectTransform));
            highlight.transform.SetParent(vp, false);
            Stretch((RectTransform)highlight.transform);
            bridge.selection = highlight.AddComponent<EmojiInputSelection>();
            bridge.selection.Owner = bridge; bridge.selection.raycastTarget = false;
            var text = new GameObject("EmojiInputText", typeof(RectTransform));
            text.transform.SetParent(vp, false); Stretch((RectTransform)text.transform);
            bridge.Display = text.AddComponent<EmojiText>();
            bridge.Display.font = old.font; bridge.Display.fontSize = old.fontSize;
            bridge.Display.fontStyle = old.fontStyle; bridge.Display.color = old.color;
            bridge.Display.alignment = old.alignment; bridge.Display.supportRichText = false;
            bridge.Display.horizontalOverflow = HorizontalWrapMode.Overflow;
            bridge.Display.verticalOverflow = VerticalWrapMode.Overflow;
            bridge.Display.raycastTarget = false;
            old.enabled = false;
            field.textComponent = bridge.Display;
            bridge.anchor = bridge.focus = field.text.Length;
            bridge.Refresh();
        }

        private static void Stretch(RectTransform rt)
        { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.pivot = new Vector2(.5f, .5f); }

        private static void InstallPatches()
        {
            if (patched) return;
            var harmony = new Harmony("YxMod.EmojiChatInput");
            Patch(harmony, "OnUpdateSelected", nameof(KeysPrefix));
            Patch(harmony, "UpdateLabel", nameof(LabelPrefix));
            Patch(harmony, "UpdateGeometry", nameof(GeometryPrefix));
            Patch(harmony, "OnPointerDown", nameof(PointerPrefix));
            Patch(harmony, "OnDrag", nameof(DragPrefix));
            harmony.Patch(AccessTools.PropertySetter(typeof(InputField), "text"), new HarmonyMethod(typeof(EmojiChatInput), nameof(BoundedText)));
            patched = true;
        }
        private static void BoundedText(InputField __instance, ref string __0)
        {
            if (__0 == null || __instance.characterValidation != InputField.CharacterValidation.None || __instance.onValidateInput != null || __instance.inputType == InputField.InputType.Password) return;
            __0 = EmojiUnicode.CleanInput(__0, __instance.multiLine);
            if (__instance.characterLimit > 0 && __0.Length > __instance.characterLimit)
                __0 = __0.Substring(0, EmojiUnicode.Floor(__0, __instance.characterLimit));
        }
        private static void Patch(Harmony harmony, string original, string prefix)
        {
            harmony.Patch(AccessTools.Method(typeof(InputField), original), new HarmonyMethod(typeof(EmojiChatInput), prefix));
        }
        private static bool KeysPrefix(InputField __instance, BaseEventData eventData)
        {
            EmojiChatInput bridge;
            if (!attached.TryGetValue(__instance, out bridge)) return true;
            bridge.ProcessKeys(eventData); return false;
        }
        private static bool LabelPrefix(InputField __instance)
        {
            EmojiChatInput bridge;
            if (!attached.TryGetValue(__instance, out bridge)) return true;
            if (bridge.Display != null) bridge.Refresh();
            return false;
        }
        private static bool GeometryPrefix(InputField __instance) { return !attached.ContainsKey(__instance); }
        private static bool PointerPrefix(InputField __instance, PointerEventData eventData)
        {
            EmojiChatInput bridge;
            if (!attached.TryGetValue(__instance, out bridge)) return true;
            bridge.Pointer(eventData, false); return false;
        }
        private static bool DragPrefix(InputField __instance, PointerEventData eventData)
        {
            EmojiChatInput bridge;
            if (!attached.TryGetValue(__instance, out bridge)) return true;
            bridge.Pointer(eventData, true); return false;
        }

        internal static bool IsComposing(InputField field)
        {
            EmojiChatInput bridge;
            return !string.IsNullOrEmpty(Input.compositionString) ||
                field != null && attached.TryGetValue(field, out bridge) && bridge.lastCompositionFrame >= Time.frameCount - 1;
        }

        private void Pointer(PointerEventData data, bool drag)
        {
            if (data.button != PointerEventData.InputButton.Left || !input.IsInteractable()) return;
            GUIUtility.keyboardControl = 0;
            EmojiHistoryView.ClearFocus();
            if (!drag)
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(input.gameObject, data);
                input.ActivateInputField();
            }
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Display.rectTransform, data.position, data.pressEventCamera, out local)) return;
            int index = Display.Hit(ref local);
            if (!drag && !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift)) anchor = index;
            focus = index;
            if (!input.isFocused) pendingClick = index;
            SyncSelection(); Refresh();
        }

        private void ProcessKeys(BaseEventData data)
        {
            if (!input.isFocused || EmojiHistoryView.HasFocus || (!nativeEditor && (EmojiManager.IsOpen || ChatMessageView.HasPopup))) return;
            while (Event.PopEvent(processing))
                if (processing.rawType == EventType.KeyDown) ProcessKey(processing);
            data.Use();
        }

        internal void ProcessKey(Event keyEvent)
        {
            bool ctrl = keyEvent.control || keyEvent.command, shift = keyEvent.shift;
            KeyCode key = keyEvent.keyCode;
            if (ctrl || key == KeyCode.Backspace || key == KeyCode.Delete || key == KeyCode.LeftArrow || key == KeyCode.RightArrow || key == KeyCode.Home || key == KeyCode.End)
                pendingHigh = '\0';
            if (IsComposing(input))
            {
                // Composition is drawn but never copied into committed text.
                // Commit character events still need to pass through.
                if (key == KeyCode.Return || key == KeyCode.KeypadEnter || key == KeyCode.Escape || key == KeyCode.Backspace || key == KeyCode.Delete || key == KeyCode.LeftArrow || key == KeyCode.RightArrow || key == KeyCode.UpArrow || key == KeyCode.DownArrow || key == KeyCode.PageUp || key == KeyCode.PageDown || key == KeyCode.Home || key == KeyCode.End) return;
            }
            if (!nativeEditor && HookNetChat.instance != null && HookNetChat.instance.HandleScrollKey(key, ctrl))
            { keyEvent.Use(); return; }
            if (!nativeEditor && !ctrl && !shift && (key == KeyCode.UpArrow || key == KeyCode.DownArrow))
            {
                SetChatText(history.Move(input.text, key == KeyCode.UpArrow));
                keyEvent.Use(); return;
            }
            if (ctrl && key == KeyCode.A) { anchor = 0; focus = input.text.Length; }
            else if (ctrl && (key == KeyCode.C || key == KeyCode.X))
            {
                int first = Math.Min(anchor, focus), last = Math.Max(anchor, focus);
                GUIUtility.systemCopyBuffer = input.text.Substring(first, last - first);
                if (key == KeyCode.X) Insert(string.Empty);
            }
            else if (ctrl && key == KeyCode.V)
            {
                pendingHigh = '\0';
                if (!nativeEditor && EmojiManager.TryPasteFromChat()) { keyEvent.Use(); return; }
                Insert(EmojiUnicode.CleanInput(GUIUtility.systemCopyBuffer ?? "", nativeEditor && input.multiLine));
            }
            else if (key == KeyCode.Backspace || key == KeyCode.Delete)
            {
                if (anchor == focus)
                {
                    if (key == KeyCode.Backspace) anchor = EmojiUnicode.Previous(input.text, focus);
                    else focus = EmojiUnicode.Next(input.text, focus);
                }
                Insert(string.Empty);
            }
            else if (key == KeyCode.LeftArrow || key == KeyCode.RightArrow)
            {
                if (!shift && anchor != focus) focus = key == KeyCode.LeftArrow ? Math.Min(anchor, focus) : Math.Max(anchor, focus);
                else if (ctrl) focus = WordBoundary(input.text, focus, key == KeyCode.RightArrow);
                else focus = key == KeyCode.LeftArrow ? EmojiUnicode.Previous(input.text, focus) : EmojiUnicode.Next(input.text, focus);
                if (!shift) anchor = focus;
            }
            else if (key == KeyCode.Home || key == KeyCode.End || key == KeyCode.UpArrow || key == KeyCode.DownArrow)
            {
                if (nativeEditor && input.multiLine && !ctrl)
                {
                    float x, y, h; Display.Layout.Caret(focus, out x, out y, out h);
                    if (key == KeyCode.UpArrow || key == KeyCode.DownArrow) focus = Display.Layout.Hit(x, y + (key == KeyCode.UpArrow ? -h * .5f : h * 1.5f));
                    else focus = Display.Layout.Hit(key == KeyCode.Home ? -1 : float.MaxValue, y + h * .5f);
                }
                else focus = key == KeyCode.Home || key == KeyCode.UpArrow ? 0 : input.text.Length;
                if (!shift) anchor = focus;
            }
            else if (nativeEditor && (key == KeyCode.Return || key == KeyCode.KeypadEnter))
            {
                if (input.lineType == InputField.LineType.MultiLineNewline) Insert("\n");
                else input.DeactivateInputField();
            }
            else if (nativeEditor && key == KeyCode.Escape)
            { AccessTools.Field(typeof(InputField), "m_WasCanceled").SetValue(input, true); input.DeactivateInputField(); }
            else if (!ctrl && key != KeyCode.Return && key != KeyCode.KeypadEnter && key != KeyCode.Escape)
            {
                char c = keyEvent.character;
                if (char.IsHighSurrogate(c)) pendingHigh = c;
                else if (char.IsLowSurrogate(c))
                {
                    if (pendingHigh != '\0') Insert(new string(new[] { pendingHigh, c }));
                    pendingHigh = '\0';
                }
                else if (c >= ' ') { pendingHigh = '\0'; Insert(c.ToString()); }
            }
            SyncSelection(); Refresh();
        }

        private static int WordBoundary(string text, int position, bool forward)
        {
            int cursor = position;
            do
            {
                int next = forward ? EmojiUnicode.Next(text, cursor) : EmojiUnicode.Previous(text, cursor);
                if (next == cursor) break;
                cursor = next;
                if (cursor == 0 || cursor == text.Length || char.IsWhiteSpace(text[cursor])) break;
            } while (true);
            return cursor;
        }

        private void Insert(string value)
        {
            if (input.readOnly) return;
            string changed = EmojiUnicode.ReplaceSelection(input.text, ref anchor, ref focus, value, input.characterLimit);
            if (changed == input.text) return;
            // InputField.text runs legacy validation one UTF-16 char at a time.
            // Our input has already been cleaned and bounded as whole clusters.
            nativeText.SetValue(input, changed);
            SyncSelection();
            valueChanged.Invoke(input, null);
        }
        private void SyncSelection()
        {
            input.selectionAnchorPosition = anchor; input.selectionFocusPosition = focus;
        }

        private void LateUpdate()
        {
            if (input == null) return;
            bool focused = input.isFocused;
            if (focused && !wasFocused)
            {
                anchor = pendingClick >= 0 ? pendingClick : input.selectionAnchorPosition;
                focus = pendingClick >= 0 ? pendingClick : input.selectionFocusPosition;
                pendingClick = -1;
            }
            if (!focused) { pendingHigh = '\0'; anchor = focus = input.text.Length; }
            wasFocused = focused;
            Refresh();
            selection.SetVerticesDirty(); // caret blink only; layout is cached
            CanvasRenderer native = nativeCaret.GetValue(input) as CanvasRenderer;
            if (native != null) native.Clear();
        }

        private void Refresh()
        {
            if (Display == null || input == null) return;
            string raw = input.text ?? string.Empty;
            anchor = EmojiUnicode.Floor(raw, anchor); focus = EmojiUnicode.Floor(raw, focus);
            string composition = input.isFocused ? Input.compositionString ?? string.Empty : string.Empty;
            if (composition.Length > 0) lastCompositionFrame = Time.frameCount;
            string visible = composition.Length == 0 ? raw : raw.Insert(focus, composition);
            if (input.placeholder != null) input.placeholder.enabled = visible.Length == 0;
            if (shown != visible) { Display.text = visible; shown = visible; }
            int caret = focus + composition.Length;
            float x, y, height;
            Display.Layout.Caret(caret, out x, out y, out height);
            float width = Mathf.Max(1, Display.rectTransform.rect.width);
            float scroll = Display.ScrollX;
            if (x - scroll > width - 2) scroll = x - width + 2;
            if (x - scroll < 0) scroll = x;
            scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, Display.Layout.Width - width + 2));
            if (Display.ScrollX != scroll) { Display.ScrollX = scroll; Display.SetVerticesDirty(); }
            if (nativeEditor && input.multiLine)
            {
                float viewHeight = Mathf.Max(1, Display.rectTransform.rect.height), sy = Display.ScrollY;
                if (y - sy < 0) sy = y;
                if (y + height - sy > viewHeight) sy = y + height - viewHeight;
                sy = Mathf.Clamp(sy, 0, Mathf.Max(0, Display.Layout.Height - viewHeight));
                if (Display.ScrollY != sy) { Display.ScrollY = sy; Display.SetVerticesDirty(); }
            }
            if (shownAnchor != anchor || shownFocus != focus)
            { shownAnchor = anchor; shownFocus = focus; if (selection != null) selection.SetVerticesDirty(); }
            SyncSelection();
            if (input.isFocused)
            {
                Canvas canvas = Display.canvas;
                Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, Display.rectTransform.TransformPoint(Display.LocalCaret(caret)));
                Input.compositionCursorPos = new Vector2(point.x, Screen.height - point.y + height);
            }
        }

        internal void PopulateSelection(VertexHelper vh)
        {
            vh.Clear();
            if (!input.isFocused || EmojiHistoryView.HasFocus) return;
            var layout = Display.Layout;
            int first = Math.Min(anchor, focus), last = Math.Max(anchor, focus);
            foreach (var u in layout.Units)
            {
                if (u.Start >= last || u.Start + u.Length <= first) continue;
                Vector2 point = Display.LocalCaret(u.Start);
                Color c = input.selectionColor;
                Solid(vh, point.x, point.y, point.x + u.Width, point.y - u.Height, EmojiFont.ColorValue(c.r, c.g, c.b, c.a));
            }
            if (first == last && Time.unscaledTime % 1f < .55f)
            {
                int caret = focus + (Input.compositionString ?? "").Length;
                Vector2 point = Display.LocalCaret(caret);
                float x, y, height; layout.Caret(caret, out x, out y, out height);
                Color c = Display.color;
                Solid(vh, point.x, point.y, point.x + Mathf.Max(1, input.caretWidth), point.y - height, EmojiFont.ColorValue(c.r, c.g, c.b, c.a));
            }
        }
        private static void Solid(VertexHelper vh, float left, float top, float right, float bottom, uint color)
        { Vector2 uv = Vector2.zero; EmojiFont.Quad(vh, left, top, right, bottom, ref uv, ref uv, ref uv, ref uv, color); }
        private void OnDestroy() { if (input != null) attached.Remove(input); }
    }

    [Obfuscation(Exclude = true, Feature = "renaming", ApplyToMembers = true)]
    internal sealed class EmojiInputSelection : MaskableGraphic
    {
        internal EmojiChatInput Owner;
        protected override void OnPopulateMesh(VertexHelper vh) { if (Owner != null) Owner.PopulateSelection(vh); else vh.Clear(); }
    }
}
