param([switch]$Quiet)
# #239 G3 static wiring gate: the sweep must be reachable end-to-end without launching the game, and it
# must not change the wire, the claim radius, or the shared probe contract.  Every failure names the file
# and the missing piece; the gate is expected to be red before the probe/runner wiring exists.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$failures = [Collections.Generic.List[string]]::new()
$checks = 0
function Check-Text {
    param([string]$Name, [string]$Path, [string]$Pattern, [switch]$Regex)
    $script:checks++
    $label = Split-Path -Leaf $Path
    if (-not (Test-Path -LiteralPath $Path)) { $script:failures.Add($Name + ': missing ' + $Path); return }
    $text = [IO.File]::ReadAllText($Path)
    $ok = if ($Regex) { [regex]::IsMatch($text, $Pattern) } else { $text.Contains($Pattern) }
    if (-not $ok) { $script:failures.Add($Name + ': ' + $label + ' lacks ' + $Pattern) }
}
# F5 hardening: a wiring string can be present while the script does not parse (a broken multi-line
# expression still contains the literal).  Every entry point in this ticket is parsed here.
function Check-Parse {
    param([string]$Name, [string]$Path)
    $script:checks++
    if (-not (Test-Path -LiteralPath $Path)) { $script:failures.Add($Name + ': missing ' + $Path); return }
    $tokens = $null; $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count -gt 0) { $script:failures.Add($Name + ': parse error ' + $errors[0].Message) }
}
$coin = Join-Path $project 'src\EtgMultiplayerCoinAttract.cs'
$currency = Join-Path $project 'src\EtgMultiplayerCurrency.cs'
$pickups = Join-Path $project 'src\EtgMultiplayerPickups.cs'
$protocol = Join-Path $project 'src\EtgMultiplayerProtocol.cs'
$probe = Join-Path $project 'tests\RealPlayProbe.cs'
$sweepProbe = Join-Path $project 'tests\RealPlayPickupSweep.cs'
$runner = Join-Path $project 'tests\run_real_play_probe.ps1'
$analyzer = Join-Path $project 'tests\analyze_pickup_sweep.ps1'
$analysisGate = Join-Path $project 'tests\test_pickup_sweep_analysis.ps1'
$native = Join-Path $project 'tests\test_pickup_sweep_native.ps1'

