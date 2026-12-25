#requires -Version 7.0
# C# 5 in memory. The presentation, plugin adapters, native menu wiring and directory
# revalidation are production code; dfGUI, the clock and the Steam endpoint are local doubles.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
function Tree([string]$code, [string]$label) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $opts, $label)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors) { throw ($errors -join [Environment]::NewLine) }
    return $tree
}
$roots = @{}
function FileTree([string]$file) {
    if (!$roots.ContainsKey($file)) { $roots[$file] = Tree ([IO.File]::ReadAllText((Join-Path $src $file))) $file }
    return $roots[$file]
}
function Decl([string]$file, [string]$name) {
    $types = @((FileTree $file).GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($types.Count -ne 1) { throw "$file expected type $name" }
    return $types[0]
}
function Members($type, [string[]]$names) {
    $seen = @{}
    foreach ($n in $names) {
        $nodes = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $n -or ($_.Declaration.Variables.Identifier.ValueText -ccontains $n)
        })
        if (!$nodes.Count) { throw "Missing actual $($type.Identifier).$n" }
        foreach ($node in $nodes) { $seen[$node.SpanStart] = $node }
    }
    return ($seen.Values | Sort-Object SpanStart | ForEach-Object ToString) -join [Environment]::NewLine
}
function Project([string]$file, [string]$type, [string[]]$names, [string]$extra = '') {
    $tree = FileTree $file
    $t = Decl $file $type
    $usings = ($tree.GetRoot().Usings | ForEach-Object ToString) -join [Environment]::NewLine
    $body = Members $t $names
    $trees.Add((Tree "$usings`nnamespace EtgMultiplayer { $($t.Modifiers) class $type { $body`n$extra`n} }" "$file#$type"))
}
$ui = 'Gameplay/ItemsAndOther/UI/EtgMultiplayerBrowserUi.cs'
$guard = 'Gameplay/ItemsAndOther/UI/EtgMultiplayerBackgroundInputGuard.cs'
$menu = 'Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs'
$lobby = 'Session/EtgMultiplayerLobbyPresentation.cs'
$directory = 'Networking/EtgMultiplayerSteamDirectory.cs'
$p = 'EtgMultiplayerPlugin'
$presentation = Decl $ui 'RoomBrowserPresentation'
if ($presentation.Modifiers.ToString() -cne 'internal static' -or (FileTree $ui).GetRoot().Members[0].Members.Count -ne 1) { throw 'Browser owner' }
foreach ($f in $ui, 'Diagnostics/EtgMultiplayerLobbyMetrics.cs', 'Networking/SteamRoomListing.cs',
    'Gameplay/ItemsAndOther/UI/EtgMultiplayerNetworkMenuJoinViewCore.cs', 'Networking/EtgMultiplayerJoinClockCore.cs') {
    $trees.Add((FileTree $f))
}
Project $guard $p @('BrowserUiDisplayState','browserControls','browserUiDisplayState','browserJoin','EnsureBrowserControls',
    'SetBrowserControlsVisible','LayoutBrowser','UpdateBrowser','SelectBrowserRow','ClearBrowserPresentation','RoomBrowserHost')

# Use the original five row callbacks (including their view guard and captured ordinal).
$create = (Decl $menu $p).Members | Where-Object { $_.Identifier.ValueText -ceq 'CreateNativeNetworkMenu' }
$rows = @($create.Body.Statements | Where-Object {
    $_.ToString().StartsWith('networkSteamRoomRows =') -or
    ($_.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::ForStatement -and $_.Condition.ToString().Contains('networkSteamRoomRows.Length'))
})
if ($rows.Count -ne 2) { throw 'Row creation/selection not found' }
Project $menu $p @('NetworkMenuView','networkMenuView','networkMainMenu','networkMenu','networkMenuJoinView','networkAddressInput',
    'networkMenuBackFrame','connectionFromBrowser','browserCreatingRoom','BackFromNetworkMenu',
    'networkSteamStatus','networkSteamCreateButton','networkSteamRoomRows','networkSteamRoomNameInput','MenuText','joinClock',
    'ApplyNetworkMenuTextScale','CreateNetworkMenuButton','CreateNetworkMenuLabel','PanelDesignWidth','PanelDesignHeight',
    'PanelLayoutScale','CloseNativeNetworkMenu','ClearNativeNetworkMenu') ("private void MountRows() {" + (($rows | ForEach-Object ToString) -join [Environment]::NewLine) + "}")
