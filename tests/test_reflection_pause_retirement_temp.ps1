#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$ParserDirectory = $PSHOME,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [switch]$SwordEntry,
    [switch]$MeleeBlank,
    [switch]$EarlyDeath,
    [switch]$CompileOnly,
    [string]$KnifeDamageRevision = '',
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($EarlyDeath) { $MeleeBlank = $true }
if ($MeleeBlank) { $SwordEntry = $true }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be an absolute path.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct child of TEMP.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    issue = 1048
    status = 'INCOMPLETE'
    sourceDirectory = $project
    sourceHead = $null
    sourceMode = 'CURRENT_WORKTREE_FILES'
    baselineCommit = $null
    native = $false
    window = 'NOT_USED'
    boundary = 'Actual host Request/Suspend/TickProjectileSync/Applied/resume members, reflection message codec and delivery channel, 0x30 encoding/receive, replica TTL/remove and committed reflection snapshot watermark. Client endpoint Execute delegate constructs postState; it does not execute native client reflection. Unity scalar objects, connection admission/handshake, clock, resource materialization, physical transport, presentation and pool effects are modeled. No full plugin build, game, Harmony patch or real network claim. Continued samples do not guarantee survival after more than 0.75 seconds of continuous packet loss.'
    commands = @()
    suites = @()
    cleanup = 'NOT_ATTEMPTED'
}
$exitCode = 1
$allCases = @('request-tick-applied-resume', 'freeze-keeps-replica-past-ttl', 'applied-watermark-wrap',
    'ordinary-disabled-retires', 'terminal-and-namespace-retire', 'holder-route-offline-retire',
    'retired-late-applied', 'no-packets-still-expires')
