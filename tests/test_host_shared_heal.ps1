#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$SourceCommit,
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [switch]$ExpectBaselineFailure
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$PSNativeCommandUseErrorActionPreference = $false
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct TEMP child.'
}
$ancestor = Get-Item -LiteralPath $tempRoot
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output ancestor is a reparse point.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$createdOwner = (Get-Acl -LiteralPath $Out).Owner
$generated = [Collections.Generic.List[string]]::new()
$process = $null
$result = [ordered]@{
    issue = 1610; sourceCommit = $SourceCommit; sourceRoot = $SourceRoot; status = 'incomplete'
    compilerExit = $null; testExit = $null; stage = 'prepare'; checks = 0; failures = 0
    nativeUnity = $false; window = 'NOT_USED'; cleanup = 'pending'
    boundary = 'Real heal prefix, managed-heal admission, complete active request/result/receipt and answer-cache methods. Native orange branch and healing statements after GetHealingAmount execute against CLR authority boundaries. Resource flags are setup matching read-only id485 findings. Native consumption/cooldown, revive/buff side effects, VFX/audio, Harmony, Unity health/stat implementation, Steam and live play are not validated.'
}
try {
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}
$utf8 = [Text.UTF8Encoding]::new($false)
function Read-Source([string]$relative) {
    if (-not $SourceCommit) { return [IO.File]::ReadAllText((Join-Path $SourceRoot $relative)) }
    $lines = & git -C $SourceRoot show "${SourceCommit}:$relative" 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $relative" }
    return $lines -join "`n"
}
function Syntax-Root([string]$text) {
    return [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
}
function Source-Members($root, [string]$owner, [string]$name) {
    return @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq $owner -and
        (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
    })
}
function Write-Generated([string]$name, [string]$text) {
    $path = Join-Path $Out $name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $text, $utf8)
    return $path
}
$tokens = $null
$parseErrors = $null
$authorityRunner = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'test_active_item_authority.ps1'), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw 'Existing authority runner cannot be parsed.' }
$maps = @($authorityRunner.FindAll({ param($node)
    $node -is [Management.Automation.Language.HashtableAst] -and
    $node.Extent.Text.Contains("'EtgMultiplayerActiveEffects.cs' = @(")
}, $true))
if ($maps.Count -ne 1) { throw 'Expected one existing authority member selection.' }
$members = $maps[0].SafeGetValue()
$members['EtgMultiplayerActiveEffects.cs'] += @('ActiveItemHealPrefix', 'LocalOwnerForActiveItem')
$pieces = [Collections.Generic.List[string]]::new()
foreach ($file in ($members.Keys | Sort-Object)) {
    $root = Syntax-Root (Read-Source ('src/' + $file))
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($selection in $members[$file]) {
        $name = $selection.TrimStart('?')
        $nodes = @(Source-Members $root 'EtgMultiplayerPlugin' $name)
        if (-not $nodes.Count -and -not $selection.StartsWith('?')) { throw "Missing product member: $file/$name" }
        foreach ($node in $nodes) {
            if ($seen.Add($node.SpanStart)) { $pieces.Add($node.ToString()) }
        }
    }
}
$root = Syntax-Root (Read-Source 'src/EtgMultiplayerActiveEffects.cs')
$managed = @(Source-Members $root 'EtgMultiplayerPlugin' 'IsManagedActiveProfile')[0]
$healBranch = @($managed.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq 'profile == ActiveProfileHeal'
})
if ($healBranch.Count -ne 1) { throw 'Expected the real managed-heal admission branch.' }
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ActiveItemAuthorityTests.cs'))
$fixtureRoot = Syntax-Root $fixture
$oldManaged = @(Source-Members $fixtureRoot 'EtgMultiplayerPlugin' 'IsManagedActiveProfile')[0]
$fixture = $fixture.Replace($oldManaged.ToString(),
    'private bool IsManagedActiveProfile(PlayerItem item, byte profile) {' + $healBranch[0].ToString() + 'return false;}')
foreach ($name in @('PlayerItem', 'HealPlayerItem', 'PlayerController', 'GameManager', 'HealthHaver')) {
    $fixture = [regex]::Replace($fixture, "\bpublic class $name\b", "public partial class $name")
}
$fixture = $fixture.Replace('public struct Vector3', 'public partial struct Vector3')
$fixtureRoot = Syntax-Root $fixture
$oldHealing = @(Source-Members $fixtureRoot 'HealthHaver' 'ApplyHealing')[0]
$fixture = $fixture.Replace($oldHealing.ToString(),
    'public void ApplyHealing(float amount) { healed += amount; Health = Math.Min(maximum, Health + amount); }')
$oldRecalculate = @(Source-Members $fixtureRoot 'PlayerStatsComponent' 'RecalculateStats')[0]
$fixture = $fixture.Replace($oldRecalculate.ToString(),
    'public void RecalculateStats(PlayerController player) { recalculations++; player.healthHaver.maximum = 3f; foreach (StatModifier modifier in player.ownerlessStatModifiers) if (modifier.statToBoost == PlayerStats.StatType.Health) player.healthHaver.maximum += modifier.amount; }')
