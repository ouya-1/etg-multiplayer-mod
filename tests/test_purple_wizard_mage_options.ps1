#requires -Version 7.0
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

$branches=@(
    @{branch='knight';instance='purple-wizard-knight';issue=53;token='KNIGHT'},
    @{branch='mage';instance='purple-wizard-mage-emitter';issue=54;token='MAGE'},
    @{branch='bard';instance='purple-wizard-bard-bounce';issue=55;token='BARD'},
    @{branch='rogue';instance='purple-wizard-rogue-teleport';issue=56;token='ROGUE'}
)
# Each options file checks its own branch end to end; the shared suite below still requires all four
# ids to exist, so a branch whose record or wrapper went missing cannot pass by omission.
$scriptName=[IO.Path]::GetFileName($MyInvocation.MyCommand.Path)
$own=@($branches|Where-Object {$scriptName -ceq ('test_purple_wizard_'+$_.branch+'_options.ps1')})
if($own.Count -ne 1){throw 'Options file must name exactly one branch.'}
$branches=@($own)
$allBranches=@('knight','mage','bard','rogue')
foreach($id in @('purple-wizard-knight','purple-wizard-mage-emitter','purple-wizard-bard-bounce','purple-wizard-rogue-teleport')){
    Check (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('projectile-instances/'+$id+'.json'))) "record exists: $id"
}
foreach($b in $allBranches){
    Check (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('test_purple_wizard_'+$b+'_native.ps1'))) "native wrapper exists: $b"
    Check (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('test_purple_wizard_'+$b+'_options.ps1'))) "options wrapper exists: $b"
}
$source=Join-Path $PSScriptRoot 'RealPlayPurpleWizardInstance.cs'
$module=[IO.File]::ReadAllText($source)

