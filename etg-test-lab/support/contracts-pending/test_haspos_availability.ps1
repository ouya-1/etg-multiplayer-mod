# Offline gate for product ticket #325: pose availability (hasPos/lastPacketTime)
# and the pose counters that make "arrived / dropped / revised" distinguishable.
# Tests-only; no game launch. Extracts the EXACT product methods from
# EtgMultiplayerSession.cs and EtgMultiplayerExits.cs, compiles them with a
# Unity-free fixture (tests/HasPosAvailabilityTests.cs) under csc -langversion:5 and
# asserts positive controls, negative controls (each must be able to go red),
# input echo, independent denominators + DRIFT, and the mechanical "availability only"
# diff form. Mutation controls re-run the same fixture against deliberately broken
# copies of the extracted methods.
#
# Stages (staging is explicit because #325 is two commits):
#   pre       baseline capture only (product before C1); writes pose-availability.csv
#   counters  C1 applied (counters/logs only): counters must pass, availability must
#             still be false on a revision, and the diff must contain zero added
#             availability assignments
#   fixed     C1+C2 applied: availability assertions flip, fail-closed still holds
param(
    [ValidateSet('pre', 'counters', 'fixed')]
    [string]$Stage = 'fixed',
    [string]$BaseRev = 'a6fb50e5',
    [string]$RepoRoot = '',
    [switch]$SkipMutations
)
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$tests = Join-Path $PSScriptRoot '..'
$repo = if ([string]::IsNullOrEmpty($RepoRoot)) { [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')) } else { [IO.Path]::GetFullPath($RepoRoot) }
# -RepoRoot runs the same gate against a scratch copy (simulation) where git diff is not applicable.
$skipDiff = -not [string]::IsNullOrEmpty($RepoRoot)
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$run = Join-Path $env:TEMP ('haspos-availability-' + $Stage + '-' + $stamp)
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs -Force

$names = @('EtgMultiplayerSession.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerSampleHistory.cs', 'EtgMultiplayerRoomFootprintWire.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerExits.cs', 'EtgMultiplayerPlayout.cs')
$manifest = foreach ($path in @($names | ForEach-Object { Resolve-EtgmSrc $repo $_ }) +
    @((Join-Path $tests 'HasPosAvailabilityTests.cs'), $PSCommandPath)) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source = $path; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
}
function Read-Input([string]$name) { [IO.File]::ReadAllText((Join-Path $inputs $name)) }
$session = Read-Input 'EtgMultiplayerSession.cs'
$mod = Read-Input 'EtgMultiplayerMod.cs'
$exits = Read-Input 'EtgMultiplayerExits.cs'
$protocol = Read-Input 'EtgMultiplayerProtocol.cs'

# ---------- extraction ----------
function Extract-Method([string]$body, [string]$name) {
    $pattern = '(?ms)^        (?:private|public|internal) (?:static )?[^\r\n]*\b' + $name + '\([^{}]*\)[^{}]*\{.*?^        \}'
    $matches = [regex]::Matches($body, $pattern)
    if ($matches.Count -ne 1) { throw ('METHOD-EXTRACT-MISMATCH ' + $name + ' count=' + $matches.Count) }
    return $matches[0].Value
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$pooledPose = $session.Contains('poseReceiveBuffer.Rent(envelope.InnerLength)')
$extractedNames = @('ResetRemotePoseSpatialState', 'ResetRemotePoseState', 'ReleasePeerPoseNamespace',
    'EnsurePoseNamespace', 'PayloadHash', 'PosePayloadHash', 'ApplyRemotePose', 'ApplyEnvelopedRemotePose')
foreach ($name in $extractedNames) { $pieces.Add((Extract-Method $session $name)) }
# 2026-10-27：ApplyEnvelopedRemotePose 把已准入的姿态喂进播放缓冲（FeedPlayout，源码若有就一起切出）。
if ([regex]::IsMatch($session, '(?m)^        private static void FeedPlayout\(')) { $pieces.Add((Extract-Method $session 'FeedPlayout')) }
$hasAvailabilityLog = [regex]::IsMatch($session, '(?m)^        private void LogPoseAvailability\(')
if ($hasAvailabilityLog) { $pieces.Add((Extract-Method $session 'LogPoseAvailability')) }
elseif ($Stage -ne 'pre') { throw 'PRODUCT-LOG-MISSING LogPoseAvailability (C1 must define it)' }
$begin = '// <EXIT-GATE-RECEIPT-BEGIN>'
$end = '// <EXIT-GATE-RECEIPT-END>'
$beginAt = $exits.IndexOf($begin); $endAt = $exits.IndexOf($end)
if ($beginAt -lt 0 -or $endAt -le $beginAt) { throw 'EXIT-RECEIPT-REGION-MISSING' }
$pieces.Add($exits.Substring($beginAt, $endAt - $beginAt + $end.Length))
$pieces.Add((Extract-Method $exits 'ExitGatePositionCause'))
$freshness = [regex]::Match($exits, 'private const float ExitGatePositionFreshness = ([0-9.]+f);')
if (-not $freshness.Success) { throw 'EXIT-FRESHNESS-CONST-MISSING' }
$pieces.Add($freshness.Value)
$pieces.Add('} }')
$methodsPath = Join-Path $run 'PoseMethods.cs'
[IO.File]::WriteAllText($methodsPath, ($pieces -join "`r`n"))
@($manifest) + @([pscustomobject]@{ source = 'extracted product methods'; snapshot = $methodsPath;
    sha256 = (Get-FileHash -LiteralPath $methodsPath).Hash }) |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8

$sources = @($methodsPath,
    (Join-Path $inputs 'EtgMultiplayerProtocol.cs'),
    (Join-Path $inputs 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $inputs 'EtgMultiplayerSampleHistory.cs'),
    (Join-Path $inputs 'EtgMultiplayerRoomFootprintWire.cs'),
    (Join-Path $inputs 'EtgMultiplayerProjectileWire.cs'),
    (Join-Path $inputs 'EtgMultiplayerPlayout.cs'),
    (Join-Path $inputs 'HasPosAvailabilityTests.cs'))
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$core = Join-Path (Split-Path -Parent $repo) 'BepInEx/core'
$harmony = Join-Path $core '0Harmony.dll'
$defines = switch ($Stage) {
    'pre' { @() }
    'counters' { @('/define:POSE_COUNTERS') }
    'fixed' { @('/define:POSE_COUNTERS', '/define:POSE_AVAILABILITY_FIX') }
}
if ($pooledPose) { $defines = @($defines) + '/define:POSE_FULL_ENVELOPE' }
function Compile-Case([string]$name, [string[]]$files) {
    $exe = Join-Path $run ($name + '.exe')
    $arguments = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5')
    $arguments += $defines
    if (Test-Path -LiteralPath $harmony) { $arguments += ('-r:' + $harmony) }
    $arguments += ('-out:' + $exe)
    $arguments += $files
    & $compiler @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $run ($name + '-compile.log')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath (Join-Path $run ($name + '-compile.log')) | Write-Host
        throw ('HASPOS-COMPILE-FAILED ' + $name + ' (' + $run + ')')
    }
    return $exe
}

# ---------- baseline run ----------
$exe = Compile-Case 'baseline' $sources
$output = @(& $exe $run)
$code = $LASTEXITCODE
$output | Tee-Object -FilePath (Join-Path $run 'result.log') | Write-Output
if ($code -ne 0) { throw ('HASPOS-FIXTURE-FAILED ' + $run) }
$terminal = [regex]::Match(($output -join "`n"), 'HASPOS stage=([a-z]+) checks=(\d+) failures=0 nativeUnityExecution=false')
if (-not $terminal.Success) { throw ('HASPOS-TERMINAL-LINE-MISSING ' + $run) }
if ($terminal.Groups[1].Value -ne $Stage) { throw ('HASPOS-STAGE-MISMATCH ' + $terminal.Groups[1].Value + ' != ' + $Stage) }
$checks = [int]$terminal.Groups[2].Value

# ---------- static product assertions ----------
$script:staticChecks = 0
function Static([bool]$ok, [string]$token) {
    $script:staticChecks++
    if (-not $ok) { throw ('HASPOS-STATIC-FAIL ' + $token) }
    Write-Output ('STATIC-PASS ' + $token)
}
function Count-Of([string]$text, [string]$needle) {
    return ([regex]::Matches($text, [regex]::Escape($needle))).Count
}
if ($Stage -ne 'pre') {
    # C1: counters exist and sit before every gate they must observe.
    Static ((Count-Of $mod 'poseTx++;') -eq 1) 'pose-tx-increment-once'
    $sendAt = $mod.IndexOf('byte[] inner = BuildPlayerStatePacket(mySlot,')
    $txAt = $mod.IndexOf('poseTx++;')
    $seqAt = $mod.IndexOf('playerStateSendSeq++;')
    Static ($txAt -gt $seqAt -and $sendAt -gt $txAt) 'pose-tx-before-serialization'
    Static ((Count-Of $session 'poseRxBySlot[slot]++;') -eq 1) 'pose-rx-per-slot-increment-once'
    $rxAt = $session.IndexOf('poseRxBySlot[slot]++;')
    $clientGate = $session.IndexOf('if (IsClient)', $session.IndexOf('private void ApplyEnvelopedRemotePose'))
    $slotAt = $session.IndexOf('if (slot < 0 || slot > MaxPeers)', $session.IndexOf('private void ApplyEnvelopedRemotePose'))
    Static ($rxAt -gt $slotAt -and $rxAt -lt $clientGate) 'pose-rx-before-any-role-gate'
    Static ((Count-Of $session 'poseDropSlot++;') -eq 1) 'pose-drop-slot-counter'
    Static ((Count-Of $session 'poseDropFootprint++;') -eq 1) 'pose-drop-footprint-counter'
    Static ((Count-Of $session 'sameRevAccepted++;') -eq 1) 'pose-same-rev-counter'
    Static ((Count-Of $mod 'ExpectedPoseDropTokenCount = 10;') -eq 1) 'pose-drop-token-count-constant'
    $tokenArray = [regex]::Match($mod, 'PoseDropTokens = new string\[\]\s*\{([^}]*)\}')
    Static ($tokenArray.Success) 'pose-drop-token-array'
    $tokenLiterals = [regex]::Matches($tokenArray.Groups[1].Value, '"[^"]+"')
    Static ($tokenLiterals.Count -eq 10 -and $tokenLiterals.Count -eq 10) 'pose-drop-token-array-length'
    foreach ($token in @('"slot"', '"foot"', '"fin"', '"env"', '"cHost"', '"cOwn"', '"cId"', '"hLink"', '"hBind"', '"hId"')) {
        Static ($tokenArray.Groups[1].Value.Contains($token)) ('pose-drop-token-' + $token.Trim('"'))
    }
    Static ((Count-Of $mod 'poseTx=" + poseTx') -eq 1) 'pose-tx-in-diag'
    Static ((Count-Of $mod 'sameRev=" + sameRevAccepted') -eq 1) 'pose-same-rev-in-diag'
    Static ((Count-Of $mod 'rx=" + poseRxBySlot[kv.Key]') -eq 1) 'pose-rx-in-diag'
    Static ((Count-Of $mod 'poseDrop=" + DescribePoseDrops()') -eq 1) 'pose-drop-in-diag'
    Static ((Count-Of $session '"reset"') -eq 1) 'pose-log-reason-reset'
    Static ((Count-Of $session '"new-sample"') -eq 2) 'pose-log-reason-new-sample'
    Static ((Count-Of $mod '"invalidate-floor"') -eq 1) 'pose-log-reason-invalidate-floor'
    Static ((Count-Of $exits 'if (!remote.hasPos) return ExitGateReceipt.CauseNoPos;') -eq 1) 'exit-no-pos-guard-unchanged'
    Static ((Count-Of $exits 'if (remote.floor != (IsClient ? myFloor : hostFloorCounter)) return ExitGateReceipt.CauseFloorMismatch;') -eq 1) 'exit-floor-guard-unchanged'
    Static ((Count-Of $exits 'if (Time.unscaledTime - remote.lastPacketTime > ExitGatePositionFreshness) return ExitGateReceipt.CauseStale;') -eq 1) 'exit-stale-guard-unchanged'
    Static (-not (Extract-Method $session 'ResetRemotePoseSpatialState').Contains('poseSourceTick')) 'reset-does-not-clear-source-tick'
}

# ---------- mechanical diffs (availability only) ----------
function Invoke-Git([string[]]$arguments) {
    $result = & git -C $repo @arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw ('GIT-FAILED ' + ($arguments -join ' ') + ' :: ' + ($result -join ' ')) }
    return @($result)
}
$files = @()
$addedAvailability = @()
if ($Stage -ne 'pre' -and -not $skipDiff) {
$diffLines = Invoke-Git @('diff', '-U0', $BaseRev, '--', 'src')
$diffText = $diffLines -join "`n"
$protected = '^\+.*(netPos|lastPos|history\.Add|PoseGate|CauseNoPos|anyBlocking|return (true|false))'
$removed = '^-.*(netPos|lastPos|history\.Add|PoseGate|CauseNoPos|anyBlocking|return (true|false))'
Static ([regex]::Matches($diffText, $protected, 'Multiline').Count -eq 0) 'diff-adds-no-numeric-or-decision-lines'
Static ([regex]::Matches($diffText, $removed, 'Multiline').Count -eq 0) 'diff-removes-no-numeric-or-decision-lines'
$numstat = Invoke-Git @('diff', '--numstat', $BaseRev, '--', 'src')
$files = @($numstat | ForEach-Object { Split-Path -Leaf (($_ -split "\t")[2]) } | Sort-Object)
Static (($files -join ',') -eq 'EtgMultiplayerMod.cs,EtgMultiplayerSession.cs') 'diff-file-set'
$addedAvailability = @([regex]::Matches($diffText, '^\+\s*player\.(hasPos = true;|lastPacketTime = arrivalTime;)', 'Multiline'))
$expectedAdded = if ($Stage -eq 'counters') { 0 } else { 2 }
Static ($addedAvailability.Count -eq $expectedAdded) ('diff-added-availability-lines=' + $addedAvailability.Count + ' expected=' + $expectedAdded)
if ($Stage -eq 'fixed') {
    Static ((Count-Of $session 'player.hasPos = true;') -eq 3) 'session-haspos-true-three'
    Static ((Count-Of $session 'player.lastPacketTime = arrivalTime;') -eq 2) 'session-arrival-time-twice'
    Static ((Count-Of $session 'player.hasPos = false;') -eq 1) 'session-haspos-false-once'
    Static ((Count-Of $session 'player.lastPacketTime = player.lastPoseRenderTime = player.poseUpdatedAt = -99f;') -eq 1) 'session-reset-clock-once'
    Static ((Count-Of $session 'LogPoseAvailability(player, true, "same-rev", poseSeq);') -eq 1) 'same-rev-log-present'
}
else {
    Static ((Count-Of $session 'player.hasPos = true;') -eq 2) 'counters-stage-haspos-true-twice'
    Static ((Count-Of $session 'player.lastPacketTime = arrivalTime;') -eq 1) 'counters-stage-arrival-once'
}
}

