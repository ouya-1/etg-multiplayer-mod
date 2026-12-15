using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal sealed class Audit
{
    private const int RuleVersion = 2;
    private sealed class Finding { public string Id, Rule, Status, Method, Message; public int? Offset; }
    private readonly List<Finding> findings = new List<Finding>();
    internal string ModSha256, Rules;
    private string diff;
    private bool regression, fatal;

    private static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }
    internal void HashMod(Stream dll)
    {
        using (var sha = SHA256.Create()) ModSha256 = Hex(sha.ComputeHash(dll));
        dll.Position = 0;
    }
    private static string FindingId(string rule, string status, string name, string message)
    {
        var identity = Encoding.UTF8.GetBytes(rule + "|" + status + "|" + name + "|" + message);
        using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(identity)).Substring(0, 16);
    }
    internal void Add(string rule, string status, MethodDefinition method, Instruction at, string message)
    {
        string name = method == null ? null : method.FullName;
        string id = FindingId(rule, status, name, message);
        findings.Add(new Finding { Id = id, Rule = rule, Status = status, Method = name,
            Offset = at == null ? (int?)null : at.Offset, Message = message });
    }
    internal void Fatal(string rule, string message)
    {
        fatal = true;
        Add(rule, "ERROR", null, null, message);
    }
    internal int ExitCode
    {
        get
        {
            if (fatal) return 3;
            if (diff != null) return regression ? 1 : 0;
            return Count("ERROR") != 0 ? 3 : Count("FAIL") != 0 ? 1 : Count("UNKNOWN") != 0 ? 2 : 0;
        }
    }
    private int Count(string status) { return findings.Count(f => f.Status == status); }

    // Consume one occurrence of a matching ID, not all findings at the same IL site.
    internal void Compare(string path)
    {
        var root = JsonReader.Read(File.ReadAllText(path, new UTF8Encoding(false, true)));
        if (!object.Equals(root["schema"], 1) || !object.Equals(root["ruleVersion"], RuleVersion)
            || !object.Equals(root["rules"], Rules) || !Regex.IsMatch((string)root["modSha256"], @"\A[0-9a-f]{64}\z")
            || !(root["exitCode"] is int) || (int)root["exitCode"] < 0 || (int)root["exitCode"] > 2)
            throw new InvalidDataException("Incompatible baseline: check schema, rules, ruleVersion and scan status");
        var before = new List<Finding>();
        foreach (Dictionary<string, object> row in (List<object>)root["findings"])
        {
            var f = new Finding { Id = (string)row["findingId"], Status = (string)row["status"],
                Method = (string)row["method"], Rule = (string)row["rule"], Message = (string)row["message"] };
            if (f.Rule == null || f.Message == null
                || !new[] { "VERIFIED", "LEAD", "UNKNOWN", "FAIL" }.Contains(f.Status)
                || f.Id != FindingId(f.Rule, f.Status, f.Method, f.Message))
                throw new InvalidDataException("Invalid baseline finding");
            before.Add(f);
        }
        var counts = (Dictionary<string, object>)root["counts"];
        foreach (var status in new[] { "VERIFIED", "LEAD", "UNKNOWN", "FAIL", "ERROR" })
            if (!object.Equals(counts[status], before.Count(f => f.Status == status)))
                throw new InvalidDataException("Inconsistent baseline counts: " + status);
        var oldCounts = before.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.Count());
        var added = new List<Finding>();
        foreach (var f in findings)
        {
            int n;
            if (oldCounts.TryGetValue(f.Id, out n) && n > 0) oldCounts[f.Id]--;
            else added.Add(f);
        }
        var removed = before.Where(f => oldCounts[f.Id]-- > 0).ToList();
        int lost = removed.Count(f => f.Status == "VERIFIED");
        int fail = added.Count(f => f.Status == "FAIL"), error = added.Count(f => f.Status == "ERROR");
        regression = lost + fail + error != 0;
        var samples = removed.Where(f => f.Status == "VERIFIED").Select(f => Sample("regressedVerified", f))
            .Concat(added.OrderByDescending(f => f.Status == "ERROR" || f.Status == "FAIL").Select(f => Sample("added", f)))
            .Concat(removed.Where(f => f.Status != "VERIFIED").Select(f => Sample("removed", f)));
        diff = "{\"newFail\":" + fail + ",\"newError\":" + error + ",\"newUnknown\":" + added.Count(f => f.Status == "UNKNOWN")
            + ",\"newLead\":" + added.Count(f => f.Status == "LEAD") + ",\"regressedVerified\":" + lost
            + ",\"added\":" + added.Count + ",\"removed\":" + removed.Count
            + ",\"samples\":[" + string.Join(",", samples.Take(50)) + "]}";
    }
    private static string Sample(string change, Finding f)
    {
        return "{\"change\":" + Q(change) + ",\"findingId\":" + Q(f.Id) + ",\"rule\":" + Q(f.Rule)
            + ",\"status\":" + Q(f.Status) + ",\"method\":" + Q(f.Method) + ",\"message\":" + Q(f.Message) + "}";
    }
    private static string Q(string value)
    {
        if (value == null) return "null";
        var b = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c == '\\' || c == '"') b.Append('\\').Append(c);
            else if (c < ' ' || char.IsSurrogate(c)) b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        }
        return b.Append('"').ToString();
    }
    internal string Json(string mod, string native, long elapsed)
    {
        var b = new StringBuilder();
        b.Append("{\"schema\":1,\"mod\":").Append(Q(mod)).Append(",\"native\":").Append(Q(native))
            .Append(",\"modSha256\":").Append(Q(ModSha256)).Append(",\"ruleVersion\":").Append(RuleVersion)
            .Append(",\"rules\":").Append(Q(Rules)).Append(",\"elapsedMs\":").Append(elapsed).Append(",\"exitCode\":").Append(ExitCode)
            .Append(",\"counts\":{\"VERIFIED\":").Append(Count("VERIFIED")).Append(",\"LEAD\":").Append(Count("LEAD"))
            .Append(",\"FAIL\":").Append(Count("FAIL")).Append(",\"ERROR\":").Append(Count("ERROR"))
            .Append(",\"UNKNOWN\":").Append(Count("UNKNOWN")).Append('}');
        if (diff != null) b.Append(",\"diff\":").Append(diff);
        b.Append(",\"findings\":[");
        bool first = true;
        foreach (var f in findings)
        {
            if (!first) b.Append(',');
            first = false;
            b.Append("{\"findingId\":").Append(Q(f.Id)).Append(",\"rule\":").Append(Q(f.Rule)).Append(",\"status\":").Append(Q(f.Status))
                .Append(",\"method\":").Append(Q(f.Method)).Append(",\"offset\":").Append(f.Offset.HasValue ? f.Offset.Value.ToString() : "null")
                .Append(",\"message\":").Append(Q(f.Message)).Append('}');
        }
        return b.Append("]}").ToString();
    }
}

