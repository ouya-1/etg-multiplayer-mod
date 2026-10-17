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
$result=[ordered]@{schema=1;issue=34;kind='offline-options-peer-evidence-and-trajectory-coverage-only';checks=$checks
    gameLaunched=$false;compiled=$false;nativeAcceptance=$false;sameTimeGeometryCompared=$false;issueClosureEligible=$false;status='INCOMPLETE'}
function Check([bool]$Ok,[string]$Name){$checks.Add(@{name=$Name;passed=$Ok});if(-not $Ok){throw "FAIL $Name"};"PASS $Name"}
function Rejected([scriptblock]$Action,[string]$Name){$refused=$false;try{$null=& $Action}catch{$refused=$true};Check $refused $Name}
function New-PeerFixture([int]$GroupCount=1,[string]$Mode='Motion'){
    $roots=@();$ids=@();$sightings=@()
    for($group=0;$group -lt $GroupCount;$group++){
        $children=@()
        for($ordinal=0;$ordinal -lt 21;$ordinal++){
            $id=[uint32](21*$group+$ordinal+1);$ids+=$id
            $key=if($ordinal -eq 19){'bouncingMouth'}else{'bouncingRing'}
            $children+=@{ordinal=$ordinal;bankKey=$key;worldId=$id;visible=$true;prefab=$key;sprite=$key;material='test-material'
                width=0.5;height=0.5;damage=1;hasRigidbody=$true;rigidbodyEnabled=$true;collidesWithPlayer=$true;collidesWithOthers=$true
                spawnedAt=100L+$id;endedAt=1000L+$id;endTick=330;termination='script_vanish';sampledTicks=330;mismatches=0
                full330WaitPositionsObserved=$true;observedCompleteSquishRecoveries=3}
            $sightings+=@{worldId=$id;visible=$true;prefab=$key;sprite=$key;material='test-material';width=0.5;height=0.5
                firstSeenAt=110L+$id;endedAt=1010L+$id}
        }
        $roots+=@{group=$group;children=$children}
    }
    $peer=@{issue=34;instanceId='chancebulon-ring';measurement=$Mode;groups=$GroupCount;requestedCount=21*$GroupCount
        validated=$true;passed=$true;checks=@(@{name='synthetic-native-receipt-for-validator-only';passed=$true})
        arenaRequested=$true;arenaIdentityOk=$true;arenaEntrance=$true;arenaLayoutHash='fixture';arenaIdentity='fixture';arenaRoomIndex=0
        frames=1200;sampleSeconds=20;rowDrops=0;frameDrops=0;clockDomain='same-machine-stopwatch';stopwatchFrequency=1000L
        sameTimeGeometryCompared=$false;issueClosureEligible=$false;rows=$(if($Mode -eq 'Motion'){21*$GroupCount}else{0})
        peakCount=21*$GroupCount;role='A';roots=$roots;emitted=21*$GroupCount;worldIds=$ids;sightings=$sightings}
    $a=$peer|ConvertTo-Json -Depth 12|ConvertFrom-Json
    $b=$peer|ConvertTo-Json -Depth 12|ConvertFrom-Json
    $b.role='B';$b.roots=@();$b.emitted=0
    return [pscustomobject]@{a=$a;b=$b}
}
try{
    $asts=@{}
    foreach($name in @('test_chancebulon_ring_native.ps1','run_real_play_probe.ps1')){
        $tokens=$null;$errors=$null
        $asts[$name]=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
        Check ($errors.Count -eq 0) "$name parses"
    }
    $nativeAst=$asts['test_chancebulon_ring_native.ps1']
    $parameters=@($nativeAst.ParamBlock.Parameters|ForEach-Object {$_.Name.VariablePath.UserPath})
    Check ($parameters.Count -eq 5 -and @('ProductPath','Out','Measurement','Groups','Seconds'|Where-Object {$_ -notin $parameters}).Count -eq 0) 'independent ring public parameters'

    # Execute only the real argument/default preamble, before any path, process or product access.
    $setup=@()
    foreach($statement in $nativeAst.EndBlock.Statements){
        if($statement -is [Management.Automation.Language.AssignmentStatementAst] -and $statement.Left.Extent.Text -ceq '$project'){break}
        $setup+=$statement.Extent.Text
    }
    $selectOptions=[scriptblock]::Create($nativeAst.ParamBlock.Extent.Text+"`n"+($setup -join "`n")+
        "`n[pscustomobject]@{groups=`$Groups;seconds=`$Seconds;measurement=`$Measurement}")
    $motion=& $selectOptions -ProductPath 'not-read.dll' -Out 'not-created'
    $performance=& $selectOptions -ProductPath 'not-read.dll' -Out 'not-created' -Measurement Performance
    Check ($motion.groups -eq 1 -and $motion.seconds -eq 20 -and $motion.measurement -ceq 'Motion') 'Motion defaults to one full group and 20 seconds'
    Check ($performance.groups -eq 16 -and $performance.seconds -eq 20) 'Performance defaults to 16 full groups and 20 seconds'
    Rejected {& $selectOptions -ProductPath 'not-read.dll' -Out 'not-created' -Measurement Performance -Groups 1} 'single-group Performance rejected before side effects'
    Rejected {& $selectOptions -ProductPath 'not-read.dll' -Out 'not-created' -Seconds 14} 'shorter-than-admitted window rejected'
    $record=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'projectile-instances/chancebulon-ring.json') -Raw|ConvertFrom-Json
    Check ($record.issue_id -eq 34 -and $record.native_entry.admitted -and $record.native_entry.instance -ceq 'chancebulon-ring' -and
        $record.native_entry.script -ceq 'tests/test_chancebulon_ring_native.ps1') 'independent ring record admits the actual native wrapper'
    Check ($record.native_entry.groups_motion -eq $motion.groups -and $record.native_entry.groups_performance -eq $performance.groups -and
        $record.native_entry.seconds -eq 20 -and $record.native_entry.issueClosureEligible -eq $false -and
        ($record.closure_requires -join ',') -ceq 'native,performance') 'load defaults and original closure requirements retained'

    $runnerAst=$asts['run_real_play_probe.ps1'];$gates=@();$foundStop=$false
    foreach($statement in $runnerAst.EndBlock.Statements){
        if($statement.Extent.Text -match '^if\s*\(Get-Process -Name EtG'){$foundStop=$true;break}
        $gates+=$statement.Extent.Text
    }
    Check $foundStop 'runner admission extraction ends before process/output/build/launch work'
    $testsLiteral=$PSScriptRoot.Replace("'","''")
    $admit=[scriptblock]::Create($runnerAst.ParamBlock.Extent.Text+"`n`$PSScriptRoot='$testsLiteral'`n"+($gates -join "`n")+"`n`$true")
    Check ([bool](& $admit -ProjectileInstance chancebulon-ring -ProjectileInstanceArena -ProjectileObservation Motion -ProjectileCount 21 -ProjectileSeconds 20)) 'runner admits ring Motion in the real arena gate'
    Check ([bool](& $admit -ProjectileInstance chancebulon-ring -ProjectileInstanceArena -ProjectileObservation Performance -ProjectileCount 336 -ProjectileSeconds 20)) 'runner admits ring Performance in the real arena gate'
    Check ([bool](& $admit -ProjectileInstance chancebulon-mouth -ProjectileInstanceArena -ProjectileObservation Motion -ProjectileCount 21)) 'existing mouth admission remains available'
    Rejected {& $admit -ProjectileInstance chancebulon-ring -ProjectileInstanceArena -ProjectileCase enemy-ring} 'ring cannot mix with a different projectile case'
    $forward=$runnerAst.FindAll({param($node) $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Extent.Text -match '^\s*if\s*\(\$ProjectileInstance -cin' -and $node.Extent.Text.Contains("'chancebulon-ring'") -and
        $node.Extent.Text.Contains("'-etgm-projectile-count'")},$true)
    Check ($forward.Count -eq 1) 'ring forwards the selected count and observation mode'

    foreach($name in @('Get-ChancebulonRingPeerEvidence','Get-ChancebulonRingTrajectoryCoverage')){
        $function=$nativeAst.Find({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name},$true)
        Check ($null -ne $function) "actual $name validator exists"
        . ([scriptblock]::Create($function.Extent.Text))
    }
    $pair=New-PeerFixture
    $evidence=Get-ChancebulonRingPeerEvidence $pair.a $pair.b 1 Motion 20
    Check ($evidence.peerIdMatch -and $evidence.ringPeerEvidence.Count -eq 20 -and $evidence.phaseCoverage.full330WaitPositionsObserved -eq 20 -and
        $evidence.sameTimeGeometryCompared -eq $false -and $evidence.issueClosureEligible -eq $false) '20 independent ring IDs remain evidence, not geometry or issue acceptance'
    $pair.a.roots[0].children[0].sampledTicks=55
    $pair.a.roots[0].children[0].full330WaitPositionsObserved=$false
    $pair.a.roots[0].children[0].observedCompleteSquishRecoveries=0
    $short=Get-ChancebulonRingPeerEvidence $pair.a $pair.b 1 Motion 20
    Check ($short.phaseCoverage.full330WaitPositionsObserved -eq 19 -and $short.phaseCoverage.threeSquishRecoveriesObserved -eq 19 -and
        $short.issueClosureEligible -eq $false) 'real early termination preserves partial phase coverage without inventing later phases'
    $pair=New-PeerFixture 16 Performance
    $pressure=Get-ChancebulonRingPeerEvidence $pair.a $pair.b 16 Performance 20
    Check ($pressure.ringPeerEvidence.Count -eq 320 -and $pair.a.requestedCount -eq 336) '16 full pressure groups keep all ring and mouth children'
    $mutations=@(
        @{name='missing ring rejected';change={$pair.a.roots[0].children=@($pair.a.roots[0].children|Where-Object ordinal -ne 0)}}
        @{name='missing sibling mouth rejected';change={$pair.a.roots[0].children=@($pair.a.roots[0].children|Where-Object bankKey -cne 'bouncingMouth')}}
        @{name='duplicate source ID rejected';change={$pair.a.roots[0].children[1].worldId=$pair.a.roots[0].children[0].worldId}}
        @{name='missing client ID rejected';change={$pair.b.worldIds=@($pair.b.worldIds|Where-Object {$_ -ne 1})}}
        @{name='invisible client ring rejected';change={$pair.b.sightings[0].visible=$false}}
        @{name='zero-size source ring rejected';change={$pair.a.roots[0].children[0].width=0}}
        @{name='disabled source collision rejected';change={$pair.a.roots[0].children[0].collidesWithPlayer=$false}}
        @{name='missing native end rejected';change={$pair.a.roots[0].children[0].endedAt=0}}
        @{name='source path mismatch rejected';change={$pair.a.roots[0].children[0].mismatches=1}}
        @{name='mouth result cannot satisfy ring';change={$pair.b.issue=35;$pair.b.instanceId='chancebulon-mouth'}}
        @{name='short sample window rejected';change={$pair.b.sampleSeconds=0.01}}
        @{name='ID-only evidence cannot claim geometry';change={$pair.a.sameTimeGeometryCompared=$true}}
    )
    foreach($mutation in $mutations){
        $pair=New-PeerFixture
        & $mutation.change
        Rejected {Get-ChancebulonRingPeerEvidence $pair.a $pair.b 1 Motion 20} $mutation.name
    }
    $pair=New-PeerFixture 16 Performance
    $pair.b.rows=1
    Rejected {Get-ChancebulonRingPeerEvidence $pair.a $pair.b 16 Performance 20} 'detailed trajectories cannot masquerade as Performance'

    $pair=New-PeerFixture
    $ringIds=@($pair.a.roots[0].children|Where-Object bankKey -ceq 'bouncingRing'|ForEach-Object {[uint32]$_.worldId})
    $rows=@(foreach($id in $ringIds){[pscustomobject]@{stopwatchTick=1000L;frame=1;worldId=$id;logicalTick=1;group=0;ordinal=$id-1;x=1;y=2;scriptX=1;scriptY=2;error=0}})
    $complete=Join-Path $Out 'synthetic-ring-rows.tsv'
    $missing=Join-Path $Out 'synthetic-missing-ring-row.tsv'
    $rows|Export-Csv -LiteralPath $complete -Delimiter "`t" -NoTypeInformation -Encoding utf8NoBOM
    $rows|Select-Object -Skip 1|Export-Csv -LiteralPath $missing -Delimiter "`t" -NoTypeInformation -Encoding utf8NoBOM
    $coverage=Get-ChancebulonRingTrajectoryCoverage $complete $ringIds
    Check ($coverage.rows -eq 20 -and $coverage.sameTimeGeometryCompared -eq $false) 'per-ID machine-clock rows prove coverage only'
    Rejected {Get-ChancebulonRingTrajectoryCoverage $missing $ringIds} 'trajectory coverage rejects a missing ring ID'
    $result.status='PASS_OFFLINE_ONLY'
}catch{
    $result.status='FAIL_OFFLINE';$result.error=$_.Exception.ToString();throw
}finally{
    $result.inputs=@(foreach($name in @('test_chancebulon_ring_native.ps1','test_chancebulon_ring_options.ps1','RealPlayChancebulonInstance.cs',
        'RealPlayProbe.cs','RealPlayProjectileInstanceArena.cs','run_real_play_probe.ps1','projectile-instances/chancebulon-ring.json')){
        @{path=$name;sha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name)).Hash}
    })
    $keptBytes=[long]((Get-ChildItem -LiteralPath $Out -File|Measure-Object Length -Sum).Sum)
    $result.cleanup=@{disposableBeforeBytes=0;disposableAfterBytes=0;deletedBytes=0;retainedInputBytes=$keptBytes
        retainedPurpose='Small synthetic TSV inputs for replay plus source identities/check results; no game, compiler or generated binaries.'}
    $result|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
$result|ConvertTo-Json -Depth 10
