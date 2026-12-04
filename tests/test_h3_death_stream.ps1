#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'first-packet-base', 'baseline-timer')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $output
$members = @{'EtgMultiplayerDeathStream.cs' = @('DeathStreamHoldCapacity', 'DeathStreamGapGrace',
    'nextDeathConsume', 'deathStreamHold', 'deathStreamGapSince', 'deathStreamBaselineSince',
    'deathStreamMinObservedSeq', 'deathStreamBaselinePacket', 'deathAckDirty', 'deathStreamAccepted', 'deathStreamHeld',
    'DeathStreamNamespace', 'NormalizedDeathFloor', 'DeathStreamReceiver', 'OfferDeathPacketToStream',
    'ConsumeDeathHoldInOrder', 'TickDeathStreamGap')}
$extracted = Join-Path $output 'DeathStreamExtracted.cs'
& (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source $SourceDirectory -Out $extracted -Members $members
$text = [IO.File]::ReadAllText($extracted)
if ($NegativeControl -eq 'first-packet-base') {
    $needle = 'TransactionReceiveResult result = stream.Receive(seq,'
    if (-not $text.Contains($needle)) { throw 'Mutation missing.' }
    $text = $text.Replace($needle, 'if (stream.IsFresh) { stream.SetBase(seq); nextDeathConsume = seq; } ' + $needle)
}
if ($NegativeControl -eq 'baseline-timer') {
    $needle = 'stream.TrackedCount == 0 && deathStreamBaselineSince >= 0f'
    if (-not $text.Contains($needle)) { throw 'Mutation missing.' }
    $text = $text.Replace($needle, 'stream.TrackedCount > 0 && deathStreamBaselineSince >= 0f')
}
[IO.File]::WriteAllText($extracted, $text)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $output 'H3DeathStreamTests.exe'
$sources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerRecoveryReadiness.cs',
    'EtgMultiplayerDeathStreamWire.cs') | ForEach-Object { Join-Path $SourceDirectory $_ }
& $compiler /nologo /langversion:5 /target:exe "/out:$exe" $extracted (Join-Path $PSScriptRoot 'H3DeathStreamTests.cs') @sources 2>&1 | Tee-Object (Join-Path $output 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Compile failed.' }
$log = & $exe 2>&1
$exitCode = $LASTEXITCODE
$log | Tee-Object (Join-Path $output 'tests.log')
if ($NegativeControl -eq 'none') {
    if ($exitCode -ne 0) { throw 'Positive regression failed.' }
} else {
    $expected = if ($NegativeControl -eq 'first-packet-base') { 'FAIL first-two-held' } else { 'FAIL need-baseline-independent-timer' }
    if ($exitCode -ne 1 -or $log -notcontains $expected) { throw 'Negative control did not detect the expected regression.' }
}
Write-Output "PASS H3 death-stream $NegativeControl"
exit 0
