param(
    [switch]$Contributions, [switch]$Actions, [switch]$Cycles,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if (@(@($Contributions,$Actions,$Cycles) | Where-Object { $_ }).Count -gt 1) { throw 'Choose Contributions, Actions or Cycles.' }
if ($Cycles) { $Actions = $true }
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerNpcGunPayment.cs')) { $SourceDirectory = Join-Path $SourceDirectory 'src' }
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$core = Join-Path $GameDirectory 'BepInEx/core'
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne $tempRoot -or (Test-Path -LiteralPath $run)) { throw 'Output must be a fresh direct TEMP child.' }
function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $cursor" }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-NoReparseAncestors $run
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$out = Join-Path $run 'scratch'
$summary = [ordered]@{status='INCOMPLETE'; cleanup='NOT_RUN'; sourceDirectory=$SourceDirectory; nativeUnityExecution=$false}
Write-Output "NPC_OUTPUT=$run"
try {
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @('src/EtgMultiplayerNpcGunPayment.cs', 'tests/NpcGunPaymentTests.cs',
    'tests/test_npc_gun_payment.ps1', 'decompiled/GunInventory.cs',
    'decompiled/GunberMuncherController.cs', 'decompiled/WitchCauldronController.cs')
if ($Actions) {
    $paths += @('src/EtgMultiplayerNpcGunActions.cs', 'tests/NpcGunActionTests.cs',
        'decompiled/HutongGames.PlayMaker.Actions/MunchCurrentGun.cs',
        'decompiled/HutongGames.PlayMaker.Actions/TossCurrentGunInPot.cs')
}
if ($Cycles) {
    $paths += @('src/EtgMultiplayerNpcMuncherCycles.cs', 'tests/NpcMuncherCycleTests.cs')
}
if ($Contributions) {
    $deflate = Join-Path $SourceDirectory 'EtgMultiplayerCheckpointDeflate.cs'
    if (Test-Path -LiteralPath $deflate) { $paths += 'src/EtgMultiplayerCheckpointDeflate.cs' }
    $paths += @('src/EtgMultiplayerNpcContributions.cs', 'tests/NpcContributionTests.cs',
        'src/EtgMultiplayerRecoveryJournal.cs', 'src/EtgMultiplayerRecoveryState.cs',
        'src/EtgMultiplayerNpcCheckpoint.cs', 'src/EtgMultiplayerHostCheckpointState.cs',
        'tests/NpcCheckpointTests.cs', 'src/EtgMultiplayerCheckpointTransfer.cs',
        'src/EtgMultiplayerNpcRewardReceipt.cs', 'tests/NpcRewardReceiptTests.cs',
        'src/EtgMultiplayerNpcHostJournal.cs', 'src/NpcTradeLedger.cs', 'tests/NpcHostJournalTests.cs',
        'src/BossRushRoutes.cs', 'src/EtgMultiplayerFloors.cs')
}
foreach ($relative in $paths) {
    $path = if ($relative.StartsWith('src/')) { Join-Path $SourceDirectory $relative.Substring(4) }
        elseif ($relative.StartsWith('decompiled/')) { Join-Path $DecompiledDirectory $relative.Substring(11) }
        else { Join-Path $PSScriptRoot $relative.Substring(6) }
    $copy = Join-Path $out ('inputs/' + (Split-Path -Leaf $path))
    Copy-Item -LiteralPath $path -Destination $copy
}
foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
    Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out
}
function Method([string]$file, [string]$signature, [bool]$type = $false) {
    $text = Get-Content -LiteralPath (Join-Path $out "inputs/$file") -Raw
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw "METHOD_NOT_UNIQUE: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "UNBALANCED_METHOD: $signature" }
    $attribute = if ($type) { '' } else {
        '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
    }
    $attribute + $text.Substring($start, $end - $start)
}
$native = "using System; using UnityEngine; using Object = UnityEngine.Object;`n"
$native += 'public partial class GunInventory {' +
    (Method 'GunInventory.cs' 'public void DestroyCurrentGun()') +
    (Method 'GunInventory.cs' 'public void RemoveGunFromInventory(Gun gun)') +
    (Method 'GunInventory.cs' 'private Gun GetOwnedCopy(Gun w)') + '}'
