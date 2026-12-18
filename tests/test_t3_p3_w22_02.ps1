#requires -Version 7
# Exercise real lobby control methods without Unity, game assets, or on-disk test output.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
function ReadTree($file) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root $file)), $options)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad) { throw ($bad -join [Environment]::NewLine) }
    $tree.GetRoot()
}
$s = ReadTree 'src/Session/EtgMultiplayerLobbyPresentation.cs'
$h = ReadTree 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerBrowserUi.cs'
$types = $s.Members[0].Members
if (($types.Identifier.Text -join ',') -cne 'LobbyMenuButton,LobbyChromePresentation' -or $types[1].Modifiers.ToString() -cne 'internal sealed') { throw 'Unexpected exit-file ownership' }
$usingLines=@($h.Usings | ForEach-Object ToString)
$expected=@('using System;', 'using System.Collections.Generic;', 'using UnityEngine;', 'using RoomBrowserNative = EtgMultiplayer.EtgMultiplayerPlugin.RoomBrowserHost;', 'using RoomBrowserDisplay = EtgMultiplayer.EtgMultiplayerPlugin.BrowserUiDisplayState;')
if (($usingLines -join '|') -cne ($expected -join '|')) { throw 'Host aliases or import order changed' }
$metrics=(ReadTree 'src/Diagnostics/EtgMultiplayerLobbyMetrics.cs').Members[0].Members
$browser = $h.Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'RoomBrowserPresentation' }
$manager = $browser.Members | Where-Object { $_.Identifier.Text -ceq 'BrowserControlsManager' }
$facade = (ReadTree 'src/Session/EtgMultiplayerLifecycle.cs').Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
if (-not $manager -or -not $facade) { throw 'Missing browser manager or host bridge' }
$bridge = $facade.Members | Where-Object { $_.Identifier.Text -ceq 'lobbyChrome' }
if ($bridge.ToString() -notmatch 'browserControls\.Chrome\(') { throw 'Presenter must follow existing per-plugin browser manager' }
$managerMembers = $manager.Members | Where-Object {
    $_.Identifier.Text -ceq 'Chrome' -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.Text -ccontains 'chrome')
}
$fixtures = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
namespace EtgMultiplayer {
public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);} }
public struct Vector3 { public static Vector3 zero; public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;} public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);} public static Vector3 operator *(Vector3 a,float b){return new Vector3(a.x*b,a.y*b,a.z*b);} }
public struct Color32 { public byte r,g,b;public int Id; public Color32(int r,int g,int b,int a){Id=r;this.r=(byte)r;this.g=(byte)g;this.b=(byte)b;} public static implicit operator Color(Color32 c){return new Color {Id=c.Id};} }
public struct Color { public int Id; public static Color white,clear;public static implicit operator Color32(Color c){return new Color32(c.Id,0,0,255);} }
public static class UiTheme { public static Color32 Ink,Muted,BrassBright,Crimson,Mint,Sky,Faint,Surface,Band,Line,Backdrop,BrassDeep,BrassHover,BrassPressed,Copper,CrimsonDeep,Disabled,SurfaceHover,SurfaceRaised; public static Color32 Border=new Color32(9,0,0,0),Brass=new Color32(8,0,0,0); }
public static class Mathf { public static float Max(float a,float b){return Math.Max(a,b);} public static float Min(float a,float b){return Math.Min(a,b);}public static int RoundToInt(float a){return (int)Math.Round(a);}public static float Round(float a){return (float)Math.Round(a);} }
public class Texture{} public class Texture2D : Texture { public static readonly Texture2D whiteTexture=new Texture2D(); }
public enum dfPivotPoint { TopLeft }
public static class F { public static Vector3 TransformToUpperLeft(this dfPivotPoint p,Vector2 s){return new Vector3();} }
public enum TextAlignment{Center,Left}
public enum dfTextScaleMode{None} public enum dfVerticalAlignment{Middle}
public class dfAtlas{} public class Screen{public static int height=720;}public struct Rect{public Rect(float x,float y,float w,float h){}}
public class dfGUIManager{public Vector2 GetScreenSize(){return new Vector2(1280,720);}}
public class RectOffset:PaddingSpec{public RectOffset(int l,int r,int t,int b){left=l;top=t;horizontal=l+r;vertical=t+b;}}
public class PaddingSpec { public int left,top,horizontal,vertical; }
public class TransformSpec { public object localToWorldMatrix; }
public class dfControl {
    internal dfPanel Root; public dfGUIManager GUIManager=new dfGUIManager(); public string name; public Vector3 RelativePosition; public Vector2 Size;
    public bool IsVisible=true, HasFocus, CanFocus,IsInteractive; public dfPivotPoint Pivot; public Color Color;
    public float Width {get{return Size.x;}} public float Height {get{return Size.y;}}
    public void BringToFront(){} public void SendToBack(){Root.Controls.Remove(this);Root.Controls.Insert(0,this);}
}
public class dfPanel:dfControl {
    public List<dfControl> Controls=new List<dfControl>();
    public T AddControl<T>() where T:dfControl,new(){T c=new T(); c.Root=this; Controls.Add(c); return c;}
}
public class dfTextureSprite:dfControl { public Color DisabledColor;public Texture Texture; }
public class dfLabel:dfControl { public string Text,Tooltip;public dfTextScaleMode TextScaleMode; public bool AutoSize,Shadow,ProcessMarkup,WordWrap; public Color ShadowColor;public Vector2 ShadowOffset; public TextAlignment TextAlignment; public Font Font; public float TextScale; }
public class Font { public int FontSize=16;public bool IsValid=true; public object Material; public dfFontRendererBase ObtainRenderer(){return new dfFontRendererBase();} }
public class dfFontRendererBase:IDisposable { public float TextScale,PixelRatio,Opacity; public Vector2 MaxSize; public TextAlignment TextAlign;
public bool ProcessMarkup, WordWrap; public Color DefaultColor; public Vector3 VectorOffset; public void Dispose(){}
public float[] GetCharacterWidths(string s){float[] w=new float[s.Length];for(int i=0;i<w.Length;i++)w[i]=s[i]=='.'?1:2;return w;}
public Vector2 MeasureString(string s){return new Vector2(s.Length*2,5);} public void Render(string s,dfRenderData d){} }
public class dfRenderData { public int Released;public object Material,Transform;public static dfRenderData Obtain(){return new dfRenderData();} public void Clear(){} public void Release(){Released++;} }
public class dfList<T>:List<T> {public int Released; public static dfList<T> Obtain(){return new dfList<T>();}public void Release(){Released++;}}
public interface IDFMultiRender{}
public class dfButton:dfControl {
 public string Text,Tooltip,BackgroundSprite,HoverSprite,PressedSprite,FocusSprite,DisabledSprite;
 public dfAtlas Atlas;public Color NormalBackgroundColor,HoverBackgroundColor,FocusBackgroundColor,PressedBackgroundColor,DisabledColor;
 public dfVerticalAlignment VerticalAlignment; public dfTextScaleMode TextScaleMode;public bool Shadow;
 readonly List<dfControl> children=new List<dfControl>();
 public T AddControl<T>() where T:dfControl,new(){T c=new T();children.Add(c);return c;}
 public T Find<T>(string n) where T:dfControl{foreach(var c in children)if(c.name==n)return c as T;return null;}
 public string text;public bool isControlInvalidated=true,IsEnabled=true,ContainsMouse; public enum ButtonState{Normal,Pressed} public ButtonState state;
 public Font Font=new Font();public float TextScale;public PaddingSpec Padding=new PaddingSpec();public TextAlignment TextAlignment;public TransformSpec transform=new TransformSpec();
 public Color DisabledTextColor,PressedTextColor,FocusTextColor,HoverTextColor,TextColor; public readonly dfList<dfRenderData> Borrowed=dfList<dfRenderData>.Obtain();
 public dfList<dfRenderData> RenderMultiple(){if(text!="")throw new Exception("background borrowed with glyph text");return Borrowed;}
 public float PixelsToUnits(){return 1;}public float CalculateOpacity(){return 1;}public int BaseDestroy;public virtual void OnDestroy(){BaseDestroy++;}
}
public class dfTextbox:dfControl{public dfAtlas Atlas=new dfAtlas();public Color CursorColor,TextColor,SelectionBackgroundColor;public float TextScale;public Font Font=new Font();public string Text;public bool ReadOnly;}
public enum SteamRoomVisibility{Unselected,Public,Friends}
public static class SteamRoomText{public static string Clean(string s,int max){return s==null?"":s.Trim();}}
public static class SteamRoster{public static string FitDisplayWidth(string s,int n){return s.Length<=n?s:s.Substring(0,n);}}
internal class EtgMultiplayerPlugin { internal struct LobbyChromePort {
 internal dfPanel Menu; internal dfTextbox Address,RoomName;internal dfLabel AddressLabel,Status,Title,SteamStatus;
 internal dfButton Back,BrowserJoin,Start,Create,Host,Connect,MidRunJoin,Join,Reconnect,ContinueHost,SteamHost,SteamJoin,Browse,Public,Friends;
 internal bool IsConnecting,IsJoin,IsCreate,IsChoose,IsBrowser,IsBoard,IsClient,HasSteamLobby,UsesUdp,SteamAvailable,FriendDirectory,AllowsMidRunJoin,CreatingLobby,NeedsRepair,Sockets;
 internal float BadgeWidth;internal string LinkProblem;internal SteamRoomVisibility Visibility;
 internal string Text(string en,string zh){return en;}internal float Scale(Vector2 s){return 1;}
 internal void LayoutBoard(LobbyLayout p,float r,Vector2 screen,float s){}internal void LayoutBrowser(LobbyLayout p,float r,Vector2 screen,float s){}
 internal void MatchLayer(dfControl c){}internal void UpdateBrowser(){}internal void SetBadgeSlot(Rect r){}
 internal LobbyChromePresentation.Frame RuleCard {get{return null;}}
 internal LobbyChromePresentation.Frame Frame(string n,Color32 e,Color32 f,bool v){return new LobbyChromePresentation.Frame(Menu,n,e,f,v);}
 internal Texture2D Sprite(string n,bool b){return null;} internal dfLabel Label(string n){var l=Menu.AddControl<dfLabel>();l.name=n;return l;}
 internal dfButton CreateDirectTab(string n){var b=Menu.AddControl<dfButton>();b.name=n;return b;}internal dfButton CreateRoomIdButton(string n){return CreateDirectTab(n);}
}}
'@
$checks=@'
public static class W22ChromeChecks {
 static void Must(bool ok,string what){if(!ok)throw new Exception(what);}
 static int Index(dfPanel p,string n){return p.Controls.FindIndex(delegate(dfControl c){return c.name==n;});}
 static void Build(LobbyChromePresentation p){p.LayoutMenuPresentation();}
 static EtgMultiplayerPlugin.LobbyChromePort Port(dfPanel root){
  var p=new EtgMultiplayerPlugin.LobbyChromePort { Menu=root,Title=new dfLabel(),Status=new dfLabel(),AddressLabel=new dfLabel(),SteamStatus=new dfLabel(),Address=new dfTextbox(),RoomName=new dfTextbox(),IsChoose=true };
  p.Back=new dfButton();p.BrowserJoin=new dfButton();p.Start=new dfButton();p.Create=new dfButton();p.Host=new dfButton();p.Connect=new dfButton();p.MidRunJoin=new dfButton();p.Join=new dfButton();p.Reconnect=new dfButton();p.ContinueHost=new dfButton();p.SteamHost=new dfButton();p.SteamJoin=new dfButton();p.Browse=new dfButton();p.Public=new dfButton();p.Friends=new dfButton();return p;
 }
 public static void Run() {
  dfPanel a=new dfPanel(), b=new dfPanel(); var ma=new Manager(); var mb=new Manager();
  var ap=Port(a);var bp=Port(b);bp.IsChoose=false;bp.IsBrowser=true;
  var first=ma.Chrome(ap);var second=mb.Chrome(bp);
  Must(first==ma.Chrome(ap)&&first!=second,"per-plugin manager identity");
  Build(first); Build(second); int count=a.Controls.Count;var unrelated=second.HeaderRule;
  Must(count>20&&b.Controls.Count==count&&ap.Host.Text=="HOST ROOM"&&bp.BrowserJoin.Text==null&&first.SearchRing.IsVisible!=second.SearchRing.IsVisible,"two builds, distinct navigation views"); Build(first); Must(a.Controls.Count==count,"duplicate controls");
  Must(Index(a,"EtgmDecorBackground")==0 && Index(a,"EtgmDecorListFrameEdge")<Index(a,"EtgmDecorListFrameFill")&&Index(a,"EtgmDecorListFrameFill")<Index(a,"EtgmDecorListFrameRivet0")&&Index(a,"EtgmDecorDetailFrameRivet3")<Index(a,"EtgmDecorSearchRing"),"stack order");
  for(int i=0;i<2;i++){var old=first.HeaderRule;first.ClearForRebuild();a.Controls.Clear();Build(first);Must(first.HeaderRule!=old&&first.HeaderRule.Root==a&&a.Controls.Count==count&&second.HeaderRule==unrelated&&b.Controls.Count==count,"rebuild isolation");}
  var box=new dfControl {RelativePosition=new Vector3(10,20,0),Size=new Vector2(30,40),HasFocus=true};
  LobbyChromePresentation.LobbySyncRing(first.SearchRing,box,2);
  Must(first.SearchRing.RelativePosition.x==8&&first.SearchRing.RelativePosition.y==18&&first.SearchRing.Size.x==34&&first.SearchRing.Size.y==44&&first.SearchRing.Color.Id==UiTheme.Brass.Id,"focus ring");
  box.HasFocus=false;box.IsVisible=false;LobbyChromePresentation.LobbySyncRing(first.SearchRing,box,2);Must(!first.SearchRing.IsVisible&&first.SearchRing.Color.Id==UiTheme.Border.Id&&second.SearchRing.IsVisible,"blur/isolation");
  LobbyChromePresentation.LobbyPlaceFrame(first.ListFrame,2,3,20,24,2);Must(first.ListFrame.Edge.Size.x==40&&first.ListFrame.Fill.Size.x==36&&first.ListFrame.Rivets[3].RelativePosition.x==38,"frame geometry");
  var label=new dfLabel{Font=new Font(),Size=new Vector2(9,1)};Must(LobbyChromePresentation.FitLobbyLabel(label,"abcdef")=="abc..."&&label.Tooltip=="abcdef","label fitting");label.Size=new Vector2(12,1);Must(LobbyChromePresentation.FitLobbyLabel(label,"abcdef")=="abcdef","exact fit");label.Font=null;Must(LobbyChromePresentation.FitLobbyLabel(label,"")=="","empty");
  var btn=new LobbyMenuButton();var borrowed=new dfRenderData();btn.Borrowed.Add(borrowed);btn.text="Join";var list=btn.RenderMultiple();Must(list.Count==2&&list[0]==borrowed&&btn.text=="Join","render composition");
  var glyph=list[1];var same=btn.RenderMultiple();Must(same==list&&same[1]==glyph,"glyph reuse");btn.OnDestroy();Must(glyph.Released==1&&list.Released==1&&borrowed.Released==0&&btn.Borrowed.Released==0&&btn.BaseDestroy==1,"borrowed buffer ownership");
 }
}
}
'@
$code=$fixtures+[Environment]::NewLine+(($metrics | ForEach-Object ToFullString) -join [Environment]::NewLine)+[Environment]::NewLine+
    (($types | ForEach-Object ToFullString) -join [Environment]::NewLine)+[Environment]::NewLine+'internal sealed class Manager {'+[Environment]::NewLine+
    (($managerMembers | ForEach-Object ToFullString) -join [Environment]::NewLine)+'}'+[Environment]::NewLine+$checks
Add-Type -TypeDefinition $code -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.W22ChromeChecks]::Run()
'PASS W22-02: C# 5 lifecycle, separate UI roots, rebuild, label fit, frame/ring layout and render ownership'
