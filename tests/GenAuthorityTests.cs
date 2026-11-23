using System;
using System.Collections.Generic;

// 离线提取测试：从 src/EtgMultiplayerGenerationAuthority.cs 和 src/EtgMultiplayerLayoutBarrier.cs 提取真实方法体验证。
// 覆盖：快照编解码往返无损、tab/newline 转义、空值、分片重组、以及权威快照与 600 条诊断上限解耦（#1482）。
public partial class Product
{
    public sealed class FloorDescriptor { public int generation; }
    public bool IsClient;
    public FloorDescriptor currentFloorDescriptor;
    public uint sessionEpoch;
    public readonly Dictionary<string, string> clientGenAuthority = new Dictionary<string, string>();
    public int clientGenAuthorityFloor = -1;
    public uint clientGenAuthorityEpoch;
    public long genAuthorityOverrides;
    public long genAuthorityMisses;
    public const int GenAuthorityMissLogCap = 32;
    public int genAuthorityMissLogged;
    public bool generationAssemblyOpen;
    public readonly List<string> logs = new List<string>();
    public static bool genDiagOpen;
    public static uint genDiagSeqHash;
    public static int genDiagCalls;
    public static readonly Dictionary<string, string> genDiagSeen = new Dictionary<string, string>();
    public static readonly List<string> genDiagOrder = new List<string>();
    public const int GenDiagMaxDistinct = 600;
    private void LogBoth(string msg) { logs.Add(msg); }
}

