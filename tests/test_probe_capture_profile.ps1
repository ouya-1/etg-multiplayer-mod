$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required" }

# #270 offline gate: probe capture profile (Performance light / Motion heavy isolation).
$root = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$run = Join-Path $root ("build/probe-capture-profile-" + $stamp)
$null = New-Item -ItemType Directory -Path $run
$runnerPath = Join-Path $PSScriptRoot "run_real_play_probe.ps1"
$probePath = Join-Path $PSScriptRoot "RealPlayProbe.cs"
$summarizePath = Join-Path $PSScriptRoot "summarize_capture_profiles.ps1"
$csc = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
foreach ($path in @($runnerPath, $probePath, $csc)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw ("Required offline input is missing: " + $path) }
}
$runnerText = [IO.File]::ReadAllText($runnerPath)
$probeText = [IO.File]::ReadAllText($probePath)
$summarizeText = if (Test-Path -LiteralPath $summarizePath) { [IO.File]::ReadAllText($summarizePath) } else { "" }

$script:checks = 0
$script:failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$ok, [string]$name) {
    $script:checks++
    if (-not $ok) { $script:failures.Add($name); Write-Output ("FAIL " + $name) }
}
function Get-TextOrEmpty([string]$text) { if ($null -eq $text) { return "" } return $text }
function Get-MethodBody([string]$text, [string]$name) {
    $pattern = "(?ms)^    (?:private|public|internal|protected|static|sealed|readonly|\s)*[A-Za-z0-9_<>\[\]\.,\s]+?\s+" + [regex]::Escape($name) + "\s*\([^)]*\)\s*\r?\n    \{.*?^    \}"
    $m = [regex]::Match($text, $pattern)
    if (-not $m.Success) { return $null }
    return $m.Value
}
function Get-FunctionText([string]$text, [string]$name) {
    $m = [regex]::Match($text, "(?ms)^function\s+" + [regex]::Escape($name) + "\b.*?^\}")
    if (-not $m.Success) { return $null }
    return $m.Value
}