$baselineAssertions = [ordered]@{
    'request-tick-applied-resume' = 'awaiting reflection retired at world tick'
    'freeze-keeps-replica-past-ttl' = 'awaiting reflection retired before freeze renewal'
    'applied-watermark-wrap' = 'awaiting reflection retired before wrapped watermark'
    'retired-late-applied' = 'retired Applied used null projectile dictionary key'
}
$complete = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionReplicas.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerBirthGroupPolicy.cs', 'EtgMultiplayerProjectileDescriptorWire.cs')
$selections = [ordered]@{
    'EtgMultiplayerProjectiles.cs' = @(
        'MsgProjectileSnapshot', 'MsgProjectileRemove', 'ProjectileHeaderSize', 'ProjectileSourceOffset',
        'ProjectileRecordSize', 'MaxProjectileSnapshotRecords', 'ProjectileSnapshotInterval',
        'projectileTrailStoppingField', 'TrapOwnerFamily', 'NetworkProjectile',
        'RemoteProjectileCollision', 'RemoteProjectileExplosion',
        'hostProjectiles', 'hostProjectileIds', 'remoteProjectiles', 'remoteProjectileIds',
        'pendingProjectiles', 'removedProjectileIds', 'watchedProjectiles',
        'preparedProjectiles', 'preparedProjectileIds', 'birthGroupLedger', 'birthGroupOff', 'birthGroupScanCapture',
        'birthGroupLateCaptures', 'birthGroupPrepareFailures',
        'scratchRemovedProjectiles', 'scratchLiveProjectiles', 'scratchPendingProjectileIds',
        'scratchExpiredProjectileIds', 'scratchRemoteProjectileStates', 'remoteProjectileTickActive',
        'pendingProjectileOrder', 'perfArmsProjectileChunks', 'perfArmsProjectileRemove',
        'nextProjectileId', 'projectileSequence', 'projectileSendTimer', 'projectileSnapshotsReceived',
        'projectileSourceOffset', 'projectileSnapshotShapeRejected', 'pendingProjectileTemplateRetries',
        'trapBulletIndexMisses', 'lateCreateProjectileIds', 'lateCreateProjectileOrder',
        'projectileTombstoneSkips', 'projectileUnknownRemovals', 'projectileLateCreateRecovered',
        'replicaPresentationTime', 'replicaClockLogged', 'replicaStarveCoalesced',
        'legacyReplicaClock', 'replicaStarveDiag', 'replicaJumpCap', 'visualOnlyReplicas',
        'RegisterHostProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'RemoveHostProjectile',
        'ReadHostProjectile', 'TickProjectileSync', 'ComparePendingProjectiles', 'TickRemoteProjectiles',
        'BroadcastProjectileChunk', 'PerfArmsProjectileChunkScratch', 'WriteProjectileRecord',
        'IsProjectileSampleNewer', 'HandleProjectileSnapshot', 'ApplyProjectileVisual',
        'HandleProjectileRemove', 'DestroyRemoteProjectile', 'PruneLateCreateProjectiles',
        'IsTrapOwner', 'AdvanceReplicaPresentationClock')
    'EtgMultiplayerProjectileReflectionNative.cs' = @(
        'NativeReflectionSnapshot', 'HostProjectileReflection', 'AdoptedReflectionResult', 'NativeReflectionCall',
        'NativeReflectionQuarantine', 'hostProjectileReflections', 'nativeReflectionQuarantines',
        'projectileReflectionLifetime', 'hostReflectionGrantsSent', 'hostReflectionRequestStale',
        'hostReflectionRequestForeignOwner', 'clientReflectionApplied',
        'HostReflectionCurrent', 'HostReflectionObjectCurrent', 'ReflectionHash', 'ReflectionReferenceHash',
        'ReflectionFloatHash', 'TryDescribeReflectionActor', 'TryDescribeReflectionShooter',
        'ApplyReflectionObservation', 'CaptureNativeReflection', 'CaptureNativeReflectionFrame',
        'SuspendNativeReflection', 'ResumeNativeReflection', 'FindNativeReflectionQuarantine',
        'StopNativeReflectionObject', 'NativeReflectionQuarantined', 'QuarantineNativeReflection',
        'QuarantineUnsettledNativeReflection', 'EnsureHostProjectileReflection',
        'HandleProjectileReflectionRequest', 'ReflectionProjectileOf', 'SendProjectileReflectionGrant',
        'HandleProjectileReflectionApplied', 'FindAdoptedReflectionResult', 'SendProjectileReflectionResult',
        'ReproduceGrantedClientReflection', 'RetireHostProjectileReflection', 'ClearHostProjectileReflections')
    'EtgMultiplayerProjectileReflectionTransport.cs' = @(
        'ReflectionTransportScope', 'ReflectionTransportPeer', 'ReflectionTransportInbound',
        'reflectionTransportPeers', 'reflectionTransportScope', 'reflectionTransportNextClient',
        'reflectionTransportRejected', 'CloseReflectionTransportPeer', 'ClearProjectileReflectionTransport',
        'ReflectionTransportScopeCurrent', 'EnsureProjectileReflectionTransport', 'ReflectionTransportPeerCurrent',
        'GetReflectionTransportPeer', 'QueueProjectileReflectionMessage', 'PeekProjectileReflectionMessage',
        'ConsumeProjectileReflectionMessage', 'ArbitrateProjectileReflectionRequest')
    'EtgMultiplayerProjectileReflectionLeaseDiscovery.cs' = @('PendingReflectionLeaseQuery')
    'EtgMultiplayerPlayerShotLease.cs' = @('SourceMillisNow')
    'EtgMultiplayerChallengeRoomEffects.cs' = @('RoomChallengeProjectileKind')
}
$baselineRevision = 'cc9011c7'
$entryPoint = 'ReflectionPauseRetirementTests'
$summaryPrefix = 'REFLECTION_PAUSE'
if ($SwordEntry) {
    $result.issue = 1061
    $result.boundary = 'Actual ReadHost/Register/Tick/0x30 codec/Apply/CommitPreparedGroupMember/reflection snapshot, extracted native Gun.HandleHeroSwordSlash and actual Harmony tail transpiler, actual ForwardClientReflectionRequest/codec/delivery. ReflectBullet prefix and accepted caller scope/lease are explicit fixture boundaries; no full BeforeProjectileReflection or hook installation claim. Unity scalars, prefab creation/hide, connection admission and physical network are modeled. Damage/breakable behavior is not tested. Original eight #1048 cases run before sword patches. No game or full plugin build.'
    $baselineRevision = 'f46321dd'
    $entryPoint = 'ProjectileSwordEntryTests'
    $summaryPrefix = 'SWORD_ENTRY'
    $allCases += @('sword-default-false', 'sword-sample-true', 'sword-decode-true',
        'sword-fresh-true-request', 'sword-ordinary-first-next-sample', 'sword-apply-before-sprite',
        'sword-pool-reuse-false', 'sword-prepared-latest-commit', 'sword-snapshot-keeps-bit',
        'sword-blank-417', 'sword-blank-813', 'sword-native-selector-controls')
    $baselineAssertions = [ordered]@{
        'sword-sample-true' = 'Live sword eligibility was not encoded.'
        'sword-decode-true' = 'Valid sword eligibility record was rejected.'
        'sword-fresh-true-request' = 'Fresh true sample did not reach the sword Request entry.'
        'sword-ordinary-first-next-sample' = 'Later true sample did not reach the sword Request entry.'
        'sword-apply-before-sprite' = 'Sprite-less Apply lost sword eligibility.'
        'sword-pool-reuse-false' = 'False sample did not clear reused eligibility.'
        'sword-prepared-latest-commit' = 'Prepared commit did not apply latest eligibility.'
        'sword-snapshot-keeps-bit' = 'Reflection snapshot cleared world sword eligibility.'
    }
    $selections['EtgMultiplayerProjectiles.cs'] += @('CommitPreparedGroupMember',
        'birthGroupCommitTombstoned', 'birthGroupCommitEnableTotalMs', 'birthGroupCommitFrames')
    $selections['EtgMultiplayerProjectileReflectionNative.cs'] += @('NativeReflectionInvocation',
        'ClientReflectionPending', 'clientReflectionPending', 'clientReflectionNextTransaction',
        'clientReflectionForwarded', 'clientReflectionReplaying', 'clientReflectionReplayInProgress',
        'clientReflectionTailSkipped', 'ReflectionLeasePeer', 'ForwardClientReflectionRequest')
    $selections['EtgMultiplayerProjectileReflectionCallers.cs'] = @('NativeReflectionCallerScope',
        'NativeReflectionDeferredCall', 'nativeReflectionCaller', 'clientReflectionDeferredCalls',
        'NativeReflectionCallerCurrent', 'RememberDeferredClientEntry',
        'ProjectileReflectionTailTranspiler', 'ProjectileReflectionTailAllowed')
}
if ($MeleeBlank) {
    $result.issue = 1324
    $result.boundary = 'Extracted native Gun.HandleHeroSwordSlash, first HeroSword branch of Gun.Reload (remaining Reload body modeled), full SilencerInstance.DestroyBulletsInRange and KnifeShieldEffect.HandleCollision/OnPreCollision/DestroyKnife. Actual Harmony blank and knife damage installers; sword reflection tail uses production Priority.Last. Candidate uses current worktree KnifeDamage source unless KnifeDamageRevision is explicitly supplied; baseline remains actual 1096cf83 without either fix. BeforeEnemyDamage is a recording/refusal boundary, not a damage transport acceptance. Actual QueueProjectileContact, HandleProjectileContact, Watch/OnNetworkProjectileDestroyed, RetireHostProjectileAfterNativeDeath/RemoveHostProjectile, packet construction/envelope codec; exact retry branch and ACK statement extracted from production. Actual ObserveRemoteProjectileAirDeath is installed as a Harmony prefix on the fixture DieInAir, which models destruction callback and records four arguments. Transport, Unity/pool/VFX, admission and caller scope are modeled. Reflection uses stand-in ReflectBullet; no full reflection arbitration acceptance. Reload reports after synchronous Silencer return; trap selection/count is local only, trap network authority remains unverified. No game, real network or full build claim.'
    $baselineRevision = '1096cf83'
    $allCases += @('melee-blank-417', 'melee-blank-813', 'melee-retry-ack',
        'melee-prior-contact-deduplicated', 'melee-live-mapping-no-contact', 'melee-local-host-offline',
        'melee-574-reflection-only', 'knife-ordinary-clear', 'knife-light-no-blank', 'knife-live-and-player-no-contact',
        'knife-combined-damage-clear', 'reload-local-clear', 'reload-callback-order',
        'reload-reflection-callback-flags', 'reload-scope-controls', 'reload-selector-and-survival')
    $baselineAssertions = [ordered]@{
        'melee-blank-417' = 'Sword blank retired locally without one contact request.'
        'melee-blank-813' = 'Sword blank retired locally without one contact request.'
        'melee-retry-ack' = 'Sword blank did not enter the retry queue.'
        'knife-ordinary-clear' = 'Knife blank retired locally without one contact request.'
        'knife-combined-damage-clear' = 'Combined knife collision did not route owned enemy damage.'
        'reload-local-clear' = 'Hero sword reload retired locally without one contact request.'
        'reload-callback-order' = 'Reload callback lost its confirmed destruction request.'
    }
    $selections['EtgMultiplayerProjectiles.cs'] += @('RetireHostProjectileAfterNativeDeath', 'ObserveRemoteProjectileAirDeath')
    $selections['EtgMultiplayerVitals.cs'] = @('MsgProjectileContact', 'MsgProjectileContactAck',
        'PendingProjectileContact', 'pendingProjectileContacts', 'pendingContactsDroppedNoSession',
        'localProjectileContacts', 'projectileContactsAccepted', 'QueueProjectileContact', 'HandleProjectileContact')
    $selections['EtgMultiplayerMod.cs'] = @('PacketSize', 'BuildPacket', 'WritePacketHeader')
    $selections['EtgMultiplayerWorld.cs'] = @('WrapWithScope', 'WrapWorldPacket', 'SendWorldPacket')
}
if ($EarlyDeath) {
    $result.issue = 1330
    $result.boundary = $result.boundary.Replace('baseline remains actual 1096cf83 without either fix',
        'baseline is actual 94188764 including the prior melee and knife fixes') +
        ' EarlyDeath tests 0x32 byte6 bit0, host native arguments, 0x31 byte7 bit128, client prior-contact marking, retry and duplicate ACK. Separate presentation executable runs unmodified actual ReplayRemoteProjectileTerminal/Midair with recording VFX/fallback primitives. No native DieInAir body, actual VFX assets, pixels or end-to-end peer presentation claim; collision/explosion branches are outside this suite. No WINDOW pairing.'
    $baselineRevision = '94188764'
    $allCases += @('early-sword-wire', 'early-reload-wire', 'early-knife-ordinary', 'early-contact-ordinary',
        'early-contact-high-bit-ordinary', 'early-host-request-bit', 'early-retry-preserves-bit',
        'early-prior-sword', 'early-prior-reload', 'early-prior-knife', 'early-client-observer-set',
        'early-client-observer-clear', 'early-host-observer-early', 'early-host-observer-early-suppressed-override',
        'early-host-observer-ordinary', 'early-host-observer-ordinary-suppressed',
        'early-host-observer-early-no-override-suppressed', 'early-host-observer-air-suppressed',
        'early-host-observer-no-effects', 'early-host-observer-offline', 'early-terminal-byte7')
    $baselineAssertions = [ordered]@{
        'melee-retry-ack' = 'Native blank arguments or call count changed.'
        'reload-local-clear' = 'Native blank arguments or call count changed.'
        'early-sword-wire' = 'Sword contact lost byte6 bit0.'
        'early-reload-wire' = 'Reload contact lost byte6 bit0.'
        'early-host-request-bit' = 'Host ignored byte6 bit0.'
        'early-retry-preserves-bit' = 'Retry lost the early death bit.'
        'early-prior-sword' = 'Prior contact queued the wrong early death bit.'
        'early-prior-reload' = 'Prior contact queued the wrong early death bit.'
        'early-prior-knife' = 'Client observer retained stale early state.'
        'early-client-observer-set' = 'Client death prefix did not record the native early state.'
        'early-client-observer-clear' = 'Client death prefix did not record the native early state.'
        'early-host-observer-early' = 'Host observer selected the wrong terminal flags.'
        'early-host-observer-early-suppressed-override' = 'Host observer selected the wrong terminal flags.'
        'early-terminal-byte7' = 'Removal byte7 lost the early override despite midair suppression.'
    }
    $presentationCases = @(foreach ($route in @('terminal', 'direct')) {
        foreach ($mode in @('early', 'early-suppressed', 'ordinary', 'ordinary-suppressed', 'early-missing',
            'early-missing-suppressed', 'fallback', 'early-fallback', 'always-midair', 'no-effects',
            'early-bit-only', 'no-bits', 'death-only')) {
            if ($route -eq 'direct' -and $mode -in @('early-bit-only', 'no-bits', 'death-only')) { continue }
            "presentation-$route-$mode"
        }
    })
    $presentationAssertions = [ordered]@{
        'presentation-terminal-early' = 'Midair selection chose the wrong prefab.'
        'presentation-terminal-early-suppressed' = 'Midair selection produced the wrong spawn count.'
        'presentation-direct-early' = 'Midair selection chose the wrong prefab.'
        'presentation-direct-early-suppressed' = 'Midair selection produced the wrong spawn count.'
    }
}

