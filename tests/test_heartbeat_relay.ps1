param(
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
$build = Join-Path $SourceDirectory 'build'
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $build ('heartbeat-relay-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if ((Split-Path -Parent $OutputDirectory) -ne $build -or
    (Split-Path -Leaf $OutputDirectory) -notmatch '^heartbeat-relay-[A-Za-z0-9-]+$') {
    throw 'OutputDirectory must be a fresh build/heartbeat-relay-* directory in SourceDirectory.'
}
function Assert-NoReparse([string]$Path) {
    for ($p = $Path; $p; $p = Split-Path -Parent $p) {
        if ((Test-Path -LiteralPath $p) -and
            ((Get-Item -Force -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse path is not an owned test output: $p"
        }
    }
}
Assert-NoReparse $OutputDirectory
$null = Get-Item -LiteralPath $SourceDirectory
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists; it is not owned by this run.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
$owner = (Get-Acl -LiteralPath $OutputDirectory).Owner
Write-Host "HEARTBEAT_RELAY_OUTPUT $OutputDirectory"
# The new directory and these exact generated files belong to this invocation.
$temporary = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    outcome = 'blocked'; sourceDirectory = $SourceDirectory; outputDirectory = $OutputDirectory
    product = $null; negativeControl = $null; negativeControlDetected = $false
    cleanup = 'pending'; error = $null; nativeExecution = $false
}
try {
    $sources = @{}
    foreach ($file in @('Session', 'Mod')) {
        $sources[$file] = [IO.File]::ReadAllText((Join-Path $SourceDirectory "src/EtgMultiplayer$file.cs"))
    }
    function Get-Method([string]$File, [string]$Name) {
        # Product methods close at the class member indent; includes multiline signatures.
        $found = [regex]::Matches($sources[$File],
            '(?ms)^        (?:private|internal) [^\r\n]*\b' + $Name + '\([^;{]*\).*?^        \}')
        if ($found.Count -ne 1) { throw "Method extraction mismatch: $File.$Name" }
        return $found[0].Value
    }
    function Get-Declaration([string]$File, [string]$Name) {
        $found = [regex]::Matches($sources[$File],
            '(?m)^        private [^\r\n;]*\b' + $Name + '(?:\s*=\s*[^\r\n;]+)?;[^\r\n]*')
        if ($found.Count -ne 1) { throw "Declaration extraction mismatch: $File.$Name" }
        return $found[0].Value
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class HeartbeatRelayProbe {')
    foreach ($name in @('ApplyRemotePlayerPacket', 'RelayPlayerPacket')) {
        $pieces.Add((Get-Method 'Session' $name))
    }
    foreach ($name in @('NotePeerDatagramsSent', 'NoteHeartbeatPing', 'PromptHeartbeatReply', 'SendHeartbeatTo',
            'FillHeartbeatPacket', 'WritePacketHeader', 'HasHeartbeatDatagramCount', 'HasHeartbeatPing', 'NowStampMs',
            'NotePingReport', 'StorePingSnapshotSlot', 'PingTableText', 'DisplayedPingMs')) {
        $pieces.Add((Get-Method 'Mod' $name))
    }
    $pieces.Add((Get-Declaration 'Session' 'PeerTimeout'))
    foreach ($name in @('Magic', 'MaxPeers', 'PacketSize', 'MsgIdentity', 'MsgPlayerState', 'MsgHeartbeat',
            'FlagFlipX', 'FlagBodyHidden', 'FlagStealthed', 'FlagAltCostume', 'FlagMetalSkin', 'FlagPetting',
            'HeartbeatDatagramCountSize', 'HeartbeatPingSize', 'HeartbeatPingTableSize', 'PingUnknown', 'PingTableFlag',
            'PingReportStaleSeconds', 'RttStaleMs', 'RttSmoothing', 'GameplayHeartbeatInterval', 'heartbeatCountAbsent',
            'heartbeatFallbackPacket', 'heartbeatPingTable', 'pingTableBroadcastDue', 'reportedPingMs', 'reportedPingAt', 'pingRecvScratch')) {
        $pieces.Add((Get-Declaration 'Mod' $name))
    }
    $pieces.Add('} }')
    $product = $pieces -join "`r`n"
    $condition = 'if ((!IsClient || slot == 0) && HasHeartbeatDatagramCount(data))'
    if ([regex]::Matches($product, [regex]::Escape($condition)).Count -ne 1) {
        throw 'Expected one relay-tail condition for the before-fix negative control.'
    }
    # Mutate only the in-memory slice; product source and the staged candidate stay untouched.
    $beforeFix = $product.Replace($condition, 'if (HasHeartbeatDatagramCount(data))')
    $fixture = Join-Path $SourceDirectory 'tests/HeartbeatRelayTests.cs'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    function Invoke-Probe([string]$Name, [string]$Text) {
        $generated = Join-Path $OutputDirectory "$Name.generated.cs"
        $exe = Join-Path $OutputDirectory "heartbeat-relay-$Name.exe"
        $temporary.Add($generated); $temporary.Add($exe)
        [IO.File]::WriteAllText($generated, $Text)
        & $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" $generated $fixture (Join-Path $SourceDirectory 'src/EtgMultiplayerProjectileWire.cs') 2>&1 |
            Tee-Object -FilePath (Join-Path $OutputDirectory "$Name.compile.log") | Out-Host
        $compileExit = $LASTEXITCODE
        if ($compileExit -ne 0) { return [ordered]@{ compileExit = $compileExit; exitCode = $null; summary = $null; failures = @() } }
        $lines = @(& $exe 2>&1)
        $exitCode = $LASTEXITCODE
        $lines | Tee-Object -FilePath (Join-Path $OutputDirectory "$Name.log") | Out-Host
        return [ordered]@{
            compileExit = $compileExit; exitCode = $exitCode
            summary = @($lines | Where-Object { $_ -match '^HEARTBEAT_RELAY checks=\d+ failures=\d+ runtime=method-slice-no-network$' })
            failures = @($lines | Where-Object { $_ -like 'FAIL *' })
        }
    }
    $result.product = Invoke-Probe 'product' $product
    $result.negativeControl = Invoke-Probe 'before-fix' $beforeFix
    $negative = $result.negativeControl
    $result.negativeControlDetected = $negative.compileExit -eq 0 -and $negative.exitCode -eq 1 -and
        $negative.summary.Count -eq 1 -and
        @($negative.failures | Where-Object { $_ -match '^FAIL relay-link-count-(28|36|45)-baseline=(False|True)$' }).Count -eq 6 -and
        @($negative.failures | Where-Object { $_ -match '^FAIL relay-link-ping-(36|45)-baseline=(False|True)$' }).Count -eq 4 -and
        @($negative.failures | Where-Object { $_ -match '^FAIL relay-no-prompt-(36|45)-baseline=(False|True)$' }).Count -eq 4 -and
        @($negative.failures | Where-Object { $_ -notlike 'FAIL relay-*' }).Count -eq 0
    $result.outcome = if ($result.product.compileExit -eq 0 -and $result.product.exitCode -eq 0 -and
        $result.product.summary.Count -eq 1 -and $result.negativeControlDetected) { 'passed' } else { 'failed' }
}
catch { $result.error = $_.Exception.Message }
finally {
    try {
        Assert-NoReparse $OutputDirectory
        if ((Get-Acl -LiteralPath $OutputDirectory).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($OutputDirectory + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($OutputDirectory, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'An output consumer is still active.' }
        foreach ($path in $temporary) {
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner changed: $path" }
                Remove-Item -LiteralPath $path -Force -Confirm:$false
            }
        }
        $result.cleanup = 'removed owned generated.cs/exe; retained compile/run logs and result.json'
    }
    catch { $result.cleanup = 'blocked: ' + $_.Exception.Message; $result.outcome = 'blocked' }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8
}
Write-Host "HEARTBEAT_RELAY_RESULT $($result.outcome) $OutputDirectory"
if ($result.outcome -ne 'passed') { exit 1 }
exit 0