$revision = [regex]::Match((Read-Source 'src/EtgMultiplayerProtocol.cs'), 'const byte Revision\s*=\s*(\d+)')
if (-not $revision.Success) { throw 'Wire revision unavailable.' }
$fixture = [regex]::Replace($fixture, '/\*REVISION\*/\d+', $revision.Groups[1].Value)
$sources = @(Write-Generated 'AuthorityBoundaries.cs' $fixture)
$sources += Write-Generated 'Product.cs' ('using System;using System.Collections;using System.Collections.Generic;using UnityEngine;' +
    'namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}')
$nativeSyntax = Syntax-Root ([IO.File]::ReadAllText((Join-Path $NativeRoot 'HealPlayerItem.cs')))
$nativeEffect = @(Source-Members $nativeSyntax 'HealPlayerItem' 'DoEffect')[0]
$nativeAmount = @(Source-Members $nativeSyntax 'HealPlayerItem' 'GetHealingAmount')[0]
$healingStatements = [Collections.Generic.List[string]]::new()
$include = $false
foreach ($statement in $nativeEffect.Body.Statements) {
    if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $statement.Condition.ToString() -ceq 'IsOrange') { $healingStatements.Add($statement.ToString()) }
    if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $statement.Declaration.Variables.Identifier.ValueText -ccontains 'num') { $include = $true }
    if ($include) { $healingStatements.Add($statement.ToString()) }
}
if (-not $include) { throw 'Native plain-heal statements unavailable.' }
$sources += Write-Generated 'NativePlainHeal.cs' ('using UnityEngine; public partial class HealPlayerItem {' +
    $nativeAmount.ToString() + ' public void ReviewNativeHeal(PlayerController user) {' +
    ($healingStatements -join "`n") + '}}')
$sources += Join-Path $PSScriptRoot 'HostSharedHealTests.cs'
$defines = 'ACTIVE_ITEM_RETIREMENT_WINDOW'
if ($pieces -match 'private int ActiveItemWireId\(') {
    $defines += ';INSTALLED_PICKUP_FIXTURE'
    $sources += Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs'
    foreach ($name in 'CompatWireMap','CompatCatalogHello','CompatPickups') {
        $sources += Write-Generated "$name.cs" (Read-Source "src/EtgMultiplayer$name.cs")
    }
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$executable = Join-Path $Out 'HostSharedHealTests.exe'
$generated.Add($executable)
$result.stage = 'compile'
$compileOutput = & (Join-Path $framework 'csc.exe') /nologo /noconfig /utf8output /codepage:65001 /langversion:5 `
    "/define:$defines" /main:HostSharedHealEntry "/out:$executable" `
    "/reference:$(Join-Path $framework 'System.dll')" "/reference:$(Join-Path $framework 'System.Core.dll')" $sources 2>&1
$compileExit = $LASTEXITCODE
$result.compilerExit = $compileExit
[IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compileOutput, $utf8)
if ($compileExit -ne 0) { $compileOutput | Write-Output; throw 'Host shared-heal fixture compilation failed.' }
$result.stage = 'execute'
$process = Start-Process -FilePath $executable -WorkingDirectory $Out -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $Out 'stdout.log') -RedirectStandardError (Join-Path $Out 'stderr.log')
if (-not $process.WaitForExit(30000)) { $process.Kill(); $process.WaitForExit(); throw 'Fixture timed out.' }
$process.WaitForExit()
$result.testExit = $process.ExitCode
$stdout = [IO.File]::ReadAllText((Join-Path $Out 'stdout.log'))
$stdout | Write-Output
Get-Content -LiteralPath (Join-Path $Out 'stderr.log')
$summary = [regex]::Matches($stdout, '(?m)^RESULT checks=(\d+) failures=(\d+)\r?$')
if ($summary.Count -ne 1) { throw 'Fixture did not finish.' }
$result.checks = [int]$summary[0].Groups[1].Value
$result.failures = [int]$summary[0].Groups[2].Value
if ($ExpectBaselineFailure) {
    $missingHostResult = $stdout -match '(?m)^FAIL host-use-notifies-both-clients\r?$' -and
        $stdout -match '(?m)^FAIL host-result-receipted\r?$'
    $wrongOrangeOwner = $stdout -match '(?m)^PASS host-use-notifies-both-clients\r?$' -and
        $stdout -match '(?m)^PASS host-result-receipted\r?$' -and
        $stdout -match '(?m)^FAIL orange-maximum-only-user-owner-0-body-1\r?$'
    if ($process.ExitCode -ne 1 -or -not ($missingHostResult -or $wrongOrangeOwner)) {
        throw 'Baseline did not fail the host-delivery or orange-ownership controls.'
    }
    $result.status = 'baseline-detected'
} else {
    if ($process.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Host shared-heal regression failed.' }
    $result.status = 'passed'
}
$result.stage = 'finished'
} catch {
    $result.status = 'failed'
    $result.error = $_.Exception.Message
    Write-Output $result.error
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $Out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup ancestor is a reparse point.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $Out).Owner -cne $createdOwner) { throw 'Output owner changed.' }
        if ($null -ne $process -and -not $process.HasExited) { throw 'Owned fixture process is still active.' }
        $active = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($active.Count) { throw 'Output has active consumers.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path
            if ($item.PSIsContainer -or $item.DirectoryName -ine $Out -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -cne $createdOwner) {
                throw 'Generated output location or owner changed.'
            }
            Remove-Item -LiteralPath $path
        }
        $result.cleanup = 'Generated C# and executable removed; logs and result retained.'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        $result.status = 'failed'
    }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
}
if ($result.status -notin @('passed', 'baseline-detected')) { exit 1 }
