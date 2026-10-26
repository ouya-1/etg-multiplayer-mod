// Route-plan recorder for named boss fixtures. Validation is performed by the runner before launch;
// this file only parses the frozen plan, records actual milestones and serializes routeSteps[].
// No level load, no teleport, no spawn, no gameplay mutation.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

public sealed class BossRouteStepExpect
{
    public int floor;
    public string tileset = "";
    public string roomName = "";
    public string bossGuid = "";
}

public sealed class BossRouteStepDef
{
    public int index;
    public string kind = "";
    public BossRouteStepExpect expect = new BossRouteStepExpect();
    public bool allowRoomClears;
}

public sealed class BossRouteStepRow
{
    public string role = "";
    public int index;
    public string kind = "";
    public int floor;
    public string tileset = "";
    public string roomName = "";
    public string bossGuid = "";
    public string dungeonSha = "";
    public int roomsCleared;
    public float at;
    public bool gather;
}

public sealed class BossRoutePlan
{
    public int schema;
    public string id = "";
    public string kind = "";
    public int bossDoorStep;
    public bool gatherRequired;
    public int budgetSeconds;
    public bool saveAdvance;
    public string targetTileset = "";
    public string scene = "";
    public bool multiActor;
    public List<string> bossGuids = new List<string>();
    public List<BossRouteStepDef> steps = new List<BossRouteStepDef>();
    public string source = "legacy";
    public string sha256 = "";

    public static BossRoutePlan Current;
    private static readonly List<BossRouteStepRow> Recorded = new List<BossRouteStepRow>();

