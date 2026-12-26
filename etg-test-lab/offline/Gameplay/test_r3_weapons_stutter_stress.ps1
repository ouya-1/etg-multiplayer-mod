#requires -Version 7.0
# Offline, in-memory C# 5 fixture. Only the Unity/native boundaries are stand-ins.
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Read-Source($name) {
    [IO.File]::ReadAllText((Resolve-GameplaySourceLeaf $src "EtgMultiplayer$name.cs"))
}
function Members($source, [string[]]$names, [string]$type) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $owners = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
    })
    if ($owners.Count -ne 1) { throw "Expected one type: $type" }
    $members = $owners[0].Members
    foreach ($name in $names) {
        $hit = @($members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($hit.Count -ne 1) { throw "Expected one member: $type.$name" }
        $hit[0].ToFullString()
    }
}
$motion = Read-Source 'ProjectileMotion'
$lease = Read-Source 'BigShotgun'
$weapons = Read-Source 'Weapons'
$shoot = Read-Source 'ShooterContactCue'
$visual = Read-Source 'WeaponRemoteVisual'
$native = Read-Source 'WeaponNativeVfx'
$playback = Read-Source 'WeaponRemoteOperation'
$loop = Read-Source 'GunPresentation'
$child = Read-Source 'GunChildPresentation'
# Expose just the private ring operations to this assembly; leave their bodies unchanged.
$motion = $motion.Replace('private void PushNormalStep(', 'internal void PushNormalStep(').
    Replace('private float NormalStepMedian(', 'internal float NormalStepMedian(')
if (($motion -split 'while \(j >= 0 && MedianScratch').Count -ne 2 -or
    $motion -match 'NormalStepMax\(') { throw 'Expected a single insertion sort' }
if ($child -notmatch 'record\.gunderfury = controller;' -or
    (Members $child 'TickRemoteGunChildGunderfury' RemoteGunChildFlow) -match 'GetComponent') { throw 'Controller not cached' }
