using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 25f; }
    public class GameObject { }
    public static class Object { public static void Destroy(GameObject value) { } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
}

public static class Exploder
{
    public static void DoRadialKnockback(Vector2 position, float force, float radius)
    { throw new InvalidOperationException("Revival is outside this fixture."); }
}

namespace EtgMultiplayer
{
    internal enum CoopRevivalKind { Ordinary, HeroSacrifice, Chest, ChestImmediate, Boss }
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255, LifePhaseAlive = 0, LifeReasonRecovered = 7;
        private PlayerVitals localVitals = new PlayerVitals();
        private Vector2 localDownAnchor;
        private float localGhostSpeed;
        private byte mySlot = 1;
        private object manualPeer;
        private bool IsClient = true;
        private static string localText = "";
        private static string SelfEquipText() { return localText; }
        private readonly List<byte[]> reports = new List<byte[]>();
        private readonly List<byte[]> snapshots = new List<byte[]>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private uint vitalsRevision, receivedVitalsRevision;
        private bool hasReceivedVitals;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void SendWorldPacket(byte[] packet, object target) { reports.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { snapshots.Add(packet); return true; }
        private void EmitReports()
        {
#if BASELINE
            EmitReportTick();
#else
            int ticks = (VitalsEquipmentWire.PageCount(localText) + VitalsPagesPerTick - 1) / VitalsPagesPerTick;
            for (int tick = 0; tick < ticks; tick++) EmitReportTick();
#endif
        }
        private sealed class PlayerVitals
        {
            public uint sequence = 4;
            public byte flags, curse, statusBits;
            public float health = 3f, maximum = 3f, armor, lastPacket;
            public double damageTaken, armorLost;
            public int deaths;
            public Vector2 hitboxOffset, hitboxSize = new Vector2(1f, 1f);
            public string equipText = "";
#if !BASELINE
            public VitalsEquipmentWire.EncodedText encodedEquipment;
            public uint equipmentRevision;
            public VitalsEquipmentWire.Page equipmentPage;
            public bool equipmentComplete;
#endif
        }
#if BASELINE
        private void AcceptVitalsReport(int slot, byte[] packet) { throw new InvalidOperationException(); }
#endif
#if !BASELINE
        private const byte RecoveryKindNpcHost = 4;
        private const ushort NpcHostJournalFormat = 2;
        private sealed class RecoveryInventory { public readonly List<int> items = new List<int>(); }
        private static List<int> RecoveryInventoryItems(RecoveryInventory inventory) { return inventory.items; }
        private static void RequireRecovery(bool condition, string message)
        { if (!condition) throw new InvalidDataException(message); }
        private readonly Dictionary<int, VitalsEquipmentWire.Assembly> vitalsEquipment =
            new Dictionary<int, VitalsEquipmentWire.Assembly>();
        private int vitalsReportPage, vitalsSnapshotPage;
        private void EmitSnapshotCycle()
        {
            int pages = playerVitals.Values.Max(value => VitalsEquipmentWire.PageCount(value.equipText));
            for (int tick = 0; tick < (pages + VitalsPagesPerTick - 1) / VitalsPagesPerTick; tick++) BroadcastPlayerVitals();
        }
        private sealed class RoomLedgerShare
        {
            public string room;
            public ulong? wireRoom;
            public double damage, bossDamage;
            public int kills, bosses;
        }
        private sealed class PlayerRunStats
        {
            public byte character;
            public uint revision;
            public VitalsEquipmentWire.EncodedText encodedEquipment;
            public uint equipmentRevision;
            public double damageDealt, damageTaken;
            public int slot, kills, deaths, revives, bosses;
            public float participation;
            public Guid participantId;
            public bool departed, retired;
            public string cardItemsText = "", cardResources = "";
            public readonly List<int> cardItems = new List<int>();
            public readonly List<RoomLedgerShare> rooms = new List<RoomLedgerShare>();
        }
        private sealed class CoopLife
        {
            public int deaths;
            public uint lifeRevision;
            public byte phase;
            public CoopRevivalKind revival;
        }
        private sealed class Peer
        {
            public int assignedSlot;
            public Guid participantId, incarnationId;
            public uint originBinding;
        }
        private sealed class OriginBindingTable
        {
            private uint next;
            public uint Bind(Guid identity, Guid incarnation) { return ++next; }
        }
        private sealed class StatsTable { public void Remove(int slot) { } }
        private sealed class PickupOutcome
        {
            public readonly HashSet<Guid> beneficiaries = new HashSet<Guid>();
            public readonly HashSet<Guid> acknowledged = new HashSet<Guid>();
        }
        private sealed class ChallengeRoomGroup
        {
            public readonly Dictionary<int, object> OwnerEvents = new Dictionary<int, object>();
        }
        private sealed class RescueChannel { public int target; }
        private const byte LifeReasonRescuerLost = 6;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, object> playerItemPoofSeen = new Dictionary<int, object>();
        private readonly Dictionary<int, object> kickableKickAudioSeen = new Dictionary<int, object>();
        private readonly Dictionary<int, object> challengeOwnerProfiles = new Dictionary<int, object>();
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups = new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, object> ghostIdentity = new Dictionary<int, object>();
        private int localRescueTarget = -1;
        // Seat release/removal runs in full. The heart dispenser and the following
        // presentation systems have no state in this inventory fixture; their cleanup is not tested.
        private readonly HashSet<int> coopSignals = new HashSet<int>(); // No HUD signals in the inventory fixture.
        private void ResetHeartStorageSlot(byte slot) { }
        private void ClearPlayerCigaretteSlot(int slot) { }
        private void ClearPlayerDownwellAfterImageSlot(int slot) { }
        private void ClearPlayerBurnBurstSlot(int slot) { }
        private void ClearPlayerCosmicSlot(int slot) { }
        private void ClearPlayerBattleStandardSlot(int slot) { }
        private void ClearPlayerRageFaceSlot(int slot) { }
        private void ClearPlayerJetpackSlot(int slot) { }
        private void ClearGunLightSlot(int slot) { }
        private void ClearTalkingGunSlot(int slot) { }
        private void ClearBlackHolePresentationSlot(int slot) { }
        private void ClearInstantSingleVisualSlot(int slot) { }
        private void ClearCompanionPetSlot(int slot) { }
        private void RemoveBelloParticipant(int slot) { }
        private void RemoveDoctorParticipant(int slot) { }
        private void RetireRemoteIdentity(int slot, Peer peer) { }
        private void ClearGhostShots(int slot) { }
        private void ReleaseGhostCorpse(int slot) { }
        private void ReleaseMinimapMarker(int slot) { }
        private void CancelRescueChannel(int slot, byte reason) { rescueChannels.Remove(slot); }
        private void RemoveRemoteTarget(int slot) { }
        private void RetirePlayerShotPeer(Peer peer) { }
        private void ReleasePresentation(int slot) { }
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private readonly StatsTable statsTable = new StatsTable();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Guid> statsSlotOwners = new Dictionary<int, Guid>();
        private readonly Dictionary<Guid, uint> statsLastSentRevision = new Dictionary<Guid, uint>();
        private readonly Dictionary<int, byte> curseBySlot = new Dictionary<int, byte>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, uint> rescueSequences = new Dictionary<int, uint>();
        private readonly Dictionary<int, uint> finalReadyVitals = new Dictionary<int, uint>();
        private readonly Dictionary<Peer, object> hitHistories = new Dictionary<Peer, object>();
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private long peerSeatsReleased;
        private void ReleaseSteamParticipant(Guid identity) { }
        private void InvalidatePingSlot(int slot) { }
        private void LogBoth(string message) { }
        private int heroSacrificeSlot = -1, hostFloorCounter = 1;
        private float coopLifeSendTimer, statsTimer, vitalsBroadcastTimer;
        private bool settlementFinalized;
        private uint statsRevision, settlementRevision = 7;
        private Guid settlementId = Guid.NewGuid();
        private byte[] finalSettlementPacket = new byte[] { 99 };
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        private readonly List<RoomLedgerShare> statsShareScratch = new List<RoomLedgerShare>();
        private bool hasReceivedStats, statsRetiredDirty;
        private uint receivedStatsRevision;
        private long runStatsPacketsReceived, runStatsPacketsAfterFinal, statsSnapshotsReceived,
            statsRecordsApplied, statsRetiredRecordsApplied, statsApplyAttempts, statsApplyNull,
            statsInheritanceBlocked, statsIdentitiesApplied, statsApplyStale, statsDepartureFlagUpdates,
            statsRecordsStale, statsRetainedRecords;
        private string statsApplyLast;
        private readonly CoopLife life = new CoopLife();
        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] bytes = new byte[16];
            Array.Copy(packet, offset, bytes, 0, 16);
            return new Guid(bytes);
        }
        private byte[] StatsPacket(uint revision, params PlayerRunStats[] records)
        {
            byte[] packet = new byte[12 + records.Length * StatsRecordSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgRunStats;
            packet[6] = (byte)records.Length;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(revision), 0, packet, 8, 4);
            for (int index = 0; index < records.Length; index++)
                WriteRunStatsNetworkRecord(packet, 12 + index * StatsRecordSize, records[index].slot, records[index]);
            return packet;
        }
        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats))
                runStats[slot] = stats = new PlayerRunStats { slot = slot };
            return stats;
        }
        private readonly Dictionary<int, HashSet<int>> personalSlotSeenPickups = new Dictionary<int, HashSet<int>>();
        // Boss-room tracking and passive reconciliation belong to the mastery fixture, not this one.
        partial void ObserveBossFlawlessVitals(int slot, PlayerVitals previous, PlayerVitals incoming);
        private void NotePlayerCurse(int slot, byte curse) { }
        private void NotePlayerMeters(int slot, byte meters) { }
        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? anchor, float speed) { }
        private CoopLife GetCoopLife(int slot) { return life; }
        private bool TryCoopPosition(int slot, out Vector2 position)
        { throw new InvalidOperationException("Revival is outside this fixture."); }
        private void CommitCoopRevival(int slot, int deaths, int source, int floor, CoopRevivalKind kind)
        { throw new InvalidOperationException("Revival is outside this fixture."); }
        private void ApplyHeroSacrificePause() { throw new InvalidOperationException(); }
        private void BroadcastCoopLife() { throw new InvalidOperationException(); }
        private bool LifeIsDown(byte phase) { throw new InvalidOperationException(); }
        private void SetLifePhase(CoopLife value, byte phase, byte reason) { throw new InvalidOperationException(); }
