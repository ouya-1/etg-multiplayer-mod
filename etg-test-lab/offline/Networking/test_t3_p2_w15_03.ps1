$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).ProviderPath
$src = Join-Path $root 'src'
$pump = Join-Path $src 'Networking/EtgMultiplayerModReceivePump.cs'
$hostPath = Join-Path $src 'Networking/EtgMultiplayerChallengeRoomTransport.cs'
$session = Join-Path $src 'Session/EtgMultiplayerSession.cs'
$profiler = Join-Path $src 'Diagnostics/EtgMultiplayerProfiler.cs'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$c5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$code) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $c5).GetRoot()
}
function Audit([string]$code, [bool]$canOwn) {
    # A file without the spelling or a Unicode identifier escape cannot contain this field.
    if ($code -cnotmatch 'pendingDatagramQueueDelay|\\[uU]') { return }
    # Include normally inactive preprocessor arms in the identifier audit.
    $syntax = Tree ([regex]::Replace($code, '(?m)^[ \t]*#[ \t]*(?:if|elif|else|endif)\b[^\r\n]*', ''))
    foreach ($token in $syntax.DescendantTokens()) {
        if ($token.ValueText -cne 'pendingDatagramQueueDelay') { continue }
        $n = $token.Parent
        while ($n -and $n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) {
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $n.RefKindKeyword.RawKind -ne 0) {
                throw 'field reference escapes by ref/out/in'
            }
            $n = $n.Parent
        }
        if (!$canOwn -or !$n -or $n.Identifier.ValueText -cne 'PendingDatagramDelayCore' -or $n.Parent.Identifier.ValueText -cne 'DatagramReceiveFlow') {
            throw 'external field reference'
        }
        if ($token.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
            $field = $token.Parent.Parent.Parent
            if ($field -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
                $field.Declaration.Type.ToString() -cne 'double' -or $field.Modifiers.ToString() -cne 'private') { throw 'not a private instance double' }
            $script:fields++
        }
    }
}
$fields = 0
$files = 0
foreach ($file in Get-ChildItem -LiteralPath $src -Filter '*.cs' -File -Recurse) {
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "unexpected file link: $file" }
    Audit ([IO.File]::ReadAllText($file.FullName)) ($file.FullName -eq [IO.Path]::GetFullPath($pump))
    $files++
}
if ($fields -ne 1) { throw "expected one owner field, found $fields" }
$negatives = 0
foreach ($operation in @('x.pendingDatagramQueueDelay = 1.0;', 'F(ref x.pendingDatagramQueueDelay);', 'F(out x.pendingDatagramQueueDelay);', 'var v = x.pending\u0044atagramQueueDelay;')) {
    try { Audit ("class Other { void M() { " + $operation + " } }") $false }
    catch {
        if ($_.Exception.Message -notin @('external field reference','field reference escapes by ref/out/in')) { throw }
        $negatives++
    }
}
if ($negatives -ne 4) { throw "missed external access control: $negatives/4" }

function Method($syntax, [string]$name) {
    $nodes = @($syntax.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1) { throw "expected one method $name" }
    $nodes[0]
}
function Slot($method, [string]$pattern) {
    $found = @(
        for ($i = 0; $i -lt $method.Body.Statements.Count; $i++) {
            if ($method.Body.Statements[$i].ToString() -cmatch $pattern) { $i }
        }
    )
    if ($found.Count -ne 1) { throw "$($method.Identifier): ambiguous/missing $pattern" }
    $found[0]
}
$p = Tree ([IO.File]::ReadAllText($pump))
$adapter = Tree ([IO.File]::ReadAllText($hostPath))
$s = Tree ([IO.File]::ReadAllText($session))
$prof = Tree ([IO.File]::ReadAllText($profiler))
$core = @($p.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PendingDatagramDelayCore' })
if ($core.Count -ne 1) { throw 'missing core' }
$core = $core[0].ToString()
$fieldDecls = @((@($p.DescendantNodes()) + @($adapter.DescendantNodes())) | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Declaration.Variables[0].Identifier.ValueText -cin @('pendingDatagramDelay','currentDatagramQueueDelay')
})
if ($fieldDecls.Count -ne 2) { throw 'wrong owner fields' }
$owner = ($fieldDecls | ForEach-Object ToString) -join [Environment]::NewLine
$im = Method $p 'HandleImmediateDatagram'
$di = Slot $im '^pendingDatagramDelay\.RecordImmediate\('
if ($di -ge (Slot $im '^p\.HandlePacket\(')) { throw 'immediate measurement after dispatch' }
$immediate = $im.Body.Statements[$di].ToString().Replace('p.ProfileSeconds','ProfileSeconds').Replace('p.Ticks','profileClock.ElapsedTicks')
$d = Method $p 'DrainDeferredDatagram'
$order = @(
    Slot $d '^if \(received\.Owner'
    Slot $d '^if \(!AuthorizeReceivedDatagram'
    Slot $d '^if \(received\.connectionToken'
    Slot $d '^long bufferedStart'
    Slot $d '^pendingDatagramDelay\.RecordDeferred\('
    Slot $d '^p\.HandlePacket\('
)
for ($i=1; $i -lt $order.Count; $i++) { if ($order[$i-1] -ge $order[$i]) { throw 'deferred gate/clock/record/dispatch order' } }
$deferred = (($order[0..4] | ForEach-Object { $d.Body.Statements[$_].ToString() }) -join [Environment]::NewLine).
    Replace('AuthorizeReceivedDatagram(p, received)','AuthorizeReceivedDatagram(received)').
    Replace('p.Sockets','steamSocketsTransport').Replace('p.Ticks','profileClock.ElapsedTicks').Replace('p.ProfileSeconds','ProfileSeconds')