Project $directory 'SteamRoomText' @('Clean')
$directoryHost = 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs'
$dirOwner = Decl $directoryHost $p
$dirPort = ($dirOwner.Members | Where-Object { $_.Identifier.ValueText -ceq 'SteamDirectoryHost' })
$portBody = Members $dirPort @('owner','SteamDirectoryHost','Text','Join','DirectoryJoinAccepted')
Project $directoryHost $p @('SteamDirectoryTailState','directoryBusy','directoryNearby','directoryFriends','directoryOnlyCompatible','directoryOnlyJoinable',
    'directoryError','directoryJoinTarget','directoryCompletedAt','directoryCompletedClock','directoryRevision','directoryStale',
    'steamDirectoryVisibility','JoinDirectoryRoom','CancelSteamDirectory','TickSteamDirectory') ("internal struct SteamDirectoryHost {" + $portBody + '
    internal EtgMultiplayerPlugin FixtureOwner { get { return owner; } }
    internal FixtureDisposition Disposition { get { return new FixtureDisposition(); } }
} internal sealed class FixtureDisposition { internal string Error = "fixture join error"; }')
$trees.Add((FileTree 'Networking/EtgMultiplayerSteamRoomDirectoryVisibilityCore.cs'))
$trees.Add((Tree ('namespace EtgMultiplayer { ' + (Decl $directory 'SteamRoomVisibility').ToString() + ' }') 'SteamRoomVisibility'))
Project $directory 'SteamDirectoryCoordinator' @('port','SteamDirectoryCoordinator','directoryRooms','DirectoryBusy','DirectoryFriends',
    'DirectoryOnlyJoinable','DirectoryOnlyCompatible','DirectoryNearby','directoryError','directoryCompletedAt','directoryCompletedClock',
    'directoryRevision','directoryStale','DirectoryError','DirectoryJoinTarget','DirectoryCompletedAt','DirectoryCompletedClock','DirectoryRevision',
    'DirectoryStale','steamDirectoryVisibility','steamDirectoryTailState','JoinDirectoryRoom','OnDirectoryData','CancelSteamDirectory',
    'ExpireDirectoryJoin','TickSteamDirectory','directoryRefreshAt') @'
    internal void FixtureReply(LobbyDataUpdate_t data) { OnDirectoryData(data); }
    internal void FixtureBumpRevision() { directoryRevision++; }
    internal void FixtureSetBusy(bool busy) { DirectoryBusy = busy; }
    internal void FixtureSetStale() { directoryStale=true;directoryCompletedAt=0;directoryCompletedClock="12:34:56"; }
    private void EnsureDirectoryCallback() {}
    private SteamRoomListing ReadDirectoryRoom(ulong id) { return port.FixtureOwner.FixtureLatest; }
    private void RequestSteamDirectory(bool force) { port.FixtureOwner.FixtureRequest(force); }
    private void CompleteDirectory() {}
    private void FailDirectory(string reason) { throw new Exception(reason); }
'@
$lobbyHost = 'Session/EtgMultiplayerLifecycle.cs'
Project $lobbyHost $p @('LobbyInk','LobbyFrame','LobbyButtonKind','LobbyCheckState',
    'LobbyPlace','LobbyLine','LobbyPlaceRaw','LobbyPlaceFrame','LobbySyncRing','LobbyLabelMetrics','LobbyPixelsPerUnit',
    'LobbyLabelStyle','LobbyHeading','LobbyInputStyle','FitLobbyLabel','LobbyImage')
Project $lobby 'LobbyChromePresentation' @('host','LobbyChromePresentation','ButtonKind','CheckState','Frame','LobbyInk',
    'LobbyPlace','LobbyLine','LobbyPlaceRaw','LobbyPlaceFrame','LobbySyncRing','LobbyLabelMetrics','LobbyPixelsPerUnit',
    'LobbyLabelStyle','LobbyHeading','LobbyInputStyle','FitLobbyLabel','LobbyImage')
Project 'Presentation/EtgMultiplayerUiTheme.cs' 'UiTheme' @('Backdrop','Brass','BrassBright','BrassHover','Line','Border','Surface','SurfaceRaised',
    'Disabled','Ink','Muted','Mint','Crimson','Faint')
Project 'Networking/EtgMultiplayerSteamLobby.cs' 'SteamRoster' @('FitDisplayWidth','DisplayWidth')
Project 'Networking/EtgMultiplayerProtocol.cs' 'WireProtocol' @('CompatibilityRevision')
Project 'Networking/EtgMultiplayerTransport.cs' 'SteamTransportCapabilities' @('Sockets','LegacyP2P')
Project 'Networking/SteamGameBridge.cs' 'SteamGameBridge' @('InstallFailure')
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Steamworks;

