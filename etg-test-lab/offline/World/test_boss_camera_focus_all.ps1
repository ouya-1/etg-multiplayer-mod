#requires -Version 7
# Compile the actual client reconciler and its scene/phase gates. No game, build or network.
$ErrorActionPreference = 'Stop'
function Read-Source([string]$file) {
    $root = (Join-Path $PSScriptRoot '../../..')
    $src = Join-Path $root 'src'
    $hits = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter $file)
    if ($hits.Count -ne 1) { throw "Ambiguous or missing source: $file" }
    $path = $hits[0].FullName
    foreach ($p in $root, $src, $path) {
        if ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing linked input: $p"
        }
    }
    [IO.File]::ReadAllText($path)
}
function Member([string]$source, [string]$name) {
    $pattern = '(?ms)^        private (?:sealed class |\w+ )' + $name + '(?:\([^{]*?\))?\s*\{.*?^        \}'
    $hits = [regex]::Matches($source, $pattern)
    if ($hits.Count -ne 1) { throw "Missing or ambiguous member: $name" }
    $hits[0].Value
}
$boss = Read-Source 'EtgMultiplayerBosses.cs'
$past = Read-Source 'EtgMultiplayerPastScene.cs'
$rat = Read-Source 'EtgMultiplayerRatBossRooms.cs'

# The full game lifecycle is not runnable here. Verify the actual call sites as
# well as exercising immediate teardown with no current camera in the fixture.
$sync = Member $boss 'TickBossSync'
if ($sync -notmatch 'TickBossCombatViewLease\(gm\);\s+TickClientBossFocus\(gm\);' -or
    $sync -notmatch 'if \(!gateOpen \|\| !IsClient\)\s*\{[^}]*clientBossFocus\.Clear\(\);' -or
    (Member $boss 'ClearBossState') -notmatch 'clientBossFocus\.Clear\(\);' -or
    (Member $past 'ClearPastScene') -notmatch 'clientBossFocus\.Clear\(\);' -or
    (Member (Read-Source 'EtgMultiplayerSession.cs') 'DropConnection') -notmatch 'ClearPastScene\(\);' -or
    (Member (Read-Source 'EtgMultiplayerReconnect.cs') 'ResetCurrentClientForReconnect') -notmatch 'ClearPastScene\(\);') {
    throw 'Missing boss focus tick, disconnect or floor cleanup hook'
}
$members = @(
    Member $boss 'BossFrame'
    Member $boss 'BossIntroMotion'
    Member $boss 'ClientBossFocusSet'
    Member $boss 'CanUseClientBossFocus'
    Member $boss 'TickClientBossFocus'
    Member $past 'CanFocusPastSceneBoss'
    Member $rat 'RatRoomCacheState'
    Member $rat 'RatMechCameraLeaseCore'
    Member $rat 'CanFocusRatMech'
    Member $rat 'ReleaseClientMechCamera'
)
$fixture = @'
using System;
using System.Collections.Generic;

namespace EtgMultiplayer {
public sealed class BossCameraFocusRegression {
    static int adds, removes, created, destroyed;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }

