#requires -Version 7.0
# #245 lane-245-a1 offline harness: native-directory-level failure evidence.
# Runs without the game: synthetic A/B receipts, realplay.log, runner.log and done.txt are written
# under -Out, the shared helper is executed against them, the frozen fixtures are replayed, and the
# wrapper/fixture source is asserted to keep the frozen plan's invariants (timeout formula, throws,
# pump wiring, flat fields). Mutants of the helper must be rejected (non-zero exit).
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith('G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lane-245-a1\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Out must be an explicit fresh child of the main-tree evidence root build/lane-245-a1/.'
}
if (Test-Path -LiteralPath $Out) { throw 'Out must be a fresh directory.' }
$null = New-Item -ItemType Directory -Path $Out
$project = (Join-Path $PSScriptRoot '../../..')
$inputs = Join-Path $Out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$helperPath = Join-Path $PSScriptRoot '../../offline/World/FloorProgressionFailureEvidence.ps1'
. $helperPath
$fixtures = Join-Path $PSScriptRoot '../../fixtures/floor-progression-failure'
foreach ($name in @('room-walk-1010.log.txt', 'room-walk-1310.log.txt', 'fallback-1230.log.txt', 'README.md')) {
    Copy-Item -LiteralPath (Join-Path $fixtures $name) -Destination (Join-Path $inputs $name)
}