$r = Method $s 'HandlePacketRange'
if ((Slot $r '^pendingDatagramDelay\.BeginPacket\(out currentDatagramQueueDelay\);$') -ne 0) { throw 'must consume before every early return' }
$invalid = Slot $r '^if \(wireData == null'
$range = (0..$invalid | ForEach-Object { $r.Body.Statements[$_].ToString() }) -join [Environment]::NewLine
$seconds = (Method $prof 'ProfileSeconds').ToString()
$arrivalAdapter = (Method $adapter 'SampleArrivalTime').ToString()
if ($arrivalAdapter -notmatch 'return receiveFlow\.SampleArrivalTime\(currentDatagramQueueDelay\);') { throw 'arrival adapter changed' }
$arrival = (Method $p 'SampleArrivalTime').ToString().Replace('(double currentDatagramQueueDelay)','()')

# Only project the reviewed, side-effect-free timing/guard statements. All inputs are in memory.
$projection = @"
using System;
using System.Collections.Generic;
using System.Diagnostics;
public class W15PendingDelaySpec
{
    $core
    $owner
    $seconds
    $arrival
    private static class Time { internal const float unscaledTime = 10.0f; }
    private class Clock { internal long ElapsedTicks; }
    private class Owner { internal bool IsClosed; }
    private class Packet { internal Owner Owner; internal bool Admitted; internal ulong connectionToken; }
    private class Transport { internal bool Current; internal bool IsCurrentReceivedPacket(Packet p) { return Current; } }
    private class Peer { internal bool transportRecoveryPending; }
    private readonly Clock profileClock = new Clock();
    private readonly Dictionary<int,Peer> peers = new Dictionary<int,Peer>();
    private Transport steamSocketsTransport;
    private int invalids, dispatched;
    private bool AuthorizeReceivedDatagram(Packet p) { return p.Admitted; }
    private void ProfileInvalidPacket(int unused) { invalids++; }
    private void Immediate(long receivedTicks) { $immediate }
    private bool Deferred(Packet received, long bufferedReceived) { $deferred return true; }
    private void Range(byte[] wireData, int offset, int count, int from) { $range dispatched++; }
    private static int checks;
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
    public static int Run()
    {
        checks = 0;
        long f = Stopwatch.Frequency;
        var a = new W15PendingDelaySpec();
        var b = new W15PendingDelaySpec();
        byte[] bytes = new byte[8];
        a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 0.0 && a.dispatched == 1, "default");
        a.profileClock.ElapsedTicks = 4*f;
        a.Immediate(f);
        b.Range(bytes,0,8,0);
        Check(b.currentDatagramQueueDelay == 0.0, "second instance starts empty");
        b.profileClock.ElapsedTicks = 5*f;
        b.Immediate(f);
        a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 3.0 && a.SampleArrivalTime() == 7.0f, "immediate seconds and sampling");
        b.Range(bytes,0,8,0);
        Check(b.currentDatagramQueueDelay == 4.0, "independent pending sample");
        a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 0.0, "direct call does not inherit");
        a.Immediate(8*f); a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 0.0, "immediate negative clamped");
        var packet = new Packet { Owner = new Owner { IsClosed = true }, Admitted = true, connectionToken = 42 };
        a.steamSocketsTransport = new Transport { Current = true };
        a.Immediate(3*f);
        Check(!a.Deferred(packet,0), "closed owner");
        packet.Owner.IsClosed = false; packet.Admitted = false;
        Check(!a.Deferred(packet,0), "authorization revoked");
        packet.Admitted = true; a.steamSocketsTransport = null;
        Check(!a.Deferred(packet,0), "token without transport");
        a.steamSocketsTransport = new Transport { Current = false };
        Check(!a.Deferred(packet,0), "stale connection token");
        a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 1.0, "rejected packets never overwrote pending");
        a.steamSocketsTransport.Current = true;
        Check(a.Deferred(packet,f), "reauthorized current token");
        a.peers.Add(1, new Peer { transportRecoveryPending = true });
        int before = a.dispatched;
        a.Range(bytes,0,8,1);
        Check(a.currentDatagramQueueDelay == 3.0 && a.dispatched == before, "consume before recovery return");
        a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 0.0, "recovery return cleared pending");
        packet.connectionToken = 0; packet.Owner = null; a.steamSocketsTransport = null;
        Check(a.Deferred(packet,6*f), "token zero does not require transport");
        a.Range(null,0,0,0);
        Check(a.currentDatagramQueueDelay == -2.0 && a.invalids == 1, "deferred raw delta and invalid early return");
        a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 0.0, "invalid return cleared pending");
        a.Immediate(4*f); a.Range(bytes,0,8,0);
        Check(a.currentDatagramQueueDelay == 0.0, "equal clock stamps");
        return checks;
    }
}
"@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5'
$checks = [W15PendingDelaySpec]::Run()
Write-Output "PASS W15-03 files=$files privateFields=$fields externalAccess=0 refOut=0 mutableEscapes=0 negatives=$negatives/4 CSharp5=$checks/$checks (in-memory)"