function Read-Source([string]$Relative, [string]$Revision) {
    if ($Revision) {
        $lines = & git -C $project show ($Revision + ':' + $Relative)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $Relative at $Revision." }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $Relative))
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Read-Members([string]$Control, [string]$Relative, [string]$Text, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax error: $Relative" }
    $members = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    $selectedSpans = [Collections.Generic.HashSet[int]]::new()
    if ($Relative -ceq 'src/EtgMultiplayerProjectileReflectionNative.cs') {
        foreach ($opt in @('TrySendPendingProjectileReflectionGrant', 'TryResolveReflectionActor',
            'TryResolveReflectionShooter', 'PruneClientReflectionReports',
            'clientReflectionReportSweepAt', 'ForgetClientReflectionReport')) {
            if (@($members | Where-Object {
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $opt
                }
                return $_.Identifier.ValueText -ceq $opt
            }).Count -eq 1) {
                $Names += $opt
            }
        }
    }
    if ($Relative -ceq 'src/EtgMultiplayerVitals.cs' -and $Text.Contains('ProjectileContactRetrySeconds')) {
        $Names += @('ProjectileContactRetrySeconds', 'ProjectileContactLifetime',
            'expiredProjectileContacts', 'TickProjectileContactRetries')
    }
    if ($Relative -ceq 'src/EtgMultiplayerProjectiles.cs' -and $Text.Contains('private byte[] ProjectileChunkScratch')) {
        $Names = @($Names | Where-Object { $_ -notin @('perfArmsProjectileChunks','perfArmsProjectileRemove','PerfArmsProjectileChunkScratch') })
        $Names += @('projectileChunks','packedProjectileChunks','projectileRemovePacket','projectileImpactPacket','projectileExplosionPacket',
            'ProjectileChunkScratch','BroadcastProjectilePacket','RentHostNetworkProjectile','ReturnHostNetworkProjectile','RecycleHostProjectileStates',
            'MaxPooledNetworkProjectiles','hostProjectileStatePool','retiredHostProjectileStates','hostProjectileRetirementFrame',
            'HostProjectileDensityMidThreshold','HostProjectileDensityHighThreshold','HostProjectileBaseMinInterval',
            'HostProjectileMidDensityInterval','HostProjectileHighDensityInterval','HostProjectileMinCorrectionInterval',
            'HostProjectileNeedsSend','MarkHostProjectileSent','scratchSingleHostProjectile','HostProjectileKeepaliveSeconds','HostProjectileDriftUnits',
            'PendingProjectileExpirySeconds','RemoteProjectileExpirySeconds','RemoteProjectileExtrapolationLimit','InitialRemoteProjectileVelocity',
            'RentClientNetworkProjectile','ReturnClientNetworkProjectile','clientProjectileStatePool')
    }
    foreach ($name in $Names) {
        $nodes = @($members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0 -and $Relative -ceq 'src/EtgMultiplayerProjectileReflectionCallers.cs' -and
            $name -cin @('clientReflectionDeferredCalls', 'RememberDeferredClientEntry')) { continue }
        if ($nodes.Count -eq 0 -and $name -eq 'projectileTrailStoppingField') { continue }
        $expected = if ($name -ceq 'CaptureNativeReflectionFrame' -or
            ($name -ceq 'RetireHostProjectileReflection' -and $Text.Contains('bool destroyUnsettled'))) { 2 } else { 1 }
        if ($nodes.Count -ne $expected) { throw "Expected $expected member(s): $Control/$Relative/$name" }
        foreach ($node in $nodes) {
            if (-not $selectedSpans.Add($node.Span.Start)) { continue }
            $spans.Add([ordered]@{control=$Control;file=$Relative;member=$name;
                line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                start=$node.Span.Start;length=$node.Span.Length})
            $Text.Substring($node.Span.Start, $node.Span.Length)
        }
    }
}
function Write-ProductSlice([string]$Control, [string]$Revision) {
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $selections.Keys) {
        foreach ($piece in (Read-Members $Control ('src/' + $file) (Read-Source ('src/' + $file) $Revision) $selections[$file])) {
            $pieces.Add($piece)
        }
    }
    if ($MeleeBlank) {
        foreach ($entry in @(
            @('src/EtgMultiplayerVitals.cs', 'TickPlayerVitals', 'IsClient', 'private void TickMeleeContactRetry()'),
            @('src/EtgMultiplayerMod.cs', '', 'type == MsgProjectileContactAck',
                'private void HandleMeleeContactAck(byte[] data)'))) {
            $text = Read-Source $entry[0] $Revision
            $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
                $_.Condition.ToString() -ceq $entry[2] -and
                (-not $entry[1] -or $_.Parent.Parent.Identifier.ValueText -ceq $entry[1])
            })
            if ($nodes.Count -ne 1) { throw "Expected one production branch: $Control/$($entry[2])" }
            $node = $nodes[0]
            $length = $node.Statement.Span.End - $node.Span.Start
            $spans.Add([ordered]@{control=$Control;file=$entry[0];member=$entry[2];
                line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                start=$node.Span.Start;length=$length})
            $pieces.Add($entry[3] + '{')
            if (-not $entry[1]) { $pieces.Add('byte type = data[4];') }
            $pieces.Add($text.Substring($node.Span.Start, $length))
            $pieces.Add('}')
        }
    }
    $pieces.Add('} }')
    Write-Generated "$Control-product.cs" ($pieces -join "`n")
}
function Write-ScalarStubs {
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib; using UnityEngine;')
    foreach ($file in @('ProjectileReflectionNativeTests.cs', 'ProjectileReflectionAgunimStateTests.cs')) {
        $relative = 'tests/' + $file
        $text = Read-Source $relative ''
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        foreach ($node in $root.Members) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
                $node.Name.ToString() -ceq 'EtgMultiplayer') { continue }
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $node.Identifier.ValueText -ceq 'ReflectionNativeTestEntry') { continue }
            $piece = $text.Substring($node.Span.Start, $node.Span.Length)
            if ($piece.Contains('public static class Time {') -and !$piece.Contains('timeScale')) {
                $piece = $piece.Replace('public static class Time {', 'public static class Time { public static float timeScale = 1f, unscaledDeltaTime = 1f / 60f; public static int frameCount;')
            }
            if ($MeleeBlank) {
                $piece = $piece.Replace('public struct Vector3', 'public partial struct Vector3').Replace(
                    'public sealed class tk2dSpriteAnimator', 'public sealed partial class tk2dSpriteAnimator')
                if ($node.Identifier.ValueText -ceq 'SpeculativeRigidbody' -or $node.Identifier.ValueText -ceq 'Projectile') {
                    $component = @($node.Members | Where-Object { $_.Identifier.ValueText -ceq 'GetComponent' })
                    if ($component.Count -ne 1) { throw "Cannot replace scalar GetComponent model on $($node.Identifier.ValueText)." }
                    $piece = $piece.Remove($component[0].Span.Start - $node.Span.Start, $component[0].Span.Length)
                }
            }
            $pieces.Add($piece)
            $spans.Add([ordered]@{control='shared-fixture';file=$relative;member=$node.GetType().Name;
                line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                start=$node.Span.Start;length=$node.Span.Length})
        }
    }
    $pieces.Add('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $relative = 'tests/ProjectileReflectionTransportTests.cs'
    foreach ($piece in (Read-Members 'shared-fixture' $relative (Read-Source $relative '') @('Peer', 'Readiness', 'FindPeerBySlot'))) {
        if ($piece.Contains('private sealed class Peer')) {
            $piece = $piece.Replace('private sealed class Peer {', 'private sealed class Peer { public bool hasPos; public Vector3 netPos;')
            $piece = $piece.Replace("private sealed class Peer`r`n        {", "private sealed class Peer`r`n        { public bool hasPos; public Vector3 netPos;")
            $piece = $piece.Replace("private sealed class Peer`n        {", "private sealed class Peer`n        { public bool hasPos; public Vector3 netPos;")
        }
        $pieces.Add($piece)
    }
    $pieces.Add('} }')
    Write-Generated 'ScalarStubs.cs' ($pieces -join "`n")
}