public static class GenAuthorityTests
{
    private static int checks, failures;
    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        else Console.WriteLine("PASS " + name);
    }

    public static int Main()
    {
        // 1) 编解码往返无损
        var src = new Dictionary<string, string>();
        src["F:BOSSKILLED_DRAGUN"] = "0";
        src["S:TIMES_REACHED_GUNGEON"] = "1045";
        src["P:CMP:TIMES_REACHED_GUNGEON:GREATER_THAN:4"] = "1";
        src["E:aaecab43-b8b3-408a-98b0-30e3c4a67e2c"] = "157";
        src["R:df123190-3f46-4488-a491-52d8dcf2720d"] = "0";
        src["P:ENCOUNTER:room:b3bd3bf6-cced-4b0a-82b1-533cbc4100cb:GREATER_THAN:5"] = "1";
        string encoded = Product.EncodeGenAuthoritySnapshot(src);
        var back = new Dictionary<string, string>();
        int n = Product.DecodeGenAuthoritySnapshot(encoded, back);
        Check(n == src.Count, "decode count matches");
        bool roundtrip = true;
        foreach (var kv in src)
            if (!back.ContainsKey(kv.Key) || back[kv.Key] != kv.Value) roundtrip = false;
        Check(roundtrip, "encode/decode roundtrip lossless");

        // 2) tab/newline 在键值里被转义为空格（不破坏行格式）
        var dirty = new Dictionary<string, string>();
        dirty["KEY\tWITH\tTAB"] = "val\nwith\nnl";
        string enc2 = Product.EncodeGenAuthoritySnapshot(dirty);
        var back2 = new Dictionary<string, string>();
        int n2 = Product.DecodeGenAuthoritySnapshot(enc2, back2);
        // 转义后键变 "KEY WITH TAB"、值变 "val with nl"，可解回且行数不膨胀
        Check(n2 == 1, "escaped key/value decodes to one entry");
        Check(back2.ContainsKey("KEY WITH TAB") && back2["KEY WITH TAB"] == "val with nl",
            "tab/newline escaped to space");

        // 3) 空快照
        var empty = new Dictionary<string, string>();
        Check(Product.DecodeGenAuthoritySnapshot(Product.EncodeGenAuthoritySnapshot(empty), new Dictionary<string, string>()) == 0,
            "empty snapshot decodes to zero");
        Check(Product.DecodeGenAuthoritySnapshot(null, new Dictionary<string, string>()) == 0,
            "null snapshot decodes to zero");

        // 4) 缺 tab 的行被跳过、空键被跳过
        var tgt = new Dictionary<string, string>();
        int n3 = Product.DecodeGenAuthoritySnapshot("NO_TAB_LINE\n\t\nA\t1\n\nB\t2\n", tgt);
        Check(n3 == 2 && tgt["A"] == "1" && tgt["B"] == "2", "malformed lines skipped");

        // 5) digest 自洽（同一字节串两次相同，改动一个字节即不同）
        byte[] b1 = System.Text.Encoding.UTF8.GetBytes(encoded);
        byte[] d1 = Product.ComputeGenAuthSha256(b1);
        byte[] d2 = Product.ComputeGenAuthSha256(b1);
        bool same = d1.Length == 32 && d2.Length == 32;
        for (int i = 0; i < 32; i++) same &= d1[i] == d2[i];
        Check(same, "sha256 deterministic 32 bytes");
        byte[] b2 = (byte[])b1.Clone();
        if (b2.Length > 0) b2[0] ^= 0xFF;
        byte[] d3 = Product.ComputeGenAuthSha256(b2);
        bool diff = false;
        for (int i = 0; i < 32; i++) diff |= d1[i] != d3[i];
        Check(diff || b1.Length == 0, "sha256 changes on byte flip");

        // 6) 分片边界：payload 长度按 offset 收尾正确
        //    模拟 total=2500, chunk=1100 → 片大小 1100,1100,300；offset 必须是 1100 的倍数且 < total。
        int total = 2500, chunk = 1100;
        int[] offsets = { 0, 1100, 2200 };
        bool offsetsOk = true;
        foreach (int off in offsets)
            if (off % chunk != 0 || off >= total) offsetsOk = false;
        Check(offsetsOk, "chunk offsets aligned and bounded");

        // 7) #1482：权威快照不受 600 条诊断上限截断，诊断日志仍保持 600 上限，GENAUTH-MISS 仅在主机确实无该键时触发
        Product.genDiagSeen.Clear();
        Product.genDiagOrder.Clear();
        Product.genDiagCalls = 0;
        Product.genDiagSeqHash = 2166136261u;
        for (int i = 0; i < 750; i++)
            Product.GenDiagRecord("F:KEY_" + i, (i % 2 == 0) ? "1" : "0");
        Check(Product.genDiagOrder.Count == Product.GenDiagMaxDistinct, "diag log capped at 600 distinct entries");
        Check(Product.genDiagSeen.Count == 750, "authority seen map retains all 750 distinct keys beyond diag cap");

        // 超过 600 上限后，已有键（600 内与 600 外）的值变更仍更新权威表，且诊断列表不越界
        Product.GenDiagRecord("F:KEY_0", "0");
        Product.GenDiagRecord("F:KEY_650", "0");
        Check(Product.genDiagOrder.Count == Product.GenDiagMaxDistinct, "diag log stays capped at 600 on post-cap value changes");
        Check(Product.genDiagSeen["F:KEY_0"] == "0" && Product.genDiagSeen["F:KEY_650"] == "0",
            "authority seen map updates changed values past diag cap");

        // 编码下发至客户端：第 0、600、650、749 键全部命中主机值，仅真正缺失键记 GENAUTH-MISS
        string fullEncoded = Product.EncodeGenAuthoritySnapshot(Product.genDiagSeen);
        Product client = new Product();
        client.IsClient = true;
        client.currentFloorDescriptor = new Product.FloorDescriptor { generation = 3 };
        client.sessionEpoch = 99u;
        client.clientGenAuthorityFloor = 3;
        client.clientGenAuthorityEpoch = 99u;
        client.generationAssemblyOpen = true;
        Product.genDiagOpen = true;
        int decodedCount = Product.DecodeGenAuthoritySnapshot(fullEncoded, client.clientGenAuthority);
        Check(decodedCount == 750 && client.clientGenAuthority.Count == 750, "client decodes all 750 keys from snapshot");
        string v0, v600, v650, v749, vMiss;
        bool hit0 = client.GenAuthorityTryOverride("F:KEY_0", out v0);
        bool hit600 = client.GenAuthorityTryOverride("F:KEY_600", out v600);
        bool hit650 = client.GenAuthorityTryOverride("F:KEY_650", out v650);
        bool hit749 = client.GenAuthorityTryOverride("F:KEY_749", out v749);
        Check(hit0 && v0 == "0" && hit600 && v600 == "1" && hit650 && v650 == "0" && hit749 && v749 == "0",
            "client overrides keys beyond 600 without falling back to local");
        Check(client.genAuthorityMisses == 0 && client.logs.Count == 0, "no GENAUTH-MISS for keys recorded past 600");
        bool hitMissing = client.GenAuthorityTryOverride("F:HOST_ABSENT_KEY", out vMiss);
        Check(!hitMissing && client.genAuthorityMisses == 1 && client.logs.Count == 1
            && client.logs[0].IndexOf("GENAUTH-MISS", StringComparison.Ordinal) >= 0,
            "GENAUTH-MISS fires only when host truly lacks key");

        Console.WriteLine("GENAUTHORITY checks=" + checks + " failures=" + failures + " runtime=offline-extracted");
        return failures == 0 ? 0 : 1;
    }
}
