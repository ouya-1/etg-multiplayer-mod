#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = Split-Path -Parent $PSScriptRoot
$baseline = '94188764b72726a9d4df7cff355286a4b2a16c35'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct TEMP child.'
}
function PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $($ancestor.FullName)" }
        $ancestor = $ancestor.Parent
    }
}
PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @('host-ordinary', 'host-boss', 'host-lethal', 'foreign-environment', 'effect-contexts',
    'existing-attribution', 'nested-knives', 'nested-other-scope', 'exception-restore', 'nested-exception',
    'zero-applied', 'offline', 'session-disabled', 'non-host', 'foreign-owner', 'null-owner', 'manager-missing',
    'plugin-missing', 'client-local', 'client-boss', 'client-foreign', 'client-null', 'client-disabled',
    'source-string-only', 'remote-hit-priority', 'settlement-gate')
$expectedFailures = @(
    'FAIL host-ordinary | host damage and room share missing',
    'FAIL host-boss | host damage and room share missing',
    'FAIL host-lethal | host lethal identity missing',
    'FAIL foreign-environment | environment stole local knife credit',
    'FAIL effect-contexts | effect context stole local knife credit',
    'FAIL existing-attribution | outer attribution stole local knife credit',
    'FAIL nested-knives | nested knife scope was not restored',
    'FAIL nested-other-scope | nested knife scope was not restored',
    'FAIL exception-restore | throwing knife did not enter owner scope',
    'FAIL nested-exception | throwing knife did not enter owner scope')
