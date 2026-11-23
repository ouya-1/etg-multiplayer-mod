#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$NativeDirectory,
    [Parameter(Mandatory)][string]$CoreDirectory,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$ParserDirectory = $PSHOME,
    [switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct child of TEMP, outside worktrees and local.'
}
$NativeDirectory = (Resolve-Path -LiteralPath $NativeDirectory).Path
$CoreDirectory = (Resolve-Path -LiteralPath $CoreDirectory).Path
$baseline = '1096cf83793d6df10c166e3690106857c580abe6'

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
$owned = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @('melee-il-query-stack', 'melee-local-unregistered-replica', 'melee-room-floor-replica-membership',
    'melee-null-native-list', 'melee-distance-and-hitbox', 'melee-signed-angle', 'melee-occlusion-and-raycast',
    'melee-already-hit-and-sticky', 'melee-native-target-filters', 'melee-no-extra-target-filters',
    'melee-multiple-bodies-once', 'melee-damage-force-impact', 'melee-default-damage-force',
    'melee-nested-projectile-query', 'melee-host-native-room', 'melee-foreign-owner-native-room',
    'melee-inactive-native-room', 'melee-ai-owner-native-room', 'melee-null-owner-room-empty')
$expectedAssertions = [ordered]@{
    'melee-il-query-stack' = 'Melee installer did not patch DealDamageToEnemiesInArc'
    'melee-local-unregistered-replica' = 'Local sword did not replace native targets with unregistered replicas'
    'melee-room-floor-replica-membership' = 'Melee did not select only current-floor room replicas'
    'melee-null-native-list' = 'Melee did not query replicas when native activeEnemies was null'
}
$result = [ordered]@{
    issue = 1322
    control = $Control
    baseline = $baseline
    sourceHead = $null
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    outputDirectory = $Out
    nativeDirectory = $NativeDirectory
    coreDirectory = $CoreDirectory
    compileOnly = [bool]$CompileOnly
    status = 'INCOMPLETE'
    compileSuccess = $false
    testExit = $null
    checks = 0
    failures = @()
    errors = @()
    failureAssertions = [ordered]@{}
    nativeUnityExecution = $false
    window = 'NOT_USED'
    boundary = 'Actual product installer/transpiler/selectors and real Harmony. Verbatim external Gun DealDamageToEnemiesInArc and DealSwordDamageToEnemy, native RoomHandler GetActiveEnemies with field/enum, native closest-point and atan helpers. Unity truth, dungeon cells, replica marker, raycast outcomes, damage/knockback/impact/sticky sinks and module inputs are CLR models. Five projectile hook targets are empty installation dependencies. No game assembly execution, full slash, Unity physics, damage transport, pixels or full plugin build.'
}

function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $owned.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}

function Read-Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $lines = & git -C $project show "${baseline}:src/$Name"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read true baseline product $Name" }
    return $lines -join "`n"
}

function Native-Members([string]$RelativePath, [string]$ClassName, [string[]]$Names) {
    $path = Join-Path $NativeDirectory $RelativePath
    $text = [IO.File]::ReadAllText($path)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "Expected one external $ClassName class" }
    foreach ($name in $Names) {
        $members = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
            } elseif ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
                $_.Identifier.ValueText -ceq $name -and
                    ($name -ne 'GetActiveEnemies' -or $_.ParameterList.Parameters.Count -eq 1) -and
                    ($name -ne 'Atan2Degrees' -or ($_.ParameterList.Parameters.Count -eq 1 -and
                        $_.ParameterList.Parameters[0].Type.ToString() -ceq 'Vector2'))
            } elseif ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax]) {
                $_.Identifier.ValueText -ceq $name
            }
        })
        if ($members.Count -ne 1) { throw "Expected one external $ClassName.$name member" }
        $spans.Add([ordered]@{ file=$path; member="$ClassName.$name";
            line=$members[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            endLine=$members[0].GetLocation().GetLineSpan().EndLinePosition.Line + 1 })
        $text.Substring($members[0].Span.Start, $members[0].Span.Length)
    }
}

