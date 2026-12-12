#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'skip-leave', 'skip-start', 'keep-registry', 'keep-order',
        'keep-resolved-tokens', 'keep-resolved-order', 'keep-packets', 'keep-packet-order', 'floor-clears-host')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
$cursor = $output
while ($cursor) {
    if ((Test-Path -LiteralPath $cursor) -and
        ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $cursor"
    }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Read-Type([string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($types.Count -ne 1) { throw "Product type missing or ambiguous: $Path" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $members[0]
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) {
        throw "Mutation target missing or ambiguous: $Before"
    }
    return $Text.Replace($Before, $After)
}
function Clear-Projection($Method, [string[]]$Expressions) {
    $statements = @($Method.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.Expression.ToString() -cin $Expressions
    })
    if ($statements.Count -ne $Expressions.Count) { throw "Cleanup projection changed: $($Method.Identifier.ValueText)" }
    return 'private void ' + $Method.Identifier.ValueText + '() {' +
        (($statements | ForEach-Object { $_.ToString() }) -join "`n") + '}'
}

$environmentType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerEnvironment.cs')
$modType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs')
$environmentNames = @(
    'EnvironmentState', 'ComputeEnvironmentId', 'PublishEnvironmentState', 'BuildEnvironmentStatePacket', 'HandleEnvironmentState',
    'TryReplayEnvironmentState', 'EnvironmentReplayAllowed', 'DeferEnvironmentReplay',
    'EnvironmentReplayEpisodeExhausted', 'EnvironmentReplayEpisodeClear', 'ClearPendingEnvironmentReplay',
    'DrainEnvironmentReplays', 'ChestOpenPrefix', 'ChestOpenPostfix', 'OpenChestForClient',
    'TryReplayChestOpen', 'EnvironmentRequestAnswersWithoutWork', 'ReplyEnvironmentTerminalState',
    'ApplyEnvironmentRequest', 'MajorBreakPrefix', 'MajorBreakPostfix'
)
$members = [ordered]@{}
foreach ($name in $environmentNames) { $members[$name] = (Read-Member $environmentType $name).ToString() }
foreach ($name in @('StartSession', 'ResetLocalSessionState')) {
    $members[$name] = (Read-Member $modType $name).ToString()
}
$members['ClearEnemies'] = Clear-Projection (Read-Member $modType 'ClearEnemies') @('ClearEnvironmentState()')
$members['ClearEnvironmentState'] = Clear-Projection (Read-Member $environmentType 'ClearEnvironmentState') @(
    'ClearChestCarrySources()', 'environmentStates.Clear()'
)
$curseType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerCursePots.cs')
$members['EnvironmentCursePot'] = (Read-Member $curseType 'EnvironmentCursePot').ToString()
$birthType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerBossRewardChest.cs')
$members['BossRewardChestPacketSize'] = (Read-Member $birthType 'BossRewardChestPacketSize').ToString()
$shrineRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerShrineRules.cs'))).GetRoot()
$birthResult = @($shrineRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'ShrineChestResult'
})
if ($birthResult.Count -ne 1) { throw 'SHRINE_CHEST_RESULT_SHAPE' }
$carrySource = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerChestCarrySource.cs'))
$mutations = @{
    'skip-leave' = @('ResetLocalSessionState', 'ClearHostChestCarries();', ';', 'leave clears host registry')
    'skip-start' = @('StartSession', 'ClearHostChestCarries();', ';', 'start clears host registry')
    'keep-registry' = @('', 'hostChestCarries.Clear();', ';', 'leave clears host registry')
    'keep-order' = @('', 'hostChestCarryOrder.Clear();', ';', 'leave clears host registry order')
    'keep-resolved-tokens' = @('', 'hostCarryResolvedTokens.Clear();', ';', 'leave clears resolved tokens')
    'keep-resolved-order' = @('', 'hostCarryResolvedOrder.Clear();', ';', 'leave clears resolved token order')
    'keep-packets' = @('', 'hostCarryResolvePackets.Clear();', ';', 'leave clears resolve packets')
    'keep-packet-order' = @('', 'hostCarryResolvePacketOrder.Clear();', ';', 'leave clears resolve packet order')
    'floor-clears-host' = @('', 'private void ClearChestCarrySources()',
        "private void ClearChestCarrySources() { ClearHostChestCarries(); ClearChestCarrySourcesCore(); }`n        private void ClearChestCarrySourcesCore()",
        'ordinary floor clear retains local and remote registrations')
}
$expectedFailure = ''
if ($NegativeControl -ne 'none') {
    $mutation = $mutations[$NegativeControl]
    $expectedFailure = $mutation[3]
    if ($mutation[0]) {
        $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
    } else {
        $carrySource = Replace-Once $carrySource $mutation[1] $mutation[2]
    }
}
$fixture = Replace-Once ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChestSourceRetirementTests.cs'))) `
    'public class GameManager' 'public partial class GameManager'
