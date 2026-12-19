#requires -Version 7
# Compile the production HUD, its actual adapter members, row cache and overlay/corner rules.
# Game/IMGUI, config, vitals and ping endpoints are in-memory fixtures, not Unity or network calls.
[CmdletBinding()]
param([ValidateSet('P1AsP2')][string]$Mutation)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Source([string]$path) {
    [IO.File]::ReadAllText((Join-Path $src $path))
}
function Tree([string]$body, [string]$name) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($body, $parse, $name)
}

$hud = Read-Source 'Presentation/EtgMultiplayerHud.cs'
if ($Mutation) {
    $green = 'new Color(0.50f, 0.95f, 0.45f)'
    if ($hud.Split([string[]]@($green),[StringSplitOptions]::None).Count -ne 2) { throw "Ambiguous mutation target: $Mutation" }
    $hud = $hud.Replace($green,'new Color(0.40f, 0.90f, 1.00f)')
}
$native = Read-Source 'Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs'
$hostTree = Tree $native 'MinimapDockDrop.cs'
if ($hostTree.GetRoot().ContainsDiagnostics) { throw 'Host source is not C# 5' }
$plugin = $hostTree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$names = 'hudState','teamVitalsLayout','GameplayCamera','CameraHudRect','HudViewportRect','HudOrigin','WorldToHud',
    'FitHudLabel','SlotColor','TeamVitalsBottom','teamVitalsBottom','NativeHealthBottom','IncludeNativeHudBottom',
    'HudScale','LogPingRows','PingText','IsBlockingOverlayUiOpen','DrawTeamVitals','TeamHudPort'
