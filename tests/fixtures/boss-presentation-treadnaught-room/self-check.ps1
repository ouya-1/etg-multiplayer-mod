#Requires -Version 7.0
# Offline self-check for the #88 Treadnaught observer (issue 88 hard rule: observer offline self-proof).
#
# It loads the fixture-local compile-gate DLL (the same observer file the native compile path uses, only
# with a harness-API stub) and drives the Unity-free Treadnaught88Model with synthetic frame sequences.
# Requirements proven here, without launching the game:
#   1) every N1..N5 field comes out with a real value for a full synthetic sequence;
#   2) removing/breaking one field's input yields an explicit unobserved(field-missing:<field>) marker,
#      never a silent zero and never a crash;
#   3) a phase that really did not happen yields unobserved(phase-absent:<reason>) and the string
#      the retired not-implemented marker is never produced.
param(
    [Parameter(Mandatory)][string]$Dll,
    [string]$Json = '',
    [switch]$Quiet
)
$ErrorActionPreference = 'Stop'
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
$dllPath = (Resolve-Path -LiteralPath $Dll).Path
$asm = [Reflection.Assembly]::LoadFrom($dllPath)
$mt = $asm.GetType('Treadnaught88Model', $true)
$ft = $asm.GetType('Treadnaught88Frame', $true)
$applyMethod = $mt.GetMethod('Apply')
function NewFrame { return [Activator]::CreateInstance($ft) }
function NewModel { return [Activator]::CreateInstance($mt) }
function AddFrame($Model, $Frame) {
    $args = [object[]]::new(1); $args[0] = $Frame
    $applyMethod.Invoke($Model, $args) | Out-Null
}
function Field($Model, [string]$Name) {
    return [string]$mt.GetMethod($Name).Invoke($Model, [object[]]::new(0))
}
function NewFullFrame([string]$Role) {
    $f = NewFrame
    $f.role = $Role
    $f.hooks = 'installed'
    $f.hasIntro = $true
    $f.phase = 0
    $f.introRunning = $true
    $f.introFinished = $false
    $f.hasClientIntro = $true
    $f.clientIntroSeen = $true
    $f.clientIntroFrames = 0
    $f.clientPhases = [int[]]@()
    $f.hasSpawns = $true
    $f.hasProduct = ($Role -ne 'A')
    $f.replicaChildFrames = 0
    $f.replicaFrames = 0
    $f.replicaEnemyStates = 0
    return $f
}
# ---------------------------------------------------------------- positive sequence
function BuildFullSequence([string]$Role) {
    $m = NewModel
    $f = NewFullFrame $Role
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.phase = 2
    $f.guyFrame = 0
    $f.hasGuy = $true; $f.guyClip = 'intro'; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_intro'; $f.hatchFrame = 1
    $f.hasTurrets = $true; $f.turretCount = 4
    $f.turretAim = [int[]]@(1, 2, 1, 2)
    $f.turretOverride = [bool[]]@($false, $false, $true, $false)
    $f.turretAngle = [float[]]@(10.0, -30.0, 120.0, -90.0)
    $f.turretEnabled = [bool[]]@($true, $true, $true, $true)
    $f.turretSprite = [int[]]@(93, 93, 94, 94)
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($true, $true)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(0, 0)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.phase = 5
    $f.introRunning = $false
    $f.introFinished = $true
    $f.hasGuy = $true; $f.guyClip = 'guy_in_gun'; $f.guyFrame = 1; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_closed'; $f.hatchFrame = 2
    $f.poppedHatch = $true; $f.poppedHatchFrame = 42
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($false, $true)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(5, 7)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.phase = 5
    $f.hasGuy = $true; $f.guyClip = 'guy_fire_01'; $f.guyFrame = 2; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_open'; $f.hatchFrame = 3
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($false, $false)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(0, 0)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    if ($Role -ne 'A') {
        $f.replicaChildFrames = 1
        $f.replicaFrames = 1
        $f.replicaFlags = [int[]]@(14)
        $f.replicaPhases = [int[]]@(5)
        $f.hasDeathShows = $true
        $f.deathShows = 0
        $f.replicaSeen = $true
    }
    AddFrame $m $f
    $f = NewFullFrame $Role
    $f.hasDeathConfig = $true; $f.deathExplosions = 25; $f.deathBigExplosions = 6; $f.deathDebris = 10
    $f.deathLauncherPresent = $true
    $f.deathSeen = $true; $f.deathFrame = 123
    $f.spawnExplosions = 25; $f.spawnBigExplosions = 6; $f.spawnDebris = 10; $f.launcherCalls = 1
    $f.bossSeen = $true; $f.bossRetired = $true; $f.actorDestroyed = $true
    $f.roomCleared = $true; $f.deathChain = $true
    $f.clientIntroFrames = 2
    if ($Role -ne 'A') {
        $f.replicaSeen = $true
        $f.replicaChildFrames = 0
        $f.replicaFrames = 0
        $f.hasDeathShows = $true; $f.deathShows = 1
    }
    AddFrame $m $f
    return $m
}
$modelB = BuildFullSequence 'B'
$N1 = Field $modelB 'N1'; $N2 = Field $modelB 'N2'; $N3 = Field $modelB 'N3'; $N4 = Field $modelB 'N4'; $N5 = Field $modelB 'N5'
$notes = Field $modelB 'Notes'; $summary = Field $modelB 'Summary'
$all = @($N1, $N2, $N3, $N4, $N5, $notes, $summary)
Check 'positive-frames-5' ([int]$mt.GetMethod('Frames').Invoke($modelB, [object[]]::new(0)) -eq 5) ('frames=' + [int]$mt.GetMethod('Frames').Invoke($modelB, [object[]]::new(0)))
Check 'positive-death-seen' ([bool]$mt.GetMethod('DeathSeen').Invoke($modelB, [object[]]::new(0))) 'DeathSeen()'
Check 'positive-N1-intro' ($N1.Contains('introPhase=0..5') -and $N1.Contains('introFinished=1') -and $N1.Contains('clientIntro=seen=1')) $N1
Check 'positive-N2-turrets' ($N2.Contains('turrets=4') -and $N2.Contains('aimAtPlayer=2') -and $N2.Contains('aimAway=2') -and $N2.Contains('override=1')) $N2
Check 'positive-N2-guy' ($N2.Contains('guy=clips=intro,guy_in_gun,guy_fire_01') -and $N2.Contains('fire=1')) $N2
Check 'positive-N2-hatch' ($N2.Contains('hatch=clips=hatch_intro,hatch_closed,hatch_open') -and $N2.Contains('open=1') -and $N2.Contains('poppedHatch=1')) $N2
Check 'positive-N2-exhaust' ($N2.Contains('exhaust=systems=2 source=controller on=3 off=3 particles=7 independent=1') -and $N2.Contains('paths=exhaust1[0]/,exhaust2[0]/')) $N2
Check 'positive-N2-angle' ($N2.Contains('angle=-90.0..120.0') -and $N2.Contains('turretSpriteIds=93,94')) $N2
Check 'positive-N3-phase-absent' ($N3.StartsWith('unobserved(phase-absent:no-independent-transition-confirmed)')) $N3
Check 'positive-N4-death' ($N4.Contains('configuredExplosions=25') -and $N4.Contains('configuredBigExplosions=6') -and $N4.Contains('configuredDebris=10') -and $N4.Contains('spawns=25/6/10') -and $N4.Contains('launcherCalls=1') -and $N4.Contains('deathSeen=1') -and $N4.Contains('deathFrame=123')) $N4
Check 'positive-N4-death-show' ($N4.Contains('deathShow=1')) $N4
Check 'positive-N2-pop-frame' ($N2.Contains('popFrame=42')) $N2
Check 'positive-N5-retirement' ($N5.Contains('bossRetired=1') -and $N5.Contains('actorDestroyed=1') -and $N5.Contains('replica=seen=1') -and $N5.Contains('roomCleared=1') -and $N5.Contains('deathChain=1')) $N5
Check 'positive-verdict-incomplete' ($summary.Contains('verdict=INCOMPLETE(sample-only;no-acceptance-claim)')) $summary
Check 'positive-no-field-missing' (@($N1, $N2, $N4, $N5 | Where-Object { $_.Contains('unobserved(field-missing:') }).Count -eq 0) ($N1 + ' || ' + $N2 + ' || ' + $N4 + ' || ' + $N5)
Check 'no-not-implemented-token' (@($all | Where-Object { $_.Contains('unobserved(not-implemented') }).Count -eq 0) 'none of N1..N5/notes/summary'
$modelA = BuildFullSequence 'A'
$N5A = Field $modelA 'N5'
Check 'positive-host-role-no-replica' ($N5A.Contains('replica=not-applicable(host-role)')) $N5A
# ---------------------------------------------------------------- negative controls
function NewGroupFrame([string]$Role) {
    $f = NewFullFrame $Role
    $f.hasGuy = $true; $f.guyClip = 'guy_in_gun'; $f.guyFrame = 1; $f.guyActive = $true; $f.guyVisible = $true
    $f.hasHatch = $true; $f.hatchClip = 'hatch_open'; $f.hatchFrame = 3
    $f.hasTurrets = $true; $f.turretCount = 4
    $f.turretAim = [int[]]@(1, 2, 1, 2)
    $f.turretOverride = [bool[]]@($false, $false, $true, $false)
    $f.turretAngle = [float[]]@(10.0, -30.0, 120.0, -90.0)
    $f.turretEnabled = [bool[]]@($true, $true, $true, $true)
    $f.turretSprite = [int[]]@(93, 93, 94, 94)
    $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustSource = 'controller'
    $f.exhaustEmission = [bool[]]@($true, $false)
    $f.exhaustRenderer = [bool[]]@($true, $true)
    $f.exhaustParticles = [int[]]@(3, 4)
    $f.exhaustIndependent = [bool[]]@($true, $true)
    $f.exhaustPaths = [string[]]@('exhaust1[0]/', 'exhaust2[0]/')
    return $f
}
function TestMissing([string]$Name, [string]$FieldName, [string]$Token, [string]$Role = 'B') {
    $m = NewModel
    $f = NewGroupFrame $Role
    $hash = @{}
    $hash[$FieldName] = $true
    if ($Name -eq 'missing-client-intro') { $f.hasClientIntro = $false }
    elseif ($Name -eq 'missing-intro-phase') { $f.hasIntro = $true; $f.phase = -1 }
    elseif ($Name -eq 'missing-turrets') { $f.hasTurrets = $false }
    elseif ($Name -eq 'corrupt-turret-values') { $f.hasTurrets = $true; $f.turretCount = 4; $f.turretAim = $null }
    elseif ($Name -eq 'missing-guy') { $f.hasGuy = $false }
    elseif ($Name -eq 'missing-exhaust') { $f.hasExhaust = $false }
    elseif ($Name -eq 'corrupt-exhaust-values') { $f.hasExhaust = $true; $f.exhaustCount = 2; $f.exhaustEmission = $null }
    elseif ($Name -eq 'missing-death-config') { $f.deathSeen = $true; $f.deathFrame = 5; $f.hasSpawns = $true; $f.hasDeathConfig = $false }
    elseif ($Name -eq 'corrupt-death-config') { $f.hasDeathConfig = $true; $f.deathExplosions = -1; $f.deathBigExplosions = -1; $f.deathDebris = -1 }
    elseif ($Name -eq 'missing-death-shows') { $f.hasDeathShows = $false; $f.deathSeen = $true; $f.deathFrame = 5; $f.hasDeathConfig = $true; $f.deathExplosions = 25; $f.deathBigExplosions = 6; $f.deathDebris = 10 }
    elseif ($Name -eq 'missing-replica') { $f.replicaSeen = $false; $f.hasProduct = $false }
    else { throw ('unknown negative case ' + $Name) }
    AddFrame $m $f
    $value = Field $m $FieldName
    Check ('negative-' + $Name) ($value.Contains($Token)) $value
}
TestMissing 'missing-client-intro' 'N1' 'unobserved(field-missing:client-intro)'
TestMissing 'missing-intro-phase' 'N1' 'unobserved(field-missing:intro-phase)'
TestMissing 'missing-turrets' 'N2' 'unobserved(field-missing:turrets)'
TestMissing 'corrupt-turret-values' 'N2' 'values=unobserved(field-missing:turrets)'
TestMissing 'missing-guy' 'N2' 'unobserved(field-missing:guy)'
TestMissing 'missing-exhaust' 'N2' 'unobserved(field-missing:exhaust)'
TestMissing 'corrupt-exhaust-values' 'N2' 'values=unobserved(field-missing:exhaust)'
TestMissing 'missing-death-config' 'N4' 'unobserved(field-missing:death-config)'
TestMissing 'corrupt-death-config' 'N4' 'configured=unobserved(field-missing:death-config)'
TestMissing 'missing-death-shows' 'N4' 'unobserved(field-missing:death-shows)'
TestMissing 'missing-replica' 'N5' 'unobserved(field-missing:replica)'
# empty model: every field must be explicitly phase-absent, not field-missing / not-implemented
$empty = NewModel
$e1 = Field $empty 'N1'; $e2 = Field $empty 'N2'; $e3 = Field $empty 'N3'; $e4 = Field $empty 'N4'; $e5 = Field $empty 'N5'
Check 'negative-empty-N1' ($e1.StartsWith('unobserved(phase-absent:intro-not-observed)')) $e1
Check 'negative-empty-N2' ($e2.StartsWith('unobserved(phase-absent:fight-not-observed)')) $e2
Check 'negative-empty-N3' ($e3.StartsWith('unobserved(phase-absent:no-independent-transition-confirmed)')) $e3
Check 'negative-empty-N4' ($e4.StartsWith('unobserved(phase-absent:death-not-reached)')) $e4
Check 'negative-empty-N5' ($e5.StartsWith('unobserved(phase-absent:boss-not-observed)')) $e5
$status = if ($failed.Count) { 'FAIL' } else { 'PASS' }
if (-not $Quiet) {
    foreach ($check in $checks) {
        if ($check.pass) { continue }
        Write-Output ('CHECK FAIL ' + $check.name + ' :: ' + [string]$check.detail)
    }
}
Write-Output ('OBSERVATION-GATE-CHECKS checked=' + $checks.Count + ' failed=[' + ($failed -join ',') + '] status=' + $status + ' gate=observer-offline-self-proof')
if ($Json) {
    [ordered]@{
        schema = 1
        gate = 'observer-self-check'
        status = $status
        checked = $checks.Count
        failed = @($failed)
        dll = $dllPath
        rows = $checks
        nativeExecution = $false
        ranAt = (Get-Date -Format 'o')
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $Json -Encoding utf8NoBOM
}
if ($failed.Count) { exit 1 }
exit 0
