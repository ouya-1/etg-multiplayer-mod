#requires -Version 7.0
# Pure offline option/admission test for the P1 live-like #238 GunNut_Chain entry
# (two staggered actors + moving client; etg-test-lab/offline/Networking/test_chaingunner_chain_spin_live_native.ps1 plus
# its runner gate in run_real_play_probe.ps1).  The old single-enemy wrapper/options are untouched.
#
# It starts no game and no child process, creates no backup and touches no product DLL.  It checks:
#   * the instance record is admitted for this ticket and binds the wrapper/options/runner paths;
#   * the wrapper's parameter surface, runner argv, manifest/frozen-input checks and the frozen
#     measurement rule (primary frame-times.tsv, four windows, gc0/gc1/gc2, cross table only);
#   * the wrapper refuses an existing output directory before any product access or file creation;
#   * the runner admits this instance in every sibling admission list and freezes/compiles its driver;
#   * the probe host dispatches the driver (install / per-frame / checks);
#   * the deterministic arena admits the instance in the DEFAULT layout;
#   * the driver runs the real original chain attack (no self-authored Bullet/Fire) and publishes
#     the phase/frame-table/attack evidence this ticket needs;
#   * the analyzer carries the frozen rule and the four window names.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$script:checks = 0
function Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Output "PASS $Message"
}
function Get-Parsed([string]$Path) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "$Path has parse errors: $($errors[0].Message)" }
    return $ast
}
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Options output must be a fresh build child.'
}
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Options output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$instance = 'chaingunner-chain-spin-live'
$fileToken = $instance.Replace('-', '_')
$issue = 238
$projectileId = 'PRJ-ENEMY-GUNNUT-CHAIN-SPIN'
$wrapperPath = Join-Path $PSScriptRoot ('../Networking/test_' + $fileToken + '_native.ps1')
$optionsPath = Join-Path $PSScriptRoot ('test_' + $fileToken + '_options.ps1')
$runnerPath = Join-Path $PSScriptRoot '../../probes/run_real_play_probe.ps1'
$probePath = Join-Path $PSScriptRoot '../../probes/RealPlayProbe.cs'
$arenaPath = Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs'
$driverPath = Join-Path $PSScriptRoot 'RealPlayChainGunnerInstance.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_chaingunner_frames.py'
$recordPath = Join-Path $PSScriptRoot ('../../fixtures/projectile-instances/' + $instance + '.json')
foreach ($required in @($wrapperPath, $optionsPath, $runnerPath, $probePath, $arenaPath, $driverPath, $analyzerPath, $recordPath)) {
    Check (Test-Path -LiteralPath $required -PathType Leaf) ("required entry file exists: " + [IO.Path]::GetFileName($required))
}
$wrapperAst = Get-Parsed $wrapperPath
$runnerAst = Get-Parsed $runnerPath
$optionsAst = Get-Parsed $optionsPath
Check ($null -ne $wrapperAst -and $null -ne $runnerAst -and $null -ne $optionsAst) 'the three real PowerShell scripts parse'
$wrapperText = [string](Get-Content -LiteralPath $wrapperPath -Raw)
$runnerText = [string](Get-Content -LiteralPath $runnerPath -Raw)
$probeText = [string](Get-Content -LiteralPath $probePath -Raw)
$arenaText = [string](Get-Content -LiteralPath $arenaPath -Raw)
$driverText = [string](Get-Content -LiteralPath $driverPath -Raw)
$analyzerText = [string](Get-Content -LiteralPath $analyzerPath -Raw)
$optionsText = [string](Get-Content -LiteralPath $optionsPath -Raw)
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json