# A. runner AST / extracted-function truth tables
function Test-Runner([string]$text) {
    $problems = [System.Collections.Generic.List[string]]::new()
    $text = Get-TextOrEmpty $text
    $tokens = $null; $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseInput($text, [ref]$tokens, [ref]$errors)
    if ($errors -and $errors.Count -gt 0) { $problems.Add("A0-runner-parse errors=" + $errors.Count); return $problems }
    $params = @($ast.ParamBlock.Parameters)
    $profileParam = @($params | Where-Object { $_.Name.VariablePath.UserPath -eq "ProbeProfile" })
    $captureParam = @($params | Where-Object { $_.Name.VariablePath.UserPath -eq "TeammateCapture" })
    function Get-SetValues($p) {
        $set = @($p.Attributes | Where-Object { $_.TypeName.Name -eq "ValidateSet" })
        if ($set.Count -ne 1) { return @() }
        return @($set[0].PositionalArguments | ForEach-Object { $_.Value })
    }
    if ($profileParam.Count -ne 1) { $problems.Add("A1-runner-param-ProbeProfile missing") }
    else {
        $values = @(Get-SetValues $profileParam[0])
        if (($values -join ",") -ne "Full,Performance,Motion") { $problems.Add("A1-runner-param-ProbeProfile validateset=" + ($values -join "|")) }
        $default = if ($null -eq $profileParam[0].DefaultValue) { "" } else { $profileParam[0].DefaultValue.Extent.Text.Trim([char]39, [char]34) }
        if ($default -ne "Full") { $problems.Add("A1-runner-param-ProbeProfile default=" + $default) }
    }
    if ($captureParam.Count -ne 1) { $problems.Add("A1-runner-param-TeammateCapture missing") }
    else {
        $values = @(Get-SetValues $captureParam[0])
        if (($values -join ",") -ne "default,on,off") { $problems.Add("A1-runner-param-TeammateCapture validateset=" + ($values -join "|")) }
        $default = if ($null -eq $captureParam[0].DefaultValue) { "" } else { $captureParam[0].DefaultValue.Extent.Text.Trim([char]39, [char]34) }
        if ($default -ne "default") { $problems.Add("A1-runner-param-TeammateCapture default=" + $default) }
    }
    $guard = Get-FunctionText $text "Assert-CaptureProfileCombination"
    if ($null -eq $guard) { $problems.Add("A2-runner-guard-function missing") }
    else {
        foreach ($marker in @("refuses -ProjectileMotionTrace", "refuses -ProjectileAllocationTrace", "refuses -TeammateCapture on")) {
            if (-not $guard.Contains($marker)) { $problems.Add("A2-runner-guard-text missing=" + $marker) }
        }
        function Invoke-Guard([string]$profile, [bool]$motion, [bool]$allocation, [string]$capture) {
            $line = [Environment]::NewLine
            $motionLiteral = if ($motion) { '$true' } else { '$false' }
            $allocationLiteral = if ($allocation) { '$true' } else { '$false' }
            $sb = [scriptblock]::Create($guard + $line + 'Assert-CaptureProfileCombination -ProbeProfile ' + $profile + ' -ProjectileMotionTrace ' + $motionLiteral + ' -ProjectileAllocationTrace ' + $allocationLiteral + ' -TeammateCapture ' + $capture)
            try { & $sb | Out-Null; return $false } catch { return $true }
        }
        foreach ($case in @(
            @("Performance", $true, $false, "default", $true, "A2-perf-motion-refused"),
            @("Performance", $false, $true, "default", $true, "A2-perf-allocation-refused"),
            @("Performance", $false, $false, "on", $true, "A2-perf-capture-on-refused"),
            @("Full", $true, $true, "on", $false, "A2-full-all-adjusted-allowed"),
            @("Motion", $true, $true, "on", $false, "A2-motion-motion-allowed"),
            @("Performance", $false, $false, "default", $false, "A2-perf-clean-allowed"))) {
            $threw = Invoke-Guard $case[0] $case[1] $case[2] $case[3]
            if ($threw -ne $case[4]) { $problems.Add($case[5] + " threw=" + $threw) }
        }
    }
    $plan = Get-FunctionText $text "Get-CaptureProfileLaunchPlan"
    if ($null -eq $plan) { $problems.Add("A3-runner-plan-function missing") }
    else {
        $localFailures = [System.Collections.Generic.List[string]]::new()
        function Check-Local([bool]$ok, [string]$name) { if (-not $ok) { $localFailures.Add($name) } }
        function Invoke-Plan([string]$profile, [string]$capture, [bool]$frameTiming, [bool]$verboseProductLogs = $false) {
            $line = [Environment]::NewLine
            $frameTimingLiteral = if ($frameTiming) { '$true' } else { '$false' }
            $verboseLiteral = if ($verboseProductLogs) { '$true' } else { '$false' }
            $body = $plan + $line + '$planObject = Get-CaptureProfileLaunchPlan -ProbeProfile ' + $profile + ' -TeammateCapture ' + $capture + ' -FrameTiming ' + $frameTimingLiteral + ' -VerboseProductLogs ' + $verboseLiteral + $line + '$planObject | ConvertTo-Json -Compress'
            $sb = [scriptblock]::Create($body)
            $json = @(& $sb)
            return (($json -join "") | ConvertFrom-Json)
        }
        $full = Invoke-Plan "Full" "default" $false
        Check-Local (@($full.arguments).Count -eq 1 -and $full.arguments[0] -ceq '-etgm-verbose-logs') "A3-full-verbose-argv"
        Check-Local ($full.teammateCaptureEffective -eq "on" -and $full.requestedFrameTiming -eq $false) "A3-full-effective-defaults"
        $perf = Invoke-Plan "Performance" "default" $false
        $perfArgs = @($perf.arguments)
        Check-Local ($perfArgs -cnotcontains '-etgm-verbose-logs') "A3-perf-no-verbose-default"
        $perfVerbose = Invoke-Plan "Performance" "default" $false $true
        Check-Local (@($perfVerbose.arguments | Where-Object { $_ -ceq '-etgm-verbose-logs' }).Count -eq 1) "A3-perf-explicit-verbose-argv"
        Check-Local (($perfArgs | Where-Object { $_ -ceq "-etgm-capture-profile" }).Count -eq 1) "A3-perf-profile-argv-count"
        Check-Local (($perfArgs | Where-Object { $_ -ceq "Performance" }).Count -eq 1) "A3-perf-profile-value"
        Check-Local ((($perfArgs | Where-Object { $_ -ceq "-etgm-teammate-capture" }).Count -eq 1) -and (($perfArgs | Where-Object { $_ -ceq "off" }).Count -eq 1)) "A3-perf-teammate-off-argv"
        Check-Local (($perfArgs | Where-Object { $_ -ceq "-etgm-frame-times" }).Count -eq 1) "A3-perf-frame-times-argv"
        Check-Local ($perf.requestedFrameTiming -eq $true) "A3-perf-requested-frame-timing"
        Check-Local ($perf.teammateCaptureEffective -eq "off") "A3-perf-effective-off"
        $motion = Invoke-Plan "Motion" "default" $false
        $motionArgs = @($motion.arguments)
        Check-Local ($motionArgs -ccontains '-etgm-verbose-logs') "A3-motion-verbose-argv"
        Check-Local ((($motionArgs | Where-Object { $_ -ceq "-etgm-capture-profile" }).Count -eq 1) -and (($motionArgs | Where-Object { $_ -ceq "Motion" }).Count -eq 1)) "A3-motion-profile-argv"
        Check-Local (($motionArgs | Where-Object { $_ -ceq "-etgm-teammate-capture" }).Count -eq 0) "A3-motion-no-teammate-override"
        Check-Local (($motionArgs | Where-Object { $_ -ceq "-etgm-frame-times" }).Count -eq 0) "A3-motion-no-auto-frame-times"
        $explicit = Invoke-Plan "Full" "off" $true
        Check-Local (@($explicit.arguments).Count -eq 1 -and $explicit.arguments[0] -ceq '-etgm-verbose-logs') "A3-full-off-verbose-argv"
        Check-Local ($explicit.requestedFrameTiming -eq $true) "A3-full-frame-timing-requested"
        foreach ($localFailure in $localFailures) { $problems.Add($localFailure) }
    }
    $failIndex = $text.IndexOf("FAIL_FRAME_TABLE_EMPTY")
    $resultIndex = $text.IndexOf('status=$(')
    if ($failIndex -lt 0) { $problems.Add("A4-runner-empty-table-failure missing") }
    if ($resultIndex -lt 0) { $problems.Add("A4-runner-result-assembly missing") }
    if ($failIndex -ge 0 -and $resultIndex -ge 0 -and $failIndex -gt $resultIndex) { $problems.Add("A4-runner-empty-table-after-result") }
    if (-not $text.Contains('if ($requestedFrameTiming)')) { $problems.Add('A4-runner-empty-table-uses-requested') }
    if (-not $text.Contains('frameTiming=$requestedFrameTiming')) { $problems.Add('A4-runner-result-frame-timing-requested') }
    foreach ($marker in @("probeProfile=$ProbeProfile", "captureEnv=", "diagnosticOnly=", "captureProfileReceipt=",
        "CAPTURE_PROFILE_RECEIPT_MISSING", "CAPTURE_PROFILE_RECEIPT_INVALID", "CAPTURE_PROFILE_MISMATCH",
        "CAPTURE_PROFILE_MOTION_INSTALLED", "CAPTURE_PROFILE_PATCH_AUDIT_UNAVAILABLE", "CAPTURE_PROFILE_MOTION_EMPTY")) {
        if (-not $text.Contains($marker)) { $problems.Add("A5-runner-marker missing=" + $marker) }
    }
    foreach ($marker in @("ETGM_TICK_ALLOC=", "ETGM_TICK_WORLD=", "ETGM_TICK_DETAIL_LINES=")) {
        if (-not $text.Contains($marker)) { $problems.Add("A5-runner-tickenv missing=" + $marker) }
    }
    return $problems
}

