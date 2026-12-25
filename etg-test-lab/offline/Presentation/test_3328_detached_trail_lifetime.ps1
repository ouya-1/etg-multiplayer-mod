# #3328: run from a clean PowerShell process. No installed game assemblies or engine.
$ErrorActionPreference='Stop'
$root=Resolve-Path (Join-Path $PSScriptRoot '../../..')
$p=[IO.File]::ReadAllText((Join-Path $root 'src/Presentation/EtgMultiplayerPlayerMeshes.cs'))
$d=[IO.File]::ReadAllText((Join-Path $root 'src/Diagnostics/EtgMultiplayerPerfSwitches.cs'))
function Block([string]$s,[string]$sig){
 $i=$s.IndexOf($sig,[StringComparison]::Ordinal); if($i -lt 0){throw "missing $sig"}
 $j=$s.IndexOf('{',$i);$n=0
 for($k=$j;$k -lt $s.Length;$k++){if($s[$k] -eq '{'){$n++};if($s[$k] -eq '}'){$n--;if(!$n){return $s.Substring($i,1+$k-$i)}}}
 throw "unterminated $sig"
}
function Slice($s,$start,$end){$i=$s.IndexOf($start);if($i -lt 0){throw $start};$j=$s.IndexOf($end,$i);if($j -lt 0){throw $end};return $s.Substring($i,$j-$i)}
$legacy=Block $p 'private void DiscoverLocalPlayerMeshes()'
$p2=Block $d 'private void DiscoverLocalPlayerMeshesListReuse()'
# Extract the real two scan loops using their matching brace; ignore surrounding unrelated scans.
$scan1=Block $legacy 'foreach (KeyValuePair<TrailController, PlayerTrailSource> pair'
$scan2=Block $p2 'foreach (KeyValuePair<TrailController, PlayerTrailSource> pair'
$registry=Block $p 'private void DiscoverLocalPlayerMeshesFromRegistry'
$unsee=Slice $registry 'foreach (LocalPlayerMesh mesh in localPlayerMeshes.Values)' 'localBeamPruneScratch.Clear();'
$prune=$registry.Substring($registry.IndexOf('scratchMeshSnapshot.Clear();',[StringComparison]::Ordinal))
$prod=@(Block $p 'private sealed class LocalPlayerMesh';Block $p 'private sealed class PlayerTrailSource';Block $p 'private static bool SameTrailBinding';Block $p 'private void CaptureRegisteredPlayerTrail';Block $p 'private void ForgetReusedPlayerMeshes';Block $p 'private void ForgetLocalPlayerMesh';Block $d 'private void PerfP2ForgetTrailSprites';Block $p 'private enum LocalMeshRead';Block $p 'private static LocalMeshRead ReadPlayerMeshLifetime';Block $p 'private static bool ValidQuadPattern';Block $p 'private static bool ReadQuadPattern';Block $p 'private static bool ReadLocalPlayerMesh';Block $p 'private bool HandlePlayerMeshEnds') -join [Environment]::NewLine
$prod+=[Environment]::NewLine+((@(Block $p 'public static void PlayerTrailStarting';Block $p 'private int ResolveAttachedTrailPart';Block $p 'private static bool ProvenTrailBeamChild';Block $p 'private bool TrailScopeCurrent';Block $p 'private bool TrailBorrowCurrent';Block $p 'public static void PlayerTrailStarted') -join [Environment]::NewLine).Replace('public static void','private static void'))
$native=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerProjectileNativeCapture.cs'))
if(!(Block $native 'private void OnNetworkProjectileDestroyed').Contains('ForgetDestroyedPlayerShot(projectile);')){throw 'Missing real destroy callback notification'}
$prod+=[Environment]::NewLine+(Block $p 'private void ForgetDestroyedPlayerShot')
$shots=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs'))
$prod += [Environment]::NewLine + ((@(Block $shots 'private static bool SameBoundTrailArt';Block $shots 'private static void BindRegisteredTrailArt';Block $shots 'private static void ReadLocalPlayerShot') -join [Environment]::NewLine))
$cap=Block $p 'private void CaptureLocalPlayerMeshInternal'
$beamPolicy=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatBeamRelay.cs'))
$late=Slice $p 'if (endedPlayerMeshes.Contains(key)) return true;' 'PlayerMeshFrame pending, superseded'
$ttl=Slice $p 'float staleLimit = pair.Value.isPersistentBeam' 'else if (pair.Value.renderer'
$pre=@'
using System;using System.Collections.Generic;
public class Trail3328 {
 class Obj {public Transform transform {get{return gameObject.transform;}} public G gameObject;public T GetComponent<T>() where T:class {return gameObject==null?null:gameObject.Get<T>();}}
 class G {public Transform transform; public G(){transform=new Transform{go=this};} public Renderer independent; public SpeculativeRigidbody body; public bool activeInHierarchy=true;public byte layer;public MeshFilter filter;public tk2dBaseSprite sprite;public TrailController trail;public BeamController beam;public T Get<T>() where T:class{return body as T ?? filter as T ?? sprite as T ?? trail as T ?? beam as T;}}
 class Projectile:Obj{public bool dead; public static bool operator ==(Projectile a,Projectile b){if(ReferenceEquals(a,b))return true;if(ReferenceEquals(a,null))return b.dead;if(ReferenceEquals(b,null))return a.dead;return false;} public static bool operator !=(Projectile a,Projectile b){return !(a==b);} public override bool Equals(object o){return ReferenceEquals(this,o);} public override int GetHashCode(){return base.GetHashCode();} public tk2dBaseSprite cached;public Color32 DefaultTintColor;public bool HasDefaultTint;public G child;public SpeculativeRigidbody specRigidbody;public object Owner;public bool shadow;public void GetComponentsInChildren<T>(bool inactive,List<T> into) where T:class {into.Clear();var root=GetComponent<T>();if(root!=null)into.Add(root);if(gameObject!=null && gameObject.independent is T)into.Add(gameObject.independent as T);if(child!=null && child.Get<T>()!=null)into.Add(child.Get<T>());}} class SpeculativeRigidbody:Obj{public Vector2 Velocity;public Projectile projectile;}
 class TrailController:Obj{public SpeculativeRigidbody specRigidbody; public bool UsesDispersalParticles; public G DispersalParticleSystemPrefab;}
 class tk2dSpriteCollectionData{public string name;public int GetInstanceID(){return 1;}} static readonly tk2dSpriteCollectionData fixtureCollection=new tk2dSpriteCollectionData();
 class BeamController{} class TrackedLocalBeam{public Projectile projectile;public tk2dBaseSprite bodySprite;public BeamController beam=new BeamController();public bool isSubBeam,resolvedOnce;public NetworkProjectile cachedDesc;} static int PrimaryBeamType(BeamController beam){return beam==null?0:1;}
 class tk2dBaseSprite:Obj {public Vector2 scale;public bool FlipX,FlipY,IsPerpendicular;public float HeightOffGround;public Renderer renderer=new Renderer();public int spriteId;public Color32 color;public tk2dSpriteCollectionData Collection=fixtureCollection;}
 class Renderer{public G gameObject;public bool hasGeometry=true,enabled=true;public string sortingLayerName;public short sortingOrder;public Material sharedMaterial=new Material();}
 class Material{public Shader shader=new Shader();public bool HasProperty(string n){return false;}public float GetFloat(string n){return 0;}public Color GetColor(string n){return new Color();}}class Shader{public string name;}
 struct Vector3{public float x,y,z;public static Vector3 operator -(Vector3 a,Vector3 b){return a;}}struct Vector2{public float x,y;public Vector2(float a,float b){x=a;y=b;}public static Vector2 zero;public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}public static Vector2 operator *(Vector2 a,float b){return new Vector2(a.x*b,a.y*b);}}struct Color32{}struct Color{public static Color32 white;public static implicit operator Color(Color32 c){return new Color();}}
 class Transform {public Transform parent; public G go;public T GetComponent<T>() where T:class{return go.Get<T>();}public bool IsChildOf(Transform a){return this==a || (parent!=null && parent.IsChildOf(a));}public Vector3 position,eulerAngles,lossyScale;public Vector3 TransformPoint(Vector3 a){return a;}}
 enum MeshTopology{Triangles,Lines} class MeshFilter:Obj{public Mesh sharedMesh=new Mesh();}
 class Mesh{public int subMeshCount=1,vertexCount=8;public int[] indices={0,1,2,2,1,3};public MeshTopology mode=MeshTopology.Triangles;public MeshTopology GetTopology(int i){return mode;}public void GetTriangles(List<int> v,int n){v.Clear();v.AddRange(indices);}public void GetVertices(List<Vector3> v){v.Clear();for(int i=0;i<vertexCount;i++)v.Add(new Vector3());}public void GetColors(List<Color32> v){v.Clear();}public void GetUVs(int n,List<Vector2> v){v.Clear();for(int i=0;i<vertexCount;i++)v.Add(new Vector2());}}
 class Mathf{public static int Clamp(int a,int b,int c){return Math.Min(c,Math.Max(b,a));}public static float Min(float a,float b){return Math.Min(a,b);}public static float Abs(float a){return Math.Abs(a);}}
 static class Time{public static float unscaledTime,timeScale=1;}static class BraveTime{public static float DeltaTime=0.016f;}const ushort NoRemoteGun=65535;const int PlayerShotTerminalReplay=0x10;static class TeamEntryWire{public static readonly bool AssociationTransportReady=true;}static class CompatShotShell{public const byte Kind=250;}static List<Renderer> playerShotBodyRenderers=new List<Renderer>(); static bool PlayerShotRendererHasGeometry(Renderer r){return r.hasGeometry;}
 class GameManager{public static readonly GameManager Instance=new GameManager();public object PrimaryPlayer=new object();}
 static Trail3328 Instance;
 class Scope {public Guid Session=Guid.NewGuid();public uint Epoch=1,binding=1;public uint LocalBinding(){return binding;}public int Slot,Floor;public object Lifetime;public bool Client,Blocked;}
 readonly Scope scopeFixture=new Scope();Scope ShotLeasePort{get{scopeFixture.Lifetime=playerShotLifetime;return scopeFixture;}}
 bool sessionStarted=true;bool LocalVitalsReady(){return true;}object playerShotLifetime=new object();readonly PlayerTrailSource.ByOwner startingTrails=new PlayerTrailSource.ByOwner();bool shadowDraw;static bool IsShadowProjectile(Projectile p){return p.shadow;}bool ShadowDrawsPlayerShot(object o,Projectile p){return shadowDraw;}
 class PlayerShot{public float height;public Color32 color;public NetworkProjectile frame;public ulong productionLease;public bool shell,fallbackFormat,fallbackEligible;public tk2dBaseSprite sampledTrailArt,boundTrailArt;}
 readonly Dictionary<Projectile,PlayerShot> localPlayerShots=new Dictionary<Projectile,PlayerShot>();
 class NetworkProjectile{public float angle;public Vector2 velocity,scale;public Projectile projectile;public byte flags;public int owner;public byte kind,module,variant;public ushort template,spriteId;public uint id,sequence;public float lastPacket;public Vector3 position;}
 class PlayerMeshFrame{public NetworkProjectile shot=new NetworkProjectile();public bool primaryBeam;public ushort pattern;public byte part,flags,layer,shader;public int vertexCount,pendingBytes;public short order;public Vector3[] vertices;public Vector2[] uv;public Color32[] colors;public float emission,blackBullet,emissiveColorPower;public Color tint;}
 class RemotePlayerMesh{public PlayerMeshFrame frame;public bool isPersistentBeam;}
 class CompatBeamMeshFrame{} class GR{public bool TryGetActiveFrameWithLastPacket(ulong k,out CompatBeamMeshFrame f,out float t){t=0;f=null;return false;}public void EndBeam(int s,uint i){}}
 class Emitter{public void TryEmitGenericDestructionBurst(params object[] o){}public void TryEmitDestructionBurst(params object[] o){}}
 GR genericBeamReceiver;Emitter remoteDispersalEmitter=new Emitter();Projectile ResolvePlayerShotPrefab(NetworkProjectile n){return null;}
 // This legacy transport fixture has no negotiated body; observe its end callback.
 void SetTrailMeshDisplay(int slot,uint id,bool draw,bool terminal){if(draw || !terminal)throw new Exception("unexpected draw from mesh end");}
 class PlayerShotOwnerLease{} bool TryPlayerShotOwner(int s,int f,int b,out PlayerShotOwnerLease l){l=new PlayerShotOwnerLease();return true;}
 bool IsClient;int MaxPeers=4,mySlot,myFloor,hostFloorCounter,currentEnvelopeBinding,pendingPlayerMeshBytes,supersededPlayerMeshBytes;
 Dictionary<ulong,PlayerMeshFrame> pendingPlayerMeshes=new Dictionary<ulong,PlayerMeshFrame>(),supersededPlayerMeshes=new Dictionary<ulong,PlayerMeshFrame>();
 Dictionary<ulong,RemotePlayerMesh> teammateMeshes=new Dictionary<ulong,RemotePlayerMesh>();HashSet<ulong> endedPlayerMeshes=new HashSet<ulong>();
 ulong PlayerShotKey(int s,uint id){return ((ulong)s<<32)|id;}void ReturnPlayerMeshFrame(PlayerMeshFrame f){}void DestroyPlayerMesh(ulong k){teammateMeshes.Remove(k);}
 static List<int> playerMeshIndices=new List<int>();static List<Vector2> playerMeshUvs=new List<Vector2>();static List<Color32> playerMeshColors=new List<Color32>();static List<Vector3> playerMeshVertices=new List<Vector3>();
 const byte PlayerMeshFlagPrimaryBeam=16;const int MaxPlayerMeshVertices=512,MaxLiveBeamChildren=12;static bool IsFinite(float a){return !float.IsNaN(a)&&!float.IsInfinity(a);}
 LocalPlayerMesh.Registry localPlayerMeshes=new LocalPlayerMesh.Registry();PlayerTrailSource.Registry localPlayerTrails=new PlayerTrailSource.Registry();
 List<KeyValuePair<MeshFilter,LocalPlayerMesh>> scratchMeshSnapshot=new List<KeyValuePair<MeshFilter,LocalPlayerMesh>>();Stack<LocalPlayerMesh> recycledBeamMeshes=new Stack<LocalPlayerMesh>();
 Dictionary<uint,float> pendingPlayerMeshEnds=new Dictionary<uint,float>();bool perfP2Patched;int PerfP2MeshForgets,PerfP2ReuseInvalidations,meshQueuedSendBytes;float playerMeshTimer;void ReturnSendQueueBuffers(LocalPlayerMesh l){l.sendQueue.Clear();}
 class Cursor{uint id;public uint AllocateMeshId(){return ++id;}} Cursor playerMeshIdCursor=new Cursor();
 // Only engine/asset resolution is substituted. The real capture selects the encoding and registers the mesh.
 readonly Projectile fixturePrefab=new Projectile{gameObject=View()};int fixtureGun=27;object pickupWireMap;
 Projectile ResolveProjectilePrefab(NetworkProjectile desc,object unused){return desc==null?null:fixturePrefab;}
 static tk2dBaseSprite PlayerShotSprite(Projectile p){return p!=null&&p.gameObject!=null?(p.cached ?? p.gameObject.sprite ?? (p.child==null?null:p.child.sprite)):null;}
 NetworkProjectile DescribePlayerShot(Projectile p){return PlayerShotSprite(p)==null?null:new NetworkProjectile{kind=1,template=27};}
 int ResolveLocalBeamGunIdTracked(Projectile owner,tk2dBaseSprite sprite,TrackedLocalBeam tracked){return fixtureGun;}
 static class CompatBeamRelayPolicy{public static ushort ResolveStableWireGunId(object map,int gun){return (ushort)gun;}}
 List<tk2dBaseSprite> playerMeshSpriteScratch=new List<tk2dBaseSprite>();HashSet<ulong> unresolvedPlayerMeshes=new HashSet<ulong>();void LogBoth(string msg){}

