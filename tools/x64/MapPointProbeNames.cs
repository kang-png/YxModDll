using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

// 仅供测试：按成员签名定位混淆后的类型，改写探针中的反射名称。
// 不修改产品 DLL，也不关闭任何 Release 保护。
public static class MapPointProbeNames
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) => request.Name.StartsWith("Mono.Cecil,") ? System.Reflection.Assembly.LoadFrom(args[4]) : null;
        try { Write(args[0], args[1], args[2], args[3]); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    static string Shape(TypeReference type)
    {
        if (type is ByReferenceType) return Shape(((ByReferenceType)type).ElementType) + "&";
        if (type is ArrayType) return Shape(((ArrayType)type).ElementType) + "[]";
        if (type is GenericInstanceType)
        {
            var generic = (GenericInstanceType)type;
            return Shape(generic.ElementType) + "<" + string.Join(",", generic.GenericArguments.Select(Shape)) + ">";
        }
        if (type.Scope is ModuleDefinition || type.Scope.Name == "YxModDll-x64") return "local";
        return type.FullName;
    }
    static string Signature(MethodDefinition method) => method.IsStatic + ":" + Shape(method.ReturnType) + "(" + string.Join(",", method.Parameters.Select(p => Shape(p.ParameterType))) + ")";
    static string AttributeKey(TypeDefinition type) => string.Join(";", type.CustomAttributes.Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch")
        .Select(a => string.Join(",", a.ConstructorArguments.Select(v => v.Value == null ? "" : v.Value.ToString()))));
    public static void Write(string rawPath, string protectedPath, string sourcePath, string outputPath)
    {
        using (var raw = AssemblyDefinition.ReadAssembly(rawPath))
        using (var target = AssemblyDefinition.ReadAssembly(protectedPath))
        {
            var replacements = new Dictionary<string, string>();
            string source = File.ReadAllText(sourcePath);
            string[] types = { "SessionMapPoints", "MapPoint", "SessionMapPointPatches", "Patcher_CheckpointSave", "Chat", "MiniMap", "UI", "UI_GongNeng", "HumanStateExtHelper", "HumanStateExt", "ColorfulSpeek" };
            foreach (string name in types)
            {
                TypeDefinition original = raw.MainModule.Types.SingleOrDefault(t => t.Name == name);
                if (original == null) throw new Exception("Missing source type: " + name);
                MethodDefinition[] methods = original.Methods.ToArray();
                FieldDefinition[] fields = original.Fields.Where(f => !f.IsLiteral).ToArray();
                var matches = target.MainModule.Types.Where(t => t.IsEnum == original.IsEnum && t.Methods.Count >= methods.Length && t.Methods.Count <= methods.Length + 3
                    && t.Fields.Count >= fields.Length && t.Fields.Count <= fields.Length + 3
                    && Shape(t.BaseType ?? t) == Shape(original.BaseType ?? original)
                    && AttributeKey(t) == AttributeKey(original)
                    && methods.Select(Signature).SequenceEqual(t.Methods.Take(methods.Length).Select(Signature))
                    && fields.Select(f => Shape(f.FieldType)).SequenceEqual(t.Fields.Take(fields.Length).Select(f => Shape(f.FieldType)))).ToArray();
                if (matches.Length != 1) throw new Exception("Cannot uniquely match protected type " + name + ": " + matches.Length);
                TypeDefinition mapped = matches[0];
                replacements[original.FullName] = mapped.FullName;
                for (int i = 0; i < fields.Length; i++) Add(replacements, source, fields[i].Name, mapped.Fields[i].Name);
                for (int i = 0; i < methods.Length; i++) Add(replacements, source, methods[i].Name, mapped.Methods[i].Name);
            }
            // 同时替换，避免新名称被第二轮规则误伤。
            source = System.Text.RegularExpressions.Regex.Replace(source, "\"([^\"\\r\\n]*)\"", match => {
                string replacement;
                return replacements.TryGetValue(match.Groups[1].Value, out replacement) ? "\"" + replacement + "\"" : match.Value;
            });
            File.WriteAllText(outputPath, source, new System.Text.UTF8Encoding(false));
        }
    }
    static void Add(Dictionary<string, string> replacements, string source, string original, string mapped)
    {
        if (!source.Contains("\"" + original + "\"")) return;
        string previous;
        if (replacements.TryGetValue(original, out previous) && previous != mapped) throw new Exception("Ambiguous probe member: " + original);
        replacements[original] = mapped;
    }
}
