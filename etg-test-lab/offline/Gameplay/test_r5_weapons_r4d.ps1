#requires -Version 7.0
# Offline C# 5: exercise the production child tick and the accepted 0x77/new-id
# block, operation probes and shot teardown. No game, network or output files.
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
function Read-Plugin($name) {
    $text = if ($name -eq 'Weapons') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Weapons
    } else { [IO.File]::ReadAllText((Resolve-GameplaySourceLeaf $src "EtgMultiplayer$name.cs")) }
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot().Members[0].Members[0]
}
function Pick($type, [string[]]$names) {
    foreach ($name in $names) {
        $hit = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($hit.Count -ne 1) { throw "Missing or ambiguous member: $name" }
        $hit[0].ToString()
    }
}
$child = Read-Plugin GunChildPresentation
$weapons = Read-Plugin Weapons
$shots = Read-Plugin PlayerShots
$members = @(
    Pick $child @('RemoteGunChildPresentation','remoteGunChildPresentations','RemoteGunChildLimit',
        'RemoteGunChildKindNone','RemoteGunChildKindIdleVfx','RemoteGunChildKindGunderfury','RemoteGunChildKindParticles',
        'TickRemoteGunChildPresentation','GunderfuryAttachmentUnchanged','RemoteGunChildKindFor',
        'RemoteGunChildRecord','AttachRemoteGunChild','AttachRemoteGunChildIdle',
        'RetireRemoteGunChildRecord','RetireRemoteGunChildPresentation')
    Pick $weapons @('RemoteGunOperation','remoteGunOperations','RemoteGunFireSampleWindow',
        'IngestRemoteGunOperation','BeginRemoteGunOperation','CloseRemoteGunReload','LatchRemoteGunShot',
        'ConsumeRemoteGunOperation','ResolveRemoteGunFire','RemoteGunShotSeen')
    Pick $shots @('TeammateShotCapacity','SlotEndedShots','CreateEndedTeammateShotsBySlot',
        'endedTeammateShotsBySlot','DestroyTeammateShot')
) -join [Environment]::NewLine
$handle = $shots.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandlePlayerShots' }
$arrival = @($handle.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq '!existing' -and $_.ToString().Contains('shot.firstSeen')
})
if ($arrival.Count -ne 1) { throw 'Expected exactly one first-arrival block' }

$fixture = @"
using System;
using System.Collections.Generic;
namespace UnityEngine { static class Object { public static void Destroy(R5.GameObject root) {} } }
public class R5 {
    $members
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static class Time { public static int frameCount; public static float unscaledTime; }
    const byte PhaseFire=1, PhaseReload=2, PhaseThrownOut=5;
    const ushort NoRemoteGun=65535;
    const int MaxPeers=3;
    bool sessionStarted=true;
    Guid wireSessionId=Guid.NewGuid();
    uint sessionEpoch=1;
    class Peer {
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
    Gun GunTemplateFor(Peer p) { return template; }
    struct RemoteGunVisual { public GameObject go,body; public tk2dBaseSprite sprite; }
    Dictionary<int,RemoteGunVisual> remoteGunVisuals=new Dictionary<int,RemoteGunVisual>();
    int remoteGunChildFailures,remoteGunChildRetired,remoteGunChildAttached,remoteGunChildIneligible,remoteGunChildTicks;
    int clones, errors;
    bool fail=true;
    bool TryCreateRenderOnlyChild(GameObject source, object parent, string name,out GameObject root,out int destroyed) {
        clones++; destroyed=0;
        root=fail ? null : new GameObject { animator=template.controller.idleVFX };
        return !fail;
    }
    void LogGunVfxFailure(string where,Exception error) { errors++; }
    void LogRemoteGunChild(RemoteGunChildPresentation r,string why) {}
    void RetireAllRemoteGunChildPresentations(string why) { throw new Exception(why); }
    void AttachRemoteGunChildParticles(RemoteGunChildPresentation r,Peer p,RemoteGunVisual v,Gun g) {}
    void EnsureRemoteGunChildActivated(RemoteGunChildPresentation r,RemoteGunVisual v) { r.stageActivated=true; }
    void TickRemoteGunChildParticles(RemoteGunChildPresentation r,Peer p) {}
    void TickRemoteGunChildIdleVfx(RemoteGunChildPresentation r) {}
    void TickRemoteGunChildGunderfury(RemoteGunChildPresentation r,Gun g,RemoteGunVisual v) {}
    Dictionary<int,int> BuildGunderfuryTierSpriteMap(GunderfuryController c,Gun g,RemoteGunChildPresentation r) { return null; }
    void Anchor() { remoteGunVisuals[1]=new RemoteGunVisual{go=new GameObject(),body=new GameObject()}; }
    void Ticks(int n) { for(int i=0;i<n;i++){Time.frameCount++;TickRemoteGunChildPresentation(1);} }
    void Child() {
        Anchor(); Ticks(64);
        Check(clones==0 && remoteGunChildIneligible==1,"missing source churn");
        template.controller.idleVFX=new tk2dSpriteAnimator();
        Ticks(64);
        var record=remoteGunChildPresentations[1];
        int reads=template.reads;
        long start=GC.GetAllocatedBytesForCurrentThread();
        Ticks(10000);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0 && errors==0 && clones==1 && record==remoteGunChildPresentations[1]
            && record.root==null && template.reads-reads<=313,"failed attach churn");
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

    class PlayerShotOwnerLease { public Peer owner; public int slot=1; public Guid session; public uint epoch=1,binding=9; }
    class Frame { public int owner=1; public ushort template=107; }
    class PlayerShot { public Frame frame=new Frame(); public float firstSeen; public PlayerShotOwnerLease ownerLease; public bool shell; }
    Dictionary<ulong,PlayerShot> teammateShots=new Dictionary<ulong,PlayerShot>();
    PlayerShotOwnerLease lease;
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease candidate) { return candidate==lease; }
    ushort FromWireGunId(int id) { return (ushort)(id-100); }
    int remoteGunOperationResets,remoteGunOperationStale,remoteGunOperationSegments,remoteGunReloadWindows;
    int remoteGunEmptyGuardedSamples,teammateShotsEnded;
    float RemoteGunReloadDuration(ushort gun) { return 0; }
    void ShotMakeLog(bool sending,Frame f) {}
    void NoteTeammateAuthoritativeShot(int slot,PlayerShot shot) {}
    void SpawnRemoteFireCasing(PlayerShot shot) {}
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
        Check(teammateShots.Count==0 && teammateShotsEnded==1 && op.firePending,"ended before probe");
        Time.unscaledTime=1.11f;
        ConsumeRemoteGunOperation(peer);
        Check(!op.firePending && !op.fireShotSeen && op.emptyGuarded==0,"lost short shot");
        Begin(1.12f);
        Time.unscaledTime=1.14f;
        shot.frame.template=108; Arrive(shot,false); shot.frame.template=107;
        shot.frame.owner=2; Arrive(shot,false); shot.frame.owner=1;
        shot.shell=true; Arrive(shot,false); shot.shell=false;
        lease.binding++; Arrive(shot,false); lease.binding--;
        peer.remoteOperationId--; Arrive(shot,false); peer.remoteOperationId++;
        Arrive(shot,true);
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
        var r=new R5(); r.Child(); r.Shots();
        return "PASS Gunderfury failedTicks=10000 allocated=0 B repeatClones=0 repair=ok\nPASS shortShot=observed probes=ok rollover=ok arrivals=10000 allocated=0 B native=false";
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414,0169'
[R5]::Run()
