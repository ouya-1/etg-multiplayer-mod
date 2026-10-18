#requires -Version 7.0
# #66 offline options check: only this ticket's own wrapper rules, its instance record and the shared
# driver's source text are read. No game is launched, no native acceptance is claimed, and no output of the
# native runner is produced.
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
$instance='dragun-rocket1-burst'
$wrapperName='test_dragun_rocket1_burst_native.ps1'
foreach($name in @($wrapperName,'run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq $wrapperName){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
        Check (@($parameters|Where-Object {$_ -notin @('ProductPath','Out','Measurement','Groups','Seconds')}).Count -eq 0) 'the wrapper exposes no extra parameter'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot ("projectile-instances/$instance.json")) -Raw|ConvertFrom-Json
Check ($record.issue_id -eq 66 -and $record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance) 'independent instance admission identity'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayDraGunRocketInstance.cs'))
$wrapper=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $wrapperName))
# --- shared scaffolding: the two tickets share the driver, never their verdicts ---
Check ($module.Contains('private const string DragunRocketBurstInstanceId = "dragun-rocket1-burst";') -and
    $module.Contains('private const string DragunRocketShrapnelInstanceId = "dragun-rocket1-shrapnel";')) 'each ticket is selected by its own instance id'
Check ($module.Contains('DragunRocketCheck(role != "A" || dragunRocketUnbound == 0, "every native spawn belonged to a recorded burst");')) 'the driver still requires every native spawn to belong to a recorded burst'
Check (-not ($module -match 'new\s+DraGunRocket1\.(Rocket|ShrapnelBullet)\s*\(') -and -not ($module -match '\.Fire\s*\(')) 'the driver never constructs a rocket/fragment and never calls Fire'
Check ($module.Contains('EnemyDatabase.Instance.Entries') -and $module.Contains('DragunRocketHasBankKey')) 'the bank comes from the live database'
# F1: a bullet's own tick must be read after Bullet.Initialize, never in the bank's OnBulletSpawned.
Check ($module.Contains('postfix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketAfterInitialize")') -and
    $module.Contains('public static void DragunRocketAfterInitialize(Bullet __instance)')) 'F1 the spawn tick is read by a Bullet.Initialize postfix'
Check (-not $module.Contains('spawnTick = bullet.Tick,')) 'F1 the pre-Initialize OnBulletSpawned tick read is gone'
Check ($module.Contains('child.parentTick != rocket.endTick') -and $module.Contains('child.spawnFrame != rocket.endFrame')) 'F1 the burst is anchored on the firing rocket tick and the end frame'
Check (-not $module.Contains('firstChildTick == rocket.endTick')) 'F1 the two different clocks are no longer compared'
# F2: the Performance window must really overlap and its peak must be a criterion.
Check ($module.Contains('private const float DragunRocketStaggerSeconds = .5f;') -and
    $module.Contains('private bool DragunRocketBurstAlive()')) 'F2 the Performance schedule staggers rounds across a live burst'
Check (-not $module.Contains('private IEnumerator DragunRocketRound(int round)')) 'F2 the blocking per-round coroutine is gone'
Check ($module.Contains('dragunRocketWindowPeakRounds >= 2') -and $module.Contains('dragunRocketWindowPeakBullets >= dragunRocketWindowPeakFloor')) 'F2 the overlap and the window peak are both judged'
Check ($wrapper.Contains('windowPeakRounds') -and $wrapper.Contains('windowPeakFloor')) 'F2 the wrapper re-reads the published peak and overlap'
# F4: the bank keys must be the ones the live bank really resolved, not three constants.
Check ($module.Contains('"boundBankKeys", DragunRocketBoundBankKeys(),') -and
    $module.Contains('private List<string> DragunRocketBoundBankKeys()')) 'F4 boundBankKeys is read from the live bank'
Check (-not $module.Contains('"boundBankKeys", new List<string>(new string[] {')) 'F4 the hardcoded boundBankKeys list is gone'
Check ($wrapper.Contains('boundBankKeyRows')) 'F4 the wrapper re-checks each resolved key and its prefab'
# F3: a SpeedChangingBullet appends its ramp as a task and DoTick runs every task before it increments
# Tick, so the first sampled tick already carries one increment and the step lands on that same sample.
Check ($module.Contains('Math.Abs(series[0] - (startSpeed + wantStep)) <= .01f')) 'F3 the first sample is compared with the spawn speed plus one increment'
Check (-not $module.Contains('Math.Abs(series[0] - startSpeed) < .01f')) 'F3 the impossible "first sample is the spawn speed" form is gone'
Check ($module.Contains('shot.firstTickChangedSpeed == shot.firstSampleTick,') -and
    -not $module.Contains('shot.firstTickChangedSpeed == shot.firstSampleTick + 1')) 'F3 the first ramp step is anchored on the first sampled tick itself'
Check ($module.Contains('if (i < DragunRocketRampTicks)')) 'F3 the increment loop stops before the flat tick after the ramp'
# The original's own layers are still counted, never cropped: 42 + 41 + 42 + 12 = 137 inside every round.
foreach($token in @('"42 plain default_novfx at speed 12"','"41 speed-changing default_novfx at speed 8"',
    '"42 speed-changing default_novfx at speed 4"','"12 shrapnel fragments"','"the burst is exactly 137 bullets plus the rocket"')){
    Check ($module.Contains($token)) "the burst shape is still judged ($token)"
}
Check ($wrapper.Contains('42*$a.runs.Count') -and $wrapper.Contains('41*$a.runs.Count') -and
    $wrapper.Contains('12*$a.runs.Count') -and $wrapper.Contains('137*$a.runs.Count')) 'the wrapper re-counts 42/41/42/12 per recorded round'
# The runner must admit the instance id through its gates and freeze the shared driver in the probe compile.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check (([regex]::Matches($runner,[regex]::Escape("'$instance'"))).Count -ge 2) 'the runner admits the instance id in its gates'
Check ($runner.Contains('RealPlayDraGunRocketInstance.cs')) 'the runner freezes the shared driver in the probe compile'
# The wrapper must refuse a single-volley Performance measurement before any output or product access.
$refused=$false
try{& (Join-Path $PSScriptRoot $wrapperName) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping original volleys.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'
$result=@{kind='offline-options-only';issue=66;instance=$instance;checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
