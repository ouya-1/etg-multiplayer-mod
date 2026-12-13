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
        class PlayerShot { }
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
            public static byte[] RentForSend(byte[] data, int length, byte scope, ushort floor, uint epoch, Guid session, uint binding)
            { return data; }
            public static void ReturnAfterSend(byte[] packet) { }
        }
        readonly List<PlayerShot> localPlayerShots = new List<PlayerShot>();
        readonly List<PlayerShotProductionEntry> window = new List<PlayerShotProductionEntry>();
        readonly Peer[] peers = { new Peer(), new Peer(), new Peer() };
#if SHARED_ROUTE
        readonly PlayerShotRoute[] routes = new PlayerShotRoute[3];
#endif
        readonly PlayerShotOwnerLease owner = new PlayerShotOwnerLease();
        readonly PlayerShotOwnerLease relay = new PlayerShotOwnerLease { slot = 1 };
        readonly List<string> attempts = new List<string>();
        int entryChecks, identityChecks, attemptCount;
        static int checks;

#if INLINE_TARGETS
        static int TargetCount(PlayerShotProductionEntry entry) { return entry.TargetCount; }
        static PlayerShotProductionTarget TargetAt(PlayerShotProductionEntry entry, int index) { return entry.GetTarget(index); }
#else
        static int TargetCount(PlayerShotProductionEntry entry) { return entry.targets.Count; }
        static PlayerShotProductionTarget TargetAt(PlayerShotProductionEntry entry, int index) { return entry.targets[index]; }
