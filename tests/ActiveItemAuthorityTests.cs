using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Issue #6 active-item authority: the pending-request ownership contract.
//
// The members under test are the *unmodified product members* extracted from
// src/EtgMultiplayerActiveEffects.cs by tools/extract_product_members.ps1:
// HandleActiveItemUsed, SendActiveItemUsed, SendActiveItemRequest, BuildActiveItemRequest,
// TickActiveItemRequests, ApplyHealOnThisProcess, MarkActiveItemHealApplied, ActiveItemHealKey,
// PendingActiveItemRequest and the fields/constants they read.  The stand-ins below exist only for
// the Unity/native object boundaries (Vector2/GameObject/PickupObjectDatabase/GameManager/
// PlayerController/HealthHaver/StatModifier), the session transport (SendWorldPacket /
// BroadcastWorldPacket) and the two escape *world* halves that need a live dungeon - the target of
// this suite is the client-side answer bookkeeping, and it says so instead of pretending the
// stubbed halves were exercised.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion { public static Quaternion identity = new Quaternion(); }
    public class Object
    {
        // Presentation-only entry: recorded, never executed natively.
        public static int instantiations;
        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        {
            instantiations++;
            return original;
        }
    }
    public class GameObject : Object { public string name = "effect"; }
    public static class Time { public static float unscaledTime; public static int frameCount; }
}

public class PickupObject { public int PickupObjectId; }
public class PlayerItem : PickupObject { }
public class HealPlayerItem : PlayerItem
{
    public float healingAmount = 1000f;
    public bool IsOrange;
}
public class ExplosionData { public GameObject effect = new GameObject(); }
public class TargetedAttackPlayerItem : PlayerItem { public ExplosionData strikeExplosionData = new ExplosionData(); }
public static class PlayerStats
{
    public enum StatType { Health, Damage }
}
public sealed class StatModifier
{
    public enum ModifyMethod { ADDITIVE, MULTIPLICATIVE }
    public float amount;
    public ModifyMethod modifyType;
    public PlayerStats.StatType statToBoost;
}
public class HealthHaver
{
    public float Health;
    public float healed;
    public bool IsAlive = true;
    public void ApplyHealing(float amount) { healed += amount; Health += amount; }
}
public class PlayerStatsComponent
{
    public int recalculations;
    public void RecalculateStats(PlayerController player) { recalculations++; }
}
public class PlayerController
{
    public HealthHaver healthHaver = new HealthHaver();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public PlayerStatsComponent stats = new PlayerStatsComponent();
    public Vector2 CenterPosition;
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer;
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id)
    {
        PickupObject item;
        return Items.TryGetValue(id, out item) ? item : null;
    }
}

namespace EtgMultiplayer
{
    // The session transport's peer identity, reduced to what the product members under test touch:
    // it is only ever handed to the stubbed SendWorldPacket.
    public struct PeerHandle
    {
        public int id;
        public PeerHandle(int id) { this.id = id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        // --- fixture boundaries (Unity/native/session), never product logic ------------------
        // Pinned by the runner against src/EtgMultiplayerIdentity.cs (:24 ProtocolRevision =
        // WireProtocol.Revision) and src/EtgMultiplayerProtocol.cs.  The product reads the revision at
        // runtime; this stub only has to agree with it, and the runner FAILS honestly if it does not
        // (2026-10-13: the shared tree moved WireProtocol.Revision 131 -> 132, so this constant was
        // re-frozen to 132).
        private const byte ProtocolRevision = 132;
        private bool sessionStarted = true;
        private bool clientMode = true;
        private byte mySlot = 2;
        private PeerHandle manualPeer = new PeerHandle(7);
        private bool HasManualPeer { get { return true; } }
        private bool IsClient { get { return clientMode; } }
        private readonly List<byte[]> sentWorldPackets = new List<byte[]>();
        private readonly List<byte[]> broadcastAnswers = new List<byte[]>();
        private readonly List<string> fixtureLog = new List<string>();
        private int escapeWorldHalves, ropeWorldHalves, escapeForeignCalls, ropeForeignCalls;
        private Vector2 escapeDestination, ropeDestination;
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sentWorldPackets.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { broadcastAnswers.Add(packet); }
        private void LogBoth(string message) { fixtureLog.Add(message); }
        // The escape family's two world halves need a live dungeon and a real teleport; the stand-in
        // keeps the one rule that decides *whose* body moves - the world half is the initiator's own
        // act, so a foreign activation must not move this process's body.  This suite does not claim
        // to exercise the native teleport itself (the runner records that boundary in its result).
        private void ApplyEscapeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            escapeForeignCalls++;
            if (initiatorSlot != mySlot) return;
            escapeWorldHalves++;
            escapeDestination = destinationBase;
        }
        private void ApplyEscapeRopeOnThisProcess(Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            ropeForeignCalls++;
            if (initiatorSlot != mySlot) return;
            ropeWorldHalves++;
            ropeDestination = destinationBase;
        }

