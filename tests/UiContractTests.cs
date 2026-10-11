using System;
using System.Collections.Generic;
using EtgMultiplayer;

// UI 表现层合同测试（2026-09-19 本轮）。
//
// 覆盖三件事：
//   1. 文本适配纯函数：SteamRoster.FitDisplayWidth（名单/四格面板防长名撑爆版面）、
//      ClipboardText.Clean（粘贴进地址框的内容清洗）。
//   2. 回归：SteamRoster.CleanName 与 SteamJoinTargets.Classify 的关键条目
//      （FitDisplayWidth 与它们同文件，防误伤既有合同）。
//   3. 源码守卫（test_ui_contracts.ps1）：玩家可见通知一律走 UiSkin（深底金边/像素骨框），
//      不许再出现 GUI.skin.box 白底系统样式；四格面板必须挂 OnGUI 且主机/客户端同数据源。
public static class UiContractTests
{
    private static int failures;
    private static readonly List<string> lines = new List<string>();

    private static void Check(bool ok, string what)
    {
        lines.Add((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    public static int Run(string outputDirectory)
    {
        FitDisplayWidthContracts();
        ClipboardCleanContracts();
        RosterRegression();
        JoinTargetRegression();
        return failures;
    }

    private static void FitDisplayWidthContracts()
    {
        // null / 空 / 短文本原样返回
        Check(SteamRoster.FitDisplayWidth(null, 8) == null, "FitDisplayWidth(null) stays null");
        Check(SteamRoster.FitDisplayWidth("", 8) == "", "FitDisplayWidth(empty) stays empty");
        Check(SteamRoster.FitDisplayWidth("abc", 8) == "abc", "short ascii stays whole");
        // ASCII 按宽度 1 截断并补省略号
        string cut = SteamRoster.FitDisplayWidth("abcdefghij", 8);
        Check(cut == "abcdefg" + "…", "ascii cut at width 8: " + cut);
        // CJK 按宽度 2 截断
        string cjk = SteamRoster.FitDisplayWidth("中中中中", 6);
        Check(cjk == "中中" + "…", "cjk cut at width 6: " + cjk);
        // 恰好在宽度内的 CJK 不截
        Check(SteamRoster.FitDisplayWidth("中中中", 6) == "中中中", "cjk exactly within width stays whole");
        // 混合宽度
        string mix = SteamRoster.FitDisplayWidth("abc中defg", 8);
        Check(mix == "abc中de" + "…", "mixed cut: " + mix);
        // 附加了状态后缀（（你）（房主）（重连中））之后仍要能截断
        string suffix = SteamRoster.FitDisplayWidth("longname（房主）（你）（重连中）", 20);
        Check(suffix.Length < "longname（房主）（你）（重连中）".Length && suffix.EndsWith("…", StringComparison.Ordinal),
            "suffixed long name truncates: " + suffix);
        // 宽度上限过小不崩、不空串爆炸
        Check(SteamRoster.FitDisplayWidth("中文", 1) == "中文", "width below 2 is passed through");
    }

    private static void ClipboardCleanContracts()
    {
        Check(ClipboardText.Clean(null) == "", "clean(null) is empty");
        Check(ClipboardText.Clean("") == "", "clean(empty) is empty");
        Check(ClipboardText.Clean("109775241969001753") == "109775241969001753",
            "steam lobby id passes through");
        Check(ClipboardText.Clean("  192.168.1.5:7777 \r\n") == "192.168.1.5:7777",
            "trailing newline and spaces trimmed");
        Check(ClipboardText.Clean("ab\tcd\nef\u0007") == "abcdef", "control characters removed");
        Check(ClipboardText.Clean(new string('a', 200)).Length == ClipboardText.MaxPasteLength,
            "oversized paste capped at MaxPasteLength");
    }

    private static void RosterRegression()
    {
        Check(SteamRoster.CleanName(null) == SteamRoster.UnknownName, "clean(null) yields placeholder");
        Check(SteamRoster.CleanName("bad\u0007name").IndexOf('\u0007') < 0, "clean strips control chars");
        Check(SteamRoster.CleanName(new string('a', 40)).Length <= SteamRoster.MaxNameLength,
            "clean caps stored name length");
    }

    private static void JoinTargetRegression()
    {
        // 与 R13 套件同源的关键判据：同一个地址框既收 IP 也收 Steam 房间号；
        // 粘贴清洗不能改变这些分类结果。
        Check(SteamJoinTargets.Classify("127.0.0.1:7777") == SteamJoinTarget.IpAddress,
            "ip with port classifies as IP");
        Check(SteamJoinTargets.Classify("109775241969001753") == SteamJoinTarget.SteamLobbyId,
            "decimal lobby id classifies as Steam");
        Check(SteamJoinTargets.Classify("") == SteamJoinTarget.Invalid,
            "empty target is invalid");
        Check(SteamJoinTargets.Classify(ClipboardText.Clean(" 109775241969001753 \n")) == SteamJoinTarget.SteamLobbyId,
            "cleaned paste still classifies as Steam lobby id");
    }

    public static string Report()
    {
        return string.Join(Environment.NewLine, lines.ToArray());
    }
}
