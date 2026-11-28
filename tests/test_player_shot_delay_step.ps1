#requires -Version 7.0
param([string]$OutputDirectory,[string]$SourceRoot=(Split-Path -Parent $PSScriptRoot),[switch]$GunBatchOnly)
$ErrorActionPreference = 'Stop'
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $tempRoot ('etgm-shot-delay-829-' + [Guid]::NewGuid().ToString('N'))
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
$generatedOwners = @{}
Write-Host "OUTPUT $run (offline Unity boundaries; no game/local/source mutation)"
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$generated = Join-Path $run 'PlayerShotDelaySlices.cs'
$exe = Join-Path $run 'PlayerShotDelayTests.exe'
$result = [ordered]@{status='blocked';compilerExit=$null;testExit=$null;nativeUnityExecution=$false;error=$null}
$cleanupError = $null
try {
    # PowerShell 7 ships these parsers; no prior repository build or external test worktree is needed.
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $requests = [ordered]@{
        'src/EtgMultiplayerPlayerShots.cs' = @(
            'PlayerShot', 'PlayerShotKey', 'PlayerShotTerminalReplay', 'ValidatePlayerShotFrames', 'ReadPlayerShotFrame', 'HandlePlayerShots', 'RelayPlayerShotPacket','PlayerShotSendDecision',
            'HandlePlayerShotEnds', 'DestroyTeammateShot', 'TickTeammateShots', 'TickTeammateShot',
            'PlayerShotModel', 'LinearShotModel', 'UpdateTeammateShotModel', 'PlayerShotModelEligible',
            'PlayerShotModelModuleCharged', 'TryGunShotModule', 'PlayerShotHasOverrideMotion', 'PlayerShotHasForbiddenComponent',
            'PlayerShotModelSampleMatchesPrefab', 'PlayerShotVelocityChanged',
            'playerShotOverrideMotionType', 'playerShotOverrideMotionField',
            'PlayerShotModelExtrapolationLimit', 'PlayerShotModelVelocityAbsolute', 'PlayerShotModelVelocityFraction')
        'src/EtgMultiplayerPlayerShotProduction.cs' = @('EnqueuePlayerShotRelay','PlayerShotProductionEntry','PlayerShotProductionTarget','playerShotProduction','playerShotProductionOrder','playerShotAcceptedRecipients','PlayerShotProductionCapacity','PlayerShotQueuedPoseLifetime','playerShotProductionExpired')
        'src/EtgMultiplayerWeapons.cs' = @('NoRemoteGun','FromWireGunId','ResolveWireGun')
        'src/EtgMultiplayerMod.cs' = @('SampleArrivalTime')
        'src/EtgMultiplayerCombat.cs' = @('IsFinite')
    }
    $slices = [Collections.Generic.List[string]]::new()
    foreach ($path in $requests.Keys) {
        $source = [IO.File]::ReadAllText((Join-Path $SourceRoot $path))
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
        $plugin = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        foreach ($name in $requests[$path]) {
            $nodes = @($plugin.Members | Where-Object {
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    $_.Declaration.Variables.Identifier.ValueText -contains $name
                } else { $_.Identifier.ValueText -ceq $name }
            })
            if ($nodes.Count -ne 1) { throw "Expected one product member: $path / $name" }
            # Exact member text, not a receiver copy or source-rewriting mutation.
            $slices.Add($source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
    }
    [IO.File]::WriteAllText($generated,
        "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($slices -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
    $generatedOwners[$generated] = (Get-Acl -LiteralPath $generated).Owner
    $fullSources = @(
        'src/EtgMultiplayerPlayerShotLease.cs', 'src/EtgMultiplayerProjectileMotion.cs',
        'src/EtgMultiplayerProjectileWire.cs', 'src/EtgMultiplayerAllocA1Pilot.cs',
        'src/EtgMultiplayerCompatPickups.cs', 'src/EtgMultiplayerCompatCatalogHello.cs','src/EtgMultiplayerCompatWireMap.cs',
        'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerReliableStream.cs'
    ) | ForEach-Object { Join-Path $SourceRoot $_ }
    $fullSources += @('PlayerShotLegacyLeaseFixture.cs', 'PlayerShotDelayStepTests.cs', 'CompatConsumableTypes.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $csc /noconfig /nologo /utf8output /warn:0 /langversion:5 /r:System.dll /r:System.Core.dll "/out:$exe" $generated @fullSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if (Test-Path -LiteralPath $exe) { $generatedOwners[$exe] = (Get-Acl -LiteralPath $exe).Owner }
    if ($result.compilerExit -ne 0) { $result.status='failed'; throw "Compilation failed; see $run\compile.log" }
    $env:ETGM_SOURCE_CLOCK_LEGACY = '0'
    $env:ETGM_PLAYER_SHOT_MODEL = ''
    $log=if($GunBatchOnly){@(& $exe 'gun-batch' 2>&1)}else{@(& $exe 2>&1)}
    $result.testExit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run 'test.log') -Encoding utf8NoBOM
    Write-Host ($log -join "`n")
    if ($result.testExit -ne 0) { $result.status='failed'; throw 'Player-shot delay checks failed.' }
    $result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
    Write-Host $result.error
} finally {
    # Retire only this invocation's generated source/executable, retaining bounded logs/result.
    try {
        $ancestor = Get-Item -LiteralPath $run
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $run).Owner -cne $runOwner) { throw 'Output owner changed.' }
        $live = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($live.Count) { throw 'Generated test process still active.' }
        foreach ($path in @($generated, $exe)) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path
            if ($item.PSIsContainer -or $item.DirectoryName -ine $run -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Cleanup target changed.' }
            if (-not $generatedOwners.ContainsKey($path) -or
                (Get-Acl -LiteralPath $path).Owner -cne $generatedOwners[$path]) { throw 'Generated file owner changed or unavailable.' }
            Remove-Item -LiteralPath $path -Force -Confirm:$false
        }
    } catch { $cleanupError = $_.Exception.Message }
    $result.cleanup = if ($cleanupError) { "blocked: $cleanupError" } else { 'removed generated source/executable; retained compile.log, test.log, result.json' }
    $result | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
}
Write-Host "RESULT $($result.status) $run"
if ($result.status -ne 'passed' -or $cleanupError) { exit 1 }
