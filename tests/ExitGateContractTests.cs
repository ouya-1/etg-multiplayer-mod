using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// 离线合同测试：把「倒地者不阻塞换层」的**门禁半边**做成不需要游戏的断言。
//
// 方法体不是复刻：`test_exit_gate_contracts.ps1` 从 `src/EtgMultiplayerExits.cs`（`ExitGateSatisfied`
// / `ExitObserveSlot`）与 `src/EtgMultiplayerCombat.cs`（`IsFinite`）里**逐字抽取**，包进
// `EtgMultiplayer.ExitGateProbe`（生成文件落在运行目录），这里只补三件产品之外的东西：
//   * Unity 的 `Vector2`（门禁只用到差值、平方长度与构造，脱 Unity 可编）；
//   * `CoopSlotConnected` / `IsCoopDown` / `TryCoopPosition` 三个卫星查询的**夹具**，
//     签名照产品（`EtgMultiplayerLifecycle.cs:246` / `:260` / `:418`），以便抽取出的方法体原样编译；
//   * 用例与反例。
// 抽不到任何一段就是基础设施失败（脚本直接抛），不会静默测到别的东西。

namespace UnityEngine
{
    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float x, float y) { this.x = x; this.y = y; }

        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }

        public float sqrMagnitude { get { return x * x + y * y; } }

        public override string ToString() { return "(" + x.ToString("R") + "," + y.ToString("R") + ")"; }
    }
}

namespace EtgMultiplayer
{
    // 抽取方法的宿主。产品里这两个方法长在 `EtgMultiplayerPlugin` 上，这里只换宿主与可见性，
    // 方法体逐字不动（抽取脚本不改方法体内的任何一个字符）。
    public sealed partial class ExitGateProbe
    {
        // 有位置的槽位；缺条目 = 这个端这一拍没有新鲜位置（产品用 `TryCoopPosition` 的 false 表达）。
        public readonly Dictionary<int, Vector2> PointOf = new Dictionary<int, Vector2>();
        public readonly HashSet<int> Connected = new HashSet<int>();
        public readonly HashSet<int> Downed = new HashSet<int>();

        private bool CoopSlotConnected(int slot) { return Connected.Contains(slot); }
        private bool IsCoopDown(int slot) { return Downed.Contains(slot); }

        private bool TryCoopPosition(int slot, out Vector2 position)
        {
            if (Connected.Contains(slot) && PointOf.TryGetValue(slot, out position)) return true;
            position = new Vector2(0f, 0f);
            return false;
        }

        public void ObserveSlot(int slot, out Vector2 point, out bool blocking, out bool connected)
        {
            ExitObserveSlot(slot, out point, out blocking, out connected);
        }

        public static bool Evaluate(Vector2 platform, Vector2[] observed, bool[] blocking, float radius)
        {
            return ExitGateSatisfied(platform, observed, blocking, radius);
        }
    }
}

public static class ExitGateContractTests
{
    private const int Slots = 4;
    private const float GateRadius = 2.5f;
    private const float AwayDistance = 30f;

    private static int failures;
    private static readonly List<string> lines = new List<string>();

    private static void Check(bool ok, string what)
    {
        lines.Add((ok ? "PASS " : "FAIL ") + what);
        if (!ok) failures++;
    }

    // 四个槽位都在线、都有新鲜位置；其中一个槽位的位置与倒地位单独设定，其余一律站在 platform 上。
    private static EtgMultiplayer.ExitGateProbe Roster(Vector2 platform, int slot, Vector2 position, bool downed)
    {
        EtgMultiplayer.ExitGateProbe probe = new EtgMultiplayer.ExitGateProbe();
        for (int i = 0; i < Slots; i++)
        {
            probe.Connected.Add(i);
            probe.PointOf[i] = platform;
        }
        probe.PointOf[slot] = position;
        if (downed) probe.Downed.Add(slot);
        return probe;
    }

    private static EtgMultiplayer.ExitGateProbe MovedTo(EtgMultiplayer.ExitGateProbe probe, int slot, Vector2 position)
    {
        probe.PointOf[slot] = position;
        return probe;
    }

    // 用产品自己的 `ExitObserveSlot` 产出观测/阻塞数组，再交给产品自己的 `ExitGateSatisfied`：
    // 这一层就是门禁真实的调用序列（`EvaluateExitGate` 的循环 + 纯函数），只是没有电梯对象。
    private static bool Gate(EtgMultiplayer.ExitGateProbe probe, Vector2 platform)
    {
        Vector2[] observed = new Vector2[Slots];
        bool[] blocking = new bool[Slots];
        for (int slot = 0; slot < Slots; slot++)
        {
            Vector2 point;
            bool blocked;
            bool connected;
            probe.ObserveSlot(slot, out point, out blocked, out connected);
            observed[slot] = point;
            blocking[slot] = blocked;
        }
        return EtgMultiplayer.ExitGateProbe.Evaluate(platform, observed, blocking, GateRadius);
    }