#endif
        private static int checks;
        private static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            checks++;
        }
#if !BASELINE
        private static int[] equipmentIds;
        private static CompatPickupWireMap installedMap;
        private readonly CompatPickupWireMap pickupWireMap = installedMap;
        private static int[] InventoryIds(int count, int start)
        {
            return equipmentIds.Skip((start - 100) % (equipmentIds.Length - count + 1)).Take(count).ToArray();
        }
#endif
        private static string Inventory(int count, int start)
        {
#if BASELINE
            var ids = Enumerable.Range(start, count);
#else
            var ids = InventoryIds(count, start);
#endif
            return string.Join(",", ids.Select(value => value.ToString(CultureInfo.InvariantCulture)).ToArray());
        }
        public static int RunInventoryCases(string[] args)
        {
            try
            {
#if !BASELINE
                string slots = args[0];
                for (int id = 100; id < slots.Length; id++)
                {
                    if (slots[id] == '-') continue;
                    PickupObject item = slots[id] == 'G' ? (PickupObject)new Gun() : slots[id] == 'A' ? (PickupObject)new PlayerItem() : new PassiveItem();
                    item.PickupObjectId = id;
                    PickupObjectDatabase.Items.Add(id, item);
                }
                equipmentIds = PickupObjectDatabase.Items.Keys.OrderBy(id => id).ToArray();
                Check(equipmentIds.Length >= 416, "416 distinct installed three-digit equipment IDs available");
                installedMap = InstalledPickupFixture.Build(PickupObjectDatabase.Items.Values.ToArray());
#endif
                string longText = Inventory(80, 100);
                var sender = new EtgMultiplayerPlugin();
                localText = longText;
                sender.EmitReports();
#if BASELINE
                string result = ReadVitalsRecord(sender.reports[0], 8).equipText;
                Check(result == longText, "long inventory survives report and snapshot unchanged");
#else
                var host = new EtgMultiplayerPlugin { IsClient = false };
                foreach (byte[] packet in sender.reports.AsEnumerable().Reverse()) host.AcceptVitalsReport(1, packet);
                host.EmitSnapshotCycle();
                var client = new EtgMultiplayerPlugin();
                foreach (byte[] packet in host.snapshots.AsEnumerable().Reverse()) client.HandleVitalsSnapshot(packet);
                Check(host.playerVitals[1].equipText == longText && client.playerVitals[1].equipText == longText
                    && host.runStats[1].cardItems.Count == 80, "long inventory survives report and snapshot unchanged");
                Check(!host.runStats[1].cardItems.Contains(equipmentIds[79] / 10) && host.runStats[1].cardItems.Last() == equipmentIds[79],
                    "split final ID never becomes a different item");
                Check(host.personalSlotSeenPickups[1].SetEquals(InventoryIds(80, 100)),
                    "host records exactly the assembled inventory IDs for the reporting slot");
                Check(sender.reports.All(packet => packet.Length == 20 + VitalsRecordSize && packet.Length + 36 <= 1200)
                    && host.snapshots.All(packet => packet.Length + 36 <= 1200), "all report and snapshot datagrams fit");
                var paced = new EtgMultiplayerPlugin();
                paced.EmitReportTick();
                Check(paced.reports.Count == 2, "long inventory sends at most two report pages per tick");
                int before = host.snapshots.Count;
                host.BroadcastPlayerVitals();
                Check(host.snapshots.Count - before == 2, "long inventory sends at most two snapshot packets per tick");
                var missing = new EtgMultiplayerPlugin { IsClient = false };
                foreach (byte[] packet in sender.reports.Where(packet => BitConverter.ToInt32(packet,
                    8 + VitalsCoreSize + 8) != 0)) missing.AcceptVitalsReport(1, packet);
                Check(missing.playerVitals[1].equipText == "" && missing.playerVitals[1].health == 3f,
                    "missing page holds equipment while life counters advance");
                missing.AcceptVitalsReport(1, sender.reports[0]);
                Check(missing.playerVitals[1].equipText == longText, "retransmitted missing page completes inventory");
                foreach (int count in new[] { 0, 1, 9, 12, 24, 25, 416 })
                {
                    sender = new EtgMultiplayerPlugin();
                    localText = Inventory(count, 100);
                    sender.EmitReports();
                    host = new EtgMultiplayerPlugin { IsClient = false };
                    foreach (byte[] packet in sender.reports) host.AcceptVitalsReport(1, packet);
                    Check(host.playerVitals[1].equipText == localText, "inventory count " + count);
                }
                host = new EtgMultiplayerPlugin { IsClient = false };
                for (byte slot = 0; slot < 4; slot++)
                {
                    sender = new EtgMultiplayerPlugin { mySlot = slot };
                    localText = Inventory(40 + slot, 100 + slot * 100);
                    sender.EmitReports();
                    foreach (byte[] packet in sender.reports.AsEnumerable().Reverse()) host.AcceptVitalsReport(slot, packet);
                }
                host.EmitSnapshotCycle();
                client = new EtgMultiplayerPlugin();
                foreach (byte[] packet in host.snapshots.AsEnumerable().Reverse()) client.HandleVitalsSnapshot(packet);
                for (int slot = 0; slot < 4; slot++)
                    Check(client.playerVitals[slot].equipText == Inventory(40 + slot, 100 + slot * 100),
                        "four-slot inventory ownership " + slot);
                Check(host.snapshots.All(packet => packet.Length + 36 <= 1200), "four-slot snapshot datagrams fit");
                sender = new EtgMultiplayerPlugin();
                localText = longText;
                sender.EmitReports();
                byte[][] old = sender.reports.ToArray();
                sender.reports.Clear();
                localText = Inventory(80, 600);
                sender.EmitReports();
                host = new EtgMultiplayerPlugin { IsClient = false };
                host.AcceptVitalsReport(1, old[0]);
                foreach (byte[] packet in sender.reports) host.AcceptVitalsReport(1, packet);
                foreach (byte[] packet in old) host.AcceptVitalsReport(1, packet);
                Check(host.playerVitals[1].equipText == localText, "old equipment revision cannot contaminate a newer list");
                var seat = new Peer { assignedSlot = 1, participantId = Guid.NewGuid() };
                host.ReleaseDepartedSeat(seat, "fixture");
                Check(!host.vitalsEquipment.ContainsKey(1) && !host.playerVitals.ContainsKey(1),
                    "actual seat release removes its equipment assembly and life snapshot");
                foreach (byte[] packet in old) host.AcceptVitalsReport(1, packet);
                Check(host.playerVitals[1].equipText == longText, "reused slot accepts fresh participant revision");
                sender.reports.Clear();
                localText = Inventory(80, 700);
                sender.EmitReports();
                foreach (byte[] packet in sender.reports) host.AcceptVitalsReport(1, packet);
                Check(BitConverter.ToUInt32(sender.reports[0], 8 + VitalsCoreSize) > 1,
                    "pre-restart equipment assembly uses a higher process revision");
                host.EmitSnapshotCycle();
                var mirror = new EtgMultiplayerPlugin();
                foreach (byte[] packet in host.snapshots) mirror.HandleVitalsSnapshot(packet);
                uint previousEquipment = host.playerVitals[1].equipmentRevision;
                var previousLife = host.playerVitals[1];
                host.BindPeerOrigin(seat);
                Check(!host.vitalsEquipment.ContainsKey(1) && ReferenceEquals(previousLife, host.playerVitals[1]),
                    "actual origin rebind removes assembly while retaining life and damage state");
                var restarted = new EtgMultiplayerPlugin();
                localText = Inventory(80, 800);
                restarted.EmitReports();
                Check(BitConverter.ToUInt32(restarted.reports[0], 8 + VitalsCoreSize) == 1,
                    "restarted process begins at equipment revision one");
                foreach (byte[] packet in restarted.reports) host.AcceptVitalsReport(1, packet);
                Check(host.playerVitals[1].equipText == localText
                    && host.playerVitals[1].equipmentRevision > previousEquipment,
                    "origin rebind admits new process list without lowering broadcast equipment revision");
                var assembled = host.vitalsEquipment[1];
                host.BindPeerOrigin(seat);
                Check(ReferenceEquals(assembled, host.vitalsEquipment[1]),
                    "existing origin binding does not reset a healthy equipment assembly");
                host.snapshots.Clear();
                host.EmitSnapshotCycle();
                foreach (byte[] packet in host.snapshots) mirror.HandleVitalsSnapshot(packet);
                Check(mirror.playerVitals[1].equipText == localText,
                    "existing downstream client receives complete inventory after another process restarts");
                var otherLife = new PlayerVitals();
                var otherAssembly = new VitalsEquipmentWire.Assembly();
                mirror.playerVitals[2] = otherLife;
                mirror.vitalsEquipment[2] = otherAssembly;
                mirror.RemoveRemotePlayer(1);
                Check(!mirror.playerVitals.ContainsKey(1) && !mirror.vitalsEquipment.ContainsKey(1)
                    && ReferenceEquals(mirror.playerVitals[2], otherLife)
                    && ReferenceEquals(mirror.vitalsEquipment[2], otherAssembly),
                    "actual client removal clears only the departed slot life and equipment state");
                var replacementHost = new EtgMultiplayerPlugin {
                    IsClient = false, vitalsRevision = mirror.receivedVitalsRevision + 1
                };
                string replacementText = Inventory(80, 900);
                replacementHost.playerVitals[1] = new PlayerVitals {
                    sequence = 1, equipText = replacementText, equipmentRevision = 1
                };
                replacementHost.EmitSnapshotCycle();
                foreach (byte[] packet in replacementHost.snapshots.AsEnumerable().Reverse()) mirror.HandleVitalsSnapshot(packet);
                Check(mirror.playerVitals[1].equipText == replacementText && mirror.playerVitals[1].equipmentRevision == 1
                    && mirror.playerVitals[1].sequence == 1,
                    "remaining client accepts a replacement participant starting at equipment revision one");
                previousLife = host.playerVitals[1];
                assembled = host.vitalsEquipment[1];
                host.RemoveRemotePlayer(1);
                Check(ReferenceEquals(previousLife, host.playerVitals[1]) && ReferenceEquals(assembled, host.vitalsEquipment[1]),
                    "host visual removal retains the authoritative cumulative life and equipment state");
                for (int advance = 0; advance <= 1; advance++)
                {
                    sender = new EtgMultiplayerPlugin();
                    host = new EtgMultiplayerPlugin { IsClient = false };
                    client = new EtgMultiplayerPlugin();
                    localText = longText;
                    sender.EmitReports();
                    foreach (byte[] packet in sender.reports) host.AcceptVitalsReport(1, packet);
                    host.EmitSnapshotCycle();
                    foreach (byte[] packet in host.snapshots) client.HandleVitalsSnapshot(packet);
                    uint occupiedRevision = host.playerVitals[1].equipmentRevision;
                    sender.reports.Clear();
                    localText = "";
                    sender.localVitals.sequence += (uint)advance;
                    sender.EmitReports();
                    foreach (byte[] packet in sender.reports) host.AcceptVitalsReport(1, packet);
                    host.snapshots.Clear();
                    host.EmitSnapshotCycle();
                    foreach (byte[] packet in host.snapshots) client.HandleVitalsSnapshot(packet);
                    Check(host.playerVitals[1].equipText == "" && host.runStats[1].cardItemsText == ""
                        && host.runStats[1].cardItems.Count == 0 && client.playerVitals[1].equipText == ""
                        && host.playerVitals[1].equipmentRevision > occupiedRevision,
                        "complete empty inventory clears host statistics and client mirror with life advance " + advance);
                }
                sender = new EtgMultiplayerPlugin();
                host = new EtgMultiplayerPlugin { IsClient = false };
                localText = longText;
                sender.EmitReports();
                foreach (byte[] packet in sender.reports) host.AcceptVitalsReport(1, packet);
                uint knownEquipment = host.playerVitals[1].equipmentRevision;
                var unavailable = new EtgMultiplayerPlugin();
                unavailable.localVitals.sequence = 5;
                unavailable.localVitals.health = 2f;
                unavailable.localVitals.damageTaken = 1d;
                localText = null;
                unavailable.EmitReports();
                foreach (byte[] packet in unavailable.reports) host.AcceptVitalsReport(1, packet);
                Check(BitConverter.ToUInt32(unavailable.reports[0], 8 + VitalsCoreSize) == 0
                    && host.playerVitals[1].equipText == longText && host.runStats[1].cardItems.Count == 80
                    && host.playerVitals[1].equipmentRevision == knownEquipment
                    && host.playerVitals[1].health == 2f && host.runStats[1].damageTaken == 1d,
                    "unavailable equipment acquisition retains known inventory while life and damage advance");
                byte[] legacy = new byte[VitalsRecordSize];
                WriteVitalsRecord(legacy, 0, 1, new PlayerVitals { equipText = "100,101,102" });
                Check(ReadVitalsRecord(legacy, 0).equipText == "100,101,102", "disk record retains legacy text semantics");
                var inventory = new RecoveryInventory();
                inventory.items.AddRange(InventoryIds(80, 100));
                foreach (byte kind in new byte[] { 1, 2 })
                {
                    byte[] oldFile = PackRecoveryFile(kind, legacy);
                    Array.Copy(BitConverter.GetBytes((ushort)(kind == 1 ? 16 : 17)), 0, oldFile, 4, 2);
                    byte[] oldPayload = UnpackRecoveryFile(kind, oldFile);
                    Check(oldPayload != null && ReadVitalsRecord(oldPayload, 0).equipText == "100,101,102",
                        "old recovery file header and legacy record remain readable " + kind);
                    using (var stream = new MemoryStream(oldPayload, false))
                    using (var reader = new BinaryReader(stream))
                    {
                        stream.Position = stream.Length;
                        Check(ReadRecoveryEquipmentText(reader, inventory) == longText,
                            "old recovery inventory supplies all items without a new extension " + kind);
                    }
                    byte[] extended;
                    using (var stream = new MemoryStream())
                    using (var writer = new BinaryWriter(stream))
                    {
                        writer.Write(legacy);
                        writer.Write(longText);
                        extended = PackRecoveryFile(kind, stream.ToArray());
                    }
                    using (var stream = new MemoryStream(UnpackRecoveryFile(kind, extended), false))
                    using (var reader = new BinaryReader(stream))
                    {
                        stream.Position = VitalsRecordSize;
                        Check(ReadRecoveryEquipmentText(reader, inventory) == longText,
                            "new recovery extension retains complete long inventory " + kind);
                    }
                }
                byte[] core = new byte[108];
                core[96] = 91;
                WriteVitalsCoreRecord(core, 40, 1, new PlayerVitals { equipText = longText });
                Check(ReadVitalsCoreRecord(core, 40) != null && core[96] == 91,
                    "recovery handshake keeps its 56-byte core and tail");
                var identity = Guid.NewGuid();
                var stats = new PlayerRunStats { participantId = identity, slot = 1, revision = 4, cardItemsText = longText };
                ApplyCardItemsText(stats, longText);
                byte[] record = new byte[StatsRecordSize];
                WriteRunStatsCard(record, StatsCardOffset, stats);
                var decoded = ReadRunStatsRecord(record, 0);
                Check(decoded.cardItems.Count == 24 && decoded.cardItems[23] == equipmentIds[23]
                    && decoded.cardItemsText.Split(',').All(part => longText.Split(',').Contains(part)),
                    "bounded legacy card never creates a cut ID");
                var pages = new List<byte[]>();
                sender.SendStatsEquipment(stats, Guid.Empty, stats.equipmentRevision, pages.Add);
                client = new EtgMultiplayerPlugin();
                client.runStats[1] = new PlayerRunStats {
                    participantId = identity, slot = 1, revision = 4, equipmentRevision = stats.equipmentRevision
                };
                foreach (byte[] packet in pages.AsEnumerable().Reverse()) client.HandleStatsEquipment(packet);
                Check(client.runStats[1].cardItemsText == longText && client.runStats[1].cardItems.Count == 80,
                    "stats consumer receives all items beyond the fixed icon slots");
                Check(pages.All(packet => packet.Length == 12 + StatsRecordSize && packet.Length + 36 <= 1200),
                    "stats equipment pages fit existing message framing and budget");
                Check(pages.Count <= 2, "statistics publication has a two-page per-participant limit");
                var largeStats = new PlayerRunStats { participantId = Guid.NewGuid(), slot = 2, revision = 1 };
                ApplyCardItemsText(largeStats, Inventory(416, 100));
                var receiver = new EtgMultiplayerPlugin();
                receiver.runStats[2] = new PlayerRunStats {
                    participantId = largeStats.participantId, slot = 2, equipmentRevision = largeStats.equipmentRevision
                };
                for (int tick = 0; tick < 8; tick++)
                {
                    largeStats.revision++;
                    pages.Clear();
                    sender.SendStatsEquipment(largeStats, Guid.Empty, largeStats.equipmentRevision, pages.Add);
                    Check(pages.Count <= 2, "large stats batch is bounded " + tick);
                    foreach (byte[] packet in pages) receiver.HandleStatsEquipment(packet);
                }
                Check(receiver.runStats[2].cardItems.Count == 416,
                    "changing damage revisions do not starve inventory pagination");
                byte[] networkRecord = new byte[StatsRecordSize];
                sender.WriteRunStatsNetworkRecord(networkRecord, 0, 2, largeStats);
                var pendingStats = ReadRunStatsNetworkRecord(networkRecord, 0);
                receiver.PreservePendingStatsEquipment(pendingStats);
                Check(pendingStats.cardItems.Count == 416 && pendingStats.equipmentRevision == largeStats.equipmentRevision,
                    "core statistics bind the complete equipment revision");
                ApplyCardItemsText(stats, "");
                stats.revision++;
                client.HandleRunStats(sender.StatsPacket(20, stats));
                Check(client.runStats[1].cardItems.Count == 80,
                    "empty equipment header alone retains the previous complete statistics list");
                pages.Clear();
                sender.SendStatsEquipment(stats, Guid.Empty, stats.equipmentRevision, pages.Add);
                foreach (byte[] packet in pages) client.HandleRunStats(packet);
                Check(client.runStats[1].cardItemsText == "" && client.runStats[1].cardItems.Count == 0
                    && client.participantHistory[identity].cardItems.Count == 0,
                    "complete empty statistics page clears both active and history consumers");
                ApplyCardItemsText(stats, longText);
                stats.revision++;
                var retiredIdentity = Guid.NewGuid();
                var retiring = new PlayerRunStats {
                    participantId = retiredIdentity, slot = 1, revision = 4, damageDealt = 12d, bosses = 1
                };
                retiring.rooms.Add(new RoomLedgerShare { room = "fixture", damage = 12d, bossDamage = 8d, kills = 2, bosses = 1 });
                ApplyCardItemsText(retiring, longText);
                var retirementClients = new[] {
                    new EtgMultiplayerPlugin(), new EtgMultiplayerPlugin(),
                    new EtgMultiplayerPlugin(), new EtgMultiplayerPlugin()
                };
                pages.Clear();
                sender.SendStatsEquipment(retiring, Guid.Empty, retiring.equipmentRevision, pages.Add);
                foreach (var retirementClient in retirementClients)
                {
                    retirementClient.HandleRunStats(sender.StatsPacket(30, retiring));
                    foreach (byte[] packet in pages) retirementClient.HandleRunStats(packet);
                }
                string retiredText = Inventory(80, 600);
                ApplyCardItemsText(retiring, retiredText);
                retiring.revision++;
                retiring.damageDealt = 15d;
                var cloned = CloneRunStats(retiring);
                Check(cloned.revision == retiring.revision && cloned.equipmentRevision == retiring.equipmentRevision
                    && cloned.cardItemsText == retiredText && cloned.cardItems.Count == 80 && cloned.bosses == 1
                    && !ReferenceEquals(cloned.cardItems, retiring.cardItems) && !ReferenceEquals(cloned.rooms[0], retiring.rooms[0])
                    && cloned.rooms[0].bossDamage == 8d,
                    "actual statistics clone preserves numeric and equipment revisions with the complete frozen list");
                sender.RetireParticipantStats(1, retiring);
                var retired = sender.participantHistory[retiredIdentity];
                Check(retired.retired && retired.departed && retired.revision == 5
                    && retired.equipmentRevision == retiring.equipmentRevision && retired.cardItems.Count == 80,
                    "actual retirement keeps the last equipment header revision");
                var newOccupant = new PlayerRunStats { participantId = Guid.NewGuid(), slot = 1, revision = 1 };
                foreach (var retirementClient in retirementClients.Take(2))
                    retirementClient.HandleRunStats(sender.StatsPacket(31, newOccupant));
                pages.Clear();
                sender.SendStatsEquipment(retired, Guid.Empty, retired.equipmentRevision, pages.Add);
                foreach (byte[] packet in pages) retirementClients[0].HandleRunStats(packet);
                Check(retirementClients[0].participantHistory[retiredIdentity].cardItemsText == longText,
                    "retired equipment pages wait for the matching final statistics header");
                retirementClients[0].HandleRunStats(sender.StatsPacket(31, retired));
                retirementClients[1].HandleRunStats(sender.StatsPacket(31, retired));
                foreach (byte[] packet in pages.Skip(1)) retirementClients[1].HandleRunStats(packet);
                Check(retirementClients[1].participantHistory[retiredIdentity].cardItemsText == longText,
                    "retired final header retains the previous full list while one equipment page is missing");
                retirementClients[1].HandleRunStats(pages[0]);
                foreach (var retirementClient in retirementClients.Take(2))
                    Check(retirementClient.participantHistory[retiredIdentity].revision == 5
                        && retirementClient.participantHistory[retiredIdentity].equipmentRevision == retired.equipmentRevision
                        && retirementClient.participantHistory[retiredIdentity].cardItemsText == retiredText
                        && retirementClient.participantHistory[retiredIdentity].cardItems.Count == 80
                        && retirementClient.participantHistory[retiredIdentity].retired
                        && retirementClient.runStats[1].participantId == newOccupant.participantId
                        && retirementClient.runStats[1].cardItems.Count == 0,
                        "retired final equipment completes in either arrival order without entering the reused slot");
                for (int order = 0; order < 2; order++)
                {
                    var reverseClient = retirementClients[2 + order];
                    reverseClient.HandleRunStats(sender.StatsPacket(31, retired));
                    if (order == 0)
                        foreach (byte[] packet in pages) reverseClient.HandleRunStats(packet);
                    reverseClient.HandleRunStats(sender.StatsPacket(31, newOccupant));
                    var retained = reverseClient.participantHistory[retiredIdentity];
                    Check(retained.revision == 5 && retained.equipmentRevision == retired.equipmentRevision
                        && retained.damageDealt == 15d && retained.retired && retained.departed
                        && retained.cardItemsText == (order == 0 ? retiredText : longText)
                        && reverseClient.runStats[1].participantId == newOccupant.participantId,
                        "retired final header preceding the new occupant never rolls history back, page order " + order);
                    foreach (byte[] packet in pages) reverseClient.HandleRunStats(packet);
                    Check(reverseClient.participantHistory[retiredIdentity].revision == 5
                        && reverseClient.participantHistory[retiredIdentity].equipmentRevision == retired.equipmentRevision
                        && reverseClient.participantHistory[retiredIdentity].cardItemsText == retiredText
                        && reverseClient.participantHistory[retiredIdentity].cardItems.Count == 80
                        && reverseClient.runStats[1].cardItems.Count == 0,
                        "retired complete inventory survives replacement with pages before or after the new occupant " + order);
                }
                var batchClient = new EtgMultiplayerPlugin();
                var firstRow = new PlayerRunStats { participantId = Guid.NewGuid(), slot = 1, revision = 4, damageTaken = 2d };
                var secondRow = new PlayerRunStats { participantId = Guid.NewGuid(), slot = 2, revision = 7, damageTaken = 5d };
                byte[] firstPacket = sender.StatsPacket(40, firstRow);
                byte[] secondPacket = sender.StatsPacket(40, secondRow);
                batchClient.HandleRunStats(firstPacket);
                batchClient.HandleRunStats(secondPacket);
                Check(batchClient.runStats.Count == 2 && batchClient.runStats[1].damageTaken == 2d
                    && batchClient.runStats[2].damageTaken == 5d,
                    "different incremental packets from the same global statistics revision both merge");
                var acceptedSecond = batchClient.runStats[2];
                batchClient.HandleRunStats(secondPacket);
                Check(ReferenceEquals(acceptedSecond, batchClient.runStats[2]) && batchClient.runStats[2].damageTaken == 5d,
                    "duplicate same-batch row neither replaces nor accumulates statistics");
                firstRow.revision = 5;
                firstRow.damageTaken = 3d;
                batchClient.HandleRunStats(sender.StatsPacket(40, firstRow));
                Check(batchClient.runStats[1].revision == 5 && batchClient.runStats[1].damageTaken == 3d,
                    "same global revision accepts a newer per-row statistics revision");
                secondRow.revision = 8;
                secondRow.damageTaken = 99d;
                batchClient.HandleRunStats(sender.StatsPacket(39, secondRow));
                Check(ReferenceEquals(acceptedSecond, batchClient.runStats[2]) && batchClient.receivedStatsRevision == 40,
                    "older global statistics packet remains rejected even when its row revision is newer");
                secondRow.revision = 6;
                batchClient.HandleRunStats(sender.StatsPacket(41, secondRow));
                Check(ReferenceEquals(acceptedSecond, batchClient.runStats[2]) && batchClient.receivedStatsRevision == 41
                    && batchClient.runStats[2].damageTaken == 5d,
                    "newer global statistics packet still rejects an older per-row revision");
                Guid frozen = Guid.NewGuid();
                pages.Clear();
                sender.SendStatsEquipment(stats, frozen, 7, pages.Add);
                client = new EtgMultiplayerPlugin();
                foreach (byte[] packet in pages.Skip(1)) client.HandleStatsEquipment(packet);
                Check(!client.ApplySettlementEquipment(frozen, 7, 1, stats), "settlement cannot acknowledge missing inventory pages");
                client.HandleStatsEquipment(pages[0]);
                var frozenStats = new PlayerRunStats { participantId = identity };
                Check(client.ApplySettlementEquipment(frozen, 7, 1, frozenStats)
                    && frozenStats.cardItemsText == longText && frozenStats.cardItems.Count == 80,
                    "frozen settlement preserves complete long inventory");
                Check(!client.ApplySettlementEquipment(Guid.NewGuid(), 7, 1, frozenStats)
                    && !client.ApplySettlementEquipment(frozen, 8, 1, frozenStats),
                    "settlement correction identities and revisions cannot mix");
                sender.settlementStats[1] = stats;
                pages.Clear();
                sender.SendSettlementWithEquipment(pages.Add);
                Check(ReferenceEquals(pages.Last(), sender.finalSettlementPacket) && pages.Count > 1,
                    "settlement publication sends equipment before its final table");
                sender.settlementStats[2] = largeStats;
                var peers = new[] { new EtgMultiplayerPlugin(), new EtgMultiplayerPlugin(), new EtgMultiplayerPlugin() };
                for (int tick = 0; tick < 8; tick++)
                {
                    pages.Clear();
                    sender.SendSettlementWithEquipment(pages.Add);
                    foreach (var peer in peers)
                        foreach (byte[] packet in pages.Take(pages.Count - 1)) peer.HandleStatsEquipment(packet);
                }
                foreach (var peer in peers)
                {
                    var received = new PlayerRunStats { participantId = largeStats.participantId };
                    Check(peer.ApplySettlementEquipment(sender.settlementId, sender.settlementRevision, 2, received)
                        && received.cardItems.Count == 416, "all settlement recipients receive every long-inventory page");
                }
                Check(StatsCardItemsSize == 48 && StatsCardItemsTextBytes == 36 && StatsRecordSize == 268,
                    "legacy statistics record width stays unchanged");
#endif
                Console.WriteLine("PASS VITALS_INVENTORY checks=" + checks);
                return 0;
            }
            catch (Exception error)
            {
                Console.WriteLine("FAIL: " + error.Message);
                return 1;
            }
        }
    }
}

public static class VitalsInventoryTests
{
    public static int Main(string[] args) { return EtgMultiplayer.EtgMultiplayerPlugin.RunInventoryCases(args); }
}
