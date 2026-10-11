param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/foyer-bossrush-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$inputs = @('src/EtgMultiplayerFoyerBossRush.cs', 'src/EtgMultiplayerFoyerGate.cs',
    'src/EtgMultiplayerFoyerLobby.cs', 'src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerCombat.cs', 'src/EtgMultiplayerLobbyRules.cs',
    'decompiled/ShortcutElevatorController.cs', 'decompiled/ShortcutDefinition.cs',
    'tests/FoyerBossRushTests.cs', 'tests/test_foyer_bossrush.ps1')
@($inputs | ForEach-Object {
    $source = Join-Path $project $_
    $snapshot = Join-Path $out (Split-Path -Leaf $_)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [ordered]@{ source=$source; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}) | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
function Extract([string]$file, [string]$name) {
    $text = Get-Content -LiteralPath (Join-Path $out $file) -Raw
    $hits = [regex]::Matches($text, '(?m)^[ \t]*private [^\r\n]*\b' + $name + '\([^\r\n]*\)')
    if ($hits.Count -ne 1) { throw "Extraction not unique: $file/$name" }
    $start = $hits[0].Index
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "Unbalanced: $file/$name" }
    $text.Substring($start, $end - $start)
}
$gate = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerFoyerGate.cs') -Raw
$lobby = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerFoyerLobby.cs') -Raw
foreach ($pair in @(
    @((Extract 'EtgMultiplayerFoyerGate.cs' 'InstallFoyerGateHooks'), 'InstallFoyerBossRushHooks(harmony);'),
    @((Extract 'EtgMultiplayerFoyerLobby.cs' 'RequestLobbyStart'), 'FreezeFoyerRushEntry();'),
    @((Extract 'EtgMultiplayerFoyerLobby.cs' 'CancelLobbyStart'), 'ResetFoyerRushEntry();'),
    @((Extract 'EtgMultiplayerFoyerLobby.cs' 'ResetFoyerLobby'), 'ResetFoyerRushEntry();'),
    @((Extract 'EtgMultiplayerFoyerGate.cs' 'TickFoyerGate'), 'FoyerRushAssemblyMask() == lobbyMembers'))) {
    if (-not $pair[0].Contains($pair[1])) { throw "Missing product wiring: $($pair[1])" }
}
$product = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerFoyerBossRush.cs') -Raw
$extracted = "using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
foreach ($name in @('ObserveFoyerSlot', 'IsMainFoyerDoor', 'FoyerAssemblyPoint', 'FoyerAssemblyMask')) {
    $extracted += (Extract 'EtgMultiplayerFoyerGate.cs' $name) + "`n"
}
$extracted += (Extract 'EtgMultiplayerCombat.cs' 'IsFinite') + "`n"
foreach ($name in @('RequestLobbyStart', 'CancelLobbyStart')) {
    $extracted += (Extract 'EtgMultiplayerFoyerLobby.cs' $name) + "`n"
}
$timer = [regex]::Matches((Extract 'EtgMultiplayerMod.cs' 'StartSession'), 'startLoadTimer = [^;]+;')
if ($timer.Count -ne 1) { throw 'Missing start timer assignment.' }
$extracted += "private void SetStartTimer() { $($timer[0].Value) } } }`n"
$extracted += 'public partial class ShortcutElevatorController { ' +
    (Extract 'ShortcutElevatorController.cs' 'OnElevatorTriggerEnter') + ' }'
$cases = @(
    @('Baseline','','',''),
    @('Payment','&& RushPaid != null && (bool)RushPaid.GetValue(foyerRushElevator)','','unpaid cannot assemble'),
    @('Rotation','&& RushRotating != null && !(bool)RushRotating.GetValue(foyerRushElevator)','','rotation cannot assemble'),
    @('Departing','&& RushDeparting != null && !(bool)RushDeparting.GetValue(foyerRushElevator)','','departing cannot assemble'),
    @('Renderer','&& foyerRushFloor.renderer.enabled','','hidden native floor cannot assemble'),
    @('Selection','&& (!foyerRushFrozen || choice.Equals(foyerRushSelection))','','selection change cancels assembly'),
    @('Client','if (plugin.IsClient) return false;','if (plugin.IsClient) return true;','client cannot independently depart even with another selection'),
    @('Member','plugin.FoyerRushAssemblyMask() == plugin.lobbyLoadMembers','true','missing member cannot depart after commit'),
    @('Commit','plugin.sessionStarted && plugin.foyerRushFrozen','true','no native departure before shared commit'),
    @('Timer','startLoadTimer = foyerRushFrozen ? -1f : 2f;','startLoadTimer = 2f;','native entry suppresses ordinary timer'),
    @('FrozenEntry','return lobbyStage == 0 && FoyerRushAvailable()','return FoyerRushAvailable()','front prepare cannot redirect to elevator'),
    @('Foot','point = player.SpriteBottomCenter.XY();','point = player.transform.position;','local native foot position used'),
    @('Expiry','Time.unscaledTime - peer.lastPacketTime <= 1.5f','true','expired pose cannot commit'),
    @('Reset','foyerRushFrozen = false;','','reset clears native references and snapshot')
)
$results = foreach ($case in $cases) {
    if ($case[0] -ne 'Baseline' -and -not $Mutations) { continue }
    $combined = $product + "`n" + $extracted
    if ($case[1]) {
        if (-not $combined.Contains($case[1])) { throw "Missing mutation: $($case[0])" }
        $combined = $combined.Replace($case[1], $case[2])
    }
    $dir = Join-Path $out $case[0]
    $null = New-Item -ItemType Directory -Path $dir
    # Keep using directives at the head of their own generated compilation units.
    $split = $combined.IndexOf("`nusing System; using UnityEngine;", [StringComparison]::Ordinal)
    if ($split -lt 0) { throw 'Compilation boundary missing.' }
    $adapter = Join-Path $dir 'adapter.cs'
    $methods = Join-Path $dir 'methods.cs'
    [IO.File]::WriteAllText($adapter, $combined.Substring(0, $split))
    [IO.File]::WriteAllText($methods, $combined.Substring($split))
    $exe = Join-Path $dir 'tests.exe'
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 "/out:$exe" `
        $adapter $methods (Join-Path $out 'FoyerBossRushTests.cs') (Join-Path $out 'ShortcutDefinition.cs') `
        (Join-Path $out 'EtgMultiplayerLobbyRules.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $dir 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $dir" }
    $log = @(& $exe 2>&1); $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $dir 'run.log')
    $passed = if ($case[0] -eq 'Baseline') { $code -eq 0 } else { $code -ne 0 -and ($log -join "`n").Contains('FAIL: ' + $case[3]) }
    if (-not $passed) { throw "Unexpected result: $dir`n$($log -join "`n")" }
    [ordered]@{ case=$case[0]; passed=$passed; exitCode=$code; output=$log }
}
[ordered]@{ passed=$true; nativeUnityExecution=$false; harmonyPatchExecution=$false; cases=@($results); evidence=$out } |
    ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json')
