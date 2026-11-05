param(
    [string]$SourceDirectory,
    [Parameter(Mandatory)][string]$ReviewTool,
    [string]$BeforeRevision = 'cb449b38788722acd4f9235df5a685ec33df3992',
    [string]$OutputDirectory,
    [switch]$PrepareOnly
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = Split-Path -Parent $PSScriptRoot
$source = if ($SourceDirectory) { [IO.Path]::GetFullPath($SourceDirectory) } else { Join-Path $project 'src' }
$repository = Split-Path -Parent $source
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else { Join-Path $tempRoot ('etgm520-clr-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'FRESH_TEMP_DIRECTORY_REQUIRED' }
$cursor = $output
while ($cursor) {
    if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'REPARSE_OUTPUT_ANCESTOR' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
$review = (Resolve-Path -LiteralPath $ReviewTool).Path
if ([IO.Path]::GetFileName($review) -ne 'build_review_candidate.ps1') { throw 'PRIVATE_REVIEW_TOOL_REQUIRED' }
$reviewCommand = Get-Command -Name $review
foreach ($parameter in @('SourceDirectory', 'OutputDirectory', 'PlanOnly', 'RetainCandidate')) {
    if (-not $reviewCommand.Parameters.ContainsKey($parameter)) { throw ('PR417_REVIEW_TOOL_REQUIRED_PARAMETER_' + $parameter) }
}
$game = Split-Path -Parent $project
$harmony = Join-Path $game 'BepInEx\core\0Harmony.dll'
$cecil = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
$native = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll'
$report = [ordered]@{ issue = 520; status = 'PREPARING'; source = $source; baseline = $BeforeRevision; reviewTool = $review; nativeUnityExecution = $false; cases = @(); cleanup = 'NOT_ATTEMPTED'; limits = @('Actual selected C# members/table; PlayerStats getter, GameManager, Peer/PeerHandle and session context are test doubles.', 'Module IL is passive data only. Getter references are rebound to the stub; other operands retain their Cecil types. No native body emission, game method execution or Harmony patch installation is tested.') }
$buildRoots = @()
New-Item -ItemType Directory -Path $output | Out-Null
$inputRoot = Join-Path $output 'inputs'
New-Item -ItemType Directory -Path $inputRoot | Out-Null
$stage = 'prepare'
try {
    $template = Join-Path $PSScriptRoot 'RoomRewardCoolnessClrHarness.cs.txt'
    python -I -B -X utf8 (Join-Path $PSScriptRoot 'prepare_room_reward_coolness_clr.py') --repo $repository --template $template --out $inputRoot --before-revision $BeforeRevision
    if ($LASTEXITCODE -ne 0) { throw 'SOURCE_PREPARATION_FAILED' }
    $report.preparedInputs = Get-Content -LiteralPath (Join-Path $inputRoot 'inputs.json') -Raw | ConvertFrom-Json
    $stage = 'passive-il'
    [void][Reflection.Assembly]::LoadFrom($cecil)
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($native)
    try {
        $type = @($module.Types | Where-Object FullName -eq 'Dungeonator.RoomHandler')
        $method = @($type.Methods | Where-Object Name -eq 'HandleRoomClearReward')
        if ($method.Count -ne 1) { throw 'NATIVE_REWARD_METHOD_NOT_UNIQUE' }
        $statsType = @($module.Types | Where-Object Name -eq 'PlayerStats')
        if ($statsType.Count -ne 1) { throw 'NATIVE_STATS_TYPE_NOT_UNIQUE' }
        $instructions = $method[0].Body.Instructions
        $nativeOpcodes = [string[]]::new($instructions.Count)
        $nativeOperands = [object[]]::new($instructions.Count)
        $nativeGetters = [bool[]]::new($instructions.Count)
        $lines = for ($index = 0; $index -lt $instructions.Count; $index++) {
            $instruction = $instructions[$index]
            $getter = $instruction.Operand -is [Mono.Cecil.MethodReference] -and $instruction.Operand.DeclaringType.FullName -eq $statsType[0].FullName -and $instruction.Operand.Name -eq 'GetStatValue'
            $nativeOpcodes[$index] = $instruction.OpCode.Name
            $nativeOperands[$index] = $instruction.Operand
            $nativeGetters[$index] = $getter
            $tag = if ($getter) { 'GETSTAT' } else { 'OTHER' }
            $operandType = if ($null -eq $instruction.Operand) { 'null' } else { $instruction.Operand.GetType().FullName }
            $index.ToString() + "`t" + $instruction.Offset.ToString() + "`t" + $instruction.OpCode.Name + "`t" + $tag + "`t" + $operandType + "`t" + [string]$instruction.Operand
        }
        [IO.File]::WriteAllLines((Join-Path $output 'native-il.tsv'), [string[]]$lines, [Text.UTF8Encoding]::new($false))
        $report.nativeIl = [ordered]@{ module = $native; method = 'Dungeonator.RoomHandler.HandleRoomClearReward'; getterType = $statsType[0].FullName; instructions = $instructions.Count; getterSites = @($nativeGetters | Where-Object { $_ }).Count; passiveOnly = $true }
    } finally { $module.Dispose() }
    if ($PrepareOnly) {
        $report.status = 'SOURCE_AND_PASSIVE_IL_PREPARED_NOT_EXECUTED'
    } else {
        $stage = 'clr'
        [void][Reflection.Assembly]::LoadFrom($harmony)
        $redNames = @('client-rows-use-primary-live-value', 'connected-rows-only', 'released-seat-without-report', 'new-owner-report-replaces-old-value', 'actual-il-targets-coolness-only')
        $removeNames = @('release-removes-row', 'release-increments-revision-once', 'released-seat-without-report')
        $checkNames = @('live-primary-not-row-zero', 'secondary-keeps-own-value', 'client-rows-use-primary-live-value', 'connected-rows-only', 'released-seat-without-report', 'new-owner-report-replaces-old-value', 'client-context-keeps-live-value', 'inactive-session-keeps-live-value', 'non-host-context-keeps-live-value', 'build-0x94-read-accept-lands', 'duplicate-report-keeps-revision', 'assigned-slot-wins-over-declared', 'short-packet-rejected-without-table-mutation', 'release-removes-row', 'release-increments-revision-once', 'second-release-is-noop', 'actual-il-targets-coolness-only')
        foreach ($label in @('candidate', 'baseline', 'no-client-sum', 'no-seat-remove')) {
        $busy = @(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' })
        if ($busy.Count -gt 0) { $report.status = 'DEFERRED_RUNTIME_OR_COMPILER_BUSY'; throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
        $build = Join-Path $tempRoot ('etgm520-clr-build-' + $label + '-' + [guid]::NewGuid().ToString('N'))
        $buildRoots += $build
        & $review -SourceDirectory (Join-Path $inputRoot $label) -OutputDirectory $build -PlanOnly
        $busy = @(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' })
        if ($busy.Count -gt 0) { $report.status = 'DEFERRED_RUNTIME_OR_COMPILER_BUSY'; throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
        $compiled = Join-Path $tempRoot ('etgm520-clr-build-' + $label + '-' + [guid]::NewGuid().ToString('N'))
        $buildRoots += $compiled
        & $review -SourceDirectory (Join-Path $inputRoot $label) -OutputDirectory $compiled -RetainCandidate
        $qualification = Get-Content -Raw -LiteralPath (Join-Path $compiled 'result.json') | ConvertFrom-Json
        if (-not $qualification.ok) { throw "COMPILE_FAILED_$label" }
        $busy = @(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' })
        if ($busy.Count -gt 0) { $report.status = 'DEFERRED_RUNTIME_OR_COMPILER_BUSY'; throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
        $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $compiled 'EtgMultiplayerMod.dll')))
        $entry = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run', [Reflection.BindingFlags]'Public,Static')
        $old = [Console]::Out
        $writer = [IO.StringWriter]::new()
        $arguments = [object[]]::new(3)
        $arguments[0] = $nativeOpcodes
        $arguments[1] = $nativeOperands
        $arguments[2] = $nativeGetters
        try {
            [Console]::SetOut($writer)
            $exit = $entry.Invoke($null, $arguments)
        } finally { [Console]::SetOut($old) }
        $text = $writer.ToString()
        $writer.Dispose()
        Write-Host $text
        $failed = @([regex]::Matches($text, '(?m)^CHECK ([^\r\n]+) FAIL$') | ForEach-Object { $_.Groups[1].Value })
        if (-not [regex]::IsMatch($text, '(?m)^SUMMARY checks=\d+ failures=\d+$')) { throw "MISSING_CASE_OUTPUT_$label" }
        $expected = switch ($label) { 'candidate' { @() }; 'baseline' { $redNames + @('release-removes-row', 'release-increments-revision-once') }; 'no-client-sum' { $redNames | Where-Object { $_ -ne 'actual-il-targets-coolness-only' } }; 'no-seat-remove' { $removeNames } }
        $checks = @([regex]::Matches($text, '(?m)^CHECK ([^\r\n]+) (PASS|FAIL)$'))
        $summary = [regex]::Match($text, '(?m)^SUMMARY checks=(\d+) failures=(\d+)$')
        $failedNames = ($failed | Sort-Object) -join "`n"
        $expectedNames = ($expected | Sort-Object) -join "`n"
        $allNames = ($checks | ForEach-Object { $_.Groups[1].Value } | Sort-Object) -join "`n"
        $expectedAllNames = ($checkNames | Sort-Object) -join "`n"
        $expectedExit = if ($label -eq 'candidate') { 0 } else { 1 }
        $accepted = $failedNames -eq $expectedNames -and $allNames -eq $expectedAllNames -and $exit -eq $expectedExit -and $checks.Count -eq [int]$summary.Groups[1].Value -and $failed.Count -eq [int]$summary.Groups[2].Value
        $report.cases += [ordered]@{ label = $label; exit = $exit; failed = $failed; expectedFailures = $expected; accepted = $accepted; build = $compiled; plan = $build; qualification = $qualification; output = $text }
        if (-not $accepted) { throw "UNEXPECTED_CASE_RESULT_$label" }
        }
        $report.status = 'SOURCE_BOUND_CLR_PASS_NOT_NATIVE'
    }
} catch {
    if ($report.status -ne 'DEFERRED_RUNTIME_OR_COMPILER_BUSY') { $report.status = 'FAILED' }
    $report.error = $_.Exception.Message
    $report.stage = $stage
} finally {
    $report.buildRoots = $buildRoots
    $evidencePaths = @((Join-Path $output 'native-il.tsv')) + @($buildRoots | ForEach-Object { Join-Path $_ 'result.json' })
    $report.retainedEvidence = @((Join-Path $output 'result.json')) + @($evidencePaths | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    if ($report.status -in @('SOURCE_BOUND_CLR_PASS_NOT_NATIVE', 'SOURCE_AND_PASSIVE_IL_PREPARED_NOT_EXECUTED')) {
        $cleanupTargets = @($inputRoot)
        foreach ($buildRoot in $buildRoots) {
            $candidate = Join-Path $buildRoot 'EtgMultiplayerMod.dll'
            if (Test-Path -LiteralPath $candidate) { $cleanupTargets += $candidate }
        }
        try {
            foreach ($target in $cleanupTargets) {
                $full = [IO.Path]::GetFullPath($target)
                if (-not $full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'CLEANUP_TARGET_OUTSIDE_TEMP' }
                $cursor = $full
                while ($cursor) {
                    if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'CLEANUP_REPARSE_ANCESTOR' }
                    $cursor = [IO.Path]::GetDirectoryName($cursor)
                }
                if (Test-Path -LiteralPath $full -PathType Container) {
                    foreach ($item in Get-ChildItem -LiteralPath $full -Recurse -Force) {
                        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'CLEANUP_REPARSE_CHILD' }
                    }
                }
            }
            $busy = @(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' })
            if ($busy.Count -gt 0) { throw 'CLEANUP_RUNTIME_OR_COMPILER_BUSY' }
            Remove-Item -LiteralPath $inputRoot -Recurse -Force
            foreach ($buildRoot in $buildRoots) {
                $candidate = Join-Path $buildRoot 'EtgMultiplayerMod.dll'
                if (Test-Path -LiteralPath $candidate) { Remove-Item -LiteralPath $candidate -Force }
            }
            $report.cleanup = 'PRIVATE_GENERATED_SOURCES_AND_CLR_LIBRARIES_REMOVED'
        } catch {
            $report.cleanup = 'BLOCKED'
            $report.cleanupError = $_.Exception.Message
        }
    }
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($report | ConvertTo-Json -Depth 12), [Text.UTF8Encoding]::new($false))
}
Write-Host ("#520 " + $report.status + ' result=' + (Join-Path $output 'result.json'))
if ($report.status -notin @('SOURCE_BOUND_CLR_PASS_NOT_NATIVE', 'SOURCE_AND_PASSIVE_IL_PREPARED_NOT_EXECUTED')) { throw $report.status }
