using System;

// 编译期契约（第 12 轮追加）：`EtgMultiplayerPlugin.TrapSuppressionAllowed` 是 `internal`，所以**必须与产品源
// 一起编译**（同程序集才能看见 internal）——这正是 Main 要求的"编译时引用产品源"，不是反射面、不是 src 改动。
//
// 它钉的是我们刚修掉的那个洞：炮塔"抑制"只允许在**主机在开火（窗口内）且本端能解析这一发**时发生。
// 旧实现等价于永远返回 true ⇒ 客户端会销毁自己的合法弹丸，而主机那一份又解析不出来 ⇒ 炮塔长期空转
// （表现为 `misses>0 且 suppress>0` / `Δsuppress>ΔreplicaTotal` / `authority=1` 却 `replicaTotal` 不涨）。
public static class TrapSuppressionContract
{
    private static int passed;
    private static int failed;

    private static void Case(string name, bool actual, bool expected)
    {
        bool ok = actual == expected;
        if (ok) passed++; else failed++;
        Console.WriteLine("TRAP-SUPPRESSION-CONTRACT-CASE " + name + " expected=" + (expected ? "true" : "false")
            + " actual=" + (actual ? "true" : "false") + " " + (ok ? "OK" : "MISMATCH"));
    }

    public static int Main(string[] args)
    {
        Case("authority-window-open-and-resolvable-allows-suppression",
            EtgMultiplayer.EtgMultiplayerPlugin.TrapSuppressionAllowed(true, true), true);
        // 这就是"上一版那个洞"的反例：窗口开着但本端解析不出这一发 ⇒ **不许**销毁本端那份。
        Case("authority-window-open-but-unresolvable-must-not-suppress",
            EtgMultiplayer.EtgMultiplayerPlugin.TrapSuppressionAllowed(true, false), false);
        Case("no-authority-window-must-not-suppress-resolvable-shot",
            EtgMultiplayer.EtgMultiplayerPlugin.TrapSuppressionAllowed(false, true), false);
        Case("no-window-and-unresolvable-must-not-suppress",
            EtgMultiplayer.EtgMultiplayerPlugin.TrapSuppressionAllowed(false, false), false);
        Console.WriteLine("TRAP-SUPPRESSION-CONTRACT passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
