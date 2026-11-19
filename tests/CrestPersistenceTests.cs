using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using UnityEngine;

public static class SaveManager { public enum SaveSlot { A, B, C, D } }
public class GameStats { }
public partial class GameManager { public bool IsLoadingLevel; }
public partial class PlayerController
{
    public Transform transform = new Transform();
    public int DeathsThisRun;
    public void WarpToPoint(Vector2 position, bool first, bool second) { }
}
namespace UnityEngine
{
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
}
namespace Dungeonator
{
    public enum CellType { FLOOR }
    public class Cell { public CellType type; }
    public partial class DungeonData
    {
        public bool CheckInBoundsAndValid(int first, int second) { return true; }
        public Cell this[int first, int second] { get { return new Cell(); } }
    }
}
namespace EtgMultiplayer
{
    public static class SteamJoinTargets { public static bool IsSteamPeerAddress(string value) { return false; } }
    public enum NpcRewardEvidence { None, Returned, Uncertain }
    public enum NpcDebitEvidence { Prepared, Removed }
    public enum NpcTradeLocalPayment { Executing, Uncertain }
    public enum NpcTradeLocalClaim { None, Prepared }
    public sealed class NpcTradePayment { public NpcTradeLocalPayment local; }
    public sealed class NpcTrade
    {
        public Guid host, branch, participant, id;
        public uint epoch;
        public int floor, pickupId;
        public NpcTradeLocalClaim localClaim;
        public List<NpcTradePayment> payments = new List<NpcTradePayment>();
    }
    public static class NpcTradeCodec
    {
        public static List<NpcTrade> DecodeOptional(byte[] bytes) { return new List<NpcTrade>(); }
        public static byte[] Encode(List<NpcTrade> trades)
        {
            if (trades.Count != 0) throw new InvalidOperationException("NPC trades are outside the Crest continuation fixture.");
            return new byte[0];
        }
        public static void ValidateOwner(byte[] bytes, Guid owner, uint epoch, int floor) { }
        public static void ValidateSuccessor(List<NpcTrade> before, List<NpcTrade> after) { }
        public static bool Same(byte[] first, byte[] second)
        { return Convert.ToBase64String(first) == Convert.ToBase64String(second); }
        public static void WriteJournal(BinaryWriter writer, byte[] bytes) { writer.Write(bytes.Length); writer.Write(bytes); }
        public static byte[] ReadJournal(BinaryReader reader) { return reader.ReadBytes(reader.ReadInt32()); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3, MaxRecoveryBytes = 1024 * 1024, MaxCheckpointPlayerBytes = 256 * 1024;
        private const int VitalsRecordSize = 8, WorldEnvelopeSize = 24, PickupSpawnLength = 45;
        private const byte MsgWorldEnvelope = 1, MsgPickupDrop = 2;
        private sealed class PlayerVitals { public int deaths; }
        private sealed class NpcContribution
        {
            public Guid id, participant, operation;
            public uint epoch, originEpoch;
            public int floor, service, rewardId, requestedId;
            public Vector2 position;
            public RecoveryEquipment equipment, rewardEquipment;
            public NpcRewardEvidence rewardEvidence;
            public NpcDebitEvidence debit;
        }
        private sealed class NpcJailRecovery { }
        private sealed class NpcOxProgress { }
        private sealed class GunSoulRecovery { public uint personalSequence; }
        private sealed class NpcGunslingTask { }
        private sealed class NpcWinchesterGame { }
        private sealed class NpcShopPersonal { }
        private sealed class NpcShopRecovery { public NpcShopPersonal personal; }
        private static class NpcOxSourceWire { public static bool Valid(NpcOxProgress value) { return true; } }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool ParseConnectTarget(string value, int port, out IPEndPoint endpoint)
        { endpoint = new IPEndPoint(IPAddress.Loopback, port); return value == "127.0.0.1"; }
        private static bool IsCompletePacket(byte[] packet) { return true; }
        private static Guid ReadParticipantId(byte[] packet, int index) { return Guid.Empty; }
        private static PickupState ReadPickupMessage(byte[] packet, out int id, out Vector2 position)
        { id = 1; position = Vector2.zero; return new PickupState(); }
        private static void WriteVitalsRecord(byte[] bytes, int offset, byte slot, PlayerVitals value) { bytes[offset] = slot; }
        private static PlayerVitals ReadVitalsRecord(byte[] bytes, int offset) { return new PlayerVitals(); }
        private static void ValidateNpcContributionJournal(ClientRecoveryJournal journal) { }
        private static void ValidateNpcContributionInventory(List<NpcContribution> records, Guid owner, RecoveryInventory inventory) { }
        private static bool SameNpcEquipment(RecoveryEquipment first, RecoveryEquipment second) { return true; }
        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> values) { writer.Write(0); }
        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader)
        { reader.ReadInt32(); return new List<NpcContribution>(); }
        private static void WriteNpcJailRecovery(BinaryWriter writer, NpcJailRecovery value) { writer.Write(false); }
        private static NpcJailRecovery ReadNpcJailRecovery(BinaryReader reader) { reader.ReadBoolean(); return null; }
        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> values) { writer.Write(0); }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory)
        { reader.ReadInt32(); return new List<NpcGunslingTask>(); }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress value) { writer.Write(false); }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader) { reader.ReadBoolean(); return null; }
        private static void WriteGunSoulRecovery(BinaryWriter writer, GunSoulRecovery value) { writer.Write(false); }
        private static GunSoulRecovery ReadGunSoulRecovery(BinaryReader reader) { reader.ReadBoolean(); return null; }
        private static void WriteNpcShopRecovery(BinaryWriter writer, NpcShopRecovery value) { writer.Write(false); }
        private static NpcShopRecovery ReadNpcShopRecovery(BinaryReader reader) { reader.ReadBoolean(); return null; }
        private static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> values) { writer.Write(0); }
        private static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader, RecoveryInventory inventory)
        { reader.ReadInt32(); return new List<NpcWinchesterGame>(); }
        private static void WriteNpcShopPersonal(BinaryWriter writer, NpcShopPersonal value) { writer.Write(false); }
        private static NpcShopPersonal ReadNpcShopPersonal(BinaryReader reader) { reader.ReadBoolean(); return null; }
        private static void WriteCheckpointStats(BinaryWriter writer, GameStats value) { writer.Write(0); }
        private static GameStats ReadCheckpointStats(BinaryReader reader) { reader.ReadInt32(); return new GameStats(); }
        private static byte[] EncodeRecoveryInventory(RecoveryInventory inventory)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(inventory.passives.Count);
                foreach (var item in inventory.passives) writer.Write(item.state.pickupId);
                return stream.ToArray();
            }
        }
        private static RecoveryInventory DecodeRecoveryInventory(byte[] bytes)
        {
            var result = new RecoveryInventory();
            using (var reader = new BinaryReader(new MemoryStream(bytes)))
            {
                int count = reader.ReadInt32();
                for (int index = 0; index < count; index++)
                    result.passives.Add(new RecoveryEquipment { state = new PickupState { pickupId = reader.ReadInt32() } });
            }
            return result;
        }

        private string recoveryDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N"));
        private Guid branch = Guid.NewGuid(), npcTradeLoadedBranch;
        private uint npcTradeLoadedEpoch;
        private int npcTradeGeneration, nextPickupNetId;
        private bool npcTradeHostInventoryMismatch, npcTradeLoading, npcTradeWriting;
        private bool settlementPending, settlementFinalized, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private List<NpcContribution> npcContributions = new List<NpcContribution>();
        private List<NpcTrade> npcTrades = new List<NpcTrade>();
        private HashSet<Guid> npcTradeRecoveredClaims = new HashSet<Guid>();
        private Guid CurrentBranchId() { return branch; }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory) { return npcContributions; }
        private void RestoreNpcContributionRecords(List<NpcContribution> records) { npcContributions = records; }
        private void ValidateNpcTradeAssets(NpcTrade trade) { }
        partial void CaptureNpcHostTransactions(NpcHostJournal journal) { }
        private string lastError;
        private void ReportNpcInteractionError(Exception error) { lastError = error.Message; }
        private static byte[] ReadRecoveryFile(string path, byte kind) { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
        private static void WriteRecoveryFile(string path, byte kind, byte[] bytes)
        {
            if (!Instance.saveAvailable) throw new IOException("fixture disk failure");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path + ".tmp", bytes);
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
            if (kind == RecoveryKindNpcHost)
                foreach (var frame in DecodeNpcHostJournal(bytes).crest.transactions)
                    if (frame.command == CrestOfferingCommand.Commit) { Instance.commitWrites++; break; }
        }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? worlds[1].participantId : participantId; }
        private ClientRecoveryJournal MakeClientJournal()
        {
            var journal = new ClientRecoveryJournal { identity = participantId, host = ParticipantForSlot(0), slot = mySlot,
                epoch = sessionEpoch, floor = myFloor, nextDrop = 1, address = "127.0.0.1", vitals = new PlayerVitals(),
                incomeBranch = branch, gunSoulWorldSequence = 7 };
            journal.inventory = CaptureCrestRecoveryInventory(game.PrimaryPlayer, out journal.crest);
            return journal;
        }
        private bool PersistClientRecovery()
        {
            persistAttempts++;
            if (!saveAvailable || clientJournalRestoreActive || (failPostdebit && game.PrimaryPlayer.removals > 0)) return false;
            var journal = MakeClientJournal();
            WriteRecoveryFile(Path.Combine(recoveryDirectory, "client.bin"), 2, EncodeClientJournal(journal));
            using (var stream = new MemoryStream())
            {
                WriteCrestRecovery(new BinaryWriter(stream), journal.crest);
                savedCrest = stream.ToArray();
            }
            savedInventory = new List<PassiveItem>(game.PrimaryPlayer.passiveItems);
            return true;
        }

        private sealed class PendingDrop { }
        private sealed class WalletApplication { public Guid PendingBaselineId; }
        private sealed class ClientJournalRestore
        {
            public ClientRecoveryJournal journal, snapshot;
            public PlayerController player;
            public bool completed, failed, started, positionPending;
            public int floor;
            public Vector2 positionBeforeRoomReplay;
            public object contributions, trades;
            public WalletApplication wallet = new WalletApplication(), walletAfter = new WalletApplication();
            public PlayerVitals vitals = new PlayerVitals();
            public Dictionary<int, PendingDrop> drops = new Dictionary<int, PendingDrop>();
        }
        private const int ClientJournalRestoreCapacity = 8;
        private readonly Dictionary<PlayerController, ClientJournalRestore> clientJournalRestores = new Dictionary<PlayerController, ClientJournalRestore>();
        private bool clientRecoveryInventoryPrepared, incomeBaselineInstalled, incomeWalletRestored;
        private object clientInventoryPreparation;
        private Guid incomeBaselineId, incomeBranchAuthority;
        private int nextDropId, nativeRestoreMode;
        private uint nextHitSequence, gunSoulWorldOnlineStartSequence;
        private PlayerVitals localVitals;
        private ClientJournalRestore pendingTeleporterJournalPosition;
        private HashSet<int> completedPickupGrants = new HashSet<int>();
        private Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private bool failAfterInventory;
        private bool failPostdebit;
        private int inventoryInstalls, persistAttempts;
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal, PlayerController player)
        { return new ClientJournalRestore { journal = journal, snapshot = DecodeClientJournal(EncodeClientJournal(journal)), player = player, floor = myFloor }; }
        private void PrepareClientJournalCommit(ClientJournalRestore restore) { }
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { return true; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { return false; }
        private void RenewClientJournalRestore(ClientJournalRestore restore, ClientRecoveryJournal journal, PlayerController player) { }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal, PlayerController player) { }
        private void RequireRecoveryManagedInputs(ClientJournalRestore restore)
        { if (failAfterInventory) throw new InvalidDataException("fixture later recovery phase failure"); }
        private void ApplyRecoveryInventory(PlayerController player, RecoveryInventory inventory, GunSoulRecovery gunSoul)
        {
            inventoryInstalls++;
            if (nativeRestoreMode == 1) throw new InvalidDataException("fixture before native replacement");
            player.passiveItems.Clear();
            foreach (var item in inventory.passives)
                player.passiveItems.Add(item.state.pickupId == 305 ? new CathedralCrestItem() : new PassiveItem { PickupObjectId = item.state.pickupId });
            if (nativeRestoreMode == 2) throw new InvalidDataException("fixture after native replacement");
        }
        private void RestoreNpcShopPersonal(PlayerController player, NpcShopPersonal personal) { }
        private void StageClientRecoveryDrops(ClientJournalRestore restore) { }
        private void RestoreGunSoulRecoveryAppearance(PlayerController player, GunSoulRecovery value) { }
        private void RestoreNpcShopRecovery(ClientJournalRestore restore) { }
        private void RestoreNpcOxItems(ClientJournalRestore restore) { }
        private void RestoreNpcJailRecovery(ClientJournalRestore restore) { }
        private void RestoreNpcOxSources(ClientJournalRestore restore) { }
        private void RestoreGunSoulPersonalSequence(uint sequence) { }
        private void QueueGunSoulRecoveryWorld(GunSoulRecovery value, int floor, PlayerController player) { }
        private void InstallNpcContributionRecords(object records) { }
        private void InstallLocalNpcTrades(object trades) { }
        private void InstallRecoveryWallet(WalletApplication first, WalletApplication second) { }
        private void RestoreNpcGunslingTasks(ClientJournalRestore restore) { }
        private void RestoreNpcWinchesterGames(ClientJournalRestore restore) { }
        private void CleanupNpcWinchesterRestore(ClientJournalRestore restore) { }
        private void CleanupNpcGunslingRestore(ClientJournalRestore restore) { }
        private void CleanupClientRecoveryStage(ClientJournalRestore restore) { }
        private void LogBoth(string text) { }

        private static bool Invalid(Action action)
        { try { action(); return false; } catch (InvalidDataException) { return true; } }
        private static CrestOfferingFrame SavedCommit(EtgMultiplayerPlugin owner, Guid token)
        {
            var frame = new CrestOfferingFrame { command = CrestOfferingCommand.Commit, operation = Guid.NewGuid(),
                requester = owner.participantId, token = token, epoch = owner.sessionEpoch, floor = 1,
                door = 123, request = 1, slot = owner.mySlot };
            frame.offerings.Add(owner.participantId, token);
            return frame;
        }
        private static void CarrierRoundTrips()
        {
            var team = Setup(true, true);
            var client = team[1]; client.Activate();
            var journal = client.MakeClientJournal();
            Guid token = client.CurrentCrestToken();
            var frame = SavedCommit(client, token);
            journal.floor = 2;
            journal.crest.transactions.Add(frame);
            var decoded = DecodeClientJournal(EncodeClientJournal(journal));
            Check(decoded != null && decoded.crest != null && decoded.crest.items.ContainsKey(token)
                && decoded.crest.transactions[0].floor == 1, "client carrier retains exact token and cross-floor commit");
            var hostJournal = new NpcHostJournal { host = client.participantId, branch = client.branch,
                epoch = 1, floor = 2, inventory = journal.inventory, crest = journal.crest, records = new List<NpcContribution>() };
            var hostRead = DecodeNpcHostJournal(EncodeNpcHostJournal(hostJournal));
            Check(hostRead.crest != null && hostRead.crest.items.ContainsKey(token) && hostRead.crest.transactions.Count == 1,
                "host carrier retains exact token and cross-floor commit");
            var lost = DecodeNpcHostJournal(EncodeNpcHostJournal(hostJournal)); lost.crest = null;
            Check(Invalid(delegate { ValidateNpcHostSuccessor(hostJournal, lost); }), "host successor cannot discard committed crest outcome");
            var checkpoint = new CheckpointPlayer { identity = client.participantId, slot = 1,
                inventory = journal.inventory, crest = journal.crest, vitals = new PlayerVitals(), sessionStats = new GameStats(), savedStats = new GameStats() };
            var checkpointRead = DecodeCheckpointPlayer(EncodeCheckpointPlayer(checkpoint));
            Check(checkpointRead != null && checkpointRead.crest != null && checkpointRead.crest.items.ContainsKey(token)
                && checkpointRead.crest.transactions.Count == 1, "checkpoint carrier retains exact token and cross-floor commit");
            journal.crest = null; journal.gunSoulWorldSequence = null;
            decoded = DecodeClientJournal(EncodeClientJournal(journal));
            Check(decoded != null && decoded.crest == null && !decoded.gunSoulWorldSequence.HasValue,
                "legacy client has no invented token or world watermark");
            journal.gunSoulWorldSequence = 9;
            Check(DecodeClientJournal(EncodeClientJournal(journal)).gunSoulWorldSequence == 9, "legacy watermark remains distinguishable");
            hostJournal.crest = null; checkpoint.crest = null;
            Check(DecodeNpcHostJournal(EncodeNpcHostJournal(hostJournal)).crest == null
                && DecodeCheckpointPlayer(EncodeCheckpointPlayer(checkpoint)).crest == null, "legacy host and checkpoint tails stay optional");
            journal.crest = hostRead.crest; journal.gunSoulWorldSequence = null;
            Check(Invalid(delegate { EncodeClientJournal(journal); }), "client does not synthesize preceding watermark");
            journal.gunSoulWorldSequence = 9;
            journal.crest.items[token] = 1;
            Check(Invalid(delegate { EncodeClientJournal(journal); }), "carrier rejects out-of-inventory binding");
            journal.crest.items[token] = 0; journal.inventory.passives[0].state.pickupId = 99;
            Check(Invalid(delegate { EncodeClientJournal(journal); }), "carrier rejects non-crest binding");
            journal.inventory.passives[0].state.pickupId = 305;
            journal.crest.transactions[0].epoch++;
            Check(Invalid(delegate { EncodeClientJournal(journal); }), "carrier rejects foreign epoch");
            journal.crest.transactions[0].epoch--; journal.crest.transactions[0].offerings.Clear();
            Check(Invalid(delegate { EncodeClientJournal(journal); }), "carrier rejects foreign owner");
            journal.crest.transactions[0].offerings.Add(client.participantId, token);
            byte[] bytes = EncodeClientJournal(journal);
            Array.Resize(ref bytes, bytes.Length - 1);
            Check(DecodeClientJournal(bytes) == null, "client carrier rejects truncated crest transaction");
            hostJournal.crest = journal.crest;
            bytes = EncodeNpcHostJournal(hostJournal); Array.Resize(ref bytes, bytes.Length - 1);
            bool truncated = false;
            try { DecodeNpcHostJournal(bytes); } catch (InvalidDataException) { truncated = true; }
            catch (EndOfStreamException) { truncated = true; }
            Check(truncated, "host carrier rejects truncated crest transaction");
            checkpoint.crest = journal.crest;
            bytes = EncodeCheckpointPlayer(checkpoint); Array.Resize(ref bytes, bytes.Length - 1);
            Check(DecodeCheckpointPlayer(bytes) == null, "checkpoint carrier rejects truncated crest transaction");
        }

        private static void AtomicBindingsAndCommitRestore()
        {
            var team = Setup(false, true); var client = team[1]; client.Activate();
            Guid original = client.CurrentCrestToken();
            var originalItem = client.game.PrimaryPlayer.passiveItems[0];
            var broken = new CrestRecoverySnapshot(); broken.items.Add(Guid.NewGuid(), 0); broken.items.Add(Guid.NewGuid(), 9);
            Check(Invalid(delegate { client.RestoreCrestRecovery(broken, client.game.PrimaryPlayer); })
                && client.crestOfferingItems.Count == 1 && ReferenceEquals(client.crestOfferingItems[original], originalItem),
                "failed binding validation installs no partial token map");
            inventoryCaptureCallback = delegate { client.game.PrimaryPlayer.passiveItems.Clear(); client.GiveCrest(); };
            Check(Invalid(delegate { CrestRecoverySnapshot ignored; client.CaptureCrestRecoveryInventory(client.game.PrimaryPlayer, out ignored); }),
                "capture rejects native callback replacing exact crest");
            inventoryCaptureCallback = null;

            for (int mode = 0; mode < 4; mode++)
            {
                team = Setup(false, true); client = team[1]; client.Activate();
                var journal = client.MakeClientJournal();
                Guid token = client.CurrentCrestToken();
                var previous = client.game.PrimaryPlayer.passiveItems[0];
                client.nativeRestoreMode = mode <= 2 ? mode : 0;
                client.failAfterInventory = mode == 3;
                bool failed = Invalid(delegate { client.RestoreClientJournalTransaction(journal); });
                Check(failed == (mode != 0) && !client.clientJournalRestoreActive, "restore failure status " + mode);
                if (mode == 0)
                    Check(client.crestOfferingItems.ContainsKey(token)
                        && ReferenceEquals(client.crestOfferingItems[token], client.game.PrimaryPlayer.passiveItems[0])
                        && !ReferenceEquals(previous, client.crestOfferingItems[token]), "client restore installs exact saved binding");
                if (mode == 1)
                    Check(ReferenceEquals(client.crestOfferingItems[token], previous), "failure before native mutation keeps original binding");
                if (mode == 2)
                    Check(client.crestOfferingItems.Count == 0, "failed native replacement removes dead old bindings");
                if (mode == 3)
                    Check(ReferenceEquals(client.crestOfferingItems[token], client.game.PrimaryPlayer.passiveItems[0]),
                        "later failure retains binding to surviving installed inventory");
            }
            team = Setup(false, true); client = team[1]; client.Activate();
            var prepared = client.MakeClientJournal();
            client.ApplyRecoveryInventory(client.game.PrimaryPlayer, prepared.inventory, null);
            client.RestoreCrestRecovery(prepared.crest, client.game.PrimaryPlayer);
            client.game.PrimaryPlayer.passiveItems.Insert(0, new PassiveItem { PickupObjectId = 99 });
            client.clientRecoveryInventoryPrepared = true;
            client.RestoreClientJournalTransaction(prepared);
            Check(client.inventoryInstalls == 1 && client.crestOfferingItems[client.CurrentCrestToken()] is CathedralCrestItem,
                "preinstalled inventory is not rebound after floor callback changes indices");
            var committed = SavedCommit(client, client.CurrentCrestToken());
            client.clientJournalRestoreActive = true;
            client.HandleCrestOfferingPacket(CrestOfferingWire.Build(committed), team[0].handle);
            Check(client.game.PrimaryPlayer.removals == 0, "commit waits while inventory transaction remains active");
            client.clientJournalRestoreActive = false; client.Tick(); Pump();
            Check(client.game.PrimaryPlayer.removals == 1, "deferred commit applies after restore transaction exits");

            client.Activate();
            var checkpoint = new CheckpointPlayer { identity = client.participantId, slot = 1,
                inventory = CaptureRecoveryInventory(client.game.PrimaryPlayer), crest = client.CaptureCrestRecovery(client.game.PrimaryPlayer),
                vitals = new PlayerVitals(), sessionStats = new GameStats(), savedStats = new GameStats() };
            checkpoint = DecodeCheckpointPlayer(EncodeCheckpointPlayer(checkpoint));
            client.sessionEpoch = 2;
            client.RestoreCrestRecovery(checkpoint.crest, client.game.PrimaryPlayer);
            Check(client.crestOfferings[committed.operation].frame.epoch == 2
                && client.crestOfferings[committed.operation].frame.floor == 1,
                "runtime restore adopts current epoch while preserving operation and source floor");
        }

        private static void HostReadAndCrossFloorReplay()
        {
            var team = Setup(true, true, true);
            team[1].Confirm(); Pump(); team[0].Tick(); Pump();
            var host = team[0]; host.Activate();
            string path = host.NpcHostJournalPath(host.participantId, host.branch, host.sessionEpoch);
            var saved = DecodeNpcHostJournal(ReadRecoveryFile(path, RecoveryKindNpcHost));
            Check(saved.crest != null && saved.crest.transactions.Count == 1 && saved.inventory.passives.Count == 0,
                "host writes committed result and debited inventory through actual journal writer");
            Guid operation = saved.crest.transactions[0].operation;
            host.crestOfferings.Clear(); host.crestOfferingItems.Clear(); host.npcTradeLoadedBranch = Guid.Empty;
            host.hostFloorCounter = 2;
            var replacement = host.GiveCrest();
            Check(host.EnsureNpcHostTransactions() && host.crestOfferings.ContainsKey(operation)
                && host.crestOfferings[operation].committed && host.crestOfferingItems.Count == 0,
                "host restart loads durable commit without rebinding inventory");
            host.Tick(); Pump();
            Check(host.game.PrimaryPlayer.passiveItems.Contains(replacement), "journal replay does not bind current replacement");

            var client = team[2]; client.Activate();
            var journal = DecodeClientJournal(File.ReadAllBytes(Path.Combine(client.recoveryDirectory, "client.bin")));
            client.crestOfferings.Clear(); client.crestOfferingItems.Clear();
            client.game.PrimaryPlayer = new PlayerController(); client.game.AllPlayers = new[] { client.game.PrimaryPlayer };
            client.myFloor = 2;
            client.RestoreClientJournalTransaction(journal);
            var later = client.GiveCrest();
            client.Tick(); Pump();
            Check(client.game.PrimaryPlayer.passiveItems.Contains(later) && client.game.PrimaryPlayer.removals == 0,
                "nonrequester postdebit journal never consumes replacement after reconnect and floor change");

            team = Setup(false, true, true);
            team[1].Confirm(); Pump(); team[0].Tick();
            Sent requesterPrepare = network.Dequeue(), otherPrepare = network.Dequeue();
            team[1].Activate(); team[1].HandleCrestOfferingPacket(requesterPrepare.packet, team[0].handle);
            team[2].Activate(); team[2].HandleCrestOfferingPacket(otherPrepare.packet, team[0].handle);
            var pending = DecodeClientJournal(File.ReadAllBytes(Path.Combine(team[2].recoveryDirectory, "client.bin")));
            Pump();
            client = team[2]; client.Activate();
            client.crestOfferings.Clear(); client.crestOfferingItems.Clear();
            client.game.PrimaryPlayer = new PlayerController(); client.game.AllPlayers = new[] { client.game.PrimaryPlayer };
            client.myFloor = 2; client.RestoreClientJournalTransaction(pending); client.Tick(); Pump();
            Check(client.game.PrimaryPlayer.passiveItems.Count == 0 && client.game.PrimaryPlayer.removals == 1,
                "nonrequester prepared journal queries committed old-floor result and consumes restored exact item");
            later = client.GiveCrest();
            client.Activate();
            client.HandleCrestOfferingPacket(CrestOfferingWire.Build(CrestOfferingWire.Copy(
                team[0].Committed().frame, CrestOfferingCommand.Commit)), team[0].handle);
            Check(client.game.PrimaryPlayer.passiveItems.Contains(later), "reliable duplicate after recovery preserves substitute");
        }

        private static void PersistenceFailureRetry()
        {
            var team = Setup(false, true);
            var client = team[1]; client.failPostdebit = true;
            client.Confirm(); Pump(); team[0].Tick(); Pump();
            Check(client.game.PrimaryPlayer.removals == 1 && client.Committed().localApplied
                && !client.Committed().localPersisted, "postdebit failure keeps in-memory consumption without acknowledgement");
            client.Tick();
            int attempts = client.persistAttempts;
            Time.unscaledTime = 0.1f; client.Tick();
            Time.unscaledTime = 0.2f; client.Tick();
            Check(client.persistAttempts == attempts, "failed persistence is not retried every frame");
            client.failPostdebit = false;
            Time.unscaledTime = 0.4f; client.Tick(); Pump();
            Check(client.Committed().localPersisted && client.game.PrimaryPlayer.removals == 1,
                "bounded persistence retry acknowledges without second native debit");

            team = Setup(false, true);
            team[1].Confirm(); Pump(); team[0].Tick();
            Sent prepare = network.Dequeue(); team[1].Activate();
            team[1].HandleCrestOfferingPacket(prepare.packet, team[0].handle);
            team[0].saveAvailable = false; Pump();
            Check(team[0].door.nativeOpens == 0, "actual host writer failure does not start native open");
            team[0].saveAvailable = true; Time.unscaledTime = 1f; team[0].Tick(); Pump();
            Check(team[0].door.nativeOpens == 1, "actual host writer retry commits within original deadline");
        }

        public static int RunCrestPersistence()
        {
            try
            {
                CarrierRoundTrips(); CheckpointContinuationRoundTrip(); AtomicBindingsAndCommitRestore();
                HostReadAndCrossFloorReplay(); PersistenceFailureRetry();
                Console.WriteLine("CREST-PERSISTENCE checks=" + checks + " failures=0 nativeUnityExecution=false");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error); return 1; }
        }
    }
    public static class CrestPersistenceTests { public static int Main() { return EtgMultiplayerPlugin.RunCrestPersistence(); } }
}
