#requires -Version 7
# Ticket #2778: offline ownership audit plus a C# 5 execution of the real lobby-rule transitions.
$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$roslyn = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($assembly in $roslyn) { Add-Type -Path $assembly }
Add-Type -ReferencedAssemblies ($roslyn + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public sealed class LobbyRuleAudit2778
{
    const string Flag = "lobbyRules", Handle = "lobbyRuleSnapshot";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    readonly List<SyntaxTree> relevant = new List<SyntaxTree>();
    readonly CSharpCompilation compilation;
    public int Sources, CoreWrites, CheckpointWrites, GoopReads, PanelReads, Negatives;
    static void Need(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static bool Target(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == Flag || t.ValueText == Handle); }
    static bool Same(ISymbol a, ISymbol b) { return SymbolEqualityComparer.Default.Equals(a,b); }

    public LobbyRuleAudit2778(string src)
    {
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            Sources++;
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), C5, file);
            var root = tree.GetRoot();
            foreach (var t in root.DescendantTrivia().Where(x => x.IsKind(SyntaxKind.DisabledTextTrivia)))
                Need(!SyntaxFactory.ParseTokens(t.ToString()).Any(Target), "Review inactive target in " + file);
            if (!root.DescendantTokens().Any(Target) && !new[]{"EtgMultiplayerLobbyRules.cs","EtgMultiplayerSession.cs",
                "EtgMultiplayerCultistSelection.cs","EtgMultiplayerSessionAdmissionTransitionsCore.cs"}.Contains(Path.GetFileName(file))) continue;
            Need(!tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "Invalid syntax in " + file);
            relevant.Add(tree);
        }
        Need(Sources > 0, "Missing src inputs");
        // Keep only relevant trees after the full syntax walk. Semantic binding distinguishes the
        // plugin property from HostCheckpoint.lobbyRules even when a local receiver has the same name.
        compilation = CSharpCompilation.Create("LobbyRuleSymbols2778", relevant,
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) },
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        foreach (var tree in relevant) Scan(compilation, tree, true);
        Need(CoreWrites > 0 && CheckpointWrites > 0 && GoopReads > 0 && PanelReads > 0,
            "Incomplete storage/checkpoint/GoopFriendly/LobbyPanel coverage");
    }

    static SyntaxNode LValue(IdentifierNameSyntax id)
    {
        SyntaxNode n = id;
        var m = n.Parent as MemberAccessExpressionSyntax;
        if (m != null && m.Name == n) n = m;
        while (n.Parent is ParenthesizedExpressionSyntax || (n.Parent is ArgumentSyntax && n.Parent.Parent is TupleExpressionSyntax))
            n = n.Parent is ParenthesizedExpressionSyntax ? n.Parent : n.Parent.Parent;
        return n;
    }

    void Scan(CSharpCompilation c, SyntaxTree tree, bool count)
    {
        var plugin = c.GetTypeByMetadataName("EtgMultiplayer.EtgMultiplayerPlugin");
        var core = c.GetTypeByMetadataName("EtgMultiplayer.LobbyRuleSnapshotCore");
        Need(plugin != null && core != null, "Missing plugin/core");
        var bytes = core.GetMembers().OfType<IFieldSymbol>().Single();
        var view = plugin.GetMembers(Flag).OfType<IPropertySymbol>().Single();
        var holder = plugin.GetMembers(Handle).OfType<IFieldSymbol>().Single();
        var boardPort = plugin.GetTypeMembers("LobbyBoardPort").SingleOrDefault();
        var boardView = boardPort == null ? null : boardPort.GetMembers(Flag).OfType<IPropertySymbol>().SingleOrDefault();
        if (count) Need(boardView != null && !boardView.IsStatic && boardView.SetMethod == null && !boardView.ReturnsByRef &&
            boardView.Type.SpecialType == SpecialType.System_Byte, "Missing read-only board rule adapter");
        var dto = plugin.GetTypeMembers("HostCheckpoint").Single().GetMembers(Flag).OfType<IFieldSymbol>().Single();
        Need(bytes.Name == Flag && bytes.DeclaredAccessibility == Accessibility.Private && !bytes.IsStatic &&
            bytes.Type.SpecialType == SpecialType.System_Byte, "Core must own one private instance byte");
        Need(holder.DeclaredAccessibility == Accessibility.Private && holder.IsReadOnly && !holder.IsStatic && Same(holder.Type,core),
            "Missing private readonly per-instance core");
        Need(view.DeclaredAccessibility == Accessibility.Private && !view.IsStatic && view.SetMethod == null && !view.ReturnsByRef &&
            view.Type.SpecialType == SpecialType.System_Byte, "Plugin facade must be a getter-only byte");
        Need(plugin.GetMembers(Flag).Length == 1 && core.GetMembers().OfType<IPropertySymbol>().All(p => p.SetMethod == null),
            "Duplicate target or writable core property");
        foreach (var method in core.GetMembers().OfType<IMethodSymbol>().Where(x => !x.IsImplicitlyDeclared))
            Need(!method.IsStatic && !method.ReturnsByRef && !method.ReturnsByRefReadonly &&
                (method.ReturnsVoid || method.ReturnType.SpecialType == SpecialType.System_Byte) &&
                method.Parameters.All(p => p.RefKind == RefKind.None && (p.Type.SpecialType == SpecialType.System_Byte ||
                    p.Type.SpecialType == SpecialType.System_Boolean)), "Mutable/reference escape through " + method.Name);

        var model = c.GetSemanticModel(tree);
        foreach (var id in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>().Where(x => Target(x.Identifier)))
        {
            var info = model.GetSymbolInfo(id);
            var symbol = info.Symbol ?? info.CandidateSymbols.SingleOrDefault();
            var at = Path.GetFileName(tree.FilePath) + ":" + (id.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            Need(symbol != null, "Unresolved target at " + at);
            var n = LValue(id); var parent = n.Parent;
            var a = parent as AssignmentExpressionSyntax; var arg = parent as ArgumentSyntax;
            bool write = (a != null && a.Left == n) || parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                parent.IsKind(SyntaxKind.PostIncrementExpression) || parent.IsKind(SyntaxKind.PreDecrementExpression) ||
                parent.IsKind(SyntaxKind.PostDecrementExpression);
            bool escape = (arg != null && arg.RefKindKeyword.RawKind != 0) || parent is RefExpressionSyntax ||
                parent.IsKind(SyntaxKind.AddressOfExpression) || parent.IsKind(SyntaxKind.MakeRefExpression);
            if (Same(symbol,dto)) { if (count && write) CheckpointWrites++; continue; }
            if (Same(symbol,holder))
            {
                var member = parent as MemberAccessExpressionSyntax;
                Need(!escape && !write && member != null && member.Expression == n, "Core handle escape at " + at);
                string command = member.Name.Identifier.ValueText;
                if (command != "Rules" && command != Flag)
                {
                    Need(member.Parent is InvocationExpressionSyntax && ((InvocationExpressionSyntax)member.Parent).Expression == member,
                        "Escaped core command at " + at);
                    string caller = model.GetEnclosingSymbol(id.SpanStart).Name;
                    string file = Path.GetFileName(tree.FilePath);
                    bool allowed = file == "EtgMultiplayerFoyerLobby.cs" &&
                        ((caller == "ResetFoyerLobby" && command == "ResetForLobby") ||
                         ((caller == "RetireFoyerLobby" || caller == "AcceptLobbyState") && command == "ApplySnapshot") ||
                         (caller == "ToggleFriendlyGoopDamageRule" && command == "ToggleFriendlyGoopDamage") ||
                         (caller == "ToggleLobbyRules" && command == "ToggleSameCharacter") ||
                         (caller == "TickFoyerLobby" && command == "AllowSameCharacterForAssembly"));
                    Need(allowed || (file == "EtgMultiplayerHostContinuation.cs" && caller == "BeginHostContinuation" && command == "ApplySnapshot") ||
                        (file == "EtgMultiplayerFloors.cs" && caller == "ApplyRecoveryFloor" && command == "ApplyFloorGoopPolicy"),
                        "Unexpected command writer at " + at);
                }
                continue;
            }
            if (boardView != null && Same(symbol,boardView))
            {
                var argUse = n.Parent as ArgumentSyntax;
                var invocation = argUse == null ? null : argUse.Parent.Parent as InvocationExpressionSyntax;
                var consumer = model.GetEnclosingSymbol(id.SpanStart).ContainingType;
                Need(!write && !escape && consumer != null && consumer.Name == "LobbyBoardPresentation" &&
                    Path.GetFileName(tree.FilePath) == "EtgMultiplayerLobbyPanel.cs" &&
                    invocation != null && invocation.ArgumentList.Arguments.Count == 1 &&
                    invocation.Expression.ToString() == "FoyerLobbyRules.FriendlyGoopDamageAllowed", "Unreviewed board rule access at " + at);
                if (count) PanelReads++;
                continue;
            }
            if (!Same(symbol,view) && !Same(symbol,bytes)) continue; // A distinct, bound symbol.
            Need(!escape, "ref/out/address escape at " + at);
            var owner = model.GetEnclosingSymbol(id.SpanStart).ContainingType;
            if (write)
            {
                Need(Same(symbol,bytes) && Same(owner,core), "External write at " + at);
                if (count) CoreWrites++;
            }
            else if (Same(symbol,bytes))
                Need(Same(owner,core), "External read of private storage at " + at);
            else if (count && Same(symbol,view))
            {
                if (Path.GetFileName(tree.FilePath) == "EtgMultiplayerGoopFriendly.cs") GoopReads++;
                if (boardPort != null && Same(owner,boardPort))
                {
                    var property = id.Ancestors().OfType<PropertyDeclarationSyntax>().SingleOrDefault();
                    Need(property != null && Same(model.GetDeclaredSymbol(property),boardView) &&
                        Path.GetFileName(tree.FilePath) == "EtgMultiplayerMenu.cs" &&
                        String.Concat(property.AccessorList.DescendantTokens().Select(t=>t.Text)) == "{get{returnowner.lobbyRules;}}",
                        "Board getter must forward the owning plugin rule byte at " + at);
                }
            }
        }
    }

    public void Reject(string statement, string expected)
    {
        const string before = "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { " +
            "void Mutate(ref byte n) {} void Produce(out byte n) { n = 0; } void Control(EtgMultiplayerPlugin checkpoint) { ";
        var tree = CSharpSyntaxTree.ParseText(before + statement + " } } }", C5, "NegativeControl.cs");
        Need(!tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "Invalid negative fixture: " + statement);
        try { Scan(compilation.AddSyntaxTrees(tree), tree, false); }
        catch (InvalidOperationException e) { if (!e.Message.StartsWith(expected, StringComparison.Ordinal)) throw; Negatives++; return; }
        throw new InvalidOperationException("Negative control accepted: " + statement);
    }

    ClassDeclarationSyntax TypeNode(string file, string name)
    {
        return relevant.Single(t => Path.GetFileName(t.FilePath) == file).GetRoot().DescendantNodes()
            .OfType<ClassDeclarationSyntax>().Single(t => t.Identifier.ValueText == name);
    }
    public string TypeText(string file, string name) { return TypeNode(file,name).ToString(); }
    public string Field(string file, string owner, string name)
    {
        return TypeNode(file,owner).Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name)).ToString();
    }
    public string Property(string file, string name)
    {
        return TypeNode(file,"EtgMultiplayerPlugin").Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name).ToString();
    }
    MethodDeclarationSyntax Method(string file, string name)
    {
        return TypeNode(file,"EtgMultiplayerPlugin").Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    public string MethodText(string file, string name) { return Method(file,name).ToString(); }
    public string RevokeMutation(string file,bool wrongOwner)
    {
        var m=Method(file,"ResetFoyerLobby");
        var call=m.Body.Statements.OfType<ExpressionStatementSyntax>().Single(s=>
            String.Concat(s.DescendantTokens().Select(t=>t.Text))=="sessionAdmission.RevokeTeamEntry();");
        if(!wrongOwner) return m.WithIdentifier(SyntaxFactory.Identifier("ResetWithoutRevoke"))
            .WithBody(m.Body.WithStatements(m.Body.Statements.Remove(call))).ToString();
        var receiver=((MemberAccessExpressionSyntax)((InvocationExpressionSyntax)call.Expression).Expression).Expression;
        return m.ReplaceNode(receiver,SyntaxFactory.ParseExpression("other.sessionAdmission"))
            .WithIdentifier(SyntaxFactory.Identifier("ResetWithWrongOwner"))
            .AddParameterListParameters(SyntaxFactory.Parameter(SyntaxFactory.Identifier("other"))
                .WithType(SyntaxFactory.ParseTypeName("EtgMultiplayerPlugin").WithTrailingTrivia(SyntaxFactory.Space))).ToString();
    }
    public string Local(string file, string method, string name)
    {
        return Method(file,method).DescendantNodes().OfType<LocalDeclarationStatementSyntax>().Single(s => s.Declaration.Variables.Any(v => v.Identifier.ValueText == name)).ToString();
    }
    public string Expression(string file, string method, string name)
    {
        return Method(file,method).DescendantNodes().OfType<ExpressionStatementSyntax>()
            .Single(s => s.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == name)).ToString();
    }
}
'@