        // --- test seams (fixture side; the product members above stay untouched) --------------
        public void TestConfigureClient(int slot)
        {
            clientMode = true;
            sessionStarted = true;
            mySlot = (byte)slot;
        }
        // Queues the request the way SubmitActiveProfile leaves it: one attempt already sent and
        // the first retransmission due immediately.
        public void TestQueuePending(int itemId, uint ordinal, byte profile, float px, float py)
        {
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = ordinal;
            pending.profile = profile;
            pending.point = new Vector2(px, py);
            pending.flags = 0;
            pending.attempts = 1;
            pending.nextAttemptAt = 0f;
            pending.deadline = Time.unscaledTime + 100f;
            activeItemPending.Add(pending);
        }
        public int TestPendingCount { get { return activeItemPending.Count; } }
        // Out-of-range reads report -1 instead of throwing: a failing case must fail on its own
        // assertion, not take the whole fixture down (the red phase is exactly that situation).
        public int TestPendingItemId(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].itemId : -1;
        }
        public uint TestPendingOrdinal(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].ordinal : 0u;
        }
        public byte TestPendingProfile(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].profile : (byte)0;
        }
        public int TestPendingAttempts(int index)
        {
            return index >= 0 && index < activeItemPending.Count ? activeItemPending[index].attempts : -1;
        }
        public int TestSentRequests { get { return sentWorldPackets.Count; } }
        public int TestBroadcastAnswers { get { return broadcastAnswers.Count; } }
        public byte[] TestLastAnswer(int index)
        {
            return broadcastAnswers[broadcastAnswers.Count - 1 - index];
        }
        public long TestHealApplied { get { return activeItemHealApplied; } }
        public float TestHealAmountLast { get { return activeItemHealAmountLast; } }
        public int TestEscapeWorldHalves { get { return escapeWorldHalves; } }
        public int TestRopeWorldHalves { get { return ropeWorldHalves; } }
        public int TestEscapeForeignCalls { get { return escapeForeignCalls; } }
        public string TestAccepted { get { return activeItemUseLastAccepted; } }
        public bool TestHasLog(string fragment)
        {
            for (int i = 0; i < fixtureLog.Count; i++)
                if (fixtureLog[i].IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
        public void TestClearTransports()
        {
            sentWorldPackets.Clear();
            broadcastAnswers.Clear();
            fixtureLog.Clear();
        }
        // One answer exactly as the authority broadcasts it, then handed to the receiving side the
        // way the wire does: the real SendActiveItemUsed builds the 28-byte datagram, so the byte
        // layout under test is the product's own, and HandleActiveItemUsed consumes that same packet.
        public void TestDeliverExecutedAnswer(int slot, int itemId, uint ordinal, byte profile, float px, float py)
        {
            SendActiveItemUsed(slot, itemId, ordinal, profile, new Vector2(px, py),
                ActiveItemResultExecuted, ActiveItemReasonNone);
            HandleActiveItemUsed(broadcastAnswers[broadcastAnswers.Count - 1]);
        }
        public void TestDeliverRejectedAnswer(int slot, int itemId, uint ordinal, byte profile, byte reason)
        {
            SendActiveItemUsed(slot, itemId, ordinal, profile, new Vector2(0f, 0f),
                ActiveItemResultRejected, reason);
            HandleActiveItemUsed(broadcastAnswers[broadcastAnswers.Count - 1]);
        }
        public void TestReceive(byte[] packet) { HandleActiveItemUsed(packet); }
        public void TestTickRequests(float dt, float now)
        {
            Time.unscaledTime = now;
            TickActiveItemRequests(dt);
        }
        // The real first send: the queue entry is a real PendingActiveItemRequest and the packet,
        // the attempt counter and the retry schedule all come from the real SendActiveItemRequest.
        // (The submit family itself cannot be extracted: the shared extractor refuses a member name
        // that declares three overloads, so the ordinal is supplied here and the seam is recorded in
        // the runner's result instead of being papered over.)
        public uint TestQueuePendingViaRealSend(int itemId, uint ordinal, byte profile, float px, float py)
        {
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = ordinal;
            pending.profile = profile;
            pending.point = new Vector2(px, py);
            pending.flags = 0;
            pending.nextAttemptAt = 0f;
            pending.deadline = Time.unscaledTime + 100f;
            activeItemPending.Add(pending);
            SendActiveItemRequest(pending);
            return pending.ordinal;
        }
        public byte[] TestLastRequestBytes { get { return lastActiveItemRequestPacket; } }
        // Out-of-range reads report null instead of throwing, for the same reason as the accessors
        // above: a failing case must fail on its own assertion, not take the whole fixture down.
        public byte[] TestSentRequestPacket(int index)
        {
            return index >= 0 && index < sentWorldPackets.Count ? sentWorldPackets[index] : null;
        }
        public long TestHealAppliedKeys { get { return activeItemHealAppliedKeys.Count; } }
    }
}

