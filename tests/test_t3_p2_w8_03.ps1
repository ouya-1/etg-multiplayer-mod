#requires -Version 7.0
# #2715: no game, network enumeration, or on-disk compiler outputs.
$ErrorActionPreference = 'Stop'
try {
    Add-Type -AssemblyName Microsoft.CodeAnalysis
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $paths = @([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator))
    $paths += @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
    function Compile-InMemory([string]$source) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
        $c = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('FoyerNav' + [guid]::NewGuid().ToString('N')), [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $options)
        $stream = [IO.MemoryStream]::new()
        try {
            $result = $c.Emit($stream)
            if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
            [Reflection.Assembly]::Load($stream.ToArray())
        } finally { $stream.Dispose() }
    }

    $audit = Compile-InMemory @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class FoyerNavAudit
{
    const string Core = "FoyerLobbyNavigationCore", Holder = "foyerLobbySelection";
    static readonly string[] Fields = { "foyerLobbyCollapsed", "foyerLanIndex" };
    static readonly CSharpParseOptions Parse = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string why) { if (!ok) throw new Exception(why); }
    static string Flat(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Inside(IdentifierNameSyntax n) {
        var t = n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        return t != null && t.Identifier.ValueText == Core;
    }
    static ExpressionSyntax Qualified(IdentifierNameSyntax id) {
        var m = id.Parent as MemberAccessExpressionSyntax;
        ExpressionSyntax e = m != null && m.Name == id ? (ExpressionSyntax)m : id;
        while (e.Parent is ParenthesizedExpressionSyntax) e = (ExpressionSyntax)e.Parent;
        return e;
    }
    static string Mutation(IdentifierNameSyntax id) {
        var e = Qualified(id); var p = e.Parent;
        var a = p as ArgumentSyntax;
        if (a != null && a.RefKindKeyword.RawKind != 0 || p is RefExpressionSyntax
            || p.IsKind(SyntaxKind.AddressOfExpression) || p.IsKind(SyntaxKind.MakeRefExpression)) return "escape";
        var assign = p as AssignmentExpressionSyntax;
        if (assign != null && assign.Left == e || p.IsKind(SyntaxKind.PostIncrementExpression)
            || p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression)
            || p.IsKind(SyntaxKind.PostDecrementExpression)) return "write";
        return null;
    }
    static string Violation(IdentifierNameSyntax id) {
        if (!Fields.Contains(id.Identifier.ValueText)) return null;
        string op = Mutation(id);
        return op == "escape" || op != null && !Inside(id) ? op : null;
    }
    static string Callback(MethodDeclarationSyntax method, string button) {
        var a = method.DescendantNodes().OfType<AssignmentExpressionSyntax>().Single(x => Flat(x.Left) == button);
        return a.Right.DescendantNodes().OfType<AnonymousMethodExpressionSyntax>().Single().Block.ToString();
    }
    static IfStatementSyntax Gate(MethodDeclarationSyntax m, string condition) {
        return m.DescendantNodes().OfType<IfStatementSyntax>().Single(i => Flat(i.Condition) == condition);
    }
    static string Body(IEnumerable<StatementSyntax> s) { return "{\n" + String.Join("\n",s.Select(v => v.ToString())) + "\n}"; }
    public static string[] Project(string src, string harness)
    {
        var methods = new Dictionary<string,MethodDeclarationSyntax>();
        string[] required = { "ResetFoyerLobby","SetFoyerLobbyCollapsed","StartTeamCharacterSelection","TickNativeNetworkMenu",
            "CreateNativeNetworkMenu","EnsureSteamBoardControls","HoldFoyerLobbyInput" };
        var views = new Dictionary<string,PropertyDeclarationSyntax>();
        var fixtureTypes = new List<BaseTypeDeclarationSyntax>();
        string[] fixtureNames = { "SteamRoomDirectoryVisibilityCore", "SteamRoomVisibility", "SessionAdmissionTransitionsCore", "TeamRoomEntryFlow" };
        var teamPorts = new List<StructDeclarationSyntax>();
        ClassDeclarationSyntax core = null; FieldDeclarationSyntax holder = null; int files = 0, insideWrites = 0, outsideReads = 0;
        foreach (string file in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)) {
            files++;
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file),Parse,file).GetRoot();
            foreach (var ns in root.ChildNodes().OfType<NamespaceDeclarationSyntax>().Where(n => n.Name.ToString()=="EtgMultiplayer"))
                fixtureTypes.AddRange(ns.Members.OfType<BaseTypeDeclarationSyntax>().Where(t => fixtureNames.Contains(t.Identifier.ValueText)));
            foreach (var tr in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia) || t.IsKind(SyntaxKind.SkippedTokensTrivia)))
                Need(!SyntaxFactory.ParseTokens(tr.ToString()).Any(t => Fields.Contains(t.ValueText) || t.ValueText == Holder),
                    "unexamined target in inactive or skipped text: " + file);
            foreach (var c in root.DescendantNodes().OfType<ClassDeclarationSyntax>()) {
                if (c.Identifier.ValueText == Core) { Need(core == null,"duplicate core"); core = c; }
                foreach (var f in c.Members.OfType<FieldDeclarationSyntax>())
                foreach (var v in f.Declaration.Variables) {
                    if (Fields.Contains(v.Identifier.ValueText)) Need(c.Identifier.ValueText == Core,"field outside owner: " + v.GetLocation().GetLineSpan());
                    if (Flat(f.Declaration.Type) == Core || v.Identifier.ValueText == Holder) {
                        Need(c.Identifier.ValueText == "EtgMultiplayerPlugin" && holder == null,"multiple owners"); holder = f;
                    }
                }
                if (c.Identifier.ValueText != "EtgMultiplayerPlugin") continue;
                teamPorts.AddRange(c.Members.OfType<StructDeclarationSyntax>().Where(t => t.Identifier.ValueText == "TeamRoomPort"));
                foreach (var m in c.Members.OfType<MethodDeclarationSyntax>().Where(x => required.Contains(x.Identifier.ValueText))) methods.Add(m.Identifier.ValueText,m);
                foreach (var p in c.Members.OfType<PropertyDeclarationSyntax>().Where(x => Fields.Contains(x.Identifier.ValueText))) views.Add(p.Identifier.ValueText,p);
            }
            foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>()) {
                string name = id.Identifier.ValueText;
                if (Fields.Contains(name)) {
                    string why = Violation(id);
                    Need(why == null,why + " outside ownership: " + id.GetLocation().GetLineSpan());
                    if (Inside(id)) { if (Mutation(id) == "write") insideWrites++; }
                    else outsideReads++;
                }
                if (name == Holder) {
                    var e = Qualified(id); var call = e.Parent as MemberAccessExpressionSyntax;
                    Need(call != null && call.Expression == e && Mutation((IdentifierNameSyntax)call.Name) == null,
                        "owner or view rebinding/escape: " + id.GetLocation().GetLineSpan());
                }
            }
        }
        Need(core != null && core.Modifiers.Any(SyntaxKind.SealedKeyword) && Flat(holder) == "privatereadonly"+Core+Holder+"=new"+Core+"();","unique instance owner");
        var actualFields = core.Members.OfType<FieldDeclarationSyntax>().Select(Flat).ToArray();
        Need(actualFields.Length == 2 && actualFields.Contains("privateboolfoyerLobbyCollapsed;") && actualFields.Contains("privateintfoyerLanIndex;"),"two private instance fields");
        var reads = core.Members.OfType<PropertyDeclarationSyntax>().Select(Flat).ToArray();
        Need(reads.Length == 2 && reads.Contains("internalboolIsCollapsed{get{returnfoyerLobbyCollapsed;}}")
            && reads.Contains("internalintLanIndex{get{returnfoyerLanIndex;}}"),"only primitive getter views");
        var commands = core.Members.OfType<MethodDeclarationSyntax>().ToArray();
        Need(core.Members.Count == 2+2+4 && commands.Length == 4 && commands.All(m => !m.Modifiers.Any(SyntaxKind.StaticKeyword)
            && (Flat(m.ReturnType) == "void" || Flat(m.ReturnType) == "bool") && m.ParameterList.Parameters.All(p => Flat(p.Type) == "int" && p.Modifiers.Count == 0)),
            "commands may not expose mutable state, directly or by reference");
        Need(Flat(views[Fields[0]]) == "privateboolfoyerLobbyCollapsed{get{returnfoyerLobbySelection.IsCollapsed;}}"
            && Flat(views[Fields[1]]) == "privateintfoyerLanIndex{get{returnfoyerLobbySelection.LanIndex;}}","read-only legacy views");
        string[] cases = { "x.foyerLanIndex += 1;", "++this.foyerLanIndex;", "F(ref foyerLobbyCollapsed);", "G(out x.foyerLanIndex);" };
        for (int i=0;i<cases.Length;i++) {
            var bad = CSharpSyntaxTree.ParseText("class Other {void M(){"+cases[i]+"}}",Parse).GetRoot();
            var found = bad.DescendantNodes().OfType<IdentifierNameSyntax>().Select(Violation).Where(x => x != null);
            Need(found.SequenceEqual(new[]{i < 2 ? "write" : "escape"}),"negative control accepted: "+cases[i]);
        }

        var reset = methods["ResetFoyerLobby"].Body.Statements.SkipWhile(s => Flat(s) != Holder+".Collapse();").ToList();
        int clear = reset.FindIndex(s => Flat(s) == "foyerLanAddresses.Clear();");
        int zero = reset.FindIndex(s => Flat(s) == Holder+".ResetLanSelection();");
        Need(clear >= 0 && zero >= 0 && Flat(reset.Last()) == "HideFoyerLobby();","missing reset phases");
        var swapped = reset.ToList(); swapped[clear] = reset[zero]; swapped[zero] = reset[clear];
        var tick = methods["TickNativeNetworkMenu"];
        var granted = Gate(tick,"networkMenuView==NetworkMenuView.Steam&&IsClient&&clientTeamEntryGranted&&mySlot>0&&link==LinkState.Connected");
        var start = Gate(tick,"joinClock.ConnectedAt<0f");
        var timed = Gate(tick,"Time.unscaledTime-joinClock.ConnectedAt>0.35f");
        var timedParent = timed.Ancestors().OfType<IfStatementSyntax>().First();
        Need(Flat(timedParent.Condition) == "mySlot>0&&link==LinkState.Connected" && timed.Parent == start.Parent
            && ((BlockSyntax)start.Parent).Statements.IndexOf(start)+1 == ((BlockSyntax)timed.Parent).Statements.IndexOf(timed),
            "original connected branch / delay start order");
        Need(Flat(methods["HoldFoyerLobbyInput"].Body.Statements[0]) == "if(foyerLobbyCollapsed){ReleaseFoyerLobbyInput();return;}","collapsed must release input");
        // Keep the real Start -> Open path, its host port, and the original forwarding method.
        var flow = fixtureTypes.OfType<ClassDeclarationSyntax>().Single(t => t.Identifier.ValueText == "TeamRoomEntryFlow");
        var slice = flow.WithMembers(SyntaxFactory.List<MemberDeclarationSyntax>(flow.Members.OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText == "Start" || m.Identifier.ValueText == "Open")));
        fixtureTypes.Remove(flow); fixtureTypes.Add(slice);
        var access = new HashSet<string>(slice.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
            .Where(m => Flat(m.Expression) == "room").Select(m => m.Name.Identifier.ValueText)) { "GetEnumerator" };
        var port = teamPorts.Single();
        port = port.WithMembers(SyntaxFactory.List(port.Members.Where(m => m is ConstructorDeclarationSyntax
            || m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v => v.Identifier.ValueText == "owner")
            || m is PropertyDeclarationSyntax && access.Contains(((PropertyDeclarationSyntax)m).Identifier.ValueText)
            || m is MethodDeclarationSyntax && access.Contains(((MethodDeclarationSyntax)m).Identifier.ValueText))));
        string projection = harness.Replace("/*CORE*/",core.ToString()).Replace("/*OWNER*/",holder.ToString())
            .Replace("/*TEAM_PORT*/",port.ToString())
            .Replace("/*FIXTURE_TYPES*/",String.Join("\n",fixtureTypes.Select(t => t.ToString())))
            .Replace("/*READS*/",String.Join("\n",Fields.Select(n => views[n].ToString())))
            .Replace("/*TOGGLE*/",methods["SetFoyerLobbyCollapsed"].ToString()).Replace("/*TEAM*/",methods["StartTeamCharacterSelection"].ToString())
            .Replace("/*MENU*/",Callback(methods["CreateNativeNetworkMenu"],"networkSteamHostButton"))
            .Replace("/*PANEL*/",Callback(methods["EnsureSteamBoardControls"],"networkLanSwitchButton"))
            .Replace("/*GRANTED*/",Body(new StatementSyntax[]{granted})).Replace("/*TIMED*/",Body(new StatementSyntax[]{start,timed}));
        return new[]{projection.Replace("/*RESET*/",Body(reset)),projection.Replace("/*RESET*/",Body(swapped)),
            String.Format("Roslyn src={0}; plugin target fields 2->0 (+1 readonly core); core fields=2; core writes={1}, external direct writes=0, ref/out=0, mutable escapes=0; outside read sites={2}",files,insideWrites,outsideReads)};
    }
}
'@

    $harness = @'
