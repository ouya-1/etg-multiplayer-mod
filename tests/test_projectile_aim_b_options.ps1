$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required" }

# stutter-a1 offline gate: aim-at-B / distance options (default-off, admission, argv forwarding).
# Pure text + extracted-function truth table; no csc, no game, no native.
$root = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$run = Join-Path $root ("build/probe-aim-b-options-" + $stamp)
$null = New-Item -ItemType Directory -Path $run
$inputs = Join-Path $run "inputs"
$null = New-Item -ItemType Directory -Path $inputs
$runnerPath = Join-Path $PSScriptRoot "run_real_play_probe.ps1"
$probePath = Join-Path $PSScriptRoot "RealPlayProbe.cs"
$capturePath = Join-Path $PSScriptRoot "RealPlayStutterCapture.cs"
$instancePath = Join-Path $PSScriptRoot "RealPlayBulletKingInstance.cs"
$patternPath = Join-Path $PSScriptRoot "RealPlayBulletKingPattern.cs"
foreach ($path in @($runnerPath, $probePath, $capturePath, $instancePath, $patternPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw ("Required offline input is missing: " + $path) }
}
foreach ($path in @($runnerPath, $probePath, $capturePath, $instancePath, $patternPath, $PSCommandPath)) {
    Copy-Item -LiteralPath $path -Destination $inputs
}
$hashes = [ordered]@{}
foreach ($file in Get-ChildItem -LiteralPath $inputs -File) { $hashes[$file.Name] = (Get-FileHash -LiteralPath $file.FullName).Hash }
$hashes | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run "inputs.json") -Encoding utf8NoBOM
$runnerText = [IO.File]::ReadAllText($runnerPath)
$probeText = [IO.File]::ReadAllText($probePath)
$captureText = [IO.File]::ReadAllText($capturePath)
$instanceText = [IO.File]::ReadAllText($instancePath)
$patternText = [IO.File]::ReadAllText($patternPath)

$script:checks = 0
$script:failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$ok, [string]$name) {
    $script:checks++
    if (-not $ok) { $script:failures.Add($name); Write-Output ("FAIL " + $name) }
}
function Get-FunctionText([string]$text, [string]$name) {
    $m = [regex]::Match($text, "(?ms)^function\s+" + [regex]::Escape($name) + "\b.*?^\}")
    if (-not $m.Success) { return $null }
    return $m.Value
}

