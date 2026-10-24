
<#
  cleanup-gate.ps1  -  DELETE PRE-CHECK GATE (hard rule, same level as tools/go_precheck.ps1)

  WHY THIS EXISTS
    2026-10-24, twice in one batch, the cleanup deleted receipts the coordinator
    had asked me to keep:
      (1) keep patterns anchored as '^name$'  -> nested files never matched
      (2) keep patterns anchored as '(.*/)?name$' -> Windows paths use '\', so
          the '/' prefix never matched either
    Root cause is not a typo: "keep rules verified by eye" is a broken design.
    So: normalize every relative path to '/' before matching, and REFUSE TO DELETE
    unless every must-keep path is present AND matched by the keep set.

  CONTRACT
    Default is DRY RUN: nothing is deleted, it only reports.
      KEEP_MATCH=<matched>/<expected>
      one line per expected path:  EXPECT <path>  exists=<True|False>  matched=<True|False>  keep=<True|False>
    If any expected path is missing or unmatched  ->  GATE=ABORT, exit 2, zero deletions.
    Only -Apply (after a passing gate) deletes the non-keep files, then re-verifies
    that every expected path survived  ->  POSTCHECK=ok, exit 0.

  USAGE
    # dry run, expectations auto-derived from the output layout
    pwsh -NoProfile -File build/cleanup-gate.ps1 -Out <outDir>
    # dry run with an explicit must-keep list (relative to -Out, '\' or '/' both ok)
    pwsh -NoProfile -File build/cleanup-gate.ps1 -Out <outDir> -Expect A/projectile-instance.json,B/projectile-instance.json
    # real delete, only when the dry run passed
    pwsh -NoProfile -File build/cleanup-gate.ps1 -Out <outDir> -Expect ... -Apply
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)][string]$Out,
  [string[]]$Expect = @(),
  [switch]$Apply
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { "GATE=ABORT reason=out-missing $Out"; exit 2 }
$root = (Resolve-Path -LiteralPath $Out).Path

# --- keep set: every pattern is written against a '/'-normalized relative path ---
$keepPatterns = @(
  '(?i)^(.*/)?projectile-instance\.json$'          # per-role summary
  '(?i)^(.*/)?receipts/.*\.json$'                  # per-case receipts at any depth
  '(?i)^(.*/)?wrapper-result\.json$'
  '(?i)^(.*/)?[^/]*analysis[^/]*\.(json|csv|txt)$'  # *-analysis.json/.csv/.txt
  '(?i)^(.*/)?live-authorization\.json$'
  '(?i)^(.*/)?result\.json$'
  '(?i)^(.*/)?source-hashes\.json$'
  '(?i)^(.*/)?process-finalization\.json$'
  '(?i)^(.*/)?network-result\.json$'
  '(?i)^(.*/)?receipt-native.*\.json$'             # my own window receipts
  '(?i)^(.*/)?save-backup-.*\.manifest\.json$'
  '(?i)^(.*/)?receipt\.json$'                     # old wrappers: boot receipt (root)
  '(?i)^(.*/)?case-result\.json$'                  # old wrappers: per-run verdict
  '(?i)^(.*/)?[^/]*boss-assembly[^/]*\.json$'      # #91 pilot / #298 C8: gather + boarding evidence
  '(?i)^(.*/)?cleanup-(dryrun|apply)[^/]*\.(txt|json)$'  # cleanup evidence itself (dry-run gate exposed this gap)
  '(?i)^(.*/)?[^/]*-progression-floor[^/]*\.json$'   # per-floor A/B fingerprint evidence (pilot)
  '(?i)^(.*/)?[^/]*floor-progression[^/]*\.(json|tsv)$'
)
function Test-Keep([string]$norm) {
  if ($norm -match '(^|/)inputs/') { return $false }
  foreach ($p in $keepPatterns) { if ($norm -match $p) { return $true } }
  return $false
}

$files = @(Get-ChildItem -LiteralPath $root -Recurse -File -Force)
$rows = foreach ($f in $files) {
  $norm = $f.FullName.Substring($root.Length + 1) -replace '\\', '/'
  [pscustomobject]@{ file = $f; rel = $norm; keep = (Test-Keep $norm); bytes = $f.Length }
}
$rows = @($rows)
$keepRows = @($rows | Where-Object { $_.keep })
$delRows = @($rows | Where-Object { -not $_.keep })

