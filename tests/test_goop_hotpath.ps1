param(
    [string]$SourceRoot = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path $PSScriptRoot -Parent
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory already exists' }
New-Item -ItemType Directory -Path $out | Out-Null
$goopFixture = Join-Path $out 'GoopOperationTests.boundary.cs'
$goopFixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GoopOperationTests.cs'))
$managerDeclaration = 'public class DeadlyDeadlyGoopManager'
if ([regex]::Matches($goopFixtureText, [regex]::Escape($managerDeclaration)).Count -ne 1) {
    throw 'Expected exactly one manager declaration in GoopOperationTests.cs'
}
$goopFixtureText = $goopFixtureText.Replace($managerDeclaration,
    'public partial class DeadlyDeadlyGoopManager')
$goopFixtureText = $goopFixtureText -creplace '\bCellData\b', 'GoopPositionData' -creplace '\bCells\b', 'm_goopedCells'
[IO.File]::WriteAllText($goopFixture, $goopFixtureText, [Text.UTF8Encoding]::new($false))
$members = Join-Path $out 'ProductMembers.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $SourceRoot -Out $members `
    -Usings @('System.Reflection') -Members @{
    'EtgMultiplayerGoop.cs' = @('GoopOp', 'GoopRecord', 'GoopAppend', 'TickGoop',
        'BuildGoopOps', 'RemainingTicks', 'HandleGoopOps', 'ApplyGoopOp', 'GoopAgeReplayedOp',
        'IsGoopOpApplied', 'MarkGoopOpApplied', 'SettleGoopOp', 'GoopRepairSettled',
        'NoteGoopUnresolved', 'MinGoopUnresolved', 'RequestGoopReplay', 'GoopCut',
        'hasAppliedGoopSequence', 'goopSnapshotRequired', 'GoopJournalCapacity',
        'GoopLiveDatagramsPerFrame', 'GoopJournalPruneSlack', 'GoopUnresolvedCapacity',
        'GoopReplayAgeFloorSeconds', 'GoopBaselineProactiveSeconds')
    'EtgMultiplayerGoopBaseline.cs' = @('clientGoopBaselinePhase', 'GoopBaselinePhaseIdle')
    'EtgMultiplayerGoopNativeAdapter.cs' = @('goopNativeAdapterReady', 'GoopCellComparer', 'GoopNativeCells',
        'MarkGoopCellDirty', 'GoopNativeAgeCells', 'GoopOpBox', 'GoopOpCoversCell',
        'GoopNativeAgeBoxCap', 'goopNativeAgeBoxSkips')
    'EtgMultiplayerGoopCausality.cs' = @('goopApplyingOpId', 'goopApplyingCreation',
        'goopCellCreations', 'GoopCellCreation', 'GoopHasNewerCellCreation')
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$exe = Join-Path $out 'GoopHotpathTests.exe'
$arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
    '-define:GOOP_HOTPATH', '-optimize+', '-target:exe', "-out:$exe",
    "-r:$framework/System.dll", "-r:$framework/System.Core.dll", $members,
    $goopFixture, (Join-Path $PSScriptRoot 'GoopHotpathTests.cs')) +
    @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerRecoveryReadiness.cs',
        'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerGoopWire.cs' | ForEach-Object { Join-Path $SourceRoot $_ })
$compile = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile | Write-Output; throw 'Goop hotpath compilation failed' }
$run = @(& $exe 2>&1 | ForEach-Object { "$_" })
$runExit = $LASTEXITCODE
$run | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$run | Write-Output
[ordered]@{ compileExit = $compileExit; runExit = $runExit; source = $SourceRoot;
    command = @($compiler) + $arguments; runCommand = @($exe); nativeUnityExecution = $false;
    scope = 'Actual TickGoop, capture journal, wire codec and native-adapter aging members; native storage and transport are fixtures. Does not run issue860 interleaved removal.' } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
exit $runExit
