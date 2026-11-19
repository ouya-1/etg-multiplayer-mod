#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-foyer', 'missing-wheel', 'world-pause', 'missing-time-hook', 'early-menu-unlock', 'wheel-hides-menu', 'loading-takeover', 'level-clear-takeover')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$expectedFailures = @{
    'missing-foyer' = 'FAIL personal menu blocks native foyer navigation and confirmation host'
    'missing-wheel' = 'FAIL personal menu exits native wheel before background navigation host'
    'world-pause' = 'FAIL world pause blocks native foyer input without a personal menu'
    'missing-time-hook' = 'FAIL network wheel pairs local time ownership without touching other multipliers host'
    'early-menu-unlock' = 'FAIL same-frame invariant update cannot clear menu input lock'
    'wheel-hides-menu' = 'FAIL completed wheel leaves personal menu open until explicit close host'
    'loading-takeover' = 'FAIL loading rejects personal pause before menu or input lock host'
    'level-clear-takeover' = 'FAIL level clear closes the personal pause panel before the UI root is released host'
}
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerPersonalPause.cs')) {
    $SourceDirectory = Join-Path $SourceDirectory 'src'
}
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Read-Type([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($types.Count -ne 1) { throw "Type missing or ambiguous: $Path $Name" }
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
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target missing or ambiguous: $NegativeControl" }
    return $Text.Replace($Before, $After)
}
function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $cursor" }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
$members = [ordered]@{}
foreach ($file in @('EtgMultiplayerPersonalPause.cs', 'EtgMultiplayerPersonalGunSelect.cs')) {
    $type = Read-Type (Join-Path $SourceDirectory $file) 'EtgMultiplayerPlugin'
    foreach ($member in $type.Members) {
        $name = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $member.Declaration.Variables[0].Identifier.ValueText
        } else { $member.Identifier.ValueText }
        $members.Add($name, $member.ToString())
    }
}
if ($NegativeControl -eq 'missing-foyer') {
    $members['InstallPersonalPauseHooks'] = Replace-Once $members['InstallPersonalPauseHooks'] `
        'AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(Foyer), "HandleCharacterSelect")),' ''
}
if ($NegativeControl -in @('missing-wheel', 'missing-time-hook')) {
    $hook = if ($NegativeControl -eq 'missing-wheel') { 'PersonalPauseInputTranspiler' } else { 'PersonalGunSelectTranspiler' }
    $type = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerPersonalGunSelect.cs') 'EtgMultiplayerPlugin'
    $install = Read-Member $type 'InstallPersonalGunSelectHooks'
    $patches = @($install.Body.Statements | Where-Object { $_.ToString().Contains('"' + $hook + '"') })
    if ($patches.Count -ne 1) { throw 'Expected one wheel installation statement.' }
    $members['InstallPersonalGunSelectHooks'] = Replace-Once $members['InstallPersonalGunSelectHooks'] $patches[0].ToString() ';'
}
if ($NegativeControl -eq 'world-pause') {
    $members['PersonalPauseInputActive'] = Replace-Once $members['PersonalPauseInputActive'] 'manager.IsPaused || ' ''
}
if ($NegativeControl -eq 'early-menu-unlock') {
    $members['PersonalPauseInputPrefix'] = Replace-Once $members['PersonalPauseInputPrefix'] `
        'if (Time.frameCount <= plugin.personalPauseClosedFrame) return false;' ';'
}
if ($NegativeControl -eq 'loading-takeover') {
    $members['PersonalPausePrefix'] = Replace-Once $members['PersonalPausePrefix'] `
        'if (__instance.IsLoadingLevel || plugin.hostFloorLoading)
                return false;' ';'
}
if ($NegativeControl -eq 'level-clear-takeover') {
    $members['PersonalPauseLevelPrefix'] = Replace-Once $members['PersonalPauseLevelPrefix'] `
        'if (plugin.personalPauseActive && GameUIRoot.Instance != null)
                GameUIRoot.Instance.HidePauseMenu();' ';'
}
$header = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
'@
$generated = $header + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($members.Values -join "`n") + "`n}}`n"
foreach ($native in @(@('Foyer', 'HandleCharacterSelect'), @('GameUIRoot', 'HandleMetalGearGunSelect'))) {
    $type = Read-Type (Join-Path $DecompiledDirectory ($native[0] + '.cs')) $native[0]
    $method = Read-Member $type $native[1]
    $text = $method.ToString()
    $labels = @($method.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NameColonSyntax]
    } | Sort-Object { $_.Span.Start } -Descending)
    foreach ($label in $labels) { $text = $text.Remove($label.Span.Start - $method.Span.Start, $label.Span.Length) }
    if ($NegativeControl -eq 'wheel-hides-menu' -and $native[1] -eq 'HandleMetalGearGunSelect') {
        $text = Replace-Once $text 'ammoController.GunAmmoCountLabel.IsVisible = true;' `
            'ammoController.GunAmmoCountLabel.IsVisible = true; HidePauseMenu();'
    }
    $generated += 'public partial class ' + $native[0] + ' {' + $text + "}`n"
}
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'PersonalMenuInputSource.cs'
$executable = Join-Path $output 'PersonalMenuInputTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1083; negativeControl = $NegativeControl
    expectedFailure = $expectedFailures[$NegativeControl]; expectedFailureMatched = $null
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; realHarmony = $true; window = 'NOT_USED'
    inputEndpointBoundary = 'BraveInput.Flush only records the call and preserves ActiveActions; cases explicitly release their keys. DoReturnToGame is a return-call shell transpiled by real Harmony, not the full native button handler. Installers run gun-select then personal-pause, matching the product menu installer.'
    boundary = 'Both complete product personal pause and gun select partial classes execute, including actual installers against real Harmony. Complete native Foyer.HandleCharacterSelect and GameUIRoot.HandleMetalGearGunSelect execute with their compiler-generated MoveNext methods patched by the product installers. Only named argument labels are removed for C#5 syntax compatibility; statement order and business branches are unchanged. No manually copied input predicates or synthetic MoveNext. GameManager Pause/Unpause/InvariantUpdate, UI rendering/animation/materials, input devices, player overrides/ChangeGun/quick-equip, selected-character creation and time multiplier writes are observable endpoints. Foyer OnSelectedCharacter is an endpoint, not character instantiation or scene loading. Coroutine scheduler consumes endpoint folding immediately; native outer iterators are stepped manually, no Unity timing/pixels or engine input acceptance. Tests preserve independent results/recovery override keys but do not execute settlement or recovery services. Existing <=1-gun native early exit is outside cases; wheel cases use three guns as admitted by native trigger. No Steam or full native game execution.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable", $generatedPath,
        (Join-Path $PSScriptRoot 'PersonalMenuInputTests.cs'), (Join-Path $PSScriptRoot 'PersonalMenuInputNativeStubs.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $output 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput = [string[]]$testOutput
    [IO.File]::WriteAllLines((Join-Path $output 'test.log'), $testOutput, [Text.UTF8Encoding]::new($false))
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0) { throw 'Menu baseline failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $result.expectedFailureMatched = $result.failures.Count -eq 1 -and $result.failures[0] -ceq $result.expectedFailure
        if ($result.testExit -ne 1 -or -not $result.expectedFailureMatched) { throw "Negative control missed expected FAIL: $($result.expectedFailure)" }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
}
catch { $result.status = 'FAIL'; $result.failure = $_.Exception.Message; throw }
finally {
    $canWriteResult = $false
    try {
        Assert-NoReparseAncestors $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $canWriteResult = $true
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ne $output) { throw "Scratch outside output: $path" }
            Assert-NoReparseAncestors $absolute
            if (Test-Path -LiteralPath $absolute) {
                if ((Get-Item -LiteralPath $absolute -Force).PSIsContainer) { throw "Scratch is a directory: $absolute" }
                if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch owner changed: $absolute" }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'DELETED_SCRATCH_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        if ($canWriteResult) { $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
        else { $result | ConvertTo-Json -Depth 5 | Write-Output }
    }
}
