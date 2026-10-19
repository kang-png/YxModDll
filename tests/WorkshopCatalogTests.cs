using System;
using System.Collections;
using System.IO;
using System.Reflection;

// Compile without the game, then run with the unprotected Release DLL and catalog directory.
public static class WorkshopCatalogTests
{
    public static int Main(string[] args)
    {
        string libraries = Path.GetFullPath(args[2]);
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string path = Path.Combine(libraries, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Type type = Assembly.LoadFrom(Path.GetFullPath(args[0])).GetType("YxModDll.Mod.WorkshopAutoMap", true);
        Type preset = type.GetNestedType("Preset", BindingFlags.Public);
        MethodInfo filename = type.GetMethod("GetPresetFileName", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo label = type.GetMethod("GetPresetLabel", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo parse = type.GetMethod("ParseCatalog", BindingFlags.NonPublic | BindingFlags.Static);
        int checkedMaps = 0;
        foreach (object value in Enum.GetValues(preset))
        {
            string name = (string)filename.Invoke(null, new[] { value });
            if (string.IsNullOrWhiteSpace((string)label.Invoke(null, new[] { value })))
                throw new Exception("Missing label for " + value);
            string text = File.ReadAllText(Path.Combine(args[1], name));
            IList entries = (IList)parse.Invoke(null, new object[] { text });
            if (entries.Count != text.TrimEnd().Split('\n').Length - 1)
                throw new Exception("Catalog row count mismatch: " + name);
            checkedMaps += entries.Count;
        }
        if (Enum.GetValues(preset).Length != 10) throw new Exception("Expected ten map presets");
        string fixture = "id\tfile_size\tfile_size_mb\tsubscriptions\ttime_created\ttitle\n" +
                         "3822246987\t6442450944\t6144.0\t12\t123\tLarge map\n";
        IList large = (IList)parse.Invoke(null, new object[] { fixture });
        object entry = large[0];
        if ((ulong)entry.GetType().GetField("FileSize").GetValue(entry) != 6442450944UL)
            throw new Exception("Map size truncated above 4 GB");
        Console.WriteLine("PASS: ten menu presets resolve to readable catalogs (" + checkedMaps + " rows); 6 GB map size preserved");
        return 0;
    }
}