using System;
using System.Collections.Generic;
namespace UnityEngine { static class Object { internal static T FindObjectOfType<T>() where T : class { return null; } } }
namespace EtgMultiplayer {
    using EtgMultiplayerPlugin = EtgMultiplayer.FoyerNavProbe;
    using Room = EtgMultiplayer.FoyerNavProbe.TeamRoomPort;
    using Peer = EtgMultiplayer.FoyerNavProbe.Peer;
    struct PeerHandle {}
    /*FIXTURE_TYPES*/
    /*CORE*/
    public sealed class FoyerNavProbe {
        /*OWNER*/
        /*READS*/
        /*TOGGLE*/
        /*TEAM_PORT*/
        /*TEAM*/
        void MenuLan() /*MENU*/
        void PanelLan() /*PANEL*/
        void GrantedBranch() /*GRANTED*/
        void ConnectedDelay() /*TIMED*/
        void ResetTail() /*RESET*/

        sealed class Addresses : List<string> { internal Action BeforeClear; public new void Clear(){ if(BeforeClear!=null) BeforeClear(); base.Clear(); } }
        readonly Addresses foyerLanAddresses = new Addresses();
        sealed class Panel { internal float lanCopyFeedbackUntil; }
        readonly Panel lobbyPanelState = new Panel();
        enum NetworkMenuView { Other, Steam, SteamCreate }
        enum LinkState { Offline, Connected }
        readonly SteamRoomDirectoryVisibilityCore steamDirectoryVisibility = new SteamRoomDirectoryVisibilityCore();
        readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
        bool clientTeamEntryGranted { get { return sessionAdmission.ClientTeamEntryGranted; } }
        NetworkMenuView networkMenuView; LinkState link;
        bool hosting, IsClient, roomOpen, SteamHasLobby, admissions, browserCreatingRoom, pendingRuleEditMenu, foyerLanScanned;
        static class Foyer { internal const bool DoMainMenu=true; }
        bool sessionStarted { get { return !roomOpen; } } bool teamRoomJoined;
        int scans, invites, entered; byte mySlot, lobbyLocalCharacter; readonly uint[] lobbyAcknowledgedRequests = new uint[1];
        Action onScan, onHide;
        bool TeamRoomOpen() { return roomOpen; }
        bool LobbyAdmissionsClear() { return admissions; }
        void SetNetworkMenuView(NetworkMenuView v) { networkMenuView = v; }
        void ScanFoyerLanAddresses() { scans++; if(onScan!=null) { var action=onScan; onScan=null; action(); } }
        void SteamInviteFromGame() { invites++; }
        void HideFoyerLobby() { if(onHide!=null) onHide(); }
        void EnterFoyerFromNetworkMenu() { Check(foyerLobbyCollapsed,"collapse before entering"); entered++; }
        sealed class Entry { internal bool Committed; internal Action OnReset; internal void CommitEntry(){ Committed=true; }
            internal void ResetForLobbyReturn(){ Committed=false; if(OnReset!=null) OnReset(); } }
        readonly Entry teamEntry = new Entry();
        bool teamEntryCommitted { get { return teamEntry.Committed; } }
        sealed class GameManager { internal static bool HasInstance=true; internal static GameManager Instance=new GameManager(); internal bool IsLoadingLevel; }
        sealed class MainMenuFoyerController {}
        sealed class JoinView { internal void BindMainMenu(MainMenuFoyerController m) {} }
        readonly JoinView networkMenuJoinView = new JoinView();
        MainMenuFoyerController networkMainMenu = new MainMenuFoyerController();
        internal sealed class Peer { internal byte assignedSlot; internal bool contentVerified; }
        readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        object BuildSlotAssignment(Peer p){ return null; } void SendTo(object packet,PeerHandle h) {}
        sealed class Roster { internal void AnnounceOnNextTick() {} } readonly Roster rosterAnnouncements=new Roster();
        sealed class Clock { internal float ConnectedAt=-1; internal void MarkConnected(float t){ConnectedAt=t;} }
        readonly Clock joinClock=new Clock(); static class Time { internal static float unscaledTime; }
        static int checks;
        static void Check(bool ok,string why){ if(!ok) throw new Exception(why); checks++; }

