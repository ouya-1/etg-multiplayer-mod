$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/room-lighting-transport-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$paths = @('src/EtgMultiplayerRoomLighting.cs', 'src/EtgMultiplayerRoomLightingWire.cs',
    'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerWorld.cs', 'src/EtgMultiplayerTransportPolicy.cs',
    'tests/RoomLightingTransportTests.cs', 'tests/test_room_lighting_transport.ps1')
foreach ($path in $paths) { Copy-Item -LiteralPath (Join-Path $root $path) -Destination $out }
$inputs = @(Get-ChildItem -LiteralPath $out -File)
$inputs | Get-FileHash | Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation
$source = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerRoomLighting.cs'))
$begin = $source.IndexOf('        private object roomLightingGeneration')
$end = $source.IndexOf('        private void TickRoomLighting')
if ($begin -lt 0 -or $end -le $begin) { throw 'Lighting field extraction failed' }
$parts = @('using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {',
    $source.Substring($begin, $end - $begin))
foreach ($name in @('TickRoomLighting', 'HandleRoomLighting', 'ClearRoomLightingObservation')) {
    $match = [regex]::Matches($source, '(?ms)^        private void ' + $name + '\([^{}]*\)\s*\{.*?^        \}')
    if ($match.Count -ne 1) { throw "Lighting method extraction failed: $name" }
    $parts += $match[0].Value
}
$parts += '} }'
$extracted = Join-Path $out 'RuntimeMethods.cs'
[IO.File]::WriteAllText($extracted, ($parts -join "`r`n"))
$deps = @('EtgMultiplayerRoomLightingWire.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerReliableStream.cs', 'RoomLightingTransportTests.cs') | ForEach-Object { Join-Path $out $_ }
$exe = Join-Path $out 'test.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 "-out:$exe" $extracted @deps
if ($LASTEXITCODE -ne 0) { throw 'Lighting transport compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Lighting transport regression failed' }
$original = [IO.File]::ReadAllText($extracted)
$mutations = @(
    @{ Name='cadence'; From='Time.unscaledTime < roomLightingSendAt'; To='false' },
    @{ Name='client-send'; From='IsClient || !hosting'; To='!hosting' },
    @{ Name='host-receive'; From='!IsClient || !sessionStarted'; To='!sessionStarted' },
    @{ Name='unknown-room'; From='if (!known) return;'; To='' },
    @{ Name='room-cap'; From='if (roomLightingStreams.Count >= 128) return;'; To='' },
    @{ Name='stale-repair-sequence'; From='Array.Copy(BitConverter.GetBytes(roomLightingSequence), 0, packet, 8, 4);'; To='' },
    @{ Name='reset-streams'; From='roomLightingStreams.Clear();'; To='' }
)
foreach ($mutation in $mutations) {
    if (-not $original.Contains($mutation.From)) { throw "Missing lighting mutation: $($mutation.Name)" }
    $file = Join-Path $out ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($file, $original.Replace($mutation.From, $mutation.To))
    $program = Join-Path $out ($mutation.Name + '.exe')
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 "-out:$program" $file @deps
    if ($LASTEXITCODE -ne 0) { throw "Lighting mutation did not compile: $($mutation.Name)" }
    $start = [Diagnostics.ProcessStartInfo]::new($program)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    $text = $process.StandardOutput.ReadToEnd() + $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    $code = $process.ExitCode
    $process.Dispose()
    $text | Set-Content -LiteralPath (Join-Path $out ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or -not $text.Contains('FAIL ')) { throw "Lighting mutation survived: $($mutation.Name)" }
}
$mod = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerWorld.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerTransportPolicy.cs'))
foreach ($check in @(
    @($mod.Contains('TickRoomLighting();'), 'tick'),
    @($mod.Contains('else if (type == RoomLightingWire.Message) { if (IsClient) HandleRoomLighting(data); }'), 'dispatch'),
    @($mod.Contains("case RoomLightingWire.Message:`r`n                    return RoomLightingWire.Valid(data, ProtocolRevision);") -or
      $mod.Contains("case RoomLightingWire.Message:`n                    return RoomLightingWire.Valid(data, ProtocolRevision);"), 'validator'),
    @($world.Contains('|| type == RoomLightingWire.Message'), 'floor envelope'),
    @($policy.Contains('Row(0xB8, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)'), 'lane'))) {
    if (-not $check[0]) { throw "Missing lighting wiring: $($check[1])" }
}
[ordered]@{passed=$true; runtimeMethodsExtracted=$true; wiringChecks=5; mutationsCaught=$mutations.Count; nativeNetworkExecution=$false;
    clientRenderingImplemented=$false} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json')
Write-Output "ROOM-LIGHTING-TRANSPORT PASS $out"
