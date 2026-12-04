param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$SourceRevision = '',
    [ValidateSet('all', 'schema', 'paid', 'active', 'rewards', 'inactive')][string]$Case = 'all',
    [ValidateSet('none', 'paid-double-debit', 'fallback-lost', 'gun-cleanup-lost', 'gift-replay',
        'inactive-gate', 'inactive-dispatch-lost', 'legacy13-rejected', 'legacy14-rejected',
        'empty-task-omitted', 'ox-tail-lost', 'clone-bit-lost', 'gun-soul-tail-lost', 'gun-soul-eof-lost',
        'world-cursor-lost', 'world-cursor-required')][string]$Mutation = 'none',
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-npc-gunsling-task-run-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    [IO.Path]::GetFileName($output) -notlike 'etgm-npc-gunsling-task-run-*') { throw 'Fresh dedicated TEMP child required.' }
if (Test-Path -LiteralPath $output) { throw 'Output exists; preserve previous results.' }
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
Assert-NoReparse $output
$revision = ''
if ($SourceRevision) {
    $revisionLines = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Source revision not found: $SourceRevision" }
    $revision = ($revisionLines -join '').Trim()
}
function Read-Product([string]$Path) {
    if ($revision) {
        $lines = @(& git -C $project show "${revision}:${Path}")
        if ($LASTEXITCODE -ne 0) { throw "Selected revision missing $Path" }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $Path))
}
foreach ($parser in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $parser)
}
function Members([string]$Text, [string]$ClassName, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "Class not unique: $ClassName" }
    foreach ($name in $Names) {
        $matches = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "Member not unique: $ClassName.$name" }
        $matches[0].ToString()
    }
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$fixtures = if ($Case -eq 'schema') { @('NpcGunslingTaskSchemaTests.cs') }
    else { @('NpcGunslingTaskFixture.cs', 'NpcGunslingTaskTests.cs', 'NpcEmptyRecoveryDependencies.cs') }
if ($Mutation -in @('legacy13-rejected', 'legacy14-rejected', 'empty-task-omitted', 'ox-tail-lost', 'clone-bit-lost',
    'gun-soul-tail-lost', 'gun-soul-eof-lost', 'world-cursor-lost', 'world-cursor-required') -and
    $Case -ne 'schema') { throw "$Mutation requires the real schema case." }
