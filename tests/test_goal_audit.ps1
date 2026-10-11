param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
. (Join-Path $PSScriptRoot 'GoalAudit.ps1')
$project = Split-Path -Parent $PSScriptRoot
$json = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'goal-audit.json') -Raw
$fixture = Join-Path $PSScriptRoot 'fixtures/legacy-goal-20261008'
$goal = Get-Content -LiteralPath (Join-Path $fixture 'GOAL.md') -Raw
$fixtureManifest = Get-Content -LiteralPath (Join-Path $fixture 'manifest.json') -Raw | ConvertFrom-Json
$matches = [regex]::Matches($goal, '(?m)^- \[([ xX])\] \*\*((?:LOG\d{4}|SAFE|WORLD|VIS|NPC|PERF|NET|END|FINAL)-\d{2})')
$ids = @($matches | ForEach-Object { $_.Groups[2].Value })
$closed = @($matches | Where-Object { $_.Groups[1].Value -ne ' ' } | ForEach-Object { $_.Groups[2].Value })
$checks = 0
function Assert([bool]$Condition, [string]$Reason) {
    if (-not $Condition) { throw "FAIL: $Reason" }
    $script:checks++
}
$audit = Get-GoalAudit -Json $json -TaskIds $ids -ClosedTaskIds $closed
Assert (($audit.tasks.id -join ',') -ceq ($ids -join ',')) 'All 83 rows retain ledger order'
Assert (@($audit.tasks | Where-Object implementation -eq 'ACCEPTED').Count -eq $closed.Count) 'Closure alignment'
$archiveName = 'GOAL_HISTORY_2026-10-06_before_priority_cleanup.md'
$archivePath = Join-Path $fixture $archiveName
Assert ((Get-FileHash -LiteralPath $archivePath).Hash -ceq '3FE4E9B4B9523339A3B9F93632B0994CE500FEDA9654C578559E59F3F23019E7') 'Original criteria archive preserved'
$archivedIds = @([regex]::Matches([IO.File]::ReadAllText($archivePath),
    '(?m)^- \[([ xX])\] \*\*((?:LOG\d{4}|SAFE|WORLD|VIS|NPC|PERF|NET|END|FINAL)-\d{2})') |
    ForEach-Object { $_.Groups[2].Value })
Assert (($ids -join ',') -ceq ($archivedIds -join ',')) 'Cleanup retains all original IDs and order'
Assert ($goal.Contains("]($archiveName)")) 'Current ledger links detailed criteria'
foreach ($id in @('LOG1003-01','LOG1002-01','LOG1005-04')) {
    $row = $audit.tasks | Where-Object id -eq $id
    Assert ($id -cin $closed -and $row.nextCheck.StartsWith('No acceptance retest requested')) "User acceptance retained: $id"
}
foreach ($path in @($audit.tasks.evidence | Select-Object -Unique)) {
    $evidenceRoot = if ($path.StartsWith('docs/')) { $fixture } else { $project }
    $evidencePath = Join-Path $evidenceRoot $path
    Assert (Test-Path -LiteralPath $evidencePath -PathType Leaf) "Missing evidence: $path"
    if ($evidenceRoot -eq $fixture) {
        $records = @($fixtureManifest.inputs | Where-Object path -CEQ $path)
        Assert ($records.Count -eq 1 -and
            (Get-FileHash -LiteralPath $evidencePath).Hash -ceq $records[0].sha256) "Frozen evidence identity: $path"
    }
}
foreach ($mutation in @(
    @{name='missing task'; change={param($a) $a.tasks=@($a.tasks | Select-Object -Skip 1)}},
    @{name='duplicate task'; change={param($a) $a.tasks+=@($a.tasks[0])}},
    @{name='unknown task'; change={param($a) $a.tasks[0].id='LOG1003-99'}},
    @{name='wrong schema'; change={param($a) $a.schemaVersion=2}},
    @{name='bad hash'; change={param($a) $a.reviewedProductHash='unverified'}},
    @{name='fake pass'; change={param($a) $a.tasks[0].implementation='PASS'}},
    @{name='false closure'; change={param($a) ($a.tasks | Where-Object implementation -ne 'ACCEPTED' | Select-Object -First 1).implementation='ACCEPTED'}},
    @{name='false reopening'; change={param($a) ($a.tasks | Where-Object implementation -eq 'ACCEPTED' | Select-Object -First 1).implementation='PARTIAL'}},
    @{name='missing scenario'; change={param($a) $a.tasks[0].scenarios=@()}},
    @{name='unknown scenario'; change={param($a) $a.tasks[0].scenarios=@('BOSS_RUSH')}},
    @{name='duplicate scenario'; change={param($a) $a.scenarios+=@($a.scenarios[0])}},
    @{name='duplicate assignment'; change={param($a) $a.tasks[0].scenarios=@('HUD_INPUT','HUD_INPUT')}},
    @{name='fake execution'; change={param($a) $a.scenarios[0].readiness='PASS'}},
    @{name='no basis'; change={param($a) $a.tasks[0].basis=''}},
    @{name='no next check'; change={param($a) $a.tasks[0].nextCheck=''}},
    @{name='no evidence'; change={param($a) $a.tasks[0].evidence=@()}},
    @{name='null evidence'; change={param($a) $a.tasks[0].evidence=$null}},
    @{name='null scenarios'; change={param($a) $a.tasks[0].scenarios=$null}},
    @{name='scalar evidence'; change={param($a) $a.tasks[0].evidence='src/EtgMultiplayerClock.cs'}},
    @{name='scalar scenarios'; change={param($a) $a.tasks[0].scenarios='HUD_INPUT'}},
    @{name='null scenario registry'; change={param($a) $a.scenarios=$null}},
    @{name='null task registry'; change={param($a) $a.tasks=$null}},
    @{name='escape evidence'; change={param($a) $a.tasks[0].evidence=@('src/../outside.cs')}},
    @{name='resume isolation'; change={param($a) ($a.tasks | Where-Object id -eq 'SAFE-01').implementation='PARTIAL'}},
    @{name='stop active work'; change={param($a) $a.tasks[0].implementation='STOPPED'}},
    @{name='isolation launch gate'; change={param($a) $a.tasks[0].scenarios=@('STOPPED')}}
)) {
    $bad = ConvertFrom-Json -InputObject $json -AsHashtable
    & $mutation.change $bad
    $rejected = $false
    try { $null = Get-GoalAudit -Json ($bad | ConvertTo-Json -Depth 12) -TaskIds $ids -ClosedTaskIds $closed }
    catch { $rejected = $true }
    Assert $rejected $mutation.name
}
$rejected=$false
try { $null=Get-GoalAudit -Json $json -TaskIds @($ids | Select-Object -Skip 1) -ClosedTaskIds $closed }
catch { $rejected=$true }
Assert $rejected 'Truncated ledger rejected'
[pscustomobject]@{status='PASS'; checks=$checks; tasks=$audit.tasks.Count; closed=$closed.Count;
    nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false}
