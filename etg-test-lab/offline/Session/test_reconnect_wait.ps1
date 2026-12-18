#requires -Version 7
# In-memory product slices; no game launch, sockets, reports or file output.
# Shared only by the six B09 fixtures. Importing the projection does not run
# ReconnectWaitTests, and normal invocation always runs the test.
param([string]$LifecycleRevision, [switch]$B09Projection)
$ErrorActionPreference = 'Stop'

function Resolve-B09GitSrc([string]$Root, [string]$Revision, [string]$FileName) {
    $hits = @(git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -c core.quotePath=false -C $Root ls-tree -r --name-only --end-of-options $Revision -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $FileName })
    if ($LASTEXITCODE -or $hits.Count -ne 1) { throw "Expected one $FileName under src at $Revision, found $($hits.Count)" }
    "${Revision}:$($hits[0])"
}

$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')

# Keep the entire validator around its outer switch (guards, setup and default),
# but include only the requested labels, including grouped sections exactly once.
function Select-B09Cases($member, [string[]]$names) {
    $method = $member.Node
    $switches = @($method.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    if ($switches.Count -ne 1) { throw "Expected one outer switch: $($member.Id)" }
    $dispatch = $switches[0]
    $sections = [Activator]::CreateInstance($dispatch.Sections.GetType())
    foreach ($section in $dispatch.Sections) {
        $labels = [Activator]::CreateInstance($section.Labels.GetType())
        foreach ($label in $section.Labels) {
            if ($label -is [Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax] -or $label.Value.ToString() -cin $names) {
                $labels = $labels.Add($label)
            }
        }
        if ($labels.Count) { $sections = $sections.Add($section.WithLabels($labels)) }
    }
    $method.WithBody($method.Body.WithStatements($method.Body.Statements.Replace($dispatch, $dispatch.WithSections($sections))))
}

# While both forms exist, compare the target domain with the active old cases.
# Once the outer switch disappears, take the actual entry methods and their
# shared dispatch helpers instead. Never look for deleted range files then.
function Get-B09PacketProjection($Index, [hashtable]$Targets, [switch]$WholeOnly, [switch]$RangeOnly, [switch]$ControlSlice) {
    $type = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $entry = Get-PacketEntryMembers $Index
    $legacy = @($entry.Whole.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    $names = @()
    $ops = @()
    $domains = @()
    $pieces = @(
        (Get-TestMember -Index $Index -Id "T:$type.PacketEntry").Source
        foreach ($id in $Targets.Keys) {
            $validator = Get-PacketDomainValidator $Index $id
            $cases = @(Get-PacketOuterCases $Index $validator)
            $mapped = @(Get-PacketDomainMap -Domain $id).Opcode
            $sessionPort = $id -ceq 'B01' -and
                $validator.Node.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]
            $selected = foreach ($name in $Targets[$id]) {
                $row = @($cases | Where-Object { $_.Name -ceq $name -or ($sessionPort -and $_.Name -ceq "Port.$name") })
                if ($row.Count -ne 1 -or $row[0].Opcode -notin $mapped) { throw "Missing or misplaced $id $name" }
                $names += $name
                $ops += $row[0].Opcode
                $row[0].Name
            }
            $domain = $validator.Node.Parent.Identifier.ValueText
            $domains += $domain
            $node = Select-B09Cases $validator $selected
            "private static class $domain {"
            if ($sessionPort) {
                # This helper emits members of the projected plugin. Recreate the namespace alias
                # inside this one domain from exactly the production port members it still calls.
                $revision = (Get-TestMember -Index $Index -Id 'F:EtgMultiplayer.WireProtocol.Revision').Source
                "private static class WireProtocol { $revision }"
                (Get-TestMember -Index $Index -Id 'F:EtgMultiplayer.PacketSession.ProtocolRevision').Source
                $port = (Get-TestMember -Index $Index -Id "T:$type.SessionPacketAccess").Node
                'private static class Port {'
                $calls = @($node.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $_.Expression.ToString() -ceq 'Port'
                } | ForEach-Object { $_.Name.Identifier.ValueText } | Sort-Object -CaseSensitive -Unique)
                foreach ($name in $calls) {
                    $found = @($port.Members | Where-Object {
                        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                    })
                    if ($found.Count -ne 1) { throw "Missing or ambiguous session port member: $name" }
                    $found[0].ToString()
                }
                '}'
            }
            $node.ToString()
            '}'
        }
    )
    $inputMethods = @()
    if ($Targets.B02 -or $Targets.B05) { $inputMethods += 'Slice' }
    if ($ControlSlice) { $inputMethods += 'Exact' }
    if ($inputMethods.Count) {
        $standalone = $Index.Compilation.GetTypeByMetadataName('EtgMultiplayer.PacketInput')
        $inputOwner = if ($standalone) { 'EtgMultiplayer.PacketInput' } else { "$type+PacketInput" }
        $pieces += 'private static class PacketInput {'
        foreach ($name in $inputMethods) {
            $pieces += (Get-TestMember -Index $Index -TypeName $inputOwner -Kind Method -Name $name).Source
        }
        if ($standalone -and $ControlSlice) {
            $inputPort = (Get-TestMember -Index $Index -Id "T:$type.PacketInputAccess").Node
            $pieces += $inputPort.WithIdentifier([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::Identifier('Port')).ToString()
        }
        $pieces += '}'
    }
    if ($legacy.Count) {
        $old = Get-PacketLegacyCases $Index
        foreach ($op in $ops) {
            if ($old.Whole[$op].Name -cnotin $names) { throw "Whole case mismatch for $op" }
        }
        $calls = ($domains | ForEach-Object { "$_.TryValidate(data, offset, length, opcode, entry, out valid)" }) -join ' || '
        $pieces += "private static bool Projected(byte[] data, int offset, int length, byte opcode, PacketEntry entry, out bool valid) { return $calls; }"
        if (!$RangeOnly) {
            $whole = Select-B09Cases $entry.Whole $names
            $pieces += $whole.WithIdentifier([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::Identifier('LegacyWhole')).ToString()
            $guard = @($whole.Body.Statements | Where-Object { $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] }) -join "`n"
            if (!$guard) { throw 'Missing whole header guard' }
            $pieces += @"
private static bool IsCompletePacket(byte[] data) {
    $guard
    bool valid;
    bool handled = Projected(data, 0, data.Length, data[4], PacketEntry.Whole, out valid);
    if ((handled && valid) != LegacyWhole(data)) throw new Exception("legacy/domain whole disagreement");
    return handled && valid;
}
"@
        }
        if (!$WholeOnly) {
            $pieces += $entry.Range.Source
            if ($ControlSlice) {
                # These control messages bypass Shape and fall back to Whole before B12.
                foreach ($op in $ops) { if ($old.Shape.ContainsKey($op)) { throw "Unexpected control Shape: $op" } }
                $pieces += $entry.Slice.Source
                $pieces += 'private static bool TryValidatePacketShape(byte[] d,int i,int n,byte op,out bool valid){valid=false;return false;}'
            } else {
                $sections = foreach ($op in $ops) {
                    $case = $old.Shape[$op]
                    if (!$case -or $case.Name -cnotin $names) { throw "Missing Shape for $op" }
                    "case $($case.Name): " + ($case.Section.Statements -join "`n")
                }
                $locals = foreach ($op in $ops) {
                    foreach ($stmt in $old.Shape[$op].Member.Node.Body.Statements) {
                        if ($stmt -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax]) {
                            $stmt.ToString()
                        }
                    }
                }
                $pieces += @"
private static bool LegacyShape(byte[] data,int offset,int length,byte opcode,out bool valid) {
    $(($locals | Select-Object -Unique) -join "`n")
    switch (opcode) {
        $($sections -join "`n")
        default: valid=false;return false;
    }
}
private static bool TryValidatePacketShape(byte[] data,int offset,int length,byte opcode,out bool valid) {
    bool old, slice;
    bool handled = Projected(data,offset,length,opcode,PacketEntry.Shape,out valid);
    if (LegacyShape(data,offset,length,opcode,out old) != handled || valid != old ||
        Projected(data,offset,length,opcode,PacketEntry.Slice,out slice) != handled || slice != valid)
        throw new Exception("legacy/domain shape or slice disagreement");
    return handled;
}
"@
            }
        }
    } else {
        $pending = [Collections.Generic.Queue[object]]::new()
        if (!$RangeOnly) { $pending.Enqueue($entry.Whole) }
        if (!$WholeOnly) { $pending.Enqueue($entry.Range) }
        if ($ControlSlice) { $pending.Enqueue($entry.Slice) }
        $seen = @{}
        $dispatcher = 'EtgMultiplayer.PacketValidationDispatcher'
        $dispatchMethods = @()
        while ($pending.Count) {
            $method = $pending.Dequeue()
            if ($seen[$method.Id]) { continue }
            $seen[$method.Id] = $true
            $inside = $method.Node.Parent.Identifier.ValueText -ceq 'PacketValidationDispatcher'
            if ($inside) { $dispatchMethods += $method.Source } else { $pieces += $method.Source }
            foreach ($call in $method.Node.DescendantNodes()) {
                if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
                $expr = $call.Expression
                if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) {
                    $owner = if ($inside) { $dispatcher } else { $type }
                    $name = $expr.Identifier.ValueText
                } elseif ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $expr.Expression.ToString() -ceq 'PacketValidationDispatcher') {
                    $owner = $dispatcher
                    $name = $expr.Name.Identifier.ValueText
                } else { continue }
                $pending.Enqueue((Get-TestMember -Index $Index -TypeName $owner -Kind Method -Name $name))
            }
        }
        if ($dispatchMethods.Count) {
            # Preserve both the plugin forwarding call and its actual dispatcher body.
            $pieces += 'private static class PacketValidationDispatcher {'
            $magic = (Get-TestMember -Index $Index -Id "F:$type.PacketValidationValues.Magic").Source
            $pieces += "private static class Values { $magic }"
            if (!$WholeOnly) {
                $batch = (Get-TestMember -Index $Index -Id 'F:EtgMultiplayer.WireProtocol.MsgEnemyHitBatch').Source
                $pieces += "private static class WireProtocol { $batch }"
            }
            $pieces += $dispatchMethods
            $pieces += '}'
        }
        # Excluded domains have no selected labels in this narrowly scoped fixture.
        foreach ($id in 'B01','B02','B03','B04','B05','B06') {
            if ($Targets.ContainsKey($id)) { continue }
            if ($id -ceq 'B03' -and $Index.Compilation.GetTypeByMetadataName('EtgMultiplayer.CombatPacketRules')) {
                $other = Get-TestMember -Index $Index -TypeName 'EtgMultiplayer.CombatPacketRules' -Kind Method -Name TryValidate -ParameterTypes 'System.Byte[]','System.Int32','System.Int32','System.Byte','System.Boolean','System.Boolean','System.Boolean' -RefKinds None,None,None,None,None,None,Out
                # As with the other excluded domains, decline all opcodes; use the live signature.
                if ($other.Node.ReturnType.ToString() -cne 'bool' -or 'internal' -notin $other.Node.Modifiers.ValueText -or 'static' -notin $other.Node.Modifiers.ValueText) { throw 'Expected internal static bool CombatPacketRules.TryValidate' }
                $pieces += "private static class CombatPacketRules { internal static bool TryValidate$($other.Node.ParameterList){valid=false;return false;} }"
                continue
            }
            $other = Get-PacketDomainValidator $Index $id
            $domain = $other.Node.Parent.Identifier.ValueText
            $pieces += "private static class $domain { internal static bool TryValidate(byte[] data,int offset,int length,byte opcode,PacketEntry entry,out bool valid){valid=false;return false;} }"
        }
    }
    $pieces -join "`n"
}

