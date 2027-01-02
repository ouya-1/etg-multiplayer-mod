#requires -Version 7.0
# #2679. Parse the entire production tree at C#5; execute the extracted production owner and teardown.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -File -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W502Audit {
    const string C="NetworkMenuJoinViewCore", holder="networkMenuJoinView";
    static string[] names={"connectionFromBrowser","networkMainMenu","networkSteamCopyButton","steamJoinLobbyTarget","steamJoining"};
    static string[] types={"bool","MainMenuFoyerController","dfButton","string","bool"};
    static CSharpParseOptions opt=new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static string Target(ExpressionSyntax e){
        var p=e as ParenthesizedExpressionSyntax; if(p!=null)return Target(p.Expression);
        var x=e as IdentifierNameSyntax; if(x!=null)return x.Identifier.ValueText;
        var m=e as MemberAccessExpressionSyntax; return m!=null?m.Name.Identifier.ValueText:"";
    }
    static bool Within(SyntaxNode n,ClassDeclarationSyntax core){
        return core!=null && n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()==core;
    }
    static void Scan(SyntaxNode root,ClassDeclarationSyntax core,int[] writes){
        foreach(var n in root.DescendantNodes()){
            ExpressionSyntax e=null; bool alias=false;
            var a=n as AssignmentExpressionSyntax; if(a!=null)e=a.Left;
            var arg=n as ArgumentSyntax; if(arg!=null && arg.RefKindKeyword.RawKind!=0){e=arg.Expression;alias=true;}
            var pre=n as PrefixUnaryExpressionSyntax;
            if(pre!=null && (pre.IsKind(SyntaxKind.PreIncrementExpression)||pre.IsKind(SyntaxKind.PreDecrementExpression)||pre.IsKind(SyntaxKind.AddressOfExpression)))e=pre.Operand;
            var post=n as PostfixUnaryExpressionSyntax;
            if(post!=null && (post.IsKind(SyntaxKind.PostIncrementExpression)||post.IsKind(SyntaxKind.PostDecrementExpression)))e=post.Operand;
            if(e==null)continue; int k=Array.IndexOf(names,Target(e));if(k<0)continue;
            Check(!alias && Within(n,core),"external write/ref/out: "+e+" @ "+e.GetLocation().GetLineSpan());
            writes[k]++;
        }
    }
    static MethodDeclarationSyntax M(TypeDeclarationSyntax p,string m){return p.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText==m);}
    static void Ordered(SyntaxNode node,params string[] parts){
        string s=Flat(node);int i=0;
        foreach(var part in parts){int j=s.IndexOf(part,i,StringComparison.Ordinal);Check(j>=i,"missing/out of order in "+node.Kind()+": "+part);i=j+part.Length;}
    }
    public static string Project(string src,out string summary,out string coreSource) {
        var paths=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);int[] w=new int[5];int outside=0,holders=0,cores=0,browser=0,presentation=0;
        var byFile=new Dictionary<string,ClassDeclarationSyntax>();
        var leafByFile=new Dictionary<string,ClassDeclarationSyntax>();
        ClassDeclarationSyntax core=null,hello=null,teamFlow=null;FieldDeclarationSyntax owner=null;
        foreach(string f in paths){
            var r=CSharpSyntaxTree.ParseText(File.ReadAllText(f),opt,f).GetRoot();
            var classes=r.DescendantNodes().OfType<ClassDeclarationSyntax>().ToArray();
            var c=classes.SingleOrDefault(x=>x.Identifier.ValueText==C);
            if(c!=null){core=c;cores++;}
            if(Path.GetFileName(f)=="EtgMultiplayerTeamEntry.cs")
                teamFlow=classes.Single(x=>x.Identifier.ValueText=="TeamRoomEntryFlow");
            if(Path.GetFileName(f)=="EtgMultiplayerRunIdentityHelloStateCore.cs")
                hello=classes.Single(x=>x.Identifier.ValueText=="RunIdentityHelloStateCore");
            foreach(var p in classes){
                if(p.Identifier.ValueText=="SteamDirectoryCoordinator"||p.Identifier.ValueText=="LobbyBoardPresentation")leafByFile.Add(Path.GetFileName(f),p);
                if(p.Identifier.ValueText=="EtgMultiplayerPlugin"){
                    byFile[Path.GetFileName(f)]=p;
                    foreach(var fld in p.Members.OfType<FieldDeclarationSyntax>()){
                        foreach(var v in fld.Declaration.Variables)if(names.Contains(v.Identifier.ValueText))outside++;
                        if(Flat(fld.Declaration.Type)==C){holders++;owner=fld;}
                    }
                }
            }
            if(c!=null||new[]{"EtgMultiplayerMenu.cs","EtgMultiplayerTeamEntry.cs","EtgMultiplayerCultistSelection.cs","EtgMultiplayerSteamDirectory.cs","EtgMultiplayerSteamBridge.cs","EtgMultiplayerLobbyPanel.cs","EtgMultiplayerBrowserUi.cs","EtgMultiplayerBackgroundInputGuard.cs"}.Contains(Path.GetFileName(f)))Check(!r.ContainsDiagnostics,"parse: "+f);
            Scan(r,c,w);
            if(Path.GetFileName(f)=="EtgMultiplayerBrowserUi.cs"){
                var flow=classes.Single(x=>x.Identifier.ValueText=="RoomBrowserPresentation" && x.Parent is NamespaceDeclarationSyntax);
                Check(((CompilationUnitSyntax)r).Usings.Any(u=>Flat(u)=="usingRoomBrowserNative=EtgMultiplayer.EtgMultiplayerPlugin.RoomBrowserHost;"),"browser host alias");
                var controls=flow.Members.OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="BrowserControlsManager");
                var build=M(controls,"EnsureBuilt");
                Check(Flat(build.ParameterList)=="(RoomBrowserNativehost)","real browser host parameter");
                Ordered(M(flow,"EnsureBrowserControls"),"BrowserControlsManagercontrols=host.Controls;","if(!controls.EnsureBuilt(host))return;");
                Check(!r.DescendantNodes().OfType<IdentifierNameSyntax>().Any(x=>x.Identifier.ValueText=="networkMainMenu"),"browser must read the menu via its host");
                browser=r.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Count(x=>Flat(x)=="host.Template");
                Ordered(build,"browserSearch.Font=host.Template.Font;","browserSearch.TextScale=host.Template.TextScale*0.65f;");
            }
            if(Path.GetFileName(f)=="EtgMultiplayerLobbyPresentation.cs")presentation=r.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Count(x=>Flat(x)=="host.LinkProblem");
        }
        Check(cores==1&&holders==1&&outside==0&&Flat(owner)=="privatereadonly"+C+holder+"=new"+C+"();","one private per-instance owner");
        var ns=core.Parent as NamespaceDeclarationSyntax;
        Check(ns!=null && ns.Parent is CompilationUnitSyntax && ns.Name.ToString()=="EtgMultiplayer" &&
            core.Modifiers.ToString()=="internal sealed","namespace-level internal sealed core");
        Check(Path.GetFileName(core.SyntaxTree.FilePath)=="EtgMultiplayerNetworkMenuJoinViewCore.cs" &&
            !core.SyntaxTree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().Any(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin"),"core file cannot be a plugin partial");
        Check(owner.Parent==byFile["EtgMultiplayerMenu.cs"],"holder belongs to menu plugin");
        coreSource=core.SyntaxTree.GetText().ToString();
        var fields=core.Members.OfType<FieldDeclarationSyntax>().ToArray();
        Check(fields.Length==5 && w.SequenceEqual(new[]{2,2,2,2,3}),"core field/write counts: "+string.Join(",",w));
        for(int i=0;i<5;i++)Check(fields.Any(f=>Flat(f)=="private"+types[i]+names[i]+(i==3?"=\"\"":"")+";"),"backing field: "+names[i]);
        // Closed scalar/reference-only data shape; the only exposed object types are the two native UI references.
        var props=core.Members.OfType<PropertyDeclarationSyntax>().ToArray();
        Check(props.Length==4&&props.All(p=>p.AccessorList.Accessors.Count==1&&p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)),"core getter escapes");
        Check(core.Members.OfType<MethodDeclarationSyntax>().All(m=>Flat(m.ReturnType)=="void"&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"method escape");
        var menu=byFile["EtgMultiplayerMenu.cs"];var team=byFile["EtgMultiplayerCultistSelection.cs"];var dir=leafByFile["EtgMultiplayerSteamDirectory.cs"];var bridge=byFile["EtgMultiplayerSteamBridge.cs"];var panel=leafByFile["EtgMultiplayerLobbyPanel.cs"];
        var views=menu.Members.OfType<PropertyDeclarationSyntax>().Where(x=>names.Contains(x.Identifier.ValueText)).ToArray();
        var browserPlugin=byFile["EtgMultiplayerBackgroundInputGuard.cs"];
        Check(Flat(M(browserPlugin,"EnsureBrowserControls").Body)=="{RoomBrowserPresentation.EnsureBrowserControls(newRoomBrowserHost(this));}","browser entry forwarder");
        var browserHost=browserPlugin.Members.OfType<StructDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="RoomBrowserHost");
        var template=browserHost.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText=="Template");
        Check(Flat(template)=="internaldfButtonTemplate{get{returnowner.networkMainMenu.NewGameButton;}}","browser template must read this menu's real new-game button");
        Check(views.Length==4&&browser==2&&presentation==1,"compatible readers");
        var linkProblem=byFile["EtgMultiplayerLifecycle.cs"].DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="LinkProblem");
        Check(Flat(linkProblem.AccessorList)=="{get{return!owner.HasManualPeer&&!owner.hosting&&!owner.steamJoining?owner.linkError:null;}}","lobby reads joining state through its host");
        foreach(var p in views)Check(p.Modifiers.Any(SyntaxKind.PrivateKeyword)&&p.AccessorList.Accessors.Count==1&&p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration),"getter-only "+p.Identifier);
        Check(Flat(M(core,"SteamJoinAccepted").Body)=="{steamJoining=true;steamJoinLobbyTarget=target;}","entry writes/order");
        Check(Flat(M(core,"ClearSteamJoin").Body)=="{steamJoining=false;steamJoinLobbyTarget=\"\";}","clear order");
        Check(Flat(M(core,"DirectJoinAccepted").Body)=="{steamJoining=false;}","direct join must not clear target");
        const string h="networkMenuJoinView.";
        Ordered(M(menu,"BeginMenuJoining"),"if(networkMenuView!=NetworkMenuView.Join)return;",h+"ClearBrowserOrigin();","if(!BeginSteamJoinLobby(target))","return;}",h+"SteamJoinAccepted(target);","joinClock.BeginAttempt","SetNetworkMenuView(NetworkMenuView.Connecting);","DirectJoinSource.Menu");
        Ordered(M(menu,"JoinDirect"),"if(!BeginClientConnection(target))","yieldbreak;}",h+"DirectJoinAccepted();","joinClock.BeginAttempt");
        Ordered(M(dir,"OnDirectoryData"),"try{","if(data.m_bSuccess==0)","if(room==null||!room.Joinable)","if(!port.Join(id))","return;}","port.DirectoryJoinAccepted(id);","catch(");
        var directoryPort=byFile["EtgMultiplayerFoyerBossRush.cs"].Members.OfType<StructDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="SteamDirectoryHost");
        Check(Flat(M(directoryPort,"Join").Body)=="{returnowner.BeginSteamJoinLobby(id);}","directory join uses the real Steam join");
        Ordered(M(directoryPort,"DirectoryJoinAccepted").Body,"owner."+h+"SteamJoinAccepted(id);","owner."+h+"MarkDirectoryOrigin();","owner.joinClock.BeginAttempt","owner.SetNetworkMenuView(NetworkMenuView.Connecting);");
        Ordered(M(menu,"BackFromNetworkMenu"),"CancelPendingMenuJoin();","SetNetworkMenuView(connectionFromBrowser?NetworkMenuView.SteamBrowser:NetworkMenuView.Join);",h+"ClearBrowserOrigin();");
        Ordered(M(menu,"CancelPendingMenuJoin"),"ResetLocalSessionState();","if(steamJoining||","LeaveSteamLobby(\"menu-cancel\");","ClearPendingSteamJoin();");
        Check(Flat(M(team,"ClearPendingSteamJoin").Body)=="{"+h+"ClearSteamJoin();}","cancel clear");
        var binds=bridge.Members.OfType<MethodDeclarationSyntax>().Where(m=>Flat(m).Contains(h+"ClearSteamJoin();")).ToArray();
        var helloOwner=byFile["EtgMultiplayerSessionAuthorityAccess.cs"].Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="runIdentityHello"));
        Check(Flat(helloOwner)=="privatereadonlyRunIdentityHelloStateCorerunIdentityHello=newRunIdentityHelloStateCore();" &&
            hello!=null && Flat(M(hello,"RequestImmediateHello").Body)=="{remainingHelloSeconds=0f;}","delegated immediate hello must still reset the timer to zero");
        Check(binds.Length==2,"both Steam binds");foreach(var m in binds)Ordered(m,"if(ReconnectCurrentClient(target))return;","PrepareClientRecovery(target);","SetManualPeer(target);","runIdentityHello.RequestImmediateHello();",h+"ClearSteamJoin();");
        Ordered(M(menu,"ConfigureNetworkMenuEntry"),"if(networkMainMenu!=menu){ClearNativeNetworkMenu();",h+"BindMainMenu(menu);");
        Ordered(M(menu,"EnterFoyerFromNetworkMenu"),"MainMenuFoyerControllermenu=networkMainMenu;","if(menu==null)menu=UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();","if(menu==null){",h+"BindMainMenu(menu);");
        Check(Flat(M(team,"ShowTeamRoom").Body)=="{TeamRoomEntryFlow.Show(newTeamRoomPort(this));}","show current owner");
        Check(Flat(M(team,"StartTeamCharacterSelection").Body)=="{returnTeamRoomEntryFlow.Start(newTeamRoomPort(this));}","start current owner");
        var port=team.Members.OfType<StructDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="TeamRoomPort");
        var ensure=port.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="EnsureMainMenu");
        Check(Flat(ensure.Body)=="{if(owner.networkMainMenu==null)owner."+h+"BindMainMenu(UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>());returnowner.networkMainMenu!=null;}","guarded lazy main menu bind");
        Ordered(M(teamFlow,"Show"),"if(!room.EnsureMainMenu())return;","room.Join(","room.ShowPanel();");
        Ordered(M(teamFlow,"Start"),"!room.CanSelect||!room.AdmissionsClear()||!room.EnsureMainMenu())returnfalse;","room.Commit();","room.EnterFoyer();");
        Ordered(M(panel,"EnsureSteamBoardControls"),"boardPort.steamBoardCache.InstallNotice(","boardPort."+h+"InstallCopyButton(boardPort.CreateNetworkMenuButton(\"EtgmSteamCopy\",delegate","boardPort.networkLanCopyButton=boardPort.CreateNetworkMenuButton(");
        var boardPort=menu.Members.OfType<StructDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="LobbyBoardPort");
        var joinView=boardPort.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText==holder);
        Check(Flat(joinView.AccessorList)=="{get{returnowner.networkMenuJoinView;}}","board port uses the real join owner");
        var clear=M(menu,"ClearNativeNetworkMenu");
        Ordered(clear,"CloseNativeNetworkMenu(false);","networkMenu=null;",h+"ReleaseMainMenu();","steamBoardCache.ClearForRebuild();",h+"ReleaseCopyButton();","ClearBrowserPresentation();");
        string[] negatives={"p.networkMainMenu=x;","F(ref p.networkSteamCopyButton);","F(out steamJoinLobbyTarget);","++p.steamJoining;","connectionFromBrowser|=b;"};
        foreach(var s in negatives){bool rejected=false;var n=CSharpSyntaxTree.ParseText("class Bad{void X(){"+s+"}}",opt).GetRoot();Check(!n.ContainsDiagnostics,"negative syntax");try{Scan(n,null,new int[5]);}catch(InvalidOperationException){rejected=true;}Check(rejected,"missed negative "+s);}
        summary="src="+paths.Length+" fields=5->1 owner; core private=5; raw assignments=21->11 inside (2/2/2/2/3), plus one empty initializer; external writes/ref/out=0; mutable collections=0; BrowserUi template/LobbyPresentation reads=2/1; negatives="+negatives.Length;
        return owner.ToString()+"\n"+string.Join("\n",views.Select(p=>p.ToString()))+"\n"+clear.ToString();
    }
}
'@
$summary=''
$coreSource=''
$members=[W502Audit]::Project($src,[ref]$summary,[ref]$coreSource)
$fixture=@'
using System;
using System.Reflection;
using EtgMultiplayer;
class MainMenuFoyerController {}
class dfButton {}
class Panel { public object gameObject=new object(); }
namespace UnityEngine {class Object {public static void Destroy(object o){}}}
public class W502Projection {
'@
$runtime=@'
    private class Cache {internal Action onReset; internal void ClearForRebuild(){if(onReset!=null)onReset();}}
    private class Tail {internal object networkInputMaterial;}
    private class Board {
        internal bool cleared;
        internal void ClearMemberControls(){cleared=true;}
    }
    private class LobbyState {internal Board Presentation=new Board();}
    LobbyState lobbyPanelState=new LobbyState();
    Panel networkMenu; Tail menuTailState=new Tail(); object networkSteamRoomNameInput,networkSteamRoomRows;
    Cache steamBoardCache=new Cache(),browserControls=new Cache(),lobbyChrome=new Cache();
    void CloseNativeNetworkMenu(bool restore){} void ClearBrowserPresentation(){}
    string Target(){return (string)typeof(NetworkMenuJoinViewCore).GetField("steamJoinLobbyTarget",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(networkMenuJoinView);}
    static void Expect(bool b,string s){if(!b)throw new Exception(s);}
    bool Defaults(){return !connectionFromBrowser&&!steamJoining&&Target()==""&&networkMainMenu==null&&networkSteamCopyButton==null;}
    public static string Verify(){
        var a=new W502Projection();var b=new W502Projection();var v=a.networkMenuJoinView;
        Expect(a.Defaults()&&b.Defaults()&&!object.ReferenceEquals(v,b.networkMenuJoinView),"defaults/instance isolation");
        v.SteamJoinAccepted("id");Expect(a.steamJoining&&a.Target()=="id"&&!a.connectionFromBrowser,"manual Steam accepted");
        v.MarkDirectoryOrigin();v.SteamJoinAccepted("room");Expect(a.connectionFromBrowser&&a.steamJoining&&a.Target()=="room","Steam acceptance cannot erase directory origin");
        v.DirectJoinAccepted();Expect(!a.steamJoining&&a.connectionFromBrowser&&a.Target()=="room","direct join touches only flag");
        v.ClearBrowserOrigin();Expect(!a.connectionFromBrowser&&a.Target()=="room","manual/back origin reset");
        v.MarkDirectoryOrigin();v.SteamJoinAccepted("again");v.ClearSteamJoin();
        Expect(!a.steamJoining&&a.Target()==""&&a.connectionFromBrowser,"clear retains origin for return page");
        var menu=new MainMenuFoyerController();var button=new dfButton();v.BindMainMenu(menu);v.InstallCopyButton(button);
        Expect(a.networkMainMenu==menu&&a.networkSteamCopyButton==button&&b.Defaults(),"native handles, isolation");
        v.SteamJoinAccepted("pending");int observed=0;a.steamBoardCache.onReset=delegate{
            Expect(a.networkMainMenu==null&&a.networkSteamCopyButton==button,"actual cache reset boundary");observed++;};
        a.ClearNativeNetworkMenu();Expect(observed==1&&a.networkSteamCopyButton==null&&a.connectionFromBrowser&&a.steamJoining&&a.Target()=="pending"&&b.Defaults(),"teardown does not reset join");
        Expect(a.lobbyPanelState.Presentation.cleared&&!b.lobbyPanelState.Presentation.cleared,"teardown clears only this menu's member controls");
        return "C#5 actual owner+read views+native teardown: defaults, manual/directory/LAN, bind/cancel, cache boundary and instance isolation PASS";
    }
}
'@
Add-Type -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649' -TypeDefinition ($fixture+"~NL~"+$members+"~NL~"+$runtime+"~NL~"+$coreSource).Replace('~NL~',[Environment]::NewLine)
Write-Output $summary
Write-Output ([W502Projection]::Verify())
Write-Output 'PASS T3-P2-W5-02'
