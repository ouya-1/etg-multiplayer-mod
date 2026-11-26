#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline', 'BossSourceBaseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [string]$ModRevision = '',
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$baseline = '94188764b72726a9d4df7cff355286a4b2a16c35'
$bossSourceBaseline = '1faed80b77b7344764b598fc571f7ab21e983a5b'
$productBaseline = if ($Control -eq 'BossSourceBaseline') { $bossSourceBaseline } else { $baseline }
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
$cases = @('installer', 'default-inline', 'default-deferred', 'override-inline', 'override-deferred',
    'nonpositive-override', 'boss-inline', 'boss-deferred', 'single-random-selection', 'switch-gun',
    'retry-inline', 'retry-deferred', 'zero-and-fatal', 'zero-native-force', 'absent-knockback',
    'host-native', 'offline-native', 'ordinary-after-sword', 'legacy-flags', 'session-disabled',
    'complete-packet-shape', 'nonfinite-force-inline', 'nonfinite-force-deferred', 'negative-native-force')
$sourceCases = @('native-source-boss-default-inline', 'native-source-boss-default-deferred',
    'native-source-boss-override-inline', 'native-source-boss-override-deferred',
    'nonprimary-source-boss-inline', 'nonprimary-source-boss-deferred')
$cases += $sourceCases + @('ordinary-native-source-boss')
$expectedFailures = @('FAIL installer | sword installer is absent',
    'FAIL complete-packet-shape | real IsCompletePacket accepted a short sword packet',
    'FAIL nonfinite-force-inline | nonfinite sword force reached host damage or queue',
    'FAIL nonfinite-force-deferred | nonfinite sword force reached host damage or queue')
foreach ($name in @('default-inline', 'default-deferred', 'override-inline', 'override-deferred',
    'nonpositive-override', 'boss-inline', 'boss-deferred', 'single-random-selection', 'switch-gun', 'zero-native-force', 'negative-native-force')) {
    $expectedFailures += "FAIL $name | sword force payload missing"
}
foreach ($name in @('retry-inline', 'retry-deferred', 'zero-and-fatal')) {
    $expectedFailures += "FAIL $name | host sword knockback missing or changed"
}
$expectedSourceFailures = @($sourceCases | ForEach-Object { "FAIL $_ | Boss source host/client health mismatch" })
$expectedNewLegacyFailures = @($sourceCases[0..3] | ForEach-Object { "FAIL $_ | sword force payload missing" }) +
    @($sourceCases[4..5] | ForEach-Object { "FAIL $_ | sword did not queue one damage request" })
