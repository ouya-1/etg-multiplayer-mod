[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$DecompiledRoot,
    [ValidateSet('None', 'Source', 'Restore', 'Reach', 'Activation', 'WorldCapture', 'WorldRestore')][string]$Mutation = 'None',
    [switch]$SchemaOnly,
    [switch]$OrdinalCrash
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 with -NoProfile is required.' }
if ($SchemaOnly -and $Mutation -ne 'None') { throw 'SchemaOnly does not run the r2 mutation cases.' }
if ($OrdinalCrash -and ($SchemaOnly -or $Mutation -ne 'None')) { throw 'OrdinalCrash is a separate process-lifetime suite.' }
$legacyRevision = 'e1e97d57b67147c359358628a063e949e87890ed'
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (-not $DecompiledRoot) { $DecompiledRoot = Join-Path $game 'multiplayer_mod/decompiled' }
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$output = Join-Path $tempRoot ('etgm-npc-jail-key-tests-' + [guid]::NewGuid().ToString('N'))
$scratch = Join-Path $output 'scratch'
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Read-Members([string]$Path, [string]$Type, [string[]]$Names, [switch]$AllowMissing) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse error in ${Path}: $($errors[0])" }
    $root = $tree.GetRoot()
    $emitted = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq $Type -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($name -eq 'SubmitActiveProfile') { $nodes = @($nodes | Where-Object { $_.ParameterList.Parameters.Count -eq 5 }) }
        if ($AllowMissing -and $nodes.Count -eq 0) { continue }
        if ($nodes.Count -ne 1) { throw "Expected one member: $Path $Type.$name; found $($nodes.Count)" }
        if ($emitted.Add($nodes[0].SpanStart)) { $nodes[0].ToFullString() }
    }
}
function Invoke-OwnedProcess([string]$Name, [string]$Executable, [string[]]$Arguments, [string]$StopAtMarker) {
    $parameters = @{
        FilePath = $Executable; WorkingDirectory = $scratch; WindowStyle = 'Hidden'; PassThru = $true
        RedirectStandardOutput = (Join-Path $output ($Name + '.log'))
        RedirectStandardError = (Join-Path $output ($Name + '.err.log'))
    }
    if ($Arguments.Count) { $parameters.ArgumentList = $Arguments }
    $process = Start-Process @parameters
    $processes.Add($process)
    if ($StopAtMarker) {
        try {
            $timer = [Diagnostics.Stopwatch]::StartNew()
            while (!(Test-Path -LiteralPath $StopAtMarker) -and !$process.WaitForExit(50) -and $timer.Elapsed.TotalSeconds -lt 20) { }
            if (!(Test-Path -LiteralPath $StopAtMarker) -or $process.HasExited) {
                Get-Content -LiteralPath (Join-Path $output ($Name + '.log')) | Write-Host
                throw "Crash fixture did not stop at $Name"
            }
        } finally {
            if (!$process.HasExited) { Stop-Process -InputObject $process -Force -ErrorAction Stop }
            if (!$process.WaitForExit(5000)) { throw "Owned crash fixture is still running: $Name" }
        }
        return $process.ExitCode
    }
    $waits = 0
    while (-not $process.WaitForExit(1000)) {
        $waits++
        if ($waits % 15 -eq 0) { Write-Host "NPC_JAIL_WAIT stage=$Name seconds=$waits pid=$($process.Id)" }
    }
    return $process.ExitCode
}
Assert-NoReparse $tempRoot
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
$null = New-Item -ItemType Directory -Path $scratch
$owner = (Get-Acl -LiteralPath $output).Owner
$result = [ordered]@{
    sourceDirectory = $source; sourceHead = $(if (-not (& git -C $source rev-parse --show-prefix)) { & git -C $source rev-parse HEAD })
    outputDirectory = $output; status = 'NOT_RUN'; stage = 'extraction'
    compileExit = $null; testExit = $null; cases = $null; checks = $null; failures = $null
    infrastructure = $null; compileErrors = @(); compileWarnings = $null; mutation = $Mutation
    schemaOnly = $SchemaOnly.IsPresent; legacySourceRevision = $legacyRevision
    tradeCodecSource = 'src/NpcTradeLedger.cs'
    negativeControl = $null; cleanup = 'NOT_RUN'; nativeUnity = $false; windowPairing = $false
    boundaries = @(
        'Extracted product kind/capture/codec, pickup prefix/filter/reach/claim/remove, deferred outcome queue and drain, personal template materialization, client journal capture/codec, inventory codec, disk framing and restore transaction execute.'
        'Native NPCCellKeyItem source, AcquirePuzzleItem, ClearPerLevelData and InteractableLock.Interact/ForceUnlock execute; Harmony patches the fixture native methods.'
        'Unity scene/render/physics and database creation, network packet delivery, ordinary equipment installation, NPC contribution/income payloads and outer recovery receipts are controlled fixture boundaries.'
        'Jail FSM fixtures model active hierarchy and scene enumeration, first Start and repeated RestartOnEnable, selection, variables and Ledge event advancement; the installed PlayMaker engine and actual scene generation do not execute.'
        'Pitfall invokes the native MaybeRespawnIfImportant against fixture LootEngine/world creation. No real physics or installed game process executes.'
        'Mutations disable product source/restore/activation wiring or restore unlimited jail reach; these are interface negative controls, not historical product revisions.'
        'No native save executes. Product client persistence, background file writing, and durable grant acknowledgement run against journals inside owned scratch.'
        'Schema cases use the base revision client v12 encoder and file packer, current stock v18 codec and kind-specific admission; SchemaOnly skips the r2 source and lifecycle cases. Nonempty Gunsling tasks and nonempty Shop/Winchester business remain outside this fixture.'
        'The complete product NpcTradeLedger.cs supplies Empty, WriteJournal, ReadJournal, Decode and ValidateOwner; trade capture explicitly supplies a real empty journal, without executing trade transactions.'
    )
}
$failure = $null
Write-Output "NPC_JAIL_OUTPUT=$output"
try {
    $roslyn = Join-Path $game 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $roslyn $assembly)
    }
    $legacyMembers = [ordered]@{
        'EtgMultiplayerRecoveryJournal.cs' = @('EncodeClientJournal')
        'EtgMultiplayerRecoveryState.cs' = @('ClientJournalFormat','PackRecoveryFile')
    }
    $legacyProduct = [Text.StringBuilder]::new()
    $null = $legacyProduct.AppendLine('using System; using System.Collections.Generic; using System.IO; using System.Text; using System.Security.Cryptography; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $legacyMembers.Keys) {
        $legacyText = & git -C $source show ($legacyRevision + ':src/' + $file)
        if ($LASTEXITCODE -ne 0) { throw "Legacy schema source unavailable: $legacyRevision $file" }
        $legacyPath = Join-Path $scratch ('legacy-' + $file + '.txt')
        [IO.File]::WriteAllText($legacyPath, ($legacyText -join "`n"))
        foreach ($member in (Read-Members $legacyPath 'EtgMultiplayerPlugin' $legacyMembers[$file])) {
            $renamed = $member.Replace('EncodeClientJournal(', 'EncodeLegacyClientJournal12(').
                Replace('PackRecoveryFile(', 'PackLegacyRecoveryFile12(').
                Replace('ClientJournalFormat', 'LegacyClientJournalFormat12')
            $null = $legacyProduct.AppendLine($renamed)
        }
    }
    $null = $legacyProduct.AppendLine('}}')
    [IO.File]::WriteAllText((Join-Path $scratch 'LegacySchemaMembers.cs'), $legacyProduct.ToString())
    $members = [ordered]@{
        'EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes','PickupStateMinimum','PassivePickedThisRun','ActivePickedThisRun',
            'PickupState','EquipmentKind','CapturePickupState','CapturePickupStateCore','PickupStateEncodedSize',
            'TryMetronomeLayout','TryMetronomeGun','EncodePickupState','EncodePickupStateCore','DecodePickupState','DecodePickupStateCore')
        'EtgMultiplayerPickups.cs' = @('NetPickup','LocalDrop','PendingDrop','PickupOutcome','EquipmentPickupPrefix',
            'FilterEquipmentPickup','ClaimIsInReach','FinishClientPickupOutcome','TryAcquireSharedPickup','TrackPickup',
            'CreateOwnedSharedPickup','UnregisterPickup','HandlePickupClaim','CommitHostPickup','HandlePickupRemove',
            'BuildPickupMessage','ReadPickupMessage','HandlePickupSpawn','RegisterOwnedHostPickup','IsCompletePickupStatePacket',
            'SendPickupClaim','BuildPickupControl','AlignSharedPickup','pendingRecoveryPickupAcks','AcknowledgeDurablePickupGrants',
            'PickupRetryInterval','pickupSpawnRetryAt','deferredPickupOutcomes','EnqueueDeferredPickupOutcome','DrainDeferredPickupOutcomes',
            'pickupOutcomesDeferred','pickupOutcomeDeferPeak','pickupOutcomeWaits','pickupOutcomeWaitPeak')
        'EtgMultiplayerPickupAcquisition.cs' = @('PickupAcquisition','pickupAcquisitions','pickupAcquisitionGeneration',
            'PickupAcquisitionCurrent','PickupAcquisitionOwned')
        'EtgMultiplayerActiveEffects.cs' = @('RestoreActiveItemOrdinal','PendingActiveItemRequest','activeItemPending',
            'SubmitActiveProfile','SendActiveItemRequest','BuildActiveItemRequest','ActiveItemRetryInterval','ActiveItemGiveUpSeconds',
            'ActiveItemUseDatagramSize','MsgActiveItemUse','ActiveItemProfileOffset','ActiveItemRequestFlagsOffset','ActiveItemAnswerResendInterval',
            'lastActiveItemRequestPacket','lastActiveItemRequestByProfile')
        'EtgMultiplayerMod.cs' = @('BuildPacket','WritePacketHeader')
        'EtgMultiplayerWorldLoot.cs' = @('PersonalLootTemplate','personalLootSequence','RegisterPersonalWorldLoot','MaterializePersonalLoot',
            'BackfillPersonalLootForLateJoins','CanCollectWorldConsumable','TryAcquireWorldConsumable',
            'IsOwnedOrNonGroundPickup','HealthPickedUpField','KeyPickedUpField')
        'EtgMultiplayerSharing.cs' = @('IsSecretRoom','IsOpenedSecretRoom')
        'EtgMultiplayerReconnect.cs' = @('ClientRecoverySaveResult','MarkClientRecoveryDirty','PersistClientRecovery',
            'CompleteClientRecoveryWrite','SaveClientRecovery','TickClientRecoveryPersistence','SetRecoveryError')
        'EtgMultiplayerHeartStorageDrops.cs' = @('IsHeartStorageDrop','HeartStorageDropSource')
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoveryMagic','RecoveryFormat','HostCheckpointFormat','ClientJournalFormat',
            'RecoveryEquipment','RecoveryInventory','CaptureRecoveryEquipment','CaptureRecoveryInventory','RequireRecovery',
            'ValidateRecoveryInventory','WriteRecoveryEquipment','ReadRecoveryEquipment','EncodeRecoveryInventory','DecodeRecoveryInventory',
            'RecoveryBodyFormat','PackRecoveryFile','UnpackRecoveryFile','RecoveryPersistSeconds','WriteRecoveryFileCore','ReadRecoveryFile')
        'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal','EncodeClientJournal','DecodeClientJournal','CaptureClientJournal',
            'DurableActiveItemOrdinal','CaptureActiveItemOrdinalReservation')
        'EtgMultiplayerRecoveryPickupState.cs' = @('EncodeRecoveryPickupState','DecodeRecoveryPickupState')
        'EtgMultiplayerRecoveryRecordRefs.cs' = @('ReadRecoveryVitalsRecord','ReadRecoveryEquipmentText')
        'EtgMultiplayerScoreboard.cs' = @('CardItemsText','RecoveryInventoryItems','AddRecoveryItem')
        'EtgMultiplayerNpcTradeStorage.cs' = @('ValidateNpcTradeEquipment','EncodeNpcTradeEquipment','DecodeNpcTradeEquipment',
            'WriteNpcTradeJournal','ReadNpcTradeJournal')
        'EtgMultiplayerRecoveryCommit.cs' = @('RestoreClientJournalTransaction','CleanupClientRecoveryStage')
        'EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulRecovery','GunSoulPileRecovery','GunSoulBonfireRecovery',
            'WriteGunSoulRecovery','ReadGunSoulRecovery')
        'EtgMultiplayerCrestRecovery.cs' = @('CrestRecoverySnapshot','CaptureCrestRecoveryInventory',
            'ValidateCrestRecovery','CaptureCrestRecovery','WriteCrestRecovery','ReadCrestRecovery',
            'RestoreCrestTransactions','RestoreCrestRecovery','RetainMountedCrestBindings')
        'EtgMultiplayerCrestOffering.cs' = @('CrestOfferingTransaction','crestOfferings','crestOfferingItems',
            'crestOfferingEpoch','CrestItemToken')
        'EtgMultiplayerCrestState.cs' = @('CrestDoorBinding','CrestDoorOffering')
        'EtgMultiplayerHostCheckpointState.cs' = @('ReadCheckpointBool')
        'EtgMultiplayerDoorLock.cs' = @('DoorIdFor')
    }
    $pickups = Join-Path $source 'src/EtgMultiplayerPickups.cs'
    if (Read-Members $pickups 'EtgMultiplayerPlugin' @('PickupWait') -AllowMissing) {
        $members['EtgMultiplayerPickups.cs'] += @('PickupWait','PickupWaitTtl','PickupSpawnCapacity','PickupOutcomeCapacity',
            'PickupOutcomeRecoveryInterval','QueuePickupOutcome','pickupOutcomeRecovery','pickupOutcomeScene','pickupOutcomeRecoveryTurn')
    }
    $hasPickupCapacity = [bool](Read-Members $pickups 'EtgMultiplayerPlugin' @('HasHostPickupCapacity') -AllowMissing)
    if ($hasPickupCapacity) {
        $members['EtgMultiplayerPickups.cs'] += @('HasHostPickupCapacity','pickupOutcomeCapacityBlocked',
            'PickupOutstandingCapacity','PickupGrantJournalCapacity','PickupDropJournalCapacity')
        $members['EtgMultiplayerWorldLoot.cs'] += 'IsPendingPersonalLoot'
    }
    $result.pickupCapacityProjection = $hasPickupCapacity
    $imports = 'using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Net; using System.Text; using System.Reflection; using System.Security.Cryptography; using UnityEngine; using Dungeonator; using HarmonyLib; using PeerHandle = System.Int32;'
    $product = [Text.StringBuilder]::new()
    $null = $product.AppendLine($imports + ' namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $members.Keys) {
        foreach ($member in (Read-Members (Join-Path $source ('src/' + $file)) 'EtgMultiplayerPlugin' $members[$file])) {
            $null = $product.AppendLine($member)
        }
    }
    $null = $product.AppendLine('} public static class DoorLockWire { public const byte ClassInteractableLock = 1;')
    foreach ($member in (Read-Members (Join-Path $source 'src/EtgMultiplayerDoorLockWire.cs') 'DoorLockWire' @('ComputeDoorId'))) {
        $null = $product.AppendLine($member)
    }
    $null = $product.AppendLine('}}')
    $productText = $product.ToString()
    $statement = if ($Mutation -eq 'Source') { 'RegisterPersonalWorldLoot(pickup, CapturePickupState(pickup), false);' }
        elseif ($Mutation -eq 'Restore') { 'RestoreNpcJailRecovery(restore);' }
        elseif ($Mutation -eq 'Reach') { 'return keyRoom != null && remoteRoom != null && keyRoom != remoteRoom;' }
        elseif ($Mutation -eq 'WorldCapture') { 'journal.gunSoulWorldSequence = gunSoulCompletedSequence;' }
        elseif ($Mutation -eq 'WorldRestore') { 'gunSoulWorldOnlineStartSequence = restore.snapshot.gunSoulWorldSequence ?? 0u;' } else { '' }
    if ($statement) {
        if ([regex]::Matches($productText, [regex]::Escape($statement)).Count -ne 1) { throw 'Mutation statement is not unique.' }
        $replacement = if ($Mutation -eq 'Reach') { 'return true;' }
            elseif ($Mutation -eq 'WorldCapture') { 'journal.gunSoulWorldSequence = 0u;' } else { '' }
        $productText = $productText.Replace($statement, $replacement)
    }
    [IO.File]::WriteAllText((Join-Path $scratch 'ProductMembers.cs'), $productText)
    foreach ($file in @('EtgMultiplayerNpcJailKey.cs','EtgMultiplayerNpcJailRecovery.cs')) {
        $partialText = [IO.File]::ReadAllText((Join-Path $source ('src/' + $file)))
        if ($Mutation -eq 'Activation' -and $file -eq 'EtgMultiplayerNpcJailRecovery.cs') {
            $activation = 'if (binding == null || binding.target != __instance || binding.applied || !__instance.Fsm.Started) return;'
            if ([regex]::Matches($partialText, [regex]::Escape($activation)).Count -ne 1) { throw 'Activation boundary is not unique.' }
            $partialText = $partialText.Replace($activation, 'if (binding == null || binding.target != __instance || binding.applied || !__instance.Fsm.Started || binding != null) return;')
        }
        [IO.File]::WriteAllText((Join-Path $scratch $file), $partialText)
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcJailKeyTests.cs') -Destination $scratch
    $floorScenes = Join-Path $source 'src/EtgMultiplayerFloorScenes.cs'
    if (Test-Path -LiteralPath $floorScenes) { Copy-Item -LiteralPath $floorScenes -Destination $scratch }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcEmptyRecoveryDependencies.cs') -Destination $scratch
    Copy-Item -LiteralPath (Join-Path $source 'src/NpcTradeLedger.cs') -Destination $scratch
    Copy-Item -LiteralPath (Join-Path $source 'src/EtgMultiplayerProjectileWire.cs') -Destination $scratch
    Copy-Item -LiteralPath (Join-Path $source 'src/EtgMultiplayerCrestOfferingWire.cs') -Destination $scratch
    foreach ($dependency in 'EtgMultiplayerRecoveryFileWriter.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatCatalogHello.cs',
            'EtgMultiplayerRecoveryPickupRefs.cs','EtgMultiplayerCompatEquipmentRefs.cs','EtgMultiplayerPacketSlice.cs') {
        Copy-Item -LiteralPath (Join-Path $source ("src/$dependency")) -Destination $scratch
    }
    Copy-Item -LiteralPath (Join-Path $decompiled 'NPCCellKeyItem.cs') -Destination $scratch
    Copy-Item -LiteralPath (Join-Path $decompiled 'GungeonFlags.cs') -Destination $scratch
    $nativeMembers = [ordered]@{
        'PlayerController' = @('AcquirePuzzleItem','ClearPerLevelData')
        'InteractableLock' = @('InteractableLockMode','IsLocked','IsBusted','Suppress','lockMode','OnUnlocked',
            'UnlockAnimName','NoKeyAnimName','IdleAnimName','SpitAnimName','m_lockHasSpit','m_lockHasLaughed',
            'Interact','ForceUnlock','OnExitRange')
        'DebrisObject' = @('MaybeRespawnIfImportant')
        'InteractableDoorController' = @('WorldLocks','OpensAutomaticallyOnUnlocked','m_hasOpened','Update','IsValidForUse','Open')
    }
    $native = [Text.StringBuilder]::new()
    $null = $native.AppendLine('using System; using System.Collections.Generic; using UnityEngine; using Dungeonator;')
    foreach ($type in $nativeMembers.Keys) {
        $null = $native.AppendLine("public partial class $type {")
        foreach ($member in (Read-Members (Join-Path $decompiled ($type + '.cs')) $type $nativeMembers[$type])) {
            if ($type -eq 'DebrisObject') {
                $member = $member.Replace('invalidUntilGrounded: true, !(componentInChildren is CurrencyPickup)',
                    'invalidUntilGrounded: true, doDefaultItemPoof: !(componentInChildren is CurrencyPickup)')
            }
            $null = $native.AppendLine($member)
        }
        $null = $native.AppendLine('}')
    }
    [IO.File]::WriteAllText((Join-Path $scratch 'NativeMembers.cs'), $native.ToString())
    $result.productMembers = $members
    $result.nativeMembers = $nativeMembers
    foreach ($library in @('0Harmony.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $game ('BepInEx/core/' + $library)) -Destination $scratch
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $scratch 'NpcJailKeyTests.exe'
    $arguments = @('/nologo','/utf8output','/codepage:65001','/langversion:5','/target:exe','/optimize-',
        ('/out:"{0}"' -f $executable),('/reference:"{0}"' -f (Join-Path $scratch '0Harmony.dll')))
    if ($hasPickupCapacity) { $arguments += '/define:NPC_JAIL_PICKUP_CAPACITY' }
    $arguments += @(Get-ChildItem -LiteralPath $scratch -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { '"{0}"' -f $_.FullName })
    $result.stage = 'compile'
    $result.compileExit = Invoke-OwnedProcess 'compile' $compiler $arguments
    $compileLog = [IO.File]::ReadAllText((Join-Path $output 'compile.log')) + [IO.File]::ReadAllText((Join-Path $output 'compile.err.log'))
    $result.compileErrors = @([regex]::Matches($compileLog, '(?m)^.*error CS[0-9]+:.*$') | ForEach-Object Value)
    $result.compileWarnings = [regex]::Matches($compileLog, 'warning CS[0-9]+:').Count
    if ($result.compileExit -ne 0) {
        $result.status = 'COMPILE_FAILED'
        Write-Output $compileLog
        throw "Fixture compilation failed: $output/compile.log"
    }
    $result.stage = 'run'
    $runArguments = if ($OrdinalCrash) {
        $result.killedAt = foreach ($stage in 'before-replace','after-replace') {
            $argument = '--ordinal-' + $stage
            $exit = Invoke-OwnedProcess $stage $executable @($argument) (Join-Path $scratch ($argument + '.ready'))
            Get-Content -LiteralPath (Join-Path $output ($stage + '.log')) | Write-Host
            [ordered]@{ stage = $stage; exit = $exit }
        }
        @('--ordinal-verify')
    } elseif ($SchemaOnly) { @('--schema') } else { @() }
    $result.testExit = Invoke-OwnedProcess 'run' $executable $runArguments
    $runLog = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $runLog
    $summary = [regex]::Match($runLog, 'NPC-JAIL cases=(\d+) checks=(\d+) failures=(\d+) infrastructure=(\d+)')
    if (-not $summary.Success) { throw "Missing summary: $output/run.log" }
    $result.cases = [int]$summary.Groups[1].Value
    $result.checks = [int]$summary.Groups[2].Value
    $result.failures = [int]$summary.Groups[3].Value
    $result.infrastructure = [int]$summary.Groups[4].Value
    $result.status = if ($result.infrastructure -ne 0 -or $result.testExit -gt 1) { 'INFRA_FAILED' }
        elseif ($result.testExit -eq 1 -or $result.failures -gt 0) { 'FAILED' } else { 'PASSED' }
    if ($Mutation -ne 'None') {
        $expected = switch ($Mutation) {
            Source { 'FAIL auto-before-sweep: host receives native key' }
            Restore { 'FAIL held-restart: saved key restored without pickup' }
            Reach { 'FAIL reach: same-room distant key cannot auto-claim without a source move' }
            Activation { 'FAIL inactive-jail-lifecycle: first native Start is followed by saved mode and conversation restoration' }
            WorldCapture { 'FAIL held-restart: journal captures team world sequence independently of personal revival' }
            WorldRestore { 'FAIL held-restart: held key transaction restores the saved team world sequence' }
        }
        $result.negativeControl = [ordered]@{ expectedFailure = $expected
            confirmed = ($result.compileExit -eq 0 -and $result.testExit -eq 1 -and
                $result.infrastructure -eq 0 -and $runLog.Contains($expected)) }
    }
} catch {
    $failure = $_
    if ($result.status -eq 'NOT_RUN') { $result.status = 'INFRA_FAILED' }
    $result.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) { if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" } }
        $target = [IO.Path]::GetFullPath($scratch)
        if ([IO.Path]::GetDirectoryName($target) -ne $output -or [IO.Path]::GetFileName($target) -ne 'scratch' -or
            [IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw "Cleanup target outside owned output: $target" }
        Assert-NoReparse $target
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        foreach ($entry in Get-ChildItem -LiteralPath $target -Recurse -Force) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($entry.FullName)" }
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'Output still has a live consumer.' }
        Remove-Item -LiteralPath $target -Recurse -Force
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_JAIL_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($result.status -ne 'PASSED') { exit $(if ($result.testExit -gt 0) { $result.testExit } else { 1 }) }
