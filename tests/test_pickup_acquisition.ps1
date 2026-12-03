param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$SourceRevision = '',
    [ValidateSet('All', 'ActiveDropPending')][string]$Case = 'All',
    [switch]$LegacyAcquiredState,
    [switch]$SkipMutations,
    [string[]]$Mutation = @(),
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('build/pickup-acquisition-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($Case -eq 'ActiveDropPending' -and ($LegacyAcquiredState -or $Mutation.Count)) { throw 'ACTIVE_CASE_FILTER_CONFLICT' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\')
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $out.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_OUTSIDE_WORKTREE' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$sourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$decompiled = Join-Path $game 'multiplayer_mod/decompiled'
$core = Join-Path $game 'BepInEx/core'
$legacyRevision = '8e1a6ea3a1d852b55377628518906ec5420e032f'
$parser = Join-Path $game 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $parser $assembly) }
function Read-Product([string]$file, [string]$revision) {
    if (-not $revision) { return [IO.File]::ReadAllText((Join-Path $sourceDirectory $file)) }
    $text = @(& git -C (Split-Path -Parent $sourceDirectory) show "${revision}:src/$file")
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $file" }
    return $text -join "`n"
}
function Member($tree, [string]$name) {
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1)
    })
    if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE $name" }
    return $nodes[0]
}
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
function Method([string]$file, [string]$signature) {
    $text = Get-Content -LiteralPath (Join-Path $decompiled $file) -Raw
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw "METHOD_NOT_UNIQUE: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "UNBALANCED_METHOD: $signature" }
    '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' +
        $text.Substring($start, $end - $start)
}
$native = 'using System; using System.Collections.Generic; using UnityEngine; using Object = UnityEngine.Object;'
$native += 'public partial class GunInventory {' + (Method 'GunInventory.cs' 'public Gun AddGunToInventory(') +
    (Method 'GunInventory.cs' 'public Gun CreateGunForAdd(') + '}'
$native += 'public partial class PlayerController {' + (Method 'PlayerController.cs' 'public void GetEquippedWith(') +
    (Method 'PlayerController.cs' 'public void ChangeToRandomGun()') + '}'
if ($Case -eq 'ActiveDropPending') {
    $native += 'public partial class PlayerController {' + (Method 'PlayerController.cs' 'public DebrisObject DropActiveItem(') +
        (Method 'PlayerController.cs' 'public void UpdateInventoryMaxItems()') + '}'
    $native += 'public partial class PlayerItem {' + (Method 'PlayerItem.cs' 'public DebrisObject Drop(') + '}'
}
$native += 'public partial class Gun {' + (Method 'Gun.cs' 'public override void Pickup(PlayerController player)') +
    (Method 'Gun.cs' 'public void CopyStateFrom(Gun other)') + '}'