function Write-NativeSword {
    $path = Join-Path $NativeRoot 'Gun.cs'
    $text = [IO.File]::ReadAllText($path)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'Gun' -and $_.Identifier.ValueText -ceq 'HandleHeroSwordSlash'
    })
    if ($nodes.Count -ne 1) { throw 'Cannot extract actual native sword method.' }
    $node = $nodes[0]
    $spans.Add([ordered]@{control='native-source';file=$path;member='HandleHeroSwordSlash';
        line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        start=$node.Span.Start;length=$node.Span.Length})
    Write-Generated 'NativeSword.cs' ('using System.Collections.Generic; using System.Collections.ObjectModel; using UnityEngine; public partial class Gun {' +
        $text.Substring($node.Span.Start, $node.Span.Length) + '}')
}

function Write-NativeKnife {
    $path = Join-Path $NativeRoot 'KnifeShieldEffect.cs'
    $text = [IO.File]::ReadAllText($path)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using UnityEngine; public partial class KnifeShieldEffect {')
    foreach ($name in @('HandleCollision', 'OnPreCollision', 'DestroyKnife')) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'KnifeShieldEffect' -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Cannot extract actual native knife method: $name" }
        $node = $nodes[0]
        $spans.Add([ordered]@{control='native-source';file=$path;member=$name;
            line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            start=$node.Span.Start;length=$node.Span.Length})
        $pieces.Add($text.Substring($node.Span.Start, $node.Span.Length))
    }
    $pieces.Add('}')
    Write-Generated 'NativeKnife.cs' ($pieces -join "`n")
}

