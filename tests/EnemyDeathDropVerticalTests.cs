using System;
using System.Collections.Generic;
namespace UnityEngine
{
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public class Object { public static void Destroy(object o){} }
    public sealed class GameObject
    {
        public string name="debris"; public DebrisObject debris; public HelmetController[] helmets;
        public T[] GetComponentsInChildren<T>(bool unused) where T:class { return typeof(T)==typeof(HelmetController)?helmets as T[]:new T[0]; }
        public T GetComponent<T>() where T:class{return debris as T;}
    }
    public static class SpawnManager
    {
        public static GameObject last;
        public static GameObject SpawnDebris(GameObject source,Vector3 p,Quaternion q){last=new GameObject{debris=source.debris,name=source.name};return last;}
    }
}
public sealed class AIActor { public UnityEngine.GameObject gameObject; }
public sealed class DebrisObject
{
    public UnityEngine.GameObject gameObject; public UnityEngine.Vector3 force; public float height,angular,additionalHeightBoost;
    public void Trigger(UnityEngine.Vector3 force,float height,float angular=1f){this.force=force;this.height=height;this.angular=angular;}
}
public sealed class HelmetController { public UnityEngine.GameObject helmetEffect; }
namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic=0x4D475445;public const int MaxInnerPayload=1164; }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class EnemyState { public UnityEngine.GameObject gameObject; }
        private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private static UnityEngine.GameObject bodyObject; private static AIActor bodyActor=new AIActor(); private long deathDropMissing,deathDropReplayed,deathDropBonesMissing,deathDropBonesReplayed;
        private AIActor DeathDropBodyFor(ushort id){bodyActor.gameObject=bodyObject;return bodyActor;}
        private UnityEngine.GameObject BonePrefabAt(AIActor body,int index){return body.gameObject;}
        private List<DebrisObject> FlattenDebrisSources(AIActor body){return new List<DebrisObject>{body.gameObject.debris};}
        private static int checks,failures;
        private static void Check(bool ok,string label){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+label);}}
        private static void Near(float a,float b,string label){Check(Math.Abs(a-b)<.0001f,label);}
        private static EnemyDeathDropWire.Record Roundtrip(EnemyDeathDropWire.Record source)
        {
            byte[] data=EnemyDeathDropWire.Build(255,new[]{source},0,1);
            Check(data.Length==40,"record32 with new force/height fields and name at 28");
            Check(EnemyDeathDropWire.Valid(data,255),"valid revised packet");
            EnemyDeathDropWire.Record record;Check(EnemyDeathDropWire.TryRead(data,0,out record),"read record");
            return record;
        }
        private static void DebrisAndHelmet()
        {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin();
            DebrisObject debris=new DebrisObject();bodyObject=new UnityEngine.GameObject{debris=debris,name="debris"};debris.gameObject=bodyObject;bodyActor.gameObject=bodyObject;
            Console.WriteLine("body="+(p.DeathDropBodyFor(0)!=null)+" sources="+p.FlattenDebrisSources(bodyActor).Count+" hash="+EnemyDeathDropWire.NameHash(bodyObject.name));
            EnemyDeathDropWire.Record record=Roundtrip(new EnemyDeathDropWire.Record{kind=EnemyDeathDropWire.KindDebris,forceX=125,forceY=-50,forceZ=150,spawnX=32,spawnY=-16,height=1000,spin=100,additionalHeightBoost=30000,nameHash=EnemyDeathDropWire.NameHash("debris"),hostFrame=17,hostUtcMs=29});
            Check(record.forceZ==150&&record.additionalHeightBoost==30000&&record.hostFrame==17&&record.hostUtcMs==29,"all original times and new fields roundtrip");
            bool result=p.ReplayDeathDrop(record,true);
            Check(result,"debris replay succeeds");Near(debris.force.z,1.5f,"Trigger vertical force restored");Near(debris.force.y,-.5f,"horizontal force preserved");Near(debris.height,1f,"Trigger height restored");Near(debris.additionalHeightBoost,30f,"debris boost restored after Trigger");
            record=Roundtrip(new EnemyDeathDropWire.Record{kind=EnemyDeathDropWire.KindDebris,additionalHeightBoost=-3000,nameHash=EnemyDeathDropWire.NameHash("debris")});
            Check(record.additionalHeightBoost==-3000,"native negative launcher boost roundtrips");
            Check(p.ReplayDeathDrop(record,true),"negative launcher boost replays");Near(debris.additionalHeightBoost,-3f,"native negative launcher boost restored");
            debris.additionalHeightBoost=0;
            record=Roundtrip(new EnemyDeathDropWire.Record{kind=EnemyDeathDropWire.KindHelmet,forceZ=100,additionalHeightBoost=5000,nameHash=EnemyDeathDropWire.NameHash("debris"),height=750,spin=100});
            bodyObject.helmets=new[]{new HelmetController{helmetEffect=new UnityEngine.GameObject{debris=debris}}};
            Check(p.ReplayDeathDrop(record,true),"helmet replay succeeds");Near(debris.force.z,1f,"helmet actual z retained");Near(debris.additionalHeightBoost,0f,"helmet boost unchanged by generic launcher field");
            record=Roundtrip(new EnemyDeathDropWire.Record{kind=EnemyDeathDropWire.KindSpawnBones,forceZ=200,additionalHeightBoost=7000,nameHash=EnemyDeathDropWire.NameHash("debris"),height=900});
            Check(p.ReplayDeathDrop(record,true),"bone replay succeeds");Near(debris.force.z,2f,"bone vertical force retained");Near(debris.additionalHeightBoost,0f,"bone boost unchanged");
            byte[] old=EnemyDeathDropWire.Build(255,new[]{new EnemyDeathDropWire.Record{kind=1,nameHash=1}},0,1);
            byte[] truncated=new byte[36];Array.Copy(old,0,truncated,0,36);
            Check(!EnemyDeathDropWire.Valid(truncated,255),"old 28-byte record is not half-decoded");
        }
        public static int Main(){DebrisAndHelmet();Console.WriteLine("DEATHDROP_VERTICAL checks="+checks+" failures="+failures);return failures==0?0:1;}
    }
}
