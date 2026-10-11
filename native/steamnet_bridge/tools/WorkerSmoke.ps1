param([ValidateSet('ok','fail','timeout')][string]$Mode = 'ok')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PS7 required' }
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
$steam = @(Get-Process steam -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session)
@{
    mode=$Mode;sessionId=$session;pid=$PID;steamInSession=($steam.Count -eq 1)
    user=[Security.Principal.WindowsIdentity]::GetCurrent().Name
    psVersion=$PSVersionTable.PSVersion.ToString()
} | ConvertTo-Json -Compress
[Console]::Error.WriteLine("WORKER_SMOKE_STDERR_$Mode")
if ($session -eq 0 -or $steam.Count -ne 1) { exit 9 }
if ($Mode -eq 'fail') { exit 7 }
if ($Mode -eq 'timeout') {
    $child = Start-Process -FilePath (Join-Path $PSHOME 'pwsh.exe') -ArgumentList '-NoProfile -NonInteractive -Command Start-Sleep -Seconds 120' -WindowStyle Hidden -PassThru
    Write-Output "CHILD_PID=$($child.Id)"
    Start-Sleep -Seconds 120
}
exit 0