# --- 1. Instance record: admitted, bound to #238 and to this wrapper/options/driver/runner.
Check ($record.schema -eq 1) 'instance record is schema 1'
Check ($record.issue_id -eq $issue -and $record.native_entry.issue_id -eq $issue) 'instance record is bound to issue 238'
Check ($record.test_id -ceq $instance -and $record.projectile_id -ceq $projectileId) 'instance record carries this test/projectile identity'
Check ($record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance) 'instance record admits this instance'
Check ($record.native_entry.script -ceq 'etg-test-lab/offline/Gameplay/RealPlayChainGunnerInstance.cs') 'native entry names the chain-gunner driver'
Check ($record.native_entry.wrapper -ceq ('etg-test-lab/offline/Networking/test_' + $fileToken + '_native.ps1')) 'native entry names this wrapper'
Check ($record.native_entry.options_test -ceq ('etg-test-lab/offline/Gameplay/test_' + $fileToken + '_options.ps1')) 'native entry names these options'
Check ($record.native_entry.runner -ceq 'etg-test-lab/probes/run_real_play_probe.ps1') 'native entry names the existing real-play runner'
Check ($record.native_entry.mode_parameter -ceq ('-etgm-projectile-instance ' + $instance)) 'native entry names the exact launch switch'
Check ([double]$record.native_entry.fixture_health -eq 100.0) 'native entry freezes the fixture health at 100'
$groups = @($record.native_entry.groups)
foreach ($group in @('objectExists', 'screenVisible', 'peersSync', 'performance')) {
    Check ($groups -contains $group) "native entry declares the $group conclusion group"
}
Check ($record.native_entry.attacks -eq 20) 'native entry freezes the 20 total attack count'
Check ($record.native_entry.actors -eq 2) 'native entry freezes the two actors'
Check ($record.native_entry.per_actor_attacks -eq 10) 'native entry freezes 10 attacks per actor'
Check ([double]$record.native_entry.stagger_seconds -eq 2.2) 'native entry freezes the 2.2 s stagger'
Check (@($record.native_entry.actor_offsets).Count -eq 2) 'native entry publishes two actor offsets'
Check ($record.native_entry.client_movement.enabled -eq $true) 'native entry admits client movement'
Check ($record.native_entry.seconds -eq 90) 'native entry freezes the 90 s attack window'
Check ($record.native_entry.status -ceq 'wired_not_run') 'native entry claims no native result'
Check (-not [string]::IsNullOrEmpty($record.native_entry.player_staging)) 'native entry states the player staging'
Check (-not [string]::IsNullOrEmpty($record.native_entry.client_window_rule)) 'native entry states the client window rule'
Check ($record.native_status -ceq 'wired_not_run' -and -not $record.close_eligible) 'the record claims no native pass and is not close eligible'

# --- 2. Wrapper parameter surface and runner argv.
$parameters = $wrapperAst.ParamBlock.Parameters
foreach ($name in @('ProductPath', 'Out', 'Seconds', 'Attacks', 'TimeoutSeconds')) {
    Check (@($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq $name }).Count -eq 1) "wrapper declares exactly one $name parameter"
}
Check (@($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Instance' }).Count -eq 0) 'the wrapper binds one admitted instance and takes no instance parameter'
$attacksParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Attacks' })[0]
Check ($attacksParam.DefaultValue.SafeGetValue() -eq 20) 'Attacks defaults to the frozen 20 total attacks'
$secondsParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Seconds' })[0]
Check ([int]$secondsParam.DefaultValue.SafeGetValue() -eq 90) 'Seconds defaults to the frozen 90 s attack window'
Check ([int]$secondsParam.DefaultValue.SafeGetValue() -le 90) 'the attack observation window stays inside the runner bound'
$wrapperInstanceNeedle = '$instance = ' + "'" + $instance + "'"
Check ($wrapperText.Contains($wrapperInstanceNeedle)) 'the wrapper binds this instance id'
Check ($wrapperText -match '\$issue = 238') 'the wrapper binds issue 238'
$wrapperProjectileNeedle = '$projectileId = ' + "'" + $projectileId + "'"
Check ($wrapperText.Contains($wrapperProjectileNeedle)) 'the wrapper binds this projectile id'
$argvAssignment = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$arguments'
}, $true))
Check ($argvAssignment.Count -eq 1) 'the wrapper builds the runner argv exactly once'
$argvText = $argvAssignment[0].Right.Extent.Text
Check ($argvText -match '^\s*@\(') 'the runner argv is a real argument array literal'
$argvRunner = [scriptblock]::Create('param($ProductPath, $nativeRun, $instance, $Seconds, $Attacks, $ProjectileActors, $ProjectilePerActorAttacks, $ProjectileStaggerSeconds)' + [Environment]::NewLine + $argvText + [Environment]::NewLine + '$arguments')
$realArgv = @(& $argvRunner -ProductPath 'C:\product\EtgMultiplayerMod.dll' -nativeRun 'C:\out\native' -instance $instance -Seconds 90 -Attacks 20 -ProjectileActors 2 -ProjectilePerActorAttacks 10 -ProjectileStaggerSeconds 2.2)
$expectedPairs = @(
    @('-ProjectileInstance', $instance), @('-ProjectileCount', '20'),
    @('-ProjectileActors', '2'), @('-ProjectilePerActorAttacks', '10'), @('-ProjectileStaggerSeconds', '2.2'),
    @('-ProjectileObservation', 'Performance'), @('-ProjectileSeconds', '90'),
    @('-ProjectileFrameRate', '60'), @('-RoleCount', '2')
)
foreach ($pair in $expectedPairs) {
    $indexes = @(0..($realArgv.Count - 1) | Where-Object { $realArgv[$_] -ceq $pair[0] })
    Check ($indexes.Count -eq 1) "the real argv passes $($pair[0]) exactly once"
    Check ([string]$realArgv[$indexes[0] + 1] -ceq [string]$pair[1]) "the real argv passes $($pair[0]) $($pair[1])"
}
Check (@($realArgv | Where-Object { $_ -ceq '-ProjectileInstanceArena' }).Count -eq 1) 'the real argv requests the deterministic arena'
Check (@($realArgv | Where-Object { $_ -ceq '-ProjectileClientMove' }).Count -eq 1) 'the real argv enables client movement exactly once'
Check (@($realArgv | Where-Object { $_ -ceq '-LaunchGame' }).Count -eq 1 -and
    @($realArgv | Where-Object { $_ -ceq '-UserAuthorizedLive' }).Count -eq 1) 'the real argv is an authorized live launch'
