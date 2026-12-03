#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$BaselineRevision = '2fe41037',
    [string]$ProductRoot = (Split-Path -Parent $PSScriptRoot),
    [ValidateRange(1, 120)][int]$TimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath $ProductRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ne $tempRoot) { throw 'Output must be a direct TEMP child.' }
if (Test-Path -LiteralPath $Out) { throw 'Output must be fresh.' }
$ancestor = Get-Item -LiteralPath $tempRoot
while ($ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'TEMP has a reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
Write-Output "MESH1089 output=$Out; retain logs/result/spans, remove generated sources and executables."
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{ issue = 1089; status = 'blocked'; baselineRevision = $BaselineRevision
    candidateHead = $null; baselineCommit = $null; output = $Out; commands = @(); suites = @()
    boundary = 'Actual mesh capture/read/packets/relay/receiver/tick/retirement, owner lease, Hello/Leave/Drop/assignment, envelope handler and ACK104 capture/publication. Unity/resources/transport/identity roster dispatch and unrelated business are explicit scalar stubs. No game/network/pixels.'
    cleanup = 'not-started'; wiring = @() }
$exitCode = 1
function Invoke-Recorded([string]$Name, [string]$Program, [string[]]$Arguments, [string]$OutputFile = '') {
    if (-not $OutputFile) { $OutputFile = Join-Path $Out "$Name.stdout.log" }
    $errorFile = Join-Path $Out "$Name.stderr.log"
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $project
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "$Name did not start." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $commandExit = $process.ExitCode
        [IO.File]::WriteAllText($OutputFile, $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText($errorFile, $stderr.GetAwaiter().GetResult())
    } finally { $process.Dispose() }
    $record = [pscustomobject]@{ name = $Name; program = $Program; arguments = $Arguments
        exitCode = $commandExit; timedOut = $timedOut; stdout = $OutputFile; stderr = $errorFile }
    $result.commands += $record
    if ($timedOut) { throw "$Name timed out; not behavior evidence." }
    return $record
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Read-PluginNodes([string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    return @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    })
}
function Node-Name($Node) {
    if ($Node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { return @($Node.Declaration.Variables.Identifier.ValueText) }
    return $Node.Identifier.ValueText
}
function Select-Members([string]$Text, [string[]]$Names, [string]$File, [Collections.Generic.List[object]]$Spans) {
    $nodes = @(Read-PluginNodes $Text)
    $selected = [Collections.Generic.List[string]]::new()
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($requested in $Names) {
        $name = $requested.TrimStart('?')
        $matches = @($nodes | Where-Object { (Node-Name $_) -ccontains $name })
        if ($matches.Count -eq 0 -and -not $requested.StartsWith('?')) { throw "Missing member $File $name" }
        foreach ($node in $matches) {
            if (-not $seen.Add($node.Span.Start)) { continue }
            $selected.Add($node.ToFullString())
            $span = [ordered]@{ file = $File; member = $name
                line = $node.GetLocation().GetLineSpan().StartLinePosition.Line + 1
                parameters = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { $node.ParameterList.ToString() } else { '' } }
            $Spans.Add($span)
        }
    }
    return $selected -join "`n"
}
function Wrap-Plugin([string]$Text) {
    return "using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$Text`n} }`n"
}
function Read-Wiring([hashtable]$Texts, [string]$Control) {
    $packet = @(Read-PluginNodes $Texts['EtgMultiplayerSession.cs'] | Where-Object { (Node-Name $_) -contains 'HandlePacket' })[0]
    $envelope = @(Read-PluginNodes $Texts['EtgMultiplayerWorld.cs'] | Where-Object { (Node-Name $_) -contains 'HandleWorldEnvelope' })[0]
    $dispatch = @(Read-PluginNodes $Texts['EtgMultiplayerMod.cs'] | Where-Object { (Node-Name $_) -contains 'HandleWorldPacket' })[0]
    $uplink = @(Read-PluginNodes $Texts['EtgMultiplayerWorld.cs'] | Where-Object { (Node-Name $_) -contains 'HandleClientWorldPacket' })[0]
    $checks = [ordered]@{
        packet_to_envelope = @($packet.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq 'HandleWorldEnvelope' }).Count -eq 2
        packet_shape_gate = @($packet.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq 'IsCompletePacket' }).Count -eq 1
        envelope_to_client_dispatch = @($envelope.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq 'HandleWorldPacket' }).Count -eq 1
        envelope_to_host_dispatch = @($envelope.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq 'HandleClientWorldPacket' }).Count -eq 1
        client_mesh_dispatch = @($dispatch.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq 'HandlePlayerMesh' }).Count -eq 1
        client_end_dispatch = @($dispatch.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq 'HandlePlayerMeshEnds' }).Count -eq 1
        host_mesh_and_end_relay = @($uplink.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq 'RelayPlayerMeshPacket' }).Count -eq 2
    }
    if ($Texts['EtgMultiplayerSession.cs'].Contains('private void HandlePacketRange(')) {
        $sessionNodes = @(Read-PluginNodes $Texts['EtgMultiplayerSession.cs'])
        $worldNodes = @(Read-PluginNodes $Texts['EtgMultiplayerWorld.cs'])
        $entry = @($sessionNodes | Where-Object { $_.Identifier.ValueText -ceq 'HandlePacket' })
        $range = $sessionNodes | Where-Object { $_.Identifier.ValueText -ceq 'HandlePacketRange' }
        $dispatchWorld = $worldNodes | Where-Object { $_.Identifier.ValueText -ceq 'DispatchWorldEnvelope' }
        function Calls($method, $name) {
            @($method.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq $name }).Count
        }
        $checks.packet_to_envelope = $entry.Count -eq 2 -and (Calls $entry[0] HandlePacketRange) -eq 1 -and
            (Calls $entry[1] HandlePacketRange) -eq 1 -and (Calls $range DispatchWorldEnvelope) -eq 2
        $checks.packet_shape_gate = (Calls $range IsCompletePacket) -eq 1 -and (Calls $range TryPrepareWorldEnvelope) -eq 1
        $checks.envelope_to_client_dispatch = (Calls $envelope TryPrepareWorldEnvelope) -eq 1 -and
            (Calls $envelope DispatchWorldEnvelope) -eq 1 -and (Calls $dispatchWorld HandleWorldPacket) -eq 1
        $checks.envelope_to_host_dispatch = (Calls $dispatchWorld HandleClientWorldPacket) -eq 1
    }
    foreach ($name in $checks.Keys) { if (-not $checks[$name]) { throw "$Control AST wiring missing: $name" } }
    return [ordered]@{ control = $Control; kind = 'AST-only; outside 22 behavior cases'; checks = $checks }
}
$expectedCases = @(
    'mesh1089-leave-hello-same-slot-id', 'mesh1089-end-only-leave', 'mesh1089-relay-origin-binding',
    'mesh1089-old-uplink-mesh', 'mesh1089-old-uplink-end', 'mesh1089-client-old-downlink',
    'mesh1089-five-tables-exact-bytes', 'mesh1089-rebind-first-mesh', 'mesh1089-rebind-first-end',
    'mesh1089-mesh-only-host-recovery', 'mesh1089-mesh-only-client-recovery', 'mesh1089-shared-shot-owner-retirement',
    'mesh1089-end-first', 'mesh1089-reordered-fragments', 'mesh1089-duplicate-conflict', 'mesh1089-pending-window',
    'mesh1089-ack104-recovery', 'mesh1089-ack104-local-higher', 'mesh1089-host-zero-direct',
    'mesh1089-envelope-gates', 'mesh1089-rejected-hello', 'mesh1089-same-binding-end-refresh'
)
$baselineFailures = [ordered]@{
    'mesh1089-leave-hello-same-slot-id' = 'New participant mesh was hidden by the old slot tombstone.'
    'mesh1089-end-only-leave' = 'End-only mesh namespace survived explicit Leave.'
    'mesh1089-relay-origin-binding' = 'Relay replaced the originating mesh binding with the host binding.'
    'mesh1089-old-uplink-mesh' = 'Old mesh binding changed state, relay output or the recovery watermark.'
    'mesh1089-old-uplink-end' = 'Old End binding changed tombstones, relay output or the recovery watermark.'
    'mesh1089-client-old-downlink' = 'Wrong-binding downlink End retired the current mesh.'
    'mesh1089-five-tables-exact-bytes' = 'Slot retirement did not clear five tables with exact independent byte accounting.'
    'mesh1089-rebind-first-mesh' = 'First new-binding frame retained the old mesh asset.'
    'mesh1089-rebind-first-end' = 'First new-binding End retained the old rendered mesh.'
    'mesh1089-mesh-only-host-recovery' = 'Mesh-only owner survived the host recovery gate.'
    'mesh1089-mesh-only-client-recovery' = 'Mesh-only owner survived the client recovery gate.'
    'mesh1089-shared-shot-owner-retirement' = 'Shot-owner retirement did not retire the mesh namespace.'
}
try {
    foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) { Add-Type -Path (Join-Path $PSHOME "$name.dll") }
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    $head = Invoke-Recorded 'candidate-head' $git @('rev-parse', 'HEAD')
    $baseline = Invoke-Recorded 'baseline-head' $git @('rev-parse', '--verify', "${BaselineRevision}^{commit}")
    if ($head.exitCode -ne 0 -or $baseline.exitCode -ne 0) { throw 'Cannot resolve source commits.' }
    $result.candidateHead = [IO.File]::ReadAllText($head.stdout).Trim()
    $result.baselineCommit = [IO.File]::ReadAllText($baseline.stdout).Trim()
    $meshFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerMeshLeaseTests.cs'))
    $geometry = $meshFixture.Substring(0, $meshFixture.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
    $spans = [Collections.Generic.List[object]]::new()
    $geometryMembers = Select-Members $meshFixture @('MakeMesh', 'MakeBeam') 'tests/PlayerMeshLeaseTests.cs' $spans
    $geometry += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$geometryMembers`n} }`n"
    $geometryPath = Write-Generated 'GeometryBoundary.cs' $geometry
    $admissionText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerShotAdmissionTests.cs'))
    $admissionNodes = @(Read-PluginNodes $admissionText)
    $admissionBoundary = [Collections.Generic.List[string]]::new()
    foreach ($node in $admissionNodes) {
        if ((Node-Name $node) -contains 'AdmissionHost') { break }
        if ((Node-Name $node) -contains 'HitHistory' -or (Node-Name $node) -contains 'hitHistories') { continue }
        $admissionBoundary.Add($node.ToFullString())
    }
    $admissionBoundary.Add((Select-Members $admissionText @('AdmissionHello') 'tests/PlayerShotAdmissionTests.cs' $spans))
    [IO.File]::WriteAllText((Join-Path $Out 'fixture-spans.json'), ($spans | ConvertTo-Json -Depth 5))
    $admissionPath = Write-Generated 'AdmissionBoundary.cs' ((Wrap-Plugin ($admissionBoundary -join "`n")) + "`npublic static class Foyer { public static bool DoMainMenu; }`n")
    $fixtures = @($geometryPath, $admissionPath, (Join-Path $PSScriptRoot 'NonBatchMeshTransport.cs'))
    foreach ($name in @('PlayerMeshOwnerBoundary.cs', 'PlayerMeshOwnerRecoveryBoundary.cs', 'PlayerMeshOwnerTests.cs')) {
        $fixtures += Write-Generated $name ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $name)))
    }
    $sourceFiles = @('EtgMultiplayerPlayerMeshes.cs', 'EtgMultiplayerPlayerShotLease.cs', 'EtgMultiplayerPlayerShotProduction.cs',
        'EtgMultiplayerIdentity.cs', 'EtgMultiplayerSession.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerWorld.cs',
        'EtgMultiplayerReconnect.cs', 'EtgMultiplayerRecoveryCompletion.cs', 'EtgMultiplayerRecoveryCommit.cs', 'EtgMultiplayerVitals.cs',
        'EtgMultiplayerPacketValidation.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileDescriptor.cs', 'EtgMultiplayerTeamEntryWire.cs', 'EtgMultiplayerProjectileWire.cs')
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($control in @('candidate', 'baseline')) {
        $texts = @{}
        foreach ($file in $sourceFiles) {
            $path = Join-Path $Out "$control-$file"
            $generated.Add($path)
            if ($control -eq 'candidate') { Copy-Item -LiteralPath (Join-Path $project "src/$file") -Destination $path }
            else {
                $sourceResult = Invoke-Recorded "$control-source-$file" $git @('show', "$($result.baselineCommit):src/$file") $path
                if ($sourceResult.exitCode -ne 0) { throw "Baseline source unavailable: $file" }
            }
            $texts[$file] = [IO.File]::ReadAllText($path)
        }
        $result.wiring += Read-Wiring $texts $control
        $spans = [Collections.Generic.List[object]]::new()
        $meshNodes = @(Read-PluginNodes $texts['EtgMultiplayerPlayerMeshes.cs'])
        $meshMembers = @($meshNodes | ForEach-Object { Node-Name $_ } | Where-Object {
            $_ -notin @('UnityGenericBeamRenderSink','GenericBeamVisualHandle','InstallPlayerMeshHooks', 'PlayerTrailStarted', 'PlayerChainLightningLinkUpdated',
                'PlayerChainLightningLinkClearing', 'ApplyPlayerMeshVisual', 'ResolvePlayerMeshSprite')
        })
        $meshPath = Write-Generated "$control-Mesh.cs" (Wrap-Plugin (Select-Members $texts['EtgMultiplayerPlayerMeshes.cs'] $meshMembers 'src/EtgMultiplayerPlayerMeshes.cs' $spans))
        $leaseMembers = @('PlayerShotOwnerLease', 'playerShotOwners', 'playerShotLifetime', 'PlayerShotPeer',
            'PlayerShotOwnerContextCurrent', 'PlayerShotOwnerCurrent', 'TryPlayerShotOwner', 'RetirePlayerShotOwner',
            'RetirePlayerShotPeer', 'DestroyPlayerShotVisual')
        $leasePath = Write-Generated "$control-Lease.cs" (Wrap-Plugin (Select-Members $texts['EtgMultiplayerPlayerShotLease.cs'] $leaseMembers 'src/EtgMultiplayerPlayerShotLease.cs' $spans))
        $product = Select-Members $texts['EtgMultiplayerPlayerShotProduction.cs'] @('PlayerShotProductionTarget', 'playerShotAcceptedRecipients', 'CapturePlayerShotTarget', 'SamePlayerShotTarget') 'src/EtgMultiplayerPlayerShotProduction.cs' $spans
        $product += Select-Members $texts['EtgMultiplayerWorld.cs'] @('HandleWorldEnvelope') 'src/EtgMultiplayerWorld.cs' $spans
        if ($control -eq 'candidate') {
            $product += Select-Members $texts['EtgMultiplayerWorld.cs'] @('TryReadWorldPayload','TryPrepareWorldEnvelope','DispatchWorldEnvelope') 'src/EtgMultiplayerWorld.cs' $spans
            $product += Select-Members $texts['EtgMultiplayerPacketValidation.cs'] @('CopyPacket') 'src/EtgMultiplayerPacketValidation.cs' $spans
        }
        $product += Select-Members $texts['EtgMultiplayerReconnect.cs'] @('MsgRecoveryHandshake', 'RecoveryHandshakeNonceOffset', 'RecoveryHandshakeSize', 'BuildRecoveryHandshake', 'HandleRecoveryHandshake') 'src/EtgMultiplayerReconnect.cs' $spans
        $product += Select-Members $texts['EtgMultiplayerRecoveryCompletion.cs'] @('ClientRecoveryCompletion', 'CopyRecoveryLife', 'RecoveryLifeSame', 'RecoveryCompletionObjectCurrent', 'CaptureClientRecoveryCompletion', 'RequireClientRecoveryCompletion', 'PublishClientRecoveryCompletion') 'src/EtgMultiplayerRecoveryCompletion.cs' $spans
        $product += Select-Members $texts['EtgMultiplayerRecoveryCommit.cs'] @('CopyRecoveryVitals', 'RecoveryVitalsSame') 'src/EtgMultiplayerRecoveryCommit.cs' $spans
        $product += Select-Members $texts['EtgMultiplayerVitals.cs'] @('PlayerVitals', 'RecoveryHandshakeVitalsOffset', 'RecoveryHandshakeTailOffset') 'src/EtgMultiplayerVitals.cs' $spans
        $productPath = Write-Generated "$control-Product.cs" (Wrap-Plugin $product)
        $admissionProduct = Join-Path $Out "$control-Admission.cs"
        $generated.Add($admissionProduct)
        & (Join-Path $PSScriptRoot 'extract_player_shot_admission.ps1') -Source $Out -Prefix "$control-" -Out $admissionProduct -MeshOwner
        [IO.File]::WriteAllText((Join-Path $Out "$control-spans.json"), ($spans | ConvertTo-Json -Depth 5))
        $executable = Join-Path $Out "$control.exe"
        $generated.Add($executable)
        $arguments = @('/nologo', '/noconfig', '/langversion:5', '/utf8output', '/codepage:65001', '/target:exe',
            '/main:EtgMultiplayer.PlayerMeshOwnerTests', "/out:$executable",
            "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')")
        if ($control -eq 'candidate') {
            $arguments += @('/define:MESH_OWNER_1089,STOCK_CATALOG_HELLO,MESH_STOCK_COMPAT', (Join-Path $project 'src/EtgMultiplayerCompatCatalogHello.cs'),
                (Join-Path $PSScriptRoot 'MeshStockCatalogBoundary.cs'), (Join-Path $PSScriptRoot 'MeshLeaseCompatBoundary.cs'),
                (Join-Path $PSScriptRoot 'MeshEnvelopeBoundary.cs'), (Join-Path $project 'src/EtgMultiplayerPacketSlice.cs'),
                (Join-Path $project 'src/EtgMultiplayerCompatBeamRelay.cs'))
        }
        $arguments += $fixtures + @($meshPath, $leasePath, $productPath, $admissionProduct)
        foreach ($file in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileDescriptor.cs', 'EtgMultiplayerTeamEntryWire.cs', 'EtgMultiplayerProjectileWire.cs')) {
            $arguments += Join-Path $Out "$control-$file"
        }
        $compile = Invoke-Recorded "$control-compile" (Join-Path $framework 'csc.exe') $arguments
        if ($compile.exitCode -ne 0) { throw "$control compilation failed; not a valid negative control." }
        $test = Invoke-Recorded "$control-test" $executable @()
        $lines = @(Get-Content -LiteralPath $test.stdout)
        $checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $names = @($checks | ForEach-Object { ($_ -split ' ')[1] })
        if ($checks.Count -ne 22 -or @($names | Sort-Object -Unique).Count -ne 22 -or
            @(Compare-Object $expectedCases $names).Count -ne 0) { throw "$control case set/count mismatch." }
        if (@($checks | Where-Object { $_ -match '^ERROR ' }).Count -ne 0) { throw "$control unexpected exception; not negative evidence." }
        $failureLines = @($checks | Where-Object { $_ -match '^FAIL ' })
        $expectedFailureLines = @(if ($control -eq 'baseline') {
            $baselineFailures.Keys | ForEach-Object { "FAIL $_ :: MeshOwnerAssertionFailure: $($baselineFailures[$_])" }
        })
        if ($failureLines.Count -ne $expectedFailureLines.Count -or
            ($failureLines.Count -gt 0 -and @(Compare-Object $expectedFailureLines $failureLines).Count -ne 0)) {
            throw "$control failure type/message mismatch."
        }
        $expectedExit = if ($control -eq 'baseline') { 1 } else { 0 }
        $summary = "MESH1089 checks=22 failures=$($expectedFailureLines.Count) errors=0"
        if ($test.exitCode -ne $expectedExit -or @($lines | Where-Object { $_ -eq $summary }).Count -ne 1) {
            throw "$control exit/summary mismatch."
        }
        $result.suites += [ordered]@{ control = $control; checks = $checks.Count; failureLines = $failureLines
            compileExit = $compile.exitCode; testExit = $test.exitCode; summary = $summary }
    }
    $result.status = 'passed'
    $exitCode = 0
} catch {
    $result.error = "$_"
    $result.errorType = $_.Exception.GetType().FullName
    $result.errorStack = $_.ScriptStackTrace
    $result.errorInvocation = [ordered]@{
        script = $_.InvocationInfo.ScriptName
        line = $_.InvocationInfo.ScriptLineNumber
        column = $_.InvocationInfo.OffsetInLine
        statement = $_.InvocationInfo.Line
        position = $_.InvocationInfo.PositionMessage
    }
    Write-Output "MESH1089 BLOCKED: $_"
}
finally {
    try {
        $ancestor = Get-Item -LiteralPath $Out
        while ($ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output has reparse ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $Out).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($Out, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            if ([IO.Path]::GetDirectoryName($path) -ne $Out) { throw 'Generated path outside output.' }
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Generated reparse point.' }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generated owner changed.' }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
        $result.cleanup = 'Removed registered generated sources/executables; retained logs/result/member spans. No local or native assets touched.'
    } catch { $exitCode = 1; $result.status = 'blocked'; $result.cleanup = "blocked: $_" }
    [IO.File]::WriteAllText((Join-Path $Out 'result.json'), ($result | ConvertTo-Json -Depth 8))
}
exit $exitCode
