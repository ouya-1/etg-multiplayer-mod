#requires -Version 7
# Exercise the entire visual controller and its real capture adapters in memory.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
function Src($rel){[IO.File]::ReadAllText((Join-Path $root "src/$rel"))}
$core=Src 'Presentation/EtgMultiplayerEnemyExplosionVisuals.cs'
$cap=Src 'Gameplay/ItemsAndOther/Environment/EtgMultiplayerNativeExplosionCapture.cs'
if ($core -match '\bpartial\s+class\s+EtgMultiplayerPlugin' -or $core -notmatch '\binternal sealed class EnemyExplosionVisuals\b') { throw 'Visual ownership' }
$wire=Src 'Networking/EtgMultiplayerEnemyExplosionWire.cs'
$life=Src 'Gameplay/ItemsAndOther/Environment/EtgMultiplayerNativeExplosionLifetimeCore.cs'
$utils=New-TestInputIndex -SourceFiles @((Join-Path $root 'src/Runtime/EtgMultiplayerWorkScheduler.cs'),(Join-Path $root 'src/Networking/EtgMultiplayerProtocol.cs'))
$q=(Get-TestMember -Index $utils -Id 'T:EtgMultiplayer.PendingCreationQueue`2').Source
$magic=(Get-TestMember -Index $utils -Id 'F:EtgMultiplayer.WireProtocol.Magic').Source
$rev=(Get-TestMember -Index $utils -Id 'F:EtgMultiplayer.WireProtocol.Revision').Source
$fixture=@'
namespace UnityEngine {
public class Object {
    public static void Destroy(GameObject g,float delay=0) { g.dead=true; }
    public static GameObject Instantiate(GameObject p,Vector3 v,Quaternion q,Transform parent){ return new GameObject("clone"); }
}
public class MonoBehaviour:Object { public GameObject gameObject; public Transform transform; }
public class GameObject:Object {
    public string name; public bool dead,active; public Transform transform=new Transform();
    public int id=1, scans; public MonoBehaviour[] parts=new MonoBehaviour[0]; public bool body;
    public GameObject(string n){name=n; transform.gameObject=this;} public int GetInstanceID(){return id;}
    public T[] GetComponentsInChildren<T>(bool inactive=false) {
        scans++; if(typeof(T)==typeof(MonoBehaviour))return (T[])(object)parts;
        if(typeof(T)==typeof(Transform))return (T[])(object)new Transform[]{transform};
        return new T[0];
    }
    public T GetComponentInChildren<T>(bool incl=false) where T:class {
        if(body && typeof(T)==typeof(SpeculativeRigidbody))return (T)(object)new SpeculativeRigidbody();
        return null;
    }
    public void SetActive(bool value){active=value;} public void SetLayerRecursively(int layer){}
}
public class Transform { public GameObject gameObject; public Vector3 position,localScale; public Transform Find(string n){return null;} }
public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;} }
public struct Vector2 { public float x,y;public Vector2(float a,float b){x=a;y=b;}public static Vector2 zero;
    public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x&&a.y==b.y;} public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);}
    public override bool Equals(object o){return o is Vector2 && this==(Vector2)o;} public override int GetHashCode(){return x.GetHashCode()^y.GetHashCode();} }
