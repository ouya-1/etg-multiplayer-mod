# Ticket #2801: real transition code, projected in memory; no game DLL, sockets or repo build.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
for ($path = $src; $path; $path = Split-Path -Parent $path) {
    if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked source path: $path" }
}
$entries = @(Get-ChildItem -LiteralPath $src -Recurse -Force)
if ($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw 'Linked entry under src' }
$files = @($entries | Where-Object { !$_.PSIsContainer -and $_.Extension -eq '.cs' })
$owner = (Get-Item -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopRecoveryInteractionCore.cs')).FullName
$roslyn = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object {
    $dll = Join-Path $PSHOME $_
    [void][Reflection.Assembly]::LoadFrom($dll)
    $dll
}
$refs = @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName) + $roslyn
Add-Type -ReferencedAssemblies $refs -CompilerOptions @('/langversion:5','/nowarn:1701,1702') -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public sealed class W1901Audit : CSharpSyntaxWalker
{
    const string Core = "CoopRecoveryInteractionCore", State = "coopRecoveryInteraction";
    static readonly string[] Names = { "clientHostResumeRequired", "localRescueTarget", "panelOpen" };
    static readonly string[] Views = { "HostResumeRequired", "PanelOpen" };
    readonly HashSet<string> fields = new HashSet<string>();
    readonly Dictionary<string, string> facades = new Dictionary<string, string>();
    readonly Dictionary<string, InvocationExpressionSyntax> calls = new Dictionary<string, InvocationExpressionSyntax>();
    string core, storage, lifecycleWord, rescueMessage, prepareKind;
    ClassDeclarationSyntax checkpointFlow;
    public string CheckpointSource { get; private set; }
    bool ownerFile, storageFile;
    public string CoreSource { get { return core; } }
    public int Sites { get { return calls.Count; } }
    static void Need(bool condition, string label) { if (!condition) throw new InvalidOperationException(label); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static string TypeOf(SyntaxNode n) {
        var type = n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        return type == null ? "" : type.Identifier.ValueText;
    }
    public void Scan(string source, string path, bool isOwner) {
        ownerFile = isOwner;
        storageFile = path.Replace((char)92, '/').EndsWith("/Session/EtgMultiplayerRecoveryCompletion.cs", StringComparison.Ordinal);
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5), path);
        var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        Need(error == null, "Malformed source: " + error);
        var root = tree.GetRoot();
        foreach (var trivia in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!Names.Concat(Views).Any(n => trivia.ToString().Contains(n)), "Inspect conditional target use: " + path);
        Visit(root);
    }
    public override void VisitClassDeclaration(ClassDeclarationSyntax n) {
        if (n.Identifier.ValueText == Core) {
            Need(ownerFile && core == null && n.Parent is NamespaceDeclarationSyntax && ((NamespaceDeclarationSyntax)n.Parent).Name.ToString() == "EtgMultiplayer" && n.Modifiers.Any(SyntaxKind.InternalKeyword)
                && n.Modifiers.Any(SyntaxKind.SealedKeyword), "Wrong/duplicate core owner");
            core = n.ToString();
        }
        if (n.Identifier.ValueText == "CheckpointTransferFlow") {
            Need(checkpointFlow == null && n.Parent is NamespaceDeclarationSyntax &&
                ((NamespaceDeclarationSyntax)n.Parent).Name.ToString() == "EtgMultiplayer" &&
                n.Modifiers.ToString() == "internal static", "Wrong/duplicate checkpoint flow");
            checkpointFlow = n;
        }
        base.VisitClassDeclaration(n);
    }
    public override void VisitStructDeclaration(StructDeclarationSyntax n) {
        if (n.Identifier.ValueText == "LifecycleWord" && TypeOf(n) == "EtgMultiplayerPlugin") lifecycleWord = n.ToString();
        base.VisitStructDeclaration(n);
    }
    public override void VisitFieldDeclaration(FieldDeclarationSyntax n) {
        foreach (var v in n.Declaration.Variables) {
            string name = v.Identifier.ValueText;
            if (Names.Contains(name) || TypeOf(n) == Core)
                Need(ownerFile && TypeOf(n) == Core && Names.Contains(name) && fields.Add(name)
                    && n.Modifiers.Any(SyntaxKind.PrivateKeyword) && !n.Modifiers.Any(SyntaxKind.StaticKeyword)
                    && Flat(n.Declaration.Type) == (name == "localRescueTarget" ? "int" : "bool"), "Invalid state field: " + name);
            if (name == State) {
                Need(storageFile && TypeOf(n) == "EtgMultiplayerPlugin" && storage == null
                    && Flat(n) == "privatereadonly" + Core + State + "=new" + Core + "();", "State must be readonly and per plugin");
                storage = n.ToString();
            }
            if (name == "MsgRescuePulse" && TypeOf(n) == "EtgMultiplayerPlugin") rescueMessage = n.ToString();
            if (name == "CheckpointPrepare" && TypeOf(n) == "CheckpointTransferFlow") prepareKind = n.ToString();
        }
        base.VisitFieldDeclaration(n);
    }
    public override void VisitPropertyDeclaration(PropertyDeclarationSyntax n) {
        string name = n.Identifier.ValueText;
        if (name == "panelOpen" && TypeOf(n) == "NetworkUiHost") {
            Need(n.SyntaxTree.FilePath.Replace((char)92, '/').EndsWith("/Presentation/EtgMultiplayerCorpsePresentation.cs", StringComparison.Ordinal)
                && Flat(n) == "internalboolpanelOpen{get{returnowner.panelOpen;}}", "Mutable or detached network UI facade");
            base.VisitPropertyDeclaration(n);
            return;
        }
        if (Names.Contains(name)) {
            string view = name == "clientHostResumeRequired" ? Views[0] : Views[1];
            Need(name != "localRescueTarget" && TypeOf(n) == "EtgMultiplayerPlugin"
                && Flat(n) == "privatebool" + name + "{get{return" + State + "." + view + ";}}", "Wrong/non-readonly facade: " + name);
            facades.Add(name, n.ToString());
        }
        if (TypeOf(n) == Core) Need(Flat(n.Type) == "bool" && n.AccessorList != null
            && n.AccessorList.Accessors.Count == 1 && n.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration), "Mutable core view");
        base.VisitPropertyDeclaration(n);
    }
    public override void VisitMethodDeclaration(MethodDeclarationSyntax n) {
        if (TypeOf(n) == Core) Need(new[] { "void", "bool" }.Contains(Flat(n.ReturnType))
            && n.ParameterList.Parameters.All(p => Flat(p.Type) == "int" && !p.Modifiers.Any()), "Mutable/reference core API");
        base.VisitMethodDeclaration(n);
    }
    void Write(ExpressionSyntax e) {
        var paren = e as ParenthesizedExpressionSyntax;
        if (paren != null) { Write(paren.Expression); return; }
        var tuple = e as TupleExpressionSyntax;
        if (tuple != null) { foreach (var a in tuple.Arguments) Write(a.Expression); return; }
        var id = e as IdentifierNameSyntax;
        var member = e as MemberAccessExpressionSyntax;
        string key = id != null ? id.Identifier.ValueText : member != null ? member.Name.Identifier.ValueText : "";
        if (!Names.Contains(key) && !Views.Contains(key)) return;
        if (ownerFile && TypeOf(e) == Core && Names.Contains(key)) return;
        throw new InvalidOperationException("External write/escape: " + key + " at " + e.GetLocation().GetLineSpan());
    }
    public override void VisitAssignmentExpression(AssignmentExpressionSyntax n) { Write(n.Left); base.VisitAssignmentExpression(n); }
    public override void VisitPrefixUnaryExpression(PrefixUnaryExpressionSyntax n) {
        if (n.IsKind(SyntaxKind.PreIncrementExpression) || n.IsKind(SyntaxKind.PreDecrementExpression) || n.IsKind(SyntaxKind.AddressOfExpression)) Write(n.Operand);
        base.VisitPrefixUnaryExpression(n);
    }
    public override void VisitPostfixUnaryExpression(PostfixUnaryExpressionSyntax n) {
        if (n.IsKind(SyntaxKind.PostIncrementExpression) || n.IsKind(SyntaxKind.PostDecrementExpression)) Write(n.Operand);
        base.VisitPostfixUnaryExpression(n);
    }
    public override void VisitArgument(ArgumentSyntax n) {
        if (n.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || n.RefKindKeyword.IsKind(SyntaxKind.RefKeyword)) Write(n.Expression);
        base.VisitArgument(n);
    }
    public override void VisitRefExpression(RefExpressionSyntax n) { Write(n.Expression); base.VisitRefExpression(n); }
    public override void VisitInvocationExpression(InvocationExpressionSyntax n) {
        var member = n.Expression as MemberAccessExpressionSyntax;
        var qualified = member == null ? null : member.Expression as MemberAccessExpressionSyntax;
        if (member != null && (Flat(member.Expression) == State || (qualified != null && qualified.Name.Identifier.ValueText == State))) {
            var m = Method(n);
            if (qualified != null) Need((TypeOf(n) == "CheckpointTransferAccess" &&
                Flat(m.Body) == "{owner.coopRecoveryInteraction.ClearRescueTarget();}") ||
                (TypeOf(n) == "NetworkPresentationUi" && m.Identifier.ValueText == "TryConsumeNetworkPanelEscape" &&
                Flat(n) == "host.coopRecoveryInteraction.CloseNetworkPanel()"), "Unexpected qualified owner call: " + n);
            calls.Add(m.Identifier.ValueText + "/" + member.Name.Identifier.ValueText, n);
        }
        base.VisitInvocationExpression(n);
    }
    static MethodDeclarationSyntax Method(SyntaxNode n) { return n.Ancestors().OfType<MethodDeclarationSyntax>().First(); }
    InvocationExpressionSyntax Site(string method, string command) { return calls[method + "/" + command]; }
    static ExpressionStatementSyntax Statement(SyntaxNode n) { return n.Ancestors().OfType<ExpressionStatementSyntax>().First(); }
    static IfStatementSyntax Branch(SyntaxNode n, string condition) {
        return n.Ancestors().OfType<IfStatementSyntax>().First(i => i.Statement.Span.Contains(n.Span) && (condition == null || Flat(i.Condition) == condition));
    }
    static IEnumerable<StatementSyntax> Range(StatementSyntax at, int before, int after) {
        var statements = ((BlockSyntax)at.Parent).Statements;
        int i = statements.IndexOf(at);
        Need(i >= before && i + after < statements.Count, "Incomplete transition slice: " + at);
        return statements.Skip(i - before).Take(before + 1 + after);
    }
    static string Lines(IEnumerable<SyntaxNode> nodes) { return string.Join("\n", nodes.Select(n => n.ToString())); }
    // Keep the real method signature, guards and effects up to (and including) the panel handoff.
    static string Through(SyntaxNode n, int after) {
        var m = Method(n); int i = m.Body.Statements.IndexOf(Statement(n));
        Need(i >= 0 && i + after < m.Body.Statements.Count, "Panel handoff moved inside/outside a branch: " + m.Identifier);
        return m.WithBody(SyntaxFactory.Block(m.Body.Statements.Take(i + 1 + after))).NormalizeWhitespace().ToFullString();
    }
    // Use the original decoded prepare arm, the real value port and its host factory.
    // Transport admission and the non-prepare arms are outside this interaction-state fixture.
    void ProjectCheckpoint(StringBuilder b) {
        var relay = Method(Site("ClearRescueTarget", "ClearRescueTarget"));
        var port = (StructDeclarationSyntax)relay.Parent;
        var host = (ClassDeclarationSyntax)port.Parent;
        var forward = host.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "HandleCheckpointPacket");
        var factory = host.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "CheckpointPort");
        Need(host.Identifier.ValueText == "EtgMultiplayerPlugin" &&
            Flat(forward.Body) == "{CheckpointTransferFlow.HandleCheckpointPacket(CheckpointPort,packet,source);}" &&
            Flat(factory.AccessorList) == "{get{returnnewCheckpointTransferAccess(this);}}", "Wrong checkpoint forwarding route");

        var handler = checkpointFlow.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "HandleCheckpointPacket");
        var clear = handler.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(i => Flat(i) == "port.ClearRescueTarget()");
        var client = Branch(clear, "port.IsClient");
        var prepare = Branch(clear, "kind==CheckpointPrepare");
        Need(client.Statement.Span.Contains(prepare.Span), "Prepare must remain under the client guard");
        CheckpointSource = "internal static class CheckpointTransferFlow {\n" + prepareKind +
            "\ninternal static void Prepare(Port port, byte kind, Guid id, Guid host, uint epoch, int floor, byte[] packet) {\n" +
            client.WithStatement(SyntaxFactory.Block(prepare)).WithElse(null).NormalizeWhitespace().ToFullString() + "\n} }";
        var members = new List<MemberDeclarationSyntax>();
        members.Add(port.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "owner")));
        members.Add(port.Members.OfType<ConstructorDeclarationSyntax>().Single());
        foreach (var name in new[] { "IsClient", "ResumeRequired", "RecoveryRequired", "Started", "Epoch", "Floor", "Client", "Slot", "Now" })
            members.Add(port.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name));
        foreach (var name in new[] { "WasReleased", "ClearRescueTarget", "BeginClone", "Protect" })
            members.Add(port.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name));
        b.AppendLine(port.WithMembers(SyntaxFactory.List(members)).NormalizeWhitespace().ToFullString())
         .AppendLine(factory.ToString())
         .AppendLine("void Checkpoint(byte kind, Guid id, Guid host, uint epoch, int floor, byte[] packet) { CheckpointTransferFlow.Prepare(CheckpointPort, kind, id, host, epoch, floor, packet); }");
    }
    public string Project() {
        Need(core != null && storage != null && fields.SetEquals(Names) && facades.Count == 2 && Sites == 17
            && lifecycleWord != null && rescueMessage != null && prepareKind != null && checkpointFlow != null, "Incomplete source/command inventory");
        var b = new StringBuilder();
        b.AppendLine(storage).AppendLine(facades[Names[0]]).AppendLine(facades[Names[2]])
         .AppendLine(lifecycleWord).AppendLine(rescueMessage);
        foreach (var key in new[] { "TickLocalRescueInput/TryBeginRescuePulse", "ResetClientHostContinuation/ClearHostResumeRequirement",
            "OpenNativeNetworkMenu/CloseNetworkPanel", "ApplyReceivedSettlement/CloseNetworkPanel", "ToggleNetworkUi/ToggleNetworkPanel",
            "TryConsumeNetworkPanelEscape/CloseNetworkPanel" }) {
            var m = Method(calls[key]);
            if (key == "TryConsumeNetworkPanelEscape/CloseNetworkPanel" && TypeOf(m) == "NetworkPresentationUi")
                b.AppendLine("bool TryConsumeNetworkPanelEscape()" + m.Body.ToString().Replace("host.", ""));
            else b.AppendLine(m.ToString());
        }

        var slot = Branch(Site("ApplyAdmittedSlot","RequireHostResume"), null);
        b.AppendLine("void Admitted(byte[] data) {").AppendLine(Lines(Range(slot,0,1))).AppendLine("}");
        var floor = Branch(Site("ApplyRecoveryFloor","RequireHostResume"), null);
        b.AppendLine("void FloorResume(FloorDescriptor floor) {").AppendLine(floor.ToString()).AppendLine("}");
        var publish = Branch(Site("PublishClientRecoveryCompletion","ClearHostResumeRequirement"), null);
        b.AppendLine("void Publish(Completion completion) {").AppendLine(Lines(Range(publish,1,1))).AppendLine("}");

        ProjectCheckpoint(b);
        var clear = Statement(Site("PrepareCoopFloorLoad","ClearRescueTarget"));
        b.AppendLine("void FloorCleanup(int? nextFloor) {").AppendLine(Method(clear).Body.Statements[0].ToString())
         .AppendLine(Lines(Range(clear,1,1))).AppendLine("}");
        var leave = Statement(Site("RemoveRemotePlayer","ForgetRescueTargetForSlot"));
        b.AppendLine("void Leave(int slot) {").AppendLine(Lines(Range(leave,1,1))).AppendLine("}");

        var opt = Branch(Site("ParseArgs","OpenNetworkPanel"),null);
        b.AppendLine("void Option(string a) {").AppendLine(opt.WithElse(null).ToString()).AppendLine("}");
        var sync = Branch(Site("HandleCoopLife","CloseNetworkPanel"),null);
        b.AppendLine("void LifePage() {").AppendLine(sync.ToString()).AppendLine("}");
        b.AppendLine(Through(Site("BeginSettlement","CloseNetworkPanel"),1))
         .AppendLine(Through(Site("RequestVictorySettlement","CloseNetworkPanel"),1))
         .AppendLine(Through(Site("RequestCoopGameOver","CloseNetworkPanel"),2));
        return b.ToString();
    }
}
'@
$audit = [W1901Audit]::new()
foreach ($file in $files) {
    $audit.Scan([IO.File]::ReadAllText($file.FullName), $file.FullName, ($file.FullName -eq $owner))
}
$projection = $audit.Project()
$negative = 0
foreach ($bad in @('p.clientHostResumeRequired = true;', 'b = p.panelOpen = false;', 'p.localRescueTarget++;',
        'F(ref p.clientHostResumeRequired);', 'F(out p.localRescueTarget);', 'p.PanelOpen ^= true;')) {
    $rejected = $false
    try { ([W1901Audit]::new()).Scan("class Other { void F(Other p) { $bad } }", 'negative.cs', $false) } catch {
        if (!$_.Exception.GetBaseException().Message.StartsWith('External write/escape:')) { throw }
        $rejected = $true
    }
    if (!$rejected) { throw "Undetected external write/ref/out: $bad" }
    $negative++
}
# Only the boundary objects are doubles. The state, facades, packet writes, guards,
# adjacent effects and six small entry points come straight from the audited Roslyn trees.
$fixture = @'
    static int checks;
    readonly List<string> log = new List<string>();
    static void Check(bool pass, string label) {
        if (!pass) throw new InvalidOperationException(label);
        checks++;
    }
    void Expect(string expected, string label) {
        string got = string.Join(",", log);
        Check(got == expected, label + ": expected [" + expected + "], got [" + got + "]");
        log.Clear();
    }
    int Target { get { return (int)typeof(CoopRecoveryInteractionCore).GetField("localRescueTarget",
        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(coopRecoveryInteraction); } }
    string R { get { return clientHostResumeRequired ? "+" : "-"; } }
    string P { get { return panelOpen ? "+" : "-"; } }
    static int Bit(bool b) { return b ? 1 : 0; }
    void LogBoth(string s) { log.Add(s); }
    bool Defaults() { return !clientHostResumeRequired && Target == -1 && !panelOpen; }

    readonly Observer clientRecoveryGate, checkpointHandoff, clientRecoveryProgress, checkpointRelease,
        lobbyPanelInput, settlementDisplay, victorySettlementGate, deathSummaryOpening;
    readonly Channels rescueChannels;
    EtgMultiplayerPlugin() {
        clientRecoveryGate = checkpointHandoff = clientRecoveryProgress = checkpointRelease = lobbyPanelInput =
            settlementDisplay = victorySettlementGate = deathSummaryOpening = new Observer(this);
        rescueChannels = new Channels(this);
    }
    sealed class Observer {
        readonly EtgMultiplayerPlugin p;
        internal Observer(EtgMultiplayerPlugin plugin) { p = plugin; }
        internal void YieldToHostResume() { p.log.Add("yield" + p.R); p.clientRecoveryRequired = false; }
        internal void RequireJournalRecovery() { p.log.Add("journal" + p.R); p.clientRecoveryRequired = true; }
        internal void ClearRequirement() { p.log.Add("clear" + p.R); p.clientRecoveryRequired = false; }
        internal void InvalidateHandshake() { p.log.Add("invalidate" + p.R + p.Flags); }
        internal void CompleteClientResume(uint epoch) { p.log.Add("done" + epoch + p.R); }
        internal void PublishCompletion(uint epoch) { p.log.Add("publish" + epoch + p.R); }
        internal void DiscardClientCheckpoint() { p.log.Add("discard" + p.R + p.Flags); }
        internal void ForgetClientCompletion() { p.log.Add("forget" + Bit(p.clientHostReceiver == null
            && p.clientHostTransfer == Guid.Empty && p.checkpointGenerationContext != null)); }
        internal bool IsReleasedClientCheckpoint(Guid id) { return id == p.released; }
        internal bool WasEscapeConsumed(int frame) { return p.consumedFrame == frame; }
        internal void ConsumeEscape(int frame) { p.consumedFrame = frame; p.log.Add("consume" + frame + p.P); }
        internal bool HasPacket { get { return p.hasPacket; } }
        internal void Hide() { p.log.Add("hide" + p.P); }
        internal void TogglePendingPage() { p.log.Add("pending" + p.P); }
        internal void BeginDisplay() { p.log.Add("display" + p.P); }
        internal void SelectResultPage(bool custom) { p.log.Add("page" + Bit(custom) + p.P); }
        internal void CommitFinalRows() { p.log.Add("rows" + p.P); }
        internal void RefreshPageVisibility() { p.log.Add("refresh" + p.P); }
        internal bool TryRequest(bool started, bool native) { p.log.Add("gate" + Bit(started) + Bit(native)); return p.allowVictory; }
        internal void Victory(byte reason, bool native) { p.log.Add("victory" + reason + p.P); }
        internal void GameOver() { p.log.Add("gameover" + p.P); }
    }

    bool sessionStarted, clientRecoveryRequired;
    uint sessionEpoch = 42, clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch;
    sealed class FloorDescriptor { internal bool resume; }
    sealed class Handshake { internal bool hostResume; }
    sealed class Completion { internal Handshake handshake = new Handshake(); }
    object clientHostReceiver, checkpointGenerationContext; Guid clientHostTransfer;
    bool prepared, applied, selecting;
    string Flags { get { return "" + Bit(prepared) + Bit(applied) + Bit(selecting); } }
    bool clientHostResumePrepared { set { log.Add("prepared" + Bit(value) + R); prepared = value; } }
    bool clientHostResumeApplied { set { log.Add("applied" + Bit(value) + R); applied = value; } }
    bool clientHostSelectingCharacter { set { log.Add("select" + Bit(value) + R); selecting = value; } }
    static byte[] Mode(byte mode) { var data = new byte[7]; data[6] = mode; return data; }
    void ResumeCases() {
        sessionStarted = true; clientHostResumeCompletedEpoch = clientRecoveryCompletedEpoch = sessionEpoch;
        Admitted(Mode(0)); Admitted(Mode(1)); Admitted(Mode(2)); Expect("", "completed epoch ignored");
        sessionStarted = false; Admitted(Mode(0)); Admitted(Mode(3)); Expect("", "only mode 2 starts host resume");
        Admitted(Mode(2)); Admitted(Mode(1)); Expect("yield+", "not started: flag precedes yield, excludes journal");
        var c = new Completion();
        Publish(c); Expect("clear+,publish42+", "journal publication leaves host flag set");
        c.handshake.hostResume = true; Publish(c); Expect("clear+,done42-,publish42-", "host completion ordering");
        sessionStarted = true; --clientHostResumeCompletedEpoch; --clientRecoveryCompletedEpoch;
        Admitted(Mode(1)); Expect("journal-", "ordinary slot"); Check(clientRecoveryRequired, "journal gate");
        Admitted(Mode(2)); Expect("yield+", "incomplete epoch"); Check(!clientRecoveryRequired, "original yield call");
        Option("-etgm-showui"); coopRecoveryInteraction.TryBeginRescuePulse(3);
        prepared = applied = selecting = true;
        clientHostReceiver = checkpointGenerationContext = new object(); clientHostTransfer = Guid.NewGuid();
        ResetClientHostContinuation();
        Expect("invalidate+111,select0+,applied0+,prepared0+,discard-000,forget1", "right-to-left resume reset and discard");
        Check(checkpointGenerationContext == null && !clientHostResumeRequired && Target == 3 && panelOpen, "reset independence");
        var floor = new FloorDescriptor();
        FloorResume(floor); Expect("", "normal floor");
        floor.resume = true; FloorResume(floor); Expect("yield+", "resuming floor");
        floor.resume = false; FloorResume(floor); Check(clientHostResumeRequired && Target == 3 && panelOpen, "normal floor does not clear latch");
    }

    sealed class PlayerController {}
    sealed class GameManager { internal static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer = new PlayerController(); }
    struct Vector3 { public static readonly Vector3 zero = new Vector3(); }
    sealed class Life { internal int deaths; }
    sealed class Sequence { uint n; internal uint NextRescuePulseSequence() { return ++n; } }
    readonly Sequence coopLifeReplication = new Sequence();
    readonly object manualPeer = new object();
    bool IsClient, ready = true; byte mySlot = 2; int myFloor = 3;
    int wanted = -1, samples, builds; byte builtKind, builtSlot; float rescueSendTimer;
    readonly List<byte[]> pulses = new List<byte[]>(); readonly List<string> routes = new List<string>();
    bool LocalVitalsReady() { return ready; }
    int FindLocalRescueTarget(PlayerController player) { ++samples; return wanted; }
    Life GetCoopLife(int slot) { return new Life { deaths = 100 + slot }; }
    byte[] BuildPacket(byte kind, byte slot, Vector3 pos) { ++builds; builtKind = kind; builtSlot = slot; return new byte[24]; }
    void SendWorldPacket(byte[] packet, object peer) { pulses.Add(packet); routes.Add(peer == manualPeer ? "client" : "wrong-peer"); }
    void AcceptRescuePulse(int rescuer, byte[] pulse) { pulses.Add(pulse); routes.Add("host" + rescuer); }
    void Pulse(int seq, int target, int death, string route) {
        Check(pulses.Count == seq && builds == seq && builtKind == 0x61 && builtSlot == mySlot, "pulse identity/budget " + seq);
        var packet = pulses[seq - 1];
        Check(BitConverter.ToUInt32(packet,8) == (uint)seq && packet[12] == target && BitConverter.ToInt32(packet,16) == death
            && routes[seq-1] == route, "pulse wire projection " + seq);
    }
    void RescueCases() {
        ready = false; TickLocalRescueInput(0); Check(samples == 0 && builds == 0, "no sampling until vitals ready");
        ready = true; TickLocalRescueInput(0); Check(samples == 1 && builds == 0 && Target == -1, "initial none to none");
        float previous = BitConverter.ToSingle(BitConverter.GetBytes(BitConverter.ToInt32(BitConverter.GetBytes(.1f),0) - 1),0);
        wanted = 2; TickLocalRescueInput(previous); Check(samples == 1 && builds == 0, "one float below 0.1 seconds");
        TickLocalRescueInput(.1f - previous); Pulse(1,2,102,"host0"); Check(Target == 2, "due at exactly 0.1 seconds");
        IsClient = true; TickLocalRescueInput(.1f); Pulse(2,2,102,"client");
        wanted = 1; TickLocalRescueInput(.1f); Pulse(3,1,101,"client");
        wanted = -1; TickLocalRescueInput(.05f); Check(builds == 3 && Target == 1, "cancel respects cadence");
        TickLocalRescueInput(.05f); Pulse(4,255,0,"client"); Check(Target == -1, "cancel releases");
        TickLocalRescueInput(.1f); TickLocalRescueInput(.1f); Check(builds == 4 && samples == 7, "only one 255");
        wanted = 0; TickLocalRescueInput(.1f); Pulse(5,0,100,"client");
        wanted = -1; TickLocalRescueInput(.1f); Pulse(6,255,0,"client");
    }

    internal sealed class ClientCheckpointBarrier { internal Guid id, host; internal int floor; internal uint epoch; internal byte slot; internal float lastSeen; }
    ClientCheckpointBarrier barrier;
    ClientCheckpointBarrier clientCheckpointBarrier {
        get { return barrier; } set { log.Add("barrier:" + Target); barrier = value; }
    }
    Guid released;
    void BeginLocalClone(int floor, byte slot) { log.Add("clone:" + floor + ":" + slot + ":" + Target + ":" + Bit(barrier != null)); }
    void ProtectForRecovery() { log.Add("protect:" + Target + ":" + Bit(barrier != null)); }
    const int MaxPeers = 3; const byte LifeReasonRescuerLost = 5;
    sealed class RescueChannel { internal int target; }
    sealed class Channels : Dictionary<int,RescueChannel> {
        readonly EtgMultiplayerPlugin p;
        internal Channels(EtgMultiplayerPlugin plugin) { p = plugin; }
        internal new void Clear() { p.log.Add("channels:" + p.Target); base.Clear(); }
    }
    void RunCleanupStepIsolated(string phase, string domain, Action action) { log.Add(phase + ":" + domain); action(); }
    void CancelRescueChannel(int slot, byte reason) { log.Add("cancel" + slot + ":" + reason + ":" + Target); rescueChannels.Remove(slot); }
    void InvalidatePingSlot(int slot) { log.Add("ping" + slot + ":" + Target); }
    void CleanupCases() {
        Guid host = Guid.NewGuid(), id = Guid.NewGuid();
        Option("-etgm-showui"); coopRecoveryInteraction.TryBeginRescuePulse(2);
        var packet = new byte[73]; packet[72] = 3;
        Time.unscaledTime = 12;
        Checkpoint(1,id,host,42,1,packet); Expect("", "host cannot enter client prepare");
        Check(barrier == null && Target == 2, "host prepare did not consume rescue"); IsClient = true;
        released = id; Checkpoint(1,id,host,42,1,packet); released = Guid.Empty;
        Checkpoint(2,id,host,42,1,packet); Checkpoint(1,id,host,42,2,packet);
        coopRecoveryInteraction.RequireHostResume(); Checkpoint(1,id,host,42,1,packet); coopRecoveryInteraction.ClearHostResumeRequirement();
        clientRecoveryRequired = true; Checkpoint(1,id,host,42,1,packet); clientRecoveryRequired = false;
        Expect("", "checkpoint admission rejects"); Check(barrier == null && Target == 2 && panelOpen, "rejected prepare preserves target");
        Checkpoint(1,id,host,42,1,packet); Expect("barrier:2,clone:1:3:-1:1,protect:-1:1", "new barrier then clear then clone/protect");
        Check(barrier.id == id && barrier.host == host && barrier.epoch == 42 && barrier.floor == 1
            && barrier.slot == mySlot && barrier.lastSeen == 12 && panelOpen && !clientHostResumeRequired, "barrier identity, sibling state");
        coopRecoveryInteraction.TryBeginRescuePulse(3); Checkpoint(1,id,host,42,1,packet);
        Expect("", "duplicate barrier"); Check(Target == 3, "duplicate does not clear new rescue");
        barrier = null; sessionStarted = true; packet[72] = 0;
        Checkpoint(1,id,host,41,4,packet); Checkpoint(1,id,host,42,3,packet); Expect("", "in-session epoch/floor rejects");
        Checkpoint(1,id,host,42,4,packet); Expect("barrier:3,protect:-1:1", "prepare without clone");
        coopRecoveryInteraction.RequireHostResume(); coopRecoveryInteraction.TryBeginRescuePulse(2);
        rescueChannels[0] = new RescueChannel {target=1}; rescueChannels[1] = new RescueChannel {target=3}; rescueChannels[2] = new RescueChannel {target=3};
        Leave(1); Expect("cancel0:5:2,cancel1:5:2,ping1:2", "nonmatching departure");
        Check(Target == 2 && rescueChannels.Count == 1 && clientHostResumeRequired && panelOpen, "other departure preserves rescue");
        Leave(2); Expect("cancel2:5:2,ping2:-1", "matching departure only"); Check(Target == -1, "matching departure clears");
        foreach (int? next in new int?[] { 4, null }) {
            coopRecoveryInteraction.TryBeginRescuePulse(1); rescueChannels[0] = new RescueChannel {target=1};
            FloorCleanup(next); Expect((next.HasValue ? "floor-load" : "session-reset") + ":rescueChannels,channels:1", "channels clear before target");
            Check(Target == -1 && rescueChannels.Count == 0 && clientHostResumeRequired && panelOpen, "floor clears only rescue");
        }
    }

    bool nativeDeathPageOwnsSettlement, settlementFinalized, settlementPending, personalPauseActive;
    bool allowVictory, hasPacket, ClientEndingReplayRequired, victorySettlementRequested, allDead;
    bool gameOverRequested, hostFloorLoading, sacrifice, cloneReady, gunSoul;
    int teamCloneSlot, terminalSettlementPhase; byte settlementReason;
    sealed class LifeTail { internal int gameOverRequests; }
    readonly LifeTail lifecycleTailState = new LifeTail();
    bool RosterAllDead() { return allDead; }
    bool TryBeginHeroSacrifice() { return sacrifice; }
    bool TryBeginTeamClone() { return cloneReady; }
    bool TryBeginGunSoulReset() { return gunSoul; }
    void EndPersonalBook() { log.Add("book" + P); }
    void HandoffPersonalPause() { personalPauseActive = false; log.Add("handoff" + P); }
    void AbortSequentialPastQueue(string reason) { log.Add(reason + P); }
    void ApplyClientCoopPastDuelSettlement() { log.Add("past" + P); }
    void RecordLocalSettlementDeath() { log.Add("record" + P); }

    enum NetworkMenuView { SteamBrowser }
    sealed class MainMenuFoyerController {}
    sealed class NetworkMenu { internal EtgMultiplayerPlugin plugin; internal bool IsVisible, modal; }
    NetworkMenu networkMenu;
    static class dfGUIManager {
        internal static bool ModalStackContainsControl(NetworkMenu m) { return m.modal; }
        internal static void PushModal(NetworkMenu m) { m.plugin.log.Add("modal" + m.plugin.P); m.modal = true; }
    }
    void ConfigureNetworkMenuEntry(MainMenuFoyerController menu) {}
    void CreateNativeNetworkMenu(MainMenuFoyerController menu) { networkMenu = new NetworkMenu {plugin=this}; }
    void SetNativeMenuButtonsVisible(bool value) {}
    void InstallSteamBridge() { log.Add("install" + P); }
    void SetNetworkMenuView(NetworkMenuView view) { log.Add("view" + P); }

    static class Time { internal static int frameCount; internal static float unscaledTime; }
    enum KeyCode { Escape }
    static class Input { internal static bool down; internal static bool GetKeyDown(KeyCode key) { return key == KeyCode.Escape && down; } }
    sealed class Cancel { internal bool WasPressed; }
    sealed class Actions { internal Cancel CancelAction = new Cancel(); }
    sealed class BraveInput { internal static BraveInput PlayerlessInstance; internal Actions ActiveActions; }
    int nativeRebindTarget = -1, consumedFrame = -1;
    void SyncNetworkPanelInputLock() { log.Add("lock" + consumedFrame + P); }

    void PanelCases() {
        Option("-etgm-debug"); Check(!panelOpen, "unrelated option");
        Option("-ETGM-SHOWUI"); Option("-etgm-showui"); Check(panelOpen, "showui opens idempotently");
        coopRecoveryInteraction.RequireHostResume(); coopRecoveryInteraction.TryBeginRescuePulse(3);
        OpenNativeNetworkMenu(new MainMenuFoyerController()); Expect("modal+,install-,view-", "menu closes between modal and install");
        Check(!panelOpen && networkMenu.IsVisible && networkMenu.modal, "native menu visible");
        ToggleNetworkUi(); Expect("network panel opened", "ordinary toggle open");
        ToggleNetworkUi(); Expect("network panel closed", "ordinary toggle close");
        settlementPending = true; ToggleNetworkUi(); Expect("pending-", "pending page only while panel closed");
        Option("-etgm-showui"); ToggleNetworkUi(); Expect("pending+", "pending page only while panel open");
        settlementFinalized = true; ToggleNetworkUi(); Expect("", "frozen before pending");
        Check(panelOpen, "frozen leaves panel untouched");
        nativeDeathPageOwnsSettlement = true; ToggleNetworkUi(); Expect("hide+", "native ownership wins even while frozen");
        Check(panelOpen, "native death cannot flip open panel");
        settlementFinalized = settlementPending = false; coopRecoveryInteraction.CloseNetworkPanel();
        ToggleNetworkUi(); Expect("hide-", "native death page alone suppresses toggle"); Check(!panelOpen, "no panel over native death");
        nativeDeathPageOwnsSettlement = false; Option("-etgm-showui");
        Time.frameCount = 10; nativeRebindTarget = 0; Input.down = true;
        Check(!TryConsumeNetworkPanelEscape() && panelOpen, "no escape during rebind");
        nativeRebindTarget = -1; Input.down = false;
        Check(!TryConsumeNetworkPanelEscape() && panelOpen && consumedFrame == -1, "no input, no consume");
        Input.down = true; Check(TryConsumeNetworkPanelEscape() && !panelOpen, "keyboard escape closes");
        Expect("consume10-,lock10-,network panel closed by escape", "close before mark frame before lock");
        Check(TryConsumeNetworkPanelEscape(), "same frame remains consumed"); Expect("", "same frame no second effects");
        ++Time.frameCount; Check(!TryConsumeNetworkPanelEscape(), "consumption expires next frame");
        Option("-etgm-showui"); Input.down = false;
        BraveInput.PlayerlessInstance = new BraveInput();
        Check(!TryConsumeNetworkPanelEscape(), "no active gamepad actions");
        BraveInput.PlayerlessInstance.ActiveActions = new Actions(); BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed = true;
        Check(TryConsumeNetworkPanelEscape(), "gamepad cancel"); Expect("consume11-,lock11-,network panel closed by escape", "gamepad ordering");
        Check(!panelOpen && Target == 3 && clientHostResumeRequired, "closing doesn't clear resume or rescue");
        BraveInput.PlayerlessInstance = null;
    }
    void SettlementCases() {
        Option("-etgm-showui"); coopRecoveryInteraction.RequireHostResume(); coopRecoveryInteraction.TryBeginRescuePulse(2);
        IsClient = true; BeginSettlement(1); IsClient = false; settlementPending = true; BeginSettlement(1);
        settlementPending = false; settlementFinalized = true; BeginSettlement(1);
        Expect("", "begin rejected"); Check(panelOpen, "begin guard preserves panel");
        settlementFinalized = false; personalPauseActive = true; BeginSettlement(2);
        Expect("book+,handoff+,display+", "accepted settlement starts display before close");
        Check(!panelOpen && settlementReason == 2, "begin closes panel");
        Option("-etgm-showui"); RequestVictorySettlement(2,true); Expect("gate01", "victory rejected");
        Check(panelOpen, "rejected victory keeps panel");
        allowVictory = true; RequestVictorySettlement(2,true);
        Expect("gate01,page0+,victory2-", "native victory closes after page selection");
        Option("-etgm-showui"); RequestVictorySettlement(3,true);
        Expect("gate01,page1+,victory3-", "duel chooses custom page");
        Option("-etgm-showui"); IsClient = true; RequestCoopGameOver();
        IsClient = false; hostFloorLoading = true; RequestCoopGameOver(); hostFloorLoading = false;
        teamCloneSlot = 1; RequestCoopGameOver(); teamCloneSlot = 0;
        sacrifice = true; RequestCoopGameOver(); sacrifice = false; cloneReady = true; RequestCoopGameOver(); cloneReady = false;
        gunSoul = true; RequestCoopGameOver(); gunSoul = false;
        Expect("", "game-over guards"); Check(panelOpen && !gameOverRequested, "recovery alternatives do not close panel");
        personalPauseActive = true; RequestCoopGameOver();
        Expect("team-wipe+,page1+,handoff-,gameover-", "game-over close precedes handoff/open");
        Check(lifecycleTailState.gameOverRequests == 1 && !panelOpen, "game-over accepted once");
        Option("-etgm-showui"); RequestCoopGameOver(); Check(panelOpen, "duplicate game over does not close");
        LifePage(); terminalSettlementPhase = 1;
        hasPacket = true; LifePage(); hasPacket = false; settlementPending = true; LifePage(); settlementPending = false;
        settlementFinalized = true; LifePage(); settlementFinalized = false; ClientEndingReplayRequired = true; LifePage();
        Expect("", "lifecycle page rejected"); Check(panelOpen, "blocked lifecycle page preserves panel");
        allDead = true; personalPauseActive = true; LifePage(); Expect("book+,handoff+,display+", "host-directed lifecycle page");
        Check(!panelOpen, "accepted lifecycle page closes");
        Option("-etgm-showui"); allDead = false; victorySettlementRequested = true; LifePage(); Expect("display+", "victory replay branch");
        Check(!panelOpen, "victory replay closes");
        Option("-etgm-showui"); settlementReason = 3; ApplyReceivedSettlement();
        Expect("rows+,past+,refresh+,record-", "received final result closes between refresh and recording");
        Check(!panelOpen && Target == 2 && clientHostResumeRequired, "settlement doesn't clear rescue/resume");
    }
    public static int Run() {
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        Check(a.Defaults() && b.Defaults() && !object.ReferenceEquals(a.coopRecoveryInteraction,b.coopRecoveryInteraction),
            "fresh instance defaults/identity");
        a.ResumeCases(); Check(b.Defaults(), "all fields independent between instances");
        b.Option("-etgm-showui"); b.coopRecoveryInteraction.TryBeginRescuePulse(1); b.coopRecoveryInteraction.CloseNetworkPanel();
        Check(b.Target == 1 && !b.panelOpen && !b.clientHostResumeRequired && a.Target == 3 && a.panelOpen && a.clientHostResumeRequired,
            "second instance does not disturb the first");
        new EtgMultiplayerPlugin().RescueCases(); new EtgMultiplayerPlugin().CleanupCases();
        new EtgMultiplayerPlugin().PanelCases(); new EtgMultiplayerPlugin().SettlementCases();
        return checks;
    }
'@
$source = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
namespace W1901Offline {
using Port = W1901Offline.EtgMultiplayerPlugin.CheckpointTransferAccess;
using ClientCheckpointBarrier = W1901Offline.EtgMultiplayerPlugin.ClientCheckpointBarrier;
$($audit.CheckpointSource)
$($audit.CoreSource)
public partial class EtgMultiplayerPlugin {
$projection
$fixture
} }
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
$runtime = [W1901Offline.EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W19-01 src=$($files.Count) privateFields=3 pluginFields=0 getterFacades=2 commandSites=$($audit.Sites) externalWrites=0 refOut=0 mutableEscapes=0 negatives=$negative runtimeChecks=$runtime CSharp5/in-memory"
