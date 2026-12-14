using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 10f; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const uint Magic = 0x4D475445;
        const byte ProtocolRevision = 255;
        class PlayerController { }
        class NetworkProjectile { public byte flags; }
        class PlayerShot
        {
            public ulong productionLease;
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
        }
        const int MaxPeers = 5, PlayerShotLocalCapacity = 1024, PlayerShotProductionCapacity = 4096;
#if !INLINE_TARGETS
        // The extractor's INLINE_TARGETS tag denotes the old three-reference TargetCount property.
        readonly Dictionary<ulong, PlayerShotProductionEntry> playerShotProduction =
            new Dictionary<ulong, PlayerShotProductionEntry>(PlayerShotProductionCapacity);
        readonly PlayerShotProductionEntry.Pool productionPool = new PlayerShotProductionEntry.Pool();
        readonly PlayerShotProductionEntry.EntryTicket[] playerShotPreviousBatchEntries = new PlayerShotProductionEntry.EntryTicket[20];
        readonly List<PlayerShotProductionEntry.EntryTicket> tickets = new List<PlayerShotProductionEntry.EntryTicket>(256);
        static void ResetTeammateShot(PlayerShot shot, PlayerShotOwnerLease lease, int calibration, bool local)
        { shot.productionLease = 0; shot.frame.flags = 0; shot.ownerLease = null; }

#if QUEUED_ENDS
        // Mirror the tick boundary: prune old end receipts and transfer due IDs
        // before calling the real flush with the leases still carrying poses.
        readonly PlayerShotProductionContext playerShotProductionContext = new PlayerShotProductionContext();
        readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery = new Dictionary<PeerHandle, Peer>();
        readonly PlayerShotProductionTarget relayOrigin = new PlayerShotProductionTarget(
            new PlayerShotRoute(new Peer { assignedSlot = 1 }, null));
        bool PlayerShotProductionContextCurrent(PlayerShotProductionContext context) { return context == playerShotProductionContext; }
        bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease) { return lease == relay; }
        void RemovePlayerShotProduction(PlayerShotProductionEntry.EntryTicket ticket)
        {
            Check(ticket.Matches(this), "retiring a stale pose lease");
            playerShotProduction.Remove(ticket.key);
            productionPool.Detach(ticket.entry);
        }
        float[,] endDeadlines;
#endif
        void Flush()
        {
            try
            {
#if QUEUED_ENDS
                playerShotProductionActive = true;
                foreach (var queue in playerShotEndQueues)
                    if (queue != null && queue.destination != null) PrunePlayerShotEnds(queue, Time.unscaledTime);
#endif
                foreach (var entry in window)
                {
                    if (entry.life != PlayerShotProductionEntry.ProductionLife.Live) continue;
                    entry.pins++;
#if QUEUED_ENDS
                    var ticket = entry.Ticket;
                    if (!UpdatePlayerShotDeliveries(ticket, Time.unscaledTime))
                    {
                        productionPool.Unpin(ticket);
                        continue;
                    }
#endif
                    tickets.Add(entry.Ticket);
                }
#if QUEUED_ENDS
                // MixedWindows seeds the initial end timer on the independent queue now.
                if (endDeadlines != null)
                {
                    foreach (var queue in playerShotEndQueues)
                        if (queue != null)
                            for (int i = 0; i < queue.rows.Count; i++)
                            {
                                var row = queue.rows[i];
                                row.nextAttemptAt = endDeadlines[row.id, queue.destination.slot];
                                queue.rows[i] = row;
                            }
                    endDeadlines = null;
                }
#endif
                FlushPlayerShotProduction(tickets);
                if (callbackFailure != null) throw callbackFailure;
            }
            finally
            {
                playerShotBatchScratch.Clear();
                playerShotEndScratch.Clear();
                playerShotLocalScratch.Clear();
                Array.Clear(playerShotTargetScratch, 0, playerShotTargetScratch.Length);
                Array.Clear(playerShotPreviousBatchEntries, 0, playerShotPreviousBatchEntries.Length);
                foreach (var ticket in tickets) productionPool.Unpin(ticket);
                tickets.Clear();
#if QUEUED_ENDS
                playerShotProductionActive = false;
#endif
            }
        }
#else
        readonly PlayerShotProductionEntry[] playerShotPreviousBatchEntries = new PlayerShotProductionEntry[20];
        readonly uint[] playerShotPreviousBatchVersions = new uint[20];
        void Flush()
        {
            FlushPlayerShotProduction(window);
            if (callbackFailure != null) throw callbackFailure;
        }
