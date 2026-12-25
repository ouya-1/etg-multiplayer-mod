using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using UnityEngine;

namespace EtgMultiplayer
{
    using Port = EtgMultiplayer.EtgMultiplayerPlugin.CheckpointTransferAccess;
    using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
    using FloorDescriptor = EtgMultiplayer.EtgMultiplayerPlugin.FloorDescriptor;
    using CheckpointSender = EtgMultiplayer.EtgMultiplayerPlugin.CheckpointSender;
    using CheckpointReceiver = EtgMultiplayer.EtgMultiplayerPlugin.CheckpointReceiver;
    using ClientCheckpointBarrier = EtgMultiplayer.EtgMultiplayerPlugin.ClientCheckpointBarrier;

    internal static class CheckpointTransferFlow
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

        [StructLayout(LayoutKind.Explicit)]
        private struct CheckpointIdentity
        {
            [FieldOffset(0)] public Guid value;
            [FieldOffset(0)] private CheckpointTransferBytes first;
            [FieldOffset(4)] private CheckpointTransferBytes second;
            [FieldOffset(8)] private CheckpointTransferBytes third;
            [FieldOffset(12)] private CheckpointTransferBytes fourth;

            public void Write(byte[] packet, int offset)
            {
                first.Write4(packet, offset);
                second.Write4(packet, offset + 4);
                third.Write4(packet, offset + 8);
                fourth.Write4(packet, offset + 12);
            }
        }

        [ThreadStatic] private static byte[][] sendBuffers;

        internal const byte MsgCheckpoint = 0x0E;
        internal const byte CheckpointPrepare = 1, CheckpointQuiet = 2, CheckpointCapture = 3,
            CheckpointUpload = 4, CheckpointReceipt = 5, CheckpointRelease = 6,
            CheckpointRestore = 7, CheckpointCancel = 8;
        private const int CheckpointHeaderSize = CheckpointDeflate.HeaderBytes, CheckpointChunkBytes = CheckpointDeflate.ChunkBytes;

        internal abstract class HostBarrier
        {
            public Guid id;
            public FloorDescriptor floor;
            public bool next, capturing;
            public string custom;
            public float started, lastSend, stableSince = -1f;
            public readonly Dictionary<Guid, Peer> roster = new Dictionary<Guid, Peer>();
            public readonly HashSet<Guid> quiet = new HashSet<Guid>();
            public readonly Dictionary<Guid, CheckpointReceiver> receivers = new Dictionary<Guid, CheckpointReceiver>();
            internal abstract int PlayerCount { get; }
        }

        internal static bool LocalBlocked(Port port)
        {
            return port.Enabled && (port.Host != null || port.Client != null
                || port.ContinuationPending || port.ResumeRequired);
        }

