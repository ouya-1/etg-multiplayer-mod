$steam = @(Get-Process -Name steam -IncludeUserName -ErrorAction SilentlyContinue)
$result = [ordered]@{
    psVersion=$PSVersionTable.PSVersion.ToString()
    managementSession=[Diagnostics.Process]::GetCurrentProcess().SessionId
    steam=@()
}
foreach ($process in $steam) {
    $account = [Security.Principal.NTAccount]::new($process.UserName)
    $sid = $account.Translate([Security.Principal.SecurityIdentifier]).Value
    $active = Get-ItemProperty -LiteralPath "Registry::HKEY_USERS\$sid\Software\Valve\Steam\ActiveProcess"
    $apps = "Registry::HKEY_USERS\$sid\Software\Valve\Steam\Apps"
    $running = @()
    if (Test-Path -LiteralPath $apps) {
        $running = @(Get-ChildItem -LiteralPath $apps | ForEach-Object {
            $value = Get-ItemProperty -LiteralPath $_.PSPath
            if ($value.Running -eq 1) { $_.PSChildName }
        })
    }
    $result.steam += @{
        pid=$process.Id;sessionId=$process.SessionId;user=$process.UserName;sid=$sid
        activeAccountId=$active.ActiveUser
        expectedSteamId=([uint64]76561197960265728 + [uint32]$active.ActiveUser).ToString()
        runningAppIds=$running
        identitySource='Steam registry; must still be verified by live Steam API'
    }
}
$result.services = @(Get-Service QEMU-GA,WinDefend,mpssvc,wuauserv -ErrorAction SilentlyContinue |
    Select-Object Name,@{n='status';e={$_.Status.ToString()}},@{n='startType';e={$_.StartType.ToString()}})
$firewall = New-Object -ComObject 'HNetCfg.FwPolicy2'
$result.firewall = @{
    domain=[bool]$firewall.FirewallEnabled(1)
    private=[bool]$firewall.FirewallEnabled(2)
    public=[bool]$firewall.FirewallEnabled(4)
}
$scheduler = New-Object -ComObject 'Schedule.Service'
$scheduler.Connect()
$result.worker = @($scheduler.GetFolder('\').GetTasks(0) |
    Where-Object Name -eq 'EtgmSteamInteractiveWorker' |
    ForEach-Object { @{state=$_.State;lastTaskResult=$_.LastTaskResult;path=$_.Path} })
if (Test-Path -LiteralPath 'C:\EtgmAgent\heartbeat.json') {
    $result.heartbeat = Get-Content -LiteralPath 'C:\EtgmAgent\heartbeat.json' -Raw | ConvertFrom-Json
}
$result | ConvertTo-Json -Depth 8 -Compress
