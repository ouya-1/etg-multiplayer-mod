using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// #610 Fuselier 入场动态地刺：真实双端逐阶段判据。
//
// 这张票的载体是 `TrapSpawnerController.SpawnTrap/DestroyTrap` 的原生协程——主机侧真的会
// 在入场时生成四具地刺、在死亡时分阶段 poof 与销毁。静态环境 baseline 与 boss 身体表
// 都补不了动态对象生命周期，所以判据必须落到「这四具现在在不在、有没有 poof 过」。
//
// 读的**全是产品自己的状态**，不另造一套：
//   · `fuselierTrapSequence`：产品每发一条记录就 +1（`EtgMultiplayerFuselierTraps.cs:275`）。
//     主机就是这个数往上走；客机只在真收到记录时跟着走（`:280` 之后才 Build+广播）。
//     两端都读它，就能回答「这一层到底发/收了几条」。
//   · `fuselierTrapOwners` / `fuselierTrapBindings` / `fuselierTrapReplicas`：三段生命周期
//     各自的存活条目数（生成 → 绑定 → 销毁）。
//
// 只读。不动产品、不改计时、不替原生协程做判断。
public sealed partial class RealPlayProbe
{
    private static readonly BindingFlags FuselierHidden =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    // #610：宿主 prefab 在资源里叫 `Fusebomb`（不是票面写的 Fuselier），
    // 房间 `FusebombRoom01` 由注入条目 `overrideExactRoom` 指定。
    private const string FusebombGuid = "39de9bd6a863451a97906d949c103538";

    private static readonly BossPresentationFixtureObservation FusebombObservation =
        new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-fusebomb-room", issue = 610,
            bossGuid = FusebombGuid, targetFloor = 5,
            expectedRoom = "FusebombRoom01",
            observationSeconds = 600
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.FuselierTrapObservation(); },
        FusebombObservation,
        null, null, null, null, null);
    }

    private int FuselierTableSize(string name)
    {
        try
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, FuselierHidden);
            IDictionary table = field == null ? null : field.GetValue(mod) as IDictionary;
            return table == null ? -1 : table.Count;
        }
        catch (Exception) { return -1; }
    }

    private uint FuselierSequence()
    {
        try
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("fuselierTrapSequence", FuselierHidden);
            return field == null ? 0u : (uint)field.GetValue(mod);
        }
        catch (Exception) { return 0u; }
    }

    private IEnumerator FuselierTrapObservation()
    {
        // 给生成/入场一点时间，等这一层真的开打。
        float watchdog = Time.realtimeSinceStartup + 600f;
        uint sequencePeak = 0;
        int ownersPeak = 0, bindingsPeak = 0, replicasPeak = 0;
        string firstSeen = "-";
        float nextHeartbeat = Time.realtimeSinceStartup + 30f;
        while (Time.realtimeSinceStartup < watchdog && BossFixtureProblem == null)
        {
            uint sequence = FuselierSequence();
            if (sequence > sequencePeak) sequencePeak = sequence;
            int owners = FuselierTableSize("fuselierTrapOwners");
            int bindings = FuselierTableSize("fuselierTrapBindings");
            int replicas = FuselierTableSize("fuselierTrapReplicas");
            if (owners > ownersPeak) ownersPeak = owners;
            if (bindings > bindingsPeak) bindingsPeak = bindings;
            if (replicas > replicasPeak) replicasPeak = replicas;
            if (firstSeen == "-" && (owners > 0 || bindings > 0 || replicas > 0 || sequence > 0))
                firstSeen = Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture);
            if (Time.realtimeSinceStartup >= nextHeartbeat)
            {
                nextHeartbeat = Time.realtimeSinceStartup + 30f;
                BossFixtureLogBoth("FUSELIER-TRAP role=" + role
                    + " seq=" + sequencePeak
                    + " owners=" + FuselierTableSize("fuselierTrapOwners")
                    + " bindings=" + FuselierTableSize("fuselierTrapBindings")
                    + " replicas=" + FuselierTableSize("fuselierTrapReplicas"));
            }
            yield return null;
        }
        BossFixtureLogBoth("FUSELIER-TRAP-VERDICT role=" + role
            + " firstSeen=" + firstSeen
            + " seqPeak=" + sequencePeak
            + " ownersPeak=" + ownersPeak
            + " bindingsPeak=" + bindingsPeak
            + " replicasPeak=" + replicasPeak
            + " owners=" + FuselierTableSize("fuselierTrapOwners")
            + " bindings=" + FuselierTableSize("fuselierTrapBindings")
            + " replicas=" + FuselierTableSize("fuselierTrapReplicas")
            + " status=" + (sequencePeak > 0 || ownersPeak > 0 || bindingsPeak > 0 || replicasPeak > 0
                ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "INCOMPLETE(no-fuselier-trap-activity)"));
    }
}