$result = [ordered]@{
    issue = 1329; status = 'INCOMPLETE'; control = $Control; sourceHead = $null; baseline = $baseline
    bossSourceBaseline = $bossSourceBaseline; productBaseline = $(if ($Control -eq 'Current') { $null } else { $productBaseline })
    outputDirectory = $Out; compileOnly = [bool]$CompileOnly; compileSuccess = $false; testExit = $null
    sourceMode = $(if ($Control -ne 'Current') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    modSource = $null
    nativeActorName = $null
    nativeUnity = $false; window = 'NOT_USED'
    boundary = 'Verbatim PlayerController.Start ActorName assignment only (not full Awake or Start), Gun.DealSwordDamageToEnemy, m_owner, CurrentOwner and native HealthHaver Boss multiplier branch; actual Harmony sword installer, NetworkDamagePrefix, BeforeEnemyDamage, QueueEnemyHit, HandleEnemyHit, deferred drain, retry and ACK. IsCompletePacket initial boundary and MsgEnemyHit section are extracted verbatim from the selected Mod source; unrelated packet cases are excluded. Projectile selection, health sink, knockback sink, Unity and transport are CLR models. Explicit primaryplayer aliases retain old positive controls; fixture-other-sword-owner is synthetic, not a reachable native secondaryplayer claim. Mod installer wiring is not exercised. No game, physical knockback, full plugin build or independent acceptance.'
    baselineAdaptation = 'Fixed 94188764 product members; same native input and models. Missing sword installer is skipped and asserted absent. No candidate implementation transplanted into baseline.'
    bossSourceBaselineAdaptation = 'Fixed 1faed80b product including its sword installer; same native input and models. Exact six source health mismatches required; all old cases and ordinary flag zero must pass. No current Combat patch transplanted into baseline.'
    cases = $cases; expectedBaselineFailures = $expectedFailures; expectedNewLegacyFailures = $expectedNewLegacyFailures
    expectedBossSourceFailures = $expectedSourceFailures; commands = @()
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
    if ($Name -eq 'EtgMultiplayerMod.cs' -and $Control -eq 'Current' -and $ModRevision) {
        $text = & git -C $project show "$($result.modSource):src/$Name"
        if ($LASTEXITCODE -ne 0) { throw "Missing selected Mod source: $($result.modSource)" }
        return $text -join "`n"
    }
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $text = & git -C $project show "${productBaseline}:src/$Name"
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
    'EtgMultiplayerKnifeDamage.cs' = @('EnemyHitNativePlayerKnife')
}
if ($Control -eq 'Current') {
    $selections['EtgMultiplayerRollDamage.cs'] = @('EnemyHitNativePlayerRoll', 'EnemyHitNativePlayerFrozenRoll', 'ApplyRemoteEnemyDamage')
    $selections['EtgMultiplayerPlayerOrbitalDamage.cs'] = @('EnemyHitNativeBlueGuon')
    $selections['EtgMultiplayerBlackHoleAuthority.cs'] = @('EnemyHitBlackHoleNova')
    $selections['EtgMultiplayerInstantSingle.cs'] = @('EnemyHitInstantSingle')
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    $result.modSource = if ($Control -ne 'Current') { $productBaseline } else { 'CURRENT_WORKTREE_FILES' }
    if ($Control -eq 'Current' -and $ModRevision) {
        $result.modSource = & git -C $project rev-parse --verify "${ModRevision}^{commit}"
        if ($LASTEXITCODE -ne 0) { throw "Cannot resolve ModRevision: $ModRevision" }
    }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $pieces = foreach ($file in $selections.Keys) {
        Members (Product $file) "src/$file" 'EtgMultiplayerPlugin' $selections[$file]
    }
    $mod = Product 'EtgMultiplayerMod.cs'
    $modPath = "src/EtgMultiplayerMod.cs@$($result.modSource)"
    $complete = @((Root $mod $modPath).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'IsCompletePacket'
    })
    if ($complete.Count -ne 1) { throw 'Expected one real IsCompletePacket method.' }
    $validation = @($complete[0].Body.Statements[1].Sections | Where-Object {
        @($_.Labels | Where-Object { $_.ToString() -ceq 'case MsgEnemyHit:' }).Count -eq 1
    })
    if ($validation.Count -ne 1) { throw 'Expected real IsCompletePacket MsgEnemyHit section.' }
    $pieces += 'private static bool IsCompletePacket(byte[] data) {' +
        (Span $mod $modPath $complete[0].Body.Statements[0] 'IsCompletePacket-entry') +
        'switch(data[4]) {' + (Span $mod $modPath $validation[0] 'IsCompletePacket-MsgEnemyHit') +
        'default: throw new NotSupportedException("Packet outside sword fixture scope."); } }'
    $sources = @()
    if ($Control -eq 'Current') {
        $sources += Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'
        $result.boundary += ' Devolver, freeze, explosion-freeze and Wolf hit dependencies are non-applicable stubs; complete-packet-shape retains ordinary 32-byte 0x04 and excludes extended explosion-freeze, Devolver flags 0x28-0x2B, freeze flags 0x2C-0x2F and Wolf flags 0x30-0x33; no status or Wolf authority coverage.'
    }
    $sources += Generated 'CombatMembers.cs' ('using System; using System.Collections.Generic; using System.Globalization; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }') 'Verbatim product members'
    $sources += Generated 'ProjectileWire.cs' (Product 'EtgMultiplayerProjectileWire.cs') 'Product scalar writer dependency'
    if ($Control -ne 'Baseline') {
        $sources += Generated 'SwordProduct.cs' (Product 'EtgMultiplayerSwordDamage.cs') 'Complete candidate sword product'
    }
    foreach ($name in @('SwordDamageStubs.cs', 'SwordDamageFixture.cs')) {
        $sources += Generated $name ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))) 'Fixture model and scenarios'
    }
    $nativePath = Join-Path $NativeRoot 'PlayerController.cs'
    $native = [IO.File]::ReadAllText($nativePath)
    $startMethod = @((Root $native $nativePath).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'Start' -and $_.Parent.Identifier.ValueText -ceq 'PlayerController'
    })
    if ($startMethod.Count -ne 1) { throw 'Expected one native PlayerController.Start.' }
    $assignment = @($startMethod[0].Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
            $_.Expression.Left.ToString() -ceq 'ActorName'
    })
    if ($assignment.Count -ne 1) { throw 'Expected one native Start ActorName assignment.' }
    $result.nativeActorName = $assignment[0].Expression.Right.Token.ValueText
    $sources += Generated 'NativePlayerActorName.cs' ('public partial class PlayerController { private void InitializeNativeActorName() {' +
        (Span $native $nativePath $assignment[0] 'PlayerController.Start-ActorName-assignment') + '} }') 'Verbatim native Start ActorName assignment only'
    $nativePath = Join-Path $NativeRoot 'Gun.cs'
    $pieces = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'Gun' @('m_owner', 'CurrentOwner', 'DealSwordDamageToEnemy')
    $sources += Generated 'NativeGun.cs' ('using UnityEngine; public partial class Gun {' + ($pieces -join "`n") + '}') 'Verbatim native sword method and owner'
    $nativePath = Join-Path $NativeRoot 'HealthHaver.cs'
    $native = [IO.File]::ReadAllText($nativePath)
    $root = Root $native $nativePath
    $boss = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'IsBoss && !string.IsNullOrEmpty(damageSource)'
    })
    if ($boss.Count -ne 1) { throw 'Expected native Boss source multiplier branch.' }
    $sources += Generated 'NativeBossMultiplier.cs' ('public partial class HealthHaver { private float NativeBossMultiplier(float damage, string damageSource) {' +
        (Span $native $nativePath $boss[0] 'Boss-source-multiplier') + 'return damage;} }') 'Verbatim native Boss multiplier branch; health sink otherwise modeled'
    $libraries = foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $path
        $owned.Add([ordered]@{path=$path;origin=(Join-Path $CoreDirectory $name);
            owner=(Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
        $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    if ($Control -eq 'Current') { $options = $options.WithPreprocessorSymbols([string[]]@('NON_AUTHORITY_HIT_PROTOCOLS')) }
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('SwordDamageFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Generated 'SwordDamageFixture.exe' '' 'Roslyn output'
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
        $result.commands += [ordered]@{program=$exe;timeoutSeconds=60}
        $stdout = $stderr = $null
        try {
            if (-not $process.Start()) { throw 'Fixture process did not start.' }
            $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(60000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
            $result.testExit = $process.ExitCode
        } finally {
            if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
            if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
            $process.Dispose()
        }
        $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $summary = @($lines | Where-Object { $_ -match '^SWORD_DAMAGE ' })
        if ($summary.Count -ne 1 -or $summary[0] -notmatch '^SWORD_DAMAGE cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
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
        if ($Control -ne 'Current') {
            $expected = if ($Control -eq 'Baseline') { $expectedFailures + $expectedNewLegacyFailures } else { $expectedSourceFailures }
            if ($result.testExit -ne 1 -or @(Compare-Object ($expected | Sort-Object) ($result.failures | Sort-Object) -CaseSensitive).Count -ne 0) {
                throw 'Baseline did not produce exact expected failures and passing controls.'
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
if ($failed) { throw 'Sword damage execution or cleanup failed; inspect retained result/logs.' }
