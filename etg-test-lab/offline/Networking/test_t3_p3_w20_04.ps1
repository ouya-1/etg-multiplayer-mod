#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$identity = 'src/Session/EtgMultiplayerIdentity.cs'
$bridge = 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs'
$base = '482c1432bffd7eaccc80d90e00412cb94ef2818b'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$s) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $opts)
    $bad = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
    $t.GetRoot()
}
function Base([string]$path) {
    $v = git --no-lazy-fetch -C $root show ($base + ':' + $path)
    if ($LASTEXITCODE) { throw 'Pinned W20 baseline unavailable.' }
    $v -join [Environment]::NewLine
}
function Read([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Find-Owner($tree,[string]$name) {
    @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })[0]
}
function Tokens($node) { ($node.DescendantTokens() | ForEach-Object Text) -join ' ' }
$d = Parse (Read $identity)
$h = Parse (Read $bridge)
$old = Parse (Base $identity)
$flow = Find-Owner $d 'ParticipantIdentityFlow'
if (!$flow -or $flow.Modifiers.ToString() -cne 'internal sealed' -or (Find-Owner $d 'EtgMultiplayerPlugin')) { throw 'Expected one standalone identity owner.' }
if ((Tokens (Find-Owner $d 'CompatPickupWireMap')) -cne (Tokens (Find-Owner $old 'CompatPickupWireMap'))) { throw 'Compat pickup wire map changed.' }
if ($h.Usings.ToString() -cne (Parse (Base $bridge)).Usings.ToString()) { throw 'Bridge using directives changed.' }
$b = Find-Owner $old 'EtgMultiplayerPlugin'
$hostClass = Find-Owner $h 'EtgMultiplayerPlugin'
# Strict token equivalence on every original control path, including hello rejection,
# stale bindings, slot selection, retry timers, and packet bytes. Only approved
# host accesses and stateless forwarding are normalized; no branch is removed.
foreach ($m in $b.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] }) {
    $n = $m.Identifier.ValueText
    $new = @($flow.Members | Where-Object { $_.Identifier.ValueText -ceq $n })
    $forward = @($hostClass.Members | Where-Object { $_.Identifier.ValueText -ceq $n })
    if ($new.Count -ne 1 -or $forward.Count -ne 1 -or $forward[0].Body.ToString() -notmatch ("ParticipantIdentityFlow\." + $n + "\(")) { throw "Missing method/bridge: $n" }
    $actual = (Tokens $new[0].Body).Replace('( port , ', '( ').Replace('( port )', '( )').Replace('EtgMultiplayerPlugin . ', '')
    $actual = $actual -creplace '\bport \. ',''
    $actual = $actual.Replace('ClearLocalAttempts ( )','localAdrenalineAttempts . Clear ( )').Replace('ResetCheckpoint ( )','checkpointHandoff . ResetParticipantRun ( )')
    $actual = $actual.Replace('ReleaseAttempts ( peer . originBinding ) ;','foreach ( AdrenalineRoomState state in adrenalineRooms . Values ) state . RemoteAttempts . Remove ( peer . originBinding ) ;')
    $expected = Tokens $m.Body
    if ($n -ceq 'HandleParticipantHello') {
        # #3164: the failed Steam binding still records exactly one unexpected peer.
        $guard = '! BindSteamParticipant ( endpoint , identity , assignedSlot ) ) { '
        $legacy = $guard + 'steamRoomDisposition . NoteUnexpectedPeer ( ) ; SendTo ('
        $current = $guard + 'NoteUnexpectedSteamPeer ( ) ; SendTo ('
        if ([regex]::Matches($expected, [regex]::Escape($legacy)).Count -ne 1 -or
            [regex]::Matches($actual, [regex]::Escape($current)).Count -ne 1) {
            throw 'Unexpected Steam rejection counter route.'
        }
        $actual = $actual.Replace($current, $legacy)
    }
    if ($actual -cne $expected) { throw "Changed production logic: $n" }
}
# Exercise actual wire writer and state cores in memory (no game startup).
$bits = @($flow.Members | Where-Object { $_.Identifier.ValueText -ceq 'IdentityWireBits' })[0].ToString()
$hello = Read 'src/Session/EtgMultiplayerRunIdentityHelloStateCore.cs'
$adm = Read 'src/Session/EtgMultiplayerWireSessionAdmissionIdentityCore.cs'
$source = @"
using System;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
internal class EtgMultiplayerPlugin { internal Guid id; internal Guid GameplayRunId(){return id;} }
public class ProbeW2004 {
$bits
public static void Test() {
byte[] b=new byte[]{9,9,9,9,9,9}; IdentityWireBits.Write(b,1,0x44332211u);
if(BitConverter.ToString(b)!="09-11-22-33-44-09")throw new Exception("wire bytes");
RunIdentityHelloStateCore a=new RunIdentityHelloStateCore(), other=new RunIdentityHelloStateCore();
if(a.TryBeginHello(false,50f)||!a.TryBeginHello(true,0f)||a.TryBeginHello(true,.1f)||!other.TryBeginHello(true,0f))throw new Exception("hello independent timers");
a.DeferForMissingFingerprint(); if(a.TryBeginHello(true,.1f)||!a.TryBeginHello(true,.2f))throw new Exception("fingerprint delay");
EtgMultiplayerPlugin host=new EtgMultiplayerPlugin();host.id=Guid.NewGuid();a.BindGameplayRun(host);
if(a.RunId!=host.id||other.RunId!=Guid.Empty)throw new Exception("run binding");a.LeaveRun();if(a.RunId!=Guid.Empty)throw new Exception("run reset");
WireSessionAdmissionIdentityCore.State st=new WireSessionAdmissionIdentityCore.State();
Guid first=Guid.NewGuid(),second=Guid.NewGuid();st.BeginHost(first);
if(WireSessionAdmissionIdentityCore.CanAcceptClient(st.WireSessionId,first)||WireSessionAdmissionIdentityCore.CanAcceptClient(first,Guid.Empty)||!WireSessionAdmissionIdentityCore.CanAcceptClient(first,second))throw new Exception("admission");
st.AcceptClient(second);if(st.WireSessionId!=second)throw new Exception("rollover");st.Leave();if(st.WireSessionId!=Guid.Empty)throw new Exception("wire reset");
}}}
"@
$source += ($hello -replace 'using System;','') + ($adm -replace 'using System;','')
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
[EtgMultiplayer.ProbeW2004]::Test()
Write-Output 'W20-04 identity extraction, preserved method bodies, wire bytes, independent hello timers and binding reset: PASS'