namespace HarmonyLib { internal class FixtureNamespace { } }
namespace Dungeonator { internal class FixtureNamespace { } }
namespace EtgMultiplayerMod { internal class FixtureNamespace { } }
namespace UnityEngine {
    public class Object { public bool Destroyed; public static void Destroy(Object o) { o.Destroyed = true; } }
    public class GameObject : Object { }
    public class Texture : Object { }
    public class Texture2D : Texture { public static readonly Texture2D whiteTexture = new Texture2D(); public string Key; }
    public struct Color { public int Key; public static readonly Color white = new Color { Key = -1 }; }
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a) {this.r=r;this.g=g;this.b=b;this.a=a;}
        public static implicit operator Color(Color32 c) { return new Color {Key = c.r | (c.g << 8) | (c.b << 16)}; }
    }
    public struct Vector2 { public float x,y; public Vector2(float x,float y) {this.x=x;this.y=y;} }
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z) {this.x=x;this.y=y;this.z=z;} }
    public struct Rect { public Rect(float x,float y,float w,float h) {} }
    public class RectOffset { public int left,right,top,bottom; public RectOffset(int l,int r,int t,int b) {left=l;right=r;top=t;bottom=b;} }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Screen { public static int height=720; }
    public static class Mathf {
        public static int Clamp(int i,int lo,int hi) { return Math.Min(hi,Math.Max(lo,i)); }
        public static int Max(int a,int b) {return Math.Max(a,b);} public static float Max(float a,float b) {return Math.Max(a,b);}
        public static float Min(float a,float b) {return Math.Min(a,b);} public static float Round(float n) {return (float)Math.Round(n);}
        public static int RoundToInt(float n) {return (int)Math.Round(n);}
    }
    public enum TextAlignment { Left,Center }
}
public enum dfPivotPoint { TopLeft }
public enum dfVerticalAlignment { Middle }
public enum dfTextScaleMode { None }
public class dfAtlas {}
public class dfFontRendererBase : IDisposable {
    public float TextScale,PixelRatio; public Vector2 MaxSize; public bool ProcessMarkup,WordWrap;
    public float[] GetCharacterWidths(string s) { var w = new float[s.Length]; for(int i=0;i<w.Length;i++) w[i]=7f; return w; }
    public void Dispose() {}
}
public class dfFontBase {
    public int FontSize=16; public bool IsValid=true;
    public dfFontRendererBase ObtainRenderer() {return new dfFontRendererBase();}
}
public delegate void MouseEventHandler(dfControl sender, dfMouseEventArgs args);
public class dfMouseEventArgs {}
public class dfGUIManager {
    public static bool ModalStackContainsControl(dfPanel p) { return false; }
    public static void PopModalToControl(dfPanel p,bool flag) { }
    public Vector2 GetScreenSize() { return new Vector2(1280,720); }
}
public class dfControl {
    public dfPanel Parent; public GameObject gameObject = new GameObject(); public dfGUIManager GUIManager = new dfGUIManager();
    public string name,Text="",Tooltip; public Color Color,TextColor,ShadowColor; public RectOffset Padding = new RectOffset(0,0,0,0);
    public Vector2 Size,ShadowOffset; public Vector3 RelativePosition; public float Width {get{return Size.x;}} public float Height {get{return Size.y;}}
    public bool IsVisible=true,IsEnabled=true,IsInteractive=true,CanFocus,HasFocus,Shadow,AutoSize,WordWrap,ProcessMarkup;
    public dfPivotPoint Pivot; public TextAlignment TextAlignment; public dfTextScaleMode TextScaleMode;
    public dfFontBase Font = new dfFontBase(); public dfAtlas Atlas = new dfAtlas(); public float TextScale = 1f;
    public bool OnScreen { get {return IsVisible && !gameObject.Destroyed && (Parent == null || Parent.OnScreen);} }
}
public class dfPanel : dfControl {
    public readonly List<dfControl> Children = new List<dfControl>();
    public T AddControl<T>() where T:dfControl,new() { T c=new T(); c.Parent=this; Children.Add(c); return c; }
}
public class dfTextbox : dfControl {
    public int MaxLength; public bool SelectOnFocus; public string BackgroundSprite, SelectionSprite;
    public Color CursorColor,SelectionBackgroundColor;
}
public class dfButton : dfControl {
    public Color NormalBackgroundColor,FocusTextColor,HoverTextColor,PressedTextColor,DisabledTextColor; public dfVerticalAlignment VerticalAlignment;
    public event MouseEventHandler Click,GotFocus;
    public void Focus() {if(GotFocus!=null)GotFocus(this,null);}
    public int Listeners {get{return Click==null?0:Click.GetInvocationList().Length;}}
    public bool Press() {if(!OnScreen||!IsInteractive||!IsEnabled||Click==null)return false; InvokeRaw(); return true;}
    public void InvokeRaw() {if(Click!=null)Click(this,null);}
}
public class dfLabel : dfControl {}
public class dfTextureSprite : dfControl { public Texture Texture; }
public class MainMenuFoyerController {
    public GameObject gameObject = new GameObject(); public dfButton NewGameButton = new dfButton(), XboxLiveButton = new dfButton();
}
public static class AkSoundEngine { public static void PostEvent(string id,GameObject o) {} }
namespace Steamworks {
    internal struct CSteamID { internal ulong m_SteamID; internal CSteamID(ulong id){m_SteamID=id;} }
    internal struct LobbyDataUpdate_t {internal ulong m_ulSteamIDLobby; internal byte m_bSuccess;} internal struct LobbyMatchList_t {}
    internal class CallResult<T> { internal void Cancel(){} } internal class Callback<T> {internal void Unregister(){}}
    internal static class SteamMatchmaking {
        internal static readonly List<ulong> Requests = new List<ulong>(); internal static bool Available = true;
        internal static bool RequestLobbyData(CSteamID room) { Requests.Add(room.m_SteamID); return Available; }
    }
}
namespace EtgMultiplayer {
    public sealed class NetworkAddressTextbox : dfTextbox {}
    public sealed class LobbyMenuButton : dfButton {}
    internal static class LabelFont { internal static void Apply(dfLabel l,dfFontBase f) {l.Font=f;} }
    public partial class EtgMultiplayerPlugin {
        private readonly dfTextureSprite menuGate = new dfTextureSprite();
        private string steamAvailabilityReason="",steamError="";
        private string SteamAvailabilityDetail() {return "repair";}
        private static bool UiLanguageIsChinese() {return AppDomain.CurrentDomain.GetData("ETGM_UI_EN")==null;}
        private static string ActiveSteamTransportCapability {get{return SteamTransportCapabilities.Sockets;}}
        private const ushort RecoveryFormat=10;
        private string FormatDifficultyPresetLabel(byte b) {return "difficulty"+b;}
        private Texture2D LobbySprite(string n,bool browser) {if(!browser)throw new Exception("non-browser sprite");return new Texture2D{Key=n};}
        private void SetLobbyCheck(dfButton b,LobbyCheckState state,string text,bool enabled) {b.IsEnabled=enabled;b.Text=text;}
        private void LobbyActionStyle(dfButton b,LobbyButtonKind k,string sprite=null,bool browser=false,bool iconOnly=false) {}
        private sealed class Clearable {internal UnityEngine.Object networkInputMaterial;internal bool DirectoryVisible; internal void ClearForRebuild(){}internal void HideDirectory(){DirectoryVisible=false;}}
        private readonly Clearable menuTailState=new Clearable(),steamBoardCache=new Clearable(),lobbyChrome=new Clearable();
        internal struct LobbyChromePort {}
        private void SetNativeMenuButtonsVisible(bool v) {} private void ConfigureNetworkMenuEntry(MainMenuFoyerController m) {}
        private int forcedRequests,accepted; private SteamRoomListing latest; private string acceptedId;
        private void RequestSteamDirectory(bool force) { if(!force)throw new Exception("manual filter refresh must force"); forcedRequests++; }
        internal SteamRoomListing FixtureLatest {get{return latest;}}
        internal void FixtureRequest(bool force) {RequestSteamDirectory(force);}
        private readonly SteamDirectoryCoordinator steamDirectory;
        private List<SteamRoomListing> directoryRooms {get{return steamDirectory.directoryRooms;}}
        private SteamDirectoryTailState steamDirectoryTailState {get{return steamDirectory.steamDirectoryTailState;}}
        private dfTextureSprite menuHeaderRule,menuSearchRing;
        private LobbyFrame menuListFrame,menuDetailFrame;
        public EtgMultiplayerPlugin() { steamDirectory = new SteamDirectoryCoordinator(new SteamDirectoryHost(this)); }
        private bool BeginSteamJoinLobby(string id) {accepted++;acceptedId=id;return true;}
        private void SetNetworkMenuView(NetworkMenuView v) {networkMenuView=v;}
        private enum SteamLobbyPhase { Idle, CreatingLobby }
        private sealed class Lobby { internal SteamLobbyPhase Phase; }
        private readonly Lobby steamLobby = new Lobby();
        private int cancellations;
        private void LeaveSteamLobby(string reason) {
            Check(reason=="create-cancel" && networkMenuView==NetworkMenuView.SteamCreate,"cancel before changing view");
            cancellations++;
        }
        private bool TeamRoomOpen() {return true;}
        private void LeaveTeamRoom() {throw new Exception("unexpected team leave");}
        private void CancelPendingMenuJoin() {throw new Exception("unexpected connection teardown");}
        private void CancelCreation() {
            foreach(bool browser in new[]{false,true}) foreach(bool creating in new[]{false,true}) {
                Time.frameCount++;
                networkMenuView=NetworkMenuView.SteamCreate;
                browserCreatingRoom=browser;
                steamLobby.Phase=creating ? SteamLobbyPhase.CreatingLobby : SteamLobbyPhase.Idle;
                int before=cancellations;
                BackFromNetworkMenu(); BackFromNetworkMenu();
                Check(cancellations==before+(creating?1:0),"only cancel an in-flight creation once");
                Check(networkMenuView==(browser?NetworkMenuView.SteamBrowser:NetworkMenuView.Steam),"return to source once per frame");
            }
        }

