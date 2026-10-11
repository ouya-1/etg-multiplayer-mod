param([switch]$Mutations, [string]$BeforeFloors = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/bossrush-floors-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$inputs = @('src/BossRushRoutes.cs', 'src/EtgMultiplayerBossRushFloors.cs', 'src/EtgMultiplayerFloors.cs',
    'src/EtgMultiplayerCheckpointTransfer.cs', 'src/EtgMultiplayerHostContinuation.cs',
    'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerRecoveryState.cs',
    'tests/BossRushFloorTests.cs', 'tests/test_bossrush_floors.ps1', 'decompiled/GameManager.cs')
$manifest = @($inputs | ForEach-Object {
    $source = Join-Path $project $_
    $snapshot = Join-Path $out (Split-Path -Leaf $_)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [ordered]@{ source=$source; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
})
if ($BeforeFloors) {
    $beforeSnapshot = Join-Path $out 'BeforeFloors.cs'
    Copy-Item -LiteralPath $BeforeFloors -Destination $beforeSnapshot
    $manifest += [ordered]@{ source=$BeforeFloors; snapshot=$beforeSnapshot; sha256=(Get-FileHash -LiteralPath $beforeSnapshot).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
function Extract([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw "Not unique: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "Unbalanced: $signature" }
    $text.Substring($start, $end - $start)
}
$floors = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerFloors.cs') -Raw
$routes = Get-Content -LiteralPath (Join-Path $out 'BossRushRoutes.cs') -Raw
$adapter = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerBossRushFloors.cs') -Raw
$native = Get-Content -LiteralPath (Join-Path $out 'GameManager.cs') -Raw
$signatures = @('private sealed class FloorDescriptor', 'private static byte[] BuildFloorDescriptor(',
    'private void AcceptFloorDescriptor(', 'private static bool FloorAlreadyStandsHere(', 'private static bool NativeFloorReady(',
    'private static bool NativeFloorDestinationMatches(', 'internal static bool IsPastScene(')
if ($floors.Contains('private void BeginClientFloorWait(')) {
    $signatures += 'private void BeginClientFloorWait('
}
$extracted = "using System; using System.Text; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
$pastScenes = [regex]::Match($floors, '(?s)private static readonly string\[\] PastSceneNames = \{.*?\};')
if (-not $pastScenes.Success) { throw 'Missing actual Past scene declaration.' }
$extracted += $pastScenes.Value + "`n"
foreach ($signature in $signatures) { $extracted += (Extract $floors $signature) + "`n" }
$extracted += "} } public partial class GameManager {`n" + (Extract $native 'private void InstantLoadBossRushFloor(') + '}'
# Wiring checks cover the real call sites; the native call spies below execute the shared adapter.
$checkpoint = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerCheckpointTransfer.cs') -Raw
$extracted += "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    (Extract $checkpoint 'private void CompleteCheckpointBarrier(') + '} }'
$continuation = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerHostContinuation.cs') -Raw
foreach ($pair in @(
    @($floors, 'InstallBossRushFloorHooks(harmony);'),
    @($floors, 'else InvokeNativeFloorDestination(currentFloorDescriptor);'),
    @($checkpoint, 'if (barrier.floor.bossRushMode != 0) InvokeNativeFloorDestination(barrier.floor);'),
    @($continuation, 'InvokeNativeFloorDestination(checkpoint.floor);'),
    @($continuation, 'FloorDestinationAvailable(checkpoint.floor, GameManager.Instance)'),
    @($continuation, 'checkpoint.floor.bossRushMode != currentFloorDescriptor.bossRushMode'))) {
    if (-not $pair[0].Contains($pair[1])) { throw "Missing wiring: $($pair[1])" }
}
$cases = @(
    @('Baseline', '', '', '', ''),
    @('WireMode', 'floors', 'packet[27] = floor.bossRushMode;', 'packet[27] = 0;', 'wire preserves mode'),
    @('ReadMode', 'floors', 'floor.bossRushMode = packet[27];', 'floor.bossRushMode = 0;', 'receiver preserves native destination'),
    @('SceneIndex', 'routes', '!string.Equals(scene, Scenes[index], StringComparison.Ordinal)', 'false', 'wrong scene index rejected before state change'),
    @('SameScene', 'floors', '|| !NativeBossRushFloorMatches(floor, gm, definition)', '', 'ordinary same scene is not Boss Rush ready'),
    @('ForceFlow', 'adapter', 'entry.forceUseIfAvailable && ', '', 'unforced flow is not ready'),
    @('FlowName', 'adapter', 'entry.flowPath == flow', 'true', 'wrong flow is not ready'),
    @('GameMode', 'adapter', '(byte)gm.CurrentGameMode != floor.bossRushMode || ', '', 'wrong native mode is not ready'),
    @('Loader', 'adapter', 'gm.LoadCustomFlowForDebug(flow, prefab, floor.scene);', 'gm.LoadCustomLevel(floor.scene);', 'follow uses native flow not ordinary scene'),
    @('NextIndex', 'adapter', 'gm.SetNextLevelIndex(floor.nextIndex);', 'gm.SetNextLevelIndex(floor.nextIndex - 1);', 'follow uses native flow not ordinary scene'),
    @('SuperBound', 'routes', 'mode == Super ? Scenes.Length : 0', 'mode == Super ? Mainline.Length : 0', 'native route mapping 3/6'),
    @('HostMode', 'adapter', 'bossRushMode = mode,', 'bossRushMode = 0,', 'host authorizes native Boss Rush before generation'),
    @('ClientGuard', 'adapter', 'if (plugin.IsClient) return plugin.followingHostLoad;', '', 'client cannot start independent native flow'),
    @('LoadGuard', 'adapter', 'if (plugin.hostFloorLoading) return false;', '', 'duplicate host load refused'),
    @('OfflineValidation', 'floors', '!BossRushRoutes.ValidDestination(floor.bossRushMode, floor.nextIndex, floor.scene)', 'false', 'unknown mode rejected before state change'),
    @('CheckpointFlow', 'floors', 'if (barrier.floor.bossRushMode != 0) InvokeNativeFloorDestination(barrier.floor);', 'if (false) InvokeNativeFloorDestination(barrier.floor);', 'checkpoint completion preserves Boss Rush on every outcome'),
    @('CheckpointBypass', 'floors', 'finally { checkpointLoadBypass = false; }', 'finally { }', 'checkpoint bypass unwinds on every outcome')
)
if ($BeforeFloors) { $cases += ,@('PriorReadiness', 'before', '', '', 'ordinary same scene is not Boss Rush ready') }
$results = foreach ($case in $cases) {
    if ($case[0] -ne 'Baseline' -and $case[0] -ne 'PriorReadiness' -and -not $Mutations) { continue }
    $texts = @{ floors=$extracted; routes=$routes; adapter=$adapter }
    if ($case[1] -eq 'before') {
        $before = Get-Content -LiteralPath $beforeSnapshot -Raw
        foreach ($signature in @('private static bool FloorAlreadyStandsHere(', 'private static bool NativeFloorReady(')) {
            $texts.floors = $texts.floors.Replace((Extract $floors $signature), (Extract $before $signature))
        }
    } elseif ($case[1]) {
        if (-not $texts[$case[1]].Contains($case[2])) { throw "Missing mutation: $($case[0])" }
        $texts[$case[1]] = $texts[$case[1]].Replace($case[2], $case[3])
    }
    $dir = Join-Path $out $case[0]
    $null = New-Item -ItemType Directory -Path $dir
    $sources = foreach ($name in @('floors', 'routes', 'adapter')) {
        $path = Join-Path $dir "$name.cs"
        [IO.File]::WriteAllText($path, $texts[$name], [Text.UTF8Encoding]::new($false))
        $path
    }
    $exe = Join-Path $dir 'tests.exe'
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 "/out:$exe" `
        @sources (Join-Path $out 'BossRushFloorTests.cs') 2>&1 | Set-Content -LiteralPath (Join-Path $dir 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $dir" }
    $log = @(& $exe 2>&1)
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $dir 'run.log')
    $passed = if ($case[0] -eq 'Baseline') { $code -eq 0 } else { $code -ne 0 -and ($log -join "`n").Contains('FAIL: ' + $case[4]) }
    if (-not $passed) { throw "Unexpected result: $dir`n$($log -join "`n")" }
    [ordered]@{ case=$case[0]; passed=$passed; exitCode=$code; expectedFailure=$case[4]; output=$log }
}
[ordered]@{ passed=$true; nativeUnityExecution=$false; evidence=$out; cases=@($results) } |
    ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json')
