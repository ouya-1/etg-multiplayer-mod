using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object a, Object b)
        {
            bool x = ReferenceEquals(a, null) || a.destroyed, y = ReferenceEquals(b, null) || b.destroyed;
            return x || y ? x == y : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public struct Vector2 { public float x, y; }
    public class Transform { public Vector2 position; }
    public class GameObject { public void SetActive(bool value) {} }
    public static class Time { public static float unscaledTime; }
}
public class PlayerController : UnityEngine.Object {}
public class PickupObject : UnityEngine.Object
{
    private static int sequence;
    private readonly int id = ++sequence;
    public int PickupObjectId = 478, ammo = 37;
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public int GetInstanceID() { return id; }
}
public class Gun : PickupObject {}
public class DebrisObject : UnityEngine.Object { public GameObject gameObject = new GameObject(); }
public class GunberMuncherController : UnityEngine.Object { public int RequiredNumberOfGuns = 2, m_gunsTossed; }
public class WitchCauldronController : UnityEngine.Object {}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private enum NpcDebitEvidence { Prepared, Removed, Uncertain }
        private enum NpcRewardEvidence { None, Observed, Returned, Uncertain }
        private sealed class PickupState { public int pickupId, ammo, flags; }
        private sealed class RecoveryEquipment { public PickupState state; }
        private sealed class NpcGunPayment
        {
            public UnityEngine.Object owner;
            public PlayerController player;
            public bool removed = true, current = true;
        }
        private sealed class NpcContribution
        {
            public Guid participant, operation;
            public uint epoch;
            public int floor, rewardId;
            public NpcDebitEvidence debit;
            public NpcRewardEvidence rewardEvidence;
            public RecoveryEquipment rewardEquipment;
            public PickupObject reward;
            public NpcGunPayment payment;
        }
        private sealed class NpcRewardOrigin
        {
            public UnityEngine.Object owner;
            public PlayerController player;
            public PickupObject pickup;
            public DebrisObject debris;
            public Guid operation;
            public uint epoch;
            public int floor, generation;
        }
        private sealed class NetPickup
        {
            public int netId, pickupObjectId;
            public PickupObject pickup;
            public DebrisObject debris;
            public PickupState state;
            public Guid owner;
            public Vector2 position;
        }
        private sealed class LocalDrop { public PickupObject pickup; public DebrisObject debris; public uint epoch; public int floor; }
        private sealed class PendingDrop { public PickupState state; public LocalDrop escrow; public byte[] packet; }
        private const byte MsgPickupDrop = 1;
        private readonly Dictionary<PickupObject, NpcRewardOrigin> npcRewardOrigins = new Dictionary<PickupObject, NpcRewardOrigin>();
        private readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
        private readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        private readonly Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        private int nextPickupNetId = 1, nextDropId = 1, myFloor = 1, hostFloorCounter = 1, mySlot = 1, generation;
        private uint sessionEpoch = 7;
        private bool IsClient, sessionStarted = true, ready = true, writeOk = true;
        private Guid participantId = Guid.NewGuid();
        private PlayerController player = new PlayerController();
        private int writes, tracks, publishes, fanouts, owned, destroyed, sends, errors, captures;
        private Action captureCallback, writeCallback, trackCallback, publishCallback;
        private bool NpcRewardOriginCurrent(NpcRewardOrigin origin)
        {
            return sessionStarted && origin.epoch == sessionEpoch && origin.floor == (IsClient ? myFloor : hostFloorCounter)
                && origin.generation == generation;
        }
        private bool CanUseLocalNpc(PlayerController value) { return ready && ReferenceEquals(player, value); }
        private static bool NpcGunPaymentCurrent(NpcGunPayment payment) { return payment.current; }
        private static bool SameNpcEquipment(RecoveryEquipment a, RecoveryEquipment b)
        {
            return a.state.pickupId == b.state.pickupId && a.state.ammo == b.state.ammo && a.state.flags == b.state.flags;
        }
        private RecoveryEquipment CaptureRecoveryEquipment(PickupObject pickup)
        {
            captures++;
            if (captureCallback != null) captureCallback();
            return Equipment(pickup);
        }
        private static RecoveryEquipment Equipment(PickupObject pickup)
        {
            return new RecoveryEquipment { state = new PickupState { pickupId = pickup.PickupObjectId, ammo = pickup.ammo } };
        }
        private bool PersistNpcContributionState() { writes++; if (writeCallback != null) writeCallback(); return writeOk; }
        private void TrackPickup(NetPickup entry)
        {
            tracks++;
            netPickupsById[entry.netId] = entry;
            netPickupsByObject[entry.pickup.GetInstanceID()] = entry;
            if (trackCallback != null) trackCallback();
        }
        private void PublishPickupDefinition(NetPickup entry) { publishes++; if (publishCallback != null) publishCallback(); }
        private void ReportNpcInteractionError(Exception error) { errors++; }
        private void LogBoth(string value) { errors++; }
        private PickupState CapturePickupState(PickupObject pickup) { return Equipment(pickup).state; }
        private void TraceNpcRewardOrigin(PickupObject pickup, string stage, DebrisObject debris) {}
        private void FlushNpcRewardReceipt(PickupObject pickup) {}
        private bool IsPersonalBossDrop(PickupObject pickup, PickupState state) { return false; }
        private void RegisterPersonalWorldLoot(PickupObject pickup, PickupState state, bool boss) { fanouts++; }
        private void RegisterOwnedHostPickup(int id, PickupObject pickup, Guid owner) { owned++; }
        private void DestroyGroundPickup(PickupObject pickup, string reason) { destroyed++; }
        private byte[] BuildPickupMessage(byte type, int id, PickupState state, Vector2 position, Guid winner, int slot) { return new byte[40]; }
        private byte[] WrapRunPacket(byte[] packet) { return packet; }
        private void DetachPickupInteraction(PickupObject pickup) {}
        private void SendPendingDrop(PendingDrop pending) { sends++; }
        partial void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled);
        partial void NpcRewardPickupGate(PickupObject pickup, ref bool blocked);
        partial void CommitNpcRewardPickup(PickupObject pickup);
        partial void TickNpcRewardDelivery();
        partial void QueueNpcRewardDelivery(NpcRewardOrigin origin);
        partial void ResetNpcRewardDelivery();

        private static int checks, failures;
        private static void Check(bool value, string name)
        {
            checks++; if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        private static EtgMultiplayerPlugin Fresh(bool witch)
        {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            NpcRewardOrigin origin = new NpcRewardOrigin { epoch = p.sessionEpoch, floor = 1,
                owner = witch ? (UnityEngine.Object)new WitchCauldronController() : new GunberMuncherController(),
                player = p.player, operation = Guid.NewGuid(), pickup = new Gun(), debris = new DebrisObject() };
            p.npcRewardOrigins.Add(origin.pickup, origin);
            for (int i = 0; i < (witch ? 1 : 2); i++)
                p.npcContributions.Add(new NpcContribution { participant = p.participantId, operation = origin.operation,
                    epoch = p.sessionEpoch, floor = 1, debit = NpcDebitEvidence.Removed,
                    rewardEvidence = NpcRewardEvidence.Returned, rewardEquipment = Equipment(origin.pickup),
                    rewardId = origin.pickup.PickupObjectId, reward = origin.pickup,
                    payment = new NpcGunPayment { owner = origin.owner, player = p.player } });
            return p;
        }
        private NpcRewardOrigin Origin() { foreach (NpcRewardOrigin o in npcRewardOrigins.Values) return o; return null; }
        private void Ground(NpcRewardOrigin origin, DebrisObject debris)
        {
            LocalDrop drop = new LocalDrop { pickup = origin.pickup, debris = debris, epoch = sessionEpoch,
                floor = IsClient ? myFloor : hostFloorCounter };
            pendingLocalDrops[origin.pickup.GetInstanceID()] = drop;
            GroundedLocalDrop(origin.pickup.GetInstanceID(), drop);
        }
        private void Ground() { NpcRewardOrigin o = Origin(); Ground(o, o.debris); }
        private bool Blocked(PickupObject pickup) { bool blocked = false; NpcRewardPickupGate(pickup, ref blocked); return blocked; }
        private void Tick() { Time.unscaledTime += 1; TickNpcRewardDelivery(); }
        private bool Published() { return publishes > 0 && !Blocked(Origin().pickup); }
        public static int Main()
        {
            EtgMultiplayerPlugin p = Fresh(false); NpcRewardOrigin o = p.Origin();
            Check(p.Blocked(o.pickup), "known reward blocked before landing");
            p.Ground();
            Check(p.Published() && p.fanouts == 0 && p.owned == 0 && p.destroyed == 0, "host routes exact reward outside generic classification");
            Check(p.netPickupsById.Count == 1 && p.netPickupsById[1].state.ammo == 37
                && p.netPickupsById[1].state.flags == 0 && p.netPickupsById[1].owner == p.participantId,
                "one payer-owned original with unchanged unowned flag and ammo");
            p.Ground(); p.QueueNpcRewardDelivery(o); p.Tick();
            Check(p.publishes == 1 && p.nextPickupNetId == 2, "duplicate callbacks retain one identity");
            p.CommitNpcRewardPickup(o.pickup);
            Check(!p.Blocked(o.pickup) && p.npcRewardDeliveries.Count == 0, "commit releases only runtime pickup classification");
            p.Ground(o, o.debris);
            Check(p.fanouts == 1, "subsequent drop no longer inherits NPC provenance");

            p = Fresh(true); p.Ground(); Check(p.Published(), "Witch single paid result routed");
            p = Fresh(false); p.IsClient = true; p.Ground(); p.Tick();
            Check(p.destroyed == 0 && p.fanouts == 0 && p.publishes == 0 && p.Blocked(p.Origin().pickup)
                && p.sends == 0, "client replica held without escrow request or permission");
            p = Fresh(false); o = p.Origin(); p.npcRewardOrigins.Clear(); p.Ground(o, o.debris);
            Check(p.fanouts == 1, "unknown ordinary host reward keeps existing behavior");
            p = Fresh(false); o = p.Origin(); p.npcRewardOrigins.Clear(); p.IsClient = true; p.Ground(o, o.debris);
            Check(p.destroyed == 1, "unknown ordinary client drop still uses original classification");
            p = Fresh(false); o = p.Origin(); DebrisObject debris = o.debris; o.debris = null;
            foreach (NpcContribution r in p.npcContributions) r.rewardEvidence = NpcRewardEvidence.Observed;
            p.Ground(o, debris);
            Check(p.publishes == 0 && p.Blocked(o.pickup) && p.fanouts == 0, "early landing cannot grant an observed-only result");
            o.debris = debris;
            foreach (NpcContribution r in p.npcContributions) r.rewardEvidence = NpcRewardEvidence.Returned;
            p.QueueNpcRewardDelivery(o); p.Tick();
            Check(p.Published(), "native return unblocks previously grounded result on retry");

            Action<EtgMultiplayerPlugin>[] invalid = {
                q => q.npcContributions.RemoveAt(0),
                q => q.npcContributions.Add(q.npcContributions[0]),
                q => q.npcContributions[0].debit = NpcDebitEvidence.Uncertain,
                q => q.npcContributions[0].rewardEvidence = NpcRewardEvidence.Uncertain,
                q => q.npcContributions[0].reward = new Gun(),
                q => q.npcContributions[0].rewardEquipment.state.ammo++,
                q => q.npcContributions[0].participant = Guid.NewGuid(),
                q => q.npcContributions[0].epoch++,
                q => q.npcContributions[0].floor++,
                q => q.npcContributions[0].payment = null,
                q => q.npcContributions[0].payment.current = false,
                q => q.npcContributions[0].payment.removed = false,
                q => q.npcContributions[0].payment.owner = new GunberMuncherController(),
                q => q.npcContributions[0].payment.player = new PlayerController(),
                q => q.Origin().operation = Guid.Empty,
                q => q.Origin().owner.destroyed = true,
                q => q.Origin().generation++,
                q => q.ready = false
            };
            for (int i = 0; i < invalid.Length; i++)
            {
                p = Fresh(false); invalid[i](p); p.Ground();
                Check(p.publishes == 0 && p.Blocked(p.Origin().pickup), "invalid payment/result remains held " + i);
            }
            p = Fresh(true); p.npcContributions.Add(p.npcContributions[0]); p.Ground();
            Check(p.publishes == 0, "Witch duplicate contribution not authorized");
            p = Fresh(false); GunberMuncherController evil = (GunberMuncherController)p.Origin().owner;
            evil.RequiredNumberOfGuns = 10; evil.m_gunsTossed = 9; p.Ground();
            Check(p.publishes == 0, "evil native quota not bypassed");
            evil.m_gunsTossed = 10; p.Tick();
            Check(p.Published(), "evil native progress plus current verified donations accepted");
            p = Fresh(false); p.writeOk = false; p.Ground();
            Check(p.publishes == 0 && p.nextPickupNetId == 1 && p.Blocked(p.Origin().pickup), "failed durable receipt write allocates no identity");
            p.writeOk = true; p.Tick(); Check(p.Published(), "writer recovery retries original reward");
            p = Fresh(false); p.Origin().pickup.ammo++; p.Ground();
            Check(p.publishes == 0, "changed actual equipment cannot use old receipt");
            p = Fresh(false); p.writeCallback = delegate { p.sessionEpoch++; }; p.Ground();
            Check(p.publishes == 0 && p.nextPickupNetId == 1, "write callback epoch change aborts before registration");
            p = Fresh(false); p.captureCallback = delegate { if (p.captures == 2) p.generation++; }; p.Ground();
            Check(p.publishes == 0 && p.nextPickupNetId == 1, "second capture callback generation change aborts");
            p = Fresh(false); p.captureCallback = delegate {
                if (p.captures == 2) p.npcContributions[0].rewardEvidence = NpcRewardEvidence.Uncertain;
            }; p.Ground();
            Check(p.publishes == 0, "postwrite capture callback revalidates evidence not only context");
            p = Fresh(false); p.writeCallback = delegate { p.Ground(); p.Tick(); }; p.Ground();
            Check(p.publishes == 1 && p.nextPickupNetId == 2, "reentrant callbacks allocate one result");
            p = Fresh(false); p.publishCallback = delegate { throw new Exception("publish"); }; p.Ground();
            Check(p.Blocked(p.Origin().pickup) && p.netPickupsById.Count == 1, "publish failure keeps tracked result blocked");
            p.publishCallback = null; p.Tick();
            Check(p.Published() && p.nextPickupNetId == 2 && p.netPickupsById.Count == 1, "publish retry reuses same entry and identity");
            p = Fresh(false); p.trackCallback = delegate { throw new Exception("track"); }; p.Ground();
            p.trackCallback = null; p.Tick();
            Check(p.Published() && p.nextPickupNetId == 2, "partial track failure reuses same entry");
            p = Fresh(false); p.publishCallback = delegate { throw new Exception("publish"); }; p.Ground();
            p.publishCallback = null; p.netPickupsById[1] = new NetPickup(); p.Tick();
            Check(p.publishes == 1 && p.Blocked(p.Origin().pickup), "retry never overwrites another entry's identity");
            p = Fresh(false); p.trackCallback = delegate { p.sessionEpoch++; }; p.Ground();
            Check(p.publishes == 0 && p.Blocked(p.Origin().pickup), "posttrack context invalidation blocks permission");
            p = Fresh(false); for (int i = 0; i < 512; i++) p.netPickupsById[i + 20] = new NetPickup();
            p.Ground(); Check(p.publishes == 0 && p.nextPickupNetId == 1, "pickup table capacity retains blocked original");
            p = Fresh(false); o = p.Origin(); p.Ground(o, new DebrisObject());
            Check(p.publishes == 0 && p.Blocked(o.pickup), "different landed debris never substitutes actual native result");
            p = Fresh(false); p.Ground(); p.Origin().pickup.destroyed = true; p.Tick();
            Check(p.npcRewardDeliveries.Count == 0, "destroyed result releases pending runtime bookkeeping");
            p = Fresh(false); p.Ground(); p.ResetNpcRewardDelivery();
            Check(p.npcRewardDeliveries.Count == 0 && p.Blocked(p.Origin().pickup), "delivery reset alone cannot authorize remaining origin");
            Console.WriteLine("NPC-DELIVERY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
