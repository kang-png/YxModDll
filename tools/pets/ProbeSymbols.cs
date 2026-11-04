using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

// Test-only reflection map. The protected product is never rewritten or weakened.
public static class ProbeSymbols
{
    static string Shape(TypeReference type)
    {
        if (type is ByReferenceType) return Shape(((ByReferenceType)type).ElementType) + "&";
        if (type is ArrayType) return Shape(((ArrayType)type).ElementType) + "[]";
        if (type is GenericInstanceType)
        {
            var generic = (GenericInstanceType)type;
            return Shape(generic.ElementType) + "<" + string.Join(",", generic.GenericArguments.Select(Shape)) + ">";
        }
        return type.Scope is ModuleDefinition || type.Scope.Name == "YxModDll-x64" ? "local" : type.FullName;
    }
    static string Signature(MethodDefinition method) => method.IsStatic + ":" + Shape(method.ReturnType) + "(" + string.Join(",", method.Parameters.Select(p => Shape(p.ParameterType))) + ")";
    static IEnumerable<TypeDefinition> WithNested(TypeDefinition type)
    {
        yield return type;
        foreach (TypeDefinition nested in type.NestedTypes)
            foreach (TypeDefinition item in WithNested(nested)) yield return item;
    }
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) => request.Name.StartsWith("Mono.Cecil,") ? System.Reflection.Assembly.LoadFrom(args[3]) : null;
        try { Write(args); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    static void Write(string[] args)
    {
        try
        {
            using (var raw = AssemblyDefinition.ReadAssembly(args[0]))
            using (var product = AssemblyDefinition.ReadAssembly(args[1]))
            {
                var rows = new List<string>();
                var mappedTypes = new Dictionary<string, TypeDefinition>();
                var targets = new List<TypeDefinition>();
                if (args.Length > 4)
                    targets.AddRange(args.Skip(4).Select(name => raw.MainModule.Types.Single(t => t.FullName == name)));
                else foreach (string name in new[] { "PetQuickMenu", "ShopCatalog", "ShopItem", "PetGrowthProfile", "PetEventProfile", "PetBehaviorProfile", "PetDialogueProfile", "PetMoodProfile", "PetGrowth", "PetEconomy", "PetSaveData", "PetPlayerData", "PetCatalog", "PetDefinition", "PetExpressionProfile", "PetSkinDef", "PetSaveManager", "Pet2D", "PetPanelUI", "RemotePetManager", "UI", "ColorfulSpeek" })
                {
                    var type = raw.MainModule.Types.Single(t => t.FullName == (name == "UI" || name == "ColorfulSpeek" ? "YxModDll.Mod." + name : "YxModDll.Mod.Pets." + name));
                    if (name == "RemotePetManager" || name == "ColorfulSpeek" || name == "PetEventProfile" || name == "PetDialogueProfile") targets.AddRange(WithNested(type)); else targets.Add(type);
                }
                foreach (TypeDefinition original in targets)
                {
                    TypeDefinition parent = original.DeclaringType != null ? mappedTypes[original.DeclaringType.FullName] : null;
                    var methods = original.Methods.ToArray();
                    var fields = original.Fields.Where(f => !f.IsLiteral).ToArray();
                    var matches = product.MainModule.GetTypes().Where(t => t.DeclaringType == parent && t.IsEnum == original.IsEnum
                        && t.Methods.Count >= methods.Length && t.Methods.Count <= methods.Length + 3
                        && t.Fields.Count >= fields.Length && t.Fields.Count <= fields.Length + 3
                        && methods.Select(Signature).SequenceEqual(t.Methods.Take(methods.Length).Select(Signature))
                        && fields.Select(f => Shape(f.FieldType)).SequenceEqual(t.Fields.Take(fields.Length).Select(f => Shape(f.FieldType)))).ToArray();
                    if (matches.Length != 1) throw new Exception("Cannot uniquely map " + original.FullName + ": " + matches.Length);
                    TypeDefinition mapped = matches[0];
                    mappedTypes.Add(original.FullName, mapped);
                    string runtimeName = mapped.FullName.Replace('/', '+');
                    rows.Add(original.FullName.Replace('/', '+') + "\t" + runtimeName);
                    for (int i = 0; i < fields.Length; i++) rows.Add(runtimeName + "|f|" + fields[i].Name + "\t" + mapped.Fields[i].Name);
                    for (int i = 0; i < methods.Length; i++) rows.Add(runtimeName + "|m|" + methods[i].Name + "\t" + mapped.Methods[i].Name);
                }
                File.WriteAllLines(args[2], rows, new System.Text.UTF8Encoding(false));
            }
        }
        catch { throw; }
    }
}
