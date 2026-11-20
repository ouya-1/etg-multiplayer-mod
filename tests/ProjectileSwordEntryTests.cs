using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector2
    {
        public static float SqrMagnitude(Vector2 value) { return value.sqrMagnitude; }
    }
    public static partial class Mathf
    {
        public static float DeltaAngle(float current, float target)
        {
            float delta = Repeat(target - current, 360f);
            return delta > 180f ? delta - 360f : delta;
        }
    }
}

public static class SwordVectorBoundary
{
    public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
}
public static class BraveMathCollege
{
    public static float Atan2Degrees(Vector2 value)
    { return (float)(Math.Atan2(value.y, value.x) * 180.0 / Math.PI); }
}
public sealed partial class Projectile
{
    public bool ForcePlayerBlankable;
    public int blankCalls;
    public static implicit operator bool(Projectile value) { return value != null; }
    public bool[] blankArguments;
    public bool completeBlank = true;
    public float ModifiedDamage { get { return baseData.damage; } }
    public void DieInAir(bool suppressInAirEffects = false, bool allowActorSpawns = true,
        bool allowProjectileSpawns = true, bool killedEarly = false)
    {
        blankCalls++;
        blankArguments = new[] { suppressInAirEffects, allowActorSpawns, allowProjectileSpawns, killedEarly };
#if MELEE_BLANK
        if (completeBlank) Die();
#endif
    }
}
public sealed partial class AIActor
{
    public bool IsNormalEnemy = true;
}
public sealed partial class Sprite
{
    public Vector2 WorldCenter = new Vector2(0.5f, 0f);
    public static implicit operator bool(Sprite value) { return value != null; }
#if MELEE_BLANK
    public void PlayEffectOnSprite(GameObject effect, Vector3 offset, bool attached) { }
#endif
}
public sealed partial class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
    public bool CollideWithTileMap;
    public static implicit operator bool(SpeculativeRigidbody value) { return value != null; }
    public void AddCollisionLayerIgnoreOverride(int mask) { }
#if MELEE_BLANK
    public readonly Sprite sprite = new Sprite();
    public readonly GameObject gameObject = new GameObject();
#endif
}
public enum CollisionLayer { HighObstacle, LowObstacle, EnemyCollider, EnemyHitBox }
public static class CollisionMask
{
    public static int LayerToMask(params CollisionLayer[] layers) { return 0; }
}
public sealed class HealthHaver
{
    public static implicit operator bool(HealthHaver value) { return value != null; }
#if MELEE_BLANK
    public void ApplyDamage(float damage, Vector2 direction, string source)
    { throw new InvalidOperationException("Knife enemy damage is outside this fixture."); }
#endif
}
public sealed class MinorBreakable
{
    public SpeculativeRigidbody specRigidbody;
    public Sprite sprite;
    public bool IsBroken;
    public static implicit operator bool(MinorBreakable value) { return value != null; }
    public void Break() { throw new InvalidOperationException("Breakable fixture must remain empty."); }
}
public sealed class MajorBreakable
{
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver;
    public bool IsSecretDoor, IsDestroyed;
    public static implicit operator bool(MajorBreakable value) { return value != null; }
    public void ApplyDamage(float damage, Vector2 direction, bool isSourceEnemy)
    { throw new InvalidOperationException("Breakable fixture must remain empty."); }
}
public sealed class ProjectileModule
{
    public Projectile GetCurrentProjectile() { return new Projectile(); }
}
public partial class Gun
{
    public bool HeroSwordDoesntBlank;
    public float CurrentAngle;
    public GameActor m_owner;
    public Transform m_casingLaunchAttachPoint = new Transform { position = new Vector3(2f, 0f, 0f) };
    public Transform PrimaryHandAttachPoint = new Transform();
    public ProjectileModule DefaultModule = new ProjectileModule();
    public int arcCalls;
    public void Slash(int slashId)
    { HandleHeroSwordSlash(new List<SpeculativeRigidbody>(), Vector2.zero, slashId); }
    private void DealDamageToEnemiesInArc(Vector2 origin, float angle, float radius,
        float damage, float force, List<SpeculativeRigidbody> alreadyHit) { arcCalls++; }
}

