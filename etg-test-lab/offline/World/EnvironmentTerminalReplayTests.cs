using System;
using System.Collections.Generic;
using System.Diagnostics;
#if M6
using System.Reflection;
using Dungeonator;
using UnityEngine;

public class MajorBreakable : Component
{
    public Chest chest;
    public int id, breaks, damage;
    public bool IsDestroyed, TemporarilyInvulnerable, usesTemporaryZeroHitPointsState = true;
    public float HitPoints = 10;
    public T GetComponent<T>() where T : class { return chest as T; }
    public void ApplyDamage(float delta, Vector2 direction, bool explosion, bool a, bool b)
    {
        damage++; HitPoints -= delta;
        chest.sprite.spriteId = 7; // temporary zero-HP art, not destruction
    }
    public void Break(Vector2 direction) { breaks++; IsDestroyed = true; chest.IsBroken = true; }
}
public class PlayerController {}
static class BraveTime { public static float ScaledTimeSinceStartup; }
static class Mathf
{
    public static float Min(float x, float y) { return Math.Min(x, y); }
    public static float Clamp(float x, float min, float max) { return Math.Max(min, Math.Min(max, x)); }
}
static class AkSoundEngine
{
    public static int opens;
    public static void PostEvent(string name, GameObject target) { if (name == "play_obj_chest_open_01") opens++; }
}
static class StaticReferenceManager { public static List<Chest> AllChests = new List<Chest>(); }
#endif

