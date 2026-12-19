#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$lab = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
$runner = Join-Path $lab 'offline/Gameplay/t3_fast.ps1'
# Load only the audit path. No recursion when ticket 02 itself runs this test.
. $runner -CheckDisjoint
if ($Before -cne '112eb3a7') { throw "Unexpected default baseline $Before" }

# Independent contract: compare membership per ticket, not just counts.
function Find-T3Case([string]$name) {
    # The runner explicitly selects the contract copy, not the historical Session duplicate.
    if ($name -ceq 'test_input_index_self.ps1') {
        $canonical = Join-Path $lab 'contracts/test_input_index_self.ps1'
        if (Test-Path -LiteralPath $canonical -PathType Leaf) { Get-Item -LiteralPath $canonical }
        return
    }
    if ($name -ceq 'test_steam_packet_membership.ps1') {
        $canonical = Join-Path $lab 'offline/Networking/test_steam_packet_membership.ps1'
        $pending = Join-Path $lab 'support/contracts-pending/test_steam_packet_membership.ps1'
        if (Test-Path -LiteralPath $canonical -PathType Leaf) {
            Get-Item -LiteralPath $canonical
        } elseif (Test-Path -LiteralPath $pending -PathType Leaf) {
            Get-Item -LiteralPath $pending
        }
        return
    }
    $cases = @(foreach ($dir in 'offline','contracts') {
        Get-ChildItem -LiteralPath (Join-Path $lab $dir) -Recurse -File -Filter $name |
            Where-Object { $_.Name -ceq $name }
    })
    if ($cases.Count -gt 1) { throw "Duplicate migrated case: $name" }
    if ($cases.Count -eq 1) { $cases[0] }
}
$membership = Find-T3Case 'test_steam_packet_membership.ps1'
if ((Resolve-T3SteamMembership $lab) -cne $membership.FullName) {
    throw 'Membership resolution differs from ticket 11 contract'
}
Write-Host ('PASS ticket 11 membership selected: ' + [IO.Path]::GetRelativePath($lab, $membership.FullName).Replace('\','/'))

$expected = [ordered]@{
    '01' = 'stage6_16_build_source_discovery input_index_self'
    '02' = 't3_fast_self'
    '03' = 'm6_admission m6_cheese_goop m6_chest_volley m6_perf_outline env_request_cursor_closeout sync_shared_key_pickup_audio v8_c2_generation_wait'
    '04' = 'track_f1_state track_f3_state track_f5_state track_f6_state track_i4_state track_i5_state track_i6_state'
    '05' = 'track_k1_state track_k2_state track_k3_state track_k4_state track_l1_sites track_l3_sites track_l4_sites track_l5_sites track_l6_sites'
    '06' = 'track_m1_sites track_m2_sites track_m3_sites track_m7_sites track_n1_state track_n2_state track_n4_state'
    '07' = 'track_p1_state track_p2_state track_q2_sites track_q3_sites track_v8_o1_cache_census plan_255_goop_transform_timers'
    '08' = 'lifecycle_local_baseline stage5_5_6_cleanup_and_leave stage5_13_exit_cleanup_matrix cleanup_isolation_closeout'
    '09' = 'r26_a_session r24_a_pickups track_k6_state replace_stop_session r11_a_world'
    '10' = 'wave1_w1_wire_alloc wave1_w2_wire_alloc wave1_w3_wire_alloc wave1_w4_wire_alloc wave1_w5_wire_alloc wave1_w6_wire_alloc wave2_w1_wire_alloc wave2_w2_wire_alloc wave2_w3_wire_alloc wave2_w4_wire_alloc wave2_w5_wire_alloc wave2_w6_wire_alloc wave3_w1_wire_alloc wave3_w2_wire_alloc wave3_w3_wire_alloc wave3_w6_wire_alloc wave4_w1_wire_alloc wave4_w3_wire_alloc wave4_w4_wire_alloc wave4_w5_wire_alloc wave4_w6_wire_alloc'
    '11' = 'coin_baseline_alloc coin_packet_alloc corpse_blast_alloc combat_wire_encode visual_wire_encode packet_world steam_packet_membership plan_2131_flash_clamp_phantom plan_w2_g6_hot_alloc_c plan_w4_g5_hot_alloc_f'
    '12' = 'r14_a_companions r18_c_identity r19_c_compatpersistentvi r29_c_corpses r32_a_corpses r36_b_playershotproducti r38_a_world'
}
if (!(Find-T3Case 'test_input_index_self.ps1')) {
    $expected['01'] = 'stage6_16_build_source_discovery'
}
$actual = Get-T3Plan
if (($expected.Keys -join ',') -cne ($actual.Keys -join ',')) { throw 'Ticket set mismatch' }
$count = 0
foreach ($key in $expected.Keys) {
    $names = @($expected[$key].Split(' ') | ForEach-Object { "test_$_.ps1" })
    if (($names -join ',') -cne ($actual[$key] -join ',')) { throw "Whitelist mismatch on $key" }
    foreach ($name in $names) {
        if (!(Find-T3Case $name)) {
            throw "Missing $key script $name"
        }
        $count++
    }
}
Write-Host "PASS exact whitelist and existence: 12 tickets, $count scripts"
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
    $copy = Join-Path $temp 't3_fast.ps1'
    Copy-Item -LiteralPath $runner -Destination $copy
    $stub = Join-Path $temp 'test_t3_fast_self.ps1'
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
    $dir = Join-Path $temp 't3'
    foreach ($id in '01','02') {
        $folder = New-Item -ItemType Directory -Path (Join-Path $dir $id)
        Set-Content -LiteralPath (Join-Path $folder.FullName 'one.ps1') -Value '# shard'
    }
    Expect-T3Error { Assert-T3Disjoint $actual $dir } 'Duplicate shard'
    Write-Host 'PASS duplicate script and duplicate shard rejected'

    # Test each path decision without starting the real membership test.
    $fixtureLab = Join-Path $temp 'lab'
    $fixturePending = Join-Path $fixtureLab 'support/contracts-pending/test_steam_packet_membership.ps1'
    $fixtureCanonical = Join-Path $fixtureLab 'offline/Networking/test_steam_packet_membership.ps1'
    Expect-T3Error { Resolve-T3SteamMembership $fixtureLab } 'Missing script: test_steam_packet_membership.ps1'
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $fixturePending))
    Set-Content -LiteralPath $fixturePending -Value '# selection only'
    if ((Resolve-T3SteamMembership $fixtureLab) -cne $fixturePending) { throw 'Existing membership fallback not selected' }
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $fixtureCanonical))
    Set-Content -LiteralPath $fixtureCanonical -Value '# selection only'
    if ((Resolve-T3SteamMembership $fixtureLab) -cne $fixtureCanonical) { throw 'Canonical membership must win over fallback' }
    Write-Host 'PASS membership missing, pending fallback, and canonical priority'
} finally {
    $owned = Get-Item -LiteralPath $temp -Force
    if ($owned.FullName -ne $work.FullName -or $owned.LinkType -or $owned.Name -notmatch '^t3-self-[0-9a-f]{32}$') {
        throw 'Unexpected self-test scratch; cleanup refused'
    }
    Remove-Item -LiteralPath $temp -Recurse -Force
}
if (Test-Path -LiteralPath $temp) { throw 'Self-test scratch remains' }
Write-Host 'PASS T3 fast self-test'