    struct Color {}
    struct IntVector2 {
        public int x, y;
        public IntVector2(int x, int y) { this.x=x; this.y=y; }
        public Vector2 ToVector2() { return new Vector2(x,y); }
        public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x==b.x && a.y==b.y; }
        public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a==b); }
        public override bool Equals(object o) { return o is IntVector2 && this==(IntVector2)o; }
        public override int GetHashCode() { return x^y; }
    }
    const byte BossIntroFlagDummySource=128;
    static class Mathf {
        public static float Clamp01(float value) { return Math.Max(0,Math.Min(value,1)); }
        public static float Lerp(float start,float end,float amount) { return start+(end-start)*amount; }
    }
    struct Vector2 {
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator -(Vector2 left,Vector2 right) { return new Vector2(left.x-right.x,left.y-right.y); }
        public static Vector2 Lerp(Vector2 start,Vector2 end,float amount) { return new Vector2(Mathf.Lerp(start.x,end.x,amount),Mathf.Lerp(start.y,end.y,amount)); }
        public float x, y;
        public static Vector2 zero;
        public Vector2(float x, float y) { this.x=x; this.y=y; }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x==b.x && a.y==b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a==b); }
        public override bool Equals(object o) { return o is Vector2 && this==(Vector2)o; }
        public override int GetHashCode() { return x.GetHashCode(); }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0); }
    }
    struct Vector3 {
        public float sqrMagnitude { get { return x*x+y*y+z*z; } }
        public static Vector3 operator -(Vector3 left,Vector3 right) { return new Vector3(left.x-right.x,left.y-right.y,left.z-right.z); }
        public static Vector3 Lerp(Vector3 start,Vector3 end,float amount) { return new Vector3(Mathf.Lerp(start.x,end.x,amount),Mathf.Lerp(start.y,end.y,amount),Mathf.Lerp(start.z,end.z,amount)); }
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    }
    class Transform { public Vector3 position; public Transform parent; }
    class GameObject {
        public readonly Transform transform = new Transform();
        public CameraController owner;
        public bool activeInHierarchy=true, proxy, dead;
        public GameObject(string name) { if (name=="EtgmBossRoomFocus") { proxy=true; created++; } }
    }
    static class UnityEngine {
        public static class Object {
            public static void Destroy(GameObject point) {
                Check(point.proxy && point.owner==null && !point.dead,"destroyed authored, attached or dead point");
                point.dead=true;
                destroyed++;
            }
        }
    }
    class CameraController {
        public bool ManualControl, LockToRoom;
        public readonly GameObject foreign = new GameObject("another camera user's point");
        readonly List<GameObject> points = new List<GameObject>();
        public CameraController() { points.Add(foreign); foreign.owner=this; }
        public void AddFocusPoint(GameObject point) {
            Check(point!=null && !point.dead && point.owner==null && !points.Contains(point),"duplicate or invalid add");
            points.Add(point); point.owner=this; adds++;
        }
        public void RemoveFocusPoint(GameObject point) {
            Check(point!=foreign && !point.dead && point.owner==this && points.Remove(point),"wrong camera or removal order");
            point.owner=null; removes++;
        }
        public GameObject Proxy() { return points.Find(delegate(GameObject p) { return p.proxy; }); }
        public void Expect(string label, params GameObject[] expected) {
            Check(points.Contains(foreign) && points.Count==1+expected.Length, label+": count or ownership");
            foreach (GameObject point in expected)
                Check(point!=null && points.Contains(point) && point.owner==this && !point.dead,label+": missing point");
        }
    }
    class Area { public IntVector2 basePosition=new IntVector2(42,-13); }
    class RoomHandler {
        public Area area=new Area();
        public Transform hierarchyParent=new Transform();
        public GenericIntroDoer intro;
    }
    static GenericIntroDoer FindRoomBossPresentationIntro(RoomHandler room) { return room.intro; }
    class Player { public RoomHandler CurrentRoom=new RoomHandler(); }
    class GameManager {
        public static GameManager Instance;
        public static bool HasInstance { get { return Instance!=null; } }
        public static bool IsBossIntro, IsReturningToBreach;
        public bool IsLoadingLevel, IsPaused;
        public Player PrimaryPlayer=new Player();
        public CameraController MainCameraController=new CameraController();
    }
    class MegalichIntroDoer { public GameObject head; }
    class MetalGearRatIntroDoer { public GameObject head; }
    class GenericIntroDoer { public GameObject cameraFocus; public Vector2 roomPositionCameraFocus; }
    class DraGunController {}
    class DraGunIntroDoer {}
    class AdvancedDraGunIntroDoer {}
    class AgunimIntroDoer {}
    class Health { public bool IsDead; }
    class AIActor {
        public GameObject gameObject=new GameObject("actor");
        public Health healthHaver=new Health();
        public RoomHandler ParentRoom;
        public GenericIntroDoer generic=new GenericIntroDoer();
        public object specific;
        public T GetComponent<T>() where T:class { return (generic as T) ?? (specific as T); }
    }
    class EnemyState { public int floor; public AIActor actor; public bool clientTerminal,deathObserved; }
    class Minigame { public bool IsActive; }
    static class Time { public static float unscaledTime=10; }
    static class PastSceneWire {
        public enum ViewFlags { None=0, Ark=1 }
        public class Frame { public float[] Values=new float[26]; }
    }
    static class RatBossRoomWire { public const byte FlagMechCameraActive=8,FlagMechDestroyed=4; }
    static class Projectile { public static void ResetGlobalProjectileDepth() {} }
    static class BasicBeamController { public static void ResetGlobalBeamHeight() {} }
    readonly ClientBossFocusSet clientBossFocus=new ClientBossFocusSet();
    readonly Dictionary<int,BossFrame> bossFrames=new Dictionary<int,BossFrame>();
    readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    readonly Dictionary<int,object> bossChildrenRetirements=new Dictionary<int,object>();
    readonly GameManager gm=new GameManager();
    readonly Minigame minigameAuthority=new Minigame();
    const int ZoomLeaseBossCombat=2, ZoomLeasePastScene=8, ZoomLeaseRatMech=16;
    const float PeerTimeout=8;
    int mySlot=1,myFloor=4,activeZoomLeases=ZoomLeaseBossCombat;
    bool IsClient=true,sessionStarted=true,applicationQuitting,settlementPending,settlementFinalized;
    bool bossHostManualCamera,bossCameraLeaseApplied,clientBossIntro,pastSceneActive,pastSceneLocked,pastSceneViewAcquired;
    readonly RatMechCameraLeaseCore ratMechCameraLease = new RatMechCameraLeaseCore();
    bool clientMechCameraApplied { get { return ratMechCameraLease.Applied; } }
    bool gateOpen=true,tombstone,duel,transition,parallel;
    class ResourcefulRatBossRoomController {} class MetalGearRatRoomController {}
    class ResourcefulRatRewardRoomController {} class ResourcefulRatController {}
    class BulletPastRoomController {} struct PendingRatMouseTrap {}
    readonly RatRoomCacheState ratRoomCacheState=new RatRoomCacheState();
    PastSceneWire.Frame pastSceneViewFrame;
    PastSceneWire.ViewFlags pastSceneViewFlags;
    object bossDeathView;
    float sinceLastRx,bossReceivedAt=Time.unscaledTime,pastSceneLastViewAt=Time.unscaledTime;
    bool CanCreateEnemyDummies() { return gateOpen; }
    bool CoopPastDuelOwnsCamera() { return duel; }
    bool IsParallelPunchoutActive() { return parallel; }
    bool IsSequentialPastTransitionLocked() { return transition; }
    bool IsEnemyTombstoned(int id) { return tombstone; }
    void ReleaseZoomLease(int bit, CameraController c, bool immediate, bool yielded) { activeZoomLeases &= ~bit; }

    AIActor Spawn(int id, object specific) {
        GameManager.Instance=gm;
        AIActor actor=new AIActor { specific=specific }; // Raw replica: no ParentRoom.
        bossFrames[id]=new BossFrame { id=id,room=gm.PrimaryPlayer.CurrentRoom.area.basePosition,flags=2,health=50 };
        enemyStates[id]=new EnemyState { actor=actor, floor=myFloor };
        return actor;
    }
    void Tick() { TickClientBossFocus(gm); }
    void On(GameObject point) { Tick(); gm.MainCameraController.Expect("live", point); }
    void Off(string label) { Tick(); gm.MainCameraController.Expect(label); }

    void TestHead(bool rat) {
        RoomHandler room=gm.PrimaryPlayer.CurrentRoom;
        MegalichIntroDoer lich=new MegalichIntroDoer();
        MetalGearRatIntroDoer mech=new MetalGearRatIntroDoer();
        AIActor actor=Spawn(1,rat ? (object)mech : lich);
        CameraController first=gm.MainCameraController;
        if (rat) {
            ratRoomCacheState.clientMechRoom=room; Check(ratMechCameraLease.TryAcquire(), "initial mech lease");
            ratRoomCacheState.clientRatBossRoomFlags=RatBossRoomWire.FlagMechCameraActive;
            activeZoomLeases=ZoomLeaseRatMech;
        } else {
            pastSceneActive=pastSceneViewAcquired=true;
            pastSceneViewFrame=new PastSceneWire.Frame();
            activeZoomLeases=ZoomLeasePastScene;
        }
        Off("null head");
        GameObject head=new GameObject("serialized head");
        if (rat) mech.head=head; else lich.head=head;
        int start=adds;
        On(head); On(head);
        actor.generic.cameraFocus=head;
        On(head); Check(adds==start+1,"repeated or aliased head");
        actor.generic.cameraFocus=null;
        GameObject replacement=new GameObject("new head");
        if (rat) mech.head=replacement; else lich.head=replacement;
        On(replacement); Check(head.owner==null && !head.dead,"old head retained or destroyed");
        head=replacement;
        CameraController second=gm.MainCameraController=new CameraController();
        On(head); first.Expect("original camera");
        second.ManualControl=true; Off("manual"); second.ManualControl=false; On(head);
        bossHostManualCamera=true; Off("host manual"); bossHostManualCamera=false; On(head);
        bossCameraLeaseApplied=true; Off("manual lease"); bossCameraLeaseApplied=false; On(head);
        clientBossIntro=true; Off("local intro"); clientBossIntro=false; On(head);
        bossFrames[1].flags=3; Off("intro"); bossFrames[1].flags=0; Off("pre-fight");
        bossFrames[1].flags=2; On(head);
        bossDeathView=new object(); Off("death view"); bossDeathView=null; On(head);
        minigameAuthority.IsActive=true; Off("minigame"); minigameAuthority.IsActive=false; On(head);
        activeZoomLeases|=4; Off("competing zoom"); activeZoomLeases&=~4; On(head);
        if (rat) {
            ratRoomCacheState.clientRatBossRoomFlags=0; Off("mech phase closed");
            ratRoomCacheState.clientRatBossRoomFlags=8; On(head);
            ratRoomCacheState.clientRatBossRoomFlags|=4; Off("destroyed phase"); ratRoomCacheState.clientRatBossRoomFlags=8; On(head);
            ratRoomCacheState.clientMechDestroyedApplied=true; Off("destroyed room"); ratRoomCacheState.clientMechDestroyedApplied=false; On(head);
            ReleaseClientMechCamera(); second.Expect("immediate mech lease release");
            activeZoomLeases=ZoomLeaseBossCombat; Off("late ordinary frame cannot revive mech");
            Check(ratMechCameraLease.TryAcquire(), "reacquire mech lease"); activeZoomLeases=ZoomLeaseRatMech; On(head);
        } else {
            foreach (int field in new int[] {10,11,24}) {
                pastSceneViewFrame.Values[field]=1; Off("pending cinematic "+field);
                pastSceneViewFrame.Values[field]=0; On(head);
            }
            pastSceneLocked=true; Off("past input lock"); pastSceneLocked=false; On(head);
            pastSceneViewFlags=PastSceneWire.ViewFlags.Ark; Off("ark"); pastSceneViewFlags=0; On(head);
            pastSceneLastViewAt=0; Off("stale past view"); pastSceneLastViewAt=Time.unscaledTime; On(head);
            duel=true; Off("duel"); duel=false; On(head);
            transition=true; Off("past transition"); transition=false; On(head);
        }
        actor.healthHaver.IsDead=true; Off("death"); actor.healthHaver.IsDead=false; On(head);
        actor.gameObject.activeInHierarchy=false; Off("inactive"); actor.gameObject.activeInHierarchy=true; On(head);
        bossFrames[1].health=0; Off("host death"); bossFrames[1].health=30; On(head);
        enemyStates[1].clientTerminal=true; Off("terminal"); enemyStates[1].clientTerminal=false; On(head);
        tombstone=true; Off("tombstone"); tombstone=false; On(head);
        bossChildrenRetirements[1]=new object(); Off("retiring"); bossChildrenRetirements.Clear(); On(head);
        RoomHandler other=new RoomHandler();
        other.area.basePosition=new IntVector2(82,32);
        gm.PrimaryPlayer.CurrentRoom=other; Off("exit room"); gm.PrimaryPlayer.CurrentRoom=room; On(head);
        actor.ParentRoom=other; Off("wrong parent"); actor.ParentRoom=null; On(head);
        gm.IsLoadingLevel=true; Off("loading"); gm.IsLoadingLevel=false; On(head);
        myFloor++; Off("changed floor"); myFloor--; On(head);
        gateOpen=false; Off("sync gate"); gateOpen=true; On(head);
        bossReceivedAt-=3.1f; Off("stale boss"); bossReceivedAt=Time.unscaledTime; On(head);
        IsClient=false; Off("host swap"); IsClient=true; On(head);
        sessionStarted=false; Off("session ended"); sessionStarted=true; On(head);
        sinceLastRx=PeerTimeout; Off("timeout"); sinceLastRx=0; On(head);
        mySlot=0; Off("reconnecting"); mySlot=1; On(head);
        GameManager.Instance=null; gm.MainCameraController=null;
        clientBossFocus.Clear(); clientBossFocus.Clear();
        second.Expect("disconnect without manager"); Check(!head.dead,"destroyed authored head");
    }

    void TestGeneric() {
        CameraController first=gm.MainCameraController;
        GameObject anchor=new GameObject("authored");
        AIActor a=Spawn(1,null);
        GenericIntroDoer intro=a.generic;
        Off("no authored point");
        intro.cameraFocus=anchor; activeZoomLeases=0; On(anchor); // Remote-only combat.
        intro.roomPositionCameraFocus=new Vector2(-1.5f,5.25f); Tick();
        GameObject p=first.Proxy(); first.Expect("both",anchor,p);
        Vector3 pos=p.transform.position;
        Check(pos.x==40.5f && pos.y==-7.75f && pos.z==0 && p.transform.parent==gm.PrimaryPlayer.CurrentRoom.hierarchyParent,
            "native world position and parent");
        int before=adds;
        intro.roomPositionCameraFocus=new Vector2(2,4);
        Tick(); Tick(); first.Expect("reused proxy",anchor,p);
        Check(adds==before && p.transform.position.x==44 && p.transform.position.y==-9,"point churn or stale position");
        CameraController second=gm.MainCameraController=new CameraController();
        Tick(); first.Expect("old camera"); Check(p.dead,"old proxy leak");
        p=second.Proxy(); second.Expect("camera swap",anchor,p);
        intro.cameraFocus=null; On(p); Check(!anchor.dead,"destroyed borrowed anchor");
        intro.roomPositionCameraFocus=Vector2.zero; Off("zero offset"); Check(p.dead,"zero proxy leak");
        intro.cameraFocus=anchor; intro.roomPositionCameraFocus=new Vector2(1,0);
        a.generic=null; gm.PrimaryPlayer.CurrentRoom.intro=intro;
        AIActor b=Spawn(2,null); b.generic=null;
        Tick(); p=second.Proxy(); second.Expect("shared room intro",anchor,p);
        a.healthHaver.IsDead=true; Tick(); second.Expect("surviving owner",anchor,p);
        b.healthHaver.IsDead=true; Off("last owner died"); Check(p.dead,"death proxy leak");
        b.healthHaver.IsDead=false; Tick(); p=second.Proxy(); second.Expect("live again",anchor,p);
        gm.MainCameraController=null; Tick(); second.Expect("camera gone"); Check(p.dead,"missing camera proxy leak");
        gm.MainCameraController=second; Tick(); p=second.Proxy(); second.Expect("restored",anchor,p);
        GameManager.Instance=null; clientBossFocus.Clear(); second.Expect("disconnect"); Check(p.dead,"disconnect leak");
    }

    void TestExcluded() {
        CameraController camera=gm.MainCameraController;
        int id=0, before=adds;
        foreach (object owner in new object[] { new DraGunController(),new DraGunIntroDoer(),
                                               new AdvancedDraGunIntroDoer(),new AgunimIntroDoer() }) {
            AIActor actor=Spawn(++id,owner);
            actor.generic.cameraFocus=camera.foreign;
            actor.generic.roomPositionCameraFocus=new Vector2(7,3);
        }
        Off("dedicated Dragun and Agunim owners"); Check(adds==before,"duplicated special camera owner");
    }

    static BossFrame Intro(float position) {
        return new BossFrame { id=1,flags=25,camera=new Vector2(position,0),spriteOffset=new Vector2(0,position),
            introPosition=new Vector3(position,0,0),introHeight=position,zoomCurrent=1+position/10 };
    }
    static void TestIntro() {
        var motion=new BossIntroMotion();var second=new BossIntroMotion();
        motion.Sample(Intro(1),0);second.Sample(Intro(7),0);
        var frame=Intro(3);motion.Sample(frame,.1f);
        for(int tick=1;tick<=15;tick++) {
            float previous=motion.camera.x;
            if(tick==7)frame=Intro(3);
            motion.Sample(frame,.1f+tick/144f);
            Check(motion.camera.x>previous && motion.camera.x-previous<.14f && motion.camera.x<=3,"144Hz continuous pan");
            Check(motion.sprite.x==motion.camera.x && motion.offset.y==motion.sprite.x && motion.height==motion.sprite.x
                && Math.Abs(motion.zoom-1-motion.camera.x/10)<.0001f,"synchronized sprite and zoom");
        }
        Check(motion.camera.x==3 && second.camera.x==7 && frame.camera.x==3,"no overshoot or cross-boss mutation");
        for(int boundary=0;boundary<7;boundary++) {
            motion=new BossIntroMotion();motion.Sample(Intro(2),1);frame=Intro(3);
            if(boundary==0)frame.phase++;
            if(boundary==1)frame.room=new IntVector2(2,3);
            if(boundary==2)frame.hostManualCamera=true;
            if(boundary==3)frame=Intro(8);
            if(boundary==4)frame.id++;
            motion.Sample(frame,boundary==5?1.4f:boundary==6?.9f:1.1f);
            Check(motion.camera.x==frame.camera.x && motion.sprite.x==frame.introPosition.x,"intro cut "+boundary);
        }
        frame=Intro(4);frame.flags|=BossIntroFlagDummySource;motion.Sample(frame,1f);
        Check(motion.sprite.x==4 && motion.camera.x==3,"source switch snaps sprite only");
    }
    public static void Run() {
        TestIntro();
        new BossCameraFocusRegression().TestHead(false);
        new BossCameraFocusRegression().TestHead(true);
        new BossCameraFocusRegression().TestGeneric();
        new BossCameraFocusRegression().TestExcluded();
        Check(adds==removes && created>0 && created==destroyed,"unbalanced focus ownership");
        Console.WriteLine("PASS boss camera focus: Megalich/PastScene, Metal Gear Rat/RatMech, generic anchors, exclusions, swaps and teardown; adds={0} removes={1} proxies={2} destroyed={3}",
            adds,removes,created,destroyed);
    }
'@
$source = @($fixture, ($members -join "`n"), '}}') -join "`n"
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.BossCameraFocusRegression]::Run()
