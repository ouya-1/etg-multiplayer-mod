# Read-only Steam readiness in the explicitly configured temporary sandbox.
$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or -not (Test-Path 'C:\EtgmInput\sandbox-marker.txt') -or
    -not (Test-Path 'C:\EtgmOutput')) { throw 'Not the configured EtGM test sandbox.' }
$result = [ordered]@{ status='NOT_READY'; utc=[DateTime]::UtcNow.ToString('o'); sandboxUser=$true
    appId=480; productVerified=$false; hasActiveAccount=$false; sameSession=$false; runningAppIds=@() }
try {
    $result.sandboxMarker = (Get-Content -LiteralPath 'C:\EtgmInput\sandbox-marker.txt' -Raw).Trim()
    $steam = @(Get-Process -Name steam -ErrorAction SilentlyContinue)
    $result.steamProcessCount = $steam.Count
    $result.steamWebHelperCount = @(Get-Process -Name steamwebhelper -ErrorAction SilentlyContinue).Count
    $result.steamExecutableExists = Test-Path (Join-Path ${env:ProgramFiles(x86)} 'Steam\steam.exe')
    $result.steamActiveRegistryPresent = Test-Path 'HKCU:\Software\Valve\Steam\ActiveProcess'
    $active = if ($result.steamActiveRegistryPresent) {
        Get-ItemProperty -LiteralPath 'HKCU:\Software\Valve\Steam\ActiveProcess'
    } else { $null }
    $result.hasActiveAccount = [bool]($active.ActiveUser -and $active.pid)
    $result.sameSession = $steam.Count -eq 1 -and $steam[0].Id -eq $active.pid -and
        $steam[0].SessionId -eq (Get-Process -Id $PID).SessionId
    if (Test-Path 'HKCU:\Software\Valve\Steam\Apps') {
        $result.runningAppIds = @(Get-ChildItem -LiteralPath 'HKCU:\Software\Valve\Steam\Apps' |
            Where-Object { (Get-ItemProperty -LiteralPath $_.PSPath).Running } | ForEach-Object { $_.PSChildName })
    }
    if ($result.hasActiveAccount -and $result.sameSession -and $result.runningAppIds.Count -eq 0) {
        # Needed only to bind the two endpoints; never printed, no credentials or tickets are read.
        $result.expectedSteamId = ([uint64]76561197960265728 + [uint64]$active.ActiveUser).ToString()
        $result.status = 'READY_FOR_PAIR'
    }
} catch {
    $result.errorType = $_.Exception.GetType().Name
}
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath 'C:\EtgmOutput\steam-readiness.json' -Encoding UTF8
Write-Host ('Sandbox Steam: ' + $result.status + '; active account=' + $result.hasActiveAccount +
    '; same desktop session=' + $result.sameSession + '; running apps=' + $result.runningAppIds.Count)
Write-Host 'The readiness report is saved. Return to Claude after signing in with the SECOND account.'
