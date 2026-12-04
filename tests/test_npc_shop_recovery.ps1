[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [ValidateSet('All','Transactions','Lifecycle','Checkpoint','Codec','Review','Stock','PurchaseBoundary','RandomGuns','BelloEntry','BelloState','FsmStart','GenerationSampling','GunSoulPosition')][string]$Case = 'All',
    [ValidateSet('None','Capture','Restore','CheckpointPersonal','RatTotal','StartGate','StockList','SoldoutPosition','RandomSetup','RandomRestore','BelloWarp','BelloRollback','FsmStart','FsmOnce','PersonalFlag','PersonalStat','PurchaseEarlyPersist','BelloStringLost','BelloEvents','OrdinaryEvents','JournalWaiting','WorldPosition','WorldCursorCapture','WorldCursorRestore','WorldMember','WorldFloor','WorldRetry','WorldLatest')][string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 -NoProfile is required.' }
if ($Mutation -ne 'None' -and -not $PSBoundParameters.ContainsKey('Case')) {
    $Case = if ($Mutation.StartsWith('World')) { 'GunSoulPosition' } else { @{ Capture='Transactions'; Restore='Transactions'; CheckpointPersonal='Checkpoint'; RatTotal='Transactions'; StartGate='Lifecycle'
        StockList='Stock'; SoldoutPosition='Stock'; RandomSetup='RandomGuns'; RandomRestore='RandomGuns'; BelloWarp='BelloEntry'; BelloRollback='BelloEntry'
        FsmStart='FsmStart'; FsmOnce='FsmStart'; PersonalFlag='GenerationSampling'; PersonalStat='GenerationSampling'
        PurchaseEarlyPersist='PurchaseBoundary'; BelloStringLost='BelloState'; BelloEvents='Lifecycle'; OrdinaryEvents='Lifecycle'; JournalWaiting='Lifecycle' }[$Mutation] }
}
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$native = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\','/')
$output = Join-Path $tempRoot ('etgm-npc-shop-recovery-' + [guid]::NewGuid().ToString('N'))
$scratch = Join-Path $output 'scratch'
$child = $null
$exitCode = 2

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

function Read-Members([string]$Path, [string]$Type, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "Parse error in ${Path}: $($errors[0])" }
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Type
    })
    if ($classes.Count -ne 1) { throw "Expected one type $Type in $Path" }
    $emitted = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($name -ceq '@shape') {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -or
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax]
            } else {
                $memberName = $name.Split('(')[0]
                $matched = ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $memberName) -or
                    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)
                if ($matched -and $name.Contains('(')) {
                    $matched = $_.PSObject.Properties['ParameterList'] -and
                        (($memberName + '(' + (($_.ParameterList.Parameters | ForEach-Object { $_.Type.ToString() }) -join ',') + ')') -ceq $name)
                }
                $matched
            }
        })
        if (($name -ne '@shape' -and $nodes.Count -ne 1) -or $nodes.Count -eq 0) { throw "Ambiguous or missing $Type.$name in $Path ($($nodes.Count))" }
        foreach ($node in $nodes) { if ($emitted.Add($node.SpanStart)) { $node.ToFullString() } }
    }
}

