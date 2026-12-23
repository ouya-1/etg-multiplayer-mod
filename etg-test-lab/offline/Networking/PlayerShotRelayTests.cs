#if !M6
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    static class Time { public static float unscaledTime = 10f; }
    static class Mathf { public static int RoundToInt(float value) { return (int)Math.Round(value); } }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = 255;
        class PlayerController { }
        class GameManager
        {
            public static bool HasInstance = true;
            public static readonly GameManager Instance = new GameManager();
            public PlayerController PrimaryPlayer = new PlayerController();
        }
        struct LinearShotModel { }
        static class PlayerShotModel { public static bool Trace; }
        class PeerHandle { }
        class Peer
        {
            public PeerHandle handle = new PeerHandle();
            public int assignedSlot;
            public Guid participantId = Guid.NewGuid();
            public uint originBinding, connectionGeneration, highestPlayerShotId;
            public bool playerShotShell = true, recoveryRequired, transportRecoveryPending;
        }
        class Projectile { }
        class NetworkProjectile { public byte kind; public uint sequence; public float lastPacket; public Projectile projectile { get { return null; } } }
        class PlayerShot
        {
            public NetworkProjectile frame = new NetworkProjectile();
            public ulong productionLease;
            public PlayerShotOwnerLease ownerLease;
            public object visual;
            public float firstSeen;
        }
        readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        PeerHandle manualPeer;
        bool hosting = true, sessionStarted = true, IsClient, ClientRecoveryBlocked, verboseLogs;
        bool gameOverRequested, settlementFinalized, TransportReady = true, admitted = true;
        int hostFloorCounter = 7, myFloor, mySlot;
        uint currentEnvelopeBinding = 41, sessionEpoch = 3;
        Guid wireSessionId = Guid.NewGuid(), participantId = Guid.NewGuid();
        Peer source;
        Action onFrame, onDestroy;
        static int checks;

        static int TargetCount(PlayerShotProductionEntry entry) { return entry.TargetCount; }
#if INLINE_TARGETS
        static PlayerShotProductionTarget TargetAt(PlayerShotProductionEntry entry, int index) { return entry.GetTarget(index); }
        static void Store(PlayerShotProductionEntry e, int i, PlayerShotProductionTarget d) { }
        static bool SameReceipt(PlayerShotProductionTarget a, PlayerShotProductionTarget b) { return ReferenceEquals(a, b); }
        void Retire(PlayerShotProductionEntry e) { RemovePlayerShotProduction(e); }
        static bool HasRecord(PlayerShotProductionEntry e) { return e.record != null; }
        static object Lifetime(PlayerShotProductionEntry e) { return e; }
#else
        // The fixed extractor names the historical three-reference layout INLINE_TARGETS.
        const int PlayerShotLocalCapacity = 1024;
        readonly PlayerShotProductionEntry.Pool productionPool = new PlayerShotProductionEntry.Pool();
        static void ResetTeammateShot(PlayerShot shot, PlayerShotOwnerLease owner, int calibration, bool local)
        { shot.productionLease = 0; shot.ownerLease = null; }
        static PlayerShotProductionEntry.Delivery TargetAt(PlayerShotProductionEntry entry, int index) { return entry.GetTarget(index); }
        static void Store(PlayerShotProductionEntry e, int i, PlayerShotProductionEntry.Delivery d) { e.SetTarget(i, d); }
        static bool SameReceipt(PlayerShotProductionEntry.Delivery a, PlayerShotProductionEntry.Delivery b)
        { return a.stamp == b.stamp && ReferenceEquals(a.destination, b.destination); }
        bool PlayerShotTargetIdentityCurrent(PlayerShotProductionEntry.Delivery d)
        { return !d.retired && PlayerShotTargetIdentityCurrent(d.destination); }
        void Retire(PlayerShotProductionEntry e) { RemovePlayerShotProduction(e.Ticket); }
        static bool HasRecord(PlayerShotProductionEntry e) { return e.hasRecord; }
        static object Lifetime(PlayerShotProductionEntry e) { return e.lease; }
#endif
        static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));

        EtgMultiplayerPlugin()
        {
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                var peer = new Peer { assignedSlot = slot, originBinding = (uint)(40 + slot) };
                remotePlayers.Add(slot, peer);
                peers.Add(peer.handle, peer);
                playerShotAcceptedRecipients[slot - 1] = CapturePlayerShotTarget(peer);
            }
            source = remotePlayers[1];
            playerShotProductionContext = CapturePlayerShotProductionContext();
            localPlayerShotOwner = new PlayerShotOwnerLease { floor = 7, binding = 40 };
        }

        Peer FindPeerBySlot(int slot) { Peer peer; return remotePlayers.TryGetValue(slot, out peer) ? peer : null; }
        bool RemoteIdentityAdmitted(int slot, uint binding, Peer identity) { return admitted; }
        uint LocalOriginBinding() { return 40; }
        bool PrepareLocalPlayerShotOwner() { return true; }
        bool PreparePlayerShotProduction() { return true; }
        bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        void LogBoth(string message) { }
        void DestroyTeammateShot(ulong key) { teammateShots.Remove(key); if (onDestroy != null) onDestroy(); }
        void RetirePlayerShotOwner(int slot, PlayerShotOwnerLease prior)
        {
            playerShotOwners.Remove(slot);
            ClearEndedTeammateShotsForSlot(slot);
        }
        readonly Dictionary<Projectile, PlayerShot> localPlayerShots = new Dictionary<Projectile, PlayerShot>();
        readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>();
        readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>();
        byte[] BuildPlayerShotPacket(List<PlayerShot> shots, int start, int count, uint sample, bool shell, byte[] packet)
        { throw new NotSupportedException(); }
        byte[] BuildPlayerShotEndsPacket(List<uint> ends, PlayerShotOwnerLease lease, byte[] packet)
        { throw new NotSupportedException(); }