    public static BossRoutePlan Load(string path, string expectedSha, int targetFloor, string primaryGuid)
    {
        BossRoutePlan plan;
        if (string.IsNullOrEmpty(path))
        {
            plan = new BossRoutePlan();
            plan.schema = 1;
            plan.id = "legacy";
            plan.kind = "elevator-direct";
            plan.bossDoorStep = 1;
            plan.gatherRequired = true;
            plan.budgetSeconds = 900;
            plan.saveAdvance = false;
            plan.bossGuids.Add(primaryGuid ?? "");
            BossRouteStepDef elevator = new BossRouteStepDef();
            elevator.index = 0;
            elevator.kind = "elevator";
            elevator.expect.floor = targetFloor;
            plan.steps.Add(elevator);
            BossRouteStepDef door = new BossRouteStepDef();
            door.index = 1;
            door.kind = "boss-door";
            door.expect.floor = targetFloor;
            door.expect.bossGuid = primaryGuid ?? "";
            plan.steps.Add(door);
        }
        else
        {
            plan = Parse(path);
            if (!string.IsNullOrEmpty(expectedSha)
                && !string.Equals(plan.sha256, expectedSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("route-plan sha256 mismatch");
        }
        Current = plan;
        Recorded.Clear();
        return plan;
    }

    private static BossRoutePlan Parse(string path)
    {
        string text = File.ReadAllText(path);
        object rootObject = TinyJson.Parse(text);
        Dictionary<string, object> root = rootObject as Dictionary<string, object>;
        if (root == null) throw new InvalidDataException("route-plan root is not an object");
        BossRoutePlan plan = new BossRoutePlan();
        plan.source = path;
        plan.sha256 = Sha256(text);
        plan.schema = GetInt(root, "schema", 0);
        plan.id = GetString(root, "id");
        plan.kind = GetString(root, "kind");
        plan.bossDoorStep = GetInt(root, "bossDoorStep", -1);
        plan.gatherRequired = GetBool(root, "gatherRequired", false);
        plan.budgetSeconds = GetInt(root, "budgetSeconds", 0);
        plan.saveAdvance = GetBool(root, "saveAdvance", false);
        plan.targetTileset = GetString(root, "targetTileset");
        plan.scene = GetString(root, "scene");
        plan.multiActor = GetBool(root, "multiActor", false);
        List<object> guids = GetList(root, "bossGuids");
        for (int i = 0; i < guids.Count; i++) plan.bossGuids.Add(Convert.ToString(guids[i], CultureInfo.InvariantCulture));
        List<object> steps = GetList(root, "steps");
        for (int i = 0; i < steps.Count; i++)
        {
            Dictionary<string, object> raw = steps[i] as Dictionary<string, object>;
            if (raw == null) throw new InvalidDataException("route-plan step is not an object");
            BossRouteStepDef step = new BossRouteStepDef();
            step.index = GetInt(raw, "index", -1);
            step.kind = GetString(raw, "kind");
            step.allowRoomClears = GetBool(raw, "allowRoomClears", false);
            Dictionary<string, object> expect = GetObject(raw, "expect");
            step.expect.floor = GetInt(expect, "floor", 0);
            step.expect.tileset = GetString(expect, "tileset");
            step.expect.roomName = GetString(expect, "roomName");
            step.expect.bossGuid = GetString(expect, "bossGuid");
            plan.steps.Add(step);
        }
        return plan;
    }

    public static BossRoutePlan Require()
    {
        if (Current == null) throw new InvalidOperationException("route plan is not loaded");
        return Current;
    }

    public static void Mark(string role, int index, string kind, int floor, string tileset,
        string roomName, string bossGuid, string dungeonSha, int roomsCleared, bool gather)
    {
        for (int i = 0; i < Recorded.Count; i++)
        {
            if (Recorded[i].role == role && Recorded[i].index == index) return;
        }
        BossRouteStepRow row = new BossRouteStepRow();
        row.role = role ?? "";
        row.index = index;
        row.kind = kind ?? "";
        row.floor = floor;
        row.tileset = tileset ?? "";
        row.roomName = roomName ?? "";
        row.bossGuid = bossGuid ?? "";
        row.dungeonSha = dungeonSha ?? "";
        row.roomsCleared = roomsCleared;
        row.at = Time.realtimeSinceStartup;
        row.gather = gather;
        Recorded.Add(row);
    }

    // Marks the first expected step of this kind that has no row for the role. Used by the shared
    // fixture for the actual elevator arrival and the actual boss-door gather. Other kinds are
    // marked by the ticket's own driver after its native transport has really happened.
    public static BossRouteStepRow MarkFirst(string role, string kind, int floor, string tileset,
        string roomName, string bossGuid, string dungeonSha, int roomsCleared, bool gather)
    {
        BossRoutePlan plan = Require();
        for (int i = 0; i < plan.steps.Count; i++)
        {
            BossRouteStepDef step = plan.steps[i];
            if (!string.Equals(step.kind, kind, StringComparison.Ordinal)) continue;
            if (HasRow(role, step.index)) continue;
            Mark(role, step.index, kind, floor, tileset, roomName, bossGuid, dungeonSha, roomsCleared, gather);
            return Row(role, step.index);
        }
        return null;
    }

    public static BossRouteStepRow MarkBossDoor(string role, int floor, string tileset,
        string roomName, string bossGuid, string dungeonSha, int roomsCleared, bool gather)
    {
        BossRoutePlan plan = Require();
        Mark(role, plan.bossDoorStep, "boss-door", floor, tileset, roomName, bossGuid, dungeonSha, roomsCleared, gather);
        return Row(role, plan.bossDoorStep);
    }

    private static bool HasRow(string role, int index)
    {
        for (int i = 0; i < Recorded.Count; i++)
            if (Recorded[i].role == role && Recorded[i].index == index) return true;
        return false;
    }

    private static BossRouteStepRow Row(string role, int index)
    {
        for (int i = 0; i < Recorded.Count; i++)
            if (Recorded[i].role == role && Recorded[i].index == index) return Recorded[i];
        return null;
    }

    public static List<Dictionary<string, object>> ReceiptRows(string role)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < Recorded.Count; i++)
        {
            BossRouteStepRow row = Recorded[i];
            if (!string.Equals(row.role, role, StringComparison.Ordinal)) continue;
            Dictionary<string, object> item = new Dictionary<string, object>();
            item["role"] = row.role;
            item["index"] = row.index;
            item["kind"] = row.kind;
            // floor and tileset are independent readings: `floor` is what MismatchCode compares
            // against step.expect.floor, `tileset` is what it compares against step.expect.tileset.
            // Emitting them with if/else made every floor expectation unhittable as soon as the
            // step carried a tileset: the receipt had no `floor` key at all, the reader defaulted it
            // to 0, and MismatchCode reported INVALID(route-step:0:floor-mismatch) for a window that
            // had actually reached floor 5 (issue 92, t2: tileset=FORGEGEON floor=5 was recorded but
            // only tileset was serialized).
            item["floor"] = row.floor;
            if (!string.IsNullOrEmpty(row.tileset)) item["tileset"] = row.tileset;
            item["roomName"] = row.roomName;
            if (!string.IsNullOrEmpty(row.bossGuid)) item["bossGuid"] = row.bossGuid;
            item["dungeonSha"] = row.dungeonSha;
            item["roomsCleared"] = row.roomsCleared;
            item["at"] = row.at;
            item["gather"] = row.gather;
            rows.Add(item);
        }
        return rows;
    }

