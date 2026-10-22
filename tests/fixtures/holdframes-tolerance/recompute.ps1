#requires -Version 7.0
<#
.SYNOPSIS
  #284-b1 v2 offline gate: recompute epoch1 6-run distribution, validate v2 record, run analyzer, negative controls.
.DESCRIPTION
  Writes only under <Root>/build/lane-284-b1/gates/. No native, no build, no src/tests writes.
#>
param(
  [string]$Stamp = (Get-Date -Format 'yyyyMMdd-HHmmss-fff'),
  [string]$Root = ''
)
$ErrorActionPreference = 'Stop'
$NL = [string][char]10
if ([string]::IsNullOrWhiteSpace($Root)) { $Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$Root = [IO.Path]::GetFullPath($Root)
$lane = Join-Path $Root 'build/lane-284-b1'
$recordPath = Join-Path $lane 'holdframes-baseline-20261023-v2.json'
$statsPath = Join-Path $lane 'stats.json'
$helper = Join-Path $Root 'tests/holdframes_tolerance.ps1'
$analyzer = Join-Path $Root 'tests/analyze_holdframes_band.ps1'
$gateRoot = Join-Path $lane ('gates/' + $Stamp)
New-Item -ItemType Directory -Force -Path $gateRoot | Out-Null
. $helper

$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Id, [bool]$Ok, [string]$Detail) {
  $script:checks.Add([pscustomobject]@{ id = $Id; ok = $Ok; detail = $Detail })
}
function Get-Sha256([string]$Path) { return (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant() }
function Near([double]$A, [double]$B, [double]$Tol = 0.0001) { return ([Math]::Abs($A - $B) -le $Tol) }

$record = Get-Content -Raw -LiteralPath $recordPath | ConvertFrom-Json
$stats = Get-Content -Raw -LiteralPath $statsPath | ConvertFrom-Json
$runs = @($record.runs)
$flat = New-Object System.Collections.Generic.List[double]
$sourceChecks = New-Object System.Collections.Generic.List[object]
foreach ($run in $runs) {
  $sourcePath = Join-Path $Root $run.source.Split('#')[0]
  $exists = Test-Path -LiteralPath $sourcePath -PathType Leaf
  $shaOk = $false; $values = @()
  if ($exists) {
    $shaOk = ((Get-Sha256 $sourcePath) -eq ([string]$run.source_sha256).ToLowerInvariant())
    if ($run.source -match '#native-281-r1\.a\.holdFrames') { $j = Get-Content -Raw -LiteralPath $sourcePath | ConvertFrom-Json; $values = @($j.'native-281-r1'.a.holdFrames) }
    elseif ($run.source -match '#native-281-r2\.a\.holdFrames') { $j = Get-Content -Raw -LiteralPath $sourcePath | ConvertFrom-Json; $values = @($j.'native-281-r2'.a.holdFrames) }
    else { $j = Get-Content -Raw -LiteralPath $sourcePath | ConvertFrom-Json; $values = @($j.invocations | ForEach-Object { $_.holdFrames }) }
  }
  $valuesOk = ($values.Count -eq 8)
  $equal = $valuesOk -and (@(Compare-Object -ReferenceObject @($values | ForEach-Object { [double]$_ }) -DifferenceObject @($run.values | ForEach-Object { [double]$_ }) -SyncWindow 0).Count -eq 0)
  foreach ($v in @($run.values)) { $flat.Add([double]$v) }
  $sourceChecks.Add([pscustomobject]@{ id = $run.id; exists = $exists; sha = $shaOk; values = $equal })
}
$srcAll = $true; foreach ($s in $sourceChecks) { if (-not ($s.exists -and $s.sha -and $s.values)) { $srcAll = $false } }
Add-Check 'G0a-sources-sha-values' $srcAll (($sourceChecks | ForEach-Object { $_.id + ':exists=' + $_.exists + ',sha=' + $_.sha + ',values=' + $_.values }) -join ' ')

$st = Get-HoldFramesStats -Values ([double[]]$flat.ToArray())
$band = Get-HoldFramesBand -Values ([double[]]$flat.ToArray()) -Multiplier 1.5
$derivedOk = ($st.n -eq [int]$record.derived.n_values) -and ($st.min -eq [double]$record.derived.min) -and ($st.max -eq [double]$record.derived.max) -and
  (Near $st.iqr ([double]$record.derived.iqr)) -and (Near $st.mean ([double]$record.derived.mean)) -and (Near $st.sd ([double]$record.derived.sd)) -and
  (Near $st.p25 ([double]$record.derived.p25)) -and (Near $st.p50 ([double]$record.derived.p50)) -and (Near $st.p75 ([double]$record.derived.p75))
$bandOk = ([int]$band.Low -eq [int]$record.frozen_band.low) -and ([int]$band.High -eq [int]$record.frozen_band.high) -and (Near ([double]$record.frozen_band.multiplier) 1.5)
$statsOk = ([int]$stats.pooled.n_values -eq $st.n) -and ([int]$stats.pooled.min -eq [int]$st.min) -and ([int]$stats.pooled.max -eq [int]$st.max) -and
  (Near ([double]$stats.pooled.iqr) $st.iqr) -and (Near ([double]$stats.pooled.mean) $st.mean) -and (Near ([double]$stats.pooled.sd) $st.sd) -and
  ([int]$stats.frozen_band.low -eq [int]$band.Low) -and ([int]$stats.frozen_band.high -eq [int]$band.High)
Add-Check 'G0b-recompute-derived' ($derivedOk -and $bandOk -and $statsOk) ("n=$($st.n) min=$($st.min) max=$($st.max) iqr=$($st.iqr) mean=$($st.mean) sd=$($st.sd) band=[$($band.Low),$($band.High)] derivedOk=$derivedOk bandOk=$bandOk statsOk=$statsOk")

$frozen = Test-HoldFramesRecordFrozen -Record $record
Add-Check 'G1-record-frozen' ([bool]$frozen.Ok) ("Ok=$($frozen.Ok) Reason=$($frozen.Reason) band=[$($record.frozen_band.low),$($record.frozen_band.high)] k=$($record.frozen_band.multiplier) N=$($record.derived.n_values)")

$identityOk = $true; $identityDetail = New-Object System.Collections.Generic.List[string]
foreach ($prop in $record.scenario_identity_current_main.files.PSObject.Properties) {
  $p = Join-Path $Root $prop.Name
  $h = Get-Sha256 $p
  $ok = ($h -eq ([string]$prop.Value).ToLowerInvariant())
  if (-not $ok) { $identityOk = $false }
  $identityDetail.Add($prop.Name + '=' + $ok)
}
Add-Check 'G6-identity-5-files' $identityOk ($identityDetail -join ' ')

$epochOk = ([int]$record.epoch.sample_epoch -eq 1) -and ([int]$record.epoch.lane_baseline_epoch -eq 3) -and ([string]$record.epoch.policy -match 'no-epoch3-samples')
Add-Check 'G6b-epoch-policy' $epochOk ("sample_epoch=$($record.epoch.sample_epoch) baseline_epoch=$($record.epoch.lane_baseline_epoch) policy=$($record.epoch.policy)")

$pwshPath = (Get-Process -Id $PID).Path
$analyzeResults = New-Object System.Collections.Generic.List[object]
$insRoot = Join-Path $gateRoot 'instances'
New-Item -ItemType Directory -Force -Path $insRoot | Out-Null
foreach ($run in $runs) {
  $isSummary = $run.source -match '#native-281-'
  if ($isSummary) {
    $doc = [ordered]@{ schema = 1; issue = 284; instanceId = 'metalgearrat-laser-hold'; role = 'A'; measurement = 'Performance'; status = 'RECONSTRUCTED_FROM_SOURCE_VALUES'
      invocations = @(); keptInvocations = 8; validatedInvocations = 8; windowFrames = 5404; holdFrames = 0.0 }
    $sum = 0.0; $i = 0
    foreach ($v in @($run.values)) { $doc.invocations += [ordered]@{ round = $i; seed = (1000003 + $i); usable = $true; holdFrames = [double]$v }; $sum += [double]$v; $i++ }
    $doc.holdFrames = $sum
    $inst = Join-Path $insRoot ($run.id + '-reconstructed.json')
    $doc | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $inst -Encoding utf8
    $kind = 'reconstructed'
  } else {
    $inst = Join-Path $Root $run.source
    $kind = 'receipt'
  }
  $outDir = Join-Path $gateRoot ('analyze/' + $run.id)
  $arguments = @('-NoProfile','-File',$analyzer,'-InstanceJson',$inst,'-Fixture',$recordPath,'-Out',$outDir)
  $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
  try { $null = & $pwshPath @arguments 2>&1; $code = $LASTEXITCODE } finally { $ErrorActionPreference = $old }
  $resPath = Join-Path $outDir 'result.json'
  $status = 'MISSING'; $outside = -1
  if (Test-Path -LiteralPath $resPath) { $res = Get-Content -Raw -LiteralPath $resPath | ConvertFrom-Json; $status = [string]$res.status; $outside = @($res.outside).Count }
  $ok = ($code -eq 0) -and ($status -eq 'PASS') -and ($outside -eq 0)
  $analyzeResults.Add([pscustomobject]@{ id = $run.id; kind = $kind; exit = $code; status = $status; outside = $outside; ok = $ok })
}
$analyzeAll = (@($analyzeResults | Where-Object { -not $_.ok }).Count -eq 0)
Add-Check 'G2-analyzer-6-runs' $analyzeAll (($analyzeResults | ForEach-Object { $_.id + '(' + $_.kind + '):exit=' + $_.exit + ',status=' + $_.status + ',outside=' + $_.outside }) -join ' ')

$negRoot = Join-Path $gateRoot 'negative'
New-Item -ItemType Directory -Force -Path $negRoot | Out-Null
$neg = New-Object System.Collections.Generic.List[object]
$n1 = Get-Content -Raw -LiteralPath $recordPath | ConvertFrom-Json; $n1.frozen_band.low = [int]$record.frozen_band.low - 1
$n1p = Join-Path $negRoot 'n1-band-tamper.json'; $n1 | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $n1p -Encoding utf8
$n1r = Test-HoldFramesRecordFrozen -Record (Get-Content -Raw -LiteralPath $n1p | ConvertFrom-Json)
$neg.Add([pscustomobject]@{ id = 'N1-band-tamper'; rejected = (-not $n1r.Ok); detail = $n1r.Reason })
$n2 = Get-Content -Raw -LiteralPath $recordPath | ConvertFrom-Json; $n2.runs = @($n2.runs)[0..1]
$n2p = Join-Path $negRoot 'n2-two-runs.json'; $n2 | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $n2p -Encoding utf8
$n2r = Test-HoldFramesRecordFrozen -Record (Get-Content -Raw -LiteralPath $n2p | ConvertFrom-Json)
$neg.Add([pscustomobject]@{ id = 'N2-sample-gate-2-runs'; rejected = (-not $n2r.Ok); detail = $n2r.Reason })
$n3 = Get-Content -Raw -LiteralPath $recordPath | ConvertFrom-Json; $n3.frozen_band.multiplier = 1.0
$n3p = Join-Path $negRoot 'n3-k-1.json'; $n3 | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $n3p -Encoding utf8
$n3r = Test-HoldFramesRecordFrozen -Record (Get-Content -Raw -LiteralPath $n3p | ConvertFrom-Json)
$neg.Add([pscustomobject]@{ id = 'N3-k-switch'; rejected = (-not $n3r.Ok); detail = $n3r.Reason })
$n4 = Get-Content -Raw -LiteralPath $recordPath | ConvertFrom-Json; $n4.epoch.sample_epoch = 3
$n4ok = -not (([int]$n4.epoch.sample_epoch -eq 1) -and ([string]$n4.epoch.policy -match 'no-epoch3-samples'))
$neg.Add([pscustomobject]@{ id = 'N4-epoch-mismatch'; rejected = $n4ok; detail = ('sample_epoch=' + $n4.epoch.sample_epoch) })
$n5 = Get-Content -Raw -LiteralPath $recordPath | ConvertFrom-Json; $n5.scenario_identity_current_main.files.'tests/MetalGearRatLaserInstance.cs' = ('0' * 64)
$n5bad = $false
foreach ($prop in $n5.scenario_identity_current_main.files.PSObject.Properties) { if ((Get-Sha256 (Join-Path $Root $prop.Name)) -ne ([string]$prop.Value).ToLowerInvariant()) { $n5bad = $true } }
$neg.Add([pscustomobject]@{ id = 'N5-identity-mismatch'; rejected = $n5bad; detail = ('identityMismatchDetected=' + $n5bad) })
$negAll = (@($neg | Where-Object { -not $_.rejected }).Count -eq 0)
Add-Check 'G3-negative-controls-5' $negAll (($neg | ForEach-Object { $_.id + ':' + $_.rejected }) -join ' ')

$oldA0 = Join-Path $Root 'tests/fixtures/holdframes-tolerance/holdframes-baseline-20261022.json'
$oldA1 = Join-Path $Root 'tests/fixtures/holdframes-tolerance/holdframes-baseline-20261023.json'
$oldOk = ((Get-Sha256 $oldA0) -eq '0a2fe7390994441fb3496b264c787981bc471c9f9353ae2cc8173f3eb92cbda7') -and ((Get-Sha256 $oldA1) -eq 'cff67506b3311c126646b2658d830ad399a4d49942915d84a3daafaf15f6dcd6')
Add-Check 'G4-old-records-unchanged' $oldOk ("a0=" + (Get-Sha256 $oldA0) + " a1=" + (Get-Sha256 $oldA1))

$fixturePath = Join-Path $Root 'tests/MetalGearRatLaserInstance.cs'
$diffText = (@(& git -C $Root diff a8134ef..HEAD -- tests/MetalGearRatLaserInstance.cs 2>&1) -join $NL)
$holdDiffLines = @($diffText -split [regex]::Escape($NL) | Where-Object { $_ -match '^[-+].*(holdFrames|metalGearRatLaserHold)' })
$oldFixture = @(& git -C $Root show a8134ef:tests/MetalGearRatLaserInstance.cs 2>&1)
$newFixture = @(Get-Content -LiteralPath $fixturePath)
$oldBlock = (@($oldFixture[1034..1059]) -join $NL)
$newBlock = (@($newFixture[1092..1117]) -join $NL)
$blockEqual = ($oldBlock -ceq $newBlock)
$countLine1 = (@($newFixture | Select-String -SimpleMatch 'metalGearRatLaserHoldFrames++').LineNumber) -join ','
$countLine2 = (@($newFixture | Select-String -SimpleMatch 'current.holdFrames++').LineNumber) -join ','
$g5ok = ($holdDiffLines.Count -eq 0) -and $blockEqual
Add-Check 'G5-count-block-invariance' $g5ok ("holdFramesDiffLines=$($holdDiffLines.Count) blockEqual=$blockEqual oldBlock=1035-1060 newBlock=1093-1118 countLines=$countLine1,$countLine2")
$blockOldSha = (Get-FileHash -Algorithm SHA256 -InputStream ([IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($oldBlock)))).Hash.ToLowerInvariant()
$blockNewSha = (Get-FileHash -Algorithm SHA256 -InputStream ([IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($newBlock)))).Hash.ToLowerInvariant()

$failed = @($checks | Where-Object { -not $_.ok })
$status = if ($failed.Count -eq 0) { 'PASS' } else { 'FAIL' }
$result = New-Object System.Collections.Specialized.OrderedDictionary
$result.Add('schema', 'etgm-holdframes-v2-gate/v1')
$result.Add('ticket', 284)
$result.Add('lane', 'lane-284-b1')
$result.Add('task', 'task-29')
$result.Add('stamp', [string]$Stamp)
$result.Add('generatedAt', (Get-Date).ToString('o'))
$result.Add('status', [string]$status)
$result.Add('nativeUnityExecution', $false)
$result.Add('writes', [string]$gateRoot)
$inputMap = New-Object System.Collections.Specialized.OrderedDictionary
$inputMap.Add('record', (Get-Sha256 $recordPath))
$inputMap.Add('stats', (Get-Sha256 $statsPath))
$inputMap.Add('helper', (Get-Sha256 $helper))
$inputMap.Add('plan', (Get-Sha256 (Join-Path $lane 'plan.md')))
$result.Add('inputs', $inputMap)
$bandMap = New-Object System.Collections.Specialized.OrderedDictionary
$bandMap.Add('low', [int]$band.Low)
$bandMap.Add('high', [int]$band.High)
$bandMap.Add('multiplier', 1.5)
$bandMap.Add('n', [int]$st.n)
$bandMap.Add('min', [double]$st.min)
$bandMap.Add('max', [double]$st.max)
$bandMap.Add('iqr', [double]$st.iqr)
$bandMap.Add('mean', [double]$st.mean)
$bandMap.Add('sd', [double]$st.sd)
$result.Add('band', $bandMap)
$result.Add('checks', $checks)
$result.Add('sourceChecks', $sourceChecks)
$result.Add('analyzer', $analyzeResults)
$result.Add('negativeControls', $neg)
$countMap = New-Object System.Collections.Specialized.OrderedDictionary
$countMap.Add('holdFramesDiffLines', [int]$holdDiffLines.Count)
$countMap.Add('blockEqual', [bool]$blockEqual)
$countMap.Add('oldBlockSha256', [string]$blockOldSha)
$countMap.Add('newBlockSha256', [string]$blockNewSha)
$countMap.Add('oldRange', '1035-1060')
$countMap.Add('newRange', '1093-1118')
$result.Add('countBlock', $countMap)
$resultPath = Join-Path $gateRoot 'result.json'
$result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $resultPath -Encoding utf8
Write-Host ('HOLDFRAMES-V2-GATE ' + $status + ' ' + $resultPath)
foreach ($c in $checks) { Write-Host ('HOLDFRAMES-V2-CHECK ' + $(if ($c.ok) { 'PASS' } else { 'FAIL' }) + ' ' + $c.id + ' :: ' + $c.detail) }
if ($status -ne 'PASS') { exit 1 }
exit 0
