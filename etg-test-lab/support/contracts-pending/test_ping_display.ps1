param([switch]$Mutations, [string]$Root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))), [string]$Out = '')
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
# #361/#362: ping production + display contract. Slices the product's real heartbeat batch, table,
# snapshot methods by brace matching, plus static wiring checks of the HUD/session call
# sites. No Unity start; output under build/.
if (-not [IO.Path]::IsPathFullyQualified($Root)) { throw 'ROOT_MUST_BE_ABSOLUTE' }
$project = (Resolve-Path -LiteralPath $Root).Path
$build = Join-Path $project 'build'
$run = if ($Out) {
    if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
    [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
} else { Join-Path $build ('ping-display-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
if ([IO.Path]::GetDirectoryName($run) -ine $build) { throw 'OUT_MUST_BE_A_UNIQUE_BUILD_SUBDIRECTORY' }
if (Test-Path -LiteralPath $run) { throw 'OUT_ALREADY_EXISTS' }
$owner = $null
function Assert-OutputOwnership {
    for ($ancestor = $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ($null -ne $owner -or (Test-Path -LiteralPath $ancestor)) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output ancestor is a reparse point: $ancestor"
            }
        }
    }
    if ($null -ne $owner -and (Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output owner changed.' }
}
Assert-OutputOwnership
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$fixture = Join-Path $project 'etg-test-lab/offline/Diagnostics/PingDisplayTests.cs'
$inputPaths = @((Resolve-EtgmSrc $project 'EtgMultiplayerMod.cs'), (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerHud.cs'), (Resolve-EtgmSrc $project 'EtgMultiplayerSession.cs'),
    $fixture, (Join-Path $project 'etg-test-lab/support/contracts-pending/test_ping_display.ps1'))
$rejected = [Collections.Generic.List[string]]::new()
$mutationRuns = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    passed = $false; status = 'blocked'; error = $null; candidateCommit = $null
    sourceRoot = $project; output = $run; inputPaths = $inputPaths
    compileExitCode = $null; testExitCode = $null; summary = @(); failed = @(); staticChecks = 0
    mutationsRejected = $rejected; mutationRuns = $mutationRuns; nativeUnityExecution = $false
    experience = 'Offline ping table/display contract only; native same-snapshot evidence is collected separately.'
    suiteStatus = $null; retiredGeneratedFiles = $retired; cleanup = [ordered]@{ status = 'pending'; error = $null }
}
try {
$result.candidateCommit = (& git -C $project rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Candidate commit unavailable' }
$mod = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerMod.cs'))
$hud = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerHud.cs'))
$session = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerSession.cs'))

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
        'private static void FillHeartbeatPacket(byte[] pkt, byte slot, Vector3 pos, byte flags, byte anim,',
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
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
$extracted = Join-Path $run 'PingDisplayProduct.cs'
$generated.Add($extracted)
[IO.File]::WriteAllText($extracted, $text)

# Static wiring: the HUD and the session call sites are IMGUI/network glue that the slice cannot run.
$static = [Collections.Generic.List[string]]::new()
function Static([bool]$Ok, [string]$Name) { $static.Add(($(if ($Ok) { 'PASS ' } else { 'FAIL ' }) + $Name)) }
$draw = Get-Block $hud 'private void DrawTeamVitals()'
Static ($draw.Contains('DisplayedPingMs(slot)')) 'hud-reads-the-published-snapshot'
Static (-not $draw.Contains('WorstLatencyMs') -and -not $draw.Contains('LocalPingMs(')) 'hud-has-no-local-rtt-fallback'
$logAt = $draw.IndexOf('LogPingRows();'); $bottomAt = $draw.IndexOf('teamVitalsBottom = y - origin.y;')
Static (([regex]::Matches($draw, 'LogPingRows\(\);')).Count -eq 1 -and $logAt -gt $bottomAt -and $bottomAt -gt 0) 'hud-logs-once-after-all-rows'
Static (-not ($mod + $hud + $session).Contains('ReportedPingMs')) 'no-second-display-reader-left'
Static ((Get-Block $session 'private void DropConnection(PeerHandle handle, Peer old, string reason)').Contains('ClearPingSnapshot();')) 'client-disconnect-clears-the-snapshot'
Static ((Get-Block $session 'private void ClearPeerState()').Contains('ClearPingSnapshot();')) 'session-reset-clears-the-snapshot'
Static ((Get-Block $session 'private void ReleaseDepartedSeat(Peer seat, string reason)').Contains('InvalidatePingSlot(slot);')) 'seat-release-invalidates-its-slot'
Static ((Get-Block $session 'private void RemoveRemotePlayer(int slot)').Contains('InvalidatePingSlot(slot);')) 'roster-removal-invalidates-its-slot'
$static | Set-Content -LiteralPath (Join-Path $run 'static.log') -Encoding utf8
$static | ForEach-Object { Write-Host $_ }
$result.staticChecks = $static.Count
$result.failed = @($static | Where-Object { $_ -like 'FAIL *' })

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'PingDisplayTests.exe'
$generated.Add($exe)
$result.status = 'failed'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileWire.cs') 2>&1 | Tee-Object -FilePath (Join-Path $run 'compile.log')
$result.compileExitCode = $LASTEXITCODE
if ($result.compileExitCode -ne 0) { throw ('Ping display test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$result.testExitCode = $exit
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
$staticFailed = @($static | Where-Object { $_ -like 'FAIL *' }).Count
$result.summary = @($log | Where-Object { $_ -like 'PING-DISPLAY*' })
$result.failed = @(@($log | Where-Object { $_ -like 'FAIL *' }) + @($static | Where-Object { $_ -like 'FAIL *' }))
$result.staticChecks = $static.Count
if ($Mutations) {
    $mutants = @(
        @('host-reads-unpublished', 'PublishPingSnapshot(heartbeatPingTable, Time.unscaledTime);', ''),
        @('no-staleness', 'if (Time.unscaledTime - reportedPingAt[slot] > PingReportStaleSeconds) return -1f;', ''),
        @('host-accepts-peer-table', 'if (!IsClient) return;', ''),
        @('no-seat-invalidation', 'reportedPingMs[slot] = -1f;', 'return;'),
        @('reset-keeps-snapshot', 'for (int index = 0; index < 4; index++) { reportedPingMs[index] = -1f; reportedPingAt[index] = 0f; }', ''),
        @('flag-leaks-out-of-batch', 'finally { pingTableBroadcastDue = false; }', 'finally { }'),
        @('unknown-decoded-as-value', 'reportedPingMs[index] = value == PingUnknown ? -1f : value;', 'reportedPingMs[index] = value;'),
        @('publish-logs-in-quiet-mode', 'if (verboseLogs) LogBoth("PING-PUBLISH', 'LogBoth("PING-PUBLISH'),
        @('receive-logs-in-quiet-mode', 'if (verboseLogs) LogBoth("PING-RECV', 'LogBoth("PING-RECV')
    )
    foreach ($m in $mutants) {
        $count = ([regex]::Matches($text, [regex]::Escape($m[1]))).Count
        if ($count -ne 1) { throw ('Mutation anchor ' + $m[0] + ' matched ' + $count + ' times') }
        $mutant = Join-Path $run ($m[0] + '.cs')
        $generated.Add($mutant)
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        $generated.Add($mutantExe)
        $mutationReceipt = [ordered]@{ name = $m[0]; compileExitCode = $null; testExitCode = $null }
        $mutationRuns.Add($mutationReceipt)
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileWire.cs') 2>&1 |
            Tee-Object -FilePath (Join-Path $run ($m[0] + '.compile.log'))
        $mutationReceipt.compileExitCode = $LASTEXITCODE
        if ($mutationReceipt.compileExitCode -ne 0) { throw ('Mutation did not compile: ' + $m[0]) }
        $mutantLog = @(& $mutantExe 2>&1)
        $mutationReceipt.testExitCode = $LASTEXITCODE
        $mutantLog | Set-Content -LiteralPath (Join-Path $run ($m[0] + '.test.log')) -Encoding utf8
        if ($mutationReceipt.testExitCode -eq 0) { throw ('Mutation survived: ' + $m[0]) }
        $killedBy = @($mutantLog | Where-Object { $_ -like 'FAIL *' } | ForEach-Object { $_.Substring(5) })
        Write-Host ('MUTATION-REJECTED ' + $m[0] + ' by ' + ($killedBy -join ','))
        $rejected.Add($m[0])
    }
}
$result.status = if ($exit -eq 0 -and $staticFailed -eq 0) { 'passed' } else { 'failed' }
Write-Host ('PING-DISPLAY-STATIC ' + $(if ($staticFailed -eq 0) { 'PASS' } else { 'FAIL' }) + ' checks=' + $static.Count + ' failures=' + $staticFailed)
} catch {
    $result.error = $_.Exception.Message
    if ($null -eq $result.compileExitCode) { $result.status = 'blocked' }
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    try {
        Assert-OutputOwnership
        $outputOwned = $true
        $temporary = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName($path) -ine $run) { throw "Generated file is outside output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner/path changed: $path" }
                $temporary.Add($path)
            }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'An output consumer is still active.' }
        foreach ($path in $temporary) {
            Remove-Item -LiteralPath $path -Force -Confirm:$false
            $retired.Add([IO.Path]::GetFileName($path))
        }
        $result.cleanup.status = 'completed'
    } catch {
        $result.cleanup.status = 'blocked'
        $result.cleanup.error = $_.Exception.Message
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
    }
    $result.passed = $result.status -eq 'passed'
    $resultJson = $result | ConvertTo-Json -Depth 6
    if ($outputOwned) {
        [IO.File]::WriteAllText((Join-Path $run 'summary.json'), $resultJson, [Text.UTF8Encoding]::new($false))
    } else { Write-Output $resultJson }
}
Write-Host ('PING-DISPLAY-EVIDENCE ' + $run)
if ($null -ne $result.testExitCode -and $result.testExitCode -ne 0) { exit $result.testExitCode }
if ($result.status -ne 'passed') { exit 1 }
exit 0
