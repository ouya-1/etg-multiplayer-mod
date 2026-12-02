using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly ManualResetEvent writeEntered = new ManualResetEvent(false);
        private static readonly ManualResetEvent allowWrite = new ManualResetEvent(true);
        private static readonly RecoveryFileWriter recoveryFileWriter = new RecoveryFileWriter(WriteBoundary);
        private static int writeThread, writes, checks;
        private static string output;
        private static bool failWrite;
        private static string failWritePath;
        private static void WriteBoundary(string path, byte kind, byte[] payload)
        {
            writeThread = Thread.CurrentThread.ManagedThreadId;
            writeEntered.Set();
            if (!allowWrite.WaitOne(5000)) throw new TimeoutException("fixture release missing");
            if (failWrite || path == failWritePath) throw new IOException("injected disk failure");
            WriteRecoveryFileCore(path, kind, payload);
            Interlocked.Increment(ref writes);
        }

        private bool recoveryRuntimeEnabled = true, IsClient = true, sessionStarted = true;
        private bool applyingRecovery, npcWinchesterRewardAdvancing;
        private bool clientRecoveryDirty, clientRecoveryReloadRequired, incomePersistPending, incomePersistInFlight, incomeBaselineInstalled;
        private readonly Dictionary<string, byte[]> failedClientRecoveryWrites = new Dictionary<string, byte[]>();
        private int npcShopPurchasing, incomePersistAttempts, myFloor = 1, lastFollowedFloor = 1, clientHotJoinWarpFloor;
        private bool clientHotJoinWarpPending;
        private byte mySlot = 1;
        private readonly List<int> pendingLocalDrops = new List<int>();
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor { epoch = 1, generation = 1 }, clientLoadingFloor;
        private Guid participantId = Guid.NewGuid(), host = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private float clientRecoveryTimer, incomePersistAt, coinBaselineRequestAt, sinceLastRx;
        private ulong persistCommitSeq, writingIncomeCommit;
        private long persistCumulative, writingIncomeCumulative;
        private long clientRecoveryWrites, walletPersistAfterLocalChange, incomePersistWrites, incomePersistFailures;
        private string clientRecoveryPath, recoveryError = "", incomePath;
        private RecoveryFileWriter.Write clientRecoveryWrite, incomeRecoveryWrite;
        private byte[] writingIncomePayload, failedIncomeJournalBytes;
        private string failedIncomeJournalPath;
        private Guid failedIncomeJournalBranch;
        private WalletApplication writingIncomeWallet;
        private WalletApplication wallet { get { return LocalWallet(); } }
        private readonly Dictionary<Guid, WalletApplication> incomeWallets = new Dictionary<Guid, WalletApplication>();
        private Guid writingIncomeBranch;
        private ClientRecoveryJournal availableClientJournal, writingClientJournal;
        private byte[] lastClientJournalBytes, writingClientJournalBytes;
        private PlayerVitals localVitals = new PlayerVitals();
        private int captures, acknowledgements, baselineRequests, snapshotCurrency, clientWalletPersistValue;
        private ulong acknowledgedCommit;
        private readonly List<string> errors = new List<string>();
        private readonly HashSet<int> pendingRecoveryPickupAcks = new HashSet<int>();
        private readonly HashSet<int> completedPickupGrants = new HashSet<int>();
        private const byte RecoveryKindNpcHost = 4, NpcHostJournalFormat = 2;

        private class PlayerVitals { public uint sequence = 1; }
        private class Inventory { public int currency; }
        private class ClientRecoveryJournal
        {
            public Guid identity, host;
            public uint epoch;
            public bool ended;
            public int floor;
            public string address = "fixture-host";
            public SaveManager.SaveSlot nativeSaveSlot;
            public byte[] transactions, crest;
            public Inventory inventory = new Inventory();
            public readonly HashSet<int> grants = new HashSet<int>();
        }
        private static class Time { public static float unscaledTime; public static int frameCount; }
        private class GameManager
        {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public bool IsLoadingLevel, IsFoyer;
            public GameDungeon Dungeon = new GameDungeon();
            public bool IsPaused;
            public int mainMenuLoads;
            public void ForceUnpause() { IsPaused = false; }
            public void LoadMainMenu() { mainMenuLoads++; }
            public PlayerController PrimaryPlayer = new PlayerController();
        }
        private class PlayerController
        {
            public Consumables carriedConsumables = new Consumables();
            public object inventory = new object(), healthHaver = new object();
            public RoomHandler CurrentRoom = fixtureRoom;
            public bool IsFalling;
            public int characterIdentity;
            public void SetInputOverride(string input) { }
            public List<PassiveItem> passiveItems = new List<PassiveItem>();
            public void RemovePassiveItem(int id) { passiveItems.RemoveAll(item => item.PickupObjectId == id); }
        }
        private class Consumables { public int Currency; }
        private Guid ParticipantForSlot(int slot) { return host; }
        private bool QuarantineInvalidEscrows() { return false; }
        private void SetRecoveryError(string error) { recoveryError = error; errors.Add(error); }
        private void LogBoth(string error) { errors.Add(error); }
        private WalletApplication LocalWallet()
        {
            WalletApplication current;
            if (!incomeWallets.TryGetValue(participantId, out current))
            {
                current = new WalletApplication();
                current.Reset(participantId, runBranchId != Guid.Empty ? runBranchId : Guid.NewGuid());
                incomeWallets[participantId] = current;
            }
            return current;
        }
        private string IncomeJournalPath() { return incomePath; }
        private void SendIncomeAck(ulong commit, byte state)
        {
            if (state == AckNeedBaseline) baselineRequests++;
            else { acknowledgements++; acknowledgedCommit = commit; }
        }
        private ClientRecoveryJournal CaptureClientJournal()
        {
            captures++;
            var journal = new ClientRecoveryJournal { identity = participantId, host = host, epoch = sessionEpoch, floor = myFloor };
            journal.nativeSaveSlot = recoverySaveSlot ?? SaveManager.CurrentSaveSlot;
            journal.inventory.currency = snapshotCurrency;
            journal.grants.UnionWith(completedPickupGrants);
            journal.transactions = NpcTradeCodec.Encode(npcTrades);
            journal.crest = CaptureFixtureCrest();
            return journal;
        }
        private static byte[] EncodeClientJournal(ClientRecoveryJournal journal)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(journal.inventory.currency);
                writer.Write(journal.floor);
                writer.Write(journal.transactions.Length);
                writer.Write(journal.transactions);
                writer.Write(journal.crest.Length);
                writer.Write(journal.crest);
                writer.Write(journal.identity.ToByteArray());
                writer.Write(journal.host.ToByteArray());
                writer.Write(journal.epoch);
                writer.Write((int)journal.nativeSaveSlot);
                writer.Write(journal.grants.Count);
                foreach (int grant in journal.grants) writer.Write(grant);
                return stream.ToArray();
            }
        }
        private static void RequireRecovery(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        private struct Vector2
        {
            public float x, y;
            public Vector2(float x, float y) { this.x = x; this.y = y; }
            public float sqrMagnitude { get { return x * x + y * y; } }
        }
        private struct Vector3 { public static Vector3 zero; }
        private class PickupState { public int pickupId; }
        private class PickupOutcome { public PickupState state; public Guid winner; public byte slot; public byte[] packet; public object localPickup; }
        private class NetPickup { public object pickup; }
        private class Escrow { public object pickup; }
        private class PendingDrop
        {
            public bool rejected, durable;
            public Escrow escrow = new Escrow();
            public int retractNetId, retractAttempts;
            public float retractAt, sentAt;
            public PickupState state;
            public byte[] packet;
        }
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private readonly Dictionary<int, byte[]> pendingPickupSpawns = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pickupSpawnRetryAt = new Dictionary<int, float>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private const int MaxPeers = 3, MsgPickupAck = 84;
        private PeerHandle manualPeer = new PeerHandle { value = 1 };
        private const float PickupRetractResendInterval = 1f;
        private long dropAckKeptLocal;
        private int pickupAcks, sentDrops;
        private PickupState ReadPickupMessage(byte[] packet, out int id, out Vector2 position)
        { id = BitConverter.ToInt32(packet, 8); position = new Vector2(); return new PickupState(); }
        private Guid ReadParticipantId(byte[] packet, int offset) { return participantId; }
        private bool DeferSellPickupRemoval(int id, byte[] packet) { return false; }
        private void RemovePendingRetract(int id) { }
        private void UnregisterPickup(NetPickup entry, bool remove) { }
        private void EnqueueDeferredPickupOutcome(int id, PickupOutcome outcome) { }
        private bool LocalGameReclaimed(object pickup) { return false; }
        private void SendPickupRetract(int id, int operation) { }
        private void DestroyGroundPickup(object pickup, string reason) { }
        private byte[] BuildPickupControl(int message, int id) { return new byte[1]; }
        private void SendRunPacket(byte[] packet, PeerHandle peer) { pickupAcks++; sentRecoveryPackets.Add(packet); }
        private bool IsHeartStorageDrop(PickupState state) { return false; }
        private void SendTo(byte[] packet, PeerHandle peer) { sentDrops++; }

        private static EtgMultiplayerPlugin Create(string name)
        {
            Time.unscaledTime = 0;
            GameManager.HasInstance = true;
            GameManager.Instance = new GameManager();
            Dungeonator.Dungeon.IsGenerating = false;
            var plugin = new EtgMultiplayerPlugin();
            SaveManager.CurrentSaveSlot = SaveManager.SaveSlot.A;
            plugin.recoverySaveSlot = SaveManager.SaveSlot.A;
            Instance = plugin;
            plugin.clientRecoveryPath = Path.Combine(output, name + "-client.bin");
            plugin.incomePath = Path.Combine(output, name + "-income.bin");
            plugin.wallet.Reset(plugin.participantId, Guid.NewGuid());
            return plugin;
        }
        private static void Check(bool passed, string name)
        {
            if (!passed) throw new Exception("FAIL " + name);
            checks++;
            Console.WriteLine("PASS " + name);
        }
        private static void Credit(EtgMultiplayerPlugin plugin, ulong commit)
        {
            plugin.wallet.InMemoryAppliedCommit = commit;
            plugin.wallet.InMemoryAppliedEarned = (long)commit * 10;
            plugin.wallet.Persist = PersistState.Dirty;
            plugin.RequestIncomePersist();
        }
        private static void FinishIncome(EtgMultiplayerPlugin plugin, float now)
        {
            recoveryFileWriter.Wait(plugin.incomeRecoveryWrite);
            plugin.CompleteIncomeRecoveryWrite(now);
        }
        private static void BlockWrites()
        {
            writeEntered.Reset();
            allowWrite.Reset();
        }

        public static int Main(string[] arguments)
        {
            output = arguments[0];
            try
            {
                IncomeCases();
                ClientCases();
                FileCases();
                BaselineCases();
                LifecycleCases();
                ReceiveCases();
                SessionExitCases();
                UnavailableSnapshotCases();
                StickyWriteFailureCases();
                ClientSlotFailureCases();
                IncomeFailureLatchCases();
                IncomeBoundaryRaceCases();
                Review2076RecoveryCases();
                Console.WriteLine("SUMMARY checks=" + checks + " failures=0");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error); return 1; }
            finally { allowWrite.Set(); recoveryFileWriter.Stop(); }
        }

        private static void IncomeCases()
        {
            var plugin = Create("income");
            for (ulong commit = 1; commit <= 100; commit++) Credit(plugin, commit);
            plugin.TickIncomePersist(2.99f);
            Check(plugin.incomeRecoveryWrite == null && plugin.acknowledgements == 0, "income-three-second-coalescing");
            BlockWrites();
            plugin.TickIncomePersist(3f);
            Check(writeEntered.WaitOne(2000), "writer-started");
            Check(plugin.wallet.DurableAppliedCommit == 0 && plugin.acknowledgements == 0,
                "enqueue-is-not-durable-and-does-not-ack");
            Check(writeThread != Thread.CurrentThread.ManagedThreadId, "disk-work-is-off-main-thread");
            Credit(plugin, 101);
            allowWrite.Set();
            FinishIncome(plugin, 3.1f);
            Check(plugin.wallet.DurableAppliedCommit == 100 && plugin.wallet.Persist == PersistState.Dirty
                && plugin.incomePersistPending && plugin.wallet.DeltaSincePersist == 10,
                "completion-advances-only-written-cut-retains-newer-dirty-credit");
            Check(plugin.acknowledgedCommit == 100 && BitConverter.ToUInt64(ReadRecoveryFile(plugin.incomePath, RecoveryKindIncome), 16) == 100,
                "durable-ack-matches-real-file");
            plugin.TickIncomePersist(5.99f);
            Check(plugin.incomeRecoveryWrite == null, "inflight-credit-does-not-bypass-throttle");
            plugin.TickIncomePersist(6f);
            FinishIncome(plugin, 6.1f);
            Check(plugin.wallet.DurableAppliedCommit == 101 && plugin.wallet.Persist == PersistState.Clean,
                "coalesced-latest-credit-eventually-durable");

            Time.unscaledTime = 7;
            Credit(plugin, 102);
            failWrite = true;
            plugin.TickIncomePersist(10f);
            FinishIncome(plugin, 10.1f);
            Check(plugin.wallet.DurableAppliedCommit == 101 && plugin.acknowledgements == 2
                && plugin.incomePersistFailures == 1 && plugin.errors.Count > 0 && plugin.incomePersistPending,
                "disk-error-observable-no-false-durable-ack");
            plugin.TickIncomePersist(11f);
            Check(plugin.incomeRecoveryWrite == null, "failure-backoff");
            failWrite = false;
            plugin.TickIncomePersist(12f);
            FinishIncome(plugin, 12.1f);
            Check(plugin.wallet.DurableAppliedCommit == 102 && plugin.incomePersistAttempts == 0, "failure-retries-current-cut");

            var retired = Create("retired");
            Credit(retired, 1);
            BlockWrites();
            retired.TickIncomePersist(3);
            Check(writeEntered.WaitOne(2000), "old-branch-write-started");
            retired.wallet.Reset(retired.participantId, Guid.NewGuid());
            Credit(retired, 5);
            allowWrite.Set();
            FinishIncome(retired, 4);
            Check(retired.wallet.DurableAppliedCommit == 0 && retired.acknowledgements == 0 && retired.incomePersistPending,
                "old-branch-completion-does-not-promote-new-wallet");
            retired.TickIncomePersist(6);
            FinishIncome(retired, 6.1f);
            Check(retired.wallet.DurableAppliedCommit == 5, "new-branch-follows-old-write-serially");

            var flushing = Create("flushing");
            Credit(flushing, 1);
            BlockWrites();
            flushing.TickIncomePersist(3);
            Check(writeEntered.WaitOne(2000), "flush-inflight-write-started");
            Credit(flushing, 2);
            allowWrite.Set();
            Check(flushing.FlushRecoveryWrites() && flushing.wallet.DurableAppliedCommit == 2
                && BitConverter.ToUInt64(ReadRecoveryFile(flushing.incomePath, RecoveryKindIncome), 16) == 2,
                "flush-drains-inflight-cut-then-latest-pending-cut");
        }

        private static void ClientCases()
        {
            var plugin = Create("client");
            plugin.completedPickupGrants.Add(17);
            byte[] packet = new byte[40];
            Array.Copy(BitConverter.GetBytes(17), 0, packet, 8, 4);
            int before = writes;
            plugin.HandlePickupRemove(packet);
            Check(plugin.clientRecoveryDirty && plugin.captures == 0 && writes == before && plugin.pickupAcks == 0,
                "pickup-remove-handler-only-dirties-no-io-or-premature-ack");
            plugin.pendingDrops[17] = new PendingDrop();
            Array.Copy(BitConverter.GetBytes(20), 0, packet, 12, 4);
            plugin.HandlePickupDropAck(packet);
            Check(plugin.pendingDrops.Count == 0 && plugin.captures == 0 && writes == before,
                "pickup-drop-ack-handler-no-snapshot-or-file-io");
            plugin.clientRecoveryTimer = 3f;
            for (int frame = 0; frame < 20; frame++)
            {
                plugin.snapshotCurrency++;
                GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = plugin.snapshotCurrency;
                plugin.TickWalletChange();
                plugin.TickClientRecoveryPersistence(0.1f);
            }
            Check(plugin.captures == 0 && plugin.clientRecoveryDirty && writes == before,
                "tick-currency-dirties-without-double-write-or-capture");
            BlockWrites();
            plugin.TickClientRecoveryPersistence(1.1f);
            Check(writeEntered.WaitOne(2000), "client-background-write-started");
            Check(plugin.captures == 1 && plugin.availableClientJournal == null && plugin.pickupAcks == 0,
                "pending-client-snapshot-not-published-as-durable");
            plugin.snapshotCurrency = 25;
            plugin.MarkClientRecoveryDirty();
            plugin.completedPickupGrants.Add(18);
            Array.Copy(BitConverter.GetBytes(18), 0, packet, 8, 4);
            plugin.HandlePickupRemove(packet);
            allowWrite.Set();
            plugin.CompleteClientRecoveryWrite(true);
            Check(plugin.availableClientJournal.inventory.currency == 20 && plugin.clientRecoveryDirty
                && plugin.pickupAcks == 1 && plugin.pendingRecoveryPickupAcks.Contains(18),
                "completed-snapshot-acks-only-covered-grants-retains-new-dirt");
            Check(plugin.PersistClientRecovery() && plugin.availableClientJournal.inventory.currency == 25
                && BitConverter.ToInt32(ReadRecoveryFile(plugin.clientRecoveryPath, 2), 0) == 25,
                "critical-persist-returns-true-only-after-atomic-write");
            before = writes;
            Check(plugin.PersistClientRecovery() && writes == before, "unchanged-client-snapshot-skips-disk");
            plugin.snapshotCurrency = 30;
            failWrite = true;
            Check(!plugin.PersistClientRecovery() && plugin.availableClientJournal.inventory.currency == 25
                && plugin.clientRecoveryDirty && plugin.recoveryError.Length > 0,
                "failed-critical-write-retains-last-durable-client-journal");
            failWrite = false;
            Check(plugin.PersistClientRecovery() && plugin.pickupAcks == 2, "new-grant-ack-waits-for-next-written-cut");
            plugin.snapshotCurrency = 31;
            var drop = new PendingDrop();
            failWrite = true;
            plugin.SendPendingDrop(drop);
            Check(!drop.durable && plugin.sentDrops == 0, "escrow-not-sent-when-durable-save-fails");
            failWrite = false;
            plugin.SendPendingDrop(drop);
            Check(drop.durable && plugin.sentDrops == 1
                && BitConverter.ToInt32(ReadRecoveryFile(plugin.clientRecoveryPath, 2), 0) == 31,
                "escrow-send-still-follows-durable-save");
            Credit(plugin, 3);
            Check(plugin.FlushRecoveryWrites() && plugin.wallet.DurableAppliedCommit == 3
                && plugin.availableClientJournal.inventory.currency == 31, "flush-drains-client-and-income-before-throttle");
            plugin.snapshotCurrency = 40;
            Credit(plugin, 4);
            plugin.ShutdownRecoveryWriter();
            Check(plugin.clientRecoveryWrite == null && plugin.incomeRecoveryWrite == null
                && plugin.wallet.DurableAppliedCommit == 4, "shutdown-flushes-before-worker-exits");
        }

        private static void FileCases()
        {
            string path = Path.Combine(output, "atomic.bin");
            WriteRecoveryFile(path, RecoveryKindIncome, new byte[] { 1, 2, 3 });
            WriteRecoveryFile(path, RecoveryKindIncome, new byte[] { 4, 5, 6 });
            Check(ReadRecoveryFile(path, RecoveryKindIncome)[0] == 4
                && ReadRecoveryFile(path + ".bak", RecoveryKindIncome)[0] == 1 && !File.Exists(path + ".tmp"),
                "atomic-replace-keeps-previous-backup-and-format-roundtrip");
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool failed = false;
                try { WriteRecoveryFile(path, RecoveryKindIncome, new byte[] { 7 }); }
                catch (IOException) { failed = true; }
                Check(failed && ReadRecoveryFile(path, RecoveryKindIncome)[0] == 4,
                    "real-replace-failure-preserves-existing-file-and-propagates");
            }
            WriteRecoveryFile(path, RecoveryKindIncome, new byte[] { 8 });
            Check(ReadRecoveryFile(path, RecoveryKindIncome)[0] == 8, "writer-survives-replace-error-and-restarts-after-stop");
            string serial = Path.Combine(output, "serial.bin");
            RecoveryFileWriter.Write last = null;
            for (int index = 0; index < 20; index++) last = recoveryFileWriter.Enqueue(serial, RecoveryKindIncome, BitConverter.GetBytes(index));
            recoveryFileWriter.Stop();
            recoveryFileWriter.RequireSuccess(last);
            Check(BitConverter.ToInt32(ReadRecoveryFile(serial, RecoveryKindIncome), 0) == 19,
                "single-writer-stop-drains-queue-in-order");
        }

        private static void BaselineCases()
        {
            var plugin = Create("baseline");
            plugin.coinBaselineRequestAt = 2;
            Time.unscaledTime = 1.99f;
            plugin.TickBaselineRetry(Time.unscaledTime);
            Check(plugin.baselineRequests == 0 && !plugin.BaselineRetryDue(Time.unscaledTime),
                "baseline-retry-waits-for-deadline");
            Time.unscaledTime = 2;
            plugin.TickBaselineRetry(Time.unscaledTime);
            Check(plugin.baselineRequests == 1, "baseline-retry-fires-at-deadline");
            for (int frame = 0; frame < 100; frame++) plugin.TickBaselineRetry(Time.unscaledTime);
            Check(plugin.baselineRequests == 1, "baseline-retry-does-not-repeat-within-period");
        }
    }
}
