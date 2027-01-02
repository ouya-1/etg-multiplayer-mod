#requires -Version 7.0
# #2667: audit actual C# syntax; execute the real cache, menu build and teardown in memory.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class SteamBoardAudit2667
{
    const string Owner = "SteamBoardControlCacheCore";
    const string Cache = "steamBoardCache";
    static readonly string[] Names = { "steamBoardSlotBg","steamBoardSlotIcon","steamBoardSlotName","steamBoardSlotRole","teamRoomNotice","steamBoardControlsBuilt" };
    static readonly string[] Types = { "dfTextureSprite[]","dfTextureSprite[]","dfLabel[]","dfLabel[]","dfLabel","bool" };
    static CSharpParseOptions options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static void Check(bool b, string s) { if (!b) throw new InvalidOperationException(s); }
    static void Ordered(SyntaxNode n, params string[] tokens)
    {
        var s = Flat(n); int last = 0;
        foreach (var t in tokens) { int i = s.IndexOf(t,last,StringComparison.Ordinal); Check(i >= 0, "order: "+t); last = i+t.Length; }
    }
    static string BoardFixture(string body) {
        return body.Replace("boardPort.","").Replace("LobbyBoardPort.","")
            .Replace("EnsureMidRunJoinButton(boardPort)","EnsureMidRunJoinButton()")
            .Replace("EnsureRuleCard(boardPort)","EnsureRuleCard()");
    }
    static void OrderedBoard(SyntaxNode n, params string[] tokens) {
        string body=BoardFixture(Flat(n)); int last=0;
        foreach(var t in tokens){int i=body.IndexOf(t,last,StringComparison.Ordinal); Check(i>=0,"order: "+t); last=i+t.Length;}
    }
    static void Scan(SyntaxNode root, ClassDeclarationSyntax core)
    {
        foreach (var t in root.DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken)) continue;
            int k=Array.IndexOf(Names,t.ValueText); if (k<0) continue;
            var n=t.Parent;
            Check(core!=null && n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault()==core,
                "external access: "+t.ValueText+" "+t.GetLocation().GetLineSpan());
            if (n is VariableDeclaratorSyntax && n.Parent.Parent is FieldDeclarationSyntax) continue;
            Check(n is IdentifierNameSyntax && !n.Ancestors().OfType<ArgumentSyntax>().Any(a=>a.RefKindKeyword.RawKind!=0),"ref/out or shadow: "+t);
            if(k>=4) continue;
            var e=n.Parent as ElementAccessExpressionSyntax; if(e!=null && e.Expression==n) continue;
            var a1=n.Parent as AssignmentExpressionSyntax;
            if(a1!=null && a1.Left==n && a1.IsKind(SyntaxKind.SimpleAssignmentExpression)
                && (a1.Right is ArrayCreationExpressionSyntax || a1.Right.IsKind(SyntaxKind.NullLiteralExpression))) continue;
            var m=n.Parent as MemberAccessExpressionSyntax;
            if(m!=null && m.Expression==n && m.Name.Identifier.ValueText=="Length") continue;
            var b=n.Parent as BinaryExpressionSyntax;
            if(b!=null && (b.IsKind(SyntaxKind.EqualsExpression)||b.IsKind(SyntaxKind.NotEqualsExpression)) && b.Left==n && b.Right.IsKind(SyntaxKind.NullLiteralExpression)) continue;
            var loop=n.Parent as ForEachStatementSyntax;
            Check(loop!=null && loop.Expression==n, "mutable array escape: "+t);
        }
    }
    static MethodDeclarationSyntax M(ClassDeclarationSyntax c,string name) { return c.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name); }
    static string Methods(ClassDeclarationSyntax type,params string[] names) {
        return string.Join("\n", type.Members.OfType<MethodDeclarationSyntax>().Where(m=>names.Contains(m.Identifier.ValueText)));
    }
    public static string Project(string src,out string summary)
    {
        var files=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories); ClassDeclarationSyntax core=null,panel=null,menu=null,session=null,join=null,navigation=null;
        FieldDeclarationSyntax holder=null; int copies=0, arrayWrites=0, scalarWrites=0;
        MethodDeclarationSyntax preview=null, layoutBoard=null;
        ClassDeclarationSyntax udpTarget=null, panelInput=null;
        EnumDeclarationSyntax origin=null;
        NamespaceDeclarationSyntax metrics=null;
        ClassDeclarationSyntax roster=null, chrome=null, roomText=null;
        foreach(var f in files)
        {
            var root=CSharpSyntaxTree.ParseText(File.ReadAllText(f),options,f).GetRoot();
            var cs=root.DescendantNodes().OfType<ClassDeclarationSyntax>().ToArray();
            foreach(var type in cs) {
                switch(type.Identifier.ValueText) {
                    case "SteamRoster": roster=type; break;
                    case "LobbyChromePresentation": chrome=type; break;
                    case "SteamRoomText": roomText=type; break;
                    case "UdpConnectTarget": udpTarget=type; break;
                    case "LobbyPanelInputSessionCore": panelInput=type; break;
                }
            }
            var c=cs.SingleOrDefault(x=>x.Identifier.ValueText==Owner);
            if(c!=null) { Check(core==null,"duplicate core"); core=c; }
            if(Path.GetFileName(f)=="EtgMultiplayerLobbyPanel.cs") panel=cs.Single(x=>x.Identifier.ValueText=="LobbyBoardPresentation");
            if(Path.GetFileName(f)=="EtgMultiplayerLifecycle.cs")
                layoutBoard=root.DescendantNodes().OfType<StructDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="LobbyChromePort")
                    .Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="LayoutBoard");
            if(Path.GetFileName(f)=="EtgMultiplayerMenu.cs") menu=cs.Single(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin");
            if(Path.GetFileName(f)=="EtgMultiplayerSteamBridge.cs") preview=root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(node=>node.Identifier.ValueText=="SteamLobbyBoardEntries");
            if(Path.GetFileName(f)=="EtgMultiplayerHybridTransport.cs") origin=root.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(node=>node.Identifier.ValueText=="PeerTransportOrigin");
            if(Path.GetFileName(f)=="EtgMultiplayerLobbyMetrics.cs") metrics=root.DescendantNodes().OfType<NamespaceDeclarationSyntax>().Single();
            var steam=cs.SingleOrDefault(x=>x.Identifier.ValueText=="SteamLobbySession"); if(steam!=null) session=steam;
            var j=cs.SingleOrDefault(x=>x.Identifier.ValueText=="NetworkMenuJoinViewCore"); if(j!=null) join=j;
            var nav=cs.SingleOrDefault(x=>x.Identifier.ValueText=="FoyerLobbyNavigationCore"); if(nav!=null) navigation=nav;
            if(c!=null || Path.GetFileName(f)=="EtgMultiplayerLobbyPanel.cs" || Path.GetFileName(f)=="EtgMultiplayerMenu.cs")
                Check(!root.ContainsDiagnostics,"C#5 parse: "+f);
            foreach(var field in cs.SelectMany(x=>x.Members.OfType<FieldDeclarationSyntax>()).Where(x=>Flat(x.Declaration.Type)==Owner || Flat(x.Declaration.Type)=="EtgMultiplayer."+Owner))
            { copies++; holder=field; }
            Scan(root,c);
        }
        Check(core!=null && panel!=null && menu!=null && session!=null && copies==1 && holder.Parent==menu,"single owner");
        Check(Flat(holder)=="privatereadonlyEtgMultiplayer.SteamBoardControlCacheCoresteamBoardCache=newEtgMultiplayer.SteamBoardControlCacheCore();","owner field");
        var ns=core.Parent as NamespaceDeclarationSyntax;
        Check(ns!=null && ns.Name.ToString()=="EtgMultiplayer" && ns.Parent is CompilationUnitSyntax &&
            core.Modifiers.Any(SyntaxKind.InternalKeyword) && core.Modifiers.Any(SyntaxKind.SealedKeyword),"namespace-level internal sealed core");
        Check(Path.GetFileName(core.SyntaxTree.FilePath)=="EtgMultiplayerSteamBoardControlCacheCore.cs" &&
            !core.SyntaxTree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().Any(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin"),"core file has no plugin declaration");
        Check(join!=null && navigation!=null,"menu owner dependencies");
        Check(Flat(M(join,"InstallCopyButton").Body)=="{networkSteamCopyButton=button;}" &&
            Flat(M(join,"ReleaseCopyButton").Body)=="{networkSteamCopyButton=null;}" &&
            Flat(M(join,"ReleaseMainMenu").Body)=="{networkMainMenu=null;}","delegated button install and menu teardown");
        var fields=core.Members.OfType<FieldDeclarationSyntax>().ToArray();
        Check(fields.Length==6,"field count");
        for(int k=0;k<6;k++) Check(fields.Any(f=>Flat(f)=="private"+Types[k]+Names[k]+";"),"private default field "+Names[k]);
        foreach(var a in core.DescendantNodes().OfType<AssignmentExpressionSyntax>()) {
            if(Names.Contains(Flat(a.Left))) scalarWrites++;
            var e=a.Left as ElementAccessExpressionSyntax; if(e!=null && Names.Contains(Flat(e.Expression))) arrayWrites++;
        }
        Check(scalarWrites==12 && arrayWrites==4,"backing writer count");
        var begin=M(core,"TryBeginBuild"); var alloc=M(core,"AllocateSlots"); var reset=M(core,"ClearForRebuild");
        Check(Flat(begin.Body)=="{if(steamBoardControlsBuilt||menu==null)returnfalse;steamBoardControlsBuilt=true;returntrue;}","build guard");
        Check(Flat(alloc.Body)=="{steamBoardSlotBg=newdfTextureSprite[SteamLobbySession.Capacity];steamBoardSlotIcon=newdfTextureSprite[SteamLobbySession.Capacity];steamBoardSlotName=newdfLabel[SteamLobbySession.Capacity];steamBoardSlotRole=newdfLabel[SteamLobbySession.Capacity];}","allocation order");
        Check(Flat(reset.Body)=="{steamBoardControlsBuilt=false;steamBoardSlotBg=null;steamBoardSlotIcon=null;steamBoardSlotName=null;steamBoardSlotRole=null;teamRoomNotice=null;}","clear order");
        var build=M(panel,"EnsureSteamBoardControls"); var clear=M(menu,"ClearNativeNetworkMenu");
        Check(Flat(build.ParameterList)=="(LobbyBoardPortboardPort)","production board port");
        OrderedBoard(build,"if(!steamBoardCache.TryBeginBuild(networkMenu))return;","steamBoardCache.InstallNotice(CreateNetworkMenuLabel(\"EtgmTeamNotice\"));",
            "networkMenuJoinView.InstallCopyButton(CreateNetworkMenuButton(\"EtgmSteamCopy\",delegate","networkLanCopyButton=","networkLanSwitchButton=","EnsureMidRunJoinButton();","EnsureRuleCard();","steamBoardCache.AllocateSlots();",
            "lobbyPanelState.steamBoardCards=new","for(intslot=0;slot<SteamLobbySession.Capacity;slot++)","steamBoardCache.InstallBackground(slot,card.Fill);",
            "steamBoardCache.InstallIcon(slot,icon);","steamBoardCache.InstallName(slot,name);","steamBoardCache.InstallRole(slot,role);");
        Ordered(clear,"CloseNativeNetworkMenu(false);","networkMenu=null;","networkMenuJoinView.ReleaseMainMenu();","steamBoardCache.ClearForRebuild();","networkMenuJoinView.ReleaseCopyButton();","ClearBrowserPresentation();");
        OrderedBoard(M(panel,"HideSteamBoardControls"),"steamBoardCache.HideNotice();","networkLanSwitchButton.IsVisible=false;","steamBoardCache.HideBackgrounds();","lobbyPanelState.steamBoardChipText","steamBoardCache.HideSlotLabelsAndIcons();","networkSteamMembers.IsVisible=false;");
        OrderedBoard(M(panel,"UpdateSteamBoardSlots"),"!steamBoardCache.HasSlots","steamBoardCache.SlotCount","steamBoardCache.IconAt(slot)","steamBoardCache.NameAt(slot)","steamBoardCache.RoleAt(slot)");
        OrderedBoard(M(panel,"TickSteamBoardPage"),"steamBoardCache.Notice.Text=TeamRoomNoticeText();","steamBoardCache.Notice.IsVisible=steamBoardCache.Notice.Text.Length>0;");
        OrderedBoard(M(panel,"LayoutSteamBoard"),"LobbyPlace(steamBoardCache.Notice,","LobbyLabelStyle(steamBoardCache.Notice,","steamBoardCache.Notice.WordWrap=true;","steamBoardCache.Notice.Color=LobbyCoral;");
        string[] bad={"p.steamBoardControlsBuilt=true;","p.steamBoardSlotBg[0]=x;","F(ref p.steamBoardSlotRole);","F(out p.teamRoomNotice);","var leaked=p.steamBoardSlotIcon;"};
        foreach(var s in bad)
        {
            var probe=CSharpSyntaxTree.ParseText("class Probe { void F() {"+s+"} }",options).GetRoot(); Check(!probe.ContainsDiagnostics,"control syntax");
            bool caught=false; try { Scan(probe,null); } catch(InvalidOperationException) { caught=true; } Check(caught,"missed "+s);
        }
        var inside=CSharpSyntaxTree.ParseText("class SteamBoardControlCacheCore { object Leak(){return steamBoardSlotName;} }",options).GetRoot();
        bool rejected=false; try { Scan(inside,inside.DescendantNodes().OfType<ClassDeclarationSyntax>().Single()); } catch(InvalidOperationException) { rejected=true; }
        Check(rejected,"internal alias negative");
        var cap=session.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="Capacity"));
        summary="src="+files.Length+" fields=6->1 owner (net -5); core=6 private; writes=12 fields+4 slots all inside; external reads/writes/ref/out/arrayEscapes=0; negatives=6; capacity="+cap.Declaration.Variables.Single().Initializer.Value;
        // Keep the production cache outside the projection; place the join view where it lives in this checkout.
        bool peerJoin=join.Parent is NamespaceDeclarationSyntax;
        var boardFields=panel.Members.OfType<FieldDeclarationSyntax>().Where(f=>f.Declaration.Type is PredefinedTypeSyntax ||
            f.Declaration.Type.ToString()=="MemberActions[]" || f.Declaration.Type.ToString()=="KickTarget");
        var actions=panel.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="MemberActions");
        var entry=panel.SyntaxTree.GetRoot().DescendantNodes().OfType<StructDeclarationSyntax>().Single(node=>node.Identifier.ValueText=="LobbyBoardEntry");
        var member=session.SyntaxTree.GetRoot().DescendantNodes().OfType<StructDeclarationSyntax>().Single(node=>node.Identifier.ValueText=="SteamRosterMember");
        return metrics+"\nnamespace EtgMultiplayer {\nclass SteamLobbySession {"+cap+"\n"+M(session,"SanitizeDisplayName")+"}\n"+
            udpTarget+"\n"+panelInput+"\n"+origin+"\n"+entry+"\n"+member+"\n"+core+"\n"+navigation+"\n"+(peerJoin?join.ToString():"")+
            "\nstatic class SteamRoster {\n"+string.Join("\n",roster.Members.OfType<FieldDeclarationSyntax>()
                .Where(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="UnknownName" || v.Identifier.ValueText=="MaxNameLength")))+"\n"+
            Methods(roster,"CleanName","FitDisplayWidth","DisplayWidth")+"}\n"+
            "static class SteamRoomText {"+Methods(roomText,"Clean")+"}\n"+
            "\npublic class SteamBoardProjection2667 {\n"+actions+"\n"+string.Join("\n",boardFields)+"\n"+
            layoutBoard.ToString().Replace("UnityEngine.Vector2","Vector2").Replace("internal void LayoutBoard","private void LayoutBoard")+"\n"+
            M(chrome,"FitLobbyLabel")+"\n"+holder+"\n"+(peerJoin?"":join.ToString())+"\n"+BoardFixture(build.ToString().Replace("internal void EnsureSteamBoardControls(LobbyBoardPort boardPort)","private void EnsureSteamBoardControls()"))+"\n"+clear+
            "\n"+preview+"\n"+M(panel,"ClearMemberControls")+"\n"+M(panel,"HideSteamBoardControls")+"\n"+M(panel,"TickSteamBoardPage")+"\n"+M(panel,"LayoutSteamBoard")+"\n"+M(panel,"BoardSubtitle")+"\n"+M(panel,"UpdateSteamBoardSlots");
    }
}
'@
$summary = ''
$members = [SteamBoardAudit2667]::Project($src,[ref]$summary)
$stubs = @'
using System;
using System.Reflection;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Collections.Generic;
using LobbyBoardPort = EtgMultiplayer.SteamBoardProjection2667;
struct Color { public static Color white; public static implicit operator Color(int value){return new Color();} }
class Widget { public string name, Text; public bool IsVisible, IsEnabled, WordWrap, IsInteractive, CanFocus; public Vector2 Size; public Vector3 RelativePosition; public Color Color; }
class dfLabel : Widget {
    public TextAlignment TextAlignment; public dfVerticalAlignment VerticalAlignment;
    public string Tooltip; public float TextScale=1f; public float Width { get { return Size.x; } }
    public FontStub Font=new FontStub();
    public Rect ScreenBounds;
    public Rect GetScreenRect(){return ScreenBounds;}
    public float GetAutosizeWidth(){return Text.Length*10f*TextScale;}
}
class FontStub {
    public bool IsValid=true;
    public dfFontRendererBase ObtainRenderer(){return new dfFontRendererBase();}
}
class dfFontRendererBase : IDisposable {
    public float TextScale,PixelRatio; public Vector2 MaxSize; public bool ProcessMarkup,WordWrap;
    public float[] GetCharacterWidths(string text){
        float[] result=new float[text.Length];
        for(int i=0;i<result.Length;i++)result[i]=10f;
        return result;
    }
    public void Dispose(){}
}
class dfTextureSprite : Widget {public object Texture;}
class dfButton : Widget { public Action Click; }
class MainMenuFoyerController {}
class dfPanel { public object gameObject {get {return this;}} public T AddControl<T>() where T:new(){return new T();} }
struct Vector2 { public float x,y; public Vector2(float width,float height){x=width;y=height;} }
struct Vector3 {
    public float x,y;
    public Vector3(float left,float top,float depth){x=left;y=top;}
}
struct Rect {
    readonly float x,y,w,h;
    public Rect(float left,float top,float width,float height){x=left;y=top;w=width;h=height;}
    public bool Contains(Vector2 point){return point.x>=x && point.x<x+w && point.y>=y && point.y<y+h;}
}
static class dfGUIManager {
    public static dfPanel Modal;
    public static dfPanel GetModalControl(){return Modal;}
}
enum TextAlignment {Center,Left} enum dfVerticalAlignment {Middle}
enum LobbyButtonKind {Danger,Secondary} enum LobbyCheckState {Pending,Checked,Unchecked}
enum KeyCode {None,F7,F8}
static class Input {
    public static Vector3 mousePosition;
    public static KeyCode pressed;
    public static bool GetKeyDown(KeyCode key){return key==pressed;}
}
static class Screen { public const int height=720; }
static class Mathf {
    public static int Max(int left,int right){return Math.Max(left,right);}
    public static int Min(int left,int right){return Math.Min(left,right);}
    public static float Max(float left,float right){return Math.Max(left,right);}
    public static float Min(float left,float right){return Math.Min(left,right);}
}
static class FoyerLobbyRules { public static bool FriendlyGoopDamageAllowed(int rules){return false;} }
class Texture2D { public static readonly object whiteTexture=new object(); }
class UiTheme { public const int Border=1,SurfaceRaised=2,Sky=3,Brass=4,Surface=5,Line=6,Backdrop=7; public static int WithAlpha(int color,float alpha){return color;} }
class LobbyFrame { public bool HasValue=true; public dfTextureSprite Fill=new dfTextureSprite(); }
class Dns {
    public static IAsyncResult BeginGetHostAddresses(string host, AsyncCallback callback, object state) {
        return System.Threading.Tasks.Task.FromResult(host);
    }
    public static IPAddress[] EndGetHostAddresses(IAsyncResult result) {
        string host=((System.Threading.Tasks.Task<string>)result).Result;
        return new[]{IPAddress.Parse(host=="other-server" ? "192.0.2.45" : "192.0.2.44")};
    }
}
class ClipboardBridge {
    public static string Text;
    public static bool Fail;
    public static bool SetText(string text){
        if(Fail) return false;
        Text=text;
        return true;
    }
}
class Time { public static float unscaledTime=1; }
namespace UnityEngine { class Object { public static void Destroy(object o){} } }
'@
$fixture = @'
    class State { public SteamBoardProjection2667 Presentation; public LobbyFrame[] steamBoardCards; public dfTextureSprite[] steamBoardSlotStrip,steamBoardChipBg; public dfLabel[] steamBoardChipText; public float lanCopyFeedbackUntil; public bool steamBoardUsingFallback; public dfPanel ruleDialog; }
    class Peer { public IPEndPoint endpoint; }
    readonly Peer manualPeer=new Peer();
    SteamBoardProjection2667 owner { get { return this; } }
    public SteamBoardProjection2667(){lobbyPanelState.Presentation=this;}
    void LayoutSteamBoard(LobbyLayout page,float right,Vector2 screen,float scale){LayoutSteamBoard(this,page,right,screen,scale);}
    class Chrome { public void ClearForRebuild(){} }
    class Tail {public object networkInputMaterial;}
    class Steam {public string CurrentLobbyId="0";}
    enum NetworkMenuView {Steam,Choose,SteamCreate}
    struct KickTarget {
        public int Slot;
        public bool Matches(KickTarget other){return Slot>0 && Slot==other.Slot;}
    }
    int removed;
    KickTarget KickCandidate(LobbyBoardEntry entry){return new KickTarget{Slot=hosting && !IsClient ? entry.LanSlot : 0};}
    void KickMember(KickTarget target){removed=target.Slot;}
    State lobbyPanelState=new State();
    Tail menuTailState=new Tail(); Chrome browserControls=new Chrome(),lobbyChrome=new Chrome(); Steam steamLobby=new Steam();
    readonly NetworkMenuJoinViewCore networkMenuJoinView=new NetworkMenuJoinViewCore();
    readonly FoyerLobbyNavigationCore foyerLobbySelection=new FoyerLobbyNavigationCore();
    int foyerLanIndex { get { return foyerLobbySelection.LanIndex; } }
    dfPanel networkMenu; object networkSteamRoomNameInput,networkSteamRoomRows;
    dfButton networkLanCopyButton,networkLanSwitchButton;
    bool IsClient,SteamHasLobby; NetworkMenuView networkMenuView;
    readonly LobbyPanelInputSessionCore lobbyPanelInput=new LobbyPanelInputSessionCore();
    string ipField { get { return lobbyPanelInput.Address; } }
    List<string> foyerLanAddresses=new List<string>(); int boundPort; float steamBoardCopyFeedbackUntil;
    static readonly string[] buffers={"steamBoardSlotBg","steamBoardSlotIcon","steamBoardSlotName","steamBoardSlotRole"};
    const BindingFlags Pri=BindingFlags.Instance|BindingFlags.NonPublic;
    bool failNotice; int builds,frames,checks;
    object Field(string s) {return steamBoardCache.GetType().GetField(s,Pri).GetValue(steamBoardCache);}
    Array Slots(string s) {return (Array)Field(s);}
    void Check(bool ok,string m) {if(!ok)throw new Exception(m); checks++;}
    void Empty(bool built) {
        Check((bool)Field("steamBoardControlsBuilt")==built && steamBoardCache.Notice==null && !steamBoardCache.HasSlots,"empty/guard");
        foreach(var f in buffers)Check(Slots(f)==null,"buffer default "+f);
    }
    bool TeamRoomOpen(){return true;} void CloseNativeNetworkMenu(bool x){}
    const int MaxPeers=3,LobbyMuted=1,LobbyGreen=2,LobbyInk=3,LobbyCoral=4;
    class Flag { public bool Value,Ready,Editable; }
    class Roster { public List<SteamRosterMember> steamRosterMembers=new List<SteamRosterMember>(); }
    Flag cfgDebugFakeJoin=new Flag(),Difficulty=new Flag(); Roster steamBridgeState=new Roster();
    int lobbyRules,steamBoardFakeCount,reads; float teamLeaveConfirmUntil;
    bool UsesUdpTransport,hosting,teamEntryCommitted,allowMidRunJoin,foyerLanScanned;
    dfButton networkSteamStartButton=new dfButton(),networkSteamHostButton=new dfButton(),networkSteamJoinButton=new dfButton(),
        networkSteamPublicButton=new dfButton(),networkSteamFriendsButton=new dfButton(),networkFriendlyGoopButton=new dfButton(),networkMidRunJoinButton=new dfButton();
    dfButton networkSteamCopyButton {get{return networkMenuJoinView.CopyButton;}}
    dfLabel networkSteamStatus=new dfLabel(),networkSteamMembers=new dfLabel(),menuVisibilityTitle=new dfLabel(),menuGateCaption=new dfLabel();
    LobbyFrame menuDetailFrame=new LobbyFrame(); dfTextureSprite menuDivider=new dfTextureSprite();
    void ScanFoyerLanAddresses(){if(foyerLanScanned)return; foyerLanScanned=true;foyerLanAddresses.AddRange(new[]{"lan-a","lan-b"});}
    void EnsureSteamBoardControls(LobbyBoardPort port){port.EnsureSteamBoardControls();}
    void TickRuleCard(LobbyBoardPort port){} void LayoutRuleCard(LobbyBoardPort port,float width,float height,float scale){}
    void CloseRuleDialog(LobbyBoardPort port,bool apply){} void ShowRuleCard(LobbyBoardPort port,bool visible){}
    string TeamRoomNoticeText(){return "";} bool LobbyAdmissionsClear(){return true;}
    bool SteamIsHostSide(){return hosting;} bool SteamVisibilityChangeAvailable(){return true;}
    void SetVisibilitySegments(bool enabled){} void SetLobbyCheck(dfButton button,LobbyCheckState state,string text,bool enabled){}
    void LobbyActionStyle(dfButton button,LobbyButtonKind kind,string icon=null){} Texture2D LobbySprite(string icon,bool browser){return null;}
    static void LobbyPlace(Widget widget,float left,float top,float width,float height,float scale){
        widget.Size=new Vector2(width*scale,height*scale);
    }
    static void LobbyPlaceRaw(Widget widget,float left,float top,float width,float height){}
    static void LobbyPlaceFrame(LobbyFrame frame,float left,float top,float width,float height,float scale){}
    static void LobbyHeading(dfLabel label,int pixels){label.TextScale=pixels/16f;}
    static void LobbyLabelStyle(dfLabel label,int pixels){}
    static int SlotColor(int slot){return slot;} static float LobbyLine(float scale){return scale;}
    static void LobbyFrameColors(LobbyFrame frame,int edge,int fill){}
    static string MenuText(string english,string chinese){return english;}
    LobbyBoardEntry[] rows;
    LobbyBoardEntry[] TeamRoomEntries(){reads++;return SteamHasLobby ? SteamLobbyBoardEntries() : rows;}
    void ClearBrowserPresentation(){ Empty(false); }
    dfLabel CreateNetworkMenuLabel(string n) {
        if(n=="EtgmTeamNotice"){
            builds++; Empty(true); int saved=builds; EnsureSteamBoardControls(); Check(saved==builds,"reentry");
            if(failNotice)throw new ApplicationException("injected");
        }
        return new dfLabel{name=n,IsVisible=true};
    }
    void BeforeSlots() {Check(steamBoardCache.Notice!=null && !steamBoardCache.Notice.IsVisible && !steamBoardCache.HasSlots,"notice before buttons and slot allocation");}
    dfButton CreateNetworkMenuButton(string n,Action onClick){if(!n.Contains("Kick")) BeforeSlots();return new dfButton{Click=onClick,IsEnabled=true};}
    void EnsureMidRunJoinButton(){BeforeSlots();} void EnsureRuleCard(){BeforeSlots();}
    static void LobbyShowFrame(LobbyFrame f,bool v) {f.Fill.IsVisible=v;}
    dfTextureSprite LobbyImage(dfPanel p,string n,object tex,int color){return new dfTextureSprite{name=n};}
    LobbyFrame LobbyMakeFrame(dfPanel p,string n,int border,int fill,bool active){
        int i=frames++ % SteamLobbySession.Capacity;
        foreach(var f in buffers)Check(Slots(f).Length==SteamLobbySession.Capacity && Slots(f).GetValue(i)==null,"length/empty index");
        return new LobbyFrame();
    }
    void VerifySlots(){
        Check(steamBoardCache.SlotCount==SteamLobbySession.Capacity,"capacity");
        var bgs=Slots(buffers[0]);
        for(int i=0;i<SteamLobbySession.Capacity;i++){
            var bg=(dfTextureSprite)bgs.GetValue(i);
            Check(bg==lobbyPanelState.steamBoardCards[i].Fill && steamBoardCache.IconAt(i).name=="EtgmBoardSlotIcon"+i &&
                steamBoardCache.NameAt(i).name=="EtgmBoardSlotName"+i && steamBoardCache.RoleAt(i).name=="EtgmBoardSlotRole"+i,"identity");
            bg.IsVisible=steamBoardCache.IconAt(i).IsVisible=steamBoardCache.NameAt(i).IsVisible=steamBoardCache.RoleAt(i).IsVisible=true;
        }
        steamBoardCache.Notice.IsVisible=true;
        steamBoardCache.HideNotice();steamBoardCache.HideBackgrounds();steamBoardCache.HideSlotLabelsAndIcons();
        Check(!steamBoardCache.Notice.IsVisible,"notice hidden");
        foreach(var f in buffers)foreach(Widget w in Slots(f))Check(!w.IsVisible,"controls hidden");
    }
    void Refresh(KeyCode key,string status,string secondRole,bool tick){
        reads=0; Input.pressed=key;
        if(tick)TickSteamBoardPage(this);
        LayoutBoard(new LobbyLayout(1280,720),1280,new Vector2(1280,720),1);
        Check(reads==1 && networkSteamStatus.Text==status && steamBoardCache.RoleAt(1).Text==secondRole,
            key+" reads="+reads+" status="+networkSteamStatus.Text+" role="+steamBoardCache.RoleAt(1).Text);
    }
    void TickAndLayout(){
        TickSteamBoardPage(this);
        LayoutBoard(new LobbyLayout(1280,720),1280,new Vector2(1280,720),1);
    }
    void CheckLeaveConfirmation(string action){
        teamLeaveConfirmUntil=Time.unscaledTime+3f;
        TickSteamBoardPage(this);
        Check(networkSteamJoinButton.Text=="CONFIRM LEAVE",action+" confirmation armed");
        Time.unscaledTime=teamLeaveConfirmUntil;
        TickSteamBoardPage(this);
        Check(networkSteamJoinButton.Text=="CONFIRM LEAVE",action+" at inclusive deadline: "+networkSteamJoinButton.Text);
        Time.unscaledTime+=0.25f;
        TickSteamBoardPage(this);
        Check(networkSteamJoinButton.Text==action,action+" after expiry");
    }
    void ReopenHostBoard(string roomId){
        foyerLanScanned=false;
        foyerLanAddresses.Clear();
        foyerLobbySelection.ResetLanSelection();
        networkMenuView=NetworkMenuView.Choose;
        HideSteamBoardControls(this);
        Time.unscaledTime+=1f;
        steamLobby.CurrentLobbyId=roomId;
        SteamHasLobby=roomId.Length>0;
        networkMenuView=NetworkMenuView.Steam;
    }
    UdpConnectTarget JoinLan(string text, int port){
        var joined=UdpConnectTarget.Parse(text,port);
        if(joined.Endpoint==null) joined.FinishLookup(joined.BeginLookup());
        manualPeer.endpoint=joined.Endpoint;
        lobbyPanelInput.SetAddress(joined.Text);
        hosting=false;IsClient=true;SteamHasLobby=false;
        return joined;
    }
    void GuestAddressCases(){
        var joined=JoinLan("192.168.1.42",9000);
        TickAndLayout();
        networkSteamCopyButton.Click();
        var shared=UdpConnectTarget.Parse(ClipboardBridge.Text,7777);
        Check(joined.Endpoint.Equals(shared.Endpoint),"guest copy: "+joined.Endpoint+" -> "+ClipboardBridge.Text+" -> "+shared.Endpoint);
        Check(ipField=="192.168.1.42","copy preserves input");
        Refresh(KeyCode.None,"HOST 192.168.1.42:9000  0/4","OPEN SEAT",true);
        Check(networkSteamCopyButton.Text=="COPIED","guest feedback for complete target");
        foreach(string draft in new[]{"192.168.1.65:8001","","  other-server  "}){
            lobbyPanelInput.SetAddress(draft);
            TickAndLayout();
            Check(networkSteamCopyButton.IsEnabled,"guest copy reachable");
            string feedback=networkSteamCopyButton.Text;
            ClipboardBridge.Text="before click";
            networkSteamCopyButton.Click();
            Check(ClipboardBridge.Text=="192.168.1.42:9000" && networkSteamStatus.Text=="HOST 192.168.1.42:9000  0/4"
                && feedback=="COPIED" && ipField==draft,
                "peer="+manualPeer.endpoint+" draft=["+ipField+"] status="+networkSteamStatus.Text+" feedback="+feedback+" copied="+ClipboardBridge.Text);
        }
        JoinLan("play.example.org",9000);
        Refresh(KeyCode.None,"HOST play.example.org:9000  0/4","OPEN SEAT",true);
        Check(networkSteamCopyButton.Text=="COPY ADDRESS","host change resets guest feedback");
        var received=new IPEndPoint(IPAddress.Parse("192.0.2.44"),9000);
        var handles=new Dictionary<IPEndPoint,int>{{manualPeer.endpoint,1}};
        Check(handles[received]==1 && received.Equals(manualPeer.endpoint) && manualPeer.endpoint.ToString()==received.ToString(),
            "UDP replies and recovery use the resolved IPv4 and port");
        networkSteamCopyButton.Click();
        Check(ClipboardBridge.Text=="play.example.org:9000" && ipField=="play.example.org","keep hostname and input");
        JoinLan("play.example.org",3210);
        Refresh(KeyCode.None,"HOST play.example.org:3210  0/4","OPEN SEAT",true);
        Check(networkSteamCopyButton.Text=="COPY ADDRESS" && ClipboardBridge.Text=="play.example.org:9000","changed port retires feedback only");
        JoinLan("play.example.org:03210",7777);
        TickAndLayout();
        networkSteamCopyButton.Click();
        Check(ClipboardBridge.Text==ipField && ipField=="play.example.org:03210","preserve explicit port once");
        lobbyPanelInput.SetAddress("other-server");
        TickAndLayout();
        ClipboardBridge.Text="";
        networkSteamCopyButton.Click();
        Check(ClipboardBridge.Text=="play.example.org:03210" && ipField=="other-server","keep submitted hostname after edit");
        manualPeer.endpoint=received;
        Refresh(KeyCode.None,"HOST 192.0.2.44:9000  0/4","OPEN SEAT",true);
        networkSteamCopyButton.Click();
        Check(ClipboardBridge.Text==received.ToString(),"plain UDP endpoint uses its actual address");
    }
    void RosterCases(){
        hosting=SteamHasLobby=UsesUdpTransport=cfgDebugFakeJoin.Value=true;
        steamLobby.CurrentLobbyId="42";boundPort=1234;
        steamBridgeState.steamRosterMembers.Add(new SteamRosterMember{Name="Host",IsOwner=true,IsSelf=true});
        foyerLanScanned=true;
        Refresh(KeyCode.None,"Steam+LAN · Room 42 · --:1234  1/4 · Mid-Run:OFF","OPEN SEAT",true);
        bool hybridLanEnabled=networkLanCopyButton.IsEnabled;
        Check(networkSteamCopyButton.IsEnabled,"room ID available without local IPv4");
        networkSteamCopyButton.Click();
        Check(ClipboardBridge.Text=="42","room ID copied without local IPv4");
        SteamHasLobby=false;
        Refresh(KeyCode.None,"LAN --:1234  0/4 · Mid-Run:OFF","OPEN SEAT",true);
        Check(!hybridLanEnabled && !networkSteamCopyButton.IsEnabled,
            "no local IPv4: hybrid LAN enabled="+hybridLanEnabled+", LAN host enabled="+networkSteamCopyButton.IsEnabled);
        JoinLan("server",7777);
        TickAndLayout();
        Check(networkSteamCopyButton.IsEnabled,"guest uses the host address without a local IPv4");
        networkSteamCopyButton.Click();
        Check(ClipboardBridge.Text=="server:7777","guest copies the remote host");
        CheckLeaveConfirmation("LEAVE TEAM");
        hosting=true;IsClient=false;
        TickAndLayout();
        Check(!networkSteamCopyButton.IsEnabled,"host still has no local address");
        CheckLeaveConfirmation("DISBAND TEAM");
        foyerLanScanned=false;
        TickAndLayout();
        Check(networkSteamCopyButton.IsEnabled,"LAN host copy available after address discovery");
        SteamHasLobby=true;
        const string hybrid="Steam+LAN · Room 42 · lan-a:1234  ";
        Refresh(KeyCode.F7,hybrid+"2/4 · Mid-Run:OFF","PLAYER",true);
        Check(networkLanCopyButton.IsEnabled,"hybrid LAN copy available after address discovery");
        Check(steamBoardCache.NameAt(1).Text=="GUEST 1" && networkLanSwitchButton.IsVisible,"preview and NIC available immediately");
        Refresh(KeyCode.F8,hybrid+"1/4 · Mid-Run:OFF","OPEN SEAT",true);
        networkSteamCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="42" && networkSteamCopyButton.Text=="COPIED", "room id copied");
        networkLanSwitchButton.Click();
        TickAndLayout();
        Check(foyerLanIndex==1 && ClipboardBridge.Text=="42" && networkSteamCopyButton.Text=="COPIED",
            "changing NIC must keep the room ID confirmation");
        networkLanSwitchButton.Click();
        networkLanCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="lan-a:1234" && networkLanCopyButton.Text=="LAN COPIED" && networkSteamCopyButton.Text=="COPY ROOM ID",
            "LAN replaces room id: "+ClipboardBridge.Text+" / "+networkSteamCopyButton.Text+" / "+networkLanCopyButton.Text);
        ClipboardBridge.Fail=true;
        networkSteamCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="lan-a:1234" && networkLanCopyButton.Text=="LAN COPIED" && networkSteamCopyButton.Text=="COPY ROOM ID",
            "failed room copy preserves LAN feedback");
        ClipboardBridge.Fail=false;
        networkSteamCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="42" && networkSteamCopyButton.Text=="COPIED" && networkLanCopyButton.Text=="COPY LAN IP",
            "room id replaces LAN address");
        ClipboardBridge.Fail=true;
        networkLanCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="42" && networkSteamCopyButton.Text=="COPIED" && networkLanCopyButton.Text=="COPY LAN IP",
            "failed LAN copy preserves room feedback");
        ClipboardBridge.Fail=false;
        Time.unscaledTime+=2f;
        TickAndLayout();
        Check(networkSteamCopyButton.Text=="COPY ROOM ID" && networkLanCopyButton.Text=="COPY LAN IP", "copy feedback expires");
        networkSteamCopyButton.Click();
        SteamHasLobby=false;
        Refresh(KeyCode.None,"LAN lan-a:1234  0/4 · Mid-Run:OFF","OPEN SEAT",true);
        Check(ClipboardBridge.Text=="42" && networkSteamCopyButton.Text=="COPY ADDRESS",
            "Steam to LAN kept room feedback: "+ClipboardBridge.Text+" / "+networkSteamCopyButton.Text);
        networkSteamCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="lan-a:1234" && networkSteamCopyButton.Text=="COPIED", "copy LAN after Steam leaves");
        SteamHasLobby=true;
        TickAndLayout();
        Check(ClipboardBridge.Text=="lan-a:1234" && networkSteamCopyButton.Text=="COPY ROOM ID", "LAN to Steam resets address feedback");
        networkSteamCopyButton.Click();
        steamLobby.CurrentLobbyId="43";
        TickAndLayout();
        Check(ClipboardBridge.Text=="42" && networkSteamCopyButton.Text=="COPY ROOM ID", "room change resets feedback");
        steamLobby.CurrentLobbyId="42";
        TickAndLayout();
        Check(networkSteamCopyButton.Text=="COPY ROOM ID", "old feedback does not return when rejoining");
        networkLanSwitchButton.Click();
        TickAndLayout();
        networkLanCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="lan-b:1234" && networkLanCopyButton.Text=="LAN COPIED", "second NIC copied before disband");
        ReopenHostBoard("44");
        Refresh(KeyCode.None,"Steam+LAN · Room 44 · lan-a:1234  1/4 · Mid-Run:OFF","OPEN SEAT",true);
        Check(ClipboardBridge.Text=="lan-b:1234" && networkLanCopyButton.Text=="COPY LAN IP",
            "reopened hybrid: "+networkSteamStatus.Text+" / "+ClipboardBridge.Text+" / "+networkLanCopyButton.Text);
        networkLanCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="lan-a:1234" && networkLanCopyButton.Text=="LAN COPIED", "new room copies its own NIC");
        ReopenHostBoard("");
        TickAndLayout();
        networkSteamCopyButton.Click();
        TickAndLayout();
        Check(networkSteamCopyButton.Text=="COPIED", "LAN host copied before disband");
        ReopenHostBoard("");
        foyerLanScanned=true;
        foyerLanAddresses.Add("lan-b");
        Refresh(KeyCode.None,"LAN lan-b:1234  0/4 · Mid-Run:OFF","OPEN SEAT",true);
        Check(ClipboardBridge.Text=="lan-a:1234" && networkSteamCopyButton.Text=="COPY ADDRESS",
            "reopened LAN: "+networkSteamStatus.Text+" / "+ClipboardBridge.Text+" / "+networkSteamCopyButton.Text);
        ReopenHostBoard("42");
        UsesUdpTransport=false;allowMidRunJoin=true;
        Refresh(KeyCode.F7,"ROOM 42  2/4 · Mid-Run:ON","PLAYER",true);
        cfgDebugFakeJoin.Value=false;
        Refresh(KeyCode.None,"ROOM 42  1/4 · Mid-Run:ON","OPEN SEAT",true);
        var members=steamBridgeState.steamRosterMembers;
        members.Add(new SteamRosterMember{Name="\U0001F600"});
        members.Add(new SteamRosterMember{Name="\U0001F601"});
        Refresh(KeyCode.None,"ROOM 42  3/4 · Mid-Run:ON","PLAYER · Steam",true);
        dfLabel guest=steamBoardCache.NameAt(1), other=steamBoardCache.NameAt(2);
        Check(guest.Text=="SLOT 2" && guest.Tooltip==guest.Text && other.Text=="SLOT 3" && other.Tooltip==other.Text,
            "emoji-only occupants lost seat names: ["+guest.Text+"] / ["+other.Text+"]");
        members[1]=new SteamRosterMember{Name="Alice\U0001F600"};
        members.RemoveAt(2);
        Refresh(KeyCode.None,"ROOM 42  2/4 · Mid-Run:ON","PLAYER · Steam",true);
        Check(guest.Text=="Alice" && guest.Tooltip=="Alice" && other.Text=="WAITING FOR PLAYER" && other.Tooltip==other.Text,
            "rename and departure replace seat placeholders");
        SteamHasLobby=false;foyerLanAddresses.Clear();foyerLanScanned=false;
        Refresh(KeyCode.None,"LAN lan-a:1234  0/4 · Mid-Run:ON","OPEN SEAT",true);
        Check(networkSteamHostButton.IsEnabled && !networkLanSwitchButton.IsVisible,"LAN switch availability on first refresh");
        networkSteamCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="lan-a:1234" && networkSteamCopyButton.Text=="COPIED", "LAN copy on first NIC");
        foyerLobbySelection.TryCycleLanAddress(foyerLanAddresses.Count);
        Refresh(KeyCode.None,"LAN lan-b:1234  0/4 · Mid-Run:ON","OPEN SEAT",true);
        Check(ClipboardBridge.Text=="lan-a:1234" && networkSteamCopyButton.Text=="COPY ADDRESS",
            "LAN switch kept old copy feedback: "+networkSteamStatus.Text+" / "+ClipboardBridge.Text+" / "+networkSteamCopyButton.Text);
        foyerLobbySelection.TryCycleLanAddress(foyerLanAddresses.Count);
        TickAndLayout();
        Check(networkSteamCopyButton.Text=="COPY ADDRESS", "switching back must not revive an old confirmation");
        foyerLobbySelection.TryCycleLanAddress(foyerLanAddresses.Count);
        networkSteamCopyButton.Click();
        Refresh(KeyCode.None,"LAN lan-b:1234  0/4 · Mid-Run:ON","OPEN SEAT",true);
        Check(ClipboardBridge.Text=="lan-b:1234" && networkSteamCopyButton.Text=="COPIED", "copy on newly selected NIC");
        JoinLan("server",7777);
        rows=new[]{new LobbyBoardEntry{Present=true,Host=true,Origin=PeerTransportOrigin.Steam},
            new LobbyBoardEntry{Present=true,Name="Guest",Reconnecting=true,Origin=PeerTransportOrigin.Lan}};
        Refresh(KeyCode.None,"HOST server:7777  2/4","PLAYER · LAN · RECONNECTING",true);
        Check(ClipboardBridge.Text=="lan-b:1234" && networkSteamCopyButton.Text=="COPY ADDRESS",
            "host-to-guest kept old copy feedback: "+networkSteamStatus.Text+" / "+ClipboardBridge.Text+" / "+networkSteamCopyButton.Text);
        networkSteamCopyButton.Click();
        TickAndLayout();
        Check(ClipboardBridge.Text=="server:7777" && networkSteamCopyButton.Text=="COPIED", "guest copied current host address");
        JoinLan("other-server",7777);
        Refresh(KeyCode.None,"HOST other-server:7777  2/4","PLAYER · LAN · RECONNECTING",true);
        Check(ClipboardBridge.Text=="server:7777" && networkSteamCopyButton.Text=="COPY ADDRESS", "guest changed hosts");
        JoinLan("server",7777);
        TickAndLayout();
        Check(networkSteamCopyButton.Text=="COPY ADDRESS", "returning to the previous host must not revive feedback");
        Check(lobbyPanelState.steamBoardChipText[1].IsVisible && steamBoardCache.NameAt(1).Text=="Guest","held card");
        const string prefix="01234567890123456789012345";
        rows[0].Name=prefix+"A";
        rows[1].Name=prefix+"B";
        rows[1].Reconnecting=false;
        Refresh(KeyCode.None,"HOST server:7777  2/4","PLAYER · LAN",true);
        dfLabel first=steamBoardCache.NameAt(0), second=steamBoardCache.NameAt(1);
        Check(first.Text==rows[0].Name && second.Text==rows[1].Name,"wide seats lost distinct suffixes: "+first.Text+" / "+second.Text);
        rows[1].Reconnecting=true;
        Refresh(KeyCode.None,"HOST server:7777  2/4","PLAYER · LAN · RECONNECTING",true);
        Check(second.Text.EndsWith("...") && second.Text.Length*10<=second.Width && second.Tooltip==rows[1].Name,
            "rejoin chip reduces available width but keeps full nickname in tooltip");
        dfGUIManager.Modal=networkMenu;
        second.ScreenBounds=new Rect(930,270,242,32);
        Input.mousePosition=new Vector3(950,Screen.height-280,0);
        TickAndLayout();
        Check(menuGateCaption.Text==rows[1].Name,"hovered clipped name missing from squad heading: "+menuGateCaption.Text);
        Check(!second.IsInteractive && !second.CanFocus && lobbyPanelState.steamBoardChipText[1].IsVisible,
            "hover must preserve focus and the rejoin chip");
        rows[1].Name=prefix+"AAAAAA";
        TickAndLayout();
        Check(menuGateCaption.Text==rows[1].Name && menuGateCaption.GetAutosizeWidth()<=menuGateCaption.Width,
            "renamed occupant must fit the heading under a stationary pointer");
        dfGUIManager.Modal=new dfPanel();
        TickAndLayout();
        Check(menuGateCaption.Text=="SQUAD","modal must suppress hover behind it");
        dfGUIManager.Modal=networkMenu;
        Input.mousePosition=new Vector3(1180,Screen.height-280,0);
        TickAndLayout();
        Check(menuGateCaption.Text=="SQUAD","pointer left the name");
        Input.mousePosition=new Vector3(950,Screen.height-280,0);
        rows[1].Name="Guest";
        TickAndLayout();
        Check(menuGateCaption.Text=="SQUAD","fully visible name must leave the heading alone");
        rows[1].Name=prefix+"B";
        TickAndLayout();
        Check(menuGateCaption.Text==rows[1].Name,"pointer reentered the clipped name");
        rows=new[]{rows[0],default(LobbyBoardEntry),new LobbyBoardEntry{Present=true,Self=true,Name="Local",Origin=PeerTransportOrigin.Steam}};
        Refresh(KeyCode.None,"HOST server:7777  2/4","OPEN SEAT",false);
        Check(menuGateCaption.Text=="SQUAD","departure must clear the hovered nickname");
        dfGUIManager.Modal=null;
        Input.mousePosition=new Vector3();
        Check(!lobbyPanelState.steamBoardChipText[1].IsVisible && steamBoardCache.RoleAt(2).Text=="PLAYER · YOU · Steam","standalone layout replaces held card");
        rows=null;
        Refresh(KeyCode.None,"HOST server:7777  0/4","OPEN SEAT",false);
        Check(steamBoardCache.RoleAt(2).Text=="OPEN SEAT","standalone layout clears old roster");
        networkSteamCopyButton.Click();
        hosting=true;IsClient=false;
        TickAndLayout();
        Check(ClipboardBridge.Text=="server:7777" && networkSteamCopyButton.Text=="COPY ADDRESS", "guest-to-host resets feedback on the same NIC");
        rows=new[]{new LobbyBoardEntry{Present=true,Self=true,Host=true,Name="Host"},
            new LobbyBoardEntry{Present=true,LanSlot=3,Name="Alex"},
            new LobbyBoardEntry{Present=true,LanSlot=2,Reconnecting=true,Name=prefix+"B"}};
        TickAndLayout();
        MemberActions guestActions=memberActions[1];
        Check(guestActions.Kick.IsVisible && !guestActions.Confirm.IsVisible && !memberActions[0].Kick.IsVisible &&
              !memberActions[2].Kick.IsVisible && !memberActions[3].Kick.IsVisible,"only online guest can be kicked");
        guestActions.Kick.Click();
        dfGUIManager.Modal=networkMenu;
        steamBoardCache.NameAt(2).ScreenBounds=new Rect(930,270,242,32);
        Input.mousePosition=new Vector3(950,Screen.height-280,0);
        TickAndLayout();
        Check(menuGateCaption.Text=="Kick Alex?" && guestActions.Confirm.IsVisible && guestActions.Cancel.IsVisible &&
              !guestActions.Kick.IsVisible && !steamBoardCache.RoleAt(1).IsVisible,"named confirmation takes precedence over hover");
        guestActions.Cancel.Click(); TickAndLayout();
        Check(removed==0 && guestActions.Kick.IsVisible,"cancel keeps the member");
        guestActions.Kick.Click(); TickAndLayout();
        rows[1].LanSlot=1; TickAndLayout(); guestActions.Confirm.Click();
        Check(removed==0 && !guestActions.Confirm.IsVisible,"stale row cannot confirm");
        guestActions.Kick.Click(); TickAndLayout(); guestActions.Confirm.Click();
        Check(removed==1,"confirm selected slot");
        rows=null;
        dfGUIManager.Modal=null;
        Input.mousePosition=new Vector3();
    }
    public static int Run(){
        var a=new SteamBoardProjection2667(); var b=new SteamBoardProjection2667(); a.Empty(false);b.Empty(false);
        a.EnsureSteamBoardControls();a.Empty(false);a.Check(a.builds==0,"null panel");
        a.networkMenu=new dfPanel();a.failNotice=true;
        try{a.EnsureSteamBoardControls();throw new Exception("absent injected failure");}catch(ApplicationException){}
        a.Empty(true);a.EnsureSteamBoardControls();a.Check(a.builds==1,"failed build not retried");b.Empty(false);
        a.ClearNativeNetworkMenu();a.Empty(false);a.failNotice=false;a.networkMenu=new dfPanel();
        a.EnsureSteamBoardControls();a.VerifySlots();var oldNotice=a.steamBoardCache.Notice;var old=new Array[4];
        for(int i=0;i<4;i++)old[i]=a.Slots(buffers[i]);
        a.EnsureSteamBoardControls();a.Check(a.builds==2 && a.frames==SteamLobbySession.Capacity && a.steamBoardCache.Notice==oldNotice,"one build");
        b.networkMenu=new dfPanel();b.EnsureSteamBoardControls();b.VerifySlots();b.RosterCases();b.GuestAddressCases();
        for(int i=0;i<4;i++)a.Check(a.Slots(buffers[i])!=b.Slots(buffers[i]),"no shared array");
        a.ClearNativeNetworkMenu();a.Empty(false);b.VerifySlots();
        a.Check(a.memberActions[1]==null && b.memberActions[1]!=null,"menu teardown releases only its own actions");
        a.networkMenu=new dfPanel();a.EnsureSteamBoardControls();a.VerifySlots();a.Check(a.steamBoardCache.Notice!=oldNotice,"fresh notice");
        for(int i=0;i<4;i++)a.Check(a.Slots(buffers[i])!=old[i],"fresh array");
        a.ClearNativeNetworkMenu();a.ClearNativeNetworkMenu();a.Empty(false);return a.checks+b.checks;
    }
}
}
'@
Add-Type -TypeDefinition ($stubs + [Environment]::NewLine + $members + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/nowarn:0414,0649,0169,1701,1702'
$checks = [EtgMultiplayer.SteamBoardProjection2667]::Run()
Write-Output ("PASS T3-P2-W4-02 #2667: {0}; strict C#5 production cache/build/roster/teardown checks={1}" -f $summary,$checks)
