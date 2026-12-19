param([Parameter(Mandatory)][string]$ProbeRun, [switch]$Mutations, [string]$BeforeProbeRun)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project=(Join-Path $PSScriptRoot '../../..')
$game=Split-Path -Parent $project
$ProbeRun=(Resolve-Path -LiteralPath $ProbeRun).Path
$receipt=Get-Content -LiteralPath (Join-Path $ProbeRun 'result.json') -Raw | ConvertFrom-Json
$probe=Join-Path $ProbeRun 'RealPlayProbe.dll'
if ((Get-FileHash -LiteralPath $probe).Hash -cne $receipt.fixtureHash) { throw 'Probe receipt hash mismatch' }
$product=Join-Path $project 'build/EtgMultiplayerMod.dll'
if ((Get-FileHash -LiteralPath $product).Hash -cne $receipt.productHash) { throw 'Product receipt hash mismatch' }
$out=Join-Path $project ('build/bossrush-probe-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs=Join-Path $out 'inputs'
$null=New-Item -ItemType Directory -Path $inputs
$manifest=@()
foreach ($name in @('RealPlayBossRush.cs','RealPlayProbe.cs','RealPlayCombat.cs','RealPlayFullRun.cs')) {
    $current=Join-Path $PSScriptRoot $name
    $frozen=Join-Path $ProbeRun "inputs/$name"
    if ((Get-FileHash -LiteralPath $current).Hash -cne (Get-FileHash -LiteralPath $frozen).Hash) { throw "Stale probe source: $name" }
    Copy-Item -LiteralPath $frozen -Destination $inputs
    $manifest += [ordered]@{source=$current;sha256=(Get-FileHash -LiteralPath $frozen).Hash}
}
foreach ($path in @($PSCommandPath,(Join-Path $PSScriptRoot 'BossRushProbeTests.cs'),
    (Join-Path $PSScriptRoot 'BossRushVictoryTests.cs'),$probe,$product)) {
    Copy-Item -LiteralPath $path -Destination $inputs
    $manifest += [ordered]@{source=$path;sha256=(Get-FileHash -LiteralPath $path).Hash}
}
$cecil=Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
Copy-Item -LiteralPath $cecil -Destination $out
$text=[IO.File]::ReadAllText((Join-Path $inputs 'RealPlayBossRush.cs'))
function Extract([string]$Signature) {
    $at=$text.IndexOf($Signature,[StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing method: $Signature" }
    $open=$text.IndexOf('{',$at); $depth=0
    for ($i=$open;$i -lt $text.Length;$i++) {
        if ($text[$i] -eq '{') { $depth++ }
        if ($text[$i] -eq '}') { $depth--; if ($depth -eq 0) { return $text.Substring($at,$i-$at+1) } }
    }
    throw "Unclosed method: $Signature"
}
$entry=Extract 'private IEnumerator EnterFullRunBossRush()'
$prerequisite=[regex]::Match($entry,'Check\(([^,\r\n]+), "BOSSRUSH requires a naturally unlocked host-save shortcut"\)')
$rotation=[regex]::Match($entry,'for \(int attempt = 0; ([^;\r\n]+); attempt\+\+\)')
if (-not $prerequisite.Success -or -not $rotation.Success) { throw 'Missing native entry authority predicates' }
$methods="using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; public sealed partial class RealPlayProbe {`n"+
    "private static bool EntryPrerequisite(string role, bool unlocked) { return $($prerequisite.Groups[1].Value); }`n"+
    "private static bool RotatesEntry(string role) { return $($rotation.Groups[1].Value); }`n"+
    (Extract 'private bool FullRunBossRush {')+"`n"+
    (Extract 'private bool FullRunRushSkipPayment {')+"`n"+
    (Extract 'private void ApplyFullRunRushPaymentBypass(')+"`n"+
    (Extract 'private static string FullRunRushRoomKey(')+"`n"+
    (Extract 'private static bool TryFullRunRushTriggerPoint(')+"`n"+
    (Extract 'private IEnumerator ApproachFullRunRushAnnouncement(')+"`n"+
    (Extract 'private static bool FullRunRushCaptureDue(')+"`n"+(Extract 'private bool FinishFullRunBossRush()')+"`n}"
function Case([string]$Name,[string]$Source,[string]$Expected='') {
    $file=Join-Path $out "$Name.cs"; $exe=Join-Path $out "$Name.exe"
    [IO.File]::WriteAllText($file,$Source)
    $compile=@(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 "-r:$cecil" "-out:$exe" $file (Join-Path $inputs 'BossRushProbeTests.cs') 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Probe test compilation failed: $compile" }
    $log=@(& $exe (Join-Path $inputs 'RealPlayProbe.dll') (Join-Path $inputs 'EtgMultiplayerMod.dll') 2>&1); $code=$LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$Name.log")
    if ($Expected) {
        if ($code -eq 0 -or -not ($log -match [regex]::Escape("FAIL: $Expected"))) { throw "Mutant escaped or failed elsewhere: $Name $log" }
    } elseif ($code -ne 0) { throw "Boss Rush probe test failed: $log" }
    return $log
}
$log=Case 'current' $methods
if ($BeforeProbeRun) {
    $before=(Resolve-Path -LiteralPath $BeforeProbeRun).Path
    $beforeReceipt=Get-Content -LiteralPath (Join-Path $before 'result.json') -Raw | ConvertFrom-Json
    $beforeProbe=Join-Path $before 'RealPlayProbe.dll'
    if ((Get-FileHash -LiteralPath $beforeProbe).Hash -cne $beforeReceipt.fixtureHash -or
        $beforeReceipt.productHash -cne $receipt.productHash) { throw 'Counterexample receipt mismatch' }
    Copy-Item -LiteralPath $beforeProbe -Destination (Join-Path $inputs 'BeforeRealPlayProbe.dll')
    $beforeLog=@(& (Join-Path $out 'current.exe') (Join-Path $inputs 'BeforeRealPlayProbe.dll') (Join-Path $inputs 'EtgMultiplayerMod.dll') --reflection-only 2>&1)
    if ($LASTEXITCODE -eq 0 -or -not ($beforeLog -match 'FAIL: native flow reflection arity matches product')) {
        throw "Counterexample not reproduced: $beforeLog"
    }
    $beforeLog | Set-Content -LiteralPath (Join-Path $out 'before-reflection.log')
    $manifest += [ordered]@{source=$beforeProbe;sha256=$beforeReceipt.fixtureHash;snapshot='BeforeRealPlayProbe.dll'}
}
$mutants=0
if ($Mutations) {
    foreach ($m in @(
        @('Entry','fullRunRushEntry &&','true &&','reject entry'),
        @('Settlement','fullRunRushSettlement &&','true &&','reject settlement'),
        @('Clears','if (!fullRunRushClears.Contains(key)) return false;','if (false) return false;','reject foreign-clear'),
        @('Egress','expectedExits.SetEquals(observedExits)','true','reject missing-exit'),
        @('ExitStatus','exit.status != "PASS" ||','false ||','reject failed-exit'),
        @('RoomCount','combatBossRooms == expectedBosses','true','reject combat-count'),
        @('CaptureCap','count < 240','true','capture cap'),
        @('CapturePhase','bucket != previousBucket || phase != previousPhase','bucket != previousBucket','capture phase change'),
        @('CaptureThrottle','now - previousAt >= .25f','now - previousAt >= 0f','capture throttle'),
        @('FreshClientUnlock','role != "A" || unlocked','unlocked','fresh client unlock B'),
        @('FreshClientSelector','return role == "A";','return true;','client does not rotate B'),
        @('TriggerType','!trigger.Enabled || !trigger.IsTrigger','!trigger.Enabled','entry uses trigger not primary body'),
        @('TriggerEnabled','!trigger.Enabled || !trigger.IsTrigger','!trigger.IsTrigger','disabled trigger rejected'),
        @('TriggerCollision','!playerCollider.Enabled || !trigger.CanCollideWith(playerCollider)','!playerCollider.Enabled','incompatible trigger rejected'),
        @('PlayerColliderEnabled','!playerCollider.Enabled || !trigger.CanCollideWith(playerCollider)','!trigger.CanCollideWith(playerCollider)','disabled player collider rejected'),
        @('TriggerOffset',' + player.CenterPosition - playerCollider.UnitCenter','','entry compensates player collider offset'),
        @('AnnouncementPlayer','other == combatPlayer.specRigidbody &&','true &&','foreign player contact ignored'),
        @('AnnouncementZone','source == zone','true','foreign zone contact ignored'),
        @('AnnouncementDeadline','Time.realtimeSinceStartup > until','false','announcement outcome timeout'),
        @('AnnouncementLoading','GameManager.Instance.IsLoadingLevel','false','announcement outcome loading'),
        @('AnnouncementCleanup','zone.OnEnterTrigger -= observer;','','announcement preserves native subscription contact'),
        @('AnnouncementOverride','!combatPlayer.IsInputOverridden','true','announcement respects native input override'),
        @('PaymentHost','role == "A" && FullRunRushSkipPayment','FullRunRushSkipPayment','payment bypass client'),
        @('PaymentFlag','Arg("-etgm-bossrush-skip-payment") == "true"','true','payment bypass default'),
        @('PaymentRoute','FullRunRouteName == "BossRush"','true','payment bypass mainline'),
        @('PaymentFullRun','FullRunMode &&','true &&','payment bypass not-fullrun'),
        @('PaymentSelection','selected.IsBossRush &&','true &&','payment bypass ordinary-selection'),
        @('PaymentSuper','!selected.IsSuperBossRush','true','payment bypass super'),
        @('PaymentCall','elevator.SetBossRushPaymentValid();','','payment bypass authorized')
    )) {
        if (-not $methods.Contains($m[1])) { throw "Mutation anchor missing: $($m[0])" }
        $null=Case $m[0] ($methods.Replace($m[1],$m[2])) $m[3]
        $mutants++
    }
}
$combat=[IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCombat.cs'))
$fight=[regex]::Match($combat,'(?ms)^            if \(FullRunRushVictoryOwnsInput\(room\)\).*?^            else CombatTick\("fight", goal\);')
$guard=[regex]::Match($combat,'(?ms)^        PlayerController player = combatPlayer;\r?\n        if \(player.healthHaver.IsDead.*?(?=^        Vector2 here =)')
if (-not $fight.Success -or -not $guard.Success) { throw 'Victory fight branch or combat guard extraction missing' }
$victorySource="using System; public sealed partial class RealPlayProbe {`n"+
    (Extract 'private bool FullRunBossRush {')+"`n"+
    (Extract 'private bool FullRunRushVictoryOwnsInput(')+"`n"+
    (Extract 'private bool FullRunRushTerminal(')+"`n"+
    "private void DriveFight(RoomHandler room) { Vector2 goal = Vector2.zero;`n"+$fight.Value+"`n}`n"+
    "private void CombatTick(string phase, Vector2 goal) {`n"+$guard.Value+"combatTicks++;`n}`n}"
$victoryChecks=0
function VictoryCase([string]$Name,[string]$Source,[string]$Expected='') {
    $file=Join-Path $out "$Name.cs"; $exe=Join-Path $out "$Name.exe"
    [IO.File]::WriteAllText($file,$Source)
    $compile=@(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" $file (Join-Path $inputs 'BossRushVictoryTests.cs') 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Victory compilation failed: $Name $compile" }
    $lines=@(& $exe 2>&1); $code=$LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $out "$Name.log")
    $summary=@($lines | Select-String '^BOSSRUSH_VICTORY checks=(\d+) failures=(\d+)$')
    if ($summary.Count -ne 1 -or $lines -cmatch '^UNEXPECTED ') { throw "Victory case incomplete: $Name $lines" }
    $count=[int]$summary[0].Matches[0].Groups[1].Value
    $failures=[int]$summary[0].Matches[0].Groups[2].Value
    if ($Expected) {
        if ($code -ne 1 -or $count -ne $script:victoryChecks -or $failures -lt 1 -or
            -not ($lines -match [regex]::Escape("FAIL $Expected"))) { throw "Victory mutation not caught completely: $Name $lines" }
    } else {
        if ($code -ne 0 -or $failures -ne 0) { throw "Victory baseline failed: $lines" }
        $script:victoryChecks=$count
    }
    [ordered]@{name=$Name;exitCode=$code;checks=$count;failures=$failures;expected=$Expected}
}
$victoryBaseline=VictoryCase 'victory-current' $victorySource
$victoryMutants=@()
if ($Mutations) {
    foreach ($m in @(
        @('client-local-callback','return Array.IndexOf(roles, role) > 0 && victoryReceipt;',
            'return fullRunNativeVictory && Array.IndexOf(roles, role) > 0 && victoryReceipt;','client receipt without local callback B'),
        @('host-callback','return fullRunNativeVictory','return true','host receipt requires native callback'),
        @('route','FullRunRouteName == "BossRush"','true','reject mainline'),
        @('fullrun','FullRunMode &&','true &&','reject not-fullrun'),
        @('stage-null','fullRunStage == null || ','','reject no-stage'),
        @('stage-world','fullRunStage.world != 5','false','reject wrong-stage-world'),
        @('departure','fullRunStage.departure != "bossrush-victory"','false','reject wrong-departure'),
        @('manager','gm == null || ','','reject no-manager'),
        @('loading','gm.IsLoadingLevel','false','reject loading'),
        @('session','!Field<bool>("sessionStarted")','false','reject no-session'),
        @('world','Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") != 5','false','reject old-client-floor'),
        @('host-world-key','role == "A" ? "hostFloorCounter" : "myFloor"','"myFloor"','reject old-host-floor'),
        @('player-identity','gm.PrimaryPlayer != combatPlayer','false','reject replaced-player'),
        @('health-missing','combatPlayer.healthHaver == null','false','reject no-health'),
        @('victory-dead','|| combatPlayer.healthHaver.IsDead','|| false','final victory preserves survival B True'),
        @('victory-downed','|| Field<bool>("localDowned")','|| false','final victory preserves survival B False'),
        @('room-identity','combatPlayer.CurrentRoom != room','false','reject foreign-room'),
        @('dragun','room.GetComponentsAbsoluteInRoom<DraGunRoomPlaceable>().Count == 0','false','reject not-dragun'),
        @('enemies','CombatEnemies(room).Count != 0','false','reject live-enemy'),
        @('finalized','bool victoryReceipt = Field<bool>("settlementFinalized") &&','bool victoryReceipt =','reject no-final'),
        @('reason','bool victoryReceipt = Field<bool>("settlementFinalized") && Field<byte>("settlementReason") == 2;',
            'bool victoryReceipt = Field<bool>("settlementFinalized");','reject defeat'),
        @('roster','Array.IndexOf(roles, role) > 0','true','reject foreign-role'),
        @('host-pending','&& Field<bool>("settlementPending")','&& true','host native callback alone is not settlement'),
        @('host-defeat','!Field<bool>("settlementFinalized") && Field<bool>("settlementPending")',
            'Field<bool>("settlementPending")','host contradictory defeat does not own victory input'),
        @('terminal-context','return FullRunRushVictoryOwnsInput(room) &&','return true &&','reject live-enemy'),
        @('terminal-final','return FullRunRushVictoryOwnsInput(room) && Field<bool>("settlementFinalized")',
            'return FullRunRushVictoryOwnsInput(room) && true','host pending native result owns input not completion'),
        @('terminal-visible','&& Field<bool>("settlementVisible")','&& true','hidden result still owns input B'),
        @('fight-branch','if (FullRunRushVictoryOwnsInput(room))','if (false)','client receipt releases input B'),
        @('release-fire','combatPlayer.forceFire = combatPlayer.forceFireDown = combatPlayer.forceFireUp = false;','',
            'client receipt releases input B'),
        @('release-aim','combatPlayer.forceAimPoint = null;','','client receipt releases input B'),
        @('release-motion','combatPlayer.usingForcedInput = false; combatPlayer.forcedInput = Vector2.zero;','',
            'client receipt releases input B'),
        @('release-holding','combatHolding = false;','','client receipt releases input B'),
        @('damage-guard','if (player.healthHaver.PreventAllDamage)','if (false)','damage guard preserved live-enemy'),
        @('downed-guard','player.healthHaver.IsDead || Field<bool>("localDowned")','player.healthHaver.IsDead',
            'survival guard preserved live-enemy')
    )) {
        if (-not $victorySource.Contains($m[1])) { throw "Victory mutation anchor missing: $($m[0])" }
        $victoryMutants+=VictoryCase ('victory-'+$m[0]) ($victorySource.Replace($m[1],$m[2])) $m[3]
    }
}
foreach ($item in $manifest) {
    $copy=Join-Path $inputs $(if ($item.snapshot) { $item.snapshot } else { [IO.Path]::GetFileName($item.source) })
    if ((Get-FileHash -LiteralPath $item.source).Hash -cne $item.sha256 -or
        (Get-FileHash -LiteralPath $copy).Hash -cne $item.sha256) { throw "Source drift: $($item.source)" }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json')
[ordered]@{passed=$true;nativeUnityExecution=$false;harmonyPatchExecution=$false;mutations=$mutants;
    victoryBaseline=$victoryBaseline;victoryMutants=$victoryMutants;probeHash=$receipt.fixtureHash;output=$log} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json')
Write-Output $log
Write-Output "BOSSRUSH-PROBE mutations=$mutants $out"
