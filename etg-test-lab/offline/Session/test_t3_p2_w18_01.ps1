# T3-P2-W18-01: no game assemblies, sockets, output DLLs or repository build.
$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath ((Join-Path $PSScriptRoot '../../..'))).FullName
$src = Join-Path $root 'src'
for ($p = $src; $p; $p = Split-Path -Parent $p) {
    if ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse path: $p" }
}
$entries = @(Get-ChildItem -LiteralPath $src -Force -Recurse)
if ($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw 'Reparse point under src' }
$files = @($entries | Where-Object { !$_.PSIsContainer -and $_.Extension -eq '.cs' })
$owner = Join-Path $src 'Session/EtgMultiplayerSessionAdmissionTransitionsCore.cs'
$roslyn = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object {
    $dll = Join-Path $PSHOME $_
    [void][Reflection.Assembly]::LoadFrom($dll)
    $dll
}
$refs = @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName) + $roslyn
Add-Type -CompilerOptions @('/langversion:5','/nowarn:1701,1702') -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public sealed class W1801Audit : CSharpSyntaxWalker
{
    const string Owner = "SessionAdmissionTransitionsCore";
    static readonly string[] Names = { "followingHostLoad", "admissionAttemptId", "clientTeamEntryGranted", "envelopeRejects", "reopenNetworkMenuAfterLeave" };
    readonly HashSet<string> fields = new HashSet<string>();
    readonly Dictionary<string,string> facades = new Dictionary<string,string>();
    readonly Dictionary<string,InvocationExpressionSyntax> sites = new Dictionary<string,InvocationExpressionSyntax>();
    readonly Dictionary<string,InvocationExpressionSyntax> routes = new Dictionary<string,InvocationExpressionSyntax>();
    string core, peer, reference, wireMessage;
    bool ownerFile;
    public int Count { get { return sites.Count; } }
    static void Need(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static string Prop(string n) { return char.ToUpperInvariant(n[0]) + n.Substring(1); }
    static TypeDeclarationSyntax TypeOf(SyntaxNode n) { return n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault(); }
    public void Scan(string text, bool isOwner)
    {
        var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5));
        var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        Need(error == null, "cannot audit malformed source: " + error);
        ownerFile = isOwner;
        var root = tree.GetRoot();
        foreach (var tr in root.DescendantTrivia().Where(q => q.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!Names.Any(k => tr.ToString().Contains(k)), "target in inactive preprocessor branch; audit that variant");
        Visit(root);
    }
    public override void VisitClassDeclaration(ClassDeclarationSyntax n)
    {
        if (n.Identifier.ValueText == Owner)
        {
            Need(ownerFile && core == null && n.Modifiers.Any(SyntaxKind.SealedKeyword), "wrong/duplicate state owner");
            core = n.ToString();
        }
        base.VisitClassDeclaration(n);
    }
    public override void VisitStructDeclaration(StructDeclarationSyntax n)
    {
        if (n.Identifier.ValueText == "PeerHandle" && n.Parent is NamespaceDeclarationSyntax) {
            Need(peer == null, "duplicate PeerHandle"); peer = n.ToString();
        }
        base.VisitStructDeclaration(n);
    }
    public override void VisitFieldDeclaration(FieldDeclarationSyntax n)
    {
        foreach (var v in n.Declaration.Variables)
        {
            string key = v.Identifier.ValueText;
            if (Names.Contains(key))
                Need(ownerFile && TypeOf(n).Identifier.ValueText == Owner && fields.Add(key)
                    && n.Modifiers.Any(SyntaxKind.PrivateKeyword) && !n.Modifiers.Any(SyntaxKind.StaticKeyword), "external/non-private field " + key);
            if (key == "Message" && TypeOf(n).Identifier.ValueText == "StateFrameCoalesceWire") wireMessage = n.ToString();
            if (key == "sessionAdmission") {
                Need(reference == null && TypeOf(n).Identifier.ValueText == "EtgMultiplayerPlugin"
                    && Flat(n) == "privatereadonlySessionAdmissionTransitionsCoresessionAdmission=newSessionAdmissionTransitionsCore();", "state not private, readonly and per-instance");
                reference = n.ToString();
            }
        }
        base.VisitFieldDeclaration(n);
    }
    public override void VisitPropertyDeclaration(PropertyDeclarationSyntax n)
    {
        string key = n.Identifier.ValueText;
        if (Names.Contains(key)) {
            var port = TypeOf(n) as StructDeclarationSyntax;
            var host = port == null ? null : port.Parent as ClassDeclarationSyntax;
            if (key == "admissionAttemptId" && port != null && port.Identifier.ValueText == "ParticipantIdentityPort"
                && host != null && host.Identifier.ValueText == "EtgMultiplayerPlugin")
            {
                Need(Flat(n) == "internalSystem.GuidadmissionAttemptId{get{returnowner.admissionAttemptId;}}", "identity port must stay a readonly view");
                base.VisitPropertyDeclaration(n);
                return;
            }
            var a = n.AccessorList == null ? null : n.AccessorList.Accessors.SingleOrDefault();
            Need(TypeOf(n).Identifier.ValueText == "EtgMultiplayerPlugin" && n.Modifiers.Any(SyntaxKind.PrivateKeyword)
                && !n.Modifiers.Any(SyntaxKind.StaticKeyword) && a != null && a.IsKind(SyntaxKind.GetAccessorDeclaration)
                && Flat(a) == "get{returnsessionAdmission." + Prop(key) + ";}", "non-readonly/incorrect facade " + key);
            facades.Add(key,n.ToString());
        }
        base.VisitPropertyDeclaration(n);
    }
    void WriteOrEscape(ExpressionSyntax target)
    {
        var parens = target as ParenthesizedExpressionSyntax;
        if (parens != null) { WriteOrEscape(parens.Expression); return; }
        var id = target as IdentifierNameSyntax;
        var member = target as MemberAccessExpressionSyntax;
        string name = id != null ? id.Identifier.ValueText : member == null ? "" : member.Name.Identifier.ValueText;
        if (!Names.Any(k => k == name || Prop(k) == name)) return;
        if (ownerFile && TypeOf(target).Identifier.ValueText == Owner) return;
        throw new InvalidOperationException("external write/escape " + name + " at " + (target.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
    }
    public override void VisitAssignmentExpression(AssignmentExpressionSyntax n) { WriteOrEscape(n.Left); base.VisitAssignmentExpression(n); }
    public override void VisitPrefixUnaryExpression(PrefixUnaryExpressionSyntax n)
    {
        if (n.IsKind(SyntaxKind.PreIncrementExpression) || n.IsKind(SyntaxKind.PreDecrementExpression) || n.IsKind(SyntaxKind.AddressOfExpression)) WriteOrEscape(n.Operand);
        base.VisitPrefixUnaryExpression(n);
    }
    public override void VisitPostfixUnaryExpression(PostfixUnaryExpressionSyntax n)
    {
        if (n.IsKind(SyntaxKind.PostIncrementExpression) || n.IsKind(SyntaxKind.PostDecrementExpression)) WriteOrEscape(n.Operand);
        base.VisitPostfixUnaryExpression(n);
    }
    public override void VisitArgument(ArgumentSyntax n)
    {
        if (n.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) || n.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)) WriteOrEscape(n.Expression);
        base.VisitArgument(n);
    }
    public override void VisitInvocationExpression(InvocationExpressionSyntax n)
    {
        var a = n.Expression as MemberAccessExpressionSyntax;
        if (a != null && (Flat(a.Expression) == "sessionAdmission" || Flat(a.Expression) == "owner.sessionAdmission")) {
            var m = n.Ancestors().OfType<MethodDeclarationSyntax>().First();
            sites.Add(m.Identifier.ValueText + "/" + a.Name.Identifier.ValueText, n);
        }
        if (a != null && Flat(a.Expression) == "port" && (a.Name.Identifier.ValueText == "RejectBatch" || a.Name.Identifier.ValueText == "ReopenMenuAfterLeave"))
            routes.Add(Method(n).Identifier.ValueText + "/" + a.Name.Identifier.ValueText, n);
        base.VisitInvocationExpression(n);
    }
    InvocationExpressionSyntax At(string m, string c) { return sites[m + "/" + c]; }
    static MethodDeclarationSyntax Method(SyntaxNode n) { return n.Ancestors().OfType<MethodDeclarationSyntax>().First(); }
    static ExpressionStatementSyntax Stmt(SyntaxNode n) { return n.Ancestors().OfType<ExpressionStatementSyntax>().First(); }
    static StatementSyntax Neighbour(StatementSyntax s, int d)
    { var b = (BlockSyntax)s.Parent; return b.Statements[b.Statements.IndexOf(s) + d]; }
    static IfStatementSyntax Guard(SyntaxNode n, string condition)
    {
        return n.Ancestors().OfType<IfStatementSyntax>().First(i => Flat(i.Condition) == condition && i.Statement.Span.Contains(n.Span));
    }
    static void Adj(StatementSyntax n, int d, string expected)
    { Need(Flat(Neighbour(n,d)) == expected, "changed order around " + Flat(n) + ": expected " + expected); }
    static string PortProjection(InvocationExpressionSyntax command, string expectedPort)
    {
        var method = Method(command);
        var port = (StructDeclarationSyntax)TypeOf(method);
        Need(port.Identifier.ValueText == expectedPort && TypeOf(port).Identifier.ValueText == "EtgMultiplayerPlugin", "wrong receiver for " + method.Identifier);
        var field = port.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "owner"));
        var ctor = port.Members.OfType<ConstructorDeclarationSyntax>().Single();
        return ("struct " + expectedPort + " {" + field + "\n" + ctor + "\n" + method + "}").Replace("EtgMultiplayerPlugin","W1801Fixture");
    }
    public string Project()
    {
        Need(core != null && peer != null && reference != null && fields.Count == 5 && facades.Count == 5 && Count == 25, "incomplete owner/caller inventory");
        Need(routes.Count == 2 && wireMessage != null, "missing port caller or coalesced opcode");
        var rejectCommand = At("RejectBatch","RecordEnvelopeReject");
        var reopenCommand = At("ReopenMenuAfterLeave","RequestMenuReopenAfterLeave");
        var rejectCall = routes["HandleStateCoalescedBatch/RejectBatch"];
        var reopenCall = routes["AcceptLobbyRemoval/ReopenMenuAfterLeave"];
        var rejectPort = PortProjection(rejectCommand, "ProtocolIngressPort");
        var reopenPort = PortProjection(reopenCommand, "SteamDirectoryHost");
        Need(Flat(Method(rejectCommand).Body) == "{owner.sessionAdmission.RecordEnvelopeReject();owner.ProfileInvalidPacket(global::EtgMultiplayer.StateFrameCoalesceWire.Message);}", "batch reject must count before profiling on its owner");
        Need(Flat(Method(reopenCommand).Body) == "{owner.sessionAdmission.RequestMenuReopenAfterLeave();}", "menu request must reach its owner exactly once");
        Need(TypeOf(rejectCall).Identifier.ValueText == "ProtocolIngressRoutes" && Method(rejectCall).ParameterList.Parameters.Any(p => Flat(p) == "Portport")
            && rejectCall.Ancestors().OfType<NamespaceDeclarationSyntax>().First().Usings.Any(u => Flat(u) == "usingPort=EtgMultiplayerPlugin.ProtocolIngressPort;"), "batch reject on wrong port");
        Need(TypeOf(reopenCall).Identifier.ValueText == "SteamDirectoryCoordinator" && TypeOf(reopenCall).Members.OfType<FieldDeclarationSyntax>().Any(f => Flat(f) == "privatereadonlyEtgMultiplayerPlugin.SteamDirectoryHostport;"), "menu reopen on wrong port");
        var removalGuard = Guard(reopenCall,"GameManager.HasInstance");
        var set = Method(At("SetManualPeer","BeginAdmissionAttempt"));
        var clear = Method(At("ClearManualPeer","EndAdmissionAttempt"));
        Need(Flat(clear.Body.Statements.First()) == "sessionAdmission.EndAdmissionAttempt();", "attempt must clear before handle");
        var disc = Stmt(At("DropConnection","BeginAdmissionAttempt"));
        Guard(disc,"IsClient"); Adj(disc,-1,"ClearTransientRevivals(cleanupPhase);"); Adj(disc,1,"pendingDrillRoomEvents.Clear();");
        var reconnect = Stmt(At("ResetCurrentClientForReconnect","BeginAdmissionAttempt"));
        Need(Flat(Neighbour(reconnect,-1)).Contains("CancelLocalClone"),"reconnect reset moved before callback");
        Adj(reconnect,1,"pendingDrillRoomEvents.Clear();");
        var change = Guard(At("ApplyAdmittedSlot","RevokeTeamEntry"),"sessionChanged");
        var latch = Guard(At("ApplyAdmittedSlot","ObserveTeamEntryGrant"),"!pendingRuleEditMenu");
        Need(change.Span.End < latch.Span.Start && Flat(latch.Statement) == "sessionAdmission.ObserveTeamEntryGrant(data[44]);", "wrong admission grant byte/guard/order");
        Adj(change,-1,"sessionChanged=AcceptWireSession(announcedSession);");
        Adj(latch,1,"if(firstSlotAssignment)floorReadyCore.ForgetAdvertisement();");
        var join = Stmt(At("BeginClientConnection","RevokeTeamEntry"));
        Adj(join,-1,"sessionAuthority.PrepareJoin();"); Adj(join,1,"SetManualPeer(handle);");
        var lobby = Stmt(At("ResetFoyerLobby","RevokeTeamEntry"));
        Adj(lobby,-1,"pendingRuleEditMenu=false;"); Adj(lobby,1,"teamEntry.ResetForLobbyReturn();");
        var rules = Stmt(At("ReturnTeamToLobbyForRuleEdit","RevokeTeamEntry"));
        Adj(rules,-1,"pendingRuleEditMenu=true;"); Adj(rules,1,"teamEntry.RevokeEntry();");

        var legacy = Stmt(At("TickSession","BeginHostFloorLoad"));
        var explicitLoad = Stmt(At("TickExplicitFloor","BeginHostFloorLoad"));
        Adj(legacy,-1,"sessionFloorFollow.CloseFollowWindow();"); Adj(explicitLoad,1,"sessionFloorFollow.ConsumeStart();");
        var lt = (TryStatementSyntax)Neighbour(legacy,1);
        var et = (TryStatementSyntax)Neighbour(explicitLoad,2);
        var lf = Stmt(At("TickSession","EndHostFloorLoad")); var ef = Stmt(At("TickExplicitFloor","EndHostFloorLoad"));
        Need(Flat(lt.Block) == "{gm.LoadNextLevel();}" && lt.Finally.Block.Statements.Single().Span == lf.Span
            && et.Finally.Block.Statements.First().Span == ef.Span, "follow must end in its own finally");
        Adj(ef,1,"ConsumeDeferredFloorRequests(followedGeneration,\"follow-invoke\");");

        var guards = new[] { "inner[4]!=MsgPlayerState",
            "!StateFrameCoalesceWire.TryUnpackSlices(data,0,data.Length,UnpackScratch,outcount)",
            "!TryPrepareWorldEnvelope(packet,0,packet.Length,coalescedUnpackScratch,outenvelope,outownedInner,outbatchCount)" };
        var rejects = new[] { "ApplyEnvelopedRemotePose", "HandleStateCoalescedBatch", "HandleWorldEnvelope" };
        for (int i=0;i<rejects.Length;i++) {
            var s=Stmt(i==1 ? rejectCall : At(rejects[i],"RecordEnvelopeReject")); var g=Guard(s,guards[i]);
            var b=(BlockSyntax)g.Statement;
            Need(s.Parent == b && b.Statements.Count == (i==1 ? 2 : 3) && b.Statements.Last() is ReturnStatementSyntax, "reject not in original branch " + rejects[i]);
            if (i==0) { Adj(s,-1,"poseDropEnvelope++;"); Adj(s,1,"return;"); }
            else Adj(s,1,i==1 ? "return;" : "ProfileInvalidPacket(MsgWorldEnvelope);");
        }
        string[] requesters = { "AcceptLobbyRemoval","HandleClientReject","TickRemoteLeave","LeaveMultiplayerToMainMenuInternal",
            "TickSteamSocketsFlow","OnSteamLobbyChatUpdate","LeaveSteamLobby","TickSteamBridge" };
        foreach (string m in requesters) {
            var s = Stmt(m=="AcceptLobbyRemoval" ? reopenCall : At(m,"RequestMenuReopenAfterLeave"));
            if (m == "LeaveMultiplayerToMainMenuInternal") {
                var g = (IfStatementSyntax)Neighbour(s,-1);
                Need(Flat(g.Condition) == "!FlushRecoveryWrites(true,true)" && g.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>().Any(), "leave request before successful recovery flush");
            } else Adj(s,-1,"GameManager.Instance.LoadMainMenu();");
        }
        var complete=Stmt(At("TickReopenNetworkMenu","CompleteMenuReopen"));
        Adj(complete,-1,"OpenNativeNetworkMenu(menu);"); Adj(complete,1,"menuTailState.reopenNetworkMenuAt=-1f;");

        // Run real owner, getters, peer methods, slot guards, native-menu tick and both real finally blocks.
        // For explicit/native loading, dispatch and unrelated teardown work, substitute local callbacks.
        return "static class StateFrameCoalesceWire {" + wireMessage + "}\n" + core + "\n" + peer + "\npublic partial class W1801Fixture {\n" + reference + "\n" + string.Join("\n",facades.Values)
            + "\n" + set + "\n" + clear + "\n" + Method(complete)
            + "\nvoid Assign(bool sessionChanged,bool pendingRuleEditMenu,byte[] data) {" + change + "\n" + latch + "}"
            + "\nvoid Disconnect(bool client) { if(client) " + disc + " }\nvoid ResetReconnect() {" + reconnect + "}"
            + "\nvoid Join() {" + join + "} void FoyerReset() {" + lobby + "} void EditRules() {" + rules + "}"
            + "\nvoid Legacy(GameProbe gm) {" + legacy + "\n" + lt + "}"
            + "\nvoid Explicit(Action native, int followedGeneration) {" + explicitLoad + "\ntry {native();} catch(Exception e) {LogCritical(e.Message);} " + et.Finally + "}"
            + "\n" + rejectPort + "\n" + reopenPort
            + "\nvoid OnRemoval() { var port = new SteamDirectoryHost(this); " + removalGuard + " }"
            + "\nvoid RejectAt(int i) { var port = new ProtocolIngressPort(this); switch(i) {"
            + string.Join("\n", rejects.Select((m,i) => "case " + i + ":" + Stmt(i==1 ? rejectCall : At(m,"RecordEnvelopeReject")) + "break;")) + "} }"
            + "\nvoid Leave() {" + Stmt(At("TickRemoteLeave","RequestMenuReopenAfterLeave")) + "} }\n";
    }
}
'@
$audit = [W1801Audit]::new()
foreach ($f in $files) {
    try { $audit.Scan([IO.File]::ReadAllText($f.FullName), $f.FullName -eq $owner) }
    catch { throw "$($f.FullName): $_" }
}
$projected = $audit.Project()
$negative = 0
foreach ($expr in @('p.followingHostLoad = true;', 'p.clientTeamEntryGranted |= true;', '++p.envelopeRejects;',
                     'p.envelopeRejects--;', 'M(ref p.admissionAttemptId);', 'M(out p.reopenNetworkMenuAfterLeave);')) {
    try { ([W1801Audit]::new()).Scan("class Bad { void F() { $expr } }", $false) }
    catch { if ($_.Exception.ToString().Contains('external write/escape')) { $negative++; continue }; throw }
    throw "Missed negative control: $expr"
}
$harness = @'
public partial class W1801Fixture
{
    static int checks;
    static void Check(bool ok,string label) { if (!ok) throw new Exception(label); checks++; }
    static bool Scalar(Type t) { return t == typeof(bool) || t == typeof(Guid) || t == typeof(long); }
    static void Contract()
    {
        const BindingFlags flags = BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        var t = typeof(SessionAdmissionTransitionsCore);
        var fields = t.GetFields(flags);
        Check(fields.Length == 5 && fields.All(f => f.IsPrivate && !f.IsStatic && Scalar(f.FieldType)), "not five private scalar instance fields");
        var props = t.GetProperties(flags);
        Check(props.Length == 5 && props.All(p => p.CanRead && !p.CanWrite && Scalar(p.PropertyType)), "mutable return/setter");
        var cmds = t.GetMethods(flags).Where(m => !m.IsSpecialName).ToArray();
        Check(cmds.Length == 9 && cmds.All(m => !m.IsStatic && m.ReturnType == typeof(void)
            && m.GetParameters().All(p => p.ParameterType == typeof(byte) && !p.IsOut)), "command returns or accepts mutable state");
    }

