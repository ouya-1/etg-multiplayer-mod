#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_v8_c1_environment_attribution.ps1')
$src = Join-Path $PSScriptRoot '../../../src'
$actions = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerEnvActionSendSynergies.cs'))
$life = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerLifecycle.cs'))
$rules = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerMasteryHiddenFloorRules.cs'))
$methods = @(
    Get-C1Members $actions @('PassiveGooperTrapAction', 'PassiveGooperSynergyTrapAction', 'SpongePickupId', 'SpongeInterval',
        'SynergySendCadence', 'synergySendCadence', 'IsContinuousSponge', 'TickHostSponges', 'TryClearRemoteSponge',
        'ClientPassiveGooperDoGoopPrefix', 'ClientPassiveGooperDoGoopPostfix', 'ApplyPassiveGooperTrapPrefix', 'EnvironmentPickupPrefab')
    Get-C1Members $life @('CoopSlotConnected', 'TryCoopPosition')
)
$decisions = Get-C1Members ($rules.Replace('class MasteryHiddenFloorRules', 'class EtgMultiplayerPlugin')) @(
    'EquipTextContainsPickupId', 'ShouldSendClientPassiveGooperRequest', 'IsPassiveGooperTrapRequest')
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
namespace EtgMultiplayer
{
    static class MasteryHiddenFloorRules { $($decisions -join [Environment]::NewLine) }
    public class EtgMultiplayerPlugin
    {
        $($methods -join [Environment]::NewLine)
        struct Vector2
        {
            public float x;
            public Vector2(float value) { x = value; }
            public static Vector2 zero { get { return new Vector2(0); } }
            public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x); }
            public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x); }
            public float sqrMagnitude { get { return x * x; } }
        }
        static class Time { public static float unscaledTime; }
        class PlayerController { public Body specRigidbody = new Body(); }
        enum ColliderType { HitBox }
        class Body
        {
            public Vector2 UnitCenter;
            public Vector2 GetUnitCenter(ColliderType type) { return UnitCenter; }
        }
        class GameManager
        {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public PlayerController PrimaryPlayer = new PlayerController();
        }
        class GoopDefinition { }
        class Synergy { public GoopDefinition overrideGoopType; }
        class PickupObject { public int PickupObjectId; }
        class PassiveGooperItem : PickupObject
        {
            public enum Condition { WhileDodgeRolling, Always, OnDamaged }
            public PlayerController Owner;
            public bool IsDegooperator;
            public float goopRadius;
            public Condition condition;
            public GoopDefinition goopType, cached;
            public Synergy[] Synergies;
        }
        static readonly FieldInfo PassiveGooperCachedGoopField = typeof(PassiveGooperItem).GetField("cached");
        static class PickupObjectDatabase
        {
            public static bool HasInstance = true;
            public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
            public static PickupObject GetById(int id) { PickupObject item; Items.TryGetValue(id, out item); return item; }
        }
        class PickupMap { public int FromWirePickupId(int wire) { return wire - 1000; } }
        readonly PickupMap pickupWireMap = new PickupMap();
        class DeadlyDeadlyGoopManager
        {
            public static int clears, additions, timed;
            public static float lastX, lastRadius;
            public static GoopDefinition lastGoop;
            public static void DelayedClearGoopsInRadius(Vector2 pos, float radius)
            {
                clears++;
                lastX = pos.x;
                lastRadius = radius;
            }
            public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition goop)
            {
                lastGoop = goop;
                return new DeadlyDeadlyGoopManager();
            }
            public void AddGoopCircle(Vector2 pos, float radius) { additions++; }
            public void TimedAddGoopCircle(Vector2 pos, float radius) { timed++; }
        }
        static EtgMultiplayerPlugin Instance;
        bool IsClient, hosting, sessionStarted = true;
        int hostFloorCounter = 4, mySlot = 1, myFloor = 4;
        class Peer
        {
            public bool hasPos = true, recoveryRequired;
            public float lastPacketTime, lastRx;
            public int floor = 4, assignedSlot;
            public Vector2 netPos;
        }
        class PlayerVitals { public string equipText; public float lastPacket; public Vector2 hitboxOffset; public bool down; }
        const float PeerTimeout = 10f;
        readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        bool IsCoopDown(int slot) { return playerVitals.ContainsKey(slot) && playerVitals[slot].down; }
        int sends, authored;
        byte lastAction, ack;
        struct PeerHandle { }
        const byte EnvironmentAckUnknown = 3, EnvironmentAckApplied = 1;
        void SendEnvironmentAck(PeerHandle handle, byte status, uint txn, int id, float amount) { ack = status; }
        void SendCustomEnvironmentTrapRequest(int id, Vector2 pos, byte action) { sends++; lastAction = action; }
        void RunWithFriendlyGoopAuthor(Action act) { authored++; act(); }
        static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        static bool DoGoop(PassiveGooperItem item)
        {
            bool native = ClientPassiveGooperDoGoopPrefix(item);
            ClientPassiveGooperDoGoopPostfix(item);
            return native;
        }
        void Apply(int wire, byte action, float x, byte expected)
        {
            ack = 0;
            bool original = ApplyPassiveGooperTrapPrefix(this, wire, 1, 5, new PeerHandle(), new Vector2(x), action);
            Check(!original && ack == expected, "unexpected ACK on pickup " + wire);
        }
        public static void Run()
        {
            var client = Instance = new EtgMultiplayerPlugin { IsClient = true };
            var sponge = new PassiveGooperItem { PickupObjectId = 452, condition = PassiveGooperItem.Condition.Always,
                IsDegooperator = true, Owner = GameManager.Instance.PrimaryPlayer, goopRadius = 2.5f };
            var other = new PassiveGooperItem { PickupObjectId = 313, condition = PassiveGooperItem.Condition.OnDamaged,
                Owner = sponge.Owner, cached = new GoopDefinition(), goopType = new GoopDefinition() };
            PickupObjectDatabase.Items.Add(452, sponge);
            PickupObjectDatabase.Items.Add(313, other);
            Check(DoGoop(sponge) && !DoGoop(sponge), "local native ammo synergy remains paced");
            for (int i = 1; i <= 1200; i++)
            {
                Time.unscaledTime = i / 60f;
                DoGoop(sponge);
            }
            Check(client.sends == 0, "continuous Sponge creates no retryable transactions");
            Time.unscaledTime += 0.2f;
            client.playerVitals.Add(1, new PlayerVitals { down = true });
            Check(!DoGoop(sponge), "downed holder cannot keep gaining native ammo");
            client.playerVitals[1].down = false;
            Check(DoGoop(other) && DoGoop(other) && client.sends == 2 && client.lastAction == PassiveGooperSynergyTrapAction,
                "two damage-triggered synergy actions survive");
            Check(DoGoop(sponge), "another passive does not starve Sponge");
            other.cached = other.goopType;
            other.condition = PassiveGooperItem.Condition.WhileDodgeRolling;
            Time.unscaledTime += 0.2f;
            Check(DoGoop(sponge) && DoGoop(other) && client.sends == 3 && client.lastAction == PassiveGooperTrapAction,
                "Sponge does not starve another rolling passive");
            var host = Instance = new EtgMultiplayerPlugin { hosting = true };
            var remote = new Peer { assignedSlot = 1, netPos = new Vector2(12), lastPacketTime = Time.unscaledTime };
            host.remotePlayers.Add(1, remote);
            host.peers.Add(1, remote);
            var vitals = new PlayerVitals { equipText = "1452,4520", hitboxOffset = new Vector2(0.5f), lastPacket = Time.unscaledTime };
            host.playerVitals.Add(1, vitals);
            Check(DoGoop(sponge) && DoGoop(sponge), "native host stays unrestricted");
            host.TickHostSponges();
            Check(DeadlyDeadlyGoopManager.clears == 0, "equipment must contain the exact local ID");
            vitals.equipText = "193,452,313";
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            host.TickHostSponges();
            Check(DeadlyDeadlyGoopManager.clears == 1 && DeadlyDeadlyGoopManager.lastX == 12.5f
                && DeadlyDeadlyGoopManager.lastRadius == 2.5f, "current holder, native radius and paced host effect");
            remote.netPos = new Vector2(58);
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            Check(DeadlyDeadlyGoopManager.clears == 2 && DeadlyDeadlyGoopManager.lastX == 58.5f, "next sample follows movement");
            host.Apply(1452, PassiveGooperSynergyTrapAction, 12, EnvironmentAckApplied);
            Check(DeadlyDeadlyGoopManager.lastX == 58.5f, "old client position cannot clear another room");
            int before = DeadlyDeadlyGoopManager.clears;
            vitals.equipText = "313";
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            host.Apply(1452, PassiveGooperTrapAction, 58, EnvironmentAckUnknown);
            vitals.equipText = "452";
            vitals.down = true;
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            vitals.down = false;
            remote.floor++;
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            remote.floor--;
            remote.recoveryRequired = true;
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            remote.recoveryRequired = false;
            Time.unscaledTime += 2f;
            remote.lastPacketTime = Time.unscaledTime;
            host.TickHostSponges();
            remote.lastPacketTime -= 2f;
            vitals.lastPacket = Time.unscaledTime;
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            Check(DeadlyDeadlyGoopManager.clears == before, "drop, down, other floor, recovery, stale gear and stale pose stop clears");
            remote.lastPacketTime = Time.unscaledTime;
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            Check(DeadlyDeadlyGoopManager.clears == before + 1, "fresh data resumes clearing");
            var second = new Peer { assignedSlot = 2, netPos = new Vector2(40), lastPacketTime = Time.unscaledTime };
            host.remotePlayers.Add(2, second);
            host.peers.Add(2, second);
            host.playerVitals.Add(2, new PlayerVitals { equipText = "452", lastPacket = Time.unscaledTime });
            Time.unscaledTime += 0.2f;
            host.TickHostSponges();
            Check(DeadlyDeadlyGoopManager.clears == before + 3, "two current owners each clear at one host tick");
            host.Apply(1999, PassiveGooperTrapAction, 58, EnvironmentAckUnknown);
            host.Apply(1313, PassiveGooperTrapAction, 12, EnvironmentAckUnknown);
            host.Apply(1313, PassiveGooperTrapAction, 58, EnvironmentAckApplied);
            var synergy = new GoopDefinition();
            other.Synergies = new [] { new Synergy { overrideGoopType = synergy } };
            other.condition = PassiveGooperItem.Condition.OnDamaged;
            host.Apply(1313, PassiveGooperSynergyTrapAction, 58, EnvironmentAckApplied);
            Check(DeadlyDeadlyGoopManager.additions == 1 && DeadlyDeadlyGoopManager.timed == 1 && host.authored == 2
                && DeadlyDeadlyGoopManager.lastGoop == synergy, "other passive actions retain distance, synergy and author");
            Check(ApplyPassiveGooperTrapPrefix(host, 1452, 1, 5, new PeerHandle(), Vector2.zero, 1),
                "another action with the same ID follows its own handler");
        }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+','/nowarn:0414,0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output 'PASS passive gooper client cadence and host authority'