$members = foreach ($member in $plugin.Members) {
    $name = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        $member.Declaration.Variables[0].Identifier.ValueText
    } else { $member.Identifier.ValueText }
    if ($names -ccontains $name) { $member.ToFullString() }
}
# Keep all imports and the actual lexical scope; exclude unrelated minimap patches/stats members.
if ($members.Count -ne ($names.Count + 1)) { throw 'Missing or duplicated HUD entry point (FitHudLabel has two overloads)' }
$hostSlice = ($native.Substring(0, $plugin.BaseList.SpanStart) + "{") + [string]::Join([Environment]::NewLine,$members) + '} }'
$hudTree = Tree $hud 'Hud.cs'
$service = $hudTree.GetRoot().Members[0].Members
if ($service.Count -ne 1 -or $service[0].Identifier.ValueText -cne 'TeamHudPresentation' -or
    $service[0].Modifiers.Text -cnotcontains 'static' -or $service[0].Modifiers.Text -cnotcontains 'internal') {
    throw 'HUD must be one standalone internal static class'
}
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace HarmonyLib { }
namespace UnityEngine
{
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float w,float h) { this.x=x; this.y=y; width=w; height=h; }
        public float xMin { get { return x; } } public float yMin { get { return y; } }
        public float xMax { get { return x+width; } } public float yMax { get { return y+height; } }
        public bool Overlaps(Rect b) { return x<b.xMax && xMax>b.x && y<b.yMax && yMax>b.y; }
    }
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a=1f) { this.r=r; this.g=g; this.b=b; this.a=a; }
        public static Color white { get { return new Color(1,1,1); } }
        public static Color gray { get { return new Color(.5f,.5f,.5f); } }
    }
    public static class Mathf
    {
        public static float Max(float x,float y) { return Math.Max(x,y); }
        public static float Min(float x,float y) { return Math.Min(x,y); }
        public static int Min(int x,int y) { return Math.Min(x,y); }
        public static float Clamp(float x,float a,float b) { return Math.Max(a,Math.Min(x,b)); }
        public static float Clamp01(float x) { return Clamp(x,0,1); }
        public static float Abs(float x) { return Math.Abs(x); }
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
        public static int CeilToInt(float x) { return (int)Math.Ceiling(x); }
    }
    public static class Screen { public static int width,height; }
    public static class Time { public static float unscaledTime; }
    public sealed class Camera
    {
        public bool enabled=true;
        public object targetTexture;
        public Rect rect, pixels;
        public int pixelReads, projections;
        public Rect pixelRect { get { pixelReads++; return pixels; } }
        public Vector3 WorldToViewportPoint(Vector3 v) { projections++; return v; }
    }
    public enum TextAnchor { UpperLeft }
    public sealed class GUIStyle
    {
        public sealed class StyleState { public Color textColor; }
        public StyleState normal=new StyleState();
        public int fontSize; public TextAnchor alignment;
        public GUIStyle() {}
        public GUIStyle(GUIStyle other) { normal.textColor=other.normal.textColor; fontSize=other.fontSize; alignment=other.alignment; }
    }
    public sealed class Skin { public GUIStyle label=new GUIStyle(); }
    public sealed class Texture2D { public static readonly Texture2D whiteTexture=new Texture2D(); }
    public static class GUI
    {
        public struct Paint { public Rect rect; public string text; public Color ink; public GUIStyle style; }
        public static readonly List<Paint> paints=new List<Paint>();
        public static Skin skin=new Skin();
        public static Color color;
        public static void Label(Rect r,string s,GUIStyle g) { paints.Add(new Paint { rect=r,text=s,ink=color,style=g }); }
        public static void DrawTexture(Rect r,Texture2D t) {
            if(t!=Texture2D.whiteTexture) throw new Exception("fill texture"); paints.Add(new Paint { rect=r,ink=color });
        }
    }
}
public class dfControl
{
    public class Obj { public bool activeInHierarchy=true; }
    public Obj gameObject=new Obj(); public bool IsVisible=true,enabled=true; public float Opacity=1f;
    public dfControl Parent; public Rect rect; public int reads;
    public Rect GetScreenRect() { reads++; return rect; }
}
public sealed class dfPanel : dfControl {}
public sealed class dfSprite : dfControl {}
public sealed class GameUIHeartController
{
    public dfPanel panel;
    public T GetComponent<T>() where T:dfControl { return panel as T; }
}
public sealed class GameUIBlankController { public dfSprite[] extantBlanks; }
public sealed class ManagerView { public bool enabled=true; public Camera RenderCamera=new Camera(); }
public sealed class GameUIRoot
{
    public static bool HasInstance; public static GameUIRoot Instance; public bool visible=true;
    public ManagerView Manager=new ManagerView(); public bool IsCoreUIVisible() { return visible; }
    public GameUIHeartController[] heartControllers; public GameUIBlankController[] blankControllers;
    public dfControl p_playerKeyLabel,p_playerCoinLabel,p_specialKeySprite;
}
public sealed class MainController { public Camera Camera=new Camera(); }
public sealed class GameManager
{
    public static bool HasInstance,IsBossIntro; public static GameManager Instance;
    public bool IsPaused,IsFoyer,IsLoadingLevel; public MainController MainCameraController=new MainController();
}
public sealed class Minimap { public static bool HasInstance; public static Minimap Instance; public bool IsFullscreen; }
public sealed class AmmonomiconController { public static bool HasInstance; public static AmmonomiconController Instance; public bool IsOpen,IsOpening; }

namespace EtgMultiplayer
{
    internal sealed class VersionBadge
    {
        internal interface IView {}
        internal const int VersionBadgeTopRight=0;
        internal const float VersionBadgeRightMargin=6f;
        internal int placement;
        internal float Width,hudCornerShift;
        internal int VersionBadgePlacement(IView view) { return placement; }
    }
    internal static class DifficultySettlementFormat
    {
        internal static string FormatPresetLabel(byte id,bool chinese) { return (chinese?"中":"EN")+id; }
    }
    public partial class EtgMultiplayerPlugin : VersionBadge.IView
    {
        internal const int MaxPeers=3;
        private static readonly string[] slotLabels={"P1","P2","P3","P4"};
        private class PlayerVitals { public float health,maximum,armor; }
        private class Rule { public byte PresetId; }
        private class Config<T> { public T Value; public Config(T value) { Value=value; } }
        private Config<string> cfgTeamHudDock;
        private Config<float> cfgTeamHudOffsetX,cfgTeamHudOffsetY;
        private readonly Dictionary<int,PlayerVitals> playerVitals = new Dictionary<int,PlayerVitals>();
        private readonly Dictionary<int,object> remotePlayers = new Dictionary<int,object>();
        private readonly VersionBadge versionBadgeTailState = new VersionBadge();
        private bool sessionStarted=true,IsClient,settlementVisible,gameOverRequested,personalPauseActive,hasLockedFloorDifficulty;
        private bool verboseLogs; private byte mySlot;
        private string blankCap; private string GetBlankBossCapHudText() { return blankCap; }
        private Rule GetActiveFloorDifficultyRules() { return new Rule { PresetId=3 }; }
        private int GetActiveFloorPlayerCount() { return 2; }
        private static bool UiLanguageIsChinese() { return false; }
        private string DisplayName(int slot) { return slot==2 ? "abcdefgh"+char.ConvertFromUtf32(0x1f680)+"x" : slotLabels[slot]; }
        private float LocalPingMs(int slot) { return 10+slot; }
        private float DisplayedPingMs(int slot) { return slot==0?-1f:slot==2?303.25f:151f; }
        private string PingChainProbe() { return "chain"; }
        private bool IsCoopDown(int slot) { return false; }
        private readonly List<string> logs = new List<string>();
        private void LogBoth(string s) { logs.Add(s); }

