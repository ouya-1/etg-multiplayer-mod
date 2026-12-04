#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$SourceDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $SourceDirectory 'EtgMultiplayerEnemyStatus.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using EtgMultiplayer; public partial class EtgMultiplayerPlugin {')
$pieces.Add([regex]::Match($body, '(?m)^        private float enemyStatusErrorLogAt;').Value)
$methods = @('TickEnemyStatus', 'SendEnemyStatusPacket', 'HandleEnemyStatus', 'ReceiveEnemyFlashSequence',
    'FlashSeqOf', 'DeferEnemyStatus', 'ApplyPendingEnemyStatus', 'TickPendingEnemyStatus', 'ValidEnemyStatusPacket')
$slice = @()
if ($body.Contains('ValidEnemyStatusPacketSlice(')) {
    $methods += 'ValidEnemyStatusPacketSlice'
    $slice += Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs'
}
foreach ($name in $methods) {
    $m = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($m.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($m[0].Value)
}
foreach ($name in @('EnemyStatusSample', 'PendingEnemyStatus', 'EnemyFlashState')) {
    $m = [regex]::Matches($body, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
    if ($m.Count -ne 1) { throw "Class extraction mismatch: $name" }
    $pieces.Add($m[0].Value)
}
$surface = [regex]::Match($body, '(?ms)^        private struct EnemyFlashSurface\b.*?^        \}')
if ($surface.Success) { $pieces.Add($surface.Value) }
foreach ($name in @('MsgEnemyStatus', 'EnemyStatusRecordSize', 'EnemyStatusSendInterval', 'EnemyStatusFastInterval',
    'EnemyStatusRefreshInterval', 'EnemyFlashSeconds', 'EnemyStatusPendingMax', 'EnemyStatusPendingSeconds')) {
    $m = [regex]::Matches($body, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^;]+;')
    if ($m.Count -ne 1) { throw "Constant extraction mismatch: $name" }
    $pieces.Add($m[0].Value)
}
foreach ($name in @('EnemyStatusSendLimit', 'enemyStatusPacketScratch', 'enemyStatusRecordScratch', 'localPredictedFlashAt')) {
    $match = [regex]::Match($body, '(?m)^        private (?:static )?readonly [^;\r\n]+\b' + $name + ' = [^;]+;')
    if ($match.Success) { $pieces.Add($match.Value) }
}
$flashSkip = [regex]::Match($body, '(?m)^        private const float LocalPredictedFlashSkipSeconds = [^;]+;')
if ($flashSkip.Success) { $pieces.Add($flashSkip.Value) }
$pieces.Add('private static bool AcceptsStatusShape(byte[] data) { return ValidEnemyStatusPacket(data); }')
$pieces.Add('}')
$protocol = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'))
$constants = @()
foreach ($name in @('EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic')) {
    $match = [regex]::Matches($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;')
    if ($match.Count -ne 1) { throw "PROTOCOL_CONSTANT_NOT_UNIQUE: $name" }
    $constants += $match[0].Value
}
$pieces.Add('public static class WireProtocol {' + ($constants -join "`n") + '}')
$baseline = $pieces -join "`r`n"
$extracted = Join-Path $run 'EnemyStatusMethods.cs'
[IO.File]::WriteAllText($extracted, $baseline)
$fixture = Join-Path $PSScriptRoot 'EnemyStatusSequenceTests.cs'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'EnemyStatusTests.exe'
Write-Output 'BOUNDARY: Wolf debuffVfx remains null; no Wolf sampling, resource, effect or icon coverage.'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs') @slice
if ($LASTEXITCODE -ne 0) { throw "Sequence compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Sequence regression failed: $run" }
$mutations = @(
    @{ Name='abort-status-batch'; Old='if (Time.unscaledTime >= enemyStatusErrorLogAt)'; New='if (true) return; if (Time.unscaledTime >= enemyStatusErrorLogAt)'; Failure='one bad sample does not suppress healthy batch records' },
    @{ Name='unlimited-error-log'; Old='if (Time.unscaledTime >= enemyStatusErrorLogAt)'; New='if (true)'; Failure='sampling error log is rate limited' },
    @{ Name='seq-not-in-change-gate'; Old='|| last.flashSeq != flashSeq'; New=''; Failure='sequence alone emits exact flash byte despite unchanged tint' },
    @{ Name='seq-not-remembered'; Old='sample.flashSeq = flashSeq;'; New=''; Failure='unchanged sequence does not resend forever' },
    @{ Name='seq-not-on-wire'; Old='packet[off + 7] = flashSeq;'; New='packet[off + 7] = 0;'; Failure='sequence alone emits exact flash byte despite unchanged tint' },
    @{ Name='pending-seq-discarded'; Old='pending.flashSeq = flashSeq;'; New=''; Failure='undefined entity retains sequence without material writes' },
    @{ Name='pending-seq-not-applied'; Old='ReceiveEnemyFlashSequence(id, pending.flashSeq, pending.flashCollider);'; New=''; Failure='pending apply establishes latest sequence baseline without replaying old hit' },
    @{ Name='pending-expiry-not-checked'; Old='if (Time.unscaledTime >= pending.until)'; New='if (false)'; Failure='expiry is enforced at spawn even before periodic sweep' },
    @{ Name='duplicate-restarts-flash'; Old='&& seen != flashSeq'; New=''; Failure='duplicate cannot restart flash deadline' },
    @{ Name='first-seq-replays-history'; Old='enemyFlashSeqSeen.TryGetValue(id, out seen) && seen != flashSeq'; New='!enemyFlashSeqSeen.TryGetValue(id, out seen) || seen != flashSeq'; Failure='first snapshot is a baseline not a historical hit replay' },
    @{ Name='wrap-rejected'; Old='seen != flashSeq'; New='seen < flashSeq'; Failure='receiver accepts byte wrap' }
)
foreach ($mutation in $mutations) {
    if ([regex]::Matches($baseline, [regex]::Escape($mutation.Old)).Count -ne 1) { throw "Mutation not unique: $($mutation.Name)" }
    $mutated = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutated, $baseline.Replace($mutation.Old, $mutation.New))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutated $fixture (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs') @slice *> (Join-Path $run ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($mutation.Name)" }
    $output = & $mutantExe
    $code = $LASTEXITCODE
    $output | Set-Content (Join-Path $run ($mutation.Name + '-result.log')) -Encoding utf8
    if ($code -eq 0 -or ($output -join "`n") -notmatch [regex]::Escape('FAIL ' + $mutation.Failure)) {
        throw "Expected sequence mutation not detected: $($mutation.Name)"
    }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
}
Write-Output "ENEMY-STATUS-SEQUENCE-EVIDENCE $run"
exit 0
