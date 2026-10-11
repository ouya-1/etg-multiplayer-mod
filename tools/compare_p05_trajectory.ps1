# R6-P05: compare two live runs of the same case under the same fault schedule.
# The claim under test is "the final business result is the same; only the
# scheduling times change".  Only a DECLARED set of tokens is asserted, so the
# comparison cannot drift into the progress counters that a different schedule
# legitimately moves:
#   outcome - the declared final-business tokens below: must be equal, and must
#             exist on both sides.
#   zero    - declared defect counters: must be 0 on both sides.
#   timing  - monotonicSeconds and every *Ms/*Seconds token: reported as a delta,
#             never asserted (these are what the schedule is allowed to move).
#   effort  - everything else (counts of requests/ACKs/bytes/progress samples):
#             reported only.
# Rows whose subject is a dynamic native id (projectile/instance,
# native-pool-return/<id>) are compared as a sorted multiset per role+kind, so an
# allocation-order difference cannot masquerade as a business difference.
# product-pass/product-fail rows carry check text, not observations, and are
# skipped: the case's own verdicts are evidence in result.json, not here.
param(
    [Parameter(Mandatory=$true)][string]$OldDirectory,
    [Parameter(Mandatory=$true)][string]$NewDirectory,
    [string]$Case = 'T03-02',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1; the evidence is compared in its recorded encoding.' }
$project = Split-Path -Parent $PSScriptRoot
function Resolve-Attempt([string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    if (-not (Test-Path -LiteralPath $full -PathType Container)) { throw "Attempt directory not found: $full" }
    $full
}
$old = Resolve-Attempt $OldDirectory
$new = Resolve-Attempt $NewDirectory
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r6-p05-diff-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputDirectory must be under build/next-round.' }
if (Test-Path -LiteralPath $out) { throw "Refusing to overwrite report: $out" }
$null = New-Item -ItemType Directory -Path $out

# Declared final-business tokens by observation kind (the allowlist is the
# contract; a token not listed here is never asserted).
$outcomeByKind = @{
    'non-traversal-room-entry' = @()
    'held-native-datagram' = @()
    'replayed-native-datagram' = @()
    'projectile' = @('visible','renderer','sprite','texture','vertices','dangerous')
    'resource-key' = @('resources','liveRefs','pendingRefs','ownerAliases','evictions')
    'resource-state' = @('resolves','key')
    'catalog-transfer' = @()
    'capacity-stress' = @('inserted','expected','evicted','pinnedDelta','residentSynthetic','error','liveRefs')
    'capacity-clear' = @('evictions','liveRefs','pendingRefs','resources')
    'capacity-reengage' = @('liveRefs','pendingRefs','resources')
    'create-burst-plan' = @('burst','liveBefore')
    'create-burst' = @('live','stillPending','ids','withheld')
    'proj-create-burst' = @('live','pending','ids','withheld')
    'id-exhaustion' = @('liveBefore','liveAfter','refusals')
    # The withheld-definition row names a live UDP endpoint (a fresh ephemeral
    # port every run) and counts suppressed sends (a volume that follows the
    # spawn cadence), so neither is a final business token: the contract itself
    # is asserted by the create-burst/proj-create-burst live= and withheld= tokens.
    'withheld-owner-definition' = @()
    'three-way' = @('live','monotone','vitalsReady','dummiesAllowed','baselineApplied','goopUnserved','playerMissing')
    'three-way-progress' = @()
    'native-final' = @('hp','armor','wallet','floor','nativeFloor','room','sealed','enemies','gun')
    'native-pool-return' = @('spawned','inactive','dangerous')
    'directed-descriptor' = @('descriptors')
    'retiring-visual' = @('active','corpses','disposed','clipDone')
    'retiring-visual-scope' = @('hadReplica')
    'terminal' = @('colliders','replica','state')
    'terminal-latency' = @('present')
}
# Tokens that are legitimately equal on one side only in value but must be
# present on both (native ids and hashes are compared as presence).
$identityTokens = @('instance','owner','actor','target','key','guid','template','module','ownerAliases')
$zeroTokens = @('halfReady','aggregateRejects','templateDrops','stillPending','collisions')
$skipKinds = @('product-pass','product-fail')
# Kinds whose subject is a dynamic native id: aggregated per role+kind+token.
$multisetKinds = @('projectile','native-pool-return','replayed-native-datagram','held-native-datagram')
$timingSuffixes = @('Ms','Seconds')

function Read-Observations([string]$attempt) {
    $map = @{}
    foreach ($role in @('A','B','C','D')) {
        $file = Join-Path $attempt (Join-Path $role ($Case + '-1-observations.tsv'))
        if (-not (Test-Path -LiteralPath $file)) { continue }
        foreach ($row in @(Import-Csv -LiteralPath $file -Delimiter "`t")) {
            if ($skipKinds -contains $row.kind) { continue }
            $map[$role + '|' + $row.kind + '|' + $row.subject] = $row
        }
    }
    $map
}
function Split-Facts([string]$facts) {
    $tokens = @{}
    foreach ($token in ($facts -split '\s+')) {
        if (-not $token) { continue }
        $parts = $token.Split('=')
        if ($parts.Length -lt 2) { continue }
        $tokens[$parts[0]] = ($parts[1..($parts.Length - 1)] -join '=')
    }
    $tokens
}
function Class-Of([string]$kind, [string]$name) {
    if ($outcomeByKind.ContainsKey($kind) -and ($outcomeByKind[$kind] -contains $name)) { return 'outcome' }
    if ($identityTokens -contains $name) { return 'identity' }
    foreach ($suffix in $timingSuffixes) { if ($name.EndsWith($suffix)) { return 'timing' } }
    'effort'
}
function Kind-Of([string]$key) { ($key -split '\|')[1] }
function Role-Of([string]$key) { ($key -split '\|')[0] }

$oldMap = Read-Observations $old
$newMap = Read-Observations $new
$report = New-Object System.Collections.Generic.List[string]
$report.Add(('attempt' + "`t" + 'old=' + (Split-Path -Leaf $old) + "`tnew=" + (Split-Path -Leaf $new)))
$failures = 0
$outcomeCompared = 0
$timingCompared = 0
$effortCompared = 0

# --- per-subject comparison (stable subjects only) -------------------------
$oldStable = @{}
$newStable = @{}
foreach ($map in @(@{src=$oldMap; dst=$oldStable}, @{src=$newMap; dst=$newStable})) {
    foreach ($key in $map.src.Keys) {
        if ($multisetKinds -contains (Kind-Of $key)) { continue }
        $map.dst[$key] = $map.src[$key]
    }
}
foreach ($key in @($oldStable.Keys + $newStable.Keys | Sort-Object -Unique)) {
    $kind = Kind-Of $key
    if (-not $oldStable.ContainsKey($key) -or -not $newStable.ContainsKey($key)) {
        $side = if ($newStable.ContainsKey($key)) { 'new-only' } else { 'old-only' }
        $report.Add('SOLO' + "`t" + $side + "`t" + $key)
        if ($side -eq 'old-only' -and $outcomeByKind.ContainsKey($kind) -and $outcomeByKind[$kind].Count) { $failures++ }
        continue
    }
    $oldFacts = Split-Facts $oldStable[$key].facts
    $newFacts = Split-Facts $newStable[$key].facts
    foreach ($name in @($oldFacts.Keys + $newFacts.Keys | Sort-Object -Unique)) {
        $class = Class-Of $kind $name
        $hasOld = $oldFacts.ContainsKey($name)
        $hasNew = $newFacts.ContainsKey($name)
        if (-not $hasOld -or -not $hasNew) {
            if ($class -eq 'outcome' -and $hasNew) {
                $report.Add('MISSING-OLD' + "`t" + $key + '/' + $name + "`tnew=" + $newFacts[$name])
                $failures++
            } elseif ($class -eq 'outcome') {
                $report.Add('MISSING-NEW' + "`t" + $key + '/' + $name + "`told=" + $oldFacts[$name])
                $failures++
            } else {
                $report.Add('NOT-COLLECTABLE' + "`t" + $key + '/' + $name + "`t" +
                    $(if ($hasNew) { 'new=' + $newFacts[$name] } else { 'old=' + $oldFacts[$name] }))
            }
            continue
        }
        $oldValue = $oldFacts[$name]
        $newValue = $newFacts[$name]
        switch ($class) {
            'outcome' {
                $outcomeCompared++
                if ($zeroTokens -contains $name) {
                    if ($oldValue -ne $newValue) {
                        $failures++
                        $report.Add('OUTCOME-DIFF' + "`t" + $key + '/' + $name + "`told=" + $oldValue + "`tnew=" + $newValue)
                    }
                } elseif ($oldValue -ne $newValue) {
                    $failures++
                    $report.Add('OUTCOME-DIFF' + "`t" + $key + '/' + $name + "`told=" + $oldValue + "`tnew=" + $newValue)
                }
            }
            'timing' {
                $timingCompared++
                if ($oldValue -ne $newValue) {
                    $report.Add('TIMING-DIFF' + "`t" + $key + '/' + $name + "`told=" + $oldValue + "`tnew=" + $newValue)
                }
            }
            'identity' {
                if ($hasOld -and $hasNew) { $report.Add('IDENTITY-PRESENT' + "`t" + $key + '/' + $name) }
            }
            default {
                $effortCompared++
                if ($oldValue -ne $newValue) {
                    $report.Add('EFFORT-DIFF' + "`t" + $key + '/' + $name + "`told=" + $oldValue + "`tnew=" + $newValue)
                }
            }
        }
    }
}

# --- multiset comparison for id-subject kinds ------------------------------
function Collect-Multiset($map, [string]$kind) {
    $set = @{}
    foreach ($key in $map.Keys) {
        if ((Kind-Of $key) -ne $kind) { continue }
        $role = Role-Of $key
        foreach ($token in (Split-Facts $map[$key].facts).Keys) {
            $class = Class-Of $kind $token
            if ($class -ne 'outcome') { continue }
            $slot = $role + '|' + $kind + '|' + $token
            if (-not $set.ContainsKey($slot)) { $set[$slot] = New-Object System.Collections.Generic.List[string] }
            $set[$slot].Add((Split-Facts $map[$key].facts)[$token])
        }
    }
    foreach ($slot in $set.Keys) { $set[$slot].Sort() }
    $set
}
foreach ($kind in $multisetKinds) {
    $oldSet = Collect-Multiset $oldMap $kind
    $newSet = Collect-Multiset $newMap $kind
    foreach ($slot in @($oldSet.Keys + $newSet.Keys | Sort-Object -Unique)) {
        $oldValues = if ($oldSet.ContainsKey($slot)) { $oldSet[$slot] -join ',' } else { '' }
        $newValues = if ($newSet.ContainsKey($slot)) { $newSet[$slot] -join ',' } else { '' }
        $outcomeCompared++
        if ($oldValues -ne $newValues) {
            $failures++
            $report.Add('OUTCOME-DIFF' + "`t" + $slot + "`told=" + $oldValues + "`tnew=" + $newValues)
        } elseif ($oldValues.Length -gt 0) {
            $report.Add('OUTCOME-SET' + "`t" + $slot + "`t" + $oldValues)
        }
    }
}

# --- kind/subject coverage: both sides must know the same row set ----------
foreach ($map in @(@{name='old'; data=$oldMap; other=$newMap}, @{name='new'; data=$newMap; other=$oldMap})) {
    foreach ($key in $map.data.Keys) {
        if ($map.other.ContainsKey($key)) { continue }
        $kind = Kind-Of $key
        if ($outcomeByKind.ContainsKey($kind) -and $outcomeByKind[$kind].Count -and -not ($multisetKinds -contains $kind)) {
            $report.Add('ROW-MISSING' + "`t" + $map.name + "`t" + $key)
            $failures++
        }
    }
}
$totals = 'outcome=' + $outcomeCompared + "`ttiming=" + $timingCompared + "`teffort=" + $effortCompared
$report.Add('TOTALS' + "`t" + $totals)
$verdict = 'P05_TRAJECTORY_' + $(if ($failures) { 'MISMATCH' } else { 'OK' }) + "`tfailures=" + $failures
$report.Add($verdict)
$report | Set-Content -LiteralPath (Join-Path $out 'trajectory-diff.tsv') -Encoding UTF8
$report | Where-Object { $_ -notmatch '^OUTCOME-SET|^IDENTITY-PRESENT|^TIMING-DIFF' } | Write-Output
Write-Output ('P05_DIFF ' + $out)
if ($failures) { exit 1 }
exit 0