public static class ActiveItemAuthorityTest
{
    private static int checks;
    private static int failures;
    private static readonly List<string> failedNames = new List<string>();

    private static void Check(string name, bool ok)
    {
        checks++;
        if (ok) { Console.WriteLine("PASS " + name); return; }
        failures++;
        failedNames.Add(name);
        Console.WriteLine("FAIL " + name);
    }

    private static EtgMultiplayer.EtgMultiplayerPlugin NewClient(int slot)
    {
        PickupObjectDatabase.Items.Clear();
        HealPlayerItem heal = new HealPlayerItem();
        heal.PickupObjectId = 447;
        heal.healingAmount = 1000f;
        PickupObjectDatabase.Items[447] = heal;
        HealPlayerItem other = new HealPlayerItem();
        other.PickupObjectId = 448;
        other.healingAmount = 500f;
        PickupObjectDatabase.Items[448] = other;
        TargetedAttackPlayerItem strike = new TargetedAttackPlayerItem();
        strike.PickupObjectId = 449;
        PickupObjectDatabase.Items[449] = strike;
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        GameManager.Instance.PrimaryPlayer.healthHaver.Health = 0f;
        GameManager.Instance.PrimaryPlayer.healthHaver.IsAlive = true;
        UnityEngine.Time.unscaledTime = 10f;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.TestConfigureClient(slot);
        plugin.TestClearTransports();
        return plugin;
    }

    private static byte PacketItem(EtgMultiplayer.EtgMultiplayerPlugin plugin, int index)
    {
        return plugin.TestLastAnswer(index)[5];
    }

