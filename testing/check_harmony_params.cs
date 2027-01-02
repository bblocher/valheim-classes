using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;

// Reads compiled metadata without executing the mod or the game.
internal static class CheckHarmonyParams
{
    private static readonly List<ModuleDefinition> modules = new List<ModuleDefinition>();
    private static readonly Dictionary<string, List<TypeDefinition>> types = new Dictionary<string, List<TypeDefinition>>();
    private static int failures;

    private class Target
    {
        public TypeReference Type;
        public string Name;
        public TypeReference[] Args;
        public int Kind;
        public Target Copy() { return (Target)MemberwiseClone(); }
    }

    private static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> roots)
    {
        foreach (TypeDefinition t in roots)
        {
            yield return t;
            foreach (TypeDefinition n in All(t.NestedTypes)) yield return n;
        }
    }

    private static void Load(string path)
    {
        ModuleDefinition m = ModuleDefinition.ReadModule(path);
        modules.Add(m);
        foreach (TypeDefinition t in All(m.Types))
        {
            List<TypeDefinition> list;
            if (!types.TryGetValue(t.FullName, out list))
            {
                list = new List<TypeDefinition>();
                types[t.FullName] = list;
            }
            list.Add(t);
        }
    }

    private static void Fail(string message)
    {
        failures++;
        Console.WriteLine("FAIL: " + message);
    }

    private static TypeDefinition FindType(TypeReference t)
    {
        if (t == null) return null;
        if (t is GenericInstanceType) t = ((GenericInstanceType)t).ElementType;
        List<TypeDefinition> list;
        if (!types.TryGetValue(t.FullName, out list)) return null;
        foreach (TypeDefinition d in list)
        {
            if (t.Scope != null && (d.Module.Assembly.Name.Name == t.Scope.Name || d.Module.Name == t.Scope.Name)) return d;
        }
        return list[0];
    }

    private static IEnumerable<CustomAttribute> Patches(ICustomAttributeProvider p)
    {
        return p.CustomAttributes.Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch" || a.AttributeType.FullName == "HarmonyLib.HarmonyPatchAll");
    }

    private static void Merge(Target t, IEnumerable<CustomAttribute> attrs, List<string> errors)
    {
        foreach (CustomAttribute a in attrs)
        {
            if (a.AttributeType.FullName != "HarmonyLib.HarmonyPatch")
            {
                errors.Add("unsupported attribute " + a.AttributeType.FullName);
                continue;
            }
            for (int i = 0; i < a.ConstructorArguments.Count; i++)
            {
                string kind = a.Constructor.Parameters[i].ParameterType.FullName;
                CustomAttributeArgument arg = a.ConstructorArguments[i];
                if (kind == "System.Type") t.Type = arg.Value as TypeReference;
                else if (kind == "System.String")
                {
                    string s = arg.Value as string;
                    // Harmony also accepts "Namespace.Type:Method".
                    if (s != null && s.Contains(":"))
                    {
                        string[] parts = s.Split(new[] { ':' }, 2);
                        List<TypeDefinition> found;
                        if (types.TryGetValue(parts[0].Replace('+', '/'), out found)) t.Type = found[0];
                        else errors.Add("target type not found: " + parts[0]);
                        t.Name = parts[1];
                    }
                    else t.Name = s;
                }
                else if (kind == "HarmonyLib.MethodType") t.Kind = Convert.ToInt32(arg.Value);
                else if (kind == "System.Type[]")
                {
                    var array = arg.Value as CustomAttributeArgument[];
                    t.Args = array == null ? null : array.Select(x => x.Value as TypeReference).ToArray();
                }
                else if (kind == "HarmonyLib.ArgumentType[]")
                {
                    errors.Add("unsupported ArgumentType[] in HarmonyPatch");
                }
                else errors.Add("unsupported HarmonyPatch constructor argument " + kind);
            }
            foreach (CustomAttributeNamedArgument p in a.Properties.Concat(a.Fields))
                errors.Add("unsupported named HarmonyPatch argument " + p.Name);
        }
    }

    private static string MethodName(Target t)
    {
        switch (t.Kind)
        {
            case 0: return t.Name;
            case 1: return "get_" + t.Name;
            case 2: return "set_" + t.Name;
            case 3: return ".ctor";
            case 4: return ".cctor";
            default: return null;
        }
    }

    private static List<MethodDefinition> Resolve(Target t, List<string> errors)
    {
        var result = new List<MethodDefinition>();
        TypeDefinition owner = FindType(t.Type);
        string name = MethodName(t);
        if (owner == null || name == null)
        {
            errors.Add("cannot resolve target " + (t.Type == null ? "(no type)" : t.Type.FullName) + "::" + (name ?? "(method type " + t.Kind + ")"));
            return result;
        }
        for (TypeDefinition cur = owner; cur != null; cur = FindType(cur.BaseType))
        {
            foreach (MethodDefinition m in cur.Methods)
            {
                if (m.Name != name) continue;
                if (t.Args != null)
                {
                    if (m.Parameters.Count != t.Args.Length) continue;
                    bool same = true;
                    for (int i = 0; i < t.Args.Length; i++)
                        if (t.Args[i] == null || m.Parameters[i].ParameterType.FullName != t.Args[i].FullName) same = false;
                    if (!same) continue;
                }
                result.Add(m);
            }
            // Harmony uses the most derived type that declares a matching method.
            // Base-class implementations overridden by that type are not patched.
            if (result.Count > 0) break;
        }
        if (result.Count == 0)
            errors.Add("target method not found: " + owner.FullName + "::" + name +
                (t.Args == null ? "" : "(" + string.Join(", ", t.Args.Select(a => a == null ? "null" : a.FullName)) + ")"));
        return result;
    }

    private static bool HasField(TypeDefinition owner, string name)
    {
        for (TypeDefinition cur = owner; cur != null; cur = FindType(cur.BaseType))
            if (cur.Fields.Any(f => f.Name == name)) return true;
        return false;
    }

    private static string Kind(MethodDefinition m)
    {
        foreach (CustomAttribute a in m.CustomAttributes)
        {
            switch (a.AttributeType.FullName)
            {
                case "HarmonyLib.HarmonyPrefix": return "Prefix";
                case "HarmonyLib.HarmonyPostfix": return "Postfix";
                case "HarmonyLib.HarmonyTranspiler": return "Transpiler";
                case "HarmonyLib.HarmonyFinalizer": return "Finalizer";
                case "HarmonyLib.HarmonyTargetMethod": return "TargetMethod";
                case "HarmonyLib.HarmonyTargetMethods": return "TargetMethods";
                case "HarmonyLib.HarmonyReversePatch": return "Reverse";
            }
        }
        switch (m.Name)
        {
            case "Prefix": case "Postfix": case "Transpiler": case "Finalizer":
            case "TargetMethod": case "TargetMethods": case "Prepare": case "Cleanup":
                return m.Name;
        }
        return Patches(m).Any() ? "Unknown" : null;
    }

    private static List<MethodDefinition> DynamicTargets(TypeDefinition cls, List<string> errors)
    {
        var result = new List<MethodDefinition>();
        foreach (TypeDefinition t in All(new[] { cls }))
        {
            foreach (MethodDefinition m in t.Methods)
            {
                bool dynamic = m.Name == "TargetMethod" || m.Name == "TargetMethods" ||
                    t.Name.StartsWith("<TargetMethod>") || t.Name.StartsWith("<TargetMethods>");
                if (!dynamic || !m.HasBody || t != cls && !t.Name.StartsWith("<Target")) continue;
                TypeReference currentType = null;
                string currentName = null;
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.OpCode.Code == Mono.Cecil.Cil.Code.Ldtoken && ins.Operand is TypeReference)
                    {
                        currentType = (TypeReference)ins.Operand;
                        currentName = null;
                    }
                    else if (ins.OpCode.Code == Mono.Cecil.Cil.Code.Ldtoken && ins.Operand is MethodReference)
                    {
                        try
                        {
                            MethodDefinition d = ((MethodReference)ins.Operand).Resolve();
                            if (d != null) result.Add(d);
                            else errors.Add("could not resolve dynamic target " + ins.Operand);
                        }
                        catch (Exception) { errors.Add("could not resolve dynamic target " + ins.Operand); }
                    }
                    else if (ins.OpCode.Code == Mono.Cecil.Cil.Code.Ldstr) currentName = (string)ins.Operand;
                    else if (ins.Operand is MethodReference)
                    {
                        var call = (MethodReference)ins.Operand;
                        string owner = call.DeclaringType.FullName;
                        if (owner == "HarmonyLib.AccessTools" &&
                            (call.Name == "Method" || call.Name == "DeclaredMethod"))
                        {
                            var target = new Target { Type = currentType, Name = currentName };
                            int pos = m.Body.Instructions.IndexOf(ins);
                            int firstArray = -1;
                            for (int k = 0; k < call.Parameters.Count; k++)
                                if (call.Parameters[k].ParameterType.FullName == "System.Type[]") { firstArray = k; break; }
                            if (firstArray >= 0)
                            {
                                int start = pos - (call.Parameters.Count - firstArray);
                                for (int k = start; k < pos; k++)
                                {
                                    if (k < 0 || m.Body.Instructions[k].OpCode.Code != Mono.Cecil.Cil.Code.Ldnull)
                                    {
                                        errors.Add("unsupported filtered dynamic target lookup in " + cls.FullName);
                                        break;
                                    }
                                }
                            }
                            result.AddRange(Resolve(target, errors));
                            currentType = null;
                            currentName = null;
                        }
                        else if ((owner == "HarmonyLib.AccessTools" && (call.Name.Contains("Property") || call.Name.Contains("Constructor"))) ||
                                 (owner == "System.Type" && (call.Name == "GetMethod" || call.Name == "GetMethods" || call.Name == "GetConstructor")))
                        {
                            errors.Add("unsupported dynamic target lookup " + call.FullName + " in " + cls.FullName);
                        }
                    }
                }
            }
        }
        if (result.Count == 0) errors.Add("no dynamic targets could be resolved in " + cls.FullName);
        return result.Distinct().ToList();
    }

    private static string Signature(MethodDefinition m)
    {
        return m.DeclaringType.FullName + "." + m.Name + "(" + string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name + " " + p.Name)) + ")";
    }

    private static void Check(MethodDefinition patch, string kind, MethodDefinition original)
    {
        if (kind == "Transpiler")
        {
            // Transpilers receive IL; Harmony patches can also use the original method.
            foreach (ParameterDefinition p in patch.Parameters)
            {
                if (p.Name == "instructions" || p.Name == "il" || p.Name == "generator" ||
                    p.Name == "original" || p.Name == "originalMethodBase" || p.Name == "logger" ||
                    p.Name == "__originalMethod") continue;
                Fail(patch.FullName + ": unexpected transpiler parameter [" + p.Name + "]");
            }
            return;
        }

        for (int i = 0; i < patch.Parameters.Count; i++)
        {
            ParameterDefinition p = patch.Parameters[i];
            string n = p.Name ?? "";
            string problem = null;
            if (n.StartsWith("___"))
            {
                string field = n.Substring(3);
                if (!HasField(original.DeclaringType, field)) problem = "field [" + field + "] not found";
            }
            else if (Regex.IsMatch(n, "^__[0-9]+$"))
            {
                int index = int.Parse(n.Substring(2));
                if (index >= original.Parameters.Count) problem = "argument index " + index + " not found";
            }
            else if (n == "__instance" || n == "__args" || n == "__originalMethod" || n == "__runOriginal" || n == "__state") { }
            else if (n == "__result")
            {
                if (original.ReturnType.FullName == "System.Void" && original.Name != ".ctor") problem = "__result used on a void method";
            }
            else if (n == "__exception" && kind == "Finalizer") { }
            else if (n == "exception" && kind == "Finalizer" && p.ParameterType.GetElementType().FullName == "System.Exception") { }
            else if (n.StartsWith("__")) problem = "unknown Harmony injection parameter [" + n + "]";
            else if (!original.Parameters.Any(o => o.Name == n)) problem = "parameter [" + n + "] not found";

            if (problem != null)
                Fail(patch.DeclaringType.FullName + "." + patch.Name + ": " + problem + " in " + Signature(original));
        }
    }

    private static int Main(string[] args)
    {
        string modPath = Path.GetFullPath(args[0]);
        Load(modPath);
        for (int i = 1; i < args.Length; i++)
        {
            if (!Directory.Exists(args[i])) continue;
            foreach (string f in Directory.GetFiles(args[i], "*.dll").OrderBy(x => x, StringComparer.Ordinal))
            {
                if (Path.GetFullPath(f) == modPath) continue;
                try { Load(f); } catch (BadImageFormatException) { }
            }
        }
        ModuleDefinition mod = modules[0];
        int classes = 0, patches = 0, targets = 0;
        foreach (TypeDefinition cls in All(mod.Types))
        {
            var classAttrs = Patches(cls).ToList();
            bool methodAttrs = cls.Methods.Any(m => Patches(m).Any());
            if (classAttrs.Count == 0 && !methodAttrs)
            {
                // Manual patches must not silently escape this check.
                foreach (MethodDefinition m in cls.Methods)
                {
                    if (!m.HasBody) continue;
                    foreach (var ins in m.Body.Instructions)
                    {
                        var call = ins.Operand as MethodReference;
                        if (call != null && call.DeclaringType.FullName == "HarmonyLib.Harmony" && call.Name == "Patch")
                            Fail("unsupported manual Harmony.Patch call in " + m.FullName + "; extend this checker to cover it");
                    }
                }
                continue;
            }
            classes++;
            foreach (MethodDefinition m in cls.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    var call = ins.Operand as MethodReference;
                    if (call != null && call.DeclaringType.FullName == "HarmonyLib.Harmony" && call.Name == "Patch")
                        Fail("unsupported manual Harmony.Patch call in " + m.FullName + "; extend this checker to cover it");
                }
            }

            var baseTarget = new Target();
            var baseErrors = new List<string>();
            Merge(baseTarget, classAttrs, baseErrors);
            foreach (string e in baseErrors) Fail(cls.FullName + ": " + e);

            MethodDefinition[] dynamic = cls.Methods.Where(m => Kind(m) == "TargetMethod" || Kind(m) == "TargetMethods").ToArray();
            int found = 0;
            foreach (MethodDefinition patch in cls.Methods)
            {
                string kind = Kind(patch);
                if (kind == null || kind == "Prepare" || kind == "Cleanup" || kind == "TargetMethod" || kind == "TargetMethods") continue;
                found++;
                patches++;
                var errors = new List<string>();
                Target t = baseTarget.Copy();
                Merge(t, Patches(patch), errors);
                List<MethodDefinition> originals = dynamic.Length > 0 ? DynamicTargets(cls, errors) : Resolve(t, errors);
                foreach (string e in errors.Distinct()) Fail(cls.FullName + "." + patch.Name + ": " + e);
                if (kind == "Unknown" || kind == "Reverse")
                {
                    Fail(patch.FullName + ": unsupported Harmony patch kind " + kind);
                    continue;
                }
                foreach (MethodDefinition original in originals)
                {
                    targets++;
                    Check(patch, kind, original);
                }
            }
            if (found == 0) Fail(cls.FullName + ": no patch methods found");
        }
        if (failures > 0)
        {
            Console.WriteLine("FAILED: " + failures + " Harmony problem(s); checked " + classes + " patch classes and " + patches + " patch methods.");
            return 1;
        }
        Console.WriteLine("OK: " + classes + " Harmony patch classes, " + patches + " patch methods, " + targets + " target bindings match the game and library assemblies.");
        return 0;
    }
}
