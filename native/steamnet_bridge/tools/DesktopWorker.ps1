$ErrorActionPreference = 'Stop'
$PSModuleAutoLoadingPreference = 'None'
Import-Module Microsoft.PowerShell.Management,Microsoft.PowerShell.Utility,Microsoft.PowerShell.Security
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = 'C:\EtgmAgent'
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
if ($session -eq 0) { throw 'Desktop worker must not run in Session 0' }
$utf8 = [Text.UTF8Encoding]::new($false)
function Write-AtomicJson($path, $value) {
    $temp = "$path.tmp"
    [IO.File]::WriteAllText($temp, ($value | ConvertTo-Json -Depth 8 -Compress), $utf8)
    [IO.File]::Move($temp, $path, $true)
}
function Require-ChildPath([string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    if (-not $full.StartsWith("$root\", [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Path must be a child of C:\EtgmAgent'
    }
    return $full
}
$mutex = [Threading.Mutex]::new($false, 'Local\EtgmSteamWorker')
if (-not $mutex.WaitOne(0)) { $mutex.Dispose(); exit 0 }
try {
    while ($true) {
        Write-AtomicJson "$root\heartbeat.json" @{
            utc = [DateTime]::UtcNow.ToString('o')
            user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
            sessionId = $session
            psVersion = $PSVersionTable.PSVersion.ToString()
            steamRunning = [bool](Get-Process steam -ErrorAction SilentlyContinue |
                Where-Object SessionId -eq $session)
        }
        foreach ($file in @(Get-ChildItem -LiteralPath "$root\jobs" -Filter '*.json' -File)) {
            $id = $file.BaseName
            if ($id -notmatch '^[A-Za-z0-9_-]{1,80}$') { continue }
            $running = Require-ChildPath "$root\running\$($file.Name)"
            $completed = Require-ChildPath "$root\completed\$($file.Name)"
            $resultPath = Require-ChildPath "$root\results\$id.json"
            if ((Test-Path -LiteralPath $completed) -or (Test-Path -LiteralPath $resultPath)) {
                # Preserve earlier evidence; never rerun an already completed ID.
                Move-Item -LiteralPath $file.FullName -Destination "$root\rejected\$id-$([Guid]::NewGuid().ToString('N')).json"
                continue
            }
            Move-Item -LiteralPath $file.FullName -Destination $running
            $result = @{id=$id;startedUtc=[DateTime]::UtcNow.ToString('o');sessionId=$session}
            $process = $null
            try {
                $job = Get-Content -LiteralPath $running -Raw | ConvertFrom-Json
                $exe = Require-ChildPath ([string]$job.executable)
                $work = Require-ChildPath ([string]$job.workingDirectory)
                if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Executable missing' }
                if (-not (Test-Path -LiteralPath $work -PathType Container)) { throw 'Working directory missing' }
                $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
                if (-not $job.sha256 -or $hash -ne [string]$job.sha256) { throw 'Executable hash mismatch' }
                $seconds = [int]$job.timeoutSeconds
                if ($seconds -lt 1 -or $seconds -gt 3600) { throw 'Invalid timeout' }
                foreach ($suffix in 'stdout.txt','stderr.txt') {
                    if (Test-Path -LiteralPath "$root\results\$id.$suffix") { throw 'Output already exists' }
                }
                $start = @{
                    FilePath=$exe;WorkingDirectory=$work;PassThru=$true;WindowStyle='Hidden'
                    RedirectStandardOutput="$root\results\$id.stdout.txt"
                    RedirectStandardError="$root\results\$id.stderr.txt"
                }
                if ($job.arguments) { $start.ArgumentList = [string]$job.arguments }
                $process = Start-Process @start
                $result.pid = $process.Id
                $result.sha256 = $hash
                if (-not $process.WaitForExit($seconds * 1000)) {
                    $process.Kill($true)
                    if (-not $process.WaitForExit(10000)) { throw 'Timed out process tree did not stop' }
                    $result.status = 'TIMEOUT'
                } else {
                    $process.WaitForExit()
                    $result.exitCode = $process.ExitCode
                    # Exit 0 only means command completion, never live Steam acceptance.
                    $result.status = if ($process.ExitCode -eq 0) { 'EXITED_OK' } else { 'EXITED_ERROR' }
                }
            } catch {
                $result.status = 'ERROR'
                $result.error = $_.Exception.Message
            } finally {
                if ($process) { $process.Dispose() }
            }
            $result.endedUtc = [DateTime]::UtcNow.ToString('o')
            Write-AtomicJson $resultPath $result
            Move-Item -LiteralPath $running -Destination $completed
        }
        Start-Sleep -Seconds 1
    }
} finally {
    $mutex.ReleaseMutex()
    $mutex.Dispose()
}
