namespace UnityEngine
{
    public struct Quaternion { public static Quaternion identity; }
    static class Object
    {
        public static T Instantiate<T>(T source, Vector2 position, Quaternion rotation) { throw new NotSupportedException(); }
    }
}
namespace EtgMultiplayer
{
    public partial class F1RatPitSweep
    {
        const float PeerTimeout = 5f;
        const byte ProtocolRevision = WireProtocol.Revision;
        const uint Magic = WireProtocol.Magic;
        int myFloor = 7;
        static F1RatPitSweep Instance { get { return current; } }
        static readonly System.Reflection.FieldInfo RatBossRoomField = null;
        public class ResourcefulRatBossRoomController
        {
            public ResourcefulRatBossRoomController transform { get { return this; } }
            public Vector2 position = new Vector2(1, 1);
        }
        public class MetalGearRatRoomController
        {
            public MetalGearRatRoomController transform { get { return this; } }
            public Vector2 position = new Vector2(2, 2);
        }
        readonly RoomHandler rat = new RoomHandler { basePosition = 1 };
        internal static RoomHandler RoomAt(int cell) { return cell == 1 ? current.rat : cell == 2 ? current.mech : current.reward; }
        void RelocateDownedAnchorsTo(Vector2 cell) {}

        struct SharedKeyChimeClaim {}
        internal partial class CompatPickupWireMap
        {
            public int ToWirePickupId(int id, bool gun = false) { return id; }
            public ulong CatalogStamp { get { return 1; } }
        }
        readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        readonly HashSet<PickupState> pickupAcquisitions = new HashSet<PickupState>();
        bool rejectRetirement, failPublication, failSend;
        int throwAfterTrack = -1, sends, discarded, spawnCalls;
        string collapseLog;

        class Gun : PickupObject { public DebrisObject DropGun(float force) { throw new NotSupportedException(); } }
        class DebrisObject
        {
            public PickupObject pickup;
            public bool Static = true;
            public Action OnGrounded;
            public T GetComponentInChildren<T>() where T : class { return pickup as T; }
        }
        class SpawnScope
        {
            public bool active;
            public void Enter() { active = true; }
            public void Clear() { active = false; }
        }
        class PickupRuntime { public readonly SpawnScope spawn = new SpawnScope(); }
        readonly PickupRuntime pickupsLocalState = new PickupRuntime();
        static byte EquipmentKind(PickupObject pickup) { return 1; }
        void ApplyPickupState(PickupObject pickup, PickupState state, bool owned) { pickup.ammo = state.ammo; }
        void AlignSharedPickup(NetPickup entry) {}
        void DetachPickupInteraction(PickupObject pickup) {}
        bool IsSecretRoom(RoomHandler room) { return false; }
        void RecordClientSecretRoomSpawn(Vector2 pos, int id) { throw new NotSupportedException(); }
        void CleanupClientSecretRoomPrePlacedDuplicates(Vector2 pos, int id, PickupObject pickup) { throw new NotSupportedException(); }
        void TrackPickup(NetPickup entry)
        {
            netPickupsById.Add(entry.netId, entry);
            if (entry.pickupObjectId == throwAfterTrack) throw new InvalidOperationException("already registered");
        }
        void DestroyGroundPickup(PickupObject pickup, string reason, DebrisObject debris)
        {
            Check(debris.pickup == pickup && pickup.position.x == 100, "discard the candidate only");
            discarded++;
        }

        static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        static bool TryMetronomeGun(PickupState state, out int gun, out Type layout, CompatPickupWireMap map)
        {
            gun = -1;
            layout = null;
            return !current.rejectRetirement;
        }
        void UnregisterPickup(NetPickup entry, bool keep)
        {
            netPickupsById.Remove(entry.netId);
            if (!keep) entry.pickup = null;
        }
        void SendPickupOutcomePacket(byte[] packet, Peer peer)
        {
            sends++;
            if (failSend) throw new InvalidOperationException("send after retirement");
        }
        Guid ParticipantForSlot(int slot) { throw new Exception("unexpected winner"); }
        static KeyBulletPickup OrdinarySharedKey(PickupState state, PickupObject pickup) { throw new Exception("unexpected credit"); }
        void CommitNpcRewardPickup(PickupObject pickup) {}
        void CommitRainbowChoice(NetPickup entry) { throw new NotSupportedException(); }
        void ApplySpreadAmmoTeammateShare() { throw new NotSupportedException(); }
        void NoteSharedKeyCollected() { throw new NotSupportedException(); }
        void PlaySharedGroundKeyPickupChime() { throw new NotSupportedException(); }

