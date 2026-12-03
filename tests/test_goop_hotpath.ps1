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
        'BuildGoopOps', 'RemainingTicks', 'HandleGoopOps', 'DrainReceivedGoopOps',
        '?PendingGoopOp', 'pendingGoopOps', 'receivedGoopOps', 'GoopReceiveOpsPerFrame', 'ApplyGoopOp', 'GoopAgeReplayedOp',
        'IsGoopOpApplied', 'MarkGoopOpApplied', 'SettleGoopOp', 'GoopRepairSettled', 'PublishGoopBaselineCut',
        'NoteGoopUnresolved', 'MinGoopUnresolved', 'RequestGoopReplay', 'RequestGoopBaseline', 'GoopCut',
        'hasAppliedGoopSequence', 'goopSnapshotRequired', 'goopBaselineTailPending', 'GoopJournalCapacity',
        'GoopLiveDatagramsPerFrame', 'GoopJournalPruneSlack', 'GoopUnresolvedCapacity',
        'GoopReplayAgeFloorSeconds', 'GoopBaselineProactiveSeconds')
    'EtgMultiplayerGoopBaseline.cs' = @('clientGoopBaselinePhase', 'GoopBaselinePhaseIdle')
    'EtgMultiplayerGoopNativeAdapter.cs' = @('goopNativeAdapterReady', 'GoopCellComparer', 'GoopNativeCells',
        'MarkGoopCellDirty', 'GoopNativeAgeCells', 'GoopOpBox', 'GoopOpCoversCell',
        'GoopNativeAgeBoxCap', 'goopNativeAgeBoxSkips')
    'EtgMultiplayerGoopCausality.cs' = @('goopApplyingOpId', 'goopApplyingCreation',
        'goopCellCreations', 'GoopCellCreation', 'GoopHasNewerCellCreation')
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceRoot 'EtgMultiplayerGoop.cs')))
$clear = $tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ClearGoopState'
}
$resetStatements = @($clear.Body.Statements | Where-Object {
    $_.ToString() -cmatch '^(pendingGoopOps|receivedGoopOps|appliedGoopSequence|hasAppliedGoopSequence|goopBaselineTailPending)\s*[.=]'
})
$reset = Join-Path $out 'ReceiveReset.cs'
[IO.File]::WriteAllText($reset, "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    "private void ResetFixtureGoopReceiveState() {`n" + ($resetStatements -join "`n") + "`n} } }`n")
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$exe = Join-Path $out 'GoopHotpathTests.exe'
$arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
    '-define:GOOP_HOTPATH', '-optimize+', '-target:exe', "-out:$exe",
    "-r:$framework/System.dll", "-r:$framework/System.Core.dll", $members, $reset,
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
    scope = 'Actual TickGoop, receive/drain, queue and sequence reset statements from ClearGoopState, capture journal, wire codec and native-adapter aging. Full floor reset, Unity storage, transport and issue860 interleaved removal are not run here.' } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
exit $runExit
