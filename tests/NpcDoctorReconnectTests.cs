using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgSlotAssign = 3, MsgFloorReady = 12, MsgRoomSeal = 32, MsgPlayerViewport = 13, MsgEnemyRequest = 14;
        private const int PacketSize = 24;
        private sealed class FloorDescriptor { public uint epoch; public int generation; }
        private sealed partial class Peer
        {
            public int loadedFloor;
            public uint layoutHash;
            public bool recoveryRequired;
            public float lastRx;
            public Guid participantId;
        }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private sealed class DoctorFixtureReadiness
        {
            public bool Ready = true;
            public string StageName { get { return Ready ? "Ready" : "CatchingUp"; } }
            public bool AllowGameplayRequest() { return Ready; }
        }
        private readonly DoctorFixtureReadiness recoveryReadiness = new DoctorFixtureReadiness();
        private void ViewportGateRejected(string gate, string detail) { }
        private readonly Guid participantId = Guid.NewGuid();
        private Guid wireSessionId = Guid.NewGuid(), clientFloorWaitWire;
        private uint localOriginBinding = 7, blankTransactionCounter;
        private uint sessionEpoch = 42, clientReadyAdvertisedEpoch = 42;
        private uint clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch;
        private int myFloor = 2, lastFollowedFloor = 2, hostFloorCounter = 2, clientReadyAdvertisedFloor = 2;
        private int floorTimingClientFloor = -1, floorTimingHostFloor = -1;
        private byte lastSentIdentity, clientFloorWaitSlot, lobbyLoadMembers, lobbyLoadAcks;
        private bool clientTeamEntryGranted, clientHostResumeRequired, clientHostResumePrepared, clientRecoveryRequired;
        private bool pendingStartSeen, hasPendingRoomSeal, pendingRoomSealed, lobbyGameplayBegun, hostFloorLoading;
        private bool hosting = true;
        private object pendingClientJournal, clientFloorWait, clientLoadingFloor;
        private float followLoadTimer, floorReadySendTimer, floorTimingClientReadyAt = -1f;
        private readonly Guid[] lobbyLoadReadyOwner = new Guid[4];
        private readonly int[] lobbyLoadReadyHandle = new int[4];
        private readonly uint[] lobbyLoadReadyOrigin = new uint[4];
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, 16); return new Guid(bytes); }
        private bool AcceptWireSession(Guid session)
        { bool changed = wireSessionId != session; wireSessionId = session; return changed; }
        private void RotateLocalIncarnation(string reason) { }
        private void ClearStatusCrystals() { }
        private void ResetRemotePoseState(string reason) { }
        private void ResetRatMazeRecoveryBaseline() { }
        private bool RatMazeBaselineReady { get { return true; } }
        private void ReplayRatBossRoomStateTo(int peer) { }
        private void ReplayDoorLockSnapshotsTo(int peer) { }
        private void ReplayParallelPunchoutTo(int peer) { }
        private void BeginRecoveryBarrier(string reason, int stage) { }
        private void RemoveRemotePlayer(int slot) { Remove(slot); }
        private void LogBoth(string message) { }
        private bool ClientFloorWaitAllowsReady() { return true; }
        private bool NativeFloorReady(FloorDescriptor floor) { return FloorAlreadyStandsHere(floor); }
        private uint LocalLayoutHash() { return 17; }
        private bool PrepareHostContinuationForFloorLoad(bool loading) { clientHostResumePrepared = true; return true; }
        private void TraceFloorTransition(string name, bool forced = false) { }
        private void HandleRoomSeal(byte[] packet) { }
        private void WriteLayoutHashToFloorReady(byte[] packet)
        { Array.Copy(BitConverter.GetBytes(LocalLayoutHash()), 0, packet, 16, 4); }
        private static byte[] BuildPacket(byte type, byte slot, Vector3 position, byte flags = 0)
        { byte[] packet = new byte[PacketSize]; packet[4] = type; packet[5] = slot; packet[6] = flags; return packet; }
        private void SendTo(byte[] packet, int peer) { if (transportConnected) packets.Add(packet); }
        private void LogClientFloorTimingReadySent() { }
        private void AcceptPeerLayoutHash(Peer peer, byte[] packet) { peer.layoutHash = BitConverter.ToUInt32(packet, 16); }
        private bool PeerLayoutAllowsBegin(Peer peer) { return peer.layoutHash == LocalLayoutHash(); }
        private void BeginDrillRoomReplay(Peer peer) { }
        private void LogHostPeerFloorTiming(int slot, float now) { }

        public void Seat(byte slot, byte recovery = 0, bool foreignIdentity = false, uint binding = 7)
        {
            byte[] packet = new byte[45]; packet[4] = MsgSlotAssign; packet[5] = slot; packet[6] = recovery;
            Array.Copy((foreignIdentity ? Guid.NewGuid() : participantId).ToByteArray(), 0, packet, 8, 16);
            Array.Copy(wireSessionId.ToByteArray(), 0, packet, 24, 16);
            Array.Copy(BitConverter.GetBytes(binding), 0, packet, 40, 4);
            AcceptDoctorFixtureSeat(packet);
        }
        public void ReadyTick() { TickDoctorFixtureReady(0.6f); }
        public void HostReady(byte[] packet)
        {
            if (!peers.ContainsKey(0)) peers.Add(0, new Peer { assignedSlot = 1, handle = 0 });
            HandleFloorReady(packet, 0);
        }
        public void HostUplink(byte[] packet, uint origin = 11, bool recovering = false, bool globallyReady = true)
        {
            if (!peers.ContainsKey(0)) peers.Add(0, new Peer { assignedSlot = 1, handle = 0, originBinding = 11 });
            peers[0].recoveryRequired = recovering;
            recoveryReadiness.Ready = globallyReady;
            currentEnvelopeBinding = origin;
            DoctorFixtureUplink(packet, 0);
        }
        public bool HostSeatReady { get { return peers.ContainsKey(0) && peers[0].loadedFloor == hostFloorCounter; } }
        public bool NeedsRecovery { get { return clientRecoveryRequired || clientHostResumeRequired; } }
        public uint InstalledOrigin { get { return localOriginBinding; } }
        public bool ReadyAdvertised { get { return clientReadyAdvertisedEpoch == sessionEpoch && clientReadyAdvertisedFloor == myFloor; } }
        public void RetireFloor() { ClearDoctorPresentation(); myFloor++; lastFollowedFloor++; currentFloorDescriptor.generation++; }
    }
}

