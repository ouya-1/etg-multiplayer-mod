param(
    [Parameter(Mandatory)][string]$ReviewTool,
    [string]$SourceDirectory,
    [string]$Baseline = 'cb449b38788722acd4f9235df5a685ec33df3992',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path (Split-Path -Parent $PSScriptRoot) 'src' }
$repository = Split-Path -Parent $source
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'FRESH_TEMP_DIRECTORY_REQUIRED' }
$ancestor = $tempRoot
while ($ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_OUTPUT_ANCESTOR' }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$review = (Resolve-Path -LiteralPath $ReviewTool).Path
$reviewCommand = Get-Command -Name $review
foreach ($parameter in @('SourceDirectory', 'OutputDirectory', 'PlanOnly', 'RetainCandidate')) {
    if (-not $reviewCommand.Parameters.ContainsKey($parameter)) { throw ('PR417_REVIEW_TOOL_REQUIRED_PARAMETER_' + $parameter) }
}
$report = [ordered]@{ issue = 545; status = 'PREPARING'; source = $source; baseline = $Baseline; cases = @(); nativeExecution = $false; windowUsed = $false; cleanup = 'NOT_ATTEMPTED'; limits = @('Complete four selected product source files, existing fake-engine boundary, and selected terminal-only checks.', 'Prefix is invoked by reflection to preserve the baseline void signature and the candidate bool signature without rewriting either product method.', 'No actual Harmony installation, Unity/native method body, transport, collision, clip time or audible feedback is executed.') }
$inputs = Join-Path $output 'inputs'
$buildRoots = @()
New-Item -ItemType Directory -Path $output | Out-Null
try {
    python -I -B -X utf8 (Join-Path $PSScriptRoot 'prepare_pressure_plate_terminal.py') --repo $repository --out $inputs --baseline $Baseline
    if ($LASTEXITCODE -ne 0) { throw 'SOURCE_PREPARATION_FAILED' }
    $report.preparedInputs = Get-Content -LiteralPath (Join-Path $inputs 'inputs.json') -Raw | ConvertFrom-Json
    if ($PrepareOnly) { $report.status = 'SOURCE_PREPARED_NOT_EXECUTED' }
    else {
        $checkNames = @('event-replays-door-once', 'remote-terminal-last-sprite', 'remote-terminal-original-collection', 'terminal-does-not-start-clip', 'terminal-does-not-invent-native-contact', 'only-original-door-subscription-consumed', 'terminal-remembers-same-plate', 'remote-late-enter-consumed', 'remote-late-native-boundary-idle', 'remote-late-terminal-does-not-regress', 'remote-late-shared-delegate-idle', 'duplicate-does-not-rewrite-sprite', 'duplicate-does-not-repeat-door', 'local-first-native-clip-not-replaced', 'local-first-no-extra-sprite-write', 'local-first-real-collection-retained', 'failed-replay-does-not-bind-plate', 'failed-replay-does-not-display-terminal', 'failed-replay-keeps-native-enter', 'other-door-mode-keeps-native', 'can-unpress-plate-keeps-native', 'outside-session-keeps-native', 'host-keeps-native', 'unrelated-plate-keeps-native', 'floor-clear-removes-input-consumer', 'held-state-keeps-native', 'room-barrier-keeps-native')
        foreach ($label in @('candidate', 'baseline', 'wrong-frame', 'unconsumed-enter', 'cut-local-clip')) {
            foreach ($mode in @('plan', 'compile')) {
                if (@(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' }).Count -gt 0) { throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
                $build = Join-Path $tempRoot ('etgm545-' + $label + '-' + $mode + '-' + [guid]::NewGuid().ToString('N'))
                $buildRoots += $build
                if ($mode -eq 'plan') { & $review -SourceDirectory (Join-Path $inputs $label) -OutputDirectory $build -PlanOnly }
                else { & $review -SourceDirectory (Join-Path $inputs $label) -OutputDirectory $build -RetainCandidate }
                $qualification = Get-Content -LiteralPath (Join-Path $build 'result.json') -Raw | ConvertFrom-Json
                if (-not $qualification.ok) { throw ('BUILD_FAILED_' + $label + '_' + $mode) }
            }
            if (@(Get-Process | Where-Object { $_.ProcessName -match '^(EtG|EnterTheGungeon|csc|dotnet)$' }).Count -gt 0) { throw 'DEFERRED_RUNTIME_OR_COMPILER_BUSY' }
            $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $build 'EtgMultiplayerMod.dll')))
            $entry = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run', [Reflection.BindingFlags]'Public,Static')
            $writer = [IO.StringWriter]::new()
            $originalOutput = [Console]::Out
            try { [Console]::SetOut($writer); $entry.Invoke($null, $null) | Out-Null }
            finally { [Console]::SetOut($originalOutput) }
            $transcript = $writer.ToString()
            $rows = @([regex]::Matches($transcript, '(?m)^CHECK ([a-z0-9-]+) (PASS|FAIL)\r?$'))
            $names = @($rows | ForEach-Object { $_.Groups[1].Value })
            $failed = @($rows | Where-Object { $_.Groups[2].Value -eq 'FAIL' } | ForEach-Object { $_.Groups[1].Value })
            $expected = switch ($label) {
                'candidate' { @() }
                'baseline' { @('remote-terminal-last-sprite', 'terminal-remembers-same-plate', 'remote-late-enter-consumed', 'remote-late-native-boundary-idle', 'remote-late-terminal-does-not-regress', 'remote-late-shared-delegate-idle', 'duplicate-does-not-rewrite-sprite') }
                'wrong-frame' { @('remote-terminal-last-sprite', 'remote-late-terminal-does-not-regress') }
                'unconsumed-enter' { @('remote-late-enter-consumed', 'remote-late-native-boundary-idle', 'remote-late-terminal-does-not-regress', 'remote-late-shared-delegate-idle') }
                'cut-local-clip' { @('local-first-native-clip-not-replaced', 'local-first-no-extra-sprite-write') }
            }
            $summary = [regex]::Match($transcript, '(?m)^SUMMARY checks=(\d+) failures=(\d+)\r?$')
            $matchesExpected = ($names -join '|') -ceq ($checkNames -join '|') -and $summary.Success -and [int]$summary.Groups[1].Value -eq $names.Count -and [int]$summary.Groups[2].Value -eq $failed.Count -and (($failed | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|')
            $report.cases += [ordered]@{ label = $label; checks = $names.Count; failures = $failed; expectedFailures = @($expected); matchesExpected = $matchesExpected; buildResult = Join-Path $build 'result.json'; transcript = $transcript }
            Write-Output ('CASE ' + $label + ' checks=' + $names.Count + ' failures=' + $failed.Count + ' expected=' + $matchesExpected)
            if (-not $matchesExpected) { throw ('EXACT_CHECK_SET_MISMATCH_' + $label) }
        }
        $report.status = 'ACTUAL_SOURCE_CLR_EXPECTED_SETS_PASS_NOT_NATIVE'
    }
} catch {
    $report.status = 'FAILED_OR_DEFERRED'
    $report.failure = $_.Exception.Message
    throw
} finally {
    $targets = @($inputs) + @($buildRoots | ForEach-Object { Join-Path $_ 'EtgMultiplayerMod.dll' } | Where-Object { Test-Path -LiteralPath $_ })
    $owner = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    $blocked = $false
    foreach ($target in $targets | Where-Object { Test-Path -LiteralPath $_ }) {
        $full = [IO.Path]::GetFullPath($target)
        if (-not $full.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or (Get-Acl -LiteralPath $full).Owner -ne $owner) { $blocked = $true }
        $ancestor = $full
        while ($ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { $blocked = $true }
            $ancestor = [IO.Path]::GetDirectoryName($ancestor)
        }
        foreach ($item in @(Get-ChildItem -LiteralPath $full -Recurse -Force)) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { $blocked = $true }
        }
        foreach ($process in @(Get-Process)) {
            if ($process.Path -and $process.Path.StartsWith($full, [StringComparison]::OrdinalIgnoreCase)) { $blocked = $true }
        }
    }
    if ($blocked) { $report.cleanup = 'BLOCKED_OWNERSHIP_REPARSE_OR_LIVE_CONSUMER' }
    else {
        foreach ($target in $targets | Where-Object { Test-Path -LiteralPath $_ }) { Remove-Item -LiteralPath $target -Recurse -Force }
        $report.cleanup = 'PREPARED_SOURCE_AND_RETAINED_DLL_REMOVED_MINIMAL_REPORTS_REMAIN'
    }
    $report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
