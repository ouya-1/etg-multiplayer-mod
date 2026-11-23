#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$BaselineRevision = 'dea93db3',
    [switch]$CurrencyOnly,
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('etgm-diagnostics-hot-path-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne $tempRoot -or
    -not [IO.Path]::GetFileName($run).StartsWith('etgm-diagnostics-hot-path-', [StringComparison]::Ordinal)) {
    throw 'OutputDirectory must be a new etgm-diagnostics-hot-path-* child of TEMP.'
}
if (Test-Path -LiteralPath $run) { throw 'Output directory already exists.' }
for ($ancestor = $tempRoot; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Reparse output ancestor: $ancestor"
    }
}
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[object]]::new()
$results = [Collections.Generic.List[object]]::new()
$outcome = 'ERROR'
$failure = ''
$baselineCommit = ''
Write-Output "DIAGNOSTICS_OUTPUT $run"

function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$Label) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $run
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $record = [ordered]@{ label = $Label; pid = $null; exited = $false; drained = $false; exit = $null }
    $children.Add($record)
    try {
        if (-not $process.Start()) { throw "Failed to start $Label" }
        $record.pid = $process.Id
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) {
            $process.Kill($true)
            $record.exited = $process.WaitForExit(5000)
            throw "Timeout: $Label"
        }
        $record.exited = $true
        $record.exit = $process.ExitCode
        $text = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()
        $record.drained = $true
        [IO.File]::WriteAllText((Join-Path $run ($Label + '.log')), $text)
        return [pscustomobject]@{ exit = $record.exit; text = $text }
    }
    finally { $process.Dispose() }
}

function Read-Product([string]$RelativePath, [switch]$Baseline) {
    if (-not $Baseline) { return [IO.File]::ReadAllText((Join-Path $project $RelativePath)) }
    $text = & git -C $project show ($baselineCommit + ':' + $RelativePath)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline: $RelativePath" }
    return $text -join "`n"
}

function Get-Method([string]$Source, [string]$Name, [switch]$Optional) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source)
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($Optional -and $nodes.Count -eq 0) { return '' }
    if ($nodes.Count -ne 1) { throw "Expected one product method: $Name" }
    return $Source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
}