# R15B/R17B: keep the complete source and recovery gates. In each called route
# compile only the feature's original if statements; unrelated opcodes fall through.
function Get-B09WorldUplink([string]$source, [string[]]$conditions) {
    $type = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot().Members.Members
    $entries = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandleClientWorldPacket' })
    if ($entries.Count -ne 1) { throw 'Expected one world uplink entry' }
    $entry = $entries[0]
    $entry.ToString()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($call in $entry.Body.DescendantNodes()) {
        if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or $call.Expression.ToString() -cnotlike 'TryUp*') { continue }
        $methods = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $call.Expression.ToString() })
        if ($methods.Count -ne 1) { throw "Expected one uplink route $($call.Expression)" }
        $method = $methods[0]
        $statements = [Activator]::CreateInstance($method.Body.Statements.GetType())
        foreach ($s in $method.Body.Statements) {
            if ($s -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or $s.Condition.ToString() -cnotin $conditions) { continue }
            if (!$seen.Add($s.Condition.ToString())) { throw "Duplicate uplink arm: $($s.Condition)" }
            $statements = $statements.Add($s)
        }
        $statements = $statements.Add([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement('return false;'))
        $method.WithBody($method.Body.WithStatements($statements)).ToString()
    }
    if ($seen.Count -ne $conditions.Count) { throw "Missing uplink arms: $($conditions.Where({ !$seen.Contains($_) }))" }
}

