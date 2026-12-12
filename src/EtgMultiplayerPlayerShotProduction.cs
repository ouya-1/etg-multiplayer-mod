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
            public byte[] header, endHeader, record;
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
        private readonly List<PlayerShotProductionEntry> playerShotWindowScratch = new List<PlayerShotProductionEntry>();
        private readonly List<PlayerShotProductionEntry> playerShotBatchScratch = new List<PlayerShotProductionEntry>();
        private readonly List<PlayerShotProductionTarget> playerShotTargetScratch = new List<PlayerShotProductionTarget>();
        private readonly List<uint> playerShotEndScratch = new List<uint>();
        private readonly List<PlayerShot> playerShotLocalScratch = new List<PlayerShot>();
        private readonly uint[] playerShotVersionScratch = new uint[240];
        private readonly byte[] playerShotBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPreviousBatchBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly byte[] playerShotPackedBuffer = new byte[PlayerShotProductionBatchCapacity];
        private readonly PlayerShotProductionTarget[] playerShotAcceptedRecipients = new PlayerShotProductionTarget[MaxPeers];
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
                if (entry.context.host != null && entry.CanPresentTo(entry.context.host))
                    entry.targets.Add(CapturePlayerShotTarget(entry.context.host));
                return;
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || ReferenceEquals(peer, except) || !entry.CanPresentTo(peer)
                    || peer.recoveryRequired || peer.transportRecoveryPending) continue;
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
                neutralShell = shot.frame.kind == CompatShotShell.Kind,
                observedAt = Time.unscaledTime, sampleMillis = SourceMillisNow(),
                // #247：捕获同帧 Velocity 尚未写（decompiled/Projectile.cs:1411 在 Move() 才写）=> 资格延迟到
                // 首个生产采样判定。不绕过生产间隔（capture 不得重置发送时钟）；创建描述在下一个
                // 生产 tick 随首采样发出（≤50ms，通常≤1~3 帧）。
                modelPending = !PlayerShotModel.Legacy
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
            for (int i = 0; i < entry.targets.Count; i++)
                entry.targets[i].nextFrameAt = endedAt;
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
                        origin = CapturePlayerShotTarget(origin), observedAt = observedAt,
                        neutralShell = remote != null && remote.frame.kind == CompatShotShell.Kind
                    };
                    CapturePlayerShotTargets(entry, origin);
                    playerShotProduction.Add(key, entry);
                    entry.node = playerShotProductionOrder.AddLast(entry);
                }
                if (entry.ended && !ending) continue;
                if (!ending && entry.record != null
                    && unchecked((int)(sequence - BitConverter.ToUInt32(entry.header, 8))) <= 0) continue;
                if (ending && entry.ended) continue;
                if (ending)
                {
                    if (entry.endHeader == null || entry.endHeader.Length != PlayerShotHeaderSize)
                        entry.endHeader = new byte[PlayerShotHeaderSize];
                    Array.Copy(packet, 0, entry.endHeader, 0, PlayerShotHeaderSize);
                    entry.ended = true;
                    entry.replayUntil = Time.unscaledTime;
                }
                else
                {
                    if (entry.header == null || entry.header.Length != PlayerShotHeaderSize)
                        entry.header = new byte[PlayerShotHeaderSize];
                    Array.Copy(packet, 0, entry.header, 0, PlayerShotHeaderSize);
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
                            int index = 0;
                            while (index < entry.targets.Count && entry.targets[index].slot != accepted.slot) index++;
                            if (index < entry.targets.Count && !entry.targets[index].retired
                                && SamePlayerShotTarget(entry.targets[index], accepted)) continue;
                            PlayerShotProductionTarget target = CapturePlayerShotTarget(accepted.peer);
                            if (index < entry.targets.Count) entry.targets[index] = target;
                            else entry.targets.Add(target);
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
                            int index = 0;
                            while (index < entry.targets.Count && entry.targets[index].slot != accepted.slot) index++;
                            if (index < entry.targets.Count && !entry.targets[index].retired
                                && SamePlayerShotTarget(entry.targets[index], accepted)) continue;
                            PlayerShotProductionTarget target = CapturePlayerShotTarget(accepted.peer);
                            if (index < entry.targets.Count) entry.targets[index] = target;
                            else entry.targets.Add(target);
                        }
                    // #247：首采样判定资格（RF-3），此后每采样点算发送决策（ended/replay 不进这里，RF-4）。
                    if (entry.modelPending) SeedPlayerShotModel(entry);
                    else if (entry.modelLinear) UpdatePlayerShotModelDecision(entry, now);
                }
            }
            if (!entry.ended && (now < entry.observedAt || now - entry.observedAt >= PlayerShotQueuedPoseLifetime))
            { RemovePlayerShotProduction(entry); playerShotProductionExpired++; return false; }
            bool complete = entry.ended && now >= entry.replayUntil;
            foreach (PlayerShotProductionTarget target in entry.targets)
            {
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

        private static bool SamePlayerShotTarget(PlayerShotProductionTarget a, PlayerShotProductionTarget b)
        {
            return ReferenceEquals(a.peer, b.peer) && a.handle.Equals(b.handle) && a.slot == b.slot
                && a.binding == b.binding && a.generation == b.generation && a.participant == b.participant;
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
            Array.Copy(ending ? first.endHeader : first.header, packet, PlayerShotHeaderSize);
            packet[4] = ending ? MsgPlayerShotEnds : MsgPlayerShots;
            packet[6] = (byte)entries.Count;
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
            List<PlayerShotProductionEntry> batch = playerShotBatchScratch;
            List<PlayerShotProductionTarget> targets = playerShotTargetScratch;
            uint[] versions = playerShotVersionScratch;
            for (int pass = 0; pass < PlayerShotSendBudget; pass++)
            {
                int firstIndex = -1;
                PlayerShotProductionTarget recipient = null;
                bool ending = false;
                float earliest = float.PositiveInfinity;
                float selectionTime = Time.unscaledTime;
                for (int index = 0; index < window.Count; index++)
                {
                    PlayerShotProductionEntry entry = window[index];
                    if (ending && !entry.ended) continue;
                    foreach (PlayerShotProductionTarget target in entry.targets)
                    {
                        bool targetEnding;
                        if (!PlayerShotTargetDue(entry, target, selectionTime, out targetEnding) || (ending && !targetEnding)) continue;
                        float due = targetEnding ? target.nextEndAt : target.nextFrameAt;
                        if (targetEnding == ending && due >= earliest) continue;
                        if (!PlayerShotTargetCurrent(entry, target)) continue;
                        firstIndex = index;
                        recipient = target;
                        ending = targetEnding;
                        earliest = due;
                    }
                    if (ending && earliest == 0f) break;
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
                        || (!ending && entry.local == null && (entry.record == null
                            || BitConverter.ToUInt32(entry.header, 8) != BitConverter.ToUInt32(first.header, 8)))
                        // #246：本地条目按源采样时刻同包（跨帧积压拆多包）；中继条目已由同 sequence 隐含同批。
                        || (!ending && entry.local != null && entry.sampleMillis != first.sampleMillis)) continue;
                    foreach (PlayerShotProductionTarget target in entry.targets)
                    {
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
                byte[] inner = BuildPlayerShotProductionBatch(batch, ending, recipient.peer.playerShotShell, batchBuffer);
                if (inner == null || !PlayerShotProductionEntryCurrent(first)) return;
                int innerLength = PlayerShotHeaderSize + batch.Count * (ending ? 4 : PlayerShotRecordSize);
                if (!ending && batch.Count >= ProjectileWire.MinPackRecords)
                {
                    bool same = previousFullLength == innerLength;
                    for (int at = PlayerShotHeaderSize; same && at < innerLength; at += 4)
                        same = BitConverter.ToInt32(previousFull, at) == BitConverter.ToInt32(inner, at);
                    if (!same)
                    {
                        batchBuffer = previousFull;
                        previousFull = inner;
                        previousFullLength = innerLength;
                        int mask;
                        previousPackedLength = ProjectileWire.GetPackedRecordsLength(inner, PlayerShotHeaderSize, out mask);
                        if (previousPackedLength != 0)
                            ProjectileWire.PackRecordsInto(inner, PlayerShotHeaderSize, mask, playerShotPackedBuffer, previousPackedLength);
                    }
                    else if (previousPackedLength != 0)
                    {
                        // The header belongs to this send; even matching records retain the local sequence.
                        Buffer.BlockCopy(inner, 0, playerShotPackedBuffer, 0, PlayerShotHeaderSize);
                        playerShotPackedBuffer[6] |= 0x80;
                    }
                    if (previousPackedLength != 0)
                    {
                        inner = playerShotPackedBuffer;
                        innerLength = previousPackedLength;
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
                    for (int i = 0; i < entry.targets.Count; i++) entry.targets[i].nextFrameAt = now;
                    return;
                }
                entry.modelLinear = false;
                playerShotModelDemotions++;
                entry.sendDecision = PlayerShotSendDecision.Full;   // 当帧补一条全记录锚点，此后全记录按密度降频
                for (int i = 0; i < entry.targets.Count; i++) entry.targets[i].nextFrameAt = now;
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
                if (scanStart != 0L) playerShotModelScanTicks += System.Diagnostics.Stopwatch.GetTimestamp() - scanStart;
                FlushPlayerShotProduction(window);
            }
            finally
            {
                playerShotWindowScratch.Clear();
                playerShotBatchScratch.Clear();
                playerShotTargetScratch.Clear();
                playerShotLocalScratch.Clear();
                playerShotProductionActive = false;
            }
        }
    }
}
