$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$dir=Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies'
$source=Get-Content -Raw (Join-Path $dir 'EtgMultiplayerCorpses.cs')
$hostFile=Get-Content -Raw (Join-Path $dir 'EtgMultiplayerNativeCorpseCapture.cs')
if($source -match 'partial class EtgMultiplayerPlugin' -or $source -notmatch 'internal sealed class CorpseReplication') {throw 'Expected standalone service'}
$begin=$hostFile.IndexOf('// Preserve reflection-facing collection fields')
if($begin -lt 0){throw 'Expected compatibility host'}
# Compile all production replication methods and the actual host state/forwarders. Only Unity,
# transport, and sibling plugin subsystems are fakes; no saved game or native process is involved.
$bridges='namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { '+$hostFile.Substring($begin)
$fixture=@'
namespace UnityEngine {
public struct Vector2 {
 public float x,y; public Vector2(float a,float b){x=a;y=b;}
 public float sqrMagnitude{get{return x*x+y*y;}} public float magnitude{get{return (float)Math.Sqrt(sqrMagnitude);}}
 public static Vector2 operator-(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
 public static Vector2 operator*(Vector2 a,float b){return new Vector2(a.x*b,a.y*b);}
 public static Vector2 operator/(Vector2 a,float b){return a*(1f/b);}
 public static implicit operator Vector2(Vector3 a){return new Vector2(a.x,a.y);}
}
public struct Vector3 {
 public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;}
 public float sqrMagnitude{get{return x*x+y*y+z*z;}}
 public static Vector3 operator-(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
}
public class Object{public static void Destroy(object o){}}
public class Transform{public Vector3 position;}
public class GameObject{public Transform transform=new Transform();public DebrisObject Debris=new DebrisObject(); public int GetInstanceID(){return GetHashCode();} public T GetComponent<T>() where T:class {return Debris as T;}}
public static class Mathf{public static int Clamp(int v,int a,int b){return Math.Max(a,Math.Min(b,v));}public static int RoundToInt(float v){return (int)Math.Round(v);}public static float Max(float a,float b){return Math.Max(a,b);}}
public static class Time{public static float unscaledTime;}
}
public sealed class Spec {public void Reinitialize(){}}
public sealed class DebrisObject {public int kicks;public bool IsCorpse=true;public Vector3 m_currentPosition,UnadjustedDebrisPosition;public Spec specRigidbody;public void ApplyVelocity(Vector2 v){kicks++;}public void ClearVelocity(){}}
public class AIActor{public Transform transform=new Transform();}
public static class SpawnManager {public static bool Despawn(GameObject go){return true;}}
public static class StaticReferenceManager {public static List<GameObject> AllCorpses=new List<GameObject>();}
namespace EtgMultiplayer{
public struct PeerHandle{}
public enum SendResult { Sent, BufferConsumed, Failed }
public static class WireProtocol {public const int MaxInnerPayload=1024; public const uint Magic=1234;}
public static class ProjectileWire {
 public static void WriteUInt16(byte[] b,int i,ushort v){b[i]=(byte)v;b[i+1]=(byte)(v>>8);}
 public static void WriteUInt32(byte[] b,int i,uint v){WriteUInt16(b,i,(ushort)v);WriteUInt16(b,i+2,(ushort)(v>>16));}
}
public partial class EtgMultiplayerPlugin {
 internal const int MaxPeers=3; const float PeerTimeout=8f;const byte ProtocolRevision=255;
 internal sealed class Peer {public int assignedSlot;public uint originBinding,connectionGeneration;public float lastRx;}
 sealed class EnemyVfxDyingBody{public AIActor actor;}
 sealed class F {public int phase;}
 sealed class G {public bool worldStarted;public F frame;}
 G gunSoulReset; Dictionary<ushort,EnemyVfxDyingBody> enemyVfxDying=new Dictionary<ushort,EnemyVfxDyingBody>();
 Dictionary<PeerHandle, Peer> peers=new Dictionary<PeerHandle, Peer>();
 Dictionary<ushort,object> nativeCorpseOwners=new Dictionary<ushort,object>();
 bool hosting=true,sessionStarted=true,HasManualPeer=true,TransportReady=true;byte mySlot=1;uint currentEnvelopeBinding=3;PeerHandle manualPeer;
 List<byte[]> sent=new List<byte[]>();void RememberNativeCorpseOwner(ushort id){}void RegisterGullOutroReplica(int id,GameObject go){}
 bool RegisterGullOutroSource(int id,GameObject go){return true;}void ResetNativeCorpseCapture(){}void ClearGullOutro(){}void PruneNativeCorpseOwners(){}void LogBoth(string s){}
 uint LocalOriginBinding(){return 3u;}ushort CurrentWorldFloor(){return 4;}bool PeerSendable(PeerHandle h){return true;}
 void BroadcastWorldPacket(byte[] b){sent.Add((byte[])b.Clone());}AIActor EnemyVfxDyingBodyFor(ushort id){return null;}
 SendResult TrySendWorldPacketToPeer(byte[] data,PeerHandle h){sent.Add((byte[])data.Clone());return SendResult.Sent;}
 static bool IsFinite(float f){return !float.IsNaN(f)&&!float.IsInfinity(f);}
 static void Check(bool ok,string s){if(!ok)throw new Exception(s);}
 public static void TestCorpseFlow(){
  var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
  var peer=new Peer{assignedSlot=1,originBinding=3,connectionGeneration=1};var ga=new GameObject();var gb=new GameObject();
  a.corpseObjectByEntity[7]=ga;b.corpseObjectByEntity[7]=gb;byte[] kick=new byte[14];kick[5]=1;kick[6]=1;kick[8]=7;kick[10]=20;
  a.HandleCorpseKick(kick,peer);a.HandleCorpseKick(kick,peer);Check(ga.Debris.kicks==1&&gb.Debris.kicks==0,"duplicate/isolation");
  b.HandleCorpseKick(kick,peer);Check(gb.Debris.kicks==1,"independent kick ledger");kick[6]=2;a.HandleCorpseKick(kick,peer);Check(a.corpseKicksReceived==2,"short kick rejected");
  var fa=new GameObject();var fb=new GameObject();byte[] state=new byte[20];state[5]=1;state[6]=2;state[8]=4;state[10]=5;state[14]=8;state[16]=30;state[18]=40;
  a.HandleCorpseState(state);b.HandleCorpseState(state);a.RegisterCorpseFollower(8,fa);b.RegisterCorpseFollower(8,fb);Check(fa.transform.position.x==3&&fb.transform.position.y==4,"late follower alignment");
  state[10]=4;state[16]=50;a.HandleCorpseState(state);Check(fa.transform.position.x==3,"stale sample");
  byte[] remove=new byte[10];remove[6]=1;remove[8]=8;a.HandleCorpseRemove(remove);a.HandleCorpseRemove(remove);
  Check(a.corpsesState.corpseFollowersRemoved==1&&b.corpseFollowers.ContainsKey(8),"duplicate removal/isolation");
  var ids=new List<ushort>();for(ushort i=0;i<121;i++)ids.Add(i);Check(a.SendCorpseRemovalIds(ids)==121,"removal count");
  Check(a.sent.Count==2&&a.sent[0].Length==248&&a.sent[1].Length==10&&a.sent[1][8]==120,"bounded packet bytes");
  Check(QuantiseCorpseVelocity(9000f)==32000&&QuantiseCorpsePosition(-2f)==-20,"quantization");
  a.ResetCorpseState("test");Check(a.corpseObjectByEntity.Count==0&&b.corpseObjectByEntity.Count==1,"isolated reset");
  b.ResetCorpseState("test");Check(b.corpseObjectByEntity.Count==0&&b.corpseFollowers.Count==0,"second reset");
 }
}}
'@
Add-Type -TypeDefinition ($source+[Environment]::NewLine+$bridges+[Environment]::NewLine+$fixture) -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::TestCorpseFlow()
'PASS T3-P3-W22-06'

