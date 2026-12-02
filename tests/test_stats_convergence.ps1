param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = '',
    [ValidateRange(1, 90)][int]$TimeoutSeconds = 30
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 with -NoProfile.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$src = (Resolve-Path -LiteralPath $SourceDirectory).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ('etgm-stats-837-' + [guid]::NewGuid().ToString('N')) }
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot -or [IO.Path]::GetFileName($out) -notlike 'etgm-stats-837-*') {
    throw 'Output must be a new TEMP/etgm-stats-837-* directory.'
}
if (Test-Path -LiteralPath $out) { throw 'Output exists; choose an exclusive directory.' }
for ($cursor = Get-Item -LiteralPath $tempRoot; $null -ne $cursor; $cursor = $cursor.Parent) {
    if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
}
Write-Output "STATS_OUTPUT $out"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    sourceDirectory = $src; outputDirectory = $out; status = 'blocked'; cleanup = 'not-run'
    executions = [Collections.Generic.List[object]]::new()
    boundary = 'Full actual Stats.cs/StatsWire.cs/Transport.cs, verbatim send wrapper and protocol constants; native GetStatValue, installed Turbo modifier/field lookup, peer lookup and transport acceptance stubs. Includes 21-stat layout and stat23 convergence while preserving charge stat25. No enemy-speed Harmony getter, Unity, real network or reward runtime.'
}
$failure = $null
function Invoke-LoggedProcess([string]$Executable, [string[]]$Arguments, [string]$Name) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Executable
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $info.WorkingDirectory = $project
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    try {
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill(); $process.WaitForExit() }
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $out ($Name + '.log')), $text)
        $result.executions.Add([ordered]@{ name = $Name; executable = $Executable; arguments = $Arguments; exitCode = $process.ExitCode; timedOut = $timedOut })
        Write-Host $text
        if ($timedOut) { throw "$Name timed out; stopped only the owned child." }
        if ($process.ExitCode -ne 0) { throw "$Name exit $($process.ExitCode); see $Name.log." }
        return $text
    } finally { $process.Dispose() }
}
try {
    $mod = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMod.cs'))
    $identity = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerIdentity.cs'))
    $protocol = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerProtocol.cs'))
    $world = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerWorld.cs'))
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($spec in @(@($mod, 'Magic'), @($mod, 'MaxPeers'), @($identity, 'ProtocolRevision'))) {
        $matches = [regex]::Matches($spec[0], '(?m)^        private const [^\r\n]*\b' + $spec[1] + ' = [^;]*;')
        if ($matches.Count -ne 1) { throw "Product declaration not unique: $($spec[1])" }
        $declarations.Add($matches[0].Value)
    }
    $wireConstants = [regex]::Matches($protocol, '(?m)^        public const (?:byte Revision|int DatagramBudget) = [^;]*;')
    $send = [regex]::Matches($world, '(?ms)^        private SendResult TrySendWorldPacketToPeer\([^\r\n]*\)\r?\n        \{.*?^        \}')
    if ($wireConstants.Count -ne 2 -or $send.Count -ne 1) { throw 'Actual protocol/send seam extraction changed.' }
    $slice = Join-Path $out 'StatsProductBoundary.cs'
    $generated.Add($slice)
    [IO.File]::WriteAllText($slice, "namespace EtgMultiplayer { public static class WireProtocol {`r`n" + ($wireConstants.Value -join "`r`n") + "`r`n} public partial class EtgMultiplayerPlugin {`r`n" + ($declarations -join "`r`n") + "`r`n" + $send[0].Value + "`r`n} }")
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $out 'StatsConvergenceTests.exe'
    $generated.Add($exe)
    $arguments = @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5', '-target:exe', "-out:$exe",
        "-r:$framework/System.dll", "-r:$framework/System.Core.dll", $slice,
        (Join-Path $src 'EtgMultiplayerStats.cs'), (Join-Path $src 'EtgMultiplayerStatsWire.cs'),
        (Join-Path $src 'EtgMultiplayerTransport.cs'), (Join-Path $PSScriptRoot 'StatsConvergenceTests.cs'))
    $null = Invoke-LoggedProcess $compiler $arguments 'compile'
    $result.status = 'failed'
    $output = Invoke-LoggedProcess -Executable $exe -Arguments @() -Name 'test'
    if ($output -notmatch '(?m)^STATS_CONVERGENCE checks=\d+ failures=0\r?$') { throw 'Complete zero-failure summary missing.' }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try {
        $directory = Get-Item -LiteralPath $out
        if ($directory.FullName -ne $out -or (Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output ownership changed.' }
        for ($cursor = $directory; $null -ne $cursor; $cursor = $cursor.Parent) {
            if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        }
        $active = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            if ($_.ProcessId -eq $PID) { return $false }
            if ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) { return $true }
            foreach ($path in $generated) {
                if ($_.CommandLine -and $_.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
            }
            return $false
        })
        if ($active.Count) { throw 'Live process depends on generated output.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ne $out -or $file.PSIsContainer -or
                ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generated file ownership changed.' }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false } }
        $result.cleanup = 'passed'
        $result.removed = @($generated)
        $result.retained = @('compile.log', 'test.log', 'result.json')
    } catch {
        $result.cleanup = 'blocked'
        $result.cleanupReason = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
Write-Output "STATS_EVIDENCE $out"
