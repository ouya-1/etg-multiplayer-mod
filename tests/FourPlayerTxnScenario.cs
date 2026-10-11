using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// P2-3 遗留①的定向夹具（按用户要求自建）：**旧层被受理过的事务号，换层之后必须能重新真执行**。
// 步骤：
//   1. `RunFoyerScenario()`（第一层上路）；
//   2. C（客户端）用产品自己的哈希 `EnvironmentId` 算出一个**真实** `MinorBreakable` 的网络 id，
//      以**显式事务号 4242** 走 `QueueEnvironmentRequestForTest` 发一发（主机登记该 txn 的终态）；
//   3. 四端坐电梯换层（同 `FourPlayerHostContinuationScenario.cs:192-197` 的用法）；
//   4. C 在**新层**对**另一个**真实物件**复用同一个 txn 4242**；
//   5. 断言主机 `environmentRequestsApplied` **再次上升**（真执行），且
//      `environmentTerminalAtAdmission` **没有增加**（没有把新层的请求当成旧层的终态答案吞掉）。
// 这一步验证的正是隔离身份（epoch / floor / connection generation）对**事务台账**的作用域。
public sealed partial class FourPlayerScenario
{
    private const uint TxnReuse = 4242u;

    private IEnumerator RunTxnScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");

        string ack1 = Path.Combine(root, "txn-floor1-applied.ok");
        string ack2 = Path.Combine(root, "txn-floor2-applied.ok");
        if (role == "A")
        {
            if (File.Exists(ack1)) File.Delete(ack1);
            if (File.Exists(ack2)) File.Delete(ack2);
        }
        yield return YieldUnscaled(0.5f);

        long appliedBefore = Field<long>("environmentRequestsApplied");
        long terminalBefore = Field<long>("environmentTerminalAtAdmission");

        if (role == "C")
        {
            MinorBreakable target = FindMinorNear(player.CenterPosition, 10f);
            Check(target != null, "the txn fixture finds a real MinorBreakable on floor one");
            if (target == null) yield break;
            int id = EnvironmentIdOf(EnvironmentMinorKind, target);
            Check(id > 0, "the txn fixture computes a positive environment id on floor one");
            Log("TXN-F1 id=" + id + " txn=" + TxnReuse);
            QueueEnvironmentRequest(id, EnvironmentMinorKind, 100000f, target.transform.position, TxnReuse);
        }

        // 主机等到第一次请求真的被应用（不是被当成未知/陈旧）。
        if (role == "A")
        {
            yield return WaitFor("the floor-one request is applied by the host", delegate
            { return Field<long>("environmentRequestsApplied") > appliedBefore; }, 25f);
            if (failed) yield break;
            File.WriteAllText(ack1, "applied");
            Log("TXN-F1-APPLIED applied=" + Field<long>("environmentRequestsApplied"));
        }
        yield return WaitFor("floor-one request applied", delegate { return File.Exists(ack1); }, 25f);
        if (failed) yield break;

        // 换层：四端一起上电梯。
        ElevatorDepartureController elevator = FindRunElevator();
        Check(elevator != null && elevator.spawnTransform != null, "the txn fixture uses an actual departure elevator");
        if (failed) yield break;
        int slot = Field<byte>("mySlot");
        player.ClearInputOverride("etgm-four-test");
        player.WarpToPoint((Vector2)elevator.spawnTransform.position
            + new Vector2((slot % 2) * 0.8f - 0.4f, (slot / 2) * 0.6f - 0.3f), false, true);
        yield return WaitFor("the native second-floor load completes",
            delegate { return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON); }, 120f);
        if (failed) yield break;
        player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        yield return YieldUnscaled(1.5f);

        long appliedFloor1 = Field<long>("environmentRequestsApplied");
        long terminalFloor1 = Field<long>("environmentTerminalAtAdmission");

        if (role == "C")
        {
            MinorBreakable target = FindMinorNear(player.CenterPosition, 12f);
            Check(target != null, "the txn fixture finds a real MinorBreakable on floor two");
            if (target == null) yield break;
            int id = EnvironmentIdOf(EnvironmentMinorKind, target);
            Check(id > 0, "the txn fixture computes a positive environment id on floor two");
            Log("TXN-F2 id=" + id + " txn=" + TxnReuse);
            QueueEnvironmentRequest(id, EnvironmentMinorKind, 100000f, target.transform.position, TxnReuse);
        }

        if (role == "A")
        {
            yield return WaitFor("the floor-two request with the REUSED transaction executes", delegate
            { return Field<long>("environmentRequestsApplied") > appliedFloor1; }, 30f);
            bool applied = Field<long>("environmentRequestsApplied") > appliedFloor1;
            bool terminalUnchanged = Field<long>("environmentTerminalAtAdmission") == terminalFloor1;
            Check(applied, "the host really executed the reused transaction on the new floor (applied "
                + appliedFloor1 + " -> " + Field<long>("environmentRequestsApplied") + ")");
            Check(terminalUnchanged, "the new floor's request was NOT answered from the old floor's terminal ledger ("
                + terminalFloor1 + " -> " + Field<long>("environmentTerminalAtAdmission") + ")");
            File.WriteAllText(ack2, "applied");
            Log("TXN-F2-APPLIED applied=" + Field<long>("environmentRequestsApplied")
                + " terminalAtAdmission=" + Field<long>("environmentTerminalAtAdmission")
                + " (before floor2: applied=" + appliedFloor1 + " terminal=" + terminalFloor1 + ")");
        }
        yield return WaitFor("floor-two reused transaction applied", delegate { return File.Exists(ack2); }, 30f);
        if (failed) yield break;
        if (role != "A")
            Check(Field<long>("environmentTerminalAtAdmission") == terminalBefore,
                "no terminal-at-admission drift on this process");
        Log("TXN-DONE role=" + role + " appliedFloor1=" + appliedFloor1
            + " appliedNow=" + Field<long>("environmentRequestsApplied"));
    }

    private const byte EnvironmentMinorKind = 1;

    // 产品自己的 id 哈希（`EnvironmentId` 是 private static）：各端对同一物件算出同一个 id。
    private static int EnvironmentIdOf(byte kind, Component component)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("EnvironmentId",
            BindingFlags.Static | BindingFlags.NonPublic);
        if (method == null) return 0;
        object value = method.Invoke(null, new object[] { kind, component });
        return value is int ? (int)value : 0;
    }

    // 显式事务号的测试入口（P2-3 遗留①新增的重载）。
    private void QueueEnvironmentRequest(int id, byte kind, float damage, Vector2 position, uint txn)
    {
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("QueueEnvironmentRequestForTest",
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            new Type[] { typeof(int), typeof(byte), typeof(float), typeof(Vector2), typeof(uint) }, null);
        if (method == null)
        {
            Check(false, "the txn fixture resolves QueueEnvironmentRequestForTest(id, kind, damage, position, txn)");
            return;
        }
        method.Invoke(mod, new object[] { id, kind, damage, position, txn });
    }

    private static MinorBreakable FindMinorNear(Vector2 center, float radius)
    {
        MinorBreakable best = null;
        float bestDistance = radius;
        MinorBreakable[] all = UnityEngine.Object.FindObjectsOfType<MinorBreakable>();
        for (int i = 0; i < all.Length; i++)
        {
            MinorBreakable candidate = all[i];
            if (candidate == null || candidate.gameObject == null || !candidate.gameObject.activeInHierarchy) continue;
            float distance = Vector2.Distance(candidate.transform.position, center);
            if (distance > bestDistance) continue;
            bestDistance = distance;
            best = candidate;
        }
        return best;
    }
}
