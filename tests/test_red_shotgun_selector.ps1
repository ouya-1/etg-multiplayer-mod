#requires -Version 7.0
# Focused regression for the red shotgun selector discovery (g186, issue #36, parent #23).
#
# It does not restate the lookup: it extracts the real constants and the four real methods
# (`FindRedShotgunSource`, `FindRedShotgunSelector`, `ConfiguredSelector`, `IsRedShotgunScript`)
# from tests/RealPlayRedShotgunInstance.cs, compiles them together with the engine stand-ins in
# tests/RedShotgunSelectorTests.cs using the verified .NET Framework compiler, and runs them:
#   * the shipped shape - the original selector configured directly on a top-level ShootGunBehavior
#     - is discovered (this is what the pre-g186 group-only walk missed);
#   * the grouped shape keeps resolving with the source path it recorded before g186;
#   * a different original script is not accepted as this entry's selector;
#   * among EnemyDatabase variants that configure the same original script, only the verified red
#     shotgun man identity (name + GUID from the shipped database) is bound, and its absence is
#     refused instead of guessed;
#   * the normal default bullet is accepted by the shared bullet judgment (the original class fires
#     `new Bullet()` with no bullet type) while any other bullet type stays refused;
#   * a fail-first control compiles the same fixture against the same real text with the direct
#     branch removed, and the same input must then be missed - so the normal cases cannot pass by
#     accident.
# No game process, no Unity, no product build; the native run stays the coordinator's.
[CmdletBinding()]
param(
    [string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$script:checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Output "PASS $Message"
}
function Get-SourceLine([string]$Text, [string]$Marker) {
    $start = $Text.IndexOf($Marker, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Source marker missing: $Marker" }
    $end = $Text.IndexOf("`n", $start, [StringComparison]::Ordinal)
    if ($end -lt 0) { $end = $Text.Length }
    return $Text.Substring($start, $end - $start).TrimEnd("`r")
}

$testsRoot = $PSScriptRoot
$sourcePath = Join-Path $testsRoot 'RealPlayRedShotgunInstance.cs'
$fixturePath = Join-Path $testsRoot 'RedShotgunSelectorTests.cs'
foreach ($required in @($sourcePath, $fixturePath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing entry file: $required" }
}
$entryText = [string](Get-Content -LiteralPath $sourcePath -Raw)
$fixtureText = [string](Get-Content -LiteralPath $fixturePath -Raw)

# --- 1. Real source facts: the verified identity and both configuration shapes are in the entry.
Assert-True ($entryText -match 'RedShotgunPrefabName = "BulletShotgunMan"') `
    'the entry declares the verified red shotgun man prefab name'
Assert-True ($entryText -match 'RedShotgunEnemyGuid = "128db2f0781141bcb505d8f00f9e4d47"') `
    'the entry declares the GUID verified from the shipped EnemyDatabase asset'
Assert-True ($entryText -match 'ShootGunBehavior') `
    'the entry consults the real top-level behavior class, not only ShootBehavior'
Assert-True ($fixtureText -match 'Engine stand-ins exercise the lookup decision') `
    'the fixture states its stand-in boundary'

# --- 2. Extract the real constants and the real lookup methods (no restatement).
$constants = @(
    (Get-SourceLine $entryText 'private const string RedShotgunScriptType'),
    (Get-SourceLine $entryText 'private const string RedShotgunPrefabName'),
    (Get-SourceLine $entryText 'private const string RedShotgunEnemyGuid')
) -join "`n"
$methodsStart = $entryText.IndexOf('private static bool FindRedShotgunSource', [StringComparison]::Ordinal)
$methodsEnd = $entryText.IndexOf('// Non-spawning sandbox manager', $methodsStart, [StringComparison]::Ordinal)
Assert-True ($methodsStart -ge 0 -and $methodsEnd -gt $methodsStart) `
    'the real source carries the lookup region between its two markers'
$lookupText = $entryText.Substring($methodsStart, $methodsEnd - $methodsStart)
Assert-True ($lookupText.Contains('"AttackBehaviors[" + i + "].BulletScript"')) `
    'the extracted region really carries the direct-configuration source path'
Assert-True ($lookupText.Contains('"AttackBehaviors[" + i + "].AttackBehaviors[" + j + "].Behavior.BulletScript"')) `
    'the extracted region really carries the grouped source path'
Assert-True ($lookupText.Contains('as ShootGunBehavior') -and $lookupText.Contains('as ShootBehavior')) `
    'the extracted region consults both selector-carrying behavior classes'
Assert-True ($lookupText.Contains('RedShotgunPrefabName') -and $lookupText.Contains('RedShotgunEnemyGuid')) `
    'the extracted region really binds the verified identity'
Assert-True ($lookupText.Contains('bullet.GetType() == typeof(Bullet)')) `
    'the extracted region judges the fired bullet by the real default type'
Assert-True (-not $lookupText.Contains('DeclaringType')) `
    'the extracted region no longer requires a nested bullet type (the normal five shots pass)'

# --- 3. The fail-first control text: the same real lookup with the direct branch removed.
$branchStart = $lookupText.IndexOf('// The directly configured shape:', [StringComparison]::Ordinal)
$branchEnd = $lookupText.IndexOf('// The grouped shape, unchanged:', $branchStart, [StringComparison]::Ordinal)
Assert-True ($branchStart -ge 0 -and $branchEnd -gt $branchStart) `
    'the direct-configuration branch is bounded by its two markers'
$controlText = $lookupText.Remove($branchStart, $branchEnd - $branchStart)
Assert-True ($controlText -cne $lookupText -and -not $controlText.Contains('ConfiguredSelector(behavior)')) `
    'the fail-first control really removed the direct-configuration branch'

$runRoot = Join-Path ([IO.Path]::GetTempPath()) ('red-shotgun-selector-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $runRoot
$output = [Collections.Generic.List[string]]::new()
try {
    $generatedNew = Join-Path $runRoot 'RealPlayRedShotgunSelector.cs'
    $generatedControl = Join-Path $runRoot 'RealPlayRedShotgunSelectorControl.cs'
    $mainCases = Join-Path $runRoot 'MainCases.cs'
    $mainControl = Join-Path $runRoot 'MainControl.cs'
    [IO.File]::WriteAllText($generatedNew, @"
using System;
using System.Collections.Generic;
public sealed partial class RealPlayProbe
{
$constants
$lookupText
}
"@)
    [IO.File]::WriteAllText($generatedControl, @"
using System;
using System.Collections.Generic;
public sealed partial class RealPlayProbe
{
$constants
$controlText
}
"@)
    [IO.File]::WriteAllText($mainCases, @'
public sealed partial class RealPlayProbe
{
    public static int Main() { return RunRedShotgunSelectorCases(); }
}
'@)
    [IO.File]::WriteAllText($mainControl, @'
public sealed partial class RealPlayProbe
{
    public static int Main() { return RunRedShotgunSelectorControl(); }
}
'@)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    Assert-True (Test-Path -LiteralPath $csc -PathType Leaf) 'the verified .NET Framework compiler is available'
    $newExe = Join-Path $runRoot 'RedShotgunSelectorCases.exe'
    $controlExe = Join-Path $runRoot 'RedShotgunSelectorControl.exe'
    $compileNew = & $csc '-nologo' '-codepage:65001' '-langversion:5' '-target:exe' "-out:$newExe" `
        '-r:System.dll' $generatedNew $fixturePath $mainCases 2>&1 | Out-String
    $compileNewExit = $LASTEXITCODE
    Write-Output ("csc-new: " + ($compileNew -replace '\s+', ' ').Trim())
    Assert-True ($compileNewExit -eq 0) 'the extracted real lookup compiles with the fixture'
    $compileControl = & $csc '-nologo' '-codepage:65001' '-langversion:5' '-target:exe' "-out:$controlExe" `
        '-r:System.dll' $generatedControl $fixturePath $mainControl 2>&1 | Out-String
    $compileControlExit = $LASTEXITCODE
    Write-Output ("csc-control: " + ($compileControl -replace '\s+', ' ').Trim())
    Assert-True ($compileControlExit -eq 0) 'the fail-first control text compiles with the same fixture'
    $runCases = & $newExe 2>&1 | Out-String
    $casesExit = $LASTEXITCODE
    $output.Add('--- normal cases ---')
    $output.Add($runCases.TrimEnd())
    Write-Output ("cases: " + ($runCases -replace '\s+', ' ').Trim())
    Assert-True ($casesExit -eq 0 -and $runCases -match 'RED-SHOTGUN-SELECTOR checks=(\d+) failures=0') `
        'the real lookup discovers the direct configuration and keeps the grouped path'
    $runControl = & $controlExe 2>&1 | Out-String
    $controlExit = $LASTEXITCODE
    $output.Add('--- fail-first control ---')
    $output.Add($runControl.TrimEnd())
    Write-Output ("control: " + ($runControl -replace '\s+', ' ').Trim())
    Assert-True ($controlExit -eq 0 -and $runControl -match 'RED-SHOTGUN-SELECTOR-CONTROL checks=1 failures=0') `
        'without the direct branch the same input is missed'
    if ($Out) {
        $Out = [IO.Path]::GetFullPath($Out)
        if (Test-Path -LiteralPath $Out) { throw "Output already exists: $Out" }
        $null = New-Item -ItemType Directory -Path $Out
        foreach ($file in @($generatedNew, $generatedControl, $mainCases, $mainControl, $fixturePath)) {
            Copy-Item -LiteralPath $file -Destination $Out
        }
        $output | Set-Content -LiteralPath (Join-Path $Out 'selector-test-output.txt') -Encoding utf8NoBOM
        [IO.File]::WriteAllText((Join-Path $Out 'selector-test-files.sha256'),
            (@($generatedNew, $generatedControl, $mainCases, $mainControl, $fixturePath) | ForEach-Object {
                (Get-FileHash -LiteralPath $_).Hash + '  ' + (Split-Path $_ -Leaf)
            }) -join "`n")
    }
}
finally {
    # The run root is this script's own TEMP child. Its absolute path is resolved and checked
    # against the TEMP root and the name this script creates before anything is removed, and only
    # the files this script generated are deleted. The result is printed and, when -Out is used,
    # appended to the recorded output; a blocked cleanup is reported as BLOCKED, never as success.
    $script:cleanup = 'not-run'
    $generatedNames = @('RealPlayRedShotgunSelector.cs', 'RealPlayRedShotgunSelectorControl.cs',
        'MainCases.cs', 'MainControl.cs', 'RedShotgunSelectorCases.exe', 'RedShotgunSelectorControl.exe')
    try {
        $resolvedRoot = if (Test-Path -LiteralPath $runRoot) { (Resolve-Path -LiteralPath $runRoot).Path } else { $null }
        $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        if ($null -eq $resolvedRoot) {
            $script:cleanup = 'BLOCKED: run root not found at ' + $runRoot
        }
        elseif (-not $resolvedRoot.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
                (Split-Path $resolvedRoot -Leaf) -notlike 'red-shotgun-selector-*') {
            $script:cleanup = 'BLOCKED: run root is not this script''s TEMP child: ' + $resolvedRoot
        }
        else {
            $removed = [Collections.Generic.List[string]]::new()
            foreach ($name in $generatedNames) {
                $path = Join-Path $resolvedRoot $name
                if (Test-Path -LiteralPath $path) {
                    Remove-Item -LiteralPath $path -Force
                    $removed.Add($name)
                }
            }
            $left = @(Get-ChildItem -LiteralPath $resolvedRoot -Force)
            if ($left.Count -eq 0) {
                Remove-Item -LiteralPath $resolvedRoot -Force
                $script:cleanup = "removed $($removed.Count)/$($generatedNames.Count) generated files and the run root $resolvedRoot"
            }
            else {
                $script:cleanup = 'BLOCKED: run root keeps ' + ($left.Name -join ',') + ' at ' + $resolvedRoot
            }
        }
    }
    catch {
        $script:cleanup = 'BLOCKED: ' + $_.Exception.Message
    }
    Write-Output ('CLEANUP ' + $script:cleanup)
    if ($Out -and (Test-Path -LiteralPath (Join-Path $Out 'selector-test-output.txt'))) {
        Add-Content -LiteralPath (Join-Path $Out 'selector-test-output.txt') -Value ('CLEANUP ' + $script:cleanup)
    }
}
Assert-True ($script:cleanup -notlike 'BLOCKED*') `
    ("the run-root cleanup is recorded and not blocked: " + $script:cleanup)
Write-Output ("RED-SHOTGUN-SELECTOR-TEST checks=$script:checks failures=0")
