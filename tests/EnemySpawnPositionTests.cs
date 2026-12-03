namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 operator *(Vector3 value, float scale)
        { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static Vector3 operator /(Vector3 value, float scale)
        { return new Vector3(value.x / scale, value.y / scale, value.z / scale); }
        public static Vector3 LerpUnclamped(Vector3 start, Vector3 end, float amount)
        { return start + (end - start) * amount; }
    }

    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
        public static readonly IntVector2 Zero = new IntVector2(0, 0);
        public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
        public override int GetHashCode() { return x * 397 ^ y; }
    }

    public class Transform { public Vector3 position; }
    public class GameObject { public Transform transform = new Transform(); }
    public class SpeculativeRigidbody
    {
        public IntVector2 ImpartedPixelsToMove;
        public bool isActiveAndEnabled = true;
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static float Min(float left, float right) { return Math.Min(left, right); } }
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler { public RoomArea area = new RoomArea(); }
    public static class FixtureRoomLookup
    {
        public static bool RoomAvailable = true;
        public static RoomHandler GetAbsoluteRoom(this Vector3 position)
        {
            if (!RoomAvailable) return null;
            return new RoomHandler { area = new RoomArea { basePosition = new IntVector2((int)position.x, (int)position.y) } };
        }
    }
}

namespace EtgMultiplayer
{
    public class AIActor
    {
        public GameObject gameObject = new GameObject();
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        public bool IgnoreForRoomClear, IsHarmlessEnemy;
        public Transform transform { get { return gameObject.transform; } }
    }

    public class AIActorDummy : AIActor { public AIActor realBody; }
    public sealed class EnemyReplica { public bool engaged; }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private const byte MsgEnemySpawn = 0x13;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly PendingCreationQueue<int, byte[]> pendingEnemySpawns = new PendingCreationQueue<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnemySpawnAt = new Dictionary<int, float>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly HashSet<int> pendingTransmogrifiedIds = new HashSet<int>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private bool canCreate;
        private int spawnReceiveDiag = 8;
        private byte[] materializedDefinition;
        private Vector3 materializedPosition;
        private float materializedArrival;
        private List<BulletKingToadieWire.Record> materializedToadieEvents;
        private readonly List<AIActor> pendingEnemySpawnPositions = new List<AIActor>();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private bool sessionStarted = true;
        private bool IsClient { get { return true; } }
        private static readonly Dictionary<string, AIActor> admittedPrefabs = new Dictionary<string, AIActor>();
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private readonly Dictionary<int, ClientRoomClearWitness> clientRoomClearWitnesses = new Dictionary<int, ClientRoomClearWitness>();
        private readonly Dictionary<int, KeyValuePair<int, uint>> clientRoomClearEnemyRooms = new Dictionary<int, KeyValuePair<int, uint>>();
        private sealed class NetworkRoom { public int enemies = 0; public byte flags = 0; public uint sequence; }
        private sealed class ClientRoomClearWitness
        {
            public bool seenEnemyCount, sawTerminal;
            public int live;
            public uint birthAfterSequence, cycle, lastClearSequence;
        }
        private int hostFloorCounter = 4;
        private sealed class EnemyState
        {
            public string guid;
            public AIActor actor;
            public Vector3 prev, net;
            public uint sampleSeq, positionSeq;
            public bool hasSampleSeq, hasPositionSeq;
            public Vector3 publishedPosition;
            public bool hasPublishedPosition;
            public int floor;
            public float lastPacket, lastPoseAt, createdAt;
            public float positionReceivedAt = -99f;
            public long poses;
            public bool clientTerminal = false;
            public bool displacerImage;
            public PositionSampleHistory history = new PositionSampleHistory(0.1f);
            public bool flip, hittable, visible, gone, inactive, engaged, bodyFrameRewound;
            public byte clipIndex, frameIndex, shadowSprite;
            public float clipFps, rootTimeScale = 1f, bodyHeight;
            public EnemyGunPose gunPose;
            public bool beamHoldActive, gunHidden, handHidden;
            public EnemyReplica replica = new EnemyReplica();
        }
        private sealed class PendingEnemyPose
        {
            public bool beamHoldActive;
            public Vector3 position;
            public float receivedAt;
            public bool flip;
            public byte clip, frame;
            public bool hittable, visible, gone, inactive, engaged;
            public byte shadowSprite = 255;
            public float height, clipFps, rootTimeScale = 1f;
            public EnemyGunPose gunPose;
            public bool gunHidden, handHidden;
            public uint seq;
        }
        private sealed class EnemyGunPose { }
        private sealed class EnemySample
        {
            public uint seq;
            public float x, y, clipFps, rootTimeScale, height;
            public bool flip, hittable, visible, gone, inactive, engaged, gunHidden, handHidden, beamHoldActive;
            public byte clip, frame, shadowSprite;
            public EnemyGunPose gunPose;
        }

        private static readonly List<string> failures = new List<string>();
        private static int checks;

