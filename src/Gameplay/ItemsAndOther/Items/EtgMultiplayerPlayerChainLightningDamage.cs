using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : ReflectionTransportFlow.IPort<EtgMultiplayerPlugin.ReflectionTransportPeer>
    {
        private const byte EnemyHitNativePlayerChainLightning = 8;

        private void InstallPlayerChainLightningDamageHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(ChainLightningModifier), "ApplyLinearDamage"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerChainLightningDamageTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PlayerChainLightningDamageTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            FieldInfo damagesPlayers = AccessTools.Field(typeof(ChainLightningModifier), "DamagesPlayers");
            MethodInfo engaged = AccessTools.PropertyGetter(typeof(AIActor), "HasBeenEngaged");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo readEngaged = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerChainLightningEnemyEngaged");
            MethodInfo applyDamage = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPlayerChainLightningDamage");
            bool enemyBranch = true;
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, damagesPlayers))
                    enemyBranch = false;
                MethodInfo replacement = enemyBranch && instruction.Calls(engaged) ? readEngaged
                    : enemyBranch && instruction.Calls(damage) ? applyDamage : null;
                if (replacement == null)
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
        }

        public static bool PlayerChainLightningEnemyEngaged(AIActor actor, ChainLightningModifier modifier)
        {
            EtgMultiplayerPlugin plugin = Instance;
            Projectile projectile = modifier.projectile;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer)
                for (Transform owner = actor.transform; owner != null; owner = owner.parent)
                {
                    NetworkEnemyReplica replica = owner.GetComponent<NetworkEnemyReplica>();
                    if (replica != null) return replica.engaged;
                }
            return actor.HasBeenEngaged;
        }

        public static void ApplyPlayerChainLightningDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps,
            ChainLightningModifier modifier)
        {
            EtgMultiplayerPlugin plugin = Instance;
            Projectile projectile = modifier.projectile;
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerChainLightning, ref observation)) return;
            if (plugin != null && plugin.hosting && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer)
            {
                int previous = plugin.BeginEffectAttributionScope(0);
                try
                {
                    health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                        ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
                }
                finally { plugin.EndEffectAttributionScope(previous); }
                return;
            }
            health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
        }

        private sealed class ReflectionTransportScope : ReflectionTransportFlow.ScopeState { }
        private sealed class ReflectionTransportTickBudget : ReflectionTransportFlow.TickBudget { }

        // Keep the exact private peer type and send entry used by native diagnostics.
        private sealed class ReflectionTransportPeer : ReflectionTransportFlow.PeerState
        {
            internal ReflectionTransportScope scope;
            internal override ReflectionTransportFlow.ScopeState Scope { get { return scope; } }
            internal Peer connection, identity;
            internal readonly Dictionary<uint, PendingReflectionLeaseQuery> leaseQueries =
                new Dictionary<uint, PendingReflectionLeaseQuery>();
            internal override void ClearLeaseQueries() { leaseQueries.Clear(); }
        }

        private sealed class ReflectionTransportInbound : ReflectionTransportFlow.Inbound<ReflectionTransportPeer> { }
        private sealed class ReflectionTransportTick : ReflectionTransportFlow.TickPeers<ReflectionTransportPeer> { }

        private readonly Dictionary<PeerHandle, ReflectionTransportPeer> reflectionTransportPeers =
            new Dictionary<PeerHandle, ReflectionTransportPeer>();
        private readonly Stack<ReflectionTransportTick> reflectionTransportTicks = new Stack<ReflectionTransportTick>();
        private readonly List<ReflectionTransportTickBudget> reflectionTransportBudgetPool = new List<ReflectionTransportTickBudget>();
        private ReflectionTransportScope reflectionTransportScope;
        private ulong reflectionTransportNextClient, reflectionTransportNextHost;
        private bool reflectionTransportBusy, reflectionTransportGrantDispatch;
        private Dictionary<PeerHandle, ReflectionTransportTickBudget> reflectionTransportTickBudgets;
        private long reflectionTransportRejected, reflectionTransportRetired;

        partial void ReleaseLeaseChannel(ReflectionTransportPeer peer, ProjectileReflectionMessageDelivery channel);

        // Native authority hooks run before lease lookup; retries belong to the root tick.
        private Func<ReflectionTransportPeer, ProjectileReflectionMessage, bool>
            inboundProjectileReflectionAuthority;
        private Func<ReflectionTransportPeer, ProjectileReflectionMessage, bool>
            inboundProjectileReflectionGrant;
        private Action<ReflectionTransportPeer, float> retryProjectileReflectionReports;
        private Action<ReflectionTransportPeer> retryProjectileReflectionGrants;

        private void CloseReflectionTransportPeer(ReflectionTransportPeer peer)
        {
            ReflectionTransportFlow.ClosePeer(this, peer);
        }

        private void ClearProjectileReflectionTransport()
        {
            ReflectionTransportFlow.Clear(this);
        }

        private bool ReflectionTransportScopeCurrent(ReflectionTransportScope scope)
        {
            int floor = IsClient ? myFloor : hostFloorCounter;
            return scope != null && ReferenceEquals(Instance, this) && sessionStarted && TransportReady
                && !localSessionLeftNatively
                && !gameOverRequested && !settlementFinalized && (IsClient || hosting)
                && !ClientRecoveryBlocked && recoveryReadiness.AllowGameplayRequest()
                && IsFinite(Time.unscaledTime) && floor > 0 && floor <= ushort.MaxValue
                && scope.client == IsClient && scope.floor == floor && scope.epoch == sessionEpoch
                && sessionEpoch != 0 && scope.session == wireSessionId && wireSessionId != Guid.Empty
                && scope.participant == participantId && scope.binding != 0 && scope.binding == LocalOriginBinding()
                && scope.slot == (IsClient ? mySlot : 0) && scope.slot >= 0 && scope.slot <= MaxPeers
                && (!IsClient || scope.slot > 0)
                && ReferenceEquals(scope.lifetime, projectileReflectionLifetime)
                && (IsClient || (scope.branch == CurrentBranchId() && scope.authority == EnsureLocalIncarnation()));
        }

        private bool EnsureProjectileReflectionTransport()
        {
            return ReflectionTransportFlow.EnsureScope(this);
        }

        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer peer)
        {
            return ReflectionTransportFlow.Current(this, peer);
        }

        private ReflectionTransportPeer GetReflectionTransportPeer(PeerHandle handle)
        {
            return ReflectionTransportFlow.GetPeer(this, handle);
        }

        private bool SendReflectionTransportPacket(ReflectionTransportPeer peer, byte[] packet)
        {
            if (packet == null || !ReflectionTransportPeerCurrent(peer)) return false;
            SendResult result = TrySendWorldPacketToPeer(packet, peer.handle);
            return result == SendResult.Sent && ReflectionTransportPeerCurrent(peer);
        }

        private static bool ReflectionTransportDue(float now, float last, float interval)
        {
            return ReflectionTransportFlow.Due(now, last, interval);
        }

        private void SendReflectionTransportOffer(ReflectionTransportPeer peer)
        {
            ReflectionTransportFlow.SendOffer(this, peer);
        }

        private void TickProjectileReflectionTransport()
        {
            ReflectionTransportFlow.Tick(this, ref reflectionTransportBusy, ref reflectionTransportGrantDispatch,
                reflectionTransportTicks, reflectionTransportBudgetPool, ref reflectionTransportTickBudgets);
        }

        private void HandleProjectileReflectionTransport(byte[] packet, PeerHandle source)
        {
            ReflectionTransportFlow.Receive(this, packet, source);
        }

        private bool QueueProjectileReflectionMessage(PeerHandle target, ProjectileReflectionMessage message)
        {
            return ReflectionTransportFlow.Queue(this, target, message);
        }

        private int FlushReflectionTransportBatch(PeerHandle target, int maxAttempts = 4)
        {
            return ReflectionTransportFlow.Flush(this, target, maxAttempts);
        }

        private bool PeekProjectileReflectionMessage(PeerHandle source, out ReflectionTransportInbound inbound)
        {
            return ReflectionTransportFlow.Peek(this, source, out inbound);
        }

        private bool ConsumeProjectileReflectionMessage(ReflectionTransportInbound inbound)
        {
            return ReflectionTransportFlow.Consume(this, inbound);
        }

        private bool HandleInboundProjectileReflection(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message == null) return false;
            if (inboundProjectileReflectionAuthority != null
                && inboundProjectileReflectionAuthority(peer, message)) return true;
            if (inboundProjectileReflectionGrant != null
                && inboundProjectileReflectionGrant(peer, message)) return true;
            return HandleProjectileReflectionLeaseLookup(peer, message);
        }

        private static readonly Func<float> reflectionTransportClock = delegate { return Time.unscaledTime; };

        internal static bool ArbitrateProjectileReflectionRequest(ProjectileReflectionHandoff authority,
            ProjectileReflectionEndpoint endpoint, ProjectileReflectionRequest request,
            ProjectileReflectionParticipant requester, Func<uint> captureStoppedState, bool callerPending,
            out ProjectileReflectionGrant grant)
        {
            return ReflectionTransportFlow.Arbitrate(reflectionTransportClock, authority, endpoint, request, requester,
                captureStoppedState, callerPending, out grant);
        }

        Dictionary<PeerHandle, ReflectionTransportPeer> ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Peers
        { get { return reflectionTransportPeers; } }
        ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Scope
        {
            get { return reflectionTransportScope; }
            set { reflectionTransportScope = (ReflectionTransportScope)value; }
        }
        ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextClient
        {
            get { return reflectionTransportNextClient; }
            set { reflectionTransportNextClient = value; }
        }
        ulong ReflectionTransportFlow.IPort<ReflectionTransportPeer>.NextHost
        {
            get { return reflectionTransportNextHost; }
            set { reflectionTransportNextHost = value; }
        }
        bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Client { get { return IsClient; } }
        PeerHandle ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ManualPeer { get { return manualPeer; } }
        uint ReflectionTransportFlow.IPort<ReflectionTransportPeer>.EnvelopeBinding { get { return currentEnvelopeBinding; } }
        float ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Now { get { return Time.unscaledTime; } }
        int ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Frame { get { return Time.frameCount; } }

        bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ScopeCurrent(ReflectionTransportFlow.ScopeState scope)
        {
            return ReflectionTransportScopeCurrent((ReflectionTransportScope)scope);
        }

        ReflectionTransportFlow.ScopeState ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CaptureScope()
        {
            return new ReflectionTransportScope {
                lifetime = projectileReflectionLifetime, client = IsClient, session = wireSessionId,
                participant = participantId, epoch = sessionEpoch, binding = LocalOriginBinding(),
                floor = IsClient ? myFloor : hostFloorCounter, slot = IsClient ? mySlot : 0,
                branch = IsClient ? Guid.Empty : CurrentBranchId(),
                authority = IsClient ? Guid.Empty : EnsureLocalIncarnation()
            };
        }

        bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.IdentityCurrent(ReflectionTransportPeer peer)
        {
            Peer current, identity;
            if (!peers.TryGetValue(peer.handle, out current) || !ReferenceEquals(current, peer.connection)
                || !current.handle.Equals(peer.handle) || current.assignedSlot != peer.slot
                || current.participantId != peer.participant || current.originBinding != peer.binding
                || current.connectionGeneration != peer.generation || current.incarnationId != peer.incarnation
                || current.lastRx >= PeerTimeout || current.recoveryRequired || current.transportRecoveryPending)
                return false;
            if (!IsClient)
                return peer.slot > 0 && peer.slot <= MaxPeers && peer.binding != 0
                    && peer.incarnation != Guid.Empty && current.contentVerified
                    && current.loadedFloor == peer.scope.floor && ReferenceEquals(FindPeerBySlot(peer.slot), current);
            return peer.slot == 0 && peer.handle.Equals(manualPeer)
                && remotePlayers.TryGetValue(0, out identity) && ReferenceEquals(identity, peer.identity)
                && identity.handle.Equals(peer.handle) && identity.assignedSlot == 0
                && identity.participantId == peer.identityParticipant && identity.originBinding == peer.identityBinding
                && peer.identityBinding != 0 && RemoteIdentityAdmitted(0, peer.identityBinding, identity);
        }

        ReflectionTransportPeer ReflectionTransportFlow.IPort<ReflectionTransportPeer>.CapturePeer(PeerHandle handle)
        {
            Peer connection, identity = null;
            if (reflectionTransportScope == null || !peers.TryGetValue(handle, out connection) || connection == null
                || reflectionTransportPeers.Count >= MaxPeers
                || (IsClient && (!handle.Equals(manualPeer) || !remotePlayers.TryGetValue(0, out identity)))) return null;
            return new ReflectionTransportPeer {
                scope = reflectionTransportScope, connection = connection, identity = identity, handle = handle,
                participant = connection.participantId, incarnation = connection.incarnationId,
                binding = connection.originBinding, generation = connection.connectionGeneration,
                slot = connection.assignedSlot, identityBinding = identity == null ? 0 : identity.originBinding,
                identityParticipant = identity == null ? Guid.Empty : identity.participantId
            };
        }

        bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Send(ReflectionTransportPeer peer, byte[] packet)
        {
            return SendReflectionTransportPacket(peer, packet);
        }

        void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Release(ReflectionTransportPeer peer, ProjectileReflectionMessageDelivery channel)
        {
            ReleaseLeaseChannel(peer, channel);
        }

        void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Retired() { reflectionTransportRetired++; }
        void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Rejected() { reflectionTransportRejected++; }
        bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.HasConsumer
        { get { return inboundProjectileReflectionAuthority != null || inboundProjectileReflectionGrant != null; } }

        void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.ApplyPending(ReflectionTransportPeer peer)
        {
            ApplyPendingProjectileReflectionSnapshots(peer);
        }

        bool ReflectionTransportFlow.IPort<ReflectionTransportPeer>.Dispatch(ReflectionTransportPeer peer, ProjectileReflectionMessage message)
        {
            return message.Kind == ProjectileReflectionMessageKind.Snapshot
                ? HandleProjectileReflectionSnapshot(peer, message.Snapshot)
                : HandleInboundProjectileReflection(peer, message);
        }

        void ReflectionTransportFlow.IPort<ReflectionTransportPeer>.RetryAndPublish(ReflectionTransportPeer peer, float now,
            ProjectileReflectionMessageDelivery channel)
        {
            if (retryProjectileReflectionGrants != null) retryProjectileReflectionGrants(peer);
            QueueProjectileReflectionLeaseQueries(peer, now);
            if (retryProjectileReflectionReports != null) retryProjectileReflectionReports(peer, now);
            PublishProjectileReflectionSnapshots(channel, peer.publishedReflections);
        }
    }
}
