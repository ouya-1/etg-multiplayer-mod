#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-install', 'missing-hell-entered', 'missing-hell-frame',
        'missing-secret-flight', 'missing-secret-interact', 'missing-fall-transpiler',
        'hell-client-allowed', 'hell-cryo-blocked', 'secret-client-allowed', 'secret-host-blocked', 'secret-cryo-allowed',
        'pit-client-allowed', 'pit-host-filtered', 'pit-cryo-filtered', 'pit-first-read-only',
        'pit-last-read-only', 'whole-fall-blocked', 'special-capture-after-filter', 'special-fall-unbound',
        'special-respawn-unbound', 'special-immunity-missing', 'ordinary-pit-immune', 'special-player-unbound',
        'special-data-unbound', 'missing-special-respawn-install', 'missing-special-immunity-install')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerHiddenFloorEntry.cs')) {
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

function Read-Class([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($classes.Count -ne 1) { throw "Class missing or ambiguous: $Path $Name" }
    return $classes[0]
}

function Read-Member($Class, [string]$Name) {
    $members = @($Class.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $members[0]
}

function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) {
        throw "Negative control target missing or ambiguous: $NegativeControl"
    }
    return $Text.Replace($Before, $After)
}

function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$product = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerHiddenFloorEntry.cs') 'EtgMultiplayerPlugin'
$members = [ordered]@{}
foreach ($name in @('HellEntryCryo', 'InstallHiddenFloorEntryHooks', 'ClientHellEntryPrefix',
    'ClientSecretFloorEntryPrefix', 'ClientPitfallRouteTranspiler', 'FilterClientPitfallDestination',
    'clientSpecialPitScope', 'ClientSpecialPit', 'IsClientSpecialPitDestination', 'BindClientSpecialPitFall',
    'ClientSpecialPitRespawnPostfix', 'ClientSpecialPitImmunityTranspiler', 'ReadClientSpecialPitImmunity')) {
    $members[$name] = (Read-Member $product $name).ToString()
}
$floors = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerFloors.cs') 'EtgMultiplayerPlugin'
$floorInstaller = Read-Member $floors 'InstallFloorHooks'
$installCalls = @($floorInstaller.Body.Statements | Where-Object { $_.ToString().Contains('InstallHiddenFloorEntryHooks(') })
if ($installCalls.Count -gt 1) { throw 'Hidden entry install call is ambiguous.' }
$installText = ($installCalls | ForEach-Object { $_.ToString() }) -join "`n"
if ($NegativeControl -eq 'missing-install') { $installText = '' }
if ($NegativeControl -eq 'whole-fall-blocked') {
    $installText += 'harmony.Patch(AccessTools.Method(typeof(PlayerController), "Fall"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FixtureBlockFall"));'
}
$members['InstallHiddenEntryFixture'] = 'private void InstallHiddenEntryFixture(Harmony harmony) {' + $installText + '}'
$missingHooks = @{
    'missing-hell-entered' = 'ProcessTriggerEntered'
    'missing-hell-frame' = 'ProcessTriggerFrame'
    'missing-secret-flight' = 'HandleFlightCollider'
    'missing-secret-interact' = 'Interact'
    'missing-fall-transpiler' = 'Fall'
}
if ($missingHooks.ContainsKey($NegativeControl)) {
    $target = '"' + $missingHooks[$NegativeControl] + '"'
    $installer = Read-Member $product 'InstallHiddenFloorEntryHooks'
    $statements = @($installer.Body.Statements | Where-Object { -not $_.ToString().Contains($target) })
    if ($statements.Count -ne $installer.Body.Statements.Count - 1) { throw 'Missing-hook mutation target is ambiguous.' }
    $members['InstallHiddenFloorEntryHooks'] = 'private void InstallHiddenFloorEntryHooks(Harmony harmony) {' +
        (($statements | ForEach-Object { $_.ToString() }) -join "`n") + '}'
}
$mutations = @{
    'hell-client-allowed' = @('ClientHellEntryPrefix', 'return cryo != null && cryo.Value;', 'return true;')
    'hell-cryo-blocked' = @('ClientHellEntryPrefix', 'return cryo != null && cryo.Value;', 'return false;')
    'secret-client-allowed' = @('ClientSecretFloorEntryPrefix', 'return plugin == null || !plugin.sessionStarted || !plugin.IsClient;', 'return true;')
    'secret-host-blocked' = @('ClientSecretFloorEntryPrefix', '|| !plugin.IsClient', '')
    'pit-client-allowed' = @('FilterClientPitfallDestination', '? string.Empty : destination', '? destination : destination')
    'pit-host-filtered' = @('FilterClientPitfallDestination', '&& plugin.IsClient', '')
    'pit-cryo-filtered' = @('FilterClientPitfallDestination', '&& destination != "midgamesave"', '')
    'special-capture-after-filter' = @('ClientPitfallRouteTranspiler', 'yield return new CodeInstruction(OpCodes.Dup);',
        'yield return new CodeInstruction(OpCodes.Call, filter); yield return new CodeInstruction(OpCodes.Dup);')
    'special-fall-unbound' = @('BindClientSpecialPitFall', 'if (!special) return native;', 'return native;')
    'special-respawn-unbound' = @('ClientSpecialPitRespawnPostfix', 'if (scope != null && scope.player == __instance)', 'if (false)')
    'special-immunity-missing' = @('ReadClientSpecialPitImmunity', 'return immune || scope != null', 'return immune || false && scope != null')
    'ordinary-pit-immune' = @('IsClientSpecialPitDestination', '!string.IsNullOrEmpty(destination)', 'true')
    'special-player-unbound' = @('ReadClientSpecialPitImmunity', 'scope.player == player &&', '')
    'special-data-unbound' = @('ReadClientSpecialPitImmunity', '&& scope.data == GameManager.Instance.Dungeon.data', '')
}
if ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
}
if ($NegativeControl -eq 'secret-cryo-allowed') {
    $text = Replace-Once $members['ClientSecretFloorEntryPrefix'] 'ClientSecretFloorEntryPrefix()' `
        'ClientSecretFloorEntryPrefix(SecretFloorInteractableController __instance)'
    $members['ClientSecretFloorEntryPrefix'] = Replace-Once $text `
        'return plugin == null || !plugin.sessionStarted || !plugin.IsClient;' `
        'return plugin == null || !plugin.sessionStarted || !plugin.IsClient || ((FsmBool)AccessTools.Field(typeof(SecretFloorInteractableController), "m_cryoBool").GetValue(__instance)).Value;'
}
if ($NegativeControl -in @('pit-first-read-only', 'pit-last-read-only')) {
    $text = $members['ClientPitfallRouteTranspiler']
    $text = Replace-Once $text 'for (int index = 0; index < body.Count; index++)' 'int fixtureRead = 0; for (int index = 0; index < body.Count; index++)'
    $condition = if ($NegativeControl -eq 'pit-first-read-only') { '++fixtureRead == 1' } else { '++fixtureRead > 1' }
    $members['ClientPitfallRouteTranspiler'] = Replace-Once $text 'Equals(instruction.operand, destination)' "Equals(instruction.operand, destination) && $condition"
}
if ($NegativeControl -in @('missing-special-respawn-install', 'missing-special-immunity-install')) {
    $target = if ($NegativeControl -eq 'missing-special-respawn-install') { 'ClientSpecialPitRespawnPostfix' } else { 'ClientSpecialPitImmunityTranspiler' }
    $installer = Read-Member $product 'InstallHiddenFloorEntryHooks'
    $statements = @($installer.Body.Statements | Where-Object { -not $_.ToString().Contains('"' + $target + '"') })
    if ($statements.Count -ne $installer.Body.Statements.Count - 1) { throw 'Special pit install mutation is ambiguous.' }
    $members['InstallHiddenFloorEntryHooks'] = 'private void InstallHiddenFloorEntryHooks(Harmony harmony) {' +
        (($statements | ForEach-Object { $_.ToString() }) -join "`n") + '}'
}
$generated = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HutongGames.PlayMaker;
using Dungeonator;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n"
$nativeMethods = [ordered]@{
    HellDragZoneController = @('ProcessTriggerEntered', 'ProcessTriggerFrame', 'GrabPlayer', 'HandleGrabbyGrab', 'SetHoleSize', 'LerpHoleSize')
    SecretFloorInteractableController = @('HandleFlightCollider', 'Interact', 'IsValidForUse', 'HandleTriggerRemain',
        'FrameDelayedTriggerRemainCheck', 'HandleTriggerEntered', 'HandleTriggerExited')
    PlayerController = @('Fall', 'FallDownCR', 'PitRespawn', 'GetCurrentCellPitfallTarget')
    CathedralCrestItem = @('Pickup', 'PlayerDamaged')
}
$nativeFields = @{
    HellDragZoneController = @('HoleObject', 'HellDragVFX', 'HoleMaterial', 'm_holeIsActive', 'm_cryoBool')
    SecretFloorInteractableController = @('targetLevelName', 'WorldLocks', 'TargetTileset', 'm_cryoBool', 'm_timeHovering', 'm_isLoading')
    PlayerController = @('m_cachedLevelToLoadOnPitfall', 'm_interruptingPitRespawn', 'm_skipPitRespawn', 'm_handlingQueuedAnimation')
    CathedralCrestItem = @()
}
foreach ($name in $nativeMethods.Keys) {
    $nativeClass = Read-Class (Join-Path $DecompiledDirectory ($name + '.cs')) $name
    $generated += 'public partial class ' + $name + " {`n"
    foreach ($field in $nativeFields[$name]) { $generated += (Read-Member $nativeClass $field).ToString() + "`n" }
    foreach ($method in $nativeMethods[$name]) {
        $text = (Read-Member $nativeClass $method).ToString()
        $text = $text -replace '\b(value|reverse|targetVisible|permanent|unloadGameData|doMainMenu|doClip|includeInactive|enable|doOptimize):\s*', ''
        $generated += '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + $text + "`n"
    }
    $generated += "}`n"
}

