#requires -Version 7.0
param([switch]$ExpectCurrentFailure, [string]$Label = 'current', [string]$SourceDirectory = '',
    [string]$GameDirectory = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
if (!$GameDirectory) { $GameDirectory = Split-Path $project -Parent }
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$native = (Resolve-Path -LiteralPath (Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll')).Path
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'goop-replay-timing-'
$result = [ordered]@{ status = 'FAIL'; label = $Label; nativeUnityExecution = $false; cases = [ordered]@{}; runs = $run.Runs }
$goop = 'EtgMultiplayerGoop.cs'
$adapter = 'EtgMultiplayerGoopNativeAdapter.cs'
$text = [IO.File]::ReadAllText((Join-Path $source $goop))
$typed = [IO.File]::ReadAllText((Join-Path $source $adapter)).Contains('goopNativeAdapterReady')
$fixture = Join-Path $PSScriptRoot 'GoopReplayTimingTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$members = @('GoopPublishAllowed', 'GoopRecord', 'GoopCirclePostfix', 'GoopRingPostfix', 'GoopLinePostfix',
    'GoopRectPostfix', 'GoopRemoveCirclePostfix', 'GoopTransformPostfix', 'GoopTransformLinePostfix', 'GoopTransformKind',
    'GoopAppend', 'GoopRecordCell', 'GoopCellAuthorityHost', 'GoopCellCaptureGate', 'GoopPrimitivePrefix', 'GoopPrimitiveExit',
    'GoopTransformPrefix', 'GoopTransformExit', 'GoopAddPointsPrefix', 'GoopAddPointsPostfix', 'GoopAddPositionPrefix',
    'GoopAddPositionPostfix', 'GoopRemovePositionPrefix', 'GoopRemovePositionPostfix', 'GoopForceClearPrefix',
    'GoopForceClearPostfix', 'GoopIgniteCellPrefix', 'GoopIgniteCellPostfix')
$defines = @()
if ($text.Contains('GoopTransformCirclePrefix')) {
    $defines += '/define:GOOP_TRANSFORM_MUTATION'
    $members += 'GoopTransformCirclePrefix','goopPrimitiveChanged'
}
if ($text -match '\bGoopAddPositionPrefix\([^)]*\bout bool __state\)') { $defines += '/define:GOOP_ADD_STATE' }
if ($text.Contains('GoopCellRefreshKey')) {
    $members += 'GoopCellRefreshKey','goopCellRefreshSentAt','GoopCellRefreshCooldownSeconds','ShouldThrottleGoopCellRefresh'
}
if ($text.Contains('goopCellRefreshExpiry')) { $members += 'goopCellRefreshExpiry' }
$selection = @{}; $selection[$goop] = $members
if ($text.Contains('struct GoopAddObservation')) {
    $defines += '/define:GOOP_OBSERVED_ADD'
    $selection[$goop] += 'GoopAddObservation','goopAddObservation','GoopAddObservationHook','GoopObserveAddCreation',
        'GoopObserveAddRefresh','GoopAddChanged'
    $selection[$adapter] = @('GoopNativeAddRefresh')
    if ($typed) {
        $defines += '/define:GOOP_TYPED_ADAPTER'
        $selection[$adapter] += 'GoopReadAddRefresh'
    }
}

function Invoke-TimingCase([string]$Name,[string]$Product,[string]$ExpectedFailure) {
    $inputPath = Join-Path $run.Scratch $Name
    $null = New-Item -Path $inputPath -ItemType Directory
    [IO.File]::WriteAllText((Join-Path $inputPath $goop), $Product)
    if ($selection.ContainsKey($adapter)) { Copy-Item -LiteralPath (Join-Path $source $adapter) -Destination $inputPath }
    $projection = Join-Path $inputPath 'Members.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $inputPath -Out $projection `
        -Members $selection -Usings 'System.Reflection'
    if ($typed) {
        $renamed = [IO.File]::ReadAllText($projection).Replace('private static bool GoopReadAddRefresh(', 'private static bool ReadFixtureGoopRefresh(')
        [IO.File]::WriteAllText($projection, $renamed)
    }
    $exe = Join-Path $run.Scratch ($Name + '.exe')
    $arguments = @('/nologo','/noconfig','/utf8output','/langversion:5','/optimize+',"/out:$exe",
        '/r:System.dll','/r:System.Core.dll',
        ('/r:' + (Join-Path $run.Scratch 'Mono.Cecil.dll')), $projection, $fixture,
        (Join-Path $source 'EtgMultiplayerGoopWire.cs'),(Join-Path $PSScriptRoot 'fixtures/GoopObservedAddFixture.cs')) + $defines
    if ($text.Contains('goopCellAddFrame')) { $arguments += Join-Path $PSScriptRoot 'fixtures/GoopLegacyCellCaptureFields.cs' }
    $compiled = Invoke-OfflineFixtureProcess $run $compiler $arguments "$Name-compile"
    if ($compiled.ExitCode) { throw $compiled.Text }
    $executed = Invoke-OfflineFixtureProcess $run $exe @($native) "$Name-test"
    $summary = [regex]::Match($executed.Text, '(?m)^SUMMARY checks=(\d+) failures=(\d+)')
    if (!$summary.Success) { throw "No summary: $Name" }
    $result.cases[$Name] = [ordered]@{ checks = [int]$summary.Groups[1].Value;
        failures = [int]$summary.Groups[2].Value; exitCode = $executed.ExitCode }
    $bad = @($executed.Text -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
    if (($ExpectedFailure -eq '' -and ($executed.ExitCode -ne 0 -or $bad.Count)) -or
        ($ExpectedFailure -ne '' -and ($executed.ExitCode -ne 1 -or !($bad -match $ExpectedFailure)))) {
        $bad | Write-Output
        throw "Unexpected Goop replay timing result: $Name"
    }
    Write-Output "$Name $($summary.Value)"
}

try {
    Copy-Item -LiteralPath (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll') -Destination $run.Scratch
    Invoke-TimingCase 'current' $text $(if ($ExpectCurrentFailure) { '^FAIL ' } else { '' })
    if (!$ExpectCurrentFailure) {
        $mutations = @(
            @{ name = 'transform-kind-collapsed-into-the-line-family'; expected = 'circle-transform-records-once|line-transform';
                old = 'if (name == "IgniteGoopCircle") kind = GoopWire.OpIgniteCircle;';
                new = 'if (name == "IgniteGoopCircle") kind = GoopWire.OpIgniteLine;' },
            @{ name = 'client-still-publishes-its-own-transforms'; expected = 'client-transform-is-not-published';
                old = 'if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.applyingNetworkGoop';
                new = 'if (plugin == null || !plugin.sessionStarted || plugin.applyingNetworkGoop' }
        )
        foreach ($mutation in $mutations) {
            if ([regex]::Matches($text, [regex]::Escape($mutation.old)).Count -ne 1) { throw "Non-unique mutation: $($mutation.name)" }
            Invoke-TimingCase $mutation.name ($text.Replace($mutation.old,$mutation.new)) $mutation.expected
        }
    }
    $result.status = 'PASS'
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'scratch removed' }
    catch { $result.cleanup = $_.Exception.Message }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
    Write-Output "GOOP_REPLAY_TIMING_RESULT $($run.Output)"
}
