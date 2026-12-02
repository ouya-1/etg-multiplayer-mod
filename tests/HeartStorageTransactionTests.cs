// Compile the entire actual HeartStorage and Wire sources with this partial, not extracted algorithms.
// ORIGINAL_HEART_STORAGE adapts only the 14/18-byte wire boundary and absent diagnostic slot watermarks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace UnityEngine
{
    // Conditional native boundary: identities and an explicitly advanced unscaled clock, not Unity execution.
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public int GetInstanceID() { return id; }
    }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator { public class Dungeon : UnityEngine.Object { } }
namespace HarmonyLib
{
    // Conditional hook boundary only; no Harmony installation or native postfix execution is claimed.
    public sealed class HarmonyMethod { public HarmonyMethod(MethodInfo method) { } }
    public sealed class Harmony
    {
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod finalizer = null) { }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        { return type.GetMethod(name, parameters); }
    }
}
public class PickupObject : UnityEngine.Object { }
public sealed class HealthPickup : PickupObject { public float healAmount; public float armorAmount; }
public sealed class HealthHaver
{
    public float percentage = 1f;
    public float GetCurrentHealthPercentage() { return percentage; }
}
public sealed class PlayerController { public HealthHaver healthHaver = new HealthHaver(); }
public static class HeartDispenser
{
    public static bool DispenserOnFloor;
    public static int CurrentHalfHeartsStored;
    public static void ClearPerLevelData() { CurrentHalfHeartsStored = 0; DispenserOnFloor = false; }
}
public sealed class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public Dungeonator.Dungeon Dungeon;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Conditional World/peer boundary: already-admitted floor payloads, assigned connections and
        // queues retaining the exact product packet objects. No envelope, session or Steam test is implied.
        private const byte ProtocolRevision = 255;
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted, TransportReady, HasManualPeer;
        private byte mySlot;
        private sealed class Peer { public int assignedSlot; }
        private Peer manualPeer;
        private sealed class NetPickup { public int netId; public bool claimed; public PickupObject pickup; public int groundObjectId; public Guid owner; }
#if SCOPED_HEART_STORAGE
        private bool verboseLogs;
        private uint heartLastNativeWithdrawTxn;
        private sealed class PendingDrop { public int state; public PendingDrop escrow; public PickupObject pickup; }
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private readonly Dictionary<ulong, int> heartStoragePaidDrops = new Dictionary<ulong, int>();
        private readonly HashSet<object> pendingHeartStorageDropSpawns = new HashSet<object>();
        private readonly Dictionary<int, int> heartStorageDropSources = new Dictionary<int, int>();
        private void InstallHeartStorageDropHooks(HarmonyLib.Harmony harmony) { throw new InvalidOperationException("Native hook boundary"); }
        private Guid ParticipantForSlot(int slot) { throw new InvalidOperationException("Fixture does not admit owned ground pickups"); }
        private bool IsHeartStorageDrop(int state) { throw new InvalidOperationException("Native escrow boundary"); }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { throw new InvalidOperationException("Native escrow boundary"); }