function Write-NativeReload {
    $path = Join-Path $NativeRoot 'Gun.cs'
    $text = [IO.File]::ReadAllText($path)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $reload = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'Gun' -and $_.Identifier.ValueText -ceq 'Reload'
    })
    if ($reload.Count -ne 1) { throw 'Cannot extract native Reload.' }
    $branch = $reload[0].Body.Statements[0]
    if ($branch -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or
        $branch.Condition.ToString() -cne 'IsHeroSword && !HeroSwordDoesntBlank && !m_isCurrentlyFiring && !m_anim.IsPlaying(reloadAnimation)') {
        throw 'Cannot identify native HeroSword Reload branch.'
    }
    $spans.Add([ordered]@{control='native-source';file=$path;member='Reload/HeroSword branch only';
        line=$branch.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        start=$branch.Span.Start;length=$branch.Span.Length})
    Write-Generated 'NativeReload.cs' ('using UnityEngine; public partial class Gun { public bool Reload() {' +
        $text.Substring($branch.Span.Start, $branch.Span.Length) + 'otherReloadCalls++; return false; } }')
    $path = Join-Path $NativeRoot 'SilencerInstance.cs'
    $text = [IO.File]::ReadAllText($path)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'DestroyBulletsInRange'
    })
    if ($nodes.Count -ne 1) { throw 'Cannot extract native Silencer method.' }
    $node = $nodes[0]
    $spans.Add([ordered]@{control='native-source';file=$path;member='DestroyBulletsInRange';
        line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        start=$node.Span.Start;length=$node.Span.Length})
    Write-Generated 'NativeSilencer.cs' ('using System; using System.Collections.Generic; using System.Collections.ObjectModel;' +
        'using UnityEngine; public static class SilencerInstance {' + $text.Substring($node.Span.Start, $node.Span.Length) + '}')
}

