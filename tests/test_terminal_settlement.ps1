#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('all', 'authority', 'replay', 'final', 'delivery', 'review')][string]$Suite = 'all',
    [ValidateSet('none', 'visual-gates-authority', 'duplicate-outcome', 'legacy-client-admission',
        'skip-local-ready', 'ignore-native-endpoint', 'ignore-driver-completed', 'finish-restores-waiter',
        'final-displays-early', 'final-loses-authority', 'duplicate-loses-ack', 'correction-loses-ack',
        'death-view-after-pause', 'skip-outcome-resend', 'reset-retains-final', 'extend-start-deadline')][string]$NegativeControl = 'none',
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$Suite = $Suite.ToLowerInvariant()
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
$ancestor = $tempRoot
while ($ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Reparse ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$controls = @{
    'visual-gates-authority' = @('authority', 'FAIL host true/true ignores visual active=False')
    'duplicate-outcome' = @('authority', 'FAIL host true/true publishes one Outcome')
    'legacy-client-admission' = @('authority', 'FAIL client local victory denied during unrelated control')
    'skip-local-ready' = @('replay', 'FAIL Guide host before lease waits by floor')
    'ignore-native-endpoint' = @('replay', 'FAIL Guide Completed without native endpoint is not Ready')
    'ignore-driver-completed' = @('replay', 'FAIL Guide endpoint before MoveNext false is not Ready')
    'finish-restores-waiter' = @('replay', 'FAIL Guide local-first retains original input locks')
    'final-displays-early' = @('final', 'FAIL Guide final-only caches and ACKs without display')
    'final-loses-authority' = @('final', 'FAIL Guide final-only caches and ACKs without display')
    'duplicate-loses-ack' = @('final', 'FAIL duplicate final ACKs while waiting')
    'correction-loses-ack' = @('final', 'FAIL correction final ACKs while waiting')
    'death-view-after-pause' = @('delivery', 'FAIL BossRush returns death view before Pause')
    'skip-outcome-resend' = @('delivery', 'FAIL dropped first Outcome is retransmitted by real settlement tick')
    'reset-retains-final' = @('review', 'FAIL Guide reset clears cached final and terminal authorization')
    'extend-start-deadline' = @('final', 'FAIL Guide missing replay opens the real final at the first deadline and releases Past controls')
}
if ($NegativeControl -ne 'none' -and $Suite -ne $controls[$NegativeControl][0]) {
    throw 'Select the exact suite associated with the negative control.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
$types = @{}
function Read-Type([string]$Path, [string]$Name) {
    $cacheKey = "$Path|$Name"
    if ($types.ContainsKey($cacheKey)) { return $types[$cacheKey] }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $matches = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($matches.Count -ne 1) { throw "INFRA interface type missing or ambiguous: $Path $Name" }
    $types[$cacheKey] = $matches[0]
    return $matches[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "INFRA interface member missing or ambiguous: $Name" }
    return $members[0]
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) {
        throw "INFRA mutation target missing or ambiguous: $NegativeControl"
    }
    return $Text.Replace($Before, $After)
}
function Without-NamedArguments($Member) {
    $text = $Member.ToString()
    foreach ($label in @($Member.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NameColonSyntax]
    } | Sort-Object { $_.Span.Start } -Descending)) {
        $text = $text.Remove($label.Span.Start - $Member.Span.Start, $label.Span.Length)
    }
    return $text
}
$null = New-Item -ItemType Directory -Path $output
$result = [ordered]@{
    issue = 1361; status = 'INFRA_SOURCE_BINDING_FAILED'; suite = $Suite; negativeControl = $NegativeControl
    sourceDirectory = $SourceDirectory; sourceMode = 'CURRENT_WORKTREE_FILES'; prepareOnly = [bool]$PrepareOnly
    compileExit = $null; testExit = $null; checks = $null; failures = $null
    expectedFailure = $(if ($NegativeControl -ne 'none') { $controls[$NegativeControl][1] } else { $null })
    nativeUnityExecution = $false; window = 'NOT_USED'
    boundary = 'Actual terminal partial, victory entry/helper, replay advance/finish/monitor/restore/clear, settlement receive/apply/ACK/Begin/Freeze/correction/tick, stats/card codecs (inline or paged according to the selected sources), and view cache/build methods. Real Driver/Scheduler, PastScene codec/assembler and Harmony. Actual DeathView Begin/Handle/Tick/Clear/lock methods use observable actor/room/dungeon/camera/UI stubs, not Unity scene geometry or full visuals. Cleanup projects only Reset/Past/DeathView/Guide/Convict calls in original ClearBossState order, excluding unrelated boss cleanup. Native ending projections retain terminal conditions and credits-yield/open statements, not full dialogue, boarding, credits or pixels. NPC recovery/checkpoint predicates and vitals snapshots remain fixed fixture inputs; driver clock and child resume/completion are explicit test inputs, not Unity evidence. PastScene Apply projects ONLY the two Outcome branches. No fake FreezeSettlement or void stats/view consumer.'
    cleanup = 'Dedicated fresh TEMP output retained for execution/review; no local/, deployment or automatic deletion.'
}
try {
    $groups = [ordered]@{
        'EtgMultiplayerLifecycle.cs' = @('CoopVictoryPagePrefix', 'RequestVictorySettlement', 'OpenClientPastVictoryPage',
            'HandleCoopLife', 'LifeIsDown', 'CoopLife', 'BuildCoopLifePacket', 'BroadcastCoopLife',
            'GetCoopLife', 'SetLifePhase', 'RequestCoopGameOver')
        'EtgMultiplayerScoreboard.cs' = @('HandleSettlement', 'ApplyReceivedSettlement', 'SendSettlementAck',
            'HandleSettlementAck', 'BeginSettlement', 'FreezeSettlement', 'BuildSettlementPacket', 'SettlementChecksum',
            'TickSettlement', 'MaybePublishSettlementCorrection', 'RepublishSettlement', 'SettlementPendingBacklog',
            'SettlementIntegrityNow', 'FinalReportsReady', 'HandleFinalStatsReady', 'RunDurationSeconds',
            'RosterAllDead', 'FreezeLocalRunControls', 'RecordLocalSettlementDeath', 'RefreshCardData',
            'ApplyCardItemsText', 'CardItemsText', 'cardRefreshDiag', 'SettlementViewModel', 'SettlementViewRow',
            'SettlementViewRoom', 'SettlementViewInputs', 'SettlementWidthBucket',
            'SettlementEnsureView', 'SettlementShortName', 'SettlementParticipationText', 'SettlementBuildView',
            'BuildRoomView', 'TryRemoteRoomLedger', 'RebuildRemoteRoomLedger', 'CountBossRooms',
            'BuildCardStats', 'SettlementResourcesText', 'SettlementRowCompare', 'NumericOr', 'SettlementNumber',
            'SettlementIntegrityText', 'SettlementSlotMaskText')
        'EtgMultiplayerCombat.cs' = @('MsgRunStats', 'PlayerRunStats', 'RoomLedgerEntry', 'RoomLedgerShare', 'WriteRunStatsRecord',
            'ReadRunStatsRecord', 'WriteRunStatsShares', 'WriteRunStatsCard', 'WriteCardText', 'ReadCardText',
            'StatsShareCompare', 'RoomShareHash', 'CloneRunStats', 'IsFinite', 'FreezeRoomLedger')
        'EtgMultiplayerIdentity.cs' = @('ReadParticipantId')
        'EtgMultiplayerMod.cs' = @('BuildPacket', 'WritePacketHeader')
        'EtgMultiplayerNpcInteraction.cs' = @('CanUseLocalNpc')
        'EtgMultiplayerPastScene.cs' = @('PublishPastScene', 'HandlePastScene', 'PastSceneCreditsPrefix', 'PastSceneNoLocalDirector')
        'EtgMultiplayerGuideDeathReplay.cs' = @('GuideEndingReplayLease', 'guideEndingReplay', 'guideEndingMoveNextDepth',
            'guideEndingCompleted', 'guideEndingAborted', 'guideEndingAuthorityWritesBlocked', 'AdvanceGuideEnding',
            'RunGuideEndingReplay', 'GuideUnscaledWait', 'ObserveGuideEnding', 'TickGuideReplays', 'FinishGuideEndingReplay',
            'RestoreGuideEnding', 'ClearGuideReplays')
        'EtgMultiplayerConvictDeathReplay.cs' = @('ConvictEndingReplayLease', 'convictEndingReplay', 'convictEndingMoveNextDepth',
            'convictEndingCompleted', 'convictEndingAborted', 'convictEndingAuthorityWritesBlocked', 'convictReplayProbeAt',
            'AdvanceConvictEnding', 'RunConvictEndingReplay', 'ConvictUnscaledWait', 'ObserveConvictEnding', 'TickConvictReplays',
            'FinishConvictEndingReplay', 'RestoreConvictEnding', 'DestroyConvictAnchor', 'ClearConvictReplays',
            'ConvictCarClip', 'ConvictCarX', 'ConvictBaldoClip')
        'EtgMultiplayerBossDeathView.cs' = @('ClearBossDeathView', 'SetBossDeathViewLocked',
            'BeginBossDeathView', 'HandleBossDeathView', 'TickBossDeathView')
    }
    $defines = @()
    $keySources = @()
    $viewKey = Join-Path $SourceDirectory 'EtgMultiplayerSettlementViewKey.cs'
    if (Test-Path -LiteralPath $viewKey -PathType Leaf) { $keySources += $viewKey }
    else { $groups['EtgMultiplayerScoreboard.cs'] += 'SettlementNamesVersion' }
    $equipment = Join-Path $SourceDirectory 'EtgMultiplayerStatsEquipment.cs'
    $result.pagedEquipment = Test-Path -LiteralPath $equipment -PathType Leaf
    if ($result.pagedEquipment) { $defines += '/define:SETTLEMENT_EQUIPMENT_PAGES' }
    $scoreboardType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerScoreboard.cs') 'EtgMultiplayerPlugin'
    if ($scoreboardType.Members.Identifier.ValueText -ccontains 'SettlementTabName') {
        $groups['EtgMultiplayerScoreboard.cs'] += 'SettlementTabName'
    }
    $pastType = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerPastScene.cs') 'EtgMultiplayerPlugin'
    if ($pastType.Members.Identifier.ValueText -ccontains 'PastSceneSend') {
        $groups['EtgMultiplayerPastScene.cs'] += @('PastSceneSend', 'pastSceneSends')
    }
    $terminal = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerTerminalCoordination.cs')).Replace("`r`n", "`n")
    $result.replayAbortReleasesWait = $terminal.Contains('private bool clientEndingReplayAborted;')
    if ($result.replayAbortReleasesWait) { $defines += '/define:REPLAY_ABORT_RELEASES_WAIT' }
    $result.pastEndingStartDeadline = $terminal.Contains('private float clientEndingStartDeadline;')
    if ($result.pastEndingStartDeadline) { $defines += '/define:PAST_ENDING_START_DEADLINE' }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.Reflection; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $groups.Keys) {
        $type = Read-Type (Join-Path $SourceDirectory $file) 'EtgMultiplayerPlugin'
        foreach ($name in $groups[$file]) {
            $text = (Read-Member $type $name).ToString().Replace("`r`n", "`n")
            if ($NegativeControl -eq 'legacy-client-admission' -and $name -eq 'CoopVictoryPagePrefix') {
                $text = Replace-Once $text 'if (plugin.clientVictoryPageOpening) return true;' 'if (plugin.pastSceneApplyingControl) return true;'
            } elseif ($NegativeControl -eq 'finish-restores-waiter' -and $name -eq 'FinishGuideEndingReplay') {
                $text = Replace-Once $text 'if (completed) TryCompleteClientVictory();' 'if (completed) { RestoreGuideEnding(lease); TryCompleteClientVictory(); }'
            } elseif ($NegativeControl -eq 'final-displays-early' -and $name -eq 'HandleSettlement') {
                $text = Replace-Once $text 'if (settlementReason == 2) ReceiveHostVictoryOutcome();' 'if (settlementReason == 2) { ApplyReceivedSettlement(); ReceiveHostVictoryOutcome(); }'
            } elseif ($NegativeControl -eq 'final-loses-authority' -and $name -eq 'HandleSettlement') {
                $text = Replace-Once $text 'if (settlementReason == 2) ReceiveHostVictoryOutcome();' 'if (settlementReason == 2) { }'
            } elseif ($NegativeControl -eq 'duplicate-loses-ack' -and $name -eq 'HandleSettlement') {
                $text = Replace-Once $text "SendSettlementAck();`n                    return;" 'return;'
            } elseif ($NegativeControl -eq 'correction-loses-ack' -and $name -eq 'HandleSettlement') {
                $text = Replace-Once $text "SendSettlementAck();`n            if (settlementReason == 2)" "if (settlementCorrectionsApplied == 0) SendSettlementAck();`n            if (settlementReason == 2)"
            } elseif ($NegativeControl -eq 'death-view-after-pause' -and $name -eq 'OpenClientPastVictoryPage') {
                $text = Replace-Once $text "ClearBossDeathView();`n            GameManager.Instance.PauseRaw(true);" "GameManager.Instance.PauseRaw(true);`n            ClearBossDeathView();"
            } elseif ($NegativeControl -eq 'skip-outcome-resend' -and $name -eq 'TickSettlement') {
                $text = Replace-Once $text 'foreach (byte[] outcome in hostVictoryOutcomePackets) SendWorldPacket(outcome, peer.handle);' 'foreach (byte[] outcome in hostVictoryOutcomePackets) { }'
            }
            $pieces.Add($text)
        }
        if ($file -in @('EtgMultiplayerCombat.cs', 'EtgMultiplayerScoreboard.cs', 'EtgMultiplayerLifecycle.cs')) {
            foreach ($field in $type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) {
                $fieldName = $field.Declaration.Variables[0].Identifier.ValueText
                if (($field.Modifiers.ValueText -contains 'const') -and
                    (($file -eq 'EtgMultiplayerCombat.cs' -and $fieldName -like 'Stats*') -or
                    ($file -eq 'EtgMultiplayerScoreboard.cs' -and $fieldName -match '^(Settlement|MsgSettlement|MsgFinalStatsReady)') -or
                    ($file -eq 'EtgMultiplayerLifecycle.cs' -and $fieldName -match '^(Life|CoopLifeRecordSize|CoopResultsInput|RescueDuration|MsgCoopLife)'))) {
                    $pieces.Add($field.ToString())
                }
            }
        }
        if ($file -eq 'EtgMultiplayerBossDeathView.cs') {
            foreach ($field in $type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) {
                $pieces.Add($field.ToString())
            }
        }
    }
    $apply = Read-Member $pastType 'ApplyPastSceneFrame'
    $pieces.Add('private void ApplyPastSceneFrame(PastSceneWire.Frame frame) {' +
        (($apply.Body.Statements | Select-Object -First 2 | ForEach-Object { $_.ToString() }) -join "`n") + '}')
    $packetGate = Read-Member (Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs') 'EtgMultiplayerPlugin') 'IsCompletePacket'
    $gateSwitch = @($packetGate.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })[0]
    $gateSections = @($gateSwitch.Sections | Where-Object {
        @($_.Labels | Where-Object { $_.ToString() -match '^case (MsgSettlement|MsgCoopLife|MsgSettlementAck):$' }).Count -gt 0
    })
    if ($gateSections.Count -ne 3) { throw 'INFRA terminal packet shape gate changed' }
    $pieces.Add('private static bool TerminalPacketComplete(byte[] data) {' + $packetGate.Body.Statements[0].ToString() +
        ' switch (data[4]) {' + (($gateSections | ForEach-Object { $_.ToString() }) -join "`n") + ' default: return false; } }')
    $cleanup = Read-Member (Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerBosses.cs') 'EtgMultiplayerPlugin') 'ClearBossState'
    $cleanupNames = @('ResetTerminalCoordination', 'ClearPastScene', 'ClearBossDeathView', 'ClearGuideReplays', 'ClearConvictReplays')
    $cleanupStatements = @($cleanup.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.Expression.ToString() -in $cleanupNames
    })
    if ($cleanupStatements.Count -ne $cleanupNames.Count) { throw 'INFRA terminal cleanup projection changed' }
    $pieces.Add('private void ClearTerminalReplayState() {' +
        (($cleanupStatements | ForEach-Object { $_.ToString() }) -join "`n") + '}')
    $result.cleanupProjection = @($cleanupStatements | ForEach-Object { $_.Expression.Expression.ToString() })
    $pieces.Add('} }')
    if ($NegativeControl -eq 'visual-gates-authority') {
        $terminal = Replace-Once $terminal 'if (hostVictoryOutcomePackets != null) return;' 'if (!pastSceneActive || hostVictoryOutcomePackets != null) return;'
    } elseif ($NegativeControl -eq 'duplicate-outcome') {
        $terminal = Replace-Once $terminal 'if (hostVictoryOutcomePackets != null) return;' ';'
    } elseif ($NegativeControl -eq 'skip-local-ready') {
        $terminal = if ($result.pastEndingStartDeadline) {
            Replace-Once $terminal "if (ClientEndingReplayRequired && !ClientEndingReplayReady)`n" "if (false)`n"
        } else {
            Replace-Once $terminal 'if (ClientEndingReplayRequired && !ClientEndingReplayReady) return;' ';'
        }
    } elseif ($NegativeControl -eq 'ignore-native-endpoint') {
        $terminal = Replace-Once $terminal 'guideEndingReplay.Finished && guideEndingReplay.NativeVictoryReached' 'guideEndingReplay.Finished'
    } elseif ($NegativeControl -eq 'ignore-driver-completed') {
        $terminal = Replace-Once $terminal '&& guideEndingReplay.Driver.Result == BossNativePresentationDriver.Exit.Completed' ''
    } elseif ($NegativeControl -eq 'reset-retains-final') {
        $terminal = Replace-Once $terminal 'finalSettlementPacket = null;' ';'
    } elseif ($NegativeControl -eq 'extend-start-deadline') {
        $terminal = Replace-Once $terminal 'if (!hostVictoryReceived) clientEndingStartDeadline' 'clientEndingStartDeadline'
    }
    $pieces.Add($terminal)
    if ($result.pagedEquipment) {
        $pieces.AddRange([string[]](& "$PSScriptRoot/settlement_test_equipment_sources.ps1" $SourceDirectory))
    }
    $protocol = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs') 'WireProtocol'
    $pieces.Add('namespace EtgMultiplayer { public static class WireProtocol {')
    foreach ($name in @('Magic', 'Revision', 'DatagramBudget', 'EnvelopeSize', 'MaxInnerPayload')) {
        $pieces.Add((Read-Member $protocol $name).ToString())
    }
    $pieces.Add('} }')
    $codec = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs') 'EnvelopeCodec'
    $pieces.Add('namespace EtgMultiplayer { internal static class EnvelopeCodec {' + (Read-Member $codec 'ReadGuid').ToString() + '} }')
    $children = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerBossChildrenWire.cs') 'BossChildrenWire'
    $pieces.Add('namespace EtgMultiplayer { public static class BossChildrenWire {' +
        (Read-Member $children 'IsNewer').ToString() + '} }')
    foreach ($enumName in @('ChannelId', 'DeliveryKind')) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerTransport.cs')))
        $enum = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -ceq $enumName
        })
        if ($enum.Count -ne 1) { throw "INFRA transport enum missing or ambiguous: $enumName" }
        $pieces.Add('namespace EtgMultiplayer { ' + $enum[0].ToString() + ' }')
    }
    $native = [Collections.Generic.List[string]]::new()
    $native.Add('using System; using System.Collections; using UnityEngine; public static class TerminalNativeProjection {')
    foreach ($name in @('Guide', 'Convict')) {
        $type = Read-Type (Join-Path $DecompiledDirectory ($name + 'PastController.cs')) ($name + 'PastController')
        $routine = Read-Member $type 'HandleBossKilled'
        $tail = @($routine.Body.Statements | Select-Object -Last 2)
        if ($tail[0].ToString() -notmatch 'yield return StartCoroutine\(ttcc.HandleTimeTubeCredits' -or
            $tail[1].ToString() -notmatch 'OpenAmmonomicon') { throw "PARTIAL native ending tail changed: $name" }
        $native.Add("public static IEnumerator ${name}Tail() { TimeTubeCreditsController ttcc = new TimeTubeCreditsController();")
        foreach ($statement in $tail) { $native.Add((Without-NamedArguments $statement)) }
        $native.Add('}')
    }
    foreach ($name in @('DraGunDeathController', 'AdvancedDraGunDeathController')) {
        $type = Read-Type (Join-Path $DecompiledDirectory "$name.cs") $name
        $routine = Read-Member $type 'OnDeathExplosionsCR'
        $branch = @($routine.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -match '== GameManager.GameMode.BOSSRUSH'
        })
        if ($branch.Count -ne 1) { throw "PARTIAL native BossRush branch: $name" }
        $open = @($branch[0].Statement.Statements | Where-Object { $_.ToString() -match 'OpenAmmonomicon' })
        if ($open.Count -ne 1) { throw "PARTIAL native BossRush open: $name" }
        $native.Add("public static void $name() { if (" + $branch[0].Condition.ToString() + ') { ' + (Without-NamedArguments $open[0]) + ' } }')
    }
    $infinilich = Read-Member (Read-Type (Join-Path $DecompiledDirectory 'InfinilichDeathController.cs') 'InfinilichDeathController') 'OnDeathExplosionsCR'
    $outer = @($infinilich.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'GameManager.Instance.PrimaryPlayer != null' })[0]
    $relay = @($outer.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] })[0]
    $super = @($infinilich.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -match 'SUPERBOSSRUSH' })[0]
    $native.Add('public static IEnumerator Infinilich() { if (' + $outer.Condition.ToString() + ') { if (' + $relay.Condition.ToString() + ') { GameManager.Instance.QuickRestart(new QuickRestartOptions()); yield break; } } if (' + $super.Condition.ToString() + ') {')
    foreach ($statement in $super.Statement.Statements | Where-Object { $_.ToString() -match 'OpenAmmonomicon' -or $_.ToString() -eq 'yield break;' }) { $native.Add((Without-NamedArguments $statement)) }
    $native.Add('} }')
    $ark = Read-Member (Read-Type (Join-Path $DecompiledDirectory 'ArkController.cs') 'ArkController') 'HandleClockhair'
    $arkDecision = @($ark.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq '!flag' })
    if ($arkDecision.Count -ne 1) { throw 'PARTIAL native Ark continue branch' }
    $native.Add('public static void ArkDecision(bool flag) { ' + (Without-NamedArguments $arkDecision[0]) + ' }')
    $lich = Read-Type (Join-Path $DecompiledDirectory 'LichDeathController.cs') 'LichDeathController'
    $lichPostDeath = Read-Member $lich 'HandlePostDeathCR'
    $intermediate = @($lichPostDeath.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -match 'OpenAmmonomicon|RequestVictorySettlement|PublishHostVictoryOutcome|HandlePastBeingShot'
    })
    if ($intermediate.Count -ne 0) { throw 'INFRA native intermediate Lich terminal contract changed' }
    $megalich = Read-Type (Join-Path $DecompiledDirectory 'MegalichDeathController.cs') 'MegalichDeathController'
    foreach ($method in @('OnDeathExplosionsCR', 'OnDeathCR')) {
        $member = Read-Member $megalich $method
        $calls = @($member.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -match 'OpenAmmonomicon|RequestVictorySettlement|PublishHostVictoryOutcome'
        })
        if ($calls.Count -ne 0) { throw "INFRA native intermediate Megalich terminal contract changed: $method" }
    }
    $firstLich = Read-Member $lich 'OnBossDeath'
    $finalDecision = @($firstLich.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'IsDoubleFinalDeath'
    })[0]
    if ($null -eq $finalDecision -or $finalDecision.Else.Statement.ToString() -notmatch 'HandlePostDeathCR') {
        throw 'INFRA native first double Lich branch changed'
    }
    $result.nativeSourceOnlyContracts = @('Lich.HandlePostDeathCR has no direct terminal call',
        'Megalich.OnDeathExplosionsCR/OnDeathCR have no direct terminal call',
        'Lich.OnBossDeath first double body selects HandlePostDeathCR, not final routine')
    $native.Add('public static Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(routine); } }')
    $productPath = Join-Path $output 'TerminalSettlementProduct.cs'
    $nativePath = Join-Path $output 'TerminalSettlementNative.cs'
    [IO.File]::WriteAllText($productPath, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($nativePath, ($native -join "`n"), [Text.UTF8Encoding]::new($false))
    $result.productMembers = $groups
    if ($PrepareOnly) { $result.status = 'PREPARED_NOT_RUN'; return }
    $result.status = 'INFRA_DEPENDENCY_FAILED'
    foreach ($name in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $output 'TerminalSettlementTests.exe'
    $compile = @(& $compiler /nologo /noconfig /langversion:5 /optimize- /utf8output /codepage:65001 @defines "/out:$executable" `
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')" `
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')" `
        "/reference:$(Join-Path $output '0Harmony.dll')" $productPath $nativePath `
        (Join-Path $SourceDirectory 'EtgMultiplayerBossNativePresentationDriver.cs') `
        (Join-Path $SourceDirectory 'EtgMultiplayerBossNativePresentationScheduler.cs') `
        (Join-Path $SourceDirectory 'EtgMultiplayerPastSceneWire.cs') `
        (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs') `
        (Join-Path $SourceDirectory 'EtgMultiplayerBossDeathViewWire.cs') `
        (Join-Path $SourceDirectory 'EtgMultiplayerBossPresentationLifetime.cs') `
        (Join-Path $SourceDirectory 'EtgMultiplayerTransportPolicy.cs') `
        @keySources (Join-Path $PSScriptRoot 'SettlementTestDelivery.cs') `
        (Join-Path $PSScriptRoot 'TerminalSettlementStubs.cs') (Join-Path $PSScriptRoot 'TerminalSettlementTests.cs') 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { $result.status = 'INFRA_COMPILE_FAILED'; throw 'Compilation error is not a business negative control.' }
    $testOutput = @(& $executable $Suite 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $failures = @($testOutput | ForEach-Object { $_.ToString() } | Where-Object { $_ -match '^FAIL ' })
    $result.failures = $failures.Count
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $failures.Count -ne 0) { $result.status = 'FAILED'; throw 'Business regression; see test.log.' }
        $summary = @($testOutput | ForEach-Object { $_.ToString() } | Where-Object { $_ -match '^TERMINAL_SETTLEMENT checks=\d+ failures=0 ' })
        if ($summary.Count -ne 1) { $result.status = 'INFRA_MISSING_SUMMARY'; throw 'Expected exactly one terminal check count.' }
        $result.checks = [int]([regex]::Match($summary[0], 'checks=(\d+)').Groups[1].Value)
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        if ($result.testExit -ne 1 -or $failures.Count -ne 1 -or $failures[0] -cne $result.expectedFailure) {
            $result.status = 'UNEXPECTED_NEGATIVE_RESULT'; throw 'Negative control requires one exact business failure.'
        }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
} finally {
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