        public static int Run() {
            checks=0; var a=new FoyerNavProbe(); var b=new FoyerNavProbe();
            Check(!a.foyerLobbyCollapsed && a.foyerLanIndex==0 && !b.foyerLobbyCollapsed && b.foyerLanIndex==0,"defaults");
            a.SetFoyerLobbyCollapsed(true); Check(a.foyerLobbyCollapsed && !b.foyerLobbyCollapsed,"isolated collapse");
            a.SetFoyerLobbyCollapsed(false); Check(!a.foyerLobbyCollapsed,"expand");
            a.networkMenuView=NetworkMenuView.Steam; a.roomOpen=true; a.lobbyPanelState.lanCopyFeedbackUntil=7;
            a.MenuLan(); a.PanelLan();
            Check(a.foyerLanIndex==0 && a.lobbyPanelState.lanCopyFeedbackUntil==7 && a.scans==2,"empty list: neither callback switches");
            a.foyerLanAddresses.Add("A"); a.MenuLan(); a.PanelLan();
            Check(a.foyerLanIndex==0 && a.lobbyPanelState.lanCopyFeedbackUntil==7 && a.scans==4,"single address: no feedback reset");
            a.onScan=delegate{a.foyerLanAddresses.Add("B");}; a.MenuLan();
            Check(a.foyerLanIndex==1 && a.foyerLanAddresses[a.foyerLanIndex]=="B" && a.lobbyPanelState.lanCopyFeedbackUntil==7,"menu samples post-scan count");
            a.PanelLan(); Check(a.foyerLanIndex==0 && a.lobbyPanelState.lanCopyFeedbackUntil==0,"panel wraps at two and clears feedback");
            a.MenuLan(); a.onScan=delegate{a.foyerLanAddresses.Add("C");}; a.PanelLan();
            Check(a.foyerLanIndex==2 && a.foyerLanAddresses[a.foyerLanIndex]=="C","panel samples changed count");
            a.MenuLan(); Check(a.foyerLanIndex==0,"menu wraps at three"); a.PanelLan(); a.PanelLan(); a.PanelLan();
            Check(a.foyerLanIndex==0 && b.foyerLanIndex==0,"panel wraps at three without changing second instance");
            int scans=a.scans; a.SteamHasLobby=true; a.MenuLan();
            Check(a.invites==1 && a.scans==scans && a.foyerLanIndex==0,"Steam invite is not LAN switching");
            a.SteamHasLobby=false; a.networkMenuView=NetworkMenuView.Other; a.MenuLan(); a.PanelLan();
            Check(a.scans==scans,"wrong page"); a.networkMenuView=NetworkMenuView.Steam; a.roomOpen=false;
            a.steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Public);
            a.PanelLan(); a.MenuLan(); Check(a.scans==scans && a.networkMenuView==NetworkMenuView.SteamCreate,"closed room");
            Check(a.steamDirectoryVisibility.RoomVisibility==SteamRoomVisibility.Unselected,"new room clears previous visibility choice");
            a.networkMenuView=NetworkMenuView.Steam; a.roomOpen=true; a.MenuLan(); a.MenuLan();
            b.networkMenuView=NetworkMenuView.Steam; b.roomOpen=true; b.foyerLanAddresses.Add("X"); b.foyerLanAddresses.Add("Y");
            b.MenuLan(); b.SetFoyerLobbyCollapsed(true);
            Check(a.foyerLanIndex==2 && !a.foyerLobbyCollapsed && b.foyerLanIndex==1 && b.foyerLobbyCollapsed,"distinct live instances");
            a.pendingRuleEditMenu=a.foyerLanScanned=true; a.sessionAdmission.ObserveTeamEntryGrant(1); a.lobbyAcknowledgedRequests[0]=42;
            var trace=new List<string>();
            a.teamEntry.OnReset=delegate{Check(a.foyerLobbyCollapsed && a.foyerLanIndex==2 && a.foyerLanAddresses.Count==3
                && a.foyerLanScanned && !a.pendingRuleEditMenu && !a.clientTeamEntryGranted,"reset starts collapsed"); trace.Add("team");};
            a.foyerLanAddresses.BeforeClear=delegate{Check(a.foyerLobbyCollapsed && !a.foyerLanScanned && a.foyerLanIndex==2
                && a.foyerLanAddresses.Count==3,"reset clear order"); trace.Add("clear");};
            a.onHide=delegate{Check(a.foyerLobbyCollapsed && a.foyerLanIndex==0 && a.foyerLanAddresses.Count==0
                && a.lobbyLocalCharacter==255 && a.lobbyAcknowledgedRequests[0]==0,"cleared and zero before hide"); trace.Add("hide");};
            a.ResetTail(); Check(String.Join(",",trace)=="team,clear,hide","reset ordering");
            Check(b.foyerLanIndex==1 && b.foyerLobbyCollapsed && b.foyerLanAddresses.Count==2,"reset isolation");

