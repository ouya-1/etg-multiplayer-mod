using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal sealed class Audit
{
    private sealed class Finding { public string Rule, Status, Method, Message; public int? Offset; }
    private readonly List<Finding> findings = new List<Finding>();
    internal void Add(string rule, string status, MethodDefinition method, Instruction at, string message)
    {
        findings.Add(new Finding { Rule = rule, Status = status, Method = method == null ? null : method.FullName, Offset = at == null ? (int?)null : at.Offset, Message = message });
    }
    internal int ExitCode { get { return Count("FAIL") != 0 ? 1 : Count("UNKNOWN") != 0 ? 2 : 0; } }
    private int Count(string status) { return findings.Count(f => f.Status == status); }
    private static string Q(string value)
    {
        if (value == null) return "null";
        var b = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c == '\\' || c == '"') b.Append('\\').Append(c);
            else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        }
        return b.Append('"').ToString();
    }
    internal string Json(string mod, string native, long elapsed)
    {
        var b = new StringBuilder();
        b.Append("{\"schema\":1,\"mod\":").Append(Q(mod)).Append(",\"native\":").Append(Q(native))
            .Append(",\"elapsedMs\":").Append(elapsed).Append(",\"exitCode\":").Append(ExitCode)
            .Append(",\"counts\":{\"VERIFIED\":").Append(Count("VERIFIED")).Append(",\"LEAD\":").Append(Count("LEAD"))
            .Append(",\"FAIL\":").Append(Count("FAIL")).Append(",\"UNKNOWN\":").Append(Count("UNKNOWN")).Append("},\"findings\":[");
        bool first = true;
        foreach (var f in findings)
        {
            if (!first) b.Append(',');
            first = false;
            b.Append("{\"rule\":").Append(Q(f.Rule)).Append(",\"status\":").Append(Q(f.Status))
                .Append(",\"method\":").Append(Q(f.Method)).Append(",\"offset\":").Append(f.Offset.HasValue ? f.Offset.Value.ToString() : "null")
                .Append(",\"message\":").Append(Q(f.Message)).Append('}');
        }
        return b.Append("]}").ToString();
    }
}

internal sealed class AuditContext
{
    internal readonly Audit Result;
    internal readonly Dictionary<string, TypeDefinition> Game = new Dictionary<string, TypeDefinition>();
    internal readonly Dictionary<string, TypeDefinition> Mod = new Dictionary<string, TypeDefinition>();
    internal readonly List<MethodDefinition> ModMethods = new List<MethodDefinition>();
    internal AuditContext(Audit result, ModuleDefinition game, ModuleDefinition mod)
    {
        Result = result;
        foreach (var t in game.Types) Index(t, Game);
        foreach (var t in mod.Types) Index(t, Mod);
        foreach (var t in Mod.Values) ModMethods.AddRange(t.Methods);
    }
    private static void Index(TypeDefinition type, Dictionary<string, TypeDefinition> index)
    {
        index[type.FullName] = type;
        foreach (var child in type.NestedTypes) Index(child, index);
    }
    internal TypeDefinition Find(string name)
    {
        TypeDefinition t;
        return Mod.TryGetValue(name, out t) || Game.TryGetValue(name, out t) ? t : null;
    }
    internal MethodDefinition Native(string type, string method)
    {
        TypeDefinition t;
        return Game.TryGetValue(type, out t) ? Unique(t.Methods.Where(m => m.Name == method)) : null;
    }
    internal MethodDefinition Product(string type, string method)
    {
        TypeDefinition t;
        return Mod.TryGetValue(type, out t) ? Unique(t.Methods.Where(m => m.Name == method)) : null;
    }
    internal static MethodDefinition Unique(IEnumerable<MethodDefinition> methods)
    {
        var found = methods.Take(2).ToArray();
        return found.Length == 1 ? found[0] : null;
    }
    internal static Instruction Call(MethodDefinition body, string methodName)
    {
        if (body == null || !body.HasBody) return null;
        return body.Body.Instructions.FirstOrDefault(i =>
            (i.OpCode.Code == Code.Call || i.OpCode.Code == Code.Callvirt) &&
            i.Operand is MethodReference && ((MethodReference)i.Operand).Name == methodName);
    }
}
