# #327 offline gate: FloorWindowState D1/D2 pure functions + negative controls.
# No game, no Unity. Extracts the marked block from EtgMultiplayerFloors.cs.
param([string]$SourceFile = '')
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Join-Path $PSScriptRoot '../../..')
$source = if ($SourceFile) { (Resolve-Path -LiteralPath $SourceFile).Path } else { Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerFloors.cs' }
Write-Host "SOURCE=$source"
$fixture = Join-Path $PSScriptRoot 'FloorWindowStateTests.cs'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'csc.exe not found' }
$run = Join-Path ([IO.Path]::GetTempPath()) ("floor-window-" + [Guid]::NewGuid().ToString("N"))
$null = New-Item -ItemType Directory -Path $run -Force

$text = [IO.File]::ReadAllText($source)
$startNeedle = '// <FLOOR-WINDOW-STATE-BEGIN>'
$endNeedle = '// <FLOOR-WINDOW-STATE-END>'
$start = $text.IndexOf($startNeedle, [StringComparison]::Ordinal)
$end = $text.IndexOf($endNeedle, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'FLOOR-WINDOW-STATE block not found' }
$block = $text.Substring($start, $end - $start + $endNeedle.Length)

function Write-Wrapped([string]$body, [string]$path) {
    $wrapped = "namespace EtgMultiplayer`n{`n" + $body + "`n}`n"
    [IO.File]::WriteAllText($path, $wrapped)
}

function Invoke-Case([string]$name, [string]$body, [bool]$expectPass) {
    $dir = Join-Path $run $name
    $null = New-Item -ItemType Directory -Path $dir -Force
    $sourceFile = Join-Path $dir 'FloorWindowState.cs'
    $exe = Join-Path $dir 'FloorWindowStateTests.exe'
    Write-Wrapped $body $sourceFile
    & $csc -nologo -langversion:5 -out:$exe $sourceFile $fixture *> (Join-Path $dir 'csc.log')
    if ($LASTEXITCODE -ne 0) {
        Get-Content (Join-Path $dir 'csc.log') | Select-Object -Last 8
        throw "csc failed: $name"
    }
    $out = & $exe 2>&1
    $code = $LASTEXITCODE
    $out | Set-Content (Join-Path $dir 'run.log')
    $summary = ($out | Where-Object { $_ -like 'SUMMARY checks=*' } | Select-Object -First 1)
    Write-Host (($out | Where-Object { $_ -like 'PASS *' -or $_ -like 'FAIL *' }) -join "`n")
    Write-Host "[$name] exit=$code $summary"
    if ($expectPass) {
        if ($code -ne 0 -or $summary -notlike '*failures=0*') { throw "expected PASS failed: $name" }
    } else {
        if ($code -eq 0) { throw "expected mutation to fail but exit=0: $name" }
        if (-not ($out | Where-Object { $_ -like 'FAIL *' })) { throw "mutation produced no FAIL: $name" }
    }
}

Write-Host '=== baseline'
Invoke-Case 'baseline' $block $true

