#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('NativeBaseline', 'Current', 'Baseline')][string]$Control = 'Current',
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$NativeAssembly = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/EtG_Data/Managed/Assembly-CSharp.dll',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$baseline = 'fe17b23f06483fbe8d03895859605f02a1a62d48'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) { throw 'Fresh direct TEMP child required.' }
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $($ancestor.FullName)" }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$owned = [Collections.Generic.List[object]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @('native-late-query-filter-start-erase', 'native-half-second-yield-boundary',
    'native-copy-sprite-palette-hierarchy', 'native-switch-gun-keeps-original',
    'native-destroy-gun-no-ammo-copy-finishes', 'native-retired-target-not-reread',
    'native-copy-destroyed-still-awards-original', 'native-reload-owner-room-gates',
    'native-strict-radius-and-negative', 'native-gainammo-cap-and-disabled')
$businessCases = @('product-installer-real-targets', 'request-host-drain-ack-native-completion',
    'retired-target-snapshot-survives-ack', 'duplicate-request-before-after-drain-and-ack',
    'two-clients-same-enemy-same-transaction', 'repeated-lateupdate-one-pending',
    'switch-gun-before-ack-keeps-original', 'switch-gun-during-native-keeps-original',
    'destroy-gun-before-ack-cleans-copy', 'destroy-gun-during-native-no-ammo',
    'failed-ack-statuses-no-ammo', 'busy-retry-same-transaction-success',
    'retry-timeout-cleans-copy-no-late-ack-award', 'exact-transaction-ack-and-wire-gate',
    'client-paced-send-retains-snapshot', 'environment-object-clear-preserves-enemy-request',
    'session-clear-pending-and-paced', 'host-epoch-floor-generation-recheck',
    'host-disconnect-discards-queue-ledger', 'host-current-target-room-radius-floor-list',
    'host-local-versus-client-same-enemy', 'client-room-floor-marker-negative-radius',
    'readiness-and-transport-block-pending', 'wire-request-validation-and-slot',
    'offline-foreign-session-fallback-controls', 'host-direct-kind18-route-and-zero-entity', 'two-snapshots-scoped-iterator-isolation',
    'same-reload-new-target-still-submits', 'erase-attribution-slot-and-finally-restore',
    'real-combat-physical-slot-attribution', 'host-native-erase-attribution-zero',
    'nested-host-hit-outranks-erase-attribution',
    'offline-native-erase-keeps-erasure-source',
    'settlement-gate-keeps-attribution-without-lifting-suppression')