        NetPickup Ground(int room, int id, Guid owner)
        {
            rat.TargetPitfallRoom = mech;
            mech.TargetPitfallRoom = reward;
            var pickup = new PickupObject { id = id, ammo = 17, position = new Vector2(room, room) };
            var entry = new NetPickup { pickup = pickup, state = CapturePickupState(pickup), pickupObjectId = id,
                netId = pickupGrantAndIdentity.TakePickupNetId(), owner = owner, position = pickup.position };
            netPickupsById.Add(entry.netId, entry);
            return entry;
        }

        void RefusedTransfer(string failure)
        {
            NetPickup source = Ground(2, 23, Guid.NewGuid());
            if (failure == "encode") rejectRetirement = true;
            if (failure == "create") sharedFails.Add(23);
            if (failure == "throw") throws = 23;
            if (failure == "full")
                for (int index = 1; index < PickupOutstandingCapacity; index++)
                {
                    var pending = new PickupOutcome();
                    pending.beneficiaries.Add(source.owner);
                    pickupOutcomes.Add(-index, pending);
                }
            int initial = netPickupsById.Count;
            int outcomes = pickupOutcomes.Count;
            HostMechRoomRewardPitfallPostfix(new MetalGearRatRoomController());
            Check(!source.claimed && source.pickup != null && pickupOutcomes.Count == outcomes && netPickupsById.Count == initial
                && spawnCalls == (failure == "full" ? 0 : 1)
                && discarded == (failure == "encode" ? 1 : 0) && !pickupsLocalState.spawn.active
                && netPickupsById[source.netId] == source && published.Count == 0 && collapseLog.EndsWith("relocated=0 punchout=0 skipped=1"),
                failure + ": source alone survives refusal");
        }

        void GroundSuccess(int phase, string failure)
        {
            Guid owner = phase == 1 ? Guid.Empty : Guid.NewGuid();
            NetPickup source = Ground(phase, 42, owner);
            NetPickup other = Ground(3, 43, Guid.Empty);
            peers.Add(new PeerHandle { id = 1 }, new Peer { participantId = Guid.NewGuid(), assignedSlot = 1 });
            failSend = failure == "send";
            failPublication = failure == "publish";
            if (failure == "after-track") throwAfterTrack = 42;
            if (failure == "full")
                while (netPickupsById.Count < PickupSpawnCapacity) Ground(3, 70, Guid.Empty);
            int initial = netPickupsById.Count;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                if (phase == 1) HostRatBossRoomPitfallPostfix(new ResourcefulRatBossRoomController());
                else HostMechRoomRewardPitfallPostfix(new MetalGearRatRoomController());
            }
            Check(source.claimed && source.pickup == null && !netPickupsById.ContainsKey(source.netId) && sends == 1
                && pickupOutcomes.Count == 1 && pickupOutcomes[source.netId].packet[22] == 255, "source retired once");
            Check(netPickupsById.Count == initial && netPickupsById[other.netId] == other && !other.claimed
                && published.Count == (failure == "after-track" ? 0 : 1) && drops.SequenceEqual(new int[] {42})
                && collapseLog.EndsWith("relocated=1 punchout=0 skipped=0"), failure + ": one replacement");
            NetPickup result = netPickupsById.Values.Single(item => item.pickupObjectId == 42);
            source.state.extra[0] = 66;
            int expected = phase == 1 ? 2 : 100;
            Check(result.owner == owner && result.pickup.ammo == 17 && (int)result.state.extra[0] == 17
                && result.position.x == expected && result.position.y == expected
                && result.pickup.position.x == expected && result.pickup.position.y == expected
                && floorSweepSilentDepth == 0 && pitSweepTransaction.scratchSweepPickups.Count == 0, "owner, state and scratch");
        }

        void SuccessiveRooms()
        {
            Guid owner = Guid.NewGuid();
            Ground(1, 44, owner);
            HostRatBossRoomPitfallPostfix(new ResourcefulRatBossRoomController());
            NetPickup late = Ground(1, 45, Guid.Empty);
            HostRatBossRoomPitfallPostfix(new ResourcefulRatBossRoomController());
            HostMechRoomRewardPitfallPostfix(new MetalGearRatRoomController());
            NetPickup final = netPickupsById.Values.Single(item => item.pickupObjectId == 44);
            Check(netPickupsById.Count == 2 && !late.claimed && final.owner == owner && final.position.x == 100
                && published.SequenceEqual(new int[] { 44, 44 }) && pickupOutcomes.Count == 2, "once per source room, not per floor");
        }

        static void CollapseGroundCases()
        {
            foreach (string failure in new string[] { "encode", "create", "throw", "full" })
                new F1RatPitSweep().RefusedTransfer(failure);
            new F1RatPitSweep().GroundSuccess(1, "none");
            new F1RatPitSweep().SuccessiveRooms();
            foreach (string failure in new string[] { "none", "send", "publish", "after-track", "full" })
                new F1RatPitSweep().GroundSuccess(2, failure);
        }
    }
}
