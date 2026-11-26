using System;
using System.Collections.Generic;

// #940: execute the real extended fields, pending copy and actual capture/replay
// methods. Unity/prefab lookup is an explicit shape boundary; no native Update.
namespace UnityEngine
{
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject { public string name="debris"; public tk2dSprite sprite; public DebrisObject debris; public int id; public int GetInstanceID(){return id;} public T GetComponent<T>() where T:class{return debris as T;} }
    public static class SpawnManager { public static GameObject SpawnDebris(GameObject template,Vector3 pos,Quaternion q) { return new GameObject { sprite=template.sprite, debris=template.debris }; } }
    public static class ShaderCache { public static object Acquire(string s){return null;} }
}
public sealed class tk2dSprite { }
public sealed class DebrisObject
{
    public UnityEngine.GameObject gameObject=new UnityEngine.GameObject(); public UnityEngine.Transform transform=new UnityEngine.Transform();
    public UnityEngine.Vector3 lastForce; public float lastHeight,lastAngular,additionalHeightBoost;
    public void Trigger(UnityEngine.Vector3 force,float height,float angular=1f){lastForce=force;lastHeight=height;lastAngular=angular;}
}
public sealed class ShardCluster { public float rotationMultiplier=1f; public DebrisObject[] clusterObjects; }
public sealed class SpawnShardsOnDeath { public AIActor aiActor; public float heightOffGround=0.25f; public ShardCluster[] shardClusters; }
public sealed class AIActor
{
    public UnityEngine.GameObject gameObject=new UnityEngine.GameObject();
    public SpawnShardsOnDeath shards;
    public T GetComponent<T>() where T:class{return shards as T;}
}
namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic=0x4D475445;public const int MaxInnerPayload=1164; }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool ReplayShardRecord(EnemyShardBurstRecord record) { return ReplayShardRecord(record,true); }
        private bool hosting=true;
        private const byte ProtocolRevision=255;
        private bool IsClient { get { return !hosting; } }
        private readonly HashSet<int> shardCaptureBeforeIds=new HashSet<int>();
        private readonly Dictionary<int,ushort> shardDeathWireIds=new Dictionary<int,ushort>();
        private SpawnShardsOnDeath shardCaptureOwner; private bool shardCaptureActive;
        private long shardCapTruncated,shardBurstsCaptured,shardReplayMissing,shardReplays;
        private int shardReplayFrameMax;
        private long shardRecordsReceived,shardInvalid,shardDropped;
        private readonly List<EnemyShardBurstRecord> shardBurstPending=new List<EnemyShardBurstRecord>();
        private EnemyShardBurstRecord shardBurstScratch=new EnemyShardBurstRecord();
        private EnemyShardBurstRecord DecodeForTest(byte[] packet) {
            EnemyShardBurstRecord record=new EnemyShardBurstRecord();
            if(!ReadEnemyShardBurstRecord(packet,0,record))throw new Exception("fixture read failed");
            return record;
        }
        private int EnemyIdForActor(AIActor actor){return -1;}
        private UnityEngine.Vector3 ShardTriggerForce(DebrisObject d){return d.lastForce;}
        private readonly List<EnemyShardBurstRecord> shardBurstBatch = new List<EnemyShardBurstRecord>();
        private readonly List<EnemyDeathDropWire.Record> deathDropBatch = new List<EnemyDeathDropWire.Record>();
        private static int shardTraceMode = -1, deathDropTraceMode = -1;
        private int shardTraceLines, deathDropTraceLines, formatted, logged;
        private long deathDropCaptured;
        private string lastTrace;
        private void LogBoth(string line) { logged++; lastTrace = line; }
        private string DeathDropGuidFor(ushort id) { formatted++; return "fixture"; }
        private static uint DeathDropClock() { return 0; }
        private void FlushDeathDropBatch() { }
        private void FlushShardBurstBatch(){}
        private void LogShardCaptureOnce(int n){}
        private string ShardGuidFor(ushort id){formatted++;return "fixture";}
        private static uint ShardClock(){return 0;}
        private AIActor ShardPrefabFor(ushort id){return rejectShardReplay ? null : prefab;}
        private AIActor prefab;
        private bool rejectShardReplay;
        private static float StartingHeightOf(DebrisObject d){return d.lastHeight;}
        private static DebrisObject replayed;
        private static int checks,failures;
        private static void Check(bool ok,string label){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+label);}}
        private static void Near(float a,float b,string label){Check(Math.Abs(a-b)<.001f,label);}
        private static void ShardCaptureAndReplay()
        {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); Instance=p;
            p.shardDeathWireIds[1]=0;
            AIActor actor=new AIActor();actor.gameObject.id=1;ShardCluster cluster=new ShardCluster();
            cluster.clusterObjects=new DebrisObject[1];cluster.clusterObjects[0]=new DebrisObject{gameObject=new UnityEngine.GameObject{id=88,name="debris"}};actor.shards=new SpawnShardsOnDeath{aiActor=actor,shardClusters=new ShardCluster[]{cluster}};
            p.prefab=actor;UnityEngine.Vector3 force=new UnityEngine.Vector3(1.25f,-.5f,1.5f);
            EtgMultiplayerPlugin.ShardSpawnPrefix(actor.shards);
            StaticReferenceManager.AllDebris.Add(new DebrisObject{lastForce=force,lastHeight=.25f,additionalHeightBoost=-3f,gameObject=new UnityEngine.GameObject{id=99,name="debris(Clone)"}});
            EtgMultiplayerPlugin.ShardSpawnPostfix(actor.shards);
            EnemyShardBurstRecord captured = p.shardBurstBatch.Count == 0 ? null : p.shardBurstBatch[0];
            byte cc,oo; bool slot=p.ResolveShardSlot(actor.shards,StaticReferenceManager.AllDebris[0],1,out cc,out oo);
            Check(captured!=null,"real postfix captures new debris");
            if(captured==null)return;
            Check(captured.forceX==125&&captured.forceY==-50,"original horizontal quantization preserved");
            Check(captured.forceZ==150,"real capture preserves vertical Trigger force");
            Check(captured.additionalHeightBoost==-3000,"real capture retains native negative additional height boost");
            byte[] packet=BuildEnemyShardBurstPacket(255,new List<EnemyShardBurstRecord>{captured},0,1);
            Check(packet.Length==36,"record size and datagram layout grow by four bytes");
            EnemyShardBurstRecord decoded=new EnemyShardBurstRecord();
            Check(ReadEnemyShardBurstRecord(packet,0,decoded),"actual reader decodes record");
            p.hosting=false;p.rejectShardReplay=true;
            p.HandleEnemyShardBurst(packet);
            Check(p.shardBurstPending.Count==1&&p.shardRecordsReceived==1,"real receive handler queues missing entity");
            EnemyShardBurstRecord pending=p.shardBurstPending[0];
            Check(pending.forceZ==150,"queued record retains vertical force");
            Check(pending.additionalHeightBoost==-3000,"queued record retains signed height boost");
            replayed=new DebrisObject();replayed.gameObject.sprite=new tk2dSprite();
            replayed.gameObject.debris=replayed;
            UnityEngine.GameObject template=replayed.gameObject;cluster.clusterObjects[0]=replayed;
            p.rejectShardReplay=false;p.TickEnemyShardFx();
            Check(p.shardBurstPending.Count==0 && p.shardReplays==1,"same floor late id replays pending once");
            Check(Math.Abs(replayed.lastForce.z-1.5f)<.001f,"actual replay passes captured vertical Trigger force");
            Near(replayed.lastHeight,.25f,"existing spawn height preserved");Near(replayed.lastAngular,1f,"existing rotation preserved");
            Near(replayed.additionalHeightBoost,-3f,"actual replay writes captured signed height boost");
            p.rejectShardReplay=true;
            p.HandleEnemyShardBurst(packet);
            p.hosting=true;
            ShardSpawnPrefix(actor.shards);
            Check(p.shardCaptureBeforeIds.Count>0 && p.shardCaptureActive && p.shardBurstPending.Count==1,"old floor has open capture and pending zero id");
            p.ClearEnemyShardFx();
            ShardSpawnPostfix(actor.shards);
            p.rejectShardReplay=false;
            p.TickEnemyShardFx();
            Check(!p.shardCaptureActive && p.shardCaptureOwner==null && p.shardCaptureBeforeIds.Count==0 && p.ShardWireIdFor(actor.shards)==-1,"old instance and capture released");
            Check(p.shardBurstBatch.Count==0 && p.shardBurstPending.Count==0 && p.shardReplays==1,"new floor receives no old sends or replays");
            p.hosting=false;
            p.HandleEnemyShardBurst(packet);
            Check(p.shardReplays==2 && p.shardBurstPending.Count==0,"new floor accepts fresh record for wire zero");
            Array.Copy(BitConverter.GetBytes((ushort)1),0,packet,34,2);
            Check(!ValidateEnemyShardBurst(packet,255),"unused tail two bytes remain required zero");
        }
        private static void PendingRecordsAndExpiry()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting=false, rejectShardReplay=true };
            DebrisObject first = new DebrisObject(), second = new DebrisObject();
            first.gameObject.debris=first; second.gameObject.debris=second;
            p.prefab=new AIActor { shards=new SpawnShardsOnDeath { shardClusters=new[] {
                new ShardCluster { clusterObjects=new[] { first, second } }
            } } };
            var records = new List<EnemyShardBurstRecord> {
                new EnemyShardBurstRecord { id=10, objectIndex=0, forceZ=125, additionalHeightBoost=-1000 },
                new EnemyShardBurstRecord { id=20, objectIndex=1, forceZ=-250, additionalHeightBoost=2000 }
            };
            byte[] pair = BuildEnemyShardBurstPacket(255,records,0,2);
            UnityEngine.Time.unscaledTime=10f;
            p.HandleEnemyShardBurst(pair);
            UnityEngine.Time.unscaledTime=15f;
            for(int i=0;i<4;i++) p.TickEnemyShardFx();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<120;i++) p.TickEnemyShardFx();
            long retryBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine("240 warmed pending retries: " + retryBytes + " allocated bytes");
            Check(retryBytes==0,"retrying without a prefab must not recreate shard records");
            Check(p.shardBurstPending.Count==2 && p.shardReplayMissing==2 && p.shardReplays==0,
                "unavailable prefabs stay queued without recounting misses");
            p.rejectShardReplay=false; UnityEngine.Time.unscaledTime=16f; p.TickEnemyShardFx();
            Check(p.shardReplays==2 && p.shardBurstPending.Count==0,"both records replay once at the inclusive deadline");
            Near(first.lastForce.z,1.25f,"first slot keeps its own force after another decode");
            Near(second.lastForce.z,-2.5f,"second slot keeps its own force");
            Near(first.additionalHeightBoost,-1f,"first slot keeps its own negative boost");
            Near(second.additionalHeightBoost,2f,"second slot keeps its own positive boost");
            p.rejectShardReplay=true;
            byte[] one=BuildEnemyShardBurstPacket(255,records,0,1);
            for(int i=0;i<EnemyShardBurstPendingMax;i++) p.HandleEnemyShardBurst(one);
            p.HandleEnemyShardBurst(BuildEnemyShardBurstPacket(255,records,1,1));
            Check(p.shardBurstPending.Count==256 && p.shardDropped==1 && p.shardBurstPending[255].id==10,
                "overflow drops the new record without overwriting the last accepted one");
            p.rejectShardReplay=false; UnityEngine.Time.unscaledTime=22.1f; p.TickEnemyShardFx();
            Check(p.shardBurstPending.Count==0 && p.shardDropped==257 && p.shardReplays==2,
                "expired records drop instead of spawning when prefabs become available");
        }
        private static void SignedReplayDecode()
        {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin();
            ShardCluster cluster=new ShardCluster { clusterObjects=new DebrisObject[1] };
            replayed=new DebrisObject();replayed.gameObject.sprite=new tk2dSprite();replayed.gameObject.debris=replayed;
            cluster.clusterObjects[0]=replayed;
            p.prefab=new AIActor { shards=new SpawnShardsOnDeath { shardClusters=new[]{cluster} } };
            byte[] packet=BuildEnemyShardBurstPacket(255,new List<EnemyShardBurstRecord>{new EnemyShardBurstRecord()},0,1);
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic),0,packet,0,4);
            packet[4]=MsgEnemyShardBurst;packet[6]=1;packet[7]=255;
            Array.Copy(BitConverter.GetBytes((short)-3000),0,packet,32,2);
            EnemyShardBurstRecord decoded=p.DecodeForTest(packet);
            Check(decoded.additionalHeightBoost==-3000,"signed wire reader retains native negative boost");
            p.ReplayShardRecord(decoded,true);
            Near(replayed.additionalHeightBoost,-3f,"signed packet replay retains native negative boost");
        }
        private static void TraceBudget()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            EnemyShardBurstRecord shard = new EnemyShardBurstRecord();
            EnemyDeathDropWire.Record drop = new EnemyDeathDropWire.Record();
            foreach (bool enabled in new[] { false, true, true })
            {
                Environment.SetEnvironmentVariable("ETGM_SHARD_TRACE", enabled ? "1" : "0");
                Environment.SetEnvironmentVariable("ETGM_DEATH_DROP_TRACE", enabled ? "1" : "0");
                shardTraceMode = deathDropTraceMode = -1;
                int expected = enabled && plugin.shardTraceLines < 4096 ? 1 : 0;
                int before = plugin.formatted, loggedBefore = plugin.logged;
                plugin.CaptureShardRecord(shard);
                if (expected > 0) Check(plugin.lastTrace.StartsWith("[shard] tx id=0 guid=fixture"), "shard trace payload");
                plugin.CaptureDeathDrop(drop);
                if (expected > 0) Check(plugin.lastTrace.StartsWith("[death-drop] tx id=0 guid=fixture"), "death-drop trace payload");
                Check(plugin.formatted-before == 2*expected && plugin.logged-loggedBefore == 2*expected, "format and write only within enabled trace budget");
                if (!enabled) plugin.shardTraceLines = plugin.deathDropTraceLines = 4095;
            }
            Check(plugin.shardTraceLines==4096 && plugin.deathDropTraceLines==4096 && plugin.logged==2, "each channel consumes last line only once");
            Check(plugin.shardBurstBatch.Count==3 && plugin.deathDropBatch.Count==3, "all trace modes preserve facts");
        }
        public static int Main(){ShardCaptureAndReplay();PendingRecordsAndExpiry();SignedReplayDecode();TraceBudget();Console.WriteLine("SHARD_VERTICAL checks="+checks+" failures="+failures);return failures==0?0:1;}
    }
}
public static class StaticReferenceManager { public static List<DebrisObject> AllDebris=new List<DebrisObject>(); }