$null = New-Item -ItemType Directory -Path $output
$generatedPath = Join-Path $output 'SessionMethods.cs'
$fixturePath = Join-Path $output 'ChestSourceRetirementFixture.cs'
$sourcePath = Join-Path $output 'EtgMultiplayerChestCarrySource.cs'
[IO.File]::WriteAllText($generatedPath,
    "using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; using HarmonyLib;`n" +
    "namespace EtgMultiplayer {`n" + $birthResult[0].ToFullString() + "`npublic partial class EtgMultiplayerPlugin {`n" +
    ($members.Values -join "`n") + "`n} }`n")
[IO.File]::WriteAllText($fixturePath, $fixture)
[IO.File]::WriteAllText($sourcePath, $carrySource)
$executable = Join-Path $output 'ChestCarrySessionResetTests.exe'
$compilePaths = @(
    $fixturePath, $generatedPath, $sourcePath, (Join-Path $PSScriptRoot 'ChestCarrySessionResetTests.cs')
)
foreach ($name in @('ChestCarry', 'ChestCarryWire', 'TransactionLedger', 'Protocol', 'ReliableStream', 'TorchWire', 'LobbyRules', 'ProjectileWire')) {
    $compilePaths += Join-Path $SourceDirectory ('EtgMultiplayer' + $name + '.cs')
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compileOutput = @(& $compiler -nologo -utf8output -langversion:5 -target:exe `
    -main:EtgMultiplayer.ChestCarrySessionResetEntry "-out:$executable" @compilePaths 2>&1)
$compileExit = $LASTEXITCODE
$compileOutput | ForEach-Object { Write-Output $_ }
$executionOutput = @()
$executionExit = $null
if ($compileExit -eq 0) {
    $executionOutput = @(& $executable 2>&1)
    $executionExit = $LASTEXITCODE
    $executionOutput | ForEach-Object { Write-Output $_ }
}
$verdict = [regex]::Match(($executionOutput -join "`n"), 'CHEST_SESSION checks=(\d+) failures=(\d+)')
$passed = $compileExit -eq 0 -and $verdict.Success -and $executionExit -eq 0
if ($NegativeControl -ne 'none') {
    $passed = $compileExit -eq 0 -and $verdict.Success -and $executionExit -eq 1 -and
        $executionOutput -ccontains ('FAIL ' + $expectedFailure)
}
$result = [ordered]@{
    issue = 1191
    sourceDirectory = $SourceDirectory
    negativeControl = $NegativeControl
    compilerExit = $compileExit
    compilerOutput = @($compileOutput | ForEach-Object { "$_" })
    executionExit = $executionExit
    checks = $(if ($verdict.Success) { [int]$verdict.Groups[1].Value } else { $null })
    failures = $(if ($verdict.Success) { [int]$verdict.Groups[2].Value } else { $null })
    output = @($executionOutput | ForEach-Object { "$_" })
    expectedFailure = $expectedFailure
    passed = $passed
    nativeExecuted = $false
    window = 'NOT_USED'
    bossBirthBoundary = 'Birth replay rejects birth-bearing states; spawning query is a false endpoint for non-Boss cases. No boss reward birth acceptance.'
    boundary = 'Full StartSession and ResetLocalSessionState execute with unrelated session, recovery, combat, NPC, seed and game services as explicit endpoints. Complete ChestCarry/ChestCarrySource, wire and ledger product files execute. Existing source-retirement world fixture is reused with only GameManager made partial in the generated copy. Named AST projections retain ClearEnemies -> ClearEnvironmentState -> ClearChestCarrySources plus environmentStates.Clear; no other world cleanup executes. Real product registration and plan methods create local/remote carries and placement histories, then exercise leave, ordinary/native-restart starts, a higher new-run floor, reused remote tokens and ordinary next-floor consumption/resend. Inventory/scene lifetime, Unity, native restart/restore, transport, Steam, Wwise and complete recovery are not accepted. Negative controls modify only generated members/source; compile failures and missing named behavioral failures never count as caught controls.'
}
[IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 5) + "`n")
if ($compileExit -ne 0 -or -not $verdict.Success) { exit 2 }
if ($passed) { exit 0 }
exit 1