# A. runner parameters and helpers
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseInput($runnerText, [ref]$tokens, [ref]$errors)
Check (($errors -eq $null) -or ($errors.Count -eq 0)) "A0-runner-parse"
$params = @($ast.ParamBlock.Parameters)
function Get-Param([string]$name) { return @($params | Where-Object { $_.Name.VariablePath.UserPath -eq $name }) }
$aimParam = Get-Param "ProjectileAimRole"
Check ($aimParam.Count -eq 1) "A1-runner-param-ProjectileAimRole"
if ($aimParam.Count -eq 1) {
    $set = @($aimParam[0].Attributes | Where-Object { $_.TypeName.Name -eq "ValidateSet" })
    $values = if ($set.Count -eq 1) { @($set[0].PositionalArguments | ForEach-Object { $_.Value }) } else { @() }
    Check (($values -join ",") -eq "A,B,") "A1-runner-aim-validateset"
    $default = if ($null -eq $aimParam[0].DefaultValue) { "<none>" } else { $aimParam[0].DefaultValue.Extent.Text.Trim([char]39, [char]34) }
    Check ($default -eq "") "A1-runner-aim-default-empty"
}
$distParam = Get-Param "ProjectileDistanceTrace"
Check (($distParam.Count -eq 1) -and ($distParam[0].StaticType.Name -eq "SwitchParameter")) "A1-runner-param-ProjectileDistanceTrace"
$winParam = Get-Param "ProjectileApproachWindow"
Check ($winParam.Count -eq 1) "A1-runner-param-ProjectileApproachWindow"
if ($winParam.Count -eq 1) {
    $default = if ($null -eq $winParam[0].DefaultValue) { "<none>" } else { $winParam[0].DefaultValue.Extent.Text.Trim() }
    Check ($default -eq "0") "A1-runner-window-default-zero"
}
$admission = Get-FunctionText $runnerText "Assert-ProjectileAimBAdmission"
Check ($null -ne $admission) "A2-runner-admission-function"
$planFn = Get-FunctionText $runnerText "Get-ProjectileAimOptionsPlan"
Check ($null -ne $planFn) "A2-runner-plan-function"
if ($null -ne $admission -and $null -ne $planFn) {
    $line = [Environment]::NewLine
    function Invoke-Admission([string]$instance, [string]$role, [bool]$trace, [double]$window) {
        $traceLiteral = if ($trace) { '$true' } else { '$false' }
        $quote = [string][char]39
        $body = $admission + $line + "Assert-ProjectileAimBAdmission -ProjectileInstance " + $instance +
            " -ProjectileAimRole " + $quote + $role + $quote + " -ProjectileDistanceTrace " + $traceLiteral + " -ProjectileApproachWindow " + $window.ToString([Globalization.CultureInfo]::InvariantCulture)
        $sb = [scriptblock]::Create($body)
        try { & $sb | Out-Null; return $false } catch { return $true }
    }
    function Invoke-Plan([string]$role, [bool]$trace, [double]$window) {
        $traceLiteral = if ($trace) { '$true' } else { '$false' }
        $body = $planFn + $line + "@(Get-ProjectileAimOptionsPlan -ProjectileAimRole '" + $role +
            "' -ProjectileDistanceTrace " + $traceLiteral + " -ProjectileApproachWindow " + $window.ToString([Globalization.CultureInfo]::InvariantCulture) + ")"
        $sb = [scriptblock]::Create($body)
        $result = @(& $sb)
        return @($result | ForEach-Object { [string]$_ })
    }
    Check ((Invoke-Admission "bulletking-homing-ring-pattern" "" $false 0) -eq $false) "A3-default-admitted"
    Check ((Invoke-Plan "" $false 0).Count -eq 0) "A3-default-no-argv"
    Check ((Invoke-Admission "chaingunner-chain-spin" "B" $false 0) -eq $true) "A3-foreign-instance-refused"
    Check ((Invoke-Admission "bulletking-homing-ring-pattern" "B" $false 0) -eq $false) "A3-pattern-aim-admitted"
    Check ((Invoke-Admission "demonwall-spew-wall" "" $true 0) -eq $false) "A3-demonwall-trace-admitted"
    Check ((Invoke-Admission "bulletking-homing-ring-pattern" "C" $false 0) -eq $true) "A3-invalid-role-refused"
    Check ((Invoke-Admission "bulletking-homing-ring-pattern" "" $false 3.0) -eq $true) "A3-window-without-trace-refused"
    $aimPlan = Invoke-Plan "B" $false 0
    Check (($aimPlan -join "|") -eq "-etgm-projectile-aim-role|B") "A4-aim-argv"
    $tracePlan = Invoke-Plan "" $true 0
    Check (($tracePlan -join "|") -eq "-etgm-projectile-distance-trace|true") "A4-trace-argv"
    $winPlan = Invoke-Plan "" $true 3.0
    Check (($winPlan -join "|") -eq "-etgm-projectile-distance-trace|true|-etgm-projectile-approach-window|3") "A4-window-argv-invariant"
    $allPlan = Invoke-Plan "B" $true 3.0
    Check (($allPlan -join "|") -eq "-etgm-projectile-aim-role|B|-etgm-projectile-distance-trace|true|-etgm-projectile-approach-window|3") "A4-all-argv-once"
}

# B. runner wiring: forwarding inside the instance block, both source lists, receipt fields
Check ($runnerText.Contains('if ($projectileAimOptions.Count -gt 0) { $argsList += $projectileAimOptions }')) "B1-forward-count-guard"
$forwardAt = $runnerText.IndexOf('if ($projectileAimOptions.Count -gt 0)')
$instanceBlockAt = $runnerText.IndexOf('if ($ProjectileInstance) {')
Check (($forwardAt -gt $instanceBlockAt) -and ($instanceBlockAt -ge 0)) "B1-forward-inside-instance-block"
Check (([regex]::Matches($runnerText, 'RealPlayStutterCapture.cs').Count) -eq 2) "B2-source-and-compile-lists"
Check ($runnerText.Contains('projectileAimRole=$ProjectileAimRole;')) "B3-receipt-aim-role"
Check ($runnerText.Contains('projectileDistanceTrace=[bool]$ProjectileDistanceTrace;')) "B3-receipt-distance"
Check ($runnerText.Contains('projectileApproachWindow=$ProjectileApproachWindow;')) "B3-receipt-window"
# N4: the pinned #259 frame-timing line and the probe frame gate stay byte-identical.
Check ($runnerText.Contains('if ($FrameTiming) { $argsList += @(''-etgm-frame-times'',''true'') }')) "B4-pinned-frame-timing-line"
Check ($probeText.Contains('(frameTimingEnabled || !ProjectileCaseMode)')) "B4-pinned-probe-frame-gate"

