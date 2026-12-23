function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = (Join-Path $PSScriptRoot '../../..')
$run = Join-Path ([IO.Path]::GetTempPath()) ('heartbeat-pose-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
$sources = @{}
foreach ($file in @('Session', 'Mod', 'FoyerGate', 'Exits', 'Combat')) {
    $sources[$file] = [IO.File]::ReadAllText((Resolve-EtgmSrc $project "EtgMultiplayer$file.cs"))
}

function Get-ProductMethod([string]$file, [string]$name) {
    $matches = [regex]::Matches($sources[$file],
        '(?ms)^        private [^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $file.$name" }
    return $matches[0].Value
}

$pieces = New-Object 'System.Collections.Generic.List[string]'
$pieces.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class HeartbeatPoseProbe {')
foreach ($entry in @(
    @('Session', 'ApplyRemotePlayerPacket'),
    # LogPoseAvailability ships in this branch (refs #366 姿态可达性日志) and
    # ApplyRemotePlayerPacket calls it; without it the generated probe cannot compile.
    @('Session', 'LogPoseAvailability'),
    @('Mod', 'HasHeartbeatDatagramCount'), @('Mod', 'HasHeartbeatPing'),
    @('FoyerGate', 'IsMainFoyerDoor'), @('FoyerGate', 'FoyerAssemblyPoint'),
    @('FoyerGate', 'ObserveFoyerSlot'), @('FoyerGate', 'EvaluateFoyerGate'),
    @('FoyerGate', 'FoyerAssemblyMask'), @('Exits', 'ExitGateSatisfied'),
    @('Combat', 'IsFinite'),
    # #366: TickGhosts' freshness goes through RemotePoseFresh (outage hold for teammate bodies).
    @('Mod', 'RemotePoseFresh')
)) {
    $pieces.Add((Get-ProductMethod $entry[0] $entry[1]))
}
$held = [regex]::Matches($sources['Mod'],
    '(?ms)^        internal static bool ReplicaHeldByOutage\([^\r\n]*\).*?^        \}')
if ($held.Count -ne 1) { throw 'Method extraction mismatch: Mod.ReplicaHeldByOutage' }
$pieces.Add($held[0].Value)
# The fixture's downlink is alive (heartbeats keep arriving), so the outage hold must not apply here.
$pieces.Add('private float sinceLastRx, lastDownlinkGap, lastDownlinkGapEndedAt = -100f;')
foreach ($entry in @(
    @('Mod', 'MaxPeers'), @('Mod', 'PacketSize'), @('Mod', 'MsgPlayerState'),
    @('Mod', 'MsgHeartbeat'), @('Mod', 'MsgIdentity'),
    @('Mod', 'HeartbeatDatagramCountSize'), @('Mod', 'HeartbeatPingSize'),
    @('Mod', 'HeartbeatPingTableSize'), @('Mod', 'FlagFlipX'),
    @('Mod', 'FlagBodyHidden'), @('Mod', 'FlagStealthed'), @('Mod', 'FlagAltCostume'), @('Mod', 'FlagMetalSkin'), @('Mod','FlagPetting'),
    @('Session', 'MaxLobbyCharacterIdentity'), @('Exits', 'ExitGateRadius'),
    @('Mod', 'EnemyOutageHoldSlack'), @('Mod', 'EnemyOutageRecoveryGrace'), @('Session', 'PeerTimeout')
)) {
    $matches = [regex]::Matches($sources[$entry[0]],
        '(?m)^        (?:private|internal) const \w+ ' + $entry[1] + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "Constant extraction mismatch: $($entry[1])" }
    $pieces.Add($matches[0].Value)
}
$presentation = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerModPresentationUi.cs'))
$fresh = [regex]::Matches($presentation, 'bool fresh = ([^;]*host\.RemotePoseFresh\(p\)[^;]*);')
if ($fresh.Count -ne 1) { throw 'Ghost freshness extraction mismatch.' }
$pieces.Add('private bool GhostFresh(Peer p) { var host = this; return ' + $fresh[0].Groups[1].Value + '; }')
$pieces.Add('} }')
$probe = $pieces -join "`r`n"
$fixture = Join-Path $PSScriptRoot '../Networking/HeartbeatPoseTests.cs'
$rules = Resolve-EtgmSrc $project 'EtgMultiplayerLobbyRules.cs'
$transport = Resolve-EtgmSrc $project 'EtgMultiplayerTransport.cs'
$protocol = Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'
$reliable = Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'

function Invoke-Probe([string]$name, [string]$text) {
    $extracted = Join-Path $run "$name.generated.cs"
    [IO.File]::WriteAllText($extracted, $text)
    $exe = Join-Path $run "$name.exe"
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 `
        -langversion:5 -utf8output "-out:$exe" $extracted $fixture $rules $transport $protocol $reliable | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Heartbeat test compilation failed: $name" }
    $output = & $exe
    $exitCode = $LASTEXITCODE
    $output | Tee-Object -FilePath (Join-Path $run "$name.log") | Write-Host
    if (-not ($output -match '^HEARTBEAT_POSE checks=\d+ failures=\d+ runtime=stubbed-not-real-play$')) {
        throw "Missing heartbeat test result: $name"
    }
    return $exitCode
}

$inputs = @($fixture, $rules, $transport, $protocol, $reliable, $PSCommandPath)
$inputs += @('Session','Mod','FoyerGate','Exits','Combat','ModPresentationUi') |
    ForEach-Object { Resolve-EtgmSrc $project "EtgMultiplayer$_.cs" }
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-paths.json') -Encoding UTF8
if ((Invoke-Probe 'product' $probe) -ne 0) { throw "Heartbeat pose regression failed: $run" }

# Mutation controls prove that the tests reject both the original bug and a
# tempting workaround that keeps expired coordinates alive with heartbeats.
$marker = [regex]::Escape('if (data[4] == MsgHeartbeat)') + '\s*\{'
foreach ($mutation in @(
    @('clears-position', 'player.hasPos = false;'),
    @('refreshes-position-age', 'player.lastPacketTime = Time.unscaledTime;')
)) {
    $regex = New-Object Text.RegularExpressions.Regex($marker)
    if ($regex.Matches($probe).Count -ne 1) { throw 'Heartbeat mutation target mismatch.' }
    $mutated = $regex.Replace($probe, ('$0' + "`r`n                " + $mutation[1]), 1)
    Write-Host "HEARTBEAT_POSE_MUTATION expecting failures=$($mutation[0])"
    if ((Invoke-Probe $mutation[0] $mutated) -eq 0) { throw "Missed mutation: $($mutation[0])" }
    Write-Host "HEARTBEAT_POSE_MUTATION caught=$($mutation[0])"
}
Write-Output "HEARTBEAT_POSE_EVIDENCE $run"
