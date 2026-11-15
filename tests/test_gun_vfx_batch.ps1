#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [string]$BaselineRevision,
    [ValidateSet('Batch', 'ReloadSceneDedupe')][string]$Suite = 'Batch'
)
$ErrorActionPreference = 'Stop'
if (-not $PSBoundParameters.ContainsKey('BaselineRevision')) {
    $BaselineRevision = if ($Suite -eq 'ReloadSceneDedupe') { '9bcf6f20' } else { 'a1bf5cd9' }
}
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-gun-vfx-batch-' + [Guid]::NewGuid().ToString('N'))
}
if (-not $run.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $run)) { throw 'Output must be a fresh TEMP child.' }
$ancestor = Get-Item -LiteralPath (Split-Path -Parent $run)
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $run
$runOwner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = $(if ($Suite -eq 'ReloadSceneDedupe') { 1041 } else { 1029 })
    suite = $Suite; status = 'incomplete'; baseline = $BaselineRevision; nativeExecution = $false; runs = @()
    boundary = 'Actual queue/drain, operation flags, exact placed-visual publication statements, replay dedup, pool/count selection, reload scene dispatch, Spawn/Dig entry methods and pose gate. Footer field transport, captured scene pending bits, Unity pools/resources/anchors, lease lookup, LifeOrb/child effects and scene coroutines are fixtures. Scene counters measure scheduling only. No game execution or pixel acceptance.'
}
function Read-Source([string]$Relative, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $project $Relative)) }
    $text = git -C $project show "${Revision}:$Relative"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $Relative" }
    return $text -join "`n"
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $names = @('RemoteGunVisual', 'RemoteGunVfxLease', 'GunVfxSpawnScope', 'gunVfxSpawnScope',
        'PhaseIdle', 'PhaseThrowPrep', 'localOperationId', 'FlagFireCaptured', 'FlagFinalPool', 'FlagCriticalPool',
        'FlagEmptyReload', 'FlagShotCountMask', 'GunVfxFireNormal', 'GunVfxFireFinal', 'GunVfxFireCritical',
        'GunVfxReloadNormal', 'GunVfxReloadEmpty', 'GunVfxReloadSceneSpawnOnReload', 'GunVfxReloadSceneShovelDig',
        'GunVfxLifeOrbRelease', 'FlagLifeOrbRelease', 'LifeOrbGunId',
        'GunVfxEventQueueCapacity', 'GunVfxEventsPerSample', 'GunVfxEvent', 'gunVfxEvents',
        'gunVfxCaptured', 'gunVfxDropped', 'gunVfxOverCap', 'gunVfxSpawned', 'gunVfxFinalSpawned',
        'gunVfxCriticalSpawned', 'gunVfxReloadSpawned', 'gunVfxEmptySpawned',
        'reloadScenePendingGun', 'reloadScenePendingBits', 'reloadSceneDeferred', 'reloadSceneDedup',
        'reloadSceneRecv', 'reloadSceneNoRef', 'reloadSceneHandoff', 'reloadSceneDropped', 'ReloadSceneSnapshot',
        'QueueGunVfxEvent', 'DrainGunVfxEvents', 'UpdateOperation', 'ReplayRemoteGunVfx', 'ReplayRemoteGunFire',
        'ReplayRemoteGunReload', 'GunVfxPoolUsable', 'ReplayRemoteReloadScene', 'ReloadSceneEventFresh',
        'ReplayRemoteReloadSceneSpawn', 'ReplayRemoteReloadSceneDig')
    $protocolNames = @('WireSessionKey', 'SourceTickCodec', 'RemotePoseGate', 'RemotePoseWatermark', 'PoseAcceptResult', 'PoseReject')
    $controls = @('candidate')
    if ($BaselineRevision) { $controls += 'baseline' }
    foreach ($control in $controls) {
        $revision = if ($control -eq 'baseline') { $BaselineRevision } else { '' }
        $source = Read-Source 'src/EtgMultiplayerWeapons.cs' $revision
        $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
        $members = [Collections.Generic.List[string]]::new()
        foreach ($name in $names) {
            $nodes = @($syntax.DescendantNodes() | Where-Object {
                if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -eq 0 -and $name -in @('GunVfxLifeOrbRelease', 'FlagLifeOrbRelease')) { continue }
            if ($nodes.Count -ne 1) { throw "Expected one member $name" }
            $members.Add($source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
        $publisher = @($syntax.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'UpdateRemotePrimaryGunVisual'
        })
        if ($publisher.Count -ne 1) { throw 'Expected one primary visual publisher.' }
        $statements = @($publisher[0].Body.Statements)
        $start = -1
        $end = -1
        for ($index = 0; $index -lt $statements.Count; $index++) {
            $statementText = $statements[$index].ToString()
            if ($statementText.StartsWith('visual.lastOperationId = peer.remoteOperationId;', [StringComparison]::Ordinal)) { $start = $index }
            if ($statementText.StartsWith('UpdateRemoteChargeVisual(', [StringComparison]::Ordinal)) { $end = $index - 1 }
        }
        if ($start -lt 0 -or $end -lt $start) { throw 'Cannot locate placed-visual publication slice.' }
        $publication = $source.Substring($statements[$start].Span.Start,
            $statements[$end].Span.End - $statements[$start].Span.Start)
        $members.Add("private void PublishPlacedGunForFixture(int slot, Peer peer, RemoteGunVisual visual) {`n" + $publication + "`n}")
        $protocolSource = Read-Source 'src/EtgMultiplayerProtocol.cs' $revision
        $protocolSyntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($protocolSource).GetRoot()
        $protocol = [Collections.Generic.List[string]]::new()
        foreach ($name in $protocolNames) {
            $nodes = @($protocolSyntax.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) { throw "Expected one protocol type $name" }
            $protocol.Add($protocolSource.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
        $slice = Join-Path $run "$control-Slices.cs"
        $fixture = Join-Path $run "$control-Fixture.cs"
        $executable = Join-Path $run "$control-GunVfxBatch.exe"
        $generated.Add($slice)
        $generated.Add($fixture)
        $generated.Add($executable)
        $fixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GunVfxBatchTests.cs'))
        $operationMethod = @($syntax.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -ceq 'UpdateOperation'
        })
        if ($operationMethod.Count -ne 1) { throw 'Expected one UpdateOperation method.' }
        if ($operationMethod[0].ParameterList.Parameters.Count -eq 4) {
            $fixtureText = $fixtureText.Replace('ref sender.localOperationId,', '')
        } elseif ($operationMethod[0].ParameterList.Parameters.Count -ne 5) {
            throw 'Unexpected UpdateOperation signature.'
        }
        [IO.File]::WriteAllText($fixture, $fixtureText, [Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText($slice,
            "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($members -join "`n") + "`n}`n" + ($protocol -join "`n") + "`n}", [Text.UTF8Encoding]::new($false))
        $entry = [ordered]@{ control = $control; compilerExit = $null; testExit = $null; checks = 0; failures = @() }
        $result.runs += $entry
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        $fixtureSources = @($fixture)
        $mainType = 'EtgMultiplayer.EtgMultiplayerPlugin'
        if ($Suite -eq 'ReloadSceneDedupe') {
            $fixtureSources += Join-Path $PSScriptRoot 'ReloadSceneDedupeTests.cs'
            $mainType = 'ReloadSceneDedupeTests'
        }
        & $compiler /noconfig /nologo /utf8output /langversion:5 /r:System.dll /r:System.Core.dll "/main:$mainType" "/out:$executable" $slice @fixtureSources 2>&1 |
            Set-Content -LiteralPath (Join-Path $run "$control-compile.log") -Encoding utf8
        $entry.compilerExit = $LASTEXITCODE
        if ($entry.compilerExit -ne 0) { throw "$control compilation failed; not a behavioral negative control." }
        $lines = @(& $executable 2>&1)
        $entry.testExit = $LASTEXITCODE
        $lines | Set-Content -LiteralPath (Join-Path $run "$control-test.log") -Encoding utf8
        $lines | Write-Output
        $summaryPrefix = if ($Suite -eq 'ReloadSceneDedupe') { 'RELOAD-SCENE-DEDUPE' } else { 'GUN-VFX-BATCH' }
        $summary = @($lines | Where-Object { $_ -match "^$summaryPrefix checks=\d+ failures=\d+$" })
        if ($summary.Count -ne 1) { throw "$control fixture did not finish." }
        $null = $summary[0] -match 'checks=(\d+) failures=(\d+)'
        $entry.checks = [int]$Matches[1]
        $reportedFailures = [int]$Matches[2]
        $entry.failures = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { $_.Substring(5) })
        $expectedChecks = if ($Suite -eq 'ReloadSceneDedupe') { 28 } else { 73 }
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' })
        if ($entry.checks -ne $expectedChecks -or $outcomes.Count -ne $expectedChecks -or
            $entry.failures.Count -ne $reportedFailures) { throw "$control did not complete the expected checks." }
        if ($control -eq 'candidate') {
            if ($entry.testExit -ne 0 -or $entry.failures.Count -ne 0) { throw 'Candidate fixture failed.' }
        } elseif ($Suite -eq 'ReloadSceneDedupe') {
            $expectedFailures = @('scene-same-pose-half-second-once', 'scene-same-pose-two-seconds-once',
                'scene-next-sequence-both-kinds-rendered', 'scene-revision-kinds-stay-consumed',
                'scene-operation-revision-does-not-repeat-kinds')
            if ($entry.testExit -ne 1 -or $entry.failures.Count -ne $expectedFailures.Count -or
                @(Compare-Object ($expectedFailures | Sort-Object) ($entry.failures | Sort-Object)).Count -ne 0) {
                throw 'Reload scene baseline did not fail at exactly the expected assertions.'
            }
        } else {
            if ($entry.testExit -ne 1) { throw 'Baseline did not report behavioral failure.' }
            foreach ($required in @('mixed-pool-order-0', 'mixed-pool-order-1', 'mixed-pool-order-2',
                'reload-identical-batches-both-rendered', 'reload-mixed-pool-order')) {
                if ($entry.failures -cnotcontains $required) { throw "Baseline missed target failure: $required" }
            }
        }
    }
    $result.status = 'passed-offline'
} catch {
    $result.status = 'failed'
    $result.error = $_.Exception.Message
    Write-Output $result.error
} finally {
    $ancestor = Get-Item -LiteralPath $run
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $run).Owner -cne $runOwner) { throw 'Output owner changed.' }
    $active = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($active.Count) { throw 'Output has active consumers.' }
    foreach ($path in $generated) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path
        if ($item.DirectoryName -ine $run -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $path).Owner -cne $runOwner) { throw 'Generated output owner or location changed.' }
        Remove-Item -LiteralPath $path
    }
    $result.cleanup = 'Generated slices and executables removed; compile/test logs and result retained.'
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
}
if ($result.status -ne 'passed-offline') { exit 1 }