// Read the whole JSON document, including nested samples, but compare only root.findings.
internal sealed class JsonReader
{
    private readonly string text;
    private int pos;
    private JsonReader(string json) { text = json; }
    internal static Dictionary<string, object> Read(string json)
    {
        var reader = new JsonReader(json);
        var root = reader.Value(0) as Dictionary<string, object>;
        reader.Space();
        if (root == null || reader.pos != json.Length) throw reader.Invalid();
        return root;
    }
    private FormatException Invalid() { return new FormatException("Invalid baseline JSON at " + pos); }
    private void Space() { while (pos < text.Length && " \t\r\n".IndexOf(text[pos]) >= 0) pos++; }
    private bool Take(char token)
    {
        Space();
        if (pos == text.Length || text[pos] != token) return false;
        pos++;
        return true;
    }
    private string Quoted()
    {
        if (!Take('"')) throw Invalid();
        var b = new StringBuilder();
        while (pos < text.Length)
        {
            char c = text[pos++];
            if (c == '"') return b.ToString();
            if (c < ' ') throw Invalid();
            if (c != '\\') { b.Append(c); continue; }
            if (pos >= text.Length) throw Invalid();
            c = text[pos++];
            if (c == 'u')
            {
                int code = 0;
                for (int i = 0; i < 4; i++)
                {
                    int digit = pos == text.Length ? -1 : "0123456789abcdefABCDEF".IndexOf(text[pos++]);
                    if (digit < 0) throw Invalid();
                    code = code * 16 + (digit > 15 ? digit - 6 : digit);
                }
                b.Append((char)code);
            }
            else
            {
                int index = "\"\\/bfnrt".IndexOf(c);
                if (index < 0) throw Invalid();
                b.Append("\"\\/\b\f\n\r\t"[index]);
            }
        }
        throw Invalid();
    }
    private static readonly Regex Scalar = new Regex(@"\G(?:true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)");
    private object Value(int depth)
    {
        if (depth > 64) throw Invalid();
        if (Take('{'))
        {
            var map = new Dictionary<string, object>();
            if (Take('}')) return map;
            do
            {
                string key = Quoted();
                if (!Take(':') || map.ContainsKey(key)) throw Invalid();
                map.Add(key, Value(depth + 1));
            } while (Take(','));
            if (!Take('}')) throw Invalid();
            return map;
        }
        if (Take('['))
        {
            var list = new List<object>();
            if (Take(']')) return list;
            do { list.Add(Value(depth + 1)); } while (Take(','));
            if (!Take(']')) throw Invalid();
            return list;
        }
        if (pos < text.Length && text[pos] == '"') return Quoted();
        var m = Scalar.Match(text, pos);
        if (!m.Success) throw Invalid();
        pos += m.Length;
        if (m.Value == "null") return null;
        if (m.Value == "true" || m.Value == "false") return m.Value == "true";
        int number;
        if (int.TryParse(m.Value, out number)) return number;
        return double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture);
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