Check (@($realArgv | Where-Object { $_ -eq '-ProjectileMotionTrace' }).Count -eq 0) 'the wrapper does not enable motion tracing'
Check ($wrapperText.Contains('ETGM_FIXTURE_HEALTH') -and $wrapperText.Contains("ETGM_FIXTURE_HEALTH = '100'")) 'the wrapper sets ETGM_FIXTURE_HEALTH=100 for the runner child'

# --- 3. Wrapper product manifest/frozen-input checks and the frozen measurement rule.
foreach ($marker in @('$manifest.ok', '$manifest.stage', 'RETAINED', 'retained.sha256', 'identityFence.sources.digest', 'identityFence.sources.count')) {
    Check ($wrapperText.Contains($marker)) "the wrapper validates the manifest field $marker"
}
Check ($wrapperText.Contains('fixtureHealthMaximum') -and $wrapperText.Contains('fixtureHealthRestored')) 'the wrapper validates the raised/restored fixture health'
Check ($wrapperText.Contains('attacksCompleted')) 'the wrapper validates the completed attack count'
Check ($wrapperText.Contains('$actorAttackRows') -and $wrapperText.Contains('$actorLastEnd')) 'the wrapper validates per-actor attack continuity'
Check ($wrapperText.Contains('worldIdSet') -and $wrapperText.Contains('rootsSeen -ne 20')) 'the wrapper validates the 20 roots / 280 host world ids'
Check ($wrapperText.Contains('remoteCreated') -and $wrapperText.Contains('remoteUnbound')) 'the wrapper validates the client received/created/unbound counts'
Check ($wrapperText.Contains('chaingunner-movement.tsv') -and $wrapperText.Contains('movementTailRows')) 'the wrapper validates the movement table and the stopped tail'
Check ($wrapperText.Contains('Test-EmptyEvidenceList') -and $wrapperText.Contains('uncoveredItems')) 'the wrapper treats JSON null/false as an empty uncovered/unobserved list'
Check ($wrapperText.Contains('Host-static contract')) 'the wrapper records the frozen host-static contract'
Check (-not $wrapperText.Contains('recorded no received remote pose sample inside the attack windows')) 'the wrapper no longer requires host remote-pose rows'
Check ($wrapperText.Contains('hostSamples') -and $wrapperText.Contains('hostStatic')) 'the wrapper records host movement actuals instead of failing a static host'
Check ($wrapperText.Contains('attackWindowSlowFrames') -and $wrapperText.Contains('over150Ms')) 'the wrapper validates the GC/non-GC slow-frame separation'
Check ($wrapperText.Contains('9D2FA938FD1C6A6DF06CF614D953E26EF77BC7057CD262CC3C6BF88C87B11CE7') -and
    $wrapperText.Contains('0459FEF7C70689117E41C3B56E4B2A71A89F3B30C59020909B4AFD434D4A1F7E')) 'the wrapper pins the main and reserved legacy product SHA list'
