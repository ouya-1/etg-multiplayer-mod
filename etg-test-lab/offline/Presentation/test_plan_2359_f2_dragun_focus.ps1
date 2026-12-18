#requires -Version 7
# #2359 F2. No game, build tree or external compiler: run the actual C# 5
# packet assembler, child map/replay, combat lease and cleanup against fakes.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Read-Source([string]$file) {
    $path = Join-Path $root 'src'
    $hits = @(Get-ChildItem $path -Recurse -File -Filter $file)
    if ($hits.Count -ne 1) { throw "Missing or ambiguous $file" }
    $path = $hits[0].DirectoryName
    foreach ($item in $path, (Join-Path $path $file)) {
        if ((Get-Item -Force -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing linked input: $item"
        }
    }
    [IO.File]::ReadAllText((Join-Path $path $file))
}
function Get-Members([string]$source, [string[]]$names) {
    foreach ($name in $names) {
        # Both production partials close these members at exactly eight spaces.
        $pattern = '(?ms)^        private (?:sealed class |(?:static )?\w+ )' + $name +
                   '(?:\([^{]*?\))?\s*\{.*?^        \}'
        $hits = [regex]::Matches($source, $pattern)
        if ($hits.Count -ne 1) { throw "Missing or ambiguous production member: $name" }
        $hits[0].Value
    }
}
$boss = (Read-Source 'EtgMultiplayerBosses.cs').Replace('bossesState.','') # Project to flat fixture fields
$child = Read-Source 'EtgMultiplayerBossChildren.cs'
$wire = Read-Source 'EtgMultiplayerBossChildrenWire.cs'
$lease = Read-Source 'EtgMultiplayerBossRoomViewLeaseCore.cs'
$crawlType = [regex]::Matches((Read-Source 'EtgMultiplayerMeduziCrawl.cs'), '(?ms)^    internal static class MeduziCrawl\b.*?^    \}')
if ($crawlType.Count -ne 1) { throw 'Missing or ambiguous MeduziCrawl helper' }
$members = @(
    # Nest the production helper beside the private fake Unity types; do not replace its method.
    $crawlType[0].Value.Replace('internal static class MeduziCrawl', 'private static class MeduziCrawl')
    Get-Members $boss @('BossFrame', 'CanFocusDragunHead', 'UpdateDragunHeadFocus', 'ClearDragunHeadFocus',
        'TickBossCombatViewLease', 'ReleaseBossCombatViewLease', 'ClearBossCameraLeaseOnDisconnect')
    Get-Members $child @('BossChildView', 'BossChildren', 'BossChildrenFrame', 'BossChildrenRetirement',
        'AddBossChildCollection', 'GetBossChildren', 'TryGetBossChildrenActor', 'HandleBossChildren',
        'ReplayDragunHeadFocus', 'TickBossChildren', 'PruneBossChildren', 'RetainBossChildrenForDeath',
        'DropBossChildren', 'ClearBossChildren')
)
$fixture = @'
namespace EtgMultiplayer {
using System.Collections.Generic;
using IntVector2 = System.Int32;
static class WireProtocol {
    public const uint Magic = 123;
    public const int MaxInnerPayload = 1200;
}
public sealed class DragunFocusRegression {
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    struct Vector3 {
        public float x,y,z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x==b.x && a.y==b.y && a.z==b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a==b); }
        public override bool Equals(object other) { return other is Vector3 && this==(Vector3)other; }
        public override int GetHashCode() { return x.GetHashCode(); }
    }
    class Transform {
        public Vector3 position, localScale, localPosition;
        public Quaternion rotation;
        public Transform roar;
        public Transform Find(string name) { return name=="RoarDummy" ? roar : null; }
    }
    class GameObject {
        public bool activeInHierarchy=true, attached, destroyed;
        public Transform transform = new Transform();
        public GameObject(string name) {}
        public int GetInstanceID() { return 42; }
    }
    static class UnityEngine {
        public static class Object {
            public static void Destroy(object obj) {
                GameObject go=obj as GameObject;
                if (go==null) return;
                Check(!go.attached && !go.destroyed, "destroyed while attached or destroyed twice");
                go.destroyed=true;
            }
        }
    }
    class CameraController {
        public bool ManualControl, LockToRoom, PreventFuseBombAimOffset;
        public Vector3 OverridePosition;
        public int adds, removes;
        readonly GameObject other = new GameObject("other owner's point");
        readonly List<GameObject> points = new List<GameObject>();
        public CameraController() { points.Add(other); }
        public void SetManualControl(bool manual, bool lerp) { ManualControl=manual; }
        public void StartTrackingPlayer() {}
        public void AddFocusPoint(GameObject go) {
            Check(!go.attached && !go.destroyed && points.Count==1, "double registration");
            go.attached=true; points.Add(go); adds++;
        }
        public void RemoveFocusPoint(GameObject go) {
            Check(go!=other && !go.destroyed && go.attached && points.Remove(go), "wrong camera, point or removal order");
            go.attached=false; removes++;
        }
        public void Expect(GameObject focus, string label) {
            int count = focus==null ? 0 : 1;
            Check(points.Contains(other) && points.Count==1+count && adds-removes==count, label+": balance");
            if (focus!=null) Check(points.Contains(focus) && !focus.destroyed, label+": not registered");
        }
    }
    class Area { public int basePosition=77; }
    class RoomHandler { public Area area = new Area(); }
    class Player { public RoomHandler CurrentRoom = new RoomHandler(); }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance!=null; } }
        public static bool IsBossIntro, IsReturningToBreach;
        public bool IsLoadingLevel, IsPaused;
        public Player PrimaryPlayer = new Player();
        public CameraController MainCameraController = new CameraController();
    }
    static class Time { public static float unscaledTime=10f; }
    static class BraveTime { public static float ScaledTimeSinceStartup; }
    static class Mathf { public static float Abs(float f) { return Math.Abs(f); } }
    class DraGunController { public DraGunHeadController head; }
    class DraGunHeadController { public Transform transform; }
    class AdvancedDraGunDeathController {}
    class DragunCracktonMap { public Texture[] crackSprites; }
    class Health { public bool IsDead; }
    class AIActor {
        public string EnemyGuid;
        public GameObject gameObject = new GameObject("actor"), ShadowObject;
        public Transform transform { get { return gameObject.transform; } }
        public tk2dBaseSprite sprite;
        public tk2dBaseSprite[] sources;
        public DraGunController controller = new DraGunController();
        public AdvancedDraGunDeathController advanced;
        public Color CurrentOverrideColor;
        public RoomHandler ParentRoom;
        public Health healthHaver = new Health();
        public T GetComponent<T>() where T:class { return (controller as T) ?? (advanced as T); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; }
    }
    class EnemyState { public AIActor actor; public bool clientTerminal; }
    struct Vector2 { public static Vector2 zero; }
    class SpeculativeRigidbody { public Vector2 Velocity; public bool CollideWithOthers, CollideWithTileMap, enabled; }
    class BossPresentationLifetime {
        public bool IsReplica, Ended;
        public BossPresentationLifetime(bool replica, float now, float scaled) { IsReplica=replica; }
        public bool Finished(float now, float scaled) { return false; }
        public void ObserveSource(float now, float scaled, bool alive) {}
        public bool AcceptFrame(float now, float scaled, bool alive) { return true; }
    }
    enum RetiringVisualReason { ClipDone, Timeout }
    class Visuals {
        public bool Begin(int token, float now) { return true; }
        public void Dispose(int token, RetiringVisualReason why, float now) {}
    }
    Visuals retiringVisuals = new Visuals();

    // Sprite-only collaborators: no game logic or native animations.
    struct Color {}
    struct Color32 {
        public Color32(byte r, byte g, byte b, byte a) {}
        public static implicit operator Color(Color32 c) { return new Color(); }
    }
    struct Quaternion { public static Quaternion Euler(float x,float y,float z) { return new Quaternion(); } }
    struct BossChildSample {}
    class Texture {}
    class Material {
        public bool hasReflection, failSetFloat;
        public float reflection;
        public static int copies;
        public Material() {}
        public Material(Material source) {
            hasReflection=source.hasReflection; reflection=source.reflection; failSetFloat=source.failSetFloat; copies++;
        }
        public void SetFloat(string key, float value) {
            Check(HasProperty(key),"wrong material property");
            if (failSetFloat) throw new InvalidOperationException("fixture SetFloat");
            reflection=value;
        }
        public void SetColor(string key, Color value) {}
        public Color GetColor(string key) { return new Color(); }
        public bool HasProperty(string key) { return hasReflection && key=="_ReflectionYOffset"; }
        public Texture GetTexture(string key) { return null; }
    }
    class Renderer { public bool enabled; public Material material, sharedMaterial; }
    class tk2dSpriteCollectionData { public string name="collection"; public int[] spriteDefinitions=new int[2]; }
    class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
    class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
    class Library { public tk2dSpriteAnimationClip[] clips; }
    class tk2dSpriteAnimator { public Library Library; }
    class tk2dBaseSprite {
        public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE }
        public SpriteMaterialOverrideMode OverrideMaterialMode;
        public string path;
        public GameObject gameObject=new GameObject("sprite");
        public Transform transform { get { return gameObject.transform; } }
        public Renderer renderer=new Renderer();
        public tk2dSpriteCollectionData Collection=new tk2dSpriteCollectionData();
        public bool IsOutlineSprite, ignoresTiltworldDepth;
        public T GetComponent<T>() where T:class { return null; }
        public T[] GetComponents<T>() { return new T[]{(T)(object)this}; }
    }
    class tk2dSprite : tk2dBaseSprite {
        public bool usesOverrideMaterial, FlipX, FlipY, IsPerpendicular;
        public float HeightOffGround;
        public Color32 color;
        public void SetSprite(tk2dSpriteCollectionData collection, int index) {}
        public void UpdateZDepthAttached(float z, float y, bool perpendicular) {}
    }
    class SpriteOutlineManager {
        public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite source) { return null; }
        public static void AddOutlineToSprite(tk2dSprite sprite, Color color, float z) {}
    }
    class ReplaySpriteMesh { public void Apply(tk2dSprite sprite, bool perpendicular) {} }
    const string BeholsterChildPathRoot = "beholster/";
    tk2dBaseSprite[] BossChildSources(AIActor actor) { return actor.sources; }
    string BossChildSourcePath(tk2dBaseSprite source, AIActor actor) { return source.path; }
    bool HasMirroredBossChildren(AIActor actor) { return true; }
    bool HasStreamedBossDeath(AIActor actor) { return true; }
    void AddBossCrackTexture(BossChildren c, Texture t) {}
    tk2dSprite CreateRocketSprite(tk2dBaseSprite source, string name) { return new tk2dSprite(); }
    void SetBossChildOutlineVisibility(BossChildView part, bool shown) {}
    bool ResolveBossChildMaterial(BossChildren c, BossChildView v, byte[] p, int at, out Texture t) { t=null; return true; }
    void ApplyBossChildMaterial(BossChildView v, Texture t, byte[] p, int at) {}
    void ApplyBossChildOverrideColor(BossChildView v, byte[] p, int at) {}
    void ApplyBossChildJammedMaterial(AIActor a, BossChildView v) {}
    static void TestMeduziCrawl() {
        const string path="$etgm-meduzi/crawl/";
        tk2dBaseSprite source=new tk2dBaseSprite();
        tk2dSprite sprite=new tk2dSprite();
        Material owned=null, authored=new Material { hasReflection=true, reflection=2f };
        int copies=Material.copies;
        source.renderer.sharedMaterial=authored;
        MeduziCrawl.ApplyMaterial("Head",sprite,source,ref owned);
        MeduziCrawl.ApplyMaterial(path,null,source,ref owned);
        MeduziCrawl.ApplyMaterial(path,sprite,null,ref owned);
        source.renderer=null;
        MeduziCrawl.ApplyMaterial(path,sprite,source,ref owned);
        source.renderer=new Renderer();
        MeduziCrawl.ApplyMaterial(path,sprite,source,ref owned);
        source.renderer.sharedMaterial=new Material();
        MeduziCrawl.ApplyMaterial(path,sprite,source,ref owned);
        Check(owned==null && sprite.renderer.sharedMaterial==null && Material.copies==copies
            && sprite.OverrideMaterialMode==tk2dBaseSprite.SpriteMaterialOverrideMode.NONE,"invalid crawl mutated view");
        source.renderer.sharedMaterial=authored;
        MeduziCrawl.ApplyMaterial(path,sprite,source,ref owned);
        Check(owned!=null && owned!=authored && owned.reflection==1000f && authored.reflection==2f
            && sprite.renderer.sharedMaterial==owned && Material.copies==copies+1
            && sprite.OverrideMaterialMode==tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE,"crawl clone/bind");
        Material first=owned;
        sprite.renderer.sharedMaterial=null;
        source.renderer.sharedMaterial=null;
        MeduziCrawl.ApplyMaterial(path,sprite,source,ref owned);
        Check(owned==first && sprite.renderer.sharedMaterial==first && Material.copies==copies+1,"crawl warm rebind");
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++) MeduziCrawl.ApplyMaterial(path,sprite,source,ref owned);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(owned==first && Material.copies==copies+1 && bytes==0,"crawl warm allocation");

        source.renderer.sharedMaterial=authored; authored.failSetFloat=true;
        tk2dSprite other=new tk2dSprite();
        Material otherOwned=null;
        bool threw=false;
        try { MeduziCrawl.ApplyMaterial(path,other,source,ref otherOwned); }
        catch(InvalidOperationException e) { if (e.Message!="fixture SetFloat") throw; threw=true; }
        Check(threw && otherOwned!=null && otherOwned!=first && otherOwned!=authored && Material.copies==copies+2
            && otherOwned.reflection==2f && other.renderer.sharedMaterial==null
            && other.OverrideMaterialMode==tk2dBaseSprite.SpriteMaterialOverrideMode.NONE,"lost ownership on SetFloat failure");
        MeduziCrawl.ApplyMaterial(path,other,source,ref otherOwned);
        Check(other.renderer.sharedMaterial==otherOwned && Material.copies==copies+2,"retry cloned or initialized twice");
        Console.WriteLine("PASS MeduziCrawl: guards, isolated clones, exception order, warm rebind; 8192 calls, {0} B",bytes);
    }
    void ApplyEnemyFlashToBossChild(int id, AIActor actor, BossChildView v) {}
    void LogBoth(string s) {}

    class Minigame { public bool IsActive; }
    Minigame minigameAuthority = new Minigame();
    GameManager gm = GameManager.Instance;
    bool sessionStarted=true, IsClient=true, gateOpen=true, parallel, tombstone;
    readonly BossRoomViewLeaseCore bossRoomViewLease = new BossRoomViewLeaseCore();
    bool bossCombatViewLeaseApplied { get { return bossRoomViewLease.CombatViewApplied; } }
    bool clientBossIntro, pastSceneActive, clientMechCameraApplied;
    bool bossHostLockToRoom=true, bossHostManualCamera, bossCameraLeaseApplied, bossHostPitTilesBlocked;
    bool bossCombatViewSavedLockToRoom, bossCombatViewAppliedLockToRoom;
    bool bossCombatViewSavedFuseBomb, bossCombatViewAppliedFuseBomb, bossCameraLeaseSavedManual;
    Vector3 bossCameraLeaseAppliedPosition, bossCameraLeaseSavedPosition;
    float bossReceivedAt, bossCombatViewAppliedZoom, bossCombatViewSavedZoom;
    object bossDeathView;
    RoomHandler bossPitTilesAppliedRoom;
    int activeZoomLeases, bossChildrenRejectedLogs;
    uint bossChildrenSequence;
    const int ZoomLeaseBossCombat=2;
    const byte ProtocolRevision=1;
    Dictionary<int, BossFrame> bossFrames = new Dictionary<int, BossFrame>();
    Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
    Dictionary<int, BossChildrenFrame> bossChildrenFrames = new Dictionary<int, BossChildrenFrame>();
    Dictionary<int, BossChildrenRetirement> bossChildrenRetirements = new Dictionary<int, BossChildrenRetirement>();
    Dictionary<tk2dSpriteCollectionData, uint> bossChildCollectionKeys = new Dictionary<tk2dSpriteCollectionData, uint>();
    List<int> bossChildrenExpired = new List<int>();
    bool IsEnemyTombstoned(int id) { return tombstone; }
    bool CanCreateEnemyDummies() { return gateOpen; }
    bool IsParallelPunchoutActive() { return parallel; }
    void ApplyBossRoomPitTiles(RoomHandler room, bool blocked) {}
    float LocalZoomBaselineTarget() { return 1f; }
    void AcquireZoomLease(int bit, CameraController c) { activeZoomLeases |= bit; }
    void ReleaseZoomLease(int bit, CameraController c, bool immediate, bool yielded) { activeZoomLeases &= ~bit; }
    float ApplyZoomLeaseRelative(int bit, CameraController c, float target, float current, bool apply, bool immediate) {
        AcquireZoomLease(bit,c); return target;
    }

    readonly Vector3 frozen = new Vector3(-8,-7,-6);
    AIActor Spawn(int id, bool advanced) {
        AIActor a = new AIActor();
        a.transform.position = new Vector3(10,20,30);
        a.sources = new tk2dBaseSprite[] {
            new tk2dBaseSprite { path="Head" }, new tk2dBaseSprite { path="unrelated-name" },
            new tk2dBaseSprite { path="RoarDummy" }
        };
        a.controller.head = new DraGunHeadController { transform=a.sources[1].transform };
        a.controller.head.transform.position = frozen;
        a.transform.roar = a.sources[2].transform;
        if (advanced) a.advanced = new AdvancedDraGunDeathController();
        enemyStates[id] = new EnemyState { actor=a };
        bossFrames[id] = new BossFrame { id=id, room=77, flags=2, health=50, zoomTarget=.75f };
        bossReceivedAt = Time.unscaledTime;
        return a;
    }
    uint seq;
    void Send(int id, bool shown, float x, float y, float z, bool missing=false, bool badMap=false) {
        tk2dBaseSprite[] parts = enemyStates[id].actor.sources;
        byte[] p = new byte[BossChildrenWire.HeaderSize + BossChildrenWire.RecordSize*parts.Length];
        BitConverter.GetBytes(WireProtocol.Magic).CopyTo(p,0);
        p[4]=BossChildrenWire.MsgBossChildren; p[5]=p[6]=(byte)parts.Length; p[7]=ProtocolRevision;
        BitConverter.GetBytes(++seq).CopyTo(p,8); BitConverter.GetBytes((ushort)id).CopyTo(p,12); p[15]=1;
        for (int i=0;i<parts.Length;i++) {
            int at = BossChildrenWire.HeaderSize + i*BossChildrenWire.RecordSize;
            string path = badMap && i==2 ? "unknown" : parts[i].path;
            BitConverter.GetBytes(BossChildrenWire.Key(path+"#0")).CopyTo(p,at);
            if (i==1 && missing) continue; // missing source: key only
            BitConverter.GetBytes(BossChildrenWire.Key(parts[i].Collection.name)).CopyTo(p,at+4);
            p[at+10]=(byte)((i!=1 || shown) ? 1 : 0);
            BitConverter.GetBytes(i==1 ? x : 100f).CopyTo(p,at+12);
            BitConverter.GetBytes(i==1 ? y : 200f).CopyTo(p,at+16);
            BitConverter.GetBytes(i==1 ? z : 300f).CopyTo(p,at+20);
        }
        Check(BossChildrenWire.Valid(p,ProtocolRevision), "bad synthetic packet");
        HandleBossChildren(p);
    }
    void Tick() { TickBossCombatViewLease(gm); TickBossChildren(); }
    GameObject On(int id, Vector3 expected) {
        Tick();
        GameObject point=dragunClientHeadFocus;
        Check(point!=null && dragunClientHeadId==id && point.transform.position==expected, "wrong mirrored XYZ");
        gm.MainCameraController.Expect(point,"active");
        AIActor actor=enemyStates[id].actor;
        Check(point.transform!=actor.controller.head.transform && actor.controller.head.transform.position==frozen,
            "moved or registered frozen head");
        return point;
    }
    void Off(CameraController owner, string label) {
        Check(dragunClientHeadFocus==null && dragunClientHeadCamera==null, label+": stale proxy");
        owner.Expect(null,label);
    }
    void Yield(CameraController camera, string label) {
        GameObject before=dragunClientHeadFocus;
        Check(before!=null, label+": missing precondition");
        Tick(); Off(camera,label);
        Check(before.destroyed,label+": proxy leak");
    }
    public static void Run() { TestMeduziCrawl(); new DragunFocusRegression().Test(); }
    void Test() {
        CameraController first=gm.MainCameraController;
        AIActor decoy=Spawn(8,true); decoy.controller.head=null;
        Send(8,true,1,2,3); Tick(); Off(first,"name and roar dummy are not a head");
        DropBossChildren(8,true); bossFrames.Remove(8);
        AIActor normal=Spawn(11,false);
        Tick(); Off(first,"no child sample");
        Send(11,true,1,2,3);
        GameObject point=On(11,new Vector3(11,22,33));
        normal.transform.position=new Vector3(12,21,30);
        Send(11,true,2,5,-1);
        Check(point==On(11,new Vector3(14,26,29)), "replaced instead of moved");
        Send(11,false,4,6,8);
        Check(point==On(11,new Vector3(16,27,38)) && first.adds==1, "hidden heart pose");
        Check(!bossChildren[11].dragunHead.sprite.renderer.enabled, "expected hidden mirror");
        bossHostManualCamera=true; Yield(first,"gold camera");
        bossHostManualCamera=false;
        bossFrames.Remove(11); // Old child stream still replaying.
        AIActor gold=Spawn(22,true);
        bossFrames[22].flags=3;
        Send(22,false,5,6,7);
        Tick(); Off(first,"gold intro");
        bossFrames[22].flags=2;
        clientBossIntro=true; Tick(); Off(first,"local intro");
        clientBossIntro=false;
        Vector3 expected=new Vector3(15,26,37);
        GameObject advanced=On(22,expected);
        Check(advanced!=point && bossChildren[22].dragunHead.sprite==null,"hidden first Advanced sample");
        Check(gold.controller.head.transform.position==frozen && first.adds==2,"gold rebind");
        DropBossChildren(11,true); first.Expect(advanced,"retiring previous id");

        CameraController second=new CameraController();
        gm.MainCameraController=second;
        On(22,expected); first.Expect(null,"camera replacement");
        Check(advanced.destroyed,"old camera proxy survived");
        second.ManualControl=true; Yield(second,"local manual"); second.ManualControl=false;
        On(22,expected); bossCameraLeaseApplied=true; Yield(second,"manual lease"); bossCameraLeaseApplied=false;
        On(22,expected); bossDeathView=new object(); Yield(second,"death camera"); bossDeathView=null;
        On(22,expected); minigameAuthority.IsActive=true; Yield(second,"minigame"); minigameAuthority.IsActive=false;
        On(22,expected); activeZoomLeases|=4; Yield(second,"other zoom"); activeZoomLeases&=~4;
        On(22,expected); gateOpen=false; Yield(second,"closed sync gate"); gateOpen=true;
        On(22,expected); gm.IsPaused=true; Yield(second,"paused"); gm.IsPaused=false;
        On(22,expected); IsClient=false; Yield(second,"lost client role"); IsClient=true;
        On(22,expected); bossHostLockToRoom=false; bossFrames[22].zoomTarget=1f;
        Yield(second,"combat lease ended"); bossHostLockToRoom=true; bossFrames[22].zoomTarget=.75f;
        On(22,expected); gm.PrimaryPlayer.CurrentRoom.area.basePosition=99; Yield(second,"room change");
        gm.PrimaryPlayer.CurrentRoom.area.basePosition=77;
        On(22,expected); gm.IsLoadingLevel=true; Yield(second,"floor change"); gm.IsLoadingLevel=false;
        On(22,expected); gm.MainCameraController=null; Yield(second,"missing camera"); gm.MainCameraController=second;
        On(22,expected); Time.unscaledTime+=3.1f; bossReceivedAt=Time.unscaledTime; Yield(second,"stale pose");
        Send(22,true,5,6,7); On(22,expected); Time.unscaledTime+=3.1f;
        Send(22,true,5,6,7); Yield(second,"stale boss"); bossReceivedAt=Time.unscaledTime;
        On(22,expected); Send(22,false,0,0,0,true); Yield(second,"missing sample");
        Send(22,true,5,6,7); On(22,expected); Send(22,true,1,2,3,false,true); Yield(second,"invalid sibling");
        Send(22,true,5,6,7); On(22,expected); bossChildrenFrames.Remove(22); Yield(second,"dropped frame");
        Send(22,true,5,6,7); On(22,expected); gold=Spawn(22,true); Yield(second,"same-id replacement");
        Send(22,true,5,6,7); On(22,expected); gold.healthHaver.IsDead=true; Yield(second,"death");
        gold.healthHaver.IsDead=false;
        On(22,expected); enemyStates[22].clientTerminal=true; Yield(second,"terminal"); enemyStates[22].clientTerminal=false;
        On(22,expected); Check(RetainBossChildrenForDeath(22,gold,true),"retirement setup");
        Off(second,"immediate retirement"); Tick(); Off(second,"retained actor");
        DropBossChildren(22,true);
        Spawn(33,false); Send(33,true,5,6,7); On(33,expected); DropBossChildren(33,true); Off(second,"drop");
        Send(33,true,5,6,7); On(33,expected); ClearBossChildren(); Off(second,"floor reset");
        Send(33,true,5,6,7); On(33,expected);
        gm.MainCameraController=first; GameManager.Instance=null;
        ClearBossCameraLeaseOnDisconnect(); ClearBossCameraLeaseOnDisconnect();
        Off(second,"disconnect"); first.Expect(null,"unrelated camera");
        Console.WriteLine("PASS #2359 F2: Dragun / Advanced Dragun, hidden poses, swap, ownership, stale frames and teardown; adds={0} removes={1}",
            first.adds+second.adds,first.removes+second.removes);
    }
'@
$fields = [regex]::Matches($boss, '(?m)^        private \w+ dragunClientHead(?:Focus|Camera|Id)[^;]*;')
if ($fields.Count -ne 3) { throw 'Missing production focus fields' }
$leaseDoubles = 'struct IntVector2 { public static IntVector2 Zero; } class Minimap { public bool TemporarilyPreventMinimap; public void ToggleMinimap(bool on) {} }'
$source = @($wire, $leaseDoubles, $lease.Substring($lease.IndexOf('namespace EtgMultiplayer')), $fixture, ($fields.Value -join "`n"), ($members -join "`n"), '}}') -join "`n"
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.DragunFocusRegression]::Run()
