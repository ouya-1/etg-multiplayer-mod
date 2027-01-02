#requires -Version 7
$ErrorActionPreference='Stop'
$gameplay=Join-Path $PSScriptRoot '../../../src/Gameplay'
$methods=foreach($file in 'Combat/EtgMultiplayerBossSilentIntro.cs','Combat/EtgMultiplayerBossAssembly.cs','Combat/EtgMultiplayerBossMusic.cs',
    'Combat/EtgMultiplayerRatBossRooms.cs','ItemsAndOther/Runtime/EtgMultiplayerTargets.cs'){
    $source=Get-Content -Raw (Join-Path $gameplay $file)
    $owner=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot().Members[0].Members[0]
    $owner.Members | Where-Object {
        $_.Identifier.ValueText -in 'BossSilentIntroTailState','ExecuteSilentGenericIntro','HostSpecificIntroEndPostfix',
            'RemoteSilentBossIntroPrefix','IsHostPhysicallyInRoom','BossAssemblyIntroPrefix','BossIntroRoom',
            'BossAssemblyHolding','FinishSilentDragunAfterSwap','RemoteBossModifyCameraPrefix',
            'BossMusicState','PublishHostBossMusicSilent','PublishHostBossMusic','BossMusicSwitchedPostfix','BossMusicSwitchPrefix',
            'BossMusicMegalichPostfix','BossMusicInfinilichPostfix','BossMusicDragunTwoPostfix','TickBossMusic','HandleBossMusic',
            'bossMusicPlaying','bossMusicTrack','clientBossMusicPlaying','IsClientEligibleForBossMusic',
            'BossAssemblyBehaviorPrefix','HostRatBossRoomPitfallPostfix','TargetCandidate','EnemyTargetTrack',
            'NetworkTargetSelectionKind','UpdateNetworkEnemyTarget','GatherRoomTargetCandidates','IsRemoteTargetEligible',
            'SelectNetworkEnemyTarget','IsRemoteEnemyTargetInRoom' -or $_.Declaration.Variables.Identifier.ValueText -in 'TargetStickySeconds',
            'TargetHysteresisRatioSq','TargetHysteresisMinDeltaSq','TargetViewportThrottleSeconds','DragunTwoTrack','LichPhaseTwoTrack',
            'LichPhaseThreeTrack','EndTimesTrack','bossMusicState','bossMusicPlayback','bossLocalPlayback','bossMusicOwnerId',
            'bossMusicSequence','clientBossMusicTrack','bossMusicDragunTwo','clientBossMusicDragunTwo'
    } | ForEach-Object ToString
}
$music=foreach($file in 'Combat/EtgMultiplayerBossMusicPlaybackCore.cs','Combat/EtgMultiplayerBossLocalPlaybackCore.cs','../Networking/EtgMultiplayerBossMusicWire.cs'){
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $gameplay $file))).GetRoot().Members[0].ToString()
}
$fixture=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using GameObject=EtgMultiplayer.EtgMultiplayerPlugin.AIActor;
using Dungeonator=EtgMultiplayer.EtgMultiplayerPlugin;
namespace EtgMultiplayer {
static class WireProtocol { public const uint Magic=0x4d475445; }
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool hosting=true,sessionStarted=true,IsClient,localDowned;
    class HarmonyPriority:Attribute { public HarmonyPriority(int priority){} }
    class Priority { public const int Low=200; }
    class BossAssembly { public int phase; public bool introPending; }
    BossAssembly gate;
    BossAssembly GetBossAssembly(RoomHandler room){return gate;}
    static RoomHandler ResolveIntroRoom(GenericIntroDoer intro){return intro.aiActor.ParentRoom;}
    int hostFloorCounter=1,headlessIntroDepth,heliWalkInPendingId,heliWalkInPendingFrames;
    HashSet<int> hostTriggeredBossIntros=new HashSet<int>();
    BossSilentIntroTailState bossSilentIntroTailState=new BossSilentIntroTailState();
    class GameManager {
        public static bool HasInstance=true;
        public static bool IsBossIntro;
        public static GameManager Instance=new GameManager();
        public CameraController MainCameraController;
        public PlayerController PrimaryPlayer;
    }
    public class CameraController {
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
        public int x,y;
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
        public RoomHandler area {get{return this;}}
        public IntVector2 basePosition=new IntVector2{x=16,y=21};
        public enum VisibilityStatus {CURRENT}
        public Transform hierarchyParent=new Transform();
        public RoomHandler TargetPitfallRoom;
        public IntVector2? GetRandomAvailableCell(int size,object type){return new IntVector2{x=21};}
        public string GetRoomName(){return "boss";}
    }
    public class ResourcefulRatBossRoomController {public Transform transform;public RoomHandler room;}
    static class RatBossRoomWire { public const byte FlagPhaseTwoEntered=16; }
    void SetHostRatBossRoomFlag(byte flag,bool value,ResourcefulRatBossRoomController room) {}
    static System.Reflection.FieldInfo RatBossRoomField=typeof(ResourcefulRatBossRoomController).GetField("room"),GenericIntroIsRunningField;
    int anchor,lootMoves;
    void RelocateDownedAnchorsTo(Vector2 point){anchor=point.x;}
    void RelocateRatPhaseCollapseLoot(RoomHandler from,RoomHandler to,string reason){lootMoves++;}
    public class SpeculativeRigidbody {
        public bool enabled=true,activeInHierarchy=true,m_initialized=true,CollideWithOthers;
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
        public object CompanionOwner,specific,generic;
        public DragunCracktonMap gold=new DragunCracktonMap();
        public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(),behaviorSpeculator=new SpeculativeRigidbody(),OverrideTarget;
        public string name;
        public float GetCurrentHealth(){return 1;}
        public float GetMaxHealth(){return 1;}
        public int GetInstanceID(){return 7;}
        public void ToggleRenderers(bool active){}
        public T GetComponent<T>() where T:class {return this as T ?? specific as T ?? generic as T ?? gold as T;}
        public T GetComponentInParent<T>() where T:class {return GetComponent<T>();}
        public bool HasLineOfSightToRigidbody(SpeculativeRigidbody body){return true;}
    }
    class ObjectVisibilityManager {public void ChangeToVisibility(RoomHandler.VisibilityStatus status){}}
    public class tk2dSpriteAnimator {public bool alwaysUpdateOffscreen;}
    public class Component {
        public AIActor aiActor;
        public AIActor gameObject {get{return aiActor;}}
        public Transform transform;
        public T GetComponent<T>() where T:class {return aiActor as T ?? aiActor.GetComponent<T>();}
    }
    public class MonoBehaviour:Component {}
    public class GenericIntroDoer:MonoBehaviour {
        public string name;
        public string BossMusicEvent="authored";
        public CameraController m_camera;
        public RoomHandler m_room;
        public bool InvisibleBeforeIntroAnim,m_hasTriggeredWalkIn,m_isRunning;
        public Action OnIntroFinished;
        static int nextId;
        readonly int id=++nextId;
        public int GetInstanceID(){return id;}
        IEnumerator pending;
        public void StartCoroutine(IEnumerator work){Check(pending==null,"duplicate pending coroutine");if(work.MoveNext())pending=work;}
        public void NextFrame(){if(pending!=null && !pending.MoveNext())pending=null;}
        public bool Trigger(PlayerController player){return BossAssemblyIntroPrefix(this) && RemoteSilentBossIntroPrefix(this,player);}
        public void GetComponentsInChildren<T>(bool inactive,List<T> result){}
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class {
            return new T[]{aiActor.specRigidbody as T, aiActor as T};
        }
    }
    public class DragunCracktonMap {
        public bool preGold;
        public int conversions;
        public void ConvertToGold(){Check(preGold,"conversion before PreGold");conversions++;}
    }
    class SuperReaperController {public static bool PreventShooting;}
    class SpecificIntroDoer:MonoBehaviour {
        public bool IsIntroFinished,initialized,playing;
        public int starts,ends,cleanups;
        public virtual void PlayerWalkedIn(PlayerController player,List<tk2dSpriteAnimator> animators){initialized=true;}
        public virtual void StartIntro(List<tk2dSpriteAnimator> animators){starts++;playing=true;}
        public virtual void EndIntro(){
            ends++;playing=false;HostSpecificIntroEndPostfix(ref IsIntroFinished);
            if(Instance.musicHooks){
                if(this is MegalichIntroDoer)BossMusicMegalichPostfix(this);
                if(this is InfinilichIntroDoer)BossMusicInfinilichPostfix(this);
                if(this is MetalGearRatIntroDoer){
                    BossMusicSwitchPrefix(RatTrack,gameObject);
                    BossMusicSwitchedPostfix(RatTrack,gameObject);
                }
            }
        }
        public virtual void OnCleanup(){cleanups++;}
        public virtual bool Ready(){return IsIntroFinished && !playing && ends==1;}
    }
    class AdvancedDraGunIntroDoer:SpecificIntroDoer {
        public bool pit,limbs,dummy,hasDoneIntro,focus;
        public override void PlayerWalkedIn(PlayerController player,List<tk2dSpriteAnimator> animators){
            initialized=true;dummy=true;limbs=false;
        }
        public override void StartIntro(List<tk2dSpriteAnimator> animators){
            base.StartIntro(animators);aiActor.gold.ConvertToGold();
        }
        public override void EndIntro(){
            Check(initialized,"dragun dummy/limb references missing");
            ends++;dummy=false;limbs=pit=hasDoneIntro=true;
            focus=RemoteBossModifyCameraPrefix(this,true);
            IsIntroFinished=true;
        }
        public override bool Ready(){return base.Ready() && !dummy && limbs && pit && hasDoneIntro && !focus && aiActor.gold.conversions==1;}
    }
    class MegalichIntroDoer:SpecificIntroDoer {
        bool blank=true;
        int blocked;
        public override void StartIntro(List<tk2dSpriteAnimator> animators){base.StartIntro(animators);blank=false;}
        public void BlockPitTiles(bool value){blocked+=value?1:-1;}
        public override bool Ready(){return base.Ready() && !blank && blocked==1 && !SuperReaperController.PreventShooting;}
    }
    class tk2dBaseSprite {
        public struct Color {
            public float alpha;
            public Color WithAlpha(float value){return new Color{alpha=value};}
        }
        public Color color;
    }
    class InfinilichIntroDoer:SpecificIntroDoer {
        public tk2dBaseSprite m_shadowSprite;
        bool hidden=true;
        public override void PlayerWalkedIn(PlayerController player,List<tk2dSpriteAnimator> animators){
            m_shadowSprite=new tk2dBaseSprite();initialized=true;
        }
        public override void StartIntro(List<tk2dSpriteAnimator> animators){
            base.StartIntro(animators);hidden=false;m_shadowSprite.color=m_shadowSprite.color.WithAlpha(0f);
        }
        public override void EndIntro(){hidden=false;base.EndIntro();}
        public override bool Ready(){return base.Ready() && starts==1 && initialized && !hidden && m_shadowSprite.color.alpha==1f && !SuperReaperController.PreventShooting;}
    }
    class HelicopterIntroDoer:SpecificIntroDoer {}
    class LichIntroDoer:SpecificIntroDoer {public static bool DoubleLich=true;}
    class MetalGearRatIntroDoer:SpecificIntroDoer {
        bool dark,childEnabled=true;
        public void Init(){if(!initialized)dark=initialized=true;}
        public override void PlayerWalkedIn(PlayerController player,List<tk2dSpriteAnimator> animators){Init();}
        public override void StartIntro(List<tk2dSpriteAnimator> animators){
            Check(dark,"mech Init missing");base.StartIntro(animators);childEnabled=false;
        }
        public override void EndIntro(){Check(dark && playing && !childEnabled,"mech EndIntro out of order");dark=false;base.EndIntro();}
        public override void OnCleanup(){Check(ends==1,"mech cleanup before end");childEnabled=true;base.OnCleanup();}
        public override bool Ready(){return base.Ready() && starts==1 && cleanups==1 && !dark && childEnabled;}
    }
    void LogBoth(string message){}
    void RegisterHostRemoteBossBarForActor(AIActor actor){}
    public class DungeonFloorMusicController {}
    class EnemyState {public AIActor actor;}
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    const string RatTrack="Play_MUS_Rat_Theme_02";
    const byte ProtocolRevision=255;
    int bossMusicStarts,bossMusicRoomX,bossMusicRoomY,myFloor,frames;
    bool verboseLogs,musicHooks=true;
    EtgMultiplayerPlugin client;
    bool IsParallelPunchoutActive(){return false;}
    void TickClientBossMusic(){throw new Exception("unexpected playback");}
    bool BroadcastWorldPacket(byte[] data){
        frames++;client.HandleBossMusic(data);return true;
    }
    void CheckMusic(string expected,bool direct){
        client=new EtgMultiplayerPlugin{IsClient=true};
        TickBossMusic();TickBossMusic();
        Console.WriteLine("mirror expected={0} actual={1} direct={2} starts={3} frames={4}",expected,client.clientBossMusicTrack,client.clientBossMusicDragunTwo,bossMusicStarts,frames);
        Check(frames==1 && client.clientBossMusicTrack==expected && client.clientBossMusicDragunTwo==direct
            && client.IsClientEligibleForBossMusic(GameManager.Instance),"missing, duplicate or wrong client music frame");
        if(!direct) Check(client.bossMusicState.clientBossMusicOwnerId==77 && client.bossMusicState.clientBossMusicRoomX==16,"lost emitter or room");
    }
    void BindDifficultyBossOnFirstActive(AIActor actor){}
    public class PlayerController {public bool IsStealthed,IsGhost;public SpeculativeRigidbody specRigidbody;public RoomHandler CurrentRoom;}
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
    static void Phase(SpecificIntroDoer specific,bool noGate,bool hooks=true,bool stopped=false){
        var host=Instance=new EtgMultiplayerPlugin{localDowned=true,gate=new BossAssembly{phase=1}};
        var boss=specific.aiActor=new AIActor{IsBoss=true,specific=specific};
        host.enemyStates[77]=new EnemyState{actor=boss};host.musicHooks=hooks;
        var player=GameManager.Instance.PrimaryPlayer=new PlayerController{CurrentRoom=boss.ParentRoom};
        var intro=new GenericIntroDoer{aiActor=boss};boss.generic=intro;
        boss.behaviorSpeculator.enabled=false;
        SuperReaperController.PreventShooting=specific is MegalichIntroDoer || specific is InfinilichIntroDoer;
        int callbacks=0;bool readyAtCallback=false;
        intro.OnIntroFinished=delegate{callbacks++;readyAtCallback=specific.Ready() && BossAssemblyBehaviorPrefix(boss);};
        Check(!intro.Trigger(player) && !BossAssemblyBehaviorPrefix(boss),"boarding must hold");
        host.gate.phase=2;host.gate.introPending=true;
        Check(!intro.Trigger(player) && callbacks==0 && !boss.behaviorSpeculator.enabled && !BossAssemblyBehaviorPrefix(boss),"pending must hold");
        intro.NextFrame();Check(callbacks==0 && host.bossMusicStarts==0 && specific.ends==0,"pending queued silent work");
        host.gate.introPending=false;
        if(noGate)host.gate=null;
        host.localDowned=false;
        Check(intro.Trigger(player) && callbacks==0 && !BossAssemblyBehaviorPrefix(boss),"rescued before trigger must use native intro and wait");
        host.localDowned=true;
        bool direct=specific is AdvancedDraGunIntroDoer && !noGate && hooks && !stopped;
        if(direct || stopped)BossMusicDragunTwoPostfix(null);
        if(stopped){host.bossMusicPlayback.BeginNativeStop(false);host.bossMusicPlayback.PublishHostStop();}
        var dragon=specific as AdvancedDraGunIntroDoer;
        var enterer=dragon==null?player:null;
        Check(!intro.Trigger(enterer) && !intro.Trigger(enterer),"silent trigger must not play native intro");
        if(dragon!=null){
            boss.IsGone=true;
            boss.gold.preGold=true;dragon.pit=false;
            Check(!BossAssemblyBehaviorPrefix(boss) && !dragon.initialized && callbacks==0 && !boss.IsVulnerable,"old dragun still owns pit before destruction");
        }
        host.localDowned=noGate;
        bool replay=intro.Trigger(player);
        intro.NextFrame();
        bool after=BossAssemblyBehaviorPrefix(boss);
        host.localDowned=false;
        Console.WriteLine("{0} {1}: callbacks={2} ends={3} world={4} AI={5} replay={6}",specific.GetType().Name,noGate?"ungated":"released",callbacks,specific.ends,specific.Ready(),after,replay);
        Check(readyAtCallback && callbacks==1 && specific.Ready() && after && boss.IsVulnerable && boss.behaviorSpeculator.enabled,"silent world/AI not ready at callback");
        if(dragon!=null)Check(!boss.IsGone && boss.specRigidbody.CollideWithOthers,"gold boss must be present and collidable");
        Check(!replay && !intro.Trigger(player),"revival replayed intro");
        string expected=direct?DragunTwoTrack:!hooks?intro.BossMusicEvent:specific is MetalGearRatIntroDoer?RatTrack:
            specific is MegalichIntroDoer?LichPhaseTwoTrack:specific is InfinilichIntroDoer?LichPhaseThreeTrack:intro.BossMusicEvent;
        host.CheckMusic(expected,direct);
        if(!(specific is MetalGearRatIntroDoer && hooks))Check(host.bossMusicStarts==(stopped?2:1),"duplicate music publication");
        host.gate=new BossAssembly{phase=1};Check(!BossAssemblyBehaviorPrefix(boss),"assembly gate remains");
    }
    static void DragunReheld(){
        var host=Instance=new EtgMultiplayerPlugin{localDowned=true,gate=new BossAssembly{phase=2}};
        var dragon=new AdvancedDraGunIntroDoer();
        var boss=dragon.aiActor=new AIActor{IsBoss=true,specific=dragon};
        var player=GameManager.Instance.PrimaryPlayer=new PlayerController{CurrentRoom=boss.ParentRoom};
        var intro=new GenericIntroDoer{aiActor=boss};
        Check(!intro.Trigger(player),"not delayed");boss.gold.preGold=true;
        host.gate.introPending=true;host.localDowned=false;
        Check(!intro.Trigger(player),"pending rescue escaped");intro.NextFrame();
        Check(dragon.ends==0 && !dragon.initialized && host.bossMusicStarts==0 && !BossAssemblyBehaviorPrefix(boss),"pending changed during swap: woke early");
        host.gate.introPending=false;
        Check(intro.Trigger(player),"rescued native arrival swallowed after release");
    }
    static void NativeOwner(SpecificIntroDoer specific){
        var host=Instance=new EtgMultiplayerPlugin();
        var boss=specific.aiActor=new AIActor{IsBoss=true,specific=specific};
        var player=GameManager.Instance.PrimaryPlayer=new PlayerController{CurrentRoom=boss.ParentRoom};
        int callbacks=0;
        var intro=new GenericIntroDoer{aiActor=boss,OnIntroFinished=delegate{callbacks++;}};
        host.IsClient=true;
        Check(!intro.Trigger(player) && callbacks==0,"client entered native intro");
        host.IsClient=false;
        intro.m_camera=new CameraController();
        Check(intro.Trigger(player),"rescued host could not start native intro");
        var animators=new List<tk2dSpriteAnimator>();
        boss.gold.preGold=true;
        specific.PlayerWalkedIn(player,animators);
        GameManager.IsBossIntro=true;host.localDowned=true;
        Check(!intro.Trigger(player),"delayed native intro opened twice");intro.NextFrame();
        Check(callbacks==0 && specific.ends==0 && host.bossMusicStarts==0,"two-frame native startup taken over");
        specific.StartIntro(animators);
        intro.m_isRunning=true;host.localDowned=true;
        Check(!intro.Trigger(player) && !BossAssemblyBehaviorPrefix(boss) && specific.ends==0,"downed during native intro took over");
        specific.EndIntro();specific.OnCleanup();intro.m_isRunning=false;GameManager.IsBossIntro=false;
        Check(!intro.Trigger(player) && callbacks==0 && specific.ends==1 && BossAssemblyBehaviorPrefix(boss),"completed native intro ran a second time");
    }
    static void OtherBoss(SpecificIntroDoer specific){
        var host=Instance=new EtgMultiplayerPlugin{localDowned=true};
        var boss=specific.aiActor=new AIActor{IsBoss=true,specific=specific};
        var intro=new GenericIntroDoer{aiActor=boss,m_hasTriggeredWalkIn=true};boss.generic=intro;
        host.hostTriggeredBossIntros.Add(boss.GetInstanceID());
        Check(!intro.Trigger(GameManager.Instance.PrimaryPlayer) && specific.ends==0 && host.bossMusicStarts==1,"other intro received phase cleanup");
        if(specific is HelicopterIntroDoer){
            for(int frame=1;frame<=4;frame++) Check(BossAssemblyBehaviorPrefix(boss)==(frame==4),"helicopter fallback changed");
        } else Check(LichIntroDoer.DoubleLich && BossAssemblyBehaviorPrefix(boss),"double lich erroneously blocked");
    }
    public static void Run(){
        int failures=0;
        foreach(bool noGate in new[]{false,true}){
            foreach(var specific in new SpecificIntroDoer[]{new MetalGearRatIntroDoer(),new AdvancedDraGunIntroDoer(),new MegalichIntroDoer(),new InfinilichIntroDoer()}){
                try{Phase(specific,noGate);}catch(Exception error){failures++;Console.WriteLine("FAIL "+specific.GetType().Name+": "+error.Message);}
            }
        }
        OtherBoss(new LichIntroDoer());OtherBoss(new HelicopterIntroDoer());
        Phase(new AdvancedDraGunIntroDoer(),false,true,true);
        try{DragunReheld();}catch(Exception error){failures++;Console.WriteLine("FAIL "+error.Message);}
        foreach(var specific in new SpecificIntroDoer[]{new MetalGearRatIntroDoer(),new AdvancedDraGunIntroDoer(),new MegalichIntroDoer(),new InfinilichIntroDoer()})
            try{NativeOwner(specific);}catch(Exception error){failures++;Console.WriteLine("FAIL "+specific.GetType().Name+": "+error.Message);}
        foreach(var specific in new SpecificIntroDoer[]{new MetalGearRatIntroDoer(),new AdvancedDraGunIntroDoer(),new MegalichIntroDoer(),new InfinilichIntroDoer()})
            try{Phase(specific,false,false);}catch(Exception error){failures++;Console.WriteLine("FAIL no hook "+specific.GetType().Name+": "+error.Message);}
        Check(failures==0,"phase scenarios failed: "+failures);
        GameManager.Instance.PrimaryPlayer=null;
        var host=Instance=new EtgMultiplayerPlugin();
        var boss=new AIActor{IsBoss=true};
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
$code=(@($fixture)+$methods+@('}}')+$music) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
'PASS remote engagement: four phase intros, assembly hold, rescue, repeat, double lich, helicopter, pit arrival and pursuit'
