using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Dungeonator
{
    public class RoomHandler
    {
        public string name = "knife-room";
        public string GetRoomName() { return name; }
    }
}

public class AIActor : GameActor
{
    public Dungeonator.RoomHandler ParentRoom = new Dungeonator.RoomHandler();
}

public class PlayerController : GameActor
{
    public PlayerStats stats = new PlayerStats();
    public Gun CurrentGun = new Gun();
    public byte characterIdentity;
    public Vector2 CenterPosition;
}

public class HealthHaver : BraveBehaviour
{
    private static int nextId;
    private readonly int instanceId = ++nextId;
    public GameActor gameActor;
    public AIActor aiActor { get { return gameActor as AIActor; } }
    public bool IsBoss, vulnerable = true;
    public bool IsDead { get { return currentHealth <= 0; } }
    public float currentHealth = 100, lastDamage;
    public int calls, attributionSeen;
    public string lastSource;
    public Vector2 lastDirection;
    public CoreDamageTypes lastTypes;
    public DamageCategory lastCategory;
    public bool lastFrames, lastCaps;
    public PixelCollider lastCollider;
    public Action duringApply;
    public int GetInstanceID() { return instanceId; }
    public float GetCurrentHealth() { return currentHealth; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, string sourceName, CoreDamageTypes damageTypes = CoreDamageTypes.None,
        DamageCategory damageCategory = DamageCategory.Normal, bool ignoreInvulnerabilityFrames = false,
        PixelCollider hitPixelCollider = null, bool ignoreDamageCaps = false)
    {
        calls++;
        lastDamage = damage; lastDirection = direction; lastSource = sourceName; lastTypes = damageTypes;
        lastCategory = damageCategory; lastFrames = ignoreInvulnerabilityFrames; lastCollider = hitPixelCollider; lastCaps = ignoreDamageCaps;
        attributionSeen = EtgMultiplayer.EtgMultiplayerPlugin.AttributionAtSink();
        if (IsBoss && sourceName == "primaryplayer") damage *= GameManager.Instance.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.DamageToBosses);
        if (vulnerable) currentHealth = Math.Max(0, currentHealth - damage);
        if (duringApply != null) duringApply();
    }
}

public partial class KnifeShieldEffect
{
    public void FixtureCollision(PlayerController owner, AIActor target, float damage)
    {
        m_player = owner; knifeDamage = damage; deathVFX = new GameObject();
        GameObject blade = new GameObject(); blade.AddComponent<tk2dSprite>();
        SpeculativeRigidbody body = blade.AddComponent<SpeculativeRigidbody>();
        m_knives = new[] { body };
        HandleCollision(target.specRigidbody, body, new CollisionData());
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, sessionStarted = true, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private const int MaxPeers = 3;
        private const string MineCartCrushSource = "Minecart Damage";
        private byte mySlot;
        private int myFloor = 2, hostFloorCounter = 2;
        private uint sessionEpoch = 1;
        private PeerHandle manualPeer;
        private PunchoutGunController punchoutDamageController;
        private Guid participantId;
        private sealed class Peer { public int assignedSlot; public Guid participantId; public bool hasIdentity; public byte charIdentity; }
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor = 2;
            public bool deathObserved, roomDeathRecorded;
            public Guid deathParticipant;
        }
        private sealed class PlayerDamageObservation { }
        private readonly Dictionary<int, Peer> participants = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> sent = new List<byte[]>();
        public static int AttributionAtSink() { return Instance == null ? -1 : Instance.applyingEffectAttributionSlot; }
        private bool IsPointNearDownedTeammate(Vector2 position) { throw new NotSupportedException("Player trap rescue is outside knife attribution coverage."); }
        private bool BeforePlayerDamage(HealthHaver health, ref object observation) { return health.gameActor is PlayerController; }
        private void AfterPlayerDamage(HealthHaver health, PlayerDamageObservation observation) { throw new InvalidOperationException("Player damage is outside fixture scope"); }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int SessionPlayerCount() { return 4; }
        private bool CoopSlotConnected(int slot) { return slot == mySlot || participants.ContainsKey(slot); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void LogBoth(string text) { }
        private bool verboseLogs = false;
    }
}
