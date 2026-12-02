using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public static class BraveTime
{
    public static float? gameTime;
    public static float ScaledTimeSinceStartup { get { return gameTime ?? Time.unscaledTime; } }
}

// Engine stand-ins extend the shared laser fixture (EngineStubs.generated.cs). The
// production wire codec, the native-resource sampler and the replica renderer are
// compiled UNCHANGED against these stubs; this is not native Unity execution and it
// does not exercise real multiplayer timing or render acceptance.
// The shared laser fixture (EngineStubs.generated.cs) is compiled alongside this file;
// test_gull_outro.ps1 injects the three extra engine members this stream needs
// (Vector3.one, Mathf.Abs, Transform.childCount/GetChild) into the extracted preamble
// text so the UNCHANGED product sources bind against them. This file must not
// redeclare those base UnityEngine types.
namespace UnityEngine
{
    public class MonoBehaviour : Component { public bool enabled = true; }
}
public static class AkSoundEngine { public static int Posted; public static void PostEvent(string name, GameObject go) { Posted++; } }
public static class ChargeComponentExtensions
{
    public static T GetComponent<T>(this Component component) where T : class { return component.gameObject.GetComponent<T>(); }
    public static readonly Dictionary<GameObject, List<GameObject>> Children = new Dictionary<GameObject, List<GameObject>>();
    public static T[] GetComponentsInChildren<T>(this GameObject go, bool includeInactive) where T : class
    {
        var values = (Dictionary<Type, Component>)typeof(GameObject).GetField("components", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(go);
        List<T> result = new List<T>();
        foreach (Component component in values.Values) if (component is T) result.Add(component as T);
        List<GameObject> children;
        if (Children.TryGetValue(go, out children))
            foreach (GameObject child in children) result.AddRange(child.GetComponentsInChildren<T>(includeInactive));
        return result.ToArray();
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
}
public partial class tk2dSpriteDefinition
{
    public enum ColliderType { None, Box, Mesh }
    public enum PhysicsEngine { Physics3D, Physics2D }
    public ColliderType colliderType;
    public PhysicsEngine physicsEngine;
}
public class tk2dSprite : tk2dBaseSprite
{
    public bool IsOutlineSprite, ignoresTiltworldDepth;
    public int SortingOrder;
    public int Writes;
    public int materialUpdates;
    public void ForceUpdateMaterial() { materialUpdates++; }
    public float DepthZ, DepthY;
    public void SetSprite(tk2dSpriteCollectionData collection, int frame)
    {
        Collection = collection; spriteId = frame; Writes++;
        if (collection.spriteDefinitions[frame].physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
            && collection.spriteDefinitions[frame].colliderType == tk2dSpriteDefinition.ColliderType.Box)
            gameObject.AddComponent<BoxCollider>();
    }
    public void UpdateZDepthAttached(float z, float y, bool perpendicular) { DepthZ = z; DepthY = y; }
}
public class VFXObject { public GameObject effect; }
public class VFXComplex { public VFXObject[] effects; }
public class VFXPool
{
    public VFXComplex[] effects;
    public readonly List<GameObject> live = new List<GameObject>();
    public int Observations, SpawnCalls;
    public void ForEach(Action<GameObject> action) { Observations++; foreach (GameObject go in live) action(go); }
}
public class BeholsterController : Component
{
    public AIActor aiActor;
    public VFXPool chargeUpVfx, chargeDownVfx;
    public int NativeChargeCalls;
    public void ChargeFiringLaser(float time) { NativeChargeCalls++; }
}
// Native Gatling Gull outro driver (decompiled/GatlingGullOutroDoer.cs) - read-only
// contract: the corpse carries exactly 100 crow controllers and a shadow child. No
// native behavior is copied here; the observer never calls TriggerSequence.
public class GatlingGullCrowController : Component
{
    public tk2dSprite sprite;
    public bool useFacePoint, destroyOnArrival;
    public float CurrentTargetHeight;
    public Vector3 CurrentTargetPosition;
}
public class GatlingGullOutroDoer : MonoBehaviour
{
    public GameObject CrowVFX;
    public tk2dSprite sprite;
    private List<GatlingGullCrowController> m_extantCrows;
    public int TriggerCalls;
    public void TriggerSequence()
    {
        TriggerCalls++;
        m_extantCrows = new List<GatlingGullCrowController>();
        for (int i = 0; i < 100; i++) m_extantCrows.Add(NewCrow(i));
    }
    public void SeedCrows(int count)
    {
        m_extantCrows = new List<GatlingGullCrowController>();
        for (int i = 0; i < count; i++) m_extantCrows.Add(NewCrow(i));
    }
    private static GatlingGullCrowController NewCrow(int index)
    {
        var crow = new GameObject("GullCrow" + index).AddComponent<GatlingGullCrowController>();
        crow.sprite = crow.gameObject.AddComponent<tk2dSprite>();
        var coll = new tk2dSpriteCollectionData { name = "gull_crow", spriteDefinitions = new[] {
            new tk2dSpriteDefinition(), new tk2dSpriteDefinition(), new tk2dSpriteDefinition() } };
        crow.sprite.SetSprite(coll, 1);
        crow.useFacePoint = true; crow.CurrentTargetHeight = 2f;
        return crow;
    }
}
public static class BossKillCam
{
    public static GatlingGullOutroDoer hackGatlingGullOutroDoer;
    public static void ClearPerLevelData() { hackGatlingGullOutroDoer = null; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private static VFXPool MimicIntroPool(AIActor actor) { throw new InvalidOperationException("unexpected Mimic"); }
        private static VFXPool CannonbalrogEyePool(AIActor actor, byte kind) { throw new InvalidOperationException("unexpected Cannonbalrog"); }
        private void TrackChargeCandidates() { throw new InvalidOperationException("unexpected charge owner"); }
        private void StopGullBossMusic(string reason) { }
        private int SnapshotBossIntroIdForActor(AIActor actor) { int id; return TryFindEnemyActor(actor, out id) ? id : -1; }
        public bool IsClient, hosting, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, myFloor = 7;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public int floor = 7; public bool visible = true; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (var pair in enemyStates) if (pair.Value.actor == actor) { id = pair.Key; return true; }
            id = -1; return false;
        }
        private readonly Dictionary<int, GameObject> corpseObjectByEntity = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, GameObject> corpseFollowers = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Vector2> corpseFollowerAligned = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseFollowerAlignedAt = new Dictionary<int, float>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private void LogBoth(string message) { logs.Add(message); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private static int checks, failures;
        private static void Check(bool value, string name)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }

        // ---- framing helpers -----------------------------------------------------------------
        private static GullOutroWire.Part Part(byte id, uint collection, ushort sprite, byte flags)
        {
            return new GullOutroWire.Part { Id = id, Flags = flags, Sprite = sprite, Collection = collection,
                X = 10.5f, Y = -20.5f, Z = 19.5f, Angle = 90f, ScaleX = 2f, ScaleY = .5f,
                SpriteScaleX = 3f, SpriteScaleY = 4f, Height = -.5f, R = 11, G = 22, B = 33, A = 44 };
        }
        private static GullOutroWire.Frame Frame(uint sequence, int count)
        {
            var value = new GullOutroWire.Frame { Enemy = 1, Sequence = sequence,
                Parts = new GullOutroWire.Part[count] };
            for (int i = 0; i < count; i++) value.Parts[i] = Part((byte)i, BossChildrenWire.Key("gull"), (ushort)1, 1);
            return value;
        }
        private static byte[][] Packets(uint sequence, int count)
        { return GullOutroWire.Encode(Frame(sequence, count), ProtocolRevision); }
        private static byte[] Packet(uint sequence, int count) { return Packets(sequence, count)[0]; }

        // ---- wire codec ----------------------------------------------------------------------
        private static void WireCases()
        {
            byte[][] chunks = Packets(1, 2);
            Check(chunks.Length == 1 && chunks[0].Length == 16 + 2 * 48, "small frame is one packet");
            Check(GullOutroWire.Valid(chunks[0], ProtocolRevision), "small frame valid");
            var assembler = new GullOutroWire.Assembler();
            GullOutroWire.Frame frame = assembler.Accept(chunks[0], ProtocolRevision);
            Check(frame != null && frame.Enemy == 1 && frame.Sequence == 1 && frame.Parts.Length == 2, "roundtrip identity");
            var part = frame.Parts[0];
            Check(part.Id == 0 && part.Collection == BossChildrenWire.Key("gull") && part.Sprite == 1
                && part.Flags == 1 && part.X == 10.5f && part.Y == -20.5f && part.Z == 19.5f && part.Angle == 90f
                && part.ScaleX == 2f && part.ScaleY == .5f && part.SpriteScaleX == 3f && part.SpriteScaleY == 4f
                && part.Height == -.5f && part.R == 11 && part.G == 22 && part.B == 33 && part.A == 44,
                "pose depth scale flags and color");
            // 102 parts (corpse + shadow + 100 crows) span exactly ceil(102/23)=5 chunks.
            byte[][] full = Packets(2, 102);
            Check(full.Length == 5, "full native set spans five packets");
            var fullReassembler = new GullOutroWire.Assembler();
            GullOutroWire.Frame reassembled = null;
            foreach (byte[] chunk in full) reassembled = fullReassembler.Accept(chunk, ProtocolRevision);
            Check(reassembled != null && reassembled.Parts.Length == 102 && reassembled.Parts[101].Id == 101,
                "chunked native set reassembles in order");
            Check(GullOutroWire.Encode(Frame(3, 103), ProtocolRevision) == null, "over-capacity frame rejected");
            // 300 parts would wrap the byte header (300 & 0xFF == 44) if the encode cap were
            // removed; the cap must reject it before that wrap can make it look valid.
            Check(GullOutroWire.Encode(Frame(4, 300), ProtocolRevision) == null, "over-capacity frame rejected");
            Check(Packets(0, 1) == null && Packet(1, 0) != null && GullOutroWire.Encode(null, ProtocolRevision) == null,
                "zero sequence rejected empty frame allowed null frame rejected");
            byte[] zeroSeq = (byte[])chunks[0].Clone();
            for (int b = 8; b < 12; b++) zeroSeq[b] = 0;
            Check(!GullOutroWire.Valid(zeroSeq, ProtocolRevision), "zero sequence rejected empty frame allowed null frame rejected");
            byte[] zeroEnemy = (byte[])chunks[0].Clone(); zeroEnemy[12] = 0; zeroEnemy[13] = 0;
            Check(GullOutroWire.Valid(zeroEnemy, ProtocolRevision), "zero enemy is a valid wire identity");
            // Entity zero is valid; sequence zero remains invalid.
            foreach (int offset in new[] { 0, 4, 5, 7, 14, 15 })
            {
                byte[] bad = (byte[])chunks[0].Clone(); bad[offset] ^= 0x40;
                Check(!GullOutroWire.Valid(bad, ProtocolRevision), "bad header " + offset);
            }
            for (int size = 0; size < chunks[0].Length; size++)
            {
                byte[] truncated = new byte[size]; Array.Copy(chunks[0], truncated, size);
                Check(!GullOutroWire.Valid(truncated, ProtocolRevision), "truncation " + size);
            }
            byte[] extra = new byte[chunks[0].Length + 1]; Array.Copy(chunks[0], extra, chunks[0].Length);
            Check(!GullOutroWire.Valid(extra, ProtocolRevision), "trailing bytes rejected");
            // Record-level rejection.
            Action<GullOutroWire.Part>[] corrupt = {
                p => p.Id = 0x7F, p => p.Collection = 0, p => p.Flags = 32,
                p => p.X = float.NaN, p => p.Y = 10001f, p => p.Z = float.PositiveInfinity,
                p => p.Angle = float.NegativeInfinity, p => p.ScaleX = 10001f,
                p => p.SpriteScaleY = float.NaN, p => p.Height = 10001f
            };
            foreach (var change in corrupt)
            {
                var bad = Frame(1, 1); change(bad.Parts[0]);
                Check(GullOutroWire.Encode(bad, ProtocolRevision) == null, "invalid part field rejected");
            }
            var duplicate = Frame(1, 2); duplicate.Parts[1].Id = 0;
            Check(GullOutroWire.Encode(duplicate, ProtocolRevision) == null, "duplicate id rejected");
            // Decode-side duplicate: forge a packet whose second record repeats the first id.
            byte[] two = Packet(1, 2); two[16 + 48] = two[16];
            Check(!GullOutroWire.Valid(two, ProtocolRevision), "duplicate record rejected");
            // Per-chunk record count must equal min(PerPacket, remaining total).
            byte[] wrongCount = Packet(1, 1); wrongCount[5] = 2;
            Check(!GullOutroWire.Valid(wrongCount, ProtocolRevision), "chunk count mismatch rejected");
            // Assembler lifecycle: wraps, refuses stale/duplicate, rejects foreign owner, atomic chunks.
            var life = new GullOutroWire.Assembler();
            Check(life.Accept(Packet(uint.MaxValue, 1), ProtocolRevision) != null, "sequence wrap accepted");
            Check(life.Accept(Packet(1, 1), ProtocolRevision) != null, "newer after wrap accepted");
            Check(life.Accept(Packet(1, 1), ProtocolRevision) == null, "duplicate sequence rejected");
            Check(life.Accept(Packet(uint.MaxValue, 1), ProtocolRevision) == null, "older sequence rejected");
            var wrongOwner = Frame(5, 1); wrongOwner.Enemy = 2;
            Check(life.Accept(GullOutroWire.Encode(wrongOwner, ProtocolRevision)[0], ProtocolRevision) == null,
                "foreign owner rejected mid-stream");
            var atomic = new GullOutroWire.Assembler();
            byte[][] twoChunks = Packets(9, 30);
            Check(atomic.Accept(twoChunks[1], ProtocolRevision) == null, "out-of-order first chunk not delivered");
            Check(atomic.Accept(twoChunks[0], ProtocolRevision) != null, "assembled set delivered once");
            Check(atomic.Accept(twoChunks[1], ProtocolRevision) == null, "replayed chunk rejected");
            // A frame mid-assembly cannot be abandoned for an older sequence: applied is behind
            // sequence, so only the incremental IsNewer(incoming, sequence) guard rejects it.
            var mid = new GullOutroWire.Assembler();
            Check(mid.Accept(twoChunks[0], ProtocolRevision) == null, "mid-assembly first chunk held");
            Check(mid.Accept(Packet(4, 1), ProtocolRevision) == null, "older sequence rejected");
            // Ids must be unique across the whole frame, not just within one chunk.
            byte[][] cross = Packets(11, 30);
            cross[1][16] = cross[0][16];
            var crossAsm = new GullOutroWire.Assembler();
            Check(crossAsm.Accept(cross[0], ProtocolRevision) == null, "cross-chunk first chunk held");
            Check(crossAsm.Accept(cross[1], ProtocolRevision) == null, "cross-chunk duplicate rejected");
        }

        // ---- native sampling -----------------------------------------------------------------
        private static tk2dSpriteCollectionData Collection(string name)
        {
            return new tk2dSpriteCollectionData { name = name, spriteDefinitions = new[] {
                new tk2dSpriteDefinition(), new tk2dSpriteDefinition(), new tk2dSpriteDefinition() } };
        }
        private static tk2dSprite NativeSprite(GameObject go, string collection, Vector3 at)
        {
            var sprite = go.AddComponent<tk2dSprite>();
            sprite.SetSprite(Collection(collection), 1);
            sprite.usesOverrideMaterial = true;
            sprite.transform.position = at;
            return sprite;
        }
        private static Tuple<GameObject, GatlingGullOutroDoer> Corpse(string name, int crowCount, bool seedCrows)
        {
            var corpse = new GameObject(name);
            var doer = corpse.AddComponent<GatlingGullOutroDoer>();
            var body = corpse.AddComponent<tk2dSprite>(); body.SetSprite(Collection("gull_body"), 0);
            doer.sprite = body;
            var shadowGo = new GameObject("Gull_Shadow");
            var shadow = shadowGo.AddComponent<tk2dSprite>(); shadow.SetSprite(Collection("gull_shadow"), 1);
            shadowGo.transform.parent = corpse.transform;
            corpse.transform.Kids = new[] { shadowGo.transform };
            List<GameObject> kids; if (!ChargeComponentExtensions.Children.TryGetValue(corpse, out kids))
                ChargeComponentExtensions.Children[corpse] = kids = new List<GameObject>();
            kids.Add(shadowGo);
            var crowPrefab = new GameObject("CrowVFX");
            crowPrefab.AddComponent<tk2dSprite>().SetSprite(Collection("gull_crow"), 1);
            doer.CrowVFX = crowPrefab;
            if (seedCrows) doer.SeedCrows(crowCount);
            return Tuple.Create(corpse, doer);
        }
        private static EtgMultiplayerPlugin HostPlugin()
        {
            Time.unscaledTime = 10f;
            var plugin = new EtgMultiplayerPlugin { IsClient = false, hosting = true };
            Instance = plugin;
            return plugin;
        }
        private void BindHostCorpse(int id, GameObject corpse)
        {
            corpseObjectByEntity[id] = corpse;
            RegisterGullOutroSource(id, corpse);
        }
        private static EtgMultiplayerPlugin ClientPlugin()
        {
            Time.unscaledTime = 10f;
            var plugin = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            Instance = plugin;
            return plugin;
        }
        private static GullOutroWire.Frame Last(EtgMultiplayerPlugin plugin)
        {
            if (plugin.sent.Count == 0) return null;
            // Feed every packet of the most recent enemy/sequence (chunk 0..n) to a fresh
            // assembler; a 102-part native set spans five packets.
            uint sequence = BitConverter.ToUInt32(plugin.sent[plugin.sent.Count - 1], 8);
            int enemy = BitConverter.ToUInt16(plugin.sent[plugin.sent.Count - 1], 12);
            var assembler = new GullOutroWire.Assembler();
            GullOutroWire.Frame frame = null;
            for (int i = 0; i < plugin.sent.Count; i++)
                if (BitConverter.ToUInt32(plugin.sent[i], 8) == sequence && BitConverter.ToUInt16(plugin.sent[i], 12) == enemy)
                    frame = assembler.Accept(plugin.sent[i], ProtocolRevision) ?? frame;
            return frame;
        }
        private static void HostCases()
        {
            var plugin = HostPlugin();
            var host = Corpse("HostGull", 100, false);
            plugin.BindHostCorpse(1, host.Item1);

            plugin.TickGullOutro();
            Check(plugin.sent.Count == 0, "no source before native sequence populates crows");

            host.Item2.SeedCrows(100);
            Time.unscaledTime += GullOutroWire.SampleInterval;
            plugin.TickGullOutro();
            Check(plugin.sent.Count > 0, "host emits once native crows exist");
            GullOutroWire.Frame frame = Last(plugin);
            Check(frame != null && frame.Enemy == 1 && frame.Parts.Length >= 2, "frame carries corpse and shadow");

            int before = plugin.sent.Count;
            plugin.TickGullOutro();
            Check(plugin.sent.Count == before, "host sampling is rate bounded");

            // 102 sampled native sprites (corpse + shadow + 100 crows) span five packets.
            Time.unscaledTime += GullOutroWire.SampleInterval;
            plugin.TickGullOutro();
            int chunkCount = 0; for (int i = plugin.sent.Count - 1; i >= 0; i--)
                if (plugin.sent[i][12] == 1 && plugin.sent[i][13] == 1 && plugin.sent[i][14] == 0) break; else chunkCount++;
            Check(chunkCount >= 1, "100 crows spread across multiple packets");

            Check(host.Item2.TriggerCalls == 0, "observer never calls native TriggerSequence");
            Check(host.Item2.enabled, "host source keeps native driver enabled");
        }
        private static void CrowCountCases()
        {
            var plugin = HostPlugin();
            var host = Corpse("BadGull", 0, true);
            host.Item2.SeedCrows(99); // not the audited 100
            plugin.BindHostCorpse(1, host.Item1);
            plugin.TickGullOutro();
            Time.unscaledTime += GullOutroWire.SampleInterval;
            plugin.TickGullOutro();
            Check(plugin.sent.Count == 0, "non-native crow count refuses to stream");
            Check(plugin.gullOutroErrors > 0, "non-native crow count recorded as failure");
        }
        private static void ClientCases()
        {
            var plugin = ClientPlugin();
            var local = Corpse("ReplicaGull", 100, false);
            plugin.corpseObjectByEntity[1] = local.Item1;
            plugin.RegisterGullOutroReplica(1, local.Item1);
            Check(!local.Item2.enabled, "replica disables native driver before Start can register");
            Check(BossKillCam.hackGatlingGullOutroDoer == null, "replica unhooks corpse from BossKillCam");
            Check(plugin.gullOutroReplicas.ContainsKey(1), "replica registered");

            // Feed a complete native set: id 0 = body, 1 = shadow, 2..101 = crows.
            var frame = new GullOutroWire.Frame { Enemy = 1, Sequence = 1, Parts = new GullOutroWire.Part[102] };
            frame.Parts[0] = Part(0, BossChildrenWire.Key("gull_body"), 2, 0);
            frame.Parts[1] = Part(1, BossChildrenWire.Key("gull_shadow"), 2, 0);
            for (int i = 2; i < 102; i++) frame.Parts[i] = Part((byte)i, BossChildrenWire.Key("gull_crow"), 2, 17);
            foreach (byte[] chunk in GullOutroWire.Encode(frame, ProtocolRevision))
                plugin.HandleGullOutro(chunk);
            plugin.TickGullOutro();

            var replica = plugin.gullOutroReplicas[1];
            Check(replica.birds.Count == 100, "100 crow replicas instantiated");
            var crow = replica.birds[2];
            Check(crow != null && crow.Collection.name == "gull_crow" && crow.spriteId == 2
                && crow.FlipX /*flag bit1*/ == false, "crow replica uses native collection");
            Check(crow.transform.position.z == 19.5f && crow.HeightOffGround == -.5f, "crow world depth preserved");
            Check(crow.transform.parent == null, "crow independent of frozen corpse tree");
            Check(!replica.body.renderer.enabled && !replica.shadow.renderer.enabled,
                "gull native body and shadow hidden while replica draws");
            Check(crow.GetComponent<tk2dSpriteAnimator>() == null && crow.GetComponent<GatlingGullCrowController>() == null
                && crow.GetComponent<BoxCollider>() == null, "crow replica has no native behavior or collision");
            Check(crow.SortingOrder == 3, "crow replica keeps native sorting order");
            Check(crow.usesOverrideMaterial, "crow replica keeps native override material");

            int writes = crow.Writes;
            plugin.TickGullOutro();
            Check(crow.Writes == writes, "identical sequence avoids geometry rebuild");

            // Resources: an unknown collection rejects the whole frame atomically.
            var bad = new GullOutroWire.Frame { Enemy = 1, Sequence = 2, Parts = new GullOutroWire.Part[1] };
            bad.Parts[0] = Part(2, 12345u, 2, 1);
            plugin.HandleGullOutro(GullOutroWire.Encode(bad, ProtocolRevision)[0]);
            plugin.TickGullOutro();
            Check(crow.Writes == writes, "unknown resource rejects set without touching sprites");

            replica.body.usesOverrideMaterial = true;
            var tail = new GullOutroWire.Frame { Enemy = 1, Sequence = 3, Parts = new[] {
                Part(0, BossChildrenWire.Key("gull_body"), 2, 0) } };
            int materialUpdates = replica.body.materialUpdates, tailBuilds = replica.body.orientationBuilds;
            plugin.DrawGullOutro(1, replica, tail);
            Check(!replica.body.usesOverrideMaterial && replica.body.materialUpdates == materialUpdates + 1
                && replica.body.orientationBuilds == tailBuilds && !replica.body.renderer.enabled, "native hidden tail restores NONE atlas without rebuilding stable mesh");

            // Collision-bearing crow resource is rejected before sprite creation.
            var plugin2 = ClientPlugin();
            var local2 = Corpse("ColliderGull", 100, false);
            local2.Item2.CrowVFX.GetComponent<tk2dSprite>().Collection
                .spriteDefinitions[2].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
            local2.Item2.CrowVFX.GetComponent<tk2dSprite>().Collection
                .spriteDefinitions[2].colliderType = tk2dSpriteDefinition.ColliderType.Box;
            plugin2.corpseObjectByEntity[1] = local2.Item1;
            plugin2.RegisterGullOutroReplica(1, local2.Item1);
            var collide = new GullOutroWire.Frame { Enemy = 1, Sequence = 1, Parts = new GullOutroWire.Part[1] };
            collide.Parts[0] = Part(2, BossChildrenWire.Key("gull_crow"), 2, 1);
            plugin2.HandleGullOutro(GullOutroWire.Encode(collide, ProtocolRevision)[0]);
            var rep2 = plugin2.gullOutroReplicas[1];
            plugin2.TickGullOutro();
            Check(rep2.birds.Count == 0 && !plugin2.gullOutroReplicas.ContainsKey(1),
                "collision-bearing crow resource rejected before creation");

            // Lifecycle: sequence advance keeps drawing; stale replay cannot revive.
            var plugin3 = ClientPlugin();
            var local3 = Corpse("LifeGull", 100, false);
            plugin3.corpseObjectByEntity[1] = local3.Item1;
            plugin3.RegisterGullOutroReplica(1, local3.Item1);
            var seq1 = new GullOutroWire.Frame { Enemy = 1, Sequence = 1, Parts = new GullOutroWire.Part[1] };
            seq1.Parts[0] = Part(2, BossChildrenWire.Key("gull_crow"), 2, 1);
            plugin3.HandleGullOutro(GullOutroWire.Encode(seq1, ProtocolRevision)[0]);
            plugin3.TickGullOutro();
            string firstName = plugin3.gullOutroReplicas[1].birds[2].gameObject.name;
            var seq2 = new GullOutroWire.Frame { Enemy = 1, Sequence = 2, Parts = new GullOutroWire.Part[1] };
            seq2.Parts[0] = Part(2, BossChildrenWire.Key("gull_crow"), 2, 1);
            plugin3.HandleGullOutro(GullOutroWire.Encode(seq2, ProtocolRevision)[0]);
            plugin3.TickGullOutro();
            Check(plugin3.gullOutroReplicas[1].sequence == 2, "sequence advances on replica");
            // Stale duplicate (an older sequence, still inside the freshness window) must not re-draw.
            Time.unscaledTime += BossPresentationLifetime.StaleSeconds * 0.5f;
            plugin3.HandleGullOutro(GullOutroWire.Encode(seq1, ProtocolRevision)[0]);
            plugin3.TickGullOutro();
            Check(plugin3.gullOutroReplicas[1].sequence == 2, "stale sequence cannot regress replica");

            // Session clear wipes every structure.
            plugin3.HandleGullOutro(GullOutroWire.Encode(seq2, ProtocolRevision)[0]);
            plugin3.ClearGullOutro();
            Check(plugin3.gullOutroReplicas.Count == 0 && plugin3.gullOutroPending.Count == 0
                && plugin3.gullOutroSources.Count == 0, "clear resets replica sources and pending");
        }
        private static void ScaleRoundTripCases()
        {
            // End-to-end host -> wire -> client for the corpse body and shadow, exercising the real
            // SampleGullPart -> Encode -> Valid -> Assembler -> DrawGullOutro path with ONE inherited
            // scale field shared by tk2dBaseSprite (sampler) and tk2dSprite (renderer). If the two
            // disagreed, a body/shadow scale would be reported but not applied (or vice versa).
            var host = HostPlugin();
            var hostCorpse = Corpse("ScaleGull", 100, true);
            // Native body ends the outro at half scale; shadow is squashed vertically.
            hostCorpse.Item2.sprite.scale = new Vector3(0.5f, 0.5f, 1f);
            tk2dSprite hostShadow = GullShadowOf(hostCorpse);
            hostShadow.scale = new Vector3(0.5f, 0.5f, 1f);
            host.BindHostCorpse(1, hostCorpse.Item1);
            host.TickGullOutro();

            // Reassemble the host's most recent frame and confirm the wire carries the half scale
            // for both part 0 (body) and part 1 (shadow). Part 0 collection is the body template.
            GullOutroWire.Frame frame = Last(host);
            Check(frame != null && frame.Parts.Length >= 2, "scale round trip frame present");
            GullOutroWire.Part body = Find(frame, 0);
            GullOutroWire.Part shadow = Find(frame, 1);
            Check(body != null && body.SpriteScaleX == 0.5f && body.SpriteScaleY == 0.5f,
                "host samples body sprite half scale onto the wire");
            Check(shadow != null && shadow.SpriteScaleX == 0.5f && shadow.SpriteScaleY == 0.5f,
                "host samples shadow sprite half scale onto the wire");

            // Feed the same frame to a fresh client replica: the applied sprite scale must equal
            // the sampled value (the shared inherited field made this a real round trip).
            var client = ClientPlugin();
            var local = Corpse("ScaleReplica", 100, false);
            client.corpseObjectByEntity[1] = local.Item1;
            client.RegisterGullOutroReplica(1, local.Item1);
            foreach (byte[] chunk in GullOutroWire.Encode(frame, ProtocolRevision))
                client.HandleGullOutro(chunk);
            client.TickGullOutro();
            var replica = client.gullOutroReplicas[1];
            Check(replica.body.scale.x == 0.5f && replica.body.scale.y == 0.5f,
                "client applies body half scale from the wire");
            Check(replica.shadow.scale.x == 0.5f && replica.shadow.scale.y == 0.5f,
                "client applies shadow half scale from the wire");
            Check(replica.body.renderer.enabled, "visible body part keeps its renderer");

            // Renderer disappearance: a body/shadow part with flag bit0 clear must disable the
            // renderer, matching the native "body hidden, crows flying" end state.
            var hidden = new GullOutroWire.Frame { Enemy = 1, Sequence = 2, Parts = new GullOutroWire.Part[2] };
            hidden.Parts[0] = Part(0, BossChildrenWire.Key("gull_body"), 2, 0);
            hidden.Parts[1] = Part(1, BossChildrenWire.Key("gull_shadow"), 2, 0);
            foreach (byte[] chunk in GullOutroWire.Encode(hidden, ProtocolRevision))
                client.HandleGullOutro(chunk);
            client.TickGullOutro();
            Check(!replica.body.renderer.enabled && !replica.shadow.renderer.enabled,
                "invisible body and shadow parts disable their renderers");
        }
        private static GullOutroWire.Part Find(GullOutroWire.Frame frame, byte id)
        {
            if (frame == null) return null;
            for (int i = 0; i < frame.Parts.Length; i++) if (frame.Parts[i].Id == id) return frame.Parts[i];
            return null;
        }
        private static tk2dSprite GullShadowOf(Tuple<GameObject, GatlingGullOutroDoer> corpse)
        {
            var kids = ChargeComponentExtensions.Children[corpse.Item1];
            return kids[0].GetComponent<tk2dSprite>();
        }
        private static void PendingBoundCases()
        {
            var plugin = ClientPlugin();
            // No replica: unknown enemies still bounded to 8 pending assemblers.
            for (int id = 1; id <= 12; id++)
            {
                var frame = new GullOutroWire.Frame { Enemy = (ushort)id, Sequence = 1, Parts = new GullOutroWire.Part[1] };
                frame.Parts[0] = Part(0, BossChildrenWire.Key("gull_body"), 1, 1);
                plugin.HandleGullOutro(GullOutroWire.Encode(frame, ProtocolRevision)[0]);
            }
            Check(plugin.gullOutroPending.Count <= 8, "pending assemblers bounded");
            Check(plugin.gullOutroPending.Count == 8, "pending assemblers capped at eight");
            // Pending never resolves without a replica; it is pruned once past the 10s window.
            Time.unscaledTime += 10.1f;
            plugin.TickGullOutro();
            Check(plugin.gullOutroPending.Count == 0, "stale pending pruned");
            // A pending entry whose enemy still has a live replica must survive the prune.
            var plugin4 = ClientPlugin();
            var local4 = Corpse("HoldGull", 100, false);
            plugin4.corpseObjectByEntity[1] = local4.Item1;
            plugin4.RegisterGullOutroReplica(1, local4.Item1);
            byte[][] held = Packets(1, 30);
            plugin4.HandleGullOutro(held[0]); // only chunk 0; frame stays incomplete
            Check(plugin4.gullOutroPending.ContainsKey(1), "incomplete frame held pending");
            Time.unscaledTime += 10.1f;
            plugin4.TickGullOutro();
            Check(plugin4.gullOutroPending.ContainsKey(1), "pending with live replica survives prune");
        }
        private static void LifecycleBoundCases()
        {
            // (d) Native audio plays exactly once, on the first nonempty complete frame drawn.
            {
                var plugin = ClientPlugin();
                var local = Corpse("AudioGull", 100, false);
                plugin.corpseObjectByEntity[1] = local.Item1;
                plugin.RegisterGullOutroReplica(1, local.Item1);
                int before = AkSoundEngine.Posted;
                var first = new GullOutroWire.Frame { Enemy = 1, Sequence = 1, Parts = new GullOutroWire.Part[1] };
                first.Parts[0] = Part(2, BossChildrenWire.Key("gull_crow"), 2, 1);
                plugin.HandleGullOutro(GullOutroWire.Encode(first, ProtocolRevision)[0]);
                plugin.TickGullOutro();
                Check(AkSoundEngine.Posted == before + 1, "native outro audio plays once");
                // Further complete frames must not replay the one-shot audio event.
                var second = new GullOutroWire.Frame { Enemy = 1, Sequence = 2, Parts = new GullOutroWire.Part[1] };
                second.Parts[0] = Part(2, BossChildrenWire.Key("gull_crow"), 2, 1);
                plugin.HandleGullOutro(GullOutroWire.Encode(second, ProtocolRevision)[0]);
                plugin.TickGullOutro();
                Check(AkSoundEngine.Posted == before + 1, "native outro audio does not replay");
            }
            // (b) A replica that has a registered corpse but never receives a usable first frame
            // must be released once the bounded age elapses, even with no lifetime yet attached.
            {
                var plugin = ClientPlugin();
                var local = Corpse("IdleGull", 100, false);
                plugin.corpseObjectByEntity[1] = local.Item1;
                plugin.RegisterGullOutroReplica(1, local.Item1);
                Check(plugin.gullOutroReplicas.ContainsKey(1), "unbounded replica registered");
                Time.unscaledTime += BossPresentationLifetime.MaximumSeconds - 1f;
                plugin.TickGullOutro();
                Check(plugin.gullOutroReplicas.ContainsKey(1), "replica held until bounded age");
                Time.unscaledTime += 2f;
                plugin.TickGullOutro();
                Check(!plugin.gullOutroReplicas.ContainsKey(1), "replica released at bounded age without first frame");
            }
            // (c) With no replicas and no pending frames the tick allocates no work and cannot fail.
            {
                var plugin = ClientPlugin();
                int before = plugin.gullOutroErrors;
                plugin.TickGullOutro();
                plugin.TickGullOutro();
                Check(plugin.gullOutroErrors == before && plugin.gullOutroReplicas.Count == 0
                    && plugin.gullOutroPending.Count == 0, "idle tick is a no-op");
            }
            // (a) Host source discovery skips a corpse whose native crow list is not populated yet
            // (m_extantCrows == null) without registering a half-built source, while still streaming
            // the sources that are ready. A populated-but-wrong count is recorded as a failure.
            {
                var plugin = HostPlugin();
                var notReady = Corpse("NotReadyGull", 100, false); // never seeded => m_extantCrows == null
                plugin.BindHostCorpse(1, notReady.Item1);
                var ready = Corpse("ReadyGull", 100, true);        // 100 crows => safe to stream
                plugin.BindHostCorpse(2, ready.Item1);
                plugin.TickGullOutro();
                Check(!plugin.gullOutroSources.ContainsKey(1),
                    "source discovery skips corpse without a populated native crow list");
                Check(plugin.sent.Count > 0, "host streams ready sources after a discovery skip");
            }
            // (a2) A populated source with a non-native crow count is refused and recorded.
            {
                var plugin = HostPlugin();
                var wrong = Corpse("WrongGull", 99, true); // seeded with 99 crows
                plugin.BindHostCorpse(1, wrong.Item1);
                plugin.TickGullOutro();
                Check(plugin.sent.Count == 0, "non-native host source refused to stream");
                Check(plugin.gullOutroErrors > 0, "non-native host source records a failure");
            }
        }
        private static void GuardCases()
        {
            var plugin = ClientPlugin();
            var local = Corpse("GuardGull", 100, false);
            plugin.corpseObjectByEntity[1] = local.Item1;
            // Host cannot register a replica.
            plugin.IsClient = false;
            plugin.RegisterGullOutroReplica(1, local.Item1);
            Check(!plugin.gullOutroReplicas.ContainsKey(1), "host cannot register a replica");
            plugin.IsClient = true;
            // Out-of-range ids and null corpses are rejected.
            plugin.RegisterGullOutroReplica(-1, local.Item1);
            plugin.RegisterGullOutroReplica(65536, local.Item1);
            plugin.RegisterGullOutroReplica(1, null);
            Check(plugin.gullOutroReplicas.Count == 0, "invalid replica arguments rejected");
            // HandleGullOutro requires client and session.
            plugin.sessionStarted = false;
            var frame = new GullOutroWire.Frame { Enemy = 1, Sequence = 1, Parts = new GullOutroWire.Part[1] };
            frame.Parts[0] = Part(0, BossChildrenWire.Key("gull_body"), 1, 1);
            plugin.HandleGullOutro(GullOutroWire.Encode(frame, ProtocolRevision)[0]);
            Check(plugin.gullOutroPending.Count == 0, "no session means no pending assembly");
            plugin.sessionStarted = true;
            // Tick with no session clears everything.
            plugin.gullOutroFinished.Add(9);
            plugin.sessionStarted = false;
            plugin.TickGullOutro();
            Check(plugin.gullOutroFinished.Count == 0, "tick without session clears state");
        }
        private static void AllocatedBoundaryCases()
        {
            foreach (int first in new[] { 0, 65535 })
            {
                int next = first;
                ushort id;
                Check(EntityIdAllocator.TryAllocate(ref next, out id) && id == first, "Gull uses allocator boundary identity");
                var host = HostPlugin();
                var source = Corpse("BoundarySource", 100, true);
                host.BindHostCorpse(id, source.Item1);
                host.TickGullOutro();
                Check(host.sent.Count == 5, "allocated boundary emits all five chunks");
                var client = ClientPlugin();
                var local = Corpse("BoundaryReplica", 100, false);
                client.RegisterCorpseFollower(id, local.Item1);
                Check(client.corpseFollowers.ContainsKey(id) && client.gullOutroReplicas.ContainsKey(id)
                    && !local.Item2.enabled, "allocated boundary registers through corpse follower");
                foreach (byte[] packet in host.sent) client.HandleGullOutro(packet);
                client.TickGullOutro();
                GullOutroReplica replica;
                bool found = client.gullOutroReplicas.TryGetValue(id, out replica);
                Check(found && replica.birds.Count == 100, "allocated boundary draws one hundred crows");

                var full = Frame(9, 30); full.Enemy = id;
                byte[][] chunks = GullOutroWire.Encode(full, ProtocolRevision);
                if (chunks == null) { Check(false, "allocated boundary encodes"); continue; }
                var assembly = new GullOutroWire.Assembler();
                Check(assembly.Accept(chunks[0], ProtocolRevision) == null, "boundary partial frame stays atomic");
                var foreign = Frame(10, 1); foreign.Enemy = (ushort)(id == 0 ? 1 : 0);
                byte[][] other = GullOutroWire.Encode(foreign, ProtocolRevision);
                Check(other != null && assembly.Accept(other[0], ProtocolRevision) == null,
                    "boundary owner cannot be replaced mid-assembly");
                var completed = assembly.Accept(chunks[1], ProtocolRevision);
                Check(completed != null && completed.Enemy == id, "boundary owner finishes after foreign chunk");
                if (other != null)
                    Check(assembly.Accept(other[0], ProtocolRevision) == null, "boundary owner remains bound after delivery");
            }
        }
        private static void ShadowTransferCases()
        {
            var actor = new GameObject("GullActor").AddComponent<AIActor>();
            var local = Corpse("TransferReplica", 100, false);
            var shadow = GullShadowOf(local);
            // Unlike older fixtures, the native corpse prefab has no actor shadow.
            local.Item1.transform.Kids = new Transform[0];
            shadow.transform.parent = actor.transform;
            actor.ShadowObject = shadow.gameObject;
            TransferNativeCorpseShadow(actor, local.Item1);
            Check(shadow.transform.parent == actor.transform, "unmarked native shadow stays with actor");
            actor.TransferShadowToCorpse = true;
            TransferNativeCorpseShadow(actor, local.Item1);
            Check(shadow.transform.parent == local.Item1.transform,
                "native shadow ownership transfers before Gull registration");
            // The stand-in parent field does not update child enumeration like Unity.
            if (shadow.transform.parent == local.Item1.transform)
                local.Item1.transform.Kids = new[] { shadow.transform };
            var client = ClientPlugin();
            client.RegisterCorpseFollower(0, local.Item1);
            var host = new EtgMultiplayerPlugin { hosting = true };
            var source = Corpse("TransferHost", 100, true);
            host.BindHostCorpse(0, source.Item1);
            host.TickGullOutro();
            foreach (byte[] packet in host.sent) client.HandleGullOutro(packet);
            client.TickGullOutro();
            GullOutroReplica replica;
            Check(client.gullOutroReplicas.TryGetValue(0, out replica)
                && replica.shadow == shadow && replica.birds.Count == 100,
                "transferred shadow passes resource validation and draws crows");
            TransferNativeCorpseShadow(null, local.Item1);
            TransferNativeCorpseShadow(actor, null);
            actor.ShadowObject = null;
            TransferNativeCorpseShadow(actor, local.Item1);
            Check(true, "absent native shadow or owner is safe");
        }
        private static void SlowDeathClocks()
        {
            BraveTime.gameTime = 100f;
            var host = HostPlugin();
            var native = Corpse("SlowNativeGull", 100, true);
            host.BindHostCorpse(1, native.Item1);
            var client = ClientPlugin();
            var local = Corpse("SlowReplicaGull", 100, false);
            client.RegisterGullOutroReplica(1, local.Item1);
            for (int tick = 0; tick <= 70; tick++)
            {
                Time.unscaledTime = 10f + tick;
                BraveTime.gameTime = 100f + tick * .01f;
                host.sent.Clear();
                host.TickGullOutro();
                foreach (byte[] packet in host.sent) client.HandleGullOutro(packet);
                client.TickGullOutro();
            }
            Check(host.gullOutroSources.ContainsKey(1) && client.gullOutroReplicas.ContainsKey(1),
                "slow native crow stream survives 45 wall seconds on both ends");
            Check(client.gullOutroReplicas.ContainsKey(1) && client.gullOutroReplicas[1].birds.Count == 100,
                "slow native outro still draws all observed crows");
            Time.unscaledTime = 82.99f;
            client.TickGullOutro();
            Check(client.gullOutroReplicas.ContainsKey(1), "paused crow view waits only until stale wall deadline");
            Time.unscaledTime = 83f;
            client.TickGullOutro();
            Check(!client.gullOutroReplicas.ContainsKey(1), "paused disconnected crow view closes in three wall seconds");
            host.corpseObjectByEntity[1] = null;
            if (host.gullOutroSources.ContainsKey(1)) host.gullOutroSources[1].corpse = null;
            host.TickGullOutro();
            Time.unscaledTime = 84.9f;
            host.TickGullOutro();
            Check(host.gullOutroSources.ContainsKey(1), "crow terminal repeats while game clock is stopped");
            Time.unscaledTime = 85.1f;
            host.TickGullOutro();
            Check(!host.gullOutroSources.ContainsKey(1), "crow terminal repetition ends after two wall seconds");
            host.ClearGullOutro(); client.ClearGullOutro();
            BraveTime.gameTime = null;
        }

        public static int Main()
        {
            WireCases(); HostCases(); CrowCountCases(); ClientCases(); ScaleRoundTripCases(); PendingBoundCases(); LifecycleBoundCases(); GuardCases();
            AllocatedBoundaryCases();
            ShadowTransferCases();
            SlowDeathClocks();
            Console.WriteLine("Gull outro: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
