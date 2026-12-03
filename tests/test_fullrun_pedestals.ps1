$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/fullrun-pedestals-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$manifest = foreach ($name in @('RealPlayFullRun.cs','RealPlayCombat.cs','FullRunPedestalTests.cs','test_fullrun_pedestals.ps1')) {
    $source = Join-Path $PSScriptRoot $name
    $snapshot = Join-Path $inputs $name
    Copy-Item -LiteralPath $source -Destination $snapshot
    [pscustomobject]@{ source=$source; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$body = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayFullRun.cs'))
$combat = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCombat.cs'))
$coop = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayFullRunCoop.cs'))
$parts = [Collections.Generic.List[string]]::new()
$parts.Add('using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using EtgMultiplayer; public partial class RealPlayProbe {')
foreach ($name in @('ReadFullRunPedestal','WriteFullRunPedestals','FinishFullRunPedestals','FullRunPedestalEntry',
    'FullRunPedestalDisplay','FullRunPedestalRetired','FullRunPedestalReceipt','FullRunInventoryInstances',
    'FullRunPedestalManifest','FullRunPedestalInventoryDelta','FullRunStages','FullRunEvidenceCell',
    'FullRunInteractionIdentity','ObserveFullRunPedestalCandidates','FullRunPedestalStandpoints','FullRunNearestInteraction',
    'SettleFullRunPedestal','ClearFullRunPedestalObservation','FullRunPedestalEquipmentPostfix',
    'FullRunPedestalHostPostfix','FullRunPedestalClientPostfix','FullRunPedestalOutcome')) {
    $matches = [regex]::Matches($body, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $parts.Add($matches[0].Value)
}
foreach ($name in @('FullRunPedestalEvidence','FullRunStage')) {
    $matches = [regex]::Matches($body, '(?ms)^    private sealed class ' + $name + '\b.*?^    \}')
    if ($matches.Count -ne 1) { throw "Record extraction mismatch: $name" }
    $parts.Add($matches[0].Value)
}
foreach ($name in @('fullRunPedestalEvidence','FullRunRouteName','fullRunObservedReceipts',
    'fullRunObservedOutcomes','fullRunObservePedestalClaims')) {
    $matches = [regex]::Matches($body, '(?m)^    private [^\r\n]*\b' + $name + '[^\r\n]*$')
    if ($matches.Count -ne 1) { throw "Field extraction mismatch: $name" }
    $parts.Add($matches[0].Value)
}
$install = [regex]::Match($combat, '(?ms)^    private void InstallCombatProbe\(\).*?^    \}').Value
$hooks = [regex]::Match($install, '(?ms)^        if \(FullRunMode\)\s+\{.*?^        \}').Value
foreach ($hook in @(@{ Target='TryAcquireSharedEquipment'; Postfix='FullRunPedestalEquipmentPostfix' },
    @{ Target='CommitHostPickup'; Postfix='FullRunPedestalHostPostfix' },
    @{ Target='FinishClientPickupOutcome'; Postfix='FullRunPedestalClientPostfix' })) {
    $target = '"' + $hook.Target + '"'
    $binding = '\.Patch\(AccessTools\.Method\(typeof\(EtgMultiplayer\.EtgMultiplayerPlugin\), ' + $target +
        '\),\s+postfix: new HarmonyMethod\(typeof\(RealPlayProbe\), "' + $hook.Postfix + '"\)\);'
    if ([regex]::Matches($combat, $target).Count -ne 1 -or $hooks -cnotmatch $binding) {
        throw "Expected one FullRun-only combat Postfix: $($hook.Target)"
    }
}
$route = [regex]::Match($body, '(?ms)^    private IEnumerator RunFullRunPedestals\([^)]*\).*?^    \}').Value
$route += [regex]::Match($body, '(?ms)^    private IEnumerator AcquireFullRunPedestal\([^)]*\).*?^    \}').Value
if ($route -notmatch 'fullRunObservePedestalClaims = true;\s+try\s+\{\s+foreach .*\s+yield return AcquireFullRunPedestal\([^)]*\);\s+\}\s+finally \{ ClearFullRunPedestalObservation\(\); \}' -or
    $coop -notmatch 'fullRunObservePedestalClaims = true;\s+try\s+\{\s+yield return Barrier\(row.id \+ "-public"\);' -or
    $coop -notmatch 'FullRunPedestalOutcome\(reward.netId\);' -or
    $coop -notmatch 'finally \{ ClearFullRunPedestalObservation\(\); \}' -or
    $combat -notmatch 'private string RecordCombatEvidence\(string result\)\s+\{\s+if \(!NativeCombatMode\) return result;\s+if \(FullRunMode\) ClearFullRunPedestalObservation\(\);') {
    throw 'Pedestal observation must be scoped to the native claim and both sides of the sharing check'
}
foreach ($required in @('FullRunPedestalManifest(room, world)', 'File.ReadAllLines(manifest)',
    'manifestIds.Add(row.netId)', 'Check(mine.Count > 0', 'FullRunPedestalDisplay(view, row.item, room)',
    '!FullRunNearestInteraction(room, view, combatPlayer, p)',
    'FullRunPedestalStandpoints(min, max)',
    'float walkDeadline = Time.realtimeSinceStartup + 45f;',
    'yield return ReselectFullRunInteractionGoal(room, data, view, candidates, walkDeadline, false);',
    '"pedestal net=" + row.netId, candidates, walkDeadline, false);',
    'yield return SettleFullRunPedestal(room, data, world, row, view, candidates, walkDeadline);',
    'ObserveFullRunPedestalCandidates(room, view, row.netId,',
    'Check(candidates.Count > 0, "FULLRUN native pedestal interaction candidates net="',
    'yield return PressFullRunInteract(data, room, view);', 'FullRunPedestalReceipt(row, out receipt)',
    'FullRunPedestalRetired(view, room)', 'after.SetEquals(FullRunInventoryInstances())',
    'CheckFullRunPedestalWorld(data, room, world)', 'FullRunPedestalInventoryDelta(before, after,',
    'ReferenceEquals(current, receipt)', 'CaptureProbeScreenshot(', 'yield return Barrier("pedestal-complete-f"')) {
    if (-not $route.Contains($required)) { throw "Native pedestal route contract missing: $required" }
}
if ($route -match '\.Interact\(|\.DoPickup\(|\.Pickup\(|\.WarpToPoint\(|\.GivePrefabToPlayer\(|Call\(|ReleaseCombatInput\(') {
    throw 'Pedestal route must use bound native input, not direct grants or disabling the combat observer'
}
$acquire = [regex]::Match($body, '(?ms)^    private IEnumerator AcquireFullRunPedestal\([^)]*\).*?^    \}').Value
if ($acquire.IndexOf('yield return SettleFullRunPedestal(') -gt $acquire.IndexOf('yield return PressFullRunInteract(')) {
    throw 'Pedestal input must follow continuous settling'
}
foreach ($required in @('yield return RunFullRunPedestals(boss, floor);', 'FinishFullRunPedestals(out pedestalComplete)',
    '&& pedestalPassed', 'pedestalCoverageComplete')) {
    if (-not $combat.Contains($required)) { throw "Combat pedestal lifecycle missing: $required" }
}
$parts.Add('}')
$original = $parts -join "`r`n"
$source = Join-Path $run 'Methods.cs'
[IO.File]::WriteAllText($source, $original)
@($manifest) + @([pscustomobject]@{ source='extraction'; snapshot=$source; sha256=(Get-FileHash -LiteralPath $source).Hash }) |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
function Test-Case([string]$name, [string]$code, [string]$failure) {
    $caseSource = Join-Path $run ($name + '.cs')
    $exe = Join-Path $run ($name + '.exe')
    [IO.File]::WriteAllText($caseSource, $code)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" `
        $caseSource (Join-Path $inputs 'FullRunPedestalTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run ($name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $name $run" }
    $result = @(& $exe $run)
    $exit = $LASTEXITCODE
    $result | Set-Content -LiteralPath (Join-Path $run ($name + '.log'))
    if ($failure) {
        if ($exit -eq 0 -or $result -notcontains $failure) { throw "Mutation failed at wrong check: $name $run" }
    } elseif ($exit -ne 0) { throw "Pedestal regression failed: $run" }
    $result
}
$baseline = @(Test-Case 'baseline' $original '')
$baseline
$mutations = @(
    @{ Name='wrong-world'; Before='fields[6] != world.ToString(CultureInfo.InvariantCulture)'; After='false'; Failure='manifest world enforced' },
    @{ Name='pending'; Before='row.status == "PENDING"'; After='false'; Failure='interrupted pedestal cannot pass' },
    @{ Name='duplicate'; Before='!ids.Add(row.world + ":" + row.netId)'; After='false'; Failure='duplicate net cannot cover reward' },
    @{ Name='cross-world-id'; Before='row.world + ":" + row.netId'; After='row.netId.ToString()'; Failure='network ids may repeat in a different world' },
    @{ Name='owner'; Before='Member<Guid>(entry, "owner") != (row.shared ? Guid.Empty : row.owner)'; After='false'; Failure='wrong owner rejected' },
    @{ Name='shared-owner'; Before='row.shared ? Guid.Empty : row.owner'; After='row.owner'; Failure='shared definition must be public' },
    @{ Name='variant'; Before='Member<byte>(entry, "pedestalVariant") != row.variant'; After='false'; Failure='wrong authored variant rejected' },
    @{ Name='display'; Before='&& display.renderer.enabled &&'; After='&&'; Failure='hidden item display cannot pass' },
    @{ Name='sprite'; Before='display.spriteId == view.contents.sprite.spriteId'; After='true'; Failure='wrong displayed sprite cannot pass' },
    @{ Name='retired'; Before='!room.IsRegistered(view)'; After='true'; Failure='retired interaction must deregister' },
    @{ Name='winner'; Before='Member<Guid>(outcome, "winner") != row.owner'; After='false'; Failure='removal 255 is not a grant' },
    @{ Name='receipt'; Before='!Member<bool>(receipt, "completed")'; After='false'; Failure='incomplete native grant rejected' },
    @{ Name='receipt-world'; Before='Member<int>(receipt, "floor") != row.world'; After='false'; Failure='wrong receipt world rejected' },
    @{ Name='inventory'; Before='combatPlayer.passiveItems.Contains(passive)'; After='true'; Failure='same item type is not exact inventory ownership' },
    @{ Name='duplicate-grant'; Before='added.Count == 1'; After='added.Count >= 1'; Failure='duplicate initial grant rejected' },
    @{ Name='consumed-adds'; Before=': added.Count == 0;'; After=': true;'; Failure='consumption cannot add inventory' },
    @{ Name='diagnostic-cap'; Before='++nearby <= 16'; After='++nearby <= 32'; Failure='competitor diagnostics bounded per point' },
    @{ Name='diagnostic-duplicates'; Before='!seen.Add(other)'; After='false'; Failure='competitor diagnostics deduplicate room and unassigned' },
    @{ Name='legacy-standpoints'; Before='foreach (float gap in new float[] { .35f, .5f, .65f, .8f })'; After='foreach (float gap in new float[0])'; Failure='alternatives escape competing loot at legacy points' },
    @{ Name='standpoint-top'; Before='new Vector2(x, max.y + gap)'; After='new Vector2(x, min.y - gap)'; Failure='standpoints include top approach' },
    @{ Name='standpoint-gap'; Before='new float[] { .35f, .5f, .65f, .8f }'; After='new float[] { 1.1f, 1.2f, 1.3f, 1.4f }'; Failure='standpoints stay within native reach' },
    @{ Name='standpoint-size'; Before='max.x - min.x > 8f'; After='false'; Failure='oversized pedestal bounds rejected' },
    @{ Name='standpoint-duplicates'; Before='if (seen.Add(point))'; After='if (true)'; Failure='standpoints are unique and bounded' },
    @{ Name='native-nearest'; Before='room.GetNearestInteractable(point, 1f, player) == target'; After='true'; Failure='native competing loot is not bypassed' },
    @{ Name='settle-window'; Before='Time.realtimeSinceStartup - stableSince >= .5f'; After='Time.realtimeSinceStartup - stableSince >= .1f'; Failure='settle waits continuous half second' },
    @{ Name='settle-drift'; Before='Vector2.Distance(position, anchor) > .05f'; After='false'; Failure='drift resets continuous settle window' },
    @{ Name='settle-ready'; Before='if (!FullRunInteractionReady(combatPlayer, data, room, view))'; After='if (false)'; Failure='lost selection reroutes within original deadline' },
    @{ Name='settle-reset'; Before="                    stableSince = -1f;"; After="                    stableSince = stableSince;"; Failure='lost selection resets continuous settle window' },
    @{ Name='settle-deadline'; Before='while (Time.realtimeSinceStartup < deadline)'; After='while (Time.realtimeSinceStartup < deadline + 1f)'; Failure='unready retry retains deadline' },
    @{ Name='settle-world'; Before='CheckFullRunPedestalWorld(data, room, world);'; After=''; Failure='settle checks world and stops input including completion' },
    @{ Name='settle-view'; Before='Member<RewardPedestal>(entry, "pedestal") == view'; After='true'; Failure='replacement view cannot settle' },
    @{ Name='settle-display'; Before='&& FullRunPedestalDisplay(view, row.item, room),'; After=','; Failure='lost display cannot settle' },
    @{ Name='settle-finite'; Before='!float.IsNaN(position.x) && !float.IsNaN(position.y)'; After='true'; Failure='nonfinite position cannot settle' },
    @{ Name='settle-cleanup'; Before='finally { StopFullRunCoopInput(); }'; After='finally { }'; Failure='settle checks world and stops input including completion' },
    @{ Name='settle-frame'; Before=([regex]::Match($original, '(?m)^                    yield return null;\r?\n                    continue;').Value); After="                    continue;"; Failure='same-frame settle retry loop' }
)
foreach ($mutation in $mutations) {
    if ([string]::IsNullOrEmpty($mutation.Before) -or -not $original.Contains($mutation.Before)) { throw "Missing mutation anchor: $($mutation.Name)" }
    $null = Test-Case $mutation.Name $original.Replace($mutation.Before, $mutation.After) ('FAIL: ' + $mutation.Failure)
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
[pscustomobject]@{ passed=$true; baseline=$baseline; mutations=$mutations.Count; nativeUnityExecution=$false } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "EVIDENCE $run"
exit 0