    bool HasManualPeer;
    PeerHandle savedHandle;
    Guid attemptAtHandleWrite;
    PeerHandle manualPeer {
        get { return savedHandle; }
        set { attemptAtHandleWrite = admissionAttemptId; savedHandle = value; }
    }
    bool Defaults() { return admissionAttemptId == Guid.Empty && !clientTeamEntryGranted && !followingHostLoad && envelopeRejects == 0L && !reopenNetworkMenuAfterLeave; }
    static bool Fresh(Guid now, Guid previous) { return now != Guid.Empty && now != previous; }
    static byte[] Grant(byte value) { var d = new byte[45]; d[43]=1; d[44]=value; return d; }
    void TestAttempts()
    {
        var h = new PeerHandle { id = 7 };
        SetManualPeer(h);
        Guid first = admissionAttemptId;
        Check(first != Guid.Empty && first == attemptAtHandleWrite && HasManualPeer, "first peer attempt precedes binding");
        SetManualPeer(h); Check(admissionAttemptId == first,"same live handle changed attempt");
        SetManualPeer(new PeerHandle { id = 8 });
        Guid second = admissionAttemptId;
        Check(Fresh(second,first) && second == attemptAtHandleWrite,"new handle did not change attempt before binding");
        Disconnect(false); Check(admissionAttemptId == second,"host disconnect changed client attempt");
        Disconnect(true); Guid third = admissionAttemptId; Check(Fresh(third,second),"client disconnect");
        ResetReconnect(); Check(Fresh(admissionAttemptId,third),"same-handle reconnect did not renew");
        ClearManualPeer(); Check(admissionAttemptId == Guid.Empty && attemptAtHandleWrite == Guid.Empty && !HasManualPeer && !manualPeer.IsValid,"clear order");
        SetManualPeer(default(PeerHandle)); Guid emptyHandle = admissionAttemptId;
        SetManualPeer(default(PeerHandle)); Check(Fresh(admissionAttemptId,emptyHandle) && !HasManualPeer,"no old peer even if handles compare equal");
    }
    void TestGrants()
    {
        Assign(false,false,Grant(2)); Check(!clientTeamEntryGranted,"only byte 1 grants");
        Assign(false,false,Grant(1)); Check(clientTeamEntryGranted,"grant");
        Assign(false,false,Grant(0)); Check(clientTeamEntryGranted,"zero cannot revoke a grant");
        Assign(false,true,null); Check(clientTeamEntryGranted,"pending edit must not read byte/latch");
        Assign(true,false,Grant(0)); Check(!clientTeamEntryGranted,"different session cannot inherit grant");
        Assign(true,false,Grant(1)); Check(clientTeamEntryGranted,"new session clears before consuming its own grant");
        Join(); Check(!clientTeamEntryGranted,"connection reset");
        Assign(false,false,Grant(1)); FoyerReset(); Check(!clientTeamEntryGranted,"lobby reset");
        Assign(false,false,Grant(1)); EditRules(); Check(!clientTeamEntryGranted,"begin rule edit");
        Assign(false,true,Grant(1)); Check(!clientTeamEntryGranted,"rule edit re-grant");
        Assign(false,false,Grant(1)); Assign(true,true,null); Check(!clientTeamEntryGranted,"session change clears even in rule edit");
    }