    public static string MissingCode(string role)
    {
        BossRoutePlan plan = Require();
        for (int i = 0; i < plan.steps.Count; i++)
        {
            if (!HasRow(role, plan.steps[i].index))
                return "INVALID(route-step:" + plan.steps[i].index.ToString(CultureInfo.InvariantCulture)
                    + ":missing-" + role + ")";
        }
        return "";
    }

    public static string MismatchCode(string role)
    {
        BossRoutePlan plan = Require();
        for (int i = 0; i < plan.steps.Count; i++)
        {
            BossRouteStepDef step = plan.steps[i];
            BossRouteStepRow row = Row(role, step.index);
            if (row == null) continue;
            if (step.expect.floor > 0 && row.floor != step.expect.floor)
                return "INVALID(route-step:" + step.index.ToString(CultureInfo.InvariantCulture) + ":floor-mismatch)";
            if (!string.IsNullOrEmpty(step.expect.tileset)
                && !string.Equals(row.tileset, step.expect.tileset, StringComparison.Ordinal))
                return "INVALID(route-step:" + step.index.ToString(CultureInfo.InvariantCulture) + ":tileset-mismatch)";
            if (!string.IsNullOrEmpty(step.expect.roomName)
                && !string.Equals(row.roomName, step.expect.roomName, StringComparison.Ordinal))
                return "INVALID(route-step:" + step.index.ToString(CultureInfo.InvariantCulture) + ":room-mismatch)";
        }
        return "";
    }

    public static Dictionary<string, object> ReadCompliance(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try { return TinyJson.Parse(File.ReadAllText(path)) as Dictionary<string, object>; }
        catch (Exception) { return null; }
    }

    public static Dictionary<string, object> Summary()
    {
        BossRoutePlan plan = Require();
        Dictionary<string, object> item = new Dictionary<string, object>();
        item["schema"] = plan.schema;
        item["id"] = plan.id;
        item["kind"] = plan.kind;
        item["bossDoorStep"] = plan.bossDoorStep;
        item["gatherRequired"] = plan.gatherRequired;
        item["budgetSeconds"] = plan.budgetSeconds;
        item["saveAdvance"] = plan.saveAdvance;
        item["targetTileset"] = plan.targetTileset;
        item["multiActor"] = plan.multiActor;
        item["bossGuids"] = new List<string>(plan.bossGuids);
        item["source"] = plan.source;
        item["sha256"] = plan.sha256;
        return item;
    }

    public static string GatherMissingCode(string role)
    {
        BossRouteStepRow row = Row(role, Require().bossDoorStep);
        if (row == null) return "INVALID(route-bossdoor-missing)";
        if (!row.gather) return "INVALID(route-gather-missing:" + role + ")";
        return "";
    }

    private static string Sha256(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder hex = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return hex.ToString();
        }
    }

    private static Dictionary<string, object> GetObject(Dictionary<string, object> source, string key)
    {
        object value;
        if (source != null && source.TryGetValue(key, out value)) return value as Dictionary<string, object>;
        return new Dictionary<string, object>();
    }

    private static List<object> GetList(Dictionary<string, object> source, string key)
    {
        object value;
        if (source != null && source.TryGetValue(key, out value))
        {
            List<object> list = value as List<object>;
            if (list != null) return list;
        }
        return new List<object>();
    }

    private static string GetString(Dictionary<string, object> source, string key)
    {
        object value;
        if (source != null && source.TryGetValue(key, out value) && value != null)
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        return "";
    }

    private static int GetInt(Dictionary<string, object> source, string key, int fallback)
    {
        object value;
        if (source != null && source.TryGetValue(key, out value) && value != null)
        {
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch (Exception) { return fallback; }
        }
        return fallback;
    }

    private static bool GetBool(Dictionary<string, object> source, string key, bool fallback)
    {
        object value;
        if (source != null && source.TryGetValue(key, out value) && value != null)
        {
            if (value is bool) return (bool)value;
            bool parsed;
            if (bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed)) return parsed;
        }
        return fallback;
    }
}

