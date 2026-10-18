#requires -Version 7.0
# #60 static wiring test: no game is launched and no native result is claimed. It asserts that the
# wrapper, the record and the driver are wired together for THIS ticket only, and that the driver keeps
# the properties the ticket depends on: the original script really fires, every bullet comes from a real
# Fire call, the bank is discovered from the live database, neither phase can answer for the other, and
# the per-tick block belongs to the Motion axis alone.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$Out=[IO.Path]::GetFullPath($Out)
if(-not $Out.StartsWith(([IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'),[StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)){throw 'Options output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
$null=New-Item -ItemType Directory -Path $Out
$checks=[Collections.Generic.List[object]]::new()
function Check([bool]$Ok,[string]$Name){$checks.Add(@{name=$Name;passed=$Ok});if(-not $Ok){throw "FAIL $Name"};"PASS $Name"}

$instance='tanktreader-area-denial-emitter'
$issue=60
$projectileId='PRJ-BOSS-TANKTREADER-HUGE'
$wrapper='test_tanktreader_area_denial_emitter_native.ps1'
$options='test_tanktreader_area_denial_emitter_options.ps1'
$recordPath=Join-Path $PSScriptRoot ('projectile-instances/'+$instance+'.json')
$driverPath=Join-Path $PSScriptRoot 'RealPlayTankTreaderInstance.cs'
# decompiled/ is the game's decompiled source and is not part of the git tree, so it is located by
# walking ancestors instead of being assumed to be the direct parent.
$sourcePath=$null
$walk=[IO.DirectoryInfo]::new($PSScriptRoot)
while($null -ne $walk){
    $candidate=Join-Path $walk.FullName 'decompiled\TankTreaderAreaDenial1.cs'
    if(Test-Path -LiteralPath $candidate -PathType Leaf){$sourcePath=$candidate;break}
    $walk=$walk.Parent
}

Check (Test-Path -LiteralPath $recordPath) "record exists: $instance"
Check (Test-Path -LiteralPath (Join-Path $PSScriptRoot $wrapper)) 'native wrapper exists'
Check (Test-Path -LiteralPath (Join-Path $PSScriptRoot $options)) 'options wrapper exists'
Check (Test-Path -LiteralPath $driverPath) 'driver exists'
# The decompiled original is the identity this entry is bound to. The file lives outside the git root (it
# is the game's decompiled source), so the check is textual: its recorded sha256 must be the one the record
# and this ticket both name, and the file must still carry the members the record claims.
Check (Test-Path -LiteralPath $sourcePath) 'the decompiled original exists beside the project'
$recordHashUnderTest=(Get-FileHash -LiteralPath $recordPath).Hash
$module=[IO.File]::ReadAllText($driverPath)

foreach($name in @($wrapper,$options,'run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq $wrapper){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
    if($name -eq $options){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check ($parameters.Count -eq 1 -and $parameters[0] -ceq 'Out') 'options wrapper exposes only Out'
    }
}
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
Check ($record.schema -eq 1) 'evidence schema'
Check ($record.issue_id -eq $issue) 'record names this ticket'
Check ($record.projectile_id -ceq $projectileId) 'record names this projectile id'
Check ($record.test_id -ceq $instance) 'record names this test id'
Check ($record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance) 'independent instance admission identity'
Check ($record.native_entry.mode_parameter -ceq ('-etgm-projectile-instance '+$instance)) 'record names the exact mode parameter'
Check ($record.native_entry.runner -ceq 'tests/run_real_play_probe.ps1') 'record points at the runner'
Check ($record.native_entry.wrapper -ceq ('tests/'+$wrapper)) 'record points at this wrapper'
Check ($record.native_entry.source -ceq 'decompiled/TankTreaderAreaDenial1.cs:78') 'record names the original Top that fires the parent'
Check ($record.native_entry.source_sha256 -ceq 'AFA0CC9301659D4C29771B12C146F1928DE5201CD5DF37D56047234B0AB327E4') 'record carries the verified source sha256'
Check ($record.native_status -ceq 'wired_not_run' -and $record.performance_status -ceq 'not_run' -and $record.close_eligible -eq $false) 'wired but not run, not closable'
Check (@($record.closure_requires) -contains 'native' -and @($record.closure_requires) -contains 'performance') 'closure needs both axes'
foreach($step in @($record.native_acceptance)){ if([string]::IsNullOrWhiteSpace($step)){throw 'empty acceptance step'} }
Check (@($record.native_acceptance).Count -ge 8) 'native acceptance is spelled out'
Check (@($record.performance_acceptance).Count -ge 3) 'performance acceptance is spelled out'
Check (@($record.uncovered).Count -ge 4) 'uncovered items are published in the record'
Check (@($record.native_entry.roles).Count -eq 2) 'two roles are recorded'
# Every number the ticket asserts is a constant of the original's own source, and the record must carry
# the member list it was read from.
$memberNumbers=@($record.source_members|ForEach-Object { $_.numbers })
Check ($memberNumbers.Count -ge 4) 'the record lists the original members it was read from'
foreach($needed in @(6,180,300,45,0.12,5,36,10,12,8,30,60,4,9)){
    $found=$false
    foreach($set in $memberNumbers){ if(@($set) -contains $needed){$found=$true} }
    Check $found "the record's member numbers include the original's own $needed"
}
# The record's own source sha256 must be the one the record names.
Check ($record.source_sha256 -ceq 'AFA0CC9301659D4C29771B12C146F1928DE5201CD5DF37D56047234B0AB327E4') 'record source_sha256 is the verified digest'

# The driver must select this instance by its own id and must never construct what the original builds.
Check ($module.Contains('"'+$instance+'"')) 'driver selects the instance by its own id'
Check (-not $module.Contains('new TankTreaderAreaDenial1')) 'driver never constructs the original root script'
Check (-not $module.Contains('new TankTreaderAreaDenial1.HugeBullet')) 'driver never constructs the original HugeBullet'
Check (-not $module.Contains('new SpeedChangingBullet(')) 'driver never constructs the engine SpeedChangingBullet'
Check (-not $module.Contains('.Fire(')) 'driver never calls Fire itself'
Check (-not $module.Contains('bullet.Position =')) 'driver never writes a bullet''s position'
Check ($module.Contains('typeof(TankTreaderAreaDenial1).AssemblyQualifiedName')) 'the original script is named as the source'
Check ($module.Contains('source.BulletManager = tankTreaderBank;')) 'the real AIBulletBank drives it'
# Bank discovery must not guess a GUID and must key on the original's own hugeBullet key.
Check ($module.Contains('EnemyDatabase.Instance.Entries')) 'bank comes from the live database'
Check ($module.Contains('TankTreaderHasBankKey')) 'bank key presence is checked'
Check ($module.Contains('"hugeBullet"') -or $module.Contains("TankTreaderParentBankKey")) 'the original''s own hugeBullet key is used'
Check ($module.Contains('entry.GetPrefab<AIActor>()')) 'the prefab is read from the live database entry'
Check ($module.Contains('String.CompareOrdinal')) 'multiple matches are resolved deterministically'
# The four kinds are separated by what the original's own Fire call really carried, never by a name.
Check ($module.Contains('private static string TankTreaderKindOf(Bullet bullet, TankTreaderFireInfo info)')) 'the kind is decided from the live Fire call'
Check ($module.Contains('info.subBullet is TankTreaderAreaDenial1.HugeBullet')) 'the parent is the live sub-bullet instance'
Check ($module.Contains('info.subBullet is SpeedChangingBullet')) 'the slow ring is the live sub-bullet instance'
Check ($module.Contains('m_fireSemicircles')) 'the emitter flag is the original''s own field'
Check ($module.Contains('TankTreaderEmitterField.GetValue')) 'the emitter flag is read off the live object'
Check ($module.Contains('info.manualControl && !info.emitterLive')) 'the fast ring is separated by the parent''s own live state'
Check ($module.Contains('&& !info.emitterReadable) return null;')) 'an unreadable emitter flag yields no kind instead of a silent reclassification'
# Harmonic identity: the kind is attributed through the real Fire call, never through RootTransform or proximity.
Check (-not $module.Contains('bullet.RootTransform ==')) 'children are not bound by RootTransform'
# Every asserted number comes from the original's own constants.
$constants=@('TankTreaderStartSpeed = 6f','TankTreaderDecelerationTicks = 180','TankTreaderHangTicks = 300f',
    'TankTreaderEmitterStopMargin = 45f','TankTreaderEmitterCadence = 45','TankTreaderEmitterStartWait = 60',
    'TankTreaderSemicircleRunLength = 4','TankTreaderSemicirclePhases = 3','TankTreaderSemicircleStep = 10f',
    'TankTreaderSemicircleSpeed = 9f','TankTreaderRingCount = 36','TankTreaderRingFastSpeed = 12f',
    'TankTreaderRingSlowOffset = 5f','TankTreaderRingSlowSpeed = 8f','TankTreaderRingSlowNewSpeed = 12f',
    'TankTreaderRingSlowTerm = 30','TankTreaderSwayAmplitude = 0.12f','TankTreaderSwayArgumentDivisor = 5f',
    'TankTreaderRingStep = 10f')
foreach($constant in $constants){ Check ($module.Contains($constant)) "the original's own constant is a named constant: $constant" }
# The stop offset and the ring offset are derived from the original's own expressions, not written as bare
# magic numbers, and the strict comparison's own +1 is visible in the arithmetic.
Check ($module.Contains('(int)(TankTreaderHangTicks - TankTreaderEmitterStopMargin) + 1')) 'the emitter stop offset is derived from the original''s own strict comparison'
Check ($module.Contains('get { return (int)TankTreaderHangTicks; }')) 'the ring offset is derived from HugeBulletHangTime'
Check ($module.Contains('get { return TankTreaderEmitterStartWait + 1; }')) 'the first emission tick is derived from the original''s own Wait(60)'
# The sway mirror is evaluated from the OBSERVED anchor and hang index, so it can never be refitted.
Check ($module.Contains('record.hangTrueX = bullet.Position.x;')) 'the sway anchor is the observed hang position'
Check ($module.Contains('Mathf.Sin((float)i / TankTreaderSwayArgumentDivisor * Mathf.PI)')) 'the sway mirror is the original''s own expression'
# The anchor is taken exactly once, from the live bullet on the tick the hang began, and the prediction is
# never derived from the samples it is later compared against.
Check (([regex]::Matches($module,'hangTrueX = ')).Count -eq 1) 'the anchor is set exactly once'
Check ($module.Contains('sample.predictedSwayX = predictedX - record.hangTrueX;')) 'the prediction is the formula evaluated from the anchor'
Check (-not $module.Contains('predictedSwayX = sample.')) 'the prediction is never fitted to the observed offset'
Check (-not $module.Contains('hangTrueX = sample.')) 'the anchor is never re-fitted to a later sample'
# The two phases must be two verdicts, and a phase that did not happen must be published as a failure of
# its own group plus an uncovered item attributed to that group.
Check ($module.Contains('TankTreaderValidateEmitterPhase') -and $module.Contains('TankTreaderValidateRingPhase')) 'the two phases have separate validators'
Check ($module.Contains('"emitterPhase"') -and $module.Contains('"ringPhase"')) 'the two phases are separate conclusion groups'
$groupOrderIndex=$module.IndexOf('{ "objectExists", "emitterPhase", "ringPhase", "screenVisible", "peersSync", "performance" }')
Check ($groupOrderIndex -ge 0) 'both phase groups are in the published group order'
Check ($module.Contains('TankTreaderGroupCheck("emitterPhase", false, "the original''s own FireSemicircles task really fired a group"')) 'a run with no emission fails the emitter group rather than skipping it'
Check ($module.Contains('TankTreaderGroupCheck("ringPhase", false, "the parent''s own final double ring was really fired"')) 'a run with no ring fails the ring group rather than skipping it'
Check ($module.Contains('the emitter stopped before the ring began')) 'the two phases must be distinct'
Check ($module.Contains('so the emitter phase never happened')) 'a missing emitter phase is published as uncovered'
Check ($module.Contains('so this phase never happened in this run')) 'a missing ring phase is published as uncovered'
# The per-tick block belongs to the Motion axis only, and the driver gates it there.
Check ($module.Contains('if (!motion) return rows;')) 'the per-tick rows are produced only on the Motion axis'
Check ($module.Contains('"motionRowsCovered", tankTreaderMotion')) 'the evidence says which axis produced the per-tick rows'
Check ($module.Contains('if (tankTreaderMotion) TankTreaderValidateEmitterMotion(parent, tag);')) 'the per-tick sway is asserted only where the samples exist'
Check ($module.Contains('if (tankTreaderMotion)') -and $module.Contains('TankTreaderGroupCheck("ringPhase", accelerated == measured,')) 'the per-tick acceleration is asserted only in the Motion axis'
# The phase clocks are read in BOTH axes, before the Motion guard.
$observeIndex=$module.IndexOf('if (record.kind == TankTreaderKindParent) p.ObserveTankTreaderParent(record, __instance);')
$motionGuard=$module.IndexOf('if (!p.tankTreaderMotion) return;')
Check ($observeIndex -ge 0 -and $motionGuard -gt $observeIndex) 'the parent''s own phase clocks are read before the Motion guard'
# FAIL_HARNESS stays distinct, and a zero-match bank scan is never a product failure.
Check ($module.Contains('FAIL_HARNESS')) 'harness failure is a distinct state'
Check ($module.Contains('problem = "No EnemyDatabase prefab exposes the bank key hugeBullet with a non-null BulletObject."')) 'a zero-match scan is a harness failure with its reason'
Check ($module.Contains('InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + tankTreaderBankScanned)')) 'the bank failure is reported without writing evidence as a product verdict'
# The measured window and the picture are required observations, not decoration.
Check ($module.Contains('tankTreaderWindowBulletFrames == 0') -and $module.Contains('the measured window contained no frame with live bullets')) 'an empty measured window is a harness failure'
Check ($module.Contains('ShotgrubOnScreen(camera, record.projectile.transform.position)')) 'visibility is a real viewport projection'
Check ($module.Contains('DrainSeconds')) 'the drain bound is published'
# The client must not re-drive the script and must not restate the authority's phase verdicts.
Check ($module.Contains('"client does not execute another original root"')) 'the client is checked for not re-driving the script'
Check ($module.Contains('TankTreaderValidateEmitterClients') -and $module.Contains('TankTreaderValidateRingClients')) 'the client answers with its own arrival timeline'
Check ($module.Contains('phase verdict itself is the authority''s own record')) 'the client does not restate a phase verdict it cannot observe'
# The in-fire capture is a real picture request-time record.
Check ($module.Contains('request-time metadata; the asynchronous PNG may land on a later frame')) 'the capture row states it is request-time metadata'
Check ($module.Contains('rendererEnabled is Unity''s Renderer.enabled component flag and is never presented as evidence')) 'rendererEnabled is not claimed as visibility'
# The runner must admit this instance everywhere the sibling entry is admitted.
$runner=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'))
$siblingCount=([regex]::Matches($runner,"'shotgrub-grub-wiggle'")).Count
$ownCount=([regex]::Matches($runner,"'tanktreader-area-denial-emitter'")).Count
Check ($siblingCount -ge 3) 'the sibling instance is still admitted at every registration point'
Check ($ownCount -eq $siblingCount) 'this instance is admitted at exactly the same registration points as the sibling'
Check ($runner.Contains("'RealPlayTankTreaderInstance.cs'")) 'the driver is in the runner''s copy list'
Check ($runner.Contains("(Join-Path `$inputs 'RealPlayTankTreaderInstance.cs')")) 'the driver is in the runner''s csc source list'
# The probe must schedule the entry the same way it schedules the sibling.
$probe=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProbe.cs'))
Check ($probe.Contains('InstallTankTreaderDiagnostics(observation);')) 'the diagnostics are installed'
Check ($probe.Contains('if (TankTreaderMode) ObserveTankTreaderFrame();')) 'the per-frame sampler is dispatched'
Check ($probe.Contains('else if (TankTreaderMode) yield return TankTreaderChecks();')) 'the checks are dispatched'
$arena=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs'))
Check ($arena.Contains('public const string TankTreaderInstanceId = "tanktreader-area-denial-emitter";')) 'the arena knows the instance id'
Check ($arena.Contains('new Admission(TankTreaderInstanceId, Default)')) 'the instance is admitted on the default layout'
# The live source file must still be the one the record names: same digest, same members.
if(Test-Path -LiteralPath $sourcePath){
    $liveHash=(Get-FileHash -LiteralPath $sourcePath).Hash
    Check ($liveHash -ceq 'AFA0CC9301659D4C29771B12C146F1928DE5201CD5DF37D56047234B0AB327E4') 'the decompiled original still has the recorded sha256'
    $sourceText=[IO.File]::ReadAllText($sourcePath)
    Check ($sourceText.Contains('public static float HugeBulletStartSpeed = 6f;')) 'the original still declares HugeBulletStartSpeed = 6f'
    Check ($sourceText.Contains('public static int HugeBulletDecelerationTime = 180;')) 'the original still declares HugeBulletDecelerationTime = 180'
    Check ($sourceText.Contains('public static float HugeBulletHangTime = 300f;')) 'the original still declares HugeBulletHangTime = 300f'
    Check ($sourceText.Contains('base("hugeBullet")')) 'the original still builds its bullet on the hugeBullet key'
    Check ($sourceText.Contains('i / 4 % 3 == phase')) 'the original still partitions its 36 directions by i / 4 % 3'
    Check ($sourceText.Contains('HugeBulletHangTime - 45f')) 'the original still stops the emitter 45 ticks before the end'
    Check ($sourceText.Contains('new SpeedChangingBullet(12f, 30)')) 'the original still uses SpeedChangingBullet(12f, 30)'
}

# A single-group Performance request must be refused before any output, product or process exists.
$refused=$false
try{& (Join-Path $PSScriptRoot $wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}
catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping complete original scripts.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'

# The wrapper reads the parent's own phase clocks from the run's own parent row, because that is the only
# place the driver publishes them (RealPlayTankTreaderInstance.cs:2122-2143, TankTreaderParentRow). Read off
# a per-bullet shot row (TankTreaderShotRow, :2092-2120) they are $null and [int]$null is 0, which is how
# both the Motion and the Performance sample used to fail with "reached zero on tick 0" before any clock
# was ever compared.
$wrapperText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $wrapper))
Check ($wrapperText.Contains('$pc=$run.parent')) 'the phase clocks are read from the run''s own parent row'
Check ($wrapperText.Contains('published no ''$clock'' phase clock')) 'a parent row without a clock is refused instead of read as zero'
$clockReads=[regex]::Matches($wrapperText,'\$p\.(firstZeroSpeedTick|hangStartTick|emitterStopOffset|firstEmissionTick|emitterStopTick|firstRingTick|ringOffset)')
Check ($clockReads.Count -eq 0) 'no phase clock is read off a parent shot row'
# The number of parents is judged per measurement -- one for Motion, the record's own eight overlapping
# complete scripts for Performance -- and never degenerates into "at least one".
Check ($wrapperText.Contains('if($Measurement -ceq ''Motion''){') -and $wrapperText.Contains('$keptRuns.Count -ne $declaredGroups')) 'the parent count is judged per measurement, never as at least one'
Check ($wrapperText.Contains('$runParentIds') -and $wrapperText.Contains('$distinctRounds') -and $wrapperText.Contains('$distinctSeeds')) 'the Performance parents must be distinct scripts with distinct parents'
Check ($wrapperText.Contains('groups_performance') -and $wrapperText.Contains('groups_motion')) 'the admitted script count comes from the instance record itself'
# A script count that is not the record's own is refused before any output, product or process exists, in
# both measurements: a two-script Performance sample can never stand in for the ticket's eight, and a
# Motion sample can never be padded to eight.
$mismatch=$false
try{& (Join-Path $PSScriptRoot $wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist-2') -Measurement Performance -Groups 2}
catch{$mismatch=$_.Exception.Message -ceq 'The Performance measurement observes 8 complete original script(s), not 2.'}
Check ($mismatch -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist-2'))) 'a Performance count that is not the record''s own is refused before output'
$motionMismatch=$false
try{& (Join-Path $PSScriptRoot $wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist-3') -Measurement Motion -Groups 8}
catch{$motionMismatch=$_.Exception.Message -ceq 'The Motion measurement observes 1 complete original script(s), not 8.'}
Check ($motionMismatch -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist-3'))) 'a Motion count that is not the record''s own is refused before output'
$result=@{kind='offline-options-only';issue=$issue;instance=$instance;checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
$result|ConvertTo-Json -Depth 8