class Time { public static float unscaledTime; }
#if !M6
struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
}
#endif
class BasicTrapController { public void Trigger() {} }
class HangingObjectController {}
class PressureDoorWire { public const byte EnvironmentKind = 8; }
class FireplaceWire { public const byte EnvironmentKind = 9; }
class KickableWire { public const byte EnvironmentKind = 10; }
class CrestDoorWire { public const byte EnvironmentKind = 11; }
// Unrelated environment-kind boundaries required by the current handler slice.
// These cases do not decode or replay Torch, Water or CursePot packets.
struct TorchEvent
{
    public int Id, DamageTypes;
    public uint Revision;
    public float X, Y, VelocityX, VelocityY;
    public byte Slot;
    public bool Request, Lit;
}
struct DemonFaceWaterEvent
{
    public int Id;
    public uint Sequence;
    public float X, Y;
    public byte Slot;
    public bool Request;
}
class TorchWire
{
    public const byte EnvironmentKind = 14;
    public static TorchEvent Read(byte[] packet) { throw new NotSupportedException("Torch wire is outside this fixture"); }
}
class DemonFaceWaterWire
{
    public const byte EnvironmentKind = 15;
    public static DemonFaceWaterEvent Read(byte[] packet) { throw new NotSupportedException("Water wire is outside this fixture"); }
}
#if !M6
class EnvironmentTerminalReplayTests
{
    static class RatTrapdoorWire { public const int Header = 40; public const byte EnvironmentKind = 19, State = 1; public static object Read(byte[] packet) { throw new NotSupportedException(); } }
    static class RatMazeWire { public const byte EnvironmentKind = 20; }
    static class RatBossRoomWire { public const byte EnvironmentKind = 21; }
    static class CompatCustomChestWire { public const int Header = 40; public const byte EnvironmentKind = 22; }
    static class CompatChestReconnectWire { public const int Header = 48; public const byte EnvironmentKind = 23; }
    const int BossRewardChestPacketSize = 50;
    const byte EnvironmentSellPit = 16, EnvironmentChestFuseExploded = 11;
    bool clientRecoveryRequired, clientHostResumeRequired, gunSoulWorldRecovering, gunSoulWorldRecoveryReady, verboseLogs;
    sealed class ShrineChestResult { public byte prefab, lootKind, chestType, identifier; public ushort flags; public float x, y, z; }
    bool TryReplayBossRewardChestBirth(int id) { return !environmentStates.ContainsKey(id) || environmentStates[id].bossRewardChest == null; }
    bool IsChestFuseStatus(byte status) { return status >= 9 && status <= EnvironmentChestFuseExploded; }
    bool TryReplayChestFuse(int id, Vector2 position, byte status) { throw new NotSupportedException(); }
    void HandleSellPitState(byte[] packet) { throw new NotSupportedException(); }
    void HandleRatTrapdoorState(object state) { throw new NotSupportedException(); }
    void HandleRatMazeState(byte[] packet) { throw new NotSupportedException(); }
    void HandleRatBossRoomPacket(byte[] packet) { throw new NotSupportedException(); }
    void HandleCustomChestVisualState(byte[] packet) { throw new NotSupportedException(); }
    void HandleCompatChestReconnectSnapshot(byte[] packet) { throw new NotSupportedException(); }
    private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
    private void HandleNpcBlocknerState(byte[] packet)
    { throw new NotSupportedException("Blockner state is outside the terminal replay fixture."); }
    const byte EnvironmentCursePot = 13;
    void HandleCursePotState(byte[] packet) { throw new NotSupportedException("Curse pot replay is outside this fixture"); }
    const byte RadialSlowInterfaceTrapAction = 0xDB;
    void ReceiveRadialSlowVisualTrap(byte[] packet, uint revision) { throw new NotSupportedException(); }
    void HandleTorchState(TorchEvent value) { throw new NotSupportedException("Torch replay is outside this fixture"); }
    void HandleDemonFaceWaterState(DemonFaceWaterEvent value) { throw new NotSupportedException("Water replay is outside this fixture"); }
    const int EnvironmentIndexCapacity = 4096;
    const int EnvironmentReplayMaxAttempts = 8, EnvironmentReplayGiveUpLogCap = 8;
    const float EnvironmentReplayRetrySeconds = .25f, EnvironmentReplayAttemptWindowSeconds = 2f;
    const float EnvironmentTerminalReplayRetrySeconds = 5f;
    const byte EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3;
    const byte EnvironmentSourceState = 1;
    const byte EnvironmentTableSpawn = 4, EnvironmentChest = 5;
    const byte EnvironmentChestCarried = 7;
    const byte EnvironmentTruthChestUnsealed = 8;
    const int MaxPeers = 3;
    const byte EnvironmentAlive = 0, EnvironmentBroken = 1, EnvironmentSpawned = 2, EnvironmentOpened = 3;
    const byte EnvironmentTrap = 6, EnvironmentDragunBridge = 7, EnvironmentTriggered = 5;
    const byte ProtocolRevision = 104;
    const int EnvironmentPacketSize = 40, EnvironmentFlipDirectionOffset = 26;
    class EnvironmentState
    {
        public int id, tableMajorId;
        public byte kind, lastStatus;
        public uint revision;
        public Vector2 position;
        public float hitPoints;
        public bool destroyed, terminalTrigger, coopChest, chestRevival, truthChest;
        public byte chestCarrySlot;
        public uint chestCarryToken;
        public bool chestCarryApplied;
        public ShrineChestResult bossRewardChest;
        public bool bossRewardChestSpawned;
        public object bossRewardChestInstance, waitingDragunBridge;
        public float dragunBridgeDiscoveryAt, replayOnSnapshotAt;
    }
    sealed class Component { }
    readonly bool[] environmentKindWarm = new bool[8];
    Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
    Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
    Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
    Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
    Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
    Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
    Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
    Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
    Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
    int environmentScansThisFrame, environmentReplaysThisFrame, environmentReplaysDeferred, environmentReplaysPendingMax;
    int environmentReplaysStale, environmentReplaysGaveUp, environmentReplaysGiveUpLogged;
    uint sessionEpoch = 1;
    int myFloor = 1, calls, indexedLookups, clearedRequests;
    bool targetReady, replayingTrap;
    bool targetIndexed = true;
    bool IsClient = true;
    float appliedHp;
    byte appliedStatus;
    Stopwatch profileClock = Stopwatch.StartNew();
    bool EnvironmentSceneReady() { return true; }
    Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source, bool indexedOnly)
    { if (!indexedOnly) throw new InvalidOperationException(); indexedLookups++; return targetIndexed ? new Component() : null; }
    bool TryReplayEnvironmentState(byte[] packet, Component target = null, bool indexedOnly = false)
    { calls++; appliedStatus = packet[24]; return targetReady; }
    bool ReadFoldingTableSource(EnvironmentState state, int wire) { return wire == 71; }
    bool TrySpawnFoldingTable(object spawn) { calls++; return targetReady; }
    bool TryReplayChestOpen(int id, Vector2 position) { calls++; return targetReady; }
    bool TryReplayChestCarrySource(int id, Vector2 position) { throw new NotSupportedException("Chest source replay is outside this fixture"); }
    bool TryReplayMajorHitPoints(int id, Vector2 position, float hp, Component target = null)
    { calls++; appliedHp = hp; return targetReady; }
    bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    void HandlePressureDoorState(byte[] packet) {}
    void HandleFireplaceState(byte[] packet) {}
    void HandleKickableState(byte[] packet) {}
    void HandleCrestDoorState(byte[] packet) {}
    void TryReplayDragunBridge(EnvironmentState state) {}
    void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0, byte trapAction = 0) { clearedRequests++; }
    BasicTrapController FindTrap(int id, Vector2 position) { return null; }
    HangingObjectController FindHanging(int id, Vector2 position) { return null; }
    void CallHangingFall(HangingObjectController hanging) {}
    void EnvironmentLogThrottled(string key, string text) {}
    void LogBoth(string text) {}
    double ProfileSeconds(long ticks) { return 0; }
    void PerfDeferredWork(double ms, string label) {}

    // SOURCE_METHODS

    static int checks;
    static void Check(bool value, string name)
    {
        checks++;
        if (!value)
        {
            Console.WriteLine("FAIL: " + name);
            Environment.Exit(1);
        }
    }
    byte[] Packet(byte kind, byte status, uint revision = 1, float hp = 0, int id = 1)
    {
        byte[] packet = new byte[40];
        packet[7] = ProtocolRevision;
        Buffer.BlockCopy(BitConverter.GetBytes(id), 0, packet, 8, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(revision), 0, packet, 12, 4);
        packet[24] = status;
        packet[25] = kind;
        Buffer.BlockCopy(BitConverter.GetBytes(hp), 0, packet, 28, 4);
        return packet;
    }
    static void TestSupersession()
    {
        Time.unscaledTime = 0;
        var t = new EnvironmentTerminalReplayTests();
        t.ResetEnvironmentScanBudget();
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 1, 90));
        Check(t.pendingEnvironmentReplays.ContainsKey(1) && t.calls == 0, "fresh HP is parked without a receive replay");
        t.targetReady = true;
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 2, 30));
        Check(t.calls == 0 && t.pendingEnvironmentReplayAttempts[1] == 1, "new HP replaces the earlier replay episode");
        t.DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);
        Check(t.calls == 1 && t.appliedHp == 30, "same-frame drain replays latest HP only");
        Check(t.pendingEnvironmentReplays.Count == 0
            && !t.pendingEnvironmentReplayAttempts.ContainsKey(1)
            && !t.pendingEnvironmentReplayFirstAt.ContainsKey(1)
            && !t.pendingEnvironmentReplayDeferredAt.ContainsKey(1)
            && !t.pendingEnvironmentReplayAt.ContainsKey(1)
            && !t.pendingEnvironmentReplayEpoch.ContainsKey(1)
            && !t.pendingEnvironmentReplayFloor.ContainsKey(1), "supersession clears all replay metadata");

        t = new EnvironmentTerminalReplayTests();
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 1, 90));
        t.targetReady = true;
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentBroken, 2));
        Check(t.calls == 0, "break replay does not run during receive");
        t.DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);
        Check(t.calls == 1 && t.appliedStatus == EnvironmentBroken, "break retires queued alive replay");

        t = new EnvironmentTerminalReplayTests();
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 10, 60));
        byte[] queued = t.pendingEnvironmentReplays[1];
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 10, 90));
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 9, 90));
        t.HandleEnvironmentState(t.Packet(EnvironmentChest, EnvironmentOpened, 11));
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 11, float.NaN));
        Check(Object.ReferenceEquals(queued, t.pendingEnvironmentReplays[1]),
            "duplicate stale wrong-kind malformed packets preserve valid pending replay");
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 11, 20));
        Check(BitConverter.ToUInt32(t.pendingEnvironmentReplays[1], 12) == 11
            && t.pendingEnvironmentReplayAttempts[1] == 1, "new deferred revision starts fresh episode");
        t.targetReady = true;
        Time.unscaledTime = 3;
        t.DrainEnvironmentReplays(1);
        Check(t.appliedHp == 20, "latest deferred revision wins");
        int before = t.calls;
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 11, 20));
        Check(t.calls == before, "accepted duplicate is not replayed");

        t = new EnvironmentTerminalReplayTests();
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, uint.MaxValue, 90));
        t.HandleEnvironmentState(t.Packet(EnvironmentMajor, EnvironmentAlive, 1, 10));
        Check(BitConverter.ToUInt32(t.pendingEnvironmentReplays[1], 12) == 1,
            "revision wraparound supersedes pending state");
    }
    static void TestMajorAliveRetry()
    {
        Time.unscaledTime = 0;
        var test = new EnvironmentTerminalReplayTests();
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive, 1, 12));
        Time.unscaledTime = .25f;
        test.DrainEnvironmentReplays(1);
        Check(test.pendingEnvironmentReplays.ContainsKey(1) && test.pendingEnvironmentReplayAttempts[1] == 2,
            "unresolved alive major retries after first drain");
        Check(test.pendingEnvironmentReplayAt[1] == .5f && test.pendingEnvironmentReplayFirstAt[1] == 0f
            && test.environmentReplaysGaveUp == 0, "alive major keeps original retry interval and episode");
        int before = test.calls;
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive, 1, 12));
        Check(test.calls == before && test.pendingEnvironmentReplayAttempts[1] == 2,
            "duplicate alive revision preserves the pending retry");
        test.targetReady = true;
        Time.unscaledTime = .49f;
        test.DrainEnvironmentReplays(1);
        Check(test.calls == before, "late major waits for the existing retry deadline");
        Time.unscaledTime = .5f;
        test.DrainEnvironmentReplays(1);
        Check(test.calls == before + 1 && test.appliedHp == 12 && test.pendingEnvironmentReplays.Count == 0
            && !test.pendingEnvironmentReplayAttempts.ContainsKey(1), "late major receives the parked HP once");
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive, 1, 12));
        test.DrainEnvironmentReplays(1);
        Check(test.calls == before + 1, "completed alive revision is not replayed again");
        Time.unscaledTime = 0;
        var plain = new EnvironmentTerminalReplayTests();
        plain.DeferEnvironmentReplay(1, plain.Packet(EnvironmentMinor, EnvironmentAlive));
        Time.unscaledTime = .25f;
        plain.DrainEnvironmentReplays(1);
        Check(plain.calls == 0 && plain.pendingEnvironmentReplays.Count == 0,
            "plain alive remains complete without a dispatch");
        var exhausted = Exhaust(EnvironmentMajor, EnvironmentAlive);
        Check(exhausted.pendingEnvironmentReplays.Count == 0 && exhausted.environmentReplaysGaveUp == 1,
            "alive major keeps the original exhausted episode policy");
        Time.unscaledTime = 0f;
        var late = new EnvironmentTerminalReplayTests();
        byte[] current = late.Packet(EnvironmentTrap, EnvironmentTriggered);
        late.HandleEnvironmentState(current);
        while (late.HasPendingForTest(1))
        {
            Time.unscaledTime = late.pendingEnvironmentReplayAt[1];
            late.DrainEnvironmentReplays(1);
        }
        late.HandleEnvironmentState(current);
        Check(!late.HasPendingForTest(1), "duplicate during abandoned-episode cooldown is not requeued");
        Time.unscaledTime += EnvironmentTerminalReplayRetrySeconds;
        late.HandleEnvironmentState(current);
        Check(late.HasPendingForTest(1), "late equal authoritative snapshot starts a new episode");
        late.targetReady = true;
        Time.unscaledTime = late.pendingEnvironmentReplayAt[1];
        late.DrainEnvironmentReplays(1);
        Check(!late.HasPendingForTest(1) && late.appliedStatus == EnvironmentTriggered, "late target recovers from equal snapshot");
    }
    bool HasPendingForTest(int id) { return pendingEnvironmentReplays.ContainsKey(id); }

    static void TestSameFrameDrain()
    {
        Time.unscaledTime = 1;
        var test = new EnvironmentTerminalReplayTests { targetIndexed = false };
        byte[] first = test.Packet(EnvironmentMajor, EnvironmentAlive, 1, 60);
        test.HandleEnvironmentState(first);
        Array.Clear(first, 0, first.Length);
        Check(test.indexedLookups == 0 && test.calls == 0 && test.pendingEnvironmentReplayAt[1] == Time.unscaledTime
            && test.pendingEnvironmentReplays[1][25] == EnvironmentMajor,
            "receive defers an owned packet without resolving the index");
        byte[] terminal = test.Packet(EnvironmentMajor, EnvironmentBroken, 2);
        test.HandleEnvironmentState(terminal);
        Array.Clear(terminal, 0, terminal.Length);
        Check(test.calls == 0 && test.clearedRequests == 1 && test.environmentStates[1].revision == 2,
            "terminal advances the ledger and completes local requests before deferred replay");
        test.targetReady = true;
        test.DrainEnvironmentReplays(1);
        Check(test.calls == 1 && test.appliedStatus == EnvironmentBroken && test.pendingEnvironmentReplays.Count == 0,
            "update replays only the newest revision after receive storage is reused");

        test = new EnvironmentTerminalReplayTests { targetReady = true };
        byte[] table = test.Packet(EnvironmentTableSpawn, EnvironmentSpawned);
        BitConverter.GetBytes(71).CopyTo(table, 32);
        test.HandleEnvironmentState(table);
        Check(test.calls == 0 && test.pendingEnvironmentReplayAt[1] == Time.unscaledTime,
            "cold folding table is deferred before spawn attempts to warm its index");
        test.DrainEnvironmentReplays(1);
        Check(test.calls == 1 && test.pendingEnvironmentReplays.Count == 0, "table spawn replays in update");

        test = new EnvironmentTerminalReplayTests { targetReady = true };
        for (int id = 1; id <= EnvironmentReplayDrainPerFrame + 1; id++)
            test.HandleEnvironmentState(test.Packet(EnvironmentTrap, EnvironmentTriggered, id: id));
        Check(test.calls == 0, "trap burst is queued during receive");
        test.DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);
        Check(test.calls == EnvironmentReplayDrainPerFrame && test.pendingEnvironmentReplays.Count == 1,
            "same-frame drain respects the replay budget");
        test.DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);
        Check(test.calls == EnvironmentReplayDrainPerFrame + 1 && test.pendingEnvironmentReplays.Count == 0,
            "following tick drains the remainder");
    }

    static void TestCapacity()
    {
        Time.unscaledTime = 0;
        var t = new EnvironmentTerminalReplayTests();
        for (int id = 1; id <= EnvironmentIndexCapacity; id++)
            t.DeferEnvironmentReplay(id, t.Packet(EnvironmentMajor, EnvironmentAlive, 1, 90, id));
        byte[] latest = t.Packet(EnvironmentMajor, EnvironmentBroken, 2);
        t.DeferEnvironmentReplay(1, latest);
        Check(t.pendingEnvironmentReplays[1][24] == EnvironmentBroken,
            "full queue accepts replacement for existing id");
        latest[24] = EnvironmentAlive;
        Check(t.pendingEnvironmentReplays[1][24] == EnvironmentBroken, "replacement packet is cloned");
        t.DeferEnvironmentReplay(EnvironmentIndexCapacity + 1, latest);
        Check(t.pendingEnvironmentReplays.Count == EnvironmentIndexCapacity
            && t.environmentReplaysDeferred == EnvironmentIndexCapacity, "capacity and admission counters remain bounded");
    }
    static EnvironmentTerminalReplayTests Exhaust(byte kind, byte status)
    {
        Time.unscaledTime = 0;
        var t = new EnvironmentTerminalReplayTests();
        t.DeferEnvironmentReplay(1, t.Packet(kind, status));
        for (int i = 1; i <= 8; i++)
        {
            Time.unscaledTime = t.pendingEnvironmentReplayAt[1];
            t.DrainEnvironmentReplays(1);
        }
        return t;
    }
    static void Main()
    {
        TestSupersession();
        TestMajorAliveRetry();
        TestSameFrameDrain();
        TestCapacity();
        for (byte kind = 1; kind <= 3; kind++)
        {
            var t = Exhaust(kind, EnvironmentBroken);
            Check(t.pendingEnvironmentReplays.ContainsKey(1), "retain unresolved terminal kind " + kind);
            Check(t.environmentReplaysGaveUp == 0, "terminal is not discarded");
            float next = Time.unscaledTime + 5f;
            Check(t.pendingEnvironmentReplayAt[1] == next, "five second backoff");
            int before = t.calls;
            Time.unscaledTime = next - .01f;
            t.DrainEnvironmentReplays(1);
            Check(t.calls == before, "no hot loop");
            Time.unscaledTime = next;
            t.DrainEnvironmentReplays(1);
            Check(t.calls == before + 1 && t.pendingEnvironmentReplayAt[1] == next + 5f,
                "subsequent misses stay slow beyond episode window");
            t.targetReady = true;
            Time.unscaledTime = next + 5f;
            t.DrainEnvironmentReplays(1);
            Check(!t.pendingEnvironmentReplays.ContainsKey(1), "late native target recovers");
            Check(!t.pendingEnvironmentReplayAttempts.ContainsKey(1), "success clears attempts");
            before = t.calls;
            Time.unscaledTime = 100f;
            t.DrainEnvironmentReplays(1);
            Check(t.calls == before, "success is not replayed again");
        }
        var floor = Exhaust(EnvironmentMajor, EnvironmentBroken);
        floor.myFloor++;
        floor.targetReady = true;
        Time.unscaledTime = floor.pendingEnvironmentReplayAt[1];
        int prior = floor.calls;
        floor.DrainEnvironmentReplays(1);
        Check(floor.calls == prior && floor.environmentReplaysStale == 1, "floor isolation");
        var epoch = Exhaust(EnvironmentMajor, EnvironmentBroken);
        epoch.sessionEpoch++;
        epoch.targetReady = true;
        Time.unscaledTime = epoch.pendingEnvironmentReplayAt[1];
        prior = epoch.calls;
        epoch.DrainEnvironmentReplays(1);
        Check(epoch.calls == prior && epoch.environmentReplaysStale == 1, "session isolation");
        var other = Exhaust(EnvironmentChest, EnvironmentOpened);
        Check(other.pendingEnvironmentReplays.Count == 0 && other.environmentReplaysGaveUp == 1,
            "non-break replay policy unchanged");
        var budget = Exhaust(EnvironmentMajor, EnvironmentBroken);
        budget.DeferEnvironmentReplay(2, budget.Packet(EnvironmentMajor, EnvironmentBroken));
        Time.unscaledTime = budget.pendingEnvironmentReplayAt[1];
        prior = budget.calls;
        budget.DrainEnvironmentReplays(1);
        Check(budget.calls == prior + 1, "per-frame drain budget retained");
        Console.WriteLine("checks=" + checks + " failures=0 nativeUnityExecution=false");
    }
}
#else
// M6 uses the real 0x7D writer, receiver, lookup/precedence, spawn guard and
// visual repair methods. Room objects and transport/native callbacks are local fakes.
namespace EtgMultiplayer
{
    internal static class CompatPickupCatalog { public const int MaxKeyBytes = 128; }
    internal sealed class ShrineChestResult
    {
        public byte prefab, lootKind, chestType, identifier;
        public ushort flags;
        public float x, y, z;
    }
    internal sealed partial class EnvironmentState
    {
        public int id, tableSourceWire, tableMajorId, snapshotReplayCycles;
        public byte kind, lastStatus, chestCarrySlot;
        public uint revision, chestCarryToken;
        public Vector2 position;
        public Vector2? majorBreakDirection;
        public float hitPoints, fuseEndsAt, replayOnSnapshotAt, dragunBridgeDiscoveryAt;
        public float? flamePipeEndsAt;
        public bool destroyed, terminalTrigger, chestRevival, truthChest, chestCarryApplied, terminalApplied;
        public ShrineChestResult bossRewardChest;
        public bool bossRewardChestSpawned;
        public Chest bossRewardChestInstance, fuseChest;
        public object waitingDragunBridge;
    }
    public partial class EtgMultiplayerPlugin
    {
        private static class RatTrapdoorWire
        {
            public const int Header = 40;
            public const byte EnvironmentKind = 19, State = 1;
            public static object Read(byte[] packet) { throw new NotSupportedException(); }
        }
        private static class RatMazeWire { public const byte EnvironmentKind = 20; }
        private static class RatBossRoomWire { public const byte EnvironmentKind = 21; }
        private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
        private const byte EnvironmentCursePot = 13, EnvironmentSellPit = 16, EnvironmentDragunBridge = 7;
        private const byte EnvironmentTruthChestUnsealed = 8;
        private const int BossRewardChestPacketSize = 50, MaxPeers = 3, EnvironmentSourceState = 0;
        private const uint Magic = WireProtocol.Magic;
        private static readonly FieldInfo ChestBreakOverride = typeof(Chest).GetField("overrideBreakAnimName");
        private static readonly FieldInfo ChestIsMimicField = typeof(Chest).GetField("IsMimic");
        private static readonly FieldInfo ChestSpawnPending = typeof(Chest).GetField("TemporarilyUnopenable");
        private EtgMultiplayerPlugin environmentState { get { return this; } }
        private readonly Dictionary<Chest, ChestTerminalView> chestTerminalViews = new Dictionary<Chest, ChestTerminalView>();
        private readonly HashSet<int> completedMimicChestSources = new HashSet<int>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
        private readonly bool[] environmentKindWarm = new bool[8];
        private EnvironmentState lightingClientChest;
        private bool replayingCoopChestBreak, replayingChestFuse, replayingEnvironment, verboseLogs, hold, TransportReady;
        private int environmentColumnRegressions;
        private void HandleRatTrapdoorState(object value) { throw new NotSupportedException(); }
        private void HandleRatMazeState(byte[] p) { throw new NotSupportedException(); }
        private void HandleRatBossRoomPacket(byte[] p) { throw new NotSupportedException(); }
        private void HandleNpcBlocknerState(byte[] p) { throw new NotSupportedException(); }
        private void HandleSellPitState(byte[] p) { throw new NotSupportedException(); }
        private void HandleCursePotState(byte[] p) { throw new NotSupportedException(); }
        private void HandleDemonFaceWaterState(DemonFaceWaterEvent ev) { throw new NotSupportedException(); }
        private void HandleCrestDoorState(byte[] p) { throw new NotSupportedException(); }
        private void HandleKickableState(byte[] p) { throw new NotSupportedException(); }
        private void HandleFireplaceState(byte[] p) { throw new NotSupportedException(); }
        private void HandlePressureDoorState(byte[] p) { throw new NotSupportedException(); }
        private const byte RadialSlowInterfaceTrapAction = 0xDB;
        private void ReceiveRadialSlowVisualTrap(byte[] packet, uint revision) { throw new NotSupportedException(); }
        private void HandleTorchState(TorchEvent ev) { throw new NotSupportedException(); }
        private void TryReplayDragunBridge(EnvironmentState state) { throw new NotSupportedException(); }
        private bool TrySpawnFoldingTable(EnvironmentState state) { throw new NotSupportedException(); }
        private bool ReadFoldingTableSource(EnvironmentState state, int value) { throw new NotSupportedException(); }
        private void BroadcastWorldPacket(byte[] p) { throw new NotSupportedException(); }
        private void EnvironmentLogThrottled(string key, string message) {}
        private void LogBoth(string text) { throw new InvalidOperationException(text); }
        private bool ClientRecoveryEnvironmentHeld() { return hold; }
        private bool EnvironmentReplayAllowed() { return true; }
        private bool TryReplayBossRewardChestBirth(int id) { return true; }
        private bool BossRewardChestSpawning(Chest chest) { return false; }
        private int ResolveChestIdAlias(int id) { return id; }
        private bool IsChestCarrySourceTerminal(int id)
        {
            EnvironmentState state;
            return environmentStates.TryGetValue(id, out state) && state.lastStatus == EnvironmentChestCarried;
        }
        private bool TryReplayChestCarrySource(int id, Vector2 p) { return true; }
        private static bool IsNpcPersonalReward(Chest chest) { return false; }
        private void ApplyTruthChestUnseal(Chest chest) {}
        private object RunChestExchange(Chest chest, bool delay) { return null; }
        private class Coop { public object routine; }
        private Coop ChangeCoopChest(Chest chest, bool coop) { return new Coop(); }
        private void DeferEnvironmentReplay(int id, byte[] packet, bool readyForUpdate = false) { pendingEnvironmentReplays[id] = packet; }
        private void ClearPendingEnvironmentReplay(int id) { pendingEnvironmentReplays.Remove(id); }
        private void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0, byte trapAction = 0) {}
        private void ConfirmEnvironmentApplied(byte[] p) { environmentStates[BitConverter.ToInt32(p, 8)].terminalApplied = true; }
        private Component FindEnvironmentObject(int id, byte kind, Vector2 pos, int source, bool indexedOnly = false)
        {
            foreach (Chest c in testWorldChests.Values)
                if (c.majorBreakable != null && c.majorBreakable.id == id) return c.majorBreakable;
            return null;
        }
        private bool TryReplayEnvironmentState(byte[] p, Component target = null, bool indexedOnly = false)
        {
            int id = BitConverter.ToInt32(p, 8);
            if (p[25] == EnvironmentMajor) return TryReplayBrokenMajor((MajorBreakable)target, id, Vector2.zero, p);
            if (p[24] == EnvironmentBroken) return TryReplayBrokenChest(id, Vector2.zero);
            if (p[24] == EnvironmentChestCarried) return ReplayRetiredChestCarry(id, Vector2.zero);
            if (p[24] == EnvironmentChestMimicTransformed)
            {
                completedMimicChestSources.Add(id); // native object destruction is not simulated
                return TrackChestEnd(testWorldChests[id], ChestEnd.Retired, null, false);
            }
            throw new NotSupportedException();
        }
        private Chest MakeInstance(int id, RoomHandler room)
        {
            Chest c = CompatChestReconnectTests.MakeChest("native", 10, 19, "closed", "open", new Vector3(id, 7, 0), room);
            c.majorBreakable = new MajorBreakable { id = id + 1000, chest = c };
            testWorldChests[id] = c;
            testChestIds[c] = id;
            return c;
        }
        private void Deliver(int id, byte kind, byte status, uint revision)
        {
            byte[] packet = BuildEnvironmentStatePacket(new EnvironmentState
                { id = id, kind = kind, revision = revision, chestCarryToken = 1 }, status);
            if (packet.Length != 40 || packet[4] != 0x7D) throw new InvalidOperationException("environment wire changed");
            HandleEnvironmentState(packet);
        }
        private static System.Collections.IEnumerator SpawnTail(Chest chest)
        {
            yield return null;
            chest.sprite.spriteId = 10;
            chest.spriteAnimator.Play("idle");
        }
        internal void TestChestReplay(RoomHandler room)
        {
            Action<string, bool> check = CompatChestReconnectTests.Check;
            Instance = this;
            Chest c = MakeInstance(510, room);
            c.IsMimic = true;
            c.spriteAnimator.Play("breathe");
            c.specRigidbody.enabled = false;
            c.sprite.renderer.enabled = false;
            c.TemporarilyUnopenable = true;
            c.majorBreakable.TemporarilyInvulnerable = true;
            System.Collections.IEnumerator spawn = SpawnTail(c);
            ChestTerminalSpawnPostfix(c, ref spawn);
            check("spawn-start", spawn.MoveNext());
            Deliver(510, EnvironmentChest, EnvironmentOpened, 100);
            check("open-pending-not-ack-on-flags", c.IsOpen && !environmentStates[510].terminalApplied && !c.IsMimic);
            check("spawn-no-reoccupation", !spawn.MoveNext() && !c.TemporarilyUnopenable && !c.majorBreakable.TemporarilyInvulnerable
                && c.specRigidbody.enabled && !room.IsRegistered(c));
            BraveTime.ScaledTimeSinceStartup += 4f;
            check("verified-open-frame", TryReplayChestOpen(510, Vector2.zero) && c.sprite.spriteId == 19
                && !c.spriteAnimator.Playing && c.sprite.renderer.enabled && !c.majorBreakable.usesTemporaryZeroHitPointsState);
            c.sprite.spriteId = 10;
            c.spriteAnimator.Play("breathe");
            c.IsMimic = true;
            room.RegisterInteractable(c);
            RepairTerminalChests();
            check("reenter-open-repair", c.sprite.spriteId == 19 && !c.IsMimic && !c.spriteAnimator.Playing && !room.IsRegistered(c));
            int writes = c.sprite.SetSpriteCalls;
            Deliver(510, EnvironmentChest, EnvironmentSpawned, 101);
            Deliver(1510, EnvironmentMajor, EnvironmentAlive, 1);
            RepairTerminalChests();
            check("late-alive-no-zero-hp-art", c.majorBreakable.damage == 0 && c.sprite.SetSpriteCalls == writes
                && environmentStates[510].lastStatus == EnvironmentOpened);
            Deliver(1510, EnvironmentMajor, EnvironmentBroken, 2);
            BraveTime.ScaledTimeSinceStartup += 4f;
            RepairTerminalChests();
            check("open-then-broken", c.IsBroken && c.sprite.spriteId == 21 && !c.specRigidbody.enabled);
            Deliver(510, EnvironmentChest, EnvironmentOpened, 102);
            Deliver(1510, EnvironmentMajor, EnvironmentAlive, 3);
            Deliver(1510, EnvironmentMajor, EnvironmentBroken, 4);
            check("separate-revision-no-repeat-break", environmentStates[1510].revision == 4 && environmentStates[510].revision == 102
                && c.majorBreakable.breaks == 1 && c.sprite.spriteId == 21 && !c.specRigidbody.enabled);
            check("repair-no-gameplay", AkSoundEngine.opens == 1 && c.OpenCalls == 0 && c.DetermineContentsCalls == 0
                && c.SpewContentsCalls == 0 && c.exchanges == 0);
            Chest damaged = MakeInstance(511, room);
            Deliver(1511, EnvironmentMajor, EnvironmentAlive, 10);
            check("temporary-zero-is-not-broken", !damaged.IsBroken && damaged.sprite.spriteId == 7 && damaged.majorBreakable.damage == 1);
            Deliver(1511, EnvironmentMajor, EnvironmentBroken, 11);
            Deliver(511, EnvironmentChest, EnvironmentOpened, 1);
            BraveTime.ScaledTimeSinceStartup += 4f;
            RepairTerminalChests();
            check("broken-before-open", !damaged.IsOpen && damaged.sprite.spriteId == 21 && !damaged.specRigidbody.enabled);
            damaged.sprite.spriteId = 10;
            damaged.specRigidbody.enabled = true;
            RepairTerminalChests();
            check("broken-self-heal", damaged.sprite.spriteId == 21 && !damaged.specRigidbody.enabled);
            Chest fused = MakeInstance(512, room);
            fused.IsMimic = true;
            Deliver(512, EnvironmentChest, EnvironmentChestFuseLit, 1);
            Deliver(512, EnvironmentChest, EnvironmentChestFuseExploded, 2);
            Deliver(512, EnvironmentChest, EnvironmentChestFuseExploded, 3);
            Deliver(512, EnvironmentChest, EnvironmentOpened, 4);
            BraveTime.ScaledTimeSinceStartup += 4f;
            RepairTerminalChests();
            check("fuse-broken-once", fused.explosions == 1 && !fused.IsMimic && fused.sprite.spriteId == 21
                && fused.extantFuse == null && !fused.specRigidbody.enabled);
            Chest late = MakeInstance(513, room);
            late.spriteAnimator.Library.Clips.Remove("open");
            Deliver(513, EnvironmentChest, EnvironmentOpened, 1);
            check("missing-clip-not-ack", late.IsOpen && !environmentStates[513].terminalApplied
                && !TryReplayChestOpen(513, Vector2.zero));
            late.spriteAnimator.Library.AddClip("open", late.sprite.Collection, 17, 19);
            RepairTerminalChests();
            check("late-clip-repair", late.sprite.spriteId == 19 && TryReplayChestOpen(513, Vector2.zero) && AkSoundEngine.opens == 2);
            late.majorBreakable.IsDestroyed = true;
            late.spriteAnimator.Play("idle");
            RepairTerminalChests();
            check("native-break-after-open-no-packet", late.IsBroken && late.sprite.spriteId == 21
                && !late.spriteAnimator.Playing && !late.specRigidbody.enabled && late.majorBreakable.breaks == 0);
            Chest native = MakeInstance(514, room);
            native.majorBreakable.IsDestroyed = true;
            Deliver(1514, EnvironmentMajor, EnvironmentBroken, 1);
            check("native-flag-only-repaired", native.sprite.spriteId == 21 && native.majorBreakable.breaks == 0 && native.IsBroken);
            Chest carry = MakeInstance(515, room);
            carry.spriteAnimator.Play("spawn");
            Deliver(515, EnvironmentChest, EnvironmentChestCarried, 2);
            Deliver(1515, EnvironmentMajor, EnvironmentBroken, 20);
            check("retired-carry-no-break", carry.majorBreakable.breaks == 0 && !carry.spriteAnimator.Playing && !carry.specRigidbody.enabled);
            Deliver(511, EnvironmentChest, EnvironmentChestMimicTransformed, 2);
            hold = true;
            Deliver(511, EnvironmentChest, EnvironmentOpened, 3);
            hold = false;
            check("retired-wins-during-recovery", CurrentChestEnd(damaged, 511) == ChestEnd.Retired
                && environmentStates[511].lastStatus == EnvironmentChestMimicTransformed);
            Chest broken = MakeInstance(516, room);
            Deliver(516, EnvironmentChest, EnvironmentBroken, 9);
            Deliver(516, EnvironmentChest, EnvironmentOpened, 8);
            BraveTime.ScaledTimeSinceStartup += 4f;
            RepairTerminalChests();
            check("chest-broken-alone", broken.IsBroken && !broken.IsOpen && broken.sprite.spriteId == 21);
            string customKey = "mod.m6:custom";
            Chest shell = MakeInstance(517, room);
            shell.spriteAnimator.Library.Clips.Remove("break");
            shell.spriteAnimator.Library.AddClip("alt", shell.sprite.Collection, 54, 55);
            check("register-custom-shell", CompatApi.RegisterCustomChestVisual(customKey, shell, "closed", "alt"));
            Chest adapter = MakeInstance(518, room);
            HandleCustomChestVisualState(CompatCustomChestWire.Build(518, 1, 518, 7, false, customKey, 255));
            Deliver(518, EnvironmentChest, EnvironmentOpened, 10);
            BraveTime.ScaledTimeSinceStartup += 4f;
            RepairTerminalChests();
            check("custom-open-frame", adapter.sprite.spriteId == 55);
            Deliver(1518, EnvironmentMajor, EnvironmentBroken, 1);
            HandleCustomChestVisualState(CompatCustomChestWire.Build(518, 2, 518, 7, false, customKey, 255));
            HandleCompatChestReconnectSnapshot(CompatChestReconnectWire.Build(7, 2, NetworkRoomKey(room.area.basePosition),
                518, 99, 518, 7, true, "mod.alpha:gold_vault", 255));
            check("shell-and-reconnect-never-cover-break", adapter.sprite.spriteId == 21 && !adapter.specRigidbody.enabled);
        }
    }
}
#endif