#if QUEUED_ENDS
        // The receiver still owns 0x77 admission. Exercise the real 0x78 handler,
        // per-recipient queues, retry credit and relay header writer.
        readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery = new Dictionary<PeerHandle, Peer>();
        enum SendResult { Sent, WouldBlock, NotConnected }
        static class WireProtocol { public const byte ScopeFloor = 1; }
        static class EnvelopeCodec
        {
            public static byte[] RentForSend(byte[] inner, int length, byte scope, ushort floor, uint epoch, Guid session, uint binding)
            {
                byte[] packet = new byte[length];
                Array.Copy(inner, packet, length);
                return packet;
            }
            public static void ReturnAfterSend(byte[] packet) { }
        }
        byte[] sentEnd;
        SendResult TrySendTo(byte[] packet, PeerHandle handle) { sentEnd = packet; return SendResult.Sent; }
        void ShotDropLog(string op, string message) { throw new Exception(message); }

        bool EndQueues(int recipients, int count)
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                var queue = playerShotEndQueues[slot];
                int expected = slot > 1 && slot <= recipients + 1 ? count : 0;
                if ((queue == null ? 0 : queue.rows.Count) != expected) return false;
                if (expected != 0 && (queue.destination.slot != slot || !PlayerShotTargetIdentityCurrent(queue.destination))) return false;
            }
            return true;
        }

        bool HandlePlayerShots(byte[] packet, out PlayerShotProductionEntry.AdmittedRows acceptedRows)
        {
            acceptedRows = new PlayerShotProductionEntry.AdmittedRows { receivedAt = Time.unscaledTime };
#else
        bool HandlePlayerShots(byte[] packet)
        {
#endif
            int slot = packet[5];
            for (int index = 0; index < packet[6]; index++)
            {
                int offset = PlayerShotHeaderSize + index * PlayerShotRecordSize;
                uint id = BitConverter.ToUInt32(packet, offset);
                if (IsTeammateShotEnded(slot, id)) continue;
                ulong key = PlayerShotKey(slot, id);
                PlayerShot shot;
                if (!teammateShots.TryGetValue(key, out shot)) teammateShots[key] = shot = new PlayerShot();
#if QUEUED_ENDS
                else if (ReferenceEquals(shot.ownerLease, playerShotOwners[slot])
                    && unchecked((int)(BitConverter.ToUInt32(packet, 8) - shot.frame.sequence)) <= 0) continue;
                acceptedRows.Set(index);
#endif
                shot.ownerLease = playerShotOwners[slot];
                shot.frame.sequence = BitConverter.ToUInt32(packet, 8);
                shot.frame.lastPacket = Time.unscaledTime;
                shot.frame.kind = packet[offset + 8];
            }
            if (onFrame != null) onFrame();
            return true;
        }

        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            checks++;
        }

        static byte[] Packet(bool ending, int count, uint first, uint sequence, uint sample)
        {
            int stride = ending ? 4 : PlayerShotRecordSize;
            var packet = new byte[PlayerShotHeaderSize + stride * count];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = ending ? MsgPlayerShotEnds : MsgPlayerShots;
            packet[5] = 3;
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, sequence);
            ProjectileWire.WriteUInt32(packet, 12, 7);
            ProjectileWire.WriteUInt32(packet, 16, 41);
            ProjectileWire.WriteUInt32(packet, 20, sample);
            for (int index = 0; index < count; index++)
            {
                int offset = PlayerShotHeaderSize + index * stride;
                ProjectileWire.WriteUInt32(packet, offset, first + (uint)index);
                if (ending) continue;
                packet[offset + 8] = 1;
                ProjectileWire.WriteSingle(packet, offset + 12, 15.25f + index);
            }
            return packet;
        }

        void Receive(byte[] packet) { RelayPlayerShotPacket(packet, source.handle, packet[4] == MsgPlayerShotEnds); }
        PlayerShotProductionEntry Entry(uint id) { return playerShotProduction[PlayerShotKey(1, id)]; }

        static void AdmissionAndLifetime()
        {
            var host = new EtgMultiplayerPlugin();
            byte[] live = Packet(false, 2, 7, uint.MaxValue, 100);
            host.currentEnvelopeBinding++;
            host.Receive(live);
            Check(host.playerShotProduction.Count == 0 && live[5] == 3, "reject binding before changing source slot");
            host.currentEnvelopeBinding--;
            host.Receive(live);
            var first = host.Entry(7);
            var second = host.Entry(8);
            Check(first.slot == 1 && first.owner == host.playerShotOwners[1] && host.source.highestPlayerShotId == 8,
                "connection supplies slot and owner");
            Check(TargetCount(first) == 2 && TargetAt(first, 0).slot == 2 && TargetAt(first, 1).slot == 3,
                "relay excludes source");
            var birth = TargetAt(first, 0);
            birth.birthSent = true;
            Store(first, 0, birth);
            Check(!TargetAt(second, 0).birthSent && !TargetAt(first, 1).birthSent, "independent recipient state");
            var record = first.record;
            live = Packet(false, 2, 7, 1, 201);
            live[PlayerShotHeaderSize + 9] = PlayerShotTerminalReplay;
            ProjectileWire.WriteSingle(live, PlayerShotHeaderSize + 12, -31.5f);
            host.Receive(live);
            host.Receive(Packet(false, 2, 7, uint.MaxValue, 101));
            Check(first.version == 2 && first.record == record, "wrap advances once, old sequence cannot overwrite");
            byte[] end = Packet(true, 2, 7, 8, 305);
            host.Receive(end);
            Array.Clear(live, 0, live.Length);
            Array.Clear(end, 0, end.Length);
            var batch = new List<PlayerShotProductionEntry> { first, second };
            byte[] frame = host.BuildPlayerShotProductionBatch(batch,
#if !QUEUED_ENDS
                false,
#endif
                true, new byte[PlayerShotHeaderSize + 2 * PlayerShotRecordSize]);
            Check(IsCompletePlayerShotPacket(frame, false) && frame[5] == 1 && BitConverter.ToUInt32(frame, 8) == 1
                && BitConverter.ToUInt32(frame, 20) == 201 && BitConverter.ToUInt32(frame, 16) == 41,
                "queued birth retains original source header after end and buffer reuse");
            Check(frame[PlayerShotHeaderSize + 9] == PlayerShotTerminalReplay && BitConverter.ToSingle(frame, PlayerShotHeaderSize + 12) == -31.5f
                && BitConverter.ToUInt32(frame, PlayerShotHeaderSize + PlayerShotRecordSize) == 8, "independent queued frame records");
            float expires = first.replayUntil;
            Time.unscaledTime += .1f;
            host.Receive(Packet(true, 2, 7, 9, 600));
            ulong firstKey = first.key;
            object oldLife = Lifetime(second);
#if QUEUED_ENDS
            // Recipient 2 already has the terminal pose; 3 is still waiting for it.
            Check(host.UpdatePlayerShotDeliveries(first.Ticket, Time.unscaledTime)
                && !host.UpdatePlayerShotDeliveries(second.Ticket, Time.unscaledTime), "only pending terminal birth holds a lease");
            var queue = host.playerShotEndQueues[2];
            Check(queue.rows.Count == 2 && host.playerShotEndQueues[3].rows.Count == 1
                && host.SendPlayerShotEndBatch(queue, 0, Time.unscaledTime), "both admitted end IDs dispatched");
            byte[] ends = host.sentEnd;
#else
            byte[] ends = host.BuildPlayerShotProductionBatch(batch, true, true, new byte[PlayerShotHeaderSize + 8]);
#endif
            Check(IsCompletePlayerShotPacket(ends, true) && ends[5] == 1 && BitConverter.ToUInt32(ends, 8) == 8
                && BitConverter.ToUInt32(ends, 20) == 305 && BitConverter.ToUInt32(ends, PlayerShotHeaderSize + 4) == 8
                && first.replayUntil == expires && host.playerShotSequence == 0, "duplicate end cannot renew or retimestamp");
            host.Retire(first);
            host.Receive(Packet(true, 1, 7, 10, 601));
            Check(!host.playerShotProduction.ContainsKey(firstKey), "ended ID cannot reopen a retired entry");
            host.source.originBinding = host.currentEnvelopeBinding = 99;
            byte[] rebound = Packet(false, 1, 8, 1, 700);
            ProjectileWire.WriteUInt32(rebound, 16, 99);
            host.Receive(rebound);
            Check(!Equals(Lifetime(host.Entry(8)), oldLife) && host.Entry(8).owner.binding == 99, "replacement binding owns new sequence");
            var changed = new EtgMultiplayerPlugin();
            changed.onFrame = delegate { changed.source.connectionGeneration++; };
            changed.Receive(Packet(false, 1, 12, 1, 10));
            Check(changed.playerShotProduction.Count == 0 && changed.source.highestPlayerShotId == 0,
                "callback invalidation stops relay before queue and high-water mark");
            host.playerShotSequence = uint.MaxValue;
            byte[] local = host.BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 850);
            Check(IsCompletePlayerShotPacket(local, false) && local[5] == 0 && BitConverter.ToUInt32(local, 8) == 1
                && BitConverter.ToUInt32(local, 20) == 850 && BitConverter.ToUInt32(local, 16) == 40, "local sequence skips zero");
        }

        static void SourceIdentityChanges()
        {
            var host = new EtgMultiplayerPlugin();
            host.Receive(Packet(false, 1, 7, 1, 100));
            var first = host.Entry(7);
            object oldLife = Lifetime(first);
            var origin = first.origin;
            host.source.connectionGeneration++;
            host.Receive(Packet(false, 1, 7, 2, 200));
            var next = host.Entry(7);
            Check(!Equals(Lifetime(next), oldLife) && !host.PlayerShotTargetIdentityCurrent(origin)
                && host.PlayerShotProductionEntryCurrent(next), "new generation cannot inherit queued source identity");

            var replacement = new EtgMultiplayerPlugin();
            var previous = replacement.source;
            replacement.source = new Peer { handle = previous.handle, assignedSlot = previous.assignedSlot,
                participantId = previous.participantId, originBinding = previous.originBinding,
                connectionGeneration = previous.connectionGeneration };
            replacement.peers[previous.handle] = replacement.source;
            replacement.remotePlayers[1] = replacement.source;
            replacement.Receive(Packet(false, 1, 12, 1, 300));
            Check(replacement.Entry(12).origin.peer == replacement.source
                && replacement.playerShotAcceptedRecipients[0].peer == previous, "new peer does not rewrite the recipient roster");

            var moved = new EtgMultiplayerPlugin();
            moved.peers.Remove(moved.source.handle);
            moved.source.handle = new PeerHandle();
            moved.peers.Add(moved.source.handle, moved.source);
            moved.Receive(Packet(false, 1, 17, 1, 400));
            Check(moved.Entry(17).origin.handle == moved.source.handle, "endpoint change supersedes the accepted handle");
            moved.playerShotAcceptedRecipients[0] = null;
            moved.Receive(Packet(true, 1, 18, 2, 500));
#if QUEUED_ENDS
            Check(moved.EndQueues(2, 1) && moved.playerShotEndQueues[2].rows[0].id == 18
                && !moved.playerShotProduction.ContainsKey(PlayerShotKey(1, 18)) && moved.playerShotAcceptedRecipients[0] == null,
#else
            Check(moved.Entry(18).ended && moved.playerShotAcceptedRecipients[0] == null,
#endif
                "end-only relay without a recipient record does not enroll a target");
        }

        static void OrderedTargets()
        {
            var host = new EtgMultiplayerPlugin();
            var local = new PlayerShotProductionEntry { context = host.playerShotProductionContext };
            host.CapturePlayerShotTargets(local, null);
            Check(TargetCount(local) == 3 && TargetAt(local, 0).slot == 1 && TargetAt(local, 1).slot == 2
                && TargetAt(local, 2).slot == MaxPeers, "local fan-out includes the highest legal slot");

            var peer = host.remotePlayers[2];
            peer.recoveryRequired = true;
            host.Receive(Packet(false, 1, 1, 1, 100));
            var entry = host.Entry(1);
            var lastSlot = TargetAt(entry, 0);
            Check(TargetCount(entry) == 1 && lastSlot.slot == MaxPeers, "recovering peer excluded");
            peer.recoveryRequired = false;
            host.Receive(Packet(false, 1, 1, 2, 200));
            var added = TargetAt(entry, 1);
            Check(TargetCount(entry) == 2 && SameReceipt(TargetAt(entry, 0), lastSlot) && added.slot == 2,
                "recovered peer appends without sorting");
            added.retired = true;
            Store(entry, 1, added);
            peer.transportRecoveryPending = true;
            host.Receive(Packet(false, 1, 1, 3, 300));
            Check(SameReceipt(TargetAt(entry, 1), added), "pending transport cannot reacquire");
            peer.transportRecoveryPending = false;
            host.Receive(Packet(false, 1, 1, 4, 400));
            var current = TargetAt(entry, 1);
            Check(!SameReceipt(current, added) && !current.retired && current.slot == 2, "same peer reacquires retired slot");
            peer.participantId = Guid.NewGuid();
            Check(!host.PlayerShotTargetIdentityCurrent(current), "participant change alone invalidates receipt");
            host.playerShotAcceptedRecipients[1] = host.CapturePlayerShotTarget(peer);
            host.Receive(Packet(false, 1, 1, 5, 500));
            Check(TargetCount(entry) == 2 && SameReceipt(TargetAt(entry, 0), lastSlot) && !SameReceipt(TargetAt(entry, 1), current)
                && host.PlayerShotTargetIdentityCurrent(TargetAt(entry, 1)), "participant replaced in place");
        }

        static void RecipientChanges()
        {
            var host = new EtgMultiplayerPlugin();
            host.Receive(Packet(false, 2, 1, 1, 100));
            var first = TargetAt(host.Entry(1), 0);
            var second = TargetAt(host.Entry(2), 0);
#if QUEUED_ENDS
            host.Receive(Packet(true, 1, 101, 2, 200));
            host.Receive(Packet(true, 1, 102, 3, 300));
            var queue = host.playerShotEndQueues[2];
            float due = queue.rows[1].nextAttemptAt;
            Check(host.SendPlayerShotEndBatch(queue, 0, Time.unscaledTime) && queue.rows[0].sent
                && queue.rows[0].nextAttemptAt > due && !host.playerShotEndQueues[3].rows[0].sent,
                "end retry credit belongs to just one recipient and sequence");
#else
            first.endSent = true;
            first.nextEndAt = 11f;
#endif
            first.sentVersion = 1;
            first.retired = true;
            Store(host.Entry(1), 0, first);
#if QUEUED_ENDS
            Check(!queue.rows[1].sent && queue.rows[1].nextAttemptAt == due && second.sentVersion == 0
#else
            Check(!second.endSent && second.nextEndAt == 0f && second.sentVersion == 0
#endif
                && host.PlayerShotTargetIdentityCurrent(second) && host.PlayerShotTargetIdentityCurrent(host.playerShotAcceptedRecipients[1]),
                "retirement, versions and retry timers belong to one entry");
            host.Receive(Packet(false, 2, 1, 2, 200));
            Check(!SameReceipt(TargetAt(host.Entry(1), 0), first) && SameReceipt(TargetAt(host.Entry(2), 0), second),
                "reacquire only the retired delivery");
            var recipient = host.remotePlayers[2];
            recipient.connectionGeneration++;
            host.Receive(Packet(true, 1, 3, 3, 300));
#if QUEUED_ENDS
            Check(!host.PlayerShotTargetIdentityCurrent(second) && queue.rows.Count == 1 && queue.rows[0].id == 3
                && host.PlayerShotTargetIdentityCurrent(queue.destination),
#else
            Check(!host.PlayerShotTargetIdentityCurrent(second) && host.PlayerShotTargetIdentityCurrent(TargetAt(host.Entry(3), 0)),
#endif
                "new end uses current peer even before the roster refreshes");
            host.playerShotAcceptedRecipients[1] = host.CapturePlayerShotTarget(recipient);
            host.Receive(Packet(false, 2, 1, 4, 400));
            Check(!SameReceipt(TargetAt(host.Entry(2), 0), second) && host.PlayerShotTargetIdentityCurrent(TargetAt(host.Entry(2), 0))
                && !SameReceipt(TargetAt(host.Entry(1), 0), TargetAt(host.Entry(2), 0)), "replacement recipient gets separate fresh deliveries");

            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, mySlot = 1, myFloor = 7 };
            var transport = new Peer();
            var identity = new Peer { handle = transport.handle, originBinding = 40 };
            client.manualPeer = transport.handle;
            client.peers.Add(transport.handle, transport);
            client.remotePlayers.Add(0, identity);
            var context = client.CapturePlayerShotProductionContext();
            var local = new PlayerShotProductionEntry { context = context };
            var other = new PlayerShotProductionEntry { context = context };
            client.CapturePlayerShotTargets(local, null);
            client.CapturePlayerShotTargets(other, null);
            var retired = TargetAt(local, 0);
            retired.retired = true;
            Store(local, 0, retired);
            Check(client.PlayerShotProductionContextCurrent(context) && client.PlayerShotTargetIdentityCurrent(TargetAt(other, 0))
                && !client.PlayerShotTargetIdentityCurrent(TargetAt(local, 0)), "client deliveries cannot retire the session target");
            client.admitted = false;
            Check(!client.PlayerShotProductionContextCurrent(context), "client still requires an admitted identity");
            client.admitted = true;
            transport.transportRecoveryPending = true;
            Check(!client.PlayerShotProductionContextCurrent(context), "client rejects recovering transport");
            transport.transportRecoveryPending = false;
            client.remotePlayers[0] = new Peer { handle = identity.handle, originBinding = identity.originBinding,
                participantId = identity.participantId };
            Check(!client.PlayerShotProductionContextCurrent(context) && !client.PlayerShotTargetIdentityCurrent(TargetAt(other, 0)),
                "equivalent replacement identity object invalidates both receipts");
            client.remotePlayers[0] = identity;
            identity.originBinding++;
            Check(!client.PlayerShotProductionContextCurrent(context) && !client.PlayerShotTargetIdentityCurrent(TargetAt(other, 0)),
                "previous host binding invalidates client context and delivery");
            context = client.CapturePlayerShotProductionContext();
            transport.connectionGeneration++;
            Check(!client.PlayerShotProductionContextCurrent(context), "transport generation is independent of host identity");
        }

        static void EndAdmission()
        {
            var host = new EtgMultiplayerPlugin();
            for (uint id = 1; id <= EndedShotsPerSlotCapacity; id++) host.MarkTeammateShotEnded(1, id);
            const uint first = EndedShotsPerSlotCapacity + 1, lastId = first + 239;
            byte[] full = Packet(true, 240, first, 9, 900);
            ProjectileWire.WriteUInt32(full, PlayerShotHeaderSize + 4, 1);
            ProjectileWire.WriteUInt32(full, PlayerShotHeaderSize + 8, first);
            host.Receive(full);
#if QUEUED_ENDS
            var rows = host.playerShotEndQueues[2].rows;
            bool admitted = host.EndQueues(2, 238) && host.playerShotProduction.Count == 0;
            for (int slot = 2; slot <= 3; slot++)
            {
                var queue = host.playerShotEndQueues[slot];
                int stale = 0;
                foreach (var row in queue.rows) if (row.id == 1) stale++;
                Console.WriteLine("SATURATED latch={0} slot={1} expected=238 actual={2} staleId1={3}",
                    EndedShotsPerSlotCapacity, slot, queue.rows.Count, stale);
                admitted &= stale == 0;
                Check(queue.rows[queue.rows.Count - 1].id == lastId && host.SendPlayerShotEndBatch(queue, 0, Time.unscaledTime)
                    && host.sentEnd[6] == queue.rows.Count, "end-only dispatch at maximum packet count");
            }
            Time.unscaledTime += PlayerShotEndRepeatWindow + .01f;
            for (int slot = 2; slot <= 3; slot++) host.PrunePlayerShotEnds(host.playerShotEndQueues[slot], Time.unscaledTime);
            host.Receive(Packet(true, 2, lastId, 10, 901));
            Check(host.EndQueues(2, 1) && rows[0].id == lastId + 1, "short next packet refreshes first-seen flags");
            Check(admitted, "all IDs classified before latch eviction and repeated IDs only enqueue once");
#else
            Check(host.playerShotProduction.Count == 238 && !host.playerShotProduction.ContainsKey(PlayerShotKey(1, 1)),
                "all IDs classified before latch eviction and repeated IDs only enqueue once");
            var last = host.Entry(lastId);
            Check(last.ended && !HasRecord(last) && TargetCount(last) == 2, "end-only entry at maximum packet count");
            ulong lastKey = last.key;
            host.Retire(last);
            host.Receive(Packet(true, 2, lastId, 10, 901));
            Check(!host.playerShotProduction.ContainsKey(lastKey) && host.Entry(lastId + 1).ended,
                "short next packet refreshes first-seen flags");
#endif
        }

        static void Allocations()
        {
            var host = new EtgMultiplayerPlugin();
            var live = Packet(false, 20, 1, 1, 200);
            var end = Packet(true, 240, 101, 2, 300);
            host.Receive(live);
            host.Receive(end);
            for (int round = 0; round < 2; round++)
            {
                long start = Allocated();
                for (uint sequence = 0; sequence < 1000; sequence++)
                {
                    ProjectileWire.WriteUInt32(live, 8, sequence + (uint)(round * 1000) + 2);
                    host.Receive(live);
                }
                long update = Allocated() - start;
                start = Allocated();
                for (int repeat = 0; repeat < 1000; repeat++) host.Receive(end);
                long repeatEnd = Allocated() - start;
                if (round == 1) Console.WriteLine("ALLOC update={0} ALLOC repeatEnd={1}", update, repeatEnd);
            }
#if QUEUED_ENDS
            Check(host.Entry(1).version == 2001 && host.playerShotProduction.Count == 20 && host.EndQueues(2, 240),
                "allocation samples admit every update");
#else
            Check(host.Entry(1).version == 2001 && host.playerShotProduction.Count == 260, "allocation samples admit every update");
#endif
            for (int recipients = 0; recipients <= 2; recipients++)
            {
                var fresh = new EtgMultiplayerPlugin();
                for (int slot = recipients + 2; slot <= MaxPeers; slot++)
                {
                    fresh.peers.Remove(fresh.remotePlayers[slot].handle);
                    fresh.remotePlayers.Remove(slot);
                    fresh.playerShotAcceptedRecipients[slot - 1] = null;
                }
                // Warm the latch, receiver-side shot objects, routes, dictionaries and pool first.
                long cold = Allocated();
                fresh.Receive(live);
                fresh.Receive(end);
                cold = Allocated() - cold;
                for (uint id = 1; id <= 20; id++) fresh.Retire(fresh.Entry(id));
#if QUEUED_ENDS
                for (int slot = 2; slot <= 1 + recipients; slot++) fresh.playerShotEndQueues[slot].Clear();
#else
                for (uint id = 101; id <= 340; id++) fresh.Retire(fresh.Entry(id));
#endif
                fresh.ClearEndedTeammateShotsForSlot(1);
                ProjectileWire.WriteUInt32(live, 8, BitConverter.ToUInt32(live, 8) + 1u);
                Console.WriteLine("COLD recipients={0} allocated={1}", recipients, cold);
                long before = Allocated();
                fresh.Receive(live);
                long birth = Allocated() - before;
                before = Allocated();
                fresh.Receive(end);
                long endOnly = Allocated() - before;
#if QUEUED_ENDS
                Check(fresh.playerShotProduction.Count == 20 && TargetCount(fresh.Entry(20)) == recipients
                    && fresh.IsTeammateShotEnded(1, 340) && fresh.EndQueues(recipients, 240),
                    "both samples retained their entries and recipients");
#else
                Check(fresh.playerShotProduction.Count == 260 && TargetCount(fresh.Entry(20)) == recipients
                    && TargetCount(fresh.Entry(340)) == recipients, "both samples retained their entries and recipients");
#endif
#if !INLINE_TARGETS
                Check(birth == 0 && endOnly == 0, "warmed relay and end-only lifecycle allocated");
#endif
                Console.WriteLine("ALLOC birth{0}={1} ALLOC endOnly{0}={2}", recipients, birth, endOnly);
            }
        }

#if !INLINE_TARGETS
        static void ReuseBoundaries()
        {
            var host = new EtgMultiplayerPlugin();
            var pose = Packet(false, 1, 77, 1, 100);
            pose[PlayerShotHeaderSize + 9] = PlayerShotTerminalReplay;
            host.Receive(pose);
            var e = host.Entry(77);
            var bytes = e.record;
            var stale = e.Ticket;
            host.RemovePlayerShotProduction(stale);
            host.RemovePlayerShotProduction(stale);
            host.Receive(pose);
            Check(host.playerShotProduction.Count == 0, "same accepted observation cannot rent again after retirement");
            host.Receive(Packet(true, 1, 78, 2, 110));
#if QUEUED_ENDS
            Check(host.EndQueues(2, 1) && host.playerShotEndQueues[2].rows[0].id == 78
                && host.productionPool.freeProduction.Count == PlayerShotProductionCapacity, "stand-alone end took a pose lease");
            var end = host.productionPool.Reserve(PlayerShotKey(1, 78), false);
            end.owner = host.playerShotEndQueues[2].rows[0].owner;
#else
            var end = host.Entry(78);
#endif
            var batch = new List<PlayerShotProductionEntry> { end };
            Check(ReferenceEquals(e, end) && ReferenceEquals(bytes, end.record) && !end.hasRecord && end.lease > stale.lease
#if QUEUED_ENDS
                && host.BuildPlayerShotProductionBatch(batch, true, new byte[128]) == null, "end-only rejects poisoned pose");
            host.productionPool.AbortReserved(end.Ticket);
            host.productionPool.Unpin(end.Ticket);
#else
                && host.BuildPlayerShotProductionBatch(batch, false, true, new byte[128]) == null, "end-only rejects poisoned pose");
            host.Retire(end);
#endif
            var local = host.productionPool.Reserve(77, true);
            Check(local == e && !local.hasRecord && local.local.productionLease == local.lease
                && local.endSequence == 0 && local.TargetCount == 0 && local.origin == null, "relay to local reset");
            var reserved = local.Ticket;
            host.productionPool.AbortReserved(reserved);
            host.productionPool.Unpin(reserved);
            var fresh = Packet(false, 1, 77, 3, 120);
            host.Receive(fresh);
            var next = host.Entry(77);
            host.RemovePlayerShotProduction(stale);
            Check(next == e && next.hasRecord && next.lease > reserved.lease && !stale.Matches(host)
                && ReferenceEquals(bytes, next.record) && host.Entry(77) == next, "same key reused safely");
            for (int i = 0; i < PlayerShotRecordSize; i++)
                Check(bytes[i] == fresh[PlayerShotHeaderSize + i], "fresh 52-byte copy");
            host.source.assignedSlot = MaxPeers + 1;
            host.Receive(Packet(false, 1, 87, 4, 130));
            Check(host.playerShotProduction.Count == 1 && host.AcceptedPlayerShotTarget(host.source) == null
                && host.CapturePlayerShotTarget(host.source) == null, "out-of-range slot rejected");
            host.Retire(next);
            host.productionPool.nextProductionLease = ulong.MaxValue;
            Check(host.productionPool.Reserve(81, false) == null && host.productionPool.freeProduction.Count == 4096,
                "lease exhaustion cannot wrap");

            host = new EtgMultiplayerPlugin();
            for (uint id = 1; id <= 240; id++) host.MarkTeammateShotEnded(1, id);
            host.onDestroy = delegate {
                host.onDestroy = null;
                host.Receive(Packet(true, 240, 1, 2, 200));
            };
            host.Receive(Packet(true, 240, 500, 1, 100));
#if QUEUED_ENDS
            Check(host.EndQueues(2, 240) && host.playerShotEndQueues[2].rows[0].id == 500
                && host.playerShotEndQueues[2].rows[239].id == 739 && host.playerShotEndQueues[2].rows[0].sequence == 1
                && host.playerShotEndQueues[2].rows[239].sequence == 1, "nested 240-end packet cannot overwrite outer mask");
#else
            Check(host.playerShotProduction.Count == 240 && host.Entry(500).endSequence == 1
                && host.Entry(739).endSequence == 1, "nested 240-end packet cannot overwrite outer mask");
#endif

            host = new EtgMultiplayerPlugin();
            for (uint id = 1; id <= 4080; id += 240) host.Receive(Packet(true, 240, id, id, 100));
            host.Receive(Packet(true, 16, 4081, 4081, 100));
#if QUEUED_ENDS
            Check(host.EndQueues(2, 4096) && host.playerShotEndQueues[2].rows[0].id == 1
                && host.playerShotProduction.Count == 0 && host.playerShotProductionCapacityDrops == 0, "full per-recipient capacity");
            host.Receive(Packet(true, 1, 4097, 4097, 100));
            Check(host.EndQueues(0, 0) && host.playerShotProductionCapacityDrops == 2
                && host.pendingTransportRecovery.Count == 2 && host.remotePlayers[2].transportRecoveryPending
                && host.remotePlayers[3].transportRecoveryPending, "overflow requires recovery, not silent eviction");
            host.remotePlayers[2].transportRecoveryPending = host.remotePlayers[3].transportRecoveryPending = false;
            host.pendingTransportRecovery.Clear();
            host.Receive(Packet(true, 1, 4097, 4098, 110));
            Check(host.EndQueues(0, 0), "latched duplicate cannot reopen either queue after recovery");
            // End rows no longer consume production leases. Saturate that pool independently.
            var reservedEntries = new PlayerShotProductionEntry.EntryTicket[4096];
            for (uint i = 0; i < reservedEntries.Length; i++)
                reservedEntries[i] = host.productionPool.Reserve(i + 1, false).Ticket;
            Check(host.productionPool.freeProduction.Count == 0 && host.productionPool.Reserve(4097, false) == null
                && reservedEntries[0].entry.lease == reservedEntries[0].lease, "capacity drops rather than evicts");
            foreach (var held in reservedEntries)
            {
                host.productionPool.AbortReserved(held);
                host.productionPool.Unpin(held);
            }
#else
            host.Receive(Packet(true, 1, 4097, 4097, 100));
            Check(host.playerShotProduction.Count == 4096 && host.productionPool.freeProduction.Count == 0
                && host.playerShotProductionCapacityDrops == 1, "capacity drops rather than evicts");
            host.Retire(host.Entry(1));
            host.Receive(Packet(true, 1, 4097, 4098, 110));
#endif
            Check(host.IsTeammateShotEnded(1, 4097) && !host.playerShotProduction.ContainsKey(PlayerShotKey(1, 4097)),
                "known full-queue policy: duplicate cannot reopen latched end");
            while (host.playerShotProductionHead != null) host.Retire(host.playerShotProductionHead);
            Check(host.productionPool.freeProduction.Count == 4096 && host.productionPool.detachedEntries == 0, "full drain");
        }
#endif

        static int Main()
        {
            try { Run(); return 0; }
            catch (Exception e) { Console.Error.WriteLine("SHOT_RELAY checks={0} FAIL: {1}", checks, e); return 1; }
        }

        static void Run()
        {
            AdmissionAndLifetime();
            SourceIdentityChanges();
            OrderedTargets();
            RecipientChanges();
            Allocations();
#if !INLINE_TARGETS
            ReuseBoundaries();
#endif
            EndAdmission();
            Console.WriteLine("SHOT_RELAY checks={0} failures=0", checks);
        }
    }
}
#else
// The real setter observer, hand confirmation, operation pulse, receive gate
// and 0x77 record writer are compiled by test_m6_chest_volley.ps1.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static int frameCount; }
}