    public static int Run(string outDir)
    {
        failures = 0;
        lines.Clear();
        lines.Add("exit gate contract (source-extracted decision core)");

        Vector2 platform = new Vector2(10f, 20f);
        Vector2 point;
        bool blocking;
        bool connected;

        // ---- 观测映射：唯一的「倒地位 → blocking」判据（Exits.cs:114-120）----
        EtgMultiplayer.ExitGateProbe probe = Roster(platform, 1, platform, false);
        probe.ObserveSlot(1, out point, out blocking, out connected);
        Check(connected && blocking && point.x == platform.x && point.y == platform.y,
            "M1 一个在线且活着的队友算阻塞（blocking=" + blocking + " connected=" + connected
            + " point=" + point + "）");

        probe.Downed.Add(1);
        point = new Vector2(0f, 0f);
        probe.ObserveSlot(1, out point, out blocking, out connected);
        Check(connected && !blocking && !float.IsPositiveInfinity(point.x) && !float.IsPositiveInfinity(point.y),
            "M2 同一个在线队友倒地后仍然被观测到，但绝不阻塞（blocking=" + blocking
            + " connected=" + connected + " point=" + point + "）");

        probe = Roster(platform, 2, platform, true);
        probe.PointOf.Remove(2);
        probe.ObserveSlot(2, out point, out blocking, out connected);
        Check(connected && !blocking && float.IsPositiveInfinity(point.x) && float.IsPositiveInfinity(point.y),
            "M3 倒地的队友就算这一拍没有新鲜位置也不阻塞（被忽略的槽位不会因为位置缺失把门禁带坏）");

        probe = Roster(platform, 3, platform, false);
        probe.Connected.Remove(3);
        probe.PointOf.Remove(3);
        probe.ObserveSlot(3, out point, out blocking, out connected);
        Check(!connected && !blocking && float.IsPositiveInfinity(point.x),
            "M4 掉线的队友既不阻塞也不被观测（connected=false 时观测位置归为正无穷）");

        // ---- 合取：三站一倒 => 下楼（用户 2026-09-20 的语义）----
        Check(Gate(Roster(platform, 3, platform + new Vector2(AwayDistance, 0f), true), platform),
            "G1 三个活着的队友在电梯上、第四个倒地且远在 30 格外 => 放行换层（倒地席位不参与点名）");

        Check(!Gate(Roster(platform, 3, platform + new Vector2(AwayDistance, 0f), false), platform),
            "G2 同样三个人、第四个只是站在远处而没倒地 => 仍然不放行（唯一变量是倒地位，不是人数被放宽）");

        EtgMultiplayer.ExitGateProbe wiped = Roster(platform, 0, platform, true);
        wiped.Downed.Add(1);
        wiped.Downed.Add(2);
        wiped.Downed.Add(3);
        Check(!Gate(wiped, platform),
            "G3 四个人全倒地 => 不放行（没有任何阻塞者时 fail-closed，不能把全员带下楼）");

        Check(Gate(MovedTo(Roster(platform, 3, platform + new Vector2(AwayDistance, 0f), true),
                2, platform + new Vector2(GateRadius, 0f)), platform),
            "G4 恰好站在 2.5 格上的队友仍然算在台上（半径含边界，哪怕船上还有一个倒地者）");

        Check(!Gate(MovedTo(Roster(platform, 3, platform + new Vector2(AwayDistance, 0f), true),
                2, platform + new Vector2(GateRadius, 0.1f)), platform),
            "G5 刚出 2.5 格就不算在台上（半径不含边界，倒地者的存在不改变这条）");

        EtgMultiplayer.ExitGateProbe unpositioned = Roster(platform, 2, platform, false);
        unpositioned.PointOf.Remove(2);
        Check(!Gate(unpositioned, platform),
            "G6 活着的队友没有新鲜位置 => 不放行（fail-closed：宁可等，也不把没观测到的人丢下）");

        EtgMultiplayer.ExitGateProbe unpositionedDowned = Roster(platform, 2, platform, true);
        unpositionedDowned.PointOf.Remove(2);
        Check(Gate(unpositionedDowned, platform),
            "G7 同一个没有新鲜位置的队友若是倒地 => 放行（位置缺失只对阻塞者才是 fail-closed）");

        File.WriteAllLines(Path.Combine(outDir, "exit-gate-cases.tsv"), lines.ToArray(), new UTF8Encoding(false));
        return failures;
    }

    public static string Report()
    {
        StringBuilder sb = new StringBuilder();
        foreach (string line in lines) sb.AppendLine(line);
        return sb.ToString();
    }
}
