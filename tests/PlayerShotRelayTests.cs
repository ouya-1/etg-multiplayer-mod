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
        class ShotFrame { public byte kind; public uint sequence; public float lastPacket; public Projectile projectile { get { return null; } } }
        class PlayerShot
        {
            public ShotFrame frame = new ShotFrame();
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
        Action onFrame;
        static int checks;

#if INLINE_TARGETS
        static int TargetCount(PlayerShotProductionEntry entry) { return entry.TargetCount; }
        static PlayerShotProductionTarget TargetAt(PlayerShotProductionEntry entry, int index) { return entry.GetTarget(index); }
#else
        static int TargetCount(PlayerShotProductionEntry entry) { return entry.targets.Count; }
        static PlayerShotProductionTarget TargetAt(PlayerShotProductionEntry entry, int index) { return entry.targets[index]; }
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
        void DestroyTeammateShot(ulong key) { teammateShots.Remove(key); }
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

        bool HandlePlayerShots(byte[] packet)
        {
            int slot = packet[5];
            for (int index = 0; index < packet[6]; index++)
            {
                int offset = PlayerShotHeaderSize + index * PlayerShotRecordSize;
                uint id = BitConverter.ToUInt32(packet, offset);
                if (IsTeammateShotEnded(slot, id)) continue;
                ulong key = PlayerShotKey(slot, id);
                PlayerShot shot;
                if (!teammateShots.TryGetValue(key, out shot)) teammateShots[key] = shot = new PlayerShot();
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
            TargetAt(first, 0).birthSent = true;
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
            byte[] frame = host.BuildPlayerShotProductionBatch(batch, false, true, new byte[PlayerShotHeaderSize + 2 * PlayerShotRecordSize]);
            Check(IsCompletePlayerShotPacket(frame, false) && frame[5] == 1 && BitConverter.ToUInt32(frame, 8) == 1
                && BitConverter.ToUInt32(frame, 20) == 201 && BitConverter.ToUInt32(frame, 16) == 41,
                "queued birth retains original source header after end and buffer reuse");
            Check(frame[PlayerShotHeaderSize + 9] == PlayerShotTerminalReplay && BitConverter.ToSingle(frame, PlayerShotHeaderSize + 12) == -31.5f
                && BitConverter.ToUInt32(frame, PlayerShotHeaderSize + PlayerShotRecordSize) == 8, "independent queued frame records");
            float expires = first.replayUntil;
            Time.unscaledTime += .1f;
            host.Receive(Packet(true, 2, 7, 9, 600));
            byte[] ends = host.BuildPlayerShotProductionBatch(batch, true, true, new byte[PlayerShotHeaderSize + 8]);
            Check(IsCompletePlayerShotPacket(ends, true) && ends[5] == 1 && BitConverter.ToUInt32(ends, 8) == 8
                && BitConverter.ToUInt32(ends, 20) == 305 && BitConverter.ToUInt32(ends, PlayerShotHeaderSize + 4) == 8
                && first.replayUntil == expires && host.playerShotSequence == 0, "duplicate end cannot renew or retimestamp");
            host.RemovePlayerShotProduction(first);
            host.Receive(Packet(true, 1, 7, 10, 601));
            Check(!host.playerShotProduction.ContainsKey(first.key), "ended ID cannot reopen a retired entry");
            host.source.originBinding = host.currentEnvelopeBinding = 99;
            byte[] rebound = Packet(false, 1, 8, 1, 700);
            ProjectileWire.WriteUInt32(rebound, 16, 99);
            host.Receive(rebound);
            Check(host.Entry(8) != second && host.Entry(8).owner.binding == 99, "replacement binding owns new sequence");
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
            host.source.connectionGeneration++;
            host.Receive(Packet(false, 1, 7, 2, 200));
            var next = host.Entry(7);
            Check(next != first && !host.PlayerShotTargetIdentityCurrent(first.origin)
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
            Check(moved.Entry(18).ended && moved.playerShotAcceptedRecipients[0] == null,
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
            Check(TargetCount(entry) == 2 && TargetAt(entry, 0) == lastSlot && added.slot == 2,
                "recovered peer appends without sorting");
            added.retired = true;
            peer.transportRecoveryPending = true;
            host.Receive(Packet(false, 1, 1, 3, 300));
            Check(TargetAt(entry, 1) == added, "pending transport cannot reacquire");
            peer.transportRecoveryPending = false;
            host.Receive(Packet(false, 1, 1, 4, 400));
            var current = TargetAt(entry, 1);
            Check(current != added && !current.retired && current.slot == 2, "same peer reacquires retired slot");
            peer.participantId = Guid.NewGuid();
            Check(!host.PlayerShotTargetIdentityCurrent(current), "participant change alone invalidates receipt");
            host.playerShotAcceptedRecipients[1] = host.CapturePlayerShotTarget(peer);
            host.Receive(Packet(false, 1, 1, 5, 500));
            Check(TargetCount(entry) == 2 && TargetAt(entry, 0) == lastSlot && TargetAt(entry, 1) != current
                && host.PlayerShotTargetIdentityCurrent(TargetAt(entry, 1)), "participant replaced in place");
        }

        static void RecipientChanges()
        {
            var host = new EtgMultiplayerPlugin();
            host.Receive(Packet(false, 2, 1, 1, 100));
            var first = TargetAt(host.Entry(1), 0);
            var second = TargetAt(host.Entry(2), 0);
            first.endSent = true;
            first.nextEndAt = 11f;
            first.sentVersion = 1;
            first.retired = true;
            Check(!second.endSent && second.nextEndAt == 0f && second.sentVersion == 0
                && host.PlayerShotTargetIdentityCurrent(second) && host.PlayerShotTargetIdentityCurrent(host.playerShotAcceptedRecipients[1]),
                "retirement, versions and retry timers belong to one entry");
            host.Receive(Packet(false, 2, 1, 2, 200));
            Check(TargetAt(host.Entry(1), 0) != first && TargetAt(host.Entry(2), 0) == second,
                "reacquire only the retired delivery");
            var recipient = host.remotePlayers[2];
            recipient.connectionGeneration++;
            host.Receive(Packet(true, 1, 3, 3, 300));
            Check(!host.PlayerShotTargetIdentityCurrent(second) && host.PlayerShotTargetIdentityCurrent(TargetAt(host.Entry(3), 0)),
                "new end uses current peer even before the roster refreshes");
            host.playerShotAcceptedRecipients[1] = host.CapturePlayerShotTarget(recipient);
            host.Receive(Packet(false, 2, 1, 4, 400));
            Check(TargetAt(host.Entry(2), 0) != second && host.PlayerShotTargetIdentityCurrent(TargetAt(host.Entry(2), 0))
                && TargetAt(host.Entry(1), 0) != TargetAt(host.Entry(2), 0), "replacement recipient gets separate fresh deliveries");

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
            TargetAt(local, 0).retired = true;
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
            byte[] full = Packet(true, 240, 1025, 9, 900);
            ProjectileWire.WriteUInt32(full, PlayerShotHeaderSize + 4, 1);
            ProjectileWire.WriteUInt32(full, PlayerShotHeaderSize + 8, 1025);
            host.Receive(full);
            Check(host.playerShotProduction.Count == 238 && !host.playerShotProduction.ContainsKey(PlayerShotKey(1, 1)),
                "all IDs classified before latch eviction and repeated IDs only enqueue once");
            var last = host.Entry(1264);
            Check(last.ended && last.record == null && TargetCount(last) == 2, "end-only entry at maximum packet count");
            host.RemovePlayerShotProduction(last);
            host.Receive(Packet(true, 2, 1264, 10, 901));
            Check(!host.playerShotProduction.ContainsKey(last.key) && host.Entry(1265).ended,
                "short next packet refreshes first-seen flags");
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
            Check(host.Entry(1).version == 2001 && host.playerShotProduction.Count == 260, "allocation samples admit every update");
            for (int recipients = 0; recipients <= 2; recipients++)
            {
                var fresh = new EtgMultiplayerPlugin();
                for (int slot = recipients + 2; slot <= MaxPeers; slot++)
                {
                    fresh.peers.Remove(fresh.remotePlayers[slot].handle);
                    fresh.remotePlayers.Remove(slot);
                    fresh.playerShotAcceptedRecipients[slot - 1] = null;
                }
                long before = Allocated();
                fresh.Receive(live);
                long birth = Allocated() - before;
                before = Allocated();
                fresh.Receive(end);
                long endOnly = Allocated() - before;
                Check(fresh.playerShotProduction.Count == 260 && TargetCount(fresh.Entry(20)) == recipients
                    && TargetCount(fresh.Entry(340)) == recipients, "both samples retained their entries and recipients");
                Console.WriteLine("ALLOC birth{0}={1} ALLOC endOnly{0}={2}", recipients, birth, endOnly);
            }
        }

        static void Main()
        {
            AdmissionAndLifetime();
            SourceIdentityChanges();
            OrderedTargets();
            RecipientChanges();
            EndAdmission();
            Allocations();
            Console.WriteLine("SHOT_RELAY checks={0} failures=0", checks);
        }
    }
}