namespace EtgMultiplayer
{
    public class PlayerController { public Gun CurrentGun, CurrentSecondaryGun; }
    public class PlayerSpaceshipController : PlayerController {}
    public class Projectile
    {
        public PlayerController Owner;
        public bool special, destroyed;
        public static bool operator ==(Projectile a, Projectile b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (ReferenceEquals(a, null)) return b.destroyed;
            if (ReferenceEquals(b, null)) return a.destroyed;
            return false;
        }
        public static bool operator !=(Projectile a, Projectile b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class ProjectileModule
    {
        public enum ShootStyle { SemiAutomatic, Automatic, Beam, Charged, Burst }
        public enum ProjectileSequenceStyle { Random, Ordered }
        public ShootStyle shootStyle;
        public ProjectileSequenceStyle sequenceStyle;
        public static readonly Projectile Plain = new Projectile();
        public List<Projectile> projectiles = new List<Projectile> { Plain };
        public bool usesOptionalFinalProjectile;
        public Projectile finalProjectile;
        public bool IsDuctTapeModule, isExternalAddedModule, mirror, inverted, alternateAngle;
        public int CloneSourceIndex = -1;
        public float angleFromAim, angleVariance, positionOffset;
    }
    public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
    public class Gun
    {
        public PlayerController CurrentOwner;
        public int PickupObjectId = 38;
        public bool IsHeroSword, IsTrickGun;
        public string reloadAnimation, alternateReloadAnimation, shootAnimation, alternateShootAnimation;
        public int GetInstanceID() { return GetHashCode(); }
        public ProjectileModule singleModule = new ProjectileModule();
        public ProjectileModule DefaultModule { get { return Volley == null ? singleModule : Volley.projectiles[0]; } }
        public ProjectileVolleyData Volley, RawSourceVolley, alternateVolley;
        public Projectile LastProjectile;
    }
    static class PickupObjectDatabase
    {
        public static Gun stock;
        public static Gun GetById(int id) { return stock; }
    }
    static class AllocA1Pilot
    {
        internal const int PlayerShotWireBit = 1;
        internal static bool legacy;
        internal static bool Legacy(int bit) { return legacy; }
    }
    static class CompatShotShell { public const byte Kind = 3, ChargedArt = 0x20; }
    class GameManager
    {
        public static readonly GameManager Instance = new GameManager();
        public readonly PlayerController PrimaryPlayer = new PlayerController();
    }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private static readonly System.Reflection.FieldInfo GunRawVolleyField = typeof(Gun).GetField("RawSourceVolley");
        private class Toggle { public bool Value = true; }
        private readonly Toggle cfgShadowPlayerGuns = new Toggle();
        private bool coopPastDuelActive;
        private class Catalog
        {
            public Gun stock = new Gun();
            public Gun ShadowGun(int id) { return id == stock.PickupObjectId ? stock : null; }
        }
        private class Hands { public ShadowShotHand primaryShot, secondaryShot; }
        private readonly Hands weaponsState = new Hands();
        private readonly Catalog pickupWireMap = new Catalog();
        private static bool ShadowShotRequiresAuthoritativeRelay(Projectile p) { return p.special; }
        private bool NeedsSynergyRelay(Gun gun, PlayerController owner, Projectile p, int source) { return false; }
        private class Vec { public float x, y, z; }
        private class NetworkProjectile
        {
            public uint id;
            public ushort template = 38, spriteId;
            public byte module, variant, kind = 1, flags;
            public float angle;
            public Vec position = new Vec(), velocity = new Vec(), scale = new Vec();
        }
        private class Color { public byte r, g, b, a; }
        private class PlayerShot
        {
            public object ownerLease;
            public NetworkProjectile frame = new NetworkProjectile();
            public bool derivedVisual, shell;
            public float height;
            public Color color = new Color();
        }
        private readonly object localPlayerShotOwner = new object();
        private byte[] BuildPlayerShotHeader(byte op, int n, int stride, uint millis, byte[] buffer)
        {
            byte[] data = new byte[PlayerShotHeaderSize + n * stride];
            data[4] = op; data[6] = (byte)n;
            return data;
        }
        private static int checks;
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("volley: " + message);
            checks++;
        }
        private bool Fire(Gun gun, ProjectileModule module, bool special, int expectedSource = 38)
        {
            Projectile p = new Projectile { Owner = gun.CurrentOwner, special = special };
            gun.LastProjectile = p;
            RememberFiredShot(gun, module);
            ConfirmDirectShadowShot(p);
            bool shadow = ShadowDrawsPlayerShot(p.Owner, p);
            Check(PlayerShotSourceId(p) == (module.IsDuctTapeModule || module.isExternalAddedModule ? -1 : expectedSource),
                "source ownership");
            ForgetFiredShot(p);
            Check(!firedShotSources.ContainsKey(p), "pool boundary");
            return shadow;
        }
        private void TemplateRoute(Gun gun, bool direct, string label, int expectedSource = 38)
        {
            Time.frameCount++;
            bool skip77 = Fire(gun, gun.DefaultModule, false, expectedSource);
            Check(skip77 == direct, "relay route: " + label);
            ushort op = 0, last = 0;
            byte state = weaponsState.primaryShot.Sample(gun, PhaseFire, ref op, op);
            Check(TakeShadowShot(state, op, ref last) == direct, "direct pulse: " + label);
            Check(!TakeShadowShot(state, op, ref last), "duplicate pulse: " + label);
            if (!skip77) {
                var rows = new List<PlayerShot> { new PlayerShot { ownerLease = localPlayerShotOwner } };
                byte[] wire = BuildPlayerShotPacket(rows, 0, 1, 5);
                Check(wire[4] == 0x77 && wire[6] == 1, "one authoritative row: " + label);
            }
        }
        private void CandidateRoutes(Gun gun)
        {
            Projectile a = ProjectileModule.Plain, b = new Projectile();
            ProjectileModule live = gun.singleModule, stock = pickupWireMap.stock.singleModule;
            TemplateRoute(gun, true, "one template");
            live.projectiles.Add(b); stock.projectiles.Add(b);
            TemplateRoute(gun, false, "mixed random");
            live.sequenceStyle = stock.sequenceStyle = ProjectileModule.ProjectileSequenceStyle.Ordered;
            TemplateRoute(gun, false, "mixed ordered");
            live.projectiles[1] = a;
            TemplateRoute(gun, false, "stock alone has alternatives");
            stock.projectiles[1] = a;
            TemplateRoute(gun, true, "aliased slots");
            live.projectiles.RemoveAt(1);
            stock.projectiles.RemoveAt(1);
            live.projectiles.Add(null);
            TemplateRoute(gun, false, "live has a null slot");
            stock.projectiles.Add(null);
            TemplateRoute(gun, false, "both have a null slot");
            live.projectiles.RemoveAt(1);
            TemplateRoute(gun, false, "stock has a null slot");
            stock.projectiles[1] = new Projectile { destroyed = true };
            TemplateRoute(gun, false, "destroyed stock slot is Unity null");
            stock.projectiles.RemoveAt(1);
            live.finalProjectile = b;
            TemplateRoute(gun, true, "disabled final");
            live.usesOptionalFinalProjectile = true;
            TemplateRoute(gun, false, "different final");
            live.finalProjectile = null;
            TemplateRoute(gun, false, "enabled null final");
            live.finalProjectile = new Projectile { destroyed = true };
            TemplateRoute(gun, false, "destroyed final is Unity null");
            live.finalProjectile = a;
            TemplateRoute(gun, true, "identical final");
            stock.usesOptionalFinalProjectile = true; stock.finalProjectile = b;
            TemplateRoute(gun, false, "different stock final");
            stock.finalProjectile = null;
            TemplateRoute(gun, false, "enabled null stock final");
            stock.usesOptionalFinalProjectile = false;
            live.projectiles = new List<Projectile> { b }; live.usesOptionalFinalProjectile = false;
            TemplateRoute(gun, false, "distinct live and stock singleton");
            live.projectiles.Clear();
            TemplateRoute(gun, false, "no effective template");
            live.projectiles.Add(a);
            Gun prefab = PickupObjectDatabase.stock = pickupWireMap.stock;
            prefab.IsTrickGun = gun.IsTrickGun = true;
            prefab.reloadAnimation = gun.reloadAnimation = "base";
            prefab.alternateReloadAnimation = "alt";
            ProjectileModule alternate = new ProjectileModule { projectiles = new List<Projectile> { b, a } };
            prefab.alternateVolley = new ProjectileVolleyData();
            prefab.alternateVolley.projectiles.Add(alternate);
            TemplateRoute(gun, true, "base singleton ignores distinct alternate candidates");
            gun.RawSourceVolley = prefab.alternateVolley;
            gun.Volley = new ProjectileVolleyData();
            gun.Volley.projectiles.Add(new ProjectileModule { projectiles = new List<Projectile> { a } });
            TemplateRoute(gun, false, "active mixed alternate must reject even if live matches base");
            gun.DefaultModule.projectiles[0] = b;
            alternate.projectiles.RemoveAt(1);
            TemplateRoute(gun, true, "alternate singleton uses alternate not base stock");
            gun.RawSourceVolley = gun.Volley = null;

            // #519: both forms use the same reload clip; a null raw volley is a real base form.
            prefab.PickupObjectId = gun.PickupObjectId = 519;
            prefab.RawSourceVolley = gun.RawSourceVolley = null;
            gun.Volley = null;
            prefab.reloadAnimation = prefab.alternateReloadAnimation = gun.reloadAnimation = "combine_riflepulse";
            prefab.shootAnimation = gun.shootAnimation = "combine_fire";
            prefab.alternateShootAnimation = "combine_riflepulse_fire";
            alternate.projectiles = new List<Projectile> { b, a };
            Check(!IsLocalTrickGunAlternate(gun), "519 null raw selects base despite shared reload");
            TemplateRoute(gun, true, "519 base singleton A", 519);

            gun.RawSourceVolley = prefab.alternateVolley;
            gun.shootAnimation = prefab.alternateShootAnimation;
            gun.Volley = new ProjectileVolleyData();
            gun.Volley.projectiles.Add(new ProjectileModule { projectiles = new List<Projectile> { a } });
            Check(IsLocalTrickGunAlternate(gun), "519 mixed alternate selected");
            TemplateRoute(gun, false, "519 live A cannot stand in for mixed alternate B/A", 519);

            alternate.projectiles.RemoveAt(1);
            gun.DefaultModule.projectiles[0] = b;
            Check(IsLocalTrickGunAlternate(gun), "519 singleton alternate still selected");
            TemplateRoute(gun, true, "519 matching alternate B", 519);

            gun.RawSourceVolley = gun.Volley = null;
            gun.shootAnimation = prefab.shootAnimation;
            Check(!IsLocalTrickGunAlternate(gun), "519 restoring null raw selects base again");
            TemplateRoute(gun, true, "519 back to base A", 519);
            prefab.PickupObjectId = gun.PickupObjectId = 38;
            prefab.IsTrickGun = gun.IsTrickGun = false;
            Time.frameCount++;
        }
        private void Volley(int item, params float[] angles)
        {
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            Gun hand = owner.CurrentGun;
            hand.Volley = new ProjectileVolleyData();
            for (int i = 0; i < angles.Length; i++)
                hand.Volley.projectiles.Add(new ProjectileModule { angleFromAim = angles[i], CloneSourceIndex = i == 0 ? -1 : 0 });
            Time.frameCount++;
            List<PlayerShot> rows = new List<PlayerShot>();
            for (int i = 0; i < angles.Length; i++)
            {
                ProjectileModule module = hand.Volley.projectiles[i];
                if (Fire(hand, module, false)) continue;
                PlayerShot shot = new PlayerShot { ownerLease = localPlayerShotOwner };
                shot.frame.id = (uint)i + 1;
                shot.frame.angle = module.angleFromAim;
                double r = Math.PI * module.angleFromAim / 180.0;
                shot.frame.velocity.x = (float)Math.Cos(r);
                shot.frame.velocity.y = (float)Math.Sin(r);
                rows.Add(shot);
            }
            Check(rows.Count == angles.Length, "all real modules #" + item);
            ushort op = 17, last = 17;
            byte state = weaponsState.primaryShot.Sample(hand, PhaseFire, ref op, op);
            Check(!TakeShadowShot((byte)(state | 1), op, ref last), "no held-fire double draw #" + item);
            for (int legacy = 0; legacy < 2; legacy++)
            {
                AllocA1Pilot.legacy = legacy != 0;
                byte[] wire = BuildPlayerShotPacket(rows, 0, rows.Count, 5);
                Check(wire[4] == 0x77 && wire[6] == angles.Length && wire.Length == 24 + 52 * angles.Length, "wire length");
                for (int i = 0; i < angles.Length; i++)
                {
                    int o = 24 + 52 * i;
                    Check(BitConverter.ToUInt32(wire, o) == i + 1 && BitConverter.ToSingle(wire, o + 32) == angles[i]
                        && BitConverter.ToSingle(wire, o + 24) == rows[i].frame.velocity.x
                        && BitConverter.ToSingle(wire, o + 28) == rows[i].frame.velocity.y
                        && (wire[o + 9] & PlayerShotDerivedVisual) == 0, "identity, direction and flags #" + item);
                }
            }
            hand.Volley = null;
        }

