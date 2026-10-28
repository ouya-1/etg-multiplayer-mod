param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
# #361/#362: ping production + display contract. Slices the product's real heartbeat batch, table,
# snapshot and lobby text methods by brace matching, plus static wiring checks of the HUD/session call
# sites. No Unity start; output under build/.
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/ping-display-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
$lobby = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerFoyerLobby.cs'))
$hud = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerHud.cs'))
$session = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerSession.cs'))

function Get-Block([string]$Text, [string]$Header) {
    $at = $Text.IndexOf($Header)
    if ($at -lt 0) { throw ('Missing block header: ' + $Header) }
    if ($Text.IndexOf($Header, $at + 1) -ge 0) { throw ('Duplicate block header: ' + $Header) }
    $open = $Text.IndexOf([char]123, $at)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq [char]123) { $depth++ }
        elseif ($Text[$i] -eq [char]125) { $depth--; if ($depth -eq 0) { return $Text.Substring($at, $i - $at + 1) } }
    }
    throw ('Unbalanced block: ' + $Header)
}
function Get-Line([string]$Text, [string]$Marker) {
    $at = $Text.IndexOf($Marker)
    if ($at -lt 0) { throw ('Missing declaration: ' + $Marker) }
    if ($Text.IndexOf($Marker, $at + 1) -ge 0) { throw ('Duplicate declaration: ' + $Marker) }
    $start = $Text.LastIndexOf([char]10, $at) + 1
    $end = $Text.IndexOf([char]10, $at)
    if ($end -lt 0) { $end = $Text.Length }
    return $Text.Substring($start, $end - $start).Trim()
}

$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($header in @('private void SendHeartbeatBatch(Vector3 pos, byte flags, byte clipIdx, byte frameIdx, byte sprX)',
        'private void SendHeartbeatTo(PeerHandle to, byte slot, Vector3 pos, byte flags, byte anim,',
        'private void NoteHeartbeatPing(Peer peer, uint stamp, uint echo, uint now)', 'private void BuildPingTable()',
        'internal float LocalPingMs(int slot)', 'internal float DisplayedPingMs(int slot)',
        'private void PublishPingSnapshot(ushort[] table, float now)', 'private void StorePingSnapshotSlot(int index, ushort value, float now)',
        'private void ClearPingSnapshot()', 'private void InvalidatePingSlot(int slot)', 'private void NotePingReport(byte[] data, int offset)',
        'internal float WorstLatencyMs()', 'private static void FillHeartbeatPacket(byte[] pkt, byte slot, Vector3 pos, byte flags, byte anim,',
        'private static uint NowStampMs()', 'private static string PingTableText(ushort[] table)')) {
    $pieces.Add((Get-Block $mod $header))
}
foreach ($marker in @('private const float PingReportInterval =', 'private const float PingReportStaleSeconds =',
        'private const ushort PingUnknown =', 'private const byte PingTableFlag =', 'private const int PacketSize = 24',
        'private const int HeartbeatDatagramCountSize =', 'private const int HeartbeatPingSize =', 'private const int HeartbeatPingTableSize =',
        'private const byte MsgHeartbeat =', 'private const float GameplayHeartbeatInterval =', 'private float gameplayHeartbeatTimer;',
        'private long heartbeatAttempts;', 'private readonly List<PeerHandle> sendTargets', 'private byte[] heartbeatFallbackPacket;',
        'private readonly ushort[] heartbeatPingTable', 'private float nextPingReportAt;', 'private bool pingTableBroadcastDue;',
        'private readonly float[] reportedPingMs', 'private readonly float[] reportedPingAt', 'private const float RttStaleMs',
        'private const float RttSmoothing', 'private readonly ushort[] pingRecvScratch')) {
    $pieces.Add((Get-Line $mod $marker))
}
$pieces.Add((Get-Block $lobby 'private string LobbyLatencyText(int slot, bool self)'))
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
$extracted = Join-Path $run 'PingDisplayProduct.cs'
[IO.File]::WriteAllText($extracted, $text)

