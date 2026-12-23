// etg-test-lab/offline/Gameplay/ModInstrumentationTests.cs
// #302 Phase 0 离线夹具：计数器/嵌套/线程门/分段/stride/fail-closed/异常关闭/TSV schema + 微基准。
// 与 etg-test-lab/offline/Networking/RealPlayModInstrumentation.cs 同一次 csc 编译；stub 类型只用于离线，不引用 Unity/产品。
// 口径：build/lane-stutter/PLAN-MOD-INSTR-PHASE0.md §6.1-§6.8、§6.10。
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using ModInstrStub;

namespace ModInstrStub
{
    public enum SendResult { Sent = 0, Dropped = 1 }

    public struct PeerHandle { public int id; }

    // 正常路径：SendTo 包 TrySendTo；PumpReceive 内也可能发送（recv 嵌套 send）。
    public sealed class NestedPlugin
    {
        private SendResult SendTo(byte[] pkt, PeerHandle to) { return TrySendTo(pkt, to); }
        private SendResult TrySendTo(byte[] pkt, PeerHandle to) { return SendResult.Sent; }
        private void PumpReceive() { SendTo(new byte[0], new PeerHandle()); }
    }

    // 直调 TrySendTo 用。
    public sealed class DirectPlugin
    {
        private SendResult SendTo(byte[] pkt, PeerHandle to) { return SendResult.Sent; }
        private SendResult TrySendTo(byte[] pkt, PeerHandle to) { return SendResult.Sent; }
        private void PumpReceive() { }
    }

    // 缺 PumpReceive：fail-closed 负控。
    public sealed class MissingPlugin
    {
        private SendResult SendTo(byte[] pkt, PeerHandle to) { return SendResult.Sent; }
        private SendResult TrySendTo(byte[] pkt, PeerHandle to) { return SendResult.Sent; }
    }
}

namespace ModInstrStubA
{
    public enum SendResult { Sent = 0 }
    public struct PeerHandle { public int id; }
}

namespace ModInstrStubB
{
    public enum SendResult { Sent = 0 }
    public struct PeerHandle { public int id; }
}

namespace ModInstrStubAmbiguous
{
    // 两个 SendTo 结构上都匹配 (byte[], *PeerHandle) -> *SendResult：必须 fail-closed(ambiguous)。
    public sealed class AmbiguousPlugin
    {
        private ModInstrStubA.SendResult SendTo(byte[] pkt, ModInstrStubA.PeerHandle to) { return ModInstrStubA.SendResult.Sent; }
        private ModInstrStubB.SendResult SendTo(byte[] pkt, ModInstrStubB.PeerHandle to) { return ModInstrStubB.SendResult.Sent; }
        private ModInstrStubA.SendResult TrySendTo(byte[] pkt, ModInstrStubA.PeerHandle to) { return ModInstrStubA.SendResult.Sent; }
        private void PumpReceive() { }
    }
}

public static class ModInstrumentationTests
{
    private static int passed;
    private static int failed;
    private static string workRoot;

