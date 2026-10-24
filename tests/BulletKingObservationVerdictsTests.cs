// #77 观察器离线自证：用**合成读数**逐字段验证 BulletKingObservationVerdicts 的产出。
// 不启动游戏、不进原生、不引用 Unity；由 tests/test_bulletking_presentation.ps1 的 csc 分支编译并运行。
// 断言清单（每字段至少一条最小合成用例 + 负控）：
//   N1..N5 每个字段都产出真实数值（observed(...) 或 UNCOVERED(...)）；
//   空字段只能是 unobserved(phase-absent)；输入被删/破坏 → MISSING(input-dropped) 或抛错；
//   任何情况下都不得出现 unobserved(not-implemented)。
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
        r.samples = 240;
        r.observedSeconds = 118.5f;
        r.introRunning = 1;
        r.introStartFrame = 1200;
        r.introEndFrame = 1420;
        r.clientIntroSprites = 0;
        r.clientIntroPhases = 0;
        r.rootSignature = "bullet_king_idle#4";
        r.rootDistinctClips = 3;
        r.childSignature = "king_spin#1";
        r.toadieSignature = "toadie_idle#2";
        r.scepterSignature = "scepter_idle#1";
        r.fightSamples = 200;
        r.hatEvents = 1;
        r.scepterDropEvents = 1;
        r.crazedSamples = 12;
        r.crazedClipFirst = "toadie_crazed#0";
        r.deathStarted = 1;
        r.deathOrder = "death(throne_idle)>throne_fall(throne_death)>lights(3)>throne(1)>retired";
        r.throneFallSamples = 18;
        r.lights = 3;
        r.lightTriple = "1.000,0.800,0.400,1.000/2.50/4.00";
        r.throneCount = 1;
        r.retired = 1;
        r.wallFlags = "colliders4=0 colliders5=0";
        r.wallSamples = 30;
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

        // ---- 用例 1：host 全相位齐全 → 五个字段全部真实数值 ----
        Apply(HostAllPresent(), out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n1 != null && n1.StartsWith(BulletKingObservationVerdicts.GullOnlyGap, StringComparison.Ordinal), "host N1 carries the Gull-only UNCOVERED stamp (value=" + n1 + ")");
        AssertFieldObserved(n2, "host N2");
        AssertFieldObserved(n3, "host N3");
        AssertFieldObserved(n4, "host N4");
        AssertFieldObserved(n5, "host N5");
        Check(status == BulletKingObservationVerdicts.StatusIncomplete, "status is never PASS (value=" + status + ")");
        Check(notes.IndexOf("concrete=5/5", StringComparison.Ordinal) >= 0, "notes counts 5/5 concrete fields (value=" + notes + ")");
        Check(n2.IndexOf("root=bullet_king_idle#4", StringComparison.Ordinal) >= 0, "N2 carries the real root signature");
        Check(n3.IndexOf("crazedClip=toadie_crazed#0", StringComparison.Ordinal) >= 0, "N3 carries the real crazed clip");
        Check(n4.IndexOf("triple=1.000,0.800,0.400,1.000/2.50/4.00", StringComparison.Ordinal) >= 0, "N4 carries the real light triple");
        Check(n5.IndexOf("colliders4=0", StringComparison.Ordinal) >= 0, "N5 carries the real wall collider flags");
        AssertNoStub(new string[] { n1, n2, n3, n4, n5 }, "host");

        // ---- 用例 2：client 端同样的合成读数 → 字段同样有真实数值（N1 仍带 A 类戳） ----
        BulletKingReadings client = HostAllPresent();
        client.role = "B";
        client.introRunning = 1;
        client.clientIntroSprites = 0;
        Apply(client, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n1.StartsWith(BulletKingObservationVerdicts.GullOnlyGap, StringComparison.Ordinal) && n1.IndexOf("clientIntroSprites=0", StringComparison.Ordinal) >= 0, "client N1 records zero client intro sprites (value=" + n1 + ")");
        AssertFieldObserved(n2, "client N2");
        AssertFieldObserved(n4, "client N4");
        Check(notes.IndexOf("role=B", StringComparison.Ordinal) >= 0, "client notes record the role");

        // ---- 用例 3：该相位确实没发生 → 只允许 unobserved(phase-absent) ----
        BulletKingReadings absent = new BulletKingReadings();
        absent.role = "B";
        absent.samples = 5;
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
        string phaseAbsent = BulletKingObservationVerdicts.PhaseAbsent;
        Check(n1.StartsWith(phaseAbsent, StringComparison.Ordinal), "absent N1 is phase-absent (value=" + n1 + ")");
        Check(n2.StartsWith(phaseAbsent, StringComparison.Ordinal), "absent N2 is phase-absent (value=" + n2 + ")");
        Check(n3.StartsWith(phaseAbsent, StringComparison.Ordinal), "absent N3 is phase-absent (value=" + n3 + ")");
        Check(n4.StartsWith(phaseAbsent, StringComparison.Ordinal), "absent N4 is phase-absent (value=" + n4 + ")");
        Check(n5.StartsWith(phaseAbsent, StringComparison.Ordinal), "absent N5 is phase-absent (value=" + n5 + ")");
        Check(notes.IndexOf("concrete=0/5", StringComparison.Ordinal) >= 0, "absent notes count 0/5 concrete (value=" + notes + ")");
        AssertNoStub(new string[] { n1, n2, n3, n4, n5 }, "absent");

        // ---- 负控 1：删掉 N2 的根签名输入 → 显式 MISSING，不得静默成 observed ----
        BulletKingReadings brokenN2 = HostAllPresent();
        brokenN2.rootSignature = null;
        Apply(brokenN2, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n2.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N2 marks input-dropped (value=" + n2 + ")");
        Check(n2.IndexOf("observed(", StringComparison.Ordinal) < 0, "negative N2 does not claim observed");

        // ---- 负控 2：N5 的墙字段被置 null → 显式 MISSING ----
        BulletKingReadings brokenN5 = HostAllPresent();
        brokenN5.wallFlags = null;
        Apply(brokenN5, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n5.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N5 marks input-dropped (value=" + n5 + ")");

        // ---- 负控 3：非法计数（负值）→ 显式 MISSING，不得当成 0 静默通过 ----
        BulletKingReadings brokenN4 = HostAllPresent();
        brokenN4.lights = -1;
        Apply(brokenN4, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n4.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N4 marks invalid counter (value=" + n4 + ")");
        BulletKingReadings brokenN3 = HostAllPresent();
        brokenN3.hatEvents = -1;
        Apply(brokenN3, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        Check(n3.IndexOf(BulletKingObservationVerdicts.InputMissing, StringComparison.Ordinal) >= 0, "negative N3 marks invalid counter (value=" + n3 + ")");

        // ---- 负控 4：读数对象本身为空 → 必须抛错（不是静默 0、不是崩） ----
        bool threw = false;
        try { Apply(null, out n1, out n2, out n3, out n4, out n5, out status, out notes); }
        catch (ArgumentNullException) { threw = true; }
        Check(threw, "null readings raise ArgumentNullException");

        // ---- 用例 4：throneCount 未知(-1) 但死亡已开始 → 仍应给出真实数值 ----
        BulletKingReadings unknownThrone = HostAllPresent();
        unknownThrone.throneCount = -1;
        Apply(unknownThrone, out n1, out n2, out n3, out n4, out n5, out status, out notes);
        AssertFieldObserved(n4, "unknown-throne N4");
        Check(n4.IndexOf("throne=-1", StringComparison.Ordinal) >= 0, "N4 records the unknown throne as -1 rather than 0");

        Console.WriteLine("checked=" + checkedCount + " passed=" + (checkedCount - failures.Count) + " failed=[" + string.Join(", ", failures.ToArray()) + "]");
        return failures.Count == 0 ? 0 : 1;
    }
}
