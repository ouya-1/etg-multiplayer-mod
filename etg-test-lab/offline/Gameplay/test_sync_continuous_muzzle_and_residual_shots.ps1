#requires -Version 7.0
# Offline product slices: pose gate, footer, replay, pool boundaries and range rules. No Unity or network.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile $src)
function Source([string]$unit) {
    $hits = $sourceFiles.Where({ $_.Name -ceq "EtgMultiplayer$unit.cs" })
    if ($hits.Count -ne 1) { throw "Expected one source for $unit, found $($hits.Count)" }
    [IO.File]::ReadAllText($hits[0].FullName)
}

function Source-Nodes($file, $Top, $Owner = 'EtgMultiplayerPlugin') {
    $text = Source $file
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$file $d" } }
    if ($file -eq 'ShadowPlayer' -and ($text -notmatch 'typeof\(Projectile\), "HandleRange"' -or
        $text -notmatch 'typeof\(EtgMultiplayerPlugin\), "RetireSpentShadowProjectile"' -or
        $text -match '\.SkipDistanceElapsedCheck\s*=')) { throw 'Shadow hook/override registration changed' }
    if ($file -eq 'PlayerShots' -and $text -notmatch 'ApplyPlayerShotRange\(projectile\);\s+if \(ShadowDrawsPlayerShot') {
        throw 'Split shot capture missed the shared range rule'
    }
    $nodes = $tree.GetRoot().Members[0].Members
    if (!$Top) { $nodes = ($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Owner }).Members }
    $nodes
}
function Members($file, [string[]]$names, [switch]$Top, [string]$Owner = 'EtgMultiplayerPlugin') {
    $nodes = @(
        Source-Nodes $file $Top $Owner
        if ($file -eq 'Weapons') {
            Source-Nodes ShooterContactCue
            Source-Nodes WeaponNativeVfx
            Source-Nodes PlayerMeshes
        }
        if ($file -eq 'Projectiles') { Source-Nodes ProjectileNativeCapture }
    )
    $found = [Collections.Generic.Dictionary[string,bool]]::new([StringComparer]::Ordinal)
    foreach ($node in ($nodes | Where-Object { $null -ne $_ })) {
        $ids = if ($node.Kind() -eq 'FieldDeclaration') { $node.Declaration.Variables.Identifier.ValueText }
               else { $node.Identifier.ValueText }
        $emit = $false
        foreach ($id in $ids) {
            if ($file -eq 'Weapons' -and $id -in 'GunPhase','GunStateFlags' -and $node.ParameterList.Parameters.Count -ne 3) { continue }
            if ($id -and $names -ccontains $id) {
                if ($found[$id]) { throw "Ambiguous $file.$id" }
                $found[$id] = $true
                $emit = $true
            }
        }
        if ($emit) { $node.ToString() }
    }
    foreach ($id in $names) { if (!$found[$id]) { throw "Missing $file.$id" } }
}

