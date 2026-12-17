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
        private const int PlayerShotProductionBatchCapacity = PlayerShotHeaderSize + 20 * PlayerShotRecordSize;
        private const float PlayerShotQueuedPoseLifetime = 0.75f;
        // Start priority renewal one nominal sweep (four ticks at capacity) before expiry.
        private const float PlayerShotRenewAge = PlayerShotQueuedPoseLifetime
            - ProjectileSnapshotInterval * (PlayerShotLocalCapacity / PlayerShotProductionScanBudget);
        private const float PlayerShotEndRepeatWindow = 1f;

        private sealed class PlayerShotProductionContext
        {
            public object lifetime;
            public Guid session, participant;
            public uint epoch, binding;
            public int floor, slot;
            public bool client, hosting;
            public PlayerController player;
            public PlayerShotProductionTarget hostTarget;
            // pendingPlayerShotReplays 保留原有 List<PlayerShot>，按同一索引记录所属条目。
            public readonly List<PlayerShotProductionEntry> replayEntries = new List<PlayerShotProductionEntry>(PlayerShotLocalCapacity);

            public void ClearReplayEntries()
            {
                for (int i = 0; i < replayEntries.Count; i++) replayEntries[i].replayListIndex = -1;
                replayEntries.Clear();
            }
        }

        private sealed class PlayerShotRoute
        {
            public readonly Peer peer, identity;
            public readonly PeerHandle handle;
            public readonly Guid participant, identityParticipant;
            public readonly int slot;
            public readonly uint binding, generation, identityBinding;

            public PlayerShotRoute(Peer peer, Peer identity)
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

        private sealed class PlayerShotProductionTarget
        {
            public readonly PlayerShotRoute route;
            public PlayerShotProductionTarget(PlayerShotRoute route) { this.route = route; }
            public Peer peer { get { return route.peer; } }
            public PeerHandle handle { get { return route.handle; } }
            public int slot { get { return route.slot; } }
        }

        private sealed class PlayerShotProductionEntry
        {
            public enum ProductionLife : byte { Free, Reserved, Live, Detached }

            // Handles identify a particular occupancy, not just a reusable managed object.
            public struct EntryTicket
            {
                public PlayerShotProductionEntry entry;
                public ulong key, lease;

                public bool Matches(EtgMultiplayerPlugin plugin)
                {
                    PlayerShotProductionEntry current;
                    return entry != null && entry.life == ProductionLife.Live && entry.lease == lease
                        && entry.key == key && plugin.playerShotProduction.TryGetValue(key, out current)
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

                public bool Installed(EtgMultiplayerPlugin plugin)
                {
                    PlayerShotProductionEntry e = entry.entry;
                    if (!entry.Matches(plugin) || e.version != version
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
            public PlayerShot local;
            public readonly byte[] record = new byte[PlayerShotRecordSize];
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
            public LinearShotModel model;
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
            public PlayerShotSendDecision sendDecision;
            public PlayerShotProductionEntry orderPrev, orderNext;
            public int replayListIndex = -1;
            private Delivery target0, target1, target2;
            private readonly Delivery[] overflow = MaxPeers > 3 ? new Delivery[MaxPeers - 3] : null;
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
                if (target == null || target.slot < 0 || target.slot > MaxPeers
                    || targetCount >= MaxPeers || nextDeliveryStamp == ulong.MaxValue) return false;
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
                context = null; owner = null; origin = null; local = null;
                orderPrev = orderNext = null;
                replayListIndex = -1;
                modelPending = modelLinear = modelHasSentSnapshot = modelAllowsBounceReanchor = false;
                modelCorrectionVisual = modelCorrectionAngle = modelCorrectionPosition = false;
                model = default(LinearShotModel);
                modelAnchorVx = modelAnchorVy = modelLastSentAt = modelSentAngle = 0f;
                modelSentScaleX = modelSentScaleY = modelSentHeight = modelLastReanchorAt = 0f;
                modelSentSpriteId = modelSentFlags = 0;
                modelSentColor = modelWarmupsLeft = modelBounceReanchorCount = 0;
                sendDecision = default(PlayerShotSendDecision);
                life = ProductionLife.Free;
            }

            // A reservation owns one construction pin. Detach never invalidates that pin.
            public sealed class Pool
            {
                public readonly Stack<PlayerShotProductionEntry> freeProduction =
                    new Stack<PlayerShotProductionEntry>(PlayerShotProductionCapacity);
                public readonly Stack<PlayerShot> freeLocalShots = new Stack<PlayerShot>(PlayerShotLocalCapacity);
                public int productionReserved, reservedLocals, detachedEntries, detachedLocals;
                public ulong nextProductionLease;
                private bool ready;

                public void Warm()
                {
                    if (ready) return;
                    while (freeProduction.Count < PlayerShotProductionCapacity)
                        freeProduction.Push(new PlayerShotProductionEntry());
                    while (freeLocalShots.Count < PlayerShotLocalCapacity)
                    {
                        var shot = new PlayerShot { frame = new NetworkProjectile() };
                        ResetTeammateShot(shot, null, 0, true);
                        freeLocalShots.Push(shot);
                    }
                    ready = true;
                }

                public PlayerShotProductionEntry Reserve(ulong key, bool local)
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
                        e.local = freeLocalShots.Pop();
                        e.local.productionLease = e.lease;
                        reservedLocals++;
                    }
                    return e;
                }

                public void Publish(PlayerShotProductionEntry e)
                {
                    productionReserved--;
                    if (e.local != null) reservedLocals--;
                    e.life = ProductionLife.Live;
                }

                public void AbortReserved(EntryTicket t)
                {
                    var e = t.entry;
                    if (e.lease != t.lease || e.life != ProductionLife.Reserved) return;
                    productionReserved--;
                    if (e.local != null) reservedLocals--;
                    Detach(e);
                }

                public void Detach(PlayerShotProductionEntry e)
                {
                    e.life = ProductionLife.Detached;
                    detachedEntries++;
                    if (e.local != null) detachedLocals++;
                    if (e.pins == 0) Recycle(e);
                }

                public void Unpin(EntryTicket t)
                {
                    var e = t.entry;
                    if (e.lease != t.lease || e.pins <= 0) throw new InvalidOperationException("Invalid shot pin");
                    if (--e.pins == 0 && e.life == ProductionLife.Detached) Recycle(e);
                }

                private void Recycle(PlayerShotProductionEntry e)
                {
                    detachedEntries--;
                    if (e.local != null)
                    {
                        detachedLocals--;
                        ResetTeammateShot(e.local, null, 0, true);
                        freeLocalShots.Push(e.local);
                    }
                    e.Reset();
                    freeProduction.Push(e);
                }
            }
        }

        private readonly PlayerShotProductionEntry.Pool productionPool = new PlayerShotProductionEntry.Pool();

        private struct PlayerShotCaptureCandidate
        {
            public Projectile projectile;
            public PlayerShotProductionContext context;
            public float queuedAt;
        }

        private readonly Dictionary<ulong, PlayerShotProductionEntry> playerShotProduction =
            new Dictionary<ulong, PlayerShotProductionEntry>(PlayerShotProductionCapacity);
        private PlayerShotProductionEntry playerShotProductionHead, playerShotProductionTail, playerShotProductionCursor;
        private readonly Queue<PlayerShotCaptureCandidate> playerShotCaptureCandidates =
            new Queue<PlayerShotCaptureCandidate>(PlayerShotLocalCapacity);
        private readonly Dictionary<Projectile, byte> queuedPlayerShotCaptures = new Dictionary<Projectile, byte>(PlayerShotLocalCapacity);
        private readonly List<PlayerShotProductionEntry.EntryTicket> playerShotWindowScratch =
            new List<PlayerShotProductionEntry.EntryTicket>(PlayerShotProductionScanBudget);
        // One full tick of three-way fan-out. These are candidates, not pins or saved poses.
        private struct PlayerShotContinuation
        {
            public PlayerShotProductionEntry.EntryTicket ticket;
            public float due;
        }
        private readonly PlayerShotContinuation[] playerShotResumeScratch =
            new PlayerShotContinuation[PlayerShotSendBudget * 20 / MaxPeers];
        private readonly List<PlayerShotProductionEntry> playerShotBatchScratch = new List<PlayerShotProductionEntry>(20);
        private readonly PlayerShotProductionEntry.SendTicket[] playerShotTargetScratch = new PlayerShotProductionEntry.SendTicket[20];
        private readonly List<uint> playerShotEndScratch = new List<uint>(PlayerShotEndBatchLimit);
        private readonly List<PlayerShot> playerShotLocalScratch = new List<PlayerShot>(20);
        private readonly ulong[] playerShotVersionScratch = new ulong[20];
        private readonly byte[] playerShotBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPreviousBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPackedBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly PlayerShotProductionEntry.EntryTicket[] playerShotPreviousBatchEntries = new PlayerShotProductionEntry.EntryTicket[20];
        private readonly PlayerShotProductionTarget[] playerShotAcceptedRecipients = new PlayerShotProductionTarget[MaxPeers],
            fallbackTargets = new PlayerShotProductionTarget[MaxPeers + 1];

        private struct PlayerShotIdNamespace
        {
            public bool valid;
            public Guid session;
            public uint epoch, binding;
            public int floor, slot;
        }

        private PlayerShotProductionContext playerShotProductionContext;
        private PlayerShotIdNamespace playerShotIdNamespace;
        private int playerShotRescanCursor, playerShotLocalReserved;
        private readonly int[] playerShotRelayCounts = new int[MaxPeers + 1];
        private int playerShotCaptureRemaining = PlayerShotCaptureBudget;
        private float playerShotCaptureBudgetAt = float.NaN;
        private float playerShotProductionTickAt = float.NaN;
        private double playerShotProductionNextAt;
        private bool playerShotProductionActive;
        private long playerShotProductionExpired;
        private long playerShotProductionDeferred, playerShotProductionRetired;
        private long playerShotProductionWouldBlock, playerShotProductionSendFailures;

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
        private bool playerShotCaptureActive { get { return shotCapture.Active; } }
        private long playerShotIdExhausted { get { return shotCapture.IdExhausted; } }
        private long playerShotProductionCapacityDrops { get { return shotCapture.CapacityDrops; } }
        private long playerShotProductionInvalidFrames { get { return shotCapture.InvalidFrames; } }

        private PlayerShotProductionContext CapturePlayerShotProductionContext()
        {
            // Prepare has already retired the old context. Do not allocate a route or the
            // 1,024-entry replay list on every blocked render frame (or capture callback).
            Peer host = null, identity = null;
            uint binding = LocalOriginBinding();
            if (IsClient && (ClientRecoveryBlocked || !TransportReady || mySlot <= 0 || mySlot > MaxPeers || binding == 0
                || !peers.TryGetValue(manualPeer, out host) || host == null || host.recoveryRequired
                || host.transportRecoveryPending || host.assignedSlot != 0 || !host.handle.Equals(manualPeer)
                || !remotePlayers.TryGetValue(0, out identity) || identity == null || identity.assignedSlot != 0
                || !identity.handle.Equals(manualPeer) || identity.originBinding == 0
                || !RemoteIdentityAdmitted(0, identity.originBinding, identity))) return null;
            return new PlayerShotProductionContext {
                lifetime = playerShotLifetime, session = wireSessionId, epoch = sessionEpoch,
                participant = participantId, binding = binding,
                floor = IsClient ? myFloor : hostFloorCounter, slot = IsClient ? mySlot : 0,
                client = IsClient, hosting = hosting,
                player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null,
                hostTarget = host == null ? null : CapturePlayerShotTarget(host)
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
            return context.slot > 0 && context.slot <= MaxPeers && TransportReady
                && !ClientRecoveryBlocked && PlayerShotTargetIdentityCurrent(context.hostTarget)
                && !context.hostTarget.peer.recoveryRequired && !context.hostTarget.peer.transportRecoveryPending;
        }

        private bool SamePlayerShotIdNamespace(PlayerShotIdNamespace a, PlayerShotProductionContext b)
        {
            return a.valid && b != null && a.session == b.session && a.epoch == b.epoch
                && a.floor == b.floor && a.slot == b.slot && a.binding == b.binding;
        }

        private void PruneStalePlayerShotRecipients()
        {
            for (int i = 0; i < playerShotAcceptedRecipients.Length; i++)
            {
                PlayerShotProductionTarget accepted = playerShotAcceptedRecipients[i];
                if (accepted != null && (!sessionStarted || IsClient || !PlayerShotTargetIdentityCurrent(accepted)))
                    playerShotAcceptedRecipients[i] = null;
            }
        }

        private void ClearPlayerShotProduction()
        {
            PlayerShotProductionContext retiring = playerShotProductionContext;
            playerShotProductionContext = null;
            playerShotProductionRetired += playerShotProduction.Count;
            for (var current = playerShotProductionHead; current != null; )
            {
                var next = current.orderNext;
                RemovePlayerShotProduction(current.Ticket);
                current = next;
            }
            if (retiring != null) retiring.ClearReplayEntries();
            localPlayerShots.Clear();
            pendingPlayerShotReplays.Clear();
            pendingPlayerShotEnds.Clear();
            playerShotEndFirstSlot = playerShotEndRetrySlot = 0;
            foreach (var queue in playerShotEndQueues)
                if (queue != null) queue.Clear();
            playerShotProductionHead = playerShotProductionTail = playerShotProductionCursor = null;
            playerShotCaptureCandidates.Clear();
            queuedPlayerShotCaptures.Clear();
            playerShotRescanCursor = 0;
            PruneStalePlayerShotRecipients();
            Array.Clear(fallbackTargets, 0, fallbackTargets.Length);
            // ID exhaustion belongs to the wire namespace, not a render/session cleanup.
        }

        private bool PreparePlayerShotProduction()
        {
            if (PlayerShotProductionContextCurrent(playerShotProductionContext))
                return PrepareLocalPlayerShotOwner();
            ClearPlayerShotProduction();
            PlayerShotProductionContext context = CapturePlayerShotProductionContext();
            if (!PlayerShotProductionContextCurrent(context)) return false;
            if (playerShotIdNamespace.valid && !SamePlayerShotIdNamespace(playerShotIdNamespace, context))
                playerShotLifecycleCounters.BeginNewIdNamespace();
            playerShotIdNamespace = new PlayerShotIdNamespace {
                valid = true, session = context.session, epoch = context.epoch, binding = context.binding,
                floor = context.floor, slot = context.slot
            };
            if (playerShotLifecycleCounters.CurrentId != uint.MaxValue) productionPool.Warm();
            playerShotProductionContext = context;
            return PrepareLocalPlayerShotOwner();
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
                if (entry.local == null || entry.ended || entry.modelPending) continue;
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
            const int rows = 20 * (1 + (int)(PlayerShotRenewAge / ProjectileSnapshotInterval + 0.5f));
            poseReserve = Math.Min(PlayerShotSendBudget - 1, Math.Max(MaxPeers, (deliveries + rows - 1) / rows));
            return count;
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
            return projectilesState.hostProjectileIds.ContainsKey(projectile) || projectilesState.remoteProjectileIds.ContainsKey(projectile);
        }

        // #619：客机在 Past 场景里 0x77 上行一条都没有（w63：A send=8 / B recv=8，B send=0 / A recv=0），
        // 而同一端 `Damage credit ... mySlot=1` 记了 554 次 —— 伤害生效、弹丸不呈现。
        // 这一组**按原因各一条**的读数把「卡在哪个早退点」变成可判定的：
        // 首版用单个布尔，被第一发敌人弹（`world-tracked`，本来就应该走 0x30/0x31）占掉了名额
        // （w67 实测），玩家弹的拒绝原因一条都没打出来。改成按原因去重。
        private readonly HashSet<string> beginCaptureDiagReasons = new HashSet<string>();
        private void LogBeginCaptureReject(string reason, Projectile projectile)
        {
            if (!verboseLogs || !IsClient || !beginCaptureDiagReasons.Add(reason)) return;
            LogBoth("SHOT-CAPTURE-REJECT reason=" + reason
                + " owner=" + (projectile == null || projectile.Owner == null ? "-" : projectile.Owner.GetType().Name)
                + " vitals=" + (LocalVitalsReady() ? 1 : 0)
                + " production=" + (PlayerShotProductionContextCurrent(playerShotProductionContext) ? 1 : 0)
                + " slot=" + mySlot + " floor=" + myFloor + " blocked=" + (ClientRecoveryBlocked ? 1 : 0)
                + " loading=" + (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel ? 1 : 0)
                + " primary=" + (GameManager.Instance != null && GameManager.Instance.PrimaryPlayer != null
                    ? GameManager.Instance.PrimaryPlayer.GetType().Name : "-"));
        }

        private bool BeginPlayerShotCapture(Projectile projectile, out PlayerShotProductionContext context)
        {
            context = null;
            if (projectile == null) return false;
            if (!sessionStarted) { LogBeginCaptureReject("no-session", projectile); return false; }
            if (!LocalVitalsReady()) { LogBeginCaptureReject("vitals", projectile); return false; }
            if (PlayerShotTrackedByWorld(projectile)) { LogBeginCaptureReject("world-tracked", projectile); return false; }
            if (!PreparePlayerShotProduction()) { LogBeginCaptureReject("production", projectile); return false; }
            if (localPlayerShots.ContainsKey(projectile)) { LogBeginCaptureReject("already-local", projectile); return false; }
            if (projectile.Owner != playerShotProductionContext.player)
            { LogBeginCaptureReject("owner-mismatch", projectile); return false; }
            context = playerShotProductionContext;
            if (!shotCapture.CheckNextId(playerShotLifecycleCounters.CurrentId)) return false;
            if (playerShotLocalReserved >= PlayerShotLocalCapacity
                || playerShotProduction.Count >= PlayerShotProductionCapacity)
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

        private PlayerShotProductionTarget CapturePlayerShotTarget(Peer peer)
        {
            if (peer == null || peer.assignedSlot < (IsClient ? 0 : 1) || peer.assignedSlot > MaxPeers) return null;
            int slot = peer.assignedSlot;
            Peer identity = null;
            if (IsClient && (slot != 0 || !remotePlayers.TryGetValue(slot, out identity) || identity == null)) return null;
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

        private PlayerShotProductionTarget AcceptedPlayerShotTarget(Peer peer)
        {
            if (peer == null || peer.assignedSlot <= 0 || peer.assignedSlot > MaxPeers) return null;
            PlayerShotProductionTarget accepted = playerShotAcceptedRecipients[peer.assignedSlot - 1];
            return PlayerShotPeerUnchanged(accepted) && ReferenceEquals(accepted.peer, peer) ? accepted : null;
        }

        private bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target)
        {
            Peer peer, identity;
            return PlayerShotPeerUnchanged(target)
                && peers.TryGetValue(target.handle, out peer) && ReferenceEquals(peer, target.peer)
                && (IsClient ? target.slot == 0 && target.handle.Equals(manualPeer)
                    && remotePlayers.TryGetValue(0, out identity) && identity != null && ReferenceEquals(identity, target.route.identity)
                    && identity.handle.Equals(target.handle) && identity.assignedSlot == target.slot
                    && identity.originBinding == target.route.identityBinding && target.route.identityBinding != 0
                    && identity.participantId == target.route.identityParticipant
                    && RemoteIdentityAdmitted(0, target.route.identityBinding, identity)
                    : target.route.binding != 0 && ReferenceEquals(FindPeerBySlot(target.slot), target.peer));
        }

        private PlayerShotProductionTarget PlayerShotRecipient(int slot, Peer except)
        {
            Peer peer = FindPeerBySlot(slot);
            if (peer == null || ReferenceEquals(peer, except) || peer.recoveryRequired
                || peer.transportRecoveryPending) return null;
            var target = AcceptedPlayerShotTarget(peer) ?? CapturePlayerShotTarget(peer);
            return PlayerShotTargetIdentityCurrent(target) ? target : null;
        }

        private void CapturePlayerShotTargets(PlayerShotProductionEntry entry, Peer except)
        {
            if (IsClient)
            {
                PlayerShotProductionTarget host = entry.context.hostTarget;
                if (host != null && entry.CanPresentTo(host.peer) && !entry.AddTarget(host))
                    shotCapture.RecordCapacityDrop();
                return;
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                var target = PlayerShotRecipient(slot, except);
                if (target != null && entry.CanPresentTo(target.peer) && !entry.AddTarget(target))
                    shotCapture.RecordCapacityDrop();
            }
        }

        private bool AddPlayerShotProduction(PlayerShotProductionEntry entry)
        {
            if (entry.life != PlayerShotProductionEntry.ProductionLife.Reserved
                || !ReferenceEquals(entry.context, playerShotProductionContext)
                || !PlayerShotProductionContextCurrent(entry.context)
                || playerShotProduction.ContainsKey(entry.key)) return false;
            var shot = entry.local;
            if (shot != null)
            {
                var projectile = shot.frame.projectile;
                if (!ReferenceEquals(entry.owner, localPlayerShotOwner)
                    || !ReferenceEquals(entry.owner.lifetime, playerShotLifetime)
                    || projectile == null || localPlayerShots.ContainsKey(projectile)) return false;
                localPlayerShots.Add(projectile, shot);
            }
            else if (!PlayerShotOwnerCurrent(entry.owner) || !PlayerShotTargetIdentityCurrent(entry.origin)
                || entry.origin.peer.recoveryRequired || entry.origin.peer.transportRecoveryPending) return false;
            try { playerShotProduction.Add(entry.key, entry); }
            catch
            {
                PlayerShot mapped;
                if (shot != null && shot.productionLease == entry.lease
                    && localPlayerShots.TryGetValue(shot.frame.projectile, out mapped) && ReferenceEquals(shot, mapped))
                    localPlayerShots.Remove(shot.frame.projectile);
                throw;
            }
            entry.orderPrev = playerShotProductionTail;
            if (playerShotProductionTail == null) playerShotProductionHead = entry;
            else playerShotProductionTail.orderNext = entry;
            playerShotProductionTail = entry;
            if (shot != null) playerShotLocalReserved++;
            else playerShotRelayCounts[entry.slot]++;
            productionPool.Publish(entry);
            return true;
        }

        private bool RegisterPlayerShotProduction(PlayerShotProductionEntry entry, PlayerShotProductionContext context)
        {
            PlayerShot shot = entry.local;
            entry.id = shot.frame.id;
            entry.slot = context.slot;
            entry.context = context;
            entry.owner = shot.ownerLease;
            entry.version = 1;
            entry.neutralShell = shot.frame.kind == CompatShotShell.Kind;
            entry.observedAt = Time.unscaledTime;
            entry.sampleMillis = SourceMillisNow();
            entry.modelPending = !PlayerShotModel.Legacy;
            CapturePlayerShotTargets(entry, null);
            return AddPlayerShotProduction(entry);
        }

        private bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry entry)
        {
            PlayerShotProductionEntry current;
            if (entry == null || entry.life != PlayerShotProductionEntry.ProductionLife.Live
                || !ReferenceEquals(entry.context, playerShotProductionContext)
                || !playerShotProduction.TryGetValue(entry.key, out current)
                || !ReferenceEquals(current, entry) || !PlayerShotProductionContextCurrent(entry.context)) return false;
            if (entry.local != null)
                return entry.local.productionLease == entry.lease && ReferenceEquals(entry.local.ownerLease, entry.owner)
                    && ReferenceEquals(entry.owner, localPlayerShotOwner)
                    && ReferenceEquals(entry.owner.lifetime, playerShotLifetime);
            return PlayerShotOwnerCurrent(entry.owner) && PlayerShotTargetIdentityCurrent(entry.origin)
                && !entry.origin.peer.recoveryRequired && !entry.origin.peer.transportRecoveryPending;
        }

        private void RemovePlayerShotProduction(PlayerShotProductionEntry.EntryTicket ticket)
        {
            if (!ticket.Matches(this)) return;
            var entry = ticket.entry;
            playerShotProduction.Remove(ticket.key);
            if (entry.orderPrev == null) playerShotProductionHead = entry.orderNext;
            else entry.orderPrev.orderNext = entry.orderNext;
            if (entry.orderNext == null) playerShotProductionTail = entry.orderPrev;
            else entry.orderNext.orderPrev = entry.orderPrev;
            if (playerShotProductionCursor == entry)
                playerShotProductionCursor = entry.orderNext ?? playerShotProductionHead;
            entry.orderPrev = entry.orderNext = null;
            if (entry.local != null)
            {
                playerShotLocalReserved--;
                PlayerShot local;
                Projectile projectile = entry.local.frame.projectile;
                if (!ReferenceEquals(projectile, null) && localPlayerShots.TryGetValue(projectile, out local)
                    && ReferenceEquals(local, entry.local) && local.productionLease == ticket.lease) localPlayerShots.Remove(projectile);
                pendingPlayerShotEnds.Remove(entry.id);
                int index = entry.replayListIndex;
                if (index >= 0)
                {
                    List<PlayerShotProductionEntry> replays = entry.context.replayEntries;
                    if (replays.Count != pendingPlayerShotReplays.Count || index >= replays.Count
                        || !ReferenceEquals(replays[index], entry))
                    {
                        entry.context.ClearReplayEntries();
                        pendingPlayerShotReplays.Clear();
                    }
                    else
                    {
                        int last = replays.Count - 1;
                        if (index != last)
                        {
                            var moved = replays[last];
                            replays[index] = moved;
                            moved.replayListIndex = index;
                            pendingPlayerShotReplays[index] = moved.local;
                        }
                        replays.RemoveAt(last);
                        pendingPlayerShotReplays.RemoveAt(last);
                    }
                    entry.replayListIndex = -1;
                }
            }
            else playerShotRelayCounts[entry.slot]--;
            productionPool.Detach(entry);
        }

        // Caller holds a pin through every native read and the subsequent map cleanup.
        private void EndPlayerShotProduction(PlayerShotProductionEntry.EntryTicket ticket, bool captureFinalPosition = false)
        {
            var entry = ticket.entry;
            if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry) || entry.ended) return;
            var shot = entry.local;
            Projectile projectile = shot.frame.projectile;
            if (captureFinalPosition && projectile != null && projectile.Owner == entry.context.player
                && !PlayerShotTrackedByWorld(projectile))
            {
                try
                {
                    tk2dBaseSprite sprite = PlayerShotSprite(projectile);
                    if (sprite != null || shot.frame.kind == CompatShotShell.Kind)
                    {
                        Vector3 position = sprite != null ? sprite.transform.position : projectile.transform.position;
                        if (IsFinite(position.x) && IsFinite(position.y) && IsFinite(position.z)
                            && position.sqrMagnitude <= 1e10f && ticket.Matches(this) && !entry.ended
                            && PlayerShotProductionEntryCurrent(entry)) shot.frame.position = position;
                    }
                }
                catch (Exception error) { ShotDropLog("terminal-position", error.Message); }
            }
            if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry) || entry.ended) return;
            // #246：终值姿态沿用最后一次采样的 sampleMillis（不重打；≤1 帧误差由 motion.Add 的
            // coalesce 吸收）。0x78 头的 [20..23] 另取结束批构建时刻，仅诊断/保序。
            // Repeated final poses must not restart the receiver's extrapolation.
            shot.frame.velocity = Vector2.zero;
            shot.frame.flags |= PlayerShotTerminalReplay;
            entry.ended = true;
            entry.version++;
            entry.sendDecision = PlayerShotSendDecision.Full;
            entry.replayUntil = Time.unscaledTime + PlayerShotReplayWindow;
            float endedAt = Time.unscaledTime;
            // The model may have scheduled a 250 ms keepalive. Wake it for the
            // 200 ms final-pose replay before handing off the end to each recipient.
            entry.WakeTargets(endedAt);
            shot.replayUntil = entry.replayUntil;
            pendingPlayerShotEnds[shot.frame.id] = entry.replayUntil;
            if (pendingPlayerShotReplays.Count != entry.context.replayEntries.Count)
            {
                entry.context.ClearReplayEntries();
                pendingPlayerShotReplays.Clear();
            }
            entry.replayListIndex = pendingPlayerShotReplays.Count;
            entry.context.replayEntries.Add(entry);
            pendingPlayerShotReplays.Add(shot);
        }

        private void EnqueuePlayerShotRelay(byte[] packet, PlayerShotOwnerLease owner,
            PlayerShotProductionTarget sourceIdentity, bool ending, PlayerShotProductionEntry.AdmittedRows acceptedRows)
        {
            if (!PreparePlayerShotProduction() || !PlayerShotOwnerCurrent(owner)
                || !PlayerShotTargetIdentityCurrent(sourceIdentity) || !ReferenceEquals(sourceIdentity.peer, owner.owner)) return;
            Peer origin = sourceIdentity.peer;
            PlayerShotProductionContext context = playerShotProductionContext;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            uint sampleMillis = BitConverter.ToUInt32(packet, PlayerShotSourceOffset);
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = PlayerShotHeaderSize + i * (ending ? 4 : PlayerShotRecordSize);
                uint id = BitConverter.ToUInt32(packet, offset);
                if (id == 0 || !acceptedRows.Test(i)) continue;
                ulong key = PlayerShotKey(owner.slot, id);
                if (!ending && IsTeammateShotEnded(owner.slot, id)) continue;
                float observedAt = ending ? Time.unscaledTime : acceptedRows.receivedAt;
                float age = Time.unscaledTime - observedAt;
                if (!ending && (!IsFinite(age) || age < 0 || age >= PlayerShotQueuedPoseLifetime))
                { playerShotProductionExpired++; continue; }
                PlayerShotProductionEntry entry;
                if (playerShotProduction.TryGetValue(key, out entry))
                {
                    var prior = entry.Ticket;
                    if (!PlayerShotProductionEntryCurrent(entry))
                    {
                        RemovePlayerShotProduction(prior);
                        entry = null;
                    }
                }
                if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotOwnerCurrent(owner)
                    || !PlayerShotTargetIdentityCurrent(sourceIdentity)) return;
                bool creating = entry == null;
                if (creating)
                {
                    if (ending)
                    {
                        // No outstanding pose: a stand-alone end needs no production slot.
                        for (int slot = 1; slot <= MaxPeers; slot++)
                        {
                            var target = PlayerShotRecipient(slot, origin);
                            if (target != null) QueuePlayerShotEnd(target, owner, sourceIdentity, id,
                                sequence, sampleMillis, false);
                        }
                        continue;
                    }
                    // One source cannot consume the three other shares (including local capture).
                    if (playerShotRelayCounts[owner.slot] >= PlayerShotLocalCapacity)
                    { shotCapture.RecordCapacityDrop(); continue; }
                    entry = productionPool.Reserve(key, false);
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
                        CapturePlayerShotTargets(entry, origin);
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
                        Array.Copy(packet, offset, entry.record, 0, PlayerShotRecordSize);
                        entry.hasRecord = true;
                        entry.relaySequence = sequence;
                        entry.sampleMillis = sampleMillis;
                        entry.observedAt = observedAt;
                        entry.version++;
                        if ((entry.record[9] & PlayerShotTerminalReplay) == 0)
                            foreach (var accepted in playerShotAcceptedRecipients)
                            {
                                if (!PlayerShotTargetIdentityCurrent(accepted) || !entry.CanPresentTo(accepted.peer)
                                    || ReferenceEquals(accepted.peer, origin) || accepted.peer.recoveryRequired
                                    || accepted.peer.transportRecoveryPending) continue;
                                if (!entry.AcceptTarget(accepted)) shotCapture.RecordCapacityDrop();
                            }
                    }
                    if (creating && !AddPlayerShotProduction(entry)) continue;
                }
                finally
                {
                    if (creating) productionPool.AbortReserved(ticket);
                    productionPool.Unpin(ticket);
                }
            }
        }

        private void ProcessPlayerShotCaptureCandidates()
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
                if (!ReferenceEquals(candidate.context, context) || !PlayerShotProductionContextCurrent(candidate.context)) continue;
                if (age < 0 || age >= PlayerShotQueuedPoseLifetime || candidate.projectile == null
                    || !candidate.projectile.gameObject.activeInHierarchy)
                { playerShotProductionExpired++; continue; }
                CaptureLocalPlayerShot(candidate.projectile);
            }
        }

        private void RescanPlayerShotCandidates()
        {
            var context = playerShotProductionContext;
            int count = Math.Min(PlayerShotCaptureBudget, StaticReferenceManager.AllProjectiles.Count);
            for (int i = 0; i < count; i++)
            {
                if (StaticReferenceManager.AllProjectiles.Count == 0) break;
                if (playerShotRescanCursor >= StaticReferenceManager.AllProjectiles.Count) playerShotRescanCursor = 0;
                Projectile projectile = StaticReferenceManager.AllProjectiles[playerShotRescanCursor++];
                if (projectile != null && projectile.gameObject.activeInHierarchy) CaptureLocalPlayerShot(projectile);
                if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(context)) return;
            }
        }

        private void RemoveLocalPlayerShotMapping(PlayerShotProductionEntry.EntryTicket ticket)
        {
            var shot = ticket.entry.local;
            if (shot == null || shot.productionLease != ticket.lease) return;
            Projectile projectile = shot.frame.projectile;
            PlayerShot captured;
            if (!ReferenceEquals(projectile, null) && localPlayerShots.TryGetValue(projectile, out captured)
                && ReferenceEquals(captured, shot) && captured.productionLease == ticket.lease) localPlayerShots.Remove(projectile);
        }

        private void RetireLocalPlayerShotWithoutReplay(PlayerShotProductionEntry.EntryTicket ticket, float now)
        {
            var entry = ticket.entry;
            if (!ticket.Matches(this) || entry.local == null) return;
            EndPlayerShotProduction(ticket);
            if (!ticket.Matches(this) || !entry.ended || !PlayerShotProductionEntryCurrent(entry)) return;
            entry.replayUntil = now;
            entry.local.replayUntil = now;
            pendingPlayerShotEnds[entry.id] = now;
            RemoveLocalPlayerShotMapping(ticket);
        }

        private bool UpdatePlayerShotProductionEntry(PlayerShotProductionEntry.EntryTicket ticket)
        {
            var entry = ticket.entry;
            if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry))
            { RemovePlayerShotProduction(ticket); playerShotProductionRetired++; return false; }
            float now = Time.unscaledTime;
            if (entry.local != null && !entry.ended)
            {
                Projectile projectile = entry.local.frame.projectile;
                if (projectile != null && (projectile.Owner != entry.context.player
                    || PlayerShotTrackedByWorld(projectile)))
                {
                    RetireLocalPlayerShotWithoutReplay(ticket, now);
                    return UpdatePlayerShotDeliveries(ticket, now);
                }
                if (projectile == null || !projectile.gameObject.activeInHierarchy
                    || (entry.local.frame.kind != CompatShotShell.Kind && PlayerShotSprite(projectile) == null))
                {
                    if (ticket.Matches(this) && !entry.ended) ForgetLocalPlayerShot(projectile);
                }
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
                    if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry)) return false;
                    if (entry.ended) return UpdatePlayerShotDeliveries(ticket, now);
                    if (!valid || projectile == null || projectile.Owner != entry.context.player || PlayerShotTrackedByWorld(projectile))
                    {
                        shotCapture.RecordInvalidFrame();
                        RetireLocalPlayerShotWithoutReplay(ticket, now);
                        return UpdatePlayerShotDeliveries(ticket, now);
                    }
                    entry.observedAt = now;
                    // #246：与上面的 ReadLocalPlayerShot 同一 tick 打戳；重放帧沿用该值，不重打。
                    entry.sampleMillis = SourceMillisNow();
                    entry.version++;
                    if (!IsClient)
                        foreach (PlayerShotProductionTarget accepted in playerShotAcceptedRecipients)
                        {
                            if (!PlayerShotTargetIdentityCurrent(accepted) || !entry.CanPresentTo(accepted.peer)
                                || accepted.peer.recoveryRequired || accepted.peer.transportRecoveryPending) continue;
                            if (!entry.AcceptTarget(accepted)) shotCapture.RecordCapacityDrop();
                        }
                    // #247：首采样判定资格（RF-3），此后每采样点算发送决策（ended/replay 不进这里，RF-4）。
                    if (entry.modelPending) SeedPlayerShotModel(ticket);
                    else if (entry.modelLinear) UpdatePlayerShotModelDecision(entry, now);
                }
            }
            if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry)) return false;
            if (!entry.ended && (now < entry.observedAt || now - entry.observedAt >= PlayerShotQueuedPoseLifetime))
            { RemovePlayerShotProduction(ticket); playerShotProductionExpired++; return false; }
            return UpdatePlayerShotDeliveries(ticket, now);
        }

        private bool UpdatePlayerShotDeliveries(PlayerShotProductionEntry.EntryTicket ticket, float now)
        {
            var entry = ticket.entry;
            bool due = entry.ended && now >= entry.replayUntil;
            bool complete = due;
            for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
            {
                var target = entry.GetTarget(targetIndex);
                if (!PlayerShotTargetIdentityCurrent(target.destination) || !target.birthSent
                    && (target.peer.recoveryRequired || target.peer.transportRecoveryPending)) target.retired = true;
                if (!target.retired && entry.neutralShell && !target.peer.playerShotShell) target.retired = true;
                if (due && !target.retired)
                {
                    if (PendingPlayerShotRelayBirth(entry, target, now)) complete = false;
                    else
                    {
                        QueuePlayerShotEnd(target.destination, entry.owner, entry.origin, entry.id,
                            entry.endSequence, entry.endSampleMillis, entry.neutralShell);
                        target.retired = true;
                    }
                }
                entry.SetTarget(targetIndex, target);
            }
            if (complete) { RemovePlayerShotProduction(ticket); return false; }
            return true;
        }

        private static bool PlayerShotLocalFrameValid(PlayerShot shot)
        {
            NetworkProjectile frame = shot.frame;
            return frame != null && frame.id != 0 && frame.kind >= 1 && frame.kind <= CompatShotShell.Kind
                && (frame.flags & ~15) == 0 && IsFinite(frame.position.x) && IsFinite(frame.position.y)
                && IsFinite(frame.position.z) && IsFinite(frame.velocity.x) && IsFinite(frame.velocity.y)
                && IsFinite(frame.angle) && IsFinite(frame.scale.x) && IsFinite(frame.scale.y)
                && IsFinite(shot.height) && frame.position.sqrMagnitude <= 1e10f
                && frame.velocity.sqrMagnitude <= 1e10f && Mathf.Abs(frame.scale.x) <= 100f
                && Mathf.Abs(frame.scale.y) <= 100f && Mathf.Abs(shot.height) <= 1000f;
        }

        private bool PlayerShotTargetCurrent(PlayerShotProductionEntry entry, PlayerShotProductionEntry.Delivery target)
        {
            return !target.retired && PlayerShotProductionEntryCurrent(entry) && PlayerShotTargetIdentityCurrent(target.destination)
                && entry.CanPresentTo(target.peer)
                && !target.peer.recoveryRequired && !target.peer.transportRecoveryPending;
        }

        private static bool PendingPlayerShotRelayBirth(PlayerShotProductionEntry entry,
            PlayerShotProductionEntry.Delivery target, float now)
        {
            return entry.local == null && entry.ended && entry.hasRecord
                && (entry.record[9] & PlayerShotTerminalReplay) != 0 && !target.birthSent
                && now >= entry.observedAt && now - entry.observedAt < PlayerShotQueuedPoseLifetime;
        }

        private static bool PlayerShotTargetDue(PlayerShotProductionEntry entry, PlayerShotProductionEntry.Delivery target,
            float now)
        {
            if (entry.local == null && entry.ended)
                return PendingPlayerShotRelayBirth(entry, target, now) && now >= target.nextFrameAt;
            if (!entry.ended && entry.modelLinear)
                // The shared model anchor can be newer than this recipient's last success.
                // Corrections bypass the timer; a given sample still gets only one attempt.
                return entry.version != target.attemptedFrameVersion
                    && (entry.sendDecision == PlayerShotSendDecision.Correction
                        || (now >= target.nextFrameAt && (!target.birthSent
                            || entry.sendDecision != PlayerShotSendDecision.None
                            || now - target.lastFrameSentAt >= PlayerShotModelKeepaliveSeconds)));
            return (!entry.ended || now < entry.replayUntil) && now >= target.nextFrameAt
                && (!target.birthSent || entry.version != target.sentVersion || entry.ended);
        }

        private static bool SamePlayerShotTarget(PlayerShotProductionTarget first, PlayerShotProductionTarget second)
        {
            PlayerShotRoute left = first.route, right = second.route;
            return ReferenceEquals(left, right) || (ReferenceEquals(left.peer, right.peer) && left.handle.Equals(right.handle)
                && left.slot == right.slot && left.binding == right.binding && left.generation == right.generation
                && left.participant == right.participant && ReferenceEquals(left.identity, right.identity)
                && left.identityBinding == right.identityBinding && left.identityParticipant == right.identityParticipant);
        }

        private byte[] BuildPlayerShotProductionBatch(List<PlayerShotProductionEntry> entries,
            bool acceptsShell, byte[] packet)
        {
            if (entries == null || entries.Count == 0 || entries.Count > 20) return null;
            PlayerShotProductionEntry first = entries[0];
            if (first.local != null)
            {
                List<PlayerShot> shots = playerShotLocalScratch;
                shots.Clear();
                foreach (PlayerShotProductionEntry entry in entries) shots.Add(entry.local);
                // #246：整批共用 first 的源采样时刻；同批已由 Flush 分组保证 sampleMillis 相同。
                return BuildPlayerShotPacket(shots, 0, shots.Count, first.sampleMillis, acceptsShell, packet);
            }
            WritePlayerShotHeader(packet, MsgPlayerShots, entries.Count, first.owner, first.relaySequence, first.sampleMillis);
            for (int i = 0; i < entries.Count; i++)
            {
                if (!entries[i].hasRecord) return null;
                int at = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                Array.Copy(entries[i].record, 0, packet, at, PlayerShotRecordSize);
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

        private readonly PlayerShotEndQueue[] playerShotEndQueues = new PlayerShotEndQueue[MaxPeers + 1];
        // One wire ID may acknowledge several queued retries.
        private const int PlayerShotEndBatchLimit = 240;
        private readonly int[] playerShotEndIndices = new int[PlayerShotProductionCapacity];
        private readonly HashSet<uint> playerShotEndBatchIds = new HashSet<uint>();
        private bool sendingPlayerShotEnds;
        private int playerShotEndFirstSlot, playerShotEndRetrySlot;

        private bool PlayerShotEndOwnerCurrent(PendingPlayerShotEnd row)
        {
            return row.origin == null ? ReferenceEquals(row.owner, localPlayerShotOwner)
                : PlayerShotOwnerCurrent(row.owner) && PlayerShotTargetIdentityCurrent(row.origin);
        }

        private void PrunePlayerShotEnds(PlayerShotEndQueue queue, float now)
        {
            if (!PlayerShotTargetIdentityCurrent(queue.destination))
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
                    || !PlayerShotEndOwnerCurrent(row)) continue;
                if (keep != i) rows[keep] = row;
                keep++;
            }
            if (keep < rows.Count) rows.RemoveRange(keep, rows.Count - keep);
            if (keep == 0) queue.destination = null;
        }

        private void QueuePlayerShotEnd(PlayerShotProductionTarget destination, PlayerShotOwnerLease owner,
            PlayerShotProductionTarget origin, uint id, uint sequence, uint sampleMillis, bool neutralShell)
        {
            var peer = destination.peer;
            if (peer.transportRecoveryPending) return;
            var queue = playerShotEndQueues[destination.slot];
            if (queue == null) playerShotEndQueues[destination.slot] = queue = new PlayerShotEndQueue();
            if (queue.destination != null && !SamePlayerShotTarget(queue.destination, destination)) queue.Clear();
            if (queue.rows.Count == PlayerShotProductionCapacity && !playerShotProductionActive)
                PrunePlayerShotEnds(queue, Time.unscaledTime);
            if (queue.rows.Count == PlayerShotProductionCapacity)
            {
                // Use the existing between-ticks recovery path for this exact connection.
                shotCapture.RecordCapacityDrop();
                peer.transportRecoveryPending = true;
                pendingTransportRecovery[destination.handle] = peer;
                queue.Clear();
                return;
            }
            if (queue.destination == null) queue.destination = destination;
            queue.rows.Add(new PendingPlayerShotEnd { owner = owner, origin = origin, id = id,
                sequence = sequence, sampleMillis = sampleMillis, neutralShell = neutralShell, nextAttemptAt = Time.unscaledTime });
        }

        private int FlushPlayerShotEnds(int limit, bool firstOnly, int retryMask, out int retries)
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
                    if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(context))
                        return attempts;
                    var recipient = queue.destination;
                    if (!PlayerShotTargetIdentityCurrent(recipient) || recipient.peer.recoveryRequired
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
                    if (first < 0 || !PlayerShotEndOwnerCurrent(rows[first])) continue;
                    if (firstOnly && rows[first].sent)
                    {
                        retries |= bit;
                        continue;
                    }
                    if (retrying) playerShotEndRetrySlot = (slot + 1) % playerShotEndQueues.Length;
                    else playerShotEndFirstSlot = (slot + 1) % playerShotEndQueues.Length;
                    if (SendPlayerShotEndBatch(queue, first, now)) active |= bit;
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

        private bool SendPlayerShotEndBatch(PlayerShotEndQueue queue, int first, float now)
        {
            // Preserve the selected indices across synchronous transport callbacks.
            if (sendingPlayerShotEnds) return false;
            sendingPlayerShotEnds = true;
            try { return SendPlayerShotEndBatchCore(queue, first, now); }
            finally { sendingPlayerShotEnds = false; }
        }

        private bool SendPlayerShotEndBatchCore(PlayerShotEndQueue queue, int first, float now)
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
                row.nextAttemptAt = now + ProjectileSnapshotInterval;
                rows[index] = row;
            }
            if (ids.Count == 0) return false;
            var inner = playerShotBatchBuffer;
            if (head.origin == null)
            {
                if (BuildPlayerShotEndsPacket(ids, head.owner, inner) == null) return false;
            }
            else
            {
                WritePlayerShotHeader(inner, MsgPlayerShotEnds, ids.Count, head.owner, head.sequence, head.sampleMillis);
                for (int i = 0; i < ids.Count; i++)
                    ProjectileWire.WriteUInt32(inner, PlayerShotHeaderSize + i * 4, ids[i]);
            }
            var packet = EnvelopeCodec.RentForSend(inner, PlayerShotHeaderSize + ids.Count * 4, WireProtocol.ScopeFloor,
                (ushort)head.owner.floor, head.owner.epoch, head.owner.session, head.owner.binding);
            SendResult result;
            try { result = TrySendTo(packet, recipient.handle); }
            catch (Exception error)
            {
                playerShotProductionSendFailures++;
                ShotDropLog("production-end", error.Message);
                return false;
            }
            finally { EnvelopeCodec.ReturnAfterSend(packet); }
            if (result != SendResult.Sent)
            {
                if (result == SendResult.WouldBlock || result == SendResult.NotConnected) playerShotProductionWouldBlock++;
                else playerShotProductionSendFailures++;
                return false;
            }
            playerShotEndsSent += ids.Count;
            // A synchronous callback may have retired the session, route or source.
            if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(context)
                || !ReferenceEquals(recipient, queue.destination) || !PlayerShotTargetIdentityCurrent(recipient)
                || recipient.peer.recoveryRequired || recipient.peer.transportRecoveryPending
                || !PlayerShotEndOwnerCurrent(head)) return false;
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

        private void FlushPlayerShotProduction(List<PlayerShotProductionEntry.EntryTicket> window, int poseReserve = MaxPeers)
        {
            // Each recipient still gets its own header/sequence, admission and send outcome.
            // Reuse only the encoded body of an identical fan-out batch in this flush.
            byte[] batchBuffer = playerShotBatchBuffer, previousFull = playerShotPreviousBatchBuffer;
            int previousFullLength = 0, previousPackedLength = 0;
            int previousBatchCount = 0;
            bool previousAcceptsShell = false;
            List<PlayerShotProductionEntry> batch = playerShotBatchScratch;
            var sendTickets = playerShotTargetScratch;
            var previousTickets = playerShotPreviousBatchEntries;
            var previousVersions = playerShotVersionScratch;
            // Charge actual first sends, then send due poses before filling the slack
            // with repeats. Rotate up to one spare per peer even under full load.
            int retries;
            bool havePoses = window.Count != 0;
            bool crowded = localPlayerShots.Count > PlayerShotProductionScanBudget;
            int pass = FlushPlayerShotEnds(havePoses ? PlayerShotSendBudget - poseReserve : PlayerShotSendBudget,
                havePoses, 0, out retries);
            int poseLimit = retries == 0 ? PlayerShotSendBudget : Math.Max(pass + poseReserve, PlayerShotSendBudget - MaxPeers);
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
                    if (!ticket.Matches(this)) continue;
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
                            && entry.local != null && !entry.ended;
                        if (waiting) due = target.birthQueuedAt;
                        int tier = (live || waiting) && selectionTime - due >= PlayerShotRenewAge ? 4
                            : target.birthSent ? 0 : (target.attemptedFrameVersion == 0 ? 3 : 1);
                        if (tier < bestTier || (tier == bestTier && due >= earliest)) continue;
                        if (!PlayerShotTargetCurrent(entry, target)) continue;
                        bestTier = tier;
                        firstIndex = index;
                        recipient = target.destination;
                        earliest = due;
                    }
                }
                if (firstIndex < 0) break;
                var firstTicket = window[firstIndex];
                if (!firstTicket.Matches(this)) return;
                var first = firstTicket.entry;
                batch.Clear();
                for (int candidate = 0; candidate < window.Count; candidate++)
                {
                    var ticket = window[(firstIndex + candidate) % window.Count];
                    if (!ticket.Matches(this)) continue;
                    var entry = ticket.entry;
                    if (entry.slot != first.slot || !ReferenceEquals(entry.owner, first.owner)
                        || (entry.local == null) != (first.local == null)
                        || (entry.local == null && (!entry.hasRecord || entry.relaySequence != first.relaySequence))
                        // #246：本地条目按源采样时刻同包（跨帧积压拆多包）；中继条目已由同 sequence 隐含同批。
                        || (entry.local != null && entry.sampleMillis != first.sampleMillis)) continue;
                    for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
                    {
                        var target = entry.GetTarget(targetIndex);
                        if (!SamePlayerShotTarget(target.destination, recipient) || !PlayerShotTargetDue(entry, target, selectionTime)
                            || !PlayerShotTargetCurrent(entry, target)) continue;
                        sendTickets[batch.Count] = new PlayerShotProductionEntry.SendTicket {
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
                long encodeStart = PlayerShotModel.Diag ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
                bool acceptsShell = recipient.peer.playerShotShell;
                int innerLength = PlayerShotHeaderSize + batch.Count * PlayerShotRecordSize;
                bool reuse = batch.Count == previousBatchCount && acceptsShell == previousAcceptsShell
                    && previousFullLength == innerLength;
                for (int i = 0; reuse && i < batch.Count; i++)
                    reuse = ReferenceEquals(batch[i], previousTickets[i].entry)
                        && sendTickets[i].entry.lease == previousTickets[i].lease
                        && sendTickets[i].entry.key == previousTickets[i].key
                        && sendTickets[i].version == previousVersions[i]
                        && (batch[i].local == null || ReferenceEquals(batch[i].local.ownerLease, localPlayerShotOwner));
                byte[] inner;
                if (reuse)
                {
                    if (!PlayerShotProductionEntryCurrent(first)) return;
                    inner = previousPackedLength != 0 ? playerShotPackedBuffer : previousFull;
                    if (first.local != null)
                    {
                        // Local headers allocate a fresh nonzero sequence; relays retain the source sequence.
                        inner = BuildPlayerShotHeader(MsgPlayerShots, batch.Count, PlayerShotRecordSize, first.sampleMillis, inner);
                        if (inner == null || !ReferenceEquals(first.owner, localPlayerShotOwner)) return;
                    }
                    else WritePlayerShotHeader(inner, MsgPlayerShots, batch.Count, first.owner, first.relaySequence, first.sampleMillis);
                    if (previousPackedLength != 0)
                    {
                        inner[6] |= 0x80;
                        innerLength = previousPackedLength;
                    }
                }
                else
                {
                    inner = BuildPlayerShotProductionBatch(batch, acceptsShell, batchBuffer);
                    if (inner == null || !PlayerShotProductionEntryCurrent(first)) return;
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
                        previousPackedLength = ProjectileWire.GetPackedRecordsLength(inner, PlayerShotHeaderSize, out mask);
                        if (previousPackedLength != 0)
                        {
                            ProjectileWire.PackRecordsInto(inner, PlayerShotHeaderSize, mask, playerShotPackedBuffer, previousPackedLength);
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
                    if (encodeStart != 0L) playerShotModelEncodeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - encodeStart;
                    now = Time.unscaledTime;
                    for (int i = 0; i < batch.Count; i++)
                    {
                        var sent = sendTickets[i];
                        if (!sent.Installed(this)) return;
                        var delivery = batch[i].GetTarget(sent.index);
                        delivery.attemptedFrameVersion = sent.version;
                        // A blocked model renewal gets a retry tick, not a new keepalive lease.
                        delivery.nextFrameAt = now + (batch[i].modelLinear ? ProjectileSnapshotInterval
                            : PlayerShotModelNextInterval(batch[i], localPlayerShots.Count));
                        batch[i].SetTarget(sent.index, delivery);
                    }
                    try { result = TrySendTo(packet, recipient.handle); }
                    catch (Exception error)
                    {
                        playerShotProductionSendFailures++;
                        ShotDropLog("production-send", error.Message);
                        if (!firstTicket.Matches(this) || !PlayerShotProductionEntryCurrent(first)
                            || !PlayerShotTargetIdentityCurrent(recipient) || recipient.peer.recoveryRequired
                            || recipient.peer.transportRecoveryPending) return;
                        continue;
                    }
                }
                finally { EnvelopeCodec.ReturnAfterSend(packet); }

                // Physical acceptance is distinct from credit to the current payload and delivery.
                if (result == SendResult.Sent) playerShotFramesSent += batch.Count;
                else if (result == SendResult.WouldBlock || result == SendResult.NotConnected) playerShotProductionWouldBlock++;
                else playerShotProductionSendFailures++;
                bool canFanOut = firstTicket.Matches(this) && PlayerShotProductionEntryCurrent(first)
                    && PlayerShotTargetIdentityCurrent(recipient) && !recipient.peer.recoveryRequired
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
                    if (!sent.Installed(this)) continue;
                    // The first entry and recipient were just checked after transport.
                    if (i == 0 && ReferenceEquals(sent.destination, recipient))
                    {
                        if (!canFanOut || !entry.CanPresentTo(recipient.peer)) continue;
                    }
                    else if (!PlayerShotTargetCurrent(entry, entry.GetTarget(sent.index)) || !sent.Installed(this)) continue;
                    var delivery = entry.GetTarget(sent.index);
                    delivery.birthSent = true;
                    delivery.lastFrameSentAt = now;
                    if (entry.modelLinear) delivery.nextFrameAt = now + PlayerShotModelNextInterval(entry, localPlayerShots.Count);
                    delivery.sentVersion = sent.version;
                    if (sent.wasReplay) playerShotReplayFramesSent++;
                    batch[credited++] = entry;
                    entry.SetTarget(sent.index, delivery);
                }
                if (credited > 0)
                {
                    if (credited < batch.Count) batch.RemoveRange(credited, batch.Count - credited);
                    PlayerShotModelNoteBatchSent(batch, now, packetLength);
                }
                if (!canFanOut) return;
            }
            if (retries != 0 && pass < PlayerShotSendBudget)
                FlushPlayerShotEnds(PlayerShotSendBudget - pass, false, retries, out retries);
        }

        // ===== #247 hybrid-player-linear：发送端模型弹（资格首采样判定 / 稀疏决策 / 计数） =====

        // 首个生产采样（RF-3）：此处 frame 已由 ReadLocalPlayerShot 写入当前速度（捕获同帧 Velocity 尚未写）。
        // 资格失败或 v=0 => 永久非模型（不重试，避免抖动），走现行 50ms 全记录；成功则锚定并立刻发创建描述。
        private void SeedPlayerShotModel(PlayerShotProductionEntry.EntryTicket ticket)
        {
            var entry = ticket.entry;
            ulong version = entry.version;
            PlayerShot shot = entry.local;
            if (shot == null || shot.frame == null || entry.ended || PlayerShotModel.Legacy) return;
            NetworkProjectile frame = shot.frame;
            Projectile prefab = ResolvePlayerShotPrefab(frame);
            if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry) || entry.ended || version != entry.version) return;
            bool eligible = PlayerShotModelEligible(frame, prefab, frame.projectile);
            if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry) || entry.ended || version != entry.version) return;
            bool bounce = eligible && (PlayerShotHasBounceModifier(prefab) || PlayerShotHasBounceModifier(frame.projectile));
            if (!ticket.Matches(this) || !PlayerShotProductionEntryCurrent(entry) || entry.ended || version != entry.version) return;
            entry.modelPending = false;
            if (eligible)
            {
                float vx = frame.velocity.x, vy = frame.velocity.y;
                if (IsFinite(vx) && IsFinite(vy) && vx * vx + vy * vy > 0.000001f)
                {
                    entry.modelLinear = true;
                    entry.modelWarmupsLeft = PlayerShotModelWarmupCount;
                    entry.modelAllowsBounceReanchor = bounce;
                    entry.modelBounceReanchorCount = 0;
                    entry.modelLastReanchorAt = -10f;
                    entry.modelAnchorVx = vx;
                    entry.modelAnchorVy = vy;
                    entry.model.Seed(SourceClock.ToSeconds(entry.sampleMillis), frame.position.x,
                        frame.position.y, frame.position.z, vx, vy);
                    entry.modelHasSentSnapshot = false;
                    entry.sendDecision = PlayerShotSendDecision.Warmup;   // 首条=创建描述
                    return;
                }
            }
            entry.modelLinear = false;
            entry.modelAllowsBounceReanchor = false;
            playerShotModelIneligible++;
            entry.sendDecision = PlayerShotSendDecision.Full;
        }

        // 每个生产采样点重算决策：外观/角度/位置偏差 => 即时修正；250ms 无变化 => 保活；速度明显变化 => 离散反弹重锚或单向退模。
        private void UpdatePlayerShotModelDecision(PlayerShotProductionEntry entry, float now)
        {
            PlayerShot shot = entry.local;
            entry.sendDecision = PlayerShotSendDecision.None;
            entry.modelCorrectionVisual = false;
            entry.modelCorrectionAngle = false;
            entry.modelCorrectionPosition = false;
            if (shot == null || shot.frame == null) { entry.modelLinear = false; return; }
            NetworkProjectile frame = shot.frame;
            if (PlayerShotVelocityChanged(frame.velocity.x, frame.velocity.y, entry.modelAnchorVx, entry.modelAnchorVy))
            {
                float vx = frame.velocity.x, vy = frame.velocity.y;
                bool canReanchor = entry.modelAllowsBounceReanchor
                    && entry.modelBounceReanchorCount < PlayerShotModelMaxBounceReanchors
                    && (now - entry.modelLastReanchorAt) >= PlayerShotModelMinBounceReanchorInterval
                    && IsFinite(vx) && IsFinite(vy) && vx * vx + vy * vy > 0.000001f;
                if (canReanchor)
                {
                    entry.modelBounceReanchorCount++;
                    entry.modelLastReanchorAt = now;
                    entry.modelWarmupsLeft = 2;
                    entry.modelCorrectionPosition = true;
                    entry.sendDecision = PlayerShotSendDecision.Correction;
                    playerShotModelBounceReanchors++;
                    entry.WakeTargets(now);
                    return;
                }
                entry.modelLinear = false;
                playerShotModelDemotions++;
                entry.sendDecision = PlayerShotSendDecision.Full;   // 当帧补一条全记录锚点，此后全记录按密度降频
                entry.WakeTargets(now);
                return;
            }
            bool visual = entry.modelHasSentSnapshot && PlayerShotAppearanceChanged(frame.spriteId, frame.flags,
                frame.scale.x, frame.scale.y, shot.height, PlayerShotModelColorKey(shot.color),
                entry.modelSentSpriteId, entry.modelSentFlags, entry.modelSentScaleX, entry.modelSentScaleY,
                entry.modelSentHeight, entry.modelSentColor);
            bool angle = entry.modelHasSentSnapshot
                && PlayerShotAngleDelta(frame.angle, entry.modelSentAngle) > PlayerShotModelAngleThreshold;
            float speed = (float)Math.Sqrt((double)(frame.velocity.x * frame.velocity.x + frame.velocity.y * frame.velocity.y));
            bool position = entry.modelHasSentSnapshot
                && entry.model.Deviation(frame.position.x, frame.position.y, SourceClock.ToSeconds(entry.sampleMillis))
                    > PlayerShotCorrectionThreshold(speed);
            bool warmup = entry.modelWarmupsLeft > 0;
            bool keepalive = entry.modelHasSentSnapshot
                && now - entry.modelLastSentAt >= PlayerShotModelKeepaliveSeconds;
            PlayerShotSendState state = new PlayerShotSendState {
                modelLive = true, ended = entry.ended, birthSent = entry.modelHasSentSnapshot,
                warmupPending = warmup, appearanceChanged = visual, angleChanged = angle,
                deviationOverThreshold = position, keepaliveDue = keepalive, velocityChanged = false
            };
            entry.sendDecision = DecidePlayerShotSend(state);
            if (entry.sendDecision == PlayerShotSendDecision.Correction)
            {
                entry.modelCorrectionVisual = visual;
                entry.modelCorrectionAngle = angle;
                entry.modelCorrectionPosition = position;
            }
        }

        // 下一包间隔：ended 保持 50ms；非模型按同屏密度自适应（50ms / 75ms / 100ms）；模型弹预热/反弹重锚 50ms、稳态 250ms。
        private static float PlayerShotModelNextInterval(PlayerShotProductionEntry entry, int activeLocalShotCount)
        {
            if (entry == null || entry.ended) return ProjectileSnapshotInterval;
            if (!entry.modelLinear) return PlayerShotNonModelInterval(activeLocalShotCount);
            return entry.sendDecision == PlayerShotSendDecision.Warmup
                || (entry.sendDecision == PlayerShotSendDecision.Correction && entry.modelWarmupsLeft > 0)
                ? PlayerShotModelWarmupSeconds : PlayerShotModelKeepaliveSeconds;
        }

        // 发送成功后按决策计数，并把模型/外观快照重锚到这条已发记录（偏差从此条起算）。
        private void PlayerShotModelNoteBatchSent(List<PlayerShotProductionEntry> batch, float now, int packetLength)
        {
            bool anyModel = false;
            for (int i = 0; i < batch.Count; i++)
            {
                PlayerShotProductionEntry entry = batch[i];
                if (entry == null || entry.local == null || entry.ended || !entry.modelLinear) continue;
                anyModel = true;
                PlayerShotModelNoteSent(entry, now);
            }
            if (anyModel) playerShotModelBytesSent += packetLength;
        }

        private void PlayerShotModelNoteSent(PlayerShotProductionEntry entry, float now)
        {
            playerShotModelFramesSent++;
            if (entry.modelHasSentSnapshot && entry.modelSentVersion == entry.version) return;
            PlayerShot shot = entry.local;
            bool first = !entry.modelHasSentSnapshot;
            if (first) playerShotModelCreated++;
            else if (entry.sendDecision == PlayerShotSendDecision.Warmup) playerShotModelWarmups++;
            else if (entry.sendDecision == PlayerShotSendDecision.Keepalive
                || entry.sendDecision == PlayerShotSendDecision.None) playerShotModelKeepalives++;
            else if (entry.sendDecision == PlayerShotSendDecision.Correction)
            {
                if (entry.modelCorrectionVisual) playerShotModelCorrectionsVisual++;
                if (entry.modelCorrectionAngle) playerShotModelCorrectionsAngle++;
                if (entry.modelCorrectionPosition) playerShotModelCorrectionsPosition++;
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
            entry.modelSentColor = PlayerShotModelColorKey(shot.color);
            entry.modelSentAngle = shot.frame.angle;
        }

        private void TickPlayerShotProduction(float dt)
        {
            if (playerShotProductionActive || playerShotCaptureActive) return;
            playerShotProductionActive = true;
            int resume = 0;
            try
            {
                if (!PreparePlayerShotProduction()) return;
                PlayerShotProductionContext context = playerShotProductionContext;
                float now = Time.unscaledTime;
                // Only under backlog, carry render overshoot smaller than a tick. Allow
                // half a source millisecond of float noise; never bank missed ticks.
                bool crowded = localPlayerShots.Count > PlayerShotProductionScanBudget;
                if (now == playerShotProductionTickAt || (now > playerShotProductionTickAt
                    && (crowded ? now + 0.0005 < playerShotProductionNextAt
                        : now - playerShotProductionTickAt < ProjectileSnapshotInterval))) return;
                playerShotProductionNextAt = (crowded && now > playerShotProductionTickAt
                    && now - playerShotProductionNextAt < ProjectileSnapshotInterval
                    ? playerShotProductionNextAt : now) + ProjectileSnapshotInterval;
                playerShotProductionTickAt = now;
                playerShotLifecycleCounters.ArmSnapshots(ProjectileSnapshotInterval);
                long scanStart = PlayerShotModel.Diag ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
                ProcessPlayerShotCaptureCandidates();
                if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(context)) return;
                RescanPlayerShotCandidates();
                if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(context)) return;
                foreach (var queue in playerShotEndQueues)
                    if (queue != null && queue.destination != null) PrunePlayerShotEnds(queue, now);
                var window = playerShotWindowScratch;
                int scans = Math.Min(PlayerShotProductionScanBudget, playerShotProduction.Count);
                int poseReserve = MaxPeers;
                if (crowded) resume = CollectPlayerShotContinuations(now, out poseReserve);
                for (int i = 0; i < scans && playerShotProductionHead != null; i++)
                {
                    PlayerShotProductionEntry.EntryTicket ticket;
                    if (i < resume)
                    {
                        ticket = playerShotResumeScratch[i].ticket;
                        if (!ticket.Matches(this)) continue;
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
                        bool current = UpdatePlayerShotProductionEntry(ticket);
                        if (!ReferenceEquals(context, playerShotProductionContext) || !PlayerShotProductionContextCurrent(context)) return;
                        if (current && ticket.Matches(this))
                        {
                            window.Add(ticket);
                            entry.inWindow = true;
                            retained = true;
                        }
                    }
                    finally { if (!retained) productionPool.Unpin(ticket); }
                }
                if (scanStart != 0L) playerShotModelScanTicks += System.Diagnostics.Stopwatch.GetTimestamp() - scanStart;
                FlushPlayerShotProduction(window, poseReserve);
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
                    productionPool.Unpin(ticket);
                }
                playerShotWindowScratch.Clear();
                if (resume != 0) Array.Clear(playerShotResumeScratch, 0, resume);
                playerShotProductionActive = false;
            }
        }
    }
}
