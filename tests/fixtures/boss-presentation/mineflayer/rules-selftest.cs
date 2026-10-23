// #87 离线判据门：编译 tests/RealPlayBossPresentationMineflayerRules.cs + 本文件，运行本文件。
// 正控：每条规则在真实形态的样本上给出 expected；负控：同一条规则在变异样本上必须翻转。
// 任何一条负控没被拒绝 => exit 1（判据不是恒真）。wrapper -ValidateOnly 调用它。
using System;
using System.Collections.Generic;

public static class MineflayerRulesSelfTest
{
    private static int checks, failures;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) { failures++; Console.WriteLine("FAIL " + label); }
    }

    private static void Rule(string name, bool positive, bool mutated)
    {
        Check(positive, name + " positive");
        Check(!mutated, name + " mutation rejected");
    }

    private static List<int> Ids(params int[] values)
    {
        return new List<int>(values);
    }

    public static int Main()
    {
        // 常量必须与产品/原版来源一致（改常量改不出"通过"）。
        Check(MineflayerPresentationRules.BossGuid == "8b0dd96e2fe74ec7bebc1bc689c0008a", "boss guid literal");
        Check(MineflayerPresentationRules.MineGuid == "566ecca5f3b04945ac6ce1f26dedbf4f", "mine guid literal");
        Check(MineflayerPresentationRules.CountdownPath == "$etgm-mine-flayer/countdown/", "countdown path literal");
        Check(MineflayerPresentationRules.BellAnchorX == -0.375f && MineflayerPresentationRules.BellAnchorY == -0.125f, "bell anchor literal (pixel offset / 16)");
        Check(MineflayerPresentationRules.BellDeathSource == "Bell Death", "bell death source literal");

        // SameIds
        Rule("same ids",
            MineflayerPresentationRules.SameIds(Ids(11, 12, 13), Ids(13, 11, 12)),
            MineflayerPresentationRules.SameIds(Ids(11, 12, 13), Ids(11, 12)));
        Rule("same ids duplicate",
            !MineflayerPresentationRules.SameIds(Ids(11, 11), Ids(11, 12)),
            MineflayerPresentationRules.SameIds(Ids(11, 11), Ids(11, 11)));
        Rule("same ids empty",
            !MineflayerPresentationRules.SameIds(new List<int>(), new List<int>()),
            MineflayerPresentationRules.SameIds(new List<int>(), new List<int>()));

        // MissingIds / SubsetIds
        Check(MineflayerPresentationRules.MissingIds(Ids(11, 12, 13), Ids(11, 13)).Count == 1, "missing ids positive");
        Check(MineflayerPresentationRules.MissingIds(Ids(11, 12), Ids(11, 12)).Count == 0, "missing ids none");
        Check(!MineflayerPresentationRules.SubsetIds(Ids(11, 14), Ids(11, 12)), "subset mutation rejected");
        Check(MineflayerPresentationRules.SubsetIds(Ids(11, 12), Ids(11, 12, 13)), "subset positive");

        // BellCountMatches
        Rule("bell count matches",
            MineflayerPresentationRules.BellCountMatches(3, 3),
            MineflayerPresentationRules.BellCountMatches(2, 3));
        Check(!MineflayerPresentationRules.BellCountMatches(0, 0), "zero configured rejected");
        Check(!MineflayerPresentationRules.BellCountMatches(33, 33), "over cap rejected");

        // AnchorMatches（原版自己的 (-6,-2) 像素 = (-0.375,-0.125) 单位）
        Rule("anchor matches",
            MineflayerPresentationRules.AnchorMatches(51.625f, 59.875f, 52f, 60f),
            MineflayerPresentationRules.AnchorMatches(52.5f, 59.875f, 52f, 60f));
        Check(!MineflayerPresentationRules.AnchorMatches(float.NaN, 58f, 52f, 60f), "anchor nan rejected");


        // RingFollows
        Rule("ring follows",
            MineflayerPresentationRules.RingFollows(10f, 20f, 9.5f, 20.25f, -0.5f, 0.25f),
            MineflayerPresentationRules.RingFollows(10f, 20f, 9.5f, 20.8f, -0.5f, 0.25f));
        Check(!MineflayerPresentationRules.RingFollows(10f, 20f, 9.5f, 20.25f, float.PositiveInfinity, 0.25f), "ring inf offset rejected");

        // RemovalWithin
        Rule("removal within",
            MineflayerPresentationRules.RemovalWithin(100, 180),
            MineflayerPresentationRules.RemovalWithin(100, 221));
        Check(!MineflayerPresentationRules.RemovalWithin(-1, 10), "removal missing host frame rejected");
        Check(!MineflayerPresentationRules.RemovalWithin(100, 90), "removal before host rejected");

        // TrailCountMatches / DrawnSequenceKnown
        Rule("trail count",
            MineflayerPresentationRules.TrailCountMatches(64, 64),
            MineflayerPresentationRules.TrailCountMatches(64, 62));
        Check(!MineflayerPresentationRules.TrailCountMatches(0, 0), "trail empty rejected");
        Rule("drawn sequence",
            MineflayerPresentationRules.DrawnSequenceKnown(7, 9),
            MineflayerPresentationRules.DrawnSequenceKnown(10, 9));
        Check(!MineflayerPresentationRules.DrawnSequenceKnown(0, 9), "drawn zero rejected");
        Check(!MineflayerPresentationRules.DrawnSequenceKnown(1, 0), "host no sequence rejected");

        // 距离/有限性
        Check(Math.Abs(MineflayerPresentationRules.Distance(0f, 0f, 3f, 4f) - 5f) < 1e-4f, "distance 3-4-5");
        Check(!MineflayerPresentationRules.Finite(float.NaN) && !MineflayerPresentationRules.Finite(float.NegativeInfinity), "finite rejects nan/inf");
        Check(MineflayerPresentationRules.Finite(0f), "finite accepts zero");

        Console.WriteLine("MINEFLAYER_RULES checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
