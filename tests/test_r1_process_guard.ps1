param([switch]$Worker, [string]$SignalFile = '')

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$guardSource = Join-Path $PSScriptRoot 'R1ProcessGuard.cs'
if (-not ('R1ProcessGuard' -as [type])) { Add-Type -Path $guardSource }
$shellPath = if (Test-Path -LiteralPath (Join-Path $PSHOME 'pwsh.exe')) {
    Join-Path $PSHOME 'pwsh.exe'
} else { Join-Path $PSHOME 'powershell.exe' }
function Start-BenignChild {
    Start-Process -FilePath $shellPath -ArgumentList '-NoProfile','-NonInteractive','-Command','Start-Sleep -Seconds 60' `
        -WindowStyle Hidden -PassThru
}
if ($Worker) {
    $job = New-Object R1ProcessGuard
    $child = Start-BenignChild
    $job.Own($child)
    [pscustomobject]@{parent=$PID; child=$child.Id; started=$child.StartTime.ToUniversalTime().ToString('O')} |
        ConvertTo-Json | Set-Content -LiteralPath $SignalFile -Encoding UTF8
    # Deliberately omit Dispose: the OS must close the job on runner exit.
    [Environment]::Exit(0)
}
$output = Join-Path $project ('build\next-round\r1-safety-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $output
$results = New-Object 'System.Collections.Generic.List[object]'
function Assert-Safety([bool]$Passed, [string]$Name) {
    $results.Add([pscustomobject]@{case=$Name; passed=$Passed})
    Write-Output "$Name=$Passed"
    if (-not $Passed) { throw "R1 safety regression: $Name" }
}
$unowned = $owned = $workerProcess = $job = $null
try {
    $gameBefore = @(Get-CimInstance Win32_Process -Filter "Name='EtG.exe'" | Select-Object ProcessId,CreationDate)
    $rejected = $false
    try { & (Join-Path $PSScriptRoot 'run_r1_dungeon.ps1') -TestLayout probe -CaseSet probe }
    catch { $rejected = $_.Exception.Message.StartsWith('R1_LAUNCH_DISABLED:') }
    Assert-Safety $rejected 'launch-requires-explicit-switch'
    $unowned = Start-BenignChild
    $owned = Start-BenignChild
    $job = New-Object R1ProcessGuard
    Assert-Safety ($job.CursorIsSafe()) 'desktop-cursor-starts-unconfined'
    $job.Own($owned)
    $job.Dispose()
    Assert-Safety ($owned.WaitForExit(5000)) 'dispose-stops-owned-helper'
    Assert-Safety (-not $unowned.HasExited) 'unowned-helper-untouched'
    $signal = Join-Path $output 'abrupt-exit-child.json'
    $workerProcess = Start-Process -FilePath $shellPath -ArgumentList '-NoProfile','-NonInteractive','-File',`
        "`"$PSCommandPath`"",'-Worker','-SignalFile',"`"$signal`"" -WindowStyle Hidden -PassThru
    Assert-Safety ($workerProcess.WaitForExit(15000)) 'worker-exits-without-dispose'
    Assert-Safety (Test-Path -LiteralPath $signal) 'worker-registered-its-owned-child'
    $record = Get-Content -LiteralPath $signal -Raw | ConvertFrom-Json
    $survivor = Get-Process -Id $record.child -ErrorAction SilentlyContinue
    if ($survivor -and $survivor.StartTime.ToUniversalTime().ToString('O') -eq $record.started) {
        $null = $survivor.WaitForExit(5000)
        Assert-Safety $survivor.HasExited 'runner-exit-stops-owned-helper'
    } else { Assert-Safety $true 'runner-exit-stops-owned-helper' }
    Assert-Safety (-not $unowned.HasExited) 'runner-exit-leaves-unowned-helper'
    $gameAfter = @(Get-CimInstance Win32_Process -Filter "Name='EtG.exe'" | Select-Object ProcessId,CreationDate)
    Assert-Safety (@(Compare-Object $gameBefore $gameAfter -Property ProcessId,CreationDate).Count -eq 0) 'no-game-process-started-or-stopped'
}
finally {
    if ($job) { $job.Dispose() }
    foreach ($process in @($owned,$unowned,$workerProcess)) {
        if ($process -and -not $process.HasExited) {
            Stop-Process -InputObject $process
            $null = $process.WaitForExit(5000)
        }
    }
    $results | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'results.json') -Encoding UTF8
    Get-FileHash -LiteralPath $guardSource,$PSCommandPath -Algorithm SHA256 |
        Export-Csv -LiteralPath (Join-Path $output 'inputs.csv') -NoTypeInformation -Encoding UTF8
}
Write-Output "R1_SAFETY_OFFLINE_RESULTS $output"
