#requires -Version 7.0
param(
    [string]$ProductRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$ResultPath,
    [ValidateSet('All', 'Generation', 'Team', 'RewardPassives')][string]$Suite = 'All',
    [switch]$CandidateOnly
)
$ErrorActionPreference = 'Stop'
$ProductRoot = (Resolve-Path -LiteralPath $ProductRoot).Path
$GameDirectory = (Resolve-Path -LiteralPath $GameDirectory).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$run = Join-Path $tempRoot ('etgm-clover974-offline-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
$scratchOwner = (Get-Acl -LiteralPath $run).GetOwner([Security.Principal.SecurityIdentifier]).Value
Write-Output "CLOVER974_OUTPUT=$run"
$core = Join-Path $GameDirectory 'BepInEx\core'
$native = Join-Path $GameDirectory 'EtG_Data\Managed\Assembly-CSharp.dll'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$results = [Collections.Generic.List[object]]::new()
$summary = [ordered]@{
    issues = $(if ($Suite -eq 'RewardPassives') { @(533, 524) } else { @(974, 976) })
    suite = $Suite
    candidateOnly = [bool]$CandidateOnly
    productRoot = $ProductRoot
    productCommit = (& git -C $ProductRoot rev-parse HEAD)
    productSourceStatus = @(& git -C $ProductRoot status --short -- src)
    runtime = 'CLR extracted product methods + real Harmony; extracted native generation prefix; read-only native IL'
    extraction = 'Full Clover product file; real generation/readiness methods; actual world dispatch guards and Clover branch, packet switch section, Update call, reset statements and checkpoint field declarations. Native flag methods, three item lifecycles, PassiveItem.OnDestroy and PlayerController.RemovePassiveItemAt/RemoveAllPassiveItems; database lookup/generation prefix. All-player query renamed behind call-count wrapper; one generation named-argument label removed for C#5.'
    boundary = 'No Unity/game/Wwise execution; base Pickup/Drop, CallerDrop inventory removal, attachments/damage endpoints, asset list, readiness provider, roles, native placement and SendWorldPacket are adapters; Destroy is synchronous; complete recovery/checkpoint/envelope admission not executed; world dispatch/reset are selected product statements; no Room/AI consumer execution; no WINDOW pairing'
    runs = $results
    cleanup = 'pending'
}
function Read-Method([string]$Text, [string]$Name) {
    $pattern = '(?m)^([ \t]*)(?:public|private|internal|protected) (?:static )?[^\r\n{]+\b' + [regex]::Escape($Name) + '\([^\r\n]*\)'
    $matches = [regex]::Matches($Text, $pattern)
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $Name ($($matches.Count))" }
    $match = $matches[0]
    $closing = [regex]::Match($Text.Substring($match.Index + $match.Length), '(?m)^' + [regex]::Escape($match.Groups[1].Value) + '\}')
    $opening = $Text.IndexOf('{', $match.Index)
    $lineEnd = $Text.IndexOf("`n", $opening)
    $inlineClose = $Text.IndexOf('}', $opening)
    if ($inlineClose -lt $lineEnd) { return $Text.Substring($match.Index, $inlineClose - $match.Index + 1) }
    if (-not $closing.Success) { throw "Method end missing: $Name" }
    return $Text.Substring($match.Index, $match.Length + $closing.Index + $closing.Length)
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    function Parse-Product([string]$RelativePath) {
        $text = [IO.File]::ReadAllText((Join-Path $ProductRoot $RelativePath))
        return [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    }
    function Find-Method($Tree, [string]$Name) {
        $nodes = @($Tree.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -eq $Name })
        if ($nodes.Count -ne 1) { throw "Method extraction mismatch: $Name ($($nodes.Count))" }
        return $nodes[0]
    }
    function Find-Field($Tree, [string]$Name) {
        $nodes = @($Tree.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'FieldDeclarationSyntax' -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -eq $Name }).Count -gt 0 })
        if ($nodes.Count -ne 1) { throw "Field extraction mismatch: $Name ($($nodes.Count))" }
        return $nodes[0].ToString()
    }
    $authority = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerGenerationAuthority.cs'))
    $barrier = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerLayoutBarrier.cs'))
    $environment = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerEnvironment.cs'))
    $carry = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerChestCarrySource.cs'))
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using System.Text; using HarmonyLib; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('ClientHasGenAuthorityForCurrentFloor', 'GenAuthorityTryOverride',
        'GenAuthOverrideClover', 'GenAuthRecordClover', 'FreezeGenerationAssemblyReads',
        'CaptureHostGenAuthoritySnapshot', 'ClearGenAuthority', 'ComputeGenAuthSha256',
        'EncodeGenAuthoritySnapshot', 'DecodeGenAuthoritySnapshot', 'InstallGenerationAuthorityHooks',
        'PatchGenAuth', 'GenAuthOverrideFlag', 'GenAuthorityKeyFlag')) {
        $pieces.Add((Read-Method $authority $name))
    }
    foreach ($name in @('OpenGenerationDiag', 'GenDiagRecord')) { $pieces.Add((Read-Method $barrier $name)) }
    foreach ($name in @('EnvironmentId', 'FrozenEnvironmentIdOf', 'FreezeEnvironmentId', 'ComputeEnvironmentId')) {
        $pieces.Add((Read-Method $environment $name))
    }
    $pieces.Add((Read-Method $carry 'FindChestCarrySource'))
    $pieces.Add((Read-Method ([IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerVitals.cs'))) 'LocalVitalsReady'))
    $modTree = Parse-Product 'src/EtgMultiplayerMod.cs'
    $worldTree = Parse-Product 'src/EtgMultiplayerWorld.cs'
    foreach ($field in @('Magic', 'MaxPeers')) { $pieces.Add((Find-Field $modTree $field)) }
    $pieces.Add((Find-Field (Parse-Product 'src/EtgMultiplayerSession.cs') 'PeerTimeout'))
    $pieces.Add((Find-Field (Parse-Product 'src/EtgMultiplayerIdentity.cs') 'ProtocolRevision'))
    $pieces.Add((Find-Field (Parse-Product 'src/EtgMultiplayerEnemyViews.cs') 'MsgPlayerViewport'))
    $pieces.Add((Find-Field $worldTree 'MsgEnemyRequest'))
    $peerNode = @($modTree.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -eq 'Peer' })[0]
    $pieces.Add('private sealed class Peer {')
    foreach ($field in @('handle', 'assignedSlot', 'originBinding', 'hasClover', 'hasChestFriendship', 'hasBankBag', 'cloverSequence', 'lastRx', 'recoveryRequired', 'transportRecoveryPending')) {
        $pieces.Add((Find-Field $peerNode $field))
    }
    $pieces.Add('}')
    $continuationTree = Parse-Product 'src/EtgMultiplayerHostContinuation.cs'
    foreach ($field in @('hostContinuationPending', 'continuingHostCheckpoint')) {
        $pieces.Add((Find-Field $continuationTree $field))
    }
    foreach ($projection in @(
        @{ File = 'HostCheckpointState'; Class = 'HostCheckpoint'; Fields = @('players') },
        @{ File = 'HostCheckpointState'; Class = 'CheckpointPlayer'; Fields = @('slot', 'inventory') },
        @{ File = 'RecoveryState'; Class = 'RecoveryInventory'; Fields = @('guns', 'passives', 'actives') },
        @{ File = 'RecoveryState'; Class = 'RecoveryEquipment'; Fields = @('state') },
        @{ File = 'PickupState'; Class = 'PickupState'; Fields = @('pickupId') }
    )) {
        $tree = Parse-Product ('src/EtgMultiplayer' + $projection.File + '.cs')
        $class = @($tree.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -eq $projection.Class })
        if ($class.Count -ne 1) { throw "Checkpoint class extraction mismatch: $($projection.Class)" }
        $pieces.Add('private sealed class ' + $projection.Class + ' {')
        foreach ($field in $projection.Fields) { $pieces.Add((Find-Field $class[0] $field)) }
        $pieces.Add('}')
    }
    $complete = Find-Method $modTree 'IsCompletePacket'
    $cloverCase = @($complete.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'SwitchSectionSyntax' -and @($_.Labels | Where-Object { $_.ToString() -eq 'case MsgCloverReport:' }).Count -eq 1 })
    if ($cloverCase.Count -ne 1) { throw 'Clover packet validator extraction mismatch.' }
    $pieces.Add('private static bool IsCompletePacket(byte[] data) { ' + $complete.Body.Statements[0].ToString() + ' switch (data[4]) { ' + $cloverCase[0].ToString() + ' default: return false; } }')
    $worldPayload = Find-Method $worldTree 'IsWorldPayload'
    $predicate = @($worldPayload.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'BinaryExpressionSyntax' -and $_.ToString() -eq 'type == MsgCloverReport' })
    $pieces.Add('private static bool IsWorldPayload(byte type) { return ' + $(if ($predicate.Count -eq 1) { $predicate[0].ToString() } else { 'false' }) + '; }')
    $dispatch = Find-Method $worldTree 'HandleClientWorldPacket'
    $guards = @($dispatch.Body.Statements | Where-Object { $_.GetType().Name -eq 'IfStatementSyntax' -and ($_.Condition.ToString().Contains('connection.recoveryRequired') -or $_.Condition.ToString().Contains('recoveryReadiness.AllowGameplayRequest()')) })
    if ($guards.Count -ne 2) { throw 'Clover dispatch recovery guard extraction mismatch.' }
    $consumer = @($dispatch.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'IfStatementSyntax' -and $_.Condition.ToString().StartsWith('packet[4] == MsgCloverReport') })
    if ($consumer.Count -ne 1) { throw 'Clover dispatch consumer extraction mismatch.' }
    $consumerText = $consumer[0].WithElse($null).ToString()
    $pieces.Add('private void HandleClientWorldPacket(byte[] packet, PeerHandle source) { Peer connection; ' +
        $dispatch.Body.Statements[1].ToString() + "`n" + $dispatch.Body.Statements[2].ToString() + "`n" +
        (($guards | ForEach-Object ToString) -join "`n") + "`n" + $consumerText + ' }')
    $release = Find-Method (Parse-Product 'src/EtgMultiplayerIdentity.cs') 'ReleasePeerOrigin'
    $releaseParts = @($release.Body.Statements | Where-Object { $_.ToString() -match '^(if \(peer == null|originBindings\.Release|peer\.originBinding =|peer\.hasClover =|peer\.cloverSequence =)' })
    $pieces.Add('private void ReleasePeerOrigin(Peer peer) { ' + (($releaseParts | ForEach-Object ToString) -join "`n") + ' }')
    $reset = Find-Method (Parse-Product 'src/EtgMultiplayerCombat.cs') 'ResetCombatSession'
    $resetParts = @($reset.Body.Statements | Where-Object { $_.ToString() -match '(?i)clover' })
    $pieces.Add('private void ResetCombatSession() { ' + (($resetParts | ForEach-Object ToString) -join "`n") + ' }')
    $tickCalls = @($modTree.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'ExpressionStatementSyntax' -and $_.ToString() -eq 'TickClover(dt);' })
    $pieces.Add('private void TickCloverThroughUpdate(float dt) { ' + (($tickCalls | ForEach-Object ToString) -join "`n") + ' }')
    $pieces.Add('}}')
    $productText = $pieces -join "`r`n"
    $product = Join-Path $run 'ActualCloverMethods.cs'
    [IO.File]::WriteAllText($product, $productText)
    $nativeSource = [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/RewardManager.cs'))
    $generation = Read-Method $nativeSource 'GenerationSpawnRewardChestAt'
    $cut = $generation.IndexOf('Chest component = gameObject.GetComponent<Chest>();', [StringComparison]::Ordinal)
    if ($cut -lt 0) { throw 'Native generation extraction endpoint missing.' }
    $nativeMethods = Join-Path $run 'ActualNativeGenerationPrefix.cs'
    $generationPrefix = $generation.Substring(0, $cut).Replace('isGenerationForMagnificence: true, forceDChanceZero', 'true, forceDChanceZero')
    [IO.File]::WriteAllText($nativeMethods, 'using System; using UnityEngine; using Dungeonator; public partial class RewardManager {' +
        $generationPrefix + 'return gameObject.GetComponent<Chest>(); }}')
    $passiveSource = [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/PassiveItem.cs'))
    $nativeFlags = Join-Path $run 'ActualNativeCloverFlags.cs'
    $nativeFlagText = 'using System; public partial class PassiveItem {' +
        (Read-Method $passiveSource 'IsFlagSetAtAll').Replace('IsFlagSetAtAll(', 'NativeIsFlagSetAtAll(') +
        (Read-Method $passiveSource 'IsFlagSetForCharacter') + '}'
    [IO.File]::WriteAllText($nativeFlags, $nativeFlagText)
    $nativeItem = Join-Path $run 'ActualNativeCloverItem.cs'
    [IO.File]::WriteAllText($nativeItem, [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/SevenLeafCloverItem.cs')))
    $nativeLifecycle = Join-Path $run 'ActualNativeRewardPassiveLifecycle.cs'
    $lifecycleText = 'using System; using System.Collections.Generic; using UnityEngine; public partial class PassiveItem {' +
        (Read-Method $passiveSource 'OnDestroy') + '}'
    foreach ($itemName in @('AmazingChestAheadItem', 'BankBagItem')) {
        $itemSource = [IO.File]::ReadAllText((Join-Path $GameDirectory ('multiplayer_mod/decompiled/' + $itemName + '.cs')))
        $lifecycleText += 'public partial class ' + $itemName + ' : PassiveItem {'
        foreach ($method in @('Pickup', 'Drop', 'OnDestroy')) { $lifecycleText += (Read-Method $itemSource $method) + "`n" }
        $lifecycleText += '}'
    }
    $playerSource = [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/PlayerController.cs'))
    $lifecycleText += 'public partial class PlayerController {' + (Read-Method $playerSource 'RemovePassiveItemAt') +
        (Read-Method $playerSource 'RemoveAllPassiveItems') + '}'
    [IO.File]::WriteAllText($nativeLifecycle, $lifecycleText)
    $nativeDatabase = Join-Path $run 'ActualNativePickupDatabase.cs'
    $databaseSource = [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/PickupObjectDatabase.cs'))
    $objectDatabaseSource = [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/ObjectDatabase.cs'))
    [IO.File]::WriteAllText($nativeDatabase, 'public partial class PickupObjectDatabase {' + (Read-Method $databaseSource 'GetById') +
        '} public partial class ObjectDatabase<T> where T : class {' + (Read-Method $objectDatabaseSource 'InternalGetById') + '}')
    $clover = Join-Path $run 'ActualTeamClover.cs'
    $cloverText = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerClover.cs'))
    [IO.File]::WriteAllText($clover, $cloverText)
    $contracts = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs',
        'EtgMultiplayerNpcOxSourceWire.cs', 'EtgMultiplayerNpcTutorialWire.cs', 'EtgMultiplayerBigShotgunWire.cs') | ForEach-Object {
        $copy = Join-Path $run $_
        [IO.File]::WriteAllText($copy, [IO.File]::ReadAllText((Join-Path $ProductRoot ('src/' + $_))))
        $copy
    }
    $references = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll') |
        ForEach-Object { '/r:' + (Join-Path $core $_) }
    $variants = @()
    if ($Suite -in @('All', 'Generation')) { $variants += @('candidate', 'disabled-override', 'diagnostic-cap') }
    if ($Suite -in @('All', 'Team')) { $variants += @('team-candidate', 'team-legacy-or', 'team-no-consumer', 'team-live-generation', 'team-no-reset', 'team-legacy-checkpoint') }
    if ($Suite -eq 'RewardPassives') { $variants = @('reward-candidate', 'reward-legacy-bag-producer') }
    if ($CandidateOnly) { $variants = @($variants | Where-Object { $_ -in @('candidate', 'team-candidate', 'reward-candidate') }) }
    foreach ($variant in $variants) {
        $input = $product
        $cloverInput = $clover
        if ($variant -eq 'reward-legacy-bag-producer') {
            $legacyCommit = '7f278d3d4d386f1352c383383960c74cf2783aaf'
            $legacyClover = (& git -C $ProductRoot show ($legacyCommit + ':src/EtgMultiplayerClover.cs')) -join "`n"
            if ($LASTEXITCODE -ne 0) { throw 'Legacy bag producer source unavailable.' }
            $changed = $cloverText.Replace((Read-Method $cloverText 'PublishCloverReport'), (Read-Method $legacyClover 'PublishCloverReport'))
            if ($changed -ceq $cloverText) { throw 'Legacy bag producer did not replace the candidate producer.' }
            $cloverInput = Join-Path $run 'LegacyBagProducer.cs'
            [IO.File]::WriteAllText($cloverInput, $changed)
        }
        if ($variant -eq 'diagnostic-cap') {
            $assignment = 'genDiagSeen["P:SevenLeafClover"] = __result ? "1" : "0";'
            if (-not $productText.Contains($assignment)) { throw 'Diagnostic-cap negative control mutation target missing.' }
            $uncappedInsert = "                genDiagSeen[key] = value;`r`n                if (genDiagOrder.Count < GenDiagMaxDistinct)`r`n                    genDiagOrder.Add(item);"
            $uncappedInsertLf = $uncappedInsert.Replace("`r`n", "`n")
            $cappedInsert = "                if (genDiagOrder.Count >= GenDiagMaxDistinct) return;`r`n                genDiagSeen[key] = value;`r`n                genDiagOrder.Add(item);"
            $mutated = $productText.Replace($assignment, 'GenDiagRecord("P:SevenLeafClover", __result ? "1" : "0");')
            if ($mutated.Contains($uncappedInsert)) { $mutated = $mutated.Replace($uncappedInsert, $cappedInsert) }
            elseif ($mutated.Contains($uncappedInsertLf)) { $mutated = $mutated.Replace($uncappedInsertLf, $cappedInsert) }
            else { throw 'Diagnostic-cap GenDiagRecord mutation target missing.' }
            $input = Join-Path $run 'CappedCloverMethods.cs'
            [IO.File]::WriteAllText($input, $mutated)
        }
        if ($variant -like 'team-*' -and $variant -ne 'team-candidate') {
            $changed = $productText
            if ($variant -eq 'team-legacy-or') {
                $currentRecord = Read-Method $authority 'GenAuthRecordClover'
                $legacyAuthority = (& git -C $ProductRoot show '62b4da9e:src/EtgMultiplayerGenerationAuthority.cs') -join "`n"
                if ($LASTEXITCODE -ne 0) { throw 'Legacy Clover source unavailable.' }
                $changed = $changed.Replace($currentRecord, (Read-Method $legacyAuthority 'GenAuthRecordClover'))
            }
            if ($variant -eq 'team-no-consumer') { $changed = $changed.Replace('HandleCloverReport(packet, connection);', ';') }
            if ($variant -eq 'team-live-generation') {
                $target = 'plugin.generationAssemblyOpen ? plugin.generationRemoteClover : plugin.RemoteTeamHasClover()'
                if (-not $changed.Contains($target)) { throw 'Frozen Clover OR mutation target missing.' }
                $changed = $changed.Replace($target, 'plugin.RemoteTeamHasClover()')
            }
            if ($variant -eq 'team-no-reset') {
                $changed = [regex]::Replace($changed, 'peer\.hasClover\s*=(?:\s*peer\.\w+\s*=)*\s*false;', '')
                $changed = $changed.Replace('peer.cloverSequence = 0;', '')
            }
            if ($variant -eq 'team-legacy-checkpoint') {
                $legacyBarrier = (& git -C $ProductRoot show 'e485ea24:src/EtgMultiplayerLayoutBarrier.cs') -join "`n"
                if ($LASTEXITCODE -ne 0) { throw 'Pre-checkpoint Clover generation source unavailable.' }
                $changed = $changed.Replace((Read-Method $barrier 'OpenGenerationDiag'), (Read-Method $legacyBarrier 'OpenGenerationDiag'))
            }
            if ($changed -ceq $productText) { throw "Mutation did not change product logic: $variant" }
            $input = Join-Path $run ($variant + '.cs')
            [IO.File]::WriteAllText($input, $changed)
        }
        $executable = Join-Path $run ($variant + '.exe')
        $compileArgs = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/target:exe', "/out:$executable") +
            $references + $contracts + @($input, $cloverInput, $nativeMethods, $nativeFlags, $nativeItem, $nativeDatabase, $nativeLifecycle,
                (Join-Path $PSScriptRoot 'CloverGenerationTests.cs'), (Join-Path $PSScriptRoot 'TeamCloverTests.cs'),
                (Join-Path $PSScriptRoot 'RewardPassiveTests.cs'))
        $compileOutput = @(& $compiler @compileArgs)
        $compileExit = $LASTEXITCODE
        $compileOutput | Write-Output
        if ($compileExit -ne 0) { throw "$variant compilation failed ($compileExit); not a behavioral negative control." }
        $output = @(& $executable $core $native $variant)
        $executionExit = $LASTEXITCODE
        $output | Write-Output
        $totals = [regex]::Match(($output -join "`n"), '(?:CLOVER(?:974|976)|REWARD_PASSIVES) checks=(\d+) failures=(\d+)')
        if (-not $totals.Success) { throw "$variant did not finish its behavioral checks." }
        $failed = @($output | Where-Object { $_ -like 'FAIL *' })
        $results.Add([ordered]@{
            variant = $variant
            compileExit = $compileExit
            compilerWarnings = @($compileOutput | Where-Object { $_ -match ': warning ' }).Count
            executionExit = $executionExit
            checks = [int]$totals.Groups[1].Value
            failures = [int]$totals.Groups[2].Value
            failed = $failed
            evidence = @($output | Where-Object { $_ -like 'NATIVE_*' -or $_ -like 'PAIR *' -or $_ -like 'TEAM_CHAIN*' -or $_ -like 'BOUNDARY*' })
            compilerArguments = $compileArgs
            executableArguments = @($core, $native, $variant)
        })
        $isCandidate = $variant -in @('candidate', 'team-candidate', 'reward-candidate')
        if ($isCandidate -and $executionExit -ne 0) { throw 'Candidate regression failed.' }
        if (-not $isCandidate -and $executionExit -ne 1) { throw "$variant did not fail behaviorally with exit 1." }
        if ($variant -in @('candidate', 'disabled-override', 'diagnostic-cap') -and [int]$totals.Groups[1].Value -ne 42) { throw 'Original 974 check count changed.' }
        if ($variant -eq 'disabled-override' -and -not ($failed -contains 'FAIL host-true-client-false')) { throw 'Disabled override did not expose the host-owned clover defect.' }
        if ($variant -eq 'diagnostic-cap' -and -not ($failed -contains 'FAIL saturated-diagnostic-still-publishes-clover')) { throw 'Diagnostic cap negative control missed its intended failure.' }
        $targetFailure = switch ($variant) {
            'team-legacy-or' { 'team-client-native-branch-and-single-or-rng-1-seed-1' }
            'team-no-consumer' { 'team-pickup-report-consumed-by-host-or' }
            'team-live-generation' { 'team-new-report-does-not-change-open-generation-False' }
            'team-no-reset' { 'team-reconnect-release-clears-clover-and-old-origin' }
            'team-legacy-checkpoint' { 'team-checkpoint-remote-clover-first-layer-without-reports' }
            default { '' }
        }
        if ($targetFailure -and $failed -notcontains ('FAIL ' + $targetFailure)) { throw "$variant missed its targeted behavioral failure." }
        if ($variant -eq 'reward-legacy-bag-producer') {
            foreach ($expected in @('reward-bag-destroy-without-live-inventory-reports-clear', 'reward-bag-restored-last-drop-reports-clear')) {
                if ($failed -notcontains ('FAIL ' + $expected)) { throw "$variant missed $expected." }
            }
        }
    }
}
catch {
    $summary.error = $_.Exception.Message
    throw
}
finally {
    $summary.cleanup = 'Retained: cleanup verification has not completed; inspect any subsequent exception before retrying'
    [IO.File]::WriteAllText($ResultPath, ($summary | ConvertTo-Json -Depth 8).Replace("`r`n", "`n") + "`n", [Text.UTF8Encoding]::new($false))
    $absolute = (Resolve-Path -LiteralPath $run).Path
    if ($absolute -ne [IO.Path]::GetFullPath($run) -or -not $absolute.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Scratch cleanup target is outside the owned TEMP output.'
    }
    $ancestor = Get-Item -LiteralPath $absolute -Force
    while ($null -ne $ancestor) {
        if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Reparse ancestor: $($ancestor.FullName)" }
        $parent = [IO.Directory]::GetParent($ancestor.FullName)
        $ancestor = if ($null -ne $parent) { Get-Item -LiteralPath $parent.FullName -Force } else { $null }
    }
    foreach ($item in @((Get-Item -LiteralPath $absolute -Force)) + @(Get-ChildItem -LiteralPath $absolute -Force -Recurse)) {
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
            (Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $scratchOwner) {
            throw "Scratch ownership/reparse check failed: $($item.FullName)"
        }
    }
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($absolute, [StringComparison]::OrdinalIgnoreCase)) -or
        ($_.CommandLine -and $_.CommandLine.Contains($absolute))
    })
    if ($active.Count -ne 0) { throw 'Scratch is still referenced by an active process.' }
    Remove-Item -LiteralPath $absolute -Recurse -Force
    $summary.cleanup = 'Removed only this run: extracted product/native source and compiled executables; input game dependencies retained read-only; no active consumer'
    [IO.File]::WriteAllText($ResultPath, ($summary | ConvertTo-Json -Depth 8).Replace("`r`n", "`n") + "`n", [Text.UTF8Encoding]::new($false))
    Write-Output "CLOVER974_RESULT=$ResultPath"
    Write-Output 'CLOVER974_CLEANUP=REMOVED'
}
