#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$NativeSource,
    [Parameter(Mandatory)][string]$CoreDirectory,
    [ValidateSet('None', 'NoHook')][string]$Mutation = 'None',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be an absolute path.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct child of TEMP, outside worktrees and local.'
}
if ($ExpectRegression -and $Mutation -eq 'None') { throw 'Expected regression requires NoHook.' }
$NativeSource = [IO.Path]::GetFullPath($NativeSource)
$CoreDirectory = [IO.Path]::GetFullPath($CoreDirectory)

function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}

Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$ownedPaths = [Collections.Generic.List[string]]::new()
$cases = @('il-query-stack-and-preservation', 'client-normal-resource-turns', 'assign-projectile-room-floor',
    'selector-retains-native-filter-inputs', 'selector-scratch-reuse-no-room-mutation',
    'fallback-native-query-identity', 'fallback-native-algorithm', 'native-target-filters-and-radius',
    'native-helix-motion-module', 'empty-replica-list-preserves-input')
$expectedAssertions = [ordered]@{
    'client-normal-resource-turns' = 'local replica did not produce the native turn'
    'assign-projectile-room-floor' = 'assigned projectile did not use its room and current-floor replica'
    'native-helix-motion-module' = 'native homing did not dispatch Helix and motion-module adjustments'
}
$result = [ordered]@{
    issue = 1030
    status = 'INCOMPLETE'
    sourceHead = $null
    sourceMode = 'CURRENT_WORKTREE_FILES'
    mutation = $Mutation
    expectedRegression = [bool]$ExpectRegression
    nativeSource = $NativeSource
    coreDirectory = $CoreDirectory
    nativeUnityExecution = $false
    window = 'NOT_USED'
    boundary = 'Real Harmony installs the actual product transpiler on the complete local native HomingModifier source recompiled in TEMP. Actual product selector; Unity object truth, replica marker predicate, room lookup, vector math and Helix/motion-module side effects are CLR stubs. This does not execute the installed game assembly or prove native Unity trajectory, Harmony installation in-game, pixels or transport.'
    algorithmSource = 'EXTERNAL_NATIVE_SOURCE_TEMP_ONLY_NOT_COPIED_INTO_REPOSITORY'
    compileExit = $null
    testExit = $null
    checks = 0
    failures = @()
    errors = @()
    failureAssertions = [ordered]@{}
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve product source HEAD.' }
    $mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
    if ([regex]::Matches($mod, [regex]::Escape('InstallPlayerProjectileTargetHooks(h);')).Count -ne 1) {
        throw 'Expected one product hook installation call in Mod.'
    }
    $result.installCall = 'ONE_CALL_IN_MOD_SOURCE; CLR_INSTALLER_EXECUTED_BY_CANDIDATE'
    $copies = [ordered]@{
        'PlayerProjectileTargetsProduct.cs' = Join-Path $project 'src/EtgMultiplayerPlayerProjectileTargets.cs'
        'PlayerProjectileTargetsTests.cs' = Join-Path $PSScriptRoot 'PlayerProjectileTargetsTests.cs'
        'HomingModifier.cs' = $NativeSource
    }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $copies[$name] = Join-Path $CoreDirectory $name
    }
    foreach ($entry in $copies.GetEnumerator()) {
        $destination = Join-Path $Out $entry.Key
        $ownedPaths.Add($destination)
        Copy-Item -LiteralPath $entry.Value -Destination $destination
    }
    $exe = Join-Path $Out 'PlayerProjectileTargetsTests.exe'
    $ownedPaths.Add($exe)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize+',
        "/out:$exe", '/main:PlayerProjectileTargetsTests', "/reference:$(Join-Path $Out '0Harmony.dll')",
        "/reference:$(Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/System.Core.dll')",
        (Join-Path $Out 'PlayerProjectileTargetsProduct.cs'), (Join-Path $Out 'PlayerProjectileTargetsTests.cs'),
        (Join-Path $Out 'HomingModifier.cs'))
    & $compiler @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compileExit = $LASTEXITCODE
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; this is not a product negative control.' }
    $mode = if ($Mutation -eq 'NoHook') { 'no-hook' } else { 'candidate' }
    $testOutput = @(& $exe $mode 2>&1 | ForEach-Object { $_.ToString() })
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $summaries = @($testOutput | Where-Object { $_ -match '^PLAYER_PROJECTILE_TARGETS ' })
    if ($summaries.Count -ne 1) { throw 'Expected one complete fixture summary.' }
    $summary = [regex]::Match($summaries[0], '^PLAYER_PROJECTILE_TARGETS checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$')
    if (-not $summary.Success) { throw 'Malformed fixture summary.' }
    $result.checks = [int]$summary.Groups[1].Value
    $outcomes = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    foreach ($line in $outcomes) {
        $outcome = [regex]::Match($line, '^(?:PASS ([a-z0-9-]+)|FAIL ([a-z0-9-]+) \| (.+)|ERROR ([a-z0-9-]+) \| .+)$')
        if (-not $outcome.Success) { throw 'Malformed fixture case outcome.' }
        if ($outcome.Groups[2].Success) {
            $result.failureAssertions[$outcome.Groups[2].Value] = $outcome.Groups[3].Value
        }
    }
    if ($result.checks -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
        [int]$summary.Groups[2].Value -ne $result.failures.Count -or
        [int]$summary.Groups[3].Value -ne $result.errors.Count) {
        throw 'Fixture did not complete each required case exactly once.'
    }
    if ($result.errors.Count -ne 0) { throw 'Fixture/runtime exceptions are not product negative controls.' }
    if ($ExpectRegression) {
        $result.expectedAssertions = $expectedAssertions
        if ($result.testExit -ne 1 -or $result.failures.Count -ne $expectedAssertions.Count -or
            @(Compare-Object ($expectedAssertions.Keys | Sort-Object) ($result.failures | Sort-Object)).Count -ne 0) {
            throw 'NoHook did not produce exactly the targeted behavioral failures with passing controls.'
        }
        foreach ($name in $expectedAssertions.Keys) {
            if ($result.failureAssertions[$name] -cne $expectedAssertions[$name]) {
                throw "Unexpected negative-control assertion: $name"
            }
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Player projectile target fixture failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    }
}
catch {
    $failed = $true
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
}
finally {
    $result.cleanup = 'NOT_ATTEMPTED'
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) {
            throw 'Cleanup output escaped the owned TEMP child.'
        }
        Assert-PlainAncestors $Out
        $outputItem = Get-Item -LiteralPath $Out -Force
        if (-not $outputItem.PSIsContainer -or
            (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
            throw 'Output directory ownership changed.'
        }
        $canWriteResult = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidateProcess = $_
            $usesOutput = $candidateProcess.ExecutablePath -and
                $candidateProcess.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidateProcess.CommandLine) {
                foreach ($ownedPath in $ownedPaths) {
                    if ($candidateProcess.CommandLine.IndexOf($ownedPath, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'A live process still consumes the output.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $ownedPaths) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup escaped owned output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Generated file is a directory or reparse point.'
            }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
                throw 'Generated file ownership changed.'
            }
            $removable.Add($absolute)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_COPIES_EXECUTABLE_AND_DEPENDENCY_COPIES; RETAINED_COMPILE_LOG_TEST_LOG_RESULT'
    }
    catch {
        $failed = $true
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
    }
    if ($canWriteResult) {
        try {
            $resultPath = Join-Path $Out 'result.json'
            if (Test-Path -LiteralPath $resultPath) { throw 'Result path unexpectedly exists.' }
            $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM
        }
        catch {
            $failed = $true
            $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message
        }
    } else {
        $result.evidenceWrite = 'BLOCKED: output path or ownership could not be verified.'
    }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'Player projectile target run or cleanup failed; inspect emitted result and retained logs.' }