$code = @(
'using System; using System.Collections.Generic; using System.Reflection;'
'namespace UnityEngine { static class Object { public static void Destroy(object value) {} } }'
'namespace EtgMultiplayer { using Port = EtgMultiplayerPlugin.WeaponDescriptorPort; using SpeculativeRigidbody = EtgMultiplayerPlugin.Body;'
Members WeaponRefactorRules @('WeaponRefactorRules') -Top
Members Protocol @('WireSessionKey','SourceTickCodec','RemotePoseGate','PoseAcceptResult','PoseReject','RemotePoseWatermark') -Top
'public sealed class EtgMultiplayerPlugin {'
Members WeaponOperationReplayCore @('WeaponOperationReplayCore') -Top
'internal static class WeaponDescriptorFlow {'
Members WeaponDescriptorWire @('GunPhase','GunStateFlags','UpdateOperation','ReadQuantised') -Owner WeaponDescriptorFlow
'} internal struct WeaponDescriptorPort {'
Members PlayerMeshes @('InHand','FireActive','PhaseIdle','HandOffsetScale') -Owner WeaponDescriptorPort
'} internal sealed class EtgMultiplayerWeaponsState {'
Members WeaponsState @('remoteGunVisuals','remoteSecondaryGunVisuals','remoteGunDescriptors','remoteSecondarySamples',
    'gunVisualResources','remoteGunVfxLeases','remoteGunVfxOwners','gunVfxEvents','secondaryGunVfxEvents',
    'gunVfxCaptured','gunVfxSpawned','gunVfxRetired','gunVfxDropped','gunVfxOverCap','gunVfxFinalSpawned',
    'gunVfxCriticalSpawned','gunVfxReloadSpawned','gunVfxEmptySpawned','remoteGunFooterMisses','secondaryFooterMisses',
    'remoteSecondarySamplesReceived','remoteGunOperations','reloadSceneDeferred','operationReplay','lastLocalPhase',
    'lastSecondaryPhase','localPhaseStartedAt','primaryShot','lifeOrb') -Owner EtgMultiplayerWeaponsState
'} sealed class EtgMultiplayerProjectilesState {'
Members ProjectilesState @('replicaRangeOverrides','hostProjectileIds') -Owner EtgMultiplayerProjectilesState
'}'
Members CompatShadowGuns @('ConfirmDirectShadowShot','ForgetFiredShot','DecodeShotSourceId')
Members Weapons @(
    'NoRemoteGun','WeaponFooterOffset','WeaponFooterSize','WeaponSecondaryOffset','WeaponSecondaryBlockSize',
    'WeaponPhaseOffset','WeaponMuzzleOverrideOffset','OverrideColorOffset','FlatColorOffset','HandOffsetScale',
    'weaponsState','PhaseIdle','PhaseFire','PhaseThrowPrep','SlashLatchSeconds','WeaponDescriptorKindGun','RemoteWeaponDescriptor','RemoteGunVisual','RemoteSecondarySample',
    'WeaponOwnerForSlot','WeaponDescriptorOriginCurrent','DescriptorFor','ReadQuantised','WeaponFooterValid','IngestWeaponFooter',
    'GunVisualCacheCapacity',
    'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','FlagShotCountMask','FlagEmptyReload',
    'GunVfxFireNormal','GunVfxFireFinal','GunVfxFireCritical','GunVfxFireOverride','GunVfxReloadNormal','GunVfxReloadEmpty',
    'ClassifyGunVfxPool','GunVfxEventsPerSample','GunVfxLeaseCapacity','RemoteGunVfxRoot','RemoteGunVfxLease',
    'GunVfxSpawnScope','gunVfxSpawnScope','GunVfxRootSpawn','SpawnGunVfxRoot',
    'EndGunVfxLease','GunVfxPooledDespawned','GunVfxPoolUsable','RemoveGunVfxRoot',
    'PruneGunVfxRoots','StopContinuousMuzzle','UpdateMuzzlePhase','ObserveRemoteMuzzlePhases',
    'BuildContinuousMuzzleReader','ContinuousMuzzleOut','GunFireActive','GunPhase','GunStateFlags','GunInHand','UpdateOperation',
    'CaptureGunPoolCall','QueueGunVfxEvent','QueueSecondaryGunVfxEvent','DrainGunVfxEvents','DrainSecondaryGunVfxEvents',
    'GunVfxEvent','GunVfxEventQueueCapacity',
    'GunVfxLifeOrbRelease','FlagLifeOrbRelease',
    'ShadowShotBit','ShadowShotPulse','ShadowShotHand',
    'ReplayRemoteGunVfx','ReplayRemoteSecondaryGunVfx','ReplayRemoteHandGunVfx','ReplayRemoteGunFire','ReplayRemoteGunReload',
    'RemoteGunVfxMuzzleAnchor','RemoteGunVfxReloadAnchor','RemoteGunVfxLeaseFor','RetireGunVfxLease',
    'RetireRemoteGunVfx','DespawnGunVfx'
)
Members ShadowPlayer @(
    'shadowPlayerSet','IsShadowPlayer','shadowProjectiles','shadowEntityTransforms','shadowBeams','shadowBeamSourceGunIds',
    'localTrickGunAlternate','GunRawVolleyField','LocalGunFinishReloadPostfix','IsLocalTrickGunAlternate',
    'shadowDiscardTrailsScratch','shadowDiscardRenderersScratch','IsShadowProjectile','ShadowProjectileOwnerSet',
    'ShouldDiscardShadowProjectile','NeutralizeShadowProjectile','RetireSpentShadowProjectile','ForgetShadowProjectile',
    'ShadowSplitLease','shadowSplitLeases','RelayOwnsSplitPrefab','TakeShadowCollisionSplit','RestoreShadowSplit'
)
Members PlayerShots @('playerShotRangeOverrides','UncapPlayerShotRange','ShortPlayerShotRange','ApplyPlayerShotRange',
                     'PlayerShotCreated','playerShotRangeUncapped','CloneShotSource820',
                     'DerivedShotOrigin','BeginDerivedShotOrigin','CaptureInitializedDerivedShot',
                     'PlayerShotSprite','PlayerShotHasIndexedMesh','PlayerShotRendererHasGeometry')
Members Projectiles @('RestoreProjectileRange','projectilesState','ReplicaRangeOverride','NetworkProjectilePoolBoundary')
@'
    const int MaxPeers=3, PacketSize=24;
    const byte ProtocolRevision=255;
    const ushort Loop=5001, Flash=5002;
    static EtgMultiplayerPlugin Instance;
    static int checks;
    static void Check(bool condition,string name) {
        if(!condition) throw new Exception("FAIL: "+name);
        checks++;
    }
    void LogBoth(string s) { throw new Exception(s); }
    void LogGunVfxFailure(string where, Exception e) { throw new Exception(where,e); }
    bool verboseLogs, hosting, IsClient, sessionStarted=true;
    Guid wireSessionId=Guid.NewGuid();
    uint sessionEpoch=4;
    int myFloor=1, hostFloorCounter=1;
    class PlayerSpaceshipController : PlayerController {}
    public struct Vector2 {public Vector2(float x,float y){} public static Vector2 zero;}
    public struct Vector3 {
        public float y,z;
        public Vector3(float x,float y,float z){this.y=y;this.z=z;}
        public static Vector3 one;
        public static Vector3 operator -(Vector3 a,Vector3 b){return a;}
    }
    internal struct Color {public Color(float a,float b,float c,float d){}}
    static class AccessTools {
        public static FieldInfo Field(Type type,string name){return type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);}
    }
    static class Time {public static float unscaledTime;public static int frameCount;}
    public sealed class ProjectileVolleyData {}
    static class PickupObjectDatabase {
        public static Gun stock;
        public static Gun GetById(int id){return stock!=null && id==stock.PickupObjectId ? stock : null;}
    }
    public class Transform {
        public Transform parent;
        public bool IsChildOf(Transform root){return this==root;}
        public GameObject gameObject;
        public Vector3 position, localPosition, localRotation, localScale, localEulerAngles;
    }
    public class GameObject {
        public readonly Transform transform;
        public bool activeSelf=true;
        public bool activeInHierarchy { get { return activeSelf; } }
        public int returns;
        public Projectile projectile;
        internal tk2dBaseSprite art;
        internal MeshFilter filter;
        List<GameObject> artChildren;
        public bool destroyPending;
        public void SetActive(bool active){activeSelf=active;}
        public GameObject(string name="") {transform=new Transform{gameObject=this};}
        internal void Attach(GameObject node) {
            if(artChildren==null)artChildren=new List<GameObject>();
            artChildren.Add(node);node.transform.parent=transform;
        }
        internal T GetComponent<T>() where T:class { return projectile as T ?? art as T ?? filter as T; }
        internal T GetComponentInChildren<T>(bool includeInactive) where T:class {
            if(!includeInactive && !activeInHierarchy)return null;
            T value=GetComponent<T>();
            if(value!=null || artChildren==null)return value;
            foreach(var node in artChildren){value=node.GetComponentInChildren<T>(includeInactive);if(value!=null)return value;}
            return null;
        }
        internal T GetComponentInParent<T>() where T:class {
            for(var node=transform;node!=null;node=node.parent){
                T value=node.gameObject.GetComponent<T>();if(value!=null)return value;
            }
            return null;
        }
    }
    internal sealed class tk2dBaseSprite {
        public object Collection=new object();
        public GameObject gameObject;
        public Renderer renderer;
        public T GetComponentInParent<T>() where T:class {return gameObject.GetComponentInParent<T>();}
    }
    internal enum VFXPoolType {None,All}
    internal class VFXObject { public GameObject effect=new GameObject(); }
    internal struct Quaternion {}
    internal class VFXComplex {
        public delegate GameObject SpawnMethod(GameObject prefab,Vector3 position,Quaternion rotation,bool ignoresPools);
        public VFXObject[] effects;
    }
    internal class VFXPool {
        public VFXPoolType type=VFXPoolType.All;
        public VFXComplex[] effects;
        public int calls,kept;
        public VFXPool(int n=1) {
            var group=new VFXComplex{effects=new VFXObject[n]};
            effects=new[]{group};
            for(int i=0;i<n;i++) group.effects[i]=new VFXObject();
        }
        public void SpawnAtPosition(Vector3 pos,float angle,Transform anchor,Vector2 a,Vector2 b,float h,bool keepReferences,
                                    VFXComplex.SpawnMethod spawnMethod=null) {
            calls++; if(keepReferences)kept++;
            // VFXComplex.InternalSpawnAtLocation invokes the supplied delegate. No synthetic Harmony postfix.
            if(spawnMethod==null)spawnMethod=SpawnManager.SpawnVFX;
            foreach(var fx in effects[0].effects) {
                var root=spawnMethod(fx.effect,pos,new Quaternion(),false);
                root.transform.parent=anchor;
            }
        }
        public void RemoveDespawnedVfx(){}
    }
    class SpawnManager {
        public static SpawnManager Instance = new SpawnManager();
        public Transform VFX=new Transform();
        static GameObject[] pool=new GameObject[100];
        public static GameObject next, sibling;
        public static GameObject SpawnVFX(GameObject prefab,Vector3 position,Quaternion rotation,bool ignoresPools){
            return Rent();
        }
        public static GameObject Rent() {
            if(next!=null) {var r=next; next=null;r.activeSelf=true;return r;}
            for(int i=0;i<pool.Length;i++){
                if(pool[i]==null) return pool[i]=new GameObject();
                if(!pool[i].activeSelf){pool[i].activeSelf=true;return pool[i];}
            }
            throw new Exception("fixture overflow");
        }
        public static int violations;
        public static bool Despawn(GameObject root) {
            if(root.projectile!=null) {
                Projectile p=root.projectile;
                if(!root.activeSelf || root.destroyPending) violations++;
                p.retirements++;
                if(!p.pooled){root.destroyPending=true;return false;}
                Pool(p);root.activeSelf=false;root.returns++;return true;
            }
            if(!root.activeSelf || root.transform.parent!=Instance.VFX
                || EtgMultiplayerPlugin.Instance.weaponsState.remoteGunVfxOwners.ContainsKey(root)) violations++;
            EndGunVfxLease(root); GunVfxPooledDespawned(root.transform);
            if(sibling!=null){EndGunVfxLease(sibling);sibling.activeSelf=false;sibling=null;}
            root.activeSelf=false; root.returns++; return true;
        }
    }
    internal sealed class ProjectileModule {
        public enum ShootStyle {Automatic,Beam,SemiAutomatic}
        public ShootStyle shootStyle;
        public class ChargeProjectile {
            public bool UsesOverrideMuzzleFlashVfxPool=true;
            public VFXPool OverrideMuzzleFlashVfxPool=new VFXPool();
        }
        public List<ChargeProjectile> chargeProjectiles=new List<ChargeProjectile>{new ChargeProjectile()};
    }
    public class Animator {public bool IsPlaying(string clip){return false;}}
    public class Gun {
        public int PickupObjectId;
        private bool m_isContinuousMuzzleFlashOut;
        public void SetLoop(bool active){
            // Gun.HandleShootEffects calls the pool exactly once on the rising edge.
            if(active && !m_isContinuousMuzzleFlashOut)CaptureGunPoolCall(muzzleFlashEffects);
            m_isContinuousMuzzleFlashOut=active;
        }
        public Transform transform=new Transform();
        public GameActor CurrentOwner;
        public Projectile LastProjectile;
        public bool IsFiring,IsCharging,IsReloading,IsHeroSword,IsPreppedForThrow,DidTransformGunThisFrame,IsTrickGun;
        public Animator spriteAnimator;
        public string reloadAnimation,alternateReloadAnimation,shootAnimation,alternateShootAnimation;
        public ProjectileVolleyData alternateVolley;
        private ProjectileVolleyData rawVolley;
        private static int nextId;
        private readonly int instanceId=++nextId;
        public int GetInstanceID(){return instanceId;}
        public void SetRaw(ProjectileVolleyData value){rawVolley=value;}
        public bool preventRotation, usesContinuousMuzzleFlash;
        public Transform muzzleOffset=new Transform(), barrelOffset, reloadOffset=new Transform();
        internal VFXPool muzzleFlashEffects, finalMuzzleFlashEffects=new VFXPool(), CriticalMuzzleFlashEffects=new VFXPool();
        internal VFXPool reloadEffects=new VFXPool(), emptyReloadEffects=new VFXPool();
        internal ProjectileModule DefaultModule=new ProjectileModule();
    }
    internal class GunVisualResource {public Gun nativeGun;}
    class Map {
        public Gun ShadowGun(ushort id) {return Instance.loop.nativeGun;}
    }
    readonly Map pickupWireMap=new Map();
    readonly GunVisualResource loop=new GunVisualResource{nativeGun=new Gun{usesContinuousMuzzleFlash=true,muzzleFlashEffects=new VFXPool(2)}};
    readonly GunVisualResource flash=new GunVisualResource{nativeGun=new Gun{muzzleFlashEffects=new VFXPool()}};
    GunVisualResource ResolveGunVisual(ushort id){return id==Loop?loop:flash;}
    Gun GunTemplateFor(Peer p){return ResolveGunVisual(p.remoteGunId).nativeGun;}
    bool TryGunShotModule(Gun g,int i,out ProjectileModule module){module=g.DefaultModule;return i==0;}
    static bool GunVfxChargeMuzzlePool(Gun g,VFXPool p){return false;}
    bool TryGunVfxOverrideAddress(Gun g,VFXPool pool,out uint address){address=0;return false;}
    internal class Peer {
        public int assignedSlot;
        public uint originBinding,remoteMuzzleOverrideAddress;
        public ushort remoteGunId,remoteOperationId,remoteGunAngle,remoteGunSprite;
        public byte remoteGunState,remoteOperationFlags,remotePhase;
        public Color remoteFlatColor,remoteOverrideColor;
        public bool hasRemoteFlatColor,hasRemoteOverrideColor;
        public Vector2 remoteGunOffset;
        public RemotePoseGate poseGate=new RemotePoseGate();
        public Guid incarnation=Guid.NewGuid();
    }
    internal class RemoteGunOperation {public ushort operationId;}
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();

    ushort FromWireGunId(ushort id){return id;}
    bool TakeRemoteReloadLog(){return false;}
    void StartRemoteReloadCasings(int s,Peer p,bool off=false,ushort id=0,ushort op=0){}
    void IngestDeathPresentation(Peer p,byte[] data){}
    void IngestRemoteGunOperation(Peer p){}
    void ObservePrimary(Peer p,ushort floor){}
    void DisposeRemoteSecondaryGunVisual(int s,string reason){RetireRemoteGunVfx(~s);}
    void RetireRemoteGunChildPresentation(int s){}
    void RetireRemoteReloadSceneTransient(int s){}
    internal class RemoteLifeOrbDisplay { public void RetireRemoteLifeOrb(int s){} }
    void TickRemoteGunChildPresentation(int s){}
    void ReplayRemoteReloadScene(Peer p,RemoteGunVfxLease l,int s,RemoteGunVisual v,byte flags){}
    void ReplayRemoteLifeOrb(int s,Peer p,RemoteGunVisual v){}

    Peer Equip(int s,uint binding,ushort id=Loop) {
        var p=new Peer{assignedSlot=s,originBinding=binding};
        p.poseGate.Watermark.Reset("equip",p.incarnation,new WireSessionKey(wireSessionId,sessionEpoch));
        remotePlayers[s]=p;
        var d=new RemoteWeaponDescriptor{owner=p,present=true,originBinding=binding,gunId=id,secondaryGunId=Loop,
            wireSession=wireSessionId,epoch=sessionEpoch,floor=1,secondaryFlags=1,equipmentRevision=3};
        weaponsState.remoteGunDescriptors[s]=d;
        weaponsState.gunVisualResources[id]=ResolveGunVisual(id);
        weaponsState.remoteGunVisuals[s]=new RemoteGunVisual{go=new GameObject(),body=new GameObject(),origin=d,gunId=id};
        weaponsState.remoteSecondaryGunVisuals[s]=new RemoteGunVisual{go=new GameObject(),body=new GameObject(),origin=d,gunId=Loop};
        return p;
    }
    static void Put(byte[] b,int n,ushort id){b[n]=(byte)id;b[n+1]=(byte)(id>>8);}
    readonly byte[] packet=new byte[WeaponFooterOffset+WeaponFooterSize];
    bool Pose(Peer p,uint seq,ushort op,byte phase,byte flags=0,ushort offOp=0,byte offPhase=0,byte offFlags=0,
              bool draw=true,ushort gun=Loop,uint incoming=0,byte state=0,byte offState=0) {
        int s=p.assignedSlot;
        uint hash=unchecked((uint)(op*65536+phase*256+flags+(offPhase<<14)+offOp));
        float time;
        var accepted=p.poseGate.Ingest(new WireSessionKey(wireSessionId,sessionEpoch),p.incarnation,
            incoming==0?p.originBinding:incoming,p.originBinding,seq,seq,true,hash,1,0f,out time);
        if(!accepted.Accepted)return false;
        var b=packet;
        b[WeaponFooterOffset]=ProtocolRevision;Put(b,WeaponFooterOffset+1,gun);Put(b,22,1);
        b[WeaponFooterOffset+7]=state;b[WeaponSecondaryOffset+5]=offState;
        b[WeaponPhaseOffset]=phase; Put(b,WeaponPhaseOffset+1,op); b[WeaponPhaseOffset+3]=flags;
        b[WeaponSecondaryOffset]=(byte)(offOp==0?0:1|RemoteSecondarySample.Versioned);
        b[WeaponSecondaryOffset+10]=offPhase; Put(b,WeaponSecondaryOffset+11,offOp); b[WeaponSecondaryOffset+13]=offFlags;
        Put(b,WeaponMuzzleOverrideOffset,3);Put(b,WeaponMuzzleOverrideOffset+2,Loop);
        IngestWeaponFooter(p,b);
        if(draw){ReplayRemoteHandGunVfx(s);if(offOp!=0) ReplayRemoteHandGunVfx(~s);}
        return true;
    }
    RemoteGunVfxLease Lease(int s){return weaponsState.remoteGunVfxLeases[s];}
    void Teardown(int s){RetireRemoteGunVfx(s);RetireRemoteGunVfx(~s);}
    readonly PlayerController heldPlayer=new PlayerController();
    void PrepareHeld() {
        var player=GameManager.Instance.PrimaryPlayer=heldPlayer;
        player.CurrentGun=new Gun{PickupObjectId=177,CurrentOwner=player,IsFiring=true,usesContinuousMuzzleFlash=true,muzzleFlashEffects=new VFXPool()};
        player.CurrentSecondaryGun=new Gun{PickupObjectId=177,CurrentOwner=player,IsFiring=true,usesContinuousMuzzleFlash=true,muzzleFlashEffects=new VFXPool()};
        player.CurrentGun.transform.parent=player.CurrentSecondaryGun.transform.parent=player.transform;
        if(weaponsState.operationReplay.PrimaryId!=0 || weaponsState.operationReplay.SecondaryId!=0) throw new Exception("held scenario requires a fresh sender");
    }

    void HeldSample(Peer p,uint seq,bool right,bool left,bool draw=true,bool shoot=false) {
        ushort before=weaponsState.operationReplay.PrimaryId;
        var pc=heldPlayer;
        var a=pc.CurrentGun;var b=pc.CurrentSecondaryGun;
        a.SetLoop(right);b.SetLoop(left); // IsFiring deliberately stays true, even at the wall.
        byte phase=GunPhase(a,pc,false),offPhase=GunPhase(b,pc,true);
        byte flags=weaponsState.operationReplay.UpdatePhase(weaponsState,false,phase,a);
        byte offFlags=weaponsState.operationReplay.UpdatePhase(weaponsState,true,offPhase,b);
        flags|=DrainGunVfxEvents(a,phase);
        offFlags|=DrainSecondaryGunVfxEvents(b,offPhase);
        Time.frameCount++;
        if(shoot) {
            var candidate=new Projectile{Owner=pc};
            weaponsState.primaryShot.Begin(a,candidate);
            if(!weaponsState.primaryShot.Confirm(a,candidate))throw new Exception("direct shot not confirmed");
        }
        byte state=GunStateFlags(a,pc,false);
        state|=weaponsState.operationReplay.SampleShot(weaponsState,false,a,phase,before);
        if(!Pose(p,seq,weaponsState.operationReplay.PrimaryId,phase,flags,weaponsState.operationReplay.SecondaryId,offPhase,offFlags,draw,Loop,0,
            state,GunStateFlags(b,pc,true)))throw new Exception("held pose rejected");
    }
    void BlockedLoop() {
        PrepareHeld();
        var p=Equip(1,41);var q=Equip(0,42);
        var shared=loop.nativeGun.muzzleFlashEffects;
        int before=shared.calls;
        Pose(q,1,1,PhaseFire,FlagFireCaptured);
        HeldSample(p,1,true,true);
        var other=Lease(0).spawned[0].instance;
        var main=Lease(1).spawned[0].instance;
        var off=Lease(~1).spawned[0].instance;
        int m=main.returns,l=off.returns,n=other.returns;
        HeldSample(p,2,false,true,false);
        Check(heldPlayer.CurrentGun.IsFiring && p.remotePhase==PhaseIdle && (p.remoteGunState&1)==0,"blocked held: phase and shadow hold stop");
        Check(!main.activeSelf && main.returns==m+1 && off.activeSelf && other.activeSelf,"blocked main retired before draw, others live");
        HeldSample(p,3,false,true);
        Check(shared.calls==before+3 && main.returns==m+1,"blocked hold does not respawn");
        HeldSample(p,4,true,true);
        Check(p.remotePhase==PhaseFire && (p.remoteGunState&1)!=0 && weaponsState.operationReplay.PrimaryId==4 && Lease(1).continuousRoots==2,"leave wall while held restarts main");
        HeldSample(p,5,true,false);
        Check((weaponsState.remoteSecondarySamples[1].state&1)==0 && Lease(~1).continuousRoots==0 && off.returns==l+1,"held offhand stops independently");
        HeldSample(p,6,true,true);
        bool restarted=weaponsState.operationReplay.SecondaryId==4 && Lease(~1).continuousRoots==2 && Lease(1).continuousRoots==2 && shared.calls==before+5;
        Check(weaponsState.gunVfxCaptured==4 && weaponsState.gunVfxEvents.Count==0 && weaponsState.secondaryGunVfxEvents.Count==0,"only actual loop starts captured and drained");
        Check(other.returns==n && other.activeSelf && shared.kept==0,"same gun other peer and shared pool untouched");
        var a=heldPlayer.CurrentGun;a.SetLoop(false);
        a.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Beam;
        Check(GunPhase(a,heldPlayer,false)==PhaseFire && (GunStateFlags(a,heldPlayer,false)&1)!=0,"beam hold unaffected");
        a.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Automatic;a.usesContinuousMuzzleFlash=false;
        Check(GunPhase(a,heldPlayer,false)==PhaseFire,"ordinary fire unaffected");

        // Observe the outgoing receiver, not the empty tables of the next scenario.
        var hands=new[]{Lease(1),Lease(~1),Lease(0)};
        var leases=weaponsState.remoteGunVfxLeases;
        var owners=weaponsState.remoteGunVfxOwners;
        var returns=new Dictionary<GameObject,int>();
        bool clean=owners.Count==6;
        foreach(var hand in hands) {
            clean &= hand.spawned.Count==2 && hand.continuousRoots==2;
            foreach(var item in hand.spawned) {
                var root=item.instance;
                clean &= root.activeSelf && owners.ContainsKey(root) && owners[root]==hand;
                returns.Add(root,root.returns);
            }
        }
        Teardown(1);Teardown(0);
        clean &= returns.Count==6 && leases.Count==0 && owners.Count==0 && SpawnManager.violations==0;
        foreach(var hand in hands) clean &= hand.spawned.Count==0 && hand.continuousRoots==0;
        foreach(var pair in returns)
            clean &= !pair.Key.activeSelf && pair.Key.returns==pair.Value+1 && pair.Key.transform.parent==SpawnManager.Instance.VFX;
        Check(restarted && clean,"offhand restarts once; both slots return their active roots at teardown");
    }
    void MissedLoopStart() {
        PrepareHeld();
        var p=Equip(0,43);
        var gun=loop.nativeGun;
        var pool=gun.muzzleFlashEffects;
        int before=pool.calls;
        long captured=weaponsState.gunVfxCaptured;
        // Same native rising edge as #177, then two accepted poses before the first draw.
        HeldSample(p,1,true,false,false,true);
        Check(p.remoteOperationId==2 && (p.remoteOperationFlags&FlagFireCaptured)!=0 && pool.calls==before,
            "first real pool event reaches the footer but not a draw");
        HeldSample(p,2,true,false,true,true);
        Check(p.remoteOperationId==3 && p.remoteOperationFlags==0 && (p.remoteGunState&(1|ShadowShotBit))==(1|ShadowShotBit),
            "next automatic shot advances op without another pool event");
        var lease=Lease(0);
        Check(lease.continuousRoots==2 && pool.calls==before+1 && weaponsState.remoteGunVfxOwners.Count==2,
            "held primary recovers the missed start at op 3");
        var root=lease.spawned[0].instance;
        Check(root.activeSelf && root.transform.parent==lease.muzzleAnchor && weaponsState.remoteGunVfxOwners[root]==lease,
            "real root belongs to the drawn hand");
        ReplayRemoteGunVfx(0);
        for(uint i=3;i<=24;i++)HeldSample(p,i,true,false,true,true);
        Check(p.remoteOperationId==25 && pool.calls==before+1 && weaponsState.gunVfxCaptured==captured+1 &&
            lease.continuousRoots==2 && lease.spawned[0].instance==root,"24 shots, one captured edge, one remote loop");
        heldPlayer.CurrentGun.IsFiring=false;
        HeldSample(p,25,false,false,false);
        Check(!root.activeSelf && lease.continuousRoots==0 && weaponsState.remoteGunVfxOwners.Count==0,
            "first stop retires both roots at ingest without waiting for draw");
        Pose(p,26,25,PhaseFire,state:1);
        Pose(p,27,26,PhaseFire,state:ShadowShotBit);
        gun.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Beam;
        Pose(p,28,27,PhaseFire,state:1);
        gun.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Automatic;
        Check(lease.continuousRoots==0 && pool.calls==before+1,"ended op, pulse alone and beam cannot recover");
        Pose(p,29,28,PhaseFire,FlagFireCaptured|FlagFinalPool,state:1);
        Pose(p,30,28,PhaseFire,state:1);
        Check(lease.continuousRoots==0 && lease.spawned.Count==1,"selected final pool is not a default loop");
        Pose(p,31,29,PhaseFire,state:1);
        Check(lease.continuousRoots==0 && pool.calls==before+1,"later shot id does not replace the selected pool");
        Pose(p,32,29,PhaseIdle,draw:false);
        Pose(p,33,30,PhaseFire,state:1);
        Check(lease.continuousRoots==2 && pool.calls==before+2,"unrendered stop releases previous pool choice");
        Teardown(0);
        p=Equip(0,44,Flash);
        Pose(p,1,1,PhaseFire,gun:Flash,state:1);
        Check(Lease(0).spawned.Count==0,"ordinary hold never synthesizes a flash");
        Teardown(0);
    }
    void Muzzles() {
        const byte fire=FlagFireCaptured;
        var gun=loop.nativeGun;
        var pool=gun.muzzleFlashEffects;
        gun.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Beam;
        Check(ClassifyGunVfxPool(gun,pool)==0,"Beam still owned separately");
        gun.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Automatic;
        Check(ClassifyGunVfxPool(gun,pool)==GunVfxFireNormal,"default continuous capture");
        var p=Equip(1,11); var q=Equip(0,12);
        Pose(p,1,65534,PhaseFire,fire,10,PhaseFire,fire);
        Pose(q,1,2,PhaseFire,fire);
        Check(Lease(1).continuousRoots==2,"native spawn delegate returns both owned roots without a global postfix");
        var first=Lease(1).spawned[0].instance;
        var other=Lease(0).spawned[0].instance;
        var left=Lease(~1).spawned[0].instance;
        Check(weaponsState.remoteGunVfxOwners.Count==6 && pool.calls==3 && pool.kept==0,"two owners and offhand, no shared references");
        Check(!Pose(p,1,65534,PhaseFire,fire,10,PhaseFire,fire),"duplicate rejected");
        ReplayRemoteGunVfx(1);ReplayRemoteSecondaryGunVfx(1);
        Pose(p,2,65535,PhaseFire,0,11,PhaseFire,0);
        Pose(p,3,1,PhaseFire,fire|FlagShotCountMask,12,PhaseFire,fire);
        Check(pool.calls==3 && first.returns==0 && left.returns==0,"held fire over wrap/count/op");
        Check(!Pose(p,2,65535,PhaseIdle),"stale pose");
        Check(!Pose(p,4,1,PhaseIdle,incoming:10),"wrong binding");
        Pose(p,4,65535,PhaseIdle,0,11,PhaseIdle,0);
        Check(first.activeSelf && left.activeSelf,"late stop for older operation");
        Check(Pose(p,4,1,PhaseIdle,fire,12,PhaseFire,0,false),"accepted in-place revision");
        Check(!first.activeSelf && first.returns==1 && Lease(1).continuousRoots==0,"stop at ingest before draw");
        ReplayRemoteGunVfx(1);
        Check(left.activeSelf && other.activeSelf && pool.calls==3,"fire+idle leaves other hands alone");
        Pose(p,5,1,PhaseFire,fire,13,PhaseFire,fire|FlagFinalPool);
        Check(Lease(1).spawned.Count==0,"same operation cannot resurrect after stop");
        Pose(p,6,2,PhaseFire,fire,14,PhaseReload,fire);
        Check(Lease(~1).continuousRoots==0 && Lease(~1).spawned.Count==2,"offhand final and reload survive stop");
        Check(Lease(1).continuousRoots==2 && left.returns==1,"independent second burst");
        var active=Lease(1).spawned[0].instance; int returns=active.returns;
        Pose(p,7,3,PhaseFire,fire|FlagFinalPool);
        Pose(p,8,4,PhaseFire,fire|FlagCriticalPool);
        Check(Lease(1).spawned.Count==4 && Lease(1).continuousRoots==2,"mixed default/final/critical");
        int before=pool.calls;
        Pose(p,9,5,PhaseReload,fire);
        Check(active.returns==returns+1,"loop retired, borrow may be reused");
        Check(Lease(1).continuousRoots==0 && Lease(1).spawned.Count==3 && pool.calls==before,"fire+reload");
        ReplayRemoteGunVfx(1);
        Check(Lease(1).spawned.Count==3,"repeat reload");
        Pose(p,10,6,PhaseFire,fire);
        Pose(p,11,6,PhaseIdle,0,draw:false);
        Pose(p,12,7,PhaseFire,fire);
        Check(pool.calls==before+2 && Lease(1).continuousRoots==2,"stop and restart between draws");
        Pose(p,13,8,PhaseReload);
        Check(Lease(1).continuousRoots==0 && Lease(1).spawned.Count==4,"normal reload");
        Teardown(1);
        Check(weaponsState.remoteGunVfxOwners.Count==2 && other.activeSelf,"teardown isolated");
        GunVfxPooledDespawned(other.transform); other.activeSelf=false; SpawnManager.next=other;
        Check(Lease(0).continuousRoots==1 && !weaponsState.remoteGunVfxOwners.ContainsKey(other),"natural pool boundary");
        p=Equip(1,21,Flash);
        Pose(p,1,2,PhaseIdle,fire|FlagShotCountMask,gun:Flash);
        Check(Lease(1).spawned.Count==4 && Lease(1).continuousRoots==0,"ordinary same-frame flash count");
        Check(weaponsState.remoteGunVfxOwners[other]==Lease(1),"reused root changes owner");
        Pose(q,2,2,PhaseIdle);
        Check(other.activeSelf && Lease(1).spawned.Count==4,"previous owner cannot retire reused root");
        Teardown(0); Teardown(1);

        p=Equip(1,31);
        Pose(p,1,1,PhaseFire,fire,1,PhaseFire,fire);
        Pose(p,2,2,PhaseFire,fire,draw:false,gun:Flash);
        Check(weaponsState.remoteGunVfxOwners.Count==0,"gun change and empty offhand before draw");
        Teardown(1);
        p=Equip(1,32); Pose(p,1,1,PhaseFire,fire);
        var old=Lease(1);
        q=Equip(1,33); Pose(q,1,1,PhaseFire,fire);
        Check(old.spawned.Count==0 && old.go==null && Lease(1).continuousRoots==2,"same gun rebind, reset op");
        p.remotePhase=PhaseIdle; ObserveRemoteMuzzlePhases(p,default(RemoteSecondarySample));
        Check(Lease(1).continuousRoots==2,"old peer cannot stop new binding");
        ReplayRemoteGunFire(q,Lease(1),1,0f,false,fire|FlagCriticalPool|FlagFinalPool,true);
        Check(Lease(1).continuousRoots==2 && Lease(1).spawned.Count==3,"charge override not a loop");
        for(ushort i=2;i<=70;i++) Pose(q,i,i,PhaseFire,fire|FlagCriticalPool);
        Check(Lease(1).spawned.Count==64 && Lease(1).continuousRoots==2 && weaponsState.gunVfxOverCap==8,"bounded mixed lease");
        Pose(q,71,70,PhaseIdle);
        Check(Lease(1).spawned.Count==62 && weaponsState.remoteGunVfxOwners.Count==62,"only tagged roots retired");
        Teardown(1);
        p=Equip(1,34);
        Pose(p,1,1,PhaseFire,fire|FlagFinalPool,1,PhaseFire,fire);
        Pose(p,2,2,PhaseFire,fire,2,PhaseFire,0);
        SpawnManager.sibling=Lease(1).spawned[0].instance;
        Pose(p,3,2,PhaseIdle,0,2,PhaseFire,0);
        Check(Lease(1).spawned.Count==0 && Lease(~1).continuousRoots==2,"sibling returns during pool callback");
        var untagged=weaponsState.remoteSecondarySamples[1];
        untagged.versioned=false;untagged.sourceTick=12;
        var fresh=new RemoteWeaponDescriptor{owner=p,present=true,originBinding=p.originBinding,gunId=Loop,secondaryGunId=Loop,
            wireSession=wireSessionId,epoch=sessionEpoch,floor=1,secondaryFlags=1,equipmentRevision=3,sourceTick=12};
        weaponsState.remoteGunDescriptors[1]=fresh;
        ObserveRemoteMuzzlePhases(p,untagged);
        Check(Lease(~1).continuousRoots==2,"primary override uses refreshed descriptor tick for held offhand");
        untagged.phase=PhaseIdle;ObserveRemoteMuzzlePhases(p,untagged);
        Check(Lease(~1).continuousRoots==0,"same tick offhand stop");
        gun.finalMuzzleFlashEffects.type=VFXPoolType.None;
        Pose(p,4,3,PhaseFire,fire|FlagFinalPool,3,PhaseIdle,fire);
        Check(Lease(1).continuousRoots==2 && Lease(~1).spawned.Count==0,"actual fallback pool and same-frame offhand stop");
        gun.finalMuzzleFlashEffects.type=VFXPoolType.All;
        Teardown(1);
        Check(weaponsState.remoteGunVfxOwners.Count==0 && SpawnManager.violations==0 && gunVfxSpawnScope.pool==null,"all roots unlinked before despawn");
        Check(weaponsState.gunVfxDropped==0,"all selected fixture pools usable");
    }

    // The game runs HandleRange before Move. This fixture models just straight-line displacement,
    // native strict >, positive damping and a curve that pauses then accelerates again.
    public class Curve {
        public float end;
        public float Evaluate(float t){return t>=1f?end:((t>=0.25f && t<0.5f)?0f:1f);}
    }
    public class ProjectileData {
        public float range,speed,damping,damage=2f,force=3f,CustomAccelerationCurveDuration=1f,IgnoreAccelCurveTime;
        public bool UsesCustomAccelerationCurve;
        public Curve AccelerationCurve;
    }
    public class GameActor {}
    public class PlayerController : GameActor {
        public Gun CurrentGun,CurrentSecondaryGun;
        public Transform transform=new Transform();
        public bool IsDodgeRolling;
    }
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    public class Body {
        public bool enabled,CollideWithTileMap,CollideWithOthers,destroyed; public Vector2 Velocity;
        public static implicit operator bool(Body body){return !ReferenceEquals(body,null) && !body.destroyed;}
    }
    class PhysicsEngine {
        public static bool HasInstance;public static PhysicsEngine Instance;
        public void Deregister(Body b){}
    }
    class RobotechProjectile : Projectile {}
    public class Projectile {
        public enum ProjectileDestroyMode {Destroy,None}
        public ProjectileDestroyMode DestroyMode;
        public ProjectileData baseData=new ProjectileData();
        public GameObject gameObject=new GameObject();
        public Gun PossibleSourceGun;
        public GameActor Owner;
        public Body Shooter;
        internal tk2dBaseSprite sprite {get{return gameObject.GetComponent<tk2dBaseSprite>();}}
        public T GetComponentInChildren<T>(bool includeInactive) where T:class {
            return gameObject.GetComponentInChildren<T>(includeInactive);
        }
        public Body specRigidbody;
        public BeamController beam;
        public SpawnProjModifier spawner;
        public bool SpawnedFromOtherPlayerProjectile;
        public bool SkipDistanceElapsedCheck, enabled=true, collidesWithPlayer=true, pierceMinorBreakables, AppliesPoison,
            AppliesFire,AppliesFreeze,AppliesStun,AppliesBleed,AppliesCheese,AppliesCharm,SuppressHitEffects,
            collidesWithEnemies,collidesWithProjectiles,ManualControl,IsBulletScript;
        public object OverrideMotionModule,PreMoveModifiers,ModifyVelocity;
        public float Speed,LocalDeltaTime,ElapsedTime,distance;
        public Projectile(){gameObject.projectile=this;}
        public bool pooled=true, HasDiedInAir, explosive, deathVfx;
        public int dieCalls,retirements,explosions,deathEffects;
        public int deaths {get{return dieCalls+retirements;}}
        public event Action<Projectile> OnDestruction;
        public T GetComponent<T>() where T:class{return beam as T ?? spawner as T;}
        public void GetComponentsInChildren<T>(bool all,List<T> items){}
        public float GetElapsedDistance(){return distance;}
        public bool silent {get{return dieCalls==0 && retirements==1;}}
        public void DieInAir(bool suppress=false,bool actors=true,bool children=true,bool early=false) {
            // Native suppress only gates HandleHitEffectsMidair, not these three effects.
            if(!gameObject.activeSelf || HasDiedInAir)return;
            HasDiedInAir=true;dieCalls++;
            if(explosive)explosions++;
            if(deathVfx)deathEffects++;
            if(OnDestruction!=null)OnDestruction(this);
        }
        public void Step(float dt) {
            if(deaths!=0 || !enabled)return;
            LocalDeltaTime=dt;
            if(!SkipDistanceElapsedCheck && distance>baseData.range)DieInAir();
            RetireSpentShadowProjectile(this);
            if(deaths!=0)return;
            ElapsedTime+=dt;
            if(baseData.UsesCustomAccelerationCurve)
                Speed=baseData.speed*baseData.AccelerationCurve.Evaluate(
                    (ElapsedTime-baseData.IgnoreAccelCurveTime)/baseData.CustomAccelerationCurveDuration);
            distance+=Math.Abs(Speed)*dt;
            Speed*=1f-baseData.damping*dt;
        }
        public void OnDespawned(){}
    }
    class CerebralBoreProjectile:Projectile {}
    class TrailController { public bool enabled; }
    internal class Renderer {
        public bool enabled;
        public GameObject gameObject;
        public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
        public T GetComponentInParent<T>() where T:class {return gameObject.GetComponentInParent<T>();}
    }
    internal class Mesh { public int vertexCount,subMeshCount; public uint indices; public uint GetIndexCount(int i){return indices;} }
    internal class MeshFilter {public Mesh sharedMesh;}
    internal class MeshRenderer:Renderer {}
    internal class SkinnedMeshRenderer:Renderer {public Mesh sharedMesh;}
    internal class LineRenderer:Renderer {public int positionCount;}
    internal class TrailRenderer:Renderer {public int positionCount;}
    internal enum ParticleSystemRenderMode {None}
    internal class ParticleSystemRenderer:Renderer {public ParticleSystemRenderMode renderMode;}
    internal class ParticleSystem {public int particleCount; public TrailSettings trails; public struct TrailSettings {public bool enabled;}}
    class ExplosionData {}
    class BlackHoleDoer {
        public bool affectsBullets,destroysBullets,affectsEnemies,affectsPlayer,affectsDebris,destroysDebris,enabled;
        public float damageToEnemiesPerSecond,damageToPlayerPerSecond;
    }
    class ExplosiveModifier {public bool enabled,doExplosion,doDistortionWave;public ExplosionData explosionData;}
    class ChainLightningModifier {public object LinkVFXPrefab;public float damagePerHit,maximumLinkDistance;public bool enabled;}
    public class SpawnProjModifier {
        public Projectile p;
        public Projectile projectileToSpawnOnCollision;
        public Projectile[] collisionSpawnProjectiles;
        public bool UsesMultipleCollisionSpawnProjectiles;
        public bool spawnProjectilesInFlight,spawnProjectilesOnCollision,spawnProjecitlesOnDieInAir,
            spawnCollisionProjectilesOnBounce,enabled;
    }
    public class BeamController {public Gun Gun;public bool HitsPlayers;}
    class BasicBeamController:BeamController {public bool angularKnockback;}
    static readonly MethodInfo poolBoundary=typeof(Projectile).GetMethod("OnDespawned");
    static readonly PlayerController shadow=new PlayerController();
    static MethodInfo ChainLightningClearLinkMethod;
    static FieldInfo ShadowProjOnDestructionField;
    static int shadowActionDepth,shadowProjectilesCreated,shadowBeamsCreated;
    static bool shadowDiscardActiveShot;
    int spawningRemoteProjectileReplica;
    Dictionary<Projectile,int> firedShotSources=new Dictionary<Projectile,int>();
    static bool ShadowShotRequiresAuthoritativeRelay(Projectile p){return false;}
    static void RestoreShadowPrimaryBeam(BeamController b){}
    static void DisarmShadowCerebralBore(CerebralBoreProjectile b,bool d){}
    static ExplosionData MakeSilentNoOpExplosion(){return null;}
    static ExplosionData MakeVisualOnlyExplosion(ExplosionData e){return e;}
    object playerShotLifetime=new object();
    readonly Dictionary<Projectile,int> localPlayerShots=new Dictionary<Projectile,int>();
    int derivedAttempts, derivedWires;
    bool derivedReady=true, derivedCapacity=true;
    static tk2dBaseSprite PaintIndexedQuad(GameObject node) {
        node.filter=new MeshFilter{sharedMesh=new Mesh{vertexCount=4,subMeshCount=1,indices=6}};
        return node.art=new tk2dBaseSprite{gameObject=node,renderer=new MeshRenderer{gameObject=node,enabled=true}};
    }
    bool PlayerShotTrackedByWorld(Projectile p){return false;}
    void CaptureLocalPlayerShot(Projectile p){
        if(p==null || p.Owner!=GameManager.Instance.PrimaryPlayer)return;
        ApplyPlayerShotRange(p);
        if(!p.SpawnedFromOtherPlayerProjectile)return;
        derivedAttempts++;
        if(derivedReady && derivedCapacity && !localPlayerShots.ContainsKey(p))localPlayerShots.Add(p,++derivedWires);
    }
    void InitializedDerivedShots() {
        var owner=GameManager.Instance.PrimaryPlayer;
        var parent=new Projectile{Owner=owner,Shooter=new Body()};
        var modifier=new SpawnProjModifier{p=parent};
        var origin=BeginDerivedShotOrigin(modifier);
        var early=new Projectile{SpawnedFromOtherPlayerProjectile=true};
        var artNode=new GameObject();early.gameObject.Attach(artNode);
        var earlyArt=PaintIndexedQuad(artNode);
        Check(early.sprite==null && ReferenceEquals(PlayerShotSprite(early),earlyArt)
            && PlayerShotRendererHasGeometry(earlyArt.renderer),"ordinary art child supplies real indexed geometry");
        CaptureInitializedDerivedShot(modifier,origin,early);
        Check(derivedAttempts==0,"pre-init child not captured");
        early.Owner=owner;early.specRigidbody=new Body();
        Body liveShooter=parent.Shooter;
        parent.Shooter=early.Shooter=null;
        CaptureInitializedDerivedShot(modifier,origin,early);
        Check(derivedAttempts==0,"same CLR-null shooter is not initialized");
        parent.Shooter=early.Shooter=new Body{destroyed=true};
        Check(!ReferenceEquals(early.Shooter,null) && !early.Shooter,"same destroyed shooter models Unity fake null");
        CaptureInitializedDerivedShot(modifier,origin,early);
        Check(derivedAttempts==0,"same Unity-fake-null shooter is not initialized");
        parent.Shooter=liveShooter;early.Shooter=new Body();
        CaptureInitializedDerivedShot(modifier,origin,early);
        Check(derivedAttempts==0,"different live shooter is not this origin");
        early.Shooter=liveShooter;
        CaptureInitializedDerivedShot(modifier,origin,early);
        CaptureInitializedDerivedShot(modifier,origin,early);
        early.Step(0.028f);early.DieInAir();
        Check(early.deaths==1 && early.ElapsedTime<0.05f && derivedAttempts==1 && localPlayerShots[early]==1,
            "drawn age1 child admitted once before scan");
        var misplaced=new Projectile{Owner=owner,Shooter=parent.Shooter,specRigidbody=new Body(),
            SpawnedFromOtherPlayerProjectile=true};
        var nested=new Projectile();misplaced.gameObject.Attach(nested.gameObject);
        var nestedArt=PaintIndexedQuad(nested.gameObject);
        Check(ReferenceEquals(PlayerShotSprite(misplaced),nestedArt) && PlayerShotRendererHasGeometry(nestedArt.renderer),
            "recursive sprite lookup finds independently drawn nested projectile");
        CaptureInitializedDerivedShot(modifier,origin,misplaced);
        Check(derivedAttempts==1,"nested projectile sprite is not borrowed by outer projectile");
        var ownArt=PaintIndexedQuad(misplaced.gameObject);
        Renderer ownRenderer=ownArt.renderer;
        ownArt.renderer=nestedArt.renderer;
        CaptureInitializedDerivedShot(modifier,origin,misplaced);
        Check(derivedAttempts==1,"own sprite does not admit another projectile's renderer");
        misplaced.gameObject.art=null;
        nestedArt.renderer=ownRenderer;
        CaptureInitializedDerivedShot(modifier,origin,misplaced);
        Check(derivedAttempts==1,"own renderer does not admit another projectile's sprite");
        var child=new Projectile{Owner=owner,Shooter=parent.Shooter,specRigidbody=new Body(),
            SpawnedFromOtherPlayerProjectile=true};
        var childArt=PaintIndexedQuad(child.gameObject);
        child.gameObject.filter.sharedMesh.indices=0;
        CaptureInitializedDerivedShot(modifier,origin,child);
        child.gameObject.filter.sharedMesh.indices=6;child.beam=new BasicBeamController();
        CaptureInitializedDerivedShot(modifier,origin,child);
        child.beam=null;childArt.Collection=null;
        CaptureInitializedDerivedShot(modifier,origin,child);
        childArt.Collection=new object();parent.Owner=shadow;
        CaptureInitializedDerivedShot(modifier,BeginDerivedShotOrigin(modifier),child);
        parent.Owner=owner;shadowProjectiles.Add(child);
        CaptureInitializedDerivedShot(modifier,origin,child);
        shadowProjectiles.Remove(child);child.Owner=shadow;
        CaptureInitializedDerivedShot(modifier,origin,child);
        Check(derivedAttempts==1,"invisible, beam, not ready, nonlocal parent/child and shadow child excluded");
        child.Owner=owner;derivedCapacity=false;
        CaptureInitializedDerivedShot(modifier,origin,child);
        Check(derivedAttempts==2 && derivedWires==1,"existing full admission does not allocate");
        derivedCapacity=true;derivedReady=false;
        CaptureInitializedDerivedShot(modifier,origin,child);
        Check(derivedAttempts==3 && derivedWires==1,"existing not-ready admission does not allocate");
        derivedReady=true;CaptureInitializedDerivedShot(modifier,origin,child);
        child.Step(0.060f);
        Check(derivedWires==2 && child.deaths==0,"same parent long-lived positive");
    }
    static void NetworkProjectileReused(Projectile p){ForgetShadowProjectile(p);}
    static void Pool(Projectile p){NetworkProjectilePoolBoundary(p,poolBoundary);}
    static Projectile Spawn(float range,float speed=8f,float damping=0f,bool local=false) {
        var p=new Projectile{Owner=local?GameManager.Instance.PrimaryPlayer:shadow,Speed=speed};
        p.baseData.range=range; p.baseData.speed=speed; p.baseData.damping=damping;
        ShadowProjectileOwnerSet(p,p.Owner);PlayerShotCreated(p);return p;
    }
    // Engine template-resolution port: the non-catalogued child cannot be relayed.
    Projectile knownSplitPrefab;
    Projectile DescribePlayerShot(Projectile p){return p==knownSplitPrefab ? p : null;}
    Projectile ResolvePlayerShotPrefab(Projectile p){return p;}
    void ShadowSplits() {
        var root=Spawn(2); var known=knownSplitPrefab=new Projectile(); var unknown=new Projectile();
        var gun=new Gun{LastProjectile=root,CurrentOwner=shadow};
        var s=root.spawner=new SpawnProjModifier{enabled=true,projectileToSpawnOnCollision=known,
            spawnProjectilesInFlight=true,spawnProjectilesOnCollision=true,spawnProjecitlesOnDieInAir=true};
        TakeShadowCollisionSplit(gun,root,shadow);
        Check(s.spawnProjectilesOnCollision,"stale LastProjectile not this discharge");
        s.UsesMultipleCollisionSpawnProjectiles=true;s.collisionSpawnProjectiles=new[]{known,unknown};
        TakeShadowCollisionSplit(gun,null,shadow);
        Check(s.spawnProjectilesOnCollision && s.spawnProjecitlesOnDieInAir,"mixed unproven pool kept");
        s.UsesMultipleCollisionSpawnProjectiles=false; known.beam=new BasicBeamController();
        TakeShadowCollisionSplit(gun,null,shadow);Check(s.spawnProjectilesOnCollision,"mesh child is not 0x77");
        known.beam=null;root.beam=new BasicBeamController();
        TakeShadowCollisionSplit(gun,null,shadow);
        Check(s.spawnProjectilesOnCollision && s.spawnProjecitlesOnDieInAir,
            "beam root keeps its split even when the child is a known ordinary prefab");
        root.beam=null;TakeShadowCollisionSplit(gun,null,shadow);
        Check(!s.spawnProjectilesOnCollision && !s.spawnProjecitlesOnDieInAir && s.enabled && s.spawnProjectilesInFlight,
            "only actual relay-owned collision fan disabled");
        root.Owner=shadow;ShadowProjectileOwnerSet(root,root.Owner);
        Check(!s.spawnProjectilesOnCollision && !s.spawnProjecitlesOnDieInAir,
            "same shadow owner A to A leaves the split lease active");
        Pool(root);Check(s.spawnProjectilesOnCollision && s.spawnProjecitlesOnDieInAir,"pool restores split");

        var otherShadow=new PlayerController();shadowPlayerSet.Add(otherShadow);
        root=Spawn(2);root.spawner=s;gun.LastProjectile=root;
        TakeShadowCollisionSplit(gun,null,shadow);
        Check(!s.spawnProjectilesOnCollision && !s.spawnProjecitlesOnDieInAir,"transfer starts with A's active lease");
        root.Owner=otherShadow;ShadowProjectileOwnerSet(root,root.Owner);
        Check(IsShadowProjectile(root) && s.spawnProjectilesOnCollision && s.spawnProjecitlesOnDieInAir,
            "shadow owner A to shadow owner B immediately restores both original switches");
        Pool(root);shadowPlayerSet.Remove(otherShadow);

        root=Spawn(2,8f,0f,true);gun.LastProjectile=root;gun.CurrentOwner=GameManager.Instance.PrimaryPlayer;
        root.spawner=s;TakeShadowCollisionSplit(gun,null,GameManager.Instance.PrimaryPlayer);
        Check(s.spawnProjectilesOnCollision,"local original split unaffected");Pool(root);
    }
    void SilentRetirement() {
        for(int mode=0;mode<2;mode++) {
            var p=Spawn(30f,8f,4f);p.pooled=mode==0;
            p.explosive=true;p.deathVfx=true;
            int calls=0;p.OnDestruction+=delegate(Projectile dead){calls++;};
            p.ElapsedTime=4f;p.distance=2f;p.LocalDeltaTime=.01f;p.Speed=0;
            p.Owner=GameManager.Instance.PrimaryPlayer;RetireSpentShadowProjectile(p);
            Check(p.deaths==0 && p.gameObject.activeSelf,"no cleanup after local takeover");
            p.Owner=shadow;RetireSpentShadowProjectile(p);RetireSpentShadowProjectile(p);
            Check(p.silent && !p.gameObject.activeSelf && calls==0 && p.explosions==0 && p.deathEffects==0,"no DieInAir, explosion, death VFX or callbacks");
            if(p.pooled) {
                Check(!IsShadowProjectile(p) && p.gameObject.returns==1 && !p.gameObject.destroyPending,"pool boundary once");
                p.gameObject.activeSelf=true;p.Owner=GameManager.Instance.PrimaryPlayer;
                RetireSpentShadowProjectile(p);
                Check(p.gameObject.activeSelf && p.retirements==1,"local reuse unaffected");
                p.DieInAir(true,false,false,true);
                Check(calls==1 && p.explosions==1 && p.deathEffects==1,"native suppression is not silent, callback preserved");
            } else {
                Check(p.gameObject.destroyPending && p.gameObject.returns==0,"unpooled schedules destroy once");
                ForgetShadowProjectile(p); // model deferred OnDestroy
            }
        }
    }
    void Shots() {
        for(int role=0;role<2;role++) {
            hosting=role==0;IsClient=!hosting;
            var p=Spawn(2f);
            Check(!p.SkipDistanceElapsedCheck && !playerShotRangeOverrides.Contains(p),"short native");
            Check(p.baseData.damage==0 && !p.collidesWithPlayer && p.baseData.force==(hosting?3f:0f),"neutralization preserved");
            p.Step(.25f);p.Step(.25f);Check(p.deaths==0 && p.distance>2f,"strict > at native check");
            p.Step(.25f);Check(p.deaths==1,"short native end");Pool(p);
            p=Spawn(1f,10f,2f);p.Step(.125f);p.Step(.125f);
            Check(p.deaths==1 && p.ElapsedTime==.125f,"range before damping endpoint, no double death");Pool(p);
            p=Spawn(20f,8f,4f);
            for(int i=0;i<120;i++)p.Step(1f/60f);
            Check(p.deaths==1 && p.silent && p.distance<2.01f && p.ElapsedTime>1f,"damping asymptote short of range");
            p=Spawn(1.99f,8f,4f);
            for(int i=0;i<120;i++)p.Step(1f/60f);
            Check(p.deaths==1 && !p.silent && p.distance>p.baseData.range,"reachable final fraction waits for native death");Pool(p);
        }
        var shot=Spawn(ShortPlayerShotRange,8f,0f,true);
        Check(!shot.SkipDistanceElapsedCheck,"shooter short native");Pool(shot);
        shot=Spawn(48f,8f,4f,true);shot.ElapsedTime=5f;shot.distance=2f;shot.Speed=0;shot.Step(.1f);
        Check(!shot.SkipDistanceElapsedCheck && shot.deaths==0,"no forced shadow death on shooter");Pool(shot);
        shot=Spawn(32f);
        for(int i=0;i<160;i++)shot.Step(.125f);
        Check(shot.SkipDistanceElapsedCheck && playerShotRangeOverrides.Contains(shot) && shot.deaths==0,"ordinary long overshoot");
        Pool(shot);Check(!shot.SkipDistanceElapsedCheck && !IsShadowProjectile(shot),"pool restores shadow override");
        shot.SkipDistanceElapsedCheck=true;shot.baseData.range=2;ShadowProjectileOwnerSet(shot,shadow);Pool(shot);
        Check(shot.SkipDistanceElapsedCheck,"native skip not borrowed");
        shot=Spawn(32f);shot.baseData.range=2f;PlayerShotCreated(shot);
        Check(!shot.SkipDistanceElapsedCheck && !playerShotRangeOverrides.Contains(shot),"postprocess shortens range");
        shot.baseData.range=64;PlayerShotCreated(shot);
        Check(shot.SkipDistanceElapsedCheck,"postprocess lengthens range");Pool(shot);
        shot=Spawn(4f);shot.baseData.UsesCustomAccelerationCurve=true;shot.baseData.AccelerationCurve=new Curve();
        shot.baseData.IgnoreAccelCurveTime=.25f;shot.baseData.range=60;PlayerShotCreated(shot);
        for(int i=0;i<5;i++)shot.Step(.125f);
        Check(shot.Speed==0 && shot.deaths==0,"curve pause");
        shot.Step(.125f);Check(shot.Speed>0,"curve accelerates again");
        for(int i=0;i<7;i++)shot.Step(.125f);
        Check(shot.silent && shot.ElapsedTime>=1.25f,"clamped terminal curve");
        shot=Spawn(30f,8f,2f);shot.distance=1;shot.Speed=0;shot.ElapsedTime=.1f;shot.LocalDeltaTime=.01f;
        RetireSpentShadowProjectile(shot);Check(shot.deaths==0,"transient zero");
        shot.ElapsedTime=20;shot.Step(0f);Check(shot.deaths==0,"pause");
        shot.LocalDeltaTime=.01f;
        shot.ManualControl=true;RetireSpentShadowProjectile(shot);shot.ManualControl=false;
        shot.OverrideMotionModule=new object();RetireSpentShadowProjectile(shot);shot.OverrideMotionModule=null;
        shot.IsBulletScript=true;RetireSpentShadowProjectile(shot);shot.IsBulletScript=false;
        shot.ModifyVelocity=new object();RetireSpentShadowProjectile(shot);shot.ModifyVelocity=null;
        shot.PreMoveModifiers=new object();RetireSpentShadowProjectile(shot);shot.PreMoveModifiers=null;
        shot.DestroyMode=Projectile.ProjectileDestroyMode.None;RetireSpentShadowProjectile(shot);
        Check(shot.deaths==0,"controlled, orbit, script or persistent projectiles");
        shot.DestroyMode=Projectile.ProjectileDestroyMode.Destroy;RetireSpentShadowProjectile(shot);
        Check(shot.silent,"positive control: plain exhausted motion");
        shot=Spawn(30f,8f,4f);
        shot.baseData.UsesCustomAccelerationCurve=true;shot.baseData.AccelerationCurve=new Curve{end=1f};
        PlayerShotCreated(shot);
        for(int i=0;i<200;i++)shot.Step(.1f);
        Check(shot.deaths==0 && shot.SkipDistanceElapsedCheck,"curve overrides damping and finishes moving");Pool(shot);
        shot=Spawn(3f,8f,4f);shot.OverrideMotionModule=new object();PlayerShotCreated(shot);
        for(int i=0;i<200;i++)shot.Step(.1f);
        Check(shot.deaths==0 && shot.SkipDistanceElapsedCheck,"long-lived custom motion not range-limited");Pool(shot);
        shot=Spawn(float.PositiveInfinity,8f,4f);
        for(int i=0;i<200;i++)shot.Step(.1f);
        Check(shot.deaths==0,"infinite native range");Pool(shot);
        shot=Spawn(1f);shot.beam=new BasicBeamController();ShadowProjectileOwnerSet(shot,shadow);
        Check(shot.SkipDistanceElapsedCheck && shadowBeams.Contains(shot.beam),"beam path");Pool(shot);
        shadowDiscardActiveShot=true;shot=Spawn(48f);shadowDiscardActiveShot=false;
        Check(!shot.enabled && !shot.SkipDistanceElapsedCheck && shot.baseData.speed==0,"discard not borrowed");Pool(shot);
        Check(playerShotRangeOverrides.Count==0 && shadowProjectiles.Count==0,"no stale borrow");
    }

    void Cycle(Peer p,uint n,Projectile shortShot,Projectile longShot) {
        HeldSample(p,n*2+1,true,true);
        ReplayRemoteHandGunVfx(1);
        HeldSample(p,n*2+2,false,false);
        shortShot.gameObject.activeSelf=true;shortShot.retirements=0;
        ShadowProjectileOwnerSet(shortShot,shadow);PlayerShotCreated(shortShot);
        RetireSpentShadowProjectile(shortShot);
        ShadowProjectileOwnerSet(longShot,shadow);PlayerShotCreated(longShot);Pool(longShot);
    }
    void Warm() {
        PrepareHeld();
        var p=Equip(1,900);
        var a=Spawn(40f,8f,4f);Pool(a);
        var b=Spawn(40f);Pool(b);
        a.ElapsedTime=10f; a.distance=2f; a.Speed=0f; a.LocalDeltaTime=.016f;
        for(uint n=0;n<20000;n++)Cycle(p,n,a,b);
        long beforeSpawn=weaponsState.gunVfxSpawned,beforeStop=weaponsState.gunVfxRetired;
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(uint n=20000;n<120000;n++)Cycle(p,n,a,b);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(weaponsState.gunVfxSpawned-beforeSpawn==200000 && weaponsState.gunVfxRetired-beforeStop==400000,"both hands cycled");
        Check(a.deaths==1 && !b.SkipDistanceElapsedCheck && playerShotRangeOverrides.Count==0,"shot cycle");
        Check(weaponsState.remoteGunVfxOwners.Count==0 && SpawnManager.violations==0,"no residual roots");
        Console.WriteLine("warmup=20000 cycles=100000 pooledRoots=400000 allocated={0} B (CoreCLR, native stubs)",bytes);
        Check(bytes==0,"steady allocations");
    }
    void TrickGunForms() {
        var baseVolley=new ProjectileVolleyData();var altVolley=new ProjectileVolleyData();
        var unknown=new ProjectileVolleyData();
        var prefab=new Gun {IsTrickGun=true,alternateVolley=altVolley,reloadAnimation="pulse",alternateReloadAnimation="pulse",
            shootAnimation="baseFire",alternateShootAnimation="altFire"};
        PickupObjectDatabase.stock=prefab;
        var a=new Gun{IsTrickGun=true,reloadAnimation="pulse",shootAnimation="altFire"};
        var b=new Gun{IsTrickGun=true,reloadAnimation="pulse",shootAnimation="altFire"};
        var pc=new PlayerController{CurrentGun=a,CurrentSecondaryGun=b};
        a.CurrentOwner=b.CurrentOwner=pc;
        b.SetRaw(altVolley);
        Check((GunStateFlags(a,pc,false)&64)==0 && (GunStateFlags(b,pc,true)&64)!=0,"null base and distinct alternate across hands");
        a.SetRaw(altVolley);Check((GunStateFlags(a,pc,false)&64)!=0,"base to alternate");
        a.SetRaw(null);Check((GunStateFlags(a,pc,false)&64)==0,"alternate to null base");
        prefab.SetRaw(baseVolley);a.SetRaw(baseVolley);
        Check(!IsLocalTrickGunAlternate(a),"nonnull stock reference wins over animation");
        a.SetRaw(unknown);
        Check(IsLocalTrickGunAlternate(a),"distinct shoot animation can identify alternate");
        a.shootAnimation="baseFire";Check(!IsLocalTrickGunAlternate(a),"distinct shoot identifies base");
        prefab.reloadAnimation="baseReload";prefab.alternateReloadAnimation="altReload";a.reloadAnimation="altReload";
        Check(IsLocalTrickGunAlternate(a),"distinct reload identifies alternate");
        a.reloadAnimation="baseReload";Check(!IsLocalTrickGunAlternate(a),"distinct reload identifies base");
        prefab.reloadAnimation=prefab.alternateReloadAnimation=a.reloadAnimation="same";
        prefab.shootAnimation=prefab.alternateShootAnimation=a.shootAnimation="same";
        // With no reload history and no distinguishing animation, only the raw volley can set bit 64.
        a.SetRaw(baseVolley);
        Check((GunStateFlags(a,pc,false)&64)==0,"same names: distinct base raw clears bit 64");
        a.SetRaw(altVolley);
        Check((GunStateFlags(a,pc,false)&64)!=0,"same names: distinct alternate raw sets bit 64");
        // A raw reference shared by both stock forms cannot override a distinguishing shoot animation.
        prefab.alternateVolley=baseVolley;a.SetRaw(baseVolley);
        prefab.alternateShootAnimation=a.shootAnimation="uniqueAlt";
        Check((GunStateFlags(a,pc,false)&64)!=0,"shared raw defers to alternate animation");
        prefab.alternateVolley=altVolley;a.SetRaw(unknown);
        prefab.alternateShootAnimation=a.shootAnimation="same";
        b.SetRaw(unknown);b.reloadAnimation=b.shootAnimation="same";
        Check(!IsLocalTrickGunAlternate(a),"indistinguishable names do not imply alternate");
        LocalGunFinishReloadPostfix(a,true);Check(!IsLocalTrickGunAlternate(a),"silent reload does not flip");
        LocalGunFinishReloadPostfix(a,false);
        Check(IsLocalTrickGunAlternate(a) && !IsLocalTrickGunAlternate(b),"reload parity belongs to instance not pickup ID");
        LocalGunFinishReloadPostfix(a,true);Check(IsLocalTrickGunAlternate(a),"silent reload preserves alternate");
        LocalGunFinishReloadPostfix(a,false);Check(!IsLocalTrickGunAlternate(a),"actual second reload restores base");
        PickupObjectDatabase.stock=null;
    }
    public static void RunBlockedLoop() {
        Instance=new EtgMultiplayerPlugin();Instance.BlockedLoop();
    }
    public static void Run() {
        Instance=new EtgMultiplayerPlugin();
        shadowPlayerSet.Add(shadow);
        int beforeForms=checks;Instance.TrickGunForms();int forms=checks-beforeForms;
        Instance.Muzzles();
        RunBlockedLoop();
        Instance=new EtgMultiplayerPlugin();Instance.MissedLoopStart();int vfx=checks;
        Instance.ShadowSplits();Instance.SilentRetirement();Instance.Shots();Instance.InitializedDerivedShots();int shots=checks-vfx;
        Instance=new EtgMultiplayerPlugin();Instance.Warm();
        Console.WriteLine("PASS assertions={0} muzzle={1} shots={2} steady={3} failed=0 C#5 offline; trickForms={4}",checks,vfx-forms,shots,checks-vfx-shots,forms);
    }
}
}
'@
) -join [Environment]::NewLine
$compilerOptions = '/langversion:5','/optimize+','/warn:0'
Add-Type -TypeDefinition $code -CompilerOptions $compilerOptions

# Skip the restarted offhand's retirement only in an isolated in-memory product projection.
# A compilation failure or any other failing assertion is not evidence that the control worked.
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$options)
$retire = @($tree.GetRoot().DescendantNodes().Where({
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RetireRemoteGunVfx'
}))
if ($retire.Count -ne 1) { throw 'Expected one product retirement method for the negative control' }
$mutant = $code.Insert($retire[0].Body.OpenBraceToken.Span.End,' if (slot == ~1) return; ')
$mutant = $mutant -creplace '\b(EtgMultiplayer|UnityEngine)\b','MuzzleMutation$1'
Add-Type -TypeDefinition $mutant -CompilerOptions $compilerOptions
$caught = $false
try { [MuzzleMutationEtgMultiplayer.EtgMultiplayerPlugin]::RunBlockedLoop() }
catch {
    if ($_.Exception.GetBaseException().Message -cne 'FAIL: offhand restarts once; both slots return their active roots at teardown') { throw }
    $caught = $true
}
if (!$caught) { throw 'Missed offhand cleanup escaped the teardown assertion' }
Write-Output 'NEGATIVE missed old offhand cleanup rejected by outgoing-receiver teardown assertion'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