$native += 'public partial class GungeonMapItem {' + (Method 'GungeonMapItem.cs' 'public override void Pickup(PlayerController player)') + '}'
$native += 'public partial class ItemBlueprintItem {' + (Method 'ItemBlueprintItem.cs' 'public override void Pickup(PlayerController player)') + '}'
$gunTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $decompiled 'Gun.cs')))
$native += 'public partial class Gun {'
foreach ($property in @('AdjustedMaxAmmo', 'ClipShotsRemaining')) { $native += (Member $gunTree $property).ToFullString() }
$clipCapacity = Member $gunTree 'ClipCapacity'
$native += 'public int ClipCapacity { get { return ' + $clipCapacity.ExpressionBody.Expression.ToFullString() + '; }}'
$initialize = Member $gunTree 'Initialize'
$moduleData = @($initialize.Body.Statements | Where-Object { $_.ToString() -ceq 'm_moduleData = new Dictionary<ProjectileModule, ModuleShootData>();' })
$volley = @($initialize.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'Volley != null' })
if ($moduleData.Count -ne 1 -or $volley.Count -ne 1) { throw 'NATIVE_GUN_INITIALIZE_SLICE_NOT_UNIQUE' }
$native += 'public void Initialize(GameActor owner) { m_owner = owner;' + $moduleData[0].ToFullString() + $volley[0].ToFullString() + '}}'
$native += 'public partial class ProjectileModule {' + (Method 'ProjectileModule.cs' 'public int GetModNumberOfShotsInClip(GameActor owner)') + '}'
$native += 'public partial class HealthHaver {' + (Method 'HealthHaver.cs' 'public void SetHealthMaximum(') + '}'
$statsTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $decompiled 'PlayerStats.cs')))
$statsMethod = Member $statsTree 'RecalculateStatsInternal'
$statsStatements = @($statsMethod.Body.Statements)
$ownerless = @($statsStatements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Condition.ToString() -ceq 'n < owner.ownerlessStatModifiers.Count' })
$passives = @($statsStatements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Condition.ToString() -ceq 'num2 < owner.passiveItems.Count' })
$actives = @($statsStatements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Condition.ToString() -ceq 'num9 < owner.activeItems.Count' })
$statValues = @($statsStatements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Condition.ToString() -ceq 'num13 < StatValues.Count' })
$maximum = @($statsStatements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'owner.healthHaver.GetMaxHealth() != StatValues[3] + num14' })
$statClear = @($statsStatements | Where-Object { $_.ToString() -ceq 'StatValues.Clear();' })
$healthAmount = @($statsStatements | Where-Object { $_.ToString() -ceq 'float num = 0f;' })
foreach ($nodes in @($ownerless, $passives, $actives, $statValues, $maximum, $statClear, $healthAmount)) {
    if ($nodes.Count -ne 1) { throw 'NATIVE_HEALTH_SLICE_NOT_UNIQUE' }
}
$statsSource = $statsTree.GetText([Threading.CancellationToken]::None).ToString()
$healthBody = $statsSource.Substring($statClear[0].SpanStart, $healthAmount[0].Span.End - $statClear[0].SpanStart)
$healthBody += $ownerless[0].ToFullString() + $passives[0].ToFullString() + $actives[0].ToFullString()
$healthBody += $statsSource.Substring($statValues[0].SpanStart, $maximum[0].Span.End - $statValues[0].SpanStart)
if ($Case -eq 'ActiveDropPending') {
    $capacityUpdate = @($statsStatements | Where-Object { $_.ToString() -ceq 'owner.UpdateInventoryMaxItems();' })
    if ($capacityUpdate.Count -ne 1) { throw 'NATIVE_CAPACITY_CALL_NOT_UNIQUE' }
    $healthBody += $capacityUpdate[0].ToFullString()
}
$native += 'public partial class PlayerStats {' + (Member $statsTree 'ApplyStatModifier').ToFullString() +
    'public void RecalculateHealthStats(PlayerController owner) {' + $healthBody + '}}'