$audit = [LobbyRuleAudit2778]::new($source)
$audit.Reject('lobbyRules = 1;', 'External write')
$audit.Reject('checkpoint.@lobbyRules |= 2;', 'External write')
$audit.Reject('++checkpoint.lobbyR\u0075les;', 'External write')
$audit.Reject('Mutate(ref (checkpoint.lobbyRules));', 'ref/out/address escape')
$audit.Reject('Produce(out this.lobbyRules);', 'ref/out/address escape')
$audit.Reject('lobbyRuleSnapshot.lobbyRules = 3;', 'External write')
$audit.Reject('object escaped = this.lobbyRuleSnapshot;', 'Core handle escape')
$audit.Reject('this.lobbyRuleSnapshot.ApplySnapshot(2);', 'Unexpected command writer')

$lobby = 'EtgMultiplayerFoyerLobby.cs'
$continuation = 'EtgMultiplayerHostContinuation.cs'
$floors = 'EtgMultiplayerFloors.cs'
# The reset, retirement and edit methods below execute whole and unmodified. Other real
# integration statements are extracted by their target symbol's spelling, not replaced by copies.
$fixture = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
$($audit.TypeText('EtgMultiplayerLobbyRules.cs','FoyerLobbyRules'))
$($audit.TypeText($lobby,'LobbyRuleSnapshotCore'))
$($audit.TypeText('EtgMultiplayerSessionAdmissionTransitionsCore.cs','SessionAdmissionTransitionsCore'))
public partial class EtgMultiplayerPlugin {
    $($audit.Field($lobby,'EtgMultiplayerPlugin','lobbyRuleSnapshot'))
    $($audit.Property($lobby,'lobbyRules'))
    $($audit.Field('EtgMultiplayerSession.cs','EtgMultiplayerPlugin','sessionAdmission'))
    $($audit.Property('EtgMultiplayerCultistSelection.cs','clientTeamEntryGranted'))
    $($audit.MethodText($lobby,'ResetFoyerLobby'))
    $($audit.RevokeMutation($lobby,$false))
    $($audit.RevokeMutation($lobby,$true))
    $($audit.MethodText($lobby,'RetireFoyerLobby'))
    $($audit.MethodText($lobby,'ToggleFriendlyGoopDamageRule'))
    $($audit.MethodText($lobby,'ToggleLobbyRules'))