# ---------- frozen pre-fix values (values must not change with the fix) ----------
if ($Stage -ne 'pre') {
    $fixturePath = Join-Path $tests 'fixtures/pose-availability/base-3312b24a.json'
    if (-not (Test-Path -LiteralPath $fixturePath)) { throw 'BASE-FIXTURE-MISSING' }
    $baseValues = Get-Content -LiteralPath $fixturePath -Raw | ConvertFrom-Json
    $csvRows = Import-Csv -LiteralPath (Join-Path $run 'pose-availability.csv')
    $compared = 0
    foreach ($caseName in @('reset-revision', 'new-sample-after-reset')) {
        $now = @($csvRows | Where-Object { $_.case -eq $caseName })[0]
        if ($null -eq $now) { throw ('CSV-CASE-MISSING ' + $caseName) }
        foreach ($field in $baseValues.comparedFields) {
            Static ([string]$now.$field -eq [string]$baseValues.rows.$caseName.$field) ('base-value-' + $caseName + '-' + $field)
            $compared++
        }
    }
    Write-Output ('BASE-VALUE-COMPARED fields=' + $compared)
}

# ---------- mutation controls ----------
$script:mutationCount = 0
if (-not $SkipMutations) {
    $methods = [IO.File]::ReadAllText($methodsPath).Replace("`r`n", "`n")
    $mutations = @()
    if ($Stage -eq 'fixed') {
        $mutations += @{ Name = 'remove-same-rev-haspos';
            Before = "                bool revisionHadPos = player.hasPos;`n                player.hasPos = true;";
            After = "                bool revisionHadPos = player.hasPos;";
            Expected = 'FAIL pose-availability same-rev sets hasPos' }
        $mutations += @{ Name = 'revision-freshness-from-render-clock';
            Before = "                player.hasPos = true;`n                player.lastPacketTime = arrivalTime;";
            After = "                player.hasPos = true;`n                player.lastPacketTime = renderTime;";
            Expected = 'FAIL pose-availability same-rev refreshes arrival only' }
        $mutations += @{ Name = 'reset-keeps-haspos';
            Before = '            player.hasPos = false;'; After = '            ;';
            Expected = 'FAIL pose-availability reset clears availability' }
        $mutations += @{ Name = 'stale-grants-availability';
            Before = "            if (!accepted.Accepted)`n            {`n                if (accepted.Reject == PoseReject.StaleSequence) stalePlayerStateRejects++;";
            After = "            if (!accepted.Accepted)`n            {`n                player.hasPos = true;`n                if (accepted.Reject == PoseReject.StaleSequence) stalePlayerStateRejects++;";
            Expected = 'FAIL pose-availability stale sequence keeps availability false' }
    }
    if ($Stage -ne 'pre') {
        $mutations += @{ Name = 'remove-rx-counter';
            Before = 'poseRxBySlot[slot]++;'; After = ';';
            Expected = 'FAIL pose-counters rx counts per slot arrivals' }
        $mutations += @{ Name = 'remove-footprint-drop-counter';
            Before = 'poseDropFootprint++;'; After = ';';
            Expected = 'FAIL pose-counters footprint drop counted after arrival' }
        $mutations += @{ Name = 'remove-same-rev-counter';
            Before = 'sameRevAccepted++;'; After = ';';
            Expected = 'FAIL pose-counters same rev counted' }
        $mutations += @{ Name = 'remove-bad-slot-counter';
            Before = 'poseDropSlot++;'; After = ';';
            Expected = 'FAIL pose-counters bad slot counted before any gate' }
    }
    foreach ($mutation in $mutations) {
        if (-not $methods.Contains($mutation.Before)) { throw ('MUTATION-TARGET-MISSING ' + $mutation.Name) }
        $mutant = Join-Path $run ($mutation.Name + '.cs')
        [IO.File]::WriteAllText($mutant, $methods.Replace($mutation.Before, $mutation.After))
        $mutantFiles = @($sources | ForEach-Object { if ($_ -eq $methodsPath) { $mutant } else { $_ } })
        $mutantExe = Compile-Case $mutation.Name $mutantFiles
        $mutantOutput = @(& $mutantExe $run)
        $mutantCode = $LASTEXITCODE
        $mutantOutput | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
        if ($mutantCode -eq 0) { throw ('MUTATION-NOT-DETECTED ' + $mutation.Name) }
        if (-not ($mutantOutput -match [regex]::Escape($mutation.Expected))) { throw ('MUTATION-WRONG-FAILURE ' + $mutation.Name) }
        if (-not ($mutantOutput -match '^HASPOS stage=')) { throw ('MUTATION-CRASHED ' + $mutation.Name) }
        $script:mutationCount++
        Write-Output ('MUTATION-REJECTED ' + $mutation.Name)
    }
}

# ---------- summary ----------
$csv = Import-Csv -LiteralPath (Join-Path $run 'pose-availability.csv')
$resetRow = @($csv | Where-Object { $_.case -eq 'reset-revision' })[0]
if ($null -eq $resetRow) { throw 'CSV-ROW-MISSING reset-revision' }
if ($Stage -eq 'fixed' -and $resetRow.hasPos -ne 'true') { throw 'CSV-FIXED-ROW-NOT-AVAILABLE' }
if ($Stage -ne 'fixed' -and $resetRow.hasPos -ne 'false') { throw 'CSV-PRE-ROW-ALREADY-AVAILABLE' }
$summary = [pscustomobject]@{
    stage = $Stage; baseRev = $BaseRev; checks = $checks; staticChecks = $script:staticChecks
    mutationCount = $script:mutationCount; csv = (Join-Path $run 'pose-availability.csv')
    diffFiles = ($files -join ','); addedAvailabilityLines = $addedAvailability.Count
    resetRevisionHasPos = $resetRow.hasPos
    nativeUnityExecution = $false; passed = $true
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output ('HASPOS-EVIDENCE ' + $run)