    public static int Main(string[] args)
    {
        if (args != null && args.Length > 0 && string.Equals(args[0], "bench", StringComparison.Ordinal))
            return RunBench();
        workRoot = args != null && args.Length > 0 && !string.IsNullOrEmpty(args[0])
            ? Path.GetFullPath(args[0])
            : Path.Combine(Path.GetTempPath(), "mod-instr-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workRoot);
        RunCase("counter-nesting", CounterNesting);
        RunCase("direct-trysend", DirectTrySend);
        RunCase("thread-gate", ThreadGate);
        RunCase("segments", Segments);
        RunCase("segments-loading-clock", SegmentsLoadingClock);
        RunCase("stride", StrideSampling);
        RunCase("fail-closed-missing", FailClosedMissing);
        RunCase("fail-closed-ambiguous", FailClosedAmbiguous);
        RunCase("exception-autoclose", ExceptionAutoClose);
        RunCase("tsv-schema", TsvSchema);
        RunCase("env-default-off", EnvDefaultOff);
        RunCase("env-role-mismatch", EnvRoleMismatch);
        RunCase("env-invalid", EnvInvalid);
        Console.WriteLine("MOD-INSTR-TESTS cases=" + (passed + failed) + " failures=" + failed);
        return failed == 0 ? 0 : 1;
    }

    private static void RunCase(string name, Func<bool> body)
    {
        RealPlayModInstrumentation.TestReset();
        string directory = Path.Combine(workRoot, name);
        try
        {
            Directory.CreateDirectory(directory);
            bool ok = body();
            if (ok)
            {
                passed++;
                Console.WriteLine("PASS " + name);
            }
            else
            {
                failed++;
                Console.WriteLine("FAIL " + name);
            }
        }
        catch (Exception e)
        {
            failed++;
            Console.WriteLine("FAIL " + name + " exception=" + e.GetType().Name + ":" + e.Message);
        }
    }

    // ---------------------------------------------------------------- utilities

    private static bool Expect(bool condition, string message)
    {
        if (condition) return true;
        Console.WriteLine("  ASSERT " + message);
        return false;
    }

    private static object InvokePrivate(object instance, string name, object[] args)
    {
        MethodInfo method = instance.GetType().GetMethod(name,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (method == null) throw new InvalidOperationException("stub method missing: " + name);
        return method.Invoke(instance, args);
    }

    private static string ReadStatus(string directory)
    {
        string path = Path.Combine(directory, "mod-instr-status.json");
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    }

    private static string[] ReadLines(string path)
    {
        return File.ReadAllLines(path, Encoding.UTF8);
    }

    // ------------------------------------------------------- §6.1/§6.2/§6.3

    private static bool CounterNesting()
    {
        // 1) 纯合成 ticks：send 包 trySend。
        RealPlayModInstrumentation.TestBeginSynthetic();
        RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketSend, 0L);
        RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketTrySend, 100L);
        RealPlayModInstrumentation.TestExit(1000L);
        RealPlayModInstrumentation.TestExit(1100L);
        long sendSelf = RealPlayModInstrumentation.BucketSelfTicksForTest(RealPlayModInstrumentation.BucketSend);
        long trySelf = RealPlayModInstrumentation.BucketSelfTicksForTest(RealPlayModInstrumentation.BucketTrySend);
        long net = RealPlayModInstrumentation.NetTicksForTest;
        bool ok = Expect(sendSelf == 200L, "sendSelf=" + sendSelf + " want 200 (sendInclusive-tryInclusive)");
        ok &= Expect(trySelf == 0L, "trySendSelf=" + trySelf + " want 0 (nested, direct-call bucket only)");
        ok &= Expect(net == 1100L, "netTotal=" + net + " want 1100 (no double count)");
        ok &= Expect(RealPlayModInstrumentation.DirectTrySendForTest == 0, "nested trySend must not be direct");
        RealPlayModInstrumentation.TestReset();

        // 2) recv 内嵌 send：recvSelf = recvInclusive - sendInclusive；netTotal 不重复计。
        RealPlayModInstrumentation.TestBeginSynthetic();
        RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketRecv, 0L);
        RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketSend, 100L);
        RealPlayModInstrumentation.TestExit(400L);
        RealPlayModInstrumentation.TestExit(1000L);
        long recvSelf = RealPlayModInstrumentation.BucketSelfTicksForTest(RealPlayModInstrumentation.BucketRecv);
        ok &= Expect(recvSelf == 700L, "recvSelf=" + recvSelf + " want 700");
        ok &= Expect(RealPlayModInstrumentation.NetTicksForTest == 1000L, "netTotal nested recv=1000");
        RealPlayModInstrumentation.TestReset();

        // 3) 真实 Harmony 布线：stub SendTo 包 TrySendTo 被实际 patch 命中。
        string directory = Path.Combine(workRoot, "counter-nesting-wired");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(NestedPlugin), directory, 30, 1)) return false;
        if (!RealPlayModInstrumentation.TestActivatePatches()) return false;
        NestedPlugin plugin = new NestedPlugin();
        InvokePrivate(plugin, "SendTo", new object[] { new byte[0], new PeerHandle() });
        // stopwatch 分辨率可能与极短 stub 调用同 tick，故接线证据只看调用计数（self 由合成 ticks 用例断言）。
        ok &= Expect(RealPlayModInstrumentation.SendCallsForTest == 1L, "wired send calls=1, got "
            + RealPlayModInstrumentation.SendCallsForTest);
        ok &= Expect(RealPlayModInstrumentation.TrySendCallsForTest == 1L, "wired trySend calls=1, got "
            + RealPlayModInstrumentation.TrySendCallsForTest);
        ok &= Expect(RealPlayModInstrumentation.DirectTrySendForTest == 0, "wired nested trySend not direct");
        return ok;
    }

    private static bool DirectTrySend()
    {
        string directory = Path.Combine(workRoot, "direct-trysend");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(DirectPlugin), directory, 30, 1)) return false;
        if (!RealPlayModInstrumentation.TestActivatePatches()) return false;
        DirectPlugin plugin = new DirectPlugin();
        InvokePrivate(plugin, "TrySendTo", new object[] { new byte[0], new PeerHandle() });
        long self = RealPlayModInstrumentation.BucketSelfTicksForTest(RealPlayModInstrumentation.BucketTrySend);
        long net = RealPlayModInstrumentation.NetTicksForTest;
        bool ok = Expect(RealPlayModInstrumentation.TrySendCallsForTest == 1L, "direct trySend calls=1, got "
            + RealPlayModInstrumentation.TrySendCallsForTest);
        ok &= Expect(net == self, "netTotal==trySendSelf (" + net + " vs " + self + ")");
        ok &= Expect(RealPlayModInstrumentation.DirectTrySendForTest == 1, "directTrySend==1");
        // 合成负控：SendTo 包装时 direct 仍为 0。
        RealPlayModInstrumentation.TestReset();
        RealPlayModInstrumentation.TestBeginSynthetic();
        RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketSend, 0L);
        RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketTrySend, 10L);
        RealPlayModInstrumentation.TestExit(20L);
        RealPlayModInstrumentation.TestExit(30L);
        ok &= Expect(RealPlayModInstrumentation.DirectTrySendForTest == 0, "wrapped trySend not direct");
        return ok;
    }

    private static bool ThreadGate()
    {
        string directory = Path.Combine(workRoot, "thread-gate");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(DirectPlugin), directory, 30, 1)) return false;
        if (!RealPlayModInstrumentation.TestActivatePatches()) return false;
        long selfBefore = RealPlayModInstrumentation.BucketSelfTicksForTest(RealPlayModInstrumentation.BucketSend);
        long netBefore = RealPlayModInstrumentation.NetTicksForTest;
        Thread thread = new Thread(delegate()
        {
            DirectPlugin plugin = new DirectPlugin();
            InvokePrivate(plugin, "SendTo", new object[] { new byte[0], new PeerHandle() });
        });
        thread.Start();
        thread.Join();
        long selfAfter = RealPlayModInstrumentation.BucketSelfTicksForTest(RealPlayModInstrumentation.BucketSend);
        long netAfter = RealPlayModInstrumentation.NetTicksForTest;
        return Expect(RealPlayModInstrumentation.OffThreadForTest == 1, "offThreadCalls==1, got " + RealPlayModInstrumentation.OffThreadForTest)
            && Expect(selfAfter == selfBefore, "off-thread sample must not pollute sendSelf")
            && Expect(netAfter == netBefore, "off-thread sample must not pollute netTotal");
    }

    // ------------------------------------------------------------- §6.4/§6.5

    private static bool Segments()
    {
        string directory = Path.Combine(workRoot, "segments");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(DirectPlugin), directory, 30, 1)) return false;
        bool ok = true;
        // 首帧只做 anchor：activeSeconds 在第二帧起累计，故 30s 实际秒 = active 29（off），
        // 31s 实际秒 = active 30.0 触发 ON。段判定本身按 activeSeconds（计划 §3.2/§6.4）。
        for (int second = 1; second <= 60; second++)
        {
            RealPlayModInstrumentation.Tick(second, (float)second, true);
            if (second == 30)
                ok &= Expect(!RealPlayModInstrumentation.OnForTest && RealPlayModInstrumentation.SegmentIndexForTest == 0,
                    "active=29 off/segment0, got on=" + RealPlayModInstrumentation.OnForTest);
            if (second == 31)
                ok &= Expect(RealPlayModInstrumentation.OnForTest && RealPlayModInstrumentation.SegmentIndexForTest == 1,
                    "active=30 on/segment1, got on=" + RealPlayModInstrumentation.OnForTest);
            if (second == 60)
                ok &= Expect(RealPlayModInstrumentation.OnForTest && RealPlayModInstrumentation.SegmentIndexForTest == 1,
                    "active=59 still on, got on=" + RealPlayModInstrumentation.OnForTest);
        }
        RealPlayModInstrumentation.Tick(61, 61f, true);
        ok &= Expect(!RealPlayModInstrumentation.OnForTest && RealPlayModInstrumentation.SegmentIndexForTest == 2,
            "active=60 off/segment2, got on=" + RealPlayModInstrumentation.OnForTest);
        ok &= Expect(RealPlayModInstrumentation.RowsForTest == 61, "61 rows, got " + RealPlayModInstrumentation.RowsForTest);
        ok &= Expect(RealPlayModInstrumentation.BoundaryFramesForTest == 2, "2 boundary frames, got "
            + RealPlayModInstrumentation.BoundaryFramesForTest);
        RealPlayModInstrumentation.Close("test");
        string status = ReadStatus(directory);
        ok &= Expect(status != null && status.Contains("\"status\":\"COLLECTED\""), "status COLLECTED");
        ok &= Expect(status != null && status.Contains("\"boundaryFrames\":2"), "status boundaryFrames=2");
        ok &= Expect(status != null && status.Contains("\"state\":\"on\""), "status records on segment");
        ok &= Expect(status != null && status.Contains("\"samplingRate\":1.000"), "status samplingRate 1.0");
        return ok;
    }

    private static bool SegmentsLoadingClock()
    {
        string directory = Path.Combine(workRoot, "segments-loading-clock");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(DirectPlugin), directory, 30, 1)) return false;
        bool ok = true;
        for (int second = 1; second <= 5; second++)
            RealPlayModInstrumentation.Tick(second, (float)second, true);
        // loading 帧：不计入 activeSeconds；下一帧也不跨 loading 补记。
        RealPlayModInstrumentation.Tick(6, 100f, false);
        RealPlayModInstrumentation.Tick(7, 101f, true);
        ok &= Expect(Math.Abs(RealPlayModInstrumentation.ActiveSecondsForTest - 4.0) < 0.001,
            "activeSeconds=" + RealPlayModInstrumentation.ActiveSecondsForTest + " want 4.0 (loading excluded)");
        ok &= Expect(!RealPlayModInstrumentation.OnForTest, "still off after loading");
        RealPlayModInstrumentation.Close("test");
        return ok;
    }

    private static bool StrideSampling()
    {
        string directory = Path.Combine(workRoot, "stride");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(DirectPlugin), directory, 120, 4)) return false;
        RealPlayModInstrumentation.TestSuspendSegments = true;
        if (!RealPlayModInstrumentation.TestActivatePatches()) return false;
        bool ok = true;
        for (int window = 0; window < 8; window++)
        {
            // 每个窗口一次直调 TrySendTo（synthetic span）。
            RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketSend, 0L);
            RealPlayModInstrumentation.TestExit(100L);
            RealPlayModInstrumentation.Tick(window + 1, (float)(window + 1), true);
        }
        RealPlayModInstrumentation.Close("test");
        string tsvPath = Path.Combine(directory, "mod-instr-frames.tsv");
        string[] lines = ReadLines(tsvPath);
        int sampledRows = 0;
        for (int i = 1; i < lines.Length; i++)
        {
            string[] fields = lines[i].Split('\t');
            if (fields.Length != 17) { ok = Expect(false, "stride row fields=" + fields.Length); continue; }
            if (fields[6] == "1") sampledRows++;
        }
        ok &= Expect(formatInt(sampledRows) == "2", "sampled rows=" + sampledRows + " want 2 of 8 (stride=4)");
        ok &= Expect(RealPlayModInstrumentation.SkippedForTest == 6L, "skippedCalls="
            + RealPlayModInstrumentation.SkippedForTest + " want 6");
        string status = ReadStatus(directory);
        ok &= Expect(status != null && status.Contains("\"samplingRate\":0.250"), "status samplingRate 0.25");
        ok &= Expect(status != null && status.Contains("\"skippedByStride\":6"), "status skippedByStride=6");
        return ok;
    }

    private static string formatInt(int value) { return value.ToString(CultureInfo.InvariantCulture); }

    // ----------------------------------------------------------- §6.6/§6.7

    private static bool FailClosedMissing()
    {
        string directory = Path.Combine(workRoot, "fail-closed-missing");
        Directory.CreateDirectory(directory);
        bool enabled = RealPlayModInstrumentation.TestEnableStub(typeof(MissingPlugin), directory, 30, 1);
        string status = ReadStatus(directory);
        string tsv = Path.Combine(directory, "mod-instr-frames.tsv");
        return Expect(!enabled, "missing target must fail closed")
            && Expect(!File.Exists(tsv), "no TSV writer on fail-closed")
            && Expect(status != null && status.Contains("\"statusText\":\"UNCOVERED(instrument-target-missing)\""),
                "statusText target-missing")
            && Expect(status != null && status.Contains("\"detail\":\"missing\""), "detail=missing")
            && Expect(status != null && status.Contains("\"found\":false"), "found=false");
    }

    private static bool FailClosedAmbiguous()
    {
        string directory = Path.Combine(workRoot, "fail-closed-ambiguous");
        Directory.CreateDirectory(directory);
        bool enabled = RealPlayModInstrumentation.TestEnableStub(typeof(ModInstrStubAmbiguous.AmbiguousPlugin), directory, 30, 1);
        string status = ReadStatus(directory);
        string tsv = Path.Combine(directory, "mod-instr-frames.tsv");
        return Expect(!enabled, "ambiguous target must fail closed")
            && Expect(!File.Exists(tsv), "no TSV writer on ambiguous")
            && Expect(status != null && status.Contains("\"detail\":\"ambiguous\""), "detail=ambiguous");
    }

    private static bool ExceptionAutoClose()
    {
        string directory = Path.Combine(workRoot, "exception-autoclose");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(DirectPlugin), directory, 30, 1)) return false;
        RealPlayModInstrumentation.TestSuspendSegments = true;
        if (!RealPlayModInstrumentation.TestActivatePatches()) return false;
        RealPlayModInstrumentation.TestThrowOnEnter = true;
        DirectPlugin plugin = new DirectPlugin();
        InvokePrivate(plugin, "SendTo", new object[] { new byte[0], new PeerHandle() });
        bool ok = Expect(RealPlayModInstrumentation.FaultCountForTest == 1, "fault count=1, got "
            + RealPlayModInstrumentation.FaultCountForTest);
        RealPlayModInstrumentation.Tick(1, 1f, true);
        string status = ReadStatus(directory);
        ok &= Expect(!RealPlayModInstrumentation.Installed, "auto-close clears Installed");
        ok &= Expect(!RealPlayModInstrumentation.OnForTest, "auto-close sets On=false");
        ok &= Expect(status != null && status.Contains("\"statusText\":\"UNCOVERED(instrument-exception)\""),
            "statusText instrument-exception");
        ok &= Expect(status != null && status.Contains("\"faults\":{\"count\":1"), "faults.count=1");
        ok &= Expect(status != null && status.Contains("\"closeReason\":\"fault-auto-close\""), "closeReason fault-auto-close");
        return ok;
    }

    // ---------------------------------------------------------------- §6.8

    private static bool TsvSchema()
    {
        string directory = Path.Combine(workRoot, "tsv-schema");
        Directory.CreateDirectory(directory);
        if (!RealPlayModInstrumentation.TestEnableStub(typeof(DirectPlugin), directory, 120, 1)) return false;
        RealPlayModInstrumentation.TestSuspendSegments = true;
        if (!RealPlayModInstrumentation.TestActivatePatches()) return false;
        RealPlayModInstrumentation.TestSetMaxRows(2);
        for (int window = 0; window < 3; window++)
        {
            RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketSend, 0L);
            RealPlayModInstrumentation.TestExit(100L);
            RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketRecv, 0L);
            RealPlayModInstrumentation.TestExit(250L);
            RealPlayModInstrumentation.Tick(window + 1, (float)(window + 1), true);
        }
        RealPlayModInstrumentation.Close("test");
        string tsvPath = Path.Combine(directory, "mod-instr-frames.tsv");
        string[] lines = ReadLines(tsvPath);
        bool ok = Expect(lines.Length == 3, "MaxRows=2 -> header+2 rows, got " + lines.Length);
        ok &= Expect(string.Equals(lines[0], RealPlayModInstrumentation.TsvHeaderForTest, StringComparison.Ordinal),
            "header exact 17 columns");
        ok &= Expect(lines[0].Split('\t').Length == 17, "header field count 17");
        if (lines.Length > 1) ok &= Expect(lines[1].Split('\t').Length == 17, "row field count 17");
        string[] row = lines.Length > 1 ? lines[1].Split('\t') : new string[0];
        if (row.Length == 17)
        {
            ok &= Expect(MatchesDecimal(row[1]), "seconds invariant 3dp: " + row[1]);
            ok &= Expect(MatchesDecimal(row[2]), "gameplaySeconds 3dp: " + row[2]);
            ok &= Expect(MatchesDecimal(row[8]), "sendSelfUs 3dp: " + row[8]);
            ok &= Expect(MatchesDecimal(row[12]), "recvSelfUs 3dp: " + row[12]);
            ok &= Expect(row[3] == "B", "role column B");
            ok &= Expect(row[13] == "0.000", "no nested send-in-recv: " + row[13]);
        }
        ok &= Expect(RealPlayModInstrumentation.DroppedForTest == 1, "dropped=1, got "
            + RealPlayModInstrumentation.DroppedForTest);
        string status = ReadStatus(directory);
        ok &= Expect(status != null && status.Contains("\"rows\":2"), "status rows=2");
        ok &= Expect(status != null && status.Contains("\"dropped\":1"), "status dropped=1");
        return ok;
    }

    private static bool MatchesDecimal(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        int dot = value.IndexOf('.');
        if (dot <= 0 || value.Length - dot - 1 != 3) return false;
        for (int i = 0; i < value.Length; i++)
        {
            if (i == dot) continue;
            if (value[i] < '0' || value[i] > '9') return false;
        }
        return true;
    }

    // --------------------------------------------------------- §6 A5 env gates

    private static bool EnvDefaultOff()
    {
        string directory = Path.Combine(workRoot, "env-default-off");
        Directory.CreateDirectory(directory);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR", null);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_ROLE", null);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_SEGMENT_SECONDS", null);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_STRIDE", null);
        RealPlayModInstrumentation.Install(typeof(DirectPlugin), directory, "B", null);
        bool ok = Expect(!RealPlayModInstrumentation.Installed, "env off -> Installed=false");
        ok &= Expect(!File.Exists(Path.Combine(directory, "mod-instr-status.json")), "env off -> no status file");
        ok &= Expect(!File.Exists(Path.Combine(directory, "mod-instr-frames.tsv")), "env off -> no TSV file");
        return ok;
    }

    private static bool EnvRoleMismatch()
    {
        string directory = Path.Combine(workRoot, "env-role-mismatch");
        Directory.CreateDirectory(directory);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR", "1");
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_ROLE", "A");
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_SEGMENT_SECONDS", null);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_STRIDE", null);
        RealPlayModInstrumentation.Install(typeof(DirectPlugin), directory, "B", null);
        string status = ReadStatus(directory);
        bool ok = Expect(!RealPlayModInstrumentation.Installed, "role mismatch -> Installed=false");
        ok &= Expect(!File.Exists(Path.Combine(directory, "mod-instr-frames.tsv")), "role mismatch -> no TSV");
        ok &= Expect(status != null && status.Contains("\"statusText\":\"SKIPPED(role-mismatch)\""),
            "statusText SKIPPED(role-mismatch)");
        ok &= Expect(status != null && status.Contains("\"patches\":{\"installed\":0"), "zero patches");
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR", null);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_ROLE", null);
        return ok;
    }

    private static bool EnvInvalid()
    {
        string directory = Path.Combine(workRoot, "env-invalid");
        Directory.CreateDirectory(directory);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR", "1");
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_ROLE", "B");
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_SEGMENT_SECONDS", "5");
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_STRIDE", null);
        RealPlayModInstrumentation.Install(typeof(DirectPlugin), directory, "B", null);
        string status = ReadStatus(directory);
        bool ok = Expect(!RealPlayModInstrumentation.Installed, "invalid env -> Installed=false");
        ok &= Expect(!File.Exists(Path.Combine(directory, "mod-instr-frames.tsv")), "invalid env -> no TSV");
        ok &= Expect(status != null && status.Contains("\"statusText\":\"UNCOVERED(invalid-env)\""),
            "statusText UNCOVERED(invalid-env)");
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR", null);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_ROLE", null);
        Environment.SetEnvironmentVariable("ETGM_MOD_INSTR_SEGMENT_SECONDS", null);
        return ok;
    }

    // ---------------------------------------------------------------- §6.10

    private static int RunBench()
    {
        const int iterations = 1000000;
        RealPlayModInstrumentation.TestReset();
        RealPlayModInstrumentation.TestBeginSynthetic();
        // 预热
        for (int i = 0; i < 20000; i++)
        {
            RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketSend, Stopwatch.GetTimestamp());
            RealPlayModInstrumentation.TestExit(Stopwatch.GetTimestamp());
        }
        RealPlayModInstrumentation.TestReset();
        RealPlayModInstrumentation.TestBeginSynthetic();
        long memoryBefore = GC.GetTotalMemory(true);
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < iterations; i++)
        {
            RealPlayModInstrumentation.TestEnter(RealPlayModInstrumentation.BucketSend, Stopwatch.GetTimestamp());
            RealPlayModInstrumentation.TestExit(Stopwatch.GetTimestamp());
        }
        long end = Stopwatch.GetTimestamp();
        long memoryAfter = GC.GetTotalMemory(false);
        double frequency = (double)Stopwatch.Frequency;
        double nsPerCall = (end - start) * 1000000000.0 / frequency / iterations;
        long delta = memoryAfter - memoryBefore;
        // 计划口径：bench 只输出 nsPerCall 与 estUsPerFrame 两项指标；
        // 分配弱断言（§6.10）单列一行 BENCH-ALLOC-CHECK，不混入性能指标。
        StringBuilder text = new StringBuilder(160);
        text.Append("BENCH nsPerCall=").Append(nsPerCall.ToString("F3", CultureInfo.InvariantCulture));
        int[] callsPerFrame = new int[] { 1, 10, 50, 100, 200 };
        for (int i = 0; i < callsPerFrame.Length; i++)
        {
            double usPerFrame = nsPerCall * callsPerFrame[i] / 1000.0;
            text.Append(" estUsPerFrame").Append(callsPerFrame[i].ToString(CultureInfo.InvariantCulture))
                .Append('=').Append(usPerFrame.ToString("F3", CultureInfo.InvariantCulture));
        }
        Console.WriteLine(text.ToString());
        bool ok = delta < 1024L;
        Console.WriteLine("BENCH-ALLOC-CHECK deltaBytes=" + delta.ToString(CultureInfo.InvariantCulture)
            + " ok=" + (ok ? "true" : "false") + " pairs=" + iterations.ToString(CultureInfo.InvariantCulture));
        RealPlayModInstrumentation.TestReset();
        return ok ? 0 : 1;
    }
}