$nativePath = Join-Path $out 'native.cs'
$selectedRevision = if ($LegacyAcquiredState) { $legacyRevision } else { $SourceRevision }
$source = Read-Product 'EtgMultiplayerPickupAcquisition.cs' $selectedRevision
$stateTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerPickupState.cs' $selectedRevision))
$stateMembers = @('PickupState', 'PassivePickedThisRun', 'ActivePickedThisRun', 'applyingPickupState', 'ReconstructMergedVolley', 'ApplyPickupState')
if ($Case -eq 'ActiveDropPending') {
    $stateMembers += @('MaxPickupStateBytes', 'EquipmentKind', 'CapturePickupState', 'CapturePickupStateCore', 'EncodePickupState')
    if ($stateTree.ToString().Contains('private static byte[] EncodePickupStateCore(')) {
        $stateMembers += @('PickupStateMinimum', 'PickupStateEncodedSize', 'TryMetronomeLayout', 'TryMetronomeGun', 'EncodePickupStateCore')
    }
}
$stateProjection = 'using System; using System.Collections.Generic; using System.Reflection; using System.IO; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
foreach ($name in $stateMembers) { $stateProjection += (Member $stateTree $name).ToFullString() }
$recoveryTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerRecoveryState.cs' $SourceRevision))
$recoveryMembers = @('RecoveryEquipment', 'RequireRecovery', 'CreateRecoveryItem', 'RecoveryItemMounted', 'MountRecoveryItem', 'MountRecoveryGun')
foreach ($name in $recoveryMembers) { $stateProjection += (Member $recoveryTree $name).ToFullString() }
$dropMembers = @()
$persistenceMembers = @()
if ($Case -eq 'ActiveDropPending') {
    $dropMembers = @('LocalDrop', 'PendingDrop', 'pendingLocalDrops', 'EquipmentDropAllowedPrefix',
        'EquipmentDroppedPostfix', 'ObserveLocalDrop', 'GroundedLocalDrop', 'SendPendingDrop', 'BuildPickupMessage',
        'MsgPickupDrop', 'PickupHeaderSize')
    $dropTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerPickups.cs' $SourceRevision))
    if ($dropTree.ToString().Contains('private bool CanAdmitLocalPickupDrop()')) {
        $dropMembers += @('CanAdmitLocalPickupDrop', 'PickupDropJournalCapacity', 'DropReceiptWindowSize')
    }
    foreach ($name in $dropMembers) { $stateProjection += (Member $dropTree $name).ToFullString() }
    if ($dropTree.ToString().Contains('HeartStorageDropOrigin')) {
        $heartTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerHeartStorageDrops.cs' $SourceRevision))
        foreach ($name in @('HeartStorageDropOrigin', 'HeartStorageDropSource', 'heartStorageDropSources', 'IsHeartStorageDrop')) {
            $stateProjection += (Member $heartTree $name).ToFullString()
        }
        $hasHeartDropSources = $true
    }
    $persistTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'EtgMultiplayerReconnect.cs' $SourceRevision))
    $persistenceMembers = @('PersistClientRecovery')
    if ($persistTree.ToString().Contains('private ClientRecoverySaveResult SaveClientRecovery(')) {
        $persistenceMembers += @('ClientRecoverySaveResult', 'SaveClientRecovery')
    }
    foreach ($name in $persistenceMembers) { $stateProjection += (Member $persistTree $name).ToFullString() }
}
$stateProjection += '}}'
$statePath = Join-Path $out 'state.cs'
$fixture = Join-Path $PSScriptRoot 'PickupAcquisitionTests.cs'
$generated = [Collections.Generic.List[string]]::new()
$generated.Add($nativePath)
$generated.Add($statePath)
function Run-Case([string]$name, [string]$text) {
    $cs = Join-Path $out "$name.cs"
    $generated.Add($cs)
    $text | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $generated.Add($exe)
    [string[]]$caseArguments = @()
    if ($Case -eq 'ActiveDropPending') {
        $caseArguments += '-define:ACTIVE_DROP_PENDING'
        if ($persistenceMembers -contains 'SaveClientRecovery') { $caseArguments += '-define:ASYNC_PICKUP_RECOVERY_FIXTURE' }
        if ($hasHeartDropSources) { $caseArguments += '-define:HEART_DROP_FIXTURE' }
    }
    elseif (-not $LegacyAcquiredState) { $caseArguments += '-define:PICKUP_ATTEMPT_BOUNDARY' }
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- @caseArguments `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs $fixture $nativePath $statePath (Join-Path $PSScriptRoot 'PickupFixtureWireMap.cs') 2>&1 | Out-String
    $compileExit = $LASTEXITCODE
    if ($name -eq 'baseline') { $report.compileExit = $compileExit }
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($compileExit -ne 0) { throw "ACQUISITION_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    if ($name -eq 'baseline') { $report.runExit = $code }
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; compileExit=$compileExit; exitCode=$code; log=$log}
}
$mutations = @(
    @{name='no-gun-receipt'; before='RecordPickupGun(inventory, input, result, false);'; after='GC.KeepAlive(result);'},
    @{name='no-insert-receipt'; before='if (ReferenceEquals(list, inventory.AllGuns)) RecordPickupGun(inventory, input, gun, true);'; after='GC.KeepAlive(list);'},
    @{name='no-active-consumption'; before='if (exact) RecordPickupActive(player, input, false);'; after='GC.KeepAlive(exact);'},
    @{name='no-random-scope'; before='!attempt.allowRandom || '; after=''},
    @{name='no-generation'; before='attempt.generation == pickupAcquisitionGeneration'; after='true'},
    @{name='no-epoch'; before='attempt.epoch == sessionEpoch'; after='true'},
    @{name='no-final-ownership'; before='!PickupAcquisitionOwned(attempt)'; after='false'; occurrences=2},
    @{name='replay-native'; before='if (!attempt.attempted)'; after='if (!attempt.completed)'},
    @{name='overwrite-duplicate'; before='if (attempt.inserted && !attempt.random)'; after='if (!attempt.random && attempt.acquired != null)'},
    @{name='early-attempt'; before='staged = UnityEngine.Object.Instantiate'; after='attempt.attempted = true; staged = UnityEngine.Object.Instantiate';
        expectedFailure='FAIL pre-call state failure retries the same grant'},
    @{name='no-one-shot-receipt'; before='if (exact && attempt != null && ReferenceEquals(attempt.source, input)';
        after='if (exact && attempt != null && !ReferenceEquals(attempt.source, input)';
        expectedFailure='FAIL native map is consumed and granted without inventory insertion'}
)
$selectedMutations = @($Mutation | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Select-Object -Unique)
if ($selectedMutations.Count -and ($SkipMutations -or $LegacyAcquiredState)) { throw 'MUTATION_FILTER_CONFLICT' }
if (@($selectedMutations | Where-Object { $_ -notin $mutations.name }).Count) { throw 'UNKNOWN_ACQUISITION_MUTATION' }
$runMutations = if ($Case -eq 'ActiveDropPending' -or $LegacyAcquiredState -or $SkipMutations) { @() } elseif ($selectedMutations.Count) {
    @($mutations | Where-Object { $_.name -in $selectedMutations })
} else { $mutations }
Write-Output "PICKUP_ACQUISITION_OUTPUT=$out"
[void](New-Item -ItemType Directory -Path $out)
$outputOwner = (Get-Acl -LiteralPath $out).Owner
$report = [ordered]@{status='INCOMPLETE'; checks=$null; failures=$null; mutations=@(); source=$sourceDirectory; sourceRevision=$selectedRevision; game=$game; output=$out;
    case=$Case; productDropMembers=$dropMembers; productPersistenceMethod=$(if ($Case -eq 'ActiveDropPending') { 'PersistClientRecovery' } else { $null });
    productPersistenceMembers=$persistenceMembers;
    legacyAcquiredState=$LegacyAcquiredState.IsPresent; skipMutations=$SkipMutations.IsPresent; selectedMutations=$selectedMutations; negativeControlDetected=$false;
    realHarmony=$false; extractedNativeMethods=$(if ($Case -eq 'ActiveDropPending') { 14 } else { 11 }); nativeHealthSlice=$true; nativeGunInitializeSlice=$true;
    productStateMembers=$stateMembers; productRecoveryMembers=$recoveryMembers;
    journalBoundary=$(if ($Case -eq 'ActiveDropPending') { 'Real persistence entry and admission; fixture inventory/escrow capture, binary codec and in-memory writer completion, no disk receipt' } else { $null });
    nativeUnityExecution=$false; durableReceipt=$false; npcAuthorization=$false; failedChecks=@(); failedNames=@();
    compileExit=$null; runExit=$null; actualChecks=0; checkNames=@(); boundedLoop=@();
    failure=$null; cleanup='NOT_RUN'}
try {
    $native | Set-Content -LiteralPath $nativePath -Encoding utf8
    $stateProjection | Set-Content -LiteralPath $statePath -Encoding utf8
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out }
    $baseline = Run-Case 'baseline' $source
    Write-Host $baseline.log
    $checkLines = @($baseline.log -split '\r?\n' | Where-Object { $_ -match '^(PASS|FAIL) ' })
    $report.actualChecks = $checkLines.Count
    $report.checkNames = @($checkLines | ForEach-Object { $_ -replace '^(PASS|FAIL) ', '' })
    $report.failedChecks = @($checkLines | Where-Object { $_ -match '^FAIL ' })
    $report.failedNames = @($report.failedChecks | ForEach-Object { $_ -replace '^FAIL ', '' })
    $report.boundedLoop = @($baseline.log -split '\r?\n' | Where-Object { $_ -match '^BOUNDED_ACTIVE_LOOP' })
    $summary = [regex]::Match($baseline.log, '(?m)^PICKUP-ACQUISITION checks=(\d+) failures=(\d+)\r?$')
    if (-not $summary.Success -or $baseline.log -match 'UNHANDLED') { throw 'ACQUISITION_SUMMARY_OR_EXCEPTION' }
    $count = [int]$summary.Groups[1].Value
    $report.checks = $count
    $report.failures = [int]$summary.Groups[2].Value
    if ($Case -eq 'All' -and $count -ne $(if ($LegacyAcquiredState) { 90 } else { 106 })) { throw 'ACQUISITION_INCOMPLETE_CHECKS' }
    if ($Case -eq 'ActiveDropPending' -and $count -ne 15) { throw 'ACTIVE_PENDING_INCOMPLETE_CHECKS' }
    if ($report.actualChecks -ne $count -or @($report.checkNames | Select-Object -Unique).Count -ne $count) {
        throw 'ACQUISITION_CHECK_NAMES_INCONSISTENT'
    }
    if ($report.failures -ne $report.failedChecks.Count -or $baseline.exitCode -notin @(0, 1) -or
        ($baseline.exitCode -eq 0) -ne ($report.failures -eq 0)) { throw 'ACQUISITION_RESULT_INCONSISTENT' }
    $report.realHarmony = $true
    if ($Case -eq 'ActiveDropPending') {
        $report.status = if ($baseline.exitCode -eq 0) { 'PASS' } else { 'FAILED' }
        if ($baseline.exitCode -ne 0) {
            $required = @('FAIL active pending second acquisition defers before native',
                'FAIL active pending capacity stays bounded without blocked loop',
                'FAIL active pending null pickup defers before instantiate on same receipt')
            $report.negativeControlDetected = @($required | Where-Object { $_ -notin $report.failedChecks }).Count -eq 0 -and
                $baseline.log -match '(?m)^BOUNDED_ACTIVE_LOOP beforeOverflow=100 overflowRejected=3 count=3 capacity=2 inventoryStable=True\r?$' -and
                $baseline.log -match '(?m)^BOUNDED_ACTIVE_LOOP_STOP caughtByProduct=1\r?$'
            if (-not $report.negativeControlDetected) { throw 'ACTIVE_OLD_CONTROL_NOT_BEHAVIORAL' }
        }
    } elseif ($LegacyAcquiredState) {
        $required = @('FAIL acquired new gun preserves native ammo capacity result',
            'FAIL acquired new gun preserves native clip capacity result',
            'FAIL acquired passive second health item does not heal the first item twice',
            'FAIL acquired active second health item does not heal the first item twice')
        $report.negativeControlDetected = @($required | Where-Object { $_ -notin $report.failedChecks }).Count -eq 0
        if (-not $report.negativeControlDetected) { throw 'LEGACY_ACQUIRED_CONTROL_NOT_BEHAVIORAL' }
        $report.status = 'FAILED'
    } elseif ($baseline.exitCode -ne 0) { throw "ACQUISITION_BASELINE_FAILED: $out" }
    foreach ($mutationSpec in $runMutations) {
        $occurrences = if ($mutationSpec.ContainsKey('occurrences')) { $mutationSpec.occurrences } else { 1 }
        if (($source.Split([string[]]@($mutationSpec.before), [StringSplitOptions]::None).Length - 1) -ne $occurrences) {
            throw "ACQUISITION_MUTATION_NOT_UNIQUE: $($mutationSpec.name)"
        }
        $result = Run-Case $mutationSpec.name $source.Replace($mutationSpec.before, $mutationSpec.after)
        if ($result.exitCode -ne 1 -or $result.log -notmatch "PICKUP-ACQUISITION checks=$count failures=[1-9]\d*" -or $result.log -match 'UNHANDLED') {
            throw "ACQUISITION_MUTATION_NOT_BEHAVIORAL: $($mutationSpec.name) $out"
        }
        if ($mutationSpec.expectedFailure -and ($result.log -split '\r?\n') -cnotcontains $mutationSpec.expectedFailure) {
            throw "ACQUISITION_MUTATION_MISSED_TARGET: $($mutationSpec.name) $out"
        }
        $report.mutations += [pscustomobject]@{name=$mutationSpec.name; rejected=$true; compileExit=$result.compileExit; runExit=$result.exitCode; exitCode=$result.exitCode}
    }
    if ($Case -eq 'All' -and -not $LegacyAcquiredState) { $report.status = 'PASS' }
} catch { $report.status = 'FAILED'; $report.failure = $_.Exception.Message; throw }
finally {
    try {
        if ((Get-Acl -LiteralPath $out).Owner -ne $outputOwner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $out
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in (@($generated.ToArray()) + @($dependencies | ForEach-Object { Join-Path $out $_ }))) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    }
}
Write-Host "PICKUP-ACQUISITION $($report.status) $count checks $($report.mutations.Count) mutants $out"
if ($report.status -ne 'PASS') { exit 1 }
