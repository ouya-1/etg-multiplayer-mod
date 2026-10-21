using System;
using EtgMultiplayer;

// #271 记录仪诊断模式的离线验证（无 Unity、无游戏进程、无正式探针）。
// 编译方式见 tests/run_alloc_recorder_mode_tests.ps1；退出码 0 = 全部通过。
internal static class AllocRecorderModeTests
{
    private static int failures;
    private static int checks;

    private static void Check(bool ok, string what)
    {
        checks++;
        if (ok) return;
        failures++;
        Console.WriteLine("FAIL " + what);
    }

    private static void Text(string expected, string actual, string what)
    {
        Check(expected == actual, what + " expected=[" + expected + "] actual=[" + actual + "]");
    }

    private static void Contains(string needle, string haystack, string what)
    {
        Check(haystack != null && haystack.IndexOf(needle, StringComparison.Ordinal) >= 0,
            what + " missing [" + needle + "] in [" + haystack + "]");
    }

    private static void NotContains(string needle, string haystack, string what)
    {
        Check(haystack == null || haystack.IndexOf(needle, StringComparison.Ordinal) < 0,
            what + " unexpected [" + needle + "] in [" + haystack + "]");
    }

    private static AllocRecorderMode.InstallCounts ReadyCounts()
    {
        AllocRecorderMode.InstallCounts c = new AllocRecorderMode.InstallCounts();
        c.FrameProbes = 4;
        c.LateProbes = 1;
        c.CameraRenderAvailable = true;
        c.CameraRender = 2;
        c.MethodTimersAvailable = true;
        c.MethodTimers = 7;
        c.MethodTimersFailed = 2215;
        c.HookTimersAvailable = true;
        c.HookTimers = 2;
        c.CameraTripleAvailable = true;
        c.CameraTriple = 3;
        c.BeforeRenderAvailable = true;
        c.BeforeRender = 1;
        c.Stopwatches = 3;
        c.StopwatchesAttempted = 4;
        c.GapRingAvailable = true;
        return c;
    }

