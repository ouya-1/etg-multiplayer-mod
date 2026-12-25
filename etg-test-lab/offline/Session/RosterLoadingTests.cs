namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        const int DeathPresentationSize = 5;
        internal class Peer
        {
            public PeerHandle handle;
            public Guid participantId, incarnationId;
            public int assignedSlot, loadedFloor = 2;
            public byte claimedSlot, charIdentity, clipFlags, clipIndex, clipFrame;
            public bool recoveryRequired, transportRecoveryPending, contentVerified, hasIdentity;
            public bool hasLifeOrbReleasePose, hasPoseSourceTick, hasPos, flipX, remoteBodyHidden, remoteStealthed, remoteAltCostume, remoteMetalSkin, remotePetting;
            public uint originBinding, poseSourceTick;
            public float lastRx, lastPacketTime, lastPoseRenderTime, sprLocalX, poseUpdatedAt;
            public ushort floor;
            public RoomFootprint roomFootprint;
            public Vector3 netPos, lastPos, prevNetPos;
            public Vector2 velocity;
            public readonly RemotePoseGate poseGate = new RemotePoseGate();
            public readonly PositionSampleHistory history = new PositionSampleHistory(0.05f);
            public readonly List<uint> playoutHistory = new List<uint>();
        }

        internal struct Vector3
        {
            public float x, y, z;
            public static Vector3 zero;
            public Vector3(float left, float top, float depth) { x = left; y = top; z = depth; }
            public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x-right.x, left.y-right.y, left.z-right.z); }
        }
        internal struct Vector2
        {
            public float x, y;
            public static Vector2 zero;
            public float sqrMagnitude { get { return x*x + y*y; } }
            public static explicit operator Vector2(Vector3 value) { return new Vector2 { x=value.x, y=value.y }; }
            public static Vector2 operator /(Vector2 value, float scale) { return new Vector2 { x=value.x/scale, y=value.y/scale }; }
            public static Vector2 ClampMagnitude(Vector2 value, float max) { return value.sqrMagnitude <= max*max ? value : value / ((float)Math.Sqrt(value.sqrMagnitude)/max); }
        }
        class GameManager { public static GameManager Instance = new GameManager(); public static bool HasInstance = true; public bool IsLoadingLevel; }
        static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
        readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        readonly PeerHandle manualPeer = new PeerHandle { id=90 };
        Guid wireSessionId = Guid.NewGuid(), participantId = Guid.NewGuid();
        uint sessionEpoch = 4, localOriginBinding = 41, peerLeaveRequests;
        int hostFloorCounter = 2;
        byte mySlot;
        bool IsClient, hosting = true, sessionStarted = true, hostFloorLoading, pendingStartSeen, leavingSession;
        float followLoadTimer = -1f;
        object clientLoadingFloor;
        byte[] roster;
        long envelopeOriginRejects, poseDropSlot, poseDropEnvelope, poseDropClientNotHost, poseDropClientOwnSlot, poseDropClientIdentity;
        long poseDropHostLink, poseDropHostBinding, poseDropHostIdentity, envelopedPosePacketsIn, poseDropFootprint, poseDropNonFinite;
        long poseNamespaceResets, stalePlayerStateRejects, duplicatePlayerSamples, poseSessionRejects, poseOriginRejects, sameRevAccepted, positionPacketsIn;
        class Wait { internal byte Slot; internal void Accept(EtgMultiplayerPlugin host, byte[] packet) { Slot=packet[16]; } }
        readonly Wait reconnectWait = new Wait();
        class Heartbeat { internal bool TryGetForReplay(out byte identity) { identity=0; return false; } }
        readonly Heartbeat heartbeatIdentity = new Heartbeat();
        class Admission { internal void RecordEnvelopeReject() { throw new Exception("invalid envelope"); } }
        readonly Admission sessionAdmission = new Admission();
        void BroadcastPacket(byte[] data) { if (data[4] == MsgRoster) roster = data; }
        void BroadcastSessionState() {} void SendTo(byte[] data, PeerHandle to) {}
        byte[] BuildSlotAssignment(Peer player) { return new byte[0]; }
        byte[] BuildIdentityPacket(int slot, byte character, Guid participant) { throw new Exception("unexpected forwarding"); }
        void ResetLobbyReadiness() { throw new Exception("unexpected lobby"); }
        void ClearActiveItemSlotReceipts(int slot) {} void RetireActiveItemAnswersForRebind(int slot, Guid id) {}
        void LogBoth(string text) {} void TickLobbyRemovals() {} void FlushRelayedPlayerPoseBatches() {}
        bool TickRemoteLeave() { return false; }
        bool TryHoldLobbySeat(PeerHandle handle, Peer player) { return false; }
        void RetireCoinAnnounceWindow(Guid participant, Guid incarnation) {}
        void DropConnection(PeerHandle handle, Peer player, string reason) { rosterAnnouncements.AdvanceMembershipRevision(); }
        void ReleaseDepartedSeat(Peer player, string reason) {}
        void RemoveRemotePlayer(int slot)
        {
            Peer old;
            remotePlayers.TryGetValue(slot, out old);
            remotePlayers.Remove(slot);
            RetireRemoteIdentity(slot, old);
        }
        static Guid ReadParticipantId(byte[] packet, int offset) { return EnvelopeCodec.ReadGuid(packet, offset); }
        static bool IsCompletePacket(byte[] packet)
        {
            if (packet[4] != MsgPlayerState) return CompleteRoster(packet);
            return packet.Length == PlayerStatePacketSize && packet[32] == ProtocolRevision && RoomFootprintWire.ValidPacket(packet);
        }
        void RelayRemotePose(byte[] data, int slot, PeerHandle from, uint binding) { throw new Exception("observer cannot relay"); }
        void ResetRemotePoseSpatialState(Peer player) { player.history.Clear(); player.hasPos=false; }
        void IngestWeaponFooter(Peer player, byte[] data) {}
        float SampleArrivalTime() { return 1f + positionPacketsIn * 0.05f; }
        void LogPoseAvailability(Peer player, bool available, string source, uint sequence) {}
        static void FeedPlayout(Peer player, byte[] data, Vector3 position, uint sequence, uint tick, float time, bool revision) { player.playoutHistory.Add(sequence); }

        Peer Seat(int slot)
        {
            var player = new Peer { assignedSlot=slot, handle=new PeerHandle { id=slot }, contentVerified=true, participantId=Guid.NewGuid() };
            peers.Add(player.handle, player);
            return player;
        }
        void Publish(EtgMultiplayerPlugin observer)
        {
            BroadcastRoster();
            observer.ApplyRoster(roster);
        }
        uint announcement;
        void Announce(Guid participant, uint binding)
        {
            var packet = new byte[IdentityAnnouncementWire.Size];
            WritePacketHeader(packet, MsgIdentity, 2, Vector3.zero, 1, ProtocolRevision, 0);
            participant.ToByteArray().CopyTo(packet, 8);
            ProjectileWire.WriteUInt32(packet, 24, binding);
            wireSessionId.ToByteArray().CopyTo(packet, 28);
            ProjectileWire.WriteUInt32(packet, 44, sessionEpoch);
            ProjectileWire.WriteUInt32(packet, 48, ++announcement);
            ProjectileWire.WriteUInt32(packet, 52, lastRosterRevision);
            HandleIdentityAnnouncement(packet, manualPeer);
        }
        uint sample;
        void Pose(uint binding, bool batch, bool expected, string label)
        {
            var pose = new byte[PlayerStatePacketSize];
            float position = ++sample;
            WritePacketHeader(pose, MsgPlayerState, 2, new Vector3(position, 4, 0), 0, 0, 2);
            ProjectileWire.WriteUInt32(pose, 24, sample);
            ProjectileWire.WriteUInt32(pose, 28, sample * 50);
            pose[32] = ProtocolRevision;
            long before = positionPacketsIn, rejected = poseDropClientIdentity;
            if (batch)
            {
                var packet = new byte[PlayerPoseBatchWire.Header + PlayerPoseBatchWire.Prefix + pose.Length];
                if (!PlayerPoseBatchWire.TryEncodeBatch(packet, new[] { pose }, new[] { binding }, 1, pose.Length)) throw new Exception("pose batch");
                HandlePlayerPoseBatch(packet, manualPeer);
            }
            else ApplyEnvelopedRemotePose(pose, manualPeer, new WireEnvelope { InnerLength=pose.Length, OriginBindingId=binding });
            Check(expected ? positionPacketsIn == before + 1 && remotePlayers[2].netPos.x == position && remotePlayers[2].poseSourceTick == sample*50
                : positionPacketsIn == before && poseDropClientIdentity == rejected + 1, label + (batch ? " batch" : " single"));
        }

        static int failures, checks;
        static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + label); }
        }
        public static void RunRosterLoading()
        {
            foreach (bool joining in new[] { true, false })
            foreach (float age in new[] { 7.99f, 8f, 29.99f, 30f })
            foreach (bool loading in new[] { true, false })
            {
                string label = (joining ? "join " : "leave ") + age + (loading ? " loading" : " ready");
                var host = new EtgMultiplayerPlugin();
                var observer = new EtgMultiplayerPlugin { wireSessionId=host.wireSessionId, IsClient=true, hosting=false, mySlot=1 };
                observer.peers[observer.manualPeer] = new Peer { handle=observer.manualPeer };
                host.Seat(1);
                Peer slow = host.Seat(2);
                if (!joining) host.Seat(3);
                host.Publish(observer);
                observer.Announce(slow.participantId, 42);
                Peer original = observer.remotePlayers[2];
                Check(observer.RemoteIdentityAdmitted(2, 42, original), label + " initial binding");
                slow.loadedFloor = loading ? 1 : 2;
                slow.lastRx = age;
                host.TickPeerMaintenance(0f);
                bool retained = age < (loading ? 30f : 8f);
                Check(host.peers.ContainsKey(slow.handle) == retained, label + " actual timeout");
                if (joining) { host.Seat(3); host.rosterAnnouncements.AdvanceMembershipRevision(); }
                else host.HandlePeerLeaveRequest(new PeerHandle { id=3 });
                host.Publish(observer);
                byte mask = (byte)((joining ? 11 : 3) | (retained ? 4 : 0));
                Check(host.roster[6] == mask && observer.identityRosterCore.MatchesMask(mask), label + " membership");
                var contradiction = (byte[])host.roster.Clone();
                contradiction[6] ^= 4;
                observer.ApplyRoster(contradiction);
                Check(observer.identityRosterCore.MatchesMask(host.roster[6]), label + " same revision contradiction");
                if (retained)
                {
                    slow.lastRx = 0;
                    slow.loadedFloor = 2;
                    for (int retry=0; retry<20; retry++) host.Publish(observer);
                    Check(observer.identityRosterCore.MatchesMask(mask) && observer.RemoteIdentityAdmitted(2, 42, original)
                        && observer.retiredIdentityBindings[2] == 0, label + " Ready after retries");
                    observer.Pose(42, false, true, label);
                    observer.Pose(42, true, true, label);
                    observer.Pose(43, false, false, label + " foreign");
                    observer.Pose(43, true, false, label + " foreign");
                }
                else
                {
                    Check(observer.retiredIdentityBindings[2] == 42 && !observer.remotePlayers.ContainsKey(2), label + " retired");
                    host.Seat(2).participantId = slow.participantId;
                    host.rosterAnnouncements.AdvanceMembershipRevision();
                    host.Publish(observer);
                    observer.Announce(slow.participantId, 42);
                    observer.Pose(42, false, false, label + " stale");
                    observer.Pose(42, true, false, label + " stale");
                    observer.Announce(slow.participantId, 43);
                    observer.Pose(43, false, true, label + " rebound");
                    observer.Pose(43, true, true, label + " rebound");
                }
            }
            Console.WriteLine("ROSTER_LOADING checks=" + checks + " failures=" + failures);
            if (failures != 0) throw new Exception("roster loading failed");
        }
    }
}
