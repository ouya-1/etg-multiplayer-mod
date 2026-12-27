#requires -Version 7.0
# W6-02: actual HUD + its actual Mod adapters with deterministic input, cameras and UI calls.
# Optional comparison: run this script in a fresh pwsh with -LegacyRevision <pre-extraction commit>.
param([ValidatePattern('^[0-9a-fA-F]{40}$')][string]$LegacyRevision)
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Read-Source([string]$path) {
    if ($LegacyRevision) {
        $lines = & git --no-optional-locks -C $root cat-file blob ("${LegacyRevision}:$path")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read legacy $path" }
        return $lines -join [char]10
    }
    [IO.File]::ReadAllText((Join-Path $root $path))
}
$hud = Read-Source 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopCommsHud.cs'
$mod = Read-Source 'src/Runtime/EtgMultiplayerMod.cs'
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod).GetRoot()
$plugin = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and $_.BaseList })[0]
function Get-Call([string]$method, [string]$expression) {
    $member = $plugin.Members | Where-Object { $_.Identifier.ValueText -eq $method }
    $sites = @($member.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.ToString() -eq $expression })
    if ($sites.Count -ne 1) { throw "Expected one $expression in $method" }
    $sites[0]
}
$tick = Get-Call 'TickFrameInput' 'coopCommsHud.Tick(this)'
$draw = Get-Call 'OnGUI' 'coopCommsHud.Draw(this)'
$tickGates = @($tick.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] })
$drawGates = @($draw.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] })
if ($tickGates.Count -ne 0 -or $drawGates.Count -ne 1 -or $drawGates[0].Condition.ToString() -ne '!suppressCombatHud') {
    throw 'Tick must remain unconditional at its input site; Draw must remain outside the world-only overlay branch.'
}
$bind = $port = ''
if ($LegacyRevision) {
    if ($hud -notmatch 'private sealed class CoopCommsHud') { throw 'Expected a pre-extraction HUD.' }
} else {
    if ($hud -notmatch 'internal sealed class CoopCommsHud\b' -or $hud -match '\bEtgMultiplayerPlugin\b|\b(?:remotePlayers|remotePresentations|ghosts|BodySpriteFor|IsRoomExploredByParty)\b') {
        throw 'HUD is not a standalone session-independent type.'
    }
    if ($plugin.BaseList.Types.ToString() -notmatch 'CoopCommsHud\.IContext') { throw 'Mod must supply the HUD context.' }
    $bind = ' : CoopCommsHud.IContext'
    $members = @($plugin.Members | Where-Object {
        ($_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -eq 'CoopCommsHud.IContext') -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -eq 'CoopCommsHud')
    })
    $port = ($members | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
}
$fixture = @'
namespace UnityEngine
{
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public Vector2 normalized { get { return this/(float)System.Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static Vector2 operator *(Vector2 a,float f) { return new Vector2(a.x*f,a.y*f); }
        public static Vector2 operator /(Vector2 a,float f) { return new Vector2(a.x/f,a.y/f); }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(a.x,a.y,0); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x,a.y); }
    }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 zero { get { return new Vector3(); } } public static Vector3 forward { get { return new Vector3(0,0,1); } }
        public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
    }
    public struct Rect {
        public float x,y,width,height; public Rect(float x,float y,float w,float h) { this.x=x;this.y=y;width=w;height=h; }
        public float xMin { get { return x; } } public float xMax { get { return x+width; } } public float yMin { get { return y; } } public float yMax { get { return y+height; } }
        public Vector2 center { get { return new Vector2(x+width/2,y+height/2); } set { x=value.x-width/2; y=value.y-height/2; } }
        public static Rect MinMaxRect(float x,float y,float r,float t) { return new Rect(x,y,r-x,t-y); }
        public bool Contains(Vector2 p) { return p.x>=x && p.x<xMax && p.y>=y && p.y<yMax; }
        public bool Overlaps(Rect b) { return x<b.xMax && xMax>b.x && y<b.yMax && yMax>b.y; }
    }
    public static class Mathf {
        public const float PI=(float)System.Math.PI;
        public static float Sin(float a) { return (float)System.Math.Sin(a); } public static float Cos(float a) { return (float)System.Math.Cos(a); }
        public static float Atan2(float x,float y) { return (float)System.Math.Atan2(x,y); }
        public static int FloorToInt(float a) { return (int)System.Math.Floor(a); } public static int RoundToInt(float a) { return (int)System.Math.Round(a); }
        public static float Abs(float a) { return System.Math.Abs(a); } public static float Max(float a,float b) { return System.Math.Max(a,b); }
        public static float Min(float a,float b) { return System.Math.Min(a,b); } public static float Clamp(float a,float l,float h) { return Min(Max(a,l),h); }
    }
    public struct Color { public int seat; }
    public enum TextAnchor { MiddleCenter } public enum EventType { Layout,Repaint } public enum KeyCode { H,T,JoystickButton0,JoystickButton1,Joystick8Button19 }
    public class Event { public static Event current=new Event(); public EventType type; }
    public static class Input {
        public static Vector3 mousePosition; public static bool h,down,held,up;
        public static KeyCode ping,wheel;
        public static bool GetKeyDown(KeyCode k) { return k==ping?h:k==wheel && down; } public static bool GetKey(KeyCode k) { return k==wheel && held; }
        public static bool GetKeyUp(KeyCode k) { return k==wheel && up; }
    }
    public static class Screen { public const int width=1000,height=800; } public static class Application { public static bool isFocused; }
    public struct Ray { public Vector3 origin,direction; public Vector3 GetPoint(float t) { return new Vector3(origin.x+t*direction.x,origin.y+t*direction.y,origin.z+t*direction.z); } }
    public struct Plane {
        private float z; public Plane(Vector3 n,Vector3 point) { z=point.z; }
        public bool Raycast(Ray r,out float distance) { distance=r.direction.z==0?-1:(z-r.origin.z)/r.direction.z; return distance>0; }
    }
    public sealed class Camera {
        public Rect pixelRect; public float depth=1; public int worldRays,mapRays;
        public Ray ScreenPointToRay(Vector2 v) { worldRays++;return new Ray {origin=v,direction=new Vector3(.5f,.25f,depth)}; }
        public Ray ViewportPointToRay(Vector2 v) { mapRays++;return new Ray {origin=v}; }
        public Vector3 WorldToScreenPoint(Vector3 v) { return new Vector3(v.x,v.y,v.z+depth); }
        public Vector3 WorldToViewportPoint(Vector3 v) { return new Vector3(v.x,v.y,v.z+depth); }
    }
    public struct Bounds { public Vector3 center; public bool inView; }
    public sealed class Renderer { public bool enabled=true; public Bounds bounds; }
    public sealed class GameObject { public tk2dBaseSprite Body=new tk2dBaseSprite(); }
    public sealed class Transform { public Vector3 position; }
    public static class GeometryUtility {
        public static int builds,tests; static Plane[] current;
        public static void CalculateFrustumPlanes(Camera cam,Plane[] planes) { if(planes.Length!=6) throw new System.Exception("frustum length"); current=planes;builds++; }
        public static bool TestPlanesAABB(Plane[] planes,Bounds b) { if(planes!=current) throw new System.Exception("stale frustum"); tests++;return b.inView; }
    }
}
namespace Dungeonator {
    public sealed class RoomHandler { public bool PreventMinimapUpdates,RevealedOnMap=true,party; }
    public sealed class Cell { public RoomHandler parentRoom=new RoomHandler(); }
    public sealed class DungeonData {
        public bool valid=true; public Cell cell=new Cell(); public IntVector2 last; public int reads;
        public bool CheckInBoundsAndValid(IntVector2 p) { last=p; return valid; }
        public Cell this[IntVector2 p] { get { reads++; if(!valid) throw new System.Exception("invalid cell read"); return cell; } }
    }
    public sealed class Dungeon { public DungeonData data=new DungeonData(); }
}
public struct IntVector2 { public int x,y; }
public enum VectorConversions { Floor }
public static class GridFixture {
    public static Dungeonator.RoomHandler fallback; public static int queries;
    public static IntVector2 ToIntVector2(this Vector2 v,VectorConversions c) { return new IntVector2 { x=Mathf.FloorToInt(v.x),y=Mathf.FloorToInt(v.y) }; }
    public static Dungeonator.RoomHandler GetAbsoluteRoom(this Vector3 v) { queries++; return fallback; }
}
public sealed class tk2dBaseSprite { public Renderer renderer=new Renderer(); }
public enum PlayerInputState { AllInput,OnlyMovement }
public sealed class PlayerController { public Vector2 unadjustedAimPoint; public Dungeonator.RoomHandler CurrentRoom=new Dungeonator.RoomHandler(); public PlayerInputState CurrentInputState; public Transform gunAttachPoint=new Transform(); }
public sealed class BraveInput { public BraveInput ActiveActions { get { return this; } } public BraveInput Aim { get { return this; } } public Vector2 Vector; }
public sealed class MainCameraController { public Camera Camera=new Camera(); }
public static class StringTableManager { public enum GungeonSupportedLanguages { ENGLISH,CHINESE } }
public sealed class GameManager {
    public sealed class OptionsState { public StringTableManager.GungeonSupportedLanguages CurrentLanguage; }
    public enum LevelOverrideState { NONE,RESOURCEFUL_RAT }
    public static OptionsState Options=new OptionsState(); public static bool IsBossIntro; public static GameManager Instance;
    public static bool HasInstance { get { return Instance!=null; } }
    public bool IsFoyer,IsPaused; public LevelOverrideState CurrentLevelOverrideState; public PlayerController PrimaryPlayer=new PlayerController();
    public Dungeonator.Dungeon Dungeon=new Dungeonator.Dungeon(); public MainCameraController MainCameraController=new MainCameraController();
}
public sealed class Minimap {
    public static bool DoMinimap; public static Minimap Instance; public static bool HasInstance { get { return Instance!=null; } }
    public bool IsFullscreen,TemporarilyPreventMinimap; public Camera cameraRef=new Camera(); public Transform transform=new Transform();
}
public static class BraveCameraUtility {
    public static float ASPECT=32f/9f; public static Rect GetRect() { return new Rect(.1f,.125f,.8f,.75f); }
}
public static class BraveUtility {
    public static Vector2 GetMinimapViewportPosition(Vector2 p) { Rect r=BraveCameraUtility.GetRect(); return new Vector2((p.x/Screen.width-r.x)/r.width,(p.y/Screen.height-r.y)/r.height); }
}
public static class dfGUIManager { public static object ActiveControl; } public sealed class dfTextbox {}
public sealed class MenuFixture { public bool IsVisible; }
public sealed class AmmonomiconController { public static AmmonomiconController Instance; public static bool HasInstance { get { return Instance!=null; } } public bool IsOpen,IsOpening; }
public sealed class GameUIRoot { public static GameUIRoot Instance; public static bool HasInstance { get { return Instance!=null; } } public bool MetalGearActive,DisplayingConversationBar; }
namespace EtgMultiplayer
{
    using System;
    using System.Collections.Generic;
    using Dungeonator;
    internal static class UiTheme {
        internal static readonly Color Band=new Color(), Ink=new Color(), BrassDeep=new Color(), Surface=new Color(), BrassBright=new Color(), Border=new Color();
        internal struct Mark { public string kind,text; public Rect rect; public Color color; }
        internal static readonly List<Mark> marks=new List<Mark>();
        static void Add(string kind,Rect r,string text,Color c) { marks.Add(new Mark{kind=kind,rect=r,text=text,color=c}); }
        internal static void Frame(Rect r,Color c,float w){Add("frame",r,null,c);}
        internal static void Chip(Rect r,string text,int font,Color a,Color b){Add("chip",r,text,b);}
        internal static void Fill(Rect r,Color c){Add("fill",r,null,c);}
        internal static void Label(Rect r,string text,int font,Color c,TextAnchor a,bool bold){Add("label",r,text,c);}
        internal static void ShadowedLabel(Rect r,string text,int font,Color c,TextAnchor a,bool bold,float s){Add("hint",r,text,c);}
        internal static void Panel(Rect r,Color a,Color b,float s){Add("panel",r,null,a);}
        internal static int Count(string kind,string text=null){int n=0;foreach(Mark m in marks) if(m.kind==kind && (text==null || text==m.text)) n++;return n;}
        internal static Mark At(string kind,int index){foreach(Mark m in marks)if(m.kind==kind && index--==0)return m;throw new Exception("missing "+kind);}
    }
    public partial class EtgMultiplayerPlugin __BIND__
    {
        private const int MaxPeers=3;
        private const float MinimapWorldScale=.125f;
        private static readonly string[] slotLabels={"P1","P2","P3","P4"};
        private bool sessionStarted=true,loading,gameOverRequested,settlementPending,settlementVisible,settlementFinalized,ClientRecoveryBlocked,IsClient,personalPauseActive,clientBossIntro,panelOpen;
        private int mySlot=1,myFloor=9,hostFloorCounter=7,nativeRebindTarget=-1; private MenuFixture multiplayerOptionsMenu;
        private bool IsHostOrClientLoading() { return loading; }
        private bool IsChatInputActive() { return false; }
        private sealed class Peer { public bool hasPos=true; public int floor; public RoomHandler remoteOccupiedRoom; }
        private sealed class RemotePresentation { public bool visible=true; }
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private readonly Dictionary<int,RemotePresentation> remotePresentations=new Dictionary<int,RemotePresentation>();
        private readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
        private readonly bool[] connected=new bool[4];
        private bool CoopSlotConnected(int slot) { return connected[slot]; }
        private tk2dBaseSprite BodySpriteFor(int slot,GameObject go) { return go.Body; }
        private bool IsRoomExploredByParty(RoomHandler r) { partyReads++; return r.party; }
        private static Color SlotColor(int slot) { return new Color { seat=slot+1 }; }
        private float HudScale() { scaleReads++; return 1f; }
        private readonly Vector2?[] pings=new Vector2?[4]; private readonly byte?[] phrases=new byte?[4];
        private int scaleReads,partyReads,pingReads,phraseReads,pingSends,phraseSends,lastPhrase;
        private Vector2 sent;
        private sealed class Binding { internal KeyCode Value; }
        private readonly Binding cfgSignalWheelKey=new Binding{Value=KeyCode.T}, cfgPingKey=new Binding{Value=KeyCode.H}, cfgChatKey=new Binding{Value=KeyCode.T};
        private readonly BraveInput controller=new BraveInput();
        private bool TryGetBraveInput(PlayerController player,out BraveInput input) { input=controller;return true; }
        private bool TryGetCoopPing(int slot,out float x,out float y) { pingReads|=1<<slot;Vector2 v=pings[slot].GetValueOrDefault();x=v.x;y=v.y;return pings[slot].HasValue; }
        private bool TryGetCoopPhrase(int slot,out byte id) { phraseReads|=1<<slot;id=phrases[slot].GetValueOrDefault();return phrases[slot].HasValue; }
        private void SendCoopPing(float x,float y) { pingSends++;sent=new Vector2(x,y); }
        private void SendCoopPhrase(byte phrase) { phraseSends++;lastPhrase=phrase; }
        __PORT__

