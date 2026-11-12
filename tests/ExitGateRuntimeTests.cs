using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private const BindingFlags ExitStatic = BindingFlags.Static | BindingFlags.NonPublic;

    private static bool InvokeGate(MethodInfo satisfied, Vector2 platform, Vector2[] observed, bool[] blocking)
    {
        return (bool)satisfied.Invoke(null, new object[] { platform, observed, blocking, 2.5f });
    }

    private void TestExitGatePolicy()
    {
        MethodInfo satisfied = typeof(EtgMultiplayerPlugin).GetMethod("ExitGateSatisfied", ExitStatic);
        Check(satisfied != null, "exit gate exposes its pure platform decision");
        if (satisfied == null) return;
        Vector2 platform = new Vector2(10f, 20f);
        Check(InvokeGate(satisfied, platform,
            new Vector2[] { platform, platform + new Vector2(1f, 0f), platform + new Vector2(0f, 1.5f), platform + new Vector2(0.5f, -0.5f) },
            new bool[] { true, true, true, true }),
            "an elevator departs when every blocking player is on the platform");
        Check(!InvokeGate(satisfied, platform,
            new Vector2[] { platform, platform, platform, platform + new Vector2(6f, 0f) },
            new bool[] { true, true, true, true }),
            "an elevator waits while one blocking player is away from the platform");
        Check(InvokeGate(satisfied, platform,
            new Vector2[] { platform, platform, platform, platform + new Vector2(30f, 0f) },
            new bool[] { true, true, true, false }),
            "a dead, ghost or disconnected player never blocks the elevator");
        Check(InvokeGate(satisfied, platform,
            new Vector2[] { platform + new Vector2(2.5f, 0f), platform, platform, platform },
            new bool[] { true, true, true, true }),
            "a player exactly on the gate radius counts as on the platform");
        Check(!InvokeGate(satisfied, platform,
            new Vector2[] { platform + new Vector2(2.5f, 0.1f), platform, platform, platform },
            new bool[] { true, true, true, true }),
            "a player just outside the gate radius does not count as on the platform");
        Check(!InvokeGate(satisfied, platform, new Vector2[] { platform }, new bool[] { true, true }),
            "mismatched observation and blocking arrays fail closed");
        Check(!InvokeGate(satisfied, platform, new Vector2[] { platform, platform }, new bool[] { false, false }),
            "an elevator with no blocking players left never departs through the gate");
        // 用户 2026-09-20 的语义：4 人里 1 人倒地 ⇒ 其余 3 人都在电梯上就可以换层。门禁的判据是
        // "每个阻塞者都在台上"，所以同一个 30 格外的队友，站着不放行、倒地就放行。
        bool awayAlive = InvokeGate(satisfied, platform,
            new Vector2[] { platform, platform, platform, platform + new Vector2(30f, 0f) },
            new bool[] { true, true, true, true });
        bool awayDowned = InvokeGate(satisfied, platform,
            new Vector2[] { platform, platform, platform, platform + new Vector2(30f, 0f) },
            new bool[] { true, true, true, false });
        Check(!awayAlive && awayDowned,
            "the downed flag is the only difference between waiting and departing for an away teammate (alive="
            + awayAlive + " downed=" + awayDowned + ")");
        TestExitGateObservedSlots();
    }

    // 缺口：`ExitGateSatisfied` 只吃现成的 `blocking[]`，"倒地位 → blocking" 的映射本身
    // （`EtgMultiplayerExits.cs:114-120` 的 `ExitObserveSlot`）在纯函数那 7 条里零覆盖。
    // 这一档用**产品自己的**观测映射去驱动真 `coopLives` / 真 `peers` / 真 `remotePlayers`：
    // 槽位 3 先在线且倒地，再被提交复活，位置与在线状态都不动，唯一变化的只有倒地位。
    // （四槽位合取式、半径 2.5 边界、全倒地 fail-closed 的纯逻辑版本由离线合同档
    // `tests/test_exit_gate_contracts.ps1` 从源码逐字抽取后跑，不需要游戏。）
    private void TestExitGateObservedSlots()
    {
        MethodInfo observe = typeof(EtgMultiplayerPlugin).GetMethod("ExitObserveSlot", Hidden);
        Check(observe != null, "the gate exposes its observed-slot mapper");
        if (observe == null) return;
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        using (UdpClient transport = NewTestSocket())
        using (UdpClient receiver = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                IPEndPoint endpoint = (IPEndPoint)receiver.Client.LocalEndPoint;
                AddLifePeer(endpoint, 3, new Guid("00000000-0000-0000-0000-000000000083"), new Vector3(30f, 30f));
                Invoke("ObserveCoopVitals", 3, 1, true, new Vector2(30f, 30f), 10f);

                Vector2 point;
                bool blocking;
                bool connected;
                ObserveExitSlot(observe, 3, out point, out blocking, out connected);
                Check(connected && !blocking && !float.IsPositiveInfinity(point.x) && !float.IsPositiveInfinity(point.y),
                    "a connected downed slot is still observed but never blocks (blocking=" + blocking
                    + " connected=" + connected + " point=" + point + ")");

                // 提交复活后位置、在线状态、槽位都不动：唯一变量是倒地位本身。
                object ordinaryRevival = Enum.Parse(typeof(EtgMultiplayerPlugin)
                    .GetMethod("CommitCoopRevival", Hidden).GetParameters()[4].ParameterType, "Ordinary");
                Invoke("CommitCoopRevival", 3, 1, -1, 1, ordinaryRevival);
                Vector2 after;
                bool blockingAfter;
                bool connectedAfter;
                ObserveExitSlot(observe, 3, out after, out blockingAfter, out connectedAfter);
                Check(connectedAfter && blockingAfter && after.x == point.x && after.y == point.y,
                    "the same connected slot blocks once it is back on its feet (blocking=" + blockingAfter
                    + " point=" + after + ")");

                // 掉线（没有 peer）⇒ 既不阻塞也没有观测位置。
                ObserveExitSlot(observe, 2, out point, out blocking, out connected);
                Check(!connected && !blocking && float.IsPositiveInfinity(point.x),
                    "a slot with no live peer is neither observed nor blocking");

                // 本机槽位的契约：blocking 恰好是"在线且没倒地"。这一档在门厅里跑，本机的在线状态
                // 取决于菜单是否已经在跑（`CoopSlotConnected` 读 PrimaryPlayer），所以这里比的是
                // 产品自己给出的两个量之间的关系：活着时 blocking == connected，倒地后 blocking
                // 必为假，而"倒地位"不许改变在线状态。
                FieldInfo localDownedField = typeof(EtgMultiplayerPlugin).GetField("localDowned", Hidden);
                bool downed = (bool)localDownedField.GetValue(mod);
                try
                {
                    SetField(mod, "localDowned", false);
                    bool upBlocking, upConnected;
                    ObserveExitSlot(observe, 0, out point, out upBlocking, out upConnected);
                    SetField(mod, "localDowned", true);
                    bool ownDowned = (bool)Invoke("IsCoopDown", 0);
                    bool downBlocking, downConnected;
                    ObserveExitSlot(observe, 0, out point, out downBlocking, out downConnected);
                    Check(upBlocking == upConnected && !downBlocking && ownDowned && upConnected == downConnected,
                        "the local slot blocks exactly while it is connected and not downed (up=" + upBlocking
                        + " down=" + downBlocking + " connected=" + upConnected + " downed=" + ownDowned + ")");
                }
                finally { localDownedField.SetValue(mod, downed); }
            }
            finally { RestoreLifeFixture(fields, maps); }
        }
    }

    private void ObserveExitSlot(MethodInfo observe, int slot, out Vector2 point, out bool blocking, out bool connected)
    {
        object[] args = new object[] { slot, Vector2.zero, false, false };
        observe.Invoke(mod, args);
        point = (Vector2)args[1];
        blocking = (bool)args[2];
        connected = (bool)args[3];
    }
}
