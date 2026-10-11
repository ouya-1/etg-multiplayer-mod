using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// This adds fault schedules to the existing clearly labelled native environment.
// Ledger, request/reply handlers, admission, retry/maintenance, reward gates and
// acquisition bodies are extracted unchanged from product sources by the runner.
// No Unity, Steam, actual loot RNG, installed plugin or user recovery file runs here.
public class EphemeralObject { public enum EphemeralPriority { Critical } }
public partial class Gun
{
    public static int fixtureDrops;
    public DebrisObject DropGun(float height) { fixtureDrops++; return new DebrisObject(); }
}
public static class NpcTransactionResultRegressionMain
{
    public static int Main(string[] args) { return EtgMultiplayer.EtgMultiplayerPlugin.RunNpcTransactionResultRegressions(args); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class NpcRewardOrigin
        {
            public Guid operation;
            public PickupObject pickup;
            public DebrisObject debris;
            public bool current = true;
        }
        private sealed partial class NpcRewardDelivery
        {
            public NpcRewardOrigin origin;
            public DebrisObject grounded;
        }
        private readonly Dictionary<PickupObject, NpcRewardDelivery> npcRewardDeliveries = new Dictionary<PickupObject, NpcRewardDelivery>();
        private float npcTradeMaintenanceAt;
        private int npcTradeTickCursor;
        private static bool NpcRewardOriginCurrent(NpcRewardOrigin origin) { return origin != null && origin.current; }
        partial void AuthorizedNpcRewardGate(PickupObject pickup, ref bool handled, ref bool blocked);
        partial void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled);

