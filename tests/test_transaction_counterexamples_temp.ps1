param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell7 required' }
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $temp -or (Test-Path -LiteralPath $out)) { throw 'Fresh directTEMP output required' }
$ancestor = Get-Item -LiteralPath $temp
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestry' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if ($owner -ne $identity.Name -and $owner -ne $identity.User.Value) { throw 'Unexpected outputowner' }
$utf8 = [Text.UTF8Encoding]::new($false)
$records = [Collections.Generic.List[object]]::new()
$harness = Join-Path $out 'OrphanProbeMain.cs'
$exe = Join-Path $out 'OrphanCounterexamples.exe'
$cleanup = 'not-run'
$exit = 1
function Child([string]$name, [string]$program, [string[]]$arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $program; $info.WorkingDirectory = $out
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = $info.StandardErrorEncoding = $utf8
    foreach ($argument in $arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $info
    $null = $process.Start()
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = -not $process.WaitForExit(30000)
    if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
    [IO.File]::WriteAllText((Join-Path $out ($name + '.stdout.log')), $stdout.GetAwaiter().GetResult(), $utf8)
    [IO.File]::WriteAllText((Join-Path $out ($name + '.stderr.log')), $stderr.GetAwaiter().GetResult(), $utf8)
    $record = [ordered]@{ name = $name; program = $program; arguments = $arguments; timeoutMs = 30000; exitCode = $process.ExitCode; timedOut = $timedOut }
    $records.Add($record); $process.Dispose()
    return $record
}
try {
    # Read the actual existing runner's literal harness and source-list assignments.
    # Its old output creation/compiler/execute commands are not evaluated.
    $legacy = [IO.File]::ReadAllText((Join-Path $root 'tests/run_orphan_counterexamples.ps1'))
    $tokens = $null; $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseInput($legacy, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw 'Original runner parse error' }
    foreach ($name in @('harnessText', 'productSources')) {
        $assignment = @($ast.FindAll({ param($node)
            $node -is [Management.Automation.Language.AssignmentStatementAst] -and
            $node.Left -is [Management.Automation.Language.VariableExpressionAst] -and
            $node.Left.VariablePath.UserPath -eq $name
        }, $true))
        if ($assignment.Count -ne 1) { throw "Original assignment notunique: $name" }
        . ([scriptblock]::Create($assignment[0].Extent.Text))
    }
    [IO.File]::WriteAllText($harness, $harnessText, $utf8)
    $sources = @($harness, (Join-Path $root 'tests/TransactionCounterexamples.cs'))
    foreach ($source in $productSources) { $sources += Join-Path $root $source }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $compiled = Child 'compile' $compiler (@('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')), ('-r:' + (Join-Path $framework 'System.Core.dll'))) + $sources)
    if (-not $compiled.timedOut -and $compiled.exitCode -eq 0) {
        $run = Child 'run' $exe @()
        if (-not $run.timedOut -and $run.exitCode -eq 0) { $exit = 0 }
    }
} catch {
    [IO.File]::WriteAllText((Join-Path $out 'adapter-error.log'), $_.ToString(), $utf8)
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanupreparse' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Cleanupowner changed' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.Contains($out))) })
        if ($consumers.Count) { throw 'Cleanup liveconsumer' }
        foreach ($path in @($harness, $exe)) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            if ([IO.Path]::GetDirectoryName($path) -ne $out -or
                ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generatedinputownership changed' }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
        $cleanup = 'Generated literal originalharness/executable removed; originalraw/result retained'
    } catch { $cleanup = 'blocked: ' + $_.ToString(); $exit = 1 }
    [IO.File]::WriteAllText((Join-Path $out 'result.json'), ([ordered]@{
        candidate = $root; result = $exit; commands = @($records); cleanup = $cleanup;
        scope = 'Full unchanged TransactionCounterexamples and actual five complete product sources; original literal harness/source-list fromPowerShell AST; commonledger not environmentdedicated coverage';
        boundary = 'Plain.NET noUnity/SDK/native; oldwholewrapper sourcecheck/outputgates NOTRUN'
    } | ConvertTo-Json -Depth 7), $utf8)
    Write-Output "COMMON875 result=$exit output=$out cleanup=$cleanup"
}
exit $exit
