#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-relay-hook', 'missing-tick', 'queue-client', 'queue-host', 'queue-repeat',
        'ack-bypass', 'loading-bypass', 'pending-replay', 'npc-reset', 'npc-after-start', 'native-start',
        'restart-flag', 'super-mode', 'target-override', 'coordinated', 'reserved-seats', 'late-seats',
        'start-timer', 'start-mode', 'host-run', 'host-income', 'client-run', 'client-branch', 'client-income',
        'client-mode', 'client-start', 'client-first', 'past-coordinated', 'clear-players', 'end-stats',
        'new-stats', 'early-unlock', 'foyer-target', 'mod-live-stats', 'mod-history-stats', 'mod-stats-revision', 'clear-enemies',
        'foyer-locked-prefab', 'foyer-unlocked-prefab', 'foyer-other-prefab', 'foyer-client-prefab')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerGunslingerRelay.cs')) {
    $SourceDirectory = Join-Path $SourceDirectory 'src'
}
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Read-Type([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($types.Count -ne 1) { throw "Type missing or ambiguous: $Path $Name" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $members[0]
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target missing or ambiguous: $NegativeControl" }
    return $Text.Replace($Before, $After)
}
function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $cursor" }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

$members = [ordered]@{}
$specifications = [ordered]@{
    EtgMultiplayerGunslingerRelay = @('gunslingerRelayPending', 'gunslingerRelayOptions', 'InstallGunslingerRelayHooks',
        'GunslingerRelayTranspiler', 'QueueGunslingerRelay', 'TickGunslingerRelay')
    EtgMultiplayerMod = @('StartSession')
    EtgMultiplayerFloors = @('FloorDescriptor', 'FloorWindowState', 'PastSceneNames', 'IsPastScene', 'ValidPastRoute',
        'ValidShortcutRoute', 'DescribeNativeDestination', 'BeginHostFloor', 'BuildFloorDescriptor', 'AcceptFloorDescriptor',
        'QueueRecoveryFloor', 'TickRecoveryFloor', 'ApplyRecoveryFloor', 'ClientFloorEstablished',
        'ResourcefulRatScene', 'RatSolutionBytes', 'RequireRatSolution', 'ValidRatSolution',
        'NativeFloorDestinationMatches', 'TickExplicitFloor', 'LobbySeatReservationMask')
    EtgMultiplayerBossRushFloors = @('FloorDestinationAvailable', 'NativeBossRushFloorMatches', 'InvokeNativeFloorDestination')
    EtgMultiplayerRestart = @('ResetFoyerRestartSession', 'RestartToFoyer', 'TickFoyerRestartRelay', 'TickFoyerRestart', 'EnterFoyerRestart', 'InvokeNativeCoopRestart')
    EtgMultiplayerIdentity = @('ResetParticipantRun')
    EtgMultiplayerPastScene = @('PastSceneRestartPrefix')
    EtgMultiplayerLifecycle = @('CoopQuickRestartPrefix')
}
$types = @{}
foreach ($file in $specifications.Keys) {
    $type = Read-Type (Join-Path $SourceDirectory ($file + '.cs')) 'EtgMultiplayerPlugin'
    $types[$file] = $type
    foreach ($name in $specifications[$file]) { $members[$name] = (Read-Member $type $name).ToString() }
}
$combat = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerCombat.cs') 'EtgMultiplayerPlugin'
$resetCombat = Read-Member $combat 'ResetCombatSession'
$statsStatements = @($resetCombat.Body.Statements | Where-Object {
    $_.ToString() -match '^(runStats|participantHistory|statsSlotOwners|statsLastSentRevision|nextHitSequence|statsRevision|hasReceivedStats|statsTimer|statsSendScratch|statsRecordScratch|statsSnapshotTick|lastStatsSlots|lastStatsHistory|statsRetiredDirty|statsDepartureFlagUpdates)\b'
})
$members['ResetCombatSession'] = 'private void ResetCombatSession() {' +
    (($statsStatements | ForEach-Object { $_.ToString() }) -join "`n") + '}'
$floorInstaller = Read-Member $types['EtgMultiplayerFloors'] 'InstallFloorHooks'
$relayInstall = @($floorInstaller.Body.Statements | Where-Object { $_.ToString().Contains('InstallGunslingerRelayHooks(') })
if ($relayInstall.Count -gt 1) { throw 'Ambiguous relay hook call.' }
$install = ($relayInstall | ForEach-Object { $_.ToString() }) -join "`n"
if ($NegativeControl -eq 'missing-relay-hook') { $install = '' }
$pastInstaller = Read-Member $types['EtgMultiplayerPastScene'] 'InstallPastSceneHooks'
$pastPatch = @($pastInstaller.Body.Statements | Where-Object { $_.ToString().Contains('"PastSceneRestartPrefix"') })
$lifeInstaller = Read-Member $types['EtgMultiplayerLifecycle'] 'InstallLifecycleHooks'
$lifePatch = @($lifeInstaller.Body.Statements | Where-Object { $_.ToString().Contains('GetMethod("QuickRestart", all)') })
if ($pastPatch.Count -ne 1 -or $lifePatch.Count -ne 1) { throw 'Restart prefix hook statement missing or ambiguous.' }
$members['InstallRelayFixture'] = 'private void InstallRelayFixture(Harmony harmony) { BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;' +
    $install + $pastPatch[0].ToString() + $lifePatch[0].ToString() + '}'
$mutations = @{
    'missing-tick' = @('TickFoyerRestart', 'TickGunslingerRelay();', ';')
    'queue-client' = @('QueueGunslingerRelay', 'plugin.IsClient || !plugin.hosting ||', '')
    'queue-host' = @('QueueGunslingerRelay', '!plugin.hosting ||', '')
    'queue-repeat' = @('QueueGunslingerRelay', '|| plugin.gunslingerRelayPending', '')
    'ack-bypass' = @('TickGunslingerRelay', '|| pendingBossFlagProgress.Count != 0', '')
    'loading-bypass' = @('TickGunslingerRelay', '|| GameManager.Instance.IsLoadingLevel', '')
    'pending-replay' = @('TickGunslingerRelay', 'gunslingerRelayPending = false;', ';')
    'npc-reset' = @('TickGunslingerRelay', 'ResetNpcContributions();', ';')
    'native-start' = @('TickGunslingerRelay', 'StartSession(true);', 'StartSession();')
    'restart-flag' = @('TickGunslingerRelay', 'nextFloorRestartsRun = true;', ';')
    'super-mode' = @('TickGunslingerRelay', 'manager.CurrentGameMode = GameManager.GameMode.NORMAL;', ';')
    'target-override' = @('TickGunslingerRelay', 'manager.TargetQuickRestartLevel = -1;', ';')
    'coordinated' = @('TickGunslingerRelay', 'coordinatedRestart = true;', ';')
    'reserved-seats' = @('StartSession', 'nativeRestart ? LobbySeatReservationMask() : lobbyMembers', 'lobbyMembers')
    'late-seats' = @('StartSession', 'lobbyLoadMembers = startingMembers;', 'lobbyLoadMembers = nativeRestart ? LobbySeatReservationMask() : startingMembers;')
    'start-timer' = @('StartSession', 'startLoadTimer = nativeRestart || foyerRushFrozen ? -1f : 2f;', 'startLoadTimer = 2f;')
    'start-mode' = @('StartSession', 'gm != null && !nativeRestart', 'gm != null')
    'host-run' = @('StartSession', 'runId = Guid.NewGuid();', ';')
    'host-income' = @('StartSession', 'ResetIncomeState();', ';')
    'client-run' = @('ApplyRecoveryFloor', 'runId = Guid.NewGuid();', ';')
    'client-branch' = @('ApplyRecoveryFloor', 'runBranchId = Guid.Empty;', ';')
    'client-income' = @('ApplyRecoveryFloor', 'ResetIncomeState();', ';')
    'client-mode' = @('InvokeNativeCoopRestart', 'gm.CurrentGameMode = destination.shortcutFloor == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT;', ';')
    'client-start' = @('InvokeNativeCoopRestart', 'gm.LastShortcutFloorLoaded = destination.shortcutFloor;', ';')
    'client-first' = @('InvokeNativeCoopRestart', 'gm.IsLoadingFirstShortcutFloor = destination.firstShortcutFloor;', ';')
    'past-coordinated' = @('PastSceneRestartPrefix', '|| plugin.coordinatedRestart', '')
    'early-unlock' = @('TickGunslingerRelay', 'StartSession(true);', 'StartSession(true); GameStatsManager.Instance.SetFlag(GungeonFlags.GUNSLINGER_UNLOCKED, true);')
    'foyer-target' = @('EnterFoyerRestart', 'gm.TargetQuickRestartLevel = 0;', 'gm.TargetQuickRestartLevel = 1;')
    'mod-live-stats' = @('ResetCombatSession', 'runStats.Clear();', ';')
    'mod-history-stats' = @('ResetCombatSession', 'participantHistory.Clear();', ';')
    'mod-stats-revision' = @('ResetCombatSession', 'statsRevision = 0;', ';')
    'clear-enemies' = @('TickGunslingerRelay', 'ClearEnemies();', ';')
    'foyer-locked-prefab' = @('EnterFoyerRestart', 'GameManager.LastUsedPlayerPrefab = (GameObject)ResourceCache.Acquire("PlayerEevee");', ';')
    'foyer-unlocked-prefab' = @('EnterFoyerRestart', '!GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED)', 'true')
    'foyer-other-prefab' = @('EnterFoyerRestart', 'GameManager.LastUsedPlayerPrefab.GetComponent<PlayerController>().characterIdentity == PlayableCharacters.Gunslinger', 'true')
    'foyer-client-prefab' = @('EnterFoyerRestart', 'GameManager.LastUsedPlayerPrefab = (GameObject)ResourceCache.Acquire("PlayerEevee");', 'if (!IsClient) GameManager.LastUsedPlayerPrefab = (GameObject)ResourceCache.Acquire("PlayerEevee");')
}
if ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
}
if ($NegativeControl -eq 'npc-after-start') {
    $text = Replace-Once $members['TickGunslingerRelay'] 'ResetNpcContributions();' ';'
    $members['TickGunslingerRelay'] = Replace-Once $text 'StartSession(true);' 'StartSession(true); ResetNpcContributions();'
}
$generated = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n"
$native = Read-Type (Join-Path $DecompiledDirectory 'InfinilichDeathController.cs') 'InfinilichDeathController'
$death = Read-Member $native 'OnDeathExplosionsCR'
$relayBranch = @($death.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.ToString().Contains('QuickRestart(opts)')
})
if ($relayBranch.Count -ne 1) { throw 'Native relay if projection missing or ambiguous.' }
$branchText = $relayBranch[0].ToString().Replace('value: true', 'true')
$generated += 'public partial class InfinilichDeathController { private IEnumerator OnDeathExplosionsCR() {' + $branchText + ' yield break; }}'
foreach ($entry in @(@('GameManager', @('QuickRestart', 'ClearPlayers', 'ClearActiveGameData', 'PostQuickStartCR')),
    @('GameStatsManager', @('BeginNewSession', 'EndSession')))) {
    $native = Read-Type (Join-Path $DecompiledDirectory ($entry[0] + '.cs')) $entry[0]
    $generated += 'public partial class ' + $entry[0] + " {`n"
    foreach ($name in $entry[1]) {
        $text = (Read-Member $native $name).ToString()
        if ($NegativeControl -eq 'clear-players' -and $name -eq 'ClearActiveGameData') { $text = Replace-Once $text 'ClearPlayers();' ';' }
        if ($NegativeControl -eq 'end-stats' -and $name -eq 'ClearActiveGameData') {
            $text = Replace-Once $text 'GameStatsManager.Instance.EndSession(recordSessionStats: true);' ';'
        }
        if ($NegativeControl -eq 'new-stats' -and $name -eq 'BeginNewSession') {
            $text = Replace-Once $text 'm_sessionStats = new GameStats();' 'm_sessionStats = new GameStats { kills = 37 };'
        }
        $text = $text.Replace('ClearActiveGameData(destroyGameManager: false, endSession: true)', 'ClearActiveGameData(false, true)').
            Replace('EndSession(recordSessionStats: true)', 'EndSession(true)').
            Replace('SetGunGame(doEffects: false)', 'SetGunGame(false)').Replace('ToggleCoopChests(coopDead: false)', 'ToggleCoopChests(false)')
        $generated += '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + $text + "`n"
    }
    $generated += "}`n"
}
$generated += (Read-Type (Join-Path $DecompiledDirectory 'QuickRestartOptions.cs') 'QuickRestartOptions').ToString()
Write-Output "GUNSLINGER_RELAY_OUTPUT=$output"
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$generatedPath = Join-Path $output 'GunslingerRelaySourceMembers.cs'
$executable = Join-Path $output 'GunslingerRelayTests.exe'
$scratch = @($generatedPath, $executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1054; negativeControl = $NegativeControl
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    cleanupFiles = @($scratch | ForEach-Object { [IO.Path]::GetFileName($_) })
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; realHarmony = $true
    extractionBoundary = 'AcceptFloorDescriptor queues the descriptor; tests explicitly run the extracted TickRecoveryFloor and ApplyRecoveryFloor before asserting the new epoch. Recovery flushing succeeds through an external stub. Custom-floor wire/catalog execute from product source. Rat capture throws outside the covered routes; heart resets, sequential-Past reset, shader prewarm and supporting-platform cleanup are explicit dependencies.'
    recoveryBoundary = 'Ordinary relay/restart scenarios seed no old recovery journal, continuation checkpoint or pending peer recovery. RetireFoyerRecovery is a no-op dependency stub; recovery retirement and no-player recovery selection are not tested here. The separate #1072 FoyerRecoveryRestartTests fixture exercises actual retirement. Existing locked-Gunslinger-to-Eevee prefab checks retain their original scope.'
    boundary = 'Named native projection: entire top-level PrimaryPlayer if containing QuickRestart from Infinilich.OnDeathExplosionsCR, including real Eevee/unlock condition, clear-Hell flag, prefab selection, options, waits, and restart; clockhair/death before and normal-ending branches after it are omitted. Real Harmony patches the projected iterator MoveNext. Full native QuickRestart, ClearPlayers, ClearActiveGameData, PostQuickStartCR and GameStats BeginNewSession/EndSession execute; known named arguments normalize to positional arguments in declaration order for C#5. Full product relay, StartSession, reservation mask/participant reset, restart/Foyer methods, descriptor codec/Accept/Tick and route helpers execute. Named ResetCombatSession statistics projection executes its actual runStats/participantHistory/owner/revision/send-state statements; other combat resets are omitted. Main relay uses two online seats. A separate offline slot3 case verifies only capture before ResetParticipantRun removes the seat; lobby barrier and its later mask shrink do not execute. Engine loading instantiates fixture characters from selected prefabs and a fixture onLoad calls real DescribeNativeDestination/BeginHostFloor, without native load hooks. Direct host RestartToFoyer and client pendingFoyerRestart/Tick exercise prefab policy; UI buttons and packet reception are outside this fixture. Resource loading, equipment, GameStats storage, lifecycle reset services, NPC/income reset endpoints, ACK collection, transport and readiness outside route matching are stand-ins. Client recovery selection, full statistics services, real ACK transport, actual assets/equipment, native scene generation, Unity timing/rendering, save IO, Steam and pixels are not accepted.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable", $generatedPath,
        (Join-Path $SourceDirectory 'BossRushRoutes.cs'), (Join-Path $SourceDirectory 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerCompatCustomFloor.cs'),
        (Join-Path $PSScriptRoot 'GunslingerRelayTests.cs'), (Join-Path $PSScriptRoot 'GunslingerRelayNativeStubs.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { $_.ToString() })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count -ne 0) { throw 'Relay baseline failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        if ($result.testExit -ne 1 -or $result.failures.Count -eq 0) { throw 'Negative control did not fail a business assertion.' }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
}
catch { $result.status = 'FAIL'; $result.failure = $_.Exception.Message; throw }
finally {
    $canWriteResult = $false
    try {
        Assert-NoReparseAncestors $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $canWriteResult = $true
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ne $output) { throw "Scratch outside output: $path" }
            Assert-NoReparseAncestors $absolute
            if (Test-Path -LiteralPath $absolute) {
                if ((Get-Item -LiteralPath $absolute -Force).PSIsContainer) { throw "Scratch is a directory: $absolute" }
                if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch owner changed: $absolute" }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'DELETED_SCRATCH_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        if ($canWriteResult) { $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
        else { $result | ConvertTo-Json -Depth 5 | Write-Output }
    }
}
