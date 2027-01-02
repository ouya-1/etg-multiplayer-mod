#requires -Version 7.0
# #2706: real source projection; no Unity, Steam, disk build, or network needed.
$ErrorActionPreference='Stop'
$src=Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) src
$files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
$libs=@('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp'|ForEach-Object{Join-Path $PSHOME "$_.dll"})
foreach($lib in $libs){Add-Type -Path $lib}
Add-Type -ReferencedAssemblies ($libs+@('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable','System.Text.RegularExpressions')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W705Scan {
    const string Core="SteamRoomDirectoryVisibilityCore", Handle="steamDirectoryVisibility";
    static HashSet<string> raw=new HashSet<string>{"directoryVisible","steamRoomVisibility","steamMembershipRefreshAt"};
    public static string Owner, Alias, Visibility, Enum, Interval, Refresh, Cancel, Toggle, Tick, Announce, VisibilityField;
    public static bool RecoveryCall,RecoveryMember;
    public static int Flow,PrivateFields,Selections,Invalidations,Shows,Hides,Refreshes,ExternalReads,PortAliases;
    public static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string T(SyntaxNode node){return String.Concat(node.DescendantTokens().Select(x=>x.Text));}
    static bool Mutation(IdentifierNameSyntax id) {
        return id.Ancestors().Any(n=>(n is AssignmentExpressionSyntax && ((AssignmentExpressionSyntax)n).Left.Span.Contains(id.Span))
            || (n is ArgumentSyntax && ((ArgumentSyntax)n).RefOrOutKeyword.RawKind!=0)
            || n.IsKind(SyntaxKind.PreIncrementExpression)||n.IsKind(SyntaxKind.PostIncrementExpression)
            || n.IsKind(SyntaxKind.PreDecrementExpression)||n.IsKind(SyntaxKind.PostDecrementExpression));
    }
    static void Order(string body,params string[] seq){int i=0;foreach(var s in seq){int p=body.IndexOf(s,i,StringComparison.Ordinal);Need(p>=0,"order: "+s);i=p+s.Length;}}
    static string Bind(string text) {
        return text.Replace("port.LobbyId","steamLobbyId").Replace("port.Lobby","steamLobby")
            .Replace("port.IsHostSide()","SteamIsHostSide()").Replace("port.BridgeRoot()","SteamSocketsBridgeRoot()")
            .Replace("port.Text(","MenuText(").Replace("DirectoryBusy","directoryBusy");
    }
    public static void Scan(string src,string file){
        var root=CSharpSyntaxTree.ParseText(src,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        if(file=="EtgMultiplayerSteamRecovery.cs"){
            var begin=root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="Begin");
            Order(T(begin),"!bridge.Retained(target,session,false)","||!bridge.Member(target)","return;}","bridge.Restored();");
            RecoveryCall=true;
        }
        if(file=="EtgMultiplayerSteamBridge.cs"){
            var member=root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="Member" && (x.ExplicitInterfaceSpecifier!=null || x.Ancestors().OfType<ClassDeclarationSyntax>().Any(c=>c.Identifier.ValueText=="SteamMembershipRecoveryPortAdapter")));
            Need(T(member.Body)=="{returnIsActualSteamMember(target,OwnSteamId());}","recovery member adapter");
            RecoveryMember=true;
        }
        foreach(var trivia in root.DescendantTrivia())
            Need(!trivia.IsKind(SyntaxKind.DisabledTextTrivia) || !Regex.IsMatch(trivia.ToString(),@"\b(directoryVisible|steamRoomVisibility|steamMembershipRefreshAt|steamDirectoryVisibility)\b"),"conditional owner access");
        foreach(var t in root.DescendantTokens()){
            if(!t.IsKind(SyntaxKind.IdentifierToken))continue;
            string name=t.ValueText;
            if(!raw.Contains(name) && name!=Handle)continue;
            var cls=t.Parent.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            bool inCore=cls!=null && cls.Identifier.ValueText==Core && file=="EtgMultiplayerSteamRoomDirectoryVisibilityCore.cs";
            if(inCore){
                if(t.Parent is VariableDeclaratorSyntax){
                    var field=t.Parent.Parent.Parent as FieldDeclarationSyntax;
                    Need(field!=null && field.Modifiers.Any(SyntaxKind.PrivateKeyword) && !field.Modifiers.Any(SyntaxKind.StaticKeyword),"nonprivate field");PrivateFields++;
                }
                continue;
            }
            var v=t.Parent as VariableDeclaratorSyntax;
            var p=t.Parent as PropertyDeclarationSyntax;
            var id=t.Parent as IdentifierNameSyntax;
            if(name!=Handle){
                if(p!=null && name=="steamRoomVisibility"){
                    Need(file=="EtgMultiplayerFoyerBossRush.cs" && T(p)=="privateEtgMultiplayer.SteamRoomVisibilitysteamRoomVisibility{get{returnsteamDirectory.RoomVisibility;}}" && Alias==null,"writable alias");
                    Alias=p.ToString();continue;
                }
                Need(name=="steamRoomVisibility" && id!=null && !Mutation(id),"outside raw write/ref/out/access "+file+" "+name);
                if(file=="EtgMultiplayerMenu.cs")ExternalReads++;
                continue;
            }
            if(file=="EtgMultiplayerFoyerBossRush.cs") {
                var port=t.Parent.AncestorsAndSelf().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
                Need(port!=null && T(port)=="privateEtgMultiplayer.SteamRoomDirectoryVisibilityCoresteamDirectoryVisibility{get{returnsteamDirectory.steamDirectoryVisibility;}}","owner escaped via host");
                if(p!=null) PortAliases++;
                continue;
            }
            if(v!=null){
                Need(file=="EtgMultiplayerSteamDirectory.cs" && cls!=null && cls.Identifier.ValueText=="SteamDirectoryCoordinator"
                    && Owner==null && T(v.Parent.Parent)=="internalreadonlySteamRoomDirectoryVisibilityCoresteamDirectoryVisibility=newSteamRoomDirectoryVisibilityCore();","owner lifetime");
                Owner=v.Parent.Parent.ToString();continue;
            }
            var access=t.Parent.Parent as MemberAccessExpressionSyntax;
            if(access!=null && access.Expression!=t.Parent && file=="EtgMultiplayerSteamBridge.cs" && cls!=null && cls.Identifier.ValueText=="SteamMembershipRecoveryPortAdapter" && T(access.Expression)=="plugin" && access.Name.Identifier.ValueText==Handle){
                access=access.Parent as MemberAccessExpressionSyntax;
                Need(access!=null && T(access.Expression)=="plugin."+Handle,"owner escaped");
            }else{
                Need(access!=null && access.Expression==t.Parent,"owner escaped");
            }
            string op=access.Name.Identifier.ValueText;
            if(op=="RoomVisibility" || op=="DirectoryVisible"){Need(!Mutation(id),"owner property written");continue;}
            var call=access.Parent as InvocationExpressionSyntax;
            Need(call!=null && call.Expression==access,"non-call command");
            var method=call.Ancestors().OfType<MethodDeclarationSyntax>().First();
            string m=method.Identifier.ValueText,args=T(call.ArgumentList),body=T(method);
            if(op=="TryBeginMembershipRefresh"){
                Need(m=="RefreshSteamMembership" && args=="(scopeChanged,now,SteamMembershipRefreshSeconds)","unexpected refresh");
                Order(body,"floatnow=Time.unscaledTime;","if(steamDirectoryVisibility.TryBeginMembershipRefresh(scopeChanged,now,SteamMembershipRefreshSeconds)){","steamMembershipLobby=port.LobbyId.m_SteamID;","steamMembershipSession=port.Lobby;","steamMembershipOperation=port.Lobby.OperationGeneration;","steamMembershipOrder.Clear();","try{");Refreshes++;
            }else if(op=="InvalidateMembership"){
                if(m=="FailSteamConnectAttempt"){
                    Need(call.Ancestors().OfType<IfStatementSyntax>().Any(x=>T(x.Condition)=="recovering"),"failure scope");
                    Order(body,"steamRoomDisposition.RecordError(message);",T(call),"SteamMatchmaking.RequestLobbyData(");Flow|=1;
                }else if(m=="OnSteamLobbyChatUpdate"){
                    Order(body,"update.m_ulSteamIDLobby!=steamLobbyId.m_SteamID)return;",T(call),"NoteSteamCallback(","RefreshSteamMembership(","RefreshSteamRoster();");Flow|=2;
                }else if(file=="EtgMultiplayerSteamBridge.cs" && m=="Restored" && method.ExplicitInterfaceSpecifier!=null){
                    Order(body,T(call),"RefreshSteamRoster();","steamRoomDisposition.ClearError();");Flow|=4;
                }else throw new Exception("unapproved invalidation");
                Invalidations++;
            }else if(op=="SelectRoomVisibility"){
                Need(file=="EtgMultiplayerMenu.cs" || m=="ChangeSteamVisibility" || m=="BeginSteamHostLobby" || m=="HandleSteamLobbyEnter" || m=="RefreshSteamRoster","visibility mutated by query/announcement: "+m);
                if(m=="ChangeSteamVisibility"){Order(body,"if(!SteamMatchmaking.SetLobbyType(","returnfalse;}",T(call),"directoryLocations.Publish(","if(SetSteamRoomJoinable(");Flow|=8;}
                if(m=="BeginSteamHostLobby"){Order(body,"steamRoomName=SteamRoomText.Clean(name,64);",T(call),"stringown=OwnSteamId();");Flow|=16;}
                if(m=="RefreshSteamRoster"){Order(body,"steamRoomVisibility==SteamRoomVisibility.Public","==\"friends\")",T(call),"if(!RefreshSteamMembership())");Flow|=32;}
                if(m=="HandleSteamLobbyEnter"){Order(body,"if(ok){","steamRoomName=",T(call),"RefreshSteamRoster();");Flow|=64;}
                Selections++;
            }else if(op=="ShowDirectory"){Need(file=="EtgMultiplayerMenu.cs","unexpected show");Toggle=call.Ancestors().OfType<IfStatementSyntax>().First().ToString();Shows++;}
            else if(op=="HideDirectory"){Need(file=="EtgMultiplayerMenu.cs" || m=="CancelSteamDirectory","unexpected hide");Hides++;}
            else throw new Exception("unreviewed owner command "+op);
        }
        if(file=="EtgMultiplayerSteamDirectory.cs"){
            Enum=root.DescendantNodes().OfType<EnumDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="SteamRoomVisibility").ToString();
            Interval=root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(x=>x.Identifier.ValueText=="SteamMembershipRefreshSeconds").Parent.Parent.ToString();
            var coordinator=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="SteamDirectoryCoordinator");
            var visibility=coordinator.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="RoomVisibility");
            Need(T(visibility)=="internalSteamRoomVisibilityRoomVisibility{get{returnsteamDirectoryVisibility.RoomVisibility;}}","wrong coordinator visibility binding");
            Visibility=visibility.ToString();
            var ms=coordinator.Members.OfType<MethodDeclarationSyntax>();
            Refresh=Bind(ms.Single(x=>x.Identifier.ValueText=="RefreshSteamMembership").ToString());
            Cancel=Bind(ms.Single(x=>x.Identifier.ValueText=="CancelSteamDirectory").ToString());
            Tick=Bind(ms.Single(x=>x.Identifier.ValueText=="ExpireDirectoryJoin").ToString()+Environment.NewLine+
                ms.Single(x=>x.Identifier.ValueText=="TickSteamDirectory").ToString());
            // Execute the real publication conditional and discovery-field row, not a copy of the classification rules.
            var pub=ms.Single(x=>x.Identifier.ValueText=="TickSteamRoomPublication");
            Announce=Bind(pub.DescendantNodes().OfType<IfStatementSyntax>().Single(x=>T(x.Condition)=="port.IsHostSide()").ToString());
            var discovery=ms.Single(x=>x.Identifier.ValueText=="PublishSteamDiscovery");
            VisibilityField=discovery.DescendantNodes().OfType<InitializerExpressionSyntax>().Single(x=>x.Expressions.Count==2 && T(x.Expressions[0])=="\"etgm_visibility\"").ToString();
        }
    }
}
'@
foreach($f in $files){[W705Scan]::Scan([IO.File]::ReadAllText($f.FullName),$f.Name)}
if(![W705Scan]::RecoveryCall -or ![W705Scan]::RecoveryMember -or [W705Scan]::PrivateFields -ne 3 -or [W705Scan]::Flow -ne 127 -or [W705Scan]::Selections -ne 8 -or [W705Scan]::Invalidations -ne 3 -or [W705Scan]::Shows -ne 1 -or [W705Scan]::Hides -ne 2 -or [W705Scan]::Refreshes -ne 1 -or [W705Scan]::ExternalReads -ne 4 -or [W705Scan]::PortAliases -ne 1){throw 'incomplete site inventory'}
$neg=0
foreach($bad in 'steamRoomVisibility=SteamRoomVisibility.Public;','M(ref p.steamRoomVisibility);','M(out p.steamMembershipRefreshAt);','p.directoryVisible=false;'){
    try{[W705Scan]::Scan("class Other { void Bad(){ $bad } }",'negative.cs')}
    catch{if($_.Exception.ToString() -notlike '*outside raw write/ref/out/access*'){throw};$neg++}
}
if($neg -ne 4){throw 'negative control accepted'}
$core=[IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerSteamRoomDirectoryVisibilityCore.cs'))
$model="using System;using System.Collections.Generic;using System.Globalization;"+[Environment]::NewLine+$core+[Environment]::NewLine+'namespace EtgMultiplayer {'+[W705Scan]::Enum+@'
public partial class EtgMultiplayerPlugin {
    class Id {public ulong m_SteamID;}
    static class Time {internal static float unscaledTime;}
    class SteamLobbySession {public const int Capacity=4;public int OperationGeneration,LobbyMembersVersion;public void SetLobbyMembers(List<string> names){LobbyMembersVersion++;}}
    static class SteamMatchmaking {public static int queries;public static bool fail;
        public static int GetNumLobbyMembers(Id id){queries++;if(fail)throw new Exception();return 1;}
        public static Id GetLobbyMemberByIndex(Id id,int n){return new Id{m_SteamID=3};}}
    class Event {public Action Observe;public void Cancel(){Observe();}public void Unregister(){Observe();}}
    class Tail {public Event directoryQuery,directoryDataUpdate;public int directoryGeneration;public float directoryDeadline,directoryJoinDeadline;public HashSet<ulong> directoryPending=new HashSet<ulong>();}
    Tail steamDirectoryTailState=new Tail();bool directoryBusy;string directoryJoinTarget="",directoryError;
    float directoryRefreshAt;int requests;bool hostSide=true;
    class Locations {public int n;public bool pub;public void Publish(Id lobby,bool visible,string unused){n++;pub=visible;}}
    Locations directoryLocations=new Locations();
    EtgMultiplayerPlugin steamDirectory { get { return this; } }
    bool SteamIsHostSide(){return hostSide;}string SteamSocketsBridgeRoot(){return "";}
'@+'void Announce(){'+[W705Scan]::Announce+'} string[] DiscoveryVisibility(){return new string[]'+[W705Scan]::VisibilityField+';}'+@'
    enum NetworkMenuView { Choose, SteamBrowser, Join }
    bool forced;
    void RequestSteamDirectory(bool force){Check(steamDirectoryVisibility.DirectoryVisible,"visible before query");requests++;forced=force;}
    void FailDirectory(string why){directoryBusy=false;}string MenuText(string a,string b){return a;}
    SteamLobbySession steamLobby=new SteamLobbySession(),steamMembershipSession;Id steamLobbyId=new Id{m_SteamID=8};
    ulong steamMembershipLobby;int steamMembershipOperation,steamMembershipPublishedVersion;
    List<ulong> steamMembershipOrder=new List<ulong>();List<string> steamMembershipNames=new List<string>();Dictionary<ulong,string> steamMembershipSnapshot=new Dictionary<ulong,string>();
'@+[W705Scan]::Owner+[W705Scan]::Alias+[W705Scan]::Visibility+[W705Scan]::Interval+[W705Scan]::Refresh+[W705Scan]::Cancel+[W705Scan]::Tick+'void Toggle(bool steamBrowser, NetworkMenuView previous = NetworkMenuView.Choose){'+[W705Scan]::Toggle+'}'+@'
    static int checks;static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    public static int Verify(){
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();
        var c=p.steamDirectoryVisibility;var b=q.steamDirectoryVisibility;
        Check(!c.DirectoryVisible && p.steamRoomVisibility==default(SteamRoomVisibility) && p.steamRoomVisibility==SteamRoomVisibility.Unselected,"defaults");
        Check(c.GetType().FullName=="EtgMultiplayer.SteamRoomDirectoryVisibilityCore" && c.GetType().IsSealed && c.GetType().IsNotPublic,"namespace-level internal sealed owner");
        Check(!c.TryBeginMembershipRefresh(false,-2f,SteamMembershipRefreshSeconds) && c.TryBeginMembershipRefresh(false,-1f,SteamMembershipRefreshSeconds),"initial deadline -1");
        Check(!c.TryBeginMembershipRefresh(false,Single.NaN,SteamMembershipRefreshSeconds),"NaN not expired");
        c.SelectRoomVisibility(SteamRoomVisibility.Public);p.Toggle(true);Check(p.requests==1 && p.forced && c.DirectoryVisible,"show and request");
        var tabs = new EtgMultiplayerPlugin();
        tabs.Toggle(true, NetworkMenuView.SteamBrowser);
        Check(tabs.requests==1 && tabs.forced, "switch list immediately");
        tabs.Toggle(true, NetworkMenuView.Join);
        Check(tabs.requests==2 && !tabs.forced, "return to list respects cooldown");
        p.TickSteamDirectory();Check(p.requests==2,"visible directory tick");p.directoryBusy=true;p.Toggle(false);
        Check(!c.DirectoryVisible && p.directoryBusy && p.requests==2,"leaving hides without clearing busy");
        p.Toggle(true);p.directoryJoinTarget="other";p.steamDirectoryTailState.directoryPending.Add(9);
        string calls="";p.steamDirectoryTailState.directoryQuery=new Event{Observe=delegate{
           Check(!p.directoryBusy && !c.DirectoryVisible && p.steamDirectoryTailState.directoryGeneration==1 && p.steamDirectoryTailState.directoryPending.Count==0 && p.directoryJoinTarget=="","cancel order");calls+="Q";}};
        p.steamDirectoryTailState.directoryDataUpdate=new Event{Observe=delegate{Check(p.steamDirectoryTailState.directoryQuery==null,"unregister after query");calls+="D";}};
        p.CancelSteamDirectory();p.TickSteamDirectory();Check(calls=="QD" && p.steamDirectoryTailState.directoryDataUpdate==null && p.requests==3 && p.steamRoomVisibility==SteamRoomVisibility.Public,"cancel/hide preserves scope");
        p.Announce();Check(p.directoryLocations.n==1 && p.directoryLocations.pub && p.DiscoveryVisibility()[1]=="public" && p.steamRoomVisibility==SteamRoomVisibility.Public,"public announcement reads only");
        c.SelectRoomVisibility(SteamRoomVisibility.Friends);p.Announce();
        Check(p.directoryLocations.n==2 && !p.directoryLocations.pub && p.DiscoveryVisibility()[1]=="friends" && p.steamRoomVisibility==SteamRoomVisibility.Friends,"friends announcement reads only");
        p.hostSide=false;p.Announce();Check(p.directoryLocations.n==2 && p.steamRoomVisibility==SteamRoomVisibility.Friends,"client announcement does not publish or mutate");
        Check(q.DiscoveryVisibility()[1]=="friends" && q.steamRoomVisibility==SteamRoomVisibility.Unselected,"unselected serialization does not commit friends");
        Time.unscaledTime=5f;Check(p.RefreshSteamMembership() && SteamMatchmaking.queries==1,"initial read");
        Time.unscaledTime=5.999f;Check(p.RefreshSteamMembership() && SteamMatchmaking.queries==1,"cached before deadline");
        Time.unscaledTime=6f;Check(p.RefreshSteamMembership() && SteamMatchmaking.queries==2,"inclusive deadline");
        p.steamLobby.OperationGeneration++;Check(p.RefreshSteamMembership() && SteamMatchmaking.queries==3,"generation invalidates");
        p.steamLobby=new SteamLobbySession{OperationGeneration=1};Check(p.RefreshSteamMembership() && SteamMatchmaking.queries==4,"session invalidates");
        p.steamLobbyId.m_SteamID++;Check(p.RefreshSteamMembership() && SteamMatchmaking.queries==5,"lobby invalidates");
        c.InvalidateMembership();SteamMatchmaking.fail=true;Check(!p.RefreshSteamMembership() && SteamMatchmaking.queries==6,"event forces read");
        SteamMatchmaking.fail=false;Check(!p.RefreshSteamMembership() && SteamMatchmaking.queries==6,"deadline recorded before throwing SDK");
        Time.unscaledTime=7f;Check(p.RefreshSteamMembership() && SteamMatchmaking.queries==7,"retry after one second");
        Check(!b.DirectoryVisible && q.steamRoomVisibility==SteamRoomVisibility.Unselected && b.TryBeginMembershipRefresh(false,-1f,2.5f),"second instance");
        Check(!b.TryBeginMembershipRefresh(false,1.499f,SteamMembershipRefreshSeconds) && b.TryBeginMembershipRefresh(false,1.5f,SteamMembershipRefreshSeconds),"deadline uses caller-supplied interval");
        var flags=System.Reflection.BindingFlags.DeclaredOnly|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
        foreach(var f in c.GetType().GetFields(flags))Check(f.IsPrivate && !f.IsStatic && f.FieldType.IsValueType,"private scalar state");
        foreach(var m in c.GetType().GetMethods(flags)){Check(!m.IsStatic && (m.ReturnType==typeof(void)||m.ReturnType.IsValueType),"no object escape");foreach(var arg in m.GetParameters())Check(!arg.ParameterType.IsByRef && arg.ParameterType.IsValueType,"no byref/collection");}
        return checks;
    }
}}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
"PASS #2706 sources=$($files.Count) privateFields=3 directOwners=1 outsideWrites=0 refOut=0 mutableEscapes=0 outsideReaders=4 selected=8 invalidations=3 negatives=$neg CSharp5Checks=$count"