        private int checks;
        private void Check(bool value,string label) { checks++; if(!value)throw new Exception(label); }
        private static SteamRoomListing Room(int i) {
            return new SteamRoomListing {Id=i.ToString(),Name=i==8?"Aurora":i==4?"moon Red":i==2?"Moon Blue":"Room "+i,
                Host="Host"+i, Members=i==11?4:1,Capacity=4,Compatible=i!=10,Joinable=i!=10&&i!=11,
                Mode="standard",DifficultyCode="2",Proto=WireProtocol.CompatibilityRevision};
        }
        private void Mount() {
            networkMenu = new dfPanel { Size=new Vector2(1280,720) };
            networkMenuJoinView.BindMainMenu(new MainMenuFoyerController());
            networkAddressInput=networkMenu.AddControl<dfTextbox>(); networkSteamCreateButton=networkMenu.AddControl<dfButton>();
            networkSteamBrowseButton=networkMenu.AddControl<dfButton>(); networkSteamStatus=networkMenu.AddControl<dfLabel>();
            menuSearchRing=networkMenu.AddControl<dfTextureSprite>(); menuHeaderRule=networkMenu.AddControl<dfTextureSprite>();
            MountRows(); networkMenuView=NetworkMenuView.SteamBrowser;
        }
        private void VerifyBuilt() {
            int initial=networkMenu.Children.Count;
            EnsureBrowserControls();
            var c=browserControls; var state=browserUiDisplayState;
            Check(networkMenu.Children.Count-initial==59 && state.browserCells.GetLength(0)==5 && state.browserCells.GetLength(1)==6,"exactly five rows, six cells and one widget set");
            var search=c.Search; var join=browserJoin; var cell=state.browserCells[0,0];
            EnsureBrowserControls(); EnsureBrowserControls();
            Check(networkMenu.Children.Count==initial+59 && search==c.Search && join==browserJoin && cell==state.browserCells[0,0],"repeated build does not replace or append");
            Check(search.MaxLength==48 && search.Atlas==networkAddressInput.Atlas && search.Font==networkMainMenu.NewGameButton.Font,"textbox host and limit");
            Check(!search.IsVisible && !join.IsVisible && !cell.IsVisible && !c.IconAt(0).IsVisible,"controls hidden until requested");
            foreach(dfButton b in new dfButton[] {c.Join,c.Previous,c.Next,c.Joinable,c.Compatible,c.Distance})
                Check(b.Listeners==1,"one callback: "+b.name);
            SetBrowserControlsVisible(true);
            LayoutBrowser(new LobbyLayout(1280,720),1080,new Vector2(1280,720),1f);
            UpdateBrowser();
        }
        private void PageAndFilter() {
            EnsureBrowserControls(); UpdateBrowser();
            Check(browserControls.Search==null && browserUiDisplayState.browserFiltered.Count==0,"no menu, no build/update");
            Mount(); for(int i=1;i<=12;i++) directoryRooms.Add(Room(i)); VerifyBuilt();
            var c=browserControls; var state=browserUiDisplayState; var cache=state.browserFiltered;
            Check(state.browserPageLabel.Text=="1 - 5 / 12" && !c.Previous.IsEnabled && c.Next.IsEnabled,"first page bounds");
            networkMenuView=NetworkMenuView.Choose; networkSteamRoomRows[1].Press();
            Check(state.browserSelectedId=="","row callback ignores other view"); networkMenuView=NetworkMenuView.SteamBrowser;
            c.Previous.InvokeRaw(); Check(c.Page==0,"previous cannot underflow");
            c.Next.Press(); UpdateBrowser(); networkSteamRoomRows[2].Press(); UpdateBrowser();
            Check(state.browserSelectedId=="8" && c.Details.Text.StartsWith("Aurora\n") && browserJoin.IsEnabled,"selection = page*5+row");
            Check(state.browserSelection.IsVisible && state.browserSelection.RelativePosition.y==networkSteamRoomRows[2].RelativePosition.y &&
                state.browserSelection.Size.x==3 && state.browserSelection.Size.y==networkSteamRoomRows[2].Height,"selection tracks live row bounds");
            c.Next.Press(); UpdateBrowser(); c.Next.InvokeRaw();
            Check(c.Page==2 && state.browserPageLabel.Text=="11 - 12 / 12" && !c.Next.IsEnabled && c.Previous.IsEnabled,"last partial page");
            for(int row=0;row<5;row++) Check(networkSteamRoomRows[row].IsVisible==(row<2) &&
                c.IconAt(row).IsVisible==(row<2) && state.browserCells[row,0].IsVisible==(row<2),"page tail visibility "+row);
            directoryRooms.Clear(); foreach(int i in new int[]{11,4,2,10,8,1})directoryRooms.Add(Room(i));
            steamDirectory.FixtureBumpRevision(); UpdateBrowser();
            Check(c.Page==1 && state.browserPageLabel.Text=="6 - 6 / 6" && !c.Next.IsEnabled,"shrinking directory clamps page");
            Check(state.browserSelectedId=="8" && c.Details.Text.StartsWith("Aurora\n") && !state.browserSelection.IsVisible,"ID survives reorder/objects replaced, not a row index");
            directoryRooms.RemoveAt(4); steamDirectory.FixtureBumpRevision(); UpdateBrowser();
            Check(c.Page==0 && state.browserPageLabel.Text=="1 - 5 / 5","clamp again at five");
            Check(c.Details.Text=="No room selected" && !state.browserSelection.IsVisible && !browserJoin.IsEnabled,"vanished selection is not a replacement row");
            int requests=SteamMatchmaking.Requests.Count; browserJoin.InvokeRaw();
            Check(SteamMatchmaking.Requests.Count==requests,"vanished room cannot start validation");
            directoryRooms.Add(Room(8)); UpdateBrowser();
            Check(cache.Count==5 && state.browserFilterRevision==directoryRevision,"cache not recomputed without revision/dirty/debounce");
            steamDirectory.FixtureBumpRevision(); UpdateBrowser();
            Check(cache.Count==6 && cache==state.browserFiltered && c.Details.Text.StartsWith("Aurora\n"),"returning selected ID resolves against refreshed objects");
            networkSteamRoomRows[3].Press(); UpdateBrowser(); browserJoin.InvokeRaw();
            Check(state.browserSelectedId=="10" && networkSteamRoomRows[3].IsEnabled && !browserJoin.IsEnabled &&
                SteamMatchmaking.Requests.Count==requests,"incompatible row inspectable; no join even on raw callback");

            Time.unscaledTime=8f; c.Search.Text="[m]OoN"; UpdateBrowser();
            Check(cache.Count==6 && state.browserSearchTerm=="mOoN" && state.browserSearchDueAt==8f+0.3f,"clean input and arm 300 ms debounce");
            Time.unscaledTime=8.299f; UpdateBrowser(); Check(cache.Count==6,"not before deadline");
            Time.unscaledTime=state.browserSearchDueAt; UpdateBrowser();
            Check(cache.Count==2 && cache[0].Id=="4" && cache[1].Id=="2" && state.browserSearchDueAt==-1f,"inclusive deadline, case-insensitive stable order");
            Time.unscaledTime=15f; c.Search.Text="nothing"; UpdateBrowser(); Check(cache.Count==2,"new term still pending");
            steamDirectory.FixtureBumpRevision(); UpdateBrowser();
            Check(cache.Count==0 && state.browserPageLabel.Text=="0 / 0" && state.browserEmptyLabel.IsVisible &&
                !c.Previous.IsEnabled && !c.Next.IsEnabled,"revision forces pending search and empty page");
            c.Search.Text=""; c.Next.InvokeRaw(); c.DirectoryChanged(); UpdateBrowser();
            Check(cache.Count==6 && c.Page==0 && !c.FilterDirty,"dirty forces rebuild without waiting");
            c.Next.Press(); UpdateBrowser(); c.Joinable.Press(); UpdateBrowser();
            Check(c.Page==0 && directoryOnlyJoinable && forcedRequests==1 && cache.Count==4,"joinable switch resets page, forces one query and filters");
            c.Joinable.Press(); c.Compatible.Press(); UpdateBrowser();
            Check(!directoryOnlyJoinable && directoryOnlyCompatible && forcedRequests==3 && cache.Count==5,"compatibility filter keeps full compatible room");
            c.Compatible.Press(); c.Distance.Press(); UpdateBrowser();
            Check(!directoryOnlyCompatible && directoryNearby && forcedRequests==5 && cache.Count==6,"nearby switch / fresh directory");
            SetBrowserControlsVisible(false);
            for(int i=0;i<5;i++)Check(!c.IconAt(i).IsVisible && !state.browserCells[i,0].IsVisible && !state.browserRowLines[i].IsVisible,"hide row "+i);
            Check(!c.Search.IsVisible && !browserJoin.IsVisible && !state.browserSelection.IsVisible,"hide remaining controls");
            SetBrowserControlsVisible(true); UpdateBrowser();
        }
        private void Reply(ulong id,byte ok,SteamRoomListing room) {
            latest=room; steamDirectory.FixtureReply(new LobbyDataUpdate_t{m_ulSteamIDLobby=id,m_bSuccess=ok});
        }
        private void VerifyAndRelease() {
            var c=browserControls; var state=browserUiDisplayState; steamDirectory.FixtureSetStale();
            networkSteamRoomRows[1].Press(); UpdateBrowser();
            Check(state.browserSelectedId=="4" && networkSteamStatus.Text.Contains("12:34:56 (may be out of date)"),"stale note does not imply admission");
            int priorRequests=SteamMatchmaking.Requests.Count;
            steamDirectory.FixtureSetBusy(true);
            Check(browserJoin.Press() && directoryJoinTarget=="" && SteamMatchmaking.Requests.Count==priorRequests,
                "refresh started before repaint: do not verify the cached room");
            UpdateBrowser();Check(!browserJoin.IsEnabled && !browserJoin.Press(),"busy suppresses input");
            steamDirectory.FixtureSetBusy(false);UpdateBrowser();
            steamAvailabilityReason=SteamGameBridge.InstallFailure;
            Check(browserJoin.Press() && directoryJoinTarget=="" && SteamMatchmaking.Requests.Count==priorRequests,
                "repair required before repaint: do not start a verification");
            UpdateBrowser();
            Check(!browserJoin.IsEnabled && state.browserEmptyLabel.Text=="repair" && !networkSteamRoomRows[0].IsVisible,"repair suppresses rows and join");
            steamAvailabilityReason=""; UpdateBrowser();
            int before=SteamMatchmaking.Requests.Count; browserJoin.Press(); UpdateBrowser();
            Check(accepted==0 && directoryJoinTarget=="4" && SteamMatchmaking.Requests.Count==before+1 && SteamMatchmaking.Requests[before]==4,"click verifies current ID, never joins cached listing");
            Check(!browserJoin.IsEnabled && browserJoin.Text=="VERIFYING...","pending gate");
            browserJoin.InvokeRaw(); Reply(99,1,Room(99));
            Check(SteamMatchmaking.Requests.Count==before+1 && accepted==0 && directoryJoinTarget=="4","duplicate click and unrelated response ignored");
            Reply(4,0,null); Check(accepted==0 && directoryJoinTarget=="" && directoryError=="Room closed or unreachable.","failed read rejects");
            UpdateBrowser();browserJoin.Press();Reply(4,1,null);
            Check(accepted==0 && directoryJoinTarget=="" && directoryError.Contains("incompatible"),"vanished after click rejects even on success");
            UpdateBrowser();browserJoin.Press();var changed=Room(4);changed.Compatible=changed.Joinable=false;Reply(4,1,changed);
            Check(accepted==0 && directoryJoinTarget=="","fresh incompatible metadata rejects cached joinable room");
            UpdateBrowser();browserJoin.Press();changed.Compatible=true;changed.Members=changed.Capacity;Reply(4,1,changed);
            Check(accepted==0 && directoryJoinTarget=="","fresh full room rejects");
            foreach (bool tickFirst in new[] { true, false })
            foreach (float delay in new[] { 0f, 0.1f })
            {
                UpdateBrowser();
                Check(browserJoin.Press() && directoryJoinTarget=="4", "start verification before timeout");
                float until=steamDirectoryTailState.directoryJoinDeadline;
                Time.unscaledTime=until-0.01f;
                TickSteamDirectory();
                Check(directoryJoinTarget=="4", "verification not expired early");
                Time.unscaledTime=until+delay;
                if (tickFirst) TickSteamDirectory();
                Reply(4,1,Room(4));
                Check(directoryJoinTarget=="" && accepted==0 && directoryError.Contains("timed out") &&
                    networkMenuView==NetworkMenuView.SteamBrowser, "expired reply tickFirst="+tickFirst+" delay="+delay);
            }
            UpdateBrowser();
            Check(browserJoin.Press() && directoryJoinTarget=="4", "explicit retry after timeout");
            Time.unscaledTime=steamDirectoryTailState.directoryJoinDeadline-0.01f;
            Reply(4,1,Room(4));
            Check(accepted==1 && acceptedId=="4" && networkMenuJoinView.FromBrowser && networkMenuJoinView.Joining &&
                networkMenuView==NetworkMenuView.Connecting && joinClock.ConnectStarted==Time.unscaledTime,"fresh valid room admits once");
            Reply(4,1,Room(4));Check(accepted==1,"duplicate accepted response ignored");

            networkMenuView=NetworkMenuView.SteamBrowser;c.Next.Press();UpdateBrowser();
            int page=c.Page,req=forcedRequests;var oldButton=c.Joinable;var oldMenu=networkMenu;var cache=state.browserFiltered;
            ClearNativeNetworkMenu(); Check(!oldMenu.IsVisible && oldMenu.gameObject.Destroyed && !oldButton.Press() && forcedRequests==req,"native teardown hides and disposes the old input tree");
            Check(networkMenu==null && c.Search==null && c.Join==null && state.browserRowLines==null && state.browserCells==null,"both owners release widget refs");
            Check(page==1 && c.Page==page && state.browserFiltered==cache && state.browserSelectedId=="4","teardown leaves cache/page/ID with their existing owners");
            Mount();VerifyBuilt();c.Joinable.Press();
            Check(c.Joinable!=oldButton && c.Joinable.Listeners==1 && forcedRequests==req+1 && !oldButton.Press(),"rebuilt control and single active callback");
        }
        public static string RunRoomBrowserW1709() {
            var key="ETGM_UI_EN"; object saved=AppDomain.CurrentDomain.GetData(key);
            try {
                AppDomain.CurrentDomain.SetData(key,true);
                var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
                var root=typeof(EtgMultiplayerPlugin).GetField("browserUiDisplayState",BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly);
                a.Check(root.FieldType.FullName=="EtgMultiplayer.EtgMultiplayerPlugin+BrowserUiDisplayState" &&
                    root.FieldType.GetField("browserFiltered",BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly)!=null,"cache census nested root and declared leaf");
                a.PageAndFilter(); a.VerifyAndRelease(); a.CancelCreation();
                a.Check(b.browserControls.Page==0 && b.browserControls.Search==null && b.browserUiDisplayState.browserSelectedId=="" &&
                    b.browserUiDisplayState.browserFiltered.Count==0 && a.browserUiDisplayState.browserFiltered!=b.browserUiDisplayState.browserFiltered,"plugin instances isolated");
                return "PASS W17-09 checks="+a.checks+"; C# 5 production UI, native adapters/menu/validation; dfGUI/clock/Steam doubles";
            } finally { AppDomain.CurrentDomain.SetData(key,saved); }
        }
    }
}
'@
$trees.Add((Tree $fixture 'offline-fixture.cs'))
# Use only runtime metadata already provided by this PowerShell host. No output files, SDK or game installation.
$names = 'System.Private.CoreLib.dll','System.Runtime.dll','System.Collections.dll','System.Net.Primitives.dll','netstandard.dll'
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($asm in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    if ([IO.Path]::GetFileName($asm) -in $names) { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($asm) }
})
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary')
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1709BrowserOffline', $trees.ToArray(), $refs, $opt)
$mem = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($mem)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $compiled = [Reflection.Assembly]::Load($mem.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $compiled::RunRoomBrowserW1709()
} finally { $mem.Dispose() }
