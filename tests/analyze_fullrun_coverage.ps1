param([Parameter(Mandatory)][string]$Run, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$Run = (Resolve-Path -LiteralPath $Run).Path
$observed = [ordered]@{}
$textCache = @{}

function Read-CoverageText([string]$Relative) {
    if ($null -ne $script:checkFiles) { [void]$script:checkFiles.Add($Relative) }
    $path = [IO.Path]::GetFullPath((Join-Path $Run $Relative))
    $prefix = $Run.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    if (-not $path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "OUTSIDE_RUN: $Relative" }
    $cursor = $path
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_POINT: $Relative"
        }
        if ($cursor -eq $Run) { break }
        $cursor = Split-Path -Parent $cursor
    }
    if ($textCache.ContainsKey($Relative)) { return $textCache[$Relative] }
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw [IO.FileNotFoundException]::new("Missing $Relative") }
    if ((Get-Item -LiteralPath $path).Length -gt 8MB) { throw "METADATA_TOO_LARGE: $Relative" }
    $bytes = [IO.File]::ReadAllBytes($path)
    if ($bytes.Length -gt 8MB) { throw "METADATA_TOO_LARGE: $Relative" }
    $observed[$Relative] = [ordered]@{ bytes=$bytes.Length; sha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) }
    $textCache[$Relative] = [Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF)
    return $textCache[$Relative]
}
function Read-CoverageJson([string]$Relative) { ConvertFrom-Json -InputObject (Read-CoverageText $Relative) -AsHashtable }
function Assert-Coverage([bool]$Condition, [string]$Reason) { if (-not $Condition) { throw [IO.InvalidDataException]::new($Reason) } }
$reportRoot = $Run
if ($OutputDirectory) {
    $reportRoot = [IO.Path]::GetFullPath($OutputDirectory)
    foreach ($name in @('fullrun-coverage.json','fullrun-coverage.md')) {
        Assert-Coverage (-not (Test-Path -LiteralPath (Join-Path $reportRoot $name))) "Analysis output already exists: $name"
    }
    $null = New-Item -ItemType Directory -Path $reportRoot -Force
}
function Read-CoverageTable([string]$Relative, [string]$Header) {
    $text = Read-CoverageText $Relative
    $lines = @($text -split '\r?\n' | Where-Object { $_.Length -gt 0 })
    Assert-Coverage ($lines.Count -gt 0 -and $lines[0] -ceq $Header) "Invalid header: $Relative"
    $width = $Header.Split("`t").Count
    foreach ($line in $lines | Select-Object -Skip 1) {
        Assert-Coverage ($line.Split("`t").Count -eq $width) "Invalid columns: $Relative"
    }
    @($text | ConvertFrom-Csv -Delimiter "`t")
}
function Get-CoverageStatus($Rows) {
    $states = @($Rows | ForEach-Object { $_.status })
    Assert-Coverage (@($states | Where-Object { $_ -cnotin @('PASS','FAIL','PENDING','UNCOVERED') }).Count -eq 0) 'Invalid evidence status'
    if ($states -ccontains 'FAIL' -or $states -ccontains 'PENDING') { return 'FAIL' }
    if (-not $states.Count -or $states -ccontains 'UNCOVERED') { return 'UNCOVERED' }
    return 'PASS'
}
function Invoke-CoverageCheck([string]$Id, [string]$Scope, [scriptblock]$Validate) {
    $script:checkFiles = [Collections.Generic.HashSet[string]]::new()
    $script:peerChecks = [Collections.Generic.List[object]]::new()
    $status = 'UNCOVERED'; $detail = 'No launched FullRun evidence.'
    if ($live) {
        try {
            $status = & $Validate
            Assert-Coverage ($status -cin @('PASS','FAIL','UNCOVERED')) "Invalid validator output: $Id"
            $detail = if ($status -eq 'PASS') { 'Recorded assertions passed in every expected peer; scope only, not whole-task acceptance.' }
                elseif ($status -eq 'FAIL') { 'A recorded assertion failed or remained pending.' }
                else { 'The expected scenario or peer evidence is incomplete.' }
        } catch [IO.FileNotFoundException] { $detail = $_.Exception.Message }
        catch { $status = 'FAIL'; $detail = $_.Exception.Message }
        if ($identity.status -ne 'PASS') {
            if ($status -ne 'FAIL') { $status = $identity.status }
            $detail += ' Run identity is not verified.'
        }
    }
    [pscustomobject]@{ id=$Id; scope=$Scope; status=$status; detail=$detail;
        files=@($script:checkFiles); peers=@($script:peerChecks) }
}
function Invoke-CoveragePeers([scriptblock]$Validate) {
    foreach ($role in $roles) {
        try {
            $status = & $Validate $role
            Assert-Coverage ($status -cin @('PASS','FAIL','UNCOVERED')) "Invalid peer validator output: $role"
            $detail = 'Recorded peer assertions: ' + $status
        } catch [IO.FileNotFoundException] { $status='UNCOVERED'; $detail=$_.Exception.Message }
        catch { $status='FAIL'; $detail=$_.Exception.Message }
        $script:peerChecks.Add([pscustomobject]@{role=$role; status=$status; detail=$detail})
    }
    Get-CoverageStatus $script:peerChecks
}
function Test-CoopRescues([string[]]$Cases) {
    if ($roles.Count -ne 2) { return 'UNCOVERED' }
    $generations=@{}
    Invoke-CoveragePeers {
        param($role)
        $table=@(Read-CoverageTable "$role/coop-rescue.tsv" "role`tcase`tworld`tscene`ttarget`trescuer`tdeath`tprogress`tdownBosses`tclearBeforeRescue`tcommitted`trecovered`tbossHit`tstatus`tdetail")
        $rows=@($table | Where-Object { $_.case -cin $Cases })
        $seen=@{}
        foreach ($r in $rows) {
            Assert-Coverage ($r.role -ceq $role -and -not $seen.ContainsKey($r.case)) 'Invalid rescue peer or duplicate case'
            $seen[$r.case]=$true
            if ($r.status -cne 'PASS') { continue }
            $scene=if($r.case -eq 'f1-host-postboss'){'tt_castle'}elseif($r.case -eq 'f3-client-postboss'){'tt_mines'}else{'tt5'}
            $target=if($r.case -in @('f1-host-postboss','f2-host-incombat')){0}else{1}
            $post=$r.case.EndsWith('postboss')
            $progress=[float]::Parse($r.progress,[Globalization.CultureInfo]::InvariantCulture)
            Assert-Coverage ($r.scene -ceq $scene -and $r.world -ceq (1+[Array]::IndexOf($scenes,$scene)).ToString() -and
                $r.target -ceq $target.ToString() -and $r.rescuer -ceq (1-$target).ToString() -and
                $r.death -cmatch '^[1-9]\d*$' -and $r.downBosses -cmatch '^[1-9]\d*$' -and
                [float]::IsFinite($progress) -and $progress -gt 0 -and $r.committed -ceq 'True' -and $r.recovered -ceq 'True' -and
                $r.clearBeforeRescue -ceq $post.ToString() -and ($post -or $r.bossHit -ceq 'True')) 'Incomplete rescue identity, timing, progress or recovery'
            if ($generations.ContainsKey($r.case)) {
                Assert-Coverage ($generations[$r.case] -ceq $r.death) 'Rescue death generation differs between peers'
            } else { $generations[$r.case]=$r.death }
        }
        if ($seen.Count -ne $Cases.Count) { $rows += [pscustomobject]@{status='UNCOVERED'} }
        Get-CoverageStatus $rows
    }
}

