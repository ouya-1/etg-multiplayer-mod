using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Reachability and back edges are leads, not call frequencies, bytes or proof of a regression.
// In particular, an Ensure cache miss may only be paid during a cold bind.
internal static class HotPathBoxingRule
{
    private static bool Root(MethodDefinition m)
    {
        string name = m.Name;
        return name == "Update" || name == "FixedUpdate" || name == "LateUpdate" || name == "OnGUI"
            || name == "ApplyEnemyBodyFrame" || name == "MoveNext" || name.EndsWith(".MoveNext", StringComparison.Ordinal)
            || name.StartsWith("Tick", StringComparison.Ordinal) || name.StartsWith("Ensure", StringComparison.Ordinal)
            || name.EndsWith("Prefix", StringComparison.Ordinal) || name.EndsWith("Postfix", StringComparison.Ordinal)
            || name == "Finalizer" || m.Parameters.Any(p => p.Name == "__instance" || p.Name == "__result")
            || m.CustomAttributes.Any(a => a.AttributeType.Namespace == "HarmonyLib")
            || m.DeclaringType.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPatch");
    }

    private static string Cost(Instruction i, MethodReference call)
    {
        if (i.OpCode.Code == Code.Box || i.OpCode.Code == Code.Newarr)
            return i.OpCode + " " + i.Operand;
        if (call == null) return null;
        TypeReference owner = call.DeclaringType;
        if (i.OpCode.Code == Code.Newobj && !owner.IsValueType) return "newobj " + owner.FullName;
        if (i.OpCode.Code != Code.Call && i.OpCode.Code != Code.Callvirt) return null;
        if (call.Name == "GetComponent" && call.Parameters.Count == 1
            && call.Parameters[0].ParameterType.FullName == "System.String") return "GetComponent(string)";
        if (owner.Namespace == "System.Reflection" && (call.Name == "GetValue" || call.Name == "Invoke")
            || owner.FullName == "System.Linq.Enumerable"
            || owner.FullName == "System.String" && (call.Name == "Format" || call.Name == "Concat")
            || call.ReturnType.IsArray && owner.Namespace.StartsWith("UnityEngine", StringComparison.Ordinal))
            return owner.FullName + "::" + call.Name;
        return null;
    }

    // Use only local Cecil definitions: resolving arbitrary method references can load dependencies.
    private static MethodDefinition Local(MethodReference reference, IDictionary<string, MethodDefinition> methods)
    {
        MethodDefinition target;
        return reference != null && methods.TryGetValue(reference.GetElementMethod().FullName, out target) ? target : null;
    }

    private static bool Linear(MethodReference call)
    {
        string owner = call.DeclaringType.FullName;
        return (owner.StartsWith("System.Collections.Generic.List`1", StringComparison.Ordinal)
                || owner == "System.Array" || owner == "System.Linq.Enumerable")
            && (call.Name == "Contains" || call.Name == "IndexOf" || call.Name == "Find"
                || call.Name == "Remove" || call.Name == "RemoveAt" || call.Name == "FirstOrDefault");
    }

    internal static void Run(AuditContext ctx)
    {
        var bodies = ctx.ModMethods.Where(m => m.HasBody).ToList();
        var methods = new Dictionary<string, MethodDefinition>();
        var patchNames = new HashSet<string>();
        var loops = new Dictionary<MethodDefinition, List<Instruction>>();
        foreach (var m in bodies)
        {
            methods[m.FullName] = m;
            var code = m.Body.Instructions;
            if (code.Any(i => i.Operand is MethodReference
                && ((MethodReference)i.Operand).DeclaringType.FullName == "HarmonyLib.HarmonyMethod"))
                foreach (var i in code) if (i.OpCode.Code == Code.Ldstr) patchNames.Add((string)i.Operand);
            var edges = code.Where(i => i.Operand is Instruction && ((Instruction)i.Operand).Offset < i.Offset
                && (i.OpCode.FlowControl == FlowControl.Cond_Branch || i.OpCode.FlowControl == FlowControl.Branch)).ToList();
            if (edges.Count != 0) loops[m] = edges;
        }

        // Keep generic allocation/loop leads to roots plus two local calls.
        // A string component lookup is much rarer and may sit several layers
        // down the replica-animation chain. Follow local calls to that leaf.
        // Ensure methods are also independent roots.
        var queue = new Queue<MethodDefinition>();
        var depth = new Dictionary<MethodDefinition, int>();
        foreach (var m in bodies.Where(m => Root(m) || patchNames.Contains(m.Name)))
        {
            queue.Enqueue(m);
            depth[m] = 0;
        }
        while (queue.Count != 0)
        {
            var m = queue.Dequeue();
            List<Instruction> edges;
            loops.TryGetValue(m, out edges);
            // Inspect the entire body, including instructions preceding early returns.
            foreach (var i in m.Body.Instructions)
            {
                var call = i.Operand as MethodReference;
                var target = Local(call, methods);
                if (target != null && !depth.ContainsKey(target)
                    && (i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt
                        || i.OpCode.Code == Code.Ldftn || i.OpCode.Code == Code.Ldvirtftn))
                {
                    depth[target] = depth[m] + 1;
                    queue.Enqueue(target);
                }
                string cost = Cost(i, call);
                if (depth[m] > 2 && cost != "GetComponent(string)") continue;
                if (cost != null)
                    ctx.Result.Add("boxing", "LEAD", m, i, "Potential hot-path cost: " + cost
                        + "; separate cold paths, static IL is not a GC measurement");
                if (edges == null) continue;
                var inner = i.Operand as Instruction;
                if (inner != null && edges.Contains(i) && edges.Any(e => i.Offset < e.Offset
                    && ((Instruction)e.Operand).Offset < inner.Offset))
                    ctx.Result.Add("boxing", "LEAD", m, i, "Possible O(N^2): nested loop back edges");
                if (call != null && (Linear(call) || target != null && loops.ContainsKey(target))
                    && edges.Any(e => ((Instruction)e.Operand).Offset <= i.Offset && i.Offset < e.Offset))
                    ctx.Result.Add("boxing", "LEAD", m, i, "Possible O(N^2): loop calls " + call.FullName
                        + "; verify input sizes and bounds");
            }
        }
    }
}