'@
$capture='static class CompatBeamMeshWire{'
foreach($name in 'GenericBeamKind','MaxLocalMeshes','FlagVisible'){$capture+=[regex]::Match($beamPolicy,"public const (byte|int) $name = [^;]+;").Value}
$capture+='}'+$cap
$helpers="void Scan(bool p2){var scratchTrailSnapshot=new List<KeyValuePair<TrailController,PlayerTrailSource>>(localPlayerTrails);if(p2){"+$scan2+'}else{'+$scan1+'}}'
$helpers+="void LoseBeamTree(){"+$unsee+$prune
$helpers+="bool Late(ulong key){"+$late+'return false;}'
foreach($name in 'PersistentBeamMeshStaleSeconds','TransientNonBeamMeshStaleSeconds'){$helpers+=[regex]::Match($p,"private const float $name = [^;]+;").Value}
$helpers+="void Ttl(ulong key,float now){var pair=new KeyValuePair<ulong,RemotePlayerMesh>(key,teammateMeshes[key]);"+$ttl+'}'
$post=@'
 static int count;static void Ok(bool b,string s){if(!b)throw new Exception(s);count++;}
 static G View(){G g=new G();g.sprite=new tk2dBaseSprite{gameObject=g};g.sprite.renderer.gameObject=g;g.filter=new MeshFilter{gameObject=g};g.beam=new BeamController();return g;}
 PlayerTrailSource Start(G g,Projectile owner,NetworkProjectile d){var c=new TrailController{gameObject=g};g.trail=c;owner.Owner=GameManager.Instance.PrimaryPlayer;var s=new PlayerTrailSource{component=c,filter=g.filter,frozenSprite=g.sprite,frozenCollection=g.sprite.Collection,projectile=owner,description=d,originalBody=new SpeculativeRigidbody{projectile=owner},owner=owner.Owner,scope=ShotLeasePort.Lifetime,session=ShotLeasePort.Session,epoch=ShotLeasePort.Epoch,bindingId=ShotLeasePort.LocalBinding()};s.phase=PlayerTrailSource.Phase.DetachedVerifiedAwaitingGeometry;s.frozenRenderer=g.sprite.renderer;localPlayerMeshes.TryGetValue(g.filter,out s.firstRegistration);if(s.firstRegistration!=null){s.firstRegistrationId=s.firstRegistration.frame.shot.id;s.beamSource=s.firstRegistration.isBeam;}localPlayerTrails.Add(c,s);CaptureRegisteredPlayerTrail(s,g.sprite);return s;}
 void Run(bool p2){perfP2Patched=p2;Projectile owner=new Projectile();G ordinary=View(),old=View(),fresh=View();var d=new NetworkProjectile{kind=1,template=27};
 CaptureLocalPlayerMeshInternal(owner,ordinary.sprite,ref d,0,false,false,null);CaptureLocalPlayerMeshInternal(owner,old.sprite,ref d,0,false,false,null);
 uint oldId=localPlayerMeshes[old.filter].frame.shot.id,bodyId=localPlayerMeshes[ordinary.filter].frame.shot.id;var s=Start(old,owner,d);
 Ok(s.wire==oldId,"adoption");Scan(p2);ForgetReusedPlayerMeshes(owner);Ok(!localPlayerMeshes.ContainsKey(ordinary.filter)&&pendingPlayerMeshEnds.ContainsKey(bodyId),"body ended");Ok(localPlayerMeshes.ContainsKey(old.filter)&&!pendingPlayerMeshEnds.ContainsKey(oldId),"trail retained");Ok(!p2||s.trailSprite==null,"memo invalidated");
 var n=Start(fresh,owner,new NetworkProjectile{kind=2,template=93});Scan(p2);Ok(n.wire!=oldId&&s.wire==oldId&&s.binding.frame.shot.template==27,"new borrow");Ok(ReadPlayerMeshLifetime(old.filter,s.binding)==LocalMeshRead.Readable,"read actual quad");old.sprite.renderer.enabled=false;Ok(ReadPlayerMeshLifetime(old.filter,s.binding)==LocalMeshRead.Unknown,"missing view");old.sprite.renderer.enabled=true;old.filter.sharedMesh.mode=MeshTopology.Lines;Ok(ReadPlayerMeshLifetime(old.filter,s.binding)==LocalMeshRead.Unknown,"wrong topology cannot be sent");old.filter.sharedMesh.mode=MeshTopology.Triangles;
 old.filter.sharedMesh.indices=new int[12];Ok(ReadPlayerMeshLifetime(old.filter,s.binding)==LocalMeshRead.Unknown,"live trail can regrow");s.originalBody=null;old.filter.sharedMesh.indices=new int[]{1,0};Ok(ReadPlayerMeshLifetime(old.filter,s.binding)==LocalMeshRead.Unknown,"invalid draw");old.filter.sharedMesh.indices=new int[12];Ok(ReadPlayerMeshLifetime(old.filter,s.binding)==LocalMeshRead.Terminal,"retired plus empty indices with 8 raw vertices");
 Time.unscaledTime=3;ForgetLocalPlayerMesh(old.filter);Time.unscaledTime=3.5f;ForgetLocalPlayerMesh(old.filter);Scan(p2);Ok(s.closed&&!localPlayerMeshes.ContainsKey(old.filter)&&pendingPlayerMeshEnds[oldId]==4,"end once and no reopen");Ok(localPlayerMeshes.First(owner)!=null,"owner count new");n.component=null;Ok(ReadPlayerMeshLifetime(fresh.filter,n.binding)==LocalMeshRead.Terminal,"destroyed");ForgetLocalPlayerMesh(fresh.filter);Ok(localPlayerMeshes.First(owner)==null,"exact owner retired");ForgetReusedPlayerMeshes(owner);Ok(!p2||PerfP2ReuseInvalidations==2,"early return memo");
 byte[] pkt=new byte[12];pkt[5]=1;pkt[6]=1;Array.Copy(BitConverter.GetBytes(oldId),0,pkt,8,4);ulong key=PlayerShotKey(1,oldId),other=PlayerShotKey(2,oldId);pendingPlayerMeshes[key]=new PlayerMeshFrame();supersededPlayerMeshes[key]=new PlayerMeshFrame();teammateMeshes[key]=new RemotePlayerMesh();teammateMeshes[other]=new RemotePlayerMesh{frame=new PlayerMeshFrame()};PlayerShotOwnerLease lease;Ok(HandlePlayerMeshEnds(pkt,out lease)&&HandlePlayerMeshEnds(pkt,out lease),"duplicate ends");Ok(Late(key)&&!Late(other)&&!pendingPlayerMeshes.ContainsKey(key)&&!supersededPlayerMeshes.ContainsKey(key)&&!teammateMeshes.ContainsKey(key),"late blocked by slot");Ttl(other,0.5f);Ok(teammateMeshes.ContainsKey(other),"ttl before");Ttl(other,0.6f);Ok(!teammateMeshes.ContainsKey(other)&&!Late(other),"ttl is not End");
 }
 void BeamChildHandoff(bool p2) {
  perfP2Patched=p2;
  Projectile owner=new Projectile(); G body=View(),child=View();
  var tracked=new TrackedLocalBeam{projectile=owner,bodySprite=body.sprite};
  var d=new NetworkProjectile{kind=1,template=27,module=1,variant=2};
  CaptureLocalPlayerMeshInternal(owner,body.sprite,ref d,0,true,false,tracked);
  CaptureLocalPlayerMeshInternal(owner,child.sprite,ref d,0,true,true,tracked);
  var main=localPlayerMeshes[body.filter]; var prior=localPlayerMeshes[child.filter];
  uint mainId=main.frame.shot.id,oldId=prior.frame.shot.id; byte part=prior.frame.part;
  Ok(main.frame.primaryBeam&&!main.isSubSprite&&prior.isSubSprite&&!prior.frame.primaryBeam&&prior.trackedBeam==tracked,"beam registration setup");
  var s=Start(child,owner,d);var denied=Start(body,owner,d);Scan(p2);
  Ok(s.wire==oldId&&s.part==part&&s.binding==prior&&SameTrailBinding(s,child.filter,prior),"beam child adopts existing wire, frame and part");
  Ok(denied.binding==null&&denied.wire==0&&main.trail==null&&main.trackedBeam==tracked,"primary beam rejects trail takeover");
  // Both have left the beam tree; only the primary still belongs to it.
  LoseBeamTree();
  Ok(!localPlayerMeshes.ContainsKey(body.filter)&&pendingPlayerMeshEnds.ContainsKey(mainId),"primary retired by beam tree");
  Ok(localPlayerMeshes[child.filter]==prior&&prior.trackedBeam==null&&!pendingPlayerMeshEnds.ContainsKey(oldId),"detached child not retired by beam tree");
  ForgetReusedPlayerMeshes(owner);
  Ok(localPlayerMeshes[child.filter]==prior&&localPlayerMeshes.First(owner)!=null&&!pendingPlayerMeshEnds.ContainsKey(oldId),"owner pool boundary preserves child");
  // Remove the rejected primary's test component before rescanning the live child.
  localPlayerTrails.Remove(body.trail);Scan(p2);
  Ok(s.wire==oldId&&localPlayerMeshes[child.filter]==prior&&ReadPlayerMeshLifetime(child.filter,prior)==LocalMeshRead.Readable,"live child keeps old wire after rescan");
  s.component=null;
  Ok(ReadPlayerMeshLifetime(child.filter,prior)==LocalMeshRead.Terminal,"detached child's own end");
  Time.unscaledTime=5;ForgetLocalPlayerMesh(child.filter);Scan(p2);
  Ok(s.closed&&s.binding==null&&localPlayerMeshes.First(owner)==null&&!localPlayerMeshes.ContainsKey(child.filter)&&pendingPlayerMeshEnds[oldId]==6,"only own termination queues old wire End");
 }
 void GenericChild(bool p2) {
  perfP2Patched=p2;
  var owner=new Projectile();var body=View();var child=View();var fake=View();var wrongOwner=View();
  var foreign=new tk2dSpriteCollectionData();child.sprite.Collection=fake.sprite.Collection=wrongOwner.sprite.Collection=foreign;
  var tracked=new TrackedLocalBeam{projectile=owner,bodySprite=body.sprite};
  var input=new NetworkProjectile{owner=7,kind=1,template=31,module=2,variant=4};
  var trusted=new NetworkProjectile{owner=7,kind=1,template=31,module=2,variant=4};
  var wrongOwnerDesc=new NetworkProjectile{owner=8,kind=1,template=31,module=2,variant=4};
  CaptureLocalPlayerMeshInternal(owner,body.sprite,ref input,0,true,false,tracked);
  CaptureLocalPlayerMeshInternal(owner,child.sprite,ref input,0,true,true,tracked);
  CaptureLocalPlayerMeshInternal(owner,fake.sprite,ref input,0,true,true,tracked);
  CaptureLocalPlayerMeshInternal(owner,wrongOwner.sprite,ref input,0,true,true,tracked);
  var prior=localPlayerMeshes[child.filter];var wire=prior.frame.shot;uint id=wire.id;byte part=prior.frame.part;
  Ok(wire.kind==CompatBeamMeshWire.GenericBeamKind&&wire.template==fixtureGun&&wire.module==0&&wire.variant==0&&part==0,"actual generic fallback transport encoding");
  var asWire=new NetworkProjectile{owner=7,kind=wire.kind,template=wire.template,module=wire.module,variant=wire.variant};
  input.kind=asWire.kind;input.template=asWire.template;input.module=asWire.module;input.variant=asWire.variant; // alias mutation must not change frozen provenance
  var valid=Start(child,owner,trusted);var imp=Start(fake,owner,asWire);var foreignOwner=Start(wrongOwner,owner,wrongOwnerDesc);
  var main=Start(body,owner,trusted);Scan(p2);
  Ok(valid.binding==prior&&valid.wire==id&&valid.part==part&&prior.trackedBeam==null,"generic child transfers without reissuing or changing part");
  Ok(imp.binding==null&&imp.wire==0&&localPlayerMeshes[fake.filter].trackedBeam==tracked,"forged wire descriptor refused");
  Ok(foreignOwner.binding==null&&foreignOwner.wire==0,"mismatched original owner refused");
  Ok(main.binding==null&&main.wire==0&&localPlayerMeshes[body.filter].frame.primaryBeam,"generic primary cannot transfer");
  localPlayerTrails.Remove(fake.trail);localPlayerTrails.Remove(wrongOwner.trail);localPlayerTrails.Remove(body.trail);
  LoseBeamTree();ForgetReusedPlayerMeshes(owner);Scan(p2);
  Ok(valid.binding==prior&&localPlayerMeshes[child.filter]==prior&&valid.wire==id&&!pendingPlayerMeshEnds.ContainsKey(id),"generic child retained through prune/pool/rescan");
  Ok(wire.kind==CompatBeamMeshWire.GenericBeamKind&&wire.template==fixtureGun&&wire.module==0&&wire.variant==0&&ReadPlayerMeshLifetime(child.filter,prior)==LocalMeshRead.Readable,"transport unchanged after handoff");
  valid.component=null;Ok(ReadPlayerMeshLifetime(child.filter,prior)==LocalMeshRead.Terminal,"own component ends generic child");
  ForgetLocalPlayerMesh(child.filter);Scan(p2);Ok(valid.closed&&pendingPlayerMeshEnds.ContainsKey(id)&&!localPlayerMeshes.ContainsKey(child.filter),"generic own End without reopen");
 }
 void ForgetLocalPlayerShot(Projectile p){localPlayerShots.Remove(p);}
 void Paired(int mode) {
  Instance=this;
  G root=new G(),child=View(),outside=new G();
  var owner=new Projectile{gameObject=root,Owner=GameManager.Instance.PrimaryPlayer,child=child};
  root.body=owner.specRigidbody=new SpeculativeRigidbody{gameObject=root,projectile=owner};
  child.transform.parent=root.transform;child.trail=new TrailController{gameObject=child};
  fixturePrefab.gameObject.trail=new TrailController{gameObject=fixturePrefab.gameObject};
  var shot=new PlayerShot{frame=new NetworkProjectile{id=42,projectile=owner},productionLease=7};
  localPlayerShots.Add(owner,shot);
  if(mode==1)owner.Owner=new object();
  if(mode==2)owner.shadow=true;
  if(mode==3)shadowDraw=true;
  if(mode==4)fixturePrefab.gameObject.trail=null;
  if(mode==16)child.filter.sharedMesh.mode=MeshTopology.Lines;
  if(mode==17)fixturePrefab.child=View();if(mode==17)fixturePrefab.child.trail=new TrailController{gameObject=fixturePrefab.child};
  if(mode==19){fixturePrefab.child=View();fixturePrefab.child.trail=new TrailController{gameObject=fixturePrefab.child};}
  if(mode==18||mode==19||mode==20){NetworkProjectile draw=DescribePlayerShot(owner);CaptureLocalPlayerMeshInternal(owner,child.sprite,ref draw,0,false,false,null);}
  if(mode==5){root.sprite=new tk2dBaseSprite{gameObject=root};root.sprite.renderer.gameObject=root;}
  if(mode==20)localPlayerMeshes[child.filter].frame.part=3;
  if(mode==21)root.beam=new BeamController();
  if(mode==22)root.independent=new Renderer{gameObject=root};
  if(mode==24||mode==25||mode==26)localPlayerShots.Remove(owner);
  ReadLocalPlayerShot(shot);owner.cached=shot.sampledTrailArt;
  Ok((shot.frame.flags&1)!=0 && shot.sampledTrailArt==(mode==5?root.sprite:child.sprite),"actual pre-detach body sample");
  object state;PlayerTrailStarting(child.trail,true,out state);
  if((mode>=1&&mode<=4)||mode==17||mode==19||mode==20||mode==21){
   Ok(state==null,"reject owner/shadow/unsupported part "+mode);
   PlayerTrailStarted(child.trail,true,state);
   if(mode==19||mode==20)Ok(localPlayerMeshes.Count==1&&localPlayerMeshes[child.filter].trail==null,"wrong or ambiguous previous part not adopted");
   if(mode==21){
    Ok(localPlayerMeshes.Count==0,"trail first must not allocate primary wire");
    NetworkProjectile desc=DescribePlayerShot(owner);var tr=new TrackedLocalBeam{projectile=owner,bodySprite=child.sprite,beam=root.beam};
    CaptureLocalPlayerMeshInternal(owner,child.sprite,ref desc,0,true,false,tr);
    Ok(localPlayerMeshes.Count==1&&localPlayerMeshes[child.filter].frame.primaryBeam&&localPlayerMeshes[child.filter].trail==null,"later beam registration remains authoritative");
   }
   return;
  }
  Ok(state!=null&&localPlayerMeshes.Count==(mode==18?1:0)&&localPlayerTrails.Count==0,"prefix only");uint existing=mode==18?localPlayerMeshes[child.filter].frame.shot.id:0;
  if(mode==23)root.independent=new Renderer{gameObject=root};
  if(mode==24)ForgetReusedPlayerMeshes(owner);
  if(mode==25)ForgetReusedPlayerMeshes(new Projectile());
  if(mode!=6){child.transform.parent=outside.transform;owner.child=null;}
  child.trail.specRigidbody=root.body;
  if(mode==14)scopeFixture.binding++;if(mode==15)scopeFixture.Epoch++;
  if(mode==7)playerShotLifetime=new object();
  if(mode==8)shot.productionLease++;
  if(mode==9)child.filter=new MeshFilter{gameObject=child};
  if(mode==10)child.trail.specRigidbody=new SpeculativeRigidbody();
  if(mode==35){child.sprite.renderer.enabled=false;child.trail.UsesDispersalParticles=true;child.trail.DispersalParticleSystemPrefab=new G();playerMeshTimer=.12f;}
  if(mode==12||mode==13||mode>=26)child.filter.sharedMesh.indices=new int[6];
  PlayerTrailStarted(child.trail,mode!=11,state);
  if((mode>=6&&mode<=11)||mode==14||mode==15||mode==24){Ok(localPlayerTrails.Count==0&&localPlayerMeshes.Count==0,"refuse changed start "+mode);return;}
  if(mode==16){Ok(localPlayerMeshes.Count==0,"no wire for non-quad topology");return;}
  if(mode==35){
   var particles=localPlayerTrails[child.trail];
   Ok(particles.particleOnly&&playerMeshTimer==.025f&&particles.wire==0,"particle-only wake before geometry");
   ForgetReusedPlayerMeshes(owner);
   child.filter.sharedMesh.indices=new int[]{0,1,2,2,1,3};Scan(false);
   Ok(particles.wire!=0&&ReadPlayerMeshLifetime(child.filter,particles.binding)==LocalMeshRead.Readable
    &&(particles.binding.frame.flags&CompatBeamMeshWire.FlagVisible)==0,"particle-only geometry survives pool without visible trail");
   return;
  }
  if(mode>=32){
   var s=localPlayerTrails[child.trail];bool confirmed=mode==34;
   if(!confirmed){owner.Owner=new object();ForgetLocalPlayerShot(owner);} // owner setter already retired the mapping
   ForgetDestroyedPlayerShot(owner); // can confirm only the exact mapping still present
   owner.dead=mode!=32;Ok(!ReferenceEquals(owner,null)&&(owner==null)==owner.dead,"late scan models native fake-null");
   child.filter.sharedMesh.indices=new int[]{0,1,2,2,1,3};Scan(mode!=32);
   Ok(s.originalEnded==confirmed&&(s.wire!=0)==confirmed&&localPlayerMeshes.Count==(confirmed?1:0),"owner retirement without receipt cannot admit in either scan order");
   if(!confirmed)Ok(s.closed&&s.firstReject!=null,"unconfirmed retired borrow fails closed");return;
  }
  if(mode>=30){
   var s=localPlayerTrails[child.trail];
   if(mode==31)shot.productionLease++;
   ForgetDestroyedPlayerShot(owner);
   Ok(s.originalEnded==(mode==30),"only exact shot id/lease retired by destruction");
   var fresh=new PlayerShot{frame=new NetworkProjectile{id=99,projectile=owner},productionLease=71};localPlayerShots[owner]=fresh;
   Scan(true);child.filter.sharedMesh.indices=new int[]{0,1,2,2,1,3};Scan(true);
   Ok((s.wire!=0)==(mode==30)&&ReferenceEquals(localPlayerShots[owner],fresh)&&fresh.boundTrailArt==null&&shot.boundTrailArt==null,"destroyed old ticket only; new shot untouched");return;
  }
  if(mode==12||mode==13||mode>=26){Ok(localPlayerTrails.Count==1&&localPlayerMeshes.Count==0,"empty pending");if(mode!=12){ForgetReusedPlayerMeshes(owner);localPlayerShots.Remove(owner);owner.Owner=new object();root.beam=new BeamController();}if(mode==27)scopeFixture.binding++;if(mode==28)child.sprite.renderer.enabled=false;if(mode==29){object ignored;PlayerTrailStarting(child.trail,true,out ignored);}child.filter.sharedMesh.indices=new int[]{0,1,2,2,1,3};Scan(true);if(mode>=26){Ok(localPlayerMeshes.Count==0,"late bind refused missing ticket/scope/no draw/reused component "+mode);return;}if(mode==13){Ok(localPlayerMeshes.Count==1&&localPlayerTrails[child.trail].wire!=0&&shot.boundTrailArt==null,"late old ticket only, never attach to recycled projectile");return;}}
  var source=localPlayerTrails[child.trail];Ok(source.wire!=0&&SameTrailBinding(source,child.filter,source.binding),"detached captures from frozen source");
  if(mode==25){Ok(source.wire!=0,"unrelated recycle must not veto original pending start");return;}
  Ok(mode==5 ? shot.boundTrailArt==null&&shot.frame.flags==1 : shot.boundTrailArt==child.sprite&&shot.frame.flags==((mode==22||mode==23)?1:0),"only proven sole trail art hidden");
  Ok(SameBoundTrailArt(shot,child.sprite)==(mode!=5)&&!SameBoundTrailArt(shot,new tk2dBaseSprite()),"detached cached sprite and independent replacement");
  if(mode==18)Ok(source.wire==existing,"true hook adopts original registration");
  uint id=source.wire;PlayerTrailStarted(child.trail,true,state);Ok(localPlayerMeshes.Count==1&&source.wire==id,"duplicate callback");
 }
 public static int Test(){for(int i=0;i<36;i++)new Trail3328().Paired(i);new Trail3328().Run(false);new Trail3328().Run(true);new Trail3328().BeamChildHandoff(false);new Trail3328().BeamChildHandoff(true);new Trail3328().GenericChild(false);new Trail3328().GenericChild(true);return count;}
}
'@
Add-Type -TypeDefinition ($pre+$prod+$capture+$helpers+$post) -WarningAction SilentlyContinue -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
"PASS #3328: $([Trail3328]::Test()) checks (legacy + P2, registration/pool/geometry/End/TTL)"