    sealed class HostCheckpoint { $($audit.Field('EtgMultiplayerDifficultyScaling.cs','HostCheckpoint','lobbyRules')) }
    sealed class Floor { public bool noFriendlyGoopDamage; }
    HostCheckpoint Capture() { var checkpoint=new HostCheckpoint(); $($audit.Expression($continuation,'AssembleHostCheckpoint','lobbyRules')) return checkpoint; }
    void Resume(HostCheckpoint checkpoint) { $($audit.Expression($continuation,'BeginHostContinuation','lobbyRuleSnapshot')) }
    byte[] Pack() {
        $($audit.Local($lobby,'SendLobbyStateTo','state'))
        state[143]=17; state[145]=1;
        $($audit.Expression($lobby,'SendLobbyStateTo','lobbyRules'))
        return state;
    }
    void Receive(byte[] packet) { $($audit.Expression($lobby,'AcceptLobbyState','lobbyRuleSnapshot')) }
    void ApplyFloor(bool disabled) { var floor=new Floor {noFriendlyGoopDamage=disabled}; $($audit.Expression($floors,'ApplyRecoveryFloor','lobbyRuleSnapshot')) }
    bool CaptureFloor(bool early) { var floor=new Floor();
        if(early) { $($audit.Expression($floors,'SendEarlyFloorDescriptor','lobbyRules')) }
        else { $($audit.Expression($floors,'BeginHostFloor','lobbyRules')) }
        return floor.noFriendlyGoopDamage; }
    void Assemble() { $($audit.Expression($lobby,'TickFoyerLobby','lobbyRuleSnapshot')) }

