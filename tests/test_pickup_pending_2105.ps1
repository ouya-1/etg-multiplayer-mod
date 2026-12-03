param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$GameDirectory,
    [ValidateSet('NoTerminalSettlement', 'DropUnresolvedFence')][string]$NegativeControl,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $temp -or (Test-Path -LiteralPath $out)) { throw 'Use a fresh TEMP child' }
$null = New-Item -ItemType Directory -Path $out
$product = Join-Path $out 'Product.cs'
$members = @{
    'EtgMultiplayerPickups.cs' = @(
        'MsgPickupDrop', 'MsgPickupSpawn', 'MsgPickupRemove', 'MsgPickupAck', 'MsgPickupDropAck', 'MsgPickupRetract',
        'PickupHeaderSize', 'PickupSpawnLength', 'PickupRetryInterval', 'PickupRetractResendInterval', 'PickupRetractResendCount',
        'PickupWaitTtl', 'PickupSpawnRetryLimit',
        'PickupDropRecoveryInterval', 'PickupOutcomeRecoveryInterval', 'PickupSpawnCapacity', 'PickupOutcomeCapacity',
        'PickupOutstandingCapacity', 'PickupGrantJournalCapacity', 'PickupDropJournalCapacity', 'DropReceiptWindowSize', 'DropReceiptPeerCapacity',
        'NetPickup', 'LocalDrop', 'PendingDrop', 'PickupOutcome', 'PickupWait', 'DropReceiptWindow', 'netPickupsById', 'netPickupsByObject',
        'pendingLocalDrops', 'pendingDrops', 'dropReceiptWindows', 'pendingPickupSpawns',
        'pickupSpawnRetryAt', 'scratchPickupSpawns', 'pickupDefinitionsLogged', 'pickupSpawnFailuresLogged',
        'pickupSpawnCursor', 'pendingDropCursor', 'pickupOutcomes', 'pickupOutcomeCapacityBlocked', 'pickupOutcomeCursor', 'scratchPendingDropSnapshot',
        'scratchPendingRetracts', 'deferredPickupOutcomes', 'pickupOutcomeRecovery', 'pickupOutcomeScene',
        'pickupOutcomeRecoveryTurn', 'pickupOutcomesDeferred', 'pickupOutcomeDeferPeak', 'pickupOutcomeWaits',
        'pickupOutcomeWaitPeak', 'completedPickupGrants', 'retiredPickupObjects', 'nextPickupNetId', 'nextDropId',
        'pickupSnapshotTimer', 'pendingRecoveryPickupAcks', 'BuildPickupMessage', 'ReadPickupMessage',
        'BuildPickupControl', 'SendPendingDrop', 'HandlePickupSpawn', 'HandlePickupRemove', 'RemovePendingRetract',
        'HasHostPickupCapacity', 'CommitHostPickup', 'HandlePickupAck', 'CanAdmitLocalPickupDrop', 'EquipmentDropAllowedPrefix',
        'GroundedLocalDrop', 'SendPickupDropReceipt',
        'EnqueueDeferredPickupOutcome', 'QueuePickupOutcome', 'DrainDeferredPickupOutcomes', 'FinishClientPickupOutcome',
        'TryAcquireSharedPickup', 'AcknowledgeDurablePickupGrants', 'HandlePickupDrop', 'HandlePickupDropAck',
        'HandlePickupRetract', 'SendPickupRetract', 'TickPendingDropRetracts', 'TickPendingDrops', 'DrainPendingPickupSpawns',
        'ClearFloorPickupAcquisitions', 'ClearDeferredPickupOutcomes', 'ClearPickupState', 'ResetPickupSession', '?scratchPickupSnapshot')
    'EtgMultiplayerPickupState.cs' = @('PickupState', 'MaxPickupStateBytes', 'PickupStateMinimum', 'PickupStateEncodedSize',
        'TryMetronomeLayout', 'TryMetronomeGun', 'EncodePickupStateCore', 'DecodePickupStateCore')
    'EtgMultiplayerPickupAcquisition.cs' = @('PickupAcquisition', 'pickupAcquisitions', 'pickupAcquisitionGeneration',
        'PickupAcquisitionCurrent', 'PickupAcquisitionOwned', 'ClearPickupAcquisitions')
    'EtgMultiplayerHeartStorageDrops.cs' = @('HeartStorageDropOrigin', 'HeartStorageDropSource', 'pendingHeartStorageDropSpawns',
        'heartStorageDropSources', 'HeartStorageWithdrawCapacityPrefix', 'IsHeartStorageDrop', 'heartStoragePaidDrops')
}
if ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerHeartStorageDrops.cs')).Contains('plugin.heartLocalHalfHearts')) {
    $members['EtgMultiplayerHeartStorage.cs'] = @('heartLocalHalfHearts')
}
$usings = @('System.IO', 'Dungeonator')
$inputs = @()
$references = @()
if ($GameDirectory) {
    $game = (Resolve-Path -LiteralPath $GameDirectory).Path
    $decompiled = Join-Path $game 'multiplayer_mod/decompiled'
    $gun = [IO.File]::ReadAllText((Join-Path $decompiled 'Gun.cs'))
    $player = [IO.File]::ReadAllText((Join-Path $decompiled 'PlayerController.cs'))
    $pickups = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPickups.cs'))
    $throw = [regex]::Match($gun, '(?ms)^\tpublic bool CeaseAttack\([^)]*\)\s*\{(.*?)^\t\tif \(!m_isCurrentlyFiring\)')
    $resize = [regex]::Match($player, '(?ms)^\tpublic void UpdateInventoryMaxItems\(\)\s*\{.*?^\t\}')
    $drop = [regex]::Match($player, '(?ms)^\tpublic DebrisObject DropActiveItem\([^)]*\).*?^\t\t(if \(activeItems.Contains\(item\)\)\s*\{.*?^\t\t\})')
    $throwHook = [regex]::Match($pickups, '(?ms)^ {12}harmony\.Patch\(typeof\(Gun\)\.GetMethod\("ThrowGun", all\),.*?\);')
    $dropPrefix = [regex]::Match($pickups, '(?ms)^ {16}harmony\.Patch\(typeof\(PlayerController\)\.GetMethod\(method, all\),.*?\);')
    $dropPostfix = [regex]::Match($pickups, '(?ms)^ {12}harmony\.Patch\(typeof\(PlayerController\)\.GetMethod\("DropActiveItem", all\),.*?\);')
    if (!($throw.Success -and $resize.Success -and $drop.Success -and $throwHook.Success -and $dropPrefix.Success -and $dropPostfix.Success)) {
        throw 'Native drop order or Harmony binding not found'
    }
    $native = Join-Path $out 'NativeOrder.cs'
    [IO.File]::WriteAllText($native, @"
using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
public partial class Gun {
    public bool CeaseAttack() { $($throw.Groups[1].Value) return false; }
}
public partial class PlayerController {
    $($resize.Value)
    [MethodImpl(MethodImplOptions.NoInlining)]
    public DebrisObject DropActiveItem(PlayerItem item, float overrideForce = 4f, bool isDeathDrop = false)
    { $($drop.Groups[1].Value) return null; }
}
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
    private static void BindNativeDropOrder(Harmony harmony) {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type hooks = typeof(EtgMultiplayerPlugin);
        const string method = "DropActiveItem";
        $($throwHook.Value)
        $($dropPrefix.Value)
        $($dropPostfix.Value)
    }
} }
"@)
    $members['EtgMultiplayerPickups.cs'] += @('ObserveLocalDrop', 'EquipmentDroppedPostfix', 'ThrowGunPostfix', 'ThrownGunGroundedPostfix')
    if ($throwHook.Value.Contains('GunThrowCapacityPrefix')) { $members['EtgMultiplayerPickups.cs'] += 'GunThrowCapacityPrefix' }
    $inputs += @($native, (Join-Path $PSScriptRoot 'PickupPending2105NativeOrderTests.cs'))
    $usings += 'HarmonyLib'
    foreach ($dependency in '0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll') {
        Copy-Item -LiteralPath (Join-Path $game "BepInEx/core/$dependency") -Destination $out
    }
    $references += @('-define:NATIVE_DROP_ORDER', "-r:$out/0Harmony.dll")
}
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $SourceDirectory -Out $product -Usings $usings -Members $members
$productText = [IO.File]::ReadAllText($product)
if ($NegativeControl) {
    $anchor, $replacement, $expectedFailure = if ($NegativeControl -eq 'NoTerminalSettlement') {
        '!attempt.rejected)', 'attempt != null)', 'FAIL known rejections settle instead of blocking the client checkpoint'
    } else {
        'entry.Value.attempted && !entry.Value.completed', 'entry.Value.consumed && !entry.Value.completed',
            'FAIL unknown attempted native result is not replayed or acknowledged'
    }
    if ([regex]::Matches($productText, [regex]::Escape($anchor)).Count -ne 1) { throw "Negative control anchor not unique: $NegativeControl" }
    $productText = $productText.Replace($anchor, $replacement)
}
[IO.File]::WriteAllText($product, "using PeerHandle = System.Int32;`n" + $productText)
$previous = @(& git -C $project show '2957d096:src/EtgMultiplayerPickups.cs') -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'Baseline unavailable' }
$method = [regex]::Matches($previous, '(?ms)^        private void DrainPendingPickupSpawns\(\).*?^        \}')
if ($method.Count -ne 1) { throw 'Baseline drain not unique' }
$baseline = Join-Path $out 'Baseline.cs'
[IO.File]::WriteAllText($baseline, "using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    $method[0].Value.Replace('DrainPendingPickupSpawns', 'DrainPendingPickupSpawnsBaseline').Replace('pickupSpawnRetryAt', 'baselineRetryAt') + "`n}}")
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'PickupPending2105.exe'
& $compiler -nologo -noconfig -utf8output -langversion:5 -optimize+ -r:System.dll -r:System.Core.dll "-out:$exe" `
    @references $product $baseline (Join-Path $PSScriptRoot 'PickupPending2105Tests.cs') @inputs 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "PICKUP_2105_COMPILE_FAILED $out" }
$result = @(& $exe | Tee-Object -FilePath (Join-Path $out 'run.log'))
$testExit = $LASTEXITCODE
$result
if ($NegativeControl) {
    if ($testExit -ne 1 -or $result -cnotcontains $expectedFailure -or -not ($result -match '^PICKUP_2105 checks=\d+ failures=[1-9]\d* ')) {
        throw "PICKUP_2105_NEGATIVE_CONTROL_NOT_DETECTED $NegativeControl $out"
    }
    Write-Output "PICKUP_2105_NEGATIVE_CONTROL_DETECTED $NegativeControl"
} elseif ($testExit -ne 0) { throw "PICKUP_2105_FAILED $out" }
