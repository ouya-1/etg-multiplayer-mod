#requires -Version 7.0
# -CheckDisjoint alone audits the plan without running tests.
[CmdletBinding()]
param(
    [ValidateSet('01','02','03','04','05','06','07','08','09','10','11','12','ALL')]
    [string]$Ticket,
    [ValidateNotNullOrEmpty()][string]$Before = '112eb3a7',
    [switch]$CheckDisjoint
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false

function Get-T3Plan {
    $plan = [ordered]@{
        '01' = @(
            'test_stage6_16_build_source_discovery.ps1'
            'test_input_index_self.ps1'
        )
        '02' = @(
            'test_t3_fast_self.ps1'
        )
        '03' = @(
            'test_m6_admission.ps1'
            'test_m6_cheese_goop.ps1'
            'test_m6_chest_volley.ps1'
            'test_m6_perf_outline.ps1'
            'test_env_request_cursor_closeout.ps1'
            'test_sync_shared_key_pickup_audio.ps1'
            'test_v8_c2_generation_wait.ps1'
        )
        '04' = @(
            'test_track_f1_state.ps1'
            'test_track_f3_state.ps1'
            'test_track_f5_state.ps1'
            'test_track_f6_state.ps1'
            'test_track_i4_state.ps1'
            'test_track_i5_state.ps1'
            'test_track_i6_state.ps1'
        )
        '05' = @(
            'test_track_k1_state.ps1'
            'test_track_k2_state.ps1'
            'test_track_k3_state.ps1'
            'test_track_k4_state.ps1'
            'test_track_l1_sites.ps1'
            'test_track_l3_sites.ps1'
            'test_track_l4_sites.ps1'
            'test_track_l5_sites.ps1'
            'test_track_l6_sites.ps1'
        )
        '06' = @(
            'test_track_m1_sites.ps1'
            'test_track_m2_sites.ps1'
            'test_track_m3_sites.ps1'
            'test_track_m7_sites.ps1'
            'test_track_n1_state.ps1'
            'test_track_n2_state.ps1'
            'test_track_n4_state.ps1'
        )
        '07' = @(
            'test_track_p1_state.ps1'
            'test_track_p2_state.ps1'
            'test_track_q2_sites.ps1'
            'test_track_q3_sites.ps1'
            'test_track_v8_o1_cache_census.ps1'
            'test_plan_255_goop_transform_timers.ps1'
        )
        '08' = @(
            'test_lifecycle_local_baseline.ps1'
            'test_stage5_5_6_cleanup_and_leave.ps1'
            'test_stage5_13_exit_cleanup_matrix.ps1'
            'test_cleanup_isolation_closeout.ps1'
        )
        '09' = @(
            'test_r26_a_session.ps1'
            'test_r24_a_pickups.ps1'
            'test_track_k6_state.ps1'
            'test_replace_stop_session.ps1'
            'test_r11_a_world.ps1'
        )
        '10' = @(
            'test_wave1_w1_wire_alloc.ps1'
            'test_wave1_w2_wire_alloc.ps1'
            'test_wave1_w3_wire_alloc.ps1'
            'test_wave1_w4_wire_alloc.ps1'
            'test_wave1_w5_wire_alloc.ps1'
            'test_wave1_w6_wire_alloc.ps1'
            'test_wave2_w1_wire_alloc.ps1'
            'test_wave2_w2_wire_alloc.ps1'
            'test_wave2_w3_wire_alloc.ps1'
            'test_wave2_w4_wire_alloc.ps1'
            'test_wave2_w5_wire_alloc.ps1'
            'test_wave2_w6_wire_alloc.ps1'
            'test_wave3_w1_wire_alloc.ps1'
            'test_wave3_w2_wire_alloc.ps1'
            'test_wave3_w3_wire_alloc.ps1'
            'test_wave3_w6_wire_alloc.ps1'
            'test_wave4_w1_wire_alloc.ps1'
            'test_wave4_w3_wire_alloc.ps1'
            'test_wave4_w4_wire_alloc.ps1'
            'test_wave4_w5_wire_alloc.ps1'
            'test_wave4_w6_wire_alloc.ps1'
        )
        '11' = @(
            'test_coin_baseline_alloc.ps1'
            'test_coin_packet_alloc.ps1'
            'test_corpse_blast_alloc.ps1'
            'test_combat_wire_encode.ps1'
            'test_visual_wire_encode.ps1'
            'test_packet_world.ps1'
            'test_steam_packet_membership.ps1'
            'test_plan_2131_flash_clamp_phantom.ps1'
            'test_plan_w2_g6_hot_alloc_c.ps1'
            'test_plan_w4_g5_hot_alloc_f.ps1'
        )
        '12' = @(
            'test_r14_a_companions.ps1'
            'test_r18_c_identity.ps1'
            'test_r19_c_compatpersistentvi.ps1'
            'test_r29_c_corpses.ps1'
            'test_r32_a_corpses.ps1'
            'test_r36_b_playershotproducti.ps1'
            'test_r38_a_world.ps1'
        )
    }
    if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot '../../contracts/test_input_index_self.ps1') -PathType Leaf)) {
        $plan['01'] = @('test_stage6_16_build_source_discovery.ps1')
    }
    return $plan
}

