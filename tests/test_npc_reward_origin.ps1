param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$OutputDirectory,
    [switch]$NoMutations
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke pwsh -NoProfile.' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$core = Join-Path $game 'BepInEx/core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll','Mono.Cecil.dll','HarmonyXInterop.dll')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-npc-reward-origin-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-npc-reward-origin-', [StringComparison]::Ordinal)) {
    throw 'OUTPUT_MUST_BE_EXCLUSIVE_TEMP_CHILD'
}
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($cursor = [IO.Path]::GetFullPath($Path); $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_PATH: $cursor"
        }
    }
}
Assert-NoReparse $output
$scratch = Join-Path $output 'scratch'
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status='NOT_RUN'; sourceDirectory=$sourceRoot; gameDirectory=$game; outputDirectory=$output
    cases=[Collections.Generic.List[object]]::new(); mutations=[Collections.Generic.List[object]]::new()
    childProcesses=[Collections.Generic.List[object]]::new(); cleanup='NOT_RUN'; runnerExit=1; error=$null
    realHarmony=$true; nativeUnityExecution=$false; paymentAuthority=$false
    boundaries=@('Full selected RewardOrigin product source and real Harmony execute against NpcRewardOriginTests.'
        'Loot factory, coroutine owners, Unity objects and delivery sinks are fixtures; no native game or payment authority executes.')
}
function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$Name) {
    $launch = @{ FilePath=$Executable; WorkingDirectory=$scratch; WindowStyle='Hidden'; PassThru=$true
        RedirectStandardOutput=(Join-Path $output "$Name.log"); RedirectStandardError=(Join-Path $output "$Name.err.log") }
    if ($Arguments.Count) { $launch.ArgumentList = $Arguments }
    $process = Start-Process @launch
    $processes.Add($process)
    $exited = $process.WaitForExit(60000)
    if (-not $exited) { $process.Kill(); $process.WaitForExit() }
    $report.childProcesses.Add([pscustomobject]@{name=$Name;pid=$process.Id;exitCode=$process.ExitCode;exited=$process.HasExited;timeout=-not $exited})
    if (-not $exited) { throw "CHILD_TIMEOUT: $Name" }
    return $process.ExitCode
}
function Run-Case([string]$Name, [string]$Text) {
    $sourcePath = Join-Path $scratch 'product.cs'
    [IO.File]::WriteAllText($sourcePath,$Text,[Text.UTF8Encoding]::new($false))
    $exe = Join-Path $scratch 'origin.exe'
    $case = [pscustomobject]@{name=$Name;compileExit=$null;testExit=$null;compilerErrors=$null;compilerWarnings=$null;checks=$null;failures=$null}
    $report.cases.Add($case)
    $arguments = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/optimize-',
        '/r:System.dll','/r:System.Core.dll',('/r:"{0}"' -f (Join-Path $scratch '0Harmony.dll')),('/out:"{0}"' -f $exe),
        ('"{0}"' -f $sourcePath),('"{0}"' -f (Join-Path $scratch 'NpcRewardOriginTests.cs')))
    $case.compileExit = Invoke-Child $compiler $arguments "$Name-compile"
    $compileLog = [IO.File]::ReadAllText((Join-Path $output "$Name-compile.log")) + [IO.File]::ReadAllText((Join-Path $output "$Name-compile.err.log"))
    $case.compilerErrors = [regex]::Matches($compileLog,'error CS\d+:').Count
    $case.compilerWarnings = [regex]::Matches($compileLog,'warning CS\d+:').Count
    if ($case.compileExit -ne 0) { throw "FIXTURE_COMPILE_FAILED: $Name (not behavioral red)" }
    $case.testExit = Invoke-Child $exe @() "$Name-run"
    $log = [IO.File]::ReadAllText((Join-Path $output "$Name-run.log"))
    $summary = [regex]::Match($log,'(?m)^NPC-ORIGIN checks=(\d+) failures=(\d+) realHarmony=true nativeUnityExecution=false paymentAuthority=false\r?$')
    if (-not $summary.Success) { throw "SUMMARY_MISSING: $Name" }
    $case.checks = [int]$summary.Groups[1].Value
    $case.failures = [int]$summary.Groups[2].Value
    if ($case.testExit -notin @(0,1) -or (($case.testExit -eq 0) -ne ($case.failures -eq 0))) { throw "FIXTURE_ERROR: $Name" }
    Write-Host "NPC_ORIGIN_CASE=$Name compile=$($case.compileExit) test=$($case.testExit) checks=$($case.checks) failures=$($case.failures)"
    return $case
}
$mutations = @(
    @{name='nested-inherits'; before='npcSpawnPending = null;'; after='npcSpawnPending = frame.origin;'},
    @{name='no-finalizer-unwind'; before='npcSpawnFrame = frame.previous;'; after='npcSpawnFrame = frame;'},
    @{name='no-pre-drop-marker'; before='origin.plugin.ObserveNpcRewardClone(origin, item);'; after='GC.KeepAlive(item);'},
    @{name='no-epoch-check'; before='origin.epoch == sessionEpoch && '; after=''},
    @{name='no-generation-check'; before='origin.generation == npcRewardOriginGeneration && '; after=''},
    @{name='unbounded-trace'; before='npcRewardOriginLogs >= 16'; after='false'}
)
Write-Output "NPC_ORIGIN_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    $null = New-Item -ItemType Directory -Path $scratch
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "COMPILER_MISSING: $compiler" }
    $source = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerNpcRewardOrigin.cs'))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcRewardOriginTests.cs') -Destination $scratch
    foreach ($dependency in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $scratch }
    $baseline = Run-Case 'baseline' $source
    if ($baseline.testExit -ne 0 -or $baseline.checks -eq 0) { $report.status='FAIL'; throw 'BASELINE_BEHAVIOR_FAILED' }
    if (-not $NoMutations) {
        foreach ($mutation in $mutations) {
            if ([regex]::Matches($source,[regex]::Escape($mutation.before)).Count -ne 1) { throw "MUTATION_NOT_UNIQUE: $($mutation.name)" }
            $result = Run-Case $mutation.name ($source.Replace($mutation.before,$mutation.after))
            $rejected = $result.testExit -eq 1 -and $result.failures -gt 0 -and $result.checks -eq $baseline.checks
            $report.mutations.Add([pscustomobject]@{name=$mutation.name;rejected=$rejected})
            if (-not $rejected) { $report.status='FAIL'; throw "MUTANT_NOT_BEHAVIORALLY_REJECTED: $($mutation.name)" }
        }
    }
    $report.status='PASS'
} catch {
    if ($report.status -ne 'FAIL') { $report.status='ERROR' }
    $report.error=$_.Exception.Message
    Write-Output "NPC_ORIGIN_ERROR=$($report.error)"
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot -or
            [IO.Path]::GetFullPath($scratch) -ine (Join-Path $output 'scratch')) { throw 'CLEANUP_OUTSIDE_OUTPUT' }
        Assert-NoReparse $scratch
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'OWNED_PROCESS_RUNNING' } }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        if (Test-Path -LiteralPath $scratch) {
            foreach ($item in @((Get-Item -LiteralPath $scratch)) + @(Get-ChildItem -LiteralPath $scratch -Recurse -Force)) {
                Assert-NoReparse $item.FullName
                if (-not $item.FullName.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
                if ((Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
            Remove-Item -LiteralPath $scratch -Recurse -Force
        }
        $report.cleanup='SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup='BLOCKED'; $report.cleanupError=$_.Exception.Message }
    $report.runnerExit = if ($report.status -eq 'PASS' -and $report.cleanup -eq 'SCRATCH_REMOVED_LOGS_RETAINED') { 0 } else { 1 }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_ORIGIN_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup) exit=$($report.runnerExit)"
}
exit $report.runnerExit
