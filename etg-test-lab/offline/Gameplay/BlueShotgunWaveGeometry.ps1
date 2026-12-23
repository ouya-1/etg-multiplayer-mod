#requires -Version 7.0
# #52 blue-shotgun-staggered-waves: the original BulletShotgunManBlueBasicAttack1 wave geometry,
# expressed as data a caller can judge on its own.
#
# The original fires its bullets in BATCHES: five at its own offsets, then -- unless IsStunned -- four
# more after a Wait(40). The criterion kept here is that ONE fire batch never holds more than five
# bullets, and it is judged on every batch the ORIGINAL published, one batch at a time.
#
# Why a client-side frame-distance cluster is not used as the wave count any more (measured on this
# ticket's own runs, build issue52-motion/perf-20261018T1535):
#   * the next sample's first wave fires on the very next host frame after the previous sample's
#     second wave (A: small wave 2 at frame 4827, large wave 1 at 4828; 5050/5051 in Performance),
#     so at a sample boundary a frame-distance rule has no gap to cut;
#   * the client's own frame counter does not advance at the host's tick rate: the host's 40-tick
#     gap between frames 5051 and 5091 was first seen by the client 14 frames apart (3007 -> 3021),
#     below any split threshold that can still cut the 37-39 frame intra-sample gap.
# Grouping the client's replicas by those frames therefore merges neighbouring samples' batches
# (the measured batches were 5 / 9 / 9 in Motion, with an 18 in Performance). That is a legal
# arrival, not a defect: only the authority's own fire batch carries the original's geometry.
#
# Both functions below are pure: they read their arguments, throw on a violated criterion and
# return the judged batches. etg-test-lab/offline/Gameplay/test_blue_shotgun_wave_geometry.ps1 drives them with the measured
# shapes and with fabricated six-bullet waves; those controls are what keep the criterion from
# passing for the wrong reason.

# One entry per fire batch the authority published, in the authority's own case and wave order.
# Membership is the authority's own bullet rows (each row carries the wave it was fired in and the
# replicated world id it was given), so nothing is inferred from timing on either peer.
function Get-BlueShotgunWaveSegments {
    [CmdletBinding()]
    param([Parameter(Mandatory)][AllowEmptyCollection()][object[]]$Cases)
    $segments = @()
    foreach ($case in $Cases) {
        if ($null -eq $case) { continue }
        foreach ($wave in @($case.waves)) {
            if ($null -eq $wave) { continue }
            $index = [int]$wave.index
            # Every bullet row the authority recorded in this wave is counted, including one that was
            # never given a replicated id: dropping such a row here would hide it from the batch count
            # and make the two published counts disagree for the wrong reason.
            $ids = @(@($case.bullets) | Where-Object {
                    $null -ne $_ -and [int]$_.wave -eq $index
                } | ForEach-Object { [uint32]$_.worldId })
            $segments += [pscustomobject]@{
                case            = [string]$case.name
                caseIndex       = [int]$case.index
                wave            = $index
                hostFireFrame   = if ($null -eq $wave.firstFrame) { -1 } else { [int]$wave.firstFrame }
                rootTick        = if ($null -eq $wave.rootTick) { -1 } else { [int]$wave.rootTick }
                declaredBullets = if ($null -eq $wave.bullets) { -1 } else { [int]$wave.bullets }
                count           = $ids.Count
                ids             = $ids
            }
        }
    }
    return $segments
}

# Judges every fire batch on its own: the batch may never hold more than $Maximum bullets, its two
# published counts must agree, one replicated id belongs to exactly one batch, and the client really
# received every id of every batch. A batch that fired six bullets fails here even when everything
# else about the run is consistent, which is the whole point of keeping the criterion.
function Assert-BlueShotgunWaveSegments {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][AllowEmptyCollection()][object[]]$Segments,
        [Parameter(Mandatory)][AllowEmptyCollection()][object[]]$ClientIds,
        [ValidateRange(1, 64)][int]$Maximum = 5,
        [string]$Label = 'Blue shotgun'
    )
    $judged = @($Segments)
    if ($judged.Count -lt 1) {
        throw "$($Label): the original published no fire batch, so its one-wave-at-a-time geometry was never observed."
    }
    $client = @($ClientIds | ForEach-Object { [uint32]$_ })
    $claimed = @{}
    $answers = @()
    foreach ($segment in $judged) {
        $where = "$($segment.case) sample #$($segment.caseIndex) wave $($segment.wave)"
        if ([int]$segment.count -lt 1) {
            throw "$($Label): $where fired no bullet, so that batch cannot be judged."
        }
        if ([int]$segment.declaredBullets -ge 0 -and [int]$segment.declaredBullets -ne [int]$segment.count) {
            throw "$($Label): $where declares $($segment.declaredBullets) bullets but publishes $($segment.count) bullet rows."
        }
        if ([int]$segment.count -gt $Maximum) {
            throw "$($Label): $where fired $($segment.count) bullets in one volley, more than the original's widest wave of five."
        }
        foreach ($id in @($segment.ids)) {
            if ([uint32]$id -eq 0) {
                throw "$($Label): $where fired a bullet that carries no replicated world id."
            }
            if ($claimed.ContainsKey([uint32]$id)) {
                throw "$($Label): replicated world id $id is attributed to two waves ($($claimed[[uint32]$id]) and $where)."
            }
            $claimed[[uint32]$id] = $where
            if ([uint32]$id -notin $client) {
                throw "$($Label): the client never received replicated world id $id of $where."
            }
        }
        $answers += $segment
    }
    return $answers
}
