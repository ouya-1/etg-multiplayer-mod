// #77 观察器离线自证：用**合成读数**逐字段验证 BulletKingObservationVerdicts 的产出。
// 不启动游戏、不进原生、不引用 Unity；由 tests/test_bulletking_presentation.ps1 的 csc 分支编译并运行。
// 断言清单（每字段至少一条最小合成用例 + 负控）：
//   ① N1..N5 每个字段都产出真实数值（observed(...) 或 Gull-only UNCOVERED 戳）；
//   ② 空字段只能是 unobserved(phase-absent:<原因>)：没进房 = never-entered-boss-room，进房没采到 = no-samples；
//   ③ 输入被删/破坏 → MISSING(input-dropped) 或抛错，不得静默 0、不得崩；
//   ④ windowFull = 满本夹具阈值且 exitReason=deadline 才算满窗（阈值不得硬编码）；
//   ⑤ 任何情况下都不得出现 unobserved(not-implemented)。
using System;
using System.Collections.Generic;

internal static class BulletKingObservationVerdictsTests
{
    private static int checkedCount;
    private static readonly List<string> failures = new List<string>();

    private static void Check(bool condition, string name)
    {
        checkedCount++;
        if (!condition) failures.Add(name);
    }

    private static BulletKingReadings HostAllPresent()
    {
        BulletKingReadings r = new BulletKingReadings();
        r.role = "A";
        r.product = "deadbeef(assembly RealPlayProbe.dll 1234B)";
        r.room = "BulletKingRoom01@(0,0)";
        r.samples = 480;
        r.observedSeconds = 120;
        r.budgetSeconds = 120;
        r.exitReason = "deadline";
        r.enteredRoom = true;
        r.introRunning = 1;
        r.introStartFrame = 1200;
        r.introEndFrame = 1420;
        r.clientIntroSprites = 0;
        r.clientIntroPhases = 0;
        r.rootSignature = "bullet_king_idle#4";
        r.rootDistinctClips = 3;
        r.rootClipList = "bullet_king_idle,bullet_king_shoot";
        r.childSignature = "sprites=2;childActive=1;ids=4,5";
        r.toadieSignature = "toadie_idle#2";
        r.scepterSignature = "scepter_idle#1@Toadie";
        r.fightSamples = 400;
        r.toadieSamples = 380;
        r.hatEvents = 1;
        r.scepterDropEvents = 1;
        r.crazedSamples = 12;
        r.crazedClipFirst = "toadie_crazed#0";
        r.deathStarted = 1;
        r.deathOrder = "death>childHidden>throne_fall>lights>throne>retired";
        r.throneFallSamples = 18;
        r.lights = 3;
        r.lightTriple = "1.000,0.800,0.400,1.000/2.50/4.00";
        r.throneCount = 1;
        r.retired = 1;
        r.wallFlags = "collider4=0 collider5=0 walls=1";
        r.wallSamples = 60;
        return r;
    }

    private static void Apply(BulletKingReadings r, out string n1, out string n2, out string n3,
        out string n4, out string n5, out string status, out string notes)
    {
        BulletKingObservationVerdicts.Apply(r, out n1, out n2, out n3, out n4, out n5, out status, out notes);
    }

    private static void AssertFieldObserved(string value, string name)
    {
        Check(value != null && value.StartsWith("observed(", StringComparison.Ordinal), name + " is observed (value=" + value + ")");
    }

    private static void AssertNoStub(string[] fields, string label)
    {
        for (int i = 0; i < fields.Length; i++)
        {
            string field = fields[i] == null ? "<null>" : fields[i];
            Check(field.IndexOf("not-implemented", StringComparison.Ordinal) < 0, label + " field[" + i + "] must not say not-implemented");
            Check(!string.IsNullOrEmpty(fields[i]), label + " field[" + i + "] must not be empty");
        }
    }