$native += 'public partial class GunberMuncherController {' +
    (Method 'GunberMuncherController.cs' 'public void TossPlayerEquippedGun(PlayerController player)') + '}'
$native += 'public partial class WitchCauldronController {' +
    (Method 'WitchCauldronController.cs' 'public bool TossPlayerEquippedGun(PlayerController player)') + '}'
if ($Actions) {
    foreach ($name in @('MunchCurrentGun', 'TossCurrentGunInPot')) {
        $native += "namespace HutongGames.PlayMaker.Actions { public partial class $name {" +
            (Method "$name.cs" 'public override void OnEnter()') +
            (Method "$name.cs" 'public override void OnUpdate()') + '}}'
    }
}
if ($Cycles) {
    $native = "using System.Collections;`n" + $native
    $native += 'public partial class GunberMuncherController {' +
        (Method 'GunberMuncherController.cs' 'public IEnumerator DoReward(PlayerController player)') + '}'
}
if ($Contributions) {
    $native = "using System.Collections.Generic; using System.IO; using System.Net; using System.Text; using System.Security.Cryptography;`n" + $native
    $native += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    $stateText = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerRecoveryState.cs') -Raw
    foreach ($constant in @('RecoveryFormat', 'ClientJournalFormat', 'HostCheckpointFormat')) {
        $match = [regex]::Matches($stateText, "private const ushort $constant = \d+;")
        if ($match.Count -ne 1) { throw "FORMAT_CONSTANT_NOT_UNIQUE: $constant" }
        $native += $match[0].Value
    }
    $floorText = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerFloors.cs') -Raw
    $pastNames = [regex]::Matches($floorText, 'private static readonly string\[\] PastSceneNames\s*=\s*\{[^}]*\};')
    if ($pastNames.Count -ne 1) { throw 'PAST_SCENE_NAMES_NOT_UNIQUE' }
    $native += $pastNames[0].Value
    $native += Method 'EtgMultiplayerFloors.cs' 'internal static bool IsPastScene('
    $native += Method 'EtgMultiplayerFloors.cs' 'private static bool ValidPastRoute('
    $native += Method 'EtgMultiplayerFloors.cs' 'private static bool ValidShortcutRoute('
    foreach ($signature in @('private sealed class RecoveryDrop', 'private sealed class ClientRecoveryJournal')) {
        $native += Method 'EtgMultiplayerRecoveryJournal.cs' $signature $true
    }
    foreach ($signature in @('private static void ValidateClientJournal(', 'private static byte[] EncodeClientJournal(',
            'private static ClientRecoveryJournal DecodeClientJournal(')) {
        $native += Method 'EtgMultiplayerRecoveryJournal.cs' $signature
    }
    foreach ($signature in @('private static void WriteRecoveryEquipment(', 'private static void ReadRecoveryEquipment(',
            'private static byte[] PackRecoveryFile(', 'private static byte[] UnpackRecoveryFile(',
            'private static void WriteRecoveryFile(', 'private static byte[] ReadRecoveryFile(')) {
        $native += Method 'EtgMultiplayerRecoveryState.cs' $signature
    }
    foreach ($signature in @('private sealed class CheckpointPlayer', 'private sealed class HostCheckpoint')) {
        $native += Method 'EtgMultiplayerHostCheckpointState.cs' $signature $true
    }
    foreach ($signature in @('private static void WriteCheckpointString(', 'private static string ReadCheckpointString(',
            'private static bool ReadCheckpointBool(', 'private static byte[] ReadCheckpointBytes(',
            'private static byte[] EncodeCheckpointPlayer(', 'private static CheckpointPlayer DecodeCheckpointPlayer(',
            'private static byte[] EncodeHostCheckpoint(', 'private static HostCheckpoint DecodeHostCheckpoint(')) {
        $native += Method 'EtgMultiplayerHostCheckpointState.cs' $signature
    }
    foreach ($signature in @('private sealed class CheckpointSender', 'private sealed class CheckpointReceiver')) {
        $native += Method 'EtgMultiplayerCheckpointTransfer.cs' $signature $true
    }
    foreach ($signature in @('private static bool IsCompleteCheckpointPacket(', 'private static byte[] BuildCheckpointPacket(',
            'private static bool ReceiveCheckpointChunk(')) {
        $native += Method 'EtgMultiplayerCheckpointTransfer.cs' $signature
    }
    $native += '}}'
}
$nativePath = Join-Path $out 'native.cs'
$native | Set-Content -LiteralPath $nativePath -Encoding utf8
$sourceName = if ($Cycles) { 'EtgMultiplayerNpcMuncherCycles.cs' } elseif ($Contributions) { 'EtgMultiplayerNpcContributions.cs' } elseif ($Actions) { 'EtgMultiplayerNpcGunActions.cs' } else { 'EtgMultiplayerNpcGunPayment.cs' }
$source = Get-Content -LiteralPath (Join-Path $out "inputs/$sourceName") -Raw
if ($Contributions) {
    $checkpointSource = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcCheckpoint.cs') -Raw
    $source += "`n" + $checkpointSource.Substring($checkpointSource.IndexOf('namespace EtgMultiplayer'))
    $receiptSource = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcRewardReceipt.cs') -Raw
    $source += "`n" + $receiptSource.Substring($receiptSource.IndexOf('namespace EtgMultiplayer'))
    $hostSource = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcHostJournal.cs') -Raw
    $source += "`n" + $hostSource.Substring($hostSource.IndexOf('namespace EtgMultiplayer'))
}
function Run-Case([string]$name, [string]$text, [string]$nativeOverride = '') {
    $cs = Join-Path $out "$name.cs"
    $text | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $caseNativePath = $nativePath
    if ($nativeOverride) {
        $caseNativePath = Join-Path $out "$name-native.cs"
        $nativeOverride | Set-Content -LiteralPath $caseNativePath -Encoding utf8
    }
    $extra = @()
    if ($Contributions) {
        $extra = @('-define:NPC_CONTRIBUTIONS', (Join-Path $out 'inputs/EtgMultiplayerNpcGunPayment.cs'),
            (Join-Path $out 'inputs/NpcContributionTests.cs'), (Join-Path $out 'inputs/NpcCheckpointTests.cs'),
            (Join-Path $out 'inputs/NpcRewardReceiptTests.cs'), (Join-Path $out 'inputs/NpcHostJournalTests.cs'),
            (Join-Path $out 'inputs/NpcTradeLedger.cs'), (Join-Path $out 'inputs/BossRushRoutes.cs'))
        $codecPath = Join-Path $out 'inputs/EtgMultiplayerCheckpointDeflate.cs'
        if (Test-Path -LiteralPath $codecPath) { $extra += $codecPath }
    }
    if ($Actions) {
        $extra = @('-define:NPC_ACTIONS', (Join-Path $out 'inputs/EtgMultiplayerNpcGunPayment.cs'),
            (Join-Path $out 'inputs/NpcGunActionTests.cs'))
    }
    if ($Cycles) {
        $extra = @('-define:NPC_ACTIONS,NPC_CYCLES', (Join-Path $out 'inputs/EtgMultiplayerNpcGunPayment.cs'),
            (Join-Path $out 'inputs/NpcGunActionTests.cs'), (Join-Path $out 'inputs/EtgMultiplayerNpcGunActions.cs'),
            (Join-Path $out 'inputs/NpcMuncherCycleTests.cs'))
    }
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs (Join-Path $out 'inputs/NpcGunPaymentTests.cs') $caseNativePath @extra 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $run "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "NPC_PAYMENT_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$code; log=$log}
}
$baseline = Run-Case 'baseline' $source
Write-Host $baseline.log
if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'NPC-PAYMENT checks=(\d+) failures=0') { throw "NPC_PAYMENT_BASELINE_FAILED: $out" }
$count = [int]$Matches[1]
$mutations = @(
    @{name='id-not-instance'; before='return gun;'; after='return npcOwnedGun(inventory, gun);'},
    @{name='dynamic-current'; before='inventory.RemoveGunFromInventory(gun);'; after='inventory.DestroyCurrentGun();'},
    @{name='no-reentry-guard'; before='if (npcGunPayment != null) return false;'; after='if (false) return false;'},
    @{name='no-epoch-check'; before='payment.epoch == plugin.sessionEpoch'; after='true'},
    @{name='no-quarantine'; before='payment.plugin.npcUncertainGunPayments.Add(payment.owner);'; after='GC.KeepAlive(payment.owner);'},
    @{name='no-inflight-guard'; before='(witch != null && witch.IsGunInPot)'; after='false'}
)
if ($Contributions) {
    $mutations = @(
        @{name='no-prewrite-guard'; before='if (!PersistNpcContributionState()) return;'; after='if (false) return;'},
        @{name='no-client-ready'; before='IsClient && (!recoveryRuntimeEnabled || currentFloorDescriptor == null)'; after='false'},
        @{name='reuse-contribution'; before='!ReferenceEquals(payment.owner, owner) || record.operation != Guid.Empty';
            after='!ReferenceEquals(payment.owner, owner) || false'},
        @{name='no-generation'; before='binding.generation != npcRewardOriginGeneration'; after='false'},
        @{name='wrong-owner'; before='!ReferenceEquals(payment.owner, origin.owner)'; after='false'},
        @{name='no-restored-uncertainty'; before='if (copy.debit == NpcDebitEvidence.Prepared) copy.debit = NpcDebitEvidence.Uncertain;';
            after='GC.KeepAlive(copy);'},
        @{name='no-result-failure'; before='failure != null || result == null'; after='false || result == null'},
        @{name='foreign-result-debris'; before='!ReferenceEquals(origin.debris, result)'; after='false'},
        @{name='foreign-result-child'; before='if (!found) throw'; after='if (false) throw'},
        @{name='stale-result-capture'; before='if (!NpcRewardOriginCurrent(origin))'; after='if (false)'},
        @{name='no-result-group-validation'; before='ValidateNpcRewardGroups(records);'; after='GC.KeepAlive(records);'},
        @{name='no-checkpoint-epoch'; before='record.epoch == epoch && record.floor < destinationFloor';
            after='record.floor < destinationFloor'},
        @{name='include-destination-floor'; before='record.floor < destinationFloor'; after='record.floor <= destinationFloor'},
        @{name='no-rebase'; before='copy.epoch = epoch;'; after='GC.KeepAlive(epoch);'},
        @{name='restore-wrong-owner'; before='player.identity == participantId'; after='true'},
        @{name='host-no-write'; before='WriteRecoveryFile(path, RecoveryKindNpcHost, payload);'; after='GC.KeepAlive(payload);'},
        @{name='host-no-reentry'; before='if (npcHostJournalWriting) return false;'; after='if (false) return false;'},
        @{name='host-no-context'; before='if (!NpcHostJournalCurrent(player, host, branch, epoch, floor)) return false;';
            after='GC.KeepAlive(player);'; all=$true},
        @{name='host-lost-records'; before='ValidateNpcHostSuccessor(DecodeNpcHostJournal(previous), journal);'; after='GC.KeepAlive(previous);'},
        @{name='host-no-retry'; before='npcHostJournalDirty = true;'; after='npcHostJournalDirty = false;'},
        @{name='host-no-generation'; before='if (generation != npcHostJournalGeneration) return false;'; after='GC.KeepAlive(generation);'},
        @{name='host-nested-lost'; before="npcHostJournalDirty = true;`n            npcHostJournalGeneration++;";
            after="npcHostJournalDirty = true;`n            GC.KeepAlive(npcHostJournalGeneration);"}
    )
}
if ($Actions) {
    $mutations = @(
        @{name='borrow-stale-flags'; before='bool paid = entry.completed && entry.payment != null && owner != null';
            after='bool paid = entry.payment != null && owner != null'},
        @{name='ignore-confirmation'; before='returned && entry.confirmed && entry.payment != null';
            after='returned && true && entry.payment != null'},
        @{name='ignore-epoch'; before='entry.epoch == plugin.sessionEpoch'; after='true'},
        @{name='ignore-state'; before='ReferenceEquals(entry.fsm.ActiveState, entry.state)'; after='true'},
        @{name='repeat-event'; before='entry.closed = true;'; after='GC.KeepAlive(entry);'},
        @{name='no-prune'; before='npcGunActions.Remove(npcGunActionPruneScratch[index]);';
            after='GC.KeepAlive(npcGunActionPruneScratch[index]);'},
        @{name='retain-dungeon'; before='entry.dungeon = null;'; after='GC.KeepAlive(entry.dungeon);'},
        @{name='ignore-scope-owner'; before='!ReferenceEquals(entry.owner, payment.owner)'; after='false'},
        @{name='ignore-exit'; before='plugin.npcGunActions.Remove(__instance);'; after='GC.KeepAlive(__instance);'; occurrences=2}
    )
}
if ($Cycles) {
    $mutations = @(
        @{name='ignore-pending'; before='cycle.failed || cycle.pending || cycle.moving'; after='cycle.failed || false'},
        @{name='borrow-prior-cycle'; before='cycle.debitSequence == cycle.rewardSequence'; after='true'},
        @{name='single-use-reopen'; before='if (cycle.completed && !owner.CanBeReused) return;'; after='GC.KeepAlive(owner);'},
        @{name='dispose-is-completion'; before='&& ReferenceEquals(cycle.routine, __instance) && cycle.pending)'; after='&& false)'},
        @{name='ignore-move-fault'; before='__exception != null || !cycle.plugin.NpcMuncherCycleCurrent(cycle)'; after='!cycle.plugin.NpcMuncherCycleCurrent(cycle)'},
        @{name='ignore-payer'; before='!ReferenceEquals(cycle.payment.player, __0)'; after='false'},
        @{name='ignore-ready'; before='!__instance.ShouldGiveReward || __instance.IsProcessing'; after='false'},
        @{name='ignore-duplicate'; before='cycle.failed || cycle.pending'; after='cycle.failed'; occurrences=2},
        @{name='ignore-payment-context'; before='NpcGunPaymentCurrent(cycle.payment)'; after='true'},
        @{name='ignore-reentry'; before='cycle.failed || cycle.moving || !plugin.NpcMuncherCycleCurrent(cycle)'; after='cycle.failed || !plugin.NpcMuncherCycleCurrent(cycle)'}
        @{name='ignore-native-fsm'; before='&& NpcMuncherNativeReusable(owner)'; after='&& true'}
    )
}
$results = @()
foreach ($mutation in $mutations) {
    $expected = if ($mutation.ContainsKey('occurrences')) { $mutation.occurrences } elseif ($mutation.all) { 2 } else { 1 }
    if ([regex]::Matches($source, [regex]::Escape($mutation.before)).Count -ne $expected) { throw "NPC_PAYMENT_MUTATION_NOT_UNIQUE: $($mutation.name)" }
    $result = Run-Case $mutation.name ($source.Replace($mutation.before, $mutation.after))
    if ($result.exitCode -ne 1 -or $result.log -notmatch "NPC-PAYMENT checks=$count failures=[1-9]\d*") {
        throw "NPC_PAYMENT_MUTATION_NOT_BEHAVIORAL: $($mutation.name) $out"
    }
    $results += [pscustomobject]@{name=$mutation.name; rejected=$true}
}
if ($Contributions) {
    $codec = Get-Content -LiteralPath $nativePath -Raw
    foreach ($mutation in @(
        @{name='checkpoint-mode-write'; before='writer.Write(checkpoint.floor.bossRushMode);'; after='writer.Write((byte)0);'},
        @{name='checkpoint-mode-read'; before='bossRushMode = reader.ReadByte()'; after='bossRushMode = (byte)(reader.ReadByte() * 0)'},
        @{name='checkpoint-version'; before='private const ushort HostCheckpointFormat = 16;'; after='private const ushort HostCheckpointFormat = 15;'},
        @{name='client-version'; before='private const ushort ClientJournalFormat = 14;'; after='private const ushort ClientJournalFormat = 13;'},
        @{name='checkpoint-past-mode'; before='writer.Write(checkpoint.floor.pastMode);'; after='writer.Write((byte)0);'},
        @{name='checkpoint-ark-reset'; before='writer.Write(checkpoint.floor.arkReset);'; after='writer.Write((byte)0);'},
        @{name='checkpoint-shortcut'; before='writer.Write(checkpoint.floor.shortcutFloor);'; after='writer.Write((byte)0);'},
        @{name='checkpoint-shortcut-first'; before='writer.Write(checkpoint.floor.firstShortcutFloor);'; after='writer.Write(false);'}
    )) {
        if ([regex]::Matches($codec, [regex]::Escape($mutation.before)).Count -ne 1) {
            throw "NPC_CHECKPOINT_MUTATION_NOT_UNIQUE: $($mutation.name)"
        }
        $result = Run-Case $mutation.name $source ($codec.Replace($mutation.before, $mutation.after))
        if ($result.exitCode -ne 1 -or $result.log -notmatch "NPC-PAYMENT checks=$count failures=[1-9]\d*") {
            throw "NPC_CHECKPOINT_MUTATION_NOT_BEHAVIORAL: $($mutation.name) $out"
        }
        $results += [pscustomobject]@{name=$mutation.name; rejected=$true}
    }
}
$summary = [ordered]@{status='PASS_OFFLINE_ONLY'; checks=$count; mutations=$results; realHarmony=$true;
    sourceDirectory=$SourceDirectory; cleanup='NOT_RUN';
    extractedNativeMethods=$(if ($Cycles) { 10 } elseif ($Actions) { 9 } else { 5 }); nativeCallerActionsExtracted=[bool]$Actions;
    nativeRewardIteratorExtracted=[bool]$Cycles;
    clientJournalCodecExtracted=[bool]$Contributions;
    checkpointCodecsExtracted=[bool]$Contributions;
    nativeUnityExecution=$false; durablePayment=$false; passed=$true}
