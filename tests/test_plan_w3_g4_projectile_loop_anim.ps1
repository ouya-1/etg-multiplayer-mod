$ErrorActionPreference='Stop'
$src = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../src') -Domain Projectiles
$start=$src.IndexOf('// Loop visuals:')
$end=$src.IndexOf('private readonly Dictionary<ProjectileResourceKey, float> enemyBulletTemplateUse',$start)
$methods=$src.IndexOf('private static bool EqualLoopCollider(')
$code=$src.Substring($start,$end-$start) + $src.Substring($methods,$src.IndexOf('// End loop visuals.',$methods)-$methods)
foreach($pin in 'AcceptLoopSnapshot(state, spriteId);','ApplyProjectileVisual(state, nativeDelta);','ApplyLoopSprite(state, loopDelta);','LoopSpriteDirty(state, drift, now)','state.hostLoopAnchor = HostLoop(state);','loopCache.Clear();'){
 if(!$src.Contains($pin)){throw "missing: $pin"}
}
# Exercise production helpers against deliberately minimal tk2d doubles, without Unity.
$stub=@'
using System;
using System.Collections.Generic;
public static class LoopProbe {
 public class tk2dSpriteDefinition {
  public int colliderType; public bool colliderSmoothSphereCollisions;
  public Vertex[] colliderVertices=new Vertex[1];
 }
 public struct Vertex {
  public float x;
  public float sqrMagnitude {get{return x*x;}}
  public static Vertex operator -(Vertex a,Vertex b){return new Vertex{x=a.x-b.x};}
 }
 public class tk2dSpriteCollectionData {
  public tk2dSpriteDefinition[] spriteDefinitions={new tk2dSpriteDefinition(),new tk2dSpriteDefinition(),new tk2dSpriteDefinition()};
 }
 public class Frame {
  public bool triggerEvent; public string eventAudio,eventVfx;
  public tk2dSpriteCollectionData spriteCollection; public int spriteId;
 }
 public class tk2dSpriteAnimationClip {
  public enum WrapMode {Loop,Once}
  public WrapMode wrapMode; public float fps=12;
  public Frame[] frames;
 }
 public class Projectile {
  public Projectile sprite,spriteAnimator,Library;
  public tk2dSpriteCollectionData Collection=new tk2dSpriteCollectionData();
  public int spriteId,DefaultClipId; public bool enabled=true,Playing=true;
  public tk2dSpriteAnimationClip CurrentClip; public tk2dSpriteAnimationClip[] clips;
  public string marker; public object GetComponent(string s){return marker==s?s:null;}
 }
 private sealed partial class NetworkProjectile {
  public Projectile projectile; public ushort spriteId,hostAnchorSpriteId=0;
  public bool hostConfirmSend=false; public float hostKeepaliveAt=2;
  public byte kind=0;
 }
 // These are ordinary loops. Corpse atlas handling belongs to the 539 probe.
 const int CorpseProjectileKind=5;
 static uint TrapBulletHash(NetworkProjectile s){throw new InvalidOperationException("unexpected corpse hash");}
 static bool MatchesCorpseSprite(tk2dSpriteCollectionData atlas,uint key,ushort id){throw new InvalidOperationException("unexpected corpse atlas");}
'@
$cases=@'
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
 static tk2dSpriteAnimationClip NewClip(Projectile p){
  return new tk2dSpriteAnimationClip{frames=new Frame[]{new Frame{spriteCollection=p.Collection},new Frame{spriteCollection=p.Collection,spriteId=1}}};
 }
 public static string Run(){
  var p=new Projectile(); p.sprite=p.spriteAnimator=p;
  var c=NewClip(p); p.CurrentClip=c; p.Library=p; p.clips=new tk2dSpriteAnimationClip[]{c}; p.DefaultClipId=0;
  var f=c.frames[1];
  Check(ClassifyLoop(c)!=null,"accept");
  f.triggerEvent=true; Check(ClassifyLoop(c)==null,"trigger"); f.triggerEvent=false;
  f.eventAudio="s"; Check(ClassifyLoop(c)==null,"audio"); f.eventAudio=null;
  f.eventVfx="v"; Check(ClassifyLoop(c)==null,"vfx"); f.eventVfx=null;
  c.wrapMode=tk2dSpriteAnimationClip.WrapMode.Once; Check(ClassifyLoop(c)==null,"wrap"); c.wrapMode=tk2dSpriteAnimationClip.WrapMode.Loop;
  var d=p.Collection.spriteDefinitions[1];
  d.colliderVertices[0].x=.001f; Check(ClassifyLoop(c)==null,"collider"); d.colliderVertices[0].x=0;
  d.colliderSmoothSphereCollisions=true; Check(ClassifyLoop(c)==null,"smooth"); d.colliderSmoothSphereCollisions=false;
  var s=new NetworkProjectile{projectile=p};
  s.hostLoopAnchor=HostLoop(s); Check(s.hostLoopAnchor==c,"anchor");
  int before=0,after=0,prev=0;
  for(int i=1;i<=60;i++){
   p.spriteId=(i/5)%2; s.spriteId=(ushort)p.spriteId;
   if(prev!=p.spriteId)before++; prev=p.spriteId;
   if(LoopSpriteDirty(s,false,i/60f))after++;
  }
  Check(before==12 && after==0 && hostLoopAnimSuppressedResends>0,"resends");
  p.CurrentClip=NewClip(p); Check(LoopSpriteDirty(s,false,1),"switch");
  p.CurrentClip=c; p.spriteId=s.spriteId=1; Check(LoopSpriteDirty(s,true,1),"motion drift");
  p.marker="CoopPastDuel"; Check(HostLoop(s)==null,"duel"); p.marker="ChallengeFriendlyFire"; Check(HostLoop(s)==null,"friendly");p.marker=null;
  p.enabled=false; ApplyLoopSprite(s,0); Check(p.spriteId==1,"pause");
  for(int i=0;i<3;i++)ApplyLoopSprite(s,(1f/12)*.25f);
  Check(p.spriteId==1,"slow"); ApplyLoopSprite(s,(1f/12)*.25f); Check(p.spriteId==0 && !p.enabled,"advance");
  ApplyLoopSprite(s,0); Check(p.spriteId==0,"hold");
  AcceptLoopSnapshot(s,1); Check(p.spriteId==1 && s.loopAnimElapsed==0,"same-id re-anchor");
  AcceptLoopSnapshot(s,2); Check(p.spriteId==2 && s.loopAnimElapsed==0,"0x30 snap");
  ApplyLoopSprite(s,1); Check(p.spriteId==2,"outside clip");
  var dup=new tk2dSpriteAnimationClip{frames=new Frame[]{new Frame{spriteCollection=p.Collection,spriteId=0},new Frame{spriteCollection=p.Collection,spriteId=0}}};
  Check(ClassifyLoop(dup)==null,"dup spriteId rejected");
  return "PASS classifier, dup-reject, markers, switch, drift, pause, quarter speed, same-id re-anchor, snap; 60 ticks at 12fps sprite-only resends "+before+" -> "+after+" (keepalives excluded)";
 }
}
'@
Add-Type -TypeDefinition ($stub+"`n"+$code+"`n"+$cases) -CompilerOptions '/langversion:5'
[LoopProbe]::Run()
