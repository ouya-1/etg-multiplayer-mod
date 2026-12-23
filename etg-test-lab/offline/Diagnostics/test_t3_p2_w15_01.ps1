$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src'
$roslyn = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object { Join-Path $PSHOME $_ }
foreach ($dll in $roslyn) { Add-Type -Path $dll }
$refs = @([IO.Directory]::GetFiles((Join-Path $PSHOME 'ref'), '*.dll')) + $roslyn
# PowerShell can ship Roslyn built against the previous System.Runtime version.
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public sealed class W15CompletionAudit {
    const string Flag = "clientRecoveryCompletionActive", Core = "ClientRecoveryCompletionGateCore";
    public int Files, Fields, Facades, CoreWrites, ExternalWrites, Escapes;
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static CompilationUnitSyntax Parse(string code) { return CSharpSyntaxTree.ParseText(code, Options).GetCompilationUnitRoot(); }
    static void Require(bool ok, string why) { if (!ok) throw new Exception(why); }
    static bool Inside(SyntaxNode n, bool trusted) {
        var type = n.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();
        return trusted && type != null && type.Identifier.ValueText == Core;
    }
    public void Scan(string code, bool trusted) {
        var tree = Parse(code); Files++;
        foreach (var n in tree.DescendantNodes()) {
            var f = n as FieldDeclarationSyntax;
            if (f != null && f.Declaration.Variables.Any(v => v.Identifier.ValueText == Flag)) {
                Fields++;
                Require(Inside(f, trusted) && f.Modifiers.Any(SyntaxKind.PrivateKeyword)
                    && !f.Modifiers.Any(SyntaxKind.StaticKeyword) && f.Declaration.Type.ToString() == "bool", "wrong field owner/type/access");
            }
            var p = n as PropertyDeclarationSyntax;
            if (p != null && p.Identifier.ValueText == Flag) {
                Facades++;
                Require(trusted && ((ClassDeclarationSyntax)p.Parent).Identifier.ValueText == "EtgMultiplayerPlugin"
                    && p.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration)
                    && p.Type.ToString() == "bool" && !p.Modifiers.Any(SyntaxKind.StaticKeyword), "facade must be a per-owner bool getter");
            }
            var id = n as IdentifierNameSyntax;
            if (id == null || id.Identifier.ValueText != Flag) continue;
            ExpressionSyntax x = id;
            var member = x.Parent as MemberAccessExpressionSyntax;
            bool self = true;
            if (member != null && member.Name == id) { x = member; self = member.Expression is ThisExpressionSyntax; }
            while (x.Parent is ParenthesizedExpressionSyntax) x = (ExpressionSyntax)x.Parent;
            var a = x.Parent as AssignmentExpressionSyntax;
            var arg = x.Parent as ArgumentSyntax;
            var parent = x.Parent;
            if (parent is RefExpressionSyntax || parent.IsKind(SyntaxKind.AddressOfExpression)
                || (arg != null && arg.RefKindKeyword.RawKind != 0)) Escapes++;
            if ((a != null && a.Left == x) || parent.IsKind(SyntaxKind.PreIncrementExpression)
                || parent.IsKind(SyntaxKind.PreDecrementExpression) || parent.IsKind(SyntaxKind.PostIncrementExpression)
                || parent.IsKind(SyntaxKind.PostDecrementExpression)) {
                if (Inside(id, trusted) && self) CoreWrites++; else ExternalWrites++;
            }
        }
    }
    static ClassDeclarationSyntax Plugin(string file) {
        return Parse(File.ReadAllText(file)).DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin");
    }
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax p, string name) {
        return p.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    public static string Project(string completionFile, string reconnectFile) {
        var p = Plugin(completionFile); var r = Plugin(reconnectFile);
        var core = p.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Core);
        Require(core.Members.OfType<FieldDeclarationSyntax>().Count() == 1
            && core.Members.OfType<PropertyDeclarationSyntax>().All(x => x.Type.ToString() == "bool"
                && x.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration))
            && core.Members.OfType<MethodDeclarationSyntax>().All(m => m.ReturnType.ToString() == "void" || m.ReturnType.ToString() == "bool"),
            "gate must not expose mutable state");
        var gate = p.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Type.ToString() == Core);
        Require(gate.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) && !gate.Modifiers.Any(SyntaxKind.StaticKeyword), "gate must be per instance");
        var facade = p.Members.OfType<PropertyDeclarationSyntax>().Single(x => x.Identifier.ValueText == Flag);
        string[] calls = { "clientRecoveryCompletions.Clear();", "clientRecoveryCompletionGate.Clear();", "clientJournalRestoreGuard.Clear();" };
        var reset = Method(r, "RefreshRecoverySaveSlot").Body.Statements;
        var indexes = Enumerable.Range(0, reset.Count).Where(i => calls.Contains(reset[i].WithoutTrivia().ToString())).ToArray();
        Require(indexes.Length == 3 && indexes[2] - indexes[0] == 2, "expected three consecutive top-level reset statements");
        string resetBody = string.Join("\n", indexes.Select(i => reset[i].ToString()));
        return string.Join("\n", new string[] { core.ToString(), gate.ToString(), facade.ToString(),
            Method(r,"ClientRecoveryHandshakeMatches").ToString(), Method(p,"OwnsClientRecoveryAcknowledgement").ToString(),
            Method(p,"ClientRecoveryPublicationCurrent").WithIdentifier(SyntaxFactory.Identifier("PublicationCurrentFromProduct")).ToString(),
            Method(p,"CompleteClientRecoveryHandshake").ToString(),
            "private void ResetProjected() { " + resetBody + " }" });
    }
}
'@
$session = Join-Path $src 'Session'
$completion = Join-Path $session 'EtgMultiplayerRecoveryCompletion.cs'
$reconnect = Join-Path $session 'EtgMultiplayerReconnect.cs'
$a = [W15CompletionAudit]::new()
foreach ($file in Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs') {
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected linked source: $($file.Name)" }
    $a.Scan([IO.File]::ReadAllText($file.FullName), $file.FullName -eq $completion)
}
if ($a.Fields -ne 1 -or $a.Facades -ne 1 -or $a.CoreWrites -ne 2 -or $a.ExternalWrites -or $a.Escapes) {
    throw "ownership failed: fields=$($a.Fields) facades=$($a.Facades) writes=$($a.CoreWrites)/$($a.ExternalWrites) escapes=$($a.Escapes)"
}
$negative = [W15CompletionAudit]::new()
$negative.Scan('class Other { void Bad() { this.clientRecoveryCompletionActive = true; Leak(ref clientRecoveryCompletionActive, out this.clientRecoveryCompletionActive); } }', $false)
if ($negative.ExternalWrites -ne 1 -or $negative.Escapes -ne 2) { throw 'missed a negative control' }