#endif
        bool trace = true;
        Func<int, SendResult> send;

        bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry entry)
        { entryChecks++; return entry.owner != null; }
        bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target)
        {
            identityChecks++;
#if SHARED_ROUTE
            return !target.retired && target.peer.connectionGeneration == target.route.generation;
#else
            return !target.retired && target.peer.connectionGeneration == target.generation;
#endif
        }
        byte[] BuildPlayerShotPacket(List<PlayerShot> shots, int start, int count, uint source, bool acceptsShell, byte[] packet)
        { packet[4] = MsgPlayerShots; packet[6] = (byte)count; return packet; }
        byte[] BuildPlayerShotEndsPacket(List<uint> ids, PlayerShotOwnerLease lease, byte[] packet)
        { packet[4] = MsgPlayerShotEnds; packet[6] = (byte)ids.Count; return packet; }
        void PlayerShotModelNoteBatchSent(List<PlayerShotProductionEntry> batch, float now, int length) { }
        void ShotDropLog(string operation, string message) { }

        SendResult TrySendTo(byte[] packet, PeerHandle handle)
        {
            attemptCount++;
            if (!trace) return SendResult.Sent;
            string order = handle.slot + (packet[4] == MsgPlayerShotEnds ? ":end" : ":frame");
            foreach (var entry in playerShotBatchScratch) order += ":" + entry.id;
            attempts.Add(order);
            SendResult result = send == null ? SendResult.Sent : send(attemptCount);
            Console.WriteLine("TRACE " + attemptCount + " " + result + " " + order);
            return result;
        }

        PlayerShotProductionEntry Add(uint id, bool relayed = false, uint sample = 1, int recipients = 1)
        {
            var entry = new PlayerShotProductionEntry { owner = relayed ? relay : owner, id = id, version = 2,
                slot = relayed ? 1 : 0, local = relayed ? null : new PlayerShot(), sampleMillis = sample, observedAt = 10f };
            if (relayed)
            {
                entry.record = new byte[PlayerShotRecordSize];
#if ARRAY_RELAY
                entry.header = new byte[PlayerShotHeaderSize];
                entry.endHeader = new byte[PlayerShotHeaderSize];
                ProjectileWire.WriteUInt32(entry.header, 8, sample);
#else
                entry.relaySequence = sample;
#endif
                ProjectileWire.WriteUInt32(entry.record, 0, id);
            }
            for (int index = 0; index < recipients; index++)
            {
#if SHARED_ROUTE
                if (routes[index] == null)
                {
                    peers[index].assignedSlot = index + 1;
                    peers[index].handle = new PeerHandle { slot = index + 1 };
                    routes[index] = new PlayerShotRoute(peers[index], null);
                }
#if INLINE_TARGETS
                entry.AddTarget(new PlayerShotProductionTarget(routes[index]));
#else
                entry.targets.Add(new PlayerShotProductionTarget(routes[index]));
#endif
#else
                entry.targets.Add(new PlayerShotProductionTarget { peer = peers[index], slot = index + 1,
                    handle = new PeerHandle { slot = index + 1 } });
#endif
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
            var mixed = new EtgMultiplayerPlugin();
            TargetAt(mixed.Add(1, false, 10), 0).nextFrameAt = 3f;
            TargetAt(mixed.Add(2, false, 20), 0).nextFrameAt = 2f;
            TargetAt(mixed.Add(3, false, 10), 0).nextFrameAt = 1f;
            mixed.Add(4, true, 10).ended = true;
            mixed.Add(5, true, 20).ended = true;
            mixed.Add(6, true, 20);
            mixed.Add(7, true, 10);
            mixed.Add(8, false, 10).owner = new PlayerShotOwnerLease();
            mixed.FlushPlayerShotProduction(mixed.window);
            Check(string.Join(",", mixed.attempts) == "1:end:4:5,1:frame:6,1:frame:7,1:frame:8,1:frame:3:1,1:frame:2",
                "ends across source sequences, frame grouping, owner isolation, deadlines and circular order");
            var terminal = new EtgMultiplayerPlugin();
            var pending = terminal.Add(1, true, 10, 2);
            pending.ended = true;
            pending.record[9] = PlayerShotTerminalReplay;
            terminal.Add(2);
            terminal.send = attempt => attempt == 1 ? SendResult.WouldBlock : SendResult.Sent;
            terminal.FlushPlayerShotProduction(terminal.window);
            Check(string.Join(",", terminal.attempts) == "1:frame:1,2:frame:1,2:end:1,1:frame:2", "birth unlocks end per recipient in same flush");
            Check(!TargetAt(pending, 0).birthSent && !TargetAt(pending, 0).endSent && TargetAt(pending, 1).endSent,
                "blocked recipient never credited");
            Time.unscaledTime += .06f;
            terminal.FlushPlayerShotProduction(terminal.window);
            Check(TargetAt(pending, 0).endSent && terminal.attempts[4] == "2:end:1", "end retry precedes unblocked birth");
            Time.unscaledTime = 10f;
            var model = new EtgMultiplayerPlugin();
            var correction = model.Add(3, false, 1, 3);
            correction.modelLinear = true;
            correction.sendDecision = PlayerShotSendDecision.Correction;
            for (int i = 0; i < TargetCount(correction); i++) TargetAt(correction, i).nextFrameAt = 11f;
            model.send = delegate(int attempt) {
                if (attempt == 1) { model.peers[1].connectionGeneration++; return SendResult.NotConnected; }
                return SendResult.Sent;
            };
            model.FlushPlayerShotProduction(model.window);
            Check(string.Join(",", model.attempts) == "1:frame:3,3:frame:3" && TargetAt(correction, 0).attemptedFrameVersion == 2
                && TargetAt(correction, 0).sentVersion == 0 && TargetAt(correction, 2).sentVersion == 2,
                "correction overrides timer once; callback invalidates second peer");
            var expired = new EtgMultiplayerPlugin();
            var replay = expired.Add(1, true);
            replay.ended = true;
            replay.observedAt = 9.25f;
            replay.record[9] = PlayerShotTerminalReplay;
            var oldEnd = expired.Add(2);
            oldEnd.ended = TargetAt(oldEnd, 0).endSent = true;
            TargetAt(oldEnd, 0).firstEndAt = 9f;
            expired.FlushPlayerShotProduction(expired.window);
            Check(string.Join(",", expired.attempts) == "1:end:1", "terminal lifetime and repeat deadline");
            var recovering = new EtgMultiplayerPlugin();
            var ends = recovering.Add(1, false, 1, 3);
            ends.ended = true;
            recovering.Add(2, false, 2, 3).ended = true;
            recovering.peers[0].recoveryRequired = true;
            recovering.peers[1].transportRecoveryPending = true;
            recovering.FlushPlayerShotProduction(recovering.window);
            Check(string.Join(",", recovering.attempts) == "3:end:1:2", "only current peer receives ends across local sample times");
            var failed = new EtgMultiplayerPlugin();
            var live = failed.Add(1, false, 1, 3);
            failed.send = delegate(int attempt) {
                if (attempt == 1) throw new InvalidOperationException("send exception");
                failed.peers[1].connectionGeneration++;
                return SendResult.Sent;
            };
            failed.FlushPlayerShotProduction(failed.window);
            Check(string.Join(",", failed.attempts) == "1:frame:1,2:frame:1" && failed.playerShotProductionSendFailures == 1
                && !TargetAt(live, 0).birthSent && !TargetAt(live, 1).birthSent && !TargetAt(live, 2).birthSent,
                "exception consumes attempt; invalidated recipient stops the flush before credit");
            failed.attempts.Clear();
            failed.send = null;
            Time.unscaledTime += .06f;
            failed.FlushPlayerShotProduction(failed.window);
            Check(string.Join(",", failed.attempts) == "3:frame:1,1:frame:1" && TargetAt(live, 0).birthSent && TargetAt(live, 2).birthSent,
                "unattempted peer leads retry; replacement gets no stale frame");
            Time.unscaledTime = 10f;
        }

        static void Dense(bool ending)
        {
            var host = new EtgMultiplayerPlugin { trace = false };
            for (uint id = 1; id <= PlayerShotProductionScanBudget; id++) host.Add(id, false, 1, 3).ended = ending;
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            for (int round = 0; round < 3; round++)
            {
                foreach (var entry in host.window)
                    for (int i = 0; i < TargetCount(entry); i++)
                    {
                        var target = TargetAt(entry, i);
                        target.birthSent = target.endSent = false;
                        target.nextFrameAt = target.nextEndAt = 1f;
                    }
                host.entryChecks = host.identityChecks = host.attemptCount = 0;
                long before = allocated();
                host.FlushPlayerShotProduction(host.window);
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
                var host = new EtgMultiplayerPlugin();
                int count = random.Next(1, 120);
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
                        target.nextEndAt = random.Next(8, 12);
                        target.birthSent = random.Next(2) == 0;
                        target.sentVersion = (uint)random.Next(1, 3);
                        target.retired = random.Next(9) == 0;
                    }
                }
                host.send = attempt => attempt % 4 == 0 ? SendResult.WouldBlock : SendResult.Sent;
                host.FlushPlayerShotProduction(host.window);
                Check(host.attemptCount <= 12, "mixed budget");
                Time.unscaledTime += .12f;
                host.FlushPlayerShotProduction(host.window);
                Check(host.attemptCount <= 24, "mixed retry budget");
            }
        }

        static void Main()
        {
            Ordering();
            Dense(false);
            Dense(true);
            MixedWindows();
            Console.WriteLine("SHOT_FLUSH checks={0} failures=0", checks);
        }
    }
}
