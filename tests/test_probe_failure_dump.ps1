$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$root = Join-Path $project ('build\failure-dump-tests-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $root
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
foreach ($source in 'ProbeFailureDump.cs','ProbeFailureDumpTarget.cs') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $source) -Destination $root
}
Get-ChildItem -LiteralPath $root -Filter '*.cs' | Get-FileHash |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'inputs.json') -Encoding UTF8
$tool = Join-Path $root 'ProbeFailureDump.exe'
$target = Join-Path $root 'ProbeFailureDumpTarget.exe'
& $compiler -nologo -langversion:5 -target:exe "-out:$tool" -r:System.Runtime.Serialization.dll (Join-Path $root 'ProbeFailureDump.cs')
if ($LASTEXITCODE -ne 0) { throw 'Diagnostic compile failed' }
& $compiler -nologo -langversion:5 -target:exe "-out:$target" (Join-Path $root 'ProbeFailureDumpTarget.cs')
if ($LASTEXITCODE -ne 0) { throw 'Target compile failed' }
$checks = [Collections.Generic.List[string]]::new()
$child = Start-Process -FilePath $target -WindowStyle Hidden -PassThru
$start = $child.StartTime
function Invoke-DumpCase([string]$name, [hashtable]$changes, [string]$errorPattern) {
    $runtime = Join-Path $root $name
    $null = New-Item -ItemType Directory -Path $runtime
    [IO.File]::WriteAllText((Join-Path $runtime 'generation-probe-owned.txt'), $root)
    $launch = @{pid=$child.Id; start=$start.ToString('o'); executable=$target}
    foreach ($key in $changes.Keys) { $launch[$key] = $changes[$key] }
    $launch | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $runtime 'launch.json') -Encoding UTF8
    if ($name -eq 'wrong-runtime') {
        [IO.File]::WriteAllText((Join-Path $runtime 'generation-probe-owned.txt'), (Split-Path -Parent $root))
    }
    $helper = Start-Process -FilePath $tool -ArgumentList "`"$runtime`"" -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $runtime 'stdout.txt') -RedirectStandardError (Join-Path $runtime 'stderr.txt')
    try {
        if (-not $helper.WaitForExit(5000)) { $helper.Kill(); $null = $helper.WaitForExit(5000); throw "Diagnostic timeout: $name" }
        $stderr = Get-Content -LiteralPath (Join-Path $runtime 'stderr.txt') -Raw
        if ($errorPattern) {
            if ($helper.ExitCode -eq 0 -or $stderr -notmatch $errorPattern) { throw "Negative control not rejected: $name" }
            if (Test-Path -LiteralPath (Join-Path $runtime 'stall.dmp')) { throw "Rejected target produced dump: $name" }
            if (Test-Path -LiteralPath (Join-Path $runtime 'stall-threads.tsv')) { throw "Rejected target produced threads: $name" }
        } else {
            if ($helper.ExitCode -ne 0) { throw "Valid dump failed: $stderr" }
            $dump = [IO.File]::ReadAllBytes((Join-Path $runtime 'stall.dmp'))
            if ($dump.Length -lt 32 -or [Text.Encoding]::ASCII.GetString($dump, 0, 4) -ne 'MDMP') { throw 'Invalid dump header' }
            if ((Get-Content -LiteralPath (Join-Path $runtime 'stall-threads.tsv')).Count -lt 4) { throw 'Missing thread evidence' }
        }
        $checks.Add("PASS $name")
    } finally { $helper.Dispose() }
}
try {
    Invoke-DumpCase 'wrong-runtime' @{} 'Runtime ownership mismatch'
    Invoke-DumpCase 'wrong-pid' @{pid=[int]::MaxValue} 'ArgumentException'
    Invoke-DumpCase 'wrong-start' @{start=$start.AddSeconds(1).ToString('o')} 'Process ownership mismatch'
    Invoke-DumpCase 'wrong-executable' @{executable=$tool} 'Process ownership mismatch'
    Invoke-DumpCase 'valid' @{} ''
    $runtime = Join-Path $root 'valid'
    $before = (Get-FileHash -LiteralPath (Join-Path $runtime 'stall.dmp')).Hash
    & $tool $runtime 2>&1 | Out-String | Set-Content -LiteralPath (Join-Path $root 'repeat-rejection.txt')
    if ($LASTEXITCODE -eq 0 -or (Get-FileHash -LiteralPath (Join-Path $runtime 'stall.dmp')).Hash -ne $before) {
        throw 'Existing dump was not preserved'
    }
    $checks.Add('PASS preserve-existing-dump')
} finally {
    if (-not $child.HasExited) {
        if ($child.StartTime -ne $start -or $child.MainModule.FileName -ne $target) { throw 'Test target ownership changed' }
        $child.Kill()
        if (-not $child.WaitForExit(5000)) { throw 'Test target cleanup failed' }
    }
    $child.Dispose()
    $checks | Set-Content -LiteralPath (Join-Path $root 'result.log')
}
$checks
Write-Output "PASS $($checks.Count) checks; evidence $root"
