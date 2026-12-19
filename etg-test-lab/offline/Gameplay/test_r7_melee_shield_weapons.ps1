#requires -Version 7.0
# Offline only. Compile actual production members and the accepted new-shot block
# with the .NET Framework C# 5 compiler. Unity, Harmony dispatch and transport are stubs.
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

function Read-Plugin([string]$Name) {
    $text = [IO.File]::ReadAllText((Resolve-GameplaySourceLeaf $src "EtgMultiplayer$Name.cs"))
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

$mastery = Read-Plugin MasteryHiddenFloor
$shots = Read-Plugin PlayerShots
$install = Pick $mastery 'InstallMasteryAndHiddenFloorHooks'
if (!$install.Contains('InstallActiveShieldBindingHooks(harmony)')) { throw 'Missing shield reset registration' }
$handler = $shots.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandlePlayerShots' }
$arrival = @($handler.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq '!existing' -and $_.ToString().Contains('shot.firstSeen')
})
if ($arrival.Count -ne 1) { throw 'Expected one accepted first-arrival block' }
$members = @(
    Pick (Read-Plugin MeleeBlank) @('MeleeReloadCapture','freeMeleeReloadCapture','MeleeReloadBlank','MeleeBlankProjectile')
    Pick (Read-Plugin ActiveShield) @('activeItemLocalShields','ActiveItemRequestFlagsShieldEnded',
        'InstallActiveShieldBindingHooks','ClearLocalActiveShieldsPrefix','ActiveItemShieldEndPostfix',
        'ActiveItemShieldWindow','ApplyActiveItemShieldWindow')
    Pick (Read-Plugin ActiveEffects) @('ClearLocalActiveItemBinding','RestoreActiveItemOrdinal','ActiveItemShieldPostfix',
        'activeItemLocalCheeses')
    Pick $mastery @('KiPulseActivated','BuildKiPulseActivatedGetter','KiPulseActivateMethod','ClientKiPulseRollFramePostfix')
    Pick (Read-Plugin GunChildPresentation) @('RemoteGunChildPresentation','remoteGunChildPresentations',
        'RemoteGunChildLimit','RemoteGunChildKindNone','RemoteGunChildKindIdleVfx','RemoteGunChildKindGunderfury',
        'RemoteGunChildKindParticles','TickRemoteGunChildPresentation','GunderfuryAttachmentUnchanged',
        'RemoteGunChildKindFor','RemoteGunChildRecord','AttachRemoteGunChild','AttachRemoteGunChildIdle',
        'RetireRemoteGunChildRecord','RetireRemoteGunChildPresentation')
    Pick (Read-Plugin Weapons) @('RemoteGunOperation','remoteGunOperations','RemoteGunFireSampleWindow',
        'IngestRemoteGunOperation','BeginRemoteGunOperation','CloseRemoteGunReload','LatchRemoteGunShot',
        'ConsumeRemoteGunOperation','ResolveRemoteGunFire','RemoteGunShotSeen','WeaponOwnerForSlot',
        'NoRemoteGun','FromWireGunId')
    Pick (Read-Plugin PlayerShotLease) @('PlayerShotOwnerLease','playerShotOwners','playerShotLifetime',
        'PlayerShotPeer','PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent')
    Pick $shots @('TeammateShotCapacity','SlotEndedShots','CreateEndedTeammateShotsBySlot',
        'endedTeammateShotsBySlot','DestroyTeammateShot')
) -join [Environment]::NewLine
$rule = Pick (Read-Plugin MasteryHiddenFloorRules) 'ShouldCheckClientOwnerlessKiPulse'
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
namespace UnityEngine { static class Object { public static void Destroy(EtgMultiplayerPlugin.GameObject go) {} } }
public class EtgMultiplayerPlugin {
    $members
    static class MasteryHiddenFloorRules { $rule }
    static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
        typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    static void Warm(string label, Action frame) {
        for (int i=0; i<128; i++) frame();
        long start=Allocated();
        for (int i=0; i<10000; i++) frame();
        long bytes=Allocated()-start;
        Check(bytes==0, label+" allocated "+bytes+" B");
        Console.WriteLine("PASS "+label+" iterations=10000 allocated="+bytes+" B");
    }
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted=true, IsClient=true;
    static class Time { public static float unscaledTime; public static int frameCount; }
    public struct Vector2 {
        public float x;
        public Vector2 XY() { return this; }
        public float sqrMagnitude { get { return x*x; } }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2 { x=a.x-b.x }; }
    }
    public class PlayerController {
        public enum DodgeRollState { Ground, InAir }
        public DodgeRollState CurrentRollState;
        public Vector2 CenterPosition;
    }
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    readonly PlayerController player=GameManager.Instance.PrimaryPlayer;
    class Projectile {
        public bool collidesWithPlayer=true,collidesWithEnemies,retire=true;
        public object Owner;
        public int deaths;
        public class Pose { public Vector2 position; }
        public Pose transform=new Pose();
        public void DieInAir(bool a,bool b,bool c,bool early) {
            deaths++;
            if(retire) Instance.remoteProjectileIds.Remove(this);
        }
    }
    readonly Dictionary<Projectile,uint> remoteProjectileIds=new Dictionary<Projectile,uint>();
    int contacts;
    uint lastContact;
    bool lastEarly;
    void QueueProjectileContact(uint id,bool early) { contacts++; lastContact=id; lastEarly=early; }
    static class SilencerInstance {
        public static Projectile target;
        public static void DestroyBulletsInRange(Vector2 v,float r,bool enemies,bool players,PlayerController p,
            bool reflect,float? old,bool use,Action<Projectile> callback) {
            Projectile current=target;
            if(current==null) return;
            if(use && callback!=null) callback(current);
            current.DieInAir(false,false,false,true);
        }
    }
    readonly Gun reloadGun=new Gun();
    readonly Projectile outer=new Projectile(),inner=new Projectile();
    int forwarded;
    void Reload(bool use,Action<Projectile> callback) {
        MeleeReloadBlank(new Vector2(),1,true,false,player,false,null,use,callback,reloadGun);
    }
    void Nested(Projectile p) {
        Check(p==outer, "wrong forwarded projectile");
        forwarded++;
        SilencerInstance.target=inner;
        remoteProjectileIds[inner]=23;
        Reload(false,null);
        Check(lastContact==23, "inner capture lost");
        SilencerInstance.target=outer;
    }
    void Melee() {
        reloadGun.CurrentOwner=player;
        var friendly=new Projectile { collidesWithPlayer=false,collidesWithEnemies=true };
        remoteProjectileIds[friendly]=7;
        Warm("ownerless reflection",delegate { MeleeBlankProjectile(friendly,false,false,false,true); });
        Check(friendly.deaths==0 && contacts==0 && remoteProjectileIds.ContainsKey(friendly),"friendly destroyed");
        friendly.collidesWithPlayer=true;
        MeleeBlankProjectile(friendly,false,false,false,false);
        Check(friendly.deaths==1 && contacts==1 && lastContact==7 && !lastEarly,"hostile slash");
        friendly.retire=false;
        remoteProjectileIds[friendly]=8;
        MeleeBlankProjectile(friendly,false,false,false,true);
        Check(contacts==1 && friendly.deaths==2,"surviving projectile reported");
        friendly.collidesWithPlayer=false;
        IsClient=false; MeleeBlankProjectile(friendly,false,false,false,true); IsClient=true;
        remoteProjectileIds.Remove(friendly); MeleeBlankProjectile(friendly,false,false,false,true);
        Check(friendly.deaths==4 && contacts==1,"host/local native path changed");
        Warm("empty reload",delegate { Reload(false,null); });
        Action<Projectile> nested=Nested;
        SilencerInstance.target=outer;
        remoteProjectileIds[outer]=9;
        try { Reload(true,delegate { throw new InvalidOperationException(); }); throw new Exception("swallowed callback"); }
        catch(InvalidOperationException) {}
        remoteProjectileIds.Remove(outer);
        SilencerInstance.target=null;
        Reload(false,nested);
        Check(contacts==1 && forwarded==0 && freeMeleeReloadCapture.targets.Count==0
            && freeMeleeReloadCapture.callback==null && freeMeleeReloadCapture.plugin==null,"exception retained capture");
        SilencerInstance.target=outer;
        Warm("nested reload",delegate {
            int before=contacts;
            remoteProjectileIds[outer]=13;
            Reload(true,nested);
            Check(contacts==before+2 && lastContact==13 && lastEarly,"outer capture lost");
        });
        Check(forwarded==10128,"callback multiplicity");
        SilencerInstance.target=null;
    }
    static class AccessTools {
        const BindingFlags Methods=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static;
        public static FieldInfo Field(Type type,string name) { return type.GetField(name,Methods); }
        public static MethodInfo Method(Type type,string name,Type[] args) { return type.GetMethod(name,Methods,null,args,null); }
        public static MethodInfo DeclaredMethod(Type type,string name) { return type.GetMethod(name,Methods|BindingFlags.DeclaredOnly); }
    }
    class HarmonyMethod {
        public MethodInfo method;
        public HarmonyMethod(Type type,string name) { method=AccessTools.DeclaredMethod(type,name); }
    }
    class Harmony {
        internal readonly Dictionary<string,Action<EtgMultiplayerPlugin>> hooks=new Dictionary<string,Action<EtgMultiplayerPlugin>>();
        internal void Patch(MethodInfo target,HarmonyMethod prefix) {
            hooks.Add(target.Name,(Action<EtgMultiplayerPlugin>)Delegate.CreateDelegate(typeof(Action<EtgMultiplayerPlugin>),prefix.method));
        }
    }
    public class ActiveShieldItem { public int PickupObjectId=31; public bool IsCurrentlyActive=true; }
    class PendingActiveItemRequest {
        public int itemId; public uint ordinal; public byte profile,flags; public float deadline;
    }
    static class PendingActiveUseBatch { public static List<int> armed=new List<int>(); }
    const byte ActiveProfileShield=5;
    const float ActiveItemGiveUpSeconds=3;
    readonly List<PendingActiveItemRequest> activeItemPending=new List<PendingActiveItemRequest>(),activeItemLate=new List<PendingActiveItemRequest>();
    class CheeseWheelItem {}
    readonly List<int> activeItemAckPackets=new List<int>(),activeItemAckOrder=new List<int>(),activeItemHealAppliedKeys=new List<int>(),teleporterUses=new List<int>();
    object activeItemUseInFlightBatch;
    readonly byte[][] lastActiveItemRequestByProfile=new byte[6][];
    readonly Dictionary<int,ActiveItemShieldWindow> activeItemShieldUntil=new Dictionary<int,ActiveItemShieldWindow>();
    byte[] lastActiveItemRequestPacket;
    int activeItemRetryCursor,activeItemLocalBoundSlot,shieldEnds;
    uint activeItemFairyGrants,activeItemUseOrdinal,activeItemRestoredOrdinal;
    bool clientRecoveryRequired;
    void ClearActiveItemSlotReceipts(int slot) {}
    PlayerController LocalOwnerForActiveItem(ActiveShieldItem item) { return player; }
    bool IsManagedActiveProfile(ActiveShieldItem item,byte profile) { return profile==ActiveProfileShield; }
    uint SubmitActiveProfile(ActiveShieldItem item,byte profile,Vector2 center,bool replaced) { return ++activeItemUseOrdinal; }
    void SendActiveItemRequest(PendingActiveItemRequest request) {
        Check(request.flags==0x40 && request.profile==5,"wrong shield flags");
        shieldEnds++;
        ApplyActiveItemShieldWindow(1,request.ordinal,0);
    }
    void Shields() {
        var hooks=new Harmony();
        InstallActiveShieldBindingHooks(hooks);
        var old=new ActiveShieldItem(); var current=new ActiveShieldItem();
        ActiveItemShieldPostfix(old,player);
        hooks.hooks["ClearLocalActiveItemBinding"](this);
        ClearLocalActiveItemBinding(1,1,true,true);
        Check(activeItemLocalShields.Count==0 && activeItemUseOrdinal==0,"stale binding");
        ActiveItemShieldPostfix(current,player);
        ApplyActiveItemShieldWindow(1,1,5);
        Warm("stale shield end",delegate { ActiveItemShieldEndPostfix(old); });
        Check(shieldEnds==0 && activeItemPending.Count==0 && activeItemShieldUntil[1].until==5,"old ordinal closed new shield");
        ActiveItemShieldEndPostfix(current); ActiveItemShieldEndPostfix(current);
        Check(shieldEnds==1 && activeItemPending.Count==1 && activeItemShieldUntil[1].until==0,"current end lost or duplicated");
        ActiveItemShieldPostfix(old,player);
        hooks.hooks["RestoreActiveItemOrdinal"](this);
        RestoreActiveItemOrdinal(128);
        Check(activeItemLocalShields.Count==0,"stale recovery mapping");
        ActiveItemShieldEndPostfix(old);
        Check(activeItemPending.Count==0 && shieldEnds==1,"stale recovery end");
    }
    static class StaticReferenceManager { public static List<Projectile> AllProjectiles=new List<Projectile>(); }
    class KiPulseItem {
        int m_activated;
        public int activations;
        public bool IsOnCooldown;
        public float DetectionRadius=4f;
        public void Set(int n) { m_activated=n; }
        System.Collections.IEnumerator Activate() { activations++; return null; }
        public void StartCoroutine(System.Collections.IEnumerator routine) {}
    }
    void Daruma() {
        var item=new KiPulseItem();
        var remote=new Projectile();
        remoteProjectileIds[remote]=81;
        StaticReferenceManager.AllProjectiles.Add(remote);
        Warm("Daruma grounded",delegate { ClientKiPulseRollFramePostfix(item,player); });
        player.CurrentRollState=PlayerController.DodgeRollState.InAir;
        item.Set(4);
        Check(KiPulseActivated!=null && KiPulseActivated(item)==4,"typed getter unavailable");
        Warm("Daruma activated",delegate { ClientKiPulseRollFramePostfix(item,player); });
        item.Set(0);
        item.IsOnCooldown=true; ClientKiPulseRollFramePostfix(item,player); item.IsOnCooldown=false;
        IsClient=false; ClientKiPulseRollFramePostfix(item,player); IsClient=true;
        sessionStarted=false; ClientKiPulseRollFramePostfix(item,player); sessionStarted=true;
        var other=new PlayerController { CurrentRollState=PlayerController.DodgeRollState.InAir };
        ClientKiPulseRollFramePostfix(item,other);
        remote.collidesWithPlayer=false;
        Warm("Daruma eligible miss",delegate { ClientKiPulseRollFramePostfix(item,player); });
        Check(item.activations==0,"ineligible Daruma activation");
        remote.collidesWithPlayer=true;
        ClientKiPulseRollFramePostfix(item,player);
        Check(item.activations==1,"eligible ownerless Daruma activation lost");
    }
    const byte PhaseFire=1,PhaseReload=2,PhaseThrownOut=5;
    const int MaxPeers=3,mySlot=2,myFloor=3,hostFloorCounter=3;
    Guid wireSessionId=Guid.NewGuid();
    uint sessionEpoch=1;
    bool ClientRecoveryBlocked;
    struct PeerHandle {
        public int id;
        public bool Equals(PeerHandle other) { return id==other.id; }
    }
    PeerHandle manualPeer=new PeerHandle { id=1 };
    class Peer {
        public int assignedSlot=1; public uint originBinding=9;
        public byte remoteGunState,remotePhase,remoteOperationFlags;
        public ushort remoteGunId=7,remoteOperationId;
        public bool recoveryRequired,transportRecoveryPending;
    }
    Peer peer=new Peer();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    Peer FindPeerBySlot(int slot) { return WeaponOwnerForSlot(slot); }
    public class GameObject {
        public object transform=new object();
        public tk2dSpriteAnimator animator;
        public T GetComponentInChildren<T>(bool hidden) where T:class { return animator as T; }
        public T AddComponent<T>() where T:new() { return new T(); }
    }
    public class tk2dBaseSprite { public object renderer; }
    public class tk2dSpriteAnimator {
        public GameObject gameObject=new GameObject();
        public tk2dBaseSprite sprite=new tk2dBaseSprite();
    }
    class GunIdleVFX { public tk2dSpriteAnimator idleVFX; }
    class GunderfuryController { public tk2dSpriteAnimator idleVFX; }
    class GunParticleSystemController {}
    class ParticleSystem {}
    class ParticleSystemRenderer {}
    struct Vector3 {}
    class EtgmRemoteGunChildFollower {
        public const int ModeFlipOnly=1,ModeIdleVfx=2;
        public int mode;
        public object gunSprite,gunRenderer,idleRenderer,idleAnimator,idleSprite,idleTransform;
    }
    class Gun {
        public object CurrentOwner;
        public GunderfuryController controller=new GunderfuryController();
        public T GetComponent<T>() where T:class { return controller as T; }
    }
    Gun template=new Gun();
    Gun GunTemplateFor(Peer p) { return template; }
    struct RemoteGunVisual { public GameObject go,body; public tk2dBaseSprite sprite; }
    readonly Dictionary<int,RemoteGunVisual> remoteGunVisuals=new Dictionary<int,RemoteGunVisual>();
    int remoteGunChildFailures,remoteGunChildRetired,remoteGunChildAttached,remoteGunChildIneligible,remoteGunChildTicks;
    int clones;
    bool failClone=true,throwClone;
    bool TryCreateRenderOnlyChild(GameObject source,object parent,string name,out GameObject root,out int destroyed) {
        clones++; destroyed=0; root=null;
        if(throwClone) throw new InvalidOperationException();
        if(failClone) return false;
        root=new GameObject { animator=template.controller.idleVFX };
        return true;
    }
    void LogGunVfxFailure(string where,Exception e) { throw new Exception(where,e); }
    void LogRemoteGunChild(RemoteGunChildPresentation r,string why) {}
    void RetireAllRemoteGunChildPresentations(string why) { throw new Exception(why); }
    void AttachRemoteGunChildParticles(RemoteGunChildPresentation r,Peer p,RemoteGunVisual v,Gun g) {}
    void EnsureRemoteGunChildActivated(RemoteGunChildPresentation r,RemoteGunVisual v) { r.stageActivated=true; }
    void TickRemoteGunChildParticles(RemoteGunChildPresentation r,Peer p) {}
    void TickRemoteGunChildIdleVfx(RemoteGunChildPresentation r) {}
    void TickRemoteGunChildGunderfury(RemoteGunChildPresentation r,Gun g,RemoteGunVisual v) {}
    Dictionary<int,int> BuildGunderfuryTierSpriteMap(GunderfuryController c,Gun g,RemoteGunChildPresentation r) { return null; }
    void TickChild() { Time.frameCount++; TickRemoteGunChildPresentation(1); }
    void Child() {
        remoteGunVisuals[1]=new RemoteGunVisual{go=new GameObject(),body=new GameObject()};
        Warm("missing source",delegate { Time.unscaledTime+=0.03125f; TickChild(); });
        Check(clones==0 && remoteGunChildIneligible==1,"missing source churn");
        template.controller.idleVFX=new tk2dSpriteAnimator();
        TickChild();
        var record=remoteGunChildPresentations[1];
        Check(record.root==null && clones==1,"initial failure");
        Warm("clone backoff",TickChild);
        Check(clones==1 && record==remoteGunChildPresentations[1],"retry before deadline");
        float due=Time.unscaledTime;
        foreach(float wait in new float[]{0.25f,0.5f,1f,2f,4f,4f}) {
            int before=clones;
            due+=wait;
            Time.unscaledTime=due-0.015625f; TickChild();
            Check(clones==before,"early retry");
            throwClone=(wait==1f);
            Time.unscaledTime=due; TickChild(); throwClone=false;
            Check(clones==before+1 && record==remoteGunChildPresentations[1],"unbounded delay or record churn");
        }
        failClone=false;
        Time.unscaledTime+=4; TickChild();
        Check(record.root!=null && clones==8 && remoteGunChildAttached==1 && record.cloneRetryDelay==0,
            "transient failure did not heal on unchanged source and anchor");
        Warm("recovered child",delegate { Time.unscaledTime+=0.03125f; TickChild(); });
        Check(clones==8,"successful clone retried");
        // The next retry comes before the normal 32-tick identity probe.
        failClone=true;
        remoteGunVisuals[1]=new RemoteGunVisual {go=new GameObject(),body=new GameObject()};
        TickChild();
        template=new Gun(); template.controller.idleVFX=new tk2dSpriteAnimator();
        Time.unscaledTime+=0.25f; failClone=false; TickChild();
        Check(clones==10 && remoteGunChildPresentations[1].template==template
            && remoteGunChildPresentations[1].root!=null,"retry resurrected old template");
    }

    class WireMap {
        public int FromWirePickupId(int wire,bool gun) { return wire>=100 && wire<200 ? wire-100 : -1; }
    }
    readonly WireMap pickupWireMap=new WireMap();
    class Frame { public byte owner=1; public ushort template=107; }
    class PlayerShot { public Frame frame=new Frame(); public float firstSeen; public PlayerShotOwnerLease ownerLease; public bool shell; }
    readonly Dictionary<ulong,PlayerShot> teammateShots=new Dictionary<ulong,PlayerShot>();
    int remoteGunOperationResets,remoteGunOperationStale,remoteGunOperationSegments,remoteGunReloadWindows;
    int remoteGunEmptyGuardedSamples,teammateShotsEnded;
    float RemoteGunReloadDuration(ushort gun) { return 0; }
    void ShotMakeLog(bool sending,Frame frame) {}
    void NoteTeammateAuthoritativeShot(int slot,PlayerShot shot) {}
    void SpawnRemoteFireCasing(PlayerShot shot) {}
    void ChallengeFriendlyFireVisualEnded(ulong key) {}
    void ReleaseTeammateShotToPool(PlayerShot shot) {
        shot.firstSeen=0; shot.ownerLease=null; shot.frame.template=0;
    }
    void Bind() {
        playerShotOwners[1]=new PlayerShotOwnerLease {owner=peer,slot=1,session=wireSessionId,epoch=sessionEpoch,
            binding=peer.originBinding,client=true,host=manualPeer,floor=myFloor,lifetime=playerShotLifetime};
    }
    readonly PlayerShot pooled=new PlayerShot();
    void Arrive(float at,ushort gun,bool shell=false,bool existing=false) {
        Time.unscaledTime=at;
        var shot=pooled;
        shot.ownerLease=playerShotOwners[1]; shot.frame.template=gun; shot.shell=shell;
        int slot=shot.frame.owner;
        teammateShots[1]=shot;
        endedTeammateShotsBySlot[slot].visible++;
        $($arrival[0].ToString())
        DestroyTeammateShot(1);
    }
    void Begin(float at,ushort gun=7,byte phase=PhaseFire) {
        Time.unscaledTime=at;
        peer.remoteGunId=gun;
        peer.remotePhase=phase;
        peer.remoteOperationId++;
        IngestRemoteGunOperation(peer);
        ConsumeRemoteGunOperation(peer);
    }
    void End(float at,int expected,string why) {
        Time.unscaledTime=at;
        ConsumeRemoteGunOperation(peer);
        Check(!remoteGunOperations[1].firePending && remoteGunEmptyGuardedSamples==expected,why);
    }
    void Shots() {
        Bind();
        peer.remoteGunId=NoRemoteGun;
        peer.remoteOperationId=65534;
        Arrive(1,107);
        Arrive(1.01f,108);
        Check(teammateShots.Count==0 && pooled.ownerLease==null && pooled.frame.template==0,"pool reset");
        Begin(1.125f);
        End(1.125f,0,"missing early pooled shot or first high operation ID rejected");
        Begin(1.15f);
        Check(remoteGunOperations[1].firePending,"arrival reused across rollover");
        var live=new PlayerShot { ownerLease=playerShotOwners[1],firstSeen=1.2f,shell=true };
        teammateShots[1]=live;
        End(1.5f,1,"live shell counted");
        Begin(2);
        live.shell=false; live.frame.template=108; live.firstSeen=2.1f;
        teammateShots[2]=new PlayerShot {ownerLease=playerShotOwners[1],firstSeen=2.1f,shell=true};
        Time.unscaledTime=2.125f;
        Warm("wrong-gun and shell scan",delegate {
            Check(!RemoteGunShotSeen(remoteGunOperations[1]),"live ineligible record counted");
        });
        teammateShots.Remove(2);
        End(2.3f,2,"live wrong gun counted");
        live.frame.template=107; live.firstSeen=3.05f;
        Bind(); Begin(3);
        End(3.3f,3,"live stale owner counted");
        live.ownerLease=playerShotOwners[1]; live.firstSeen=3.99f;
        Begin(4);
        End(4,3,"eligible early live fallback lost");
        Begin(4.05f);
        End(4.4f,4,"live evidence reused");
        teammateShots.Clear();
        Arrive(5,107,true); Arrive(5.01f,107,false,true); Arrive(5.02f,999);
        Begin(5.125f); End(5.5f,5,"shell, existing frame or unknown template in history");
        Arrive(6,107); Bind();
        Begin(6.125f); End(6.5f,6,"stale lease inherited");
        Arrive(7,107); peer.originBinding++; Bind();
        Begin(7.125f); End(7.5f,7,"new binding inherited history");
        Arrive(8,107); Begin(8.26f); End(8.6f,8,"out-of-window arrival");
        Begin(9); Arrive(9.26f,107); End(9.3f,9,"late arrival counted");
        Begin(9.375f); End(9.375f,9,"late arrival unavailable for next fire");
        Begin(10); Arrive(10.125f,107); End(10.5f,9,"post-pose short shot lost");
        Begin(11,7,PhaseReload);
        Arrive(11.125f,108); Begin(11.25f,8);
        End(11.25f,9,"gun switch arrival lost");
        float now=12;
        Warm("pre-pose pooled shots",delegate {
            now+=1f; Arrive(now,107); Begin(now+0.125f);
            Check(!remoteGunOperations[1].firePending && teammateShots.Count==0,"stress sample missed");
        });
        Check(remoteGunEmptyGuardedSamples==9 && remoteGunOperations.Count==1,"unexpected empty sample or owner leak");
    }
    public static int Main() {
        try {
            var test=new EtgMultiplayerPlugin();
            Instance=test;
            test.remotePlayers[1]=test.peer;
            test.Melee(); test.Shields(); test.Daruma(); test.Child(); test.Shots();
            Console.WriteLine("PASS R7 melee shield Daruma Gunderfury shot-history native=false");
            return 0;
        } catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
"@

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$base = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
for ($dir = Get-Item -LiteralPath $base; $null -ne $dir; $dir = $dir.Parent) {
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor' }
}
$path = Join-Path $base ('etgm-r7-melee-' + [guid]::NewGuid().ToString('N'))
$created = (New-Item -ItemType Directory -Path $path).CreationTimeUtc
$source = Join-Path $path 'R7.cs'
$exe = Join-Path $path 'R7.exe'
try {
    [IO.File]::WriteAllText($source,$fixture,[Text.UTF8Encoding]::new($false))
    & $compiler /nologo /langversion:5 /codepage:65001 /utf8output /optimize+ '/nowarn:0649,0414,0169' "/out:$exe" $source
    if ($LASTEXITCODE) { throw "C# 5 compile exit=$LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "R7 test exit=$LASTEXITCODE" }
} finally {
    $dir = Get-Item -LiteralPath $path
    if ($dir.CreationTimeUtc -ne $created -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $dir.FullName -ine $path) { throw 'Scratch changed' }
    foreach ($file in Get-ChildItem -LiteralPath $path -Force) {
        if ($file.FullName -notin @($source,$exe) -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected scratch entry'
        }
        Remove-Item -LiteralPath $file.FullName -Force
    }
    [IO.Directory]::Delete($path)
}