#if MELEE_BLANK
namespace UnityEngine
{
    public partial struct Vector3
    {
        public static Vector3 zero { get { return new Vector3(); } }
    }
}
public sealed class CollisionData { }
public sealed class PixelCollider { }
public static class PhysicsEngine { public static bool SkipCollision; }
public partial class KnifeShieldEffect
{
    public float knifeDamage = 5f, remainingHealth = 10f;
    public GameObject deathVFX;
    private bool m_lightknife;
    protected PlayerController m_player;
    protected SpeculativeRigidbody[] m_knives;
    public KnifeShieldEffect(bool light)
    {
        m_lightknife = light;
        m_player = GameManager.Instance.PrimaryPlayer;
        m_knives = new[] { new SpeculativeRigidbody() };
    }
    public SpeculativeRigidbody Knife { get { return m_knives[0]; } }
    public void Contact(Projectile projectile, bool preCollision)
    {
        projectile.specRigidbody.projectile = projectile;
        SpeculativeRigidbody knife = Knife;
        if (preCollision) OnPreCollision(knife, null, projectile.specRigidbody, null);
        HandleCollision(projectile.specRigidbody, knife, null);
    }
}
#endif

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if MELEE_BLANK
        private readonly List<byte[]> contactPackets = new List<byte[]>();
        private readonly List<PeerHandle> contactTargets = new List<PeerHandle>();
        private long worldPacketsDroppedNoSession;
        private void EnsureWireSession() { Setup(wireSessionId != Guid.Empty, "modeled admitted session"); }
        private void SendTo(byte[] packet, PeerHandle target)
        {
            contactPackets.Add((byte[])packet.Clone());
            contactTargets.Add(target);
        }

        private static byte[] ContactPayload(EtgMultiplayerPlugin sender, int index, byte type, uint id)
        {
            byte[] packet = sender.contactPackets[index];
            WireEnvelope envelope;
            string error;
            Setup(EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error), "contact envelope: " + error);
            Require(envelope.WireSessionId == sender.wireSessionId && envelope.SessionEpoch == sender.sessionEpoch
                && envelope.OriginBindingId == sender.binding && envelope.Floor == sender.myFloor,
                "Contact lost its session or floor envelope.");
            byte[] payload = new byte[envelope.InnerLength];
            Array.Copy(packet, envelope.InnerOffset, payload, 0, payload.Length);
            Require(payload[4] == type && BitConverter.ToUInt32(payload, 8) == id, "Contact type or id changed.");
            return payload;
        }

        private static Projectile PrepareMeleePair(Pair pair)
        {
            AdmitSwordRequester(pair);
            Projectile replica = pair.Remote.projectile;
            pair.client.WatchProjectile(replica);
            Require(pair.client.localProjectileContacts.Count == 0, "Fixture introduced a prior player collision.");
            return replica;
        }

        private static void RequireBlankArguments(Projectile projectile, bool killedEarly)
        {
            Require(projectile.blankCalls == 1 && projectile.blankArguments != null
                && !projectile.blankArguments[0] && projectile.blankArguments[1]
                && projectile.blankArguments[2] && projectile.blankArguments[3] == killedEarly,
                "Native blank arguments or call count changed.");
        }

        private static void RequireMeleeRequest(Pair pair, Projectile replica, string failure)
        {
            Require(!pair.client.remoteProjectileIds.ContainsKey(replica)
                && !pair.client.remoteProjectiles.ContainsKey(pair.id)
                && pair.client.removedProjectileIds.Contains(pair.id), "Native destruction did not retire the client mapping.");
            Require(pair.client.pendingProjectileContacts.Count == 1 && pair.client.contactPackets.Count == 1, failure);
            ContactPayload(pair.client, 0, MsgProjectileContact, pair.id);
            Require(pair.client.contactTargets[0].Equals(pair.client.manualPeer), "Contact was not sent to the host.");
            Require(pair.host.hostProjectiles.ContainsKey(pair.id), "Host retired before receiving a contact.");
            Require(pair.clientChannel.OutboxCount == 0, "Blank incorrectly sent a reflection request.");
        }

        private static void RunMeleeBlankCases()
        {
            Harmony harmony = new Harmony("etgm.tests.melee-blank-1324");
            try
            {
                MethodInfo install = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin), "InstallMeleeBlankHooks");
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Gun), "HandleHeroSwordSlash"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionTailTranspiler"));
                if (install != null) install.Invoke(new EtgMultiplayerPlugin(), new object[] { harmony });
                foreach (int pickupId in new[] { 417, 813 })
                {
                    Case("melee-blank-" + pickupId, delegate {
                        Pair pair = new Pair();
                        Projectile replica = PrepareMeleePair(pair);
                        SlashReplica(pair, false, 60);
                        RequireBlankArguments(replica, true);
                        RequireMeleeRequest(pair, replica, "Sword blank retired locally without one contact request.");
                    });
                }
                Case("melee-retry-ack", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    SlashReplica(pair, false, 61);
                    RequireMeleeRequest(pair, replica, "Sword blank did not enter the retry queue.");
                    Time.unscaledTime = 10.14f;
                    pair.client.TickMeleeContactRetry();
                    Require(pair.client.contactPackets.Count == 1, "Contact retried before its deadline.");
                    Time.unscaledTime = 10.16f;
                    pair.client.TickMeleeContactRetry();
                    Require(pair.client.contactPackets.Count == 2, "Lost contact was not retried.");
                    Instance = pair.host;
                    pair.host.HandleProjectileContact(ContactPayload(pair.client, 1, MsgProjectileContact, pair.id), pair.peer.handle);
                    RequireBlankArguments(pair.projectile, false);
                    Require(!pair.host.hostProjectiles.ContainsKey(pair.id)
                        && !pair.host.hostProjectileIds.ContainsKey(pair.projectile)
                        && pair.host.projectileContactsAccepted == 1, "Host did not retire on the contact.");
                    int removals = pair.host.worldPackets.FindAll(packet => packet[4] == MsgProjectileRemove).Count;
                    Require(removals == 1, "Host did not emit one removal.");
                    Time.unscaledTime = 10.32f;
                    pair.client.TickMeleeContactRetry();
                    Require(pair.client.contactPackets.Count == 3, "Lost ACK did not cause a retry.");
                    pair.host.HandleProjectileContact(ContactPayload(pair.client, 2, MsgProjectileContact, pair.id), pair.peer.handle);
                    RequireBlankArguments(pair.projectile, false);
                    Require(pair.host.projectileContactsAccepted == 1 && pair.host.contactPackets.Count == 2
                        && pair.host.worldPackets.FindAll(packet => packet[4] == MsgProjectileRemove).Count == removals,
                        "Duplicate contact repeated host retirement or lost its ACK.");
                    byte[] ack = ContactPayload(pair.host, 1, MsgProjectileContactAck, pair.id);
                    Require(pair.host.contactTargets[1].Equals(pair.peer.handle), "ACK went to another peer.");
                    pair.client.HandleMeleeContactAck(ack);
                    pair.client.HandleMeleeContactAck(ack);
                    Time.unscaledTime = 11f;
                    pair.client.TickMeleeContactRetry();
                    Require(pair.client.pendingProjectileContacts.Count == 0 && pair.client.contactPackets.Count == 3,
                        "Acknowledged contact kept retrying.");
                });
                Case("melee-prior-contact-deduplicated", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    pair.client.localProjectileContacts.Add(pair.id);
                    SlashReplica(pair, false, 62);
                    RequireMeleeRequest(pair, replica, "Prior contact duplicated the blank request.");
                    Require(pair.client.localProjectileContacts.Count == 0, "Prior contact was not consumed.");
                });
                Case("melee-live-mapping-no-contact", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    replica.completeBlank = false;
                    SlashReplica(pair, false, 63);
                    RequireBlankArguments(replica, true);
                    Require(pair.client.remoteProjectileIds.ContainsKey(replica) && pair.client.contactPackets.Count == 0,
                        "A surviving mapping produced a contact.");
                });
                Case("melee-local-host-offline", delegate {
                    foreach (bool knife in new[] { false, true })
                    {
                        for (int mode = 0; mode < 4; mode++)
                        {
                            Pair pair = new Pair();
                            Projectile projectile = mode == 0 ? pair.projectile : new Projectile { Owner = new AIActor() };
                            Instance = mode == 0 ? pair.host : mode == 1 ? pair.client
                                : mode == 2 ? new EtgMultiplayerPlugin { hosting = false, sessionStarted = false } : null;
                            if (knife) new KnifeShieldEffect(false).Contact(projectile, true);
                            else
                            {
                                StaticReferenceManager.ProjectileObjects.Clear();
                                StaticReferenceManager.ProjectileObjects.Add(projectile);
                                Gun gun = new Gun();
                                gun.Slash(64);
                                Require(gun.arcCalls == 1, "Local or host slash repeated its arc.");
                            }
                            RequireBlankArguments(projectile, !knife);
                            Require(pair.client.contactPackets.Count == 0 && pair.host.contactPackets.Count == 0,
                                "Local or host blank sent a client contact.");
                            if (mode == 0) Require(!pair.host.hostProjectiles.ContainsKey(pair.id), "Host native death did not retire.");
                        }
                    }
                });
                Case("melee-574-reflection-only", delegate {
                    Pair pair = new Pair(0, true);
                    Projectile replica = PrepareMeleePair(pair);
                    pair.client.ApplyProjectileVisual(pair.Remote);
                    harmony.Patch(AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "ReflectBullet"),
                        prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SwordReflectBoundary"));
                    SlashReplica(pair, true, 65);
                    Require(replica.blankCalls == 0 && pair.client.contactPackets.Count == 0,
                        "574 reflection entered blank retirement.");
                    AssertSwordRequest(pair, "574 lost its reflection request alongside blank patch.");
                    harmony.Unpatch(AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "ReflectBullet"),
                        HarmonyPatchType.Prefix, harmony.Id);
                });
                Case("knife-ordinary-clear", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    KnifeShieldEffect knife = new KnifeShieldEffect(false);
                    knife.Contact(replica, true);
                    RequireBlankArguments(replica, false);
                    RequireMeleeRequest(pair, replica, "Knife blank retired locally without one contact request.");
                    Require(knife.remainingHealth == 9f && knife.Knife != null, "Knife damage consumption changed.");
                });
                Case("knife-light-no-blank", delegate {
                    Pair pair = new Pair();
                    Projectile replica = PrepareMeleePair(pair);
                    KnifeShieldEffect knife = new KnifeShieldEffect(true);
                    knife.Contact(replica, false);
                    Require(replica.blankCalls == 0 && pair.client.contactPackets.Count == 0
                        && knife.remainingHealth == 9f, "Lightknife trigger entered blank retirement.");
                    knife.Contact(replica, true);
                    Require(replica.calls == 1 && replica.receivedRetarget && replica.receivedMinimum == 10f
                        && replica.Owner == GameManager.Instance.PrimaryPlayer && knife.Knife == null,
                        "Native Lightknife reflection or knife destruction changed.");
                    Require(replica.blankCalls == 0 && pair.client.contactPackets.Count == 0,
                        "Lightknife reflection sent a blank contact.");
                });
                Case("knife-live-and-player-no-contact", delegate {
                    foreach (bool playerOwned in new[] { false, true })
                    {
                        Pair pair = new Pair();
                        Projectile replica = PrepareMeleePair(pair);
                        replica.completeBlank = false;
                        if (playerOwned) replica.Owner = GameManager.Instance.PrimaryPlayer;
                        new KnifeShieldEffect(false).Contact(replica, false);
                        Require(replica.blankCalls == (playerOwned ? 0 : 1)
                            && pair.client.remoteProjectileIds.ContainsKey(replica) && pair.client.contactPackets.Count == 0,
                            "Knife reported a surviving or player-owned projectile.");
                    }
                });
            }
            finally { harmony.UnpatchSelf(); }
        }
