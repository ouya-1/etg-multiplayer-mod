$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\fullrun-ending-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($name in @('RealPlayFullRun.cs','FullRunEndingTests.cs','test_fullrun_ending.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
}
Get-ChildItem -LiteralPath $inputs -File | Get-FileHash |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$source = Join-Path $inputs 'RealPlayFullRun.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; public partial class RealPlayProbe {')
foreach ($name in @('FullRunEndingTrigger', 'SelectFullRunEndingVeil', 'FullRunEndingGoal', 'DriveFullRunEndingEntry')) {
    $matches = [regex]::Matches($body, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('}')
$extracted = Join-Path $run 'EndingMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $inputs 'FullRunEndingTests.cs'
$exe = Join-Path $run 'EndingTests.exe'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw 'Ending compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Ending regression failed' }
$ending = [regex]::Match($body, '(?ms)^    private IEnumerator RunFullRunEnding\([^)]*\).*?^    \}').Value
foreach ($required in @('SelectFullRunEndingVeil(veils, dungeon.Exit)', 'Vector2 goal = FullRunEndingGoal(combatPlayer, trigger);',
    'CombatTick("ending-exit", goal);', 'DriveFullRunEndingEntry(trigger);', '!GameManager.Instance.PrimaryPlayer.IsInputOverridden',
    'EnsureFullRunBindings(combatPlayer, "ending scene");',
    'yield return WalkFullRunEndingChest(ark, walkUntil);',
    'yield return Barrier("fullrun-chest-ready");',
    'Check(exit != null, "FULLRUN native ending exit exists");',
    'Check(trigger != null, "FULLRUN native ending exit trigger exists");',
    'Time.realtimeSinceStartup + 90f', 'FULLRUN chest victory settlement',
    'Field<bool>("settlementFinalized") && Field<byte>("settlementReason") == 2',
    'FullRunSettlementRows(Field<IDictionary>("settlementStats"))',
    'FULLRUN chest bypasses native ending animation', 'new WaitForSecondsRealtime(0.15f)', '}, 150f);')) {
    if (-not $ending.Contains($required)) { throw "Native ending contract missing: $required" }
}
if ($ending -match 'FindObjectOfType<ExitController>|\.WarpToPoint\(|\.OnWarping\(|\.OnPreWarp\(|\.OnWarpDone\(|\.LoadCustomLevel\(|IsEndTimes\s*=|RequestVictorySettlement|BeginSettlement|ShootAction') {
    throw 'Ending fixture bypasses native entrance/terminal contract'
}
$walkAt = $ending.IndexOf('yield return WalkFullRunEndingChest(ark, walkUntil);')
$stopAt = $ending.IndexOf('combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;', $walkAt)
$barrierAt = $ending.IndexOf('yield return Barrier("fullrun-chest-ready");')
$pressAt = $ending.IndexOf('fullRunBindings[fullRunActions.InteractAction].value = 1f;')
if ($stopAt -lt $walkAt -or $barrierAt -lt $stopAt -or $pressAt -lt $barrierAt) {
    throw 'Chest readiness must follow actual navigation and stop movement before the interaction'
}
$mutations = @(
    @{ Name = 'other-room'; Before = ' || data.GetAbsoluteRoomFromPosition(cell) != room'; After = ''; Expected = 'FAIL other room veil rejected' },
    @{ Name = 'outside-map'; Before = '!data.CheckInBoundsAndValid(cell.x, cell.y) || '; After = ''; Expected = 'FAIL outside map cannot select nearest room' },
    @{ Name = 'inactive-veil'; Before = ' || !veil.gameObject.activeInHierarchy'; After = ''; Expected = 'FAIL unready veil rejected 1' },
    @{ Name = 'receiver-veil'; Before = ' || warp.OnlyReceiver'; After = ''; Expected = 'FAIL unready veil rejected 4' },
    @{ Name = 'uninitialized-veil'; Before = ' || warp.OnWarping == null'; After = ''; Expected = 'FAIL unready veil rejected 7' },
    @{ Name = 'non-trigger'; Before = ' && collider.IsTrigger'; After = ''; Expected = 'FAIL unready veil rejected 17' },
    @{ Name = 'disabled-trigger'; Before = ' && collider.Enabled'; After = ''; Expected = 'FAIL unready veil rejected 16' },
    @{ Name = 'ambiguous-veil'; Before = 'if (selected != null) return null;'; After = ''; Expected = 'FAIL ambiguous veil rejected' },
    @{ Name = 'sprite-center-target'; Before = 'return player.CenterPosition + (trigger.UnitCenter - player.specRigidbody.PrimaryPixelCollider.UnitCenter);'; After = 'return trigger.UnitCenter;'; Expected = 'FAIL entrance target compensates player primary center offset' },
    @{ Name = 'coarse-final-radius'; Before = '0.0625f * 0.0625f'; After = '0.7f * 0.7f'; Expected = 'FAIL last leg continues inside old waypoint radius' },
    @{ Name = 'override-during-native-entry'; Before = 'player.IsInputOverridden || '; After = ''; Expected = 'FAIL native entrance override not overwritten' },
    @{ Name = 'override-during-roll'; Before = ' || player.IsDodgeRolling'; After = ''; Expected = 'FAIL native rolling not overwritten' },
    @{ Name = 'direct-walk-from-far'; Before = 'if (remaining.sqrMagnitude > 1.25f * 1.25f) return;'; After = ''; Expected = 'FAIL far entrance keeps navigation' }
)
foreach ($mutation in $mutations) {
    $text = [IO.File]::ReadAllText($extracted)
    if (-not $text.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $text.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture
    if ($LASTEXITCODE -ne 0) { throw "Mutant did not compile: $($mutation.Name)" }
    $output = & $mutantExe 2>&1 | Out-String
    if ($LASTEXITCODE -eq 0 -or -not $output.Contains($mutation.Expected) -or $output -notmatch 'FULLRUN_ENDING checks=') { throw "Mutation not detected or incomplete: $($mutation.Name)" }
    [IO.File]::WriteAllText((Join-Path $run ($mutation.Name + '.log')), $output)
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
@{passed=$true; mutationCount=$mutations.Count; nativeUnityExecution=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "FULLRUN-ENDING-EVIDENCE $run"
