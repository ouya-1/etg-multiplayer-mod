#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'no-delayed-hook', 'no-menu-hook', 'allow-loading', 'no-result-hook',
        'no-pause-options', 'no-result-options', 'no-label-hooks', 'suppress-native-options', 'missing-subsystem-reset')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$core = Join-Path $GameDirectory 'BepInEx/core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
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

function Read-Patch($Class, [string]$Installer, [string]$Target) {
    $method = Read-Member $Class $Installer
    $statements = @($method.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.Expression.ToString() -ceq 'harmony.Patch' -and
        @($_.Expression.ArgumentList.Arguments[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax] -and
            $_.Token.ValueText -ceq $Target
        }).Count -eq 1
    })
    if ($statements.Count -ne 1) { throw "Patch missing or ambiguous: $Installer $Target" }
    return $statements[0].ToString()
}

function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse ancestor: $cursor"
            }
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$life = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerLifecycle.cs') 'EtgMultiplayerPlugin'
$menu = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerMenu.cs') 'EtgMultiplayerPlugin'
$resultRestart = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerResultRestart.cs') 'EtgMultiplayerPlugin'
$resultExit = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerResultExit.cs') 'EtgMultiplayerPlugin'
$restart = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerRestart.cs') 'EtgMultiplayerPlugin'
$mod = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs') 'EtgMultiplayerPlugin'
$nativeManager = Read-Class (Join-Path $DecompiledDirectory 'GameManager.cs') 'GameManager'
$nativeMenu = Read-Class (Join-Path $DecompiledDirectory 'PauseMenuController.cs') 'PauseMenuController'
$nativeResult = Read-Class (Join-Path $DecompiledDirectory 'AmmonomiconDeathPageController.cs') 'AmmonomiconDeathPageController'
$nativeUi = Read-Class (Join-Path $DecompiledDirectory 'GameUIRoot.cs') 'GameUIRoot'
$quickPatch = Read-Patch $life 'InstallLifecycleHooks' 'QuickRestart'
$delayedPatch = Read-Patch $life 'InstallLifecycleHooks' 'DelayedQuickRestart'
$menuPatch = Read-Patch $menu 'InstallNetworkMenuHooks' 'DoQuickRestart'
$resultHookCalls = @((Read-Member $menu 'InstallNetworkMenuHooks').Body.Statements | Where-Object {
    $_.ToString() -ceq 'InstallResultRestartHooks(harmony);'
})
if ($resultHookCalls.Count -ne 1) { throw 'Result restart installer is not called by the menu installer.' }
$resultHookCall = $resultHookCalls[0].ToString()
if ($NegativeControl -eq 'no-delayed-hook') { $delayedPatch = '' }
if ($NegativeControl -eq 'no-menu-hook') { $menuPatch = '' }
$members = @(
    (Read-Member $life 'CoopQuickRestartPrefix').ToString()
    (Read-Member $menu 'PauseQuickRestartPrefix').ToString()
    (Read-Member $menu 'MenuText').ToString()
    (Read-Member $mod 'Instance').ToString()
    (Read-Member $mod 'HasManualPeer').ToString()
    (Read-Member $mod 'IsClient').ToString()
)
foreach ($name in @('InstallResultRestartHooks', 'PrepareMenuQuickRestart', 'ResultQuickRestartPrefix',
    'ResultRestartLabelPostfix', 'PauseRestartLabelPostfix', 'MenuQuickRestartOptions', 'MenuRestartOptionsTranspiler')) {
    $member = (Read-Member $resultRestart $name).ToString()
    if ($name -eq 'InstallResultRestartHooks') {
        if ($NegativeControl -eq 'no-result-hook') {
            $member = $member.Replace((Read-Patch $resultRestart $name 'DoQuickRestart'), '')
        }
        if ($NegativeControl -eq 'no-label-hooks') {
            foreach ($target in @('InitializeLeftPage', 'OnVisibilityChanged')) {
                $member = $member.Replace((Read-Patch $resultRestart $name $target), '')
            }
        }
        if ($NegativeControl -in @('no-pause-options', 'no-result-options')) {
            $needle = 'new[] { typeof(PauseMenuController), typeof(AmmonomiconDeathPageController) }'
            if (-not $member.Contains($needle)) { throw 'Options hook mutation target missing.' }
            $remaining = if ($NegativeControl -eq 'no-pause-options') {
                'new[] { typeof(AmmonomiconDeathPageController) }'
            } else { 'new[] { typeof(PauseMenuController) }' }
            $member = $member.Replace($needle, $remaining)
        }
    }
    if ($name -eq 'MenuQuickRestartOptions' -and $NegativeControl -eq 'suppress-native-options') {
        $needle = 'plugin != null && plugin.sessionStarted && !plugin.coordinatedRestart'
        if (-not $member.Contains($needle)) { throw 'Native options mutation target missing.' }
        $member = $member.Replace($needle, 'true')
    }
    $members += $member
}
foreach ($name in @('InstallResultExitHooks', 'ResultPageExitLabelsPostfix', 'ResultSuperBossRushQuickRestartPrefix',
    'ResultMainMenuPrefix', 'CoordinatedRestartBookCleanupPrefix')) {
    $members += (Read-Member $resultExit $name).ToString()
}
foreach ($name in @('MsgRestartFoyer', 'coordinatedRestart', 'enteringFoyerRestart', 'foyerRestartSequence',
    'foyerRestartPacket', 'foyerRestartRemaining', 'foyerRestartRetryAt', 'RestartToFoyer', 'EnterFoyerRestart')) {
    $member = (Read-Member $restart $name).ToString()
    if ($NegativeControl -eq 'missing-subsystem-reset' -and $name -eq 'EnterFoyerRestart') {
        if (-not $member.Contains('ResetNpcGunActions();')) { throw 'Subsystem mutation target missing.' }
        $member = $member.Replace('ResetNpcGunActions();', '')
    }
    if ($NegativeControl -eq 'allow-loading' -and $name -eq 'RestartToFoyer') {
        $needle = ' || gm.IsLoadingLevel'
        if ([regex]::Matches($member, [regex]::Escape($needle)).Count -ne 1) { throw 'Loading mutation target missing.' }
        $member = $member.Replace($needle, '')
    }
    $members += $member
}
$generated = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
'@
$generated += ($members -join "`n")
$generated += @"

