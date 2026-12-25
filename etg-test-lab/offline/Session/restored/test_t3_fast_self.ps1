#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$lab = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
$runner = Join-Path $lab 'offline/Gameplay/t3_fast.ps1'
# Load only the audit path. No recursion when ticket 02 itself runs this test.
. $runner -CheckDisjoint
if ($Before -cne '112eb3a7') { throw "Unexpected default baseline $Before" }

# Validate the routes actually used by the runner, not a second ticket inventory.
$actual = Get-T3Plan
$expectedMissing = @('test_track_f3_state.ps1','test_track_i5_state.ps1','test_track_l5_sites.ps1',
                     'test_track_m1_sites.ps1','test_track_n4_state.ps1','test_track_p2_state.ps1')
$missing = @()
$routed = 0
foreach ($id in $actual.Keys) {
    foreach ($route in $actual[$id]) {
        $path = Resolve-T3Route $lab $route
        if (!$route.Contains('/')) {
            if ($path) { throw "Blocked entry resolved as a script: $route" }
            $missing += $route
            Write-Host "T3 route self-test [$id]: expected missing $route (BLOCKED, not executed)"
        } else {
            if (!$path -or [IO.Path]::GetRelativePath($lab,$path).Replace('\','/') -cne $route) {
                throw "Missing or misrouted [$id] $route"
            }
            $routed++
        }
    }
}
if (($missing | Sort-Object) -join ',' -cne (($expectedMissing | Sort-Object) -join ',')) {
    throw "Missing contract set changed: $missing"
}
# A relocated or restored contract must be explicitly routed, not left blocked.
$restored = @(Get-ChildItem (Join-Path $lab 'offline'),(Join-Path $lab 'contracts') -Recurse -File -Filter 'test_*.ps1' |
    Where-Object { $missing -contains $_.Name })
if ($restored.Count) { throw "Blocked contracts now exist: $($restored.FullName)" }
Write-Host "T3 routes: $routed resolved (not executed); $($missing.Count) missing/BLOCKED"
function Expect-T3Error([scriptblock]$Action, [string]$Prefix) {
    try { & $Action } catch {
        if ($_.Exception.Message.StartsWith($Prefix)) { return }
        throw
    }
    throw "Expected $Prefix rejection"
}
$badPlan = Get-T3Plan
$badPlan['02'] += $badPlan['01'][0]
Expect-T3Error { Assert-T3Disjoint $badPlan (Join-Path $lab 'support/t3') } 'Duplicate script'

# An unknown ticket must not fall through to ALL. Exercise a disposable copy of
# the real CLI with a fixed-name stand-in, never a caller-supplied script path.
$temp = Join-Path ([IO.Path]::GetTempPath()) ('t3-self-' + [guid]::NewGuid().ToString('N'))
$work = New-Item -ItemType Directory -Path $temp
try {
    $fixtureLab = Join-Path $temp 'lab'
    $copy = Join-Path $fixtureLab 'offline/Gameplay/t3_fast.ps1'
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $copy))
    Copy-Item -LiteralPath $runner -Destination $copy
    $stub = Join-Path $fixtureLab 'offline/Session/restored/test_t3_fast_self.ps1'
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $stub))
    Set-Content -LiteralPath $stub -Value 'Write-Host "T3_NEGATIVE_RAN"; exit 37'
    $invalid = (& pwsh -NoProfile -NonInteractive -File $copy -Ticket 13 2>&1 | Out-String)
    if ($LASTEXITCODE -eq 0 -or $invalid -notmatch 'Ticket' -or $invalid -match 'T3_NEGATIVE_RAN') {
        throw "Unknown ticket was not rejected: $invalid"
    }
    $failed = (& pwsh -NoProfile -NonInteractive -File $copy -Ticket 02 2>&1 | Out-String)
    if ($LASTEXITCODE -eq 0 -or $failed -notmatch 'T3_NEGATIVE_RAN' -or
        $failed -notmatch '\[02\] test_t3_fast_self\.ps1 exit=37 elapsed=\d+ms FAIL' -or
        $failed -notmatch 'FAIL T3 scripts=1 failed=1') {
        throw "Failure not propagated: $failed"
    }
    Write-Host 'PASS unknown ticket rejected; synthetic exit=37 reported FAIL and returned nonzero'
    $blockedRun = (& pwsh -NoProfile -NonInteractive -File $copy -Ticket 04 2>&1 | Out-String)
    if ($LASTEXITCODE -eq 0 -or $blockedRun -notmatch 'test_track_f3_state\.ps1 exit=-1 elapsed=\d+ms BLOCKED' -or
        $blockedRun -notmatch 'failed=0 blocked=7') { throw "Missing contract was not reported as blocked: $blockedRun" }
    $dir = Join-Path $temp 't3'
    foreach ($id in '01','02') {
        $folder = New-Item -ItemType Directory -Path (Join-Path $dir $id)
        Set-Content -LiteralPath (Join-Path $folder.FullName 'one.ps1') -Value '# shard'
    }
    Expect-T3Error { Assert-T3Disjoint $actual $dir } 'Duplicate shard'
    Write-Host 'PASS duplicate script and duplicate shard rejected'

    # A pending decoy must not substitute for the canonical ticket entry.
    $route = @($actual.Values | ForEach-Object { $_ } | Where-Object { $_ -like '*/test_steam_packet_membership.ps1' })
    if ($route.Count -ne 1 -or $route[0] -cne 'offline/Networking/test_steam_packet_membership.ps1') {
        throw 'Expected one canonical Steam membership route'
    }
    $pending = Join-Path $fixtureLab 'support/contracts-pending/test_steam_packet_membership.ps1'
    $canonical = Join-Path $fixtureLab $route[0]
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $pending))
    Set-Content -LiteralPath $pending -Value '# decoy'
    if (Resolve-T3Route $fixtureLab $route[0]) { throw 'Pending fallback must not run' }
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $canonical))
    Set-Content -LiteralPath $canonical -Value '# canonical'
    if ((Resolve-T3Route $fixtureLab $route[0]) -cne $canonical) { throw 'Canonical membership must win' }
    Write-Host 'PASS missing scripts block; pending-only rejected; canonical membership selected'
} finally {
    $owned = Get-Item -LiteralPath $temp -Force
    if ($owned.FullName -ne $work.FullName -or $owned.LinkType -or $owned.Name -notmatch '^t3-self-[0-9a-f]{32}$') {
        throw 'Unexpected self-test scratch; cleanup refused'
    }
    Remove-Item -LiteralPath $temp -Recurse -Force
}
if (Test-Path -LiteralPath $temp) { throw 'Self-test scratch remains' }
Write-Host 'PASS T3 fast self-test'
