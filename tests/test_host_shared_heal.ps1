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
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw 'Use a fresh output directory.' }
$null = New-Item -ItemType Directory -Path $Out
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
foreach ($name in @('PlayerItem', 'HealPlayerItem', 'PlayerController', 'GameManager')) {
    $fixture = [regex]::Replace($fixture, "\bpublic class $name\b", "public partial class $name")
}
$revision = [regex]::Match((Read-Source 'src/EtgMultiplayerProtocol.cs'), 'const byte Revision\s*=\s*(\d+)')
if (-not $revision.Success) { throw 'Wire revision unavailable.' }
$fixture = [regex]::Replace($fixture, '/\*REVISION\*/\d+', $revision.Groups[1].Value)
$sources = @(Write-Generated 'AuthorityBoundaries.cs' $fixture)
$sources += Write-Generated 'Product.cs' ('using System;using System.Collections;using System.Collections.Generic;using UnityEngine;' +
    'namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}')
$nativeRoot = Syntax-Root ([IO.File]::ReadAllText((Join-Path $NativeRoot 'HealPlayerItem.cs')))
$nativeEffect = @(Source-Members $nativeRoot 'HealPlayerItem' 'DoEffect')[0]
$nativeAmount = @(Source-Members $nativeRoot 'HealPlayerItem' 'GetHealingAmount')[0]
$healingStatements = [Collections.Generic.List[string]]::new()
$include = $false
foreach ($statement in $nativeEffect.Body.Statements) {
    if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $statement.Declaration.Variables.Identifier.ValueText -ccontains 'num') { $include = $true }
    if ($include) { $healingStatements.Add($statement.ToString()) }
}
if (-not $include) { throw 'Native plain-heal statements unavailable.' }
$sources += Write-Generated 'NativePlainHeal.cs' ('using UnityEngine; public partial class HealPlayerItem {' +
    $nativeAmount.ToString() + ' public void ReviewNativeHeal(PlayerController user) {' +
    ($healingStatements -join "`n") + '}}')
$sources += Join-Path $PSScriptRoot 'HostSharedHealTests.cs'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$executable = Join-Path $Out 'HostSharedHealTests.exe'
$compileOutput = & (Join-Path $framework 'csc.exe') /nologo /noconfig /utf8output /codepage:65001 /langversion:5 `
    /define:ACTIVE_ITEM_RETIREMENT_WINDOW /main:HostSharedHealEntry "/out:$executable" `
    "/reference:$(Join-Path $framework 'System.dll')" "/reference:$(Join-Path $framework 'System.Core.dll')" $sources 2>&1
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compileOutput, $utf8)
if ($compileExit -ne 0) { $compileOutput | Write-Output; throw 'Host shared-heal fixture compilation failed.' }
$process = Start-Process -FilePath $executable -WorkingDirectory $Out -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $Out 'stdout.log') -RedirectStandardError (Join-Path $Out 'stderr.log')
if (-not $process.WaitForExit(30000)) { $process.Kill(); $process.WaitForExit(); throw 'Fixture timed out.' }
$process.WaitForExit()
$stdout = [IO.File]::ReadAllText((Join-Path $Out 'stdout.log'))
$stdout | Write-Output
Get-Content -LiteralPath (Join-Path $Out 'stderr.log')
[ordered]@{
    issue = 1610; sourceCommit = $SourceCommit; sourceRoot = $SourceRoot; exit = $process.ExitCode
    nativeUnity = $false; window = 'NOT_USED'; cleanup = 'Retained for independent executor review.'
    boundary = 'Real heal prefix, managed-heal admission, complete active request/result/receipt and answer-cache methods. Native plain-healing statements after GetHealingAmount execute against existing CLR authority boundaries. Inventory resource flags, native consumption/cooldown, orange/revive/buff side effects, VFX/audio, Harmony, Unity health clamping, Steam and live play are not validated.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
if ($ExpectBaselineFailure) {
    if ($process.ExitCode -ne 1 -or $stdout -notmatch '(?m)^FAIL host-use-notifies-both-clients\r?$' -or
        $stdout -notmatch '(?m)^FAIL host-result-receipted\r?$') { throw 'Baseline did not fail both named controls.' }
    exit 0
}
exit $process.ExitCode
