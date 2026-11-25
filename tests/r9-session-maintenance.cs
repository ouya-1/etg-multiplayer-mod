namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;

    public partial class EtgMultiplayerPlugin
    {
        __PRODUCT_MEMBERS__

        private sealed class Peer
        {
            public float lastRx;
            public int assignedSlot;
            public bool hasIdentity;
            public byte charIdentity;
            public Guid participantId;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<int> held = new List<int>(), dropped = new List<int>();
        private readonly HashSet<int> holdSlots = new HashSet<int>();
        private readonly List<string> announcements = new List<string>();
        private bool hosting, IsClient;
        private byte lastSentIdentity = 255;
        private Guid participantId = Guid.NewGuid();
        private int removalTicks;
        private static readonly byte[] Packet = new byte[1];
        private static int checks, failures;

        private void TickLobbyRemovals() { removalTicks++; }
        private bool TryHoldLobbySeat(PeerHandle handle, Peer peer)
        {
            if (!holdSlots.Contains(peer.assignedSlot)) return false;
            held.Add(handle.id);
            return true;
        }
        private void DropConnection(PeerHandle handle, Peer peer, string reason)
        {
            if (reason != "expired") throw new Exception("Wrong retirement reason");
            dropped.Add(handle.id);
            remotePlayers.Remove(peer.assignedSlot);
        }
        private int NextFreeSlot() { return 3; }
        private byte[] BuildSlotAssignment(Peer peer) { return Packet; }
        private void SendTo(byte[] packet, PeerHandle handle) { announcements.Add("slot:" + handle.id); }
        private void BroadcastRoster() { announcements.Add("roster"); }
        private byte[] BuildIdentityPacket(int slot, byte identity, Guid participant)
        {
            announcements.Add("identity:" + slot);
            return Packet;
        }
        private void BroadcastPacket(byte[] packet) { }
        private void BroadcastSessionState() { announcements.Add("session"); }
        private static void Check(bool condition, string name)
        {
            checks++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            if (!condition) failures++;
        }
        private Peer Add(int id, int slot, float lastRx)
        {
            Peer peer = new Peer { assignedSlot = slot, lastRx = lastRx };
            peers.Add(new PeerHandle { id = id }, peer);
            remotePlayers[slot] = new Peer { assignedSlot = slot, lastRx = lastRx };
            return peer;
        }
        private static void AllocationCase(bool livePeer)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = true, peerAnnounceTimer = 10000f };
            Peer peer = livePeer ? plugin.Add(1, 1, 0f) : null;
            for (int warm = 0; warm < 128; warm++) plugin.TickPeerMaintenance(0.0001f);
            long started = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 1024; tick++) plugin.TickPeerMaintenance(0.0001f);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - started;
            string label = livePeer ? "healthy-peer" : "no-peer";
            Console.WriteLine("ALLOCATION " + label + " managedBytes=" + allocated);
            Check(allocated == 0, label + "-maintenance-no-expiry-list-allocation");
            Check(plugin.removalTicks == 1152, label + "-removal-service-still-ticks");
            Check(plugin.announcements.Count == 0 && plugin.held.Count == 0 && plugin.dropped.Count == 0,
                label + "-no-unrelated-side-effect");
            if (livePeer) Check(peer.lastRx > 0.11f && peer.lastRx < 0.12f, label + "-age-still-advances");
        }
        public static void RunMaintenance()
        {
            AllocationCase(false);
            AllocationCase(true);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = true, peerAnnounceTimer = 20f };
            Peer first = plugin.Add(1, 1, 7.8f);
            Peer second = plugin.Add(2, 2, 7.9f);
            Peer third = plugin.Add(3, 3, 1f);
            plugin.holdSlots.Add(1);
            plugin.TickPeerMaintenance(0.3f);
            Check(plugin.held.Count == 1 && plugin.held[0] == 1, "expired-lobby-seat-held");
            Check(plugin.dropped.Count == 1 && plugin.dropped[0] == 2, "expired-unheld-connection-dropped");
            Check(plugin.peers.Count == 1 && plugin.peers.ContainsKey(new PeerHandle { id = 3 }), "all-expired-connections-removed");
            Check(third.lastRx > 1.29f && third.lastRx < 1.31f, "healthy-connection-survives");
            Check(plugin.remotePlayers.ContainsKey(1) && !plugin.remotePlayers.ContainsKey(2), "hold-and-drop-endpoints-remain-distinct");
            plugin = new EtgMultiplayerPlugin { hosting = true, peerAnnounceTimer = 20f };
            Peer clamped = plugin.Add(1, 1, 6.5f);
            plugin.TickPeerMaintenance(10f);
            Check(plugin.peers.Count == 1 && clamped.lastRx == 7.5f, "long-frame-still-clamped-to-one-second");
            Check(plugin.remotePlayers[1].lastRx == 7.5f, "remote-player-uses-same-clamped-delta");
            plugin.TickPeerMaintenance(0.5f);
            Check(plugin.peers.Count == 0 && plugin.dropped.Count == 1, "expiry-exact-threshold-is-inclusive");
            plugin = new EtgMultiplayerPlugin { hosting = true, lastSentIdentity = 2 };
            Peer assigned = plugin.Add(1, 0, 0f);
            plugin.remotePlayers[0].hasIdentity = true;
            plugin.remotePlayers[0].charIdentity = 4;
            uint beforeRevision = plugin.rosterRevision;
            plugin.TickPeerMaintenance(0.01f);
            Check(assigned.assignedSlot == 3 && plugin.rosterRevision == beforeRevision + 1u, "assignment-and-revision-still-advance");
            Check(string.Join(",", plugin.announcements) == "slot:1,roster,identity:0,identity:0,session", "assignment-roster-identity-session-order");
            int beforeAnnouncements = plugin.announcements.Count;
            plugin.TickPeerMaintenance(0.49f);
            Check(plugin.announcements.Count == beforeAnnouncements, "announcements-retain-half-second-throttle");
            plugin.TickPeerMaintenance(0.02f);
            Check(plugin.announcements.Count > beforeAnnouncements, "announcements-resume-after-throttle");
            plugin = new EtgMultiplayerPlugin { IsClient = true };
            plugin.Add(1, 1, 7.9f);
            plugin.TickPeerMaintenance(0.1f);
            Check(plugin.dropped.Count == 1 && plugin.announcements.Count == 0, "client-expiry-still-cleans-without-host-broadcast");
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            if (failures != 0) throw new Exception("Session maintenance failures=" + failures);
        }
    }
}
