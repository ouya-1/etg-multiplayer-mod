// #298 Boss 房回卷/Intro/装饰恢复 实机夹具（tests-only，独立 BepInEx 插件）。
// Owner: lane 298-a3 (hephaestus-298-a3；a1/a2 遗留按当时 main 重放). 运行器：tests/run_boss_restore_fixture.ps1；分析器：tests/analyze_boss_restore.py。
// #298-a3：产品窗改为双进程会话（A=host autohost/listen，B=companion connect）；B 只入局让 mod 的 Foyer 门开局，
// 不写产品收据，客机观测仍如实记 UNCOVERED(B_SIDE_NOT_OBSERVED)。
// 共享收据 DTO 归 #297（tests/RoomSnapshotReceipt.cs，namespace EtgMultiplayer.Tests）；本文件只 using 其类型，
// 不复制、不改写 DTO。夹具自写，仅使用 vanilla API 与本仓库既有夹具形状；不复制 ETG-Gameplay-Dashboard
// （GPL-3.0-only）的代码/二进制/资源，也不加载其运行时。
//
// 边界：
//   * 不修改产品状态机：不抬血、不改伤害/碰撞/权限、不改 m_hasGivenReward、不写产品配置。
//   * Intro 的 on/mid 跳过是夹具注入 vanilla 私有字段（instrumented），不是产品开关。
//   * 所有观测落在 v1 收据（SnapshotReceiptV1/SuiteReceiptV1），productAcceptance 恒 false。
//   * 夹具自身失败记 INVALID(分类) 一次落盘，不静默重跑。
//
// 一窗多 case：catalog 里 intro-off/intro-on/intro-mid 各自 repeat>=3；每 cycle 同时产出
// baseline/after-rewind/intro 三份快照 + 装饰逐项 diff + Path V 前置仪器行。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using Dungeonator;
using EtgMultiplayer.Tests;
using HarmonyLib;
using UnityEngine;

// ===== catalog-json-begin =====
// DTO classes + managed JSON reader. Only System/Collections/Text are used here (no Unity types),
// so the exact same source region can be compiled and exercised offline by -CatalogCheck.
// Reason: Unity 2017.4 JsonUtility silently left List<BossRestoreCaseV1> empty in the native sanity
// run (fixture died with "Boss restore catalog invalid."); parsing no longer depends on it.
[Serializable]
public sealed class BossRestoreBossV1
{
    public string subcategory;
    public string expectedName;
    public string expectedGuid;
}

[Serializable]
public sealed class BossRestoreDecorV1
{
    public bool damageDecorations = true;
    public float positionToleranceWorld = 1f;
    public int minRows = 3;
}

[Serializable]
public sealed class BossRestoreResetV1
{
    public string path = "V";
    public bool requireRewardNotGiven = true;
}

[Serializable]
public sealed class BossRestoreCaseV1
{
    public string id;
    public string skipPath;
    public int midPhase = 2;
    public int repeats = 3;
}

[Serializable]
public sealed class BossRestoreCaseCatalogV1
{
    public int schema = 1;
    public int issue = 298;
    public string lane = "298-a1";
    public string floorScene = "tt_castle";
    public int seed = 17317;
    public string cameraView = "room";
    public int minRepeats = 3;
    public string action = "rewind";
    public BossRestoreBossV1 boss = new BossRestoreBossV1();
    public BossRestoreDecorV1 decorations = new BossRestoreDecorV1();
    public BossRestoreResetV1 reset = new BossRestoreResetV1();
    public List<BossRestoreCaseV1> cases = new List<BossRestoreCaseV1>();
}

[Serializable]
internal sealed class BossRestoreRequestV1
{
    public int schema = 1;
    public string suiteRunId;
    public string caseFilter = "all";
    public int repeats = 3;
    public string cameraView = "room";
    public int seed = 17317;
    public string floorScene = "tt_castle";
    public float timeoutSeconds = 1200f;
    public string candidateSha256;
    public string deployedSha256;
    public string candidatePath;
    public string deployedPath;
    public string mode = "single";
}

internal sealed class BossRestoreJsonNode
{
    public bool IsObject;
    public bool IsArray;
    public string Text;
    public Dictionary<string, BossRestoreJsonNode> Fields;
    public List<BossRestoreJsonNode> Items;

    public BossRestoreJsonNode Get(string name)
    {
        if (!IsObject || Fields == null)
        {
            return null;
        }
        BossRestoreJsonNode found;
        return Fields.TryGetValue(name, out found) ? found : null;
    }

