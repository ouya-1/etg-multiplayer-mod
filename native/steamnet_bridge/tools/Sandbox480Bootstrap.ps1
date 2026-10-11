# Runs only inside the disposable Windows Sandbox, never on the host desktop.
$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or -not (Test-Path 'C:\EtgmInput\sandbox-marker.txt') -or
    -not (Test-Path 'C:\EtgmOutput')) { throw 'Not the configured EtGM test sandbox.' }
$status = [ordered]@{ stage='STARTED'; utc=[DateTime]::UtcNow.ToString('o'); computer=$env:COMPUTERNAME
    sandboxUser=$true; productVerified=$false; appId=480 }
function Save-Status {
    $status.utc = [DateTime]::UtcNow.ToString('o')
    $status | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath 'C:\EtgmOutput\bootstrap.json' -Encoding UTF8
}
try {
    Save-Status
    $package = 'C:\EtgmPair'
    if (Test-Path $package) { throw 'Refusing to overwrite an existing sandbox package.' }
    New-Item -ItemType Directory -Path $package | Out-Null
    $manifest = Get-Content -LiteralPath 'C:\EtgmInput\sandbox-package-hashes.json' -Raw | ConvertFrom-Json
    foreach ($entry in $manifest.PSObject.Properties) {
        if ($entry.Name -notin @('SteamPairHost.exe','steam_api64.dll','steam_appid.txt',
            'etgm_steamnet_bridge.dll','etgm_steamnet_bridge.dll.build.txt','package.json')) { throw 'Unexpected package file.' }
        $source = Join-Path 'C:\EtgmInput\package' $entry.Name
        if ((Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $entry.Value) { throw 'Package hash mismatch.' }
        Copy-Item -LiteralPath $source -Destination (Join-Path $package $entry.Name)
    }
    if ((Get-Content -LiteralPath "$package\steam_appid.txt" -Raw).Trim() -ne '480') { throw 'Only independent AppID 480 is allowed.' }
    Copy-Item -LiteralPath 'C:\EtgmInput\Sandbox480Status.ps1' -Destination 'C:\Sandbox480Status.ps1'
    $desktop = [Environment]::GetFolderPath('Desktop')
    '@powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\Sandbox480Status.ps1' |
        Set-Content -LiteralPath (Join-Path $desktop 'CheckSteam480.cmd') -Encoding ASCII
    $status.stage = 'DOWNLOADING_OFFICIAL_STEAM_INSTALLER'
    Save-Status
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $installer = Join-Path $env:TEMP 'SteamSetup.exe'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://cdn.akamai.steamstatic.com/client/installer/SteamSetup.exe' -OutFile $installer
    $signature = Get-AuthenticodeSignature -LiteralPath $installer
    if ($signature.Status -ne 'Valid' -or $null -eq $signature.SignerCertificate -or
        $signature.SignerCertificate.Subject -notmatch 'O=Valve Corp\.?[, ]') {
        throw 'Steam installer signature is not Valid from Valve Corp.'
    }
    $status.installerSha256 = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash
    $status.installerSignature = 'Valid / Valve Corp.'
    $status.stage = 'INSTALLING_STEAM_IN_SANDBOX_ONLY'
    Save-Status
    $install = Start-Process -FilePath $installer -ArgumentList '/S' -PassThru
    if (-not $install.WaitForExit(180000)) { throw 'Sandbox Steam installer exceeded 180 seconds; inspect its window.' }
    if ($install.ExitCode -ne 0) { throw ('Sandbox installer exit code: ' + $install.ExitCode) }
    $steam = Join-Path ${env:ProgramFiles(x86)} 'Steam\steam.exe'
    if (-not (Test-Path -LiteralPath $steam)) { throw 'Steam executable not found after sandbox install.' }
    Start-Process -FilePath $steam | Out-Null
    $status.stage = 'STEAM_STARTED_WAITING_FOR_UPDATE_OR_MANUAL_LOGIN'
    Save-Status
    Write-Host 'Steam is installed only in this temporary sandbox.'
    Write-Host 'Sign in manually with the SECOND account, then double-click CheckSteam480.cmd on this desktop.'
    Write-Host 'Do not close this sandbox until the test ends. Closing it discards its installed apps and sign-in state.'
} catch {
    $status.stage = 'BLOCKED'
    $status.errorType = $_.Exception.GetType().Name
    $status.error = $_.Exception.Message
    Save-Status
    Write-Host ('Sandbox preparation stopped: ' + $_.Exception.Message)
    exit 1
}
