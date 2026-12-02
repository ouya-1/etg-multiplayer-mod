using System;
using System.Collections.Generic;
using System.Diagnostics;

class Time { public static float unscaledTime; }
struct Vector2
{
    public float x, y;
    public static Vector2 zero { get { return new Vector2(); } }
    public Vector2(float x, float y) { this.x = x; this.y = y; }
}
class Component {}
class MajorBreakable : Component
{
    public float HitPoints = 40;
    public bool IsDestroyed, TemporarilyInvulnerable, enabled = true;
    public bool usesTemporaryZeroHitPointsState = true;
    public int spriteId = 2, zeroHpSpriteId = 17, damageCalls;
    public bool lastEnemy, lastExplosion, lastForce;
    public Vector2 lastDirection;
    public Action<float> OnDamaged;
    public void ApplyDamage(float damage, Vector2 direction, bool enemy, bool explosion, bool force)
    {
        damageCalls++;
        lastDirection = direction;
        lastEnemy = enemy;
        lastExplosion = explosion;
        lastForce = force;
        if (IsDestroyed || TemporarilyInvulnerable || !enabled) return;
        HitPoints -= damage;
        if (OnDamaged != null) OnDamaged(damage);
        if (HitPoints <= 0)
        {
            if (usesTemporaryZeroHitPointsState) spriteId = zeroHpSpriteId;
            else IsDestroyed = true;
        }
    }
}
class BasicTrapController { public void Trigger() {} }
class HangingObjectController {}
class PressureDoorWire { public const byte EnvironmentKind = 8; }
class FireplaceWire { public const byte EnvironmentKind = 9; }
class KickableWire { public const byte EnvironmentKind = 10; }
class CrestDoorWire { public const byte EnvironmentKind = 11; }
partial class MajorHitPointsCompletionTests
{
    private static class NpcBlocknerWire { public const byte EnvironmentKind = 17; }
    private void HandleNpcBlocknerState(byte[] packet)
    { throw new NotSupportedException("Blockner state is outside the major hit-points fixture."); }
    const byte ProtocolRevision = 151;
    const byte EnvironmentTruthChestUnsealed = 8;
    class EnvironmentState
    {
        public int id;
        public byte kind, lastStatus;
        public uint revision;
        public Vector2 position;
        public float hitPoints;
        public bool destroyed, terminalTrigger, truthChest;
    }
    Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
    Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
    Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
    Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
    Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
    Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
    Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
    Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
    Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
    int environmentReplaysThisFrame, environmentReplaysDeferred, environmentReplaysPendingMax;
    int environmentReplaysStale, environmentReplaysGaveUp, environmentReplaysGiveUpLogged;
    int environmentColumnRegressions, otherCalls;
    uint sessionEpoch = 1;
    int myFloor = 1;
    bool IsClient = true, targetReady = true, replayingEnvironment, replayingTrap;
    MajorBreakable target = new MajorBreakable();
    Stopwatch profileClock = Stopwatch.StartNew();
    readonly bool[] environmentKindWarm = new bool[8];
    Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source, bool indexedOnly = false)
    { return targetReady && id == 1 ? target : null; }
    bool EnvironmentSceneReady() { return true; }
    bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    bool TryReplayEnvironmentState(byte[] packet, Component target = null, bool indexedOnly = false)
    { otherCalls++; this.target.IsDestroyed = true; return true; }
    bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw new NotSupportedException(); }
    bool TrySpawnFoldingTable(object spawn) { otherCalls++; return true; }
    bool TryReplayChestOpen(Vector2 position) { otherCalls++; return true; }
    void HandlePressureDoorState(byte[] packet) {}
    void HandleFireplaceState(byte[] packet) {}
    void HandleKickableState(byte[] packet) {}
    void HandleCrestDoorState(byte[] packet) {}
    void TryReplayDragunBridge(EnvironmentState state) {}
    void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0) {}
    BasicTrapController FindTrap(int id, Vector2 position) { return null; }
    HangingObjectController FindHanging(int id, Vector2 position) { return null; }
    void CallHangingFall(HangingObjectController hanging) {}
    void EnvironmentLogThrottled(string key, string text) {}
    void LogBoth(string text) {}
    double ProfileSeconds(long ticks) { return 0; }
    void PerfDeferredWork(double milliseconds, string kind) {}
    static int checks;
    static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + name);
    }
    byte[] Packet(byte kind, byte status, uint revision = 1, float hp = 0)
    {
        byte[] packet = new byte[EnvironmentPacketSize];
        packet[7] = ProtocolRevision;
        Buffer.BlockCopy(BitConverter.GetBytes(1), 0, packet, 8, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(revision), 0, packet, 12, 4);
        packet[24] = status;
        packet[25] = kind;
        Buffer.BlockCopy(BitConverter.GetBytes(hp), 0, packet, 28, 4);
        return packet;
    }
    static void TestNativeBoundaryCompletion()
    {
        var test = new MajorHitPointsCompletionTests();
        test.target.TemporarilyInvulnerable = true;
        Check(!test.TryReplayMajorHitPoints(1, Vector2.zero, 0), "invulnerable no-op is incomplete");
        Check(test.target.HitPoints == 40 && test.target.spriteId == 2 && !test.replayingEnvironment,
            "no-op preserves native state and clears replay flag");
        test.target.TemporarilyInvulnerable = false;
        test.target.enabled = false;
        Check(!test.TryReplayMajorHitPoints(1, Vector2.zero, 0), "disabled no-op is incomplete");
        test.target.enabled = true;
        test.target.OnDamaged = delegate(float damage) { Check(test.replayingEnvironment, "native callback owns replay flag"); };
        Check(test.TryReplayMajorHitPoints(1, Vector2.zero, 0), "effective native damage reaches target");
        Check(test.target.HitPoints == 0 && test.target.spriteId == 17 && !test.target.IsDestroyed,
            "temporary zero HP changes sprite without destroying chest model");
        Check(test.target.lastForce && !test.target.lastEnemy && !test.target.lastExplosion
            && test.target.lastDirection.x == 0 && test.target.lastDirection.y == 0,
            "existing five native damage arguments preserved");
        int before = test.target.damageCalls;
        Check(test.TryReplayMajorHitPoints(1, Vector2.zero, 0)
            && test.TryReplayMajorHitPoints(1, Vector2.zero, 10) && test.target.damageCalls == before,
            "equal or lower current HP is already complete without damage");
        test.target.IsDestroyed = true;
        Check(test.TryReplayMajorHitPoints(1, Vector2.zero, -1) && test.target.damageCalls == before,
            "destroyed target is complete without damage");
        test.targetReady = false;
        Check(!test.TryReplayMajorHitPoints(1, Vector2.zero, 0), "missing native target remains incomplete");
        test = new MajorHitPointsCompletionTests();
        test.target.OnDamaged = delegate(float damage) { test.target.HitPoints = 20; };
        Check(!test.TryReplayMajorHitPoints(1, Vector2.zero, 10), "partial model change does not reach target");
        test.target.OnDamaged = null;
        test.target.usesTemporaryZeroHitPointsState = false;
        Check(test.TryReplayMajorHitPoints(1, Vector2.zero, 0) && test.target.IsDestroyed,
            "native destruction model completes replay");
    }
    static void TestSpawnDelayAndDuplicates()
    {
        for (int quality = 0; quality < 3; quality++)
        {
            Time.unscaledTime = 0;
            var test = new MajorHitPointsCompletionTests();
            test.target.spriteId = new int[] { 2, 22, 47 }[quality];
            test.target.zeroHpSpriteId = new int[] { 17, 38, 58 }[quality];
            test.target.TemporarilyInvulnerable = true;
            byte[] packet = test.Packet(EnvironmentMajor, EnvironmentAlive, 7, 0);
            test.HandleEnvironmentState(packet);
            Check(test.pendingEnvironmentReplays.ContainsKey(1), "spawn no-op queues received revision");
            byte[] queued = test.pendingEnvironmentReplays[1];
            test.HandleEnvironmentState(packet);
            Check(Object.ReferenceEquals(queued, test.pendingEnvironmentReplays[1]) && test.target.damageCalls == 1,
                "duplicate does not clear pending or apply damage again");
            Time.unscaledTime = .25f;
            test.DrainEnvironmentReplays(1);
            Check(test.pendingEnvironmentReplays.ContainsKey(1) && test.pendingEnvironmentReplayAttempts[1] == 2,
                "first failed alive drain remains queued");
            Check(test.target.HitPoints == 40 && test.target.spriteId != test.target.zeroHpSpriteId,
                "failed drain does not fabricate native zero visual");
            test.target.TemporarilyInvulnerable = false;
            Time.unscaledTime = .5f;
            test.DrainEnvironmentReplays(1);
            Check(test.target.HitPoints == 0 && test.target.spriteId == test.target.zeroHpSpriteId
                && !test.pendingEnvironmentReplays.ContainsKey(1) && !test.pendingEnvironmentReplayAttempts.ContainsKey(1),
                "unlock reaches zero visual and retires original packet without host resend");
            int before = test.target.damageCalls;
            test.HandleEnvironmentState(packet);
            test.DrainEnvironmentReplays(1);
            Check(test.target.damageCalls == before, "completed revision is not damaged twice");
        }
    }
    static void TestSupersessionAndPolicy()
    {
        Time.unscaledTime = 0;
        var test = new MajorHitPointsCompletionTests();
        test.target.TemporarilyInvulnerable = true;
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive, 1, 20));
        test.environmentReplaysThisFrame = 0;
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive, 2, 0));
        Check(BitConverter.ToUInt32(test.pendingEnvironmentReplays[1], 12) == 2
            && test.pendingEnvironmentReplayAttempts[1] == 1, "new HP revision replaces queued episode");
        test.target.TemporarilyInvulnerable = false;
        Time.unscaledTime = .25f;
        test.DrainEnvironmentReplays(1);
        Check(test.target.HitPoints == 0, "newer queued HP owns native replay");
        test = new MajorHitPointsCompletionTests();
        test.target.TemporarilyInvulnerable = true;
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive));
        test.environmentReplaysThisFrame = 0;
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentBroken, 2));
        int before = test.target.damageCalls;
        Time.unscaledTime = .5f;
        test.DrainEnvironmentReplays(1);
        Check(test.target.damageCalls == before && !test.pendingEnvironmentReplays.ContainsKey(1),
            "newer terminal clears pending HP before unrelated consumer stub");
        test = new MajorHitPointsCompletionTests();
        test.HandleEnvironmentState(test.Packet(EnvironmentMinor, EnvironmentAlive));
        Check(test.target.damageCalls == 0 && test.otherCalls == 0 && test.pendingEnvironmentReplays.Count == 0,
            "ordinary alive needs no replay");
        for (int scope = 0; scope < 2; scope++)
        {
            Time.unscaledTime = 0;
            test = new MajorHitPointsCompletionTests();
            test.target.TemporarilyInvulnerable = true;
            test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive));
            before = test.target.damageCalls;
            if (scope == 0) test.myFloor++;
            else test.sessionEpoch++;
            Time.unscaledTime = .25f;
            test.DrainEnvironmentReplays(1);
            Check(test.target.damageCalls == before && test.environmentReplaysStale == 1
                && test.pendingEnvironmentReplays.Count == 0, "original floor or epoch policy drops old packet");
        }
        Time.unscaledTime = 0;
        test = new MajorHitPointsCompletionTests();
        test.target.TemporarilyInvulnerable = true;
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive));
        for (int attempt = 1; attempt <= 8; attempt++)
        {
            Time.unscaledTime = test.pendingEnvironmentReplayAt[1];
            test.DrainEnvironmentReplays(1);
        }
        Check(test.environmentReplaysGaveUp == 1 && test.pendingEnvironmentReplays.Count == 0,
            "eight actual attempts remain bounded");
        Time.unscaledTime = 0;
        test = new MajorHitPointsCompletionTests();
        test.target.TemporarilyInvulnerable = true;
        test.HandleEnvironmentState(test.Packet(EnvironmentMajor, EnvironmentAlive));
        test.pendingEnvironmentReplayAttempts[1] = 8;
        Time.unscaledTime = 3;
        test.DrainEnvironmentReplays(1);
        Check(test.environmentReplaysGaveUp == 1 && !test.pendingEnvironmentReplays.ContainsKey(1),
            "exhausted ordinary episode stops after the minimum time");
    }
    public static void Main()
    {
        TestNativeBoundaryCompletion();
        TestSpawnDelayAndDuplicates();
        TestSupersessionAndPolicy();
        Console.WriteLine("MAJOR-HP-COMPLETION checks=" + checks + " failures=0 FAKE_NATIVE_BOUNDARY");
    }
}