# #327 观测门：catch 不得复用 no-player（有玩家但读取异常必须可区分）。
$modPath = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerModNetworkHeartbeat.cs'
$modText = [IO.File]::ReadAllText($modPath)
if ($modText -match 'catch \(Exception\)\s*\{\s*poseGate = "no-player"') {
    throw 'poseGate catch reuses no-player'
}
if ($modText -notmatch 'poseGate = "exception:" \+ error\.GetType\(\)\.Name') {
    throw 'poseGate catch does not encode exception type'
}
Write-Host 'PASS poseGate catch distinct from no-player (exception:<type>)'
# The product pose gate must be the tested pure function, fed by the established-floor check, and be the
# only pendingStartSeen/followLoadTimer gate inside TryGetLocalPlayerPosition.
function Get-MethodBody([string]$text, [string]$header) {
    $m = [regex]::Matches($text, '(?ms)^        ' + [regex]::Escape($header) + '.*?^        \}')
    if ($m.Count -ne 1) { throw ('Method body not found exactly once: ' + $header) }
    return $m[0].Value
}
$poseBody = Get-MethodBody $modText 'private bool TryGetLocalPlayerPosition(out Vector3 pos)'
if ($poseBody -notmatch 'string gate = FloorWindowState\.PoseGate\(pendingStartSeen, followLoadTimer >= 0f,\s*pendingStartSeen && ClientFloorEstablished\(\)\);\s*if \(gate != null\) \{ poseGate = gate; return false; \}') {
    throw 'TryGetLocalPlayerPosition does not gate on FloorWindowState.PoseGate with ClientFloorEstablished'
}
if (([regex]::Matches($poseBody, 'pendingStartSeen')).Count -ne 2 -or ([regex]::Matches($poseBody, 'followLoadTimer')).Count -ne 1) {
    throw 'TryGetLocalPlayerPosition has another pendingStartSeen/followLoadTimer gate besides PoseGate'
}
$floorsText = [IO.File]::ReadAllText($source)
$readyCore = [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerFloorReadyCore.cs'))
if ($floorsText -notmatch '(?s)SendTo\(ready, manualPeer\);(?:(?!return;).)*floorReadyCore\.RecordReadySent\(sessionEpoch, myFloor\);' -or
    $readyCore -notmatch 'RecordReadySent\(uint epoch, int floor\)\s*\{\s*clientReadyAdvertisedEpoch = epoch;\s*clientReadyAdvertisedFloor = floor;\s*\}' -or
    $readyCore -notmatch 'HasAdvertised\(uint epoch, int floor\)\s*\{\s*return clientReadyAdvertisedEpoch == epoch && clientReadyAdvertisedFloor == floor;\s*\}') {
    throw 'MsgFloorReady send does not record the advertised floor'
}
$established = Get-MethodBody $floorsText 'private bool ClientFloorEstablished()'
foreach ($term in @('floor.epoch == sessionEpoch', 'floor.generation == myFloor', 'floorReadyCore.HasAdvertised(sessionEpoch, floor.generation)',
        'lastFollowedFloor == floor.generation', 'clientLoadingFloor == null',
        'FloorAlreadyStandsHere(floor)')) {
    if (-not $established.Contains($term)) { throw ('ClientFloorEstablished lost: ' + $term) }
}
$reset = Get-MethodBody $floorsText 'private void ResetFloorDescriptors()'
if ($reset -notmatch 'floorReadyCore\.ForgetAdvertisement\(\);' -or
    $readyCore -notmatch 'ForgetAdvertisement\(\)\s*\{\s*clientReadyAdvertisedEpoch = 0u;\s*clientReadyAdvertisedFloor = -1;\s*\}') {
    throw 'ResetFloorDescriptors does not forget the advertised-ready floor'
}
Write-Host 'PASS pose gate bound to FloorWindowState.PoseGate, ClientFloorEstablished and the advertised-ready floor'

$d1 = $block.Replace("if (timer > 0f) return timer > dt ? timer - dt : 0f;", "return timer > dt ? timer - dt : 0f;").Replace("                return timer;", "")
if ($d1 -eq $block) { throw 'D1 mutation anchor not found' }
Write-Host '=== mutation: D1 guard removed'
Invoke-Case 'mut-d1-no-guard' $d1 $false

$d2 = $block.Replace("                return -1f;", "                return descriptorMatches ? -1f : timer;")
if ($d2 -eq $block) { throw 'D2 mutation anchor not found' }
Write-Host '=== mutation: D2 equality reverted'
Invoke-Case 'mut-d2-equality' $d2 $false

$p1 = $block.Replace('if (pendingStart && !floorEstablished) return "pending-start";', 'if (pendingStart) return "pending-start";')
if ($p1 -eq $block) { throw 'pose gate mutation anchor not found' }
Write-Host '=== mutation: pose gate ignores the established floor'
Invoke-Case 'mut-pose-established-ignored' $p1 $false

$p2 = $block.Replace('if (followWindow) return pendingStart', 'if (followWindow && !floorEstablished) return pendingStart')
if ($p2 -eq $block) { throw 'pose window mutation anchor not found' }
Write-Host '=== mutation: established floor bypasses the floor change window'
Invoke-Case 'mut-pose-window-bypassed' $p2 $false

Write-Host "SUMMARY PASS run=$run"