        private static int checks;
        private static void Check(bool condition,string why) { if(!condition) throw new Exception(why); checks++; }
        private static void RectIs(Rect r,float x,float y,float w,float h,string why)
        { Check(r.x==x && r.y==y && r.width==w && r.height==h,why+" actual="+r.x+","+r.y+","+r.width+","+r.height); }
        private static void Ready()
        {
            Screen.width=800; Screen.height=600; Time.unscaledTime=1; GUI.paints.Clear(); GUI.color=new Color(.2f,.4f,.6f,.7f);
            GameManager.HasInstance=true; GameManager.IsBossIntro=false; GameManager.Instance=new GameManager();
            GameManager.Instance.MainCameraController.Camera.pixels=new Rect(80,40,640,480);
            GameUIRoot.HasInstance=true; GameUIRoot.Instance=new GameUIRoot();
            Minimap.HasInstance=true; Minimap.Instance=new Minimap();
            AmmonomiconController.HasInstance=true; AmmonomiconController.Instance=new AmmonomiconController();
        }
        private static EtgMultiplayerPlugin Host()
        {
            var p=new EtgMultiplayerPlugin();
            p.playerVitals.Add(0,new PlayerVitals { health=2.5f,maximum=5,armor=2.2f });
            p.playerVitals.Add(2,new PlayerVitals { health=0,maximum=5 });
            p.playerVitals.Add(3,new PlayerVitals { health=4,maximum=4 });
            p.remotePlayers.Add(1,new object()); p.remotePlayers.Add(2,new object()); return p;
        }
        private static void ProjectionAndNames()
        {
            Ready(); var c=GameplayCamera(); Vector2 point;
            RectIs(CameraHudRect(c),80,80,640,480,"letterbox");
            int reads=c.pixelReads;
            Check(!WorldToHud(c,new Vector3(.5f,.5f,-.01f),out point) && point.x==0 && point.y==0 && c.pixelReads==reads,"behind camera");
            Check(c.projections==1 && !WorldToHud(null,new Vector3(),out point) && point.x==0 && point.y==0,"no camera");
            Check(WorldToHud(c,new Vector3(.25f,.75f,0),out point) && point.x==240 && point.y==200,"depth boundary");
            Check(WorldToHud(c,new Vector3(-.25f,2f,1f),out point) && point.x==-80 && point.y==-400,"outside viewport is not rejected");
            c.targetTexture=new object(); c.rect=new Rect(-.25f,.25f,1f,.5f);
            RectIs(CameraHudRect(c),0,150,600,300,"clamp normalized RT");
            c.rect=new Rect(1.5f,.25f,.2f,.5f); RectIs(CameraHudRect(c),0,0,800,600,"invalid RT uses screen not pixels");
            RectIs(CameraHudRect(null),0,0,800,600,"missing camera uses screen");
            c.targetTexture=null; c.pixels=new Rect(); Screen.width=0;
            Check(!WorldToHud(c,new Vector3(0,0,1),out point) && point.x==0 && point.y==0,"zero viewport");
            string face=char.ConvertFromUtf32(0x1f680), name="abcdefgh"+face+"xyz";
            Check(FitHudLabel(null,9)==null && FitHudLabel("",9)=="","empty names");
            Check(FitHudLabel(name,9)=="abcdefgh…" && FitHudLabel(name,10)=="abcdefgh"+face+"…","cut inside / after surrogate pair");
            Check(FitHudLabel("0123456789"+face+"z")=="0123456789…" && FitHudLabel("x",0)=="…","default limit and zero");
            Check(object.ReferenceEquals(name,FitHudLabel(name,name.Length)),"untrimmed label reused");
        }
        private static void NativeAndRows()
        {
            Ready(); var a=Host(); var b=Host(); var ui=GameUIRoot.Instance;
            var heart=new dfPanel { rect=new Rect(110,88,120,15) };
            var blank=new dfSprite { rect=new Rect(115,112,35,15) };
            ui.heartControllers=new GameUIHeartController[]{null,new GameUIHeartController{panel=heart}};
            ui.blankControllers=new GameUIBlankController[]{null,new GameUIBlankController{extantBlanks=new dfSprite[]{null,blank}}};
            ui.p_playerKeyLabel=new dfControl{Parent=new dfControl{rect=new Rect(112,130,60,12)}};
            ui.p_playerCoinLabel=new dfControl{Parent=new dfControl{rect=new Rect(111,142,70,12)}};
            ui.p_specialKeySprite=new dfControl{Parent=new dfControl{rect=new Rect(120,154,20,16)}};
            float bottom; Check(a.NativeHealthBottom(out bottom) && bottom==170 && heart.reads==1 && blank.reads==1,"all native controls measured");
            Rect column=new Rect(92,80,160,520);
            for(int i=0;i<7;i++) {
                var ctl=new dfControl{rect=new Rect(95,280,20,10)};
                switch(i) {
                    case 0:ctl.IsVisible=false;break; case 1:ctl.enabled=false;break; case 2:ctl.gameObject.activeInHierarchy=false;break;
                    case 3:ctl.Opacity=0;break; case 4:ctl.rect.width=1;break; case 5:ctl.rect.height=1;break; case 6:ctl.rect.x=252;break;
                }
                IncludeNativeHudBottom(ctl,column,ref bottom);
                Check(bottom==170 && ctl.reads==(i<4?0:1),"ignored control "+i);
            }
            a.verboseLogs=true; Color before=GUI.color; a.DrawTeamVitals();
            Check(GUI.paints.Count==13 && a.teamVitalsLayout.VisiblePingMask==5 && a.TeamVitalsBottom()==180 && a.teamVitalsBottom==180,"two admitted rows");
            RectIs(GUI.paints[0].rect,92,176,100,19,"native bottom + 6");
            RectIs(GUI.paints[1].rect,192,176,56,19,"latency column");
            RectIs(GUI.paints[2].rect,92,195,76,6,"health background");
            RectIs(GUI.paints[3].rect,92,195,38,6,"half health");
            RectIs(GUI.paints[4].rect,192,189,60,18,"value column");
            RectIs(GUI.paints[5].rect,92,204,4,4,"first armor"); RectIs(GUI.paints[7].rect,104,204,4,4,"last armor");
            RectIs(GUI.paints[8].rect,92,218,100,19,"second row");
            Check(GUI.paints[0].text=="P1" && GUI.paints[8].text=="P3 abcdefgh…" && GUI.paints[9].text=="303ms","labels and authoritative pings");
            Check(GUI.paints[1].text=="--" && GUI.paints[0].ink.Equals(new Color(.50f,.95f,.45f)) && GUI.paints[9].ink.Equals(new Color(1,.45f,.4f)) && GUI.color.Equals(before),"P1 green, latency inks and GUI restore");
            Check(a.logs.Count==1 && a.logs[0].Contains("s0=-- s1=-- s2=303ms s3=-- visible=5 own=0"),"visible ping snapshot after last row");
            Check(GUI.paints[0].style.fontSize==12 && GUI.paints[1].style.fontSize==11 && GUI.paints[4].style.fontSize==11,"style sizes");
            string cached=GUI.paints[8].text; GUI.paints.Clear(); Time.unscaledTime=5.99f; a.DrawTeamVitals();
            Check(object.ReferenceEquals(cached,GUI.paints[8].text) && a.logs.Count==1,"stable label and probe throttle");
            Check(!object.ReferenceEquals(a.hudState,b.hudState) && !object.ReferenceEquals(a.teamVitalsLayout,b.teamVitalsLayout) &&
                !object.ReferenceEquals(a.hudState.teamRowText,b.hudState.teamRowText) && !object.ReferenceEquals(a.hudState.pingRowText,b.hudState.pingRowText),
                "two plugin owners");
            b.IsClient=true; b.mySlot=3; b.remotePlayers.Clear(); GUI.paints.Clear(); b.DrawTeamVitals();
            Check(b.teamVitalsLayout.VisiblePingMask==8 && b.TeamVitalsBottom()==138 && b.hudState.pingRowText[2]==null &&
                a.teamVitalsLayout.VisiblePingMask==5 && a.TeamVitalsBottom()==180,"independent client rows/cache/layout");
            b.mySlot=0; GUI.paints.Clear(); b.DrawTeamVitals();
            Check(b.teamVitalsLayout.VisiblePingMask==0 && b.TeamVitalsBottom()==0 && GUI.paints.Count==0,"unassigned client clears previous panel");
            a.remotePlayers.Remove(2); GUI.paints.Clear(); Time.unscaledTime=6; a.DrawTeamVitals();
            Check(a.teamVitalsLayout.VisiblePingMask==1 && a.logs.Count==2 && a.logs[1].Contains("s2=-- s3=-- visible=1"),"departed row not in mask or visible ping log");
            GUIStyle oldStyle=b.hudState.teamNameStyle; Screen.height=3000;
            Check(a.HudScale()==2.25f && a.hudState.teamNameStyle==null && a.hudState.teamLatencyStyle==null && object.ReferenceEquals(b.hudState.teamNameStyle,oldStyle),"scale cap and per-instance invalidation");
        }
        private static void FourSeatInks()
        {
            Ready(); var p=Host();
            p.playerVitals.Add(1,new PlayerVitals {health=4,maximum=4}); p.remotePlayers.Add(3,new object());
            p.DrawTeamVitals();
            string[] labels={"P1","P2","P3 abcdefgh…","P4"};
            Color[] expected={new Color(.50f,.95f,.45f),new Color(.40f,.90f,1f),
                              new Color(1f,.85f,.30f),new Color(1f,.45f,.70f)};
            for(int i=0;i<labels.Length;i++) {
                int hits=0;
                foreach(var paint in GUI.paints) if(paint.text==labels[i] && paint.ink.Equals(expected[i])) hits++;
                Check(hits==1,"painted slot color for P"+(i+1));
            }
        }
        private static void DocksAndGuards()
        {
            Ready(); var a=Host(); GameManager.Instance.MainCameraController.Camera.pixels=new Rect(0,0,800,600);
            a.DrawTeamVitals(); RectIs(GUI.paints[0].rect,12,108,100,19,"no native measurement fallback");
            a.cfgTeamHudDock=new Config<string>("TopRight"); a.cfgTeamHudOffsetX=new Config<float>(-190); a.cfgTeamHudOffsetY=new Config<float>(-40);
            a.versionBadgeTailState.Width=225; a.versionBadgeTailState.hudCornerShift=14; GUI.paints.Clear(); a.DrawTeamVitals();
            RectIs(GUI.paints[0].rect,438,66,100,19,"badge overhang after horizontal offset");
            a.versionBadgeTailState.placement=1; GUI.paints.Clear(); a.DrawTeamVitals();
            RectIs(GUI.paints[0].rect,438,0,100,19,"outside clock and badge elsewhere");
            a.cfgTeamHudDock.Value="BottomLeft"; a.cfgTeamHudOffsetX.Value=0; a.cfgTeamHudOffsetY.Value=0; GUI.paints.Clear(); a.DrawTeamVitals();
            RectIs(GUI.paints[0].rect,12,504,100,19,"bottom-left"); Check(a.TeamVitalsBottom()==0,"no drop-card displacement for bottom dock");
            a.cfgTeamHudDock.Value="bottomright"; a.cfgTeamHudOffsetX.Value=999; a.cfgTeamHudOffsetY.Value=999; GUI.paints.Clear(); a.DrawTeamVitals();
            RectIs(GUI.paints[0].rect,640,516,100,19,"clamp panel to viewport");
            a.cfgTeamHudDock.Value="another dock"; a.cfgTeamHudOffsetX.Value=0; a.cfgTeamHudOffsetY.Value=0; a.hasLockedFloorDifficulty=true; a.blankCap="CAP"; GUI.paints.Clear(); a.DrawTeamVitals();
            Check(GUI.paints[0].text=="EN3 · 2P" && GUI.paints[1].text=="CAP","badge and cap order"); RectIs(GUI.paints[2].rect,12,148,100,19,"both optional rows counted");
            for(int mask=0;mask<32;mask++) {
                GameManager.Instance.IsPaused=(mask&1)!=0; a.personalPauseActive=(mask&2)!=0; Minimap.Instance.IsFullscreen=(mask&4)!=0;
                AmmonomiconController.Instance.IsOpen=(mask&8)!=0; AmmonomiconController.Instance.IsOpening=(mask&16)!=0;
                Check(a.IsBlockingOverlayUiOpen()==(mask!=0),"overlay mask "+mask);
            }
            for(int i=0;i<17;i++) {
                Ready(); var p=Host(); var gm=GameManager.Instance; var ui=GameUIRoot.Instance;
                p.teamVitalsLayout.MarkPingRowVisible(3); p.teamVitalsLayout.PublishPanelBottom(true,321);
                switch(i) {
                    case 0:p.sessionStarted=false;break; case 1:GameManager.HasInstance=false;break; case 2:p.playerVitals.Clear();break;
                    case 3:GameManager.Instance=null;break; case 4:gm.IsFoyer=true;break; case 5:gm.IsLoadingLevel=true;break;
                    case 6:GameManager.IsBossIntro=true;break; case 7:gm.IsPaused=true;break; case 8:p.settlementVisible=true;break;
                    case 9:p.gameOverRequested=true;break; case 10:GameUIRoot.HasInstance=false;break; case 11:GameUIRoot.Instance=null;break;
                    case 12:ui.visible=false;break; case 13:ui.Manager=null;break; case 14:ui.Manager.enabled=false;break;
                    case 15:ui.Manager.RenderCamera=null;break; case 16:ui.Manager.RenderCamera.enabled=false;break;
                }
                p.DrawTeamVitals(); Check(GUI.paints.Count==0 && p.teamVitalsLayout.VisiblePingMask==0 && p.TeamVitalsBottom()==0,"draw guard clears height/mask "+i);
            }
        }
        public static int RunHudW1708()
        {
            checks=0; ProjectionAndNames(); NativeAndRows(); FourSeatInks(); DocksAndGuards();
            const BindingFlags instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            var plugin=typeof(EtgMultiplayerPlugin); var layout=typeof(TeamHudPresentation.TeamVitalsLayoutCore);
            Check(plugin.GetField("hudState",instance).IsInitOnly && plugin.GetField("teamVitalsLayout",instance).IsInitOnly &&
                !plugin.GetProperty("teamVitalsBottom",instance).CanWrite && !layout.GetProperty("Bottom",instance).CanWrite &&
                !layout.GetProperty("VisiblePingMask",instance).CanWrite,"read-only owners/getters and reflection name");
            Check(typeof(TeamHudPort).IsValueType && typeof(TeamHudPresentation).GetFields(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).Length==0,"value port and no shared HUD fields");
            return checks;
        }
    }
}
'@

$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    $hudTree
    Tree $hostSlice 'MinimapDockDrop.HUD.cs'
    Tree (Read-Source 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerTeamHudRowText.cs') 'TeamHudRowText.cs'
    Tree (Read-Source 'Gameplay/ItemsAndOther/UI/EtgMultiplayerOverlayGateRules.cs') 'OverlayGateRules.cs'
    Tree (Read-Source 'Presentation/EtgMultiplayerHudCorner.cs') 'HudCorner.cs'
    Tree $fixture 'HudFixture.cs'
)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' |
    ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$assembly = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1708HudChecks',$trees,$refs,$options)
$stream = [IO.MemoryStream]::new()
try {
    $emit = $assembly.Emit($stream)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $probe = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $n = $probe.GetMethod('RunHudW1708').Invoke($null,$null)
    "PASS W17-08: $n HUD checks; production service + host adapters, C# 5 in memory; Unity/Mono not run"
} finally { $stream.Dispose() }
