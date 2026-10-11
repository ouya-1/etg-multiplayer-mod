# Bounded child-process launcher for the independent AppID 480 host, inside our sandbox only.
param([Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9_-]{1,64}$')][string]$RunId)
$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or -not (Test-Path 'C:\EtgmInput\sandbox-marker.txt')) {
    throw 'Not the configured sandbox.'
}
$job = Get-Content -LiteralPath "C:\EtgmInput\jobs\$RunId.json" -Raw | ConvertFrom-Json
if ($job.executable -ne 'C:\EtgmPair\SteamPairHost.exe' -or $job.workingDirectory -ne 'C:\EtgmPair' -or
    $job.timeoutSeconds -lt 10 -or $job.timeoutSeconds -gt 1830) { throw 'Invalid sandbox pair job.' }
if ((Get-FileHash -LiteralPath $job.executable).Hash -ne $job.sha256) { throw 'Pair executable hash mismatch.' }
if ((Get-Content -LiteralPath 'C:\EtgmPair\steam_appid.txt' -Raw).Trim() -ne '480') { throw 'Wrong independent AppID.' }
& 'C:\EtgmInput\Sandbox480Status.ps1'
$ready = Get-Content -LiteralPath 'C:\EtgmOutput\steam-readiness.json' -Raw | ConvertFrom-Json
if ($ready.status -ne 'READY_FOR_PAIR') { throw 'Sandbox Steam is not ready or another app is running.' }
$out = "C:\EtgmOutput\$RunId"
if (Test-Path $out) { throw 'Refusing to overwrite existing guest run evidence.' }
New-Item -ItemType Directory -Path $out | Out-Null
$report = [ordered]@{status='STARTED';runId=$RunId;productVerified=$false;appId=480}
$child = $null
try {
    $child = Start-Process -FilePath $job.executable -WorkingDirectory $job.workingDirectory -ArgumentList $job.arguments -PassThru -RedirectStandardOutput "$out\stdout.txt" -RedirectStandardError "$out\stderr.txt"
    # Windows PowerShell 5.1 needs the handle retained before waiting, or ExitCode can be null.
    $null = $child.Handle
    $report.pid = $child.Id
    if (-not $child.WaitForExit([int]$job.timeoutSeconds * 1000)) {
        $child.Kill()
        $child.WaitForExit()
        throw 'Only this test child was stopped after its watchdog expired.'
    }
    $report.exitCode = $child.ExitCode
    $report.status = if ($child.ExitCode -eq 0) { 'EXITED_OK' } else { 'EXITED_ERROR' }
} catch {
    $report.status = 'FAILED'
    $report.errorType = $_.Exception.GetType().Name
    $report.error = $_.Exception.Message
} finally {
    if ($null -ne $child) {
        if (-not $child.HasExited) { $child.Kill(); $child.WaitForExit() }
        $child.Dispose()
    }
    $report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$out\worker-result.json" -Encoding UTF8
}
if ($report.status -ne 'EXITED_OK') { exit 1 }
