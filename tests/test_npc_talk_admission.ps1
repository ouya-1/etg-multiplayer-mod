param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$OutputDirectory,
    [switch]$NoMutations
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke pwsh -NoProfile.' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll','Mono.Cecil.dll','HarmonyXInterop.dll')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-npc-talk-admission-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-npc-talk-admission-', [StringComparison]::Ordinal)) {
    throw 'OUTPUT_MUST_BE_EXCLUSIVE_TEMP_CHILD'
}
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($cursor = [IO.Path]::GetFullPath($Path); $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "REPARSE_PATH: $cursor" }
    }
}
Assert-NoReparse $output
$scratch = Join-Path $output 'scratch'
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status='NOT_RUN'; sourceDirectory=$sourceRoot; gameDirectory=$game; decompiledRoot=$decompiled; outputDirectory=$output
    cases=[Collections.Generic.List[object]]::new(); mutations=[Collections.Generic.List[object]]::new()
    childProcesses=[Collections.Generic.List[object]]::new(); cleanup='NOT_RUN'; runnerExit=1; error=$null
    realHarmony=$true; nativeUnityExecution=$false; nativeFsm=$false; sharedAdmissionDependencyStub=$true
    boundaries=@('Full selected TalkAdmission product source, extracted native TalkDoerLite.Interact and TalkingPlayer execute with real Harmony.'
        'Shared CanUseLocalNpc, Unity, encounter callbacks and FSM dispatch are fixture boundaries; no payment or native game executes.')
}
function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$Name) {
    $launch = @{ FilePath=$Executable; WorkingDirectory=$scratch; WindowStyle='Hidden'; PassThru=$true
        RedirectStandardOutput=(Join-Path $output "$Name.log"); RedirectStandardError=(Join-Path $output "$Name.err.log") }
    if ($Arguments.Count) { $launch.ArgumentList=$Arguments }
    $process=Start-Process @launch
    $processes.Add($process)
    $exited=$process.WaitForExit(60000)
    if (-not $exited) { $process.Kill(); $process.WaitForExit() }
    $report.childProcesses.Add([pscustomobject]@{name=$Name;pid=$process.Id;exitCode=$process.ExitCode;exited=$process.HasExited;timeout=-not $exited})
    if (-not $exited) { throw "CHILD_TIMEOUT: $Name" }
    return $process.ExitCode
}
function Extract([string]$Signature) {
    $start=$nativeText.IndexOf($Signature,[StringComparison]::Ordinal)
    if ($start -lt 0 -or $nativeText.IndexOf($Signature,$start+1,[StringComparison]::Ordinal) -ge 0) { throw "NATIVE_NOT_UNIQUE: $Signature" }
    $brace=$nativeText.IndexOf('{',$start); $depth=1
    for ($finish=$brace+1; $finish -lt $nativeText.Length -and $depth -gt 0; $finish++) {
        if ($nativeText[$finish] -eq '{') { $depth++ }; if ($nativeText[$finish] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "NATIVE_UNBALANCED: $Signature" }
    return $nativeText.Substring($start,$finish-$start)
}
function Run-Case([string]$Name, [string]$Text) {
    $sourcePath=Join-Path $scratch 'product.cs'
    [IO.File]::WriteAllText($sourcePath,$Text,[Text.UTF8Encoding]::new($false))
    $exe=Join-Path $scratch 'talk.exe'
    $case=[pscustomobject]@{name=$Name;compileExit=$null;testExit=$null;compilerErrors=$null;compilerWarnings=$null;checks=$null;failures=$null}
    $report.cases.Add($case)
    $arguments=@('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/optimize-',
        '/r:System.dll','/r:System.Core.dll',('/r:"{0}"' -f (Join-Path $scratch '0Harmony.dll')),('/out:"{0}"' -f $exe),
        ('"{0}"' -f $sourcePath),('"{0}"' -f (Join-Path $scratch 'NpcTalkAdmissionTests.cs')),('"{0}"' -f (Join-Path $scratch 'native.cs')))
    $case.compileExit=Invoke-Child $compiler $arguments "$Name-compile"
    $compileLog=[IO.File]::ReadAllText((Join-Path $output "$Name-compile.log"))+[IO.File]::ReadAllText((Join-Path $output "$Name-compile.err.log"))
    $case.compilerErrors=[regex]::Matches($compileLog,'error CS\d+:').Count
    $case.compilerWarnings=[regex]::Matches($compileLog,'warning CS\d+:').Count
    if ($case.compileExit -ne 0) { throw "FIXTURE_COMPILE_FAILED: $Name (not behavioral red)" }
    $case.testExit=Invoke-Child $exe @() "$Name-run"
    $log=[IO.File]::ReadAllText((Join-Path $output "$Name-run.log"))
    $summary=[regex]::Match($log,'(?m)^NPC-TALK checks=(\d+) failures=(\d+)\r?$')
    if (-not $summary.Success) { throw "SUMMARY_MISSING: $Name" }
    $case.checks=[int]$summary.Groups[1].Value; $case.failures=[int]$summary.Groups[2].Value
    if ($case.testExit -notin @(0,1) -or (($case.testExit -eq 0) -ne ($case.failures -eq 0))) { throw "FIXTURE_ERROR: $Name" }
    Write-Host "NPC_TALK_CASE=$Name compile=$($case.compileExit) test=$($case.testExit) checks=$($case.checks) failures=$($case.failures)"
    return $case
}
$mutations=@(
    @{name='no-local-revalidation'; before='entry.plugin.CanUseLocalNpc(entry.player)'; after='true'},
    @{name='no-reentry'; before='if (npcTalkAdmission != null) return false;'; after='if (false) return false;'},
    @{name='no-epoch'; before='entry.epoch == entry.plugin.sessionEpoch'; after='true'},
    @{name='no-dungeon'; before='ReferenceEquals(entry.dungeon, GameManager.Instance.Dungeon)'; after='true'},
    @{name='no-cleanup'; before='entry.npc.TalkingPlayer = null;'; after='GC.KeepAlive(entry);'},
    @{name='clear-after-dispatch'; before='!entry.dispatched && entry.associated'; after='entry.associated'},
    @{name='clear-existing-association'; before='!entry.wasAssociated'; after='true'},
    @{name='ignore-reassociation'; before='if (entry == null || entry.setting) return;'; after='return;'},
    @{name='ignore-external-event'; before='entry.dispatched = true;'; after='GC.KeepAlive(entry);'; first=$true},
    @{name='ignore-ready'; before='!plugin.npcTalkAdmissionReady'; after='false'},
    @{name='ignore-talking-flag'; before='|| !entry.player.IsTalking'; after=''}
)
Write-Output "NPC_TALK_OUTPUT=$output"
$null=New-Item -ItemType Directory -Path $output
$owner=(Get-Acl -LiteralPath $output).Owner
try {
    $null=New-Item -ItemType Directory -Path $scratch
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "COMPILER_MISSING: $compiler" }
    $source=[IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerNpcTalkAdmission.cs'))
    $nativeText=[IO.File]::ReadAllText((Join-Path $decompiled 'TalkDoerLite.cs'))
    $attribute='[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
    $property=(Extract 'public PlayerController TalkingPlayer') -replace '\b(get|set)(\s*\{)', "$attribute `$1`$2"
    $native='using System; public partial class TalkDoerLite {'+$attribute+(Extract 'public void Interact(PlayerController interactor)')+$property+'}'
    [IO.File]::WriteAllText((Join-Path $scratch 'native.cs'),$native,[Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcTalkAdmissionTests.cs') -Destination $scratch
    foreach ($dependency in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $scratch }
    $baseline=Run-Case 'baseline' $source
    if ($baseline.testExit -ne 0 -or $baseline.checks -eq 0) { $report.status='FAIL'; throw 'BASELINE_BEHAVIOR_FAILED' }
    if (-not $NoMutations) {
        foreach ($mutation in $mutations) {
            $index=$source.IndexOf($mutation.before,[StringComparison]::Ordinal)
            if ($index -lt 0 -or (-not $mutation.first -and $source.IndexOf($mutation.before,$index+1,[StringComparison]::Ordinal) -ge 0)) {
                throw "MUTATION_NOT_UNIQUE: $($mutation.name)"
            }
            $result=Run-Case $mutation.name ($source.Remove($index,$mutation.before.Length).Insert($index,$mutation.after))
            $rejected=$result.testExit -eq 1 -and $result.failures -gt 0
            $report.mutations.Add([pscustomobject]@{name=$mutation.name;rejected=$rejected})
            if (-not $rejected) { $report.status='FAIL'; throw "MUTANT_NOT_BEHAVIORALLY_REJECTED: $($mutation.name)" }
        }
    }
    $report.status='PASS'
} catch {
    if ($report.status -ne 'FAIL') { $report.status='ERROR' }
    $report.error=$_.Exception.Message
    Write-Output "NPC_TALK_ERROR=$($report.error)"
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot -or
            [IO.Path]::GetFullPath($scratch) -ine (Join-Path $output 'scratch')) { throw 'CLEANUP_OUTSIDE_OUTPUT' }
        Assert-NoReparse $scratch
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'OWNED_PROCESS_RUNNING' } }
        $consumers=@(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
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
    $report.runnerExit=if ($report.status -eq 'PASS' -and $report.cleanup -eq 'SCRATCH_REMOVED_LOGS_RETAINED') { 0 } else { 1 }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_TALK_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup) exit=$($report.runnerExit)"
}
exit $report.runnerExit