#endif
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private int removals;
        private byte lastWinner;
        private void SendWorldPacket(byte[] packet, Peer peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcasts.Add(packet); }
        private void LogBoth(string message) { Console.WriteLine("PRODUCT " + message); }
        // Ground removal is a counted fake boundary. Actual Pickup/Currency/World side effects are NOTRUN.
        private void CommitHostPickup(NetPickup entry, byte winner)
        {
            entry.claimed = true;
            netPickupsById.Remove(entry.netId);
            netPickupsByObject.Remove(entry.groundObjectId);
            removals++;
            lastWinner = winner;
        }

        private sealed class Observation
        {
            public string name, detail;
            public bool passed;
        }
        private static readonly List<Observation> checks = new List<Observation>();
        private static readonly List<string> failures = new List<string>();
        private static void Check(string name, bool passed, string detail)
        {
            checks.Add(new Observation { name = name, passed = passed, detail = detail });
            if (!passed) failures.Add(name);
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name + " | " + detail);
        }
        private static void Run(string name, Action scenario)
        {
            // Every scenario runs even when an earlier assertion fails, including the original controls.
            UnityEngine.Time.unscaledTime = 0f;
            HeartDispenser.DispenserOnFloor = true;
            HeartDispenser.CurrentHalfHeartsStored = 0;
            GameManager.HasInstance = false;
            GameManager.Instance = null;
            HeartStorageAuthorityEnabled = true;
            try { scenario(); }
            catch (Exception error) { Check(name + ".exception", false, error.ToString()); }
        }
        private static EtgMultiplayerPlugin Host()
        {
            return new EtgMultiplayerPlugin { hosting = true, sessionStarted = true,
                TransportReady = true, HasManualPeer = true };
        }
        private static EtgMultiplayerPlugin Client(byte slot)
        {
            return new EtgMultiplayerPlugin { IsClient = true, mySlot = slot, sessionStarted = true,
                TransportReady = true, HasManualPeer = true, manualPeer = new Peer { assignedSlot = slot } };
        }
        private static HealthPickup Ground(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, int netId, float heal)
        {
            HealthPickup pickup = new HealthPickup { healAmount = heal };
            NetPickup entry = new NetPickup { netId = netId, pickup = pickup, groundObjectId = pickup.GetInstanceID() };
            host.netPickupsById[netId] = entry;
            host.netPickupsByObject[entry.groundObjectId] = entry;
            client.netPickupsByObject[pickup.GetInstanceID()] = entry;
            return pickup;
        }

        private static void SameGroundDifferentTransaction()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1), c = Client(2);
            HealthPickup pickup = Ground(host, b, 181, 0.5f);
            c.netPickupsByObject[pickup.GetInstanceID()] = host.netPickupsById[181];
            PlayerController player = new PlayerController();
            b.RequestHeartDeposit(pickup, player);
            c.RequestHeartDeposit(pickup, player);
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            host.HandleHeartDepositPacket(c.sent[0], new Peer { assignedSlot = 2 });
            Check("TARGET.shared-heart.different-slots-only-one-deposit", host.heartHalfHearts[1] == 1
                && host.heartHalfHearts[2] == 0 && host.heartStorageRevision == 1
                && host.heartDepositsApplied == 1 && host.heartDepositsRejected == 1
                && host.removals == 1 && host.heartRequestsDuplicate == 0, State(host));

            host = Host();
            b = Client(1);
            pickup = Ground(host, b, 182, 0.5f);
            b.RequestHeartDeposit(pickup, player);
            b.RequestHeartDeposit(pickup, player);
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            host.HandleHeartDepositPacket(b.sent[1], new Peer { assignedSlot = 1 });
            Check("TARGET.shared-heart.same-slot-different-transactions-only-one-deposit", host.heartHalfHearts[1] == 1
                && host.heartStorageRevision == 1 && host.heartDepositsApplied == 1
                && host.heartDepositsRejected == 1 && host.removals == 1, State(host));
            int deposited = host.heartHalfHearts[1];
            uint revision = host.heartStorageRevision;
            long applied = host.heartDepositsApplied;
            host.HandleHeartDepositPacket(b.sent[1], new Peer { assignedSlot = 1 });
            Check("shared-heart.same-transaction-retry-remains-idempotent", host.heartHalfHearts[1] == deposited
                && host.heartStorageRevision == revision && host.heartDepositsApplied == applied
                && host.heartRequestsDuplicate == 1 && host.removals == 1, State(host));

            host = Host();
            b = Client(1);
            b.RequestHeartDeposit(new HealthPickup { healAmount = 0.5f }, player);
            Check("TARGET.shared-heart.unmapped-network-request-not-sent", b.sent.Count == 0
                && b.pendingHeartRequests.Count == 0, "a network interaction needs its live ground id");
            host = Host();
            b = Client(1);
            HeartDispenser.CurrentHalfHeartsStored = 1;
            b.heartMirrorWritten = 0;
            b.HeartStorageReconcileNative();
#if HEART_STORAGE_DEPOSIT_AUTHORITY
            b.HeartStorageMirrorToNative();
            Check("shared-heart.native-delta-uses-local-credit", b.sent.Count == 0
                && b.pendingHeartRequests.Count == 0 && HeartDispenser.CurrentHalfHeartsStored == 1,
                "unregistered native heart remains spendable on its own client");
            host.HandleHeartDepositPacket(EtgMultiplayerHeartStorageWire.BuildDeposit(255, 1, 1, 1, 0),
                new Peer { assignedSlot = 1 });
            Check("shared-heart.zero-id-cannot-credit-host", host.heartHalfHearts[1] == 0 && host.heartStorageRevision == 0
                && host.heartDepositsRejected == 1 && host.removals == 0, State(host));
#else
            Check("shared-heart.native-delta-uses-zero-id", b.sent.Count == 1
                && BitConverter.ToUInt32(b.sent[0], EtgMultiplayerHeartStorageWire.DepositNetIdOffset) == 0,
                "native reconcile sends the unregistered-heart delta");
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            Check("shared-heart.native-delta-zero-id-preserved", host.heartHalfHearts[1] == 1
                && host.heartStorageRevision == 1 && host.heartDepositsApplied == 1
                && host.removals == 0 && !host.netPickupsById.ContainsKey(0), State(host));
#endif
        }
        private static uint ReplyTxn(byte[] packet)
        {
#if ORIGINAL_HEART_STORAGE
            return 0; // Original single has no transaction field, not a fabricated acknowledgement.
#else
            return BitConverter.ToUInt32(packet, EtgMultiplayerHeartStorageWire.StorageTxnOffset);
#endif
        }
        private static byte[] WireSingle(uint revision, byte slot, int value, uint txn)
        {
#if ORIGINAL_HEART_STORAGE
            return EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, revision, slot, value);
#else
            return EtgMultiplayerHeartStorageWire.BuildStorageSlot(ProtocolRevision, revision, slot, value, txn);
