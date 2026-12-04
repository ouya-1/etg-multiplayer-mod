using System;
using System.Collections.Generic;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public static class DeferredRewardLedgerTests
{
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static void Run(string name, Action action)
    {
        try
        {
            action();
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine("FAIL " + name + " " + ex.Message);
        }
    }

    private static EtgMultiplayerPlugin MakeHost(CellType roomCellType, out RoomHandler room, out MetalGearRatRoomController ratRoom)
    {
        LootEngine.Spawned.Clear();
        PickupObjectDatabase.Lookups.Clear();
        Time.unscaledTime = 10f;
        Time.timeScale = 1f;
        GameManager.Instance = new GameManager();
        GameManager.Instance.Dungeon = new Dungeon();
        DungeonData data = GameManager.Instance.Dungeon.data;
        room = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(0, 0), dimensions = new IntVector2(45, 30) } };
        data.rooms.Add(room);
        for (int x = 0; x < 45; x++)
            for (int y = 0; y < 30; y++)
                data.SetCell(x, y, roomCellType, room);
        ratRoom = new MetalGearRatRoomController();
        ratRoom.transform.position = new Vector3(0f, 0f, 0f);
        ratRoom.room = room;
        UnityEngine.Object.RegisteredRatRoom = ratRoom;
        PlayerController player = new PlayerController { CurrentRoom = room };
        player.transform.position = new Vector3(22.25f, 14.5f, 0f);
        GameManager.Instance.PrimaryPlayer = player;
        GameManager.Instance.BestActivePlayer = player;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin
        {
            hosting = true,
            IsClient = false,
            sessionStarted = true,
            hostFloorCounter = 1,
            mySlot = 0
        };
        return host;
    }

    private static void SettlePunchout(EtgMultiplayerPlugin host, uint sessionId, byte keys, int[] rewards)
    {
        host.FixtureBeginAndFinishParallelPunchout((byte)sessionId, keys, rewards);
    }

    private static void B1_NoFloorSpawnsNothingAndStaysPending()
    {
        RoomHandler room;
        MetalGearRatRoomController ratRoom;
        EtgMultiplayerPlugin host = MakeHost(CellType.PIT, out room, out ratRoom);
        SettlePunchout(host, 1u, 2, new[] { 101, 102 });
        Check(LootEngine.Spawned.Count == 0, "B-1: PIT-only room must call SpawnItem 0 times");
        Check(host.FixturePunchoutPendingCount == 1, "B-1: ledger must remain pending");
        Check(host.FixturePunchoutStateSettled, "B-1: settlement state machine must not be blocked");
    }

    private static void B2_RestoreFloorSpawnsOnceOnRealFloorInRoom()
    {
        RoomHandler room;
        MetalGearRatRoomController ratRoom;
        EtgMultiplayerPlugin host = MakeHost(CellType.PIT, out room, out ratRoom);
        SettlePunchout(host, 1u, 2, new[] { 101, 102 });
        Check(LootEngine.Spawned.Count == 0 && host.FixturePunchoutPendingCount == 1, "B-2 setup pending");
        DungeonData data = GameManager.Instance.Dungeon.data;
        data.SetCell(22, 14, CellType.FLOOR, room);
        Time.unscaledTime = 10.35f;
        host.FixtureTickPendingPunchoutLoot();
        Check(LootEngine.Spawned.Count == 4, "B-2: all 2 keys + 2 rewards must spawn once");
        Check(host.FixturePunchoutPendingCount == 0, "B-2: ledger cleared after spawn");
        for (int i = 0; i < LootEngine.Spawned.Count; i++)
        {
            Vector2 pos = LootEngine.Spawned[i].position;
            CellData cell = data[Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y)];
            Check(cell != null && cell.type == CellType.FLOOR && ReferenceEquals(cell.parentRoom, room),
                "B-2: spawned drop #" + i + " must land on CellType.FLOOR inside target room");
        }
        Time.unscaledTime = 15f;
        host.FixtureTickPendingPunchoutLoot();
        Check(LootEngine.Spawned.Count == 4, "B-2: subsequent ticks must not duplicate spawns");
    }

    private static void B3_NewSessionRetainsPreviousUnpaidDebt()
    {
        RoomHandler room;
        MetalGearRatRoomController ratRoom;
        EtgMultiplayerPlugin host = MakeHost(CellType.PIT, out room, out ratRoom);
        SettlePunchout(host, 1u, 1, new[] { 201 });
        Check(host.FixturePunchoutPendingCount == 1 && LootEngine.Spawned.Count == 0, "B-3 session 1 pending");
        // Start a brand-new session while session 1 is still unpaid (M-d regression)
        host.FixtureStartNewParallelPunchout();
        Check(host.FixturePunchoutPendingCount == 1, "B-3: starting new session must NOT wipe old session debt");
        // Settle session 2 too
        host.FixtureFinishActiveParallelPunchout(1, new[] { 202 });
        Check(host.FixturePunchoutPendingCount == 2, "B-3: both sessions queued in ledger");
        GameManager.Instance.Dungeon.data.SetCell(22, 14, CellType.FLOOR, room);
        Time.unscaledTime = 11.0f;
        host.FixtureTickPendingPunchoutLoot();
        Check(host.FixturePunchoutPendingCount == 0 && LootEngine.Spawned.Count == 4,
            "B-3: both session 1 and session 2 rewards must spawn when floor recovers");
        bool has201 = false, has202 = false;
        for (int i = 0; i < LootEngine.Spawned.Count; i++)
        {
            if (LootEngine.Spawned[i].pickupId == 201) has201 = true;
            if (LootEngine.Spawned[i].pickupId == 202) has202 = true;
        }
        Check(has201 && has202, "B-3: session 1 reward 201 and session 2 reward 202 must both spawn");
    }

    private static void B4_FloorExitAbandonsAndNeverCarriesAcrossFloors()
    {
        RoomHandler room;
        MetalGearRatRoomController ratRoom;
        EtgMultiplayerPlugin host = MakeHost(CellType.PIT, out room, out ratRoom);
        SettlePunchout(host, 1u, 2, new[] { 301 });
        Check(host.FixturePunchoutPendingCount == 1, "B-4 pending on floor 1");
        // Advance to floor 2 and make floor 2 full of FLOOR
        host.hostFloorCounter = 2;
        GameManager.Instance.Dungeon.data.SetCell(22, 14, CellType.FLOOR, room);
        Time.unscaledTime = 12.0f;
        host.FixtureTickPendingPunchoutLoot();
        Check(LootEngine.Spawned.Count == 0, "B-4: floor 1 debt must NOT spawn on floor 2");
        Check(host.FixturePunchoutPendingCount == 0, "B-4: floor 1 debt must be abandoned on floor 2");
        bool hasAbandonedLog = false;
        for (int i = 0; i < host.logs.Count; i++)
            if (host.logs[i].Contains("ABANDONED")) hasAbandonedLog = true;
        Check(hasAbandonedLog, "B-4: abandonment must emit ABANDONED log");
    }

    private static void LedgerCapacityTwoStageBackoffAndIsolation()
    {
        DeferredRewardLedger ledger = new DeferredRewardLedger(4);
        List<string> logs = new List<string>();
        ledger.Enqueue(1, DeferredRewardSourceKind.ParallelPunchout, 0, 1u, 1, null, 10f, null, logs.Add);
        ledger.Enqueue(1, DeferredRewardSourceKind.ParallelPunchout, 0, 2u, 1, null, 10f, null, logs.Add);
        ledger.Enqueue(2, DeferredRewardSourceKind.ParallelPunchout, 0, 3u, 1, null, 10f, null, logs.Add);
        ledger.Enqueue(2, DeferredRewardSourceKind.ParallelPunchout, 0, 4u, 1, null, 10f, null, logs.Add);
        // 5th on floor 2 must evict oldest cross-floor entry (floor 1, session 1) with ABANDONED warning
        ledger.Enqueue(2, DeferredRewardSourceKind.ParallelPunchout, 0, 5u, 1, null, 10f, null, logs.Add);
        Check(ledger.PendingCount == 4, "capacity stays bounded");
        Check(logs.Count == 1 && logs[0].Contains("ABANDONED") && logs[0].Contains("session=1"),
            "capacity evicts oldest cross-floor Pending with ABANDONED warning");

        // Two-stage backoff 0.35s -> 2.0s & single-item exception isolation
        DeferredRewardLedger iso = new DeferredRewardLedger(4);
        DeferredRewardEntry throwingEntry = iso.Enqueue(1, DeferredRewardSourceKind.ParallelPunchout, 0, 10u, 1, null, 10f, null, logs.Add);
        DeferredRewardEntry healthyEntry = iso.Enqueue(1, DeferredRewardSourceKind.ParallelPunchout, 0, 11u, 1, null, 10f, null, logs.Add);
        bool healthyDelivered = false;
        iso.Tick(1, 10f, delegate(DeferredRewardEntry e)
        {
            if (e.sessionId == 10u) throw new InvalidOperationException("boom");
            healthyDelivered = true;
            return true;
        }, logs.Add);
        Check(healthyDelivered && healthyEntry.state == DeferredRewardDeliveryState.Spawned,
            "single-item exception must not block other entries");
        Check(throwingEntry.state == DeferredRewardDeliveryState.Pending && Math.Abs(throwingEntry.retryAt - 10.35f) < 0.001f,
            "first retry backoff is 0.35s");
        for (int i = 0; i < DeferredRewardLedger.FastRetryThreshold; i++)
            iso.Tick(1, throwingEntry.retryAt, delegate(DeferredRewardEntry e) { return false; }, logs.Add);
        float beforeSlow = throwingEntry.retryAt;
        iso.Tick(1, beforeSlow, delegate(DeferredRewardEntry e) { return false; }, logs.Add);
        Check(Math.Abs((throwingEntry.retryAt - beforeSlow) - 2.0f) < 0.001f, "second-stage backoff is 2.0s");
        iso.WakeAll(beforeSlow + 0.01f);
        Check(throwingEntry.retryAt <= beforeSlow + 0.01f, "WakeAll immediately wakes backed-off entries");
    }

    public static int Main()
    {
        Run("B1_no_floor_spawns_nothing", B1_NoFloorSpawnsNothingAndStaysPending);
        Run("B2_restore_floor_spawns_once_real_cell", B2_RestoreFloorSpawnsOnceOnRealFloorInRoom);
        Run("B3_new_session_retains_old_debt", B3_NewSessionRetainsPreviousUnpaidDebt);
        Run("B4_floor_exit_abandons_no_carry", B4_FloorExitAbandonsAndNeverCarriesAcrossFloors);
        Run("ledger_capacity_backoff_isolation", LedgerCapacityTwoStageBackoffAndIsolation);
        Console.WriteLine("DEFERRED-REWARD-LEDGER checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
