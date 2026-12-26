#requires -Version 7.0
# Pure offline option/admission test for the #238 GunNut_Chain chain-spin native entry
# (etg-test-lab/probes/test_chaingunner_chain_spin_native.ps1 plus its runner gate in run_real_play_probe.ps1).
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
param([string]$Out)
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
if ($Out) {
    if ($env:ETGM_TEST_TEMP_OUTPUT -eq '1') { throw 'Isolated options checks run in memory without -Out.' }
    $buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
    $Out = [IO.Path]::GetFullPath($Out)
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
}
$instance = 'chaingunner-chain-spin'
$fileToken = $instance.Replace('-', '_')
$issue = 238
$projectileId = 'PRJ-ENEMY-GUNNUT-CHAIN-SPIN'
$wrapperPath = Join-Path $PSScriptRoot ('../../probes/test_' + $fileToken + '_native.ps1')
$optionsPath = Join-Path $PSScriptRoot ('test_' + $fileToken + '_options.ps1')
$runnerPath = Join-Path $PSScriptRoot '../../probes/run_real_play_probe.ps1'
$probePath = Join-Path $PSScriptRoot '../../probes/RealPlayProbe.cs'
$arenaPath = Join-Path $PSScriptRoot '../../probes/RealPlayProjectileInstanceArena.cs'
$driverPath = Join-Path $PSScriptRoot '../../probes/RealPlayChainGunnerInstance.cs'
$analyzerPath = Join-Path $PSScriptRoot 'analyze_chaingunner_frames.py'
$recordPath = Join-Path $PSScriptRoot ('../../fixtures/projectile-instances/' + $instance + '.json')
foreach ($required in @($wrapperPath, $optionsPath, $runnerPath, $probePath, $arenaPath, $driverPath, $analyzerPath)) {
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
$bind = [scriptblock]::Create($wrapperAst.ParamBlock.Extent.Text + "`n`$Attacks")
Check ((& $bind -ProductPath 'not-read.dll' -Out 'not-created') -eq 10) 'the real wrapper defaults bind without running its body'
foreach ($invalid in @(@{Attacks=0}, @{Attacks=65}, @{Seconds=2}, @{Seconds=91}, @{TimeoutSeconds=59}, @{Instance='other'})) {
    $rejected = $false
    try { $null = & $bind -ProductPath 'not-read.dll' -Out 'not-created' @invalid } catch [Management.Automation.ParameterBindingException] { $rejected = $true }
    Check $rejected "invalid binding rejected: $($invalid.Keys)=$($invalid.Values)"
}

# --- 2. Wrapper parameter surface and runner argv.
$parameters = $wrapperAst.ParamBlock.Parameters
foreach ($name in @('ProductPath', 'Out', 'Seconds', 'Attacks', 'TimeoutSeconds')) {
    Check (@($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq $name }).Count -eq 1) "wrapper declares exactly one $name parameter"
}
Check (@($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Instance' }).Count -eq 0) 'the wrapper binds one admitted instance and takes no instance parameter'
$attacksParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Attacks' })[0]
Check ($attacksParam.DefaultValue.SafeGetValue() -eq 10) 'Attacks defaults to the frozen N=10'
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
$argvRunner = [scriptblock]::Create('param($ProductPath, $nativeRun, $instance, $Seconds, $Attacks)' + [Environment]::NewLine + $argvText + [Environment]::NewLine + '$arguments')
$realArgv = @(& $argvRunner -ProductPath 'C:\product\EtgMultiplayerMod.dll' -nativeRun 'C:\out\native' -instance $instance -Seconds 90 -Attacks 10)
$expectedPairs = @(
    @('-ProjectileInstance', $instance), @('-ProjectileCount', '10'),
    @('-ProjectileObservation', 'Performance'), @('-ProjectileSeconds', '90'),
    @('-ProjectileFrameRate', '60'), @('-RoleCount', '2')
)
foreach ($pair in $expectedPairs) {
    $indexes = @(0..($realArgv.Count - 1) | Where-Object { $realArgv[$_] -ceq $pair[0] })
    Check ($indexes.Count -eq 1) "the real argv passes $($pair[0]) exactly once"
    Check ([string]$realArgv[$indexes[0] + 1] -ceq [string]$pair[1]) "the real argv passes $($pair[0]) $($pair[1])"
}
Check (@($realArgv | Where-Object { $_ -ceq '-ProjectileInstanceArena' }).Count -eq 1) 'the real argv requests the deterministic arena'
Check (@($realArgv | Where-Object { $_ -ceq '-LaunchGame' }).Count -eq 1 -and
    @($realArgv | Where-Object { $_ -ceq '-UserAuthorizedLive' }).Count -eq 1 -and
    @($realArgv | Where-Object { $_ -ceq '-SaveProtectionWaived' }).Count -eq 1) 'the real argv requires explicit authorization and save waiver'
Check (@($realArgv | Where-Object { $_ -eq '-ProjectileMotionTrace' }).Count -eq 0) 'the wrapper does not enable motion tracing'
Check ($wrapperText.Contains('ETGM_FIXTURE_HEALTH') -and $wrapperText.Contains("ETGM_FIXTURE_HEALTH = '100'")) 'the wrapper sets ETGM_FIXTURE_HEALTH=100 for the runner child'

# --- 3. Wrapper product manifest/frozen-input checks and the frozen measurement rule.
foreach ($marker in @('$manifest.ok', '$manifest.stage', 'RETAINED', 'retained.path', 'identityFence.sources.count')) {
    Check ($wrapperText.Contains($marker)) "the wrapper validates the manifest field $marker"
}
Check ($wrapperText.Contains('fixtureHealthMaximum') -and $wrapperText.Contains('fixtureHealthRestored')) 'the wrapper validates the raised/restored fixture health'
Check ($wrapperText.Contains('attacksCompleted')) 'the wrapper validates the completed attack count'
Check ($wrapperText.Contains('$attackRows[$i]')) 'the wrapper validates attack ordinal continuity'
Check ($wrapperText.Contains("phaseRuleVersion = '238-chain-gunner-v1'")) 'the wrapper freezes the measurement-rule version'
Check ($wrapperText.Contains("primarySource = 'frame-times.tsv'") -and $wrapperText.Contains("crossSource = 'chaingunner-frames.tsv'")) 'the wrapper records the primary and cross sources'
foreach ($phase in @('prep_load', 'first_attack', 'repeat_attacks', 'tail')) {
    Check ($wrapperText.Contains("'" + $phase + "'")) "the wrapper freezes the $phase window"
}
Check ($wrapperText.Contains('gc0') -and $wrapperText.Contains('gc1') -and $wrapperText.Contains('gc2')) 'the wrapper validates the gc0/gc1/gc2 columns'
Check ($wrapperText.Contains('PSObject.Properties') -and $wrapperText.Contains('conclusion group')) 'the wrapper validates the four conclusion groups by structure'
Check ($wrapperText.Contains('arenaIdentityOk') -and $wrapperText.Contains('arenaLayoutHash') -and $wrapperText.Contains('arenaEntrance')) 'the wrapper validates the deterministic fixture arena identity'
Check ($wrapperText.Contains("'RealPlayChainGunnerInstance.cs'") -and $wrapperText.Contains("'projectile-instance.json'")) 'the wrapper requires both driver and instance inputs'

# --- 4. The wrapper refuses an existing output directory before any product access.
$statements = $wrapperAst.EndBlock.Statements
$gate = @($statements | Where-Object { $_ -is [Management.Automation.Language.IfStatementAst] -and $_.Extent.Text -match '\$Out\.StartsWith' })
Check ($gate.Count -eq 1 -and $gate[0].Extent.StartOffset -lt $wrapperText.IndexOf('Get-Process -Name EtG') -and
    $gate[0].Extent.StartOffset -lt $wrapperText.IndexOf('Resolve-Path -LiteralPath $ProductPath') -and
    $gate[0].Extent.StartOffset -lt $wrapperText.IndexOf('New-Item -ItemType Directory')) 'the output gate precedes process, product and creation operations'
$admit = [scriptblock]::Create($gate[0].Extent.Text)
foreach ($candidate in @(
    @{path='C:\options\build\fresh'; exists=$false; reject=$false},
    @{path='C:\options\build\existing'; exists=$true; reject=$true},
    @{path='C:\options\build-other\outside'; exists=$false; reject=$true}
)) {
    & {
        $build = 'C:\options\build\'
        $Out = $candidate.path
        function Test-Path([string]$LiteralPath) { return $candidate.exists }
        $refused = $false
        try { & $admit } catch { $refused = $_.Exception.Message -ceq 'Output must be a fresh build child.' }
        Check ($refused -eq $candidate.reject) "wrapper output admission: $Out"
    }
}

# --- 5. Runner wired the instance into every sibling admission list and froze the driver.
Check ($runnerText.Contains("'RealPlayChainGunnerInstance.cs'")) 'runner freezes RealPlayChainGunnerInstance.cs in its source list'
Check ($runnerText -match '\(Join-Path \$inputs ''RealPlayChainGunnerInstance\.cs''\)') 'runner compiles RealPlayChainGunnerInstance.cs into the fixture'
$siblingOccurrences = ([regex]::Matches($runnerText, [regex]::Escape("'leadmaiden-wall-reaim'"))).Count
$instanceOccurrences = ([regex]::Matches($runnerText, [regex]::Escape("'" + $instance + "'"))).Count
Check ($siblingOccurrences -ge 3) "the sibling instance appears in every runner admission list (found $siblingOccurrences)"
Check ($instanceOccurrences -eq $siblingOccurrences) "the instance id is admitted by every list that admits its sibling (found $instanceOccurrences of $siblingOccurrences)"
Check ($runnerText.Contains('-etgm-projectile-count') -and $runnerText.Contains('$ProjectileCount.ToString()') -and
    $runnerText.Contains('-etgm-projectile-observation') -and $runnerText.Contains('$ProjectileObservation.ToLowerInvariant()')) 'runner passes the attack count and observation mode to the driver'

# --- 6. The probe host dispatches the driver.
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
Check ($arenaText.Contains('public const string ChainGunnerInstanceId = "chaingunner-chain-spin";')) 'the arena plan declares the chain-gunner instance id'
Check ($arenaText.Contains('new Admission(ChainGunnerInstanceId, Default)')) 'the arena plan admits the instance in the DEFAULT layout'

# --- 8. The driver drives the real original attack and publishes this ticket's evidence.
Check ($driverText -match 'ChainGunnerInstanceId\s*=\s*"chaingunner-chain-spin"') 'the driver binds this instance id'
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
foreach ($marker in @('238-chain-gunner-v1', 'frame-times.tsv', 'chaingunner-frames.tsv', 'gc0Delta', 'gc1Delta', 'gc2Delta',
        'prep_load', 'first_attack', 'repeat_attacks', 'tail', 'between_attacks', 'percentile_nearest_rank')) {
    Check ($analyzerText.Contains($marker)) "the analyzer carries the frozen marker $marker"
}
Check ($analyzerText -notmatch 'EtG\.exe' -and $analyzerText -notmatch 'Start-Process') 'the analyzer never launches the game'
Check ($optionsText.Contains('gameLaunched = $false') -and $optionsText.Contains('offline-options-only')) 'the options test declares itself offline-only and launches no game'

Check (Test-Path -LiteralPath $recordPath -PathType Leaf) "required instance record exists: $instance.json"
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
Check ($record.schema -eq 1) 'instance record is schema 1'
Check ($record.issue_id -eq $issue -and $record.native_entry.issue_id -eq $issue) 'instance record is bound to issue 238'
Check ($record.test_id -ceq $instance -and $record.projectile_id -ceq $projectileId) 'instance record carries this test/projectile identity'
Check ($record.native_entry.admitted -eq $true -and $record.native_entry.instance -ceq $instance) 'instance record admits this instance'
Check ($record.native_entry.script -ceq 'etg-test-lab/offline/Gameplay/RealPlayChainGunnerInstance.cs') 'native entry names the chain-gunner driver'
Check ($record.native_entry.wrapper -ceq ('etg-test-lab/probes/test_' + $fileToken + '_native.ps1')) 'native entry names this wrapper'
Check ($record.native_entry.options_test -ceq ('etg-test-lab/offline/Gameplay/test_' + $fileToken + '_options.ps1')) 'native entry names these options'
Check ($record.native_entry.runner -ceq 'etg-test-lab/probes/run_real_play_probe.ps1') 'native entry names the existing real-play runner'
Check ($record.native_entry.mode_parameter -ceq ('-etgm-projectile-instance ' + $instance)) 'native entry names the exact launch switch'
Check ([double]$record.native_entry.fixture_health -eq 100.0) 'native entry freezes the fixture health at 100'
$groups = @($record.native_entry.groups)
foreach ($group in @('objectExists', 'screenVisible', 'peersSync', 'performance')) {
    Check ($groups -contains $group) "native entry declares the $group conclusion group"
}
Check ($record.native_entry.attacks -eq 10) 'native entry freezes the N=10 attack count'
Check ($record.native_entry.seconds -eq 90) 'native entry freezes the 90 s attack window'
Check ($record.native_entry.status -ceq 'wired_not_run') 'native entry claims no native result'
Check (-not [string]::IsNullOrEmpty($record.native_entry.player_staging)) 'native entry states the player staging'
Check (-not [string]::IsNullOrEmpty($record.native_entry.client_window_rule)) 'native entry states the client window rule'
Check ($record.native_status -ceq 'wired_not_run' -and -not $record.close_eligible) 'the record claims no native pass and is not close eligible'
$result = [ordered]@{
    kind = 'offline-options-only'; checks = $script:checks; failures = 0; gameLaunched = $false
    nativeAcceptance = $false; instance = $instance; issue = $issue
    whitelistOccurrences = $instanceOccurrences
    frozenPhaseRule = '238-chain-gunner-v1'
}
if ($Out) {
    $null = New-Item -ItemType Directory -Path $Out
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
Write-Output ("CHAINGUNNER-OPTIONS checks=$($script:checks) failures=0")
