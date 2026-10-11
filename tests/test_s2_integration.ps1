param([string]$OutputDirectory = '', [string]$SourceRoot = '', [switch]$RegressionOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $SourceRoot) { $SourceRoot = $root }
elseif (-not $RegressionOnly) { throw 'Alternate product sources require -RegressionOnly' }
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root ('build/next-round/s2-integration-' +
        (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $root 'build/next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside build/next-round' }
if (Test-Path -LiteralPath $out) { throw 'Existing evidence is preserved' }
$null = New-Item -ItemType Directory -Path $out
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$specs = @(
    @{Path='src/EtgMultiplayerMod.cs'; Methods=@('SendTo','TrySendTo','InnerTypeOf','ChannelIdOf','PeerSendable','NoteUntoleratedDrop','ProcessTransportRecovery','BroadcastPacket')},
    @{Path='src/EtgMultiplayerGoopBaseline.cs'; Methods=@('BaselineTransfers','TickGoopBaselineOutbox','BaselineStreamPeer','CanOpenBaselineTransfers','OpenBaselineTransfers','ClearGoopBaselineSender')},
    @{Path='src/EtgMultiplayerSession.cs'; Methods=@('DropConnection','DiscardConnectionWork')},
    @{Path='src/EtgMultiplayerFoyerLobby.cs'; Methods=@('TryHoldLobbySeat')},
    @{Path='src/EtgMultiplayerWorld.cs'; Methods=@('TrySendWorldPacketToPeer')}
)
if ($RegressionOnly) {
    $oldMod = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerMod.cs'))
    if ($oldMod.Contains('private bool PeerLocalBulkPaused(')) { $specs[0].Methods += 'PeerLocalBulkPaused' }
}
foreach ($spec in $specs) {
    $body = [IO.File]::ReadAllText((Join-Path $SourceRoot $spec.Path))
    foreach ($name in $spec.Methods) {
        $pattern = '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\b.*?^        \{.*?^        \}'
        $found = [regex]::Matches($body, $pattern)
        # These helpers did not exist before S2. The common regression cases do not
        # call them directly; no replacement implementation is supplied for old code.
        if ($RegressionOnly -and $found.Count -eq 0 -and $name -in @(
            'ProcessTransportRecovery','CanOpenBaselineTransfers','ClearGoopBaselineSender')) { continue }
        if ($found.Count -ne 1) { throw "Extraction mismatch: $($spec.Path) $name" }
        $pieces.Add($found[0].Value)
    }
}
$constants = @(
    @{Path='src/EtgMultiplayerWorld.cs'; Names=@('MsgWorldEnvelope','WorldEnvelopeSize')},
    @{Path='src/EtgMultiplayerMod.cs'; Names=@('UntoleratedDropLimit','MsgEnemySnap')},
    @{Path='src/EtgMultiplayerSession.cs'; Names=@('PeerTimeout')},
    @{Path='src/EtgMultiplayerFoyerLobby.cs'; Names=@('LobbyReconnectHoldSeconds')}
)
foreach ($spec in $constants) {
    $body = [IO.File]::ReadAllText((Join-Path $SourceRoot $spec.Path))
    foreach ($name in $spec.Names) {
        $found = [regex]::Matches($body, '(?m)^        private const \w+ ' + $name + ' = [^\r\n]*;')
        if ($found.Count -ne 1) { throw "Constant mismatch: $name" }
        $pieces.Add($found[0].Value)
    }
}
$pieces.Add('} }')
$extracted = Join-Path $out 'ProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = [IO.File]::ReadAllText((Join-Path $root 'tests/SendBoundaryTests.cs'))
$fixture = $fixture.Replace('internal static class Time', 'internal static partial class Time')
$fixture = $fixture.Replace('internal sealed class Peer', 'internal sealed partial class Peer')
$fixturePath = Join-Path $out 'SendBoundaryFixture.cs'
[IO.File]::WriteAllText($fixturePath, $fixture)
$sources = @(
    'src/EtgMultiplayerTransport.cs','src/EtgMultiplayerSteamSocketsTransport.cs',
    'src/EtgMultiplayerTransportPolicy.cs','src/EtgMultiplayerSteamSocketsNative.cs',
    'src/EtgMultiplayerProtocol.cs','src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerWorkScheduler.cs','src/EtgMultiplayerBaselineTransfer.cs',
    'src/EtgMultiplayerSteamLobby.cs'
) | ForEach-Object { Join-Path $SourceRoot $_ }
$sources += @('tests/steam-sockets/FakeBridgeExports.cs','tests/S2IntegrationTests.cs') |
    ForEach-Object { Join-Path $root $_ }
$sources += @($fixturePath, $extracted)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'S2IntegrationTests.exe'
$defines = if ($RegressionOnly) { '-define:REGRESSION_ONLY' } else { '-define:FULL_SUITE' }
$compile = @(& $compiler -nologo -codepage:65001 -langversion:5 -target:exe $defines '-main:EtgMultiplayer.S2IntegrationMain' "-out:$exe" @sources 2>&1)
$compile | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { $compile; throw 'Compile failed' }
$log = @("PRODUCT_SOURCE_ROOT $SourceRoot"; & $exe)
$code = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | ForEach-Object { Write-Output $_ }
$inputs = @($sources + @($PSCommandPath, (Join-Path $root 'tests/SendBoundaryTests.cs')))
$inputs += @($specs | ForEach-Object { Join-Path $SourceRoot $_.Path })
$inputs | Sort-Object -Unique | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
Write-Output "S2_INTEGRATION_OUTPUT $out"
if ($code -ne 0) { throw 'S2 integration tests failed' }