Check ($wrapperText.Contains('reproductionCriteria') -and $wrapperText.Contains('oldBugResidual')) 'the wrapper validates the reproduction-shape and old-bug residual blocks'
Check ($wrapperText.Contains('rootsSeen -ne 0') -and $wrapperText.Contains('remoteCreated -ne [int]$Peer.remoteReceived')) 'the wrapper enforces the client rootsSeen=0 and created==received invariants'
Check ($wrapperText.Contains('-LegacyArm') -and $wrapperText.Contains('-LegacyCandidateManifest')) 'the wrapper exposes an explicit legacy arm and a separate manifest switch'
Check ($wrapperText.Contains('LegacyArm requires -LegacyCandidateManifest')) 'the legacy arm requires a separate derived retained manifest'
Check ($wrapperText.Contains('NATIVE_OBSERVED_LEGACY_ARM_REVIEW_REQUIRED')) 'the legacy arm records a distinct relaxed status'
Check ($wrapperText.Contains("phaseRuleVersion = '238-chain-gunner-v1'")) 'the wrapper freezes the v1 measurement-rule version'
Check ($wrapperText.Contains("liveRuleVersion = '238-chain-gunner-live-v1'")) 'the wrapper freezes the live rule version'
Check ($wrapperText.Contains("primarySource = 'frame-times.tsv'") -and $wrapperText.Contains("crossSource = 'chaingunner-frames.tsv'")) 'the wrapper records the primary and cross sources'
foreach ($phase in @('prep_load', 'first_attack', 'repeat_attacks', 'tail')) {
    Check ($wrapperText.Contains("'" + $phase + "'")) "the wrapper freezes the $phase window"
}
Check ($wrapperText.Contains('gc0') -and $wrapperText.Contains('gc1') -and $wrapperText.Contains('gc2')) 'the wrapper validates the gc0/gc1/gc2 columns'
Check ($wrapperText.Contains('PSObject.Properties') -and $wrapperText.Contains('conclusion group')) 'the wrapper validates the four conclusion groups by structure'
Check ($wrapperText.Contains('arenaIdentityOk') -and $wrapperText.Contains('arenaLayoutHash') -and $wrapperText.Contains('arenaEntrance')) 'the wrapper validates the deterministic fixture arena identity'
Check ($wrapperText.Contains('source-hashes.json') -and $wrapperText.Contains('RealPlayChainGunnerInstance.cs')) 'the wrapper checks the driver/instance record in the run source fence'

# --- 4. The wrapper refuses an existing output directory before any product access.
$existing = Join-Path $Out 'must-not-exist'
$null = New-Item -ItemType Directory -Path $existing
$refused = $false
try {
    & $wrapperPath -ProductPath 'not-read.dll' -Out $existing
} catch {
    $refused = $_.Exception.Message -ceq 'Output must be a fresh build child.'
}
Check ($refused -and -not (Test-Path -LiteralPath (Join-Path $existing 'native'))) 'an existing output directory is refused before product access or file creation'

# --- 5. Runner wired the instance into every sibling admission list and froze the driver.
Check ($runnerText.Contains("'RealPlayChainGunnerInstance.cs'")) 'runner freezes RealPlayChainGunnerInstance.cs in its source list'
Check ($runnerText -match '\(Join-Path \$inputs ''RealPlayChainGunnerInstance\.cs''\)') 'runner compiles RealPlayChainGunnerInstance.cs into the fixture'
$siblingOccurrences = ([regex]::Matches($runnerText, [regex]::Escape("'leadmaiden-wall-reaim'"))).Count
$instanceOccurrences = ([regex]::Matches($runnerText, [regex]::Escape("'" + $instance + "'"))).Count
Check ($siblingOccurrences -ge 3) "the sibling instance appears in every runner admission list (found $siblingOccurrences)"
Check ($instanceOccurrences -ge $siblingOccurrences) "the instance id appears in every list that admits its sibling and in the live-only gates (found $instanceOccurrences of $siblingOccurrences)"
Check ($runnerText.Contains('-etgm-projectile-actors') -and $runnerText.Contains('-etgm-projectile-per-actor-attacks') -and
    $runnerText.Contains('-etgm-projectile-stagger-seconds') -and $runnerText.Contains('-etgm-projectile-client-move')) 'runner forwards the four live switches to the driver'
