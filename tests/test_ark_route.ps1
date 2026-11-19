#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('entry', 'route')][string]$Suite = 'route',
    [ValidateSet('none', 'client-authority', 'host-authority', 'loading-guard', 'wrong-chest',
        'missing-scene', 'premature-victory', 'block-native', 'missing-entry-hook', 'missing-notice',
        'wire-mode', 'wire-reset', 'read-mode', 'read-reset', 'describe-mode', 'describe-reset',
        'pending-clear', 'loader-mode', 'scene-clears-mode', 'readiness-mode', 'checkpoint-mode',
        'checkpoint-reset', 'restore-mode', 'checkpoint-format', 'compatibility',
        'missing-reset-hook', 'reset-retry', 'drop-reset', 'pickup-reset', 'observe-reset',
        'recovery-reset', 'recovery-repeat', 'recovery-factory-flag', 'ack-factory-health', 'ack-host-down',
        'applied-admission', 'applied-tick', 'applied-factory-flag', 'same-floor-reset',
        'wire-shortcut', 'wire-shortcut-first', 'read-shortcut', 'read-shortcut-first', 'read-reset-mask',
        'describe-shortcut', 'describe-shortcut-first', 'describe-first-generation', 'shortcut-range',
        'shortcut-first-without-start', 'shortcut-rush', 'admission-shortcut', 'loader-shortcut-mode',
        'loader-shortcut-start', 'loader-shortcut-first', 'loader-normal-clear', 'loader-rush-clear',
        'readiness-shortcut-mode', 'readiness-shortcut-start', 'readiness-shortcut-first',
        'checkpoint-shortcut', 'checkpoint-shortcut-first', 'checkpoint-read-shortcut', 'checkpoint-read-first',
        'checkpoint-shortcut-validation', 'checkpoint-first-bool', 'restore-shortcut', 'restore-shortcut-first',
        'clone-index', 'clone-checkpoint', 'clone-native-load', 'clone-client-index', 'clone-client-load',
        'host-rainbow', 'wire-rainbow', 'read-rainbow', 'checkpoint-rainbow', 'restore-client-rainbow')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerFloors.cs')) {
    $SourceDirectory = Join-Path $SourceDirectory 'src'
}
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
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

