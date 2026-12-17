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

$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1')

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
            foreach ($name in $Targets[$id]) {
                $row = @($cases | Where-Object Name -CEQ $name)
                if ($row.Count -ne 1 -or $row[0].Opcode -notin $mapped) { throw "Missing or misplaced $id $name" }
                $names += $name
                $ops += $row[0].Opcode
            }
            $domain = $validator.Node.Parent.Identifier.ValueText
            $domains += $domain
            $node = Select-B09Cases $validator $Targets[$id]
            "private static class $domain { $node }"
        }
    )
    $inputMethods = @()
    if ($Targets.B02 -or $Targets.B05) { $inputMethods += 'Slice' }
    if ($ControlSlice) { $inputMethods += 'Exact' }
    if ($inputMethods.Count) {
        $pieces += 'private static class PacketInput {'
        foreach ($name in $inputMethods) {
            $pieces += (Get-TestMember -Index $Index -TypeName "$type+PacketInput" -Kind Method -Name $name).Source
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
        while ($pending.Count) {
            $method = $pending.Dequeue()
            if ($seen[$method.Id]) { continue }
            $seen[$method.Id] = $true
            $pieces += $method.Source
            foreach ($call in $method.Node.DescendantNodes()) {
                if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
                if ($call.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) {
                    $name = $call.Expression.Identifier.ValueText
                    $pending.Enqueue((Get-TestMember -Index $Index -TypeName $type -Kind Method -Name $name))
                }
            }
        }
        # Excluded domains have no selected labels in this narrowly scoped fixture.
        foreach ($id in 'B01','B02','B03','B04','B05','B06') {
            if ($Targets.ContainsKey($id)) { continue }
            $other = Get-PacketDomainValidator $Index $id
            $domain = $other.Node.Parent.Identifier.ValueText
            $pieces += "private static class $domain { internal static bool TryValidate(byte[] data,int offset,int length,byte opcode,PacketEntry entry,out bool valid){valid=false;return false;} }"
        }
    }
    $pieces -join "`n"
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
    'PeerTimeout FloorLoadPeerTimeout MsgRoster rosterRevision lastRosterRevision lastRosterEpoch hasRosterRevision'
    'leavingSession pendingStartSeen followLoadTimer slotLabels Magic MaxPeers PacketSize MsgHeartbeat'
    'HeartbeatDatagramCountSize HeartbeatPingSize HeartbeatPingTableSize PingTableFlag PingUnknown PingReportInterval'
    'heartbeatPingTable heartbeatFallbackPacket GameplayHeartbeatInterval RttStaleMs reconnectWait'
    'remoteLeavePending remoteLeaveWire remoteLeaveEpoch remoteLeaveSource remoteLeavePeer remoteLeaveRetryAt RecoveryPersistSeconds'
    'FoyerLobbyInput coopPastDuelInputLocked seqPastInputLocked midRunHydrateLockedPlayer MidRunHydrateInput'
    'localGhostSpeed ghostExploredRooms coopLives coopLifeSendTimer coopLifeRevision receivedCoopLifeRevision hasCoopLifeRevision'
    'coopLifeStaleSlots coopReviveRetries coopReviveCameraFeedback connectionState activeFloorDifficultyRules'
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
    'GetActiveFloorPlayerCount GetActiveFloorDifficultyRules'
) -split ' '
$ids = @(
    foreach ($field in $fields) { "F:$type.$field" }
    # A historical lifecycle overlay can still supply the original scalar fields.
    if ($LifecycleRevision -and [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId(
        "F:$type.localDowned", $index.Compilation).Length) {
        "F:$type.localDowned"
        "F:$type.localLifePhase"
        "F:$type.localRecoveryStart"
    } else {
        "F:$type.localLifeState"
        "P:$type.localDowned"
        "P:$type.localLifePhase"
        "P:$type.localRecoveryStart"
    }
    "T:$type.IdentityRosterCore"
    "F:$type.identityRosterCore"
    "T:$type.ReconnectWait"
    "T:$type.SessionWireBits"
    "T:$type.CoopLife"
    "T:$type.LifecycleWord"
    "P:$type.RescueDuration"
    foreach ($method in $methods) {
        (Get-TestMember -Index $index -TypeName $type -Kind Method -Name $method).Id
    }
)
$shared = New-TestProjection -Index $index -Prefix 'using System.Globalization;' -MemberIds @(
    'T:EtgMultiplayer.EtgMultiplayerLocalLifeState'
    'T:EtgMultiplayer.EtgMultiplayerConnectionStateCore'
    'T:EtgMultiplayer.LinkState'
    'T:EtgMultiplayer.ProjectileWire'
    'T:EtgMultiplayer.ReadinessPolicy'
    'T:EtgMultiplayer.DifficultyPresetId'
    'T:EtgMultiplayer.RunDifficultyRules'
    'T:EtgMultiplayerMod.DifficultyRewardsPolicy'
)

$validator = Get-B09PacketProjection $index @{ B01='MsgRoster' } -WholeOnly
$product = New-TestProjection -Index $index -MemberIds $ids -Suffix $validator

# Complete the external doubles in memory only. The field-rescue call uses the
# original fixture's restore counter and input/health effects, never a new receipt.
$adapters = @'
private EtgMultiplayerPlugin()
{
    activeFloorDifficultyRules = RunDifficultyRules.CreateNormal();
    activeFloorDifficultyRules.ActiveFloorPlayerCount = MaxPeers + 1;
}
private void RestoreCoopPlayer(bool heal, bool fieldRescue)
{
    if (!heal || !fieldRescue) throw new InvalidOperationException("Expected ordinary field rescue");
    RestoreCoopPlayer(heal);
}
private partial class Peer { public Guid incarnationId; }
private void RetireCoinAnnounceWindow(Guid participant, Guid incarnation) {}
private void FlushRelayedPlayerPoseBatches() {}
private static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
private static class SaveManager { public static void DeleteCurrentSlotMidGameSave() { throw UnexpectedLeave(); } }
private void EndPersonalBook() { throw new InvalidOperationException("Unexpected personal book"); }
private void HandoffPersonalPause() { throw new InvalidOperationException("Unexpected personal pause"); }
private void ResetSequentialPastQueue() { throw UnexpectedLeave(); }
private partial class PlayerController
{
    public RoomHandler CurrentRoom { get { throw UnexpectedMidRunJoin(); } }
    public void ForceChangeRoom(RoomHandler room) { throw UnexpectedMidRunJoin(); }
}
private partial class GameManager
{
    public CameraController MainCameraController { get { throw UnexpectedMidRunJoin(); } }
}
private class CameraController { public void ForceToPlayerPosition(PlayerController p) { throw UnexpectedMidRunJoin(); } }
private float ComputeLocalGhostSpeed(PlayerController p) { throw UnexpectedMidRunJoin(); }
private void ShowGhostRoom(RoomHandler room, PlayerController p, bool restoring) { throw UnexpectedMidRunJoin(); }
'@
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReconnectWaitTests.cs'))
$fixture = $fixture -creplace '\bclass (Peer|PlayerController|GameManager)\b', 'partial class $1'
$code = $fixture.Replace('/* PRODUCT */', $product.Code + "`n" + $adapters).Replace('/* SHARED */', $shared.Code)
Add-Type -TypeDefinition $code -CompilerOptions ($product.CompilerOptions + '/nowarn:0649,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
