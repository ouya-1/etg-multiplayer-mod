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
    # sampling error to absorb and the spacing is exactly ShotCooldown.
    Check ($validatorBody.Contains('balls[i].tick - balls[i - 1].tick == 60')) 'mage: F7 child spacing is asserted as exactly 60'
    Check (-not $validatorBody.Contains('- 60) <= 2')) 'mage: F7 the invented 2-tick child spacing tolerance is gone'
}
if($branch -eq 'rogue'){
    # #56 F1: an uncovered required condition is not a pass. The flat verdict and the group row must
    # both refuse it, not only the unobserved list.
    $allStart=$module.IndexOf('private bool PurpleWizardAllChecks()')
    $allStop=$module.IndexOf("`n    private ",$allStart+1)
    Check ($allStart -ge 0 -and $allStop -gt $allStart) 'rogue: the shared verdict method is present'
    $allBody=$module.Substring($allStart,$allStop-$allStart)
    Check ($allBody.Contains('if (purpleWizardUncovered) return false;')) 'rogue: an uncovered required condition makes the verdict false'
    Check ($module.Contains('purpleWizardUncoveredGroups.Add(purpleWizardGroup + ": " + name);')) 'rogue: an uncovered condition is tied to its conclusion group'
    Check ($module.Contains('foreach (string item in purpleWizardUncoveredGroups)')) 'rogue: the conclusion group refuses its uncovered checks'
    # #56 F2: the rogue criteria are this ticket's native condition, so Performance must run them with
    # the same per-tick evidence instead of skipping them behind the Motion early return.
    Check (-not $module.Contains('if (purpleWizardMotion) PurpleWizardValidateRogue')) 'rogue: the teleport criteria are no longer Motion-only'
    Check ($module.Contains('            PurpleWizardValidateRogue(shot, tag);')) 'rogue: both measurements call the teleport validator'
    Check ($module.Contains('if (!p.purpleWizardMotion && shot.branch != "rogue") return;')) 'rogue: the rogue per-tick row is sampled in Performance too'
    # #56 F3: overlapping, staggered volleys instead of eight sequential ones.
    Check ($module.Contains('private const float PurpleWizardStaggerSeconds = .5f;')) 'rogue: the stress stagger is a named constant'
    Check ($module.Contains('nextLaunch = Time.realtimeSinceStartup + PurpleWizardStaggerSeconds;')) 'rogue: a fresh volley is launched on the stagger without waiting for the previous one'
    Check ($module.Contains('PurpleWizardLaunchRound') -and $module.Contains('PurpleWizardFinalizeRound')) 'rogue: non-blocking launch and one-time finalisation are present'
    Check ($module.Contains('stressPeakLiveRogueShots') -and $module.Contains('stressTeleportSpreadSeconds')) 'rogue: overlap and teleport stagger are published as evidence'
    $wrapperText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'test_purple_wizard_rogue_native.ps1'))
    Check ($wrapperText.Contains('reached no verdict for a required condition')) 'rogue: the native wrapper refuses an uncovered item'
    Check ($wrapperText.Contains('The rogue volleys never overlapped')) 'rogue: the native wrapper refuses a non-overlapping stress run'
    # #56 票面第 1 条点名的三项（隐藏窗口 / VFX / 剩余寿命）必须是真判据，而不是只写进 uncovered 的说明。
    # 这里切驱动器自己的方法体，核对每一项都由真观测支撑，并核对判据的边界形状。
    Check ($validatorBody.Contains('PurpleWizardValidateTeleportWindow(shot, tag);')) 'rogue: the hidden-window validator runs on a real teleport'
    Check ($validatorBody.Contains('PurpleWizardValidateTeleportVfx(shot, tag);')) 'rogue: the teleport VFX validator runs on a real teleport'
    Check ($validatorBody.Contains('PurpleWizardValidateTeleportLifetime(shot, tag);')) 'rogue: the remaining-lifetime validator runs on a real teleport'
    Check (-not $validatorBody.Contains('if (purpleWizardMotion) PurpleWizardValidateTeleport')) 'rogue: the three teleport items are not Motion-only'
    Check ($module.Contains('private static void PurpleWizardObserveHiddenFrame(')) 'rogue: the hidden state has a per-frame observer'
    Check ($module.Contains('if (shot.branch == "rogue") PurpleWizardObserveHiddenFrame(shot);')) 'rogue: the per-frame observer is dispatched every frame'
    Check ($module.Contains('typeof(VFXPool), "SpawnAtPosition"')) 'rogue: the teleportVfx spawn is observed on VFXPool itself'
    Check ($module.Contains('typeof(SpawnManager), "SpawnVFX"')) 'rogue: the created effect objects are observed where they are created'
    Check ($module.Contains('object.ReferenceEquals(__instance, shot.teleport.teleportVfx)')) 'rogue: the VFX is attributed by the live pool instance, not by a name'
    $windowStart=$module.IndexOf('private void PurpleWizardValidateTeleportWindow(')
    $windowStop=$module.IndexOf("`n    private ",$windowStart+1)
    Check ($windowStart -ge 0 -and $windowStop -gt $windowStart) 'rogue: the hidden-window validator is present'
    $windowBody=$module.Substring($windowStart,$windowStop-$windowStart)
    Check ($windowBody.Contains('window.rendererOff && window.projectileOff && window.rigidbodyOff')) 'rogue: the window is judged on the switches the original clears'
    Check ($windowBody.Contains('window.seconds >= pause - slack && window.seconds <= pause + slack')) 'rogue: the window length is compared with the live teleportPauseTime'
    Check ($windowBody.Contains('PurpleWizardCheck(window.frames >= 1 && window.seconds > 0f')) 'rogue: a zero-length window fails'
    Check ($windowBody.Contains('shot.hiddenWindows.Count == teleports')) 'rogue: one measured window per real teleport'
    $vfxStart=$module.IndexOf('private void PurpleWizardValidateTeleportVfx(')
    $vfxStop=$module.IndexOf("`n    private ",$vfxStart+1)
    Check ($vfxStart -ge 0 -and $vfxStop -gt $vfxStart) 'rogue: the VFX validator is present'
    $vfxBody=$module.Substring($vfxStart,$vfxStop-$vfxStart)
    Check ($vfxBody.Contains('shot.vfxSpawns.Count == expected')) 'rogue: the spawn count is one before and one after each teleport'
    Check ($vfxBody.Contains('pre.created >= 1 && post.created >= 1')) 'rogue: a teleport VFX call that creates nothing fails'
    Check ($vfxBody.Contains('the first teleport VFX was spawned where the bullet was about to leave')) 'rogue: the pre-jump VFX is checked against the pre-jump position'
    Check ($vfxBody.Contains('the second teleport VFX was spawned where the bullet arrived')) 'rogue: the post-jump VFX is checked against the post-jump position'
    $lifeStart=$module.IndexOf('private void PurpleWizardValidateTeleportLifetime(')
    $lifeStop=$module.IndexOf("`n    private ",$lifeStart+1)
    Check ($lifeStart -ge 0 -and $lifeStop -gt $lifeStart) 'rogue: the remaining-lifetime validator is present'
    $lifeBody=$module.Substring($lifeStart,$lifeStop-$lifeStart)
    Check ($lifeBody.Contains('shot.lifetimeRemainingAfter <= PurpleWizardRogueClampTicks + 2')) 'rogue: a lifetime reset is refused by the clamp bound'
    Check ($lifeBody.Contains('shot.lifetimeRemainingBefore <= budgetBefore + 2')) 'rogue: the flight may not outlive the budget it had before the jump'
    Check ($module.Contains('PurpleWizardDescribeVfxPool(teleport.teleportVfx, out vfxHasEffects)')) 'rogue: the prefab own VFX pool is read at spawn'
    Check ($wrapperText.Contains('teleportVfx spawn count is not one before and one after')) 'rogue: the native wrapper re-checks the VFX pair'
    Check ($wrapperText.Contains('hidden window length does not match the prefab teleportPauseTime')) 'rogue: the native wrapper re-checks the window length'
    Check ($wrapperText.Contains('remaining lifetime after the teleport exceeds the original clamp bound')) 'rogue: the native wrapper re-checks the remaining lifetime'
    # 纯算术负控：按驱动器里同一形状重算三条判据的阈值，证明零长度窗口、忽略 pause 的窗口、少一次 VFX、
    # 以及被重置到 ~300 tick 的寿命都会判假。这里不运行游戏，也不替代原生证据。
    $hiddenOk={param([double]$seconds,[double]$pause,[int]$frames) $slack=[Math]::Max(3.0/60.0,0.05); return ($frames -ge 1 -and $seconds -gt 0 -and $seconds -ge $pause-$slack -and $seconds -le $pause+$slack)}
    Check (-not (& $hiddenOk 0.0 0.2 0)) 'negative control: a zero-length hidden window is refused'
    Check (-not (& $hiddenOk 0.0166 0.2 1)) 'negative control: a window that ignores teleportPauseTime is refused'
    Check (& $hiddenOk 0.2 0.2 12) 'positive control: a window that matches teleportPauseTime passes'
    $vfxCountOk={param([int]$observed,[int]$teleports) return ($observed -eq (2*$teleports))}
    Check (-not (& $vfxCountOk 3 1)) 'negative control: one spawn for one teleport is refused'
    Check (& $vfxCountOk 2 1) 'positive control: one before and one after is accepted'
    $clampOk={param([int]$endTick,[int]$tickAfter,[int]$clamp) return (($endTick-$tickAfter) -le ($clamp+2))}
    Check (-not (& $clampOk 433 134 80)) 'negative control: a lifetime reset to ~300 ticks is refused'
    Check (& $clampOk 213 134 80) 'positive control: the clamped 79-tick remainder passes'
}
$runsOnce=$false
try{& (Join-Path $PSScriptRoot ('test_purple_wizard_'+$branches[0].branch+'_native.ps1')) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}
catch{$runsOnce=$_.Exception.Message -ceq 'Performance requires overlapping original volleys.'}
Check ($runsOnce -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'

$result=@{kind='offline-options-only';checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
