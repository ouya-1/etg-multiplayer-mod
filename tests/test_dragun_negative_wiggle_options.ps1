#requires -Version 7.0
# #64 static wiring test: no game is launched and no native result is claimed. It asserts that the
# wrapper, the record and the driver are wired together for THIS ticket only, and that the driver
# keeps the properties the ticket depends on (the original script really fires, the class is the
# script's own field, the wall is never cropped, and the tick clock is the script's own).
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

# Both tickets in this file share one driver but never one verdict: both records must exist and each
# wrapper must claim its own ticket, so a wrapper that went missing cannot pass by omission.
$pair=@(
    @{instance='dragun-negative-wiggle';issue=64;pid='PRJ-BOSS-DRAGUN-NEGATIVE-WIGGLE';branch='wiggle';wrapper='test_dragun_negative_wiggle_native.ps1';token='Wiggle'},
    @{instance='dragun-negative-space-pattern';issue=65;pid='PATTERN-BOSS-DRAGUN-NEGATIVE-SPACE';branch='pattern';wrapper='test_dragun_negative_space_pattern_native.ps1';token='Pattern'}
)
$scriptName=[IO.Path]::GetFileName($MyInvocation.MyCommand.Path)
$own=@($pair|Where-Object {$scriptName -ceq ('test_dragun_negative_'+$_.branch+'_options.ps1') -or
    ($_.branch -eq 'pattern' -and $scriptName -ceq 'test_dragun_negative_space_pattern_options.ps1')})
if($own.Count -ne 1){throw 'Options file must name exactly one branch.'}
$own=$own[0]
foreach($b in $pair){
    Check (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('projectile-instances/'+$b.instance+'.json'))) "record exists: $($b.instance)"
    Check (Test-Path -LiteralPath (Join-Path $PSScriptRoot $b.wrapper)) "native wrapper exists: $($b.branch)"
}
$source=Join-Path $PSScriptRoot 'RealPlayDraGunNegativeSpaceInstance.cs'
Check (Test-Path -LiteralPath $source) 'driver exists'
$module=[IO.File]::ReadAllText($source)

foreach($name in @($own.wrapper,'run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq $own.wrapper){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Walls','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) "$($own.branch): fixed public command parameters"
    }
}
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot ('projectile-instances/'+$own.instance+'.json')) -Raw|ConvertFrom-Json
Check ($record.schema -eq 1) "$($own.branch): evidence schema"
Check ($record.issue_id -eq $own.issue) "$($own.branch): record names this ticket"
Check ($record.projectile_id -ceq $own.pid) "$($own.branch): record names this projectile id"
Check ($record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $own.instance) "$($own.branch): independent instance admission identity"
Check ($record.native_entry.branch -ceq $own.branch) "$($own.branch): record branch"
Check ($record.native_status -ceq 'wired_not_run' -and $record.performance_status -ceq 'not_run' -and $record.close_eligible -eq $false) "$($own.branch): wired but not run, not closable"
Check ($record.native_entry.source -ceq 'tests/RealPlayDraGunNegativeSpaceInstance.cs') "$($own.branch): record points at the new driver"
Check ($record.native_entry.wrapper -ceq ('tests/'+$own.wrapper)) "$($own.branch): record points at this wrapper"
foreach($step in @($record.native_acceptance)){ if([string]::IsNullOrWhiteSpace($step)){throw 'empty acceptance step'} }
Check (@($record.native_acceptance).Count -ge 5) "$($own.branch): native acceptance is spelled out"
Check (@($record.performance_acceptance).Count -ge 3) "$($own.branch): performance acceptance is spelled out"
Check (@($record.closure_requires) -contains 'native' -and @($record.closure_requires) -contains 'performance') "$($own.branch): closure needs both axes"
Check (@($record.uncovered).Count -ge 3) "$($own.branch): uncovered items are published in the record"

