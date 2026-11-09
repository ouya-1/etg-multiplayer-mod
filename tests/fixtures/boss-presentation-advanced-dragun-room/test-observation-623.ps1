#Requires -Version 7.0
# #623 fixture structure regression. No game, build copies, material writes or acceptance verdict.
$ErrorActionPreference = 'Stop'
$driver = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayBossPresentationAdvancedDragun.cs'))
$wrapperPath = Join-Path $PSScriptRoot 'run.ps1'
$wrapper = [IO.File]::ReadAllText($wrapperPath)
$config = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'fixture.json')) | ConvertFrom-Json
$tokens = $null; $parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($wrapperPath, [ref]$tokens, [ref]$parseErrors)
$failed = [Collections.Generic.List[string]]::new()
$checks = 0
function Check([string]$Name, [bool]$Pass) {
    $script:checks++
    if (-not $Pass) { $script:failed.Add($Name) }
}
Check 'wrapper-parses' ($parseErrors.Count -eq 0)
$gameParameter = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'GameDirectory' })
Check 'game-directory-parameter' ($gameParameter.Count -eq 1 -and $gameParameter[0].DefaultValue.SafeGetValue() -eq '')
Check 'live-game-directory' ($wrapper -match '(?s)\$arguments\s*=\s*\[ordered\]@\{\s*ProductPath[^\r\n]+\s+GameDirectory\s*=\s*\$GameDirectory')
Check 'preflight-game-directory' ($wrapper -match '\$preflightArgs\s*=\s*\[ordered\]@\{[^\r\n]*GameDirectory\s*=\s*\$GameDirectory')
Check 'argv-game-directory-and-hold' ($wrapper -match "-Argv @\([^\r\n]*'-GameDirectory'[^\r\n]*'-PostKillHoldSeconds'")
foreach ($pair in @(@('Seconds', 900), @('TimeoutSeconds', 1800), @('PostKillHoldSeconds', 30))) {
    $parameter = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq $pair[0] })
    Check ('default-' + $pair[0]) ($parameter.Count -eq 1 -and $parameter[0].DefaultValue.SafeGetValue() -eq $pair[1])
}
$budget = [regex]::Match($driver, 'observationSeconds\s*=\s*(\d+)f')
Check 'config-driver-budget' ($budget.Success -and [int]$budget.Groups[1].Value -eq [int]$config.observationSeconds)
Check 'client-budget-covers-fight-and-hold' ([int]$config.observationSeconds -ge 360 + 30)
Check 'kill-budget-unchanged' ($driver.Contains('killBudgetSeconds = 360f'))
Check 'observer-follows-finalize' ($driver.Contains('while (!AdvSummaryEmitted)') -and -not $driver.Contains('while (Time.realtimeSinceStartup < limit)'))
Check 'final-sample-before-summary' ($driver.Contains('probe.SampleAdvancedDragun(probe.BossFixtureRoom, "teardown");') -and
    $driver.IndexOf('probe.SampleAdvancedDragun(probe.BossFixtureRoom, "teardown");') -lt $driver.IndexOf('probe.SummarizeAdvancedDragun();'))
$begin = $driver.IndexOf('private void AdvSampleRoarDummyOverride(bool deathObserved)')
$end = $driver.IndexOf('private void SampleAdvancedHost', $begin)
$sample = $driver.Substring($begin, $end - $begin)
Check 'uses-existing-mirror-map' ($sample.Contains('AdvMirrorParts(actor)'))
Check 'source-is-binding-drawn-is-reading' ($sample.Contains('source != Adv623Source') -and
    $sample.Contains('Adv623Drawn = drawn;') -and $sample.Contains('Adv623Drawn.renderer;') -and
    $sample.Contains('renderer.material;') -and -not $sample.Contains('sharedMaterial'))
Check 'no-material-write' (-not ($sample -match '\.Set(Color|Float|Texture|Int)\s*\('))
Check 'host-cache-survives-list-removal' ($driver.Contains('Adv623Actor : AdvFindDyingAdvancedBoss(room)') -and
    $driver.Contains('AdvSampleRoarDummyOverride(dying != null);'))
