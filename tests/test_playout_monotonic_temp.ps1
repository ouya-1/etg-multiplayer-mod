param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = '',
    [int]$TimeoutMs = 120000
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($TimeoutMs -le 0) { throw 'TimeoutMs must be positive' }
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) }
    else { [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)) }
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') }
    else { Join-Path $tempRoot ('etgm-playout841-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $PID) }
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$ancestor = Get-Item -LiteralPath $tempRoot
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
    $ancestor = $ancestor.Parent
}
Write-Output "PLAYOUT841 output=$out (fresh TEMP only; raw logs retained on pass/fail)"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$log = Join-Path $out 'result.log'
$generated = [Collections.Generic.List[string]]::new()
$result = 1

function Write-Result([string]$text) {
    [IO.File]::AppendAllText($log, $text + [Environment]::NewLine)
    [Console]::WriteLine($text)
}

function Invoke-Captured([string]$name, [string]$program, [string[]]$nativeArguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $program
    $start.Arguments = (($nativeArguments | ForEach-Object { '"' + $_ + '"' }) -join ' ')
    $start.WorkingDirectory = $out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    Write-Result "$name command=$program $($start.Arguments) timeoutMs=$TimeoutMs"
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $stdout = $stderr = $null
    $timedOut = $false
    $exitCode = $null
    try {
        if (-not $process.Start()) { throw "$name process did not start" }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutMs)
        if ($timedOut) {
            $process.Kill($true)
            $process.WaitForExit()
        }
        $exitCode = $process.ExitCode
    } finally {
        # Always preserve native stdout/stderr, including a failed compile or timed-out test.
        if ($null -ne $stdout) {
            [IO.File]::WriteAllText((Join-Path $out "$name.stdout.log"), $stdout.GetAwaiter().GetResult())
        }
        if ($null -ne $stderr) {
            [IO.File]::WriteAllText((Join-Path $out "$name.stderr.log"), $stderr.GetAwaiter().GetResult())
        }
        $process.Dispose()
    }
    Write-Result "$name exit=$exitCode timedOut=$timedOut stdout=$name.stdout.log stderr=$name.stderr.log"
    return [pscustomobject]@{ ExitCode = $exitCode; TimedOut = $timedOut }
}

try {
    Write-Result "PLAYOUT841 productSource=$source tests=$PSScriptRoot"
    Write-Result 'Scope: real Protocol gate/watermark + complete Playout/History; verbatim Session FeedPlayout slice; no Unity/SDK dispatch execution.'
    $inputs = @(
        (Join-Path $source 'src/EtgMultiplayerPlayout.cs'),
        (Join-Path $source 'src/EtgMultiplayerSampleHistory.cs'),
        (Join-Path $source 'src/EtgMultiplayerProtocol.cs'),
        (Join-Path $source 'src/EtgMultiplayerReliableStream.cs'),
        (Join-Path $PSScriptRoot 'PlayoutMonotonicTests.cs'),
        (Join-Path $PSScriptRoot 'PlayoutTests.cs')
    )
    foreach ($inputPath in $inputs) { $null = Get-Item -LiteralPath $inputPath }
    $sessionPath = Join-Path $source 'src/EtgMultiplayerSession.cs'
    $session = [IO.File]::ReadAllText($sessionPath)
    # Current source markers: retain the actual method signature and body, not a hand-copied Feed/Observe.
    $beginMarker = '        private static void FeedPlayout(Peer player, byte[] data, Vector3 position, uint poseSeq,'
    $endMarker = '        // The relay preserves the ORIGINAL origin binding'
    $begin = $session.IndexOf($beginMarker, [StringComparison]::Ordinal)
    if ($begin -lt 0) { throw 'FeedPlayout start marker missing' }
    $end = $session.IndexOf($endMarker, $begin, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw 'FeedPlayout end marker missing' }
    $slice = Join-Path $out 'FeedPlayoutSlice.cs'
    $generated.Add($slice)
    [IO.File]::WriteAllText($slice, "using System;`nnamespace EtgMultiplayer { public static partial class PlayoutIngress {`n" +
        $session.Substring($begin, $end - $begin) + "`n} }`n")
    $inputs += $slice
    Write-Result "Slice source=$sessionPath beginMarker=$beginMarker endMarker=$endMarker"
    Write-Result 'Original tests: candidate tests/PlayoutTests.cs complete and unchanged; PlayoutTests.Main called by focused entry.'
    $exe = Join-Path $out 'playout841.exe'
    $generated.Add($exe)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-Captured 'compile' $compiler (@('-nologo', '-noconfig', '-langversion:5',
        '-codepage:65001', '-utf8output', '-main:EtgMultiplayer.PlayoutMonotonicTests', "-out:$exe") + $inputs)
    if ($compile.TimedOut -or $compile.ExitCode -ne 0) { throw 'COMPILE_FAILED (not a valid negative product control)' }
    $test = Invoke-Captured 'test' $exe @()
    if ($test.TimedOut -or $test.ExitCode -ne 0) { throw 'TEST_FAILED (inspect test.stdout.log for product assertions)' }
    $result = 0
    Write-Result 'PLAYOUT841 PASS offline entries; Unity/Steam/pixels not run'
} catch {
    Write-Result "PLAYOUT841 FAILED: $_"
} finally {
    try {
        # Cleanup only this invocation's generated slice/executable; leave the raw logs for the checker.
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            if ([IO.Path]::GetDirectoryName($path) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_MISMATCH' }
            Remove-Item -LiteralPath $path -Confirm:$false
            Write-Result "PLAYOUT841 cleanup removed generated $path"
        }
        Write-Result 'PLAYOUT841 cleanup retained only raw logs/result.log; no local/ output or cache'
    } catch {
        $result = 1
        Write-Result "PLAYOUT841 cleanup BLOCKED: $_"
    }
}
exit $result