$floors = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerFloors.cs') 'EtgMultiplayerPlugin'
$installer = Read-Member $floors 'InstallFloorHooks'
$members = [ordered]@{}
$extra = ''
$mutations = @{}
if ($Suite -eq 'entry') {
    foreach ($name in @('ArkInteractPrefix', 'ArkEnteredRangePostfix')) {
        $members[$name] = (Read-Member $floors $name).ToString()
    }
    $patches = @($installer.Body.Statements | Where-Object {
        $_.ToString() -match 'MethodInfo arkInteract\b|if \(arkInteract != null\)|typeof\(ArkController\)\.GetMethod\("OnEnteredRange"\)'
    } | ForEach-Object { $_.ToString() })
    if ($patches.Count -ne 3) { throw 'Ark entry hook statements missing or ambiguous.' }
    if ($NegativeControl -eq 'missing-entry-hook') { $patches = @($patches | Where-Object { $_ -notmatch 'if \(arkInteract != null\)' }) }
    $members['InstallArkEntryTestHooks'] = 'private void InstallArkEntryTestHooks(Harmony harmony) {' + ($patches -join "`n") + '}'
    $mutations = @{
        'client-authority' = @('ArkInteractPrefix', '!plugin.IsClient && plugin.hosting', 'plugin.hosting')
        'host-authority' = @('ArkInteractPrefix', '&& plugin.hosting', '')
        'loading-guard' = @('ArkInteractPrefix', '&& !gm.IsLoadingLevel', '')
        'wrong-chest' = @('ArkInteractPrefix', 'GetNearestInteractable(interactor.CenterPosition, 1f, interactor) == __instance', 'GetNearestInteractable(interactor.CenterPosition, 1f, interactor) != null')
        'missing-scene' = @('ArkInteractPrefix', 'plugin.BeginArkScene(__instance);', ';')
        'premature-victory' = @('ArkInteractPrefix', 'plugin.BeginArkScene(__instance);', 'plugin.RequestVictorySettlement();')
        'block-native' = @('ArkInteractPrefix', 'plugin.BeginArkScene(__instance);', 'plugin.BeginArkScene(__instance); return false;')
    }
    if ($NegativeControl -eq 'missing-notice') { $members['ArkEnteredRangePostfix'] = 'public static void ArkEnteredRangePostfix(ArkController __instance) {}' }
    $fixture = Join-Path $PSScriptRoot 'ArkSettlementTests.cs'
} else {
    foreach ($name in @('FloorDescriptor', 'FloorWindowState', 'PastSceneNames', 'IsPastScene', 'ValidPastRoute', 'ValidShortcutRoute',
        'pendingArkReset', 'clientArkReset', 'ArkResetPlayersPrefix', 'ResetArkPlayer', 'DescribeNativeDestination', 'BeginHostFloor',
        'BuildFloorDescriptor', 'AcceptFloorDescriptor', 'NativeFloorDestinationMatches', 'TickExplicitFloor')) {
        $members[$name] = (Read-Member $floors $name).ToString()
    }
    $boss = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerBossRushFloors.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('FloorDestinationAvailable', 'NativeBossRushFloorMatches', 'InvokeNativeFloorDestination')) {
        $members[$name] = (Read-Member $boss $name).ToString()
    }
    $rainbow = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerRainbowMode.cs') 'EtgMultiplayerPlugin'
    $members['ReadNpcRainbowMode'] = (Read-Member $rainbow 'ReadNpcRainbowMode').ToString()
    $clone = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerClone.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('CloneSetNextLevelIndex', 'CloneDelayedNextLevel', 'CloneDelayedBossrushFloor')) {
        $members[$name] = (Read-Member $clone $name).ToString()
    }
    $checkpoint = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerHostCheckpointState.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('HostCheckpoint', 'WriteCheckpointString', 'ReadCheckpointString', 'ReadCheckpointBool',
        'ReadCheckpointBytes', 'EncodeHostCheckpoint', 'DecodeHostCheckpoint')) {
        $members[$name] = (Read-Member $checkpoint $name).ToString()
    }
    $continuation = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerHostContinuation.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('HandleHostRestoreChunk', 'ApplyCheckpointNativeContext')) {
        $members[$name] = (Read-Member $continuation $name).ToString()
    }
    $reconnect = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerReconnect.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('clientRecoveryArkFactoryReset', 'ClientInventoryPreparation', 'ClearClientInventoryPreparation', 'ClientInventoryPreparationMatches',
        'RequireClientInventoryPreparation', 'PrepareRecoveryForFloorLoad')) {
        $members[$name] = (Read-Member $reconnect $name).ToString()
    }
    $completion = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerRecoveryCompletion.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('ClientRecoveryCompletion', 'SetClientRecoveryHealth', 'SetClientRecoveryArmor',
        'ApplyClientRecoveryCompletion', 'PublishClientRecoveryCompletion')) {
        $members[$name] = (Read-Member $completion $name).ToString()
    }
    $vitals = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerVitals.cs') 'EtgMultiplayerPlugin'
    $members['PlayerVitals'] = (Read-Member $vitals 'PlayerVitals').ToString()
    $recovery = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerRecoveryState.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('HostCheckpointFormat', 'RecoveryFormat', 'ClientJournalFormat',
        'RecoveryMagic', 'MaxRecoveryBytes', 'PackRecoveryFile', 'UnpackRecoveryFile')) {
        $members[$name] = (Read-Member $recovery $name).ToString()
    }
    $npc = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerNpcHostJournal.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('NpcHostJournalFormat', 'RecoveryKindNpcHost')) { $members[$name] = (Read-Member $npc $name).ToString() }
    $protocol = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs') 'WireProtocol'
    $members['CompatibilityRevision'] = (Read-Member $protocol 'CompatibilityRevision').ToString()
    $pickups = Read-Class (Join-Path $SourceDirectory 'EtgMultiplayerPickups.cs') 'EtgMultiplayerPlugin'
    foreach ($name in @('EquipmentDropAllowedPrefix', 'EquipmentPickupPrefix', 'ObserveLocalDrop', 'LocalDrop', 'EquipmentDroppedPostfix')) {
        $members[$name] = (Read-Member $pickups $name).ToString()
    }
    $resetPatch = @($installer.Body.Statements | Where-Object { $_.ToString().Contains('"ArkResetPlayersPrefix"') })
    if ($resetPatch.Count -ne 1) { throw 'Ark reset hook missing or ambiguous.' }
    $patch = if ($NegativeControl -eq 'missing-reset-hook') { '' } else { $resetPatch[0].ToString() }
    $members['InstallArkResetTestHook'] = 'private void InstallArkResetTestHook(Harmony harmony) {' + $patch + '}'
    foreach ($native in @(@('ArkController', 'ResetPlayers'), @('PlayerController', 'ResetToFactorySettings'))) {
        $nativeClass = Read-Class (Join-Path $DecompiledDirectory ($native[0] + '.cs')) $native[0]
        $extra += 'public partial class ' + $native[0] + ' {' +
            '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' +
            (Read-Member $nativeClass $native[1]).ToString() + "}`n"
    }
    $mutations = @{
        'wire-mode' = @('BuildFloorDescriptor', 'floor.pastMode | (floor.arkReset << 2)', '(floor.arkReset << 2)')
        'wire-reset' = @('BuildFloorDescriptor', 'floor.pastMode | (floor.arkReset << 2)', 'floor.pastMode')
        'read-mode' = @('AcceptFloorDescriptor', 'floor.pastMode = (byte)(packet[7] & 3);', 'floor.pastMode = 0;')
        'read-reset' = @('AcceptFloorDescriptor', 'floor.arkReset = (byte)((packet[7] >> 2) & 3);', 'floor.arkReset = 0;')
        'describe-mode' = @('DescribeNativeDestination', '(GameManager.IsGunslingerPast ? 2 : 0)', '0')
        'describe-reset' = @('DescribeNativeDestination', 'floor.arkReset = pendingArkReset;', 'floor.arkReset = 0;')
        'pending-clear' = @('BeginHostFloor', 'pendingArkReset = 0;', ';')
        'loader-mode' = @('InvokeNativeFloorDestination', 'GameManager.IsGunslingerPast = (floor.pastMode & 2) != 0;', 'GameManager.IsGunslingerPast = false;')
        'scene-clears-mode' = @('InvokeNativeFloorDestination', 'GameManager.IsGunslingerPast = (floor.pastMode & 2) != 0;', 'GameManager.IsGunslingerPast = floor.scene == "tt_bullethell" && (floor.pastMode & 2) != 0;')
        'readiness-mode' = @('NativeBossRushFloorMatches', 'GameManager.IsGunslingerPast != ((floor.pastMode & 2) != 0)', 'false')
        'checkpoint-mode' = @('EncodeHostCheckpoint', 'writer.Write(checkpoint.floor.pastMode);', 'writer.Write((byte)0);')
        'checkpoint-reset' = @('EncodeHostCheckpoint', 'writer.Write(checkpoint.floor.arkReset);', 'writer.Write((byte)0);')
        'restore-mode' = @('HandleHostRestoreChunk', '|| checkpoint.floor.pastMode != currentFloorDescriptor.pastMode', '')
        'checkpoint-format' = @('HostCheckpointFormat', '16', '15')
        'reset-retry' = @('TickExplicitFloor', 'clientArkReset = 0;', ';')
        'drop-reset' = @('EquipmentDropAllowedPrefix', 'if (ArkController.IsResettingPlayers) return true;', ';')
        'pickup-reset' = @('EquipmentPickupPrefix', 'if (ArkController.IsResettingPlayers) return true;', ';')
        'observe-reset' = @('ObserveLocalDrop', 'if (ArkController.IsResettingPlayers) return;', ';')
        'recovery-reset' = @('PrepareRecoveryForFloorLoad', 'ResetArkPlayer(player, currentFloorDescriptor.arkReset);', ';')
        'recovery-repeat' = @('PrepareRecoveryForFloorLoad', 'if (clientRecoveryInventoryPrepared || clientInventoryPreparation != null)', 'if (false)')
        'recovery-factory-flag' = @('PrepareRecoveryForFloorLoad', 'clientRecoveryArkFactoryReset = currentFloorDescriptor.arkReset == 1;', 'clientRecoveryArkFactoryReset = false;')
        'ack-factory-health' = @('ApplyClientRecoveryCompletion', '&& !clientRecoveryArkFactoryReset', '')
        'ack-host-down' = @('ApplyClientRecoveryCompletion', 'bool hostDown = life.downed && life.deaths > life.revivedDeaths;', 'bool hostDown = false;')
        'applied-admission' = @('AcceptFloorDescriptor', '(!clientRecoveryRequired || clientRecoveryApplied)', '!clientRecoveryRequired')
        'applied-tick' = @('TickExplicitFloor', '(!clientRecoveryRequired || clientRecoveryApplied)', '!clientRecoveryRequired')
        'applied-factory-flag' = @('TickExplicitFloor', 'if (clientRecoveryRequired && arkReset == 1) clientRecoveryArkFactoryReset = true;', ';')
        'same-floor-reset' = @('AcceptFloorDescriptor', 'byte arkReset = !newSession && floor.generation > myFloor && !floor.resume', 'byte arkReset = !newSession && !floor.resume')
        'wire-shortcut' = @('BuildFloorDescriptor', '(floor.shortcutFloor << 4)', '0')
        'wire-shortcut-first' = @('BuildFloorDescriptor', '(floor.firstShortcutFloor ? 128 : 0)', '0')
        'read-shortcut' = @('AcceptFloorDescriptor', 'floor.shortcutFloor = (byte)((packet[7] >> 4) & 7);', 'floor.shortcutFloor = 0;')
        'read-shortcut-first' = @('AcceptFloorDescriptor', 'floor.firstShortcutFloor = (packet[7] & 128) != 0;', 'floor.firstShortcutFloor = false;')
        'read-reset-mask' = @('AcceptFloorDescriptor', 'floor.arkReset = (byte)((packet[7] >> 2) & 3);', 'floor.arkReset = (byte)(packet[7] >> 2);')
        'describe-shortcut' = @('DescribeNativeDestination', 'floor.shortcutFloor = (byte)gm.LastShortcutFloorLoaded;', 'floor.shortcutFloor = 0;')
        'describe-shortcut-first' = @('DescribeNativeDestination', 'floor.firstShortcutFloor = gm.IsLoadingFirstShortcutFloor;', 'floor.firstShortcutFloor = false;')
        'describe-first-generation' = @('DescribeNativeDestination', 'floor.firstShortcutFloor = gm.IsLoadingFirstShortcutFloor;', 'floor.firstShortcutFloor = floor.generation == 1;')
        'shortcut-range' = @('ValidShortcutRoute', 'floor.shortcutFloor <= 4', 'true')
        'shortcut-first-without-start' = @('ValidShortcutRoute', '(!floor.firstShortcutFloor || floor.shortcutFloor != 0)', 'true')
        'shortcut-rush' = @('ValidShortcutRoute', '(floor.bossRushMode == 0 || floor.shortcutFloor == 0)', 'true')
        'admission-shortcut' = @('AcceptFloorDescriptor', '|| !ValidShortcutRoute(floor)', '')
        'loader-shortcut-mode' = @('InvokeNativeFloorDestination', 'gm.CurrentGameMode = floor.shortcutFloor == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT;', 'gm.CurrentGameMode = GameManager.GameMode.NORMAL;')
        'loader-shortcut-start' = @('InvokeNativeFloorDestination', 'gm.LastShortcutFloorLoaded = floor.shortcutFloor;', 'gm.LastShortcutFloorLoaded = 0;')
        'loader-shortcut-first' = @('InvokeNativeFloorDestination', 'gm.IsLoadingFirstShortcutFloor = floor.firstShortcutFloor;', 'gm.IsLoadingFirstShortcutFloor = false;')
        'loader-normal-clear' = @('InvokeNativeFloorDestination', 'gm.LastShortcutFloorLoaded = floor.shortcutFloor;', 'if (floor.shortcutFloor != 0) gm.LastShortcutFloorLoaded = floor.shortcutFloor;')
        'loader-rush-clear' = @('InvokeNativeFloorDestination', 'gm.LastShortcutFloorLoaded = 0;', ';')
        'readiness-shortcut-mode' = @('NativeBossRushFloorMatches', 'gm.CurrentGameMode == (floor.shortcutFloor == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT)', 'true')
        'readiness-shortcut-start' = @('NativeBossRushFloorMatches', '(floor.shortcutFloor == 0 || gm.LastShortcutFloorLoaded == floor.shortcutFloor)', 'true')
        'readiness-shortcut-first' = @('NativeBossRushFloorMatches', '(floor.shortcutFloor == 0 || gm.LastShortcutFloorLoaded == floor.shortcutFloor)', '(floor.shortcutFloor == 0 || gm.LastShortcutFloorLoaded == floor.shortcutFloor) && gm.IsLoadingFirstShortcutFloor == floor.firstShortcutFloor')
        'checkpoint-shortcut' = @('EncodeHostCheckpoint', 'writer.Write(checkpoint.floor.shortcutFloor);', 'writer.Write((byte)0);')
        'checkpoint-shortcut-first' = @('EncodeHostCheckpoint', 'writer.Write(checkpoint.floor.firstShortcutFloor);', 'writer.Write(false);')
        'checkpoint-read-shortcut' = @('DecodeHostCheckpoint', 'shortcutFloor = reader.ReadByte()', 'shortcutFloor = (byte)(reader.ReadByte() * 0)')
        'checkpoint-read-first' = @('DecodeHostCheckpoint', 'firstShortcutFloor = ReadCheckpointBool(reader)', 'firstShortcutFloor = ReadCheckpointBool(reader) && false')
        'checkpoint-shortcut-validation' = @('EncodeHostCheckpoint', '&& ValidShortcutRoute(checkpoint.floor)', '')
        'checkpoint-first-bool' = @('DecodeHostCheckpoint', 'firstShortcutFloor = ReadCheckpointBool(reader)', 'firstShortcutFloor = reader.ReadByte() != 0')
        'restore-shortcut' = @('HandleHostRestoreChunk', '|| checkpoint.floor.shortcutFloor != currentFloorDescriptor.shortcutFloor', '')
        'restore-shortcut-first' = @('HandleHostRestoreChunk', '|| checkpoint.floor.firstShortcutFloor != currentFloorDescriptor.firstShortcutFloor', '')
        'clone-index' = @('CloneSetNextLevelIndex', 'manager.SetNextLevelIndex(index);', 'manager.SetNextLevelIndex(1);')
        'clone-checkpoint' = @('CloneDelayedNextLevel', 'if (plugin.TryBeginHostCheckpoint(plugin.DescribeNativeDestination(null, true), true, null)) return;', ';')
        'clone-native-load' = @('CloneDelayedNextLevel', 'manager.DelayedLoadNextLevel(delay);', ';')
        'clone-client-index' = @('CloneSetNextLevelIndex', 'plugin == null || !plugin.sessionStarted || !plugin.IsClient', 'true')
        'clone-client-load' = @('CloneDelayedNextLevel', 'plugin == null || !plugin.sessionStarted || !plugin.IsClient', 'true')
        'host-rainbow' = @('BeginHostFloor', 'floor.rainbow = GameStatsManager.Instance.rainbowRunToggled;', 'floor.rainbow = false;')
        'wire-rainbow' = @('BuildFloorDescriptor', '(floor.rainbow ? 2 : 0)', '0')
        'read-rainbow' = @('AcceptFloorDescriptor', 'floor.rainbow = (packet[24] & 2) != 0;', 'floor.rainbow = false;')
        'checkpoint-rainbow' = @('DecodeHostCheckpoint', 'checkpoint.floor.rainbow = checkpoint.native.rainbow;', 'checkpoint.floor.rainbow = false;')
        'restore-client-rainbow' = @('ApplyCheckpointNativeContext', 'if (!IsClient) GameStatsManager.Instance.rainbowRunToggled = context.rainbow;', 'GameStatsManager.Instance.rainbowRunToggled = context.rainbow;')
    }
    if ($NegativeControl -eq 'compatibility') {
        $members['CompatibilityRevision'] = 'public const int CompatibilityRevision = 288;'
    }
    $fixture = Join-Path $PSScriptRoot 'ArkRouteTests.cs'
}
if ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
} elseif ($NegativeControl -notin @('none', 'missing-entry-hook', 'missing-notice', 'missing-reset-hook', 'compatibility') -or
    ($Suite -eq 'entry' -and $NegativeControl -in @('missing-reset-hook', 'compatibility')) -or
    ($Suite -eq 'route' -and $NegativeControl -in @('missing-entry-hook', 'missing-notice'))) {
    throw "Negative control $NegativeControl is not part of $Suite suite."
}
$generated = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n" + $extra
Write-Output "ARK_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'ArkSourceMembers.cs'
$executable = Join-Path $output 'ArkTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = $(if ($Suite -eq 'route') { 1034 } else { 1018 }); suite = $Suite; negativeControl = $NegativeControl
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false
    boundary = 'Extracted product entry, complete Describe/Begin/codec/Accept/Tick, CloneSetNextLevelIndex/CloneDelayedNextLevel/CloneDelayedBossrushFloor, route validators and destination matching, loader, ReadNpcRainbowMode, checkpoint envelope, restore admission and native context apply, three pickup hooks, complete recovery preparation and ACK apply/publish; native ResetPlayers/ResetToFactorySettings source. Clone tests supply the native HandleCloneEffect target index formula; its coroutine and transpiler are not executed. The loader stand-in calls the rainbow reader; native rainbow call-site transpilers are not exercised. Engine, checkpoint barrier capture, delayed loader, native first consumption, readiness outside route matching, inventory restoration, host continuation orchestration, post-install Applied notification, completion capture/lease validation, native context and player payload serialization, journal serialization, chunk transport and equipment endpoints are stand-ins. No native generation, aiming, Unity, Steam or pixel acceptance.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $name) -Destination $output }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable", $generatedPath, $fixture)
    if ($Suite -eq 'route') {
        $arguments += Join-Path $SourceDirectory 'BossRushRoutes.cs'
        $arguments += Join-Path $PSScriptRoot 'ShortcutRouteTests.cs'
    }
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
    if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0) { throw 'Offline Ark fixture failed; see test.log.' }
    if ($NegativeControl -ne 'none') { throw 'Negative control escaped the business assertions.' }
    $result.status = 'PASS_OFFLINE_ONLY'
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
