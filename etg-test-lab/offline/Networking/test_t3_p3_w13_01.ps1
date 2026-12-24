#requires -Version 7.0
# Offline only: real session transitions and 409, 410 and 411 admission gates. Compile in memory.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$prior = 'f8c5ec0ae7de'
$prior410 = 'd8493faa7c6b4450ca73ed84573b043982699157'
$env:GIT_NO_LAZY_FETCH = '1'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

function Read-Local([string]$path) { [IO.File]::ReadAllText((Join-Path $repo $path)) }
function Namespace-Of([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw "C#5 parse: $($bad[0])" }
    $tree.GetRoot().Members[0]
}
function Member($type, [string]$name) {
    $found = @($type.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($found.Count -ne 1) { throw "Expected one $($type.Identifier).$name; found $($found.Count)" }
    $found[0]
}
function Members($type, [string[]]$names) {
    foreach ($name in $names) { (Member $type $name).ToString() }
}
function Flat($node) { $node.DescendantTokens().Text -join '' }
function Bind-IdentityPort([string]$source) {
    # Map the real method's value-port references onto the original offline fixture boundary.
    $source.Replace('EtgMultiplayerPlugin.ParticipantIdentityPort port, ', '').
        Replace('EtgMultiplayerPlugin.ParticipantIdentityPort port', '').
        Replace('EtgMultiplayerPlugin.Peer', 'Peer').Replace('port.', '').
        Replace('(port)', '()').Replace('(port, ', '(').
        Replace('internal static ', 'private ')
}

# Reuse the unchanged C# assertions and edge stubs as DATA; do not execute the legacy PS1 projectors.
function Literal-Fixture([string]$path, [string]$prefix) {
    $tokens = $null; $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $repo $path), [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "Invalid fixture: $path" }
    $blocks = @($ast.FindAll({ param($n)
        $n -is [System.Management.Automation.Language.StringConstantExpressionAst] -and
        $n.StringConstantType -eq 'SingleQuotedHereString' -and $n.Value.TrimStart().StartsWith($prefix, [StringComparison]::Ordinal)
    }, $true))
    if ($blocks.Count -ne 1) { throw "Expected one literal '$prefix' in $path" }
    $blocks[0].Value
}

$coreFile = 'src/Session/EtgMultiplayerWireSessionAdmissionIdentityCore.cs'
$idFile = 'src/Session/EtgMultiplayerIdentity.cs'
$coreNamespace = Namespace-Of (Read-Local $coreFile)
$core = Member $coreNamespace WireSessionAdmissionIdentityCore
if ($coreNamespace.Name.ToString() -cne 'EtgMultiplayer' -or $coreNamespace.Members.Count -ne 1 -or
    ($core.Modifiers.Text -join ' ') -cne 'internal static') { throw 'Expected standalone namespace core, no plugin partial' }
