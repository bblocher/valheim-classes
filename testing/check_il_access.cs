using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal sealed class AccessResolver : DefaultAssemblyResolver
{
    private readonly Dictionary<string, AssemblyDefinition> loaded = new Dictionary<string, AssemblyDefinition>(StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Directories = new List<string>();

    public void Add(AssemblyDefinition a)
    {
        if (!loaded.ContainsKey(a.Name.Name)) loaded.Add(a.Name.Name, a);
    }

    public override AssemblyDefinition Resolve(AssemblyNameReference name)
    {
        AssemblyDefinition a;
        if (loaded.TryGetValue(name.Name, out a)) return a;
        foreach (string dir in Directories)
        {
            string p = Path.Combine(dir, name.Name + ".dll");
            if (!File.Exists(p)) continue;
            a = AssemblyDefinition.ReadAssembly(p, new ReaderParameters { AssemblyResolver = this, InMemory = true });
            loaded[name.Name] = a;
            return a;
        }
        throw new AssemblyResolutionException(name);
    }

    public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
    {
        return Resolve(name);
    }

    public IEnumerable<AssemblyDefinition> Loaded { get { return loaded.Values.ToArray(); } }
}

internal static class CheckIlAccess
{
    private static readonly HashSet<string> seen = new HashSet<string>();
    private static int failures;
    private static int unresolved;
    private static int structural;
    private static int checkedRefs;
    private static ModuleDefinition mod;

    private static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> roots)
    {
        foreach (TypeDefinition t in roots)
        {
            yield return t;
            foreach (TypeDefinition n in All(t.NestedTypes)) yield return n;
        }
    }

    private static TypeDefinition ResolveType(TypeReference t)
    {
        if (t == null) throw new Exception("missing type");
        if (t is GenericInstanceType) return ResolveType(((GenericInstanceType)t).ElementType);
        if (t is TypeSpecification && !(t is ArrayType))
        {
            TypeSpecification s = (TypeSpecification)t;
            if (s is OptionalModifierType || s is RequiredModifierType || s is ByReferenceType || s is PointerType || s is PinnedType)
                return ResolveType(s.ElementType);
        }
        if (t is ArrayType || t is TypeReference && (t.IsGenericParameter || t.IsFunctionPointer)) 
            throw new Exception("special type " + t.FullName);
        TypeDefinition d = t.Resolve();
        if (d == null) throw new Exception("type " + t.FullName);
        return d;
    }

    private static bool PublicType(TypeDefinition t)
    {
        for (; t != null; t = t.DeclaringType)
        {
            if (t.IsNested ? !t.IsNestedPublic : !t.IsPublic) return false;
        }
        return true;
    }

    private static string Access(FieldDefinition f)
    {
        switch (f.Attributes & FieldAttributes.FieldAccessMask)
        {
            case FieldAttributes.Public: return "public";
            case FieldAttributes.Private: return "private";
            case FieldAttributes.Family: return "protected";
            case FieldAttributes.Assembly: return "internal";
            case FieldAttributes.FamORAssem: return "protected internal";
            case FieldAttributes.FamANDAssem: return "private protected";
            default: return "private";
        }
    }

    private static string Access(MethodDefinition m)
    {
        switch (m.Attributes & MethodAttributes.MemberAccessMask)
        {
            case MethodAttributes.Public: return "public";
            case MethodAttributes.Private: return "private";
            case MethodAttributes.Family: return "protected";
            case MethodAttributes.Assembly: return "internal";
            case MethodAttributes.FamORAssem: return "protected internal";
            case MethodAttributes.FamANDAssem: return "private protected";
            default: return "private";
        }
    }

    private static string Where(MethodDefinition caller, Instruction ins)
    {
        string s = caller.DeclaringType.FullName + "::" + caller.Name;
        if (ins != null && caller.DebugInformation.HasSequencePoints)
        {
            SequencePoint point = caller.DebugInformation.SequencePoints.LastOrDefault(p => !p.IsHidden && p.Offset <= ins.Offset);
            if (point != null) s += " (" + Path.GetFileName(point.Document.Url) + ":" + point.StartLine + ")";
        }
        return s;
    }

    private static void Fail(string message)
    {
        if (!seen.Add(message)) return;
        failures++;
        Console.WriteLine("FAIL: " + message);
    }

    private static void CheckType(TypeReference t, string where)
    {
        if (t == null || t.IsGenericParameter || t.IsFunctionPointer) return;
        if (t is GenericInstanceType)
        {
            GenericInstanceType g = (GenericInstanceType)t;
            CheckType(g.ElementType, where);
            foreach (TypeReference a in g.GenericArguments) CheckType(a, where);
            return;
        }
        if (t is TypeSpecification)
        {
            if (t is RequiredModifierType) CheckType(((RequiredModifierType)t).ModifierType, where);
            if (t is OptionalModifierType) CheckType(((OptionalModifierType)t).ModifierType, where);
            CheckType(((TypeSpecification)t).ElementType, where);
            return;
        }
        if (t.MetadataType == MetadataType.Void) return;
        try
        {
            TypeDefinition d = ResolveType(t);
            if (d.Module == mod) return;
            if (!PublicType(d)) Fail("non-public type " + d.FullName + " <- " + where);
        }
        catch (Exception e)
        {
            Unresolved(t.FullName, where, e);
        }
    }

    private static void Unresolved(string target, string where, Exception e)
    {
        string message = "FAIL: unresolved " + target + " <- " + where + " (" + e.Message + ")";
        if (!seen.Add(message)) return;
        failures++;
        unresolved++;
        Console.WriteLine(message);
    }

    private static void CheckMember(object operand, string where, MethodDefinition caller, Instruction ins)
    {
        if (operand is GenericInstanceMethod)
        {
            GenericInstanceMethod gm = (GenericInstanceMethod)operand;
            foreach (TypeReference a in gm.GenericArguments) CheckType(a, where);
            operand = gm.ElementMethod;
        }
        if (!(operand is FieldReference) && !(operand is MethodReference))
        {
            if (operand is TypeReference) CheckType((TypeReference)operand, where);
            if (operand is CallSite)
            {
                CallSite cs = (CallSite)operand;
                CheckType(cs.ReturnType, where);
                foreach (ParameterDefinition p in cs.Parameters) CheckType(p.ParameterType, where);
            }
            return;
        }
        MemberReference member = (MemberReference)operand;
        TypeReference dt = member.DeclaringType;
        if (dt == null) return;

        // Array constructors and methods are generated by the runtime.
        if (dt is ArrayType)
        {
            CheckType(dt, where);
            return;
        }
        if (dt.IsGenericParameter) return;

        try
        {
            TypeDefinition d = ResolveType(dt);
            if (d.Module == mod)
            {
                CheckGenericArgs(dt, where);
                return;
            }
            checkedRefs++;
            TypeDefinition declaring;
            string access;
            bool isPublic;
            string kind;
            if (member is FieldReference)
            {
                FieldDefinition f = ((FieldReference)member).Resolve();
                if (f == null) throw new Exception("field not found");
                declaring = f.DeclaringType;
                access = Access(f);
                isPublic = f.IsPublic;
                kind = "field";
            }
            else
            {
                MethodReference mr = (MethodReference)member;
                MethodDefinition m = mr.Resolve();
                if (m == null) throw new Exception("method not found");
                declaring = m.DeclaringType;
                access = Access(m);
                isPublic = m.IsPublic;
                kind = "method";

                // Constructing a subclass necessarily calls its base constructor.
                // Only a protected constructor of the immediate external base is exempt.
                if (!isPublic && m.IsConstructor && !m.IsStatic && (m.IsFamily || m.IsFamilyOrAssembly)
                    && caller != null && caller.IsConstructor && !caller.IsStatic
                    && ins != null && ins.OpCode == OpCodes.Call
                    && caller.DeclaringType.BaseType != null)
                {
                    TypeDefinition baseType = ResolveType(caller.DeclaringType.BaseType);
                    if (baseType == declaring && PublicType(declaring))
                    {
                        structural++;
                        CheckGenericArgs(dt, where);
                        return;
                    }
                }

                if (mr.Parameters != null)
                {
                    CheckType(mr.ReturnType, where);
                    foreach (ParameterDefinition p in mr.Parameters) CheckType(p.ParameterType, where);
                }
            }
            if (member is FieldReference) CheckType(((FieldReference)member).FieldType, where);
            if (declaring.Module == mod) { CheckGenericArgs(dt, where); return; }

            if (!isPublic)
            {
                Fail("non-public " + access + " " + kind + " " + declaring.FullName + "::" + member.Name + " <- " + where);
            }
            else if (!PublicType(declaring))
            {
                Fail("member of non-public type " + declaring.FullName + "::" + member.Name + " <- " + where);
            }
            else if (!PublicType(d))
            {
                Fail("member accessed through non-public type " + d.FullName + "::" + member.Name + " <- " + where);
            }
            CheckGenericArgs(dt, where);
        }
        catch (Exception e)
        {
            Unresolved((member is FieldReference ? "field " : "method ") + member.FullName, where, e);
        }
    }

    private static void CheckGenericArgs(TypeReference t, string where)
    {
        if (t is GenericInstanceType)
        {
            foreach (TypeReference a in ((GenericInstanceType)t).GenericArguments) CheckType(a, where);
        }
        while (t != null && !(t is TypeSpecification))
        {
            t = t.DeclaringType;
            if (t is GenericInstanceType) CheckGenericArgs(t, where);
        }
    }

    private static void Attributes(ICustomAttributeProvider provider, string where)
    {
        if (!provider.HasCustomAttributes) return;
        foreach (CustomAttribute a in provider.CustomAttributes)
        {
            CheckType(a.AttributeType, where);
            if (a.Constructor != null) CheckMember(a.Constructor, where + " attribute", null, null);
            foreach (CustomAttributeArgument arg in a.ConstructorArguments) AttributeArg(arg, where);
            foreach (CustomAttributeNamedArgument arg in a.Fields)
            {
                AttributeArg(arg.Argument, where);
            }
            foreach (CustomAttributeNamedArgument arg in a.Properties)
            {
                AttributeArg(arg.Argument, where);
            }
        }
    }

    private static void AttributeArg(CustomAttributeArgument arg, string where)
    {
        if (arg.Value is TypeReference) CheckType((TypeReference)arg.Value, where + " attribute");
        if (arg.Value is CustomAttributeArgument[]) 
            foreach (CustomAttributeArgument a in (CustomAttributeArgument[])arg.Value) AttributeArg(a, where);
    }

    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: check_il_access <mod dll> <Managed directory> [dependency directories...]");
            return 2;
        }
        if (!File.Exists(args[0]) || !Directory.Exists(args[1]))
        {
            Console.Error.WriteLine("FAIL: expected a mod DLL and a Managed directory.");
            return 2;
        }
        try
        {
            using (AccessResolver resolver = new AccessResolver())
            {
                for (int i = 1; i < args.Length; i++)
                {
                    if (!Directory.Exists(args[i])) throw new DirectoryNotFoundException(args[i]);
                    resolver.Directories.Add(args[i]);
                }
                ReaderParameters rp = new ReaderParameters { AssemblyResolver = resolver, InMemory = true, ReadingMode = ReadingMode.Immediate };
                AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(args[0], rp);
                resolver.Add(assembly);
                mod = assembly.MainModule;

                foreach (TypeDefinition t in All(mod.Types))
                {
                    if (t.BaseType != null) CheckType(t.BaseType, t.FullName + " base type");
                    foreach (InterfaceImplementation i in t.Interfaces) CheckType(i.InterfaceType, t.FullName + " interface");
                    Attributes(t, t.FullName);
                    foreach (GenericParameter g in t.GenericParameters)
                    foreach (FieldDefinition f in t.Fields)
                    {
                        CheckType(f.FieldType, t.FullName + "::" + f.Name);
                        Attributes(f, t.FullName + "::" + f.Name);
                    }
                    foreach (PropertyDefinition p in t.Properties) Attributes(p, t.FullName + "::" + p.Name);
                    foreach (EventDefinition e in t.Events) Attributes(e, t.FullName + "::" + e.Name);
                    foreach (MethodDefinition m in t.Methods)
                    {
                        string where = t.FullName + "::" + m.Name;
                        Attributes(m, where);
                        CheckType(m.ReturnType, where);
                        foreach (ParameterDefinition p in m.Parameters)
                        {
                            CheckType(p.ParameterType, where);
                            Attributes(p, where);
                        }
                        foreach (GenericParameter g in m.GenericParameters)
                        foreach (MethodReference o in m.Overrides) CheckMember(o, where + " override", m, null);
                        if (!m.HasBody) continue;
                        foreach (VariableDefinition v in m.Body.Variables) CheckType(v.VariableType, where);
                        foreach (ExceptionHandler h in m.Body.ExceptionHandlers)
                            if (h.CatchType != null) CheckType(h.CatchType, where);
                        foreach (Instruction ins in m.Body.Instructions)
                        {
                            if (ins.Operand is MemberReference || ins.Operand is CallSite)
                                CheckMember(ins.Operand, Where(m, ins), m, ins);
                        }
                    }
                }
                GC.KeepAlive(assembly);
                if (checkedRefs == 0) Fail("no external member references were checked");
                Console.WriteLine((failures == 0 ? "OK" : "FAILED") + ": IL access scan checked " + checkedRefs
                    + " external references; " + failures + " failures (" + unresolved + " unresolved), baseline 0; "
                    + structural + " required protected base constructor calls.");
                return failures == 0 ? 0 : 1;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("FAIL: IL access scan could not complete: " + e);
            return 2;
        }
    }
}