$result = [ordered]@{
    issue = 1333; status = 'INCOMPLETE'; control = $Control; baseline = $baseline
    sourceHead = (& git -C $project rev-parse HEAD); outputDirectory = $Out
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    compileOnly = [bool]$CompileOnly; compileSuccess = $false; testExit = $null
    nativeUnity = $false; window = 'NOT_USED'; expectedBaselineFailures = $expectedFailures
    boundary = 'Real knife installer/transpiler/native HandleCollision and product damage prefix/postfix, queue, identity lookup, run/room/death accounting. CLR health sink, Unity identity/room, transport and connection models. No game, native physics, full plugin build or independent acceptance.'
    failures = @(); errors = @(); cleanup = 'NOT_ATTEMPTED'
}
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Product([string]$File) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$File")) }
    $lines = & git -C $project show "${baseline}:src/$File"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline source: $File" }
    return $lines -join "`n"
}
function SelectMembers([string]$File, [string]$Class, [string[]]$Names) {
    $text = [IO.File]::ReadAllText($File)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    foreach ($name in $Names) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            if ($_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]) {
                $parentName = $_.Parent.Name.ToString()
            } else { $parentName = [string]$_.Parent.Identifier.ValueText }
            if ($parentName -cne $Class) { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { return $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one $Class.$name in $File" }
        $node = $nodes[0]
        $spans.Add([ordered]@{ source = $File; member = $name; firstLine = $node.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
        $text.Substring($node.Span.Start, $node.Span.Length)
    }
}
$selections = [ordered]@{
    'EtgMultiplayerCombat.cs' = @('MsgEnemyHit', 'pendingEnemyHits', 'pendingEnemyHitsDroppedNoSession',
        'nextHitSequence', 'applyingHitSlot', 'applyingEffectAttributionSlot', 'hostAttributionSlot',
        'hostAttributionTotal', 'hostAttributionLast', 'damagePostfixCalls', 'damagePostfixLastSeen',
        'applyingEffectSlot', 'effectCauseSlot', 'effectCauseUntil', 'effectAttributedDamage',
        'effectAttributedDamageEvents', 'worldUnknownDamage', 'worldUnknownDamageEvents', 'statsRevision',
        'statsTimer', 'enemyHitsReported', 'PendingEnemyHit', 'DamageObservation', 'NetworkDamagePrefix',
        'NetworkDamagePostfix', 'BeforeEnemyDamage', 'TryFindEnemy', 'QueueEnemyHit',
        'runStats', 'participantHistory', 'statsSlotOwners', 'statsRetainedRecords', 'statsInheritanceBlocked',
        'statsRetiredDirty', 'PlayerRunStats', 'GetRunStats', 'RetireParticipantStats', 'CloneRunStats',
        'RoomLedgerShare', 'RoomLedgerEntry', 'roomLedger', 'roomLedgerOrder', 'roomLedgerEvents',
        'RoomLedgerKey', 'RoomLedgerFor', 'RecordRoomHit', 'RoomShareFor', 'RoomShareHash', 'NoteEnemyDeathCredit',
        'FindRecordedParticipant', 'recordedRoomDeathBodies', 'recordedRoomDeathFloor', 'RecordEnemyRoomDeath', 'RecordRoomKill')
    'EtgMultiplayerBlanks.cs' = @('environmentActorSlot', 'environmentActorExpiresAt', 'EnvironmentAttributionSlot')
    'EtgMultiplayerIdentity.cs' = @('ParticipantForSlot')
    'EtgMultiplayerMod.cs' = @('Magic')
}
$failed = $false
try {
    if ($Control -eq 'Current') {
        $selections['EtgMultiplayerCombat.cs'] += 'MarkStatsBroadcastDirty'
        $selections['EtgMultiplayerShadowPlayer.cs'] = @('ShadowPlayerSuppressesDamage', 'ShadowPlayerActorName',
            'shadowPlayerSet', 'shadowActionDepth', 'shadowEffectDepth', 'IsShadowPlayer')
        $selections['EtgMultiplayerEnvironment.cs'] = @('ShouldSuppressTrapDamageForRescue')
        $selections['EtgMultiplayerSwordDamage.cs'] = @('EnemyHitNativePlayerSword')
        $selections['EtgMultiplayerRollDamage.cs'] = @('EnemyHitNativePlayerRoll', 'EnemyHitNativePlayerFrozenRoll')
        $selections['EtgMultiplayerPlayerExplosionDamage.cs'] = @('EnemyHitNativePlayerExplosion')
        $selections['EtgMultiplayerPlayerOrbitalDamage.cs'] = @('EnemyHitNativeBlueGuon')
    }
    $null = & git -C $project cat-file -e "${baseline}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw 'Missing true baseline commit.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
    $sources = [Collections.Generic.List[string]]::new()
    if ($Control -eq 'Current') {
        $sources.Add((Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'))
        $sources.Add((Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'))
        $sources.Add((Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'))
        $result.boundary += ' Devolver and freeze hit dependencies are non-applicable stubs; no Devolver or freeze authority coverage. Production shadow/rescue guards and stats deadline run against enemy targets; player trap rescue proximity is outside the fixture.'
    }
    foreach ($file in $selections.Keys) {
        $null = Generated $file (Product $file)
        $output = Join-Path $Out ('Members-' + $file)
        $generated.Add($output); $generated.Add("$output.identity.json")
        & (Join-Path $project 'tools/extract_product_members.ps1') -Source $Out -Out $output -Members @{
            $file = $selections[$file]
        } -Usings @('System.Globalization', 'Dungeonator')
        $extracted = Get-Content -LiteralPath "$output.identity.json" -Raw | ConvertFrom-Json
        foreach ($member in $extracted.members) {
            $spans.Add([ordered]@{ source = "src/$file"; member = $member.member; firstLine = $member.firstLine })
        }
        $sources.Add($output)
    }
    $sources.Add((Generated 'KnifeProduct.cs' (Product 'EtgMultiplayerKnifeDamage.cs')))
    $native = SelectMembers (Join-Path $NativeRoot 'KnifeShieldEffect.cs') 'KnifeShieldEffect' @(
        'knifeDamage', 'remainingHealth', 'deathVFX', 'm_lightknife', 'm_player', 'm_knives', 'HandleCollision', 'DestroyKnife')
    $sources.Add((Generated 'NativeCollision.cs' ('using System; using UnityEngine; public partial class KnifeShieldEffect : BraveBehaviour {' + ($native -join "`n") + '}')))
    $shared = Join-Path $PSScriptRoot 'KnifeDamageStubs.cs'
    $unity = SelectMembers $shared 'UnityEngine' @('Object', 'Component', 'MonoBehaviour', 'Transform',
        'GameObject', 'Vector2', 'Vector3', 'Quaternion', 'Mathf', 'Time')
    $types = SelectMembers $shared '' @('BraveBehaviour', 'GameActor', 'PlayerStats', 'Gun', 'PunchoutGunController',
        'Projectile', 'PixelCollider', 'CollisionData', 'PhysicsEngine', 'SpeculativeRigidbody',
        'CoreDamageTypes', 'GameManager', 'tk2dSprite', 'tk2dSpriteAnimator', 'StringTableManager')
    $sources.Add((Join-Path $NativeRoot 'DamageCategory.cs'))
    $sources.Add((Generated 'SharedModel.cs' ('using System; using System.Collections.Generic; using UnityEngine;' +
        'namespace UnityEngine {' + ($unity -join "`n") + '}' + ($types -join "`n"))))
    $sources.Add((Join-Path $PSScriptRoot 'KnifeAttributionModel.cs'))
    $sources.Add((Join-Path $PSScriptRoot 'KnifeAttributionTests.cs'))
    $libraries = foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $target = Join-Path $Out $name
        $generated.Add($target)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $target
        $target
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($path in (@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $null, $path, [Text.Encoding]::UTF8))
    }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('KnifeAttribution', $trees.ToArray(), $references.ToArray(), $options)
    $exe = Join-Path $Out 'KnifeAttribution.exe'; $generated.Add($exe)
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
        $stdout = $stderr = $null
        try {
            if (-not $process.Start()) { throw 'Fixture did not start.' }
            $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(60000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
            $result.testExit = $process.ExitCode
        } finally {
            if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
            if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
            $process.Dispose()
        }
        $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $summary = @($lines | Where-Object { $_ -match '^KNIFE_ATTRIBUTION ' })
        if ($summary.Count -ne 1 -or $summary[0] -notmatch '^KNIFE_ATTRIBUTION cases=(\d+) failures=(\d+) errors=(\d+)$') { throw 'Missing complete fixture summary.' }
        $counts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $actual = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
        $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
        $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
        if ($counts[0] -ne $cases.Count -or $actual.Count -ne $cases.Count -or
            @(Compare-Object ($actual | Sort-Object) ($cases | Sort-Object) -CaseSensitive).Count -or
            @($actual | Sort-Object -Unique).Count -ne $cases.Count -or $counts[1] -ne $result.failures.Count -or
            $counts[2] -ne 0 -or $result.errors.Count -ne 0) { throw 'Incomplete cases or unexpected runtime error.' }
        if ($Control -eq 'Baseline') {
            if ($result.testExit -ne 1 -or @(Compare-Object ($expectedFailures | Sort-Object) ($result.failures | Sort-Object) -CaseSensitive).Count) {
                throw 'True baseline did not produce the exact specified behavioral failures.'
            }
            $result.status = 'EXPECTED_BASELINE_REGRESSION'
        } else {
            if ($result.testExit -ne 0 -or $result.failures.Count) { throw 'Current behavior failed.' }
            $result.status = 'PASS_OFFLINE_NOT_NATIVE'
        }
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    try {
        PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Output owner changed.' }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($Out + '\', [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'Output still has a running consumer.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $Out) { throw 'Generated path escaped output.' }
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated file changed kind.' }
            if ((Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Generated file owner changed.' }
            Remove-Item -LiteralPath $path
        }
        $result.cleanup = 'Removed generated source, extractor sidecars, executable and dependency copies; retained logs, source spans and result.'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Knife attribution fixture failed; inspect retained logs.' }
