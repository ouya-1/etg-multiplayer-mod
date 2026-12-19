#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-elite-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Force -Path $out
$exe = Join-Path $out ('DifficultyEliteTests-' + [guid]::NewGuid() + '.exe')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyElite.cs')
    (Join-Path $PSScriptRoot '../Networking/DifficultyEliteTests.cs')
)
try {
    & $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_ELITE compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_ELITE tests failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}

# Check Unity wiring separately. Ignore comments and diagnostic strings.
function Read-Source($file) {
    $source = Get-Content -LiteralPath (Resolve-EtgmSrc $file) -Raw
    return $source -replace '//[^\r\n]*|(?s:/\*.*?\*/)|"(?:\\.|[^"\\])*"', ''
}
$status = Read-Source 'EtgMultiplayerEnemyStatus.cs'
$wire = Read-Source 'EtgMultiplayerEnemyStatusWire.cs'
$jammed = Read-Source 'EtgMultiplayerJammed.cs'
$health = Read-Source 'EtgMultiplayerEnemyHealthWire.cs'

if ($wire -notmatch '\bMessage\s*=\s*0x8B\s*;' -or
    $status -notmatch '\bMsgEnemyStatus\s*=\s*EnemyStatusWire\.Message\s*;' -or
    $wire -notmatch '\bRecordSize\s*=\s*17\s*;' -or
    $wire -notmatch '\bEliteKindOffset\s*=\s*16\s*;' -or
    $status -notmatch '\bEnemyStatusRecordSize\s*=\s*EnemyStatusWire\.RecordSize\s*;' -or
    $status -notmatch '\beliteKind\s*=\s*GetAuthoritativeEnemyEliteKind\s*\(\s*actor\s*\)' -or
    $status -notmatch 'packet\[\s*off\s*\+\s*EnemyStatusWire\.EliteKindOffset\s*\]\s*=\s*eliteKind\s*;') {
    throw '0x8B must append the authoritative EliteKind byte to each status record.'
}
if ($status -notmatch '\blast\.eliteKind\s*!=\s*eliteKind\b' -or
    $status -notmatch '\bsample\.eliteKind\s*=\s*eliteKind\s*;' -or
    $status -notmatch '!changed\s*&&\s*!refresh') {
    throw '0x8B must send elite changes and still refresh unchanged samples.'
}
if ($wire -notmatch 'data\[\s*off\s*\+\s*EliteKindOffset\s*\]\s*>\s*2\b' -or
    $status -notmatch '\beliteKind\s*=\s*data\[\s*off\s*\+\s*EnemyStatusWire\.EliteKindOffset\s*\]' -or
    $status -notmatch 'ApplyEnemyStatusToActor\([^;]*,\s*eliteKind\s*\)\s*;' -or
    $status -notmatch 'DeferEnemyStatus\([^;]*,\s*eliteKind\s*\)\s*;' -or
    $status -notmatch '\bpending\.eliteKind\s*=\s*eliteKind\s*;' -or
    $status -notmatch 'ApplyEnemyStatusToActor\([^;]*,\s*pending\.eliteKind\s*\)\s*;') {
    throw '0x8B must validate EliteKind and apply it for both bound and pending enemies.'
}
if ($jammed -cnotmatch '\bRevokeEliteForJam\s*\(\s*\w+\s*\)\s*;') {
    throw 'Jamming must revoke the existing elite.'
}
if ($health -match 'Elite' -or $health -notmatch '\bRecordSize\s*=\s*14\s*;' -or
    $health -notmatch 'WriteUInt16\([^;]*,\s*ids\[index\]\s*\)\s*;' -or
    $health -notmatch 'WriteUInt32\([^;]*,\s*seq\[index\]\s*\)\s*;') {
    throw 'EnemyHealthWire must not carry elite bits or repack IDs or sequences.'
}
Write-Output 'DIFFICULTY_ELITE static wiring passed'