    sealed class GameProbe { internal Action Callback; internal void LoadNextLevel() { Callback(); } }
    int errors, settled; bool closedAtSettlement, throwSettlement; int settledGeneration; string settledReason;
    void LogCritical(string message) { errors++; }
    void ConsumeDeferredFloorRequests(int gen, string reason)
    {
        settled++; closedAtSettlement = !followingHostLoad; settledGeneration = gen; settledReason = reason;
        if (throwSettlement) throw new InvalidOperationException("settlement");
    }
    void TestFloors()
    {
        bool inLoad = false;
        var gm = new GameProbe { Callback = delegate { inLoad = followingHostLoad; } };
        Legacy(gm); Check(inLoad && !followingHostLoad && errors == 0,"legacy success did not close");
        inLoad = false; gm.Callback = delegate { inLoad = followingHostLoad; throw new Exception("native"); };
        Legacy(gm); Check(inLoad && !followingHostLoad && errors == 1,"legacy exception did not close");
        inLoad = false; Explicit(delegate { inLoad = followingHostLoad; }, 4);
        Check(inLoad && !followingHostLoad && closedAtSettlement && settled == 1 && settledGeneration == 4 && settledReason == "follow-invoke","explicit close before settlement");
        inLoad = false; closedAtSettlement = false; Explicit(gm.Callback, 5);
        Check(inLoad && errors == 2 && closedAtSettlement && !followingHostLoad && settled == 2 && settledGeneration == 5,"explicit exception close/order");
        throwSettlement = true; bool observed = false;
        try { Explicit(delegate {}, 6); } catch (InvalidOperationException e) { observed = e.Message == "settlement"; }
        Check(observed && !followingHostLoad && closedAtSettlement && settled == 3,"settlement failure left follow open");
    }
    int profiles;
    void ProfileInvalidPacket(byte opcode) { Check(opcode == StateFrameCoalesceWire.Message && envelopeRejects == 2, "batch profile order/opcode"); profiles++; }
    void TestRejects()
    {
        RejectAt(-1); Check(envelopeRejects == 0L,"not a reject site");
        for (int i=0;i<3;i++) { RejectAt(i); Check(envelopeRejects == i+1,"reject counted other than once at site " + i); }
        ClearManualPeer(); Disconnect(true); ResetReconnect(); Join(); FoyerReset(); EditRules(); Assign(true,false,Grant(0));
        Check(profiles == 1,"only the projected batch port should profile here");
        Check(envelopeRejects == 3L,"session/reconnect/lobby resets changed lifetime counter");
    }

