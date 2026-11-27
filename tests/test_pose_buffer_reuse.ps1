#requires -Version 7.0
# All compiler inputs and outputs stay in memory. Only the ownership case binds UDP loopback.
param([switch]$Worker, [string]$Revision, [ValidateSet('None','EarlyReceive','EarlySend')][string]$Control = 'None')
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
if (!$Worker) {
    $pwsh = Join-Path $PSHOME 'pwsh.exe'
    $parent = & $pwsh -NoProfile -File $PSCommandPath -Worker -Revision '62e325bfb262acefa10ed495a1cea27c7ea7fad2'
    if ($LASTEXITCODE) { throw 'Parent workload failed' }
    $candidate = & $pwsh -NoProfile -File $PSCommandPath -Worker -Control $Control
    if ($LASTEXITCODE) { throw 'Candidate workload failed' }
    $parent; $candidate
    foreach ($index in 0..2) {
        $before = [long]($parent[-1].Split(' ')[$index]); $after = [long]($candidate[-1].Split(' ')[$index])
        if ($after -ge $before) { throw "No allocation reduction for path $index ($before -> $after)" }
    }; return
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$trees = @{}; $texts = @{}
function Product($file) {
    if (!$texts.ContainsKey($file)) {
        $texts[$file] = if ($Revision) {
            (git -C $project show "${Revision}:src/$file.cs") -join "`n"
            if ($LASTEXITCODE) { throw "Missing $file at $Revision" }
        } else { [IO.File]::ReadAllText((Join-Path $project "src/$file.cs")) }
    }; $texts[$file]
}
function Member($file, $name) {
    if (!$trees.ContainsKey($file)) {
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product $file)).GetRoot()
        $trees[$file] = @($root.DescendantNodes([Func[Microsoft.CodeAnalysis.SyntaxNode,bool]]{param($n) $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -or $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax] -or $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]}))
    }
    $nodes = @($trees[$file].Where({ ($_.Identifier.ValueText -ceq $name -and $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]) -or ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) }))
    if ($nodes.Count -ne 1) { throw "Expected one $file/$name, got $($nodes.Count)" }; $nodes[0]
}
$w='EtgMultiplayerWorld'; $m='EtgMultiplayerMod'; $s='EtgMultiplayerSession'
$pooled = (Product $w).Contains('private void SendLocalPose(')
$pieces = @(
    if ($pooled) { Product 'PoseBufferSlot' }
    foreach ($f in 'EtgMultiplayerTransport','EtgMultiplayerUdpTransport','EtgMultiplayerProjectileWire','EtgMultiplayerRoomFootprintWire','EtgMultiplayerInstantSlowWire') { Product $f }
    'namespace EtgMultiplayer {'
    foreach ($n in 'WireProtocol','WireSessionKey','WireEnvelope','EnvelopeCodec','ShotRecordLayout') { (Member EtgMultiplayerProtocol $n).ToString() }
    'public partial class EtgMultiplayerPlugin {'
    foreach ($n in 'Magic','MsgPlayerState','PacketSize','PlayerStatePacketSize','BuildPlayerStatePacket') { (Member $m $n).ToString() }
    foreach ($n in 'WeaponSecondaryBlockSize','WeaponFooterSize','WeaponFooterOffset','WeaponFooterValid') { (Member EtgMultiplayerWeapons $n).ToString() }
    (Member EtgMultiplayerHollowPresentation DeathPresentationSize).ToString()
    foreach ($n in 'ApplyEnvelopedRemotePose','RelayRemotePose','PeerTimeout') { (Member $s $n).ToString() }
    foreach ($n in 'WorldEnvelopeSize','WrapWorldPacket','WrapWithScope','WrapPosePacket','WrapPoseForOrigin','IsCompleteWorldEnvelope','HandleWorldEnvelope') { (Member $w $n).ToString() }
    $tick = (Member $m TickSend).DescendantNodes()
    if ($pooled) {
        foreach ($n in 'poseReceiveBuffer','poseSendBuffer','SendLocalPose') { (Member $w $n).ToString() }
        $hook = @($tick.Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -eq 'SendLocalPose(inner, poseFloor);' }))
        if ($hook.Count -ne 1) { throw 'Missing pose send hook' }
        "void SendSample(byte[] inner, ushort poseFloor) { $($hook[0]) }"
    } else {
        $wrap = @($tick.Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -eq 'pkt = WrapPosePacket(inner, poseFloor);' }))
        $fanout = @($tick.Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Statement.ToString() -eq 'SendTo(pkt, sendTargets[i]);' }))
        if ($wrap.Count -ne 1 -or $fanout.Count -ne 1) { throw 'Unknown parent pose send path' }
        "void SendSample(byte[] inner, ushort poseFloor) { byte[] pkt; $($wrap[0]) $($fanout[0]) }"
    }
    '} }'
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PoseBufferReuseTests.cs'))
)
$code = ($pieces -replace '(?m)^using [^;\r\n]+;', '') -join "`n"
if ($Control -ne 'None') {
    $site = if ($Control -eq 'EarlyReceive') { 'ApplyRemotePose(inner, remote, source, connection.originBinding);' } else { 'for (int i = 0; i < sendTargets.Count; i++) SendTo(packet, sendTargets[i]);' }
    $early = if ($Control -eq 'EarlyReceive') { 'poseReceiveBuffer.Return(inner);' } else { 'poseSendBuffer.Return(packet);' }
    if ([regex]::Matches($code,[regex]::Escape($site)).Count -ne 1) { throw 'Unknown ownership control site' }
    $code = $code.Replace($site,"$early $site")
}
$defines = if ($pooled) { "#define POOLED`n" } else { '' }
$using = 'using System; using System.Text; using System.Collections.Generic; using System.Diagnostics; using System.Net; using System.Net.Sockets; using System.Runtime.InteropServices; using UnityEngine;'
Add-Type -TypeDefinition ($defines+$using+"`n"+$code) -CompilerOptions '/warn:0','/optimize+'
"POSE_BUFFER revision=$(if ($Revision) { $Revision } else { 'candidate' }) control=$Control output=in-memory"
[EtgMultiplayer.EtgMultiplayerPlugin]::RunPoseBuffers()