    public static int Main()
    {
        string n1, n2, n3, n4, n5, status, notes;

        // ---- 用例 1：host 全相位齐全 → 五个字段全部真实数值，且满窗 -------
        Apply(HostAllPresent(), out n1, out n2, out n3, out n4, out n5, out status, out notes);
        // #317 generic intro material replay exists now, so a host with a running intro is OBSERVED,
        // not unconditionally stamped "gull-only" (that stamp predates the channel).
        AssertFieldObserved(n1, "host N1");
        AssertFieldObserved(n2, "host N2");
        AssertFieldObserved(n3, "host N3");
        AssertFieldObserved(n4, "host N4");
        AssertFieldObserved(n5, "host N5");
        Check(status == BulletKingObservationVerdicts.StatusIncomplete, "status is never PASS (value=" + status + ")");
        Check(notes.IndexOf("concrete=5/5", StringComparison.Ordinal) >= 0, "notes counts 5/5 concrete fields (value=" + notes + ")");
        Check(notes.IndexOf("windowFull=1", StringComparison.Ordinal) >= 0, "notes record a full window (value=" + notes + ")");
        Check(notes.IndexOf("observedSeconds=120", StringComparison.Ordinal) >= 0, "notes record observedSeconds");
        Check(notes.IndexOf("exitReason=deadline", StringComparison.Ordinal) >= 0, "notes record exitReason");
        Check(n2.IndexOf("root=bullet_king_idle#4", StringComparison.Ordinal) >= 0, "N2 carries the real root signature");
        Check(n3.IndexOf("crazedClip=toadie_crazed#0", StringComparison.Ordinal) >= 0, "N3 carries the real crazed clip");
        Check(n4.IndexOf("triple=1.000,0.800,0.400,1.000/2.50/4.00", StringComparison.Ordinal) >= 0, "N4 carries the real light triple");
        Check(n5.IndexOf("collider4=0", StringComparison.Ordinal) >= 0, "N5 carries the real wall collider flags");
        AssertNoStub(new string[] { n1, n2, n3, n4, n5 }, "host");

        // ---- 用例 2：client 端同样的合成读数 → 字段同样真实（N1 仍带 A 类戳） -------
        BulletKingReadings client = HostAllPresent();
        client.role = "B";
        Apply(client, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n1.StartsWith("UNCOVERED(product-gap:client-intro-no-material)", StringComparison.Ordinal)
            && n1.IndexOf("clientIntroSprites=0", StringComparison.Ordinal) >= 0,
            "a client that really saw zero intro sprites is the uncovered case (value=" + n1 + ")");
        BulletKingReadings clientWithMaterial = HostAllPresent();
        clientWithMaterial.role = "B";
        clientWithMaterial.clientIntroSprites = 2;
        clientWithMaterial.clientIntroPhases = 4;
        Apply(clientWithMaterial, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        AssertFieldObserved(n1, "client N1 with replayed intro material");
        AssertFieldObserved(n2, "client N2");
        AssertFieldObserved(n4, "client N4");
        Check(notes.IndexOf("role=B", StringComparison.Ordinal) >= 0, "client notes record the role");

        // ---- 用例 3：进房但该相位都没发生 → 只允许 phase-absent:<具体原因> -------
        BulletKingReadings absent = new BulletKingReadings();
        absent.role = "B";
        absent.samples = 5;
        absent.observedSeconds = 3;
        absent.budgetSeconds = 120;
        absent.exitReason = "disposed";
        absent.enteredRoom = true;
        absent.introRunning = 0;
        absent.fightSamples = 0;
        absent.rootSignature = "-";
        absent.toadieSignature = "-";
        absent.scepterSignature = "-";
        absent.hatEvents = 0;
        absent.crazedSamples = 0;
        absent.deathStarted = 0;
        absent.wallSamples = 0;
        Apply(absent, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n1 == BulletKingObservationVerdicts.Absent("intro-not-started") + " samples=5" || n1.StartsWith(BulletKingObservationVerdicts.Absent("intro-not-started"), StringComparison.Ordinal), "absent N1 names intro-not-started (value=" + n1 + ")");
        Check(n2.StartsWith(BulletKingObservationVerdicts.Absent("no-fight-samples"), StringComparison.Ordinal), "absent N2 names no-fight-samples (value=" + n2 + ")");
        Check(n3.StartsWith(BulletKingObservationVerdicts.Absent("no-toadie"), StringComparison.Ordinal), "absent N3 names no-toadie (value=" + n3 + ")");
        Check(n4.StartsWith(BulletKingObservationVerdicts.Absent("no-death"), StringComparison.Ordinal), "absent N4 names no-death (value=" + n4 + ")");
        Check(n5.StartsWith(BulletKingObservationVerdicts.Absent("wall-not-open"), StringComparison.Ordinal), "absent N5 names wall-not-open (value=" + n5 + ")");
        Check(notes.IndexOf("concrete=0/5", StringComparison.Ordinal) >= 0, "absent notes count 0/5 concrete (value=" + notes + ")");
        Check(notes.IndexOf("windowFull=0", StringComparison.Ordinal) >= 0, "a disposed 3s window is not full (value=" + notes + ")");
        AssertNoStub(new string[] { n1, n2, n3, n4, n5 }, "absent");

        // ---- 用例 4：观察器从未进房 → 五个字段 must be never-entered-boss-room -------
        BulletKingReadings neverEntered = new BulletKingReadings();
        neverEntered.role = "A";
        neverEntered.samples = 0;
        neverEntered.budgetSeconds = 120;
        neverEntered.exitReason = "deadline";
        neverEntered.enteredRoom = false;
        Apply(neverEntered, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n1 == BulletKingObservationVerdicts.NeverEntered, "never-entered N1 (value=" + n1 + ")");
        Check(n2 == BulletKingObservationVerdicts.NeverEntered, "never-entered N2");
        Check(n3 == BulletKingObservationVerdicts.NeverEntered, "never-entered N3");
        Check(n4 == BulletKingObservationVerdicts.NeverEntered, "never-entered N4");
        Check(n5 == BulletKingObservationVerdicts.NeverEntered, "never-entered N5");
        Check(BulletKingObservationVerdicts.NeverEntered == "unobserved(phase-absent:never-entered-boss-room)", "never-entered marker text is exact");
        Check(notes.IndexOf("enteredRoom=0", StringComparison.Ordinal) >= 0, "never-entered notes record enteredRoom=0");

        // ---- 用例 5：进了房但一次都没采到 → no-samples（不是 never-entered） -------
        BulletKingReadings noSamples = new BulletKingReadings();
        noSamples.role = "B";
        noSamples.samples = 0;
        noSamples.budgetSeconds = 120;
        noSamples.exitReason = "disposed";
        noSamples.enteredRoom = true;
        Apply(noSamples, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n1 == BulletKingObservationVerdicts.NoSamples && n5 == BulletKingObservationVerdicts.NoSamples, "entered-but-no-samples uses the no-samples marker");
        Check(BulletKingObservationVerdicts.NoSamples == "unobserved(phase-absent:no-samples)", "no-samples marker text is exact");

        // ---- 用例 6：windowFull 必须是「满本夹具阈值 + deadline」两条都满足 -------
        Check(BulletKingObservationVerdicts.WindowFull(120, "deadline", 120) == 1, "windowFull=1 when observed==budget and deadline");
        Check(BulletKingObservationVerdicts.WindowFull(119, "deadline", 120) == 0, "windowFull=0 when one second short");
        Check(BulletKingObservationVerdicts.WindowFull(200, "disposed", 120) == 0, "windowFull=0 when disposed even if long");
        Check(BulletKingObservationVerdicts.WindowFull(0, "deadline", 0) == 0, "windowFull=0 when budget is unknown (never hardcoded)");

        // ---- 负控 1：删掉 N2 的根签名输入 → 显式 MISSING -------
        BulletKingReadings brokenN2 = HostAllPresent();
        brokenN2.rootSignature = null;
        Apply(brokenN2, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n2.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N2 marks input-dropped (value=" + n2 + ")");
        Check(n2.IndexOf("observed(", StringComparison.Ordinal) < 0, "negative N2 does not claim observed");

        // ---- 负控 2：N5 的墙字段被置 null → 显式 MISSING -------
        BulletKingReadings brokenN5 = HostAllPresent();
        brokenN5.wallFlags = null;
        Apply(brokenN5, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n5.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N5 marks input-dropped (value=" + n5 + ")");

        // ---- 负控 3：非法计数（负值）→ 显式 MISSING，不得当 0 静默通过 -------
        BulletKingReadings brokenN4 = HostAllPresent();
        brokenN4.lights = -1;
        Apply(brokenN4, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n4.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N4 marks invalid counter (value=" + n4 + ")");
        BulletKingReadings brokenN3 = HostAllPresent();
        brokenN3.hatEvents = -1;
        Apply(brokenN3, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n3.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N3 marks invalid counter (value=" + n3 + ")");

        // ---- 负控 4：读数对象本身为空 → 必须抛错 -------
        bool threw = false;
        try { Apply(null, out n1, out n2, out n3, out n4, out n5, out status, out notes); }
        catch (ArgumentNullException) { threw = true; }
        Check(threw, "null readings raise ArgumentNullException");

        // ---- 用例 7：throneCount 未知(-1) 但死亡已开始 → 仍给出真实数值 -------
        BulletKingReadings unknownThrone = HostAllPresent();
        unknownThrone.throneCount = -1;
        Apply(unknownThrone, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        AssertFieldObserved(n4, "unknown-throne N4");
        Check(n4.IndexOf("throne=-1", StringComparison.Ordinal) >= 0, "N4 records the unknown throne as -1 rather than 0");

        Console.WriteLine("checked=" + checkedCount + " passed=" + (checkedCount - failures.Count) + " failed=[" + string.Join(", ", failures.ToArray()) + "]");
        return failures.Count == 0 ? 0 : 1;
    }
}
