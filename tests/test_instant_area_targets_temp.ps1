#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct child of TEMP.'
}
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
$cases = @('installer-move', 'camera481-normal', 'megaflash618-normal', 'floor-room-replica',
    'native-normal-gone-health', 'native-no-extra-filters', 'strict-radius-distance', 'damage-source-multiplier',
    'selection-refresh', 'adapter-radius-contract', 'host-fallback', 'offline-fallback', 'foreign-fallback',
    'nonplayer-fallback', 'missing-plugin-fallback', 'native-null-active-list', 'native-query-unpatched', 'owner-source-controls')
$baselineAssertions = [ordered]@{
    'installer-move' = 'instant Move installer hook missing'
    'camera481-normal' = 'normal replicas did not reach actual hit packets'
    'megaflash618-normal' = 'normal replicas did not reach actual hit packets'
    'floor-room-replica' = 'current floor room replica membership was not selected'
    'native-normal-gone-health' = 'native normal gone health filter lost its eligible target'
    'native-no-extra-filters' = 'non-native target filters suppressed the native damage request'
    'strict-radius-distance' = 'strict 100 radius did not select exactly inside targets'
    'damage-source-multiplier' = 'normal and boss damage did not reach actual hit packets'
    'selection-refresh' = 'first Move did not select its current room'
    'adapter-radius-contract' = 'nearby action adapter missing'
}
$result = [ordered]@{
    issue = 1115; refs = @(1115, 373); status = 'INCOMPLETE'; control = $Control; sourceHead = $null; baseline = '00e8b51a'
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    outputDirectory = $Out; nativeUnity = $false; window = 'NOT_USED'; compileSuccess = $false; testExit = $null
    compileOnly = [bool]$CompileOnly
    boundary = 'Real target installer and Harmony; complete native InstantlyDamageAllProjectile including Move/ProcessEnemy, native room action and room extensions, native Projectile Owner/OwnerName/ModifiedDamage; actual NetworkDamagePrefix/BeforeEnemyDamage/TryFindEnemy/QueueEnemyHit through the 32-byte payload. CLR Unity and dungeon data, other installer targets, HealthHaver effects, coroutine scheduling, visuals, wrapping and SendTo are models. No prefab loading, real slow, transport, host receive, full gameplay or full plugin build claim.'
    baselineAdaptation = 'NONE: same fixture, all product members read from 00e8b51a; original baseline prefix supplies its own nativePlayerExplosion=false argument and original explosion flag constant is extracted when present; no missing target hook/helper added.'
    commands = @(); cases = $cases; failures = @(); errors = @(); cleanup = 'NOT_ATTEMPTED'
}
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $owned.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $text = & git -C $project show "$($result.baseline):src/$Name"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline product: $Name" }
    return $text -join "`n"
}
function Root([string]$Text, [string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax errors: $Path" }
    return $tree.GetRoot()
}
function Span([string]$Text, [string]$Path, $Node, [string]$Name) {
    $spans.Add([ordered]@{file=$Path;member=$Name;line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    return $Text.Substring($Node.Span.Start, $Node.Span.Length)
}
function ClassNode($Root, [string]$Name) {
    $nodes = @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Expected one class: $Name" }
    return $nodes[0]
}
function Members([string]$Text, [string]$Path, [string]$Class, [string[]]$Names) {
    $node = ClassNode (Root $Text $Path) $Class
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $members = @($node.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($members.Count -ne 1) { throw "Expected one member: $Path/$Class/$name" }
        if ($seen.Add($members[0].Span.Start)) { Span $Text $Path $members[0] $name }
    }
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    $result.baseline = & git -C $project rev-parse --verify '00e8b51a^{commit}'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve fixed true baseline.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $sources = @()
    if ($Control -eq 'Current') {
        $sources += Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'
        $result.boundary += ' Devolver and freeze hit dependencies are non-applicable stubs; no Devolver or freeze authority coverage.'
    }
    $sources += Generated 'TargetsProduct.cs' (Product 'EtgMultiplayerPlayerProjectileTargets.cs')
    if ($Control -eq 'Current') {
        $sources += Generated 'CompanionTargetsProduct.cs' (Product 'EtgMultiplayerCompanionTargets.cs')
        $result.boundary += ' Companion target product is compiled for the shared installer; TargetPlayerBehavior.Update is an empty installation dependency, not companion behavior coverage.'
    }
    $sources += Generated 'InstantAreaTargetsFixture.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'InstantAreaTargetsFixture.cs')))
    $combat = Product 'EtgMultiplayerCombat.cs'
    $combatNames = @('MsgEnemyHit', 'pendingEnemyHits', 'pendingEnemyHitsDroppedNoSession', 'PendingEnemyHit',
        'nextHitSequence', 'applyingHitSlot', 'applyingEffectSlot', 'effectCauseSlot', 'effectCauseUntil',
        'DamageObservation', 'enemyHitsReported', 'NetworkDamagePrefix', 'BeforeEnemyDamage', 'TryFindEnemy', 'QueueEnemyHit')
    if ($combat.Contains('private int applyingEffectAttributionSlot')) {
        $combatNames += 'applyingEffectAttributionSlot'
    }
    $pieces = @(Members $combat 'src/EtgMultiplayerCombat.cs' 'EtgMultiplayerPlugin' $combatNames)
    if ($combat.Contains('EnemyHitNativePlayerRoll')) {
        $pieces += Members (Product 'EtgMultiplayerRollDamage.cs') 'src/EtgMultiplayerRollDamage.cs' `
            'EtgMultiplayerPlugin' @('EnemyHitNativePlayerRoll', 'EnemyHitNativePlayerFrozenRoll')
    }
    if ($combat.Contains('EnemyHitNativePlayerSword')) {
        $pieces += Members (Product 'EtgMultiplayerSwordDamage.cs') 'src/EtgMultiplayerSwordDamage.cs' `
            'EtgMultiplayerPlugin' @('EnemyHitNativePlayerSword')
    }
    $pieces += Members (Product 'EtgMultiplayerMod.cs') 'src/EtgMultiplayerMod.cs' 'EtgMultiplayerPlugin' @('Magic')
    if ($combat.Contains('EnemyHitNativePlayerExplosion')) {
        $pieces += Members (Product 'EtgMultiplayerPlayerExplosionDamage.cs') 'src/EtgMultiplayerPlayerExplosionDamage.cs' `
            'EtgMultiplayerPlugin' @('EnemyHitNativePlayerExplosion')
    }
    $lifecycle = Product 'EtgMultiplayerEnemyReplicaLifecycle.cs'
    $pieces += Members $lifecycle 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' 'EtgMultiplayerPlugin' @('IsNetworkEnemyReplica')
    $sources += Generated 'CombatProduct.cs' ('using System; using System.Collections.Generic; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }')
    $marker = ClassNode (Root $lifecycle 'src/EtgMultiplayerEnemyReplicaLifecycle.cs') 'NetworkEnemyReplica'
    $sources += Generated 'ReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer {' +
        (Span $lifecycle 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' $marker 'NetworkEnemyReplica') + '}')
    $result.boundary += ' ReplicaRootPlayback.Restore is an empty marker cleanup dependency; animation playback and roll damage behavior are outside this fixture.'

    $nativePath = Join-Path $NativeRoot 'InstantlyDamageAllProjectile.cs'
    $native = [IO.File]::ReadAllText($nativePath)
    $nativeClass = ClassNode (Root $native $nativePath) 'InstantlyDamageAllProjectile'
    $sources += Generated 'NativeInstant.cs' ('using System.Collections; using System.Collections.ObjectModel; using Dungeonator; using UnityEngine;' +
        (Span $native $nativePath $nativeClass 'WHOLE_CLASS_WITH_FIELDS'))
    $nativePath = Join-Path $NativeRoot 'Projectile.cs'
    $pieces = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'Projectile' @('m_owner', 'Owner', 'OwnerName', 'ModifiedDamage')
    $sources += Generated 'NativeProjectileMembers.cs' ('using System; using UnityEngine; public partial class Projectile {' + ($pieces -join "`n") + '}')
    $nativePath = Join-Path $NativeRoot 'Dungeonator/RoomHandler.cs'
    $pieces = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'RoomHandler' @('ApplyActionToNearbyEnemies')
    $sources += Generated 'NativeRoomAction.cs' ('using System; using UnityEngine; namespace Dungeonator { public partial class RoomHandler {' +
        ($pieces -join "`n") + '} }')
    $nativePath = Join-Path $NativeRoot 'Vector3Extensions.cs'
    $native = [IO.File]::ReadAllText($nativePath)
    $extensions = ClassNode (Root $native $nativePath) 'Vector3Extensions'
    $methods = @($extensions.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'GetAbsoluteRoom'
    })
    if ($methods.Count -ne 2) { throw 'Expected native Vector2 and Vector3 room extensions.' }
    $pieces = @($methods | ForEach-Object { Span $native $nativePath $_ ('GetAbsoluteRoom(' + $_.ParameterList.Parameters[0].Type + ')') })
    $sources += Generated 'NativeRoomExtensions.cs' ('using UnityEngine; using Dungeonator; public static partial class InstantAreaVectors {' +
        ($pieces -join "`n") + '}')

    $libraries = @()
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $destination = Join-Path $Out $name
        $owned.Add($destination)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $destination
        $libraries += $destination
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('InstantAreaTargetsFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'InstantAreaTargetsFixture.exe'
    $owned.Add($exe)
    $result.commands += [ordered]@{program='Roslyn.Emit';sources=$sources;references=$referencePaths}
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a product negative control.' }
    if ($CompileOnly) { $result.status = 'COMPILED_BEHAVIOR_NOT_RUN' }
    else {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8; $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $result.commands += [ordered]@{program=$exe;timeoutSeconds=$TimeoutSeconds}
    $stdout = $stderr = $null
    try {
        if (-not $process.Start()) { throw 'Fixture process did not start.' }
        $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out; not a product negative control.'
        }
        $result.testExit = $process.ExitCode
    } finally {
        if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
        $process.Dispose()
    }
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    $summary = @($lines | Where-Object { $_ -match '^INSTANT_AREA ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch '^INSTANT_AREA cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
        throw 'Missing complete fixture summary.'
    }
    $counts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
    $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.checks = $counts[0]
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    if ($counts[0] -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object) -CaseSensitive).Count -ne 0 -or
        $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count -or $counts[2] -ne 0) {
        throw 'Incomplete cases or unexpected runtime error; not a product negative control.'
    }
    if ($Control -eq 'Baseline') {
        $result.expectedAssertions = $baselineAssertions
        $expected = @($baselineAssertions.Keys | ForEach-Object { 'FAIL ' + $_ + ' | ' + $baselineAssertions[$_] })
        if ($result.testExit -ne 1 -or @(Compare-Object ($expected | Sort-Object) ($result.failures | Sort-Object) -CaseSensitive).Count -ne 0) {
            throw 'Baseline did not produce exactly the fixed target assertions and passing controls.'
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Current fixture failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    }
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    $canWrite = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escaped TEMP child.' }
        Assert-PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Output owner changed.' }
        $canWrite = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $item = $_
            $uses = $item.ExecutablePath -and $item.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $uses -and $item.CommandLine) {
                foreach ($path in $owned) { if ($item.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses = $true; break } }
            }
            $item.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live process consumes generated inputs.' }
        $remove = [Collections.Generic.List[string]]::new()
        foreach ($path in $owned) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup path escaped output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated input changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Generated input owner changed.' }
            $remove.Add($absolute)
        }
        foreach ($path in $remove) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_EXE_DLL_COPIES; RETAINED_LOGS_SPANS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'Instant area execution or cleanup failed; inspect retained result/logs.' }
