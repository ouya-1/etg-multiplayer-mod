using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PlayerShotProductionCapacity = 4096;
        private const int PlayerShotLocalCapacity = 1024;
        private const int PlayerShotCaptureBudget = 128;
        private const int PlayerShotProductionScanBudget = 256;
        private const int PlayerShotSendBudget = 12;
        private const float PlayerShotQueuedPoseLifetime = 0.75f;
        private const float PlayerShotEndRepeatWindow = 1f;

        private sealed class PlayerShotProductionContext
        {
            public object lifetime;
            public Guid session, participant, hostParticipant, hostTransportParticipant;
            public uint epoch, binding, hostBinding, hostGeneration, hostTransportBinding;
            public int floor, slot;
            public bool client, hosting;
            public PlayerController player;
            public Peer host, hostIdentity;
            public PeerHandle hostHandle;
        }

        private sealed class PlayerShotProductionTarget
        {
            public Peer peer, identity;
            public PeerHandle handle;
            public Guid participant, identityParticipant;
            public int slot;
            public uint binding, generation, identityBinding;
            public bool retired, birthSent, endSent;
            public uint sentVersion;
            public float nextFrameAt, nextEndAt, firstEndAt;
        }

        private sealed class PlayerShotProductionEntry
        {
            public ulong key;
            public PlayerShotProductionContext context;
            public PlayerShotOwnerLease owner;
            public PlayerShotProductionTarget origin;
            public PlayerShot local;
            public byte[] header, record;
            public uint id, version;
            // #246：本条目姿态的源采样时刻（Time.unscaledTime ms，与位置读取同 tick）。终值姿态沿用
            // 最后采样时刻（不重打）；同 sampleMillis 的条目才允许同包（Flush 分组）。
            public uint sampleMillis;
            public int slot;
            public float observedAt, replayUntil;
            public bool ended;
            public LinkedListNode<PlayerShotProductionEntry> node;
            public readonly List<PlayerShotProductionTarget> targets = new List<PlayerShotProductionTarget>();
        }

        private sealed class PlayerShotCaptureCandidate
        {
            public Projectile projectile;
            public PlayerShotProductionContext context;
            public float queuedAt;
        }

        private readonly Dictionary<ulong, PlayerShotProductionEntry> playerShotProduction =
            new Dictionary<ulong, PlayerShotProductionEntry>();
        private readonly LinkedList<PlayerShotProductionEntry> playerShotProductionOrder =
            new LinkedList<PlayerShotProductionEntry>();
        private readonly Queue<PlayerShotCaptureCandidate> playerShotCaptureCandidates =
            new Queue<PlayerShotCaptureCandidate>();
        private readonly HashSet<Projectile> queuedPlayerShotCaptures = new HashSet<Projectile>();
        private PlayerShotProductionContext playerShotProductionContext, playerShotIdNamespace;
        private LinkedListNode<PlayerShotProductionEntry> playerShotProductionCursor;
        private int playerShotRescanCursor, playerShotLocalReserved;
        private int playerShotCaptureRemaining = PlayerShotCaptureBudget;
        private float playerShotCaptureBudgetAt = float.NaN;
        private float playerShotProductionTickAt = float.NaN;
        private bool playerShotCaptureActive, playerShotProductionActive;
        private long playerShotProductionExpired, playerShotProductionCapacityDrops;
        private long playerShotProductionDeferred, playerShotProductionRetired, playerShotIdExhausted;
        private long playerShotProductionWouldBlock, playerShotProductionSendFailures;
        private long playerShotProductionInvalidFrames;

        private PlayerShotProductionContext CapturePlayerShotProductionContext()
        {
            Peer host = null, identity = null;
            if (IsClient && (!peers.TryGetValue(manualPeer, out host) || host == null
                || !remotePlayers.TryGetValue(0, out identity) || identity == null)) return null;
            return new PlayerShotProductionContext {
                lifetime = playerShotLifetime, session = wireSessionId, epoch = sessionEpoch,
                participant = participantId, binding = LocalOriginBinding(),
                floor = IsClient ? myFloor : hostFloorCounter, slot = IsClient ? mySlot : 0,
                client = IsClient, hosting = hosting,
                player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null,
                host = host, hostIdentity = identity, hostHandle = manualPeer,
                hostBinding = identity == null ? 0 : identity.originBinding,
                hostGeneration = host == null ? 0 : host.connectionGeneration,
                hostParticipant = identity == null ? Guid.Empty : identity.participantId,
                hostTransportBinding = host == null ? 0 : host.originBinding,
                hostTransportParticipant = host == null ? Guid.Empty : host.participantId
            };
        }

        private bool PlayerShotProductionContextCurrent(PlayerShotProductionContext context)
        {
            if (context == null || !IsFinite(Time.unscaledTime) || !sessionStarted || gameOverRequested || settlementFinalized
                || wireSessionId == Guid.Empty || sessionEpoch == 0 || context.binding == 0
                || context.floor < 0 || context.floor > ushort.MaxValue
                || !ReferenceEquals(context.lifetime, playerShotLifetime)
                || context.session != wireSessionId || context.epoch != sessionEpoch
                || context.client != IsClient || context.hosting != hosting
                || context.floor != (IsClient ? myFloor : hostFloorCounter)
                || context.slot != (IsClient ? mySlot : 0)
                || context.binding != LocalOriginBinding() || context.participant != participantId
                || !GameManager.HasInstance || context.player == null
                || !ReferenceEquals(context.player, GameManager.Instance.PrimaryPlayer)) return false;
            if (!IsClient) return hosting;
            Peer host, identity;
            return context.slot > 0 && context.slot <= MaxPeers && TransportReady
                && !ClientRecoveryBlocked && context.hostHandle.Equals(manualPeer)
                && peers.TryGetValue(context.hostHandle, out host) && ReferenceEquals(host, context.host)
                && host.handle.Equals(context.hostHandle) && host.assignedSlot == 0
                && host.originBinding == context.hostTransportBinding
                && host.connectionGeneration == context.hostGeneration
                && host.participantId == context.hostTransportParticipant
                && !host.recoveryRequired && !host.transportRecoveryPending
                && remotePlayers.TryGetValue(0, out identity) && ReferenceEquals(identity, context.hostIdentity)
                && identity.handle.Equals(context.hostHandle) && identity.assignedSlot == 0
                && identity.originBinding == context.hostBinding && context.hostBinding != 0
                && identity.participantId == context.hostParticipant
                && RemoteIdentityAdmitted(0, context.hostBinding, identity);
        }

        private bool SamePlayerShotIdNamespace(PlayerShotProductionContext a, PlayerShotProductionContext b)
        {
            return a != null && b != null && a.session == b.session && a.epoch == b.epoch
                && a.floor == b.floor && a.slot == b.slot && a.binding == b.binding;
        }

        private void ClearPlayerShotProduction()
        {
            playerShotProductionRetired += playerShotProduction.Count;
            playerShotProduction.Clear();
            playerShotProductionOrder.Clear();
            playerShotCaptureCandidates.Clear();
            queuedPlayerShotCaptures.Clear();
            playerShotLocalReserved = 0;
            playerShotProductionCursor = null;
            playerShotRescanCursor = 0;
            playerShotProductionContext = null;
            // ID exhaustion belongs to the wire namespace, not a render/session cleanup.
        }

        private bool PreparePlayerShotProduction()
        {
            if (PlayerShotProductionContextCurrent(playerShotProductionContext))
                return PrepareLocalPlayerShotOwner();
            ClearPlayerShotProduction();
            localPlayerShots.Clear();
            pendingPlayerShotEnds.Clear();
            pendingPlayerShotReplays.Clear();
            PlayerShotProductionContext context = CapturePlayerShotProductionContext();
            if (!PlayerShotProductionContextCurrent(context)) return false;
            if (playerShotIdNamespace != null && !SamePlayerShotIdNamespace(playerShotIdNamespace, context))
                nextPlayerShotId = 0;
            playerShotIdNamespace = context;
            playerShotProductionContext = context;
            return PrepareLocalPlayerShotOwner();
        }

        private void RefreshPlayerShotCaptureBudget()
        {
            float now = Time.unscaledTime;
            if (float.IsNaN(playerShotCaptureBudgetAt) || now < playerShotCaptureBudgetAt
                || now - playerShotCaptureBudgetAt >= ProjectileSnapshotInterval)
            {
                playerShotCaptureBudgetAt = now;
                playerShotCaptureRemaining = PlayerShotCaptureBudget;
            }
        }

        private bool PlayerShotTrackedByWorld(Projectile projectile)
        {
            return hostProjectileIds.ContainsKey(projectile) || remoteProjectileIds.ContainsKey(projectile);
        }

        private bool BeginPlayerShotCapture(Projectile projectile, out PlayerShotProductionContext context)
        {
            context = null;
            if (projectile == null || !sessionStarted || !LocalVitalsReady()
                || PlayerShotTrackedByWorld(projectile)
                || !PreparePlayerShotProduction() || localPlayerShots.ContainsKey(projectile)
                || projectile.Owner != playerShotProductionContext.player) return false;
            context = playerShotProductionContext;
            if (nextPlayerShotId == uint.MaxValue) { playerShotIdExhausted++; return false; }
            if (playerShotLocalReserved >= PlayerShotLocalCapacity
                || playerShotProduction.Count >= PlayerShotProductionCapacity)
            { playerShotProductionCapacityDrops++; return false; }
            RefreshPlayerShotCaptureBudget();
            if (playerShotCaptureActive || playerShotCaptureRemaining <= 0)
            {
                if (playerShotLocalReserved + queuedPlayerShotCaptures.Count >= PlayerShotLocalCapacity)
                { playerShotProductionCapacityDrops++; return false; }
                if (queuedPlayerShotCaptures.Add(projectile))
                {
                    playerShotCaptureCandidates.Enqueue(new PlayerShotCaptureCandidate {
                        projectile = projectile, context = context, queuedAt = Time.unscaledTime });
                    playerShotProductionDeferred++;
                }
                return false;
            }
            playerShotCaptureRemaining--;
            playerShotCaptureActive = true;
            return true;
        }

        private PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer)
        {
            Peer identity = null;
            if (IsClient) remotePlayers.TryGetValue(peer.assignedSlot, out identity);
            return new PlayerShotProductionTarget {
                peer = peer, handle = peer.handle, slot = peer.assignedSlot,
                binding = peer.originBinding, generation = peer.connectionGeneration,
                participant = peer.participantId, identity = identity,
                identityBinding = identity == null ? 0 : identity.originBinding,
                identityParticipant = identity == null ? Guid.Empty : identity.participantId
            };
        }

        private bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target)
        {
            Peer peer, identity;
            return target != null && !target.retired && target.peer != null
                && target.peer.handle.Equals(target.handle) && target.peer.assignedSlot == target.slot
                && target.peer.originBinding == target.binding
                && target.peer.connectionGeneration == target.generation
                && target.peer.participantId == target.participant
                && peers.TryGetValue(target.handle, out peer) && ReferenceEquals(peer, target.peer)
                && (IsClient ? target.slot == 0 && target.handle.Equals(manualPeer)
                    && remotePlayers.TryGetValue(0, out identity) && ReferenceEquals(identity, target.identity)
                    && identity.handle.Equals(target.handle) && identity.assignedSlot == target.slot
                    && identity.originBinding == target.identityBinding && target.identityBinding != 0
                    && identity.participantId == target.identityParticipant
                    && RemoteIdentityAdmitted(0, target.identityBinding, identity)
                    : target.binding != 0 && ReferenceEquals(FindPeerBySlot(target.slot), target.peer));
        }

        private void CapturePlayerShotTargets(PlayerShotProductionEntry entry, Peer except)
        {
            if (IsClient)
            {
                if (entry.context.host != null) entry.targets.Add(CapturePlayerShotTarget(entry.context.host));
                return;
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || ReferenceEquals(peer, except)) continue;
                PlayerShotProductionTarget target = CapturePlayerShotTarget(peer);
                if (PlayerShotTargetIdentityCurrent(target)) entry.targets.Add(target);
            }
        }

        private bool RegisterPlayerShotProduction(PlayerShot shot, PlayerShotProductionContext context)
        {
            if (!PlayerShotProductionContextCurrent(context) || context != playerShotProductionContext
                || playerShotLocalReserved >= PlayerShotLocalCapacity
                || playerShotProduction.Count >= PlayerShotProductionCapacity) return false;
            PlayerShotProductionEntry entry = new PlayerShotProductionEntry {
                key = PlayerShotKey(context.slot, shot.frame.id), id = shot.frame.id, slot = context.slot,
                context = context, owner = shot.ownerLease, local = shot, version = 1,
                observedAt = Time.unscaledTime, sampleMillis = SourceMillisNow()
            };
            CapturePlayerShotTargets(entry, null);
            playerShotProduction.Add(entry.key, entry);
            entry.node = playerShotProductionOrder.AddLast(entry);
            playerShotLocalReserved++;
            return true;
        }

        private bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry entry)
        {
            PlayerShotProductionEntry current;
            if (entry == null || !playerShotProduction.TryGetValue(entry.key, out current)
                || !ReferenceEquals(current, entry) || !PlayerShotProductionContextCurrent(entry.context)) return false;
            if (entry.local != null)
                return ReferenceEquals(entry.owner, localPlayerShotOwner)
                    && ReferenceEquals(entry.owner.lifetime, playerShotLifetime);
            return PlayerShotOwnerCurrent(entry.owner) && PlayerShotTargetIdentityCurrent(entry.origin)
                && !entry.origin.peer.recoveryRequired && !entry.origin.peer.transportRecoveryPending;
        }

        private bool LocalPlayerShotProductionCurrent(PlayerShot shot, PlayerShotProductionContext context)
        {
            PlayerShotProductionEntry entry;
            return shot != null && context != null && ReferenceEquals(context, playerShotProductionContext)
                && playerShotProduction.TryGetValue(PlayerShotKey(context.slot, shot.frame.id), out entry)
                && ReferenceEquals(entry.local, shot) && PlayerShotProductionEntryCurrent(entry);
        }

        private void RemovePlayerShotProduction(PlayerShotProductionEntry entry)
        {
            PlayerShotProductionEntry current;
            if (!playerShotProduction.TryGetValue(entry.key, out current) || !ReferenceEquals(entry, current)) return;
            playerShotProduction.Remove(entry.key);
            if (entry.node != null && entry.node.List == playerShotProductionOrder)
            {
                if (ReferenceEquals(playerShotProductionCursor, entry.node))
                {
                    playerShotProductionCursor = entry.node.Next ?? playerShotProductionOrder.First;
                    if (ReferenceEquals(playerShotProductionCursor, entry.node)) playerShotProductionCursor = null;
                }
                playerShotProductionOrder.Remove(entry.node);
                entry.node = null;
            }
            if (entry.local != null)
            {
                playerShotLocalReserved--;
                PlayerShot local;
                Projectile projectile = entry.local.frame.projectile;
                if (!ReferenceEquals(projectile, null) && localPlayerShots.TryGetValue(projectile, out local)
                    && ReferenceEquals(local, entry.local)) localPlayerShots.Remove(projectile);
                pendingPlayerShotEnds.Remove(entry.id);
                pendingPlayerShotReplays.Remove(entry.local);
            }
        }

        private void EndPlayerShotProduction(PlayerShot shot, bool captureFinalPosition = false)
        {
            PlayerShotProductionEntry entry;
            if (shot == null || !playerShotProduction.TryGetValue(PlayerShotKey(shot.ownerLease.slot, shot.frame.id), out entry)
                || !ReferenceEquals(entry.local, shot) || !PlayerShotProductionEntryCurrent(entry) || entry.ended) return;
            Projectile projectile = shot.frame.projectile;
            if (captureFinalPosition && projectile != null && projectile.Owner == entry.context.player
                && !PlayerShotTrackedByWorld(projectile))
            {
                try
                {
                    tk2dBaseSprite sprite = PlayerShotSprite(projectile);
                    if (sprite != null)
                    {
                        Vector3 position = sprite.transform.position;
                        if (IsFinite(position.x) && IsFinite(position.y) && IsFinite(position.z)
                            && position.sqrMagnitude <= 1e10f) shot.frame.position = position;
                    }
                }
                catch (Exception error) { ShotDropLog("terminal-position", error.Message); }
                if (!PlayerShotProductionEntryCurrent(entry) || entry.ended) return;
            }
            // #246：终值姿态沿用最后一次采样的 sampleMillis（不重打；≤1 帧误差由 motion.Add 的
            // coalesce 吸收）。0x78 头的 [20..23] 另取结束批构建时刻，仅诊断/保序。
            // Repeated final poses must not restart the receiver's extrapolation.
            shot.frame.velocity = Vector2.zero;
            entry.ended = true;
            entry.replayUntil = Time.unscaledTime + PlayerShotReplayWindow;
            shot.replayUntil = entry.replayUntil;
            pendingPlayerShotEnds[shot.frame.id] = entry.replayUntil;
            pendingPlayerShotReplays.Add(shot);
        }

        private void EnqueuePlayerShotRelay(byte[] packet, PlayerShotOwnerLease owner, Peer origin,
            bool ending, HashSet<uint> newEnds)
        {
            if (!PreparePlayerShotProduction() || !PlayerShotOwnerCurrent(owner)) return;
            PlayerShotProductionContext context = playerShotProductionContext;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = PlayerShotHeaderSize + i * (ending ? 4 : PlayerShotRecordSize);
                uint id = BitConverter.ToUInt32(packet, offset);
                if (id == 0) continue;
                ulong key = PlayerShotKey(owner.slot, id);
                PlayerShot remote = null;
                if (!ending && (!teammateShots.TryGetValue(key, out remote)
                    || !ReferenceEquals(remote.ownerLease, owner) || remote.frame.sequence != sequence)) continue;
                float observedAt = ending ? Time.unscaledTime : remote.frame.lastPacket;
                float age = Time.unscaledTime - observedAt;
                if (!ending && (!IsFinite(age) || age < 0 || age >= PlayerShotQueuedPoseLifetime))
                { playerShotProductionExpired++; continue; }
                PlayerShotProductionEntry entry;
                if (playerShotProduction.TryGetValue(key, out entry) && !PlayerShotProductionEntryCurrent(entry))
                { RemovePlayerShotProduction(entry); entry = null; }
                if (entry == null)
                {
                    if (ending && (newEnds == null || !newEnds.Contains(id))) continue;
                    if (playerShotProduction.Count >= PlayerShotProductionCapacity)
                    { playerShotProductionCapacityDrops++; continue; }
                    entry = new PlayerShotProductionEntry {
                        key = key, id = id, slot = owner.slot, context = context, owner = owner,
                        origin = CapturePlayerShotTarget(origin), observedAt = observedAt
                    };
                    CapturePlayerShotTargets(entry, origin);
                    playerShotProduction.Add(key, entry);
                    entry.node = playerShotProductionOrder.AddLast(entry);
                }
                if (entry.ended && !ending) continue;
                if (!ending && entry.record != null
                    && unchecked((int)(sequence - BitConverter.ToUInt32(entry.header, 8))) <= 0) continue;
                if (ending && entry.ended) continue;
                entry.header = new byte[PlayerShotHeaderSize];
                Array.Copy(packet, 0, entry.header, 0, PlayerShotHeaderSize);
                if (ending)
                {
                    entry.ended = true;
                    entry.replayUntil = Time.unscaledTime;
                }
                else
                {
                    entry.record = new byte[PlayerShotRecordSize];
                    Array.Copy(packet, offset, entry.record, 0, PlayerShotRecordSize);
                    entry.observedAt = observedAt;
                    entry.version++;
                }
            }
        }

        private void ProcessPlayerShotCaptureCandidates()
        {
            RefreshPlayerShotCaptureBudget();
            int count = Math.Min(PlayerShotCaptureBudget, playerShotCaptureCandidates.Count);
            for (int i = 0; i < count && playerShotCaptureRemaining > 0; i++)
            {
                PlayerShotCaptureCandidate candidate = playerShotCaptureCandidates.Dequeue();
                queuedPlayerShotCaptures.Remove(candidate.projectile);
                float age = Time.unscaledTime - candidate.queuedAt;
                if (!PlayerShotProductionContextCurrent(candidate.context)) continue;
                if (age < 0 || age >= PlayerShotQueuedPoseLifetime || candidate.projectile == null
                    || !candidate.projectile.gameObject.activeInHierarchy)
                { playerShotProductionExpired++; continue; }
                CaptureLocalPlayerShot(candidate.projectile);
            }
        }

        private void RescanPlayerShotCandidates()
        {
            int count = Math.Min(PlayerShotCaptureBudget, StaticReferenceManager.AllProjectiles.Count);
            for (int i = 0; i < count; i++)
            {
                if (StaticReferenceManager.AllProjectiles.Count == 0) break;
                if (playerShotRescanCursor >= StaticReferenceManager.AllProjectiles.Count) playerShotRescanCursor = 0;
                Projectile projectile = StaticReferenceManager.AllProjectiles[playerShotRescanCursor++];
                if (projectile != null && projectile.gameObject.activeInHierarchy) CaptureLocalPlayerShot(projectile);
                if (!PlayerShotProductionContextCurrent(playerShotProductionContext)) return;
            }
        }

        private void RetireLocalPlayerShotWithoutReplay(PlayerShotProductionEntry entry, float now)
        {
            if (entry == null || entry.local == null) return;
            EndPlayerShotProduction(entry.local);
            if (!entry.ended || !PlayerShotProductionEntryCurrent(entry)) return;
            entry.replayUntil = now;
            entry.local.replayUntil = now;
            pendingPlayerShotEnds[entry.id] = now;
            Projectile projectile = entry.local.frame.projectile;
            PlayerShot captured;
            if (!ReferenceEquals(projectile, null) && localPlayerShots.TryGetValue(projectile, out captured)
                && ReferenceEquals(captured, entry.local)) localPlayerShots.Remove(projectile);
        }

        private bool UpdatePlayerShotProductionEntry(PlayerShotProductionEntry entry)
        {
            if (!PlayerShotProductionEntryCurrent(entry))
            { RemovePlayerShotProduction(entry); playerShotProductionRetired++; return false; }
            float now = Time.unscaledTime;
            if (entry.local != null && !entry.ended)
            {
                Projectile projectile = entry.local.frame.projectile;
                if (projectile != null && (projectile.Owner != entry.context.player
                    || PlayerShotTrackedByWorld(projectile)))
                {
                    RetireLocalPlayerShotWithoutReplay(entry, now);
                    return true;
                }
                if (projectile == null || !projectile.gameObject.activeInHierarchy || PlayerShotSprite(projectile) == null)
                    ForgetLocalPlayerShot(projectile);
                else
                {
                    bool valid;
                    try
                    {
                        ReadLocalPlayerShot(entry.local);
                        valid = PlayerShotLocalFrameValid(entry.local);
                    }
                    catch (Exception error)
                    {
                        valid = false;
                        ShotDropLog("production-frame", error.Message);
                    }
                    if (!PlayerShotProductionEntryCurrent(entry)) return false;
                    if (!valid)
                    {
                        playerShotProductionInvalidFrames++;
                        RetireLocalPlayerShotWithoutReplay(entry, now);
                        return true;
                    }
                    entry.observedAt = now;
                    // #246：与上面的 ReadLocalPlayerShot 同一 tick 打戳；重放帧沿用该值，不重打。
                    entry.sampleMillis = SourceMillisNow();
                    entry.version++;
                }
            }
            if (!entry.ended && (now < entry.observedAt || now - entry.observedAt >= PlayerShotQueuedPoseLifetime))
            { RemovePlayerShotProduction(entry); playerShotProductionExpired++; return false; }
            bool complete = entry.ended && now >= entry.replayUntil;
            foreach (PlayerShotProductionTarget target in entry.targets)
            {
                if (!PlayerShotTargetIdentityCurrent(target)) target.retired = true;
                if (!target.retired && (!target.endSent || now - target.firstEndAt < PlayerShotEndRepeatWindow))
                    complete = false;
            }
            if (complete) { RemovePlayerShotProduction(entry); return false; }
            return true;
        }

        private static bool PlayerShotLocalFrameValid(PlayerShot shot)
        {
            NetworkProjectile frame = shot.frame;
            return frame != null && frame.id != 0 && frame.kind >= 1 && frame.kind <= 2
                && (frame.flags & ~15) == 0 && IsFinite(frame.position.x) && IsFinite(frame.position.y)
                && IsFinite(frame.position.z) && IsFinite(frame.velocity.x) && IsFinite(frame.velocity.y)
                && IsFinite(frame.angle) && IsFinite(frame.scale.x) && IsFinite(frame.scale.y)
                && IsFinite(shot.height) && frame.position.sqrMagnitude <= 1e10f
                && frame.velocity.sqrMagnitude <= 1e10f && Mathf.Abs(frame.scale.x) <= 100f
                && Mathf.Abs(frame.scale.y) <= 100f && Mathf.Abs(shot.height) <= 1000f;
        }

        private bool PlayerShotTargetDue(PlayerShotProductionEntry entry, PlayerShotProductionTarget target, bool ending)
        {
            if (!PlayerShotProductionEntryCurrent(entry) || !PlayerShotTargetIdentityCurrent(target)
                || target.peer.recoveryRequired || target.peer.transportRecoveryPending) return false;
            float now = Time.unscaledTime;
            if (ending)
                return entry.ended && now >= entry.replayUntil && now >= target.nextEndAt
                    && (!target.endSent || now - target.firstEndAt < PlayerShotEndRepeatWindow);
            return (!entry.ended || now < entry.replayUntil) && now >= target.nextFrameAt
                && (!target.birthSent || entry.version != target.sentVersion || entry.ended);
        }

        private static bool SamePlayerShotTarget(PlayerShotProductionTarget a, PlayerShotProductionTarget b)
        {
            return ReferenceEquals(a.peer, b.peer) && a.handle.Equals(b.handle) && a.slot == b.slot
                && a.binding == b.binding && a.generation == b.generation && a.participant == b.participant;
        }

        private byte[] BuildPlayerShotProductionBatch(List<PlayerShotProductionEntry> entries, bool ending)
        {
            PlayerShotProductionEntry first = entries[0];
            if (first.local != null)
            {
                if (ending)
                {
                    List<uint> ids = new List<uint>(entries.Count);
                    foreach (PlayerShotProductionEntry entry in entries) ids.Add(entry.id);
                    return BuildPlayerShotEndsPacket(ids, first.owner);
                }
                List<PlayerShot> shots = new List<PlayerShot>(entries.Count);
                foreach (PlayerShotProductionEntry entry in entries) shots.Add(entry.local);
                // #246：整批共用 first 的源采样时刻；同批已由 Flush 分组保证 sampleMillis 相同。
                return BuildPlayerShotPacket(shots, 0, shots.Count, first.sampleMillis);
            }
            byte[] packet = new byte[PlayerShotHeaderSize + entries.Count * (ending ? 4 : PlayerShotRecordSize)];
            Array.Copy(first.header, packet, PlayerShotHeaderSize);
            packet[4] = ending ? MsgPlayerShotEnds : MsgPlayerShots;
            packet[6] = (byte)entries.Count;
            for (int i = 0; i < entries.Count; i++)
                if (ending) Array.Copy(BitConverter.GetBytes(entries[i].id), 0, packet, PlayerShotHeaderSize + i * 4, 4);
                else Array.Copy(entries[i].record, 0, packet, PlayerShotHeaderSize + i * PlayerShotRecordSize, PlayerShotRecordSize);
            return packet;
        }

        private void FlushPlayerShotProduction(List<PlayerShotProductionEntry> window)
        {
            int budget = PlayerShotSendBudget;
            for (int pass = 0; pass < PlayerShotSendBudget && budget > 0; pass++)
            {
                PlayerShotProductionEntry first = null;
                PlayerShotProductionTarget recipient = null;
                bool ending = true;
                for (int kind = 0; kind < 2 && first == null; kind++)
                {
                    ending = kind == 0;
                    float earliest = float.PositiveInfinity;
                    foreach (PlayerShotProductionEntry entry in window)
                    {
                        foreach (PlayerShotProductionTarget target in entry.targets)
                        {
                            float due = ending ? target.nextEndAt : target.nextFrameAt;
                            if (PlayerShotTargetDue(entry, target, ending) && due < earliest)
                            { first = entry; recipient = target; earliest = due; }
                        }
                    }
                }
                if (first == null) break;
                List<PlayerShotProductionEntry> batch = new List<PlayerShotProductionEntry>();
                List<PlayerShotProductionTarget> targets = new List<PlayerShotProductionTarget>();
                List<uint> versions = new List<uint>();
                int firstIndex = window.IndexOf(first);
                for (int candidate = 0; candidate < window.Count; candidate++)
                {
                    PlayerShotProductionEntry entry = window[(firstIndex + candidate) % window.Count];
                    if (entry.slot != first.slot || !ReferenceEquals(entry.owner, first.owner)
                        || (entry.local == null) != (first.local == null)
                        || (entry.local == null && BitConverter.ToUInt32(entry.header, 8) != BitConverter.ToUInt32(first.header, 8))
                        // #246：本地条目按源采样时刻同包（跨帧积压拆多包）；中继条目已由同 sequence 隐含同批。
                        || (entry.local != null && entry.sampleMillis != first.sampleMillis)) continue;
                    foreach (PlayerShotProductionTarget target in entry.targets)
                        if (SamePlayerShotTarget(target, recipient) && PlayerShotTargetDue(entry, target, ending))
                        { batch.Add(entry); targets.Add(target); versions.Add(entry.version); break; }
                    if (batch.Count >= (ending ? 240 : 20)) break;
                }
                byte[] inner = BuildPlayerShotProductionBatch(batch, ending);
                if (inner == null || !PlayerShotProductionEntryCurrent(first)) return;
                byte[] packet = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, (ushort)first.owner.floor,
                    first.owner.epoch, first.owner.session, first.owner.binding);
                budget--;
                float now = Time.unscaledTime;
                for (int i = 0; i < targets.Count; i++)
                    if (ending) targets[i].nextEndAt = now + ProjectileSnapshotInterval;
                    else targets[i].nextFrameAt = now + ProjectileSnapshotInterval;
                SendResult result;
                try { result = TrySendTo(packet, recipient.handle); }
                catch (Exception error) { playerShotProductionSendFailures++; ShotDropLog("production-send", error.Message); continue; }
                if (result != SendResult.Sent)
                {
                    if (result == SendResult.WouldBlock || result == SendResult.NotConnected) playerShotProductionWouldBlock++;
                    else playerShotProductionSendFailures++;
                    continue;
                }
                if (ending) playerShotEndsSent += batch.Count; else playerShotFramesSent += batch.Count;
                if (!PlayerShotProductionEntryCurrent(first) || !PlayerShotTargetIdentityCurrent(recipient)) return;
                for (int i = 0; i < batch.Count; i++)
                {
                    if (!PlayerShotProductionEntryCurrent(batch[i]) || !PlayerShotTargetIdentityCurrent(targets[i])) continue;
                    if (ending)
                    {
                        if (!targets[i].endSent) targets[i].firstEndAt = now;
                        targets[i].endSent = true;
                    }
                    else
                    {
                        targets[i].birthSent = true;
                        targets[i].sentVersion = versions[i];
                        if (batch[i].ended) playerShotReplayFramesSent++;
                    }
                }
            }
        }

        private void TickPlayerShotProduction(float dt)
        {
            if (playerShotProductionActive || playerShotCaptureActive) return;
            playerShotProductionActive = true;
            try
            {
                if (!PreparePlayerShotProduction()) return;
                PlayerShotProductionContext context = playerShotProductionContext;
                float now = Time.unscaledTime;
                if (!float.IsNaN(playerShotProductionTickAt) && now >= playerShotProductionTickAt
                    && now - playerShotProductionTickAt < ProjectileSnapshotInterval) return;
                playerShotProductionTickAt = now;
                playerShotTimer = ProjectileSnapshotInterval;
                ProcessPlayerShotCaptureCandidates();
                if (!PlayerShotProductionContextCurrent(context)) return;
                RescanPlayerShotCandidates();
                if (!PlayerShotProductionContextCurrent(context)) return;
                List<PlayerShotProductionEntry> window = new List<PlayerShotProductionEntry>();
                int scans = Math.Min(PlayerShotProductionScanBudget, playerShotProductionOrder.Count);
                for (int i = 0; i < scans; i++)
                {
                    if (playerShotProductionOrder.Count == 0) break;
                    if (playerShotProductionCursor == null || playerShotProductionCursor.List != playerShotProductionOrder)
                        playerShotProductionCursor = playerShotProductionOrder.First;
                    PlayerShotProductionEntry entry = playerShotProductionCursor.Value;
                    playerShotProductionCursor = playerShotProductionCursor.Next ?? playerShotProductionOrder.First;
                    bool current = UpdatePlayerShotProductionEntry(entry);
                    if (!PlayerShotProductionContextCurrent(context)) return;
                    if (current) window.Add(entry);
                }
                FlushPlayerShotProduction(window);
            }
            finally { playerShotProductionActive = false; }
        }
    }
}
