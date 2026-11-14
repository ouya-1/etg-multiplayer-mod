using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
    }
    public class Component { }
    public static class Time { public static float unscaledTime = 10f; }
}

public class HealthHaver { public bool IsDead; public float health = 3f; }
public class PlayerController
{
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost;
    public Vector2 CenterPosition = new Vector2(4f, 5f);
    public readonly List<int> guns = new List<int> { 10, 20 };
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public object Dungeon = new object();
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class Gun { }
public static class PickupObjectDatabase
{
    public static object GetById(int pickupId) { return pickupId > 0 ? new Gun() : null; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public bool hasPos = true;
            public int floor = 3, remoteGunId = 10;
            public float lastPacketTime = 10f;
            public Vector2 netPos = new Vector2(4f, 5f);
        }
        private sealed class PlayerVitals { public byte flags; public Vector2 hitboxOffset; }
        private sealed class PickupState
        {
            public byte kind = 1;
            public int pickupId;
            public readonly List<int> mergedGunIds = new List<int>();
        }
        private sealed class RecoveryEquipment
        {
            public PickupState state = new PickupState();
            public readonly List<int> mergedGuns = new List<int>();
        }
        private sealed class RecoveryInventory
        {
            public float health;
            public readonly List<int> guns = new List<int>();
        }
        private enum NpcDebitEvidence { Prepared, Removed, Uncertain }
        private enum NpcRewardEvidence { None, Observed, Returned, Uncertain }
        private sealed class NpcContribution
        {
            public Guid id, participant, operation;
            public uint originEpoch, epoch;
            public int floor, service, rewardId, requestedId;
            public Vector2 position;
            public RecoveryEquipment equipment, rewardEquipment;
            public NpcRewardEvidence rewardEvidence;
            public NpcDebitEvidence debit;
        }
        private sealed class NpcGunPayment { }

        private static EtgMultiplayerPlugin Instance;
        private const int MaxRecoveryBytes = 4 * 1024 * 1024;
        private bool IsClient, sessionStarted = true, recoveryRuntimeEnabled = true;
        private bool localDowned, settlementPending, settlementFinalized, ClientRecoveryBlocked, CheckpointLocalBlocked;
        private object currentFloorDescriptor = new object(), npcTradeClaimInFlight;
        private Guid participantId = Guid.NewGuid(), branch = Guid.NewGuid(), incomeBranchAuthority;
        private readonly Guid remoteParticipant = Guid.NewGuid();
        private uint sessionEpoch = 44;
        private int hostFloorCounter = 3, nextPickupNetId = 200;
        private string recoveryDirectory;
        private readonly GameManager world = new GameManager();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
        private bool nativeServiceAvailable = true;
        private int fileReads, fileWrites, captures;
        private Action afterCapture, afterWrite;
        private static string fixtureRoot;
        private static int checks, cases, failures;

