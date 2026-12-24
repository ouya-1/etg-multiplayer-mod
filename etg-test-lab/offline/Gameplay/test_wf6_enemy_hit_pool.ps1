#requires -Version 7.0
# Offline only. Compile production members and an isolated synchronous transport
# in memory, with no game assemblies, project build, Git baseline or output files.
param([switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

# Shared by the four B10 combat fixtures. Select live entry rules before B12,
# then the actually linked domain rule once B12 replaces the entry switches.
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
function Get-B10RouteTokens($node) {
    ($node.DescendantTokens() | ForEach-Object Text) -join [char]31
}
function Get-B10DispatchArms($expr) {
    if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and $expr.OperatorToken.Text -ceq '||') {
        Get-B10DispatchArms $expr.Left
        Get-B10DispatchArms $expr.Right
    } else { $expr }
}
function Test-B10CombatRoute([hashtable]$nodes) {
    # Verify both plugin entries against executable syntax, never comments or
    # an unreachable forwarding call that happens to contain the right text.
    $bodies = [ordered]@{
        Whole = '{ return IsCompletePacketCore(data, 0, data == null ? 0 : data.Length, PacketEntry.Whole); }'
        WholeBridge = '{ return global::EtgMultiplayer.PacketValidationDispatcher.IsCompletePacketCore(data, offset, length, entry); }'
        ShapeBridge = '{ return global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketShape(data, offset, length, opcode, out valid); }'
        WholeDispatch = '{ byte opcode; bool valid; return TryReadPacketOpcode(data, offset, length, out opcode) && TryValidatePacketCore(data, offset, length, opcode, entry, out valid) && valid; }'
        ShapeDispatch = '{ return TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Shape, out valid); }'
    }
    foreach ($role in $nodes.Keys) {
        $flags = @($nodes[$role].Modifiers | ForEach-Object Text)
        $visibility = if ($role -cin 'Whole','WholeBridge','ShapeBridge') { 'private' } else { 'internal' }
        if ($null -eq $nodes[$role].Body -or $nodes[$role].ReturnType.ToString() -cne 'bool' -or
            $visibility -cnotin $flags -or 'static' -cnotin $flags) { throw "B10 route: wrong ABI at $role" }
    }
    foreach ($role in $bodies.Keys) {
        $expected = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement($bodies[$role])
        if ((Get-B10RouteTokens $nodes[$role].Body) -cne (Get-B10RouteTokens $expected)) {
            throw "B10 route: disconnected or altered $role"
        }
    }
    $stmts = @($nodes.Core.Body.Statements)
    if ($stmts.Count -ne 1 -or $stmts[0] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]) {
        throw 'B10 route: dispatcher must return the actual ownership chain'
    }
    $arms = @(Get-B10DispatchArms $stmts[0].Expression)
    $combat = @($arms | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'CombatPacketRules.TryValidate'
    })
    $expectedCombat = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseExpression(
        'CombatPacketRules.TryValidate(data, offset, length, opcode, entry == PacketEntry.Whole, entry == PacketEntry.Shape, out valid)')
    if (@($arms | Where-Object { $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] }).Count -or
        $combat.Count -ne 1 -or (Get-B10RouteTokens $combat[0]) -cne (Get-B10RouteTokens $expectedCombat)) {
        throw 'B10 route: combat must be an active ownership arm with exact Whole/Shape flags'
    }
}
function Test-B10CombatRouteNegatives([hashtable]$nodes) {
    $changes = @(
        @('Whole', 'PacketEntry.Whole', 'PacketEntry.Slice'),
        @('WholeBridge', 'return global::EtgMultiplayer.PacketValidationDispatcher.IsCompletePacketCore(data, offset, length, entry);',
          'return false; /* global::EtgMultiplayer.PacketValidationDispatcher.IsCompletePacketCore(data, offset, length, entry); */'),
        @('ShapeBridge', 'global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketShape', 'TryValidatePacketShape'),
        @('ShapeDispatch', 'PacketEntry.Shape', 'PacketEntry.Whole'),
        @('Core', 'entry == PacketEntry.Shape', 'entry == PacketEntry.Slice'),
        @('Core', 'return PacketPlayer.TryValidate', 'return true || PacketPlayer.TryValidate')
    )
    foreach ($change in $changes) {
        $role,$old,$new = $change
        $text = $nodes[$role].ToString()
        $at = $text.IndexOf($old, [StringComparison]::Ordinal)
        if ($at -lt 0 -or $at -ne $text.LastIndexOf($old, [StringComparison]::Ordinal)) {
            throw "B10 negative control no longer binds: $role / $old"
        }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class B10Mutant {' + $text.Replace($old,$new) + '}')
        if ($tree.GetRoot().ContainsDiagnostics) { throw "B10 negative control is not valid syntax: $role" }
        $mutant = $nodes.Clone()
        $mutant[$role] = $tree.GetRoot().Members[0].Members[0]
        $rejected = $false
        try { Test-B10CombatRoute $mutant }
        catch {
            if ($_.Exception.Message -notlike 'B10 route:*') { throw }
            $rejected = $true
        }
        if (!$rejected) { throw "B10 route negative control accepted: $role / $old" }
    }
    $changes.Count
}
function Get-B10CombatProjection($index, [int]$opcode) {
    $method = @{Index=$index; TypeName='EtgMultiplayer.EtgMultiplayerPlugin'; Kind='Method'}
    $whole = Get-TestMember @method -Name IsCompletePacket -ParameterTypes 'System.Byte[]'
    $wholeSwitch = @($whole.Node.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] -and $_.Expression.ToString() -ceq 'data[4]'
    })
    if ($wholeSwitch.Count -gt 1) { throw 'Ambiguous Whole switch' }
    $shapeName = switch ($opcode) { 0x20 {'TryValidateLowWorldRange'} 0x21 {'TryValidateSimplePacketRange'} 0x30 {'TryValidatePacketShape'} default {throw "Unsupported B10 opcode $opcode"} }
    if ($wholeSwitch.Count -eq 1) {
        $legacy = Get-TestMember @method -Name $shapeName -ParameterTypes 'System.Byte[]','System.Int32','System.Int32','System.Byte','System.Boolean' -RefKinds None,None,None,None,Out
        $a = @(Get-PacketOuterCases $index $whole 'data[4]' | Where-Object Opcode -eq $opcode)
        $b = @(Get-PacketOuterCases $index $legacy | Where-Object Opcode -eq $opcode)
        if ($a.Count -ne 1 -or $b.Count -ne 1) { throw "Missing or ambiguous legacy combat opcode $opcode" }
        $hit = if($opcode -eq 0x20) {(Get-TestMember @method -Name IsCompleteLowEnemyHit -ParameterTypes 'System.Byte[]','System.Int32','System.Int32').Source}
        return [pscustomobject]@{Whole=$a[0].Section; Shape=$b[0].Section; Hit=$hit; Domain=$false}
    }
    $dispatcher = @{Index=$index; TypeName='EtgMultiplayer.PacketValidationDispatcher'; Kind='Method'}
    $range = 'System.Byte[]','System.Int32','System.Int32'
    $entryKind = 'EtgMultiplayer.PacketEntry'
    $wholeArgs = $range + $entryKind
    $shapeArgs = $range + 'System.Byte' + 'System.Boolean'
    $coreArgs = $range + 'System.Byte' + $entryKind + 'System.Boolean'
    $nodes = @{
        Whole = $whole.Node
        WholeBridge = (Get-TestMember @method -Name IsCompletePacketCore -ParameterTypes $wholeArgs -RefKinds None,None,None,None).Node
        ShapeBridge = (Get-TestMember @method -Name TryValidatePacketShape -ParameterTypes $shapeArgs -RefKinds None,None,None,None,Out).Node
        WholeDispatch = (Get-TestMember @dispatcher -Name IsCompletePacketCore -ParameterTypes $wholeArgs -RefKinds None,None,None,None).Node
        ShapeDispatch = (Get-TestMember @dispatcher -Name TryValidatePacketShape -ParameterTypes $shapeArgs -RefKinds None,None,None,None,Out).Node
        Core = (Get-TestMember @dispatcher -Name TryValidatePacketCore -ParameterTypes $coreArgs -RefKinds None,None,None,None,None,Out).Node
    }
    Test-B10CombatRoute $nodes
    $routeNegatives = Test-B10CombatRouteNegatives $nodes
    $rules = 'EtgMultiplayer.CombatPacketRules'
    $ruleQuery = @{
        Index=$index; TypeName=$rules; Kind='Method'; Name='TryValidate'
        ParameterTypes=($range + 'System.Byte' + 'System.Boolean' + 'System.Boolean' + 'System.Boolean')
        RefKinds='None','None','None','None','None','None','Out'
    }
    $domain = Get-TestMember @ruleQuery
    $ruleFlags = @($domain.Node.Modifiers | ForEach-Object Text)
    if ($domain.Node.ReturnType.ToString() -cne 'bool' -or 'internal' -cnotin $ruleFlags -or 'static' -cnotin $ruleFlags) {
        throw 'B10 route: wrong ABI at CombatPacketRules.TryValidate'
    }
    $selected = @(Get-PacketOuterCases $index $domain | Where-Object Opcode -eq $opcode)
    if ($selected.Count -ne 1) { throw "Missing or ambiguous domain combat opcode $opcode" }
    $hit = if ($opcode -eq 0x20) {
        $handler = Get-TestMember -Index $index -TypeName $rules -Kind Method -Name IsCompleteEnemyHit -ParameterTypes 'System.Byte[]','System.Int32','System.Int32'
        ($handler.Source.Replace('IsCompleteEnemyHit(', 'IsCompleteLowEnemyHit(').
            Replace('PacketInput.Slice(data, offset, length)', 'new PacketSlice(data, offset, length)').
            Replace('Port.EnemyHit','EnemyHit'))
    }
    [pscustomobject]@{Whole=$selected[0].Section; Shape=$selected[0].Section; Hit=$hit; Domain=$true; RouteNegatives=$routeNegatives}
}
if ($ProjectionOnly) { return }
$src = Join-Path $PSScriptRoot '../../../src'
function Source([string]$suffix) {
    Get-Content -Raw -LiteralPath (Resolve-GameplaySourceLeaf $src "EtgMultiplayer$suffix.cs")
}
function Section($text, $left, $right) {
    $first = $text.IndexOf($left, [StringComparison]::Ordinal)
    if ($first -lt 0) { throw "Missing $left" }
    $last = $text.IndexOf($right, $first, [StringComparison]::Ordinal)
    if ($last -le $first) { throw "Missing $right" }
    $text.Substring($first, $last - $first)
}
function One($text, $pattern) {
    $items = [regex]::Matches($text, $pattern)
    if ($items.Count -ne 1) { throw "Missing or ambiguous production member: $pattern" }
    $items[0].Value
}
function Method($text, $name) {
    One $text "(?ms)^        (?:private|public) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}"
}
function Field($text, $name) {
    One $text "(?m)^        private [^=;{}\r\n]* $name(?:\s*=[^;{}\r\n]*)?;"
}
$combat = Source Combat
$world = Source World
$punch = Source PunchoutStars
$protocol = Source Protocol
$mod = Source Mod
$devolver = Source Devolver
$wolf = Source WolfHits
$explosion = Source PlayerExplosionDamage
$freeze = Source FreezeHits
$session = Source Session
$reconnect = Source Reconnect
$resetSources = @($combat,(Source ModEnemyLifecycle),$session,$reconnect)
$resetSteps = @('ClearPendingEnemyHits();','RunCleanupStepIsolated(cleanupPhase, "ClearPendingEnemyHits", ClearPendingEnemyHits);')
foreach ($i in 0..3) {
    $source = $resetSources[$i]
    $direct = [regex]::Matches($source,[regex]::Escape($resetSteps[0])).Count
    $guarded = [regex]::Matches($source,[regex]::Escape($resetSteps[1])).Count
    if ($source.Contains('pendingEnemyHits.Clear(') -or $direct -ne @(1,1,1,0)[$i] -or
        $guarded -ne @(0,0,1,1)[$i]) { throw "Unsafe reset site: $i" }
}
if (!$session.Contains('DispatchClientWorldPacket(data, from)') -or
    !$world.Contains('DispatchClientWorldPacket(inner, source)')) {
    throw 'ACK dispatch missing'
}
$wire = @(
    One (Source EnemyHitBatchAckWire) '(?ms)^    internal static class EnemyHitBatchAckWire\r?\n    \{.*?^    \}'
    foreach ($name in 'WireProtocol','WireEnvelope','EnvelopeCodec') {
        One $protocol "(?ms)^    public (?:static class|struct) $name\r?\n    \{.*?^    \}"
    }
) -join [Environment]::NewLine
$members = @(
    'internal sealed class KillSynergyCollision { [ThreadStatic] internal static KillSynergyCollision current; internal bool beam; internal int enemy; internal HitTicket hit; }'
    Method (Source StatusMorphKillSynergies) NoteKillSynergyHitPublished
    foreach ($name in 'MsgEnemyHit','MsgEnemyHitAck','pendingEnemyHits','pendingEnemyHitsDroppedNoSession',
             'EnemyHitGlitter','EnemyHitCorpse') { Field $combat $name }
    Section $combat '        private const int HitCapacity =' '        // Allowance for this frame'
    Section $combat '        private void QueueEnemyHit(' '        private struct CollectedHitAck'
    Section $combat '        private void FlushInitialHits(' '        private string RemoteHitSource('
    foreach ($name in 'BuildHitAck','HandleEnemyHitAck','EncodeEnemyHitEffects','TryReadEnemyHitEffects') { Method $combat $name }
    foreach ($coreName in 'CombatHitScopeCore','CombatReplicationProgressCore','EnemyReplicaRecoveryCore') {
        $coreSource = Source $coreName
        (One $coreSource '(?ms)^namespace EtgMultiplayer\s*\{(.*)\}\s*$') -replace '(?ms)^namespace EtgMultiplayer\s*\{(.*)\}\s*$','$1'
    }
    Field $combat 'combatHitScope'
    Field $combat 'combatProgress'
    One $combat '(?m)^        private uint nextHitSequence \{ get \{ return combatProgress\.HitSequence; \} \}'
    foreach ($name in 'envelopeBorrowBuffers','hitReceiveDepth','nestedHitReceive','enemyReplicaRecovery') {
        Field $world $name
    }
    foreach ($name in 'WrapWithScope','TryWrapWorldPacketInto','WrapWorldPacket','CurrentWorldFloor',
             'IsWorldSessionEnvelopeReady','SendWorldPacket','BorrowEnvelopeInnerBuffer','DispatchClientWorldPacket') {
        Method $world $name
    }
    foreach ($name in 'PunchoutGunId','PunchoutAckRingSize','punchoutHooked','punchoutAckDelivered',
             'punchoutAckMissed','punchoutAckDedup','punchoutAckNotFatal','punchoutAckUnavailable','punchoutAckErrors',
             'punchoutAckRingSeq','punchoutAckRingEpoch','punchoutAckRingCursor','punchoutHandleEnemyHit',
             'punchoutDeliver','PunchoutLogLimit','PunchoutLogSeconds','punchoutLogAt','punchoutLogCount') {
        Field $punch $name
    }
    foreach ($name in 'PunchoutHitAckPrefix','ObservePunchoutAck','BindPunchoutHandler','ConfirmPunchoutHit',
             'PunchoutAckSeen','PunchoutLog') { Method $punch $name }
    foreach ($name in 'EnemyHitDevolver','devolverScope') { Field $devolver $name }
    foreach ($name in 'EnemyHitWolf','wolfHitScope') { Field $wolf $name }
    Field (Source Blanks) MsgBlankAck
    Method $mod BuildPacket
    Method $mod WritePacketHeader
    Field $explosion EnemyHitNativePlayerExplosion
    Field $freeze EnemyHitFreeze
    Field $freeze DirectGunStatus
    foreach ($name in 'ShouldHoldDevolverHit','HoldDevolverHit','FinishHeldHits','DevolverScopeFinalizer','DevolverHitPacketValid') {
        Method $devolver $name
    }
    One $devolver '(?ms)^        private sealed class DevolverHit\r?\n.*?^        \}'
    One $freeze '(?ms)^        private sealed class FreezeHitAction\r?\n.*?^        \}'
    foreach ($name in 'ShouldHoldWolfHit','HoldWolfHit','WolfHitFinalizer') { Method $wolf $name }
    foreach ($name in 'ShouldHoldPlayerExplosionHit','HoldPlayerExplosionHit','PlayerExplosionMoveNextFinalizer') {
        Method $explosion $name
    }
    foreach ($name in 'BuildFreezeHitPacket','FreezeHitPacketValid') { Method $freeze $name }
) -join [Environment]::NewLine
$packetIndex = New-PacketDomainIndex
$projection = Get-B10CombatProjection $packetIndex 0x20
$shape = $projection.Whole.ToString()
if ($projection.Domain) {
    if ($shape -notmatch 'valid = IsCompleteEnemyHit\(data, offset, length\);') { throw 'Domain single-hit validator changed' }
    $shape = 'case MsgEnemyHit: return IsCompleteLowEnemyHit(data, 0, data.Length);'
    $members += [Environment]::NewLine + $projection.Hit
    $members += [Environment]::NewLine + (Get-HitBatchProjection $packetIndex)
}
$code = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../Networking/EnemyHitPoolTests.cs')
$code = $code.Replace('// PRODUCTION_WIRE', $wire).Replace('// PRODUCTION_MEMBERS', $members).Replace('// PRODUCTION_SHAPE', $shape)
$sliceSource = Source PacketSlice
$code += [Environment]::NewLine + (One $sliceSource '(?ms)^namespace EtgMultiplayer\s*\{.*\}\s*$')
$compileErrors = @()
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414,0169' -ErrorAction Continue -ErrorVariable compileErrors
if ($compileErrors.Count) { throw 'WF6 C#5 projection failed' }
[EnemyHitPoolTests]::Run()
if ($projection.Domain) { "WF6 packet route: Whole + Shape; rejected $($projection.RouteNegatives) mutations" }
