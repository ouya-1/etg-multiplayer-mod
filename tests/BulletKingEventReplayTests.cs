using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace Dungeonator
{
    public class RoomHandler { }
    public class Dungeon { public static bool IsGenerating; public DungeonData data = new DungeonData(); }
    public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
}
public class PlayerController { public bool IsFalling; public RoomHandler CurrentRoom = new RoomHandler(); }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel, IsFoyer;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public GameManager() { Dungeon.data.rooms.Add(PrimaryPlayer.CurrentRoom); }
}

namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod postfix) { } }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters = null)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { value.destroyed = true; }
        public static bool operator ==(Object a, Object b)
        {
            if (ReferenceEquals(a, null)) return ReferenceEquals(b, null) || b.destroyed;
            if (ReferenceEquals(b, null)) return a.destroyed;
            return ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return base.Equals(other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static T[] FindObjectsOfType<T>() { return new T[0]; }
        public static GameObject Instantiate(GameObject prefab)
        {
            var actor = new AIActor { ParentRoom = GameManager.Instance.PrimaryPlayer.CurrentRoom };
            var go = actor.gameObject;
            go.actor = actor;
            if (prefab.toadie != null) go.toadie = new BulletKingToadieController { gameObject = go, ShouldCry = true };
            return go;
        }
    }

    public class GameObject : Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public string name;
        public bool activeSelf = true;
        public BulletKingToadieController toadie;
        public AIActor actor;
        public Transform transform = new Transform();
        private Component replica;
        public T AddComponent<T>() where T : Component, new() { var value = new T { gameObject = this }; replica = value; return value; }
        public T GetComponent<T>() where T : Component { return actor as T ?? toadie as T ?? replica as T; }
        public T GetComponentInChildren<T>(bool includeInactive) where T : Component { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        { return toadie is T ? new T[] { toadie as T } : new T[0]; }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> destination) where T : Component
        { destination.Clear(); if (toadie is T) destination.Add(toadie as T); }
        public int GetInstanceID() { return id; }
        public void SetActive(bool active) { activeSelf = active; }
        public static GameObject Find(string name) { return null; }
    }

    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public bool enabled = true;
        public T GetComponent<T>() where T : Component { return gameObject.toadie as T ?? gameObject.actor as T; }
    }

    public class MonoBehaviour : Component { }
    public class Collider : Component { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static readonly Vector3 zero;
    }
    public class Transform { public Vector3 position; public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; } }
    public class Renderer { public bool enabled; }
    public class WaitForSeconds { public float delay; public WaitForSeconds(float delay) { this.delay = delay; } }
    public struct Color { public float r, g, b, a; }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static readonly Vector2 zero;
        public Vector2 normalized
        {
            get
            {
                float length = (float)Math.Sqrt(x * x + y * y);
                return length > 1e-5f ? new Vector2(x / length, y / length) : zero;
            }
        }
    }
}

