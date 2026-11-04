using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;

// Development tool: export the original, unprotected pet tables before replacing
// them with JSON. No Unity lifecycle, Steam calls, user saves or cloud writes.
class ExportCatalog
{
    static Assembly product;
    static Type T(string name) { return product.GetType("YxModDll.Mod.Pets." + name, true); }
    static object Field(Type t, string name) { return t.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null); }
    static object Data(object value)
    {
        if (value == null) return null;
        Type t = value.GetType();
        if (t.IsEnum) return value.ToString();
        if (t.IsPrimitive || value is string || value is decimal) return value;
        if (value is IEnumerable)
        {
            var list = new List<object>(); foreach (object item in (IEnumerable)value) list.Add(Data(item)); return list;
        }
        var data = new Dictionary<string, object>();
        foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public)) data[char.ToLowerInvariant(f.Name[0]) + f.Name.Substring(1)] = Data(f.GetValue(value));
        foreach (PropertyInfo p in t.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            if (p.CanRead && p.GetIndexParameters().Length == 0 && p.Name != "BondExpMax") data[char.ToLowerInvariant(p.Name[0]) + p.Name.Substring(1)] = Data(p.GetValue(value, null));
        return data;
    }
    static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s,e) => {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string dir in new[] {Path.GetDirectoryName(args[0]), args[1]}) { string p = Path.Combine(dir, name); if (File.Exists(p)) return Assembly.LoadFrom(p); }
            return null;
        };
        product = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var defaults = new Dictionary<string, object>();
        foreach (string name in new[] { "Growth", "Events", "Behavior", "Dialogue", "Skins", "Mood", "EggDir" }) defaults[char.ToLowerInvariant(name[0]) + name.Substring(1)] = Data(Field(T("PetDefinition"), "Default" + name));
        defaults["expression"] = Data(Field(T("PetExpressionProfile"), "Empty"));
        var rewards = new List<object>();
        foreach (object reward in (IEnumerable)Field(T("PetEconomy"), "Rewards")) {
            var d = new Dictionary<string, object>();
            foreach (FieldInfo f in reward.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) d[f.Name] = Data(f.GetValue(reward));
            rewards.Add(d);
        }
        var rules = new Dictionary<string, object> { { "defaultPetId", "cupcake" }, { "initialOwnedPets", new[]{"cupcake"} }, { "rewards", rewards }, { "skinSwapLevel", 5 }, { "petSyncLevel", 6 }, { "emoteTalkLevel", 4 }, { "moodEmoteLevel", 7 }, { "comboEmoteLevel", 8 }, { "lonelinessFloor", 40 }, { "snackMood", 20 }, { "bondSnackProgress", 200 } };
        var root = new Dictionary<string, object> { { "schemaVersion", 1 }, { "sourceCommit", "cad7041ee6765b9fe50081b42be73238c83cd3e9" }, { "defaults", defaults }, { "rules", rules }, { "pets", Data(Field(T("PetCatalog"), "All")) }, { "shop", Data(Field(T("ShopCatalog"), "All")) } };
        File.WriteAllText(args[2], new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Serialize(root), new System.Text.UTF8Encoding(false));
        Console.WriteLine("Exported original seven pets and shop: " + args[2]);
        return 0;
    }
}
