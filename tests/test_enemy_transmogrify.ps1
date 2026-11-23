#requires -Version 7.0
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'

$project = Split-Path -Parent $PSScriptRoot
$out = if ($OutputDirectory) {
    [IO.Path]::GetFullPath($OutputDirectory)
} else {
    Join-Path $env:TEMP ('etgm-transmogrify-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
}
if (Test-Path -LiteralPath $out) { throw "Output already exists: $out" }
$null = New-Item -ItemType Directory -Path $out

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$protocolPath = Join-Path $project 'src\EtgMultiplayerProtocol.cs'
$reliableStreamPath = Join-Path $project 'src\EtgMultiplayerReliableStream.cs'
$wirePath = Join-Path $project 'src\EtgMultiplayerEnemyTransmogrifyWire.cs'
$runtimePath = Join-Path $project 'src\EtgMultiplayerEnemyTransmogrify.cs'
$policyPath = Join-Path $project 'src\EtgMultiplayerTransportPolicy.cs'
$worldPath = Join-Path $project 'src\EtgMultiplayerWorld.cs'
$modPath = Join-Path $project 'src\EtgMultiplayerMod.cs'
$testsPath = Join-Path $project 'tests\EnemyTransmogrifyTests.cs'

$wireText = [IO.File]::ReadAllText($wirePath)
$runtimeText = [IO.File]::ReadAllText($runtimePath)
$protocolText = [IO.File]::ReadAllText($protocolPath)
$policyText = [IO.File]::ReadAllText($policyPath)
$worldText = [IO.File]::ReadAllText($worldPath)
$modText = [IO.File]::ReadAllText($modPath)

# Verify 4-place wire registration + Harmony hook + no client native Spawn/EraseFromExistence
$wiringChecks = @(
    @{ name = 'protocol-const'; ok = $protocolText.Contains('public const byte MsgEnemyTransmogrify = 0x1F;') }
    @{ name = 'policy-row'; ok = $policyText.Contains('Row(0x1F, ChannelId.Event, DeliveryKind.ReliableNoNagle, TransportPolicySource.Audited, "MsgEnemyTransmogrify")') }
    @{ name = 'world-payload'; ok = $worldText.Contains('type == EnemyTransmogrifyWire.Message') }
    @{ name = 'mod-complete-gate'; ok = $modText.Contains('case EnemyTransmogrifyWire.Message:') -and $modText.Contains('EnemyTransmogrifyWire.Validate(data, ProtocolRevision)') }
    @{ name = 'mod-dispatch'; ok = $modText.Contains('else if (type == EnemyTransmogrifyWire.Message) { if (IsClient) HandleEnemyTransmogrify(data); }') }
    @{ name = 'mod-hook-install'; ok = $modText.Contains('InstallEnemyTransmogrifyHooks(h);') }
    @{ name = 'mod-clear-hook'; ok = $modText.Contains('ClearEnemyTransmogrify();') }
    @{ name = 'runtime-replica-guard'; ok = $runtimeText.Contains('if (IsNetworkEnemyReplica(__instance)) return false;') }
    @{ name = 'runtime-no-native-spawn-or-erase'; ok = (-not $runtimeText.Contains('AIActor.Spawn(')) -and (-not $runtimeText.Contains('EraseFromExistence(')) }
)
foreach ($w in $wiringChecks) {
    if (-not $w.ok) { throw "Wiring check failed: $($w.name)" }
    Write-Output ("WIRING PASS " + $w.name)
}

function Invoke-Suite([string]$Name, [string]$WireOverride = '', [string[]]$RunArgs = @(), [string]$ExpectedFail = '') {
    $wireFile = $wirePath
    if ($WireOverride) {
        $wireFile = Join-Path $out "$Name.Wire.cs"
        [IO.File]::WriteAllText($wireFile, $WireOverride)
    }
    $exe = Join-Path $out "$Name.exe"
    $compileOut = & $csc /nologo /langversion:5 /utf8output "/out:$exe" $protocolPath $reliableStreamPath $wireFile $testsPath 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Compile failed ($Name): $compileOut" }
    $log = @(& $exe @RunArgs 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$Name.log") -Encoding utf8
    if (-not ($log -match '^ENEMY-TRANSMOGRIFY checks=')) { throw "Incomplete output ($Name): $log" }
    if ($ExpectedFail) {
        if ($exit -eq 0 -or -not ($log -like "*$ExpectedFail*")) {
            throw "Negative control '$Name' did not fail as expected (exit=$exit, expected='$ExpectedFail')"
        }
        Write-Output ("NEG-CONTROL PASS $Name -> caught '$ExpectedFail' (exit=$exit)")
    } else {
        if ($exit -ne 0) { throw "Baseline failed (exit=$exit): $($log -join "`n")" }
        $log | ForEach-Object { Write-Output $_ }
    }
}

try {
    # 1. Baseline: 5 callers + idempotency + IsTransmogrified + wire gate + floor reset + scope
    Invoke-Suite -Name 'baseline'

    # 2. Four negative controls: missing-capture, wrong-guid, wrong-position, duplicate-event
    Invoke-Suite -Name 'neg-missing-capture' -RunArgs @('--fault=missing-capture') -ExpectedFail 'FAIL caller1-BulletStatusEffectItem: host captured and built wire packet'
    Invoke-Suite -Name 'neg-wrong-guid' -RunArgs @('--fault=wrong-guid') -ExpectedFail 'FAIL caller1-BulletStatusEffectItem: client applied'
    Invoke-Suite -Name 'neg-wrong-position' -RunArgs @('--fault=wrong-position') -ExpectedFail 'FAIL caller1-BulletStatusEffectItem: poof VFX position matches host CenterPosition'

    $dupAnchor = 'if (appliedEntities.Contains(frame.EntityId))'
    if (-not $wireText.Contains($dupAnchor)) { throw 'Missing idempotency anchor for duplicate-event negative control' }
    $dupMutated = $wireText.Replace($dupAnchor, 'if (false && appliedEntities.Contains(frame.EntityId))')
    Invoke-Suite -Name 'neg-duplicate-event' -WireOverride $dupMutated -ExpectedFail 'FAIL idempotency: duplicate event for same entity does not replay'

    Write-Output "ENEMY-TRANSMOGRIFY-SUITE PASS output=$out"
} finally {
    Get-ChildItem -LiteralPath $out -Filter '*.exe' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    Get-ChildItem -LiteralPath $out -Filter '*.cs' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
}
