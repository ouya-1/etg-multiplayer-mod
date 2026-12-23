// etg-test-lab/offline/Gameplay/PhaseTraceTests.cs
// #302 phase-trace 离线单测：无游戏、无 Unity。
// - 关态负控：ETGM_PHASE_TRACE 未设 → On=false、Installed=false、零 patch、零文件、零 GC 读。
// - 开态：stub GameManager.InvariantUpdate / EtgMultiplayerPlugin.Update 被 Harmony 打点。
// - 确定性合成时间戳的行数学：区间闭合、unaccounted=total-compute、phasesSum+unaccounted≈total（≤1ms）。
// - 分类按序：unaccounted≥50%→waiting-suspected；compute≥50%→compute-suspected；render 最大→render-submit-suspected；否则 mixed。
// - 缺 render 标记→renderCpu/postRenderGap=-1 且 UNCOVERED(render-cpu-not-separable)；frameGapWaitMs 恒 -1。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

public class GameManager
{
    public void InvariantUpdate() { }
    public void FixedUpdate() { }
}

public class LegacyManager
{
    public void Update() { }
}

public class ScannedManager
{
    private void DoUpdate(float dt) { }
}

public class NoUpdateManager
{
    public void Refresh() { }
}

public class FixedManager
{
    private void FixedUpdate() { }
}

public class NoUpdatePlugin
{
}

public class EtgMultiplayerPlugin
{
    public void Update() { }
}

public static class PhaseTraceTests
{
    private static int cases;
    private static int failures;
    private static double ticksPerMs;

    public static int Main(string[] args)
    {
        ticksPerMs = System.Diagnostics.Stopwatch.Frequency / 1000.0;
        string root = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "phase-trace-tests");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        Console.WriteLine("PHASE-TRACE-TESTS-BEGIN root=" + root);
        try
        {
            TestOffState(Path.Combine(root, "off"));
            TestHarmonyWiring(Path.Combine(root, "on"));
            TestFallbackResolution();
            TestUncoveredWhenUpdateMissing(Path.Combine(root, "noupdate"));
            TestRowMath(Path.Combine(root, "rows"));
            TestRenderPresentPaths(root);
            TestCpuPaths(root);
            TestPageFaultPaths(root);
            TestMainCpuPaths(root);
            TestProjectileCountPaths(root);
            TestProjectileClassificationMirror(root);
            TestModAllocPaths(root);
            TestIoMemoryPaths(root);
            TestProjectileProximityPaths(root);
            TestScenarioPaths(root);
            TestHitTraceAndArmPaths(root);
            TestRealCpuSample(Path.Combine(root, "cpu-real"));
            TestUnaccountedWaiting(Path.Combine(root, "wait"));
            TestRenderMissing(Path.Combine(root, "norender"));
        }
        catch (Exception e)
        {
            failures++;
            Console.WriteLine("TEST-EXCEPTION " + e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            try { Environment.SetEnvironmentVariable("ETGM_PHASE_TRACE", null); } catch (Exception) { }
            try { RealPlayFramePhase.Close("tests-done"); } catch (Exception) { }
        }
        Console.WriteLine("PHASE-TRACE-TESTS cases=" + cases.ToString(CultureInfo.InvariantCulture)
            + " failures=" + failures.ToString(CultureInfo.InvariantCulture));
        return failures == 0 ? 0 : 1;
    }

    private static void Check(string name, bool condition)
    {
        cases++;
        if (condition) Console.WriteLine("PASS " + name);
        else { failures++; Console.WriteLine("FAIL " + name); }
    }

    private static void CheckNear(string name, double value, double expected, double tolerance)
    {
        Check(name + "(" + value.ToString("F3", CultureInfo.InvariantCulture) + "~"
            + expected.ToString("F3", CultureInfo.InvariantCulture) + ")", Math.Abs(value - expected) <= tolerance);
    }

    private static long T(double ms) { return (long)Math.Round(ms * ticksPerMs); }

    private static string[] ReadRows(string directory)
    {
        string path = Path.Combine(directory, "phase-trace.tsv");
        if (!File.Exists(path)) return new string[0];
        string[] lines = File.ReadAllLines(path);
        List<string> rows = new List<string>();
        for (int i = 1; i < lines.Length; i++) if (lines[i].Length > 0) rows.Add(lines[i]);
        return rows.ToArray();
    }

    private static string[] LastRow()
    {
        string line = RealPlayFramePhase.TestLastRow;
        return line == null ? new string[0] : line.Split('\t');
    }

