#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('all', 'legacy', 'victory')][string]$Suite = 'all',
    [ValidateSet('none', 'missing-raw-handoff', 'missing-level-book', 'old-coroutines', 'old-bookmarks', 'opening-stays', 'closing-stays', 'queued-turn-stays', 'untracked-card', 'confirm-cancelled-card', 'missing-client-clear', 'missing-client-pause', 'client-pause-before-clear', 'baseline-client-victory')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$expectedFailures = @{
    'missing-raw-handoff' = 'FAIL handoff immediately retires personal state host/menu/death'
    'missing-level-book' = 'FAIL old native coroutine stopped host/opening/level'
    'old-coroutines' = 'FAIL old native coroutine stopped host/opening/death'
    'old-bookmarks' = 'FAIL old native coroutine stopped host/bookmarks/death'
    'opening-stays' = 'FAIL same DoGameOver call enters native death pages host/opening/death'
    'closing-stays' = 'FAIL old page input rendering and transition shader retired host/closing/death'
    'queued-turn-stays' = 'FAIL interrupted turn loses references and queued transition host/queued-turn/death'
    'untracked-card' = 'FAIL native queued-unlock allocation is tracked through Harmony'
    'confirm-cancelled-card' = 'FAIL interruption does not acknowledge displayed or pending unlocks host/queued/death'
    'missing-client-clear' = 'FAIL client victory releases Past control client/opening/new'
    'missing-client-pause' = 'FAIL client victory opens result book and closes personal menu client/opening/new'
    'client-pause-before-clear' = 'FAIL client victory retains native pause prohibition client/opening/new'
    'baseline-client-victory' = 'FAIL client victory opens result book and closes personal menu client/opening/new'
}
$victoryControls = @('missing-client-clear', 'missing-client-pause', 'client-pause-before-clear', 'baseline-client-victory')
if (($Suite -eq 'legacy' -and $NegativeControl -in $victoryControls) -or
    ($Suite -eq 'victory' -and $NegativeControl -ne 'none' -and $NegativeControl -notin $victoryControls)) {
    throw 'Negative control must run its corresponding suite.'
}
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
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
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target: $NegativeControl" }
    return $Text.Replace($Before, $After)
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
$pause = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerPersonalPause.cs') 'EtgMultiplayerPlugin'
$pauseMembers = @('PersonalPauseSource', 'personalPauseActive', 'personalPauseClosedFrame', 'personalPausePlayer',
    'personalPauseNotice', 'PersonalPauseLevelPrefix', 'HandoffPersonalPause', 'PersonalPauseHiddenPostfix',
    'PersonalPausePreventInput', 'PersonalPauseInputActive', 'PersonalPauseInputPrefix')
$pauseText = ($pauseMembers | ForEach-Object { (Read-Member $pause $_).ToString() }) -join "`n"
if ($NegativeControl -eq 'missing-level-book') {
    $pauseText = Replace-Once $pauseText 'plugin.EndPersonalBook();' ';'
}
$bookText = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPersonalBook.cs'))
$mutations = @{
    'missing-raw-handoff' = @('plugin.HandoffPersonalPause();', ';')
    'old-coroutines' = @('book.StopAllCoroutines();', ';')
    'old-bookmarks' = @('book.Ammonomicon.StopAllCoroutines();', ';')
    'opening-stays' = @('PersonalBookOpening.SetValue(book, false);', ';')
    'closing-stays' = @('PersonalBookStopClosing.Invoke(book, null);', ';')
    'queued-turn-stays' = @('PersonalBookQueued.SetValue(book, false);', ';')
    'untracked-card' = @('plugin.personalBookCards.Add(new KeyValuePair<AmmonomiconController, GameObject>(book, (GameObject)created));', ';')
    'confirm-cancelled-card' = @('card.Value.SetActive(false);', 'GameManager.Instance.AcknowledgeKnownTrackable(card.Value.GetComponent<AppearedInTheGungeonController>().entry); card.Value.SetActive(false);')
}
if ($mutations.ContainsKey($NegativeControl)) {
    $bookText = Replace-Once $bookText $mutations[$NegativeControl][0] $mutations[$NegativeControl][1]
}
$generated = $header + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$pauseText`n}}`n"
$lifecycle = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerLifecycle.cs') 'EtgMultiplayerPlugin'
$lifecycleMembers = @('CoopResultsInput', 'victorySettlementRequested', 'OpenClientPastVictoryPage',
    'CoopVictoryPagePrefix', 'RequestVictorySettlement')
$lifecycleText = ($lifecycleMembers | ForEach-Object { (Read-Member $lifecycle $_).ToString() }) -join "`n"
$lifecycleText = $lifecycleText.Replace("`r`n", "`n")
$hasTerminalCoordination = $lifecycleText.Contains('clientVictoryPageOpening')
$victoryOpeningFlag = if ($hasTerminalCoordination) { 'clientVictoryPageOpening' } else { 'pastSceneApplyingControl' }
if ($NegativeControl -eq 'missing-client-clear') {
    $lifecycleText = Replace-Once $lifecycleText 'ClearPastScene();' ';'
} elseif ($NegativeControl -eq 'missing-client-pause') {
    $lifecycleText = Replace-Once $lifecycleText 'GameManager.Instance.PauseRaw(true);' ';'
} elseif ($NegativeControl -eq 'client-pause-before-clear') {
    $lifecycleText = Replace-Once $lifecycleText 'ClearPastScene();' 'GameManager.Instance.PauseRaw(true);'
    $lifecycleText = Replace-Once $lifecycleText "GameManager.Instance.PauseRaw(true);`n            $victoryOpeningFlag = true;" "ClearPastScene();`n            $victoryOpeningFlag = true;"
}
$modType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs') 'EtgMultiplayerPlugin'
$pastType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerPastScene.cs') 'EtgMultiplayerPlugin'
$lifecycleText += "`n" + (Read-Member $modType 'IsClient').ToString() + "`n" + (Read-Member $pastType 'PastSceneInput').ToString()
if ($hasTerminalCoordination) {
    $terminalType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerTerminalCoordination.cs') 'EtgMultiplayerPlugin'
    $lifecycleText += "`n" + (Read-Member $terminalType 'clientVictoryPageOpening').ToString()
}
$generated += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$lifecycleText`n}}`n"
$nativeMembers = [ordered]@{
    GameManager = @('PauseRaw', 'DoGameOver')
    AmmonomiconController = @('OpenAmmonomicon', 'OpenAmmonomiconToTrackable', 'OpenInternal',
        'HandleOpenAmmonomicon', 'GetAnimationLength', 'HandleQueuedUnlocks', 'HandleQueuedUnlocks_CR', 'CloseAmmonomicon',
        'ForceTerminateClosing', 'HandleCloseMotion', 'HandleCloseAmmonomicon', 'TurnToNextPage',
        'TurnToPreviousPage', 'HandleTurnToNextPage', 'HandleTurnToPreviousPage', 'SetQueuedTransition', 'MakeImpendingCurrent')
    AmmonomiconInstanceManager = @('Close', 'Open', 'OpenDeath', 'InvariantWait', 'HandleOpenAmmonomicon', 'HandleOpenAmmonomiconDeath')
    AmmonomiconPageRenderer = @('Disable')
}
foreach ($nativeType in $nativeMembers.Keys) {
    $type = Read-Type (Join-Path $DecompiledDirectory ($nativeType + '.cs')) $nativeType
    foreach ($name in $nativeMembers[$nativeType]) {
        $member = Read-Member $type $name
        $text = $member.ToString()
        $labels = @($member.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NameColonSyntax]
        } | Sort-Object { $_.Span.Start } -Descending)
        foreach ($label in $labels) { $text = $text.Remove($label.Span.Start - $member.Span.Start, $label.Span.Length) }
        $generated += "public partial class $nativeType { [MethodImpl(MethodImplOptions.NoInlining)] $text }`n"
    }
}
$null = New-Item -ItemType Directory -Path $output
$generatedPath = Join-Path $output 'PersonalBookNativeSource.cs'
$productPath = Join-Path $output 'PersonalBookProduct.cs'
[IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($productPath, $bookText, [Text.UTF8Encoding]::new($false))
foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
    Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output
}
$executable = Join-Path $output 'PersonalBookHandoffTests.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$result = [ordered]@{
    issue = 1357; regressionIssue = 1270; status = 'NOT_RUN'; negativeControl = $NegativeControl; suite = $Suite
    sourceDirectory = $SourceDirectory
    expectedFailure = $expectedFailures[$NegativeControl]
    compileExit = $null; testExit = $null; nativeUnityExecution = $false; window = 'NOT_USED'
    boundary = 'Full product PersonalBook partial and source-projected PersonalPause handoff methods; listed native methods with real Harmony. Unity coroutine scheduling, pages/cache creation, GUI/resources/input/time are observable fixture endpoints, not Unity. Scheduler advances one MoveNext per explicit step and never drains a yielded iterator. Native book close tail and page Disable execute. Native LoadPageUIAtPath/PrecacheAllData and actual resource destruction are not executed.'
    nativeMethods = $nativeMembers
    productLifecycleMembers = $lifecycleMembers
    victoryBoundary = 'Complete actual OpenClientPastVictoryPage, CoopVictoryPagePrefix and RequestVictorySettlement, with source IsClient and dedicated clientVictoryPageOpening field when present; real Harmony victory prefix priority First. ClearPastScene is a behavioral stub ONLY for returning the acquired Past input lock, restoring saved PreventPausing and resetting scene/control flags; it does not execute scene visuals/camera/resource cleanup. ClearBossDeathView and PublishHostVictoryOutcome are counted endpoints, not production implementations. Replay depths/leases are stand-ins; completion coordination is not tested here. Portrait/icon capture, FreezeLocalRunControls, BeginSettlement and logging are observable endpoints. Victory cases call the Outcome helper directly; wire receive/ApplyPastSceneFrame, Unity frames, actual resources, movement/ESC and pixels are not tested. Pending/finalized tables are seeded states, not received packets. Absent-book cases inject null through the existing ForceInstance endpoint, not the native getter, which can find/create a controller. They test only the helper null branch; existing pending/finalized custom settlements retain victorySettlementRequested=false. baseline-client-victory never mutates source and must use the unfixed source directory.'
    cleanup = 'Retained dedicated output for independent execution review; no automatic deletion.'
}
try {
    $defines = @()
    if ($hasTerminalCoordination) { $defines += '/define:TERMINAL_COORDINATION' }
    $compile = @(& $compiler '/nologo' '/noconfig' '/langversion:5' '/optimize-' '/utf8output' '/codepage:65001' `
        @defines `
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')" `
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')" `
        "/reference:$(Join-Path $output '0Harmony.dll')" "/out:$executable" $generatedPath $productPath `
        (Join-Path $PSScriptRoot 'PersonalBookNativeStubs.cs') (Join-Path $PSScriptRoot 'PersonalBookVictoryStubs.cs') `
        (Join-Path $PSScriptRoot 'PersonalBookHandoffTests.cs') 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $testOutput = @(& $executable $NegativeControl $Suite 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $expected = if ($NegativeControl -eq 'none') { 0 } else { 1 }
    $failures = @($testOutput | ForEach-Object { $_.ToString() } | Where-Object { $_ -match '^FAIL ' })
    if ($result.testExit -ne $expected -or ($NegativeControl -ne 'none' -and
        ($failures.Count -ne 1 -or $failures[0] -cne $result.expectedFailure))) {
        throw 'Unexpected result; see test.log.'
    }
    $result.status = if ($NegativeControl -eq 'none') { 'PASS_OFFLINE_ONLY' } else { 'EXPECTED_BUSINESS_REJECTION' }
}
catch { $result.status = 'FAIL'; throw }
finally { $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
