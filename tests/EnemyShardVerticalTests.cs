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
    public partial class EtgMultiplayerPlugin
    {
        public static class WireProtocol { public const uint Magic=0x4D475445;public const int MaxInnerPayload=1164; }
        private static EtgMultiplayerPlugin Instance;
        private bool hosting=true;
        private readonly HashSet<int> shardCaptureBeforeIds=new HashSet<int>();
        private readonly Dictionary<int,ushort> shardDeathWireIds=new Dictionary<int,ushort>();
        private SpawnShardsOnDeath shardCaptureOwner; private bool shardCaptureActive;
        private long shardCapTruncated,shardBurstsCaptured,shardReplayMissing,shardReplays;
        private int shardReplayFrameMax;
        private int EnemyIdForActor(AIActor actor){return -1;}
        private UnityEngine.Vector3 ShardTriggerForce(DebrisObject d){return d.lastForce;}
        private void CaptureShardRecord(EnemyShardBurstRecord record){captured=record;}
        private void FlushShardBurstBatch(){}
        private void LogShardCaptureOnce(int n){}
        private void ShardTrace(string s){}
        private string ShardGuidFor(ushort id){return "fixture";}
        private static uint ShardClock(){return 0;}
        private AIActor ShardPrefabFor(ushort id){return prefab;}
        private AIActor prefab;
        private static EnemyShardBurstRecord captured;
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
            byte cc,oo; bool slot=p.ResolveShardSlot(actor.shards,StaticReferenceManager.AllDebris[0],1,out cc,out oo);
            Check(captured!=null,"real postfix captures new debris");
            if(captured==null)return;
            Check(captured.forceX==125&&captured.forceY==-50,"original horizontal quantization preserved");
            Check(captured.forceZ==150,"real capture preserves vertical Trigger force");
            Check(captured.additionalHeightBoost==-3000,"real capture retains native negative additional height boost");
            byte[] packet=BuildEnemyShardBurstPacket(94,new List<EnemyShardBurstRecord>{captured},0,1);
            Check(packet.Length==36,"record size and datagram layout grow by four bytes");
            EnemyShardBurstRecord decoded=new EnemyShardBurstRecord();
            Check(ReadEnemyShardBurstRecord(packet,0,decoded),"actual reader decodes record");
            EnemyShardBurstPending pending=new EnemyShardBurstPending();
            pending.id=decoded.id;pending.cluster=decoded.cluster;pending.objectIndex=decoded.objectIndex;
            pending.forceX=decoded.forceX;pending.forceY=decoded.forceY;pending.forceZ=decoded.forceZ;
            pending.spawnX=decoded.spawnX;pending.spawnY=decoded.spawnY;pending.height=decoded.height;pending.additionalHeightBoost=decoded.additionalHeightBoost;pending.hostFrame=decoded.hostFrame;pending.hostUtcMs=decoded.hostUtcMs;
            EnemyShardBurstRecord retry=PendingToRecord(pending);
            Check(retry.forceZ==150,"pending copy retains vertical force");
            Check(retry.additionalHeightBoost==-3000,"pending copy retains signed height boost");
            replayed=new DebrisObject();replayed.gameObject.sprite=new tk2dSprite();
            replayed.gameObject.debris=replayed;
            UnityEngine.GameObject template=replayed.gameObject;cluster.clusterObjects[0]=replayed;
            p.ReplayShardRecord(retry,true);
            Check(Math.Abs(replayed.lastForce.z-1.5f)<.001f,"actual replay passes captured vertical Trigger force");
            Near(replayed.lastHeight,.25f,"existing spawn height preserved");Near(replayed.lastAngular,1f,"existing rotation preserved");
            Array.Copy(BitConverter.GetBytes((ushort)1),0,packet,34,2);
            Check(!ValidateEnemyShardBurst(packet,94),"unused tail two bytes remain required zero");
        }
        public static int Main(){ShardCaptureAndReplay();Console.WriteLine("SHARD_VERTICAL checks="+checks+" failures="+failures);return failures==0?0:1;}
    }
}
public static class StaticReferenceManager { public static List<DebrisObject> AllDebris=new List<DebrisObject>(); }
namespace EtgMultiplayer { public static class EnemyDeathDropWire {
 public static float HeightUnits=1000f;
 public static ushort QuantizeHeight(float value){return (ushort)Math.Max(0,Math.Min(60000,(int)Math.Round(value*HeightUnits)));}
 public static short QuantizeAdditionalHeightBoost(float value){return (short)Math.Max(-32000,Math.Min(32000,(int)Math.Round(value*HeightUnits)));}
} }
