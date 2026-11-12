param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('Both', 'Major', 'Terminal')][string]$Suite = 'Both'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$CandidateRoot = (Resolve-Path -LiteralPath $CandidateRoot).Path
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $temp -or (Test-Path -LiteralPath $out)) { throw 'Fresh direct TEMP output required' }
$ancestor = Get-Item -LiteralPath $temp
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestry' }
    $ancestor = $ancestor.Parent
}
Write-Output "ENV874 LEGACY output=$out"
$null = New-Item -ItemType Directory -Path $out
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$owner = (Get-Acl -LiteralPath $out).Owner
if ($owner -ne $identity.Name -and $owner -ne $identity.User.Value) { throw 'Unexpected output owner' }
$generated = [Collections.Generic.List[string]]::new()
$records = [Collections.Generic.List[object]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $csc
$code = 1
$cleanup = 'not-run'
function Input([string]$path) { return [IO.File]::ReadAllText((Join-Path $CandidateRoot $path)) }
function Region([string]$text, [string]$start, [string]$end) {
    $first = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($first -lt 0) { throw "Missing original region: $start" }
    $last = $text.IndexOf($end, $first, [StringComparison]::Ordinal)
    if ($last -lt 0) { throw "Missing original end: $end" }
    return $text.Substring($first, $last - $first)
}
function Generated([string]$name, [string]$text) {
    $path = Join-Path $out $name
    [IO.File]::WriteAllText($path, $text, $utf8)
    $generated.Add($path)
    return $path
}
function Run-Child([string]$name, [string]$program, [string[]]$arguments) {
    $si = [Diagnostics.ProcessStartInfo]::new()
    $si.FileName = $program; $si.WorkingDirectory = $out
    $si.UseShellExecute = $false; $si.CreateNoWindow = $true
    $si.RedirectStandardOutput = $si.RedirectStandardError = $true
    $si.StandardOutputEncoding = $si.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($arg in $arguments) { $si.ArgumentList.Add($arg) }
    $p = [Diagnostics.Process]::new(); $p.StartInfo = $si
    $null = $p.Start()
    $stdout = $p.StandardOutput.ReadToEndAsync(); $stderr = $p.StandardError.ReadToEndAsync()
    $timedOut = -not $p.WaitForExit(30000)
    if ($timedOut) { $p.Kill($true); $p.WaitForExit() }
    $record = [ordered]@{ name = $name; program = $program; arguments = $arguments; timeoutMs = 30000; exit = $p.ExitCode; timedOut = $timedOut }
    [IO.File]::WriteAllText((Join-Path $out "$name.stdout.log"), $stdout.GetAwaiter().GetResult(), $utf8)
    [IO.File]::WriteAllText((Join-Path $out "$name.stderr.log"), $stderr.GetAwaiter().GetResult(), $utf8)
    $p.Dispose(); $records.Add($record)
    [Console]::WriteLine("$name exit=$($record.exit) timedOut=$timedOut")
    return $record
}
try {
    # Execute only the original Major wrapper's complete extraction statements.
    # Its old compiler, baseline/mutation modes and output cleanup are not invoked.
    $sources = @{}
    foreach ($file in @('EtgMultiplayerEnvironment.cs', 'EtgMultiplayerProtocol.cs',
            'EtgMultiplayerTransactionLedger.cs', 'EtgMultiplayerCombat.cs', 'EtgMultiplayerCursePots.cs')) {
        $sources[$file] = Input "src/$file"
    }
    $members = @('MajorDamagePrefix', 'MajorBreakPrefix', 'SendEnvironmentRequest', 'BuildEnvironmentRequestPacket',
        'HandleEnvironmentRequest', 'ApplyEnvironmentRequest')
    $extracted = Join-Path $out 'MajorDamageContextProductMethods.cs'; $generated.Add($extracted)
    $ledger = Join-Path $out 'TransactionLedger.cs'; $generated.Add($ledger)
    $majorWrapper = Input 'tests/test_major_damage_context.ps1'
    $majorExtraction = Region $majorWrapper '$source = $sources[' '$compiler = Join-Path'
    $null = & ([scriptblock]::Create($majorExtraction))
    $majorInputs = @($extracted, $ledger, (Join-Path $CandidateRoot 'tests/MajorDamageContextTests.cs'))

    # Original terminal wrapper's two contiguous product regions, no mutation or hash wrapper.
    $source = $sources['EtgMultiplayerEnvironment.cs']
    $methods = Region $source '        private bool EnvironmentReplayAllowed()' '        private bool EnvironmentScanAllowed()'
    $methods += Region $source '        private void HandleEnvironmentState(byte[] packet)' '        private bool TryReplayEnvironmentState(byte[] packet)'
    foreach ($name in @('EnvironmentColumn', 'EnvironmentColumnCracked', 'environmentColumnRegressions')) {
        $match = [regex]::Matches($source, '(?m)^        private (?:const )?[^;\r\n]*\b' + $name + '\b[^;]*;')
        if ($match.Count -ne 1) { throw "Terminal dependency declaration mismatch: $name" }
        $methods += $match[0].Value + [Environment]::NewLine
    }
    $columns = Input 'src/EtgMultiplayerEnvironmentColumns.cs'
    $terminalMethod = [regex]::Matches($columns, '(?ms)^        private static bool IsColumnTerminalStatus\([^)]*\).*?^        \}')
    if ($terminalMethod.Count -ne 1) { throw 'Column terminal dependency extraction mismatch' }
    $methods += $terminalMethod[0].Value
    $terminalFixture = Input 'tests/EnvironmentTerminalReplayTests.cs'
    $terminalSource = Generated 'TerminalHarness.cs' ($terminalFixture.Replace('// SOURCE_METHODS', $methods))

    $suites = if ($Suite -eq 'Both') { @('major', 'terminal') } elseif ($Suite -eq 'Major') { @('major') } else { @('terminal') }
    foreach ($suiteName in $suites) {
        $exe = Join-Path $out "$suiteName.exe"; $generated.Add($exe)
        $args = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll")
        $args += if ($suiteName -eq 'major') { $majorInputs } else { @($terminalSource) }
        $compiled = Run-Child "$suiteName-compile" $csc $args
        if ($compiled.timedOut -or $compiled.exit -ne 0) { continue }
        $null = Run-Child "$suiteName-run" $exe @()
    }
    $passed = @($records | Where-Object { $_.exit -ne 0 -or $_.timedOut }).Count -eq 0 -and $records.Count -eq ($suites.Count * 2)
    if ($passed) { $code = 0 }
} catch {
    [IO.File]::WriteAllText((Join-Path $out 'adapter-error.log'), $_.ToString(), $utf8)
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup reparse ancestry' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Cleanup owner changed' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.Contains($out))) })
        if ($consumers.Count) { throw 'Cleanup live output consumer' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            if ([IO.Path]::GetDirectoryName($path) -ne $out -or
                ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Cleanup generated ownership mismatch' }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false } }
        $cleanup = 'Generated slices/ledger/executables removed; original raw retained'
    } catch { $cleanup = 'blocked: ' + $_.ToString(); $code = 1 }
    [IO.File]::WriteAllText((Join-Path $out 'result.json'), ([ordered]@{
        result = $code; candidate = $CandidateRoot; suite = $Suite; commands = @($records); cleanup = $cleanup;
        scope = 'Complete original MajorDamageContext and EnvironmentTerminalReplay CLR fixtures, actual product extraction only; old wrapper baseline/static/hash/mutation gates NOTRUN. Native engine/SDK boundaries remain stand-ins.'
    } | ConvertTo-Json -Depth 8), $utf8)
    Write-Output "ENV874 LEGACY result=$code cleanup=$cleanup"
}
exit $code