# Tasks are taken from the frozen ledger, not a second hand-maintained list.
$goal = Read-CoverageText 'inputs/GOAL.md'
$taskMatches = [regex]::Matches($goal, '(?m)^- \[([ xX])\] \*\*((?:LOG\d{4}|SAFE|WORLD|VIS|NPC|PERF|NET|END|FINAL)-\d{2})([^*]*)\*\*')
Assert-Coverage ($taskMatches.Count -gt 0) 'No tasks found in frozen GOAL.md'
$seen = @{}
$tasks = @(
    for ($i=0; $i -lt $taskMatches.Count; $i++) {
        $match = $taskMatches[$i]; $id = $match.Groups[2].Value
        Assert-Coverage (-not $seen.ContainsKey($id)) "Duplicate task: $id"
        $seen[$id] = $true
        $end = if ($i+1 -lt $taskMatches.Count) { $taskMatches[$i+1].Index } else { $goal.Length }
        $body = $goal.Substring($match.Index, $end-$match.Index)
        # Stop before the next section, exclusion paragraph or shared rules.
        $boundary = [regex]::Match($body, '(?m)^(?:#{2,4} |\*\*排除项)')
        if ($boundary.Success) { $body = $body.Substring(0,$boundary.Index) }
        [pscustomobject]@{ id=$id; title=($id+$match.Groups[3].Value); sourceLine=1+([regex]::Matches($goal.Substring(0,$match.Index),'\n')).Count;
            ledgerClosed=$match.Groups[1].Value -ne ' '; requirement=$body.Trim(); status='UNCOVERED';
            disposition=$(if ($id -eq 'SAFE-01') {'RESEARCH_STOPPED'} elseif ($match.Groups[1].Value -ne ' ') {'CLOSED'} else {'OPEN'});
            checks=@(); remaining='Complete acceptance criteria are not verified by the available narrow validators.' }
    }
)
$receipt = Read-CoverageJson 'result.json'
$auditReview = [ordered]@{status='UNAVAILABLE'; detail='Legacy run has no frozen planning audit; no implementation state inferred.'}
if (Test-Path -LiteralPath (Join-Path $Run 'inputs/goal-audit.json')) {
    try {
        $auditText = Read-CoverageText 'inputs/goal-audit.json'
        $null = Read-CoverageText 'inputs/GoalAudit.ps1'
        $auditHashes = Read-CoverageJson 'source-hashes.json'
        foreach ($name in @('goal-audit.json','GoalAudit.ps1')) {
            Assert-Coverage ($auditHashes[$name] -ceq $observed["inputs/$name"].sha256) "Frozen audit hash mismatch: $name"
        }
        . (Join-Path $PSScriptRoot 'GoalAudit.ps1')
        $audit = Get-GoalAudit -Json $auditText -TaskIds @($tasks.id) -ClosedTaskIds @($tasks | Where-Object ledgerClosed | ForEach-Object id)
        $auditReview = [ordered]@{status=$(if($audit.reviewedProductHash -ceq $receipt.productHash){'MATCHED'}else{'STALE'});
            detail='Source/evidence review and planned scenarios only; never native execution or whole-task PASS.';
            reviewedProductHash=$audit.reviewedProductHash; scenarios=$audit.scenarios}
        foreach ($task in $tasks) {
            $row = $audit.tasks | Where-Object id -CEQ $task.id
            $task | Add-Member -NotePropertyName implementationReview -NotePropertyValue $row
        }
    } catch {
        $auditReview = [ordered]@{status='INVALID'; detail=$_.Exception.Message}
    }
} elseif ($receipt.goalAuditRequired -eq $true) {
    $auditReview = [ordered]@{status='INVALID'; detail='Current launcher requires frozen goal-audit.json; input missing.'}
}
$roles = @($receipt.roles)
Assert-Coverage ($roles.Count -ge 2 -and $roles.Count -le 4 -and
    (@($roles | Select-Object -Unique).Count -eq $roles.Count) -and
    (($roles -join ',') -ceq (@('A','B','C','D')[0..($roles.Count-1)] -join ','))) 'Invalid expected roles'