        static int Main()
        {
            var plugin = Instance = new EtgMultiplayerPlugin();
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            Gun a = owner.CurrentGun = new Gun { CurrentOwner = owner };
            Gun b = owner.CurrentSecondaryGun = new Gun { CurrentOwner = owner };
            ushort opA = 0, opB = 0, lastA = 0, lastB = 0;
            plugin.CandidateRoutes(a);
            plugin.cfgShadowPlayerGuns.Value = false;
            Check(!plugin.Fire(a, a.singleModule, false), "disabled local shadow always relays");
            plugin.cfgShadowPlayerGuns.Value = true;
            Check(plugin.Fire(a, a.singleModule, false), "plain direct shot before passive");
            byte sample = plugin.weaponsState.primaryShot.Sample(a, PhaseFire, ref opA, opA);
            Check(TakeShadowShot(sample, opA, ref lastA) && !TakeShadowShot(sample, opA, ref lastA), "dedupe operation");
            // Illustrative input directions; these do not assert the passive's authored offsets.
            plugin.Volley(287, 4f, 179f);
            plugin.Volley(241, -12f, 1f, 13f);
            plugin.Volley(0, 27f);
            a.Volley = new ProjectileVolleyData();
            ProjectileModule single = new ProjectileModule();
            a.Volley.projectiles.Add(single);
            Time.frameCount++;
            Check(plugin.Fire(a, single, false), "unmodified rebuilt module after passive removal");
            Check(plugin.Fire(b, b.singleModule, false), "other hand same gun id");
            Check(!plugin.Fire(a, single, false), "additional discharge before sample takes 0x77");
            sample = plugin.weaponsState.primaryShot.Sample(a, PhaseFire, ref opA, opA);
            byte other = plugin.weaponsState.secondaryShot.Sample(b, PhaseReload, ref opB, opB);
            Check(TakeShadowShot(sample, opA, ref lastA) && TakeShadowShot(other, opB, ref lastB), "independent hand ops");
            Check(!TakeShadowShot(other, opB, ref lastB) && !TakeShadowShot(sample, 1, ref lastA), "retries and stale op");
            lastB = 65535;
            Check(TakeShadowShot(ShadowShotBit, 1, ref lastB), "operation wrap");
            Check(!TakeShadowShot(1, 2, ref lastB) && !TakeShadowShot(ShadowShotBit, 0, ref lastB), "positive event required");
            Time.frameCount++;
            Check(!plugin.Fire(a, single, true), "post-process motion override");
            single.CloneSourceIndex = 0;
            Check(!plugin.Fire(a, single, false), "single clone source");
            single.CloneSourceIndex = -1;
            single.angleVariance = 10;
            Check(!plugin.Fire(a, single, false), "angle spread");
            single.angleVariance = 0;
            single.mirror = true;
            Check(!plugin.Fire(a, single, false), "mirror");
            single.mirror = false;
            single.isExternalAddedModule = true;
            Check(!plugin.Fire(a, single, false), "external module");
            single.isExternalAddedModule = false;
            single.IsDuctTapeModule = true;
            Check(!plugin.Fire(a, single, false), "duct tape");
            single.IsDuctTapeModule = false;
            single.shootStyle = ProjectileModule.ShootStyle.Charged;
            Check(!plugin.Fire(a, single, false), "charged route");
            single.shootStyle = ProjectileModule.ShootStyle.Burst;
            Check(!plugin.Fire(a, single, false), "burst route");
            single.shootStyle = ProjectileModule.ShootStyle.Beam;
            Check(plugin.Fire(a, single, false), "beam remains separate");
            Check(DecodeShotSourceId(CloneShotSource820) == -1 && !IsShadowEligibleSource(CloneShotSource820), "#820 source");
            var clone = new PlayerShot { derivedVisual = true, ownerLease = plugin.localPlayerShotOwner };
            byte[] packet = plugin.BuildPlayerShotPacket(new List<PlayerShot> { clone }, 0, 1, 1);
            Check(PlayerShotDerivedVisual == 0x40 && packet[24 + 9] == 0x40 && MsgPlayerShotEnds == 0x78, "#820 bit, retire channel");
            Console.WriteLine("VOLLEY passed=" + checks + " failed=0");
            return 0;
        }
    }
}
#endif