    public static int Main()
    {
        // --- 1. 缺省/空/空白 -> light + source=default ---
        {
            AllocRecorderMode.Parsed p = AllocRecorderMode.ParseValue(null);
            Check(!p.Heavy, "null -> light");
            Text("light", p.ModeName, "null mode name");
            Text("default", p.Source, "null source");
            Check(!p.UnknownValue, "null is not unknown");
            Check(p.RawValue == null, "null keeps no raw value");

            p = AllocRecorderMode.ParseValue("");
            Check(!p.Heavy, "empty -> light");
            Text("default", p.Source, "empty source");
            Check(!p.UnknownValue, "empty is not unknown");

            p = AllocRecorderMode.ParseValue("   ");
            Check(!p.Heavy, "whitespace -> light");
            Text("default", p.Source, "whitespace source");
        }

        // --- 2. light/heavy 显式值（Trim + OrdinalIgnoreCase） -> source=env ---
        {
            AllocRecorderMode.Parsed p = AllocRecorderMode.ParseValue("light");
            Check(!p.Heavy, "light stays light");
            Text("env", p.Source, "light comes from env");
            Text("light", p.RawValue, "light raw value");

            p = AllocRecorderMode.ParseValue("LIGHT");
            Check(!p.Heavy, "LIGHT stays light");
            Check(!p.UnknownValue, "LIGHT is known");

            p = AllocRecorderMode.ParseValue("heavy");
            Check(p.Heavy, "heavy enables heavy");
            Text("heavy", p.ModeName, "heavy mode name");
            Text("env", p.Source, "heavy comes from env");

            p = AllocRecorderMode.ParseValue("HEAVY");
            Check(p.Heavy, "HEAVY enables heavy");
            Check(!p.UnknownValue, "HEAVY is known");

            p = AllocRecorderMode.ParseValue("  Heavy  ");
            Check(p.Heavy, "padded Heavy enables heavy");
            Text("Heavy", p.RawValue, "padded raw keeps trimmed original case");
        }

        // --- 3. 模糊/未知非空值绝不意外开重型 ---
        {
            string[] unknown = new string[] { "full", "1", "true", "on", "enabled", "heavyy" };
            for (int i = 0; i < unknown.Length; i++)
            {
                AllocRecorderMode.Parsed p = AllocRecorderMode.ParseValue(unknown[i]);
                Check(!p.Heavy, "unknown [" + unknown[i] + "] stays light");
                Check(p.UnknownValue, "unknown [" + unknown[i] + "] flagged");
                Text(unknown[i], p.RawValue, "unknown raw value kept for [" + unknown[i] + "]");
                Text("env", p.Source, "unknown source is env for [" + unknown[i] + "]");
            }
        }

        // --- 4. 重复解析幂等 ---
        {
            AllocRecorderMode.Parsed a = AllocRecorderMode.ParseValue("  HeAvY  ");
            AllocRecorderMode.Parsed b = AllocRecorderMode.ParseValue("  HeAvY  ");
            Check(a.Heavy == b.Heavy && a.UnknownValue == b.UnknownValue, "parse is idempotent (flags)");
            Text(a.ModeName, b.ModeName, "parse is idempotent (mode)");
            Text(a.Source, b.Source, "parse is idempotent (source)");
            Text(a.RawValue, b.RawValue, "parse is idempotent (raw)");
        }

        // --- 5. FieldText 三态矩阵 ---
        {
            Text("disabled", AllocRecorderMode.FieldText(false, true, "12.3ms"), "light never reports heavy value");
            Text("disabled", AllocRecorderMode.FieldText(false, false, "12.3ms"), "light disabled even if unavailable");
            Text("12.3ms", AllocRecorderMode.FieldText(true, true, "12.3ms"), "heavy ready reports real value");
            Text("n/a", AllocRecorderMode.FieldText(true, false, "12.3ms"), "heavy unavailable reports n/a");
            Check(AllocRecorderMode.Disabled != AllocRecorderMode.NotAvailable, "disabled and n/a are distinct tokens");
        }

        // --- 6. SummaryPlaceholders ---
        {
            Text(" topMethods=disabled cameraSummary=disabled gapSummary=disabled hookSummary=disabled",
                AllocRecorderMode.SummaryPlaceholders(false, true, true, true), "light placeholders are disabled");
            Text("", AllocRecorderMode.SummaryPlaceholders(true, true, true, true), "heavy all ready appends nothing");
            Text(" topMethods=n/a", AllocRecorderMode.SummaryPlaceholders(true, false, true, true),
                "heavy method timers unavailable");
            Text(" cameraSummary=n/a", AllocRecorderMode.SummaryPlaceholders(true, true, false, true),
                "heavy camera summary unavailable");
            Text(" gapSummary=n/a hookSummary=n/a", AllocRecorderMode.SummaryPlaceholders(true, true, true, false),
                "heavy hook/gap unavailable");
            Text(" topMethods=n/a cameraSummary=n/a gapSummary=n/a hookSummary=n/a",
                AllocRecorderMode.SummaryPlaceholders(true, false, false, false), "heavy all unavailable");
        }

        // --- 7. SummarySuffix / KbText ---
        {
            Text(" diagMode=heavy", AllocRecorderMode.SummarySuffix(true), "heavy suffix");
            Text(" diagMode=light", AllocRecorderMode.SummarySuffix(false), "light suffix");
            Text("n/a", AllocRecorderMode.KbText(-1L), "missing-mark bucket is n/a not 0KB");
            Text("0", AllocRecorderMode.KbText(0L), "zero bucket stays zero");
            Text("12", AllocRecorderMode.KbText(12L), "integer bucket text");
        }

        // --- 8. light 启动回执：全部重型项 disabled，不出现伪 0 ---
        {
            AllocRecorderMode.Parsed p = AllocRecorderMode.ParseValue(null);
            AllocRecorderMode.InstallCounts c = ReadyCounts();
            string receipt = AllocRecorderMode.BuildReceipt("client", p, c);
            Contains("ALLOC-RECORDER ", receipt, "receipt prefix");
            Contains("mode=light", receipt, "receipt light mode");
            Contains("source=default", receipt, "receipt default source");
            Contains("heavy=disabled", receipt, "receipt heavy disabled");
            Contains("frameProbes=4", receipt, "receipt frame probes");
            Contains("lateProbe=1", receipt, "receipt late probe");
            Contains("cameraRender=2", receipt, "receipt camera render from actual subscription");
            Contains("methodTimers=disabled", receipt, "receipt method timers disabled");
            Contains("hookTimers=disabled", receipt, "receipt hook timers disabled");
            Contains("cameraTriple=disabled", receipt, "receipt camera triple disabled");
            Contains("beforeRender=disabled", receipt, "receipt beforeRender disabled");
            Contains("stopwatches=disabled", receipt, "receipt stopwatches disabled");
            Contains("gapRing=disabled", receipt, "receipt gap ring disabled");
            NotContains("methodTimers=0", receipt, "no false zero method timers");
            NotContains("hookTimers=0", receipt, "no false zero hook timers");
            NotContains("cameraTriple=0", receipt, "no false zero camera triple");
            NotContains("beforeRender=0", receipt, "no false zero beforeRender");
            NotContains("stopwatches=0", receipt, "no false zero stopwatches");
            NotContains("gapRing=0", receipt, "no false zero gap ring");
            NotContains("methodTimers=7", receipt, "light hides non-trivial method count");
            NotContains("hookTimers=2", receipt, "light hides non-trivial hook count");
            NotContains("stopwatches=3/4", receipt, "light hides non-trivial stopwatch count");
            Check(receipt.IndexOf('\n') < 0 && receipt.IndexOf('\r') < 0, "receipt is one line");
        }

        // --- 9. light 未知 env：light + raw + reason，仍不进 heavy ---
        {
            AllocRecorderMode.Parsed p = AllocRecorderMode.ParseValue(" full ");
            string receipt = AllocRecorderMode.BuildReceipt("host", p, ReadyCounts());
            Contains("mode=light", receipt, "unknown env stays light");
            Contains("source=env", receipt, "unknown env source is env");
            Contains("raw=full", receipt, "unknown env raw value trimmed");
            Contains("reason=unknown-value", receipt, "unknown env reason");
            Contains("heavy=disabled", receipt, "unknown env never enables heavy");
            NotContains("mode=heavy", receipt, "unknown env has no heavy mode token");
        }

        // --- 10. heavy 启动回执：真实计数（非平凡，来自入参） ---
        {
            AllocRecorderMode.Parsed p = AllocRecorderMode.ParseValue(" heavy ");
            string receipt = AllocRecorderMode.BuildReceipt("client", p, ReadyCounts());
            Contains("mode=heavy", receipt, "heavy mode token");
            Contains("source=env", receipt, "heavy source env");
            Contains("raw=heavy", receipt, "heavy raw value");
            Contains("heavy=enabled", receipt, "heavy enabled token");
            Contains("methodTimers=7", receipt, "heavy method timer count");
            Contains("methodTimersFailed=2215", receipt, "heavy method failure count");
            Contains("hookTimers=2", receipt, "heavy wrapped hook count");
            Contains("cameraTriple=3", receipt, "heavy camera triple endpoints");
            Contains("beforeRender=1", receipt, "heavy beforeRender subscription");
            Contains("stopwatches=3/4", receipt, "heavy stopwatch installed/attempted");
            Contains("gapRing=1", receipt, "heavy gap ring available");
            Contains("cameraRender=2", receipt, "heavy camera render from actual state");
        }

        // --- 11. heavy 安装失败/不可用：对应项 n/a，不伪 0 ---
        {
            AllocRecorderMode.Parsed p = AllocRecorderMode.ParseValue("heavy");
            AllocRecorderMode.InstallCounts c = ReadyCounts();
            c.CameraRenderAvailable = false;
            c.MethodTimersAvailable = false;
            c.HookTimersAvailable = false;
            c.CameraTripleAvailable = false;
            c.BeforeRenderAvailable = false;
            c.GapRingAvailable = false;
            string receipt = AllocRecorderMode.BuildReceipt("host", p, c);
            Contains("cameraRender=n/a", receipt, "unavailable camera render is n/a");
            Contains("methodTimers=n/a", receipt, "failed method timers is n/a");
            Contains("hookTimers=n/a", receipt, "failed hook timers is n/a");
            Contains("cameraTriple=n/a", receipt, "failed camera triple is n/a");
            Contains("beforeRender=n/a", receipt, "failed beforeRender is n/a");
            Contains("gapRing=n/a", receipt, "failed gap ring is n/a");
            NotContains("methodTimers=0", receipt, "failed method timers is not zero");
            NotContains("hookTimers=0", receipt, "failed hook timers is not zero");
        }

        Console.WriteLine("CHECKS " + checks + " failures " + failures);
        return failures == 0 ? 0 : 1;
    }
}