# Static wiring: the HUD and the session call sites are IMGUI/network glue that the slice cannot run.
$static = [Collections.Generic.List[string]]::new()
function Static([bool]$Ok, [string]$Name) { $static.Add(($(if ($Ok) { 'PASS ' } else { 'FAIL ' }) + $Name)) }
$draw = Get-Block $hud 'private void DrawTeamVitals()'
Static ($draw.Contains('DisplayedPingMs(slot)')) 'hud-reads-the-published-snapshot'
Static (-not $draw.Contains('WorstLatencyMs') -and -not $draw.Contains('LocalPingMs(')) 'hud-has-no-local-rtt-fallback'
$logAt = $draw.IndexOf('LogPingRows();'); $bottomAt = $draw.IndexOf('teamVitalsBottom = y - origin.y;')
Static (([regex]::Matches($draw, 'LogPingRows\(\);')).Count -eq 1 -and $logAt -gt $bottomAt -and $bottomAt -gt 0) 'hud-logs-once-after-all-rows'
Static (-not (Get-Block $lobby 'private string LobbyLatencyText(int slot, bool self)').Contains('if (self)')) 'lobby-does-not-blank-the-own-row'
Static (-not ($mod + $hud + $lobby + $session).Contains('ReportedPingMs')) 'no-second-display-reader-left'
Static ((Get-Block $session 'private void ClearPeerState()').Contains('ClearPingSnapshot();')) 'session-reset-clears-the-snapshot'
Static ((Get-Block $session 'private void ReleaseDepartedSeat(Peer seat, string reason)').Contains('InvalidatePingSlot(slot);')) 'seat-release-invalidates-its-slot'
Static ((Get-Block $session 'private void RemoveRemotePlayer(int slot)').Contains('InvalidatePingSlot(slot);')) 'roster-removal-invalidates-its-slot'
$static | Set-Content -LiteralPath (Join-Path $run 'static.log') -Encoding utf8
$static | ForEach-Object { Write-Host $_ }

$fixture = Join-Path $PSScriptRoot 'PingDisplayTests.cs'
@((Join-Path $project 'src/EtgMultiplayerMod.cs'), (Join-Path $project 'src/EtgMultiplayerFoyerLobby.cs'),
    (Join-Path $project 'src/EtgMultiplayerHud.cs'), (Join-Path $project 'src/EtgMultiplayerSession.cs'), $fixture, $extracted, $PSCommandPath) | ForEach-Object {
    $item = Get-Item -LiteralPath $_
    [ordered]@{ path = $item.FullName; size = $item.Length; sha256 = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'PingDisplayTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1 | Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw ('Ping display test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
$staticFailed = @($static | Where-Object { $_ -like 'FAIL *' }).Count
$rejected = [Collections.Generic.List[string]]::new()
if ($Mutations) {
    $mutants = @(
        @('host-reads-unpublished', 'PublishPingSnapshot(heartbeatPingTable, Time.unscaledTime);', ''),
        @('no-staleness', 'if (Time.unscaledTime - reportedPingAt[slot] > PingReportStaleSeconds) return -1f;', ''),
        @('host-accepts-peer-table', 'if (!IsClient) return;', ''),
        @('no-seat-invalidation', 'reportedPingMs[slot] = -1f;', 'return;'),
        @('reset-keeps-snapshot', 'for (int index = 0; index < 4; index++) { reportedPingMs[index] = -1f; reportedPingAt[index] = 0f; }', ''),
        @('flag-leaks-out-of-batch', 'finally { pingTableBroadcastDue = false; }', 'finally { }'),
        @('unknown-decoded-as-value', 'reportedPingMs[index] = value == PingUnknown ? -1f : value;', 'reportedPingMs[index] = value;')
    )
    foreach ($m in $mutants) {
        $count = ([regex]::Matches($text, [regex]::Escape($m[1]))).Count
        if ($count -ne 1) { throw ('Mutation anchor ' + $m[0] + ' matched ' + $count + ' times') }
        $mutant = Join-Path $run ($m[0] + '.cs')
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw ('Mutation did not compile: ' + $m[0]) }
        $mutantLog = @(& $mutantExe 2>&1)
        if ($LASTEXITCODE -eq 0) { throw ('Mutation survived: ' + $m[0]) }
        $killedBy = @($mutantLog | Where-Object { $_ -like 'FAIL *' } | ForEach-Object { $_.Substring(5) })
        Write-Host ('MUTATION-REJECTED ' + $m[0] + ' by ' + ($killedBy -join ','))
        $rejected.Add($m[0])
    }
}
[ordered]@{
    passed = ($exit -eq 0 -and $staticFailed -eq 0)
    summary = ($log | Where-Object { $_ -like 'PING-DISPLAY*' })
    failed = @(@($log | Where-Object { $_ -like 'FAIL *' }) + @($static | Where-Object { $_ -like 'FAIL *' }))
    staticChecks = $static.Count
    mutationsRejected = $rejected
    nativeUnityExecution = $false
    experience = 'Offline ping table/display contract only; native same-snapshot evidence is collected separately.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Host ('PING-DISPLAY-STATIC ' + $(if ($staticFailed -eq 0) { 'PASS' } else { 'FAIL' }) + ' checks=' + $static.Count + ' failures=' + $staticFailed)
Write-Host ('PING-DISPLAY-EVIDENCE ' + $run)
if ($exit -ne 0) { exit $exit }
if ($staticFailed -ne 0) { exit 1 }
exit 0