$id = Member (Namespace-Of (Read-Local 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs')) EtgMultiplayerPlugin
$identityFlow = Member (Namespace-Of (Read-Local $idFile)) ParticipantIdentityFlow
foreach ($n in 'BeginWireSession','EnsureWireSession','AcceptWireSession','BuildSlotAssignment','TickParticipantHello','HandleParticipantHello') {
    $route = Member $id $n
    $call = (Flat $route.Body)
    if (!$call.Contains("EtgMultiplayer.ParticipantIdentityFlow.$n(newParticipantIdentityPort(this)")) { throw "Detached identity route: $n" }
    if ((Flat (Member $identityFlow $n).ParameterList.Parameters[0]) -cne 'EtgMultiplayerPlugin.ParticipantIdentityPortport') { throw "Unexpected identity port: $n" }
}
$field = Member $id wireAdmission
if (($field.Modifiers.Text -join ' ') -cne 'private readonly') { throw 'Admission state must belong to one plugin instance' }
$bridge = Member (Namespace-Of (Read-Local 'src/Session/EtgMultiplayerModSessionFloorBridge.cs')) EtgMultiplayerPlugin
$exitSteps = (Member $bridge ResetLocalSessionState).Body.Statements
$at = @(for ($i = 0; $i -lt $exitSteps.Count; $i++) { if ((Flat $exitSteps[$i]) -ceq 'wireAdmission.Leave();') { $i } })
if ($at.Count -ne 1 -or $at[0]+1 -ge $exitSteps.Count -or (Flat $exitSteps[($at[0]+1)]) -cne 'ResetGoopWireSession();') {
    throw 'Missing ordered leave/reset slice'
}
$lifeCode = @(
    'using System;'
    $coreNamespace.ToString()
    Literal-Fixture 'etg-test-lab/offline/Networking/restored/test_t3_p2_w8_02.ps1' 'namespace EtgMultiplayer {'
    Members $id @('wireAdmission','wireSessionId','contentManifestRejections','protocolMismatchRejects')
    foreach ($n in 'BeginWireSession','EnsureWireSession','AcceptWireSession') { Bind-IdentityPort (Member $identityFlow $n).ToString() }
    "void LeaveSlice(){ $($exitSteps[$at[0]]) $($exitSteps[($at[0]+1)]) }"
@'
    public static int FirstResetAndLeaveFaults(){
        int start=checks;
        var a=new EtgMultiplayerPlugin(); Guid z=Guid.Empty, one=Guid.NewGuid();
        a.Prime(one,23); a.failAt="reset"; bool threw=false;
        try{a.AcceptWireSession(one);}catch(InvalidOperationException){threw=true;}
        Check(threw && a.wireSessionId==z && a.localIncarnationId==one && a.connectionNonce==23,"first reset failure before assignment");
        a.Trace("reset",z);
        a.failAt=null; Check(a.AcceptWireSession(one),"retry after failed first reset");
        a.Trace("reset",z,"origin",one);
        a.wireAdmission.RejectContentManifest(); a.wireAdmission.RejectProtocolMismatch();
        a.failAt="reset"; threw=false; try{a.LeaveSlice();}catch(InvalidOperationException){threw=true;}
        Check(threw && a.wireSessionId==z && a.contentManifestRejections==1 && a.protocolMismatchRejects==1,"failed leave reset keeps totals and cleared wire");
        a.Trace("reset",z);
        return checks-start;
    }
}}
'@
) -join [Environment]::NewLine
$opts = '/langversion:5','/optimize+','/warn:0'
Add-Type -TypeDefinition $lifeCode -CompilerOptions $opts
$life = [EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
$faults = [EtgMultiplayer.EtgMultiplayerPlugin]::FirstResetAndLeaveFaults()

function Gate-Source([string]$path, [int]$revision) {
    if ($revision -ge 410 -and $path -ceq 'src/Gameplay/ItemsAndOther/EtgMultiplayerCompatCatalogHello.cs') {
        $path = 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatCatalogHello.cs'
    }
    if ($revision -lt 415) {
        $commit = if ($revision -eq 409) { $prior } elseif ($revision -eq 410) { $prior410 } elseif ($revision -eq 412) { '6ebf78248' } elseif ($revision -eq 413) { 'c056176f6' } elseif ($revision -eq 414) { 'f938c7ca9' } else { '83d32649029da3411f43ab8a0eb33fefd4ee0f40' }
        $lines = git --no-optional-locks -c protocol.allow=never -C $repo show --no-ext-diff --no-textconv "${commit}:$path"
        if ($LASTEXITCODE) { throw "Missing local C$revision input: $path at $commit" }
        return ($lines -join [Environment]::NewLine)
    }
    Read-Local $path
}
function Gate-Type($path, $name, $revision) { Member (Namespace-Of (Gate-Source $path $revision)) $name }
function Slice([string]$source, [string]$re) {
    $m = [regex]::Matches($source, '(?ms)' + $re)
    if ($m.Count -ne 1) { throw "Expected one gate slice: $re" }
    $m[0].Value
}
$m6 = 'etg-test-lab/offline/Session/test_m6_admission.ps1'
$adapter = Literal-Fixture $m6 'struct PeerHandle {}'
$gateCode = @(
    'using System; using System.Collections.Generic; using System.Runtime.InteropServices;'
    foreach ($rev in 409..415) {
        "namespace M$rev {"
        foreach ($item in 'Networking/EtgMultiplayerTeamEntryWire','Networking/EtgMultiplayerProjectileWire','Gameplay/ItemsAndOther/EtgMultiplayerCompatCatalogHello') {
            $name = $item.Substring($item.LastIndexOf('EtgMultiplayer')+'EtgMultiplayer'.Length)
            (Gate-Type "src/$item.cs" $name $rev).ToString()
        }
        $protocol = Gate-Type 'src/Networking/EtgMultiplayerProtocol.cs' WireProtocol $rev
        $manifest = Gate-Type 'src/Gameplay/Combat/EtgMultiplayerProjectileDescriptor.cs' ContentManifest $rev
        $identity = if ($rev -ge 410) { Gate-Type $idFile ParticipantIdentityFlow $rev } else { Gate-Type $idFile EtgMultiplayerPlugin $rev }
        if ($rev -ge 410) {
            $gateCore = Gate-Type $coreFile WireSessionAdmissionIdentityCore $rev
            $gateAccess = Gate-Type 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs' EtgMultiplayerPlugin $rev
        }
        $session = Gate-Type 'src/Session/EtgMultiplayerSession.cs' EtgMultiplayerPlugin $rev
        $runtime = Gate-Type 'src/Runtime/EtgMultiplayerMod.cs' EtgMultiplayerPlugin $rev
        $dispatchFile = 'src/Networking/EtgMultiplayerPacketSession.cs'
        if ($rev -eq 409) {
            $dispatch = Member (Gate-Type $dispatchFile EtgMultiplayerPlugin $rev) PacketSession
            $slotLabel = 'caseMsgSlotAssign:'
        } else {
            $dispatch = Gate-Type $dispatchFile PacketSession $rev
            $slotLabel = 'casePort.MsgSlotAssign:'
        }
        $slot = @((Member $dispatch TryValidate).DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
                @($_.Labels | ForEach-Object { Flat $_ }) -ccontains $slotLabel
        })
        if ($slot.Count -ne 1 -or !(Flat $slot[0]).Contains('TeamEntryWire.Valid(PacketInput.Exact(data,offset,length),ProtocolRevision)')) { throw "C$rev SlotAssign gate not wired" }
        'static class WireProtocol {'
        Members $protocol @('Revision','CompatibilityRevision')
        if ($rev -ge 410) { Members $protocol @('BasePacketSize') }
        '} static class ContentManifest {'
        Members $manifest @('HelloFingerprintOffset','HelloAttemptOffset','HelloCompatibilityOffset','HelloSize')
        '}'
        if ($rev -ge 410) { $gateCore.ToString() }
        'public class Gate {'
        if ($rev -ge 410) {
            (Member $gateAccess wireAdmission).ToString()
            'public long ProtocolRejects {get{return wireAdmission.ProtocolMismatchRejects;}}'
            'public long ContentRejects {get{return wireAdmission.ContentManifestRejections;}}'
        }
        Members $identity @('MsgHello','HelloRequesterBoundBlankAck','ProtocolRevision','IdentityWireBits')
        if ($rev -ge 410) { Bind-IdentityPort (Member $identity BuildSlotAssignment).ToString() }
        else { (Member $identity BuildSlotAssignment).ToString() }
        Members $runtime @('Magic','PacketSize','MsgSlotAssign','BuildPacket','WritePacketHeader')
        Members $session @('MsgReject','RejectReasonProtocol','RejectReasonContentManifest','HelloBoundVisualPages','BoundSessionLayoutMask','StampSessionOffer','HandleSessionHello','TryAdmitSlotAssignment')
        'void SendHello() { uint content=LocalContentFingerprint();'
        $helloBody = (Member $identity TickParticipantHello).ToString()
        $handleBody = (Member $identity HandleParticipantHello).ToString()
        if ($rev -ge 410) { $helloBody = Bind-IdentityPort $helloBody; $handleBody = Bind-IdentityPort $handleBody }
        Slice $helloBody 'byte\[\] packet = new byte\[ContentManifest.HelloSize.*?SendTo\(packet, manualPeer\);'
        '}'
        Slice $handleBody '^private void HandleParticipantHello\(.*?(?=^            if \(lobbyRemovedIdentities)'
        'passed=true; }'
        if ($rev -ge 411) {
            $meshHost=Gate-Type 'src/Presentation/EtgMultiplayerPlayerMeshes.cs' EtgMultiplayerPlugin $rev
            Members $meshHost @('PlayerMeshIdCursorCore','playerMeshIdCursor')
            $adapter
        }
        else { $adapter }
    }
    Literal-Fixture $m6 'public static class M6Admission {'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $gateCode -CompilerOptions $opts
$compat = [M6Admission]::Run()
# The unchanged M6 vectors cover each revision byte, both cross-version directions, malformed lengths,
# reject reasons and pinning. Additionally check which *actual* per-instance counters those paths touch.
$hostGate = [M415.Gate]::new(); $peerGate = [M415.Gate]::new()
[byte[]]$hello = $peerGate.Hello()
[byte[]]$protocolBad = $hello.Clone(); $protocolBad[6] = $protocolBad[6] -bxor 1
[byte[]]$contentBad = $hello.Clone(); $contentBad[40] = $contentBad[40] -bxor 1
if ($hostGate.Receive([byte[]]::new(6)) -ne 4 -or $hostGate.ProtocolRejects -ne 1 -or $hostGate.ContentRejects -ne 0) { throw 'Outer protocol gate accounting' }
if ($hostGate.Receive($protocolBad) -ne 4 -or $hostGate.ProtocolRejects -ne 2 -or $hostGate.ContentRejects -ne 0) { throw 'Inner protocol gate accounting' }
if ($hostGate.Receive($contentBad) -ne 2 -or $hostGate.ProtocolRejects -ne 2 -or $hostGate.ContentRejects -ne 1) { throw 'Manifest gate accounting' }
if ($hostGate.Receive($hello) -ne 0 -or $hostGate.ProtocolRejects -ne 2 -or $hostGate.ContentRejects -ne 1) { throw 'Successful admission changed rejects' }
if ($peerGate.ProtocolRejects -ne 0 -or $peerGate.ContentRejects -ne 0) { throw 'Shared gate counters' }
"PASS T3-P3-W13-01: lifecycle=$life faultChecks=$faults M6=$compat gateAccounting=5; C409@$prior <-> C410@$prior410 through C414 <-> C415 rejected; same-version Hello/SlotAssign admitted; offline C#5, no game/network."