function Read-PauseFixture {
    $text = Read-Source 'tests/ReflectionPauseRetirementTests.cs' ''
    if ($MeleeBlank) {
        $text = $text.Replace('public static class StaticReferenceManager', 'public static partial class StaticReferenceManager')
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $nodes = @($root.DescendantNodes() | Where-Object {
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq 'QueueProjectileContact') -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains 'localProjectileContacts'))
        } | Sort-Object { $_.Span.Start } -Descending)
        if ($nodes.Count -ne 2) { throw 'Cannot replace fixture contact stubs with production members.' }
        foreach ($node in $nodes) { $text = $text.Remove($node.Span.Start, $node.Span.Length) }
    }
    return $text
}

function Read-SwordWiring([string]$Control, [string]$Revision) {
    $text = Read-Source 'src/EtgMultiplayerProjectiles.cs' $Revision
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $methods = @{}
    foreach ($node in $root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
    }) { $methods[$node.Identifier.ValueText] = $node }
    $checks = [ordered]@{}
    if ($MeleeBlank) {
        $calls = @($methods['InstallProjectileHooks'].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -ceq 'InstallMeleeBlankHooks'
        })
        $checks['melee-installation-count'] = $calls.Count -eq $(if ($Revision -and -not $EarlyDeath) { 0 } else { 1 })
    }
    foreach ($entry in @(@('CreateRemoteProjectile', 'false'), @('PrepareRemoteProjectile', 'true'))) {
        $calls = @($methods[$entry[0]].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -ceq 'CreateRemoteProjectileCore' -and
            $_.ArgumentList.Arguments.Count -eq 2 -and
            $_.ArgumentList.Arguments[1].Expression.ToString() -ceq $entry[1]
        })
        $checks[$entry[0]] = $calls.Count -eq 1
    }
    $core = $methods['CreateRemoteProjectileCore']
    $staged = @($core.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq 'staged' -and
        @($_.Statement.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -ceq 'ApplyPreparedHide'
        }).Count -eq 1
    })
    $applies = @($core.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'ApplyProjectileVisual'
    })
    $checks['ordinary-apply-after-staged-return'] = $staged.Count -eq 1 -and $applies.Count -eq 1 -and
        $staged[0].Span.End -lt $applies[0].Span.Start -and
        @($staged[0].Statement.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] -and
            $_.Expression.ToString() -ceq 'true'
        }).Count -eq 1
    $commitApplies = @($methods['CommitPreparedGroupMember'].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'ApplyProjectileVisual'
    })
    $checks['commit-apply'] = $commitApplies.Count -eq 1
    $callerText = Read-Source 'src/EtgMultiplayerProjectileReflectionCallers.cs' $Revision
    $callerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($callerText).GetRoot()
    $callerMethods = @{}
    foreach ($node in $callerRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
    }) { $callerMethods[$node.Identifier.ValueText] = $node }
    $registrations = @($callerMethods['InstallProjectileReflectionCallerHooks'].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'PatchProjectileReflectionCaller' -and
        $_.ArgumentList.Arguments[1].Expression.ToString() -ceq 'typeof(Gun)' -and
        $_.ArgumentList.Arguments[2].Expression.ToString() -ceq '"HandleHeroSwordSlash"'
    })
    $checks['sword-caller-registration'] = $registrations.Count -eq 1
    $tailPatches = @($callerMethods['PatchProjectileReflectionTailCallSite'].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'harmony.Patch' -and
        $_.ArgumentList.Arguments[0].Expression.ToString() -ceq 'sword'
    })
    $checks['sword-tail-registration'] = $tailPatches.Count -eq 1
    $tailLookups = @($callerMethods['PatchProjectileReflectionTailCallSite'].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'AccessTools.DeclaredMethod' -and
        $_.ArgumentList.Arguments[0].Expression.ToString() -ceq 'typeof(Gun)' -and
        $_.ArgumentList.Arguments[1].Expression.ToString() -ceq '"HandleHeroSwordSlash"'
    })
    $checks['sword-tail-native-lookup'] = $tailLookups.Count -eq 1
    $nativeText = Read-Source 'src/EtgMultiplayerProjectileReflectionNative.cs' $Revision
    $nativeRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($nativeText).GetRoot()
    $before = @($nativeRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'BeforeProjectileReflection'
    })
    $forwards = @($before[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'ForwardClientReflectionRequest'
    })
    $checks['reflection-entry-forward-call'] = $forwards.Count -eq 1
    $prefix = @($nativeRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'ProjectileReflectionPrefix'
    })
    $beforeCalls = @($prefix[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'plugin.BeforeProjectileReflection'
    })
    $checks['actual-prefix-before-call'] = $beforeCalls.Count -eq 1
    $result.wiring += [ordered]@{control=$Control;checks=$checks}
    foreach ($name in $checks.Keys) { if (-not $checks[$name]) { throw "Missing sword wiring: $Control/$name" } }
}