Check 'client-samples-before-missing-replica-return' ($driver -match '(?s)AdvSampleRoarDummyOverride\(deathRetained\);\s*if \(replica == null\) replica = Adv623Actor;\s*if \(replica == null\) return;')
Check 'death-is-separate-observation' ($sample.Contains('ADVDRAGUN-623-DEATH') -and $sample.Contains('deathObserved && Adv623DeathAt < 0f'))
Check 'host-retired-only-after-root-gone' ($sample -match '(?s)if \(!sourceRootAlive\)\s*\{\s*AdvFacts\.advancedRetired = true;' -and
    [regex]::Matches($driver, 'AdvFacts\.advancedRetired\s*=\s*true').Count -eq 1)
Check 'client-retired-only-after-observed-drawn-roots-gone' ($sample.Contains('!sourceRootAlive && Adv623DrawnRoots.Count > 0 && drawnRootsAlive == 0') -and
    [regex]::Matches($driver, 'AdvFacts\.clientRetired\s*=\s*true').Count -eq 1)
foreach ($field in @('tick=', 'frame=', 'utc=', 'realtime=', 'entity=', 'binding=RoarDummy', 'partKey=', 'path=',
    'sourceRoot=', 'source=', 'drawnRoot=', 'drawn=', 'drawnSpriteId=', 'shader=', 'keywords=', 'override=',
    'sourceRootAlive=', 'drawnRootAlive=', 'rendererOn=', 'rendererVisible=', 'sourceRootActive=', 'drawnRootActive=')) {
    Check ('row-' + $field) ($sample.Contains($field))
}
Check 'death-20hz-observations' ($sample.Contains('Adv623SampleAt = now + 0.05f;'))
Check 'scheduled-shots-on-both-roles' ($driver.Contains('Adv623ShotTimes = { 0f, 12.5f, 13.25f, 14f, 16.5f }') -and
    $sample.Contains('elapsed >= Adv623ShotTimes[Adv623ShotStage]'))
Check 'finite-alpha-and-root-shots' ($sample.Contains('Adv623AlphaStage < 2') -and
    $sample.Contains('value.a >= (Adv623AlphaStage == 0 ? 0.5f : 1f)') -and
    $sample.Contains('!sourceRootAlive && !Adv623RootGoneShot'))
# 离线边界例直接提取 driver 的比较方向/阈值，不另造固定通过的条件。
$alphaRule = [regex]::Match($sample, 'value\.a\s*(?<op>>=|<=)\s*\(Adv623AlphaStage == 0 \? (?<first>[0-9.]+)f : (?<second>[0-9.]+)f\)')
Check 'alpha-rule-readable' $alphaRule.Success
if ($alphaRule.Success) {
    $thresholds = @([float]::Parse($alphaRule.Groups['first'].Value, [Globalization.CultureInfo]::InvariantCulture),
        [float]::Parse($alphaRule.Groups['second'].Value, [Globalization.CultureInfo]::InvariantCulture))
    # (起始 stage, 输入 alpha, 预期结束 stage)：0/0.01 不消费，0.5 第一次，0.99 等待，1 第二次。
    foreach ($case in @(@(0, 0, 0), @(0, 0.01, 0), @(0, 0.5, 1), @(1, 0.99, 1), @(1, 1, 2))) {
        $stage = [int]$case[0]; $alpha = [float]$case[1]
        $consume = if ($alphaRule.Groups['op'].Value -eq '>=') { $alpha -ge $thresholds[$stage] } else { $alpha -le $thresholds[$stage] }
        if ($consume) { $stage++ }
        Check ('alpha-edge-stage' + $case[0] + '-value' + $case[1]) ($stage -eq [int]$case[2])
    }
}
Check 'uses-owned-screenshot-api' ($sample.Contains('CaptureProbeScreenshot(') -and $sample.Contains('"screenshots"'))
Check 'shot-request-has-time-and-object' ($sample.Contains('ADVDRAGUN-623-SHOT') -and $sample.Contains('requestedUtc=') -and
    $sample.Contains('" drawn=" + Adv623DrawnId'))
Check 'no-acceptance-upgrade' ($driver.Contains('INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)') -and
    -not ($driver -match 'AdvancedDragunObservation\.status\s*=\s*"PASS'))
Check 'wrapper-keeps-review-required' ($wrapper.Contains('NATIVE_OBSERVED_REVIEW_REQUIRED') -and $wrapper.Contains('productAcceptance = $false'))
Write-Output ('OBSERVATION-623-STRUCTURE checks=' + $checks + ' failed=[' + ($failed -join ',') + '] (offline structure only)')
if ($failed.Count) { exit 1 }
exit 0
