#requires -Version 7.0
# #2644: production owner + resend loop, fan-out, budget and reset sequence. No game or disk emit.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$files = @(Get-EtgmSourceFile (Join-Path $root 'src'))
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
$refs = $libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class TraceAudit
{
    static bool Target(string name)
    {
        return name == "activeItemResendCursor" || name == "activeItemUseLastReplay"
            || name == "activeItemUseLastUnknown" || name == "activeItemUseLastReject";
    }

    public static SyntaxNode Scan(string source, bool coreFile)
    {
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5));
        var root = tree.GetRoot();
        foreach (var d in tree.GetDiagnostics())
            if (d.Severity == DiagnosticSeverity.Error) throw new Exception(d.ToString());
        var core = coreFile ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(t => t.Identifier.ValueText == "ActiveItemResendTraceCore") : null;
        foreach (var n in root.DescendantNodes())
        {
            var field = n as FieldDeclarationSyntax;
            if (field != null && field.Declaration.Variables.Any(v => Target(v.Identifier.ValueText))
                && (field.Parent != core || field.Modifiers.ToString() != "private"))
                throw new Exception("Bad storage: " + field);
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && Target(prop.Identifier.ValueText) &&
                (prop.AccessorList == null || prop.AccessorList.Accessors.Count != 1 ||
                 !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)))
                throw new Exception("Writable view: " + prop);
            var id = n as IdentifierNameSyntax;
            if (id == null || !Target(id.Identifier.ValueText)) continue;
            SyntaxNode access = id;
            var member = id.Parent as MemberAccessExpressionSyntax;
            if (member != null && member.Name == id) access = member;
            while (access.Parent is ParenthesizedExpressionSyntax) access = access.Parent;
            var parent = access.Parent;
            var arg = parent as ArgumentSyntax;
            if ((arg != null && arg.RefKindKeyword.RawKind != 0) || parent.IsKind(SyntaxKind.AddressOfExpression))
                throw new Exception("Alias: " + parent);
            if (core != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == core) continue;
            var assign = parent as AssignmentExpressionSyntax;
            if ((assign != null && assign.Left == access) || parent.IsKind(SyntaxKind.PreIncrementExpression)
                || parent.IsKind(SyntaxKind.PreDecrementExpression) || parent.IsKind(SyntaxKind.PostIncrementExpression)
                || parent.IsKind(SyntaxKind.PostDecrementExpression)) throw new Exception("Writer: " + parent);
        }
        return root;
    }
}
'@
$units = @{}
foreach ($file in $files) {
    $owner = $file.Name -ceq 'EtgMultiplayerActiveItemResendTraceCore.cs'
    try { $tree = [TraceAudit]::Scan([IO.File]::ReadAllText($file.FullName), $owner) }
    catch { throw "$file : $_" }
    if ($owner -or $file.Name -cin 'EtgMultiplayerActiveEffectAuthority.cs','EtgMultiplayerActiveEffects.cs','EtgMultiplayerActiveEffectsState.cs','EtgMultiplayerActiveUseLedgerCore.cs','EtgMultiplayerItemSustainedTxns.cs') {
        $name = switch ($file.Name) {
            'EtgMultiplayerActiveEffectAuthority.cs' { 'ActiveItemAuthorityFlow' }
            'EtgMultiplayerActiveItemResendTraceCore.cs' { 'ActiveItemResendTraceCore' }
            'EtgMultiplayerActiveEffectsState.cs' { 'EtgMultiplayerActiveEffectsState' }
            'EtgMultiplayerActiveUseLedgerCore.cs' { 'ActiveUseLedgerCore' }
            default { 'EtgMultiplayerPlugin' }
        }
        $unit = @($tree.Members.Members | Where-Object {$_.Identifier.ValueText -ceq $name})
        if ($unit.Count -ne 1) { throw "Expected one $name in $file" }
        $units[$file.Name] = $unit[0]
    }
}
$bad = 's.activeItemUseLastReject = "x"', 's.activeItemUseLastReplay += "x"', '++(s.activeItemResendCursor)',
    'activeItemResendCursor--', 'F(ref s.activeItemUseLastUnknown)', 'F(out activeItemUseLastReject)',
    's.\u0061ctiveItemResendCursor = 1'
