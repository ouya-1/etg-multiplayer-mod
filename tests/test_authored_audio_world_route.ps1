# Thin route sub-runner for the AuthoredAudio world route (issue #13 / H4).
# It deliberately owns NO safety fence of its own: the reviewed parent runner
# (tests/test_authored_audio_review.ps1 -Mode route) creates the fresh GUID fixture under %TEMP%,
# pre-computes this script's output directory, fences every real input identity before and after
# this process, bounds this process with a real pid/start/terminal record and always removes the
# fixture. This script compiles tests/AuthoredAudioWorldRouteTests.cs with .NET Framework csc, runs
# it against the compiled source adapter, keeps a process record for every child it starts
# (children.json, written the moment the process exists) and writes its own evidence
# (compile.log/run.log/result.json) into the pre-assigned directory.
# It never touches src/, the public build, local/ or any old %TEMP% content.
param(
    [Parameter(Mandatory)][string]$Candidate,
    [string]$SourceDirectory = '',
    [Parameter(Mandatory)][string]$OutputRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Label = 'route',
    [int]$CompileTimeoutSeconds = 120,
    [int]$RunTimeoutSeconds = 120
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$Candidate = (Resolve-Path -LiteralPath $Candidate).Path
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (!(Test-Path -LiteralPath $OutputRoot -PathType Container)) { throw "output root is missing: $OutputRoot" }
if (!($out.StartsWith($OutputRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase))) {
    throw "output directory is not under the output root: $out"
}
if (Test-Path -LiteralPath $out) { throw "output directory already exists (not ours): $out" }
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
$gameRoot = Split-Path -Parent $project
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$testSource = Join-Path $PSScriptRoot 'AuthoredAudioWorldRouteTests.cs'
if (!(Test-Path -LiteralPath $testSource -PathType Leaf)) { throw "route test source is missing: $testSource" }

$null = New-Item -ItemType Directory -Path $out
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
Copy-Item -LiteralPath $testSource -Destination $inputs
Copy-Item -LiteralPath $PSCommandPath -Destination $inputs

# The route SUT is the real product source, not the plugin assembly: the five pure-CLR core sources
# are frozen into this fixture first, the adapter is generated from that frozen root (never from the
# live tree), and both the generation manifest and the frozen core identities travel with the child
# receipt. The frozen root is what the generator reads, so the compile input cannot drift.
$frozenRoot = Join-Path $out 'frozen'
$frozenSrc = Join-Path $frozenRoot 'src'
$null = New-Item -ItemType Directory -Path $frozenSrc -Force
$coreFiles = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerAuthoredAudioDelivery.cs', 'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileDescriptor.cs')
# The generator enumerates the declarations of every src file (not just the five compiled cores), so
# the whole read set is frozen here: every copy is compared against the identity taken from the
# original file BEFORE the copy, never against a re-sample of the copy itself.
$frozenSources = New-Object System.Collections.ArrayList
$freezeProblem = $null
foreach ($sourceFile in @(Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs' -File | Sort-Object Name)) {
    $sourceSha = (Get-FileHash -LiteralPath $sourceFile.FullName -Algorithm SHA256).Hash
    $sourceBytes = $sourceFile.Length
    $target = Join-Path $frozenSrc $sourceFile.Name
    Copy-Item -LiteralPath $sourceFile.FullName -Destination $target
    $copySha = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    $copyBytes = (Get-Item -LiteralPath $target).Length
    if ($copySha -ne $sourceSha -or $copyBytes -ne $sourceBytes) { $freezeProblem = "frozen copy mismatch: $($sourceFile.Name)"; break }
    [void]$frozenSources.Add([ordered]@{ file = 'src/' + $sourceFile.Name; source = $sourceFile.FullName; sourceBytes = $sourceBytes; sha256 = $sourceSha; copyBytes = $copyBytes; copySha256 = $copySha })
}
foreach ($coreName in $coreFiles) {
    if (@($frozenSources | Where-Object { (Split-Path -Leaf $_.file) -eq $coreName }).Count -ne 1) { $freezeProblem = "frozen core source missing: $coreName"; break }
}
$frozenCore = @($frozenSources | Where-Object { $coreFiles -contains (Split-Path -Leaf $_.file) })
$adapterInfo = [ordered]@{ generated = $false; library = $null; spans = 0; consts = 0; boundary = 0; bytes = 0; manifestSha256 = $null; problem = $null; entries = @(); frozenSources = @($frozenSources); frozenCore = @($frozenCore) }
$adapterLibrary = Join-Path $PSScriptRoot 'extract_authored_audio_route.ps1'
if ($freezeProblem) {
    $adapterInfo.problem = $freezeProblem
} elseif (!(Test-Path -LiteralPath $adapterLibrary)) {
    $adapterInfo.problem = "adapter library missing: $adapterLibrary"
} else {
    try {
        # ParserRoot is the real repository tool root (it owns tools/Roslyn and tools/sync_audit);
        # SourceRoot is the frozen tree the adapter is generated from.
        . $adapterLibrary -SourceRoot $frozenRoot -ParserRoot $project -Quiet
        $adapterResult = New-RouteAdapter -SourceRoot $frozenRoot -ParserRoot $project
        $adapterOut = Join-Path $out 'route-adapter'
        $null = New-Item -ItemType Directory -Path $adapterOut
        $adapterText = [string]$adapterResult.text
        [IO.File]::WriteAllText((Join-Path $adapterOut 'RouteAdapter.generated.cs'), $adapterText, (New-Object Text.UTF8Encoding($false)))
        $adapterResult.manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $adapterOut 'route-adapter.manifest.json') -Encoding utf8
        $adapterInfo.generated = $true
        $adapterInfo.library = $adapterLibrary
        $adapterInfo.spans = @($adapterResult.manifest.spans).Count
# The real span records travel with their real field names; the parent binds only the three entry
# methods to them, and never invents a parallel schema.
$adapterInfo.memberSpans = @(foreach ($spanRecord in @($adapterResult.manifest.spans)) {
    [ordered]@{
        file = $spanRecord.file; member = $spanRecord.member
        sourceStartOffset = $spanRecord.sourceStartOffset; sourceLength = $spanRecord.sourceLength
        sourceSha256 = $spanRecord.sourceSha256
        generatedOffset = $spanRecord.generatedOffset; generatedLength = $spanRecord.generatedLength
    }
})
        $adapterInfo.consts = @($adapterResult.manifest.resolvedConsts).Count
        $adapterInfo.boundary = @($adapterResult.manifest.boundary).Count
        $adapterInfo.bytes = $adapterText.Length
        $adapterInfo.manifestSha256 = (Get-FileHash -LiteralPath (Join-Path $adapterOut 'route-adapter.manifest.json') -Algorithm SHA256).Hash
        $adapterInfo.entries = @($adapterResult.manifest.entries)
    } catch {
        $adapterInfo.problem = "adapter generation failed: $($_.Exception.Message)"
    }
}

# The real Protocol tree (frozen above) is the single source of WireProtocol.Revision: no container
# is spliced into the adapter any more, so the real tree and the generated adapter can never
# disagree about the protocol generation.
$revisionInfo = [ordered]@{ generated = $false; injected = $false; source = $null; value = $null; sha256 = $null; problem = $null }
try {
    $protocolPath = Join-Path $frozenSrc 'EtgMultiplayerProtocol.cs'
    $protocolText = [IO.File]::ReadAllText($protocolPath)
    $match = [regex]::Match($protocolText, 'const\s+byte\s+Revision\s*=\s*([0-9]+)\s*;')
    if (!$match.Success) { throw 'WireProtocol.Revision not found in the frozen Protocol source' }
    $revisionInfo.value = [int]$match.Groups[1].Value
    $revisionInfo.source = $protocolPath
    $revisionInfo.sha256 = (Get-FileHash -LiteralPath $protocolPath -Algorithm SHA256).Hash
    $adapterFile = Join-Path $out 'route-adapter\RouteAdapter.generated.cs'
    if (!(Test-Path -LiteralPath $adapterFile)) { throw 'adapter file missing after generation' }
    if ([IO.File]::ReadAllText($adapterFile) -match 'class\s+WireProtocol\b') {
        throw 'the generated adapter declares WireProtocol; the real Protocol tree must be the only one'
    }
    $revisionInfo.generated = $true
    $revisionInfo.adapterSha256 = (Get-FileHash -LiteralPath $adapterFile -Algorithm SHA256).Hash
} catch { $revisionInfo.problem = "route revision record failed: $($_.Exception.Message)" }

# Every started process is registered the moment it exists (pid first, start time second) and the
# record file is rewritten with Flush(true) + read-back, so a failure later in this script cannot
# lose the identity or the terminal state of a process this run created.
$script:children = New-Object System.Collections.ArrayList
function Save-Children {
    $path = Join-Path $out 'children.json'
    # An empty ArrayList piped into ConvertTo-Json yields $null and GetBytes($null) always throws:
    # the empty case is written as a literal array and the read-back must see the same count.
    $expected = $script:children.Count
    $json = if ($expected -eq 0) { '[]' } else { @($script:children) | ConvertTo-Json -Depth 6 }
    if ([string]::IsNullOrWhiteSpace($json)) { $json = '[]' }
    try {
        $stream = [IO.File]::Open($path, [IO.FileMode]::Create, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($json)
            $stream.Write($bytes, 0, $bytes.Length)
            $stream.Flush($true)
        } finally { $stream.Dispose() }
        $readBack = @(Get-Content -LiteralPath $path -Raw | ConvertFrom-Json)
        if ($readBack.Count -ne $expected) { throw "children.json read-back failed: $($readBack.Count) != $expected" }
    } catch { throw }
}
Save-Children

# Bounded child on a real .NET Process: the record exists before Start, identity is saved the moment
# the pid exists, and drain is proven by the redirected async pumps reaching EOF inside a bounded
# window -- an instantaneous exclusive handle on the log file proves nothing about the pump.
function Invoke-Bounded {
    param([string]$File, [string[]]$Arguments, [string]$Tag, [int]$TimeoutSeconds)
    $stdout = Join-Path $out "$Tag.out.log"
    $stderr = Join-Path $out "$Tag.err.log"
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = $File
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    foreach ($argument in $Arguments) { [void]$psi.ArgumentList.Add($argument) }
    $record = [ordered]@{
        tag = $Tag; file = $File; arguments = @($Arguments); pid = $null; started = $null
        terminal = $false; drained = $false; timedOut = $false; confirmed = $false
        probeError = $null; exit = $null; seconds = $null; stdout = $stdout; stderr = $stderr
    }
    [void]$script:children.Add($record)          # registered before the process exists
    Save-Children
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $proc = New-Object Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()
    $record.pid = $proc.Id                       # identity saved the moment the pid exists
    Save-Children
    try { $record.started = $proc.StartTime.ToString('o') } catch { $record.started = "UNREADABLE: $($_.Exception.Message)" }
    Save-Children
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $terminal = $proc.WaitForExit($TimeoutSeconds * 1000)
    if (!$terminal) {
        $record.timedOut = $true
        try { $proc.Kill($true) } catch { }
        $terminal = $proc.WaitForExit(10000)
    }
    $record.terminal = [bool]$terminal
    if ($terminal) { try { $record.exit = $proc.ExitCode } catch { $record.exit = $null } }
    $drained = $false
    try { $drained = [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($outTask, $errTask), 10000) } catch { $drained = $false }
    $record.drained = [bool]$drained
    if ($record.drained) {
        try { [IO.File]::WriteAllText($stdout, [string]$outTask.Result) } catch { }
        try { [IO.File]::WriteAllText($stderr, [string]$errTask.Result) } catch { }
    }
    # Bounded confirmation that the process is really gone: only the exact "no such process" error id
    # counts as gone; every other probe failure stays unproven instead of being swallowed.
    $confirmDeadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $confirmDeadline) {
        try { $null = Get-Process -Id $record.pid -ErrorAction Stop }
        catch {
            if ($_.FullyQualifiedErrorId -eq 'NoProcessFoundForGivenId,Microsoft.PowerShell.Commands.GetProcessCommand') {
                $record.confirmed = $true
            } else {
                $record.probeError = "UNREADABLE: $($_.FullyQualifiedErrorId)"
            }
        }
        if ($record.confirmed -or $null -ne $record.probeError) { break }
        Start-Sleep -Milliseconds 100
    }
    $watch.Stop()
    $record.seconds = [math]::Round($watch.Elapsed.TotalSeconds, 3)
    Save-Children
    return $record
}

