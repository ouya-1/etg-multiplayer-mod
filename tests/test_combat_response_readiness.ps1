$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\combat-response-readiness-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $PSScriptRoot 'RealPlayCombatResponse.cs'
$matches = [regex]::Matches([IO.File]::ReadAllText($source), '(?ms)^    private (?:bool (?:CombatResponse(?:InputReady|MotionSettled|CorridorClear|CanTravel|TravelEstablished)|(?:Try|Select)CombatResponseDirection)|IEnumerator (?:PrepareCombatResponse(?:Roll|Move)|WaitCombatResponse)|int CombatResponseProjectileCount|static float CombatResponse(?:ClosestApproach|TrajectoryClearance)|float CombatResponseRollTravel|Vector2 CombatResponseDirection|void (?:DriveCombatResponseTravel|ReleaseCombatResponseMovement|TraceCombatResponseRoll)|PlayerAction CombatResponseMoveAction)\([^)]*\).*?^    \}')
if ($matches.Count -ne 19) { throw 'Readiness method extraction mismatch' }
$extracted = Join-Path $run 'ReadinessMethod.cs'
[IO.File]::WriteAllText($extracted, "using System; using System.Collections; using System.Diagnostics; public sealed partial class RealPlayProbe {`r`n" + (($matches | ForEach-Object Value) -join "`r`n") + "`r`n}")
$fixture = Join-Path $PSScriptRoot 'CombatResponseReadinessTests.cs'
$exe = Join-Path $run 'ReadinessTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw "Readiness compilation failed: $run" }
@($source, $fixture, $PSCommandPath, $extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Readiness regression failed: $run" }
$baseline = [IO.File]::ReadAllText($extracted).Replace("`r`n", "`n")
$mutations = [ordered]@{
    'driver-without-gate' = @('if (!CombatResponseCanTravel()) return;', '')
    'travel-without-input-ready' = @('&& CombatResponseInputReady() && CombatResponseMotionSettled()', '&& CombatResponseMotionSettled()')
    'travel-during-measured-direction' = @('(combatResponseKind == "idle" || combatResponseKind == "aim" || combatResponseKind == "fire")', 'true')
    'unbounded-projectile-horizon' = @('time = Math.Max(0f, Math.Min(seconds, time));', '')
    'roll-as-linear-motion' = @('stats.speed.Evaluate(Mathf.Clamp01(rolling / duration))', 'rolling / duration')
    'roll-without-native-delay' = @('elapsed - .1f - delay', 'elapsed - .1f')
    'roll-without-landing-tail' = @('i < travel.Length; i++', 'i < travel.Length - 1; i++')
    'roll-reversed-relative-velocity' = @('projectileVelocity - direction', 'projectileVelocity + direction')
    'roll-selector-ignores-trajectory' = @('score = Math.Min(score, roll', 'score = Math.Min(score, false')
    'roll-selector-ignores-native-cast' = @('ground && CombatResponseCorridorClear(direction, distance)', 'ground')
    'reposition-shortens-roll' = @('combatPlayer.rollStats.GetModifiedDistance(combatPlayer) + 1f, true, out direction)', '1.5f, true, out direction)')
    'reposition-skips-state' = @('                AssertCombatResponseState();', '')
    'reposition-without-limit' = @('Time.realtimeSinceStartup >= until', 'false')
    'reposition-leaks-movement' = @('            combatResponseSeekingRoll = false;', '')
    'corridor-stale-origin' = @('combatPathStart = combatPlayer.specRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor);', '')
    'corridor-leaks-origin' = @('finally { combatPathStart = prior; }', 'finally { }')
    'blocked-travel-keeps-input' = @("                ReleaseCombatResponseMovement();`n                return;", '                return;')
    'zero-selection-drives-down' = @('if (combatResponseTravelDirection.sqrMagnitude == 0f) return;', '')
    'move-shortens-corridor' = @('return TryCombatResponseDirection(1.5f, false, out combatResponseDirection);', 'return TryCombatResponseDirection(1f, false, out combatResponseDirection);')
    'move-wait-without-limit' = @('if (Time.realtimeSinceStartup > until)', 'if (false)')
    'travel-established-without-gate' = @('return CombatResponseCanTravel()', 'return true')
    'travel-established-without-binding-sample' = @('&& Vector2.Dot(fullRunActions.Move.Vector, combatResponseTravelDirection) > .9f', '')
    'travel-established-without-command' = @('&& Vector2.Dot(combatPlayer.LastCommandedDirection, combatResponseTravelDirection) > .9f', '')
    'travel-established-without-displacement' = @('&& Vector2.Dot(combatPlayer.specRigidbody.UnitCenter - origin, combatResponseTravelDirection) > .1f', '')
    'roll-trace-without-player' = @('record("player", combatPlayer.GetInstanceID(), combatPlayer.specRigidbody);', '')
    'roll-trace-without-flush' = @('combatResponseRollMotion.Flush();', '')
}
foreach ($name in $mutations.Keys) {
    $change = $mutations[$name]
    if (-not $baseline.Contains($change[0])) { throw "Missing readiness mutation target: $name" }
    $mutantSource = Join-Path $run ($name + '.cs')
    $mutantExe = Join-Path $run ($name + '.exe')
    [IO.File]::WriteAllText($mutantSource, $baseline.Replace($change[0], $change[1]))
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$mutantExe" $mutantSource $fixture
    if ($LASTEXITCODE -ne 0) { throw "Readiness mutation did not compile: $name" }
    $message = (& $mutantExe 2>&1 | Out-String)
    $code = $LASTEXITCODE
    $message | Set-Content -LiteralPath (Join-Path $run ($name + '.log')) -Encoding utf8
    if ($code -eq 0 -or $message -notmatch 'FAIL ') { throw "Readiness mutation not detected: $name" }
    Write-Output "MUTATION REJECTED $name"
}
if (-not ([IO.File]::ReadAllText($source)).Contains('yield return PrepareCombatResponseRoll();')) {
    throw 'Roll request must prepare its native corridor'
}
if (-not ([IO.File]::ReadAllText($source)).Contains('yield return PrepareCombatResponseMove();')) {
    throw 'Move request must prepare its native corridor'
}
Write-Output "COMBAT-RESPONSE-READINESS $run"