Write-Host "NPC-PAYMENT PASS $count checks $($results.Count) mutants $run"
}
catch { $summary.status = 'FAIL'; $summary.failure = $_.Exception.Message; throw }
finally {
    $canWriteResult = $false
    try {
        Assert-NoReparseAncestors $run
        if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output owner changed.' }
        $canWriteResult = $true
        $absoluteScratch = [IO.Path]::GetFullPath($out)
        if ([IO.Path]::GetDirectoryName($absoluteScratch) -ne $run -or [IO.Path]::GetFileName($absoluteScratch) -ne 'scratch') {
            throw 'Scratch path is outside the owned output.'
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        Assert-NoReparseAncestors $absoluteScratch
        if (Test-Path -LiteralPath $absoluteScratch) {
            $items = @((Get-Item -LiteralPath $absoluteScratch -Force)) + @(Get-ChildItem -LiteralPath $absoluteScratch -Force -Recurse)
            foreach ($item in $items) {
                $absolute = [IO.Path]::GetFullPath($item.FullName)
                if ($absolute -ne $absoluteScratch -and -not $absolute.StartsWith($absoluteScratch + '\', [StringComparison]::OrdinalIgnoreCase)) {
                    throw "Scratch item outside output: $absolute"
                }
                Assert-NoReparseAncestors $absolute
                if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch owner changed: $absolute" }
            }
            Remove-Item -LiteralPath $absoluteScratch -Recurse -Force -Confirm:$false
        }
        $summary.cleanup = 'DELETED_SCRATCH_LOGS_RETAINED'
    }
    catch { $summary.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        if ($canWriteResult) { $summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8 }
        else { $summary | ConvertTo-Json -Depth 6 | Write-Output }
    }
}