# C. probe-side new file: tool-visible surface only (no csc here)
Check ($captureText.Contains('public sealed partial class RealPlayProbe')) "C1-partial-class"
Check ($captureText.Contains('"-etgm-projectile-aim-role"')) "C1-parses-aim-argv"
Check ($captureText.Contains('"-etgm-projectile-distance-trace"')) "C1-parses-trace-argv"
Check ($captureText.Contains('"-etgm-projectile-approach-window"')) "C1-parses-window-argv"
Check ($captureText.Contains('"remoteTargetBodies"')) "C1-reads-remote-target-bodies"
Check ($captureText.Contains('"hostProjectileIds"') -and $captureText.Contains('"remoteProjectileIds"')) "C1-reads-projectile-id-tables"
Check ($captureText.Contains('"stutter-capture.json"')) "C1-writes-stutter-capture-json"
Check ($captureText.Contains('"approach-window.json"')) "C1-writes-approach-window-json"
Check ($captureText.Contains('"projectile-distance.tsv"')) "C1-writes-distance-tsv"
Check ($captureText.Contains('GetUnitCenter(ColliderType.HitBox)')) "C1-b-hitbox-target"
Check ($captureText.Contains('OverrideTarget = stutterProxy')) "C1-stages-override-target"
Check ($captureText.Contains('OverrideTarget = stutterPreviousOverride')) "C1-restores-override-target"
Check ($captureText.Contains('aimOverride = false')) "C1-aim-override-false"
Check ($captureText.Contains('instrumented=true')) "C1-instrumented-mark"
Check ($captureText.Contains('if (stutterAimRole.Length == 0 && !stutterTraceArmed) return;')) "C1-default-off-early-return"
Check ($captureText.Contains('if (!stutterArmed || stutterEvidenceWritten) return;')) "C2-no-file-without-arm"
Check (-not $captureText.Contains([string][char]36 + [char]34)) "C3-no-string-interpolation"
Check (-not $captureText.Contains('?.')) "C3-no-null-conditional"

# D. instance wiring and untouched evidence assertions
foreach ($call in @('StutterCaptureBegin();', 'StutterCaptureActorSpawned(bulletKingActor);', 'StutterCaptureObserveFrame();',
        'StutterCaptureReassert();', 'StutterCaptureRestore();', 'StutterCapturePublish(evidence);', 'StutterCaptureWriteEvidence();')) {
    Check ($instanceText.Contains($call)) ("D1-instance-call " + $call)
}
Check ($instanceText.Contains('stutterAimRole, stutterAimStatus, stutterAimSource')) "D2-instance-evidence-aim-source"
Check ($instanceText.Contains('public float stutterDistanceMin')) "D2-instance-evidence-distance"
Check ($patternText.Contains('single native random phase and 15-degree spacing group')) "D3-pattern-angle-assertion-kept"
Check ($patternText.Contains('native firing offset is not the expanding ring radius group')) "D3-pattern-offset-assertion-kept"
Check (-not $patternText.Contains('OverrideTarget')) "D3-pattern-has-no-aim-override"

$result = [ordered]@{
    schema = 1; kind = "PROBE_AIM_B_OPTIONS_GATE"; stamp = $stamp; checks = $script:checks
    failures = @($script:failures); passed = ($script:failures.Count -eq 0)
    inputs = $hashes
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run "result.json") -Encoding utf8NoBOM
if ($script:failures.Count -ne 0) {
    Write-Output ("FAILED checks=" + $script:checks + " failures=" + $script:failures.Count)
    exit 1
}
Write-Output ("PASS aim-b-options checks=" + $script:checks)
exit 0
