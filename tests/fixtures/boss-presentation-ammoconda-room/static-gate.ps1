#Requires -Version 7.0
# One-off static compliance gate for a named boss fixture (issue 85).
# Scans ONLY the fixture-local driverFiles: direct-spawn / warp shortcuts must not exist there.
param([string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path, [string]$Out = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$fixtureDir = $PSScriptRoot
$id = Split-Path -Leaf $fixtureDir
$config = Get-Content -LiteralPath (Join-Path $fixtureDir 'fixture.json') -Raw | ConvertFrom-Json
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{name=$Name;pass=$Pass;detail=$Detail})
    if (-not $Pass) { $failed.Add($Name) }
}
Check 'test-id-matches-directory' ($config.testId -eq $id) ("fixture=" + $config.testId + " dir=" + $id)
Check 'mode-native-elevator' ($config.mode -eq 'native-elevator-direct-boss-room') ([string]$config.mode)
Check 'target-floor-native' ([int]$config.targetFloor -ge 1 -and [int]$config.targetFloor -le 5) ([string]$config.targetFloor)
$driverFiles = @($config.driverFiles)
Check 'driver-files-declared' ($driverFiles.Count -gt 0) ("count=" + $driverFiles.Count)
Check 'legacy-direct-spawn-driver-excluded' (-not ($driverFiles -match 'RealPlayBossPresentationAmmocondaCase')) ($driverFiles -join ',')
$forbidden = 'AIActor\.Spawn|WarpToPoint|Teleport'
foreach ($relative in $driverFiles) {
    $path = [IO.Path]::GetFullPath((Join-Path $root $relative))
    Check ('driver-file-exists:' + $relative) (Test-Path -LiteralPath $path)
    if (-not (Test-Path -LiteralPath $path)) { continue }
    $text = [IO.File]::ReadAllText($path)
    $hit = [regex]::Matches($text, $forbidden)
    Check ('no-direct-transport:' + $relative) ($hit.Count -eq 0) ("hits=" + $hit.Count)
}
$wrapper = [IO.File]::ReadAllText((Join-Path $fixtureDir 'run.ps1'))
Check 'wrapper-binds-fixture-floor' ($wrapper.Contains('BossRoomTargetFloor = [int]$config.targetFloor')) 'run.ps1:26'
Check 'wrapper-binds-room-name' ($wrapper.Contains('BossPresentationFixtureRoomName = $config.expectedRoom.name')) 'run.ps1:34'
Check 'wrapper-native-mode' ($wrapper.Contains("BossRoomMode = 'native'")) 'run.ps1:28'
Check 'wrapper-forces-mode' ($wrapper.Contains('if ($config.mode -ne ''native-elevator-direct-boss-room'') { throw ''Native elevator transport required.'' }')) 'run.ps1:15'
Check 'wrapper-preview-boundary' ($wrapper.Contains('transport=descend:warp-elevator') -and $wrapper.Contains('floorProgressionSwitches=(none)') -and $wrapper.Contains('normal-room-combat=false') -and $wrapper.Contains('characterAttack=unchanged')) 'preview'
Check 'wrapper-candidate-sha-from-product' ($wrapper.Contains('(Get-FileHash -LiteralPath $productFull -Algorithm SHA256)') -and $wrapper.Contains('$env:ETGM_CANDIDATE_SHA = $productSha')) 'identity'
$observer = [IO.File]::ReadAllText((Join-Path $fixtureDir ('RealPlayBossPresentation' + $config.bossType + '.cs')))
Check 'observer-default-incomplete' (-not $observer.Contains('status = "PASS"')) 'no auto PASS'
Check 'observer-reads-replica-parts' ($observer.Contains('replicaBodyFrames') -and $observer.Contains('bashelliskDeathStreams')) 'read-only product channels'
# Driver must really compile (csc, C# 5, real Managed references) before any native window.
# #318: the two sub-gates now run inside the caller's Out (Out/compile-gate, Out/selfcheck) and
# their own result files and raw stdout/stderr stay there. They are still executed exactly once
# each by the real scripts; this gate neither reuses an older receipt nor re-runs them later.
$gateRoot = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path ([IO.Path]::GetTempPath()) ('etgm-85-static-gate-' + [Guid]::NewGuid().ToString('N')) }
$null = New-Item -ItemType Directory -Path $gateRoot -Force
$compileDir = Join-Path $gateRoot 'compile-gate'
$selfDir = Join-Path $gateRoot 'selfcheck'
if (Test-Path -LiteralPath $compileDir) { throw 'INVALID(static-gate:compile-gate-output-exists)' }
if (Test-Path -LiteralPath $selfDir) { throw 'INVALID(static-gate:selfcheck-output-exists)' }
$compileExit = 127
try {
    & (Join-Path $fixtureDir 'compile-gate.ps1') -Root $root -Out $compileDir `
        1> (Join-Path $gateRoot 'compile-gate.stdout.txt') 2> (Join-Path $gateRoot 'compile-gate.stderr.txt')
    $compileExit = $LASTEXITCODE
} catch { $compileExit = 127 }
$compileJson = $null
if (Test-Path -LiteralPath (Join-Path $compileDir 'compile-gate.json')) { $compileJson = Get-Content -LiteralPath (Join-Path $compileDir 'compile-gate.json') -Raw | ConvertFrom-Json }
$compileErrorCount = '?'
if ($null -ne $compileJson) { $compileErrorCount = [string]$compileJson.errorCS }
Check 'driver-compiles-offline' ($compileExit -eq 0 -and $null -ne $compileJson -and $compileJson.status -eq 'PASS' -and $compileJson.errorCS -eq 0) ('cscExit=' + $compileExit + ' errorCS=' + $compileErrorCount + ' out=' + $compileDir)
# Drift guard: every harness member the observer consumes must still exist in the real harness.
$harness = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayBossPresentationFixture.cs'))
$probe = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayProbe.cs'))
$required = [ordered]@{ 'Field<T>'='private T Field<T>(string name)'; 'role'=', role;'; 'BossFixtureMemberValue'='private object BossFixtureMemberValue(object target, string name)'; 'BossFixtureLogBoth'='private void BossFixtureLogBoth(string line)'; 'BossFixtureFindBoss'='private AIActor BossFixtureFindBoss(RoomHandler room)'; 'BossFixtureFindReplicaBoss'='private AIActor BossFixtureFindReplicaBoss()'; 'BossFixtureBarVisible'='private bool BossFixtureBarVisible()'; 'BossFixtureIntroSeen'='private bool BossFixtureIntroSeen'; 'BossFixtureClientPhases'='BossFixtureClientPhases'; 'RegisterBossPresentationFixture'='private static void RegisterBossPresentationFixture(' }
foreach ($name in $required.Keys) {
    $needle = $required[$name]
    $present = $probe.Contains($needle) -or $harness.Contains($needle)
    Check ('harness-api:' + $name) $present $needle
}
# Auto-derived: every harness name the stub declares must still exist in the real harness,
# so a rename on either side fails here instead of inside a native window.
$stubText = [IO.File]::ReadAllText((Join-Path $fixtureDir 'compile-gate-harness-api.cs.txt'))
$autoNames = @([regex]::Matches($stubText, '\bBossFixture[A-Za-z0-9_]*|\bBossPresentationFixture(?:Identity|Observation)\b|\bRegisterBossPresentationFixture\b|\bField\b') | ForEach-Object { $_.Value } | Sort-Object -Unique)
$realHarness = $harness + [Environment]::NewLine + $probe
foreach ($name in $autoNames) {
    $pattern = '\b' + [regex]::Escape($name) + '\b'
    $present = [regex]::IsMatch($realHarness, $pattern)
    Check ('harness-api-derived:' + $name) $present $name
}
# The observation state machine must produce real values from a synthetic frame sequence, and its
# negative controls must report the missing input instead of a silent zero.
$selfExit = 127
$selfStatus = '?'
try {
    & (Join-Path $fixtureDir 'selfcheck.ps1') -Root $root -Out $selfDir `
        1> (Join-Path $gateRoot 'selfcheck.stdout.txt') 2> (Join-Path $gateRoot 'selfcheck.stderr.txt')
    $selfExit = $LASTEXITCODE
} catch { $selfExit = 127 }
if (Test-Path -LiteralPath (Join-Path $selfDir 'selfcheck.json')) { $selfStatus = (Get-Content -LiteralPath (Join-Path $selfDir 'selfcheck.json') -Raw | ConvertFrom-Json).status }
Check 'observer-selfcheck' ($selfExit -eq 0 -and $selfStatus -eq 'PASS') ('exit=' + $selfExit + ' status=' + $selfStatus + ' out=' + $selfDir)
# M3c/M3c2/M3c3 all closed with `closeReason=MISSING(close)` because a coroutine still running at
# process exit never reaches its own `finally`. The meter must therefore own a teardown hook, and
# the hook must be idempotent so a window cannot publish two summaries.
$driverText = [IO.File]::ReadAllText((Join-Path $fixtureDir 'RealPlayBossPresentationBashellisk.cs'))
$sharedText = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayBossPresentationFixture.cs'))
Check 'teardown-hook-registered' ($driverText.Contains('FinalizeBashelliskObservation();')) 'the meter registers a teardown hook with the shared fixture'
Check 'teardown-hook-implemented' ($driverText.Contains('internal void FinalizeBashelliskObservation()')) 'the meter implements the hook'
Check 'teardown-hook-guarded-by-start' ($driverText.Contains('if (!BashelliskStarted) return;')) 'a run that never started the meter publishes nothing'
Check 'summary-is-idempotent' ($driverText.Contains('if (BashelliskSummarized) return;')) 'loop exit and teardown cannot publish two summaries'
Check 'fixture-runs-hook-before-final-snapshot' ($sharedText.IndexOf('BossFixtureFinalizeObserver();') -lt $sharedText.IndexOf('BossFixturePublishSnapshot("teardown", true)')) 'the shared fixture closes the meter before the final snapshot'
Check 'teardown-hook-negative-control' (-not ($driverText.Contains('BashelliskSummarized = false'))) 'the summary flag is one-way'
# #318 jammed-replica-body-parts: the opt-in switch path itself is a gate, not a convention.
Check 'jam-hooks-opt-in-host-only' ($driverText.Contains('ETGM_BOSS_FORCE_JAMMED') -and $driverText.Contains('ETGM_BOSS_JAMMED_PARTS_TRACE') -and $driverText.Contains('string.Equals(roleText, BashelliskJamBind.HostRole')) 'both switches default off; B never installs an assignment hook'
Check 'jam-hooks-install-at-registration' ($driverText.IndexOf('InstallBashelliskJammedPartsHooks();') -lt $driverText.IndexOf('RegisterBossPresentationFixture(new BossPresentationFixtureIdentity')) 'hooks install before pin/flow/native generation'
Check 'jam-hooks-no-late-room-guard' (-not ($driverText.Contains('BashelliskJamBoundRoom = BossFixtureRoom'))) 'the late BossFixtureRoom guard is not used'
Check 'jam-teardown-unpatches-before-start-guard' ($driverText.IndexOf('UninstallBashelliskJammedPartsHooks();') -lt $driverText.IndexOf('if (!BashelliskStarted) return;')) 'a window that never started still unpatches'
Check 'jam-no-direct-become-or-check-call' (-not ($driverText.Contains('actor.BecomeBlackPhantom()') -or $driverText.Contains('CheckForBlackPhantomness()'))) 'the fixture never calls the product-owned native entry points'
$wrapperText = [IO.File]::ReadAllText((Join-Path $fixtureDir 'run.ps1'))
Check 'wrapper-jam-switches-declared' ($wrapperText.Contains('[switch]$ForceBlackPhantom') -and $wrapperText.Contains('[switch]$JammedPartsTrace')) 'run.ps1 declares both switches'
Check 'wrapper-jam-env-restored' ($wrapperText.Contains('$savedForceJammed = $env:ETGM_BOSS_FORCE_JAMMED') -and $wrapperText.Contains('Remove-Item Env:ETGM_BOSS_FORCE_JAMMED')) 'the parent environment is restored even when the preflight throws'
$result = [ordered]@{schema=1;status=$(if($failed.Count){'FAIL'}else{'PASS'});testId=$id;checks=$checks.Count;failures=@($failed);nativeExecution=$false;rows=$checks;
    compileGate=(Join-Path $compileDir 'compile-gate.json'); selfcheck=(Join-Path $selfDir 'selfcheck.json'); outputRoot=$gateRoot}
if ($Out) { New-Item -ItemType Directory -Path $Out -Force | Out-Null; $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'static-gate.json') -Encoding utf8NoBOM }
[pscustomobject]$result | ConvertTo-Json -Depth 4
if ($failed.Count) { exit 1 }
