#requires -Version 7.0
# #67 offline options check: only this ticket's own wrapper rules, its instance record and the shared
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
$instance='dragun-rocket1-shrapnel'
$wrapperName='test_dragun_rocket1_shrapnel_native.ps1'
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
Check ($record.issue_id -eq 67 -and $record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance) 'independent instance admission identity'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayDraGunRocketInstance.cs'))
$wrapper=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $wrapperName))
# --- shared scaffolding: the two tickets share the driver, never their verdicts ---
Check ($module.Contains('private const string DragunRocketBurstInstanceId = "dragun-rocket1-burst";') -and
    $module.Contains('private const string DragunRocketShrapnelInstanceId = "dragun-rocket1-shrapnel";')) 'each ticket is selected by its own instance id'
Check ($module.Contains('private int DragunRocketHostIdLimitPerRound()') -and
    $module.Contains('DragunRocketTicket == "shrapnel" ? DragunRocketShrapnelCount : DragunRocketBurstCount')) 'the fragment family is judged against its own 12, not the 137'
Check (-not ($module -match 'new\s+DraGunRocket1\.(Rocket|ShrapnelBullet)\s*\(') -and -not ($module -match '\.Fire\s*\(')) 'the driver never constructs a rocket/fragment and never calls Fire'
Check ($module.Contains('EnemyDatabase.Instance.Entries') -and $module.Contains('DragunRocketHasBankKey')) 'the bank comes from the live database'
# F1: a fragment's own tick only exists after Bullet.Initialize; the burst is anchored on the rocket's tick.
Check ($module.Contains('postfix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketAfterInitialize")') -and
    $module.Contains('public static void DragunRocketAfterInitialize(Bullet __instance)')) 'F1 the spawn tick is read by a Bullet.Initialize postfix'
Check (-not $module.Contains('spawnTick = bullet.Tick,')) 'F1 the pre-Initialize OnBulletSpawned tick read is gone'
Check ($wrapper.Contains('$fragment.parentTick -ne [int]$rocket[0].endTick') -and
    $wrapper.Contains('$fragment.spawnFrame -ne [int]$rocket[0].endFrame')) 'F1 the wrapper anchors the fragments on the rocket tick and frame'
Check (-not $wrapper.Contains('$fragment.spawnTick -ne [int]$rocket[0].endTick')) 'F1 the wrapper no longer compares the fragment tick with the rocket tick'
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
# F5: the lateral term must be built with the script's own perpendicular, DegreesToVector(direction - 90).
Check ($module.Contains('return new Vector2((float)Math.Sin(radians), -(float)Math.Cos(radians));')) 'F5 the perpendicular is the script''s own (sin, -cos)'
Check (-not $module.Contains('return new Vector2(-(float)Math.Sin(radians), (float)Math.Cos(radians));')) 'F5 the inverted perpendicular is gone'
Check ($module.Contains('Vector2 centre = position - DragunRocketPerpendicular(shot.direction) * DragunRocketWiggleAt(shot, index);') -and
    $module.Contains('float error = Mathf.Abs(sample.wiggle - want);')) 'F5 the straight-centre residual and the swing are still judged against the script'
# F6: Wait(Random.Range(0,10)) hands the task d-1, so the first manoeuvre tick is d+1, i.e. 2..10.
Check ($wrapper.Contains('[int]$fragment.firstMovementTick -lt 2 -or [int]$fragment.firstMovementTick -gt 10')) 'F6 the wrapper accepts the real 2..10 first-manoeuvre window'
Check (-not $wrapper.Contains('[int]$fragment.firstMovementTick -gt 9')) 'F6 the 0..9 window is gone'
Check ($module.Contains('private const int DragunRocketFirstMoveTickMin = 2;') -and
    $module.Contains('private const int DragunRocketFirstMoveTickMax = 10;')) 'F6 the driver still publishes the same 2..10 window'
# The fragment family is still counted without cropping the 137-bullet burst it belongs to.
Check ($wrapper.Contains('if($shots.Count -ne 138)') -and $wrapper.Contains('12*$a.runs.Count')) 'the wrapper still requires the whole 138-object round and 12 fragments per round'
# --- §8 判据调整（momus-67 放行清单；本轮唯一被授权的判据放宽，逐条钉住校准后的形状）---
Check ($module.Contains('private const int DragunRocketShrapnelMinFlightSamples = 40;')) '§8.1 the fragment flight gate is the measured 40-sample floor'
Check (-not $module.Contains('shot.samples >= DragunRocketManoeuvreTicks / 2')) '§8.1 the unreachable 180-sample flight gate is gone'
Check ($wrapper.Contains('if($samples -lt 40)')) '§8.3 the wrapper gates a real flight on the same 40-sample floor'
Check (-not $wrapper.Contains('if($ticks -lt 358)')) '§8.3 the wrapper no longer requires unreachable 358 manoeuvre ticks'
Check ($module.Contains('shot.nativeTermination == "DieInAir"') -and $module.Contains('shot.nativeTermination == "HitTile"')) '§8.2 the driver branches on both original native terminations'
Check ($module.Contains('ended natively by HitTile after movementTicks=')) '§8.2 a HitTile end publishes movementTicks/endTick/samples and is recorded uncovered'
Check ($wrapper.Contains('$receipt.fragmentTerminations[$termination]')) '§8.3 the wrapper publishes every fragment termination'
Check ($wrapper.Contains('$receipt.uncovered=@($receipt.uncovered)+"shrapnel worldId=')) '§8.3 a HitTile fragment end is published as uncovered, not failed'
Check ($wrapper.Contains('-cne ''DieInAir'' -and $termination -cne ''HitTile''')) '§8.4 the wrapper admits DieInAir and HitTile only, and still refuses other ends'
Check (-not $module.Contains('rocket.damage > 0f && rocket.hitsPlayer')) '§8.5 the rocket gate no longer demands a player hit'
Check ($module.Contains('rocketPrefabConfig')) '§8.5 the prefab-side collision/damage readings stay published'
# F1: Motion 只跑 requested 轮，不再串行重射（旧行为：requests=1 跑了 7 轮）。
Check ($module.Contains('if (roundsKept >= wanted) return false;')) 'F1 no round is started once the requested count is reached'
# F4: 客户端轮次归属来自 A 的 BeginRound marker，逐轮 join 发布；wrapper 不加 B 门槛。
Check ($module.Contains('A-dragun-rocket-round-') -and $module.Contains('clientRoundRule')) 'F4 the client attributes replicas to the authority round markers'
Check (-not $wrapper.Contains('clientRoundRule')) 'F4 the wrapper adds no client round gate'
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check (([regex]::Matches($runner,[regex]::Escape("'$instance'"))).Count -ge 2) 'the runner admits the instance id in its gates'
Check ($runner.Contains('RealPlayDraGunRocketInstance.cs')) 'the runner freezes the shared driver in the probe compile'
$refused=$false
try{& (Join-Path $PSScriptRoot $wrapperName) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping original volleys.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'
$result=@{kind='offline-options-only';issue=67;instance=$instance;checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
