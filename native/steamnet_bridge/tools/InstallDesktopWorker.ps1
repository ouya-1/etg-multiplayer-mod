$root = 'C:\EtgmAgent'
$taskName = 'EtgmSteamInteractiveWorker'
$pwsh = "$root\tools\pwsh\pwsh.exe"
$worker = "$root\DesktopWorker.ps1"
if (-not (Test-Path -LiteralPath $pwsh)) { throw 'PS7 runtime missing' }
if (-not (Test-Path -LiteralPath $worker)) { throw 'Worker source missing' }
$steam = @(Get-Process -Name steam -IncludeUserName -ErrorAction Stop)
if ($steam.Count -ne 1 -or $steam[0].SessionId -eq 0) { throw 'Expected one desktop Steam process' }
$account = [Security.Principal.NTAccount]::new($steam[0].UserName)
$sid = $account.Translate([Security.Principal.SecurityIdentifier])
$scheduler = New-Object -ComObject 'Schedule.Service'
$scheduler.Connect()
$folder = $scheduler.GetFolder('\')
$existing = @($folder.GetTasks(0) | Where-Object Name -eq $taskName)
if ($existing.Count) { throw 'Worker task already exists; inspect instead of replacing' }
foreach ($name in 'jobs','running','completed','rejected','results','tools','packages') {
    $null = New-Item -ItemType Directory -Path "$root\$name" -Force
}
$acl = Get-Acl -LiteralPath $root
$rule = [Security.AccessControl.FileSystemAccessRule]::new(
    $sid, 'Modify', 'ContainerInherit,ObjectInherit', 'None', 'Allow')
$acl.SetAccessRule($rule)
Set-Acl -LiteralPath $root -AclObject $acl
$definition = $scheduler.NewTask(0)
$definition.RegistrationInfo.Description = 'Etgm test jobs in the existing Steam desktop session'
$definition.Principal.UserId = $sid.Value
$definition.Principal.LogonType = 3
$definition.Principal.RunLevel = 0
$definition.Settings.Enabled = $true
$definition.Settings.ExecutionTimeLimit = 'PT0S'
$definition.Settings.DisallowStartIfOnBatteries = $false
$definition.Settings.StopIfGoingOnBatteries = $false
$definition.Settings.MultipleInstances = 2
$trigger = $definition.Triggers.Create(9)
$trigger.UserId = $sid.Value
$action = $definition.Actions.Create(0)
$action.Path = $pwsh
$action.Arguments = '-NoProfile -NonInteractive -WindowStyle Hidden -File C:\EtgmAgent\DesktopWorker.ps1'
$action.WorkingDirectory = $root
$registered = $folder.RegisterTaskDefinition($taskName, $definition, 2, $sid.Value, $null, 3)
$null = $registered.Run($null)
@{task=$taskName;user=$account.Value;sid=$sid.Value;steamSessionId=$steam[0].SessionId;
  workerHash=(Get-FileHash -LiteralPath $worker).Hash} | ConvertTo-Json -Compress
