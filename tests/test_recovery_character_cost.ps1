param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$RoslynDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false;
    boundary = 'Actual recovery selectors and fee scope; native character creation, coroutine dispatch, fee callback and stats are stand-ins.' }
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $RoslynDirectory ($assemblyName + '.dll'))
    }
    $members = @{
        'EtgMultiplayerReconnect.cs' = @('RecoveredCharacterFlag', 'SelectRecoveredCharacter', 'StartRecoveryCharacterSelection')
        'EtgMultiplayerHostContinuation.cs' = @('SelectCheckpointCharacter')
    }
    $declarations = [Collections.Generic.List[string]]::new()
    $locations = [Collections.Generic.List[object]]::new()
    foreach ($fileName in ($members.Keys | Sort-Object)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText((Join-Path $Source $fileName)))
        $root = $tree.GetRoot()
        foreach ($memberName in $members[$fileName]) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq $memberName -and
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
            })
            if ($nodes.Count -ne 1) { throw "Expected one member: $fileName $memberName" }
            $declarations.Add($nodes[0].ToFullString())
            $locations.Add([ordered]@{ file = $fileName; member = $memberName;
                line = $tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1 })
        }
    }
    $generated = 'using System; using System.Collections.Generic; using UnityEngine; '
    $generated += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + "`n"
    $generated += ($declarations -join "`n") + "`n} }"
    $sourceOutput = Join-Path $Out 'RecoveryCharacterCostProduct.cs'
    [IO.File]::WriteAllText($sourceOutput, $generated, [Text.UTF8Encoding]::new($false))
    $result.members = $locations
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'RecoveryCharacterCostTests.exe'
    $arguments = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/out:$executable", $sourceOutput, (Join-Path $PSScriptRoot 'RecoveryCharacterCostTests.cs'))
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $output = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $expected = @('unlocked-low-balance-recovery-flag-admitted', 'locked-recovery-flag-still-rejected',
        'alternate-and-foreign-recovery-flags-still-rejected', 'client-restores-low-balance-eevee-without-fee',
        'client-repeated-selector-does-not-create-or-charge-twice', 'native-first-segment-creation-and-ui-retained',
        'client-locked-character-not-granted', 'empty-foyer-waits-without-fee',
        'same-selected-client-character-retains-existing-noop', 'existing-player-is-not-reselected',
        'main-menu-selector-waits', 'host-selector-restores-gunslinger-without-new-balance-gate',
        'shared-client-host-selector-restores-eevee-without-fee', 'host-locked-character-not-granted',
        'normal-selection-eevee-fee-remains-five', 'normal-selection-gunslinger-fee-remains-seven',
        'normal-low-balance-eevee-still-unselectable', 'normal-low-balance-gunslinger-still-unselectable',
        'normal-core-character-still-free', 'fee-markers-restored-before-next-coroutine-segment',
        'fee-scope-does-not-change-other-character-flag')
    $actual = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' } | ForEach-Object { $_.ToString().Substring(5) })
    $result.checks = $actual.Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $differences = @(Compare-Object ($expected | Sort-Object) ($actual | Sort-Object))
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or
        $actual.Count -ne $expected.Count -or $differences.Count -ne 0) {
        throw 'Fixture failed; see test.log.'
    }
    $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    Write-Output ("RECOVERY_CHARACTER_COST checks={0} failures={1} out={2}" -f $result.checks, $result.failures.Count, $Out)
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
