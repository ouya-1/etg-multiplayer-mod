param(
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = '',
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$workspace = (Resolve-Path -LiteralPath (Split-Path -Parent $PSScriptRoot)).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$build = Join-Path $workspace 'build'
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $build ('ping-timing-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($run) -ine $build -or [IO.Path]::GetFileName($run) -notlike 'ping-timing-*') {
    throw 'Output must be an exclusive build/ping-timing-* directory beside this fixture.'
}
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$owner = $null
function Assert-OutputPath {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($run)) -ine $build) { throw 'Output escaped workspace build.' }
    for ($ancestor = $run; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse point in output ancestry: $ancestor"
            }
        }
    }
    if ($owner -and (Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output owner changed.' }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$runs = [Collections.Generic.List[object]]::new()
$summary = [ordered]@{ status = 'blocked'; sourceDirectory = $source; baseline = $Baseline; runs = $runs; error = $null; cleanup = 'pending'; cleanupError = $null }
Write-Host "PING-TIMING-OUTPUT $run"

function Read-Source([string]$RelativePath, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $source $RelativePath)) }
    $content = @(& git -C $source show "${Revision}:$RelativePath" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "git show failed for $Revision / $RelativePath" }
    return $content -join "`n"
}

function Get-Block([string]$Text, [string]$Header) {
    $start = $Text.IndexOf($Header, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing product method: $Header" }
    $open = $Text.IndexOf('{', $start)
    $depth = 0
    for ($index = $open; $index -lt $Text.Length; $index++) {
        if ($Text[$index] -eq '{') { $depth++ }
        elseif ($Text[$index] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $index - $start + 1) }
        }
    }
    throw "Unbalanced product method: $Header"
}