public class tk2dBaseSprite : MonoBehaviour { public Renderer renderer = new Renderer(); public bool depthUsesTrimmedBounds; public float HeightOffGround; }
public class NetworkEnemyReplica : MonoBehaviour { public ushort wireId; }
public class PlayParticleSystemDuringBossIntro : MonoBehaviour { }
public class tk2dSpriteAttachPoint : MonoBehaviour { }
public class PowderSkullParticleController : MonoBehaviour { }
public class AIActorDummy : AIActor { public GameObject realPrefab; }
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimator : Component { public tk2dBaseSprite sprite = new tk2dBaseSprite(); }
public class AIAnimator : Component
{
    public AIAnimator ChildAnimator;
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
}
public class AIActor : MonoBehaviour
{
    public bool IsMimicEnemy;
    public bool forceUsesTrimmedBounds, IsTransmogrified;
    public RoomHandler ParentRoom;
    public AIAnimator aiAnimator;
    public tk2dSpriteAnimator spriteAnimator;
    public tk2dBaseSprite sprite;
}
public class AdditionalBraveLight : MonoBehaviour
{
    public Color LightColor;
    public float LightIntensity, LightRadius;
}
public static class BraveTime { public static float DeltaTime; }
public class BulletKingDeathController : Component { }
public class BulletKingToadieController : MonoBehaviour
{
    public bool ShouldCry;
    public tk2dSpriteAnimator scepterAnimator = new tk2dSpriteAnimator();
    public int scepterDrops, hatLosses;
    public Vector2? hatDirection;
    public string calls = "";
    private void DropScepter() { scepterDrops++; calls += "D"; }
    private void LoseHat(Vector2? direction) { hatLosses++; hatDirection = direction; calls += "H"; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true, hosting = false;
        private int hostFloorCounter = 0;
        private sealed class EnemyState
        {
            public AIActor actor; public ushort wireId; public string guid; public int floor;
            public Vector3 net, prev, publishedPosition; public uint sampleSeq, positionSeq;
            public bool hasSampleSeq, hasPositionSeq, hasPublishedPosition, hittable, visible;
            public float positionReceivedAt, createdAt, bodyHeight; public NetworkEnemyReplica replica;
            public float lastPoseAt;
            public bool clientTerminal;
            public History history = new History();
        }
        private sealed class History { public void Add(float x, float y, float time, uint seq) { } }
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly List<MonoBehaviour> enemySpawnBehaviours = new List<MonoBehaviour>();
        private readonly List<Collider> enemySpawnColliders = new List<Collider>();
        private bool corpseShadersPrewarmed;
        private readonly Dictionary<int, object> pendingDeathDescriptors = new Dictionary<int, object>();
        private sealed class PendingDeathVisual { public EnemyState state; }
        private readonly Queue<PendingDeathVisual> pendingEnemyDeathVisuals = new Queue<PendingDeathVisual>();
        private static AIActor FindEnemyDummyRealBody(AIActorDummy dummy) { return dummy.realPrefab.GetComponent<AIActor>(); }
        private void ApplyEnemyTerminal(EnemyState state, long started) { state.clientTerminal = true; }
        private void NoteClientRoomClearBirth(int id, AIActor actor, Vector3 position) { }
        private void RemoveClientMimicChestAt(AIActor actor, int wireId = -1) { }
        private void ClearEnemyDummiesRoomCache() { enemyDummiesFrame = -1; }
        private uint enemySnapBatchSeq;
        private uint NextEnemySnapSeq() { return ++enemySnapBatchSeq; }
        private int myFloor, spawnReceiveDiag, replicaSpawnDiag, replicaDummyPrefabsResolved, replicaBodiesActivated, replicaSpawnLogs, replicaStrictOffCount;
        private bool spawningDummy, replicaStrictOff, pendingStartSeen;
        private float followLoadTimer = -1, enemySpawnToReadyMs, enemySpawnToReadyMaxMs;
        private readonly HashSet<int> pendingTransmogrifiedIds = new HashSet<int>(), missingEnemyIds = new HashSet<int>();
        private sealed class PendingEnemyPose { public float receivedAt; }
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private static AIActor ResolveEnemyResourcePrefab(string guid)
        {
            var actor = new AIActor(); actor.gameObject.actor = actor;
            if (BulletKingToadieWire.IsRegisteredGuid(guid)) actor.gameObject.toadie = new BulletKingToadieController();
            return actor;
        }
        private static string EnemyResourceIdentity(AIActor actor) { throw new NotSupportedException(); }
        private void AddCatalogGuid(string guid) { }
        private void ApplyEnemySpawnDefinitionPosition(EnemyState state, Vector3 position, uint seq) { }
        private void ProfileSpawn() { }
        private void PerfEnemyReplicaSpawn() { }
        private void ApplyPendingEnemyStatus(int id, AIActor actor) { }
        private void ApplyPendingEnemyHealth(int id, AIActor actor) { }
        private void ApplyPendingEnemyChildAnim(int id, AIActor actor) { }
        private void ApplyPendingEnemyChildAnimation(int id, AIActor actor) { }
        private void ApplyPendingLichCosmics() { }
        private bool ApplyPendingEnemyPoseAfterSpawn(int id, EnemyState state, GameObject go) { return false; }
        private void ApplyEnemyVisibility(EnemyState state) { }
        private void ConfigureEnemyHitCollider(EnemyState state) { }
        private void RestoreReplicaNativeVisuals(EnemyState state) { }
        private void RestoreReplicaGlitchBeholsterVisuals(EnemyState state) { }
        private void ScheduleReplicaBodyParts(AIActor actor) { }
        private void LogDummyStructure(GameObject go, int id, string guid) { }
        private sealed class BossChildren { public readonly Dictionary<int, BossChildView> parts = new Dictionary<int, BossChildView>(); }
        private sealed class BossChildView
        {
            public tk2dBaseSprite source, sprite, outlineOwner = null;
            public tk2dSprite[] outlines = null;
            public tk2dBaseSprite[] replicaOutlineChildren = null;
            public UnityEngine.Object material;
        }

        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
        private readonly Dictionary<int, object> bossChildrenFrames = new Dictionary<int, object>();
        private readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        private readonly List<IEnumerator> scheduled = new List<IEnumerator>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) scheduled.Add(routine); }
        private void StopCoroutine(IEnumerator routine) { scheduled.Remove(routine); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void LogBoth(string message) { }
        private int EnemyIdOfInstance(int token) { return -1; }
        private void DropBossActorVisual(int id) { }
        private void ObserveOldKingRetireEntry(int token) { }
        private void ObserveOldKingRetired(int token, RetiringVisualReason reason) { }
        private void ReleaseNativeCorpses(string reason) { }

        private BulletKingToadieController AddToadie(ushort id)
        {
            var actor = new AIActor();
            var toadie = new BulletKingToadieController { gameObject = actor.gameObject };
            actor.gameObject.actor = actor;
            actor.gameObject.toadie = toadie;
            enemyStates.Add(id, new EnemyState { actor = actor, wireId = id, guid = BulletKingToadieWire.ToadieGuid });
            return toadie;
        }

        public static int CheckBulletKingCaptureAndRetirement()
        {
            var failures = new List<string>();
            var host = Instance = new EtgMultiplayerPlugin { hosting = true, IsClient = false };
            var client = new EtgMultiplayerPlugin();
            Vector2?[] velocities = { new Vector2(12, 3), new Vector2(-3, 12), Vector2.zero, null };
            short[] dx = { 970, -243, 0, 0 }, dy = { 243, 970, 0, 0 };
            for (ushort i = 0; i < velocities.Length; i++)
            {
                var source = host.AddToadie(i);
                var replica = client.AddToadie(i);
                host.sent.Clear();
                ToadieDropScepterPostfix(source);
                ToadieLoseHatPostfix(source, new object[] { velocities[i] });
                foreach (byte[] packet in host.sent) client.HandleBulletKingToadieEvents(packet);
                if (replica.scepterDrops != 1 || replica.hatLosses != 1 || host.sent.Count != 2)
                    failures.Add("capture/replay did not deliver one drop and one hat, case " + i);
                BulletKingToadieWire.Batch decoded;
                if (host.sent.Count != 2) continue;
                if (!BulletKingToadieWire.TryRead(host.sent[1], ProtocolRevision, out decoded))
                {
                    failures.Add("captured hat packet could not be decoded, case " + i);
                    continue;
                }
                var hat = decoded.Records[0];
                if (hat.DirectionX != dx[i] || hat.DirectionY != dy[i]
                    || BulletKingToadieWire.HasDirection(hat.Flags) != velocities[i].HasValue)
                    failures.Add("hat case " + i + " wire=(" + hat.DirectionX + "," + hat.DirectionY + "), flags=" + hat.Flags);
                var replay = replica.hatDirection;
                if (replay.HasValue != velocities[i].HasValue || (replay.HasValue &&
                    (replay.Value.x != dx[i] / 1000f || replay.Value.y != dy[i] / 1000f)))
                    failures.Add("LoseHat argument differs from native bearing/nullable fallback, case " + i);
            }
            // Three normal deliveries before body creation, through both real admission gates.
            foreach (bool quota in new[] { false, true })
            {
                host = Instance = new EtgMultiplayerPlugin { hosting = true, IsClient = false };
                var late = new EtgMultiplayerPlugin();
                GameManager.Instance = new GameManager();
                var source = host.AddToadie(0);
                byte[] birth = host.BuildEnemyDefinition(0, host.enemyStates[0]);
                Time.unscaledTime = 0;
                late.workGovernor.BeginFrame(0);
                if (quota) late.workGovernor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);
                else GameManager.Instance.PrimaryPlayer.IsFalling = true;
                late.ReceiveForTest(birth);
                if (!late.pendingEnemySpawns.ContainsKey(0) || late.enemyStates.ContainsKey(0))
                    throw new Exception("Fixture did not reach queued birth, quota=" + quota);
                ToadieDropScepterPostfix(source);
                ToadieLoseHatPostfix(source, new object[] { new Vector2(-3, 12) });
                for (int pass = 0; pass < BulletKingToadieWire.ResendCount; pass++)
                {
                    if (pass > 0)
                    {
                        float delay = ((WaitForSeconds)host.scheduled[0].Current).delay;
                        late.workGovernor.EndFrame(Time.unscaledTime * 1000, delay * 1000);
                        Time.unscaledTime += delay;
                        Time.frameCount++;
                        late.workGovernor.BeginFrame(Time.unscaledTime * 1000);
                        if (quota) late.workGovernor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);
                        foreach (var sender in host.scheduled) sender.MoveNext();
                    }
                    if (host.sent.Count != 2) throw new Exception("Expected one real resend of each action");
                    foreach (var packet in host.sent) late.ReceiveForTest(packet);
                    host.sent.Clear();
                    late.DrainForTest();
                }
                // The king can die in the same room before materialization. A second, already-live
                // ShouldCry toadie proves the cry path runs but cannot cover the queued one (or a hat).
                var control = late.AddToadie(9);
                control.ShouldCry = true;
                var king = new AIActor();
                var room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                king.ParentRoom = control.gameObject.actor.ParentRoom = room;
                late.PrepareBulletKingNativeDeathShow(king, new BulletKingDeathController(), null);
                if (control.calls != "D" || late.enemyStates.ContainsKey(0)) throw new Exception("Cry control or deferral failed");
                GameManager.Instance.PrimaryPlayer.IsFalling = false;
                late.workGovernor.EndFrame(Time.unscaledTime * 1000, 100);
                Time.unscaledTime += .016f;
                Time.frameCount++;
                late.workGovernor.BeginFrame(Time.unscaledTime * 1000);
                late.DrainForTest();
                var replica = late.enemyStates[0].actor.gameObject.toadie;
                if (late.pendingEnemySpawns.ContainsKey(0) || replica.enabled) throw new Exception("Body not materialized/disabled by spawn handler");
                if (replica.calls != "DH" || !replica.hatDirection.HasValue || replica.hatDirection.Value.x != -.243f || replica.hatDirection.Value.y != .970f)
                    failures.Add("queued-toadie gate=" + (quota ? "quota" : "falling") + " calls='" + replica.calls + "' hat=" + (replica.hatDirection.HasValue ? "present" : "null"));
            }
            // Same-floor boundaries. A later birth is not evidence that an unknown id owned a 0xCE.
            foreach (string scenario in new[] { "unknown", "other", "tombstone", "reset", "expiry", "cap", "new-prefab", "refresh", "reverse" })
            {
                var late = new EtgMultiplayerPlugin();
                GameManager.Instance.PrimaryPlayer.IsFalling = true;
                Time.unscaledTime = 0;
                host = Instance = new EtgMultiplayerPlugin { hosting = true, IsClient = false };
                var source = host.AddToadie(0);
                var birthState = new EnemyState { guid = scenario == "other" ? "other" : BulletKingToadieWire.ToadieGuid };
                if (scenario != "unknown") late.ReceiveForTest(host.BuildEnemyDefinition(0, birthState));
                if (scenario == "tombstone") late.BuryEnemyId(0);
                if (scenario != "reverse") ToadieDropScepterPostfix(source);
                ToadieLoseHatPostfix(source, new object[] { null });
                if (scenario == "reverse") ToadieDropScepterPostfix(source);
                foreach (var packet in host.sent) late.ReceiveForTest(packet);
                if (scenario == "reset")
                {
                    late.pendingEnemySpawns.Clear(); late.pendingEnemySpawnAt.Clear(); late.ResetBulletKingToadieState(); late.myFloor++;
                    late.ReceiveForTest(host.BuildEnemyDefinition(0, birthState));
                }
                if (scenario == "expiry" || scenario == "cap")
                {
                    Time.unscaledTime = scenario == "expiry" ? 16 : 1;
                    if (scenario == "cap")
                        for (int id = 1; id <= MaxPendingEnemySpawns; id++) late.ReceiveForTest(host.BuildEnemyDefinition(id, new EnemyState { guid = "other" }));
                    late.MaintainEnemyCaches();
                    if (late.pendingEnemySpawns.ContainsKey(0)) throw new Exception("Control did not retire expired/oldest birth");
                }
                // Refresh the position with a newer definition. Changing prefab must not transfer effects.
                birthState.guid = scenario == "new-prefab" ? BulletKingToadieWire.AngryToadieGuid : BulletKingToadieWire.ToadieGuid;
                birthState.sampleSeq++;
                GameManager.Instance.PrimaryPlayer.IsFalling = false;
                Time.frameCount++;
                late.workGovernor.BeginFrame(0);
                if (scenario == "cap") Time.unscaledTime += 2f;
                late.ReceiveForTest(host.BuildEnemyDefinition(0, birthState));
                if (scenario == "cap")
                {
                    Time.unscaledTime += PendingEnemyPoseSeconds - 0.5f;
                    late.MaintainEnemyCaches();
                }
                late.DrainForTest();
                if (scenario == "tombstone")
                {
                    if (late.enemyStates.ContainsKey(0)) failures.Add("buried deferred birth materialized");
                    continue;
                }
                var replica = late.enemyStates[0].actor.gameObject.toadie;
                string expected = scenario == "reverse" ? "HD" : scenario == "refresh" ? "DH" : "";
                if (replica.calls != expected || replica.hatDirection.HasValue)
                    failures.Add("queued-toadie " + scenario + " expected='" + expected + "' calls='" + replica.calls + "'");
                if (expected != "")
                {
                    foreach (var duplicate in host.sent) late.ReceiveForTest(duplicate);
                    if (replica.calls != expected) failures.Add("post-birth re-delivery repeated an action: " + scenario);
                }
            }
            Instance = null;

            // Start at the prepared takeover and the plugin-owned watchdog, not a fabricated map entry.
            foreach (bool interrupt in new[] { false, true })
            {
                var king = new AIActor { aiAnimator = new AIAnimator() };
                int token = king.gameObject.GetInstanceID();
                if (client.PrepareBulletKingNativeDeathShow(king, new Component(), null))
                    failures.Add("unrelated controller took over the king show");
                if (!client.PrepareBulletKingNativeDeathShow(king, new BulletKingDeathController(), null)
                    || client.bulletKingNativeShows[token].rootAnimator != king.aiAnimator)
                    failures.Add("king animator not held before retirement");
                client.retiringVisuals.Begin(token, Time.unscaledTime);
                var playback = new EnemyDeathPlayback { body = king.gameObject, routine = client.WatchBossDeathShow(king, token) };
                client.activeEnemyDeaths.Add(token, playback);
                BraveTime.DeltaTime = 0f;
                client.StartCoroutine(playback.routine);
                if (!client.scheduled.Contains(playback.routine)) failures.Add("watchdog did not suspend");
                if (interrupt) client.ClearDeathFx();
                else
                {
                    // Unity's destroyed object compares equal to null on the watchdog's next frame.
                    UnityEngine.Object.Destroy(king.gameObject);
                    if (playback.routine.MoveNext()) failures.Add("completed show kept its watchdog");
                    client.scheduled.Remove(playback.routine);
                }
                if (client.scheduled.Count != 0 || client.activeEnemyDeaths.Count != 0 || !playback.body.destroyed
                    || client.retiringVisuals.Count(interrupt ? RetiringVisualReason.Reset : RetiringVisualReason.ClipDone) != 1)
                    failures.Add("watchdog/body/ledger not retired, interrupt=" + interrupt);
                if (client.bulletKingNativeShows.Count != 0)
                    failures.Add("BulletKingNativeShows still holds " + client.bulletKingNativeShows.Count
                        + " record after retirement, interrupt=" + interrupt);
                if (client.bulletKingShowResults != 1) failures.Add("unexpected number of normal show results");
            }
            foreach (string failure in failures) Console.WriteLine("FAIL " + failure);
            if (failures.Count == 0)
            {
                Console.WriteLine("PASS Bullet King: capture -> 0xCE -> LoseHat argument (two diagonals, zero, null) and scepter; ClipDone and interrupted clear");
                Console.WriteLine("PASS queued-toadie: falling/quota -> DH once, directional hat; refresh/reverse, unknown id, other prefab, tombstone, reset, expiry and cap");
            }
            return failures.Count == 0 ? 0 : 1;
        }

        public static void CheckBulletKingZeroIdReplay()
        {
            var failures = new List<string>();
            var client = new EtgMultiplayerPlugin();
            var actor = new AIActor();
            var toadie = new BulletKingToadieController();
            actor.gameObject.toadie = toadie;
            var state = new EnemyState { actor = actor, wireId = 0, guid = BulletKingToadieWire.ToadieGuid };
            client.enemyStates.Add(0, state);
            var batch = new BulletKingToadieWire.Batch { Records = new[] {
                new BulletKingToadieWire.Record { Id = 0, Kind = BulletKingToadieWire.ScepterDrop, Sequence = 1 },
                new BulletKingToadieWire.Record { Id = 0, Kind = BulletKingToadieWire.HatLoss, Sequence = 2,
                    Flags = BulletKingToadieWire.FlagHasDirection, DirectionX = 600, DirectionY = -800 }
            } };
            byte[] packet = BulletKingToadieWire.Encode(batch, ProtocolRevision);
            client.BuryEnemyId(0);
            client.HandleBulletKingToadieEvents(packet);
            if (toadie.scepterDrops != 0 || toadie.hatLosses != 0) failures.Add("tombstoned zero ID replays");
            client.exactDeadEnemyIds.Clear(); client.removedEnemyIds.Clear();
            client.HandleBulletKingToadieEvents(packet);
            if (toadie.scepterDrops != 1 || toadie.hatLosses != 1 || !toadie.hatDirection.HasValue
                || toadie.hatDirection.Value.x != .6f || toadie.hatDirection.Value.y != -.8f)
                failures.Add("zero ID drop and directional hat calls not replayed");
            if (!toadie.scepterAnimator.enabled || !toadie.scepterAnimator.sprite.renderer.enabled)
                failures.Add("zero ID scepter not enabled");
            client.HandleBulletKingToadieEvents(packet);
            if (toadie.scepterDrops > 1 || toadie.hatLosses > 1) failures.Add("zero ID replays a duplicate");

            var king = new AIActor();
            var unrelatedKing = new AIActor { aiAnimator = new AIAnimator { ChildAnimator = new AIAnimator() } };
            var controller = new BulletKingDeathController();
            var part = new BossChildView { source = new tk2dBaseSprite(), sprite = new tk2dBaseSprite(),
                material = new UnityEngine.Object() };
            var children = new BossChildren();
            children.parts.Add(1, part);
            client.bossChildren.Add(0, children);
            client.bossChildrenFrames.Add(0, new object());
            if (!client.PrepareBulletKingNativeDeathShow(unrelatedKing, controller, null)
                || !unrelatedKing.aiAnimator.ChildAnimator.enabled
                || !client.bossChildren.ContainsKey(0) || !client.bossChildrenFrames.ContainsKey(0)
                || part.source.renderer.enabled || part.sprite.gameObject.destroyed || part.material.destroyed)
                failures.Add("missing state changes the unrelated zero ID child lease or skips local preparation");
            if (!client.PrepareBulletKingNativeDeathShow(king, controller, new EnemyState { actor = king, wireId = 0 })
                || client.bossChildren.ContainsKey(0) || client.bossChildrenFrames.ContainsKey(0)
                || !part.source.renderer.enabled || !part.sprite.gameObject.destroyed || !part.material.destroyed)
                failures.Add("present zero ID child lease not restored and retired");

            if (failures.Count != 0) throw new Exception(string.Join("; ", failures));
            Console.WriteLine("PASS bulletking zero ID replay: tombstone, drop, directional hat, dedupe, absent and present state");
        }
    }
}
