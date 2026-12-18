using System;
using System.Collections.Generic;

// #934: execute the actual owner/prefix/postfix capture methods. Unity and shard-slot
// lookup are boundary substitutes; this proves capture id routing, not native visuals.
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public struct Vector3 { public float x, y, z; }
    public sealed class GameObject { public int id; public int GetInstanceID() { return id; } }
    public sealed class Transform { public Vector3 position; }
}
public sealed class AIActor { public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public sealed class SpawnShardsOnDeath { public AIActor aiActor; public object[] shardClusters = new object[1]; }
public sealed class DebrisObject
{
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public UnityEngine.Transform transform = new UnityEngine.Transform();
    public float additionalHeightBoost;
}
public static class StaticReferenceManager { public static List<DebrisObject> AllDebris = new List<DebrisObject>(); }

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
    }

    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true, shardCaptureActive;
        private SpawnShardsOnDeath shardCaptureOwner;
        private readonly HashSet<int> shardCaptureBeforeIds = new HashSet<int>();
        private readonly Dictionary<int, ushort> shardDeathWireIds = new Dictionary<int, ushort>();
        private readonly Dictionary<AIActor, int> actorIds = new Dictionary<AIActor, int>();
        private long shardCapTruncated, shardBurstsCaptured;
        private sealed class EnemyShardBurstRecord
        {
            public ushort id; public byte cluster, objectIndex;
            public short forceX, forceY, forceZ, spawnX, spawnY, additionalHeightBoost;
            public ushort height;
            public uint hostFrame, hostUtcMs;
        }
        private readonly List<EnemyShardBurstRecord> captured = new List<EnemyShardBurstRecord>();
        private static int stubClusterOffset = 0;
        private static AIActor ShardOwnerActor(SpawnShardsOnDeath owner) { return owner == null ? null : owner.aiActor; }
        private static int ShardClusterOffsetFor(SpawnShardsOnDeath owner) { return owner == null ? -1 : stubClusterOffset; }
        private int EnemyIdForActor(AIActor actor) { int id; return actorIds.TryGetValue(actor, out id) ? id : -1; }
        private bool ResolveShardSlot(SpawnShardsOnDeath owner, DebrisObject debris, int clusters, int clusterOffset, out byte cluster, out byte index)
        { cluster = (byte)clusterOffset; index = 0; return clusterOffset >= 0 && clusters == 1; }
        private UnityEngine.Vector3 ShardTriggerForce(DebrisObject debris) { return new UnityEngine.Vector3(); }
        private static float StartingHeightOf(DebrisObject debris) { return 0.5f; }
        private static short QuantizeShardForce(float value) { return (short)value; }
        private static short QuantizeShardSpawn(float value) { return (short)value; }
        private void CaptureShardRecord(EnemyShardBurstRecord record) { captured.Add(record); }
        private void FlushShardBurstBatch() { }
        private void LogShardCaptureOnce(int count) { }
        private void ShardTrace(string text) { }
        private bool CanTraceShard() { return false; }
        private string ShardGuidFor(ushort id) { return "fixture"; }
        private static uint ShardClock() { return 0; }
        private static int checks;
        private static void Check(bool value, string label) { checks++; if (!value) throw new Exception("FAIL " + label); }
        private static SpawnShardsOnDeath Owner(int instance)
        { return new SpawnShardsOnDeath { aiActor = new AIActor { gameObject = new UnityEngine.GameObject { id = instance } } }; }
        private static void Capture(EtgMultiplayerPlugin plugin, SpawnShardsOnDeath owner)
        {
            Instance = plugin;
            StaticReferenceManager.AllDebris.Clear();
            ShardSpawnPrefix(owner);
            StaticReferenceManager.AllDebris.Add(new DebrisObject { gameObject = new UnityEngine.GameObject { id = 1000 } });
            ShardSpawnPostfix(owner);
        }
        public static int Main()
        {
            try
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                SpawnShardsOnDeath zero = Owner(42);
                p.NoteDeathShardOwner(42, 0);
                Check(p.shardDeathWireIds.ContainsKey(42) && p.shardDeathWireIds[42] == 0, "death owner stores valid wire zero");
                Check(p.ShardWireIdFor(zero) == 0, "dead owner resolves wire zero after live map removal");
                Capture(p, zero);
                Check(p.captured.Count == 1 && p.captured[0].id == 0, "zero owner emits actual captured shard record");
                EtgMultiplayerPlugin live = new EtgMultiplayerPlugin();
                SpawnShardsOnDeath liveZero = Owner(43); live.actorIds[liveZero.aiActor] = 0;
                Capture(live, liveZero);
                Check(live.captured.Count == 1 && live.captured[0].id == 0, "live lookup wire zero also emits");
                EtgMultiplayerPlugin missing = new EtgMultiplayerPlugin();
                SpawnShardsOnDeath unknown = Owner(44);
                Check(missing.ShardWireIdFor(unknown) == -1, "unknown owner is minus one not zero");
                Capture(missing, unknown);
                Check(missing.captured.Count == 0, "unknown owner never invents wire zero");
                Check(missing.ShardWireIdFor(null) == -1, "null owner is absent");
                missing.NoteDeathShardOwner(44, ushort.MaxValue);
                Capture(missing, unknown);
                Check(missing.captured.Count == 1 && missing.captured[0].id == ushort.MaxValue, "maximum wire id keeps original capture");
                stubClusterOffset = -1;
                EtgMultiplayerPlugin detached = new EtgMultiplayerPlugin();
                SpawnShardsOnDeath detachedOwner = Owner(45);
                detached.NoteDeathShardOwner(45, 7);
                Capture(detached, detachedOwner);
                stubClusterOffset = 0;
                Check(detached.captured.Count == 0, "negative cluster offset aborts shard capture cleanly");
                Console.WriteLine("SHARD_ZERO_CAPTURE PASS checks=" + checks);
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message + " checks=" + checks); return 1; }
        }
    }
}
