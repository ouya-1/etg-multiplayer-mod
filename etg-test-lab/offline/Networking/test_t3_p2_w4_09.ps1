#requires -Version 7.0
# #2674. Only Roslyn parsing, in-memory C# 5 projection and deterministic local stand-ins.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$src = Join-Path $root src
. (Join-Path $root 'tools/test_input_index.ps1')
$files = @(Get-EtgmSourceFile $src)
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W409Audit
{
    static readonly string[] Fields = { "steamLastEnterDetail", "steamError", "steamUnexpectedPeers", "pendingSteamRemovedReturnToMenu" };
    static readonly string[] Views = { "LastEnterDetail", "Error", "UnexpectedPeers", "MenuReturnPending" };
    static readonly string[] Types = { "string", "string", "long", "bool" };
    public static int Commands;
    static SyntaxNode FullAccess(SyntaxNode expr)
    {
        var qualifier = expr.Parent as MemberAccessExpressionSyntax;
        if (qualifier != null && qualifier.Name == expr) expr = qualifier;
        while (expr.Parent is ParenthesizedExpressionSyntax) expr = expr.Parent;
        return expr;
    }
    static bool ReadOnly(PropertyDeclarationSyntax p)
    {
        return p.AccessorList != null && p.AccessorList.Accessors.Count == 1
            && p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration);
    }
    static void CheckAccess(SyntaxNode expr, bool insideOwner)
    {
        var parent = expr.Parent;
        var arg = parent as ArgumentSyntax;
        if ((arg != null && arg.RefKindKeyword.RawKind != 0) || parent is RefExpressionSyntax
            || parent.IsKind(SyntaxKind.AddressOfExpression)) throw new Exception("Alias: " + parent);
        if (insideOwner) return;
        var assign = parent as AssignmentExpressionSyntax;
        if ((assign != null && assign.Left == expr) || parent.IsKind(SyntaxKind.PreIncrementExpression)
            || parent.IsKind(SyntaxKind.PostIncrementExpression) || parent.IsKind(SyntaxKind.PreDecrementExpression)
            || parent.IsKind(SyntaxKind.PostDecrementExpression)) throw new Exception("Write: " + parent);
    }
    public static SyntaxNode Scan(string source, bool coreFile, bool writerFile)
    {
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5));
        foreach (var d in tree.GetDiagnostics())
            if (d.Severity == DiagnosticSeverity.Error) throw new Exception(d.ToString());
        var root = tree.GetRoot();
        var owners = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(c => c.Identifier.ValueText == "SteamRoomDispositionCore").ToArray();
        if (owners.Length != (coreFile ? 1 : 0)) throw new Exception("Owner declaration");
        var owner = coreFile ? owners[0] : null;
        if (owner != null)
        {
            if (owner.Modifiers.ToString() != "internal sealed") throw new Exception("Owner visibility");
            var fields = owner.Members.OfType<FieldDeclarationSyntax>().ToArray();
            if (fields.SelectMany(f => f.Declaration.Variables).Count() != Fields.Length
                || owner.Members.OfType<PropertyDeclarationSyntax>().Count() != Views.Length)
                throw new Exception("Surface: storage or query count");
            for (int i = 0; i < Fields.Length; ++i)
            {
                var field = fields.Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == Fields[i]));
                var view = owner.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == Views[i]);
                if (field.Modifiers.ToString() != "private" || field.Declaration.Type.ToString() != Types[i]
                    || view.Modifiers.ToString() != "internal" || view.Type.ToString() != Types[i] || !ReadOnly(view))
                    throw new Exception("Surface: " + Fields[i]);
            }
            if (owner.Members.Any(m => !(m is FieldDeclarationSyntax || m is PropertyDeclarationSyntax || m is MethodDeclarationSyntax))
                || owner.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Modifiers.ToString() != "internal" || m.ReturnType.ToString() != "void")
                || owner.DescendantTokens().Any(t => t.IsKind(SyntaxKind.RefKeyword) || t.IsKind(SyntaxKind.OutKeyword)))
                throw new Exception("Surface: mutable/ref/static API");
        }
        foreach (var n in root.DescendantNodes())
        {
            var f = n as FieldDeclarationSyntax;
            if (f != null && f.Parent != owner && f.Declaration.Variables.Any(v => Fields.Contains(v.Identifier.ValueText)))
                throw new Exception("Outside field: " + f);
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && Fields.Contains(prop.Identifier.ValueText) && !ReadOnly(prop)) throw new Exception("Setter: " + prop);
            var id = n as IdentifierNameSyntax;
            if (id == null) continue;
            if (Fields.Contains(id.Identifier.ValueText))
                CheckAccess(FullAccess(id), owner != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == owner);
            if (id.Identifier.ValueText != "steamRoomDisposition") continue;
            var access = FullAccess(id);
            var use = access.Parent as MemberAccessExpressionSyntax;
            if (!writerFile || use == null || use.Expression != access) throw new Exception("Owner escape: " + access.Parent);
            if (Views.Contains(use.Name.Identifier.ValueText)) CheckAccess(FullAccess(use), false);
            else if (use.Parent is InvocationExpressionSyntax && ((InvocationExpressionSyntax)use.Parent).Expression == use) Commands++;
            else throw new Exception("Command escape: " + use);
        }
        return root;
    }
}
'@

