#requires -Version 7.0
param([string]$ProductRoot = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))), [string]$Revision, [switch]$NegativeControls)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$ProductRoot = (Resolve-Path -LiteralPath $ProductRoot).Path
if ((Split-Path -Leaf $ProductRoot) -eq 'src') { $ProductRoot = Split-Path -Parent $ProductRoot }
if ($Revision) {
    $commit = git -C $ProductRoot rev-parse --verify --end-of-options "$Revision^{commit}"
    if ($LASTEXITCODE) { throw "Invalid product revision: $Revision" }
    $sourcePaths = @(git -C $ProductRoot ls-tree -r --name-only $commit -- src)
    if ($LASTEXITCODE) { throw "Cannot list src at $Revision" }
} else {
    $sourcePaths = @(Get-ChildItem -LiteralPath (Join-Path $ProductRoot 'src') -Recurse -File -Force -Filter '*.cs' |
        ForEach-Object { [IO.Path]::GetRelativePath($ProductRoot, $_.FullName) })
}
function Get-ProductText([string]$path) {
    if ($path -eq 'etg-test-lab/support/steam-sockets/FakeBridgeExports.cs') {
        if ($Revision -and !(git -C $ProductRoot ls-tree --name-only $commit -- $path)) {
            $path = 'tests/steam-sockets/FakeBridgeExports.cs'
        }
    } else {
        $hits = $sourcePaths.Where({ [IO.Path]::GetFileName($_) -eq $path })
        if ($hits.Count -ne 1) { throw "Expected one $path under src, found $($hits.Count)" }
        $path = $hits[0]
    }
    if (!$Revision) {
        return [IO.File]::ReadAllText((Join-Path $ProductRoot $path))
    }
    $lines = git -C $ProductRoot show "${commit}:$path"
    if ($LASTEXITCODE) { throw "Missing $path at $Revision" }
    return $lines -join "`n"
}
# Keep complete production members, including both SDK membership overloads. Unity-specific
# peers of these methods are supplied by the fixture; selecting a member is not a behavior check.
$currentDirectory = (Get-ProductText 'EtgMultiplayerSteamDirectory.cs').Contains('class SteamDirectoryCoordinator')
function Get-PluginMembers([string]$file, [string[]]$names, [string]$type = 'EtgMultiplayerPlugin') {
    $text = Get-ProductText "EtgMultiplayer$file.cs"
    $projectDirectory = $file -eq 'SteamDirectory' -and $currentDirectory
    if ($projectDirectory) { $type = 'SteamDirectoryCoordinator' }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $class = $root.DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq $type -and $_.Members }
    foreach ($name in $names) {
        $found = @($class.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if (!$found.Count) { throw "Missing product member: $file.$name" }
        foreach ($member in $found) {
            $code = $member.ToString()
            if ($projectDirectory) {
                $ports = @{ Lobby='steamLobby'; LobbyId='steamLobbyId'; HasLobby='SteamHasLobby'; Removed='lobbyRemovedSteamIds.Contains'; IsHostSide='SteamIsHostSide'; Started='sessionStarted'; Returning='lobbyReturning'; Stage='lobbyStage'; AllowMidRunJoin='allowMidRunJoin'; AllowJoinHere='MidRunJoinAllowedInCurrentScene'; OccupiedSeats='OccupiedRunSeats'; EntryCommitted='teamEntryCommitted'; Difficulty='GetAuthoritativeLobbyDifficultyPresetCode'; RecoveryFormat='RecoveryFormat'; Content='LocalContentFingerprint'; OwnId='OwnSteamId'; BridgeRoot='SteamSocketsBridgeRoot'; Disposition='steamRoomDisposition'; RefreshRoster='RefreshSteamRoster'; Notice='SetSteamNotice'; Text='MenuText' }
                foreach ($key in $ports.Keys) { $code = $code -creplace ('\bport\.' + $key + '\b'), $ports[$key] }
                $code = $code -creplace '\bRoomVisibility\b(?!\s*\{)', 'steamRoomVisibility'
            }
            $code
        }
    }
}
$hasDifficulty = (Get-ProductText 'EtgMultiplayerSteamDirectory.cs').Contains('private void PublishSteamDifficulty(')
$hasDirectoryOwner = (Get-ProductText 'EtgMultiplayerSteamDirectory.cs').Contains('SteamRoomDirectoryVisibilityCore steamDirectoryVisibility')
$hasRoomDisposition = (Get-ProductText 'EtgMultiplayerSteamBridge.cs').Contains('SteamRoomDispositionCore steamRoomDisposition')
$transportRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText 'EtgMultiplayerSteamTransport.cs')).GetRoot()
$legacy = @($transportRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'SteamP2PTransport' })
if ($legacy.Count -ne 1) { throw "Expected one product SteamP2PTransport, found $($legacy.Count)" }
$topLevelLegacy = $legacy[0].Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]
$transportHost = if ($topLevelLegacy) { 'HostContinuation' } else { 'SteamTransport' }
$hasTransportSlots = (Get-ProductText "EtgMultiplayer$transportHost.cs").Contains('SteamBackendTransportSlotsCore steamBackendTransportSlots')
$topLevelSlots = $hasTransportSlots -and (Get-ProductText 'EtgMultiplayerSteamBackendTransportSlotsCore.cs').Contains('internal sealed class SteamBackendTransportSlotsCore')
$hasReadiness = $hasDifficulty -and (Get-ProductText 'EtgMultiplayerFoyerLobby.cs').Contains('LobbyReadinessCore lobbyReadiness')
$late = Get-PluginMembers Mod 'LateUpdate'
$members = @(
    if ($hasDirectoryOwner) { Get-PluginMembers SteamDirectory 'steamDirectoryVisibility' }
    if ($hasRoomDisposition) { Get-PluginMembers SteamBridge 'steamRoomDisposition' }
    if ($hasReadiness) { Get-PluginMembers FoyerLobby 'lobbyReadiness' }
    if ($hasTransportSlots) {
        Get-PluginMembers $transportHost 'steamBackendTransportSlots'
        # Only older revisions have the nested owner. Compile the full current unit below.
        if (!$topLevelSlots) {
            'private sealed class SteamBackendTransportSlotsCore {'
            Get-PluginMembers SteamBackendTransportSlotsCore @('steamTransport','steamSocketsTransport','Legacy','Sockets','InstallSockets') SteamBackendTransportSlotsCore
            '}'
        }
    }
    if ($hasDifficulty) {
        Get-PluginMembers SteamDirectory @('PublishSteamDifficulty','steamPublishedDifficulty','steamDifficultyRetryAt')
        Get-PluginMembers FoyerLobby @('GetAuthoritativeLobbyDifficultyPresetCode','lobbyDifficulty','lobbyDifficultyKnown')
    }
    # The fixture has no Unity peer objects; admission consults only the handle keys.
    'private readonly Dictionary<PeerHandle, object> peers = new Dictionary<PeerHandle, object>();'
    # The room fixture never queues projectile removals, so this LateUpdate step has no work.
    'private void FlushPlainProjectileRemoves() { }'
    $late
    if ($late -match '\bTickLateGameplay\s*\(') { Get-PluginMembers Mod 'TickLateGameplay' }
    Get-PluginMembers ModNetworkHeartbeat @('ActiveSteamTransportCapability','SelectedSteamBackendKind','requestedSteamBackend','connectionState')
    Get-PluginMembers SteamBridge @('BeginSteamHostListener','StartSteamClientConnect','AdmitSteamIncoming','RefuseSteamIncoming','SteamIdText','SteamIsHostSide','OwnSteamId','SteamHasLobby',
        'SteamSocketsConnectTimeoutSeconds','SteamSocketsPendingInboundLimit','SteamSocketsVirtualPort','steamSocketsOperation','steamSocketsAttempt','steamSocketsAttemptHost','steamSocketsFlow',
        'steamSocketsIncomingRefused','steamSocketsAttemptsStarted','steamSocketsRoomPolicy','steamError','steamLobbyId','steamLobby','BeginSteamHostLobby','HandleSteamLobbyCreated',
        'PublishSteamMetadata','WriteSteamMetadata','VerifySteamMetadataReadback','steamContentHash','steamHostId','steamOperation','steamOperationDeadline','steamPendingCreates',
        'steamMetadataPublished','steamCreateResults')
    Get-PluginMembers $transportHost @('steamSocketsTransport','steamTransport')
    Get-PluginMembers SteamDirectory @('ReadDirectoryRoom','DirectoryFriends','ValidateSteamRoomAuthority','ChangeSteamVisibility','SteamVisibilityChangeAvailable','SetSteamRoomJoinable','TrySetSteamRoomJoinable','PublishSteamDiscovery',
        'PublishSteamRecoveryMembers','TickSteamRoomPublication','DirectoryRefreshSeconds','steamPublishedSeats',
        'IsActualSteamMember','IsExpectedSteamMember','IsSteamControlPeer','steamRoomName','DiscoveryMod','steamRoomPublicationPending','steamRoomPublicationAt',
        'steamParticipantBindings','steamMembershipSnapshot','steamMembershipLobby','steamMembershipSession','steamMembershipOperation')
    if ($currentDirectory) { 'private SteamRoomVisibility steamRoomVisibility { get { return steamDirectoryVisibility.RoomVisibility; } }' }
    else { Get-PluginMembers SteamDirectory 'steamRoomVisibility' }
    if ($currentDirectory -or (Get-ProductText 'EtgMultiplayerSteamDirectory.cs').Contains('private bool RefreshSteamMembership(')) {
        Get-PluginMembers SteamDirectory @('RefreshSteamMembership','ExpectedSteamLobbyMember','SteamMembershipRefreshSeconds',
            'steamMembershipOrder','steamMembershipNames','steamMembershipPublishedVersion')
        if (!$hasDirectoryOwner) { Get-PluginMembers SteamDirectory 'steamMembershipRefreshAt' }
    } else { Get-PluginMembers SteamDirectory @('steamMembershipFrame','steamMembershipOwnId') }
    if ((Get-ProductText 'EtgMultiplayerSteamBridge.cs').Contains('private sealed class SteamLobbyCalls<T>')) {
        Get-PluginMembers SteamBridge 'SteamLobbyCalls'
    }
    if ((Get-ProductText 'EtgMultiplayerSteamBridge.cs').Contains('private static ulong OwnSteamIdValue(')) {
        Get-PluginMembers SteamBridge @('OwnSteamIdValue','cachedOwnSteamId','cachedOwnSteamIdText')
        'private static void ResetFixtureSteamIdentity() { cachedOwnSteamId = 0; cachedOwnSteamIdText = ""; }'
    } else { 'private static void ResetFixtureSteamIdentity() { }' }
    Get-PluginMembers FoyerLobby 'lobbyRemovedSteamIds'
    Get-PluginMembers RecoveryState 'RecoveryFormat'
)
$plugin = "using System; using System.Collections.Generic; using System.Globalization; using System.Text; using Steamworks; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n}}"
$policy = Get-ProductText 'SteamSocketsRoomPolicy.cs'
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText 'SteamRoomListing.cs')))
if ($hasDifficulty) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText 'EtgMultiplayerDifficultyRules.cs')))
}
foreach ($name in 'ConnectionStateCore','SteamLobby','SteamRejoinRules','SteamParticipantBindings','SteamConnectFlow','Transport','TransportPolicy','SteamSocketsTransport','SteamSocketsNative','Protocol','ReliableStream') {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText "EtgMultiplayer$name.cs")))
}
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText 'etg-test-lab/support/steam-sockets/FakeBridgeExports.cs')))
$roomFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../contracts/fixtures/SteamSocketsRoomPolicyTests.cs'))
if ($topLevelLegacy) {
    # Keep the unchanged, throwing legacy stand-in at the production type's namespace scope.
    $fixtureRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($roomFixture).GetRoot()
    $stubs = @($fixtureRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'SteamP2PTransport' -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($stubs.Count -ne 1) { throw "Expected one nested legacy fixture, found $($stubs.Count)" }
    $stub = $stubs[0]
    $roomFixture = $roomFixture.Remove($stub.SpanStart, $stub.Span.Length).Insert($stub.Parent.SpanStart, $stub.ToString() + [Environment]::NewLine)
}
$ownerUnits = @(
    if ($topLevelSlots) { 'SteamBackendTransportSlotsCore' }
    if ($hasDirectoryOwner) { 'SteamRoomDirectoryVisibilityCore' }
    if ($hasRoomDisposition) { 'SteamRoomDispositionCore' }
    if ($hasReadiness) { 'LobbyReadinessCore' }
)
foreach ($name in $ownerUnits) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText "EtgMultiplayer$name.cs")))
}
if ($hasTransportSlots) {
    $roomFixture = $roomFixture.Replace('steamSocketsTransport = new SteamSocketsTransport(bridge.Exports,',
        'steamBackendTransportSlots.InstallSockets(bridge.Exports,')
}
if ($hasDirectoryOwner) {
    # Migrate only fixture setup writes, not product text or assertions.
    $roomFixture = $roomFixture.Replace('steamRoomVisibility = SteamRoomVisibility.Friends;',
        'steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Friends);').Replace(
        'p.steamRoomVisibility = SteamRoomVisibility.Public;', 'p.steamDirectoryVisibility.SelectRoomVisibility(SteamRoomVisibility.Public);')
}
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($roomFixture))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$base = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RoomPolicy', $trees.ToArray(), $refs.ToArray(), $options)
function Invoke-Suite([string]$name, [string]$pluginText, [string]$policyText, [string]$expectedFailure) {
    $compilation = $base.WithAssemblyName("RoomPolicy_$name").AddSyntaxTrees(
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pluginText), [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($policyText))
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $compilation.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
        $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        try { $type::RunRoomPolicyTests($name) }
        catch {
            if (!$expectedFailure -or $_.Exception.GetBaseException().Message -cne $expectedFailure) { throw }
            "EXPECTED REGRESSION $name : $expectedFailure"
            return
        }
        if ($expectedFailure) { throw "Undetected negative control: $name" }
    } finally { $stream.Dispose() }
}
"SPEC: send rates are per-connection bytes/second (0 = unset); listener starts relay-only, ICE only for an eligible current friend in a friends room; flush schedules buffered messages, not proof of delivery."
"EXEC: product plugin methods, membership/room policy and managed adapter; in-memory SDK/exports. Listener DTO exposes rates, not native ICE configuration; the birth producer supplies one managed send."
Invoke-Suite Current $plugin $policy
if ($NegativeControls) {
    # Mutate only the in-memory copies. A compilation failure cannot satisfy a control.
    Invoke-Suite TrustAnyOwner $plugin ($policy.Replace('SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID == remote.m_SteamID', 'true')) 'owner changed before reconnect'
    Invoke-Suite TrustRemoved ($plugin.Replace('&& !lobbyRemovedSteamIds.Contains(id)', '&& true')) $policy 'removed friend is control-only'
    $birth = 'FlushBirthGroupBatch(false);'; $flush = 'if (steamSocketsTransport != null) steamSocketsTransport.FlushFrame();'
    $swapped = $late.Replace($birth,'/* birth */').Replace($flush,$birth).Replace('/* birth */',$flush)
    Invoke-Suite FlushTooEarly ($plugin.Replace($late,$swapped)) $policy 'this frame must submit birth before flushing its connection'
}
'UNITY/STEAM: NOT RUN. Managed adapter requests observed at fake exports, no live SDK, real route, public IP, arrival, Unity frame timing or WINDOW.'