# Use the actual gate, getter, matcher and complete try/catch/finally, plus the actual
# reset slice in source order. Only native/game and persistence dependencies are doubles.
$members = [W15CompletionAudit]::Project($completion, $reconnect)
$fixture = @'
using System;
using System.Collections.Generic;
namespace W15CompletionProjection {
public sealed class EtgMultiplayerPlugin {
__PRODUCT__
    struct PeerHandle { public int id; }
    sealed class Health { public bool PreventAllDamage; }
    sealed class PlayerController {
        public int overrides; public Action onOverride;
        public void SetInputOverride(string label) { overrides++; if (onOverride != null) onOverride(); }
    }
    sealed class GameManager {
        public static GameManager Instance; public static bool HasInstance { get { return Instance != null; } }
        public PlayerController PrimaryPlayer;
    }
    static EtgMultiplayerPlugin Instance;
    static readonly Guid Wire = Guid.NewGuid(), RunId = Guid.NewGuid(), Participant = Guid.NewGuid();
    sealed class ClientRecoveryHandshake {
        public int slot = 1, floor = 3; public uint epoch = 7, binding = 11;
        public Guid nonce = Guid.NewGuid(), wire = Wire, run = RunId, participant = Participant;
        public PeerHandle connection = new PeerHandle { id = 1 }; public GameManager manager = new GameManager();
        public PlayerController player = new PlayerController();
        public ClientRecoveryHandshake() { manager.PrimaryPlayer = player; }
    }
    sealed class ClientRecoveryCompletion {
        public bool started, completed, failed; public PlayerController player; public Health health = new Health();
        public ClientRecoveryHandshake handshake;
    }
    sealed class Records : Dictionary<PlayerController,ClientRecoveryCompletion> {
        public Action Notice; public new void Clear() { Notice(); base.Clear(); }
    }
    sealed class Sink { public Action Clear, NoteBaselineInstalled; }
    readonly Records clientRecoveryCompletions = new Records();
    readonly Sink clientJournalRestoreGuard = new Sink(), steamLobby = new Sink();
    ClientRecoveryHandshake clientRecoveryHandshake = new ClientRecoveryHandshake();
    readonly PeerHandle manualPeer = new PeerHandle { id = 1 };
    const int RecoveryHandshakeNonceOffset = 0, RecoveryHandshakeVitalsOffset = 0, ClientRecoveryCompletionCapacity = 8;
    const string RecoveryInput = "recovery";
    bool handshakeCurrent = true, reenter, failApply, failCapture, failHandler;
    int myFloor = 3; uint binding = 11, clientRecoveryCompletedEpoch;
    Action onApply, onPublish, onPersist;
    int matches, nonces;
    string trace = "";
    EtgMultiplayerPlugin() {
        clientRecoveryCompletions.Notice = delegate { Mark("records"); };
        clientJournalRestoreGuard.Clear = delegate { Mark(clientRecoveryCompletions.Count == 0 ? "journal" : "earlyJournal"); };
        steamLobby.NoteBaselineInstalled = delegate { Mark("lobby"); };
    }
    void Mark(string label) { trace += label + (clientRecoveryCompletionActive ? "+" : "-") + " "; }
    bool ClientRecoveryHandshakeCurrent(ClientRecoveryHandshake h) { matches++; return h == clientRecoveryHandshake && handshakeCurrent; }
    Guid ReadParticipantId(byte[] p, int offset) { nonces++; return new Guid(p); }
    bool RecoveryIdentityMatches(bool client, int slot, Guid wire, Guid run, Guid participant, uint epoch, uint expectedBinding) {
        return client && slot == 1 && wire == Wire && run == RunId && participant == Participant && epoch == 7 && binding == expectedBinding;
    }
    static void RequireRecovery(bool b, string message) { if (!b) throw new Exception(message); }
    object ReadVitalsCoreRecord(byte[] p, int off) { return null; }
    ClientRecoveryCompletion CaptureClientRecoveryCompletion(byte[] p) {
        Mark("capture"); if (failCapture) throw new Exception("capture"); return new ClientRecoveryCompletion { player = clientRecoveryHandshake.player, handshake = clientRecoveryHandshake };
    }
    void RequireClientRecoveryCompletion(ClientRecoveryCompletion c) { Mark("validate"); }
    void ApplyClientRecoveryCompletion(ClientRecoveryCompletion c, object vitals) {
        Mark("apply"); if (onApply != null) onApply(); if (reenter) { reenter = false; Ack(); } if (failApply) throw new Exception("apply");
    }
    void ReleaseCompletedClientRecoveryProtection(ClientRecoveryCompletion c) { Mark("release"); }
    void PublishClientRecoveryCompletion(ClientRecoveryCompletion c) {
        Mark("commit"); c.completed = true; clientRecoveryCompletions.Remove(c.player);
        clientRecoveryCompletedEpoch = c.handshake.epoch; clientRecoveryHandshake = null;
        if (onPublish != null) onPublish();
    }
    bool ClientRecoveryPublicationCurrent(ClientRecoveryCompletion c) { Mark("query"); return PublicationCurrentFromProduct(c); }
    void SetRecoveryError(string msg) { Mark("error"); if (failHandler) throw new InvalidOperationException("handler"); }
    void PersistClientRecovery() { Mark("persist"); if (onPersist != null) onPersist(); }
    void LogBoth(string msg) { Mark(msg.StartsWith("Discarded retired") ? "retired" : "log"); }
    void Ack() {
        Instance = this; GameManager.Instance = clientRecoveryHandshake.manager;
        CompleteClientRecoveryHandshake(clientRecoveryHandshake.nonce.ToByteArray(), manualPeer);
    }
    static int assertions;
    static void Check(bool yes, string msg) { assertions++; if (!yes) throw new Exception(msg); }
    void Trace(string expected) { Check(trace == expected, "expected '" + expected + "'; observed '" + trace + "'"); }
    public static int Run() {
        assertions = 0;
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        Check(!a.clientRecoveryCompletionActive && !b.clientRecoveryCompletionActive, "defaults");
        byte[] valid = a.clientRecoveryHandshake.nonce.ToByteArray();
        a.CompleteClientRecoveryHandshake(valid, new PeerHandle { id = 2 });
        Check(a.matches == 0 && !a.clientRecoveryCompletionActive, "wrong source");
        a.handshakeCurrent = false; a.Ack(); a.handshakeCurrent = true;
        Check(a.matches == 1 && a.nonces == 0 && !a.clientRecoveryCompletionActive, "retired handshake");
        a.CompleteClientRecoveryHandshake(Guid.Empty.ToByteArray(), a.manualPeer);
        Check(a.nonces == 1 && !a.clientRecoveryCompletionActive, "wrong nonce"); a.Trace("");
        Check(a.clientRecoveryCompletionGate.TryBegin(a, valid, a.manualPeer) && !b.clientRecoveryCompletionActive, "instance isolation");
        Check(b.clientRecoveryCompletionGate.TryBegin(b, b.clientRecoveryHandshake.nonce.ToByteArray(), b.manualPeer), "independent admission");
        a.clientRecoveryCompletions.Add(a.clientRecoveryHandshake.player,new ClientRecoveryCompletion());
        a.ResetProjected(); a.Trace("records+ journal- ");
        Check(!a.clientRecoveryCompletionActive && b.clientRecoveryCompletionActive, "reset only one owner");
        b.clientRecoveryCompletionGate.Clear(); a.trace = "";
        int initial = a.matches; a.reenter = true; a.Ack();
        a.Trace("capture+ validate+ apply+ release+ commit+ query- lobby- query- persist- query- log- ");
        Check(a.matches == initial + 1 && !a.clientRecoveryCompletionActive, "reentry must skip match; success releases");
        b.failApply = true; b.Ack(); b.Trace("capture+ validate+ apply+ error+ query- ");
        Check(!b.clientRecoveryCompletionActive && b.clientRecoveryCompletions[b.clientRecoveryHandshake.player].failed, "native failure");
        var c = new EtgMultiplayerPlugin(); c.failCapture = true; c.Ack(); c.Trace("capture+ error+ ");
        Check(!c.clientRecoveryCompletionActive, "early capture failure");
        c.trace = ""; c.failHandler = true; bool threw = false;
        try { c.Ack(); } catch (InvalidOperationException e) { threw = e.Message == "handler"; }
        Check(threw && !c.clientRecoveryCompletionActive, "finally even if failure handling throws"); c.Trace("capture+ error+ ");
        var stale = new EtgMultiplayerPlugin(); stale.myFloor++; stale.Ack();
        stale.Trace("capture+ validate+ apply+ release+ commit+ query- ");

        var failed = b.clientRecoveryCompletions[b.clientRecoveryHandshake.player];
        Check(failed.player.overrides == 1 && failed.health.PreventAllDamage, "same ACK restores protection");
        var lost = new EtgMultiplayerPlugin(); lost.failApply = true;
        var lostPlayer = lost.clientRecoveryHandshake.player;
        lost.onApply = delegate { lost.clientRecoveryHandshake = new ClientRecoveryHandshake(); };
        lost.Ack(); lost.Trace("capture+ validate+ apply+ retired+ query- ");
        Check(lostPlayer.overrides == 0 && !lost.clientRecoveryCompletions[lostPlayer].health.PreventAllDamage
            && lost.clientRecoveryHandshake.player.overrides == 0, "retired ACK cannot restore protection");
        var retired = new EtgMultiplayerPlugin(); retired.failApply = true;
        var oldPlayer = retired.clientRecoveryHandshake.player;
        oldPlayer.onOverride = delegate { retired.clientRecoveryHandshake = new ClientRecoveryHandshake(); };
        retired.Ack(); retired.Trace("capture+ validate+ apply+ retired+ query- ");
        Check(oldPlayer.overrides == 1 && !retired.clientRecoveryCompletions[oldPlayer].health.PreventAllDamage
            && retired.clientRecoveryHandshake.player.overrides == 0, "ACK changed during input protection");

        var p = new EtgMultiplayerPlugin();
        p.onPublish = delegate { GameManager.Instance.PrimaryPlayer = new PlayerController(); p.Mark("replace"); };
        p.Ack(); p.Trace("capture+ validate+ apply+ release+ commit+ replace+ query- ");

        foreach (bool changeBinding in new bool[] { true, false }) {
            var lobby = new EtgMultiplayerPlugin();
            lobby.steamLobby.NoteBaselineInstalled += delegate {
                if (changeBinding) { lobby.binding++; lobby.Mark("rebind"); } else { lobby.myFloor++; lobby.Mark("refloor"); }
            };
            lobby.Ack(); lobby.Trace("capture+ validate+ apply+ release+ commit+ query- lobby- "
                + (changeBinding ? "rebind-" : "refloor-") + " query- ");
        }

        var disk = new EtgMultiplayerPlugin();
        disk.onPersist = delegate { disk.clientRecoveryCompletedEpoch++; disk.Mark("retire"); };
        disk.Ack(); disk.Trace("capture+ validate+ apply+ release+ commit+ query- lobby- query- persist- retire- query- ");
        return assertions;
    }
}}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($fixture.Replace('__PRODUCT__', $members))
$count = [W15CompletionProjection.EtgMultiplayerPlugin]::Run()
Write-Output "PASS W15-01: src=$($a.Files) field=1 facade=1 coreWrites=2 externalWrites=0 ref/out=0 mutableEscapes=0 negative=3/3 C#5-runtime=$count/$count"
