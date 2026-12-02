param(
    [Alias('SourceDirectory')][string]$Source = '',
    [Alias('OutputDirectory')][Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$RoslynDirectory,
    [string]$NativeSourceDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [ValidateSet('None', 'same-selected-early-return')][string]$NegativeControl = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
if (Test-Path -LiteralPath (Join-Path $Source 'src')) { $Source = Join-Path $Source 'src' }
$fixture = Join-Path $PSScriptRoot 'RecoveryCharacterCostTests.cs'
$NativeSourceDirectory = (Resolve-Path -LiteralPath $NativeSourceDirectory).Path
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [string]::Equals([IO.Path]::GetDirectoryName($Out), $tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetFileName($Out) -notlike 'etgm-resume494-*') {
    throw 'Output must be a new TEMP direct child named etgm-resume494-*.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).Owner
$outputChain = [Collections.Generic.List[object]]::new()
$directory = Get-Item -LiteralPath $Out -Force
while ($null -ne $directory) {
    if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Output directory chain contains a reparse point: $($directory.FullName)"
    }
    $outputChain.Add([pscustomobject]@{ path = $directory.FullName;
        owner = (Get-Acl -LiteralPath $directory.FullName).Owner })
    $directory = $directory.Parent
}
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; fixture = $fixture; nativeExecution = $false;
    nativeSource = $NativeSourceDirectory; negativeControl = $NegativeControl;
    outputOwner = $outputOwner;
    boundary = 'Actual recovery selectors and fee scope composed with full native OnSelectedCharacter, HandleInputDelay, PlayerCharacterChanged, CanBeSelected and OnSelectedCharacterCallback. Unity prefab creation, first-MoveNext coroutine scheduling, input, camera/UI, physics, prerequisites and stats storage are finite stand-ins; no native runtime or full HandleCharacterSelect loop.' }
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $RoslynDirectory ($assemblyName + '.dll'))
    }
    $members = @{
        'EtgMultiplayerReconnect.cs' = @('recoveryFlagSearchFoyer', 'recoveryFlagSearchJournal', 'recoveryFlagSearchAt',
            'RecoveredCharacterFlag', 'SelectRecoveredCharacter', 'StartRecoveryCharacterSelection')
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
                (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $memberName) -or
                    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)) -and
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
            })
            if ($nodes.Count -ne 1) { throw "Expected one member: $fileName $memberName" }
            $declaration = $nodes[0].ToFullString()
            if ($NegativeControl -eq 'same-selected-early-return' -and $memberName -eq 'SelectRecoveredCharacter') {
                $anchor = 'FoyerCharacterSelectFlag selected = Foyer.Instance.CurrentSelectedCharacterFlag;'
                if ([regex]::Matches($declaration, [regex]::Escape($anchor)).Count -ne 1) {
                    throw 'Negative-control insertion point is not unique.'
                }
                $declaration = $declaration.Replace($anchor, $anchor + "`n            if (selected == saved) return;")
                $result.mutation = 'Reintroduced selected == saved return in extracted SelectRecoveredCharacter.'
            }
            $declarations.Add($declaration)
            $locations.Add([ordered]@{ file = $fileName; member = $memberName;
                line = $tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1 })
        }
    }
    $generated = 'using System; using System.Collections.Generic; using UnityEngine; '
    $generated += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + "`n"
    $generated += ($declarations -join "`n") + "`n} }"
    $sourceOutput = Join-Path $Out 'RecoveryCharacterCostProduct.cs'
    [IO.File]::WriteAllText($sourceOutput, $generated, [Text.UTF8Encoding]::new($false))
    $nativeMembers = @{
        'Foyer' = @('OnSelectedCharacter', 'HandleInputDelay', 'PlayerCharacterChanged')
        'FoyerCharacterSelectFlag' = @('CanBeSelected', 'OnSelectedCharacterCallback')
    }
    $nativeGenerated = 'using System; using System.Collections; using UnityEngine;' + "`n"
    foreach ($className in ($nativeMembers.Keys | Sort-Object)) {
        $nativeFile = Join-Path $NativeSourceDirectory ($className + '.cs')
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($nativeFile))
        $root = $tree.GetRoot()
        $nativeGenerated += 'public sealed partial class ' + $className + " {`n"
        foreach ($memberName in $nativeMembers[$className]) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq $memberName -and
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -ceq $className
            })
            if ($nodes.Count -ne 1) { throw "Expected one native member: $className $memberName" }
            $nativeGenerated += $nodes[0].ToFullString() + "`n"
            $locations.Add([ordered]@{ file = $nativeFile; member = $memberName;
                line = $tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1 })
        }
        $nativeGenerated += "}`n"
    }
    $nativeOutput = Join-Path $Out 'RecoveryCharacterCostNative.cs'
    [IO.File]::WriteAllText($nativeOutput, $nativeGenerated, [Text.UTF8Encoding]::new($false))
    $result.members = $locations
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'RecoveryCharacterCostTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/reference:System.dll', '/reference:System.Core.dll',
        "/out:$executable", $sourceOutput, $nativeOutput, $fixture)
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
        'existing-player-is-not-reselected',
        'main-menu-selector-waits', 'host-selector-restores-gunslinger-without-new-balance-gate',
        'in-flight-selection-without-player-does-not-reenter', 'missing-journal-does-not-submit-highlight',
        'different-highlight-restores-saved-player', 'same-highlight-alternate-not-granted',
        'shared-client-host-selector-restores-eevee-without-fee', 'host-locked-character-not-granted',
        'locked-gunslinger-checkpoint-must-match-character', 'client-cannot-use-host-locked-gunslinger-exception',
        'matching-host-checkpoint-retains-locked-gunslinger-exception',
        'normal-selection-eevee-fee-remains-five', 'normal-selection-gunslinger-fee-remains-seven',
        'normal-low-balance-eevee-still-unselectable', 'normal-low-balance-gunslinger-still-unselectable',
        'normal-core-character-still-free', 'fee-markers-restored-before-next-coroutine-segment',
        'fee-scope-does-not-change-other-character-flag')
    foreach ($character in @('Eevee', 'Gunslinger', 'Pilot')) {
        foreach ($prefix in @('highlight-alone-has-no-player', 'same-highlight-restores-saved-player',
            'same-highlight-restores-without-fee-or-balance-gate', 'same-highlight-native-first-segment-complete',
            'same-highlight-repeat-before-yield-keeps-player', 'same-highlight-repeat-after-yield-keeps-player')) {
            $expected += $prefix + '-' + $character
        }
    }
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
    $result.status = 'FAIL'
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result.cleanup = @()
    # The owned compiler and test executable are foreground calls; cleanup runs after they return.
    try {
        foreach ($entry in $outputChain) {
            $directory = Get-Item -LiteralPath $entry.path -Force
            if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                (Get-Acl -LiteralPath $entry.path).Owner -ne $entry.owner) {
                throw "Output directory chain changed; generated files retained: $($entry.path)"
            }
        }
        foreach ($name in @('RecoveryCharacterCostProduct.cs', 'RecoveryCharacterCostNative.cs', 'RecoveryCharacterCostTests.exe')) {
            $generatedPath = Join-Path $Out $name
            if (Test-Path -LiteralPath $generatedPath) {
                $leaf = Get-Item -LiteralPath $generatedPath -Force
                if (($leaf.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                    (Get-Acl -LiteralPath $generatedPath).Owner -ne $outputOwner) {
                    throw "Generated file ownership or reparse check failed; retained: $generatedPath"
                }
                Remove-Item -LiteralPath $generatedPath -Force -Confirm:$false
                $result.cleanup += $name
            }
        }
    }
    catch {
        $result.cleanupFailure = $_.Exception.Message
        throw
    }
    finally {
        $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
}