# B. probe static gates
function Test-Probe([string]$text) {
    $problems = [System.Collections.Generic.List[string]]::new()
    $text = Get-TextOrEmpty $text
    $heavyCalls = @(
        "InstallProjectileMotionTrace(observation);", "InstallHybridSourceClock(observation);",
        "InstallBirthGroupTrace(observation);", "InstallStallProbe();",
        "InstallGunVisibilityProbe();", "InstallPlayerShotModelTrace(observation);",
        "InstallProjectilePacketObservation(observation);")
    foreach ($call in $heavyCalls) {
        if (-not $text.Contains("if (motionCapture) " + $call)) { $problems.Add("B1-install-gate missing=" + $call) }
    }
    $h10 = "if (CaptureProfilePlan.AllowsMotion(captureProfile)) ObserveEnemyLaserPresentation();"
    if (-not $text.Contains($h10)) { $problems.Add("B1-h10-gate missing") }
    $h10Bare = [regex]::Matches($text, "ObserveEnemyLaserPresentation\(\);")
    if ($h10Bare.Count -ne 1) { $problems.Add("B1-h10-call-count=" + $h10Bare.Count) }
    $hooks = Get-MethodBody $text "InstallTeammatePresentationObservation"
    if ($null -eq $hooks) { $problems.Add("B1-teammate-hooks-method missing") }
    else {
        $gate = $hooks.IndexOf("AllowsMotion(captureProfile)")
        $patch = $hooks.IndexOf("TeammateCapturePatch(observation")
        if ($gate -lt 0) { $problems.Add("B1-teammate-hooks-profile-gate missing") }
        if ($patch -lt 0) { $problems.Add("B1-teammate-hooks-patch missing") }
        if ($gate -ge 0 -and $patch -ge 0 -and $gate -gt $patch) { $problems.Add("B1-teammate-hooks-gate-after-patch") }
    }
    if (-not $text.Contains("if (FloorProgressionMode && !teammateCaptureOff && CaptureProfilePlan.AllowsMotion(captureProfile))")) {
        $problems.Add("B1-recorder-profile-condition missing")
    }
    $finish = Get-MethodBody $text "Finish"
    if ($null -eq $finish) { $problems.Add("B1-finish-method missing") }
    else {
        foreach ($marker in @('WriteCaptureProfile("close");', 'CaptureProfileViolations();', 'FAIL capture-profile-violation')) {
            if (-not $finish.Contains($marker)) { $problems.Add("B1-finish-marker missing=" + $marker) }
        }
    }
    $awake = [regex]::Match($text, "(?ms)^    private void Awake\(\).*?^    \}").Value
    if ($null -eq $awake -or $awake.Length -eq 0) { $problems.Add("B2-awake missing") }
    else {
        if (-not $awake.Contains('WriteCaptureProfile("start");')) { $problems.Add("B2-awake-start-receipt missing") }
        $crlfTail = "        probeClockInitialized = true;" + [char]13 + [char]10 + "    }"
        $lfTail = "        probeClockInitialized = true;" + [char]10 + "    }"
        if (-not ($awake.EndsWith($crlfTail) -or $awake.EndsWith($lfTail))) { $problems.Add("B2-awake-clock-tail changed") }
    }
    foreach ($marker in @("(frameTimingEnabled || !ProjectileCaseMode)", "frame-times-status.json", "CaptureProfilePlan.Parse(", "capture-profile-failure.txt", "not-requested-no-audit")) {
        if (-not $text.Contains($marker)) { $problems.Add("B2-probe-marker missing=" + $marker) }
    }
    if (-not $runnerText.Contains('if ($FrameTiming) { $argsList += @(''-etgm-frame-times'',''true'') }')) { $problems.Add('B2-runner-exact-frame-argv changed') }
    $status = Get-MethodBody $text "WriteFrameTimingStatus"
    if ($null -eq $status) { $problems.Add("B5-status-method missing") }
    else {
        foreach ($key in @("captureProfile", "captureProfileAllowsMotion", "collectorsInstalled", "collectorsRefusedByProfile", "dropped", "droppedKind")) {
            if (-not $status.Contains($key)) { $problems.Add("B5-status-key missing=" + $key) }
        }
    }
    $installed = Get-MethodBody $text "CaptureProfileInstalled"
    if ($null -eq $installed) { $problems.Add("B6-installed-method missing") }
    else {
        foreach ($predicate in @("projectileMotionRows != null", "hybridInstalled", "birthGroupInstalled", "stallProbeInstalled",
            "gunVisInstalled", "shotModelInstalled", "packetObservationEnabled", "teammateCaptureHookCount > 0",
            "teammateCapture != null && teammateCapture.Started", "CaptureProfilePlan.AllowsMotion(captureProfile)")) {
            if (-not $installed.Contains($predicate)) { $problems.Add("B6-installed-predicate missing=" + $predicate) }
        }
    }
    if (-not $text.Contains("CaptureProfilePlan.PatchAuditKind(")) { $problems.Add("B3-audit-kind-reference missing") }
    if (-not $text.Contains("CaptureProfilePlan.AuditRequired(")) { $problems.Add("B3-audit-required-reference missing") }
    return $problems
}