Check ($runnerText.Contains('$ProjectileInstance -ceq $liveInstance') -and $runnerText.Contains('per_actor_attacks')) 'runner validates the live record shape before launch'
Check ($runnerText.Contains('-etgm-projectile-count') -and $runnerText.Contains('$ProjectileCount.ToString()') -and
    $runnerText.Contains('-etgm-projectile-observation') -and $runnerText.Contains('$ProjectileObservation.ToLowerInvariant()')) 'runner passes the attack count and observation mode to the driver'

# --- 6. The probe host dispatches the driver.
Check ($probeText.Contains('ChainGunnerLiveMode') -and $probeText.Contains('ObserveChainGunnerLiveFrame') -and
    $probeText.Contains('ChainGunnerLiveChecks(')) 'the probe host dispatches the live chain-gunner entry'
Check ($probeText.Contains('InstallChainGunnerDiagnostics(observation);')) 'the probe host installs the chain-gunner observer'
Check ($probeText.Contains('if (ChainGunnerMode) ObserveChainGunnerFrame();')) 'the probe host observes the chain-gunner frame'
Check ($probeText.Contains('else if (ChainGunnerMode) yield return ChainGunnerChecks();')) 'the probe host dispatches the chain-gunner checks'
Check ($probeText.Contains('InstallChainGunnerObserver(observation);')) 'the probe host installs the minimal receive/create/defer observer'
foreach ($marker in @('HandleProjectileSnapshot', 'CreateRemoteProjectile', 'RegisterHostProjectile', 'NoteCreateDeferred', 'FrameWorkGovernor')) {
    Check ($probeText.Contains($marker)) "the minimal observer binds the $marker point"
}
Check ($probeText.Contains('chaingunner-create-frames.tsv') -and $probeText.Contains('chaingunner-create-events.tsv')) 'the minimal observer writes its two bounded tables'
Check ($probeText.Contains('ChainGunnerObserverSetAttack') -and $probeText.Contains('ChainGunnerObserverWrite')) 'the observer exports set-attack and write entry points'
Check ($wrapperText.Contains('createObserverInstalled') -and $wrapperText.Contains('chaingunner-create-frames.tsv') -and $wrapperText.Contains('chaingunner-create-events.tsv')) 'the wrapper validates the minimal observer evidence and files'

# --- 7. The deterministic arena admits the instance in the default layout.
Check ($arenaText.Contains('public const string ChainGunnerLiveInstanceId = "chaingunner-chain-spin-live";')) 'the arena plan declares the live chain-gunner instance id'
Check ($arenaText.Contains('new Admission(ChainGunnerLiveInstanceId, Default)')) 'the arena plan admits the live instance in the DEFAULT layout'

