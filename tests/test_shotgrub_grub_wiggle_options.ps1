#requires -Version 7.0
# #51 offline: the wrapper's own option surface, the per-bullet evidence level the wrapper reads, the
# round schedule that makes the performance volleys really overlap, and the capture metadata both
# sides require. No game, no native acceptance, no product launch.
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

$instance='shotgrub-grub-wiggle'
$wrapper='test_shotgrub_grub_wiggle_native.ps1'
$options='test_shotgrub_grub_wiggle_options.ps1'
$driver='RealPlayShotgrubManAttackInstance.cs'
foreach($name in @($wrapper,'run_real_play_probe.ps1',$options)){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq $wrapper){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
        Check ($parameters.Count -eq 5) 'no parameter beyond the five the ticket''s schedule needs'
        $groupsParam=@($ast.ParamBlock.Parameters|Where-Object {$_.Name.VariablePath.UserPath -ceq 'Groups'})[0]
        $range=@($groupsParam.Attributes|Where-Object {$_.TypeName.Name -ceq 'ValidateRange'})[0]
        Check ($null -ne $range -and [int]$range.PositionalArguments[0].Value -eq 1 -and [int]$range.PositionalArguments[1].Value -eq 64) 'the admitted group range is 1..64'
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot "projectile-instances/$instance.json") -Raw|ConvertFrom-Json
Check ($record.schema -eq 1 -and $record.issue_id -eq 51 -and $record.projectile_id -ceq 'PRJ-ENEMY-SHOTGRUB-GRUB') 'the record carries this ticket identity'
Check ($record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance -and
    $record.native_entry.branch -ceq 'grub') 'the native entry is admitted for the grub branch'
Check ($record.native_entry.wrapper -ceq "tests/$wrapper" -and $record.native_entry.source -ceq "tests/$driver") 'the record names this wrapper and driver'
Check ($record.native_entry.groups_performance -eq 8 -and $record.native_entry.seconds -eq 20) 'the performance axis asks for 8 volleys inside 20 seconds'
Check (@($record.native_entry.measurements) -contains 'Motion' -and @($record.native_entry.measurements) -contains 'Performance') 'both measurements remain admitted'

$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $driver))
function Method([string]$Marker){
    $start=$module.IndexOf($Marker,[StringComparison]::Ordinal)
    if($start -lt 0){throw "Missing source method: $Marker"}
    $open=$module.IndexOf('{',$start);$depth=0
    for($i=$open;$i -lt $module.Length;$i++){
        if($module[$i] -eq '{'){$depth++}elseif($module[$i] -eq '}'){$depth--;if($depth -eq 0){return $module.Substring($start,$i-$start+1)}}
    }
    throw "Unbounded method: $Marker"
}
$row=Method 'private Dictionary<string, object> ShotgrubBulletRow'
$childRow=Method 'private static List<Dictionary<string, object>> ShotgrubChildRows'
# The per-bullet row is the level the wrapper reads: every field #51 asserts on a child must live here.
foreach($field in @('manualControlSeen','suppressVfxSeen','wiggleSamples','lateralFirst','lateralLast',
    'waveformCovered','waveformPhase','waveformResidual','excursionCovered','excursionWorst',
    'motionRows','motionRowsBounded','motionRowsTotal','spawnTick','endTick','nativeTermination',
    'onScreenSamples','screenSamples','worldId','bankKey','prefab','sprite','rendererEnabled','children')){
    Check ($row.Contains('"' + $field + '"')) "the per-bullet row publishes $field"
}
# The nested identity row stays the light split row: 16 fields, no motion and no wiggle.
$childKeys=@([regex]::Matches($childRow,'"([A-Za-z][A-Za-z0-9]*)"')|ForEach-Object { $_.Groups[1].Value })
Check ($childKeys.Count -eq 16) 'the nested split row still carries exactly its 16 identity fields'
foreach($field in @('manualControlSeen','suppressVfxSeen','wiggleSamples','waveformCovered','excursionCovered','motionRows')){
    Check ($childKeys -notcontains $field) "the nested split row does not publish $field"
}
# The evidence publishes each split child at the same per-bullet level as its parent.
Check ($module.Contains('foreach (ShotgrubBullet child in record.children) bullets.Add(ShotgrubBulletRow(child));')) 'every split child is published as its own per-bullet row'