    // The initiator slot byte of the answer under test: the same byte the authority writes from the
    // activation's owner (SendActiveItemUsed, packet[25]).
    private static int AnswerOwnerSlot(EtgMultiplayer.EtgMultiplayerPlugin plugin, int index)
    {
        return plugin.TestLastAnswer(index)[25];
    }

    private static bool SameBytes(byte[] left, byte[] right)
    {
        if (left == null || right == null || left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
        return true;
    }

    private static void OtherSlotAnswerMustNotClearThisPending()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        Check("pending-queued", plugin.TestPendingCount == 1);
        // Slot 3 uses the same item as its own first activation: the answer is broadcast, and the
        // ordinals of two peers really do start at one on both sides.
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 50f, 60f);
        Check("answer-names-its-owner-slot", AnswerOwnerSlot(plugin, 0) == 3);
        Check("other-slot-answer-keeps-this-pending", plugin.TestPendingCount == 1);
        Check("other-slot-answer-keeps-request-identity",
            plugin.TestPendingCount == 1 && plugin.TestPendingItemId(0) == 447
            && plugin.TestPendingOrdinal(0) == 1 && plugin.TestPendingProfile(0) == 6);
        // The consequence: the owner keeps retransmitting, which is what makes a lost request
        // recoverable at all.
        plugin.TestTickRequests(0.1f, 10.1f);
        Check("other-slot-answer-keeps-retransmitting", plugin.TestSentRequests == 1);
        Check("other-slot-answer-does-not-touch-this-pendings-attempts", plugin.TestPendingAttempts(0) == 2);
    }

    private static void OtherItemAnswerMustNotClearThisPending()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(3, 448, 1, 6, 50f, 60f);
        Check("other-item-answer-keeps-pending", plugin.TestPendingCount == 1);
    }

    private static void OwnSlotAnswerClearsThisPendingExactlyOnce()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(2, 447, 1, 6, 50f, 60f);
        Check("own-slot-answer-clears-pending", plugin.TestPendingCount == 0);
        plugin.TestTickRequests(0.1f, 10.1f);
        Check("cleared-pending-is-not-retransmitted", plugin.TestSentRequests == 0);
        Check("own-slot-answer-records-the-accepted-point",
            plugin.TestAccepted.IndexOf("slot=2", StringComparison.Ordinal) >= 0
            && plugin.TestAccepted.IndexOf("point=(50, 60)", StringComparison.Ordinal) >= 0);
    }

    private static void HealStillAppliesOncePerActivationOnEveryProcess()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 1, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 50f, 60f);
        Check("other-slot-heal-applies-to-this-process", plugin.TestHealApplied == 1);
        Check("other-slot-heal-amount-is-the-items-own",
            Math.Abs(plugin.TestHealAmountLast - 1000f) < 0.001f);
        Check("other-slot-heal-reaches-this-body",
            Math.Abs(GameManager.Instance.PrimaryPlayer.healthHaver.healed - 1000f) < 0.001f);
        // A duplicate of the same activation must not heal twice: the key is (initiator, ordinal).
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 50f, 60f);
        Check("duplicate-heal-answer-does-not-heal-twice", plugin.TestHealApplied == 1);
        Check("duplicate-heal-does-not-touch-the-body-again",
            Math.Abs(GameManager.Instance.PrimaryPlayer.healthHaver.healed - 1000f) < 0.001f);
    }

    private static void OwnSlotHealAppliesForItsOwnActivation()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 2, 6, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(2, 447, 2, 6, 50f, 60f);
        Check("own-slot-heal-applies-once", plugin.TestHealApplied == 1);
        Check("own-slot-heal-clears-pending", plugin.TestPendingCount == 0);
    }

    private static void RejectedAnswerAlsoBelongsToItsOwner()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(447, 3, 6, 5f, 6f);
        // A rejection for another peer's activation must not stop this peer's retransmission
        // either: only an answer that names this process may do that.
        plugin.TestDeliverRejectedAnswer(3, 447, 3, 6, 4);
        Check("other-slot-rejection-keeps-pending", plugin.TestPendingCount == 1);
        plugin.TestTickRequests(0.1f, 10.1f);
        Check("other-slot-rejection-keeps-retransmitting", plugin.TestSentRequests == 1);
        plugin.TestClearTransports();
        plugin.TestDeliverRejectedAnswer(2, 447, 3, 6, 4);
        Check("own-slot-rejection-clears-pending", plugin.TestPendingCount == 0);
        plugin.TestTickRequests(0.1f, 10.2f);
        Check("own-slot-rejection-stops-retransmitting", plugin.TestSentRequests == 0);
    }

    private static void EscapeProfilesKeepTheirOwnAnswerSemantics()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestQueuePending(449, 4, 7, 5f, 6f);
        plugin.TestDeliverExecutedAnswer(3, 449, 4, 7, 100f, 200f);
        Check("other-slot-escape-answer-keeps-pending", plugin.TestPendingCount == 1);
        Check("other-slot-escape-answer-still-moves-nobody-locally",
            plugin.TestEscapeWorldHalves == 0 && plugin.TestEscapeForeignCalls == 1);
        plugin.TestDeliverExecutedAnswer(2, 449, 4, 7, 100f, 200f);
        Check("own-slot-escape-answer-clears-pending", plugin.TestPendingCount == 0);
        Check("own-slot-escape-answer-runs-the-world-half-once", plugin.TestEscapeWorldHalves == 1);
    }

    // ---------------------------------------------------------------------------------------------
    // Real-path controls: the real SendActiveItemRequest builds and sends the first packet, the real
    // TickActiveItemRequests retransmits it, the real answer handling retires it, and the real heal
    // path dedups it.  No hand-built packet, and the pending queue is the product's own list.
    // ---------------------------------------------------------------------------------------------
    private static void RealSendIsRetransmittedWhenTheRequestIsLost()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        uint ordinal = plugin.TestQueuePendingViaRealSend(447, 1, 6, 5f, 6f);
        Check("real-send-queues-the-request", ordinal == 1 && plugin.TestPendingCount == 1);
        Check("real-send-sends-one-request", plugin.TestSentRequests == 1);
        byte[] first = plugin.TestLastRequestBytes;
        Check("real-request-is-the-request-opcode-for-this-slot",
            first != null && first.Length == 28 && first[4] == 0x5B && first[5] == 2);
        Check("real-request-carries-the-item-and-ordinal",
            first != null && BitConverter.ToUInt32(first, 8) == 447 && BitConverter.ToUInt32(first, 12) == ordinal
            && first[24] == 6);
        // The wire drops it silently: only the real retransmission loop can save the spent item.
        plugin.TestTickRequests(0.2f, 10.2f);
        Check("lost-request-is-retransmitted-by-the-real-tick", plugin.TestSentRequests == 2);
        Check("retransmission-repeats-the-same-bytes", SameBytes(first, plugin.TestSentRequestPacket(1)));
        Check("retransmission-counts-an-attempt", plugin.TestPendingAttempts(0) == 2);
        plugin.TestDeliverExecutedAnswer(2, 447, ordinal, 6, 5f, 6f);
        Check("own-answer-clears-the-real-pending", plugin.TestPendingCount == 0);
        plugin.TestTickRequests(0.2f, 10.5f);
        Check("answered-request-is-not-sent-again", plugin.TestSentRequests == 2);
    }

    private static void ForeignAnswerThenTheRealTickStillRetransmits()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        uint ordinal = plugin.TestQueuePendingViaRealSend(447, 1, 6, 5f, 6f);
        byte[] first = plugin.TestLastRequestBytes;
        // Another peer's own first activation of the same item: same itemId, same ordinal, and the
        // answer is broadcast, so it reaches this client even though it is not this client's answer.
        plugin.TestDeliverExecutedAnswer(3, 447, ordinal, 6, 50f, 60f);
        Check("foreign-answer-keeps-the-real-pending", plugin.TestPendingCount == 1);
        Check("foreign-answer-keeps-the-real-request-identity",
            plugin.TestPendingItemId(0) == 447 && plugin.TestPendingOrdinal(0) == ordinal);
        Check("foreign-answer-does-not-count-as-an-attempt", plugin.TestPendingAttempts(0) == 1);
        plugin.TestTickRequests(0.2f, 10.2f);
        Check("real-tick-still-retransmits-after-a-foreign-answer", plugin.TestSentRequests == 2);
        Check("real-tick-retransmits-the-same-bytes-after-a-foreign-answer",
            SameBytes(first, plugin.TestSentRequestPacket(1)));
        plugin.TestDeliverExecutedAnswer(2, 447, ordinal, 6, 5f, 6f);
        Check("own-answer-clears-the-real-pending-once", plugin.TestPendingCount == 0);
        plugin.TestClearTransports();
        plugin.TestTickRequests(1f, 12f);
        Check("own-answer-ends-the-real-retransmission", plugin.TestSentRequests == 0);
    }

    private static void RepeatedAndGlobalHealAnswersAreNotWronglyLimited()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewClient(2);
        plugin.TestDeliverExecutedAnswer(3, 447, 1, 6, 1f, 1f);
        Check("global-heal-applies-for-another-slot", plugin.TestHealApplied == 1);
        plugin.TestDeliverExecutedAnswer(4, 447, 1, 6, 1f, 1f);
        Check("global-heal-applies-for-a-second-slot-with-the-same-ordinal", plugin.TestHealApplied == 2);
        plugin.TestDeliverExecutedAnswer(4, 447, 1, 6, 1f, 1f);
        Check("repeated-answer-does-not-heal-again", plugin.TestHealApplied == 2);
        plugin.TestDeliverExecutedAnswer(4, 447, 2, 6, 1f, 1f);
        Check("new-ordinal-heals-again", plugin.TestHealApplied == 3);
        Check("global-heal-amount-is-the-items-own", Math.Abs(plugin.TestHealAmountLast - 1000f) < 0.001f);
        Check("global-heal-reaches-this-body",
            Math.Abs(GameManager.Instance.PrimaryPlayer.healthHaver.Health - 3000f) < 0.001f);
        for (int i = 0; i < 20; i++) plugin.TestDeliverExecutedAnswer(5, 447, (uint)(10 + i), 6, 1f, 1f);
        Check("many-distinct-activations-are-not-wrongly-limited",
            plugin.TestHealApplied == 23 && plugin.TestHealAppliedKeys == 23);
    }

    public static int Main(string[] args)
    {
        try
        {
            Console.WriteLine("ACTIVE_ITEM_AUTHORITY_START");
            Console.Out.Flush();
            OtherSlotAnswerMustNotClearThisPending();
            OtherItemAnswerMustNotClearThisPending();
            OwnSlotAnswerClearsThisPendingExactlyOnce();
            HealStillAppliesOncePerActivationOnEveryProcess();
            OwnSlotHealAppliesForItsOwnActivation();
            RejectedAnswerAlsoBelongsToItsOwner();
            EscapeProfilesKeepTheirOwnAnswerSemantics();
            RealSendIsRetransmittedWhenTheRequestIsLost();
            ForeignAnswerThenTheRealTickStillRetransmits();
            RepeatedAndGlobalHealAnswersAreNotWronglyLimited();
        }
        catch (Exception exception)
        {
            Console.WriteLine("CRASH " + exception.GetType().FullName + ": " + exception.Message);
            Console.Out.Flush();
            return 2;
        }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false realAnswerDatagram=true"
            + (failedNames.Count == 0 ? "" : " failed=" + string.Join(",", failedNames.ToArray())));
        Console.Out.Flush();
        return failures == 0 ? 0 : 1;
    }
}
