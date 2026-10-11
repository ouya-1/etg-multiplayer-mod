param([Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$RunId)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PREFLIGHT_PS7_REQUIRED' }
$guestRoot = 'C:\EtgmPreflight\' + $RunId
if ($env:USERNAME -ne 'WDAGUtilityAccount' -or $PSScriptRoot -ne ($guestRoot + '\inputs') -or
    $PSHOME -ne ($guestRoot + '\inputs\pwsh')) {
    throw 'PREFLIGHT_GUEST_CONTEXT_REQUIRED'
}
$evidence = $guestRoot + '\evidence'
if (-not (Test-Path -LiteralPath $evidence -PathType Container)) {
    throw 'PREFLIGHT_EVIDENCE_MAPPING_MISSING'
}
$computer = Get-CimInstance Win32_ComputerSystem
$os = Get-CimInstance Win32_OperatingSystem
$observerPath = Join-Path $PSScriptRoot 'ProbeSandboxPathObservation.cs'
Add-Type -LiteralPath $observerPath
$nativePathObservations = @(foreach ($path in @(
    'C:\Windows', 'C:\Users\WDAGUtilityAccount', 'C:\Users\WDAGUtilityAccount\AppData\LocalLow',
    'C:\EtgmInput', 'C:\EtgmOutput', 'C:\EtgmPair', 'C:\EtgmRelay',
    ($guestRoot + '\inputs'), $evidence,
    'C:\Users\17559\AppData\LocalLow\Dodge Roll\Enter the Gungeon',
    'G:\SteamLibrary\steamapps\common\Enter the Gungeon')) {
    [ProbeSandboxPathObservation]::Observe($path)
})
$directoryObservations = @(foreach ($directory in @('C:\', 'C:\Users\WDAGUtilityAccount\Desktop')) {
    try {
        $entries = @(Get-ChildItem -LiteralPath $directory -Force -ErrorAction Stop |
            Select-Object FullName,Attributes,LinkType,Target)
        [ordered]@{ path = $directory; succeeded = $true; entries = $entries; error = $null }
    } catch {
        [ordered]@{ path = $directory; succeeded = $false; entries = @(); error = $_.Exception.Message }
    }
})
try {
    $smbMappings = [ordered]@{
        succeeded = $true
        entries = @(Get-SmbMapping -ErrorAction Stop | Select-Object LocalPath,RemotePath,Status)
        error = $null
    }
} catch {
    $smbMappings = [ordered]@{ succeeded = $false; entries = @(); error = $_.Exception.Message }
}
$receipt = [ordered]@{
    runId = $RunId
    collectedUtc = [DateTime]::UtcNow.ToString('o')
    nativeUnityExecution = $false
    nativeStorageIsolationVerified = $false
    launchGateChanged = $false
    username = $env:USERNAME
    machineName = $env:COMPUTERNAME
    manufacturer = $computer.Manufacturer
    model = $computer.Model
    osBuild = $os.BuildNumber
    powershellVersion = $PSVersionTable.PSVersion.ToString()
    powershellHome = $PSHOME
    scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    pathObserverSha256 = (Get-FileHash -LiteralPath $observerPath).Hash
    drives = @(Get-PSDrive -PSProvider FileSystem | Select-Object Name,Root)
    mappingSurveyComplete = $false
    nativePathObservations = $nativePathObservations
    directoryObservations = $directoryObservations
    smbMappings = $smbMappings
    hostFormalDirectoryVisible = Test-Path -LiteralPath 'C:\Users\17559\AppData\LocalLow\Dodge Roll\Enter the Gungeon'
    hostGameDirectoryVisible = Test-Path -LiteralPath 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
}
$path = Join-Path $evidence ($RunId + '-preflight.json')
$bytes = [Text.Encoding]::UTF8.GetBytes(($receipt | ConvertTo-Json -Depth 6))
$stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