    // Only the unrelated game/UI/roster dependencies are stand-ins. Reset entry and
    // teardown observe the public-facing byte, so reset-then-restore cannot be skipped.
    struct RunDifficultyRules {}
    struct Handle { public bool IsValid; }
    sealed class Peer { public Handle handle; public int assignedSlot; public float lastRx; }
    static class Time { public const float unscaledTime=3f; }
    sealed class Other {
        public void ClearVersion() {} public void ClearFoyerSeats() {} public void ClearMembers() {}
        public void ForgetDifficulty() {} public void RetireReadyRequest() {} public void ResetForLobby() {}
        public void ClearPublishedHolds() {} public void ClearHostLoss() {} public void Collapse() {}
        public Action OnResetForLobbyReturn;
        public void ResetForLobbyReturn() { if(OnResetForLobbyReturn!=null) OnResetForLobbyReturn(); } public void ResetLanSelection() {} public void ApplyHostEdit(RunDifficultyRules r) {}
        public void ConfirmRestoredRules() {}
    }
    readonly Other lobbyMembership=new Other(), lobbyReadiness=new Other(), foyerGateDiagnostics=new Other(), foyerLobbySelection=new Other(), teamEntry=new Other();
    readonly List<string> lobbyNames=new List<string>(), foyerLobbyEvents=new List<string>(), foyerLanAddresses=new List<string>();
    readonly Dictionary<int,float> lobbyHolds=new Dictionary<int,float>();
    readonly Dictionary<int,Peer> participants=new Dictionary<int,Peer>(); readonly Dictionary<Handle,Peer> peers=new Dictionary<Handle,Peer>();
    readonly byte[] lobbyHoldSeconds=new byte[4]; readonly uint[] lobbyAcknowledgedRequests=new uint[4];
    const int MaxPeers=3; const float PeerTimeout=8f,LobbyReconnectHoldSeconds=30f;
    bool hosting,IsClient,sessionStarted,SteamHasLobby,lobbyStartSuppressed,lobbyReturning,pendingRuleEditMenu,foyerLanScanned,canEditGoop;
    uint lobbyStartId,lobbySeenRevision,lobbyConfigRevision,lobbyRetiredEpoch,lobbyEpoch=17,challengeCommitEpoch,challengeCommitStartId;
    byte lobbyConflictMask,lobbyHoldMask,lobbySteamOriginMask,lobbyLocalCharacter,lobbyStage;
    float lobbyBroadcastAt,lobbyStartDiagnosticAt,lobbyReadyEpochDiagnosticAt,foyerReadyEpochDiagnosticAt,lobbyStateEpochDiagnosticAt;
    string lobbyStartRefusal; RunDifficultyRules lobbyDifficulty;
    byte atResetEntry,atHide; int resets,joinability,commits,readyResets,sends;
    void ResetFoyerRushEntry(){resets++;atResetEntry=lobbyRules;} void HideFoyerLobby(){atHide=lobbyRules;}
    void SetSteamRoomJoinable(bool value,string reason){if(value || reason!="returning")throw new Exception("joinability");joinability++;}
    void CommitLobbyRuleChange(){commits++;} void ResetLobbyReadiness(){readyResets++;} void SendLobbyState(){sends++;}
    bool CanLocalHostEditLobbyDifficulty(){return canEditGoop;} void LogBoth(string s){} void NoteLobbyEvent(string s){}
    static string MenuText(string en,string zh){return en;}

