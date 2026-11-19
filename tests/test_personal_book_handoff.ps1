#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-raw-handoff', 'missing-level-book', 'old-coroutines', 'old-bookmarks', 'opening-stays', 'closing-stays', 'queued-turn-stays', 'untracked-card', 'confirm-cancelled-card')]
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
    issue = 1270; status = 'NOT_RUN'; negativeControl = $NegativeControl
    expectedFailure = $expectedFailures[$NegativeControl]
    compileExit = $null; testExit = $null; nativeUnityExecution = $false; window = 'NOT_USED'
    boundary = 'Full product PersonalBook partial and source-projected PersonalPause handoff methods; listed native methods with real Harmony. Unity coroutine scheduling, pages/cache creation, GUI/resources/input/time are observable fixture endpoints, not Unity. Scheduler advances one MoveNext per explicit step and never drains a yielded iterator. Native book close tail and page Disable execute. Native LoadPageUIAtPath/PrecacheAllData and actual resource destruction are not executed.'
    nativeMethods = $nativeMembers
    cleanup = 'Retained dedicated output for independent execution review; no automatic deletion.'
}
try {
    $compile = @(& $compiler '/nologo' '/noconfig' '/langversion:5' '/optimize-' '/utf8output' '/codepage:65001' `
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')" `
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')" `
        "/reference:$(Join-Path $output '0Harmony.dll')" "/out:$executable" $generatedPath $productPath `
        (Join-Path $PSScriptRoot 'PersonalBookNativeStubs.cs') (Join-Path $PSScriptRoot 'PersonalBookHandoffTests.cs') 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $testOutput = @(& $executable $NegativeControl 2>&1)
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
