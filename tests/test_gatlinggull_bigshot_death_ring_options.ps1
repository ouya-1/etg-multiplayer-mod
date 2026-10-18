#requires -Version 7.0
# #57 offline: only the wrapper's own rules, the record identity and the wiring of every registration
# point. No game, no native acceptance.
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

$instance='gatlinggull-bigshot-death-ring'
$wrapper='test_gatlinggull_bigshot_death_ring_native.ps1'
$options='test_gatlinggull_bigshot_death_ring_options.ps1'
$driver='RealPlayGatlingGullBigShotInstance.cs'
foreach($name in @($wrapper,'run_real_play_probe.ps1')){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
    Check ($errors.Count -eq 0) "$name parses"
    if($name -eq $wrapper){
        $parameters=@($ast.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
        Check (@('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'fixed public command parameters'
    }
}
$tokens=$null;$errors=$null
$null=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $options),[ref]$tokens,[ref]$errors)
Check ($errors.Count -eq 0) "$options parses"

# The record is the entry's identity: the ticket's own test id, entry id and issue, and an honest status.
$record=Get-Content -LiteralPath (Join-Path $PSScriptRoot "projectile-instances/$instance.json") -Raw|ConvertFrom-Json
Check ($record.schema -eq 1 -and $record.issue_id -eq 57) 'record carries the ticket issue'
Check ($record.test_id -ceq $instance -and $record.projectile_id -ceq 'PRJ-BOSS-GATLINGGULL-BIGSHOT') 'the ticket test id and entry id are the record identity'
Check ($record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance -and
    $record.native_entry.mode_parameter -ceq "-etgm-projectile-instance $instance") 'independent instance admission identity'
Check ($record.native_entry.runner -ceq 'tests/run_real_play_probe.ps1' -and
    $record.native_entry.wrapper -ceq "tests/$wrapper") 'record names the runner and this wrapper'
Check ($record.native_entry.source -ceq "tests/$driver") 'record names the driver'
Check ($record.native_entry.source_line -ceq 'decompiled/GatlingGullBigShot1.cs:31') 'record names the original source line'
Check ($record.source_sha256 -ceq '1AA727FE121BF9C641A2C63CC6C89AE9F540859345415DE708382CF68927F63B') 'record carries the original source hash verbatim'
Check ($record.native_status -ceq 'wired_not_run' -and $record.native_entry.status -ceq 'wired_not_run') 'honest wired-not-run status'
Check ($record.performance_status -ceq 'not_run' -and $record.close_eligible -eq $false) 'performance not run and not close eligible'
Check (@($record.closure_requires) -contains 'native' -and @($record.closure_requires) -contains 'performance') 'closure requires both axes'
Check (@($record.native_entry.measurements) -contains 'Motion' -and @($record.native_entry.measurements) -contains 'Performance') 'both measurements are published by the entry'

# The decompiled source must really be the one this record and driver were written against. The worktree
# lives inside the game install, so the tree is located by walking up until decompiled/ is found; a tree
# that cannot be located is reported as a failed check rather than silently skipped.
$decompiled=$null
$walk=[IO.DirectoryInfo]::new($project)
while($null -ne $walk -and $null -eq $decompiled){
    $candidate=Join-Path $walk.FullName 'decompiled/GatlingGullBigShot1.cs'
    if(Test-Path -LiteralPath $candidate -PathType Leaf){$decompiled=$candidate}
    $walk=$walk.Parent
}
Check ($null -ne $decompiled) 'the original decompiled source is available for the hash check'
Check ((Get-FileHash -LiteralPath $decompiled).Hash -ceq $record.source_sha256) 'the decompiled source on disk matches the recorded hash'

# The runner must admit the new instance id through every one of its own gates and freeze its source.
$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check ($runner.Contains("'$instance'")) 'the runner admits the instance id'
Check (@([regex]::Matches($runner,[regex]::Escape("'$instance'"))).Count -ge 3) 'the instance id is in every gate list, not only one'
Check ($runner.Contains($driver)) 'the runner freezes the driver source in the probe compile'
Check (@([regex]::Matches($runner,[regex]::Escape($driver))).Count -ge 2) 'the driver is in both the copy list and the csc source list'

# The arena must admit exactly this id as a named instance on the default layout.
$arena=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs') -Raw
Check ($arena.Contains('public const string GatlingGullBigShotInstanceId = "gatlinggull-bigshot-death-ring";')) 'the fixture arena declares the instance id'
Check ([regex]::IsMatch($arena,'new Admission\(GatlingGullBigShotInstanceId,\s*Default\)')) 'the fixture arena admits the id on the default layout'

# The probe must install the observer, observe per frame and dispatch the entry.
$probe=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProbe.cs') -Raw
Check ($probe.Contains('InstallGatlingGullDiagnostics(observation);')) 'the probe installs the gatling gull observer'
Check ($probe.Contains('if (GatlingGullMode) ObserveGatlingGullFrame();')) 'the probe observes the gatling gull entry per frame'
Check ($probe.Contains('else if (GatlingGullMode) yield return GatlingGullChecks();')) 'the probe dispatches the gatling gull entry'

# The driver must never construct a bullet or call Fire, and must discover its bank from the live database.
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $driver))
Check ($module.Contains('EnemyDatabase.Instance.Entries') -and $module.Contains('GatlingGullHasBankKey')) 'bank comes from the live database'
Check (-not $module.Contains('new GatlingGullBigShot1.BigBullet(') -and -not $module.Contains('.Fire(new Direction')) 'the driver never constructs a bullet or calls Fire itself'
Check ($module.Contains('AssemblyQualifiedName')) 'the root selector is the original script type'
Check ($module.Contains('FAIL_HARNESS')) 'harness failure is a distinct state'
Check (-not $module.Contains('"1aa727fe121bf9c641a2c63cc6c89ae9f540859345415de708382cf68927f63b"')) 'the driver does not bind the source hash as executable identity'
# The ticket's own constants are the original's own, and the random phase is measured rather than asserted.
foreach($literal in @('GatlingGullRingLength = 32','GatlingGullRingStep = 11.25f','GatlingGullParentSpeed = 10f','GatlingGullChildSpeed = 10f')){
    Check ($module.Contains($literal)) "the original's own constant is present: $literal"
}
Check ($module.Contains('run.ringPhase = first.direction;') -and
    $module.Contains('if (child.ringOrdinal == 0) GatlingGullReadRingPhase(')) 'the ring phase is measured off the ring itself, when the ring first exists'
