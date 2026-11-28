using System;
using System.Collections.Generic;
using System.IO;

namespace UnityEngine
{
    public class Component { }
    public static class Time { public static float unscaledTime = 10f; }
}

public class TalkDoerLite { }
public class Gun { }
public class GunInventory { }
public class PlayerController { }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunAction { }
        private sealed class NpcGunPayment { }
        private enum NpcDebitEvidence { Prepared, Removed, Uncertain }
        private sealed class NpcContribution { public Guid id; public NpcDebitEvidence debit; }
        private sealed class PlayerVitals { public uint sequence = 1; }
        private sealed class ClientRecoveryJournal
        {
            public bool ended;
            public int inventory;
            public byte[] transactions;
        }

        // This reply/journal fixture treats equipment as opaque bytes, not as game assets.
        private static readonly Func<byte[], bool, byte[]> NpcTradeEquipmentProjection = (bytes, toWire) => bytes;
        private readonly NpcTradeInbox npcTradeInbox = new NpcTradeInbox();
        private readonly Dictionary<string, float> npcTradeNextSend = new Dictionary<string, float>();
        private readonly Dictionary<NpcGunAction, NpcTradeAction> npcTradeActions = new Dictionary<NpcGunAction, NpcTradeAction>();
        private readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
        private readonly Dictionary<int, object> pendingLocalDrops = new Dictionary<int, object>();
        private readonly PlayerVitals localVitals = new PlayerVitals();
        private readonly Guid host = Guid.NewGuid();
        private Guid participantId = Guid.NewGuid(), incomeBranchAuthority = Guid.NewGuid();
        private bool IsClient = true, sessionStarted = true, recoveryRuntimeEnabled = true;
        private bool applyingRecovery, ClientRecoveryBlocked, localUsable = true;
        private int npcShopPurchasing;
        private bool npcWinchesterRewardAdvancing;
        private object currentFloorDescriptor = new object(), clientLoadingFloor, npcTradeClaimInFlight;
        private uint sessionEpoch = 44, currentEnvelopeBinding = 7;
        private int myFloor = 3, lastFollowedFloor = 3;
        private string recoveryDirectory, clientRecoveryPath, recoveryError;
        private byte[] lastClientJournalBytes;
        private ClientRecoveryJournal availableClientJournal;
        private float clientRecoveryTimer;
        private int clientRecoveryWrites, captureCalls, encodeCalls, writeAttempts, failuresToInject;
        private readonly List<string> replyErrors = new List<string>();
        private Action afterWrite;
        private static string fixtureRoot;
        private static int checks, failures, cases;

        private Guid ParticipantForSlot(int slot) { return slot == 0 ? host : participantId; }
        private Guid CurrentBranchId() { return incomeBranchAuthority; }
        private bool CanUseLocalNpc(PlayerController player) { return player != null && localUsable; }
        private bool CanCreateEnemyDummies() { return true; }
        private bool EnsureNpcHostTransactions() { throw new InvalidOperationException("Host path outside reply fixture."); }
        private bool PersistNpcContributionState() { throw new InvalidOperationException("Host save outside reply fixture."); }
        private bool QuarantineInvalidEscrows() { return false; }
        private void SetRecoveryError(string message) { recoveryError = message; }
        private void LogBoth(string message) { Console.WriteLine(message); }
        private void ReportNpcInteractionError(Exception error) { replyErrors.Add(error.Message); }
        private static void RequireRecovery(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }

        private ClientRecoveryJournal CaptureClientJournal()
        {
            captureCalls++;
            return new ClientRecoveryJournal { inventory = 2, transactions = CaptureLocalNpcTrades() };
        }

        private byte[] EncodeClientJournal(ClientRecoveryJournal journal)
        {
            encodeCalls++;
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(journal.inventory);
                writer.Write(journal.transactions.Length);
                writer.Write(journal.transactions);
                return stream.ToArray();
            }
        }

        private void WriteRecoveryFile(string path, byte kind, byte[] payload)
        {
            writeAttempts++;
            if (failuresToInject > 0)
            {
                failuresToInject--;
                throw new IOException("Injected recovery write failure.");
            }
            File.WriteAllBytes(path, payload);
            Action callback = afterWrite;
            afterWrite = null;
            if (callback != null) callback();
        }

        private static void Check(bool condition, string message)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + message);
        }

        private static void Run(string name, Action action)
        {
            cases++;
            int before = failures;
            try { action(); }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " exception=" + error);
            }
            Console.WriteLine("CASE " + name + " failures=" + (failures - before));
        }

        private static EtgMultiplayerPlugin Client()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.recoveryDirectory = fixtureRoot;
            client.clientRecoveryPath = Path.Combine(fixtureRoot, Guid.NewGuid().ToString("N") + ".bin");
            return client;
        }

        private NpcTrade Trade(NpcTradePaymentStage stage, NpcTradeLocalPayment local, bool authorized)
        {
            NpcTrade trade = new NpcTrade { id = Guid.NewGuid(), host = host, branch = incomeBranchAuthority,
                participant = participantId, service = Guid.NewGuid(), epoch = sessionEpoch, floor = myFloor,
                kind = 3, reusable = true, x = 4f, y = 5f };
            trade.payments.Add(new NpcTradePayment { id = Guid.NewGuid(), inventoryIndex = 0,
                equipment = new byte[] { 10, 20, 30 }, stage = stage, local = local, authorized = authorized });
            return trade;
        }

        private static void Result(NpcTrade trade)
        {
            NpcTradeCodec.CommitResult(trade, 200, new byte[] { 31, 41, 59 }, 6f, 7f);
        }

        private static NpcTrade Authority(NpcTrade local)
        {
            NpcTrade authority = NpcTradeCodec.Copy(local);
            authority.proposedResult = null;
            authority.localClaim = NpcTradeLocalClaim.None;
            foreach (NpcTradePayment ticket in authority.payments) ticket.local = NpcTradeLocalPayment.Waiting;
            return authority;
        }

        private void Prime(NpcTrade local)
        {
            npcTrades.Add(local);
            npcTrades.Add(Trade(NpcTradePaymentStage.Reserved, NpcTradeLocalPayment.Waiting, false));
            npcTradeGeneration++;
            Check(PersistLocalNpcTrades(), "initial ledger persisted");
            Check(captureCalls == 1 && encodeCalls == 1 && clientRecoveryWrites == 1, "initial snapshot captured and written");
        }

        private void Receive(NpcTrade reply, NpcTradeCommand command, Guid payment)
        {
            foreach (byte[] packet in NpcTradeWire.Encode(NpcTradeWire.Reply, command, NpcTradeWire.Payload(reply, payment)))
                HandleNpcTradeReply(packet);
        }

        private NpcTradeAction Pending(NpcTrade trade)
        {
            NpcTradeAction pending = new NpcTradeAction { operation = trade.id, payment = trade.payments[0].id,
                action = new NpcGunAction(), deadline = 20f };
            npcTradeActions.Add(pending.action, pending);
            return pending;
        }

        private void Unchanged(NpcTrade authority, NpcTradeCommand command, Guid payment, string label)
        {
            List<NpcTrade> table = npcTrades;
            NpcTrade local = NpcTradeCodec.Find(table, authority.id);
            NpcTrade unrelated = table.Find(delegate(NpcTrade trade) { return trade.id != authority.id; });
            int generation = npcTradeGeneration, persisted = npcTradePersistedGeneration;
            int captures = captureCalls, encodes = encodeCalls, writes = writeAttempts, errors = replyErrors.Count;
            for (int repeat = 0; repeat < 3; repeat++) Receive(authority, command, payment);
            Check(ReferenceEquals(table, npcTrades), label + " preserves ledger table");
            Check(ReferenceEquals(local, NpcTradeCodec.Find(npcTrades, authority.id)), label + " preserves local trade");
            Check(ReferenceEquals(unrelated, NpcTradeCodec.Find(npcTrades, unrelated.id)), label + " preserves unrelated trade");
            Check(npcTradeGeneration == generation && npcTradePersistedGeneration == persisted, label + " preserves generation");
            Check(captureCalls == captures && encodeCalls == encodes, label + " skips recovery capture and encoding");
            Check(writeAttempts == writes, label + " needs no recovery write");
            Check(replyErrors.Count == errors, label + " is accepted without diagnostic");
        }

        private static void CommandChange(NpcTradeCommand command)
        {
            EtgMultiplayerPlugin client = Client();
            NpcTrade local = client.Trade(NpcTradePaymentStage.Reserved, NpcTradeLocalPayment.Waiting, false);
            if (command != NpcTradeCommand.Reserve)
            {
                local.payments[0].authorized = true;
                local.payments[0].local = NpcTradeLocalPayment.Paid;
            }
            if (command == NpcTradeCommand.Result || command == NpcTradeCommand.Claim || command == NpcTradeCommand.Ack)
                NpcTradeCodec.MarkPayment(local, local.payments[0].id, NpcTradePaymentStage.Paid);
            if (command == NpcTradeCommand.Result)
            {
                local.proposedResult = new byte[] { 31, 41, 59 };
                local.rewardX = 6f; local.rewardY = 7f;
            }
            if (command == NpcTradeCommand.Claim || command == NpcTradeCommand.Ack) Result(local);
            if (command == NpcTradeCommand.Ack)
            {
                NpcTradeCodec.CommitClaim(local, client.participantId);
                local.localClaim = NpcTradeLocalClaim.Applied;
            }
            client.Prime(local);
            NpcTrade reply = Authority(local);
            if (command == NpcTradeCommand.Reserve) reply.payments[0].authorized = true;
            if (command == NpcTradeCommand.Payment || command == NpcTradeCommand.Query)
                NpcTradeCodec.MarkPayment(reply, reply.payments[0].id, NpcTradePaymentStage.Paid);
            if (command == NpcTradeCommand.Result) Result(reply);
            if (command == NpcTradeCommand.Claim) NpcTradeCodec.CommitClaim(reply, client.participantId);
            if (command == NpcTradeCommand.Ack) NpcTradeCodec.Acknowledge(reply, client.participantId);
            Guid payment = command == NpcTradeCommand.Reserve || command == NpcTradeCommand.Payment
                ? reply.payments[0].id : Guid.Empty;
            List<NpcTrade> table = client.npcTrades;
            int generation = client.npcTradeGeneration;
            client.Receive(reply, command, payment);
            NpcTrade accepted = NpcTradeCodec.Find(client.npcTrades, reply.id);
            Check(!ReferenceEquals(table, client.npcTrades), command + " replaces changed ledger");
            Check(client.npcTradeGeneration == generation + 1, command + " increments generation once");
            Check(client.npcTradePersistedGeneration == client.npcTradeGeneration, command + " persists new generation");
            Check(client.captureCalls == 2 && client.encodeCalls == 2 && client.clientRecoveryWrites == 2,
                command + " captures and saves changed state once");
            Check(accepted.payments[0].stage == reply.payments[0].stage
                && accepted.payments[0].authorized == reply.payments[0].authorized
                && accepted.payments[0].local == local.payments[0].local, command + " merges payment with local evidence");
            Check(accepted.pickupId == reply.pickupId && accepted.claim == reply.claim
                && accepted.localClaim == local.localClaim, command + " retains result and claim state");
            Check(NpcTradeCodec.Same(accepted.proposedResult, local.proposedResult), command + " preserves native proposal");
            Check(client.replyErrors.Count == 0, command + " has no reply diagnostic");
            client.Unchanged(reply, command, payment, command + " retransmission");
        }

        private static void WaitingAdmission(NpcTradeCommand command, bool alreadyAuthorized)
        {
            EtgMultiplayerPlugin client = Client();
            NpcTrade local = client.Trade(NpcTradePaymentStage.Reserved, NpcTradeLocalPayment.Waiting, alreadyAuthorized);
            client.Prime(local);
            NpcTradeAction pending = client.Pending(local);
            NpcTrade reply = Authority(local);
            reply.payments[0].authorized = true;
            List<NpcTrade> table = client.npcTrades;
            int generation = client.npcTradeGeneration;
            client.Receive(reply, command, pending.payment);
            NpcTrade accepted = NpcTradeCodec.Find(client.npcTrades, local.id);
            Check(ReferenceEquals(table, client.npcTrades) == alreadyAuthorized, "admission replaces table only for new authority");
            Check(accepted.payments[0].authorized && accepted.payments[0].local == NpcTradeLocalPayment.Prepared,
                "actual SetNpcTradeAdmission advances Waiting to Prepared");
            Check(client.npcTradeGeneration == generation + (alreadyAuthorized ? 1 : 2), "admission records only actual transitions");
            Check(!pending.rejected && !pending.nativeStarted && !pending.nativeDebitEntered, "reply prepares without native debit");
            Check(client.captureCalls == 2 && client.npcTradePersistedGeneration == client.npcTradeGeneration,
                "admission persists Prepared evidence");
            Check(client.replyErrors.Count == 0, "admission has no reply diagnostic");
            client.Unchanged(reply, command, pending.payment, "prepared admission retransmission");
        }

        private static void SaveRetry(bool admission)
        {
            EtgMultiplayerPlugin client = Client();
            NpcTrade local = client.Trade(NpcTradePaymentStage.Reserved,
                admission ? NpcTradeLocalPayment.Waiting : NpcTradeLocalPayment.Paid, true);
            client.Prime(local);
            NpcTrade reply = Authority(local);
            NpcTradeAction pending = admission ? client.Pending(local) : null;
            if (!admission) NpcTradeCodec.MarkPayment(reply, reply.payments[0].id, NpcTradePaymentStage.Paid);
            int persisted = client.npcTradePersistedGeneration;
            client.failuresToInject = 1;
            client.Receive(reply, NpcTradeCommand.Query, reply.payments[0].id);
            Check(client.captureCalls == 2 && client.encodeCalls == 2 && client.writeAttempts == 2
                && client.clientRecoveryWrites == 1, "save failure reaches real writer catch after capture");
            Check(client.npcTradePersistedGeneration == persisted && client.npcTradeGeneration > persisted,
                "failed save leaves generation dirty");
            Check(client.recoveryError.Contains("Injected recovery write failure"), "save failure is reported");
            if (admission) Check(!pending.rejected && !pending.nativeStarted
                && NpcTradeCodec.Find(client.npcTrades, local.id).payments[0].local == NpcTradeLocalPayment.Prepared,
                "failed save retains pending Prepared action");
            List<NpcTrade> table = client.npcTrades;
            int generation = client.npcTradeGeneration;
            client.Receive(reply, NpcTradeCommand.Query, reply.payments[0].id);
            Check(ReferenceEquals(table, client.npcTrades) && client.npcTradeGeneration == generation,
                "identical reply retries save without replacing ledger");
            Check(client.captureCalls == 3 && client.encodeCalls == 3 && client.clientRecoveryWrites == 2,
                "identical reply retries snapshot and succeeds");
            Check(client.npcTradePersistedGeneration == generation && client.recoveryError == "", "retry marks durable generation");
            using (BinaryReader reader = new BinaryReader(File.OpenRead(client.clientRecoveryPath)))
            {
                reader.ReadInt32();
                NpcTrade disk = NpcTradeCodec.Find(NpcTradeCodec.Decode(reader.ReadBytes(reader.ReadInt32())), local.id);
                Check(disk != null && (admission ? disk.payments[0].local == NpcTradeLocalPayment.Prepared
                    : disk.payments[0].stage == NpcTradePaymentStage.Paid), "successful retry writes current trade evidence");
            }
            client.Unchanged(reply, NpcTradeCommand.Query, reply.payments[0].id, "post-retry query");
        }

        private static void LocalEvidence()
        {
            EtgMultiplayerPlugin client = Client();
            NpcTrade local = client.Trade(NpcTradePaymentStage.Paid, NpcTradeLocalPayment.Paid, true);
            local.kind = 1;
            NpcTrade reply = Authority(local);
            NpcTradePayment waiting = new NpcTradePayment { id = Guid.NewGuid(), inventoryIndex = 1,
                equipment = new byte[] { 40 }, stage = NpcTradePaymentStage.Reserved, local = NpcTradeLocalPayment.Waiting };
            local.payments.Add(waiting);
            client.Prime(local);
            client.Unchanged(reply, NpcTradeCommand.Query, waiting.id, "query missing unreserved local nonce");
            waiting.local = NpcTradeLocalPayment.Cancelled;
            client.npcTradeGeneration++;
            Check(client.PersistLocalNpcTrades(), "local cancellation persisted");
            client.Unchanged(reply, NpcTradeCommand.Query, waiting.id, "query missing cancelled local nonce");
            NpcTrade reordered = Authority(local);
            reordered.payments.Reverse();
            client.Unchanged(reordered, NpcTradeCommand.Query, Guid.Empty, "payment order has no state change");

            EtgMultiplayerPlugin proposalClient = Client();
            NpcTrade proposal = proposalClient.Trade(NpcTradePaymentStage.Paid, NpcTradeLocalPayment.Paid, true);
            proposal.proposedResult = new byte[] { 31, 41, 59 }; proposal.rewardX = 6f; proposal.rewardY = 7f;
            proposalClient.Prime(proposal);
            NpcTrade withoutProposal = Authority(proposal);
            withoutProposal.rewardX = 0f; withoutProposal.rewardY = 0f;
            proposalClient.Unchanged(withoutProposal, NpcTradeCommand.Query, Guid.Empty, "local proposal retained after merge");

            EtgMultiplayerPlugin authorizationClient = Client();
            NpcTrade prepared = authorizationClient.Trade(NpcTradePaymentStage.Reserved, NpcTradeLocalPayment.Prepared, true);
            authorizationClient.Prime(prepared);
            NpcTrade withoutAuthorization = Authority(prepared);
            withoutAuthorization.payments[0].authorized = false;
            authorizationClient.Unchanged(withoutAuthorization, NpcTradeCommand.Query, Guid.Empty, "local authorization retained");
        }

        private static void QueryFieldChanges()
        {
            for (int field = 0; field < 5; field++)
            {
                EtgMultiplayerPlugin client = Client();
                NpcTrade local = client.Trade(NpcTradePaymentStage.Reserved, NpcTradeLocalPayment.Waiting, false);
                client.Prime(local);
                NpcTrade reply = Authority(local);
                if (field == 0) reply.payments[0].authorized = true;
                if (field == 1) reply.rewardX = 8f;
                if (field == 2) reply.rewardY = 9f;
                if (field == 3) reply.proposedResult = new byte[] { 72 };
                if (field == 4) reply.payments.Add(new NpcTradePayment { id = Guid.NewGuid(), inventoryIndex = 1,
                    equipment = new byte[] { 80 }, stage = NpcTradePaymentStage.Cancelled, local = NpcTradeLocalPayment.Cancelled });
                List<NpcTrade> table = client.npcTrades;
                int generation = client.npcTradeGeneration;
                client.Receive(reply, NpcTradeCommand.Query, Guid.Empty);
                NpcTrade accepted = NpcTradeCodec.Find(client.npcTrades, local.id);
                Check(!ReferenceEquals(table, client.npcTrades) && client.npcTradeGeneration == generation + 1,
                    "query state field " + field + " updates table and generation");
                Check(accepted.payments[0].authorized == reply.payments[0].authorized && accepted.rewardX == reply.rewardX
                    && accepted.rewardY == reply.rewardY && accepted.payments.Count == reply.payments.Count
                    && NpcTradeCodec.Same(accepted.proposedResult, reply.proposedResult), "query field stored");
                Check(client.captureCalls == 2 && client.clientRecoveryWrites == 2 && client.replyErrors.Count == 0,
                    "query field persisted");
                client.Unchanged(reply, NpcTradeCommand.Query, Guid.Empty, "query field retransmission " + field);
            }
        }

        private static void PaymentSettlement()
        {
            foreach (NpcTradePaymentStage settled in new[] { NpcTradePaymentStage.Paid, NpcTradePaymentStage.Cancelled })
            {
                EtgMultiplayerPlugin client = Client();
                NpcTrade local = client.Trade(settled == NpcTradePaymentStage.Paid
                    ? NpcTradePaymentStage.Uncertain : NpcTradePaymentStage.Reserved,
                    settled == NpcTradePaymentStage.Paid ? NpcTradeLocalPayment.Paid : NpcTradeLocalPayment.Cancelled, true);
                client.Prime(local);
                NpcTrade reply = Authority(local);
                NpcTradeCodec.MarkPayment(reply, reply.payments[0].id, settled);
                int generation = client.npcTradeGeneration;
                client.Receive(reply, NpcTradeCommand.Payment, reply.payments[0].id);
                Check(NpcTradeCodec.Find(client.npcTrades, local.id).payments[0].stage == settled
                    && client.npcTradeGeneration == generation + 1 && client.captureCalls == 2
                    && client.replyErrors.Count == 0, "payment settles " + settled + " with existing ledger rule");
                client.Unchanged(reply, NpcTradeCommand.Payment, reply.payments[0].id, "settled receipt " + settled);
            }
        }

        private static void RejectedReply(string label, Action<NpcTrade> changeLocal, Action<NpcTrade> changeReply, bool diagnostic)
        {
            EtgMultiplayerPlugin client = Client();
            NpcTrade local = client.Trade(NpcTradePaymentStage.Paid, NpcTradeLocalPayment.Paid, true);
            changeLocal(local);
            client.Prime(local);
            NpcTrade reply = Authority(local);
            changeReply(reply);
            List<NpcTrade> table = client.npcTrades;
            int generation = client.npcTradeGeneration;
            client.Receive(reply, NpcTradeCommand.Query, Guid.Empty);
            Check(ReferenceEquals(table, client.npcTrades) && client.npcTradeGeneration == generation,
                label + " does not install rejected reply");
            Check(client.captureCalls == 1 && client.encodeCalls == 1 && client.clientRecoveryWrites == 1,
                label + " does not snapshot rejected reply");
            Check((client.replyErrors.Count > 0) == diagnostic, label + " preserves existing rejection path");
        }

        private static void Conflicts()
        {
            Action<NpcTrade> none = delegate { };
            string[] identities = { "id", "host", "participant", "branch", "service", "epoch", "floor", "kind", "reusable", "x", "y" };
            for (int field = 0; field < identities.Length; field++)
            {
                int selected = field;
                RejectedReply("identity " + identities[field], none, delegate(NpcTrade reply) {
                    switch (selected)
                    {
                        case 0: reply.id = Guid.NewGuid(); break;
                        case 1: reply.host = Guid.NewGuid(); break;
                        case 2: reply.participant = Guid.NewGuid(); break;
                        case 3: reply.branch = Guid.NewGuid(); break;
                        case 4: reply.service = Guid.NewGuid(); break;
                        case 5: reply.epoch++; break;
                        case 6: reply.floor--; break;
                        case 7: reply.kind = 2; break;
                        case 8: reply.reusable = false; break;
                        case 9: reply.x++; break;
                        case 10: reply.y++; break;
                    }
                }, false);
            }
            RejectedReply("payment equipment", none, delegate(NpcTrade reply) { reply.payments[0].equipment[0]++; }, false);
            RejectedReply("payment slot", none, delegate(NpcTrade reply) { reply.payments[0].inventoryIndex++; }, false);
            RejectedReply("payment nonce", none, delegate(NpcTrade reply) { reply.payments[0].id = Guid.NewGuid(); }, false);
            RejectedReply("paid to reserved", none, delegate(NpcTrade reply) { reply.payments[0].stage = NpcTradePaymentStage.Reserved; }, true);
            RejectedReply("paid to cancelled", none, delegate(NpcTrade reply) { reply.payments[0].stage = NpcTradePaymentStage.Cancelled; }, true);
            RejectedReply("cancelled to paid", delegate(NpcTrade local) {
                local.payments[0].stage = NpcTradePaymentStage.Cancelled; local.payments[0].local = NpcTradeLocalPayment.Cancelled;
            }, delegate(NpcTrade reply) { reply.payments[0].stage = NpcTradePaymentStage.Paid; }, true);
            RejectedReply("uncertain to reserved", delegate(NpcTrade local) {
                local.payments[0].stage = NpcTradePaymentStage.Uncertain; local.payments[0].local = NpcTradeLocalPayment.Uncertain;
            }, delegate(NpcTrade reply) { reply.payments[0].stage = NpcTradePaymentStage.Reserved; }, true);
            RejectedReply("host local evidence exceeds client", delegate(NpcTrade local) {
                local.payments[0].stage = NpcTradePaymentStage.Reserved; local.payments[0].local = NpcTradeLocalPayment.Prepared;
            }, delegate(NpcTrade reply) { reply.payments[0].local = NpcTradeLocalPayment.Paid; }, true);
            RejectedReply("result removed", Result, delegate(NpcTrade reply) { reply.result = null; reply.pickupId = 0; }, true);
            RejectedReply("result replaced", Result, delegate(NpcTrade reply) { reply.result[0]++; }, true);
            RejectedReply("pickup replaced", Result, delegate(NpcTrade reply) { reply.pickupId++; }, true);
            RejectedReply("result moved", Result, delegate(NpcTrade reply) { reply.rewardX++; }, true);
            RejectedReply("claim regression", delegate(NpcTrade local) {
                Result(local); NpcTradeCodec.CommitClaim(local, local.participant); NpcTradeCodec.Acknowledge(local, local.participant);
            }, delegate(NpcTrade reply) { reply.claim = NpcTradeClaim.Committed; }, true);
            RejectedReply("claim evidence regression", delegate(NpcTrade local) {
                Result(local); NpcTradeCodec.CommitClaim(local, local.participant);
            }, delegate(NpcTrade reply) { reply.localClaim = NpcTradeLocalClaim.Applied; }, true);
            RejectedReply("native proposal conflict", delegate(NpcTrade local) {
                local.proposedResult = new byte[] { 99 }; local.rewardX = 6f; local.rewardY = 7f;
            }, Result, false);
        }

        private static void DeferredAndRefused()
        {
            foreach (NpcTradeCommand command in new[] { NpcTradeCommand.Deferred, NpcTradeCommand.Rejected, NpcTradeCommand.CapacityRefused })
            {
                EtgMultiplayerPlugin client = Client();
                NpcTrade local = client.Trade(NpcTradePaymentStage.Reserved, NpcTradeLocalPayment.Waiting, false);
                client.Prime(local);
                NpcTradeAction pending = client.Pending(local);
                client.Receive(Authority(local), command, pending.payment);
                Check(pending.rejected == (command != NpcTradeCommand.Deferred), command + " preserves action decision");
                Check(local.payments[0].local == (command == NpcTradeCommand.Deferred
                    ? NpcTradeLocalPayment.Waiting : NpcTradeLocalPayment.Cancelled), command + " preserves local payment decision");
                Check(local.payments[0].stage == (command == NpcTradeCommand.CapacityRefused
                    ? NpcTradePaymentStage.Cancelled : NpcTradePaymentStage.Reserved), command + " preserves authority decision");
                Check(client.captureCalls == 1 && client.replyErrors.Count == 0, command + " bypasses merge and snapshot");
            }
            EtgMultiplayerPlugin enteredClient = Client();
            NpcTrade entered = enteredClient.Trade(NpcTradePaymentStage.Reserved, NpcTradeLocalPayment.Executing, true);
            enteredClient.Prime(entered);
            NpcTradeAction active = enteredClient.Pending(entered);
            active.nativeStarted = true; active.nativeDebitEntered = true;
            enteredClient.Receive(Authority(entered), NpcTradeCommand.Rejected, active.payment);
            Check(!active.rejected && entered.payments[0].local == NpcTradeLocalPayment.Executing,
                "rejection cannot cancel an entered native debit");
        }

        private static void DirtyAndBlocked()
        {
            EtgMultiplayerPlugin client = Client();
            NpcTrade local = client.Trade(NpcTradePaymentStage.Paid, NpcTradeLocalPayment.Paid, true);
            Result(local); NpcTradeCodec.CommitClaim(local, client.participantId);
            client.Prime(local);
            local.localClaim = NpcTradeLocalClaim.Applied;
            client.npcTradeGeneration++;
            List<NpcTrade> table = client.npcTrades;
            int generation = client.npcTradeGeneration;
            NpcTrade reply = Authority(local);
            client.localUsable = false;
            client.Receive(reply, NpcTradeCommand.Query, Guid.Empty);
            Check(ReferenceEquals(table, client.npcTrades) && client.npcTradeGeneration == generation
                && client.captureCalls == 1 && client.npcTradePersistedGeneration != generation,
                "blocked storage preserves dirty local evidence without table churn");
            client.localUsable = true;
            client.Receive(reply, NpcTradeCommand.Query, Guid.Empty);
            Check(ReferenceEquals(table, client.npcTrades) && client.npcTradeGeneration == generation
                && client.captureCalls == 2 && client.npcTradePersistedGeneration == generation,
                "unchanged reply persists local evidence when storage returns");
            client.Unchanged(reply, NpcTradeCommand.Query, Guid.Empty, "durable local claim evidence");

            client.npcTradeGeneration++;
            client.afterWrite = delegate { client.npcTradeGeneration++; };
            client.lastClientJournalBytes = null;
            client.Receive(reply, NpcTradeCommand.Query, Guid.Empty);
            Check(client.npcTradePersistedGeneration != client.npcTradeGeneration, "post-write generation change remains dirty");
            generation = client.npcTradeGeneration;
            int writes = client.clientRecoveryWrites, captures = client.captureCalls;
            client.Receive(reply, NpcTradeCommand.Query, Guid.Empty);
            Check(client.npcTradePersistedGeneration == generation && client.npcTradeGeneration == generation
                && client.captureCalls == captures + 1 && client.clientRecoveryWrites == writes,
                "dirty generation retries capture while real recovery writer elides unchanged bytes");
        }

        private static void FragmentedReply()
        {
            EtgMultiplayerPlugin client = Client();
            NpcTrade local = client.Trade(NpcTradePaymentStage.Paid, NpcTradeLocalPayment.Paid, true);
            local.payments[0].equipment = new byte[2500];
            Result(local);
            client.Prime(local);
            NpcTrade reply = Authority(local);
            List<byte[]> packets = NpcTradeWire.Encode(NpcTradeWire.Reply, NpcTradeCommand.Query, NpcTradeWire.Payload(reply, Guid.Empty));
            List<NpcTrade> table = client.npcTrades;
            int generation = client.npcTradeGeneration;
            for (int index = packets.Count - 1; index >= 0; index--) client.HandleNpcTradeReply(packets[index]);
            foreach (byte[] packet in packets) client.HandleNpcTradeReply(packet);
            Check(packets.Count > 1 && ReferenceEquals(table, client.npcTrades) && client.npcTradeGeneration == generation,
                "actual inbox reassembles repeated Query without changing table");
            Check(client.captureCalls == 1 && client.encodeCalls == 1 && client.replyErrors.Count == 0,
                "fragmented unchanged Query does not capture snapshot");
        }

        public static int Main(string[] arguments)
        {
            if (arguments.Length != 1) throw new ArgumentException("Private fixture directory required.");
            fixtureRoot = Path.GetFullPath(arguments[0]);
            Directory.CreateDirectory(fixtureRoot);
            foreach (NpcTradeCommand command in new[] { NpcTradeCommand.Reserve, NpcTradeCommand.Payment, NpcTradeCommand.Result,
                NpcTradeCommand.Claim, NpcTradeCommand.Ack, NpcTradeCommand.Query })
            {
                NpcTradeCommand selected = command;
                Run("changed-and-repeated-" + command, delegate { CommandChange(selected); });
            }
            foreach (NpcTradeCommand command in new[] { NpcTradeCommand.Reserve, NpcTradeCommand.Query })
            {
                NpcTradeCommand selected = command;
                Run("already-authorized-" + command, delegate { WaitingAdmission(selected, true); });
                Run("new-authority-" + command, delegate { WaitingAdmission(selected, false); });
            }
            Run("payment-save-retry", delegate { SaveRetry(false); });
            Run("admission-save-retry", delegate { SaveRetry(true); });
            Run("local-evidence", LocalEvidence);
            Run("query-state-fields", QueryFieldChanges);
            Run("payment-settlement", PaymentSettlement);
            Run("old-and-conflicting-replies", Conflicts);
            Run("deferred-and-refused", DeferredAndRefused);
            Run("dirty-and-blocked-storage", DirtyAndBlocked);
            Run("fragmented-query", FragmentedReply);
            Console.WriteLine("NPC-REPLIES cases=" + cases + " checks=" + checks + " failures=" + failures
                + " nativeUnity=false realTransport=false recoveryCaptureAndCodec=fixture tradeLedgerAndWire=production");
            return failures == 0 ? 0 : 1;
        }
    }
}