try {
    $versions = @([pscustomobject]@{ name = 'candidate'; revision = '' })
    if ($Baseline) { $versions += [pscustomobject]@{ name = 'baseline'; revision = $Baseline } }
    foreach ($version in $versions) {
        $mod = Read-Source 'src/EtgMultiplayerMod.cs' $version.revision
        $session = Read-Source 'src/EtgMultiplayerSession.cs' $version.revision
        $transport = Read-Source 'src/EtgMultiplayerTransport.cs' $version.revision
        $pieces = [Collections.Generic.List[string]]::new()
        $pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer {')
        $pieces.Add((Get-Block $transport 'public enum SendResult'))
        $pieces.Add('public partial class EtgMultiplayerPlugin {')
        $discard = Get-Block $session 'private void DiscardConnectionWork(Peer connection)'
        $resetEnd = $discard.IndexOf('connection.loadedFloor =', [StringComparison]::Ordinal)
        if ($resetEnd -lt 0) { throw 'Missing DiscardConnectionWork prefix boundary.' }
        $pieces.Add($discard.Substring(0, $resetEnd) + "`n}")
        foreach ($header in @(
            'private void SendHeartbeatTo(PeerHandle to, byte slot, Vector3 pos, byte flags, byte anim,',
            'private void NoteHeartbeatPing(Peer peer, uint stamp, uint echo, uint now)',
            'private void PromptHeartbeatReply(PeerHandle to, Peer peer)',
            'private void BuildPingTable()',
            'private static uint NowStampMs()',
            'private static void FillHeartbeatPacket(byte[] pkt, byte slot, Vector3 pos, byte flags, byte anim,',
            'private static void WritePacketHeader(byte[] pkt, byte type, byte slot, Vector3 pos,')) {
            $pieces.Add((Get-Block $mod $header))
        }
        foreach ($name in @('Magic', 'MsgHeartbeat', 'PacketSize', 'HeartbeatDatagramCountSize', 'HeartbeatPingSize',
            'HeartbeatPingTableSize', 'PingUnknown', 'PingTableFlag', 'PingReportStaleSeconds', 'GameplayHeartbeatInterval',
            'RttStaleMs', 'RttSmoothing', 'heartbeatFallbackPacket', 'heartbeatPingTable', 'pingTableBroadcastDue')) {
            $declaration = [regex]::Match($mod, '(?m)^\s*private (?:const |readonly )?[\w\[\]]+ ' + $name + '\b[^;]*;')
            if (-not $declaration.Success) { throw "Missing product declaration: $name" }
            $pieces.Add($declaration.Value)
        }
        $oldInterval = [regex]::Match($mod, '(?m)^\s*private const float PromptReplyInterval\b[^;]*;')
        if ($oldInterval.Success) { $pieces.Add($oldInterval.Value) }
        $receive = Get-Block $session 'private void ApplyRemotePlayerPacket(byte[] data, int slot, PeerHandle origin)'
        $start = $receive.IndexOf('NoteHeartbeatPing(connection,', [StringComparison]::Ordinal)
        $endMarker = 'PromptHeartbeatReply(origin, connection);'
        $end = $receive.IndexOf($endMarker, $start, [StringComparison]::Ordinal)
        if ($start -lt 0 -or $end -lt 0) { throw 'Missing Session heartbeat receive sequence.' }
        $pieces.Add('private void ReceivePing(byte[] data, PeerHandle origin, Peer connection) {')
        $pieces.Add($receive.Substring($start, $end + $endMarker.Length - $start))
        $pieces.Add('} } }')
        $product = Join-Path $run ($version.name + '.cs')
        $wire = Join-Path $run ($version.name + '-wire.cs')
        $executable = Join-Path $run ($version.name + '.exe')
        foreach ($path in @($product, $wire, $executable)) { $generated.Add($path) }
        [IO.File]::WriteAllText($product, ($pieces -join "`n"))
        [IO.File]::WriteAllText($wire, (Read-Source 'src/EtgMultiplayerProjectileWire.cs' $version.revision))
        $record = [ordered]@{ name = $version.name; compileExitCode = $null; testExitCode = $null; summary = @(); failures = @(); targetFailures = @(); measuredInflationPeers = @(); representativeObservations = @() }
        $runs.Add($record)
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        & $compiler -nologo -codepage:65001 -utf8output -langversion:5 "-out:$executable" $product $wire (Join-Path $PSScriptRoot 'PingTimingTests.cs') 2>&1 |
            Tee-Object -FilePath (Join-Path $run ($version.name + '-compile.log'))
        $record.compileExitCode = $LASTEXITCODE
        if ($LASTEXITCODE -ne 0) { throw ($version.name + ' failed compilation; not a valid negative control.') }
        $output = @(& $executable 2>&1)
        $record.testExitCode = $LASTEXITCODE
        $output | Set-Content -LiteralPath (Join-Path $run ($version.name + '-test.log')) -Encoding utf8
        $record.summary = @($output | Where-Object { $_ -like 'PING-TIMING *' })
        $record.failures = @($output | Where-Object { $_ -like 'FAIL *' })
        $record.targetFailures = @($record.failures | Where-Object {
            $_ -match '^FAIL (cadence/|loss/|echo/|expiry/|reply/|timeout/|clock/|send/|reconnect/)'
        })
        $record.representativeObservations = @($output | Where-Object { $_ -like 'OBS cadence/rtt=60/hb=1000.000/offset=500.000/fps=0/*' })
        $record.measuredInflationPeers = @($record.representativeObservations | ForEach-Object {
            if ($_ -match '/peer=(?<peer>[01]) samples=(?<samples>\d+) rtt=(?<minimum>[0-9.]+)\.\.(?<maximum>[0-9.]+) ' -and
                [int]$Matches.samples -gt 0 -and [double]::Parse($Matches.maximum, [Globalization.CultureInfo]::InvariantCulture) -gt 61d) {
                [int]$Matches.peer
            }
        } | Select-Object -Unique)
        Write-Host ($version.name + ': ' + ($record.summary -join '; '))
        $record.representativeObservations | ForEach-Object { Write-Host $_ }
        if ($version.name -eq 'candidate') { $record.failures | ForEach-Object { Write-Host $_ } }
    }
    $candidatePassed = $runs[0].testExitCode -eq 0 -and $runs[0].summary.Count -eq 1 -and $runs[0].failures.Count -eq 0
    $negativeRejected = -not $Baseline -or ($runs[1].compileExitCode -eq 0 -and $runs[1].testExitCode -eq 1 -and
        $runs[1].targetFailures.Count -gt 0 -and $runs[1].measuredInflationPeers.Count -eq 2)
    $summary.status = if ($candidatePassed -and $negativeRejected) { 'passed' } else { 'failed' }
} catch {
    $summary.error = $_.Exception.Message
    Write-Host ('PING-TIMING-ERROR ' + $summary.error)
} finally {
    try {
        Assert-OutputPath
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($run, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Generated output still has active consumers.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $run) { throw "Generated file outside owned output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Directory)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file ownership/path mismatch: $path" }
            }
        }
        foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
        $summary.cleanup = 'completed; generated method slices, wire copies and executables removed; logs retained'
    } catch {
        $summary.cleanup = 'blocked'
        $summary.cleanupError = $_.Exception.Message
        $summary.status = 'blocked'
    }
    [IO.File]::WriteAllText((Join-Path $run 'summary.json'), ($summary | ConvertTo-Json -Depth 6))
}
Write-Host ('PING-TIMING-RUN ' + $summary.status + ' ' + $run)
if ($summary.status -ne 'passed') { exit 1 }
exit 0