Assert-Coverage ($receipt.fullRun -is [bool]) 'Missing FullRun mode'
Assert-Coverage (($receipt.launched -is [int] -or $receipt.launched -is [long]) -and
    $receipt.launched -ge 0 -and $receipt.launched -le $roles.Count) 'Invalid launched count'
Assert-Coverage ($receipt.status -cin @('PASS','FAIL','COMPILE_ONLY')) 'Invalid outer status'
$route = $receipt.fullRunRoute
Assert-Coverage ($route -cin @('Mainline','Abbey','BossRush')) 'Invalid route'
$scenes = if ($route -eq 'Abbey') { @('tt_castle','tt_sewer','tt5','tt_cathedral','tt_mines','tt_catacombs','tt_forge') }
    else { @('tt_castle','tt5','tt_mines','tt_catacombs','tt_forge') }
$chapters = if ($route -eq 'Abbey') { @(1,1,2,2,3,4,5) } else { @(1,2,3,4,5) }
$departures = if ($route -eq 'Abbey') { @('sewer','elevator','abbey','elevator','elevator','elevator','ending') }
    elseif ($route -eq 'BossRush') { @('elevator','elevator','elevator','elevator','bossrush-victory') }
    else { @('elevator','elevator','elevator','elevator','ending') }
$live = $receipt.fullRun -eq $true -and $receipt.launched -gt 0
$identity = [pscustomobject]@{ status='UNCOVERED'; detail='No launched FullRun.' }
if ($live) {
    try {
        Assert-Coverage ($receipt.launched -eq $roles.Count) 'Not all expected peers launched'
        Assert-Coverage ($receipt.expectedWorldCount -eq $scenes.Count -and $receipt.floorCount -eq 5) 'Route/world count mismatch'
        $hashes = Read-CoverageJson 'source-hashes.json'
        foreach ($required in @('GOAL.md','analyze_fullrun_coverage.ps1','run_real_play_probe.ps1','RealPlayFullRun.cs','RealPlayCombat.cs','RealPlayProbe.cs','EtgMultiplayerMod.dll')) {
            Assert-Coverage ($hashes.ContainsKey($required)) "Missing frozen input: $required"
        }
        if ($route -eq 'BossRush') {
            Assert-Coverage ($hashes.ContainsKey('RealPlayBossRush.cs')) 'Missing frozen Boss Rush fixture'
        }
        $criteriaName = 'GOAL_HISTORY_2026-10-06_before_priority_cleanup.md'
        if ($goal.Contains("]($criteriaName)")) {
            Assert-Coverage ($hashes.ContainsKey($criteriaName)) "Missing frozen input: $criteriaName"
        }
        foreach ($name in $hashes.Keys) {
            Assert-Coverage ($name -cmatch '^[A-Za-z0-9_.-]+$') 'Invalid frozen input path'
            $null = Read-CoverageText "inputs/$name"
            Assert-Coverage ($observed["inputs/$name"].sha256 -eq $hashes[$name]) "Frozen hash mismatch: $name"
        }
        Assert-Coverage ($receipt.productHash -eq $hashes['EtgMultiplayerMod.dll']) 'Receipt/frozen product mismatch'
        Assert-Coverage ($receipt.fixtureHash -match '^[A-Fa-f0-9]{64}$') 'Missing frozen fixture hash'
        $null = Read-CoverageText 'RealPlayProbe.dll'
        Assert-Coverage ($observed['RealPlayProbe.dll'].sha256 -eq $receipt.fixtureHash) 'Frozen fixture mismatch'
        foreach ($role in $roles) {
            $launch = Read-CoverageJson "$role/launch.json"
            Assert-Coverage ($launch.pid -gt 0 -and $launch.start -and $launch.productHash -eq $receipt.productHash -and
                $launch.fixtureHash -eq $receipt.fixtureHash) "Launch identity mismatch: $role"
            foreach ($arg in @(@('-etgm-tag',$role), @('-etgm-real-route',$route), @('-etgm-real-full-run','true'))) {
                $indices = @(for ($a=0; $a -lt $launch.arguments.Count; $a++) { if ($launch.arguments[$a] -ceq $arg[0]) { $a } })
                Assert-Coverage ($indices.Count -eq 1 -and $indices[0]+1 -lt $launch.arguments.Count -and
                    $launch.arguments[$indices[0]+1] -ceq $arg[1]) "Launch argument mismatch: $role $($arg[0])"
            }
            foreach ($dll in @('EtgMultiplayerMod.dll','RealPlayProbe.dll')) {
                $file = "$role/BepInEx/plugins/$dll"; $null = Read-CoverageText $file
                $expected = if ($dll -eq 'RealPlayProbe.dll') { $receipt.fixtureHash } else { $receipt.productHash }
                Assert-Coverage ($observed[$file].sha256 -eq $expected) "Deployed binary mismatch: $file"
            }
        }
        $identity.status='PASS'; $identity.detail='Frozen inputs, launch declarations and deployed copies agree; not an in-process loaded-module receipt.'
    } catch [IO.FileNotFoundException] { $identity.detail=$_.Exception.Message }
    catch { $identity.status='FAIL'; $identity.detail=$_.Exception.Message }
}
$checks = @(
    Invoke-CoverageCheck 'run-completion' 'Outer process/audit result and each peer combat completion' {
        $peers = Invoke-CoveragePeers {
            param($role)
            $combat = Read-CoverageJson "$role/combat-result.json"
            foreach ($flag in @('passed','fullRun','godMode')) { Assert-Coverage ($combat[$flag] -is [bool]) "Missing/invalid $flag outcome: $role" }
            foreach ($count in @('floors','bossRooms','nativeTransitions','fixtureWarps','directFloorLoads')) {
                Assert-Coverage (($combat[$count] -is [int] -or $combat[$count] -is [long]) -and $combat[$count] -ge 0) "Missing/invalid $count outcome: $role"
            }
            $bossCountValid = if ($route -eq 'BossRush') { $combat.bossRooms -gt $scenes.Count } else { $combat.bossRooms -eq $scenes.Count }
            if ($combat.passed -and $combat.fullRun -eq $true -and $combat.route -ceq $route -and
                $combat.floors -eq $scenes.Count -and $bossCountValid -and $combat.nativeTransitions -eq $scenes.Count-1 -and
                $combat.godMode -eq $false -and $combat.fixtureWarps -eq 0 -and $combat.directFloorLoads -eq 0 -and
                (Read-CoverageText "$role/done.txt").Trim() -cin @('PASS real play','PASS isolated real play')) { 'PASS' } else { 'FAIL' }
        }
        if ($receipt.status -cne 'PASS') { 'FAIL' } else { $peers }
    }
    Invoke-CoverageCheck 'normal-route' 'All selected route worlds: native readiness, layout and departure assertions recorded by probe' {
        Invoke-CoveragePeers {
            param($role)
            $rows = @(Read-CoverageTable "$role/route-stages.tsv" "role`tworld`tchapter`tscene`tdeparture`tstatus")
            Assert-Coverage ($rows.Count -eq $scenes.Count) "Missing/extra route rows: $role"
            for ($w=0; $w -lt $scenes.Count; $w++) {
                Assert-Coverage ($rows[$w].role -ceq $role -and $rows[$w].world -ceq [string]($w+1) -and
                    $rows[$w].chapter -ceq [string]$chapters[$w] -and $rows[$w].scene -ceq $scenes[$w] -and
                    $rows[$w].departure -ceq $departures[$w]) "Route identity mismatch: $role world $($w+1)"
            }
            Get-CoverageStatus $rows
        }
    }
    Invoke-CoverageCheck 'boss-egress' 'Per-peer native-body/adjacent-room exit assertions for all ordinary bosses' {
        if ($route -eq 'BossRush') { return 'UNCOVERED' }
        Invoke-CoveragePeers {
            param($role)
            $rows = @(Read-CoverageTable "$role/boss-egress.tsv" "role`tfloor`tsource`tsourceBase`ttarget`ttargetBase`tstatus`tstartBody`tendBody`tdetail")
            Assert-Coverage ($rows.Count -le $scenes.Count) "Extra boss exit rows: $role"
            for ($w=0; $w -lt $rows.Count; $w++) {
                $r=$rows[$w]
                Assert-Coverage ($r.role -ceq $role -and $r.floor -ceq [string]($w+1) -and $r.source -and $r.target -and
                    $r.sourceBase -and $r.targetBase -and $r.startBody -and $r.endBody) "Boss exit identity missing: $role"
                if ($scenes[$w] -eq 'tt_cathedral') { Assert-Coverage ($r.source -ceq 'OldBulletKing_Room_01') "Missing Old King in cathedral: $role" }
            }
            if ($rows.Count -lt $scenes.Count) { $rows += [pscustomobject]@{status='UNCOVERED'} }
            Get-CoverageStatus $rows
        }
    }
    Invoke-CoverageCheck 'bossrush-native-payment' 'Native payment only; diagnostic bypass is never payment acceptance' {
        if ($route -ne 'BossRush' -or $receipt.bossRushSkipPayment) { return 'UNCOVERED' }
        Invoke-CoveragePeers {
            param($role)
            Assert-Coverage ((Read-CoverageText "$role/bossrush-payment.txt").Trim() -ceq 'NATIVE') 'Missing native Boss Rush payment'
            'PASS'
        }
    }
    Invoke-CoverageCheck 'bossrush-route' 'Native boarding, every generated boss room, nonterminal egress, host native victory and every peer accepted victory settlement; payment assessed separately' {
        if ($route -ne 'BossRush') { return 'UNCOVERED' }
        $peerRooms = @{}
        Invoke-CoveragePeers {
            param($role)
            $combat = Read-CoverageJson "$role/combat-result.json"
            foreach ($flag in @('bossRushCoveragePassed','bossRushSettlementVictory')) {
                Assert-Coverage ($combat[$flag] -is [bool] -and $combat[$flag]) "Missing native Boss Rush completion: $flag"
            }
            Assert-Coverage ($combat.nativeVictory -is [bool]) 'Missing/invalid native victory observation'
            # The frozen probe sets the settlement flag only after its role-aware terminal guard.
            Assert-Coverage ($role -cne 'A' -or $combat.nativeVictory) 'Missing host native Boss Rush victory'
            $entry = if ($receipt.bossRushSkipPayment) {
                'PASS native selection, diagnostic payment bypass, party boarding; no direct loader or departure calls'
            } else { 'PASS native selection, host payment, party boarding; no direct loader or departure calls' }
            $payment = if ($receipt.bossRushSkipPayment) { 'DIAGNOSTIC_BYPASS' } else { 'NATIVE' }
            Assert-Coverage ((Read-CoverageText "$role/bossrush-entry.txt").Trim() -ceq $entry) 'Missing native Boss Rush entry'
            Assert-Coverage ((Read-CoverageText "$role/bossrush-payment.txt").Trim() -ceq $payment) 'Boss Rush payment mode mismatch'
            $rooms = @(Read-CoverageTable "$role/bossrush-bosses.tsv" "role`tworld`troom`troomBase`tterminal`tstatus")
            $seenRooms = @{}; $worlds = @{}; $expectedExits = @{}; $terminalCount = 0
            foreach ($r in $rooms) {
                $key = "$($r.world):$($r.room):$($r.roomBase)"
                Assert-Coverage ($r.role -ceq $role -and $r.world -cmatch '^[1-5]$' -and $r.room -and $r.roomBase -and
                    $r.terminal -cin @('True','False') -and -not $seenRooms.ContainsKey($key)) 'Invalid or duplicate Boss Rush room identity'
                $seenRooms[$key]=$r.terminal; $worlds[$r.world]=$true
                if ($r.terminal -ceq 'True') {
                    Assert-Coverage ($r.world -ceq '5') 'Premature Boss Rush terminal room'
                    $terminalCount++
                } else { $expectedExits[$key]=$true }
            }
            Assert-Coverage ($worlds.Count -eq 5 -and $rooms.Count -gt 5 -and $rooms.Count -eq $combat.bossRooms -and
                $terminalCount -eq 1 -and @($rooms | Where-Object world -CEQ '5').Count -eq 1) 'Incomplete Boss Rush room manifest'
            $signature = @($seenRooms.Keys | Sort-Object | ForEach-Object { "$_=$($seenRooms[$_])" }) -join '|'
            if ($peerRooms.Count) { Assert-Coverage ($signature -ceq $peerRooms.signature) 'Boss Rush room manifest differs between peers' }
            else { $peerRooms.signature=$signature }
            $exits = @(Read-CoverageTable "$role/boss-egress.tsv" "role`tfloor`tsource`tsourceBase`ttarget`ttargetBase`tstatus`tstartBody`tendBody`tdetail")
            $seenExits = @{}
            foreach ($r in $exits) {
                $key = "$($r.floor):$($r.source):$($r.sourceBase)"
                Assert-Coverage ($r.role -ceq $role -and $expectedExits.ContainsKey($key) -and -not $seenExits.ContainsKey($key) -and
                    $r.target -and $r.targetBase -and $r.startBody -and $r.endBody) 'Invalid or duplicate Boss Rush egress'
                $seenExits[$key]=$true
            }
            $rows = @($rooms) + @($exits)
            if ($seenExits.Count -ne $expectedExits.Count) { $rows += [pscustomobject]@{status='UNCOVERED'} }
            Get-CoverageStatus $rows
        }
    }
    Invoke-CoverageCheck 'fireplace' 'Native barrel motion, extinguish, switch and same-floor secret passage assertions' {
        Invoke-CoveragePeers {
            param($role)
            $rows=@(Read-CoverageTable "$role/fireplace-route.tsv" "role`tcase`tstatus`tdetail")
            $cases=@('barrel-motion','fire-extinguished','switch','secret-passage')
            Assert-Coverage ($rows.Count -eq 4 -and (@($rows.case | Sort-Object -Unique).Count -eq 4)) "Fireplace cases missing/duplicated: $role"
            foreach ($r in $rows) { Assert-Coverage ($r.role -ceq $role -and $r.case -cin $cases) "Wrong fireplace case/peer: $role" }
            Get-CoverageStatus $rows
        }
    }
    Invoke-CoverageCheck 'pedestals' 'Per-peer natural pedestal display, native interaction, one receipt and retained inventory assertions' {
        Invoke-CoveragePeers {
            param($role)
            $rows=@(Read-CoverageTable "$role/pedestal-route.tsv" "role`tworld`tnet`titem`tvariant`towner`tstatus`tdetail")
            $ids=@{}; $worlds=@{}
            $owner = [guid]::new(('00000000-0000-0000-0000-{0:d12}' -f (1+[Array]::IndexOf($roles,$role))))
            foreach ($r in $rows) {
                Assert-Coverage ($r.role -ceq $role -and $r.world -cmatch '^[1-7]$' -and [int]$r.world -le $scenes.Count) "Invalid pedestal world/peer: $role"
                $worlds[$r.world]=$true
                if ($r.status -eq 'PASS') {
                    $key="$($r.world):$($r.net)"
                    Assert-Coverage ($r.net -cmatch '^[1-9]\d*$' -and $r.item -cmatch '^\d+$' -and
                        $r.variant -cmatch '^[1-9]\d*$' -and [int]$r.variant -le 255 -and
                        [guid]::new($r.owner) -eq $owner -and -not $ids.ContainsKey($key)) "Invalid/duplicate pedestal identity: $role"
                    $ids[$key]=$true
                }
            }
            if ($worlds.Count -ne $scenes.Count) { $rows += [pscustomobject]@{status='UNCOVERED'} }
            Get-CoverageStatus $rows
        }
    }
    Invoke-CoverageCheck 'f2-combat-rescues' 'Host and client each downed and rescued during a live second-floor boss, then hit a living boss' {
        Test-CoopRescues @('f2-host-incombat','f2-client-incombat')
    }
    Invoke-CoverageCheck 'f1-postboss-rescue' 'Host remains down through first-floor boss clear and is rescued by client' {
        Test-CoopRescues @('f1-host-postboss')
    }
    Invoke-CoverageCheck 'f3-postboss-rescue' 'Client remains down through third-floor boss clear and is rescued by host' {
        Test-CoopRescues @('f3-client-postboss')
    }
    Invoke-CoverageCheck 'f1-pedestal-sharing' 'Arrival-elevator equipment shared in opposite directions; recipient grant and unchanged sender inventory' {
        if ($roles.Count -ne 2) { return 'UNCOVERED' }
        $sources=@{}
        Invoke-CoveragePeers {
            param($role)
            $rows=@(Read-CoverageTable "$role/coop-sharing.tsv" "role`tcase`tworld`tnet`titem`tsender`trecipient`tshared`tclaimed`tretired`tsenderUnchanged`tstatus`tdetail")
            $seen=@{}; $nets=@{}
            foreach ($r in $rows) {
                Assert-Coverage ($r.role -ceq $role -and $r.case -cin @('f1-host-to-client','f1-client-to-host') -and
                    -not $seen.ContainsKey($r.case)) 'Invalid sharing peer or duplicate case'
                $seen[$r.case]=$true
                if ($r.status -cne 'PASS') { continue }
                $sender=if($r.case -eq 'f1-host-to-client'){0}else{1}
                Assert-Coverage ($r.world -ceq '1' -and $r.net -cmatch '^[1-9]\d*$' -and $r.item -cmatch '^\d+$' -and
                    -not $nets.ContainsKey($r.net) -and $r.sender -ceq $sender.ToString() -and $r.recipient -ceq (1-$sender).ToString() -and
                    $r.shared -ceq 'True' -and $r.claimed -ceq 'True' -and $r.retired -ceq 'True' -and
                    $r.senderUnchanged -ceq 'True') 'Incomplete sharing identity or native acquisition evidence'
                $nets[$r.net]=$true
                $key="$($r.net):$($r.item)"
                if ($sources.ContainsKey($r.case)) { Assert-Coverage ($sources[$r.case] -ceq $key) 'Sharing source differs between peers' }
                else { $sources[$r.case]=$key }
            }
            if ($seen.Count -ne 2) { $rows += [pscustomobject]@{status='UNCOVERED'} }
            Get-CoverageStatus $rows
        }
    }
    Invoke-CoverageCheck 'water-fixture' 'Controlled elevator-area native barrel motion, water and extinguishing; not natural fireplace passage' {
        $ids=@{}
        Invoke-CoveragePeers {
            param($role)
            $launch=Read-CoverageJson "$role/launch.json"
            if ('-etgm-real-water-fixture' -cnotin $launch.arguments) { return 'UNCOVERED' }
            $rows=@(Read-CoverageTable "$role/water-fixture.tsv" "role`tworld`tactor`tid`tbaseline`tmoved`tanimated`twater`ttargetOut`tcontrolBurning`tcontrolWet`tdistance`tstatus`tdetail")
            Assert-Coverage ($rows.Count -eq 1 -and $rows[0].role -ceq $role) 'Invalid water fixture rows'
            $r=$rows[0]
            if ($r.status -ceq 'PASS') {
                $distance=[float]::Parse($r.distance,[Globalization.CultureInfo]::InvariantCulture)
                Assert-Coverage ($r.world -ceq '1' -and $r.actor -ceq 'A' -and $r.id -cmatch '^-?[1-9]\d*$' -and
                    $r.baseline -ceq 'True' -and $r.moved -ceq 'True' -and $r.animated -ceq 'True' -and $r.water -ceq 'True' -and
                    $r.targetOut -ceq 'True' -and $r.controlBurning -ceq 'True' -and $r.controlWet -ceq 'False' -and
                    [float]::IsFinite($distance) -and $distance -ge .5) 'Incomplete water fixture motion or dry burning control'
                $ids[$r.id]=$true
                Assert-Coverage ($ids.Count -eq 1) 'Barrel identity differs between peers'
            }
            Get-CoverageStatus $rows
        }
    }
)
$mapping = @{
    'normal-route'=@('END-02')
    'boss-egress'=@('END-02')
    'bossrush-route'=@('END-02')
    'fireplace'=@('LOG1004-02')
    'pedestals'=@('LOG1005-04')
    'run-completion'=@('FINAL-01')
    'f2-combat-rescues'=@('LOG1005-06')
    'f1-postboss-rescue'=@('LOG1005-07')
    'f3-postboss-rescue'=@('LOG1005-08')
    'f1-pedestal-sharing'=@('LOG1005-09')
    'water-fixture'=@('LOG1005-10')
}
foreach ($task in $tasks) {
    $task.checks=@($checks | Where-Object { $task.id -in $mapping[$_.id] } | ForEach-Object { $_.id })
    if (@($checks | Where-Object { $_.id -in $task.checks -and $_.status -eq 'FAIL' }).Count) { $task.status='FAIL' }
    # None of these narrow validators covers a whole task's adversarial/recovery criteria.
    if ($task.id -eq 'SAFE-01') { $task.remaining='Research stopped by user; retained as unproven, not a live-launch precondition.' }
}
$report=[ordered]@{
    schemaVersion=2; run=$Run; route=$route; roles=$roles; nativeRunLaunched=$live; outerStatus=$receipt.status;
    analyzer=@{path=$PSCommandPath; sha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash};
    productHash=$receipt.productHash; fixtureHash=$receipt.fixtureHash; identity=$identity;
    fullAcceptancePassed=$false; status=$(if ($receipt.status -eq 'FAIL' -or $identity.status -eq 'FAIL' -or @($checks | Where-Object status -eq 'FAIL').Count) {'FAIL'} else {'UNCOVERED'});
    checks=$checks; tasks=$tasks; evidence=$observed; auditReview=$auditReview;
    ledgerCounts=@{total=$tasks.Count; closed=@($tasks | Where-Object ledgerClosed).Count; open=@($tasks | Where-Object { -not $_.ledgerClosed }).Count};
    limits=@('Task PASS requires every original criterion, not only the supported narrow checks.',
        'PASS rows are recorded probe assertions, not independent screenshot/collider or loaded-module verification.',
        'Boss Rush clients require the recorded accepted victory settlement, not a local native ending callback; host native victory remains mandatory.',
        'Generic route or pedestal failures do not establish a particular loading, revival, mastery-reward or NPC defect.',
        'No inferred network loss, frame-time, NPC, visual-effect, recovery or ABBA coverage.',
        'Compile-only evidence cannot establish runtime coverage; SAFE-01 remains stopped and unproven.')
}
if ($auditReview.status -eq 'INVALID') { $report.status='FAIL' }
$report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $reportRoot 'fullrun-coverage.json') -Encoding utf8
$md=[Collections.Generic.List[string]]::new()
$md.Add('# FullRun Coverage')
$md.Add('')
$md.Add("Overall: **$($report.status)**. Whole-task acceptance: **not achieved**.")
$md.Add("Route: $route. Expected peers: $($roles -join ', '). Native run launched: $live.")
$md.Add("Identity: $($identity.status). $($identity.detail)")
$md.Add("Frozen ledger: $($report.ledgerCounts.total) tasks, $($report.ledgerCounts.closed) closed, $($report.ledgerCounts.open) open. Ledger closure is separate from this run's evidence.")
$md.Add("Planning audit: $($auditReview.status). $($auditReview.detail)")
$md.Add('')
$md.Add('| Check | Status | Scope |')
$md.Add('| --- | --- | --- |')
foreach ($check in $checks) { $md.Add("| $($check.id) | $($check.status) | $($check.scope) |") }
$md.Add('')
$md.Add('| Task | Frozen Ledger | This Run | Supporting Checks | Implementation Review | Planned Scenarios (Not Execution) |')
$md.Add('| --- | --- | --- | --- | --- | --- |')
foreach ($task in $tasks) { $md.Add("| $($task.id) | $($task.disposition) | $($task.status) | $($task.checks -join ', ') | $($task.implementationReview.implementation) | $($task.implementationReview.scenarios -join ', ') |") }
$md.Add('')
foreach ($limit in $report.limits) { $md.Add("- $limit") }
$md | Set-Content -LiteralPath (Join-Path $reportRoot 'fullrun-coverage.md') -Encoding utf8
Write-Output "FULLRUN-COVERAGE status=$($report.status) tasks=$($tasks.Count) complete=false"
