using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class ChallengeRoomSnapshotPublisher
    {
        internal static void Broadcast<T>(IEtgWorldPacketRoute world, Dictionary<int, T>.ValueCollection groups,
            Func<T, ChallengeRoomWire.GroupRecord> capture, ChallengeSnapshotClockCore clock, Func<int> readMode)
        {
            List<ChallengeRoomWire.GroupRecord> records = new List<ChallengeRoomWire.GroupRecord>();
            foreach (T group in groups)
            {
                ChallengeRoomWire.GroupRecord record = capture(group);
                if (record != null) records.Add(record);
            }
            world.BroadcastWorldPacket(ChallengeRoomWire.WriteSnapshot(clock.NextSnapshot(), (byte)readMode(), records));
        }
    }

    public partial class EtgMultiplayerPlugin
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        : SendCoalesceFlow.IPort, EtgMultiplayer.DatagramReceiveFlow.IPort
#endif
    {
        private readonly ChallengeRoomEventSequenceCore challengeRoomEventSequence = new ChallengeRoomEventSequenceCore();
        private readonly Dictionary<int, uint> challengeWaveSequences = new Dictionary<int, uint>();

        // Cache the two stateless projections; snapshots do not allocate callbacks or box the group enumerator.
        private static readonly Func<ChallengeRoomGroup, ChallengeRoomWire.GroupRecord> captureChallengeGroup = CaptureChallengeGroup;
        private static readonly Func<int> readChallengeMode = CaptureRecoveryChallengeMode;

        private void BroadcastRoomChallengeSnapshot()
        {
            ChallengeRoomSnapshotPublisher.Broadcast(this, challengeRoomGroups.Values, captureChallengeGroup,
                challengeClock, readChallengeMode);
        }

        private static ChallengeRoomWire.GroupRecord CaptureChallengeGroup(ChallengeRoomGroup group)
        {
            if (group.ForceStopped) return null;
            ushort[] modifiers = new ushort[group.Bindings.Count];
            for (int index = 0; index < modifiers.Length; index++) modifiers[index] = group.Bindings[index].CatalogId;
            ChallengeRoomWire.Vector2Record[] boxes = new ChallengeRoomWire.Vector2Record[group.ZonePositions.Length];
            for (int index = 0; index < boxes.Length; index++)
                boxes[index] = new ChallengeRoomWire.Vector2Record(group.ZonePositions[index].x, group.ZonePositions[index].y);
            return new ChallengeRoomWire.GroupRecord
            {
                Room = NetworkRoomKey(group.Room.area.basePosition), Generation = group.Generation,
                Mode = (byte)group.Manager.ChallengeMode, Modifiers = modifiers,
                ZoneProgress = group.ZoneProgress, ZonePositions = boxes, ZoneOccupied = group.ZoneOccupied
            };
        }

        private void HandleRoomChallengePacket(byte[] packet)
        {
            if (packet[5] == ChallengePlaceableWire.Kind)
            {
                HandleRoomChallengePlaceables(packet);
                return;
            }
            if (packet[5] == ChallengeRoomWire.StoneWave)
            {
                int room = BitConverter.ToInt32(packet, 8);
                ChallengeRoomGroup group;
                uint previous;
                uint sequence = BitConverter.ToUInt32(packet, 16);
                if (!challengeRoomGroups.TryGetValue(room, out group)
                    || group.Generation != BitConverter.ToUInt32(packet, 12)
                    || (challengeWaveSequences.TryGetValue(room, out previous) && sequence <= previous)) return;
                ushort catalogId = BitConverter.ToUInt16(packet, 6);
                ChallengeBinding binding = group.Bindings.Find(entry => entry.CatalogId == catalogId
                    && entry.Modifier is FloorShockwaveChallengeModifier);
                if (binding == null) return;
                challengeWaveSequences[room] = sequence;
                Vector2 point = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
                group.Manager.StartCoroutine((IEnumerator)AccessTools.Method(typeof(FloorShockwaveChallengeModifier),
                    "LaunchWave").Invoke(binding.Modifier, new object[] { point }));
                return;
            }
            if (packet[5] != ChallengeRoomWire.Snapshot || !CanCreateEnemyDummies()) return;
            uint snapshot = BitConverter.ToUInt32(packet, 8);
            if (challengeClock.IsStaleSnapshot(snapshot) || !hasLockedFloorDifficulty
                || !DifficultyModesPolicy.ShouldAcceptChallengeSnapshot(activeFloorDifficultyRules.ChallengeMode, packet[7])) return;
            if (packet[7] == (byte)ChallengeModeType.None) challengeClock.AcceptSnapshot(snapshot);
            if (CaptureRecoveryChallengeMode() != packet[7])
            {
                ChallengeManager.ChallengeModeType = (ChallengeModeType)packet[7];
                return;
            }
            ChallengeManager root = packet[7] == (byte)ChallengeModeType.None ? null : ChallengeManager.Instance;
            if (root == null)
            {
                if (packet[7] == 0) ClearNetworkChallengeRooms();
                return;
            }
            List<ChallengeModifier> catalog = RoomChallengeCatalog(root);
            List<ChallengeRoomWire.GroupRecord> records = ChallengeRoomWire.ReadSnapshot(packet);
            Dictionary<int, RoomHandler> rooms = new Dictionary<int, RoomHandler>();
            foreach (ChallengeRoomWire.GroupRecord record in records)
            {
                RoomHandler room = GameManager.Instance.Dungeon.data.rooms.Find(
                    candidate => NetworkRoomKey(candidate.area.basePosition) == record.Room);
                if (room == null || record.Mode != (byte)root.ChallengeMode) return;
                foreach (ushort modifier in record.Modifiers) if (modifier >= catalog.Count) return;
                rooms.Add(record.Room, room);
            }
            challengeClock.AcceptSnapshot(snapshot);
            foreach (ChallengeRoomGroup group in new List<ChallengeRoomGroup>(challengeRoomGroups.Values))
            {
                ChallengeRoomWire.GroupRecord record = records.Find(entry => entry.Room == NetworkRoomKey(group.Room.area.basePosition));
                if (record == null || record.Generation != group.Generation) StopRoomChallengeGroup(group, false);
            }
            foreach (ChallengeRoomWire.GroupRecord record in records)
            {
                ChallengeRoomGroup group;
                if (!challengeRoomGroups.TryGetValue(record.Room, out group))
                {
                    group = CreateRoomChallengeGroup(rooms[record.Room], root, record.Generation);
                    foreach (ushort modifier in record.Modifiers)
                    {
                        ChallengeModifier instance = UnityEngine.Object.Instantiate(catalog[modifier].gameObject)
                            .GetComponent<ChallengeModifier>();
                        BindRoomChallenge(group, instance, catalog[modifier]);
                        group.Manager.ActiveChallenges.Add(instance);
                        if (instance is ZoneControlChallengeModifier) StartBoundRoomChallenge(group.Bindings[group.Bindings.Count - 1]);
                    }
                }
                ApplyRoomChallengeConsumerState(group, record);
            }
        }

        private void HandleClientRoomChallengePacket(byte[] packet, Peer connection)
        {
            Peer player;
            if (!remotePlayers.TryGetValue(connection.assignedSlot, out player)) return;
            RoomHandler room = ResolveRemoteRoom(player);
            if (room == null || NetworkRoomKey(room.area.basePosition) != BitConverter.ToInt32(packet, 8)) return;
            if (packet[5] == ChallengeRoomWire.OwnerProfile)
            {
                AcceptNpcGunslingTarget(BitConverter.ToInt32(packet, 28));
                challengeOwnerProfiles[connection.assignedSlot] = new ChallengeParticipant
                {
                    ReportedGunCount = BitConverter.ToUInt16(packet, 6),
                    ReportedEntryAge = BitConverter.ToSingle(packet, 20), ReportedAt = Time.realtimeSinceStartup
                };
                return;
            }
            if (packet[5] != ChallengeRoomWire.Overheat && packet[5] != ChallengeRoomWire.BlobImpact) return;
            ChallengeRoomGroup group;
            uint previous;
            uint sequence = BitConverter.ToUInt32(packet, 16);
            if (!challengeRoomGroups.TryGetValue(NetworkRoomKey(room.area.basePosition), out group)
                || group.ForceStopped || group.Generation != BitConverter.ToUInt32(packet, 12)
                || (group.OwnerEvents.TryGetValue(connection.assignedSlot, out previous) && sequence <= previous)) return;
            ushort modifier = BitConverter.ToUInt16(packet, 6);
            ChallengeBinding binding = group.Bindings.Find(entry => entry.CatalogId == modifier);
            Vector2 point = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
            if (binding == null || point.GetAbsoluteRoom() != room
                || (packet[5] == ChallengeRoomWire.Overheat && !(binding.Modifier is GunOverheatChallengeModifier))
                || (packet[5] == ChallengeRoomWire.BlobImpact && !(binding.Modifier is BlobulinAmmoChallengeModifier))) return;
            group.OwnerEvents[connection.assignedSlot] = sequence;
            ApplyOwnerRoomChallengeEvent(binding, packet[5], point);
        }

        private void SendOwnerRoomChallengeEvent(ChallengeModifier modifier, PlayerController owner, byte kind, Vector2 point)
        {
            ChallengeBinding binding = challengeModifierBindings[modifier];
            if (!binding.Group.LocalActive || Array.IndexOf(binding.Subscribers, owner) < 0) return;
            if (!IsClient)
            {
                ApplyOwnerRoomChallengeEvent(binding, kind, point);
                return;
            }
            SendWorldPacket(ChallengeRoomWire.WriteEvent(kind, NetworkRoomKey(binding.Group.Room.area.basePosition),
                binding.Group.Generation, challengeClock.NextOwnerEvent(), binding.CatalogId, point.x, point.y), manualPeer);
        }

        private void ApplyOwnerRoomChallengeEvent(ChallengeBinding binding, byte kind, Vector2 point)
        {
            if (kind == ChallengeRoomWire.Overheat)
            {
                GunOverheatChallengeModifier modifier = (GunOverheatChallengeModifier)binding.Modifier;
                DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(modifier.Goop).TimedAddGoopCircle(point, modifier.Radius);
                return;
            }
            BlobulinAmmoChallengeModifier blob = (BlobulinAmmoChallengeModifier)binding.Modifier;
            foreach (ChallengeParticipant participant in binding.Group.Participants)
                if (Vector2.Distance(participant.Position, point) < blob.SafeRadius) return;
            IntVector2 cell = point.ToIntVector2();
            if (GameManager.Instance.Dungeon.data.isFaceWallHigher(cell.x, cell.y)) cell += new IntVector2(0, -2);
            else if (GameManager.Instance.Dungeon.data.isFaceWallLower(cell.x, cell.y)) cell += new IntVector2(0, -1);
            Func<IntVector2, bool> valid = candidate =>
            {
                if (!GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(candidate)) return false;
                CellData data = GameManager.Instance.Dungeon.data[candidate];
                return data != null && data.parentRoom == binding.Group.Room && data.type == CellType.FLOOR
                    && data.IsPassable && !data.isExitCell
                    && binding.Group.Room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            };
            bool found = valid(cell);
            for (int horizontal = -1; !found && horizontal < 2; horizontal++)
                for (int vertical = -1; !found && vertical < 2; vertical++)
                {
                    IntVector2 candidate = cell + new IntVector2(horizontal, vertical);
                    if (valid(candidate)) { cell = candidate; found = true; }
                }
            if (!found)
            {
                IntVector2? nearest = binding.Group.Room.GetNearestAvailableCell(point, IntVector2.One, CellTypes.FLOOR);
                if (nearest.HasValue && valid(nearest.Value)) { cell = nearest.Value; found = true; }
            }
            if (found && binding.BlobCooldown <= 0f)
            {
                binding.BlobCooldown = blob.CooldownBetweenSpawns;
                AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(blob.SpawnTargetGuid), cell, binding.Group.Room, true);
            }
        }

        public static void RoomChallengeStoneWavePostfix(FloorShockwaveChallengeModifier __instance, Vector2 startPoint)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null || Instance.IsClient) return;
            ChallengeBinding binding = Instance.challengeModifierBindings[__instance];
            Instance.BroadcastWorldPacket(ChallengeRoomWire.WriteEvent(ChallengeRoomWire.StoneWave,
                NetworkRoomKey(group.Room.area.basePosition), group.Generation, Instance.challengeRoomEventSequence.NextStoneWave(),
                binding.CatalogId, startPoint.x, startPoint.y));
        }

        public static bool RoomChallengeOverheatReloadPrefix(GunOverheatChallengeModifier __instance,
            PlayerController player, Gun playerGun)
        {
            if (ChallengeGroupFor(__instance) == null) return true;
            if (playerGun.ClipShotsRemaining == 0)
                Instance.SendOwnerRoomChallengeEvent(__instance, player, ChallengeRoomWire.Overheat, player.CenterPosition);
            return false;
        }

        public static bool RoomChallengeForceGoopPrefix(GunOverheatChallengeModifier __instance, PlayerController player)
        {
            if (ChallengeGroupFor(__instance) == null) return true;
            Instance.SendOwnerRoomChallengeEvent(__instance, player, ChallengeRoomWire.Overheat, player.CenterPosition);
            return false;
        }

        public static bool RoomChallengeBlobImpactPrefix(BlobulinAmmoChallengeModifier __instance, Projectile obj)
        {
            if (ChallengeGroupFor(__instance) == null) return true;
            if (obj != null && !obj.HasImpactedEnemy && !obj.HasDiedInAir && obj.Owner is PlayerController)
                Instance.SendOwnerRoomChallengeEvent(__instance, (PlayerController)obj.Owner,
                    ChallengeRoomWire.BlobImpact, obj.specRigidbody.UnitCenter);
            return false;
        }

        public static bool RoomChallengeBlobUpdatePrefix(BlobulinAmmoChallengeModifier __instance)
        {
            return ChallengeGroupFor(__instance) == null;
        }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private readonly EtgMultiplayer.DatagramReceiveFlow receiveFlow = new EtgMultiplayer.DatagramReceiveFlow();
        // BeginPacket receives this by out in the session dispatch bridge.
        private double currentDatagramQueueDelay;

        internal static class ReceiveOpcode
        {
            internal const byte MsgGoopBaselineApplied = EtgMultiplayerPlugin.MsgGoopBaselineApplied;
            internal const byte MsgProjectileSnapshot = EtgMultiplayerPlugin.MsgProjectileSnapshot;
            internal const byte MsgGoopBaselineBegin = EtgMultiplayerPlugin.MsgGoopBaselineBegin;
            internal const byte MsgProjectileRemove = EtgMultiplayerPlugin.MsgProjectileRemove;
            internal const byte MsgEnemyShardBurst = EtgMultiplayerPlugin.MsgEnemyShardBurst;
            internal const byte MsgGoopBaselineEnd = EtgMultiplayerPlugin.MsgGoopBaselineEnd;
            internal const int WorldEnvelopeSize = EtgMultiplayerPlugin.WorldEnvelopeSize;
            internal const byte MsgPlayerShotEnds = EtgMultiplayerPlugin.MsgPlayerShotEnds;
            internal const byte MsgPlayerMeshEnds = EtgMultiplayerPlugin.MsgPlayerMeshEnds;
            internal const byte MsgWorldEnvelope = EtgMultiplayerPlugin.MsgWorldEnvelope;
            internal const byte MsgPlayerState = EtgMultiplayerPlugin.MsgPlayerState;
            internal const byte MsgEnemyRemove = EtgMultiplayerPlugin.MsgEnemyRemove;
            internal const byte MsgGoopRequest = EtgMultiplayerPlugin.MsgGoopRequest;
            internal const byte MsgEnemySpawn = EtgMultiplayerPlugin.MsgEnemySpawn;
            internal const byte MsgEnemyDeath = EtgMultiplayerPlugin.MsgEnemyDeath;
            internal const byte MsgEnemySnap = EtgMultiplayerPlugin.MsgEnemySnap;
            internal const byte MsgRocketEnd = EtgMultiplayerPlugin.MsgRocketEnd;
            internal const byte MsgGoopChunk = EtgMultiplayerPlugin.MsgGoopChunk;
            internal const byte MsgGoopOps = EtgMultiplayerPlugin.MsgGoopOps;
        }

        private long packetsIn { get { return receiveFlow.packetsIn; } }
        private long snapReadFromSocket { get { return receiveFlow.snapReadFromSocket; } }
        private long receiveFatal { get { return receiveFlow.receiveFatal; } }
        private long receiveRejected { get { return receiveFlow.receiveRejected; } }
        private long receivePhys { get { return receiveFlow.receivePhys; } }
        private long receiveStagedFrames { get { return receiveFlow.receiveStagedFrames; } }
        private int receiveStaged { get { return receiveFlow.receiveStaged; } }
        private bool udpClientReceiveLimited { get { return receiveFlow.udpClientReceiveLimited; } }
        private long deferredQueueBytes { get { return receiveFlow.deferredQueueBytes; } }
        private long pumpDeferred { get { return receiveFlow.pumpDeferred; } }
        private long pumpOverflow { get { return receiveFlow.pumpOverflow; } }
        private long pumpHardStop { get { return receiveFlow.pumpHardStop; } }
        private long pumpOverflowBytes { get { return receiveFlow.pumpOverflowBytes; } }
        private long pumpUnattributed { get { return receiveFlow.pumpUnattributed; } }
        private long deferredDrainedPackets { get { return receiveFlow.deferredDrainedPackets; } }
        private long deferredDrainedBytes { get { return receiveFlow.deferredDrainedBytes; } }
        private float slowPacketLogAt { get { return receiveFlow.slowPacketLogAt; } }
        private System.Collections.Generic.List<string> slowHandlerSamples { get { return receiveFlow.slowHandlerSamples; } }
        private EtgMultiplayer.DatagramReceiveFlow.PendingDatagramDelayCore pendingDatagramDelay { get { return receiveFlow.pendingDatagramDelay; } }
        private System.Collections.Generic.Queue<EtgMultiplayer.DatagramReceiveFlow.DeferredDatagram> deferredDatagrams { get { return receiveFlow.deferredDatagrams; } }
        private bool receivePreferDeferred { get { return receiveFlow.receivePreferDeferred; } }
        private long goopChunkBacklogDrops { get { return receiveFlow.goopChunkBacklogDrops; } }
        private long goopChunkPumpDeferred { get { return receiveFlow.goopChunkPumpDeferred; } }
        private long goopChunkReadFromSocket { get { return receiveFlow.goopChunkReadFromSocket; } }
        private long goopChunkHandedToPacket { get { return receiveFlow.goopChunkHandedToPacket; } }
        private long goopChunkPumpLeftover { get { return receiveFlow.goopChunkPumpLeftover; } }
        private long pumpFramesWithLeftover { get { return receiveFlow.pumpFramesWithLeftover; } }
        private int pumpLeftoverPeak { get { return receiveFlow.pumpLeftoverPeak; } }
        private EtgMultiplayer.DatagramReceiveFlow.ReceivePumpBacklogPeakCore receivePumpBacklogPeakCore { get { return receiveFlow.receivePumpBacklogPeakCore; } }
        private long goopBaselineBacklogDrops { get { return receiveFlow.goopBaselineBacklogDrops; } }
        private long goopOpBacklogDrops { get { return receiveFlow.goopOpBacklogDrops; } }

        private const int MaxDatagramsPerFrame = EtgMultiplayer.DatagramReceiveFlow.MaxDatagramsPerFrame;
        private const float ReceiveSoftSeconds = EtgMultiplayer.DatagramReceiveFlow.ReceiveSoftSeconds;
        private const float ReceiveHardSeconds = EtgMultiplayer.DatagramReceiveFlow.ReceiveHardSeconds;
        private const int DeferredQueueCapacity = EtgMultiplayer.DatagramReceiveFlow.DeferredQueueCapacity;
        private const long DeferredQueueByteCapacity = EtgMultiplayer.DatagramReceiveFlow.DeferredQueueByteCapacity;

        ITransport EtgMultiplayer.DatagramReceiveFlow.IPort.Transport { get { return activeTransport; } }
        SteamSocketsTransport EtgMultiplayer.DatagramReceiveFlow.IPort.Sockets { get { return steamSocketsTransport; } }
        UdpTransport EtgMultiplayer.DatagramReceiveFlow.IPort.Udp { get { return udpTransport; } }
        bool EtgMultiplayer.DatagramReceiveFlow.IPort.UsesSteam { get { return UsesSteamTransport; } }
        bool EtgMultiplayer.DatagramReceiveFlow.IPort.UsesUdp { get { return UsesUdpTransport; } }
        bool EtgMultiplayer.DatagramReceiveFlow.IPort.Ready { get { return TransportReady; } }
        bool EtgMultiplayer.DatagramReceiveFlow.IPort.Client { get { return IsClient; } }
        TransportKind EtgMultiplayer.DatagramReceiveFlow.IPort.Kind { get { return activeTransportKind; } }
        bool EtgMultiplayer.DatagramReceiveFlow.IPort.Profiling { get { return profileEnabled; } }
        long EtgMultiplayer.DatagramReceiveFlow.IPort.Ticks { get { return profileClock.ElapsedTicks; } }
        double EtgMultiplayer.DatagramReceiveFlow.IPort.Seconds { get { return profileClock.Elapsed.TotalSeconds; } }
        bool EtgMultiplayer.DatagramReceiveFlow.IPort.IsSteam(PeerHandle peer) { return IsSteamPeerHandle(peer); }
        bool EtgMultiplayer.DatagramReceiveFlow.IPort.Authorized(PeerHandle peer, byte[] data, int offset, int count) { return SteamPeerPacketAuthorized(peer, data, offset, count); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.Unexpected() { NoteUnexpectedSteamPeer(); }
        double EtgMultiplayer.DatagramReceiveFlow.IPort.ProfileSeconds(long ticks) { return ProfileSeconds(ticks); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.HandlePacket(byte[] data, int offset, int count, PeerHandle from) { HandlePacket(data, offset, count, from); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.ProfileDatagram(byte[] data, int offset, int count, long start, long received) { ProfileDatagram(data, offset, count, start, received); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.ObserveHandler(double ms, byte opcode) { receiveLatencyCore.ObserveHandler(ms, opcode); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.ObserveFrame(double ms) { receiveLatencyCore.ObserveFrame(ms); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.PerfFrameItem(double ms) { PerfFrameItem(ms); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.Log(string msg) { LogBoth(msg); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.ProfileKernelPendingBytes(int depth) { ProfileKernelPendingBytes(depth); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.PerfReceiveBytes(int count) { PerfReceiveBytes(count); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.ProfileDeferred() { ProfileDeferred(); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.PerfReceive(double ms) { PerfReceive(ms); }
        void EtgMultiplayer.DatagramReceiveFlow.IPort.NoteOverflow(PeerHandle peer, byte opcode)
        {
            Peer overflowPeer;
            peers.TryGetValue(peer, out overflowPeer);
            NoteUntoleratedDrop(overflowPeer, opcode, "receive-backlog-overflow");
        }

        private enum NativeReadStep { Stop, Unavailable, Rejected, Packet, PacketPastSoft }
        private static double UdpCatchUpSeconds(float frameSeconds)
        { return EtgMultiplayer.DatagramReceiveFlow.UdpCatchUpSeconds(frameSeconds); }
        private float SampleArrivalTime()
        { return receiveFlow.SampleArrivalTime(currentDatagramQueueDelay); }
        private bool AuthorizeReceivedDatagram(ReceivedPacket packet)
        { return receiveFlow.AuthorizeReceivedDatagram(this, packet); }
        private void ClearDeferredDatagrams()
        { receiveFlow.ClearDeferredDatagrams(); }
        private void DropDeferredPacketsFrom(PeerHandle old)
        { receiveFlow.DropDeferredPacketsFrom(old); }
        private static byte InnerTypeOf(byte[] data)
        { return EtgMultiplayer.DatagramReceiveFlow.InnerTypeOf(data); }
        private static byte InnerTypeOf(byte[] data, int offset, int count)
        { return EtgMultiplayer.DatagramReceiveFlow.InnerTypeOf(data, offset, count); }
        private static bool IsBudgetExemptDatagram(byte[] data, int offset, int count)
        { return EtgMultiplayer.DatagramReceiveFlow.IsBudgetExemptDatagram(data, offset, count); }
        private bool SteamInboundStillAuthorized(PeerHandle from, byte[] data, int offset, int count)
        { return receiveFlow.SteamInboundStillAuthorized(this, from, data, offset, count); }
        private long PacketReceivedTicks(ReceivedPacket packet, long fallback)
        { return receiveFlow.PacketReceivedTicks(this, packet, fallback); }
        private void CountReceiveHardStop()
        { receiveFlow.CountReceiveHardStop(this); }
        private void PumpReceive()
        { receiveFlow.PumpReceive(this); }
        private bool DrainDeferredDatagram(ref ReceivedPacket received, ref int attempts)
        { return receiveFlow.DrainDeferredDatagram(this, ref received, ref attempts); }
        private NativeReadStep ReadNativeDatagram(ref ReceivedPacket received, SteamSocketsTransport socketsForReceive,
            double softDeadline, double hardDeadline, ref int attempts, ref int nativeRemaining,
            ref ILanDrainReceive lanDrainOwner, ref bool lanDrained)
        { return (NativeReadStep)receiveFlow.ReadNativeDatagram(this, ref received, socketsForReceive, softDeadline, hardDeadline, ref attempts, ref nativeRemaining, ref lanDrainOwner, ref lanDrained); }
        private bool AccountReceivedDatagram(ReceivedPacket received, out long receivedTicks, out byte innerType)
        { return receiveFlow.AccountReceivedDatagram(this, received, out receivedTicks, out innerType); }
        private bool DeferOrDropDatagram(ref ReceivedPacket received, long receivedTicks, byte innerType, bool pastSoft)
        { return receiveFlow.DeferOrDropDatagram(this, ref received, receivedTicks, innerType, pastSoft); }
        private void HandleImmediateDatagram(ReceivedPacket received, long receivedTicks, byte innerType)
        { receiveFlow.HandleImmediateDatagram(this, received, receivedTicks, innerType); }
        private void FinishReceiveFrame(long pumpStartTicks, SteamSocketsTransport socketsForReceive,
            long socketsReadBefore, ILanDrainReceive lanDrainOwner, bool lanDrained)
        { receiveFlow.FinishReceiveFrame(this, pumpStartTicks, socketsForReceive, socketsReadBefore, lanDrainOwner, lanDrained); }

        private readonly SendCoalesceFlow.State sendFlow = new SendCoalesceFlow.State(MaxPeers);

        // Existing diagnostics and session cleanup refer to these private names.
        private long sendAttempts { get { return sendFlow.sendAttempts; } }
        private long sendErrors { get { return sendFlow.sendErrors; } }
        private long sendNotConnected { get { return sendFlow.sendNotConnected; } }
        private long sendWouldBlock { get { return sendFlow.sendWouldBlock; } }
        private long sendDropped { get { return sendFlow.sendDropped; } }
        private long sendNotAttempted { get { return sendFlow.sendNotAttempted; } }
        private long sendInvalidPackets { get { return sendFlow.sendInvalidPackets; } }
        private long sendUnknownOpcodes { get { return sendFlow.sendUnknownOpcodes; } }
        private long packetsOutDroppedNoTransport { get { return sendFlow.packetsOutDroppedNoTransport; } }
        private long sendBulkPaused { get { return sendFlow.sendBulkPaused; } }
        private long broadcastPeerSends { get { return sendFlow.broadcastPeerSends; } }
        private long broadcastPeerSkips { get { return sendFlow.broadcastPeerSkips; } }
        private long untoleratedDrops { get { return sendFlow.untoleratedDrops; } }
        private long untoleratedDropEscalations { get { return sendFlow.untoleratedDropEscalations; } }
        private StateFrameCoalescer stateCoalescer { get { return sendFlow.stateCoalescer; } }
        private Dictionary<PeerHandle, Peer> pendingTransportRecovery { get { return sendFlow.pendingTransportRecovery; } }

        SendCoalesceFlow.State SendCoalesceFlow.IPort.SendState { get { return sendFlow; } }
        bool SendCoalesceFlow.IPort.LeftNatively { get { return localSessionLeftNatively; } }
        bool SendCoalesceFlow.IPort.Ready { get { return TransportReady; } }
        bool SendCoalesceFlow.IPort.HasTransport { get { return activeTransport != null; } }
        bool SendCoalesceFlow.IPort.IsClient { get { return IsClient; } }
        bool SendCoalesceFlow.IPort.HasManualPeer { get { return HasManualPeer; } }
        PeerHandle SendCoalesceFlow.IPort.ManualPeer { get { return manualPeer; } }
        int SendCoalesceFlow.IPort.PeerCount { get { return peers.Count; } }
        float SendCoalesceFlow.IPort.PeerTimeout { get { return PeerTimeout; } }
        Dictionary<PeerHandle, Peer>.Enumerator SendCoalesceFlow.IPort.GetPeers() { return peers.GetEnumerator(); }
        bool SendCoalesceFlow.IPort.TryGetPeer(PeerHandle handle, out Peer peer) { return peers.TryGetValue(handle, out peer); }
        bool SendCoalesceFlow.IPort.PeerSendable(PeerHandle handle) { return PeerSendable(handle); }
        IReadySendBatch SendCoalesceFlow.IPort.Batch { get { return activeTransport as IReadySendBatch; } }
        bool SendCoalesceFlow.IPort.IsCongested(PeerHandle handle)
        {
            IPeerCongestionProbe probe = activeTransport as IPeerCongestionProbe;
            return probe != null && probe.IsPeerCongested(handle);
        }
        SendResult SendCoalesceFlow.IPort.Send(PeerHandle handle, TransportSendPolicy policy, byte[] buffer, int offset, int count)
        { return activeTransport.TrySend(handle, policy, buffer, offset, count); }
        void SendCoalesceFlow.IPort.StampOfferIfNeeded(byte[] packet)
        { if (packet[4] == MsgHello || packet[4] == MsgSlotAssign) StampSessionOffer(packet); }
        byte SendCoalesceFlow.IPort.InnerType(byte[] packet) { return InnerTypeOf(packet); }
        bool SendCoalesceFlow.IPort.IsEnemySnapshot(byte opcode) { return opcode == MsgEnemySnap; }
        ushort SendCoalesceFlow.IPort.Floor { get { return (ushort)(IsClient ? myFloor : hostFloorCounter); } }
        uint SendCoalesceFlow.IPort.Epoch { get { return sessionEpoch; } }
        Guid SendCoalesceFlow.IPort.SessionId { get { return wireSessionId; } }
        uint SendCoalesceFlow.IPort.OriginBinding() { return LocalOriginBinding(); }
        byte[] SendCoalesceFlow.IPort.WrapWorld(byte[] inner) { return WrapWorldPacket(inner); }
        void SendCoalesceFlow.IPort.EnsureCallbacks() { EnsureCoalesceDelegates(); }
        void SendCoalesceFlow.IPort.CountLeaveBlock() { nativeLeaveSendsBlocked++; }
        void SendCoalesceFlow.IPort.CountPacketOut() { packetsOut++; }
        void SendCoalesceFlow.IPort.TraceSend(Peer peer, byte opcode, byte channel)
        { NotePeerTrace(peer, opcode, channel, true); }
        void SendCoalesceFlow.IPort.ProfileSend(int count) { ProfileSend(count); }
        void SendCoalesceFlow.IPort.RecordStateBackpressure() { enemyReplicaAdmission.RecordStateBackpressure(Time.unscaledTime); }
        void SendCoalesceFlow.IPort.Log(string message) { LogBoth(message); }

        void SendCoalesceFlow.IPort.RetireTransportPeer(PeerHandle handle)
        {
            RemovePeerAndRetire(handle);
            DropDeferredPacketsFrom(handle);
            if (activeTransport != null) activeTransport.Close(handle, DisconnectReason.ProtocolError);
        }
        void SendCoalesceFlow.IPort.RecoverClient(PeerHandle handle, Peer old)
        {
            DiscardConnectionWork(old);
            if (activeTransportKind == TransportKind.Udp)
                SetManualPeer(udpTransport.HandleFor(handle.endpoint));
            if (steamLobby != null) steamLobby.NoteSessionFailure("reliable-overflow");
            connectionState.SetSinceLastRx(PeerTimeout);
            connectionState.SetLinkWithError(LinkState.Connecting, "");
        }
        void SendCoalesceFlow.IPort.HoldOrDropHostSeat(PeerHandle handle, Peer old)
        { if (!TryHoldLobbySeat(handle, old)) DropConnection(handle, old, "reliable-overflow"); }

        private SendResult SendTo(byte[] pkt, PeerHandle to)
        {
            Peer source;
            if (IsClient || !TeamEntryWire.AssociationTransportReady || pkt == null
                || pkt.Length != TeamEntryWire.AssignmentSize + 17 || pkt[4] != MsgSlotAssign
                || !TeamEntryWire.Valid(pkt, ProtocolRevision) || !peers.TryGetValue(to, out source)
                || source == null || !source.handle.Equals(to) || !source.associatedMeshes)
                return TrySendTo(pkt, to);
            Guid wire = ReadParticipantId(pkt, 24);
            uint binding = BitConverter.ToUInt32(pkt, 40), generation = source.connectionGeneration;
            bool exact = wire == wireSessionId && binding == source.originBinding && pkt[5] == source.assignedSlot
                && ReadParticipantId(pkt, 8) == source.participantId;
            SendResult result = TrySendTo(pkt, to);
            Peer current;
            if (exact && (result == SendResult.Sent || result == SendResult.BufferConsumed)
                && peers.TryGetValue(to, out current) && ReferenceEquals(source, current)
                && source.connectionGeneration == generation && source.handle.Equals(to)
                && wire == wireSessionId && binding == source.originBinding)
            {
                source.marker77Wire = wire; source.marker77Binding = binding;
                source.marker77Generation = generation; source.marker77Handle = to;
            }
            return result;
        }
        private SendResult TrySendTo(byte[] pkt, PeerHandle to) { return SendCoalesceFlow.TrySendTo(this, pkt, to); }
        private SendResult? RejectSendTo(byte[] pkt, PeerHandle to, out TransportSendPolicy policy)
        { return SendCoalesceFlow.RejectSendTo(this, pkt, to, out policy); }
        private SendResult CompleteSendTo(byte[] pkt, PeerHandle to, TransportSendPolicy policy, SendResult result)
        { return SendCoalesceFlow.CompleteSendTo(this, pkt, to, policy, result); }
        private TransportSendPolicy TransportPolicyFor(byte[] pkt) { return SendCoalesceFlow.TransportPolicyFor(this, pkt); }
        private ChannelId ChannelIdOf(byte[] pkt) { return SendCoalesceFlow.ChannelIdOf(this, pkt); }
        private void NoteUntoleratedDrop(Peer peer, byte opcode, string where)
        { SendCoalesceFlow.NoteUntoleratedDrop(this, peer, opcode, where); }
        private void ProcessTransportRecovery() { SendCoalesceFlow.ProcessTransportRecovery(this); }
        private void BroadcastPacket(byte[] pkt) { SendCoalesceFlow.BroadcastPacket(this, pkt); }
        private void SubmitReadySends(IReadySendBatch batch, SteamSocketSend[] sends, int count, bool continueSkipped)
        { SendCoalesceFlow.SubmitReadySends(this, batch, sends, count, continueSkipped); }

        private bool TryCoalesceWorldBroadcast(byte[] inner) { return SendCoalesceFlow.TryCoalesceWorldBroadcast(this, inner); }
        private bool TryCoalesceWorldSend(byte[] inner, PeerHandle target) { return SendCoalesceFlow.TryCoalesceWorldSend(this, inner, target); }
        private void FlushStateCoalescer() { SendCoalesceFlow.FlushStateCoalescer(this); }
        private void EnsureCoalesceDelegates()
        {
            if (sendFlow.cachedCoalesceSingleSend == null)
                sendFlow.cachedCoalesceSingleSend = SendCoalescedSliceTo;
            if (sendFlow.cachedCoalesceBatchComplete == null)
                sendFlow.cachedCoalesceBatchComplete = CompleteCoalescedBatchItem;
        }
        private SendResult SendCoalescedSliceTo(PeerHandle to, TransportSendPolicy policy, byte[] buffer, int offset, int count)
        { return SendCoalesceFlow.SendCoalescedSliceTo(this, to, policy, buffer, offset, count); }
        private void CompleteCoalescedBatchItem(PeerHandle to, TransportSendPolicy policy, byte[] buffer, int count, SendResult result)
        { SendCoalesceFlow.CompleteCoalescedBatchItem(this, to, policy, buffer, count, result); }
        private SendResult CompleteCoalescedSliceSend(byte[] pkt, int offset, int count, PeerHandle to, TransportSendPolicy policy, SendResult result)
        { return SendCoalesceFlow.CompleteCoalescedSliceSend(this, pkt, offset, count, to, policy, result); }
#endif
    }
}
