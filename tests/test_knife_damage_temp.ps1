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
$baseline = '1096cf83793d6df10c166e3690106857c580abe6'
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
$owned = [Collections.Generic.List[object]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @('installer', 'ordinary-inline', 'ordinary-deferred', 'light-inline', 'light-deferred',
    'thrown-normal-light', 'two-blades', 'boss-no-extra-multiplier', 'foreign-null-owner', 'host-native',
    'offline-native', 'session-disabled', 'source-string-not-authority', 'native-collision-filters',
    'native-knife-consumption', 'projectile-native-control', 'host-no-extra-gates-inline',
    'host-no-extra-gates-deferred', 'host-source-inline-deferred', 'host-nonnormal', 'deferred-nonnormal-recheck',
    'host-health-floor-controls', 'deferred-health-floor-controls', 'retry-inline', 'retry-deferred',
    'zero-and-fatal-ack', 'ordinary-boss-regression', 'legacy-flags', 'production-packet-validation')
$baselineAssertions = [ordered]@{
    'installer' = 'knife installer is absent'
    'ordinary-inline' = 'local knife did not queue one request'
    'ordinary-deferred' = 'local knife did not queue one request'
    'light-inline' = 'local knife did not queue one request'
    'light-deferred' = 'local knife did not queue one request'
    'thrown-normal-light' = 'local knife did not queue one request'
    'two-blades' = 'local knife did not queue one request'
    'boss-no-extra-multiplier' = 'local knife did not queue one request'
    'host-no-extra-gates-inline' = 'knife host added Gone engagement or body gates'
    'host-no-extra-gates-deferred' = 'valid knife hit was not deferred'
    'host-source-inline-deferred' = 'native knife arguments changed'
    'host-nonnormal' = 'host accepted nonnormal knife enemy'
    'deferred-nonnormal-recheck' = 'deferred knife ignored normal-enemy state'
    'retry-inline' = 'local knife did not queue one request'
    'retry-deferred' = 'local knife did not queue one request'
    'zero-and-fatal-ack' = 'local knife did not queue one request'
}
$result = [ordered]@{
    issue = 1326; status = 'INCOMPLETE'; control = $Control; sourceHead = $null; baseline = $baseline
    outputDirectory = $Out; compileOnly = [bool]$CompileOnly; compileSuccess = $false; testExit = $null
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    nativeUnity = $false; window = 'NOT_USED'; hashChecks = $false
    boundary = 'Verbatim native Initialize, item creation/throw, pre-collision and collision methods; actual Harmony installer/wrapper, NetworkDamagePrefix, BeforeEnemyDamage, QueueEnemyHit, HandleEnemyHit, deferred drain, retry and ACK. CLR Unity, health sink, physics dispatch and transport models. No visual/whole-item replay, actual game, full plugin build or independent acceptance. Mod installer call intentionally left to controller.'
    baselineAdaptation = 'Fixed 1096cf83 product spans; same native spans and model. Absent candidate installer is skipped and asserted missing; no candidate source or constant transplanted into baseline.'
    commands = @(); cases = $cases; expectedBaselineFailures = $baselineAssertions
    failures = @(); errors = @(); cleanup = 'NOT_ATTEMPTED'; error = $null
}
function Generated([string]$Name, [string]$Text, [string]$Origin) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    $owned.Add([ordered]@{path=$path;origin=$Origin;
        owner=(Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
    return $path
}
function Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $text = & git -C $project show "${baseline}:src/$Name"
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
function Members([string]$Text, [string]$Path, [string]$ClassName, [string[]]$Names) {
    $root = Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$ClassName" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $Path/$ClassName/$name" }
        if ($seen.Add($nodes[0].Span.Start)) { Span $Text $Path $nodes[0] $name }
    }
}
$selections = [ordered]@{
    'EtgMultiplayerCombat.cs' = @('MsgEnemyHit', 'MsgEnemyHitAck', 'pendingEnemyHits', 'pendingEnemyHitsDroppedNoSession',
        'hostHitRequestsReceived', 'hostHitUnexplainedLast', 'preHitHealth', 'hostHitEnemyDead', 'hitHistories',
        'nextHitSequence', 'applyingHitSlot', 'applyingEffectAttributionSlot', 'landingRemoteHit', 'applyingEffectSlot', 'effectCauseSlot', 'effectCauseUntil',
        'enemyHitsReported', 'enemyHitsApplied', 'appliedHitOrdinal', 'HostHitsPerFrameInline', 'HostHitQueueCapacity',
        'HostHitQueueCapacityPerConnection', 'deferredHostHitQueues', 'deferredHostHitCount', 'deferredHostHitCursor',
        'hostHitsQueueRejected', 'hostHitsDeferred', 'hostHitsAppliedDeferred', 'hostHitsQueueMax', 'hostHitsInlineOverflow',
        'DeferredHostHitQueue', 'DeferredHitQueueFor', 'DequeueFairHit', 'DeferredHostHit', 'PendingEnemyHit',
        'hostHitBudget', 'HitHistory', 'DamageObservation', 'NetworkDamagePrefix', 'BeforeEnemyDamage', 'TryFindEnemy',
        'QueueEnemyHit', 'HandleEnemyHit', 'DrainDeferredHostHits', 'BuildHitAck', 'HandleEnemyHitAck',
        'TickCombat', 'HostHitsPerFrameDrain', 'statsTimer', 'StatsSnapshotSeconds')
    'EtgMultiplayerMod.cs' = @('Magic', 'PacketSize', 'BuildPacket', 'WritePacketHeader')
    'EtgMultiplayerPlayerExplosionDamage.cs' = @('EnemyHitNativePlayerExplosion')
    'EtgMultiplayerPlayerChainLightningDamage.cs' = @('EnemyHitNativePlayerChainLightning')
    'EtgMultiplayerPlayerLifeOrbBurst.cs' = @('EnemyHitNativePlayerLifeOrbBurst')
    'EtgMultiplayerPlayerInstantEffectDamage.cs' = @('EnemyHitNativePlayerInstantEffect')
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    $null = & git -C $project cat-file -e "${baseline}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw 'Missing fixed true baseline.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $pieces = [Collections.Generic.List[string]]::new()
    if ($Control -eq 'Current') {
        $selections['EtgMultiplayerSwordDamage.cs'] = @('EnemyHitNativePlayerSword')
        $selections['EtgMultiplayerRollDamage.cs'] = @('EnemyHitNativePlayerRoll', 'EnemyHitNativePlayerFrozenRoll', 'ApplyRemoteEnemyDamage')
        $selections['EtgMultiplayerPlayerOrbitalDamage.cs'] = @('EnemyHitNativeBlueGuon')
        $selections['EtgMultiplayerBlackHoleAuthority.cs'] = @('EnemyHitBlackHoleNova')
        $selections['EtgMultiplayerInstantSingle.cs'] = @('EnemyHitInstantSingle')
    }
    foreach ($file in $selections.Keys) {
        foreach ($piece in (Members (Product $file) "src/$file" 'EtgMultiplayerPlugin' $selections[$file])) { $pieces.Add($piece) }
    }
    $mod = Product 'EtgMultiplayerMod.cs'
    $root = Root $mod 'src/EtgMultiplayerMod.cs'
    $validation = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
            @($_.Labels | Where-Object { $_.ToString() -ceq 'case MsgEnemyHit:' }).Count -eq 1
    })
    if ($validation.Count -ne 1) { throw 'Expected one production EnemyHit validation section.' }
    $pieces.Add('private static bool ValidateFixturePacket(byte[] data) { switch (data[4]) {' +
        (Span $mod 'src/EtgMultiplayerMod.cs' $validation[0] 'EnemyHit-validation') + 'default: return false; } }')
    $sources = @()
    if ($Control -eq 'Current') {
        $sources += Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'
        $result.boundary += ' Devolver and freeze hit dependencies are non-applicable stubs; no Devolver or freeze authority coverage.'
    }
    $sources += Generated 'ProductMembers.cs' ('using System; using System.Collections.Generic; using System.Globalization; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }') 'Verbatim selected product members'
    $sources += Generated 'ProjectileWire.cs' (Product 'EtgMultiplayerProjectileWire.cs') 'Complete product scalar writer dependency'
    if ($Control -eq 'Current') {
        $sources += Generated 'KnifeProduct.cs' (Product 'EtgMultiplayerKnifeDamage.cs') 'Complete current knife product; no Mod installer wiring'
    }
    foreach ($name in @('KnifeDamageStubs.cs', 'KnifeDamageFixture.cs')) {
        $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))
        if ($name -eq 'KnifeDamageStubs.cs' -and $Control -eq 'Current') {
            $fixture = $fixture.Replace('public class GameActor : BraveBehaviour {',
                'public class GameActor : BraveBehaviour { public KnockbackDoer knockbackDoer = new KnockbackDoer();')
            $fixture += 'public class KnockbackDoer : UnityEngine.Object { public void ApplyKnockback(UnityEngine.Vector2 direction, float force) { throw new System.InvalidOperationException("Non-sword regression invoked sword knockback."); } }'
        }
        $sources += Generated $name $fixture 'Fixture CLR model and scenarios; current non-sword knockback rejection sink'
    }
    $nativePath = Join-Path $NativeRoot 'KnifeShieldEffect.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'KnifeShieldEffect' @(
        'numKnives', 'knifeDamage', 'circleRadius', 'rotationDegreesPerSecond', 'throwSpeed', 'throwRange',
        'throwRadius', 'radiusChangeDistance', 'remainingHealth', 'deathVFX', 'm_lightknife', 'm_player', 'm_knives',
        'm_currentShieldVelocity', 'IsActive', 'Initialize', 'ThrowShield', 'OnPreCollision', 'HandleCollision', 'DestroyKnife')
    $sources += Generated 'NativeKnifeEffect.cs' ('using System; using UnityEngine; public partial class KnifeShieldEffect : BraveBehaviour {' +
        ($nativeMembers -join "`n") + '}') 'Verbatim native knife initialization and collision/throw methods'
    $nativePath = Join-Path $NativeRoot 'KnifeShieldItem.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'KnifeShieldItem' @(
        'numKnives', 'knifeHealth', 'knifeDamage', 'circleRadius', 'rotationDegreesPerSecond', 'throwSpeed', 'throwRange',
        'throwRadius', 'radiusChangeDistance', 'knifePrefab', 'knifeDeathVFX', 'm_extantEffect', 'm_secondaryEffect',
        'DoEffect', 'CreateEffect', 'DoOnCooldownEffect')
    $sources += Generated 'NativeKnifeItem.cs' ('using UnityEngine; public class KnifeShieldItem : PlayerItem {' +
        ($nativeMembers -join "`n") + '}') 'Verbatim native item creation, TWO_BLADES and cooldown throw'
    $libraries = @()
    foreach ($file in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $file
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $path
        $owned.Add([ordered]@{path=$path;origin=(Join-Path $CoreDirectory $file);
            owner=(Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
        $libraries += $path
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
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('KnifeDamageFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Generated 'KnifeDamageFixture.exe' '' 'Roslyn output'
    $result.commands += [ordered]@{program='Roslyn.Emit';sources=$sources;references=$referencePaths}
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral negative control.' }
    if ($CompileOnly) { $result.status = 'COMPILED_BEHAVIOR_NOT_RUN' }
    else {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
        $result.commands += [ordered]@{program=$exe;timeoutSeconds=$TimeoutSeconds}
        $stdout = $stderr = $null
        try {
            if (-not $process.Start()) { throw 'Fixture process did not start.' }
            $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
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
        $summary = @($lines | Where-Object { $_ -match '^KNIFE_DAMAGE ' })
        if ($summary.Count -ne 1 -or $summary[0] -notmatch '^KNIFE_DAMAGE cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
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
            $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count -or $counts[2] -ne 0) {
            throw 'Incomplete cases or unexpected runtime error; not a negative control.'
        }
        if ($Control -eq 'Baseline') {
            $expected = @($baselineAssertions.Keys | ForEach-Object { 'FAIL ' + $_ + ' | ' + $baselineAssertions[$_] })
            if ($result.testExit -ne 1 -or @(Compare-Object ($expected | Sort-Object) ($result.failures | Sort-Object) -CaseSensitive).Count -ne 0) {
                throw 'Baseline did not produce the exact expected assertion failures and passing controls.'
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
            $processInfo = $_
            $uses = $processInfo.ExecutablePath -and $processInfo.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $uses -and $processInfo.CommandLine) {
                foreach ($generated in $owned) {
                    if ($processInfo.CommandLine.IndexOf($generated.path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses = $true; break }
                }
            }
            $processInfo.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live process consumes generated inputs.' }
        $remove = [Collections.Generic.List[string]]::new()
        foreach ($generated in $owned) {
            $absolute = [IO.Path]::GetFullPath($generated.path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup path escaped output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated input changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $generated.owner) { throw 'Generated input owner changed.' }
            $remove.Add($absolute)
        }
        foreach ($path in $remove) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_EXE_DLL_COPIES; RETAINED_LOGS_SPANS_PROVENANCE_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $owned | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'generated-sources.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    [ordered]@{status=$result.status;control=$Control;compileSuccess=$result.compileSuccess;testExit=$result.testExit;
        failures=$result.failures;errors=$result.errors;error=$result.error;cleanup=$result.cleanup;out=$Out} | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Knife damage execution or cleanup failed; inspect retained result/logs.' }
