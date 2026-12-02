using System;
using System.Collections.Generic;
using PeerHandle = System.Int32;

#pragma warning disable 0649

namespace __TEST_NAMESPACE__
{
    public sealed class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot = 1, loadedFloor, layoutFloor, layoutJudgedFloor;
            public bool recoveryRequired;
            public float lastRx;
            public uint layoutHash, originBinding = 8u;
            public Guid participantId = Guid.NewGuid();
            public int handle = 20;
        }

        private sealed class FloorDescriptor { public string scene = "test"; public int seed; }
        private sealed class Config { public bool Value; }
        private const int MaxPeers = 3;
        private const uint MatchingHash = 12345u;
        private static class Time { public const float unscaledTime = 10f; }
        private bool hosting = true, sessionStarted = true, IsClient, hostFloorLoading, lobbyGameplayBegun = true;
        private byte lobbyLoadMembers = 3, lobbyLoadAcks = 1;
        private uint sessionEpoch = 42;
        private int hostFloorCounter = 1, floorTimingHostFloor = 1, layoutMismatches;
        private int heartSnapshots, drillAttempts, doorReplays;
        private int heartSnapshotsDelivered;
        private bool dropNextHeartSnapshot;
        private static int nativeProbes;
        private static bool nativeReady;
        private Config cfgAllowLayoutMismatch;
        private readonly FloorDescriptor currentFloorDescriptor = new FloorDescriptor();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Guid[] lobbyLoadReadyOwner = new Guid[MaxPeers + 1];
        private readonly int[] lobbyLoadReadyHandle = new int[MaxPeers + 1];
        private readonly uint[] lobbyLoadReadyOrigin = new uint[MaxPeers + 1];

        private static bool NativeFloorReady(FloorDescriptor floor) { nativeProbes++; return nativeReady; }
        private static uint LocalLayoutHash() { return MatchingHash; }
        private void SendHeartStorageFull()
        {
            heartSnapshots++;
            if (!dropNextHeartSnapshot) heartSnapshotsDelivered++;
            dropNextHeartSnapshot = false;
        }
        private void BeginDrillRoomReplay(Peer peer) { drillAttempts++; }
        private void ReplayDoorLockSnapshotsTo(int handle) { doorReplays++; }
        private void ReplayMeduziCorpseTerminals(int handle) { }
        private void ReplayDoctorPresentation(Peer peer) { }
        private void ReplayRatBossRoomStateTo(int handle) { }
        private void ReplayParallelPunchoutTo(int handle) { }
        private void ReplayCompatPersistentVisualsTo(int handle) { }
        private void ReplayCompatChestReconnectSnapshotsTo(int handle) { }
        private void LogHostPeerFloorTiming(int slot, float time) { }
        private void LogBoth(string text) { }
        private static string MenuText(string english, string chinese) { return english; }
        private void ShowLayoutNotice(string text, float seconds) { }

        // __PRODUCTION_MEMBERS__

        private static EtgMultiplayerPlugin Setup(out Peer peer)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            peer = new Peer();
            plugin.peers.Add(peer.handle, peer);
            nativeReady = true;
            return plugin;
        }

        private byte[] Ready(uint hash = MatchingHash, byte ack = 1)
        {
            byte[] packet = new byte[20];
            packet[4] = 0x0C;
            packet[5] = 1;
            packet[6] = ack;
            BitConverter.GetBytes(sessionEpoch).CopyTo(packet, 8);
            BitConverter.GetBytes(hostFloorCounter).CopyTo(packet, 12);
            BitConverter.GetBytes(hash).CopyTo(packet, 16);
            return packet;
        }

        public static int[] Measure(int packets, bool inputLocks)
        {
            Peer peer;
            EtgMultiplayerPlugin plugin = Setup(out peer);
            byte[] ready = plugin.Ready();
            plugin.HandleFloorReady(ready, peer.handle);
            plugin.heartSnapshots = plugin.doorReplays = plugin.drillAttempts = nativeProbes = 0;
            for (int index = 0; index < packets; index++)
            {
                nativeReady = !inputLocks || (index & 1) != 0;
                plugin.HandleFloorReady(ready, peer.handle);
            }
            return new int[] { plugin.heartSnapshots, plugin.doorReplays, nativeProbes, plugin.drillAttempts };
        }

        public static void VerifyRetention()
        {
            Peer peer;
            EtgMultiplayerPlugin plugin = Setup(out peer);
            plugin.dropNextHeartSnapshot = true;
            byte[] ready = plugin.Ready();
            nativeReady = false;
            plugin.HandleFloorReady(ready, peer.handle);
            Check(peer.loadedFloor == 0 && plugin.doorReplays == 0, "first contact cannot bypass native readiness");
            nativeReady = true;
            plugin.HandleFloorReady(ready, peer.handle);
            Check(peer.loadedFloor == 1 && plugin.heartSnapshots == 1 && plugin.doorReplays == 1
                && plugin.lobbyLoadAcks == 3 && plugin.lobbyLoadReadyHandle[1] == peer.handle
                && plugin.lobbyLoadReadyOwner[1] == peer.participantId && plugin.lobbyLoadReadyOrigin[1] == peer.originBinding
                && plugin.heartSnapshotsDelivered == 0,
                "first admission and identity-bound acknowledgement");
            plugin.HandleFloorReady(plugin.Ready(ack: 0), peer.handle);
            Check(peer.loadedFloor == 1 && plugin.lobbyLoadAcks == 1 && plugin.doorReplays == 1
                && plugin.heartSnapshots == 2 && plugin.heartSnapshotsDelivered == 1,
                "repeat receipt resends dropped first heart snapshot without replaying admission; ACK zero clears bit");
            nativeReady = false;
            plugin.HandleFloorReady(ready, peer.handle);
            Check(peer.loadedFloor == 1 && plugin.lobbyLoadAcks == 1 && plugin.doorReplays == 1 && plugin.heartSnapshots == 2,
                "transient native not-ready retains admission but still defers ready side effects");
            plugin.hostFloorLoading = true;
            peer.lastRx = 10f;
            plugin.HandleFloorReady(ready, peer.handle);
            Check(peer.loadedFloor == 1 && peer.lastRx == 0f && plugin.lobbyLoadAcks == 1,
                "host transition defers the receipt without evicting admission");
            plugin.hostFloorLoading = false;
            plugin.HandleFloorReady(plugin.Ready(0u), peer.handle);
            Check(peer.loadedFloor == 0, "missing hash revokes current claim");
            nativeReady = true;
            plugin.HandleFloorReady(ready, peer.handle);
            plugin.HandleFloorReady(plugin.Ready(37u), peer.handle);
            Check(peer.loadedFloor == 0, "conflicting layout revokes current claim");
            plugin.cfgAllowLayoutMismatch = new Config { Value = true };
            plugin.HandleFloorReady(plugin.Ready(37u), peer.handle);
            Check(peer.loadedFloor == 1, "existing debug mismatch opt-in remains available");

            plugin.hostFloorCounter++;
            int previousReplays = plugin.doorReplays;
            plugin.HandleFloorReady(ready, peer.handle);
            Check(peer.loadedFloor == 1 && plugin.doorReplays == previousReplays, "old floor packet cannot admit next floor");
            ready = plugin.Ready();
            peer.recoveryRequired = true;
            plugin.HandleFloorReady(ready, peer.handle);
            Check(peer.loadedFloor == 1, "recovery-required peer still needs the recovery handshake");
            peer.recoveryRequired = false;
            plugin.HandleFloorReady(ready, peer.handle);
            Check(peer.loadedFloor == 2 && plugin.doorReplays == previousReplays + 1, "new floor gets its own admission and replay");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
