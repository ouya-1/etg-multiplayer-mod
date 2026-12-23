// #83 离线门：#83 驱动的纯函数单测（不含 Unity/游戏程序集）。
//
// 由 etg-test-lab/offline/Session/test_glitchbeholster_offline.ps1 从 etg-test-lab/offline/World/RealPlayBossPresentationGlitchBeholster.cs 的
// "offline-gate pure functions" 标记区间原样抽出，与真实驱动同一份源码编译，因此这里的断言不是
// 对另一份复制品的检查。
//
// 退出码 0 = 全部 PASS；非 0 = 至少一条 FAIL（突变用例靠这一点拒绝）。
using System;
using System.Collections.Generic;

public static class GlitchBeholsterCaseTests
{
    private static int failures;
    private static int passes;

    private static void Check(string name, bool ok, string expected, string observed)
    {
        if (ok) { passes++; Console.WriteLine("PASS " + name); return; }
        failures++;
        Console.WriteLine("FAIL " + name + ": expected " + expected + ", got " + observed);
    }

    private static string CasesText(string[] cases)
    {
        return cases == null ? "<null>" : String.Join(",", cases);
    }

    private static void ParseCasesContract()
    {
        string problem;
        string[] all = RealPlayProbe.BossIntroGlitchBeholsterParseCases(null, out problem);
        Check("parse.all-null", all != null && all.Length == 3 && problem == null,
            "control,single,pair", CasesText(all) + " problem=" + (problem ?? "-"));
        string[] explicitAll = RealPlayProbe.BossIntroGlitchBeholsterParseCases("all", out problem);
        Check("parse.all-word", explicitAll != null && explicitAll.Length == 3,
            "3 cases", CasesText(explicitAll));
        string[] one = RealPlayProbe.BossIntroGlitchBeholsterParseCases("pair", out problem);
        Check("parse.single-case", one != null && one.Length == 1 && one[0] == "pair",
            "pair", CasesText(one));
        string[] two = RealPlayProbe.BossIntroGlitchBeholsterParseCases("pair,single", out problem);
        Check("parse.order-preserved", two != null && two.Length == 2 && two[0] == "pair" && two[1] == "single",
            "pair,single", CasesText(two));
        string[] dedup = RealPlayProbe.BossIntroGlitchBeholsterParseCases("pair,pair,control", out problem);
        Check("parse.dedup", dedup != null && dedup.Length == 2,
            "2 distinct cases", CasesText(dedup));
        string[] unknown = RealPlayProbe.BossIntroGlitchBeholsterParseCases("pair,n3", out problem);
        Check("parse.unknown-refused", unknown == null && problem != null && problem.IndexOf("unknown") >= 0,
            "null + unknown problem", CasesText(unknown) + " problem=" + (problem ?? "-"));
        string[] empty = RealPlayProbe.BossIntroGlitchBeholsterParseCases(" , ", out problem);
        Check("parse.empty-refused", empty == null && problem != null,
            "null + problem", CasesText(empty));
    }

    private static void CaseShapeContract()
    {
        Check("room.control", RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("control")
            == "etgm-glitch-control", "etgm-glitch-control",
            RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("control") ?? "<null>");
        Check("room.pair", RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("pair")
            == "DoubleBeholsterRoom01", "DoubleBeholsterRoom01",
            RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("pair") ?? "<null>");
        Check("room.single", RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("single")
            == "DoubleBeholsterRoom01", "DoubleBeholsterRoom01",
            RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("single") ?? "<null>");
        Check("room.unknown", RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("n1") == null,
            "<null>", RealPlayProbe.BossIntroGlitchBeholsterRoomNameForCase("n1") ?? "<null>");
        Check("needs.pair", RealPlayProbe.BossIntroGlitchBeholsterCaseNeedsGlitch("pair"),
            "true", RealPlayProbe.BossIntroGlitchBeholsterCaseNeedsGlitch("pair").ToString());
        Check("needs.control", !RealPlayProbe.BossIntroGlitchBeholsterCaseNeedsGlitch("control"),
            "false", RealPlayProbe.BossIntroGlitchBeholsterCaseNeedsGlitch("control").ToString());
        Check("bodies.pair", RealPlayProbe.BossIntroGlitchBeholsterCaseBodies("pair") == 2,
            "2", RealPlayProbe.BossIntroGlitchBeholsterCaseBodies("pair").ToString());
        Check("bodies.single", RealPlayProbe.BossIntroGlitchBeholsterCaseBodies("single") == 1,
            "1", RealPlayProbe.BossIntroGlitchBeholsterCaseBodies("single").ToString());
        Check("bodies.control", RealPlayProbe.BossIntroGlitchBeholsterCaseBodies("control") == 2,
            "2", RealPlayProbe.BossIntroGlitchBeholsterCaseBodies("control").ToString());
    }

