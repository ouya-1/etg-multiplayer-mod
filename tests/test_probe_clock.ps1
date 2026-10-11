$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/probe-clock-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$hashes = @{}
foreach ($name in @('RealPlayClock.cs','ProbeClockTests.cs','RealPlayProbe.cs','run_real_play_probe.ps1','test_probe_clock.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $out
    $hashes[$name] = (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash
}
$hashes | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'clock.exe'
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
& $compiler -nologo -utf8output -langversion:5 -define:PROBE_CLOCK_STUB "-out:$exe" `
    (Join-Path $out 'RealPlayClock.cs') (Join-Path $out 'ProbeClockTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Clock test compile failed' }
$result = @(& $exe)
$result | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Clock tests failed' }
$count = [regex]::Match(($result -join "`n"), 'PROBE-CLOCK checks=(\d+) failures=0')
if (-not $count.Success) { throw 'Missing clock test count' }
$probe = [IO.File]::ReadAllText((Join-Path $out 'RealPlayProbe.cs'))
$runner = [IO.File]::ReadAllText((Join-Path $out 'run_real_play_probe.ps1'))
if (-not $probe.Contains('SampleProbeClock(DateTimeOffset.Now);') -or
    -not $probe.Contains('probeClockIso + "') -or
    $probe -notmatch '\+\s*probeClockText\s*\+\s*"\t"\s*\+\s*gc0\s*\);') {
    throw 'Clock not sampled from system time and written to frame log'
}
if ([regex]::Matches($runner, "'RealPlayClock.cs'").Count -ne 2) {
    throw 'Clock input not frozen and compiled'
}
$awake = [regex]::Match($probe, '(?ms)^    private void Awake\(\).*?^    \}').Value
if (-not $awake.EndsWith("        probeClockInitialized = true;`r`n    }") -and
    -not $awake.EndsWith("        probeClockInitialized = true;`n    }")) {
    throw 'Clock readiness must follow completed probe initialization'
}
if ($probe.Contains('ordinaryClock.SetValue') -or
    $probe -notmatch 'private void CloseProbeLogs\(\)\s*\{\s*StopProbeClock\(\);') {
    throw 'Clock suppression must be released at probe shutdown'
}
if (-not $probe.Contains('useProductClock = Arg("-etgm-clock-source") == "product";') -or
    -not $runner.Contains("[ValidateSet('probe','product')][string]`$ClockSource = 'probe'") -or
    -not $runner.Contains("`$argsList += @('-etgm-clock-source',`$ClockSource)") -or
    -not $runner.Contains('clockSource=$ClockSource;')) {
    throw 'Clock source must be validated, passed to the fixture and recorded'
}
$source = [IO.File]::ReadAllText((Join-Path $out 'RealPlayClock.cs'))
$mutations = @(
    @{ Name='startup'; Before='if (!probeClockInitialized) return;'; After='{}';
        Expected='FAIL failed startup does not take clock ownership' },
    @{ Name='release'; Before='field.SetValue(previous, ordinaryClockPrevious);'; After='{}';
        Expected='FAIL disable restores ordinary clock' },
    @{ Name='previous-value'; Before='ordinaryClockPrevious = previous;'; After='ordinaryClockPrevious = false;';
        Expected='FAIL preexisting suppression restored without recapture' },
    @{ Name='missing-instance'; Before='EtgMultiplayerPlugin current = EtgMultiplayerPlugin.Instance;';
        After='EtgMultiplayerPlugin current = EtgMultiplayerPlugin.Instance; if (current == null) return;';
        Expected='FAIL missing singleton restores former owner' },
    @{ Name='replacement'; Before='if (ReferenceEquals(current, ordinaryClockOwner)) return;'; After='if (ordinaryClockOwner != null) return;';
        Expected='FAIL replacement restores old owner and acquires new owner' },
    @{ Name='stop'; Before='probeClockInitialized = false;'; After='{}';
        Expected='FAIL destroy stops later sampling and restores clock' },
    @{ Name='disabled-label'; Before='probeClockLabel = null;'; After='{}';
        Expected='FAIL disabled clock cannot retake ownership without sample' },
    @{ Name='acquire'; Before='field.SetValue(current, true);'; After='{}';
        Expected='FAIL initialized sample takes clock ownership' },
    @{ Name='product-ownership'; Before='if (useProductClock)'; After='if (false)';
        Expected='FAIL product mode releases former probe ownership' },
    @{ Name='product-overlay'; Before='if (useProductClock || !probeClockInitialized'; After='if (!probeClockInitialized';
        Expected='FAIL product mode never draws stale probe label' },
    @{ Name='product-label'; Before='useProductClock ? null : (role == "A"'; After='(role == "A"';
        Expected='FAIL product mode retains log sample without overlay label' }
)
foreach ($mutation in $mutations) {
    if (-not $source.Contains($mutation.Before)) { throw "Missing mutation anchor: $($mutation.Name)" }
    $path = Join-Path $out ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($path, $source.Replace($mutation.Before, $mutation.After))
    $target = Join-Path $out ($mutation.Name + '.exe')
    & $compiler -nologo -utf8output -langversion:5 -define:PROBE_CLOCK_STUB "-out:$target" `
        $path (Join-Path $out 'ProbeClockTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $out ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Clock mutant compilation failed: $($mutation.Name)" }
    $output = @(& $target)
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($mutation.Name + '.log'))
    if ($code -eq 0 -or $output -notcontains $mutation.Expected) {
        throw "Clock mutation not rejected at expected check: $($mutation.Name)"
    }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
[ordered]@{passed=$true; nativeUnityExecution=$false; checks=[int]$count.Groups[1].Value;
    wiringChecks=5; mutations=$mutations.Count} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$global:LASTEXITCODE = 0
Write-Output "PROBE-CLOCK PASS $out (offline; no FPS/network evidence)"