#endif
        PlayerShotOwnerLease localPlayerShotOwner { get { return owner; } }
        byte[] BuildPlayerShotHeader(byte type, int count, int recordSize, uint stamp, byte[] packet)
        { packet[4] = type; packet[6] = (byte)count; return packet; }
        struct LinearShotModel { }
        static class PlayerShotModel { internal static bool Diag; }
        static class CompatShotShell
        {
            public const byte Kind = 5, ChargedArt = 32;
            public static byte ArtKind(byte kind, ushort template, byte flags) { return 1; }
        }
        struct PeerHandle : IEquatable<PeerHandle>
        {
            public int slot;
            public bool Equals(PeerHandle other) { return slot == other.slot; }
        }
        class Peer
        {
            public bool playerShotShell, recoveryRequired, transportRecoveryPending;
            public PeerHandle handle;
            public int assignedSlot;
            public uint originBinding, connectionGeneration;
            public Guid participantId;
        }
        enum SendResult { Sent, WouldBlock, NotConnected, Dropped }
        static class WireProtocol { public const byte ScopeFloor = 1; }
        static class EnvelopeCodec
        {
            public static int lastLength;
            public static byte[] RentForSend(byte[] data, int length, byte scope, ushort floor, uint epoch, Guid session, uint binding)
            { lastLength = length; return data; }
            public static void ReturnAfterSend(byte[] packet) { }
        }
        readonly List<PlayerShot> localPlayerShots = new List<PlayerShot>();
        readonly List<PlayerShotProductionEntry> window = new List<PlayerShotProductionEntry>();
        readonly Peer[] peers = { new Peer(), new Peer(), new Peer(), new Peer(), new Peer() };
#if SHARED_ROUTE
        readonly PlayerShotRoute[] routes = new PlayerShotRoute[5];
#endif
        readonly PlayerShotOwnerLease owner = new PlayerShotOwnerLease();
        readonly PlayerShotOwnerLease relay = new PlayerShotOwnerLease { slot = 1 };
        readonly List<string> attempts = new List<string>();
        int entryChecks, identityChecks, attemptCount;
        static int checks;

        static int TargetCount(PlayerShotProductionEntry entry) { return entry.TargetCount; }
#if INLINE_TARGETS
        static PlayerShotProductionTarget TargetAt(PlayerShotProductionEntry entry, int index) { return entry.GetTarget(index); }
        static void Store(PlayerShotProductionEntry entry, int index, PlayerShotProductionTarget target) { }
#else
        static PlayerShotProductionEntry.Delivery TargetAt(PlayerShotProductionEntry entry, int index) { return entry.GetTarget(index); }
        static void Store(PlayerShotProductionEntry entry, int index, PlayerShotProductionEntry.Delivery target) { entry.SetTarget(index, target); }
