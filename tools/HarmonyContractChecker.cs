using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class HarmonyContractChecker
{
    private sealed class Issue
    {
        public string Severity;
        public string Category;
        public string Location;
        public string Message;
    }

    private static readonly HashSet<string> SpecialHarmonyParams = new HashSet<string>(StringComparer.Ordinal)
    {
        "__instance", "__result", "__state", "__originalMethod", "__args", "__runOriginal", "__exception"
    };

    public static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: HarmonyContractChecker.exe <ModDllPath> <ManagedDir> [BepInExCoreDir]");
            return 2;
        }

        string modDllPath = Path.GetFullPath(args[0]);
        string managedDir = Path.GetFullPath(args[1]);
        string bepInExCoreDir = args.Length >= 3 ? Path.GetFullPath(args[2]) : null;

        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(modDllPath));
        resolver.AddSearchDirectory(managedDir);
        if (!string.IsNullOrEmpty(bepInExCoreDir) && Directory.Exists(bepInExCoreDir))
            resolver.AddSearchDirectory(bepInExCoreDir);

        var readerParams = new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = false };
        AssemblyDefinition modAsm = AssemblyDefinition.ReadAssembly(modDllPath, readerParams);

        var issues = new List<Issue>();
        int checkedRefs = 0;
        int checkedAccessTools = 0;
        int checkedPatchPairs = 0;
        int unresolvedPatchSites = 0;

        // 1. Verify all external Type/Method/Field references in Mod DLL resolve against real Managed + BepInEx assemblies
        foreach (ModuleDefinition module in modAsm.Modules)
        {
            foreach (TypeReference tr in module.GetTypeReferences())
            {
                checkedRefs++;
                try
                {
                    if (tr.Resolve() == null)
                    {
                        issues.Add(new Issue
                        {
                            Severity = "ERROR",
                            Category = "MissingTypeRef",
                            Location = module.Name,
                            Message = "Unresolved type reference: " + tr.FullName
                        });
                    }
                }
                catch (Exception ex)
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "MissingTypeRef",
                        Location = module.Name,
                        Message = "Exception resolving type " + tr.FullName + ": " + ex.Message
                    });
                }
            }

            foreach (MemberReference mr in module.GetMemberReferences())
            {
                checkedRefs++;
                try
                {
                    MethodReference mref = mr as MethodReference;
                    FieldReference fref = mr as FieldReference;
                    if (mref != null)
                    {
                        if (mref.DeclaringType is ArrayType) continue;
                        if (mref.Resolve() == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "MissingMethodRef",
                                Location = module.Name,
                                Message = "Unresolved method reference: " + mref.FullName
                            });
                        }
                    }
                    else if (fref != null)
                    {
                        if (fref.Resolve() == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "MissingFieldRef",
                                Location = module.Name,
                                Message = "Unresolved field reference: " + fref.FullName
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "MissingMemberRef",
                        Location = module.Name,
                        Message = "Exception resolving member " + mr.FullName + ": " + ex.Message
                    });
                }
            }
        }

        // 2. Scan all methods in Mod DLL for AccessTools.* string lookups and Harmony.Patch(...) calls
        var allModTypes = new List<TypeDefinition>();
        foreach (ModuleDefinition module in modAsm.Modules)
        {
            foreach (TypeDefinition t in module.Types)
                CollectTypes(t, allModTypes);
        }

        foreach (TypeDefinition type in allModTypes)
        {
            foreach (MethodDefinition method in type.Methods)
            {
                if (!method.HasBody) continue;
                AnalyzeMethodBody(method, issues, ref checkedAccessTools, ref checkedPatchPairs, ref unresolvedPatchSites);
            }
        }

        int errors = issues.Count(i => i.Severity == "ERROR");
        int warnings = issues.Count(i => i.Severity == "WARN");

        Console.WriteLine(string.Format(
            "SUMMARY: CheckedMemberRefs={0} CheckedAccessTools={1} CheckedPatchPairs={2} UnresolvedDynamicPatchSites={3} Errors={4} Warnings={5}",
            checkedRefs, checkedAccessTools, checkedPatchPairs, unresolvedPatchSites, errors, warnings));

        foreach (Issue iss in issues.Where(i => i.Severity == "ERROR"))
        {
            Console.WriteLine(string.Format("[ERROR][{0}] {1} :: {2}", iss.Category, iss.Location, iss.Message));
        }
        foreach (Issue iss in issues.Where(i => i.Severity == "WARN").Take(50))
        {
            Console.WriteLine(string.Format("[WARN][{0}] {1} :: {2}", iss.Category, iss.Location, iss.Message));
        }

        return errors > 0 ? 1 : 0;
    }

    private static void CollectTypes(TypeDefinition t, List<TypeDefinition> list)
    {
        list.Add(t);
        foreach (TypeDefinition nested in t.NestedTypes)
            CollectTypes(nested, list);
    }

    private static void AnalyzeMethodBody(
        MethodDefinition caller,
        List<Issue> issues,
        ref int checkedAccessTools,
        ref int checkedPatchPairs,
        ref int unresolvedPatchSites)
    {
        var instrs = caller.Body.Instructions;
        // Track simple local variable assignments: localIndex -> resolved MethodDefinition or TypeDefinition
        var localMethods = new Dictionary<int, MethodDefinition>();
        var localHarmonyMethods = new Dictionary<int, MethodDefinition>();
        var localTypes = new Dictionary<int, TypeDefinition>();

        for (int i = 0; i < instrs.Count; i++)
        {
            Instruction ins = instrs[i];
            if (ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt && ins.OpCode != OpCodes.Newobj)
                continue;

            MethodReference callee = ins.Operand as MethodReference;
            if (callee == null) continue;

            string declName = callee.DeclaringType.FullName;

            // Track AccessTools.Method / Field / Property / PropertyGetter / PropertySetter / EnumeratorMoveNext
            if (declName == "HarmonyLib.AccessTools")
            {
                if (callee.Name == "Method" && callee.Parameters.Count >= 2 &&
                    callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                    callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition targetType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string methodName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (targetType != null && !string.IsNullOrEmpty(methodName))
                    {
                        checkedAccessTools++;
                        var matches = FindMethodsInHierarchy(targetType, methodName);
                        if (matches.Count == 0)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "AccessToolsMethodMissing",
                                Location = caller.FullName,
                                Message = string.Format("AccessTools.Method({0}, \"{1}\") not found in type hierarchy", targetType.FullName, methodName)
                            });
                        }
                        else if (matches.Count == 1)
                        {
                            RecordStoreLocalMethod(instrs, i, matches[0], localMethods);
                        }
                        else
                        {
                            // If parameter types array is passed, try to disambiguate; otherwise store first if exact match not needed
                            var exact = TryDisambiguateByParamTypes(instrs, i, callee.Parameters.Count, matches);
                            if (exact != null)
                                RecordStoreLocalMethod(instrs, i, exact, localMethods);
                        }
                    }
                }
                else if ((callee.Name == "Field" || callee.Name == "FieldRefAccess") &&
                         callee.Parameters.Count >= 2 &&
                         callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                         callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition targetType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string fieldName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (targetType != null && !string.IsNullOrEmpty(fieldName))
                    {
                        checkedAccessTools++;
                        if (FindFieldInHierarchy(targetType, fieldName) == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "AccessToolsFieldMissing",
                                Location = caller.FullName,
                                Message = string.Format("AccessTools.Field({0}, \"{1}\") not found in type hierarchy", targetType.FullName, fieldName)
                            });
                        }
                    }
                }
                else if ((callee.Name == "PropertyGetter" || callee.Name == "PropertySetter" || callee.Name == "Property") &&
                         callee.Parameters.Count >= 2 &&
                         callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                         callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition targetType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string propName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (targetType != null && !string.IsNullOrEmpty(propName))
                    {
                        checkedAccessTools++;
                        PropertyDefinition prop = FindPropertyInHierarchy(targetType, propName);
                        if (prop == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "AccessToolsPropertyMissing",
                                Location = caller.FullName,
                                Message = string.Format("AccessTools.{0}({1}, \"{2}\") not found in type hierarchy", callee.Name, targetType.FullName, propName)
                            });
                        }
                        else if (callee.Name == "PropertyGetter" && prop.GetMethod != null)
                        {
                            RecordStoreLocalMethod(instrs, i, prop.GetMethod, localMethods);
                        }
                        else if (callee.Name == "PropertySetter" && prop.SetMethod != null)
                        {
                            RecordStoreLocalMethod(instrs, i, prop.SetMethod, localMethods);
                        }
                    }
                }
                else if (callee.Name == "EnumeratorMoveNext" && callee.Parameters.Count == 1)
                {
                    MethodDefinition inner = TryFindMethodFromPrev(instrs, i - 1, localMethods);
                    if (inner != null)
                    {
                        MethodDefinition moveNext = FindEnumeratorMoveNext(inner);
                        if (moveNext != null)
                            RecordStoreLocalMethod(instrs, i, moveNext, localMethods);
                    }
                }
            }
            else if (declName == "HarmonyLib.HarmonyMethod" && callee.Name == ".ctor")
            {
                // new HarmonyMethod(typeof(P), "Name", ...) or new HarmonyMethod(MethodInfo)
                MethodDefinition patchMethod = null;
                if (callee.Parameters.Count >= 2 &&
                    callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                    callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition pType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string pName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (pType != null && !string.IsNullOrEmpty(pName))
                    {
                        var ms = FindMethodsInHierarchy(pType, pName);
                        if (ms.Count == 0)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "HarmonyMethodMissing",
                                Location = caller.FullName,
                                Message = string.Format("new HarmonyMethod({0}, \"{1}\") method not found", pType.FullName, pName)
                            });
                        }
                        else if (ms.Count == 1)
                        {
                            patchMethod = ms[0];
                        }
                    }
                }
                else if (callee.Parameters.Count == 1 && callee.Parameters[0].ParameterType.FullName == "System.Reflection.MethodInfo")
                {
                    patchMethod = TryFindMethodFromPrev(instrs, i - 1, localMethods);
                }

                if (patchMethod != null)
                    RecordStoreLocalMethod(instrs, i, patchMethod, localHarmonyMethods);
            }
            else if (declName == "HarmonyLib.Harmony" && callee.Name == "Patch")
            {
                // Analyze Harmony.Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null, HarmonyMethod finalizer = null, ...)
                var argExprs = CollectCallArguments(instrs, i, callee.Parameters.Count);
                if (argExprs == null || argExprs.Count < 2)
                {
                    unresolvedPatchSites++;
                    continue;
                }

                MethodDefinition target = ResolveMethodFromSlice(instrs, argExprs[0].Start, argExprs[0].End, localMethods, localTypes);
                if (target == null)
                {
                    unresolvedPatchSites++;
                    continue;
                }

                string[] roles = { "prefix", "postfix", "transpiler", "finalizer" };
                for (int r = 0; r < roles.Length && (r + 1) < argExprs.Count; r++)
                {
                    var slice = argExprs[r + 1];
                    if (slice.Start == slice.End && instrs[slice.Start].OpCode == OpCodes.Ldnull)
                        continue;

                    MethodDefinition patch = ResolveHarmonyMethodFromSlice(instrs, slice.Start, slice.End, localHarmonyMethods, localMethods, localTypes);
                    if (patch == null) continue;

                    checkedPatchPairs++;
                    ValidatePatchContract(caller.FullName, roles[r], target, patch, issues);
                }
            }
        }
    }

    private struct InstrSlice { public int Start; public int End; }

    private static List<InstrSlice> CollectCallArguments(Mono.Collections.Generic.Collection<Instruction> instrs, int callIdx, int paramCount)
    {
        // Walk backwards tracking net stack delta to partition the paramCount argument expressions
        var slices = new List<InstrSlice>();
        int cursor = callIdx - 1;
        for (int p = paramCount - 1; p >= 0; p--)
        {
            if (cursor < 0) return null;
            int end = cursor;
            int needed = 1; // this argument must produce 1 value on the stack
            while (cursor >= 0 && needed > 0)
            {
                Instruction ins = instrs[cursor];
                if (ins.OpCode.FlowControl == FlowControl.Branch ||
                    ins.OpCode.FlowControl == FlowControl.Cond_Branch ||
                    ins.OpCode.FlowControl == FlowControl.Return ||
                    ins.OpCode.FlowControl == FlowControl.Throw)
                {
                    return null;
                }
                int pushed = GetPushDelta(ins);
                int popped = GetPopDelta(ins);
                needed = needed - pushed + popped;
                cursor--;
            }
            if (needed != 0) return null;
            slices.Add(new InstrSlice { Start = cursor + 1, End = end });
        }
        slices.Reverse();
        return slices;
    }

    private static int GetPushDelta(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
        {
            var mr = ins.Operand as MethodReference;
            if (mr == null) return 0;
            return mr.ReturnType.FullName == "System.Void" ? 0 : 1;
        }
        if (ins.OpCode == OpCodes.Newobj) return 1;
        switch (ins.OpCode.StackBehaviourPush)
        {
            case StackBehaviour.Push0: return 0;
            case StackBehaviour.Push1:
            case StackBehaviour.Pushi:
            case StackBehaviour.Pushi8:
            case StackBehaviour.Pushr4:
            case StackBehaviour.Pushr8:
            case StackBehaviour.Pushref: return 1;
            case StackBehaviour.Push1_push1: return 2;
            default: return 0;
        }
    }

    private static int GetPopDelta(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
        {
            var mr = ins.Operand as MethodReference;
            if (mr == null) return 0;
            return mr.Parameters.Count + (mr.HasThis ? 1 : 0);
        }
        if (ins.OpCode == OpCodes.Newobj)
        {
            var mr = ins.Operand as MethodReference;
            return mr == null ? 0 : mr.Parameters.Count;
        }
        switch (ins.OpCode.StackBehaviourPop)
        {
            case StackBehaviour.Pop0: return 0;
            case StackBehaviour.Pop1:
            case StackBehaviour.Popi:
            case StackBehaviour.Popref: return 1;
            case StackBehaviour.Pop1_pop1:
            case StackBehaviour.Popi_pop1:
            case StackBehaviour.Popi_popi:
            case StackBehaviour.Popi_popi8:
            case StackBehaviour.Popi_popr4:
            case StackBehaviour.Popi_popr8:
            case StackBehaviour.Popref_pop1:
            case StackBehaviour.Popref_popi: return 2;
            case StackBehaviour.Popi_popi_popi:
            case StackBehaviour.Popref_popi_popi:
            case StackBehaviour.Popref_popi_popi8:
            case StackBehaviour.Popref_popi_popr4:
            case StackBehaviour.Popref_popi_popr8:
            case StackBehaviour.Popref_popi_popref: return 3;
            default: return 0;
        }
    }

    private static MethodDefinition ResolveMethodFromSlice(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int start,
        int end,
        Dictionary<int, MethodDefinition> localMethods,
        Dictionary<int, TypeDefinition> localTypes)
    {
        if (start == end)
        {
            int? loc = TryGetLdlocIndex(instrs[start]);
            MethodDefinition m;
            if (loc.HasValue && localMethods.TryGetValue(loc.Value, out m))
                return m;
            return null;
        }

        Instruction last = instrs[end];
        MethodReference mr = last.Operand as MethodReference;
        if ((last.OpCode == OpCodes.Call || last.OpCode == OpCodes.Callvirt) && mr != null)
        {
            if (mr.DeclaringType.FullName == "HarmonyLib.AccessTools")
            {
                if (mr.Name == "Method" && mr.Parameters.Count >= 2)
                {
                    TypeDefinition t = TryFindTypeArgBefore(instrs, end, mr.Parameters.Count, 0, localTypes);
                    string name = TryFindStringArgBefore(instrs, end, mr.Parameters.Count, 1);
                    if (t != null && !string.IsNullOrEmpty(name))
                    {
                        var ms = FindMethodsInHierarchy(t, name);
                        if (ms.Count == 1) return ms[0];
                        if (ms.Count > 1) return TryDisambiguateByParamTypes(instrs, end, mr.Parameters.Count, ms);
                    }
                }
                else if (mr.Name == "PropertyGetter" && mr.Parameters.Count >= 2)
                {
                    TypeDefinition t = TryFindTypeArgBefore(instrs, end, mr.Parameters.Count, 0, localTypes);
                    string name = TryFindStringArgBefore(instrs, end, mr.Parameters.Count, 1);
                    if (t != null && !string.IsNullOrEmpty(name))
                    {
                        var prop = FindPropertyInHierarchy(t, name);
                        return prop != null ? prop.GetMethod : null;
                    }
                }
                else if (mr.Name == "PropertySetter" && mr.Parameters.Count >= 2)
                {
                    TypeDefinition t = TryFindTypeArgBefore(instrs, end, mr.Parameters.Count, 0, localTypes);
                    string name = TryFindStringArgBefore(instrs, end, mr.Parameters.Count, 1);
                    if (t != null && !string.IsNullOrEmpty(name))
                    {
                        var prop = FindPropertyInHierarchy(t, name);
                        return prop != null ? prop.SetMethod : null;
                    }
                }
                else if (mr.Name == "EnumeratorMoveNext" && mr.Parameters.Count == 1)
                {
                    var innerSlices = CollectCallArguments(instrs, end, 1);
                    if (innerSlices != null && innerSlices.Count == 1)
                    {
                        var inner = ResolveMethodFromSlice(instrs, innerSlices[0].Start, innerSlices[0].End, localMethods, localTypes);
                        if (inner != null) return FindEnumeratorMoveNext(inner);
                    }
                }
            }
        }
        return null;
    }

    private static MethodDefinition ResolveHarmonyMethodFromSlice(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int start,
        int end,
        Dictionary<int, MethodDefinition> localHarmonyMethods,
        Dictionary<int, MethodDefinition> localMethods,
        Dictionary<int, TypeDefinition> localTypes)
    {
        if (start == end)
        {
            int? loc = TryGetLdlocIndex(instrs[start]);
            MethodDefinition hm;
            if (loc.HasValue && localHarmonyMethods.TryGetValue(loc.Value, out hm))
                return hm;
            return null;
        }

        Instruction last = instrs[end];
        MethodReference ctor = last.Operand as MethodReference;
        if (last.OpCode == OpCodes.Newobj && ctor != null && ctor.DeclaringType.FullName == "HarmonyLib.HarmonyMethod")
        {
            if (ctor.Parameters.Count >= 2 &&
                ctor.Parameters[0].ParameterType.FullName == "System.Type" &&
                ctor.Parameters[1].ParameterType.FullName == "System.String")
            {
                TypeDefinition pType = TryFindTypeArgBefore(instrs, end, ctor.Parameters.Count, 0, localTypes);
                string pName = TryFindStringArgBefore(instrs, end, ctor.Parameters.Count, 1);
                if (pType != null && !string.IsNullOrEmpty(pName))
                {
                    var ms = FindMethodsInHierarchy(pType, pName);
                    if (ms.Count == 1) return ms[0];
                }
            }
            else if (ctor.Parameters.Count == 1 && ctor.Parameters[0].ParameterType.FullName == "System.Reflection.MethodInfo")
            {
                var innerSlices = CollectCallArguments(instrs, end, 1);
                if (innerSlices != null && innerSlices.Count == 1)
                    return ResolveMethodFromSlice(instrs, innerSlices[0].Start, innerSlices[0].End, localMethods, localTypes);
            }
        }
        return null;
    }

    private static void ValidatePatchContract(string caller, string role, MethodDefinition target, MethodDefinition patch, List<Issue> issues)
    {
        if (!patch.IsStatic)
        {
            issues.Add(new Issue
            {
                Severity = "ERROR",
                Category = "PatchNotStatic",
                Location = caller,
                Message = string.Format("{0} patch {1} for target {2} must be static", role, patch.FullName, target.FullName)
            });
            return;
        }

        if (role == "transpiler")
            return;

        foreach (ParameterDefinition pp in patch.Parameters)
        {
            string pName = pp.Name;
            if (SpecialHarmonyParams.Contains(pName))
            {
                if (pName == "__instance" && target.IsStatic)
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "StaticTargetHasInstance",
                        Location = caller,
                        Message = string.Format("{0} {1} requests __instance on static target {2}", role, patch.Name, target.FullName)
                    });
                }
                else if (pName == "__result" && target.ReturnType.FullName == "System.Void")
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "VoidTargetHasResult",
                        Location = caller,
                        Message = string.Format("{0} {1} requests __result on void target {2}", role, patch.Name, target.FullName)
                    });
                }
                continue;
            }

            if (pName.StartsWith("___", StringComparison.Ordinal))
            {
                string fieldName = pName.Substring(3);
                FieldDefinition fd = FindFieldInHierarchy(target.DeclaringType, fieldName);
                if (fd == null)
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "InjectedFieldMissing",
                        Location = caller,
                        Message = string.Format("{0} {1} injects ___'{2}' which does not exist on {3}", role, patch.Name, fieldName, target.DeclaringType.FullName)
                    });
                }
                continue;
            }

            int posIdx;
            if (pName.StartsWith("__", StringComparison.Ordinal) && int.TryParse(pName.Substring(2), out posIdx))
            {
                if (posIdx < 0 || posIdx >= target.Parameters.Count)
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "PositionalParamOutOfRange",
                        Location = caller,
                        Message = string.Format("{0} {1} requests __{2} but target {3} only has {4} params", role, patch.Name, posIdx, target.FullName, target.Parameters.Count)
                    });
                }
                continue;
            }

            // Regular parameter injection: MUST match a real parameter name on target!
            ParameterDefinition targetParam = target.Parameters.FirstOrDefault(tp => tp.Name == pName);
            if (targetParam == null)
            {
                string validNames = string.Join(", ", target.Parameters.Select(tp => tp.ParameterType.Name + " " + tp.Name));
                issues.Add(new Issue
                {
                    Severity = "ERROR",
                    Category = "PatchParamNameMismatch",
                    Location = caller,
                    Message = string.Format("{0} {1} has parameter '{2}' not found on target {3}({4})", role, patch.Name, pName, target.FullName, validNames)
                });
            }
        }
    }

    private static TypeDefinition TryFindTypeArgBefore(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        int paramCount,
        int argIndex,
        Dictionary<int, TypeDefinition> localTypes)
    {
        var slices = CollectCallArguments(instrs, callIdx, paramCount);
        if (slices == null || argIndex >= slices.Count) return null;
        var s = slices[argIndex];
        // typeof(T) compiles to: ldtoken T; call Type.GetTypeFromHandle
        TypeReference tr = (s.End - s.Start == 1 && instrs[s.Start].OpCode == OpCodes.Ldtoken) ? (instrs[s.Start].Operand as TypeReference) : null;
        if (tr != null)
        {
            try { return tr.Resolve(); } catch { return null; }
        }
        return null;
    }

    private static string TryFindStringArgBefore(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        int paramCount,
        int argIndex)
    {
        var slices = CollectCallArguments(instrs, callIdx, paramCount);
        if (slices == null || argIndex >= slices.Count) return null;
        var s = slices[argIndex];
        if (s.Start == s.End && instrs[s.Start].OpCode == OpCodes.Ldstr)
            return instrs[s.Start].Operand as string;
        return null;
    }

    private static MethodDefinition TryDisambiguateByParamTypes(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        int paramCount,
        List<MethodDefinition> candidates)
    {
        // Best-effort: if paramCount >= 3 and arg 2 is a new Type[] { typeof(...), ... }, match parameter count & types
        if (paramCount < 3) return null;
        var slices = CollectCallArguments(instrs, callIdx, paramCount);
        if (slices == null || slices.Count < 3) return null;
        var s = slices[2];
        var typeRefs = new List<string>();
        for (int k = s.Start; k <= s.End; k++)
        {
            TypeReference tr = instrs[k].Operand as TypeReference;
            if (instrs[k].OpCode == OpCodes.Ldtoken && tr != null)
                typeRefs.Add(tr.FullName);
        }
        if (typeRefs.Count == 0) return null;
        var exact = candidates.Where(m =>
            m.Parameters.Count == typeRefs.Count &&
            Enumerable.Range(0, typeRefs.Count).All(idx => m.Parameters[idx].ParameterType.FullName == typeRefs[idx])).ToList();
        return exact.Count == 1 ? exact[0] : null;
    }

    private static MethodDefinition TryFindMethodFromPrev(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int idx,
        Dictionary<int, MethodDefinition> localMethods)
    {
        if (idx < 0) return null;
        int? loc = TryGetLdlocIndex(instrs[idx]);
        MethodDefinition m;
        if (loc.HasValue && localMethods.TryGetValue(loc.Value, out m))
            return m;
        return null;
    }

    private static void RecordStoreLocalMethod(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        MethodDefinition m,
        Dictionary<int, MethodDefinition> map)
    {
        if (callIdx + 1 >= instrs.Count) return;
        int? loc = TryGetStlocIndex(instrs[callIdx + 1]);
        if (loc.HasValue) map[loc.Value] = m;
    }

    private static int? TryGetLdlocIndex(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Ldloc_0) return 0;
        if (ins.OpCode == OpCodes.Ldloc_1) return 1;
        if (ins.OpCode == OpCodes.Ldloc_2) return 2;
        if (ins.OpCode == OpCodes.Ldloc_3) return 3;
        VariableDefinition v = ins.Operand as VariableDefinition;
        if ((ins.OpCode == OpCodes.Ldloc || ins.OpCode == OpCodes.Ldloc_S) && v != null)
            return v.Index;
        return null;
    }

    private static int? TryGetStlocIndex(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Stloc_0) return 0;
        if (ins.OpCode == OpCodes.Stloc_1) return 1;
        if (ins.OpCode == OpCodes.Stloc_2) return 2;
        if (ins.OpCode == OpCodes.Stloc_3) return 3;
        VariableDefinition v = ins.Operand as VariableDefinition;
        if ((ins.OpCode == OpCodes.Stloc || ins.OpCode == OpCodes.Stloc_S) && v != null)
            return v.Index;
        return null;
    }

    private static List<MethodDefinition> FindMethodsInHierarchy(TypeDefinition type, string name)
    {
        var result = new List<MethodDefinition>();
        TypeDefinition cur = type;
        while (cur != null)
        {
            foreach (MethodDefinition m in cur.Methods)
            {
                if (m.Name == name) result.Add(m);
            }
            if (result.Count > 0) break;
            try { cur = cur.BaseType != null ? cur.BaseType.Resolve() : null; } catch { break; }
        }
        return result;
    }

    private static FieldDefinition FindFieldInHierarchy(TypeDefinition type, string name)
    {
        TypeDefinition cur = type;
        while (cur != null)
        {
            foreach (FieldDefinition f in cur.Fields)
            {
                if (f.Name == name) return f;
            }
            try { cur = cur.BaseType != null ? cur.BaseType.Resolve() : null; } catch { break; }
        }
        return null;
    }

    private static PropertyDefinition FindPropertyInHierarchy(TypeDefinition type, string name)
    {
        TypeDefinition cur = type;
        while (cur != null)
        {
            foreach (PropertyDefinition p in cur.Properties)
            {
                if (p.Name == name) return p;
            }
            try { cur = cur.BaseType != null ? cur.BaseType.Resolve() : null; } catch { break; }
        }
        return null;
    }

    private static MethodDefinition FindEnumeratorMoveNext(MethodDefinition iteratorStarter)
    {
        if (!iteratorStarter.HasBody) return null;
        foreach (Instruction ins in iteratorStarter.Body.Instructions)
        {
            MethodReference ctor = ins.Operand as MethodReference;
            if (ins.OpCode == OpCodes.Newobj && ctor != null)
            {
                TypeDefinition nested = null;
                try { nested = ctor.DeclaringType.Resolve(); } catch { }
                if (nested != null && nested.Interfaces.Any(ii => ii.InterfaceType.FullName == "System.Collections.IEnumerator"))
                {
                    return nested.Methods.FirstOrDefault(m => m.Name == "MoveNext");
                }
            }
        }
        return null;
    }
}
