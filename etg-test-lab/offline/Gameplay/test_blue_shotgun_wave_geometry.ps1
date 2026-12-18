#requires -Version 7.0
# #52 blue-shotgun-staggered-waves: offline controls for the criterion "one fire batch of the original
# never holds more than five bullets" (etg-test-lab/offline/Gameplay/BlueShotgunWaveGeometry.ps1), the judgement the native
# wrapper (etg-test-lab/probes/test_blue_shotgun_staggered_waves_native.ps1) applies to a real run.
#
# Pure: no game, no child process, no probe mutex, no temp file unless -Out is given. Every shape below
# is the measured shape of build issue52-motion-20261018T1535 / issue52-perf-20261018T1535.
#
# The controls are:
#   P1/P2  the measured Motion (3 samples, 5+4 / 5+4 / 5) and Performance (12 samples, 92 bullets)
#          shapes pass per fire batch, with the widest batch five;
#   R1     the frame clusters the refused run really published (5 / 9 / 9) are reproduced from that
#          run's own per-replica first frames, so the batch judgement is exercised on the very data
#          that used to be refused -- and it passes, because those 9s are two neighbouring samples'
#          batches (small wave 2 = ids 6..9 and large wave 1 = ids 10..14);
#   N1/N2  NEGATIVE CONTROL: a wave that really fires SIX bullets fails, in the second wave and in
#          the first wave, with everything else about the record consistent;
#   N3..N7 the batch judgement's other teeth: a replica the client never received, one replicated id
#          claimed by two waves, a wave whose published counts disagree, an empty batch list, and a
#          wave that fired nothing at all.
# The wiring of the helper into the wrapper is asserted from the wrapper's own text and AST, so this
# file keeps the criterion wired even when the native entry is not run.
[CmdletBinding()]
param([string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$script:checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Output "PASS $Message"
}
function Assert-Refused([string]$Expected, [string]$Message, [scriptblock]$Action) {
    try { $null = & $Action } catch {
        $thrown = $_.Exception.Message
        if ($thrown -notlike "*$Expected*") {
            throw "FAIL: $Message -- it threw '$thrown', which is not '*$Expected*'"
        }
        $script:checks++
        Write-Output "PASS $Message"
        return
    }
    throw "FAIL: $Message -- nothing was thrown, so the criterion has no teeth"
}
. (Join-Path $PSScriptRoot 'BlueShotgunWaveGeometry.ps1')

# One authority case shaped like a measured one: <count> bullets in each wave, the replicated world ids
# handed out in fire order, which is how the live run allocated them (1..23 across the Motion samples).
$script:nextId = 1
function New-MeasuredCase([string]$Name, [int]$Index, [object[]]$Waves) {
    $waveRows = @()
    $bulletRows = @()
    for ($w = 0; $w -lt $Waves.Count; $w++) {
        $count = [int]$Waves[$w].count
        $waveRows += [pscustomobject]@{
            index = $w
            firstFrame = [int]$Waves[$w].firstFrame
            rootTick = [int]$Waves[$w].rootTick
            bullets = $count
        }
        for ($i = 0; $i -lt $count; $i++) {
            $bulletRows += [pscustomobject]@{ worldId = $script:nextId; wave = $w; ordinal = $i }
            $script:nextId++
        }
    }
    [pscustomobject]@{ name = $Name; index = $Index; waves = $waveRows; bullets = $bulletRows }
}

# --- P1. The measured Motion shape: small 5+4, large 5+4, stunned 5 only, ids 1..23.
$script:nextId = 1
$motionCases = @(
    (New-MeasuredCase 'small' 0 @(
            [pscustomobject]@{ count = 5; firstFrame = 4787; rootTick = 0 },
            [pscustomobject]@{ count = 4; firstFrame = 4827; rootTick = 40 })),
    (New-MeasuredCase 'large' 1 @(
            [pscustomobject]@{ count = 5; firstFrame = 4828; rootTick = 0 },
            [pscustomobject]@{ count = 4; firstFrame = 4868; rootTick = 40 })),
    (New-MeasuredCase 'stunned' 2 @(
            [pscustomobject]@{ count = 5; firstFrame = 4869; rootTick = 0 }))
)
$motionIds = @(1..23)
$motionSegments = @(Get-BlueShotgunWaveSegments -Cases $motionCases)
Assert-True ($motionSegments.Count -eq 5) 'the Motion samples publish five fire batches (5, 4, 5, 4, 5)'
Assert-True ((($motionSegments | ForEach-Object { $_.count }) -join ',') -ceq '5,4,5,4,5') 'each batch carries the original own count'
Assert-True ((($motionSegments | ForEach-Object { $_.ids -join '/' }) -join ';') -ceq '1/2/3/4/5;6/7/8/9;10/11/12/13/14;15/16/17/18;19/20/21/22/23') 'each batch carries exactly the replicated ids fired in it'
Assert-True ((($motionSegments | Measure-Object -Property count -Maximum).Maximum) -eq 5) 'the widest Motion batch is five, never the nine a frame cluster reported'
Assert-True (@(Assert-BlueShotgunWaveSegments -Segments $motionSegments -ClientIds $motionIds).Count -eq 5) 'the measured Motion shape passes the per-batch judgement'

# --- P2. The measured Performance shape: 12 samples, 92 bullets, never more than five in a batch.
$script:nextId = 1
$perfFire = @(
    @(4888, 4927), @(4928, 4968), @(4969, 5009), @(5010, 5050),
    @(5051, 5091), @(5092, 5132), @(5132, 5173), @(5174, 5214),
    @(5215), @(5815), @(6415), @(7018))
$perfCases = @()
for ($case = 0; $case -lt $perfFire.Count; $case++) {
    $waves = @()
    for ($w = 0; $w -lt $perfFire[$case].Count; $w++) {
        $waves += [pscustomobject]@{
            count = $(if ($w -eq 0) { 5 } else { 4 })
            firstFrame = [int]$perfFire[$case][$w]
            rootTick = $(if ($w -eq 0) { 0 } else { 40 })
        }
    }
    $name = $(if ($case -lt 4) { 'small' } elseif ($case -lt 8) { 'large' } else { 'stunned' })
    $perfCases += (New-MeasuredCase $name $case $waves)
}
$perfIds = @(1..92)
$perfSegments = @(Get-BlueShotgunWaveSegments -Cases $perfCases)
Assert-True ($perfSegments.Count -eq 20) 'the Performance run publishes 20 fire batches over its 12 samples'
Assert-True ((($perfSegments | Measure-Object -Property count -Maximum).Maximum) -eq 5) 'no Performance batch holds more than five'
$flatPerf = @($perfSegments | ForEach-Object { $_.ids }) | Sort-Object
Assert-True ($flatPerf.Count -eq 92) 'the Performance batches cover 92 replicas'
Assert-True (($flatPerf -join ',') -ceq ($perfIds -join ',')) 'the Performance batches cover ids 1..92 exactly once'
Assert-True (@(Assert-BlueShotgunWaveSegments -Segments $perfSegments -ClientIds $perfIds).Count -eq 20) 'the measured Performance shape passes the per-batch judgement'

# --- R1. The refused run's own frame clusters (5 / 9 / 9), reproduced from its published first frames.
# The wrapper read those as wave sizes and threw; the batches of the same run pass.
function Get-FrameClusterSizes([hashtable]$FirstFrames, [int]$Gap) {
    $sizes = @()
    $current = 0
    $last = [int]::MinValue
    foreach ($id in @($FirstFrames.Keys | Sort-Object { $FirstFrames[$_] }, { $_ })) {
        $frame = [int]$FirstFrames[$id]
        if ($current -gt 0 -and ($frame - $last) -gt $Gap) { $sizes += $current; $current = 0 }
        $current++
        $last = $frame
    }
    if ($current -gt 0) { $sizes += $current }
    return $sizes
}
$measuredMotionFrames = @{
    1 = 2805; 2 = 2807; 3 = 2807; 4 = 2807; 5 = 2807
    6 = 2844; 7 = 2844; 8 = 2844; 9 = 2844
    10 = 2845; 11 = 2845; 12 = 2845; 13 = 2845; 14 = 2845
    15 = 2885; 16 = 2885; 17 = 2885; 18 = 2885
    19 = 2886; 20 = 2886; 21 = 2886; 22 = 2886; 23 = 2886
}
$measuredClusterSizes = @(Get-FrameClusterSizes -FirstFrames $measuredMotionFrames -Gap 20)
Assert-True (($measuredClusterSizes -join ',') -ceq '5,9,9') 'the refused run frame clusters really were 5 / 9 / 9, the exact shape the old gate threw on'
Assert-True ((($measuredClusterSizes | Measure-Object -Maximum).Maximum) -eq 9) 'the old gate would still refuse this run: a frame cluster holds nine'
$crossBoundary = @($motionSegments | Where-Object { @($_.ids | Where-Object { $_ -in @(6, 7, 8, 9, 10, 11, 12, 13, 14) }).Count -gt 0 })
Assert-True ($crossBoundary.Count -eq 2) 'the nine-replica cluster is two neighbouring samples batches, each within five'
Assert-True (@(Assert-BlueShotgunWaveSegments -Segments $motionSegments -ClientIds $motionIds).Count -eq 5) 'the same run passes once the batches are the original own fire batches'

# --- N1. NEGATIVE CONTROL: a second wave that really fired six bullets must fail.
$script:nextId = 1
$sixSecondWave = @(
    (New-MeasuredCase 'small' 0 @(
            [pscustomobject]@{ count = 5; firstFrame = 4787; rootTick = 0 },
            [pscustomobject]@{ count = 6; firstFrame = 4827; rootTick = 40 })),
    (New-MeasuredCase 'large' 1 @(
            [pscustomobject]@{ count = 5; firstFrame = 4828; rootTick = 0 },
            [pscustomobject]@{ count = 4; firstFrame = 4868; rootTick = 40 })),
    (New-MeasuredCase 'stunned' 2 @(
            [pscustomobject]@{ count = 5; firstFrame = 4869; rootTick = 0 }))
)
Assert-Refused 'more than the original''s widest wave of five' 'a second wave that fired six bullets is refused by the per-batch judgement' {
    @(Assert-BlueShotgunWaveSegments -Segments @(Get-BlueShotgunWaveSegments -Cases $sixSecondWave) -ClientIds @(1..24))
}
Assert-Refused 'more than the original''s widest wave of five' 'the six-bullet refusal is the volley size, not a missing replica' {
    @(Assert-BlueShotgunWaveSegments -Segments @(Get-BlueShotgunWaveSegments -Cases $sixSecondWave) -ClientIds @(1..23))
}

# --- N2. NEGATIVE CONTROL: a first wave that really fired six bullets must fail the same way.
$script:nextId = 1
$sixFirstWave = @(
    (New-MeasuredCase 'small' 0 @(
            [pscustomobject]@{ count = 6; firstFrame = 4787; rootTick = 0 },
            [pscustomobject]@{ count = 4; firstFrame = 4827; rootTick = 40 }))
)
Assert-Refused 'more than the original''s widest wave of five' 'a first wave that fired six bullets is refused by the per-batch judgement' {
    @(Assert-BlueShotgunWaveSegments -Segments @(Get-BlueShotgunWaveSegments -Cases $sixFirstWave) -ClientIds @(1..10))
}

# --- N3..N7. The remaining teeth of the per-batch judgement.
$missingOne = @(1..23 | Where-Object { $_ -ne 8 })
Assert-Refused 'never received replicated world id 8' 'a batch that lost one replica on the client is named by its own wave' {
    @(Assert-BlueShotgunWaveSegments -Segments $motionSegments -ClientIds $missingOne)
}
$duplicated = $motionCases | ConvertTo-Json -Depth 8 | ConvertFrom-Json
$duplicated[1].bullets[0].worldId = [uint32]5
Assert-Refused 'is attributed to two waves' 'one replicated id cannot be claimed by two waves' {
    @(Assert-BlueShotgunWaveSegments -Segments @(Get-BlueShotgunWaveSegments -Cases @($duplicated)) -ClientIds $motionIds)
}
$disagreeing = $motionCases | ConvertTo-Json -Depth 8 | ConvertFrom-Json
$disagreeing[0].waves[1].bullets = 6
Assert-Refused 'bullet rows' 'a batch whose published count and bullet rows disagree is refused' {
    @(Assert-BlueShotgunWaveSegments -Segments @(Get-BlueShotgunWaveSegments -Cases @($disagreeing)) -ClientIds $motionIds)
}
Assert-Refused 'published no fire batch' 'a run that published no fire batch reaches no verdict' {
    @(Assert-BlueShotgunWaveSegments -Segments @() -ClientIds $motionIds)
}
$zeroId = $motionCases | ConvertTo-Json -Depth 8 | ConvertFrom-Json
$zeroId[0].bullets[2].worldId = [uint32]0
Assert-Refused 'carries no replicated world id' 'a bullet that was never given a replicated id is named, not silently dropped' {
    @(Assert-BlueShotgunWaveSegments -Segments @(Get-BlueShotgunWaveSegments -Cases @($zeroId)) -ClientIds $motionIds)
}
$emptyWave = @([pscustomobject]@{ name = 'small'; index = 0; waves = @([pscustomobject]@{ index = 0; firstFrame = 1; rootTick = 0; bullets = 0 }); bullets = @() })
Assert-Refused 'fired no bullet' 'a batch that fired nothing is not silently skipped' {
    @(Assert-BlueShotgunWaveSegments -Segments @(Get-BlueShotgunWaveSegments -Cases $emptyWave) -ClientIds $motionIds)
}

# --- The criterion stays wired into the native wrapper, and the frame-cluster gate stays gone.
$wrapperPath = Join-Path $PSScriptRoot '../../probes/test_blue_shotgun_staggered_waves_native.ps1'
$wrapperTokens = $null
$wrapperErrors = $null
$wrapperAst = [Management.Automation.Language.Parser]::ParseFile($wrapperPath, [ref]$wrapperTokens, [ref]$wrapperErrors)
Assert-True ($wrapperErrors.Count -eq 0) 'the native wrapper still parses'
$wrapperText = [string](Get-Content -LiteralPath $wrapperPath -Raw)
Assert-True ($wrapperText -match [regex]::Escape('. (Join-Path $PSScriptRoot ''../offline/Gameplay/BlueShotgunWaveGeometry.ps1'')')) 'the wrapper dot-sources the per-batch judgement'
$calls = @($wrapperAst.FindAll({
            param($node)
            $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -ceq 'Assert-BlueShotgunWaveSegments'
        }, $true))
Assert-True ($calls.Count -eq 1) 'the wrapper calls the per-batch judgement exactly once'
Assert-True ($calls[0].Extent.Text -match '\-Maximum\s+5') 'the wrapper passes the original widest wave of five, not a looser bound'
Assert-True (-not ($wrapperText -match 'A client replica cluster held')) 'the frame-cluster size gate that refused a legal arrival is gone'
Assert-True ($wrapperText -notmatch '\$largest') 'no leftover frame-cluster maximum is computed'

$result = [ordered]@{
    kind = 'offline-wave-geometry'
    issue = 52
    checks = $script:checks
    failures = 0
    measuredClusters = ($measuredClusterSizes -join ',')
    measuredBatches = (($motionSegments | ForEach-Object { $_.count }) -join ',')
    negativeControl = 'a wave that fired six bullets, first or second, is refused'
    gameLaunched = $false
    nativeAcceptance = $false
}
if ($Out) {
    $Out = [IO.Path]::GetFullPath($Out)
    if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Path $Out }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
Write-Output ("BLUE-SHOTGUN-WAVE-GEOMETRY checks=$script:checks failures=0 batches=$($result.measuredBatches) refusedClusters=$($result.measuredClusters)")
