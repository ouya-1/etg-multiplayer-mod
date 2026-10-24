// #83 故障双魔眼离线门单元测试：GlitchBeholsterRules 的纯规则（无 Unity/游戏程序集）。
//
// 由 tests/test_glitchbeholster_material_offline.ps1 与 src/EtgMultiplayerGlitchBeholsterRules.cs
// 一起用 csc -langversion:5 编译后运行；断言的对象是**产品实际引用的那一份规则源码**，不是复制品。
//
// 退出码 0 = 全部 PASS；非 0 = 至少一条 FAIL（离线门的 5 个突变用例靠"非 0 + FAIL 行"拒绝）。
using System;

public static class GlitchBeholsterMaterialRulesTests
{
    private static int failures;
    private static int passes;

    private static void Check(string name, bool ok, string expected, string observed)
    {
        if (ok) { passes++; Console.WriteLine("PASS " + name); return; }
        failures++;
        Console.WriteLine("FAIL " + name + ": expected " + expected + ", got " + observed);
    }

    private static string Show(string value)
    {
        return value == null ? "<null>" : value;
    }

    // 与原生 BeholsterController.cs:71 / :76 的字面量必须逐字符一致：
    // 房名变一个字符 ⇒ 触发不了；shader 名变一个字符 ⇒ ShaderCache.Acquire 拿不到，画面静默退回默认材质。
    private static void ConstantsContract()
    {
        Check("const.roomName", EtgMultiplayer.GlitchBeholsterRules.RoomName == "DoubleBeholsterRoom01",
            "DoubleBeholsterRoom01", Show(EtgMultiplayer.GlitchBeholsterRules.RoomName));
        Check("const.shaderName", EtgMultiplayer.GlitchBeholsterRules.ShaderName == "Brave/Internal/Glitch",
            "Brave/Internal/Glitch", Show(EtgMultiplayer.GlitchBeholsterRules.ShaderName));
    }

    private static void RoomNameContract()
    {
        Check("room.exact", EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName("DoubleBeholsterRoom01"),
            "true", "false");
        Check("room.null", !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName(null), "false", "true");
        Check("room.empty", !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName(""), "false", "true");
        Check("room.case-sensitive",
            !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName("doublebeholsterroom01"), "false", "true");
        Check("room.leading-space",
            !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName(" DoubleBeholsterRoom01"), "false", "true");
        Check("room.trailing-suffix",
            !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName("DoubleBeholsterRoom01x"), "false", "true");
        Check("room.prefix-only",
            !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName("DoubleBeholsterRoom"), "false", "true");
        Check("room.wrapped",
            !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName("XDoubleBeholsterRoom01"), "false", "true");
        Check("room.control-name",
            !EtgMultiplayer.GlitchBeholsterRules.IsGlitchRoomName("etgm-glitch-control"), "false", "true");
    }

    private static void ShouldApplyContract()
    {
        Check("apply.client-both-exact",
            EtgMultiplayer.GlitchBeholsterRules.ShouldApply(true, true, "DoubleBeholsterRoom01"), "true", "false");
        Check("apply.host-skipped",
            !EtgMultiplayer.GlitchBeholsterRules.ShouldApply(false, true, "DoubleBeholsterRoom01"), "false", "true");
        Check("apply.non-beholster-skipped",
            !EtgMultiplayer.GlitchBeholsterRules.ShouldApply(true, false, "DoubleBeholsterRoom01"), "false", "true");
        Check("apply.null-room-skipped",
            !EtgMultiplayer.GlitchBeholsterRules.ShouldApply(true, true, null), "false", "true");
        Check("apply.other-room-skipped",
            !EtgMultiplayer.GlitchBeholsterRules.ShouldApply(true, true, "BossRoom01"), "false", "true");
    }

    public static int Main()
    {
        ConstantsContract();
        RoomNameContract();
        ShouldApplyContract();
        Console.WriteLine("SUMMARY passes=" + passes + " failures=" + failures);
        if (failures == 0) return 0;
        return 1;
    }
}