        private bool CanCreateEnemyDummies() { return canCreate; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static AIActor FindLoadedEnemyRoomClearPrefab(string guid)
        {
            AIActor prefab;
            return admittedPrefabs.TryGetValue(guid, out prefab) ? prefab : null;
        }
        private static AIActor FindEnemyDummyRealBody(AIActorDummy dummy) { return dummy.realBody; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string message) { }
        private void RecordSpawnForTest(byte[] packet, Vector3 position, float arrival, List<BulletKingToadieWire.Record> toadieEvents)
        {
            materializedDefinition = packet;
            materializedPosition = position;
            materializedArrival = arrival;
            materializedToadieEvents = toadieEvents;
        }
        private byte[] PendingDefinition(int id)
        {
            byte[] definition;
            pendingEnemySpawns.TryGetValue(id, out definition);
            return definition;
        }

        private void AddCatalogGuid(string guid) { }
        private AIActor ResolveEnemyResourcePrefab(string guid)
        {
            resolvedRoomClearPrefabs.Add(guid);
            AIActor prefab;
            return coldRoomClearPrefabs.TryGetValue(guid, out prefab) ? prefab : null;
        }
        private string EnemyResourceIdentity(AIActor actor) { return "fixture"; }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private bool BroadcastWorldPacket(byte[] packet) { sentPackets.Add(packet); return true; }
        private void ApplyEnemyPresence(EnemyState state) { }
        private void ApplyEnemyVisibility(EnemyState state) { }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures.Add(name);
        }

        private static void CheckRoomClearAdmission()
        {
            var client = new EtgMultiplayerPlugin { canCreate = true };
            var originalPosition = new Vector3(5, 6, 0);
            var birth = new EnemyState { guid = "room-clear-fixture", net = originalPosition };
            admittedPrefabs[birth.guid] = new AIActor();
            int roomKey = NetworkRoomKey(new IntVector2(5, 6));
            var oldOpen = new NetworkRoom { sequence = 9 };
            client.networkRooms.Add(roomKey, oldOpen);
            client.workGovernor.BeginFrame(0);
            client.HandleEnemySpawn(client.BuildEnemyDefinition(71, birth));
            Check(client.materializedDefinition == null && client.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassEnemy) == 0
                && client.clientRoomClearEnemyRooms.ContainsKey(71), "ready spawn records room arrival before materialization");

            birth.net = new Vector3(8, 9, 0);
            client.HandleEnemySpawn(client.BuildEnemyDefinition(71, birth));
            client.NoteClientRoomClearBirth(71, admittedPrefabs[birth.guid], birth.net);
            KeyValuePair<int, uint> arrival;
            Check(client.clientRoomClearEnemyRooms.TryGetValue(71, out arrival) && arrival.Key == roomKey
                && client.clientRoomClearWitnesses[roomKey].live == 1,
                "refresh and replica fallback neither move nor double-register the original arrival");
            client.NoteClientRoomClearTerminal(71, false);
            client.NoteClientRoomClearTerminal(71, false);
            client.tombstones.Add(71);
            client.DrainPendingEnemySpawns();
            Check(client.materializedDefinition == null && client.pendingEnemySpawns.Count == 0
                && !client.ConsumeClientRoomClear(roomKey, oldOpen), "same-pump terminal does not create a replica or consume an old open state");
            var newOpen = new NetworkRoom { sequence = 10 };
            Check(client.ConsumeClientRoomClear(roomKey, newOpen) && !client.ConsumeClientRoomClear(roomKey, newOpen),
                "same-pump ready birth and terminal yield one authoritative clear without a positive enemy-count sample");

