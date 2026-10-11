# Test-only 480 relay launcher; no game or credential data is copied into the sandbox.
param([Parameter(Mandatory=$true)][ValidatePattern('^relay-[A-Za-z0-9_-]{1,64}$')][string]$RunName)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required; Windows PowerShell is not supported by this runner.' }
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or -not (Test-Path 'C:\EtgmInput\sandbox-marker.txt')) { throw 'Wrong sandbox.' }
& 'C:\EtgmInput\Sandbox480Status.ps1'
$ready = Get-Content 'C:\EtgmOutput\steam-readiness.json' -Raw | ConvertFrom-Json
if ($ready.status -ne 'READY_FOR_PAIR') { throw 'Sandbox Steam not ready or busy.' }
$src = "C:\EtgmInput\$RunName"
$dest = "C:\EtgmRelay\$RunName"
$out = "C:\EtgmOutput\$RunName"
if (Test-Path $dest) { throw 'Preserving existing relay installation.' }
$cfg = Get-Content "$src\join.json" -Raw | ConvertFrom-Json
if ($cfg.role -ne 'join' -or $cfg.localId -ne $ready.expectedSteamId -or $cfg.localId -eq $cfg.remoteId -or
    $cfg.ipc -ne "$out\B" -or $cfg.timeout -lt 30 -or $cfg.timeout -gt 1800 -or $cfg.virtualPort -ne 27849) { throw 'Relay config rejected.' }
$files = @('SteamGameRelay.exe','steam_api64.dll','steam_appid.txt','etgm_steamnet_bridge.dll','etgm_steamnet_bridge.dll.build.txt')
$hashes = Get-Content "$src\package\package.json" -Raw | ConvertFrom-Json
if (@($hashes.PSObject.Properties).Count -ne $files.Count) { throw 'Relay manifest shape rejected.' }
New-Item -ItemType Directory -Path $dest | Out-Null
foreach ($name in $files) {
    $expected = $hashes.$name
    if (-not $expected -or (Get-FileHash "$src\package\$name").Hash -ne $expected) { throw 'Relay input hash mismatch.' }
    Copy-Item "$src\package\$name" "$dest\$name"
    if ((Get-FileHash "$dest\$name").Hash -ne $expected) { throw 'Relay copied hash mismatch.' }
}
if ((Get-Content "$dest\steam_appid.txt" -Raw).Trim() -ne '480' -or
    $hashes.'steam_api64.dll' -ne 'e6d9bafb9a41e42fba7b21553db49f8719027af3f0deb23ff86cfc44d60e776d') { throw 'Wrong AppID/runtime.' }
Copy-Item "$src\package\package.json" "$dest\package.json"
Copy-Item "$src\join.json" "$dest\join.json"
$child = $null
$report = [ordered]@{ status='STARTED'; appId=480; gameNativeSnsVerified=$false }
try {
    $child = Start-Process "$dest\SteamGameRelay.exe" -WindowStyle Hidden -WorkingDirectory $dest -ArgumentList @("$dest\join.json") -PassThru -RedirectStandardOutput "$out\guest-stdout.txt" -RedirectStandardError "$out\guest-stderr.txt"
    $null = $child.Handle
    $report.pid = $child.Id
    if (-not $child.WaitForExit(([int]$cfg.timeout + 20) * 1000)) { throw 'Relay watchdog expired.' }
    $report.exitCode = $child.ExitCode
    $report.status = if ($child.ExitCode -eq 0) { 'EXITED_OK' } else { 'EXITED_ERROR' }
} catch { $report.status='FAIL'; $report.error=$_.Exception.Message }
finally {
    if ($null -ne $child) { if (-not $child.HasExited) { $child.Kill(); $child.WaitForExit() }; $child.Dispose() }
    $report | ConvertTo-Json | Set-Content "$out\worker-result.json" -Encoding UTF8
}
if ($report.status -ne 'EXITED_OK') { exit 1 }
