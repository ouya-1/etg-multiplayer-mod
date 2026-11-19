#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('all', 'equipment-floor', 'minimap-floor')]
    [string]$Scenario = 'all',
    [ValidateSet('none', 'missing-foyer', 'missing-wheel', 'world-pause', 'missing-time-hook', 'early-menu-unlock', 'wheel-hides-menu', 'loading-takeover', 'level-clear-takeover', 'missing-bestiary-hook', 'missing-target-hook', 'bestiary-without-pause', 'bestiary-loading-bypass', 'submenu-empty-is-open', 'submenu-elements-ignored')]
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
    'missing-bestiary-hook' = 'FAIL host floor barrier blocks native equipment bestiary after rejected pause host'
    'missing-target-hook' = 'FAIL host floor barrier blocks native minimap target bestiary after rejected pause host'
    'bestiary-without-pause' = 'FAIL network bestiary requires an active pause context host/button'
    'bestiary-loading-bypass' = 'FAIL loading blocks bestiary with an active personal menu host/button/local'
    'submenu-empty-is-open' = 'FAIL upload-free native pause exits to gameplay host/Pause'
    'submenu-elements-ignored' = 'FAIL native additional submenu reverts without unpausing host/Pause'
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
foreach ($file in @('EtgMultiplayerPersonalPause.cs', 'EtgMultiplayerPersonalGunSelect.cs', 'EtgMultiplayerPersonalBook.cs')) {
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
    $members['HandoffPersonalPause'] = Replace-Once $members['HandoffPersonalPause'] `
        'if (personalPauseActive && GameUIRoot.Instance != null)
                GameUIRoot.Instance.HidePauseMenu();' ';'
}
if ($NegativeControl -eq 'missing-bestiary-hook') {
    $members['InstallPersonalPauseHooks'] = Replace-Once $members['InstallPersonalPauseHooks'] `
        '"DoShowBestiary", "DoShowBestiaryToTarget"' '"DoShowBestiaryToTarget"'
}
if ($NegativeControl -eq 'missing-target-hook') {
    $members['InstallPersonalPauseHooks'] = Replace-Once $members['InstallPersonalPauseHooks'] `
        '"DoShowBestiary", "DoShowBestiaryToTarget"' '"DoShowBestiary"'
}
if ($NegativeControl -eq 'bestiary-without-pause') {
    $members['PersonalPauseBestiaryPrefix'] = Replace-Once $members['PersonalPauseBestiaryPrefix'] `
        '&& PersonalPauseInputActive(manager)' ''
}
if ($NegativeControl -eq 'bestiary-loading-bypass') {
    $members['PersonalPauseBestiaryPrefix'] = Replace-Once $members['PersonalPauseBestiaryPrefix'] `
        '!manager.IsLoadingLevel && !plugin.hostFloorLoading' 'true'
}
$header = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
'@
$legacyDiagnosticField = if ($members.Contains('PersonalPauseHasOpenSubmenu')) { 'private dfButton diagnosticRow;' } else { '' }
$generated = $header + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    $legacyDiagnosticField + "`n" + ($members.Values -join "`n") + "`n}}`n"
$nativeMembers = [ordered]@{
    Foyer = @('HandleCharacterSelect')
    GameManager = @('InvariantUpdate', 'ReturnToBasePauseState')
    PauseMenuController = @('DoShowBestiary', 'DoShowBestiaryToTarget', 'DoReturnToGame', 'DoShowOptions', 'RevertToBaseState', 'ToggleVisibility', 'SetDefaultFocus')
    GameUIRoot = @('HandleMetalGearGunSelect', 'HasOpenPauseSubmenu', 'ReturnToBasePause', 'HidePauseMenu')
    MinimapUIController = @('InfoSelectedItem')
    AmmonomiconController = @('OpenAmmonomicon', 'OpenAmmonomiconToTrackable', 'CloseAmmonomicon', 'HandleQueuedUnlocks_CR')
}
foreach ($nativeType in $nativeMembers.Keys) {
    $type = Read-Type (Join-Path $DecompiledDirectory ($nativeType + '.cs')) $nativeType
    foreach ($nativeMethod in $nativeMembers[$nativeType]) {
        $method = Read-Member $type $nativeMethod
        $text = $method.ToString()
        $labels = @($method.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NameColonSyntax]
        } | Sort-Object { $_.Span.Start } -Descending)
        foreach ($label in $labels) { $text = $text.Remove($label.Span.Start - $method.Span.Start, $label.Span.Length) }
        if ($NegativeControl -eq 'wheel-hides-menu' -and $nativeMethod -eq 'HandleMetalGearGunSelect') {
            $text = Replace-Once $text 'ammoController.GunAmmoCountLabel.IsVisible = true;' `
                'ammoController.GunAmmoCountLabel.IsVisible = true; HidePauseMenu();'
        }
        if ($nativeMethod -eq 'HasOpenPauseSubmenu' -and $NegativeControl -in @('submenu-empty-is-open', 'submenu-elements-ignored')) {
            $replacement = if ($NegativeControl -eq 'submenu-empty-is-open') { 'm_pmc.AdditionalMenuElementsToClear.Count >= 0' } else { 'false' }
            $text = Replace-Once $text 'm_pmc.AdditionalMenuElementsToClear.Count > 0' $replacement
        }
        $generated += 'public partial class ' + $nativeType + ' { [MethodImpl(MethodImplOptions.NoInlining)] ' + $text + "}`n"
    }
}
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'PersonalMenuInputSource.cs'
$executable = Join-Path $output 'PersonalMenuInputTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1265; retainedIssues = @(1083, 1260); negativeControl = $NegativeControl; scenario = $Scenario
    expectedFailure = $expectedFailures[$NegativeControl]; expectedFailureMatched = $null
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; realHarmony = $true; window = 'NOT_USED'
    nativeMethods = @($nativeMembers.Keys | ForEach-Object { $nativeType = $_; $nativeMembers[$nativeType] | ForEach-Object { "$nativeType.$_" } })
    inputEndpointBoundary = 'BraveInput.Flush records calls and preserves ActiveActions; each case releases its own keys. PauseAction models the mapped Esc/Pause action, CancelAction the native back action; device mapping and df button event dispatch are not executed. Tests invoke the extracted native button handlers. Installers run gun-select then personal-pause against real Harmony, including both bestiary prefixes. GameStatsManager.IsInSession records entry to the unmodified InvariantUpdate body and returns false; it is not a floor-readiness signal.'
    boundary = 'Complete product personal pause and gun select partial classes and the listed complete decompiled native methods execute. Extracted InvariantUpdate(float) replaces the old empty shell, with its original signature and all native branches intact. Only named argument labels are removed for C#5 compatibility and NoInlining is added for patchable calls; negative controls explicitly mutate the named hook or condition. Native Foyer and wheel compiler-generated MoveNext methods are patched by the real installers. GameManager Pause/Unpause, ShowPauseMenu, options apply/prompt, modal stack, material/background calls, input devices, player operations and time writes remain observable endpoints. The extracted native RevertToBaseState/HidePauseMenu return paths run; ShwoopClosed completes immediately. Ammonomicon public open/target-open/close methods execute their real admission branches; OpenInternal, HandleCloseAmmonomicon and bookmark focus remain endpoints. Opening/closing/turning flags are supplied inputs, not Unity animations. The existing native Cancel/opening path returns to the menu while Close rejects the opening book; this is characterized, not claimed fixed. Minimap selection is fixture-supplied but the complete InfoSelectedItem branch and target identity execute. Foyer OnSelectedCharacter and wheel folding remain endpoints. No Unity timing/pixels, engine input acceptance, Steam or full game execution. Existing <=1-gun wheel early exit is outside cases; wheel cases use three guns.'
    uploadBoundary = 'Repeated upload-row creation is an explicit offline fault-input characterization: a fresh AdditionalMenuElementsToClear entry is supplied before each frame and the extracted native return clears it. Upload-free cases supply no row, and separate cases retain real additional-element/options/modal return semantics. Diagnostic uploader creation/removal and its production update loop do not execute here. A legacy diagnosticRow field is generated only for pre-removal product sources so their business failure remains runnable.'
    readinessBoundary = 'UNVERIFIABLE: hostFloorLoading and native IsLoadingLevel are fixture inputs. No network floor-loaded/ready messages, peer state, readiness barrier, receive loop or multi-process scheduling execute. A host ready while a client is not ready cannot be declared live or deadlock-free from these menu cases.'
    bookHandoffBoundary = 'PersonalBook product hooks are installed on the extracted native HandleQueuedUnlocks_CR iterator, including its real controller owner field. Other book/engine operations remain endpoints. Run test_personal_book_handoff.ps1 separately for native PauseRaw, close/open/turn/unlock coroutine handoff cases; this suite does not prove lifecycle cleanup.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable", $generatedPath,
        (Join-Path $PSScriptRoot 'PersonalMenuInputTests.cs'), (Join-Path $PSScriptRoot 'PersonalMenuInputNativeStubs.cs'),
        (Join-Path $PSScriptRoot 'PersonalBookMenuEndpoints.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $output 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable $Scenario 2>&1)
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