    private static double Num(string[] cols, int index)
    {
        return double.Parse(cols[index], NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- cases

    private static void TestOffState(string dir)
    {
        Directory.CreateDirectory(dir);
        RealPlayFramePhase.TestReset();
        Environment.SetEnvironmentVariable("ETGM_PHASE_TRACE", null);
        RealPlayFramePhase.Install(typeof(EtgMultiplayerPlugin), typeof(GameManager), dir, "B", null);
        Check("off-not-installed", !RealPlayFramePhase.Installed);
        Check("off-on-false", !RealPlayFramePhase.On);
        Check("off-zero-patches", RealPlayFramePhase.TestPatchesInstalled == 0);
        Check("off-zero-gc-reads", RealPlayFramePhase.TestGcReads == 0);
        Check("off-zero-files", Directory.GetFiles(dir).Length == 0);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkPreRender();
        RealPlayFramePhase.MarkPostRender();
        RealPlayFramePhase.MarkBeforeRender();
        RealPlayFramePhase.MarkFrameEnd();
        Check("off-marks-noop", RealPlayFramePhase.TestMarkCalls == 0);
        Check("off-no-row", RealPlayFramePhase.TestRows == 0);
        Check("off-no-files-after-marks", Directory.GetFiles(dir).Length == 0);
    }

    private static void TestHarmonyWiring(string dir)
    {
        Directory.CreateDirectory(dir);
        RealPlayFramePhase.TestReset();
        Environment.SetEnvironmentVariable("ETGM_PHASE_TRACE", "1");
        RealPlayFramePhase.Install(typeof(EtgMultiplayerPlugin), typeof(GameManager), dir, "B", null);
        Check("on-installed", RealPlayFramePhase.Installed);
        Check("on-on-true", RealPlayFramePhase.On);
        Check("on-four-patches", RealPlayFramePhase.TestPatchesInstalled == 4);
        global::HarmonyLib.Patches updatePatches = global::HarmonyLib.Harmony.GetPatchInfo(
            global::HarmonyLib.AccessTools.Method(typeof(GameManager), "InvariantUpdate", Type.EmptyTypes));
        Check("on-update-patch-registered", updatePatches != null && updatePatches.Prefixes.Count >= 1 && updatePatches.Postfixes.Count >= 1);
        global::HarmonyLib.Patches modPatches = global::HarmonyLib.Harmony.GetPatchInfo(
            global::HarmonyLib.AccessTools.Method(typeof(EtgMultiplayerPlugin), "Update", Type.EmptyTypes));
        Check("on-mod-patch-registered", modPatches != null && modPatches.Prefixes.Count >= 1 && modPatches.Postfixes.Count >= 1);
        new EtgMultiplayerPlugin().Update();
        new GameManager().InvariantUpdate();
        Check("on-tsv-created", File.Exists(Path.Combine(dir, "phase-trace.tsv")));
        RealPlayFramePhase.Close("on-test");
        string[] header = File.ReadAllLines(Path.Combine(dir, "phase-trace.tsv"))[0].Split('\t');
        Check("on-tsv-47-columns", header.Length == 47);
        Check("on-tsv-new-columns", header[23] == "renderPresentMs" && header[24] == "frameEndGapMs");
        Check("on-tsv-tail-columns", header[42] == "armId" && header[43] == "hitDamageCalls" && header[44] == "hitEnemyDieInAir"
            && header[45] == "hitEnemyDieInAirNear64" && header[46] == "hitPostEvents");
        Check("on-tsv-columncount", RealPlayFramePhase.TestColumnCount() == 47 && header.Length == RealPlayFramePhase.ColumnCount);
        Check("on-close-writes-status", File.Exists(Path.Combine(dir, "phase-trace-status.json")));
        string statusText = File.ReadAllText(Path.Combine(dir, "phase-trace-status.json"));
        Check("on-status-has-targets", statusText.IndexOf("InvariantUpdate") >= 0);
        Check("on-status-wait-proxy", statusText.IndexOf("waitProxy") >= 0);
        Check("on-status-frame-gap-uncovered", statusText.IndexOf("UNCOVERED(frame-gap-not-separable)") >= 0);
        Check("on-status-patches", statusText.IndexOf("\"patches\"") >= 0);
        Environment.SetEnvironmentVariable("ETGM_PHASE_TRACE", null);
    }

    private static void TestFallbackResolution()
    {
        RealPlayFramePhase.TestReset();
        string update, fixedText, plugin;
        RealPlayFramePhase.TestTargets(typeof(EtgMultiplayerPlugin), typeof(GameManager), out update, out fixedText, out plugin);
        Check("fallback-normal-invariant", update == "found:GameManager.InvariantUpdate()");
        Check("fallback-normal-fixed", fixedText == "found:GameManager.FixedUpdate()");
        Check("fallback-plugin-update", plugin == "found:EtgMultiplayerPlugin.Update()");
        RealPlayFramePhase.TestTargets(typeof(NoUpdatePlugin), typeof(LegacyManager), out update, out fixedText, out plugin);
        Check("fallback-to-update", update == "found:LegacyManager.Update()");
        Check("fallback-missing-plugin", plugin == "missing:Update");
        RealPlayFramePhase.TestTargets(typeof(NoUpdatePlugin), typeof(ScannedManager), out update, out fixedText, out plugin);
        Check("fallback-scanned-doupdate", update == "found:ScannedManager.DoUpdate(Single)");
        RealPlayFramePhase.TestTargets(typeof(NoUpdatePlugin), typeof(NoUpdateManager), out update, out fixedText, out plugin);
        Check("fallback-missing-list", update == "missing:InvariantUpdate,Update,DoUpdate,Tick");
        RealPlayFramePhase.TestTargets(typeof(NoUpdatePlugin), typeof(FixedManager), out update, out fixedText, out plugin);
        Check("fallback-fixed-scan", fixedText == "found:FixedManager.FixedUpdate()");
    }

    private static void TestUncoveredWhenUpdateMissing(string dir)
    {
        Directory.CreateDirectory(dir);
        RealPlayFramePhase.TestReset();
        Environment.SetEnvironmentVariable("ETGM_PHASE_TRACE", "1");
        RealPlayFramePhase.Install(typeof(NoUpdatePlugin), typeof(NoUpdateManager), dir, "B", null);
        Check("noupdate-zero-patches", RealPlayFramePhase.TestPatchesInstalled == 0);
        string statusText = File.ReadAllText(Path.Combine(dir, "phase-trace-status.json"));
        Check("noupdate-uncovered", statusText.IndexOf("UNCOVERED(invariant-update-boundary)") >= 0);
        Check("noupdate-targets-missing", statusText.IndexOf("missing:InvariantUpdate,Update,DoUpdate,Tick") >= 0);
        RealPlayFramePhase.Close("noupdate-test");
        Environment.SetEnvironmentVariable("ETGM_PHASE_TRACE", null);
    }

    private static void TestRowMath(string dir)
    {
        Directory.CreateDirectory(dir);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(dir);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetMainCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetIoSample(0L, 0L, true);
        RealPlayFramePhase.TestSetWorkingSet(1048576L, true);
        // frame1（不写行）：late 0→10ms；之后 render 12→16。
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 1000L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkPreRenderTests(T(12));
        RealPlayFramePhase.MarkPostRenderTests(T(16));
        RealPlayFramePhase.MarkBeforeRenderTests(T(17));
        RealPlayFramePhase.MarkFrameEndTests(T(19));
        RealPlayFramePhase.MarkProjectileCounts(7, 12, 3);
        RealPlayFramePhase.MarkProjectileProximityTests(45.5f, 2, true);
        RealPlayFramePhase.MarkScenarioFrameTests(1, 3);
        RealPlayFramePhase.MarkArm(1);
        RealPlayFramePhase.MarkHitTrace(3, 2, 1, 5);
        // frame2：update 20→40，mod 25→30，lateStart 50 → 行 [0,50)。CPU 差 = 1.0ms user + 0.3ms kernel。
        RealPlayFramePhase.TestSetCpuPrevious(10000L, 5000L);
        RealPlayFramePhase.TestSetCpuSample(20000L, 8000L, true);
        RealPlayFramePhase.TestSetPagePrevious(0L);
        RealPlayFramePhase.TestSetPageSample(100L, true);
        RealPlayFramePhase.TestSetMainCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetMainCpuSample(5000L, 1000L, true);
        RealPlayFramePhase.TestSetIoPrevious(0L, 0L);
        RealPlayFramePhase.TestSetIoSample(2048L, 1024L, true);
        RealPlayFramePhase.TestSetWorkingSet(2097152L, true);
        RealPlayFramePhase.TestSetUpdate(T(20), T(40));
        RealPlayFramePhase.TestSetMod(T(25), T(30));
        RealPlayFramePhase.TestSetModAlloc(1024L, 3072L, true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 1100L);
        Check("row-math-one-row", RealPlayFramePhase.TestRows == 1);
        string[] c = LastRow();
        Check("row-math-47-cols", c.Length == 47);
        CheckNear("row-math-total", Num(c, 2), 50.0, 1.0);
        CheckNear("row-math-probeLate", Num(c, 7), 10.0, 1.0);
        CheckNear("row-math-preRender", Num(c, 8), 2.0, 1.0);
        CheckNear("row-math-renderCpu", Num(c, 9), 4.0, 1.0);
        CheckNear("row-math-frameGap-fixed-1", Num(c, 10), -1.0, 0.001);
        CheckNear("row-math-postRenderGap", Num(c, 11), 4.0, 1.0);
        CheckNear("row-math-update", Num(c, 3), 20.0, 1.0);
        CheckNear("row-math-modHook", Num(c, 4), 5.0, 1.0);
        CheckNear("row-math-modOverlap", Num(c, 5), 5.0, 1.0);
        CheckNear("row-math-otherUpdate", Num(c, 6), 10.0, 1.0);
        double compute = Num(c, 13);
        double unaccounted = Num(c, 12);
        CheckNear("row-math-compute", compute, 46.0, 1.0);
        Check("row-math-sum-total", Math.Abs(compute + unaccounted - Num(c, 2)) <= 1.0);
        Check("row-math-classify-compute", c[22] == "compute-suspected");
        Check("row-math-maxPhase", c[21] == "update");
        Check("row-math-longFrame-0", c[20] == "0");
        CheckNear("row-math-renderPresent", Num(c, 23), 2.0, 1.0);
        CheckNear("row-math-frameEndGap", Num(c, 24), 1.0, 1.0);
        Check("row-math-renderPresent-seen", c[23] != "-1" && c[24] != "-1");
        CheckNear("row-math-cpuUser", Num(c, 25), 1.0, 0.01);
        CheckNear("row-math-cpuKernel", Num(c, 26), 0.3, 0.01);
        CheckNear("row-math-wallMinusCpu", Num(c, 27), 48.7, 0.1);
        CheckNear("row-math-pageFaults", Num(c, 28), 100.0, 0.001);
        CheckNear("row-math-mainCpuUser", Num(c, 29), 0.5, 0.01);
        CheckNear("row-math-mainCpuKernel", Num(c, 30), 0.1, 0.01);
        CheckNear("row-math-enemyProjectiles", Num(c, 31), 7.0, 0.001);
        CheckNear("row-math-playerProjectiles", Num(c, 32), 12.0, 0.001);
        CheckNear("row-math-otherProjectiles", Num(c, 33), 3.0, 0.001);
        CheckNear("row-math-modAllocKb", Num(c, 34), 2.0, 0.01);
        CheckNear("row-math-ioReadKb", Num(c, 35), 2.0, 0.01);
        CheckNear("row-math-ioWriteKb", Num(c, 36), 1.0, 0.01);
        CheckNear("row-math-workingSetMb", Num(c, 37), 2.0, 0.01);
        CheckNear("row-math-nearestEnemyProjDistPx", Num(c, 38), 45.5, 0.01);
        CheckNear("row-math-enemyProjWithin64px", Num(c, 39), 2.0, 0.001);
        CheckNear("row-math-scenarioActive", Num(c, 40), 1.0, 0.001);
        CheckNear("row-math-scenarioTick", Num(c, 41), 3.0, 0.001);
        Check("row-math-armId", c[42] == "1");
        Check("row-math-hitDamageCalls", c[43] == "3");
        Check("row-math-hitEnemyDieInAir", c[44] == "2");
        Check("row-math-hitEnemyDieInAirNear64", c[45] == "1");
        Check("row-math-hitPostEvents", c[46] == "5");
        Check("row-math-arm-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(arm-id-not-observable)"));
        Check("row-math-hit-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(hit-trace-not-observable)"));
        // frame3：180ms 长帧（update 120ms）；CPU 采样失败 → 三列 -1 + uncovered。
        RealPlayFramePhase.TestSetCpuUnavailable(true);
        RealPlayFramePhase.TestSetPageUnavailable(true);
        RealPlayFramePhase.TestSetMainCpuUnavailable(true);
        RealPlayFramePhase.TestSetModAlloc(0L, 0L, false);
        RealPlayFramePhase.TestSetIoUnavailable(true);
        RealPlayFramePhase.TestSetWorkingSetUnavailable(true);
        RealPlayFramePhase.MarkLateEnd(T(60));
        RealPlayFramePhase.MarkPreRenderTests(T(65));
        RealPlayFramePhase.MarkPostRenderTests(T(75));
        RealPlayFramePhase.TestSetUpdate(T(80), T(200));
        RealPlayFramePhase.MarkLateStart(T(230), 3, 3.0f, 33f, false, 1200L);
        Check("row-math-two-rows", RealPlayFramePhase.TestRows == 2);
        c = LastRow();
        CheckNear("row-math-long-total", Num(c, 2), 180.0, 1.0);
        Check("row-math-longFrame-1", c[20] == "1");
        Check("row-math-long-classify", c[22] == "compute-suspected");
        CheckNear("row-math-missing-renderPresent", Num(c, 23), -1.0, 0.001);
        CheckNear("row-math-missing-frameEndGap", Num(c, 24), -1.0, 0.001);
        Check("row-math-render-present-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-present-not-separable)"));
        CheckNear("row-math-missing-cpuUser", Num(c, 25), -1.0, 0.001);
        CheckNear("row-math-missing-cpuKernel", Num(c, 26), -1.0, 0.001);
        CheckNear("row-math-missing-wallMinusCpu", Num(c, 27), -1.0, 0.001);
        Check("row-math-cpu-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(cpu-time-not-separable)"));
        CheckNear("row-math-missing-pageFaults", Num(c, 28), -1.0, 0.001);
        Check("row-math-page-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(page-fault-not-separable)"));
        CheckNear("row-math-missing-mainCpuUser", Num(c, 29), -1.0, 0.001);
        CheckNear("row-math-missing-mainCpuKernel", Num(c, 30), -1.0, 0.001);
        Check("row-math-main-cpu-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(main-thread-cpu-not-separable)"));
        CheckNear("row-math-missing-enemyProjectiles", Num(c, 31), -1.0, 0.001);
        CheckNear("row-math-missing-playerProjectiles", Num(c, 32), -1.0, 0.001);
        CheckNear("row-math-missing-otherProjectiles", Num(c, 33), -1.0, 0.001);
        Check("row-math-projectile-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(projectile-count-not-separable)"));
        CheckNear("row-math-missing-modAllocKb", Num(c, 34), -1.0, 0.001);
        Check("row-math-mod-alloc-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(mod-alloc-not-separable)"));
        CheckNear("row-math-missing-ioReadKb", Num(c, 35), -1.0, 0.001);
        CheckNear("row-math-missing-ioWriteKb", Num(c, 36), -1.0, 0.001);
        CheckNear("row-math-missing-workingSetMb", Num(c, 37), -1.0, 0.001);
        Check("row-math-io-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(io-counters-not-separable)"));
        CheckNear("row-math-missing-nearestDist", Num(c, 38), -1.0, 0.001);
        CheckNear("row-math-missing-within64", Num(c, 39), -1.0, 0.001);
        Check("row-math-proximity-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(projectile-proximity-not-separable)"));
        CheckNear("row-math-missing-scenarioActive", Num(c, 40), -1.0, 0.001);
        CheckNear("row-math-missing-scenarioTick", Num(c, 41), -1.0, 0.001);
        Check("row-math-scenario-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(scenario-not-separable)"));
        CheckNear("row-math-missing-armId", Num(c, 42), -1.0, 0.001);
        CheckNear("row-math-missing-hitDamageCalls", Num(c, 43), -1.0, 0.001);
        CheckNear("row-math-missing-hitEnemyDieInAir", Num(c, 44), -1.0, 0.001);
        CheckNear("row-math-missing-hitEnemyDieInAirNear64", Num(c, 45), -1.0, 0.001);
        CheckNear("row-math-missing-hitPostEvents", Num(c, 46), -1.0, 0.001);
        Check("row-math-arm-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(arm-id-not-observable)"));
        Check("row-math-hit-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(hit-trace-not-observable)"));
        Check("row-math-working-set-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(working-set-not-separable)"));
        RealPlayFramePhase.Close("rows-test");
        string[] fileRows = ReadRows(dir);
        int frame1 = int.Parse(fileRows[0].Split('\t')[0], CultureInfo.InvariantCulture);
        int frame2 = int.Parse(fileRows[1].Split('\t')[0], CultureInfo.InvariantCulture);
        Check("row-math-file-rows", fileRows.Length == 2);
        Check("row-math-order", frame1 < frame2);
    }

    private static void TestRenderPresentPaths(string root)
    {
        // 路径 1：正常（beforeRender + frameEnd 都存在）→ 两列可分。
        string normal = Path.Combine(root, "render-present");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkPreRenderTests(T(12));
        RealPlayFramePhase.MarkPostRenderTests(T(16));
        RealPlayFramePhase.MarkBeforeRenderTests(T(18));
        RealPlayFramePhase.MarkFrameEndTests(T(20));
        RealPlayFramePhase.TestSetUpdate(T(22), T(30));
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("render-present-normal-47-cols", c.Length == 47);
        CheckNear("render-present-normal", Num(c, 23), 2.0, 1.0);
        CheckNear("render-present-frameEndGap", Num(c, 24), 2.0, 1.0);
        Check("render-present-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-present-not-separable)"));
        RealPlayFramePhase.Close("render-present-normal");
        // 路径 2：协程未恢复（只有 beforeRender）→ 两列 -1 + uncovered。
        string noRecover = Path.Combine(root, "render-present-no-recover");
        Directory.CreateDirectory(noRecover);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(noRecover);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkPreRenderTests(T(12));
        RealPlayFramePhase.MarkPostRenderTests(T(16));
        RealPlayFramePhase.MarkBeforeRenderTests(T(18));
        RealPlayFramePhase.TestSetUpdate(T(22), T(30));
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("render-present-no-recover--1", Num(c, 23), -1.0, 0.001);
        CheckNear("render-present-no-recover-gap--1", Num(c, 24), -1.0, 0.001);
        Check("render-present-no-recover-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-present-not-separable)"));
        RealPlayFramePhase.Close("render-present-no-recover");
        // 路径 3：onBeforeRender 未触发（只有 frameEnd）→ 两列 -1 + uncovered。
        string noBefore = Path.Combine(root, "render-present-no-before");
        Directory.CreateDirectory(noBefore);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(noBefore);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkPreRenderTests(T(12));
        RealPlayFramePhase.MarkPostRenderTests(T(16));
        RealPlayFramePhase.MarkFrameEndTests(T(20));
        RealPlayFramePhase.TestSetUpdate(T(22), T(30));
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("render-present-no-before--1", Num(c, 23), -1.0, 0.001);
        CheckNear("render-present-no-before-gap--1", Num(c, 24), -1.0, 0.001);
        Check("render-present-no-before-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-present-not-separable)"));
        RealPlayFramePhase.Close("render-present-no-before");
        // 路径 4：frameEnd-out-of-order（frameEnd 晚于 nextUpdateStart）→ 两列必须同时 -1。
        string lateEnd = Path.Combine(root, "render-present-frameEnd-late");
        Directory.CreateDirectory(lateEnd);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(lateEnd);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkPreRenderTests(T(12));
        RealPlayFramePhase.MarkPostRenderTests(T(16));
        RealPlayFramePhase.MarkBeforeRenderTests(T(17));
        RealPlayFramePhase.MarkFrameEndTests(T(25));
        RealPlayFramePhase.TestSetUpdate(T(22), T(30));
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("render-present-frameEnd-late--1", Num(c, 23), -1.0, 0.001);
        CheckNear("render-present-frameEnd-late-gap--1", Num(c, 24), -1.0, 0.001);
        Check("render-present-frameEnd-late-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-present-not-separable)"));
        RealPlayFramePhase.Close("render-present-frameEnd-late");
        // 路径 5：beforeRender-missing-with-valid-frameEnd（frameEnd 有效、beforeRender 缺失）→ 两列均 -1。
        string beforeMissing = Path.Combine(root, "render-present-before-missing");
        Directory.CreateDirectory(beforeMissing);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(beforeMissing);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkPreRenderTests(T(12));
        RealPlayFramePhase.MarkPostRenderTests(T(16));
        RealPlayFramePhase.MarkFrameEndTests(T(20));
        RealPlayFramePhase.TestSetUpdate(T(22), T(30));
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("render-present-before-missing--1", Num(c, 23), -1.0, 0.001);
        CheckNear("render-present-before-missing-gap--1", Num(c, 24), -1.0, 0.001);
        Check("render-present-before-missing-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-present-not-separable)"));
        RealPlayFramePhase.Close("render-present-before-missing");
    }

    private static void TestCpuPaths(string root)
    {
        // 路径 1：正常（两次采样同源且单调）→ 三列可分。
        string normal = Path.Combine(root, "cpu-normal");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(5000L, 2000L);
        RealPlayFramePhase.TestSetCpuSample(15000L, 5000L, true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("cpu-normal-47-cols", c.Length == 47);
        CheckNear("cpu-normal-user", Num(c, 25), 1.0, 0.01);
        CheckNear("cpu-normal-kernel", Num(c, 26), 0.3, 0.01);
        CheckNear("cpu-normal-wallMinusCpu", Num(c, 27), 38.7, 0.1);
        Check("cpu-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(cpu-time-not-separable)"));
        RealPlayFramePhase.Close("cpu-normal");
        // 路径 2：负增量（当前 CPU < 上次）→ 三列 -1 + uncovered。
        string negative = Path.Combine(root, "cpu-negative");
        Directory.CreateDirectory(negative);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(negative);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(20000L, 8000L);
        RealPlayFramePhase.TestSetCpuSample(10000L, 5000L, true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("cpu-negative-user--1", Num(c, 25), -1.0, 0.001);
        CheckNear("cpu-negative-kernel--1", Num(c, 26), -1.0, 0.001);
        CheckNear("cpu-negative-wall--1", Num(c, 27), -1.0, 0.001);
        Check("cpu-negative-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(cpu-time-not-separable)"));
        RealPlayFramePhase.Close("cpu-negative");
        // 路径 3：GetProcessTimes 调用失败 → 三列 -1 + uncovered。
        string unavailable = Path.Combine(root, "cpu-unavailable");
        Directory.CreateDirectory(unavailable);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(unavailable);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuUnavailable(true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("cpu-unavailable-user--1", Num(c, 25), -1.0, 0.001);
        CheckNear("cpu-unavailable-kernel--1", Num(c, 26), -1.0, 0.001);
        CheckNear("cpu-unavailable-wall--1", Num(c, 27), -1.0, 0.001);
        Check("cpu-unavailable-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(cpu-time-not-separable)"));
        RealPlayFramePhase.Close("cpu-unavailable");
    }

    private static void TestPageFaultPaths(string root)
    {
        // 路径 1：正常递增 → pageFaults=250。
        string normal = Path.Combine(root, "page-normal");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPagePrevious(100L);
        RealPlayFramePhase.TestSetPageSample(350L, true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("page-normal-47-cols", c.Length == 47);
        CheckNear("page-normal-value", Num(c, 28), 250.0, 0.001);
        Check("page-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(page-fault-not-separable)"));
        RealPlayFramePhase.Close("page-normal");
        // 路径 2：负增量 → -1 + uncovered。
        string negative = Path.Combine(root, "page-negative");
        Directory.CreateDirectory(negative);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(negative);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPagePrevious(500L);
        RealPlayFramePhase.TestSetPageSample(100L, true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("page-negative--1", Num(c, 28), -1.0, 0.001);
        Check("page-negative-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(page-fault-not-separable)"));
        RealPlayFramePhase.Close("page-negative");
        // 路径 3：GetProcessMemoryInfo 调用失败 → -1 + uncovered。
        string unavailable = Path.Combine(root, "page-unavailable");
        Directory.CreateDirectory(unavailable);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(unavailable);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageUnavailable(true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("page-unavailable--1", Num(c, 28), -1.0, 0.001);
        Check("page-unavailable-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(page-fault-not-separable)"));
        RealPlayFramePhase.Close("page-unavailable");
    }

    private static void TestMainCpuPaths(string root)
    {
        // 路径 1：正常递增 → mainCpuUser=0.5ms、mainCpuKernel=0.1ms。
        string normal = Path.Combine(root, "main-normal");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetMainCpuSample(0L, 0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPagePrevious(0L);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetMainCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetMainCpuSample(5000L, 1000L, true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("main-normal-47-cols", c.Length == 47);
        CheckNear("main-normal-user", Num(c, 29), 0.5, 0.01);
        CheckNear("main-normal-kernel", Num(c, 30), 0.1, 0.01);
        Check("main-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(main-thread-cpu-not-separable)"));
        RealPlayFramePhase.Close("main-normal");
        // 路径 2：负增量 → 两列 -1 + uncovered。
        string negative = Path.Combine(root, "main-negative");
        Directory.CreateDirectory(negative);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(negative);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetMainCpuSample(0L, 0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPagePrevious(0L);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetMainCpuPrevious(9000L, 3000L);
        RealPlayFramePhase.TestSetMainCpuSample(1000L, 500L, true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("main-negative-user--1", Num(c, 29), -1.0, 0.001);
        CheckNear("main-negative-kernel--1", Num(c, 30), -1.0, 0.001);
        Check("main-negative-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(main-thread-cpu-not-separable)"));
        RealPlayFramePhase.Close("main-negative");
        // 路径 3：GetThreadTimes 调用失败 → 两列 -1 + uncovered。
        string unavailable = Path.Combine(root, "main-unavailable");
        Directory.CreateDirectory(unavailable);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(unavailable);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetMainCpuSample(0L, 0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetCpuPrevious(0L, 0L);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPagePrevious(0L);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetMainCpuUnavailable(true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("main-unavailable-user--1", Num(c, 29), -1.0, 0.001);
        CheckNear("main-unavailable-kernel--1", Num(c, 30), -1.0, 0.001);
        Check("main-unavailable-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(main-thread-cpu-not-separable)"));
        RealPlayFramePhase.Close("main-unavailable");
    }

    // 镜像分类用例（离线无 Unity 类型）：验证同一遍历规则下 null/其他 owner 落入 other，且三列和 == 总数。
    private static void TestProjectileClassificationMirror(string root)
    {
        Directory.CreateDirectory(root);
        // tag: 0=PlayerController, 1=AIActor, 2=null owner, 3=其他 GameActor
        int[] owners = new int[] { 0, 0, 0, 1, 1, 2, 2, 3, 3, 3 };
        int enemy = 0, player = 0, other = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            if (owners[i] == 0) player++;
            else if (owners[i] == 1) enemy++;
            else other++;
        }
        Check("proj-mirror-sum", enemy + player + other == owners.Length);
        Check("proj-mirror-enemy", enemy == 2);
        Check("proj-mirror-player", player == 3);
        Check("proj-mirror-other-null-and-other-actor", other == 5);
        Check("proj-mirror-other-non-negative", other >= 0);
    }

    private static void TestProjectileCountPaths(string root)
    {
        // 路径 1：正常采样 → enemyProjectiles=7、playerProjectiles=12。
        string normal = Path.Combine(root, "proj-normal");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkProjectileCounts(7, 12, 3);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("proj-normal-47-cols", c.Length == 47);
        CheckNear("proj-normal-enemy", Num(c, 31), 7.0, 0.001);
        CheckNear("proj-normal-player", Num(c, 32), 12.0, 0.001);
        CheckNear("proj-normal-other", Num(c, 33), 3.0, 0.001);
        Check("proj-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(projectile-count-not-separable)"));
        RealPlayFramePhase.Close("proj-normal");
        // 路径 2：不可用（-1,-1）→ 两列 -1 + uncovered。
        string bad = Path.Combine(root, "proj-bad");
        Directory.CreateDirectory(bad);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(bad);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.MarkProjectileCounts(-1, -1, -1);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("proj-bad-enemy--1", Num(c, 31), -1.0, 0.001);
        CheckNear("proj-bad-player--1", Num(c, 32), -1.0, 0.001);
        CheckNear("proj-bad-other--1", Num(c, 33), -1.0, 0.001);
        Check("proj-bad-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(projectile-count-not-separable)"));
        RealPlayFramePhase.Close("proj-bad");
    }

    private static void TestModAllocPaths(string root)
    {
        // 路径 1：正常 +2KB（update 20→40、mod 25→30 内）。
        string normal = Path.Combine(root, "mod-alloc-normal");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetUpdate(T(20), T(40));
        RealPlayFramePhase.TestSetMod(T(25), T(30));
        RealPlayFramePhase.TestSetModAlloc(1024L, 3072L, true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("mod-alloc-normal-47-cols", c.Length == 47);
        CheckNear("mod-alloc-normal-kb", Num(c, 34), 2.0, 0.01);
        Check("mod-alloc-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(mod-alloc-not-separable)"));
        RealPlayFramePhase.Close("mod-alloc-normal");
        // 路径 2：负增量保留符号（-3KB，不标 uncovered）。
        string negative = Path.Combine(root, "mod-alloc-negative");
        Directory.CreateDirectory(negative);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(negative);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetUpdate(T(20), T(40));
        RealPlayFramePhase.TestSetMod(T(25), T(30));
        RealPlayFramePhase.TestSetModAlloc(4096L, 1024L, true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("mod-alloc-negative-kb", Num(c, 34), -3.0, 0.01);
        Check("mod-alloc-negative-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(mod-alloc-not-separable)"));
        RealPlayFramePhase.Close("mod-alloc-negative");
        // 路径 3a：真机情形——mod 区间不与 update 嵌套（mod 100→110，update 20→40）仍写出真实值。
        string nonNested = Path.Combine(root, "mod-alloc-non-nested");
        Directory.CreateDirectory(nonNested);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(nonNested);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetUpdate(T(20), T(40));
        RealPlayFramePhase.TestSetMod(T(100), T(110));
        RealPlayFramePhase.TestSetModAlloc(1024L, 3072L, true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("mod-alloc-non-nested-kb", Num(c, 34), 2.0, 0.01);
        Check("mod-alloc-non-nested-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(mod-alloc-not-separable)"));
        RealPlayFramePhase.Close("mod-alloc-non-nested");
        // 路径 3b：mod marks 缺失（modEnd<0）→ -1 + uncovered。
        string noMarks = Path.Combine(root, "mod-alloc-no-marks");
        Directory.CreateDirectory(noMarks);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(noMarks);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetUpdate(T(20), T(40));
        RealPlayFramePhase.TestSetMod(-1L, -1L);
        RealPlayFramePhase.TestSetModAlloc(1024L, 3072L, true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("mod-alloc-no-marks--1", Num(c, 34), -1.0, 0.001);
        Check("mod-alloc-no-marks-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(mod-alloc-not-separable)"));
        RealPlayFramePhase.Close("mod-alloc-no-marks");
        // 路径 4：取样失败 → -1 + uncovered。
        string unavailable = Path.Combine(root, "mod-alloc-unavailable");
        Directory.CreateDirectory(unavailable);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(unavailable);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetUpdate(T(20), T(40));
        RealPlayFramePhase.TestSetMod(T(25), T(30));
        RealPlayFramePhase.TestSetModAlloc(0L, 0L, false);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("mod-alloc-unavailable--1", Num(c, 34), -1.0, 0.001);
        Check("mod-alloc-unavailable-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(mod-alloc-not-separable)"));
        RealPlayFramePhase.Close("mod-alloc-unavailable");
    }

    private static void TestIoMemoryPaths(string root)
    {
        // 路径 1：正常差分 → ioRead=2KB、ioWrite=1KB、workingSet=2MB。
        string normal = Path.Combine(root, "io-normal");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.TestSetIoSample(0L, 0L, true);
        RealPlayFramePhase.TestSetPageSample(0L, true);
        RealPlayFramePhase.TestSetWorkingSet(1048576L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetIoPrevious(0L, 0L);
        RealPlayFramePhase.TestSetIoSample(2048L, 1024L, true);
        RealPlayFramePhase.TestSetWorkingSet(2097152L, true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("io-normal-47-cols", c.Length == 47);
        CheckNear("io-normal-readKb", Num(c, 35), 2.0, 0.01);
        CheckNear("io-normal-writeKb", Num(c, 36), 1.0, 0.01);
        CheckNear("io-normal-workingSetMb", Num(c, 37), 2.0, 0.01);
        Check("io-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(io-counters-not-separable)"));
        RealPlayFramePhase.Close("io-normal");
        // 路径 2：负增量保留符号（IO 重新计数/回绕）→ 不标 uncovered。
        string negative = Path.Combine(root, "io-negative");
        Directory.CreateDirectory(negative);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(negative);
        RealPlayFramePhase.TestSetIoSample(0L, 0L, true);
        RealPlayFramePhase.TestSetWorkingSet(1048576L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetIoPrevious(4096L, 2048L);
        RealPlayFramePhase.TestSetIoSample(1024L, 512L, true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("io-negative-readKb", Num(c, 35), -3.0, 0.01);
        CheckNear("io-negative-writeKb", Num(c, 36), -1.5, 0.01);
        Check("io-negative-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(io-counters-not-separable)"));
        RealPlayFramePhase.Close("io-negative");
        // 路径 3：调用失败 → 三列 -1 + 两条 uncovered。
        string unavailable = Path.Combine(root, "io-unavailable");
        Directory.CreateDirectory(unavailable);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(unavailable);
        RealPlayFramePhase.TestSetIoSample(0L, 0L, true);
        RealPlayFramePhase.TestSetWorkingSet(0L, true);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.TestSetIoUnavailable(true);
        RealPlayFramePhase.TestSetWorkingSetUnavailable(true);
        RealPlayFramePhase.MarkLateStart(T(50), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("io-unavailable-readKb--1", Num(c, 35), -1.0, 0.001);
        CheckNear("io-unavailable-writeKb--1", Num(c, 36), -1.0, 0.001);
        CheckNear("io-unavailable-workingSetMb--1", Num(c, 37), -1.0, 0.001);
        Check("io-unavailable-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(io-counters-not-separable)"));
        Check("io-unavailable-ws-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(working-set-not-separable)"));
        RealPlayFramePhase.Close("io-unavailable");
    }

    private static void TestProjectileProximityPaths(string root)
    {
        // 路径 1：正常（近距 45.5px、2 发在 64px 内）。
        string normal = Path.Combine(root, "prox-normal");
        Directory.CreateDirectory(normal);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(normal);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkProjectileProximityTests(45.5f, 2, true);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("prox-normal-47-cols", c.Length == 47);
        CheckNear("prox-normal-nearest", Num(c, 38), 45.5, 0.01);
        CheckNear("prox-normal-within64", Num(c, 39), 2.0, 0.001);
        Check("prox-normal-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(projectile-proximity-not-separable)"));
        RealPlayFramePhase.Close("prox-normal");
        // 路径 2：无弹丸（哨兵 -1 与真实值不混；within=0 且有效）。
        string empty = Path.Combine(root, "prox-empty");
        Directory.CreateDirectory(empty);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(empty);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkProjectileProximityTests(-1f, 0, false);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("prox-empty-nearest--1", Num(c, 38), -1.0, 0.001);
        CheckNear("prox-empty-within64-0", Num(c, 39), 0.0, 0.001);
        Check("prox-empty-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(projectile-proximity-not-separable)"));
        RealPlayFramePhase.Close("prox-empty");
        // 路径 3：失败/未采样（不调用）→ 两列 -1 + uncovered。
        string missing = Path.Combine(root, "prox-missing");
        Directory.CreateDirectory(missing);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(missing);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("prox-missing-nearest--1", Num(c, 38), -1.0, 0.001);
        CheckNear("prox-missing-within--1", Num(c, 39), -1.0, 0.001);
        Check("prox-missing-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(projectile-proximity-not-separable)"));
        RealPlayFramePhase.Close("prox-missing");
        // 路径 4：镜像距离公式（已知位置：玩家(0,0)、弹丸(30,40)=50px、(64,0)=64px、(-64,0)=64px）。
        float[] xs = new float[] { 30f, 64f, -64f, 100f };
        float[] ys = new float[] { 40f, 0f, 0f, 0f };
        float nearest = -1f;
        int within = 0;
        for (int i = 0; i < xs.Length; i++)
        {
            float dist = (float)Math.Sqrt(xs[i] * xs[i] + ys[i] * ys[i]);
            if (nearest < 0f || dist < nearest) nearest = dist;
            if (dist <= 64f) within++;
        }
        CheckNear("prox-mirror-nearest", nearest, 50.0, 0.01);
        Check("prox-mirror-within64", within == 3);
        Check("prox-mirror-excludes-100", nearest < 100f);
    }

    private static void TestScenarioPaths(string root)
    {
        // 路径 1：active=1、tick=4。
        string active = Path.Combine(root, "scenario-active");
        Directory.CreateDirectory(active);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(active);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkScenarioFrameTests(1, 4);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("scenario-active-47-cols", c.Length == 47);
        CheckNear("scenario-active-flag", Num(c, 40), 1.0, 0.001);
        CheckNear("scenario-active-tick", Num(c, 41), 4.0, 0.001);
        Check("scenario-active-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(scenario-not-separable)"));
        RealPlayFramePhase.Close("scenario-active");
        // 路径 2：off（active=0/tick=0；默认关时探针也这样写，不是失败）。
        string off = Path.Combine(root, "scenario-off");
        Directory.CreateDirectory(off);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(off);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkScenarioFrameTests(0, 0);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("scenario-off-flag", Num(c, 40), 0.0, 0.001);
        CheckNear("scenario-off-tick", Num(c, 41), 0.0, 0.001);
        Check("scenario-off-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(scenario-not-separable)"));
        RealPlayFramePhase.Close("scenario-off");
        // 路径 3：未采样（无活敌/等待中不调用）→ -1 + uncovered。
        string missing = Path.Combine(root, "scenario-missing");
        Directory.CreateDirectory(missing);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(missing);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("scenario-missing-flag--1", Num(c, 40), -1.0, 0.001);
        CheckNear("scenario-missing-tick--1", Num(c, 41), -1.0, 0.001);
        Check("scenario-missing-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(scenario-not-separable)"));
        RealPlayFramePhase.Close("scenario-missing");
    }

    // #308/#307 新增列语义：armId/命中计数 0 是有效值；-1 才是不可观测（并各自记 uncovered）；
    // 另外守住行序：本帧 Marks 只影响下一次 MarkLateStart 写出的行（off-by-one 负控）。
    private static void TestHitTraceAndArmPaths(string root)
    {
        // 路径 1：armId=0 与全 0 命中计数都是有效读数，不得当成缺失。
        string zeros = Path.Combine(root, "hit-zeros");
        Directory.CreateDirectory(zeros);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(zeros);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkArm(0);
        RealPlayFramePhase.MarkHitTrace(0, 0, 0, 0);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("hit-zeros-47-cols", c.Length == 47);
        Check("hit-zeros-armId", c[42] == "0");
        Check("hit-zeros-damage", c[43] == "0");
        Check("hit-zeros-dieInAir", c[44] == "0");
        Check("hit-zeros-near64", c[45] == "0");
        Check("hit-zeros-postEvents", c[46] == "0");
        Check("hit-zeros-arm-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(arm-id-not-observable)"));
        Check("hit-zeros-hit-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(hit-trace-not-observable)"));
        RealPlayFramePhase.Close("hit-zeros");
        // 路径 2：负 armId ⇒ -1 + uncovered(arm)；命中计数任一负 ⇒ 四列同时 -1 + uncovered(hit)。
        string invalid = Path.Combine(root, "hit-invalid");
        Directory.CreateDirectory(invalid);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(invalid);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkArm(-1);
        RealPlayFramePhase.MarkHitTrace(4, -1, 0, 0);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        c = LastRow();
        CheckNear("hit-invalid-armId--1", Num(c, 42), -1.0, 0.001);
        CheckNear("hit-invalid-damage--1", Num(c, 43), -1.0, 0.001);
        CheckNear("hit-invalid-dieInAir--1", Num(c, 44), -1.0, 0.001);
        CheckNear("hit-invalid-near64--1", Num(c, 45), -1.0, 0.001);
        CheckNear("hit-invalid-postEvents--1", Num(c, 46), -1.0, 0.001);
        Check("hit-invalid-arm-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(arm-id-not-observable)"));
        Check("hit-invalid-hit-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(hit-trace-not-observable)"));
        RealPlayFramePhase.Close("hit-invalid");
        // 路径 3：行序负控——本帧采样写进"本帧闭合时写出的那一行"，不是下一行。
        string order = Path.Combine(root, "hit-order");
        Directory.CreateDirectory(order);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(order);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkArm(0);
        RealPlayFramePhase.MarkHitTrace(0, 0, 0, 0);
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkArm(1);
        RealPlayFramePhase.MarkHitTrace(7, 0, 0, 0);
        RealPlayFramePhase.MarkLateStart(T(80), 3, 3.0f, 33f, false, 0L);
        c = LastRow();
        Check("hit-order-row2-armId", c[42] == "1");
        Check("hit-order-row2-damage", c[43] == "7");
        Check("hit-order-row2-postEvents", c[46] == "0");
        RealPlayFramePhase.Close("hit-order");
        string[] fileRows = ReadRows(order);
        Check("hit-order-two-rows", fileRows.Length == 2);
        Check("hit-order-first-row-arm0", fileRows[0].Split('\t')[42] == "0");
        Check("hit-order-second-row-arm1", fileRows[1].Split('\t')[42] == "1");
    }

    private static void TestRealCpuSample(string dir)
    {
        // 真实调用自身进程（非 mock）：GetCurrentProcess()+GetProcessTimes 必须能取到 >0 的 CPU。
        Directory.CreateDirectory(dir);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(dir);
        RealPlayFramePhase.TestSetCpuSample(0L, 0L, false);
        RealPlayFramePhase.TestSetPageSample(0L, false);
        RealPlayFramePhase.TestSetMainCpuSample(0L, 0L, false);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        long spinStart = System.Diagnostics.Stopwatch.GetTimestamp();
        long spinTicks = System.Diagnostics.Stopwatch.Frequency / 20; // 约 50ms CPU 旋转
        while (System.Diagnostics.Stopwatch.GetTimestamp() - spinStart < spinTicks) { }
        RealPlayFramePhase.MarkLateStart(T(60), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        double realCpu = Num(c, 25) + Num(c, 26);
        Check("cpu-real-self-process-positive", realCpu > 0.0);
        Check("cpu-real-self-process-wall", Num(c, 27) >= 0.0);
        Check("cpu-real-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(cpu-time-not-separable)"));
        Check("page-real-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(page-fault-not-separable)"));
        Check("page-real-non-negative", Num(c, 28) >= 0.0);
        Check("working-set-real-positive", Num(c, 37) > 0.0);
        Check("working-set-real-plausible-mb", Num(c, 37) > 1.0 && Num(c, 37) < 1048576.0);
        Check("main-real-self-thread-positive", Num(c, 29) + Num(c, 30) > 0.0);
        Check("main-real-not-uncovered", !RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(main-thread-cpu-not-separable)"));
        RealPlayFramePhase.Close("cpu-real");
        string statusText = File.ReadAllText(Path.Combine(dir, "phase-trace-status.json"));
        Check("cpu-real-status-last-error-zero", statusText.IndexOf("\"cpuLastError\":0") >= 0);
    }

    private static void TestUnaccountedWaiting(string dir)
    {
        Directory.CreateDirectory(dir);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(dir);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(5));
        // 无 render/update marks；间隔 500ms → compute 仅 lateTail=5 → unaccounted≈495 ≥50% → waiting。
        RealPlayFramePhase.TestSetUpdate(-1, -1);
        RealPlayFramePhase.MarkLateStart(T(500), 2, 2.0f, 33f, false, 0L);
        Check("wait-one-row", RealPlayFramePhase.TestRows == 1);
        string[] c = LastRow();
        Check("wait-classify", c[22] == "waiting-suspected");
        Check("wait-maxPhase-unaccounted", c[21] == "unaccounted");
        Check("wait-postRenderGap--1", Num(c, 11) < 0.0);
        Check("wait-render-missing-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-cpu-not-separable)"));
        Check("wait-sum-total", Math.Abs(Num(c, 13) + Num(c, 12) - Num(c, 2)) <= 1.0);
        RealPlayFramePhase.Close("wait-test");
    }

    private static void TestRenderMissing(string dir)
    {
        Directory.CreateDirectory(dir);
        RealPlayFramePhase.TestReset();
        RealPlayFramePhase.TestOpen(dir);
        RealPlayFramePhase.MarkLateStart(T(0), 1, 1.0f, 33f, false, 0L);
        RealPlayFramePhase.MarkLateEnd(T(10));
        RealPlayFramePhase.TestSetUpdate(T(20), T(30));
        RealPlayFramePhase.MarkLateStart(T(40), 2, 2.0f, 33f, false, 0L);
        string[] c = LastRow();
        Check("norender-renderCpu--1", Num(c, 9) < 0.0);
        Check("norender-postRenderGap--1", Num(c, 11) < 0.0);
        Check("norender-uncovered", RealPlayFramePhase.TestUncovered.Contains("UNCOVERED(render-cpu-not-separable)"));
        Check("norender-sum-total", Math.Abs(Num(c, 13) + Num(c, 12) - Num(c, 2)) <= 1.0);
        RealPlayFramePhase.Close("norender-test");
    }
}
