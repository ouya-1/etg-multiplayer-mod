#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$NativeSource,
    [Parameter(Mandatory)][string]$CoreDirectory,
    [ValidateSet('Homing', 'Bore', 'Spawn')][string]$Suite = 'Homing',
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [string]$NativeBoreSource,
    [string]$NativeUtilitySource,
    [string]$NativeSpawnSource,
    [string]$NativeRoomSource,
    [string]$ParserDirectory = $PSHOME,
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
if ($Suite -eq 'Homing' -and $Control -ne 'Current') { throw 'True baseline controls belong to Bore and Spawn.' }
if ($Suite -ne 'Homing' -and ($Mutation -ne 'None' -or $ExpectRegression)) {
    throw 'Bore and Spawn use Current or their fixed true Baseline; no mutation flags.'
}
if ($Suite -eq 'Bore' -and (-not $NativeBoreSource -or -not $NativeUtilitySource)) {
    throw 'Bore requires external native Bore and BraveUtility source paths.'
}
if ($Suite -eq 'Spawn' -and (-not $NativeSpawnSource -or -not $NativeRoomSource)) {
    throw 'Spawn requires external native SpawnProjModifier and RoomHandler source paths.'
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
$spans = [Collections.Generic.List[object]]::new()
$cases = @('il-query-stack-and-preservation', 'client-normal-resource-turns', 'assign-projectile-room-floor',
    'selector-retains-native-filter-inputs', 'selector-scratch-reuse-no-room-mutation',
    'fallback-native-query-identity', 'fallback-native-algorithm', 'native-target-filters-and-radius',
    'native-helix-motion-module', 'empty-replica-list-preserves-input')
$expectedAssertions = [ordered]@{
    'client-normal-resource-turns' = 'local replica did not produce the native turn'
    'assign-projectile-room-floor' = 'assigned projectile did not use its room and current-floor replica'
    'native-helix-motion-module' = 'native homing did not dispatch Helix and motion-module adjustments'
}
if ($Suite -eq 'Bore') {
    $cases = @('bore-il-two-queries-this-preserved', 'bore-local-aim-selects-replica',
        'bore-owner-room-not-projectile-room', 'bore-unique-flags-separate-targets',
        'bore-query-keeps-native-filter-policy', 'bore-room-floor-replica-membership',
        'bore-native-closest-transform-fallback', 'bore-equal-distance-keeps-enumeration',
        'bore-host-retains-native-aim-and-flag', 'bore-other-player-retains-native-room',
        'bore-nonplayer-retains-position-selection', 'bore-inactive-session-retains-native-query',
        'bore-null-owner-does-not-query', 'bore-null-player-room-keeps-return',
        'bore-empty-room-clears-target-and-initializes-path', 'bore-all-reserved-keeps-target-empty')
    $expectedAssertions = [ordered]@{
        'bore-il-two-queries-this-preserved' = 'Bore installer did not patch AcquireTarget'
        'bore-local-aim-selects-replica' = 'local Bore did not choose the replica nearest the owner aim point'
        'bore-owner-room-not-projectile-room' = "Bore did not retain the owner's CurrentRoom query"
        'bore-unique-flags-separate-targets' = 'native unique-target exclusion and reservation did not run on replicas'
        'bore-query-keeps-native-filter-policy' = 'Bore replica candidates acquired extra Homing or visibility filters'
        'bore-room-floor-replica-membership' = 'Bore did not select a current-floor replica in the queried room'
        'bore-native-closest-transform-fallback' = 'native closest selector did not use sprite center then transform fallback'
    }
}
if ($Suite -eq 'Spawn') {
    $cases = @('spawn-il-query-p-stack-preserved', 'spawn-update-initializes-p-before-query',
        'spawn-random-filters-and-single-draw', 'spawn-room-floor-replica-membership',
        'spawn-resource-cooldown-and-owner', 'spawn-reduced-cooldown', 'spawn-native-duplicate-break',
        'spawn-native-distinct-loop', 'spawn-empty-and-harmless-break', 'spawn-host-native-query',
        'spawn-foreign-owner-native-query', 'spawn-nonplayer-owner-native-query', 'spawn-inactive-native-query',
        'spawn-disabled-flight-retains-timer', 'spawn-non-aim-flight-keeps-native-path',
        'spawn-source-transform-keeps-native-path')
    $expectedAssertions = [ordered]@{
        'spawn-il-query-p-stack-preserved' = 'Spawn installer did not patch Update'
        'spawn-update-initializes-p-before-query' = 'Update did not spawn toward the local replica using initialized p'
        'spawn-random-filters-and-single-draw' = 'local random selection did not retain valid nonharmless candidates with one draw'
        'spawn-room-floor-replica-membership' = 'Spawn did not query replicas in the modifier room and current floor'
        'spawn-resource-cooldown-and-owner' = '198 cooldown elapsed without a replica-directed child'
        'spawn-reduced-cooldown' = 'reduced cooldown did not retain replica targeting and native residual'
    }
}
$negativeControl = $ExpectRegression -or $Control -eq 'Baseline'
$baselineRevision = if ($Suite -eq 'Spawn') { '2fe41037' } else { 'a25bc9bf' }
$result = [ordered]@{
    issue = $(if ($Suite -eq 'Spawn') { 1090 } elseif ($Suite -eq 'Bore') { 1068 } else { 1030 })
    suite = $Suite
    control = $Control
    baseline = $(if ($Control -eq 'Baseline') { $baselineRevision } else { $null })
    status = 'INCOMPLETE'
    sourceHead = $null
    sourceMode = 'CURRENT_WORKTREE_FILES'
    outputDirectory = $Out
    mutation = $Mutation
    expectedRegression = [bool]$negativeControl
    nativeSource = $NativeSource
    coreDirectory = $CoreDirectory
    nativeUnityExecution = $false
    window = 'NOT_USED'
    boundary = 'Real Harmony installs the actual product transpiler on the complete local native HomingModifier source recompiled in TEMP. Actual product selector; Unity object truth, replica marker predicate, room lookup, vector math and Helix/motion-module side effects are CLR stubs. CerebralBoreProjectile.AcquireTarget is an empty installation dependency in this Homing suite, not Bore behavior evidence. This does not execute the installed game assembly or prove native Unity trajectory, Harmony installation in-game, pixels or transport.'
    algorithmSource = 'EXTERNAL_NATIVE_SOURCE_TEMP_ONLY_NOT_COPIED_INTO_REPOSITORY'
    compileExit = $null
    testExit = $null
    checks = 0
    failures = @()
    errors = @()
    failureAssertions = [ordered]@{}
}
if ($Suite -eq 'Bore') {
    $result.boundary = 'Actual product installer/transpiler/helper with real Harmony. AcquireTarget and its four fields plus all three BraveUtility.GetClosestToPosition overloads are extracted verbatim from external native source into TEMP. Unity truth, room lookup/registration, replica marker, owner/aim/resource inputs and vector data are CLR models. No direct helper substitution inside native methods. Start/Move/boring/stun/damage/explosion/OnDestroy, actual prefab loading, in-game Harmony, transport and pixels are not executed.'
}
if ($Suite -eq 'Spawn') {
    $result.boundary = 'Actual product installer/transpiler/helper with real Harmony on native Update. All native SpawnProjModifier fields and enum plus complete SpawnPos, Update and SpawnProjectile are extracted verbatim into TEMP; RoomHandler.GetRandomActiveEnemy and its two fields are extracted too. Unity truth, GetComponent, position/room mapping, time, random choices, pool creation, sprite/audio/physics and prefab inputs are CLR models. Homing and Bore are installation dependencies, not executed behavior cases in this suite. No actual resource materialization, synergy processor, game assembly execution, transport or pixels.'
    $result.nativeSpawnSource = [IO.Path]::GetFullPath($NativeSpawnSource)
    $result.nativeRoomSource = [IO.Path]::GetFullPath($NativeRoomSource)
} else {
    $result.boundary += ' SpawnProjModifier.Update is an empty installation dependency here; GetRandomActiveEnemy throws if unexpectedly invoked outside Suite Spawn.'
}
$result.boundary += ' ChainBulletsModifier.DoChain is an empty installation dependency in all three suites, not Chain behavior evidence. SpeculativeRigidbody.UnitCenter and Vector2.GetAbsoluteRoom are CLR dependency models; Suite Spawn supplies its existing rigidbody model.'
$result.boundary += ' InstantlyDamageAllProjectile.Move is an empty installation dependency; RoomHandler.ApplyActionToNearbyEnemies throws if invoked. Neither supplies Instant area behavior evidence; that uses the independent #1115 fixture.'
function Generated-Source([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $ownedPaths.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Read-Product([string]$Name) {
    if ($Control -ne 'Baseline') { return [IO.File]::ReadAllText((Join-Path $project ('src/' + $Name))) }
    $text = & git -C $project show ($result.baseline + ':src/' + $Name)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline product $Name" }
    return $text -join "`n"
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve product source HEAD.' }
    if ($Control -eq 'Baseline') {
        $result.baseline = & git -C $project rev-parse --verify ($baselineRevision + '^{commit}')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve the fixed delivery baseline.' }
        $result.sourceMode = 'TRUE_BASELINE_GIT_SHOW'
    }
    $mod = Read-Product 'EtgMultiplayerMod.cs'
    if ([regex]::Matches($mod, [regex]::Escape('InstallPlayerProjectileTargetHooks(h);')).Count -ne 1) {
        throw 'Expected one product hook installation call in Mod.'
    }
    $result.installCall = 'ONE_CALL_IN_MOD_SOURCE; CLR_INSTALLER_EXECUTED_BY_SELECTED_PRODUCT_EXCEPT_HOMING_NOHOOK'
    $product = Generated-Source 'PlayerProjectileTargetsProduct.cs' (Read-Product 'EtgMultiplayerPlayerProjectileTargets.cs')
    $model = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerProjectileTargetsTests.cs'))
    $extraSources = @()
    if ($Control -eq 'Current') {
        $extraSources += Generated-Source 'CompanionTargetsProduct.cs' (Read-Product 'EtgMultiplayerCompanionTargets.cs')
        $result.boundary += ' Companion target product is compiled for the shared installer; TargetPlayerBehavior.Update is an empty installation dependency, not companion behavior coverage.'
    }
    if ($Suite -ne 'Homing') {
        foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
            Add-Type -Path (Join-Path $ParserDirectory $name)
        }
    }
    if ($Suite -eq 'Bore') {
        $boreText = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $NativeBoreSource).Path)
        $boreRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($boreText).GetRoot()
        $boreClasses = @($boreRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'CerebralBoreProjectile'
        })
        if ($boreClasses.Count -ne 1) { throw 'Expected one native Bore class.' }
        $selected = [Collections.Generic.List[string]]::new()
        foreach ($name in @('m_targetEnemy','m_startPosition','m_initialAimPoint','m_currentBezierPoint','AcquireTarget')) {
            $nodes = @($boreClasses[0].Members | Where-Object {
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) { throw "Expected one native Bore member: $name" }
            $selected.Add($boreText.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
            $spans.Add([ordered]@{file=(Resolve-Path -LiteralPath $NativeBoreSource).Path;member=$name;
                line=$nodes[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        }
        $modelRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
        $stub = @($modelRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'CerebralBoreProjectile'
        })
        if ($stub.Count -ne 1) { throw 'Expected one Bore installation stub to replace.' }
        $nativeClass = "public class CerebralBoreProjectile : Projectile {`n" + ($selected -join "`n") + "`n}"
        $model = $model.Remove($stub[0].Span.Start, $stub[0].Span.Length).Insert($stub[0].Span.Start, $nativeClass)
        if ($Control -eq 'Baseline') {
            $modelRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
            $directCalls = @($modelRoot.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                $_.Expression.ToString() -ceq 'PlayerProjectileTargetsTranspiler'
            })
            if ($directCalls.Count -ne 1 -or $directCalls[0].ArgumentList.Arguments.Count -ne 2) {
                throw 'Expected the single Homing fixture transpiler call for old signature adaptation.'
            }
            $arguments = $directCalls[0].ArgumentList
            $model = $model.Remove($arguments.Span.Start, $arguments.Span.Length).Insert($arguments.Span.Start, '(original)')
            $result.baselineFixtureAdaptation = 'ONLY_UNUSED_HOMING_DIRECT_CALL_ARGUMENT_LIST: (original,native) -> (original); PRODUCT_UNCHANGED'
        }
        $utilityText = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $NativeUtilitySource).Path)
        $utilityRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($utilityText).GetRoot()
        $overloads = @($utilityRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'BraveUtility' -and $_.Identifier.ValueText -ceq 'GetClosestToPosition'
        })
        if ($overloads.Count -ne 3) { throw 'Expected the three actual closest-selector overloads.' }
        $methodTexts = @($overloads | ForEach-Object {
            $spans.Add([ordered]@{file=(Resolve-Path -LiteralPath $NativeUtilitySource).Path;member='GetClosestToPosition';
                line=$_.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            $utilityText.Substring($_.Span.Start, $_.Span.Length)
        })
        $extraSources += Generated-Source 'NativeClosest.cs' ("using System; using System.Collections.Generic; using UnityEngine; public static class BraveUtility {`n" + ($methodTexts -join "`n") + "`n}")
        $extraSources += Generated-Source 'CerebralBoreTargetsTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CerebralBoreTargetsTests.cs')))
    }
    if ($Suite -eq 'Spawn') {
        $spawnPath = (Resolve-Path -LiteralPath $NativeSpawnSource).Path
        $spawnText = [IO.File]::ReadAllText($spawnPath)
        $spawnRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($spawnText).GetRoot()
        $spawnClasses = @($spawnRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'SpawnProjModifier'
        })
        if ($spawnClasses.Count -ne 1) { throw 'Expected one native SpawnProjModifier class.' }
        $members = @($spawnClasses[0].Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'SpawnPos') -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -cin @('Update', 'SpawnProjectile'))
        })
        foreach ($name in @('SpawnPos', 'Update', 'SpawnProjectile')) {
            if (@($members | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -ne 1) {
                throw "Expected one native Spawn member: $name"
            }
        }
        $memberTexts = @($members | ForEach-Object {
            $memberName = if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -join ','
            } else { $_.Identifier.ValueText }
            $spans.Add([ordered]@{file=$spawnPath;member=$memberName;
                line=$_.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            $spawnText.Substring($_.Span.Start, $_.Span.Length)
        })
        $modelRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
        $stub = @($modelRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'SpawnProjModifier'
        })
        if ($stub.Count -ne 1) { throw 'Expected one Spawn installation stub to replace.' }
        $nativeClass = "public class SpawnProjModifier : MonoBehaviour {`n" + ($memberTexts -join "`n") + "`n}"
        $model = $model.Remove($stub[0].Span.Start, $stub[0].Span.Length).Insert($stub[0].Span.Start, $nativeClass)
        $roomPath = (Resolve-Path -LiteralPath $NativeRoomSource).Path
        $roomText = [IO.File]::ReadAllText($roomPath)
        $roomRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($roomText).GetRoot()
        $roomClasses = @($roomRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'RoomHandler'
        })
        if ($roomClasses.Count -ne 1) { throw 'Expected one native RoomHandler class.' }
        $selected = [Collections.Generic.List[string]]::new()
        foreach ($name in @('activeEnemies', 's_tempActiveEnemies', 'GetRandomActiveEnemy')) {
            $nodes = @($roomClasses[0].Members | Where-Object {
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) { throw "Expected one native room member: $name" }
            $selected.Add($roomText.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
            $spans.Add([ordered]@{file=$roomPath;member=$name;
                line=$nodes[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        }
        $modelRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
        $stub = @($modelRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'RoomHandler' -and $_.Identifier.ValueText -ceq 'GetRandomActiveEnemy'
        })
        if ($stub.Count -ne 1) { throw 'Expected one room random-query installation stub to replace.' }
        $model = $model.Remove($stub[0].Span.Start, $stub[0].Span.Length).Insert($stub[0].Span.Start, ($selected -join "`n"))
        $extraSources += Generated-Source 'SpawnProjectileTargetsTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SpawnProjectileTargetsTests.cs')))
        $result.nativeExtraction = 'VERBATIM_MEMBERS; NO_NATIVE_BODY_REWRITES; BASELINE_PRODUCT_UNCHANGED'
    }
    $fixture = Generated-Source 'PlayerProjectileTargetsTests.cs' $model
    $copies = [ordered]@{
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
    $mainType = if ($Suite -eq 'Spawn') { 'SpawnProjectileTargetsTests' } elseif ($Suite -eq 'Bore') { 'CerebralBoreTargetsTests' } else { 'PlayerProjectileTargetsTests' }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize+',
        "/out:$exe", "/main:$mainType", "/reference:$(Join-Path $Out '0Harmony.dll')",
        "/reference:$(Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/System.dll')",
        "/reference:$(Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/System.Core.dll')",
        $product, $fixture, (Join-Path $Out 'HomingModifier.cs')) + $extraSources
    if ($Suite -eq 'Spawn') { $arguments += '/define:PLAYER_PROJECTILE_TARGETS_SPAWN' }
    & $compiler @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compileExit = $LASTEXITCODE
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; this is not a product negative control.' }
    $mode = if ($Mutation -eq 'NoHook') { 'no-hook' } else { 'candidate' }
    $testOutput = @(& $exe $mode 2>&1 | ForEach-Object { $_.ToString() })
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $prefix = if ($Suite -eq 'Spawn') { 'SPAWN_PROJECTILE_TARGETS' } elseif ($Suite -eq 'Bore') { 'CEREBRAL_BORE_TARGETS' } else { 'PLAYER_PROJECTILE_TARGETS' }
    $summaries = @($testOutput | Where-Object { $_ -match "^$prefix " })
    if ($summaries.Count -ne 1) { throw 'Expected one complete fixture summary.' }
    $summary = [regex]::Match($summaries[0], "^$prefix checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$")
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
    if ($negativeControl) {
        $result.expectedAssertions = $expectedAssertions
        if ($result.testExit -ne 1 -or $result.failures.Count -ne $expectedAssertions.Count -or
            @(Compare-Object ($expectedAssertions.Keys | Sort-Object) ($result.failures | Sort-Object)).Count -ne 0) {
            throw 'Selected negative control did not produce exactly the target failures with passing controls.'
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
        $result.cleanup = 'REMOVED_OWNED_SOURCE_COPIES_EXECUTABLE_AND_DEPENDENCY_COPIES; RETAINED_COMPILE_LOG_TEST_LOG_SPANS_RESULT'
    }
    catch {
        $failed = $true
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
    }
    if ($canWriteResult) {
        try {
            $resultPath = Join-Path $Out 'result.json'
            if (Test-Path -LiteralPath $resultPath) { throw 'Result path unexpectedly exists.' }
            if ($Suite -ne 'Homing') {
                $spanPath = Join-Path $Out 'spans.json'
                if (Test-Path -LiteralPath $spanPath) { throw 'Span path unexpectedly exists.' }
                $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $spanPath -Encoding utf8NoBOM
            }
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