$failures = New-Object System.Collections.Generic.List[string]
function Assert-Check($condition, [string]$name) {
    if (-not $condition) { $failures.Add($name); Write-Host ('ASSERT-FAIL ' + $name) }
}
function Write-LinesFile([string]$path, [string[]]$lines) {
    $parent = [IO.Path]::GetDirectoryName($path)
    if (-not (Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent -Force }
    [IO.File]::WriteAllLines($path, $lines, [Text.UTF8Encoding]::new($false))
}
function Write-JsonFile([string]$path, $values) {
    Write-LinesFile $path @(($values | ConvertTo-Json -Depth 6))
}

# ---------------------------------------------------------------- scenario 1: fresh receipt wins
$s1 = Join-Path $inputs 'scenario-fresh'
Write-JsonFile (Join-Path $s1 'A/floor-progression.json') ([ordered]@{
    role = 'A'; status = 'FAIL'; failedFloor = 4
    failure = 'walk-timeout: kind=walk-room-deadline phase=boss-approach room=Connector_SpookyCatacomb_002'
    stage = 'floor 4 boss approach'; failureKind = 'walk-room-deadline'
    failurePhase = 'boss-approach'; failureRoom = 'Connector_SpookyCatacomb_002'
    failureElapsedMs = 75123; failureDeadlineSeconds = 75
})
Write-JsonFile (Join-Path $s1 'B/floor-progression.json') ([ordered]@{
    role = 'B'; status = 'INCOMPLETE'; failedFloor = 0; failure = ''; stage = 'floor 4 peer exchange'
})
Write-LinesFile (Join-Path $s1 'A/realplay.log') @(
    '640.00 COMBAT-ROOM floor=4 step=5 name=Hollow_Wizards_First_Rule_001 category=NORMAL',
    '650.00 COMBAT-ROOM floor=4 step=6 name=Connector_SpookyCatacomb_002 category=NORMAL',
    '751.20 COMBAT-WALK-FAILED reason=room-deadline room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001 goal=(84.5, 174.5) nearest=(59.5, 184.5) next=Hollow_Wizards_First_Rule_001 adjacency=2:Hollow_Wizards_First_Rule_001 door=IronWoodDoor(Clone)@(62.0, 185.0, 185.0) sealed=False',
    '751.30 COMBAT-WALK-STALL-RECOVER level=1 from=(170.0, 110.0) to=(168.5, 112.1) reason=no-gain stop=(168.5, 112.1)'
)
Write-LinesFile (Join-Path $s1 'B/realplay.log') @('1.00 PROGRESSION start role=B floors=5 seconds=180')
Write-LinesFile (Join-Path $s1 'runner.log') @(
    'RUN ' + $s1,
    'OWNED A PID=0',
    'OWNED B PID=0',
    'REJECTED PROBE_FAILED A: FAIL System.TimeoutException: Combat native room walk Connector_SpookyCatacomb_002'
)
Write-LinesFile (Join-Path $s1 'A/done.txt') @('FAIL System.TimeoutException: Combat native room walk Connector_SpookyCatacomb_002')
$e1 = Get-FloorProgressionFailureEvidence -NativeRun $s1 -Out $s1 -ChildExit 1 -RunnerLogPath (Join-Path $s1 'runner.log')
Assert-Check ($e1.class -eq 'WALK_TIMEOUT') 's1-class'
Assert-Check ($e1.kind -eq 'walk-room-deadline') 's1-kind'
Assert-Check ([int]$e1.failedFloor -eq 4) 's1-floor'
Assert-Check ($e1.phase -eq 'boss-approach') 's1-phase'
Assert-Check ($e1.room -eq 'Connector_SpookyCatacomb_002') 's1-room'
Assert-Check ($e1.target -eq 'Hollow_Wizards_First_Rule_001') 's1-target'
Assert-Check ($e1.goal -eq '(84.5, 174.5)') 's1-goal'
Assert-Check ([int]$e1.deadlineSeconds -eq 75) 's1-deadline'
Assert-Check ([int]$e1.elapsedMs -eq 75123) 's1-elapsed'
Assert-Check ($e1.source -eq 'receipt') 's1-source'
Assert-Check ($e1.route.Count -ge 2) 's1-route'
Assert-Check ($e1.route -contains 'Connector_SpookyCatacomb_002') 's1-route-room'
Assert-Check ($e1.peerStatus.Contains('A') -and $e1.peerStatus.Contains('B')) 's1-peers'
Assert-Check ([bool]$e1.peerStatus['B'].stale) 's1-peer-b-stale'
Assert-Check ($e1.lastPosition -eq '(168.5, 112.1)') 's1-last-position'

# ---------------------------------------------------------------- scenario 2: stale receipt loses
$s2 = Join-Path $inputs 'scenario-stale'
Write-JsonFile (Join-Path $s2 'A/floor-progression.json') ([ordered]@{
    role = 'A'; status = 'INCOMPLETE'; failedFloor = 0; failure = ''; stage = 'floor 2 peer exchange'
})
Write-LinesFile (Join-Path $s2 'A/realplay.log') @(
    '100.00 PROGRESSION-ENTER floor=4 role=A readyUtc=x',
    '905.00 COMBAT-WALK-FAILED reason=room-deadline room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001 goal=(84.5, 174.5) nearest=(59.5, 184.5) next=Hollow_Wizards_First_Rule_001 door=IronWoodDoor(Clone)@(62.0, 185.0, 185.0) sealed=False'
)
$e2 = Get-FloorProgressionFailureEvidence -NativeRun $s2 -Out $s2 -ChildExit 1 -RunnerLogPath (Join-Path $s2 'runner.log')
Assert-Check ($e2.class -eq 'WALK_TIMEOUT') 's2-class-from-log'
Assert-Check ($e2.source -ne 'receipt') 's2-stale-not-primary'
Assert-Check ([int]$e2.failedFloor -eq 4) 's2-floor-from-enter'
Assert-Check ($e2.missingSources -contains 'receipt-A:stale') 's2-stale-flagged'
Assert-Check ($e2.missingSources -contains 'runner-log:missing') 's2-runner-missing-flagged'

# ---------------------------------------------------------------- scenario 3: frozen fixtures
$fixtureCases = @(
    @{ name = '1010'; file = 'room-walk-1010.log.txt'; class = 'WALK_TIMEOUT'; kind = 'walk-room-deadline'; room = 'Connector_SpookyCatacomb_002'; target = '' },
    @{ name = '1310'; file = 'room-walk-1310.log.txt'; class = 'WALK_TIMEOUT'; kind = 'walk-room-deadline'; room = 'Connector_SpookyCatacomb_002'; target = '' },
    @{ name = '1230'; file = 'fallback-1230.log.txt'; class = 'WALK_TIMEOUT'; kind = 'walk-fallback-exhausted'; room = 'Gungeon_Joe_Trap_004'; target = 'Gungeon_Brent_Hub_02' }
)
$fixtureResults = @()
foreach ($case in $fixtureCases) {
    $dir = Join-Path $inputs ('fixture-' + $case.name)
    $null = New-Item -ItemType Directory -Path (Join-Path $dir 'A') -Force
    $text = [IO.File]::ReadAllLines((Join-Path $fixtures $case.file))
    Write-LinesFile (Join-Path $dir 'runner.log') $text
    $e = Get-FloorProgressionFailureEvidence -NativeRun $dir -Out $dir -ChildExit 1 -RunnerLogPath (Join-Path $dir 'runner.log')
    Assert-Check ($e.class -eq $case.class) ('s3-class-' + $case.name)
    Assert-Check ($e.kind -eq $case.kind) ('s3-kind-' + $case.name)
    Assert-Check ($e.room -eq $case.room) ('s3-room-' + $case.name)
    if ($case.target.Length -gt 0) { Assert-Check ($e.target -eq $case.target) ('s3-target-' + $case.name) }
    $fixtureResults += [ordered]@{ name = $case.name; file = $case.file; class = $e.class; kind = $e.kind; room = $e.room; target = $e.target }
}

# ---------------------------------------------------------------- scenario 4: negative controls
$barrier = Get-WalkFailureClass -Text 'System.TimeoutException: barrier-floor-4'
Assert-Check ($barrier.class -eq 'UNKNOWN') 's4-barrier-not-walk'
$runnerTimeout = Get-WalkFailureClass -Text 'TIMEDOUT A'
Assert-Check ($runnerTimeout.class -eq 'RUNNER_TIMEOUT') 's4-runner-timeout'
$frameStall = Get-WalkFailureClass -Text 'FRAME_HEARTBEAT_STALLED B'
Assert-Check ($frameStall.class -eq 'RUNNER_TIMEOUT') 's4-frame-stall-runner'
$roomClear = Get-WalkFailureClass -Text 'System.TimeoutException: Combat room did not clear Boss_Foyer'
Assert-Check ($roomClear.class -eq 'ROOM_CLEAR_TIMEOUT') 's4-room-clear'
$s4 = Join-Path $inputs 'scenario-bad-json'
Write-LinesFile (Join-Path $s4 'A/floor-progression.json') @('{ not json')
$e4 = Get-FloorProgressionFailureEvidence -NativeRun $s4 -Out $s4 -ChildExit 1 -RunnerLogPath (Join-Path $s4 'runner.log') -ErrorText 'Native runner exited 1'
Assert-Check ($e4.class -eq 'UNKNOWN') 's4-bad-json-unknown'
Assert-Check ($e4.missingSources -contains 'receipt-A:bad-json') 's4-bad-json-flagged'
Assert-Check ($e4.exceptionText -ne '') 's4-exception-text'
$s4b = Join-Path $inputs 'scenario-empty'
$e4b = Get-FloorProgressionFailureEvidence -NativeRun $s4b -Out $s4b -ChildExit 0 -RunnerLogPath (Join-Path $s4b 'runner.log')
Assert-Check ($e4b.class -eq 'UNKNOWN') 's4-empty-unknown'

# ---------------------------------------------------------------- scenario 5: source invariants
$wrapper = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../probes/test_floor_progression_native.ps1'))
$fpi = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../offline/World/RealPlayFloorProgressionInstance.cs'))
$combat = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../offline/Gameplay/RealPlayCombat.cs'))
Assert-Check ($wrapper.Contains('[Math]::Min(1800, [Math]::Max(360, ($Floors * $Seconds) + 180 + (2 * $FoyerDwell)))')) 's5-timeout-formula'
Assert-Check ($wrapper.Contains('failureEvidence = $null')) 's5-evidence-null'
Assert-Check ($wrapper.Contains('FloorProgressionFailureEvidence.ps1')) 's5-dot-source'
Assert-Check (([regex]::Matches($wrapper, 'Get-FloorProgressionFailureEvidence').Count) -ge 4) 's5-four-branches'
Assert-Check ($wrapper.Contains('if ($LASTEXITCODE -ne 0) {')) 's5-child-exit-branch'
Assert-Check ($wrapper.Contains('case-result.json') -and $wrapper.Contains('ConvertTo-Json -Depth 24')) 's5-case-result-kept'
Assert-Check ($fpi.Contains('yield return PumpProgression(WalkCombatRoute(')) 's5-approach-pump'
Assert-Check ($fpi.Contains('yield return PumpProgression(WalkCombatRoom(')) 's5-boss-room-pump'
Assert-Check ($fpi.Contains('yield return PumpProgression(WalkFullRunBossExitRoute(')) 's5-exit-route-pump'
Assert-Check ($fpi.Contains('yield return PumpProgression(ClearFloorProgression(')) 's5-clear-floor-pump'
Assert-Check ($fpi.Contains('catch (TimeoutException timeout)')) 's5-catch-timeout-only'
Assert-Check ($fpi.Contains('throw;')) 's5-pump-rethrows'
Assert-Check (-not $fpi.Contains('catch (TimeoutException) { }')) 's5-no-swallow-catch'
Assert-Check ($fpi.Contains('public string failureKind = "";')) 's5-flat-fields'
Assert-Check ($fpi.Contains('progressionFailureLastPosition')) 's5-last-position-field'
Assert-Check ($combat.Contains('+ 75f')) 's5-75s-unchanged'
Assert-Check ($combat.Contains('+ 180f')) 's5-180s-unchanged'
Assert-Check (-not $fpi.Contains('PROGRESSION-ROUTE')) 's5-optional-route-not-added'

# ---------------------------------------------------------------- scenario 6: helper mutants
$mutants = @(
    @{ name = 'm01-drop-walk-prefix'; old = 'if ($Text.Contains(''Combat native room walk '')) {'; new = 'if ($false) {' },
    @{ name = 'm02-drop-fallback-prefix'; old = 'if ($Text.Contains(''Combat walk fallback exhausted '')) {'; new = 'if ($false) {' },
    @{ name = 'm03-room-clear-wrong-class'; old = '$result.class = ''ROOM_CLEAR_TIMEOUT'''; new = '$result.class = ''WALK_TIMEOUT''' },
    @{ name = 'm04-deadline-zero'; old = '$evidence.deadlineSeconds = 75'; new = '$evidence.deadlineSeconds = 0' },
    @{ name = 'm05-drop-stale'; old = '$entry.stale = -not $fresh'; new = '$entry.stale = $false' },
    @{ name = 'm06-drop-room-key'; old = 'foreach ($key in @(''room'', ''target'', ''goal'', ''nearest'', ''next'', ''door'')) {'; new = 'foreach ($key in @(''target'', ''goal'', ''nearest'', ''next'', ''door'')) {' }
)
$helperText = [IO.File]::ReadAllText($helperPath)
$checkerPath = Join-Path $Out 'mutant-check.ps1'
Write-LinesFile $checkerPath @(
    'param([Parameter(Mandatory)][string]$Helper, [Parameter(Mandatory)][string]$Root)',
    '$ErrorActionPreference = ''Stop''',
    '. $Helper',
    '$script:fail = 0',
    'function Check($condition, [string]$name) { if (-not $condition) { Write-Output (''FAIL '' + $name); $script:fail++ } }',
    '$c = Get-WalkFailureClass -Text ''System.TimeoutException: Combat native room walk Connector_SpookyCatacomb_002''',
    'Check ($c.class -eq ''WALK_TIMEOUT'') ''walk-class''',
    'Check ($c.kind -eq ''walk-room-deadline'') ''walk-kind''',
    '$c = Get-WalkFailureClass -Text ''System.TimeoutException: Combat walk fallback exhausted room=Gungeon_Joe_Trap_004''',
    'Check ($c.kind -eq ''walk-fallback-exhausted'') ''fallback-kind''',
    '$c = Get-WalkFailureClass -Text ''System.TimeoutException: Combat room did not clear Boss''',
    'Check ($c.class -eq ''ROOM_CLEAR_TIMEOUT'') ''room-clear-class''',
    '$c = Get-WalkFailureClass -Text ''System.TimeoutException: barrier-floor-4''',
    'Check ($c.class -eq ''UNKNOWN'') ''barrier-not-walk''',
    '$pairs = ConvertFrom-FloorProgressionLine -Line ''640.0 COMBAT-WALK-FAILED reason=room-deadline room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001 goal=(84.5, 174.5) nearest=(59.5, 184.5) next=Hollow_Wizards_First_Rule_001 door=IronWoodDoor(Clone)@(62.0, 185.0, 185.0) sealed=False''',
    'Check ($pairs[''room''] -eq ''Connector_SpookyCatacomb_002'') ''room-parse''',
    'Check ($pairs[''goal''] -eq ''(84.5, 174.5)'') ''goal-parse''',
    'Check ($pairs[''door''] -eq ''IronWoodDoor(Clone)@(62.0, 185.0, 185.0)'') ''door-parse''',
    '$native = Join-Path $Root ''native''',
    '$null = New-Item -ItemType Directory -Path (Join-Path $native ''A'') -Force',
    '$null = New-Item -ItemType Directory -Path (Join-Path $native ''B'') -Force',
    '[IO.File]::WriteAllText((Join-Path $native ''A/floor-progression.json''), ''{"role":"A","status":"FAIL","failedFloor":4,"failure":"walk-timeout","stage":"floor 4 boss approach","failureKind":"walk-room-deadline","failurePhase":"boss-approach","failureRoom":"Connector_SpookyCatacomb_002","failureElapsedMs":75123,"failureDeadlineSeconds":75}'')',
    '[IO.File]::WriteAllText((Join-Path $native ''B/floor-progression.json''), ''{"role":"B","status":"INCOMPLETE","failedFloor":0,"failure":"","stage":"floor 4 peer exchange"}'')',
    '[IO.File]::WriteAllLines((Join-Path $native ''A/realplay.log''), @(''640.00 COMBAT-ROOM floor=4 step=6 name=Connector_SpookyCatacomb_002'', ''751.20 COMBAT-WALK-FAILED reason=room-deadline room=Connector_SpookyCatacomb_002 target=Hollow_Wizards_First_Rule_001 goal=(84.5, 174.5) door=IronWoodDoor(Clone)@(62.0, 185.0, 185.0) sealed=False''))',
    '[IO.File]::WriteAllText((Join-Path $Root ''runner.log''), ''REJECTED PROBE_FAILED A: FAIL System.TimeoutException: Combat native room walk Connector_SpookyCatacomb_002'')',
    '$e = Get-FloorProgressionFailureEvidence -NativeRun $native -Out $Root -ChildExit 1 -RunnerLogPath (Join-Path $Root ''runner.log'')',
    'Check ($e.class -eq ''WALK_TIMEOUT'') ''evidence-class''',
    'Check ($e.kind -eq ''walk-room-deadline'') ''evidence-kind''',
    'Check ([int]$e.failedFloor -eq 4) ''evidence-floor''',
    'Check ($e.phase -eq ''boss-approach'') ''evidence-phase''',
    'Check ($e.room -eq ''Connector_SpookyCatacomb_002'') ''evidence-room''',
    'Check ($e.target -eq ''Hollow_Wizards_First_Rule_001'') ''evidence-target''',
    'Check ($e.goal -eq ''(84.5, 174.5)'') ''evidence-goal''',
    'Check ([int]$e.deadlineSeconds -eq 75) ''evidence-deadline''',
    'Check ([int]$e.elapsedMs -eq 75123) ''evidence-elapsed''',
    'Check ([bool]$e.peerStatus[''B''].stale) ''evidence-stale-b''',
    'if ($script:fail -gt 0) { exit 1 }',
    'exit 0'
)
$pwsh = (Get-Process -Id $PID).Path
if ([string]::IsNullOrWhiteSpace($pwsh) -or -not (Test-Path -LiteralPath $pwsh)) { $pwsh = (Get-Command pwsh -ErrorAction Stop).Source }
$baselineRoot = Join-Path $Out 'mutants/baseline'
$null = New-Item -ItemType Directory -Path $baselineRoot -Force
& $pwsh -NoProfile -File $checkerPath -Helper $helperPath -Root $baselineRoot | Out-Host
$baselineExit = $LASTEXITCODE
Assert-Check ($baselineExit -eq 0) 's6-baseline-passes'
$mutantResults = @()
foreach ($mutation in $mutants) {
    if (-not $helperText.Contains($mutation.old)) { $failures.Add('s6-mutant-pattern-missing:' + $mutation.name); continue }
    $text = $helperText.Replace($mutation.old, $mutation.new)
    if ($text -eq $helperText) { $failures.Add('s6-mutant-no-change:' + $mutation.name); continue }
    $mutantPath = Join-Path $Out ('mutants/' + $mutation.name + '.ps1')
    [IO.File]::WriteAllText($mutantPath, $text, [Text.UTF8Encoding]::new($false))
    $root = Join-Path $Out ('mutants/' + $mutation.name + '-root')
    $null = New-Item -ItemType Directory -Path $root -Force
    & $pwsh -NoProfile -File $checkerPath -Helper $mutantPath -Root $root | Out-Host
    $exit = $LASTEXITCODE
    Assert-Check ($exit -ne 0) ('s6-mutant-rejected:' + $mutation.name)
    $mutantResults += [ordered]@{ name = $mutation.name; exitCode = $exit; rejected = ($exit -ne 0) }
}

# ---------------------------------------------------------------- summary
$summary = [ordered]@{
    schema = 1
    mode = 'FloorProgressionFailureEvidenceOffline'
    nativeUnityExecution = $false
    helper = $helperPath
    helperSha256 = (Get-FileHash -LiteralPath $helperPath).Hash
    fixtures = @($fixtureResults)
    mutants = @($mutantResults)
    failures = @($failures)
    passed = ($failures.Count -eq 0)
    completedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
}
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'summary.json') -Encoding utf8NoBOM
if ($failures.Count -gt 0) {
    Write-Host ('FAILED ' + $failures.Count + ' check(s); see ' + (Join-Path $Out 'summary.json'))
    exit 1
}
Write-Host ('PASS floor-progression failure evidence offline; summary=' + (Join-Path $Out 'summary.json'))
exit 0
