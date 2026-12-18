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
function Get-B10CombatProjection($index, [int]$opcode) {
    $method = @{Index=$index; TypeName='EtgMultiplayer.EtgMultiplayerPlugin'; Kind='Method'}
    $whole = Get-TestMember @method -Name IsCompletePacket -ParameterTypes 'System.Byte[]'
    $wholeSwitch = @($whole.Node.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] -and $_.Expression.ToString() -ceq 'data[4]'
    })
    if ($wholeSwitch.Count -gt 1) { throw 'Ambiguous Whole switch' }
    $shapeName = switch ($opcode) { 0x20 {'TryValidateLowWorldRange'} 0x21 {'TryValidateSimplePacketRange'} 0x30 {'TryValidatePacketShape'} default {throw "Unsupported B10 opcode $opcode"} }
    $shape = Get-TestMember @method -Name TryValidatePacketShape -ParameterTypes 'System.Byte[]','System.Int32','System.Int32','System.Byte','System.Boolean' -RefKinds None,None,None,None,Out
    if ($wholeSwitch.Count -eq 1) {
        $legacy = Get-TestMember @method -Name $shapeName -ParameterTypes 'System.Byte[]','System.Int32','System.Int32','System.Byte','System.Boolean' -RefKinds None,None,None,None,Out
        $a = @(Get-PacketOuterCases $index $whole 'data[4]' | Where-Object Opcode -eq $opcode)
        $b = @(Get-PacketOuterCases $index $legacy | Where-Object Opcode -eq $opcode)
        if ($a.Count -ne 1 -or $b.Count -ne 1) { throw "Missing or ambiguous legacy combat opcode $opcode" }
        $hit = if($opcode -eq 0x20) {(Get-TestMember @method -Name IsCompleteLowEnemyHit -ParameterTypes 'System.Byte[]','System.Int32','System.Int32').Source}
        return [pscustomobject]@{Whole=$a[0].Section; Shape=$b[0].Section; Hit=$hit; Domain=$false}
    }
    $routeMethods = @($index.Compilation.SyntaxTrees | Where-Object {
        [IO.Path]::GetFileName($_.FilePath) -in 'EtgMultiplayerMod.cs','EtgMultiplayerPacketValidation.cs'
    } | ForEach-Object {$_.GetRoot().DescendantNodes()} | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
    })
    function HasCombatRoute($start, [string]$entry) {
        $seen = [Collections.Generic.HashSet[string]]::new()
        $todo = [Collections.Generic.Queue[object]]::new()
        $todo.Enqueue($start)
        $found = $false; $entrySeen = $false
        while($todo.Count) {
            $node = $todo.Dequeue()
            if(!$seen.Add($node.Identifier.ValueText+'/'+$node.ParameterList.Parameters.Count)){continue}
            $entrySeen = $entrySeen -or $node.ToString().Contains("PacketEntry.$entry")
            foreach($call in $node.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]}) {
                $callee = $call.Expression.ToString()
                if($callee -ceq 'PacketCombat.TryValidate'){$found=$true;continue}
                if($callee -cnotmatch '^[A-Za-z_]\w*$'){continue}
                $next=@($routeMethods | Where-Object {$_.Identifier.ValueText -ceq $callee -and $_.ParameterList.Parameters.Count -eq $call.ArgumentList.Arguments.Count})
                if($next.Count -eq 1){$todo.Enqueue($next[0])}
            }
        }
        $found -and $entrySeen
    }
    if (!(HasCombatRoute $whole.Node Whole) -or !(HasCombatRoute $shape.Node Shape)) { throw 'Six-domain combat dispatch is not connected to both entries' }
    $domain = Get-PacketDomainValidator $index B03
    $selected = @(Get-PacketOuterCases $index $domain | Where-Object Opcode -eq $opcode)
    if ($selected.Count -ne 1) { throw "Missing or ambiguous domain combat opcode $opcode" }
    $hit = if ($opcode -eq 0x20) {
        (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin+PacketCombat' -Kind Method -Name IsCompleteEnemyHit -ParameterTypes 'System.Byte[]','System.Int32','System.Int32').Source.
            Replace('IsCompleteEnemyHit(', 'IsCompleteLowEnemyHit(').Replace('PacketInput.Slice(data, offset, length)', 'new PacketSlice(data, offset, length)')
    }
    [pscustomobject]@{Whole=$selected[0].Section; Shape=$selected[0].Section; Hit=$hit; Domain=$true}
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
foreach ($source in @($combat,(Source ModEnemyLifecycle),$session,$reconnect)) {
    $count = if ($source -ceq $session) { 2 } else { 1 }
    if ($source.Contains('pendingEnemyHits.Clear(') -or
        [regex]::Matches($source,'\bClearPendingEnemyHits\(\);').Count -ne $count) { throw 'Unsafe reset site' }
}
if (!$session.Contains('DispatchClientWorldPacket(data, from)') -or
    !$world.Contains('DispatchClientWorldPacket(inner, source)') -or
    !$world.Contains('type == WireProtocol.MsgEnemyHitBatch || type == WireProtocol.MsgEnemyHitBatchAck')) {
    throw 'ACK dispatch or batch whitelist missing'
}
$wire = @(
    foreach ($name in 'WireProtocol','WireEnvelope','EnvelopeCodec') {
        One $protocol "(?ms)^    public (?:static class|struct) $name\r?\n    \{.*?^    \}"
    }
) -join [Environment]::NewLine
$members = @(
    foreach ($name in 'MsgEnemyHit','MsgEnemyHitAck','pendingEnemyHits','pendingEnemyHitsDroppedNoSession',
             'nextHitSequence','EnemyHitGlitter','EnemyHitCorpse') { Field $combat $name }
    Section $combat '        private const int HitCapacity =' '        // Allowance for this frame'
    Section $combat '        private void QueueEnemyHit(' '        private struct CollectedHitAck'
    Section $combat '        private void FlushInitialHits(' '        private string RemoteHitSource('
    foreach ($name in 'BuildHitAck','HandleEnemyHitAck','EncodeEnemyHitEffects','TryReadEnemyHitEffects') { Method $combat $name }
    foreach ($name in 'envelopeBorrowBuffers','hitReceiveDepth','nestedHitReceive','worldPacketsDroppedNoSession') {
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
}
$code = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../Networking/EnemyHitPoolTests.cs')
$code = $code.Replace('// PRODUCTION_WIRE', $wire).Replace('// PRODUCTION_MEMBERS', $members).Replace('// PRODUCTION_SHAPE', $shape)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[EnemyHitPoolTests]::Run()