# 1-8: the product implementation exists and keeps the agreed shape.
Check-Text 'coin-file' $coin 'private static int PickCoinAttractSlot('
Check-Text 'coin-struct' $coin 'private struct CoinAttractCandidate'
Check-Text 'coin-margin' $coin 'private const float CoinAttractSwitchMargin = 2f;'
Check-Text 'coin-hook' $coin 'CoinAttractPostfix'
Check-Text 'coin-freeze' $coin 'specRigidbody.Velocity = Vector2.zero;'
Check-Text 'coin-redirect' $coin 'direction.normalized * nativeVelocity.magnitude'
Check-Text 'coin-grounded-gate' $coin 'coin.phase != CoinPhaseGrounded'
Check-Text 'coin-tick' $coin 'private void TickCoinAttract(float now)'
Check-Text 'pickups-install' $pickups 'InstallCoinAttractHook(harmony);'
Check-Text 'currency-attract-slot' $currency 'public int attractSlot = -1;'
Check-Text 'currency-tick-call' $currency 'TickCoinAttract(now);'
Check-Text 'currency-reject-dhp' $currency '" dHP="'
Check-Text 'currency-reject-dhc' $currency '" dHC="'
Check-Text 'currency-reject-shared' $currency '" shared="'
Check-Text 'currency-reject-mover' $currency '" mover="'
Check-Text 'currency-accepted-line' $currency 'Coin claim accepted: coin='
Check-Text 'currency-accepted-ring' $currency 'private readonly float[] coinClaimAcceptDistances = new float[32];'
Check-Text 'claim-radius-unchanged' $currency 'private const float CoinClaimMaxDistanceSq = 16f;'
# #375：这条原本钉死一个字面量（写的是 140），协议此后按票升到 147（#369/#370/#371），
# 于是它长期是红的。这里改成只钉"Revision 声明还在"——数值一致性由
# tests/test_protocol_revision_sync.ps1 与 tests/test_version_badge.ps1 负责，不在这里复制一份。
Check-Text 'wire-revision-current' $protocol 'public const byte Revision = '
# 10: probe scenario + the sweep contract columns.
Check-Text 'sweep-probe-scenario' $sweepProbe 'private IEnumerator PickupSweepChecks()'
Check-Text 'sweep-probe-request' $sweepProbe 'PickupSweepRequested'
Check-Text 'sweep-probe-schema' $sweepProbe 'phase\tt\trole'
Check-Text 'sweep-probe-columns' $sweepProbe 'attractSlot'
Check-Text 'sweep-probe-stand' $sweepProbe 'PickupSweepStandSeconds = 1.5f'
Check-Text 'sweep-probe-sample-rate' $sweepProbe 'PickupSweepSampleSeconds = 0.25f'
Check-Text 'sweep-probe-walk' $sweepProbe 'ForceMoveToPoint'
Check-Text 'sweep-probe-reward' $sweepProbe 'AssignedCurrencyToDrop'
Check-Text 'sweep-probe-wallet' $sweepProbe 'walletDelta == items'
# 11: shared probe dispatch and runner wiring (10 additive hunks, approved).
Check-Text 'probe-dispatch' $probe 'PickupSweepChecks()'
Check-Text 'runner-param' $runner '[switch]$PickupSweep'
Check-Text 'runner-exclusive' $runner ('$PickupSweep' + ' -and')
Check-Text 'runner-staging' $runner 'RealPlayPickupSweep.cs'
Check-Text 'runner-compile' $runner 'RealPlayPickupSweep.cs'
Check-Text 'runner-argv' $runner '-etgm-pickup-sweep'
Check-Text 'runner-result' $runner 'pickupSweep=[bool]$PickupSweep'
# 12: native entry + analyzer rules.
Check-Text 'native-case' $native "ValidateSet('pickup-sweep-2p')"
Check-Text 'native-mode' $native "ValidateSet('Native','Offline','Compile')"
Check-Text 'native-product' $native 'ProductPath'
Check-Text 'native-out' $native '[Parameter(Mandatory = $true)][string]$Out'
Check-Text 'native-runner' $native 'run_real_play_probe.ps1'
Check-Text 'native-analyzer' $native 'analyze_pickup_sweep.ps1'
Check-Text 'analyzer-threshold' $analyzer '$Ac1MinProjection = 0.5'
Check-Text 'analyzer-schema' $analyzer "'claimState'"
Check-Text 'analysis-gate' $analysisGate '$expectations = '
# A-G2/A-G3/A-G1: the post-run judging rules that must exist before the native runs are judged.
Check-Text 'analyzer-ag2-count' $analyzer "'ag2-accepted-lines'"
Check-Text 'analyzer-ag2-distance' $analyzer "'ag2-accepted-distance'"
Check-Text 'analyzer-ag3-claims' $analyzer "'ag3-a-claims-zero'"
Check-Text 'analyzer-ag3-sets' $analyzer "'ag3-live-sets'"
Check-Text 'analyzer-ag1-uncovered' $analyzer 'UNCOVERED A-G1'
# F5-1..F5-5: role-dir evidence, non-aborting checks, reject delta, collector slot, approach phase.
Check-Text 'analyzer-ag2-collector' $analyzer "'ag2-collector-slot'"
Check-Text 'analyzer-delta-columns' $analyzer "'ac2-delta-columns-'"
Check-Text 'analyzer-path-fallback' $analyzer 'Join-Path $Run ''pickup-sweep'''
Check-Text 'probe-nonabort' $sweepProbe 'sweepFailures'
Check-Text 'probe-reject-delta' $sweepProbe 'rejectDelta'
Check-Text 'probe-approach' $sweepProbe '"approach"'
Check-Text 'probe-result-role-dir' $sweepProbe '"pickup-sweep-result-" + role'
Check-Text 'probe-alive-role-dir' $sweepProbe '"alive-" + role'
# RED-baseline safe sweep reads + product path normalization.
Check-Text 'sweep-absent-slot' $sweepProbe 'PickupSweepAttractSlot'
Check-Text 'sweep-absent-literal' $sweepProbe '"absent"'
Check-Text 'sweep-safe-member' $sweepProbe 'PickupSweepTryMember'
Check-Text 'native-normalize' $native 'Resolve-NormalizedProduct'
Check-Text 'native-normalize-name' $native '239-product-normalized'
Check-Text 'native-normalize-leaf' $native "-ceq 'EtgMultiplayerMod.dll'"
Check-Parse 'parse-analyzer' $analyzer
Check-Parse 'parse-analysis-gate' $analysisGate
Check-Parse 'parse-native' $native
Check-Parse 'parse-options-gate' $PSCommandPath
Check-Parse 'parse-runner' $runner
$verdict = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
if (-not $Quiet -or $failures.Count -gt 0) {
    foreach ($failure in $failures) { Write-Output ('FAIL ' + $failure) }
}
Write-Output ('PICKUP-SWEEP-OPTIONS ' + $verdict + ' checks=' + $checks + ' failures=' + $failures.Count)
if ($failures.Count -gt 0) { exit 1 }
exit 0
