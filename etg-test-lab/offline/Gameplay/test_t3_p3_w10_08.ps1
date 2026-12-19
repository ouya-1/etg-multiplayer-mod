#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src/Gameplay/ItemsAndOther/Coop'
$product = Get-Content (Join-Path $src 'EtgMultiplayerPilotPast.cs') -Raw
$owner = Get-Content (Join-Path $src 'EtgMultiplayerPastScene.cs') -Raw
if ($product -match 'partial class EtgMultiplayerPlugin' -or $product -notmatch 'internal sealed class PilotPastPlay') { throw 'Pilot service ownership' }
foreach ($needle in @('internal readonly PilotPastPlay Pilot = new PilotPastPlay();','pastState.Pilot.TickClientPilotPastPlay(this);','pastState.Pilot.ClearClientPilotPastPlay();','PilotPastPlay.StampRogueBeamDamageFlag(source.Renderer, source.Identity, frame);', 'return PilotPastPlay.BeamMeshOverlapsWorldBox(mesh, tf, c0, c1, c2, c3);','return PilotPastPlay.RogueBeamMeshOverlapsLocalQuad(verts, tris, q0, q1, q2, q3);','return PilotPastPlay.ComputeShipRotatePointZ(aimDegrees);','PilotPastPlay.ApplyGhostShipRotation(p, shipSpr, isDodgeRolling);')) {
    if (-not $owner.Contains($needle)) { throw "Missing route: $needle" }
}
$stub = @'
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){this.x=x;this.y=y;}
        public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator *(Vector2 a,float f){return new Vector2(a.x*f,a.y*f);}
        public static Vector2 down {get{return new Vector2(0,-1);}}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public void Normalize(){float d=(float)Math.Sqrt(sqrMagnitude);x/=d;y/=d;}
    }
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public static class Mathf {public static float Min(float a,float b){return Math.Min(a,b);} public static float Max(float a,float b){return Math.Max(a,b);}public static float Round(float a){return (float)Math.Round(a);} }
    public struct Bounds {public Vector3 min,max;}
    public class Mesh { public int subMeshCount;public Bounds bounds;public Vector3[] vertices;public int[] triangles; public int[] GetTriangles(int sub){return triangles;}}
    public struct Quaternion {public static Quaternion Euler(float x,float y,float z){return new Quaternion();}}
    public class Transform {public Transform parent; public string name; public Vector3 position; public Quaternion rotation;public Vector3 InverseTransformPoint(Vector3 p){return p;}}
    public class Renderer {public object component;public T GetComponent<T>() where T:class {return component as T;}}
}
namespace EtgMultiplayer {
    public class BasicBeamController {public enum BeamState{Idle,Firing} public BeamState State;public bool HitsPlayers;}
    public class PastSceneWire {public class Frame {public string Text;}}
    public class tk2dBaseSprite {public Transform transform;}
    public struct IntVector2 {public int x,y;}
    public class PixelCollider {public IntVector2 LowerLeft,UpperRight;public Vector2 UnitBottomLeft,UnitTopRight;}
    public class SpeculativeRigidbody {
        public delegate void MovementRestrictorDelegate(SpeculativeRigidbody body,IntVector2 prev,IntVector2 now,ref bool valid);
        public MovementRestrictorDelegate MovementRestrictor;
        public System.Collections.Generic.List<PixelCollider> PixelColliders=new System.Collections.Generic.List<PixelCollider>();
        public PixelCollider HitboxPixelCollider;
    }
    public class Health {public bool IsAlive=true;}
    public class PlayerController {public SpeculativeRigidbody specRigidbody; public Health healthHaver=new Health();}
    public class PlayerSpaceshipController: PlayerController {}
    public class CameraController {public bool ManualControl=true;}
    public class GameManager {public static bool HasInstance=true;public static GameManager Instance=new GameManager();public PlayerController PrimaryPlayer;public CameraController MainCameraController=new CameraController();public bool IsLoadingLevel;}
    public enum ViewportType{Gameplay}
    public static class BraveUtility{public static Vector2 ViewportToWorldpoint(Vector2 p,ViewportType t){return p;}}
    public static class PhysicsEngine {public static IntVector2 UnitToPixel(Vector2 p){return new IntVector2{x=(int)(p.x*100),y=(int)(p.y*100)};}}
    public class PastSceneVisual {public bool RogueBeamDamaging,RendererEnabled;public Transform RootTransform;public Mesh CurrentMesh;public bool IsAlive(){return true;}}
    public class EtgMultiplayerPlugin {internal sealed class Peer {public ushort presGunAngle,remoteGunAngle;public bool presGunPlayed;}
        internal bool ClientPilotPlayActive=true,ClientPilotLocked=false,ClientPilotCheckBeams=true;
        internal System.Collections.Generic.Dictionary<uint,PastSceneVisual> views=new System.Collections.Generic.Dictionary<uint,PastSceneVisual>();
        internal System.Collections.Generic.Dictionary<uint,PastSceneVisual>.ValueCollection ClientPilotVisuals{get{return views.Values;}}
        internal static bool IsClientPilotGhost(PlayerController player){return false;}
        internal static bool CanClientBeHitByBeam(PlayerController player){return true;}
        internal static int hits;
        internal static void ApplyClientBeamDamage(PlayerController player,PixelCollider hitbox,Vector2 dir,string name,object attacker){hits++;}
    }
    public static class PilotPastChecks {
        static int checks;
        static void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        static void Other(SpeculativeRigidbody b,IntVector2 p,IntVector2 n,ref bool valid){}
        static SpeculativeRigidbody Body(){var b=new SpeculativeRigidbody();b.HitboxPixelCollider=new PixelCollider{UnitBottomLeft=new Vector2(0,0),UnitTopRight=new Vector2(1,1)}; b.PixelColliders.Add(b.HitboxPixelCollider);b.MovementRestrictor=Other;return b;}
        public static void Run(){
            var a=new Vector2(0,0);var b=new Vector2(1,0);var c=new Vector2(1,1);var d=new Vector2(0,1);
            var tri=new[]{new Vector3(-1,.65f,0),new Vector3(2,.65f,0),new Vector3(2,.75f,0)};
            var indices=new[]{0,1,2};
            Check(PilotPastPlay.RogueBeamMeshOverlapsLocalQuad(tri,indices,a,b,c,d),"crossing edges, no corner inside");
            var outside=new[]{new Vector3(.8f,1.3f,0),new Vector3(1.3f,.8f,0),new Vector3(1.4f,1.4f,0)};
            Check(!PilotPastPlay.RogueBeamMeshOverlapsLocalQuad(outside,indices,a,b,c,d),"overlapping bounds, disjoint triangles");
            Check(!PilotPastPlay.RogueBeamMeshOverlapsLocalQuad(tri,new[]{0,-1,2},a,b,c,d),"bad index");
            var beam=new BasicBeamController{HitsPlayers=true};var r=new Renderer{component=beam};var f=new PastSceneWire.Frame{Text="untouched"};
            PilotPastPlay.StampRogueBeamDamageFlag(r,"rogue-beam/1",f);Check(f.Text=="untouched","idle beam");
            beam.State=BasicBeamController.BeamState.Firing;beam.HitsPlayers=false;PilotPastPlay.StampRogueBeamDamageFlag(r,"rogue-beam/1",f);Check(f.Text=="untouched","harmless firing beam");
            beam.HitsPlayers=true;PilotPastPlay.StampRogueBeamDamageFlag(r,"rogue-beam/1",f);Check(f.Text=="rogue-beam-firing","damaging firing tag");
            var old=Body();var next=Body();var pilot=new PilotPastPlay();var owner=new EtgMultiplayerPlugin();var gm=GameManager.Instance;
            var view=new PastSceneVisual {RendererEnabled=true,RootTransform=new Transform(),CurrentMesh=new Mesh{vertices=tri,triangles=indices,subMeshCount=1,bounds=new Bounds{min=new Vector3(-1,0,0),max=new Vector3(2,1,0)}}};owner.views.Add(1u,view);
            gm.PrimaryPlayer=new PlayerSpaceshipController{specRigidbody=old};pilot.TickClientPilotPastPlay(owner);
            Check(old.MovementRestrictor.GetInvocationList().Length==2,"subscribed");Check(EtgMultiplayerPlugin.hits==0,"nonfiring visual never damages");
            pilot.TickClientPilotPastPlay(owner);Check(old.MovementRestrictor.GetInvocationList().Length==2,"same player, no duplicate");
            view.RogueBeamDamaging=true;gm.PrimaryPlayer=new PlayerSpaceshipController{specRigidbody=next};pilot.TickClientPilotPastPlay(owner);
            Check(old.MovementRestrictor==Other && next.MovementRestrictor.GetInvocationList().Length==2,"switched only own old handler");Check(EtgMultiplayerPlugin.hits==1,"firing visual damages");
            bool valid=true;next.PixelColliders[0].LowerLeft=new IntVector2{x=-2};next.MovementRestrictor(next,new IntVector2(),new IntVector2{x=-1},ref valid);Check(!valid,"camera outward motion blocked");
            valid=true;next.MovementRestrictor(next,new IntVector2(),new IntVector2{x=1},ref valid);Check(valid,"inward motion allowed");
            pilot.ClearClientPilotPastPlay();pilot.ClearClientPilotPastPlay();Check(next.MovementRestrictor==Other && old.MovementRestrictor==Other,"idempotent, unrelated subscriptions remain");
            Console.WriteLine("PilotPastPlay: "+checks+" C#5 checks passed (offline)");
        }
    }
}
'@
Add-Type -TypeDefinition ($product + "`n" + $stub) -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.PilotPastChecks]::Run()