$compile = $null; $run = $null; $summary = ''; $failures = @(); $testExit = $null; $compileErrors = @()
$resultWritten = $false
try {
    $exe = Join-Path $out 'AuthoredAudioWorldRouteTests.exe'
    $frameworkRoot = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $frameworkRefs = @('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $frameworkRoot $_ }
    foreach ($frameworkRef in $frameworkRefs) {
        if (!(Test-Path -LiteralPath $frameworkRef)) { $blocked += "framework metadata reference missing: $frameworkRef" }
    }
    # The compile input is exactly the same set the in-memory precheck uses: the fixture, the
    # generated adapter and the five frozen pure-CLR core sources (7 trees), C# 5, an exe with the
    # natural Main(string[]) entry point and the same three framework references.
    $coreCompileSources = @($coreFiles | ForEach-Object { Join-Path $frozenSrc $_ })
    $compileArgs = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe') +
        @($frameworkRefs | ForEach-Object { '-reference:' + $_ }) + @(
        "-out:$exe", (Join-Path $inputs 'AuthoredAudioWorldRouteTests.cs'),
        (Join-Path $out 'route-adapter\RouteAdapter.generated.cs')) + $coreCompileSources
    $compile = Invoke-Bounded $compiler $compileArgs 'compile' $CompileTimeoutSeconds
    $compileLog = @(Get-Content -LiteralPath $compile.stdout -ErrorAction SilentlyContinue) +
        @(Get-Content -LiteralPath $compile.stderr -ErrorAction SilentlyContinue)
    $compileLog | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
    $compileErrors = @($compileLog | Where-Object { $_ -match 'error [A-Z]{2}[0-9]{4}' })
    if ($compile.exit -eq 0 -and $compile.terminal -and $compile.drained -and $compileErrors.Count -eq 0) {
        # No game Managed directory and no BepInEx/core are handed to the fixture any more: the SUT is
        # the adapter compiled into the test assembly, and the game plugin is never loaded.
        $runArgs = @()
        $run = Invoke-Bounded $exe $runArgs 'run' $RunTimeoutSeconds
        $runLog = @(Get-Content -LiteralPath $run.stdout -ErrorAction SilentlyContinue) +
            @(Get-Content -LiteralPath $run.stderr -ErrorAction SilentlyContinue)
        $testExit = $run.exit
        $summaryLines = @($runLog | Where-Object { $_ -match '^SUMMARY ' })
        if ($summaryLines.Count -eq 1) { $summary = $summaryLines[0] }
        $failures = @($runLog | Where-Object { $_ -match '^FAIL ' })
        $runLog | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
    } else {
        @() | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
    }
} finally {
    Save-Children
    if (!$resultWritten) {
        $result = [ordered]@{
            schema = 'issue13-dsh-audio-world-route-child-v1'
            label = $Label
            outputDirectory = $out
            candidate = @{ path = $Candidate; sha256 = (Get-FileHash -LiteralPath $Candidate -Algorithm SHA256).Hash }
            sourceDirectory = $SourceDirectory
            compile = $compile
            run = $run
            compileExit = $(if ($null -eq $compile) { $null } else { $compile.exit })
            testExit = $testExit
            summary = $summary
            failures = @($failures)
            compileErrors = @($compileErrors | Select-Object -First 5)
            children = @($script:children)
            adapter = $adapterInfo
            revision = $revisionInfo
            nativeUnityExecution = $false
            deployed = $false
            scope = 'Offline source-adapter compilation and execution without loading the frozen candidate assembly only. No Unity/Wwise native execution, no game start, no deployment, no network.'
        }
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
        $resultWritten = $true
    }
}

Write-Output ("SUMMARY " + $summary)
$failures | ForEach-Object { Write-Output $_ }
Write-Output ("ROUTE_OUTPUT " + $out)
# Every child record must be terminal, drained, confirmed gone and free of probe errors: these gates
# are what turns a printed BLOCKED line into an actual failure of this child runner.
$blocked = New-Object System.Collections.ArrayList
foreach ($record in @($script:children)) {
    if ($null -eq $record) { continue }
    $tag = [string]$record.tag
    if (!$record.terminal) { [void]$blocked.Add("child-$tag-not-terminal") }
    if ($record.timedOut) { [void]$blocked.Add("child-$tag-timed-out") }
    if (!$record.drained) { [void]$blocked.Add("child-$tag-drain-unproven") }
    if (!$record.confirmed) { [void]$blocked.Add("child-$tag-gone-unconfirmed") }
    if ($null -ne $record.probeError) { [void]$blocked.Add("child-$tag-probe-$($record.probeError)") }
    if ($record.started -is [string] -and $record.started.StartsWith('UNREADABLE')) { [void]$blocked.Add("child-$tag-start-unreadable") }
}
if ($null -eq $compile) { [void]$blocked.Add('compile-record-missing') }
if (!$adapterInfo.generated) { [void]$blocked.Add('route-adapter-not-generated') }
if (!$revisionInfo.generated) { [void]$blocked.Add('route-revision-not-generated') }
if ($null -ne $revisionInfo.problem) { [void]$blocked.Add("route-revision-$($revisionInfo.problem)") }
if ($null -ne $adapterInfo.problem) { [void]$blocked.Add("route-adapter-$($adapterInfo.problem)") }
if ($null -eq $run) { [void]$blocked.Add('run-record-missing') }
if ($compileErrors.Count -gt 0) { [void]$blocked.Add('compile-errors') }
if ($null -eq $testExit -or $testExit -ne 0) { [void]$blocked.Add('test-exit') }
if ($summary -notmatch 'failures=0') { [void]$blocked.Add('summary-failures') }
$blocked | ForEach-Object { Write-Output ("BLOCKED " + $_) }
if ($blocked.Count -gt 0) { exit 1 }
exit 0
