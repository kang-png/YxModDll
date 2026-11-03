using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Exercise the actual Release code. Redirect only Application.dataPath in INI's
// static initializer, since Unity's native player is not running in this process.
public static class HotKeyEditorTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static Assembly assembly;
    private static Type hotkey, bindingType, editor, keyType, captureType;
    private static int checks;
    private static string testDirectory;
    private static object Call(Type type, object target, string name, params object[] args) => type.GetMethod(name, All).Invoke(target, args);
    private static object Field(object obj, string name) => obj.GetType().GetField(name, All).GetValue(obj);
    private static object Code(string name) => Enum.Parse(keyType, name);
    private static object Key(string first, string second = "None") => Activator.CreateInstance(assembly.GetType("YxModDll.Mod.KuaiJieJian_Type"), Code(first), Code(second));
    private static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    public static bool UnexpectedInput(int key) { throw new Exception("Blocked input reached Unity: " + key); }
    private static void Capture(string first, string second, string modifier, string expectedFirst, string expectedSecond)
    {
        object capture = Activator.CreateInstance(captureType, true);
        captureType.GetField("Armed", All).SetValue(capture, true);
        Call(captureType, capture, "Press", Code(first), Code("None"));
        if (second != null) Call(captureType, capture, "Press", Code(second), Code(modifier));
        else Call(captureType, capture, "Release", Code(first));
        object key = Field(capture, "Candidate");
        Check(Field(key, "keyCode1").ToString() == expectedFirst && Field(key, "keyCode2").ToString() == expectedSecond,
            "capture " + first + " + " + second);
    }

    public static int Main(string[] args)
    {
        testDirectory = Path.Combine(Path.GetFullPath(args[2]), "hotkey-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDirectory);
        try
        {
            string libs = Path.GetFullPath(args[1]);
            AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
            {
                string file = Path.Combine(libs, new AssemblyName(e.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
            using (var module = ModuleDefinition.ReadModule(Path.GetFullPath(args[0])))
            {
                var initializer = module.GetType("YxModDll.Mod.INI").Methods.Single(m => m.Name == ".cctor");
                var dataPath = initializer.Body.Instructions.Single(i => i.Operand is MethodReference
                    && ((MethodReference)i.Operand).FullName.Contains("Application::get_dataPath"));
                dataPath.OpCode = OpCodes.Ldstr;
                dataPath.Operand = Path.Combine(testDirectory, "Human_Data");
                // CLR eagerly resolves native ECalls even behind an early return. Replace
                // HotKey's native reads with a throwing probe: blocked paths must never reach it.
                var probe = module.ImportReference(typeof(HotKeyEditorTests).GetMethod("UnexpectedInput"));
                foreach (var method in module.GetType("YxModDll.Mod.HotKey").Methods.Where(m => m.HasBody))
                    foreach (var instruction in method.Body.Instructions)
                        if (instruction.Operand is MethodReference input && input.DeclaringType.FullName == "UnityEngine.Input"
                            && input.Parameters.Count == 1 && input.Parameters[0].ParameterType.FullName == "UnityEngine.KeyCode")
                            instruction.Operand = probe;
                using (var memory = new MemoryStream()) { module.Write(memory); assembly = Assembly.Load(memory.ToArray()); }
            }
            hotkey = assembly.GetType("YxModDll.Mod.HotKey", true);
            bindingType = assembly.GetType("YxModDll.Mod.HotKeyBinding", true);
            editor = assembly.GetType("YxModDll.Mod.HotKeyEditor", true);
            captureType = assembly.GetType("YxModDll.Mod.HotKeyCapture", true);
            keyType = Assembly.LoadFrom(Path.Combine(libs, "UnityEngine.CoreModule.dll")).GetType("UnityEngine.KeyCode", true);
            Call(hotkey, null, "EnsureLoaded");
            var bindings = (IList)hotkey.GetField("Bindings", All).GetValue(null);
            Check(bindings.Count == 41, "all existing, pet and object-camera bindings registered");
            var cameraKeys = (IList)hotkey.GetField("WuTiJingTouGenSui", All).GetValue(null);
            Check(cameraKeys.Count == 1 && Field(cameraKeys[0], "keyCode1").ToString() == "None",
                "object-camera shortcut is unbound by default");
            var reachKeys = (IList)hotkey.GetField("AutoReach", All).GetValue(null);
            Check(Field(reachKeys[0], "keyCode1").ToString() == "L", "automatic reach retains its L shortcut");
            var petKeys = (IList)hotkey.GetField("Pets", All).GetValue(null);
            Check(petKeys.Count == 1 && petKeys[0].GetType().GetField("keyCode1", All).GetValue(petKeys[0]).ToString() == "LeftControl"
                && petKeys[0].GetType().GetField("keyCode2", All).GetValue(petKeys[0]).ToString() == "P", "pet shortcut defaults to Ctrl+P without replacing X");
            if (args.Length > 3 && !string.IsNullOrEmpty(args[3]))
            {
                var export = new System.Collections.Generic.List<string>();
                var previewLayout = (IList)assembly.GetType("YxModDll.Mod.KeyboardVisual").GetField("Layout", All).GetValue(null);
                foreach (var k in previewLayout)
                    export.Add("KEY\t" + Field(k, "Code") + "\t" + string.Join("\t", new[] { "X", "Y", "Width", "Height" }
                        .Select(n => ((float)Field(k, n)).ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray()));
                foreach (var b in bindings)
                    foreach (var k in (IList)Field(b, "Keys"))
                        export.Add("BIND\t" + Field(b, "ConfigKey") + "\t" + Field(b, "Name") + "\t" + Field(b, "Group") + "\t"
                            + Field(b, "Numbers") + "\t" + Field(k, "keyCode1") + "\t" + Field(k, "keyCode2"));
                File.WriteAllLines(args[3], export.ToArray(), new System.Text.UTF8Encoding(false));
            }
            object flight = bindings.Cast<object>().Single(b => (string)Field(b, "Name") == "指定飞天");
            Check((string)Field(flight, "ConfigKey") == "指定飞" && (int)Field(flight, "Numbers") == 1, "legacy config name and numbered binding preserved");
            object menu = bindings.Cast<object>().Single(b => (string)Field(b, "Name") == "菜单");
            object menuKeys = Field(menu, "Keys");
            string config = Path.Combine(testDirectory, "快捷键.ini");
            File.WriteAllText(config, "# keep this comment\r\n菜单 = Tab\r\n未知功能 = F15\r\nUP = Mouse2|Mouse3\r\n");
            object next = Call(bindingType, menu, "WithKey", 0, Key("LeftControl", "F"));
            Call(bindingType, menu, "Save", next);
            string saved = File.ReadAllText(config);
            Check(saved.Contains("菜单 = LeftControl+F"), "combo serialization");
            Check(saved.Contains("# keep this comment") && saved.Contains("未知功能 = F15") && saved.Contains("UP = Mouse2|Mouse3"), "unrelated comments/settings/alternatives preserved");
            Check(ReferenceEquals(menuKeys, hotkey.GetField("CaiDan", All).GetValue(null)), "live runtime list updated without replacing reference");
            next = Call(bindingType, menu, "WithKey", -1, Key("Mouse4"));
            Call(bindingType, menu, "Save", next);
            Check(File.ReadAllText(config).Contains("菜单 = LeftControl+F|Mouse4"), "alternative mouse binding serialization");
            Check(((IList)Call(bindingType, menu, "WithKey", -1, Key("Mouse4"))).Count == 2, "duplicate alternative removed");
            object empty = Activator.CreateInstance(menuKeys.GetType());
            Call(bindingType, menu, "Save", empty);
            Check(File.ReadAllText(config).Contains("菜单 = None"), "disable uses explicit None rather than restoring default");
            var loaded = (IList)assembly.GetType("YxModDll.Mod.INI").GetMethods(All)
                .Single(m => m.Name == "GetKuaiJieJianList" && m.GetParameters()[1].ParameterType == menuKeys.GetType())
                .Invoke(null, new[] { (object)"菜单", menuKeys });
            Check(loaded.Count == 1 && Field(loaded[0], "keyCode1").ToString() == "None", "disabled binding round trip");
            // A failed write must preserve the active runtime binding and remove its temporary file.
            File.SetAttributes(config, FileAttributes.ReadOnly);
            bool failed = false;
            try { Call(bindingType, menu, "Save", Call(bindingType, menu, "WithKey", -1, Key("F11"))); }
            catch (TargetInvocationException e) { failed = e.InnerException is IOException || e.InnerException is UnauthorizedAccessException; }
            finally { File.SetAttributes(config, FileAttributes.Normal); }
            Check(failed && ((IList)menuKeys).Count == 0, "failed write leaves runtime binding unchanged");
            Check(Directory.GetFiles(testDirectory, "*.tmp").Length == 0, "no save temporary files left behind");
            Call(bindingType, menu, "Save", Call(bindingType, menu, "WithKey", -1, Key("Tab")));
            Call(hotkey, null, "DuQuKuaiJieJian");
            menu = ((IList)hotkey.GetField("Bindings", All).GetValue(null)).Cast<object>().Single(b => (string)Field(b, "Name") == "菜单");
            Check(Field(((IList)Field(menu, "Keys"))[0], "keyCode1").ToString() == "Tab", "saved key reloads as active binding");
            Check(((string)Call(editor, null, "Conflicts", menu, Key("LeftControl", "F"))).Contains("载入自己"), "exact combination conflict warning");
            Check(((string)Call(editor, null, "Conflicts", menu, Key("F"))).Contains("载入自己"), "single key versus combination conflict warning");
            editor.GetProperty("IsOpen", All).SetValue(null, true, null);
            Check(!(bool)Call(hotkey, null, "Is", Field(menu, "Keys")), "ordinary hotkey blocked in editor");
            Check((int)Field(Call(hotkey, null, "Is1", Field(menu, "Keys")), "num1") == -1, "one-number hotkey blocked in editor");
            Check((int)Field(Call(hotkey, null, "Is2", Field(menu, "Keys")), "num2") == -1, "two-number hotkey blocked in editor");
            Type pausePatch = assembly.GetType("YxModDll.Patches.HotKeyEditorPausePatch", true);
            Check(!(bool)Call(pausePatch, null, "Prefix"), "Escape cannot open game pause while editing");
            Type characterPatch = assembly.GetType("YxModDll.Patches.HotKeyEditorCharacterPatch", true);
            object[] movement = { 1f, 2f, 3f, 4f, 5f, 6f, true, true, true };
            Call(characterPatch, null, "Postfix", movement);
            Check(movement.Take(6).All(v => (float)v == 0) && movement.Skip(6).All(v => !(bool)v), "editing blocks movement, camera, grabs and jump");
            editor.GetProperty("IsOpen", All).SetValue(null, false, null);
            Check((bool)Call(pausePatch, null, "Prefix"), "normal pause input restored when editor is closed");
            Type replayMenu = assembly.GetType("YxModDll.Mod.Features.ReplayMenu", true);
            replayMenu.GetProperty("EditorOpen", All).SetValue(null, true, null);
            Check(!(bool)Call(hotkey, null, "Is", Field(menu, "Keys")), "ordinary hotkey blocked in replay manager");
            Check((int)Field(Call(hotkey, null, "Is1", Field(menu, "Keys")), "num1") == -1, "number hotkey blocked in replay manager");
            Check((int)Field(Call(hotkey, null, "Is2", Field(menu, "Keys")), "num2") == -1, "two-number hotkey blocked in replay manager");
            Check(!(bool)Call(pausePatch, null, "Prefix"), "Escape closes replay menu without opening pause");
            Type controlsType = Assembly.LoadFrom(Path.Combine(libs, "Assembly-CSharp.dll")).GetType("HumanControls", true);
            object controls = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(controlsType);
            controlsType.GetField("cameraPitchAngle", All).SetValue(controls, -42f);
            controlsType.GetField("cameraYawAngle", All).SetValue(controls, 135f);
            controlsType.GetField("leftExtend", All).SetValue(controls, 1f);
            controlsType.GetField("rightExtend", All).SetValue(controls, 0f);
            object[] replayMovement = { controls, 1f, 2f, 3f, 4f, 5f, 6f, true, true, true };
            Call(assembly.GetType("YxModDll.Patches.ReplayMenuCharacterPatch", true), null, "Postfix", replayMovement);
            Check((float)replayMovement[1] == 0 && (float)replayMovement[2] == 0, "replay menu blocks movement");
            Check((float)replayMovement[3] == -42f && (float)replayMovement[4] == 135f, "replay menu preserves camera angles");
            Check((float)replayMovement[5] == 1f && (float)replayMovement[6] == 0f, "replay menu preserves existing grip and ignores UI clicks");
            Check(replayMovement.Skip(7).All(v => !(bool)v), "replay menu blocks jump, Y and shooting while choosing");
            replayMenu.GetProperty("EditorOpen", All).SetValue(null, false, null);
            Check((bool)Call(pausePatch, null, "Prefix"), "replay menu input block releases");
            Type pendantMenu = assembly.GetType("YxModDll.Mod.ItemPendantMenu", true);
            object pendantGesture = pendantMenu.GetField("gesture", All).GetValue(null);
            pendantGesture.GetType().GetProperty("Visible", All).SetValue(pendantGesture, true, null);
            Check(!(bool)Call(hotkey, null, "Is", Field(menu, "Keys")), "attachment wheel blocks ordinary hotkeys");
            Check(!(bool)Call(pausePatch, null, "Prefix"), "Escape cancels attachment wheel before pause menu");
            object[] pendantMovement = { controls, 1f, 2f, 3f, 4f, 5f, 6f, true, true, true };
            Call(assembly.GetType("YxModDll.Patches.ReplayMenuCharacterPatch", true), null, "Postfix", pendantMovement);
            Check((float)pendantMovement[1] == 0 && (float)pendantMovement[2] == 0 && (float)pendantMovement[3] == -42f && (float)pendantMovement[4] == 135f, "attachment wheel freezes locomotion and camera while selecting");
            Check((float)pendantMovement[5] == 1f && (float)pendantMovement[6] == 0f && pendantMovement.Skip(7).All(v => !(bool)v), "attachment wheel ignores mouse grab, jump, Y and shooting input");
            pendantGesture.GetType().GetProperty("Visible", All).SetValue(pendantGesture, false, null);
            Check((bool)Call(pausePatch, null, "Prefix"), "attachment wheel input block releases after closing");
            Capture("Q", null, "None", "Q", "None");
            Capture("LeftAlt", null, "None", "LeftAlt", "None");
            Capture("RightControl", "F", "RightControl", "RightControl", "F");
            Capture("Z", "X", "None", "Z", "X");
            Capture("Mouse4", null, "None", "Mouse4", "None");
            object unarmed = Activator.CreateInstance(captureType, true);
            Call(captureType, unarmed, "Press", Code("Mouse0"), Code("None"));
            Check(Field(unarmed, "First").ToString() == "None", "opening click cannot become binding");
            var layout = (IList)assembly.GetType("YxModDll.Mod.KeyboardVisual").GetField("Layout", All).GetValue(null);
            Check(layout.Count == 104, "full 104-key layout");
            Check(layout.Cast<object>().Select(k => Field(k, "Code")).Distinct().Count() == layout.Count, "no duplicate keyboard keys");
            foreach (var key in layout)
            {
                float x = (float)Field(key, "X"), y = (float)Field(key, "Y"), w = (float)Field(key, "Width"), h = (float)Field(key, "Height");
                Check(x >= 0 && y >= 0 && x + w <= 23 && y + h <= 6, "keyboard bounds");
            }
            foreach (string name in new[] { "YxModDll.Mod.KeyboardVisual", "YxModDll.Mod.HotKeyEditor", "YxModDll.Mod.KeyDisplayUI", "YxModDll.Mod.Features.ReplayMenu" })
                foreach (var method in assembly.GetType(name).GetMethods(All | BindingFlags.DeclaredOnly))
                    foreach (var parameter in method.GetParameters())
                        Check(parameter.ParameterType.FullName != "UnityEngine.Rect", "x64 Rect must be passed by reference: " + method.Name);
            Console.WriteLine("PASS: " + checks + " hotkey checks (capture, persistence, legacy settings, keyboard layout and x64 Rect ABI)");
            return 0;
        }
        catch (Exception error)
        {
            for (int i = 0; error != null && i < 5; i++, error = error.InnerException) Console.WriteLine(error);
            return 1;
        }
        finally
        {
            if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true);
        }
    }
}