function Assert-T3Disjoint($Plan, [string]$ShardRoot) {
    $owner = @{}
    foreach ($id in $Plan.Keys) {
        foreach ($name in $Plan[$id]) {
            if ($name -cnotmatch '^test_[a-z0-9_]+\.ps1$') { throw "Invalid whitelist entry: $name" }
            if ($owner.ContainsKey($name)) { throw "Duplicate script $name on $($owner[$name]) and $id" }
            $owner[$name] = $id
        }
    }
    $shards = @{}
    if (Test-Path -LiteralPath $ShardRoot -PathType Container) {
        foreach ($file in Get-ChildItem -LiteralPath $ShardRoot -File -Recurse -Force) {
            if ($shards.ContainsKey($file.Name)) {
                throw "Duplicate shard $($file.FullName) and $($shards[$file.Name])"
            }
            $shards[$file.Name] = $file.FullName
        }
    }
    Write-Host "PASS disjoint tickets=$($Plan.Count) scripts=$($owner.Count) shards=$($shards.Count)"
}

function Resolve-T3SteamMembership([string]$LabRoot) {
    foreach ($entry in 'offline/Networking/test_steam_packet_membership.ps1',
                       'support/contracts-pending/test_steam_packet_membership.ps1') {
        $candidate = Join-Path $LabRoot $entry
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return (Get-Item -LiteralPath $candidate).FullName
        }
    }
    throw 'Missing script: test_steam_packet_membership.ps1'
}

function Invoke-T3Child([string]$Id, [string]$Name) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = -1
    $scratch = $null
    try {
        $path = if ($Name -ceq 'test_steam_packet_membership.ps1') {
            Resolve-T3SteamMembership (Join-Path $PSScriptRoot '../..')
        } elseif ($Name -ceq 'test_track_i4_state.ps1') {
            Join-Path $PSScriptRoot '../World/test_track_i4_state.ps1'
        } elseif ($Name -cin 'test_input_index_self.ps1','test_stage6_16_build_source_discovery.ps1','test_coin_packet_alloc.ps1') {
            Join-Path (Join-Path $PSScriptRoot '../../contracts') $Name
        } else {
            Join-Path $PSScriptRoot $Name
        }
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing script: $Name" }
        $params = (Get-Command -Name $path -CommandType ExternalScript).Parameters
        $options = @()
        # Never replace a test's pinned historical -Baseline with the ticket baseline.
        if ($params.ContainsKey('Before')) { $options += @('-Before', $Before) }
        if ($Name -eq 'test_env_request_cursor_closeout.ps1' -and $params.ContainsKey('CheckBehavior')) {
            $options += '-CheckBehavior'
        }
        if ($Name -eq 'test_replace_stop_session.ps1') {
            $fresh = Join-Path ([IO.Path]::GetTempPath()) ('t3-stop-' + [guid]::NewGuid().ToString('N'))
            if (Test-Path -LiteralPath $fresh) { throw 'TEMP path already exists' }
            $scratch = $fresh
            $options += @('-OutputDirectory', $scratch)
        }
        & pwsh -NoProfile -NonInteractive -File $path @options
        $code = $LASTEXITCODE
    } catch {
        Write-Warning "$Name : $_"
    } finally {
        if ($scratch -and (Test-Path -LiteralPath $scratch)) {
            try {
                $item = Get-Item -LiteralPath $scratch -Force
                if (!$item.PSIsContainer -or $item.LinkType -or $item.Name -notmatch '^t3-stop-[0-9a-f]{32}$') {
                    throw 'Unexpected TEMP object; cleanup refused'
                }
                Remove-Item -LiteralPath $scratch -Force -Recurse
            } catch {
                Write-Warning "$Name cleanup: $_"
                $code = -1
            }
        }
        $watch.Stop()
    }
    $status = if ($code -eq 0) { 'PASS' } else { 'FAIL' }
    Write-Host "[$Id] $Name exit=$code elapsed=$($watch.ElapsedMilliseconds)ms $status"
    if ($code -ne 0) { $script:t3Failures++ }
}

$plan = Get-T3Plan
if ($CheckDisjoint) {
    Assert-T3Disjoint $plan (Join-Path $PSScriptRoot 't3')
    if (!$Ticket) { return }
}
if (!$Ticket) { throw 'Specify -Ticket 01..12 or ALL, or use -CheckDisjoint.' }

$script:t3Failures = 0
$total = 0
Write-Host "T3 fast ticket=$Ticket before=$Before"
foreach ($id in $plan.Keys) {
    if ($Ticket -ne 'ALL' -and $Ticket -ne $id) { continue }
    foreach ($name in $plan[$id]) {
        Invoke-T3Child $id $name
        $total++
    }
}
if ($script:t3Failures -or !$total) {
    Write-Host "FAIL T3 scripts=$total failed=$script:t3Failures"
    exit 1
}
Write-Host "PASS T3 scripts=$total failed=0"