    bool grantAtTeamReset; int teamResets;
    EtgMultiplayerPlugin() { teamEntry.OnResetForLobbyReturn=delegate { grantAtTeamReset=clientTeamEntryGranted;teamResets++; }; }
    void SeedAdmission() {
        sessionAdmission.BeginAdmissionAttempt();
        sessionAdmission.ObserveTeamEntryGrant(1);
        lobbyHoldSeconds[2]=7;
        lobbyAcknowledgedRequests[2]=19;
    }
    bool AdmissionClean(Guid stamp) {
        return !clientTeamEntryGranted && !grantAtTeamReset && teamResets==1 &&
            lobbyHoldSeconds[2]==0 && lobbyAcknowledgedRequests[2]==0 && stamp!=Guid.Empty && sessionAdmission.AdmissionAttemptId==stamp;
    }
    static void ExerciseAdmission() {
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        a.sessionAdmission.ObserveTeamEntryGrant(0);a.sessionAdmission.ObserveTeamEntryGrant(2);
        Check(!a.clientTeamEntryGranted && !b.clientTeamEntryGranted,"only real grant code one grants entry");
        a.SeedAdmission();b.SeedAdmission();Guid aId=a.sessionAdmission.AdmissionAttemptId, bId=b.sessionAdmission.AdmissionAttemptId;
        Check(aId!=bId && a.clientTeamEntryGranted && b.clientTeamEntryGranted,"distinct admissions start granted");
        a.ResetFoyerLobby();
        Check(a.AdmissionClean(aId) && b.clientTeamEntryGranted && b.lobbyHoldSeconds[2]==7 &&
            b.lobbyAcknowledgedRequests[2]==19 && b.sessionAdmission.AdmissionAttemptId==bId,"reset revokes before team cleanup, clears roster markers, no cross-owner change");
        var missing=new EtgMultiplayerPlugin();missing.SeedAdmission();Guid mId=missing.sessionAdmission.AdmissionAttemptId;
        missing.ResetWithoutRevoke();
        Check(!missing.AdmissionClean(mId) && missing.clientTeamEntryGranted && missing.grantAtTeamReset &&
            missing.lobbyHoldSeconds[2]==0 && missing.lobbyAcknowledgedRequests[2]==0,"remove revoke leaves grant through otherwise real cleanup");
        var wrong=new EtgMultiplayerPlugin();wrong.SeedAdmission();Guid wId=wrong.sessionAdmission.AdmissionAttemptId;
        wrong.ResetWithWrongOwner(b);
        Check(!wrong.AdmissionClean(wId) && wrong.clientTeamEntryGranted && wrong.grantAtTeamReset &&
            !b.clientTeamEntryGranted && b.sessionAdmission.AdmissionAttemptId==bId,"wrong owner revokes other admission, not the resetting owner");
        var retire=new EtgMultiplayerPlugin();retire.SeedAdmission();Guid rId=retire.sessionAdmission.AdmissionAttemptId;
        retire.hosting=true;retire.sessionStarted=true;retire.SteamHasLobby=true;
        retire.RetireFoyerLobby();
        Check(retire.AdmissionClean(rId) && retire.lobbyRetiredEpoch==retire.lobbyEpoch,"retirement keeps real revocation and epoch stamp");
    }
    static int checks;
    static void Check(bool ok,string why) { if(!ok)throw new Exception("W13-06: "+why);checks++; }
    public static int Run2778()
    {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        Check(FoyerLobbyRules.DefaultRules==3 && a.lobbyRules==3 && b.lobbyRules==3 && new HostCheckpoint().lobbyRules==3,"both defaults and legacy checkpoint");
        Check(!Object.ReferenceEquals(a.lobbyRuleSnapshot,b.lobbyRuleSnapshot),"one owner per plugin");
        for(int r=0;r<4;r++) {
            byte rules=(byte)r; a.Resume(new HostCheckpoint{lobbyRules=rules}); var frozen=a.Capture();
            var packet=a.Pack();
            Check(packet.Length==184 && packet[144]==rules && packet[143]==17 && packet[145]==1,"A6 frame/offset/neighbours");
            packet[4]=0xA6; packet[6]=1; packet[7]=255; packet[8]=1; packet[148]=1; packet[149]=32;
            Check(FoyerLobbyRules.ValidateShape(packet,255),"accepted production snapshot shape");
            b.Receive(packet); Check(b.lobbyRules==rules && frozen.lobbyRules==rules,"authoritative wire/checkpoint value");
            a.ResetFoyerLobby(); Check(a.lobbyRules==3 && b.lobbyRules==rules && frozen.lobbyRules==rules,"reset isolated from peer/checkpoint");
            a.Resume(frozen);Check(a.lobbyRules==rules,"checkpoint restore");
            Check(a.CaptureFloor(true)==((r&2)==0) && a.CaptureFloor(false)==((r&2)==0),"floor export bit polarity");
            a.hosting=true;a.IsClient=false;a.sessionStarted=false;a.lobbyReturning=false;a.lobbyStage=0;
            int c=a.commits,s=a.sends,p=a.readyResets; a.canEditGoop=false;a.ToggleFriendlyGoopDamageRule();
            Check(a.commits==c && a.lobbyRules==rules,"goop edit gated");
            a.canEditGoop=true;a.ToggleFriendlyGoopDamageRule();Check(a.commits==c+1 && a.lobbyRules==(r^2),"goop edit commits only its bit");
            a.lobbyStage=1;a.ToggleLobbyRules();Check(a.sends==s && a.lobbyRules==(r^2),"same-character edit gated");
            a.lobbyStage=0;a.ToggleLobbyRules();Check(a.sends==s+1 && a.readyResets==p+1 && a.lobbyRules==(r^3),"same-character edit resets readiness and publishes");
            a.Assemble();a.Assemble();Check(a.lobbyRules==((r^3)|1) && b.lobbyRules==rules,"assembly allows duplicate characters; isolated and idempotent");
            for(int context=0;context<8;context++) {
                a.Resume(frozen);a.hosting=(context&1)!=0;a.IsClient=(context&2)!=0;a.sessionStarted=(context&4)!=0;a.SteamHasLobby=true;
                bool host=a.hosting && !a.IsClient, returning=host && a.sessionStarted;
                int n=a.resets,j=a.joinability; a.RetireFoyerLobby();
                Check(a.resets==n+1 && a.atResetEntry==rules && a.atHide==3,"retirement traverses real reset before restore");
                Check(a.lobbyRules==(host?r:3) && a.lobbyReturning==returning && a.joinability==(returning?j+1:j),"host-only restore, including host before run");
                Check(b.lobbyRules==rules && frozen.lobbyRules==rules,"retirement touches only its owner");
            }
        }
        // Exhaust the byte in the core only (not network ingress): all non-goop bits must survive.
        for(int r=0;r<=255;r++) {
            a.lobbyRuleSnapshot.ApplySnapshot((byte)r); a.ApplyFloor(true);a.ApplyFloor(true);
            Check(a.lobbyRules==(r&~2),"floor disables exactly bit 1");a.ApplyFloor(false);a.ApplyFloor(false);
            Check(a.lobbyRules==(r|2),"floor enables exactly bit 1");a.ApplyFloor(true);
            Check(a.lobbyRules==(r&~2),"floor crossings preserve other bits");
        }
        ExerciseAdmission();
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run2778()
Write-Output ("PASS W13-06: src={0}; directPluginFields=0; coreFields=1; coreWrites={1}; externalWrites=0; ref/out=0; mutableEscapes=0; DTOwrites={2}; GoopFriendly/LobbyPanel reads={3}/{4}; negative={5}/{5}; C#5 in-memory={6}/{6}; A6=184 B offset 144; admission=6 (2 runtime negatives)." -f $audit.Sources,$audit.CoreWrites,$audit.CheckpointWrites,$audit.GoopReads,$audit.PanelReads,$audit.Negatives,$checks)