# C. extracted pure logic compile + truth table (C#5 /langversion:5)
function Test-PlanLogic([string]$text) {
    $problems = [System.Collections.Generic.List[string]]::new()
    $text = Get-TextOrEmpty $text
    $index = $text.IndexOf("public static class CaptureProfilePlan")
    if ($index -lt 0) { $problems.Add("C0-plan-class missing"); return $problems }
    $classText = $text.Substring($index).TrimEnd()
    if ($classText.Substring($classText.Length - 1) -ne "}") { $problems.Add("C0-plan-class-unterminated"); return $problems }
    $planSource = @"
using System;
public static class CaptureProfilePlanTests {
    private static int checks, failures;
    private static void Check(bool ok, string name) { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }
    public static int Main() {
        Check(CaptureProfilePlan.Parse(null) == "Full", "parse-null-full");
        Check(CaptureProfilePlan.Parse("") == "Full", "parse-empty-full");
        Check(CaptureProfilePlan.Parse("performance") == "Performance", "parse-case-insensitive");
        Check(CaptureProfilePlan.Parse("MOTION") == "Motion", "parse-upper-motion");
        Check(CaptureProfilePlan.Parse("Full") == "Full", "parse-full");
        Check(CaptureProfilePlan.Parse("bogus") == null, "parse-unknown-null");
        Check(CaptureProfilePlan.IsKnown("bogus") == false && CaptureProfilePlan.IsKnown("Motion"), "is-known");
        Check(CaptureProfilePlan.AllowsMotion("Performance") == false, "allows-perf-false");
        Check(CaptureProfilePlan.AllowsMotion("Motion") && CaptureProfilePlan.AllowsMotion("Full"), "allows-motion-full");
        Check(CaptureProfilePlan.Disposition("Performance") == "light", "disposition-light");
        Check(CaptureProfilePlan.Disposition("Motion") == "diagnostic", "disposition-diagnostic");
        Check(CaptureProfilePlan.Disposition("Full") == "legacy", "disposition-legacy");
        Check(CaptureProfilePlan.DiagnosticOnly("Motion") && !CaptureProfilePlan.DiagnosticOnly("Performance") && !CaptureProfilePlan.DiagnosticOnly("Full"), "diagnostic-only");
        Check(CaptureProfilePlan.RefusalReason("Performance", true) == "profile-performance", "refusal-profile-perf");
        Check(CaptureProfilePlan.RefusalReason("Performance", false) == "not-requested", "refusal-not-requested");
        Check(CaptureProfilePlan.RefusalReason("Motion", true) == "not-requested", "refusal-allowed-not-requested");
        Check(CaptureProfilePlan.IsViolation(true, true, 6, 3, "unavailable") == false, "violation-allowed-light-false");
        Check(CaptureProfilePlan.IsViolation(true, false, 0, 0, "audited") == false, "violation-allowed-zero-false");
        Check(CaptureProfilePlan.IsViolation(false, true, 0, 0, "audited"), "violation-installed");
        Check(CaptureProfilePlan.IsViolation(false, false, 1, 0, "audited"), "violation-executed");
        Check(CaptureProfilePlan.IsViolation(false, false, 0, 3, "audited"), "violation-patches");
        Check(CaptureProfilePlan.IsViolation(false, false, 0, 0, "unavailable"), "violation-unavailable");
        Check(CaptureProfilePlan.IsViolation(false, false, 0, 0, "no-harmony") == false, "violation-clean-false");
        Check(CaptureProfilePlan.AuditRequired(true, false, false) == false, "audit-required-not-installed");
        Check(CaptureProfilePlan.AuditRequired(true, true, true), "audit-required-installed");
        Check(CaptureProfilePlan.PatchAuditKind("projectile-motion-trace") == "audited" && CaptureProfilePlan.PatchAuditKind("hybrid-source-clock") == "audited" && CaptureProfilePlan.PatchAuditKind("birth-group-trace") == "audited" && CaptureProfilePlan.PatchAuditKind("projectile-packet-observation") == "audited", "audit-kind-audited");
        Check(CaptureProfilePlan.PatchAuditKind("stall-probe") == "no-harmony" && CaptureProfilePlan.PatchAuditKind("gun-visibility-probe") == "no-harmony" && CaptureProfilePlan.PatchAuditKind("player-shot-model-trace") == "no-harmony" && CaptureProfilePlan.PatchAuditKind("teammate-presentation-recorder") == "no-harmony" && CaptureProfilePlan.PatchAuditKind("enemy-laser-presentation-scan") == "no-harmony", "audit-kind-no-harmony");
        Check(CaptureProfilePlan.PatchAuditKind("teammate-presentation-hooks") == "hook-counter", "audit-kind-hook-counter");
        Console.WriteLine("CAPTURE-PROFILE-PLAN checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
"@
    $source = $planSource + [Environment]::NewLine + $classText
    $caseDir = Join-Path $run "plan-logic"
    $null = New-Item -ItemType Directory -Force -Path $caseDir
    $cs = Join-Path $caseDir "CaptureProfilePlanTests.cs"
    $exe = Join-Path $caseDir "CaptureProfilePlanTests.exe"
    [IO.File]::WriteAllText($cs, $source, [Text.UTF8Encoding]::new($false))
    $compile = @(& $csc /nologo /utf8output /langversion:5 "/out:$exe" $cs 2>&1)
    $compile | Set-Content -LiteralPath (Join-Path $caseDir "compile.log") -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { $problems.Add("C1-plan-compile-failed"); return $problems }
    $result = @(& $exe 2>&1)
    $result | Set-Content -LiteralPath (Join-Path $caseDir "result.log") -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { $problems.Add("C1-plan-truth-table-failed"); return $problems }
    if (-not (($result -join [Environment]::NewLine) -match "CAPTURE-PROFILE-PLAN checks=\d+ failures=0")) { $problems.Add("C1-plan-count-missing") }
    return $problems
}

# D. summarizer fixture controls (scheme A)
function Write-Json([string]$path, $object) {
    $object | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
}
function New-CaptureRole([string]$roleDir, [string]$role, [string]$profile, [int]$rows, [int]$heavyInstalled, [string]$audit, [int]$motionRows, [bool]$exportComplete) {
    $null = New-Item -ItemType Directory -Force -Path $roleDir
    $collectors = @()
    $names = @("projectile-motion-trace", "hybrid-source-clock", "birth-group-trace", "stall-probe", "gun-visibility-probe", "player-shot-model-trace", "projectile-packet-observation", "teammate-presentation-hooks", "teammate-presentation-recorder")
    $kinds = @("audited", "audited", "audited", "no-harmony", "no-harmony", "no-harmony", "audited", "hook-counter", "no-harmony")
    for ($i = 0; $i -lt $names.Count; $i++) {
        $installed = ($heavyInstalled -eq ($i + 1))
        $collectors += [ordered]@{ name=$names[$i]; kind="heavy"; source="fixture"; requested=$installed;
            allowed=($profile -ne "Performance"); installed=$installed;
            reason=$(if ($installed) { "installed" } elseif ($profile -eq "Performance") { "profile-performance" } else { "not-requested" });
            patches=$(if ($kinds[$i] -eq "audited" -and $installed) { 2 } else { 0 });
            patchAudit=$(if ($i -eq 0 -and $audit -eq "unavailable") { "unavailable" } else { $kinds[$i] });
            executed=[ordered]@{ rows=$(if ($installed) { 5 } else { 0 }) } }
    }
    $collectors += [ordered]@{ name="enemy-laser-presentation-scan"; kind="heavy"; source="always"; requested=$true;
        allowed=($profile -ne "Performance"); installed=($profile -ne "Performance");
        reason=$(if ($profile -eq "Performance") { "profile-performance" } else { "installed" });
        patches=0; patchAudit="no-harmony"; executed=[ordered]@{ capturedSamples=0 } }
    $receipt = [ordered]@{ schema=1; phase="close"; profile=$profile; profileSource="argv"; profileExplicit=$true;
        profileAllowsMotion=($profile -ne "Performance");
        profileDisposition=$(if ($profile -eq "Performance") { "light" } elseif ($profile -eq "Motion") { "diagnostic" } else { "legacy" });
        diagnosticOnly=($profile -eq "Motion"); role=$role; writtenAtSeconds=61.0;
        mode=[ordered]@{ projectileCase="teammate-straight"; projectileInstance=$null; floorProgression=$false; fullRun=$false; combat=$false };
        frameTable=[ordered]@{ kind="light"; allowed=$true; requested=$true; requestedBy="runner"; rows=$rows; enabled=($rows -gt 0) };
        env=[ordered]@{}; collectors=$collectors; violations=@(); closeReason="probe-close" }
    Write-Json (Join-Path $roleDir "capture-profile.json") $receipt
    $tab = [char]9
    $lines = @(("seconds","deltaMs","frame","loading","wallClock","clockText","gc0","gc1","gc2","heapBytes","heapSizeBytes") -join $tab)
    for ($i = 0; $i -lt $rows; $i++) {
        $lines += ("{0:F3}{1}{2:F3}{1}{3}{1}False{1}2026-10-21T00:00:{4:00}.0000000+08:00{1}clock{1}{5}{1}0{1}0{1}1000000{1}2000000" -f ($i * 0.016), $tab, (16.0 + $i), (1000 + $i), ($i % 60), [math]::Floor($i / 2))
    }
    [IO.File]::WriteAllText((Join-Path $roleDir "frame-times.tsv"), ($lines -join [Environment]::NewLine) + [Environment]::NewLine)
    Write-Json (Join-Path $roleDir "frame-times-status.json") ([ordered]@{ enabled=$true; projectileCase=$true; rows=$rows; writtenAtSeconds=61; closeReason="probe-close"; captureProfile=$profile })
    if ($profile -eq 'Motion') {
        $trace = @("phase`tchannel`trole`tframe`ttick") + @(for ($i=0; $i -lt $motionRows; $i++) { "late`tteammate`t$role`t$i`t$i" })
        [IO.File]::WriteAllLines((Join-Path $roleDir 'projectile-motion.tsv'), [string[]]$trace)
    }
    Write-Json (Join-Path $roleDir "projectile-motion-status.json") ([ordered]@{ rows=$motionRows; omittedStates=0; maximumRows=200000; stop="probe-finished"; failed=$false; exportRows=$motionRows; exportComplete=$exportComplete })
}
function New-CaptureRun([string]$runDir, [string]$profile, [int]$rows, [int]$heavyInstalled, [string]$audit, [int]$motionRows, [bool]$exportComplete, [string]$status) {
    $null = New-Item -ItemType Directory -Force -Path $runDir
    $result = [ordered]@{ status=$status; failure=""; roles=@("A", "B"); probeProfile=$profile;
        captureProfile=$profile; diagnosticOnly=($profile -eq "Motion"); requestedFrameTiming=$true; captureEnv=[ordered]@{} }
    Write-Json (Join-Path $runDir "result.json") $result
    foreach ($role in @("A", "B")) { New-CaptureRole (Join-Path $runDir $role) $role $profile $rows $heavyInstalled $audit $motionRows $exportComplete }
}
function Invoke-Summarizer([string]$scriptPath, [string]$perfDir, [string]$motionDir, [string]$outDir) {
    $null = New-Item -ItemType Directory -Force -Path $outDir
    $output = @(& $scriptPath -PerformanceRun $perfDir -MotionRun $motionDir -OutputDirectory $outDir 2>&1)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $outDir "summarize.log") -Encoding utf8NoBOM
    return [pscustomobject]@{ exit=$exit; output=$output; jsonPath=(Join-Path $outDir "capture-profile-comparison.json"); mdPath=(Join-Path $outDir "capture-profile-comparison.md") }
}
function Get-Fact($object, [string]$path) {
    $current = $object
    foreach ($part in $path.Split(".")) {
        if ($null -eq $current) { return $null }
        $current = $current.$part
    }
    return $current
}
function Test-Summarize([string]$scriptPath) {
    $problems = [System.Collections.Generic.List[string]]::new()
    if (-not (Test-Path -LiteralPath $scriptPath -PathType Leaf)) { $problems.Add("D0-summarizer missing"); return $problems }
    $base = Join-Path $run ("fixtures-" + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Force -Path $base
    $perfOk = Join-Path $base "perf-ok"; $motionOk = Join-Path $base "motion-ok"
    New-CaptureRun $perfOk "Performance" 6 0 "audited" 0 $false "PASS"
    New-CaptureRun $motionOk "Motion" 6 1 "audited" 12 $true "PASS"
    $ok = Invoke-Summarizer $scriptPath $perfOk $motionOk (Join-Path $base "out-ok")
    if ($ok.exit -ne 0 -or -not (Test-Path -LiteralPath $ok.jsonPath)) { $problems.Add("D1-summarize-happy-run failed exit=" + $ok.exit); return $problems }
    $json = [IO.File]::ReadAllText($ok.jsonPath) | ConvertFrom-Json
    $md = if (Test-Path -LiteralPath $ok.mdPath) { [IO.File]::ReadAllText($ok.mdPath) } else { "" }
    if (-not (@("PASS", "ISOLATED") -contains (Get-Fact $json "performance.verdict"))) { $problems.Add("D1-performance-verdict=" + (Get-Fact $json "performance.verdict")) }
    $isolation = @(Get-Fact $json "performance.isolation")
    if ($isolation.Count -lt 10) { $problems.Add("D1-isolation-collector-count=" + $isolation.Count) }
    $violations = @($isolation | Where-Object { $_.verdict -ne "ISOLATED" })
    if ($violations.Count -ne 0) { $problems.Add("D1-isolation-verdicts=" + (($violations | ForEach-Object { $_.collector + ":" + $_.verdict }) -join ",")) }
    if (-not $md.Contains("SKIPPED_BY_PROFILE")) { $problems.Add("D1-md-skipped-by-profile-missing") }
    if ((Get-Fact $json "gcCriterion") -ne "gc0-delta") { $problems.Add("D1-gc-criterion-top=" + (Get-Fact $json "gcCriterion")) }
    $roleCriteria = @(@(Get-Fact $json "performance.roles") | ForEach-Object { $_.gcCriterion })
    if (@($roleCriteria | Where-Object { $_ -ne "gc0-delta" }).Count -ne 0) { $problems.Add("D1-gc-criterion-role=" + ($roleCriteria -join ",")) }
    if (-not $md.Contains("gc0-delta")) { $problems.Add("D1-md-gc-criterion missing") }
    if ((Get-Fact $json "performance.motionEvidence.motionTrace") -ne "SKIPPED_BY_PROFILE") { $problems.Add("D1-motion-evidence-not-skipped") }
    if ((Get-Fact $json "motion.diagnosticOnly") -ne $true) { $problems.Add("D1-motion-diagnostic-only-missing") }
    if ((Get-Fact $json "motion.verdict") -ne "PASS") { $problems.Add("D1-motion-verdict=" + (Get-Fact $json "motion.verdict")) }
    foreach ($path in @("conclusions.collectionIsolation", "conclusions.observerOverhead", "conclusions.productStutter")) {
        if ($null -eq (Get-Fact $json $path)) { $problems.Add("D1-conclusion-missing=" + $path) }
    }
    $lightPerf = Join-Path $base "perf-light-frame-table"; $lightMotion = Join-Path $base "motion-light"
    New-CaptureRun $lightPerf "Performance" 6 0 "no-harmony" 0 $false "PASS"
    New-CaptureRun $lightMotion "Motion" 6 1 "audited" 4 $true "PASS"
    $light = Invoke-Summarizer $scriptPath $lightPerf $lightMotion (Join-Path $base "out-light")
    $lightJson = if (Test-Path -LiteralPath $light.jsonPath) { [IO.File]::ReadAllText($light.jsonPath) | ConvertFrom-Json } else { $null }
    if ($light.exit -ne 0 -or $null -eq $lightJson) { $problems.Add("D2-light-frame-table-summarize-failed exit=" + $light.exit) }
    else {
        $lightViolations = @(@(Get-Fact $lightJson "performance.isolation") | Where-Object { $_.verdict -ne "ISOLATED" -and $_.verdict -ne "SKIPPED_BY_PROFILE" })
        if ($lightViolations.Count -ne 0) { $problems.Add("D2-light-frame-table-false-violation=" + (($lightViolations | ForEach-Object { $_.collector }) -join ",")) }
    }
    $violPerf = Join-Path $base "perf-violation"; $violMotion = Join-Path $base "motion-violation"
    New-CaptureRun $violPerf "Performance" 6 1 "audited" 0 $false "PASS"
    New-CaptureRun $violMotion "Motion" 6 1 "audited" 4 $true "PASS"
    $viol = Invoke-Summarizer $scriptPath $violPerf $violMotion (Join-Path $base "out-viol")
    $violJson = if (Test-Path -LiteralPath $viol.jsonPath) { [IO.File]::ReadAllText($viol.jsonPath) | ConvertFrom-Json } else { $null }
    $violMarkers = @(@(Get-Fact $violJson "performance.isolation") | Where-Object { $_.verdict -eq "VIOLATION" })
    if ($viol.exit -eq 0 -or $violMarkers.Count -eq 0) { $problems.Add("D3-violation-not-detected exit=" + $viol.exit + " markers=" + $violMarkers.Count) }
    $auditPerf = Join-Path $base "perf-audit-unavailable"; $auditMotion = Join-Path $base "motion-audit"
    New-CaptureRun $auditPerf "Performance" 6 0 "unavailable" 0 $false "PASS"
    New-CaptureRun $auditMotion "Motion" 6 1 "audited" 4 $true "PASS"
    $audit = Invoke-Summarizer $scriptPath $auditPerf $auditMotion (Join-Path $base "out-audit")
    $auditJson = if (Test-Path -LiteralPath $audit.jsonPath) { [IO.File]::ReadAllText($audit.jsonPath) | ConvertFrom-Json } else { $null }
    $auditMarkers = @(@(Get-Fact $auditJson "performance.isolation") | Where-Object { $_.verdict -eq "VIOLATION" -or $_.verdict -eq "INVALID" })
    if ($audit.exit -eq 0 -or $auditMarkers.Count -eq 0) { $problems.Add("D4-patch-audit-unavailable-not-detected exit=" + $audit.exit) }
    $headerPerf = Join-Path $base "perf-header-only"; $headerMotion = Join-Path $base "motion-header"
    New-CaptureRun $headerPerf "Performance" 0 0 "audited" 0 $false "PASS"
    New-CaptureRun $headerMotion "Motion" 6 1 "audited" 4 $true "PASS"
    $header = Invoke-Summarizer $scriptPath $headerPerf $headerMotion (Join-Path $base "out-header")
    $headerJson = if (Test-Path -LiteralPath $header.jsonPath) { [IO.File]::ReadAllText($header.jsonPath) | ConvertFrom-Json } else { $null }
    if ($header.exit -eq 0 -or $null -eq $headerJson -or (Get-Fact $headerJson "performance.verdict") -ne "INVALID") {
        $problems.Add("D5-header-only-not-invalid exit=" + $header.exit + " verdict=" + (Get-Fact $headerJson "performance.verdict"))
    }
    $emptyPerf = Join-Path $base "perf-empty-motion"; $emptyMotion = Join-Path $base "motion-empty"
    New-CaptureRun $emptyPerf "Performance" 6 0 "audited" 0 $false "PASS"
    New-CaptureRun $emptyMotion "Motion" 6 1 "audited" 0 $false "PASS"
    $empty = Invoke-Summarizer $scriptPath $emptyPerf $emptyMotion (Join-Path $base "out-empty")
    $emptyJson = if (Test-Path -LiteralPath $empty.jsonPath) { [IO.File]::ReadAllText($empty.jsonPath) | ConvertFrom-Json } else { $null }
    $emptyVerdict = Get-Fact $emptyJson "motion.verdict"
    if ($empty.exit -eq 0 -or -not (@("INVALID", "UNCOVERED") -contains $emptyVerdict)) { $problems.Add("D6-motion-empty-not-invalid exit=" + $empty.exit + " verdict=" + $emptyVerdict) }
    if ($null -eq $emptyJson -or -not ([IO.File]::ReadAllText($empty.jsonPath)).Contains("CAPTURE_PROFILE_MOTION_EMPTY")) { $problems.Add("D6-motion-empty-failure-name missing") }
    Push-Location -LiteralPath $base
    try {
        $rel = Invoke-Summarizer $scriptPath 'perf-ok' 'motion-ok' 'out-relative'
        if ($rel.exit -ne 0 -or !(Test-Path -LiteralPath $rel.mdPath)) { $problems.Add('D1-relative-inputs-and-output') }
    } finally { Pop-Location }
    if ((Get-Fact $json 'conclusions.observerOverhead') -ne 'UNMEASURED_OFFLINE') { $problems.Add('D1-whole-run-p95-is-not-observer-cost') }
    # Incomplete end B must not borrow end A's valid rows or profile. Change only synthetic inputs.
    foreach ($case in @('perf-open','perf-role','motion-profile','motion-missing','motion-empty','motion-failed','motion-short','trace-missing','trace-short','trace-other-role')) {
        $bad = Join-Path $base $case
        $isPerf = $case.StartsWith('perf-')
        New-CaptureRun $bad $(if ($isPerf) {'Performance'} else {'Motion'}) 6 $(if ($isPerf) {0} else {1}) 'audited' 12 $true 'PASS'
        $profilePath = Join-Path $bad 'B/capture-profile.json'; $statePath = Join-Path $bad 'B/projectile-motion-status.json'
        $p = [IO.File]::ReadAllText($profilePath) | ConvertFrom-Json; $s = [IO.File]::ReadAllText($statePath) | ConvertFrom-Json
        switch ($case) {
            'perf-open' { $p.phase='start' }
            'perf-role' { $p.role='A' }
            'motion-profile' { $p.profile='Full' }
            'motion-missing' { [IO.File]::Move($statePath, "$statePath.withheld") }
            'motion-empty' { $s.rows=$s.exportRows=0 }
            'motion-failed' { $s.failed=$true }
            'motion-short' { $s.exportRows=1 }
            'trace-other-role' { Copy-Item -LiteralPath (Join-Path $bad 'A/projectile-motion.tsv') -Destination (Join-Path $bad 'B/projectile-motion.tsv') }
            'trace-missing' { $tsv=Join-Path $bad 'B/projectile-motion.tsv'; [IO.File]::Move($tsv, "$tsv.withheld") }
            'trace-short' { [IO.File]::WriteAllLines((Join-Path $bad 'B/projectile-motion.tsv'), [string[]]@("phase`tchannel`trole`tframe`ttick", "late`tteammate`tB`t0`t0")) }
        }
        Write-Json $profilePath $p
        if ($case -ne 'motion-missing') { Write-Json $statePath $s }
        $res = Invoke-Summarizer $scriptPath $(if ($isPerf) {$bad} else {$perfOk}) $(if ($isPerf) {$motionOk} else {$bad}) (Join-Path $base "out-$case")
        $report = [IO.File]::ReadAllText($res.jsonPath) | ConvertFrom-Json
        $section = if ($isPerf) { $report.performance } else { $report.motion }
        $other = if ($isPerf) { $report.motion } else { $report.performance }
        if ($other.verdict -ne 'PASS' -or $other.reasons.Count -ne 0) { $problems.Add("D7-unaffected-profile-$case") }
        if ($res.exit -eq 0 -or $section.verdict -ne 'INVALID' -or $report.conclusions.collectionIsolation -eq 'ISOLATED' -or
            !($section.reasons -match 'role=B') -or ![IO.File]::ReadAllText($res.mdPath).Contains('role=B')) { $problems.Add("D7-missed-$case") }
    }
    return $problems
}

# baseline gate
$runnerProblems = @()
try { $runnerProblems = @(Test-Runner $runnerText) } catch { $runnerProblems = @("A0-runner-check-exception " + $_.Exception.Message) }
foreach ($problem in $runnerProblems) { Check $false $problem }
if ($runnerProblems.Count -eq 0) { Check $true "A-runner-capture-profile" }
$probeProblems = @()
try { $probeProblems = @(Test-Probe $probeText) } catch { $probeProblems = @("B0-probe-check-exception " + $_.Exception.Message) }
foreach ($problem in $probeProblems) { Check $false $problem }
if ($probeProblems.Count -eq 0) { Check $true "B-probe-capture-profile" }
$planProblems = @()
try { $planProblems = @(Test-PlanLogic $probeText) } catch { $planProblems = @("C0-plan-check-exception " + $_.Exception.Message) }
foreach ($problem in $planProblems) { Check $false $problem }
if ($planProblems.Count -eq 0) { Check $true "C-plan-logic" }
$summaryProblems = @()
try { $summaryProblems = @(Test-Summarize $summarizePath) } catch { $summaryProblems = @("D0-summarize-check-exception " + $_.Exception.Message) }
foreach ($problem in $summaryProblems) { Check $false $problem }
if ($summaryProblems.Count -eq 0) { Check $true "D-summarizer-fixtures" }

# E. 14 mutants (scheme A)
$mutantsCaught = 0
$mutantsExpected = 17
$mutantsRan = $false
if ($script:failures.Count -eq 0) {
    $mutantsRan = $true
    function Get-MutantProblems([string]$file, [string]$before, [string]$after) {
        if ($file -eq "runner") {
            if (-not $runnerText.Contains($before)) { return @("MUTANT-ANCHOR-MISSING") }
            return @(Test-Runner ($runnerText.Replace($before, $after)))
        } elseif ($file -eq "probe") {
            if (-not $probeText.Contains($before)) { return @("MUTANT-ANCHOR-MISSING") }
            return @(Test-Probe ($probeText.Replace($before, $after)))
        } elseif ($file -eq "plan") {
            if (-not $probeText.Contains($before)) { return @("MUTANT-ANCHOR-MISSING") }
            return @(Test-PlanLogic ($probeText.Replace($before, $after)))
        } else {
            if (-not $summarizeText.Contains($before)) { return @("MUTANT-ANCHOR-MISSING") }
            $mutantPath = Join-Path $run ("summarize-mutant-" + [guid]::NewGuid().ToString('N') + ".ps1")
            [IO.File]::WriteAllText($mutantPath, $summarizeText.Replace($before, $after))
            try { return @(Test-Summarize $mutantPath) } finally { Remove-Item -LiteralPath $mutantPath -ErrorAction SilentlyContinue }
        }
    }
    $mutationMatrix = @(
        @{ n="m01-drop-motion-guard"; f="runner"; b='if ($ProbeProfile -eq ''Performance'' -and $ProjectileMotionTrace) {'; a='if ($false) {' },
        @{ n="m02-drop-profile-argv"; f="runner"; b='if ($ProbeProfile -ne ''Full'') { $extra += @(''-etgm-capture-profile'', $ProbeProfile) }'; a='' },
        @{ n="m03-no-teammate-off"; f="runner"; b='if ($teammateCaptureEffective -eq ''off'' -and $TeammateCapture -ne ''off'') {'; a='if ($false) {' },
        @{ n="m04-drop-motion-install-gate"; f="probe"; b="if (motionCapture) InstallProjectileMotionTrace(observation);"; a="InstallProjectileMotionTrace(observation);" },
        @{ n="m05-drop-teammate-hooks-gate"; f="probe"; b="if (!CaptureProfilePlan.AllowsMotion(captureProfile))"; a="if (false)" },
        @{ n="m06-drop-recorder-profile-condition"; f="probe"; b="if (FloorProgressionMode && !teammateCaptureOff && CaptureProfilePlan.AllowsMotion(captureProfile))"; a="if (FloorProgressionMode && !teammateCaptureOff)" },
        @{ n="m07-forge-installed-false"; f="probe"; b='if (collector == "projectile-motion-trace") return projectileMotionRows != null;'; a='if (collector == "projectile-motion-trace") return false;' },
        @{ n="m08-drop-finish-self-check"; f="probe"; b="FAIL capture-profile-violation"; a="CAPTURE-PROFILE-VIOLATION" },
        @{ n="m09-status-no-profile"; f="probe"; b='captureProfileAllowsMotion'; a='captureProfileMotionAllowed' },
        @{ n="m10-no-auto-frame-timing"; f="runner"; b='$requestedFrameTiming = [bool]$FrameTiming -or ($ProbeProfile -eq ''Performance'')'; a='$requestedFrameTiming = [bool]$FrameTiming' },
        @{ n="m11-drop-h10-gate"; f="probe"; b="if (CaptureProfilePlan.AllowsMotion(captureProfile)) ObserveEnemyLaserPresentation();"; a="ObserveEnemyLaserPresentation();" },
        @{ n="m12-violation-ignores-allowed"; f="plan"; b="if (allowed) return false;"; a="if (true) return false;" },
        @{ n="m13-summarize-no-skipped"; f="summarize"; b="SKIPPED_BY_PROFILE"; a="NOT_APPLICABLE" },
        @{ n="m14-summarize-no-motion-empty"; f="summarize"; b="CAPTURE_PROFILE_MOTION_EMPTY"; a="MOTION_MISSING" },
        @{ n="m15-drop-tick-alloc-receipt"; f="runner"; b='ETGM_TICK_ALLOC=$env:ETGM_TICK_ALLOC; '; a='' },
        @{ n="m16-drop-tick-world-receipt"; f="runner"; b='ETGM_TICK_WORLD=$env:ETGM_TICK_WORLD; '; a='' },
        @{ n="m17-drop-tick-detail-receipt"; f="runner"; b='ETGM_TICK_DETAIL_LINES=$env:ETGM_TICK_DETAIL_LINES; '; a='' }
    )
    foreach ($m in $mutationMatrix) {
        $problems = @()
        try { $problems = @(Get-MutantProblems $m.f $m.b $m.a) } catch { $problems = @("MUTANT-CHECK-EXCEPTION " + $_.Exception.Message) }
        if (@($problems | Where-Object { $_ -eq "MUTANT-ANCHOR-MISSING" }).Count -gt 0) {
            Check $false ("E-mutant-anchor-missing " + $m.n)
        } elseif ($problems.Count -gt 0) {
            $mutantsCaught++
            Write-Output ("MUTANT-CAUGHT " + $m.n)
        } else {
            Check $false ("E-mutant-survived " + $m.n)
        }
    }
} else {
    Write-Output "MUTANTS-SKIPPED (baseline not green)"
}

$summary = [ordered]@{ schema=1; checks=$script:checks; failures=$script:failures; mutantsExpected=$mutantsExpected;
    mutantsCaught=$(if ($mutantsRan) { $mutantsCaught } else { $null }); mutantsRan=$mutantsRan;
    runnerPath=$runnerPath; probePath=$probePath; summarizePath=$summarizePath }
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run "result.json") -Encoding utf8NoBOM
if ($script:failures.Count -gt 0) {
    Write-Output ("capture-profile offline gate FAILED checks=" + $script:checks + " failures=" + $script:failures.Count)
    exit 1
}
if ($mutantsRan -and $mutantsCaught -ne $mutantsExpected) {
    Write-Output ("capture-profile offline gate FAILED mutants=" + $mutantsCaught + "/" + $mutantsExpected)
    exit 1
}
Write-Output ("PASS capture-profile checks=" + $script:checks + " mutants=" + $mutantsCaught)
exit 0
