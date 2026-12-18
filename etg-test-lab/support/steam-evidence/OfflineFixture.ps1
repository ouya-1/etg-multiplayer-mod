$ErrorActionPreference = 'Stop'

function New-OfflineFixture([string]$OutputDirectory, [string]$Prefix) {
    if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 with -NoProfile is required.' }
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if (-not $OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ($Prefix + [guid]::NewGuid().ToString('N')) }
    $output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
    if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
        [IO.Path]::GetFileName($output) -notlike ($Prefix + '*') -or (Test-Path -LiteralPath $output)) {
        throw "A new TEMP/$Prefix* directory is required."
    }
    for ($ancestor = Get-Item -LiteralPath $tempRoot; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
    }
    $directory = New-Item -ItemType Directory -Path $output
    $scratch = Join-Path $output 'scratch'
    $null = New-Item -ItemType Directory -Path $scratch
    Write-Host "OFFLINE_FIXTURE_OUTPUT $output"
    return [pscustomobject]@{
        Output = $output; Scratch = $scratch; Created = $directory.CreationTimeUtc
        Owner = (Get-Acl -LiteralPath $output).Owner
        Runs = [Collections.Generic.List[object]]::new()
    }
}

function Invoke-OfflineFixtureProcess($Run, [string]$File, [string[]]$Arguments, [string]$Name) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $File
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $Run.Scratch
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) {
            $process.Kill($true)
            $process.WaitForExit()
            throw "$Name timed out."
        }
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $Run.Output ($Name + '.log')), $text)
        $Run.Runs.Add([ordered]@{ name = $Name; exitCode = $process.ExitCode })
        Write-Host "$Name exit=$($process.ExitCode)"
        return [pscustomobject]@{ ExitCode = $process.ExitCode; Text = $text }
    } finally { $process.Dispose() }
}

function Remove-OfflineFixtureScratch($Run) {
    $directory = Get-Item -LiteralPath $Run.Output
    if ($directory.FullName -ine $Run.Output -or $directory.CreationTimeUtc -ne $Run.Created -or
        (Get-Acl -LiteralPath $Run.Output).Owner -ne $Run.Owner) { throw 'Output ownership changed.' }
    for ($ancestor = $directory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor prevents cleanup.' }
    }
    $scratch = (Resolve-Path -LiteralPath $Run.Scratch).Path
    if ($scratch -ine (Join-Path $Run.Output 'scratch')) { throw 'Scratch escaped owned output.' }
    $items = @((Get-Item -LiteralPath $scratch -Force)) + @(Get-ChildItem -LiteralPath $scratch -Recurse -Force)
    foreach ($item in $items) {
        if (($item.FullName -ine $scratch -and -not $item.FullName.StartsWith($scratch + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $item.FullName).Owner -ne $Run.Owner) { throw 'Scratch ownership or path changed.' }
    }
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($scratch + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($scratch, [StringComparison]::OrdinalIgnoreCase) -ge 0))
    })
    if ($active.Count) { throw 'Scratch still has active consumers.' }
    Remove-Item -LiteralPath $scratch -Recurse -Force -Confirm:$false
}
