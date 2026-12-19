#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = (Join-Path $PSScriptRoot '../../..')
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-difficulty-modes-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out ('DifficultyModesTests-' + [guid]::NewGuid() + '.exe')
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyModes.cs')
    (Join-Path $PSScriptRoot '../Gameplay/DifficultyModesTests.cs')
)
try {
    & $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_MODES compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_MODES tests failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
}

# Static checks only: do not let comments or log strings satisfy wiring assertions.
function Read-Source($file) {
    $source = Get-Content -LiteralPath (Resolve-EtgmSrc $file) -Raw
    return $source -replace '//[^\r\n]*|(?s:/\*.*?\*/)|"(?:\\.|[^"\\])*"', ''
}
$lobby = Read-Source 'EtgMultiplayerFoyerLobby.cs'
$continuation = Read-Source 'EtgMultiplayerHostContinuation.cs'
$transport = Read-Source 'EtgMultiplayerChallengeRoomTransport.cs'

$commit = [regex]::Match($lobby, '(?ms)\bprivate\s+bool\s+CommitLobbyChallengeStart\s*\(\s*\)\s*\{.*?^        \}').Value
$transaction = [regex]::Match($commit, '(?s)\btry\s*\{(?<body>.*?)\}\s*finally\s*\{(?<rollback>.*)')
if (-not $transaction.Success) {
    throw 'Challenge commit needs a try/finally around payment and session start.'
}
$body = $transaction.Groups['body'].Value
$rollback = $transaction.Groups['rollback'].Value
$rushGuard = '\bif\s*\(\s*foyerRushFrozen\s*&&\s*DifficultyModesPolicy\.IsConflictWithBossRush\s*\(' +
    '\s*requested\s*,\s*foyerRushFrozen\s*,\s*foyerRushSelection\.Value\.IsBossRush\s*,' +
    '\s*foyerRushSelection\.Value\.IsSuperBossRush\s*\)\s*\)\s*\{[^{}]*\breturn\s+false\s*;'
if ($lobby -cnotmatch '!\s*CommitLobbyChallengeStart\s*\(\s*\)\s*\)\s*return\s*;' -or
    $body -cnotmatch $rushGuard) {
    throw 'Challenge commit must reject both frozen Boss Rush selections.'
}
if ($body -cnotmatch '(?s)\bRegisterStatChange\s*\(\s*TrackedStats\.META_CURRENCY\s*,\s*-\s*cost\s*\).*?\bStartSession\s*\(\s*\)\s*;' -or
    $rollback -cnotmatch '!\s*sessionStarted\b' -or
    $rollback -cnotmatch '\bDifficultyModesPolicy\.ComputeRollbackRefund\s*\(' -or
    $rollback -cnotmatch '\bRegisterStatChange\s*\(\s*TrackedStats\.META_CURRENCY\s*,\s*refund\s*\)' -or
    $rollback -cnotmatch '\bCancelLobbyStart\s*\(') {
    throw 'A failed lobby start must refund the actual charge and cancel in finally.'
}

# Keep the client branch visible; ignore only writes in the host branch.
$hostBranch = '(\bif\s*\(\s*IsClient\s*\)\s*\{[^{}]*\}\s*else\s*)\{[^{}]*\}'
if (($continuation -creplace $hostBranch, '$1') -cmatch '\.isTurboMode\s*=(?!=)') {
    throw 'Checkpoint restore must not overwrite the client Turbo preference.'
}
if ($transport -cnotmatch '!\s*DifficultyModesPolicy\.ShouldAcceptChallengeSnapshot\s*\(\s*activeFloorDifficultyRules\.ChallengeMode\s*,\s*packet\s*\[\s*7\s*\]\s*\)\s*\)\s*\{?\s*return\s*;') {
    throw 'Challenge transport must reject unauthorized snapshots.'
}
Write-Output 'DIFFICULTY_MODES static wiring passed'
