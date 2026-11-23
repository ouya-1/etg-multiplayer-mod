#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$NativeDirectory,
    [Parameter(Mandatory)][string]$CoreDirectory,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$Baseline = '8a3a41f7f6317a4f28bbbdddc7c48d9a1c3f27ce',
    [string]$ParserDirectory = $PSHOME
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
$NativeDirectory = (Resolve-Path -LiteralPath $NativeDirectory).Path
$CoreDirectory = (Resolve-Path -LiteralPath $CoreDirectory).Path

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
$spans = [Collections.Generic.List[object]]::new()
$cases = @('chain-il-query-proj-hit-stack', 'chain-null-parent-real-callback',
    'chain-hit-room-not-owner-or-shot', 'chain-floor-room-replica-membership', 'chain-no-extra-target-filters',
    'chain-native-closest-sprite-transform', 'chain-native-squared-radius', 'chain-native-excludes-hit',
    'chain-native-singleton-excluded-contract', 'chain-guarantee-then-probability',
    'chain-no-target-consumes-guarantee', 'chain-random-no-target-contract',
    'chain-random-target-overrides-direction', 'chain-host-native-parent-room',
    'chain-foreign-native-parent-room', 'chain-inactive-nonplayer-native-room',
    'chain-no-ai-retains-random-contract', 'chain-empty-list-keeps-no-turn')
$expectedAssertions = [ordered]@{
    'chain-il-query-proj-hit-stack' = 'Chain installer did not patch DoChain'
    'chain-null-parent-real-callback' = 'native DoChain dereferenced null ParentRoom before selecting replicas'
    'chain-hit-room-not-owner-or-shot' = 'Chain did not resolve the hit body room independently of ParentRoom owner and projectile'
    'chain-floor-room-replica-membership' = 'Chain did not choose a current-floor replica in the hit room'
    'chain-no-extra-target-filters' = 'Chain candidates acquired non-native targeting filters'
}
$result = [ordered]@{
    issue = 1112
    refs = @(1112, 373, 23)
    control = $Control
    baseline = $(if ($Control -eq 'Baseline') { $Baseline } else { $null })
    outputDirectory = $Out
    nativeDirectory = $NativeDirectory
    coreDirectory = $CoreDirectory
    sourceHead = $null
    sourceMode = 'CURRENT_WORKTREE_FILES'
    status = 'INCOMPLETE'
    nativeUnityExecution = $false
    window = 'NOT_USED'
    boundary = 'Real product installer and Harmony transpiler; verbatim native ChainBulletsModifier Start/HandleHitEnemy/DoChain and fields; all three BraveUtility closest overloads; native Vector2.GetAbsoluteRoom. Fixture dispatches OnHitEnemy after actual native Start subscription. Unity collision scheduling, room/dungeon data, marker, probability/circle draws and GetOrAddComponent are CLR models. SendInDirection is a call recorder, not native movement; penetration is a model component whose fields are changed only by native DoChain. No 390 prefab spawn, radial burst, collision engine, damage, network or pixels executed.'
    baselineFixtureAdaptation = 'NONE; SAME_TEMP_MODEL_FOR_BOTH_CONTROLS; PRODUCT_UNCHANGED'
    compileExit = $null
    testExit = $null
    checks = 0
    failures = @()
    errors = @()
    failureAssertions = [ordered]@{}
}
$result.boundary += ' InstantlyDamageAllProjectile.Move is an empty installation dependency; RoomHandler.ApplyActionToNearbyEnemies throws if invoked. Neither supplies Instant area behavior evidence; that uses the independent #1115 fixture.'

function Generated-Source([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $ownedPaths.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Read-Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project ('src/' + $Name))) }
    $lines = & git -C $project show ($result.baseline + ':src/' + $Name)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline product $Name" }
    return $lines -join "`n"
}

