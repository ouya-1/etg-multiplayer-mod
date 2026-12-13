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
            public readonly List<PlayerShotProductionEntry> replayEntries = new List<PlayerShotProductionEntry>();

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
            public bool retired, birthSent, endSent;
            public uint sentVersion, attemptedFrameVersion;
            public float nextFrameAt, nextEndAt, firstEndAt;
        }

        private sealed class PlayerShotProductionEntry
        {
            public ulong key;
            public PlayerShotProductionContext context;
            public PlayerShotOwnerLease owner;
            public PlayerShotProductionTarget origin;
            public PlayerShot local;
            public byte[] record;
            public uint relaySequence, endSequence, endSampleMillis;
            public uint id, version;
            // #246：本条目姿态的源采样时刻（Time.unscaledTime ms，与位置读取同 tick）。终值姿态沿用
            // 最后采样时刻（不重打）；同 sampleMillis 的条目才允许同包（Flush 分组）。
            public uint sampleMillis;
            public int slot;
            public float observedAt, replayUntil;
            public bool ended, neutralShell;
            public bool CanPresentTo(Peer peer) { return !neutralShell || peer.playerShotShell; }
            // #247 hybrid-player-linear：本地模型弹状态。capture 后 modelPending=true，首个生产采样判定资格
            // 并锚定；此后每次成功发送重锚并刷新 sent 快照（外观/角度/偏差比较基准）。
            public bool modelPending, modelLinear, modelHasSentSnapshot;
            public uint modelSentVersion;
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
            // MaxPeers = 3；按加入顺序存放，同槽重获时原位替换。
            private PlayerShotProductionTarget target0, target1, target2;
            public int TargetCount { get; private set; }

            public PlayerShotProductionTarget GetTarget(int index)
            {
                return index == 0 ? target0 : index == 1 ? target1 : target2;
            }

            private void SetTarget(int index, PlayerShotProductionTarget target)
            {
                if (index == 0) target0 = target;
                else if (index == 1) target1 = target;
                else target2 = target;
            }

            public void AddTarget(PlayerShotProductionTarget target) { SetTarget(TargetCount++, target); }

            public void AcceptTarget(PlayerShotProductionTarget accepted)
            {
                for (int i = 0; i < TargetCount; i++)
                {
                    PlayerShotProductionTarget current = GetTarget(i);
                    if (current.slot != accepted.slot) continue;
                    if (current.retired || !SamePlayerShotTarget(current, accepted))
                        SetTarget(i, new PlayerShotProductionTarget(accepted.route));
                    return;
                }
                AddTarget(new PlayerShotProductionTarget(accepted.route));
            }
        }

        private sealed class PlayerShotCaptureCandidate
        {
            public Projectile projectile;
            public PlayerShotProductionContext context;
            public float queuedAt;
        }

        private readonly Dictionary<ulong, PlayerShotProductionEntry> playerShotProduction =
            new Dictionary<ulong, PlayerShotProductionEntry>();
        private PlayerShotProductionEntry playerShotProductionHead, playerShotProductionTail, playerShotProductionCursor;
        private readonly Queue<PlayerShotCaptureCandidate> playerShotCaptureCandidates =
            new Queue<PlayerShotCaptureCandidate>();
        private readonly HashSet<Projectile> queuedPlayerShotCaptures = new HashSet<Projectile>();
        private readonly List<PlayerShotProductionEntry> playerShotWindowScratch = new List<PlayerShotProductionEntry>();
        private readonly List<PlayerShotProductionEntry> playerShotBatchScratch = new List<PlayerShotProductionEntry>();
        private readonly List<PlayerShotProductionTarget> playerShotTargetScratch = new List<PlayerShotProductionTarget>();
        private readonly List<uint> playerShotEndScratch = new List<uint>();
        private readonly List<PlayerShot> playerShotLocalScratch = new List<PlayerShot>();
        private readonly uint[] playerShotVersionScratch = new uint[240];
        private readonly byte[] playerShotBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPreviousBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPackedBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly PlayerShotProductionEntry[] playerShotPreviousBatchEntries = new PlayerShotProductionEntry[20];
        private readonly uint[] playerShotPreviousBatchVersions = new uint[20];
        private readonly PlayerShotProductionTarget[] playerShotAcceptedRecipients = new PlayerShotProductionTarget[MaxPeers];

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
                hostTarget = host == null ? null : new PlayerShotProductionTarget(new PlayerShotRoute(host, identity))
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
                if (accepted != null && (!sessionStarted || (!IsClient && !PlayerShotTargetIdentityCurrent(accepted))))
                    playerShotAcceptedRecipients[i] = null;
            }
        }

        private void ClearPlayerShotProduction()
        {
            PruneStalePlayerShotRecipients();
            Array.Clear(playerShotPreviousBatchEntries, 0, playerShotPreviousBatchEntries.Length);
            playerShotProductionRetired += playerShotProduction.Count;
            if (playerShotProductionContext != null) playerShotProductionContext.ClearReplayEntries();
            pendingPlayerShotReplays.Clear();
            playerShotProduction.Clear();
            playerShotProductionHead = playerShotProductionTail = playerShotProductionCursor = null;
            playerShotCaptureCandidates.Clear();
            queuedPlayerShotCaptures.Clear();
            playerShotLocalReserved = 0;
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
            PlayerShotProductionContext context = CapturePlayerShotProductionContext();
            if (!PlayerShotProductionContextCurrent(context)) return false;
            if (playerShotIdNamespace.valid && !SamePlayerShotIdNamespace(playerShotIdNamespace, context))
                nextPlayerShotId = 0;
            playerShotIdNamespace = new PlayerShotIdNamespace {
                valid = true, session = context.session, epoch = context.epoch, binding = context.binding,
                floor = context.floor, slot = context.slot
            };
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

        // #619：客机在 Past 场景里 0x77 上行一条都没有（w63：A send=8 / B recv=8，B send=0 / A recv=0），
        // 而同一端 `Damage credit ... mySlot=1` 记了 554 次 —— 伤害生效、弹丸不呈现。
        // 这一组**按原因各一条**的读数把「卡在哪个早退点」变成可判定的：
        // 首版用单个布尔，被第一发敌人弹（`world-tracked`，本来就应该走 0x30/0x31）占掉了名额
        // （w67 实测），玩家弹的拒绝原因一条都没打出来。改成按原因去重。
        private readonly HashSet<string> beginCaptureDiagReasons = new HashSet<string>();
        private void LogBeginCaptureReject(string reason, Projectile projectile)
        {
            if (!IsClient || !beginCaptureDiagReasons.Add(reason)) return;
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
            return new PlayerShotProductionTarget(new PlayerShotRoute(peer, identity));
        }

        private static bool PlayerShotPeerUnchanged(PlayerShotProductionTarget target)
        {
            return target != null && !target.retired && target.peer != null
                && target.peer.handle.Equals(target.handle) && target.peer.assignedSlot == target.slot
                && target.peer.originBinding == target.route.binding
                && target.peer.connectionGeneration == target.route.generation
                && target.peer.participantId == target.route.participant;
        }

        private PlayerShotProductionTarget AcceptedPlayerShotTarget(Peer peer)
        {
            PlayerShotProductionTarget accepted = playerShotAcceptedRecipients[peer.assignedSlot - 1];
            return PlayerShotPeerUnchanged(accepted) && ReferenceEquals(accepted.peer, peer) ? accepted : null;
        }

        private bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target)
        {
            Peer peer, identity;
            return PlayerShotPeerUnchanged(target)
                && peers.TryGetValue(target.handle, out peer) && ReferenceEquals(peer, target.peer)
                && (IsClient ? target.slot == 0 && target.handle.Equals(manualPeer)
                    && remotePlayers.TryGetValue(0, out identity) && ReferenceEquals(identity, target.route.identity)
                    && identity.handle.Equals(target.handle) && identity.assignedSlot == target.slot
                    && identity.originBinding == target.route.identityBinding && target.route.identityBinding != 0
                    && identity.participantId == target.route.identityParticipant
                    && RemoteIdentityAdmitted(0, target.route.identityBinding, identity)
                    : target.route.binding != 0 && ReferenceEquals(FindPeerBySlot(target.slot), target.peer));
        }

        private void CapturePlayerShotTargets(PlayerShotProductionEntry entry, Peer except)
        {
            if (IsClient)
            {
                PlayerShotProductionTarget host = entry.context.hostTarget;
                if (host != null && entry.CanPresentTo(host.peer))
                    entry.AddTarget(new PlayerShotProductionTarget(host.route));
                return;
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || ReferenceEquals(peer, except) || !entry.CanPresentTo(peer)
                    || peer.recoveryRequired || peer.transportRecoveryPending) continue;
                PlayerShotProductionTarget accepted = AcceptedPlayerShotTarget(peer);
                PlayerShotProductionTarget target = accepted == null ? CapturePlayerShotTarget(peer)
                    : new PlayerShotProductionTarget(accepted.route);
                if (PlayerShotTargetIdentityCurrent(target)) entry.AddTarget(target);
            }
        }

        private void AddPlayerShotProduction(PlayerShotProductionEntry entry)
        {
            playerShotProduction.Add(entry.key, entry);
            entry.orderPrev = playerShotProductionTail;
            if (playerShotProductionTail == null) playerShotProductionHead = entry;
            else playerShotProductionTail.orderNext = entry;
            playerShotProductionTail = entry;
        }

        private bool RegisterPlayerShotProduction(PlayerShot shot, PlayerShotProductionContext context)
        {
            if (!PlayerShotProductionContextCurrent(context) || context != playerShotProductionContext
                || playerShotLocalReserved >= PlayerShotLocalCapacity
                || playerShotProduction.Count >= PlayerShotProductionCapacity) return false;
            PlayerShotProductionEntry entry = new PlayerShotProductionEntry {
                key = PlayerShotKey(context.slot, shot.frame.id), id = shot.frame.id, slot = context.slot,
                context = context, owner = shot.ownerLease, local = shot, version = 1,
                neutralShell = shot.frame.kind == CompatShotShell.Kind,
                observedAt = Time.unscaledTime, sampleMillis = SourceMillisNow(),
                // #247：捕获同帧 Velocity 尚未写（decompiled/Projectile.cs:1411 在 Move() 才写）=> 资格延迟到
                // 首个生产采样判定。不绕过生产间隔（capture 不得重置发送时钟）；创建描述在下一个
                // 生产 tick 随首采样发出（≤50ms，通常≤1~3 帧）。
                modelPending = !PlayerShotModel.Legacy
            };
            CapturePlayerShotTargets(entry, null);
            AddPlayerShotProduction(entry);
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
                    && ReferenceEquals(local, entry.local)) localPlayerShots.Remove(projectile);
                pendingPlayerShotEnds.Remove(entry.id);
                int index = entry.replayListIndex;
                if (index >= 0)
                {
                    List<PlayerShotProductionEntry> replays = entry.context.replayEntries;
                    int last = replays.Count - 1;
                    // 租约切换可能已单独清空 PlayerShot 列表。
                    bool hasShots = pendingPlayerShotReplays.Count != 0;
                    if (index != last)
                    {
                        PlayerShotProductionEntry moved = replays[last];
                        replays[index] = moved;
                        moved.replayListIndex = index;
                        if (hasShots) pendingPlayerShotReplays[index] = moved.local;
                    }
                    replays.RemoveAt(last);
                    if (hasShots) pendingPlayerShotReplays.RemoveAt(last);
                    entry.replayListIndex = -1;
                }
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
                    if (sprite != null || shot.frame.kind == CompatShotShell.Kind)
                    {
                        Vector3 position = sprite != null ? sprite.transform.position : projectile.transform.position;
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
            shot.frame.flags |= PlayerShotTerminalReplay;
            entry.ended = true;
            entry.sendDecision = PlayerShotSendDecision.Full;
            entry.replayUntil = Time.unscaledTime + PlayerShotReplayWindow;
            float endedAt = Time.unscaledTime;
            // RF-4：终值/replay 帧恒为 50ms Full。模型弹最后一次发送可能把 nextFrameAt 推到 250ms，
            // 必须拉回现在，否则 200ms replay 窗内一帧都不发、结束消息先到。nextEndAt 保持原值（0）：
            // ending 到期条件本身已含 now>=replayUntil；先到 replay 后到 end 与 RetireWithoutReplay 的
            // "立即结束"路径都依赖它不被推迟。
            for (int i = 0; i < entry.TargetCount; i++)
                entry.GetTarget(i).nextFrameAt = endedAt;
            shot.replayUntil = entry.replayUntil;
            pendingPlayerShotEnds[shot.frame.id] = entry.replayUntil;
            if (pendingPlayerShotReplays.Count == 0 && entry.context.replayEntries.Count != 0)
                entry.context.ClearReplayEntries();
            entry.replayListIndex = pendingPlayerShotReplays.Count;
            entry.context.replayEntries.Add(entry);
            pendingPlayerShotReplays.Add(shot);
        }

        private void EnqueuePlayerShotRelay(byte[] packet, PlayerShotOwnerLease owner,
            PlayerShotProductionTarget sourceIdentity, bool ending)
        {
            if (!PreparePlayerShotProduction() || !PlayerShotOwnerCurrent(owner)) return;
            Peer origin = sourceIdentity.peer;
            PlayerShotProductionContext context = playerShotProductionContext;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            uint sampleMillis = BitConverter.ToUInt32(packet, PlayerShotSourceOffset);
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
                    if (ending && !playerShotRelayNewEnds[i]) continue;
                    if (playerShotProduction.Count >= PlayerShotProductionCapacity)
                    { playerShotProductionCapacityDrops++; continue; }
                    entry = new PlayerShotProductionEntry {
                        key = key, id = id, slot = owner.slot, context = context, owner = owner,
                        origin = sourceIdentity, observedAt = observedAt,
                        neutralShell = remote != null && remote.frame.kind == CompatShotShell.Kind
                    };
                    CapturePlayerShotTargets(entry, origin);
                    AddPlayerShotProduction(entry);
                }
                if (entry.ended) continue;
                if (ending)
                {
                    entry.endSequence = sequence;
                    entry.endSampleMillis = sampleMillis;
                    entry.ended = true;
                    entry.replayUntil = Time.unscaledTime;
                }
                else
                {
                    if (entry.record != null && unchecked((int)(sequence - entry.relaySequence)) <= 0) continue;
                    entry.relaySequence = sequence;
                    entry.sampleMillis = sampleMillis;
                    if (entry.record == null || entry.record.Length != PlayerShotRecordSize)
                        entry.record = new byte[PlayerShotRecordSize];
                    Array.Copy(packet, offset, entry.record, 0, PlayerShotRecordSize);
                    entry.observedAt = observedAt;
                    entry.version++;
                    if ((entry.record[9] & PlayerShotTerminalReplay) == 0)
                        foreach (PlayerShotProductionTarget accepted in playerShotAcceptedRecipients)
                        {
                            if (!PlayerShotTargetIdentityCurrent(accepted) || !entry.CanPresentTo(accepted.peer) || ReferenceEquals(accepted.peer, origin)
                                || accepted.peer.recoveryRequired || accepted.peer.transportRecoveryPending) continue;
                            entry.AcceptTarget(accepted);
                        }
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
                if (projectile == null || !projectile.gameObject.activeInHierarchy
                    || (entry.local.frame.kind != CompatShotShell.Kind && PlayerShotSprite(projectile) == null))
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
                    if (!IsClient)
                        foreach (PlayerShotProductionTarget accepted in playerShotAcceptedRecipients)
                        {
                            if (!PlayerShotTargetIdentityCurrent(accepted) || !entry.CanPresentTo(accepted.peer)
                                || accepted.peer.recoveryRequired || accepted.peer.transportRecoveryPending) continue;
                            entry.AcceptTarget(accepted);
                        }
                    // #247：首采样判定资格（RF-3），此后每采样点算发送决策（ended/replay 不进这里，RF-4）。
                    if (entry.modelPending) SeedPlayerShotModel(entry);
                    else if (entry.modelLinear) UpdatePlayerShotModelDecision(entry, now);
                }
            }
            if (!entry.ended && (now < entry.observedAt || now - entry.observedAt >= PlayerShotQueuedPoseLifetime))
            { RemovePlayerShotProduction(entry); playerShotProductionExpired++; return false; }
            bool complete = entry.ended && now >= entry.replayUntil;
            for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
            {
                PlayerShotProductionTarget target = entry.GetTarget(targetIndex);
                if (!PlayerShotTargetIdentityCurrent(target) || !target.birthSent
                    && (target.peer.recoveryRequired || target.peer.transportRecoveryPending)) target.retired = true;
                if (!target.retired && entry.neutralShell && !target.peer.playerShotShell) target.retired = true;
                if (!target.retired && (!target.endSent || now - target.firstEndAt < PlayerShotEndRepeatWindow))
                    complete = false;
            }
            if (complete) { RemovePlayerShotProduction(entry); return false; }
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

        private bool PlayerShotTargetCurrent(PlayerShotProductionEntry entry, PlayerShotProductionTarget target)
        {
            return PlayerShotProductionEntryCurrent(entry) && PlayerShotTargetIdentityCurrent(target)
                && !target.peer.recoveryRequired && !target.peer.transportRecoveryPending;
        }

        private static bool PlayerShotTargetDue(PlayerShotProductionEntry entry, PlayerShotProductionTarget target,
            float now, out bool ending)
        {
            bool pendingRelayBirth = entry.local == null && entry.ended && entry.record != null
                && (entry.record[9] & PlayerShotTerminalReplay) != 0 && !target.birthSent
                && now >= entry.observedAt && now - entry.observedAt < PlayerShotQueuedPoseLifetime;
            ending = entry.ended && !pendingRelayBirth && now >= entry.replayUntil;
            if (ending)
                return now >= target.nextEndAt && (!target.endSent || now - target.firstEndAt < PlayerShotEndRepeatWindow);
            if (entry.local == null && entry.ended)
                return pendingRelayBirth && now >= target.nextFrameAt;
            if (!entry.ended && entry.modelLinear)
                // #247：模型弹只在有创建/预热/修正/保活决策时发；nextFrameAt 即逐目标的 nextDueAt。
                // 即时修正可越过保活定时器；同目标同一采样只尝试一次，不论是否 Sent。
                return (entry.sendDecision == PlayerShotSendDecision.Correction && entry.version != target.attemptedFrameVersion)
                    || (now >= target.nextFrameAt && (!target.birthSent || entry.sendDecision != PlayerShotSendDecision.None));
            return (!entry.ended || now < entry.replayUntil) && now >= target.nextFrameAt
                && (!target.birthSent || entry.version != target.sentVersion || entry.ended);
        }

        private static bool SamePlayerShotTarget(PlayerShotProductionTarget first, PlayerShotProductionTarget second)
        {
            PlayerShotRoute left = first.route, right = second.route;
            return ReferenceEquals(left, right) || (ReferenceEquals(left.peer, right.peer) && left.handle.Equals(right.handle)
                && left.slot == right.slot && left.binding == right.binding && left.generation == right.generation
                && left.participant == right.participant);
        }

        private byte[] BuildPlayerShotProductionBatch(List<PlayerShotProductionEntry> entries, bool ending,
            bool acceptsShell, byte[] packet)
        {
            PlayerShotProductionEntry first = entries[0];
            if (first.local != null)
            {
                if (ending)
                {
                    List<uint> ids = playerShotEndScratch;
                    ids.Clear();
                    foreach (PlayerShotProductionEntry entry in entries) ids.Add(entry.id);
                    return BuildPlayerShotEndsPacket(ids, first.owner, packet);
                }
                List<PlayerShot> shots = playerShotLocalScratch;
                shots.Clear();
                foreach (PlayerShotProductionEntry entry in entries) shots.Add(entry.local);
                // #246：整批共用 first 的源采样时刻；同批已由 Flush 分组保证 sampleMillis 相同。
                return BuildPlayerShotPacket(shots, 0, shots.Count, first.sampleMillis, acceptsShell, packet);
            }
            WritePlayerShotHeader(packet, ending ? MsgPlayerShotEnds : MsgPlayerShots, entries.Count, first.owner,
                ending ? first.endSequence : first.relaySequence, ending ? first.endSampleMillis : first.sampleMillis);
            for (int i = 0; i < entries.Count; i++)
                if (ending) ProjectileWire.WriteUInt32(packet, PlayerShotHeaderSize + i * 4, entries[i].id);
                else
                {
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

        private void FlushPlayerShotProduction(List<PlayerShotProductionEntry> window)
        {
            // Each recipient still gets its own header/sequence, admission and send outcome.
            // Reuse only the encoded body of an identical fan-out batch in this flush.
            byte[] batchBuffer = playerShotBatchBuffer, previousFull = playerShotPreviousBatchBuffer;
            int previousFullLength = 0, previousPackedLength = 0;
            int previousBatchCount = 0;
            bool previousAcceptsShell = false;
            List<PlayerShotProductionEntry> batch = playerShotBatchScratch;
            List<PlayerShotProductionTarget> targets = playerShotTargetScratch;
            uint[] versions = playerShotVersionScratch;
            for (int pass = 0; pass < PlayerShotSendBudget; pass++)
            {
                int firstIndex = -1;
                PlayerShotProductionTarget recipient = null;
                bool ending = false;
                int bestTier = -1;
                float earliest = float.PositiveInfinity;
                float selectionTime = Time.unscaledTime;
                for (int index = 0; index < window.Count; index++)
                {
                    PlayerShotProductionEntry entry = window[index];
                    if (bestTier == 4 && !entry.ended) continue;
                    for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
                    {
                        PlayerShotProductionTarget target = entry.GetTarget(targetIndex);
                        bool targetEnding;
                        if (!PlayerShotTargetDue(entry, target, selectionTime, out targetEnding)) continue;
                        // 首次结束(4) > 未尝试首帧(3) > 结束重发(2) > 阻塞重试首帧(1) > 姿态刷新(0)；同级按到期时间。
                        int tier = targetEnding ? (target.endSent ? 2 : 4) : (target.birthSent ? 0 : (target.attemptedFrameVersion == 0 ? 3 : 1));
                        float due = targetEnding ? target.nextEndAt : target.nextFrameAt;
                        if (tier < bestTier || (tier == bestTier && due >= earliest)) continue;
                        if (!PlayerShotTargetCurrent(entry, target)) continue;
                        bestTier = tier;
                        firstIndex = index;
                        recipient = target;
                        ending = targetEnding;
                        earliest = due;
                    }
                    if (bestTier == 4 && earliest == 0f) break;
                }
                if (firstIndex < 0) break;
                PlayerShotProductionEntry first = window[firstIndex];
                batch.Clear();
                targets.Clear();
                for (int candidate = 0; candidate < window.Count; candidate++)
                {
                    PlayerShotProductionEntry entry = window[(firstIndex + candidate) % window.Count];
                    if (entry.slot != first.slot || !ReferenceEquals(entry.owner, first.owner)
                        || (entry.local == null) != (first.local == null)
                        || (!ending && entry.local == null && (entry.record == null || entry.relaySequence != first.relaySequence))
                        // #246：本地条目按源采样时刻同包（跨帧积压拆多包）；中继条目已由同 sequence 隐含同批。
                        || (!ending && entry.local != null && entry.sampleMillis != first.sampleMillis)) continue;
                    for (int targetIndex = 0; targetIndex < entry.TargetCount; targetIndex++)
                    {
                        PlayerShotProductionTarget target = entry.GetTarget(targetIndex);
                        bool targetEnding;
                        if (!SamePlayerShotTarget(target, recipient) || !PlayerShotTargetDue(entry, target, selectionTime, out targetEnding)
                            || targetEnding != ending || !PlayerShotTargetCurrent(entry, target)) continue;
                        versions[batch.Count] = entry.version;
                        batch.Add(entry);
                        targets.Add(target);
                        break;
                    }
                    if (batch.Count >= (ending ? 240 : 20)) break;
                }
                long encodeStart = PlayerShotModel.Diag ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
                bool acceptsShell = recipient.peer.playerShotShell;
                int innerLength = PlayerShotHeaderSize + batch.Count * (ending ? 4 : PlayerShotRecordSize);
                bool cacheable = !ending && batch.Count <= 20;
                bool reuse = cacheable && batch.Count == previousBatchCount && acceptsShell == previousAcceptsShell
                    && previousFullLength == innerLength;
                for (int i = 0; reuse && i < batch.Count; i++)
                    reuse = ReferenceEquals(batch[i], playerShotPreviousBatchEntries[i])
                        && versions[i] == playerShotPreviousBatchVersions[i]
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
                    inner = BuildPlayerShotProductionBatch(batch, ending, acceptsShell, batchBuffer);
                    if (inner == null || !PlayerShotProductionEntryCurrent(first)) return;
                    if (cacheable)
                    {
                        batchBuffer = previousFull;
                        previousFull = inner;
                        previousFullLength = innerLength;
                        previousBatchCount = batch.Count;
                        previousAcceptsShell = acceptsShell;
                        for (int i = 0; i < batch.Count; i++)
                        {
                            playerShotPreviousBatchEntries[i] = batch[i];
                            playerShotPreviousBatchVersions[i] = versions[i];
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
                    for (int i = 0; i < targets.Count; i++)
                        if (ending) targets[i].nextEndAt = now + ProjectileSnapshotInterval;
                        else
                        {
                            targets[i].attemptedFrameVersion = versions[i];
                            targets[i].nextFrameAt = now + PlayerShotModelNextInterval(batch[i], localPlayerShots.Count);
                        }
                    try { result = TrySendTo(packet, recipient.handle); }
                    catch (Exception error) { playerShotProductionSendFailures++; ShotDropLog("production-send", error.Message); continue; }
                }
                finally { EnvelopeCodec.ReturnAfterSend(packet); }
                if (result != SendResult.Sent)
                {
                    if (result == SendResult.WouldBlock || result == SendResult.NotConnected) playerShotProductionWouldBlock++;
                    else playerShotProductionSendFailures++;
                    continue;
                }
                if (ending) playerShotEndsSent += batch.Count; else playerShotFramesSent += batch.Count;
                if (!ending) PlayerShotModelNoteBatchSent(batch, now, packetLength);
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

        // ===== #247 hybrid-player-linear：发送端模型弹（资格首采样判定 / 稀疏决策 / 计数） =====

        // 首个生产采样（RF-3）：此处 frame 已由 ReadLocalPlayerShot 写入当前速度（捕获同帧 Velocity 尚未写）。
        // 资格失败或 v=0 => 永久非模型（不重试，避免抖动），走现行 50ms 全记录；成功则锚定并立刻发创建描述。
        private void SeedPlayerShotModel(PlayerShotProductionEntry entry)
        {
            entry.modelPending = false;
            PlayerShot shot = entry.local;
            if (shot == null || shot.frame == null || entry.ended || PlayerShotModel.Legacy) return;
            NetworkProjectile frame = shot.frame;
            Projectile prefab = ResolvePlayerShotPrefab(frame);
            if (PlayerShotModelEligible(frame, prefab, frame.projectile))
            {
                float vx = frame.velocity.x, vy = frame.velocity.y;
                if (IsFinite(vx) && IsFinite(vy) && vx * vx + vy * vy > 0.000001f)
                {
                    entry.modelLinear = true;
                    entry.modelWarmupsLeft = PlayerShotModelWarmupCount;
                    entry.modelAllowsBounceReanchor = PlayerShotHasBounceModifier(prefab) || PlayerShotHasBounceModifier(frame.projectile);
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
                    for (int i = 0; i < entry.TargetCount; i++) entry.GetTarget(i).nextFrameAt = now;
                    return;
                }
                entry.modelLinear = false;
                playerShotModelDemotions++;
                entry.sendDecision = PlayerShotSendDecision.Full;   // 当帧补一条全记录锚点，此后全记录按密度降频
                for (int i = 0; i < entry.TargetCount; i++) entry.GetTarget(i).nextFrameAt = now;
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
            if (entry.sendDecision == PlayerShotSendDecision.None) return;
            if (entry.modelHasSentSnapshot && entry.modelSentVersion == entry.version) return;
            PlayerShot shot = entry.local;
            bool first = !entry.modelHasSentSnapshot;
            if (first) playerShotModelCreated++;
            else if (entry.sendDecision == PlayerShotSendDecision.Warmup) playerShotModelWarmups++;
            else if (entry.sendDecision == PlayerShotSendDecision.Keepalive) playerShotModelKeepalives++;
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
            try
            {
                if (!PreparePlayerShotProduction()) return;
                PlayerShotProductionContext context = playerShotProductionContext;
                float now = Time.unscaledTime;
                if (!float.IsNaN(playerShotProductionTickAt) && now >= playerShotProductionTickAt
                    && now - playerShotProductionTickAt < ProjectileSnapshotInterval) return;
                playerShotProductionTickAt = now;
                playerShotTimer = ProjectileSnapshotInterval;
                long scanStart = PlayerShotModel.Diag ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
                ProcessPlayerShotCaptureCandidates();
                if (!PlayerShotProductionContextCurrent(context)) return;
                RescanPlayerShotCandidates();
                if (!PlayerShotProductionContextCurrent(context)) return;
                List<PlayerShotProductionEntry> window = playerShotWindowScratch;
                int scans = Math.Min(PlayerShotProductionScanBudget, playerShotProduction.Count);
                for (int i = 0; i < scans && playerShotProductionHead != null; i++)
                {
                    PlayerShotProductionEntry entry = playerShotProductionCursor ?? playerShotProductionHead;
                    playerShotProductionCursor = entry.orderNext ?? playerShotProductionHead;
                    bool current = UpdatePlayerShotProductionEntry(entry);
                    if (!PlayerShotProductionContextCurrent(context)) return;
                    if (current) window.Add(entry);
                }
                if (scanStart != 0L) playerShotModelScanTicks += System.Diagnostics.Stopwatch.GetTimestamp() - scanStart;
                FlushPlayerShotProduction(window);
            }
            finally
            {
                playerShotWindowScratch.Clear();
                playerShotBatchScratch.Clear();
                playerShotTargetScratch.Clear();
                playerShotLocalScratch.Clear();
                Array.Clear(playerShotPreviousBatchEntries, 0, playerShotPreviousBatchEntries.Length);
                playerShotProductionActive = false;
            }
        }
    }
}
