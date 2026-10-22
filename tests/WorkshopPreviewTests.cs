using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;

// Run against obj/Release (unprotected) without starting Steam or the game.
public static class WorkshopPreviewTests
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    public static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception error)
        {
            for (int i = 0; error != null && i < 5; i++, error = error.InnerException)
                Console.WriteLine(error.GetType().FullName + ": " + error.Message);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        string libraries = Path.GetFullPath(args[1]);
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string path = Path.Combine(libraries, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Assembly assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        Type ui = assembly.GetType("YxModDll.Mod.UI_WorkShop", true);
        MethodInfo visible = ui.GetMethod("IsPreviewVisible", Static);
        Check((bool)visible.Invoke(null, new object[] { 0f, 90f, 0f, 500f }), "First row must load");
        Check((bool)visible.Invoke(null, new object[] { 490f, 90f, 0f, 500f }), "Partially visible row must load");
        Check(!(bool)visible.Invoke(null, new object[] { 501f, 90f, 0f, 500f }), "Row below viewport must not load");
        Check(!(bool)visible.Invoke(null, new object[] { -91f, 90f, 0f, 500f }), "Row above viewport must not load");
        Check(!(bool)visible.Invoke(null, new object[] { 0f, 90f, 1000f, 500f }), "Scrolled-out first row must not load");
        Check((bool)visible.Invoke(null, new object[] { 1010f, 90f, 1000f, 500f }), "Visible scrolled row must load");
        Console.WriteLine("PASS: viewport culling boundaries");

        IDictionary cache = (IDictionary)ui.GetField("previewTextureCache", Static).GetValue(null);
        MethodInfo touch = ui.GetMethod("TouchPreview", Static);
        MethodInfo evict = ui.GetMethod("TryEvictPreview", Static);
        Type idType = touch.GetParameters()[0].ParameterType;
        Func<ulong, object> id = value => Activator.CreateInstance(idType, new object[] { value });
        for (ulong i = 1; i <= 130; i++)
        {
            cache.Add(id(i), null); // Null avoids creating native Unity textures in this test.
            touch.Invoke(null, new[] { id(i) });
        }
        ui.GetField("selectedPreviewFileId", Static).SetValue(null, 1UL);
        FieldInfo detailField = ui.GetField("currentDetail", Static);
        object detail = Activator.CreateInstance(detailField.FieldType);
        detailField.FieldType.GetField("m_nPublishedFileId").SetValue(detail, id(2));
        detailField.SetValue(null, detail);
        ui.GetField("showDetail", Static).SetValue(null, true);
        touch.Invoke(null, new[] { id(3) });
        while ((bool)evict.Invoke(null, new object[] { 130UL, null })) { }
        Check(cache.Count == 128, "Preview cache must stay bounded");
        foreach (ulong keep in new ulong[] { 1, 2, 3, 130 })
            Check(cache.Contains(id(keep)), "Selected, detail and recently used previews must survive");
        Check(!cache.Contains(id(4)) && !cache.Contains(id(5)), "Evict least recently used unpinned previews");
        touch.Invoke(null, new[] { id(3) });
        object lru = ui.GetField("previewLru", Static).GetValue(null);
        Check((int)lru.GetType().GetProperty("Count").GetValue(lru, null) == 128, "Repeated hits must not duplicate LRU nodes");

        Type emoji = assembly.GetType("YxModDll.Mod.Emoji.EmojiManager", true);
        Type chat = assembly.GetType("YxModDll.Mod.Emoji.HookNetChat", true);
        Check((int)emoji.GetField("ThumbnailSize", Static).GetRawConstantValue() == 128, "Emoji picker quality");
        Check((int)emoji.GetField("MaxCachedThumbnails", Static).GetRawConstantValue() == 128, "Emoji picker capacity");
        Check((int)chat.GetField("ChatThumbnailSize", Static).GetRawConstantValue() == 256, "Chat image quality");
        Console.WriteLine("PASS: viewport culling, bounded LRU, selected/detail pinning, duplicate hits and 128/256 emoji quality");
        Type imageUi = assembly.GetType("YxModDll.Mod.UI", true);
        MethodInfo drawImage = imageUi.GetMethod("DrawImage", Static);
        Check(drawImage != null && drawImage.GetParameters()[0].ParameterType.FullName == "UnityEngine.Rect&",
            "Shared map/preview image renderer must use ref Rect on x64 Mono");
        bool restoresState = false;
        foreach (ExceptionHandlingClause clause in drawImage.GetMethodBody().ExceptionHandlingClauses)
            if (clause.Flags == ExceptionHandlingClauseOptions.Finally) restoresState = true;
        Check(restoresState, "Image rendering must restore GUI and GPU state even after a drawing error");
        Console.WriteLine("PASS: shared image renderer ref Rect ABI and exception-safe state restoration");
        Type objects = assembly.GetType("YxModDll.Mod.UI_WuTi", true);
        Check(Calls(objects.GetMethod("DisplayObjectsList", Static), imageUi.GetMethod("DrawImage", Static)),
            "Object thumbnails must use the same color-corrected image renderer as workshop previews");
        Check(Calls(objects.GetMethod("DisplayObjectsList", Static), imageUi.GetMethod("Label", Static)),
            "Object text must use the shared menu label system");
        Check(Calls(objects.GetMethod("RefreshMovableObjects", Static), objects.GetMethod("GenerateAllThumbnails", Static)),
            "Refreshing object rows must generate their thumbnails automatically");
        Check(Calls(imageUi.GetMethod("Label", Static), assembly.GetType("YxModDll.Mod.ColorfulSpeek", true).GetMethod("colorshows", Static)),
            "Shared labels must follow the current menu color settings");
        Type replay = assembly.GetType("YxModDll.Mod.Features.ReplayMenu", true);
        MethodInfo fixedLabel = imageUi.GetMethod("LabelAt", Static), fixedButton = imageUi.GetMethod("ButtonAt", Static);
        Check(fixedLabel.GetParameters()[0].ParameterType.FullName == "UnityEngine.Rect&"
            && fixedButton.GetParameters()[0].ParameterType.FullName == "UnityEngine.Rect&", "Fixed menu controls retain x64 ref Rect ABI");
        Check(Calls(replay.GetMethod("Label", Static), fixedLabel)
            && Calls(fixedLabel, assembly.GetType("YxModDll.Mod.ColorfulSpeek", true).GetMethod("colorshows", Static)),
            "Wheel and editor labels follow live menu colors through the shared UI");
        Check(Calls(replay.GetMethod("Button", Static), fixedButton)
            && Calls(fixedButton, imageUi.GetMethod("TranslateColoredText", Static))
            && Calls(fixedButton, imageUi.GetMethod("styleButton", Static))
            && Calls(fixedButton, imageUi.GetMethod("styleButton_Tab", Static)), "Replay buttons reuse menu colors and normal/selected styles");
        Check(Calls(replay.GetMethod("DrawEditorWindow", Static), imageUi.GetMethod("TabButton", Static))
            && Calls(replay.GetMethod("DrawEditorWindow", Static), imageUi.GetMethod("SetTxtStyle", Static))
            && Calls(replay.GetMethod("DrawEditorWindow", Static), imageUi.GetMethod("CreatUiBox", Static)),
            "Replay file picker, search and panels reuse the existing UI");
        Console.WriteLine("PASS: object thumbnails, automatic generation and shared menu text/color integration");
        return 0;
    }

    private static bool Calls(MethodInfo source, MethodInfo target)
    {
        var codes = new Dictionary<short, OpCode>();
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Static | BindingFlags.Public))
            if (field.FieldType == typeof(OpCode)) { var code = (OpCode)field.GetValue(null); codes[code.Value] = code; }
        byte[] il = source.GetMethodBody().GetILAsByteArray();
        for (int p = 0; p < il.Length;)
        {
            short value = il[p++];
            if (value == 0xfe) value = (short)(0xfe00 | il[p++]);
            OpCode code = codes[value];
            if (code.OperandType == OperandType.InlineMethod)
            {
                MethodBase called = source.Module.ResolveMethod(BitConverter.ToInt32(il, p));
                if (called == target) return true;
            }
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: p++; break;
                case OperandType.InlineVar: p += 2; break;
                case OperandType.InlineI8: case OperandType.InlineR: p += 8; break;
                case OperandType.InlineSwitch: int count = BitConverter.ToInt32(il, p); p += 4 + 4 * count; break;
                default: p += 4; break;
            }
        }
        return false;
    }
}
