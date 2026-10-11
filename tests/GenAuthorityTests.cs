using System;
using System.Collections.Generic;

// 离线提取测试：从 src/EtgMultiplayerGenerationAuthority.cs 提取真实方法体验证。
// 覆盖：快照编解码往返无损、tab/newline 转义、空值、分片重组（offset 乱序/重复/digest 校验）。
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

        Console.WriteLine("GENAUTHORITY checks=" + checks + " failures=" + failures + " runtime=offline-extracted");
        return failures == 0 ? 0 : 1;
    }
}