try {
    $baselineCommit = (& git -C $project rev-parse --verify ($BaselineRevision + '^{commit}')).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Invalid baseline revision.' }
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DiagnosticsHotPathTests.cs'))
    $worldPath = 'src/EtgMultiplayerWorldLoot.cs'
    $allocationPath = 'src/EtgMultiplayerAllocAttribution.cs'
    $profilerPath = 'src/EtgMultiplayerProfiler.cs'
    $currencyPath = 'src/EtgMultiplayerCurrency.cs'
    $recorder = Read-Product 'src/EtgMultiplayerAllocRecorder.cs'
    $currentWorld = Read-Product $worldPath
    $currentAllocation = Read-Product $allocationPath
    $currentProfiler = Read-Product $profilerPath
    $currentCurrency = Read-Product $currencyPath
    $baselineWorld = Read-Product $worldPath -Baseline
    $baselineAllocation = Read-Product $allocationPath -Baseline
    $baselineProfiler = Read-Product $profilerPath -Baseline
    $baselineCurrency = Read-Product $currencyPath -Baseline
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $variants = @(
        @{ name = 'candidate'; group = ''; anchor = '' },
        @{ name = 'baseline-trace'; group = 'trace'; anchor = 'null-no-output' },
        @{ name = 'baseline-markers'; group = 'markers'; anchor = 'first-cycle-current-buckets' },
        @{ name = 'baseline-frames'; group = 'frames'; anchor = 'first-wrap-full-count' },
        @{ name = 'candidate-currency'; group = ''; anchor = '' },
        @{ name = 'baseline-currency'; group = 'currency'; anchor = 'pre-session-null-0-format-count' }
    )
    if ($CurrencyOnly) {
        $variants = @($variants | Where-Object { $_.name.EndsWith('-currency') })
    }
    foreach ($variant in $variants) {
        $world = if ($variant.group -eq 'trace') { $baselineWorld } else { $currentWorld }
        $allocation = if ($variant.group -eq 'markers') { $baselineAllocation } else { $currentAllocation }
        $profiler = if ($variant.group -eq 'frames') { $baselineProfiler } else { $currentProfiler }
        $currency = if ($variant.group -eq 'currency') { $baselineCurrency } else { $currentCurrency }
        $members = [Collections.Generic.List[string]]::new()
        $members.Add((Get-Method $currency 'ObserveWorldCoin').Replace('string.Format(', 'DiagnosticFiles.Format('))
        foreach ($name in @('SweepTrace', 'TickGroundLootSweep')) {
            $method = Get-Method $world $name
            if ($name -eq 'SweepTrace') {
                $open = $method.IndexOf('{')
                $method = $method.Insert($open + 1, "`nDiagnosticFiles.TraceCalls++;`n")
                $method = $method.Replace('System.IO.File.AppendAllText', 'DiagnosticFiles.AppendAllText')
            }
            $members.Add($method)
        }
        $members.Add((Get-Method $world 'SweepTraceFile' -Optional))
        $members.Add((Get-Method $world 'EvaluateGroundLootVerdict' -Optional))
        foreach ($name in @('AllocCameraPreRender', 'AllocCameraPostRender', 'AllocLateProbe',
            'AllocMarkSession', 'AllocMarkTail', 'AllocFrameEnd')) {
            $members.Add((Get-Method $allocation $name))
        }
        $members.Add((Get-Method $recorder 'AllocRecorderFrameEnd'))
        foreach ($name in @('PerfBucket', 'PerfFrame', 'MarkFrameEvent', 'DumpFrameSeries', 'DumpFrameEvents')) {
            $members.Add((Get-Method $profiler $name))
        }
        $constants = foreach ($name in @('FrameSeriesCapacity', 'FrameEventCapacity', 'FrameEventDebounceFrames',
            'PerfBuckets', 'PerfFrameBucketMs', 'PerfReceiveBucketMs', 'PerfFrameWorkBurstMs', 'PerfReportSeconds')) {
            $matches = [regex]::Matches($profiler, 'private const (?:int|double) ' + $name + ' = [^;]+;')
            if ($matches.Count -ne 1) { throw "Expected product constant: $name" }
            $matches[0].Value
        }
        $source = $template.Replace('__PRODUCT_METHODS__', ($members -join "`n")).
            Replace('__PRODUCT_CONSTANTS__', ($constants -join "`n"))
        $sourcePath = Join-Path $run ($variant.name + '.cs')
        $exePath = Join-Path $run ($variant.name + '.exe')
        $generated.Add($sourcePath)
        $generated.Add($exePath)
        [IO.File]::WriteAllText($sourcePath, $source)
        $compile = Invoke-Child $compiler @('/nologo', '/noconfig', '/langversion:5', '/utf8output',
            '/codepage:65001', '/target:exe', '/r:System.dll', '/r:System.Core.dll',
            ('/out:' + $exePath), $sourcePath) ($variant.name + '-compile')
        if ($compile.exit -ne 0) { throw "Compilation failed: $($variant.name); see $run" }
        $testArguments = if ($variant.name.EndsWith('-currency')) { @('--currency-only') } else { @() }
        $execution = Invoke-Child $exePath $testArguments ($variant.name + '-test')
        $rows = @($execution.text -split '\r?\n' | Where-Object { $_ -match '^CHECK\|' })
        $failed = @($rows | Where-Object { $_ -match '^CHECK\|FAIL\|' })
        $summary = [regex]::Matches($execution.text, '(?m)^SUMMARY checks=(\d+) failures=(\d+)\r?$')
        if ($summary.Count -ne 1 -or [int]$summary[0].Groups[1].Value -ne $rows.Count -or
            [int]$summary[0].Groups[2].Value -ne $failed.Count) { throw "Incomplete test output: $($variant.name)" }
        if ($variant.group -eq '') {
            if ($execution.exit -ne 0 -or $failed.Count -ne 0) { throw 'Candidate regression failed.' }
            $candidateNames = @($rows | ForEach-Object { ($_ -split '\|', 3)[2] })
        } else {
            $names = @($rows | ForEach-Object { ($_ -split '\|', 3)[2] })
            if (($names -join "`n") -cne ($candidateNames -join "`n")) { throw 'Baseline checks differ from candidate.' }
            $outside = @($failed | Where-Object { ($_ -split '\|')[2] -ne $variant.group })
            $anchor = 'CHECK|FAIL|' + $variant.group + '|' + $variant.anchor
            if ($execution.exit -ne 1 -or $outside.Count -ne 0 -or $failed -notcontains $anchor) {
                throw "Baseline did not produce the expected behavioral failure: $($variant.name)"
            }
        }
        $results.Add([ordered]@{ variant = $variant.name; compileExit = $compile.exit; testExit = $execution.exit
            checks = $rows.Count; failures = $failed.Count; failedChecks = $failed })
        Write-Output ("DIAGNOSTICS {0}: checks={1} failures={2} exit={3}" -f $variant.name, $rows.Count, $failed.Count, $execution.exit)
    }
    $outcome = 'PASS'
}
catch {
    $failure = $_.Exception.Message
    Write-Warning $failure
}
finally {
    $blocked = [Collections.Generic.List[string]]::new()
    try {
        for ($ancestor = $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                $blocked.Add("Reparse ancestor: $ancestor")
            }
        }
        if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { $blocked.Add('Output owner changed.') }
        foreach ($child in $children) {
            if (-not $child.exited -or -not $child.drained) { $blocked.Add("Child not finalized: $($child.label)") }
        }
        $processes = @(Get-CimInstance Win32_Process)
        $controllers = [Collections.Generic.HashSet[int]]::new()
        $controller = $PID
        while ($controller -gt 0 -and $controllers.Add($controller)) {
            $parent = $processes | Where-Object ProcessId -eq $controller | Select-Object -First 1
            if ($null -eq $parent) { break }
            $controller = [int]$parent.ParentProcessId
        }
        foreach ($process in $processes) {
            if ($controllers.Contains([int]$process.ProcessId)) { continue }
            if (($process.ExecutablePath -and $process.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($process.CommandLine -and $process.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
                $blocked.Add("Active output consumer: $($process.ProcessId)")
            }
        }
        foreach ($path in $generated) {
            if ([IO.Path]::GetFullPath($path) -ne $path -or [IO.Path]::GetDirectoryName($path) -ne $run) {
                $blocked.Add("Outside output: $path")
            } elseif (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { $blocked.Add("Unowned or reparse output: $path") }
            }
        }
    }
    catch { $blocked.Add($_.Exception.Message) }
    if ($blocked.Count -eq 0) {
        try {
            foreach ($path in $generated) {
                if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
            }
        }
        catch { $blocked.Add($_.Exception.Message) }
    }
    $cleanup = if ($blocked.Count -eq 0) { 'CLEANED' } else { 'BLOCKED' }
    if ($cleanup -eq 'BLOCKED' -and $outcome -eq 'PASS') { $outcome = 'CLEANUP_BLOCKED' }
    [ordered]@{
        status = $outcome; error = $failure; baseline = $baselineCommit; sourceRoot = $project
        variants = $results.ToArray(); children = $children.ToArray(); nativeUnityExecution = $false
        boundaries = @('Actual extracted methods; modeled Unity discovery, clock, heap and adoption side effects.',
            'Actual trace/export bodies; file operations redirected to memory; SweepTrace entry counted.',
            'Actual ObserveWorldCoin; string.Format and diagnostic property reads counted; coin business dependencies modeled.',
            'No Unity, Steam, performance timing, complete plugin compilation or independent acceptance.')
        cleanup = $cleanup; cleanupBlockedReasons = $blocked.ToArray()
        retained = 'Compiler/test logs and result.json; generated C#/EXE removed when cleanup checks allow.'
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
    Write-Output "DIAGNOSTICS_RESULT $run\result.json status=$outcome cleanup=$cleanup"
}
if ($outcome -ne 'PASS') { exit 1 }
