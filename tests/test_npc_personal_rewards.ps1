param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [Alias('MainSourceRevision')][string]$SourceRevision,
    [ValidateSet('all', 'manservantes', 'manuel', 'rat')][string]$Case = 'all',
    [ValidateSet('none', 'gun-transient-flag', 'deserialize-spawn', 'drop-cache-lost', 'gift-source-lost',
        'mimic-owner-lost', 'glitch-native-skipped', 'unknown-retry', 'rat-source-lost')][string]$Mutation = 'none',
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('etgm-npc-personal-check-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Mutation -eq 'rat-source-lost' -and $Case -ne 'rat') { throw 'RAT_MUTATION_REQUIRES_CASE_RAT' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot -or
    -not [IO.Path]::GetFileName($out).StartsWith('etgm-npc-personal-check-', [StringComparison]::Ordinal)) {
    throw 'OUTPUT_MUST_BE_NEW_NAMED_TEMP_CHILD'
}
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_PATH: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-NoReparse $out
function Source-Text([string]$Path, [switch]$Optional) {
    if ($SourceRevision) {
        $listed = & git -C $project ls-tree --name-only $SourceRevision -- $Path
        if ($LASTEXITCODE -ne 0) { throw 'SOURCE_REVISION_READ_FAILED' }
        if (-not $listed -and $Optional) { return '' }
        $text = & git -C $project show "${SourceRevision}:${Path}"
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_MISSING: $Path" }
        return $text -join "`n"
    }
    $file = Join-Path $project $Path
    if ($Optional -and -not (Test-Path -LiteralPath $file)) { return '' }
    return [IO.File]::ReadAllText($file)
}
function Extract([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "MEMBER_NOT_UNIQUE: $Signature"
    }
    $brace = $Text.IndexOf('{', $start)
    $depth = 1
    for ($finish = $brace + 1; $finish -lt $Text.Length -and $depth -gt 0; $finish++) {
        if ($Text[$finish] -eq '{') { $depth++ }
        if ($Text[$finish] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "MEMBER_UNBALANCED: $Signature" }
    return $Text.Substring($start, $finish - $start)
}
$interaction = Source-Text 'src/EtgMultiplayerNpcInteraction.cs'
$pickups = Source-Text 'src/EtgMultiplayerPickups.cs'
$environment = Source-Text 'src/EtgMultiplayerEnvironment.cs'
$world = Source-Text 'src/EtgMultiplayerWorldLoot.cs'
$revival = Source-Text 'src/EtgMultiplayerChestRevival.cs'
$carry = Source-Text 'src/EtgMultiplayerChestCarry.cs'
$personal = Source-Text 'src/EtgMultiplayerNpcPersonalRewards.cs' -Optional
if (-not $personal) { throw 'SOURCE_HAS_NO_PERSONAL_IMPLEMENTATION; baseline absence is not a behavioral test result' }
$attribute = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
$product = 'using System; using System.IO; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using UnityEngine; using HarmonyLib; using Dungeonator; using HutongGames.PlayMaker.Actions; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$product += Extract $interaction 'private void InstallNpcInteractionHooks('
$product += [regex]::Matches($interaction, '(?m)^\s*partial void InstallNpc\w+Hooks\(Harmony harmony\);').Value -join "`n"
$product += Extract $interaction 'private bool CanUseLocalNpc('
foreach ($signature in @('public static void GunDroppedPostfix(', 'public static void EquipmentDroppedPostfix(',
    'private void ObserveLocalDrop(', 'private void GroundedLocalDrop(', 'public static bool EquipmentPickupPrefix(',
    'private bool FilterEquipmentPickup(', 'private NetPickup CreateOwnedSharedPickup(', 'private void TrackPickup(',
    'private void RegisterOwnedHostPickup(')) {
    $product += $attribute + (Extract $pickups $signature)
}
$pickupState = Source-Text 'src/EtgMultiplayerPickupState.cs'
$product += Extract $pickupState 'private sealed class PickupState'
foreach ($signature in @('private static byte EquipmentKind(', 'private static PickupState CapturePickupState(',
    'private static PickupState CapturePickupStateCore(', 'private void ApplyPickupState(')) {
    $product += $attribute + (Extract $pickupState $signature)
}
$recovery = Source-Text 'src/EtgMultiplayerRecoveryState.cs'
$product += Extract $recovery 'private sealed class RecoveryEquipment'
$product += Extract $recovery 'private sealed class RecoveryInventory'
foreach ($signature in @('private static void ValidateRecoveryAssets(', 'private PickupObject CreateRecoveryItem(',
    'private static bool RecoveryItemMounted(', 'private bool MountRecoveryItem(', 'private Gun MountRecoveryGun(',
    'private void DeserializeRecoveryItem(', 'private void ApplyRecoveryInventory(')) {
    $product += $attribute + (Extract $recovery $signature)
}
$product += $attribute + (Extract (Source-Text 'src/EtgMultiplayerRecoveryCompletion.cs') 'private void PublishClientRecoveryCompletion(')
foreach ($signature in @('private static int EnvironmentId(', 'public static bool ChestOpenPrefix(',
    'public static void ChestOpenPostfix(', 'public static bool MajorBreakPrefix(', 'public static void MajorBreakPostfix(',
    'public static bool MajorDamagePrefix(', 'public static void MajorDamagePostfix(', 'private void PublishBreakable(')) {
    $product += Extract $environment $signature
}
$product += Extract $environment 'private sealed class ClientEnvironmentRequest'
foreach ($signature in @('private void HandleEnvironmentAck(', 'private void RegisterEnvironmentRequest(',
    'private void TickEnvironmentRequests(', 'private static int ClassifyEnvironmentRequest(')) {
    $product += Extract $environment $signature
}
$product += Extract $world 'public static void WorldLootSpawnPostfix('
if ($world.Contains('private string EvaluateGroundLootVerdict(')) {
    $product += Extract $world 'private string EvaluateGroundLootVerdict('
}
$product += Extract $world 'private void TickGroundLootSweep('
$product += Extract (Source-Text 'src/EtgMultiplayerRainbowLoot.cs') 'public static bool RainbowLootProcessingPrefix('
$product += Extract $revival 'public static IEnumerable<CodeInstruction> CoopChestTranspiler('
$product += Extract $revival 'public static GameManager.GameType CoopChestGameType('
if ($revival.Contains('public static bool CoopChestModeForChest(')) {
    $product += Extract $revival 'public static bool CoopChestModeForChest('
    $product += Extract $revival 'public static IEnumerable<CodeInstruction> CoopChestModeTranspiler('
}
foreach ($signature in @('private void InstallChestCarryHooks(', 'private static List<CachedChestData> ChestCarryChestos(', 'private static void ChestCarrySetSpawning(',
    'public static bool ChestCarryEffectPrefix(', 'public static bool ChestCarryFloorPrefix(',
    'public static void ChestCarryMidGamePrefix(', 'public static void ChestCarryMidGamePostfix(',
    'private void OnChestCarryFloorLoaded(')) { $product += Extract $carry $signature }
if ($carry.Contains('private void TakeOverChestCarry(')) { $product += Extract $carry 'private void TakeOverChestCarry(' }
$product += Extract (Source-Text 'src/EtgMultiplayerChestCarrySource.cs') 'private void SubmitChestCarrySource('
$product += '}}'
$native = 'using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using Dungeonator; using Object = UnityEngine.Object; '
foreach ($className in @('SynergraceGiveSelectedPickup', 'SpawnPickup')) {
    $source = [IO.File]::ReadAllText((Join-Path $decompiled "HutongGames.PlayMaker.Actions/$className.cs"))
    $native += "namespace HutongGames.PlayMaker.Actions { public partial class $className {" + $attribute +
        (Extract $source 'public override void OnEnter()') + '}}'
}
$chest = [IO.File]::ReadAllText((Join-Path $decompiled 'Chest.cs'))
$native += 'public partial class Chest {' + $attribute +
    (Extract $chest 'public static Chest Spawn(Chest chestPrefab, Vector3 basePosition, RoomHandler room, bool ForceNoMimic = false)') +
    $attribute + (Extract $chest 'protected void SpewContentsOntoGround(') +
    $attribute + ((Extract $chest 'protected void Open(').Replace('protected void Open(', 'public void Open(')) +
    $attribute + (Extract $chest 'private void DoMimicTransformation(') +
    $attribute + (Extract $chest 'private void OnDamaged(') + '}'
$loot = [IO.File]::ReadAllText((Join-Path $decompiled 'LootEngine.cs'))
$native += 'public static partial class LootEngine {' + $attribute +
    (Extract $loot 'public static DebrisObject SpawnItem(') + $attribute +
    (Extract $loot 'public static List<DebrisObject> SpewLoot(') + $attribute +
    (Extract $loot 'public static DebrisObject SpewLoot(GameObject') + $attribute +
    (Extract $loot 'public static bool TryGivePrefabToPlayer(') + '}'
$actor = [IO.File]::ReadAllText((Join-Path $decompiled 'AIActor.cs'))
$pinata = Extract $actor 'private void HandleLootPinata('
$safeDropsAt = $pinata.IndexOf('if (AdditionalSafeItemDrops.Count > 0 &&', [StringComparison]::Ordinal)
if ($safeDropsAt -lt 0) { throw 'NATIVE_SAFE_REWARDS_BLOCK_MISSING' }
$native += 'public partial class AIActor {' + $attribute +
    'public void HandleLootPinata(bool fallback) { GameManager.Instance.Dungeon.data.missingMimicRoom = fallback; Vector3 vector = transform.position; LootEngine.SpawnItem(PickupObjectDatabase.GetById(103).gameObject, vector, Vector2.zero, 0f); ' +
    $pinata.Substring($safeDropsAt) + '}'
$bullet = [IO.File]::ReadAllText((Join-Path $decompiled 'BulletThatCanKillThePast.cs'))
$native += 'public partial class BulletThatCanKillThePast {' + $attribute +
    (Extract $bullet 'public override void Pickup(') + '}'
$cache = [IO.File]::ReadAllText((Join-Path $decompiled 'CachedChestData.cs'))
$native += 'public partial class CachedChestData {' + $attribute + (Extract $cache 'public string Serialize()') +
    (Extract $cache 'public void Deserialize(') + (Extract $cache 'public CachedChestData(Chest c)') + '}'
$teleporter = [IO.File]::ReadAllText((Join-Path $decompiled 'ChestTeleporterItem.cs'))
$native += 'public partial class ChestTeleporterItem {'
foreach ($signature in @('public override void MidGameDeserialize(', 'public override void MidGameSerialize(',
    'public override void Pickup(', 'protected override void OnPreDrop(', 'private void HandleNewFloorLoaded(')) {
    $native += $attribute + (Extract $teleporter $signature)
}
$native += '}'
foreach ($entry in @(
    @{ Name = 'Gun'; Signatures = @('public override void Pickup(', 'public void CopyStateFrom(') },
    @{ Name = 'GunInventory'; Signatures = @('public Gun AddGunToInventory(', 'public Gun CreateGunForAdd(') },
    @{ Name = 'PlayerItem'; Signatures = @('public override void Pickup(', 'public DebrisObject Drop(', 'protected virtual void CopyStateFrom(') },
    @{ Name = 'PassiveItem'; Signatures = @('public virtual DebrisObject Drop(') },
    @{ Name = 'PlayerController'; Signatures = @('public DebrisObject DropActiveItem(', 'public DebrisObject DropPassiveItem(') }
)) {
    $source = [IO.File]::ReadAllText((Join-Path $decompiled ($entry.Name + '.cs')))
    $native += 'public partial class ' + $entry.Name + ' {'
    foreach ($signature in $entry.Signatures) { $native += $attribute + (Extract $source $signature) }
    $native += '}'
}
$native = $native -replace '\b(makeActive|doPoof|disablePostprocessing):\s*', ''
if ($Case -eq 'rat') {
    $native = 'using HutongGames.PlayMaker.Actions; ' + $native
    $pickupNative = [IO.File]::ReadAllText((Join-Path $decompiled 'PickupObject.cs'))
    $native += 'public partial class PickupObject {'
    foreach ($signature in @('protected bool ShouldBeTakenByRat(', 'protected IEnumerator HandleRatTheft(', 'protected void OnSharedPickup(')) {
        $native += $attribute + (Extract $pickupNative $signature)
    }
    $native += '} public partial class PassiveItem {'
    $passiveNative = [IO.File]::ReadAllText((Join-Path $decompiled 'PassiveItem.cs'))
    foreach ($signature in @('public static void IncrementFlag(', 'public static void DecrementFlag(', 'public static bool IsFlagSetAtAll(', 'public static bool IsFlagSetForCharacter(')) {
        $native += $attribute + (Extract $passiveNative $signature)
    }
    $native += '} namespace HutongGames.PlayMaker.Actions { public partial class ThievingRatGrabby {'
    $ratNative = [IO.File]::ReadAllText((Join-Path $decompiled 'HutongGames.PlayMaker.Actions/ThievingRatGrabby.cs'))
    foreach ($signature in @('public override void Awake(', 'public override void OnEnter(', 'private IEnumerator HandleGrabby(', 'public override void OnLateUpdate(')) {
        $native += $attribute + (Extract $ratNative $signature)
    }
    $native = $native.Replace('base.encounterTrackable', 'encounterTrackable')
    $native += '}}'
}
switch ($Mutation) {
    'rat-source-lost' {
        $before = 'replacement = "NpcPersonalRatSpawnItem";'
        if ([regex]::Matches($personal, [regex]::Escape($before)).Count -ne 1) { throw 'MUTATION_TARGET_NOT_UNIQUE' }
        $personal = $personal.Replace($before, 'replacement = null;')
    }
    'gun-transient-flag' {
        $before = 'gun != null && gun.HasBeenPickedUp'
        if (-not $personal.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $personal = $personal.Replace($before, 'gun != null && gun.HasEverBeenAcquiredByPlayer')
    }
    'deserialize-spawn' {
        $before = 'ChestCarrySetSpawning(__instance, false);'
        if (-not $product.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $product = $product.Replace($before, $before + ' plugin.StartNpcPersonalChestCarry(__instance);')
    }
    'drop-cache-lost' {
        $before = 'ChestCarryChestos(target).AddRange(cached.FindAll(chest => chest is NpcPersonalChestData));'
        if (-not $personal.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $personal = $personal.Replace($before, '')
    }
    'gift-source-lost' {
        $before = '&& action.spawnLocation == SpawnPickup.SpawnLocation.GiveToPlayer && (doctor || lost'
        if (-not $personal.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $personal = $personal.Replace($before, '&& false ' + $before)
    }
    'mimic-owner-lost' {
        $before = 'rewards.owner = source.owner != Guid.Empty ? source.owner : Instance.participantId;'
        if (-not $personal.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $personal = $personal.Replace($before, 'rewards.owner = Guid.Empty;')
    }
    'glitch-native-skipped' {
        $before = 'NpcPersonalNativeOpen.Invoke(chest, new object[] { source.player });'
        if (-not $personal.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $personal = $personal.Replace($before, '')
    }
    'unknown-retry' {
        $before = 'source.variantOutcome = outcome;'
        if (-not $personal.Contains($before)) { throw 'MUTATION_TARGET_MISSING' }
        $personal = $personal.Replace($before, $before + ' if (outcome == EnvironmentAckUnknown) source.variantRequest = 0;')
    }
}
$fixture = Join-Path $PSScriptRoot 'NpcPersonalRewardTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$nativeAssembly = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
foreach ($path in (@($fixture, $compiler, $nativeAssembly) + @($dependencies | ForEach-Object { Join-Path $core $_ }))) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
$scratch = @('NativeMethods.cs', 'ProductMethods.cs', 'PersonalRewards.cs', 'NpcPersonalRewardTests.cs',
    'TransactionLedger.cs', 'NpcPersonalRewardTests.exe') + $dependencies
if ($Case -eq 'rat') { $scratch += 'NpcRatRewardTests.cs' }
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$report = [ordered]@{
    issue = 1059; status = 'NOT_RUN'; sourceDirectory = $project; case = $Case
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'WORKTREE' }); mutation = $Mutation
    outputDirectory = $out; compileExit = $null; testExit = $null; checks = $null; failures = $null; errors = $null; cleanup = 'NOT_RUN'
    mutationDetected = $false
    realHarmony = $true; nativeUnity = $false; nativeGame = $false
    candidateStatus = 'FROZEN_FOR_INDEPENDENT_REVIEW_NOT_EXECUTED_BY_AUTHOR'
    knownGap = 'Author has not compiled or executed this candidate. Kind16 extends existing environment request/ACK; integration assigns compatibility. Unknown/expiry remain unconfirmed under the existing five second contract. Unity, enemy authority transport and Glitch floor checkpoint/layout propagation are not executed by this runner.'
    groundScanSourceExclusion = $world.Contains('if (RegisterNpcPersonalMimicDrop(pickup)) verdict = "npc-personal";')
    boundaries = @(
        'Runs current product personal hooks, NPC installer and extracted pickup/environment/rainbow/coop routing methods with real Harmony.'
        'Executes extracted native Synergrace.OnEnter, SpawnPickup.OnEnter, Chest.Spawn(Vector3), Open, DoMimicTransformation, SpewContentsOntoGround, LootEngine.SpawnItem, SpewLoot(list/single), TryGivePrefabToPlayer and BulletThatCanKillThePast.Pickup.'
        'Executes native Gun.Pickup, GunInventory.AddGunToInventory/CreateGunForAdd, PlayerItem.Pickup/Drop/CopyStateFrom, PassiveItem.Drop and PlayerController.DropActiveItem/DropPassiveItem.'
        'Executes native CachedChestData constructor/Serialize/Deserialize and ChestTeleporterItem Pickup/OnPreDrop/MidGameSerialize/MidGameDeserialize/HandleNewFloorLoaded.'
        'Executes product Capture/ApplyPickupState, RegisterOwnedHostPickup, CreateOwnedSharedPickup/TrackPickup, TickGroundLootSweep, the complete ApplyRecoveryInventory and PublishClientRecoveryCompletion.'
        'Unity cloning models only serialized fields, excludes NonSerialized/private fields and clones components; this is a controlled boundary, not Unity execution.'
        'Coroutine fixture advances to first yield synchronously and tracks each MonoBehaviour owner; Destroy cancels that owner. Source retirement is immediate in the fixture instead of the native 0.8 second delay; repeated floor callbacks count carrier routines and inspect m_isSpawning, not global animation routines.'
        'Merged-main dependencies declare Ark reset state, native MinusOne/drop/sale fields, Truth chest state and private turbo modifier fields. Their declarations allow current product slices to bind; this runner does not exercise Ark, Truth, MinusOne, Ox or Turbo feature scenarios.'
        'Dodger coroutine, chest animation/content selection, Break presentation, teleporter placement/upgrade coroutine, active equip capacity, terrain, transport, FSM, codec validation and storage are fixtures. Native InitializePlayerData and host continuation completion are hook wiring only; client completion admission is a fixture.'
        'Cecil checks installed Assembly-CSharp source call edges and overloads without executing Unity. This is static binding evidence, not native execution.'
        'Ground scan executes TickGroundLootSweep over controlled Unity object discovery; trace output is captured in memory.'
        'Mimic transformation, OnDamaged and glitch Open use complete native bodies; the AI safe-reward tail is extracted unchanged with controlled preceding currency/terrain setup. AI spawning and host queue scheduling are fixtures. Source encoding/admission/application, transaction ledger, client ACK and five second retry/expiry execute product code.'
        'Mimic recipient ground cloning and native grant/drop execute; wire delivery, grant authorization and replica AI lifecycle are controlled boundaries. Glitch stops at observing native Open call DelayedLoadNextLevel; descriptor/checkpoint/layout transport and client Replay are not executed.'
        'No WINDOW pairing; no deployment, save changes, network calls, or hashes.'
    )
}
if ($Case -eq 'manservantes') {
    $report.issue = 1073
    $report.knownGap = 'Manservantes named caller candidate is not compiled or executed by its author. This case does not execute the legacy personal suite, its seven mutations, native FSM scheduling, reward selection, Unity, network transport or persistent recovery.'
    $report.boundaries = @(
        'Installs current product personal/NPC and pickup hooks with real Harmony. Executes only Manservantes named gift cases for host/client roles and plain/Clone owner names; default all retains the legacy suite.'
        'Executes extracted native SpawnPickup.OnEnter, LootEngine.TryGivePrefabToPlayer, SpewLoot(single), PlayerItem.Pickup/Drop/CopyStateFrom, PlayerController.DropActiveItem and LootEngine.SpawnItem.'
        'Fills the active slot through native TryGivePrefabToPlayer/Pickup; tests overflow leaves the acquired item held, source belongs to current talker before scanning, previous talker cannot claim, and recipient frees capacity through native Drop before claiming.'
        'Host executes product TickGroundLootSweep with controlled Unity discovery; client Scan invokes product ObserveLocalDrop as a controlled observation entry, not a native client periodic sweep. Pickup admission and acquired-state capture use product bodies.'
        'After claim, native active Drop clones and CopyStateFrom precedes drop observation. Host owned registration and client pending-drop routing execute product bodies; world reroll, publication, wire encoding/delivery and storage are fixture boundaries.'
        'Owner/FSM/state/mode/location/nonlocal-talker mismatches preserve existing routing for the same pickup. Rainbow executes native note branch with a controlled note sink.'
        'Actual asset binding was read statically from shared_auto_001 NPC_Manservantes / Dungeon FSM -1494507222154087784 / Gift and End state 6; fixture constructs those parameters and selects a controlled active reward, without loading assets or running the FSM/reward randomizer.'
        'Unity cloning models serialized fields and components. GetEquippedWith, capacity value, physics, grounding, UI and actor availability are controlled substitutes. Later GiveConsumable/inflation actions are outside this runner; no coin behavior is claimed executed.'
        'SourceRevision (alias MainSourceRevision) replaces product inputs only, retaining current fixture and native extraction. An old product must compile and fail named behavior assertions with errors=0; compile/exception failures are not regression detection.'
        'No legacy 477-case run, seven-mutation run, Cecil NativeEdges suite, WINDOW pairing, deployment, save changes, network calls or hashes.'
    )
}
if ($Case -eq 'manuel') {
    $report.issue = 1096
    $report.scope = 'named-monster-manuel-personal-gift'
    $report.knownGap = 'Monster Manuel named caller candidate requires independent execution. Shared named Dave gift cases are parameterized; legacy default all and Manservantes assertions remain available, and neither is run by this case.'
    $report.boundaries = @(
        'Installs actual product personal/NPC and pickup hooks with real Harmony, and executes only Monster Manuel named gift cases for host/client and plain/Clone owner names.'
        'Runs native SpawnPickup.OnEnter, LootEngine.TryGivePrefabToPlayer/SpewLoot(single), PlayerItem.Pickup/Drop/CopyStateFrom and PlayerController.DropActiveItem with controlled active capacity; recipient is the current actual local TalkingPlayer.'
        'Product source tagging, pickup entry, CapturePickupState, TickGroundLootSweep and grounded sharing are executed. Full slot overflow, acquisition and later sharing, unrelated identity fields and Rainbow behavior retain the shared named gift assertions.'
        'Actual asset is shared_auto_001 NPC_Monster_Manuel, Tutorial Knight Intro FSM 6366335478682298829, Set Mode state 7, DaveStyleFloorReward/GiveToPlayer. Injection prerequisite and placement are static asset evidence, not generated-room execution.'
        'Fixture selects a controlled active reward; native reward pool selection, PlayMaker scheduling, Unity cloning/physics, real network and persistent recovery are not executed. No legacy suite, WINDOW, deployment, save changes or hashes.'
        'Host Scan executes actual TickGroundLootSweep; client Scan directly invokes actual ObserveLocalDrop. Neither is native scene discovery or network scheduling.'
    )
}
if ($Case -eq 'rat') {
    $report.issue = 1128
    $report.scope = 'rat-personal-reward-inheritance'
    $report.candidateStatus = 'SCOPED_FIXTURE_ONLY_NOT_NATIVE_ACCEPTANCE'
    $report.sourceHead = (& git -C $project rev-parse HEAD)
    $report.fixtureDirectory = $PSScriptRoot
    $report.knownGap = 'Only rat cases run; native scene/FSM scheduling, random loot selection, Unity physics, network delivery and storage remain modeled. SourceRevision selects product only.'
    $report.boundaries = @(
        'NPC Lost Adventurer gift uses actual SpawnPickup.OnEnter, TryGivePrefabToPlayer and SpewLoot; the positive source is attached by the actual personal installer and Harmony transpilers, never manually constructed.'
        'Complete native PickupObject.ShouldBeTakenByRat/HandleRatTheft and ThievingRatGrabby.Awake/OnEnter/OnLateUpdate/HandleGrabby are extracted. Native HandleRatTheft instantiates a modeled prefab and assigns TargetObject by walking its FSM actions.'
        'The modeled prefab clones one Grabby state/action. The driver schedules that state and destroys the rat after Finish; it does not execute PlayMaker pathfinding or the actual resource graph. Source asset/IL evidence is documented separately.'
        'Native SpawnItem is executed. Existing fixture SpawnInternal invokes modeled grounded Gun.DropGun; actual product postfix/ObserveLocalDrop/GroundedLocalDrop run synchronously. Client unclaimed gun deletion and host shared-world registration are separate predicates.'
        'Host first sweep executes actual TickGroundLootSweep with modeled discovery; client non-gun observation calls actual ObserveLocalDrop explicitly. World reroll/publication and transport are existing counters, not actual random rolls or packets.'
        'Native Gun/PlayerItem Pickup and PlayerItem/PlayerController Drop run; gun drop physics, active capacity, room/distance inputs, sprite positions and fixed same-kind/quality reward pool are controlled models. Passive flags use native helpers, not a simulated rat algorithm.'
        'A supplementary nonempty-owner probe changes the owner on a real gift source; it is not evidence that a normally tracked remote-owner pickup can be stolen. It verifies inheritance and existing owner admission only.'
        'No legacy 477/106, other mutations, full build, Unity, WINDOW, deployment, save writes or hashes.'
    )
}
$failure = $null
Write-Output "NPC_PERSONAL_OUTPUT=$out"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
try {
    [IO.File]::WriteAllText((Join-Path $out 'ProductMethods.cs'), $product, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $out 'NativeMethods.cs'), $native, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Join-Path $out 'PersonalRewards.cs'), $personal, [Text.UTF8Encoding]::new($false))
    if ($personal.Contains('ValidNpcPersonalVariantPacketSlice(')) {
        $slice = 'EtgMultiplayerPacketSlice.cs'
        $scratch += $slice
        [IO.File]::WriteAllText((Join-Path $out $slice), (Source-Text "src/$slice"), [Text.UTF8Encoding]::new($false))
    }
    [IO.File]::WriteAllText((Join-Path $out 'TransactionLedger.cs'), (Source-Text 'src/EtgMultiplayerTransactionLedger.cs'), [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $fixture -Destination $out
    if ($Case -eq 'rat') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcRatRewardTests.cs') -Destination $out }
    foreach ($dependency in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $out }
    $exe = Join-Path $out 'NpcPersonalRewardTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/r:"{0}"' -f (Join-Path $out '0Harmony.dll')),
        ('/r:"{0}"' -f (Join-Path $out 'Mono.Cecil.dll')), ('/out:"{0}"' -f $exe)) +
        @($scratch | Where-Object { $_.EndsWith('.cs') } | ForEach-Object { '"{0}"' -f (Join-Path $out $_) })
    if ($Case -eq 'rat') { $arguments += '/define:NPC_RAT_FIXTURE' }
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $out -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $out 'compile.log') -RedirectStandardError (Join-Path $out 'compile.err.log')
    $processes.Add($compile)
    $report.compileExit = $compile.ExitCode
    $compilerLog = [IO.File]::ReadAllText((Join-Path $out 'compile.log'))
    $report.compilerWarnings = [regex]::Matches($compilerLog, '\bwarning CS\d+:').Count
    $report.compilerErrors = [regex]::Matches($compilerLog, '\berror CS\d+:').Count
    if ($compile.ExitCode -ne 0) { throw 'NPC_PERSONAL_COMPILE_FAILED' }
    $test = Start-Process -FilePath $exe -ArgumentList @(('"{0}"' -f $nativeAssembly), $Case) -WorkingDirectory $out -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $out 'run.log') -RedirectStandardError (Join-Path $out 'run.err.log')
    $processes.Add($test)
    $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $out 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, '(?m)^NPC-PERSONAL checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
    if (-not $summary.Success) { throw 'NPC_PERSONAL_SUMMARY_MISSING' }
    $report.checks = [int]$summary.Groups[1].Value
    $report.failures = [int]$summary.Groups[2].Value
    $report.errors = [int]$summary.Groups[3].Value
    if ($Case -eq 'rat') {
        $ratSummary = [regex]::Match($log, '(?m)^NPC-RAT cases=(\d+)\r?$')
        if (-not $ratSummary.Success) { throw 'NPC_RAT_CASE_SUMMARY_MISSING' }
        $report.cases = [int]$ratSummary.Groups[1].Value
    }
    if ($report.checks -eq 0) { throw 'NPC_PERSONAL_NO_CHECKS' }
    $report.status = if ($report.errors -gt 0) { 'ERROR' }
        elseif ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS_SCOPED' } else { 'FAIL' }
    if ($Mutation -ne 'none') {
        $expectedFailure = switch ($Mutation) {
            'rat-source-lost' { 'FAIL rat replacement retains real gift source before first observation' }
            'gun-transient-flag' { 'FAIL acquired service reward reenters sharing 100' }
            'deserialize-spawn' { 'FAIL even held carrier deserialization only restores data' }
            'drop-cache-lost' { 'FAIL teleporter CopyStateFrom transfers personal cache before drop observation' }
            'gift-source-lost' { 'FAIL named full-inventory gift retains personal source' }
            'mimic-owner-lost' { 'FAIL mimic native safe drops retain only original participant ownership' }
            'glitch-native-skipped' { 'FAIL personal glitch host executes native route once' }
            'unknown-retry' { 'FAIL Unknown cannot create a replacement transaction' }
        }
        $report.mutationDetected = $test.ExitCode -eq 1 -and $report.errors -eq 0 -and
            $report.failures -gt 0 -and $log.Contains($expectedFailure)
        if (-not $report.mutationDetected -and $report.errors -eq 0) { $report.status = 'MUTATION_NOT_DETECTED' }
    }
} catch {
    $failure = $_
    $report.status = 'ERROR'
    $report.error = $_.Exception.Message
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($out)) -ne $tempRoot) { throw 'OUTPUT_OUTSIDE_TEMP' }
        Assert-NoReparse $out
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'OWNED_PROCESS_RUNNING' } }
        $snapshot = @(Get-CimInstance Win32_Process -ErrorAction Stop)
        $parentOf = @{}
        foreach ($entry in $snapshot) { $parentOf[[int]$entry.ProcessId] = [int]$entry.ParentProcessId }
        $ancestors = [Collections.Generic.HashSet[int]]::new()
        $null = $ancestors.Add([int]$PID)
        $cursor = $parentOf[[int]$PID]
        while ($cursor -gt 0 -and $ancestors.Add($cursor)) { $cursor = $parentOf[$cursor] }
        $consumers = @($snapshot | Where-Object {
            -not $ancestors.Contains([int]$_.ProcessId) -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($leaf in $scratch) {
            $path = [IO.Path]::GetFullPath((Join-Path $out $leaf))
            if ([IO.Path]::GetDirectoryName($path) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'SCRATCH_IS_DIRECTORY' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($leaf in $scratch) {
            $path = Join-Path $out $leaf
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'GENERATED_INPUTS_AND_BINARIES_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report.runnerExit = if ($null -ne $failure) { 1 } elseif ($Mutation -ne 'none' -and $report.mutationDetected) { 0 } elseif ($report.status -ne 'PASS_SCOPED') { 1 } else { 0 }
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_PERSONAL_RESULT=$out/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($Mutation -ne 'none' -and $report.mutationDetected) { exit 0 }
if ($report.status -ne 'PASS_SCOPED') { exit 1 }