public static partial class Fixture
{
    private static void ReconnectPresentation()
    {
        SmashTentController tent;
        EtgMultiplayer.EtgMultiplayerPlugin client = Reset(true, 1, out tent);
        tent.DrGreet.TalkingPlayer = GameManager.Instance.PrimaryPlayer;
        tent.DoSmash(); Step(); Step();
        tent.DrSmash.spriteAnimator.Fire("grabbottle"); tent.DrSmash.spriteAnimator.Fire("smash");
        Time.unscaledTime += 0.1f; client.Tick();
        byte[] active = client.packets.Last();
        EtgMultiplayer.EtgMultiplayerPlugin host = new EtgMultiplayer.EtgMultiplayerPlugin();
        host.Receive(active, 1); host.Remove(1);
        Check(host.Phase(1) == "Interrupted", "reconnect host retains interrupted active source");
        client.transportConnected = false; client.mySlot = 0;
        tent.DrSmash.aiAnimator.current = "done"; Step();
        tent.DrSmash.aiAnimator.current = "done"; Step();
        for (int index = 0; index < 50; index++) Step();
        client.Tick();
        Check(client.offlinePackets.Count > 0, "offline native completion attempts publication without delivery");
        if (client.offlinePackets.Count == 0) return;
        EtgMultiplayer.NpcDoctorFrame terminal = EtgMultiplayer.NpcDoctorWire.Read(client.offlinePackets.Last());
        Check(terminal.Phase == EtgMultiplayer.NpcDoctorPhase.Complete && host.Phase(1) == "Interrupted",
            "offline completion remains local while host still has interrupted state");
        client.packets.Clear(); client.transportConnected = true; client.floorReady = false;
        client.Seat(4); client.Seat(1, 0, true);
        Check(client.mySlot == 0 && client.ReadyAdvertised, "invalid seat does not reset accepted ready receipt");
        client.Seat(1, 0, false, 11);
        Check(client.mySlot == 1 && !client.NeedsRecovery && !client.ReadyAdvertised,
            "same-process seat clears prior ready receipt without requiring recovery handshake");
        Check(client.InstalledOrigin == 11, "seat assignment installs announced origin before terminal publication");
        client.ReadyTick();
        Check(client.packets.Count == 0, "seat acquisition waits for actual floor readiness before republish");
        client.floorReady = true; client.ReadyTick();
        byte[][] ready = client.packets.Where(packet => packet[4] == 12).ToArray();
        byte[][] publications = client.packets.Where(packet => packet[4] == EtgMultiplayer.NpcDoctorWire.Message).ToArray();
        Check(ready.Length == 1 && publications.Length == 1,
            "same-process ready branch republishes retained doctor terminal exactly once");
        if (ready.Length != 1 || publications.Length != 1) return;
        Check(client.packets[0][4] == 12 && client.ReadyAdvertised,
            "doctor terminal follows floor ready publication");
        EtgMultiplayer.NpcDoctorFrame resumed = EtgMultiplayer.NpcDoctorWire.Read(publications[0]);
        Check(resumed.Replay && resumed.Sequence > terminal.Sequence && resumed.Slot == 1
            && resumed.Phase == EtgMultiplayer.NpcDoctorPhase.Complete,
            "reconnected terminal uses assigned seat increasing sequence and silent replay");
        Check(Math.Abs(resumed.Visuals[1].X - 1.375f) < 0.001f && (resumed.Visuals[2].Flags & 1) == 0
            && (resumed.Visuals[3].Flags & 1) != 0 && (resumed.Visuals[4].Flags & 1) == 0,
            "reconnected terminal preserves native displacement bottle fragments and retired fairy");
        host.HostUplink(publications[0], 9);
        Check(host.Phase(1) == "Interrupted", "reconnect terminal rejects a different origin binding");
        host.HostUplink(publications[0], 11, true);
        Check(host.Phase(1) == "Interrupted", "reconnect terminal preserves host per-peer recovery gate");
        host.HostUplink(publications[0], 11, false, false);
        Check(host.Phase(1) == "Interrupted", "reconnect terminal preserves host global recovery gate");
        host.HostUplink(publications[0]);
        Check(!host.HostSeatReady && host.Phase(1) == "Complete",
            "doctor uplink arriving before floor ready replaces interrupted without loadedFloor gate");
        host.HostReady(ready[0]);
        Check(host.HostSeatReady && host.Phase(1) == "Complete",
            "later host floor ready retains already accepted doctor terminal");
        int relays = host.packets.Count;
        host.HostUplink(publications[0]);
        Check(host.packets.Count == relays, "reconnect terminal duplicate is not relayed twice");
        client.Seat(1); client.ReadyTick(); client.ReadyTick();
        Check(client.packets.Count(packet => packet[4] == EtgMultiplayer.NpcDoctorWire.Message) == 1,
            "duplicate seat and periodic ready do not repeat doctor republish");
        client.mySlot = 0; client.Seat(1); client.ReadyTick();
        Check(client.packets.Count(packet => packet[4] == EtgMultiplayer.NpcDoctorWire.Message) == 2,
            "second actual seat reacquisition republishes once again");
        client.RetireFloor(); client.mySlot = 0; client.Seat(1); client.ReadyTick();
        Check(!client.NeedsRecovery && client.packets.Count(packet => packet[4] == EtgMultiplayer.NpcDoctorWire.Message) == 2,
            "new floor retires retained source before seat ready");
        client.mySlot = 0; client.Seat(1, 1); client.ReadyTick();
        Check(client.NeedsRecovery && client.packets.Count(packet => packet[4] == EtgMultiplayer.NpcDoctorWire.Message) == 2,
            "disk recovery keeps terminal republish at existing recovery handshake");
        client.mySlot = 0; client.Seat(1, 2); client.ReadyTick();
        Check(client.NeedsRecovery && client.packets.Count(packet => packet[4] == EtgMultiplayer.NpcDoctorWire.Message) == 2,
            "host checkpoint recovery keeps terminal republish at existing recovery handshake");
        int patientHeals = heals;
        SmashTentController observerTent;
        EtgMultiplayer.EtgMultiplayerPlugin observer = Reset(true, 2, out observerTent);
        observer.Remote(1, new GameObject("returned-patient")); observer.Receive(publications[0]); observer.Tick();
        Check(observer.Phase(1) == "Complete" && audio.Count == 0 && heals == 0 && patientHeals > 0,
            "returned terminal displays without observer audio or native healing");
        client = Reset(true, 1, out tent);
        client.mySlot = 0; client.Seat(1); client.ReadyTick();
        Check(client.packets.Count(packet => packet[4] == EtgMultiplayer.NpcDoctorWire.Message) == 0,
            "seat ready with no retained doctor source publishes no invented terminal");
    }
}