foreach ($inputPath in @($compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($fixtures | ForEach-Object { Join-Path $PSScriptRoot $_ })) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "Missing input: $inputPath" }
}
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'
    sourceDirectory = $project
    sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    case = $Case
    mutation = $Mutation
    gameDirectory = $game
    decompiledRoot = $decompiled
    outputDirectory = $output
    compileExit = $null
    testExit = $null
    cases = $null
    checks = $null
    failures = $null
    errors = $null
    compilerErrors = $null
    compilerWarnings = $null
    cleanup = 'NOT_RUN'
    nativeUnity = $false
    realHarmony = $true
    window = 'NOT_USED'
    boundaries = @(
        'Whole Gunsling task product partial and actual journal capture/encode/decode and restore transaction execute.'
        'Actual native TakeConsumable, SetMode, ModeSwitchboard, SpawnGunslingGun, complete checker, CheckRoom, SpawnPickup, GiveConsumable, ChangeSaveStat and LootEngine grant methods execute.'
        'Real Harmony installs product hooks and existing personal reward site transpiler. FSM schedules the selected named asset actions; UI, scene lifecycle and PlayMaker implementation are models.'
        'Inventory snapshot/apply and pickup codecs model the previously accepted MinusOne restoration; this suite tests binding to a new instance, not equipment serialization again.'
        'Case schema uses real legacy12/13/14/17 payload and framing writers, including the historical14 task writer; current17 validation, inventory/pickup/vitals/contribution/trade/jail/task/Ox/GunSoul codecs and optional world cursor are real. Empty world drops avoid unrelated packet processing, which throws if called.'
        'Schema Clone input carries native dead/waiting flags and Clone inventory through the actual codecs; native death, Clone execution and recovery handshake are not invoked.'
        'Other cases use inventory/vitals/contribution models for task behavior only; they do not establish old journal compatibility. Recovery ownership, wallet, room activation and authority arrival are models.'
        'DaveStyle selection chooses one fixture item; native full-inventory overflow runs, SpewLoot/Instantiate are models with personal-source marking. No random-pool, actual physics or rendering claim.'
        'File framing runs in memory with the real product checksum; disk writes, sockets, Unity and installed game execution are outside this suite.'
    )
}
if ($Case -eq 'schema') {
    $report.boundaries = @(
        'Real legacy12 6560220d, legacy13 8eb412c9 and legacy14 67600025 payload/framing writers; legacy14 calls its own historical WriteNpcGunslingTasksLegacy14, preserving the omitted empty section. All three must decode with gunSoul=null.'
        'Current17 ValidateClientJournal and inventory/pickup/104-byte vitals/contribution/trade/jail/task/Ox/GunSoul codecs come from the explicit SourceDirectory. Empty and nonempty task/Ox/GunSoul, nonempty jail and valid empty/nonempty nested trades are inputs.'
        'Actual c5f615e4 CJ17 writer establishes the no-world-cursor boundary. Null, explicit zero, nonzero and maximum uint cursors, partial tails and extra suffixes use the current journal codec; no team movement executes.'
        'GunSoul types, writer, reader and checkpoint bool reader are real product members. Private pile equipment/currency, cap/hollow/waiting and bonfire tail coexist with GSK/Ox; this does not execute capture, native pickups or revival.'
        'Shop is a null-only fixture codec: writes one false presence byte, reads it with the real bool reader, throws for nonempty shop. This case makes no nonempty shop compatibility or restoration claim.'
        'Clone inventory and dead/waiting flags are schema inputs from the established native semantics; no native death, CaptureClientJournal, Clone coroutine, handshake or gameplay restore executes.'
        'World drops and contributions are empty. Out-of-scope world packet helpers throw. Unity types are data-only placeholders; Gunsling/Ox gameplay and scene lifecycle do not execute.'
        'Framing runs in memory with the real product checksum. Historical 77204643 supplies actual CJ15 payload/framing and HCP14 framing for explicit rejection; HCP16 is accepted with an opaque payload. No personal save, disk write, network or installed game execution.'
    )
}
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    $scratch.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Mutate-Once([string]$Text, [string]$Before, [string]$After) {
    $matches = [regex]::Matches($Text, [regex]::Escape($Before))
    if ($matches.Count -ne 1) { throw "Mutation point is not unique: $Mutation" }
    return $Text.Replace($Before, $After)
}
Write-Output "NPC_GUNSLING_TASK_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$failure = $null
try {
    foreach ($dependency in $dependencies) {
        $path = Join-Path $output $dependency
        $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $path
    }
    foreach ($fixture in $fixtures) {
        $path = Join-Path $output $fixture
        $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $fixture) -Destination $path
    }
    $product = [Collections.Generic.List[string]]::new()
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Net; using System.Net.Sockets; using System.Text; using System.Security.Cryptography; using System.Reflection; using System.Reflection.Emit; using UnityEngine;'
    if ($Case -ne 'schema') { $imports += ' using HarmonyLib; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions;' }
    $product.Add($imports + ' namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $selections = [ordered]@{
        'src/EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop', 'ClientRecoveryJournal', 'CaptureClientJournal', 'EncodeClientJournal', 'DecodeClientJournal')
        'src/EtgMultiplayerRecoveryCommit.cs' = @('RestoreClientJournalTransaction', 'CleanupClientRecoveryStage')
        'src/EtgMultiplayerNpcPersonalRewards.cs' = @('NpcPersonalRewardSiteTranspiler', 'NpcPersonalGivePrefab')
        'src/EtgMultiplayerNpcJailRecovery.cs' = @('NpcJailFlags', 'NpcJailRecovery', 'NpcJailFsmRecovery', 'WriteNpcJailRecovery', 'ReadNpcJailRecovery')
        'src/EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes', 'RecoveryMagic', 'RecoveryFormat', 'HostCheckpointFormat', 'ClientJournalFormat', 'PackRecoveryFile', 'UnpackRecoveryFile')
        'src/EtgMultiplayerNpcHostJournal.cs' = @('RecoveryKindNpcHost', 'NpcHostJournalFormat')
        'src/EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulRecovery', 'GunSoulPileRecovery', 'GunSoulBonfireRecovery',
            'WriteGunSoulRecovery', 'ReadGunSoulRecovery')
        'src/EtgMultiplayerHostCheckpointState.cs' = @('ReadCheckpointBool')
    }
    if ($Case -eq 'schema') {
        $selections.Remove('src/EtgMultiplayerRecoveryCommit.cs')
        $selections.Remove('src/EtgMultiplayerNpcPersonalRewards.cs')
        $selections['src/EtgMultiplayerRecoveryJournal.cs'] = @('RecoveryDrop', 'ClientRecoveryJournal', 'ValidateClientJournal', 'EncodeClientJournal', 'DecodeClientJournal')
        $selections['src/EtgMultiplayerRecoveryState.cs'] += @('RecoveryEquipment', 'RecoveryInventory', 'RequireRecovery',
            'ValidateRecoveryInventory', 'WriteRecoveryEquipment', 'ReadRecoveryEquipment', 'EncodeRecoveryInventory', 'DecodeRecoveryInventory')
        $selections['src/EtgMultiplayerPickupState.cs'] = @('MaxPickupStateBytes', 'PickupStateMinimum', 'PickupState', 'EncodePickupState', 'DecodePickupState')
        $selections['src/EtgMultiplayerVitals.cs'] = @('VitalsEquipBytes', 'VitalsRecordSize', 'VitalsCoreSize', 'PlayerVitals',
            'WriteVitalsRecord', 'WriteVitalsCore', 'ReadVitalsRecord', 'ReadVitalsCore')
        $selections['src/EtgMultiplayerNpcContributions.cs'] = @('MaxNpcContributions', 'NpcDebitEvidence', 'NpcContribution',
            'WriteNpcContributions', 'ReadNpcContributions', 'ValidateNpcContributionJournal', 'ValidateNpcContributionInventory', 'SameNpcEquipment')
        $selections['src/EtgMultiplayerNpcRewardReceipt.cs'] = @('NpcRewardEvidence', 'WriteNpcRewardEvidence', 'ReadNpcRewardEvidence', 'ValidateNpcRewardGroups')
        $selections['src/EtgMultiplayerNpcGunslingTaskRecovery.cs'] = @('NpcGunslingPhase', 'NpcGunslingTask', 'WriteNpcGunslingTasks', 'ReadNpcGunslingTasks')
        $selections['src/EtgMultiplayerNpcOxJournal.cs'] = @('WriteNpcOxProgress', 'ReadNpcOxProgress')
        $selections['src/EtgMultiplayerGunSoulRecovery.cs'] = @('GunSoulRecovery', 'GunSoulPileRecovery', 'GunSoulBonfireRecovery',
            'WriteGunSoulRecovery', 'ReadGunSoulRecovery')
        $selections['src/EtgMultiplayerHostCheckpointState.cs'] = @('ReadCheckpointBool')
        $selections['src/EtgMultiplayerCombat.cs'] = @('IsFinite')
        $selections['src/EtgMultiplayerMod.cs'] = @('MaxPeers', 'ParseConnectTarget')
        $selections['src/EtgMultiplayerWorld.cs'] = @('MsgWorldEnvelope', 'WorldEnvelopeSize')
        $selections['src/EtgMultiplayerPickups.cs'] = @('MsgPickupDrop', 'PickupHeaderSize', 'PickupSpawnLength')
        $selections['src/EtgMultiplayerNpcJailKey.cs'] = @('NpcJailKeyId')
    }
    foreach ($file in $selections.Keys) {
        $text = Read-Product $file
        if ($Mutation -eq 'legacy13-rejected' -and $file -eq 'src/EtgMultiplayerRecoveryState.cs') {
            $text = Mutate-Once $text 'BitConverter.ToUInt16(encoded, 4) == 13' 'BitConverter.ToUInt16(encoded, 4) == 12'
        }
        if ($Mutation -eq 'legacy14-rejected' -and $file -eq 'src/EtgMultiplayerRecoveryState.cs') {
            $text = Mutate-Once $text 'BitConverter.ToUInt16(encoded, 4) == 14' 'BitConverter.ToUInt16(encoded, 4) == 12'
        }
        if ($Mutation -eq 'empty-task-omitted' -and $file -eq 'src/EtgMultiplayerNpcGunslingTaskRecovery.cs') {
            $text = Mutate-Once $text 'writer.Write(0x47534b31);' 'if (tasks.Count == 0) return; writer.Write(0x47534b31);'
        }
        if ($Mutation -eq 'ox-tail-lost' -and $file -eq 'src/EtgMultiplayerRecoveryJournal.cs') {
            $text = Mutate-Once $text 'WriteNpcOxProgress(writer, journal.ox);' ''
        }
        if ($Mutation -eq 'clone-bit-lost' -and $file -eq 'src/EtgMultiplayerVitals.cs') {
            $text = Mutate-Once $text 'packet[offset + 1] = vitals.flags;' 'packet[offset + 1] = (byte)(vitals.flags & ~4);'
        }
        if ($Mutation -eq 'gun-soul-tail-lost' -and $file -eq 'src/EtgMultiplayerRecoveryJournal.cs') {
            $text = Mutate-Once $text 'WriteGunSoulRecovery(writer, journal.gunSoul);' 'WriteGunSoulRecovery(writer, null);'
        }
        if ($Mutation -eq 'gun-soul-eof-lost' -and $file -eq 'src/EtgMultiplayerGunSoulRecovery.cs') {
            $text = Mutate-Once $text 'if (reader.BaseStream.Position == reader.BaseStream.Length || !ReadCheckpointBool(reader)) return null;' 'if (!ReadCheckpointBool(reader)) return null;'
        }
        if ($Mutation -eq 'world-cursor-lost' -and $file -eq 'src/EtgMultiplayerRecoveryJournal.cs') {
            $text = Mutate-Once $text 'if (journal.gunSoulWorldSequence.HasValue) writer.Write(journal.gunSoulWorldSequence.Value);' ''
        }
        if ($Mutation -eq 'world-cursor-required' -and $file -eq 'src/EtgMultiplayerRecoveryJournal.cs') {
            $text = Mutate-Once $text 'if (stream.Position < stream.Length) journal.gunSoulWorldSequence = reader.ReadUInt32();' 'journal.gunSoulWorldSequence = reader.ReadUInt32();'
        }
        foreach ($member in (Members $text 'EtgMultiplayerPlugin' $selections[$file])) { $product.Add($member) }
    }
    if ($Case -eq 'schema') { foreach ($legacy in @(@('6560220d', 'EncodeLegacy12'), @('8eb412c9', 'EncodeLegacy13'),
        @('67600025', 'EncodeLegacy14'), @('77204643', 'EncodeLegacy15'), @('c5f615e4', 'EncodeLegacy17'))) {
        $legacyLines = @(& git -C $project show ($legacy[0] + ':src/EtgMultiplayerRecoveryJournal.cs'))
        if ($LASTEXITCODE -ne 0) { throw "Missing actual legacy writer: $($legacy[0])" }
        $legacyWriter = (Members ($legacyLines -join "`n") 'EtgMultiplayerPlugin' @('EncodeClientJournal'))
        if ($legacy[1] -eq 'EncodeLegacy14') {
            $legacyTaskLines = @(& git -C $project show ($legacy[0] + ':src/EtgMultiplayerNpcGunslingTaskRecovery.cs'))
            if ($LASTEXITCODE -ne 0) { throw "Missing actual legacy14 task writer: $($legacy[0])" }
            $legacyTaskWriter = Members ($legacyTaskLines -join "`n") 'EtgMultiplayerPlugin' @('WriteNpcGunslingTasks')
            $product.Add($legacyTaskWriter.Replace('WriteNpcGunslingTasks(', 'WriteNpcGunslingTasksLegacy14('))
            $legacyWriter = $legacyWriter.Replace('WriteNpcGunslingTasks(', 'WriteNpcGunslingTasksLegacy14(')
        }
        $product.Add($legacyWriter.Replace('EncodeClientJournal(', ($legacy[1] + '(')))
        $legacyState = @(& git -C $project show ($legacy[0] + ':src/EtgMultiplayerRecoveryState.cs'))
        if ($LASTEXITCODE -ne 0) { throw "Missing actual legacy framing: $($legacy[0])" }
        $legacySuffix = $legacy[1].Substring('EncodeLegacy'.Length)
        foreach ($member in (Members ($legacyState -join "`n") 'EtgMultiplayerPlugin' @('ClientJournalFormat', 'HostCheckpointFormat', 'PackRecoveryFile'))) {
            $product.Add($member.Replace('ClientJournalFormat', ('LegacyClientJournalFormat' + $legacySuffix)).Replace(
                'HostCheckpointFormat', ('LegacyHostCheckpointFormat' + $legacySuffix)).Replace(
                'PackRecoveryFile(', ('PackLegacy' + $legacySuffix + '(')))
        }
    } }
    $product.Add('}}')
    if ($Case -eq 'schema') {
        foreach ($support in @(@('src/EtgMultiplayerProtocol.cs', 'WireProtocol', @('Magic', 'MsgWorldEnvelope', 'EnvelopeSize')),
            @('src/EtgMultiplayerSteamLobby.cs', 'SteamJoinTargets', @('MinLobbyDigits', 'MaxLobbyDigits', 'PeerPrefix', 'IsSteamPeerAddress', 'Classify')))) {
            $product.Add('namespace EtgMultiplayer { public static class ' + $support[1] + ' {')
            foreach ($member in (Members (Read-Product $support[0]) $support[1] $support[2])) { $product.Add($member) }
            $product.Add('}}')
        }
    }
    $null = Write-Scratch 'ProductMembers.cs' ($product -join "`n")
    if ($Case -ne 'schema') {
    $taskProduct = Read-Product 'src/EtgMultiplayerNpcGunslingTaskRecovery.cs'
    switch ($Mutation) {
        'paid-double-debit' {
            $payment = (Members $taskProduct 'EtgMultiplayerPlugin' @('NpcGunslingPaymentPrefix'))
            $taskProduct = Mutate-Once $taskProduct $payment ($payment.Replace('return false;', 'return true;'))
        }
        'fallback-lost' {
            $taskProduct = Mutate-Once $taskProduct 'task.king.GetComponent<TalkDoerLite>().GetAbsoluteParentRoom().injectionTarget = target;' ''
        }
        'gun-cleanup-lost' {
            $taskProduct = Mutate-Once $taskProduct 'checker.GunToUsePrefab = task.suppliedGun == null ? null : prefab;' 'checker.GunToUsePrefab = null;'
        }
        'gift-replay' {
            $taskProduct = Mutate-Once $taskProduct 'if ((task.rewardSteps & step) != 0)' 'if (task.rewardSteps == byte.MaxValue)'
        }
        'inactive-gate' {
            $taskProduct = Mutate-Once $taskProduct 'king == null || servant == null || !networkRooms.ContainsKey(task.target)' 'king == null || servant == null || !king.enabled || !servant.enabled || !king.gameObject.activeInHierarchy || !servant.gameObject.activeInHierarchy || !networkRooms.ContainsKey(task.target)'
        }
        'inactive-dispatch-lost' {
            $taskProduct = Mutate-Once $taskProduct 'if (late) task.king.Fsm.LateUpdate();' 'if (late) return;'
        }
    }
    $null = Write-Scratch 'GunslingTaskProduct.cs' $taskProduct
    . (Join-Path $PSScriptRoot 'RecoveryScenesFixture.ps1')
    $null = Write-Scratch 'RecoveryScenes.cs' (Read-RecoveryScenesFixture $project)
    $null = Write-Scratch 'NpcTradeLedger.cs' (Read-Product 'src/NpcTradeLedger.cs')
    $native = [Collections.Generic.List[string]]::new()
    $native.Add('using System; using System.Collections.Generic; using UnityEngine; using HutongGames.PlayMaker; using Dungeonator;')
    $native.Add([IO.File]::ReadAllText((Join-Path $decompiled 'GunslingChallengeType.cs')))
    $native.Add('public static partial class LootEngine {')
    foreach ($member in (Members ([IO.File]::ReadAllText((Join-Path $decompiled 'LootEngine.cs'))) 'LootEngine' @('TryGiveGunToPlayer', 'TryGivePrefabToPlayer'))) { $native.Add($member) }
    $native.Add('} namespace HutongGames.PlayMaker.Actions {')
    $checker = [IO.File]::ReadAllText((Join-Path $decompiled 'HutongGames.PlayMaker.Actions/CheckGunslingChallengeComplete.cs'))
    $checker = $checker -replace '(?m)^using [^;]+;\s*', '' -replace '(?m)^namespace HutongGames.PlayMaker.Actions;\s*', ''
    $native.Add($checker)
    $native.Add('public partial class CheckTargetRoomComplete {')
    $native.Add((Members ([IO.File]::ReadAllText((Join-Path $decompiled 'HutongGames.PlayMaker.Actions/CheckTargetRoomComplete.cs'))) 'CheckTargetRoomComplete' @('CheckRoom')))
    $native.Add('}')
    foreach ($class in @('TakeConsumable', 'SpawnGunslingGun', 'SetMode', 'ModeSwitchboard', 'SpawnPickup', 'GiveConsumable', 'ChangeSaveStat', 'RestartWhenFinished')) {
        $native.Add("public partial class $class {")
        $names = @('OnEnter')
        if ($class -eq 'SetMode') { $names += 'JumpToState' }
        if ($class -eq 'RestartWhenFinished') { $names += @('OnUpdate', 'GoToStartState') }
        foreach ($member in (Members ([IO.File]::ReadAllText((Join-Path $decompiled "HutongGames.PlayMaker.Actions/$class.cs"))) $class $names)) {
            $native.Add($member)
        }
        $native.Add('}')
    }
    $native.Add('}')
    $nativeText = ($native -join "`n") -replace '(?m)^(\s*)(public override void OnEnter\()', '$1[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]$1$2'
    $nativeText = $nativeText -replace '(?m)^(\s*)(private void (?:Succeed|Fail)\()', '$1[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]$1$2'
    $null = Write-Scratch 'NativeMembers.cs' $nativeText
    } else {
        $null = Write-Scratch 'NpcTradeLedger.cs' (Read-Product 'src/NpcTradeLedger.cs')
        $null = Write-Scratch 'MeterWire.cs' (Read-Product 'src/EtgMultiplayerMeterWire.cs')
        $null = Write-Scratch 'ProjectileWire.cs' (Read-Product 'src/EtgMultiplayerProjectileWire.cs')
        $null = Write-Scratch 'NpcOxSourceWire.cs' (Read-Product 'src/EtgMultiplayerNpcOxSourceWire.cs')
        foreach ($name in @('GunslingChallengeType.cs', 'PlayableCharacters.cs', 'ChallengeModeType.cs', 'GungeonFlags.cs')) {
            $null = Write-Scratch $name ([IO.File]::ReadAllText((Join-Path $decompiled $name)))
        }
    }
    $exe = Join-Path $output 'NpcGunslingTaskTests.exe'
    $scratch.Add($exe)
    $sources = if ($Case -eq 'schema') {
        @('ProductMembers.cs', 'NpcTradeLedger.cs', 'MeterWire.cs', 'ProjectileWire.cs', 'NpcOxSourceWire.cs', 'GunslingChallengeType.cs', 'PlayableCharacters.cs', 'ChallengeModeType.cs', 'GungeonFlags.cs') + $fixtures
    } else { @('ProductMembers.cs', 'GunslingTaskProduct.cs', 'NpcTradeLedger.cs', 'NativeMembers.cs') + $fixtures }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')),
        ('/out:"{0}"' -f $exe)) + @($sources | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $compile.WaitForExit()
    $report.compileExit = $compile.ExitCode
    $compileLog = [IO.File]::ReadAllText((Join-Path $output 'compile.log'))
    $report.compilerErrors = [regex]::Matches($compileLog, '\berror CS\d+').Count
    $report.compilerWarnings = [regex]::Matches($compileLog, '\bwarning CS\d+').Count
    if ($compile.ExitCode -ne 0) { $report.status = 'COMPILE_FAILED'; Write-Output $compileLog; throw "Compile failed: $output" }
    $test = Start-Process -FilePath $exe -ArgumentList $Case -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test)
    $test.WaitForExit()
    $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, '(?m)^NPC-GUNSLING-TASK cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw 'Behavior summary missing.' }
    $report.cases = [int]$summary.Groups[1].Value
    $report.checks = [int]$summary.Groups[2].Value
    $report.failures = [int]$summary.Groups[3].Value
    $report.errors = [int]$summary.Groups[4].Value
    $report.status = if ($report.errors -ne 0 -or $test.ExitCode -notin @(0, 1)) { 'ERROR' }
        elseif ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $failure = $_
    if ($report.status -eq 'NOT_RUN') { $report.status = 'ERROR' }
    $report.runnerError = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) { if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" } }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has live consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'Scratch is directory.' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_GUNSLING_TASK_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -eq 'ERROR') { exit 2 }
if ($report.status -ne 'PASS') { exit 1 }