#endif
        static void Deadline(PlayerShotProductionEntry entry, int index, float due)
        {
            var target = TargetAt(entry, index);
            target.nextFrameAt = due;
            Store(entry, index, target);
        }

        // Only Ordering and MixedWindows opt into the cross-revision TRACE comparison.
        bool trace;
        Func<int, SendResult> send;
        sealed class InjectedSendFailure : Exception { }
        Exception callbackFailure;
        SendResult Dispatch()
        {
            try { return send == null ? SendResult.Sent : send(attemptCount); }
            catch (InjectedSendFailure) { throw; }
            catch (Exception error)
            {
                if (callbackFailure == null) callbackFailure = error;
                throw;
            }
        }

        bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry entry)
        { entryChecks++; return entry.owner != null; }
        bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target)
        {
            identityChecks++;
#if INLINE_TARGETS
            if (target.retired) return false;
#endif
            return target.peer.connectionGeneration == target.route.generation;
        }
        byte[] BuildPlayerShotPacket(List<PlayerShot> shots, int start, int count, uint source, bool acceptsShell, byte[] packet)
        { packet[4] = MsgPlayerShots; packet[6] = (byte)count;
#if !INLINE_TARGETS
          packet[PlayerShotHeaderSize + 9] = shots[start].frame.flags;
#endif
          return packet; }
        byte[] BuildPlayerShotEndsPacket(List<uint> ids, PlayerShotOwnerLease lease, byte[] packet)
        {
            packet[4] = MsgPlayerShotEnds; packet[6] = (byte)ids.Count;
            for (int i = 0; i < ids.Count; i++) ProjectileWire.WriteUInt32(packet, PlayerShotHeaderSize + 4 * i, ids[i]);
            return packet;
        }
        int modelCredits, modelPackets;
        bool extraCase;
        byte[] encodedPacket;
        byte encodedFlags;
        int encodedSlot, encodedCount;
        bool encodedEnd;
        float encodedX;
        void PlayerShotModelNoteBatchSent(List<PlayerShotProductionEntry> batch, float now, int length)
        {
            int before = modelCredits;
            foreach (var e in batch) if (!e.ended && e.modelLinear && e.local != null) modelCredits++;
            if (before != modelCredits) modelPackets++;
        }
        void ShotDropLog(string operation, string message) { }

        SendResult TrySendTo(byte[] packet, PeerHandle handle)
        {
            attemptCount++;
            if (extraCase)
            {
                encodedFlags = packet[PlayerShotHeaderSize + 9];
                encodedSlot = handle.slot;
                encodedPacket = packet;
                encodedEnd = packet[4] == MsgPlayerShotEnds;
                encodedCount = packet[4] == MsgPlayerShots ? packet[6] & 127 : packet[6];
                encodedX = BitConverter.ToSingle(packet, PlayerShotHeaderSize + 12);
                return Dispatch();
            }
            if (!trace) return SendResult.Sent;
            string order = handle.slot + (packet[4] == MsgPlayerShotEnds ? ":end" : ":frame");
#if QUEUED_ENDS
            if (packet[4] == MsgPlayerShotEnds)
                foreach (var id in playerShotEndScratch) order += ":" + id;
            else
#endif
                foreach (var entry in playerShotBatchScratch) order += ":" + entry.id;
            attempts.Add(order);
            SendResult result = Dispatch();
            Console.WriteLine("TRACE " + attemptCount + " " + result + " " + order);
            return result;
        }

        PlayerShotProductionEntry Add(uint id, bool relayed = false, uint sample = 1, int recipients = 1)
        {
#if INLINE_TARGETS
            var entry = new PlayerShotProductionEntry { local = relayed ? null : new PlayerShot() };
            if (relayed) entry.record = new byte[PlayerShotRecordSize];
#else
            var entry = productionPool.Reserve(id, !relayed);
            entry.hasRecord = relayed;
            playerShotProduction.Add(id, entry);
            productionPool.Publish(entry);
            productionPool.Unpin(entry.Ticket);
#endif
            if (entry.local != null) entry.local.ownerLease = owner;
            entry.owner = relayed ? relay : owner;
            entry.id = id;
            entry.version = 2;
            entry.slot = relayed ? 1 : 0;
            entry.sampleMillis = sample;
            entry.observedAt = 10f;
            if (relayed)
            {
                entry.relaySequence = sample;
#if QUEUED_ENDS
                entry.origin = relayOrigin;
                entry.endSequence = 42;
                entry.endSampleMillis = 100;
#endif
                ProjectileWire.WriteUInt32(entry.record, 0, id);
            }
            for (int index = 0; index < recipients; index++)
            {
                if (routes[index] == null)
                {
                    peers[index].assignedSlot = index + 1;
                    peers[index].handle = new PeerHandle { slot = index + 1 };
                    routes[index] = new PlayerShotRoute(peers[index], null);
                }
                entry.AddTarget(new PlayerShotProductionTarget(routes[index]));
            }
            window.Add(entry);
            return entry;
        }

        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            checks++;
        }

        static void Ordering()
        {
            var mixed = new EtgMultiplayerPlugin { trace = true };
            Deadline(mixed.Add(1, false, 10), 0, 3f);
            Deadline(mixed.Add(2, false, 20), 0, 2f);
            Deadline(mixed.Add(3, false, 10), 0, 1f);
            mixed.Add(4, true, 10).ended = true;
            mixed.Add(5, true, 20).ended = true;
            mixed.Add(6, true, 20);
            mixed.Add(7, true, 10);
            mixed.Add(8, false, 10).owner = new PlayerShotOwnerLease();
            mixed.Flush();
            Check(string.Join(",", mixed.attempts) == "1:end:4:5,1:frame:6,1:frame:7,1:frame:8,1:frame:3:1,1:frame:2",
                "ends across source sequences, frame grouping, owner isolation, deadlines and circular order");
            var terminal = new EtgMultiplayerPlugin { trace = true };
            var pending = terminal.Add(1, true, 10, 2);
            pending.ended = true;
            pending.record[9] = PlayerShotTerminalReplay;
            terminal.Add(2);
            terminal.send = attempt => attempt == 1 ? SendResult.WouldBlock : SendResult.Sent;
            terminal.Flush();
#if QUEUED_ENDS
            // A successful terminal birth is transferred to its own end queue
            // at the next scan, never before that recipient's successful send.
            Check(string.Join(",", terminal.attempts) == "1:frame:1,2:frame:1,1:frame:2"
                && !TargetAt(pending, 0).birthSent && TargetAt(pending, 1).birthSent
                && terminal.playerShotEndQueues[1] == null && terminal.playerShotEndQueues[2] == null,
                "blocked recipient never credited");
            Time.unscaledTime += .06f;
            terminal.Flush();
            Check(terminal.attempts[3] == "2:end:1" && terminal.attempts[4] == "1:frame:1"
                && terminal.playerShotEndQueues[2].rows[0].sent && terminal.playerShotEndQueues[1] == null
                && TargetAt(pending, 0).birthSent, "only the delivered birth unlocks an end before the retry");
            Time.unscaledTime += .06f;
            terminal.Flush();
            Check(terminal.attempts[5] == "1:end:1" && terminal.attempts[6] == "2:end:1"
                && terminal.playerShotEndQueues[1].rows[0].sent && terminal.playerShotProduction.Count == 1,
                "unblocked birth releases its own lease and end");
#else
            Check(string.Join(",", terminal.attempts) == "1:frame:1,2:frame:1,2:end:1,1:frame:2", "birth unlocks end per recipient in same flush");
            Check(!TargetAt(pending, 0).birthSent && !TargetAt(pending, 0).endSent && TargetAt(pending, 1).endSent,
                "blocked recipient never credited");
            Time.unscaledTime += .06f;
            terminal.Flush();
            Check(TargetAt(pending, 0).endSent && terminal.attempts[4] == "2:end:1", "end retry precedes unblocked birth");
#endif
            Time.unscaledTime = 10f;
            var model = new EtgMultiplayerPlugin { trace = true };
            var correction = model.Add(3, false, 1, 3);
            correction.modelLinear = true;
            correction.sendDecision = PlayerShotSendDecision.Correction;
            for (int i = 0; i < TargetCount(correction); i++) Deadline(correction, i, 11f);
            model.send = delegate(int attempt) {
                if (attempt == 1) { model.peers[1].connectionGeneration++; return SendResult.NotConnected; }
                return SendResult.Sent;
            };
            model.Flush();
            Check(string.Join(",", model.attempts) == "1:frame:3,3:frame:3" && TargetAt(correction, 0).attemptedFrameVersion == 2
                && TargetAt(correction, 0).sentVersion == 0 && TargetAt(correction, 2).sentVersion == 2,
                "correction overrides timer once; callback invalidates second peer");
            var expired = new EtgMultiplayerPlugin { trace = true };
            var replay = expired.Add(1, true);
            replay.ended = true;
            replay.observedAt = 9.25f;
            replay.record[9] = PlayerShotTerminalReplay;
            var oldEnd = expired.Add(2);
#if QUEUED_ENDS
            oldEnd.ended = true;
            Check(!expired.UpdatePlayerShotDeliveries(oldEnd.Ticket, Time.unscaledTime), "standalone end releases pose");
            var delivered = expired.playerShotEndQueues[1].rows[0];
            delivered.sent = true;
            delivered.firstSentAt = 9f;
            expired.playerShotEndQueues[1].rows[0] = delivered;
#else
            var delivered = TargetAt(oldEnd, 0);
            oldEnd.ended = delivered.endSent = true;
            delivered.firstEndAt = 9f;
            Store(oldEnd, 0, delivered);
#endif
            expired.Flush();
            Check(string.Join(",", expired.attempts) == "1:end:1", "terminal lifetime and repeat deadline");
            var recovering = new EtgMultiplayerPlugin { trace = true };
            var ends = recovering.Add(1, false, 1, 3);
            ends.ended = true;
            recovering.Add(2, false, 2, 3).ended = true;
            recovering.peers[0].recoveryRequired = true;
            recovering.peers[1].transportRecoveryPending = true;
            recovering.Flush();
            Check(string.Join(",", recovering.attempts) == "3:end:1:2", "only current peer receives ends across local sample times");
            var failed = new EtgMultiplayerPlugin { trace = true };
            var live = failed.Add(1, false, 1, 3);
            failed.send = delegate(int attempt) {
                if (attempt == 1) throw new InjectedSendFailure();
                failed.peers[1].connectionGeneration++;
                return SendResult.Sent;
            };
            failed.Flush();
            Check(string.Join(",", failed.attempts) == "1:frame:1,2:frame:1" && failed.playerShotProductionSendFailures == 1
                && !TargetAt(live, 0).birthSent && !TargetAt(live, 1).birthSent && !TargetAt(live, 2).birthSent,
                "exception consumes attempt; invalidated recipient stops the flush before credit");
            failed.attempts.Clear();
            failed.send = null;
            Time.unscaledTime += .06f;
            failed.Flush();
            Check(string.Join(",", failed.attempts) == "3:frame:1,1:frame:1" && TargetAt(live, 0).birthSent && TargetAt(live, 2).birthSent,
                "unattempted peer leads retry; replacement gets no stale frame");
            Time.unscaledTime = 10f;
        }

        static void OutboundEndCounts()
        {
            foreach (int count in new int[] { 127, 128, 240 })
            {
                // Relay uses the product's header and ID writer, not the local fixture stub.
                var host = new EtgMultiplayerPlugin { extraCase = true };
                host.peers[0].assignedSlot = 2;
                host.peers[0].handle = new PeerHandle { slot = 2 };
                host.routes[0] = new PlayerShotRoute(host.peers[0], null);
                for (uint id = 1; id <= count; id++)
                {
                    var entry = host.Add(id, true);
                    entry.ended = true;
                    entry.endSequence = 42;
                }
                host.Flush();
                Check(host.attemptCount == 1 && host.encodedSlot == 2 && host.encodedEnd
                    && host.encodedCount == count && host.encodedPacket[6] == count
                    && EnvelopeCodec.lastLength == PlayerShotHeaderSize + count * 4, "outbound end count/length " + count);
                for (int i = 0; i < count; i++)
                    Check(BitConverter.ToUInt32(host.encodedPacket, PlayerShotHeaderSize + i * 4) == (uint)i + 1
#if QUEUED_ENDS
                        && host.playerShotEndQueues[2].rows[i].sent, "outbound end ID or credit");
#else
                        && TargetAt(host.window[i], 0).endSent, "outbound end ID or credit");
#endif
            }
            Console.WriteLine("END_COUNTS 127 128 240");
        }

        static void Dense(bool ending)
        {
            var host = new EtgMultiplayerPlugin { trace = false };
            for (uint id = 1; id <= PlayerShotProductionScanBudget; id++) host.Add(id, false, 1, 3).ended = ending;
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            for (int round = 0; round < 3; round++)
            {
#if QUEUED_ENDS
                if (ending && round != 0)
                {
                    Check(host.playerShotProduction.Count == 0, "queued ends retained pose leases");
                    host.window.Clear();
                    foreach (var queue in host.playerShotEndQueues) if (queue != null) queue.Clear();
                    for (uint id = 1; id <= PlayerShotProductionScanBudget; id++) host.Add(id, false, 1, 3).ended = true;
                }
#endif
                foreach (var entry in host.window)
                    for (int i = 0; i < TargetCount(entry); i++)
                    {
                        var target = TargetAt(entry, i);
                        target.birthSent = false;
                        target.nextFrameAt = 1f;
#if !QUEUED_ENDS
                        target.endSent = false;
                        target.nextEndAt = 1f;
#endif
                        Store(entry, i, target);
                    }
                host.entryChecks = host.identityChecks = host.attemptCount = 0;
                long before = allocated();
                host.Flush();
                long extra = allocated() - before;
                if (round != 2) continue;
                Console.WriteLine("DENSE ending={0} attempts={1} entryChecks={2} identityChecks={3} allocated={4}",
                    ending, host.attemptCount, host.entryChecks, host.identityChecks, extra);
                Check(host.attemptCount == (ending ? 6 : 12), "dense send budget and batch size");
                Check(extra == 0, "steady scheduler allocation");
            }
        }

        static void MixedWindows()
        {
            var random = new Random(2301);
            for (int round = 0; round < 80; round++)
            {
                Time.unscaledTime = 10f;
                var host = new EtgMultiplayerPlugin { trace = true };
                int count = random.Next(1, 120);
#if QUEUED_ENDS
                host.endDeadlines = new float[count + 1, MaxPeers + 1];
#endif
                for (uint id = 1; id <= count; id++)
                {
                    bool relayed = random.Next(2) == 0;
                    var entry = host.Add(id, relayed, (uint)random.Next(1, 5), random.Next(1, 4));
                    entry.ended = random.Next(3) == 0;
                    entry.replayUntil = random.Next(2) == 0 ? 10f : 10.1f;
                    if (relayed && random.Next(2) == 0) entry.record[9] = PlayerShotTerminalReplay;
                    entry.modelLinear = !relayed && random.Next(2) == 0;
                    entry.sendDecision = (PlayerShotSendDecision)random.Next(5);
                    for (int i = 0; i < TargetCount(entry); i++)
                    {
                        var target = TargetAt(entry, i);
                        target.nextFrameAt = random.Next(8, 12);
#if QUEUED_ENDS
                        host.endDeadlines[id, target.slot] = random.Next(8, 12);
#else
                        target.nextEndAt = random.Next(8, 12);
#endif
                        target.birthSent = random.Next(2) == 0;
                        target.sentVersion = (uint)random.Next(1, 3);
                        target.retired = random.Next(9) == 0;
                        Store(entry, i, target);
                    }
                }
                host.send = attempt => attempt % 4 == 0 ? SendResult.WouldBlock : SendResult.Sent;
                host.Flush();
                Check(host.attemptCount <= 12, "mixed budget");
                Time.unscaledTime += .12f;
                host.Flush();
                Check(host.attemptCount <= 24, "mixed retry budget");
            }
        }