$owned = 'Networking/EtgMultiplayerSteamBridge.cs','Networking/EtgMultiplayerModReceivePump.cs',
    'Networking/EtgMultiplayerSteamDirectory.cs','Networking/EtgMultiplayerSteamRecovery.cs',
    'Session/EtgMultiplayerIdentity.cs','Session/EtgMultiplayerSession.cs'
$corePath = 'Networking/EtgMultiplayerSteamRoomDispositionCore.cs'
$units = @{}
foreach ($f in $files) {
    $path = [IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    $isCore = $path -ceq $corePath
    $code = [IO.File]::ReadAllText($f.FullName)
    try { $ast = [W409Audit]::Scan($code,$isCore,($path -cin $owned)) }
    catch { throw "$path : $_" }
    if ($isCore) { $coreText = $code; $coreType = $ast.Members[0].Members[0] }
    if ($path -cin $owned) {
        $ownerName = if ($path -ceq 'Networking/EtgMultiplayerSteamRecovery.cs') { 'SteamMembershipRecovery' } else { 'EtgMultiplayerPlugin' }
        $plugin = @($ast.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $ownerName })
        if ($plugin.Count -ne 1) { throw "Expected one $ownerName in $path" }
        $units[$path] = $plugin[0]
    }
}
if (!$coreType -or $units.Count -ne $owned.Count) { throw 'Missing input unit' }
$commands = [W409Audit]::Commands

$bad = [ordered]@{
    'void F(){ p.steamError = "x"; }' = 'Write:'
    'void F(){ steamLastEnterDetail += "x"; }' = 'Write:'
    'void F(){ ++(this.steamUnexpectedPeers); }' = 'Write:'
    'void F(){ p.\u0073teamUnexpectedPeers--; }' = 'Write:'
    'void F(){ M(ref p.pendingSteamRemovedReturnToMenu); }' = 'Alias:'
    'void F(){ M(out steamError); }' = 'Alias:'
    'void F(){ M(ref this.steamRoomDisposition.UnexpectedPeers); }' = 'Alias:'
    'string steamError { get; set; }' = 'Setter:'
    'long steamUnexpectedPeers;' = 'Outside field:'
    'object F(){ return steamRoomDisposition; }' = 'Owner escape:'
}
foreach ($snippet in $bad.Keys) {
    try { $null = [W409Audit]::Scan("class Bad { $snippet }",$false,$true) }
    catch { if ($_.Exception.GetBaseException().Message.StartsWith($bad[$snippet])) { continue }; throw }
    throw "Missed negative: $snippet"
}
$leak = $coreText.Insert($coreType.OpenBraceToken.Span.End, ' internal string[] Leak() { return new string[1]; } ')
try { $null = [W409Audit]::Scan($leak,$true,$false); throw 'Missed mutable return' }
catch { if (!$_.Exception.GetBaseException().Message.StartsWith('Surface:')) { throw } }