#endif
        }
        private static void CheckReply(string name, byte[] packet, byte slot, uint txn)
        {
#if ORIGINAL_HEART_STORAGE
            Check(name, packet.Length == 14 && packet[12] == slot && ReplyTxn(packet) == 0,
                "original14; slot=" + packet[12] + "; transaction field absent");
#else
            Check(name, packet.Length == 18 && packet[12] == slot && ReplyTxn(packet) == txn,
                "current18; slot=" + packet[12] + "; txn=" + ReplyTxn(packet));
#endif
        }
        private static string State(EtgMultiplayerPlugin client)
        { return client.DescribeHeartStorage() + " global=" + client.heartStorageRevision; }

        private static void CrossSlotRetry()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1), c = Client(2);
            PlayerController player = new PlayerController();
            HealthPickup pickup = Ground(host, b, 101, 0.5f);
            Check("cross-slot.deposit-gate", b.HeartStorageDepositApplies(pickup, player), "actual predicate; healthy fake native player");
            b.RequestHeartDeposit(pickup, player);
            byte[] originalRequest = b.sent[0];
            host.HandleHeartDepositPacket(originalRequest, new Peer { assignedSlot = 1 });
            byte[] dropped = host.broadcasts[0];
            CheckReply("cross-slot.first-reply", dropped, 1, 1);
            Check("cross-slot.first-apply", host.heartDepositsApplied == 1 && host.removals == 1
                && host.lastWinner == 255 && host.heartStorageRevision == 1, State(host));
            c.RequestHeartDeposit(Ground(host, c, 102, 0.5f), player);
            host.HandleHeartDepositPacket(c.sent[0], new Peer { assignedSlot = 2 });
            b.HandleHeartStoragePacket(host.broadcasts[1]); // Only the other slot's higher revision arrives.
            Check("cross-slot.other-slot-arrives", b.heartHalfHearts[2] == 1 && b.heartHalfHearts[1] == 0
                && b.pendingHeartRequests.ContainsKey(1), State(b));
            UnityEngine.Time.unscaledTime = 0.349f;
            b.HeartStorageRetryPending();
            Check("cross-slot.before-035", b.sent.Count == 1, "sent=" + b.sent.Count);
            UnityEngine.Time.unscaledTime = 0.35f;
            b.HeartStorageRetryPending();
            Check("cross-slot.real-retry-same-packet", b.sent.Count == 2 && Object.ReferenceEquals(originalRequest, b.sent[1])
                && b.pendingHeartRequests[1].attempts == 2, "sent=" + b.sent.Count);
            host.HandleHeartDepositPacket(b.sent[1], new Peer { assignedSlot = 1 });
            byte[] duplicate = host.broadcasts[2];
            CheckReply("cross-slot.duplicate-reply", duplicate, 1, 1);
            Check("cross-slot.duplicate-no-apply-or-revision", host.heartRequestsDuplicate == 1
                && host.heartDepositsApplied == 2 && host.removals == 2 && host.heartStorageRevision == 2, State(host));
            b.HandleHeartStoragePacket(duplicate);
            b.HeartStorageMirrorToNative();
            Check("TARGET.cross-slot.retry-recovers-own-pending-and-mirror", b.pendingHeartRequests.Count == 0
                && b.heartHalfHearts[1] == 1 && HeartDispenser.CurrentHalfHeartsStored == 1, State(b)
                + " native=" + HeartDispenser.CurrentHalfHeartsStored);
        }

        private static void LowerRevisionOtherSlot()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1), c = Client(2);
            b.RequestHeartDeposit(Ground(host, b, 111, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            byte[] delayed = host.broadcasts[0];
            c.RequestHeartDeposit(Ground(host, c, 112, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(c.sent[0], new Peer { assignedSlot = 2 });
            b.HandleHeartStoragePacket(host.broadcasts[1]);
            b.HandleHeartStoragePacket(delayed);
            Check("TARGET.cross-slot.lower-revision-keeps-global-latest", b.heartHalfHearts[1] == 1
                && b.heartHalfHearts[2] == 1 && b.heartStorageRevision == 2 && b.pendingHeartRequests.Count == 0, State(b));
#if !ORIGINAL_HEART_STORAGE
            Check("watermarks.independent-slots", b.heartSlotRevisions[1] == 1 && b.heartSlotRevisions[2] == 2,
                "slot1=" + b.heartSlotRevisions[1] + "; slot2=" + b.heartSlotRevisions[2]);
#endif
        }

        private static void SameCounterDifferentClients()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1), c = Client(2);
            b.RequestHeartDeposit(Ground(host, b, 121, 0.5f), new PlayerController());
            c.RequestHeartDeposit(Ground(host, c, 122, 0.5f), new PlayerController());
            Check("two-clients.both-counter-one", b.heartRequestCounter == 1 && c.heartRequestCounter == 1,
                "B=" + b.heartRequestCounter + "; C=" + c.heartRequestCounter);
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            b.HandleHeartStoragePacket(host.broadcasts[0]);
            c.HandleHeartStoragePacket(host.broadcasts[0]);
            Check("two-clients.reply-cannot-cancel-other-slot", b.pendingHeartRequests.Count == 0
                && c.pendingHeartRequests.ContainsKey(1) && c.heartHalfHearts[2] == 0, State(c));
            UnityEngine.Time.unscaledTime = 0.35f;
            c.HeartStorageRetryPending();
            Check("two-clients.other-slot-real-retry", c.sent.Count == 2 && Object.ReferenceEquals(c.sent[0], c.sent[1]),
                "C sent=" + c.sent.Count);
            host.HandleHeartDepositPacket(c.sent[1], new Peer { assignedSlot = 2 });
            c.HandleHeartStoragePacket(host.broadcasts[1]);
            Check("two-clients.other-slot-completes", c.pendingHeartRequests.Count == 0
                && c.heartHalfHearts[2] == 1 && host.heartDepositsApplied == 2, State(c));
        }

        private static void OldAckNewRequest()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1), c = Client(2);
            b.RequestHeartDeposit(Ground(host, b, 131, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            byte[] firstReply = host.broadcasts[0];
            UnityEngine.Time.unscaledTime = 0.35f;
            b.HeartStorageRetryPending();
            byte[] inFlightT1 = b.sent[1]; // Real retry already in flight before the first ACK.
            b.HandleHeartStoragePacket(firstReply);
            Check("old-ack.t1-completed", b.pendingHeartRequests.Count == 0 && b.heartHalfHearts[1] == 1, State(b));
            UnityEngine.Time.unscaledTime = 0.36f;
            b.RequestHeartWithdraw(); // New T2 uplink is dropped, not delivered to the host.
            Check("old-ack.t2-requested", b.pendingHeartRequests.ContainsKey(2) && b.sent.Count == 3, State(b));
            c.RequestHeartDeposit(Ground(host, c, 132, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(c.sent[0], new Peer { assignedSlot = 2 }); // Its reply is also withheld from B.
            host.HandleHeartDepositPacket(inFlightT1, new Peer { assignedSlot = 1 });
            byte[] oldReply = host.broadcasts[2];
            CheckReply("old-ack.delayed-duplicate-reply", oldReply, 1, 1);
            Check("old-ack.duplicate-still-once", host.heartRequestsDuplicate == 1 && host.heartDepositsApplied == 2
                && host.heartWithdrawsApplied == 0 && host.heartStorageRevision == 2, State(host));
            b.HandleHeartStoragePacket(oldReply);
            bool retained = b.pendingHeartRequests.ContainsKey(2);
            UnityEngine.Time.unscaledTime = 0.72f;
            b.HeartStorageRetryPending();
            bool retried = b.sent.Count == 4 && Object.ReferenceEquals(b.sent[2], b.sent[3]);
            if (retried)
            {
                host.HandleHeartWithdrawPacket(b.sent[3], new Peer { assignedSlot = 1 });
                b.HandleHeartStoragePacket(host.broadcasts[3]);
                host.HandleHeartWithdrawPacket(b.sent[3], new Peer { assignedSlot = 1 });
                b.HandleHeartStoragePacket(host.broadcasts[4]);
            }
            Check("TARGET.old-ack.cannot-cancel-new-transaction", retained && retried
                && b.pendingHeartRequests.Count == 0 && b.heartHalfHearts[1] == 0
                && host.heartWithdrawsApplied == 1 && host.heartStorageRevision == 3
                && host.heartRequestsDuplicate == 2, "retained=" + retained + "; retried=" + retried + "; " + State(b)
                + "; hostWithdrawApplied=" + host.heartWithdrawsApplied);
        }

        private static void StaleAckAndTwoPending()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1);
            b.RequestHeartDeposit(Ground(host, b, 141, 0.5f), new PlayerController());
            b.RequestHeartDeposit(Ground(host, b, 142, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            byte[] old = host.broadcasts[0];
            host.HandleHeartDepositPacket(b.sent[1], new Peer { assignedSlot = 1 });
            byte[] newer = host.broadcasts[1];
            b.HandleHeartStoragePacket(newer);
            Check("TARGET.two-pending.only-exact-transaction-removed", b.pendingHeartRequests.Count == 1
                && b.pendingHeartRequests.ContainsKey(1) && !b.pendingHeartRequests.ContainsKey(2), State(b));
            b.HandleHeartStoragePacket(old);
            Check("stale.state-cannot-regress", b.heartHalfHearts[1] == 2 && b.heartStorageRevision == 2, State(b));
            Check("TARGET.stale.exact-ack-still-confirms", b.pendingHeartRequests.Count == 0, State(b));
            b.HandleHeartStoragePacket(old);
            Check("stale.repeated-reply-no-state-regression", b.heartHalfHearts[1] == 2 && host.heartDepositsApplied == 2, State(b));
        }

        private static void FullBeforeEqualAck()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1);
            b.RequestHeartDeposit(Ground(host, b, 151, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            byte[] equalAck = host.broadcasts[0];
            host.SendHeartStorageFull();
            byte[] full = host.broadcasts[1];
            b.HandleHeartStoragePacket(full);
            Check("full.size-and-state", full.Length == 20 && b.heartHalfHearts[1] == 1 && b.heartStorageRevision == 1, State(b));
            Check("TARGET.full.is-not-transaction-ack", b.pendingHeartRequests.ContainsKey(1), State(b));
#if !ORIGINAL_HEART_STORAGE
            bool aligned = true;
            for (int i = 0; i < 4; i++) aligned &= b.heartSlotRevisions[i] == 1;
            Check("watermarks.full-aligns-all-four", aligned, "full revision=1; all four checked");
#endif
            b.HandleHeartStoragePacket(equalAck);
            Check("equal.ack-finishes-without-regression", b.pendingHeartRequests.Count == 0
                && b.heartHalfHearts[1] == 1 && b.heartStorageRevision == 1, State(b));
            b.RequestHeartDeposit(Ground(host, b, 152, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(b.sent[1], new Peer { assignedSlot = 1 });
            b.HandleHeartStoragePacket(host.broadcasts[2]);
            Check("full.new-single-first", b.heartHalfHearts[1] == 2 && b.heartStorageRevision == 2, State(b));
            b.HandleHeartStoragePacket(full);
#if SCOPED_HEART_STORAGE
            Check("policy.stale-full-preserves-newer-slot", b.heartHalfHearts[1] == 2 && b.heartStorageRevision == 2, State(b));
#else
            Check("full.existing-stale-full-rollback-preserved", b.heartHalfHearts[1] == 1 && b.heartStorageRevision == 1, State(b));
#endif
        }

        private static void NormalAndRefused()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1);
            HealthPickup pickup = Ground(host, b, 161, 1f);
            PlayerController player = new PlayerController();
            b.RequestHeartDeposit(pickup, player);
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            b.HandleHeartStoragePacket(host.broadcasts[0]);
            b.HeartStorageMirrorToNative();
            Check("normal.whole-deposit", host.heartHalfHearts[1] == 2 && b.pendingHeartRequests.Count == 0
                && HeartDispenser.CurrentHalfHeartsStored == 2 && host.removals == 1, State(b));
            HeartDispenser.CurrentHalfHeartsStored--; // Fake native consumer; actual observation creates the uplink.
            b.HeartStorageReconcileNative();
            Check("normal.observed-withdraw-request", b.sent.Count == 2 && b.sent[1][4] == 0x9A
                && b.pendingHeartRequests.ContainsKey(2), State(b));
            host.HandleHeartWithdrawPacket(b.sent[1], new Peer { assignedSlot = 1 });
            CheckReply("normal.withdraw-first-reply", host.broadcasts[1], 1, 2);
            b.HandleHeartStoragePacket(host.broadcasts[1]);
            b.HeartStorageMirrorToNative();
            uint revision = host.heartStorageRevision;
            host.HandleHeartWithdrawPacket(b.sent[1], new Peer { assignedSlot = 1 });
            CheckReply("normal.withdraw-duplicate-reply", host.broadcasts[2], 1, 2);
            b.HandleHeartStoragePacket(host.broadcasts[2]);
            Check("normal.withdraw-once", host.heartWithdrawsApplied == 1 && host.heartHalfHearts[1] == 1
                && host.heartStorageRevision == revision && b.pendingHeartRequests.Count == 0
                && HeartDispenser.CurrentHalfHeartsStored == 1, State(b));

            // Table initialization is a fake starting boundary; thereafter full/request/host/receive are actual.
            host.heartHalfHearts[1] = 255;
            host.heartStorageRevision++;
            host.SendHeartStorageFull();
            b.HandleHeartStoragePacket(host.broadcasts[3]);
            b.RequestHeartDeposit(Ground(host, b, 162, 0.5f), player);
            revision = host.heartStorageRevision;
            host.HandleHeartDepositPacket(b.sent[2], new Peer { assignedSlot = 1 });
            CheckReply("refused-full.first-reply", host.broadcasts[4], 1, 3);
            b.HandleHeartStoragePacket(host.broadcasts[4]);
            host.HandleHeartDepositPacket(b.sent[2], new Peer { assignedSlot = 1 });
            CheckReply("refused-full.duplicate-reply", host.broadcasts[5], 1, 3);
            b.HandleHeartStoragePacket(host.broadcasts[5]);
            Check("refused-full.no-apply-remove-or-revision", host.heartDepositsRejected == 1
                && host.heartDepositsApplied == 1 && host.removals == 1 && host.heartHalfHearts[1] == 255
                && host.heartStorageRevision == revision, State(host));
            Check("TARGET.refused-full.exact-ack-confirms", b.pendingHeartRequests.Count == 0, State(b));

            EtgMultiplayerPlugin emptyHost = Host(), emptyClient = Client(2);
            emptyClient.RequestHeartWithdraw();
            emptyHost.HandleHeartWithdrawPacket(emptyClient.sent[0], new Peer { assignedSlot = 2 });
            emptyClient.HandleHeartStoragePacket(emptyHost.broadcasts[0]);
            emptyHost.HandleHeartWithdrawPacket(emptyClient.sent[0], new Peer { assignedSlot = 2 });
            Check("refused-empty.once-and-ack", emptyHost.heartWithdrawsRejected == 1
                && emptyHost.heartWithdrawsApplied == 0 && emptyHost.heartStorageRevision == 1
                && emptyHost.heartRequestsDuplicate == 1 && emptyClient.pendingHeartRequests.Count == 0, State(emptyClient));
            host.heartMirrorWritten = 0;
            HeartDispenser.CurrentHalfHeartsStored = 1;
            host.HeartStorageReconcileNative();
            CheckReply("host-local.transaction-zero", host.broadcasts[6], 0, 0);
        }

        private static void TimeoutAndGate()
        {
            EtgMultiplayerPlugin b = Client(1), host = Host();
#if SCOPED_HEART_STORAGE
            Check("policy.default-enabled", !defaultGateWasFalse, "captured current feature default");
#else
            Check("gate.default-is-false", defaultGateWasFalse, "captured before any scenario enables the feature");
#endif
            HeartStorageAuthorityEnabled = false;
            HealthPickup pickup = Ground(host, b, 163, 0.5f);
            Check("gate.deposit-not-applicable", !b.HeartStorageDepositApplies(pickup, new PlayerController()), "authority false");
            host.HandleHeartDepositPacket(EtgMultiplayerHeartStorageWire.BuildDeposit(255, 1, 1, 1, 0), new Peer { assignedSlot = 1 });
            b.HandleHeartStoragePacket(WireSingle(1, 1, 5, 1));
            HeartDispenser.CurrentHalfHeartsStored = 9;
            b.TickHeartStorage(0.1f);
            Check("gate.handlers-and-tick-inactive", host.heartDepositsApplied == 0 && host.broadcasts.Count == 0
                && b.heartHalfHearts[1] == 0 && HeartDispenser.CurrentHalfHeartsStored == 9, State(b));
            HeartStorageAuthorityEnabled = true;
            HeartDispenser.CurrentHalfHeartsStored = 0;
            PlayerController player = new PlayerController();
            player.healthHaver.percentage = 0.9f;
            Check("gate.not-full-health", !b.HeartStorageDepositApplies(pickup, player), "percentage=0.9");
            player.healthHaver.percentage = 1f;
            pickup.armorAmount = 1f;
            Check("gate.armor", !b.HeartStorageDepositApplies(pickup, player), "armor=1");
            pickup.armorAmount = 0f;
            HeartDispenser.DispenserOnFloor = false;
            Check("gate.no-dispenser", !b.HeartStorageDepositApplies(pickup, player), "floor=false");
            HeartDispenser.DispenserOnFloor = true;
            b.RequestHeartDeposit(pickup, player);
            b.HandleHeartStoragePacket(WireSingle(0, 1, 0, 0));
            Check("txn-zero.cannot-clear-request", b.pendingHeartRequests.ContainsKey(1), State(b));
            UnityEngine.Time.unscaledTime = 0.35f;
            b.HeartStorageRetryPending();
            Check("timeout.retry-at-035", b.sent.Count == 2 && Object.ReferenceEquals(b.sent[0], b.sent[1]), "sent=" + b.sent.Count);
            UnityEngine.Time.unscaledTime = 4.99f;
            b.HeartStorageRetryPending();
            Check("timeout.before-5s-still-pending", b.sent.Count == 3 && b.pendingHeartRequests.Count == 1, State(b));
            UnityEngine.Time.unscaledTime = 5f;
            b.HeartStorageRetryPending();
            b.HeartStorageMirrorToNative();
            Check("timeout.at-5s-expires-no-resend", b.sent.Count == 3 && b.pendingHeartRequests.Count == 0
                && b.heartRequestExpired == 1 && HeartDispenser.CurrentHalfHeartsStored == 0, State(b));
            b.sessionStarted = false;
            Check("gate.session-required", !b.HeartStorageDepositApplies(pickup, player), "sessionStarted=false");
        }

        private static void ShapesAndWrap()
        {
            byte[] single = WireSingle(7, 1, 300, 55);
            CheckReply("wire.single-layout", single, 1, 55);
            Check("wire.single-shape-and-clamp", EtgMultiplayerHeartStorageWire.IsCompletePacket(single, 255)
                && single[13] == 255 && EtgMultiplayerHeartStorageWire.StorageSize(1) == single.Length, "length=" + single.Length);
            byte[] full = EtgMultiplayerHeartStorageWire.BuildStorage(255, 8, 4, new int[] { 0, 1, 2, 3 },
                new int[] { 1, 2, 3, 4 }, true);
            int[] read = new int[4]; uint revision; bool isFull;
            Check("wire.full20-all-four", full.Length == 20 && EtgMultiplayerHeartStorageWire.ReadStorage(full, 255, read, out revision, out isFull)
                && revision == 8 && isFull && read[0] == 1 && read[1] == 2 && read[2] == 3 && read[3] == 4, "full20; exact values1,2,3,4");
            byte[] wrong = (byte[])single.Clone(); wrong[7] = 254;
            Check("wire.invalid-revision", !EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "revision254");
            wrong = (byte[])single.Clone(); wrong[12] = 4;
            Check("wire.invalid-slot", !EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "slot4");
            wrong = (byte[])single.Clone(); wrong[5] = 2;
            Check("wire.invalid-flags", !EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "flags2");
            wrong = (byte[])single.Clone(); wrong[6] = 4;
            Check("wire.invalid-count-length", !EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "single count4");
            wrong = (byte[])full.Clone(); wrong[14] = 0;
            Check("wire.duplicate-full-slot", !EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "two slot0 records");
            wrong = new byte[single.Length + 1]; Array.Copy(single, wrong, single.Length);
            Check("wire.invalid-extra-byte", !EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "length=" + wrong.Length);
            wrong = new byte[14]; Array.Copy(single, wrong, Math.Min(single.Length, wrong.Length));
#if ORIGINAL_HEART_STORAGE
            Check("wire.schema-boundary", EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "actual original accepts14");
#else
            Check("wire.schema-boundary", !EtgMultiplayerHeartStorageWire.IsStorageShape(wrong, 255), "current rejects legacy14");
#endif
            Check("wire.deposit-and-withdraw", EtgMultiplayerHeartStorageWire.IsDepositShape(
                EtgMultiplayerHeartStorageWire.BuildDeposit(255, 1, 1, 1, 9), 255)
                && EtgMultiplayerHeartStorageWire.IsWithdrawShape(EtgMultiplayerHeartStorageWire.BuildWithdraw(255, 1, 1), 255), "actual17/12 builders");
            Check("wire.zero-request-transactions-rejected", !EtgMultiplayerHeartStorageWire.IsDepositShape(
                EtgMultiplayerHeartStorageWire.BuildDeposit(255, 1, 1, 0, 0), 255)
                && !EtgMultiplayerHeartStorageWire.IsWithdrawShape(EtgMultiplayerHeartStorageWire.BuildWithdraw(255, 1, 0), 255), "txn0 requests invalid");
            EtgMultiplayerPlugin host = Host(), b = Client(1);
            host.heartStorageRevision = uint.MaxValue - 1; // Seed a wrap boundary, not replacement version logic.
#if SCOPED_HEART_STORAGE
            b.heartStorageRevision = host.heartStorageRevision - 1;
            for (int slot = 0; slot < b.heartSlotRevisions.Length; slot++)
                b.heartSlotRevisions[slot] = b.heartStorageRevision;
#endif
            host.SendHeartStorageFull();
            b.HandleHeartStoragePacket(host.broadcasts[0]);
            b.heartRequestCounter = uint.MaxValue;
            b.RequestHeartDeposit(Ground(host, b, 171, 0.5f), new PlayerController());
            Check("wrap.counter-skips-zero", b.heartRequestCounter == 1 && b.pendingHeartRequests.ContainsKey(1), State(b));
            host.HandleHeartDepositPacket(b.sent[0], new Peer { assignedSlot = 1 });
            byte[] beforeWrap = host.broadcasts[1];
            b.HandleHeartStoragePacket(beforeWrap);
            b.RequestHeartDeposit(Ground(host, b, 172, 0.5f), new PlayerController());
            host.HandleHeartDepositPacket(b.sent[1], new Peer { assignedSlot = 1 });
            b.HandleHeartStoragePacket(host.broadcasts[2]);
            b.HandleHeartStoragePacket(beforeWrap);
            Check("wrap.signed-difference-and-stale", b.heartStorageRevision == 0 && b.heartHalfHearts[1] == 2
                && b.pendingHeartRequests.Count == 0 && host.heartStorageRevision == 0, State(b));
            long rejects = b.heartStateRejects;
            b.HandleHeartStoragePacket(wrong); // invalid shape for current, legal/equal old state for original
#if ORIGINAL_HEART_STORAGE
            Check("wire.handler-boundary", b.heartStateRejects == rejects, "original14 follows original validation");
#else
            Check("wire.handler-boundary", b.heartStateRejects == rejects + 1, "current legacy14 rejected once");
#endif
        }

        private static void FloorLifecycle()
        {
            EtgMultiplayerPlugin host = Host(), b = Client(1);
            host.heartHalfHearts[0] = 2; host.heartHalfHearts[1] = 3;
            host.heartHalfHearts[2] = 4; host.heartHalfHearts[3] = 5;
            host.heartStorageRevision = 7;
            host.SendHeartStorageFull();
            b.HandleHeartStoragePacket(host.broadcasts[0]);
            Check("floor.full-four-state", b.heartHalfHearts[0] == 2 && b.heartHalfHearts[1] == 3
                && b.heartHalfHearts[2] == 4 && b.heartHalfHearts[3] == 5, State(b));
            b.RequestHeartDeposit(Ground(host, b, 183, 0.5f), new PlayerController());
            b.HeartTxnRecord(1, 1);
            b.OnHeartFloorCleared();
#if SCOPED_HEART_STORAGE
            Check("policy.native-floor-clear-is-not-namespace-change", b.pendingHeartRequests.Count == 1 && b.HeartTxnSeen(1, 1)
                && b.heartHalfHearts[1] == 3 && b.heartStorageRevision == 7 && b.heartSlotRevisions[1] == 7, State(b));
            b.ResetHeartStorageFloor();
            Check("policy.floor-reset-clears-debt-watermarks-and-mirror", b.pendingHeartRequests.Count == 0 && !b.HeartTxnSeen(1, 1)
                && b.heartHalfHearts[1] == 0 && b.heartStorageRevision == 0 && b.heartSlotRevisions[1] == 0
                && b.heartMirrorWritten == 0 && b.heartRequestCounter == 1, State(b));
            host.HeartTxnRecord(1, 1);
            host.ResetHeartStorageFloor();
            host.SendHeartStorageFull();
            byte[] full = host.broadcasts[1];
            b.HandleHeartStoragePacket(full);
            Check("policy.host-floor-full-restores-new-namespace", full.Length == 20 && host.heartStorageRevision == 1
                && !host.HeartTxnSeen(1, 1) && b.heartStorageRevision == 1 && b.heartHalfHearts[0] == 0
                && b.heartHalfHearts[1] == 0 && b.heartHalfHearts[2] == 0 && b.heartHalfHearts[3] == 0, State(b));
#else
            Check("floor.client-clear-keeps-state-and-global", b.pendingHeartRequests.Count == 0 && !b.HeartTxnSeen(1, 1)
                && b.heartRequestCounter == 1 && b.heartHalfHearts[1] == 3 && b.heartStorageRevision == 7
                && b.heartMirrorWritten == -1, State(b));
#if !ORIGINAL_HEART_STORAGE
            Check("watermarks.floor-clear-does-not-reset", b.heartSlotRevisions[0] == 7 && b.heartSlotRevisions[1] == 7
                && b.heartSlotRevisions[2] == 7 && b.heartSlotRevisions[3] == 7, "all four remain7");
#endif
            host.HeartTxnRecord(1, 1);
            host.OnHeartFloorCleared();
            byte[] full = host.broadcasts[1];
            b.HandleHeartStoragePacket(full);
            Check("floor.host-clear-full20", full.Length == 20 && host.heartStorageRevision == 8 && !host.HeartTxnSeen(1, 1)
                && b.heartStorageRevision == 8 && b.heartHalfHearts[0] == 0 && b.heartHalfHearts[1] == 0
                && b.heartHalfHearts[2] == 0 && b.heartHalfHearts[3] == 0, State(b));
            GameManager.HasInstance = true;
            GameManager.Instance = new GameManager { Dungeon = new Dungeonator.Dungeon() };
            Check("floor.tracking-first-not-transition", !b.HeartStorageTrackingFloor(), "initial identity");
            b.RequestHeartDeposit(Ground(host, b, 184, 0.5f), new PlayerController());
            b.HeartTxnRecord(1, 2);
            GameManager.Instance.Dungeon = new Dungeonator.Dungeon();
            bool transition = b.HeartStorageTrackingFloor();
            Check("floor.tracking-clears-original-pending-and-txn", transition && b.pendingHeartRequests.Count == 0
                && !b.HeartTxnSeen(1, 2) && b.heartRequestCounter == 2 && b.heartStorageRevision == 8, State(b));
#if !ORIGINAL_HEART_STORAGE
            Check("watermarks.tracking-retains-full-lifecycle", b.heartSlotRevisions[0] == 8 && b.heartSlotRevisions[1] == 8
                && b.heartSlotRevisions[2] == 8 && b.heartSlotRevisions[3] == 8, "all four remain8");
#endif
#endif
        }

        private static bool defaultGateWasFalse;
        private static string Json(string value)
        {
            StringBuilder output = new StringBuilder("\"");
            foreach (char c in value)
            {
                if (c == '\\' || c == '"') output.Append('\\').Append(c);
                else if (c == '\n') output.Append("\\n");
                else if (c == '\r') output.Append("\\r");
                else if (c == '\t') output.Append("\\t");
                else if (c < 32) output.Append("\\u").Append(((int)c).ToString("x4"));
                else output.Append(c);
            }
            return output.Append('"').ToString();
        }
        public static int Main(string[] args)
        {
            defaultGateWasFalse = !HeartStorageAuthorityEnabled;
            Console.WriteLine("BOUNDARIES Native health/dispenser/dungeon=conditional fakes; Harmony=not installed; "
                + "World=already-admitted payload queues; Clock=explicit fake unscaledTime; Ground removal=counted fake.");
            Console.WriteLine("NOTRUN wholeSession/envelope authorization/native hooks/Pickup-Currency-World effects/Steam/native four-player scenario.");
            Run("cross-slot", CrossSlotRetry);
            Run("same-ground", SameGroundDifferentTransaction);
            Run("lower-revision", LowerRevisionOtherSlot);
            Run("two-clients", SameCounterDifferentClients);
            Run("old-ack", OldAckNewRequest);
            Run("stale-ack", StaleAckAndTwoPending);
            Run("equal-ack", FullBeforeEqualAck);
            Run("normal", NormalAndRefused);
            Run("timeout", TimeoutAndGate);
            Run("wire-wrap", ShapesAndWrap);
            Run("floor", FloorLifecycle);
            StringBuilder result = new StringBuilder("{\"schema\":");
#if ORIGINAL_HEART_STORAGE
            result.Append("14");
#else
            result.Append("18");
#endif
            result.Append(",\"actualChecks\":").Append(checks.Count).Append(",\"failures\":[");
            for (int i = 0; i < failures.Count; i++) { if (i > 0) result.Append(','); result.Append(Json(failures[i])); }
            result.Append("],\"checks\":[");
            for (int i = 0; i < checks.Count; i++)
            {
                if (i > 0) result.Append(',');
                result.Append("{\"name\":").Append(Json(checks[i].name)).Append(",\"passed\":")
                    .Append(checks[i].passed ? "true" : "false").Append(",\"detail\":").Append(Json(checks[i].detail)).Append('}');
            }
            result.Append("],\"limitations\":[\"conditional native/Harmony/clock/World/ground boundaries\","
                + "\"wholeSession and native hooks NOTRUN\",\"stale full and namespace policies tested per product era\"]}");
            Console.WriteLine("RESULT " + result);
            if (args.Length == 1) File.WriteAllText(args[0], result.ToString(), new UTF8Encoding(false));
            return failures.Count == 0 ? 0 : 1;
        }
    }
}
