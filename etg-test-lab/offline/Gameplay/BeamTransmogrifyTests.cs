using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace EtgMultiplayer
{
    partial class CompatPickupWireMap
    {
        public void Register(int local, int wire) { toWire.Add(local, wire); fromWire.Add(wire, local); }
    }

    partial class EtgMultiplayerPlugin
    {
        const byte EnemyHitNativePlayerSword = 128, EnemyHitWolf = 48, EnemyHitInstantSingle = 60;
        const byte EnemyHitNativePlayerKnife = 64, EnemyHitNativePlayerChainLightning = 8,
            EnemyHitNativePlayerExplosion = 4, EnemyHitNativePlayerLifeOrbBurst = 16,
            EnemyHitNativePlayerInstantEffect = 32, EnemyHitNativeBlueGuon = 52;
        const byte EnvironmentAckUnknown = 1, EnvironmentAckApplied = 2;
        const string MineCartCrushSource = "Minecart Damage";
        const string Chicken = "76bc43539fc24648bff4568c75c686d1";
        const string Arrow = "05891b158cd542b1a5f3df30fb67a7ff";
        const int Shooter = 2;
        const int Victim = 17;
        const int Floor = 4;

        internal struct PeerHandle { public int slot; }
        class Peer { public bool hasPos = true; public int floor = Floor, assignedSlot = Shooter; public Vector2 netPos; public uint originBinding = 7; }
        const byte ProtocolRevision = WireProtocol.Revision;
        readonly List<byte[]> broadcasts = new List<byte[]>();
        bool BroadcastWorldPacket(byte[] packet) { broadcasts.Add((byte[])packet.Clone()); return true; }
        internal class PunchoutGunController { public int hits; }
        static class Time { public static float unscaledTime = 1f, time; }
        internal partial struct Vector2
        {
            public float x, y;
            public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
            public static Vector2 zero { get { return new Vector2(); } }
            public RoomHandler GetAbsoluteRoom() { return new RoomHandler(); }
            public float sqrMagnitude { get { return x * x + y * y; } }
            public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        }
        internal partial struct Vector3 { public float x, y, z; public static Vector3 zero { get { return new Vector3(); } } }
        internal class PixelCollider { public int index; }
        internal partial class SpeculativeRigidbody
        {
            public HealthHaver healthHaver;
            public Vector2 UnitCenter;
            public static implicit operator bool(SpeculativeRigidbody body) { return body != null; }
            public bool enabled = true, CollideWithOthers = true;
            public List<PixelCollider> PixelColliders = new List<PixelCollider>();
        }
        internal class KnockbackDoer
        {
            public static implicit operator bool(KnockbackDoer value) { return value != null; }
            public void ApplyKnockback(Vector2 direction, float force) { throw new InvalidOperationException("not sword"); }
        }
        static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }
        internal enum CoreDamageTypes { None }
        internal enum DamageCategory { Normal, BlackBullet, Unstoppable }
        static partial class Mathf { public static float Max(float left, float right) { return Math.Max(left, right); } }
        internal partial class GameObject { public string name; }
        internal class RoomHandler { public string GetRoomName() { return "Gallery"; } }
        internal class PickupObject { public int PickupObjectId; }
        internal partial class PassiveItem : PickupObject { public bool equipped; }
        class BulletStatusEffectItem : PassiveItem
        {
            public bool AppliesTransmog, AppliesFreeze, AppliesFire, AppliesDamageOverTime;
            public string TransmogTargetGuid;
        }
        class ChaosBulletsItem : PassiveItem
        {
            public float TransmogrifyModifierWeight, FreezeModifierWeight, PoisonModifierWeight, BurnModifierWeight;
            public string TransmogTargetGuid;
        }
        static class PickupObjectDatabase
        {
            public static bool HasInstance = true;
            public static PickupObject GetById(int id) { PickupObject item; Instance.items.TryGetValue(id, out item); return item; }
        }
        internal class GameActorEffect { public int source; public string effectIdentifier; }
        class GameActorFreezeEffect : GameActorEffect { public float FreezeAmount; }
        class GameActorHealthEffect : GameActorEffect { public float damage; }
        class GameActorFireEffect : GameActorHealthEffect { public float duration; }
        class AIActorDebuffEffect : GameActorEffect { public float scale; }
        class DevolverModifier { public float weight; }
        internal partial class Projectile
        {
            public PlayerController Owner = GameManager.Instance.PrimaryPlayer;
            public Gun PossibleSourceGun;
            public bool CanTransmogrify, AppliesCharm, AppliesCheese, AppliesFreeze, AppliesStun, AppliesPoison, AppliesFire;
            public List<GameActorEffect> statusEffectsToApply = new List<GameActorEffect>();
            public object component;
            public TComponent GetComponent<TComponent>() where TComponent : class { return component as TComponent; }
        }
        internal partial class Gun : PickupObject { }
        static class FreezeResources
        {
            public struct FreezeEffectSource { public int pickup; public byte kind, projectileKind, module, variant, component; }
            public static bool TryDescribeFreezeEffect(GameActorFreezeEffect freeze, out FreezeEffectSource source)
            {
                source = new FreezeEffectSource { pickup = freeze.source };
                return freeze.source > 0;
            }
            public static bool TryDescribeHealthEffect(GameActorHealthEffect effect, out FreezeEffectSource source) { throw new InvalidOperationException("not health effect"); }
            public static bool TryDescribeDirectGunStatus(Projectile shot, GameActorEffect effect, out FreezeEffectSource source) { throw new InvalidOperationException("not direct gun"); }
            public static GameActorEffect ResolveFreezeEffect(FreezeEffectSource source, float amount) { return new GameActorFreezeEffect { source = source.pickup, FreezeAmount = amount }; }
            public static GameActorEffect ResolveHealthEffect(FreezeEffectSource source, bool fire) { return new GameActorHealthEffect { source = source.pickup }; }
            public static GameActorEffect ResolveDirectGunStatus(FreezeEffectSource source) { throw new InvalidOperationException("not gun status"); }
        }
        static AIActorDebuffEffect ResolveWolfDebuff(Guid id) { throw new InvalidOperationException("not wolf"); }
        static void ApplyStunHit(object speculator, float duration, bool flag, int slot) { throw new InvalidOperationException("not stun"); }
        static class ResourceCache { public static GameObject Acquire(string name) { return new GameObject { name = name }; } }
        static class EnemyDatabase
        {
            public static AIActor GetOrLoadByGuid(string guid)
            {
                if (guid != Chicken && guid != Arrow) return null;
                return new AIActor { EnemyGuid = guid, ActorName = guid == Chicken ? "Bullet Man" : "Arrowhead" };
            }
        }
        internal class GameActor { public HealthHaver healthHaver; }
        internal partial class AIActor : GameActor
        {
            public string ActorName = "Bullet Man", EnemyGuid, OverrideDodgeRollDeath;
            public bool IsNormalEnemy = true, IsTransmogrified, IsMimicEnemy, HasOverrideDodgeRollDeath;
            public bool IsGone, HasBeenGlittered, HasBeenEngaged = true, isActiveAndEnabled = true;
            public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
            public KnockbackDoer knockbackDoer;
            public object behaviorSpeculator;
            public readonly List<int> effects = new List<int>();
            public void ApplyEffect(GameActorEffect effect, float amount = 1f) { effects.Add(effect.source); }
            public RoomHandler ParentRoom = new RoomHandler();
            public Vector2 CenterPosition;
            public int transforms;
            public AIActor replacement;
            public Action duringTransform;
            public void Transmogrify(AIActor target, GameObject effect)
            {
                Check(effect.name == "Global VFX/VFX_Item_Spawn_Poof", "native poof");
                transforms++;
                replacement = target;
                if (duringTransform != null) duringTransform();
                healthHaver.ApplyDamage(10000000f, Vector2.zero, "Erasure", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, false);
            }
        }
        internal partial class HealthHaver
        {
            public AIActor aiActor;
            public float hp = 15f;
            public int directCalls;
            public bool IsBoss, IsVulnerable = true;
            public string overrideDeathAnimation;
            public bool shieldAfterHit;
            public bool IsDead { get { return hp <= 0f; } }
            public float GetCurrentHealth() { return hp; }
            public float GetMaxHealth() { return 15f; }
            public int GetInstanceID() { return GetHashCode(); }
            partial void ResolveDamage(float damage, bool ignoreInvulnerabilityFrames, bool ignoreDamageCaps, ref bool resolved);
            public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types,
                DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps)
            {
                object observation = null;
                if (!Instance.BeforeEnemyDamage(this, damage, direction, source, types, category, ignoreFrames,
                    collider, ignoreCaps, 0, ref observation)) return;
                if (source != "Erasure") directCalls++;
                bool resolved = false;
                ResolveDamage(damage, ignoreFrames, ignoreCaps, ref resolved);
                if (!resolved && IsVulnerable) hp = Math.Max(0f, hp - damage);
                if (IsDead || shieldAfterHit) IsVulnerable = false;
                if (observation != null) Instance.AfterEnemyDamage(this, (DamageObservation)observation);
            }
        }
        class EnemyState
        {
            public AIActor actor;
            public string guid { get { return actor.EnemyGuid; } }
            public int wireId, floor = Floor;
            public bool deathObserved, roomDeathRecorded;
            public Guid deathParticipant;
        }
        internal partial class PlayerController
        {
            public Gun CurrentGun;
            public PlayerStats stats = new PlayerStats();
            public List<PassiveItem> passiveItems = new List<PassiveItem>();
        }
        class GameManager
        {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public PlayerController PrimaryPlayer = new PlayerController();
            public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
        }
        internal class PlayerStats { public enum StatType { DamageToBosses } public float GetStatValue(StatType type) { return 1f; } }
        static class GlitterProjectileHit { public static bool Matches(HealthHaver health) { return false; } }
        static class CorpseHit { public static bool Matches(HealthHaver health) { return false; } }
        static EtgMultiplayerPlugin Instance;
        bool hosting = true, sessionStarted = true, IsClient, settlementFinalized, settlementPending, CheckpointLocalBlocked;
        bool verboseLogs, statsRetiredDirty;
        byte mySlot = Shooter;
        int myFloor = Floor, hostFloorCounter = Floor, applyingEffectSlot = -1;
        int damagePostfixZeroApplied, hostAttributionSlot;
        double worldUnknownDamage, effectAttributedDamage, hostAttributionTotal;
        string damagePostfixLastSeen, hostAttributionLast;
        readonly StatusDamageAttributionScopeCore statusDamageScope = new StatusDamageAttributionScopeCore();
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        readonly Dictionary<int, PickupObject> items = new Dictionary<int, PickupObject>();
        readonly List<byte> environmentReplies = new List<byte>();
        readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        readonly List<byte[]> hits = new List<byte[]>();
        readonly List<byte[]> replies = new List<byte[]>();
        readonly List<int[]> traps = new List<int[]>();
        readonly Stopwatch profileClock = Stopwatch.StartNew();
        readonly Guid wireSessionId = Guid.NewGuid();
        readonly PeerHandle manualPeer = new PeerHandle { slot = Shooter };
        readonly uint sessionEpoch = 1;
        int pendingReplies, profileSamples;
        PunchoutGunController punchoutDamageController;
        static bool IsFinite(float number) { return !float.IsNaN(number) && !float.IsInfinity(number); }
        static bool IsGhostDamage(HealthHaver health, string source) { return false; }
        static bool LocalCartCrushDamage(HealthHaver health) { throw new InvalidOperationException(); }
        int SessionPlayerCount() { return remotePlayers.Count + 1; }
        int EnvironmentAttributionSlot() { return -1; }
        Guid ParticipantForSlot(int slot) { return runStats[slot].participantId; }
        PlayerRunStats GetRunStats(int slot) { return runStats[slot]; }
        bool IsCoopDown(int slot) { return !remotePlayers.ContainsKey(slot); }
        void LogBoth(string text) { Console.WriteLine(text); }
        bool TryGetEnemyStateByActor(AIActor actor, out EnemyState result)
        {
            foreach (EnemyState state in enemyStates.Values)
                if (state.actor == actor) { result = state; return true; }
            result = null;
            return false;
        }
        bool ShouldHoldPlayerExplosionHit(int kind) { return false; }
        bool ShouldHoldWolfHit(int kind) { return false; }
        bool HoldPlayerExplosionHit(int id, byte[] packet, HitTicket ticket) { return false; }
        bool HoldWolfHit(int id, byte[] packet, HitTicket ticket) { return false; }
        void ConvertRemoteCorpse(HealthHaver health, float before, Vector2 direction) { throw new InvalidOperationException("not corpse"); }
        bool IsWorldSessionEnvelopeReady() { return sessionStarted; }
        uint localBinding = 7;
        uint LocalOriginBinding() { return localBinding; }
        bool HitBatchEnabled() { return false; }
        byte[] WrapWorldPacket(byte[] packet)
        {
            byte[] wrapped = new byte[36 + packet.Length];
            TryWrapWorldPacketInto(packet, wrapped);
            return wrapped;
        }
        bool TryWrapWorldPacketInto(byte[] packet, byte[] destination)
        {
            Array.Copy(packet, 0, destination, 36, packet.Length);
            return true;
        }
        void SendTo(byte[] wrapped, PeerHandle target)
        {
            byte[] packet = new byte[wrapped.Length - 36];
            Array.Copy(wrapped, 36, packet, 0, packet.Length);
            hits.Add(packet);
        }
        void ReplyToEnemyHit(byte[] ack, PeerHandle source, Peer peer, uint waiting = 0)
        {
            if (waiting != 0) pendingReplies++;
            else replies.Add(ack);
        }
        bool SendCustomEnvironmentTrapRequest(int id, Vector2 position, byte direction, int wire)
        {
            Check(direction == 0xC1, "unexpected environment channel");
            traps.Add(new[] { id, wire });
            return true;
        }
        void SendEnvironmentAck(PeerHandle source, byte result, uint txn, int id, float value) { environmentReplies.Add(result); }
        double ProfileSeconds(long ticks) { return ticks / (double)Stopwatch.Frequency; }
        void ProfileCombatHit(double apply, double index) { profileSamples++; }
        void PerfDeferredWork(double milliseconds, string label) { Check(label == "enemy-hit", label); }
        void PerfBusinessApplied(float at, string label) { Check(label == "enemy-hit", label); }

        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
        }
        void CheckReplay(byte[] hit)
        {
            Check(replies.Count == 2, "original and duplicate replies");
            foreach (byte[] ack in replies)
            {
                Check(ack[4] == MsgEnemyHitAck && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(hit, 12)
                    && BitConverter.ToUInt16(ack, 20) == BitConverter.ToUInt16(hit, 8)
                    && BitConverter.ToSingle(ack, 12) == BitConverter.ToSingle(replies[0], 12)
                    && BitConverter.ToSingle(ack, 16) == BitConverter.ToSingle(replies[0], 16), "replayed ACK fields");
            }
        }
        AIActor Register(int id)
        {
            AIActor actor = new AIActor();
            actor.healthHaver = new HealthHaver { aiActor = actor };
            actor.specRigidbody.healthHaver = actor.healthHaver;
            actor.specRigidbody.UnitCenter = new Vector2(id, 0);
            enemyStates[id] = new EnemyState { wireId = id, actor = actor };
            return actor;
        }
        EtgMultiplayerPlugin(bool client = false)
        {
            Instance = this;
            IsClient = client;
            hosting = !client;
            GameManager.Instance = new GameManager();
            remotePlayers[Shooter] = new Peer();
            runStats[0] = new PlayerRunStats { slot = 0, participantId = Guid.NewGuid() };
            runStats[Shooter] = new PlayerRunStats { slot = Shooter, participantId = Guid.NewGuid() };
            items[533] = new BulletStatusEffectItem { PickupObjectId = 533, AppliesTransmog = true, TransmogTargetGuid = Chicken };
            items[569] = new ChaosBulletsItem { PickupObjectId = 569, TransmogrifyModifierWeight = 0.05f, FreezeModifierWeight = 1f, TransmogTargetGuid = Chicken };
            pickupWireMap.Register(533, 533);
            pickupWireMap.Register(569, 569);
        }
        void BeamTick(AIActor actor, int pickup, bool selected)
        {
            int previous;
            ChaosBulletsItem chaos = items[pickup] as ChaosBulletsItem;
            BulletStatusEffectItem status = items[pickup] as BulletStatusEffectItem;
            if (chaos != null) ClientChaosBeamTickPrefix(chaos, out previous);
            else ClientBulletStatusBeamTickPrefix(status, out previous);
            if (selected) ClientBeamTransmogrifyPrefix(actor,
                EnemyDatabase.GetOrLoadByGuid(chaos != null ? chaos.TransmogTargetGuid : status.TransmogTargetGuid));
            ClientBeamTransmogScopeFinalizer(previous);
        }
        void BeamContact(AIActor actor, int pickup, float damage, bool selected)
        {
            actor.healthHaver.ApplyDamage(damage, Vector2.zero, "primaryplayer", CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
            BeamTick(actor, pickup, selected);
        }
        void Beam(int pickup, float damage, bool selected)
        {
            GameManager.Instance.PrimaryPlayer.passiveItems.Add((PassiveItem)items[pickup]);
            object scope = BeginDevolverScope(new Projectile(), true);
            BeamContact(Register(Victim), pickup, damage, selected);
            DevolverScopeFinalizer(scope);
        }
        void Devolve()
        {
            Projectile shot = new Projectile { CanTransmogrify = true };
            object scope = BeginDevolverScope(shot, collision: true);
            AIActor actor = Register(Victim);
            actor.healthHaver.ApplyDamage(.5f, Vector2.zero, "primaryplayer", CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
            DevolverTransmogrify(actor, EnemyDatabase.GetOrLoadByGuid(Arrow), null, shot);
            DevolverScopeFinalizer(scope);
        }
        static void Ordering(int pickup, bool lethal, string order)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
            client.Beam(pickup, .5f, true);
            Check(client.hits.Count == 1, "exactly one damage ticket");
            byte[] packet = client.hits[0];
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            AIActor actor = host.Register(Victim);
            if (lethal) actor.healthHaver.hp = .5f;
            Peer peer = host.remotePlayers[Shooter];
            if (order == "deferred") host.hostHitBudget = 0;
            Action environment = delegate {
                host.LegacyMorph(Victim, pickup);
                Check(host.environmentReplies.Count == 1 && host.environmentReplies[0] == EnvironmentAckUnknown,
                    "old request was not rejected");
            };
            Check(FreezeHitPacketValid(packet), "invalid hit shape");
            if (order == "environment-first") environment();
            host.HandleEnemyHit(packet, host.manualPeer, peer);
            if (order != "environment-first") environment();
            if (order == "deferred")
            {
                host.HandleEnemyHit(packet, host.manualPeer, peer);
                Check(host.pendingReplies == 2 && host.replies.Count == 0 && host.deferredHostHitCount == 1
                    && actor.transforms == 0 && actor.healthHaver.directCalls == 0, "queued duplicate");
                host.DrainHitRecords(1);
            }
            host.HandleEnemyHit(packet, host.manualPeer, peer);
            byte[] ack = host.replies[0];
            Console.WriteLine("{0} {1} lethal={2} C1={3} direct={4} ACK={5}/{6} swaps={7} replays={8}",
                pickup, order, lethal, client.traps.Count, actor.healthHaver.directCalls,
                BitConverter.ToSingle(ack, 12), BitConverter.ToSingle(ack, 16), actor.transforms, host.replies.Count - 1);
            host.CheckReplay(packet);
            Check(actor.healthHaver.directCalls == 1
                && BitConverter.ToSingle(ack, 12) == .5f && BitConverter.ToSingle(ack, 16) == (lethal ? 0f : 14.5f), "lost direct ACK");
            Check(actor.transforms == (lethal ? 0 : 1), "only a survivor may change");
            Check(host.runStats[Shooter].damageDealt == .5 && host.roomLedger["Gallery"].damage == .5, "hit ledger");
            Check(client.traps.Count == 0, "independent morph overtakes the hit");
        }
        static void DeadBeforeDrain()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
            client.Beam(569, .5f, true);
            byte[] hit = client.hits[0];
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.hostHitBudget = 0;
            AIActor actor = host.Register(Victim);
            Peer peer = host.remotePlayers[Shooter];
            host.HandleEnemyHit(hit, host.manualPeer, peer);
            Check(host.deferredHostHitCount == 1, "admitted before death");
            actor.healthHaver.hp = 0f;
            host.DrainHitRecords(1);
            host.HandleEnemyHit(hit, host.manualPeer, peer);
            host.CheckReplay(hit);
            Check(actor.transforms == 0 && actor.healthHaver.directCalls == 0 && BitConverter.ToSingle(host.replies[0], 12) == 0f,
                "deferred hit on prior death must not swap");
            Console.WriteLine("dead before drain: ACK=0, replay=0, no direct or swap");
        }
        static void MultipleTargets()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
            GameManager.Instance.PrimaryPlayer.passiveItems.Add((PassiveItem)client.items[533]);
            GameManager.Instance.PrimaryPlayer.passiveItems.Add((PassiveItem)client.items[569]);
            object scope = client.BeginDevolverScope(new Projectile(), true);
            AIActor first = client.Register(0);
            client.BeamContact(first, 533, 1f, true);
            client.BeamContact(client.Register(1), 569, 2f, false);
            client.BeamContact(client.Register(2), 569, 0f, true);
            DevolverScopeFinalizer(scope);
            Check(client.traps.Count == 0 && client.hits.Count == 3 && client.pendingEnemyHits.Count == 3, "one ticket per target");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.hostHitBudget = 0;
            AIActor zero = host.Register(0), one = host.Register(1), two = host.Register(2);
            foreach (int index in new[] { 2, 1, 0, 2 })
                host.HandleEnemyHit(client.hits[index], host.manualPeer, host.remotePlayers[Shooter]);
            host.DrainHitRecords(3);
            Check(host.replies.Count == 3 && zero.transforms == 1 && one.transforms == 0 && two.transforms == 1,
                "cross-target or duplicated morph");
            Check(zero.healthHaver.directCalls == 1 && one.healthHaver.hp == 13f && two.healthHaver.directCalls == 0,
                "effect-only hit must not invent direct damage");
            Check(host.runStats[Shooter].damageDealt == 3 && host.roomLedger["Gallery"].damage == 3, "multi ledger");
            Check(BitConverter.ToSingle(host.replies[0], 12) == 0f && BitConverter.ToSingle(host.replies[0], 16) == 15f
                && BitConverter.ToUInt16(host.replies[0], 20) == 2, "effect-only ACK");
            Console.WriteLine("multi: reverse drain 2/1/0 + replay; unselected=0 swaps, effect-only=0 direct, damage=3");
        }
        static void SourceAndWire()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
            client.pickupWireMap.Register(3210, 824);
            client.items[3210] = new BulletStatusEffectItem { PickupObjectId = 3210, AppliesTransmog = true, TransmogTargetGuid = Chicken };
            GameManager.Instance.PrimaryPlayer.passiveItems.Add((PassiveItem)client.items[3210]);
            object scope = client.BeginDevolverScope(new Projectile(), true);
            AIActor local = client.Register(Victim);
            local.healthHaver.ApplyDamage(.5f, Vector2.zero, "primaryplayer", CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
            Check(!CaptureProjectileEffect(local, new GameActorFreezeEffect { source = 533, FreezeAmount = .1f }, 1f, null),
                "freeze captured on this hit");
            int previous;
            ClientBulletStatusBeamTickPrefix((BulletStatusEffectItem)client.items[3210], out previous);
            ClientBeamTransmogrifyPrefix(local, EnemyDatabase.GetOrLoadByGuid(Chicken));
            ClientBeamTransmogrifyPrefix(local, EnemyDatabase.GetOrLoadByGuid(Chicken));
            ClientBeamTransmogScopeFinalizer(previous);
            DevolverScopeFinalizer(scope);
            byte[] packet = client.hits[0];
            Check(client.hits.Count == 1 && packet.Length == 72 && packet[52] == 10 && BitConverter.ToUInt16(packet, 53) == 824,
                "single mapped morph after freeze");
            byte[] slice = new byte[packet.Length + 8];
            Array.Copy(packet, 0, slice, 8, packet.Length);
            Check(FreezeHitPacketValid(slice, 8, packet.Length), "valid offset packet");
            foreach (int offset in new[] { 52, 53, 55, 56 })
            {
                byte[] invalid = (byte[])packet.Clone();
                if (offset == 53) ProjectileWire.WriteUInt16(invalid, offset, ushort.MaxValue);
                else if (offset == 56) Array.Clear(invalid, offset, 16);
                else invalid[offset] = 255;
                Check(!FreezeHitPacketValid(invalid), "invalid morph field " + offset);
            }
            foreach (string mode in new[] { "mapped", "target-mismatch", "unmapped", "disabled", "out-of-range", "wrong-floor" })
            {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                if (mode != "unmapped") host.pickupWireMap.Register(4021, 824);
                host.items[4021] = new BulletStatusEffectItem { PickupObjectId = 4021, AppliesTransmog = mode != "disabled",
                    TransmogTargetGuid = mode == "target-mismatch" ? Arrow : Chicken };
                AIActor actor = host.Register(Victim);
                Peer peer = host.remotePlayers[Shooter];
                if (mode == "out-of-range") peer.netPos = new Vector2(65f, 0f);
                if (mode == "wrong-floor") peer.floor++;
                host.HandleEnemyHit(packet, host.manualPeer, peer);
                Check(actor.transforms == (mode == "mapped" ? 1 : 0) && actor.effects.Count == 1 && actor.effects[0] == 533
                    && BitConverter.ToSingle(host.replies[0], 12) == .5f, mode);
            }
            Console.WriteLine("wire: mapped 3210->824->4021 + freeze, mismatched target/source, floor and range checked");
        }
        static void IndependentTickets()
        {
            List<string> lost = new List<string>();
            foreach (string mode in new[] { "immune", "no-room", "no-position", "same-name", "unregistered", "expired", "effect-only", "same-scope" })
            {
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                Peer peer = host.remotePlayers[Shooter];
                AIActor actor = host.Register(Victim);
                host.pickupWireMap.Register(4021, 824);
                host.items[4021] = new BulletStatusEffectItem { PickupObjectId = 4021, AppliesTransmog = true, TransmogTargetGuid = Arrow };
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
                client.pickupWireMap.Register(3210, 824);
                client.items[3210] = new BulletStatusEffectItem { PickupObjectId = 3210, AppliesTransmog = true, TransmogTargetGuid = Arrow };
                foreach (int pickup in new[] { 533, 569, 3210 })
                    GameManager.Instance.PrimaryPlayer.passiveItems.Add((PassiveItem)client.items[pickup]);
                AIActor replica = client.Register(Victim);
                if (mode == "same-name" || mode == "same-scope")
                {
                    actor.IsTransmogrified = replica.IsTransmogrified = true;
                    actor.EnemyGuid = replica.EnemyGuid = Chicken;
                }
                bool sameScope = mode == "same-scope";
                bool expired = mode == "expired";
                bool effectOnly = mode == "effect-only";
                Projectile shot = new Projectile();
                object scope = client.BeginDevolverScope(shot, true);
                client.BeamContact(replica, 569, effectOnly ? 0f : .5f, true);
                Check(!CaptureProjectileEffect(replica, new GameActorFreezeEffect { source = 533, FreezeAmount = .1f }, .25f, null),
                    "secondary action on first ticket");
                client.BeamTick(replica, 3210, true);
                if (expired) Time.unscaledTime += 5f;
                if (!sameScope) DevolverScopeFinalizer(scope);
                if (expired) Check(client.hits.Count == 0 && client.pendingEnemyHits.Count == 0, "expired held ticket retired");
                if (sameScope)
                {
                    client.BeamContact(replica, 3210, 1f, true);
                    DevolverScopeFinalizer(scope);
                }
                if (!expired)
                {
                    byte[] first = client.hits[0];
                    Check(FreezeHitPacketValid(first) && first.Length == 72 && first[32] == 10 && first[52] == 2
                        && BitConverter.ToUInt16(first, 33) == 569 && ReadFreezeHitActions(first)[0].target == new Guid(Chicken),
                        "first native selection only, even across an intervening freeze");
                    Instance = host;
                    if (mode == "immune" || effectOnly) actor.healthHaver.IsVulnerable = false;
                    if (mode == "no-room") actor.ParentRoom = null;
                    if (mode == "no-position") peer.hasPos = false;
                    if (mode == "unregistered") host.enemyStates.Remove(Victim);
                    host.HandleEnemyHit(first, host.manualPeer, peer);
                    int previousEffects = mode == "unregistered" ? 0 : 1;
                    Check(actor.transforms == 0 && actor.effects.Count == previousEffects, "first refused; freeze independent: " + mode);
                    if (mode == "unregistered") actor = host.Register(Victim);
                    actor.healthHaver.IsVulnerable = true;
                    actor.ParentRoom = new RoomHandler();
                    peer.hasPos = true;
                    host.HandleEnemyHit(first, host.manualPeer, peer);
                    host.CheckReplay(first);
                    Check(actor.transforms == 0 && actor.effects.Count == previousEffects, "rejection must stay final on replay: " + mode);
                    host.replies.Clear();
                }
                bool alternate = mode == "same-name" || sameScope;
                if (!sameScope)
                {
                    Instance = client;
                    scope = client.BeginDevolverScope(shot, true);
                    client.BeamContact(replica, alternate ? 3210 : 569, 1f, true);
                    client.BeamTick(replica, 533, true);
                    DevolverScopeFinalizer(scope);
                }
                Check(client.traps.Count == 0 && client.hits.Count == (expired ? 1 : 2), "no split dispatch: " + mode);
                byte[] next = client.hits[client.hits.Count - 1];
                Check(BitConverter.ToUInt32(next, 12) == 2 && BitConverter.ToUInt16(next, 8) == Victim, "second real hit sequence");
                Instance = host;
                host.HandleEnemyHit(next, host.manualPeer, peer);
                host.HandleEnemyHit(next, host.manualPeer, peer);
                host.CheckReplay(next);
                Check(BitConverter.ToSingle(host.replies[0], 12) == 1f, "retry direct ACK: " + mode);
                Console.WriteLine("retry {0}: seq=2 length={1} swaps={2} ACK={3}", mode, next.Length, actor.transforms, BitConverter.ToSingle(host.replies[0], 12));
                if (actor.transforms != 1 || actor.replacement.EnemyGuid != (alternate ? Arrow : Chicken)
                    || next.Length != 52 || BitConverter.ToUInt16(next, 33) != (alternate ? 824 : 569)) lost.Add(mode);
            }
            Check(lost.Count == 0, "lost independent morph: " + string.Join(", ", lost.ToArray()));
        }
        void LegacyMorph(int id, int pickup)
        {
            byte[] packet = new byte[36];
            Array.Copy(BitConverter.GetBytes(pickup), 0, packet, 32, 4);
            Check(!ApplyClientBeamTransmogTrapPrefix(this, id, Shooter, 1, new PeerHandle { slot = Shooter },
                Vector2.zero, 0xC1, packet), "trap must not fall through");
        }
        void Ledger(int pickup, bool nested)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
            if (pickup == 484) client.Devolve();
            else if (pickup == 999) client.Beam(533, .5f, false);
            else client.Beam(pickup, .5f, true);
            Instance = this;
            AIActor actor = Register(Victim);
            HealthHaver health = actor.healthHaver;
            AIActor other = Register(Victim + 1);
            if (nested) actor.duringTransform = delegate {
                other.healthHaver.ApplyDamage(2f, Vector2.zero, "Erasure", CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
            };
            HandleEnemyHit(client.hits[0], manualPeer, remotePlayers[Shooter]);
            if (pickup == 999) LegacyMorph(Victim, pickup);
            byte[] ack = replies[0];
            bool accepted = items.ContainsKey(pickup) || pickup == 484;
            PlayerRunStats player = runStats[Shooter];
            RoomLedgerEntry room = roomLedger["Gallery"];
            double expected = nested ? 2.5 : .5;
            Console.WriteLine("{0} nested={1} ACK={2} remaining={3} player={4} share={5} room={6} kills={7} swaps={8}",
                pickup, nested, BitConverter.ToSingle(ack, 12), BitConverter.ToSingle(ack, 16), player.damageDealt,
                player.rooms[0].damage, room.damage, player.kills, actor.transforms);
            Check(BitConverter.ToSingle(ack, 12) == .5f && BitConverter.ToSingle(ack, 16) == 14.5f, "direct ACK");
            Check(actor.transforms == (accepted ? 1 : 0) && health.IsDead == accepted, "swap and erasure");
            Check(player.kills == actor.transforms && room.kills == player.kills && player.rooms[0].kills == player.kills,
                "death credit must be preserved");
            Check(!accepted || nativeCombatDeathOwners[health] == player.participantId, "death identity");
            Check(devolvingHealth == null && applyingEffectAttributionSlot == -1, "scope exit");
            Check(player.damageDealt == expected && player.rooms[0].damage == expected && room.damage == expected
                && worldUnknownDamage == 0, "erased HP entered damage ledger");
        }
        static void Eligibility()
        {
            List<string> differences = new List<string>();
            foreach (string mode in new[] { "arrow-533", "arrow-569", "host-arrow", "same-name", "first-same-name",
                "boss", "mimic", "immune", "shield-on-damage", "no-room", "not-normal", "dead", "miss" })
            {
                int pickup = mode == "arrow-569" ? 569 : 533;
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin(true);
                GameManager.Instance.PrimaryPlayer.passiveItems.Add((PassiveItem)client.items[pickup]);
                object scope = client.BeginDevolverScope(new Projectile(), true);
                AIActor replica = client.Register(Victim);
                if (mode == "arrow-533" || mode == "arrow-569")
                {
                    replica.ActorName = "Arrowhead";
                    replica.EnemyGuid = Arrow;
                    replica.IsTransmogrified = true;
                }
                client.BeamContact(replica, pickup, .5f, mode != "miss");
                DevolverScopeFinalizer(scope);
                byte[] hit = client.hits[0];
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                AIActor actor = host.Register(Victim);
                bool arrow = replica.IsTransmogrified || mode == "host-arrow";
                actor.IsTransmogrified = arrow || mode == "same-name";
                actor.ActorName = arrow ? "Arrowhead" : "Bullet Man";
                actor.EnemyGuid = Arrow;
                if (mode == "boss") actor.healthHaver.IsBoss = true;
                if (mode == "mimic") actor.IsMimicEnemy = true;
                if (mode == "immune") actor.healthHaver.IsVulnerable = false;
                if (mode == "shield-on-damage") actor.healthHaver.shieldAfterHit = true;
                if (mode == "no-room") actor.ParentRoom = null;
                if (mode == "not-normal") actor.IsNormalEnemy = false;
                if (mode == "dead") actor.healthHaver.hp = 0f;
                Peer peer = host.remotePlayers[Shooter];
                host.HandleEnemyHit(hit, host.manualPeer, peer);
                host.HandleEnemyHit(hit, host.manualPeer, peer);
                bool expected = arrow || mode == "first-same-name";
                Console.WriteLine("{0}: ticket={1} swaps={2} expected={3} ACK={4}", mode, hit.Length, actor.transforms,
                    expected ? 1 : 0, BitConverter.ToSingle(host.replies[0], 12));
                if (actor.transforms != (expected ? 1 : 0) || (expected && actor.replacement.EnemyGuid != Chicken))
                    differences.Add(mode);
                host.CheckReplay(hit);
                Check(actor.healthHaver.directCalls <= 1, "replay in " + mode);
            }
            Check(differences.Count == 0, "host eligibility: " + string.Join(", ", differences.ToArray()));
        }
        static partial void TestHitCallbacks();
        public static void Main()
        {
            TestHitCallbacks();
            new EtgMultiplayerPlugin().Ledger(484, false);
            new EtgMultiplayerPlugin().Ledger(999, false);
            new EtgMultiplayerPlugin().Ledger(533, false);
            new EtgMultiplayerPlugin().Ledger(569, true);
            foreach (string order in new[] { "environment-first", "deferred", "damage-first" })
                foreach (int pickup in new[] { 569, 533 })
                    foreach (bool lethal in new[] { true, false }) Ordering(pickup, lethal, order);
            DeadBeforeDrain();
            MultipleTargets();
            SourceAndWire();
            Eligibility();
            IndependentTickets();
        }
    }
}