# The seed budget covers the requested performance groups, and the blocking round is gone.
$m=[regex]::Match($module,'ShotgrubMaxRounds = (\d+);')
Check ($m.Success) 'the seed budget is a named constant'
Check ($m.Success -and [int]$m.Groups[1].Value -ge [int]$record.native_entry.groups_performance) 'the seed budget covers the performance group count'
Check (-not [regex]::IsMatch($module,'StartCoroutine\(ShotgrubFireRound\(')) 'no round is waited out as a blocking coroutine'
Check ($module.Contains('private void BeginShotgrubRound(int round, int seed)')) 'a round is started without waiting for it'
Check ($module.Contains('float stagger = ShotgrubStagger(wanted, seconds);') -and
    $module.Contains('yield return new WaitForSeconds(stagger);')) 'consecutive volleys are started on a stagger'
Check ($module.Contains('float fireUntil = until - ShotgrubStartRoomSeconds - ShotgrubStartMarginSeconds;') -and
    $module.Contains('if (Time.realtimeSinceStartup > fireUntil) break;')) 'every start is admitted only inside the measured window'
Check ([regex]::IsMatch($module,'ShotgrubStagger\(int wanted, int seconds\)[\s\S]{0,600}Mathf\.Clamp\(slot, \.1f, ShotgrubStaggerMaximum\)')) 'the stagger stays below one flight so volleys overlap'
# The schedule arithmetic itself, computed from the driver's own constants and the case's own numbers:
# 8 starts, each child flying the original's 360 ticks (6 s at the driver's 60 fps), must all finish
# inside the 20 s window, and the stagger must be shorter than one flight so they really overlap.
$settleValue=[double]([regex]::Match($module,'ShotgrubSettleSeconds = ([0-9.]+)f').Groups[1].Value)
$roomValue=[double]([regex]::Match($module,'ShotgrubStartRoomSeconds = ([0-9.]+)f').Groups[1].Value)
$marginValue=[double]([regex]::Match($module,'ShotgrubStartMarginSeconds = ([0-9.]+)f').Groups[1].Value)
$staggerMax=[double]([regex]::Match($module,'ShotgrubStaggerMaximum = ([0-9.]+)f').Groups[1].Value)
$wanted=[int]$record.native_entry.groups_performance
$window=[int]$record.native_entry.seconds
$flight=360.0/60.0
$staggerSchedule=[Math]::Min($staggerMax,[Math]::Max(.1,($window-$roomValue-$marginValue)/$wanted))
Check ($settleValue -ge $flight -and $roomValue -gt 0 -and $marginValue -gt 0 -and $staggerMax -gt 0) 'the schedule constants are readable and the settle bound covers one flight even under load'
Check ($staggerSchedule -lt $flight) 'the stagger is shorter than one child flight, so consecutive volleys are airborne together'
Check (((($wanted-1)*$staggerSchedule)+$flight) -lt $window) 'the last of the 8 volleys finishes its own flight inside the 20 s window'
# The measured window closes before the settle, so the authority's window is the same span as the client's.
Check ([regex]::IsMatch($module,'BeginProjectileCasePhase\(3\);\s*\r?\n\s*yield return StartCoroutine\(SettleShotgrubRounds\(\)\);')) 'the settle that waits for end ticks runs outside the measured window'
foreach($field in @('windowOverlapFrames','windowPeakVolleys')){
    Check ($module.Contains('"' + $field + '"')) "the driver publishes $field"
}
Check ($module.Contains('ShotgrubCountLiveVolleys();')) 'the overlap is counted per frame'
Check ($module.Contains('shotgrubWindowOverlapFrames > 0') -and $module.Contains('role == "A" && !shotgrubMotion')) 'the performance group asserts a real overlap on the authority only'

# The capture row is the artifact both peers publish: request-time metadata plus the landed bytes.
$capture=Method 'private IEnumerator CaptureShotgrubInFire'
foreach($field in @('file','role','volley','requestFrame','requestUnscaledTime','liveProjectiles','worldIds','bytes','sha256','landed','note')){
    Check ($capture.Contains('"' + $field + '"')) "the capture row carries $field"
}