public struct Quaternion { public static Quaternion Euler(float a,float b,float c){return new Quaternion();} }
public static class LayerMask {public static int NameToLayer(string n){return 0;}}
public static class Mathf {public static float Clamp(float x,float lo,float hi){return Math.Max(lo,Math.Min(x,hi));}public static float Max(float a,float b){return Math.Max(a,b);}}
public class Collider {public bool enabled;} public class Collider2D {public bool enabled;}
public static class Time {public static int frameCount; public static float unscaledTime;}
}
namespace Dungeonator { public class RoomHandler {public Area area=new Area();} public class Area {public Vector3 basePosition;} }
public class PlayerController {public Dungeonator.RoomHandler CurrentRoom=new Dungeonator.RoomHandler();}
public class GameManager {public static bool HasInstance=true; public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer=new PlayerController(); public Dungeon Dungeon=new Dungeon();}
public class Dungeon {public Dungeon sharedSettingsPrefab {get{return this;}} public ExplosionData DefaultExplosionData;}
public class AIActor {public ExplodeOnDeath[] sources;public T GetComponent<T>() where T:class{return null;} public T[] GetComponentsInChildren<T>(bool inactive){return (T[])(object)sources;}}
public class ExplodeOnDeath {public ExplosionData LinearChainExplosionData,explosionData;public GameObject ChainTargetSprite;}
public class ExplosionData {public bool playDefaultSFX; public GameObject effect;}
public class MetalGearRatDeathController {public List<GameObject> explosionVfx;}
public static class BraveTime {public static float ScaledTimeSinceStartup;}
public static class AkSoundEngine {public static int calls; public static uint PostEvent(string n,GameObject g){calls++;return 1;}}
public class tk2dBaseSprite:MonoBehaviour {public float HeightOffGround; public bool automaticallyManagesDepth; public void UpdateZDepth(){}}
public class Clip {public float fps;public int[] frames;}
public class tk2dSpriteAnimator:MonoBehaviour {public Clip DefaultClip;public void Play(Clip c,float t,float f,bool r){}}
public class tk2dSpriteAnimation:MonoBehaviour {} public class tk2dSpriteCollectionData:MonoBehaviour {}
public class ExplosionDebrisLauncher:MonoBehaviour {public bool LaunchOnActorDeath,LaunchOnActorPreDeath,LaunchOnAnimationEvent;public DebrisObject[] debrisSources; public void Launch(){} public void Launch(Vector2 v){}}
public class DebrisObject:MonoBehaviour {public bool collisionStopsBullets;public GameObject optionalBounceVFX;}
public class SpeculativeRigidbody {}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    private bool IsClient,hosting,sessionStarted,verboseLogs;
    private long explosionObserved,explosionWarningsObserved,explosionObservationErrors;
    private readonly NativeExplosionLifetimeCore nativeExplosionLifetime=new NativeExplosionLifetimeCore();
    private readonly List<byte[]> sent=new List<byte[]>();
    private bool CanCreateEnemyDummies(){return true;} private void LogBoth(string s){} private bool BroadcastWorldPacket(byte[] b){sent.Add(b);return true;}
    private static AIActor actor;private static AIActor ResolveEnemyResourcePrefab(string s){return actor;}
    static int checks;static void Check(bool v,string n){if(!v)throw new Exception(n);checks++;}
    public static int Verify(){
        var p=new EtgMultiplayerPlugin(); var other=new EtgMultiplayerPlugin();
        var fx=new GameObject("safe");var bad=new GameObject("bad"){body=true};
        Check(ExplosionVisualPrefabSafe(fx,0)&&!ExplosionVisualPrefabSafe(null,0)&&!ExplosionVisualPrefabSafe(fx,4),"depth/null");
        Check(!ExplosionVisualPrefabSafe(bad,0),"rigidbody");
        bad.body=false;bad.parts=new MonoBehaviour[]{new ExplosionDebrisLauncher{LaunchOnActorDeath=true}};
        Check(!ExplosionVisualPrefabSafe(bad,0),"autonomous");
        bad.parts=new MonoBehaviour[]{new DebrisObject{collisionStopsBullets=true}};
        Check(!ExplosionVisualPrefabSafe(bad,0),"gameplay debris");
        var data=new ExplosionData{effect=fx,playDefaultSFX=true};
        actor=new AIActor{sources=new[]{new ExplodeOnDeath{explosionData=data}}};
        uint now=unchecked((uint)Environment.TickCount);
        var f=new EnemyExplosionWire.Frame{Enemy=Guid.NewGuid(),Sequence=1,Kind=EnemyExplosionWire.Blast,CreatedMs=now,SentMs=now};
        p.QueueEnemyExplosionVisual(f);Check(p.sent.Count==0,"offline");
        p.hosting=p.sessionStarted=true;p.QueueEnemyExplosionVisual(f);
        Check(p.sent.Count==1&&p.sent[0].Length==100&&p.sent[0][4]==0xB5&&p.sent[0][7]==255&&p.explosionState.explosionSends.Count==1,"host");
        other.IsClient=other.sessionStarted=true;
        other.HandleEnemyExplosionVisual(p.sent[0]);other.HandleEnemyExplosionVisual(p.sent[0]);Check(other.explosionState.pendingExplosionVisuals.Count==1,"dedup");
        other.TickEnemyExplosionVisuals();
        Check(other.explosionState.explosionRendered==1&&other.explosionViews.Count==1&&AkSoundEngine.calls==1,"play");
        int scans=fx.scans; f.Sequence++;other.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(f,255));other.TickEnemyExplosionVisuals();
        Check(fx.scans==scans&&other.explosionViews.Count==2&&AkSoundEngine.calls==2,"safety cache hit");
        data.effect=bad;f.Sequence++;other.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(f,255));other.TickEnemyExplosionVisuals();
        Check(other.explosionState.explosionResourceMissing==1&&other.explosionViews.Count==2,"same-id unsafe replacement");
        f.Sequence++;f.Kind=EnemyExplosionWire.End;f.Target=1;other.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(f,255));
        Check(!other.explosionViews.ContainsKey(1)&&other.explosionViews.ContainsKey(2),"targeted retirement");
        other.ClearEnemyExplosionVisuals();Check(other.explosionViews.Count==0&&other.explosionState.explosionPrefabSafety.Count==0&&other.nativeExplosionLifetime.Generation==1&&p.nativeExplosionLifetime.Generation==0,"clear/isolation");
        return checks;
    }
}}
'@
$cap=$cap.Substring($cap.IndexOf('namespace EtgMultiplayer'),$cap.IndexOf('        private sealed class NativeExplosionScope')-$cap.IndexOf('namespace EtgMultiplayer'))+"}}"
$usings="using System; using System.Collections.Generic; using System.Diagnostics; using System.Runtime.InteropServices; using UnityEngine;"
$program=$usings+"namespace EtgMultiplayer { static class WireProtocol { $magic $rev } $q }" + $cap +
    $core.Substring($core.IndexOf('namespace EtgMultiplayer'))+$life.Substring($life.IndexOf('namespace EtgMultiplayer'))+
    $wire.Substring($wire.IndexOf('namespace EtgMultiplayer'))+$fixture
Add-Type -TypeDefinition $program -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
"W7-10 PASS: C#5 complete visual class + capture adapters, runtime=$n wire=0xB5/100 B, no Unity or sockets"
