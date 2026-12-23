using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    using Port = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotProductionPort;
    using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
    using PlayerShotOwnerLease = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotOwnerLease;
    using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;
    using PlayerShotProductionContext = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotProductionContext;
    using PlayerShotProductionTarget = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotProductionTarget;
    using PlayerShotRoute = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotRoute;

    internal sealed class PlayerShotProductionFlow
    {
        internal const int PlayerShotProductionCapacity = 4096;
        internal const int PlayerShotLocalCapacity = 1024;
        internal const int PlayerShotCaptureBudget = 128;
        internal const int PlayerShotProductionScanBudget = 256;
        internal const int PlayerShotSendBudget = 12;
        internal const int PlayerShotProductionBatchCapacity = Port.PlayerShotHeaderSize + 20 * Port.PlayerShotRecordSize;
        internal const float PlayerShotQueuedPoseLifetime = 0.75f;
        // Start priority renewal one nominal sweep (four ticks at capacity) before expiry.
        internal const float PlayerShotRenewAge = PlayerShotQueuedPoseLifetime
            - Port.ProjectileSnapshotInterval * (PlayerShotLocalCapacity / PlayerShotProductionScanBudget);
        internal const float PlayerShotEndRepeatWindow = 1f;

        internal abstract class Context
        {
            public object lifetime;
            public Guid session, participant;
            public uint epoch, binding;
            public int floor, slot;
            public bool client, hosting;
            public PlayerController player;
            public PlayerShotProductionTarget hostTarget;
            // pendingPlayerShotReplays 保留原有 List<PlayerShot>，按同一索引记录所属条目。
            public readonly List<Entry> replayEntries = new List<Entry>(PlayerShotLocalCapacity);

            public void ClearReplayEntries()
            {
                for (int i = 0; i < replayEntries.Count; i++) replayEntries[i].replayListIndex = -1;
                replayEntries.Clear();
            }
        }

        internal abstract class Route
        {
            public readonly Peer peer, identity;
            public readonly PeerHandle handle;
            public readonly Guid participant, identityParticipant;
            public readonly int slot;
            public readonly uint binding, generation, identityBinding;

            internal Route(Peer peer, Peer identity)
            {
                this.peer = peer;
                handle = peer.handle;
                slot = peer.assignedSlot;
                binding = peer.originBinding;
                generation = peer.connectionGeneration;
                participant = peer.participantId;
                this.identity = identity;
                if (identity == null) return;
                identityBinding = identity.originBinding;
                identityParticipant = identity.participantId;
            }
        }

        internal abstract class Target
        {
            public readonly PlayerShotRoute route;
            internal Target(PlayerShotRoute route) { this.route = route; }
            public Peer peer { get { return route.peer; } }
            public PeerHandle handle { get { return route.handle; } }
            public int slot { get { return route.slot; } }
        }

        internal abstract class Entry
        {
            public enum ProductionLife : byte { Free, Reserved, Live, Detached }

            // Handles identify a particular occupancy, not just a reusable managed object.
            public struct EntryTicket
            {
                public Entry entry;
                public ulong key, lease;

                public bool Matches(EtgMultiplayerPlugin plugin) { return Matches(new Port(plugin)); }

                internal bool Matches(Port p)
                {
                    Entry current;
                    return entry != null && entry.life == ProductionLife.Live && entry.lease == lease
                        && entry.key == key && p.TryEntry(key, out current)
                        && ReferenceEquals(entry, current);
                }
            }

            public struct Delivery
            {
                public PlayerShotProductionTarget destination;
                public int slot;
                public ulong stamp, sentVersion, attemptedFrameVersion;
                public bool retired, birthSent;
                public float nextFrameAt, lastFrameSentAt, birthQueuedAt;
                public Peer peer { get { return destination.peer; } }
            }

            public struct SendTicket
            {
                public EntryTicket entry;
                public PlayerShotProductionTarget destination;
                public int index;
                public ulong deliveryStamp, version;
                public bool wasReplay;

                public bool Installed(EtgMultiplayerPlugin plugin) { return Installed(new Port(plugin)); }

                internal bool Installed(Port p)
                {
                    Entry e = entry.entry;
                    if (!entry.Matches(p) || e.version != version
                        || index < 0 || index >= e.TargetCount) return false;
                    Delivery d = e.GetTarget(index);
                    return !d.retired && d.stamp == deliveryStamp && ReferenceEquals(d.destination, destination);
                }
            }

            public struct AdmittedRows
            {
                public float receivedAt;
                public uint neutralMask;
                private ulong a, b, c, d;
                public void Set(int index)
                {
                    ulong bit = 1UL << (index & 63);
                    if (index < 64) a |= bit;
                    else if (index < 128) b |= bit;
                    else if (index < 192) c |= bit;
                    else d |= bit;
                }
                public bool Test(int index)
                {
                    ulong word = index < 64 ? a : index < 128 ? b : index < 192 ? c : d;
                    return (word & (1UL << (index & 63))) != 0;
                }
            }

            public ProductionLife life;
            public int pins;
            public ulong lease, nextDeliveryStamp;
            public EntryTicket Ticket
            {
                get { return new EntryTicket { entry = this, key = key, lease = lease }; }
            }
            public ulong key;
            public PlayerShotProductionContext context;
            public PlayerShotOwnerLease owner;
            public PlayerShotProductionTarget origin;
            internal Port.LocalShot Local;
            internal object local { get { return Local.Identity; } }
            public readonly byte[] record = new byte[Port.PlayerShotRecordSize];
            public bool hasRecord;
            public uint relaySequence, endSequence, endSampleMillis;
            public uint id;
            public ulong version;
            // #246：本条目姿态的源采样时刻（Time.unscaledTime ms，与位置读取同 tick）。终值姿态沿用
            // 最后采样时刻（不重打）；同 sampleMillis 的条目才允许同包（Flush 分组）。
            public uint sampleMillis;
            public int slot;
            public float observedAt, replayUntil;
            public bool ended, neutralShell, inWindow;
            public bool CanPresentTo(Peer peer) { return !neutralShell || peer.playerShotShell; }
            // #247 hybrid-player-linear：本地模型弹状态。capture 后 modelPending=true，首个生产采样判定资格
            // 并锚定；此后每次成功发送重锚并刷新 sent 快照（外观/角度/偏差比较基准）。
            public bool modelPending, modelLinear, modelHasSentSnapshot;
            public ulong modelSentVersion;
            public Port.ModelAnchor model;
            public float modelAnchorVx, modelAnchorVy, modelLastSentAt, modelSentAngle;
            public ushort modelSentSpriteId;
            public byte modelSentFlags;
            public float modelSentScaleX, modelSentScaleY, modelSentHeight;
            public int modelSentColor;
            public int modelWarmupsLeft;
            public bool modelAllowsBounceReanchor;
            public int modelBounceReanchorCount;
            public float modelLastReanchorAt;
            public bool modelCorrectionVisual, modelCorrectionAngle, modelCorrectionPosition;
            public byte sendDecision;
            public Entry orderPrev, orderNext;
            public int replayListIndex = -1;
            private Delivery target0, target1, target2;
            private readonly Delivery[] overflow = Port.MaxPeers > 3 ? new Delivery[Port.MaxPeers - 3] : null;
            private int targetCount;
            public int TargetCount
            {
                get { return targetCount; }
            }

            public Delivery GetTarget(int index)
            {
                if (index < 0 || index >= targetCount) throw new ArgumentOutOfRangeException("index");
                return index == 0 ? target0 : index == 1 ? target1 : index == 2 ? target2 : overflow[index - 3];
            }

            public void SetTarget(int index, Delivery value)
            {
                if (index < 0 || index >= targetCount) throw new ArgumentOutOfRangeException("index");
                if (index == 0) target0 = value;
                else if (index == 1) target1 = value;
                else if (index == 2) target2 = value;
                else overflow[index - 3] = value;
            }

            public bool AddTarget(PlayerShotProductionTarget target)
            {
                if (target == null || target.slot < 0 || target.slot > Port.MaxPeers
                    || targetCount >= Port.MaxPeers || nextDeliveryStamp == ulong.MaxValue) return false;
                int index = targetCount++;
                SetTarget(index, new Delivery { destination = target, slot = target.slot,
                    stamp = ++nextDeliveryStamp, birthQueuedAt = Time.unscaledTime });
                return true;
            }

            public bool AcceptTarget(PlayerShotProductionTarget accepted)
            {
                if (accepted == null) return false;
                for (int i = 0; i < targetCount; i++)
                {
                    Delivery current = GetTarget(i);
                    if (current.slot != accepted.slot) continue;
                    if (!current.retired && SamePlayerShotTarget(current.destination, accepted)) return true;
                    if (nextDeliveryStamp == ulong.MaxValue) return false;
                    SetTarget(i, new Delivery { destination = accepted, slot = accepted.slot,
                        stamp = ++nextDeliveryStamp, birthQueuedAt = Time.unscaledTime });
                    return true;
                }
                return AddTarget(accepted);
            }

            public void WakeTargets(float now)
            {
                for (int i = 0; i < targetCount; i++)
                {
                    Delivery d = GetTarget(i);
                    d.nextFrameAt = now;
                    SetTarget(i, d);
                }
            }

            private void Reset()
            {
                for (int i = 0; i < targetCount; i++) SetTarget(i, default(Delivery));
                targetCount = pins = slot = 0;
                lease = key = nextDeliveryStamp = version = modelSentVersion = 0;
                id = relaySequence = sampleMillis = endSequence = endSampleMillis = 0;
                observedAt = replayUntil = 0f;
                hasRecord = ended = neutralShell = inWindow = false;
                context = null; owner = null; origin = null; Local = default(Port.LocalShot);
                orderPrev = orderNext = null;
                replayListIndex = -1;
                modelPending = modelLinear = modelHasSentSnapshot = modelAllowsBounceReanchor = false;
                modelCorrectionVisual = modelCorrectionAngle = modelCorrectionPosition = false;
                model = default(Port.ModelAnchor);
                modelAnchorVx = modelAnchorVy = modelLastSentAt = modelSentAngle = 0f;
                modelSentScaleX = modelSentScaleY = modelSentHeight = modelLastReanchorAt = 0f;
                modelSentSpriteId = modelSentFlags = 0;
                modelSentColor = modelWarmupsLeft = modelBounceReanchorCount = 0;
                sendDecision = default(byte);
                life = ProductionLife.Free;
            }

            // A reservation owns one construction pin. Detach never invalidates that pin.
            public class Pool
            {
                public readonly Stack<Entry> freeProduction =
                    new Stack<Entry>(PlayerShotProductionCapacity);
                public readonly Stack<Port.LocalShot> freeLocalShots = new Stack<Port.LocalShot>(PlayerShotLocalCapacity);
                public int productionReserved, reservedLocals, detachedEntries, detachedLocals;
                public ulong nextProductionLease;
                private bool ready;

                public void Warm()
                {
                    if (ready) return;
                    while (freeProduction.Count < PlayerShotProductionCapacity)
                        freeProduction.Push(Port.CreateEntry());
                    while (freeLocalShots.Count < PlayerShotLocalCapacity)
                    {
                        var shot = Port.LocalShot.Create();
                        shot.Reset();
                        freeLocalShots.Push(shot);
                    }
                    ready = true;
                }

                public Entry Reserve(ulong key, bool local)
                {
                    Warm();
                    if (freeProduction.Count == 0 || (local && freeLocalShots.Count == 0)
                        || nextProductionLease == ulong.MaxValue) return null;
                    var e = freeProduction.Pop();
                    e.key = key;
                    e.lease = ++nextProductionLease;
                    e.pins = 1;
                    e.life = ProductionLife.Reserved;
                    productionReserved++;
                    if (local)
                    {
                        e.Local = freeLocalShots.Pop();
                        e.Local.productionLease = e.lease;
                        reservedLocals++;
                    }
                    return e;
                }

                public void Publish(Entry e)
                {
                    productionReserved--;
                    if (e.Local.HasValue) reservedLocals--;
                    e.life = ProductionLife.Live;
                }

                public void AbortReserved(EntryTicket t)
                {
                    var e = t.entry;
                    if (e.lease != t.lease || e.life != ProductionLife.Reserved) return;
                    productionReserved--;
                    if (e.Local.HasValue) reservedLocals--;
                    Detach(e);
                }

                public void Detach(Entry e)
                {
                    e.life = ProductionLife.Detached;
                    detachedEntries++;
                    if (e.Local.HasValue) detachedLocals++;
                    if (e.pins == 0) Recycle(e);
                }

                public void Unpin(EntryTicket t)
                {
                    var e = t.entry;
                    if (e.lease != t.lease || e.pins <= 0) throw new InvalidOperationException("Invalid shot pin");
                    if (--e.pins == 0 && e.life == ProductionLife.Detached) Recycle(e);
                }

                private void Recycle(Entry e)
                {
                    detachedEntries--;
                    if (e.Local.HasValue)
                    {
                        detachedLocals--;
                        e.Local.Reset();
                        freeLocalShots.Push(e.Local);
                    }
                    e.Reset();
                    freeProduction.Push(e);
                }
            }
        }

        private struct PlayerShotCaptureCandidate
        {
            public Projectile projectile;
            public PlayerShotProductionContext context;
            public float queuedAt;
        }

        internal Entry playerShotProductionHead;
        private Entry playerShotProductionTail, playerShotProductionCursor;
        private readonly Queue<PlayerShotCaptureCandidate> playerShotCaptureCandidates =
            new Queue<PlayerShotCaptureCandidate>(PlayerShotLocalCapacity);
        private readonly Dictionary<Projectile, byte> queuedPlayerShotCaptures = new Dictionary<Projectile, byte>(PlayerShotLocalCapacity);
        private readonly List<Entry.EntryTicket> playerShotWindowScratch =
            new List<Entry.EntryTicket>(PlayerShotProductionScanBudget);
        // One full tick of three-way fan-out. These are candidates, not pins or saved poses.
        private struct PlayerShotContinuation
        {
            public Entry.EntryTicket ticket;
            public float due;
        }
        private readonly PlayerShotContinuation[] playerShotResumeScratch =
            new PlayerShotContinuation[PlayerShotSendBudget * 20 / Port.MaxPeers];
        private readonly List<Entry> playerShotBatchScratch = new List<Entry>(20);
        private readonly Entry.SendTicket[] playerShotTargetScratch = new Entry.SendTicket[20];
        private readonly List<uint> playerShotEndScratch = new List<uint>(PlayerShotEndBatchLimit);
        private readonly Port.LocalBatch playerShotLocalScratch = new Port.LocalBatch(20);
        private readonly ulong[] playerShotVersionScratch = new ulong[20];
        private readonly byte[] playerShotBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPreviousBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPackedBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly Entry.EntryTicket[] playerShotPreviousBatchEntries = new Entry.EntryTicket[20];
        internal readonly PlayerShotProductionTarget[] playerShotAcceptedRecipients = new PlayerShotProductionTarget[Port.MaxPeers];
        private readonly PlayerShotProductionTarget[] fallbackTargets = new PlayerShotProductionTarget[Port.MaxPeers + 1];

        private struct PlayerShotIdNamespace
        {
            public bool valid;
            public Guid session;
            public uint epoch, binding;
            public int floor, slot;
        }

        internal PlayerShotProductionContext playerShotProductionContext;
        private PlayerShotIdNamespace playerShotIdNamespace;
        private int playerShotRescanCursor, playerShotLocalReserved;
        internal readonly int[] playerShotRelayCounts = new int[Port.MaxPeers + 1];
        private int playerShotCaptureRemaining = PlayerShotCaptureBudget;
        private float playerShotCaptureBudgetAt = float.NaN;
        private float playerShotProductionTickAt = float.NaN;
        private double playerShotProductionNextAt;
        private bool playerShotProductionActive;
        internal long playerShotProductionDeferred, playerShotProductionRetired;
        internal long playerShotProductionWouldBlock, playerShotProductionSendFailures;

        // A production clear can re-enter during native capture. Only the matching
        // finally releases the gate; the diagnostic totals live for the plugin instance.
        private sealed class ShotCaptureCore
        {
            private bool playerShotCaptureActive;
            private long playerShotIdExhausted, playerShotProductionCapacityDrops, playerShotProductionInvalidFrames;

            internal bool Active { get { return playerShotCaptureActive; } }
            internal long IdExhausted { get { return playerShotIdExhausted; } }
            internal long CapacityDrops { get { return playerShotProductionCapacityDrops; } }
            internal long InvalidFrames { get { return playerShotProductionInvalidFrames; } }

            internal bool CheckNextId(uint lastId)
            {
                if (lastId != uint.MaxValue) return true;
                playerShotIdExhausted++;
                return false;
            }

            internal bool TryEnter(int remaining)
            {
                if (playerShotCaptureActive || remaining <= 0) return false;
                playerShotCaptureActive = true;
                return true;
            }

            internal void Exit() { playerShotCaptureActive = false; }
            internal void RecordCapacityDrop() { playerShotProductionCapacityDrops++; }
            internal void RecordInvalidFrame() { playerShotProductionInvalidFrames++; }
        }

        private readonly ShotCaptureCore shotCapture = new ShotCaptureCore();
        // Preserve the native capture API without exposing the rest of the producer's writable state.
        internal bool CheckNextId(uint id) { return shotCapture.CheckNextId(id); }
        internal void Exit() { shotCapture.Exit(); }
        internal void RecordCapacityDrop() { shotCapture.RecordCapacityDrop(); }
        internal void RecordInvalidFrame() { shotCapture.RecordInvalidFrame(); }
        internal bool playerShotCaptureActive { get { return shotCapture.Active; } }
        internal long playerShotIdExhausted { get { return shotCapture.IdExhausted; } }
        internal long playerShotProductionCapacityDrops { get { return shotCapture.CapacityDrops; } }
        internal long playerShotProductionInvalidFrames { get { return shotCapture.InvalidFrames; } }

        private PlayerShotProductionContext CapturePlayerShotProductionContext(Port p)
        {
            // Prepare has already retired the old context. Do not allocate a route or the
            // 1,024-entry replay list on every blocked render frame (or capture callback).
            Peer host = null, identity = null;
            uint binding = p.LocalOriginBinding();
            if (p.IsClient && (p.Blocked || !p.TransportReady || p.MySlot <= 0 || p.MySlot > Port.MaxPeers || binding == 0
                || !p.FindPeer(p.ManualPeer, out host) || host == null || host.recoveryRequired
                || host.transportRecoveryPending || host.assignedSlot != 0 || !host.handle.Equals(p.ManualPeer)
                || !p.FindRemote(0, out identity) || identity == null || identity.assignedSlot != 0
                || !identity.handle.Equals(p.ManualPeer) || identity.originBinding == 0
                || !p.RemoteIdentityAdmitted(0, identity.originBinding, identity))) return null;
            return new PlayerShotProductionContext {
                lifetime = p.Lifetime, session = p.Session, epoch = p.Epoch,
                participant = p.Participant, binding = binding,
                floor = p.IsClient ? p.MyFloor : p.HostFloor, slot = p.IsClient ? p.MySlot : 0,
                client = p.IsClient, hosting = p.Hosting,
                player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null,
                hostTarget = host == null ? null : CapturePlayerShotTarget(p, host)
            };
        }

        internal bool PlayerShotProductionContextCurrent(Port p, PlayerShotProductionContext context)
        {
            if (context == null || !Port.Finite(Time.unscaledTime) || !p.Started || p.GameOver || p.Settled
                || p.Session == Guid.Empty || p.Epoch == 0 || context.binding == 0
                || context.floor < 0 || context.floor > ushort.MaxValue
                || !ReferenceEquals(context.lifetime, p.Lifetime)
                || context.session != p.Session || context.epoch != p.Epoch
                || context.client != p.IsClient || context.hosting != p.Hosting
                || context.floor != (p.IsClient ? p.MyFloor : p.HostFloor)
                || context.slot != (p.IsClient ? p.MySlot : 0)
                || context.binding != p.LocalOriginBinding() || context.participant != p.Participant
                || !GameManager.HasInstance || context.player == null
                || !ReferenceEquals(context.player, GameManager.Instance.PrimaryPlayer)) return false;
            if (!p.IsClient) return p.Hosting;
            return context.slot > 0 && context.slot <= Port.MaxPeers && p.TransportReady
                && !p.Blocked && PlayerShotTargetIdentityCurrent(p, context.hostTarget)
                && !context.hostTarget.peer.recoveryRequired && !context.hostTarget.peer.transportRecoveryPending;
        }

        private bool SamePlayerShotIdNamespace(PlayerShotIdNamespace a, PlayerShotProductionContext b)
        {
            return a.valid && b != null && a.session == b.session && a.epoch == b.epoch
                && a.floor == b.floor && a.slot == b.slot && a.binding == b.binding;
        }

        private void PruneStalePlayerShotRecipients(Port p)
        {
            for (int i = 0; i < playerShotAcceptedRecipients.Length; i++)
            {
                PlayerShotProductionTarget accepted = playerShotAcceptedRecipients[i];
                if (accepted != null && (!p.Started || p.IsClient || !PlayerShotTargetIdentityCurrent(p, accepted)))
                    playerShotAcceptedRecipients[i] = null;
            }
        }

        internal void ClearPlayerShotProduction(Port p)
        {
            PlayerShotProductionContext retiring = playerShotProductionContext;
            playerShotProductionContext = null;
            playerShotProductionRetired += p.EntryCount;
            for (var current = playerShotProductionHead; current != null; )
            {
                var next = current.orderNext;
                RemovePlayerShotProduction(p, current.Ticket);
                current = next;
            }
            if (retiring != null) retiring.ClearReplayEntries();
            p.ClearLocal();
            p.ClearReplays();
            p.PendingEnds.Clear();
            playerShotEndFirstSlot = playerShotEndRetrySlot = 0;
            foreach (var queue in playerShotEndQueues)
                if (queue != null) queue.Clear();
            playerShotProductionHead = playerShotProductionTail = playerShotProductionCursor = null;
            playerShotCaptureCandidates.Clear();
            queuedPlayerShotCaptures.Clear();
            playerShotRescanCursor = 0;
            PruneStalePlayerShotRecipients(p);
            Array.Clear(fallbackTargets, 0, fallbackTargets.Length);
            // ID exhaustion belongs to the wire namespace, not a render/session cleanup.
        }

        private bool PreparePlayerShotProduction(Port p)
        {
            if (PlayerShotProductionContextCurrent(p, playerShotProductionContext))
                return p.PrepareOwner();
            ClearPlayerShotProduction(p);
            PlayerShotProductionContext context = CapturePlayerShotProductionContext(p);
            if (!PlayerShotProductionContextCurrent(p, context)) return false;
            if (playerShotIdNamespace.valid && !SamePlayerShotIdNamespace(playerShotIdNamespace, context))
                p.Lifecycle.BeginNewIdNamespace();
            playerShotIdNamespace = new PlayerShotIdNamespace {
                valid = true, session = context.session, epoch = context.epoch, binding = context.binding,
                floor = context.floor, slot = context.slot
            };
            if (p.Lifecycle.CurrentId != uint.MaxValue) p.Pool.Warm();
            playerShotProductionContext = context;
            return p.PrepareOwner();
        }

        // Revisit the oldest outstanding fan-out before advancing the regular scan. Only
        // inspect managed delivery metadata here; the selected entries are freshly sampled
        // inside the same 256-entry budget, never re-stamped from an old pose.
        private int CollectPlayerShotContinuations(float now, out int poseReserve)
        {
            int count = 0, deliveries = 0;
            var ready = playerShotResumeScratch;
            for (var entry = playerShotProductionHead; entry != null; entry = entry.orderNext)
            {
                if (!entry.Local.HasValue || entry.ended || entry.modelPending) continue;
                float due = float.PositiveInfinity;
                bool waiting = false;
                for (int i = 0; i < entry.TargetCount; i++)
                {
                    var target = entry.GetTarget(i);
                    if (target.retired || target.peer.recoveryRequired || target.peer.transportRecoveryPending) continue;
                    deliveries++;
                    if (now < target.nextFrameAt) continue;
                    if (!target.birthSent)
                    {
                        if (target.attemptedFrameVersion != 0) continue;
                        // Use the same relative order as the flush so new births cannot
                        // displace older renewals from the fresh-sample window.
                        waiting = true;
                        if (target.birthQueuedAt < due) due = target.birthQueuedAt;
                        continue;
                    }
                    if (target.lastFrameSentAt < due) due = target.lastFrameSentAt;
                }
                if ((!waiting && now - due < PlayerShotRenewAge)
                    || (count == ready.Length && due >= ready[count - 1].due)) continue;
                // Fill across distinct deadlines, keeping ties in production order.
                int at = Math.Min(count, ready.Length - 1);
                if (count < ready.Length) count++;
                while (at > 0 && ready[at - 1].due > due)
                {
                    ready[at] = ready[at - 1];
                    at--;
                }
                ready[at].ticket = entry.Ticket;
                ready[at].due = due;
            }
            // Count the current tick plus the ticks up to priority renewal. At 50 ms
            // this leaves three ticks for scheduling jitter and at least one End slot.
            const int rows = 20 * (1 + (int)(PlayerShotRenewAge / Port.ProjectileSnapshotInterval + 0.5f));
            poseReserve = Math.Min(PlayerShotSendBudget - 1, Math.Max(Port.MaxPeers, (deliveries + rows - 1) / rows));
            return count;
        }

        private void RefreshPlayerShotCaptureBudget()
        {
            float now = Time.unscaledTime;
            if (float.IsNaN(playerShotCaptureBudgetAt) || now < playerShotCaptureBudgetAt
                || now - playerShotCaptureBudgetAt >= Port.ProjectileSnapshotInterval)
            {
                playerShotCaptureBudgetAt = now;
                playerShotCaptureRemaining = PlayerShotCaptureBudget;
            }
        }

        internal bool PlayerShotTrackedByWorld(Port p, Projectile projectile)
        {
            return p.WorldTracks(projectile);
        }

        // #619：客机在 Past 场景里 0x77 上行一条都没有（w63：A send=8 / B recv=8，B send=0 / A recv=0），
        // 而同一端 `Damage credit ... p.MySlot=1` 记了 554 次 —— 伤害生效、弹丸不呈现。
        // 这一组**按原因各一条**的读数把「卡在哪个早退点」变成可判定的：
        // 首版用单个布尔，被第一发敌人弹（`world-tracked`，本来就应该走 0x30/0x31）占掉了名额
        // （w67 实测），玩家弹的拒绝原因一条都没打出来。改成按原因去重。
        private readonly HashSet<string> beginCaptureDiagReasons = new HashSet<string>();
        private void LogBeginCaptureReject(Port p, string reason, Projectile projectile)
        {
            if (!p.Verbose || !p.IsClient || !beginCaptureDiagReasons.Add(reason)) return;
            p.Log("SHOT-CAPTURE-REJECT reason=" + reason
                + " owner=" + (projectile == null || projectile.Owner == null ? "-" : projectile.Owner.GetType().Name)
                + " vitals=" + (p.VitalsReady() ? 1 : 0)
                + " production=" + (PlayerShotProductionContextCurrent(p, playerShotProductionContext) ? 1 : 0)
                + " slot=" + p.MySlot + " floor=" + p.MyFloor + " blocked=" + (p.Blocked ? 1 : 0)
                + " loading=" + (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel ? 1 : 0)
                + " primary=" + (GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null
                    ? GameManager.Instance.PrimaryPlayer.GetType().Name : "-"));
        }

        internal bool BeginPlayerShotCapture(Port p, Projectile projectile, out PlayerShotProductionContext context)
        {
            context = null;
            if (projectile == null) return false;
            if (!p.Started) { LogBeginCaptureReject(p, "no-session", projectile); return false; }
            if (!p.VitalsReady()) { LogBeginCaptureReject(p, "vitals", projectile); return false; }
            if (PlayerShotTrackedByWorld(p, projectile)) { LogBeginCaptureReject(p, "world-tracked", projectile); return false; }
            if (!PreparePlayerShotProduction(p)) { LogBeginCaptureReject(p, "production", projectile); return false; }
            if (p.ContainsLocal(projectile)) { LogBeginCaptureReject(p, "already-local", projectile); return false; }
            if (projectile.Owner != playerShotProductionContext.player)
            { LogBeginCaptureReject(p, "owner-mismatch", projectile); return false; }
            context = playerShotProductionContext;
            if (!shotCapture.CheckNextId(p.Lifecycle.CurrentId)) return false;
            if (playerShotLocalReserved >= PlayerShotLocalCapacity
                || p.EntryCount >= PlayerShotProductionCapacity)
            { shotCapture.RecordCapacityDrop(); return false; }
            RefreshPlayerShotCaptureBudget();
            if (!shotCapture.TryEnter(playerShotCaptureRemaining))
            {
                if (playerShotLocalReserved + queuedPlayerShotCaptures.Count >= PlayerShotLocalCapacity)
                { shotCapture.RecordCapacityDrop(); return false; }
                if (!queuedPlayerShotCaptures.ContainsKey(projectile))
                {
                    queuedPlayerShotCaptures.Add(projectile, 0);
                    playerShotCaptureCandidates.Enqueue(new PlayerShotCaptureCandidate {
                        projectile = projectile, context = context, queuedAt = Time.unscaledTime });
                    playerShotProductionDeferred++;
                }
                return false;
            }
            playerShotCaptureRemaining--;
            return true;
        }

        internal PlayerShotProductionTarget CapturePlayerShotTarget(Port p, Peer peer)
        {
            if (peer == null || peer.assignedSlot < (p.IsClient ? 0 : 1) || peer.assignedSlot > Port.MaxPeers) return null;
            int slot = peer.assignedSlot;
            Peer identity = null;
            if (p.IsClient && (slot != 0 || !p.FindRemote(slot, out identity) || identity == null)) return null;
            var cached = fallbackTargets[slot];
            if (PlayerShotPeerUnchanged(cached) && ReferenceEquals(cached.peer, peer)
                && ReferenceEquals(cached.route.identity, identity)
                && (identity == null || (cached.route.identityBinding == identity.originBinding
                    && cached.route.identityParticipant == identity.participantId))) return cached;
            return fallbackTargets[slot] = new PlayerShotProductionTarget(new PlayerShotRoute(peer, identity));
        }

        private static bool PlayerShotPeerUnchanged(PlayerShotProductionTarget target)
        {
            return target != null && target.peer != null
                && target.peer.handle.Equals(target.handle) && target.peer.assignedSlot == target.slot
                && target.peer.originBinding == target.route.binding
                && target.peer.connectionGeneration == target.route.generation
                && target.peer.participantId == target.route.participant;
        }

        internal PlayerShotProductionTarget AcceptedPlayerShotTarget(Port p, Peer peer)
        {
            if (peer == null || peer.assignedSlot <= 0 || peer.assignedSlot > Port.MaxPeers) return null;
            PlayerShotProductionTarget accepted = playerShotAcceptedRecipients[peer.assignedSlot - 1];
            return PlayerShotPeerUnchanged(accepted) && ReferenceEquals(accepted.peer, peer) ? accepted : null;
        }

        internal bool PlayerShotTargetIdentityCurrent(Port p, PlayerShotProductionTarget target)
        {
            Peer peer, identity;
            return PlayerShotPeerUnchanged(target)
                && p.FindPeer(target.handle, out peer) && ReferenceEquals(peer, target.peer)
                && (p.IsClient ? target.slot == 0 && target.handle.Equals(p.ManualPeer)
                    && p.FindRemote(0, out identity) && identity != null && ReferenceEquals(identity, target.route.identity)
                    && identity.handle.Equals(target.handle) && identity.assignedSlot == target.slot
                    && identity.originBinding == target.route.identityBinding && target.route.identityBinding != 0
                    && identity.participantId == target.route.identityParticipant
                    && p.RemoteIdentityAdmitted(0, target.route.identityBinding, identity)
                    : target.route.binding != 0 && ReferenceEquals(p.PeerBySlot(target.slot), target.peer));
        }

        private PlayerShotProductionTarget PlayerShotRecipient(Port p, int slot, Peer except)
        {
            Peer peer = p.PeerBySlot(slot);
            if (peer == null || ReferenceEquals(peer, except) || peer.recoveryRequired
                || peer.transportRecoveryPending) return null;
            var target = AcceptedPlayerShotTarget(p, peer) ?? CapturePlayerShotTarget(p, peer);
            return PlayerShotTargetIdentityCurrent(p, target) ? target : null;
        }

        private void CapturePlayerShotTargets(Port p, Entry entry, Peer except)
        {
            if (p.IsClient)
            {
                PlayerShotProductionTarget host = entry.context.hostTarget;
                if (host != null && entry.CanPresentTo(host.peer) && !entry.AddTarget(host))
                    shotCapture.RecordCapacityDrop();
                return;
            }
            for (int slot = 1; slot <= Port.MaxPeers; slot++)
            {
                var target = PlayerShotRecipient(p, slot, except);
                if (target != null && entry.CanPresentTo(target.peer) && !entry.AddTarget(target))
                    shotCapture.RecordCapacityDrop();
            }
        }

        private bool AddPlayerShotProduction(Port p, Entry entry)
        {
            if (entry.life != Entry.ProductionLife.Reserved
                || !ReferenceEquals(entry.context, playerShotProductionContext)
                || !PlayerShotProductionContextCurrent(p, entry.context)
                || p.ContainsEntry(entry.key)) return false;
            var shot = entry.Local;
            if (shot.HasValue)
            {
                var projectile = shot.frame.projectile;
                if (!ReferenceEquals(entry.owner, p.LocalOwner)
                    || !ReferenceEquals(entry.owner.lifetime, p.Lifetime)
                    || projectile == null || p.ContainsLocal(projectile)) return false;
                p.AddLocal(projectile, shot);
            }
            else if (!p.OwnerCurrent(entry.owner) || !PlayerShotTargetIdentityCurrent(p, entry.origin)
                || entry.origin.peer.recoveryRequired || entry.origin.peer.transportRecoveryPending) return false;
            try { p.AddEntry(entry.key, entry); }
            catch
            {
                Port.LocalShot mapped;
                if (shot.HasValue && shot.productionLease == entry.lease
                    && p.TryLocal(shot.frame.projectile, out mapped) && shot.Same(mapped))
                    p.RemoveLocal(shot.frame.projectile);
                throw;
            }
            entry.orderPrev = playerShotProductionTail;
            if (playerShotProductionTail == null) playerShotProductionHead = entry;
            else playerShotProductionTail.orderNext = entry;
            playerShotProductionTail = entry;
            if (shot.HasValue) playerShotLocalReserved++;
            else playerShotRelayCounts[entry.slot]++;
            p.Pool.Publish(entry);
            return true;
        }

        internal bool RegisterPlayerShotProduction(Port p, Entry entry, PlayerShotProductionContext context)
        {
            Port.LocalShot shot = entry.Local;
            entry.id = shot.frame.id;
            entry.slot = context.slot;
            entry.context = context;
            entry.owner = shot.ownerLease;
            entry.version = 1;
            entry.neutralShell = shot.frame.kind == CompatShotShell.Kind;
            entry.observedAt = Time.unscaledTime;
            entry.sampleMillis = Port.SourceMillisNow();
            entry.modelPending = !Port.ModelLegacy;
            CapturePlayerShotTargets(p, entry, null);
            return AddPlayerShotProduction(p, entry);
        }

        internal bool PlayerShotProductionEntryCurrent(Port p, Entry entry)
        {
            Entry current;
            if (entry == null || entry.life != Entry.ProductionLife.Live
                || !ReferenceEquals(entry.context, playerShotProductionContext)
                || !p.TryEntry(entry.key, out current)
                || !ReferenceEquals(current, entry) || !PlayerShotProductionContextCurrent(p, entry.context)) return false;
            if (entry.Local.HasValue)
                return entry.Local.productionLease == entry.lease && ReferenceEquals(entry.Local.ownerLease, entry.owner)
                    && ReferenceEquals(entry.owner, p.LocalOwner)
                    && ReferenceEquals(entry.owner.lifetime, p.Lifetime);
            return p.OwnerCurrent(entry.owner) && PlayerShotTargetIdentityCurrent(p, entry.origin)
                && !entry.origin.peer.recoveryRequired && !entry.origin.peer.transportRecoveryPending;
        }

        internal void RemovePlayerShotProduction(Port p, Entry.EntryTicket ticket)
        {
            if (!ticket.Matches(p)) return;
            var entry = ticket.entry;
            p.RemoveEntry(ticket.key);
            if (entry.orderPrev == null) playerShotProductionHead = entry.orderNext;
            else entry.orderPrev.orderNext = entry.orderNext;
            if (entry.orderNext == null) playerShotProductionTail = entry.orderPrev;
            else entry.orderNext.orderPrev = entry.orderPrev;
            if (playerShotProductionCursor == entry)
                playerShotProductionCursor = entry.orderNext ?? playerShotProductionHead;
            entry.orderPrev = entry.orderNext = null;
            if (entry.Local.HasValue)
            {
                playerShotLocalReserved--;
                Port.LocalShot local;
                Projectile projectile = entry.Local.frame.projectile;
                if (!ReferenceEquals(projectile, null) && p.TryLocal(projectile, out local)
                    && local.Same(entry.Local) && local.productionLease == ticket.lease) p.RemoveLocal(projectile);
                p.PendingEnds.Remove(entry.id);
                int index = entry.replayListIndex;
                if (index >= 0)
                {
                    List<Entry> replays = entry.context.replayEntries;
                    if (replays.Count != p.ReplayCount || index >= replays.Count
                        || !ReferenceEquals(replays[index], entry))
                    {
                        entry.context.ClearReplayEntries();
                        p.ClearReplays();
                    }
                    else
                    {
                        int last = replays.Count - 1;
                        if (index != last)
                        {
                            var moved = replays[last];
                            replays[index] = moved;
                            moved.replayListIndex = index;
                            p.SetReplay(index, moved.Local);
                        }
                        replays.RemoveAt(last);
                        p.RemoveReplay(last);
                    }
                    entry.replayListIndex = -1;
                }
            }
            else playerShotRelayCounts[entry.slot]--;
            p.Pool.Detach(entry);
        }

        // Caller holds a pin through every native read and the subsequent map cleanup.
        internal void EndPlayerShotProduction(Port p, Entry.EntryTicket ticket, bool captureFinalPosition = false)
        {
            var entry = ticket.entry;
            if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry) || entry.ended) return;
            var shot = entry.Local;
            Projectile projectile = shot.frame.projectile;
            if (captureFinalPosition && projectile != null && projectile.Owner == entry.context.player
                && !PlayerShotTrackedByWorld(p, projectile))
            {
                try
                {
                    tk2dBaseSprite sprite = Port.Sprite(projectile);
                    // Destruction is still this borrow; detached art does not invalidate its root pose.
                    Vector3 position = sprite != null ? sprite.transform.position : projectile.transform.position;
                    if (Port.Finite(position.x) && Port.Finite(position.y) && Port.Finite(position.z)
                        && position.sqrMagnitude <= 1e10f && ticket.Matches(p) && !entry.ended
                        && PlayerShotProductionEntryCurrent(p, entry)) shot.frame.position = position;
                }
                catch (Exception error) { p.Drop("terminal-position", error.Message); }
            }
            if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry) || entry.ended) return;
            // #246：终值姿态沿用最后一次采样的 sampleMillis（不重打；≤1 帧误差由 motion.Add 的
            // coalesce 吸收）。0x78 头的 [20..23] 另取结束批构建时刻，仅诊断/保序。
            // Repeated final poses must not restart the receiver's extrapolation.
            shot.frame.velocity = Vector2.zero;
            shot.frame.flags |= Port.PlayerShotTerminalReplay;
            entry.ended = true;
            entry.version++;
            entry.sendDecision = Port.Full;
            entry.replayUntil = Time.unscaledTime + Port.PlayerShotReplayWindow;
            float endedAt = Time.unscaledTime;
            // The model may have scheduled a 250 ms keepalive. Wake it for the
            // 200 ms final-pose replay before handing off the end to each recipient.
            entry.WakeTargets(endedAt);
            shot.replayUntil = entry.replayUntil;
            p.PendingEnds[shot.frame.id] = entry.replayUntil;
            if (p.ReplayCount != entry.context.replayEntries.Count)
            {
                entry.context.ClearReplayEntries();
                p.ClearReplays();
            }
            entry.replayListIndex = p.ReplayCount;
            entry.context.replayEntries.Add(entry);
            p.AddReplay(shot);
        }

        internal void EnqueuePlayerShotRelay(Port p, byte[] packet, PlayerShotOwnerLease owner,
            PlayerShotProductionTarget sourceIdentity, bool ending, Entry.AdmittedRows acceptedRows)
        {
            if (!PreparePlayerShotProduction(p) || !p.OwnerCurrent(owner)
                || !PlayerShotTargetIdentityCurrent(p, sourceIdentity) || !ReferenceEquals(sourceIdentity.peer, owner.owner)) return;
            Peer origin = sourceIdentity.peer;
            PlayerShotProductionContext context = playerShotProductionContext;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            uint sampleMillis = BitConverter.ToUInt32(packet, Port.PlayerShotSourceOffset);
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = Port.PlayerShotHeaderSize + i * (ending ? 4 : Port.PlayerShotRecordSize);
                uint id = BitConverter.ToUInt32(packet, offset);
                if (id == 0 || !acceptedRows.Test(i)) continue;
                ulong key = Port.Key(owner.slot, id);
                if (!ending && p.IsEnded(owner.slot, id)) continue;
                float observedAt = ending ? Time.unscaledTime : acceptedRows.receivedAt;
                float age = Time.unscaledTime - observedAt;
                if (!ending && (!Port.Finite(age) || age < 0 || age >= PlayerShotQueuedPoseLifetime))
                { p.NoteExpired(); continue; }
                Entry entry;
                if (p.TryEntry(key, out entry))
                {
                    var prior = entry.Ticket;
                    if (!PlayerShotProductionEntryCurrent(p, entry))
                    {
                        RemovePlayerShotProduction(p, prior);
                        entry = null;
                    }
                }
                if (!ReferenceEquals(context, playerShotProductionContext) || !p.OwnerCurrent(owner)
                    || !PlayerShotTargetIdentityCurrent(p, sourceIdentity)) return;
                bool creating = entry == null;
                if (creating)
                {
                    if (ending)
                    {
                        // No outstanding pose: a stand-alone end needs no production slot.
                        for (int slot = 1; slot <= Port.MaxPeers; slot++)
                        {
                            var target = PlayerShotRecipient(p, slot, origin);
                            if (target != null) QueuePlayerShotEnd(p, target, owner, sourceIdentity, id,
                                sequence, sampleMillis, false);
                        }
                        continue;
                    }
                    // One source cannot consume the three other shares (including local capture).
                    if (playerShotRelayCounts[owner.slot] >= PlayerShotLocalCapacity)
                    { shotCapture.RecordCapacityDrop(); continue; }
                    entry = p.Pool.Reserve(key, false);
                    if (entry == null) { shotCapture.RecordCapacityDrop(); continue; }
                }
                else
                {
                    if (entry.ended || !ending && entry.hasRecord
                        && unchecked((int)(sequence - entry.relaySequence)) <= 0) continue;
                    entry.pins++;
                }
                var ticket = entry.Ticket;
                try
                {
                    if (creating)
                    {
                        entry.id = id;
                        entry.slot = owner.slot;
                        entry.context = context;
                        entry.owner = owner;
                        entry.origin = sourceIdentity;
                        entry.observedAt = observedAt;
                        entry.neutralShell = (acceptedRows.neutralMask & (1u << i)) != 0;
                        CapturePlayerShotTargets(p, entry, origin);
                    }
                    if (ending)
                    {
                        entry.endSequence = sequence;
                        entry.endSampleMillis = sampleMillis;
                        entry.ended = true;
                        entry.replayUntil = Time.unscaledTime;
                        entry.version++;
                    }
                    else
                    {
                        Array.Copy(packet, offset, entry.record, 0, Port.PlayerShotRecordSize);
                        entry.hasRecord = true;
                        entry.relaySequence = sequence;
                        entry.sampleMillis = sampleMillis;
                        entry.observedAt = observedAt;
                        entry.version++;
                        if ((entry.record[9] & Port.PlayerShotTerminalReplay) == 0)
                            foreach (var accepted in playerShotAcceptedRecipients)
                            {
                                if (!PlayerShotTargetIdentityCurrent(p, accepted) || !entry.CanPresentTo(accepted.peer)
                                    || ReferenceEquals(accepted.peer, origin) || accepted.peer.recoveryRequired
                                    || accepted.peer.transportRecoveryPending) continue;
                                if (!entry.AcceptTarget(accepted)) shotCapture.RecordCapacityDrop();
                            }
                    }
                    if (creating && !AddPlayerShotProduction(p, entry)) continue;
                }
                finally
                {
                    if (creating) p.Pool.AbortReserved(ticket);
                    p.Pool.Unpin(ticket);
                }
            }
        }

        private void ProcessPlayerShotCaptureCandidates(Port p)
        {
            RefreshPlayerShotCaptureBudget();
            var context = playerShotProductionContext;
            int count = Math.Min(PlayerShotCaptureBudget, playerShotCaptureCandidates.Count);
            for (int i = 0; i < count && playerShotCaptureRemaining > 0; i++)
            {
                if (playerShotCaptureCandidates.Count == 0 || !ReferenceEquals(context, playerShotProductionContext)) break;
                PlayerShotCaptureCandidate candidate = playerShotCaptureCandidates.Dequeue();
                queuedPlayerShotCaptures.Remove(candidate.projectile);
                float age = Time.unscaledTime - candidate.queuedAt;
                if (!ReferenceEquals(candidate.context, context) || !PlayerShotProductionContextCurrent(p, candidate.context)) continue;
                if (age < 0 || age >= PlayerShotQueuedPoseLifetime || candidate.projectile == null
                    || !candidate.projectile.gameObject.activeInHierarchy)
                { p.NoteExpired(); continue; }
                p.Capture(candidate.projectile);
            }
        }

        private void RescanPlayerShotCandidates(Port p)
        {
            var context = playerShotProductionContext;
            int count = Math.Min(PlayerShotCaptureBudget, StaticReferenceManager.AllProjectiles.Count);
            for (int i = 0; i < count; i++)
            {
                if (StaticReferenceManager.AllProjectiles.Count == 0) break;
                if (playerShotRescanCursor >= StaticReferenceManager.AllProjectiles.Count) playerShotRescanCursor = 0;
                Projectile projectile = StaticReferenceManager.AllProjectiles[playerShotRescanCursor++];
                if (projectile != null && projectile.gameObject.activeInHierarchy) p.Capture(projectile);
                if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(p, context)) return;
            }
        }

        internal void RemoveLocalPlayerShotMapping(Port p, Entry.EntryTicket ticket)
        {
            var shot = ticket.entry.Local;
            if (!shot.HasValue || shot.productionLease != ticket.lease) return;
            Projectile projectile = shot.frame.projectile;
            Port.LocalShot captured;
            if (!ReferenceEquals(projectile, null) && p.TryLocal(projectile, out captured)
                && captured.Same(shot) && captured.productionLease == ticket.lease) p.RemoveLocal(projectile);
        }

        internal void RetireLocalPlayerShotWithoutReplay(Port p, Entry.EntryTicket ticket, float now)
        {
            var entry = ticket.entry;
            if (!ticket.Matches(p) || !entry.Local.HasValue) return;
            EndPlayerShotProduction(p, ticket);
            if (!ticket.Matches(p) || !entry.ended || !PlayerShotProductionEntryCurrent(p, entry)) return;
            entry.replayUntil = now;
            entry.Local.replayUntil = now;
            p.PendingEnds[entry.id] = now;
            RemoveLocalPlayerShotMapping(p, ticket);
        }

        private bool UpdatePlayerShotProductionEntry(Port p, Entry.EntryTicket ticket)
        {
            var entry = ticket.entry;
            if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry))
            { RemovePlayerShotProduction(p, ticket); playerShotProductionRetired++; return false; }
            float now = Time.unscaledTime;
            if (entry.Local.HasValue && !entry.ended)
            {
                Projectile projectile = entry.Local.frame.projectile;
                if (projectile != null && (projectile.Owner != entry.context.player
                    || PlayerShotTrackedByWorld(p, projectile)))
                {
                    RetireLocalPlayerShotWithoutReplay(p, ticket, now);
                    return UpdatePlayerShotDeliveries(p, ticket, now);
                }
                // A visual child can reparent to VFX while the same native borrow is still active.
                // Keep its existing mapping; only a real lifecycle boundary ends this stream.
                if (projectile == null || !projectile.gameObject.activeInHierarchy)
                {
                    if (ticket.Matches(p) && !entry.ended) p.Forget(projectile);
                }
                else
                {
                    bool valid;
                    try
                    {
                        entry.Local.Read();
                        valid = PlayerShotLocalFrameValid(entry.Local);
                    }
                    catch (Exception error)
                    {
                        valid = false;
                        p.Drop("production-frame", error.Message);
                    }
                    if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry)) return false;
                    if (entry.ended) return UpdatePlayerShotDeliveries(p, ticket, now);
                    if (!valid || projectile == null || projectile.Owner != entry.context.player || PlayerShotTrackedByWorld(p, projectile))
                    {
                        shotCapture.RecordInvalidFrame();
                        RetireLocalPlayerShotWithoutReplay(p, ticket, now);
                        return UpdatePlayerShotDeliveries(p, ticket, now);
                    }
                    entry.observedAt = now;
                    // #246：与上面的 ReadLocalPlayerShot 同一 tick 打戳；重放帧沿用该值，不重打。
                    entry.sampleMillis = Port.SourceMillisNow();
                    entry.version++;
                    if (!p.IsClient)
                        foreach (PlayerShotProductionTarget accepted in playerShotAcceptedRecipients)
                        {
                            if (!PlayerShotTargetIdentityCurrent(p, accepted) || !entry.CanPresentTo(accepted.peer)
                                || accepted.peer.recoveryRequired || accepted.peer.transportRecoveryPending) continue;
                            if (!entry.AcceptTarget(accepted)) shotCapture.RecordCapacityDrop();
                        }
                    // #247：首采样判定资格（RF-3），此后每采样点算发送决策（ended/replay 不进这里，RF-4）。
                    if (entry.modelPending) SeedPlayerShotModel(p, ticket);
                    else if (entry.modelLinear) UpdatePlayerShotModelDecision(p, entry, now);
                }
            }
            if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry)) return false;
            if (!entry.ended && (now < entry.observedAt || now - entry.observedAt >= PlayerShotQueuedPoseLifetime))
            { RemovePlayerShotProduction(p, ticket); p.NoteExpired(); return false; }
            return UpdatePlayerShotDeliveries(p, ticket, now);
        }

        private bool UpdatePlayerShotDeliveries(Port p, Entry.EntryTicket ticket, float now)
        {
            var entry = ticket.entry;
            bool due = entry.ended && now >= entry.replayUntil;
            bool complete = due;
            for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
            {
                var target = entry.GetTarget(targetIndex);
                if (!PlayerShotTargetIdentityCurrent(p, target.destination) || !target.birthSent
                    && (target.peer.recoveryRequired || target.peer.transportRecoveryPending)) target.retired = true;
                if (!target.retired && entry.neutralShell && !target.peer.playerShotShell) target.retired = true;
                if (due && !target.retired)
                {
                    if (PendingPlayerShotRelayBirth(entry, target, now)) complete = false;
                    else
                    {
                        QueuePlayerShotEnd(p, target.destination, entry.owner, entry.origin, entry.id,
                            entry.endSequence, entry.endSampleMillis, entry.neutralShell);
                        target.retired = true;
                    }
                }
                entry.SetTarget(targetIndex, target);
            }
            if (complete) { RemovePlayerShotProduction(p, ticket); return false; }
            return true;
        }

        internal static bool PlayerShotLocalFrameValid(Port.LocalShot shot)
        {
            NetworkProjectile frame = shot.frame;
            return frame != null && frame.id != 0 && frame.kind >= 1 && frame.kind <= CompatShotShell.Kind
                && (frame.flags & ~15) == 0 && Port.Finite(frame.position.x) && Port.Finite(frame.position.y)
                && Port.Finite(frame.position.z) && Port.Finite(frame.velocity.x) && Port.Finite(frame.velocity.y)
                && Port.Finite(frame.angle) && Port.Finite(frame.scale.x) && Port.Finite(frame.scale.y)
                && Port.Finite(shot.height) && frame.position.sqrMagnitude <= 1e10f
                && frame.velocity.sqrMagnitude <= 1e10f && Mathf.Abs(frame.scale.x) <= 100f
                && Mathf.Abs(frame.scale.y) <= 100f && Mathf.Abs(shot.height) <= 1000f;
        }

        private bool PlayerShotTargetCurrent(Port p, Entry entry, Entry.Delivery target)
        {
            return !target.retired && PlayerShotProductionEntryCurrent(p, entry) && PlayerShotTargetIdentityCurrent(p, target.destination)
                && entry.CanPresentTo(target.peer)
                && !target.peer.recoveryRequired && !target.peer.transportRecoveryPending;
        }

        private static bool PendingPlayerShotRelayBirth(Entry entry,
            Entry.Delivery target, float now)
        {
            return !entry.Local.HasValue && entry.ended && entry.hasRecord
                && (entry.record[9] & Port.PlayerShotTerminalReplay) != 0 && !target.birthSent
                && now >= entry.observedAt && now - entry.observedAt < PlayerShotQueuedPoseLifetime;
        }

        private static bool PlayerShotTargetDue(Entry entry, Entry.Delivery target,
            float now)
        {
            if (!entry.Local.HasValue && entry.ended)
                return PendingPlayerShotRelayBirth(entry, target, now) && now >= target.nextFrameAt;
            if (!entry.ended && entry.modelLinear)
                // The shared model anchor can be newer than this recipient's last success.
                // Corrections bypass the timer; a given sample still gets only one attempt.
                return entry.version != target.attemptedFrameVersion
                    && (entry.sendDecision == Port.Correction
                        || (now >= target.nextFrameAt && (!target.birthSent
                            || entry.sendDecision != Port.None
                            || now - target.lastFrameSentAt >= Port.PlayerShotModelKeepaliveSeconds)));
            return (!entry.ended || now < entry.replayUntil) && now >= target.nextFrameAt
                && (!target.birthSent || entry.version != target.sentVersion || entry.ended);
        }

        internal static bool SamePlayerShotTarget(PlayerShotProductionTarget first, PlayerShotProductionTarget second)
        {
            PlayerShotRoute left = first.route, right = second.route;
            return ReferenceEquals(left, right) || (ReferenceEquals(left.peer, right.peer) && left.handle.Equals(right.handle)
                && left.slot == right.slot && left.binding == right.binding && left.generation == right.generation
                && left.participant == right.participant && ReferenceEquals(left.identity, right.identity)
                && left.identityBinding == right.identityBinding && left.identityParticipant == right.identityParticipant);
        }

        private byte[] BuildPlayerShotProductionBatch(Port p, List<Entry> entries,
            bool acceptsShell, byte[] packet)
        {
            if (entries == null || entries.Count == 0 || entries.Count > 20) return null;
            Entry first = entries[0];
            if (first.Local.HasValue)
            {
                var shots = playerShotLocalScratch;
                shots.Clear();
                foreach (Entry entry in entries) shots.Add(entry.Local);
                // #246：整批共用 first 的源采样时刻；同批已由 Flush 分组保证 sampleMillis 相同。
                return shots.Build(p, first.sampleMillis, acceptsShell, packet);
            }
            Port.WriteHeader(packet, Port.MsgPlayerShots, entries.Count, first.owner, first.relaySequence, first.sampleMillis);
            for (int i = 0; i < entries.Count; i++)
            {
                if (!entries[i].hasRecord) return null;
                int at = Port.PlayerShotHeaderSize + i * Port.PlayerShotRecordSize;
                Array.Copy(entries[i].record, 0, packet, at, Port.PlayerShotRecordSize);
                if (!acceptsShell && packet[at + 8] == CompatShotShell.Kind)
                {
                    packet[at + 8] = CompatShotShell.ArtKind(packet[at + 8], BitConverter.ToUInt16(packet, at + 4), packet[at + 9]);
                    packet[at + 9] &= unchecked((byte)~CompatShotShell.ChargedArt);
                }
            }
            return packet;
        }

        // Once the replay is over, an end owns only an ID and its original route,
        // never a production lease, a Projectile, or a pooled PlayerShot.
        private struct PendingPlayerShotEnd
        {
            public PlayerShotOwnerLease owner;
            public PlayerShotProductionTarget origin;
            public uint id, sequence, sampleMillis;
            public bool neutralShell, sent;
            public float firstSentAt, nextAttemptAt;
        }

        private sealed class PlayerShotEndQueue
        {
            public PlayerShotProductionTarget destination;
            public readonly List<PendingPlayerShotEnd> rows = new List<PendingPlayerShotEnd>(PlayerShotProductionCapacity);

            public void Clear()
            {
                destination = null;
                rows.Clear();
            }
        }

        private readonly PlayerShotEndQueue[] playerShotEndQueues = new PlayerShotEndQueue[Port.MaxPeers + 1];
        // One wire ID may acknowledge several queued retries.
        internal const int PlayerShotEndBatchLimit = 240;
        private readonly int[] playerShotEndIndices = new int[PlayerShotProductionCapacity];
        private readonly HashSet<uint> playerShotEndBatchIds = new HashSet<uint>();
        private bool sendingPlayerShotEnds;
        private int playerShotEndFirstSlot, playerShotEndRetrySlot;

        private bool PlayerShotEndOwnerCurrent(Port p, PendingPlayerShotEnd row)
        {
            return row.origin == null ? ReferenceEquals(row.owner, p.LocalOwner)
                : p.OwnerCurrent(row.owner) && PlayerShotTargetIdentityCurrent(p, row.origin);
        }

        private void PrunePlayerShotEnds(Port p, PlayerShotEndQueue queue, float now)
        {
            if (!PlayerShotTargetIdentityCurrent(p, queue.destination))
            {
                queue.Clear();
                return;
            }
            var rows = queue.rows;
            int keep = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if ((row.sent && now - row.firstSentAt >= PlayerShotEndRepeatWindow)
                    || (row.neutralShell && !queue.destination.peer.playerShotShell)
                    || !PlayerShotEndOwnerCurrent(p, row)) continue;
                if (keep != i) rows[keep] = row;
                keep++;
            }
            if (keep < rows.Count) rows.RemoveRange(keep, rows.Count - keep);
            if (keep == 0) queue.destination = null;
        }

        private void QueuePlayerShotEnd(Port p, PlayerShotProductionTarget destination, PlayerShotOwnerLease owner,
            PlayerShotProductionTarget origin, uint id, uint sequence, uint sampleMillis, bool neutralShell)
        {
            var peer = destination.peer;
            if (peer.transportRecoveryPending) return;
            var queue = playerShotEndQueues[destination.slot];
            if (queue == null) playerShotEndQueues[destination.slot] = queue = new PlayerShotEndQueue();
            if (queue.destination != null && !SamePlayerShotTarget(queue.destination, destination)) queue.Clear();
            if (queue.rows.Count == PlayerShotProductionCapacity && !playerShotProductionActive)
                PrunePlayerShotEnds(p, queue, Time.unscaledTime);
            if (queue.rows.Count == PlayerShotProductionCapacity)
            {
                // Use the existing between-ticks recovery path for this exact connection.
                shotCapture.RecordCapacityDrop();
                peer.transportRecoveryPending = true;
                p.MarkRecovery(destination.handle, peer);
                queue.Clear();
                return;
            }
            if (queue.destination == null) queue.destination = destination;
            queue.rows.Add(new PendingPlayerShotEnd { owner = owner, origin = origin, id = id,
                sequence = sequence, sampleMillis = sampleMillis, neutralShell = neutralShell, nextAttemptAt = Time.unscaledTime });
        }
        private int FlushPlayerShotEnds(Port p, int limit, bool firstOnly, int retryMask, out int retries)
        {
            // A failed route is not eligible for a second attempt in this tick.
            // Even a single End slot rotates across destinations.
            bool retrying = retryMask != 0;
            int active = retrying ? retryMask : (1 << playerShotEndQueues.Length) - 1;
            int attempts = 0;
            retries = 0;
            float now = Time.unscaledTime;
            var context = playerShotProductionContext;
            while (active != 0)
            {
                int start = retrying ? playerShotEndRetrySlot : playerShotEndFirstSlot;
                for (int offset = 0; offset < playerShotEndQueues.Length; offset++)
                {
                    int slot = (start + offset) % playerShotEndQueues.Length;
                    int bit = 1 << slot;
                    if ((active & bit) == 0) continue;
                    active &= ~bit;
                    var queue = playerShotEndQueues[slot];
                    if (queue == null || queue.destination == null) continue;
                    if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(p, context))
                        return attempts;
                    var recipient = queue.destination;
                    if (!PlayerShotTargetIdentityCurrent(p, recipient) || recipient.peer.recoveryRequired
                        || recipient.peer.transportRecoveryPending) continue;
                    var rows = queue.rows;
                    int first = -1;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var row = rows[i];
                        if (row.nextAttemptAt > now) continue;
                        if (first < 0 || (row.sent != rows[first].sent ? !row.sent : row.nextAttemptAt < rows[first].nextAttemptAt))
                            first = i;
                    }
                    if (first < 0 || !PlayerShotEndOwnerCurrent(p, rows[first])) continue;
                    if (firstOnly && rows[first].sent)
                    {
                        retries |= bit;
                        continue;
                    }
                    if (retrying) playerShotEndRetrySlot = (slot + 1) % playerShotEndQueues.Length;
                    else playerShotEndFirstSlot = (slot + 1) % playerShotEndQueues.Length;
                    if (SendPlayerShotEndBatch(p, queue, first, now)) active |= bit;
                    if (++attempts >= limit)
                    {
                        // A sparse model window can give back unused pose slots.
                        if (firstOnly) retries |= active;
                        return attempts;
                    }
                }
            }
            return attempts;
        }

        private bool SendPlayerShotEndBatch(Port p, PlayerShotEndQueue queue, int first, float now)
        {
            // Preserve the selected indices across synchronous transport callbacks.
            if (sendingPlayerShotEnds) return false;
            sendingPlayerShotEnds = true;
            try { return SendPlayerShotEndBatchCore(p, queue, first, now); }
            finally { sendingPlayerShotEnds = false; }
        }

        private bool SendPlayerShotEndBatchCore(Port p, PlayerShotEndQueue queue, int first, float now)
        {
            var context = playerShotProductionContext;
            var recipient = queue.destination;
            var rows = queue.rows;
            var head = rows[first];
            var ids = playerShotEndScratch;
            ids.Clear();
            playerShotEndBatchIds.Clear();
            int selected = 0;
            for (int i = 0; i < rows.Count && ids.Count < PlayerShotEndBatchLimit; i++)
            {
                int index = (first + i) % rows.Count;
                var row = rows[index];
                if (row.nextAttemptAt > now || !ReferenceEquals(row.owner, head.owner)
                    || !ReferenceEquals(row.origin, head.origin) || row.sequence != head.sequence
                    || row.sampleMillis != head.sampleMillis || (row.neutralShell && !recipient.peer.playerShotShell)) continue;
                playerShotEndIndices[selected++] = index;
                if (playerShotEndBatchIds.Add(row.id)) ids.Add(row.id);
                row.nextAttemptAt = now + Port.ProjectileSnapshotInterval;
                rows[index] = row;
            }
            if (ids.Count == 0) return false;
            var inner = playerShotBatchBuffer;
            if (head.origin == null)
            {
                if (p.BuildEnds(ids, head.owner, inner) == null) return false;
            }
            else
            {
                Port.WriteHeader(inner, Port.MsgPlayerShotEnds, ids.Count, head.owner, head.sequence, head.sampleMillis);
                for (int i = 0; i < ids.Count; i++)
                    ProjectileWire.WriteUInt32(inner, Port.PlayerShotHeaderSize + i * 4, ids[i]);
            }
            var packet = EnvelopeCodec.RentForSend(inner, Port.PlayerShotHeaderSize + ids.Count * 4, WireProtocol.ScopeFloor,
                (ushort)head.owner.floor, head.owner.epoch, head.owner.session, head.owner.binding);
            SendResult result;
            try { result = p.Send(packet, recipient.handle); }
            catch (Exception error)
            {
                playerShotProductionSendFailures++;
                p.Drop("production-end", error.Message);
                return false;
            }
            finally { EnvelopeCodec.ReturnAfterSend(packet); }
            if (result != SendResult.Sent)
            {
                if (result == SendResult.WouldBlock || result == SendResult.NotConnected) playerShotProductionWouldBlock++;
                else playerShotProductionSendFailures++;
                return false;
            }
            p.NoteEndsSent(ids.Count);
            // A synchronous callback may have retired the session, route or source.
            if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(p, context)
                || !ReferenceEquals(recipient, queue.destination) || !PlayerShotTargetIdentityCurrent(p, recipient)
                || recipient.peer.recoveryRequired || recipient.peer.transportRecoveryPending
                || !PlayerShotEndOwnerCurrent(p, head)) return false;
            for (int i = 0; i < selected; i++)
            {
                int index = playerShotEndIndices[i];
                var row = rows[index];
                if (row.sent) continue;
                row.sent = true;
                row.firstSentAt = now;
                rows[index] = row;
            }
            return true;
        }

        private void FlushPlayerShotProduction(Port p, List<Entry.EntryTicket> window, int poseReserve = Port.MaxPeers)
        {
            // Each recipient still gets its own header/sequence, admission and send outcome.
            // Reuse only the encoded body of an identical fan-out batch in this flush.
            byte[] batchBuffer = playerShotBatchBuffer, previousFull = playerShotPreviousBatchBuffer;
            int previousFullLength = 0, previousPackedLength = 0;
            int previousBatchCount = 0;
            bool previousAcceptsShell = false, previousAssociated = false;
            List<Entry> batch = playerShotBatchScratch;
            var sendTickets = playerShotTargetScratch;
            var previousTickets = playerShotPreviousBatchEntries;
            var previousVersions = playerShotVersionScratch;
            // Charge actual first sends, then send due poses before filling the slack
            // with repeats. Rotate up to one spare per peer even under full load.
            int retries;
            bool havePoses = window.Count != 0;
            bool crowded = p.LocalCount > PlayerShotProductionScanBudget;
            int pass = FlushPlayerShotEnds(p, havePoses ? PlayerShotSendBudget - poseReserve : PlayerShotSendBudget,
                havePoses, 0, out retries);
            int poseLimit = retries == 0 ? PlayerShotSendBudget : Math.Max(pass + poseReserve, PlayerShotSendBudget - Port.MaxPeers);
            for (; pass < poseLimit; pass++)
            {
                int firstIndex = -1;
                PlayerShotProductionTarget recipient = null;
                int bestTier = -1;
                float earliest = float.PositiveInfinity;
                float selectionTime = Time.unscaledTime;
                for (int index = 0; index < window.Count; index++)
                {
                    var ticket = window[index];
                    if (!ticket.Matches(p)) continue;
                    var entry = ticket.entry;
                    for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
                    {
                        var target = entry.GetTarget(targetIndex);
                        if (!PlayerShotTargetDue(entry, target, selectionTime)) continue;
                        // Failed attempts throttle retries but never renew a recipient's lease.
                        bool live = target.birthSent && !entry.ended;
                        float due = live ? target.lastFrameSentAt : target.nextFrameAt;
                        // At capacity a complete fan-out takes longer than the renewal lead time.
                        // Age unattempted local births alongside renewals, not behind every new
                        // wave. A failed send still gets neither birth credit nor a fresh lease.
                        bool waiting = crowded && !target.birthSent && target.attemptedFrameVersion == 0
                            && entry.Local.HasValue && !entry.ended;
                        if (waiting) due = target.birthQueuedAt;
                        int tier = (live || waiting) && selectionTime - due >= PlayerShotRenewAge ? 4
                            : target.birthSent ? 0 : (target.attemptedFrameVersion == 0 ? 3 : 1);
                        if (tier < bestTier || (tier == bestTier && due >= earliest)) continue;
                        if (!PlayerShotTargetCurrent(p, entry, target)) continue;
                        bestTier = tier;
                        firstIndex = index;
                        recipient = target.destination;
                        earliest = due;
                    }
                }
                if (firstIndex < 0) break;
                var firstTicket = window[firstIndex];
                if (!firstTicket.Matches(p)) return;
                var first = firstTicket.entry;
                batch.Clear();
                for (int candidate = 0; candidate < window.Count; candidate++)
                {
                    var ticket = window[(firstIndex + candidate) % window.Count];
                    if (!ticket.Matches(p)) continue;
                    var entry = ticket.entry;
                    if (entry.slot != first.slot || !ReferenceEquals(entry.owner, first.owner)
                        || (!entry.Local.HasValue) != (!first.Local.HasValue)
                        || (!entry.Local.HasValue && (!entry.hasRecord || entry.relaySequence != first.relaySequence))
                        // #246：本地条目按源采样时刻同包（跨帧积压拆多包）；中继条目已由同 sequence 隐含同批。
                        || (entry.Local.HasValue && entry.sampleMillis != first.sampleMillis)) continue;
                    for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
                    {
                        var target = entry.GetTarget(targetIndex);
                        if (!SamePlayerShotTarget(target.destination, recipient) || !PlayerShotTargetDue(entry, target, selectionTime)
                            || !PlayerShotTargetCurrent(p, entry, target)) continue;
                        sendTickets[batch.Count] = new Entry.SendTicket {
                            entry = ticket, destination = target.destination, index = targetIndex,
                            deliveryStamp = target.stamp, version = entry.version,
                            wasReplay = entry.ended
                        };
                        batch.Add(entry);
                        break;
                    }
                    if (batch.Count >= 20) break;
                }
                if (batch.Count == 0 || !ReferenceEquals(batch[0], first)) return;
                long encodeStart = Port.ModelDiag ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
                bool acceptsShell = recipient.peer.playerShotShell;
                int innerLength = Port.PlayerShotHeaderSize + batch.Count * Port.PlayerShotRecordSize;
                bool associated = recipient.peer.associatedMeshes;
                bool reuse = associated == previousAssociated && batch.Count == previousBatchCount && acceptsShell == previousAcceptsShell
                    && previousFullLength == innerLength;
                for (int i = 0; reuse && i < batch.Count; i++)
                    reuse = ReferenceEquals(batch[i], previousTickets[i].entry)
                        && sendTickets[i].entry.lease == previousTickets[i].lease
                        && sendTickets[i].entry.key == previousTickets[i].key
                        && sendTickets[i].version == previousVersions[i]
                        && (!batch[i].Local.HasValue || ReferenceEquals(batch[i].Local.ownerLease, p.LocalOwner));
                byte[] inner;
                if (reuse)
                {
                    if (!PlayerShotProductionEntryCurrent(p, first)) return;
                    inner = previousPackedLength != 0 ? playerShotPackedBuffer : previousFull;
                    if (first.Local.HasValue)
                    {
                        // Local headers allocate a fresh nonzero sequence; relays retain the source sequence.
                        inner = p.BuildHeader(Port.MsgPlayerShots, batch.Count, Port.PlayerShotRecordSize, first.sampleMillis, inner);
                        if (inner == null || !ReferenceEquals(first.owner, p.LocalOwner)) return;
                    }
                    else Port.WriteHeader(inner, Port.MsgPlayerShots, batch.Count, first.owner, first.relaySequence, first.sampleMillis);
                    if (previousPackedLength != 0)
                    {
                        inner[6] |= 0x80;
                        innerLength = previousPackedLength;
                    }
                }
                else
                {
                    inner = BuildPlayerShotProductionBatch(p, batch, acceptsShell, batchBuffer);
                    if (inner == null || !PlayerShotProductionEntryCurrent(p, first)) return;
                    for (int i = 0; i < batch.Count; i++)
                    {
                        int flagsAt = Port.PlayerShotHeaderSize + i * Port.PlayerShotRecordSize + 9;
                        inner[flagsAt] = CompatShotShell.ForTrailTarget(inner[flagsAt], batch[i].Local.FallbackEligible, associated);
                    }
                    previousAssociated = associated;
                    batchBuffer = previousFull;
                    previousFull = inner;
                    previousFullLength = innerLength;
                    previousBatchCount = batch.Count;
                    previousAcceptsShell = acceptsShell;
                    for (int i = 0; i < batch.Count; i++)
                    {
                        previousTickets[i] = sendTickets[i].entry;
                        previousVersions[i] = sendTickets[i].version;
                    }
                    previousPackedLength = 0;
                    if (batch.Count >= ProjectileWire.MinPackRecords)
                    {
                        int mask;
                        previousPackedLength = ProjectileWire.GetPackedRecordsLength(inner, Port.PlayerShotHeaderSize, out mask);
                        if (previousPackedLength != 0)
                        {
                            ProjectileWire.PackRecordsInto(inner, Port.PlayerShotHeaderSize, mask, playerShotPackedBuffer, previousPackedLength);
                            inner = playerShotPackedBuffer;
                            innerLength = previousPackedLength;
                        }
                    }
                }
                byte[] packet = EnvelopeCodec.RentForSend(inner, innerLength, WireProtocol.ScopeFloor, (ushort)first.owner.floor,
                    first.owner.epoch, first.owner.session, first.owner.binding);
                int packetLength = packet.Length;
                float now;
                SendResult result;
                try
                {
                    if (encodeStart != 0L) p.NoteModelEncodeTicks(System.Diagnostics.Stopwatch.GetTimestamp() - encodeStart);
                    now = Time.unscaledTime;
                    for (int i = 0; i < batch.Count; i++)
                    {
                        var sent = sendTickets[i];
                        if (!sent.Installed(p)) return;
                        var delivery = batch[i].GetTarget(sent.index);
                        delivery.attemptedFrameVersion = sent.version;
                        // A blocked model renewal gets a retry tick, not a new keepalive lease.
                        delivery.nextFrameAt = now + (batch[i].modelLinear ? Port.ProjectileSnapshotInterval
                            : PlayerShotModelNextInterval(batch[i], p.LocalCount));
                        batch[i].SetTarget(sent.index, delivery);
                    }
                    try { result = p.Send(packet, recipient.handle); }
                    catch (Exception error)
                    {
                        playerShotProductionSendFailures++;
                        p.Drop("production-send", error.Message);
                        if (!firstTicket.Matches(p) || !PlayerShotProductionEntryCurrent(p, first)
                            || !PlayerShotTargetIdentityCurrent(p, recipient) || recipient.peer.recoveryRequired
                            || recipient.peer.transportRecoveryPending) return;
                        continue;
                    }
                }
                finally { EnvelopeCodec.ReturnAfterSend(packet); }

                // Physical acceptance is distinct from credit to the current payload and delivery.
                if (result == SendResult.Sent) p.NoteFramesSent(batch.Count);
                else if (result == SendResult.WouldBlock || result == SendResult.NotConnected) playerShotProductionWouldBlock++;
                else playerShotProductionSendFailures++;
                bool canFanOut = firstTicket.Matches(p) && PlayerShotProductionEntryCurrent(p, first)
                    && PlayerShotTargetIdentityCurrent(p, recipient) && !recipient.peer.recoveryRequired
                    && !recipient.peer.transportRecoveryPending;
                if (result != SendResult.Sent)
                {
                    if (!canFanOut) return;
                    continue;
                }

                int credited = 0;
                for (int i = 0; i < batch.Count; i++)
                {
                    var sent = sendTickets[i];
                    var entry = sent.entry.entry;
                    if (!sent.Installed(p)) continue;
                    // The first entry and recipient were just checked after transport.
                    if (i == 0 && ReferenceEquals(sent.destination, recipient))
                    {
                        if (!canFanOut || !entry.CanPresentTo(recipient.peer)) continue;
                    }
                    else if (!PlayerShotTargetCurrent(p, entry, entry.GetTarget(sent.index)) || !sent.Installed(p)) continue;
                    var delivery = entry.GetTarget(sent.index);
                    delivery.birthSent = true;
                    delivery.lastFrameSentAt = now;
                    if (entry.modelLinear) delivery.nextFrameAt = now + PlayerShotModelNextInterval(entry, p.LocalCount);
                    delivery.sentVersion = sent.version;
                    if (sent.wasReplay) p.NoteReplayFramesSent(1);
                    batch[credited++] = entry;
                    entry.SetTarget(sent.index, delivery);
                }
                if (credited > 0)
                {
                    if (credited < batch.Count) batch.RemoveRange(credited, batch.Count - credited);
                    PlayerShotModelNoteBatchSent(p, batch, now, packetLength);
                }
                if (!canFanOut) return;
            }
            if (retries != 0 && pass < PlayerShotSendBudget)
                FlushPlayerShotEnds(p, PlayerShotSendBudget - pass, false, retries, out retries);
        }

        // ===== #247 hybrid-player-linear：发送端模型弹（资格首采样判定 / 稀疏决策 / 计数） =====

        // 首个生产采样（RF-3）：此处 frame 已由 ReadLocalPlayerShot 写入当前速度（捕获同帧 Velocity 尚未写）。
        // 资格失败或 v=0 => 永久非模型（不重试，避免抖动），走现行 50ms 全记录；成功则锚定并立刻发创建描述。
        private void SeedPlayerShotModel(Port p, Entry.EntryTicket ticket)
        {
            var entry = ticket.entry;
            ulong version = entry.version;
            Port.LocalShot shot = entry.Local;
            if (!shot.HasValue || shot.frame == null || entry.ended || Port.ModelLegacy) return;
            NetworkProjectile frame = shot.frame;
            Projectile prefab = p.ResolvePrefab(frame);
            if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry) || entry.ended || version != entry.version) return;
            bool eligible = p.ModelEligible(frame, prefab, frame.projectile);
            if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry) || entry.ended || version != entry.version) return;
            bool bounce = eligible && (Port.HasBounce(prefab) || Port.HasBounce(frame.projectile));
            if (!ticket.Matches(p) || !PlayerShotProductionEntryCurrent(p, entry) || entry.ended || version != entry.version) return;
            entry.modelPending = false;
            if (eligible)
            {
                float vx = frame.velocity.x, vy = frame.velocity.y;
                if (Port.Finite(vx) && Port.Finite(vy) && vx * vx + vy * vy > 0.000001f)
                {
                    entry.modelLinear = true;
                    entry.modelWarmupsLeft = Port.PlayerShotModelWarmupCount;
                    entry.modelAllowsBounceReanchor = bounce;
                    entry.modelBounceReanchorCount = 0;
                    entry.modelLastReanchorAt = -10f;
                    entry.modelAnchorVx = vx;
                    entry.modelAnchorVy = vy;
                    entry.model.Seed(SourceClock.ToSeconds(entry.sampleMillis), frame.position.x,
                        frame.position.y, frame.position.z, vx, vy);
                    entry.modelHasSentSnapshot = false;
                    entry.sendDecision = Port.Warmup;   // 首条=创建描述
                    return;
                }
            }
            entry.modelLinear = false;
            entry.modelAllowsBounceReanchor = false;
            p.NoteModelIneligible(1);
            entry.sendDecision = Port.Full;
        }

        // 每个生产采样点重算决策：外观/角度/位置偏差 => 即时修正；250ms 无变化 => 保活；速度明显变化 => 离散反弹重锚或单向退模。
        private void UpdatePlayerShotModelDecision(Port p, Entry entry, float now)
        {
            Port.LocalShot shot = entry.Local;
            entry.sendDecision = Port.None;
            entry.modelCorrectionVisual = false;
            entry.modelCorrectionAngle = false;
            entry.modelCorrectionPosition = false;
            if (!shot.HasValue || shot.frame == null) { entry.modelLinear = false; return; }
            NetworkProjectile frame = shot.frame;
            if (Port.VelocityChanged(frame.velocity.x, frame.velocity.y, entry.modelAnchorVx, entry.modelAnchorVy))
            {
                float vx = frame.velocity.x, vy = frame.velocity.y;
                bool canReanchor = entry.modelAllowsBounceReanchor
                    && entry.modelBounceReanchorCount < Port.PlayerShotModelMaxBounceReanchors
                    && (now - entry.modelLastReanchorAt) >= Port.PlayerShotModelMinBounceReanchorInterval
                    && Port.Finite(vx) && Port.Finite(vy) && vx * vx + vy * vy > 0.000001f;
                if (canReanchor)
                {
                    entry.modelBounceReanchorCount++;
                    entry.modelLastReanchorAt = now;
                    entry.modelWarmupsLeft = 2;
                    entry.modelCorrectionPosition = true;
                    entry.sendDecision = Port.Correction;
                    p.NoteModelBounceReanchors(1);
                    entry.WakeTargets(now);
                    return;
                }
                entry.modelLinear = false;
                p.NoteModelDemotions(1);
                entry.sendDecision = Port.Full;   // 当帧补一条全记录锚点，此后全记录按密度降频
                entry.WakeTargets(now);
                return;
            }
            bool visual = entry.modelHasSentSnapshot && Port.AppearanceChanged(frame.spriteId, frame.flags,
                frame.scale.x, frame.scale.y, shot.height, Port.ModelColorKey(shot.color),
                entry.modelSentSpriteId, entry.modelSentFlags, entry.modelSentScaleX, entry.modelSentScaleY,
                entry.modelSentHeight, entry.modelSentColor);
            bool angle = entry.modelHasSentSnapshot
                && Port.AngleDelta(frame.angle, entry.modelSentAngle) > Port.PlayerShotModelAngleThreshold;
            float speed = (float)Math.Sqrt((double)(frame.velocity.x * frame.velocity.x + frame.velocity.y * frame.velocity.y));
            bool position = entry.modelHasSentSnapshot
                && entry.model.Deviation(frame.position.x, frame.position.y, SourceClock.ToSeconds(entry.sampleMillis))
                    > Port.CorrectionThreshold(speed);
            bool warmup = entry.modelWarmupsLeft > 0;
            bool keepalive = entry.modelHasSentSnapshot
                && now - entry.modelLastSentAt >= Port.PlayerShotModelKeepaliveSeconds;
            entry.sendDecision = Port.Decide(entry.ended, entry.modelHasSentSnapshot, warmup, visual, angle, position, keepalive);
            if (entry.sendDecision == Port.Correction)
            {
                entry.modelCorrectionVisual = visual;
                entry.modelCorrectionAngle = angle;
                entry.modelCorrectionPosition = position;
            }
        }

        // 下一包间隔：ended 保持 50ms；非模型按同屏密度自适应（50ms / 75ms / 100ms）；模型弹预热/反弹重锚 50ms、稳态 250ms。
        private static float PlayerShotModelNextInterval(Entry entry, int activeLocalShotCount)
        {
            if (entry == null || entry.ended) return Port.ProjectileSnapshotInterval;
            if (!entry.modelLinear) return Port.NonModelInterval(activeLocalShotCount);
            return entry.sendDecision == Port.Warmup
                || (entry.sendDecision == Port.Correction && entry.modelWarmupsLeft > 0)
                ? Port.PlayerShotModelWarmupSeconds : Port.PlayerShotModelKeepaliveSeconds;
        }

        // 发送成功后按决策计数，并把模型/外观快照重锚到这条已发记录（偏差从此条起算）。
        private void PlayerShotModelNoteBatchSent(Port p, List<Entry> batch, float now, int packetLength)
        {
            bool anyModel = false;
            for (int i = 0; i < batch.Count; i++)
            {
                Entry entry = batch[i];
                if (entry == null || !entry.Local.HasValue || entry.ended || !entry.modelLinear) continue;
                anyModel = true;
                PlayerShotModelNoteSent(p, entry, now);
            }
            if (anyModel) p.NoteModelBytesSent(packetLength);
        }

        private void PlayerShotModelNoteSent(Port p, Entry entry, float now)
        {
            p.NoteModelFramesSent(1);
            if (entry.modelHasSentSnapshot && entry.modelSentVersion == entry.version) return;
            Port.LocalShot shot = entry.Local;
            bool first = !entry.modelHasSentSnapshot;
            if (first) p.NoteModelCreated(1);
            else if (entry.sendDecision == Port.Warmup) p.NoteModelWarmups(1);
            else if (entry.sendDecision == Port.Keepalive
                || entry.sendDecision == Port.None) p.NoteModelKeepalives(1);
            else if (entry.sendDecision == Port.Correction)
            {
                if (entry.modelCorrectionVisual) p.NoteModelCorrectionsVisual(1);
                if (entry.modelCorrectionAngle) p.NoteModelCorrectionsAngle(1);
                if (entry.modelCorrectionPosition) p.NoteModelCorrectionsPosition(1);
            }
            if (!first && entry.modelWarmupsLeft > 0) entry.modelWarmupsLeft--;
            entry.modelLastSentAt = now;
            entry.modelHasSentSnapshot = true;
            entry.modelSentVersion = entry.version;
            entry.modelAnchorVx = shot.frame.velocity.x;
            entry.modelAnchorVy = shot.frame.velocity.y;
            entry.model.Seed(SourceClock.ToSeconds(entry.sampleMillis), shot.frame.position.x,
                shot.frame.position.y, shot.frame.position.z, entry.modelAnchorVx, entry.modelAnchorVy);
            entry.modelSentSpriteId = shot.frame.spriteId;
            entry.modelSentFlags = shot.frame.flags;
            entry.modelSentScaleX = shot.frame.scale.x;
            entry.modelSentScaleY = shot.frame.scale.y;
            entry.modelSentHeight = shot.height;
            entry.modelSentColor = Port.ModelColorKey(shot.color);
            entry.modelSentAngle = shot.frame.angle;
        }

        internal void TickPlayerShotProduction(Port p, float dt)
        {
            if (playerShotProductionActive || playerShotCaptureActive) return;
            playerShotProductionActive = true;
            int resume = 0;
            try
            {
                if (!PreparePlayerShotProduction(p)) return;
                PlayerShotProductionContext context = playerShotProductionContext;
                float now = Time.unscaledTime;
                // Only under backlog, carry render overshoot smaller than a tick. Allow
                // half a source millisecond of float noise; never bank missed ticks.
                bool crowded = p.LocalCount > PlayerShotProductionScanBudget;
                if (now == playerShotProductionTickAt || (now > playerShotProductionTickAt
                    && (crowded ? now + 0.0005 < playerShotProductionNextAt
                        : now - playerShotProductionTickAt < Port.ProjectileSnapshotInterval))) return;
                playerShotProductionNextAt = (crowded && now > playerShotProductionTickAt
                    && now - playerShotProductionNextAt < Port.ProjectileSnapshotInterval
                    ? playerShotProductionNextAt : now) + Port.ProjectileSnapshotInterval;
                playerShotProductionTickAt = now;
                p.Lifecycle.ArmSnapshots(Port.ProjectileSnapshotInterval);
                long scanStart = Port.ModelDiag ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
                ProcessPlayerShotCaptureCandidates(p);
                if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(p, context)) return;
                RescanPlayerShotCandidates(p);
                if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(p, context)) return;
                foreach (var queue in playerShotEndQueues)
                    if (queue != null && queue.destination != null) PrunePlayerShotEnds(p, queue, now);
                var window = playerShotWindowScratch;
                int scans = Math.Min(PlayerShotProductionScanBudget, p.EntryCount);
                int poseReserve = Port.MaxPeers;
                if (crowded) resume = CollectPlayerShotContinuations(now, out poseReserve);
                for (int i = 0; i < scans && playerShotProductionHead != null; i++)
                {
                    Entry.EntryTicket ticket;
                    if (i < resume)
                    {
                        ticket = playerShotResumeScratch[i].ticket;
                        if (!ticket.Matches(p)) continue;
                    }
                    else
                    {
                        var next = playerShotProductionCursor ?? playerShotProductionHead;
                        playerShotProductionCursor = next.orderNext ?? playerShotProductionHead;
                        if (next.inWindow) continue; // An unrelated pin is not a duplicate.
                        ticket = next.Ticket;
                    }
                    var entry = ticket.entry;
                    entry.pins++;
                    bool retained = false;
                    try
                    {
                        bool current = UpdatePlayerShotProductionEntry(p, ticket);
                        if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(p, context)) return;
                        if (current && ticket.Matches(p))
                        {
                            window.Add(ticket);
                            entry.inWindow = true;
                            retained = true;
                        }
                    }
                    finally { if (!retained) p.Pool.Unpin(ticket); }
                }
                if (scanStart != 0L) p.NoteModelScanTicks(System.Diagnostics.Stopwatch.GetTimestamp() - scanStart);
                FlushPlayerShotProduction(p, window, poseReserve);
            }
            finally
            {
                playerShotBatchScratch.Clear();
                playerShotLocalScratch.Clear();
                playerShotEndScratch.Clear();
                Array.Clear(playerShotTargetScratch, 0, playerShotTargetScratch.Length);
                Array.Clear(playerShotPreviousBatchEntries, 0, playerShotPreviousBatchEntries.Length);
                Array.Clear(playerShotVersionScratch, 0, playerShotVersionScratch.Length);
                for (int i = 0; i < playerShotWindowScratch.Count; i++)
                {
                    var ticket = playerShotWindowScratch[i];
                    ticket.entry.inWindow = false;
                    p.Pool.Unpin(ticket);
                }
                playerShotWindowScratch.Clear();
                if (resume != 0) Array.Clear(playerShotResumeScratch, 0, resume);
                playerShotProductionActive = false;
            }
        }
    }
}
