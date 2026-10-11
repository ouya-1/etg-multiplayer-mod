param([switch]$BaselineOnly)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/player-shot-render-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$files = @('src/EtgMultiplayerPlayerShots.cs','src/EtgMultiplayerPlayerShotLease.cs',
    'src/EtgMultiplayerProtocol.cs','src/EtgMultiplayerReliableStream.cs',
    'tests/PlayerShotLegacyLeaseFixture.cs','tests/PlayerShotRenderTests.cs','tests/test_player_shot_render.ps1')
foreach ($file in $files) { Copy-Item -LiteralPath (Join-Path $project $file) -Destination $run }
Get-ChildItem -LiteralPath $run -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerPlayerShots.cs'))
$methods = [regex]::Matches($source, '(?ms)^        private void (?:TickTeammateShots|TickTeammateShot|DestroyTeammateShot)\([^)]*\).*?^        \}')
$fields = [regex]::Match($source, '(?ms)^        private readonly List<KeyValuePair<ulong, PlayerShot>> scratchTeammateShotSnapshot =.*?^        private bool teammateShotScratchInUse;').Value
if ($methods.Count -ne 3 -or -not $fields) { throw 'Unexpected render source shape' }
$baseline = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    $fields + "`n" + (($methods | ForEach-Object Value) -join "`n") + "`n} }"
function Invoke-Case([string]$Name,[string]$Text,[string]$Expected='') {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs,$Text)
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 "/out:$exe" $cs `
        (Join-Path $run 'PlayerShotRenderTests.cs') (Join-Path $run 'PlayerShotLegacyLeaseFixture.cs') `
        (Join-Path $run 'EtgMultiplayerPlayerShotLease.cs') (Join-Path $run 'EtgMultiplayerProtocol.cs') `
        (Join-Path $run 'EtgMultiplayerReliableStream.cs')
    if ($LASTEXITCODE) { throw "Compilation failed $Name" }
    $log = @(& $exe)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^PLAYER-SHOT-RENDER checks=')) { throw "Incomplete test $Name" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*FAIL $Expected*")) { throw "Mutation not caught $Name" }
    } elseif ($exit) { Write-Host ($log -join "`n"); throw 'Render baseline failed' }
    else { Write-Host ($log -join "`n") }
}
Invoke-Case baseline $baseline
if (-not $BaselineOnly) {
    $mutations = @(
        @('always-allocate','bool ownsScratch = !teammateShotScratchInUse;','bool ownsScratch = false;','warmed rendering has no managed container allocations'),
        @('nested-shares','bool ownsScratch = !teammateShotScratchInUse;','bool ownsScratch = true;','nested render retains outer snapshot'),
        @('retain-snapshot','snapshot.Clear();','','colliders disabled and scratch released'),
        @('retain-colliders','colliders.Clear();','','colliders disabled and scratch released'),
        @('retain-lease','if (ownsScratch) teammateShotScratchInUse = false;','','colliders disabled and scratch released'),
        @('nested-releases-lease','if (ownsScratch) teammateShotScratchInUse = false;','teammateShotScratchInUse = false;','nested exception cannot release outer scratch lease'),
        @('skip-colliders','sprite.GetComponents<Collider>(colliders);','','new SetSprite collider disabled in same pass'),
        @('ttl-shortened','> 0.75f','>= 0.75f','ttl boundary remains inclusive'),
        @('age-uncapped','Mathf.Min(0.1f, Time.unscaledTime - shot.frame.lastPacket)','Time.unscaledTime - shot.frame.lastPacket','unchanged capped extrapolation and smoothing'),
        @('missing-repeated','if (!shot.countedMissing)','if (true)','missing prefab logged once without retained references')
    )
    foreach ($m in $mutations) {
        if (-not $baseline.Contains($m[1])) { throw "Mutation target missing $($m[0])" }
        Invoke-Case $m[0] $baseline.Replace($m[1],$m[2]) $m[3]
        Write-Host "MUTATION REJECTED $($m[0])"
    }
}
$tick = [regex]::Match($source, '(?ms)^        private void TickPlayerShots\(float dt\).*?^        \}').Value
if (-not $tick.Contains('TickTeammateShots(dt);') -or
    -not $tick.Contains('if (gameOverRequested || settlementFinalized) return;') -or
    -not $tick.Contains('if (!sessionStarted || !CanCreateEnemyDummies()) return;')) { throw 'Render gating changed' }
$clear = [regex]::Match($source, '(?ms)^        private void ClearPlayerShotState\(\).*?^        \}').Value
if ($clear -match 'scratchTeammateShot|teammateShotScratchInUse') { throw 'Session cleanup must not invalidate an active render lease' }
[ordered]@{passed=$true; nativeUnityExecution=$false; mutations=@($mutations).Count; wiringChecks=1} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Host "PLAYER-SHOT-RENDER $run (offline; no Unity FPS/network/GC-stall evidence)"