            var t=new FoyerNavProbe(); t.hosting=t.roomOpen=true;
            Check(!t.StartTeamCharacterSelection() && !t.foyerLobbyCollapsed && t.entered==0,"refused team entry");
            t.admissions=true; Check(t.StartTeamCharacterSelection() && t.teamEntryCommitted && t.foyerLobbyCollapsed && t.entered==1,"accepted character selection");
            t.SetFoyerLobbyCollapsed(false); Check(!t.StartTeamCharacterSelection() && !t.foyerLobbyCollapsed && t.entered==1,"already committed");
            var g=new FoyerNavProbe(); g.networkMenuView=NetworkMenuView.Steam; g.IsClient=true; g.mySlot=1; g.link=LinkState.Connected;
            g.GrantedBranch(); Check(!g.foyerLobbyCollapsed && g.entered==0,"ungranted menu remains expanded");
            g.sessionAdmission.ObserveTeamEntryGrant(1); g.link=LinkState.Offline; g.GrantedBranch(); Check(!g.foyerLobbyCollapsed,"disconnected grant ignored");
            g.link=LinkState.Connected; g.GrantedBranch(); Check(g.foyerLobbyCollapsed && g.entered==1,"granted menu collapses");
            var d=new FoyerNavProbe(); Time.unscaledTime=0; d.ConnectedDelay(); Time.unscaledTime=0.35f; d.ConnectedDelay();
            Check(!d.foyerLobbyCollapsed && d.entered==0,"exact connected delay does not enter");
            Time.unscaledTime=0.36f; d.ConnectedDelay(); Check(d.foyerLobbyCollapsed && d.entered==1,"elapsed connected delay collapses");
            return checks;
        }
    }
}
'@
    $src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
    $sources = $audit.GetType('FoyerNavAudit')::Project($src, $harness)
    $good = Compile-InMemory $sources[0]
    $checks = $good.GetType('EtgMultiplayer.FoyerNavProbe')::Run()
    $bad = Compile-InMemory $sources[1]
    try { $null = $bad.GetType('EtgMultiplayer.FoyerNavProbe')::Run(); throw 'reset-order mutant was accepted' }
    catch { if ($_.Exception.GetBaseException().Message -cne 'reset clear order') { throw } }
    Write-Output $sources[2]
    Write-Output ("PASS T3-P2-W8-03: C#5 in-memory behavior {0}/{0}; external write/ref/out controls 4/4; reset-order mutant 1/1." -f $checks)
    exit 0
} catch {
    [Console]::Error.WriteLine($_.Exception.ToString())
    exit 1
}
