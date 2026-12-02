#requires -Version 7.0
param([string]$ProductRoot = (Split-Path -Parent $PSScriptRoot), [string]$Revision)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
if ($Revision) {
    $commit = git -C $ProductRoot rev-parse --verify --end-of-options "$Revision^{commit}"
    if ($LASTEXITCODE) { throw "Unknown revision: $Revision" }
}
function Source([string]$name) {
    if (!$Revision) { return [IO.File]::ReadAllText((Join-Path $ProductRoot "src/$name.cs")) }
    $lines = git -C $ProductRoot show "${commit}:src/$name.cs"
    if ($LASTEXITCODE) { throw "Missing $name at $Revision" }
    $lines -join "`n"
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$text) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options) }
function Members($tree,[string[]]$names) {
    $class = $tree.GetRoot().DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Members }
    foreach ($name in $names) {
        $found = @($class.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if (!$found.Count) { throw "Missing member: $name" }
        $found
    }
}
$bridge = Tree (Source EtgMultiplayerSteamBridge)
$directory = Tree (Source EtgMultiplayerSteamDirectory)
$install = Members $bridge 'InstallSteamBridge'
$registration = $install.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString().Contains('steamRoomPresence.Install(') }
$members = @(
    Members $bridge @('RefreshSteamRoster','TickSteamRoster','LeaveSteamLobby','OnSteamGameLobbyJoinRequested','ConsumePendingSteamInvite','ConsumeSteamMenuAction','SteamQueueColdStartInvite','steamLobby','steamLobbyId','steamColdStartLobby','steamColdStartQueued','steamRosterText','steamRosterCount','steamRosterMembers','steamRosterAt','steamOperation','steamOperationDeadline','steamError','steamInvites','steamLeaves','pendingSteamMenuAction')
    if ($bridge.GetRoot().DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'LeaveLegacyPublicRoom' -and $_.Body }) { Members $bridge 'LeaveLegacyPublicRoom' }
    Members $bridge @('SteamSessionTeardown','steamBridgeInstalled','steamNotice','steamNoticeUntil')
    Members (Tree (Source EtgMultiplayerTeamEntry)) 'LeaveNetworkSession'
    Members (Tree (Source EtgMultiplayerMod)) @('ResetLocalSessionState','ClearManualPeer','IsClient','manualPeer','HasManualPeer')
    Members $directory @('ClearSteamParticipantBindings','ValidateSteamRoomAuthority','steamRoomPublicationPending','steamRoomPublicationAt','directoryMarkerAt','steamParticipantBindings','DiscoveryMod')
    if ($directory.ToString().Contains('private bool RefreshSteamMembership(')) {
        Members $directory @('RefreshSteamMembership','SteamMembershipRefreshSeconds','steamMembershipSnapshot','steamMembershipOrder',
            'steamMembershipNames','steamMembershipRefreshAt','steamMembershipLobby','steamMembershipSession','steamMembershipOperation','steamMembershipPublishedVersion')
    } else { Members $directory 'steamMembershipFrame' }
    if ($registration) { Members $bridge @('ReceiveSteamLobbyInvite','steamRoomPresence') }
) | ForEach-Object ToString
# Replay only the presence handler registration from the real installer. Availability exercises the entire installer/rollback.
$wiring = 'private void InstallSteamBridge() { ' + ($registration -join "`n") + ' }'
$tick = Members $bridge 'TickSteamBridge'
if ($tick.ToString() -notmatch '\bTickSteamRoster\(\);') { throw 'Roster no longer follows the normal bridge tick.' }
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add((Tree ('using System; using System.Collections.Generic; using System.Globalization; using System.Text; using Steamworks; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $wiring + "`n" + ($members -join "`n") + '}}')))
foreach ($name in 'EtgMultiplayerProtocol','EtgMultiplayerTransport','EtgMultiplayerReliableStream','EtgMultiplayerSteamLobby','EtgMultiplayerSteamRejoinRules','EtgMultiplayerSteamParticipantBindings') { $trees.Add((Tree (Source $name))) }
if (($members -join "`n").Contains('stateCoalescer.Clear()')) {
    $trees.Add((Tree (Source EtgMultiplayerTransportPolicy)))
    $trees.Add((Tree (Source EtgMultiplayerStateCoalesce)))
    $trees.Add((Tree 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private readonly StateFrameCoalescer stateCoalescer = new StateFrameCoalescer(); } }'))
}
if ($registration) { $trees.Add((Tree (Source SteamRoomPresence))) }
$trees.Add((Tree ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SteamRoomPresenceTests.cs')))))
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator) | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
$build = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PresenceTests', $trees.ToArray(), $refs, [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
$stream = [IO.MemoryStream]::new()
try {
    $result = $build.Emit($stream)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
    $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $errors = $type::RunPresenceTests()
    if ($errors) { throw "$errors named presence cases failed at $Revision" }
} finally { $stream.Dispose() }
