using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Compare the actual glyph texel density with native Text inside Unity.
internal static class EmojiTextScaleChecks
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run(Assembly product, Action<bool, string> check, Action<string> log)
    {
        Type type = product.GetType("YxModDll.Mod.Emoji.EmojiText", true);
        Type fonts = product.GetType("YxModDll.Mod.Emoji.EmojiFont", true);
        var root = new GameObject("TextScaleFixture", typeof(RectTransform), typeof(Canvas));
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var nativeObject = new GameObject("Native", typeof(RectTransform), typeof(Text));
        nativeObject.transform.SetParent(root.transform, false);
        var emojiObject = new GameObject("Emoji", typeof(RectTransform)); emojiObject.transform.SetParent(root.transform, false);
        Text native = nativeObject.GetComponent<Text>(), emoji = (Text)emojiObject.AddComponent(type);
        native.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        emoji.font = (Font)fonts.GetMethod("Rendering", All).Invoke(null, new object[] { native.font });
        foreach (Text text in new[] { native, emoji })
        {
            text.fontSize = 16; text.alignment = TextAnchor.UpperLeft; text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.rectTransform.sizeDelta = new Vector2(400, 100); text.text = "H";
        }
        try
        {
            foreach (float scale in new[] { 2f, 1f, 1.25f, .75f, 1.5f, 3f, 1f })
            {
                canvas.scaleFactor = scale;
                float nativeDensity = Density(native, typeof(Text)), emojiDensity = Density(emoji, type);
                log(string.Format("TEXT_SCALE {0}: native={1:F3}, emoji={2:F3}", scale, nativeDensity, emojiDensity));
                check(Math.Abs(nativeDensity - 1) < .01f && Math.Abs(emojiDensity - nativeDensity) < .01f,
                    "画布缩放 " + scale + " 时聊天字形与原版保持相同像素密度");
                native.text = emoji.text = "测";
                check(Math.Abs(Density(native, typeof(Text)) - Density(emoji, type)) < .01f,
                    "缩放 " + scale + " 的中文回退字形与原版保持相同像素密度");
                foreach (string styled in new[] { "<size=24>H</size>", "<b>H</b>", "<i>H</i>" })
                {
                    native.text = emoji.text = styled;
                    check(Math.Abs(Density(native, typeof(Text)) - Density(emoji, type)) < .01f,
                        "缩放 " + scale + " 的富文本字形保持清晰：" + styled);
                }
                emoji.text = "H😀H";
                object layout = type.GetProperty("Layout", All).GetValue(emoji, null);
                var units = (System.Collections.IList)layout.GetType().GetField("Units", All).GetValue(layout);
                object first = units[0], sprite = units[1]; Type unit = first.GetType();
                CharacterInfo glyph; int rasterSize = Mathf.RoundToInt(16 * scale);
                check(emoji.font.GetCharacterInfo('H', out glyph, rasterSize, FontStyle.Normal)
                    && Math.Abs((float)unit.GetField("Width", All).GetValue(first) - glyph.advance / scale) < .01f,
                    "缩放 " + scale + " 的文字宽度按屏幕字形换算回 UI 单位");
                check(Math.Abs((float)unit.GetField("Width", All).GetValue(sprite) - 16) < .01f,
                    "缩放 " + scale + " 不改变 emoji 的逻辑尺寸");
                native.text = emoji.text = "H";
            }
            object previous = type.GetProperty("Layout", All).GetValue(emoji, null);
            canvas.scaleFactor = 2;
            check(!ReferenceEquals(previous, type.GetProperty("Layout", All).GetValue(emoji, null)),
                "文本不变时修改画布缩放也会更新布局和字形尺寸");
            canvas.pixelPerfect = true; canvas.scaleFactor = 1.25f;
            native.fontSize = emoji.fontSize = 17; native.text = emoji.text = "H";
            native.rectTransform.anchoredPosition = emoji.rectTransform.anchoredPosition = new Vector2(2.33f, 1.17f);
            Canvas.ForceUpdateCanvases();
            log("PIXEL_SNAP native=" + SnapError(native, typeof(Text)) + ", emoji=" + SnapError(emoji, type));
            check(SnapError(native, typeof(Text)) < .01f && SnapError(emoji, type) < .01f,
                "Canvas 开启像素对齐时，emoji 文字与原版一样对齐屏幕像素网格");
            emoji.text = "H😀H";
            using (var vh = new VertexHelper()) type.GetMethod("Populate", All).Invoke(emoji, new object[] { vh, true });
            foreach (int index in new[] { 0, 1, 3 })
            {
                Vector2 caret = (Vector2)type.GetMethod("LocalCaret", All).Invoke(emoji, new object[] { index }); caret.y -= 1;
                check((int)type.GetMethod("Hit", All).Invoke(emoji, new object[] { caret }) == index,
                    "像素对齐后光标位置和鼠标命中保持一致：" + index);
            }
        }
        finally { UnityEngine.Object.Destroy(root); }
    }

    static float SnapError(Text text, Type type)
    {
        using (var vh = new VertexHelper())
        {
            type.GetMethod("OnPopulateMesh", All, null, new[] { typeof(VertexHelper) }, null).Invoke(text, new object[] { vh });
            var vertex = UIVertex.simpleVert; vh.PopulateUIVertex(ref vertex, 0);
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, text.rectTransform.TransformPoint(vertex.position));
            return Math.Abs(point.x - Mathf.Round(point.x)) + Math.Abs(point.y - Mathf.Round(point.y));
        }
    }

    internal static void RunNativeRenderers(Assembly product, Action<bool, string> check)
    {
        Func<string, Type> t = name => product.GetType("YxModDll.Mod.Emoji." + name, true);
        var root = new GameObject("NativeEmojiRendererFixture");
        try
        {
            for (int variant = 0; variant < 2; variant++)
            {
                var go = new GameObject("Native3D-" + variant); go.transform.SetParent(root.transform);
                TextMesh mesh = go.AddComponent<TextMesh>(); mesh.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                mesh.fontSize = 32; mesh.characterSize = .1f; mesh.text = "H😀";
                mesh.GetComponent<Renderer>().sharedMaterial = mesh.font.material;
                Font originalFont = mesh.font;
                if (variant == 0)
                {
                    var tag = go.AddComponent<NameTag>(); tag.enabled = false; tag.textMesh = mesh; tag.textShader = mesh.font.material.shader;
                    t("EmojiNameTags").GetMethod("SetLegacyName", All).Invoke(null, new object[] { tag, mesh.text });
                }
                else
                {
                    Component adapter = go.AddComponent(t("EmojiLegacyLabel")); ((Behaviour)adapter).enabled = false;
                    t("EmojiLegacyLabel").GetMethod("LateUpdate", All).Invoke(adapter, null);
                }
                check(mesh.font == originalFont && mesh.fontSize == 32 && Math.Abs(mesh.characterSize - .1f) < .001f
                    && mesh.text.Contains("<quad material="),
                    (variant == 0 ? "3D 玩家名字" : "地图 TextMesh") + "只替换 emoji，普通字形继续使用原版字体与缩放");
            }
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font == null) foreach (TMP_FontAsset candidate in Resources.FindObjectsOfTypeAll<TMP_FontAsset>()) { font = candidate; break; }
            check(font != null, "加载原版 TMP 字体用于验证");
            var canvasObject = new GameObject("TmpCanvas", typeof(RectTransform), typeof(Canvas)); canvasObject.transform.SetParent(root.transform);
            Canvas canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            foreach (bool ui in new[] { true, false })
            {
                var go = new GameObject(ui ? "TmpUI" : "TmpWorld", typeof(RectTransform)); go.transform.SetParent(canvasObject.transform, false);
                TMP_Text text = ui ? (TMP_Text)go.AddComponent<TextMeshProUGUI>() : go.AddComponent<TextMeshPro>();
                text.font = font; text.fontSize = 16; text.enableAutoSizing = false; text.alignment = TextAlignmentOptions.TopLeft;
                text.rectTransform.sizeDelta = new Vector2(400, 100); text.text = "H"; text.ForceMeshUpdate();
                Vector3 nativeSize = text.textInfo.characterInfo[0].topRight - text.textInfo.characterInfo[0].bottomLeft;
                Material original = text.fontSharedMaterial;
                foreach (float scale in new[] { 1f, 2f, .75f, 3f })
                {
                    canvas.scaleFactor = scale; text.text = "H😀"; text.ForceMeshUpdate();
                    string label = (ui ? "TMP UI" : "TMP 3D") + "缩放 " + scale;
                    check(text.font == font && text.fontSize == 16, label + " 保留原版字体和字号");
                    check(text.fontSharedMaterial == original, label + " 保留原版 SDF 材质");
                    int sprites = 0;
                    for (int i = 0; i < text.textInfo.characterCount; i++)
                        if (text.textInfo.characterInfo[i].elementType == TMP_TextElementType.Sprite) sprites++;
                    check(sprites == 1, label + " 插入 emoji 精灵");
                    check(Vector3.Distance(text.textInfo.characterInfo[0].topRight - text.textInfo.characterInfo[0].bottomLeft, nativeSize) < .01f,
                        label + " 不改变普通字形的尺寸");
                }
            }
        }
        finally { UnityEngine.Object.Destroy(root); }
    }

    static float Density(Text text, Type type)
    {
        using (var vh = new VertexHelper())
        {
            type.GetMethod("OnPopulateMesh", All, null, new[] { typeof(VertexHelper) }, null).Invoke(text, new object[] { vh });
            var vertex = UIVertex.simpleVert;
            int visible = 0; float density = 0;
            Texture atlas = text.mainTexture;
            for (int quad = 0; quad < vh.currentVertCount; quad += 4)
            {
                float xMin = float.MaxValue, yMin = float.MaxValue, uMin = float.MaxValue, vMin = float.MaxValue;
                float xMax = float.MinValue, yMax = float.MinValue, uMax = float.MinValue, vMax = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    vh.PopulateUIVertex(ref vertex, quad + i);
                    xMin = Math.Min(xMin, vertex.position.x); xMax = Math.Max(xMax, vertex.position.x);
                    yMin = Math.Min(yMin, vertex.position.y); yMax = Math.Max(yMax, vertex.position.y);
                    uMin = Math.Min(uMin, vertex.uv0.x); uMax = Math.Max(uMax, vertex.uv0.x);
                    vMin = Math.Min(vMin, vertex.uv0.y); vMax = Math.Max(vMax, vertex.uv0.y);
                }
                // Native Text emits empty quads for rich-text tag characters.
                if (xMax <= xMin || yMax <= yMin || uMax <= uMin || vMax <= vMin) continue;
                visible++;
                density = Mathf.Sqrt((uMax - uMin) * atlas.width * (vMax - vMin) * atlas.height
                    / ((xMax - xMin) * (yMax - yMin))) / text.canvas.scaleFactor;
            }
            if (visible != 1) throw new Exception("Expected one visible glyph: " + visible + "; type=" + type.FullName + "; text=" + text.text);
            return density;
        }
    }

    internal static void RunAdapters(Assembly product, Action<bool, string> check)
    {
        Func<string, Type> t = name => product.GetType("YxModDll.Mod.Emoji." + name, true);
        Type emojiType = t("EmojiText");
        var root = new GameObject("EmojiAdapterScaleFixture", typeof(RectTransform), typeof(Canvas));
        Canvas canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scanner = new GameObject("EmojiNativeUiScanner").AddComponent(t("EmojiGameUi"));
        ((Behaviour)scanner).enabled = false;
        try
        {
            // Construct the real ESC/lobby row label through its production factory.
            Type listType = product.GetType("YxModDll.Mod.PausePlayerList", true);
            var list = root.AddComponent(listType); ((Behaviour)list).enabled = false;
            listType.GetField("listFont", All).SetValue(list, Resources.GetBuiltinResource<Font>("Arial.ttf"));
            Text roster = (Text)listType.GetMethod("CreateText", All).Invoke(list,
                new object[] { "EscPlayerName", root.transform, 16, Color.white });
            roster.rectTransform.sizeDelta = new Vector2(400, 100); roster.text = "H😀";
            roster.gameObject.AddComponent<Outline>();
            t("EmojiGameUi").GetMethod("LateUpdate", All).Invoke(scanner, null);
            Component adapter = roster.GetComponent(t("EmojiNativeLabel"));
            Text adapted = (Text)t("EmojiNativeLabel").GetField("Display", All).GetValue(adapter);
            // Test chat and ordinary native InputField upgrades separately.
            Text[] inputs = new Text[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Input-" + i, typeof(RectTransform), typeof(InputField)); go.transform.SetParent(root.transform, false);
                var label = new GameObject("Text", typeof(RectTransform), typeof(Text)); label.transform.SetParent(go.transform, false);
                var input = go.GetComponent<InputField>(); input.textComponent = label.GetComponent<Text>();
                input.textComponent.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); input.textComponent.fontSize = 16;
                input.textComponent.rectTransform.sizeDelta = new Vector2(400, 100); input.text = "H😀";
                t("EmojiChatInput").GetMethod(i == 0 ? "Attach" : "AttachNative", All).Invoke(null, new object[] { input });
                inputs[i] = input.textComponent;
            }
            var overheadObject = new GameObject("OverheadName", typeof(RectTransform)); overheadObject.transform.SetParent(root.transform, false);
            overheadObject.SetActive(false);
            var overhead = overheadObject.AddComponent<OverheadNameTag>(); overhead.enabled = false;
            var oldObject = new GameObject("NativeName", typeof(RectTransform), typeof(Text)); oldObject.transform.SetParent(overheadObject.transform, false);
            Text old = oldObject.GetComponent<Text>(); old.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); old.fontSize = 16;
            old.text = "H😀"; old.rectTransform.sizeDelta = new Vector2(400, 100); overhead.textMesh = old;
            t("EmojiNameTags").GetMethod("Upgrade", All).Invoke(null, new object[] { overhead });
            overheadObject.SetActive(true);
            foreach (float scale in new[] { 1f, 2f, .75f, 1.5f, 3f })
            {
                canvas.scaleFactor = scale;
                t("EmojiNativeLabel").GetMethod("Sync", All).Invoke(adapter, null);
                // Read the original row's mesh, exercising the installed native Text patch.
                check(Math.Abs(Density(roster, typeof(Text)) - 1) < .01f,
                    "ESC/大厅玩家列表含 emoji 时，原 Graphic 在缩放 " + scale + " 保持字形像素密度");
                check(roster.GetComponent<Outline>() != null && adapted.GetType() == emojiType,
                    "玩家列表保留原描边组件和共用文字渲染");
                for (int i = 0; i < inputs.Length; i++)
                    check(Math.Abs(Density(inputs[i], emojiType) - 1) < .01f,
                        (i == 0 ? "聊天输入框" : "原版输入框") + "含 emoji 时缩放 " + scale + " 保持字形像素密度");
                check(Math.Abs(Density(overhead.textMesh, emojiType) - 1) < .01f,
                    "UI 头顶名字含 emoji 时缩放 " + scale + " 保持字形像素密度");
            }
            roster.text = "H";
            t("EmojiNativeLabel").GetMethod("Sync", All).Invoke(adapter, null);
            check(!adapted.gameObject.activeSelf && Math.Abs(Density(roster, typeof(Text)) - 1) < .01f,
                "玩家名字移除 emoji 后恢复原版 Text 渲染");
        }
        finally { UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(scanner.gameObject); }
    }
}