# --- 8. The driver drives the real original attack and publishes this ticket's evidence.
Check ($driverText.Contains('chaingunner-chain-spin-live')) 'the driver binds the live instance id'
Check ($driverText.Contains('hostStatic') -and $driverText.Contains('hostSamples')) 'the driver publishes the host-static movement summary fields'
# run1b class of bug: a bool observer flag read through the wrong reflection name (or through the text
# accessor) only fails in a native run.  Keep the fixed names pinned in the offline gate.
$wrongDeferred = 'ChainGunnerObserverDeferredInstalled'
$scrubbedDriver = $driverText.Replace('ChainGunnerObserverGovernorDeferredInstalled', '')
Check ($driverText.Contains('ChainGunnerObserverGovernorDeferredInstalled') -and -not $scrubbedDriver.Contains($wrongDeferred)) 'the driver reads the GovernorDeferredInstalled flag, not the old misnamed property'
Check ($driverText.Contains('ChainGunnerObserverFlag("ChainGunnerObserverGovernorDeferredInstalled")')) 'the deferred point is read through ChainGunnerObserverFlag'
Check ($driverText.Contains('ChainGunnerObserverCall("ChainGunnerObserverStatus")') -and -not $driverText.Contains('ChainGunnerObserverText("ChainGunnerObserverStatus")')) 'the observer status is read through ChainGunnerObserverCall, not the text accessor'
Check (@('HandleProjectileSnapshot', 'CreateRemoteProjectile', 'RegisterHostProjectile', 'NoteCreateDeferred' | Where-Object { -not $driverText.Contains($_) }).Count -eq 0) 'the driver keeps all four live observer point names'
Check ($probeText.Contains('ChainGunnerObserverGovernorDeferredInstalled') -and $probeText.Contains('ChainGunnerObserverStatus')) 'the probe exposes the Governor deferred flag and the observer status member'
$verifierPath = Join-Path $PSScriptRoot '../Networking/verify_chaingunner_live_evidence.py'
Check (Test-Path -LiteralPath $verifierPath -PathType Leaf) 'the offline pre-run verifier exists'
$verifierText = if (Test-Path -LiteralPath $verifierPath -PathType Leaf) { Get-Content -LiteralPath $verifierPath -Raw } else { '' }
Check ($verifierText.Contains('238-live-pre-run-verifier-v1') -and $verifierText.Contains('source-governor-deferred-name') -and $verifierText.Contains('repair-defer-consistency')) 'the offline verifier pins the reflection-source guard and the synthetic defer overlay'
Check ($driverText.Contains('actorId') -and $driverText.Contains('stagger')) 'the driver publishes the actor/stagger live fields'
Check ($driverText -match 'GunNut') 'the driver names the real GunNut chain enemy/script'
Check ($driverText -match 'EnemyDatabase') 'the driver discovers the actor from the live database'
foreach ($phase in @('BeginProjectileCasePhase(1)', 'BeginProjectileCasePhase(2)', 'BeginProjectileCasePhase(3)', 'BeginProjectileCasePhase(0)')) {
    Check ($driverText.Contains($phase)) "the driver enters $phase"
}
Check ($driverText.Contains('RequestFixtureHealth()')) 'the driver requests the shared fixture health window'
Check ($driverText.Contains('chaingunner-frames.tsv')) 'the driver writes its cross frame table'
foreach ($field in @('attacksCompleted', 'phase2StartSeconds', 'frameDrops', 'frameRows', 'frameTable', 'attacks')) {
    Check ($driverText.Contains('"' + $field + '"')) "the driver publishes the evidence field $field"
}
Check ($driverText -notmatch 'new Bullet\(') 'the driver never constructs a bullet itself'
Check ($driverText -notmatch '\.Fire\(') 'the driver never fires the original script itself'

# --- 9. The analyzer carries the frozen primary/cross rule and the four window names.
foreach ($marker in @('238-chain-gunner-v1', '238-chain-gunner-live-v1', 'attackWindowSlowFrames', 'gcFrames', 'movementIntervals',
        'frame-times.tsv', 'chaingunner-frames.tsv', 'gc0Delta', 'gc1Delta', 'gc2Delta',
        'prep_load', 'first_attack', 'repeat_attacks', 'tail', 'between_attacks', 'percentile_nearest_rank')) {
    Check ($analyzerText.Contains($marker)) "the analyzer carries the frozen marker $marker"
}
Check ($analyzerText -notmatch 'EtG\.exe' -and $analyzerText -notmatch 'Start-Process') 'the analyzer never launches the game'
Check ($optionsText.Contains('gameLaunched = $false') -and $optionsText.Contains('offline-options-only')) 'the options test declares itself offline-only and launches no game'

$result = [ordered]@{
    kind = 'offline-options-only'; checks = $script:checks; failures = 0; gameLaunched = $false
    nativeAcceptance = $false; instance = $instance; issue = $issue
    whitelistOccurrences = $instanceOccurrences
    frozenPhaseRule = '238-chain-gunner-v1'; liveRuleVersion = '238-chain-gunner-live-v1'
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
Write-Output ("CHAINGUNNER-OPTIONS checks=$($script:checks) failures=0")
