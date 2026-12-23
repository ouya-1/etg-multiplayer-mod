// #87 [Boss表现] 夺心魔 Mine Flayer：铃铛替身、倒计时与原生拖尾 —— 纯判据（Unity-free）。
//
// 本文件不引用 Unity / Assembly-CSharp：原生驱动（tests/RealPlayBossPresentationMineflayer.cs）把两端
// 读数换算成这里接受的普通数值再调用；wrapper 的 -ValidateOnly 用 csc 直接编译本文件 +
// tests/fixtures/boss-presentation/mineflayer/rules-selftest.cs 并运行，作为离线判据门（正控 + 变异负控）。
//
// 常量来源（只读，不改产品）：
//   * BossGuid     = src/EtgMultiplayerMineFlayerTrailResources.cs:8（产品自己的 MineFlayer 本体 guid）
//   * MineGuid     = decompiled/MineFlayerMineSeeking1.cs:60（原版自己写下的地雷落地 guid 字面量）
//   * CountdownPath= src/EtgMultiplayerBossChildren.cs:252-253（产品自己的倒计时子对象语义路径）
//   * (-6,-2)      = decompiled/MineFlayerShellGameBehavior.cs:316（原版自己的对齐偏移）
using System;
using System.Collections.Generic;

public static class MineflayerPresentationRules
{
    public const string BossGuid = "8b0dd96e2fe74ec7bebc1bc689c0008a";
    public const string MineGuid = "566ecca5f3b04945ac6ce1f26dedbf4f";
    public const string CountdownPath = "$etgm-mine-flayer/countdown/";
    public const string BellDeathSource = "Bell Death";
    public const string BounceTemplate = "bounce";

    // decompiled/MineFlayerShellGameBehavior.cs:316 -- AlignWithRigidbodyBottomCenter(m_myBell..., (-6,-2))；
    // 那对 (-6,-2) 是像素偏移，SpeculativeRigidbody.cs:1019-1029 用 PhysicsEngine.PixelToUnit 换算，
    // PhysicsEngine.cs:3245 的换算率是 1 单位 = 16 像素，所以这里记的是换算后的单位值。
    public const float BellAnchorX = -0.375f;
    public const float BellAnchorY = -0.125f;
    // 报告容差：锚点/倒计时偏移是同一帧两端的同一量，0.05 足够严；出生位置跨端有姿态流延迟，0.5。
    public const float AnchorTolerance = 0.05f;
    public const float OffsetTolerance = 0.05f;
    public const float SpawnTolerance = 0.5f;
    public const int ReplicaDeadlineFrames = 120;
    public const int MaxBells = 32;

    public static bool Finite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public static float Distance(float ax, float ay, float bx, float by)
    {
        float dx = ax - bx, dy = ay - by;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    // 两端铃铛 wire id 集合必须完全相等（创建/销毁身份）。
    public static bool SameIds(IList<int> left, IList<int> right)
    {
        if (left == null || right == null) return false;
        if (left.Count == 0 || left.Count != right.Count) return false;
        HashSet<int> set = new HashSet<int>();
        for (int i = 0; i < left.Count; i++)
            if (!set.Add(left[i])) return false;
        for (int i = 0; i < right.Count; i++)
            if (!set.Contains(right[i])) return false;
        return true;
    }

    public static List<int> MissingIds(IList<int> expected, IList<int> actual)
    {
        List<int> missing = new List<int>();
        if (expected == null) return missing;
        HashSet<int> set = new HashSet<int>();
        if (actual != null) for (int i = 0; i < actual.Count; i++) set.Add(actual[i]);
        for (int i = 0; i < expected.Count; i++)
            if (!set.Contains(expected[i])) missing.Add(expected[i]);
        return missing;
    }

    public static bool SubsetIds(IList<int> subset, IList<int> superset)
    {
        if (subset == null || superset == null) return false;
        HashSet<int> set = new HashSet<int>();
        for (int i = 0; i < superset.Count; i++) set.Add(superset[i]);
        for (int i = 0; i < subset.Count; i++)
            if (!set.Contains(subset[i])) return false;
        return true;
    }

    // 原版自己的 enemiesToSpawn：宿主真实生成的铃铛只数必须等于 prefab 配置值（且非零、有上限）。
    public static bool BellCountMatches(int spawned, int configured)
    {
        return configured > 0 && configured <= MaxBells && spawned == configured;
    }

    // 本体重现位置必须对在该次实际被选中的铃铛上（原版自己的 (-6,-2) 偏移）。
    public static bool AnchorMatches(float bossX, float bossY, float bellX, float bellY)
    {
        return Finite(bossX) && Finite(bossY) && Finite(bellX) && Finite(bellY)
            && Distance(bossX, bossY, bellX + BellAnchorX, bellY + BellAnchorY) <= AnchorTolerance;
    }

    // 倒计时子对象跟随"该次实际对象"：ring 位置 == 该地雷 actor 位置 + 该 id 自己的偏移。
    public static bool RingFollows(float actorX, float actorY, float ringX, float ringY,
        float offsetX, float offsetY)
    {
        return Finite(actorX) && Finite(actorY) && Finite(ringX) && Finite(ringY)
            && Finite(offsetX) && Finite(offsetY)
            && Distance(ringX, ringY, actorX + offsetX, actorY + offsetY) <= OffsetTolerance;
    }

    // 客机复制体退役：宿主移除后 REPLICA_DEADLINE_FRAMES 内消失。
    public static bool RemovalWithin(int hostRemovedFrame, int replicaRemovedFrame)
    {
        if (hostRemovedFrame < 0 || replicaRemovedFrame < 0) return false;
        return replicaRemovedFrame >= hostRemovedFrame && replicaRemovedFrame - hostRemovedFrame <= ReplicaDeadlineFrames;
    }

    // 拖尾 frame 顶点数：客机画的那一帧必须与宿主当次采集的同一 sequence 顶点数相等。
    public static bool TrailCountMatches(int hostCount, int clientCount)
    {
        return hostCount > 0 && clientCount == hostCount;
    }

    // 客机画到的 sequence 必须是宿主真的发出过的 sequence（sequence 非零、不超过宿主最大序号）。
    public static bool DrawnSequenceKnown(uint clientSequence, uint hostMaximumSequence)
    {
        return clientSequence != 0 && hostMaximumSequence != 0 && clientSequence <= hostMaximumSequence;
    }
}