# The driver must select this instance by its own id and must not be able to answer the other ticket.
foreach($b in $pair){
    Check ($module.Contains('"'+$b.instance+'"')) "driver selects an independent instance id: $($b.instance)"
}
Check ($module.Contains('private string NegativeSpaceBranch')) "$($own.branch): the branch is derived from the instance id"
# The wall must be produced by the real script through a real bank, never constructed here.
Check (-not $module.Contains('new WiggleBullet(')) "$($own.branch): driver never constructs the original bullet"
Check (-not $module.Contains('new DraGunNegativeSpace1')) "$($own.branch): driver never constructs the original root script"
Check ($module.Contains('typeof(DraGunNegativeSpace1).AssemblyQualifiedName')) "$($own.branch): the original script is named as the source"
Check ($module.Contains('source.BulletManager = negativeSpaceBank;')) "$($own.branch): the real AIBulletBank drives it"
Check (-not $module.Contains('bullet.Position =')) "$($own.branch): driver never writes a bullet's position"
# Bank discovery must not guess a GUID and must not lean on the shared bank key alone.
Check ($module.Contains('EnemyDatabase.Instance.Entries')) "$($own.branch): bank comes from the live database"
Check ($module.Contains('NegativeSpaceHasBankKey')) "$($own.branch): bank key presence is checked"
Check ($module.Contains('prefab.GetComponent<DraGunController>()') -and $module.Contains('prefab.GetComponent<DraGunHeadController>()')) "$($own.branch): the bearer is identified by its own controllers"
Check ($module.Contains('String.CompareOrdinal')) "$($own.branch): multiple matches are resolved deterministically"
Check ($module.Contains('FAIL_HARNESS')) "$($own.branch): harness failure is a distinct state"
# No cropping and no fabricated totals: the row count is compared against the drawn height's own
# arithmetic and the wall is never shortened.
Check ($module.Contains('NegativeSpaceMaximumSeeds = 4;')) "$($own.branch): the seed cap is a named constant"
Check ($module.Contains('UnityEngine.Random.InitState(seed);')) "$($own.branch): the run is seeded before Initialize"
Check ($module.Contains('expectedRows') -and $module.Contains('CeilToInt(run.lastCenterHeight / NegativeSpaceVerticalGap)')) "$($own.branch): the row count is the drawn height's own outcome"
Check (-not $module.Contains('NegativeSpaceNumBullets * NegativeSpaceExpectedRows')) "$($own.branch): no hard-coded total bullet count"
Check ($module.Contains('negativeSpaceLongestLifetime') -and $module.Contains('the bullet''s own 360-tick Vanish')) "$($own.branch): an unreached lifetime is published as uncovered"
Check (-not $module.Contains('the bullet''s own 360-tick Vanish", "unreachable"')) "$($own.branch): the uncovered lifetime carries its arithmetic"
# The class must come from the script's own field, not from a distance heuristic.
Check ($module.Contains('NegativeSpaceSuppressField') -and $module.Contains('m_suppressOffset')) "$($own.branch): the class is the script's own m_suppressOffset"
# The tick clock: DoTick ticks the script first and increments Tick afterwards, so the logical tick of
# the update just run is Tick - 1, and the wiggle mirror must be evaluated on that same clock.
Check ($module.Contains('int logical = __instance.Tick - 1;')) "$($own.branch): the row clock is Tick - 1"
Check ($module.Contains('NegativeSpacePredictedOffset(tick - 1, shot.xPeriod, shot.xMagnitude)')) "$($own.branch): the phase mirror is evaluated on the script's own tick"
Check ($module.Contains('referenceEquals(probe.negativeSpaceTickRoot, __instance)') -or
    $module.Contains('ReferenceEquals(probe.negativeSpaceTickRoot, __instance)')) "$($own.branch): the row window is anchored to the root's own DoTick"
Check (-not $module.Contains('bullet.RootTransform')) "$($own.branch): the driver does not bind children through RootTransform"
# The measured window and the picture are required observations, not decoration.
Check ($module.Contains('negativeSpaceWindowBulletFrames == 0') -and $module.Contains('NegativeSpaceHarnessFailure("the measured window contained no frame with live bullets')) "$($own.branch): an empty measured window is a harness failure"
Check ($module.Contains('NegativeSpaceOnScreen(camera, shot.projectile.transform.position)')) "$($own.branch): visibility is a real viewport projection"
Check ($module.Contains('rendererEnabled is Unity''s Renderer.enabled flag and is never presented as evidence')) "$($own.branch): rendererEnabled is not claimed as visibility"

# A single-wall Performance request must be refused before any output, product or process exists.
$refused=$false
try{& (Join-Path $PSScriptRoot $own.wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Walls 1}
catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping complete original walls.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-wall Performance refused before output or product access'

$result=@{kind='offline-options-only';issue=$own.issue;instance=$own.instance;checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
$result|ConvertTo-Json -Depth 8