# R17/R22/R23 pinned 403 at ad05db88. Keep that exact historical check
# independent of the equally strict live 409 check (local Git only).
function Get-B09Wire403 {
    $source = & git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $root show --no-textconv --no-ext-diff (Resolve-B09GitSrc $root 'ad05db88' 'EtgMultiplayerProtocol.cs')
    if ($LASTEXITCODE) { throw 'Missing local 403 protocol (ad05db88)' }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($source -join "`n")).GetRoot()
    $fields = foreach ($name in 'Revision','CompatibilityRevision') {
        $field = @($tree.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'WireProtocol' -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($field.Count -ne 1) { throw "Missing or ambiguous 403 $name" }
        $field[0].ToString()
    }
    "internal static class Wire403 { $($fields -join [char]10) }"
}

if ($B09Projection) {
    if ($MyInvocation.InvocationName -ne '.') { throw 'Dot-source the projection helpers' }
    return
}
$src = Get-TestInputPlainItem (Join-Path $root 'src')
$type = 'EtgMultiplayer.EtgMultiplayerPlugin'

# Bind external parameter types without game assemblies. Only the optional revision
# overlay is file-specific; all product lookups are by symbol across the partials.
$index = New-TestInputIndex -VirtualSource @(
    @{ Path = 'WaitSignatures.cs'; Text = 'namespace UnityEngine { public struct Vector3 {} } public class PlayerController {}' }
    foreach ($file in (Get-EtgmSourceFile $src.FullName)) {
        $path = (Get-TestInputPlainItem $file.FullName).FullName
        $text = if ($LifecycleRevision -and $file.Name -eq 'EtgMultiplayerLifecycle.cs') {
            $lines = git -C $root show --end-of-options (Resolve-B09GitSrc $root $LifecycleRevision $file.Name)
            if ($LASTEXITCODE) { throw "Cannot read ${LifecycleRevision}:$($file.Name)" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText($path) }
        @{ Path = $path; Text = $text }
    }
)

$fields = @(
    'PeerTimeout FloorLoadPeerTimeout MsgRoster rosterAnnouncements lastRosterRevision lastRosterEpoch'
    'leavingSession sessionFloorFollow slotLabels Magic MaxPeers PacketSize MsgHeartbeat namePresentation'
    'HeartbeatDatagramCountSize HeartbeatPingSize HeartbeatPingTableSize PingTableFlag PingUnknown PingReportInterval'
    'heartbeatPingTable heartbeatFallbackPacket GameplayHeartbeatInterval RttStaleMs reconnectWait'
    'pendingRemoteLeave RecoveryPersistSeconds'
    'FoyerLobbyInput coopPastDuelInputLocked seqPastInputLocked midRunHydrateLockedPlayer MidRunHydrateInput'
    'localRecoveryVitals ghostExploredRooms coopLives receivedCoopLifeRevision hasCoopLifeRevision'
    'coopLifeStaleSlots coopReviveRetries coopReviveCameraFeedback connectionState runFloorDifficulty'
    'sessionAdmission heartbeatIdentity identityAdmission midRunGhostWait midRunJoinWarpIntent terminalReplaySettlement settlementDisplay'
    'coopRecoveryInteraction heroSacrificeFlow cookieRevivalLease chestRevivalContext bossRevivalInvocation MsgPlayerState'
    'MsgCoopLife CoopLifeRecordSize RecoverySeconds'
    'LifePhaseAlive LifePhaseDowned LifePhaseReviving LifePhaseCancelled LifePhaseReviveCommitted LifePhaseRecovering'
    'LifeProfileNone LifeProfileDowned LifeProfileReviving LifeProfileRecovering'
    'LifeReasonNone LifeReasonCommitted LifeReasonRecovered LifeReasonFloorLoad LifeReasonMidRunWait'
) -split ' '
$methods = @(
    'BroadcastRoster ApplyRoster TickPeerMaintenance HandlePeerLeaveRequest EffectivePeerTimeout RemovePeerAndRetire'
    'ParticipantForSlot ParticipantSlotReserved EnsureIdentityAnnouncementNamespace'
    'BuildPacket WritePacketHeader NativeBreachReturnSignal SendHeartbeatBatch SendHeartbeatTo FillHeartbeatPacket NowStampMs'
    'NativePlayerInputReady HandleRemoteLeave TryConsumeRemoteLeave ShouldClearRunMidGameSave RetireSessionForMainMenu TickRemoteLeave ApplyHostDirectedGhostWait'
    'GetCoopLife SetLifePhase LifeIsDown BuildCoopLifePacket HandleCoopLife TickCoopLifecycle ApplyLocalCoopRevival'
    'SetLocalDowned SetLocalLifePhase SetLocalRecoveryStart SetLocalAliveAndClearRecoveryStart'
    'GetActiveFloorPlayerCount GetActiveFloorDifficultyRules ActiveReconnectWaitFloor'
) -split ' '
$legacyLife = $LifecycleRevision -and [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId(
    "F:$type.coopLifeRevision", $index.Compilation).Length
$scalarLife = $LifecycleRevision -and [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId(
    "F:$type.localDowned", $index.Compilation).Length
$ids = @(
    foreach ($field in $fields) {
        if ($scalarLife -and $field -ceq 'LifeReasonMidRunWait' -and
            ![Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId("F:$type.$field",$index.Compilation).Length) { continue }
        "F:$type.$field"
    }
    foreach ($alias in 'rosterRevision','pendingStartSeen','followLoadTimer','localGhostSpeed','activeFloorDifficultyRules') { "P:$type.$alias" }
    foreach ($ownerType in 'HeartbeatIdentityAnnouncementCore','MidRunGhostWaitFlagCore',
        'SettlementDisplayStateCore','HeroSacrificeFlowCore',
        'FriendshipCookieRevivalLeaseCore','CoopChestRevivalContextCore','BossRevivalInvocationCore') { "T:$type.$ownerType" }
    foreach ($alias in 'localSessionLeftNatively','lastSentIdentity','localMidRunGhostWaiting') { "P:$type.$alias" }
    if (!$legacyLife) {
        foreach ($alias in 'terminalSettlementPhase','settlementPending','settlementFinalized',
        'settlementVisible','nativeDeathPageOwnsSettlement','finalSettlementPacket','panelOpen','heroSacrificePlayer','heroSacrificeRoutine',
        'localHeroFinished','cookieRevivingPlayer','cookieRevival','chestRevivingPlayer','chestRevival','bossRevivingPlayer','bossRevival','coopChestMode') { "P:$type.$alias" }
    }
    "T:$type.LocalRecoveryVitalsCore"
    "T:$type.FloorWindowState"
    "P:$type.noticeClickBlockClock"
    if ($legacyLife) {
        "F:$type.coopLifeRevision"; "F:$type.coopLifeSendTimer"
    } else { "F:$type.coopLifeReplication"; "P:$type.localDownAnchor" }
    # A historical lifecycle overlay can still supply the original scalar fields.
    if ($scalarLife) {
        "F:$type.localDowned"
        "F:$type.localLifePhase"
        "F:$type.localRecoveryStart"
    } else {
        "F:$type.localLifeState"
        "P:$type.localDowned"
        "P:$type.localLifePhase"
        "P:$type.localRecoveryStart"
    }
    foreach ($view in 'identityAnnouncementWire','identityAnnouncements','retiredIdentityBindings','identityAnnouncementSequenceCore','identityRosterCore') { "P:$type.$view" }
    "T:$type.SessionWireBits"
    "T:$type.CoopLife"
    if (!$scalarLife -or [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId("T:$type.LifecycleWord",$index.Compilation).Length) {
        "T:$type.LifecycleWord"
    }
    if ($scalarLife -and [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId("F:$type.RescueDuration",$index.Compilation).Length) {
        "F:$type.RescueDuration"
    } else { "P:$type.RescueDuration" }
    foreach ($method in $methods) {
        if ($scalarLife -and $method -cin 'SetLocalDowned','SetLocalLifePhase','SetLocalRecoveryStart','SetLocalAliveAndClearRecoveryStart') { continue }
        (Get-TestMember -Index $index -TypeName $type -Kind Method -Name $method).Id
    }
)
# Lifecycle observes and accepts the real phase; the victory publishing/UI paths are outside the fixture.
$terminalPhase = New-TestProjection -Index $index -Prefix 'internal sealed class TerminalVictoryCoordinator {' -Suffix '}' -MemberIds @(
    'P:EtgMultiplayer.TerminalVictoryCoordinator.Phase'
    'M:EtgMultiplayer.TerminalVictoryCoordinator.AcceptLifecyclePhase(System.Byte)'
)
# The reconnect path calls EnsureNamespace through the real plugin adapter and shares its roster lease.
$admission = New-TestProjection -Index $index -Prefix 'internal static class IdentityAnnouncementAdmission {' -Suffix '}' -MemberIds @(
    'T:EtgMultiplayer.IdentityAnnouncementAdmission.State'
    'T:EtgMultiplayer.IdentityAnnouncementAdmission.IdentityAnnouncementSequenceCore'
    'M:EtgMultiplayer.IdentityAnnouncementAdmission.EnsureNamespace(EtgMultiplayer.IdentityAnnouncementAdmission.State,System.Guid,EtgMultiplayer.RosterAnnouncementLedgerCore)'
)
# Project the two name-presentation members the host reads, not the Unity outlines or drawing paths.
$nameState = New-TestProjection -Index $index -Prefix 'internal sealed class State {' -Suffix '}' -MemberIds @(
    'F:EtgMultiplayer.PlayerNamePresentation.State.NoticeClock'
)
$nameView = New-TestProjection -Index $index -Prefix 'internal static class PlayerNamePresentation {' -Suffix ($nameState.Code + '}') -MemberIds @(
    'F:EtgMultiplayer.PlayerNamePresentation.SlotLabels'
    'T:EtgMultiplayer.PlayerNamePresentation.NoticeClickBlockClockCore'
)
$shared = New-TestProjection -Index $index -Prefix 'using System.Globalization; using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer; using PlayerController = EtgMultiplayer.EtgMultiplayerPlugin.PlayerController;' -Suffix ((@($terminalPhase.Code, $admission.Code, $nameView.Code)) -join [Environment]::NewLine) -MemberIds @(
    'T:EtgMultiplayer.IdentityAnnouncementCursor'
    'T:EtgMultiplayer.ReconnectWait'
    'T:EtgMultiplayer.CoopRecoveryInteractionCore'
    'T:EtgMultiplayer.PendingRemoteLeave'
    'T:EtgMultiplayer.IdentityRosterCore'
    'T:EtgMultiplayer.EtgMultiplayerLocalLifeState'
    'T:EtgMultiplayer.EtgMultiplayerConnectionStateCore'
    'T:EtgMultiplayer.RosterAnnouncementLedgerCore'
    'T:EtgMultiplayer.SessionFloorFollowStateCore'
    'T:EtgMultiplayer.SessionAdmissionTransitionsCore'
    'T:EtgMultiplayer.MidRunJoinWarpIntentCore'
    'T:EtgMultiplayer.ScopedNativeIterator`1'
    'T:EtgMultiplayer.CoopLifeReplicationCore'
    'T:EtgMultiplayer.RunFloorDifficultySelectionCore'
    'T:EtgMultiplayer.LinkState'
    'T:EtgMultiplayer.ProjectileWire'
    'T:EtgMultiplayer.ReadinessPolicy'
    'T:EtgMultiplayer.DifficultyPresetId'
    'T:EtgMultiplayer.RunDifficultyRules'
    'T:EtgMultiplayerMod.DifficultyRewardsPolicy'
)

$validator = Get-B09PacketProjection $index @{ B01='MsgRoster' } -WholeOnly
# The wait implementation was promoted; project the real host interface stubs, not the unrelated Harmony code.
$waitHost = (Get-TestMember -Index $index -Id "F:$type.reconnectWait").Node.Parent
$hostMembers = @($waitHost.Members | Where-Object {
    $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'ReconnectWait.IHost'
})
$expectedHost = 'WaitClient','ActiveWaitFloor','WaitTargetDone','PrepareWaitInput','LockWaitInput','UnlockWaitInput',
    'AdvanceWaitRevision','BroadcastWaitDecision','DrawWaitOverlay'
if (Compare-Object $expectedHost $hostMembers.Identifier.ValueText -CaseSensitive) { throw 'ReconnectWait host interface projection changed' }
$product = New-TestProjection -Index $index -MemberIds $ids -Suffix ((@($validator) + @($hostMembers | ForEach-Object ToString)) -join "`n")

# Complete the external doubles in memory only. The field-rescue call uses the
# original fixture's restore counter and input/health effects, never a new receipt.
$adapters = @'
private EtgMultiplayerPlugin()
{
    var rules = RunDifficultyRules.CreateNormal();
    rules.ActiveFloorPlayerCount = MaxPeers + 1;
    runFloorDifficulty.ApplyAuthoritativeFloor(rules,true);
}
private void RestoreCoopPlayer(bool heal, bool fieldRescue)
{
    if (!heal || !fieldRescue) throw new InvalidOperationException("Expected ordinary field rescue");
    RestoreCoopPlayer(heal);
}
internal partial class Peer { public Guid incarnationId; }
internal sealed class FloorDescriptor { public int generation,lobbyMembers; public bool restart,resume; }
private void RetireCoinAnnounceWindow(Guid participant, Guid incarnation) {}
private void FlushRelayedPlayerPoseBatches() {}
private static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
private static class SaveManager { public static void DeleteCurrentSlotMidGameSave() { throw UnexpectedLeave(); } }
private void EndPersonalBook() { throw new InvalidOperationException("Unexpected personal book"); }
private void HandoffPersonalPause() { throw new InvalidOperationException("Unexpected personal pause"); }
private void ResetSequentialPastQueue() { throw UnexpectedLeave(); }
internal partial class PlayerController
{
    public RoomHandler CurrentRoom { get { throw UnexpectedMidRunJoin(); } }
    public void ForceChangeRoom(RoomHandler room) { throw UnexpectedMidRunJoin(); }
}
private partial class GameManager
{
    public CameraController MainCameraController { get { throw UnexpectedMidRunJoin(); } }
}
private class CameraController { public void ForceToPlayerPosition(PlayerController p) { throw UnexpectedMidRunJoin(); } }
private static float ResolveValidGhostSpeed(float speed,PlayerController p) { throw UnexpectedMidRunJoin(); }
private static float ComputeLocalGhostSpeed(PlayerController p) { throw UnexpectedMidRunJoin(); }
private void ShowGhostRoom(RoomHandler room, PlayerController p, bool restoring) { throw UnexpectedMidRunJoin(); }
'@
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReconnectWaitTests.cs'))
$fixture = $fixture.Replace('private sealed class Peer ', 'internal sealed class Peer ').Replace('private struct PeerHandle ', 'internal struct PeerHandle ').
    Replace('using System;', 'using System; using PeerHandle = EtgMultiplayer.EtgMultiplayerPlugin.PeerHandle;').
    Replace('public partial class EtgMultiplayerPlugin', 'public partial class EtgMultiplayerPlugin : ReconnectWait.IHost').
    Replace('private sealed class PlayerController', 'internal sealed class PlayerController').
    Replace('private enum PlayerInputState', 'internal enum PlayerInputState').Replace('private enum ColliderType', 'internal enum ColliderType').
    Replace('private class Body', 'internal class Body').Replace('private class Health', 'internal class Health')
$fixture = $fixture -creplace '\bclass (Peer|PlayerController|GameManager)\b', 'partial class $1'
# Keep the original scenario and its negative native doubles. Read their state
# through the same owners the extracted production methods now write.
$fixture = $fixture.Replace('using System;', 'using System; using System.Collections;').
    Replace('rosterRevision++;','rosterAnnouncements.AdvanceMembershipRevision();').
    Replace('mySlot,lastSentIdentity=255,lobbyLoadMembers','mySlot,lobbyLoadMembers').
    Replace('private class IdentityAnnouncementCursor {}','').
    Replace('private readonly IdentityAnnouncementCursor[] identityAnnouncements=new IdentityAnnouncementCursor[4]; private readonly uint[] retiredIdentityBindings=new uint[4];','').
    Replace('identityAnnouncementWire,wireSessionId','wireSessionId').
    Replace('identityAnnouncementSequence,sessionEpoch','sessionEpoch').
    Replace('clientHostResumeRequired,localSessionLeftNatively,pendingFoyerRestart','clientHostResumeRequired,pendingFoyerRestart').
    Replace('private float noticeClickBlockUntil,peerAnnounceTimer;', '').
    Replace('private bool reopenNetworkMenuAfterLeave;', '').
    Replace('localSessionLeftNatively=true;', 'sessionFloorFollow.SilenceNativeLeave();').
    Replace('private bool localMidRunGhostWaiting,clientHotJoinWarpPending;', 'private bool clientHotJoinWarpPending { get { return midRunJoinWarpIntent.Pending; } }')
$fixture = $fixture -creplace 'private object (RunHeroSacrifice|RunCookieRevival|RunChestRevival|RunBossRevival)\(', 'private IEnumerator $1('
if ($legacyLife) {
    # Current host-directed input shares the old lifecycle's down anchor; both see the same object.
    $adapters += 'private readonly CoopLifeReplicationCore coopLifeReplication = new CoopLifeReplicationCore();'
    $fixture = $fixture.Replace('private Vector2 localDownAnchor;', 'private Vector2 localDownAnchor { get { return coopLifeReplication.DownAnchor; } set { coopLifeReplication.AnchorDownedPlayerAt(value); } }')
} else {
    $fixture = $fixture.Replace('gameOverRequested,settlementPending,settlementFinalized,settlementVisible,lobbyGameplayBegun','gameOverRequested,lobbyGameplayBegun').
        Replace('coopChestMode,panelOpen,ClientEndingReplayRequired,victorySettlementRequested,nativeDeathPageOwnsSettlement,localHeroFinished','ClientEndingReplayRequired,victorySettlementRequested').
        Replace('private byte terminalSettlementPhase; private byte[] finalSettlementPacket; private object gunSoulReset,heroSacrificeRoutine,cookieRevival,chestRevival,bossRevival;', 'private object gunSoulReset;').
        Replace('private PlayerController heroSacrificePlayer,cookieRevivingPlayer,chestRevivingPlayer,bossRevivingPlayer,coopProtectedPlayer;', 'private PlayerController coopProtectedPlayer;').
        Replace('coopChestMode=enabled;', 'chestRevivalContext.ChangeMode(enabled);').
        Replace('private Vector2 localDownAnchor;', '')
}
if ($scalarLife) {
    # Historical snapshots stored these values as raw fields. The modern test drives
    # them through setters, but the historical HandleCoopLife body is not rewritten.
    $adapters += 'private void SetLocalDowned(bool value) { localDowned=value; } private void SetLocalLifePhase(byte phase) { localLifePhase=phase; } private void SetLocalRecoveryStart(float at) { localRecoveryStart=at; }'
    $currentLife = @((Get-EtgmSourceFile $src.FullName).Where({ $_.Name -ceq 'EtgMultiplayerLifecycle.cs' }))
    if ($currentLife.Count -ne 1) { throw 'Expected one current lifecycle source' }
    $currentIndex = New-TestInputIndex -SourceFiles @($currentLife[0].FullName)
    $adapters += (Get-TestMember -Index $currentIndex -Id "M:$type.SetLocalAliveAndClearRecoveryStart").Source
    if ("F:$type.LifeReasonMidRunWait" -notin $ids) {
        # The current ghost-wait input still references its current reason, not a reason admitted by the old validator.
        $adapters += (Get-TestMember -Index $currentIndex -Id "F:$type.LifeReasonMidRunWait").Source
    }
}
$code = $fixture.Replace('/* PRODUCT */', $product.Code + "`n" + $adapters).Replace('/* SHARED */', $shared.Code)
Add-Type -TypeDefinition $code -CompilerOptions ($product.CompilerOptions + '/nowarn:0649,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
