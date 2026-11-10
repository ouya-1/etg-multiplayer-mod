param(
    [Parameter(Mandatory)][string]$ReviewTool,
    [string]$SourceDirectory,
    [string]$Baseline = 'cb449b38788722acd4f9235df5a685ec33df3992',
    [string]$OutputDirectory,
    [switch]$PrepareOnly
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' }
$repository = Split-Path -Parent $source
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else { Join-Path $tempRoot ('etgm537-clr-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'FRESH_TEMP_DIRECTORY_REQUIRED' }
$cursor = $output
while ($cursor) {
    if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'REPARSE_OUTPUT_ANCESTOR' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
$review = (Resolve-Path -LiteralPath $ReviewTool).Path
$reviewCommand = Get-Command -Name $review
foreach ($parameter in @('SourceDirectory', 'OutputDirectory', 'PlanOnly', 'RetainCandidate')) {
    if (-not $reviewCommand.Parameters.ContainsKey($parameter)) { throw ('PR417_REVIEW_TOOL_REQUIRED_PARAMETER_' + $parameter) }
}
$game = Split-Path -Parent $project
$cecil = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
$harmony = Join-Path $game 'BepInEx\core\0Harmony.dll'
$native = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll'
$report = [ordered]@{ issue = 537; status = 'PREPARING'; source = $source; baseline = $Baseline; reviewTool = $review; cases = @(); nativeExecution = $false; windowUsed = $false; cleanup = 'NOT_ATTEMPTED'; limits = @('Complete selected product audio files, existing fake-engine boundary, source inheritance adjusted to real GameActor.', 'Native IL remains passive data; only PostEvent reference is rebound to the fake boundary. A limited argument-stack interpreter binds the original manager getter and Component.gameObject to test doubles and invokes the selected real product audio entry. No native method emission, Harmony installation, actual ApplyEffect, transport/playback or listening is executed.') }
$buildRoots = @()
$runtime = Join-Path $output 'runtime'
New-Item -ItemType Directory -Path $output | Out-Null
$inputs = Join-Path $output 'inputs'
New-Item -ItemType Directory -Path $inputs | Out-Null
try {
    python -I -B -X utf8 (Join-Path $PSScriptRoot 'prepare_charm_audio_clr.py') --repo $repository --out $inputs --baseline $Baseline
    if ($LASTEXITCODE -ne 0) { throw 'SOURCE_PREPARATION_FAILED' }
    $report.preparedInputs = Get-Content -LiteralPath (Join-Path $inputs 'inputs.json') -Raw | ConvertFrom-Json
    [void][Reflection.Assembly]::LoadFrom($cecil)
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($native)
    try {
        $type = @($module.Types | Where-Object FullName -eq 'GameActorCharmEffect')
        $method = @($type.Methods | Where-Object Name -eq 'OnEffectApplied')
        if ($method.Count -ne 1) { throw 'NATIVE_CHARM_METHOD_NOT_UNIQUE' }
        $instructions = $method[0].Body.Instructions
        $nativePosts = [bool[]]::new($instructions.Count)
        $lines = for ($index = 0; $index -lt $instructions.Count; $index++) {
            $instruction = $instructions[$index]
            $post = $instruction.Operand -is [Mono.Cecil.MethodReference] -and $instruction.Operand.DeclaringType.FullName -eq 'AkSoundEngine' -and $instruction.Operand.Name -eq 'PostEvent'
            $nativePosts[$index] = $post
            $index.ToString() + "`t" + $instruction.Offset.ToString() + "`t" + $instruction.OpCode.Name + "`t" + [string]$instruction.Operand
        }
        [IO.File]::WriteAllLines((Join-Path $output 'native-il.tsv'), [string[]]$lines, [Text.UTF8Encoding]::new($false))
        $report.nativeIl = [ordered]@{ method = 'GameActorCharmEffect.OnEffectApplied'; instructions = $instructions.Count; postSites = @($nativePosts | Where-Object { $_ }).Count; exceptionHandlers = $method[0].Body.ExceptionHandlers.Count; passiveOnly = $true }
    } finally { $module.Dispose() }
    if ($PrepareOnly) {
        $report.status = 'SOURCE_AND_PASSIVE_IL_PREPARED_NOT_EXECUTED'
    } else {
        New-Item -ItemType Directory -Path $runtime | Out-Null
        foreach ($dependency in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll')) {
            Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $harmony) $dependency) -Destination $runtime
        }
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        $processExe = Join-Path $runtime 'CharmAudioClrProcess.exe'
        & $compiler -noconfig -nologo -langversion:5 -r:System.Core.dll "-r:$cecil" "-out:$processExe" (Join-Path $PSScriptRoot 'CharmAudioClrProcess.cs') 2>&1 |
            Set-Content -LiteralPath (Join-Path $output 'process-compile.log') -Encoding utf8
        $report.processCompileExit = $LASTEXITCODE
        if ($LASTEXITCODE -ne 0) { throw 'FRAMEWORK_PROCESS_COMPILE_FAILED' }
        $checkNames = @('actual-il-routes-one-post', 'actual-il-carries-target-actor', 'actual-il-keeps-enemy-site-three', 'branch-label-enters-argument-load', 'other-native-instructions-preserved', 'original-name-emitter-local-once', 'registered-enemy-publishes-one', 'published-record-keeps-source-emitter-site', 'existing-playback-depth-covers-native-call', 'two-real-events-use-existing-sequence', 'unregistered-keeps-native-with-no-host-publication', 'companion-keeps-native-with-no-host-publication', 'wrong-floor-keeps-native-with-no-host-publication', 'offline-keeps-native-with-no-host-publication', 'client-keeps-native-with-no-host-publication', 'native-failure-remains-original', 'ordinary-manager-events-still-not-enemy-captured')
        $runtimeRed = @('registered-enemy-publishes-one', 'published-record-keeps-source-emitter-site', 'two-real-events-use-existing-sequence')
        foreach ($label in @('candidate', 'baseline', 'null-source', 'wrong-site')) {
            foreach ($mode in @('plan', 'compile')) {
                if (@(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' }).Count -gt 0) { $report.status = 'DEFERRED_RUNTIME_OR_COMPILER_BUSY'; throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
                $build = Join-Path $tempRoot ('etgm537-' + $label + '-' + $mode + '-' + [guid]::NewGuid().ToString('N'))
                $buildRoots += $build
                if ($mode -eq 'plan') { & $review -SourceDirectory (Join-Path $inputs $label) -OutputDirectory $build -PlanOnly }
                else { & $review -SourceDirectory (Join-Path $inputs $label) -OutputDirectory $build -RetainCandidate }
                $qualification = Get-Content -LiteralPath (Join-Path $build 'result.json') -Raw | ConvertFrom-Json
                if (-not $qualification.ok) { throw ('BUILD_FAILED_' + $label + '_' + $mode) }
            }
            if (@(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' }).Count -gt 0) { $report.status = 'DEFERRED_RUNTIME_OR_COMPILER_BUSY'; throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
            $transcript = (@(& $processExe (Join-Path $build 'EtgMultiplayerMod.dll') $native 2>&1 | ForEach-Object { "$_" }) -join "`n") + "`n"
            $processExit = $LASTEXITCODE
            [IO.File]::WriteAllText((Join-Path $output ($label + '-run.log')), $transcript)
            if ($processExit -ne 0) { throw ('FRAMEWORK_PROCESS_FAILED_' + $label + ': ' + $transcript) }
            $rows = @([regex]::Matches($transcript, '(?m)^CHECK ([a-z0-9-]+) (PASS|FAIL)\r?$'))
            $names = @($rows | ForEach-Object { $_.Groups[1].Value })
            $failed = @($rows | Where-Object { $_.Groups[2].Value -eq 'FAIL' } | ForEach-Object { $_.Groups[1].Value })
            $expected = switch ($label) {
                'candidate' { @() }
                'baseline' { $checkNames[0..3] + $runtimeRed + 'existing-playback-depth-covers-native-call' }
                'null-source' { @('actual-il-carries-target-actor') + $runtimeRed }
                'wrong-site' { @('actual-il-keeps-enemy-site-three') + $runtimeRed }
            }
            $summary = [regex]::Match($transcript, '(?m)^SUMMARY checks=(\d+) failures=(\d+)\r?$')
            $matchesExpected = $names.Count -eq $checkNames.Count -and ($names -join '|') -ceq ($checkNames -join '|') -and $summary.Success -and [int]$summary.Groups[1].Value -eq $names.Count -and [int]$summary.Groups[2].Value -eq $failed.Count -and (($failed | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|')
            $report.cases += [ordered]@{ label = $label; processExit = $processExit; buildResult = Join-Path $build 'result.json'; checks = $names.Count; failures = $failed; expectedFailures = @($expected); matchesExpected = $matchesExpected; transcript = $transcript }
            Write-Output ('CASE ' + $label + ' checks=' + $names.Count + ' failures=' + $failed.Count + ' expected=' + $matchesExpected)
            if (-not $matchesExpected) { throw ('EXACT_CHECK_SET_MISMATCH_' + $label) }
        }
        $report.status = 'ACTUAL_SOURCE_CLR_EXPECTED_SETS_PASS_NOT_NATIVE'
    }
} catch {
    if ($report.status -eq 'PREPARING') { $report.status = 'FAILED' }
    $report.failure = $_.Exception.ToString()
    [Console]::Error.WriteLine($report.failure)
    throw
} finally {
    $targets = @($inputs) + @($runtime | Where-Object { Test-Path -LiteralPath $_ }) + @($buildRoots | ForEach-Object { Join-Path $_ 'EtgMultiplayerMod.dll' } | Where-Object { Test-Path -LiteralPath $_ })
    $owned = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $cleanupBlocked = $false
    foreach ($target in $targets) {
        $full = [IO.Path]::GetFullPath($target)
        $ancestor = [IO.Path]::GetDirectoryName($full)
        while ($ancestor -and -not $cleanupBlocked) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { $cleanupBlocked = $true }
            $ancestor = [IO.Path]::GetDirectoryName($ancestor)
        }
        if (-not $full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or (Get-Acl -LiteralPath $full).Owner -ne $owned) { $cleanupBlocked = $true }
        foreach ($item in @((Get-Item -LiteralPath $full -Force)) + @(Get-ChildItem -LiteralPath $full -Recurse -Force)) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { $cleanupBlocked = $true }
        }
        foreach ($process in @(Get-Process)) {
            if ($process.Path -and $process.Path.StartsWith($full, [StringComparison]::OrdinalIgnoreCase)) { $cleanupBlocked = $true }
        }
    }
    if ($cleanupBlocked) { $report.cleanup = 'BLOCKED_OWNERSHIP_REPARSE_OR_LIVE_CONSUMER' }
    else {
        foreach ($target in $targets) { Remove-Item -LiteralPath $target -Recurse -Force }
        $report.cleanup = 'PREPARED_SOURCE_AND_RETAINED_DLL_REMOVED_MINIMAL_REPORTS_REMAIN'
    }
    $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
