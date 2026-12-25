#requires -Version 7.0
using namespace System.Management.Automation.Language
param(
    [string]$SourceRoot = ((Join-Path $PSScriptRoot '../../..')),
    [switch]$NegativeControls
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path 'src'
if (!(Get-ChildItem -LiteralPath $src -Recurse -File -Filter 'EtgMultiplayerCompatChestReconnect.cs')) {
    $pickupsFile = (Get-ChildItem -LiteralPath $src -Recurse -File -Filter 'EtgMultiplayerCompatPickups.cs').FullName
    $fixture = Join-Path $PSScriptRoot 'CompatChestReconnectTests.cs'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path ([IO.Path]::GetTempPath()) ("chest-baseline-$([guid]::NewGuid()).exe")
    try {
        & $compiler /nologo /langversion:5 /codepage:65001 /nowarn:0649 /define:BASELINE_NO_PR23 /target:exe "/out:$exe" $pickupsFile $fixture
        if ($LASTEXITCODE) { throw "Baseline fixture compile failed: $LASTEXITCODE" }
        & $exe
        throw 'FAIL baseline lacks chest reconnect'
    } finally {
        [IO.File]::Delete($exe)
    }
}

$m6 = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../World/test_m6_chest_volley.ps1'))
$runChest = $null
$setup = foreach ($statement in [scriptblock]::Create($m6).Ast.EndBlock.Statements) {
    if ($statement -is [AssignmentStatementAst] -and $statement.Left.Extent.Text -cin '$root','$src') { continue }
    if ($statement -is [PipelineAst]) {
        $command = $statement.PipelineElements[0]
        if ($command -is [CommandAst] -and $command.GetCommandName() -ceq 'Run-M6') {
            if ($command.CommandElements[1].Value -ceq 'Chest') { $runChest = [scriptblock]::Create($statement.Extent.Text) }
            break
        }
    }
    $statement.Extent.Text
}
if (!$runChest) { throw 'Missing M6 chest projection' }
. ([scriptblock]::Create($setup -join "`n"))

$floors = Resolve-Source 'EtgMultiplayerFloors.cs'
$wiring = @(
    @{ Sources = $trees.env,$trees.scene,$trees.views; Calls = 'NotifyCompatChestReconnectOpenChanged','HandleCompatChestReconnectSnapshot','ClearCompatChestReconnectState' }
    @{ Sources = (Parse-M6 ([IO.File]::ReadAllText($floors)) $floors); Calls = 'ReplayCompatChestReconnectSnapshotsTo' }
)
foreach ($group in $wiring) {
    $calls = foreach ($tree in $group.Sources) {
        foreach ($node in $tree.GetRoot().DescendantNodes()) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { $node.Expression.ToString().Split('.')[-1] }
        }
    }
    foreach ($required in $group.Calls) {
        if ($required -cnotin $calls) { throw "FAIL thin-wiring-missing: $required" }
    }
}
$magic = Members-M6 reconnectTest 'Magic' WireProtocol
$wire = (Members-M6 protocol 'Magic CompatibilityRevision' WireProtocol) -join "`n"
$trees.reconnectTest = Parse-M6 ($trees.reconnectTest.ToString().Replace($magic, $wire)) $files.reconnectTest
& $runChest

if ($NegativeControls) {
    $productText = $trees.reconnect.ToString()
    foreach ($control in @(
        @('replay-open-anim',
          'return ApplyStaticClipFrame(target, openAnim, true);',
          'target.spriteAnimator.Play(openAnim); return ApplyStaticClipFrame(target, openAnim, true);',
          'FAIL reconnect-open-custom-chest-silent-terminal'),
        @('skip-floor-boundary-check',
          'msg.FloorGeneration != port.ClientFloor', 'false',
          'FAIL reject-old-floor-snapshot-on-new-floor'),
        @('extra-loot-roll',
          'if (target.spriteAnimator != null) target.spriteAnimator.Stop();',
          'if (target.spriteAnimator != null) target.spriteAnimator.Stop(); target.DetermineContents();',
          'FAIL late-join-closed-custom-chest')
    )) {
        if ([regex]::Matches($productText, [regex]::Escape($control[1])).Count -ne 1) { throw "Expected one mutation site: $($control[0])" }
        $trees.reconnect = Parse-M6 ($productText.Replace($control[1], $control[2])) $files.reconnect
        $output = [IO.StringWriter]::new()
        $original = [Console]::Out
        try {
            [Console]::SetOut($output)
            & $runChest
            throw "Negative control passed: $($control[0])"
        } catch {
            if ($_.Exception.Message -cne 'Chest failed') { throw }
        } finally {
            [Console]::SetOut($original)
        }
        if (($output.ToString() -split '\r?\n') -cnotcontains $control[3]) { throw "Wrong failure for $($control[0]): $output" }
        Write-Host "CONTROL caught: $($control[0]) ($($control[3]))"
    }
}
