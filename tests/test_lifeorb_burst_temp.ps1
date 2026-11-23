#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [switch]$WolfAckOnly,
    [string]$BaselineRevision = 'f34f914b',
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 120)][int]$TimeoutSeconds = 90
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($WolfAckOnly -and $Control -ne 'Current') { throw 'Wolf ACK cases require Current source.' }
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
$cases = @(
    'native-reload-uses-owner-transform-position',
    'native-reload-parent-linked-replica-selected',
    'native-reload-ignores-empty-private-room-list',
    'native-reload-replica-in-room-selected',
    'native-reload-replica-other-room-excluded',
    'native-reload-replica-other-floor-excluded',
    'native-reload-non-replica-excluded',
    'native-reload-radius-100-holds-strict-boundary',
    'product-room-adapter-callback-gets-linear-distance',
    'product-room-adapter-negative-radius-unlimited',
    'native-reload-no-soul-no-burst',
    'native-process-enemy-normal-only',
    'native-process-enemy-gone-rejected',
    'native-process-enemy-no-health-rejected',
    'native-burst-inline-ack-no-soul',
    'native-burst-fatal-inline-ack-no-soul',
    'native-burst-ack-removes-pending',
    'native-burst-duplicate-ack-deduped',
    'native-burst-zero-damage-ack-ignored',
    'native-burst-later-ordinary-hit-stores-soul',
    'native-burst-fatal-ordinary-hit-stores-soul',
    'native-burst-boss-stat-not-multiplied',
    'product-installer-patches-real-methods'
)
# The pre-fix f34f914b product has no Life Orb burst adapter at all: no
# InstallPlayerLifeOrbBurstHooks, no 0x10 flag, no room adapter and no ACK
# suppression.  Exactly these cases must fail there.
$baselineExpectedFailures = @(
    'native-reload-uses-owner-transform-position',
    'native-reload-parent-linked-replica-selected',
    'native-reload-ignores-empty-private-room-list',
    'native-reload-replica-in-room-selected',
    'native-reload-replica-other-room-excluded',
    'native-reload-replica-other-floor-excluded',
    'native-reload-non-replica-excluded',
    'native-reload-radius-100-holds-strict-boundary',
    'product-room-adapter-callback-gets-linear-distance',
    'product-room-adapter-negative-radius-unlimited',
    'native-process-enemy-normal-only',
    'native-process-enemy-gone-rejected',
    'native-process-enemy-no-health-rejected',
    'native-burst-inline-ack-no-soul',
    'native-burst-fatal-inline-ack-no-soul',
    'native-burst-ack-removes-pending',
    'native-burst-duplicate-ack-deduped',
    'native-burst-zero-damage-ack-ignored',
    'native-burst-later-ordinary-hit-stores-soul',
    'native-burst-fatal-ordinary-hit-stores-soul',
    'native-burst-boss-stat-not-multiplied',
    'product-installer-patches-real-methods'
)
# In the pre-fix baseline the native no-soul guard still exists, so this case
# must pass there; keep the full 23-case expectation explicit.
$baselineExpectedPasses = @('native-reload-no-soul-no-burst')
if ($Control -eq 'Current') {
    $wolfCases = @(foreach ($flags in 0x30..0x33) {
        foreach ($fatal in @($false, $true)) { 'wolf-pending-ack-' + $flags.ToString('X2') + '-fatal-' + $fatal }
    })
    $cases = if ($WolfAckOnly) { $wolfCases } else { $cases + $wolfCases }
}
$result = [ordered]@{
    issue = 1138; status = 'INCOMPLETE'; control = $Control; sourceHead = $null
    baselineRevision = $BaselineRevision; outputDirectory = $Out
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    nativeUnity = $false; window = 'NOT_USED'; compileSuccess = $false; testExit = $null
    compileOnly = [bool]$CompileOnly
    wolfAckOnly = [bool]$WolfAckOnly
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
    $text = & git -C $project show "${BaselineRevision}:src/$Name" 2>$null
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline product: $Name" }
    return $text -join "`n"
}
function Root([string]$Text, [string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax errors: $Path" }
    return $tree.GetRoot()
}
function Span([string]$Text, [string]$Path, $Node, [string]$Name) {
    $spans.Add([ordered]@{file=$Path;member=$Name;start=$Node.Span.Start;length=$Node.Span.Length;
        line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    return $Text.Substring($Node.Span.Start, $Node.Span.Length)
}
function Members([string]$Text, [string]$Path, [string]$Class, [string[]]$Names) {
    $root = Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and
            ($_.Identifier.ValueText -ceq $Class)
    })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$Class" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0) { throw "Expected one member: $Path/$Class/$name" }
        foreach ($node in $nodes) { if ($seen.Add($node.Span.Start)) { Span $Text $Path $node $name } }
    }
}
function OptionalMembers([string]$Text, [string]$Path, [string]$Class, [string[]]$Names) {
    $root = Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and
            ($_.Identifier.ValueText -ceq $Class)
    })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$Class" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0) { Write-Host "BASELINE MEMBER SKIP $Path/$Class/$name"; continue }
        foreach ($node in $nodes) { if ($seen.Add($node.Span.Start)) { Span $Text $Path $node $name } }
    }
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    $null = & git -C $project cat-file -e "${BaselineRevision}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline commit: $BaselineRevision" }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $productFiles = [ordered]@{
        'EtgMultiplayerCombat.cs' = @('MsgEnemyHit', 'MsgEnemyHitAck', 'pendingEnemyHits',
            'nextHitSequence', 'applyingHitSlot', 'enemyHitsApplied', 'PendingEnemyHit',
            'BeforeEnemyDamage', 'TryFindEnemy', 'QueueEnemyHit', 'BuildHitAck', 'HandleEnemyHitAck')
        'EtgMultiplayerActiveEffects.cs' = @('LifeOrbHitAckPrefix', 'ConfirmLifeOrbHit',
            'LifeOrbAckSeen', 'LifeOrbDealtHandler', 'lifeOrbConfirmDelivered', 'lifeOrbConfirmDedup',
            'lifeOrbConfirmMissed', 'lifeOrbAckRing', 'lifeOrbAckCursor', 'lifeOrbA2aUnavailable',
            'lifeOrbHookLogs', 'lifeOrbDealtHandler', 'lifeOrbDealtHandlerResolved')
        'EtgMultiplayerPlayerLifeOrbBurst.cs' = @('EnemyHitNativePlayerLifeOrbBurst',
            'InstallPlayerLifeOrbBurstHooks', 'PlayerLifeOrbBurstTranspiler',
            'PlayerLifeOrbBurstEnemyAction', 'ApplyPlayerLifeOrbBurstDamage')
        'EtgMultiplayerEnemyReplicaLifecycle.cs' = @('IsNetworkEnemyReplica')
        'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    }
    if ($Control -eq 'Current') {
        $productFiles['EtgMultiplayerCombat.cs'] += 'applyingEffectAttributionSlot'
        $productFiles['EtgMultiplayerSwordDamage.cs'] = @('EnemyHitNativePlayerSword')
        $productFiles['EtgMultiplayerRollDamage.cs'] = @('EnemyHitNativePlayerRoll', 'EnemyHitNativePlayerFrozenRoll')
        $productFiles['EtgMultiplayerPlayerExplosionDamage.cs'] = @('EnemyHitNativePlayerExplosion')
        foreach ($file in $productFiles.Keys) {
            $text = Product $file
            $memberText = Members $text "src/$file" 'EtgMultiplayerPlugin' $productFiles[$file]
            foreach ($piece in $memberText) { $pieces.Add($piece) }
        }
    } else {
        # The pre-fix baseline has no LifeOrb burst file at all; only the shared
        # combat/effects members exist, and the fixture's optional accessors report
        # the missing feature instead of inventing one.
        foreach ($file in @('EtgMultiplayerCombat.cs', 'EtgMultiplayerActiveEffects.cs',
                'EtgMultiplayerEnemyReplicaLifecycle.cs',
                'EtgMultiplayerIdentity.cs')) {
            $text = Product $file
            $memberText = OptionalMembers $text "src/$file" 'EtgMultiplayerPlugin' $productFiles[$file]
            foreach ($piece in $memberText) { $pieces.Add($piece) }
        }
    }
    $sources = @()
    if ($Control -eq 'Current') {
        $sources += Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'
        $result.boundary += ' Devolver, freeze and Wolf hit dependencies are non-applicable stubs; EnemyHitWolf, HoldWolfHit and InstallWolfHitHooks come from NonFreezeHitStubs. EnemyHitNativePlayerExplosion is extracted only for QueueEnemyHit compilation. Wolf ACK cases change only the flags byte of a real ordinary pending request, then execute the actual LifeOrbHitAckPrefix, ConfirmLifeOrbHit, BuildHitAck, HandleEnemyHitAck and native LifeOrb handler. Envelope and Unity boundaries remain fixtures. No Wolf producer, damage, debuff, packet admission or source mapping coverage.'
    }
    $sources += Generated 'ProductMembers.cs' ('using System; using System.Collections.Generic;' +
        'using System.Globalization; using System.Reflection; using System.Reflection.Emit;' +
        'using Dungeonator; using HarmonyLib; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }')
    $sources += Generated 'PlayerLifeOrbBurstStubs.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerLifeOrbBurstStubs.cs')))
    $sources += Generated 'PlayerLifeOrbBurstTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerLifeOrbBurstTests.cs')))
    $nativePath = Join-Path $NativeRoot 'LifeOrbGunModifier.cs'
    $nativeText = [IO.File]::ReadAllText($nativePath)
    $nativeMembers = Members $nativeText $nativePath 'LifeOrbGunModifier' @(
        'damageFraction', 'OverheadVFX', 'OnKilledEnemyVFX', 'OnBurstGunVFX', 'OnBurstDamageVFX',
        'm_overheadVFXInstance', 'm_gun', 'm_connected', 'm_lastOwner', 'm_lastTargetDamaged',
        'm_totalDamageDealtToLastTarget', 'm_storedSoulDamage', 'm_isDealingBurstDamage',
        'HandleReloadPressed', 'OnDisable', 'ClearSoul', 'ProcessEnemy', 'Update', 'HandlePlayerDealtDamage')
    $sources += Generated 'NativeLifeOrbGunModifier.cs' (
        'using System; using UnityEngine;' + 'public class LifeOrbGunModifier : MonoBehaviour {' +
        ($nativeMembers -join "`n") + '}')
    $libraries = @()
    foreach ($file in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $file; $owned.Add($path)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $path
        $libraries += $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $symbols = if ($Control -eq 'Current') { @('LIFEORB_BURST_1138') } else { @() }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2).WithPreprocessorSymbols($symbols)
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') |
        ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('PlayerLifeOrbBurstTests')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        'LifeOrbBurstFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'LifeOrbBurstFixture.exe'; $owned.Add($exe)
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'),
        [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioural negative control.' }
    if ($CompileOnly) { $result.status = 'COMPILED_BEHAVIOR_NOT_RUN' }
    else {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $Out
    if ($WolfAckOnly) { $start.Arguments = "--wolf-ack-only" }
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $stdout = $stderr = $null
    try {
        if (-not $process.Start()) { throw 'Fixture process did not start.' }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out; not a negative control.'
        }
        $result.testExit = $process.ExitCode
    } finally {
        if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
        $process.Dispose()
    }
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    $summary = @($lines | Where-Object { $_ -match '^LIFEORB_BURST ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch
        '^LIFEORB_BURST cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
        throw 'Missing complete fixture summary.'
    }
    $counts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
    $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    if ($counts[0] -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object) -CaseSensitive).Count -ne 0 -or
        @($actualCases | Sort-Object -Unique).Count -ne $cases.Count -or
        $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count -or
        $counts[2] -ne 0) {
        throw 'Incomplete cases or unexpected runtime error; not a negative control.'
    }
    if ($Control -eq 'Baseline') {
        if ($result.testExit -eq 0) { throw 'Baseline unexpectedly passed.' }
        $failedNames = @($outcomes | Where-Object { $_ -match '^FAIL ' } |
            ForEach-Object { ($_ -split ' ', 3)[1] })
        $actualSet = @($failedNames | Sort-Object -CaseSensitive)
        $expectedSet = @($baselineExpectedFailures | Sort-Object -CaseSensitive)
        if (@(Compare-Object $expectedSet $actualSet -CaseSensitive).Count -ne 0 -or
            $actualSet.Count -ne $expectedSet.Count) {
            throw "Baseline failure set differs from the documented pre-fix gap: $($failedNames -join ', ')"
        }
        $passedNames = @($outcomes | Where-Object { $_ -match '^PASS ' } |
            ForEach-Object { ($_ -split ' ', 3)[1] })
        $expectedPassSet = @($baselineExpectedPasses | Sort-Object -CaseSensitive)
        $actualPassSet = @($passedNames | Sort-Object -CaseSensitive)
        if (@(Compare-Object $expectedPassSet $actualPassSet -CaseSensitive).Count -ne 0 -or
            $actualPassSet.Count -ne $expectedPassSet.Count -or
            $expectedSet.Count + $expectedPassSet.Count -ne $cases.Count) {
            throw "Baseline pass set differs from the documented expectation: $($passedNames -join ', ')"
        }
        $result.baselineExpectedFailures = $baselineExpectedFailures
        $result.baselineActualFailures = $failedNames
        $result.baselineExpectedPasses = $baselineExpectedPasses
        $result.baselineActualPasses = $passedNames
        $result.status = 'EXPECTED_PRODUCT_GAP'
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
if ($failed) { throw 'LifeOrb burst fixture execution failed; inspect retained result/logs.' }