public void InstallRestartTestHooks(Harmony harmony) {
BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
$quickPatch
$delayedPatch
$menuPatch
$resultHookCall
}
} }
"@
foreach ($native in @(
    @{ Class = $nativeManager; Name = 'GameManager'; Methods = @('DelayedQuickRestart', 'DelayedQuickRestart_CR') },
    @{ Class = $nativeMenu; Name = 'PauseMenuController'; Methods = @('DoQuickRestart', 'HandleQuickRestart') },
    @{ Class = $nativeResult; Name = 'AmmonomiconDeathPageController'; Methods = @('Update', 'DoQuickRestart', 'HandleQuickRestart', 'GetNumMetasToQuickRestart') },
    @{ Class = $nativeUi; Name = 'GameUIRoot'; Methods = @('CheckKeepModifiersQuickRestart') }
)) {
    $generated += "`npublic partial class $($native.Name) {`n"
    foreach ($name in $native.Methods) {
        $generated += "[MethodImpl(MethodImplOptions.NoInlining)]`n" + (Read-Member $native.Class $name).ToString() + "`n"
    }
    $generated += "}`n"
}

Write-Output "RESTART_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$expectedFailures = @{
    'missing-subsystem-reset' = 'foyer resets all eight subsystem owners'
    'no-delayed-hook' = 'host delayed entry reaches coordinated restart before loading'
    'no-menu-hook' = 'client menu stops before native confirmation and menu hiding'
    'allow-loading' = 'real loading gate refuses both host restart entries without clearing loading'
    'no-result-hook' = 'client result click stops before every native side effect'
    'no-pause-options' = 'host pause bossrush returns to foyer without a modifier payment'
    'no-result-options' = 'host result bossrush returns to foyer without a modifier payment'
    'no-label-hooks' = 'result page host label describes the coordinated foyer exit'
    'suppress-native-options' = 'single-player pause bossrush keep waits for native modifier choice'
}
$generatedPath = Join-Path $output 'RestartSourceMembers.cs'
$executable = Join-Path $output 'DelayedQuickRestartTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'
    issue = 1358
    negativeControl = $NegativeControl
    expectedFailure = $expectedFailures[$NegativeControl]
    sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null
    testExit = $null
    outputOwner = $owner
    cleanup = 'NOT_RUN'
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false
    gameAssemblyLoaded = $false
    exitHookBoundary = 'The complete result-exit installer runs after the original menu/fee scenarios. The cleanup prefix and mode rule execute on the patched QuickRestart signature; CloseAmmonomiconForFoyerExit counts calls only. No stored hearts or native page cleanup are simulated.'
    recoveryBoundary = 'Ordinary delayed/direct restart scenarios begin with a player and no old recovery journal, continuation checkpoint or pending peer recovery. RetireFoyerRecovery is a no-op dependency stub. Recovery retirement and no-player recovery selection are not tested here; the separate #1072 FoyerRecoveryRestartTests fixture exercises those paths. This fixture retains its delayed/coordinated restart and prefab scope.'
    boundary = 'Extracted product methods and nine native source methods execute with Harmony, including both real restart iterators, the result shortcut dispatcher, native options calculation and native payment callback. QuickRestart body, transport, UI objects/rendering, label initialization, teardown and coroutine scheduling are stubs. Fee callback writes a fake stats store; no game save is touched. Not a full product build or native acceptance.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) {
        Copy-Item -LiteralPath (Join-Path $core $name) -Destination $output
    }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable",
        $generatedPath, (Join-Path $SourceDirectory 'EtgMultiplayerSettlementFlowRules.cs'),
        (Join-Path $PSScriptRoot 'DelayedQuickRestartTests.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    $infrastructure = @($testOutput | Where-Object { $_ -match '^INFRA ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0 -or $infrastructure.Count) {
            throw 'Offline restart fixture failed; see test.log.'
        }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $namedFailures = @($result.failures | Where-Object { $_ -ceq ('FAIL ' + $result.expectedFailure) })
        if ($result.testExit -ne 1 -or $namedFailures.Count -eq 0 -or $infrastructure.Count) {
            throw 'Negative control did not fail its named business assertion; see test.log.'
        }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
}
catch {
    $result.status = 'FAIL'
    $result.failure = $_.Exception.Message
    throw
}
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
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $result.cleanup = 'DELETED_SCRATCH_LOGS_RETAINED'
    }
    catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        throw
    }
    finally {
        if ($canWriteResult) {
            $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
        } else {
            $result | ConvertTo-Json -Depth 4 | Write-Output
        }
    }
}
