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
$a = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../src') -Domain ActiveEffects
$t=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Split-Path $PSScriptRoot) 'EtgMultiplayerTeleporterPrototype.cs')
$m=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Split-Path $PSScriptRoot) 'EtgMultiplayerPlayerMeshes.cs')
$d=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Split-Path $PSScriptRoot) 'EtgMultiplayerRemoteDispersal.cs')
if ([regex]::Matches($d,'ResolveGenericBeamProjectileForDispersal\(gFrame\)').Count -ne 2) { throw 'Dispersal frame missing' }
if (!$a.Contains('!pair.Value.confirmed || pair.Value.escapeWorldPending')) { throw 'Pending answer evictable' }
$hostLoop=Part $a 'private IEnumerator HostEscapeWorldHalf(' "// The initiator's own body"
$confirm=Part $t 'private IEnumerator ConfirmTeleporterMovement(' 'public static bool TeleporterCooldownPrefix('
$entry=Part $m 'private struct GenericBeamAtlasEntry' 'private const float PersistentBeamMeshStaleSeconds'
$extract=Part $m 'private static bool SpriteDefMatchesFrameUv(' 'private void EnsureGlobalBeamAtlasIndex('
$resolve=Part $m 'private static bool BeamAtlasMissMatches(' 'private sealed class GenericBeamVisualHandle'
# Compile production methods with local game and transport doubles. No file output.
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
public class R39A {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
 class PendingActiveItemRequest { public uint ordinal=1; }
 class TeleporterUse { public bool Moved; }
 Dictionary<uint,TeleporterUse> teleporterUses=new Dictionary<uint,TeleporterUse>();
 int mySlot=1,sent; bool HasManualPeer=true;
 byte[] receipt;
 void SendActiveItemReceipt(PendingActiveItemRequest p,byte kind){Check(kind==1,"kind");sent++;receipt=new byte[]{kind};}
 byte[] ActiveItemAckLookup(int slot,uint ordinal){return receipt;}
 $confirm
 class Peer {public Guid incarnationId=Guid.NewGuid();}
 Peer peer=new Peer();
 bool TryPeerBySlot(int slot,out Peer p){p=peer;return peer!=null;}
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
 class ActiveItemAnswer {public bool escapeWorldPending=true,ownerAcked;}
 Dictionary<Guid,Dictionary<uint,ActiveItemAnswer>> activeItemAnswers=new Dictionary<Guid,Dictionary<uint,ActiveItemAnswer>>();
 int activeItemAnswerGeneration,resets,activeItemEscapeWorldHalves,activeItemEscapeProjectilesCleared,callbacks;
 class PlayerController {public enum EscapeSealedRoomStyle{TELEPORTER}}
 void EscapeWorldReset(RoomHandler r,PlayerController.EscapeSealedRoomStyle s){resets++;}
 class Projectile {
  public tk2dBaseSprite sprite;
  public T GetComponent<T>() where T:class{return sprite as T;}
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
 Map pickupWireMap;
 class PickupObjectDatabase {public static Gun GetById(int id){return null;}}
 class ProjectileModule {
  public List<Projectile> projectiles;
  public class ChargeProjectile {public Projectile Projectile;}
  public List<ChargeProjectile> chargeProjectiles;
 }
 class Volley {public List<ProjectileModule> projectiles;}
 class FireSubBeamSynergyProcessor {public Projectile SubBeamProjectile;}
 class Gun { public Volley Volley;public ProjectileModule DefaultModule;public T[] GetComponents<T>(){return null;} }
 List<Projectile> globalBeamAtlasPrefabs=new List<Projectile>();
 int scans;
 void EnsureGlobalBeamAtlasIndex(){scans++;}
 Dictionary<ulong,GenericBeamAtlasEntry> genericBeamAtlasCache=new Dictionary<ulong,GenericBeamAtlasEntry>();
 $entry
 $extract
 $resolve
 Projectile Atlas(float offset){
  tk2dSpriteDefinition def=new tk2dSpriteDefinition{uvs=new Vector2[]{new Vector2{x=offset},new Vector2{x=offset+0.25f,y=1}}};
  return new Projectile{sprite=new tk2dBaseSprite{Collection=new tk2dSpriteCollectionData{spriteDefinitions=new[]{def}}}};
 }
 void Set(CompatBeamMeshFrame f,float u){for(int i=0;i<4;i++)f.Vertices[i].U=u;}
 void Arrive(){callbacks++;}
 void Test(){
  GameManager.Instance=GameManager.Dungeon=GameManager.data=GameManager;
  RoomHandler from=new RoomHandler(),to=new RoomHandler();
  var answer=new ActiveItemAnswer();
  var table=new Dictionary<uint,ActiveItemAnswer>();
  activeItemAnswers[peer.incarnationId]=table;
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
  Check(ResolveGenericBeamProjectileForDispersal(f)==second,"dispersal first");
  Check(ResolveGenericBeamAtlas(0,0,f).SourceMaterial==second.sprite.Collection.spriteDefinitions[0].material,"draw");
  Set(f,.1f);
  Check(ResolveGenericBeamAtlas(0,0,f).SourcePrefab==first,"positive collision");
  Set(f,.9f);
  Check(ResolveGenericBeamProjectileForDispersal(f)==null,"miss");
  int before=scans;
  Check(ResolveGenericBeamProjectileForDispersal(f)==null && before==scans,"cached miss");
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
  Check(callbacks==1 && resets==1 && activeItemEscapeProjectilesCleared==1 && activeItemEscapeWorldHalves==1,"once");
  var stale=HostEscapeWorldHalf(from,to,1,1,Arrive);
  Check(stale.MoveNext(),"start stale");
  answer.escapeWorldPending=true;GameManager.room=to;activeItemAnswerGeneration++;
  Check(!stale.MoveNext() && resets==1,"generation");
  Console.WriteLine("PASS movement, late receipt, once-only cleanup, generation; dispersal/draw UV collisions; 10000 warm iterations: "+bytes+" B");
 }
 public static void Run(){new R39A().Test();}
}
"@
[R39A]::Run()
