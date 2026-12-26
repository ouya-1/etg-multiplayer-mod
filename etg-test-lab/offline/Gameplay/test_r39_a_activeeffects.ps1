#requires -Version 7
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function Part($src,$first,$next) {
    $i=$src.IndexOf($first)
    if ($i -lt 0) { throw $first }
    $j=$src.IndexOf($next,$i)
    if ($j -lt 0) { throw $next }
    $src.Substring($i,$j-$i)
}
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$domain = @(& (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Domain ActiveEffects -PathsOnly)
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles ($domain + @(
    (Resolve-EtgmSrc $root 'EtgMultiplayerItemSustainedTxns.cs')
    (Resolve-EtgmSrc $root 'EtgMultiplayerActiveEffectsState.cs')
    (Resolve-EtgmSrc $root 'EtgMultiplayerModNetworkHeartbeat.cs')
))
function Members($owner, $kind, [string[]]$names) {
    $sources = foreach ($name in $names) {
        (Get-TestMember -Index $index -TypeName $owner -Kind $kind -Name $name).Source
    }
    ($sources | Select-Object -Unique) -join [Environment]::NewLine
}
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$flow = 'EtgMultiplayer.ActiveItemAuthorityFlow'
$eviction = Members $flow Method EnsureActiveItemAnswerRoom
$flowRest = Members $flow Method @('PruneActiveItemAnswerOrder', 'TryPeerBySlot')
$hostMembers = @(
    (Members $plugin Field ActiveItemAnswerCapacityPerSlot)
    (Members $plugin NestedType AuthorityPeerView)
    (Members $plugin Property @('AuthorityState', 'AuthorityPeers'))
    (Members $plugin Method @('EnsureActiveItemAnswerRoom', 'TryPeerBySlot', 'AuthorityLogBoth'))
) -join [Environment]::NewLine
$capacityPort = Members "$plugin+AuthorityValues" Field ActiveItemAnswerCapacityPerSlot
$answerFields = Members "$plugin+ActiveItemAnswer" Field @('confirmed', 'escapeWorldPending', 'ownerAcked')
$peerFields = Members "$plugin+Peer" Field @('assignedSlot', 'incarnationId')
$stateFields = Members 'EtgMultiplayer.EtgMultiplayerActiveEffectsState' Field @(
    'activeItemAnswers', 'activeItemAnswerOrder', 'activeItemAnswerEvicted',
    'activeItemAnswerGeneration', 'activeItemEscapeWorldHalves', 'activeItemEscapeProjectilesCleared')
$world = [IO.File]::ReadAllText((Resolve-EtgmSrc $root 'EtgMultiplayerActiveEffectWorld.cs'))
$t=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerTeleporterPrototype.cs')
$meshIndex=New-TestInputIndex -SourceFiles (Resolve-EtgmSrc $root 'EtgMultiplayerPlayerMeshes.cs')
$meshMembers=$meshIndex.Compilation.SyntaxTrees.GetRoot().Members[0].Members.Where({$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}).Members
function MeshMembers([string[]]$names) {
    foreach ($name in $names) {
        $found=@($meshMembers.Where({$_.Identifier.ValueText -ceq $name}))
        if ($found.Count -ne 1) { throw "Missing or ambiguous PlayerMeshes member: $name" }
        $found[0].ToString()
    }
}
$d=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerRemoteDispersal.cs')
if (!$eviction.Contains('!pair.Value.confirmed || pair.Value.escapeWorldPending')) { throw 'Pending answer evictable' }
# Project the extracted world half through the existing synthetic native/game ports.
$hostLoop=(Part $world 'internal static IEnumerator HostEscapeWorldHalf(' "// The initiator's own body").Replace(
    'internal static IEnumerator HostEscapeWorldHalf(EtgMultiplayerPlugin host, ', 'private IEnumerator HostEscapeWorldHalf(').Replace(
    'EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;', '').Replace(
    'ActiveItemAuthorityFlow.TryPeerBySlot(host, ', 'TryPeerBySlot(').Replace(
    'host.AuthorityTryCoopPosition(', 'TryCoopPosition(').Replace(
    'host.AuthorityLogBoth(', 'AuthorityLogBoth(').Replace(
    'EtgMultiplayerPlugin.EscapeWorldReset(', 'EscapeWorldReset(').Replace(
    'EtgMultiplayerPlugin.EscapeWorldProjectiles(', 'EscapeWorldProjectiles(')
$confirm=Part $t 'private IEnumerator ConfirmTeleporterMovement(' 'public static bool TeleporterCooldownPrefix('
$atlas=(MeshMembers @('GenericBeamAtlasEntry','SpriteDefMatchesFrameUv','TryExtractAtlasFromProjectile','MatchesBeamAtlas',
    'BeamAtlasMissMatches','ResolveGenericBeamAtlas','ResolveGenericBeamProjectileForDispersal')) -join "`n"
# Compile production methods with local game and transport doubles. No file output.
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ActiveItemAnswer = R39AEscape.EtgMultiplayerPlugin.ActiveItemAnswer;
using Peer = R39AEscape.EtgMultiplayerPlugin.Peer;
using V = R39AEscape.EtgMultiplayerPlugin.AuthorityValues;
namespace EtgMultiplayer {
// Only the host fixture has a different namespace from the emitter's host below.
using EtgMultiplayerPlugin = R39AEscape.EtgMultiplayerPlugin;
internal struct PeerHandle {}
internal static class ActiveItemAuthorityFlow { $eviction
 $flowRest
}
internal sealed class EtgMultiplayerActiveEffectsState { $stateFields }
}
namespace R39AEscape {
using EtgMultiplayer;
public class EtgMultiplayerPlugin {
 internal static class AuthorityValues { $capacityPort }
 $hostMembers
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
 class PendingActiveItemRequest { public uint ordinal=1; }
 class TeleporterUse { public bool Moved; }
 Dictionary<uint,TeleporterUse> teleporterUses=new Dictionary<uint,TeleporterUse>();
 int mySlot=1,sent; bool HasManualPeer=true;
 byte[] receipt;
 void SendActiveItemReceipt(PendingActiveItemRequest p,byte kind){Check(kind==1,"kind");sent++;receipt=new byte[]{kind};}
 byte[] ActiveItemAckLookup(int slot,uint ordinal){return receipt;}
 $confirm
 internal sealed class Peer { $peerFields }
 readonly Peer peer=new Peer{assignedSlot=1,incarnationId=Guid.NewGuid()};
 readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
 struct Vector2 {public float x,y;public static Vector2 zero;public int ToIntVector2(){return 1;} public static bool operator !=(Vector2 a,Vector2 b){return a.x!=b.x;} public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x;} public override bool Equals(object o){return o is Vector2 && this==(Vector2)o;} public override int GetHashCode(){return x.GetHashCode();} }
 bool TryCoopPosition(int slot,out Vector2 p){p=new Vector2{x=1};return true;}
 class RoomHandler {
  public enum ActiveEnemyType{RoomClear}
  public bool HasActiveEnemies(ActiveEnemyType x){return true;}
  public bool EverHadEnemies;
 }
 class Manager {
  public Manager Instance,Dungeon,data;
  public RoomHandler room;
  public RoomHandler GetAbsoluteRoomFromPosition(int p){return room;}
 }
 Manager GameManager=new Manager();
 internal sealed class ActiveItemAnswer { $answerFields }
 readonly EtgMultiplayerActiveEffectsState activeEffectsState=new EtgMultiplayerActiveEffectsState();
 int resets,callbacks;
 class PlayerController {public enum EscapeSealedRoomStyle{TELEPORTER}}
 void EscapeWorldReset(RoomHandler r,PlayerController.EscapeSealedRoomStyle s){resets++;}
 class HammerOfDawnController {}
 class GameActorBleedEffect {public Projectile vfxExplosion;}
 class Projectile {
  public bool AppliesBleed; public GameActorBleedEffect bleedEffect;public HammerOfDawnController dawn;
  public tk2dBaseSprite sprite;
  public T GetComponent<T>() where T:class{return sprite as T ?? dawn as T;}
  public T GetComponentInChildren<T>(bool b) where T:class{return sprite as T;}
  public void DieInAir(){}
 }
 ReadOnlyCollection<Projectile> EscapeWorldProjectiles(RoomHandler r,PlayerController.EscapeSealedRoomStyle s){
   return new List<Projectile>{new Projectile()}.AsReadOnly();
 }
 string RoomName(RoomHandler r){return "";}
 void LogBoth(string s){}
 $hostLoop
 class Material {}
 class tk2dSpriteDefinition {public Material material=new Material();public Vector2[] uvs;}
 class tk2dSpriteCollectionData {public tk2dSpriteDefinition[] spriteDefinitions;}
 class tk2dBaseSprite {public tk2dSpriteCollectionData Collection;}
 struct CompatBeamVertex {public float U,V;}
 struct Header {public ushort WireGunId,SpriteId;}
 class CompatBeamMeshFrame {public Header Header;public CompatBeamVertex[] Vertices=new CompatBeamVertex[4];public int VertexCount=4;}
 class Map {public int FromWirePickupId(ushort id){return -1;}}
 Map pickupWireMap=new Map();
 static class Time {public static float unscaledTime;}
 class PickupObjectDatabase {public static Gun GetById(int id){return null;}}
 class ProjectileModule {
  public List<Projectile> projectiles;
  public class ChargeProjectile {public Projectile Projectile;}
  public List<ChargeProjectile> chargeProjectiles;
 }
 class Volley {public List<ProjectileModule> projectiles;}
 class FireSubBeamSynergyProcessor {public Projectile SubBeamProjectile;}
 class Gun { public Volley Volley;public ProjectileModule DefaultModule;public void GetComponents<T>(List<T> items){items.Clear();} }
 List<Projectile> globalBeamAtlasPrefabs=new List<Projectile>();
 int scans;
 bool globalBeamAtlasIndexBuilt;
 void EnsureGlobalBeamAtlasIndex(){scans++;globalBeamAtlasIndexBuilt=true;}
 GenericBeamAtlasEntry.Cache genericBeamAtlasCache=new GenericBeamAtlasEntry.Cache();
 $atlas
 Projectile Atlas(float offset){
  tk2dSpriteDefinition def=new tk2dSpriteDefinition{uvs=new Vector2[]{new Vector2{x=offset},new Vector2{x=offset+0.25f,y=1}}};
  return new Projectile{sprite=new tk2dBaseSprite{Collection=new tk2dSpriteCollectionData{spriteDefinitions=new[]{def}}}};
 }
 void Set(CompatBeamMeshFrame f,float u){for(int i=0;i<4;i++)f.Vertices[i].U=u;}
 void Arrive(){callbacks++;}
 void CheckAnswerAdmission(){
  var id=Guid.NewGuid();
  var table=new Dictionary<uint,ActiveItemAnswer>();
  var order=new Queue<uint>();
  activeEffectsState.activeItemAnswerOrder[id]=order;
  for(uint i=1;i<=ActiveItemAnswerCapacityPerSlot;i++){
   table.Add(i,new ActiveItemAnswer{confirmed=i==1,escapeWorldPending=i==1});
   order.Enqueue(i);
  }
  Check(!EnsureActiveItemAnswerRoom(id,table) && table.Count==ActiveItemAnswerCapacityPerSlot
   && order.Count==table.Count && activeEffectsState.activeItemAnswerEvicted==0,"pending/unconfirmed answers not evictable");
  table[3].confirmed=table[4].confirmed=true;
  Check(EnsureActiveItemAnswerRoom(id,table) && activeEffectsState.activeItemAnswerEvicted==1
   && table.Count==ActiveItemAnswerCapacityPerSlot-1 && table.ContainsKey(1) && table.ContainsKey(2)
   && !table.ContainsKey(3) && table.ContainsKey(4),"evict only oldest confirmed non-pending answer");
  uint next=1;
  foreach(uint ordinal in order){if(next==3)next++; Check(ordinal==next++,"surviving answer order");}
  Check(order.Count==table.Count,"pruned order size");
  Console.WriteLine("PASS authority: pending/unconfirmed pinned, oldest eligible reclaimed, order preserved; capacity="+ActiveItemAnswerCapacityPerSlot);
 }
 void Test(){
  CheckAnswerAdmission();
  peers.Add(new PeerHandle(),peer);
  Peer found;
  Check(!TryPeerBySlot(0,out found) && found==null && !TryPeerBySlot(2,out found) && found==null,"absent owner");
  GameManager.Instance=GameManager.Dungeon=GameManager.data=GameManager;
  RoomHandler from=new RoomHandler(),to=new RoomHandler();
  var answer=new ActiveItemAnswer{escapeWorldPending=true};
  var table=new Dictionary<uint,ActiveItemAnswer>();
  activeEffectsState.activeItemAnswers[peer.incarnationId]=table;
  var host=HostEscapeWorldHalf(from,to,1,1,Arrive);
  var duplicate=HostEscapeWorldHalf(from,to,1,1,Arrive);
  Check(host.MoveNext() && duplicate.MoveNext(),"start");
  table[1]=answer;
  GameManager.room=to;
  var use=new TeleporterUse();
  teleporterUses[1]=use;
  var confirm=ConfirmTeleporterMovement(new PendingActiveItemRequest(),use);
  Check(confirm.MoveNext() && confirm.Current==null && sent==0 && host.MoveNext(),"no scaled wait or early receipt");
  GameManager.room=from;
  var first=Atlas(0); var second=Atlas(.5f);
  globalBeamAtlasPrefabs.Add(first);globalBeamAtlasPrefabs.Add(second);
  var f=new CompatBeamMeshFrame();
  Set(f,.6f);
  var carrier=new Projectile{AppliesBleed=true,bleedEffect=new GameActorBleedEffect{vfxExplosion=second}};
  GenericBeamAtlasEntry dawnEntry;
  Check(!TryExtractAtlasFromProjectile(carrier,0,f,out dawnEntry),"unrelated bleed explosion");
  second.dawn=new HammerOfDawnController();
  Check(TryExtractAtlasFromProjectile(carrier,0,f,out dawnEntry) && dawnEntry.SourcePrefab==carrier,"Dawn source remains carrier");
  Check(ResolveGenericBeamProjectileForDispersal(f)==second,"dispersal first");
  Check(ResolveGenericBeamAtlas(0,0,f).SourceMaterial==second.sprite.Collection.spriteDefinitions[0].material,"draw");
  Set(f,.1f);
  Check(ResolveGenericBeamAtlas(0,0,f).SourcePrefab==first,"positive collision");
  Set(f,.9f);
  Check(ResolveGenericBeamProjectileForDispersal(f)==null,"miss");
  int before=scans;
  Check(ResolveGenericBeamProjectileForDispersal(f)==null && before==scans,"cached miss");
  Time.unscaledTime=1;
  Check(ResolveGenericBeamProjectileForDispersal(f)==null && scans>before,"expired miss retries unresolved art");
  Set(f,.6f);
  Check(ResolveGenericBeamProjectileForDispersal(f)==second,"negative collision");
  Check(ResolveGenericBeamAtlas(0,0,null).SourcePrefab==null,"no blind lookup");
  before=scans;
  long bytes=0;
  for(int pass=0;pass<2;pass++){
   long start=GC.GetAllocatedBytesForCurrentThread();
   for(int i=0;i<10000;i++){
    Check(host.MoveNext() && confirm.MoveNext(),"unresolved");
    Check(ResolveGenericBeamProjectileForDispersal(f)==second && ResolveGenericBeamAtlas(0,0,f).SourcePrefab==second,"warm");
   }
   bytes=GC.GetAllocatedBytesForCurrentThread()-start;
  }
  Check(scans==before && bytes==0,"warm allocation: "+bytes);
  Check(sent==0 && resets==0 && answer.escapeWorldPending,"delayed");
  use.Moved=true;
  Check(!confirm.MoveNext() && sent==1 && !teleporterUses.ContainsKey(1),"immediate movement receipt");
  answer.ownerAcked=true;
  Check(!host.MoveNext() && !duplicate.MoveNext() && !answer.escapeWorldPending,"late proof");
  Check(callbacks==1 && resets==1 && activeEffectsState.activeItemEscapeProjectilesCleared==1 && activeEffectsState.activeItemEscapeWorldHalves==1,"once");
  var stale=HostEscapeWorldHalf(from,to,1,1,Arrive);
  Check(stale.MoveNext(),"start stale");
  answer.escapeWorldPending=true;GameManager.room=to;activeEffectsState.activeItemAnswerGeneration++;
  Check(!stale.MoveNext() && resets==1,"generation");
  Console.WriteLine("PASS movement, late receipt, once-only cleanup, generation; dispersal/draw UV collisions; 10000 warm iterations: "+bytes+" B");
 }
 public static void Run(){new EtgMultiplayerPlugin().Test();}
}
}
"@
[R39AEscape.EtgMultiplayerPlugin]::Run()