# --- expectations: explicit, or auto-derived from the role/receipt layout ---
if ($Expect.Count -eq 0) {
  $auto = @()
  # roles may live at any depth ( <out>/<role> or <out>/runs/<run>/<role> ), so derive
  # from the per-role summary files themselves instead of scanning only the root.
  foreach ($s in @(Get-ChildItem -LiteralPath $root -Recurse -File -Filter 'projectile-instance.json' -Force)) {
    $rel = $s.FullName.Substring($root.Length + 1) -replace '\\', '/'
    if ($rel -notmatch '(^|/)inputs/') { $auto += $rel }
  }
  foreach ($r in @(Get-ChildItem -LiteralPath $root -Recurse -File -Filter '*.json' -Force)) {
    $n = $r.FullName.Substring($root.Length + 1) -replace '\\', '/'
    if ($n -match '/receipts/') { $auto += $n }
  }
  $docNames = @('wrapper-result.json', 'receipt.json', 'case-result.json', 'live-authorization.json',
                'result.json', 'source-hashes.json', 'process-finalization.json', 'network-result.json')
  foreach ($doc in @(Get-ChildItem -LiteralPath $root -Recurse -File -Force)) {
    if ($docNames -contains $doc.Name -or $doc.Name -match 'analysis') {
      $auto += ($doc.FullName.Substring($root.Length + 1) -replace '\\', '/')
    }
  }
  $Expect = $auto
  "EXPECT_SOURCE=auto-derived count=$($Expect.Count)"
} else {
  "EXPECT_SOURCE=explicit argv_elements=$($Expect.Count) (comma lists are split below)"
}

# -Expect accepts a comma-separated list inside one argv element (pwsh -File does not split on commas),
# and '\' or '/' separators alike; normalize to '/', trim, de-duplicate.
$normExpect = @($Expect | ForEach-Object { $_ -split ',' } | ForEach-Object { ($_ -replace '\\', '/').Trim().TrimStart('/') } | Where-Object { $_ } | Select-Object -Unique)
"EXPECT_TOTAL=$($normExpect.Count)"
$bad = @()
$matched = 0
foreach ($e in $normExpect) {
  $onDisk = Test-Path -LiteralPath (Join-Path $root ($e -replace '/', '\'))
  $inKeepSet = (Test-Keep $e)
  $survives = $false
  if ($onDisk -and $inKeepSet) { $survives = $true; $matched++ }
  "EXPECT $e  exists=$onDisk  matched=$inKeepSet  survives=$survives"
  if (-not $survives) { $bad += $e }
}
"KEEP_MATCH=$matched/$($normExpect.Count)"
"KEEP_FILES=$($keepRows.Count) KEEP_BYTES=$([long](($keepRows | Measure-Object bytes -Sum).Sum))"
"DELETE_FILES=$($delRows.Count) DELETE_BYTES=$([long](($delRows | Measure-Object bytes -Sum).Sum))"
"TOTAL_BEFORE_FILES=$($rows.Count) TOTAL_BEFORE_BYTES=$([long](($rows | Measure-Object bytes -Sum).Sum))"

if ($bad.Count -gt 0 -or $normExpect.Count -eq 0) {
  "GATE=ABORT expected_not_kept=$($bad.Count) expected_total=$($normExpect.Count)"
  $bad | ForEach-Object { "  WOULD_LOSE $_" }
  "NOTHING_DELETED=True"
  exit 2
}
"GATE=PASS expected=$($normExpect.Count) matched=$matched"

if (-not $Apply) {
  "DRY_RUN=True NOTHING_DELETED=True"
  $keepRows | Sort-Object rel | ForEach-Object { "  KEEP $($_.rel)  $($_.bytes)B" }
  exit 0
}

$beforeBytes = [long](($rows | Measure-Object bytes -Sum).Sum)
foreach ($r in $delRows) { Remove-Item -LiteralPath $r.file.FullName -Force -ErrorAction SilentlyContinue }
$pruned = 0
foreach ($d in @(Get-ChildItem -LiteralPath $root -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending)) {
  if (-not (Get-ChildItem -LiteralPath $d.FullName -Force -ErrorAction SilentlyContinue)) {
    Remove-Item -LiteralPath $d.FullName -Force -ErrorAction SilentlyContinue; $pruned++
  }
}
$after = @(Get-ChildItem -LiteralPath $root -Recurse -File -Force)
$afterBytes = [long](($after | Measure-Object Length -Sum).Sum)
$lost = @()
foreach ($e in $normExpect) { if (-not (Test-Path -LiteralPath (Join-Path $root ($e -replace '/', '\')))) { $lost += $e } }
"APPLIED=True"
"PRUNED_DIRS=$pruned"
"AFTER_FILES=$($after.Count) AFTER_BYTES=$afterBytes"
"RELEASED_BYTES=$($beforeBytes - $afterBytes)"
if ($lost.Count -gt 0) { "POSTCHECK=failed lost=$($lost.Count)"; $lost | ForEach-Object { "  LOST $_" }; exit 3 }
"POSTCHECK=ok expected=$($normExpect.Count) all_present=True"
exit 0