foreach ($pair in @(@($weapons, 'LogBoth\("\[casing\]', 'TakeRemoteReloadLog\(\)'),
                    @($native, 'LogBoth\("\[casing\]', 'TakeRemoteReloadLog\(\)'),
                    @($playback, 'host\.Log\("\[casing\]', 'TakeRemoteReloadLog\(host\)'),
                    @($loop, 'LogRemoteGunPresentation\(host, slot,', 'TakeRemoteGunPresentationLog\(host, slot\)'))) {
    $sites = [regex]::Matches($pair[0], $pair[1])
    if (!$sites.Count) { throw 'Missing diagnostic sites' }
    foreach ($site in $sites) {
        if ($pair[0].Substring(0,$site.Index) -notmatch ('if \(' + $pair[2] + '\)\s*$')) {
            throw "Eager formatting at offset $($site.Index)"
        }
    }
}
$members = @(
    Members $lease @('PlayerShotOwnerLease','RemoteGunOperation','RemotePlayback','LatchRemoteGunShot',
        'ConsumeRemoteGunOperation','TakeRemoteReloadLog') EtgMultiplayerPlugin
    'internal struct RemoteGunPlaybackHost {'
    Members $lease @('plugin','RemoteGunPlaybackHost','FireWindow','LogLimit','State','Session','Epoch','Verbose',
        'Owner','LeaseCurrent','LocalGun','ProbeShots') RemoteGunPlaybackHost
    '}'
    'static class RemoteGunOperationPlayback {'
    Members $playback @('ConsumeRemoteGunOperation','ResolveRemoteGunFire','LatchRemoteGunShot',
        'RemoteGunShotSeen','TakeRemoteReloadLog','BrakeAngle180') RemoteGunOperationPlayback
    '}'
    Members $weapons @('PhaseFire','NoRemoteGun','RemoteGunFireSampleWindow','RemoteReloadLogLimit',
        'RemoteReloadLogSeconds','gunVfxSpawnScope','weaponsState','ChargeCloneCapacity') EtgMultiplayerPlugin
    Members $native 'GunVfxSpawnScope' EtgMultiplayerPlugin
    Members $shoot @('RemoteChargeState','RemoteChargeLevel','ChargePoolKey') EtgMultiplayerPlugin
    Members $visual @('UpdateRemoteChargeVisual','ResolveChargedModule','GetRemoteChargeClone',
        'RetireRemoteCharge','ReleaseRemoteCharge','EnsureRemoteChargeAnchor','FlipRemoteChargeAnchor',
        'LevelIndexOf','SpawnRemoteChargeLevel','DestroyRemoteChargeLevel') RemoteWeaponVisualRuntime
    Members $loop @('RemoteGunPresentation','RemoteGunPresentationLogSeconds','remoteGunPresentationLogAt',
        'TakeRemoteGunPresentationLog','LogRemoteGunPresentation','StartRemoteGunPresentation') RemoteGunPresentationService
    Members $child @('RemoteGunChildPresentation','TickRemoteGunChildGunderfury','ApplyGunderfuryTier') RemoteGunChildFlow
    '}'
    'internal sealed class EtgMultiplayerWeaponsState {'
    Members (Read-Source 'WeaponsState') @('remoteChargeStates','remoteChargePools','remoteChargeStarts',
        'remoteChargeLastFlags','remoteChargeLastAnchorOffset','remoteChargeLastRetire','remoteGunOperations',
        'remoteGunEmptyGuardedSamples','operationReplay','remoteReloadLogs','remoteReloadLogAt') EtgMultiplayerWeaponsState
    '}'
    'internal sealed class WeaponOperationReplayCore {'
    Members (Read-Source 'WeaponOperationReplayCore') @('remoteGunOperationResets','OperationResets','RecordOperationReset') WeaponOperationReplayCore
    '} }'
)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($child)
$follower = ($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgmRemoteGunChildFollower' }).ToFullString().Replace('private void LateUpdate()', 'internal void LateUpdate()')
$stubs = @'
namespace UnityEngine {
    public class MonoBehaviour {}
    public class ParticleSystem {}
    public class Renderer {
        bool value; public bool enabled {get{return value;} set{Probe.Writes++;this.value=value;}}
    }
    public class ParticleSystemRenderer:Renderer {}
    public class Object {public static int destroyed; public static void Destroy(GameObject o){destroyed++;}}
    public static class Mathf {
        public const float Deg2Rad=(float)(Math.PI/180);
        public static float Abs(float x){return Math.Abs(x);}
        public static float Cos(float x){return (float)Math.Cos(x);}
        public static float Sin(float x){return (float)Math.Sin(x);}
    }
    public struct Vector2 {
        public float x,y; public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 zero;
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
    }
    public struct Vector3 {
        public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static Vector3 one;
        public static Vector3 operator -(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
    }
    public struct Quaternion {public static Quaternion identity;}
    public class Transform {
        public Transform parent; public Quaternion localRotation;
        public Vector3 localScale,position; Vector3 local;
        public Vector3 localPosition {get{return local;}set{Probe.Writes++;local=value;}}
    }
    public class GameObject {
        public static int created; public GameObject(string name){created++;}
        public bool activeSelf=true; public Transform transform=new Transform();
        public void SetActive(bool on){Probe.Writes++;activeSelf=on;}
    }
    public static class Probe {public static int Writes;}
}
namespace EtgMultiplayer {
    using UnityEngine;
    using Host = EtgMultiplayerPlugin.RemoteGunPlaybackHost;
    public struct PeerHandle {}
    class tk2dBaseSprite {
        bool flip; public bool FlipY {get{return flip;} set{Probe.Writes++;flip=value;}}
    }
    class tk2dSpriteAnimator {
        bool on; public bool enabled {get{return on;} set{Probe.Writes++;on=value;}}
        public string current; public bool IsPlaying(string clip){return current==clip;}
        public void Play(string clip){Probe.Writes++;current=clip;}
        public string GetClipByName(string clip){return clip;}
    }
    class GunderfuryTier { public string IdleVFX; }
    class GunderfuryController { public List<GunderfuryTier> tiers=new List<GunderfuryTier>(); }
    class VFXPool {
        public int ends;
        public void DestroyAll(){ends++;}
        public void ToggleRenderers(bool b){}
        public void SpawnAtPosition(Vector3 p,float a,Transform t,Vector2 v,Vector2 w,float z,bool keep){}
    }
    class ProjectileModule {
        public enum ShootStyle { Other,Beam,Charged }
        public ShootStyle shootStyle=ShootStyle.Charged;
        public class ChargeProjectile {
            public bool DelayedVFXDestruction; public bool UsesVfx=true; public VFXPool VfxPool=new VFXPool();
        }
        public List<ChargeProjectile> chargeProjectiles=new List<ChargeProjectile>{new ChargeProjectile()};
        public ChargeProjectile GetChargeProjectile(float elapsed){return chargeProjectiles[0];}
    }
    class ProjectileVolleyData { public List<ProjectileModule> projectiles; }
    class Gun {
        public ProjectileVolleyData Volley;
        public bool IsTrickGun,usesContinuousMuzzleFlash,preventRotation;
        public Gun alternateVolley; public List<ProjectileModule> projectiles;
        public ProjectileModule DefaultModule=new ProjectileModule(); public VFXPool muzzleFlashEffects;
    }
    static class Time {public static float unscaledTime;}
    static class BraveTime {public static float DeltaTime=0.01f;}
'@
$fixture = @'
    public class EtgMultiplayerPlugin {
        const int MaxPeers=3;
        PlayerShotOwnerLease currentLease;
        bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease) { return lease!=null && ReferenceEquals(currentLease,lease); }
        Peer WeaponOwnerForSlot(int slot){return currentLease.slot==slot ? currentLease.owner : null;}
        ushort FromWireGunId(int id){return (ushort)id;}
        bool verboseLogs;
        internal class Peer {public int assignedSlot;public uint originBinding;public byte remotePhase,remoteOperationFlags; public ushort remoteGunId,remoteOperationId,remoteGunAngle;}
        class RemoteGunVisual {public int spriteId;public GameObject go;public ushort gunId,lastOperationId;public byte lastPhase;}
        class RemoteWeaponDescriptor {public Vector2 muzzleAnchor,handAnchor,secondaryMuzzleAnchor,secondaryHandAnchor;}
        class GunVisualResource {public Gun nativeGun=new Gun();}
        GunVisualResource resource=new GunVisualResource();
        GunVisualResource ResolveGunVisual(ushort gunId){return resource;}
        // Only host boundaries used by the projected methods; create outside the warm loop.
        sealed class IHost {
            readonly EtgMultiplayerPlugin fixture;
            public IHost(EtgMultiplayerPlugin fixture){this.fixture=fixture;}
            public bool Verbose {get{return fixture.verboseLogs;}}
            public GunVisualResource ResolveGun(ushort id){return fixture.ResolveGunVisual(id);}
            public float SignedAngle(float angle){return RemoteGunOperationPlayback.BrakeAngle180(angle);}
            public void Log(string message){fixture.LogBoth(message);}
        }
        struct Port {
            public const byte ChargePhase=PhaseCharge;
            public const int ChargeCloneLimit=ChargeCloneCapacity;
            public EtgMultiplayerWeaponsState State;
            public IHost Presentation;
            public float ChargeRate(int slot){return 1f;}
        }
        VFXPool ownPool=new VFXPool();
        VFXPool CloneChargePool(VFXPool template){return ownPool;}
        VFXPool CreateRemoteMuzzlePool(VFXPool source){return source;}
        Vector3 RemoteGunMuzzlePosition(RemoteWeaponDescriptor d,RemoteGunVisual v){return new Vector3();}
        int logs;
        void LogBoth(string message){logs++;}
        struct GunChildPort {public bool Verbose; public void Failed(){throw new Exception("child failed");}}
        static void LogRemoteGunChild(GunChildPort host,RemoteGunChildPresentation child,string message){}
        static Dictionary<int,int> BuildGunderfuryTierSpriteMap(GunderfuryController controller,Gun gun,RemoteGunChildPresentation record){throw new Exception("Unexpected lookup");}
        class NetworkProjectile {public int owner,template;}
        class PlayerShot {public NetworkProjectile frame; public float firstSeen; public PlayerShotOwnerLease ownerLease; public bool shell,derivedVisual;}
        class Shots:Dictionary<ulong,PlayerShot> {
            public int scans;
            public new Dictionary<ulong,PlayerShot>.Enumerator GetEnumerator(){scans++;return base.GetEnumerator();}
        }
        Shots teammateShots=new Shots();
        Guid wireSessionId=Guid.NewGuid(); uint sessionEpoch=1;
        static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
        static long Motion() {
            var history=new ProjectileMotionHistory();
            var clock=new SourceSampleClock();
            for(int i=0;i<8;i++) Check(history.Add(i,2*i,3*i,1+i*0.125f,(uint)i+1),"seed");
            float x,y,z,max;
            clock.Seed(1.25f);
            Check(clock.SampleTarget(ref history,out x,out y,out z)==SourceSampleClock.ModeInterp && x==2 && y==4 && z==6,"interp");
            var ring=new float[12]; var sorted=new float[12]; var random=new Random(73);
            Check(clock.NormalStepMedian(out max)==0 && max==0,"empty");
            for(int i=0;i<10000;i++){
                float v=(i%3==0)?0.25f:random.Next(1,501)/1000f;
                clock.PushNormalStep(v); ring[i%12]=v;
                int n=Math.Min(i+1,12); Array.Copy(ring,sorted,n); Array.Sort(sorted,0,n);
                Check(clock.NormalStepMedian(out max)==sorted[n/2] && max==sorted[n-1],"median/max");
            }
            x=10;y=0;clock.ClampCorrection(ref x,ref y,0,0,100,0.08f);
            Check(Math.Abs(x-Math.Max(1.45f*sorted[6],1.05f*sorted[11]))<1e-5f,"split");
            long start=0;
            for(int i=-2000;i<10000;i++){
                if(i==0) start=GC.GetAllocatedBytesForCurrentThread();
                clock.Align(1.875f+(i&3)*0.0625f);
                byte mode=clock.SampleTarget(ref history,0.125f,2,4,out x,out y,out z);
                Check(x==7+2*Math.Min((i&3)*0.0625f,0.125f) && z==21,"fallback");
                Check(mode==((i&3)==0?SourceSampleClock.ModeInterp:((i&3)==1?SourceSampleClock.ModeExtrap:SourceSampleClock.ModeHold)),"mode");
                clock.NormalStepMedian(out max);
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(bytes==0,"motion allocated");return bytes;
        }
        void Charge() {
            var port=new Port{State=weaponsState,Presentation=new IHost(this)};
            var remoteChargeStates=weaponsState.remoteChargeStates;
            var root=new GameObject("root");
            var visual=new RemoteGunVisual{go=root,gunId=2,lastPhase=PhaseCharge};
            var d=new RemoteWeaponDescriptor{muzzleAnchor=new Vector2(1,2)};
            UpdateRemoteChargeVisual(port,1,ref visual,resource,d,0,0,false);
            var state=remoteChargeStates[1]; var anchor=state.anchor;
            Check(anchor!=null && anchor.transform.parent==root.transform,"anchor");
            int created=GameObject.created;
            long baseline=0;
            for(int i=1;i<=10064;i++){
                if(i==65) baseline=GC.GetAllocatedBytesForCurrentThread();
                visual.lastOperationId=(ushort)i;
                if((i&1)==0) RetireRemoteCharge(port,1,"release");
                d.muzzleAnchor=new Vector2(i,2);
                UpdateRemoteChargeVisual(port,1,ref visual,resource,d,0,0,false);
                Check(state==remoteChargeStates[1] && state.anchor==anchor && anchor.activeSelf && state.elapsed==0 && state.levels.Count==1,"reuse");
                Check(anchor.transform.localPosition.x==i && ownPool.ends==i,"context");
                UpdateRemoteChargeVisual(port,1,ref visual,resource,d,0,0,true);
                Check(anchor.transform.localPosition.y==-2,"mirror");
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-baseline;
            Check(bytes==0,"warm charge allocation="+bytes);
            RetireRemoteCharge(port,1,"stop"); RetireRemoteCharge(port,1,"stop");
            Check(!state.active && !anchor.activeSelf && state.levels.Count==0 && ownPool.ends==10065 && weaponsState.remoteChargeErrors==0,"retired");
            Check(resource.nativeGun.DefaultModule.chargeProjectiles[0].VfxPool.ends==0,"template must not be retired");
            Check(GameObject.created==created && UnityEngine.Object.destroyed==0,"churn");
            ReleaseRemoteCharge(port,1,"teardown");
            Check(remoteChargeStates.Count==0 && UnityEngine.Object.destroyed==1,"teardown");
        }
        void Child() {
            var port=new GunChildPort();
            var c=new GunderfuryController();
            c.tiers.Add(new GunderfuryTier{IdleVFX=""}); c.tiers.Add(new GunderfuryTier{IdleVFX="blue"});
            var r=new RemoteGunChildPresentation{gunderfury=c,root=new GameObject("child"),idleAnimator=new tk2dSpriteAnimator(),tierSpriteMap=new Dictionary<int,int>{{0,0},{1,1}}};
            var visual=new RemoteGunVisual{spriteId=1};
            var f=new EtgmRemoteGunChildFollower{mode=EtgmRemoteGunChildFollower.ModeFlipOnly,gunSprite=new tk2dBaseSprite(),idleSprite=new tk2dBaseSprite(),gunRenderer=new Renderer(),idleRenderer=new Renderer(),idleTransform=r.root.transform};
            f.gunRenderer.enabled=true; f.gunSprite.FlipY=true;
            TickRemoteGunChildGunderfury(port,r,null,visual);f.LateUpdate();
            int baseline=Probe.Writes;
            for(int i=0;i<10000;i++){TickRemoteGunChildGunderfury(port,r,null,visual);f.LateUpdate();}
            Check(Probe.Writes==baseline && r.idleAnimator.current=="blue","dirty gate");
            r.idleAnimator.enabled=false;r.root.SetActive(false);r.idleAnimator.current=null;f.idleRenderer.enabled=false;f.idleSprite.FlipY=false;
            visual.spriteId=99;TickRemoteGunChildGunderfury(port,r,null,visual);f.LateUpdate();
            Check(r.root.activeSelf && r.idleAnimator.enabled && r.idleAnimator.current=="blue" && f.idleRenderer.enabled && f.idleSprite.FlipY,"repair");
            visual.spriteId=0;TickRemoteGunChildGunderfury(port,r,null,visual);Check(!r.root.activeSelf,"empty tier");
            f.mode=EtgmRemoteGunChildFollower.ModeIdleVfx;
            f.idleTransform.localPosition=new Vector3(7,2,3);f.LateUpdate();baseline=Probe.Writes;
            f.LateUpdate();Check(Probe.Writes==baseline && f.idleTransform.localPosition.y==-2,"transform");
            f.mode=EtgmRemoteGunChildFollower.ModeParticles;
            f.particleTransform=new Transform();f.particleRenderer=new ParticleSystemRenderer();
            f.particleBaseLocal=new Vector3(3,2,1);f.LateUpdate();baseline=Probe.Writes;
            f.LateUpdate();Check(Probe.Writes==baseline && f.particleTransform.localPosition.y==-2 && f.particleRenderer.enabled,"particles");
        }
        void Diagnostics() {
            var host=new IHost(this);
            var peer=new Peer{assignedSlot=1,originBinding=3,remoteGunId=2,remoteOperationId=5};var rec=new RemoteGunPresentation();
            currentLease=new PlayerShotOwnerLease{owner=peer,slot=1,session=wireSessionId,epoch=sessionEpoch,binding=peer.originBinding};
            var op=new RemoteGunOperation{owner=peer,slot=1,firePending=true,fireStartedAt=1,fireDeadline=1.25f,fireCheckAt=1,
                wireSession=wireSessionId,epoch=sessionEpoch,originBinding=peer.originBinding,phase=PhaseFire,fireGunId=2,operationId=5};
            weaponsState.remoteGunOperations[1]=op;
            for(ulong i=0;i<1024;i++)teammateShots[i]=new PlayerShot{frame=new NetworkProjectile{owner=2,template=2},firstSeen=1,ownerLease=currentLease};
            for(int i=0;i<=10000;i++){Time.unscaledTime=1+i/40000f;ConsumeRemoteGunOperation(peer);}
            Check(teammateShots.scans==4 && !op.firePending && op.emptyGuarded==1,"bounded scans");
            var shot=teammateShots[1023];
            shot.frame.owner=1;
            shot.firstSeen=1.251f;
            Check(!LatchRemoteGunShot(shot,op),"past deadline");
            shot.firstSeen=.749f;
            Check(!LatchRemoteGunShot(shot,op),"expired sample");
            shot.firstSeen=1.25f;
            shot.ownerLease=new PlayerShotOwnerLease{owner=peer,slot=1,session=wireSessionId,epoch=sessionEpoch,binding=peer.originBinding};
            Check(!LatchRemoteGunShot(shot,op),"replaced lease");
            shot.ownerLease=currentLease;
            op.firePending=true;ConsumeRemoteGunOperation(peer);
            Check(!op.firePending && op.emptyGuarded==1,"deadline match");
            Check(!LatchRemoteGunShot(shot,op),"already counted");
            Time.unscaledTime=shot.firstSeen=1.26f;
            op.firePending=true;op.fireDeadline=1.5f;op.fireCheckAt=1.25f;ConsumeRemoteGunOperation(peer);
            Check(!op.firePending && teammateShots.scans==6,"immediate match");
            op.firePending=true;op.owner=new Peer();ConsumeRemoteGunOperation(peer);
            Check(weaponsState.remoteGunOperations.Count==0 && teammateShots.scans==6 && weaponsState.operationReplay.OperationResets==1,"stale owner");
            Time.unscaledTime=10;
            Check(gunVfxSpawnScope.pool==null,"thread-local warmup");
            for(int k=0;k<2;k++){
                verboseLogs=k==1;
                StartRemoteGunPresentation(host,1,peer,null,null,rec,3,true);
                Check(TakeRemoteReloadLog()==verboseLogs,"reload reservation");
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<10000;i++){
                    StartRemoteGunPresentation(host,1,peer,null,null,rec,3,true);
                    Check(!TakeRemoteReloadLog(),"throttle");
                    GunVfxSpawnScope previous=gunVfxSpawnScope;
                    try{gunVfxSpawnScope=new GunVfxSpawnScope{slot=1,pool=ownPool};}
                    finally{gunVfxSpawnScope=previous;}
                }
                long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
                Check(allocated==0 && logs==k,"logging allocated="+allocated+" logs="+logs+" mode="+k);
            }
            Check(rec.ineligible==20002 && gunVfxSpawnScope.pool==null,"counter/scope");
        }
        public static string Run(){
            var fixture=new EtgMultiplayerPlugin();long bytes=Motion();fixture.Charge();fixture.Child();fixture.Diagnostics();
            return "PASS SampleTarget warm=10000 allocated="+bytes+" B median+max parity=10000 split=ok\nPASS charge warm=10000 allocated=0 B anchor churn=0\nPASS Gunderfury stable=10000 writes=0 repair=ok\nPASS logs disabled/throttled=0 B pending probes=4/10001 frames native=false";
        }
'@
$code = "using System.Collections.Generic;" + $motion + $stubs + $follower + $fixture + ($members -join [Environment]::NewLine)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
