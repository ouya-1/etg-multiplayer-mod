#requires -Version 7.0
<#
.SYNOPSIS
    lane #233-b1 / ticket #233: Mask Gun talking-gun static contract checks (tests-only, offline).

.DESCRIPTION
    Pure text/JSON/SHA checks against the current repository.  It does not compile product code,
    start Unity, launch the game, use the network or write any repository file.
    Checks C1-C8 cover the ticket scope: cases.json shape, ActionTalking input path, the three
    read-only Harmony postfixes, the receiver absence rows, the static zero-consumer gap, the
    native IGunInheritable four-integer chain and the decompiled anchors.  Negatives N1-N8 mutate
    in-memory copies only and must fail the expected check id.

    Condition notes (sisyphus 2026-10-23):
    - R2: TextBoxManager.ShowTextBox is a global patch.  The receiver probe records parent name and
      text, so NPC/door text is identifiable; this contract never treats it as gun dialog.
    - R3: ClearTextBox postfix observes post-state only (hasTextBoxAfter=false); the removed map
      entry is not asserted.
    - R8: descriptor is MsgWeaponDescriptor=0x18 / size 58.  The ticket-side "0x14" is stale.
    - R9: the Timing axis installs no functional hooks; no talking rows there means
      UNCOVERED(timing-no-hooks), not a failure and not a zero sample.

    EXIT CODES
      0 = all C1-C8 pass and all N1-N8 are rejected with decompiled/ available.
      1 = at least one C1-C8 check failed or one N1-N8 mutation was not rejected.
      2 = the same as 0, but one or more checks were SKIP (decompiled/ absent), so coverage is partial.

    OUTPUT
      One CHECK <id> PASS|FAIL|SKIP line per check and a final
      TALKING-CONTRACT PASS <passed>/<total> [SKIP ...] line.  -ReceiptDirectory writes results.json.

.EXAMPLE
    pwsh -NoProfile -File tests/test_talking_gun_presentation.ps1
    pwsh -NoProfile -File tests/test_talking_gun_presentation.ps1 -ReceiptDirectory build/lane-233-b1/offline-g4
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$DecompiledRoot = "",
    [string]$ReceiptDirectory = ""
)
$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required" }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$checksTotal = 0
$checksPassed = 0
$skips = [Collections.Generic.List[string]]::new()
$failures = [Collections.Generic.List[string]]::new()
$checkResults = [Collections.Generic.List[object]]::new()

