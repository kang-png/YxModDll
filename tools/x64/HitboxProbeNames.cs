using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;

// 仅为探针映射正式保护产物的反射名称，不修改产品或保护配置。
public static class HitboxProbeNames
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
    static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> types) => types.SelectMany(type => new[] { type }.Concat(AllTypes(type.NestedTypes)));
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, request) => request.Name.StartsWith("Mono.Cecil,") ? System.Reflection.Assembly.LoadFrom(args[4]) : null;
        try { Write(args); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    static void Write(string[] args)
    {
        using (var raw = AssemblyDefinition.ReadAssembly(args[0]))
        using (var target = AssemblyDefinition.ReadAssembly(args[1]))
        {
            string source = File.ReadAllText(args[2]);
            var replacements = new Dictionary<string, string>();
            var feature = raw.MainModule.Types.Single(type => type.Name == "FeatureManager");
            foreach (var original in new[] { feature, feature.NestedTypes.Single(type => type.Name == "HitboxDisplayEntry") })
            {
                var fields = original.Fields.Where(field => !field.IsLiteral).ToArray();
                var methods = original.Methods.ToArray();
                var mapped = AllTypes(target.MainModule.Types).Single(type => type.IsEnum == original.IsEnum &&
                    type.Fields.Count >= fields.Length && type.Fields.Count <= fields.Length + 3 &&
                    type.Methods.Count >= methods.Length && type.Methods.Count <= methods.Length + 3 &&
                    fields.Select(field => Shape(field.FieldType)).SequenceEqual(type.Fields.Take(fields.Length).Select(field => Shape(field.FieldType))) &&
                    methods.Select(Signature).SequenceEqual(type.Methods.Take(methods.Length).Select(Signature)));
                replacements[original.FullName] = mapped.FullName;
                for (int i = 0; i < fields.Length; i++) replacements[fields[i].Name] = mapped.Fields[i].Name;
                for (int i = 0; i < methods.Length; i++)
                {
                    if (methods[i].Name == "UpdateHitboxVisibility" && methods[i].Parameters.Count != 0) continue;
                    if (methods[i].Name == "GenerateHitboxVisual" && (methods[i].Parameters[0].ParameterType.FullName != "UnityEngine.Collider" || methods[i].Parameters[1].ParameterType.FullName != "UnityEngine.Color")) continue;
                    replacements[methods[i].Name] = mapped.Methods[i].Name;
                }
            }
            source = Regex.Replace(source, "\"([^\"\\r\\n]*)\"", match => {
                string replacement;
                return replacements.TryGetValue(match.Groups[1].Value, out replacement) ? "\"" + replacement + "\"" : match.Value;
            });
            File.WriteAllText(args[3], source, new System.Text.UTF8Encoding(false));
        }
    }
}
