using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct CheckpointTransferBytes
        {
            [FieldOffset(0)] public uint U;
            [FieldOffset(0)] public int I;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }
        }

        private const byte MsgCheckpoint = 0x0E;
        private const byte CheckpointPrepare = 1, CheckpointQuiet = 2, CheckpointCapture = 3,
            CheckpointUpload = 4, CheckpointReceipt = 5, CheckpointRelease = 6,
            CheckpointRestore = 7, CheckpointCancel = 8;
        private const int CheckpointHeaderSize = CheckpointDeflate.HeaderBytes, CheckpointChunkBytes = CheckpointDeflate.ChunkBytes;
        private long checkpointSenderPasses, checkpointSenderPassSuppressed;

        private sealed class CheckpointReceiver
        {
            public byte[] stored, digest, bytes; // bytes is the verified plaintext; stored is kept for duplicate receipts.
            public bool[] chunks;
            public int received, rawLength;
        }

        internal sealed class CheckpointSender
        {
            public byte[] bytes, digest;
            public int rawLength; // zero keeps the original header and payload
            public int cursor;
            public float nextSend;
            // P4（方案 §10.5）：`passes` = 已把整份数据完整交给传输层的趟数（游标折回 0 算一趟），
            // `passCompletedAt` = 最近一趟完成的时刻，供 `CheckpointRetryPolicy` 判断该不该重复。
            public int passes;
            // -1f = 还没完成过任何一趟。0f 是合法时刻（`Time.unscaledTime` 从 0 起），不能被当成
            // "没完成过"，否则在 0 时刻完成的那一趟会让 `CheckpointRetryPolicy` 的安全间隔永远不生效。
            public float passCompletedAt = -1f;

            public CheckpointSender(byte[] payload) : this(payload, false, 0) { }

            public CheckpointSender(byte[] payload, bool allowDeflate, int maximum)
                : this(payload, allowDeflate ? (CheckpointDeflate.TryCompress(payload, maximum) ?? payload) : payload, PlaintextDigest(payload)) { }

            public CheckpointSender(byte[] payload, byte[] stored, byte[] plaintextDigest)
            {
                bytes = stored;
                rawLength = ReferenceEquals(stored, payload) ? 0 : payload.Length;
                digest = plaintextDigest;
            }

            public static byte[] PlaintextDigest(byte[] payload)
            {
                using (SHA256 sha = SHA256.Create()) return sha.ComputeHash(payload);
            }
        }

        private sealed class HostCheckpointBarrier
        {
            public Guid id;
            public FloorDescriptor floor;
            public bool next, capturing;
            public string custom;
            public float started, lastSend, stableSince = -1f;
            public readonly Dictionary<Guid, Peer> roster = new Dictionary<Guid, Peer>();
            public readonly HashSet<Guid> quiet = new HashSet<Guid>();
            public readonly Dictionary<Guid, CheckpointReceiver> receivers = new Dictionary<Guid, CheckpointReceiver>();
            public readonly Dictionary<int, CheckpointPlayer> players = new Dictionary<int, CheckpointPlayer>();
        }

        private sealed class ClientCheckpointBarrier
        {
            public Guid id, host;
            public uint epoch;
            public int floor;
            public byte slot;
            public bool capture, acknowledged;
            public float lastSeen, lastSend;
            public CheckpointSender sender;
        }

        private sealed class CheckpointBarrierReleaseCore
        {
            private HostCheckpointBarrier hostCheckpointBarrier;
            private Guid lastClientCheckpoint;

            public HostCheckpointBarrier HostBarrier { get { return hostCheckpointBarrier; } }

            public void BeginHostBarrier(HostCheckpointBarrier barrier) { hostCheckpointBarrier = barrier; }
            public void ReleaseHostBarrier() { hostCheckpointBarrier = null; }
            public bool IsReleasedClientCheckpoint(Guid id) { return id == lastClientCheckpoint; }
            public void RememberClientRelease(ClientCheckpointBarrier barrier)
            {
                if (barrier != null) lastClientCheckpoint = barrier.id;
            }
            public void ForgetPreviousSlot() { lastClientCheckpoint = Guid.Empty; }
        }

        private readonly CheckpointBarrierReleaseCore checkpointRelease = new CheckpointBarrierReleaseCore();
        private HostCheckpointBarrier hostCheckpointBarrier { get { return checkpointRelease.HostBarrier; } }
        private ClientCheckpointBarrier clientCheckpointBarrier;
        private bool checkpointLoadBypass;

        private bool CheckpointLocalBlocked
        {
            get { return recoveryRuntimeEnabled && (hostCheckpointBarrier != null || clientCheckpointBarrier != null
                || hostContinuationPending || clientHostResumeRequired); }
        }

        private static bool IsCompleteCheckpointPacket(byte[] packet)
        {
            if (packet.Length < CheckpointHeaderSize || packet[7] != ProtocolRevision || packet[6] > MaxPeers
                || packet[5] < CheckpointPrepare || packet[5] > CheckpointCancel
                || BitConverter.ToUInt32(packet, 8) == 0 || BitConverter.ToInt32(packet, 12) < 1
                || BitConverter.ToInt32(packet, 12) > ushort.MaxValue
                || ReadParticipantId(packet, 16) == Guid.Empty || ReadParticipantId(packet, 32) == Guid.Empty
                || ReadParticipantId(packet, 48) == Guid.Empty) return false;
            int size = BitConverter.ToInt32(packet, 64), offset = BitConverter.ToInt32(packet, 68);
            if (packet[5] != CheckpointUpload && packet[5] != CheckpointRestore)
                return packet.Length == CheckpointHeaderSize && size == 0 && offset == 0
                    && ((packet[5] != CheckpointPrepare && packet[5] != CheckpointCapture) || packet[72] <= MaxPeers + 1);
            int maximum = packet[5] == CheckpointUpload ? MaxCheckpointPlayerBytes : MaxRecoveryBytes;
            int header = CheckpointHeaderSize;
            if (size < 0) // negotiated Deflate: length flag + plaintext length after the existing digest
            {
                size &= int.MaxValue;
                header = CheckpointDeflate.CompressedHeaderBytes;
                if (packet.Length < header || !CheckpointDeflate.ValidLengths(size,
                    BitConverter.ToInt32(packet, CheckpointHeaderSize), maximum)) return false;
            }
            return size > 0 && size <= maximum && offset >= 0 && offset < size && offset % CheckpointChunkBytes == 0
                && packet.Length == header + Math.Min(CheckpointChunkBytes, size - offset);
        }

        private static byte[] BuildCheckpointPacket(byte kind, byte slot, uint epoch, int floor,
            Guid id, Guid host, Guid process, CheckpointSender sender, int offset, byte cloneSlot = 0)
        {
            int count = sender != null ? Math.Min(CheckpointChunkBytes, sender.bytes.Length - offset) : 0;
            bool compressed = sender != null && sender.rawLength != 0;
            int header = compressed ? CheckpointDeflate.CompressedHeaderBytes : CheckpointHeaderSize;
            byte[] packet = new byte[header + count];
            new CheckpointTransferBytes { U = Magic }.Write4(packet, 0);
            packet[4] = MsgCheckpoint; packet[5] = kind; packet[6] = slot; packet[7] = ProtocolRevision;
            new CheckpointTransferBytes { U = epoch }.Write4(packet, 8);
            new CheckpointTransferBytes { I = floor }.Write4(packet, 12);
            Array.Copy(id.ToByteArray(), 0, packet, 16, 16);
            Array.Copy(host.ToByteArray(), 0, packet, 32, 16);
            Array.Copy(process.ToByteArray(), 0, packet, 48, 16);
            if (kind == CheckpointPrepare || kind == CheckpointCapture) packet[72] = cloneSlot;
            if (sender != null)
            {
                int size = sender.bytes.Length | (compressed ? int.MinValue : 0);
                new CheckpointTransferBytes { I = size }.Write4(packet, 64);
                new CheckpointTransferBytes { I = offset }.Write4(packet, 68);
                Array.Copy(sender.digest, 0, packet, 72, 32);
                if (compressed) new CheckpointTransferBytes { I = sender.rawLength }.Write4(packet, CheckpointHeaderSize);
                Array.Copy(sender.bytes, offset, packet, header, count);
            }
            return packet;
        }

        private static bool ReceiveCheckpointChunk(ref CheckpointReceiver receiver, byte[] packet)
        {
            if (!IsCompleteCheckpointPacket(packet)
                || (packet[5] != CheckpointUpload && packet[5] != CheckpointRestore)) return false;
            int lengthField = BitConverter.ToInt32(packet, 64), offset = BitConverter.ToInt32(packet, 68);
            int size = lengthField & int.MaxValue;
            int rawLength = lengthField < 0 ? BitConverter.ToInt32(packet, CheckpointHeaderSize) : 0;
            int header = lengthField < 0 ? CheckpointDeflate.CompressedHeaderBytes : CheckpointHeaderSize;
            if (receiver == null)
            {
                receiver = new CheckpointReceiver {
                    stored = new byte[size], digest = new byte[32], rawLength = rawLength,
                    chunks = new bool[(size + CheckpointChunkBytes - 1) / CheckpointChunkBytes]
                };
                Array.Copy(packet, 72, receiver.digest, 0, 32);
            }
            if (receiver.stored.Length != size || receiver.rawLength != rawLength) return false;
            for (int i = 0; i < 32; i++) if (receiver.digest[i] != packet[72 + i]) return false;
            int index = offset / CheckpointChunkBytes;
            int count = packet.Length - header;
            if (receiver.chunks[index])
            {
                for (int i = 0; i < count; i++)
                    if (receiver.stored[offset + i] != packet[header + i]) return false;
                return receiver.bytes != null;
            }
            Array.Copy(packet, header, receiver.stored, offset, count);
            receiver.chunks[index] = true;
            if (++receiver.received != receiver.chunks.Length) return false;
            byte[] plaintext = receiver.stored;
            bool valid = rawLength == 0 || CheckpointDeflate.TryExpand(receiver.stored, rawLength,
                packet[5] == CheckpointUpload ? MaxCheckpointPlayerBytes : MaxRecoveryBytes, out plaintext);
            if (valid)
            {
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] digest = sha.ComputeHash(plaintext);
                    for (int i = 0; i < digest.Length; i++)
                        if (digest[i] != receiver.digest[i]) { valid = false; break; }
                }
            }
            if (valid) receiver.bytes = plaintext;
            else
            {
                Array.Clear(receiver.chunks, 0, receiver.chunks.Length);
                receiver.received = 0;
            }
            return valid;
        }

        private void SendCheckpointChunks(CheckpointSender sender, byte kind, byte slot, uint epoch, int floor,
            Guid id, Guid host, Guid process, PeerHandle endpoint)
        {
            if (Time.unscaledTime < sender.nextSend) return;
            sender.nextSend = Time.unscaledTime + 0.1f;
            if (sender.passes > 0 && sender.cursor == 0)
            {
                IPeerCongestionProbe sockets = activeTransport as IPeerCongestionProbe;
                double sincePass = sender.passCompletedAt < 0f
                    ? 0.0 : (double)(Time.unscaledTime - sender.passCompletedAt);
                bool healthy = sockets == null || !sockets.IsPeerCongested(endpoint);
                if (!CheckpointRetryPolicy.AllowRepeatPass(IsSteamPeerHandle(endpoint), healthy, sincePass))
                {
                    checkpointSenderPassSuppressed++;
                    return;
                }
            }
            int budget = Math.Min(24, (sender.bytes.Length + CheckpointChunkBytes - 1) / CheckpointChunkBytes);
            for (int i = 0; i < budget; i++)
            {
                // R06（细则 §7.3）：只有真的交出去了才推进游标——`WouldBlock`/`NotConnected`/`Dropped`
                // 都必须把这一片留在原处下轮重发，否则接收端拿到的是带洞的基线且补不上。
                // `nextSend` 的 0.1s 节流保持不变：被拒后不在同一帧里忙重试。
                SendResult chunkResult = TrySendTo(
                    BuildCheckpointPacket(kind, slot, epoch, floor, id, host, process, sender, sender.cursor), endpoint);
                if (chunkResult != SendResult.Sent && chunkResult != SendResult.BufferConsumed) break;
                sender.cursor += CheckpointChunkBytes;
                if (sender.cursor >= sender.bytes.Length)
                {
                    // P4（方案 §10.5）：整份数据都交出去了，这一趟完成——记录时刻并计数，下一次进入
                    // 本方法时才由 `CheckpointRetryPolicy` 判断要不要立刻重来一趟。
                    sender.cursor = 0;
                    sender.passes++;
                    sender.passCompletedAt = Time.unscaledTime;
                    checkpointSenderPasses++;
                    break;
                }
            }
        }

        private bool LocalCheckpointQuiet()
        {
            if (clonePreparationPending) return false;
            if (!GameManager.HasInstance) return false;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player == null || player.inventory == null || player.specRigidbody == null
                || player.healthHaver == null || player.IsFalling || pendingLocalDrops.Count > 0
                || pendingDrops.Count > 0 || pendingEnemyHits.Count > 0 || pendingProjectileContacts.Count > 0) return false;
            foreach (NetPickup pickup in netPickupsById.Values)
                if (pickup.pendingClaim || pickup.pendingShare) return false;
            if (IsClient)
                foreach (int id in pickupOutcomes.Keys)
                    if (!completedPickupGrants.Contains(id)) return false;
            return true;
        }

        private bool HostCheckpointQuiet(HostCheckpointBarrier barrier)
        {
            if (!LocalCheckpointQuiet() || barrier.quiet.Count != barrier.roster.Count) return false;
            foreach (PickupOutcome outcome in pickupOutcomes.Values)
                foreach (Guid identity in barrier.roster.Keys)
                    if (!outcome.acknowledged.Contains(identity)) return false;
            return true;
        }

        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom)
        {
            if (!recoveryRuntimeEnabled || checkpointLoadBypass || floor == null || floor.restart
                || hostContinuationPending) return false;
            // P5-18（E1b）：Past 目的地不发检查点屏障。理由：Past 关卡自己把装备/枪全部剥掉
            // （`decompiled/Dungeonator/Dungeon.cs:1594-1649` 的 `StripPlayerOnArrival` /
            // `ForceRegenerationOfCharacters`），抓拍"站在 Forge 那一刻"的库存没有续局意义；屏障还要让
            // 全队多等一个往返，并会把"在 Past 里断线"塞进 P5-29 的续局领地。只加这一处早退，
            // 不动下面的 participants 逻辑。
            if (IsPastScene(custom)) return false;
            if (IsSequentialPastTransitionLocked())
            {
                LogBoth("CHECKPOINT-SKIP-SEQ-PAST: skipping checkpoint barrier during sequential past transition to " + custom);
                return false;
            }
            if (hostCheckpointBarrier != null) return true;
            HostCheckpointBarrier barrier = new HostCheckpointBarrier {
                id = Guid.NewGuid(), floor = floor, next = next, custom = custom, started = Time.unscaledTime
            };
            foreach (Peer peer in participants.Values)
            {
                Peer live;
                if (peer.participantId == Guid.Empty || peer.processIdentity == Guid.Empty || peer.handle.IsValid == false
                    || !peers.TryGetValue(peer.handle, out live) || live != peer || peer.lastRx >= EffectivePeerTimeout(peer)
                    || peer.recoveryRequired || peer.hostResumeRequired)
                {
                    SetHostCheckpointError("Checkpoint skipped: a previous participant is offline or recovering.");
                    return false;
                }
                barrier.roster.Add(peer.participantId, peer);
            }
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot > 0 && !barrier.roster.ContainsKey(peer.participantId))
                {
                    SetHostCheckpointError("Checkpoint skipped: participant identity is not ready.");
                    return false;
                }
            checkpointRelease.BeginHostBarrier(barrier);
            rescueChannels.Clear();
            ProtectForRecovery();
            LogBoth("Checkpoint barrier started: destination=" + floor.scene + " players=" + (barrier.roster.Count + 1));
            return true;
        }

        private void HandleCheckpointPacket(byte[] packet, PeerHandle source)
        {
            if (!recoveryRuntimeEnabled || !IsCompleteCheckpointPacket(packet)) return;
            byte kind = packet[5];
            uint epoch = BitConverter.ToUInt32(packet, 8);
            int floor = BitConverter.ToInt32(packet, 12);
            Guid id = ReadParticipantId(packet, 16), host = ReadParticipantId(packet, 32);
            Guid process = ReadParticipantId(packet, 48);
            if (IsClient)
            {
                if (!manualPeer.Equals(source) || process != connectionProcessId || packet[6] != mySlot
                    || mySlot == 0 || ParticipantForSlot(0) != host) return;
                if (kind == CheckpointRestore)
                {
                    Peer hostPeer = PeerForSlot(0);
                    if (BitConverter.ToInt32(packet, 64) < 0 && (hostPeer == null || !hostPeer.checkpointDeflate)) return;
                    HandleHostRestoreChunk(packet);
                    return;
                }
                if (kind == CheckpointPrepare)
                {
                    if (checkpointRelease.IsReleasedClientCheckpoint(id) || clientHostResumeRequired || clientRecoveryRequired
                        || (sessionStarted ? epoch != sessionEpoch || floor != myFloor + 1 : floor != 1)) return;
                    if (clientCheckpointBarrier == null)
                    {
                        clientCheckpointBarrier = new ClientCheckpointBarrier {
                            id = id, host = host, epoch = epoch, floor = floor, slot = mySlot, lastSeen = Time.unscaledTime
                        };
                        coopRecoveryInteraction.ClearRescueTarget();
                        if (packet[72] != 0) BeginLocalClone(floor, packet[72]);
                        ProtectForRecovery();
                    }
                }
                ClientCheckpointBarrier barrier = clientCheckpointBarrier;
                if (barrier == null || barrier.id != id || barrier.epoch != epoch || barrier.floor != floor) return;
                barrier.lastSeen = Time.unscaledTime;
                if (kind == CheckpointCapture) barrier.capture = true;
                if (kind == CheckpointReceipt) barrier.acknowledged = true;
                if (kind == CheckpointRelease || kind == CheckpointCancel) ReleaseClientCheckpoint();
                return;
            }
            Peer peer, expected;
            HostCheckpointBarrier pending = hostCheckpointBarrier;
            if (!hosting || pending == null || epoch != sessionEpoch || floor != pending.floor.generation
                || id != pending.id || host != participantId || !peers.TryGetValue(source, out peer)
                || !pending.roster.TryGetValue(peer.participantId, out expected) || expected != peer
                || peer.processIdentity != process || peer.assignedSlot != packet[6]) return;
            peer.lastRx = 0f;
            if (kind == CheckpointQuiet)
            {
                pending.quiet.Add(peer.participantId);
                return;
            }
            if (kind != CheckpointUpload || !pending.capturing) return;
            if (BitConverter.ToInt32(packet, 64) < 0 && !peer.checkpointDeflate) return;
            CheckpointReceiver receiver;
            pending.receivers.TryGetValue(peer.participantId, out receiver);
            bool complete = ReceiveCheckpointChunk(ref receiver, packet);
            pending.receivers[peer.participantId] = receiver;
            if (!complete) return;
            if (!pending.players.ContainsKey(peer.assignedSlot))
            {
                CheckpointPlayer player = DecodeCheckpointPlayer(receiver.bytes);
                if (!NpcCheckpointMatches(player, peer.participantId, (byte)peer.assignedSlot, epoch, floor)) return;
                pending.players.Add(player.slot, player);
                AcceptPlayerVitals(player.slot, player.vitals);
            }
            SendTo(BuildCheckpointPacket(CheckpointReceipt, (byte)peer.assignedSlot, epoch, floor, id,
                participantId, process, null, 0), source);
        }

        private void ReleaseClientCheckpoint()
        {
            checkpointRelease.RememberClientRelease(clientCheckpointBarrier);
            clientCheckpointBarrier = null;
            if (!ClientRecoveryBlocked && !CheckpointLocalBlocked) ReleaseRecoveryProtection();
        }

        private void TickCheckpointBarrier()
        {
            ClientCheckpointBarrier client = clientCheckpointBarrier;
            if (client != null)
            {
                if (!IsClient || Time.unscaledTime - client.lastSeen > 25f
                    || (sessionStarted && sessionEpoch == client.epoch && myFloor >= client.floor))
                {
                    ReleaseClientCheckpoint();
                    return;
                }
                ProtectForRecovery();
                if (client.capture && client.sender == null && LocalCheckpointQuiet())
                {
                    try
                    {
                        CheckpointPlayer player = CaptureCheckpointPlayer(client.floor == 1);
                        ValidateNpcCheckpoint(player, client.epoch, client.floor);
                        Peer hostPeer = PeerForSlot(0);
                        client.sender = new CheckpointSender(EncodeCheckpointPlayer(player),
                            hostPeer != null && hostPeer.checkpointDeflate, MaxCheckpointPlayerBytes);
                    }
                    catch (Exception error) { SetRecoveryError("Cannot snapshot player: " + error.Message); }
                }
                if (client.sender != null && !client.acknowledged)
                    SendCheckpointChunks(client.sender, CheckpointUpload, client.slot, client.epoch, client.floor,
                        client.id, client.host, connectionProcessId, manualPeer);
                if (Time.unscaledTime - client.lastSend >= 0.25f && LocalCheckpointQuiet())
                {
                    client.lastSend = Time.unscaledTime;
                    SendTo(BuildCheckpointPacket(CheckpointQuiet, client.slot, client.epoch, client.floor,
                        client.id, client.host, connectionProcessId, null, 0), manualPeer);
                }
            }
            HostCheckpointBarrier host = hostCheckpointBarrier;
            if (host == null) return;
            if (!hosting || IsClient || !sessionStarted || host.floor.epoch != sessionEpoch)
            {
                CancelCheckpointTransactions();
                return;
            }
            ProtectForRecovery();
            bool connected = true;
            foreach (Peer peer in host.roster.Values)
            {
                Peer live;
                connected &= peer.handle.IsValid && peers.TryGetValue(peer.handle, out live) && live == peer
                    && peer.lastRx < EffectivePeerTimeout(peer) && !peer.recoveryRequired;
            }
            if (!connected || Time.unscaledTime - host.started > 20f)
            {
                SetHostCheckpointError("Checkpoint skipped: snapshot barrier timed out; the previous checkpoint is intact.");
                CompleteCheckpointBarrier(false);
                return;
            }
            if (!host.capturing)
            {
                if (!HostCheckpointQuiet(host)) host.stableSince = -1f;
                else if (host.stableSince < 0f) host.stableSince = Time.unscaledTime;
                else if (Time.unscaledTime - host.stableSince >= 0.35f)
                {
                    try
                    {
                        CheckpointPlayer player = CaptureCheckpointPlayer(host.floor.generation == 1);
                        host.players.Add(0, player);
                        AcceptPlayerVitals(0, player.vitals);
                        host.capturing = true;
                    }
                    catch (Exception error)
                    {
                        SetHostCheckpointError("Cannot snapshot host: " + error.Message);
                        CompleteCheckpointBarrier(false);
                        return;
                    }
                }
            }
            if (host.capturing && host.players.Count == host.roster.Count + 1)
            {
                CompleteCheckpointBarrier(true);
                return;
            }
            if (Time.unscaledTime - host.lastSend < 0.25f) return;
            host.lastSend = Time.unscaledTime;
            foreach (Peer peer in host.roster.Values)
                SendTo(BuildCheckpointPacket(host.capturing ? CheckpointCapture : CheckpointPrepare,
                    (byte)peer.assignedSlot, sessionEpoch, host.floor.generation, host.id, participantId,
                    peer.processIdentity, null, 0, host.floor.cloneSlot), peer.handle);
        }

        private static void ValidateNpcCheckpoint(CheckpointPlayer player, uint epoch, int destinationFloor)
        {
            RequireRecovery(player != null && epoch != 0 && destinationFloor > 0
                && destinationFloor <= ushort.MaxValue, "Invalid NPC checkpoint context.");
            ValidateNpcContributionInventory(player.npcContributions, player.identity, player.inventory);
            NpcTradeCodec.ValidateOwner(player.npcTransactions, player.identity, epoch, destinationFloor - 1);
            foreach (NpcContribution record in player.npcContributions)
                RequireRecovery(NpcCheckpointTrades.InSnapshot(record.epoch, record.floor, epoch, destinationFloor),
                    "NPC contribution is outside the checkpoint snapshot.");
        }

        private static bool NpcCheckpointMatches(CheckpointPlayer player, Guid participant,
            byte slot, uint epoch, int destinationFloor)
        {
            if (player == null || player.identity != participant || player.slot != slot) return false;
            try { ValidateNpcCheckpoint(player, epoch, destinationFloor); return true; }
            catch (System.IO.InvalidDataException) { return false; }
        }

        private static void RebaseNpcCheckpoint(HostCheckpoint checkpoint, uint epoch)
        {
            RequireRecovery(epoch != 0, "Invalid NPC continuation epoch.");
            // Validate and copy the complete roster before changing any record. Original IDs,
            // operations and origin epochs remain evidence, never authority in the new world.
            Dictionary<CheckpointPlayer, byte[]> trades = new Dictionary<CheckpointPlayer, byte[]>();
            List<NpcTrade> authority = NpcTradeCodec.DecodeOptional(checkpoint.npcTransactions);
            ValidateNpcTradeCheckpoint(checkpoint);
            Dictionary<CheckpointPlayer, List<NpcContribution>> copies =
                new Dictionary<CheckpointPlayer, List<NpcContribution>>();
            foreach (CheckpointPlayer player in checkpoint.players.Values)
            {
                ValidateNpcCheckpoint(player, checkpoint.epoch, checkpoint.floor.generation);
                List<NpcContribution> records = new List<NpcContribution>();
                foreach (NpcContribution source in player.npcContributions)
                {
                    NpcContribution copy = CopyNpcContribution(source);
                    copy.epoch = epoch;
                    records.Add(copy);
                }
                copies.Add(player, records);
                List<NpcTrade> local = NpcTradeCodec.DecodeOptional(player.npcTransactions);
                trades.Add(player, NpcCheckpointTrades.Rebase(local, epoch));
            }
            byte[] authorityBytes = NpcCheckpointTrades.Rebase(authority, epoch);
            foreach (KeyValuePair<CheckpointPlayer, List<NpcContribution>> pair in copies)
            {
                pair.Key.npcContributions.Clear();
                pair.Key.npcContributions.AddRange(pair.Value);
                pair.Key.npcTransactions = trades[pair.Key];
                if (pair.Key.crest != null)
                    foreach (CrestOfferingFrame frame in pair.Key.crest.transactions) frame.epoch = epoch;
            }
            checkpoint.npcTransactions = authorityBytes;
        }

        private static bool HarmlessUnreservedNpcTrade(NpcTrade trade)
        {
            return NpcCheckpointTrades.HarmlessUnreserved(trade);
        }

        private static void ValidateNpcTradeCheckpoint(HostCheckpoint checkpoint)
        {
            RequireRecovery(checkpoint != null && checkpoint.floor != null, "Missing NPC checkpoint authority.");
            List<NpcTrade> authority = NpcCheckpointTrades.ReadAuthority(checkpoint.npcTransactions,
                checkpoint.host, checkpoint.incomeBranch, checkpoint.epoch, checkpoint.floor.generation);
            foreach (CheckpointPlayer player in checkpoint.players.Values)
                NpcCheckpointTrades.ValidateRecipient(authority, player.npcTransactions);
        }

        private void ValidateNpcCheckpointRestore(CheckpointPlayer player)
        {
            RequireRecovery(player.identity == participantId
                && player.slot == (IsClient ? mySlot : (byte)0), "NPC checkpoint restore has the wrong participant.");
            foreach (NpcContribution record in player.npcContributions)
                RequireRecovery(record.epoch == sessionEpoch, "NPC checkpoint restore has the wrong epoch.");
            ValidateNpcContributionInventory(player.npcContributions, player.identity, player.inventory);
        }

        private void RestoreNpcCheckpoint(CheckpointPlayer player)
        {
            ValidateNpcCheckpointRestore(player);
            RestoreNpcContributionRecords(player.npcContributions);
            RestoreNpcTradeCheckpoint(player);
        }

        partial void RestoreNpcTradeCheckpoint(CheckpointPlayer player);

        private void CancelCheckpointTransactions()
        {
            HostCheckpointBarrier barrier = hostCheckpointBarrier;
            if (barrier != null)
                foreach (Peer peer in barrier.roster.Values)
                    SendTo(BuildCheckpointPacket(CheckpointCancel, (byte)peer.assignedSlot, barrier.floor.epoch,
                        barrier.floor.generation, barrier.id, participantId, peer.processIdentity, null, 0), peer.handle);
            checkpointRelease.ReleaseHostBarrier();
            checkpointHandoff.DiscardPending();
            ReleaseClientCheckpoint();
        }

        private void CompleteCheckpointBarrier(bool captured)
        {
            HostCheckpointBarrier barrier = hostCheckpointBarrier;
            if (barrier == null) return;
            if (captured)
            {
                try { checkpointHandoff.StageCheckpoint(AssembleHostCheckpoint(barrier)); }
                catch (Exception error)
                {
                    captured = false;
                    SetHostCheckpointError("Cannot assemble checkpoint: " + error.Message);
                }
                if (captured) checkpointHandoff.FinishCapture();
            }
            foreach (Peer peer in barrier.roster.Values)
                SendTo(BuildCheckpointPacket(captured ? CheckpointRelease : CheckpointCancel,
                    (byte)peer.assignedSlot, sessionEpoch, barrier.floor.generation, barrier.id,
                    participantId, peer.processIdentity, null, 0), peer.handle);
            checkpointRelease.ReleaseHostBarrier();
            if (!CheckpointLocalBlocked) ReleaseRecoveryProtection();
            checkpointLoadBypass = true;
            try
            {
                if (!BossRushRoutes.UsesOrdinaryLoader(barrier.floor.bossRushMode)) InvokeNativeFloorDestination(barrier.floor);
                else if (barrier.next) GameManager.Instance.LoadNextLevel();
                else GameManager.Instance.LoadCustomLevel(barrier.custom);
            }
            catch (Exception error) { SetHostCheckpointError("Native checkpoint transition failed: " + error.Message); }
            finally { checkpointLoadBypass = false; }
        }
    }
}