#if !INLINE_TARGETS
        // Exercise the actual flush slice at high churn. Full native capture, linked scans,
        // floor cleanup, replay and end-boundary coverage live in PlayerShotProductionTests.
        static void SchedulerChurn()
        {
            var host = new EtgMultiplayerPlugin { extraCase = true };
            int wave = 0, tick = 0, invalid = 0, injected = 0, cancelled = 0, admitted = 0;
            bool threw = false, reset = false;
            host.send = delegate(int attempt) {
                if (host.encodedCount == 0 || host.encodedCount > (host.encodedEnd ? 240 : 20)
                    || host.tickets.Count > 256) invalid++;
#if QUEUED_ENDS
                if (host.encodedEnd)
                {
                    if (host.encodedCount != host.playerShotEndScratch.Count
                        || host.peers[host.encodedSlot - 1].transportRecoveryPending) invalid++;
                    for (int i = 0; i < host.encodedCount; i++)
                        if (BitConverter.ToUInt32(host.encodedPacket, PlayerShotHeaderSize + 4 * i)
                            != host.playerShotEndScratch[i]) invalid++;
                }
                else
#endif
                {
                    if (host.encodedCount != host.playerShotBatchScratch.Count) invalid++;
                    foreach (var e in host.playerShotBatchScratch)
                    {
                        if (e.pins != 1 || e.owner.floor != wave / 10 || !e.Ticket.Matches(host)
                            || e.slot == host.encodedSlot || host.peers[host.encodedSlot - 1].transportRecoveryPending) invalid++;
                        if (e.local == null && !host.encodedEnd && host.encodedX != (tick == 0 ? 2f : 9f)) invalid++;
                    }
                }
                if (tick == 0 && !threw && wave % 5 == 0)
                {
                    threw = true;
                    injected++;
                    throw new InjectedSendFailure();
                }
                if (tick == 6 && wave % 20 == 19 && !reset)
                {
                    reset = true;
                    foreach (var entry in host.window)
                    {
                        cancelled++;
                        if (entry.life != PlayerShotProductionEntry.ProductionLife.Live) continue;
                        host.playerShotProduction.Remove(entry.key);
                        host.productionPool.Detach(entry);
                    }
#if QUEUED_ENDS
                    // Fifty relays are already in the end queues. Only local replays are pinned.
                    foreach (var queue in host.playerShotEndQueues) if (queue != null) queue.Clear();
                    if (host.productionPool.detachedEntries != 50 || host.productionPool.detachedLocals != 50) invalid++;
#else
                    if (host.productionPool.detachedEntries != 100 || host.productionPool.detachedLocals != 50) invalid++;
#endif
                }
                if (host.encodedSlot == 3 && (host.encodedEnd ? tick < 30 : tick < 2)) return SendResult.WouldBlock;
                return SendResult.Sent;
            };
            var prior = default(PlayerShotProductionEntry.EntryTicket);
            for (; wave < 100; wave++)
            {
                threw = reset = false;
                host.owner.floor = host.relay.floor = wave / 10;
                if (wave % 10 == 0)
                {
                    host.peers[2] = new Peer { connectionGeneration = (uint)wave + 1 };
                    host.routes[2] = null;
                }
                for (uint id = 1; id <= 50; id++) host.Add(id, false, 1, 3);
                for (uint id = 0; id < 50; id++)
                {
                    var relay = host.Add(id + 51, true, id / 20 + 10, 0);
                    relay.AddTarget(host.window[0].GetTarget(1).destination);
                    relay.AddTarget(host.window[0].GetTarget(2).destination);
                    ProjectileWire.WriteSingle(relay.record, 12, 2f);
                }
                admitted += host.window.Count;
                Check(!prior.Matches(host) && host.window.Count == 100, "prior lease survived slot reuse");
                prior = host.window[0].Ticket;
#if QUEUED_ENDS
                var credits = new float[4, 101];
                var seen = new int[4, 101];
#endif
                for (tick = 0; tick < 52 && !reset; tick++)
                {
                    Time.unscaledTime += .051f;
                    host.peers[1].transportRecoveryPending = tick == 4;
                    if (tick == 1 || tick == 5)
                        foreach (var entry in host.window)
                        {
                            entry.version++;
                            if (tick == 1 && entry.local == null) ProjectileWire.WriteSingle(entry.record, 12, 9f);
                            if (tick != 5) continue;
                            entry.ended = true;
                            entry.replayUntil = Time.unscaledTime + (entry.local == null ? 0f : .2f);
                            entry.WakeTargets(Time.unscaledTime);
                            if (entry.local != null) entry.local.frame.flags = PlayerShotTerminalReplay;
                        }
                    int injectedBefore = injected;
                    long failuresBefore = host.playerShotProductionSendFailures;
                    host.attemptCount = 0;
                    host.Flush();
                    Check(host.playerShotProductionSendFailures - failuresBefore == injected - injectedBefore,
                        "unexpected scheduler send failure");
                    var pool = host.productionPool;
                    if (host.attemptCount > 12 || pool.productionReserved != 0 || pool.detachedEntries != 0) invalid++;
#if QUEUED_ENDS
                    int localCount = reset || tick >= 9 ? 0 : 50;
                    int relayCount = reset || tick >= 5 ? 0 : 50;
                    if (pool.freeProduction.Count != 4096 - localCount - relayCount
                        || pool.freeLocalShots.Count != 1024 - localCount) invalid++;
                    if (reset) break;
                    // Queues discard successful IDs after one second. Observe every receipt
                    // before pruning, including first-send time, duplicates, and missing IDs.
                    for (int slot = 1; slot <= 3; slot++)
                    {
                        var queue = host.playerShotEndQueues[slot];
                        if (queue != null)
                            foreach (var row in queue.rows)
                            {
                                if (row.id == 0 || row.id > 100 || row.owner.floor != wave / 10 || row.owner.slot == slot
                                    || seen[slot, row.id] == tick + 1 || (slot == 3 && tick < 30 && row.sent)) invalid++;
                                seen[slot, row.id] = tick + 1;
                                if (row.sent && credits[slot, row.id] == 0) credits[slot, row.id] = Time.unscaledTime;
                                if (row.firstSentAt != credits[slot, row.id] || row.sent != (row.firstSentAt != 0)) invalid++;
                            }
                        for (int id = 1; id <= 100; id++)
                        {
                            bool due = id <= 50 ? tick >= 9 : slot != 1 && tick >= 5;
                            float first = credits[slot, id];
                            bool complete = first > 0 && Time.unscaledTime - first >= 1f;
                            if ((seen[slot, id] == tick + 1) != (due && !complete) || (tick == 51 && due && !complete)) invalid++;
                        }
                    }
#else
                    if (pool.freeProduction.Count != 4096 - (reset ? 0 : 100)
                        || pool.freeLocalShots.Count != 1024 - (reset ? 0 : 50)) invalid++;
                    if (reset) break;
#endif
                    foreach (var entry in host.window)
                    {
                        if (entry.pins != 0) invalid++;
                        for (int i = 0; i < entry.TargetCount; i++)
                        {
                            var d = entry.GetTarget(i);
                            if (d.slot == 3 && tick < 2 && d.birthSent) invalid++;
                            if (tick == 4 && (!d.birthSent || d.sentVersion != entry.version)) invalid++;
#if !QUEUED_ENDS
                            if (d.slot == 3 && tick < 30 && (d.endSent || d.firstEndAt != 0)) invalid++;
                            if (tick == 51 && (!d.endSent || Time.unscaledTime - d.firstEndAt < 1f)) invalid++;
#endif
                        }
                    }
                }
#if !QUEUED_ENDS
                if (!reset)
                    foreach (var entry in host.window)
                    {
                        host.playerShotProduction.Remove(entry.key);
                        host.productionPool.Detach(entry);
                    }
#endif
                host.window.Clear();
                Check(host.productionPool.freeProduction.Count == 4096 && host.productionPool.freeLocalShots.Count == 1024
                    && host.playerShotProduction.Count == 0 && host.tickets.Count == 0 && host.playerShotBatchScratch.Count == 0,
                    "scheduler drain");
            }
            Console.WriteLine("CHURN admitted={0} cancelled={1} drained={2} throws={3} invalid={4}", admitted, cancelled,
                admitted - cancelled, injected, invalid);
            Check(invalid == 0 && admitted == 10000 && cancelled == 500 && injected == 20, "scheduler churn");
        }

        void DetachForCallback(PlayerShotProductionEntry e)
        {
            playerShotProduction.Remove(e.key);
            productionPool.Detach(e);
            Check(e.pins == 1 && e.life == PlayerShotProductionEntry.ProductionLife.Detached, "window owns detached pin");
        }

        static void LeasesAndCallbacks()
        {
            var host = new EtgMultiplayerPlugin { extraCase = true };
            var five = host.Add(1, false, 1, 5);
            Check(five.TargetCount == 5 && five.GetTarget(2).slot == 3 && five.GetTarget(3).slot == 4
                && five.GetTarget(4).slot == 5 && !five.AddTarget(five.GetTarget(0).destination), "five independent deliveries, bounded append");
            bool rejected = false;
            try { five.GetTarget(-1); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected, "negative delivery index");
            rejected = false;
            try { five.SetTarget(5, five.GetTarget(0)); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected, "index past count");
            host.Flush();
            Check(host.attemptCount == 5 && five.GetTarget(2).birthSent && five.GetTarget(3).birthSent
                && five.GetTarget(4).birthSent && five.pins == 0, "five-way fanout");

            for (int mode = 0; mode < 4; mode++)
            {
                host = new EtgMultiplayerPlugin { extraCase = true };
                var first = host.Add(1, false, 1, 2);
                var second = host.Add(2, false, 1, 2);
                var old = first.Ticket;
                first.modelLinear = second.modelLinear = true;
                PlayerShotProductionEntry replacement = null;
                host.send = delegate(int attempt) {
                    host.DetachForCallback(first);
                    host.DetachForCallback(second);
                    replacement = host.Add(1);
                    if (mode == 0) throw new InjectedSendFailure();
                    return mode == 1 ? SendResult.WouldBlock : mode == 2 ? SendResult.NotConnected : SendResult.Sent;
                };
                host.Flush();
                Check(host.playerShotProductionSendFailures == (mode == 0 ? 1 : 0), "detach failure count");
                Check(host.attemptCount == 1 && host.modelCredits == 0 && first.pins == 0 && second.pins == 0
                    && replacement != first && replacement != second && !old.Matches(host) && !replacement.GetTarget(0).birthSent,
                    "callback detach/repopulate cannot consume old credit");
            }

            host = new EtgMultiplayerPlugin { extraCase = true };
            var gone = host.Add(1);
            var survivor = host.Add(2);
            gone.modelLinear = survivor.modelLinear = true;
            host.send = delegate(int attempt) {
                host.DetachForCallback(gone);
                return SendResult.Sent;
            };
            host.Flush();
            Check(host.attemptCount == 1 && survivor.GetTarget(0).birthSent && host.modelCredits == 1
                && host.modelPackets == 1 && gone.pins == 0, "first detach cannot erase unrelated accepted model");

            host = new EtgMultiplayerPlugin { extraCase = true };
            var good = host.Add(1);
            var removed = host.Add(2);
            var rebound = host.Add(3);
            good.modelLinear = removed.modelLinear = rebound.modelLinear = true;
            ulong stamp = rebound.GetTarget(0).stamp;
            host.send = delegate(int attempt) {
                if (attempt == 1)
                {
                    host.DetachForCallback(removed);
                    var old = rebound.GetTarget(0);
                    old.retired = true;
                    rebound.SetTarget(0, old);
                    rebound.AcceptTarget(old.destination);
                    Deadline(rebound, 0, 15);
                }
                return SendResult.Sent;
            };
            host.Flush();
            Check(good.GetTarget(0).birthSent && rebound.GetTarget(0).stamp != stamp
                && !rebound.GetTarget(0).birthSent && host.modelCredits == 1 && host.modelPackets == 1, "only installed item credited");

            host = new EtgMultiplayerPlugin { extraCase = true };
            var relay = host.Add(4, true);
            host.send = delegate(int attempt) { relay.version++; return SendResult.Sent; };
            host.Flush();
            Check(!relay.GetTarget(0).birthSent, "newer relay payload not credited");
            relay.ended = true;
#if QUEUED_ENDS
            // The queued end outlives the pose. Invalidate the source route during send.
            host.send = delegate(int attempt) { host.relayOrigin.peer.connectionGeneration++; return SendResult.Sent; };
            host.Flush();
            var stale = host.playerShotEndQueues[1].rows[0];
            Check(!stale.sent && stale.firstSentAt == 0 && host.playerShotProduction.Count == 0, "stale end not credited");
#else
            host.Flush();
            Check(!relay.GetTarget(0).endSent && relay.GetTarget(0).firstEndAt == 0, "stale end not credited");
#endif

            host = new EtgMultiplayerPlugin { extraCase = true };
            var terminal = host.Add(7, false, 1, 2);
            terminal.modelLinear = true;
            bool oldBytes = false;
            host.send = delegate(int attempt) {
                if (attempt == 1)
                {
                    terminal.ended = true;
                    terminal.version++;
                    terminal.local.frame.flags |= PlayerShotTerminalReplay;
                    terminal.replayUntil = 10.2f;
                    terminal.WakeTargets(10f);
                }
                else if ((host.encodedFlags & PlayerShotTerminalReplay) == 0) oldBytes = true;
                return SendResult.Sent;
            };
            host.Flush();
            Check(!oldBytes && host.attemptCount == 3 && host.modelCredits == 0 && terminal.GetTarget(1).sentVersion == 3,
                "terminal mutation invalidates cached body and model sample");

            // Measure overflow delivery writes, encode, dispatch, detach and both physical returns.
            var allocation = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            host = new EtgMultiplayerPlugin { trace = false };
            var initial = host.Add(1, false, 1, 5);
            var descriptors = new PlayerShotProductionTarget[5];
            for (int i = 0; i < descriptors.Length; i++) descriptors[i] = initial.GetTarget(i).destination;
            host.window.Clear();
            host.playerShotProduction.Remove(initial.key);
            host.productionPool.Detach(initial);
            for (int pass = 0; pass < 2; pass++)
            {
                host.attemptCount = 0;
                long before = allocation();
                for (int i = 0; i < 1000; i++)
                {
                    var e = host.productionPool.Reserve(1, true);
                    e.owner = e.local.ownerLease = host.owner;
                    e.id = 1; e.version = 1;
                    foreach (var destination in descriptors) e.AddTarget(destination);
                    host.playerShotProduction.Add(e.key, e);
                    host.productionPool.Publish(e);
                    host.productionPool.Unpin(e.Ticket);
                    host.window.Add(e);
                    host.Flush();
                    host.window.Clear();
                    host.playerShotProduction.Remove(e.key);
                    host.productionPool.Detach(e);
                }
                long delta = allocation() - before;
                if (pass == 1)
                {
                    Console.WriteLine("POOL local-overflow=1000 sends={0} allocated={1}", host.attemptCount, delta);
                    Check(delta == 0 && host.attemptCount == 5000 && host.productionPool.freeProduction.Count == PlayerShotProductionCapacity
                        && host.productionPool.freeLocalShots.Count == PlayerShotLocalCapacity, "five-peer lifecycle allocation");
                }
            }
        }
#endif

        static int Main()
        {
            try { Run(); return 0; }
            catch (Exception error) { Console.Error.WriteLine("SHOT_FLUSH checks={0} FAIL: {1}", checks, error); return 1; }
        }

        static void Run()
        {
            Ordering();
            OutboundEndCounts();
            Dense(false);
            Dense(true);
            MixedWindows();
#if !INLINE_TARGETS
            LeasesAndCallbacks();
            SchedulerChurn();
#endif
            Console.WriteLine("SHOT_FLUSH checks={0} failures=0", checks);
        }
    }
}
