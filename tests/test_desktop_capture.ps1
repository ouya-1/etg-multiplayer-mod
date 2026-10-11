$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$root = Join-Path $project ('build\desktop-capture-tests-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $root
$files = @('ProbeDesktopCapture.cs','DesktopCaptureRequestTests.cs','ProbeWindowCapture.cpp',
    'ProbeWindowCapturePhaseStub.cpp','build_probe_window_capture.ps1','test_desktop_capture.ps1',
    'run_real_play_probe.ps1','RealPlayBossRush.cs')
$manifest = foreach ($name in $files) {
    $target = Join-Path $root $name
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $target
    [pscustomobject]@{path=$name; sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$manifest | Export-Csv -LiteralPath (Join-Path $root 'inputs.csv') -NoTypeInformation -Encoding utf8
$managed = [IO.File]::ReadAllText((Join-Path $root 'ProbeDesktopCapture.cs'))
$runner = [IO.File]::ReadAllText((Join-Path $root 'run_real_play_probe.ps1'))
$rush = [IO.File]::ReadAllText((Join-Path $root 'RealPlayBossRush.cs'))
if (-not $runner.Contains('[ValidateRange(60,1800)][int]$TimeoutSeconds') -or
    -not $rush.Contains('now - previousAt >= .25f')) {
    throw 'Capture capacity requires review for changed duration or sampling contract'
}
$recorded = Join-Path $project 'build/real-play-20261007-013507-707/A/capture-requests/001001.json'
$recordedCopy = Join-Path $root '001001.json'
Copy-Item -LiteralPath $recorded -Destination $recordedCopy
[ordered]@{source=$recorded; sha256=(Get-FileHash -LiteralPath $recordedCopy).Hash} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'recorded-request.json') -Encoding utf8
$native = [IO.File]::ReadAllText((Join-Path $root 'ProbeWindowCapture.cpp'))
$managedPhases = [regex]::Match($managed, '(?s)enum NativeCapturePhase\s*\{(.*?)\}').Groups[1].Value -replace '\s', ''
$nativePhases = [regex]::Match($native, '(?s)enum class NativeCapturePhase : LONG\s*\{(.*?)\}').Groups[1].Value -replace '\s', ''
if (-not $managedPhases -or $managedPhases -ne $nativePhases) { throw 'Capture phase ABI mismatch' }
foreach ($pair in @(
    @('DeviceCreate','D3D11CreateDevice'), @('Map','context->Map'), @('Encode','CoCreateInstance'),
    @('SessionStart','session.StartCapture'), @('FrameClose','frame.Close'),
    @('ActivationFactory','get_activation_factory<'), @('CaptureItem','interop->CreateForWindow')
)) {
    if ($native.IndexOf("EnterPhase(phase, NativeCapturePhase::$($pair[0]));") -lt 0 -or
        $native.IndexOf("EnterPhase(phase, NativeCapturePhase::$($pair[0]));") -gt $native.IndexOf($pair[1])) {
        throw "Capture phase not recorded before operation: $($pair[0])"
    }
}
if ($native.IndexOf('EnterPhase(phase, NativeCapturePhase::CaptureItem);') -lt
    $native.IndexOf('get_activation_factory<')) {
    throw 'CaptureItem incorrectly includes factory activation'
}
& (Join-Path $root 'build_probe_window_capture.ps1') -Source (Join-Path $root 'ProbeWindowCapturePhaseStub.cpp') -OutputDirectory $root
$exe = Join-Path $root 'RequestTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -target:exe `
    -main:DesktopCaptureRequestTests "-out:$exe" -r:System.Drawing.dll -r:System.Runtime.Serialization.dll `
    (Join-Path $root 'ProbeDesktopCapture.cs') (Join-Path $root 'DesktopCaptureRequestTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Desktop capture request test compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $root 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Desktop capture request tests failed' }
& $exe recorded-request $recordedCopy | Tee-Object -FilePath (Join-Path $root 'recorded-request.log')
if ($LASTEXITCODE -ne 0) { throw 'Recorded capture request rejected' }
$mutations = foreach ($mutation in @(
    @{name='old-capacity'; old='request.Sequence > MaxRequests'; new='request.Sequence > 1000'; failure='Capture sequence contract: 1001'},
    @{name='capacity-off-by-one'; old='request.Sequence > MaxRequests'; new='request.Sequence >= MaxRequests'; failure='Capture sequence contract: 8200'},
    @{name='unbounded-capacity'; old='request.Sequence > MaxRequests'; new='false'; failure='Capture sequence contract: 8201'}
)) {
    if ([regex]::Matches($managed, [regex]::Escape($mutation.old)).Count -ne 1) {
        throw "Capture mutation anchor mismatch: $($mutation.name)"
    }
    $source = Join-Path $root "$($mutation.name).cs"
    [IO.File]::WriteAllText($source, $managed.Replace($mutation.old, $mutation.new))
    $mutantExe = Join-Path $root "$($mutation.name).exe"
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -target:exe `
        -main:DesktopCaptureRequestTests "-out:$mutantExe" -r:System.Drawing.dll -r:System.Runtime.Serialization.dll `
        $source (Join-Path $root 'DesktopCaptureRequestTests.cs') *> (Join-Path $root "$($mutation.name)-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "Capture mutant did not compile: $($mutation.name)" }
    $text = (& $mutantExe 2>&1 | Out-String)
    $exit = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $root "$($mutation.name).log") -Encoding utf8
    if ($exit -ne 1 -or -not $text.Contains($mutation.failure)) {
        throw "Capture mutant missed expected assertion: $($mutation.name)"
    }
    [pscustomobject]@{name=$mutation.name; compiled=$true; completed=$true; exitCode=$exit; assertion=$mutation.failure}
}
foreach ($case in @('watch-timeout','watch-cancelled','watch-native-phase','watch-diagnostic-error')) {
    $child = $null
    try {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $child = Start-Process -FilePath $exe -ArgumentList $case -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $root "$case.stdout.txt") `
            -RedirectStandardError (Join-Path $root "$case.stderr.txt")
        if (-not $child.WaitForExit(5000)) { throw "Capture watchdog test stalled: $case" }
        $timer.Stop()
        $expected = if ($case -eq 'watch-cancelled') { 0 } else { 1 }
        if ($child.ExitCode -ne $expected) { throw "Capture watchdog exit mismatch: $case" }
        if ($case -eq 'watch-timeout' -and
            [IO.File]::ReadAllText((Join-Path $root "$case.stderr.txt")).Trim() -ne 'Desktop capture batch exceeded time bound') {
            throw 'Capture watchdog timeout was not the expected failure'
        }
        $stderr = [IO.File]::ReadAllText((Join-Path $root "$case.stderr.txt"))
        if ($case -eq 'watch-native-phase' -and
            -not $stderr.Contains('CAPTURE_DIAGNOSTIC sequence=0 managedPhase=window-native nativeLastEntered=Map')) {
            throw 'Native phase was not observed through the real by-ref ABI'
        }
        if ($case -eq 'watch-diagnostic-error' -and
            -not $stderr.Contains('CAPTURE_DIAGNOSTIC_FAILED ArgumentException')) {
            throw 'Diagnostic failure was not distinguished from original watchdog failure'
        }
        "$case exit=$($child.ExitCode) elapsedMs=$($timer.ElapsedMilliseconds)" |
            Tee-Object -FilePath (Join-Path $root 'watch.log') -Append
    } finally {
        if ($child) {
            if (-not $child.HasExited) { $child.Kill(); $null = $child.WaitForExit(5000) }
            $child.Dispose()
        }
    }
}
[ordered]@{passed=$true; nativeUnityExecution=$false; nativeGraphicsCapture=$false;
    requestChecks=22; monitorChecks=12; watchdogCases=4; phaseAbiChecked=$true;
    recordedRequestSequence=1001; capacityContractChecked=$true; mutations=@($mutations)} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8
Write-Output 'Offline helper/ABI checks only; no game FPS/network/stability measurements.'
Write-Output "EVIDENCE $root"
