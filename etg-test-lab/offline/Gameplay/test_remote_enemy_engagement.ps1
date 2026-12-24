#requires -Version 7
$ErrorActionPreference='Stop'
$gameplay=Join-Path $PSScriptRoot '../../../src/Gameplay'
$methods=foreach($file in 'Combat/EtgMultiplayerBossSilentIntro.cs','Combat/EtgMultiplayerBossAssembly.cs',
    'Combat/EtgMultiplayerRatBossRooms.cs','ItemsAndOther/Runtime/EtgMultiplayerTargets.cs'){
    $source=Get-Content -Raw (Join-Path $gameplay $file)
    $owner=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot().Members[0].Members[0]
    $owner.Members | Where-Object {
        $_.Identifier.ValueText -in 'BossSilentIntroTailState','ExecuteSilentGenericIntro','HostSpecificIntroEndPostfix',
            'BossAssemblyBehaviorPrefix','HostRatBossRoomPitfallPostfix','TargetCandidate','EnemyTargetTrack',
            'NetworkTargetSelectionKind','UpdateNetworkEnemyTarget','GatherRoomTargetCandidates','IsRemoteTargetEligible',
            'SelectNetworkEnemyTarget','IsRemoteEnemyTargetInRoom' -or $_.Declaration.Variables.Identifier.ValueText -in 'TargetStickySeconds',
            'TargetHysteresisRatioSq','TargetHysteresisMinDeltaSq','TargetViewportThrottleSeconds'
    } | ForEach-Object ToString
}
$fixture=@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool hosting=true,sessionStarted=true,IsClient,holding;
    int hostFloorCounter=1,headlessIntroDepth,heliWalkInPendingId,heliWalkInPendingFrames;
    HashSet<int> hostTriggeredBossIntros=new HashSet<int>();
    BossSilentIntroTailState bossSilentIntroTailState=new BossSilentIntroTailState();
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public CameraController MainCameraController;
        public PlayerController PrimaryPlayer;
    }
    class CameraController {
        public Vector3 OverridePosition;
        public bool ManualControl,LockToRoom,PreventFuseBombAimOffset;
        public void SetManualControl(bool manual,bool freeze){}
        public void StartTrackingPlayer(){}
    }
    public struct Vector2 {
        public int x;
        public float sqrMagnitude {get{return x*x;}}
        public static Vector2 operator -(Vector2 left,Vector2 right){return new Vector2{x=left.x-right.x};}
    }
    public struct Vector3 {
        public int x;
        public static Vector3 zero;
        public Vector2 XY(){return new Vector2{x=x};}
        public RoomHandler GetAbsoluteRoom(){return null;}
    }
    public struct IntVector2 {
        public int x;
        public static int One=1;
        public Vector2 ToCenterVector2(){return new Vector2{x=x};}
    }
    public class Transform {
        public string name;
        public Vector3 position;
        public Transform[] children;
        public Transform[] GetComponentsInChildren<T>(bool inactive){return children;}
    }
    enum CellTypes { FLOOR }
    public class RoomHandler {
        public enum VisibilityStatus {CURRENT}
        public Transform hierarchyParent=new Transform();
        public RoomHandler TargetPitfallRoom;
        public IntVector2? GetRandomAvailableCell(int size,object type){return new IntVector2{x=21};}
        public string GetRoomName(){return "boss";}
    }
    public class ResourcefulRatBossRoomController {public Transform transform;public RoomHandler room;}
    static System.Reflection.FieldInfo RatBossRoomField=typeof(ResourcefulRatBossRoomController).GetField("room"),GenericIntroIsRunningField;
    int anchor,lootMoves;
    void RelocateDownedAnchorsTo(Vector2 point){anchor=point.x;}
    void RelocateRatPhaseCollapseLoot(RoomHandler from,RoomHandler to,string reason){lootMoves++;}
    public class SpeculativeRigidbody {
        public bool enabled=true,activeInHierarchy=true,m_initialized=true;
        public SpeculativeRigidbody gameObject {get{return this;}}
        public Vector2 GetUnitCenter(object collider){return new Vector2();}
    }
    public class AIActor {
        public enum ActorState {Dormant,Normal}
        public ActorState State;
        public RoomHandler ParentRoom=new RoomHandler();
        public RoomHandler GetAbsoluteParentRoom(){return ParentRoom;}
        public AIActor gameObject {get{return this;}}
        public bool IsBoss,IsDead,IsVulnerable,HasHealthBar,IsMimicEnemy,SuppressTargetSwitch,IsGone,CanTargetEnemies,HasBeenEngaged,IsInReinforcementLayer;
        public bool enabled=true,CanTargetPlayers=true,activeInHierarchy=true;
        public AIActor healthHaver {get{return this;}}
        public object CompanionOwner,mech;
        public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(),behaviorSpeculator=new SpeculativeRigidbody(),OverrideTarget;
        public string name;
        public float GetCurrentHealth(){return 1;}
        public float GetMaxHealth(){return 1;}
        public int GetInstanceID(){return 7;}
        public void ToggleRenderers(bool active){}
        public T GetComponent<T>() where T:class {return mech as T;}
        public bool HasLineOfSightToRigidbody(SpeculativeRigidbody body){return true;}
    }
    class ObjectVisibilityManager {public void ChangeToVisibility(RoomHandler.VisibilityStatus status){}}
    class tk2dSpriteAnimator {public bool alwaysUpdateOffscreen;}
    class GenericIntroDoer {
        public string name;
        public AIActor aiActor;
        public bool InvisibleBeforeIntroAnim,m_hasTriggeredWalkIn,m_isRunning;
        public Action OnIntroFinished;
        public int GetInstanceID(){return 18;}
        public void GetComponentsInChildren<T>(bool inactive,List<T> result){}
    }
    class OtherIntro {public bool IsIntroFinished;}
    class AdvancedDraGunIntroDoer:OtherIntro {}
    class MegalichIntroDoer:OtherIntro {}
    class InfinilichIntroDoer:OtherIntro {}
    class HelicopterIntroDoer:OtherIntro {}
    class MetalGearRatIntroDoer:OtherIntro {
        public string steps="";
        public void Init(){steps+="init ";}
        public void StartIntro(List<tk2dSpriteAnimator> animators){steps+="start ";}
        public void EndIntro(){steps+="end ";HostSpecificIntroEndPostfix(ref IsIntroFinished);}
        public void OnCleanup(){steps+="cleanup";}
    }
    void LogBoth(string message){}
    void RegisterHostRemoteBossBarForActor(AIActor actor){}
    void PublishHostBossMusicSilent(GenericIntroDoer intro,RoomHandler room){}
    bool BossAssemblyHolding(RoomHandler room){return holding;}
    void BindDifficultyBossOnFirstActive(AIActor actor){}
    class PlayerController {public bool IsStealthed;public SpeculativeRigidbody specRigidbody;public RoomHandler CurrentRoom;}
    class Peer {public RoomHandler room;public bool remoteStealthed,hasPos=true;public int floor=1;public float lastPacketTime;}
    class PlayerVitals {public float health=1,armor;public int flags;}
    class Time {public static float unscaledTime;public static int frameCount;}
    enum ColliderType { HitBox }
    bool IsLivingLocalRoomOccupant(PlayerController local){return local!=null;}
    RoomHandler ResolveFootprintRoom(object footprint,object prior){return null;}
    object SampleRoomFootprint(PlayerController local){return null;}
    RoomHandler ResolveRemoteTargetRoomReadOnly(Peer peer){return peer.room;}
    RoomHandler ResolveRemoteRoom(Peer peer){return peer.room;}
    bool CanEngageNetworkRoom(RoomHandler room){return remotePlayers[1].room==room;}
    bool NativeTargetHasObjectPermanence(AIActor actor){return false;}
    bool CanLogTargetDrop(AIActor actor){return false;}
    void LogTargetDropDiagnostic(AIActor actor,string message){}
    int targetLocalFootprintFrame;
    RoomHandler targetLocalFootprintRoom;
    EtgMultiplayerPlugin targetsState {get{return this;}}
    TargetCandidate[] targetCandidateScratch=new TargetCandidate[4];
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
    Dictionary<int,SpeculativeRigidbody> remoteTargetBodies=new Dictionary<int,SpeculativeRigidbody>();
    Dictionary<AIActor,SpeculativeRigidbody> networkEnemyTargets=new Dictionary<AIActor,SpeculativeRigidbody>();
    Dictionary<AIActor,EnemyTargetTrack> enemyTargetTracks=new Dictionary<AIActor,EnemyTargetTrack>();
    static void Check(bool valid,string label){if(!valid)throw new Exception(label);}
    public static void Run(){
        var host=Instance=new EtgMultiplayerPlugin();
        var mech=new MetalGearRatIntroDoer();
        var boss=new AIActor{IsBoss=true,mech=mech};
        boss.behaviorSpeculator.enabled=false;
        int callbacks=0;
        var intro=new GenericIntroDoer{aiActor=boss,OnIntroFinished=delegate{callbacks++;}};
        Check(!BossAssemblyBehaviorPrefix(boss),"premature AI");
        host.ExecuteSilentGenericIntro(intro,boss.ParentRoom);
        host.ExecuteSilentGenericIntro(intro,boss.ParentRoom);
        Check(mech.steps=="init start end cleanup" && callbacks==1 && boss.behaviorSpeculator.enabled && boss.IsVulnerable && BossAssemblyBehaviorPrefix(boss),"silent intro completes once");
        host.holding=true;Check(!BossAssemblyBehaviorPrefix(boss),"assembly gate remains");host.holding=false;
        var pit=new ResourcefulRatBossRoomController{room=new RoomHandler{TargetPitfallRoom=boss.ParentRoom}};
        boss.ParentRoom.hierarchyParent.children=new[]{new Transform{name="Arrival",position=new Vector3{x=17}}};
        HostRatBossRoomPitfallPostfix(pit);
        Check(host.anchor==17 && host.lootMoves==1,"arrival anchor");
        boss.ParentRoom.hierarchyParent.children=new Transform[0];
        HostRatBossRoomPitfallPostfix(pit);
        Check(host.anchor==21,"available cell without Arrival");
        var mimic=new AIActor{IsMimicEnemy=true};
        var normal=new AIActor{ParentRoom=mimic.ParentRoom};
        var target=host.remoteTargetBodies[1]=new SpeculativeRigidbody();
        host.playerVitals[1]=new PlayerVitals();
        var peer=host.remotePlayers[1]=new Peer{room=mimic.ParentRoom};
        host.UpdateNetworkEnemyTarget(mimic);host.UpdateNetworkEnemyTarget(normal);
        Check(mimic.OverrideTarget==target && normal.OverrideTarget==target,"initial encounter");
        peer.room=new RoomHandler();
        host.UpdateNetworkEnemyTarget(mimic);host.UpdateNetworkEnemyTarget(normal);
        Check(mimic.OverrideTarget==target && normal.OverrideTarget==null,"only mimic keeps pursuit");
        peer.remoteStealthed=true;host.UpdateNetworkEnemyTarget(mimic);
        Check(mimic.OverrideTarget==null,"stealth releases");
        peer.remoteStealthed=false;host.UpdateNetworkEnemyTarget(mimic);
        Check(mimic.OverrideTarget==null,"no new target across rooms");
        peer.room=mimic.ParentRoom;host.UpdateNetworkEnemyTarget(mimic);
        peer.floor++;host.UpdateNetworkEnemyTarget(mimic);
        Check(mimic.OverrideTarget==null,"floor change releases");
    }
'@
$code=(@($fixture)+$methods+@('}}')) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
'PASS remote engagement: mech silent completion, AI hold, pit arrival, mimic pursuit and stale target release'