Assert-NoReparse $tempRoot
if (Test-Path -LiteralPath $output) { throw "Output exists: $output" }
$null = New-Item -ItemType Directory -Path $scratch
$owner = (Get-Acl -LiteralPath $output).Owner
$result = [ordered]@{
    sourceDirectory=$source; sourceHead=(& git -C $source rev-parse HEAD); fixtureDirectory=$PSScriptRoot
    decompiledRoot=$native; outputDirectory=$output; case=$Case; mutation=$Mutation
    status='NOT_RUN'; stage='extraction'; compileExit=$null; testExit=$null; runnerExit=$null
    cases=$null; checks=$null; failures=$null; infrastructure=$null; warnings=$null; errors=$null
    negativeControl=$null; cleanup='NOT_RUN'; nativeUnity=$false; legacySchema='NOT_TESTED'; windowPairing=$false
}
Write-Output "NPC_SHOP_RECOVERY_OUTPUT=$output"
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
    $productMembers = [ordered]@{
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoveryMagic','RecoveryFormat','HostCheckpointFormat','ClientJournalFormat',
            'RecoverySelectedItem','applyingRecovery','recoveryInventoryQuarantine','RecoveryEquipment','RecoveryInventory',
            'CaptureRecoveryEquipment','CaptureRecoveryInventory','RequireRecovery','ValidateRecoveryInventory','WriteRecoveryEquipment',
            'ReadRecoveryEquipment','EncodeRecoveryInventory','DecodeRecoveryInventory','ValidateRecoveryAssets','CreateRecoveryItem',
            'RecoveryItemMounted','MountRecoveryItem','MountRecoveryGun','DeserializeRecoveryItem','ApplyRecoveryInventory','PackRecoveryFile','UnpackRecoveryFile')
        'EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes','PickupStateMinimum','PassivePickedThisRun','ActivePickedThisRun',
            'applyingPickupState','PickupState','EquipmentKind','CapturePickupStateCore','EncodePickupState','DecodePickupState','ReconstructMergedVolley','ApplyPickupState')
        'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal','EncodeClientJournal','DecodeClientJournal','CaptureClientJournal','RestoreClientJournal')
        'EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulRecovery','GunSoulPileRecovery','GunSoulBonfireRecovery','WriteGunSoulRecovery','ReadGunSoulRecovery')
        'EtgMultiplayerVitals.cs' = @('VitalsEquipBytes','VitalsRecordSize','VitalsCoreSize','PlayerVitals','WriteVitalsRecord','WriteVitalsCore','ReadVitalsRecord','ReadVitalsCore')
        'EtgMultiplayerNpcContributions.cs' = @('MaxNpcContributions','NpcDebitEvidence','NpcContribution','SameNpcEquipment',
            'WriteNpcContributions','ReadNpcContributions','ValidateNpcContributionJournal','ValidateNpcContributionInventory')
        'EtgMultiplayerNpcRewardReceipt.cs' = @('NpcRewardEvidence','WriteNpcRewardEvidence','ReadNpcRewardEvidence','ValidateNpcRewardGroups')
        'EtgMultiplayerNpcJailRecovery.cs' = @('NpcJailFlags','NpcJailRecovery','NpcJailFsmRecovery','WriteNpcJailRecovery','ReadNpcJailRecovery')
        'EtgMultiplayerHostCheckpointState.cs' = @('MaxCheckpointPlayerBytes','NativeSessionStats','NativeSavedStats','NativeSessionSynergies',
            'CheckpointPlayer','CheckpointNativeContext','CopyNativeStats','WriteCheckpointStats','ReadCheckpointStats','WriteCheckpointString',
            'ReadCheckpointString','ReadCheckpointBool','ReadCheckpointBytes','EncodeCheckpointPlayer','DecodeCheckpointPlayer',
            'CaptureCheckpointPlayer','RestoreCheckpointNativeStats')
        'EtgMultiplayerHostContinuation.cs' = @('ApplyCheckpointNativeContext','RestoreCheckpointPlayer','PrepareHostContinuationForFloorLoad','TickHostContinuation','ApplyResumeFloorEntryEffects',
            'CheckpointGenerationFlagPrefix','CheckpointGenerationStatPrefix')
        'EtgMultiplayerReconnect.cs' = @('PrepareRecoveryForFloorLoad','TickClientRecovery','PersistClientRecovery')
        'EtgMultiplayerRecoveryCommit.cs' = @('RestoreClientJournalTransaction','CleanupClientRecoveryStage')
        'EtgMultiplayerBelloReaction.cs' = @('BelloBinding','belloBindings','belloReactions','belloRoomField','belloKeeperField','BindBello')
        'EtgMultiplayerMod.cs' = @('ParseConnectTarget','MaxPeers')
        'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
        'EtgMultiplayerWorld.cs' = @('WorldEnvelopeSize','MsgWorldEnvelope')
        'EtgMultiplayerPickups.cs' = @('MsgPickupDrop','PickupHeaderSize','PickupSpawnLength')
        'EtgMultiplayerNpcJailKey.cs' = @('NpcJailKeyId')
    }
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Net; using System.Net.Sockets; using System.Reflection; using System.Security.Cryptography; using System.Text; using UnityEngine; using Dungeonator; using HarmonyLib;'
    $builder = [Text.StringBuilder]::new()
    $null = $builder.AppendLine($imports + ' namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $productMembers.Keys) {
        foreach ($member in (Read-Members (Join-Path $source "src/$file") 'EtgMultiplayerPlugin' $productMembers[$file])) { $null = $builder.AppendLine($member) }
    }
    $null = $builder.AppendLine('} public static class WireProtocol {')
    foreach ($member in (Read-Members (Join-Path $source 'src/EtgMultiplayerProtocol.cs') 'WireProtocol' @('Magic','Revision','EnvelopeSize','MsgWorldEnvelope'))) { $null = $builder.AppendLine($member) }
    $null = $builder.AppendLine('}}')
    [IO.File]::WriteAllText((Join-Path $scratch 'ProductMembers.cs'), $builder.ToString())
    foreach ($file in @('EtgMultiplayerNpcShopRecovery.cs','NpcTradeLedger.cs','EtgMultiplayerMeterWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerBelloReactionWire.cs')) {
        Copy-Item -LiteralPath (Join-Path $source "src/$file") -Destination $scratch
    }
    . (Join-Path $PSScriptRoot 'RecoveryScenesFixture.ps1')
    [IO.File]::WriteAllText((Join-Path $scratch 'RecoveryScenes.cs'), (Read-RecoveryScenesFixture $source))
    $nativeMembers = [ordered]@{
        'BaseShopController' = @('@shape','Start','HandleDelayedFoyerInitialization','Update','OnDestroy','NotifyFailedPurchase','PurchaseItem',
            'NotifyStealSucceeded','NotifyStealFailed','AttemptToSteal','ConfigureOnPlacement','GetRandomLockedPaydayItem','HandleEnter',
            'OnProjectileCreated','BeginState','EndState','PlayerFired','ReinitializeFirstItemToKey','DoSetup','AssignItemFacing','LockItems',
            'GetStaticShopDataForMidGameSave','LoadFromMidGameSave','ClearStaticMemory','SetCapableOfBeingStolenFrom')
        'ShopItemController' = @('@shape','Initialize(PickupObject,BaseShopController)','InitializeInternal','ItemOnPreRigidbodyCollision',
            'ShouldSteal','Interact','ForceSteal','ForceOutOfStock')
        'ShopSubsidiaryZone' = @('@shape','HandleSetup(BaseShopController,RoomHandler,List<GameObject>,List<ShopItemController>)')
        'PlayerItem' = @('Pickup','Drop','CurrentRoomCooldown','CurrentTimeCooldown','CurrentDamageCooldown')
        'PassiveItem' = @('Pickup','MidGameDeserialize')
        'PlayerController' = @('MAX_ITEMS_HELD','AcquirePassiveItem','GetEquippedWith','DropActiveItem')
        'PlayerStats' = @('StatType')
        'StatModifier' = @('ModifyMethod')
        'Dungeonator/DungeonData' = @('Direction')
        'GlobalDungeonData' = @('ValidTilesets')
        'LootEngine' = @('GivePrefabToPlayer','SpawnItem','SpawnInternal','BecomeViableItem','PostprocessItemSpawn')
        'GameStatsManager' = @('GetFlag(GungeonFlags)','GetPlayerStatValue')
        'GameStats' = @('GetStatValue','SetStat','GetMaximumValue','SetMax','AddStats')
        'UltraFortunesFavor' = @('Start','OnDestroy','BulletCircleCenter','BeamCircleCenter','GoopCircleCenter')
        'tk2dSpriteAnimator' = @('Play(tk2dSpriteAnimationClip,float,float,bool)','SetFrame(int,bool)','CurrentFrame','WarpClipToLocalTime','SetFrameInternal','ProcessEvents')
        'TalkDoerLite' = @('State','IsTalking','IsInteractable','Update')
    }
    $builder = [Text.StringBuilder]::new()
    $null = $builder.AppendLine('using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using UnityEngine; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions; using Object = UnityEngine.Object;')
    foreach ($file in $nativeMembers.Keys) {
        $type = $file.Split('/')[-1]
        $modifier = if ($type -in @('LootEngine','GlobalDungeonData')) { 'static ' } else { '' }
        if ($file.Contains('/')) { $null = $builder.AppendLine('namespace Dungeonator {') }
        $null = $builder.AppendLine("public ${modifier}partial class $type {")
        foreach ($member in (Read-Members (Join-Path $native "$file.cs") $type $nativeMembers[$file])) { $null = $builder.AppendLine($member) }
        $null = $builder.AppendLine('}')
        if ($file.Contains('/')) { $null = $builder.AppendLine('}') }
    }
    [IO.File]::WriteAllText((Join-Path $scratch 'NativeMembers.cs'), $builder.ToString())
    foreach ($file in @('GungeonFlags.cs','TrackedStats.cs','TrackedMaximums.cs','CharacterSpecificGungeonFlags.cs','PlayableCharacters.cs','MidGameStaticShopData.cs','SpecialKeyItem.cs')) {
        Copy-Item -LiteralPath (Join-Path $native $file) -Destination $scratch
    }
    foreach ($file in @('NpcShopRecoveryNativeFixture.cs','NpcShopRecoveryTests.cs','GunSoulJournalPositionTests.cs')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $scratch }
    $result.productMembers = $productMembers; $result.nativeMembers = $nativeMembers
    $mutations = @{
        WorldPosition = @('ProductMembers.cs','if (latestWorldResult != null)','if (false)','gunsoul-position-other: latest member world result replaces the old journal position')
        WorldCursorCapture = @('ProductMembers.cs','journal.gunSoulWorldSequence = gunSoulCompletedSequence;','journal.gunSoulWorldSequence = 0;','gunsoul-position-consumed: consumed nonmember or unknown legacy history preserves the saved position')
        WorldCursorRestore = @('ProductMembers.cs','gunSoulWorldOnlineStartSequence = restore.snapshot.gunSoulWorldSequence ?? 0u;','gunSoulWorldOnlineStartSequence = 0;','gunsoul-position-consumed: consumed nonmember or unknown legacy history preserves the saved position')
        WorldMember = @('ProductMembers.cs','(frame.members & (1 << mySlot)) != 0','true','gunsoul-position-nonmember: consumed nonmember or unknown legacy history preserves the saved position')
        WorldFloor = @('ProductMembers.cs','pendingClientJournal.floor == myFloor && pendingClientJournal.gunSoulWorldSequence.HasValue','pendingClientJournal.gunSoulWorldSequence.HasValue','gunsoul-position-cross-floor: a new floor never applies the previous journal world position')
        WorldRetry = @('ProductMembers.cs','gunSoulWorldOnlineStartSequence = latestWorldResult.sequence;','','gunsoul-position-other: handshake retry does not repeat a consumed movement')
        WorldLatest = @('ProductMembers.cs','latestWorldResult.sequence != clientGunSoulRecoverySequence','clientGunSoulRecoverySequence == 0','gunsoul-position-own-later: latest member world result replaces the old journal position')
        Capture = @('ProductMembers.cs','journal.shop = CaptureNpcShopRecovery(player);','journal.shop = null;','purchase: journal contains actual purchased shop')
        Restore = @('ProductMembers.cs','RestoreNpcShopRecovery(restore);','','purchase: restored purchased anchor is retired')
        CheckpointPersonal = @('ProductMembers.cs','RestoreNpcShopPersonal(player, clientHostCheckpoint.players[mySlot].shop);','','checkpoint: client restores own checkpoint probability')
        RatTotal = @('EtgMultiplayerNpcShopRecovery.cs','saved.ratKeyPaid - permanent','saved.ratKeyPaid','rat-key: native total does not double count permanent contribution')
        StartGate = @('EtgMultiplayerNpcShopRecovery.cs','if (runtime != null && runtime.pending != null && !runtime.started) return false;','','start-gate: unfinished saved Start prevents transaction and warp')
        StockList = @('EtgMultiplayerNpcShopRecovery.cs','GameManager.Instance.ExtantShopTrackableGuids.Remove(trackable.EncounterGuid);','GameManager.Instance.ExtantShopTrackableGuids.Contains(trackable.EncounterGuid);','purchase: exact stock multiset removes regenerated contribution and preserves other shop')
        SoldoutPosition = @('EtgMultiplayerNpcShopRecovery.cs','slot.sign = sign;','sign.transform.localPosition = Vector3.zero; slot.sign = sign;','purchase: restored soldout sign keeps shelf world position')
        RandomSetup = @('EtgMultiplayerNpcShopRecovery.cs','plugin.npcShopRecoverySetup = runtime != null && runtime.pending != null;','plugin.npcShopRecoverySetup = false;','random-gun-initialization: pending native setup suppresses differentiator and rat quota side effects')
        RandomRestore = @('EtgMultiplayerNpcShopRecovery.cs','return Instance == null || (!Instance.npcShopRebuilding && !Instance.npcShopRecoverySetup);','return Instance == null || !Instance.npcShopRecoverySetup;','random-gun-initialization: journal rebuild suppresses differentiator and rat quota side effects')
        BelloWarp = @('EtgMultiplayerNpcShopRecovery.cs','NpcShopEntered.SetValue(shop, saved.entered);','NpcShopEntered.SetValue(shop, false);','bello-first-entry: journal installs selected key before warp without another selection')
        BelloRollback = @('EtgMultiplayerNpcShopRecovery.cs','NpcShopEntered.SetValue(shop, saved.entered);','NpcShopEntered.SetValue(shop, true);','bello-first-entry: first entry after checkpoint reselects exactly once in native order')
        FsmStart = @('EtgMultiplayerNpcShopRecovery.cs','new string[] { "Start", "OnEnable" }','new string[] { "OnEnable" }','unstarted-fsm: Start hook consumes the saved binding exactly once')
        FsmOnce = @('EtgMultiplayerNpcShopRecovery.cs','saved.applied || !__instance.Fsm.Started','!__instance.Fsm.Started','unstarted-fsm: later enable preserves native progress after Start binding')
        PersonalFlag = @('EtgMultiplayerNpcShopRecovery.cs','metBeetle = stats.m_flags.Contains(GungeonFlags.SHOP_HAS_MET_BEETLE),','metBeetle = stats.GetFlag(GungeonFlags.SHOP_HAS_MET_BEETLE),','generation-sampling: checkpoint and journal retain local flags under generation override')
        PersonalStat = @('EtgMultiplayerNpcShopRecovery.cs','ratKeyPaid = ratPaid, ratSeed = stats.CurrentResRatShopSeed,','ratKeyPaid = stats.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY), ratSeed = stats.CurrentResRatShopSeed,','generation-sampling: checkpoint and journal retain local rat total under generation override')
        PurchaseEarlyPersist = @('EtgMultiplayerNpcShopRecovery.cs','if (!plugin.CanUseLocalNpc(player)) return false;','if (!plugin.CanUseLocalNpc(player) || !plugin.PersistClientRecovery()) return false;','purchase-snapshot-boundary: purchase writes exactly one recovery file after the automatic drop')
        BelloStringLost = @('EtgMultiplayerNpcShopRecovery.cs','idleAnimation = variables.FindFsmString("IdleAnimName").Value,','idleAnimation = "",','bello-state-restore: Bello restore retains all six real strings including gun_idle')
        BelloEvents = @('EtgMultiplayerNpcShopRecovery.cs','__3 = true;','__3 = false;','presentation: Bello idle restart suppresses a real first-frame event')
        OrdinaryEvents = @('EtgMultiplayerNpcShopRecovery.cs','keeper.spriteAnimator.SetFrame(Mathf.Min(saved.animationFrame, clip.frames.Length - 1), false);','keeper.spriteAnimator.SetFrame(Mathf.Min(saved.animationFrame, clip.frames.Length - 1), true);','ordinary-animation: ordinary keeper suppresses restored Play and SetFrame events True')
        JournalWaiting = @('ProductMembers.cs','if (!PrepareGunSoulRecoveryRevival(savedGunSoul,','if (savedGunSoul != null && savedGunSoul.waiting && requestedSequence == 0) return; if (!PrepareGunSoulRecoveryRevival(savedGunSoul,','gunsoul-handshake: unselected GunSoul journal reaches handshake without a revival result')
    }
    if ($Mutation -ne 'None') {
        $change = $mutations[$Mutation]; $path = Join-Path $scratch $change[0]; $text = [IO.File]::ReadAllText($path)
        if ([regex]::Matches($text,[regex]::Escape($change[1])).Count -ne 1) { throw "Mutation target not unique: $Mutation" }
        [IO.File]::WriteAllText($path,$text.Replace($change[1],$change[2]))
    }
    foreach ($library in @('0Harmony.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','Mono.Cecil.dll','HarmonyXInterop.dll')) {
        Copy-Item -LiteralPath (Join-Path $game "BepInEx/core/$library") -Destination $scratch
    }
    $result.stage = 'compile'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($file in (Get-ChildItem -LiteralPath $scratch -Filter '*.cs' -File | Sort-Object Name)) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName),$null,$file.FullName))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($library in @('mscorlib.dll','System.dll','System.Core.dll')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/$library")))
    }
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $scratch '0Harmony.dll')))
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('NpcShopRecoveryTests',$trees.ToArray(),$references.ToArray(),$options)
    $exe = Join-Path $scratch 'NpcShopRecoveryTests.exe'; $stream = [IO.File]::Create($exe)
    try { $emit = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $output 'compile.log'),[string[]]@($emit.Diagnostics | ForEach-Object ToString))
    $result.compileExit = if ($emit.Success) { 0 } else { 1 }
    $result.errors = @($emit.Diagnostics | Where-Object Severity -eq 'Error').Count
    $result.warnings = @($emit.Diagnostics | Where-Object Severity -eq 'Warning').Count
    Write-Output "NPC_SHOP_RECOVERY_COMPILE exit=$($result.compileExit) errors=$($result.errors) warnings=$($result.warnings)"
    if (-not $emit.Success) {
        $result.status = 'COMPILE_FAILED'
        Write-Output (($emit.Diagnostics | Where-Object Severity -eq 'Error' | Select-Object -First 1).ToString())
        throw "Compile failed: $output/compile.log"
    }
    $result.stage = 'test'
    $child = Start-Process -FilePath $exe -ArgumentList $Case -WorkingDirectory $scratch -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'test.log') -RedirectStandardError (Join-Path $output 'test.err.log')
    $seconds = 0
    while (-not $child.WaitForExit(1000)) { $seconds++; if ($seconds % 15 -eq 0) { Write-Output "NPC_SHOP_RECOVERY_WAIT seconds=$seconds pid=$($child.Id)" } }
    $result.testExit = $child.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'test.log')); Write-Output $log
    $summary = [regex]::Match($log,'NPC-SHOP-RECOVERY cases=(\d+) checks=(\d+) failures=(\d+) infrastructure=(\d+)')
    if (-not $summary.Success) { throw 'Missing fixture summary.' }
    $result.cases=[int]$summary.Groups[1].Value; $result.checks=[int]$summary.Groups[2].Value
    $result.failures=[int]$summary.Groups[3].Value; $result.infrastructure=[int]$summary.Groups[4].Value
    if ($result.infrastructure -ne 0 -or $result.cases -eq 0 -or $result.testExit -notin @(0,1)) { throw 'Fixture infrastructure failure.' }
    if (($result.failures -eq 0) -ne ($result.testExit -eq 0)) { throw 'Inconsistent exit and summary.' }
    $result.status = if ($result.testExit -eq 0) { 'PASSED' } else { 'FAILED' }
    if ($Mutation -ne 'None') {
        $expected = 'FAIL ' + $mutations[$Mutation][3]
        $result.negativeControl = @{ expectedFailure=$expected; confirmed=($result.testExit -eq 1 -and $log.Contains($expected)) }
        if (-not $result.negativeControl.confirmed) { throw 'Negative control did not reach its named assertion.' }
    }
    $exitCode=$result.testExit
} catch {
    if ($result.status -ne 'COMPILE_FAILED') { $result.status='INFRA_FAILED' }
    $result.error=$_.Exception.ToString(); Write-Output "NPC_SHOP_RECOVERY_INFRA=$($result.error)"; $exitCode=2
} finally {
    try {
        if ($child -and -not $child.HasExited) { throw 'Owned child still active.' }
        $target=[IO.Path]::GetFullPath($scratch)
        if ([IO.Path]::GetDirectoryName($target) -cne $output -or [IO.Path]::GetFileName($target) -cne 'scratch' -or
            [IO.Path]::GetDirectoryName($output) -cne $tempRoot) { throw 'Cleanup outside owned output.' }
        Assert-NoReparse $target
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        foreach ($entry in Get-ChildItem -LiteralPath $target -Recurse -Force) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($entry.FullName)" }
        }
        $consumers=@(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0 })
        if ($consumers.Count) { throw 'Live output consumer.' }
        Remove-Item -LiteralPath $target -Recurse -Force
        $result.cleanup='REMOVED_SCRATCH'
    } catch { $result.cleanup='BLOCKED'; $result.cleanupError=$_.Exception.Message; $exitCode=2 }
    $result.runnerExit=$exitCode
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_SHOP_RECOVERY_RESULT=$output/result.json status=$($result.status) cleanup=$($result.cleanup) runnerExit=$exitCode"
}
exit $exitCode