$wrapperText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $wrapper))
# This ticket's rows are selected from the per-bullet list by branch, not from the nested identity row.
# The selection expression itself, run against a mixed synthetic list: the gross parent row must not
# be picked up and the grub per-bullet row must be, with its flags converting exactly as the wrapper
# compares them (`[int]` of a JSON boolean).
$mixed=[pscustomobject]@{rounds=@([pscustomobject]@{bullets=@(
    [pscustomobject]@{branch='gross';manualControlSeen=$false;wiggleSamples=0},
    [pscustomobject]@{branch='grub';manualControlSeen=$true;suppressVfxSeen=$true;wiggleSamples=3;onScreenSamples=2;nativeTermination='DieInAir';spawnTick=0;endTick=360}
)})}
$selected=@($mixed.rounds|ForEach-Object { $_.bullets }|Where-Object { $_.branch -ceq 'grub' })
Check ($selected.Count -eq 1 -and [int]$selected[0].manualControlSeen -eq 1 -and [int]$selected[0].wiggleSamples -gt 0) 'the per-bullet selection picks the grub row out of a mixed list'
Check ($wrapperText.Contains('$grubShots=@($a.rounds|ForEach-Object { $_.bullets }|Where-Object { $_.branch -ceq $branch })')) 'the wrapper reads its own per-bullet rows'
Check ($wrapperText.Contains('$grubChildren=@()') -and $wrapperText.Contains('$grubChildren+=@($children)')) 'the split identity rows are kept separately for the split checks'
foreach($field in @('manualControlSeen','suppressVfxSeen','wiggleSamples','waveformCovered','waveformPhase','waveformResidual','excursionCovered','excursionWorst','motionRows')){
    Check (($wrapperText.Contains('$shot.' + $field)) -or ($wrapperText.Contains('$_.' + $field))) "the wrapper reads $field from the per-bullet row"
    Check (-not $wrapperText.Contains('$child.' + $field)) "the wrapper never reads $field from the nested identity row"
}
# The old read is wrong by construction: the identity row has no such key, so [int]$null is 0 and
# `-ne 1` is true for every child regardless of the real flight. The per-bullet row carries them.
$identityRowSample=[pscustomobject]@{ordinal=0;speed=8;children=@()}
Check ([int]$identityRowSample.manualControlSeen -ne 1 -and [int]$identityRowSample.suppressVfxSeen -ne 1) 'a row without the flags always fails the manual-control criterion (the old read could never pass)'
$bulletRowSample=[pscustomobject]@{manualControlSeen=$true;suppressVfxSeen=$true}
Check ([int]$bulletRowSample.manualControlSeen -eq 1 -and [int]$bulletRowSample.suppressVfxSeen -eq 1) 'the per-bullet row carries both flags as the wrapper now reads them'
Check ($wrapperText.Contains('Split child worldId $($child.worldId) is published as $($row.Count) per-bullet rows instead of exactly one.')) 'every split child is joined to exactly one per-bullet row'
# The criteria themselves are unchanged: none of the ticket's bounds may be relaxed here.
foreach($bound in @('outside the 0.02 bound','short of the original''s excursion','outside the original''s +/-0.75',
    '$lifetime -lt 358 -or $lifetime -gt 362','never set ManualControl on a live child.',
    'never suppressed VFX on a live child.')){
    Check ($wrapperText.Contains($bound)) "the original criterion is retained: $bound"
}
Check ($wrapperText.Contains('if($landed.Count -lt 1){throw "Peer $($peer.role) kept no in-fire screenshot that landed on disk."}')) 'a landed in-fire capture is still required of both peers'
Check ($wrapperText.Contains('if([int]$capture.liveProjectiles -lt 1)') -and $wrapperText.Contains('if([long]$capture.bytes -lt 1)')) 'a capture with no live projectile or no bytes is still refused'
Check ($wrapperText.Contains('$grubShots.Count -lt 6')) 'a run with too few of this ticket''s bullets is still refused'

# Both refusals must happen before any output exists and before the product is touched.
$refused=$false
try{& (Join-Path $PSScriptRoot $wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}
catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping original volleys.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'
$refused=$false
try{& (Join-Path $PSScriptRoot $wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist-2') -Seconds 15}
catch{$refused=$true}
# The wrapper resolves the frozen product before it creates output; a machine that already runs the
# game is refused even earlier. Both are pre-output refusals, so the assertion is that nothing was
# created, not which of the two gates fired first.
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist-2'))) 'a run with an unusable product is refused before output is created'

$failed=@($checks|Where-Object {-not $_.passed})
$result=@{kind='offline-options-capture-only';instance=$instance;issue=51;checks=$checks.Count;failures=$failed
    checksPassed=($checks.Count-$failed.Count);gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