#endif
        private sealed class PreparedHideState { internal bool projectileEnabled = true; }
        private readonly Dictionary<uint, PreparedHideState> preparedHideStates =
            new Dictionary<uint, PreparedHideState>();
        private double BirthGroupNowMs() { return Time.unscaledTime * 1000.0; }
        private void RestorePreparedHideColliders(PreparedHideState hide) { }
        private void RestorePreparedHideRenderers(PreparedHideState hide) { }
        private void StartRemoteProjectilePresentation(Projectile projectile) { }
        private void PerfDangerSpawn(double milliseconds) { }
        private void PerfRemoteProjectileSpawn() { }

        public static bool SwordReflectBoundary(Projectile __0, bool __1, GameActor __2,
            float __3, float __4, float __5, float __6)
        {
            Instance.ForwardClientReflectionRequest(__0, __2, __1, __3, __4, __5, __6);
            return false;
        }

        private static void AdmitSwordRequester(Pair pair)
        {
            Instance = pair.client;
            Peer connection = new Peer { handle = new PeerHandle { id = 500 },
                participantId = pair.host.participantId, incarnationId = pair.host.incarnation,
                originBinding = pair.host.binding, connectionGeneration = 1, assignedSlot = 0,
                loadedFloor = 1, contentVerified = true };
            pair.client.manualPeer = connection.handle;
            pair.client.peers.Add(connection.handle, connection);
            pair.client.remotePlayers.Add(0, connection);
            Setup(pair.client.EnsureProjectileReflectionTransport(), "client transport scope");
            ReflectionTransportPeer peer = pair.client.GetReflectionTransportPeer(connection.handle);
            Setup(peer != null, "client modeled admission");
            peer.delivery = pair.clientChannel;
            peer.ready = true;
            pair.Remote.reflectionLeaseChannel = pair.clientChannel;
            pair.Remote.reflectionLeaseProjectile = pair.Remote.projectile;
            pair.Remote.reflectionLease = new ProjectileReflectionLeaseLookup(pair.id, 1,
                ProjectileReflectionLeaseStatus.Available, pair.reflection.authority.CurrentLease,
                pair.reflection.local);
            pair.Remote.projectile.Owner = pair.projectile.Owner;
            StaticReferenceManager.ProjectileObjects.Clear();
            StaticReferenceManager.ProjectileObjects.Add(pair.Remote.projectile);
        }

        private static Gun SlashReplica(Pair pair, bool doesntBlank, int slashId)
        {
            Instance = pair.client;
            Projectile replica = pair.Remote.projectile;
            pair.client.nativeReflectionCaller = new NativeReflectionCallerScope {
                plugin = pair.client, lifetime = pair.client.projectileReflectionLifetime,
                session = pair.client.wireSessionId, epoch = pair.client.sessionEpoch,
                incarnation = pair.client.incarnation, branch = pair.client.branch,
                binding = pair.client.binding, floor = pair.client.myFloor,
                clientDeferred = true, immediate = true };
            Gun gun = new Gun { HeroSwordDoesntBlank = doesntBlank, m_owner = GameManager.Instance.PrimaryPlayer };
            try { gun.Slash(slashId); }
            finally { pair.client.nativeReflectionCaller = null; }
            Require(gun.arcCalls == 1, "Sword shared arc did not run exactly once.");
            Require(replica.calls == 0, "Unauthorized reflection body ran locally.");
            return gun;
        }

        private static void AssertSwordRequest(Pair pair, string message)
        {
            Require(pair.client.clientReflectionForwarded == 1
                && pair.client.clientReflectionPending.Count == 1 && pair.clientChannel.OutboxCount == 1, message);
            Require(pair.Remote.projectile.LastReflectedSlashId == 0, "Denied sword wrote its native slash tail.");
            Transfer(pair.clientChannel, pair.peer.delivery);
            Instance = pair.host;
            ReflectionTransportInbound inbound;
            Setup(pair.host.PeekProjectileReflectionMessage(pair.peer.handle, out inbound), "sword request decode");
            Require(inbound.message.Kind == ProjectileReflectionMessageKind.Request
                && inbound.message.Request.ExpectedLease.Equals(pair.reflection.authority.CurrentLease),
                "Sword request lost its host projectile lease.");
            ProjectileReflectionInvocation invocation;
            Setup(ProjectileReflectionObservationCodec.TryReadInvocation(inbound.message.Invocation,
                inbound.message.Request.ExpectedLease, out invocation), "sword invocation decode");
            Require(invocation.Retarget && invocation.MinimumSpeed == 2f
                && invocation.NewOwner.Player.Equals(pair.peer.delivery.Route.Remote),
                "Sword request lost native owner or arguments.");
            Setup(pair.host.ConsumeProjectileReflectionMessage(inbound), "sword request consume");
        }

        public static int RunProjectileSwordEntryTests()
        {
            RunReflectionPauseRetirementTests();
            Harmony harmony = new Harmony("etgm.tests.sword-entry-1061");
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "ReflectBullet"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SwordReflectBoundary"));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(Gun), "HandleHeroSwordSlash"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileReflectionTailTranspiler"));
                Case("sword-default-false", delegate {
                    Pair pair = new Pair();
                    Require(!new Projectile().IsReflectedBySword, "Bare projectile default must be false.");
                    pair.client.ApplyProjectileVisual(pair.Remote);
                    AdmitSwordRequester(pair);
                    SlashReplica(pair, true, 41);
                    Require(pair.clientChannel.OutboxCount == 0 && pair.client.clientReflectionPending.Count == 0
                        && pair.Remote.projectile.blankCalls == 0, "False eligibility entered reflection or blank.");
                });
                Case("sword-sample-true", delegate {
                    Pair pair = new Pair(0, true);
                    Require((pair.host.worldPackets[0][ProjectileHeaderSize + 7] & 0x40) != 0,
                        "Live sword eligibility was not encoded.");
                });
                Case("sword-decode-true", delegate {
                    Pair pair = new Pair();
                    byte[] packet = (byte[])pair.host.worldPackets[0].Clone();
                    ProjectileWire.WriteUInt32(packet, 8, pair.Remote.sequence + 1);
                    packet[ProjectileHeaderSize + 7] |= 0x40;
                    pair.client.HandleProjectileSnapshot(packet);
                    Require((pair.Remote.flags & 0x40) != 0, "Valid sword eligibility record was rejected.");
                });
                Case("sword-fresh-true-request", delegate {
                    Pair pair = new Pair(0, true);
                    pair.client.ApplyProjectileVisual(pair.Remote);
                    AdmitSwordRequester(pair);
                    SlashReplica(pair, true, 42);
                    AssertSwordRequest(pair, "Fresh true sample did not reach the sword Request entry.");
                });
                Case("sword-ordinary-first-next-sample", delegate {
                    Pair pair = new Pair();
                    byte[] firstPacket = pair.host.worldPackets[0];
                    pair.projectile.IsReflectedBySword = true;
                    pair.client.ApplyProjectileVisual(pair.Remote);
                    AdmitSwordRequester(pair);
                    SlashReplica(pair, true, 43);
                    Require((firstPacket[ProjectileHeaderSize + 7] & 0x40) == 0
                        && !pair.Remote.projectile.IsReflectedBySword && pair.clientChannel.OutboxCount == 0,
                        "Live assignment rewrote the captured ordinary sample.");
                    pair.Tick(10.05f, true);
                    SlashReplica(pair, true, 44);
                    AssertSwordRequest(pair, "Later true sample did not reach the sword Request entry.");
                });
                Case("sword-apply-before-sprite", delegate {
                    Pair pair = new Pair();
                    pair.Remote.flags |= 0x40;
                    pair.Remote.projectile.sprite = null;
                    pair.client.ApplyProjectileVisual(pair.Remote);
                    Require(pair.Remote.projectile.IsReflectedBySword, "Sprite-less Apply lost sword eligibility.");
                });
                Case("sword-pool-reuse-false", delegate {
                    Pair pair = new Pair();
                    pair.Remote.projectile.IsReflectedBySword = true;
                    pair.Remote.projectile.sprite = null;
                    pair.client.ApplyProjectileVisual(pair.Remote);
                    Require(!pair.Remote.projectile.IsReflectedBySword, "False sample did not clear reused eligibility.");
                });
                Case("sword-prepared-latest-commit", delegate {
                    Pair pair = new Pair();
                    NetworkProjectile state = pair.Remote;
                    pair.client.remoteProjectiles.Remove(pair.id);
                    pair.client.remoteProjectileIds.Remove(state.projectile);
                    pair.client.preparedProjectiles.Add(pair.id, state);
                    pair.client.preparedProjectileIds.Add(state.projectile, pair.id);
                    pair.client.preparedHideStates.Add(pair.id, new PreparedHideState());
                    state.projectile.enabled = false;
                    byte[] packet = (byte[])pair.host.worldPackets[0].Clone();
                    ProjectileWire.WriteUInt32(packet, 8, state.sequence + 1);
                    packet[ProjectileHeaderSize + 7] |= 0x40;
                    pair.client.HandleProjectileSnapshot(packet);
                    Require(!state.projectile.IsReflectedBySword
                        && !pair.client.remoteProjectiles.ContainsKey(pair.id), "Prepared sample escaped before commit.");
                    Setup(pair.client.CommitPreparedGroupMember(state, Time.unscaledTime), "actual prepared commit");
                    Require(state.projectile.IsReflectedBySword, "Prepared commit did not apply latest eligibility.");
                    AdmitSwordRequester(pair);
                    SlashReplica(pair, true, 45);
                    AssertSwordRequest(pair, "Committed true sample did not reach the sword Request entry.");
                });
                Case("sword-snapshot-keeps-bit", delegate {
                    Pair pair = new Pair();
                    pair.Remote.flags |= 0x40;
                    NativeReflectionSnapshot frame = pair.host.CaptureNativeReflection(pair.reflection);
                    Setup(frame != null && frame.encoded != null, "reflection observation");
                    ProjectileReflectionReplicaState snapshot = ProjectileReflectionReplicaState.Create(
                        pair.reflection.authority.CurrentLease, pair.reflection.local,
                        pair.Remote.sequence + 1, frame.encoded);
                    Setup(snapshot != null && pair.client.ApplyProjectileReflectionSnapshot(snapshot,
                        pair.clientChannel.Route), "reflection snapshot apply");
                    Require((pair.Remote.flags & 0x40) != 0, "Reflection snapshot cleared world sword eligibility.");
                    Require(pair.Remote.projectile.IsReflectedBySword, "Reflection snapshot did not restore sword eligibility.");
                });
                foreach (int pickupId in new[] { 417, 813 })
                {
                    Case("sword-blank-" + pickupId, delegate {
                        foreach (bool eligible in new[] { false, true })
                        {
                            Pair pair = new Pair();
                            pair.Remote.projectile.IsReflectedBySword = eligible;
                            AdmitSwordRequester(pair);
                            SlashReplica(pair, false, 46);
                            Require(pair.Remote.projectile.blankCalls == 1 && pair.clientChannel.OutboxCount == 0,
                                "Blank sword entered reflection or lost its blank branch.");
                        }
                    });
                }
                Case("sword-native-selector-controls", delegate {
                    for (int variant = 0; variant < 5; variant++)
                    {
                        Pair pair = new Pair();
                        AdmitSwordRequester(pair);
                        Projectile projectile = pair.Remote.projectile;
                        projectile.IsReflectedBySword = true;
                        switch (variant)
                        {
                            case 0: projectile.Owner = GameManager.Instance.PrimaryPlayer; break;
                            case 1: ((AIActor)projectile.Owner).IsNormalEnemy = false; break;
                            case 2: projectile.LastReflectedSlashId = 47; break;
                            case 3: projectile.sprite.WorldCenter = new Vector2(20f, 0f); break;
                            case 4: projectile.sprite.WorldCenter = new Vector2(0f, 1f); break;
                        }
                        SlashReplica(pair, true, 47);
                        Require(pair.clientChannel.OutboxCount == 0, "Native sword selector admitted an excluded projectile.");
                    }
                });
            }
            finally { harmony.UnpatchSelf(); }
#if MELEE_BLANK
            RunMeleeBlankCases();
#endif
            Console.WriteLine("SWORD_ENTRY cases=" + cases + " failures=" + failures + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class ProjectileSwordEntryTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunProjectileSwordEntryTests(); }
}