        private static int checks;
        private static void Check(bool ok,string why) { if(!ok) throw new Exception("W6-02: "+why); checks++; }
        private static bool At(Vector2 p,float x,float y) { return Math.Abs(p.x-x)<.001f && Math.Abs(p.y-y)<.001f; }
        private void Tick() { __TICK__; }
        private void Draw() { UiTheme.marks.Clear(); __DRAW__; }
        private static EtgMultiplayerPlugin Fresh(bool expanded) {
            var p=new EtgMultiplayerPlugin(); var gm=GameManager.Instance=new GameManager();
            gm.MainCameraController.Camera.pixelRect=new Rect(100,50,800,700);
            gm.PrimaryPlayer.gunAttachPoint.position=new Vector3(0,0,8);
            gm.PrimaryPlayer.CurrentInputState=expanded?PlayerInputState.OnlyMovement:PlayerInputState.AllInput;
            Minimap.Instance=new Minimap { IsFullscreen=expanded }; Minimap.DoMinimap=true;
            Minimap.Instance.cameraRef.pixelRect=new Rect(0,0,160,90);
            Minimap.Instance.transform.position=new Vector3(.25f,.375f,0);
            GameManager.IsBossIntro=false; GameManager.Options.CurrentLanguage=StringTableManager.GungeonSupportedLanguages.ENGLISH;
            AmmonomiconController.Instance=null;GameUIRoot.Instance=null;dfGUIManager.ActiveControl=null;
            Application.isFocused=true; Input.mousePosition=new Vector2(500,400);Input.h=Input.down=Input.held=Input.up=false;
            Input.ping=KeyCode.H;Input.wheel=KeyCode.T;
            Event.current.type=EventType.Repaint;GeometryUtility.builds=GeometryUtility.tests=GridFixture.queries=0;
            GridFixture.fallback=new RoomHandler();UiTheme.marks.Clear();return p;
        }
        private void PeerAt(int slot) {
            remotePlayers[slot]=new Peer { floor=IsClient?myFloor:hostFloorCounter };
            remotePresentations[slot]=new RemotePresentation(); connected[slot]=true;
            var ghost=ghosts[slot]=new GameObject();ghost.Body.renderer.bounds=new Bounds { center=new Vector3(1100,400,0) };
        }
        private static void ViewGates() {
            for(int mode=0;mode<=1;mode++) for(int i=0;i<22;i++) {
                var p=Fresh(mode!=0);var g=GameManager.Instance;
                switch(i) {
                    case 0:p.sessionStarted=false;break; case 1:GameManager.Instance=null;break; case 2:p.loading=true;break;
                    case 3:p.gameOverRequested=true;break; case 4:p.settlementPending=true;break; case 5:p.settlementVisible=true;break;
                    case 6:p.settlementFinalized=true;break; case 7:p.ClientRecoveryBlocked=true;break; case 8:p.IsClient=true;p.mySlot=0;break;
                    case 9:g.IsFoyer=true;break; case 10:g.IsPaused=true;break; case 11:p.personalPauseActive=true;break;
                    case 12:GameManager.IsBossIntro=true;break; case 13:p.clientBossIntro=true;break; case 14:g.PrimaryPlayer=null;break;
                    case 15:g.Dungeon=null;break; case 16:g.Dungeon.data=null;break; case 17:p.panelOpen=true;break;
                    case 18:p.nativeRebindTarget=0;break; case 19:dfGUIManager.ActiveControl=new dfTextbox();break;
                    case 20:p.multiplayerOptionsMenu=new MenuFixture{IsVisible=true};break; case 21:AmmonomiconController.Instance=new AmmonomiconController{IsOpen=true};break;
                }
                Input.h=true;p.Tick();p.Draw();Check(p.pingSends==0 && p.scaleReads==0 && UiTheme.marks.Count==0,"blocked common view "+mode+"/"+i);
            }
            for(int mode=0;mode<2;mode++) for(int i=0;i<3;i++) {
                var p=Fresh(mode!=0);
                if(i==0) AmmonomiconController.Instance=new AmmonomiconController{IsOpening=true};
                if(i==1) GameUIRoot.Instance=new GameUIRoot{MetalGearActive=true}; if(i==2) GameUIRoot.Instance=new GameUIRoot{DisplayingConversationBar=true};
                Input.h=true;p.Tick();p.Draw();Check(p.pingSends==0 && UiTheme.marks.Count==0,"blocking UI "+mode+"/"+i);
            }
            for(int i=0;i<5;i++) {
                var p=Fresh(true);var m=Minimap.Instance;
                if(i==0) Minimap.DoMinimap=false; if(i==1) m.TemporarilyPreventMinimap=true;
                if(i==2) GameManager.Instance.CurrentLevelOverrideState=GameManager.LevelOverrideState.RESOURCEFUL_RAT;
                if(i==3) GameManager.Instance.PrimaryPlayer.CurrentRoom.PreventMinimapUpdates=true;if(i==4)m.cameraRef=null;
                Input.h=true;p.Tick();p.Draw();Check(p.pingSends==0 && UiTheme.marks.Count==0,"expanded only gate "+i);
            }
            for(int i=0;i<3;i++) {
                var p=Fresh(false);var g=GameManager.Instance;
                if(i==0) g.MainCameraController=null;if(i==1)g.MainCameraController.Camera=null;if(i==2)g.PrimaryPlayer.CurrentInputState=PlayerInputState.OnlyMovement;
                Input.h=true;p.Tick();p.Draw();Check(p.pingSends==0 && UiTheme.marks.Count==0,"world only gate "+i);
            }
        }
        private static void World() {
            var p=Fresh(false);var g=GameManager.Instance;var cam=g.MainCameraController.Camera;
            Minimap.DoMinimap=false;g.PrimaryPlayer.CurrentRoom.PreventMinimapUpdates=true;
            Input.h=true;Input.mousePosition=new Vector2(600,470);p.Tick();Check(p.pingSends==1 && At(p.sent,604,472) && cam.worldRays==1,"world aim plane");
            Input.mousePosition=new Vector2(99,400);p.Tick();Check(p.pingSends==1 && cam.worldRays==1,"world outside camera rect");
            Input.mousePosition=new Vector2(600,470);cam.depth=0;p.Tick();Check(p.pingSends==1 && cam.worldRays==2,"parallel ray rejected");
            cam.depth=1;p.pings[2]=new Vector2(600,475);p.pings[3]=new Vector2(951,475);p.phrases[3]=4;
            Event.current.type=EventType.Layout;int scales=p.scaleReads;p.Draw();Check(UiTheme.marks.Count==0 && p.scaleReads==scales && GeometryUtility.builds==0,"repaint only");
            Event.current.type=EventType.Repaint;Application.isFocused=false;p.Draw();
            Check(p.pingReads==15 && p.phraseReads==15 && GeometryUtility.builds==1,"world iterates all four seats; repaint independent of input focus");
            Check(UiTheme.Count("frame")==1 && At(UiTheme.At("frame",0).rect.center,600,325) && UiTheme.At("frame",0).color.seat==3,"world projection color and y-flip");
            Check(UiTheme.Count("chip","P3")==1 && UiTheme.Count("chip","P4")==1 && UiTheme.Count("chip","Help me")==1,"world labels and speech");
            Check(UiTheme.Count("hint","H to ping · Hold T for phrases · T to chat · Map: click teammate to teleport")==1,"world hint");
            cam.depth=-1;p.Draw();Check(UiTheme.Count("frame")==0 && UiTheme.Count("chip","Help me")==1,"behind-camera ping only rejected");
            p=Fresh(false);Minimap.Instance=null;Input.h=true;p.Tick();Check(p.pingSends==1,"no minimap still admits world");
        }
        private static void Map() {
            var p=Fresh(true);var map=Minimap.Instance;var g=GameManager.Instance;var data=g.Dungeon.data;
            Input.h=true;Input.mousePosition=new Vector2(600,475);p.Tick();
            Check(p.pingSends==1 && At(p.sent,4,2) && data.last.x==4 && data.last.y==2 && map.cameraRef.mapRays==1 && g.MainCameraController.Camera.worldRays==0,"expanded map letterbox/aspect/pan/scale click");
            p.PeerAt(1);p.pings[3]=p.sent;p.phrases[0]=2;GameManager.Options.CurrentLanguage=StringTableManager.GungeonSupportedLanguages.CHINESE;p.Draw();
            Check(UiTheme.Count("frame")==1 && At(UiTheme.At("frame",0).rect.center,600,325) && UiTheme.At("frame",0).color.seat==4,"expanded map projection round trip in window, not texture pixels");
            Check(GeometryUtility.builds==0 && GeometryUtility.tests==0 && UiTheme.Count("fill")==0 && UiTheme.Count("panel")==0,"expanded map never draws bearings/wheel");
            Check(UiTheme.Count("chip","缺钥匙")==1 && UiTheme.Count("chip","P1")==1 && UiTheme.Count("hint","鼠标指向地图 · H 标点 · 点击队友头像传送")==1,"Chinese speech and map hint");
            Check(p.partyReads==0,"revealed map point short circuits party read");
            Input.mousePosition=new Vector2(140,400);p.Tick();Check(p.pingSends==1 && map.cameraRef.mapRays==1,"map dock not clickable");
            Input.mousePosition=new Vector2(600,475);var room=data.cell.parentRoom;
            room.RevealedOnMap=false;p.Tick();p.Draw();Check(p.pingSends==1 && UiTheme.Count("frame")==0 && p.partyReads==2,"unexplored point hidden for input and repaint");
            room.party=true;p.Tick();p.Draw();Check(p.pingSends==2 && UiTheme.Count("frame")==1,"party exploration grants both directions");
            room.PreventMinimapUpdates=true;p.Tick();p.Draw();Check(p.pingSends==2 && UiTheme.Count("frame")==0 && p.partyReads==4,"forbidden room wins even if party explored");
            data.cell.parentRoom=null;p.Tick();p.Draw();Check(p.pingSends==2 && UiTheme.Count("frame")==0,"no room hidden");
            data.valid=false;int reads=data.reads;p.Tick();p.Draw();Check(p.pingSends==2 && UiTheme.Count("frame")==0 && data.reads==reads,"invalid cell never indexed");
            data.valid=true;data.cell.parentRoom=new RoomHandler();p.pings[3]=new Vector2(50,2);p.Draw();Check(UiTheme.Count("frame")==0,"projected map dock/outside clipped");
            p.pings[3]=new Vector2(4,2);map.cameraRef.depth=0;p.Draw();Check(UiTheme.Count("frame")==0,"zero map projection depth clipped");
        }
        private static void Wheel() {
            var p=Fresh(false);Input.down=Input.held=Input.h=true;p.Tick();p.Draw();
            Check(p.pingSends==0 && UiTheme.Count("panel")==6 && UiTheme.Count("chip","Cancel")==1,"wheel consumes H and draws six choices");
            var second=new EtgMultiplayerPlugin();second.Draw();Check(UiTheme.Count("panel")==0,"independent per-plugin wheel");
            Input.down=Input.held=false;Input.up=true;Input.mousePosition=new Vector2(500,496);p.Tick();p.Draw();
            Check(p.phraseSends==1 && p.lastPhrase==0 && p.pingSends==0 && UiTheme.Count("panel")==0,"release top card sends exactly one phrase");
            p=Fresh(false);Input.down=Input.held=true;p.Tick();Input.down=Input.held=false;Input.up=true;Input.mousePosition=new Vector2(502,400);p.Tick();Check(p.phraseSends==0,"sub-threshold mouse release cancels");
            p=Fresh(false);Input.down=Input.held=true;p.Tick();Input.down=false;Input.mousePosition=new Vector2(500,496);p.Tick();Input.mousePosition=new Vector2(500,400);Input.held=false;Input.up=true;p.Tick();Check(p.phraseSends==0,"return to center cancels");
            for(int i=0;i<4;i++){
                p=Fresh(false);Input.down=Input.held=true;p.Tick();Input.down=false;Input.mousePosition=new Vector2(500,304);
                if(i==0)Application.isFocused=false;if(i==1)GameManager.Instance.IsPaused=true;if(i==2)Minimap.Instance.IsFullscreen=true;if(i==3)Input.held=false;
                p.Tick();Application.isFocused=true;GameManager.Instance.IsPaused=false;Minimap.Instance.IsFullscreen=false;Input.held=false;Input.up=true;p.Tick();p.Draw();
                Check(p.phraseSends==0 && UiTheme.Count("panel")==0,"wheel cancellation on lost input/view/map/key "+i);
            }
            p=Fresh(true);Input.down=Input.held=Input.h=true;p.Tick();p.Draw();Check(p.pingSends==1 && UiTheme.Count("panel")==0,"T does not intercept map H");
            var pad=Fresh(false);pad.Draw();
            pad.cfgSignalWheelKey.Value=KeyCode.JoystickButton0;pad.cfgPingKey.Value=KeyCode.JoystickButton1;
            Input.h=true;pad.Tick();Check(pad.pingSends==0,"old key inactive");
            Input.ping=KeyCode.JoystickButton1;Input.wheel=KeyCode.JoystickButton0;
            GameManager.Instance.PrimaryPlayer.unadjustedAimPoint=new Vector2(9,5);pad.Tick();pad.Draw();
            Check(pad.pingSends==1 && At(pad.sent,9,5) && UiTheme.Count("hint","JoystickButton1 to ping · Hold JoystickButton0 for phrases · T to chat · Map: click teammate to teleport")==1,"controller target and hint refresh");
            Input.h=false;
            for(int sector=0;sector<8;sector++) {
                Input.down=Input.held=true;Input.up=false;pad.Tick();
                double angle=sector*Math.PI/3;
                pad.controller.Vector=new Vector2((float)Math.Sin(angle),(float)Math.Cos(angle));
                Input.down=false;pad.Tick();Input.held=false;Input.up=true;
                if(sector>=6)pad.controller.Vector=new Vector2(0,sector==6?.39f:0);
                pad.Tick();Check(pad.phraseSends==Math.Min(6,sector+1) && pad.lastPhrase==Math.Min(5,sector),"stick direction, dead zone and return to center");
            }
            pad=Fresh(true);Input.ping=pad.cfgPingKey.Value=KeyCode.JoystickButton1;Input.h=true;Input.mousePosition=Vector2.zero;
            pad.Tick();Check(pad.pingSends==1 && At(pad.sent,2,1),"controller map center");
            GameManager.Instance.Dungeon.data.cell.parentRoom.RevealedOnMap=false;pad.Tick();Check(pad.pingSends==1,"controller honors map visibility");
        }
        private static void Bearings() {
            var p=Fresh(false);for(int s=1;s<4;s++)p.PeerAt(s);p.Draw();
            Check(GeometryUtility.builds==1 && GeometryUtility.tests==3 && UiTheme.Count("fill")==3 && UiTheme.Count("label","→")==3,"three offscreen bodies share one frustum");
            Rect a=UiTheme.At("fill",0).rect,b=UiTheme.At("fill",1).rect,c=UiTheme.At("fill",2).rect;
            Check(!a.Overlaps(b) && !a.Overlaps(c) && !b.Overlaps(c) && a.x>b.x && b.x>c.x,"colliding edge badges stack inward");
            for(int i=0;i<16;i++) {
                p=Fresh(false);p.PeerAt(1);var peer=p.remotePlayers[1];var d=p.ghosts[1].Body;
                switch(i) {
                    case 0:p.remotePlayers.Clear();break;case 1:peer.hasPos=false;break;case 2:peer.floor=p.myFloor;break;
                    case 3:p.connected[1]=false;break;case 4:p.remotePresentations.Clear();break;case 5:p.remotePresentations[1].visible=false;break;
                    case 6:p.ghosts.Clear();break;case 7:p.ghosts[1].Body=null;break;case 8:d.renderer=null;break;case 9:d.renderer.enabled=false;break;
                    case 10:d.renderer.bounds.inView=true;break;case 11:GameManager.Instance.PrimaryPlayer.CurrentRoom.PreventMinimapUpdates=true;break;
                    case 12:peer.remoteOccupiedRoom=new RoomHandler{PreventMinimapUpdates=true};break;case 13:GridFixture.fallback.PreventMinimapUpdates=true;break;
                    case 14:Minimap.Instance.TemporarilyPreventMinimap=true;break;case 15:d.renderer.bounds.center.z=-1;break;
                }
                p.Draw();Check(UiTheme.Count("fill")==0 && UiTheme.Count("hint")==1,"world bearing gate "+i);
                if(i<=10 || i==12)Check(GridFixture.queries==0,"no speculative fallback room read "+i);
            }
            p=Fresh(false);p.IsClient=true;p.mySlot=1;p.PeerAt(0);p.PeerAt(1);p.PeerAt(2);p.remotePlayers[2].floor=p.hostFloorCounter;
            p.remotePlayers[0].remoteOccupiedRoom=new RoomHandler();GridFixture.fallback.PreventMinimapUpdates=true;p.Draw();
            Check(UiTheme.Count("fill")==1 && UiTheme.Count("label","P1")==1 && GridFixture.queries==0,"client local slot/floor, explicit peer room preferred");
        }
        public static int RunW602() { checks=0;ViewGates();World();Map();Wheel();Bearings();return checks; }
    }
}
'@
$fixture = $fixture.Replace('__BIND__',$bind).Replace('__PORT__',$port).Replace('__TICK__',$tick.ToString()).Replace('__DRAW__',$draw.ToString())
Add-Type -TypeDefinition ($hud+[Environment]::NewLine+$fixture) -CompilerOptions '/langversion:5'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::RunW602()
$which = if ($LegacyRevision) { "legacy $LegacyRevision" } else { 'working tree' }
Write-Output "T3-P3-W6-02 PASS ($which; C#5 in-memory, $n behavior checks; input/OnGUI call sites preserved)"
