#requires -Version 7.0
# Offline only. Compile production members and an isolated synchronous transport
# in memory, with no game assemblies, project build, Git baseline or output files.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
function Source([string]$suffix) {
    Get-Content -Raw -LiteralPath (Join-Path $src "EtgMultiplayer$suffix.cs")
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
foreach ($source in @($combat,$mod,$session,$reconnect)) {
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
$shape = Section ($mod.Substring($mod.IndexOf('private static bool IsCompletePacket(byte[] data)'))) '                case MsgEnemyHit:' '                case MsgRunStats:'
$code = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'EnemyHitPoolTests.cs')
$code = $code.Replace('// PRODUCTION_WIRE', $wire).Replace('// PRODUCTION_MEMBERS', $members).Replace('// PRODUCTION_SHAPE', $shape)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[EnemyHitPoolTests]::Run()
