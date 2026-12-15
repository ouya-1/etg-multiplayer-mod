using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal sealed class HarmonyIndex
{
    internal sealed class Site { internal MethodDefinition Caller, Target; internal Instruction Instruction; }
    private readonly AuditContext ctx;
    internal readonly List<Site> Sites = new List<Site>();
    private readonly List<MethodDefinition> attributes = new List<MethodDefinition>();
    internal HarmonyIndex(AuditContext ctx)
    {
        this.ctx = ctx;
        foreach (var m in ctx.ModMethods)
        {
            if (m.HasCustomAttributes && m.CustomAttributes.Any(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch")
                || m.DeclaringType.HasCustomAttributes && m.DeclaringType.CustomAttributes.Any(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch") &&
                    (m.Name == "Prefix" || m.Name == "Postfix" || m.Name == "Transpiler" || m.Name == "Finalizer" ||
                     m.HasCustomAttributes && m.CustomAttributes.Any(a => a.AttributeType.Namespace == "HarmonyLib")))
                attributes.Add(m);
            if (!m.HasBody) continue;
            foreach (var i in m.Body.Instructions)
            {
                if (i.OpCode.Code != Code.Call && i.OpCode.Code != Code.Callvirt) continue;
                var call = i.Operand as MethodReference;
                if (call == null || call.DeclaringType.FullName != "HarmonyLib.Harmony" || call.Name != "Patch") continue;
                var site = new Site { Caller = m, Instruction = i };
                // This narrow pattern only accepts an inline target in the same straight-line block.
                for (var p = i.Previous; p != null && i.Offset - p.Offset <= 160; p = p.Previous)
                {
                    if (p.OpCode.FlowControl == FlowControl.Branch || p.OpCode.FlowControl == FlowControl.Cond_Branch) break;
                    var targetCall = p.Operand as MethodReference;
                    if (targetCall == null || p.OpCode.Code != Code.Call) continue;
                    if (targetCall.DeclaringType.FullName == "HarmonyLib.Harmony" && targetCall.Name == "Patch") break;
                    if (targetCall.DeclaringType.FullName != "HarmonyLib.AccessTools" || targetCall.Name != "Method") continue;
                    if (RemainsFirstArgument(p, i, call.Parameters.Count - 1))
                    {
                        site.Target = Literal(p, targetCall);
                        break;
                    }
                }
                Sites.Add(site);
            }
        }
    }
    // Prove that a MethodInfo stays below the other arguments on the evaluation
    // stack, rather than being consumed to construct a HarmonyMethod argument.
    private static bool RemainsFirstArgument(Instruction start, Instruction end, int expected)
    {
        int above = 0;
        for (var p = start.Next; p != null && p != end; p = p.Next)
        {
            int pop, push;
            var call = p.Operand as MethodReference;
            if (call != null && (p.OpCode.Code == Code.Call || p.OpCode.Code == Code.Callvirt || p.OpCode.Code == Code.Newobj))
            {
                bool ctor = p.OpCode.Code == Code.Newobj;
                pop = call.Parameters.Count + (!ctor && call.HasThis ? 1 : 0);
                push = ctor || call.ReturnType.FullName != "System.Void" ? 1 : 0;
            }
            else
            {
                switch (p.OpCode.StackBehaviourPop)
                {
                    case StackBehaviour.Pop0: pop = 0; break;
                    case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: pop = 1; break;
                    case StackBehaviour.Popref_pop1: case StackBehaviour.Pop1_pop1: case StackBehaviour.Popref_popi: pop = 2; break;
                    case StackBehaviour.Popref_popi_popref: pop = 3; break;
                    default: return false;
                }
                switch (p.OpCode.StackBehaviourPush)
                {
                    case StackBehaviour.Push0: push = 0; break;
                    case StackBehaviour.Push1: case StackBehaviour.Pushi: case StackBehaviour.Pushref: push = 1; break;
                    case StackBehaviour.Push1_push1: push = 2; break;
                    default: return false;
                }
            }
            if (pop > above) return false;
            above += push - pop;
        }
        return above == expected;
    }

    private MethodDefinition Resolve(string type, string name, List<string> args)
    {
        for (var t = ctx.Find(type); t != null; t = t.BaseType == null ? null : ctx.Find(t.BaseType.FullName))
        {
            var candidates = t.Methods.Where(m => m.Name == name &&
                (args == null || m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(args))).Take(2).ToArray();
            if (candidates.Length == 1) return candidates[0];
            if (candidates.Length > 1) return null;
        }
        return null;
    }
    private static TypeReference TypeAt(Instruction token)
    {
        if (token == null || token.OpCode.Code != Code.Ldtoken || token.Next == null
            || token.Next.OpCode.Code != Code.Call) return null;
        var call = token.Next.Operand as MethodReference;
        return call != null && call.DeclaringType.FullName == "System.Type" && call.Name == "GetTypeFromHandle"
            ? token.Operand as TypeReference : null;
    }
    private MethodDefinition Literal(Instruction end, MethodReference call)
    {
        if (call.Parameters.Count < 2 || call.Parameters.Count > 4 || call.Parameters[0].ParameterType.FullName != "System.Type"
            || call.Parameters[1].ParameterType.FullName != "System.String") return null;
        for (var s = end.Previous; s != null && end.Offset - s.Offset <= 110; s = s.Previous)
        {
            if (s.OpCode.FlowControl == FlowControl.Branch || s.OpCode.FlowControl == FlowControl.Cond_Branch) return null;
            if (s.OpCode.Code != Code.Ldstr) continue;
            var type = TypeAt(s.Previous == null ? null : s.Previous.Previous);
            if (type == null) return null;
            var p = s.Next;
            List<string> args = null;
            if (call.Parameters.Count > 2)
            {
                if (p == end) return null;
                if (p.OpCode.Code == Code.Ldnull) p = p.Next;
                else
                {
                    args = new List<string>();
                    var field = p.Operand as FieldReference;
                    if (p.OpCode.Code == Code.Ldsfld && field != null && field.FullName == "System.Type[] System.Type::EmptyTypes") p = p.Next;
                    else
                    {
                        int count = SmallInt(p);
                        p = p.Next;
                        if (count < 0 || p == null || p.OpCode.Code != Code.Newarr
                            || !(p.Operand is TypeReference) || ((TypeReference)p.Operand).FullName != "System.Type") return null;
                        p = p.Next;
                        // Framework csc often initializes a literal Type[] through a temporary local.
                        int local = LocalIndex(p, true);
                        if (local >= 0) p = p.Next;
                        for (int index = 0; index < count; index++)
                        {
                            if (p == null || (local < 0 ? p.OpCode.Code != Code.Dup : LocalIndex(p, false) != local)
                                || SmallInt(p.Next) != index) return null;
                            var arg = TypeAt(p.Next.Next);
                            if (arg == null) return null;
                            args.Add(arg.FullName);
                            p = p.Next.Next.Next.Next;
                            if (p == null || p.OpCode.Code != Code.Stelem_Ref) return null;
                            p = p.Next;
                        }
                        if (local >= 0)
                        {
                            if (LocalIndex(p, false) != local) return null;
                            p = p.Next;
                        }
                    }
                }
            }
            if (call.Parameters.Count == 4) { if (p == null || p.OpCode.Code != Code.Ldnull) return null; p = p.Next; }
            return p == end ? Resolve(type.FullName, (string)s.Operand, args) : null;
        }
        return null;
    }
    private static int LocalIndex(Instruction i, bool store)
    {
        if (i == null) return -1;
        switch (i.OpCode.Code)
        {
            case Code.Stloc_0: return store ? 0 : -1;
            case Code.Stloc_1: return store ? 1 : -1;
            case Code.Stloc_2: return store ? 2 : -1;
            case Code.Stloc_3: return store ? 3 : -1;
            case Code.Ldloc_0: return store ? -1 : 0;
            case Code.Ldloc_1: return store ? -1 : 1;
            case Code.Ldloc_2: return store ? -1 : 2;
            case Code.Ldloc_3: return store ? -1 : 3;
            case Code.Stloc: case Code.Stloc_S: return store ? ((VariableDefinition)i.Operand).Index : -1;
            case Code.Ldloc: case Code.Ldloc_S: return store ? -1 : ((VariableDefinition)i.Operand).Index;
            default: return -1;
        }
    }

    private static int SmallInt(Instruction i)
    {
        if (i == null) return -1;
        switch (i.OpCode.Code)
        {
            case Code.Ldc_I4_0: return 0; case Code.Ldc_I4_1: return 1; case Code.Ldc_I4_2: return 2;
            case Code.Ldc_I4_3: return 3; case Code.Ldc_I4_4: return 4; case Code.Ldc_I4_5: return 5;
            case Code.Ldc_I4_6: return 6; case Code.Ldc_I4_7: return 7; case Code.Ldc_I4_8: return 8;
            default: return -1;
        }
    }
    private MethodDefinition AttributeTarget(MethodDefinition m)
    {
        string type = null, name = null; List<string> args = null;
        foreach (var a in m.DeclaringType.CustomAttributes.Concat(m.CustomAttributes))
        {
            if (a.AttributeType.FullName != "HarmonyLib.HarmonyPatch") continue;
            foreach (var value in a.ConstructorArguments)
            {
                var tr = value.Value as TypeReference;
                if (tr != null) type = tr.FullName;
                else if (value.Value is string) name = (string)value.Value;
                else if (value.Value is CustomAttributeArgument[])
                {
                    args = new List<string>();
                    foreach (var elem in (CustomAttributeArgument[])value.Value)
                    {
                        var param = elem.Value as TypeReference;
                        if (param == null) return null;
                        args.Add(param.FullName);
                    }
                }
                else return null;
            }
        }
        return type == null || name == null ? null : Resolve(type, name, args);
    }
    internal void Report()
    {
        foreach (var s in Sites)
            ctx.Result.Add("harmony", s.Target == null ? "UNKNOWN" : "VERIFIED", s.Caller, s.Instruction,
                s.Target == null ? "Unresolved/dynamic Harmony target" : "Exact target: " + s.Target.FullName);
        foreach (var m in attributes)
        {
            MethodDefinition target = null;
            try { target = AttributeTarget(m); }
            catch (AssemblyResolutionException) { }
            ctx.Result.Add("harmony", target == null ? "UNKNOWN" : "VERIFIED", m, null,
                target == null ? "Unresolved HarmonyPatch attributes" : "Exact attribute target: " + target.FullName);
        }
        if (Sites.Count == 0 && attributes.Count == 0) ctx.Result.Add("harmony", "UNKNOWN", null, null, "No Harmony registrations found");
    }
}
