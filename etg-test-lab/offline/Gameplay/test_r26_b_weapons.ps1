#requires -Version 7.0
# Offline: compile production members with Framework csc /langversion:5. The
# process-local fixture supplies fake transport, catalog, clocks and Unity objects.
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $repo 'src'
function CheckPath($path) {
    for ($p = Get-Item -LiteralPath $path -Force; $p; $p = $p.Parent) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $p" }
    }
}
CheckPath $PSScriptRoot
CheckPath $src
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function TypeOf($file, $name = 'EtgMultiplayerPlugin') {
    $f = Resolve-GameplaySourceLeaf $src "EtgMultiplayer$file.cs"
    CheckPath $f
    $text = if ($file -eq 'Weapons') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Weapons
    } else { [IO.File]::ReadAllText($f) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $hits = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1) { throw "Expected one $name in $file" }
    $hits[0]
}
function Pick($type, [string[]]$names) {
    foreach ($name in $names) {
        $hits = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($hits.Count -ne 1) { throw "Expected one $name" }
        $hits[0].ToString()
    }
}

$weapons = TypeOf Weapons
$shots = TypeOf PlayerShots
$handler = $shots.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandlePlayerShots' }
$birth = @($handler.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq '!existing' -and $_.ToString().Contains('shot.firstSeen')
})
if ($birth.Count -ne 1) { throw 'Missing accepted first-arrival block' }
$members = @(
    'static class WireProtocol {'
    Pick (TypeOf Protocol WireProtocol) @('Revision','CompatibilityRevision','BasePacketSize')
    '}'
    Pick (TypeOf Identity) 'ProtocolRevision'
    Pick (TypeOf Mod) @('Magic','PacketSize','MsgWeaponDescriptor','MsgWeaponDescriptorRequest','MaxPeers')
    Pick (TypeOf Session) 'PeerTimeout'
    Pick (TypeOf World) 'IsWorldSessionEnvelopeReady'
    Pick (TypeOf Blanks) 'FindPeerBySlot'
    Pick (TypeOf PlayerShotLease) @('PlayerShotOwnerLease','playerShotOwners','playerShotLifetime',
        'PlayerShotPeer','PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
    Pick $shots @('PlayerShotKey','DestroyTeammateShot','RemoteCasingWorldPosition','PlayerShotTerminalReplay',
        'TeammateShotCapacity','SlotEndedShots','CreateEndedTeammateShotsBySlot','endedTeammateShotsBySlot')
    'void Birth(PlayerShot shot, bool existing) { int slot=shot.frame.owner; if(!existing) endedTeammateShotsBySlot[slot].visible++;'
    $birth[0].ToString()
    '}'
    Pick (TypeOf ChallengeFriendlyFire) @('ChallengeFriendlyFireBlankPrefix','ChallengeFriendlyFireVisualEnded',
        'ChallengeFriendlyFireGroup','ChallengeFriendlyFireVisualCurrent')
    Pick (TypeOf ChallengeFriendlyFire ChallengeFriendlyFireWire) 'ShotData'
    Pick (TypeOf CoopPastDuel) @('ScanIncomingDuelTeammateShots','DuelRemoteShotState','DuelPendingHit',
        'CoopPastDuelHitboxHalfWidth','CoopPastDuelHitboxHalfHeight','CoopPastLocalSlot')
    'static class CoopPastDuelRules {'
    Pick (TypeOf CoopPastDuelRules CoopPastDuelRules) @('IsSlotInMask','SegmentHitsBoxT','Finite','InsideBox','ClipAxis')
    '} static class CoopPastDuelWire {'
    Pick (TypeOf CoopPastDuelWire CoopPastDuelWire) 'AttackProjectile'
    '}'
    Pick $weapons @('NoRemoteGun','FromWireGunId','PhaseFire','PhaseThrownOut','WeaponDescriptorSize',
        'WeaponDescriptorKindGun','RemoteWeaponDescriptor','RemoteGunVisual','RemoteSecondarySample',
        'WeaponSecondaryBlockSize','WeaponFooterSize','WeaponFooterOffset','WeaponSecondaryOffset',
        'WeaponMuzzleOverrideOffset','WeaponPhaseOffset','OverrideColorOffset','FlatColorOffset',
        'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','HandOffsetScale','ReadQuantised',
        'WeaponOwnerForSlot','WeaponDescriptorOriginCurrent','SameWeaponIdentity','SameWeaponSample',
        'IngestWeaponDescriptor','HandleClientWeaponDescriptor','HandleClientWeaponDescriptorRequest',
        'PeerForSlot','DescriptorFor','WeaponFooterValid','IngestWeaponFooter','RemoteGunOperation',
        'RemoteGunFireSampleWindow','remoteGunOperations','IngestRemoteGunOperation','BeginRemoteGunOperation',
        'CloseRemoteGunReload','ResolveRemoteGunFire','LatchRemoteGunShot','RemoteGunShotSeen',
        'ConsumeRemoteGunOperation','remoteGunOperationSegments','remoteGunReloadWindows','descriptorAccepted',
        'descriptorLastRefusal','descriptorCollectionUnresolved','remoteGunDescriptors','remoteWeaponDescriptorHeads',
        'remoteGunVisuals','remoteSecondaryGunVisuals','remoteSecondarySamples','scratchGunSlots',
        'scratchSecondaryGunSlots','scratchChargeSlots','remoteChargeStates','secondaryFooterMisses',
        'remoteSecondarySamplesReceived','remoteSecondaryAwaitingDescriptor','remoteSecondaryCollectionMismatches',
        'remoteGunVisualsCreated','remoteGunOutOfHandFrames','remoteGunSpriteUpdates','RemoteAimFlipDebounceSeconds',
        'UpdateRemoteGunVisual','UpdateRemotePrimaryGunVisual','UpdateRemoteSecondaryGunVisual',
        'PruneRemoteGunVisuals','PruneRemoteGunOperations','CollectionHash','GunVisualResource',
        'StartRemoteReloadCasings','RemoteReloadRoutineCurrent','RemoteReloadCasingRoutine',
        'RemoteReloadContext','TakeRemoteReloadLog','RemoteReloadLogLimit','RemoteReloadLogSeconds',
        'remoteReloadLogs','remoteReloadLogAt','remoteReloadShells','ReloadSceneRoutineCurrent',
        'RemoteReloadOrigin','remoteReloadOrigins','DescriptorRefusal','WeaponDescriptorSenderCurrent')
)
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    const int N=8192;
    static int checks, failures;
    static void Check(bool ok,string name) {
        checks++; if (!ok) { failures++; Console.WriteLine("FAIL: "+name); }
    }

    struct PeerHandle : IEquatable<PeerHandle> {
        public int id;
        public bool IsValid { get {return id!=0;} }
        public bool Equals(PeerHandle other) {return id==other.id;}
        public override int GetHashCode() {return id;}
    }
    class Peer {
        public int assignedSlot;
        public uint originBinding,remoteMuzzleOverrideAddress;
        public PeerHandle handle;
        public float lastRx;
        public bool recoveryRequired,transportRecoveryPending,remoteGunGated,presGunPlayed;
        public ushort remoteGunId,remoteGunAngle,remoteGunSprite,remoteOperationId,presGunId,presGunAngle;
        public byte remotePhase,remoteOperationFlags,remoteGunState;
        public Vector2 remoteGunOffset,presGunOffset;
        public Color remoteFlatColor,remoteOverrideColor;
        public bool hasRemoteOverrideColor,hasRemoteFlatColor;
    }
    class SlotTable : Dictionary<int,Peer> {
        public int scans;
        public new Dictionary<int,Peer>.Enumerator GetEnumerator(){scans++;return base.GetEnumerator();}
    }
    readonly SlotTable remotePlayers=new SlotTable();
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
    readonly Peer link=new Peer{assignedSlot=1,originBinding=17,handle=new PeerHandle{id=8}};
    readonly Peer body=new Peer{assignedSlot=1,originBinding=17,handle=new PeerHandle{id=8}};
    readonly Peer other=new Peer{assignedSlot=2,originBinding=19,handle=new PeerHandle{id=9}};
    bool hosting=true,IsClient,sessionStarted=true,ClientRecoveryBlocked,verboseLogs,HasManualPeer=true;
    int myFloor=4,hostFloorCounter=4;
    byte mySlot;
    PeerHandle manualPeer;
    Guid wireSessionId=Guid.NewGuid();
    uint sessionEpoch=2,currentEnvelopeBinding=17;
    long teammateShotsEnded,remoteCasingMountFallbacks;
    int sends,answers;
    byte[] relayed;
    PeerHandle destination;
    void SendWorldPacket(byte[] p,PeerHandle target){sends++;relayed=p;destination=target;}
    void SendWeaponDescriptor(){answers++;}
    void RequestWeaponDescriptor(Peer p){}
    void IngestDeathPresentation(Peer p,byte[] b){}
    void LogBoth(string s){throw new Exception(s);}
    static class Time {public static float unscaledTime=1;}
    static class BraveTime {public static float DeltaTime=1;}
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 zero, right=new Vector2(1,0);
        public float sqrMagnitude {get{return x*x+y*y;}}
        public Vector2 normalized {get{return this;}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}
    }
    public struct Vector3 {
        public float x,y,z;
        public static Vector3 zero;
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
    }
    struct Quaternion {
        public static Quaternion identity;
        public static Quaternion Euler(float a,float b,float c){return identity;}
        public static Vector3 operator *(Quaternion q,Vector3 v){return v;}
    }
    struct Color {public Color(float r,float g,float b,float a){}}
    static class Mathf {
        public static float Abs(float x){return Math.Abs(x);}
        public static float DeltaAngle(float a,float b){return b-a;}
        public static float Max(float x,float y){return Math.Max(x,y);}
    }
    class Transform {
        public Vector3 position;
        public Quaternion rotation,localRotation;
        public Transform Find(string name){return null;}
        public Vector3 InverseTransformPoint(Vector3 point){return point;}
    }
    class GameObject {
        public Transform transform=new Transform();
        public bool activeSelf=true;
        public void SetActive(bool b){activeSelf=b;}
    }
    public class tk2dSpriteCollectionData {public string spriteCollectionName="a"; public object[] spriteDefinitions=new object[5];}
    class Renderer {public bool enabled;}
    class tk2dBaseSprite {
        public Renderer renderer=new Renderer();
        public tk2dSpriteCollectionData Collection;
        public Vector2 WorldCenter;
        public GameObject gameObject=new GameObject();
        public bool FlipY;
        public void UpdateZDepth(){}
    }
    class Gun {
        public GameObject shellCasing=new GameObject(),clipObject=new GameObject();
        public int shellsToLaunchOnReload=1,clipsToLaunchOnReload=1,reloadShellLaunchFrame=1,reloadClipLaunchFrame=1;
        public Transform transform,barrelOffset;
        public string reloadAnimation,emptyReloadAnimation;
    }
    static class PickupObjectDatabase {public static object GetById(int id){return null;}}
    class Catalog {
        readonly Gun gun=new Gun();
        public Gun ShadowGun(ushort id){return gun;}
        public int FromWirePickupId(int id,bool g){return id;}
    }
    readonly Catalog pickupWireMap=new Catalog();
    readonly GunVisualResource asset=new GunVisualResource{collection=new tk2dSpriteCollectionData()};
    bool missing;
    GunVisualResource ResolveGunVisual(ushort id){return missing ? null : asset;}
    GunVisualResource ResolveGunVisualByHash(ushort h,ushort s){return null;}
    GunVisualResource ResolveProvenFormGunVisual(ushort id,ushort h,ushort s){return null;}
    bool GunSpriteDrawable(GunVisualResource a,ushort id){return true;}
    bool MirrorGun(bool b,float a){return b;}
    Action<int> remoteGunVfxReplay;
    void LogRemoteGun(int s,Peer p,string reason){}
    void RetireRemoteCharge(int s,string reason){}
    void ReleaseRemoteCharge(int s,string reason){remoteChargeStates.Remove(s);}
    void RetireRemoteGunPresentation(int s,string reason){}
    void TickRemoteGunPresentation(int s,Peer p,RemoteWeaponDescriptor d,RemoteGunVisual v){}
    void UpdateRemoteChargeVisual(int s,Peer p,GameObject o,GunVisualResource a,RemoteWeaponDescriptor d,float x,bool b){}
    class RemoteChargeState{}
    // This fixture never starts a continuous muzzle effect (Tick above is a native-boundary
    // stand-in). The sweep still resets the shared scratch list. R19B exercises live records.
    sealed class EmptyMuzzlePresentations {
        internal void Prune(EtgMultiplayerPlugin owner,List<int> scratch){scratch.Clear();}
    }
    readonly EmptyMuzzlePresentations gunPresentation=new EmptyMuzzlePresentations();
    void DisposeRemoteGunVisual(int s,string reason){remoteGunVisuals.Remove(s);}
    void DisposeRemoteSecondaryGunVisual(int s,string reason){remoteSecondaryGunVisuals.Remove(s);}
    RemoteGunVisual Visual(GameObject g,RemoteWeaponDescriptor d,ushort id,ushort sprite) {
        return new RemoteGunVisual{go=new GameObject(),body=g,origin=d,gunId=id,spriteId=sprite,
            sprite=new tk2dBaseSprite{Collection=asset.collection}};
    }
    RemoteGunVisual CreateRemoteGunVisual(int s,Peer p,GunVisualResource a,GameObject g,RemoteWeaponDescriptor d){
        return Visual(g,d,d.gunId,p.remoteGunSprite);
    }
    RemoteGunVisual CreateRemoteSecondaryGunVisual(int s,GameObject g,RemoteWeaponDescriptor d,GunVisualResource a,ushort i){
        return Visual(g,d,d.secondaryGunId,i);
    }
    bool ApplyRemoteGunSprite(int s,ref RemoteGunVisual v,GunVisualResource a,ushort i){return true;}
    bool ApplyRemoteSecondaryGunSprite(int s,ref RemoteGunVisual v,GunVisualResource a,ushort i){return true;}
    float RemoteGunReloadDuration(ushort id){return 1;}
    class Rate {public float Value=20;}
    readonly Rate cfgSendRateHz=new Rate();
    float RemoteGunClipFps(Gun g,string clip,out bool fallback){fallback=false;return 10;}
    readonly List<IEnumerator> routines=new List<IEnumerator>();
    void StartCoroutine(IEnumerator e){if(e.MoveNext())routines.Add(e);}
    int shells,clips;
    float shellX,clipX;
    void SpawnRemoteShellCasing(GameObject go,Vector3 p,float a){shells++;shellX=p.x;}
    void SpawnRemoteReloadClip(GameObject go,Vector3 p,float a){clips++;clipX=p.x;}
    void Finish(){foreach(IEnumerator e in routines) Check(!e.MoveNext(),"delay tick");routines.Clear();}

    class NetworkProjectile {public byte owner=1,kind=1,flags,module,variant; public ushort template=7;}
    class PlayerShot {
        public PlayerShotOwnerLease ownerLease;
        public bool shell;
        public float firstSeen;
        public NetworkProjectile frame=new NetworkProjectile();
        public tk2dBaseSprite visual=new tk2dBaseSprite();
    }
    class ShotTable : Dictionary<ulong,PlayerShot> {
        public int scans;
        public new Dictionary<ulong,PlayerShot>.Enumerator GetEnumerator(){scans++;return base.GetEnumerator();}
    }
    readonly ShotTable teammateShots=new ShotTable();
    readonly PlayerShot shot=new PlayerShot();
    int authoritative,casing;
    void ShotMakeLog(bool outgoing,NetworkProjectile f){}
    void NoteTeammateAuthoritativeShot(int slot,PlayerShot s){authoritative++;}
    void SpawnRemoteFireCasing(PlayerShot s){casing++;}
    void ReleaseTeammateShotToPool(PlayerShot s){s.firstSeen=0;s.ownerLease=null;}
    class Health {public bool IsVulnerable=true;}
    class PlayerController {public Health healthHaver=new Health();public bool IsDodgeRolling;}
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    byte coopPastDuelAliveMask=3;
    bool coopPastDuelLocalDead,coopPastDuelLocalSpectator;
    readonly HashSet<ulong> duelBlankTerminatedShots=new HashSet<ulong>();
    readonly Dictionary<ulong,DuelRemoteShotState> duelRemoteShotStates=new Dictionary<ulong,DuelRemoteShotState>();
    readonly List<DuelPendingHit> duelBatchHits=new List<DuelPendingHit>();
    bool TryGetDuelSlotPosition(int slot,out Vector2 p){p=Vector2.zero;return true;}
    void SendClientDuelAttackUplink(DuelPendingHit hit){throw new Exception("unexpected uplink");}
    class Projectile {public tk2dBaseSprite sprite;public bool ImmuneToBlanks,ForcePlayerBlankable;}
    class ChallengeRoomGroup {public bool ForceStopped; public uint Generation;}
    readonly Dictionary<int,ChallengeRoomGroup> challengeRoomGroups=new Dictionary<int,ChallengeRoomGroup>();
    class ChallengeFriendlyFireArmedShot {
        public int OwnerSlot,RoomKey;
        public uint ShotId,Generation;
        public Projectile SourceProjectile;
        public bool VisualEnded;
        public PlayerShotOwnerLease VisualOwner;
        public float VisualFirstSeen;
        public ShotData Source;
    }
    readonly Dictionary<Projectile,PlayerShot> localPlayerShots=new Dictionary<Projectile,PlayerShot>();
    readonly Dictionary<ulong,ChallengeFriendlyFireArmedShot> challengeFriendlyFireArmed=new Dictionary<ulong,ChallengeFriendlyFireArmedShot>();
    readonly List<ChallengeFriendlyFireArmedShot> challengeFriendlyFireBlankCapture=new List<ChallengeFriendlyFireArmedShot>();
    void ChallengeFriendlyFireSendArm(ChallengeFriendlyFireArmedShot x){throw new Exception("unexpected arm");}

    readonly byte[] pose=new byte[WeaponFooterOffset+WeaponFooterSize];
    static void Put(byte[] b,int i,uint x,int n=2){
        for(int k=0;k<n;k++)b[i+k]=(byte)(x>>(8*k));
    }
    byte[] Packet(ushort rev,uint tick,ushort secondary=8) {
        var b=new byte[WeaponDescriptorSize];
        Put(b,0,Magic,4); b[4]=MsgWeaponDescriptor;b[5]=1;b[6]=ProtocolRevision;b[7]=WeaponDescriptorKindGun;
        Put(b,8,rev);Put(b,10,7);Put(b,14,CollectionHash(asset.collection));Put(b,28,tick,4);
        Put(b,32,(uint)(IsClient?myFloor:hostFloorCounter),4);Put(b,36,body.originBinding,4);
        Put(b,40,secondary);Put(b,44,CollectionHash(asset.collection));b[57]=1;
        return b;
    }
    void Pose(ushort op,byte phase,byte offPhase=PhaseIdle,byte offFlags=0,ushort revision=1,ushort offGun=8){
        Put(pose,28,op,4);
        pose[WeaponFooterOffset]=ProtocolRevision; Put(pose,WeaponFooterOffset+1,7);
        Put(pose,WeaponFooterOffset+8,256);pose[WeaponPhaseOffset]=phase; Put(pose,WeaponPhaseOffset+1,op);
        pose[WeaponSecondaryOffset]=1|RemoteSecondarySample.Versioned;pose[WeaponSecondaryOffset+5]=offFlags;
        Put(pose,WeaponMuzzleOverrideOffset,revision);Put(pose,WeaponMuzzleOverrideOffset+2,offGun);
        Put(pose,WeaponSecondaryOffset+6,768);pose[WeaponSecondaryOffset+10]=offPhase;
        Put(pose,WeaponSecondaryOffset+11,op); IngestWeaponFooter(body,pose);
    }
    EtgMultiplayerPlugin(){
        Instance=this;
        peers[link.handle]=link;peers[other.handle]=other;remotePlayers[1]=body;remotePlayers[2]=other;
        ghosts[1]=new GameObject();
        Bind();
    }
    void Bind(){
        shot.ownerLease=playerShotOwners[1]=new PlayerShotOwnerLease{owner=PlayerShotPeer(1),slot=1,host=manualPeer,
            client=IsClient,session=wireSessionId,epoch=sessionEpoch,binding=link.originBinding,
            floor=IsClient?myFloor:hostFloorCounter,lifetime=playerShotLifetime};
    }
    void SharedShots(){
        Time.unscaledTime=1;
        Check(shot.ownerLease.owner==link && link!=body && PlayerShotOwnerCurrent(shot.ownerLease),"distinct host owners");
        ulong key=PlayerShotKey(1,22);
        teammateShots[key]=shot; Birth(shot,false);
        Check(remoteGunOperations.ContainsKey(1) && remoteGunOperations[1].owner==body,"early host shot belongs to slot");
        challengeRoomGroups[3]=new ChallengeRoomGroup{Generation=2};
        var armed=new ChallengeFriendlyFireArmedShot{OwnerSlot=1,ShotId=22,RoomKey=3,Generation=2,
            Source=new ShotData{Template=shot.frame.template,Kind=shot.frame.kind}};
        challengeFriendlyFireArmed[key]=armed;
        ScanIncomingDuelTeammateShots(false);ScanIncomingDuelTeammateShots(false);
        ChallengeFriendlyFireBlankPrefix(Vector2.zero,1,true);
        Check(duelBatchHits.Count==1 && duelBatchHits[0].Attacker==1 && duelBatchHits[0].ShotId==22
            && duelBatchHits[0].Target==0 && challengeFriendlyFireBlankCapture.Count==1
            && challengeFriendlyFireBlankCapture[0]==armed,"duel once, FF selects same shot");
        DestroyTeammateShot(key,shot);Check(armed.VisualEnded && teammateShots.Count==0,"FF terminal after pooling");
        Time.unscaledTime=1.125f;Pose(65535,PhaseFire);ConsumeRemoteGunOperation(body);
        var op=remoteGunOperations[1];
        Check(!op.firePending && remoteGunEmptyGuardedSamples==0,"host early pooled evidence");
        Pose(1,PhaseFire);Check(op.firePending,"no reuse after rollover");
        shot.ownerLease=playerShotOwners[1];teammateShots[key]=shot;
        Birth(shot,false);DestroyTeammateShot(key);
        ConsumeRemoteGunOperation(body);
        Check(!op.firePending && op.emptyGuarded==0 && authoritative==2 && casing==2 && duelBatchHits.Count==1,
            "host late pooled evidence; presentation never creates gameplay events");
        Pose(2,PhaseFire);shot.ownerLease=playerShotOwners[1];shot.firstSeen=Time.unscaledTime;
        body.originBinding++; Check(!LatchRemoteGunShot(shot),"wrong presentation binding");body.originBinding--;
        link.originBinding++; Check(!LatchRemoteGunShot(shot),"wrong connection binding");link.originBinding--;
        link.recoveryRequired=true;Check(!LatchRemoteGunShot(shot),"recovery");link.recoveryRequired=false;
        hostFloorCounter++; Check(!LatchRemoteGunShot(shot),"old floor");hostFloorCounter--;
        shot.shell=true;Check(!LatchRemoteGunShot(shot),"shell");shot.shell=false;
        shot.frame.template=8;Check(!LatchRemoteGunShot(shot),"wrong gun");shot.frame.template=7;
        teammateShots[key]=shot;
        Check(!RemoteGunShotSeen(op),"same arrival time must not be reused");
        Time.unscaledTime+=0.0625f;shot.firstSeen=Time.unscaledTime;
        Check(RemoteGunShotSeen(op) && !RemoteGunShotSeen(op),"host live fallback once for newer arrival");
        teammateShots.Remove(key);
        hosting=false;IsClient=true;mySlot=2;sessionEpoch++;Bind();Pose(1,PhaseFire);
        Check(shot.ownerLease.owner==body && LatchRemoteGunShot(shot),"client retains slot-owned evidence");
        var stale=shot.ownerLease;Bind();shot.ownerLease=stale;
        Check(!LatchRemoteGunShot(shot),"retired lease");
    }
    void Authority(){
        var b=Packet(65535,0xffffffff);
        var ask=new byte[12];Put(ask,0,Magic,4);ask[4]=MsgWeaponDescriptorRequest;ask[6]=ProtocolRevision;ask[7]=1;
        currentEnvelopeBinding=16;
        HandleClientWeaponDescriptor(b,link);HandleClientWeaponDescriptorRequest(ask,link);
        Check(DescriptorFor(1)==null && sends==0 && answers==0,"old envelope not installed, relayed or answered");
        currentEnvelopeBinding=17;link.originBinding=16;HandleClientWeaponDescriptor(Packet(1,1),link);
        Check(sends==0,"wrong connection binding");
        link.originBinding=17;sends=answers=0;remoteGunDescriptors.Clear();remoteWeaponDescriptorHeads.Clear();
        var retired=new Peer{assignedSlot=1,originBinding=17,handle=link.handle};
        HandleClientWeaponDescriptor(b,retired);HandleClientWeaponDescriptorRequest(ask,retired);
        Check(sends==0 && answers==0 && DescriptorFor(1)==null,"stale connection instance denied");
        var foreign=Packet(1,1);Put(foreign,36,99,4);HandleClientWeaponDescriptor(foreign,link);
        Put(foreign,36,17,4);Put(foreign,32,3,4);HandleClientWeaponDescriptor(foreign,link);
        Check(sends==0 && DescriptorFor(1)==null,"wrong embedded binding and floor refused");
        HandleClientWeaponDescriptor(b,other);Check(sends==0,"other slot denied");
        HandleClientWeaponDescriptor(b,link);var original=DescriptorFor(1);
        Check(original!=null && original.owner==body && sends==1 && destination.Equals(other.handle)
            && relayed!=b && relayed[5]==1,"one relay to other client");
        b[12]=3;HandleClientWeaponDescriptor(b,link);
        Check(DescriptorFor(1)==original && original.sample[12]==0 && relayed[12]==0 && sends==1,"same-tick conflict and ownership");
        b[12]=0;HandleClientWeaponDescriptor(b,link);Check(sends==1,"duplicate");
        HandleClientWeaponDescriptor(Packet(65535,1),link);HandleClientWeaponDescriptor(Packet(1,2),link);
        HandleClientWeaponDescriptor(Packet(65535,3),link);HandleClientWeaponDescriptor(Packet(1,1),link);
        Check(sends==3 && DescriptorFor(1).equipmentRevision==1 && DescriptorFor(1).sourceTick==2,"revision and source tick order");
        HandleClientWeaponDescriptorRequest(ask,link);
        ask[5]=2;HandleClientWeaponDescriptorRequest(ask,link);
        Check(answers==1 && sends==4 && destination.Equals(other.handle),"request routing");
        missing=true;var deferred=Packet(2,3);HandleClientWeaponDescriptor(deferred,link);
        Check(sends==5 && DescriptorFor(1).equipmentRevision==1,"fresh unresolved forwarded");
        missing=false;HandleClientWeaponDescriptor(deferred,link);
        Check(sends==5 && DescriptorFor(1).equipmentRevision==2,"identical catalog retry no second relay");
        hostFloorCounter++;Check(DescriptorFor(1)==null,"descriptor floor");hostFloorCounter--;
        body.originBinding=link.originBinding=currentEnvelopeBinding=25;HandleClientWeaponDescriptor(Packet(1,1),link);
        Check(sends==6 && DescriptorFor(1).originBinding==25,"rebind accepts new revision namespace");
    }
    void Hands(){
        IngestWeaponDescriptor(body,Packet(1,1));
        Pose(1,PhaseIdle);UpdateRemoteGunVisual(body,ghosts[1]);
        Check(remoteSecondaryGunVisuals.Count==1,"pair drawn");
        Pose(2,PhaseIdle,PhaseThrownOut);UpdateRemoteGunVisual(body,ghosts[1]);
        Check(!remoteSecondarySamples[1].present && remoteSecondaryGunVisuals.Count==0 && remoteGunVisuals.Count==1,
            "secondary throw leaves primary");
        Pose(3,PhaseIdle,PhaseIdle,32);UpdateRemoteGunVisual(body,ghosts[1]);
        Check(remoteSecondaryGunVisuals.Count==0 && !remoteSecondarySamples[1].present,"secondary detached");
        Pose(4,PhaseIdle);UpdateRemoteGunVisual(body,ghosts[1]);Check(remoteSecondaryGunVisuals.Count==1,"secondary returns");
        Pose(5,PhaseReload);Pose(5,PhaseReload);
        Pose(4,PhaseReload);Pose(5,PhaseReload);
        Check(routines.Count==1,"primary duplicate suppressed");
        hostFloorCounter++;Finish();hostFloorCounter--;
        Check(shells==0 && clips==0,"delayed reload floor cancel");
        Pose(6,PhaseReload);sessionEpoch++;Finish();
        Check(shells==0 && clips==0,"delayed reload epoch cancel");
        Pose(7,PhaseReload);body.originBinding++;Pose(7,PhaseReload);
        Check(routines.Count==2,"rebound same operation restarted");
        Finish();Check(shells==1 && clips==1,"only current origin runs");
        shells=clips=0;
        IngestWeaponDescriptor(body,Packet(1,3));
        remoteSecondaryGunVisuals.Clear();Pose(8,PhaseIdle,PhaseReload);
        StartRemoteReloadCasings(1,body,true,8,8);Finish();
        Check(shells==1 && clips==1 && shellX==3 && clipX==3,"secondary fallback uses right offset");
        Pose(8,PhaseIdle,PhaseReload);StartRemoteReloadCasings(1,body,true,8,8);
        Check(routines.Count==0,"secondary visual rebuild does not replay the same operation");
        Pose(9,PhaseIdle,PhaseReload);StartRemoteReloadCasings(1,body,true,8,9);
        Check(routines.Count==1,"secondary pending before swap");
        IngestWeaponDescriptor(body,Packet(2,4,9));Finish();
        Check(shells==1 && clips==1,"secondary swapped during wait");
        Pose(10,PhaseIdle,PhaseReload,0,2,9);StartRemoteReloadCasings(1,body,true,9,10);
        Check(routines.Count==1 && remoteSecondarySamples[1].Matches(DescriptorFor(1)),"replacement pending before session change");
        wireSessionId=Guid.NewGuid();Finish();Check(shells==1 && clips==1,"session replaced");
    }
    void Prune(){
        IngestWeaponDescriptor(body,Packet(1,1));
        Pose(1,PhaseIdle);UpdateRemoteGunVisual(body,ghosts[1]);
        PruneRemoteGunVisuals();
        Check(remoteGunVisuals.Count==1 && remoteSecondaryGunVisuals.Count==1 && remoteGunOperations.Count==1,
            "live slot kept");
        Check(remotePlayers.scans==0,"no nested roster scan");
        body.originBinding++;PruneRemoteGunVisuals();
        Check(remoteGunVisuals.Count==0 && remoteSecondaryGunVisuals.Count==0 && remoteGunOperations.Count==0,
            "stale binding pruned");
    }
    long Warm(){
        var b=Packet(1,1);HandleClientWeaponDescriptor(b,link);Pose(1,PhaseIdle);
        var stale=Packet(65535,0);var d=DescriptorFor(1);
        for(int i=0;i<256;i++){HandleClientWeaponDescriptor(b,link);HandleClientWeaponDescriptor(stale,link);}
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<N;i++){HandleClientWeaponDescriptor(b,link);HandleClientWeaponDescriptor(stale,link);}
        long dup=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(sends==1 && descriptorStale==(N+256)*2,"all duplicates and stale rejected");
        UpdateRemoteGunVisual(body,ghosts[1]);
        // A valid host-side arrival must resolve without probing unrelated
        // duel/FF replicas. Keep the fallback for genuinely missing evidence.
        for(uint id=1;id<1024;id++){
            var unrelated=new PlayerShot();unrelated.frame.owner=2;
            teammateShots[PlayerShotKey(2,id)]=unrelated;
        }
        long shots=0;
        for(int i=0;i<N+256;i++){
            if(i==256)start=GC.GetAllocatedBytesForCurrentThread();
            Time.unscaledTime=i+2;Pose((ushort)(i+2),PhaseFire);
            shot.firstSeen=Time.unscaledTime;LatchRemoteGunShot(shot);ConsumeRemoteGunOperation(body);
            PruneRemoteGunVisuals();
        }
        shots=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(remoteGunEmptyGuardedSamples==0 && !remoteGunOperations[1].firePending,"warm host attribution");
        Check(remotePlayers.scans==0,"warm direct slot lookup");
        Check(teammateShots.Count==1023 && teammateShots.scans==0,"no full-table probes for observed host shots");
        // Three refusal paths. The explicit diagnostic read is outside the render loop.
        d.collectionHash++;d.secondaryCollectionHash++;
        long misses=0;
        for(int i=0;i<N+256;i++){
            if(i==256)start=GC.GetAllocatedBytesForCurrentThread();
            missing=(i&1)==0;UpdateRemoteGunVisual(body,ghosts[1]);
        }
        misses=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(descriptorHashMismatch==(N+256)/2 && remoteSecondaryCollectionMismatches==(N+256)/2
            && descriptorCollectionUnresolved==(N+256)/2,"all miss counters");
        Check(descriptorLastRefusal.ToString()=="secondary gun8 remote"+d.secondaryCollectionHash+
            " local"+CollectionHash(asset.collection)+" sprite0","last diagnostic preserved");
        Console.WriteLine("warm={0} rejectedDescriptorBytes={1} shotPruneBytes={2} drawMissBytes={3} rosterScans={4} shotScans={5}",
            N,dup,shots,misses,remotePlayers.scans,teammateShots.scans);
        Check(dup==0 && shots==0 && misses==0,"0 B after warm-up");
        return dup+shots+misses;
    }
    public static int Run(){
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==403 && WeaponDescriptorSize==58
            && WeaponFooterSize==42,"wire");
        new EtgMultiplayerPlugin().SharedShots();new EtgMultiplayerPlugin().Authority();
        new EtgMultiplayerPlugin().Hands();new EtgMultiplayerPlugin().Prune();
        long allocated=new EtgMultiplayerPlugin().Warm();
        Console.WriteLine("R26B checks={0} failures={1} allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false",
            checks,failures,allocated,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures;
    }
'@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r26b-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $dir 'R26B.cs'
$dll = Join-Path $dir 'R26B.dll'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$created = (New-Item -ItemType Directory -Path $dir).CreationTimeUtc
try {
    CheckPath $dir
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllLines($source,[string[]](@($fixture) + $members + @('}')),[Text.UTF8Encoding]::new($true))
    & $csc /noconfig /nologo /utf8output /langversion:5 /target:library /optimize+ /r:System.dll /r:System.Core.dll '/nowarn:0649,0414,0169' "/out:$dll" $source (Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerWeaponRefactorRules.cs')
    if ($LASTEXITCODE -ne 0) { throw "C#5 compile failed: $LASTEXITCODE" }
    $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $failed = $asm.GetType('EtgMultiplayerPlugin',$true)::Run()
    if ($failed -ne 0) { throw "R26B: $failed failures" }
}
finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    CheckPath $dir
    if ((Get-Item -LiteralPath $dir -Force).CreationTimeUtc -ne $created) { throw 'Scratch directory replaced' }
    foreach ($file in $source,$dll) {
        if (Test-Path -LiteralPath $file) { CheckPath $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($dir)
}