        internal static bool IsCompleteCheckpointPacket(byte[] packet)
        {
            if (packet.Length < CheckpointHeaderSize || packet[7] != WireProtocol.Revision || packet[6] > EtgMultiplayerPlugin.MaxPeers
                || packet[5] < CheckpointPrepare || packet[5] > CheckpointCancel
                || BitConverter.ToUInt32(packet, 8) == 0 || BitConverter.ToInt32(packet, 12) < 1
                || BitConverter.ToInt32(packet, 12) > ushort.MaxValue
                || EnvelopeCodec.ReadGuid(packet, 16) == Guid.Empty || EnvelopeCodec.ReadGuid(packet, 32) == Guid.Empty
                || EnvelopeCodec.ReadGuid(packet, 48) == Guid.Empty) return false;
            int size = BitConverter.ToInt32(packet, 64), offset = BitConverter.ToInt32(packet, 68);
            if (packet[5] != CheckpointUpload && packet[5] != CheckpointRestore)
                return packet.Length == CheckpointHeaderSize && size == 0 && offset == 0
                    && ((packet[5] != CheckpointPrepare && packet[5] != CheckpointCapture) || packet[72] <= EtgMultiplayerPlugin.MaxPeers + 1);
            int maximum = packet[5] == CheckpointUpload ? Port.PlayerLimit : Port.RestoreLimit;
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

        internal static byte[] BuildCheckpointPacket(byte kind, byte slot, uint epoch, int floor,
            Guid id, Guid host, Guid process, CheckpointSender sender, int offset, byte cloneSlot = 0, byte[] packet = null)
        {
            int count = sender != null ? Math.Min(CheckpointChunkBytes, sender.bytes.Length - offset) : 0;
            bool compressed = sender != null && sender.rawLength != 0;
            int header = compressed ? CheckpointDeflate.CompressedHeaderBytes : CheckpointHeaderSize;
            if (packet == null || packet.Length != header + count) packet = new byte[header + count];
            new CheckpointTransferBytes { U = WireProtocol.Magic }.Write4(packet, 0);
            packet[4] = MsgCheckpoint; packet[5] = kind; packet[6] = slot; packet[7] = WireProtocol.Revision;
            new CheckpointTransferBytes { U = epoch }.Write4(packet, 8);
            new CheckpointTransferBytes { I = floor }.Write4(packet, 12);
            new CheckpointIdentity { value = id }.Write(packet, 16);
            new CheckpointIdentity { value = host }.Write(packet, 32);
            new CheckpointIdentity { value = process }.Write(packet, 48);
            if (sender == null) packet[72] = kind == CheckpointPrepare || kind == CheckpointCapture ? cloneSlot : (byte)0;
            else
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

        private static SendResult SendCheckpointPacket(Port port, PeerHandle endpoint, byte kind, byte slot, uint epoch,
            int floor, Guid id, Guid host, Guid process, CheckpointSender sender = null, byte cloneSlot = 0)
        {
            if (sendBuffers == null) sendBuffers = new byte[4 + EtgMultiplayerPlugin.MaxPeers][];
            int index = sender == null ? 0 : sender.bytes.Length - sender.cursor < CheckpointChunkBytes
                ? 3 + slot : sender.rawLength == 0 ? 1 : 2;
            byte[] packet = BuildCheckpointPacket(kind, slot, epoch, floor, id, host, process, sender,
                sender == null ? 0 : sender.cursor, cloneSlot, sendBuffers[index]);
            sendBuffers[index] = null;
            try { return port.TrySend(packet, endpoint); }
            finally { sendBuffers[index] = packet; }
        }

        internal static bool ReceiveCheckpointChunk(ref CheckpointReceiver receiver, byte[] packet)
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
                packet[5] == CheckpointUpload ? Port.PlayerLimit : Port.RestoreLimit, out plaintext);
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

        internal static void SendCheckpointChunks(Port port, CheckpointSender sender, byte kind, byte slot, uint epoch, int floor,
            Guid id, Guid host, Guid process, PeerHandle endpoint)
        {
            if (port.Now < sender.nextSend) return;
            sender.nextSend = port.Now + 0.1f;
            if (sender.passes > 0 && sender.cursor == 0)
            {
                IPeerCongestionProbe sockets = port.CongestionProbe;
                double sincePass = sender.passCompletedAt < 0f
                    ? 0.0 : (double)(port.Now - sender.passCompletedAt);
                bool healthy = sockets == null || !sockets.IsPeerCongested(endpoint);
                if (!CheckpointRetryPolicy.AllowRepeatPass(port.IsSteam(endpoint), healthy, sincePass))
                {
                    port.CountSuppressed();
                    return;
                }
            }
            int budget = Math.Min(24, (sender.bytes.Length + CheckpointChunkBytes - 1) / CheckpointChunkBytes);
            for (int i = 0; i < budget; i++)
            {
                // R06（细则 §7.3）：只有真的交出去了才推进游标——`WouldBlock`/`NotConnected`/`Dropped`
                // 都必须把这一片留在原处下轮重发，否则接收端拿到的是带洞的基线且补不上。
                // `nextSend` 的 0.1s 节流保持不变：被拒后不在同一帧里忙重试。
                SendResult chunkResult = SendCheckpointPacket(port, endpoint, kind, slot, epoch, floor, id, host, process, sender);
                if (chunkResult != SendResult.Sent && chunkResult != SendResult.BufferConsumed) break;
                sender.cursor += CheckpointChunkBytes;
                if (sender.cursor >= sender.bytes.Length)
                {
                    // P4（方案 §10.5）：整份数据都交出去了，这一趟完成——记录时刻并计数，下一次进入
                    // 本方法时才由 `CheckpointRetryPolicy` 判断要不要立刻重来一趟。
                    sender.cursor = 0;
                    sender.passes++;
                    sender.passCompletedAt = port.Now;
                    port.CountPass();
                    break;
                }
            }
        }

        internal static bool LocalCheckpointQuiet(Port port)
        {
            return !port.ClonePending && port.LocalPlayerReady && !port.PendingTransactions
                && !port.PickupInFlight && (!port.IsClient || port.AllLocalGrantsCompleted);
        }

        internal static bool HostCheckpointQuiet(Port port, HostBarrier barrier)
        {
            return LocalCheckpointQuiet(port) && barrier.quiet.Count == barrier.roster.Count
                && port.AllPickupsAcknowledged(barrier.roster);
        }

        internal static bool TryBeginHostCheckpoint(Port port, FloorDescriptor floor, bool next, string custom)
        {
            if (!port.Enabled || port.LoadBypass || floor == null || floor.restart
                || port.ContinuationPending) return false;
            // P5-18（E1b）：Past 目的地不发检查点屏障。理由：Past 关卡自己把装备/枪全部剥掉
            // （`decompiled/Dungeonator/Dungeon.cs:1594-1649` 的 `StripPlayerOnArrival` /
            // `ForceRegenerationOfCharacters`），抓拍"站在 Forge 那一刻"的库存没有续局意义；屏障还要让
            // 全队多等一个往返，并会把"在 Past 里断线"塞进 P5-29 的续局领地。只加这一处早退，
            // 不动下面的 participants 逻辑。
            if (EtgMultiplayerPlugin.IsPastScene(custom)) return false;
            if (port.SequentialPastLocked)
            {
                port.Log("CHECKPOINT-SKIP-SEQ-PAST: skipping checkpoint barrier during sequential past transition to " + custom);
                return false;
            }
            if (port.Host != null) return true;
            HostBarrier barrier = Port.NewHost(floor, next, custom);
            foreach (Peer peer in port.Participants)
            {
                Peer live;
                if (peer.participantId == Guid.Empty || peer.processIdentity == Guid.Empty || peer.handle.IsValid == false
                    || !port.TryGetPeer(peer.handle, out live) || live != peer || peer.lastRx >= port.Timeout(peer)
                    || peer.recoveryRequired || peer.hostResumeRequired)
                {
                    port.HostError("Checkpoint skipped: a previous participant is offline or recovering.");
                    return false;
                }
                barrier.roster.Add(peer.participantId, peer);
            }
            foreach (Peer peer in port.Peers)
                if (peer.assignedSlot > 0 && !barrier.roster.ContainsKey(peer.participantId))
                {
                    port.HostError("Checkpoint skipped: participant identity is not ready.");
                    return false;
                }
            port.BeginHost(barrier);
            port.ClearRescues();
            port.Protect();
            port.Log("Checkpoint barrier started: destination=" + floor.scene + " players=" + (barrier.roster.Count + 1));
            return true;
        }

        internal static void HandleCheckpointPacket(Port port, byte[] packet, PeerHandle source)
        {
            if (!port.Enabled || !IsCompleteCheckpointPacket(packet)) return;
            byte kind = packet[5];
            uint epoch = BitConverter.ToUInt32(packet, 8);
            int floor = BitConverter.ToInt32(packet, 12);
            Guid id = EnvelopeCodec.ReadGuid(packet, 16), host = EnvelopeCodec.ReadGuid(packet, 32);
            Guid process = EnvelopeCodec.ReadGuid(packet, 48);
            if (port.IsClient)
            {
                if (!port.Endpoint.Equals(source) || process != port.Process || packet[6] != port.Slot
                    || port.Slot == 0 || port.HostIdentity != host) return;
                if (kind == CheckpointRestore)
                {
                    Peer hostPeer = port.HostPeer;
                    if (BitConverter.ToInt32(packet, 64) < 0 && (hostPeer == null || !hostPeer.checkpointDeflate)) return;
                    port.RestoreChunk(packet);
                    return;
                }
                if (kind == CheckpointPrepare)
                {
                    if (port.WasReleased(id) || port.ResumeRequired || port.RecoveryRequired
                        || (port.Started ? epoch != port.Epoch || floor != port.Floor + 1 : floor != 1)) return;
                    if (port.Client == null)
                    {
                        port.Client = new ClientCheckpointBarrier {
                            id = id, host = host, epoch = epoch, floor = floor, slot = port.Slot, lastSeen = port.Now
                        };
                        port.ClearRescueTarget();
                        if (packet[72] != 0) port.BeginClone(floor, packet[72]);
                        port.Protect();
                    }
                }
                ClientCheckpointBarrier barrier = port.Client;
                if (barrier == null || barrier.id != id || barrier.epoch != epoch || barrier.floor != floor) return;
                barrier.lastSeen = port.Now;
                if (kind == CheckpointCapture) barrier.capture = true;
                if (kind == CheckpointReceipt) barrier.acknowledged = true;
                if (kind == CheckpointRelease || kind == CheckpointCancel) ReleaseClientCheckpoint(port);
                return;
            }
            Peer peer, expected;
            HostBarrier pending = port.Host;
            if (!port.Hosting || pending == null || epoch != port.Epoch || floor != pending.floor.generation
                || id != pending.id || host != port.Identity || !port.TryGetPeer(source, out peer)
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
            if (!port.AcceptUpload(pending, peer, epoch, floor, receiver.bytes)) return;
            SendCheckpointPacket(port, source, CheckpointReceipt, (byte)peer.assignedSlot, epoch, floor, id,
                port.Identity, process);
        }

        internal static void ReleaseClientCheckpoint(Port port)
        {
            port.RememberRelease(port.Client);
            port.Client = null;
            if (!port.RecoveryBlocked && !LocalBlocked(port)) port.Unprotect();
        }

        internal static void TickCheckpointBarrier(Port port)
        {
            ClientCheckpointBarrier client = port.Client;
            if (client != null)
            {
                if (!port.IsClient || port.Now - client.lastSeen > 25f
                    || (port.Started && port.Epoch == client.epoch && port.Floor >= client.floor))
                {
                    ReleaseClientCheckpoint(port);
                    return;
                }
                port.Protect();
                if (client.capture && client.sender == null && LocalCheckpointQuiet(port))
                {
                    try
                    {
                        client.sender = port.CaptureClient(client);
                    }
                    catch (Exception error) { port.ClientError("Cannot snapshot player: " + error.Message); }
                }
                if (client.sender != null && !client.acknowledged)
                    SendCheckpointChunks(port, client.sender, CheckpointUpload, client.slot, client.epoch, client.floor,
                        client.id, client.host, port.Process, port.Endpoint);
                if (port.Now - client.lastSend >= 0.25f && LocalCheckpointQuiet(port))
                {
                    client.lastSend = port.Now;
                    SendCheckpointPacket(port, port.Endpoint, CheckpointQuiet, client.slot, client.epoch, client.floor,
                        client.id, client.host, port.Process);
                }
            }
            HostBarrier host = port.Host;
            if (host == null) return;
            if (!port.Hosting || port.IsClient || !port.Started || host.floor.epoch != port.Epoch)
            {
                CancelCheckpointTransactions(port);
                return;
            }
            port.Protect();
            bool connected = true;
            foreach (Peer peer in host.roster.Values)
            {
                Peer live;
                connected &= peer.handle.IsValid && port.TryGetPeer(peer.handle, out live) && live == peer
                    && peer.lastRx < port.Timeout(peer) && !peer.recoveryRequired;
            }
            if (!connected || port.Now - host.started > 20f)
            {
                port.HostError("Checkpoint skipped: snapshot barrier timed out; the previous checkpoint is intact.");
                CompleteCheckpointBarrier(port, false);
                return;
            }
            if (!host.capturing)
            {
                if (!HostCheckpointQuiet(port, host)) host.stableSince = -1f;
                else if (host.stableSince < 0f) host.stableSince = port.Now;
                else if (port.Now - host.stableSince >= 0.35f)
                {
                    try
                    {
                        port.CaptureHost(host);
                        host.capturing = true;
                    }
                    catch (Exception error)
                    {
                        port.HostError("Cannot snapshot host: " + error.Message);
                        CompleteCheckpointBarrier(port, false);
                        return;
                    }
                }
            }
            if (host.capturing && host.PlayerCount == host.roster.Count + 1)
            {
                CompleteCheckpointBarrier(port, true);
                return;
            }
            if (port.Now - host.lastSend < 0.25f) return;
            host.lastSend = port.Now;
            foreach (Peer peer in host.roster.Values)
                SendCheckpointPacket(port, peer.handle, host.capturing ? CheckpointCapture : CheckpointPrepare,
                    (byte)peer.assignedSlot, port.Epoch, host.floor.generation, host.id, port.Identity,
                    peer.processIdentity, null, host.floor.cloneSlot);
        }

        // The checkpoint's save records are private plugin types. Keep their representation
        // in the native projection; validation order and atomic roster replacement live here.
        internal interface INpcRecords<TPlayer, TRecord> where TPlayer : class
        {
            Guid Identity(TPlayer player);
            byte Slot(TPlayer player);
            byte[] Journal(TPlayer player);
            List<TRecord> Records(TPlayer player);
            uint Epoch(TRecord record);
            int Floor(TRecord record);
            void ValidateInventory(TPlayer player);
            TRecord CopyAtEpoch(TRecord record, uint epoch);
            void SetJournalAndCrestEpoch(TPlayer player, byte[] journal, uint epoch);
        }

        internal static void ValidateNpcCheckpoint<TPlayer, TRecord>(INpcRecords<TPlayer, TRecord> records,
            TPlayer player, uint epoch, int destinationFloor) where TPlayer : class
        {
            Port.Require(player != null && epoch != 0 && destinationFloor > 0
                && destinationFloor <= ushort.MaxValue, "Invalid NPC checkpoint context.");
            records.ValidateInventory(player);
            NpcTradeCodec.ValidateOwner(records.Journal(player), records.Identity(player), epoch, destinationFloor - 1);
            foreach (TRecord record in records.Records(player))
                Port.Require(NpcCheckpointTrades.InSnapshot(records.Epoch(record), records.Floor(record), epoch, destinationFloor),
                    "NPC contribution is outside the checkpoint snapshot.");
        }

        internal static bool NpcCheckpointMatches<TPlayer, TRecord>(INpcRecords<TPlayer, TRecord> records,
            TPlayer player, Guid participant, byte slot, uint epoch, int destinationFloor) where TPlayer : class
        {
            if (player == null || records.Identity(player) != participant || records.Slot(player) != slot) return false;
            try { ValidateNpcCheckpoint(records, player, epoch, destinationFloor); return true; }
            catch (System.IO.InvalidDataException) { return false; }
        }

        internal static byte[] RebaseRoster<TPlayer, TRecord>(INpcRecords<TPlayer, TRecord> records,
            Dictionary<int, TPlayer>.ValueCollection players, List<NpcTrade> authority,
            uint sourceEpoch, int destinationFloor, uint epoch) where TPlayer : class
        {
            Dictionary<TPlayer, byte[]> trades = new Dictionary<TPlayer, byte[]>();
            Dictionary<TPlayer, List<TRecord>> copies = new Dictionary<TPlayer, List<TRecord>>();
            foreach (TPlayer player in players)
            {
                ValidateNpcCheckpoint(records, player, sourceEpoch, destinationFloor);
                List<TRecord> copy = new List<TRecord>();
                foreach (TRecord source in records.Records(player)) copy.Add(records.CopyAtEpoch(source, epoch));
                copies.Add(player, copy);
                trades.Add(player, NpcCheckpointTrades.Rebase(NpcTradeCodec.DecodeOptional(records.Journal(player)), epoch));
            }
            byte[] authorityBytes = NpcCheckpointTrades.Rebase(authority, epoch);
            foreach (KeyValuePair<TPlayer, List<TRecord>> pair in copies)
            {
                List<TRecord> target = records.Records(pair.Key);
                target.Clear();
                target.AddRange(pair.Value);
                records.SetJournalAndCrestEpoch(pair.Key, trades[pair.Key], epoch);
            }
            return authorityBytes;
        }

        internal static void ValidateNpcRecipients<TPlayer, TRecord>(INpcRecords<TPlayer, TRecord> records,
            List<NpcTrade> authority, Dictionary<int, TPlayer>.ValueCollection players) where TPlayer : class
        {
            foreach (TPlayer player in players)
                NpcCheckpointTrades.ValidateRecipient(authority, records.Journal(player));
        }

        internal static void ValidateNpcRestore<TPlayer, TRecord>(INpcRecords<TPlayer, TRecord> records,
            TPlayer player, Port port) where TPlayer : class
        {
            Port.Require(records.Identity(player) == port.Identity && records.Slot(player) == (port.IsClient ? port.Slot : (byte)0),
                "NPC checkpoint restore has the wrong participant.");
            foreach (TRecord record in records.Records(player))
                Port.Require(records.Epoch(record) == port.Epoch, "NPC checkpoint restore has the wrong epoch.");
            records.ValidateInventory(player);
        }

        internal static void CancelCheckpointTransactions(Port port)
        {
            HostBarrier barrier = port.Host;
            if (barrier != null)
                foreach (Peer peer in barrier.roster.Values)
                    SendCheckpointPacket(port, peer.handle, CheckpointCancel, (byte)peer.assignedSlot, barrier.floor.epoch,
                        barrier.floor.generation, barrier.id, port.Identity, peer.processIdentity);
            port.ReleaseHost();
            port.DiscardPending();
            ReleaseClientCheckpoint(port);
        }

        internal static void CompleteCheckpointBarrier(Port port, bool captured)
        {
            HostBarrier barrier = port.Host;
            if (barrier == null) return;
            if (captured)
            {
                try { port.StageHost(barrier); }
                catch (Exception error)
                {
                    captured = false;
                    port.HostError("Cannot assemble checkpoint: " + error.Message);
                }
                if (captured) port.FinishCapture();
            }
            foreach (Peer peer in barrier.roster.Values)
                SendCheckpointPacket(port, peer.handle, captured ? CheckpointRelease : CheckpointCancel,
                    (byte)peer.assignedSlot, port.Epoch, barrier.floor.generation, barrier.id,
                    port.Identity, peer.processIdentity);
            port.ReleaseHost();
            if (!LocalBlocked(port)) port.Unprotect();
            port.LoadBypass = true;
            try
            {
                port.LoadNative(barrier);
            }
            catch (Exception error) { port.HostError("Native checkpoint transition failed: " + error.Message); }
            finally { port.LoadBypass = false; }
        }
    }
}