$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve source HEAD.' }
    $mod = Read-Product 'EtgMultiplayerMod.cs'
    if ([regex]::Matches($mod, [regex]::Escape('InstallPlayerProjectileTargetHooks(h);')).Count -ne 1) {
        throw 'Expected one product installer call in Mod.'
    }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $sources = @(Generated 'Product.cs' (Read-Product 'EtgMultiplayerPlayerProjectileTargets.cs'))
    if ($Control -eq 'Current') {
        $sources += Generated 'CompanionTargetsProduct.cs' (Read-Product 'EtgMultiplayerCompanionTargets.cs')
        $result.boundary += ' Companion target product is compiled for the shared installer; TargetPlayerBehavior.Update is an empty installation dependency, not companion behavior coverage.'
    }
    foreach ($name in @('MeleeTargetsFixture.cs', 'MeleeTargetsTests.cs')) {
        $sources += Generated $name ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $name)))
    }
    $gun = @(Native-Members 'Gun.cs' 'Gun' @('DealDamageToEnemiesInArc', 'DealSwordDamageToEnemy'))
    $sources += Generated 'NativeGun.cs' ("using System; using System.Collections.Generic; using Dungeonator; using UnityEngine; public partial class Gun {`n" + ($gun -join "`n") + "`n}")
    $room = @(Native-Members 'Dungeonator/RoomHandler.cs' 'RoomHandler' @('ActiveEnemyType', 'activeEnemies', 'GetActiveEnemies'))
    $sources += Generated 'NativeRoom.cs' ("using System; using System.Collections.Generic; using System.Linq; namespace Dungeonator { public partial class RoomHandler {`n" + ($room -join "`n") + "`n} }")
    $math = @(Native-Members 'BraveMathCollege.cs' 'BraveMathCollege' @('ClosestPointOnLineSegment', 'ClosestPointOnRectangle', 'Atan2Degrees'))
    $sources += Generated 'NativeMath.cs' ("using UnityEngine; public static class BraveMathCollege {`n" + ($math -join "`n") + "`n}")
    $libraries = @()
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $destination = Join-Path $Out $name
        $owned.Add($destination)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $destination
        $libraries += $destination
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parseOptions, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('MeleeTargetsTests', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'MeleeTargetsTests.exe'
    $owned.Add($exe)
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Fixture compilation failed; not a product negative control.' }

    if ($CompileOnly) {
        $result.status = 'COMPILED_ONLY_TEST_NOT_RUN'
    } else {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $exe
        $start.WorkingDirectory = $Out
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $process = [Diagnostics.Process]::new()
        $process.StartInfo = $start
        $stdout = $stderr = $null
        try {
            if (-not $process.Start()) { throw 'Fixture process did not start.' }
            $stdout = $process.StandardOutput.ReadToEndAsync()
            $stderr = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(45000)) {
                $process.Kill($true)
                $process.WaitForExit()
                throw 'Fixture timed out; not a product negative control.'
            }
            $result.testExit = $process.ExitCode
        } finally {
            if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
            if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
            $process.Dispose()
        }
        $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $summaries = @($lines | Where-Object { $_ -match '^MELEE_TARGETS ' })
        if ($summaries.Count -ne 1) { throw 'Missing or duplicate Melee summary.' }
        $summary = [regex]::Match($summaries[0], '^MELEE_TARGETS checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$')
        if (-not $summary.Success) { throw 'Malformed Melee summary.' }
        $result.checks = [int]$summary.Groups[1].Value
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
        $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ', 3)[1] })
        $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
        foreach ($line in $outcomes) {
            $outcome = [regex]::Match($line, '^(?:PASS ([a-z0-9-]+)|FAIL ([a-z0-9-]+) \| (.+)|ERROR ([a-z0-9-]+) \| .+)$')
            if (-not $outcome.Success) { throw 'Malformed Melee outcome.' }
            if ($outcome.Groups[2].Success) { $result.failureAssertions[$outcome.Groups[2].Value] = $outcome.Groups[3].Value }
        }
        if ($result.checks -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
            @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
            [int]$summary.Groups[2].Value -ne $result.failures.Count -or [int]$summary.Groups[3].Value -ne $result.errors.Count) {
            throw 'Melee did not complete every required case exactly once.'
        }
        if ($result.errors.Count -ne 0 -or (Get-Item -LiteralPath (Join-Path $Out 'test.stderr.log')).Length -ne 0) {
            throw 'Unexpected exceptions or stderr are not product negative controls.'
        }
        if ($Control -eq 'Baseline') {
            $result.expectedAssertions = $expectedAssertions
            if ($result.testExit -ne 1 -or $result.failures.Count -ne $expectedAssertions.Count -or
                @(Compare-Object ($expectedAssertions.Keys | Sort-Object) ($result.failures | Sort-Object)).Count -ne 0) {
                throw 'True baseline did not produce exactly the expected product failures.'
            }
            foreach ($name in $expectedAssertions.Keys) {
                if ($result.failureAssertions[$name] -cne $expectedAssertions[$name]) { throw "Unexpected baseline failure: $name" }
            }
            $result.status = 'EXPECTED_PRODUCT_REGRESSION'
        } else {
            if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Melee candidate failed.' }
            $result.status = 'PASS_OFFLINE_NOT_NATIVE'
        }
    }
} catch {
    $failed = $true
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $result.cleanup = 'NOT_ATTEMPTED'
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escaped owned TEMP child.' }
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
                foreach ($ownedPath in $owned) {
                    if ($candidateProcess.CommandLine.IndexOf($ownedPath, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'A live process still consumes generated output.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $owned) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup escaped owned output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
                throw 'Generated file is not an owned plain file.'
            }
            $removable.Add($absolute)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCES_EXECUTABLE_DEPENDENCIES; RETAINED_LOGS_SPANS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWriteResult) {
        try {
            foreach ($name in @('spans.json', 'result.json')) {
                if (Test-Path -LiteralPath (Join-Path $Out $name)) { throw "Evidence path unexpectedly exists: $name" }
            }
            $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
            $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
        } catch { $failed = $true; $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message }
    } else { $result.evidenceWrite = 'BLOCKED: output directory could not be verified.' }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'Melee preparation, execution or cleanup failed; inspect retained logs.' }
