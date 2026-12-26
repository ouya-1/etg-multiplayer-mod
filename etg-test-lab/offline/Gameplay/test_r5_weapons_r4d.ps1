#requires -Version 7.0
# Offline C# 5: exercise the production child tick and the accepted 0x77/new-id
# block, operation probes and shot teardown. No game, network or output files.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'WeaponPlaybackFixture.ps1') -GunChild

$fixture = @"
using System;
using System.Collections.Generic;
using Host = EtgMultiplayerPlugin.RemoteGunPlaybackHost;
namespace UnityEngine { static class Object { public static void Destroy(EtgMultiplayerPlugin.GameObject root) {} } }
public class EtgMultiplayerPlugin {
    $playback
    static EtgMultiplayerPlugin Instance;
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static class Time { public static int frameCount; public static float unscaledTime; }
    const int MaxPeers=3;
    bool sessionStarted=true;
    Guid wireSessionId=Guid.NewGuid();
    uint sessionEpoch=1;
    internal class Peer {
        public int assignedSlot=1; public uint originBinding=9;
        public byte remoteGunState, remotePhase=PhaseFire, remoteOperationFlags;
        public ushort remoteGunId=7, remoteOperationId;
    }
    Peer peer=new Peer();
    Peer WeaponOwnerForSlot(int slot) { return slot==1 ? peer : null; }
    public class GameObject {
        public object transform;
        public tk2dSpriteAnimator animator;
        public T GetComponentInChildren<T>(bool hidden) where T:class { return animator as T; }
        public T AddComponent<T>() where T:new() { return new T(); }
    }
    public class tk2dBaseSprite { public object renderer; }
    public class tk2dSpriteAnimator {
        public GameObject gameObject=new GameObject(); public tk2dBaseSprite sprite=new tk2dBaseSprite();
    }
    class GunIdleVFX { public tk2dSpriteAnimator idleVFX; }
    class GunderfuryController { public tk2dSpriteAnimator idleVFX; }
    class GunParticleSystemController {}
    class ParticleSystem {}
    class ParticleSystemRenderer {}
    struct Vector3 {}
    class EtgmRemoteGunChildFollower {
        public const int ModeFlipOnly=1, ModeIdleVfx=2;
        public int mode;
        public object gunSprite,gunRenderer,idleRenderer,idleAnimator,idleSprite,idleTransform;
    }
    class Gun {
        public GunderfuryController controller=new GunderfuryController();
        public int reads;
        public T GetComponent<T>() where T:class { reads++; return controller as T; }
    }
    Gun template=new Gun();
    int templateReads;
    Gun GunTemplateFor(Peer p) { templateReads++; return template; }
    struct RemoteGunVisual { public GameObject go,body; public tk2dBaseSprite sprite; }
    Dictionary<int,RemoteGunVisual> remoteGunVisuals=new Dictionary<int,RemoteGunVisual>();
    int clones, errors;
    bool fail=true;
    bool TryCreateRenderOnlyChild(GameObject source, object parent, string name,out GameObject root,out int destroyed) {
        clones++; destroyed=0;
        root=fail ? null : new GameObject { animator=template.controller.idleVFX };
        return !fail;
    }
    void LogGunVfxFailure(string where,Exception error) { errors++; }
    void Anchor() { remoteGunVisuals[1]=new RemoteGunVisual{go=new GameObject(),body=new GameObject()}; }
    void Ticks(int n) { for(int i=0;i<n;i++){Time.frameCount++;TickRemoteGunChildPresentation(1);} }
    void Child() {
        Anchor(); Ticks(64);
        Check(clones==0 && remoteGunChildIneligible==1,"missing source churn");
        template.controller.idleVFX=new tk2dSpriteAnimator();
        Ticks(64);
        var record=remoteGunChildPresentations[1];
        int reads=template.reads, lookups=templateReads;
        Time.unscaledTime=0.125f;
        long start=GC.GetAllocatedBytesForCurrentThread();
        Ticks(10000);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0,"failed attach allocated "+bytes+" B");
        Check(errors==0 && clones==1 && record==remoteGunChildPresentations[1]
            && record.root==null,"failed attach churn, clones="+clones);
        Check(templateReads-lookups<=313 && template.reads-reads<=313,
            "failed attach probes: catalog="+(templateReads-lookups)+" component="+(template.reads-reads));
        Anchor(); Ticks(1); Check(clones==2,"new anchor");
        template=new Gun(); template.controller.idleVFX=new tk2dSpriteAnimator();
        Ticks(32); Check(clones==3,"replacement template");
        template.controller=new GunderfuryController {idleVFX=new tk2dSpriteAnimator()};
        Ticks(32); Check(clones==4,"replacement controller");
        fail=false;
        template.controller.idleVFX.sprite=new tk2dBaseSprite();
        Ticks(64);
        Check(clones==5 && remoteGunChildAttached==1 && remoteGunChildPresentations[1].root!=null && errors==0,"repair");
    }

    internal class PlayerShotOwnerLease { public Peer owner; public int slot=1; public Guid session; public uint epoch=1,binding=9; }
    class NetworkProjectile { public int owner=1; public ushort template=107; }
    class PlayerShot { public NetworkProjectile frame=new NetworkProjectile(); public float firstSeen; public PlayerShotOwnerLease ownerLease; public bool shell,derivedVisual; }
    Dictionary<ulong,PlayerShot> teammateShots=new Dictionary<ulong,PlayerShot>();
    PlayerShotOwnerLease lease;
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease candidate) { return candidate==lease; }
    ushort FromWireGunId(int id) { return (ushort)(id-100); }
    float RemoteGunReloadDuration(ushort gun) { return 0; }
    void ShotMakeLog(bool sending,NetworkProjectile frame) {}
    int casingCalls;
    void SpawnRemoteFireCasing(PlayerShot shot) { casingCalls++; }
    void ChallengeFriendlyFireVisualEnded(ulong key) {}
    void ReleaseTeammateShotToPool(PlayerShot shot) { shot.firstSeen=0; }
    void Arrive(PlayerShot shot, bool existing) {
        int slot=shot.frame.owner;
        teammateShots[1]=shot;
        endedTeammateShotsBySlot[slot].visible++;
        $($arrival[0].ToString())
        DestroyTeammateShot(1);
    }
    void Begin(float now) {
        Time.unscaledTime=now;
        peer.remoteOperationId++;
        IngestRemoteGunOperation(peer);
        ConsumeRemoteGunOperation(peer);
    }
    void Shots() {
        lease=new PlayerShotOwnerLease {owner=peer,session=wireSessionId};
        var shot=new PlayerShot {ownerLease=lease};
        Begin(1);
        var op=remoteGunOperations[1];
        Time.unscaledTime=1.03f;
        Arrive(shot,false);
        Check(teammateShots.Count==0 && playerShotLifecycleCounters.EndedCount==1 && op.firePending && casingCalls==1,"ended before probe");
        Time.unscaledTime=1.11f;
        ConsumeRemoteGunOperation(peer);
        Check(!op.firePending && !op.fireShotSeen && op.emptyGuarded==0,"lost short shot");
        Begin(1.12f);
        Time.unscaledTime=1.14f;
        shot.frame.template=108; Arrive(shot,false); shot.frame.template=107;
        shot.frame.owner=2; Arrive(shot,false); shot.frame.owner=1;
        int before=casingCalls;
        shot.shell=true; Arrive(shot,false); shot.shell=false;
        shot.derivedVisual=true; Arrive(shot,false); shot.derivedVisual=false;
        Arrive(shot,true);
        Check(casingCalls==before,"shell, derived or existing shot ejected a casing");
        lease.binding++; Arrive(shot,false); lease.binding--;
        peer.remoteOperationId--; Arrive(shot,false); peer.remoteOperationId++;
        Time.unscaledTime=1.4f; Arrive(shot,false);
        ConsumeRemoteGunOperation(peer);
        Check(op.emptyGuarded==1 && !op.firePending,"wrong or stale evidence");
        Begin(2); Time.unscaledTime=2.05f; Arrive(shot,false);
        Begin(2.06f); Check(op.emptyGuarded==1 && op.firePending && !op.fireShotSeen,"segment rollover");
        Time.unscaledTime=2.08f; Arrive(shot,false);
        Time.unscaledTime=2.4f; ConsumeRemoteGunOperation(peer);
        Check(!op.firePending && op.emptyGuarded==1,"deadline lost shot");
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) {
            Begin(3+i); Arrive(shot,false); Time.unscaledTime+=0.125f; ConsumeRemoteGunOperation(peer);
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0 && remoteGunEmptyGuardedSamples==1 && !op.firePending,"arrival allocation or false empty");
    }
    public static string Run() {
        Instance=new EtgMultiplayerPlugin(); Instance.Child(); Instance.Shots();
        return "PASS Gunderfury failedTicks=10000 allocated=0 B repeatClones=0 repair=ok\nPASS shortShot=observed probes=ok rollover=ok arrivals=10000 allocated=0 B native=false";
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414,0169'
[EtgMultiplayerPlugin]::Run()