# Execute the actual emitter and its four PlayerMeshes adapter members, not the relay fixture's no-op emitter.
$adapter=(MeshMembers @('RemoteDispersalMeshCount','CanEmitRemoteDispersal','ResolveRemoteDispersalProjectile','TryEmitStandardDispersal')) -join "`n"
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649,0414' -TypeDefinition @"
$d
namespace UnityEngine {
 public struct Vector3 {
  public static Vector3 back {get{return new Vector3(0,0,-1);}}
  public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;}
  public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
  public static Vector3 operator *(Vector3 a,float s){return new Vector3(a.x*s,a.y*s,a.z*s);}
  public static Vector3 Lerp(Vector3 a,Vector3 b,float t){return a*(1f-t)+b*t;}
 }
 public struct Color {public float r,g,b,a;}
 public struct Color32 { public Color32(byte r,byte g,byte b,byte a){} }
 public static class Mathf {
  public const float PI=(float)System.Math.PI;
  public static int Clamp(int i,int a,int b){return System.Math.Min(b,System.Math.Max(i,a));}
  public static int RoundToInt(float f){return (int)System.Math.Round(f);}
  public static float PerlinNoise(float x,float y){return 0f;}
  public static float Cos(float x){return (float)System.Math.Cos(x);}
  public static float Sin(float x){return (float)System.Math.Sin(x);}
 }
 public static class Random {public static float Range(float x,float y){return x;} public static Vector3 insideUnitSphere;}
 public class GameObject {}
 public class ParticleSystem {
  public struct Value {public float constant;public Color color;} public struct MainModule {public Value startSpeed,startSize,startLifetime,startColor;}
  public struct EmitParams {public Vector3 position,velocity;public float startSize,startLifetime;public Color32 startColor;}
  public MainModule main; public int count; public Vector3 last; public void Emit(EmitParams e,int n){count+=n;last=e.position;}
 }
}
namespace EtgMultiplayer {
 class GameOptions {public enum GenericHighMedLowOption{VERY_LOW,LOW,MEDIUM,HIGH} public GenericHighMedLowOption ShaderQuality;}
 static class GameManager {public static bool HasInstance=true;public static GameOptions Options=new GameOptions();}
 class BasicBeamController {public bool UsesDispersalParticles;public GameObject DispersalParticleSystemPrefab;public float DispersalDensity,DispersalMinCoherency,DispersalMaxCoherency;}
 class ReverseBeamController : BasicBeamController {public bool OnlyParticlesOnDestruction;}
 class TrailController : BasicBeamController {}
 class Projectile { public BasicBeamController basic;public ReverseBeamController reverse;
  public T GetComponent<T>() where T:class {return typeof(T)==typeof(BasicBeamController) ? basic as T : reverse as T;} }
 static class GlobalDispersalParticleManager {
  public static Dictionary<GameObject,ParticleSystem> PrefabToSystemMap=new Dictionary<GameObject,ParticleSystem>();
  public static GameObject fail; public static int errors;
  public static ParticleSystem GetSystemForPrefab(GameObject k){if(k==fail){errors++;throw new Exception("injected");}ParticleSystem s;
   if(!PrefabToSystemMap.TryGetValue(k,out s))PrefabToSystemMap[k]=s=new ParticleSystem();return s;}
 }
 struct CompatBeamVertex {public float X,Y,Z;}
 struct Header {public byte Flags; public float PosX,PosY,PosZ;}
 class CompatBeamMeshFrame {public CompatBeamVertex[] Vertices=new CompatBeamVertex[4];public int VertexCount=4;public Header Header;}
 static class CompatBeamMeshWire {public const byte FlagVisible=1;}
 class CompatBeamMeshReceiver {public CompatBeamMeshFrame current;public int collects;
  public void CollectActiveFrames(List<CompatBeamMeshFrame> frames){collects++;if(current!=null)frames.Add(current);} }
 class EtgMultiplayerPlugin {
  class Shot {public Vector3 position;public Projectile prefab;} class Renderer {public bool enabled;}
  private sealed class PlayerMeshFrame {public Shot shot;public Projectile sourcePrefab;public byte part;public Vector3[] vertices=new Vector3[4];public int vertexCount=4;}
  private sealed class RemotePlayerMesh {public PlayerMeshFrame frame;public Renderer renderer;public TrailController trailParticles;
   public int generation,uploadedGeneration,trailLimit,trailEmitted;}
  readonly List<KeyValuePair<ulong,RemotePlayerMesh>> scratchTeammateMeshSnapshot=new List<KeyValuePair<ulong,RemotePlayerMesh>>();
  readonly RemoteDispersalParticleEmitter emitter=new RemoteDispersalParticleEmitter(); readonly GameObject electric=new GameObject();
  Projectile generic;CompatBeamMeshFrame lastGeneric; bool allowed=true;
  bool CanCreateEnemyDummies(){return allowed;} GameObject ResolveDefaultElectricDispersalPrefab(){return electric;}
  Projectile ResolveProjectilePrefab(Shot s,object owner){return s.prefab;}
  Projectile ResolveGenericBeamProjectileForDispersal(CompatBeamMeshFrame frame){lastGeneric=frame;return generic;}
  $adapter
  void Add(byte part,Projectile p,bool visible){var f=new PlayerMeshFrame{shot=new Shot{position=new Vector3(11,3,0),prefab=p},part=part};
   scratchTeammateMeshSnapshot.Add(new KeyValuePair<ulong,RemotePlayerMesh>(0,new RemotePlayerMesh{frame=f,renderer=new Renderer{enabled=visible}}));}
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
  internal void Test(){
   var standard=new GameObject();var gp=new GameObject();var end=new GameObject();
   var s=new Projectile{basic=new BasicBeamController{UsesDispersalParticles=true,DispersalParticleSystemPrefab=standard}};
   generic=new Projectile{basic=new BasicBeamController{UsesDispersalParticles=true,DispersalParticleSystemPrefab=gp}};
   var rev=new Projectile{reverse=new ReverseBeamController{UsesDispersalParticles=true,DispersalParticleSystemPrefab=end,OnlyParticlesOnDestruction=true}};
   Add(1,s,true);Add(33,null,true);Add(1,s,false);Add(1,rev,true);
   var g=new CompatBeamMeshFrame{Header=new Header{Flags=1,PosX=19,PosY=5}};var receiver=new CompatBeamMeshReceiver{current=g};
   var systems=GlobalDispersalParticleManager.PrefabToSystemMap;
   GameManager.Options.ShaderQuality=GameOptions.GenericHighMedLowOption.LOW;emitter.Tick(this,receiver);
   GameManager.Options.ShaderQuality=GameOptions.GenericHighMedLowOption.HIGH;allowed=false;emitter.Tick(this,receiver);allowed=true;
   Check(receiver.collects==0 && systems.Count==0,"dispersal admission");
   emitter.Tick(this,receiver);Check(systems[standard].count==8 && systems[electric].count==8 && systems[gp].count==8
    && !systems.ContainsKey(end) && lastGeneric==g && systems[standard].last.x==11 && systems[gp].last.x==19,"mixed budget, visibility, origins");
   lastGeneric=null;generic=rev;emitter.TryEmitGenericDestructionBurst(this,g,.36f);emitter.TryEmitDestructionBurst(this,rev,new Vector3(),new Vector3[4],4,-.1f);
   Check(!systems.ContainsKey(end),"burst age");emitter.TryEmitGenericDestructionBurst(this,g,.35f);emitter.TryEmitDestructionBurst(this,rev,new Vector3(),new Vector3[4],4,0f);
   Check(lastGeneric==g && systems[end].count==4,"generic frame and inclusive burst boundaries");
   var hidden=scratchTeammateMeshSnapshot[2].Value;var trail=new GameObject();
   hidden.trailParticles=new TrailController{DispersalParticleSystemPrefab=trail};hidden.generation=1;hidden.trailLimit=3;
   Check(!TryEmitStandardDispersal(emitter,2,8,true) && !systems.ContainsKey(trail),"stale trail generation");
   hidden.uploadedGeneration=1;
   Check(TryEmitStandardDispersal(emitter,2,8,true) && !TryEmitStandardDispersal(emitter,2,8,true) && systems[trail].count==3,"trail emission limit");
   var bad=new EtgMultiplayerPlugin();var trap=new GameObject();bad.Add(1,new Projectile{basic=new BasicBeamController{UsesDispersalParticles=true,DispersalParticleSystemPrefab=trap}},true);
   GlobalDispersalParticleManager.fail=trap;for(int i=0;i<6;i++)bad.emitter.Tick(bad,null);
   Check(GlobalDispersalParticleManager.errors==5,"breaker threshold");emitter.Tick(this,receiver);Check(systems[standard].count==16,"independent emitter");
   GlobalDispersalParticleManager.fail=null;bad.emitter.Clear();bad.emitter.Tick(bad,null);Check(systems[trap].count==8,"clear reopens breaker");
  }
 }
 public static class DispersalW4Probe {public static void Run(){new EtgMultiplayerPlugin().Test();}}
}
"@
[EtgMultiplayer.DispersalW4Probe]::Run()
'PASS W4-05: actual emitter + adapter, standard/chain/generic visibility and origins, burst age bounds, per-instance breaker and reset'