foreach($b in $branches){
    $wrapper='test_purple_wizard_'+$b.branch+'_native.ps1'
    foreach($name in @($wrapper,'run_real_play_probe.ps1')){
        $tokens=$null;$errors=$null
        $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
        Check ($errors.Count -eq 0) "$name parses"
        if($name -eq $wrapper){
            $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
            Check (@('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) "$($b.branch): fixed public command parameters"
        }
    }
    $record=Get-Content -LiteralPath (Join-Path $PSScriptRoot ('projectile-instances/'+$b.instance+'.json')) -Raw|ConvertFrom-Json
    Check ($record.issue_id -eq $b.issue -and $record.native_entry.admitted -and
        $record.native_entry.instance -ceq $b.instance -and $record.native_entry.branch -ceq $b.branch) "$($b.branch): independent instance admission identity"
    Check ($record.role_selection.root_randomizes -eq $true -and
        $record.role_selection.mechanism -like '*InitState*' -and
        $record.role_selection.never -like '*never removed*') "$($b.branch): record states the reseed-not-crop rule"
    Check ($module.Contains('["'+$b.instance+'"]') -or $module.Contains('"'+$b.instance+'"')) "$($b.branch): driver knows the instance id"
    Check ($module.Contains('private const int PurpleWizardMaxSeeds = 32;')) "$($b.branch): 32-seed cap is a constant"
    Check ($module.Contains('UnityEngine.Random.InitState(seed);')) "$($b.branch): driver reseeds before Initialize"
    Check ($module.Contains('new KnightBullet(') -eq $false -and $module.Contains('new MageBullet(') -eq $false -and
        $module.Contains('new BardBullet(') -eq $false -and $module.Contains('new RogueBullet(') -eq $false) "$($b.branch): driver never constructs a role bullet itself"
    Check ($module.Contains('EnemyDatabase.Instance.Entries') -and $module.Contains('PurpleWizardHasBankKey')) "$($b.branch): bank comes from the live database"
    Check ($module.Contains('branch == "mage_fireball"') -and $module.Contains('PurpleWizardBeforeFire')) "$($b.branch): mage child is attributed through the real Fire call"
    Check ($module.Contains('FAIL_HARNESS')) "$($b.branch): harness failure is a distinct state"
}
# The four branches must not share a verdict: each is selected by its own instance id.
foreach($id in @('purple-wizard-knight','purple-wizard-mage-emitter','purple-wizard-bard-bounce','purple-wizard-rogue-teleport')){
    Check ($module.Contains('"'+$id+'"')) "driver selects an independent instance id: $id"
}
# Offline self-checks for the review's accepted motor fixes. Each assertion slices this file's own
# branch validator out of the driver text, so a matching string in another branch's code cannot satisfy
# it, and each checks both that the corrected form appeared and that the superseded form is gone.
$branch=$branches[0].branch
$validatorNames=@{knight='Knight';mage='Mage';bard='Bard';rogue='Rogue'}
$validatorStart=$module.IndexOf('private void PurpleWizardValidate'+$validatorNames[$branch]+'(')
Check ($validatorStart -ge 0) "$($branch): branch validator is present in the driver"
$validatorStop=$module.IndexOf("`n    private ",$validatorStart+1)
Check ($validatorStop -gt $validatorStart) "$($branch): branch validator ends at a method boundary"
$validatorBody=$module.Substring($validatorStart,$validatorStop-$validatorStart)
# F2: Bullet.DoTick advances the script first and increments Tick afterwards, so Wait(60) releases the
# script on sample 61. Every "after the wait" assertion must sample 61 and every "before the wait"
# assertion 60; the old 59/60 pairing read one tick early.
Check ($validatorBody.Contains('PurpleWizardAt(shot, 61)')) "$($branch): F2 samples 61 after the 60-tick wait"
Check (-not $validatorBody.Contains('PurpleWizardAt(shot, 59)')) "$($branch): F2 no longer samples 59 before the wait"
if($branch -eq 'knight'){
    Check ($validatorBody.Contains('PurpleWizardAt(shot, 60)')) 'knight: F2 still samples 60 before the wait'
    # F9: the per-tick turn bound must only be asserted when a pair was actually compared; with no pair
    # the initialized worstTurn of 0 used to pass the check without observing anything.
    Check ($validatorBody.Contains('int turnPairs = 0;') -and $validatorBody.Contains('turnPairs++')) 'knight: F9 counted the compared turn pairs'
    $turnGate=$validatorBody.IndexOf('turnPairs == 0')
    $turnAssert=$validatorBody.IndexOf('worstTurn <= 3f + .01f')
    Check ($turnGate -ge 0 -and $turnAssert -gt $turnGate) 'knight: F9 the turn bound is gated on at least one compared pair'
}
if($branch -ne 'knight'){
    Check (-not $validatorBody.Contains('PurpleWizardAt(shot, 60)')) "$($branch): F2 no longer samples 60 after the wait"
}
if($branch -eq 'mage'){
    # F6: speed 7 is set one ShotCooldown after the third child, so the sample must be anchored to the
    # third child's own tick instead of to any speed-7 sample anywhere in the flight.
    Check ($validatorBody.Contains('third.tick + 60') -and $validatorBody.Contains('third.tick + 62')) 'mage: F6 speed 7 is anchored to the third child plus 60 ticks'
    Check (-not $validatorBody.Contains('speed 7 after the third child')) 'mage: F6 the unanchored speed 7 assertion is gone'
    # F7: the child tick is read from parent.bullet.Tick, not from a motion sample, so there is no
    # sampling error to absorb and the spacing is exactly ShotCooldown. It lives in
    # PurpleWizardValidateMageChildren, which is asserted in EVERY measurement mode rather than only
    # where the per-tick samples exist, so the slice follows the assertion to its new home.
    $childrenStart=$module.IndexOf('private void PurpleWizardValidateMageChildren(')
    Check ($childrenStart -ge 0) 'mage: F7 the child-emission validator is present in the driver'
    $childrenStop=$module.IndexOf("`n    private ",$childrenStart+1)
    Check ($childrenStop -gt $childrenStart) 'mage: F7 the child-emission validator ends at a method boundary'
    $childrenBody=if($childrenStart -ge 0 -and $childrenStop -gt $childrenStart){$module.Substring($childrenStart,$childrenStop-$childrenStart)}else{''}
    Check ($childrenBody.Contains('balls[i].tick - balls[i - 1].tick == 60')) 'mage: F7 child spacing is asserted as exactly 60'
    Check (-not $childrenBody.Contains('- 60) <= 2')) 'mage: F7 the invented 2-tick child spacing tolerance is gone'
    # The split must not have made the children check optional again: it is called from
    # PurpleWizardValidateTarget outside any measurement-mode gate.
    $callIndex=$module.IndexOf('PurpleWizardValidateMageChildren(shot, tag);')
    Check ($callIndex -ge 0) 'mage: F7 the child-emission validator is actually called'
    $beforeCall=if($callIndex -ge 0){$module.Substring([Math]::Max(0,$callIndex-400),400)}else{''}
    Check (-not $beforeCall.Contains('if (purpleWizardMotion)')) 'mage: F7 the child-emission validator is not gated on the motion mode'
}
$runsOnce=$false
try{& (Join-Path $PSScriptRoot ('test_purple_wizard_'+$branches[0].branch+'_native.ps1')) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}
catch{$runsOnce=$_.Exception.Message -ceq 'Performance requires overlapping original volleys.'}
Check ($runsOnce -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'

$result=@{kind='offline-options-only';checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
