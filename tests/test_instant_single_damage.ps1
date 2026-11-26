#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ResourceFile,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$Out,
    [ValidateSet('Current', 'Baseline', 'NoTargets', 'DisabledActor', 'BossMultiply', 'NoForce', 'WrongDamageDirection')]
    [string]$Control = 'Current',
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $Out 'etgm-r18-single-'
$spans = [Collections.Generic.List[object]]::new()
$baseline = 'c8323c85ee3c31c2bedd2147ff21b8cecc36ab4a'
$result = [ordered]@{ status = 'INCOMPLETE'; control = $Control; baseline = $baseline; sourceRoot = $SourceRoot
    nativeUnity = $false; window = 'NOT_USED'; compileSuccess = $false; cleanup = 'NOT_ATTEMPTED'
    resourceFile = [IO.Path]::GetFullPath($ResourceFile); output = $run.Output; failures = @(); errors = @(); mutationMatches = 0 }
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $run.Scratch $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Product([string]$Name) {
    if ($Control -eq 'Baseline') {
        $text = & git -C $SourceRoot show "${baseline}:src/$Name"
        if ($LASTEXITCODE -ne 0) { throw "Missing actual baseline product $Name" }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $SourceRoot "src/$Name"))
}
function Mutate([string]$Text, [string]$Old, [string]$New, [int]$Expected = 1) {
    $siteCount = [regex]::Matches($Text, [regex]::Escape($Old)).Count
    if ($siteCount -ne $Expected) { throw "Expected $Expected $Control mutation sites, got $siteCount." }
    $result.mutationMatches += $siteCount
    return $Text.Replace($Old, $New)
}
try {
    $result.sourceHead = (& git -C $SourceRoot rev-parse HEAD)
    $result.sourceMode = if ($Control -eq 'Baseline') { 'GIT_SHOW_FIXED_BASELINE' } else { 'CURRENT_WORKTREE' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
    $referenceRunner = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'test_player_instant_effect_damage_temp.ps1'))
    $runnerAst = [Management.Automation.Language.Parser]::ParseInput($referenceRunner, [ref]$null, [ref]$null)
    foreach ($name in @('Root', 'Span', 'Find-Class', 'Members')) {
        $node = $runnerAst.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name }, $true)
        if ($null -eq $node) { throw "Missing reference extractor $name" }
        . ([scriptblock]::Create($node.Extent.Text))
    }
    $selection = $runnerAst.Find({ param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -ceq '$selections' }, $true)
    . ([scriptblock]::Create($selection.Extent.Text))
    $selections['EtgMultiplayerCombat.cs'] += 'applyingEffectAttributionSlot'
    $selections['EtgMultiplayerPlayerProjectileTargets.cs'] = @('playerProjectileTargets', 'PlayerProjectileRoomTargets', 'PlayerReplicaRoomTargets')
    $selections['EtgMultiplayerSwordDamage.cs'] = @('EnemyHitNativePlayerSword')
    $selections['EtgMultiplayerKnifeDamage.cs'] = @('EnemyHitNativePlayerKnife')
    $selections['EtgMultiplayerRollDamage.cs'] = @('EnemyHitNativePlayerRoll', 'EnemyHitNativePlayerFrozenRoll', 'ApplyRemoteEnemyDamage')
    $selections['EtgMultiplayerPlayerOrbitalDamage.cs'] = @('EnemyHitNativeBlueGuon')
    $selections['EtgMultiplayerDevolver.cs'] = @('DevolverHit')
    $selections['EtgMultiplayerBlackHoleAuthority.cs'] = @('EnemyHitBlackHoleNova')
    $selections['EtgMultiplayerEnemyReplicaLifecycle.cs'] = @('IsNetworkEnemyReplica')
    $pieces = [Collections.Generic.List[string]]::new()
    foreach ($file in $selections.Keys) {
        foreach ($piece in (Members (Product $file) "src/$file" 'EtgMultiplayerPlugin' $selections[$file])) { $pieces.Add($piece) }
    }
    $mod = Product 'EtgMultiplayerMod.cs'
    $root = Root $mod 'src/EtgMultiplayerMod.cs'
    $method = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsCompletePacket' })
    if ($method.Count -ne 1) { throw 'Expected one actual packet completeness validator.' }
    $enemySection = @($method[0].Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and @($_.Labels | ForEach-Object ToString) -ccontains 'case MsgEnemyHit:'
    })
    if ($enemySection.Count -ne 1) { throw 'Expected one exact MsgEnemyHit validation switch section.' }
    $packetCode = Span $mod 'src/EtgMultiplayerMod.cs' $enemySection[0] 'complete-enemy-hit-validation-section'
    $packetEntry = Span $mod 'src/EtgMultiplayerMod.cs' $method[0].Body.Statements[0] 'packet-validation-entry'
    $sources = [Collections.Generic.List[string]]::new()
    $sources.Add((Generated 'PacketValidation.cs' ('using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { public static bool ValidateFixtureHitPacket(byte[] data) { ' + $packetEntry + ' switch (data[4]) { ' + $packetCode + ' default: throw new NotSupportedException("Only enemy-hit packet validation is in scope."); } } } }')))
    $combat = Product 'EtgMultiplayerCombat.cs'
    $combatRoot = Root $combat 'src/EtgMultiplayerCombat.cs'
    $tick = @($combatRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickCombat' })
    $retry = @($tick[0].Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'pendingEnemyHits.Count > 0' })
    if ($retry.Count -ne 1) { throw 'Expected actual pending-hit retry block.' }
    $pieces.Add('private void RetryFixtureHits() { ' + (Span $combat 'src/EtgMultiplayerCombat.cs' $retry[0] 'actual-client-retry-block') + ' }')
    $ack = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgEnemyHitAck' })
    if ($ack.Count -ne 1) { throw 'Expected actual ACK dispatch block.' }
    $pieces.Add('private void ReceiveFixtureAck(byte[] data) ' + (Span $mod 'src/EtgMultiplayerMod.cs' $ack[0].Statement 'ACK-dispatch-body'))
    $instantText = Product 'EtgMultiplayerPlayerInstantEffectDamage.cs'
    foreach ($piece in (Members $instantText 'src/EtgMultiplayerPlayerInstantEffectDamage.cs' 'EtgMultiplayerPlugin' @('EnemyHitNativePlayerInstantEffect'))) { $pieces.Add($piece) }
    $productMembers = 'using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using System.Reflection.Emit; using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }'
    if ($Control -eq 'NoTargets') { $productMembers = Mutate $productMembers 'return plugin.PlayerReplicaRoomTargets(room, plugin.playerProjectileTargets);' 'return room.GetActiveEnemies(type);' }
    if ($Control -eq 'BossMultiply') {
        $old = 'if ((nativePlayerDamageFlags == 0 || (nativePlayerDamageFlags == EnemyHitNativePlayerSword'
        $productMembers = Mutate $productMembers $old 'if ((nativePlayerDamageFlags == 0 || nativePlayerDamageFlags == 0x3C || (nativePlayerDamageFlags == EnemyHitNativePlayerSword'
    }
    if ($Control -eq 'WrongDamageDirection') {
        $productMembers = Mutate $productMembers 'nativeInstantSingle ? Vector2.zero : direction' 'direction'
        $productMembers = Mutate $productMembers 'nativeInstantSingle ? Vector2.zero : hit.direction' 'hit.direction'
    }
    $sources.Add((Generated 'ProductMembers.cs' $productMembers))
    foreach ($name in @('EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerSampleHistory.cs', 'EtgMultiplayerEnemyGunPoseWire.cs')) { $sources.Add((Generated $name (Product $name))) }
    $markerText = Product 'EtgMultiplayerEnemyReplicaLifecycle.cs'
    $marker = Find-Class $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' 'NetworkEnemyReplica'
    $sources.Add((Generated 'ReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer {' + (Span $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' $marker 'NetworkEnemyReplica') + '}')))
    $singlePath = Join-Path $SourceRoot 'src/EtgMultiplayerInstantSingle.cs'
    if ($Control -ne 'Baseline') {
        $single = [IO.File]::ReadAllText($singlePath)
        $calls = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'InstallInstantSingleHooks' })
        if ($calls.Count -ne 1) { throw 'Expected actual Mod installation entry.' }
        $null = Span $mod 'src/EtgMultiplayerMod.cs' $calls[0] 'single-hook-install-call'
        if ($Control -eq 'DisabledActor') { $single = Mutate $single 'return actor.gameObject.activeInHierarchy;' 'return actor.isActiveAndEnabled;' }
        if ($Control -eq 'NoForce') { $single = Mutate $single 'source.baseData.force * knockback.deathMultiplier : 0f' '0f : 0f' }
        $spans.Add([ordered]@{file=$singlePath;member='COMPLETE_FILE';control=$Control})
        $sources.Add((Generated 'SingleProduct.cs' $single))
    }
    $stubPath = Join-Path $SourceRoot 'tests/PlayerExplosionDamageStubs.cs'
    $stubs = [IO.File]::ReadAllText($stubPath)
    $projectile = Find-Class $stubs $stubPath 'Projectile'
    $remove = @($projectile.Members | Where-Object { $_.Identifier.ValueText -ceq 'DieInAir' -or ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'ModifiedDamage') })
    foreach ($node in ($remove | Sort-Object { $_.Span.Start } -Descending)) { $stubs = $stubs.Remove($node.Span.Start, $node.Span.Length) }
    $knockbackType = Find-Class $stubs $stubPath 'KnockbackDoer'
    $knockbackMethod = @($knockbackType.Members | Where-Object { $_.Identifier.ValueText -ceq 'ApplyKnockback' })
    if ($knockbackMethod.Count -ne 1) { throw 'Expected the shared knockback sink.' }
    $stubs = $stubs.Remove($knockbackMethod[0].Span.Start, $knockbackMethod[0].Span.Length)
    foreach ($name in @('Mathf', 'RoomHandler', 'AIActor', 'Projectile', 'Dungeon', 'Vector2', 'GameActor', 'PlayerController', 'SpeculativeRigidbody', 'KnockbackDoer', 'StickyFrictionManager', 'BraveMathCollege', 'Random')) {
        $stubs = [regex]::Replace($stubs, ('public (static )?(class|struct) ' + $name + '\b'), 'public $1partial $2 ' + $name)
    }
    $stubs = $stubs.Replace('public class MonoBehaviour : Component', 'public class MonoBehaviour : Behaviour')
    $stubs = $stubs.Replace('public class MonoBehaviour : Behaviour', 'public class Behaviour : Component { public bool enabled = true; public bool isActiveAndEnabled { get { return enabled && gameObject.activeInHierarchy; } } } public class MonoBehaviour : Behaviour')
    $monoType = Find-Class $stubs $stubPath 'MonoBehaviour'
    foreach ($node in @($monoType.Members | Where-Object { $_.Identifier.ValueText -ceq 'isActiveAndEnabled' -or ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'enabled') } | Sort-Object { $_.Span.Start } -Descending)) { $stubs = $stubs.Remove($node.Span.Start, $node.Span.Length) }
    $sources.Add((Generated 'SharedModel.cs' $stubs))
    $referencePath = Join-Path $PSScriptRoot 'PlayerInstantEffectDamageFixture.cs'
    $reference = [IO.File]::ReadAllText($referencePath)
    $reuse = Members $reference $referencePath 'EtgMultiplayerPlugin' @('FixtureAssertion', 'Pair', 'Require', 'Near', 'Actor', 'Cell', 'Setup', 'Deliver', 'Ack')
    $reuseText = $reuse -join "`n"
    $setupEntry = 'pair.client.enemyStates.Add(1, pair.replica); pair.host.enemyStates.Add(1, pair.authority);'
    $result.setupRoomEntryMatches = [regex]::Matches($reuseText, [regex]::Escape($setupEntry)).Count
    if ($result.setupRoomEntryMatches -ne 1) { throw 'Expected one reused Pair setup registration.' }
    $reuseText = $reuseText.Replace($setupEntry, $setupEntry + ' FixtureVectors.Room.activeEnemies.Add(replica);')
    $sources.Add((Generated 'PairFragments.cs' ('using System; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $reuseText + '} }')))
    foreach ($name in @('NonDevolverCombatStubs.cs', 'NonFreezeHitStubs.cs', 'NonExplosionFreezeStubs.cs', 'InstantSingleDamageFixture.cs')) { $sources.Add((Join-Path $PSScriptRoot $name)) }
    $nativePath = Join-Path $NativeRoot 'InstantDamageOneEnemyProjectile.cs'
    $nativeSingle = [IO.File]::ReadAllText($nativePath)
    $spans.Add([ordered]@{file=$nativePath;member='COMPLETE_CLASS_INCLUDING_MOVE_PROCESS_ENEMY_AMBIENT';control='VERBATIM'})
    $sources.Add((Generated 'NativeSingle.cs' $nativeSingle))
    $nativePath = Join-Path $NativeRoot 'Projectile.cs'
    $native = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'Projectile' @('ModifiedDamage', 'HandleKnockback')
    $sources.Add((Generated 'NativeProjectile.cs' ('using UnityEngine; public partial class Projectile {' + ($native -join "`n") + '}')))
    $resources = Get-Content -LiteralPath $ResourceFile -Raw | ConvertFrom-Json
    $target = @($resources.targets | Where-Object name -ceq 'Critical_Pistol_Critical_Projectile')
    if ($target.Count -ne 1) { throw 'Expected one installed Critical projectile resource.' }
    $parameters = $target[0].parameters
    if ($parameters.baseData.damage -ne 100 -or $parameters.baseData.force -ne 150 -or $parameters.DoesWhiteFlash -ne 1 -or $parameters.DoesStickyFriction -ne 1 -or $null -eq $target[0].resolvedReferences.DamagedEnemyVFX) { throw 'Critical resource data changed.' }
    $result.resource = [ordered]@{ name = $target[0].name; damage = $parameters.baseData.damage; force = $parameters.baseData.force; whiteFlash = $parameters.DoesWhiteFlash; sticky = $parameters.DoesStickyFriction; hitVfx = $target[0].resolvedReferences.DamagedEnemyVFX.name }
    $libraries = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll') | ForEach-Object {
        $path = Join-Path $run.Scratch $_
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $_) -Destination $path
        $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $path)) }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($path in (@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('InstantSingleDamageFixture', $trees.ToArray(), $references.ToArray(), $options)
    $exe = Join-Path $run.Scratch 'InstantSingleDamageFixture.exe'
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $run.Output 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object ToString))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral control.' }
    $execution = Invoke-OfflineFixtureProcess $run $exe @($Control) 'fixture'
    $result.failures = @($execution.Text -split '\r?\n' | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($execution.Text -split '\r?\n' | Where-Object { $_ -match '^ERROR ' })
    if ($result.errors.Count -or $execution.Text -notmatch 'INSTANT_SINGLE cases=(\d+) failures=(\d+) errors=0 nativeUnity=false') { throw 'Fixture did not complete without runtime errors.' }
    $result.cases = [int]$Matches[1]
    $summaryFailures = [int]$Matches[2]
    $expectedCases = if ($Control -eq 'Current') { 8 } else { 1 }
    $outcomes = @($execution.Text -split '\r?\n' | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    if ($result.cases -ne $expectedCases -or $outcomes.Count -ne $expectedCases -or $summaryFailures -ne $result.failures.Count) { throw 'Incomplete fixture outcomes.' }
    if ($Control -eq 'Baseline' -or $Control -in @('NoTargets', 'DisabledActor', 'BossMultiply', 'NoForce', 'WrongDamageDirection')) {
        $expectedFailure = @{
            Baseline = 'FAIL selection-own-aim | local single did not select exactly one replica'
            NoTargets = 'FAIL selection-own-aim | local single did not select exactly one replica'
            DisabledActor = 'FAIL selection-own-aim | local single did not select exactly one replica'
            BossMultiply = 'FAIL boss-multiplier-control | instant-single packet lost target, damage, impulse, or force'
            NoForce = 'FAIL force-field-control | instant-single packet lost target, damage, impulse, or force'
            WrongDamageDirection = 'FAIL damage-direction-control | host changed native damage amount, source, or zero-vector damage direction'
        }[$Control]
        if ($execution.ExitCode -ne 1 -or $result.failures.Count -ne 1 -or $result.failures[0] -cne $expectedFailure) { throw 'Control did not produce exactly its expected behavioral assertion.' }
        $result.status = if ($Control -eq 'Baseline') { 'EXPECTED_BASELINE_SELECTION_FAILURE' } else { 'EXPECTED_MUTANT_FAILURE' }
    } else {
        if ($execution.ExitCode -ne 0 -or $result.failures.Count) { throw 'Current fixture failed.' }
        $result.status = 'PASS_OFFLINE_SELF_CHECK_NOT_ACCEPTANCE'
    }
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'REMOVED_OWNED_SCRATCH_RETAINED_LOGS_RESULT_SPANS' }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; $result.status = 'FAIL_CLEANUP'; throw }
    finally {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'spans.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 4
    }
}