    // Stubs for the native objects used by the real TickReopenNetworkMenu.
    sealed class MainMenuFoyerController {
        internal bool Initialized, Revealed; internal Button NewGameButton;
        internal bool IsDioramaRevealed(bool unused) { return Revealed; }
    }
    sealed class Button { internal dfGUIManager GUIManager; }
    sealed class dfGUIManager { internal bool enabled; internal Camera RenderCamera; }
    sealed class Camera { internal bool enabled; }
    sealed class Tail { internal float reopenNetworkMenuAt = -1f; }
    sealed class GameManager {
        internal static GameManager Instance; internal static bool HasInstance { get { return Instance != null; } }
        internal bool IsLoadingLevel, IsPaused; internal int loads;
        internal void ForceUnpause() { IsPaused=false; }
        internal void LoadMainMenu() { loads++; }
    }
    static class Foyer { internal static bool DoMainMenu; }
    static class Time { internal static float unscaledTime; }
    static class UnityEngine { internal static class Object { internal static T FindObjectOfType<T>() where T:class { return title as T; } } }
    static class AccessTools {
        internal static FieldInfo Field(Type t,string n) { return t.GetField(n, BindingFlags.NonPublic|BindingFlags.Instance); }
        internal static MethodInfo Method(Type t,string n) { return t.GetMethod(n, BindingFlags.NonPublic|BindingFlags.Instance); }
    }
    readonly Tail menuTailState = new Tail();
    static MainMenuFoyerController title;
    int opens; bool throwOpen, pendingDuringOpen;
    void OpenNativeNetworkMenu(MainMenuFoyerController menu) {
        opens++; pendingDuringOpen = reopenNetworkMenuAfterLeave; if (throwOpen) throw new Exception("open");
    }
    void LogBoth(string message) {}
    void WaitTitle(string label) { TickReopenNetworkMenu(); Check(opens == 0 && reopenNetworkMenuAfterLeave, "title readiness: " + label); }
    void TestMenu()
    {
        TickReopenNetworkMenu(); Check(opens==0 && !reopenNetworkMenuAfterLeave,"no leave request");
        OnRemoval(); Check(!reopenNetworkMenuAfterLeave,"removal without game manager requested reopen");
        GameManager.Instance = new GameManager {IsPaused=true}; OnRemoval();
        Check(GameManager.Instance.loads==1 && !GameManager.Instance.IsPaused && reopenNetworkMenuAfterLeave,"lobby removal did not load and request reopen");
        GameManager.Instance=null;
        Leave(); WaitTitle("not title"); Foyer.DoMainMenu = true; WaitTitle("no menu");
        title = new MainMenuFoyerController(); WaitTitle("no manager");
        GameManager.Instance = new GameManager { IsLoadingLevel = true }; WaitTitle("loading");
        GameManager.Instance.IsLoadingLevel=false; WaitTitle("not initialized");
        title.Initialized=true; WaitTitle("no button"); title.NewGameButton = new Button(); WaitTitle("no GUI");
        var gui = new dfGUIManager(); title.NewGameButton.GUIManager = gui; WaitTitle("disabled GUI");
        gui.enabled=true; WaitTitle("no camera"); gui.RenderCamera = new Camera(); WaitTitle("disabled camera");
        gui.RenderCamera.enabled=true; WaitTitle("unrevealed"); title.Revealed=true;
        Time.unscaledTime=2; throwOpen=true; TickReopenNetworkMenu();
        Check(opens==1 && pendingDuringOpen && reopenNetworkMenuAfterLeave && menuTailState.reopenNetworkMenuAt==3f,"exception consumed request");
        throwOpen=false; Time.unscaledTime=2.9f; TickReopenNetworkMenu();
        Check(opens==1 && reopenNetworkMenuAfterLeave,"retry too early");
        pendingDuringOpen=false; Time.unscaledTime=3f; TickReopenNetworkMenu();
        Check(opens==2 && pendingDuringOpen && !reopenNetworkMenuAfterLeave && menuTailState.reopenNetworkMenuAt==-1f,"return before consume at retry");
        TickReopenNetworkMenu(); Check(opens==2,"stale request reopened twice");
    }
    public static int Run()
    {
        Contract(); var a = new W1801Fixture(); var b = new W1801Fixture();
        Check(a.Defaults() && b.Defaults(),"instance defaults");
        a.TestAttempts(); a.TestGrants(); a.TestFloors(); a.TestRejects(); a.TestMenu();
        a.Assign(false,false,Grant(1)); a.Leave(); a.sessionAdmission.BeginHostFloorLoad();
        Check(a.followingHostLoad && a.clientTeamEntryGranted && a.reopenNetworkMenuAfterLeave && a.envelopeRejects==3 && a.admissionAttemptId!=Guid.Empty && b.Defaults(),"five fields shared between instances");
        a.sessionAdmission.EndHostFloorLoad();
        Guid id = a.admissionAttemptId; b.SetManualPeer(new PeerHandle {id=7});
        Check(Fresh(b.admissionAttemptId,id) && a.admissionAttemptId==id && b.envelopeRejects==0,"second instance affected first");
        return checks;
    }
}
'@
$program = "using System; using System.Net; using System.Linq; using System.Reflection; namespace EtgMultiplayer {" + $projected + $harness + "}"
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $program
$checks = [EtgMultiplayer.W1801Fixture]::Run()
Write-Output "PASS T3-P2-W18-01 src=$($files.Count) fields=5 externalWrites=0 refOut=0 mutableEscapes=0 getters=5 commandSites=$($audit.Count) negative=$negative runtimeChecks=$checks CSharp5/in-memory"
