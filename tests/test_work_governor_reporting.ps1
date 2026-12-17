[CmdletBinding()]
param([string]$OutputRoot = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path $PSScriptRoot -Parent
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$outRoot = if ([string]::IsNullOrWhiteSpace($OutputRoot)) { Join-Path $project 'build' } else { [IO.Path]::GetFullPath($OutputRoot) }
$run = Join-Path $outRoot ('work-governor-reporting-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$script:outcome = 'ERROR'
$script:errorText = ''
$script:cscPath = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$script:cscBefore = ''
$script:cscAfter = ''
$script:resultPath = Join-Path $run 'result.json'
function Write-NewJson([string]$Path, $Value) {
    $json = $Value | ConvertTo-Json -Depth 8
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    $fs = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
}
try {
$null = New-Item -ItemType Directory -Path $run
$files = @(
    Resolve-EtgmSrc 'EtgMultiplayerMod.cs'
    Resolve-EtgmSrc 'EtgMultiplayerProfiler.cs'
    Resolve-EtgmSrc 'EtgMultiplayerReceiveLatencyCore.cs'
    Resolve-EtgmSrc 'EtgMultiplayerWorkScheduler.cs'
    Join-Path $project 'tests/WorkGovernorReportingTests.cs'
    Join-Path $project 'tests/test_work_governor_reporting.ps1'
)
$manifest = foreach ($source in $files) {
    $target = Join-Path $run (Split-Path $source -Leaf)
    Copy-Item -LiteralPath $source -Destination $target
    [pscustomobject]@{ source=$source; snapshot=$target; sha256=(Get-FileHash -LiteralPath $target).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$script:cscBefore = (Get-FileHash -LiteralPath $script:cscPath).Hash
$mod = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerMod.cs'))
$profiler = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerProfiler.cs'))
$governor = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerWorkScheduler.cs'))
$template = [IO.File]::ReadAllText((Join-Path $run 'WorkGovernorReportingTests.cs'))
function Method([string]$Text, [string]$Name, [switch]$Optional) {
    $match = [regex]::Match($Text, '(?m)^        (?:private|internal) (?:static )?(?:void|int|double|string) ' + $Name + '\([^)]*\)\s*\{')
    if (-not $match.Success) { if ($Optional) { return '' }; throw "Missing method $Name" }
    $open = $Text.IndexOf('{', $match.Index)
    $depth = 1; $end = $open + 1
    while ($depth -gt 0 -and $end -lt $Text.Length) {
        if ($Text[$end] -eq '{') { $depth++ }
        elseif ($Text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced method $Name" }
    return $Text.Substring($match.Index, $end - $match.Index)
}
# The gameplay tail marks a pending sample. It is reported by the next
# ProfileBeginFrame, not by ProfileFrame itself. Project that boundary as well.
$update = Method $mod 'Update'
$tail = [regex]::Match($update, '(?s)// R6 \(plan 9\.2\.1/9\.2\.2\):.*?ProfileFrame\(Time\.realtimeSinceStartup - profileFrameStart\);')
$begin = [regex]::Match($update, 'ProfileBeginFrame\(dt\);')
if (!$tail.Success -or !$begin.Success -or $begin.Index -ge $tail.Index) { throw 'Missing actual Update reporting boundary' }
$boundary = $tail.Value + [Environment]::NewLine + $begin.Value
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$latency = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerReceiveLatencyCore.cs'))
$core = ([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($latency, $options).
    GetRoot().Members.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReceiveLatencyCore' }).ToString()
$owner = [regex]::Match($profiler, 'private readonly ReceiveLatencyCore receiveLatencyCore = new ReceiveLatencyCore\(\);')
if (!$owner.Success) { throw 'Missing receive latency owner' }
$template = $template.Replace('/* RECEIVE_LATENCY */', $core + [Environment]::NewLine + $owner.Value)
function Generate([string]$UpdateBoundary, [string]$ProfilerText) {
    $constants = foreach ($name in @('PerfBuckets', 'FrameSeriesCapacity', 'PerfFrameBucketMs',
        'PerfReceiveBucketMs', 'PerfDelayBucketMs', 'PerfFrameWorkBurstMs', 'PerfReportSeconds')) {
        $constant = [regex]::Matches($ProfilerText, "private const (?:int|double) $name = [^;]+;")
        if ($constant.Count -ne 1) { throw "Missing or duplicated report constant: $name" }
        $constant[0].Value
    }
    $methods = @('PerfBucket', 'PerfQuantile', 'PerfReset', 'PerfFrame', 'PerfLine', 'ProfileFrame',
        'ProfileBeginFrame', 'CompleteProfileFrame') |
        ForEach-Object { Method $ProfilerText $_ }
    $cache = Method $ProfilerText 'PerfSetWorkGovernorLine' -Optional
    if ($cache) { $cache += "`nprivate string workGovernorLine = `"`";" }
    return $template.Replace('/* METHODS */', ($methods -join "`n")).Replace('/* UPDATE_TAIL */', $UpdateBoundary).
        Replace('/* REPORT_CONSTANTS */', ($constants -join "`n")).Replace('/* LEGACY_CACHE */', $cache)
}
$instrumented = $governor.Replace("public string ReportLine()`r`n        {",
    "public int TestReportCalls;`r`n        public string ReportLine()`r`n        {`r`n            TestReportCalls++;")
if ($instrumented -eq $governor) {
    $instrumented = $governor.Replace("public string ReportLine()`n        {",
        "public int TestReportCalls;`n        public string ReportLine()`n        {`n            TestReportCalls++;")
}
if ($instrumented -eq $governor) { throw 'Missing report instrumentation anchor' }
$instrumentedPath = Join-Path $run 'InstrumentedGovernor.cs'
[IO.File]::WriteAllText($instrumentedPath, $instrumented)
function Invoke-Case([string]$Name, [string]$UpdateBoundary, [string]$ProfilerText) {
    $generated = Join-Path $run "$Name.cs"
    [IO.File]::WriteAllText($generated, (Generate $UpdateBoundary $ProfilerText))
    $exe = Join-Path $run "$Name.exe"
    $compile = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 "/out:$exe" $generated $instrumentedPath 2>&1)
    $compile | Set-Content -LiteralPath (Join-Path $run "$Name.compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Reporting compile failed: $Name`n$($compile -join "`n")" }
    $output = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $text = $output -join "`n"
    $text | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    $summary = [regex]::Matches($text, '(?m)^GOVERNOR-REPORT checks=(\d+) failures=(\d+)\r?$')
    if ($summary.Count -ne 1 -or $text.Contains('UNEXPECTED')) { throw "Reporting did not finish: $Name`n$text" }
    return [pscustomobject]@{name=$Name; exitCode=$exit; checks=[int]$summary[0].Groups[1].Value;
        failures=[int]$summary[0].Groups[2].Value; output=$text}
}
$baseline = Invoke-Case 'baseline' $boundary $profiler
$baseline | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'baseline.json') -Encoding utf8
if ($baseline.exitCode -ne 0 -or $baseline.failures -ne 0) { throw "Reporting baseline failed`n$($baseline.output)" }
Write-Host $baseline.output
$line = Method $profiler 'PerfLine'
$wiring = @(
    @{ name='no-update-formatting'; pass=($update -notmatch 'ReportLine\(|PerfLine\(|PerfSetWorkGovernorLine\(') },
    @{ name='no-cached-report'; pass=($profiler -notmatch '\bworkGovernorLine\b|\bPerfSetWorkGovernorLine\b') },
    @{ name='single-report-consumer'; pass=([regex]::Matches($profiler, 'workGovernor\.ReportLine\(\)').Count -eq 1 -and
        [regex]::Matches($line, 'workGovernor\.ReportLine\(\)').Count -eq 1) },
    @{ name='close-before-profile'; pass=($boundary.Contains('workGovernor.EndFrame(') -and
        $boundary.IndexOf('workGovernor.EndFrame(') -lt $boundary.IndexOf('ProfileFrame(')) }
)
foreach ($case in $wiring) { if (-not $case.pass) { throw "Reporting wiring failed: $($case.name)" } }
function Once([string]$Text, [string]$From, [string]$To) {
    if ([regex]::Matches($Text, [regex]::Escape($From)).Count -ne 1) { throw "Nonunique mutation anchor: $From" }
    return $Text.Replace($From, $To)
}
$endFrame = 'workGovernor.EndFrame((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency), dt * 1000.0);'
$profile = $begin.Value
$report = 'line.Append(" | ").Append(workGovernor.ReportLine());'
$mutations = @(
    @{name='per-frame-report'; target='mod'; from=$endFrame; to="$endFrame workGovernor.ReportLine();"; fail='first frame does not format'},
    @{name='whole-per-frame-line'; target='mod'; from=$endFrame; to="$endFrame PerfLine(`"UNUSED`");"; fail='first frame does not format'},
    @{name='missing-report'; target='profiler'; from=$report; to=''; fail='report includes current closed frame'},
    @{name='double-report'; target='profiler'; from=$report; to="$report workGovernor.ReportLine();"; fail='deadline formats once'},
    @{name='no-close'; target='mod'; from=$endFrame; to=''; fail='all unsent frames remain counted'},
    @{name='late-close'; target='mod'; from=$endFrame; to=''; secondFrom=$profile; secondTo="$profile $endFrame"; fail='report includes current closed frame'},
    @{name='short-interval'; target='profiler'; from='PerfReportSeconds = 30.0'; to='PerfReportSeconds = 29.0'; fail='before deadline does not format'},
    @{name='long-interval'; target='profiler'; from='PerfReportSeconds = 30.0'; to='PerfReportSeconds = 31.0'; fail='deadline formats once'},
    @{name='deadline-exclusive'; target='profiler'; from='now - perfWindowStart < PerfReportSeconds'; to='now - perfWindowStart <= PerfReportSeconds'; fail='deadline formats once'},
    @{name='ignore-disabled'; target='profiler'; from='!perfReportAlways || now - perfWindowStart'; to='now - perfWindowStart'; fail='disabled reports do not format'},
    @{name='drop-frame-samples'; target='profiler'; from='perfFrameSamples++;'; to='if (perfReportAlways) perfFrameSamples++;'; fail='disabled reports preserve frame accounting and log tick'},
    @{name='drop-ring-samples'; target='profiler'; from='runFrameTotal++;'; to='if (perfReportAlways) runFrameTotal++;'; fail='disabled reports preserve frame accounting and log tick'},
    @{name='no-reset-window'; target='profiler'; from="            perfWindowStart = -1.0;"; to=''; fail='reset boundary remains quiet'},
    @{name='stale-latency'; target='profiler'; from='receiveLatencyCore.Reset();'; to=''; fail='reset clears receive latency'},
    @{name='wrong-governor'; target='profiler'; from=$report; to='line.Append(" | ").Append(new FrameWorkGovernor().ReportLine());'; fail='report includes current closed frame'}
)
$results = foreach ($mutation in $mutations) {
    $m = $boundary; $p = $profiler
    if ($mutation.target -eq 'mod') {
        $m = Once $m $mutation.from $mutation.to
        if ($mutation.secondFrom) { $m = Once $m $mutation.secondFrom $mutation.secondTo }
    } else { $p = Once $p $mutation.from $mutation.to }
    $result = Invoke-Case $mutation.name $m $p
    $expected = '(?m)^FAIL ' + [regex]::Escape($mutation.fail) + '\r?$'
    if ($result.exitCode -ne 1 -or $result.checks -ne $baseline.checks -or $result.failures -le 0 -or
        $result.output -notmatch $expected) { throw "Reporting mutant not caught completely: $($mutation.name)`n$($result.output)" }
    [pscustomobject]@{name=$result.name; exitCode=$result.exitCode; checks=$result.checks;
        failures=$result.failures; expectedFailure=$mutation.fail}
}
foreach ($entry in $manifest) {
    foreach ($path in @($entry.source, $entry.snapshot)) {
        if ((Get-FileHash -LiteralPath $path).Hash -ne $entry.sha256) { throw "Input drift: $path" }
    }
}
$reportPayload = [ordered]@{passed=$true; checks=$baseline.checks; mutants=@($results); wiring=$wiring;
    generatedSha256=(Get-FileHash -LiteralPath (Join-Path $run 'baseline.cs')).Hash;
    instrumentedGovernorSha256=(Get-FileHash -LiteralPath $instrumentedPath).Hash;
    nativeUnityExecution=$false; productBuilt=$false;
    formalPluginDeployed=$false; evidence=$run}
Write-NewJson (Join-Path $run 'result.json') $reportPayload
Write-Host "GOVERNOR-REPORT PASS $($baseline.checks) checks / $(@($results).Count) mutants / $($wiring.Count) wiring $run"
$script:outcome = 'PASS'
}
catch {
    $script:errorText = ($_ | Out-String).Trim()
    Write-Host ("REPORT-ERROR " + $script:errorText)
}
finally {
    $script:cscAfter = if (Test-Path -LiteralPath $script:cscPath) { (Get-FileHash -LiteralPath $script:cscPath).Hash } else { '' }
    $drift = @()
    foreach ($entry in $manifest) {
        foreach ($p in @($entry.source, $entry.snapshot)) {
            if (-not (Test-Path -LiteralPath $p)) { $drift += "missing: $p"; continue }
            if ((Get-FileHash -LiteralPath $p).Hash -ne $entry.sha256) { $drift += "drift: $p" }
        }
    }
    if ($script:cscAfter -ne $script:cscBefore) { $drift += "drift: $script:cscPath" }
    if ($drift.Count -ne 0) {
        $script:outcome = 'FAIL'
        $script:errorText = (@($script:errorText) + @($drift -join '; ') | Where-Object { $_ }) -join ' | '
    }
    if (-not (Test-Path -LiteralPath $script:resultPath)) {
        try {
            Write-NewJson $script:resultPath ([ordered]@{ schema='issue8-dsh-workgovernor-reporting-result-v1'
                status=$script:outcome; error=$script:errorText; run=$run; cscBefore=$script:cscBefore
                cscAfter=$script:cscAfter; finalizedBy='finally'; finalizedAtUtc=[DateTime]::UtcNow.ToString('o') })
        } catch { Write-Host ('REPORT-RESULT-WRITE-ERROR ' + ($_ | Out-String).Trim()) }
    }
    try {
        Write-NewJson (Join-Path $run 'cleanup.json') ([ordered]@{ schema='issue8-dsh-workgovernor-reporting-cleanup-v1'
            run=$run; outcome=$script:outcome; inputDrift=$drift; cscDrift=($script:cscAfter -ne $script:cscBefore)
            resultWritten=(Test-Path -LiteralPath $script:resultPath); finalizedAtUtc=[DateTime]::UtcNow.ToString('o') })
    } catch { Write-Host ('REPORT-CLEANUP-WRITE-ERROR ' + ($_ | Out-String).Trim()) }
    Write-Host ("REPORT-SUMMARY outcome=" + $script:outcome + " run=" + $run)
    if ($script:outcome -ne 'PASS') { exit 1 }
}
