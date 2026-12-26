using System;
using System.Collections.Generic;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector2
    {
        public float x, y;
        public Vector2(float left, float bottom) { x = left; y = bottom; }
        public static Vector2 zero;
        public static Vector2 operator +(Vector2 first, Vector2 second) => new Vector2(first.x + second.x, first.y + second.y);
        public static Vector2 operator -(Vector2 first, Vector2 second) => new Vector2(first.x - second.x, first.y - second.y);
        public static Vector2 operator *(Vector2 value, float factor) => new Vector2(value.x * factor, value.y * factor);
        public static Vector2 operator /(Vector2 value, float divisor) => value * (1 / divisor);
        public static bool operator ==(Vector2 first, Vector2 second) => first.x == second.x && first.y == second.y;
        public static bool operator !=(Vector2 first, Vector2 second) => !(first == second);
        public static float Dot(Vector2 first, Vector2 second) => first.x * second.x + first.y * second.y;
        public float sqrMagnitude => Dot(this, this);
        public IntVector2 ToIntVector2(VectorConversions mode) => new IntVector2((int)Math.Floor(x), (int)Math.Floor(y));
        public IntVector2 IntXY(VectorConversions mode = VectorConversions.Floor) => ToIntVector2(mode);
        public float ToAngle() => (float)(Math.Atan2(y, x) * 180 / Math.PI);
        public RoomHandler GetAbsoluteRoom() => y < 14 ? RoomHandler.first : RoomHandler.second;
    }
    public static class Time { public static int frameCount; public static float unscaledTime, timeScale = 1; }
    public static partial class Mathf
    {
        public static float Max(float first, float second) => Math.Max(first, second);
        public static int Abs(int value) => Math.Abs(value);
        public static float Clamp01(float value) => Math.Clamp(value, 0, 1);
        public static float Atan2(float vertical, float horizontal) => (float)Math.Atan2(vertical, horizontal);
        public static float Repeat(float value, float period) => value - (float)Math.Floor(value / period) * period;
        public static int FloorToInt(float value) => (int)Math.Floor(value);
    }
    public class Transform { public Vector2 position; }
}
public enum VectorConversions { Floor }
public partial struct IntVector2
{
    public int x, y;
    public IntVector2(int left, int bottom) { x = left; y = bottom; }
    public static IntVector2 One => new IntVector2(1, 1);
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) => new IntVector2(first.x + second.x, first.y + second.y);
    public static IntVector2 operator -(IntVector2 first, IntVector2 second) => new IntVector2(first.x - second.x, first.y - second.y);
    public static IntVector2 operator *(IntVector2 value, int scale) => new IntVector2(value.x * scale, value.y * scale);
    public Vector2 ToVector2() => new Vector2(x, y);
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public static readonly RoomHandler first = new RoomHandler(), second = new RoomHandler();
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
    }
}
public static class DungeonData
{
    public enum Direction { East, North }
    public static IntVector2 GetIntVector2FromDirection(Direction direction) => direction == Direction.East ? new IntVector2(1, 0) : new IntVector2(0, 1);
}
public partial class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance => Instance != null;
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers => new[] { PrimaryPlayer };
    public GameManager Dungeon => this;
    public GameManager data => this;
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 point) => point.ToVector2().GetAbsoluteRoom();
    public bool IsPaused, IsFoyer, IsLoadingLevel;
}
public static class BraveTime { public static float DeltaTime = 0.1f; }
public enum CoreDamageTypes { None, Electric, Poison, Fire }
public enum DamageCategory { Environment, Normal }
public enum EffectResistanceType { Fire }
public enum ColliderType { HitBox }
public enum PlayerInputState { AllInput, NoInput }
public class PixelCollider { public int ManualOffsetX; }
public class CollisionData { }
public static class StringTableManager { public static string GetEnemiesString(string key, int index = -1) => "localized:" + key; }
public class Component { public static implicit operator bool(Component value) => value != null; }
public class HealthHaver : Component
{
    public bool IsVulnerable = true;
    public bool IsDead => health <= 0;
    public bool IsAlive => !IsDead;
    public float health = 10, Armor;
    public GameActor gameActor;
    public float GetCurrentHealth() => health;
    public T GetComponent<T>() where T : class => gameActor as T;
    public List<CoreDamageTypes> attempted = new List<CoreDamageTypes>(), applied = new List<CoreDamageTypes>();
    public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types = CoreDamageTypes.None, DamageCategory category = DamageCategory.Normal, bool ignoreInvulnerabilityFrames = false)
    {
        attempted.Add(types);
        object observation = null;
        if (!EtgMultiplayerPlugin.NetworkDamagePrefix(this, damage, direction, source, types, category, ignoreInvulnerabilityFrames, null, false, ref observation)) return;
        if (observation == null) throw new Exception("no local player damage observation");
        if (!ignoreInvulnerabilityFrames && !IsVulnerable) return;
        applied.Add(types);
        health -= damage;
    }
}
public partial class KnockbackDoer : KnockbackOwner
{
    public List<Vector2> pending = new List<Vector2>();
    public void ApplySourcedKnockback(Vector2 direction, float strength, object source)
    {
        if (direction.sqrMagnitude > 0) pending.Add(direction * (strength / (float)Math.Sqrt(direction.sqrMagnitude)));
    }
}
public partial class SpeculativeRigidbody : Component
{
    public bool enabled = true;
    public SpriteAnimator spriteAnimator => gameActor.spriteAnimator;
    public GameActor gameActor;
    public AIActor aiActor => gameActor as AIActor;
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public HealthHaver healthHaver => gameActor.healthHaver;
    public Vector2 UnitCenter, Velocity;
    public Vector2 GetUnitCenter(ColliderType type) => UnitCenter;
    public T GetComponent<T>() where T : class => gameActor as T;
}
public class SpriteAnimator
{
    public bool grounded = true;
    public bool QueryGroundedFrame() => grounded;
    public string playing;
    public void Play(string clip) { playing = clip; }
}
public partial class GameActor : Component
{
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver;
    public SpriteAnimator spriteAnimator = new SpriteAnimator();
    public bool IsFlying, shadow;
    public Vector2 CenterPosition => specRigidbody.UnitCenter;
    public GameActor() { specRigidbody = new SpeculativeRigidbody { gameActor = this }; healthHaver = new HealthHaver { gameActor = this }; }
    public void ApplyEffect(object effect, float duration = 0) => throw new NotSupportedException();
    public float GetResistanceForEffectType(EffectResistanceType type) => throw new NotSupportedException();
}
public class AIActor : GameActor { public bool IsNormalEnemy, IsGone, HasBeenEngaged, IsMimicEnemy; public Vector2 KnockbackVelocity; }
public class Gun : Component { public string gunName; }
public partial class PlayerController : GameActor
{
    public RoomHandler CurrentRoom => CenterPosition.GetAbsoluteRoom();
    public bool IsGhost, IsEthereal, IsInputOverridden, IsDodgeRolling, IsOnFire, IsSlidingOverSurface;
    public bool IsGrounded = true;
    public PlayerInputState CurrentInputState;
    public Gun CurrentGun;
    public float CurrentPoisonMeterValue, CurrentDrainMeterValue, CurrentFireMeterValue;
    public PlayerController inventory => this;
    public void HandleAmmoDrain(float amount) => throw new NotSupportedException();
    public void IncreasePoison(float amount) { CurrentPoisonMeterValue += amount; }
}
public class TrapController
{
    public Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public SpriteAnimator spriteAnimator = new SpriteAnimator();
    public object gameObject => this;
    public TrapController sprite => this;
    public Vector2 WorldCenter => transform.position;
    public int starts;
    public virtual void Start() { starts++; }
}
public partial class BasicTrapController : TrapController
{
    public enum TriggerMethod { SpecRigidbody, PlaceableFootprint, Timer, Script }
    public enum State { Ready, Triggered, Active, Resetting }
    public TriggerMethod triggerMethod;
    public State m_state;
    public float m_disabledTimer;
}
public partial class ProjectileTrapController : BasicTrapController
{
    public Transform shootPoint = new Transform();
    public DungeonData.Direction shootDirection;
}
public class Chest
{
    public bool IsBroken, TemporarilyUnopenable;
    public Chest majorBreakable => this;
    public void Break(Vector2 velocity) => throw new NotSupportedException();
}
public partial class PathingTrapController : TrapController
{
    public bool hitsEnemies, ignoreInvulnerabilityFrames, usesBloodyAnimation, m_isBloodied;
    public string bloodyAnimation;
    public float damage = 0.5f, knockbackStrength = 3, enemyDamage, enemyKnockbackStrength;
    public void Collide(SpeculativeRigidbody target) => OnTriggerCollision(target, specRigidbody, new CollisionData());
    private void Damage(SpeculativeRigidbody target, float amount, float strength)
    {
        if (EtgMultiplayerPlugin.PathingTrapDamageRescueGuardPrefix(this, target)) NativeDamage(target, amount, strength);
    }
}
public class GoopDefinition
{
    public bool damagesPlayers = true, damagesEnemies, DrainsAmmo, playerStepsChangeLifetime, AppliesSpeedModifier, AppliesSpeedModifierContinuously;
    public bool UsesGreenFire, fireBurnsEnemies, AppliesDamageOverTime, AppliesCharm, AppliesCheese;
    public float playerStepsLifetime, PercentAmmoDrainPerSecond, fireDamagePerSecondToEnemies, electrifiedDamagePerSecondToEnemies, damagePerSecondtoEnemies;
    public float damageToPlayers = 1, electrifiedDamageToPlayer = 2, fadePeriod = 0.25f, delayBeforeDamageToPlayers = 1;
    public object SpeedModifierEffect, fireEffect, HealthModifierEffect, CharmModifierEffect;
    public GoopDefinition CheeseModifierEffect => this;
    public float CheeseAmount;
    public CoreDamageTypes damageTypes = CoreDamageTypes.Poison;
}
public partial class DeadlyDeadlyGoopManager
{
    public static void IgniteGoopsCircle(Vector2 center, float radius) => throw new NotSupportedException();
    public static float GOOP_GRID_SIZE = 0.25f;
    public class GoopPositionData
    {
        public bool eternal, lifespanOverridden, IsOnFire, IsElectrified = true;
        public float remainingLifespan = 3, remainingFireTimer;
    }
    public Dictionary<IntVector2, GoopPositionData> m_goopedCells = new Dictionary<IntVector2, GoopPositionData>();
    public Dictionary<GameActor, float> m_containedActors = new Dictionary<GameActor, float>();
    public GoopDefinition goopDefinition = new GoopDefinition();
    public bool ProcessGameActor(GameActor actor)
    {
        bool result = false;
        return EtgMultiplayerPlugin.GoopProcessActorPrefix(this, actor, ref result) ? NativeProcessGameActor(actor) : result;
    }
    void DoGoopEffect(GameActor actor, IntVector2 cell)
    {
        if (EtgMultiplayerPlugin.GoopEffectPrefix(this, actor)) NativeDoGoopEffect(actor, cell);
    }
    void DoTimelessGoopEffect(GameActor actor, IntVector2 cell)
    {
        if (EtgMultiplayerPlugin.GoopTimelessEffectPrefix(this, actor, cell)) NativeDoTimelessGoopEffect(actor, cell);
    }
    void EndGoopEffect(GameActor actor) { m_containedActors.Remove(actor); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        enum CoopRevivalKind { Ordinary }
        internal class Peer
        {
            public int remoteOccupiedFloor;
            public RoomHandler remoteOccupiedRoom;
            public Vector2 roomFootprint => netPos;
            public int assignedSlot, floor = 3;
            public bool hasPos = true, recoveryRequired;
            public float lastRx, lastPacketTime;
            public Vector2 netPos;
            public Guid participantId = Guid.NewGuid();
        }
        class PlayerVitals { public int flags; public Vector2 hitboxOffset; public float health = 5, armor; }
        class EnvironmentState { public int moduleTriggerFrame; }
        const int MaxPeers = 3, EnvironmentTrap = 6;
        const float PeerTimeout = 6;
        const string ShadowPlayerActorName = "shadow";
        static EtgMultiplayerPlugin Instance;
        static int shadowActionDepth, shadowEffectDepth;
        static bool IsShadowPlayer(GameActor actor) => actor != null && actor.shadow;
        static bool IsFinite(float value) => float.IsFinite(value);
        bool hosting = true, IsClient, sessionStarted = true, settlementFinalized, localDowned, settlementPending, panelOpen, settlementVisible;
        byte mySlot;
        int myFloor = 3, hostFloorCounter = 3;
        Guid participantId = Guid.NewGuid();
        PlayerController cookieRevivingPlayer, heroSacrificePlayer, bossRevivingPlayer;
        readonly CoopLifeReplicationCore coopLifeReplication = new CoopLifeReplicationCore();
        readonly WaitState reconnectWait = new WaitState();
        sealed class WaitState { public byte Slot; }
        readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>(), remotePlayers = new Dictionary<int, Peer>();
        readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        readonly Dictionary<BasicTrapController, ChallengePlaceable> challengeFlameTraps = new Dictionary<BasicTrapController, ChallengePlaceable>();
        readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        ProjectileTrapController replayingModuleTrap;
        EtgMultiplayerPlugin environmentState => this;
        static int EnvironmentId(int kind, BasicTrapController trap) => trap.GetHashCode();
        bool RequestModuleTrap(ProjectileTrapController trap, SpeculativeRigidbody body) => throw new NotSupportedException();
        internal readonly struct ParticipantIdentityPort
        {
            readonly EtgMultiplayerPlugin owner;
            internal ParticipantIdentityPort(EtgMultiplayerPlugin world) { owner = world; }
            internal bool IsClient => owner.IsClient;
            internal byte mySlot => owner.mySlot;
            internal Guid participantId => owner.participantId;
            internal Dictionary<int, Peer> remotePlayers => owner.remotePlayers;
            internal Dictionary<int, Peer> participants => owner.peers;
        }
        const uint Magic = WireProtocol.Magic;
        const float RescueDuration = 5;
        bool coopChestMode, personalPauseActive, HasPacket, ClientEndingReplayRequired, victorySettlementRequested;
        byte terminalSettlementPhase;
        int lifeEffects;
        EtgMultiplayerPlugin terminalReplaySettlement => this;
        EtgMultiplayerPlugin settlementDisplay => this;
        EtgMultiplayerPlugin coopRecoveryInteraction => this;
        void UpdateCoopChestMode() { coopChestMode = coopLives.Count > 1; }
        void SetCoopChestMode(bool active) { coopChestMode = active; }
        void AcceptLifecyclePhase(byte phase) { terminalSettlementPhase = phase; }
        bool RosterAllDead() => throw new NotSupportedException();
        void EndPersonalBook() => throw new NotSupportedException();
        void HandoffPersonalPause() => throw new NotSupportedException();
        void BeginDisplay() => throw new NotSupportedException();
        void CloseNetworkPanel() => throw new NotSupportedException();
        void ApplyHeroSacrificePause() { lifeEffects++; }
        void ApplyHostDirectedGhostWait() { lifeEffects++; }
        void ApplyLocalCoopRevival() { lifeEffects++; }
        bool LocalVitalsReady() => GameManager.Instance.PrimaryPlayer.healthHaver.health > 0;
        bool interact = true;
        bool RescueActionHeld(PlayerController player) => interact;
        void CancelRescueChannel(int slot, byte reason) { rescueChannels.Remove(slot); }
        bool goopNativeInstalling, applyingNetworkGoop, relayOnClient;
        uint contactProjectileId;
        byte lobbyRules;
        EtgMultiplayerPlugin vitalsLocalState => this;
        static EtgMultiplayerPlugin nativeCombatOwner => Instance;
        EtgMultiplayerPlugin goopState => this;
        readonly Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>> friendlyGoopCells = new Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>>();
        static void GoopApplyPlayerStep(DeadlyDeadlyGoopManager.GoopPositionData data, float lifetime, DeadlyDeadlyGoopManager manager) => throw new NotSupportedException();
        int? NativeCombatOwnerSlot() => throw new Exception("unexpected enemy damage");
        bool BeforeEnemyDamage(HealthHaver health, float amount, Vector2 direction, string source, CoreDamageTypes types, DamageCategory category,
            bool ignoreFrames, PixelCollider collider, bool ignoreCaps, int owner, ref object observation, int? nativeOwner, bool relayNativeOwner) => throw new NotSupportedException();

        static int failures;
        static void Check(bool ok, string name)
        {
            if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        static readonly Vector2 corpse = new Vector2(10, 10), ghost = new Vector2(10, 17);
        Peer AddPeer(int slot, Vector2 position)
        {
            var peer = new Peer { assignedSlot = slot, netPos = position };
            remotePlayers[slot] = peers[slot] = peer;
            playerVitals[slot] = new PlayerVitals();
            return peer;
        }
        void Probe(string name, Vector2 point, bool protect, bool friendly = false)
        {
            var player = GameManager.Instance.PrimaryPlayer = new PlayerController();
            var body = player.specRigidbody;
            body.UnitCenter = point;
            var health = player.healthHaver;
            var trap = new BasicTrapController();
            trap.transform.position = point + new Vector2(0, 0.1f);
            Check(BasicTrapDamageRescueGuardPrefix(trap, body) == !protect, name + " point");
            var cannon = new ProjectileTrapController { triggerMethod = BasicTrapController.TriggerMethod.Timer };
            cannon.transform.position = cannon.shootPoint.position = point - new Vector2(9, 0);
            Check(ProjectileTrapRescueGuardPrefix(cannon, null) == !protect, name + " ray");
            cannon.shootDirection = DungeonData.Direction.North;
            Check(ProjectileTrapRescueGuardPrefix(cannon, null), name + " perpendicular ray");
            var blade = new PathingTrapController();
            blade.transform.position = blade.specRigidbody.UnitCenter = trap.transform.position;
            blade.Collide(body);
            Check(body.knockbackDoer.pending.Count == (protect ? 0 : 1) && health.health == (protect ? 10 : 9.5f), name + " blade impact");
            health.attempted.Clear();
            health.applied.Clear();
            var goop = new DeadlyDeadlyGoopManager();
            var cell = (point / DeadlyDeadlyGoopManager.GOOP_GRID_SIZE).ToIntVector2(VectorConversions.Floor);
            goop.m_goopedCells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData();
            if (friendly) friendlyGoopCells[goop] = new HashSet<IntVector2> { cell };
            player.CurrentPoisonMeterValue = 1;
            bool immune = friendly && !FoyerLobbyRules.FriendlyGoopDamageAllowed(lobbyRules);
            Check(goop.ProcessGameActor(player) && goop.m_containedActors.ContainsKey(player), name + " Goop entry");
            Check(immune ? health.attempted.Count == 0 && player.CurrentPoisonMeterValue == 1 :
                health.attempted.Count == 2 && health.attempted[0] == CoreDamageTypes.Electric && health.attempted[1] == CoreDamageTypes.Poison
                && player.CurrentPoisonMeterValue > 0 && player.CurrentPoisonMeterValue < 1, name + " Goop source/poison meter");
            Check(health.applied.Count == (immune || protect ? 0 : 2), name + " electric/poison damage");
            float before = health.health;
            foreach (var key in new[] { "#SHRINE", "#DEMONFACE" })
                health.ApplyDamage(1, Vector2.zero, StringTableManager.GetEnemiesString(key), CoreDamageTypes.None, DamageCategory.Environment);
            health.ApplyDamage(1, Vector2.zero, "ordinary", CoreDamageTypes.None, DamageCategory.Normal);
            Check(health.health == before - 3, name + " exempt sources");
        }
        static void CheckLifePackets()
        {
            var host = new EtgMultiplayerPlugin();
            var guest = Instance = new EtgMultiplayerPlugin { mySlot = 2, hosting = false, IsClient = true };
            var target = host.AddPeer(1, ghost);
            host.AddPeer(2, corpse).participantId = guest.participantId;
            guest.AddPeer(0, corpse).participantId = host.participantId;
            var remote = guest.AddPeer(1, ghost);
            remote.participantId = target.participantId;
            var life = host.GetCoopLife(1);
            life.anchor = corpse;
            life.anchorFloor = 3;
            life.deaths = 1;
            SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
            var original = host.BuildCoopLifePacket();
            guest.HandleCoopLife(original);
            Check(guest.lifeEffects == 3 && guest.coopLives[1].identity == target.participantId, "client life identity from wire");
            guest.Probe("wire corpse", corpse, true);
            Check(guest.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer) == 1, "wire target matches rescuer");
            host.RelocateDownedAnchorsTo(ghost);
            guest.HandleCoopLife(host.BuildCoopLifePacket());
            guest.HandleCoopLife(original);
            guest.Probe("wire same floor old corpse", corpse, false);
            guest.Probe("wire same floor migrated", ghost, true);
            Check(guest.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer) == 1, "migrated rescue target");
            remote.participantId = Guid.NewGuid();
            Check(guest.TryCoopAnchor(1, out var oldAnchor) && oldAnchor == ghost, "anchor alone does not check occupant");
            guest.Probe("new occupant old life", ghost, false);
            Check(guest.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer) < 0, "old participant not rescuable");
            target.participantId = remote.participantId;
            var replacement = host.coopLives[1] = new CoopLife { lifeRevision = life.lifeRevision + 1, deaths = 1, anchorFloor = 3, anchor = corpse };
            SetLifePhase(replacement, LifePhaseDowned, LifeReasonLethal);
            guest.HandleCoopLife(host.BuildCoopLifePacket());
            guest.Probe("new occupant new life", corpse, true);
            Check(guest.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer) == 1, "new occupant rescuable");
            SetLifePhase(replacement, LifePhaseAlive, LifeReasonRecovered);
            guest.HandleCoopLife(host.BuildCoopLifePacket());
            guest.Probe("wire revived", corpse, false);
            var hostLife = host.GetCoopLife(0);
            hostLife.deaths = 1;
            hostLife.anchorFloor = 3;
            hostLife.anchor = ghost;
            SetLifePhase(hostLife, LifePhaseDowned, LifeReasonLethal);
            guest.HandleCoopLife(host.BuildCoopLifePacket());
            guest.Probe("wire host down", ghost, true);
            SetLifePhase(hostLife, LifePhaseAlive, LifeReasonRecovered);
            var local = host.GetCoopLife(2);
            local.deaths = 1;
            local.anchorFloor = 3;
            local.anchor = corpse;
            SetLifePhase(local, LifePhaseDowned, LifeReasonLethal);
            guest.localDowned = true;
            guest.HandleCoopLife(host.BuildCoopLifePacket());
            Check(guest.coopLifeReplication.DownAnchor == corpse && guest.coopLives[2].identity == guest.participantId, "local life anchor from wire");
            guest.Probe("wire local down", corpse, true);
            guest.Probe("wire former host restored", ghost, false);
        }
        public static int RunRescueChecks()
        {
            failures = 0;
            CheckLifePackets();
            foreach (bool guest in new[] { false, true })
            {
                var world = Instance = new EtgMultiplayerPlugin { hosting = !guest, IsClient = guest, mySlot = (byte)(guest ? 2 : 0) };
                var peer = world.AddPeer(1, corpse);
                world.AddPeer(3, ghost);
                var life = world.coopLives[1] = new CoopLife { downed = true, deaths = 1, identity = peer.participantId, anchor = corpse, anchorFloor = 3 };
                world.playerVitals[1].flags = 1;
                string side = guest ? "guest " : "host ";
                world.Probe(side + "same", corpse, true);
                peer.netPos = new Vector2(10, 3);
                world.Probe(side + "same room corpse", corpse, true);
                world.Probe(side + "same room ghost", peer.netPos, false);
                peer.netPos = ghost;
                world.Probe(side + "corpse", corpse, true);
                Check(world.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer) == 1, side + "rescue at corpse");
                world.Probe(side + "ghost", ghost, false);
                Check(world.FindLocalRescueTarget(GameManager.Instance.PrimaryPlayer) == -1, side + "cannot rescue at ghost");
                world.Probe(side + "friendly immune", ghost, false, true);
                world.lobbyRules = FoyerLobbyRules.RuleFriendlyGoopDamage;
                world.Probe(side + "friendly enabled", ghost, false, true);
                peer.hasPos = false;
                world.Probe(side + "no ghost pose", corpse, true);
                peer.hasPos = true;
                peer.netPos = corpse;
                life.anchorFloor = 2;
                world.Probe(side + "stale anchor", corpse, false);
                life.anchorFloor = 3;
                peer.floor = 2;
                world.Probe(side + "peer off floor", corpse, false);
                peer.floor = 3;
                peer.lastRx = PeerTimeout;
                world.Probe(side + "disconnected", corpse, false);
                peer.lastRx = 0;
                life.reason = LifeReasonMidRunWait;
                world.Probe(side + "join wait", corpse, false);
                life.reason = LifeReasonNone;
                life.identity = Guid.NewGuid();
                world.Probe(side + "slot reused", corpse, false);
                life.identity = peer.participantId;
                world.RelocateDownedAnchorsTo(ghost);
                world.Probe(side + "old anchor", corpse, guest);
                world.Probe(side + "new anchor", ghost, !guest);
                Check(life.lifeRevision == (guest ? 0u : 1u), side + "relocation authority");
                life.downed = false;
                world.playerVitals[1].flags = 0;
                world.Probe(side + "no down", corpse, false);
                world.Probe(side + "revived", ghost, false);
            }
            Console.WriteLine("rescue host+guest failures=" + failures);
            return failures;
        }
    }
}