    private static void IndependentMaterialContract()
    {
        const string glitch = "Brave/Internal/Glitch";
        Check("independent.pair-distinct",
            RealPlayProbe.BossIntroGlitchBeholsterBodyMaterialIsIndependent(11, 22, 33, true, glitch),
            "true", "one body's own material");
        Check("independent.prefab-shared-refused",
            !RealPlayProbe.BossIntroGlitchBeholsterBodyMaterialIsIndependent(33, 22, 33, true, glitch),
            "false", "same material as the prefab");
        Check("independent.sibling-shared-refused",
            !RealPlayProbe.BossIntroGlitchBeholsterBodyMaterialIsIndependent(11, 11, 33, true, glitch),
            "false", "same material as its sibling");
        Check("independent.override-required",
            !RealPlayProbe.BossIntroGlitchBeholsterBodyMaterialIsIndependent(11, 22, 33, false, glitch),
            "false", "usesOverrideMaterial false");
        Check("independent.shader-required",
            !RealPlayProbe.BossIntroGlitchBeholsterBodyMaterialIsIndependent(11, 22, 33, true, "Sprites/Default"),
            "false", "not the Glitch shader");
        Check("independent.single-body",
            RealPlayProbe.BossIntroGlitchBeholsterBodyMaterialIsIndependent(11, 0, 33, true, glitch),
            "true", "single body, no sibling");
    }

    private static void ClientGapContract()
    {
        const string glitch = "Brave/Internal/Glitch";
        Check("gap.pending-pair",
            RealPlayProbe.BossIntroGlitchBeholsterClientGapPending("pair", false, "Sprites/Default", false),
            "true", "client replica without the native glitch state");
        Check("gap.closed-pair",
            !RealPlayProbe.BossIntroGlitchBeholsterClientGapPending("pair", true, glitch, true),
            "false", "client replica carries the full native glitch state");
        Check("gap.control-never",
            !RealPlayProbe.BossIntroGlitchBeholsterClientGapPending("control", false, "Sprites/Default", false),
            "false", "control case must never be a product gap");
        Check("gap.partial-is-pending",
            RealPlayProbe.BossIntroGlitchBeholsterClientGapPending("single", false, glitch, true),
            "true", "shader but no override flag");
    }

    private static void AliveContract()
    {
        Check("alive.living", RealPlayProbe.BossIntroGlitchBeholsterBodyAlive(false, 825f),
            "true", "a living boss body is measurable");
        Check("alive.dead-refused", !RealPlayProbe.BossIntroGlitchBeholsterBodyAlive(true, 0f),
            "false", "a corpse is not a presentation sample");
        Check("alive.zero-refused", !RealPlayProbe.BossIntroGlitchBeholsterBodyAlive(false, 0f),
            "false", "health 0 is not a presentation sample even if the flag lags");
        Check("alive.negative-refused", !RealPlayProbe.BossIntroGlitchBeholsterBodyAlive(false, -1f),
            "false", "negative health is not alive");
    }

    public static int Main(string[] args)
    {
        ParseCasesContract();
        CaseShapeContract();
        IndependentMaterialContract();
        ClientGapContract();
        AliveContract();
        Console.WriteLine("SUMMARY pass=" + passes + " fail=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