    public int AsInt(int fallback)
    {
        if (Text == null)
        {
            return fallback;
        }
        int parsed;
        if (Int32.TryParse(Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
        {
            return parsed;
        }
        double number;
        if (Double.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
        {
            return (int)number;
        }
        return fallback;
    }

    public float AsFloat(float fallback)
    {
        if (Text == null)
        {
            return fallback;
        }
        float parsed;
        if (Single.TryParse(Text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
        {
            return parsed;
        }
        return fallback;
    }

    public bool AsBool(bool fallback)
    {
        if (Text == "true") { return true; }
        if (Text == "false") { return false; }
        return fallback;
    }

    public string AsString(string fallback)
    {
        return Text == null ? fallback : Text;
    }
}

internal static class BossRestoreJson
{
    internal static BossRestoreJsonNode Parse(string json)
    {
        if (json == null)
        {
            throw new FormatException("BossRestoreJson: input is null");
        }
        int index = 0;
        BossRestoreJsonNode node = ParseValue(json, ref index);
        SkipWhitespace(json, ref index);
        if (index != json.Length)
        {
            throw new FormatException("BossRestoreJson: trailing data at offset " + index.ToString(CultureInfo.InvariantCulture));
        }
        return node;
    }

    internal static BossRestoreCaseCatalogV1 ParseCatalog(string json)
    {
        BossRestoreJsonNode root = Parse(json);
        if (root == null || !root.IsObject)
        {
            throw new FormatException("BossRestoreJson: catalog root is not an object");
        }
        BossRestoreCaseCatalogV1 catalog = new BossRestoreCaseCatalogV1();
        catalog.schema = IntOf(root, "schema", 0);
        catalog.issue = IntOf(root, "issue", 0);
        catalog.lane = StringOf(root, "lane", catalog.lane);
        catalog.floorScene = StringOf(root, "floorScene", catalog.floorScene);
        catalog.seed = IntOf(root, "seed", catalog.seed);
        catalog.cameraView = StringOf(root, "cameraView", catalog.cameraView);
        catalog.minRepeats = IntOf(root, "minRepeats", catalog.minRepeats);
        catalog.action = StringOf(root, "action", catalog.action);
        BossRestoreJsonNode boss = root.Get("boss");
        if (boss != null && boss.IsObject)
        {
            catalog.boss.subcategory = StringOf(boss, "subcategory", catalog.boss.subcategory);
            catalog.boss.expectedName = StringOf(boss, "expectedName", null);
            catalog.boss.expectedGuid = StringOf(boss, "expectedGuid", null);
        }
        BossRestoreJsonNode decoration = root.Get("decorations");
        if (decoration != null && decoration.IsObject)
        {
            catalog.decorations.damageDecorations = BoolOf(decoration, "damageDecorations", true);
            catalog.decorations.positionToleranceWorld = FloatOf(decoration, "positionToleranceWorld", 1f);
            catalog.decorations.minRows = IntOf(decoration, "minRows", 3);
        }
        BossRestoreJsonNode reset = root.Get("reset");
        if (reset != null && reset.IsObject)
        {
            catalog.reset.path = StringOf(reset, "path", "V");
            catalog.reset.requireRewardNotGiven = BoolOf(reset, "requireRewardNotGiven", true);
        }
        catalog.cases = new List<BossRestoreCaseV1>();
        BossRestoreJsonNode cases = root.Get("cases");
        if (cases != null && cases.IsArray && cases.Items != null)
        {
            for (int index = 0; index < cases.Items.Count; index++)
            {
                BossRestoreJsonNode row = cases.Items[index];
                if (row == null || !row.IsObject)
                {
                    continue;
                }
                BossRestoreCaseV1 parsed = new BossRestoreCaseV1();
                parsed.id = StringOf(row, "id", null);
                parsed.skipPath = StringOf(row, "skipPath", null);
                parsed.midPhase = IntOf(row, "midPhase", 2);
                parsed.repeats = IntOf(row, "repeats", 3);
                catalog.cases.Add(parsed);
            }
        }
        if (catalog.schema != 1 || catalog.issue != 298 || catalog.cases.Count == 0)
        {
            throw new FormatException("BossRestoreJson: catalog identity invalid schema="
                + catalog.schema.ToString(CultureInfo.InvariantCulture) + " issue="
                + catalog.issue.ToString(CultureInfo.InvariantCulture) + " cases="
                + catalog.cases.Count.ToString(CultureInfo.InvariantCulture));
        }
        return catalog;
    }

    internal static BossRestoreRequestV1 ParseRequest(string json)
    {
        BossRestoreJsonNode root = Parse(json);
        if (root == null || !root.IsObject)
        {
            return null;
        }
        BossRestoreRequestV1 request = new BossRestoreRequestV1();
        request.suiteRunId = StringOf(root, "suiteRunId", null);
        request.caseFilter = StringOf(root, "caseFilter", "all");
        request.repeats = IntOf(root, "repeats", 3);
        request.cameraView = StringOf(root, "cameraView", "room");
        request.seed = IntOf(root, "seed", 17317);
        request.floorScene = StringOf(root, "floorScene", "tt_castle");
        request.timeoutSeconds = FloatOf(root, "timeoutSeconds", 1200f);
        request.candidateSha256 = StringOf(root, "candidateSha256", null);
        request.deployedSha256 = StringOf(root, "deployedSha256", null);
        request.mode = StringOf(root, "mode", "single");
        return request;
    }

    internal static string Quote(string value)
    {
        if (value == null)
        {
            return "null";
        }
        StringBuilder builder = new StringBuilder(value.Length + 2);
        builder.Append('"');
        for (int index = 0; index < value.Length; index++)
        {
            char current = value[index];
            if (current == '"') { builder.Append("\\\""); }
            else if (current == '\\') { builder.Append("\\\\"); }
            else if (current == '\n') { builder.Append("\\n"); }
            else if (current == '\r') { builder.Append("\\r"); }
            else if (current == '\t') { builder.Append("\\t"); }
            else if (current < ' ')
            {
                builder.Append("\\u");
                builder.Append(((int)current).ToString("x4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(current);
            }
        }
        builder.Append('"');
        return builder.ToString();
    }

    private static string StringOf(BossRestoreJsonNode parent, string name, string fallback)
    {
        BossRestoreJsonNode node = parent == null ? null : parent.Get(name);
        return node == null ? fallback : node.AsString(fallback);
    }

    private static int IntOf(BossRestoreJsonNode parent, string name, int fallback)
    {
        BossRestoreJsonNode node = parent == null ? null : parent.Get(name);
        return node == null ? fallback : node.AsInt(fallback);
    }

    private static float FloatOf(BossRestoreJsonNode parent, string name, float fallback)
    {
        BossRestoreJsonNode node = parent == null ? null : parent.Get(name);
        return node == null ? fallback : node.AsFloat(fallback);
    }

    private static bool BoolOf(BossRestoreJsonNode parent, string name, bool fallback)
    {
        BossRestoreJsonNode node = parent == null ? null : parent.Get(name);
        return node == null ? fallback : node.AsBool(fallback);
    }

    private static void SkipWhitespace(string json, ref int index)
    {
        while (index < json.Length)
        {
            char current = json[index];
            if (current == ' ' || current == '\t' || current == '\r' || current == '\n')
            {
                index++;
                continue;
            }
            break;
        }
    }

    private static BossRestoreJsonNode ParseValue(string json, ref int index)
    {
        SkipWhitespace(json, ref index);
        if (index >= json.Length)
        {
            throw new FormatException("BossRestoreJson: unexpected end of input");
        }
        char current = json[index];
        if (current == '{') { return ParseObject(json, ref index); }
        if (current == '[') { return ParseArray(json, ref index); }
        if (current == '"')
        {
            BossRestoreJsonNode text = new BossRestoreJsonNode();
            text.Text = ParseString(json, ref index);
            return text;
        }
        if (current == 't' || current == 'f' || current == 'n')
        {
            BossRestoreJsonNode literal = new BossRestoreJsonNode();
            if (Match(json, ref index, "true")) { literal.Text = "true"; return literal; }
            if (Match(json, ref index, "false")) { literal.Text = "false"; return literal; }
            if (Match(json, ref index, "null")) { literal.Text = null; return literal; }
            throw new FormatException("BossRestoreJson: bad literal at offset " + index.ToString(CultureInfo.InvariantCulture));
        }
        return ParseNumber(json, ref index);
    }

    private static bool Match(string json, ref int index, string literal)
    {
        if (index + literal.Length > json.Length)
        {
            return false;
        }
        if (String.CompareOrdinal(json, index, literal, 0, literal.Length) != 0)
        {
            return false;
        }
        index += literal.Length;
        return true;
    }

    private static BossRestoreJsonNode ParseObject(string json, ref int index)
    {
        BossRestoreJsonNode node = new BossRestoreJsonNode();
        node.IsObject = true;
        node.Fields = new Dictionary<string, BossRestoreJsonNode>(StringComparer.Ordinal);
        index++;
        SkipWhitespace(json, ref index);
        if (index < json.Length && json[index] == '}')
        {
            index++;
            return node;
        }
        while (true)
        {
            SkipWhitespace(json, ref index);
            if (index >= json.Length || json[index] != '"')
            {
                throw new FormatException("BossRestoreJson: object key expected at offset " + index.ToString(CultureInfo.InvariantCulture));
            }
            string key = ParseString(json, ref index);
            SkipWhitespace(json, ref index);
            if (index >= json.Length || json[index] != ':')
            {
                throw new FormatException("BossRestoreJson: ':' expected after key " + key);
            }
            index++;
            node.Fields[key] = ParseValue(json, ref index);
            SkipWhitespace(json, ref index);
            if (index >= json.Length)
            {
                throw new FormatException("BossRestoreJson: unterminated object");
            }
            if (json[index] == ',')
            {
                index++;
                continue;
            }
            if (json[index] == '}')
            {
                index++;
                return node;
            }
            throw new FormatException("BossRestoreJson: ',' or '}' expected at offset " + index.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static BossRestoreJsonNode ParseArray(string json, ref int index)
    {
        BossRestoreJsonNode node = new BossRestoreJsonNode();
        node.IsArray = true;
        node.Items = new List<BossRestoreJsonNode>();
        index++;
        SkipWhitespace(json, ref index);
        if (index < json.Length && json[index] == ']')
        {
            index++;
            return node;
        }
        while (true)
        {
            node.Items.Add(ParseValue(json, ref index));
            SkipWhitespace(json, ref index);
            if (index >= json.Length)
            {
                throw new FormatException("BossRestoreJson: unterminated array");
            }
            if (json[index] == ',')
            {
                index++;
                continue;
            }
            if (json[index] == ']')
            {
                index++;
                return node;
            }
            throw new FormatException("BossRestoreJson: ',' or ']' expected at offset " + index.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static string ParseString(string json, ref int index)
    {
        index++;
        StringBuilder builder = new StringBuilder();
        while (true)
        {
            if (index >= json.Length)
            {
                throw new FormatException("BossRestoreJson: unterminated string");
            }
            char current = json[index];
            if (current == '"')
            {
                index++;
                return builder.ToString();
            }
            if (current != '\\')
            {
                builder.Append(current);
                index++;
                continue;
            }
            index++;
            if (index >= json.Length)
            {
                throw new FormatException("BossRestoreJson: unterminated escape");
            }
            char escaped = json[index];
            index++;
            if (escaped == '"') { builder.Append('"'); }
            else if (escaped == '\\') { builder.Append('\\'); }
            else if (escaped == '/') { builder.Append('/'); }
            else if (escaped == 'b') { builder.Append('\b'); }
            else if (escaped == 'f') { builder.Append('\f'); }
            else if (escaped == 'n') { builder.Append('\n'); }
            else if (escaped == 'r') { builder.Append('\r'); }
            else if (escaped == 't') { builder.Append('\t'); }
            else if (escaped == 'u')
            {
                if (index + 4 > json.Length)
                {
                    throw new FormatException("BossRestoreJson: short unicode escape");
                }
                int code = 0;
                for (int digit = 0; digit < 4; digit++)
                {
                    int value = HexValue(json[index + digit]);
                    if (value < 0)
                    {
                        throw new FormatException("BossRestoreJson: bad unicode digit");
                    }
                    code = (code << 4) | value;
                }
                index += 4;
                builder.Append((char)code);
            }
            else
            {
                throw new FormatException("BossRestoreJson: unknown escape " + escaped);
            }
        }
    }

    private static int HexValue(char hex)
    {
        if (hex >= '0' && hex <= '9') { return hex - '0'; }
        if (hex >= 'a' && hex <= 'f') { return hex - 'a' + 10; }
        if (hex >= 'A' && hex <= 'F') { return hex - 'A' + 10; }
        return -1;
    }

    private static BossRestoreJsonNode ParseNumber(string json, ref int index)
    {
        int start = index;
        while (index < json.Length)
        {
            char current = json[index];
            if ((current >= '0' && current <= '9') || current == '-' || current == '+' || current == '.'
                || current == 'e' || current == 'E')
            {
                index++;
                continue;
            }
            break;
        }
        if (index == start)
        {
            throw new FormatException("BossRestoreJson: value expected at offset " + start.ToString(CultureInfo.InvariantCulture));
        }
        BossRestoreJsonNode node = new BossRestoreJsonNode();
        node.Text = json.Substring(start, index - start);
        return node;
    }
}
internal static class BossRestoreClock
{
    // Single place for the deadline comparison so the offline control can exercise the exact predicate.
    internal static bool Exceeded(double elapsedSeconds, double limitSeconds)
    {
        return elapsedSeconds > limitSeconds;
    }
}

internal static class BossRestoreJsonWriter
{
    internal static string Serialize(object value)
    {
        StringBuilder builder = new StringBuilder(4096);
        WriteValue(builder, value);
        return builder.ToString();
    }

    internal static bool IsHex64(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length != 64)
        {
            return false;
        }
        for (int index = 0; index < value.Length; index++)
        {
            char character = value[index];
            bool hex = (character >= '0' && character <= '9') || (character >= 'a' && character <= 'f')
                || (character >= 'A' && character <= 'F');
            if (!hex)
            {
                return false;
            }
        }
        return true;
    }

    private static void WriteValue(StringBuilder builder, object value)
    {
        if (value == null)
        {
            builder.Append("null");
            return;
        }
        string text = value as string;
        if (text != null)
        {
            builder.Append(BossRestoreJson.Quote(text));
            return;
        }
        if (value is bool)
        {
            builder.Append(((bool)value) ? "true" : "false");
            return;
        }
        if (value is int || value is long || value is short || value is byte || value is uint
            || value is ulong || value is ushort || value is sbyte)
        {
            builder.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
            return;
        }
        if (value is float)
        {
            float single = (float)value;
            if (Single.IsNaN(single) || Single.IsInfinity(single))
            {
                builder.Append("null");
            }
            else
            {
                builder.Append(single.ToString("R", CultureInfo.InvariantCulture));
            }
            return;
        }
        if (value is double)
        {
            double number = (double)value;
            if (Double.IsNaN(number) || Double.IsInfinity(number))
            {
                builder.Append("null");
            }
            else
            {
                builder.Append(number.ToString("R", CultureInfo.InvariantCulture));
            }
            return;
        }
        if (value is Enum)
        {
            builder.Append(BossRestoreJson.Quote(value.ToString()));
            return;
        }
        IList list = value as IList;
        if (list != null)
        {
            builder.Append("[");
            for (int index = 0; index < list.Count; index++)
            {
                if (index > 0) { builder.Append(","); }
                WriteValue(builder, list[index]);
            }
            builder.Append("]");
            return;
        }
        Type type = value.GetType();
        FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
        builder.Append("{");
        bool first = true;
        for (int index = 0; index < fields.Length; index++)
        {
            FieldInfo field = fields[index];
            if (field.IsStatic) { continue; }
            object fieldValue = field.GetValue(value);
            if (!first) { builder.Append(","); }
            first = false;
            builder.Append(BossRestoreJson.Quote(field.Name)).Append(":");
            WriteValue(builder, fieldValue);
        }
        builder.Append("}");
    }
}

// ===== catalog-json-end =====

[Serializable]
internal sealed class BossRestoreIntegrityV1
{
    public string kind;
    public string path;
    public string serializer;
    public int writeCount;
    public int readCount;
    public bool passed;
}

// This plugin is loaded only from a runner-owned BepInEx tree. It never deploys itself.
[BepInPlugin("com.local.etg.bossroomrestorefixture", "Boss Room Restore Fixture", "1.0.0")]
public sealed partial class BossRoomRestoreFixture : BaseUnityPlugin
{
    private const string OwnedMarker = "generation-probe-owned.txt";
    private const string IssuedLane = "298-a3";
    // #298-a3 dual-process session: host slot 0 + companion slot 1.
    private const int DualMemberMask = 3;
    private const string InputRestoredNote = "fixture-injects-no-input";

    private BossRestoreCaseCatalogV1 catalog;
    private BossRestoreRequestV1 request;
    private string rootPath;
    private string outputPath;
    private string role;
    private string catalogRaw;
    private bool sanityMode;
    private bool companionMode;
    private string sanityRunId;
    private string status = "STARTING";
    private string errorText = "";
    private bool finished;
    private bool exiting;
    private string[] launchArgv;
    private string fixtureSha256;
    private string candidateSha256;
    private string deployedSha256;
    private string suiteRunId;
    private string caseFilter = "all";
    private string cameraView = "room";
    private int repeatsRequested = 3;
    private int seed = 17317;
    private float timeoutSeconds = 1200f;
    private DateTime suiteStartedUtc;
    private DateTime launchStartUtc;
    private int windowStartFrame;
    private int windowEndFrame;
    private int observeFramesTotal;
    private int suitesObserved;
    private float nextHeartbeat;
    private PlayerController player;
    private RoomHandler bossRoom;
    private string bossRoomName = "unknown";
    private string bossRoomGuid = "unknown";
    private string bossRoomSource = "none";
    private string bossIntroDoerName = "none";
    private Harmony harmony;
    private readonly List<SuiteCaseV1> suiteCases = new List<SuiteCaseV1>();
    private readonly List<BossRestoreIntegrityV1> receiptIntegrity = new List<BossRestoreIntegrityV1>();
    private readonly List<string> globalUncovered = new List<string>();
    private readonly List<NegativeControlV1> suiteNegativeControls = new List<NegativeControlV1>();
    private bool suiteFloorFallbackUsed;
    private string suiteEntryPath = "foyer-door";

    private void Awake()
    {
        try
        {
            Initialize();
        }
        catch (Exception error)
        {
            Logger.LogError("boss-room-restore init failed: " + error);
            try
            {
                WriteDone("INVALID(schema)");
                WriteError(error.ToString());
            }
            catch (Exception)
            {
            }
            enabled = false;
        }
    }

    private void Initialize()
    {
        // #298-a3 attempt-2: skip the foyer intro sequence like every mainline real-play fixture
        // (RealPlayProbe.cs:165, FourPlayerScenario.cs:147, RealPlayRoomSnapshotFixture.cs:206).
        // Without it the foyer intro gate keeps MainMenuFoyerController.Initialized false for
        // ~96-100 s (measured in window gob3d6: A wrote fixture-ready-A.txt at 98.1 s), which
        // serialises the two-process entry for no product reason - this ticket observes the
        // boss-room intro, not the foyer intro.
        Foyer.DoIntroSequence = false;
        Application.runInBackground = true;
        rootPath = Arg("-etgm-boss-root");
        role = Arg("-etgm-tag");
        if (String.IsNullOrEmpty(rootPath) || (role != "A" && role != "B"))
        {
            enabled = false;
            return;
        }
        sanityRunId = Arg("-etgm-boss-sanity");
        sanityMode = !String.IsNullOrEmpty(sanityRunId);
        if (sanityMode && role != "A")
        {
            enabled = false;
            return;
        }
        // #298-a3 product shape: A is the session host and the only product observer; B is a
        // companion peer that only enters the shared run (the mod's foyer gate needs a second
        // lobby member) and exits after A's terminal marker. B writes no product receipt.
        companionMode = !sanityMode && role == "B";
        rootPath = Path.GetFullPath(rootPath);
        outputPath = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        if (!String.Equals(outputPath, Path.Combine(rootPath, role), StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(outputPath, OwnedMarker)))
        {
            throw new InvalidOperationException("Boss restore fixture requires its own runtime tree.");
        }
        // Identity + argv are read before any parse so the early sanity marker stays evaluable even
        // when a later step throws (Lead: a dead Awake must not look like a bepinex-root failure).
        launchArgv = Environment.GetCommandLineArgs();
        fixtureSha256 = Sha256File(typeof(BossRoomRestoreFixture).Assembly.Location);
        string requestPath = Path.Combine(outputPath, "request.json");
        if (File.Exists(requestPath))
        {
            try
            {
                request = BossRestoreJson.ParseRequest(File.ReadAllText(requestPath));
            }
            catch (Exception requestError)
            {
                Logger.LogError("boss-room-restore request parse failed: " + requestError.Message);
                request = null;
            }
        }
        candidateSha256 = ReadIdentity(request != null && !String.IsNullOrEmpty(request.candidateSha256)
            ? request.candidateSha256 : ReadIdentityFile("candidate.sha256"));
        deployedSha256 = ReadIdentity(request != null && !String.IsNullOrEmpty(request.deployedSha256)
            ? request.deployedSha256 : ReadIdentityFile("deployed.sha256"));
        if (sanityMode)
        {
            WriteSanityMarker("READY_EARLY", false);
        }
        string catalogPath = Arg("-etgm-boss-cases");
        if (String.IsNullOrEmpty(catalogPath) || !File.Exists(catalogPath))
        {
            throw new InvalidOperationException("INVALID(fixture:catalog-missing): "
                + (catalogPath == null ? "null" : catalogPath));
        }
        catalogRaw = File.ReadAllText(catalogPath);
        string catalogHead = HeadOf(catalogRaw, 96);
        Logger.LogInfo("boss-room-restore catalog path=" + catalogPath + " chars="
            + catalogRaw.Length.ToString(CultureInfo.InvariantCulture) + " sha=" + Sha256Text(catalogRaw)
            + " head=" + catalogHead);
        try
        {
            catalog = BossRestoreJson.ParseCatalog(catalogRaw);
        }
        catch (Exception catalogError)
        {
            throw new InvalidOperationException("INVALID(fixture:catalog): " + catalogError.Message
                + " path=" + catalogPath + " head=" + catalogHead);
        }
        if (catalog == null || catalog.schema != 1 || catalog.issue != 298 || catalog.cases == null
            || catalog.cases.Count == 0)
        {
            throw new InvalidOperationException("INVALID(fixture:catalog): schema="
                + (catalog == null ? "null" : catalog.schema.ToString(CultureInfo.InvariantCulture))
                + " issue=" + (catalog == null ? "null" : catalog.issue.ToString(CultureInfo.InvariantCulture))
                + " cases=" + (catalog == null || catalog.cases == null ? "null" : catalog.cases.Count.ToString(CultureInfo.InvariantCulture))
                + " path=" + catalogPath);
        }
        string filter = Arg("-etgm-boss-case");
        caseFilter = String.IsNullOrEmpty(filter) ? "all" : filter;
        string repeatArg = Arg("-etgm-boss-repeats");
        if (!String.IsNullOrEmpty(repeatArg))
        {
            int parsed;
            if (Int32.TryParse(repeatArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed) && parsed >= 1)
            {
                repeatsRequested = parsed;
            }
        }
        else if (request != null && request.repeats >= 1)
        {
            repeatsRequested = request.repeats;
        }
        if (repeatsRequested < catalog.minRepeats)
        {
            repeatsRequested = catalog.minRepeats;
        }
        cameraView = Arg("-etgm-boss-camera");
        if (String.IsNullOrEmpty(cameraView) && request != null)
        {
            cameraView = request.cameraView;
        }
        if (cameraView != "room")
        {
            throw new InvalidOperationException("Only cameraView=room is admitted by the v1 contract.");
        }
        string seedArg = Arg("-etgm-boss-seed");
        if (!String.IsNullOrEmpty(seedArg))
        {
            int parsedSeed;
            if (Int32.TryParse(seedArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedSeed))
            {
                seed = parsedSeed;
            }
        }
        else if (request != null && request.seed != 0)
        {
            seed = request.seed;
        }
        string timeoutArg = Arg("-etgm-boss-timeout");
        float parsedTimeout;
        if (!String.IsNullOrEmpty(timeoutArg)
            && Single.TryParse(timeoutArg, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedTimeout)
            && parsedTimeout >= 30f)
        {
            timeoutSeconds = parsedTimeout;
        }
        suiteRunId = Arg("-etgm-boss-suite");
        if (String.IsNullOrEmpty(suiteRunId))
        {
            suiteRunId = request != null && !String.IsNullOrEmpty(request.suiteRunId)
                ? request.suiteRunId : Guid.NewGuid().ToString("N");
        }
        if (String.IsNullOrEmpty(candidateSha256) || String.IsNullOrEmpty(deployedSha256))
        {
            throw new InvalidOperationException("INVALID(fixture:identity) candidate="
                + (candidateSha256 == null ? "null" : candidateSha256) + " deployed="
                + (deployedSha256 == null ? "null" : deployedSha256));
        }
        if (sanityMode)
        {
            suiteStartedUtc = DateTime.UtcNow;
            launchStartUtc = suiteStartedUtc;
            WriteSanityMarker("READY", false);
            Logger.LogInfo("boss-room-restore sanity ready suite=" + sanityRunId + " role=" + role
                + " bepinexRoot=" + Paths.BepInExRootPath + " " + DiagnosticsLine());
            StartCoroutine(SanityQuit());
            return;
        }
        if (companionMode)
        {
            suiteStartedUtc = DateTime.UtcNow;
            launchStartUtc = suiteStartedUtc;
            windowStartFrame = Time.frameCount;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            Logger.LogInfo("boss-room-restore companion start suite=" + suiteRunId + " role=" + role
                + " peerRoot=" + Path.Combine(rootPath, "A") + " seed=" + seed + " floor=" + catalog.floorScene);
            StartCoroutine(Drive());
            return;
        }
        globalUncovered.Add("B_SIDE_NOT_OBSERVED");
        globalUncovered.Add("DECORATION_RESTORE_FIDELITY_UNPROVEN");
        globalUncovered.Add("no-coverage");
        if (File.Exists(Path.Combine(outputPath, "external-monitoring.json")))
        {
            globalUncovered.Remove("no-coverage");
        }
        suiteStartedUtc = DateTime.UtcNow;
        launchStartUtc = suiteStartedUtc;
        windowStartFrame = Time.frameCount;
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        Logger.LogInfo("boss-room-restore start suite=" + suiteRunId + " cases=" + catalog.cases.Count
            + " repeats=" + repeatsRequested + " seed=" + seed + " floor=" + catalog.floorScene);
        StartCoroutine(Drive());
    }

    private IEnumerator Drive()
    {
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        stack.Push(Run());
        while (stack.Count > 0)
        {
            object current = null;
            Exception failure = null;
            try
            {
                IEnumerator top = stack.Peek();
                if (!top.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                current = top.Current;
                IEnumerator child = current as IEnumerator;
                if (child != null)
                {
                    stack.Push(child);
                    continue;
                }
            }
            catch (Exception error)
            {
                failure = error;
            }
            if (failure != null)
            {
                string message = failure.Message ?? failure.GetType().Name;
                if (message.StartsWith("INVALID(", StringComparison.Ordinal))
                {
                    Fail(message);
                }
                else
                {
                    Fail("INVALID(exception): " + message);
                    WriteError(failure.ToString());
                }
                yield break;
            }
            yield return current;
        }
    }

    private IEnumerator Run()
    {
        if (companionMode)
        {
            yield return CompanionRun();
            yield break;
        }
        yield return Wait("native main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && Convert.ToBoolean(Read(menu, "Initialized"));
        }, 300f);
        yield return StartNewRun();
        yield return WaitFloor();
        bossRoom = FindBossRoom();
        if (bossRoom == null)
        {
            throw new InvalidOperationException("INVALID(no-boss-room:" + DiagnosticsLine().Replace(';', ',') + ")");
        }
        bossRoomName = bossRoom.GetRoomName();
        bossRoomGuid = bossRoomName + "@" + bossRoom.area.basePosition.x.ToString(CultureInfo.InvariantCulture)
            + "," + bossRoom.area.basePosition.y.ToString(CultureInfo.InvariantCulture);
        bossIntroDoerName = FindIntroDoerName();
        Logger.LogInfo("boss-room-restore boss room resolved source=" + bossRoomSource
            + " room=" + DescribeRoom(bossRoom) + " rooms="
            + (GameManager.Instance.Dungeon.data.rooms == null ? -1 : GameManager.Instance.Dungeon.data.rooms.Count).ToString(CultureInfo.InvariantCulture)
            + " category=" + (bossRoom.area == null ? "none" : bossRoom.area.PrototypeRoomCategory.ToString()));
        // C8: both roles gather at the product's boss-door meeting point and get boarded by the
        // handshake; no role warps into the boss room itself.
        yield return GatherAtBossDoor();
        int executed = 0;
        for (int caseIndex = 0; caseIndex < catalog.cases.Count; caseIndex++)
        {
            BossRestoreCaseV1 activeCase = catalog.cases[caseIndex];
            if (!CaseSelected(activeCase.id))
            {
                continue;
            }
            for (int repeat = 0; repeat < repeatsRequested; repeat++)
            {
                yield return RunCycle(activeCase, repeat);
                executed++;
                yield return null;
            }
        }
        if (executed == 0)
        {
            throw new InvalidOperationException("INVALID(schema): no case selected");
        }
        WriteSuite("SNAPSHOT_OBSERVED");
        Finish("SNAPSHOT_OBSERVED");
    }

    private IEnumerator StartNewRun()
    {
        MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        Require(menu != null, "INVALID(foyer:main-menu-missing:" + DiagnosticsLine().Replace(';', ',') + ")");
        Invoke(menu, "NewGameInternal", new object[0]);
        yield return Wait("native character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 300f);
        FoyerCharacterSelectFlag selected = null;
        FoyerCharacterSelectFlag[] flags = UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>();
        for (int index = 0; index < flags.Length; index++)
        {
            FoyerCharacterSelectFlag flag = flags[index];
            if (flag != null && flag.CharacterPrefabPath == "PlayerRogue" && !flag.IsAlternateCostume
                && flag.CanBeSelected())
            {
                selected = flag;
                break;
            }
        }
        Require(selected != null, "INVALID(schema): native character is not selectable");
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return Wait("native player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null;
        }, 300f);
        player = GameManager.Instance.PrimaryPlayer;
        // #298-a3 ready handshake (same shape as #297-a2-2): the runner launches the companion
        // only after this marker exists. Waiting for the roster before writing it is exactly the
        // #297 attempt-1 deadlock (A waits for B, B is never launched). The case pipeline still
        // only starts after !IsFoyer and a real floor, so ready != product coverage.
        WriteRoleReadyMarker("lobby");
        Logger.LogInfo("boss-room-restore ready written at lobby role=" + role
            + " (runner starts the peer next; cases only start after !IsFoyer)");
        yield return Wait("lobby roster", delegate
        {
            return RosterReady(DualMemberMask);
        }, 300f);
        if (role == "A")
        {
            // Mature foyer pattern (tests/FourPlayerFoyerScenario.cs:119-136): the host sets the
            // run seed, both peers warp to the party door and the mod's own foyer gate
            // (src/EtgMultiplayerFoyerGate.cs:87-111) starts the shared run. No fixture-side
            // shortcut and no fake entry.
            GameManager.Instance.InitializeForRunWithSeed(seed);
        }
        FoyerGungeonDoor door = FindMainFoyerDoor();
        // Lead/minos 2026-10-24: a missing main door must be a named INVALID carrying every door's
        // predicate, not an NRE on door.specRigidbody.
        Require(door != null, "INVALID(fixture:main-foyer-door-missing:" + FoyerDoorSummary() + ")");
        Require(door.specRigidbody != null, "INVALID(foyer:party-door-missing:" + FoyerDoorSummary() + ")");
        LogFoyerDoors(door);
        yield return WaitFoyerDeparture(door);
        yield return WaitFloor();
    }

    // C8 (Lead 2026-10-24, replaces C6/C7's WarpToPoint prime): boss room entry belongs to the product.
    // src/EtgMultiplayerBossAssembly.cs:155-165 refuses the native room entry unless the gate is at
    // phase 2 (or the boarding token matches), :228-245 counts a slot only inside ExitGateRadius of
    // gate.meeting and requires present == required, and :347-368 warps each participant to its own
    // gate.landing after the commit. The fixture therefore gathers both roles at the meeting point and
    // lets the product board them; it never warps into the boss room itself.
    private const float BossAssemblyRadius = 2.5f;
    private static Type pluginTypeCache;
    private static bool pluginTypeResolved;

    private object ReadStaticMember(Type type, string name)
    {
        if (type == null)
        {
            return null;
        }
        FieldInfo field = type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null)
        {
            return field.GetValue(null);
        }
        PropertyInfo property = type.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (property != null && property.CanRead)
        {
            return property.GetValue(null, null);
        }
        return null;
    }

    private object TryInvokeMember(object target, string name, object[] arguments)
    {
        if (target == null)
        {
            return null;
        }
        MethodInfo method = target.GetType().GetMethod(name,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null)
        {
            Logger.LogWarning("boss-assembly reflection: method missing " + name);
            return null;
        }
        try
        {
            return method.Invoke(target, arguments);
        }
        catch (TargetInvocationException error)
        {
            Logger.LogWarning("boss-assembly reflection: " + name + " threw "
                + (error.InnerException != null ? error.InnerException.Message : error.Message));
            return null;
        }
        catch (Exception error)
        {
            Logger.LogWarning("boss-assembly reflection: " + name + " failed " + error.Message);
            return null;
        }
    }

    private static int ReadInt(object target, string name)
    {
        object value = Read(target, name);
        return value == null ? -1 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static Vector2 ReadVector(object target, string name)
    {
        object value = Read(target, name);
        return value is Vector2 ? (Vector2)value : Vector2.zero;
    }

    private static string VectorText(Vector2 point)
    {
        return point.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
            + point.y.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private object PluginInstance()
    {
        if (!pluginTypeResolved)
        {
            pluginTypeResolved = true;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int index = 0; index < assemblies.Length && pluginTypeCache == null; index++)
            {
                try
                {
                    pluginTypeCache = assemblies[index].GetType("EtgMultiplayer.EtgMultiplayerPlugin", false);
                }
                catch (Exception)
                {
                }
            }
            Logger.LogInfo("boss-assembly plugin type=" + (pluginTypeCache == null ? "missing" : pluginTypeCache.FullName));
        }
        return ReadStaticMember(pluginTypeCache, "Instance");
    }

    private object BossAssemblyGate(RoomHandler room)
    {
        return TryInvokeMember(PluginInstance(), "GetBossAssembly", new object[] { room });
    }

    private Vector2 GateLanding(object gate, int slot)
    {
        Vector2[] landings = Read(gate, "landing") as Vector2[];
        return landings != null && slot >= 0 && slot < landings.Length ? landings[slot] : Vector2.zero;
    }

    private int LocalSlot()
    {
        return role == "B" ? 1 : 0;
    }

    private string GateSummary(object gate)
    {
        if (gate == null)
        {
            return "gate=null";
        }
        return "phase=" + ReadInt(gate, "phase").ToString(CultureInfo.InvariantCulture)
            + ";present=" + ReadInt(gate, "present").ToString(CultureInfo.InvariantCulture)
            + ";required=" + ReadInt(gate, "required").ToString(CultureInfo.InvariantCulture)
            + ";token=" + ReadInt(gate, "token").ToString(CultureInfo.InvariantCulture)
            + ";meeting=" + VectorText(ReadVector(gate, "meeting"))
            + ";landing=" + VectorText(GateLanding(gate, LocalSlot()))
            + ";room=" + DescribeRoom(Read(gate, "room") as RoomHandler);
    }

    private IEnumerator GatherAtBossDoor()
    {
        if (bossRoom == null)
        {
            throw new InvalidOperationException("INVALID(boss-assembly:gate-unavailable:role=" + role
                + ";bossRoom=null;" + DiagnosticsLine().Replace(';', ',') + ")");
        }
        if (player == null)
        {
            player = GameManager.Instance.PrimaryPlayer;
        }
        object gate = BossAssemblyGate(bossRoom);
        Logger.LogInfo("boss-assembly gather role=" + role + " plugin=" + BoolText(PluginInstance() != null)
            + " " + GateSummary(gate) + ";currentRoom=" + DescribeRoom(player == null ? null : player.CurrentRoom));
        // C8 constraint 2 (Lead): the client may not share the host's gate object. When the gate is
        // unreadable the fallback is the product's own boss door position plus a room-entry wait -
        // an indirect criterion, never a fixture-side bypass.
        bool indirect = gate == null;
        Vector2 meeting;
        if (indirect)
        {
            DungeonDoorController door = FindBossDoor();
            Logger.LogWarning("boss-assembly gate unavailable role=" + role + " indirect=true door="
                + (door == null ? "null" : "found") + " " + DiagnosticsLine());
            if (door == null)
            {
                throw new InvalidOperationException("INVALID(boss-assembly:gate-unavailable:role=" + role
                    + ";gate=null;door=null;" + DiagnosticsLine().Replace(';', ',') + ")");
            }
            meeting = (Vector2)door.transform.position;
        }
        else
        {
            meeting = ReadVector(gate, "meeting");
        }
        Logger.LogInfo("boss-assembly meeting role=" + role + " indirect=" + BoolText(indirect)
            + " meeting=" + VectorText(meeting)
            + " landing=" + VectorText(indirect ? Vector2.zero : GateLanding(gate, LocalSlot()))
            + " radius=" + BossAssemblyRadius.ToString("0.0", CultureInfo.InvariantCulture)
            + " room=" + DescribeRoom(bossRoom));
        player.WarpToPoint(meeting, false, true);
        yield return null;
        float started = Time.realtimeSinceStartup;
        float nextLog = started;
        while (true)
        {
            float distance = Vector2.Distance(player.CenterPosition, meeting);
            if (distance <= BossAssemblyRadius)
            {
                break;
            }
            if (Time.realtimeSinceStartup - started > 300f)
            {
                throw new InvalidOperationException("INVALID(boss-assembly:meeting-timeout:role=" + role
                    + ";distance=" + distance.ToString("0.00", CultureInfo.InvariantCulture)
                    + ";" + GateSummary(BossAssemblyGate(bossRoom)) + ")");
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait boss-assembly meeting role=" + role + " "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s distance="
                    + distance.ToString("0.00", CultureInfo.InvariantCulture) + " "
                    + GateSummary(BossAssemblyGate(bossRoom)) + " " + DiagnosticsLine());
            }
            yield return null;
        }
        Logger.LogInfo("boss-assembly meeting satisfied role=" + role + " seconds="
            + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + " "
            + GateSummary(BossAssemblyGate(bossRoom)));
        float phaseStarted = Time.realtimeSinceStartup;
        nextLog = phaseStarted;
        while (!indirect)
        {
            gate = BossAssemblyGate(bossRoom);
            if (ReadInt(gate, "phase") == 2)
            {
                break;
            }
            if (Time.realtimeSinceStartup - phaseStarted > 300f)
            {
                throw new InvalidOperationException("INVALID(boss-assembly:phase2-timeout:role=" + role
                    + ";" + GateSummary(gate) + ")");
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait boss-assembly phase2 role=" + role + " "
                    + (Time.realtimeSinceStartup - phaseStarted).ToString("0.0", CultureInfo.InvariantCulture) + "s "
                    + GateSummary(gate) + " " + DiagnosticsLine());
            }
            yield return null;
        }
        Logger.LogInfo("boss-assembly phase2 role=" + role + " indirect=" + BoolText(indirect)
            + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture) + " " + GateSummary(gate));
        float boardStarted = Time.realtimeSinceStartup;
        nextLog = boardStarted;
        while (true)
        {
            if (player != null && IsPlayerInBossRoom() && bossRoom.visibility.ToString() != "OBSCURED")
            {
                break;
            }
            if (Time.realtimeSinceStartup - boardStarted > 300f)
            {
                throw new InvalidOperationException("INVALID(boss-assembly:landing-wrong-room:role=" + role
                    + ";room=" + DescribeRoom(player == null ? null : player.CurrentRoom)
                    + ";expected=" + DescribeRoom(bossRoom) + ";pos=" + PlayerPosition()
                    + ";visibility=" + bossRoom.visibility.ToString()
                    + ";" + GateSummary(BossAssemblyGate(bossRoom)) + ")");
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait boss-assembly boarding role=" + role + " "
                    + (Time.realtimeSinceStartup - boardStarted).ToString("0.0", CultureInfo.InvariantCulture) + "s room="
                    + DescribeRoom(player == null ? null : player.CurrentRoom) + " visibility=" + bossRoom.visibility.ToString()
                    + " pos=" + PlayerPosition() + " " + GateSummary(BossAssemblyGate(bossRoom)) + " " + DiagnosticsLine());
            }
            yield return null;
        }
        Logger.LogInfo("boss-assembly boarded role=" + role + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
            + " room=" + DescribeRoom(player.CurrentRoom) + " visibility=" + bossRoom.visibility.ToString()
            + " pos=" + PlayerPosition());
    }

    private void WriteRoleReadyMarker(string stage)
    {
        try
        {
            Directory.CreateDirectory(outputPath);
            int processId = 0;
            try { processId = Process.GetCurrentProcess().Id; } catch (Exception) { }
            string text = suiteRunId + "|" + processId.ToString(CultureInfo.InvariantCulture) + "|" + role + "|"
                + stage + "|lobby|" + Time.frameCount.ToString(CultureInfo.InvariantCulture);
            File.WriteAllText(Path.Combine(outputPath, "fixture-ready-" + role + ".txt"), text, new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            Logger.LogWarning("boss-room-restore ready marker failed: " + error.Message);
        }
    }

    private bool RosterReady(int mask)
    {
        object plugin = ModInstance();
        if (plugin == null)
        {
            return false;
        }
        try
        {
            object foyerMask = Read(plugin, "lobbyFoyerMask");
            object members = Read(plugin, "lobbyMembers");
            if (foyerMask == null || members == null)
            {
                return false;
            }
            return Convert.ToInt32(foyerMask, CultureInfo.InvariantCulture) == mask
                && Convert.ToInt32(members, CultureInfo.InvariantCulture) == mask;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Evidence for Lead rule 2026-10-24: print *every* FoyerGungeonDoor with its four gate flags and
    // center, so a failed departure immediately shows whether the predicate picked the wrong door.
    private static string FoyerDoorSummary()
    {
        FoyerGungeonDoor[] doors = UnityEngine.Object.FindObjectsOfType<FoyerGungeonDoor>();
        StringBuilder text = new StringBuilder("doors=" + doors.Length.ToString(CultureInfo.InvariantCulture));
        for (int index = 0; index < doors.Length; index++)
        {
            FoyerGungeonDoor door = doors[index];
            text.Append(";#").Append(index.ToString(CultureInfo.InvariantCulture)).Append('{');
            if (door == null)
            {
                text.Append("null}");
                continue;
            }
            text.Append("center=");
            text.Append(door.specRigidbody == null
                ? "no-rigidbody"
                : door.specRigidbody.UnitCenter.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                    + door.specRigidbody.UnitCenter.y.ToString("0.00", CultureInfo.InvariantCulture));
            text.Append(";southern=").Append(BoolText(door.southernDoor));
            text.Append(";tutorialReturn=").Append(BoolText(door.ReturnToFoyerFromTutorial));
            text.Append(";custom=").Append(BoolText(door.LoadsCustomLevel));
            text.Append(";charSelect=").Append(BoolText(door.LoadsCharacterSelect));
            text.Append(";gateMain=").Append(BoolText(!door.LoadsCustomLevel && !door.LoadsCharacterSelect
                && !door.ReturnToFoyerFromTutorial && !door.southernDoor && door.specRigidbody != null));
            text.Append('}');
        }
        return text.ToString();
    }

    private void LogFoyerDoors(FoyerGungeonDoor selected)
    {
        FoyerGungeonDoor[] doors = UnityEngine.Object.FindObjectsOfType<FoyerGungeonDoor>();
        Logger.LogInfo("boss-room-restore foyer doors=" + doors.Length.ToString(CultureInfo.InvariantCulture)
            + " selectedIndex=" + IndexOfDoor(doors, selected));
        for (int index = 0; index < doors.Length; index++)
        {
            FoyerGungeonDoor door = doors[index];
            if (door == null)
            {
                Logger.LogWarning("boss-room-restore foyer door #" + index + " = null");
                continue;
            }
            string center = door.specRigidbody == null
                ? "no-rigidbody"
                : door.specRigidbody.UnitCenter.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
                    + door.specRigidbody.UnitCenter.y.ToString("0.00", CultureInfo.InvariantCulture);
            Logger.LogInfo("boss-room-restore foyer door #" + index
                + " center=" + center
                + " southern=" + BoolText(door.southernDoor)
                + " tutorialReturn=" + BoolText(door.ReturnToFoyerFromTutorial)
                + " custom=" + BoolText(door.LoadsCustomLevel)
                + " charSelect=" + BoolText(door.LoadsCharacterSelect)
                + " gateMain=" + BoolText(!door.LoadsCustomLevel && !door.LoadsCharacterSelect
                    && !door.ReturnToFoyerFromTutorial && !door.southernDoor && door.specRigidbody != null)
                + " selected=" + BoolText(ReferenceEquals(door, selected)));
        }
    }

    private static int IndexOfDoor(FoyerGungeonDoor[] doors, FoyerGungeonDoor selected)
    {
        for (int index = 0; index < doors.Length; index++)
        {
            if (ReferenceEquals(doors[index], selected))
            {
                return index;
            }
        }
        return -1;
    }

    // Same predicate the mod's own gate uses (src/EtgMultiplayerFoyerGate.cs:28-32). Plain
    // FindObjectOfType returns an arbitrary foyer door (southern exit / character-select /
    // tutorial return); warping there leaves the party door's assembly point empty, so
    // TickFoyerGate's required>=2 check never passes and RequestLobbyStart never fires
    // (window gob3e1: roster=0b11, peers=1, gate ticks running, never departed).
    private static FoyerGungeonDoor FindMainFoyerDoor()
    {
        FoyerGungeonDoor[] doors = UnityEngine.Object.FindObjectsOfType<FoyerGungeonDoor>();
        for (int index = 0; index < doors.Length; index++)
        {
            FoyerGungeonDoor door = doors[index];
            if (door != null && !door.LoadsCustomLevel && !door.LoadsCharacterSelect
                && !door.ReturnToFoyerFromTutorial && !door.southernDoor
                && door.specRigidbody != null)
            {
                return door;
            }
        }
        return null;
    }

    private void WarpToPartyDoor(FoyerGungeonDoor door)
    {
        PlayerController current = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (door == null || door.specRigidbody == null || current == null)
        {
            return;
        }
        int slot = 0;
        object slotValue = ModInstance() == null ? null : Read(ModInstance(), "mySlot");
        if (slotValue != null)
        {
            try { slot = Convert.ToInt32(slotValue, CultureInfo.InvariantCulture); } catch (Exception) { slot = 0; }
        }
        Vector2 point = door.specRigidbody.UnitCenter + Vector2.down * 1.5f
            + new Vector2((slot % 2) - 0.5f, -(slot / 2));
        try { current.WarpToPoint(point, false, true); } catch (Exception) { }
    }

    // >=300s (Lead floor), 5s diagnostics: the mod gate needs both lobby members inside
    // ExitGateRadius; if it never starts the shared run this is an orchestration INVALID,
    // not a product failure.
    private IEnumerator WaitFoyerDeparture(FoyerGungeonDoor door)
    {
        float started = Time.realtimeSinceStartup;
        float deadline = started + 300f;
        float nextLog = started;
        float nextWarp = started;
        while (Time.realtimeSinceStartup < deadline)
        {
            GameManager manager = GameManager.Instance;
            if (manager != null && !manager.IsFoyer && !manager.IsLoadingLevel)
            {
                Logger.LogInfo("wait foyer departure satisfied after "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s " + DiagnosticsLine());
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextWarp)
            {
                nextWarp = Time.realtimeSinceStartup + 2f;
                WarpToPartyDoor(door);
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait foyer departure "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s " + DiagnosticsLine());
            }
            yield return null;
        }
        throw new InvalidOperationException("INVALID(foyer:departure-timeout:"
            + DiagnosticsLine().Replace(';', ',') + ")");
    }

    // Companion (role B): enter the shared run, then wait for A's terminal marker and quit.
    // It writes no SnapshotReceiptV1/SuiteReceiptV1: B-side observation stays
    // UNCOVERED(B_SIDE_NOT_OBSERVED) in A's receipts.
    private IEnumerator CompanionRun()
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        // #298-a3 attempt-1 fix (native window gob3d6): this coroutine starts from Awake, i.e.
        // frame 0, when the main menu scene does not exist yet. StartNewRun touches
        // FindObjectOfType<MainMenuFoyerController>() immediately, so without this wait role B
        // died with INVALID(foyer:main-menu-missing:...,frame=0) while A was already in the lobby.
        // Same predicate and >=300s floor as role A's Run().
        yield return Wait("native main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && Convert.ToBoolean(Read(menu, "Initialized"));
        }, 300f);
        yield return StartNewRun();
        bossRoom = FindBossRoom();
        Require(bossRoom != null, "INVALID(no-boss-room:" + DiagnosticsLine().Replace(';', ',') + ")");
        Logger.LogInfo("boss-room-restore companion boss room source=" + bossRoomSource
            + " room=" + DescribeRoom(bossRoom));
        yield return GatherAtBossDoor();
        WriteCompanionMarker("companion-ready-B.json", "COMPANION_IN_RUN", "");
        float started = Time.realtimeSinceStartup;
        float deadline = started + timeoutSeconds;
        float nextLog = started;
        string finalStatus = "COMPANION_TIMEOUT";
        string detail = "";
        while (Time.realtimeSinceStartup < deadline)
        {
            string peerDone = ReadSharedTrim(Path.Combine(Path.Combine(rootPath, "A"), "done.txt"));
            string peerError = ReadSharedTrim(Path.Combine(Path.Combine(rootPath, "A"), "fixture-error.txt"));
            if (!String.IsNullOrEmpty(peerDone))
            {
                finalStatus = "COMPANION_DONE";
                detail = peerDone;
                break;
            }
            if (!String.IsNullOrEmpty(peerError))
            {
                finalStatus = "COMPANION_PEER_FAILED";
                detail = peerError;
                break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait companion peer-done "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s " + DiagnosticsLine());
            }
            yield return null;
        }
        WriteCompanionMarker("companion-done-B.json", finalStatus, detail);
        Logger.LogInfo("boss-room-restore companion finish " + finalStatus + " detail=" + HeadOf(detail, 160));
        exiting = true;
        yield return new WaitForSecondsRealtime(0.5f);
        Application.Quit();
    }

    private string ReadSharedTrim(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                using (StreamReader reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd().Trim();
                }
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void WriteCompanionMarker(string fileName, string markerStatus, string detail)
    {
        try
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\n");
            json.Append("  \"schema\": 1,\n");
            json.Append("  \"kind\": \"companion\",\n");
            json.Append("  \"issue\": 298,\n");
            json.Append("  \"lane\": " + BossRestoreJson.Quote(IssuedLane) + ",\n");
            json.Append("  \"status\": " + BossRestoreJson.Quote(markerStatus) + ",\n");
            json.Append("  \"suiteRunId\": " + BossRestoreJson.Quote(suiteRunId) + ",\n");
            json.Append("  \"pid\": " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + ",\n");
            json.Append("  \"role\": " + BossRestoreJson.Quote(role) + ",\n");
            json.Append("  \"peer\": \"A\",\n");
            json.Append("  \"detail\": " + BossRestoreJson.Quote(detail) + ",\n");
            json.Append("  \"root\": " + BossRestoreJson.Quote(rootPath) + ",\n");
            json.Append("  \"output\": " + BossRestoreJson.Quote(outputPath) + ",\n");
            json.Append("  \"frame\": " + Time.frameCount.ToString(CultureInfo.InvariantCulture) + ",\n");
            json.Append("  \"utc\": " + BossRestoreJson.Quote(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)) + "\n}\n");
            Directory.CreateDirectory(outputPath);
            string path = Path.Combine(outputPath, fileName);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, json.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) { File.Delete(path); }
            File.Move(temporary, path);
        }
        catch (Exception error)
        {
            Logger.LogWarning("boss-room-restore companion marker failed: " + error.Message);
        }
    }

    private IEnumerator WaitFloor()
    {
        yield return Wait("floor ready", delegate
        {
            return FloorReady();
        }, 300f);
        player = GameManager.Instance.PrimaryPlayer;
        Require(player != null, "INVALID(foyer:floor-ready:" + DiagnosticsLine().Replace(';', ',') + ")");
    }

    private bool FloorReady()
    {
        GameManager manager = GameManager.Instance;
        return manager != null && !manager.IsFoyer && !manager.IsLoadingLevel
            && manager.PrimaryPlayer != null && manager.PrimaryPlayer.CurrentRoom != null
            && manager.Dungeon != null && manager.Dungeon.data != null
            && manager.Dungeon.data.rooms != null && manager.Dungeon.data.rooms.Count > 0;
    }

    private RoomHandler FindBossRoom()
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        // C7 item 1: prefer the current floor's own boss pointer, then fall back to the generated
        // room table (both are current-floor sources; gob3e1c resolved the right room, but the
        // failure was that the prime ran before any of this existed).
        RoomHandler authored = Read(data, "BossRoom") as RoomHandler;
        if (authored != null && authored.area != null)
        {
            bossRoomSource = "dd.BossRoom";
            return authored;
        }
        bossRoomSource = "category-scan";
        for (int index = 0; index < data.rooms.Count; index++)
        {
            RoomHandler room = data.rooms[index];
            if (room == null || room.area == null)
            {
                continue;
            }
            if (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS)
            {
                return room;
            }
        }
        return null;
    }

    private IEnumerator RunCycle(BossRestoreCaseV1 activeCase, int repeatIndex)
    {
        string runId = suiteRunId + "-" + activeCase.id + "-" + repeatIndex.ToString(CultureInfo.InvariantCulture);
        SnapshotReceiptV1 receipt = NewReceipt(activeCase, repeatIndex, runId);
        List<string> cycleUncovered = new List<string>();
        receipt.uncovered.AddRange(globalUncovered);
        // 1) entry：repeat 0 必须是新 run 的首次进场（自然 Intro）；repeat>0 用 reset 后新实例重放。
        bool pristine = repeatIndex == 0;
        if (pristine && bossRoomEnteredOnce)
        {
            throw new InvalidOperationException("INVALID(pristine-requires-new-run)");
        }
        yield return EnterBossRoom();
        bossRoomEnteredOnce = true;
        if (bossIntroDoerName == "none")
        {
            bossIntroDoerName = FindIntroDoerName();
        }
        int entryFrame = Time.frameCount;
        receipt.windowStartFrame = entryFrame;
        RoomSnapshotV1 baseline = CaptureSnapshot(runId, activeCase.id, repeatIndex, "baseline", cycleUncovered);
        receipt.snapshots.Add(WriteSnapshot(baseline, activeCase.id, repeatIndex, "baseline", cycleUncovered));
        // 2) intro 观测（repeat 0 自然进场；repeat>0 为 fixture-replay，逐份收据记 intro-trigger）
        yield return ObserveIntro(activeCase, runId, repeatIndex, cycleUncovered, !pristine);
        RoomSnapshotV1 introSnapshot = CaptureSnapshot(runId, activeCase.id, repeatIndex, "intro", cycleUncovered);
        introSnapshot.boss = introBossScratch;
        receipt.snapshots.Add(WriteSnapshot(introSnapshot, activeCase.id, repeatIndex, "intro", cycleUncovered));
        receipt.observeFrames = Mathf.Max(1, Time.frameCount - entryFrame);
        observeFramesTotal += receipt.observeFrames;
        // 3) 制造“已破坏装饰”前置（默认开；只为检验恢复保真度，不改产品）
        int damagedCount = 0;
        if (pristine && catalog.decorations.damageDecorations)
        {
            damagedCount = DamageDecorations();
        }
        else if (!pristine)
        {
            cycleUncovered.Add("decoration-baseline-not-pristine");
        }
        // 4) 离房 → 核 Path V 前置 → 反射调用 vanilla reset → 重入
        yield return LeaveBossRoom();
        yield return InvokeVanillaReset(activeCase, cycleUncovered);
        yield return EnterBossRoom();
        RoomSnapshotV1 after = CaptureSnapshot(runId, activeCase.id, repeatIndex, "after-rewind", cycleUncovered);
        receipt.snapshots.Add(WriteSnapshot(after, activeCase.id, repeatIndex, "after-rewind", cycleUncovered));
        // 5) 逐项 diff + 仪器行
        receipt.diffs.AddRange(RecomputeDecorationDiffs(baseline, after, catalog.decorations.positionToleranceWorld));
        receipt.diffs.Add(ResetPreconditionRow());
        receipt.diffs.Add(InjectionRow(activeCase.skipPath));
        receipt.diffs.Add(DecorationDamageRow(damagedCount, pristine));
        receipt.diffs.Add(IntroTriggerRow(repeatIndex));
        receipt.diffs.Add(BossSelectionRow());
        // 6) 负控（schema 两例 + diff 扰动一例）
        receipt.negativeControls.AddRange(RunNegativeControls(baseline, after));
        // 7) 收据落盘
        receipt.windowEndFrame = Time.frameCount;
        receipt.windowFrames = Mathf.Max(1, receipt.windowEndFrame - receipt.windowStartFrame);
        receipt.status = "SNAPSHOT_OBSERVED";
        receipt.uncovered.AddRange(cycleUncovered);
        string receiptPath = WriteReceipt(receipt, activeCase.id, repeatIndex);
        suiteCases.Add(SuiteEntry(receipt, activeCase.id, repeatIndex, receiptPath));
        Logger.LogInfo("cycle done case=" + activeCase.id + " repeat=" + repeatIndex + " phases=" + introBossScratch.phases.Count
            + " diffs=" + receipt.diffs.Count + " damaged=" + damagedCount + " status=" + receipt.status);
        yield return null;
    }

    private SnapshotReceiptV1 NewReceipt(BossRestoreCaseV1 activeCase, int repeatIndex, string runId)
    {
        SnapshotReceiptV1 receipt = new SnapshotReceiptV1();
        receipt.schema = 1;
        receipt.issue = 298;
        receipt.runId = runId;
        receipt.suiteRunId = suiteRunId;
        receipt.caseId = activeCase.id;
        receipt.action = catalog.action;
        receipt.repeatIndex = repeatIndex;
        receipt.repeatsRequested = repeatsRequested;
        receipt.status = "STARTING";
        receipt.error = "";
        receipt.argv = launchArgv;
        receipt.candidateSha256 = candidateSha256;
        receipt.fixtureSha256 = fixtureSha256;
        receipt.deployedSha256 = deployedSha256;
        receipt.cameraView = "room";
        receipt.cameraZoom = ReadCameraZoom();
        receipt.roleMode = "actor";
        receipt.roleA = "A";
        receipt.roleB = null;
        receipt.launchStartUtc = launchStartUtc.ToString("o", CultureInfo.InvariantCulture);
        receipt.launchEndUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        receipt.launchSeconds = (float)(DateTime.UtcNow - launchStartUtc).TotalSeconds;
        receipt.windowStartFrame = Time.frameCount;
        receipt.windowEndFrame = Time.frameCount;
        receipt.windowFrames = 1;
        receipt.observationDrops = 0;
        receipt.inputRestored = "NA";
        receipt.inputRestoredNote = InputRestoredNote;
        receipt.nativeUnityExecution = true;
        receipt.productAcceptance = false;
        receipt.externalMonitoring = BuildExternalMonitoring();
        return receipt;
    }

    private ExternalMonitoringV1 BuildExternalMonitoring()
    {
        ExternalMonitoringV1 monitoring = new ExternalMonitoringV1();
        monitoring.tool = "none";
        monitoring.attached = false;
        monitoring.startedBeforeTargetFrame = false;
        monitoring.durationSeconds = 0f;
        monitoring.samples = 0;
        monitoring.coverageFrames = 0;
        monitoring.covered = false;
        monitoring.note = "extmon off (v1 no sampler); native window records UNCOVERED(no-coverage)";
        return monitoring;
    }

    private string DescribeRoom(RoomHandler room)
    {
        if (room == null)
        {
            return "none";
        }
        IntVector2 basePosition = room.area == null ? IntVector2.Zero : room.area.basePosition;
        return room.GetRoomName() + "@" + basePosition.x.ToString(CultureInfo.InvariantCulture)
            + "," + basePosition.y.ToString(CultureInfo.InvariantCulture);
    }

    private string PlayerPosition()
    {
        PlayerController current = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (current == null)
        {
            return "none";
        }
        return current.CenterPosition.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
            + current.CenterPosition.y.ToString("0.00", CultureInfo.InvariantCulture);
    }

    // C6 (Lead 2026-10-24): the visibility failure must name both rooms and the player position, not just
    // "obscured"; the product diagnostics already carry the coordinates (BOSS-HOST-ROOM ...).
    private string ResetVisibilityDiagnostic()
    {
        PlayerController current = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        return "visibility=" + (bossRoom == null ? "none" : bossRoom.visibility.ToString())
            + ";bossRoom=" + DescribeRoom(bossRoom)
            + ";playerRoom=" + DescribeRoom(current == null ? null : current.CurrentRoom)
            + ";playerInBossRoom=" + BoolText(IsPlayerInBossRoom())
            + ";playerPos=" + PlayerPosition();
    }

    private RoomHandler ConnectedRoom(RoomHandler room)
    {
        if (room == null || room.connectedRooms == null)
        {
            return null;
        }
        for (int index = 0; index < room.connectedRooms.Count; index++)
        {
            RoomHandler candidate = room.connectedRooms[index];
            if (candidate != null && candidate != room)
            {
                return candidate;
            }
        }
        return null;
    }

    // C8 fallback only: the product's own boss door, used when the gate object is unreadable.
    private DungeonDoorController FindBossDoor()
    {
        DungeonDoorController[] doors = UnityEngine.Object.FindObjectsOfType<DungeonDoorController>();
        for (int index = 0; index < doors.Length; index++)
        {
            DungeonDoorController door = doors[index];
            if (door == null)
            {
                continue;
            }
            if (door.Mode == DungeonDoorController.DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS
                || door.Mode == DungeonDoorController.DungeonDoorMode.FINAL_BOSS_DOOR)
            {
                return door;
            }
        }
        return null;
    }

    private IEnumerator EnterBossRoom()
    {
        if (player == null)
        {
            player = GameManager.Instance.PrimaryPlayer;
        }
        if (player == null)
        {
            throw new InvalidOperationException("INVALID(no-floor): player missing");
        }
        if (IsPlayerInBossRoom())
        {
            yield break;
        }
        string entryBefore = DescribeRoom(player.CurrentRoom) + ";pos=" + PlayerPosition();
        player.WarpToPoint(bossRoom.area.UnitCenter, false, true);
        Logger.LogInfo("boss-room-restore boss room entry warp frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
            + " before=" + entryBefore
            + " target=" + DescribeRoom(bossRoom)
            + " targetCenter=" + bossRoom.area.UnitCenter.x.ToString("0.00", CultureInfo.InvariantCulture)
            + "," + bossRoom.area.UnitCenter.y.ToString("0.00", CultureInfo.InvariantCulture));
        yield return Wait("boss room entry", delegate
        {
            return IsPlayerInBossRoom();
        }, 300f);
        Logger.LogInfo("boss-room-restore boss room entry satisfied frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
            + " room=" + DescribeRoom(player.CurrentRoom) + " visibility=" + bossRoom.visibility.ToString()
            + " pos=" + PlayerPosition());
        yield return null;
    }

    private IEnumerator LeaveBossRoom()
    {
        RoomHandler target = null;
        if (bossRoom.connectedRooms != null)
        {
            for (int index = 0; index < bossRoom.connectedRooms.Count; index++)
            {
                RoomHandler candidate = bossRoom.connectedRooms[index];
                if (candidate != null && candidate != bossRoom)
                {
                    target = candidate;
                    break;
                }
            }
        }
        if (target == null)
        {
            throw new InvalidOperationException("INVALID(no-exit): boss room has no connected room");
        }
        player.WarpToPoint(target.area.UnitCenter, false, true);
        yield return Wait("boss room exit", delegate
        {
            return player.CurrentRoom != null && player.CurrentRoom != bossRoom;
        }, 300f);
        yield return null;
        yield return null;
    }

    private IEnumerator InvokeVanillaReset(BossRestoreCaseV1 activeCase, List<string> cycleUncovered)
    {
        resetPlayerInRoom = IsPlayerInBossRoom();
        resetVisibility = bossRoom.visibility.ToString();
        resetHasGivenReward = Convert.ToBoolean(Read(bossRoom, "m_hasGivenReward"));
        ResetWaitResult wait = new ResetWaitResult();
        yield return WaitVisibilityAdmitsReset(wait);
        resetVisibility = bossRoom.visibility.ToString();
        Require(!resetPlayerInRoom, "INVALID(no-exit): player still inside boss room");
        if (resetVisibility == "OBSCURED" || wait.TimedOut)
        {
            cycleUncovered.Add("reset-gated:visibility-obscured");
            // C6: the failure must carry both rooms, positions and the observed visibility - the product
            // diagnostic already had the coordinates, the error string was the only silent part.
            throw new InvalidOperationException("INVALID(visibility:boss-room-obscured:" + ResetVisibilityDiagnostic() + ")");
        }
        if (resetHasGivenReward && catalog.reset.requireRewardNotGiven)
        {
            cycleUncovered.Add("reset-gated:boss-reward-given");
            throw new InvalidOperationException("INVALID(reset-gated): boss reward already given");
        }
        MethodInfo method = typeof(RoomHandler).GetMethod(
            "ResetPredefinedRoomLikeDarkSouls", BindingFlags.Instance | BindingFlags.Public);
        Require(method != null, "INVALID(schema): ResetPredefinedRoomLikeDarkSouls missing");
        try
        {
            method.Invoke(bossRoom, null);
        }
        catch (TargetInvocationException error)
        {
            string inner = error.InnerException != null ? error.InnerException.Message : error.Message;
            throw new InvalidOperationException("INVALID(exception): reset threw " + inner);
        }
        resetVisibilityAfter = bossRoom.visibility.ToString();
        resetInvoked = true;
        yield return null;
        yield return null;
    }

    private IEnumerator WaitVisibilityAdmitsReset(ResetWaitResult result)
    {
        float started = Time.realtimeSinceStartup;
        float deadline = started + 300f;
        float nextLog = started;
        while (Time.realtimeSinceStartup < deadline)
        {
            string current = bossRoom.visibility.ToString();
            if (current != "OBSCURED")
            {
                result.TimedOut = false;
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait reset-visibility "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s "
                    + DiagnosticsLine() + "; " + ResetVisibilityDiagnostic());
            }
            yield return null;
        }
        result.TimedOut = true;
        Logger.LogError("wait reset-visibility TIMEOUT " + DiagnosticsLine());
    }

    private IEnumerator Wait(string label, Func<bool> predicate, float seconds)
    {
        yield return Wait(label, predicate, seconds, false);
    }

    private IEnumerator Wait(string label, Func<bool> predicate, float seconds, bool quietTimeout)
    {
        if (seconds < 300f)
        {
            throw new InvalidOperationException("INVALID(schema): wait deadline below the 300s floor: " + label);
        }
        float started = Time.realtimeSinceStartup;
        float deadline = started + seconds;
        float nextLog = started;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool ready = false;
            try
            {
                ready = predicate();
            }
            catch (Exception)
            {
                ready = false;
            }
            if (ready)
            {
                Logger.LogInfo("wait " + label + " satisfied after "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s "
                    + DiagnosticsLine());
                yield break;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait " + label + " "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s "
                    + DiagnosticsLine());
            }
            yield return null;
        }
        string diagnosis = DiagnosticsLine();
        Logger.LogError("wait " + label + " TIMEOUT after "
            + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s "
            + diagnosis);
        if (!quietTimeout)
        {
            throw new InvalidOperationException("INVALID(foyer:" + label + ":" + diagnosis.Replace(';', ',') + ")");
        }
    }

    // Exactly the seven values Lead asked for in every wait diagnostic and failure string:
    // menuFound / hasGameManager / isLoading / initialized / foyerMask / roster / currentRoom.
    private string DiagnosticsLine()
    {
        bool menuFound = false;
        bool initialized = false;
        bool hasGameManager = false;
        bool isLoading = false;
        bool isFoyer = false;
        string foyerMask = "n/a";
        string roster = "n/a";
        string hosting = "n/a";
        string peers = "n/a";
        string currentRoom = "n/a";
        try
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            menuFound = menu != null;
            if (menuFound)
            {
                object value = Read(menu, "Initialized");
                initialized = value is bool && (bool)value;
            }
        }
        catch (Exception)
        {
        }
        try
        {
            GameManager manager = GameManager.Instance;
            hasGameManager = manager != null;
            if (manager != null)
            {
                isLoading = manager.IsLoadingLevel;
                isFoyer = manager.IsFoyer;
                PlayerController current = manager.PrimaryPlayer;
                if (current != null && current.CurrentRoom != null)
                {
                    currentRoom = current.CurrentRoom.GetRoomName();
                }
            }
        }
        catch (Exception)
        {
        }
        try
        {
            object plugin = ModInstance();
            if (plugin != null)
            {
                object mask = Read(plugin, "lobbyFoyerMask");
                object members = Read(plugin, "lobbyMembers");
                object hostingValue = Read(plugin, "hosting");
                object peersValue = Read(plugin, "peers");
                foyerMask = mask == null ? "n/a" : Convert.ToString(mask, CultureInfo.InvariantCulture);
                roster = members == null ? "n/a" : Convert.ToString(members, CultureInfo.InvariantCulture);
                hosting = hostingValue is bool ? BoolText((bool)hostingValue) : "n/a";
                if (peersValue is System.Collections.ICollection)
                {
                    peers = ((System.Collections.ICollection)peersValue).Count.ToString(CultureInfo.InvariantCulture);
                }
                else if (peersValue != null)
                {
                    peers = "n/a";
                }
            }
        }
        catch (Exception)
        {
        }
        // Exactly the eight values Lead asked for in every wait diagnostic/failure string:
        // menuFound / hasGameManager / isLoading / initialized / foyerMask / roster / hosting / peers.
        return "menuFound=" + BoolText(menuFound) + ";hasGameManager=" + BoolText(hasGameManager)
            + ";isLoading=" + BoolText(isLoading) + ";initialized=" + BoolText(initialized)
            + ";doIntroSequence=" + BoolText(Foyer.DoIntroSequence)
            + ";isFoyer=" + BoolText(isFoyer) + ";foyerMask=" + foyerMask + ";roster=" + roster
            + ";hosting=" + hosting + ";peers=" + peers
            + ";currentRoom=" + currentRoom + ";frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture);
    }

    private static object ModInstance()
    {
        try
        {
            PluginInfo info;
            if (BepInEx.Bootstrap.Chainloader.PluginInfos != null
                && BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("com.local.etg.multiplayer", out info)
                && info != null)
            {
                return info.Instance;
            }
        }
        catch (Exception)
        {
        }
        return null;
    }

    // Written with the managed writer (not JsonUtility) so the marker cannot depend on the same
    // Unity serializer whose List handling failed in the first native sanity window.
    private void WriteSanityMarker(string markerStatus, bool gameManagerReady)
    {
        if (!sanityMode)
        {
            return;
        }
        StringBuilder json = new StringBuilder();
        json.Append("{\n");
        json.Append("  \"schema\": 1,\n");
        json.Append("  \"kind\": \"sanity-ready\",\n");
        json.Append("  \"issue\": 298,\n");
        json.Append("  \"lane\": \"298-a1\",\n");
        json.Append("  \"status\": " + BossRestoreJson.Quote(markerStatus) + ",\n");
        json.Append("  \"suiteRunId\": " + BossRestoreJson.Quote(sanityRunId) + ",\n");
        json.Append("  \"pid\": " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + ",\n");
        json.Append("  \"role\": " + BossRestoreJson.Quote(role) + ",\n");
        json.Append("  \"mode\": \"sanity\",\n");
        json.Append("  \"root\": " + BossRestoreJson.Quote(rootPath) + ",\n");
        json.Append("  \"output\": " + BossRestoreJson.Quote(outputPath) + ",\n");
        json.Append("  \"bepInExRoot\": " + BossRestoreJson.Quote(Paths.BepInExRootPath) + ",\n");
        json.Append("  \"fixtureSha256\": " + BossRestoreJson.Quote(fixtureSha256) + ",\n");
        json.Append("  \"candidateSha256\": " + BossRestoreJson.Quote(candidateSha256) + ",\n");
        json.Append("  \"deployedSha256\": " + BossRestoreJson.Quote(deployedSha256) + ",\n");
        json.Append("  \"gameManagerReady\": " + (gameManagerReady ? "true" : "false") + ",\n");
        json.Append("  \"catalogChars\": " + (catalogRaw == null ? "null" : catalogRaw.Length.ToString(CultureInfo.InvariantCulture)) + ",\n");
        json.Append("  \"frame\": " + Time.frameCount.ToString(CultureInfo.InvariantCulture) + ",\n");
        json.Append("  \"utc\": " + BossRestoreJson.Quote(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)) + ",\n");
        json.Append("  \"argv\": [");
        int argumentCount = launchArgv == null ? 0 : launchArgv.Length;
        for (int index = 0; index < argumentCount; index++)
        {
            if (index > 0) { json.Append(", "); }
            json.Append(BossRestoreJson.Quote(launchArgv[index]));
        }
        json.Append("]\n}\n");
        Directory.CreateDirectory(outputPath);
        string path = Path.Combine(outputPath, "sanity-ready-" + role + ".json");
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, json.ToString(), new UTF8Encoding(false));
        if (File.Exists(path)) { File.Delete(path); }
        File.Move(temporary, path);
    }

    // Makes the offline-unverifiable part explicit: does Unity 2017.4 JsonUtility reproduce the
    // first window's List<BossRestoreCaseV1> loss, and does it write the shared SuiteReceiptV1 list?
    private void ProbeJsonUtility()
    {
        StringBuilder report = new StringBuilder();
        try
        {
            int catalogFileCases = -1;
            if (!String.IsNullOrEmpty(catalogRaw))
            {
                try
                {
                    BossRestoreCaseCatalogV1 unityCatalog = JsonUtility.FromJson<BossRestoreCaseCatalogV1>(catalogRaw);
                    catalogFileCases = unityCatalog == null || unityCatalog.cases == null ? -1 : unityCatalog.cases.Count;
                }
                catch (Exception error)
                {
                    report.Append("catalogFileError=" + BossRestoreJson.Quote(error.Message) + "\n");
                }
            }
            BossRestoreCaseCatalogV1 built = new BossRestoreCaseCatalogV1();
            for (int index = 0; index < 3; index++)
            {
                BossRestoreCaseV1 row = new BossRestoreCaseV1();
                row.id = "probe-" + index.ToString(CultureInfo.InvariantCulture);
                row.skipPath = index == 0 ? "off" : (index == 1 ? "on" : "mid");
                built.cases.Add(row);
            }
            string builtJson = JsonUtility.ToJson(built, false);
            int builtRoundTrip = -1;
            try
            {
                BossRestoreCaseCatalogV1 reparsed = BossRestoreJson.ParseCatalog(builtJson);
                builtRoundTrip = reparsed.cases.Count;
            }
            catch (Exception error)
            {
                report.Append("builtRoundTripError=" + BossRestoreJson.Quote(error.Message) + "\n");
            }
            SuiteReceiptV1 suite = new SuiteReceiptV1();
            suite.schema = 1;
            suite.issue = 298;
            suite.lane = IssuedLane;
            suite.suiteRunId = sanityRunId;
            suite.status = "PROBE";
            SuiteCaseV1 entry = new SuiteCaseV1();
            entry.caseId = "probe-case";
            entry.action = "rewind";
            entry.repeatIndex = 0;
            entry.status = "PROBE";
            suite.cases.Add(entry);
            string suiteJson = JsonUtility.ToJson(suite, false);
            int suiteCasesWritten = -1;
            try
            {
                BossRestoreJsonNode suiteNode = BossRestoreJson.Parse(suiteJson);
                BossRestoreJsonNode casesNode = suiteNode.Get("cases");
                suiteCasesWritten = casesNode == null || casesNode.Items == null ? -1 : casesNode.Items.Count;
            }
            catch (Exception error)
            {
                report.Append("suiteProbeError=" + BossRestoreJson.Quote(error.Message) + "\n");
            }
            string line = "jsonutil-probe catalogFileCases=" + catalogFileCases.ToString(CultureInfo.InvariantCulture)
                + " builtCases=" + built.cases.Count.ToString(CultureInfo.InvariantCulture)
                + " builtToJsonChars=" + (builtJson == null ? 0 : builtJson.Length).ToString(CultureInfo.InvariantCulture)
                + " builtRoundTripCases=" + builtRoundTrip.ToString(CultureInfo.InvariantCulture)
                + " suiteCasesWritten=" + suiteCasesWritten.ToString(CultureInfo.InvariantCulture);
            Logger.LogInfo(line);
            report.Append(line + "\n");
        }
        catch (Exception error)
        {
            report.Append("probeError=" + BossRestoreJson.Quote(error.Message) + "\n");
        }
        try
        {
            Directory.CreateDirectory(outputPath);
            File.WriteAllText(Path.Combine(outputPath, "jsonutil-probe.txt"), report.ToString(), new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            Logger.LogError("jsonutil-probe write failed: " + error.Message);
        }
    }

    private IEnumerator SanityQuit()
    {
        float started = Time.realtimeSinceStartup;
        float deadline = started + 300f;
        float nextLog = started;
        bool ready = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                ready = GameManager.HasInstance && GameManager.Instance != null;
            }
            catch (Exception)
            {
                ready = false;
            }
            if (Time.realtimeSinceStartup >= nextLog)
            {
                nextLog = Time.realtimeSinceStartup + 5f;
                Logger.LogInfo("wait sanity-game-manager "
                    + (Time.realtimeSinceStartup - started).ToString("0.0", CultureInfo.InvariantCulture) + "s "
                    + DiagnosticsLine());
            }
            if (ready)
            {
                break;
            }
            yield return null;
        }
        if (!ready)
        {
            Logger.LogError("wait sanity-game-manager TIMEOUT " + DiagnosticsLine());
        }
        ProbeJsonUtility();
        WriteSanityMarker(ready ? "READY_QUIT" : "READY_TIMEOUT", ready);
        Logger.LogInfo("boss-room-restore sanity quit ready=" + BoolText(ready) + " " + DiagnosticsLine());
        yield return new WaitForSecondsRealtime(0.5f);
        Application.Quit();
    }

    private void Update()
    {
        if (finished || exiting || sanityMode || companionMode)
        {
            return;
        }
        if (Time.realtimeSinceStartup >= nextHeartbeat)
        {
            nextHeartbeat = Time.realtimeSinceStartup + 10f;
            Logger.LogInfo("heartbeat suite=" + suiteRunId + " status=" + status + " cases=" + suiteCases.Count
                + " frame=" + Time.frameCount + " " + DiagnosticsLine());
        }
        if (suiteStartedUtc == DateTime.MinValue)
        {
            // No suite deadline before the run actually started; never fabricate a huge elapsed.
            return;
        }
        double elapsed = (DateTime.UtcNow - suiteStartedUtc).TotalSeconds;
        if (BossRestoreClock.Exceeded(elapsed, timeoutSeconds))
        {
            Fail("INVALID(harness-truncated):suite wall clock exceeded " + timeoutSeconds.ToString("0", CultureInfo.InvariantCulture) + "s elapsed=" + elapsed.ToString("0.00", CultureInfo.InvariantCulture) + "s " + DiagnosticsLine());
        }
    }

    private void WriteSuite(string suiteStatus)
    {
        SuiteReceiptV1 suite = new SuiteReceiptV1();
        suite.schema = 1;
        suite.lane = IssuedLane;
        suite.issue = 298;
        suite.suiteRunId = suiteRunId;
        suite.status = suiteStatus;
        suite.error = errorText;
        suite.argv = launchArgv;
        suite.mode = "native";
        suite.roleMode = "actor";
        suite.roleA = "A";
        suite.roleB = null;
        suite.cameraView = "room";
        suite.candidateSha256 = candidateSha256;
        suite.fixtureSha256 = fixtureSha256;
        suite.deployedSha256 = deployedSha256;
        suite.launchStartUtc = launchStartUtc.ToString("o", CultureInfo.InvariantCulture);
        suite.launchEndUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        suite.launchSeconds = (float)(DateTime.UtcNow - launchStartUtc).TotalSeconds;
        suite.wallClockSeconds = (float)(DateTime.UtcNow - suiteStartedUtc).TotalSeconds;
        suite.windowStartFrame = windowStartFrame;
        suite.windowEndFrame = Time.frameCount;
        suite.windowFrames = Mathf.Max(1, suite.windowEndFrame - suite.windowStartFrame);
        suite.repeatsRequested = repeatsRequested;
        suite.observeFrames = observeFramesTotal;
        suite.inputRestored = "NA";
        suite.inputRestoredNote = InputRestoredNote;
        suite.nativeUnityExecution = true;
        suite.productAcceptance = false;
        suite.externalMonitoring = BuildExternalMonitoring();
        for (int index = 0; index < suiteCases.Count; index++)
        {
            suite.cases.Add(suiteCases[index]);
        }
        for (int index = 0; index < globalUncovered.Count; index++)
        {
            suite.uncovered.Add(globalUncovered[index]);
        }
        string suiteJson = BossRestoreJsonWriter.Serialize(suite);
        string suitePath = Path.Combine(outputPath, "suite-result.json");
        WriteJsonAtomic(suitePath, suiteJson);
        bool suiteRequiresCases = suiteStatus.StartsWith("SNAPSHOT_OBSERVED", StringComparison.Ordinal);
        VerifyListRoundTrip("suite-cases", suitePath, suiteJson, "cases", suite.cases.Count, suiteRequiresCases);
        VerifyListRoundTrip("suite-uncovered", suitePath, suiteJson, "uncovered", suite.uncovered.Count, false);
    }

    private SuiteCaseV1 SuiteEntry(SnapshotReceiptV1 receipt, string caseId, int repeatIndex, string receiptPath)
    {
        SuiteCaseV1 entry = new SuiteCaseV1();
        entry.caseId = caseId;
        entry.action = receipt.action;
        entry.repeatIndex = repeatIndex;
        entry.status = receipt.status;
        entry.receiptPath = RelativeToOutput(receiptPath);
        entry.receiptSha256 = Sha256File(receiptPath);
        entry.snapshotCount = receipt.snapshots.Count;
        entry.diffCount = receipt.diffs.Count;
        int unequal = 0;
        for (int index = 0; index < receipt.diffs.Count; index++)
        {
            if (!receipt.diffs[index].equal)
            {
                unequal++;
            }
        }
        entry.unequalDiffs = unequal;
        entry.uncoveredCount = receipt.uncovered.Count;
        return entry;
    }

    // Lead rule (2026-10-24): a native receipt whose list should be non-empty must prove
    // write N -> read N from the written file. JsonUtility drops List<T> silently in both
    // directions in this Unity build, so every receipt goes through the managed writer.
    private void VerifyListRoundTrip(string kind, string path, string json, string listField, int writeCount, bool requireNonEmpty)
    {
        int readCount = -1;
        try
        {
            BossRestoreJsonNode root = BossRestoreJson.Parse(json);
            BossRestoreJsonNode list = root.Get(listField);
            readCount = list == null || list.Items == null ? 0 : list.Items.Count;
        }
        catch (Exception error)
        {
            receiptIntegrity.Add(IntegrityRow(kind, path, writeCount, -1, false));
            WriteReceiptIntegrity();
            throw new InvalidOperationException("INVALID(fixture:list-roundtrip): " + kind
                + " parse failed " + error.Message);
        }
        bool passed = readCount == writeCount && (!requireNonEmpty || writeCount > 0);
        receiptIntegrity.Add(IntegrityRow(kind, path, writeCount, readCount, passed));
        WriteReceiptIntegrity();
        if (requireNonEmpty && writeCount <= 0)
        {
            throw new InvalidOperationException("INVALID(fixture:empty-list): " + kind + " expected a non-empty list");
        }
        if (readCount != writeCount)
        {
            throw new InvalidOperationException("INVALID(fixture:list-roundtrip): " + kind
                + " write=" + writeCount.ToString(CultureInfo.InvariantCulture)
                + " read=" + readCount.ToString(CultureInfo.InvariantCulture));
        }
    }

    private BossRestoreIntegrityV1 IntegrityRow(string kind, string path, int writeCount, int readCount, bool passed)
    {
        BossRestoreIntegrityV1 row = new BossRestoreIntegrityV1();
        row.kind = kind;
        try { row.path = RelativeToOutput(path); } catch (Exception) { row.path = path; }
        row.serializer = "managed:BossRestoreJsonWriter.reader=BossRestoreJson";
        row.writeCount = writeCount;
        row.readCount = readCount;
        row.passed = passed;
        return row;
    }

    private void WriteReceiptIntegrity()
    {
        try
        {
            WriteJsonAtomic(Path.Combine(outputPath, "receipt-integrity.json"), BossRestoreJsonWriter.Serialize(receiptIntegrity));
        }
        catch (Exception error)
        {
            Logger.LogError("receipt-integrity write failed: " + error.Message);
        }
    }

    private string WriteReceipt(SnapshotReceiptV1 receipt, string caseId, int repeatIndex)
    {
        string directory = Path.Combine(outputPath, "cycles");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "cycle-" + caseId + "-"
            + repeatIndex.ToString(CultureInfo.InvariantCulture) + ".json");
        string receiptJson = BossRestoreJsonWriter.Serialize(receipt);
        WriteJsonAtomic(path, receiptJson);
        VerifyListRoundTrip("cycle-snapshots", path, receiptJson, "snapshots", receipt.snapshots.Count, true);
        VerifyListRoundTrip("cycle-diffs", path, receiptJson, "diffs", receipt.diffs.Count, true);
        return path;
    }

    private void Finish(string finalStatus)
    {
        if (finished)
        {
            return;
        }
        finished = true;
        status = finalStatus;
        WriteReceiptIntegrity();
        WriteDone(finalStatus);
        Logger.LogInfo("boss-room-restore finish " + finalStatus + " suite=" + suiteRunId + " cycles=" + suiteCases.Count);
        exiting = true;
        StartCoroutine(QuitSoon());
    }

    private void Fail(string failureStatus)
    {
        if (finished)
        {
            return;
        }
        finished = true;
        status = failureStatus;
        errorText = failureStatus;
        try
        {
            WriteError(failureStatus);
            WriteDone(failureStatus);
            // The companion peer never writes product receipts (v1 contract: roleA=A, roleB=null).
            if (!companionMode)
            {
                WriteSuite(failureStatus);
                WriteReceiptIntegrity();
            }
        }
        catch (Exception error)
        {
            Logger.LogError("boss-room-restore fail write: " + error);
        }
        Logger.LogError("boss-room-restore failed: " + failureStatus);
        exiting = true;
        StartCoroutine(QuitSoon());
    }

    private IEnumerator QuitSoon()
    {
        yield return new WaitForSecondsRealtime(1f);
        Application.Quit();
    }

    private void WriteDone(string finalStatus)
    {
        Directory.CreateDirectory(outputPath);
        File.WriteAllText(Path.Combine(outputPath, "done.txt"), finalStatus + "\n", new UTF8Encoding(false));
    }

    private void WriteError(string text)
    {
        Directory.CreateDirectory(outputPath);
        File.WriteAllText(Path.Combine(outputPath, "fixture-error.txt"), text + "\n", new UTF8Encoding(false));
    }

    private void WriteJsonAtomic(string path, string json)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, json + "\n", new UTF8Encoding(false));
        if (File.Exists(path))
        {
            File.Delete(path);
        }
        File.Move(temporary, path);
    }

    private string RelativeToOutput(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.StartsWith(outputPath, StringComparison.OrdinalIgnoreCase))
        {
            return full.Substring(outputPath.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace(Path.DirectorySeparatorChar, '/');
        }
        return full.Replace(Path.DirectorySeparatorChar, '/');
    }

    private bool CaseSelected(string caseId)
    {
        if (String.IsNullOrEmpty(caseFilter) || caseFilter == "all")
        {
            return true;
        }
        string[] parts = caseFilter.Split(',');
        for (int index = 0; index < parts.Length; index++)
        {
            if (String.Equals(parts[index].Trim(), caseId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private float ReadCameraZoom()
    {
        try
        {
            Camera camera = Camera.main;
            if (camera != null)
            {
                return camera.orthographicSize;
            }
        }
        catch (Exception)
        {
        }
        return 0f;
    }

    private string ReadIdentityFile(string fileName)
    {
        string path = Path.Combine(rootPath, fileName);
        if (!File.Exists(path))
        {
            return null;
        }
        return ReadIdentity(File.ReadAllText(path).Trim());
    }

    private static string ReadIdentity(string value)
    {
        if (String.IsNullOrEmpty(value))
        {
            return null;
        }
        string trimmed = value.Trim().ToUpperInvariant();
        if (trimmed.Length != 64)
        {
            return null;
        }
        for (int index = 0; index < trimmed.Length; index++)
        {
            char character = trimmed[index];
            bool hex = (character >= '0' && character <= '9') || (character >= 'A' && character <= 'F');
            if (!hex)
            {
                return null;
            }
        }
        return trimmed;
    }

    private static string Arg(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int index = 0; index < args.Length - 1; index++)
        {
            if (String.Equals(args[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }
        return null;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static string Sha256Text(string text)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text == null ? String.Empty : text));
            StringBuilder builder = new StringBuilder(hash.Length * 2);
            for (int index = 0; index < hash.Length; index++)
            {
                builder.Append(hash[index].ToString("X2", CultureInfo.InvariantCulture));
            }
            return builder.ToString();
        }
    }

    private static string HeadOf(string text, int maximum)
    {
        if (text == null)
        {
            return "null";
        }
        string flat = text.Replace("\r", " ").Replace("\n", " ");
        return flat.Length <= maximum ? flat : flat.Substring(0, maximum);
    }

    private static string Sha256File(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int index = 0; index < hash.Length; index++)
                {
                    builder.Append(hash[index].ToString("X2", CultureInfo.InvariantCulture));
                }
                return builder.ToString();
            }
        }
    }
}