            birth.net = originalPosition;
            client.HandleEnemySpawn(client.BuildEnemyDefinition(72, birth));
            client.NoteClientRoomClearTerminal(72, true);
            Check(!client.ConsumeClientRoomClear(roomKey, newOpen), "silent retirement never supplies a combat terminal");
            admittedPrefabs[birth.guid].IgnoreForRoomClear = true;
            client.HandleEnemySpawn(client.BuildEnemyDefinition(73, birth));
            admittedPrefabs[birth.guid].IgnoreForRoomClear = false;
            admittedPrefabs[birth.guid].IsHarmlessEnemy = true;
            client.HandleEnemySpawn(client.BuildEnemyDefinition(74, birth));
            admittedPrefabs.Clear();
            client.HandleEnemySpawn(client.BuildEnemyDefinition(75, birth));
            admittedPrefabs[birth.guid] = new AIActor();
            client.canCreate = false;
            client.HandleEnemySpawn(client.BuildEnemyDefinition(76, birth));
            Check(client.clientRoomClearEnemyRooms.Count == 0, "ignored, harmless, cold and not-ready definitions are not guessed as births");
            admittedPrefabs.Clear();
        }

        public static int Run()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            string guid = "fixture-enemy";
            EnemyState state = new EnemyState
            {
                guid = guid,
                actor = new AIActor(),
                sampleSeq = 17
            };
            state.actor.transform.position = new Vector3(3f, 4f, 4f);
            byte[] definition = plugin.BuildEnemyDefinition(23, state);
            int positionOffset = 9 + guid.Length;
            Check(definition.Length == 26 + guid.Length, "spawn definition reserves the optional sequence tail");
            Check(BitConverter.ToUInt16(definition, 6) == 23, "spawn definition preserves the entity id");
            Check(BitConverter.ToUInt32(definition, positionOffset + 13) == 17,
                "spawn definition carries its current entity sample sequence");
            Check(BitConverter.ToSingle(definition, positionOffset) == 3f
                && BitConverter.ToSingle(definition, positionOffset + 4) == 4f,
                "spawn definition retains the native position fields");
            uint sequence;
            Check(EtgMultiplayerPlugin.TryReadEnemyDefinitionSampleSequence(definition, positionOffset,
                out sequence) && sequence == 17,
                "receiver reads the appended sequence");
            byte[] legacyDefinition = new byte[definition.Length - 4];
            Array.Copy(definition, legacyDefinition, legacyDefinition.Length);
            Check(!EtgMultiplayerPlugin.TryReadEnemyDefinitionSampleSequence(legacyDefinition, positionOffset,
                out sequence),
                "legacy spawn definition remains valid without the optional sequence");

            AIActor splitChild = new AIActor();
            splitChild.transform.position = new Vector3(2f, 3f, 3f);
            EnemyState hostState = new EnemyState
            {
                actor = splitChild,
                guid = guid,
                floor = 4,
                net = splitChild.transform.position
            };
            plugin.enemyStates.Add(31, hostState);
            plugin.BuildEnemyDefinition(31, hostState);
            splitChild.specRigidbody.ImpartedPixelsToMove = new IntVector2(16, 32);
            plugin.TrackEnemySpawnPosition(splitChild);
            Check(plugin.sentPackets.Count == 0 && plugin.pendingEnemySpawnPositions.Count == 1,
                "pending native physics movement defers the correction");
            plugin.CompletePendingEnemySpawnPositions();
            Check(plugin.sentPackets.Count == 0 && plugin.pendingEnemySpawnPositions.Count == 1,
                "unfinished imparted movement remains pending");
            splitChild.transform.position = new Vector3(44f, 55f, 55f);
            splitChild.specRigidbody.ImpartedPixelsToMove = IntVector2.Zero;
            plugin.CompletePendingEnemySpawnPositions();
            Check(plugin.sentPackets.Count == 1 && plugin.pendingEnemySpawnPositions.Count == 0
                && hostState.sampleSeq == 1
                && hostState.net.x == 44f && hostState.net.y == 55f,
                "physics-completed final position publishes one newer spawn definition");
            if (plugin.sentPackets.Count == 1)
            {
                byte[] correction = plugin.sentPackets[0];
                int correctionPositionOffset = 9 + correction[8];
                Check(BitConverter.ToUInt32(correction, correctionPositionOffset + 13) == 1
                    && BitConverter.ToSingle(correction, correctionPositionOffset) == 44f
                    && correction.Length == correctionPositionOffset + 17,
                    "final-position definition carries its incremented position sequence");
            }
            plugin.CompletePendingEnemySpawnPositions();
            plugin.TrackEnemySpawnPosition(splitChild);
            Check(plugin.sentPackets.Count == 1 && hostState.sampleSeq == 1,
                "completed and unchanged placement does not send another correction");

            AIActor resendActor = new AIActor();
            resendActor.transform.position = new Vector3(5f, 6f, 6f);
            EnemyState resendState = new EnemyState
            {
                actor = resendActor,
                guid = guid,
                sampleSeq = 49,
                publishedPosition = new Vector3(1f, 2f, 2f),
                hasPublishedPosition = true
            };
            plugin.enemySnapBatchSeq = resendState.sampleSeq;
            byte[] movedResend = plugin.BuildEnemyDefinition(50, resendState);
            byte[] samePositionResend = plugin.BuildEnemyDefinition(50, resendState);
            int resendPositionOffset = 9 + movedResend[8];
            Check(BitConverter.ToUInt32(movedResend, resendPositionOffset + 13) == 50
                && BitConverter.ToUInt32(samePositionResend, resendPositionOffset + 13) == 50,
                "ordinary definition resends advance only when their position changes");

            Time.unscaledTime = 12f;
            EnemyState replica = new EnemyState
            {
                sampleSeq = 17,
                hasSampleSeq = true,
                positionSeq = 17,
                hasPositionSeq = true,
                prev = new Vector3(3f, 4f, 4f),
                net = new Vector3(3f, 4f, 4f)
            };
            plugin.ApplyEnemySpawnDefinitionPosition(replica, new Vector3(40f, 50f, 50f), 18);
            Check(replica.sampleSeq == 17 && replica.positionSeq == 18
                && replica.net.x == 40f && replica.net.y == 50f,
                "position correction advances only the replica position watermark");
            float historyX, historyY, historyVx, historyVy;
            Check(replica.history.Count == 1
                && replica.history.TrySampleFromAge(0f, out historyX, out historyY, out historyVx, out historyVy)
                && historyX == 40f && historyY == 50f,
                "corrected position enters the real sequence-ordered interpolation history");
            plugin.ApplyEnemySpawnDefinitionPosition(replica, new Vector3(5f, 6f, 6f), 17);
            Check(replica.sampleSeq == 17 && replica.positionSeq == 18
                && replica.net.x == 40f && replica.history.Count == 1,
                "older duplicate spawn definition cannot roll the replica back");
            plugin.ApplyEnemySpawnDefinitionPosition(replica, new Vector3(8f, 9f, 9f), 18);
            Check(replica.net.x == 40f && replica.history.Count == 1,
                "same-sequence spawn definition is ignored");
            replica.positionSeq = uint.MaxValue;
            plugin.ApplyEnemySpawnDefinitionPosition(replica, new Vector3(60f, 70f, 70f), 0);
            Check(replica.sampleSeq == 17 && replica.positionSeq == 0 && replica.net.x == 60f,
                "newer spawn position remains ordered across sequence wrap");

            EnemyState crossChannelReplica = new EnemyState
            {
                positionSeq = 2,
                hasPositionSeq = true,
                prev = new Vector3(20f, 20f, 20f),
                net = new Vector3(20f, 20f, 20f),
                lastPacket = 21f
            };
            crossChannelReplica.history.Add(20f, 20f, 21f, 2);
            EnemySample olderPositionSnapshot = new EnemySample
            {
                seq = 1,
                x = 10f,
                y = 11f,
                visible = true,
                hittable = true,
                flip = true,
                gone = false,
                inactive = false,
                engaged = true,
                gunHidden = false,
                handHidden = false,
                beamHoldActive = false,
                clip = 2,
                frame = 3,
                shadowSprite = 255,
                clipFps = 12f,
                rootTimeScale = 1f,
                height = 0f,
                gunPose = null
            };
            Check(plugin.ApplyEnemySnapSample(crossChannelReplica, olderPositionSnapshot, 22f)
                && crossChannelReplica.sampleSeq == 1 && crossChannelReplica.positionSeq == 2
                && crossChannelReplica.net.x == 20f && crossChannelReplica.prev.x == 20f
                && crossChannelReplica.history.Count == 1 && crossChannelReplica.visible
                && crossChannelReplica.hittable && crossChannelReplica.flip && crossChannelReplica.engaged,
                "older cross-channel snapshot updates full state without rolling back corrected position");
            EnemySample latestSnapshot = new EnemySample
            {
                seq = 3,
                x = 30f,
                y = 31f,
                visible = false,
                hittable = true,
                flip = false,
                gone = false,
                inactive = false,
                engaged = false,
                gunHidden = false,
                handHidden = false,
                beamHoldActive = false,
                clip = 2,
                frame = 4,
                shadowSprite = 255,
                clipFps = 12f,
                rootTimeScale = 1f,
                height = 0f,
                gunPose = null
            };
            Check(plugin.ApplyEnemySnapSample(crossChannelReplica, latestSnapshot, 23f)
                && crossChannelReplica.sampleSeq == 3 && crossChannelReplica.positionSeq == 3
                && crossChannelReplica.net.x == 30f && crossChannelReplica.history.Count == 2
                && !crossChannelReplica.visible && !crossChannelReplica.engaged,
                "next newer snapshot advances both state and position watermarks");

            EnemyState resentDefinitionReplica = new EnemyState
            {
                sampleSeq = 49,
                hasSampleSeq = true,
                positionSeq = 49,
                hasPositionSeq = true,
                prev = new Vector3(50f, 51f, 51f),
                net = new Vector3(50f, 51f, 51f)
            };
            plugin.ApplyEnemySpawnDefinitionPosition(resentDefinitionReplica,
                new Vector3(60f, 61f, 61f), 50);
            EnemySample sameSequenceSnapshot = new EnemySample
            {
                seq = 50,
                x = 52f,
                y = 53f,
                visible = true,
                hittable = true,
                flip = false,
                gone = false,
                inactive = false,
                engaged = false,
                gunHidden = false,
                handHidden = false,
                beamHoldActive = false,
                clip = 1,
                frame = 2,
                shadowSprite = 255,
                clipFps = 10f,
                rootTimeScale = 1f,
                height = 0f,
                gunPose = null
            };
            Check(resentDefinitionReplica.sampleSeq == 49
                && plugin.ApplyEnemySnapSample(resentDefinitionReplica, sameSequenceSnapshot, 24f)
                && resentDefinitionReplica.sampleSeq == 50 && resentDefinitionReplica.positionSeq == 50
                && resentDefinitionReplica.net.x == 60f && resentDefinitionReplica.visible,
                "ordinary definition resend does not suppress its same-sequence full snapshot");

            AIActor snapshotFirstActor = new AIActor();
            snapshotFirstActor.transform.position = new Vector3(60f, 61f, 61f);
            EnemyState snapshotFirstHost = new EnemyState
            {
                actor = snapshotFirstActor,
                guid = guid,
                sampleSeq = 50,
                publishedPosition = new Vector3(52f, 53f, 53f),
                hasPublishedPosition = true
            };
            plugin.enemySnapBatchSeq = snapshotFirstHost.sampleSeq;
            byte[] snapshotFirstDefinition = plugin.BuildEnemyDefinition(51, snapshotFirstHost);
            EnemyState snapshotFirstReplica = new EnemyState
            {
                sampleSeq = 49,
                hasSampleSeq = true,
                positionSeq = 49,
                hasPositionSeq = true,
                net = new Vector3(50f, 51f, 51f)
            };
            bool snapshotApplied = plugin.ApplyEnemySnapSample(snapshotFirstReplica, sameSequenceSnapshot, 24f);
            plugin.ApplyEnemySpawnDefinitionPosition(snapshotFirstReplica,
                new Vector3(60f, 61f, 61f), 51);
            int snapshotFirstOffset = 9 + snapshotFirstDefinition[8];
            Check(BitConverter.ToUInt32(snapshotFirstDefinition, snapshotFirstOffset + 13) == 51
                && snapshotApplied && snapshotFirstReplica.sampleSeq == 50
                && snapshotFirstReplica.positionSeq == 51 && snapshotFirstReplica.net.x == 60f,
                "snapshot-first ordering still finishes at the newer ordinary definition position");

            plugin.canCreate = true;
            AIActor transformed = new AIActor();
            Vector3 oldCenter = new Vector3(3f, 4f, 4f);
            transformed.transform.position = oldCenter;
            EnemyState newForm = new EnemyState { actor = transformed, net = oldCenter, prev = oldCenter, visible = true };
            plugin.pendingEnemyPoses[71] = new PendingEnemyPose { seq = 7, position = new Vector3(8f, 9f, 9f),
                hittable = true, visible = false, engaged = true, frame = 4, receivedAt = 12f };
            plugin.ApplyTransformPlacementForTest(71, newForm, transformed.gameObject);
            Check(!plugin.pendingEnemyPoses.ContainsKey(71) && newForm.hasSampleSeq && newForm.sampleSeq == 7
                && newForm.hittable && !newForm.visible && newForm.replica.engaged && newForm.frameIndex == 4
                && transformed.transform.position.x == 8f && newForm.net.y == 9f && newForm.history.Count == 1,
                "a newly materialized transformed replica consumes the first pose without a second snapshot");
            EnemyState withoutPose = new EnemyState { actor = new AIActor(), net = oldCenter, visible = true, createdAt = 13f };
            plugin.ApplyTransformPlacementForTest(72, withoutPose, withoutPose.actor.gameObject);
            Check(!withoutPose.hasSampleSeq && withoutPose.visible && !withoutPose.hittable && withoutPose.net.x == 3f,
                "a transform without a buffered pose keeps the event placement and initial flags");
            byte[] queuedNewForm = plugin.BuildEnemyDefinition(73, new EnemyState { actor = transformed, guid = guid, sampleSeq = 22 });
            plugin.HandleEnemySpawn(queuedNewForm);
            plugin.pendingEnemyPoses[73] = new PendingEnemyPose { seq = 21, hittable = true };
            EnemyState queued = new EnemyState { actor = new AIActor() };
            plugin.ApplyTransformPlacementForTest(73, queued, queued.actor.gameObject);
            Check(plugin.pendingTransmogrifiedIds.Contains(73) && plugin.pendingEnemySpawns.ContainsKey(73)
                && plugin.pendingEnemySpawnAt.ContainsKey(73) && plugin.pendingEnemyPoses.ContainsKey(73)
                && !queued.hasSampleSeq, "deferred birth retains its newer position and transform mark for the budgeted retry");

            AIActor pendingActor = new AIActor();
            pendingActor.transform.position = new Vector3(20f, 20f, 20f);
            EnemyState pendingReplica = new EnemyState
            {
                actor = pendingActor,
                sampleSeq = 20,
                hasSampleSeq = true,
                positionSeq = 20,
                hasPositionSeq = true,
                prev = new Vector3(20f, 20f, 20f),
                net = new Vector3(20f, 20f, 20f)
            };
            plugin.pendingEnemyPoses.Add(42, new PendingEnemyPose
            {
                beamHoldActive = false,
                position = new Vector3(19f, 19f, 19f),
                receivedAt = 13f,
                flip = false,
                clip = 0,
                frame = 0,
                hittable = false,
                visible = true,
                gone = false,
                inactive = false,
                engaged = false,
                shadowSprite = 255,
                height = 0f,
                clipFps = 0f,
                rootTimeScale = 1f,
                gunPose = null,
                gunHidden = false,
                handHidden = false,
                seq = 19
            });
            bool appliedOldPose = plugin.ApplyPendingEnemyPoseAfterSpawn(42, pendingReplica,
                pendingReplica.actor.gameObject);
            Check(!appliedOldPose && pendingReplica.sampleSeq == 20 && pendingReplica.net.x == 20f
                && pendingReplica.actor.transform.position.x == 20f && !plugin.pendingEnemyPoses.ContainsKey(42),
                "older pending pose cannot override a newer spawn definition");

            plugin.pendingEnemyPoses.Add(42, new PendingEnemyPose
            {
                position = new Vector3(21f, 22f, 22f),
                receivedAt = 14f,
                seq = 21
            });
            bool appliedNewPose = plugin.ApplyPendingEnemyPoseAfterSpawn(42, pendingReplica,
                pendingReplica.actor.gameObject);
            Check(appliedNewPose && pendingReplica.sampleSeq == 21 && pendingReplica.positionSeq == 21
                && pendingReplica.net.x == 21f
                && pendingReplica.actor.transform.position.x == 21f,
                "newer pending pose applies after the spawn definition");

            AIActor correctedPendingActor = new AIActor();
            correctedPendingActor.transform.position = new Vector3(80f, 81f, 81f);
            EnemyState correctedPendingReplica = new EnemyState
            {
                actor = correctedPendingActor,
                positionSeq = 22,
                hasPositionSeq = true,
                prev = correctedPendingActor.transform.position,
                net = correctedPendingActor.transform.position
            };
            correctedPendingReplica.history.Add(80f, 81f, 16f, 22);
            plugin.pendingEnemyPoses.Add(44, new PendingEnemyPose
            {
                position = new Vector3(19f, 20f, 20f),
                receivedAt = 15f,
                visible = true,
                hittable = true,
                seq = 21
            });
            bool appliedOldFields = plugin.ApplyPendingEnemyPoseAfterSpawn(44, correctedPendingReplica,
                correctedPendingReplica.actor.gameObject);
            Check(appliedOldFields && correctedPendingReplica.sampleSeq == 21
                && correctedPendingReplica.positionSeq == 22 && correctedPendingReplica.net.x == 80f
                && correctedPendingReplica.actor.transform.position.x == 80f
                && correctedPendingReplica.visible && correctedPendingReplica.hittable
                && correctedPendingReplica.history.Count == 1,
                "older pending snapshot fields apply without undoing a newer correction position");

            EnemyState legacyReplica = new EnemyState { actor = new AIActor() };
            plugin.pendingEnemyPoses.Add(43, new PendingEnemyPose
            {
                position = new Vector3(17f, 18f, 18f),
                receivedAt = 15f,
                seq = 17
            });
            bool appliedLegacyPendingPose = plugin.ApplyPendingEnemyPoseAfterSpawn(43, legacyReplica,
                legacyReplica.actor.gameObject);
            Check(appliedLegacyPendingPose && legacyReplica.sampleSeq == 17
                && legacyReplica.actor.transform.position.x == 17f,
                "legacy spawn definitions without sequence retain pending-pose behavior");

            EnemyState movingReplica = new EnemyState();
            Time.unscaledTime = 0f;
            plugin.ApplyEnemySnapSample(movingReplica, new EnemySample { seq = 1, x = 0f }, 0f);
            Time.unscaledTime = 0.1f;
            plugin.ApplyEnemySnapSample(movingReplica, new EnemySample { seq = 2, x = 1f }, 0.1f);
            Time.unscaledTime = 0.2f;
            plugin.ApplyEnemySpawnDefinitionPosition(movingReplica, new Vector3(2f, 0f, 0f), 4);
            Time.unscaledTime = 0.25f;
            Vector3 beforeLateSnapshot = InterpEnemyHistory(movingReplica, 0.1f);
            Check(movingReplica.history.Count == 3 && Math.Abs(beforeLateSnapshot.x - 2.5f) < 0.0001f,
                "three production samples predict forward from the accepted correction");
            bool appliedLateSnapshot = plugin.ApplyEnemySnapSample(movingReplica, new EnemySample
            {
                seq = 3, x = 1.5f, clip = 3, frame = 7, visible = true,
                inactive = true, gone = true, beamHoldActive = true
            }, 0.25f);
            Vector3 afterLateSnapshot = InterpEnemyHistory(movingReplica, 0.1f);
            Console.WriteLine("live old-seq prediction before=" + beforeLateSnapshot.x
                + " after=" + afterLateSnapshot.x);
            Check(appliedLateSnapshot && Math.Abs(afterLateSnapshot.x - beforeLateSnapshot.x) < 0.0001f
                && movingReplica.positionSeq == 4 && movingReplica.net.x == 2f,
                "late full snapshot with older position does not rewind three-sample prediction");
            Check(movingReplica.lastPacket == 0.25f && movingReplica.lastPoseAt == 0.25f
                && movingReplica.clipIndex == 3 && movingReplica.frameIndex == 7
                && movingReplica.visible && movingReplica.inactive && movingReplica.gone
                && movingReplica.beamHoldActive,
                "late full snapshot still refreshes presence beam and animation state");

            Time.unscaledTime = 0.3f;
            bool appliedSamePositionSequence = plugin.ApplyEnemySnapSample(movingReplica,
                new EnemySample { seq = 4, x = 2f, frame = 8 }, 0.3f);
            Check(appliedSamePositionSequence && Math.Abs(InterpEnemyHistory(movingReplica, 0.1f).x - 3f) < 0.0001f
                && movingReplica.lastPacket == 0.3f && movingReplica.frameIndex == 8,
                "same-position sequence updates full state without restarting prediction");
            Time.unscaledTime = 0.35f;
            Check(!plugin.ApplyEnemySnapSample(movingReplica, new EnemySample { seq = 4, x = 90f }, 0.35f)
                && Math.Abs(InterpEnemyHistory(movingReplica, 0.1f).x - 3.5f) < 0.0001f
                && movingReplica.lastPacket == 0.3f,
                "duplicate full snapshot changes neither prediction nor packet freshness");
            Time.unscaledTime = 0.4f;
            plugin.ApplyEnemySnapSample(movingReplica, new EnemySample { seq = 5, x = 4f }, 0.4f);
            Time.unscaledTime = 0.45f;
            Check(Math.Abs(InterpEnemyHistory(movingReplica, 0.1f).x - 4.5f) < 0.0001f,
                "newer live position advances the prediction clock");

            EnemyState pendingClockReplica = new EnemyState { actor = new AIActor() };
            Time.unscaledTime = 1f;
            plugin.ApplyEnemySpawnDefinitionPosition(pendingClockReplica, new Vector3(0f, 0f, 0f), 1);
            Time.unscaledTime = 1.1f;
            plugin.ApplyEnemySpawnDefinitionPosition(pendingClockReplica, new Vector3(1f, 0f, 0f), 2);
            Time.unscaledTime = 1.2f;
            plugin.ApplyEnemySpawnDefinitionPosition(pendingClockReplica, new Vector3(2f, 0f, 0f), 4);
            pendingClockReplica.actor.transform.position = pendingClockReplica.net;
            plugin.pendingEnemyPoses.Add(45, new PendingEnemyPose
            {
                seq = 3, position = new Vector3(1.5f, 0f, 0f), receivedAt = 1.15f,
                clip = 4, frame = 9, visible = true, inactive = true, beamHoldActive = true
            });
            Time.unscaledTime = 1.25f;
            Vector3 beforePendingPose = InterpEnemyHistory(pendingClockReplica, 0.1f);
            bool appliedPendingFields = plugin.ApplyPendingEnemyPoseAfterSpawn(45, pendingClockReplica,
                pendingClockReplica.actor.gameObject);
            Vector3 afterPendingPose = InterpEnemyHistory(pendingClockReplica, 0.1f);
            Console.WriteLine("pending old-seq prediction before=" + beforePendingPose.x
                + " after=" + afterPendingPose.x);
            Check(appliedPendingFields && Math.Abs(beforePendingPose.x - 2.5f) < 0.0001f
                && Math.Abs(afterPendingPose.x - beforePendingPose.x) < 0.0001f
                && pendingClockReplica.positionSeq == 4 && pendingClockReplica.actor.transform.position.x == 2f,
                "older pending position preserves the accepted position prediction clock");
            Check(pendingClockReplica.lastPacket == 1.15f && pendingClockReplica.clipIndex == 4
                && pendingClockReplica.frameIndex == 9 && pendingClockReplica.visible
                && pendingClockReplica.inactive && pendingClockReplica.beamHoldActive,
                "older pending snapshot retains its own receipt time and complete state");

            plugin.pendingEnemyPoses.Add(45, new PendingEnemyPose
            {
                seq = 4, position = new Vector3(2f, 0f, 0f), receivedAt = 1.3f, frame = 10
            });
            Time.unscaledTime = 1.3f;
            Check(plugin.ApplyPendingEnemyPoseAfterSpawn(45, pendingClockReplica, pendingClockReplica.actor.gameObject)
                && Math.Abs(InterpEnemyHistory(pendingClockReplica, 0.1f).x - 3f) < 0.0001f
                && pendingClockReplica.frameIndex == 10 && pendingClockReplica.lastPacket == 1.3f,
                "same-position pending sequence does not restart prediction");
            plugin.pendingEnemyPoses.Add(45, new PendingEnemyPose
            {
                seq = 3, position = new Vector3(90f, 0f, 0f), receivedAt = 1.35f
            });
            Time.unscaledTime = 1.35f;
            Check(!plugin.ApplyPendingEnemyPoseAfterSpawn(45, pendingClockReplica, pendingClockReplica.actor.gameObject)
                && Math.Abs(InterpEnemyHistory(pendingClockReplica, 0.1f).x - 3.5f) < 0.0001f
                && pendingClockReplica.lastPacket == 1.3f && !plugin.pendingEnemyPoses.ContainsKey(45),
                "stale pending full snapshot changes neither prediction nor packet freshness");
            plugin.pendingEnemyPoses.Add(45, new PendingEnemyPose
            {
                seq = 5, position = new Vector3(4f, 0f, 0f), receivedAt = 1.4f
            });
            Time.unscaledTime = 1.45f;
            Check(plugin.ApplyPendingEnemyPoseAfterSpawn(45, pendingClockReplica, pendingClockReplica.actor.gameObject)
                && Math.Abs(InterpEnemyHistory(pendingClockReplica, 0.1f).x - 4.5f) < 0.0001f,
                "newer pending position advances prediction using receipt time rather than application time");

            foreach (bool readinessBlocked in new bool[] { true, false })
            {
                EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin();
                EnemyState sourceState = new EnemyState { guid = "queued-enemy", net = new Vector3(2f, 3f, 0f) };
                byte[] oldDefinition = sender.BuildEnemyDefinition(0, sourceState);
                sourceState.net = new Vector3(12f, 13f, 0f);
                byte[] newDefinition = sender.BuildEnemyDefinition(0, sourceState);
                EtgMultiplayerPlugin deferred = new EtgMultiplayerPlugin { canCreate = !readinessBlocked };
                deferred.workGovernor.BeginFrame(0);
                if (!readinessBlocked) deferred.workGovernor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);
                Time.unscaledTime = 30f;
                deferred.HandleEnemySpawn(newDefinition);
                Time.unscaledTime = 30.1f;
                deferred.HandleEnemySpawn(oldDefinition);
                deferred.DrainPendingEnemySpawns();
                Check(object.ReferenceEquals(deferred.PendingDefinition(0), newDefinition)
                    && deferred.pendingEnemySpawnAt[0] == 30f && deferred.materializedDefinition == null,
                    "deferred newer definition survives an older arrival; readinessBlocked=" + readinessBlocked);
                deferred.canCreate = true;
                deferred.workGovernor.BeginFrame(16);
                Time.unscaledTime = 30.2f;
                deferred.DrainPendingEnemySpawns();
                Check(object.ReferenceEquals(deferred.materializedDefinition, newDefinition)
                    && deferred.materializedPosition.x == 12f && deferred.materializedArrival == 30f
                    && deferred.pendingEnemySpawns.Count == 0 && deferred.pendingEnemySpawnAt.Count == 0
                    && deferred.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassEnemy) == (readinessBlocked ? 1 : 2),
                    "queue drain creates the newest known position once; readinessBlocked=" + readinessBlocked);

                deferred = new EtgMultiplayerPlugin { canCreate = !readinessBlocked };
                deferred.workGovernor.BeginFrame(0);
                Time.unscaledTime = 31f;
                deferred.HandleEnemySpawn(newDefinition);
                deferred.canCreate = true;
                Time.unscaledTime = 31.1f;
                deferred.HandleEnemySpawn(oldDefinition);
                Check(deferred.materializedDefinition == null && deferred.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassEnemy) == 0,
                    "ready receiver does not materialize or spend creation quota");
                deferred.DrainPendingEnemySpawns();
                Check(object.ReferenceEquals(deferred.materializedDefinition, newDefinition)
                    && deferred.materializedPosition.x == 12f && deferred.materializedArrival == 31f,
                    "older arrival when creation resumes uses the newer queued definition; readinessBlocked=" + readinessBlocked);

                deferred = new EtgMultiplayerPlugin { canCreate = !readinessBlocked };
                deferred.HandleEnemySpawn(oldDefinition);
                deferred.HandleEnemySpawn(newDefinition);
                Check(object.ReferenceEquals(deferred.PendingDefinition(0), newDefinition),
                    "newer arrival replaces an older pending definition");
                byte[] sameSequence = (byte[])newDefinition.Clone();
                deferred.HandleEnemySpawn(sameSequence);
                Check(object.ReferenceEquals(deferred.PendingDefinition(0), newDefinition),
                    "equal sequence keeps the first accepted pending definition");

                sourceState.sampleSeq = uint.MaxValue;
                byte[] beforeWrap = sender.BuildEnemyDefinition(0, sourceState);
                sourceState.net = new Vector3(22f, 23f, 0f);
                byte[] afterWrap = sender.BuildEnemyDefinition(0, sourceState);
                deferred = new EtgMultiplayerPlugin { canCreate = !readinessBlocked };
                deferred.HandleEnemySpawn(beforeWrap);
                deferred.HandleEnemySpawn(afterWrap);
                deferred.HandleEnemySpawn(beforeWrap);
                Check(object.ReferenceEquals(deferred.PendingDefinition(0), afterWrap),
                    "pending definition sequence comparison handles wraparound");

                byte[] unsequencedDefinition = new byte[afterWrap.Length - 4];
                Array.Copy(afterWrap, unsequencedDefinition, unsequencedDefinition.Length);
                deferred.HandleEnemySpawn(unsequencedDefinition);
                Check(object.ReferenceEquals(deferred.PendingDefinition(0), afterWrap),
                    "unsequenced retry cannot erase a sequenced pending correction");
                deferred = new EtgMultiplayerPlugin { canCreate = !readinessBlocked };
                deferred.HandleEnemySpawn(unsequencedDefinition);
                deferred.HandleEnemySpawn(afterWrap);
                Check(object.ReferenceEquals(deferred.PendingDefinition(0), afterWrap),
                    "sequenced definition upgrades an unsequenced pending definition");
                deferred.tombstones.Add(0);
                deferred.canCreate = true;
                deferred.workGovernor.BeginFrame(0);
                deferred.HandleEnemySpawn(afterWrap);
                deferred.DrainPendingEnemySpawns();
                Check(deferred.materializedDefinition == null && deferred.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassEnemy) == 0,
                    "tombstoned pending enemy never consumes creation budget or materializes");
            }

            var fifo = new EtgMultiplayerPlugin { canCreate = true };
            var first = new EnemyState { guid = "first", net = new Vector3(1, 0, 0) };
            var second = new EnemyState { guid = "second", net = new Vector3(2, 0, 0) };
            fifo.workGovernor.BeginFrame(0);
            fifo.HandleEnemySpawn(fifo.BuildEnemyDefinition(40, first));
            fifo.HandleEnemySpawn(fifo.BuildEnemyDefinition(20, second));
            var birthEvents = new List<BulletKingToadieWire.Record> { new BulletKingToadieWire.Record() };
            fifo.pendingToadieEvents[40] = birthEvents;
            fifo.pendingToadieEvents[20] = birthEvents;
            first.net = new Vector3(3, 0, 0);
            fifo.HandleEnemySpawn(fifo.BuildEnemyDefinition(40, first));
            second.guid = "changed-guid";
            second.net = new Vector3(4, 0, 0);
            fifo.HandleEnemySpawn(fifo.BuildEnemyDefinition(20, second));
            fifo.DrainPendingEnemySpawns();
            fifo.DrainPendingEnemySpawns();
            Check(fifo.materializedPosition.x == 3 && fifo.pendingEnemySpawns.Count == 1 && fifo.pendingEnemySpawns.ContainsKey(20),
                "oldest birth uses latest position and only one birth drains per frame");
            Check(ReferenceEquals(fifo.materializedToadieEvents, birthEvents) && !fifo.pendingToadieEvents.ContainsKey(40),
                "ordinary position refresh preserves dependent events until materialization");
            fifo.workGovernor.BeginFrame(16);
            fifo.DrainPendingEnemySpawns();
            Check(fifo.materializedPosition.x == 4 && fifo.pendingEnemySpawns.Count == 0, "next frame drains second birth");
            Check(fifo.materializedToadieEvents == null, "a replaced prefab never receives the prior birth's events");
            fifo.HandleEnemySpawn(fifo.BuildEnemyDefinition(40, first));
            fifo.pendingEnemySpawns.Clear();
            fifo.pendingEnemySpawnAt.Clear();
            fifo.workGovernor.BeginFrame(32);
            fifo.DrainPendingEnemySpawns();
            Check(fifo.materializedPosition.x == 4 && fifo.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassEnemy) == 2,
                "floor clear cancels pending birth");

            CheckRoomClearAdmission();
            CheckDeferredRoomClear();
            CheckRoomClearReadiness();
            CheckRoomClearRetirements();

            if (failures.Count != 0)
            {
                Console.Error.WriteLine("SUMMARY checks=" + checks + " failures=" + failures.Count);
                Console.Error.WriteLine("FAIL " + string.Join("; ", failures.ToArray()));
                return 1;
            }
            Console.WriteLine("PASS enemy spawn position: " + checks + " checks");
            return 0;
        }
    }
}