Check (-not [regex]::IsMatch($module,'ringPhase\s*==\s*[0-9]')) 'the measured phase is never compared against a literal'
Check ($module.Contains('GatlingGullHitIsTicketRequirement')) 'the hit requirement is stated once as not belonging to this ticket'
# The suppression negative case must be a paired control on the original's own override, and it must
# publish how each half was produced.
Check ($module.Contains('GatlingGullBigBulletDestruction.Invoke(')) 'the negative case runs the original''s own override'
Check ($module.Contains('preventSpawningProjectiles true') -and $module.Contains('preventSpawningProjectiles false')) 'the control publishes both halves of the flag'
Check ($module.Contains('GetNestedType("BigBullet", BindingFlags.NonPublic)')) 'the private parent class is resolved by reflection, not by a copied type'
# The per-tick block is the Motion axis' own (#64's fix).
Check ($module.Contains('if (!gatlingGullMotion) return rows;')) 'per-tick rows are gated on the Motion axis'
Check ($module.Contains('"motionRowsPublished", gatlingGullMotion,')) 'every bullet states whether its per-tick rows were published'
# The cross-peer id join is made against the authority's COMPLETE enemy-id set: the sweep is opened with
# the session (not with the measured window), sampled per frame, and published with its own coverage
# counters. The ticket's own ids stay a separate record, so the ring join is never widened or weakened.
Check ($module.Contains('if (gatlingGullHostSweep) SweepGatlingGullHostIds();')) 'the complete enemy-id set is swept per frame'
Check ($module.Contains('gatlingGullHostSweep = role == "A";')) 'the sweep opens with the session on the authority'
Check ($module.Contains('"hostCreatedIds", GatlingGullIdRows(gatlingGullHostCreatedIds),')) 'the complete enemy-id set is published with the ticket ids'
Check ($module.Contains('if (!gatlingGullHostCreatedIds.Contains(id)) gatlingGullHostCreatedIds.Add(id);')) 'the complete set is closed over this ticket''s own recorded ids'
$wrapperText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $wrapper))
Check ($wrapperText.Contains('$foreign=@($receipt.clientIds|Where-Object {$_ -notin $receipt.hostCreatedIds})')) 'the client ids are judged against the authority complete enemy-id set'
Check (-not $wrapperText.Contains('$foreign=@($receipt.clientIds|Where-Object {$_ -notin $receipt.hostIds})')) 'the client ids are not judged against the ticket-only id set'
Check ($wrapperText.Contains('$receipt.missingHostIds=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})')) 'the ticket ids the client never received are published as evidence'
Check ($wrapperText.Contains('if($match.Count -lt 1){throw ''No client projectile id matched an authority id.''}')) 'at least one ticket id must still match on the client'

# Every observation the wrapper asserts must have a counter the driver really publishes.
foreach($field in @('bankScanned','bankMatches','actorEntry','bigBulletKey','childBankKey','windowFrames',
    'windowBulletFrames','windowCoveredVolley','ringPhaseRounds','ringPhasesInOriginalRange','ringPhaseDistinct',
    'controlPerformed','controlRefused','controlEngineFireCalls','controlEngineChildren','controlFlagTrueFireCalls',
    'controlFlagTrueChildren','sawEngineRing','hostIds','hostParentIds','hostChildIds','remoteIdLimit',
    'hostCreatedIds','hostCreatedCount','hostCreatedSweeps',
    'remoteReceived','remoteProjectiles','unobserved','uncovered','checks','conclusions')){
    Check ($module.Contains('"' + $field + '"')) "the driver publishes $field"
}

# The wrapper must refuse before touching the product or creating output when the product is not retained.
$refused=$false
try{& (Join-Path $PSScriptRoot $wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1}
catch{$refused=$_.Exception.Message -ceq 'Performance requires overlapping original roots.'}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) 'single-group Performance refused before output or product access'
$refused=$false
try{& (Join-Path $PSScriptRoot $wrapper) -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist-2') -Seconds 15}
catch{$refused=$true}
Check ($refused -and -not(Test-Path -LiteralPath (Join-Path $Out 'must-not-exist-2'))) 'the wrapper refuses before creating output when the product is not a retained product'

$result=@{kind='offline-options-only';instance=$instance;checks=$checks;gameLaunched=$false;nativeAcceptance=$false}
$result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8
$result|ConvertTo-Json -Depth 8
