#requires -Version 7.0
param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = Join-Path $project 'src'
$build = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + [IO.Path]::DirectorySeparatorChar
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $build ('h2-transport-' + [Guid]::NewGuid().ToString('N')) }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $out)) {
    throw 'OutputDirectory must be a fresh directory under build.'
}
$null = New-Item -ItemType Directory -Path $out
$extraction = Join-Path $out 'Product.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $extraction -Members @{
    'EtgMultiplayerSession.cs' = @('PeerTimeout', 'DropConnection', 'CloseHostPeer', 'ReleaseDrillRoomsOnDisconnect')
    'EtgMultiplayerFoyerLobby.cs' = @('TryHoldLobbySeat')
    'EtgMultiplayerSessionAuthorityAccess.cs' = @('MsgHello')
    'EtgMultiplayerFoyerBossRush.cs' = @('HasPendingLobbyRemovalForHandle')
    'EtgMultiplayerReconnect.cs' = @('ResetCurrentClientForReconnect')
    'EtgMultiplayerModNetworkHeartbeat.cs' = @('TransportKind')
    'EtgMultiplayerSteamBridge.cs' = @('pendingInboundHandshakeAt', 'expiredInboundHandshakes',
        'HandleSteamClientPeerTimeout', 'HandleSteamHostPeerDisconnected', 'NoteSteamInboundConnected',
        'TickSteamInboundHandshakeTimeout')
}
$session = [IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerSession.cs'))
$hello = [regex]::Matches($session, '(?ms)^            if \(type == MsgHello\)\r?\n            \{.*?^            \}')
if ($hello.Count -ne 1) { throw 'Expected one Hello dispatch branch.' }
$identity = [IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerIdentity.cs'))
$helloFields = [regex]::Matches($identity, '(?m)^\s*internal const byte MsgHello\s*=\s*[^;]+;')
if ($helloFields.Count -ne 1) { throw 'Expected exactly one current MsgHello opcode' }
$helloOpcode = $helloFields[0].Value
$product = [IO.File]::ReadAllText($extraction).Replace('EtgMultiplayer.ParticipantIdentityFlow.MsgHello','ParticipantIdentityFlow.MsgHello') + @"
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
    private sealed class ParticipantIdentityFlow {
        $helloOpcode
    }
    private void DispatchHelloFixture(byte type, byte[] data, PeerHandle from) {
$($hello[0].Value)
    }
} }
"@

$controls = @(
    @{ name = 'candidate'; expected = 'PASS BUG-11/30/31/32' },
    @{ name = 'skip-ping-cleanup'; before = 'ClearPingSnapshot();'; after = ''; pick = 'first'; expected = 'FAIL bug11-world-cleanup' },
    @{ name = 'forget-before-close'; before = 'activeTransport.Close(handle, close);'; after = 'hybridHostTransport.ForgetPeer(handle); activeTransport.Close(handle, close);'; expected = 'FAIL bug30-close-uses-original-route' },
    @{ name = 'close-kick'; before = 'if (reason != "removed") CloseHostPeer(handle, reason);'; after = 'CloseHostPeer(handle, reason);'; expected = 'FAIL bug30-kick-route-still-live' },
    @{ name = 'close-before-unbind'; before = 'steamSocketsBoundPeer = default(PeerHandle);'; after = ''; expected = 'FAIL bug31-unbind-close-notify-order' },
    @{ name = 'close-udp'; before = 'if (activeTransportKind != TransportKind.Steam) return;'; after = 'if (activeTransportKind != TransportKind.Steam) { activeTransport.Close(manualPeer, DisconnectReason.Timeout); return; }'; expected = 'FAIL bug31-close-sockets-only' },
    @{ name = 'skip-session-failure'; before = 'steamLobby.NoteSessionFailure("peer-timeout");'; after = ''; expected = 'FAIL bug31-schedules-reconnect' },
    @{ name = 'double-suspend-during-reconnect'; before = '&& steamLobby.Phase != SteamLobbyPhase.Reconnecting)'; after = '|| true)'; expected = 'FAIL bug31-no-double-suspend-during-reconnect' },
    @{ name = 'leak-disconnected-handshake'; before = 'pendingInboundHandshakeAt.Remove(handle);'; after = ''; pick = 'first'; expected = 'FAIL bug32-disconnect-without-business-peer' },
    @{ name = 'ignore-loading-grace'; before = 'if (now < steamTimeoutGraceUntil) return;'; after = ''; expected = 'FAIL bug32-loading-grace' },
    @{ name = 'keep-half-open'; before = 'steamSocketsTransport.Close(handle, DisconnectReason.Timeout);'; after = ''; expected = 'FAIL bug32-rejected-hello-expires-and-forgets-origin' },
    @{ name = 'remove-hello-before-admit'; before = '&& (peers.ContainsKey(from) || HasPendingLobbyRemovalForHandle(from)))'; after = ')'; expected = 'FAIL bug32-rejected-hello-stays-tracked' },
    @{ name = 'skip-forget-origin-on-timeout'; before = 'if (hybridHostTransport != null) hybridHostTransport.ForgetPeer(handle);'; after = ''; expected = 'FAIL bug32-rejected-hello-expires-and-forgets-origin' }
)
$sources = @('EtgMultiplayerTransport.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerHybridTransport.cs',
    'EtgMultiplayerSteamLobby.cs' | ForEach-Object {
        $leaf=$_
        $hit=@(Get-ChildItem -LiteralPath $source -Recurse -File -Filter $leaf)
        if($hit.Count -ne 1){throw "Expected exactly one reconnect source: $leaf"}
        $hit[0].FullName
    })
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($control in $controls) {
    $variant = $product
    if ($control.before) {
        $matches = [regex]::Matches($product, [regex]::Escape($control.before))
        $expectedMatches = if ($control.pick) { 2 } else { 1 }
        if ($matches.Count -ne $expectedMatches) { throw "Mutation target missing or ambiguous: $($control.name)" }
        $target = $matches[0]
        $variant = $product.Remove($target.Index, $target.Length).Insert($target.Index, $control.after)
    }
    $generated = Join-Path $out "$($control.name).cs"
    [IO.File]::WriteAllText($generated, $variant)
    $exe = Join-Path $out "$($control.name).exe"
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 -nowarn:0414,0649 -target:exe "-out:$exe" @sources `
        (Join-Path $PSScriptRoot '../../offline/Networking/restored/H2TransportReconnectTests.cs') $generated
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $($control.name)" }
    $result = @(& $exe)
    $exitCode = if ($control.before) { 1 } else { 0 }
    if ($LASTEXITCODE -ne $exitCode -or $result.Count -ne 1 -or $result[0] -cne $control.expected) {
        throw "$($control.name): unexpected exit=$LASTEXITCODE result=$result"
    }
    Write-Output "$($control.name): $result"
}
Write-Output "H2 transport: candidate and $($controls.Count - 1) negative controls verified; $out"
exit 0