if ($Control -ne 'NativeBaseline') { $cases += $businessCases }
$baselineAssertions = [ordered]@{}
foreach ($name in $businessCases) {
    if ($name -notin @('readiness-and-transport-block-pending', 'offline-foreign-session-fallback-controls',
            'offline-native-erase-keeps-erasure-source')) { $baselineAssertions[$name] = 'client did not submit a real kind18 request' }
}
$baselineAssertions['product-installer-real-targets'] = 'BigShotgun installer absent'
$baselineAssertions['client-paced-send-retains-snapshot'] = 'paced request did not capture native snapshot'
$baselineAssertions['session-clear-pending-and-paced'] = 'client did not capture pending snapshot'
$baselineAssertions['host-direct-kind18-route-and-zero-entity'] = 'host actual handler did not admit kind18 entity zero'
$baselineAssertions['two-snapshots-scoped-iterator-isolation'] = 'client did not capture two distinct snapshot requests'
$baselineAssertions['host-native-erase-attribution-zero'] = 'host session primary native erase was not attributed to slot zero or restored'
$baselineAssertions['nested-host-hit-outranks-erase-attribution'] = 'client did not submit a real kind18 request'
$result = [ordered]@{
    status='INCOMPLETE';control=$Control;baseline=$baseline;sourceHead=$null;outputDirectory=$Out
    outputOwnerAtCreation=$outputOwner;nativeUnity=$false;window='NOT_USED';compileSuccess=$false;testExit=$null
        cases=$cases;failures=@();errors=@();cleanup='NOT_ATTEMPTED';commands=@();nativeMono=$null
    expectedBaselineFailures=$(if ($Control -eq 'Baseline') { $baselineAssertions } else { $null })
    boundary='Author self-check, not independent acceptance. Verbatim complete native controller and actual product partial, Environment request/admission/drain/ACK/retry members; recorded real routing, wire and lifecycle statement slices. Unity objects, frame-end destruction, scheduler, transform primitives, sprite/material/health sinks, readiness and transport are explicit CLR boundaries. NativeUnity=false; unrelated Environment branches throw. Native mechanism controls run without product hooks before Business cases.'
}
function Register-Generated([string]$Path, [string]$Origin) {
    $owned.Add([ordered]@{path=$Path;origin=$Origin;ownerAtCreation=(Get-Acl -LiteralPath $Path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
}
function Generated([string]$Name, [string]$Text, [string]$Origin) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false)); Register-Generated $path $Origin
    return $path
}
function Parse-Root([string]$Text, [string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax errors: $Path" }
    return $tree.GetRoot()
}
function Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $existedAtBaseline = & git -C $project cat-file -e "${baseline}:src/$Name" 2>$null
    if ($LASTEXITCODE -ne 0) { return '' }
    $text = & git -C $project show "${baseline}:src/$Name"
    if ($LASTEXITCODE -ne 0) { throw "Missing true baseline product: $Name" }
    return $text -join "`n"
}
function Span([string]$Text, [string]$Path, $Node, [string]$Name) {
    $spans.Add([ordered]@{file=$Path;member=$Name;start=$Node.Span.Start;length=$Node.Span.Length;line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    return $Text.Substring($Node.Span.Start, $Node.Span.Length)
}
function Members([string]$Text, [string]$Path, [string]$ClassName, [string[]]$Names) {
    $root = Parse-Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$ClassName" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { return $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($name -ceq 'GainAmmo') { $nodes = @($nodes | Where-Object { $_.ParameterList.Parameters.Count -eq 1 -and $_.ParameterList.Parameters[0].Type.ToString() -ceq 'int' }) }
        if ($nodes.Count -ne 1) { throw "Expected one member: $Path/$ClassName/$name" }
        if ($seen.Add($nodes[0].Span.Start)) { Span $Text $Path $nodes[0] $name }
    }
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $ParserDirectory $name) }
    Add-Type -Path (Join-Path $CoreDirectory 'Mono.Cecil.dll')
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($NativeAssembly)
    try {
        $controller = @($assembly.MainModule.Types | Where-Object Name -ceq 'BigShotgunController')
        if ($controller.Count -ne 1) { throw 'Missing actual native controller.' }
        $factory = @($controller[0].Methods | Where-Object Name -ceq 'HandleEnemySuck')
        $creation = @($factory[0].Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'newobj' })
        if ($creation.Count -ne 1) { throw 'Actual native iterator factory changed.' }
        $iterator = $creation[0].Operand.DeclaringType.Resolve()
        $moveNext = @($iterator.Methods | Where-Object Name -ceq 'MoveNext')[0]
        $gain = @($moveNext.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'GainAmmo' })
        $copy = @($moveNext.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'CreateEmptySprite' })
        $duration = @($moveNext.Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'ldc.r4' -and $_.Operand -eq .5 })
        $owner = @($iterator.Fields | Where-Object { $_.FieldType.FullName -ceq 'BigShotgunController' })
        if ($gain.Count -ne 1 -or $gain[0].Operand.Parameters[0].ParameterType.FullName -cne 'System.Int32' -or
            $copy.Count -ne 1 -or $duration.Count -ne 1 -or $owner.Count -ne 1 -or $owner[0].Name -cne '$this') { throw 'Native copy/duration/GainAmmo/owner shape changed.' }
        $result.nativeMono = [ordered]@{assembly=$NativeAssembly;mode='CECIL_READ_ONLY_NOT_EXECUTED';iterator=$iterator.FullName;
            owner=$owner[0].Name;moveNextIl=@($moveNext.Body.Instructions | ForEach-Object ToString);
            methods=@($controller[0].Methods | Where-Object Name -in @('Awake','LateUpdate','ProcessEnemy','CreateEmptySprite') | ForEach-Object {
                [ordered]@{name=$_.FullName;il=@($_.Body.Instructions | ForEach-Object ToString)}
            })}
    } finally { $assembly.Dispose() }
    $sources = @()
    $nativePath = Join-Path $NativeRoot 'BigShotgunController.cs'
    $nativeText = [IO.File]::ReadAllText($nativePath)
    $root = Parse-Root $nativeText $nativePath
    $class = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'BigShotgunController' })
    if ($class.Count -ne 1) { throw 'Missing unique native controller class.' }
    $sources += Generated 'NativeBigShotgun.cs' ('using System.Collections; using UnityEngine;' + (Span $nativeText $nativePath $class[0] 'COMPLETE_CLASS')) 'Verbatim complete native controller'
    $nativePath = Join-Path $NativeRoot 'Dungeonator/RoomHandler.cs'
    $members = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'RoomHandler' @('ApplyActionToNearbyEnemies')
    $sources += Generated 'NativeRoom.cs' ('using System; using UnityEngine; namespace Dungeonator { public partial class RoomHandler {' + ($members -join "`n") + '} }') 'Verbatim native range query'
    $nativePath = Join-Path $NativeRoot 'Gun.cs'
    $members = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'Gun' @('GainAmmo', 'AdjustedMaxAmmo', 'PrimaryHandAttachPoint', 'UnprepGunForThrow')
    $sources += Generated 'NativeGun.cs' ('using System; using UnityEngine; public partial class Gun {' + ($members -join "`n") + '}') 'Verbatim native ammo and original gun dependencies'
    $nativePath = Join-Path $NativeRoot 'AIActor.cs'
    $members = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'AIActor' @('EraseFromExistence')
    $sources += Generated 'NativeErase.cs' ('using UnityEngine; public partial class AIActor {' + ($members -join "`n") + '}') 'Verbatim native erase; health and Unity destruction are boundary models'
    $environmentNames = @(
        'MsgEnvironmentState','EnvironmentPacketSize','EnvironmentMinor','EnvironmentMajor','EnvironmentObject','EnvironmentChest',
        'EnvironmentTrap','EnvironmentTableSpawn','EnvironmentDamaged','EnvironmentFlipRequest','EnvironmentTrapRequest',
        'EnvironmentFlipDirectionOffset','EnvironmentState','environmentStates','ClientEnvironmentRequest','pendingEnvironmentRequests',
        'environmentRequestCounter','EnvironmentRequestRetryInterval','EnvironmentSendRatePerSecond','EnvironmentSendBurst',
        'environmentSendTokens','environmentSendTokenAt','pendingEnvironmentSends','PendingEnvironmentSendsCapacity',
        'environmentSendsPaced','EnvironmentRequestTotalTimeout','environmentRequestRetries','environmentRequestExpired',
        'environmentRequestAcks','environmentRequestUnknown','PendingEnvironmentRequest','HostEnvironmentQueue',
        'pendingHostEnvironmentRequests','pendingHostEnvironmentCount','pendingHostEnvironmentCursor','PendingHostRequestCapacity',
        'PendingHostRequestPerConnection','HostEnvironmentRequestsPerFrame','environmentRequestsDeferred','environmentRequestDuplicates',
        'environmentAcksSent','environmentQueueRejects','environmentTerminalAtAdmission','environmentRequestsStale',
        'MsgEnvironmentAck','EnvironmentAckApplied','EnvironmentAckTerminal','EnvironmentAckUnknown','EnvironmentAckBusy',
        'TickHostEnvironmentRequests','HandleEnvironmentRequest','HostEnvironmentQueueFor','SendEnvironmentAck',
        'IsTerminalEnvironmentRequest','DispatchEnvironmentRequest','RefillEnvironmentSendTokens','RegisterEnvironmentRequest','BuildEnvironmentRequestPacket',
        'TickEnvironmentSends','HandleEnvironmentAck','EnvironmentRequestWait','EnvironmentRequestResend','EnvironmentRequestExpire',
        'ClassifyEnvironmentRequest','TickEnvironmentRequests','ClearPendingEnvironmentRequestsForObject','DiscardHostEnvironmentQueue',
        'HandleEnvironmentState','EnvironmentAlive','EnvironmentBroken','EnvironmentSpawned','EnvironmentOpened','EnvironmentTriggered',
        'EnvironmentColumn','EnvironmentColumnCracked','environmentColumnRegressions','pendingEnvironmentStates')
    $pieces = [Collections.Generic.List[string]]::new()
    $environment = Product 'EtgMultiplayerEnvironment.cs'
    foreach ($piece in (Members $environment 'src/EtgMultiplayerEnvironment.cs' 'EtgMultiplayerPlugin' $environmentNames)) { $pieces.Add($piece) }
    foreach ($piece in (Members (Product 'EtgMultiplayerEnvironment.cs') 'src/EtgMultiplayerEnvironment.cs' 'EtgMultiplayerPlugin' @('ClientRecoveryEnvironmentHeld'))) { $pieces.Add($piece) }
    foreach ($piece in (Members (Product 'EtgMultiplayerReconnect.cs') 'src/EtgMultiplayerReconnect.cs' 'EtgMultiplayerPlugin' @('clientRecoveryRequired'))) { $pieces.Add($piece) }
    foreach ($piece in (Members (Product 'EtgMultiplayerHostContinuation.cs') 'src/EtgMultiplayerHostContinuation.cs' 'EtgMultiplayerPlugin' @('clientHostResumeRequired'))) { $pieces.Add($piece) }
    foreach ($piece in (Members (Product 'EtgMultiplayerGunSoulWorldRecovery.cs') 'src/EtgMultiplayerGunSoulWorldRecovery.cs' 'EtgMultiplayerPlugin' @('gunSoulWorldRecovering','gunSoulWorldRecoveryReady'))) { $pieces.Add($piece) }
    $mod = Product 'EtgMultiplayerMod.cs'
    foreach ($piece in (Members $mod 'src/EtgMultiplayerMod.cs' 'EtgMultiplayerPlugin' @('Magic','EnemyIdForActor'))) { $pieces.Add($piece) }
    $combat = Product 'EtgMultiplayerCombat.cs'
    $combatRoot = Parse-Root $combat 'src/EtgMultiplayerCombat.cs'
    $combatAttributionNames = @('applyingHitSlot','NetworkDamagePrefix','DamageObservation')
    if ($Control -eq 'Current') { $combatAttributionNames += 'applyingEffectAttributionSlot' }
    foreach ($name in $combatAttributionNames) {
        foreach ($piece in (Members $combat 'src/EtgMultiplayerCombat.cs' 'EtgMultiplayerPlugin' @($name))) { $pieces.Add($piece) }
    }
    $postfix = @($combatRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NetworkDamagePostfix'
    })[0]
    $observation = @($postfix.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and $_.ToString().StartsWith('DamageObservation observation')
    })
    $applied = @($postfix.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and $_.ToString().StartsWith('float applied')
    })
    $attribution = @($postfix.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            ($_.Expression.ToString().StartsWith('Instance.hostAttributionSlot') -or
             $_.Expression.ToString().StartsWith('Instance.hostAttributionTotal') -or
             $_.Expression.ToString().StartsWith('Instance.hostAttributionLast'))
    })
    $statsWrite = @($postfix.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            $_.Expression.ToString() -ceq 'stats.damageDealt += applied'
    })
    $statsLookup = @($postfix.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and $_.ToString().StartsWith('PlayerRunStats stats = Instance.GetRunStats')
    })
    $present = @($postfix.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'observation.slot < 0'
    })
    if ($observation.Count -ne 1 -or $applied.Count -ne 1 -or $attribution.Count -ne 3 -or
        $statsLookup.Count -ne 1 -or $statsWrite.Count -ne 1 -or $present.Count -ne 1) {
        throw "Actual Combat attribution postfix shape changed: observation=$($observation.Count) applied=$($applied.Count) attribution=$($attribution.Count) lookup=$($statsLookup.Count) write=$($statsWrite.Count) present=$($present.Count)"
    }
    $repaired = (Span $combat 'src/EtgMultiplayerCombat.cs' $applied[0] 'POSTFIX_APPLIED').Replace(
        'observation.healthBefore - __instance.GetCurrentHealth()', 'observation.healthBefore - __instance.FixtureHealth')
    $repairedAttribution = (($attribution | ForEach-Object {
        (Span $combat 'src/EtgMultiplayerCombat.cs' $_ 'POSTFIX_ATTRIBUTION').Replace('CultureInfo.InvariantCulture', 'System.Globalization.CultureInfo.InvariantCulture')
    }) -join "`n")
    $pieces.Add('public static void NetworkDamagePostfix(HealthHaver __instance, object __state) {' +
        'if (Instance == null || __instance == null || Instance.settlementFinalized) return;' +
        (Span $combat 'src/EtgMultiplayerCombat.cs' $observation[0] 'POSTFIX_OBSERVATION') +
        $repaired +
        'if (applied <= 0f) { Instance.damagePostfixZeroApplied++; return; }' +
        (Span $combat 'src/EtgMultiplayerCombat.cs' $present[0] 'POSTFIX_UNKNOWN_RETURN') +
        (Span $combat 'src/EtgMultiplayerCombat.cs' $statsLookup[0] 'POSTFIX_STATS_LOOKUP') +
        $repairedAttribution +
        (Span $combat 'src/EtgMultiplayerCombat.cs' $statsWrite[0] 'POSTFIX_STATS_WRITE') + '}')
    foreach ($piece in (Members (Product 'EtgMultiplayerBlanks.cs') 'src/EtgMultiplayerBlanks.cs' 'EtgMultiplayerPlugin' @('environmentActorSlot','environmentActorExpiresAt','EnvironmentAttributionSlot'))) { $pieces.Add($piece) }
    foreach ($piece in (Members $combat 'src/EtgMultiplayerCombat.cs' 'EtgMultiplayerPlugin' @(
            'hostAttributionSlot','hostAttributionTotal','hostAttributionLast','damagePostfixCalls','damagePostfixNoState',
            'damagePostfixZeroApplied','damagePostfixLastSeen','worldUnknownDamage','worldUnknownDamageEvents',
            'applyingEffectSlot','effectCauseSlot','effectCauseUntil','statsRevision','statsTimer','runStats','participantHistory'))) { $pieces.Add($piece) }
    $getStats = @($combatRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'GetRunStats'
    })[0]
    $getStart = $getStats.Body.Statements[0].SpanStart
    $getEnd = $getStats.Body.Statements[4].SpanStart
    $pieces.Add('private PlayerRunStats GetRunStats(int slot) { PlayerRunStats stats; foreach (KeyValuePair<int, PlayerRunStats> pair in runStats) if (pair.Key == slot) { stats = pair.Value; return stats; } stats = new PlayerRunStats(); runStats[slot] = stats; return stats; }')
    foreach ($name in @('TryFindEnemy','BeforeEnemyDamage')) {
        foreach ($piece in (Members $combat 'src/EtgMultiplayerCombat.cs' 'EtgMultiplayerPlugin' @($name))) { $pieces.Add($piece) }
    }
    if ($combat.Contains('EnemyHitNativePlayerSword')) {
        foreach ($piece in (Members (Product 'EtgMultiplayerSwordDamage.cs') 'src/EtgMultiplayerSwordDamage.cs' `
            'EtgMultiplayerPlugin' @('EnemyHitNativePlayerSword'))) { $pieces.Add($piece) }
    }
    foreach ($piece in (Members (Product 'EtgMultiplayerPlayerLifeOrbBurst.cs') 'src/EtgMultiplayerPlayerLifeOrbBurst.cs' 'EtgMultiplayerPlugin' @('PlayerLifeOrbBurstEnemyAction'))) { $pieces.Add($piece) }
    $replica = Product 'EtgMultiplayerEnemyReplicaLifecycle.cs'
    foreach ($piece in (Members $replica 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' 'EtgMultiplayerPlugin' @('IsNetworkEnemyReplica'))) { $pieces.Add($piece) }
    $marker = @((Parse-Root $replica 'src/EtgMultiplayerEnemyReplicaLifecycle.cs').DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NetworkEnemyReplica'
    })
    if ($marker.Count -ne 1) { throw 'Replica marker changed.' }
    $sources += Generated 'ReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer {' + (Span $replica 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' $marker[0] 'NetworkEnemyReplica') + '}') 'Actual replica marker'
    foreach ($piece in (Members (Product 'EtgMultiplayerIdentity.cs') 'src/EtgMultiplayerIdentity.cs' 'EtgMultiplayerPlugin' @('ProtocolRevision'))) { $pieces.Add($piece) }
    $revision = Members (Product 'EtgMultiplayerProtocol.cs') 'src/EtgMultiplayerProtocol.cs' 'WireProtocol' @('Revision')
    $sources += Generated 'Revision.cs' ('namespace EtgMultiplayer { internal static class WireProtocol {' + ($revision -join "`n") + '} }') 'Actual wire revision constant'
    $modRoot = Parse-Root $mod 'src/EtgMultiplayerMod.cs'
    $ack = @($modRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgEnvironmentAck'
    })
    if ($ack.Count -ne 1) { throw 'Actual Environment ACK dispatch changed.' }
    $pieces.Add('private void FixtureReceiveAck(byte[] data) ' + (Span $mod 'src/EtgMultiplayerMod.cs' $ack[0].Statement 'ACK_DISPATCH_BODY'))
    $stateDispatch = @($modRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgEnvironmentState'
    })
    if ($stateDispatch.Count -ne 1) { throw 'Actual Environment state dispatch changed.' }
    $pieces.Add('private void FixtureReceiveState(byte[] data) ' + (Span $mod 'src/EtgMultiplayerMod.cs' $stateDispatch[0].Statement 'STATE_DISPATCH_BODY'))
    $world = Product 'EtgMultiplayerWorld.cs'
    $request = @((Parse-Root $world 'src/EtgMultiplayerWorld.cs').DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'packet[4] == MsgEnvironmentState'
    })
    if ($request.Count -ne 1) { throw 'Actual Environment request dispatch changed.' }
    $pieces.Add('private void FixtureReceiveRequest(byte[] packet, Peer connection) {' + (Span $world 'src/EtgMultiplayerWorld.cs' $request[0].Statement 'REQUEST_DISPATCH_BODY') + '}')
    $shape = @($modRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsCompletePacket'
    })[0]
    $sections = @($shape.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
            ($_.Labels.ToString() -ceq 'case MsgEnvironmentState:' -or $_.Labels.ToString() -ceq 'case MsgEnvironmentAck:')
    })
    if ($sections.Count -ne 2) { throw 'Actual Environment wire sections changed.' }
    $shapeText = 'private static bool FixtureCompletePacket(byte[] data) {' +
        (Span $mod 'src/EtgMultiplayerMod.cs' $shape.Body.Statements[0] 'PACKET_MAGIC_LENGTH_GATE') + 'switch(data[4]) {'
    foreach ($section in $sections) { $shapeText += Span $mod 'src/EtgMultiplayerMod.cs' $section 'ENVIRONMENT_WIRE_SECTION' }
    $pieces.Add($shapeText + 'default: return false;}}')
    $envRoot = Parse-Root $environment 'src/EtgMultiplayerEnvironment.cs'
    $tick = @($envRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickEnvironment'
    })[0]
    $tickBody = @($tick.Body.Statements | Where-Object {
        $_.ToString() -ceq 'if (!sessionStarted || !EnvironmentSceneReady()) return;' -or
        $_.ToString() -ceq 'TickHostEnvironmentRequests();' -or $_.ToString().StartsWith('environmentSnapshotTimer') -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'environmentSnapshotTimer > 0f')
    })
    if ($tickBody.Count -ne 5) { throw 'Actual Environment tick gate/drain/timer changed.' }
    $tickText = 'private void FixtureEnvironmentTick(float dt) {'
    foreach ($statement in $tickBody) { $tickText += Span $environment 'src/EtgMultiplayerEnvironment.cs' $statement 'TICK_GATE_DRAIN_TIMER' }
    $clientBlock = @($tick.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'IsClient' -and
            $_.Statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax]
    })[0]
    $retryStatements = @($clientBlock.Statement.Statements | Where-Object { $_.ToString() -ceq 'TickEnvironmentRequests();' -or $_.ToString() -ceq 'return;' })
    if ($retryStatements.Count -ne 2) { throw 'Actual client retry tick changed.' }
    $tickText += 'if (' + (Span $environment 'src/EtgMultiplayerEnvironment.cs' $clientBlock.Condition 'TICK_CLIENT_CONDITION') + ') {'
    foreach ($statement in $retryStatements) { $tickText += Span $environment 'src/EtgMultiplayerEnvironment.cs' $statement 'TICK_CLIENT_RETRY' }
    $pieces.Add($tickText + '}}')
    $clear = @($envRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ClearEnvironmentState'
    })[0]
    $clearText = 'private void FixtureClearEnvironment() {'
    foreach ($statement in @($clear.Body.Statements | Where-Object { $_.ToString() -ceq 'ClearBigShotgun();' })) {
        $clearText += Span $environment 'src/EtgMultiplayerEnvironment.cs' $statement 'CLEAR_BIG_SHOTGUN_CALL'
    }
    $within = $false
    foreach ($statement in $clear.Body.Statements) {
        if ($statement.ToString() -ceq 'pendingEnvironmentRequests.Clear();') { $within = $true }
        if ($within) { $clearText += Span $environment 'src/EtgMultiplayerEnvironment.cs' $statement 'CLEAR_ENVIRONMENT_TRANSACTION_BLOCK' }
        if ($statement.ToString() -ceq 'pendingEnvironmentSends.Clear();') { $within = $false; break }
    }
    $pieces.Add($clearText + '}')
    $session = Product 'EtgMultiplayerSession.cs'
    $discard = @((Parse-Root $session 'src/EtgMultiplayerSession.cs').DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'DiscardConnectionWork'
    })[0]
    $discardText = 'private void FixtureDiscardConnection(Peer connection) {'; $within = $false
    foreach ($statement in $discard.Body.Statements) {
        if ($statement.ToString() -ceq 'DiscardHostEnvironmentQueue(connection);') { $within = $true }
        if ($within) { $discardText += Span $session 'src/EtgMultiplayerSession.cs' $statement 'DISCARD_CONNECTION_TRANSACTION_BLOCK' }
        if ($statement.ToString() -ceq 'connection.environmentInFlight = 0;') { $within = $false; break }
    }
    $pieces.Add($discardText + '}')
    $sources += Generated 'ProductMembers.cs' ('using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit;' +
        'using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}') 'Verbatim selected Environment members plus recorded dispatch/tick/lifecycle statement slices'
    $sources += Generated 'TransactionLedger.cs' (Product 'EtgMultiplayerTransactionLedger.cs') 'Actual complete transaction ledger'
    $sources += Generated 'ScopedNativeIterator.cs' (Product 'EtgMultiplayerScopedNativeIterator.cs') 'Actual complete scoped iterator'
    if ($Control -eq 'Current') {
        $bigShotgun = Product 'EtgMultiplayerBigShotgun.cs'
        $null = Parse-Root $bigShotgun 'src/EtgMultiplayerBigShotgun.cs'
        $sources += Generated 'BigShotgunProduct.cs' $bigShotgun 'Actual complete BigShotgun product'
        if ($bigShotgun.Contains('ValidBigShotgunRequestSlice(')) {
            $sources += Generated 'PacketSlice.cs' (Product 'EtgMultiplayerPacketSlice.cs') 'Actual packet slice dependency'
        }
        $spans.Add([ordered]@{file='src/EtgMultiplayerBigShotgun.cs';member='COMPLETE_FILE'})
        $install = @($modRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'InstallBigShotgunHooks'
        })
        if ($install.Count -ne 1) { throw 'Actual Mod BigShotgun install call missing.' }
        $null = Span $mod 'src/EtgMultiplayerMod.cs' $install[0] 'BIG_SHOTGUN_INSTALL_CALL'
    } else {
        $install = @($modRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'InstallBigShotgunHooks'
        })
        if ($install.Count -ne 0) { throw 'Baseline unexpectedly installs BigShotgun hooks.' }
    }
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'BigShotgunAuthorityFixture.cs'))
    if ($combat.Contains('EnemyHitNativePlayerSword')) {
        $fixture = $fixture.Replace('bool ignoreCaps, byte flags)', 'bool ignoreCaps, byte flags, float swordForce = 0f)')
    }
    $sources += Generated 'BigShotgunAuthorityFixture.cs' $fixture 'Fixture boundary models and scenarios; optional sword force argument'
    $libraries = @()
    foreach ($file in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
        $path = Join-Path $Out $file; Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $path
        Register-Generated $path (Join-Path $CoreDirectory $file); $libraries += $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    foreach ($path in $sources) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8)) }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll','System.dll','System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    if ($Control -eq 'Current') {
        $attributeField = @($combatRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains 'applyingEffectAttributionSlot'
        })
        if ($attributeField.Count -ne 1) { throw 'Actual attribution-only field missing from Current.' }
    }
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('BigShotgunAuthorityFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'BigShotgunAuthorityFixture.exe'
    $result.commands += [ordered]@{program='Roslyn.Emit';sources=$sources;references=$referencePaths}
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose(); Register-Generated $exe 'Roslyn compilation of recorded source spans and model' }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object ToString))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral result.' }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName=$exe; $start.WorkingDirectory=$Out; $start.UseShellExecute=$false; $start.CreateNoWindow=$true
    if ($Control -ne 'NativeBaseline') { $start.Arguments = 'Business' }
    $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
    $start.StandardOutputEncoding=[Text.Encoding]::UTF8; $start.StandardErrorEncoding=[Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new(); $process.StartInfo=$start
    $stdout=$stderr=$null
    try {
        if (-not $process.Start()) { throw 'Fixture process did not start.' }
        $stdout=$process.StandardOutput.ReadToEndAsync(); $stderr=$process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds*1000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
        $result.testExit=$process.ExitCode
    } finally {
        if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
        $process.Dispose()
    }
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    $summary = @($lines | Where-Object { $_ -match '^BIG_SHOTGUN_AUTHORITY ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch '^BIG_SHOTGUN_AUTHORITY cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') { throw 'Missing complete summary.' }
    $counts=@([int]$Matches[1],[int]$Matches[2],[int]$Matches[3])
    $outcomes=@($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actual=@($outcomes | ForEach-Object { ($_ -split ' ',3)[1] })
    $result.failures=@($outcomes | Where-Object { $_ -match '^FAIL ' }); $result.errors=@($outcomes | Where-Object { $_ -match '^ERROR ' })
    if ($counts[0] -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actual | Sort-Object) -CaseSensitive).Count -or
        @($actual | Sort-Object -Unique).Count -ne $cases.Count -or $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count) { throw 'Incomplete case inventory.' }
    if ($counts[2] -ne 0) { throw 'Runtime errors are not a behavioral negative control.' }
    if ($Control -eq 'Baseline') {
        $expected = @($baselineAssertions.Keys | ForEach-Object { 'FAIL ' + $_ + ' | ' + $baselineAssertions[$_] })
        $assertions = [ordered]@{}
        foreach ($key in $baselineAssertions.Keys) { $assertions[$key] = $baselineAssertions[$key] }
        $assertions['settlement-gate-keeps-attribution-without-lifting-suppression'] = $result.failures | Where-Object {
            $_ -match '^FAIL settlement-gate-keeps-attribution-without-lifting-suppression \| ' } | ForEach-Object {
                if ($_ -match '^FAIL [^|]+\| (.*)$') { $Matches[1] } else { 'missing baseline failure text' } } | Select-Object -First 1
        if (-not $assertions['settlement-gate-keeps-attribution-without-lifting-suppression']) {
            $assertions['settlement-gate-keeps-attribution-without-lifting-suppression'] =
                'client did not submit a real kind18 request'
        }
        $expected = @($assertions.Keys | ForEach-Object { 'FAIL ' + $_ + ' | ' + $assertions[$_] })
        if ($result.testExit -ne 1 -or @(Compare-Object ($expected | Sort-Object) ($result.failures | Sort-Object) -CaseSensitive).Count) {
            throw 'Baseline did not produce exact expected failures and passing controls.'
        }
        $result.status='EXPECTED_PRODUCT_REGRESSION'
        $result.expectedBaselineFailures=$assertions
    } else {
        if ($result.testExit -ne 0 -or $counts[1] -ne 0) { throw 'Fixture failed.' }
        $result.status= if ($Control -eq 'NativeBaseline') { 'PASS_NATIVE_SOURCE_CLR_BASELINE_NOT_PRODUCT_ACCEPTANCE' } else { 'PASS_OFFLINE_SELF_CHECK_NOT_ACCEPTANCE' }
    }
} catch { $failed=$true; $result.status='FAIL_EXECUTION_OR_VALIDATION'; $result.error=$_.Exception.Message; $result.errorLocation=$_.ScriptStackTrace }
finally {
    $canWrite=$false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escaped TEMP child.' }
        Assert-PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Output owner changed.' }
        $canWrite=$true
        $live=@(Get-CimInstance Win32_Process | Where-Object {
            $item=$_; $uses=$item.ExecutablePath -and $item.ExecutablePath.StartsWith($Out+'\',[StringComparison]::OrdinalIgnoreCase)
            if (-not $uses -and $item.CommandLine) {
                foreach ($generated in $owned) { if ($item.CommandLine.IndexOf($generated.path,[StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses=$true; break } }
            }
            $item.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live consumer of generated inputs.' }
        $remove=[Collections.Generic.List[string]]::new()
        foreach ($generated in $owned) {
            $absolute=[IO.Path]::GetFullPath($generated.path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup path escaped output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item=Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated input changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $generated.ownerAtCreation) { throw 'Generated input owner changed.' }
            $remove.Add($absolute)
        }
        foreach ($path in $remove) { Remove-Item -LiteralPath $path }
        $result.cleanup='REMOVED_OWNED_SOURCE_EXE_DLL_COPIES; RETAINED_LOGS_SPANS_PROVENANCE_RESULT'
    } catch { $failed=$true; $result.cleanup='BLOCKED: '+$_.Exception.Message }
    if ($canWrite) {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $owned | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'generated-sources.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    [ordered]@{status=$result.status;compileSuccess=$result.compileSuccess;testExit=$result.testExit;failures=$result.failures;
        errors=$result.errors;error=$result.error;cleanup=$result.cleanup;out=$Out} | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Big Shotgun fixture execution or cleanup failed; inspect retained logs.' }
