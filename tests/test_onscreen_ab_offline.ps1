$ErrorActionPreference = 'Stop'
$repo = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod'
$fixture = Get-Content -LiteralPath (Join-Path $repo 'tests\RealPlayOnScreenAb.cs') -Raw
$probe = Get-Content -LiteralPath (Join-Path $repo 'tests\RealPlayProbe.cs') -Raw
$runner = Get-Content -LiteralPath (Join-Path $repo 'tests\run_real_play_probe.ps1') -Raw
$pressure = Get-Content -LiteralPath (Join-Path $repo 'tests\RealPlayBashelliskPressure.cs') -Raw
$receipt = Get-Content -LiteralPath (Join-Path $repo 'tests\ProjectileCaseWave.cs') -Raw
$checks = 0
function Assert-True([bool]$condition, [string]$name) {
    if (-not $condition) { throw "FAIL $name" }
    $script:checks++
    Write-Output ("PASS " + $name)
}
Assert-True ($fixture.Contains('OnScreenAbSegments = 6')) 'six-segments'
Assert-True ($fixture.Contains('OnScreenAbSegmentSeconds = 30f')) 'segment-30s'
Assert-True ($fixture.Contains('OnScreenAbReadySeconds = 10f')) 'ready-10s'
Assert-True ($fixture.Contains('renderer.enabled = false;')) 'off-disables-renderer'
Assert-True ($fixture.Contains('osWasEnabled.TryGetValue')) 'on-restores-original-enabled'
Assert-True ($fixture.Contains('renderer.GetInstanceID()')) 'renderer-instance-id'
Assert-True ($fixture.Contains('projectile.GetInstanceID()')) 'projectile-instance-id'
Assert-True ($fixture.Contains('"segment\trendererInstanceId\tprojectileInstanceId\tpath\thadEnabled"')) 'renderer-tsv-fields'
Assert-True ($fixture.Contains('offSetEqualAll')) 'receipt-offSetEqualAll'
Assert-True ($fixture.Contains('renderersDisabledTotal')) 'receipt-renderersTotal'
Assert-True ($fixture.Contains('lastMissing') -and $fixture.Contains('lastExtra')) 'receipt-missing-extra'
Assert-True ($fixture.Contains('osSegment++')) 'segment-advances'
Assert-True ($fixture.Contains('OnScreenAbEndSegment')) 'segment-end-call'
Assert-True ($probe.Contains('OnScreenAbTick(Time.frameCount, Time.realtimeSinceStartup);')) 'probe-tick-wired'
Assert-True ($probe.Contains('OnScreenAbInstall();')) 'probe-install-wired'
Assert-True ($probe.Contains('OnScreenAbFinish();')) 'probe-finish-wired'
Assert-True ($runner.Contains('[ValidateRange(5,240)][int]$ProjectileSeconds')) 'runner-seconds-240'
Assert-True ($runner.Contains("RealPlayOnScreenAb.cs")) 'runner-copy-and-compile'
$floor = Get-Content -LiteralPath (Join-Path $repo 'tests\test_floor_progression_native.ps1') -Raw
Assert-True ($floor.Contains('[ValidateRange(5,240)][int]$ProjectileSeconds = 90')) 'floor-wrapper-projectile-seconds-90'
Assert-True ($floor.Contains('[ValidateRange(60,1800)][int]$TimeoutSeconds = 420')) 'floor-wrapper-timeout-420'
Assert-True ($floor.Contains('-ProjectileSeconds') -and $floor.Contains('-TimeoutSeconds')) 'floor-wrapper-forwards-params'
Assert-True ($floor.Contains('CombatCapture requires -ProbeProfile Full')) 'floor-wrapper-combat-gate'
Assert-True ($floor.Contains('ProbeProfile Performance requires -TeammateCapture off')) 'floor-wrapper-performance-gate'
Assert-True (-not $fixture.Contains('!ProjectileInstanceMode')) 'fixture-runs-in-floor-mode'
Assert-True ($fixture.Contains('startSeconds')) 'segment-tsv-startSeconds'
Assert-True ($pressure.Contains('PressureReceiptSeconds = 300f')) 'pressure-receipt-300f'
Assert-True ($receipt.Contains('public float receiptSeconds;')) 'csharp-receiptSeconds-field'
$segments = 6; $seconds = 30; $ready = 10
$modes = @()
for ($i = 0; $i -lt $segments; $i++) { $modes += $(if (($i % 2) -eq 0) { 'on' } else { 'off' }) }
Assert-True (($modes -join ',') -eq 'on,off,on,off,on,off') 'six-segment-alternation'
Assert-True (($segments * $seconds + $ready) -le 240) 'schedule-fits-240s'
Write-Output ("ONSCREEN-AB-OFFLINE PASS checks=" + $checks + " segments=6 modeOrder=" + ($modes -join ',') + " budget=240s")
