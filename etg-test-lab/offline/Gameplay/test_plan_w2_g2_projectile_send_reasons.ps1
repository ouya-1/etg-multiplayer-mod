#requires -Version 7
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$e=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectiles.cs')
$native=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectileNativeCapture.cs')
$lifecycle=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectileReplicaLifecycle.cs')
$rules = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerProjectileCorrectionRules.cs')
$p = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPlayerShots.cs')
function Section($src,$start,$end) {
    $i=$src.IndexOf($start)
    $src.Substring($i,$src.IndexOf($end,$i)-$i)
}
$constants = ([regex]::Matches($e+"\n"+$native+"\n"+$p,'(?:internal|private) const (?:float|int) (?:HostProjectile(?:DriftUnits|KeepaliveSeconds|Density\w+Threshold|\w+Interval)|PlayerShotModelVelocity(?:Absolute|Fraction)) = [^;]+;').Value -join "`n")
$enemy=(Section $e 'internal struct EnemySendReasons' 'internal static void ResetEnemySendReasons') +
    [regex]::Match($e,'internal static void ResetEnemySendReasons[^}]+}').Value +
    (Section $native 'private static bool HostProjectileNeedsSend(' 'private static void MarkHostProjectileSent')
$player=Section $p 'private enum PlayerShotSendDecision' 'private static int PlayerShotModelColorKey'
$loopCache=Section $e 'private sealed class LoopFrames' 'private void InstallProjectileHooks'
$loop=(Section $lifecycle 'internal static bool LoopSpriteDirty(' 'internal static void AcceptLoopSnapshot(').Replace('Port.hostLoopAnimSuppressedResends','hostLoopAnimSuppressedResends').Replace('Port.LoopHasFrame','LoopHasFrame').Replace('internal static bool','private static bool')
$code=@"
using System;
using System.Collections.Generic;
using Vector2 = System.Numerics.Vector2;
using EtgMultiplayer;
$rules
public static class ReasonTest {
$constants
const float PlayerShotModelMinCorrection=0.5f;
static class BraveTime { public static float DeltaTime; }
static class Mathf {
 public static float Abs(float f){return Math.Abs(f);}
 public static float DeltaAngle(float a,float b){return a-b;} // test angles within 180
}
class NetworkProjectile {
 public Vector2 position,velocity,scale,hostAnchorVel,hostAnchorPos,hostAnchorScale,hostLastReadPos;
 public float hostAnchorTime,hostLastReadTime,hostKeepaliveAt,hostResumeAt,angle,hostAnchorAngle,stoppingTrailLifetime,hostAnchorStoppingTrail;
 public uint id; public int hostSendCount; public bool hostConfirmSend,hostPaused,isTier0Reflectable;
 public byte flags,hostAnchorFlags; public ushort spriteId,hostAnchorSpriteId;
 public tk2dSpriteAnimationClip hostLoopAnchor;
}
// The paired fixtures have no animator. Use the production dirty check with no clip.
class tk2dSpriteAnimationClip {}
class tk2dSpriteCollectionData {}
static tk2dSpriteAnimationClip HostLoop(NetworkProjectile state){return null;} static bool LoopHasFrame(tk2dSpriteAnimationClip clip, ushort id){throw new InvalidOperationException("Fixture has no animator");}
$loopCache
$loop
$($enemy.Replace('.sqrMagnitude','.LengthSquared()'))
$player
// Keep the frozen call site below unchanged when the implementation moves.
static float HostProjectileMinCorrectionInterval(int count) {
    return ProjectileCorrectionRules.HostProjectileMinCorrectionInterval(count);
}
// Frozen pre-instrumentation methods.
        private static PlayerShotSendDecision OldDecidePlayerShotSend(PlayerShotSendState state)
        {
            // ended/replay 恒 Full（RF-4：决策只在 local!=null && !ended 分支计算）。
            if (state.ended || !state.modelLive || state.velocityChanged) return PlayerShotSendDecision.Full;
            if (!state.birthSent) return PlayerShotSendDecision.Warmup;   // 首条=创建描述
            if (state.appearanceChanged || state.angleChanged || state.deviationOverThreshold)
                return PlayerShotSendDecision.Correction;
            if (state.warmupPending) return PlayerShotSendDecision.Warmup;
            if (state.keepaliveDue) return PlayerShotSendDecision.Keepalive;
            return PlayerShotSendDecision.None;
        }
        private static bool OldPlayerShotAppearanceChanged(ushort spriteId, byte flags, float scaleX, float scaleY,
            float height, int color, ushort sentSpriteId, byte sentFlags, float sentScaleX, float sentScaleY,
            float sentHeight, int sentColor)
        {
            return spriteId != sentSpriteId || flags != sentFlags || scaleX != sentScaleX
                || scaleY != sentScaleY || height != sentHeight || color != sentColor;
        }
        private static bool OldHostProjectileNeedsSend(NetworkProjectile state, float now, int activeHostProjectileCount = 0)
        {
            float gameDelta = BraveTime.DeltaTime;
            if (!(gameDelta > 0f))
            {
                if (!state.hostPaused)
                    state.hostKeepaliveAt = now + (state.id % 16u) * (HostProjectileKeepaliveSeconds / 16f);
                state.hostPaused = true;
                state.hostResumeAt = 0f;
                state.hostAnchorTime += now - state.hostLastReadTime;
                state.hostLastReadPos = (Vector2)state.position;
                state.hostLastReadTime = now;
                return now >= state.hostKeepaliveAt;
            }
            state.hostLastReadPos = (Vector2)state.position;
            state.hostLastReadTime = now;
            bool velocityChanged = (state.velocity - state.hostAnchorVel).LengthSquared() > 0.0625f;
            if (state.hostSendCount < 1 || (state.hostSendCount == 1 && velocityChanged))
            {
                state.hostPaused = false;
                state.hostResumeAt = 0f;
                state.hostConfirmSend = state.hostSendCount == 1;
                return true;
            }
            if (state.hostPaused)
            {
                if (state.hostResumeAt <= 0f)
                    state.hostResumeAt = now + (state.id % 16u) * (HostProjectileKeepaliveSeconds / 16f);
                if (now < state.hostResumeAt) return false;
                state.hostPaused = false;
                state.hostResumeAt = 0f;
                return true;
            }
            // #13: Tier-0 high-interaction reflectable projectiles (e.g. Agunim ball / sword-reflectable)
            // run at 60Hz (16ms) and bypass the 0.4s straight-line keepalive so clients stay in ModeInterp.
            bool tier0Reflectable = state.isTier0Reflectable || (state.flags & 0x40) != 0;
            if (tier0Reflectable)
            {
                if (velocityChanged)
                {
                    state.hostConfirmSend = true;
                    return true;
                }
                if (now - state.hostAnchorTime < 0.016f) return false;
                return true;
            }
            // 按活跃敌弹海密度自适应纠偏上限（<=60 弹 30Hz / 61~140 弹 20Hz / >140 弹 15Hz），
            // 防止 Boss 满屏变速/曲率弹幕海在 30Hz 纠偏下爆包。
            float minInterval = HostProjectileMinCorrectionInterval(activeHostProjectileCount);
            if (now - state.hostAnchorTime < minInterval) return false;
            if (velocityChanged)
            {
                state.hostConfirmSend = true;
                return true;
            }
            if (state.flags != state.hostAnchorFlags || state.spriteId != state.hostAnchorSpriteId
                || (state.scale - state.hostAnchorScale).LengthSquared() > 0.0001f
                || Mathf.Abs(state.stoppingTrailLifetime - state.hostAnchorStoppingTrail) > 0.01f) return true;
            if (Mathf.Abs(Mathf.DeltaAngle(state.angle, state.hostAnchorAngle)) > 2.0f) return true;
            Vector2 predicted = state.hostAnchorPos + state.hostAnchorVel * (now - state.hostAnchorTime);
            if (((Vector2)state.position - predicted).LengthSquared() > HostProjectileDriftUnits * HostProjectileDriftUnits)
            {
                state.hostConfirmSend = true;
                return true;
            }
            if (state.hostConfirmSend) { state.hostConfirmSend = false; return true; }
            return now >= state.hostKeepaliveAt;
        }
        private static bool OldPlayerShotVelocityChanged(float vx, float vy, float anchorVx, float anchorVy)
        {
            float dx = vx - anchorVx, dy = vy - anchorVy;
            float change = (float)Math.Sqrt((double)(dx * dx + dy * dy));
            float speed = (float)Math.Sqrt((double)(anchorVx * anchorVx + anchorVy * anchorVy));
            float limit = speed * PlayerShotModelVelocityFraction;
            if (limit < PlayerShotModelVelocityAbsolute) limit = PlayerShotModelVelocityAbsolute;
            return change > limit;
        }
static bool Bit(int i,int n){return (i&(1<<n))!=0;}
static void Check(bool ok,int i){if(!ok)throw new Exception("Mismatch "+i);}
static void Init(NetworkProjectile a,int i){
 a.hostSendCount=i%3; a.hostPaused=Bit(i,3);a.hostConfirmSend=Bit(i,4);a.id=(uint)(i%2);
 a.hostKeepaliveAt=Bit(i,5)?0:2;a.hostAnchorTime=Bit(i,6)?0:0.98f;
 a.spriteId=(ushort)(i&1);a.flags=(byte)(i&2);a.isTier0Reflectable=Bit(i,2);
 a.velocity=new Vector2(Bit(i,7)?1:0,0);a.position=new Vector2(Bit(i,8)?1:0,0);
 a.angle=Bit(i,9)?3:0;a.scale=new Vector2(Bit(i,10)?1:0,0);a.stoppingTrailLifetime=Bit(i,11)?1:0;
 a.hostResumeAt=0;
}
static int Run(bool old,int count,bool verify){
 var a=new NetworkProjectile();var z=new NetworkProjectile();int sum=0;
 for(int i=0;i<count;i++){
  Init(a,i);BraveTime.DeltaTime=Bit(i,12)?0:1;
  if(verify){ResetEnemySendReasons();ResetShotSendReasons();Init(z,i);}
  bool send=old?OldHostProjectileNeedsSend(a,1,i%200):HostProjectileNeedsSend(a,1,i%200);
  if(send)sum++;
  if(verify){
   Check(send==OldHostProjectileNeedsSend(z,1,i%200)&&a.hostConfirmSend==z.hostConfirmSend&&a.hostPaused==z.hostPaused&&a.hostResumeAt==z.hostResumeAt&&a.hostKeepaliveAt==z.hostKeepaliveAt&&a.hostAnchorTime==z.hostAnchorTime,i);
   var h=enemySendReasons;
   Check(h.first+h.sprite+h.velocity+h.other+h.drift+h.keepalive+h.confirm+h.tier0==(send?1:0),i);
   if(send){
    bool periodic=Bit(i,12)||(Bit(i,3)&&a.hostSendCount>0&&!(a.hostSendCount==1&&Bit(i,7)));
    long reason=periodic?h.keepalive:a.hostSendCount==0?h.first:Bit(i,7)?h.velocity:Bit(i,2)?h.tier0:
      Bit(i,1)||Bit(i,10)||Bit(i,11)?h.other:Bit(i,9)?h.velocity:Bit(i,8)?h.drift:Bit(i,0)?h.sprite:Bit(i,4)?h.confirm:h.keepalive;
    Check(reason==1,i);
   }
  }
  float x=i%4;
  bool motion=old?OldPlayerShotVelocityChanged(x,0,0,0):PlayerShotVelocityChanged(x,0,0,0);
  if(verify){Check(motion==OldPlayerShotVelocityChanged(x,0,0,0)&&shotSendReasons.velocity==(motion?1:0),i);ResetShotSendReasons();}
  ushort id=(ushort)(i&1);byte f=(byte)(i&2);float sx=i&4,sy=i&8,y=i&16;int c=i&32;
  bool visual=old?OldPlayerShotAppearanceChanged(id,f,sx,sy,y,c,0,0,0,0,0,0):PlayerShotAppearanceChanged(id,f,sx,sy,y,c,0,0,0,0,0,0);
  var s=new PlayerShotSendState{appearanceChanged=visual,angleChanged=Bit(i,6),deviationOverThreshold=Bit(i,7),birthSent=Bit(i,8),warmupPending=Bit(i,9),keepaliveDue=Bit(i,10),ended=Bit(i,11),modelLive=!Bit(i,12),velocityChanged=Bit(i,13)};
  var d=old?OldDecidePlayerShotSend(s):DecidePlayerShotSend(s);
  sum+=(int)d+(motion?1:0);
  if(verify){
   Check(visual==OldPlayerShotAppearanceChanged(id,f,sx,sy,y,c,0,0,0,0,0,0)&&d==OldDecidePlayerShotSend(s),i);
   var q=shotSendReasons;
   Check(q.first+q.sprite+q.velocity+q.other+q.drift+q.keepalive+q.warmup+q.full==(d==PlayerShotSendDecision.None?0:1),i);
   long reason=d==PlayerShotSendDecision.Full?(s.velocityChanged?q.velocity:q.full):!s.birthSent?q.first:s.angleChanged?q.velocity:s.deviationOverThreshold?q.drift:(i&62)!=0?q.other:id!=0?q.sprite:s.warmupPending?q.warmup:s.keepaliveDue?q.keepalive:1;
   Check(reason==1,i);
  }
 }
 return sum;
}
public static void MainTest(){
 Run(false,49152,true);Run(true,10000,false);Run(false,10000,false);
 long start=GC.GetAllocatedBytesForCurrentThread();
 int before=Run(true,500000,false);
 long mid=GC.GetAllocatedBytesForCurrentThread();
 int after=Run(false,500000,false);
 long end=GC.GetAllocatedBytesForCurrentThread();
 Console.WriteLine("49152 paired cases; 500000 iterations including fixture setup: baseline="+(mid-start)+" B instrumented="+(end-mid)+" B delta="+(end-2*mid+start)+" B");
 Check(before==after&&end-mid==mid-start,-1);
 Console.WriteLine("PASS");
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
[ReasonTest]::MainTest()