function Read-Text([string]$rel) { return Get-Content -LiteralPath (Join-Path $RepoRoot $rel) -Raw }
function Get-SrcTexts {
    $map = @{}
    foreach ($f in Get-ChildItem -LiteralPath (Join-Path $RepoRoot "src") -Filter "*.cs" -File -Recurse | Sort-Object FullName) {
        $rel = $f.FullName.Substring((Join-Path $RepoRoot "src").Length + 1).Replace("\", "/")
        $map[$rel] = Get-Content -LiteralPath $f.FullName -Raw
    }
    return $map
}
function Get-MethodBody([string]$text, [string]$signature) {
    $i = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($i -lt 0) { return "" }
    $open = $text.IndexOf("{", $i)
    if ($open -lt 0) { return "" }
    $depth = 0
    for ($j = $open; $j -lt $text.Length; $j++) {
        $ch = $text[$j]
        if ($ch -eq "{") { $depth++ }
        elseif ($ch -eq "}") { $depth--; if ($depth -eq 0) { return $text.Substring($open, $j - $open + 1) } }
    }
    return ""
}
function Add-Error($errors, [string]$id, [string]$detail) { if ($null -ne $errors) { $errors.Add(($id + " :: " + $detail)) } }

function Test-C1($v, $errors) {
    $cases = $v.cases
    if ($null -eq $cases) { Add-Error $errors "C1" "cases.json parse failed"; return }
    if ($cases.schema -ne 1) { Add-Error $errors "C1" "schema != 1" }
    $matches = @($cases.cases | Where-Object { $_.id -ceq "gun-sync/mask-dialog" })
    if ($matches.Count -ne 1) { Add-Error $errors "C1" ("mask-dialog count=" + $matches.Count); return }
    $c = $matches[0]
    if ($c.issue -ne 233) { Add-Error $errors "C1" "issue != 233" }
    if (@($c.gunIds).Count -ne 1 -or @($c.gunIds)[0] -ne 338) { Add-Error $errors "C1" "gunIds != [338]" }
    $expectedVariants = @("default","friendship-0","friendship-1","friendship-2","drop")
    if ((@($c.variants) -join ",") -cne ($expectedVariants -join ",")) { Add-Error $errors "C1" ("variants=" + (@($c.variants) -join ",")) }
    if (@($c.variantBindings).Count -ne 5) { Add-Error $errors "C1" ("variantBindings=" + @($c.variantBindings).Count) }
    foreach ($rank in 0,1,2) {
        $b = @($c.variantBindings | Where-Object { $_.variant -ceq ("friendship-" + $rank) -and $_.gunId -eq 338 -and $_.friendshipRank -eq $rank })
        if ($b.Count -ne 1) { Add-Error $errors "C1" ("binding friendship-" + $rank + " count=" + $b.Count) }
    }
    if ((@($c.ownerRoles) -join ",") -cne "A,B") { Add-Error $errors "C1" ("ownerRoles=" + (@($c.ownerRoles) -join ",")) }
    if ($c.nativeExecuted -ne $false) { Add-Error $errors "C1" "nativeExecuted != false" }
    if ($c.implementation -cne "tests/GunSyncFixtureActions.cs:RunActions") { Add-Error $errors "C1" ("implementation=" + $c.implementation) }
    if (@($c.guns).Count -ne 1 -or $c.guns[0].name -cne "Mask_Gun") { Add-Error $errors "C1" "guns[0] != Mask_Gun" }
}
function Test-C2($v, $errors) {
    $t = $v.actionsText
    $body = Get-MethodBody $t "private IEnumerator ActionTalking()"
    if (-not $body) { Add-Error $errors "C2" "ActionTalking body missing"; return }
    $need = @(
        'case "gun-sync/mask-dialog": yield return ActionTalking();',
        "GetComponent<TalkingGunModifier>()",
        "controller.talkPoint != null",
        "controller.roomsToRankUp > 0",
        "!player.IsInCombat",
        'SetActionField(controller, "ChanceToGainFriendship", 1f)',
        'SetActionField(controller, "m_enmityCounter", 0)',
        'SetActionField(controller, "m_begrudgingCounter", 0)',
        'SetActionField(controller, "m_friendCounter", 0)',
        'SetActionField(controller, "m_friendship", rank * controller.roomsToRankUp)',
        "player.OnRoomCleared()",
        "SwitchAwayAndBack()",
        "DropActionGun(gun)"
    )
    foreach ($n in $need) { if ($t.IndexOf($n, [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C2" ("missing: " + $n) } }
}
function Test-C3($v, $errors) {
    $t = $v.observersText
    foreach ($n in @('request.caseId == "gun-sync/mask-dialog" && functional', "ObserveTalkingTalk", "ObserveTalkingShow", "ObserveTalkingClear",
        'AccessTools.Method(typeof(TalkingGunModifier), "DoAmbientTalk"', 'AccessTools.Method(typeof(TextBoxManager), "ShowTextBox")',
        'AccessTools.Method(typeof(TextBoxManager), "ClearTextBox"', "typeof(Transform), typeof(Vector3), typeof(string), typeof(float), typeof(int)",
        "postfixes=3; observation only")) {
        if ($t.IndexOf($n, [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C3" ("missing: " + $n) }
    }
    $patchCount = ([regex]::Matches($t, 'postfix:\s*new HarmonyMethod\(typeof\(GunSyncFixture\), "ObserveTalking(?:Talk|Show|Clear)"\)')).Count
    if ($patchCount -ne 3) { Add-Error $errors "C3" ("talking patches=" + $patchCount) }
}
function Test-C4($v, $errors) {
    $t = $v.observersText
    $forbidden = @("TextBoxManager.ShowTextBox(", "TextBoxManager.ClearTextBox(", "Object.Destroy", ".Destroy(", "Instantiate(", "new GameObject")
    foreach ($sig in @("public static void ObserveTalkingTalk(", "public static void ObserveTalkingShow(", "public static void ObserveTalkingClear(")) {
        $body = Get-MethodBody $t $sig
        if (-not $body) { Add-Error $errors "C4" ("body missing: " + $sig); continue }
        foreach ($f in $forbidden) { if ($body.IndexOf($f, [StringComparison]::Ordinal) -ge 0) { Add-Error $errors "C4" ($sig + " contains " + $f) } }
    }
}
function Test-C5($v, $errors) {
    $t = $v.observersText
    foreach ($n in @("p.talkingReceiverShowTextCalls++;", "talking-receiver-probe", "talking-receiver-state", "talking-receiver-absent",
        "native-talking-count", "receiverStates=", "receiverShowTextCalls=", "gunId != 338", "0 consumer observed, fact row not pass",
        'Uncovered("talking-observations: 0 rows')) {
        if ($t.IndexOf($n, [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C5" ("missing: " + $n) }
    }
}
function Test-C6($v, $errors) {
    $forbidden = @("TalkingGunModifier", "DoAmbientTalk", "#MASKGUN_ROOMCLEAR", "ShowTextBox")
    foreach ($kv in $v.srcTexts.GetEnumerator()) {
        foreach ($f in $forbidden) { if ($kv.Value.IndexOf($f, [StringComparison]::Ordinal) -ge 0) { Add-Error $errors "C6" ($kv.Key + " contains " + $f) } }
    }
    $tbFiles = @($v.srcTexts.Keys | Where-Object { $v.srcTexts[$_].IndexOf("TextBoxManager", [StringComparison]::Ordinal) -ge 0 } | Sort-Object)
    $allowedTb = @("EtgMultiplayerCrestConversation.cs", "EtgMultiplayerNpcConversationLocks.cs")
    if (($tbFiles -join ",") -cne ($allowedTb -join ",")) { Add-Error $errors "C6" ("TextBoxManager files=" + ($tbFiles -join ",")) }
    $tbCount = 0
    foreach ($k in $tbFiles) { $tbCount += ([regex]::Matches($v.srcTexts[$k], "TextBoxManager")).Count }
    if ($tbCount -ne 5) { Add-Error $errors "C6" ("TextBoxManager occurrences=" + $tbCount) }
    $visual = Get-MethodBody ($v.srcTexts["EtgMultiplayerWeapons.cs"]) "private struct RemoteGunVisual"
    if (-not $visual) { Add-Error $errors "C6" "RemoteGunVisual missing" }
    elseif ($visual -match "(?i)talk|textbox|friendship") { Add-Error $errors "C6" "RemoteGunVisual has talk/text field" }
    $create = Get-MethodBody ($v.srcTexts["EtgMultiplayerWeapons.cs"]) "private RemoteGunVisual CreateRemoteGunVisual("
    if ($create -notmatch "AddComponent<tk2dSprite>") { Add-Error $errors "C6" "CreateRemoteGunVisual lacks tk2dSprite" }
    if ($create -match "(?i)talkpoint|textbox|friendship") { Add-Error $errors "C6" "CreateRemoteGunVisual has talk/text" }
}
function Test-C7($v, $errors) {
    $ps = $v.srcTexts["EtgMultiplayerPickupState.cs"]
    $rs = $v.srcTexts["EtgMultiplayerRecoveryState.cs"]
    if ($ps.IndexOf("pickup.MidGameSerialize(state.extra)", [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C7" "PickupState MidGameSerialize missing" }
    if ($ps.IndexOf("pickup.MidGameDeserialize(new List<object>(state.extra))", [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C7" "PickupState MidGameDeserialize missing" }
    if ($rs.IndexOf("gun.MidGameDeserialize(new List<object>(item.state.extra))", [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C7" "RecoveryState gun.MidGameDeserialize missing" }
    if ($v.decompiled) {
        $tg = $v.decompiled["TalkingGunModifier.cs"]
        $gun = $v.decompiled["Gun.cs"]
        if (-not $tg -or -not $gun) { $skips.Add("C7(DECOMPILED_PARTIAL)"); return }
        foreach ($n in @("private int m_friendship", "private int m_enmityCounter", "private int m_begrudgingCounter", "private int m_friendCounter", "public void InheritData", "public void MidGameSerialize", "public void MidGameDeserialize")) {
            if ($tg.IndexOf($n, [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C7" ("TalkingGunModifier missing: " + $n) }
        }
        $ser = Get-MethodBody $tg "public void MidGameSerialize("
        if (([regex]::Matches($ser, "data\.Add\(")).Count -ne 4) { Add-Error $errors "C7" "MidGameSerialize Add != 4" }
        $des = Get-MethodBody $tg "public void MidGameDeserialize("
        if ($des -notmatch "dataIndex \+= 4") { Add-Error $errors "C7" "MidGameDeserialize no dataIndex+=4" }
        if ($gun.IndexOf("IGunInheritable[] interfaces", [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C7" "Gun.cs IGunInheritable loop missing" }
        if ($gun.IndexOf("UsesRechargeLikeActiveItem", [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C7" "Gun.cs UsesRechargeLikeActiveItem missing" }
    } else { $skips.Add("C7(DECOMPILED_ABSENT)") }
}
function Test-C8($v, $errors) {
    if (-not $v.decompiled) { $skips.Add("C8(DECOMPILED_ABSENT)"); return }
    $tg = $v.decompiled["TalkingGunModifier.cs"]
    $path = Join-Path $v.decompiledRoot "TalkingGunModifier.cs"
    if (-not $tg -or -not (Test-Path -LiteralPath $path)) { $skips.Add("C8(DECOMPILED_PARTIAL)"); return }
    $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
    if ($sha -cne "EAD87B84669FFFE3EA24613A50227A8D53F448C7F12BE252EEA5E77DC83FF03F") { Add-Error $errors "C8" ("SHA256=" + $sha) }
    foreach ($n in @("0.875f", "1.3125f", "0.25f", "roomsToRankUp", "ChanceToGainFriendship")) { if ($tg.IndexOf($n, [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C8" ("missing: " + $n) } }
    if ($tg.IndexOf("ClearTextBoxForReal", [StringComparison]::Ordinal) -lt 0 -or $tg.IndexOf("TextBoxManager.ClearTextBox", [StringComparison]::Ordinal) -lt 0 -or $tg.IndexOf("OnDisable", [StringComparison]::Ordinal) -lt 0) { Add-Error $errors "C8" "OnDisable->ClearTextBox chain missing" }
}

function Invoke-ContractChecks($v) {
    $errors = [Collections.Generic.List[string]]::new()
    Test-C1 $v $errors; Test-C2 $v $errors; Test-C3 $v $errors; Test-C4 $v $errors
    Test-C5 $v $errors; Test-C6 $v $errors; Test-C7 $v $errors; Test-C8 $v $errors
    return $errors
}
function New-View($dec, $decRoot) {
    return [pscustomobject]@{
        cases = (Get-Content -LiteralPath (Join-Path $RepoRoot "tests/gun-sync/cases.json") -Raw | ConvertFrom-Json -Depth 60)
        actionsText = Read-Text "tests/GunSyncFixtureActions.cs"
        observersText = Read-Text "tests/GunSyncFixtureObservers.cs"
        srcTexts = (Get-SrcTexts)
        decompiled = $dec
        decompiledRoot = $decRoot
    }
}

if (-not $DecompiledRoot) {
    foreach ($c in @((Join-Path $RepoRoot "decompiled"), (Join-Path $RepoRoot "..\multiplayer_mod\decompiled"))) {
        if (Test-Path -LiteralPath $c) { $DecompiledRoot = (Resolve-Path -LiteralPath $c).Path; break }
    }
} elseif (-not (Test-Path -LiteralPath $DecompiledRoot)) {
    Write-Output ("WARN decompiled root absent: " + $DecompiledRoot)
    $DecompiledRoot = ""
} else { $DecompiledRoot = (Resolve-Path -LiteralPath $DecompiledRoot).Path }
$dec = $null
if ($DecompiledRoot) {
    $dec = @{}
    foreach ($n in @("TalkingGunModifier.cs","TextBoxManager.cs","Gun.cs")) {
        $p = Join-Path $DecompiledRoot $n
        if (Test-Path -LiteralPath $p) { $dec[$n] = Get-Content -LiteralPath $p -Raw }
    }
}
$v = New-View $dec $DecompiledRoot
$errors = Invoke-ContractChecks $v
foreach ($id in @("C1","C2","C3","C4","C5","C6","C7","C8")) {
    $checksTotal++
    $e = @($errors | Where-Object { $_.StartsWith($id + " ") })
    $skip = $skips.Contains($id + "(DECOMPILED_ABSENT)") -or $skips.Contains($id + "(DECOMPILED_PARTIAL)")
    if ($e.Count -eq 0 -and -not $skip) { $checksPassed++; Write-Output ("CHECK " + $id + " PASS"); $checkResults.Add([pscustomobject]@{id=$id;pass=$true;skipped=$false;errors=@()}) }
    elseif ($e.Count -eq 0 -and $skip) { Write-Output ("CHECK " + $id + " SKIP"); $checkResults.Add([pscustomobject]@{id=$id;pass=$true;skipped=$true;errors=@()}) }
    else { $failures.Add($id + " :: " + ($e -join "; ")); Write-Output ("CHECK " + $id + " FAIL"); $checkResults.Add([pscustomobject]@{id=$id;pass=$false;skipped=$false;errors=@($e)}) }
}
function Clone-View($v) {
    $srcCopy = @{}; foreach ($k in $v.srcTexts.Keys) { $srcCopy[$k] = $v.srcTexts[$k] }
    $decCopy = $null; if ($v.decompiled) { $decCopy = @{}; foreach ($k in $v.decompiled.Keys) { $decCopy[$k] = $v.decompiled[$k] } }
    return [pscustomobject]@{ cases = ($v.cases | ConvertTo-Json -Depth 60 | ConvertFrom-Json -Depth 60); actionsText = $v.actionsText; observersText = $v.observersText; srcTexts = $srcCopy; decompiled = $decCopy; decompiledRoot = $v.decompiledRoot }
}
function Test-Negative([string]$id, [string]$expected, [scriptblock]$mutate) {
    $copy = Clone-View $v
    & $mutate $copy
    $skipCountBefore = $skips.Count
    $e = Invoke-ContractChecks $copy
    while ($skips.Count -gt $skipCountBefore) { $skips.RemoveAt($skips.Count - 1) }
    $hit = @($e | Where-Object { $_.StartsWith($expected + " ") }).Count -gt 0
    return [pscustomobject]@{ id = $id; expected = $expected; rejected = $hit }
}
$negatives = [Collections.Generic.List[object]]::new()
$negatives.Add((Test-Negative "N1" "C1" { param($c) $c.cases.cases = @($c.cases.cases | ForEach-Object { if ($_.id -ceq "gun-sync/mask-dialog") { $_.variants = @($_.variants | Where-Object { $_ -cne "friendship-1" }) }; $_ }) }.GetNewClosure()))
$negatives.Add((Test-Negative "N2" "C1" { param($c) $c.cases.cases = @($c.cases.cases | ForEach-Object { if ($_.id -ceq "gun-sync/mask-dialog") { $_.gunIds = @(339) }; $_ }) }.GetNewClosure()))
$negatives.Add((Test-Negative "N3" "C3" { param($c) $c.observersText = $c.observersText.Replace('postfix: new HarmonyMethod(typeof(GunSyncFixture), "ObserveTalkingShow"));', "") }.GetNewClosure()))
$negatives.Add((Test-Negative "N4" "C2" { param($c) $c.actionsText = $c.actionsText.Replace('SetActionField(controller, "ChanceToGainFriendship", 1f)', 'SetActionField(controller, "ChanceToGainFriendship", 0f)') }.GetNewClosure()))
$negatives.Add((Test-Negative "N5" "C5" { param($c) $c.observersText = $c.observersText.Replace("p.talkingReceiverShowTextCalls++;", "") }.GetNewClosure()))
$negatives.Add((Test-Negative "N6" "C6" { param($c) $k = @($c.srcTexts.Keys)[0]; $c.srcTexts[$k] = $c.srcTexts[$k] + "`n// TalkingGunModifier`n" }.GetNewClosure()))
if ($dec -and $dec["TalkingGunModifier.cs"]) {
    $negatives.Add((Test-Negative "N7" "C7" { param($c) $c.decompiled["TalkingGunModifier.cs"] = $c.decompiled["TalkingGunModifier.cs"].Replace("data.Add(m_friendship);", "") }.GetNewClosure()))
    $negatives.Add((Test-Negative "N8" "C8" { param($c) $c.decompiled["TalkingGunModifier.cs"] = $c.decompiled["TalkingGunModifier.cs"].Replace("0.875f", "0.8750f") }.GetNewClosure()))
} else { $skips.Add("N7(DECOMPILED_ABSENT)"); $skips.Add("N8(DECOMPILED_ABSENT)") }
foreach ($n in $negatives) {
    $checksTotal++
    if ($n.rejected) { $checksPassed++; Write-Output ("CHECK " + $n.id + " PASS (rejected by " + $n.expected + ")") } else { $failures.Add($n.id + " :: expected " + $n.expected + " to fail"); Write-Output ("CHECK " + $n.id + " FAIL") }
}
$status = "TALKING-CONTRACT PASS " + $checksPassed + "/" + $checksTotal
if ($skips.Count -gt 0) { $status += " SKIP " + (($skips | Select-Object -Unique) -join ",") }
Write-Output $status
foreach ($f in $failures) { Write-Output ("FAIL " + $f) }
if ($ReceiptDirectory) {
    New-Item -ItemType Directory -Path $ReceiptDirectory -Force | Out-Null
    $receipt = [ordered]@{ status = $status; passed = $checksPassed; total = $checksTotal; skips = @($skips | Select-Object -Unique); failures = @($failures); checks = @($checkResults);
        repoRoot = $RepoRoot; decompiledRoot = $DecompiledRoot; decompiledPresent = [bool]$dec;
        nativeUnityExecution = $false; productAcceptance = $false; generatedAt = (Get-Date).ToString("o");
        exitSemantics = "0=full pass; 1=contract/negative failure; 2=pass with SKIP (partial coverage)";
        notes = @("R2: TextBoxManager.ShowTextBox is global; receiver probe records parent name/text so NPC/door rows are identifiable, never treated as gun dialog.",
                  "R3: ClearTextBox is asserted post-state only (hasTextBoxAfter=false); the removed map entry is not asserted.",
                  "R8: descriptor is MsgWeaponDescriptor=0x18/size58; ticket 0x14 is stale.",
                  "R9: Timing axis has no functional hooks; no talking rows there = UNCOVERED(timing-no-hooks), not failure.") }
    $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $ReceiptDirectory "results.json") -Encoding utf8NoBOM
}
if ($failures.Count -gt 0) { exit 1 }
if ($skips.Count -gt 0) { exit 2 }
exit 0