Write-Output "HIDDEN_ENTRY_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'HiddenFloorSourceMembers.cs'
$executable = Join-Path $output 'HiddenFloorEntryTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1360; negativeControl = $NegativeControl
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; realHarmony = $true
    boundary = 'Actual product installer, Fall capture/binding and PitRespawn immunity transpilers execute through Harmony. Complete decompiled Fall/FallDownCR/PitRespawn/GetCurrentCellPitfallTarget and CathedralCrestItem.Pickup/PlayerDamaged plus prior Hell/Secret methods are extracted; only named argument labels are removed for C#5. ScopedNativeIterator is actual product source. Health damage/armor, passive removal, room/grid/landing, animation, collision, time, save and loaders are explicit engine stand-ins. Separate native IL projection consumes original Assembly-CSharp instructions without loading game types; only hook-relevant operands are mapped, other instructions are retained but not emitted or executed. No Unity, game, real save, physics, Steam, timing or pixel acceptance.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/reference:$(Join-Path $output 'Mono.Cecil.dll')",
        "/out:$executable", $generatedPath, (Join-Path $SourceDirectory 'EtgMultiplayerScopedNativeIterator.cs'),
        (Join-Path $PSScriptRoot 'HiddenFloorEntryTests.cs'), (Join-Path $PSScriptRoot 'HiddenFloorEntryNativeStubs.cs'),
        (Join-Path $PSScriptRoot 'HiddenFloorEntryNativeIlTests.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable (Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll') 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0) {
            throw 'Hidden entry baseline failed; see test.log.'
        }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        if ($result.testExit -ne 1 -or $result.failures.Count -eq 0) {
            throw 'Negative control did not produce a business assertion failure; see test.log.'
        }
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
