#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$index = New-TestInputIndex -VirtualSource @(
    foreach ($path in 'src/Presentation/EtgMultiplayerEnemyViews.cs','src/World/EtgMultiplayerEnvironmentReplayViews.cs') {
        @{Path=$path;Text=[IO.File]::ReadAllText((Join-Path $repo $path))}
    }
    @{Path='GameTypes.cs';Text='class SpeculativeRigidbody {} struct Rect {} struct Vector2 {} struct IntVector2 {}
        class MoveErraticallyBehavior {} class AIActor {} class PlayerController {} enum CustomSynergyType {}'}
)
$methods = foreach ($name in 'TryRemoteViewport','ErraticMovementViewportPostfix','MinorBlankSynergy','ExecuteMinorBlank') {
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind Method -Name $name).Source
}
$view = (Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind NestedType -Name PlayerViewport).Source
Add-Type -CompilerOptions '/langversion:5','/warn:0' -TypeDefinition @"
using System;
using System.Collections.Generic;
public sealed class EtgMultiplayerPlugin {
    public struct IntVector2 {
        public int left, bottom;
        public IntVector2(int horizontal, int vertical) { left = horizontal; bottom = vertical; }
        public static IntVector2 One = new IntVector2(1, 1);
        public static IntVector2 operator -(IntVector2 point, IntVector2 delta) {
            return new IntVector2(point.left - delta.left, point.bottom - delta.bottom);
        }
    }
    public enum VectorConversions { Ceil, Floor }
    public struct Vector2 {
        public float horizontal, vertical;
        public Vector2(float width, float height) { horizontal = width; vertical = height; }
        public IntVector2 ToIntVector2(VectorConversions mode) {
            return mode == VectorConversions.Ceil ? new IntVector2((int)Math.Ceiling(horizontal), (int)Math.Ceiling(vertical))
                : new IntVector2((int)Math.Floor(horizontal), (int)Math.Floor(vertical));
        }
    }
    public struct Rect {
        public float xMin, yMin, xMax, yMax;
        public Vector2 min { get { return new Vector2(xMin, yMin); } }
        public Vector2 max { get { return new Vector2(xMax, yMax); } }
        public bool Contains(Vector2 point) { return point.horizontal >= xMin && point.horizontal < xMax
            && point.vertical >= yMin && point.vertical < yMax; }
    }
    public class MoveErraticallyBehavior { public bool StayOnScreen = true; }
    public class AIActor { public SpeculativeRigidbody TargetRigidbody; }
    public class SpeculativeRigidbody { public Vector2 UnitCenter; }
    static class Time { public static float unscaledTime = 5; }
    const float PeerTimeout = 10;
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    bool hosting = true, sessionStarted = true, IsClient;
    uint sessionEpoch = 2;
    int hostFloorCounter = 1;
    $view
    class Peer {
        public int assignedSlot = 1;
        public Guid processIdentity = Guid.NewGuid();
        public bool recoveryRequired, hostResumeRequired, transportRecoveryPending;
        public float lastRx;
        public PlayerViewport viewport;
    }
    Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
    Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
    class PlayerVitals { public int minorBlankCount; public float lastPacket = 5; }
    Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
    bool[] down = new bool[4];
    bool IsCoopDown(int slot) { return down[slot]; }
    enum CustomSynergyType { MINOR_BLANKABLES, Other }
    class PlayerController {
        public static int local = 1, native;
        public static bool AnyoneHasActiveBonusSynergy(CustomSynergyType type, out int count) { count = local; return count > 0; }
        public void ForceBlank(float radius, float duration, bool silent, bool walls, Vector2? point, bool props, float force) { native++; }
    }
    enum BlankEffectOutcome { Failed, Executed }
    static BlankEffectOutcome outcome;
    static int attempts, relays;
    static BlankEffectOutcome ExecuteBlankEffect(Vector2 point, float radius, float duration, bool silent, bool walls, bool props, bool authority) {
        Require(authority && point.horizontal == 7 && walls && !props, "host effect"); attempts++; return outcome;
    }
    void BroadcastBlankRelay(Vector2 point, float radius, float duration, bool silent, bool walls, bool props, byte slot) {
        Require(slot == 0 && point.horizontal == 7 && radius == 25 && duration == .5f && !silent && walls && !props, "relay"); relays++;
    }
    $($methods -join [Environment]::NewLine)
    static void Require(bool valid, string why) { if (!valid) throw new Exception(why); }
    static void CheckView(AIActor actor, MoveErraticallyBehavior movement, bool remote, bool ran = true) {
        var low = new IntVector2(91, 100); var high = new IntVector2(106, 109);
        ErraticMovementViewportPostfix(movement, ran, actor, ref low, ref high);
        Require(remote ? low.left == -4 && low.bottom == 1 && high.left == 9 && high.bottom == 6
            : low.left == 91 && low.bottom == 100 && high.left == 106 && high.bottom == 109, "movement cache");
    }
    static void Count(int expected, CustomSynergyType kind = CustomSynergyType.MINOR_BLANKABLES) {
        int count; bool active = MinorBlankSynergy(kind, out count);
        Require(active == (expected > 0) && count == expected, "team count");
    }
    public static void Run() {
        var host = Instance;
        var peer = host.peers[1] = new Peer();
        var vitals = host.playerVitals[1] = new PlayerVitals { minorBlankCount = 1 };
        var body = host.remoteTargetBodies[1] = new SpeculativeRigidbody { UnitCenter = new Vector2(0, 3) };
        var actor = new AIActor { TargetRigidbody = body };
        var movement = new MoveErraticallyBehavior();
        peer.viewport = new PlayerViewport { process = peer.processIdentity, epoch = 2, floor = 1, receivedAt = 3.5f,
            bounds = new Rect { xMin = -4.75f, yMin = .1f, xMax = 10.8f, yMax = 7 } };
        CheckView(actor, movement, true); Count(2); Count(1, CustomSynergyType.Other);
        host.sessionStarted = false; CheckView(actor, movement, false); Count(1); host.sessionStarted = true;
        host.IsClient = true; host.hosting = false; CheckView(actor, movement, false); Count(0);
        host.IsClient = false; host.hosting = true;
        movement.StayOnScreen = false; CheckView(actor, movement, false); movement.StayOnScreen = true;
        CheckView(actor, movement, false, false); CheckView(null, movement, false);
        actor.TargetRigidbody = null; CheckView(actor, movement, false);
        actor.TargetRigidbody = new SpeculativeRigidbody(); CheckView(actor, movement, false);
        actor.TargetRigidbody = body; CheckView(actor, movement, true);
        peer.viewport.receivedAt = 3.49f; CheckView(actor, movement, false); peer.viewport.receivedAt = 5;
        peer.viewport.epoch++; CheckView(actor, movement, false); peer.viewport.epoch--;
        peer.viewport.floor++; CheckView(actor, movement, false); peer.viewport.floor--;
        peer.viewport.process = Guid.NewGuid(); CheckView(actor, movement, false); peer.viewport.process = peer.processIdentity;
        body.UnitCenter = new Vector2(15, 3); CheckView(actor, movement, false); body.UnitCenter = new Vector2(0, 3);
        peer.lastRx = PeerTimeout; CheckView(actor, movement, false); Count(1); peer.lastRx = 0;
        peer.recoveryRequired = true; CheckView(actor, movement, false); Count(1); peer.recoveryRequired = false;
        peer.hostResumeRequired = true; CheckView(actor, movement, false); Count(1); peer.hostResumeRequired = false;
        peer.transportRecoveryPending = true; Count(1); peer.transportRecoveryPending = false;
        vitals.lastPacket = 1; Count(1); vitals.lastPacket = 5;
        host.down[1] = true; Count(1); PlayerController.local = 0; Count(0); host.down[1] = false; Count(1);
        host.peers[2] = new Peer { assignedSlot = 2 }; host.playerVitals[2] = new PlayerVitals { minorBlankCount = 1 }; Count(2);
        host.peers.Remove(2); Count(1); PlayerController.local = 1;
        var player = new PlayerController(); var center = new Vector2(7, 3);
        ExecuteMinorBlank(player, 25, .5f, false, true, center, false, -1);
        Require(PlayerController.native == 1 && attempts == 0 && relays == 0, "native blank");
        host.down[0] = true; Count(1);
        ExecuteMinorBlank(player, 25, .5f, false, true, center, false, -1);
        Require(attempts == 1 && relays == 0, "no relay on failed execution");
        outcome = BlankEffectOutcome.Executed;
        ExecuteMinorBlank(player, 25, .5f, false, true, center, false, -1);
        Require(PlayerController.native == 1 && attempts == 2 && relays == 1, "no ghost blank");
        for (int step = 0; step < 10000; step++) CheckView(actor, movement, true);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 50000; step++) CheckView(actor, movement, true);
        Require(GC.GetAllocatedBytesForCurrentThread() == start, "viewport allocations");
    }
}
"@
[EtgMultiplayerPlugin]::Run()
'PASS remote room: movement cache, target transitions, 50000 warmed lookups 0 B, synergy count and relay ownership'