function Pick($type,$name) {
    $match = @($type.Members | Where-Object {
        if ($_.Kind() -eq 'FieldDeclaration') { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
        else { $_.Identifier.ValueText -ceq $name }
    })
    if ($match.Count -ne 1) { throw "Expected one member $name" }
    $match[0]
}
function CallSite($method,$command,$statementKind) {
    $match = @($method.DescendantNodes() | Where-Object {
        $_.Kind() -eq 'InvocationExpression' -and $_.Expression.ToString() -ceq "steamRoomDisposition.$command"
    })
    if ($match.Count -ne 1) { throw "$($method.Identifier): expected one $command" }
    $n = $match[0]
    while ($n -and $n.Kind() -ne $statementKind) { $n = $n.Parent }
    if (!$n) { throw "No enclosing $statementKind for $command" }
    $n
}
$bridge = $units[$owned[0]]
$holder = Pick $bridge 'steamRoomDisposition'
$errorGetter = Pick $bridge 'steamError'
$counter = Pick $bridge 'steamUnexpectedPeers'
if ($holder.Modifiers.ToString() -cne 'private readonly' -or $holder.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new SteamRoomDispositionCore()' -or
    $errorGetter.Modifiers.ToString() -cne 'private' -or $counter.Modifiers.ToString() -cne 'public') { throw 'Plugin read facade / per-instance owner' }

$enterMethod = Pick $bridge 'HandleSteamLobbyEnter'
$enter = CallSite $enterMethod 'RecordEnterResult' 'ExpressionStatement'
$stale = @($enterMethod.Body.Statements | Where-Object { $_.Kind() -eq 'IfStatement' -and $_.Condition.ToString() -ceq 'stale' })
$validate = @($enterMethod.DescendantNodes() | Where-Object { $_.Kind() -eq 'InvocationExpression' -and $_.Expression.ToString() -ceq 'ValidateSteamRoomAuthority' })
if ($stale.Count -ne 1 -or $validate.Count -ne 1 -or $stale[0].Span.End -gt $enter.Span.Start -or $enter.Span.End -gt $validate[0].Span.Start) { throw 'Enter result must be after stale exit and before authority/midrun marker' }
$midrun = CallSite (Pick $units[$owned[2]] 'ValidateSteamRoomAuthority') 'MarkMidRunEntry' 'IfStatement'
$inbound = Pick $units[$owned[1]] 'SteamInboundStillAuthorized'
$hello = CallSite (Pick $units[$owned[4]] 'HandleParticipantHello') 'NoteUnexpectedPeer' 'IfStatement'
foreach ($m in 'TickSteamSocketsFlow','OnSteamLobbyChatUpdate','LeaveSteamLobby') {
    $branch = CallSite (Pick $bridge $m) 'DeferMenuReturn' 'IfStatement'
    if ($branch.Condition.ToString() -cne 'GameManager.Instance.IsLoadingLevel') { throw "$m no longer defers on loading" }
}
$reject = CallSite (Pick $units[$owned[5]] 'HandleClientReject') 'DeferMenuReturn' 'IfStatement'
$tick = (Pick $bridge 'TickSteamBridge').Body.Statements[0..1] -join [Environment]::NewLine
$clientStart = (Pick $bridge 'BeginSteamClientSession').Body.Statements[0..1] -join [Environment]::NewLine
$hostStart = (Pick $bridge 'BeginSteamHostSession').Body.Statements[0..1] -join [Environment]::NewLine
$leave = (Pick $bridge 'LeaveSteamLobby').Body.Statements
$sentinel = @($leave | Where-Object { $_.ToString() -ceq 'steamLeaves++;' })
if ($sentinel.Count -ne 1) { throw 'Leave cleanup boundary' }
$leavePrefix = $leave[0..($leave.IndexOf($sentinel[0]))] -join [Environment]::NewLine

# Exercise real production statements/guards. Only the Steam/game side effects are replaced.
$fixture = @"
using System;
$coreText
namespace EtgMultiplayer {
public sealed class DispositionProbe {
    $holder
    $errorGetter
    $counter
    void Enter(EnterResult result, bool ioFailure, int members) { $enter }
    void MidRun(bool recovering, string phase, bool midRunAllowed, int memberCap, int effectiveCount) { $midrun }
    $inbound
    void Hello(PeerHandle endpoint, Guid identity, int assignedSlot) { $hello accepted++; }
    void Reject(bool loadingLevel, bool inDungeon) { $reject }
    void TickReturn() { $tick }
    void BeginClient() { $clientStart }
    bool BeginHost() { $hostStart return false; }
    void LeavePrefix() { $leavePrefix }
"@ + @'

    struct EnterResult { public uint m_EChatRoomEnterResponse; public bool m_bLocked; }
    struct PeerHandle { public bool steam, admitted; }
    bool IsSteamPeerHandle(PeerHandle peer) { return peer.steam; }
    bool SteamPeerPacketAuthorized(PeerHandle peer, byte[] data, int offset, int count) { return peer.admitted; }
    bool BindSteamParticipant(PeerHandle peer, Guid identity, int slot) { return peer.admitted; }
    const int MsgReject = 1, RejectReasonContentManifest = 7;
    static class Vector3 { public const int zero = 0; }
    int BuildPacket(int type, int slot, int position, int reason) { return reason; }
    void SendTo(int packet, PeerHandle peer) { countAtRejection = steamUnexpectedPeers; }
    void LogBoth(string text) {}
    long pumpUnattributed, countAtRejection, steamLeaves;
    int accepted;

    sealed class GameManager {
        internal static GameManager Instance; internal static bool HasInstance;
        internal bool IsFoyer, IsPaused, IsLoadingLevel;
        internal string calls = ""; internal Action onLoad;
        internal void ForceUnpause() { calls += "unpause;"; IsPaused = false; }
        internal void LoadMainMenu() { calls += "menu;"; onLoad(); }
    }
    bool sessionStarted, reopenNetworkMenuAfterLeave, transportReady, hosting, UsesSteamTransport;
    bool UseSteamTransport() { return transportReady; }
    void SetSteamEvent(string value) {}
    object steamLobby;
    struct CSteamID { public ulong m_SteamID; }
    CSteamID steamLobbyId;
    bool SteamIsHostSide() { return true; }
    static class SteamLobbyMetadata { public const string PingLocationKey = "ping"; }
    static class SteamMatchmaking {
        internal static void SetLobbyJoinable(CSteamID lobby, bool open) { throw new Exception("joinable"); }
        internal static void DeleteLobbyData(CSteamID lobby, string key) { throw new Exception("metadata"); }
        internal static Action onLeave;
        internal static void LeaveLobby(CSteamID lobby) { onLeave(); }
    }
    string cancelSaw, bindingsSaw, closeSaw;
    void CancelSteamMembershipRecovery() { cancelSaw = steamError; }
    void ClearSteamParticipantBindings() { bindingsSaw = steamError; }
    void CloseSteamTransportSessions() { closeSaw = steamError; throw new Exception("close"); }

    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
    bool Fresh() { return steamRoomDisposition.LastEnterDetail == "none" && steamError == ""
        && steamUnexpectedPeers == 0 && !steamRoomDisposition.MenuReturnPending; }

    public static int Run() {
        checks = 0;
        var a = new DispositionProbe(); var b = new DispositionProbe();
        var s = a.steamRoomDisposition;
        Check(a.Fresh() && b.Fresh() && s != b.steamRoomDisposition, "defaults / distinct owners");

        a.Enter(new EnterResult { m_EChatRoomEnterResponse = 8, m_bLocked = true }, true, 0);
        Check(s.LastEnterDetail == "response=8 locked=1 io=1 members=0", "failed enter detail");
        a.Enter(new EnterResult { m_EChatRoomEnterResponse = 1 }, false, 3);
        const string detail = "response=1 locked=0 io=0 members=3";
        Check(s.LastEnterDetail == detail, "replace with current result");
        a.MidRun(true,"in_run",true,4,3);
        a.MidRun(false,"lobby",true,4,3);
        a.MidRun(false,"in_run",false,4,3);
        a.MidRun(false,"in_run",true,0,-1);
        a.MidRun(false,"in_run",true,4,4);
        Check(s.LastEnterDetail == detail, "no mark on recovery / lobby / closed / no capacity / full");
        a.MidRun(false,"in_run",true,4,3);
        const string marked = detail + " midrun=1";
        Check(s.LastEnterDetail == marked, "midrun appends to recorded detail");

        var local = new PeerHandle();
        var allowed = new PeerHandle { steam=true, admitted=true };
        var refused = new PeerHandle { steam=true };
        Check(a.SteamInboundStillAuthorized(local,null,0,0) && a.SteamInboundStillAuthorized(allowed,null,0,0)
            && a.steamUnexpectedPeers == 0, "unrelated/authorized receive");
        Check(!a.SteamInboundStillAuthorized(refused,null,0,0) && !a.SteamInboundStillAuthorized(refused,null,0,0)
            && a.steamUnexpectedPeers == 2 && a.pumpUnattributed == 2, "count each rejected receive");
        a.Hello(local,Guid.Empty,1); a.Hello(allowed,Guid.Empty,1); a.Hello(refused,Guid.Empty,1);
        Check(a.accepted == 2 && a.countAtRejection == 3 && a.steamUnexpectedPeers == 3, "count rejected hello before refusal");
        Check(b.Fresh(), "other plugin unaffected");

        a.Reject(true,false);
        s.RecordError("queued");
        Check(s.MenuReturnPending && a.steamError == "queued", "defer during load; report readable");
        a.LeavePrefix();
        Check(a.cancelSaw == "queued" && a.steamError == "" && a.bindingsSaw == null && a.steamLeaves == 0,
            "leave clears error after cancel, before null-lobby return");
        Check(s.MenuReturnPending && s.LastEnterDetail == marked && a.steamUnexpectedPeers == 3, "leave preserves disposition");
        s.RecordError("previous");
        a.steamLobby = new object(); a.steamLobbyId.m_SteamID = 10;
        SteamMatchmaking.onLeave = delegate { Check(a.steamError == "close", "cleanup error visible before leave"); throw new Exception("leave"); };
        a.LeavePrefix();
        Check(a.cancelSaw == "previous" && a.bindingsSaw == "" && a.closeSaw == "joinable" && a.steamLeaves == 1
            && a.steamError == "leave", "leave stage order and last exception wins");
        Check(s.MenuReturnPending && s.LastEnterDetail == marked && a.steamUnexpectedPeers == 3, "cleanup is not a full reset");

        GameManager.HasInstance = false; GameManager.Instance = null;
        a.TickReturn(); Check(s.MenuReturnPending, "no manager yet");
        GameManager.HasInstance = true; a.TickReturn(); Check(s.MenuReturnPending, "manager not bound");
        var gm = GameManager.Instance = new GameManager { IsLoadingLevel=true, IsPaused=true };
        gm.onLoad = delegate { Check(!s.MenuReturnPending && !gm.IsPaused && !a.reopenNetworkMenuAfterLeave, "clear before unpause/load/reopen"); };
        a.TickReturn(); Check(s.MenuReturnPending && gm.calls == "", "still loading");
        gm.IsLoadingLevel = false; a.TickReturn(); a.TickReturn();
        Check(!s.MenuReturnPending && a.reopenNetworkMenuAfterLeave && gm.calls == "unpause;menu;", "single return");
        s.DeferMenuReturn(); gm.IsFoyer = true; gm.calls = ""; a.reopenNetworkMenuAfterLeave = false;
        a.TickReturn(); Check(!s.MenuReturnPending && !a.reopenNetworkMenuAfterLeave && gm.calls == "", "foyer consumes without load");
        s.DeferMenuReturn(); a.sessionStarted = true; gm.IsFoyer = false;
        a.TickReturn(); Check(!s.MenuReturnPending && gm.calls == "", "running session cancels stale return");
        a.sessionStarted = false; s.DeferMenuReturn(); a.transportReady = false; a.BeginClient();
        Check(!s.MenuReturnPending && a.steamError == "Steam transport unavailable.", "client cancels even on rejected start");
        s.DeferMenuReturn(); a.hosting = a.UsesSteamTransport = true;
        Check(a.BeginHost() && !s.MenuReturnPending && a.steamError == "Steam transport unavailable.", "host cancels before existing-host fast path");
        Check(s.LastEnterDetail == marked && a.steamUnexpectedPeers == 3 && b.Fresh(), "session changes preserve diagnostics");
        a.Enter(new EnterResult { m_EChatRoomEnterResponse = 2 }, false, 1);
        Check(s.LastEnterDetail == "response=2 locked=0 io=0 members=1", "next enter replaces old midrun marker");
        b.steamRoomDisposition.RecordError("other"); b.steamRoomDisposition.DeferMenuReturn();
        Check(a.steamError != b.steamError && !s.MenuReturnPending && b.steamUnexpectedPeers == 0, "isolation in both directions");
        return checks;
    }
}}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $fixture
$count = [EtgMultiplayer.DispositionProbe]::Run()

# A tempting broad leave reset must break a behavioral assertion, not merely compilation.
$body = (Pick $coreType 'ClearError').Body
$mutantCore = $coreText.Insert($body.CloseBraceToken.Span.Start,' pendingSteamRemovedReturnToMenu = false; ')
$mutant = $fixture.Replace($coreText,$mutantCore).Replace('namespace EtgMultiplayer','namespace W409BroadReset')
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $mutant
try { $null = [W409BroadReset.DispositionProbe]::Run(); throw 'Missed broad leave reset' }
catch { if ($_.Exception.GetBaseException().Message -cne 'leave preserves disposition') { throw } }
Write-Output "PASS T3-P2-W4-09 src=$($files.Count) fields=4 commands=$commands externalWrites=0 ref/out=0 mutableEscapes=0 C#5=$count/$count negative=$($bad.Count+2)/$($bad.Count+2)"