internal static class TinyJson
{
    public static object Parse(string text)
    {
        int at = 0;
        object value = ReadValue(text, ref at);
        Skip(text, ref at);
        if (at != text.Length) throw new InvalidDataException("trailing json");
        return value;
    }

    private static object ReadValue(string text, ref int at)
    {
        Skip(text, ref at);
        if (at >= text.Length) throw new InvalidDataException("json eof");
        char ch = text[at];
        if (ch == '{') return ReadObject(text, ref at);
        if (ch == '[') return ReadArray(text, ref at);
        if (ch == '"') return ReadString(text, ref at);
        if (ch == 't') { Expect(text, ref at, "true"); return true; }
        if (ch == 'f') { Expect(text, ref at, "false"); return false; }
        if (ch == 'n') { Expect(text, ref at, "null"); return null; }
        return ReadNumber(text, ref at);
    }

    private static Dictionary<string, object> ReadObject(string text, ref int at)
    {
        Dictionary<string, object> result = new Dictionary<string, object>(StringComparer.Ordinal);
        at++;
        Skip(text, ref at);
        if (at < text.Length && text[at] == '}') { at++; return result; }
        while (true)
        {
            Skip(text, ref at);
            string key = ReadString(text, ref at);
            Skip(text, ref at);
            if (at >= text.Length || text[at] != ':') throw new InvalidDataException("json colon");
            at++;
            result[key] = ReadValue(text, ref at);
            Skip(text, ref at);
            if (at >= text.Length) throw new InvalidDataException("json object eof");
            if (text[at] == ',') { at++; continue; }
            if (text[at] == '}') { at++; return result; }
            throw new InvalidDataException("json object separator");
        }
    }

    private static List<object> ReadArray(string text, ref int at)
    {
        List<object> result = new List<object>();
        at++;
        Skip(text, ref at);
        if (at < text.Length && text[at] == ']') { at++; return result; }
        while (true)
        {
            result.Add(ReadValue(text, ref at));
            Skip(text, ref at);
            if (at >= text.Length) throw new InvalidDataException("json array eof");
            if (text[at] == ',') { at++; continue; }
            if (text[at] == ']') { at++; return result; }
            throw new InvalidDataException("json array separator");
        }
    }

    private static string ReadString(string text, ref int at)
    {
        if (text[at] != '"') throw new InvalidDataException("json string");
        at++;
        StringBuilder result = new StringBuilder();
        while (at < text.Length)
        {
            char ch = text[at++];
            if (ch == '"') return result.ToString();
            if (ch != '\\') { result.Append(ch); continue; }
            if (at >= text.Length) break;
            char esc = text[at++];
            switch (esc)
            {
                case '"': result.Append('"'); break;
                case '\\': result.Append('\\'); break;
                case '/': result.Append('/'); break;
                case 'b': result.Append('\b'); break;
                case 'f': result.Append('\f'); break;
                case 'n': result.Append('\n'); break;
                case 'r': result.Append('\r'); break;
                case 't': result.Append('\t'); break;
                case 'u':
                    if (at + 4 > text.Length) throw new InvalidDataException("json unicode");
                    result.Append((char)Convert.ToInt32(text.Substring(at, 4), 16));
                    at += 4;
                    break;
                default: throw new InvalidDataException("json escape");
            }
        }
        throw new InvalidDataException("json string eof");
    }

    private static double ReadNumber(string text, ref int at)
    {
        int start = at;
        while (at < text.Length && "-+0123456789.eE".IndexOf(text[at]) >= 0) at++;
        if (at == start) throw new InvalidDataException("json number");
        return double.Parse(text.Substring(start, at - start), CultureInfo.InvariantCulture);
    }

    private static void Expect(string text, ref int at, string literal)
    {
        if (at + literal.Length > text.Length || string.CompareOrdinal(text, at, literal, 0, literal.Length) != 0)
            throw new InvalidDataException("json literal");
        at += literal.Length;
    }

    private static void Skip(string text, ref int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
    }
}