foreach ($mutation in $bad) {
    try { $null = [TraceAudit]::Scan("class Probe { void M() { $mutation; } }", $false) }
    catch { if ($_.Exception.GetBaseException().Message -cmatch '^(Alias|Writer):') { continue }; throw }
    throw "Missed mutation: $mutation"
}

$core = $units['EtgMultiplayerActiveItemResendTraceCore.cs']
$state = $units['EtgMultiplayerActiveEffectsState.cs']
$authority = $units['EtgMultiplayerActiveEffectAuthority.cs']
$effects = $units['EtgMultiplayerActiveEffects.cs']
$hostPart = $units['EtgMultiplayerItemSustainedTxns.cs']
$ledger = $units['EtgMultiplayerActiveUseLedgerCore.cs']
function Member($type, $name) {
    $match = @($type.Members | Where-Object {
        if ($_.Kind() -eq 'FieldDeclaration') { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
        else { $_.Identifier.ValueText -ceq $name }
    })
    if ($match.Count -ne 1) { throw "Expected one $name" }
    $match[0]
}
function Fields($type) {
    $type.Members | Where-Object { $_.Kind() -eq 'FieldDeclaration' } | ForEach-Object { $_.Declaration.Variables }
}
$targets = 'activeItemResendCursor','activeItemUseLastReplay','activeItemUseLastUnknown','activeItemUseLastReject'
if ($core.Modifiers.ToString() -cne 'internal sealed' -or @(Fields $core).Count -ne 4) { throw 'Owner shape' }
foreach ($name in $targets) {
    $field = Member $core $name
    $view = Member $state $name
    if ($field.Kind() -ne 'FieldDeclaration' -or $field.Modifiers.ToString() -cne 'private' -or
        $view.Kind() -ne 'PropertyDeclaration' -or $view.AccessorList.Accessors.Count -ne 1) { throw "Storage: $name" }
}
foreach ($m in $core.Members) {
    if ($m.Modifiers.Text -ccontains 'static') { throw "Shared state: $m" }
    switch ($m.Kind().ToString()) {
        'FieldDeclaration' { if ($m.Declaration.Type.ToString() -cnotin 'int','string') { throw "Field: $m" } }
        'PropertyDeclaration' {
            if ($m.Type.ToString() -cnotin 'int','string' -or $m.AccessorList.Accessors.Count -ne 1 -or
                $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "View: $m" }
        }
        'MethodDeclaration' { if ($m.ReturnType.ToString() -cnotin 'int','void') { throw "Return: $m" } }
        default { throw "Unexpected surface: $m" }
    }
}
$holder = Member $state 'activeItemResendTrace'
if ($holder.Modifiers.ToString() -cne 'internal readonly' -or
    $holder.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new ActiveItemResendTraceCore()') { throw 'State owner' }
# Project real statements, not a reimplementation of the reset or of the resend loop.
$clear = (Member $effects 'ClearActiveItemState').Body.Statements
$steps = @($clear | ForEach-Object { $_.ToString() } | Where-Object {
    $_ -cmatch '^activeEffectsState\.(activeItem(ResendTrace|ResendScratch|Answers|AnswerGeneration|NextAllowed)\b|activeUseLedger\.(ResetRetries|ClearFairies|ClearUse|ClearAcceptance)\b)'
})
$expected = 'activeItemResendTrace.ResetCursor();','activeUseLedger.ResetRetries();','activeUseLedger.ClearFairies();','activeItemResendScratch.Clear();',
    'activeItemAnswers.Clear();','activeItemAnswerGeneration++;','activeItemResendTrace.ClearReplayAndUnknown();','activeItemNextAllowed.Clear();',
    'activeUseLedger.ClearUse();','activeItemResendTrace.ClearReject();','activeUseLedger.ClearAcceptance();'
if (($steps -join '|') -cne (($expected | ForEach-Object { "activeEffectsState.$_" }) -join '|')) { throw "Reset order: $steps" }
if (((Member $core 'ClearReplayAndUnknown').Body.Statements.ToString() -replace '\s','') -cne
    'activeItemUseLastReplay="none";activeItemUseLastUnknown="none";') { throw 'Replay/unknown order' }
$ledgerMembers = ('activeItemRetryCursor','activeItemFairyGrants','activeItemUseLast','activeItemUseLastAccepted',
    'RetryCursor','FairyGrants','UseLast','UseLastAccepted','DeferRetry','ResetRetries','GrantFairy','ClearFairies',
    'RecordUse','RecordAcceptance','ClearUse','ClearAcceptance' | ForEach-Object { (Member $ledger $_).ToString() }) -join [Environment]::NewLine
$hostMembers = ('ActiveItemAnswer','AuthorityState','AuthorityPeers','AuthorityPeerView','AuthorityVerboseLogs',
    'AuthorityLogBoth','AuthorityTrySendWorldPacketToPeer','ResendUnconfirmedActiveItemAnswers','SendActiveItemAnswerToConsumers' |
    ForEach-Object { (Member $hostPart $_).ToString() }) -join [Environment]::NewLine
$storage = ($targets + @('activeUseLedger','activeItemResendTrace','activeItemRetryCursor','activeItemResendsLeft','activeItemResendScratch',
    'activeItemAnswers','activeItemAnswerGeneration','activeItemNextAllowed','activeItemFairyGrants','activeItemUseLast',
    'activeItemUseLastAccepted','activeItemAnswerResends','activeItemAnswerStaleIdentity','activeItemAnswerWouldBlock',
    'activeItemUseUnprovenReplay','activeItemUseIndeterminate','activeItemUseDuplicates') |
    ForEach-Object { (Member $state $_).ToString() }) -join [Environment]::NewLine
$constants = ('ActiveItemResendQuota','ActiveItemAnswerResendInterval','ActiveItemAnswerCapacityPerSlot','ActiveItemUseDatagramSize' |
    ForEach-Object { (Member $effects $_).ToString() }) -join [Environment]::NewLine
function Command($method, $command) {
    $sites = @((Member $authority $method).DescendantNodes() | Where-Object {
        $_.Kind() -eq 'ExpressionStatement' -and $_.ToString().StartsWith("host.AuthorityState.activeItemResendTrace.$command(")
    })
    if ($sites.Count -ne 1) { throw "Command site: $command" }
    $sites[0].ToString()
}
$projection = @"
using System;
using System.Collections.Generic;
using PeerHandle = System.Int32;
$([IO.File]::ReadAllText((Join-Path $root 'src/Networking/ActiveItemWire.cs')))
namespace EtgMultiplayer {
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using ActiveItemAnswer = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemAnswer;
using V = EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;
internal enum SendResult { Sent, BufferConsumed, WouldBlock }
$core
internal sealed class ActiveUseLedgerCore { $ledgerMembers }
internal sealed class EtgMultiplayerActiveEffectsState {
    $storage
}
internal static class ActiveItemAuthorityFlow {
    $((Member $authority 'ResendUnconfirmedActiveItemAnswers').ToString())
    $((Member $authority 'SendActiveItemAnswerToConsumers').ToString())
}
public class EtgMultiplayerPlugin {
    $constants
    internal static class AuthorityValues { $((Member (Member $hostPart 'AuthorityValues') 'ActiveItemAnswerResendInterval').ToString()) }
    $hostMembers

    // Only the clock, peers, transport and native types are stand-ins.
    internal class PlayerItem {}
    internal struct Vector2 {}
    static class Time { public static int frameCount; public static float unscaledTime; }
    internal class Peer { public int assignedSlot; public Guid incarnationId; }
    readonly Dictionary<int,Peer> peers = new Dictionary<int,Peer>();
    readonly EtgMultiplayerActiveEffectsState activeEffectsState = new EtgMultiplayerActiveEffectsState();
    readonly List<int> sent = new List<int>();
    bool verboseLogs, refuse;
    string log;
    void LogBoth(string s) { log = s; }
    SendResult TrySendWorldPacketToPeer(byte[] packet, int peer) {
        sent.Add(10 * packet[0] + peer);
        return refuse ? SendResult.WouldBlock : SendResult.Sent;
    }
    static int checks;
    static void Check(bool ok, string message) {
        if (!ok) throw new Exception(message);
        checks++;
    }
    static void Empty(EtgMultiplayerActiveEffectsState s) {
        Check(s.activeItemResendCursor == 0 && s.activeItemRetryCursor == 0 && s.activeItemUseLastReplay == "none"
            && s.activeItemUseLastUnknown == "none" && s.activeItemUseLastReject == "none", "defaults");
    }
    ActiveItemAnswer Add(int owner, uint ordinal, byte marker) {
        var id = peers[owner].incarnationId;
        var tables = activeEffectsState.activeItemAnswers;
        if (!tables.ContainsKey(id)) tables[id] = new Dictionary<uint,ActiveItemAnswer>();
        var answer = new ActiveItemAnswer { packet = new byte[ActiveItemUseDatagramSize], ownerSlot = owner,
            itemId = 443, profile = 2, result = 1, reason = 0 };
        answer.packet[0] = marker;
        for (int i = 1; i <= 3; i++) answer.consumers.Add(i);
        tables[id].Add(ordinal, answer);
        return answer;
    }
    void Tick(int frame, float now, string order) {
        Time.frameCount = frame;
        Time.unscaledTime = now;
        activeEffectsState.activeItemResendsLeft.BeginFrame();
        sent.Clear();
        ResendUnconfirmedActiveItemAnswers(now);
        Check(string.Join(",", sent) == order, "frame " + frame + " actual order " + string.Join(",", sent));
        Check(activeEffectsState.activeItemResendScratch.Count == 0, "scratch released");
    }
    void Sweep() {
        var s = activeEffectsState;
        for (int i = 1; i <= 3; i++) peers.Add(i, new Peer { assignedSlot = i, incarnationId = Guid.NewGuid() });
        Tick(0, 9, "");
        var a = Add(1,1,1); var b = Add(1,2,2); var c = Add(2,1,3); var d = Add(2,2,4);
        Tick(1, 10, "11,12,13,21,22,23,31,32");
        Check(s.activeItemResendCursor == 2 && c.resumeAtPeer == 2 && c.nextResendAt == 0 &&
            d.nextResendAt == 0 && a.nextResendAt == 11 && b.nextResendAt == 11, "partial fan-out");
        Check(!s.activeItemResendsLeft.HasRoom && s.activeItemAnswerResends == 8, "shared quota");
        Tick(1, 10, "");
        Check(s.activeItemResendCursor == 2 && c.resumeAtPeer == 2, "no same-frame refill");
        Tick(2, 10.25f, "33,41,42,43");
        Check(c.resumeAtPeer == 0 && c.nextResendAt == 11.25f && d.nextResendAt == 11.25f &&
            s.activeItemResendCursor == 2 && s.activeItemAnswerResends == 12, "resume then wrap, only one pass");
        Tick(3, 11, "11,12,13,21,22,23");
        Check(s.activeItemResendCursor == 2 && a.nextResendAt == 12 && c.nextResendAt == 11.25f, "due edge");
        s.activeItemAnswers.Remove(peers[2].incarnationId);
        s.activeItemAnswers[peers[1].incarnationId].Remove(2);
        Tick(4, 12, "11,12,13");
        Check(s.activeItemResendCursor == 1 && a.nextResendAt == 13, "shrink past cursor");
        a.confirmed = true;
        Tick(5, 13, "");
        a.confirmed = false;
        byte[] old = a.packet; a.packet = null;
        Tick(6, 14, "");
        Check(s.activeItemResendCursor == 1 && a.nextResendAt == 13, "confirmed and missing packet skip");
        a.packet = old; refuse = true;
        Tick(7, 15, "11,12,13");
        Check(s.activeItemAnswerWouldBlock == 3 && s.activeItemAnswerResends == 21 && a.nextResendAt == 16,
            "attempts consume budget, only success counts");
        refuse = false;
        Tick(8, 15.5f, "");
        SendActiveItemAnswerToConsumers(a, 1, true, true);
        Check(s.activeItemUseLastReplay == "ordinal=1 slot=1 result=1 reason=0 item=443 profile=2" &&
            log == "Active-item retransmission replayed from the recorded answer: " + s.activeItemUseLastReplay, "replay");
        Check(SendActiveItemAnswerToConsumers(a, 1, true, true).attempts == 0, "duplicate not charged twice");
        a.unknown = true;
        Tick(9, 15.75f, "");
        SendActiveItemAnswerToConsumers(a, 1, true, true);
        Check(s.activeItemUseLastReplay == "indeterminate ordinal=1 slot=1", "indeterminate");
    }
    void Diagnostics() {
        var s = activeEffectsState;
        var host = this;
        Peer connection = peers[2];
        uint ordinal = 17; int itemId = 443; byte profile = 2, reason = 4; string detail = "fixture";
        $(Command 'HandleActiveItemUse' 'RecordConflict')
        Check(s.activeItemUseLastReplay == "conflict ordinal=17 slot=2", "conflict");
        $(Command 'HandleActiveItemUse' 'RecordUnprovenReplay')
        Check(s.activeItemUseLastReplay == "unproven ordinal=17 slot=2", "unproven");
        $(Command 'HandleActiveItemUse' 'RecordDeferredFull')
        Check(s.activeItemUseLastReplay == "deferred-full ordinal=17 slot=2", "deferred");
        $(Command 'ReportActiveItemUnknown' 'RecordUnknown')
        Check(s.activeItemUseLastUnknown == "profile=2 item=443 ordinal=17 slot=2 fixture", "unknown");
        $(Command 'RejectActiveItemUse' 'RecordReject')
        Check(s.activeItemUseLastReject == "profile=2 item=443 ordinal=17 reason=4 [fixture]", "reject");
    }
    void ResetProjection() {
        var s = activeEffectsState;
        for (int i = 0; i < 7; i++) s.activeUseLedger.DeferRetry();
        s.activeUseLedger.GrantFairy(); s.activeItemNextAllowed[1] = 9;
        s.activeUseLedger.RecordUse("last"); s.activeUseLedger.RecordAcceptance("accepted");
        string replay = s.activeItemUseLastReplay, unknown = s.activeItemUseLastUnknown, reject = s.activeItemUseLastReject;
        $($steps[0])
        Check(s.activeItemResendCursor == 0 && s.activeItemRetryCursor == 7 && s.activeItemUseLastReplay == replay,
            "resend before retry");
        $($steps[1..5] -join [Environment]::NewLine)
        Check(s.activeItemRetryCursor == 0 && s.activeItemFairyGrants == 0 && s.activeItemAnswerGeneration == 1 && s.activeItemAnswers.Count == 0 &&
            s.activeItemUseLastReplay == replay && s.activeItemUseLastUnknown == unknown && s.activeItemUseLastReject == reject,
            "generation before trace");
        $($steps[6])
        Check(s.activeItemUseLastReplay == "none" && s.activeItemUseLastUnknown == "none" &&
            s.activeItemUseLastReject == reject && s.activeItemNextAllowed.Count == 1, "trace before rate clear");
        $($steps[7..8] -join [Environment]::NewLine)
        Check(s.activeItemNextAllowed.Count == 0 && s.activeItemUseLast == "none" && s.activeItemUseLastReject == reject,
            "last before reject");
        $($steps[9..10] -join [Environment]::NewLine)
        Check(s.activeItemUseLastAccepted == "none", "acceptance cleared");
        Empty(s);
    }
    public static int Run() {
        var first = new EtgMultiplayerPlugin(); var other = new EtgMultiplayerPlugin();
        var b = other.activeEffectsState;
        Empty(first.activeEffectsState); Empty(b);
        first.Sweep(); first.Diagnostics(); Empty(b);
        b.activeItemResendTrace.AdvancePastAnswer();
        b.activeItemResendTrace.RecordConflict(5,3);
        b.activeItemResendTrace.RecordUnknown(1,1,5,3,"other");
        b.activeItemResendTrace.RecordReject(1,1,5,4,"other");
        first.ResetProjection();
        Check(b.activeItemResendCursor == 1 && b.activeItemUseLastReplay == "conflict ordinal=5 slot=3" &&
            b.activeItemUseLastUnknown == "profile=1 item=1 ordinal=5 slot=3 other" &&
            b.activeItemUseLastReject == "profile=1 item=1 ordinal=5 reason=4 [other]", "reset isolation");
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5','/nowarn:0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W2-03 Roslyn C#5 sources=$($files.Count) stateFields=$(@(Fields $state).Count) private=4 externalWrites=0 ref/out=0 mutableEscapes=0 negatives=$($bad.Count) runtime=$checks; isolation/defaults/reset-order/quota/partial-resume/wrap/order/deadlines/diagnostics"
