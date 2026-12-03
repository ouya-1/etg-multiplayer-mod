$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$run = Join-Path (Split-Path -Parent $PSScriptRoot) ('build/fullrun-coop-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$manifest = foreach ($name in @('RealPlayFullRunCoop.cs','RealPlayFullRun.cs','RealPlayWaterFixture.cs','RealPlayCombat.cs','FullRunCoopTests.cs','test_fullrun_coop.ps1')) {
    $source = Join-Path $PSScriptRoot $name
    Copy-Item -LiteralPath $source -Destination $inputs
    [pscustomobject]@{ source=$source; sha256=(Get-FileHash -LiteralPath (Join-Path $inputs $name)).Hash }
}
$coop = Get-Content -LiteralPath (Join-Path $inputs 'RealPlayFullRunCoop.cs') -Raw
$water = Get-Content -LiteralPath (Join-Path $inputs 'RealPlayWaterFixture.cs') -Raw
$combat = Get-Content -LiteralPath (Join-Path $inputs 'RealPlayCombat.cs') -Raw
$fullrun = Get-Content -LiteralPath (Join-Path $inputs 'RealPlayFullRun.cs') -Raw
$parts = [Collections.Generic.List[string]]::new()
$parts.Add('using System; using System.IO; using System.Collections; using System.Collections.Generic; public sealed partial class RealPlayProbe {')
$install = [regex]::Matches($combat, '(?ms)^    private void InstallCombatProbe\(\).*?^    \}')
if ($install.Count -ne 1) { throw 'Combat bootstrap extraction mismatch' }
$parts.Add($install[0].Value)
foreach ($name in @('RequireFullRunCoop','FullRunCoopRoomPending','FullRunExposureGoal','PrepareFullRunDowning','RestoreFullRunRescuedHealth',
    'BeginFullRunRescueShield','EndFullRunRescueShield','FullRunLiveBosses')) {
    $matches = [regex]::Matches($coop, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($matches.Count -ne 1) { throw "Coop method extraction mismatch: $name" }
    $parts.Add($matches[0].Value)
}
foreach ($name in @('ReadFullRunShareInput','RecordFullRunShareEvent','ObserveFullRunShareTick',
    'ObserveFullRunShareRequest','ObserveFullRunShareSend','ObserveFullRunShareReceive','ObserveFullRunShareResult',
    'FullRunSharePositionReady','FullRunShareWalkGoal','SettleFullRunShareSender','FullRunArrivalShareSite')) {
    $matches = [regex]::Matches($coop, '(?ms)^    (?:private|public) [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($matches.Count -ne 1) { throw "Share observer extraction mismatch: $name" }
    $parts.Add($matches[0].Value)
}
foreach ($name in @('FullRunRescueScene','FullRunRescuePassed','FullRunSharePassed','FullRunRescueEvidence','FullRunShareEvidence','FullRunRescueCases','FullRunShareCases')) {
    $pattern = if ($name -like '*Cases') { '(?ms)^    private static readonly string\[\] ' + $name + '.*?;' }
        elseif ($name -like '*Evidence') { '(?ms)^    private sealed class ' + $name + '\b.*?^    \}' }
        else { '(?ms)^    private static [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}' }
    $matches = [regex]::Matches($coop, $pattern)
    if ($matches.Count -ne 1) { throw "Extraction mismatch: $name" }
    $parts.Add($matches[0].Value)
}
foreach ($name in @('FullRunWaterPassed','FullRunWaterPrefab','FullRunOilDefinition','FullRunFixtureMotionObserved')) {
    $match = [regex]::Matches($water, '(?ms)^    private static [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($match.Count -ne 1) { throw "Water method extraction mismatch: $name" }
    $parts.Add($match[0].Value)
}
$parts.Add('}')
$walk = [regex]::Matches($water, '(?ms)^    private IEnumerator WalkFullRunFixturePoint\([^)]*\).*?^    \}')
if ($walk.Count -ne 1) { throw 'Water walk extraction mismatch' }
$parts.Add('public sealed partial class RealPlayProbe {')
$parts.Add($walk[0].Value)
$parts.Add('}')
$original = $parts -join "`r`n"
function Test-Compiled([string]$name, [string]$source, [bool]$mutated) {
    $file = Join-Path $run "$name.cs"
    $exe = Join-Path $run "$name.exe"
    [IO.File]::WriteAllText($file,$source)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" `
        $file (Join-Path $inputs 'FullRunCoopTests.cs') 2>&1 | Set-Content -LiteralPath (Join-Path $run "$name-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $name $run" }
    $result = @(& $exe)
    $exit = $LASTEXITCODE
    $result | Set-Content -LiteralPath (Join-Path $run "$name.log")
    if ($mutated) {
        if ($exit -eq 0 -or -not ($result -match '^FAIL:')) { throw "Mutation survived: $name" }
    } elseif ($exit -ne 0) { throw "Regression failed: $run" }
    $result
}
$baseline = @(Test-Compiled baseline $original $false)
$baseline
$anchors = @('row.death > 0','row.downBosses > 0','row.progress > 0f','row.committed','row.recovered',
    'row.bossHit','row.shared','row.claimed','row.retired','row.senderUnchanged',
    'baseline &&','moved &&','animated &&','wet &&','targetOut &&','controlBurning &&','!controlWet','distance >= .5f',
    'typeof(EtgMultiplayer.EtgMultiplayerPlugin)', '!candidate.gameObject.scene.IsValid()', 'candidate.name == "Blue Drum"',
    'candidate.leavesGoopTrail', '!candidate.goopType.CanBeIgnited', 'candidate.GetComponent<MinorBreakable>() != null',
    'candidate.specRigidbody != null', 'oil.CanBeIgnited', '"shared_auto_002"',
    '"assets/data/prefabs/interactable objects/blue drum.prefab"', '"assets/data/goops/oil goop.asset"',
    'CombatMoveTo(point, .2f)', 'changes >= 2', 'step > .01f', '!float.IsInfinity(step)',
    'if (!value) Check(false, message);', 'nearest != null ? nearest.specRigidbody.UnitCenter : room.area.UnitCenter',
    '!actor.healthHaver.IsBoss', 'actor.healthHaver.IsDead',
    '< Vector2.Distance(here, nearest.specRigidbody.UnitCenter)', 'if (slot != target) return;',
    'if (before > 1f)', 'health.ForceSetCurrentHealth(1f)', '!health.IsDead &&')
$count=0
$routeAnchor = 'FullRunRouteName == "Mainline" &&'
if ([regex]::Matches($original, [regex]::Escape($routeAnchor)).Count -ne 1) {
    throw 'Expected one Mainline-only scripted rescue selection guard'
}
$null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($routeAnchor,'')) $true
foreach ($anchor in $anchors) {
    if (-not $original.Contains($anchor)) { throw "Missing mutation anchor: $anchor" }
    $replacement = if ($anchor -eq 'typeof(EtgMultiplayer.EtgMultiplayerPlugin)') { 'mod.GetType()' }
        elseif ($anchor -eq 'if (slot != target) return;') { '' }
        elseif ($anchor -eq 'if (before > 1f)') { 'if (before >= 0f)' }
        elseif ($anchor -eq 'health.ForceSetCurrentHealth(1f)') { 'health.ForceSetCurrentHealth(0f)' }
        elseif ($anchor -eq 'if (!value) Check(false, message);') { 'Check(value, message);' }
        elseif ($anchor -eq 'nearest != null ? nearest.specRigidbody.UnitCenter : room.area.UnitCenter') { 'room.area.UnitCenter' }
        elseif ($anchor -eq '!actor.healthHaver.IsBoss' -or $anchor -eq 'actor.healthHaver.IsDead') { 'false' }
        elseif ($anchor.StartsWith('< Vector2.Distance')) { '> Vector2.Distance(here, nearest.specRigidbody.UnitCenter)' }
        elseif ($anchor -eq 'CombatMoveTo(point, .2f)') { 'CombatMoveTo(point)' }
        elseif ($anchor -eq 'changes >= 2') { 'changes >= 1' }
        elseif ($anchor.StartsWith('"')) { '"missing-asset"' }
        elseif ($anchor.EndsWith('&&')) { '' } else { 'true' }
    $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($anchor,$replacement)) $true
}
$lifetimeMutations = @(
    @{ Before='foreach (AIActor actor in actors)'; After='foreach (AIActor actor in CombatEnemies(room))' },
    @{ Before='actor.ParentRoom != room'; After='false' },
    @{ Before='!seen.Add(actor)'; After='false' },
    @{ Before='actor.CompanionOwner != null'; After='false' },
    @{ Before='actor.GetComponent<CompanionController>() != null'; After='false' },
    @{ Before='health > 0f'; After='true' },
    @{ Before='!float.IsInfinity(health)'; After='true' }
)
foreach ($mutation in $lifetimeMutations) {
    if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne 1) {
        throw "Lifetime mutation anchor mismatch: $($mutation.Before)"
    }
    $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($mutation.Before,$mutation.After)) $true
}
$shareMutations = @(
    @{ Before='if (count >= 4) return;'; After='if (count >= 40) return;' },
    @{ Before='fullRunShareObservations.Count >= 64'; After='fullRunShareObservations.Count >= 640' },
    @{ Before='Time.frameCount == p.fullRunShareFrame'; After='Time.frameCount >= p.fullRunShareFrame' },
    @{ Before='"acceptedByte=" + __0[12]'; After='"acceptedByte=" + 1' },
    @{ Before='"acceptedLocally=" + __result'; After='"acceptedLocally=" + true' },
    @{ Before='selected && positioned && distance <= 2f'; After='selected && positioned && distance <= 2.5f' },
    @{ Before='selected && positioned &&'; After='positioned &&' },
    @{ Before='selected && positioned &&'; After='selected &&' },
    @{ Before='Time.realtimeSinceStartup - stableSince >= .5f'; After='Time.realtimeSinceStartup - stableSince >= 0f' },
    @{ Before='Vector2.Distance(position, anchor) > .05f'; After='false' },
    @{ Before='if (slot == sender)'; After='if (true)' },
    @{ Before='distance <= 1.8f'; After='distance <= 2.5f' },
    @{ Before='Vector2.Distance(point + hitboxOffset, ground)'; After='Vector2.Distance(point, ground)' }
)
foreach ($mutation in $shareMutations) {
    if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne 1) {
        throw "Share mutation anchor mismatch: $($mutation.Before)"
    }
    $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($mutation.Before,$mutation.After)) $true
}
$healthMutations = @(
    @{ Before='if (slot != row.target) return;'; After='' },
    @{ Before='health.ForceSetCurrentHealth(100f)'; After='health.ForceSetCurrentHealth(1f)' },
    @{ Before='!Field<bool>("localDowned")'; After='true' },
    @{ Before='Field<byte>("localLifePhase") == 0'; After='true' },
    @{ Before='!health.PreventAllDamage'; After='true' },
    @{ Before='!combatPlayer.IsInputOverridden'; After='true' },
    @{ Before='before > 0f'; After='true' },
    @{ Before='!float.IsInfinity(before)'; After='true' }
)
foreach ($mutation in $healthMutations) {
    if (-not $original.Contains($mutation.Before)) { throw "Health mutation anchor missing: $($mutation.Before)" }
    $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($mutation.Before,$mutation.After)) $true
}
$shield = [regex]::Match($coop, '(?ms)^    private void BeginFullRunRescueShield\([^)]*\).*?^    \}').Value
$unshield = [regex]::Match($coop, '(?ms)^    private void EndFullRunRescueShield\([^)]*\).*?^    \}').Value
$shieldMutations = @(
    @{ Source=$shield; Before='if (slot != rescuer) return;'; After='' },
    @{ Source=$shield; Before='fullRunRescueShield == null'; After='true' },
    @{ Source=$shield; Before='!health.IsDead'; After='true' },
    @{ Source=$shield; Before='!Field<bool>("localDowned")'; After='true' },
    @{ Source=$shield; Before='!health.PreventAllDamage'; After='true' },
    @{ Source=$shield; Before='health.GetCurrentHealth() > 0f'; After='true' },
    @{ Source=$shield; Before='fullRunRescueShield = health;'; After='' },
    @{ Source=$shield; Before='health.PreventAllDamage = true;'; After='' },
    @{ Source=$unshield; Before='HealthHaver health = fullRunRescueShield;'; After='HealthHaver health = combatPlayer.healthHaver;' },
    @{ Source=$unshield; Before='health.PreventAllDamage = false;'; After='' },
    @{ Source=$unshield; Before='health.PreventAllDamage = false;'; After='fullRunRescueShield = null; Log("before-cleanup"); health.PreventAllDamage = false;' },
    @{ Source=$unshield; Before='fullRunRescueShield = null;'; After='' }
)
foreach ($mutation in $shieldMutations) {
    if (-not $mutation.Source.Contains($mutation.Before)) { throw "Shield mutation anchor missing: $($mutation.Before)" }
    $modified = $original.Replace($mutation.Source, $mutation.Source.Replace($mutation.Before, $mutation.After))
    $null = Test-Compiled ("mutation-" + (++$count)) $modified $true
}
$site = [regex]::Match($coop, '(?ms)^    private static bool FullRunArrivalShareSite\([^)]*\).*?^    \}').Value
foreach ($anchor in @('!data.CheckInBoundsAndValid(x, y)', 'data[x, y].type != CellType.FLOOR',
    'data[x, y].isOccupied', 'data.isTopWall(x, y)', 'data[x, y].parentRoom != room',
    'max.x <= min.x', 'max.y <= min.y', 'max.x - min.x > 8f', 'max.y - min.y > 8f',
    'float.IsNaN(max.x)', 'float.IsNaN(max.y)')) {
    if (-not $site.Contains($anchor)) { throw "Arrival site mutation anchor missing: $anchor" }
    $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($site,$site.Replace($anchor,'false'))) $true
}
foreach ($anchor in @('min.x - 1.5f', 'max.x + 1.5f', 'min.y - 1.5f', 'max.y + 1.5f')) {
    $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($site,$site.Replace($anchor,$anchor.Substring(0,5)))) $true
}
# These are input-path contracts only; they do not substitute for coroutine or native runtime execution.
if ([regex]::Matches($combat, 'yield return RunFullRunArrivalSharing\(\);').Count -ne 1 -or
    $combat -notmatch 'if \(FullRunMode && floor == 1 && roles.Length == 2\)\s+yield return RunFullRunArrivalSharing\(\);\s+if \(FullRunMode && FullRunRouteName == "Abbey" && floor == 1\)\s+yield return RunFullRunFireplace\(floor\);\s+List<RoomHandler> route = CombatRoute\(combatPlayer.CurrentRoom, boss\);' -or
    $fullrun -match 'RunFullRunPedestalSharing|fullRunSharedPedestals') {
    throw 'Arrival sharing must run once in normal floor-one flow, never after the boss'
}
$arrival = [regex]::Match($coop, '(?ms)^    private IEnumerator RunFullRunArrivalSharing\(\).*?^    \}').Value
if (-not $arrival -or $arrival -notmatch 'fullRunShares.Count == 0' -or
    $arrival -notmatch 'yield return FullRunLeaveArrivalElevator' -or
    $arrival -notmatch 'yield return RunFullRunPedestalSharing\(room, 1, sources\);' -or
    $arrival -notmatch 'finally \{ fullRunShareInput = false; StopFullRunCoopInput\(\); \}' -or
    $coop -match 'fullRunPedestalEvidence.Add\(reward\)' -or
    [regex]::Matches($coop, 'yield return RunFullRunPedestalSharing\(').Count -ne 1) {
    throw 'Generated arrival sources must use the sharing pipeline without becoming natural boss reward evidence'
}
if ($coop -notmatch 'try\s+\{\s+CheckFullRunCoopWorld\(data, room, world\);\s+BeginFullRunRescueShield\(slot, rescuer, id\);\s+while \(!row.committed\)' -or
    $coop -notmatch 'finally \{ EndFullRunRescueShield\(row.committed \? "committed" : "aborted"\); \}\s+StopFullRunCoopInput\(\);' -or
    $coop -notmatch 'private bool FinishFullRunCoop\(out bool complete\)\s+\{\s+EndFullRunRescueShield\("finish"\);' -or
    $coop -notmatch 'finally\s+\{\s+EndFullRunRescueShield\("room-finally"\);') {
    throw 'Temporary rescuer shield must be scoped to the hold phase with abort and outer cleanup'
}
if ([regex]::Matches($coop, 'BeginFullRunRescueShield\(slot, rescuer, id\);').Count -ne 1 -or
    [regex]::Matches($shield, 'health.PreventAllDamage = true;').Count -ne 1 -or
    [regex]::Matches($unshield, 'health.PreventAllDamage = false;').Count -ne 1 -or
    $coop.Replace($shield,'').Replace($unshield,'') -match '\.PreventAllDamage\s*=(?!=)') {
    throw 'Protection writes are restricted to the authorized temporary shield helpers'
}
if ($coop -notmatch 'yield return SettleFullRunShareSender\(room, data, world, reward.netId, sender, reward.position, row.id\);\s+yield return Barrier\(row.id \+ "-sender-settled"\);') {
    throw 'Both peers must finish the native-position observation before sharing input'
}
$preparation = [regex]::Match($coop, '(?ms)^    private void PrepareFullRunDowning\([^)]*\).*?^    \}').Value
if (-not $preparation -or [regex]::Matches($preparation, '\.ForceSetCurrentHealth\(1f\)').Count -ne 1) {
    throw 'Expected exactly one authorized one-health preparation'
}
$restoration = [regex]::Match($coop, '(?ms)^    private void RestoreFullRunRescuedHealth\([^)]*\).*?^    \}').Value
if (-not $restoration -or [regex]::Matches($restoration, '\.ForceSetCurrentHealth\(100f\)').Count -ne 1) {
    throw 'Expected exactly one authorized post-rescue 100-health restoration'
}
if ([regex]::Matches($coop, 'RestoreFullRunRescuedHealth\(slot, row\);').Count -ne 1 -or
    $coop -notmatch 'row.recovered = true;\s+RestoreFullRunRescuedHealth\(slot, row\);\s+yield return Barrier\(id \+ "-recovered"\);') {
    throw 'Restore health once after native recovery, before the recovered barrier and resumed combat'
}
foreach ($forbidden in @('\.ApplyDamage\(', '\.ForceSetCurrentHealth\(', '\.RestoreCoopPlayer\(', '\.CommitCoopRevival\(',
    '\.Kick\(', '\.Break\(', '\.RemoveGoop', '\.WarpToPoint\(')) {
    if (($coop.Replace($preparation,'').Replace($restoration,'') + $water) -match $forbidden) { throw "Fixture bypass: $forbidden" }
}
[pscustomobject]@{passed=$true; baseline=$baseline; mutations=$count; nativeUnityExecution=$false; sourceManifest=@($manifest)} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "EVIDENCE $run"
