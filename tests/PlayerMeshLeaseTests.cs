using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// #849 offline boundary fixture. The runner inserts verbatim product fields/types and
// Capture/Read/Service/Handle/Tick plus their mesh-wire dependencies in a second file.
// No copied lease, signature, packet, reassembly, discovery, budget or End algorithm.
// Unity mesh getters copy arrays as the native API does. Assets, scene components,
// transform (translation only), clock/arrival, SDK acceptance and visual creation are
// explicit stubs: these assertions are not native gun, Steam delivery or pixel evidence.
namespace UnityEngine
{
    public partial class Object
    {
        static partial void ObserveDestroy(Object value);
        public static void Destroy(Object value) { ObserveDestroy(value); }
    }
    public class GameObject : Object { public bool activeInHierarchy = true; public int layer = 8; }
    public class Transform
    {
        public Vector3 position;
        public Vector3 TransformPoint(Vector3 value) { return position + value; }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public MeshFilter filter;
        public T GetComponent<T>() where T : class { return filter as T; }
    }
    public partial struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object value) { return value is Vector3 && this == (Vector3)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public partial struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public static Color white { get { return new Color { r = 1, g = 1, b = 1, a = 1 }; } }
        public static implicit operator Color32(Color value)
        { return new Color32((byte)(value.r * 255), (byte)(value.g * 255), (byte)(value.b * 255), (byte)(value.a * 255)); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Shader : Object { public string name = "tk2d/CutoutVertexColorTintableTilted"; }
    public class Material : Object
    {
        public Shader shader = new Shader();
        public float emission, blackBullet, emissiveColorPower;
        public bool hasBlackBullet = true, hasEmissiveColorPower = true;
        public bool HasProperty(string name)
        {
            return name == "_EmissivePower" ||
                (name == "_BlackBullet" && hasBlackBullet) ||
                (name == "_EmissiveColorPower" && hasEmissiveColorPower);
        }
        public float GetFloat(string name)
        {
            if (name == "_BlackBullet") return blackBullet;
            if (name == "_EmissiveColorPower") return emissiveColorPower;
            return emission;
        }
        public Color GetColor(string name) { return Color.white; }
    }
    public class MeshRenderer : Component
    {
        public bool enabled = true;
        public string sortingLayerName = "Player";
        public int sortingOrder;
        public Material sharedMaterial = new Material();
    }
    public class Mesh : Object
    {
        public void GetTriangles(List<int> values, int submesh) { values.Clear(); values.AddRange(indices); }
        public void GetVertices(List<Vector3> values) { values.Clear(); values.AddRange(positions); }
        public void GetUVs(int channel, List<Vector2> values) { values.Clear(); values.AddRange(texcoords); }
        public void GetColors(List<Color32> values) { values.Clear(); values.AddRange(colors); }
        public Vector3[] positions;
        public Vector2[] texcoords;
        public Color32[] colors;
        public int[] indices;
        public int subMeshCount = 1;
        public int vertexCount { get { return positions.Length; } }
        public Vector3[] vertices { get { return (Vector3[])positions.Clone(); } }
        public Vector2[] uv { get { return (Vector2[])texcoords.Clone(); } }
        public Color32[] colors32 { get { return (Color32[])colors.Clone(); } }
        public int[] triangles { get { return (int[])indices.Clone(); } }
    }
    public class MeshFilter : Component { public Mesh sharedMesh; }
    public static partial class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
}
public class tk2dSpriteCollectionData
{
    public string name = "fixture-beam-collection";
    public object[] spriteDefinitions = new object[1];
}
public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection;
    public MeshRenderer renderer = new MeshRenderer();
    public int spriteId;
    public Color color = Color.white;
}
public class tk2dTiledSprite : tk2dBaseSprite { }
public class BeamController {
#if MESH_STOCK_COMPAT
    public Gun Gun;
#endif
}
public partial class PlayerController { }
public class Projectile : Component
{
#if MESH_STOCK_COMPAT
    public Gun PossibleSourceGun;
#endif
    public PlayerController Owner;
    public tk2dBaseSprite sprite;
    public BeamController beam = new BeamController();
    public new T GetComponent<T>() where T : class { return beam as T; }
    public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
    { return new T[] { sprite as T }; }
    public void GetComponentsInChildren<T>(bool includeInactive, List<T> target) where T : class
    { target.Add(sprite as T); }
}
public class TrailController : Component { }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public static class StaticReferenceManager { public static readonly List<Projectile> AllProjectiles = new List<Projectile>(); }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
#if MESH_STOCK_COMPAT
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
#endif
        private const byte ProtocolRevision = 231;
        private const int MaxPeers = 3;
        private const float ProjectileSnapshotInterval = 0.05f;
        private bool IsClient, sessionStarted = true, fixtureLocalVitals, perfP2Patched;
        private byte mySlot = 1;
        private int manualPeer;
        private long PerfP2MeshForgets;
        private Projectile fixturePrefab;
        private bool fixtureDropFirstChunk, fixtureWouldBlockOnce;
        private readonly List<WireAttempt> attempts = new List<WireAttempt>();
        private readonly Queue<WireAttempt> outgoing = new Queue<WireAttempt>();
        private static int failures;
        private sealed class NetworkProjectile
        {
            // DTO boundary stub for fields used by the actual mesh source.
            public uint id, sequence;
            public int owner;
            public byte kind, module, variant;
            public ushort template, spriteId;
            public Vector3 position;
            public float lastPacket;
        }
        private static class PerfArms { public static bool Candidate(string name) { return false; } }
        private bool CanCreateEnemyDummies() { return true; }
        private bool LocalVitalsReady() { return fixtureLocalVitals; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static ulong PlayerShotKey(int owner, uint id) { return ((ulong)owner << 32) | id; }
        private static tk2dBaseSprite PlayerShotSprite(Projectile projectile) { return projectile == null ? null : projectile.sprite; }
        private Projectile ResolveProjectilePrefab(NetworkProjectile description, object unused) { return fixturePrefab; }
        private NetworkProjectile DescribePlayerShot(Projectile projectile) { return new NetworkProjectile { kind = 1, template = 38 }; }
        private void LogBoth(string text) { Console.WriteLine("ASSET-STUB " + text); }
        private float SampleArrivalTime() { return Time.unscaledTime; } // zero receive backlog in this fixture
        private int CountAssigned() { return 1; }
        private void ApplyPlayerMeshVisual(RemotePlayerMesh remote)
        { remote.renderer = new MeshRenderer(); } // commit observable, no native rendering
        private tk2dBaseSprite ResolvePlayerMeshSprite(PlayerMeshFrame frame) { return fixturePrefab.sprite; }
        private void SendWorldPacket(byte[] packet, int unused) { Attempt(packet); }
        private void BroadcastWorldPacket(byte[] packet) { Attempt(packet); }
        private sealed class WireAttempt
        {
            public byte[] packet;
            public float at;
            public string disposition;
        }
        private void Attempt(byte[] packet)
        {
            string disposition = "AcceptedByStub";
            if (packet[4] == 0x79 && fixtureWouldBlockOnce)
            { fixtureWouldBlockOnce = false; disposition = "WouldBlockStub"; }
            else if (packet[4] == 0x79 && fixtureDropFirstChunk && BitConverter.ToUInt16(packet, 28) == 72)
            { fixtureDropFirstChunk = false; disposition = "DroppedChunkStub"; }
            WireAttempt attempt = new WireAttempt { packet = (byte[])packet.Clone(), at = Time.unscaledTime, disposition = disposition };
            attempts.Add(attempt);
            outgoing.Enqueue(attempt);
            Console.WriteLine("ATTEMPT at=" + attempt.at.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                + " type=" + packet[4].ToString("X2") + " id=" + BitConverter.ToUInt32(packet, 8)
                + (packet[4] == 0x79 ? " seq=" + BitConverter.ToUInt32(packet, 12) + " start=" + BitConverter.ToUInt16(packet, 28) : "")
                + " disposition=" + disposition);
            // Deliberately void, like the product wrapper: no acceptance result or retry queue added.
        }
        private static void Check(bool condition, string name)
        {
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            if (!condition) failures++;
        }
        private static Mesh MakeMesh(int vertices)
        {
            Mesh mesh = new Mesh { positions = new Vector3[vertices], texcoords = new Vector2[vertices],
                colors = new Color32[vertices], indices = new int[vertices / 4 * 6] };
            int[] pattern = { 0, 3, 1, 2, 3, 0 };
            for (int i = 0; i < vertices; i++)
            {
                mesh.positions[i] = new Vector3(i / 4 * 0.125f + (i % 2 == 1 ? 0.125f : 0), i % 4 >= 2 ? 0.125f : 0, 0);
                mesh.texcoords[i] = new Vector2(i % 2, i % 4 >= 2 ? 1 : 0);
                mesh.colors[i] = new Color32(255, 255, 255, 255);
            }
            for (int i = 0; i < mesh.indices.Length; i++) mesh.indices[i] = i / 6 * 4 + pattern[i % 6];
            return mesh;
        }
        private static Projectile MakeBeam(tk2dSpriteCollectionData collection, int vertices)
        {
            MeshFilter filter = new MeshFilter { sharedMesh = MakeMesh(vertices) };
            tk2dBaseSprite sprite = new tk2dBaseSprite { Collection = collection, filter = filter,
                gameObject = filter.gameObject, transform = filter.transform };
            return new Projectile { Owner = GameManager.Instance.PrimaryPlayer, sprite = sprite,
                gameObject = filter.gameObject, transform = filter.transform };
        }
        private static EtgMultiplayerPlugin NewPair(int count, int vertices, out EtgMultiplayerPlugin receiver)
        {
            StaticReferenceManager.AllProjectiles.Clear();
            tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData();
            Projectile prefab = MakeBeam(collection, vertices);
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { fixtureLocalVitals = true, fixturePrefab = prefab };
            receiver = new EtgMultiplayerPlugin { IsClient = true, fixturePrefab = prefab };
            for (int i = 0; i < count; i++) StaticReferenceManager.AllProjectiles.Add(MakeBeam(collection, vertices));
            return sender;
        }
        private static void Deliver(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin receiver)
        {
            while (sender.outgoing.Count != 0)
            {
                WireAttempt attempt = sender.outgoing.Dequeue();
                if (attempt.disposition != "AcceptedByStub") continue;
                if (attempt.packet[4] == 0x79) Check(receiver.HandlePlayerMesh(attempt.packet), "actual receiver accepts mesh fragment");
                else receiver.HandlePlayerMeshEnds(attempt.packet);
            }
        }
        private static void Step(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin receiver, float at)
        {
            Time.unscaledTime = at;
            sender.TickPlayerMeshes(0.05f);
            Deliver(sender, receiver);
            receiver.TickPlayerMeshes(0.05f);
        }
        private static int MeshAttempts(EtgMultiplayerPlugin sender)
        { return sender.attempts.Count(a => a.packet[4] == 0x79); }
        private static bool AtomicAttempts(EtgMultiplayerPlugin sender)
        {
            foreach (IGrouping<string, WireAttempt> frame in sender.attempts.Where(a => a.packet[4] == 0x79)
                .GroupBy(a => BitConverter.ToUInt32(a.packet, 8) + ":" + BitConverter.ToUInt32(a.packet, 12)))
            {
                WireAttempt first = frame.First();
                int total = BitConverter.ToUInt16(first.packet, 26);
                if (frame.Count() != (total + 71) / 72 || frame.Any(a => a.at != first.at)
                    || frame.Select(a => BitConverter.ToUInt16(a.packet, 28)).Distinct().Count() != frame.Count()) return false;
            }
            return MeshAttempts(sender) > 0;
        }
        private static void Stable()
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(1, 80, out receiver);
            Step(sender, receiver, 1f);
            Check(sender.localPlayerMeshes.Count == 1 && receiver.teammateMeshes.Count == 1,
                "Capture registers primary-player beam and Read/Handle commit first complete frame");
            LocalPlayerMesh local = sender.localPlayerMeshes.Values.Single();
            long signature = MeshWireSignature(local.frame);
            bool stable = true, alive = true;
            for (int i = 1; i <= 28; i++)
            {
                Step(sender, receiver, 1f + i * 0.05f);
                stable &= MeshWireSignature(local.frame) == signature;
                alive &= receiver.teammateMeshes.Count == 1;
            }
            int sequences = sender.attempts.Where(a => a.packet[4] == 0x79).Select(a => BitConverter.ToUInt32(a.packet, 12)).Distinct().Count();
            Check(stable, "native-boundary mesh signature stays identical for 1400ms");
            Check(sequences >= 5 && AtomicAttempts(sender), "stable mesh emits fresh complete sequences beyond 750ms");
            Check(alive && receiver.playerMeshFramesReceived >= 5, "stable active remote never naturally retires");
        }
        private static void Recover(bool wouldBlock)
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(1, 80, out receiver);
            sender.fixtureWouldBlockOnce = wouldBlock;
            sender.fixtureDropFirstChunk = !wouldBlock;
            Step(sender, receiver, 1f);
            long signature = MeshWireSignature(sender.localPlayerMeshes.Values.Single().frame);
            uint originalSequence = BitConverter.ToUInt32(sender.attempts[0].packet, 12);
            Check(receiver.teammateMeshes.Count == 0 && receiver.pendingPlayerMeshes.Count == 1,
                "one first-frame chunk missing leaves no partial visual");
            Time.unscaledTime = 1.30f;
            receiver.TickPlayerMeshes(0.30f);
            Check(receiver.pendingPlayerMeshes.Count == 0 && receiver.pendingPlayerMeshBytes == 0,
                "incomplete first frame expires after fixed 250ms");
            Step(sender, receiver, 1.35f);
            Check(MeshWireSignature(sender.localPlayerMeshes.Values.Single().frame) == signature,
                "recovery keeps the same native-boundary mesh signature");
            Check(receiver.teammateMeshes.Count == 1 && receiver.teammateMeshes.Values.Single().frame.shot.sequence != originalSequence,
                wouldBlock ? "WouldBlock recovery publishes a fresh complete stable frame" : "dropped-chunk recovery publishes a fresh complete stable frame");
            bool alive = receiver.teammateMeshes.Count == 1;
            for (int i = 1; i <= 20; i++)
            { Step(sender, receiver, 1.35f + i * 0.05f); alive &= receiver.teammateMeshes.Count == 1; }
            Check(alive && AtomicAttempts(sender), wouldBlock ? "WouldBlock recovery remains active" : "dropped-chunk recovery remains active");
            Check(sender.attempts.Count(a => a.disposition != "AcceptedByStub") == 1,
                "exactly one simulated refusal or chunk loss, without SDK claims");
        }
        private static void ChangeAndDeferral()
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(1, 80, out receiver);
            Step(sender, receiver, 1f);
            Step(sender, receiver, 1.05f);
            Check(MeshAttempts(sender) == 2, "unchanged frame is deduplicated before refresh deadline");
            LocalPlayerMesh local = sender.localPlayerMeshes.Values.Single();
            MeshFilter filter = sender.localPlayerMeshes.Keys.Single();
            filter.transform.position = new Vector3(0.25f, 0, 0);
            Step(sender, receiver, 1.10f);
            Check(MeshAttempts(sender) == 4 && receiver.teammateMeshes.Values.Single().frame.shot.position.x == 0.25f,
                "signature change sends immediately before refresh deadline");
            Time.unscaledTime = 1.40f;
            Check(ReadLocalPlayerMesh(filter, local), "actual Read succeeds for due refresh");
            int budget = 0, before = MeshAttempts(sender);
            sender.ServiceLocalPlayerMesh(local, 100, ref budget);
            Check(MeshAttempts(sender) == before, "zero byte budget defers due frame without sending");
            sender.meshFramesStartedThisTick = MeshSendFramesPerTick;
            budget = MeshSendBytesPerTick;
            sender.ServiceLocalPlayerMesh(local, 101, ref budget);
            Check(MeshAttempts(sender) == before, "frame cap defers due frame without sending");
            sender.meshFramesStartedThisTick = 0;
            budget = MeshSendBytesPerTick;
            sender.ServiceLocalPlayerMesh(local, 102, ref budget);
            Deliver(sender, receiver);
            Check(MeshAttempts(sender) == before + 2 && receiver.teammateMeshes.Values.Single().frame.shot.sequence == 102,
                "budget-deferred stable refresh sends whole fresh frame when service resumes");
            Check(AtomicAttempts(sender), "changed and deferred frames remain atomic");
        }
        private static void BudgetAndRoundRobin()
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(3, 2048, out receiver);
            Step(sender, receiver, 1f);
            Check(sender.meshFramesStartedThisTick == 2 && receiver.teammateMeshes.Count == 2
                && sender.meshTickBytes > MeshSendBytesPerTick, "byte budget limits starts but finishes last started frame atomically");
            Step(sender, receiver, 1.05f);
            Check(receiver.teammateMeshes.Count == 3 && AtomicAttempts(sender), "round-robin services byte-budget tail on next tick");
            sender = NewPair(32, 80, out receiver);
            Step(sender, receiver, 1f);
            Check(sender.localPlayerMeshes.Count == 32 && sender.meshFramesStartedThisTick == MeshSendFramesPerTick
                && receiver.teammateMeshes.Count == 24, "24-frame cap preserves registered tail without overstarting");
            Step(sender, receiver, 1.05f);
            Check(receiver.teammateMeshes.Count == 32 && AtomicAttempts(sender), "frame-budget deferred tail receives full frames next tick");
            for (int i = 2; i <= 24; i++) Step(sender, receiver, 1f + i * 0.05f);
            Check(sender.meshTickFramesMax <= MeshSendFramesPerTick && receiver.teammateMeshes.Count == 32,
                "scheduled stable refreshes retain frame cap with sufficient service headroom");
        }
        private static void EndsAndTtl()
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(1, 80, out receiver);
            Step(sender, receiver, 1f);
            byte[][] late = sender.attempts.Select(a => (byte[])a.packet.Clone()).ToArray();
            uint id = sender.localPlayerMeshes.Values.Single().frame.shot.id;
            sender.localPlayerMeshes.Keys.Single().gameObject.activeInHierarchy = false;
            for (int i = 1; i <= 22; i++) Step(sender, receiver, 1f + i * 0.05f);
            List<WireAttempt> ends = sender.attempts.Where(a => a.packet[4] == 0x7A).ToList();
            Check(sender.localPlayerMeshes.Count == 0 && ends.Count >= 10 && ends.Last().at >= 2f
                && ends.All(a => a.at <= 2.05f) && sender.pendingPlayerMeshEnds.Count == 0,
                "End repeats for existing one-second window then stops");
            foreach (byte[] packet in late)
            {
                receiver.HandlePlayerMesh(packet);
                Array.Copy(BitConverter.GetBytes(100u), 0, packet, 12, 4);
                receiver.HandlePlayerMesh(packet);
            }
            Check(receiver.endedPlayerMeshes.Contains(PlayerShotKey(0, id)) && receiver.teammateMeshes.Count == 0
                && receiver.pendingPlayerMeshes.Count == 0, "End tombstone blocks old and newer delayed frames");
            sender = NewPair(1, 80, out receiver);
            Step(sender, receiver, 3f);
            Time.unscaledTime = 3.70f;
            receiver.TickPlayerMeshes(0.70f);
            Check(receiver.teammateMeshes.Count == 1, "complete receiver lease survives less than 750ms");
            Time.unscaledTime = 3.76f;
            receiver.TickPlayerMeshes(0.06f);
            Check(receiver.teammateMeshes.Count == 0, "complete receiver lease still expires beyond 750ms without refresh");
            byte[] first = (byte[])sender.attempts[0].packet.Clone();
            Array.Copy(BitConverter.GetBytes(99u), 0, first, 8, 4);
            Time.unscaledTime = 4f;
            receiver.HandlePlayerMesh(first);
            Time.unscaledTime = 4.20f;
            receiver.HandlePlayerMesh(first);
            Check(receiver.pendingPlayerMeshes.Count == 1 && receiver.pendingPlayerMeshes.Values.Single().pendingSince == 4f,
                "duplicate fragment does not slide pending lease");
            Time.unscaledTime = 4.26f;
            receiver.TickPlayerMeshes(0.26f);
            Check(receiver.pendingPlayerMeshes.Count == 0 && receiver.pendingPlayerMeshBytes == 0,
                "pending receiver lease remains fixed 250ms");
        }
        private static void DirtyRoundRobin(int meshCount, int vertices)
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(meshCount, vertices, out receiver);
            int cycleTicks = (meshCount + MeshSendFramesPerTick - 1) / MeshSendFramesPerTick;
            bool fresh = true, bounded = true;
            for (int tick = 0; tick < cycleTicks * 4; tick++)
            {
                foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
                    projectile.sprite.filter.sharedMesh.positions[0].x = tick * 0.03125f;
                Step(sender, receiver, 1f + tick * 0.05f);
                bounded &= sender.meshFramesStartedThisTick == MeshSendFramesPerTick
                    && sender.meshTickBytes < MeshSendBytesPerTick;
                if (tick == cycleTicks - 1)
                    Check(receiver.teammateMeshes.Count == meshCount,
                        "BEAM987 dirty round-robin covers " + meshCount + " meshes within " + cycleTicks + " ticks");
                if (tick >= cycleTicks - 1)
                    fresh &= receiver.teammateMeshes.Count == meshCount
                        && receiver.teammateMeshes.Values.All(remote =>
                            sender.playerMeshSequence - remote.frame.shot.sequence < (uint)cycleTicks);
            }
            Check(fresh, "BEAM987 dirty round-robin keeps every mesh fresh for count=" + meshCount);
            Check(bounded && AtomicAttempts(sender), "BEAM987 dirty round-robin preserves atomic frame cap for count=" + meshCount);
        }
        private static void InvalidMeshCursor()
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(33, 4, out receiver);
            sender.DiscoverLocalPlayerMeshes();
            MeshFilter[] filters = sender.localPlayerMeshes.Keys.ToArray();
            filters[0].gameObject.activeInHierarchy = false;
            filters[8].gameObject.activeInHierarchy = false;
            filters[20].gameObject.activeInHierarchy = false;
            Step(sender, receiver, 1f);
            Check(sender.meshServiceCursor == 27 && sender.localPlayerMeshes.Count == 30
                && sender.meshFramesStartedThisTick == 24,
                "BEAM987 invalid meshes advance cursor by inspected slots");
            for (int tick = 1; tick <= 3; tick++)
            {
                foreach (MeshFilter filter in filters) filter.sharedMesh.positions[0].x = tick * 0.03125f;
                Step(sender, receiver, 1f + tick * 0.05f);
            }
            Check(receiver.teammateMeshes.Count == 30 && receiver.endedPlayerMeshes.Count == 3
                && sender.meshTickFramesMax == MeshSendFramesPerTick && AtomicAttempts(sender),
                "BEAM987 invalid mesh retirement preserves delivery of remaining meshes");
            sender = NewPair(4, 2048, out receiver);
            sender.DiscoverLocalPlayerMeshes();
            filters = sender.localPlayerMeshes.Keys.ToArray();
            filters[0].gameObject.activeInHierarchy = false;
            Step(sender, receiver, 2f);
            Check(sender.meshServiceCursor == 3 && sender.meshFramesStartedThisTick == 2
                && sender.meshTickBytes > MeshSendBytesPerTick,
                "BEAM987 byte-budget cursor includes invalid inspected slot");
        }
        private static void AssertMeshChange(string name, Action<MeshFilter> initialize,
            Action<MeshFilter> change, Func<PlayerMeshFrame, bool> received)
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(1, 4, out receiver);
            MeshFilter filter = StaticReferenceManager.AllProjectiles.Single().sprite.filter;
            initialize(filter);
            Step(sender, receiver, 1f);
            change(filter);
            Step(sender, receiver, 1.05f);
            Check(MeshAttempts(sender) == 2 && receiver.playerMeshFramesReceived == 2,
                "BEAM987 " + name + " change sends before refresh");
            Check(received(receiver.teammateMeshes.Values.Single().frame),
                "BEAM987 " + name + " change reaches receiver payload");
            Step(sender, receiver, 1.10f);
            Check(MeshAttempts(sender) == 2, "BEAM987 " + name + " unchanged follow-up is deduplicated");
        }
        private static void WirePayloadChanges()
        {
            AssertMeshChange("red", filter => { }, filter => filter.sharedMesh.colors[1].r = 64,
                frame => frame.colors[1].r == 64);
            AssertMeshChange("green", filter => { }, filter => filter.sharedMesh.colors[2].g = 64,
                frame => frame.colors[2].g == 64);
            AssertMeshChange("blue", filter => { }, filter => filter.sharedMesh.colors[3].b = 64,
                frame => frame.colors[3].b == 64);
            AssertMeshChange("alpha", filter => { }, filter => filter.sharedMesh.colors[3].a = 64,
                frame => frame.colors[3].a == 64);
            AssertMeshChange("vertex-x", filter => filter.sharedMesh.positions[0].x = 0.006f,
                filter => filter.sharedMesh.positions[0].x = 0.010f, frame => frame.vertices[0].x == 1f / 64f);
            AssertMeshChange("vertex-y", filter => filter.sharedMesh.positions[0].y = 0.006f,
                filter => filter.sharedMesh.positions[0].y = 0.010f, frame => frame.vertices[0].y == 1f / 64f);
            AssertMeshChange("vertex-z", filter => filter.sharedMesh.positions[0].z = 0.006f,
                filter => filter.sharedMesh.positions[0].z = 0.010f, frame => frame.vertices[0].z == 1f / 64f);
            AssertMeshChange("negative-vertex-x", filter => filter.sharedMesh.positions[0].x = -0.006f,
                filter => filter.sharedMesh.positions[0].x = -0.010f, frame => frame.vertices[0].x == -1f / 64f);
            AssertMeshChange("negative-vertex-y", filter => filter.sharedMesh.positions[0].y = -0.006f,
                filter => filter.sharedMesh.positions[0].y = -0.010f, frame => frame.vertices[0].y == -1f / 64f);
            AssertMeshChange("negative-vertex-z", filter => filter.sharedMesh.positions[0].z = -0.006f,
                filter => filter.sharedMesh.positions[0].z = -0.010f, frame => frame.vertices[0].z == -1f / 64f);
            AssertMeshChange("uv-x", filter => filter.sharedMesh.texcoords[0].x = 0.4f / 65535f,
                filter => filter.sharedMesh.texcoords[0].x = 0.6f / 65535f, frame => frame.uv[0].x == 1f / 65535f);
            AssertMeshChange("uv-y", filter => filter.sharedMesh.texcoords[0].y = 0.4f / 65535f,
                filter => filter.sharedMesh.texcoords[0].y = 0.6f / 65535f, frame => frame.uv[0].y == 1f / 65535f);
            AssertMeshChange("position-x", filter => filter.transform.position.x = 1f / 8192f,
                filter => filter.transform.position.x = 1f / 4096f, frame => frame.shot.position.x == 1f / 4096f);
            AssertMeshChange("position-y", filter => filter.transform.position.y = 1f / 8192f,
                filter => filter.transform.position.y = 1f / 4096f, frame => frame.shot.position.y == 1f / 4096f);
            AssertMeshChange("position-z", filter => filter.transform.position.z = 1f / 8192f,
                filter => filter.transform.position.z = 1f / 4096f, frame => frame.shot.position.z == 1f / 4096f);
            AssertMeshChange("emission",
                filter => StaticReferenceManager.AllProjectiles.Single().sprite.renderer.sharedMaterial.emission = 1f / 8192f,
                filter => StaticReferenceManager.AllProjectiles.Single().sprite.renderer.sharedMaterial.emission = 1f / 4096f,
                frame => frame.emission == 1f / 4096f);
        }
        private static void EqualWireRefresh()
        {
            EtgMultiplayerPlugin receiver;
            EtgMultiplayerPlugin sender = NewPair(1, 4, out receiver);
            Mesh mesh = StaticReferenceManager.AllProjectiles.Single().sprite.filter.sharedMesh;
            mesh.positions[0] = new Vector3(0.010f, -0.010f, 0.010f);
            mesh.texcoords[0] = new Vector2(0.6f / 65535f, 0.6f / 65535f);
            Step(sender, receiver, 1f);
            mesh.positions[0] = new Vector3(0.020f, -0.020f, 0.020f);
            mesh.texcoords[0] = new Vector2(1.4f / 65535f, 1.4f / 65535f);
            Step(sender, receiver, 1.05f);
            Step(sender, receiver, 1.20f);
            Check(MeshAttempts(sender) == 1, "BEAM987 equal wire values stay deduplicated before refresh");
            Step(sender, receiver, 1.25f);
            PlayerMeshFrame frame = receiver.teammateMeshes.Values.Single().frame;
            Check(MeshAttempts(sender) == 2 && receiver.playerMeshFramesReceived == 2
                && frame.shot.sequence == sender.playerMeshSequence && frame.shot.lastPacket == 1.25f
                && frame.vertices[0] == new Vector3(1f / 64f, -1f / 64f, 1f / 64f)
                && frame.uv[0].x == 1f / 65535f && frame.uv[0].y == 1f / 65535f,
                "BEAM987 equal wire values retain 250ms lease refresh");
            Step(sender, receiver, 1.30f);
            Check(MeshAttempts(sender) == 2, "BEAM987 stable frame after refresh is deduplicated");
        }
        public static int RunBeamLeaseFixture()
        {
            failures = 0;
            Console.WriteLine("BOUNDARIES Unity/asset/arrival/SDK/visual stubs; real Capture/Read/Service/Handle/Tick slices; no Steam/native/pixels");
            Action[] tests = { Stable, delegate { Recover(false); }, delegate { Recover(true); }, ChangeAndDeferral,
                BudgetAndRoundRobin, EndsAndTtl, delegate { DirtyRoundRobin(25, 4); }, delegate { DirtyRoundRobin(49, 80); },
                delegate { DirtyRoundRobin(128, 4); }, InvalidMeshCursor, WirePayloadChanges, EqualWireRefresh };
            string[] names = { "stable", "drop", "wouldblock", "change-budget", "round-robin", "end-ttl",
                "dirty-25", "dirty-49", "dirty-128", "invalid-cursor", "wire-changes", "equal-wire-refresh" };
            for (int i = 0; i < tests.Length; i++)
            {
                int before = failures;
                tests[i]();
                Console.WriteLine("CASE " + names[i] + " failures=" + (failures - before));
            }
            Console.WriteLine("BEAM849 SUMMARY failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
    public static class PlayerMeshLeaseTests
    {
        public static int Main() { return EtgMultiplayerPlugin.RunBeamLeaseFixture(); }
    }
}
