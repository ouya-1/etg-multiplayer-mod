param([switch]$Mutations, [switch]$BossRushOnly)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project=Split-Path -Parent $PSScriptRoot
$legacyGoal=Join-Path $PSScriptRoot 'fixtures/legacy-goal-20261008'
$out=Join-Path $project ('build/fullrun-coverage-test-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs=Join-Path $out 'inputs'
$null=New-Item -ItemType Directory -Path $inputs
foreach ($file in @('analyze_fullrun_coverage.ps1','GoalAudit.ps1','goal-audit.json','test_fullrun_coverage.ps1','run_real_play_probe.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $inputs
}
foreach ($name in @('GOAL.md','GOAL_HISTORY_2026-10-06_before_priority_cleanup.md')) {
    Copy-Item -LiteralPath (Join-Path $legacyGoal $name) -Destination $inputs
}
$hashes=@(Get-ChildItem -LiteralPath $inputs -File | ForEach-Object {
    [pscustomobject]@{path=$_.Name; bytes=$_.Length; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
})
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8
$analyzer=[IO.File]::ReadAllText((Join-Path $inputs 'analyze_fullrun_coverage.ps1'))
$goal=[IO.File]::ReadAllText((Join-Path $inputs 'GOAL.md'))
$checks=0; $mutationCount=0
function Assert([bool]$Ok,[string]$Message) {
    if (-not $Ok) { throw "FAIL: $Message" }
    $script:checks++
}
function WriteText([string]$Root,[string]$Name,[string]$Text) {
    $p=Join-Path $Root $Name
    $null=[IO.Directory]::CreateDirectory((Split-Path -Parent $p))
    [IO.File]::WriteAllText($p,$Text,[Text.UTF8Encoding]::new($false))
}
function WriteJson([string]$Root,[string]$Name,$Value) { WriteText $Root $Name ($Value | ConvertTo-Json -Depth 12) }
function ReadJson([string]$Root,[string]$Name) { Get-Content -LiteralPath (Join-Path $Root $Name) -Raw | ConvertFrom-Json -AsHashtable }
function Freeze([string]$Root) {
    $h=[ordered]@{}
    Get-ChildItem -LiteralPath (Join-Path $Root 'inputs') -File | ForEach-Object { $h[$_.Name]=(Get-FileHash -LiteralPath $_.FullName).Hash }
    WriteJson $Root 'source-hashes.json' $h
}
function Fixture([string]$Name,[string]$Route='Abbey',[string[]]$Roles=@('A','B')) {
    $r=Join-Path $out $Name
    foreach ($f in @('GOAL.md','GOAL_HISTORY_2026-10-06_before_priority_cleanup.md','analyze_fullrun_coverage.ps1','GoalAudit.ps1','goal-audit.json','run_real_play_probe.ps1')) {
        WriteText $r "inputs/$f" ([IO.File]::ReadAllText((Join-Path $inputs $f)))
    }
    foreach ($f in @('RealPlayFullRun.cs','RealPlayCombat.cs','RealPlayProbe.cs')) { WriteText $r "inputs/$f" '// Synthetic analyzer fixture, not a compiled or executed game.' }
    if ($Route -eq 'BossRush') { WriteText $r 'inputs/RealPlayBossRush.cs' '// Synthetic Boss Rush analyzer fixture.' }
    WriteText $r 'inputs/EtgMultiplayerMod.dll' 'synthetic-product'
    WriteText $r 'RealPlayProbe.dll' 'synthetic-probe'
    $product=(Get-FileHash -LiteralPath (Join-Path $r 'inputs/EtgMultiplayerMod.dll')).Hash
    $audit=ReadJson $r 'inputs/goal-audit.json'
    $audit.reviewedProductHash=$product
    WriteJson $r 'inputs/goal-audit.json' $audit
    $probe=(Get-FileHash -LiteralPath (Join-Path $r 'RealPlayProbe.dll')).Hash
    $scenes=if($Route -eq 'Abbey'){@('tt_castle','tt_sewer','tt5','tt_cathedral','tt_mines','tt_catacombs','tt_forge')}else{@('tt_castle','tt5','tt_mines','tt_catacombs','tt_forge')}
    $chapters=if($Route -eq 'Abbey'){@(1,1,2,2,3,4,5)}else{@(1,2,3,4,5)}
    $dep=if($Route -eq 'Abbey'){@('sewer','elevator','abbey','elevator','elevator','elevator','ending')}else{@('elevator','elevator','elevator','elevator','ending')}
    if ($Route -eq 'BossRush') { $dep[4]='bossrush-victory' }
    WriteJson $r 'result.json' @{status='PASS';roles=$Roles;fullRun=$true;fullRunRoute=$Route;launched=$Roles.Count;goalAuditRequired=$true;
        expectedWorldCount=$scenes.Count;floorCount=5;productHash=$product;fixtureHash=$probe}
    foreach($role in $Roles) {
        $arguments=@('-etgm-tag',$role,'-etgm-real-route',$Route,'-etgm-real-full-run','true')
        if ($Route -ne 'BossRush') { $arguments+=@('-etgm-real-water-fixture','true') }
        WriteJson $r "$role/launch.json" @{pid=100+[Array]::IndexOf($Roles,$role);start='2026-10-05T00:00:00Z';
            productHash=$product;fixtureHash=$probe;arguments=$arguments}
        WriteText $r "$role/BepInEx/plugins/EtgMultiplayerMod.dll" 'synthetic-product'
        WriteText $r "$role/BepInEx/plugins/RealPlayProbe.dll" 'synthetic-probe'
        WriteText $r "$role/done.txt" 'PASS real play'
        WriteJson $r "$role/combat-result.json" @{passed=$true;fullRun=$true;route=$Route;floors=$scenes.Count;bossRooms=$scenes.Count;
            nativeTransitions=$scenes.Count-1;godMode=$false;fixtureWarps=0;directFloorLoads=0}
        $stage=@("role`tworld`tchapter`tscene`tdeparture`tstatus")
        $exit=@("role`tfloor`tsource`tsourceBase`ttarget`ttargetBase`tstatus`tstartBody`tendBody`tdetail")
        $ped=@("role`tworld`tnet`titem`tvariant`towner`tstatus`tdetail")
        $owner='00000000-0000-0000-0000-{0:d12}' -f (1+[Array]::IndexOf($Roles,$role))
        for($w=0;$w -lt $scenes.Count;$w++) {
            $world=$w+1
            $stage+="$role`t$world`t$($chapters[$w])`t$($scenes[$w])`t$($dep[$w])`tPASS"
            $boss=if($scenes[$w] -eq 'tt_cathedral'){'OldBulletKing_Room_01'}else{'OtherBoss'}
            $exit+="$role`t$world`t$boss`t1,1`tNextRoom`t10,10`tPASS`t1,1`t10,10`tobserved"
            $ped+="$role`t$world`t1`t132`t1`t$owner`tPASS`tobserved"
        }
        WriteText $r "$role/route-stages.tsv" ($stage -join "`n")
        WriteText $r "$role/boss-egress.tsv" ($exit -join "`n")
        WriteText $r "$role/pedestal-route.tsv" ($ped -join "`n")
        if ($Route -eq 'BossRush') {
            $combat=ReadJson $r "$role/combat-result.json"
            $combat.bossRooms=13; $combat.nativeVictory=$role -ceq 'A'
            $combat.bossRushCoveragePassed=$true; $combat.bossRushSettlementVictory=$true
            WriteJson $r "$role/combat-result.json" $combat
            $bosses=@("role`tworld`troom`troomBase`tterminal`tstatus")
            $exit=@($exit[0])
            foreach ($world in 1..5) {
                $count=if($world -eq 5){1}else{3}
                foreach ($boss in 1..$count) {
                    $terminal=$world -eq 5
                    $bosses+="$role`t$world`tBoss$world-$boss`t$boss,1`t$terminal`tPASS"
                    if (-not $terminal) { $exit+="$role`t$world`tBoss$world-$boss`t$boss,1`tNextRoom`t10,10`tPASS`t1,1`t10,10`tsynthetic" }
                }
            }
            WriteText $r "$role/bossrush-bosses.tsv" ($bosses -join "`n")
            WriteText $r "$role/boss-egress.tsv" ($exit -join "`n")
            WriteText $r "$role/bossrush-entry.txt" 'PASS native selection, host payment, party boarding; no direct loader or departure calls'
            WriteText $r "$role/bossrush-payment.txt" 'NATIVE'
            continue
        }
        $fire=@("role`tcase`tstatus`tdetail")
        foreach($case in @('barrel-motion','fire-extinguished','switch','secret-passage')) { $fire+="$role`t$case`tPASS`tobserved" }
        WriteText $r "$role/fireplace-route.tsv" ($fire -join "`n")
        $rescue=@("role`tcase`tworld`tscene`ttarget`trescuer`tdeath`tprogress`tdownBosses`tclearBeforeRescue`tcommitted`trecovered`tbossHit`tstatus`tdetail")
        foreach($case in @('f1-host-postboss','f2-host-incombat','f2-client-incombat','f3-client-postboss')) {
            $scene=if($case -eq 'f1-host-postboss'){'tt_castle'}elseif($case -eq 'f3-client-postboss'){'tt_mines'}else{'tt5'}
            $target=if($case -in @('f1-host-postboss','f2-host-incombat')){0}else{1}
            $world=1+[Array]::IndexOf($scenes,$scene); $rescuer=1-$target; $post=$case.EndsWith('postboss')
            $rescue+="$role`t$case`t$world`t$scene`t$target`t$rescuer`t1`t0.5`t1`t$post`tTrue`tTrue`tTrue`tPASS`tsynthetic"
        }
        WriteText $r "$role/coop-rescue.tsv" ($rescue -join "`n")
        WriteText $r "$role/coop-sharing.tsv" ("role`tcase`tworld`tnet`titem`tsender`trecipient`tshared`tclaimed`tretired`tsenderUnchanged`tstatus`tdetail`n"+
            "$role`tf1-host-to-client`t1`t1`t132`t0`t1`tTrue`tTrue`tTrue`tTrue`tPASS`tsynthetic`n"+
            "$role`tf1-client-to-host`t1`t2`t132`t1`t0`tTrue`tTrue`tTrue`tTrue`tPASS`tsynthetic")
        WriteText $r "$role/water-fixture.tsv" ("role`tworld`tactor`tid`tbaseline`tmoved`tanimated`twater`ttargetOut`tcontrolBurning`tcontrolWet`tdistance`tstatus`tdetail`n"+
            "$role`t1`tA`t123`tTrue`tTrue`tTrue`tTrue`tTrue`tTrue`tFalse`t1`tPASS`tsynthetic")
    }
    Freeze $r
    return $r
}
function Analyze([string]$Root) {
    & (Join-Path $Root 'inputs/analyze_fullrun_coverage.ps1') -Run $Root | Out-Null
    ReadJson $Root 'fullrun-coverage.json'
}
function Status($Report,[string]$Id) { @($Report.checks | Where-Object id -eq $Id)[0].status }
function ReplaceText([string]$Root,[string]$File,[string]$Before,[string]$After) {
    $text=[IO.File]::ReadAllText((Join-Path $Root $File))
    Assert ($text.Contains($Before)) "fixture anchor exists: $Before"
    WriteText $Root $File ($text.Replace($Before,$After))
}
function Mutation([string]$Name,[string]$Before,[string]$After,[scriptblock]$Prepare,[scriptblock]$Verify,[string]$Expected) {
    $r=Fixture "mutant-$Name"
    Assert ($analyzer.Contains($Before)) "mutation anchor: $Name"
    WriteText $r 'inputs/analyze_fullrun_coverage.ps1' ($analyzer.Replace($Before,$After))
    Freeze $r
    & $Prepare $r
    $caught=''
    try { & $Verify (Analyze $r) } catch { $caught=$_.Exception.Message }
    Assert ($caught -ceq "FAIL: $Expected") "targeted mutation rejected: $Name (actual=$caught)"
    $script:mutationCount++
}

function Test-BossRushCoverage {
    foreach ($peers in 2..4) {
        $r=Fixture "rush-$peers" 'BossRush' @('A','B','C','D')[0..($peers-1)]
        $report=Analyze $r
        Assert ($report.identity.status -eq 'PASS' -and (Status $report 'bossrush-route') -eq 'PASS' -and
            (Status $report 'run-completion') -eq 'PASS' -and (Status $report 'normal-route') -eq 'PASS') "Boss Rush $peers peers"
        Assert (-not $report.fullAcceptancePassed -and $report.tasks.Count -eq 83 -and
            @($report.tasks | Where-Object status -eq 'PASS').Count -eq 0) 'Boss Rush evidence does not close whole tasks'
        Assert ((Status $report 'water-fixture') -eq 'UNCOVERED' -and (Status $report 'fireplace') -eq 'UNCOVERED') 'Boss Rush has no water evidence'
        Assert ((Status $report 'bossrush-native-payment') -eq 'PASS') 'Native payment receipt retained'
    }
    foreach ($role in @('A','B','C','D')) {
        $r=Fixture "rush-settlement-$role" 'BossRush' @('A','B','C','D')
        $combat=ReadJson $r "$role/combat-result.json"
        $combat.bossRushSettlementVictory=$false
        WriteJson $r "$role/combat-result.json" $combat
        Assert ((Status (Analyze $r) 'bossrush-route') -eq 'FAIL') "Every peer requires accepted settlement: $role"
    }
    foreach ($value in @($null, 'false', 0)) {
        $r=Fixture "rush-invalid-victory-$checks" 'BossRush'
        $combat=ReadJson $r 'B/combat-result.json'; $combat.nativeVictory=$value
        WriteJson $r 'B/combat-result.json' $combat
        Assert ((Status (Analyze $r) 'bossrush-route') -eq 'FAIL') 'Client native observation remains typed'
    }
    $r=Fixture 'rush-separate-analysis' 'BossRush'
    $null=Analyze $r
    $original=(Get-FileHash -LiteralPath (Join-Path $r 'fullrun-coverage.json')).Hash
    $separate=Join-Path $r 'reanalysis'
    & (Join-Path $r 'inputs/analyze_fullrun_coverage.ps1') -Run $r -OutputDirectory $separate | Out-Null
    $reanalysis=ReadJson $separate 'fullrun-coverage.json'
    Assert ($original -ceq (Get-FileHash -LiteralPath (Join-Path $r 'fullrun-coverage.json')).Hash -and
        $reanalysis.run -ceq $r -and $reanalysis.analyzer.sha256 -ceq
        (Get-FileHash -LiteralPath (Join-Path $r 'inputs/analyze_fullrun_coverage.ps1')).Hash) 'Separate analysis preserves raw report and records analyzer'
    $rejected=$false
    try { & (Join-Path $r 'inputs/analyze_fullrun_coverage.ps1') -Run $r -OutputDirectory $separate | Out-Null }
    catch { $rejected=$_.Exception.Message -like 'Analysis output already exists:*' }
    Assert $rejected 'Separate analysis refuses to replace an existing report'
    $r=Fixture 'rush-payment-bypass' 'BossRush'
    $receipt=ReadJson $r 'result.json'; $receipt.bossRushSkipPayment=$true; WriteJson $r 'result.json' $receipt
    foreach ($role in @('A','B')) {
        WriteText $r "$role/bossrush-payment.txt" 'DIAGNOSTIC_BYPASS'
        WriteText $r "$role/bossrush-entry.txt" 'PASS native selection, diagnostic payment bypass, party boarding; no direct loader or departure calls'
    }
    $report=Analyze $r
    Assert ((Status $report 'bossrush-route') -eq 'PASS' -and
        (Status $report 'bossrush-native-payment') -eq 'UNCOVERED' -and -not $report.fullAcceptancePassed) 'Bypass permits diagnostic route but not native payment acceptance'
    WriteText $r 'B/bossrush-payment.txt' 'NATIVE'
    Assert ((Status (Analyze $r) 'bossrush-route') -eq 'FAIL') 'Bypass payment mode mismatch rejected'
    WriteText $r 'B/bossrush-payment.txt' 'DIAGNOSTIC_BYPASS'
    $receipt.bossRushSkipPayment=$false; WriteJson $r 'result.json' $receipt
    Assert ((Status (Analyze $r) 'bossrush-route') -eq 'FAIL') 'Unreported payment bypass rejected'
    foreach ($case in @('missing-room','duplicate-room','one-per-world','missing-exit','duplicate-exit','foreign-exit',
        'peer-drift','wrong-terminal','pending','no-victory','no-settlement','no-entry','wrong-departure','missing-source','compile')) {
        $r=Fixture "rush-$case" 'BossRush'
        $roomFile='B/bossrush-bosses.tsv'; $exitFile='B/boss-egress.tsv'
        $rooms=[IO.File]::ReadAllLines((Join-Path $r $roomFile))
        $exits=[IO.File]::ReadAllLines((Join-Path $r $exitFile))
        $combat=ReadJson $r 'B/combat-result.json'
        $check='bossrush-route'; $expected='FAIL'
        switch ($case) {
            'missing-room' { WriteText $r $roomFile ($rooms[0..($rooms.Count-2)] -join "`n") }
            'duplicate-room' { WriteText $r $roomFile ((@($rooms)+$rooms[1]) -join "`n") }
            'one-per-world' {
                WriteText $r $roomFile ((@($rooms[0])+@($rooms | Where-Object { $_ -match "Boss\d-1`t" })) -join "`n")
                $combat.bossRooms=5; WriteJson $r 'B/combat-result.json' $combat
            }
            'missing-exit' { WriteText $r $exitFile ($exits[0..($exits.Count-2)] -join "`n"); $expected='UNCOVERED' }
            'duplicate-exit' { WriteText $r $exitFile ((@($exits)+$exits[1]) -join "`n") }
            'foreign-exit' { ReplaceText $r $exitFile 'Boss1-1' 'ForeignBoss' }
            'peer-drift' { ReplaceText $r $roomFile 'Boss1-1' 'OtherBoss' }
            'wrong-terminal' { ReplaceText $r $roomFile "`t5`tBoss5-1" "`t4`tBoss5-1" }
            'pending' { ReplaceText $r $roomFile "`tFalse`tPASS" "`tFalse`tPENDING" }
            'no-victory' {
                $hostCombat=ReadJson $r 'A/combat-result.json'; $hostCombat.nativeVictory=$false
                WriteJson $r 'A/combat-result.json' $hostCombat
            }
            'no-settlement' { $combat.bossRushSettlementVictory=$false; WriteJson $r 'B/combat-result.json' $combat }
            'no-entry' { WriteText $r 'B/bossrush-entry.txt' 'PASS direct load' }
            'wrong-departure' { ReplaceText $r 'B/route-stages.tsv' 'bossrush-victory' 'ending'; $check='normal-route' }
            'missing-source' {
                $hashes=ReadJson $r 'source-hashes.json'; $hashes.Remove('RealPlayBossRush.cs'); WriteJson $r 'source-hashes.json' $hashes
            }
            'compile' {
                $receipt=ReadJson $r 'result.json'; $receipt.status='COMPILE_ONLY'; $receipt.launched=0
                WriteJson $r 'result.json' $receipt; $expected='UNCOVERED'
            }
        }
        $report=Analyze $r
        Assert ((Status $report $check) -eq $expected -and -not $report.fullAcceptancePassed) "Boss Rush $case is $expected"
    }
    if ($Mutations) {
        foreach ($m in @(
            @('AllBosses','$rooms.Count -gt 5','$rooms.Count -gt 0','one-per-world'),
            @('PeerRooms','$signature -ceq $peerRooms.signature','$true','peer-drift'),
            @('NativeVictory',"`$role -cne 'A' -or `$combat.nativeVictory",'$true','no-victory'),
            @('PeerSettlement',"@('bossRushCoveragePassed','bossRushSettlementVictory')","@('bossRushCoveragePassed')",'no-settlement'),
            @('AllExits','$seenExits.Count -ne $expectedExits.Count','$false','missing-exit'),
            @('FrozenFixture',"`$hashes.ContainsKey('RealPlayBossRush.cs')",'$true','missing-source')
        )) {
            $r=Join-Path $out "rush-$($m[3])"
            Assert ($analyzer.Contains($m[1])) "Boss Rush mutation anchor $($m[0])"
            if ($m[0] -eq 'AllBosses') {
                foreach ($role in @('A','B')) {
                    foreach ($file in @('bossrush-bosses.tsv','boss-egress.tsv')) {
                        $lines=[IO.File]::ReadAllLines((Join-Path $r "$role/$file"))
                        WriteText $r "$role/$file" ((@($lines[0])+@($lines | Where-Object { $_ -match "Boss\d-1`t" })) -join "`n")
                    }
                    $combat=ReadJson $r "$role/combat-result.json"; $combat.bossRooms=5
                    WriteJson $r "$role/combat-result.json" $combat
                }
            }
            if ($m[0] -eq 'PeerRooms') { ReplaceText $r 'B/boss-egress.tsv' 'Boss1-1' 'OtherBoss' }
            Assert ((Status (Analyze $r) 'bossrush-route') -ne 'PASS') "Boss Rush mutation $($m[0]) has a failing baseline"
            WriteText $r 'inputs/analyze_fullrun_coverage.ps1' ($analyzer.Replace($m[1],$m[2]))
            $hashes=ReadJson $r 'source-hashes.json'
            $hashes['analyze_fullrun_coverage.ps1']=(Get-FileHash -LiteralPath (Join-Path $r 'inputs/analyze_fullrun_coverage.ps1')).Hash
            WriteJson $r 'source-hashes.json' $hashes
            Assert ((Status (Analyze $r) 'bossrush-route') -eq 'PASS') "Boss Rush mutation $($m[0]) exposes targeted guard"
            $script:mutationCount++
        }
    }
}

if ($BossRushOnly) {
    Test-BossRushCoverage
    [ordered]@{passed=$true;checks=$checks;mutations=$mutationCount;nativeUnityExecution=$false;syntheticRunReceipts=$true;scope='BossRushOnly'} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "BOSSRUSH-COVERAGE-TEST checks=$checks mutations=$mutationCount nativeUnityExecution=false"
    Write-Output "EVIDENCE $out"
    return
}

$r=Fixture 'baseline'
$report=Analyze $r
Assert ($report.identity.status -eq 'PASS') 'synthetic identity chain verified'
Assert (@($report.checks | Where-Object { $_.id -notin @('bossrush-route','bossrush-native-payment') -and $_.status -ne 'PASS' }).Count -eq 0) 'all narrow synthetic checks pass'
Assert (-not $report.fullAcceptancePassed -and $report.status -eq 'UNCOVERED') 'partial checks cannot close full acceptance'
Assert (@($report.tasks | Where-Object status -ne 'UNCOVERED').Count -eq 0) 'partial checks cannot close tasks'
$expectedIds=@([regex]::Matches($goal,'(?m)^- \[[ xX]\] \*\*((?:LOG\d{4}|SAFE|WORLD|VIS|NPC|PERF|NET|END|FINAL)-\d{2})') | ForEach-Object {$_.Groups[1].Value})
Assert (($report.tasks.id -join ',') -ceq ($expectedIds -join ',')) 'all current GOAL tasks preserved in order'
Assert (@($report.tasks | Where-Object { -not $_.requirement -or $_.sourceLine -le 0 }).Count -eq 0) 'requirements and source lines retained'
Assert (@($report.tasks | Where-Object id -eq 'SAFE-01')[0].disposition -eq 'RESEARCH_STOPPED') 'isolation research remains stopped'
Assert ($report.evidence.ContainsKey('B/pedestal-route.tsv') -and $report.evidence.ContainsKey('inputs/GOAL.md')) 'consumed evidence hashes recorded'
Assert (@($report.checks | Where-Object id -eq 'pedestals')[0].peers.Count -eq 2) 'per-peer outcomes retained'
Assert ($report.auditReview.status -eq 'MATCHED' -and @($report.tasks | Where-Object { -not $_.implementationReview }).Count -eq 0) 'all 83 planning rows joined without runtime acceptance'
Assert ($report.evidence.ContainsKey('inputs/goal-audit.json') -and $report.evidence.ContainsKey('inputs/GoalAudit.ps1')) 'planning inputs hashed'
Assert ($report.evidence.ContainsKey('inputs/GOAL_HISTORY_2026-10-06_before_priority_cleanup.md')) 'detailed criteria companion hashed'

foreach ($case in @('missing','hash','duplicate','closure','reopening','stale','legacy')) {
    $r=Fixture "audit-$case"
    $receipt=ReadJson $r 'result.json'
    $audit=ReadJson $r 'inputs/goal-audit.json'
    switch ($case) {
        'missing' { Remove-Item -LiteralPath (Join-Path $r 'inputs/goal-audit.json') }
        'hash' { $audit.tasks[0].basis+=' altered'; WriteJson $r 'inputs/goal-audit.json' $audit }
        'duplicate' { $audit.tasks[1]=$audit.tasks[0]; WriteJson $r 'inputs/goal-audit.json' $audit; Freeze $r }
        'closure' {
            ($audit.tasks | Where-Object implementation -ne 'ACCEPTED' | Select-Object -First 1).implementation='ACCEPTED'
            WriteJson $r 'inputs/goal-audit.json' $audit
            Freeze $r
        }
        'reopening' {
            ($audit.tasks | Where-Object implementation -eq 'ACCEPTED' | Select-Object -First 1).implementation='PARTIAL'
            WriteJson $r 'inputs/goal-audit.json' $audit
            Freeze $r
        }
        'stale' { $audit.reviewedProductHash='A'*64; WriteJson $r 'inputs/goal-audit.json' $audit; Freeze $r }
        'legacy' {
            Remove-Item -LiteralPath (Join-Path $r 'inputs/goal-audit.json'),(Join-Path $r 'inputs/GoalAudit.ps1')
            $receipt.Remove('goalAuditRequired')
            WriteJson $r 'result.json' $receipt
            Freeze $r
        }
    }
    $report=Analyze $r
    $expected=if($case -eq 'stale'){'STALE'}elseif($case -eq 'legacy'){'UNAVAILABLE'}else{'INVALID'}
    Assert ($report.auditReview.status -eq $expected) "audit $case identified"
    Assert (-not $report.fullAcceptancePassed -and @($report.tasks | Where-Object status -eq 'PASS').Count -eq 0) "audit $case never promotes task PASS"
    if($expected -eq 'INVALID') { Assert ($report.status -eq 'FAIL') "invalid audit $case fails report" }
}

foreach ($case in @('missing','unlisted','hash')) {
    $r=Fixture "criteria-$case"
    $name='GOAL_HISTORY_2026-10-06_before_priority_cleanup.md'
    switch ($case) {
        'missing' { Remove-Item -LiteralPath (Join-Path $r "inputs/$name") }
        'unlisted' {
            $manifest=ReadJson $r 'source-hashes.json'
            $manifest.Remove($name)
            WriteJson $r 'source-hashes.json' $manifest
        }
        'hash' { WriteText $r "inputs/$name" 'altered detailed criteria' }
    }
    $report=Analyze $r
    Assert ($report.identity.status -ne 'PASS' -and -not $report.fullAcceptancePassed) "criteria $case cannot pass identity"
}

$r=Fixture 'mixed-ledger'
$mixedGoal=[regex]::Replace($goal,'(?m)^- \[[xX]\]', '- [ ]')
$mixedGoal=$mixedGoal.Replace('- [ ] **LOG1004-01','- [x] **LOG1004-01').Replace('- [ ] **LOG1005-09','- [X] **LOG1005-09')
WriteText $r 'inputs/GOAL.md' $mixedGoal
$audit=ReadJson $r 'inputs/goal-audit.json'
foreach ($task in $audit.tasks) {
    if ($task.id -in @('LOG1004-01','LOG1005-09')) { $task.implementation='ACCEPTED' }
    elseif ($task.implementation -eq 'ACCEPTED') { $task.implementation='IMPLEMENTED_REGRESSION_PENDING' }
}
WriteJson $r 'inputs/goal-audit.json' $audit
Freeze $r
$report=Analyze $r
Assert ($report.auditReview.status -eq 'MATCHED') 'synthetic mixed ledger audit aligned'
Assert (($report.tasks.id -join ',') -ceq ($expectedIds -join ',')) 'checked tasks remain in original order'
Assert ($report.ledgerCounts.total -eq $expectedIds.Count -and $report.ledgerCounts.closed -eq 2 -and $report.ledgerCounts.open -eq $expectedIds.Count-2) 'mixed ledger counts retain all tasks'
$closed=@($report.tasks | Where-Object ledgerClosed)
Assert ($closed.Count -eq 2 -and @($closed | Where-Object disposition -ne 'CLOSED').Count -eq 0) 'both checkbox cases display as closed'
Assert (@($closed | Where-Object status -ne 'UNCOVERED').Count -eq 0 -and -not $report.fullAcceptancePassed) 'ledger closure does not invent current-run acceptance'
Assert (@($report.tasks | Where-Object { -not $_.ledgerClosed -and $_.id -ne 'SAFE-01' -and $_.disposition -ne 'OPEN' }).Count -eq 0) 'unchecked tasks remain open'
$markdown=[IO.File]::ReadAllText((Join-Path $r 'fullrun-coverage.md'))
Assert ($markdown.Contains('| Task | Frozen Ledger | This Run | Supporting Checks |') -and
    $markdown.Contains('| LOG1005-09 | CLOSED | UNCOVERED |')) 'markdown separates ledger and run evidence'
ReplaceText $r 'B/coop-sharing.tsv' "`tTrue`tPASS" "`tFalse`tPASS"
$report=Analyze $r
$closedShare=@($report.tasks | Where-Object id -eq 'LOG1005-09')[0]
Assert ($closedShare.ledgerClosed -and $closedShare.disposition -eq 'CLOSED' -and $closedShare.status -eq 'FAIL') 'closed ledger cannot hide a new failing regression'

$r=Fixture 'compile'
$receipt=ReadJson $r 'result.json'; $receipt.launched=0; $receipt.status='COMPILE_ONLY'; WriteJson $r 'result.json' $receipt
$report=Analyze $r
Assert (@($report.checks | Where-Object status -ne 'UNCOVERED').Count -eq 0) 'compile-only ignores planted PASS rows'
Assert (-not $report.nativeRunLaunched) 'compile-only not live'
$receipt.status='FAIL'; WriteJson $r 'result.json' $receipt
$report=Analyze $r
Assert ($report.status -eq 'FAIL' -and @($report.checks | Where-Object status -ne 'UNCOVERED').Count -eq 0) 'compile failure remains external failure without invented runtime checks'
$r=Fixture 'mainline' 'Mainline' @('A','B','C','D')
$report=Analyze $r
$uncovered=@('bossrush-route','bossrush-native-payment','f2-combat-rescues','f1-postboss-rescue','f3-postboss-rescue','f1-pedestal-sharing')
Assert (@($report.checks | Where-Object { $_.id -notin $uncovered -and $_.status -ne 'PASS' }).Count -eq 0 -and
    @($report.checks | Where-Object { $_.id -in $uncovered -and $_.status -ne 'UNCOVERED' }).Count -eq 0 -and
    @($report.checks | Where-Object status -eq 'UNCOVERED').Count -eq $uncovered.Count -and $report.roles.Count -eq 4) 'five-world four-peer coverage'

foreach($case in @(
    @('B/coop-rescue.tsv',"`t0.5`t","`t0`t",'f2-combat-rescues'),
    @('B/coop-rescue.tsv',"`tFalse`tTrue`tTrue", "`tTrue`tTrue`tTrue",'f2-combat-rescues'),
    @('B/coop-sharing.tsv',"`tTrue`tPASS", "`tFalse`tPASS",'f1-pedestal-sharing'),
    @('B/water-fixture.tsv',"`tTrue`tFalse`t1`tPASS", "`tFalse`tFalse`t1`tPASS",'water-fixture'),
    @('B/water-fixture.tsv',"`tA`t123`t","`tA`t124`t",'water-fixture')
)) {
    $r=Fixture ("coop-invalid-" + $checks)
    ReplaceText $r $case[0] $case[1] $case[2]
    Assert ((Status (Analyze $r) $case[3]) -eq 'FAIL') "invalid new evidence rejected: $($case[3])"
}

$r=Fixture 'pending'
ReplaceText $r 'B/fireplace-route.tsv' "switch`tPASS" "switch`tPENDING"
$report=Analyze $r
Assert ((Status $report 'fireplace') -eq 'FAIL') 'pending is failure'
Assert (@($report.tasks | Where-Object id -eq 'LOG1004-02')[0].status -eq 'FAIL') 'failed subcheck propagates to linked task'
Assert (@($report.tasks | Where-Object id -eq 'VIS-01')[0].status -eq 'UNCOVERED') 'unrelated tasks remain uncovered'
$r=Fixture 'missing-and-failed'
# Renaming fixture evidence, not removing any existing user evidence.
Move-Item -LiteralPath (Join-Path $r 'A/fireplace-route.tsv') -Destination (Join-Path $r 'A/fireplace-route.saved')
ReplaceText $r 'B/fireplace-route.tsv' "switch`tPASS" "switch`tFAIL"
$report=Analyze $r
Assert ((Status $report 'fireplace') -eq 'FAIL') 'missing peer cannot mask other peer failure'
$r=Fixture 'partial-failure'
$lines=[IO.File]::ReadAllLines((Join-Path $r 'B/boss-egress.tsv'))
WriteText $r 'B/boss-egress.tsv' (($lines[0..2] -join "`n").Replace("`tPASS`t","`tFAIL`t"))
Assert ((Status (Analyze $r) 'boss-egress') -eq 'FAIL') 'partial route cannot mask explicit failure'
$r=Fixture 'no-old-king'
ReplaceText $r 'B/boss-egress.tsv' 'OldBulletKing_Room_01' 'OtherBoss'
Assert ((Status (Analyze $r) 'boss-egress') -eq 'FAIL') 'generic boss cannot stand in for Old King'
$r=Fixture 'duplicate-world'
ReplaceText $r 'B/route-stages.tsv' "B`t4`t2" "B`t3`t2"
Assert ((Status (Analyze $r) 'normal-route') -eq 'FAIL') 'duplicate world rejected'
$r=Fixture 'wrong-owner'
ReplaceText $r 'B/pedestal-route.tsv' '00000000-0000-0000-0000-000000000002' '00000000-0000-0000-0000-000000000001'
$report=Analyze $r
Assert ((Status $report 'pedestals') -eq 'FAIL') 'foreign owner cannot cover local reward'
Assert (@($report.tasks | Where-Object { $_.id -in @('NPC-02','LOG1003-05') -and $_.status -ne 'UNCOVERED' }).Count -eq 0) 'pedestal failure does not diagnose NPC or mastery qualification'
$r=Fixture 'duplicate-pedestal'
$text=[IO.File]::ReadAllText((Join-Path $r 'B/pedestal-route.tsv'))
WriteText $r 'B/pedestal-route.tsv' ($text+"`n"+($text -split "`n")[1])
Assert ((Status (Analyze $r) 'pedestals') -eq 'FAIL') 'same-world duplicate pedestal rejected'
$r=Fixture 'identity-drift'
WriteText $r 'B/BepInEx/plugins/RealPlayProbe.dll' 'different-probe'
$report=Analyze $r
Assert ($report.identity.status -eq 'FAIL' -and @($report.checks | Where-Object status -eq 'PASS').Count -eq 0) 'deployed fixture drift blocks PASS'
$r=Fixture 'frozen-drift'
WriteText $r 'inputs/RealPlayFullRun.cs' 'different source'
Assert ((Analyze $r).identity.status -eq 'FAIL') 'frozen source drift rejected'
$r=Fixture 'unlaunched-peer'
$receipt=ReadJson $r 'result.json'; $receipt.launched=1; WriteJson $r 'result.json' $receipt
Assert ((Analyze $r).identity.status -eq 'FAIL') 'all expected peers must launch'
$r=Fixture 'outer-failure'
$receipt=ReadJson $r 'result.json'; $receipt.status='FAIL'; WriteJson $r 'result.json' $receipt
Assert ((Status (Analyze $r) 'run-completion') -eq 'FAIL') 'outer audit failure retained'
$r=Fixture 'missing-count'
$combat=ReadJson $r 'B/combat-result.json'; $combat.Remove('fixtureWarps'); WriteJson $r 'B/combat-result.json' $combat
Assert ((Status (Analyze $r) 'run-completion') -eq 'FAIL') 'missing counters are not measured zero'
$r=Fixture 'noncontiguous-roles' 'Mainline' @('A','C')
$caught=''
try { $null=Analyze $r } catch { $caught=$_.Exception.Message }
Assert ($caught -ceq 'Invalid expected roles') 'role gaps cannot shift owner identity'
$r=Fixture 'invalid-header'
ReplaceText $r 'B/fireplace-route.tsv' "role`tcase" "role`tunknown"
Assert ((Status (Analyze $r) 'fireplace') -eq 'FAIL') 'malformed table rejected'
$r=Fixture 'invalid-state'
ReplaceText $r 'B/fireplace-route.tsv' "switch`tPASS" "switch`tPASSED"
Assert ((Status (Analyze $r) 'fireplace') -eq 'FAIL') 'unknown status rejected'
$r=Fixture 'snapshot-escape'
$h=ReadJson $r 'source-hashes.json'; $h['../outside']=('A'*64); WriteJson $r 'source-hashes.json' $h
Assert ((Analyze $r).identity.status -eq 'FAIL') 'manifest cannot escape inputs'
$r=Fixture 'missing-evidence'
Move-Item -LiteralPath (Join-Path $r 'B/fireplace-route.tsv') -Destination (Join-Path $r 'B/fireplace-route.saved')
Assert ((Status (Analyze $r) 'fireplace') -eq 'UNCOVERED') 'absent evidence is uncovered'
$r=Fixture 'oversized-evidence'
$stream=[IO.File]::OpenWrite((Join-Path $r 'B/fireplace-route.tsv'))
try { $stream.SetLength(8MB+1) } finally { $stream.Dispose() }
Assert ((Status (Analyze $r) 'fireplace') -eq 'FAIL') 'oversized metadata rejected'
$r=Fixture 'reparse-evidence'
$link=Join-Path $out 'reparse-alias'
$null=New-Item -ItemType Junction -Path $link -Target $r
$caught=''
try { $null=Analyze $link } catch { $caught=$_.Exception.Message }
Assert ($caught -ceq 'REPARSE_POINT: inputs/GOAL.md') 'junction evidence rejected'

if($Mutations) {
    Mutation 'CompileGate' '$live = $receipt.fullRun -eq $true -and $receipt.launched -gt 0' '$live = $receipt.fullRun -eq $true' {
        param($r) $x=ReadJson $r 'result.json'; $x.launched=0; WriteJson $r 'result.json' $x
    } {param($x) Assert (-not $x.nativeRunLaunched) 'compile gate'} 'compile gate'
    Mutation 'PeerFailure' "if (`$states -ccontains 'FAIL' -or `$states -ccontains 'PENDING')" "if (`$false)" {
        param($r) ReplaceText $r 'B/fireplace-route.tsv' "switch`tPASS" "switch`tFAIL"
    } {param($x) Assert ((Status $x 'fireplace') -eq 'FAIL') 'peer failure gate'} 'peer failure gate'
    Mutation 'OldKing' "if (`$scenes[`$w] -eq 'tt_cathedral')" 'if ($false)' {
        param($r) ReplaceText $r 'B/boss-egress.tsv' 'OldBulletKing_Room_01' 'OtherBoss'
    } {param($x) Assert ((Status $x 'boss-egress') -eq 'FAIL') 'old king gate'} 'old king gate'
    Mutation 'FixtureIdentity' '($observed[$file].sha256 -eq $expected)' '($true)' {
        param($r) WriteText $r 'B/BepInEx/plugins/RealPlayProbe.dll' 'drift'
    } {param($x) Assert ($x.identity.status -eq 'FAIL') 'fixture identity gate'} 'fixture identity gate'
    Mutation 'Owner' '[guid]::new($r.owner) -eq $owner' '$true' {
        param($r) ReplaceText $r 'B/pedestal-route.tsv' '00000000-0000-0000-0000-000000000002' '00000000-0000-0000-0000-000000000001'
    } {param($x) Assert ((Status $x 'pedestals') -eq 'FAIL') 'owner gate'} 'owner gate'
    Mutation 'WholeAcceptance' 'fullAcceptancePassed=$false' 'fullAcceptancePassed=$true' {} {
        param($x) Assert (-not $x.fullAcceptancePassed) 'whole acceptance gate'
    } 'whole acceptance gate'
}
$runner=[IO.File]::ReadAllText((Join-Path $inputs 'run_real_play_probe.ps1'))
Assert ($runner.Contains("'analyze_fullrun_coverage.ps1'") -and
    $runner.Contains("foreach (`$name in @('GOAL.md','GOAL_HISTORY_2026-10-06_before_priority_cleanup.md'))") -and
    $runner.Contains("`$legacyGoal = Join-Path `$PSScriptRoot 'fixtures/legacy-goal-20261008'") -and
    $runner.Contains('Copy-Item -LiteralPath (Join-Path $legacyGoal $name) -Destination $inputs')) 'runner freezes analyzer, ledger and detailed criteria'
Assert ($runner.Contains('& $coverage -Run $run') -and $runner.IndexOf('& $coverage -Run $run') -gt $runner.IndexOf('Invoke-ProbeRunSafetyFinalization')) 'coverage runs after safety finalization'
Assert ($runner.Contains('fixtureHash=$fixtureHash') -and $runner.Contains('FULLRUN_COVERAGE_ANALYSIS_FAILED')) 'fixture identity and analysis errors integrated'
[ordered]@{passed=$true;checks=$checks;mutations=$mutationCount;nativeUnityExecution=$false;syntheticRunReceipts=$true} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "FULLRUN-COVERAGE-TEST checks=$checks mutations=$mutationCount nativeUnityExecution=false"
Write-Output "EVIDENCE $out"