$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve source HEAD.' }
    if ($Control -eq 'Baseline') {
        $result.baseline = & git -C $project rev-parse --verify ($Baseline + '^{commit}')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve the selected true baseline.' }
        $result.sourceMode = 'TRUE_BASELINE_GIT_SHOW'
    }
    $mod = Read-Product 'EtgMultiplayerMod.cs'
    if ([regex]::Matches($mod, [regex]::Escape('InstallPlayerProjectileTargetHooks(h);')).Count -ne 1) {
        throw 'Expected one product hook installation call in Mod.'
    }
    $product = Generated-Source 'PlayerProjectileTargetsProduct.cs' (Read-Product 'EtgMultiplayerPlayerProjectileTargets.cs')
    $companionSources = @()
    if ($Control -eq 'Current') {
        $companionSources += Generated-Source 'CompanionTargetsProduct.cs' (Read-Product 'EtgMultiplayerCompanionTargets.cs')
        $result.boundary += ' Companion target product is compiled for the shared installer; TargetPlayerBehavior.Update is an empty installation dependency, not companion behavior coverage.'
    }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $model = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerProjectileTargetsTests.cs'))
    $modelRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
    $randomStub = @($modelRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'Random' -and $_.Parent.Name.ToString() -ceq 'UnityEngine'
    })
    if ($randomStub.Count -ne 1) { throw 'Expected one shared Unity Random class to replace in TEMP.' }
    $model = $model.Remove($randomStub[0].Span.Start, $randomStub[0].Span.Length)
    $modelRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
    $actor = @($modelRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'AIActor'
    })
    if ($actor.Count -ne 1) { throw 'Expected one shared AIActor model.' }
    $model = $model.Insert($actor[0].Keyword.Span.Start, 'partial ')
    $fixture = Generated-Source 'PlayerProjectileTargetsTests.cs' $model
    $extra = Generated-Source 'ChainProjectileTargetsTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChainProjectileTargetsTests.cs')))

    $chainPath = Join-Path $NativeDirectory 'ChainBulletsModifier.cs'
    $chainText = [IO.File]::ReadAllText($chainPath)
    $chainRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($chainText).GetRoot()
    $classes = @($chainRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ChainBulletsModifier'
    })
    if ($classes.Count -ne 1) { throw 'Expected one native ChainBulletsModifier class.' }
    foreach ($name in @('Start', 'HandleHitEnemy', 'DoChain')) {
        $members = @($classes[0].Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($members.Count -ne 1) { throw "Expected one native Chain method: $name" }
        $spans.Add([ordered]@{file=$chainPath;member=$name;line=$members[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    }
    $spans.Add([ordered]@{file=$chainPath;member='WHOLE_CLASS_WITH_FIELDS';line=$classes[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    $nativeChain = Generated-Source 'NativeChain.cs' ("using System; using Dungeonator; using UnityEngine;`n" +
        $chainText.Substring($classes[0].Span.Start, $classes[0].Span.Length))

    $utilityPath = Join-Path $NativeDirectory 'BraveUtility.cs'
    $utilityText = [IO.File]::ReadAllText($utilityPath)
    $utilityRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($utilityText).GetRoot()
    $overloads = @($utilityRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'BraveUtility' -and $_.Identifier.ValueText -ceq 'GetClosestToPosition'
    })
    if ($overloads.Count -ne 3) { throw 'Expected three native closest-selector overloads.' }
    $texts = @($overloads | ForEach-Object {
        $spans.Add([ordered]@{file=$utilityPath;member='GetClosestToPosition';line=$_.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        $utilityText.Substring($_.Span.Start, $_.Span.Length)
    })
    $nativeClosest = Generated-Source 'NativeClosest.cs' ("using System; using System.Collections.Generic; using UnityEngine; public static class BraveUtility {`n" + ($texts -join "`n") + "`n}")

    $vectorPath = Join-Path $NativeDirectory 'Vector3Extensions.cs'
    $vectorText = [IO.File]::ReadAllText($vectorPath)
    $vectorRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($vectorText).GetRoot()
    $roomMethod = @($vectorRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'Vector3Extensions' -and $_.Identifier.ValueText -ceq 'GetAbsoluteRoom' -and
        $_.ParameterList.Parameters.Count -eq 1 -and $_.ParameterList.Parameters[0].Type.ToString() -ceq 'Vector2'
    })
    if ($roomMethod.Count -ne 1) { throw 'Expected the native Vector2 GetAbsoluteRoom extension.' }
    $spans.Add([ordered]@{file=$vectorPath;member='GetAbsoluteRoom(Vector2)';line=$roomMethod[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    $nativeRoom = Generated-Source 'NativeHitRoom.cs' ("using UnityEngine; using Dungeonator; public static partial class ChainFixtureExtensions {`n" +
        $vectorText.Substring($roomMethod[0].Span.Start, $roomMethod[0].Span.Length) + "`n}")

    $copies = [ordered]@{ 'HomingModifier.cs' = (Join-Path $NativeDirectory 'HomingModifier.cs') }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $copies[$name] = Join-Path $CoreDirectory $name
    }
    foreach ($entry in $copies.GetEnumerator()) {
        $destination = Join-Path $Out $entry.Key
        $ownedPaths.Add($destination)
        Copy-Item -LiteralPath $entry.Value -Destination $destination
    }
    $exe = Join-Path $Out 'ChainProjectileTargetsTests.exe'
    $ownedPaths.Add($exe)
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize+',
        '/define:PLAYER_PROJECTILE_TARGETS_CHAIN',
        "/out:$exe", '/main:ChainProjectileTargetsTests', "/reference:$(Join-Path $Out '0Harmony.dll')",
        "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')",
        $product, $fixture, $extra, $nativeChain, $nativeClosest, $nativeRoom, (Join-Path $Out 'HomingModifier.cs')) + $companionSources
    & (Join-Path $framework 'csc.exe') @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compileExit = $LASTEXITCODE
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; not a product negative control.' }
    $testOutput = @(& $exe 2>&1 | ForEach-Object { $_.ToString() })
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $summaries = @($testOutput | Where-Object { $_ -match '^CHAIN_PROJECTILE_TARGETS ' })
    if ($summaries.Count -ne 1) { throw 'Expected one complete Chain summary.' }
    $summary = [regex]::Match($summaries[0], '^CHAIN_PROJECTILE_TARGETS checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$')
    if (-not $summary.Success) { throw 'Malformed Chain summary.' }
    $result.checks = [int]$summary.Groups[1].Value
    $outcomes = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    foreach ($line in $outcomes) {
        $outcome = [regex]::Match($line, '^(?:PASS ([a-z0-9-]+)|FAIL ([a-z0-9-]+) \| (.+)|ERROR ([a-z0-9-]+) \| .+)$')
        if (-not $outcome.Success) { throw 'Malformed Chain case outcome.' }
        if ($outcome.Groups[2].Success) { $result.failureAssertions[$outcome.Groups[2].Value] = $outcome.Groups[3].Value }
    }
    if ($result.checks -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
        [int]$summary.Groups[2].Value -ne $result.failures.Count -or [int]$summary.Groups[3].Value -ne $result.errors.Count) {
        throw 'Chain did not complete every required case exactly once.'
    }
    if ($result.errors.Count -ne 0) { throw 'Unexpected exceptions are not product negative controls.' }
    if ($Control -eq 'Baseline') {
        $result.expectedAssertions = $expectedAssertions
        if ($result.testExit -ne 1 -or $result.failures.Count -ne $expectedAssertions.Count -or
            @(Compare-Object ($expectedAssertions.Keys | Sort-Object) ($result.failures | Sort-Object)).Count -ne 0) {
            throw 'Baseline did not produce exactly the target failures with passing controls.'
        }
        foreach ($name in $expectedAssertions.Keys) {
            if ($result.failureAssertions[$name] -cne $expectedAssertions[$name]) { throw "Unexpected baseline assertion: $name" }
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Chain candidate failed.' }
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
                foreach ($ownedPath in $ownedPaths) {
                    if ($candidateProcess.CommandLine.IndexOf($ownedPath, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'A live process still consumes output.' }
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
        $result.cleanup = 'REMOVED_OWNED_SOURCES_EXECUTABLE_DEPENDENCIES; RETAINED_COMPILE_LOG_TEST_LOG_SPANS_RESULT'
    }
    catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWriteResult) {
        try {
            foreach ($name in @('spans.json', 'result.json')) {
                if (Test-Path -LiteralPath (Join-Path $Out $name)) { throw "Evidence path unexpectedly exists: $name" }
            }
            $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
            $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
        }
        catch { $failed = $true; $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message }
    } else { $result.evidenceWrite = 'BLOCKED: output path or ownership could not be verified.' }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'Chain run or cleanup failed; inspect result and retained logs.' }