        private static int transactionFailures;
        private static void TransactionCase(string name, Action test)
        {
            int before = checks;
            try { test(); Console.WriteLine("PASS case=" + name + " checks=" + (checks - before)); }
            catch (Exception error)
            {
                transactionFailures++;
                Console.Error.WriteLine("FAIL case=" + name + " checks=" + (checks - before) + " " + error);
            }
        }
        private static void SetNativeProposal(EtgMultiplayerPlugin client, NpcTrade trade, int pickup, bool merged)
        {
            RecoveryEquipment equipment = new RecoveryEquipment { state = new PickupState { pickupId = pickup } };
            if (merged) { equipment.mergedGuns.Add(40); equipment.state.mergedGunIds.Add(40); }
            trade.proposedResult = EncodeNpcTradeEquipment(equipment); trade.rewardX = trade.x; trade.rewardY = trade.y;
            client.npcTradeGeneration++; Check(client.PersistLocalNpcTrades(), "fixed native proposal persisted before transmission");
        }
        private static void DeliverRequestsAndLoseReplies(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client)
        {
            client.Switch();
            for (int i = 0; i < 64 && client.npcTradeOutgoing.Count != 0; i++) client.TickNpcTradeNetwork();
            Check(client.npcTradeOutgoing.Count == 0, "bounded fixture request drain");
            foreach (byte[] packet in client.sent.ToArray()) { host.Switch(); host.HandleNpcTradeRequest(packet, new PeerHandle(1)); }
            client.sent.Clear(); host.Switch();
            for (int i = 0; i < 64 && host.npcTradeOutgoing.Count != 0; i++) host.TickNpcTradeNetwork();
            Check(host.sent.Count != 0 && host.npcTradeOutgoing.Count == 0, "host reply really produced then deliberately lost");
            host.sent.Clear(); client.Switch();
        }
        private static NpcTrade FinishByMaintenance(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, Guid operation)
        {
            client.Switch(); NpcTrade trade = NpcTradeCodec.Find(client.npcTrades, operation);
            client.RetryNpcTrade(trade);
            NpcTradeReward runtime = client.npcTradeRewards[operation];
            Check(runtime.pickup != null && runtime.debris != null, "product maintenance materializes fixed unclaimed reward");
            bool handled = false;
            client.FilterAuthorizedNpcPickup(runtime.pickup, client.world.PrimaryPlayer, ref handled);
            Check(handled && runtime.claimRequested && client.nativeGrants == 0, "native pickup interception requests host claim, not local grant");
            Time.unscaledTime += 2; client.RetryNpcTrade(trade); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, operation);
            Check(trade.claim == NpcTradeClaim.Committed, "maintenance obtains host claim commit");
            Time.unscaledTime += 2; client.RetryNpcTrade(trade); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, operation);
            Check(trade.localClaim == NpcTradeLocalClaim.Applied && trade.claim == NpcTradeClaim.Acknowledged,
                "maintenance persists acquisition and host ACK end to end");
            for (int i = 0; i < 8; i++) { Time.unscaledTime += 2; client.TickNpcTransactions(); Pump(host, client); }
            Check(client.nativeGrants == 1 && host.nativeGrants == 0 && host.nativeDebits == 0,
                "repeated ticks never give host duplicate native authority or rerun recipient reward");
            return NpcTradeCodec.Find(client.npcTrades, operation);
        }
        private static void LostResultAfterServiceDisappears()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = Pay(host, client, client.NewTrade(2));
            client.AddTicket(trade); client.npcTradeGeneration++; trade = Pay(host, client, trade);
            client.world.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 60 });
            client.AddTicket(trade); client.npcTradeGeneration++; trade = Pay(host, client, trade);
            Check(client.nativeDebits == 3 && !trade.reusable, "variable-count one-shot service paid exactly nominated three inputs");
            SetNativeProposal(client, trade, 30, true);
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Result, Guid.Empty);
            DeliverRequestsAndLoseReplies(host, client);
            Check(NpcTradeCodec.Find(host.npcTrades, trade.id).result != null && trade.result == null,
                "host committed immutable result while recipient lost only the result receipt");
            host.nativeAdmits = false; // the original one-shot owner is no longer resolvable
            Time.unscaledTime += 2; client.RetryNpcTrade(trade); Pump(host, client);
            trade = NpcTradeCodec.Find(client.npcTrades, trade.id);
            Check(trade.result != null, "committed result replay must not require a surviving native service");
            int writes = host.writes;
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Result, Guid.Empty); Pump(host, client);
            Check(host.nextPickupNetId == 201 && host.writes == writes, "identical result replay is a read-only immutable lookup");
            trade = FinishByMaintenance(host, client, trade.id);
            Check(client.nativeDebits == 3 && client.world.PrimaryPlayer.inventory.AllGuns.Count == 1
                && client.world.PrimaryPlayer.CurrentGun.DuctTapeMergedGunIDs.SequenceEqual(new int[] { 40 }),
                "lost receipt plus owner disappearance preserves debit count and merged fixed reward");
        }
        private static void CommittedResultAcrossFloorAndInventoryMismatch()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = Offer(host, client, Pay(host, client, client.NewTrade(3)), false);
            host.Switch(); int writes = host.writes;
            host.hostFloorCounter++; host.world.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = 55 });
            host.npcTradeLoadedBranch = Guid.Empty;
            Check(host.EnsureNpcHostTransactions() && host.npcTradeHostInventoryMismatch, "real reader detects mixed-vintage floor/inventory");
            host.nativeAdmits = false;
            NpcTrade replay = host.ProcessNpcTradeCommand(trade, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1);
            Check(replay != null && NpcTradeCodec.Same(replay.result, trade.result),
                "immutable result replay survives later floor and mixed-vintage inventory without a new mutation");
            Check(host.writes == writes && host.nextPickupNetId == 201, "replay never rewrites mismatched inventory or allocates a reward ID");
            NpcTrade conflict = NpcTradeCodec.Copy(trade);
            conflict.result = null; conflict.pickupId = 0; // a delayed proposal-only request, not a malformed journal
            conflict.proposedResult[0] ^= 1;
            Check(host.ProcessNpcTradeCommand(conflict, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1) == null,
                "unavailable owner never permits a conflicting result replay");
            conflict = NpcTradeCodec.Copy(trade); conflict.rewardX += 1;
            Check(host.ProcessNpcTradeCommand(conflict, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1) == null,
                "replayed result position is immutable too");
            Check(host.ProcessNpcTradeCommand(trade, NpcTradeCommand.Result, Guid.Empty, Guid.NewGuid(), 1) == null,
                "read-only replay retains authenticated participant binding");
        }
        private static void ProposalCannotBeReplacedAtCommit()
        {
            EtgMultiplayerPlugin client = Pair()[1]; NpcTrade trade = client.NewTrade(3);
            NpcTradePayment payment = trade.payments[0]; payment.authorized = true;
            payment.stage = NpcTradePaymentStage.Paid; payment.local = NpcTradeLocalPayment.Paid;
            SetNativeProposal(client, trade, 30, false);
            byte[] original = (byte[])trade.proposedResult.Clone();
            byte[] changed = EncodeNpcTradeEquipment(new RecoveryEquipment { state = new PickupState { pickupId = 31 } });
            Refuses(delegate { NpcTradeCodec.CommitResult(trade, 200, changed, trade.rewardX, trade.rewardY); },
                "host result cannot replace an already captured native proposal");
            Check(trade.result == null && trade.pickupId == 0 && NpcTradeCodec.Same(original, trade.proposedResult),
                "failed conflicting commit leaves original operation untouched");
            NpcTradeCodec.CommitResult(trade, 200, original, trade.rewardX, trade.rewardY);
            NpcTrade invalid = NpcTradeCodec.Copy(trade); invalid.proposedResult = changed;
            Refuses(delegate { NpcTradeCodec.Encode(new List<NpcTrade> { invalid }); },
                "durable journal and wire reject contradictory native and committed result descriptors");
        }
        private static void ProposalClosesFurtherDebitAdmission()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = Pay(host, client, client.NewTrade(2)); SetNativeProposal(client, trade, 30, false);
            Check(!NpcTradeCodec.CanAppendPayment(trade), "captured evil-muncher result freezes its payment recipe before host receipt");
            NpcTradeAction pending = client.PrepareAction(trade, Guid.Empty); pending.awaitingPriorAuthority = true;
            int payments = trade.payments.Count, debits = client.nativeDebits;
            client.TickNpcTradeActions();
            Check(pending.rejected && pending.payment == Guid.Empty && client.npcTrades[0].payments.Count == payments
                && client.nativeDebits == debits, "delayed admission cannot append a nonce or debit after native result capture");
        }
        private static void ResultBeforePaymentThenConflictingDuplicates()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = client.NewTrade(3); Guid payment = trade.payments[0].id;
            client.PrepareAction(trade, payment); client.PersistLocalNpcTrades();
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Reserve, payment); Pump(host, client);
            NpcTrade reserved = NpcTradeCodec.Copy(client.npcTrades[0]);
            client.TickNpcTradeActions(); trade = client.npcTrades[0];
            SetNativeProposal(client, trade, 30, false);
            client.QueueNpcTradeRequest(trade, NpcTradeCommand.Result, Guid.Empty); Pump(host, client);
            Check(client.nativeDebits == 1 && trade.result == null && host.npcTrades[0].result == null,
                "result arriving before payment evidence never creates a free reward or retries native debit");
            Time.unscaledTime += 2; client.RetryNpcTrade(trade); Pump(host, client);
            trade = client.npcTrades[0]; Time.unscaledTime += 2; client.RetryNpcTrade(trade); Pump(host, client);
            trade = client.npcTrades[0]; Check(trade.result != null, "receipt maintenance recovers reordered result/payment");
            trade = FinishByMaintenance(host, client, trade.id);
            byte[] stable = NpcTradeCodec.Encode(client.npcTrades); int debits = client.nativeDebits, grants = client.nativeGrants;
            foreach (byte[] packet in NpcTradeWire.Encode(NpcTradeWire.Reply, NpcTradeCommand.Reserve,
                NpcTradeWire.Payload(reserved, payment))) client.HandleNpcTradeReply(packet);
            Check(NpcTradeCodec.Same(stable, NpcTradeCodec.Encode(client.npcTrades)), "late reserve reply cannot regress applied/ACK state");
            NpcTrade conflicting = NpcTradeCodec.Copy(trade); conflicting.payments[0].equipment[0] ^= 1;
            host.Switch();
            Check(host.ProcessNpcTradeCommand(conflicting, NpcTradeCommand.Result, Guid.Empty, client.participantId, 1) == null,
                "duplicate operation with a conflicting debit receipt is refused");
            client.Switch(); client.TickNpcTransactions();
            Check(client.nativeDebits == debits && client.nativeGrants == grants, "reordered/conflicting duplicates cannot mutate inventory twice");
        }
        private static void UncertainNativeIsAnExplicitException()
        {
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], client = pair[1];
            NpcTrade trade = CommitClaim(host, client, Offer(host, client, Pay(host, client, client.NewTrade(3)), false));
            client.recordReceipt = false; // exact inserted instance witness is deliberately unavailable
            for (int i = 0; i < 6; i++) { Time.unscaledTime += 2; client.TickNpcTransactions(); Pump(host, client); }
            Check(client.nativeGrants == 1 && trade.localClaim == NpcTradeLocalClaim.Prepared,
                "unknown insertion outcome stays prepared, never guessed applied or repeated");
            Refuses(delegate { client.CaptureLocalNpcTrades(); }, "unknown native mutation cannot persist a mixed inventory/claim image");
            client.world.Dungeon = new object();
            for (int i = 0; i < 4; i++) { Time.unscaledTime += 2; client.TickNpcTransactions(); }
            Check(client.nativeGrants == 1, "owner/world disappearance does not clear an unknown native attempt into fresh permission");
        }
        private static void CoherentRecoveryReplaysOnlyMissingGrant()
        {
            // Preserve original preimage and early-drop assertions, then exercise actual maintenance on a fresh restored world.
            EtgMultiplayerPlugin[] pair = Pair(); EtgMultiplayerPlugin host = pair[0], crashed = pair[1];
            NpcTrade trade = CommitClaim(host, crashed, Offer(host, crashed, Pay(host, crashed, crashed.NewTrade(3)), true));
            NpcTradeReward runtime = crashed.CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
            crashed.duringGrant = delegate { crashed.failWrite = true; };
            Check(!crashed.FinishNpcTradeClaim(trade, runtime) && crashed.nativeGrants == 1,
                "failure preserves the coherent pre-grant journal instead of publishing post-grant inventory alone");
            EtgMultiplayerPlugin restored = new EtgMultiplayerPlugin { IsClient = true, participantId = crashed.participantId,
                branch = crashed.branch, incomeBranchAuthority = crashed.incomeBranchAuthority, other = host,
                recoveryDirectory = Path.Combine(fixtureRoot, Guid.NewGuid().ToString("N")) };
            Directory.CreateDirectory(restored.recoveryDirectory); host.other = restored; restored.Switch();
            foreach (int id in crashed.clientDiskGuns) restored.world.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId = id });
            restored.RestoreLocalNpcTrades(crashed.clientDisk);
            for (int i = 0; i < 8; i++) { Time.unscaledTime += 2; restored.TickNpcTransactions(); Pump(host, restored); }
            trade = restored.npcTrades[0];
            Check(restored.nativeGrants == 1 && restored.nativeDebits == 0
                && restored.world.PrimaryPlayer.inventory.AllGuns.Count(g => g.PickupObjectId == 30) == 1
                && trade.localClaim == NpcTradeLocalClaim.Applied && trade.claim == NpcTradeClaim.Acknowledged,
                "restored maintenance grants only the missing fixed result and commits ACK without re-debit");
            restored.RestoreLocalNpcTrades(restored.clientDisk); restored.ResetNpcTradeRuntime();
            for (int i = 0; i < 3; i++) { Time.unscaledTime += 2; restored.TickNpcTransactions(); Pump(host, restored); }
            Check(restored.nativeGrants == 1, "duplicate recovery installation of applied receipt cannot replay reward");
        }
        public static int RunNpcTransactionResultRegressions(string[] args)
        {
            fixtureRoot = args[0]; Directory.CreateDirectory(fixtureRoot); checks = 0; transactionFailures = 0;
            TransactionCase("lost-result-owner-disappears", LostResultAfterServiceDisappears);
            TransactionCase("immutable-result-later-floor", CommittedResultAcrossFloorAndInventoryMismatch);
            TransactionCase("native-proposal-immutable", ProposalCannotBeReplacedAtCommit);
            TransactionCase("proposal-freezes-debits", ProposalClosesFurtherDebitAdmission);
            TransactionCase("reordered-payment-result-conflicts", ResultBeforePaymentThenConflictingDuplicates);
            TransactionCase("explicit-uncertain-native-exception", UncertainNativeIsAnExplicitException);
            TransactionCase("coherent-recovery-maintenance", CoherentRecoveryReplaysOnlyMissingGrant);
            Console.WriteLine("NPC_TRANSACTION_RESULT checks=" + checks + " failures=" + transactionFailures
                + " nativeUnity=false realTransport=false nativePredicatesFixture=true");
            return transactionFailures == 0 ? 0 : 1;
        }
    }
}
