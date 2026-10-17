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
$runsOnce=$false
try{& (Join-Path $PSScriptRoot ('test_purple_wizard_'+$branches[0].branch+'_native.ps1')) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}
catch{$runsOnce=$_.Exception.Message -ceq 'Performance requires overlapping original volleys.'}
Check ($runsOnce -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'

$result=@{kind='offline-options-only';checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
