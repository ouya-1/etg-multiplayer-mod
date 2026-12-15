using System;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class HotPathBoxingRule
{
    internal static void Run(AuditContext ctx)
    {
        foreach (var m in ctx.ModMethods)
        {
            if (!m.HasBody || !(m.Name == "Update" || m.Name == "LateUpdate" || m.Name == "ApplyEnemyBodyFrame"
                || m.Name.StartsWith("Tick", StringComparison.Ordinal))) continue;
            foreach (var i in m.Body.Instructions)
            {
                var call = i.Operand as MethodReference;
                var type = i.Operand as TypeReference;
                if (i.OpCode.Code == Code.Box || i.OpCode.Code == Code.Newarr && type != null && type.FullName == "System.Object"
                    || call != null && call.DeclaringType.Namespace == "System.Reflection"
                        && (call.Name == "Invoke" || call.Name == "GetValue"))
                    ctx.Result.Add("boxing", "LEAD", m, i, "Potential hot-path cost (" + i.OpCode + "); static IL is not a GC measurement");
            }
        }
    }
}