function Compile-SwordFixture([string]$Control, [string[]]$Sources, [string[]]$Libraries,
    [string]$Framework, [string]$Executable, [string]$Main = $entryPoint) {
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $symbols = @('SWORD_ENTRY')
    if ($MeleeBlank) { $symbols += 'MELEE_BLANK' }
    if ($EarlyDeath) { $symbols += 'EARLY_DEATH' }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2).WithPreprocessorSymbols([string[]]$symbols)
    foreach ($path in $Sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $Framework $_ }) + $Libraries
    foreach ($path in $referencePaths) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName($Main)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        "$Control-sword-entry", $trees.ToArray(), $references.ToArray(), $compileOptions)
    $stream = [IO.File]::Create($Executable)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    $log = Join-Path $Out "$Control-compile.stdout.log"
    [IO.File]::WriteAllLines($log, [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.commands += [ordered]@{name="$Control-compile";program='Roslyn.Emit';
        language='CSharp7_2';sources=$Sources;references=@($references.Display);stdout=$log;success=$emitted.Success}
    if (-not $emitted.Success) { throw "$Control compilation failed; not a behavioral negative control." }
}

function Invoke-Recorded([string]$Name, [string]$Program, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    $start.WorkingDirectory = $Out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($environmentName in @('ETGM_BIRTH_GROUP_OFF', 'ETGM_SOURCE_CLOCK_LEGACY', 'ETGM_SOURCE_CLOCK_DIAG',
        'ETGM_SOURCE_CLOCK_TRACE', 'ETGM_REPLICA_LEGACY_CLOCK', 'ETGM_REPLICA_STARVE_DIAG',
        'ETGM_REPLICA_NO_JUMP_CAP', 'ETGM_REPLICA_VISUAL_ONLY')) { $start.Environment[$environmentName] = '0' }
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "$Name did not start." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $commandExit = $process.ExitCode
        $outputPath = Join-Path $Out "$Name.stdout.log"
        $errorPath = Join-Path $Out "$Name.stderr.log"
        [IO.File]::WriteAllText($outputPath, $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText($errorPath, $stderr.GetAwaiter().GetResult())
    } finally { $process.Dispose() }
    $record = [pscustomobject]@{name=$Name;program=$Program;arguments=$Arguments;exitCode=$commandExit;
        timedOut=$timedOut;stdout=$outputPath;stderr=$errorPath}
    $result.commands += $record
    Write-Host "$Name exit=$commandExit timedOut=$timedOut"
    if ($timedOut) { throw "$Name timed out; not a behavioral negative control." }
    return $record
}

function Test-FixtureResult($Run, [string]$Control, [string[]]$Cases, $Expected, [string]$Prefix) {
    $lines = @(Get-Content -LiteralPath $Run.stdout)
    $summary = @($lines | Where-Object { $_ -match ('^' + $Prefix + ' ') })
    if ($summary.Count -ne 1) { throw "$Control did not finish its fixture." }
    $match = [regex]::Match($summary[0], ('^' + $Prefix + ' cases=(\d+) failures=(\d+) errors=(\d+) native=false$'))
    if (-not $match.Success) { throw "$Control has an invalid summary." }
    $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $failures = [ordered]@{}
    foreach ($line in $outcomes | Where-Object { $_ -match '^FAIL ' }) {
        $failure = [regex]::Match($line, '^FAIL ([a-z0-9-]+) \| (.+)$')
        if (-not $failure.Success) { throw "$Control has an invalid failure record." }
        $failures[$failure.Groups[1].Value] = $failure.Groups[2].Value
    }
    $errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    $result.suites += [ordered]@{control=$Control;exitCode=$Run.exitCode;cases=[int]$match.Groups[1].Value;
        failures=$failures;errors=$errors;expectedAssertions=$Expected}
    if ([int]$match.Groups[1].Value -ne $Cases.Count -or $outcomes.Count -ne $Cases.Count -or
        @(Compare-Object ($Cases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
        [int]$match.Groups[2].Value -ne $failures.Count -or [int]$match.Groups[3].Value -ne $errors.Count) {
        throw "$Control did not execute the complete case set."
    }
    if ($errors.Count -ne 0) { throw "$Control runtime errors are not behavioral negative controls." }
    $expectedExit = if ($Expected.Count) { 1 } else { 0 }
    if ($Run.exitCode -ne $expectedExit -or $failures.Count -ne $Expected.Count) {
        throw "$Control did not produce the expected behavioral result."
    }
    foreach ($name in $Expected.Keys) {
        if ($failures[$name] -cne $Expected[$name]) { throw "$Control failed at the wrong assertion: $name" }
    }
}

try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve candidate HEAD.' }
    $result.baselineCommit = & git -C $project rev-parse --verify ($baselineRevision + '^{commit}')
    if ($LASTEXITCODE -ne 0) { throw "Cannot resolve baseline $baselineRevision." }
    if ($MeleeBlank) {
        $result.knifeDamageCommit = $null
        $result.knifeDamageSource = 'current_source'
        if ($KnifeDamageRevision) {
            $result.knifeDamageCommit = & git -C $project rev-parse --verify ($KnifeDamageRevision + '^{commit}')
            if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve KnifeDamageRevision.' }
            $result.knifeDamageSource = 'commit'
        }
    }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $fixture = Write-Generated 'ReflectionPauseRetirementTests.cs' (Read-PauseFixture)
    $stubs = Write-ScalarStubs
    $extraSources = @()
    if ($SwordEntry) {
        $result.wiring = @()
        $extraSources += Write-Generated 'ProjectileSwordEntryTests.cs' (Read-Source 'tests/ProjectileSwordEntryTests.cs' '')
        $extraSources += Write-NativeSword
    }
    if ($MeleeBlank) {
        $extraSources += Write-NativeKnife
        $extraSources += Write-NativeReload
    }
    if ($EarlyDeath) {
        $extraSources += Write-Generated 'ProjectileEarlyDeathTests.cs' (Read-Source 'tests/ProjectileEarlyDeathTests.cs' '')
        $presentationFixture = Write-Generated 'ProjectileEarlyDeathPresentationTests.cs' (
            Read-Source 'tests/ProjectileEarlyDeathPresentationTests.cs' '')
    }
    $libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        $path = Join-Path $Out $name
        $generated.Add($path)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $path
        $path
    })
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($control in @('candidate', 'baseline')) {
        $revision = if ($control -eq 'baseline') { $result.baselineCommit } else { '' }
        $source = Write-ProductSlice $control $revision
        $sources = @(foreach ($file in $complete) {
            $relative = 'src/' + $file
            $spans.Add([ordered]@{control=$control;file=$relative;member='COMPLETE_FILE';line=1})
            Write-Generated "$control-$file" (Read-Source $relative $revision)
        })
        if ($MeleeBlank -and ($control -eq 'candidate' -or $EarlyDeath)) {
            $relative = 'src/EtgMultiplayerMeleeBlank.cs'
            $spans.Add([ordered]@{control=$control;file=$relative;member='COMPLETE_FILE';line=1})
            $sources += Write-Generated "$control-EtgMultiplayerMeleeBlank.cs" (Read-Source $relative $revision)
            $relative = 'src/EtgMultiplayerKnifeDamage.cs'
            $knifeRevision = if ($control -eq 'baseline') { $revision } else { $result.knifeDamageCommit }
            $spans.Add([ordered]@{control=$control;file=$relative;member='COMPLETE_FILE';line=1;
                source=$(if ($knifeRevision) { 'commit' } else { 'current_source' });revision=$knifeRevision})
            $sources += Write-Generated "$control-EtgMultiplayerKnifeDamage.cs" (Read-Source $relative $knifeRevision)
        }
        $exe = Join-Path $Out "$control.exe"
        $generated.Add($exe)
        if ($SwordEntry) {
            Read-SwordWiring $control $revision
            Compile-SwordFixture $control (@($source, $fixture, $stubs) + $sources + $extraSources) $libraries $framework $exe
        } else {
            $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
                "/main:$entryPoint", "/out:$exe", "/reference:$(Join-Path $framework 'System.dll')",
                "/reference:$(Join-Path $framework 'System.Core.dll')") + @($libraries | ForEach-Object { "/reference:$_" }) +
                @($source, $fixture, $stubs) + $sources
            $compile = Invoke-Recorded "$control-compile" (Join-Path $framework 'csc.exe') $arguments
            if ($compile.exitCode -ne 0) { throw "$control compilation failed; not a behavioral negative control." }
        }
        if ($EarlyDeath) {
            $relative = 'src/EtgMultiplayerProjectilePresentation.cs'
            $pieces = @(Read-Members $control $relative (Read-Source $relative $revision) `
                @('ReplayRemoteProjectileTerminal', 'ReplayRemoteProjectileMidair'))
            $presentationSource = Write-Generated "$control-presentation.cs" (
                'using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
                ($pieces -join "`n") + '} }')
            $presentationExe = Join-Path $Out "$control-presentation.exe"
            $generated.Add($presentationExe)
            Compile-SwordFixture "$control-presentation" @($presentationSource, $presentationFixture) @() $framework `
                $presentationExe 'ProjectileEarlyDeathPresentationTests'
        }
        if (-not $CompileOnly) {
            $run = Invoke-Recorded "$control-test" $exe @()
            $expected = if ($control -eq 'baseline') { $baselineAssertions } else { [ordered]@{} }
            Test-FixtureResult $run $control $allCases $expected $summaryPrefix
            if ($EarlyDeath) {
                $run = Invoke-Recorded "$control-presentation-test" $presentationExe @()
                $expected = if ($control -eq 'baseline') { $presentationAssertions } else { [ordered]@{} }
                Test-FixtureResult $run "$control-presentation" $presentationCases $expected 'EARLY_PRESENTATION'
            }
        }
    }
    $result.status = if ($CompileOnly) { 'COMPILE_ONLY_BEHAVIOR_NOT_RUN' } else { 'PASS_OFFLINE_CANDIDATE_AND_BASELINE_NEGATIVE' }
    $exitCode = 0
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) {
            throw 'Cleanup is outside the owned TEMP child.'
        }
        Assert-PlainAncestors $Out
        $outputItem = Get-Item -LiteralPath $Out -Force
        if (-not $outputItem.PSIsContainer -or
            (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
            throw 'Output ownership changed.'
        }
        $canWriteResult = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidateProcess = $_
            $usesOutput = $candidateProcess.ExecutablePath -and
                $candidateProcess.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidateProcess.CommandLine) {
                foreach ($path in $generated) {
                    if ($candidateProcess.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'Generated output still has a live consumer.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ine $Out) { throw 'Cleanup path escapes owned output.' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            $item = Get-Item -LiteralPath $resolved -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
                throw 'Generated file type or ownership changed.'
            }
            $removable.Add($resolved)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_GENERATED_SOURCES_EXECUTABLES_AND_LIBRARY_COPIES; RETAINED_LOGS_SPANS_RESULT'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $exitCode = 1
    }
    if ($canWriteResult) {
        try {
            foreach ($name in @('spans.json', 'result.json')) {
                if (Test-Path -LiteralPath (Join-Path $Out $name)) { throw 'Evidence path unexpectedly exists.' }
            }
            $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
            $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
        } catch { $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message; $exitCode = 1 }
    } else { $result.evidenceWrite = 'BLOCKED: output ownership could not be verified.'; $exitCode = 1 }
    $result | ConvertTo-Json -Depth 8
}
exit $exitCode
