# Offline only: real presentation and lifecycle code, observable Unity visual stubs.
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$bridge=[IO.File]::ReadAllText((Join-Path $root "src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterCharge.cs"))
$visual=[IO.File]::ReadAllText((Join-Path $root 'src/Presentation/EtgMultiplayerProjectilePresentation.cs'))
$life=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerProjectileReplicaLifecycle.cs'))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $n=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$options).GetRoot()
    if($n.ContainsDiagnostics){throw ($n.GetDiagnostics() -join '; ')};return $n
}
$v=Parse $visual
if($v.Members[0].Members.Count -ne 1 -or $v.Members[0].Members[0].Identifier.ValueText -cne 'ReplicaProjectileTrailPresentation' -or $v.Members[0].Members[0].Modifiers.ToString() -cne 'internal static'){throw 'helper owner'}
$cl=(Parse $life).Members[0].Members[0]
$hostSyntax=(Parse $bridge).Members[0].Members.Where({$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
$wrap=foreach ($name in 'StartRemoteProjectilePresentation','TickRemoteProjectilePresentation','StopRemoteProjectilePresentation','ReplayRemoteProjectileTerminal','ReplayPreparedRemoteProjectileTerminal','ClearRemoteProjectilePresentation') {
    $hit=@($hostSyntax.Members.Where({$_.Identifier.ValueText -ceq $name}))
    if($hit.Count -ne 1 -or (($hit[0].Body.DescendantTokens().Text -join '') -cnotmatch ('^\{projectileReplicaLifecycle\.'+$name+'\('))){throw "Missing real presentation port forwarder: $name"}
    $hit[0].ToString().Replace('projectileReplicaLifecycle.','')
}
$names=@('RemoteProjectilePresentationPoolCap','remoteProjectilePresentationPool','scratchRemotePresentationClear','remoteProjectilePresentation','remoteProjectilePresentationIds','StartRemoteProjectilePresentation','TickRemoteProjectilePresentation','StopRemoteProjectilePresentation','ReplayRemoteProjectileTerminal','ReplayPreparedRemoteProjectileTerminal','ClearRemoteProjectilePresentation')
$parts=foreach($name in $names) {
    $found=@($cl.Members|Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name)
    })
    if($found.Count -ne 1){throw "Missing or duplicate adapter: $name"};$found[0].ToFullString()
}
$fixture=@'
using System;
using System.Collections.Generic;
using UnityEngine;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileLifecyclePort;
namespace UnityEngine {
public struct Vector2 {public float x,y; public Vector2(float a,float b){x=a;y=b;} public static Vector2 zero{get{return new Vector2();}} public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x&&a.y==b.y;}public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);}public override bool Equals(object b){return b is Vector2 && this==(Vector2)b;}public override int GetHashCode(){return 0;}public Vector3 ToVector3ZUp(float z=0){return new Vector3(x,y,z);}public float ToAngle(){return 0;}}
public struct Vector3 {public float x,y,z;public Vector3(float a,float b,float c){x=a;y=b;z=c;}}
public struct Quaternion {public static Quaternion identity{get{return new Quaternion();}}public static Quaternion Euler(float a,float b,float c){return identity;}}
public class Object {public static void Destroy(GameObject g,float t){}}
public class GameObject {public bool pooled;public Transform transform=new Transform(); public GameObject(string n=""){}public T GetComponent<T>()where T:class{return null;}public T[] GetComponentsInChildren<T>(){return new T[0];}public void SetLayerRecursively(int i){}}
public class Transform { public Vector3 position;public Quaternion rotation;public GameObject gameObject; public Transform Find(string s){return null;}}
public static class Mathf {public static float Atan2(float a,float b){return (float)Math.Atan2(a,b);}public static float Abs(float f){return Math.Abs(f);}}
public static class Random {public static float value{get{return 0;}}} public class LayerMask{public static int NameToLayer(string s){return 0;}}
}
public class Component{public bool enabled;public int clears;public void Clear(){clears++;}}
public class ProjectileSpawnedTrailModifier:Component{} public class ProjectileTrailRendererController:Component{} public class TrailController:Component{}
public class Projectile {
 public GameObject gameObject=new GameObject();public Transform transform=new Transform();public Rb specRigidbody=new Rb();public Sprite sprite;public Effects hitEffects=new Effects();public bool SuppressHitEffects;public int despawns;
 public Component ParticleTrail=new Component(),TrailRenderer=new Component(),CustomTrailRenderer=new Component();
 public readonly ProjectileSpawnedTrailModifier spawn=new ProjectileSpawnedTrailModifier();public readonly ProjectileTrailRendererController trail=new ProjectileTrailRendererController();public readonly TrailController tile=new TrailController();
 public void GetComponentsInChildren<T>(bool inactive,List<T> list) where T:class {T x=(spawn as T)??(trail as T)??(tile as T);if(x!=null) list.Add(x);}
 public void OnDespawned(){despawns++;} public T GetComponent<T>()where T:class{return null;}
}
public class ArcProjectile:Projectile{}
public class Rb{public Vector2 UnitCenter,Velocity;}
public class Sprite{public bool FlipX,FlipY;public float HeightOffGround;}
public class Debris{public void Trigger(Vector3 v,float f){}}
public class BraveBehaviour{public Sprite sprite;public Debris debris;}
public class Effects{
 public bool suppressHitEffectsIfOffscreen=true,alwaysUseMidair,HasProjectileDeathVFX,suppressMidairDeathVfx,midairInheritsRotation,midairInheritsFlip,midairInheritsVelocity,fail;public GameObject overrideMidairDeathVFX,overrideEarlyDeathVfx;public float overrideMidairZHeight; public int hits;public float last;
 void Hit(Vector3 v){if(suppressHitEffectsIfOffscreen)throw new Exception("offscreen flag not temporarily disabled");hits++;last=v.x;if(fail)throw new InvalidOperationException();}
 public void HandleTileMapImpactVertical(Vector3 v,float b,float c,Vector2 n,Vector2 vel,bool d){Hit(v);}public void HandleTileMapImpactHorizontal(Vector3 v,float c,Vector2 n,Vector2 vel,bool d){Hit(v);}public void HandleEnemyImpact(Vector3 v,float b,object x,Vector2 n,Vector2 vel,bool d){Hit(v);}public void HandleProjectileDeathVFX(Vector3 v,float b,object x,Vector2 n,Vector2 vel){Hit(v);}
}
public class ExplosiveModifier{public bool doExplosion;public ExplosionData explosionData;} public class ExplosionData{public bool useDefaultExplosion,rotateEffectToNormal,playDefaultSFX;public GameObject effect;}
public class GameManager{public static GameManager Instance;public GameManager Dungeon,sharedSettingsPrefab;public ExplosionData DefaultExplosionData;}
public class ExplosionDebrisLauncher{public void Launch(){}public void Launch(Vector2 v){}}
public static class AkSoundEngine{public static void PostEvent(string n, GameObject g){}}
public static class SpawnManager{public static bool IsPooled(GameObject g){return g.pooled;}public static GameObject SpawnVFX(GameObject g,Vector3 v,Quaternion q){return null;}}
public static class BraveUtility{public static void EnableEmission(Component c,bool on){c.enabled=on;}}
namespace EtgMultiplayer{
public partial class EtgMultiplayerPlugin{
 internal class Collision{public float normalX=1,normalY=0;public Vector2 Contact;}
 internal class Explosion{public Vector2 position,sourceNormal;}
 internal class NetworkProjectile{public Projectile projectile;public Collision terminalCollision;public Explosion terminalExplosion;}
 internal class State{public Dictionary<uint,NetworkProjectile> remoteProjectiles=new Dictionary<uint,NetworkProjectile>(),preparedProjectiles=new Dictionary<uint,NetworkProjectile>();public Dictionary<Projectile,uint> remoteProjectileIds=new Dictionary<Projectile,uint>();}
 State projectilesState=new State();bool IsClient=true,sessionStarted=true;
 internal struct ProjectileLifecyclePort{
   private readonly EtgMultiplayerPlugin owner;
   internal ProjectileLifecyclePort(EtgMultiplayerPlugin owner){this.owner=owner;}
   internal bool IsClient {get{return owner.IsClient;}}
   internal bool sessionStarted {get{return owner.sessionStarted;}}
   internal State State {get{return owner.projectilesState;}}
 }
 /*ADAPTERS*/
 static int n;static void Check(bool b,string name){if(!b)throw new Exception(name);n++;}
 public static int Run(){n=0;new EtgMultiplayerPlugin().Cases();return n;}
 void Cases(){
   var a=new Projectile();a.gameObject.pooled=true;projectilesState.remoteProjectileIds[a]=17;StartRemoteProjectilePresentation(a);
   var first=remoteProjectilePresentation[a];Check(a.spawn.enabled&&a.trail.enabled&&!a.tile.enabled,"pooled native trail exclusion");
   a.spawn.enabled=false;TickRemoteProjectilePresentation(a,4);Check(a.spawn.enabled&&!a.tile.enabled,"tick");
   StopRemoteProjectilePresentation(a,false,255);Check(remoteProjectilePresentationIds.Count==0 && !a.spawn.enabled && !a.trail.enabled && !a.ParticleTrail.enabled && a.hitEffects.hits==0 && a.TrailRenderer.clears==1,"nonterminal");
   Check(first.projectile==null && first.spawned.Count==0 && !first.trailControllerSafe,"reset");
   var b=new ArcProjectile();StartRemoteProjectilePresentation(b);Check(object.ReferenceEquals(first,remoteProjectilePresentation[b]) && b.tile.enabled,"view reused; unpooled tiled trail enabled");
   StopRemoteProjectilePresentation(b,false,0,true);Check(b.despawns==0,"native retire");StartRemoteProjectilePresentation(b);StopRemoteProjectilePresentation(b,false,0);Check(b.despawns==1,"manual arc cleanup");
   var p=new Projectile();var prep=new NetworkProjectile{projectile=p,terminalCollision=new Collision{Contact=new Vector2(3,4)}};var active=new NetworkProjectile{projectile=p,terminalCollision=new Collision{Contact=new Vector2(8,4)}};
   projectilesState.preparedProjectiles[31]=prep;ReplayPreparedRemoteProjectileTerminal(31,prep,8);Check(p.hitEffects.hits==1&&p.hitEffects.last==3&&p.hitEffects.suppressHitEffectsIfOffscreen&&!remoteProjectilePresentationIds.ContainsKey(p),"prepared lookup");
   projectilesState.remoteProjectiles[31]=active;projectilesState.remoteProjectileIds[p]=31;StartRemoteProjectilePresentation(p);StopRemoteProjectilePresentation(p,true,8);Check(p.hitEffects.hits==2&&p.hitEffects.last==8&&!remoteProjectilePresentationIds.ContainsKey(p),"live wins; replay before unlink");
   StartRemoteProjectilePresentation(p);p.hitEffects.fail=true;bool threw=false;try{ReplayRemoteProjectileTerminal(p,8);}catch(InvalidOperationException){threw=true;}Check(threw&&p.hitEffects.suppressHitEffectsIfOffscreen,"finally restores offscreen flag");
   sessionStarted=false;TickRemoteProjectilePresentation(p,1);Check(remoteProjectilePresentation.Count==0&&p.hitEffects.hits==3,"stale tick no terminal effect");sessionStarted=true;
   for(int i=0;i<259;i++)StartRemoteProjectilePresentation(new Projectile());ClearRemoteProjectilePresentation();Check(remoteProjectilePresentationPool.Count==256 && scratchRemotePresentationClear.Count==0&&remoteProjectilePresentation.Count==0&&remoteProjectilePresentationIds.Count==0,"bounded cap / clear");ClearRemoteProjectilePresentation();Check(remoteProjectilePresentationPool.Count==256,"repeat clear");
 }
}}
'@
$fixture=$fixture.Replace('/*ADAPTERS*/',((@($parts)+@($wrap)) -join [Environment]::NewLine))
# A single compilation unit keeps the helper and test in the same assembly.
$source=$fixture+[Environment]::NewLine+$visual.Substring($visual.IndexOf('namespace EtgMultiplayer'))
$null=Parse $source
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649' -ErrorAction Stop
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "W11-02 PASS: $count C#5 checks (actual visual helper and adapters, stubbed native API)"