        private Guid CurrentBranchId() { return branch; }
        private static void RequireRecovery(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        private void ReportNpcInteractionError(Exception error) { Console.WriteLine("EXPECTED_OR_DIAGNOSTIC " + error.Message); }
        private bool PersistClientRecovery() { throw new InvalidOperationException("Client persistence is outside this host fixture."); }
        private Component ResolveNpcService(NpcTrade trade) { return nativeServiceAvailable ? new Component() : null; }
        private bool ValidateNpcReservationNative(NpcTrade trade, NpcTradePayment ticket, int slot)
        {
            Peer remote;
            return nativeServiceAvailable && NpcRemoteInReach(slot, new Vector2(trade.x, trade.y), 3f, out remote)
                && (slot == 0 || remote.remoteGunId == DecodeNpcTradeEquipment(ticket.equipment).state.pickupId);
        }

        private RecoveryInventory CaptureRecoveryInventory(PlayerController player)
        {
            AssertNpcTradeInventoryCapture();
            RecoveryInventory snapshot = new RecoveryInventory { health = player.healthHaver.health };
            snapshot.guns.AddRange(player.guns);
            captures++;
            Action callback = afterCapture;
            afterCapture = null;
            if (callback != null) callback();
            return snapshot;
        }
        private static byte[] EncodeRecoveryInventory(RecoveryInventory inventory)
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(inventory.health); writer.Write(inventory.guns.Count);
                foreach (int pickupId in inventory.guns) writer.Write(pickupId);
                return stream.ToArray();
            }
        }
        private static RecoveryInventory DecodeRecoveryInventory(byte[] bytes)
        {
            using (BinaryReader reader = new BinaryReader(new MemoryStream(bytes)))
            {
                RecoveryInventory inventory = new RecoveryInventory { health = reader.ReadSingle() };
                int count = reader.ReadInt32();
                for (int index = 0; index < count; index++) inventory.guns.Add(reader.ReadInt32());
                return inventory;
            }
        }
        private static void WriteRecoveryEquipment(BinaryWriter writer, List<RecoveryEquipment> equipment, byte kind)
        {
            writer.Write(equipment.Count);
            foreach (RecoveryEquipment item in equipment) writer.Write(item.state.pickupId);
        }
        private static void ReadRecoveryEquipment(BinaryReader reader, List<RecoveryEquipment> equipment, byte kind, int maximum)
        {
            int count = reader.ReadInt32();
            RequireRecovery(count <= maximum, "Fixture equipment capacity.");
            for (int index = 0; index < count; index++)
                equipment.Add(new RecoveryEquipment { state = new PickupState { kind = kind, pickupId = reader.ReadInt32() } });
        }
        private static bool SameNpcEquipment(RecoveryEquipment first, RecoveryEquipment second)
        {
            return first.state.pickupId == second.state.pickupId;
        }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory) { return new List<NpcContribution>(npcContributions); }
        private void RestoreNpcContributionRecords(List<NpcContribution> records)
        {
            npcContributions.Clear(); npcContributions.AddRange(records);
        }
        private static void ValidateNpcContributionInventory(List<NpcContribution> records, Guid owner, RecoveryInventory inventory)
        {
            RequireRecovery(records.Count == 0 && inventory != null, "This fixture models foreign-payer trades, without host contributions.");
        }
        private static void WriteNpcContributions(BinaryWriter writer, List<NpcContribution> records)
        {
            RequireRecovery(records.Count == 0, "Native contribution codec is outside this fixture.");
            writer.Write((ushort)0);
        }
        private static List<NpcContribution> ReadNpcContributions(BinaryReader reader)
        {
            RequireRecovery(reader.ReadUInt16() == 0, "Native contribution codec is outside this fixture.");
            return new List<NpcContribution>();
        }
        private byte[] ReadRecoveryFile(string path, byte kind)
        {
            fileReads++;
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        private void WriteRecoveryFile(string path, byte kind, byte[] payload)
        {
            string temporary = path + ".tmp";
            File.WriteAllBytes(temporary, payload);
            if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            fileWrites++;
            Action callback = afterWrite;
            afterWrite = null;
            if (callback != null) callback();
        }

        private static EtgMultiplayerPlugin Fresh()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin; GameManager.Instance = plugin.world;
            plugin.recoveryDirectory = Path.Combine(fixtureRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(plugin.recoveryDirectory);
            plugin.remotePlayers.Add(1, new Peer()); plugin.playerVitals.Add(1, new PlayerVitals());
            return plugin;
        }
        private void SetBody(string state)
        {
            world.PrimaryPlayer.healthHaver.IsDead = state == "dead";
            world.PrimaryPlayer.healthHaver.health = state == "dead" ? 0f : 3f;
            world.PrimaryPlayer.IsGhost = state == "ghost";
            localDowned = state == "downed";
        }
        private NpcHostJournal Snapshot(List<NpcTrade> trades)
        {
            return new NpcHostJournal { host = participantId, branch = branch, epoch = sessionEpoch,
                floor = hostFloorCounter, inventory = CaptureRecoveryInventory(world.PrimaryPlayer),
                records = new List<NpcContribution>(), transactions = NpcTradeCodec.Encode(trades) };
        }
        private void Seed(NpcHostJournal journal)
        {
            File.WriteAllBytes(NpcHostJournalPath(participantId, branch, sessionEpoch), EncodeNpcHostJournal(journal));
            fileReads = fileWrites = captures = 0;
        }
        private NpcHostJournal Saved()
        {
            return DecodeNpcHostJournal(File.ReadAllBytes(NpcHostJournalPath(participantId, branch, sessionEpoch)));
        }
        private NpcTrade Request(Guid payer)
        {
            NpcTrade request = new NpcTrade { id = Guid.NewGuid(), host = participantId, branch = branch,
                participant = payer, service = Guid.NewGuid(), epoch = sessionEpoch, floor = hostFloorCounter,
                kind = 3, reusable = true, x = 4f, y = 5f };
            request.payments.Add(new NpcTradePayment { id = Guid.NewGuid(), inventoryIndex = 0,
                equipment = EncodeNpcTradeEquipment(new RecoveryEquipment { state = new PickupState { pickupId = 10 } }),
                stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting });
            return request;
        }
        private NpcTrade Command(NpcTrade request, NpcTradeCommand command, Guid payment)
        {
            return ProcessNpcTradeCommand(request, command, payment, remoteParticipant, 1);
        }
        private void CheckStored(NpcTrade expected)
        {
            NpcTrade saved = NpcTradeCodec.Find(NpcTradeCodec.Decode(Saved().transactions), expected.id);
            Check(saved != null && saved.claim == expected.claim && saved.pickupId == expected.pickupId
                && saved.payments[0].stage == expected.payments[0].stage
                && saved.payments[0].authorized == expected.payments[0].authorized, "authority transition is in the actual host journal codec");
        }
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            checks++;
        }
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error); }
        }

        private static void ForeignTrade(string state, string loading)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            if (loading == "cached") Check(plugin.EnsureNpcHostTransactions(), "prime authority while host is alive");
            plugin.SetBody(state);
            if (loading == "cold-file") plugin.Seed(plugin.Snapshot(new List<NpcTrade>()));
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            Guid payment = request.payments[0].id;
            NpcTrade reserved = plugin.Command(request, NpcTradeCommand.Reserve, payment);
            Check(reserved != null && reserved.Payment(payment).authorized, "living remote Reserve advances with host " + state + "/" + loading);
            plugin.CheckStored(reserved);
            if (loading == "cold-file") Check(plugin.fileReads >= 2 && plugin.captures >= 2, "cold path consumed a file and revalidated capture before the writer");
            reserved.Payment(payment).local = NpcTradeLocalPayment.Paid;
            NpcTrade paid = plugin.Command(reserved, NpcTradeCommand.Payment, payment);
            Check(paid != null && paid.Payment(payment).stage == NpcTradePaymentStage.Paid, "remote Payment commits");
            plugin.CheckStored(paid);
            paid.proposedResult = EncodeNpcTradeEquipment(new RecoveryEquipment { state = new PickupState { pickupId = 30 } });
            paid.rewardX = 4f; paid.rewardY = 5f;
            NpcTrade result = plugin.Command(paid, NpcTradeCommand.Result, Guid.Empty);
            Check(result != null && result.result != null && result.pickupId == 200, "remote Result commits once");
            plugin.CheckStored(result);
            NpcTrade claimed = plugin.Command(result, NpcTradeCommand.Claim, Guid.Empty);
            Check(claimed != null && claimed.claim == NpcTradeClaim.Committed, "remote Claim commits");
            plugin.CheckStored(claimed);
            claimed.localClaim = NpcTradeLocalClaim.Applied;
            NpcTrade acknowledged = plugin.Command(claimed, NpcTradeCommand.Ack, Guid.Empty);
            Check(acknowledged != null && acknowledged.claim == NpcTradeClaim.Acknowledged, "remote Ack commits");
            plugin.CheckStored(acknowledged);
            int writes = plugin.fileWrites;
            Check(plugin.Command(acknowledged, NpcTradeCommand.Query, Guid.Empty) != null, "cached query remains available");
            Check(plugin.Command(paid, NpcTradeCommand.Result, Guid.Empty) != null && plugin.fileWrites == writes,
                "committed result replay remains read-only");
            bool alive = state == "alive";
            Check(plugin.CanUseLocalNpc(plugin.world.PrimaryPlayer) == alive
                && NpcInteractionPrefix(plugin.world.PrimaryPlayer) == alive && plugin.NpcTradeStorageReady() == alive,
                "actual local actor predicates retain life requirements");
            if (!alive)
            {
                NpcTrade own = plugin.Request(plugin.participantId);
                NpcTrade admission = null;
                try { admission = plugin.ProcessNpcTradeCommand(own, NpcTradeCommand.Reserve, own.payments[0].id, plugin.participantId, 0); }
                catch (NpcTradeNativeNotReadyException) { }
                Check(admission == null && plugin.fileWrites == writes, "dead, ghost or downed host cannot reserve its own action");
            }
            Check(plugin.world.PrimaryPlayer.guns.Count == 2 && plugin.nextPickupNetId == 201,
                "remote authority never debits host inventory or allocates a second result");
        }

        private static readonly string[] Gates = { "loading", "settlement-pending", "settlement-finalized", "recovery", "checkpoint",
            "no-dungeon", "no-player", "no-health", "no-session", "no-recovery-runtime", "no-descriptor", "no-directory", "client-role" };
        private void Block(string gate)
        {
            switch (gate)
            {
                case "loading": world.IsLoadingLevel = true; break;
                case "settlement-pending": settlementPending = true; break;
                case "settlement-finalized": settlementFinalized = true; break;
                case "recovery": ClientRecoveryBlocked = true; break;
                case "checkpoint": CheckpointLocalBlocked = true; break;
                case "no-dungeon": world.Dungeon = null; break;
                case "no-player": world.PrimaryPlayer = null; break;
                case "no-health": world.PrimaryPlayer.healthHaver = null; break;
                case "no-session": sessionStarted = false; break;
                case "no-recovery-runtime": recoveryRuntimeEnabled = false; break;
                case "no-descriptor": currentFloorDescriptor = null; break;
                case "no-directory": recoveryDirectory = ""; break;
                case "client-role": IsClient = true; break;
                case "new-dungeon": world.Dungeon = new object(); break;
                case "new-branch": branch = Guid.NewGuid(); break;
                case "new-epoch": sessionEpoch++; break;
                case "new-floor": hostFloorCounter++; break;
                default: throw new ArgumentException(gate);
            }
        }
        private static void RefusedContext(string gate, bool cached)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            if (cached) Check(plugin.EnsureNpcHostTransactions(), "prime cached context");
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            plugin.Block(gate);
            Check(plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id) == null
                && plugin.npcTrades.Count == 0 && plugin.fileWrites == 0, "context refusal publishes no authority");
        }
        private static void ReadRevalidation(string gate)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            plugin.Seed(plugin.Snapshot(new List<NpcTrade>()));
            plugin.afterCapture = delegate { plugin.Block(gate); };
            Check(!plugin.EnsureNpcHostTransactions() && plugin.fileReads == 1 && plugin.captures == 1
                && plugin.npcTradeLoadedBranch == Guid.Empty, "cold read rechecks changed world before installing authority");
        }
        private static void WriteRevalidation(string gate, bool afterDisk)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            Check(plugin.EnsureNpcHostTransactions(), "prime writer context");
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            Action change = delegate { plugin.Block(gate); };
            if (afterDisk) plugin.afterWrite = change; else plugin.afterCapture = change;
            Check(plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id) == null
                && plugin.npcTrades.Count == 0, "changed world cannot publish candidate");
            Check(plugin.fileWrites == (afterDisk ? 1 : 0), "writer respects the actual point of context change");
            if (afterDisk)
                Check(plugin.npcTradeLoadedBranch == Guid.Empty && plugin.npcTradeLoadedEpoch == 0,
                    "possibly committed write forces authority reread");
        }
        private static void BodyChangesAfterWrite(string state)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            Check(plugin.EnsureNpcHostTransactions(), "prime body-transition context");
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            plugin.afterWrite = delegate { plugin.SetBody(state); };
            NpcTrade reserved = plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id);
            Check(reserved != null && reserved.payments[0].authorized && plugin.fileWrites == 1,
                "host body change does not reject an otherwise current committed remote reservation");
            plugin.CheckStored(reserved);
        }
        private static void WrongIdentity(string field, bool cached)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            if (cached) Check(plugin.EnsureNpcHostTransactions(), "prime identity context");
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            switch (field)
            {
                case "host": request.host = Guid.NewGuid(); break;
                case "participant": request.participant = Guid.NewGuid(); break;
                case "branch": request.branch = Guid.NewGuid(); break;
                case "epoch": request.epoch++; break;
                case "floor": request.floor++; break;
            }
            Check(plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id) == null
                && plugin.npcTrades.Count == 0 && plugin.fileWrites == 0, "foreign command cannot commit");
        }
        private static void WrongJournal(string field)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            NpcHostJournal journal = plugin.Snapshot(new List<NpcTrade>());
            switch (field)
            {
                case "host": journal.host = Guid.NewGuid(); break;
                case "branch": journal.branch = Guid.NewGuid(); break;
                case "epoch": journal.epoch++; break;
                case "floor": journal.floor++; break;
            }
            plugin.Seed(journal);
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            Check(plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id) == null
                && plugin.fileWrites == 0 && plugin.npcTradeLoadedBranch == Guid.Empty, "foreign journal remains uninstalled and unwritten");
        }
        private static void InventoryMismatch(bool cached)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            NpcTrade reserved = plugin.Request(plugin.remoteParticipant);
            reserved.payments[0].authorized = true;
            plugin.Seed(plugin.Snapshot(new List<NpcTrade> { reserved }));
            plugin.world.PrimaryPlayer.guns.Add(99);
            if (cached) Check(plugin.EnsureNpcHostTransactions() && plugin.npcTradeHostInventoryMismatch, "real reader detects inventory mismatch");
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            Check(plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id) == null
                && plugin.npcTradeHostInventoryMismatch && plugin.fileWrites == 0, "mismatched inventory still refuses mutation");
            Check(plugin.Command(reserved, NpcTradeCommand.Query, reserved.payments[0].id) != null,
                "mismatched inventory still permits durable query");
        }
        private static void NativeCaptureBusy(string state, bool cached)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            if (cached) Check(plugin.EnsureNpcHostTransactions(), "prime native scope context");
            else plugin.Seed(plugin.Snapshot(new List<NpcTrade>()));
            if (state == "payment") plugin.npcTradeNativePayments.Add(new NpcGunPayment());
            if (state == "grant") plugin.npcTradeGrantActive = true;
            if (state == "claim") plugin.npcTradeClaimInFlight = new object();
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            Check(plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id) == null
                && plugin.npcTrades.Count == 0 && plugin.fileWrites == 0, "native mutation still defers inventory capture");
        }
        private static void RemoteNotEligible(bool downed)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            plugin.SetBody("downed");
            if (downed) plugin.playerVitals[1].flags = 1; else plugin.remotePlayers[1].netPos = new Vector2(40f, 50f);
            NpcTrade request = plugin.Request(plugin.remoteParticipant);
            NpcTrade admitted = null;
            try { admitted = plugin.Command(request, NpcTradeCommand.Reserve, request.payments[0].id); }
            catch (NpcTradeNativeNotReadyException) { }
            Check(admitted == null && plugin.fileWrites == 0, "authority availability does not waive actual remote life or reach");
        }
        public static int Main(string[] arguments)
        {
            fixtureRoot = arguments[0]; Directory.CreateDirectory(fixtureRoot);
            foreach (string state in new[] { "alive", "dead", "ghost", "downed" })
                foreach (string loading in new[] { "empty", "cold-file", "cached" })
                    Case("remote-flow/" + state + "/" + loading, delegate { ForeignTrade(state, loading); });
            foreach (bool cached in new[] { false, true })
            {
                foreach (string gate in Gates) Case("context/" + gate + "/cached=" + cached, delegate { RefusedContext(gate, cached); });
                foreach (string field in new[] { "host", "participant", "branch", "epoch", "floor" })
                    Case("identity/" + field + "/cached=" + cached, delegate { WrongIdentity(field, cached); });
                foreach (string native in new[] { "payment", "grant", "claim" })
                    Case("native-capture/" + native + "/cached=" + cached, delegate { NativeCaptureBusy(native, cached); });
                Case("inventory-mismatch/cached=" + cached, delegate { InventoryMismatch(cached); });
            }
            foreach (string gate in new[] { "loading", "checkpoint", "settlement-pending", "recovery" })
            {
                Case("read-revalidation/" + gate, delegate { ReadRevalidation(gate); });
                Case("prewrite-revalidation/" + gate, delegate { WriteRevalidation(gate, false); });
                Case("postwrite-revalidation/" + gate, delegate { WriteRevalidation(gate, true); });
            }
            foreach (string state in new[] { "dead", "ghost", "downed" })
                Case("body-after-write/" + state, delegate { BodyChangesAfterWrite(state); });
            foreach (string context in new[] { "new-dungeon", "new-branch", "new-epoch", "new-floor" })
            {
                Case("read-revalidation/" + context, delegate { ReadRevalidation(context); });
                Case("postwrite-revalidation/" + context, delegate { WriteRevalidation(context, true); });
            }
            foreach (string field in new[] { "host", "branch", "epoch", "floor" })
                Case("foreign-journal/" + field, delegate { WrongJournal(field); });
            Case("remote-down", delegate { RemoteNotEligible(true); });
            Case("remote-out-of-reach", delegate { RemoteNotEligible(false); });
            Console.WriteLine("NPC_HOST_AUTHORITY cases=" + cases + " checks=" + checks + " failures=" + failures
                + " nativeUnity=false realTransport=false inventoryCodecFixture=true contributionFixture=true fileEnvelopeFixture=true");
            return failures == 0 ? 0 : 1;
        }
    }
}
