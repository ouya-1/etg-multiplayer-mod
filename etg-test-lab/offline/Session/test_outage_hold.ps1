param(
    [switch]$Mutations,
    # Product file to slice. Defaults to this checkout's src; a pre-fix copy is the fail-first control.
    [string]$ModSource = '',
    # Holds PeerTimeout. Defaults to this checkout's EtgMultiplayerSession.cs.
    [string]$SessionSource = ''
)
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
# #366: enemy-replica / teammate-body outage hold contract. Slices the product's hold rule, its enemy and body
# callers, the per-frame downlink-gap bookkeeping and their constants from EtgMultiplayerMod.cs (PeerTimeout
# from EtgMultiplayerSession.cs) by brace/line matching; no Unity start.
$project = (Join-Path $PSScriptRoot '../../..')
if (-not $ModSource) { $ModSource = Resolve-EtgmSrc $project 'EtgMultiplayerMod.cs' }
$ModSource = [IO.Path]::GetFullPath($ModSource)
if (-not $SessionSource) { $SessionSource = Resolve-EtgmSrc $project 'EtgMultiplayerSession.cs' }
$SessionSource = [IO.Path]::GetFullPath($SessionSource)
$run = Join-Path ([IO.Path]::GetTempPath()) ('etgm-outage-hold-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
$body = [IO.File]::ReadAllText($ModSource)
$enemyBody = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerModEnemyLifecycle.cs'))
$heartbeatBody = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerModNetworkHeartbeat.cs'))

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
$pieces.Add('using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($header in @('internal static bool ReplicaHeldByOutage(float replicaSilence, float linkSilence, float lastGap, float sinceGapEnded)',
        'private bool EnemyReplicaHeldByOutage(float replicaSilence)', 'private bool RemotePoseFresh(Peer p)',
        'private void AdvanceDownlinkSilence(float dt)')) {
    $owner = if ($header.StartsWith('private bool EnemyReplicaHeldByOutage')) { $enemyBody }
        elseif ($header.StartsWith('private void AdvanceDownlinkSilence')) { $heartbeatBody } else { $body }
    $pieces.Add((Get-Block $owner $header))
}
foreach ($marker in @('const float EnemyOutageHoldSlack =', 'const float EnemyOutageRecoveryGrace =',
        'const float EnemyOutageMinimumGap =', 'private float linkSilenceLastFrame', 'private float lastDownlinkGap;',
        'private float lastDownlinkGapEndedAt')) {
    $owner = if ($marker -cin 'const float EnemyOutageHoldSlack =', 'const float EnemyOutageRecoveryGrace =') { $body } else { $heartbeatBody }
    $pieces.Add((Get-Line $owner $marker))
}
$pieces.Add((Get-Line $heartbeatBody 'private readonly EtgMultiplayerConnectionStateCore connectionState ='))
$pieces.Add((Get-Line $heartbeatBody 'private float sinceLastRx {'))
$pieces.Add((Get-Line ([IO.File]::ReadAllText($SessionSource)) 'private const float PeerTimeout ='))
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
$extracted = Join-Path $run 'OutageHoldProduct.cs'
[IO.File]::WriteAllText($extracted, $text)
$originalFixture = Join-Path $PSScriptRoot '../Gameplay/OutageHoldTests.cs'
$connectionCore = Resolve-EtgmSrc $project 'EtgMultiplayerConnectionStateCore.cs'
$fixtureText = [IO.File]::ReadAllText($originalFixture)
$fixtureText = $fixtureText.Replace('        private float sinceLastRx = 999f;', '')
$clockSeeds = [regex]'(?m)\bsinceLastRx = (999f|0f|parked|8\.5f|2\.9f|3\.4f|8\.9f|0\.05f);'
if ($clockSeeds.Matches($fixtureText).Count -ne 10) { throw 'Expected ten original clock seeds' }
$fixtureText = $clockSeeds.Replace($fixtureText, 'connectionState.SetSinceLastRx($1);')
$fixture = Join-Path $run 'OutageHoldFixture.cs'
[IO.File]::WriteAllText($fixture, $fixtureText, [Text.UTF8Encoding]::new($false))
@($ModSource, $SessionSource, $fixture, $extracted, $PSCommandPath) | ForEach-Object {
    $item = Get-Item -LiteralPath $_
    [ordered]@{ path = $item.FullName; size = $item.Length }
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'OutageHoldTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture $connectionCore 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw ('Outage hold test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
$rejected = [Collections.Generic.List[string]]::new()
if ($Mutations) {
    $mutants = @(
        # The shipped 2026-10-27 shape: link silence compared against the replica's own timeout.
        @('same-threshold', 'return explained + EnemyOutageHoldSlack >= replicaSilence;', 'return linkSilence >= 3f;'),
        @('no-slack', 'return explained + EnemyOutageHoldSlack >= replicaSilence;', 'return explained >= replicaSilence;'),
        @('no-recovery-grace', 'explained = Math.Max(explained, lastGap + sinceGapEnded);', ';'),
        @('every-reset-is-a-gap', 'sinceLastRx < linkSilenceLastFrame && linkSilenceLastFrame >= EnemyOutageMinimumGap',
            'sinceLastRx < linkSilenceLastFrame'),
        @('always-hold', 'return explained + EnemyOutageHoldSlack >= replicaSilence;', 'return true;'),
        @('reconnect-is-a-gap', ' && linkSilenceLastFrame < PeerTimeout)', ')'),
        @('lost-link-not-held', 'sinceLastRx >= PeerTimeout || ', ''),
        @('host-enemy-held', 'return IsClient && (sinceLastRx', 'return (sinceLastRx'),
        @('body-past-peer-timeout', 'IsClient && sinceLastRx < PeerTimeout', 'IsClient'),
        @('host-body-held', 'return poseAge < 3f || IsClient && ', 'return poseAge < 3f || ')
    )
    foreach ($m in $mutants) {
        $count = ([regex]::Matches($text, [regex]::Escape($m[1]))).Count
        if ($count -ne 1) { throw ('Mutation anchor ' + $m[0] + ' matched ' + $count + ' times') }
        $mutant = Join-Path $run ($m[0] + '.cs')
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture $connectionCore 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw ('Mutation did not compile: ' + $m[0]) }
        $mutantLog = @(& $mutantExe 2>&1)
        if ($LASTEXITCODE -eq 0) { throw ('Mutation survived: ' + $m[0]) }
        $killedBy = @($mutantLog | Where-Object { $_ -like 'FAIL *' } | ForEach-Object { $_.Substring(5) })
        Write-Host ('MUTATION-REJECTED ' + $m[0] + ' by ' + ($killedBy -join ','))
        $rejected.Add($m[0])
    }
}
[ordered]@{
    passed = ($exit -eq 0)
    modSource = $ModSource
    sessionSource = $SessionSource
    summary = ($log | Where-Object { $_ -like 'OUTAGE-HOLD*' })
    failed = @($log | Where-Object { $_ -like 'FAIL *' })
    mutationsRejected = $rejected
    nativeUnityExecution = $false
    experience = 'Offline hold-rule contract only; the on-screen outage behaviour is verified natively.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Host ('OUTAGE-HOLD-EVIDENCE ' + $run)
exit $exit
