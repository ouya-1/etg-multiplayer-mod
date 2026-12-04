param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$SourceRevision = '',
    [ValidateSet('all', 'paid', 'playing', 'reward', 'finished', 'review-wait', 'review-last',
        'review-start', 'review-live')][string]$Case = 'all',
    [ValidateSet('gunsling-first', 'winchester-first')][string]$PaymentOrder = 'gunsling-first',
    [ValidateSet('none', 'payment-record-lost', 'paid-replay', 'gun-ammo-lost',
        'targets-lost', 'target-order-unstable', 'reward-repeat', 'terminal-reentry', 'teleport-replay',
        'shot-capture-lost', 'shot-count-duplicate', 'shot-wait-duplicate',
        'cross-process-wait-skipped', 'cross-process-recreate-skipped', 'wait-both-required',
        'last-capture-lost', 'last-binding-lost', 'projectile-start-late', 'live-state-zeroed')][string]$Mutation = 'none',
    [switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = Join-Path $tempRoot ('etgm-npc-winchester-run-' + [guid]::NewGuid().ToString('N'))
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    [IO.Path]::GetFileName($output) -notlike 'etgm-npc-winchester-run-*') { throw 'Fresh dedicated TEMP child required.' }
if (Test-Path -LiteralPath $output) { throw 'Output exists; preserve previous results.' }
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-NoReparse $output
$revision = ''
if ($SourceRevision) {
    $revisionLines = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Source revision not found: $SourceRevision" }
    $revision = ($revisionLines -join '').Trim()
}
function Read-Product([string]$Path) {
    if ($revision) {
        $lines = @(& git -C $project show "${revision}:${Path}")
        if ($LASTEXITCODE -ne 0) { throw "Selected revision missing $Path" }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $Path))
}
foreach ($parser in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $parser)
}
function Members([string]$Text, [string]$ClassName, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "Class not unique: $ClassName" }
    foreach ($name in $Names) {
        $matches = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "Member not unique: $ClassName.$name" }
        $matches[0].ToString()
    }
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$fixtures = @('NpcWinchesterRecoveryFixture.cs', 'NpcWinchesterRecoveryTests.cs')
foreach ($inputPath in @($compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($fixtures | ForEach-Object { Join-Path $PSScriptRoot $_ })) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "Missing input: $inputPath" }
}
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'
    sourceDirectory = $project
    sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    sourceHead = (& git -C $project rev-parse HEAD)
    compileOnly = [bool]$CompileOnly
    case = $Case
    paymentOrder = $PaymentOrder
    mutation = $Mutation
    gameDirectory = $game
    decompiledRoot = $decompiled
    outputDirectory = $output
    compileExit = $null
    testExit = $null
    cases = $null
    checks = $null
    failures = $null
    errors = $null
    compilerErrors = $null
    compilerWarnings = $null
    cleanup = 'NOT_RUN'
    retainedEvidence = @()
    sourceFiles = @()
    testFiles = @()
    nativeUnity = $false
    realHarmony = $true
    window = 'NOT_USED'
    boundaries = @(
        'Winchester core capture/write/read/restore state and native gameplay methods run. Actual shot hooks, shot capture/write/read/restore, same-scene live-shot restoration and cross-process in-flight projectile recreation run against the fixture prefab. Chest codec/lifecycle is excluded and requires separate schema verification.'
        'Actual ArtfulDodgerRoomController Activate/HandleReward/LateUpdate, ArtfulDodgerGunController Awake/Start/Update, ArtfulDodgerTargetController Start/Activate/ExplodeJoyously/DisappearSadly, ArtfulDodgerCameraManipulator Start and PostShootProjectileModifier Start execute.'
        'The fixture models Unity scene lifecycle, coroutine scheduling, chest spawning, NPC paths and FSM scheduling/topology. The real FSM asset, visual Outro transition, graphics, audio, physics, Steam/UDP and a full run are not established.'
        'Real Harmony installs Winchester hooks plus the actual Gunsling payment prefix/transpiler/debit. No Gunsling King input is provided; King-only types are compile models.'
        'Currency, gun prefab delivery and scene construction are explicit substitutes. Chest resource/content generation, outer journal schema, old writers and inventory codec are outside this runner.'
        'Framework csc native reward iterator fields are renamed by Cecil only after matching actual Mono yield-state mapping; no product fallback or business IL edits. Runtime unpatched iterator contract must pass before Harmony tests.'
        'Dispose equivalence is NOT claimed: csc Dispose is empty whereas native Mono sets state to -1. Cancellation only removes fixture scheduled routines.'
        'Waiting recovery restores live shots and their remaining wait; after a process cut with no surviving projectile, shots are recreated from the actual gun DefaultModule with saved motion state. Native waiting wrapper runs with Cecil elapsed-field mapping; recovered projectile motion/collision, real prefab art, Unity, Steam and real gameplay remain unverified.'
        'Projectile Start initialization guard, owner postprocessing and motion initialization statements are extracted unchanged from native source; PostprocessPlayerBullet, Speed, Direction, SendInDirection and distance methods are native members. Rendering, collision initialization and other Start branches are excluded. Deferred active-object Start scheduling is a fixture model.'
    )
}
function FileState([string]$Root, [string]$RelativePath) {
    $path = Join-Path $Root $RelativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return [ordered]@{ path = $RelativePath; exists = $false } }
    $item = Get-Item -LiteralPath $path
    return [ordered]@{
        path = $RelativePath
        exists = $true
        length = $item.Length
        lastWriteTimeUtc = $item.LastWriteTimeUtc.ToString('o')
    }
}
$report.sourceFiles = @(
    FileState $project 'src/EtgMultiplayerNpcWinchesterRecovery.cs'
    FileState $project 'src/EtgMultiplayerNpcWinchesterShotsRecovery.cs'
    FileState $project 'src/EtgMultiplayerNpcGunslingTaskRecovery.cs'
)
$report.testFiles = @($fixtures | ForEach-Object { FileState $PSScriptRoot $_ })
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    $scratch.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Mutate-Once([string]$Text, [string]$Before, [string]$After) {
    $matches = [regex]::Matches($Text, [regex]::Escape($Before))
    if ($matches.Count -ne 1) { throw "Mutation point is not unique: $Mutation" }
    return $Text.Replace($Before, $After)
}
Write-Output "NPC_WINCHESTER_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$failure = $null
try {
    foreach ($dependency in $dependencies) {
        $path = Join-Path $output $dependency
        $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $path
    }
    foreach ($fixture in $fixtures) {
        $path = Join-Path $output $fixture
        $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $fixture) -Destination $path
    }
    $file = 'src/EtgMultiplayerNpcWinchesterRecovery.cs'
    $text = Read-Product $file
    $shotFile = 'src/EtgMultiplayerNpcWinchesterShotsRecovery.cs'
    $shotText = Read-Product $shotFile
    switch ($Mutation) {
        'paid-replay' {
            $before = (Members $text 'EtgMultiplayerPlugin' @('NpcWinchesterPaymentPrefix')) -join "`n"
            $after = $before.Replace('if (game == null || game.phase != NpcWinchesterPhase.Paid) return true;', 'return true;')
            if ($before -ceq $after) { throw 'Payment mutation anchor missing.' }
            $text = Mutate-Once $text $before $after
        }
        'gun-ammo-lost' {
            $text = Mutate-Once $text 'game.gun.CurrentAmmo = game.ammo;' ''
        }
        'targets-lost' {
            $text = Mutate-Once $text 'RestoreNpcWinchesterTargets(targets, game.targetMask, game.phase);' 'RestoreNpcWinchesterTargets(targets, 0, game.phase);'
        }
        'target-order-unstable' {
            $before = (Members $text 'EtgMultiplayerPlugin' @('NpcWinchesterTargets')) -join "`n"
            $after = $before.Replace('left.PlacedPosition', 'left.transform.position').Replace('right.PlacedPosition', 'right.transform.position')
            if ($before -ceq $after) { throw 'Target mutation anchor missing.' }
            $text = Mutate-Once $text $before $after
        }
        'reward-repeat' {
            $text = Mutate-Once $text 'game.resumeReward = true;' 'game.resumeReward = false; NpcWinchesterRoomReward.SetValue(game.controller, false);'
        }
        'terminal-reentry' {
            $text = Mutate-Once $text 'game.machine.Fsm.SetState(outro.Name);' 'game.machine.Fsm.SetState("Game Ongoing");'
        }
        'teleport-replay' {
            $text = Mutate-Once $text 'if (action is Teleport) action.Enabled = false;' 'if (action is Teleport) action.Enabled = true;'
        }
        'shot-capture-lost' {
            $shotText = Mutate-Once $shotText 'saved.Add(copy);' `
                'if (!copy.last) saved.Remove(copy);'
        }
        'shot-count-duplicate' {
            $shotText = Mutate-Once $shotText 'saved.Add(copy);' `
                'saved.Add(copy); if (!copy.last) saved.Add(copy);'
        }
        'shot-wait-duplicate' {
            $text = Mutate-Once $text 'waitingRemaining = saved.waitingRemaining, shotsInFlight = saved.shotsInFlight,' `
                'waitingRemaining = 5f, shotsInFlight = saved.shotsInFlight,'
        }
        'cross-process-wait-skipped' {
            $text = Mutate-Once $text '&& game.waitingRemaining > 0f)' '&& false)'
        }
        'cross-process-recreate-skipped' {
            $shotText = Mutate-Once $shotText 'RecreateNpcWinchesterShots(game, restore);' ''
        }
        'wait-both-required' {
            $text = Mutate-Once $text '&& game.waitingRemaining > 0f)' '|| game.waitingRemaining > 0f)'
        }
        'last-capture-lost' {
            $shotText = Mutate-Once $shotText 'game.lastProjectile = obj;' ''
        }
        'last-binding-lost' {
            $shotText = Mutate-Once $shotText 'game.lastProjectile);' 'null);'
        }
        'projectile-start-late' {
            $shotText = Mutate-Once $shotText 'projectile.Start();' ''
        }
        'live-state-zeroed' {
            $shotText = Mutate-Once $shotText 'shot.projectile.gameObject.SetActive(true);' @'
shot.projectile.GetComponent<BounceProjModifier>().numberOfBounces = shot.bounces;
shot.projectile.baseData.range = shot.range;
shot.projectile.Speed = shot.speed;
shot.projectile.gameObject.SetActive(true);
'@
        }
    }
    $coreNames = @(
        'NpcWinchesterPhase', 'NpcWinchesterGame', 'npcWinchesterGames', 'npcWinchesterRewardAdvancing',
        'NpcWinchesterRoomFsm', 'NpcWinchesterRoomActive', 'NpcWinchesterRoomReward',
        'NpcWinchesterRoomTargets', 'NpcWinchesterRoomCameras', 'NpcWinchesterRewardWait',
        'InstallNpcWinchesterShotHooks', 'InstallNpcWinchesterHooks', 'IsNpcWinchesterAction', 'NpcWinchesterRoomKey',
        'FindNpcWinchesterGame', 'FindNpcWinchesterMachine', 'FindNpcWinchesterController',
        'NpcWinchesterTargets', 'NpcWinchesterFindGun', 'RecordNpcWinchesterDebit',
        'NpcWinchesterPaymentPrefix', 'NpcWinchesterSwitchboardPrefix', 'NpcWinchesterActivated',
        'NpcWinchesterGunStartPrefix', 'NpcWinchesterGunStarted', 'NpcWinchesterUpdateAllowed',
        'NpcWinchesterWaiting', 'ObserveNpcWinchesterWaiting', 'NpcWinchesterModifierStart', 'NpcWinchesterFsmStarted',
        'NpcWinchesterModeChanged', 'NpcWinchesterRewardRoutine', 'ObserveNpcWinchesterReward',
        'CaptureNpcWinchesterGames', 'NpcWinchesterBool', 'NpcWinchesterString',
        'NpcWinchesterTargetMask', 'WriteNpcWinchesterGames', 'ReadNpcWinchesterGames',
        'NpcWinchesterBitCount', 'NpcWinchesterRecoveryReady', 'RestoreNpcWinchesterGames',
        'RestoreNpcWinchesterTargets', 'InstallNpcWinchesterMachine', 'ResumeNpcWinchesterGame',
        'ResumeNpcWinchesterReward', 'TickNpcWinchesterGames', 'CleanupNpcWinchesterRestore',
        'ResetNpcWinchesterGames')
    $coreSource = [Collections.Generic.List[string]]::new()
    $coreSource.Add('using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Reflection.Emit; using UnityEngine; using HarmonyLib; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions; using Dungeonator;')
    $coreSource.Add('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($member in (Members $text 'EtgMultiplayerPlugin' $coreNames)) { $coreSource.Add($member) }
    $coreSource.Add('}}')
    $null = Write-Scratch 'ProductWinchesterCore.cs' ($coreSource -join "`n")
    $shotSource = [Collections.Generic.List[string]]::new()
    $shotSource.Add('using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Reflection.Emit; using UnityEngine; using HarmonyLib; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions; using Dungeonator;')
    $shotSource.Add('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    # The shot source has one combined FieldInfo declaration for speed and direction.
    $shotTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shotText)
    $shotClass = @($shotTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($shotClass.Count -ne 1) { throw 'Shot plugin class is not unique.' }
    $shotNames = @('NpcWinchesterShot', 'InstallNpcWinchesterShotHooks', 'NpcWinchesterShotFired',
        'CaptureNpcWinchesterShots', 'WriteNpcWinchesterShots', 'ReadNpcWinchesterShots',
        'RestoreNpcWinchesterShots', 'RecreateNpcWinchesterShots', 'NpcWinchesterShotPrefab',
        'ResumeNpcWinchesterShots', 'NpcWinchesterShotDistance')
    if ($shotText.Contains('FieldInfo NpcWinchesterLastProjectile')) { $shotNames += 'NpcWinchesterLastProjectile' }
    $shotMembers = @()
    foreach ($name in $shotNames)
    {
        $found = @($shotClass[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($found.Count -ne 1) { throw "Shot member not unique: $name" }
        $shotMembers += $found
    }
    if ($shotMembers.Count -ne $shotNames.Count) { throw "Shot member extraction count changed: $($shotMembers.Count)" }
    foreach ($member in $shotMembers) { $shotSource.Add($member.ToString()) }
    $shotSource.Add('}}')
    $null = Write-Scratch 'ProductWinchesterShots.cs' ($shotSource -join "`n")
    $report.productFiles = @($file, $shotFile, 'src/EtgMultiplayerNpcGunslingTaskRecovery.cs')
    . (Join-Path $PSScriptRoot 'RecoveryScenesFixture.ps1')
    $null = Write-Scratch 'RecoveryScenes.cs' (Read-RecoveryScenesFixture $project)
    $gunsling = Read-Product 'src/EtgMultiplayerNpcGunslingTaskRecovery.cs'
    if ($Mutation -eq 'payment-record-lost') {
        $gunsling = Mutate-Once $gunsling 'RecordNpcWinchesterDebit(action);' ''
    }
    $paymentSource = [Collections.Generic.List[string]]::new()
    $paymentSource.Add('using System; using System.Collections; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Reflection.Emit; using UnityEngine; using HarmonyLib; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions; using Dungeonator;')
    $paymentSource.Add('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($member in (Members $gunsling 'EtgMultiplayerPlugin' @(
        'NpcGunslingPhase', 'NpcGunslingTask', 'npcGunslingTasks', 'IsNpcGunslingAction',
        'FindNpcGunslingTask', 'NpcGunslingAction', 'NpcGunslingPaymentPrefix', 'NpcGunslingPaymentTranspiler',
        'NpcGunslingDebit', 'RecordNpcWinchesterDebit'))) { $paymentSource.Add($member) }
    $paymentSource.Add('}}')
    $null = Write-Scratch 'ProductPaymentMembers.cs' ($paymentSource -join "`n")
    $native = [Collections.Generic.List[string]]::new()
    $native.Add('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using HutongGames.PlayMaker; using Dungeonator;')
    $projectileText = [IO.File]::ReadAllText((Join-Path $decompiled 'Projectile.cs'))
    $native.Add('public partial class Projectile {')
    foreach ($member in (Members $projectileText 'Projectile' @('Speed', 'Direction', 'PostprocessPlayerBullet',
        'SendInDirection', 'GetElapsedDistance', 'ResetDistance'))) { $native.Add($member) }
    $awakeText = (Members $projectileText 'Projectile' @('Awake')) -join "`n"
    $awakeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Native { ' + $awakeText + ' }')
    $awakeMethod = @($awakeTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
    })[0]
    $awakeCache = @($awakeMethod.Body.Statements | Where-Object { $_.ToString() -ceq 'm_transform = base.transform;' })
    if ($awakeCache.Count -ne 1) { throw 'Native Projectile.Awake transform assignment not unique.' }
    $native.Add('public void Awake() { ' + $awakeCache[0].ToString() + ' }')
    $startText = (Members $projectileText 'Projectile' @('Start')) -join "`n"
    $startTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Native { ' + $startText + ' }')
    $startMethod = @($startTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
    })[0]
    $native.Add('public virtual void Start() {')
    foreach ($anchor in @('if (m_initialized)', 'm_initialized = true;', 'm_transform = base.transform;',
        'if (Owner is PlayerController)', 'm_timeElapsed = 0f;', 'LastPosition = m_transform.position;',
        'm_currentSpeed = baseData.speed;', 'm_currentDirection = m_transform.right;')) {
        $statements = @($startMethod.Body.Statements | Where-Object {
            $_.ToString().StartsWith($anchor) -and ($anchor -ne 'if (Owner is PlayerController)' -or
                $_.ToString().Contains('PostprocessPlayerBullet();'))
        })
        if ($statements.Count -ne 1) { throw "Native Projectile.Start statement not unique: $anchor" }
        $native.Add($statements[0].ToString())
        if ($anchor -eq 'm_initialized = true;') { $native.Add('StartCalls++;') }
    }
    $native.Add('}}')
    $native.Add('public partial class ArtfulDodgerRoomController {')
    $roomMembers = Members ([IO.File]::ReadAllText((Join-Path $decompiled 'ArtfulDodgerRoomController.cs'))) 'ArtfulDodgerRoomController' @(
        'NumberShots', 'NumberBounces', 'm_fsm', 'm_hasActivated', 'm_rewardHandled', 'm_targets',
        'm_cameraZones', 'gamePlayingPlayer', 'Completed', 'RegisterTarget', 'RegisterCameraZone',
        'Activate', 'LateUpdate', 'DoHandleReward', 'DoConfetti', 'HandleReward')
    foreach ($member in $roomMembers) {
        $native.Add($member.Replace('public bool Completed => m_rewardHandled;',
            'public bool Completed { get { return m_rewardHandled; } }'))
    }
    $native.Add('}')
    $native.Add('public partial class ArtfulDodgerGunController {')
    foreach ($member in (Members ([IO.File]::ReadAllText((Join-Path $decompiled 'ArtfulDodgerGunController.cs'))) 'ArtfulDodgerGunController' @(
        'm_gun', 'm_lastProjectile', 'm_startRoom', 'Awake', 'NotifyFired', 'Start',
        'HandleDelayedReward', 'Update'))) { $native.Add($member) }
    $native.Add('}')
    $native.Add('public partial class ArtfulDodgerTargetController {')
    foreach ($member in (Members ([IO.File]::ReadAllText((Join-Path $decompiled 'ArtfulDodgerTargetController.cs'))) 'ArtfulDodgerTargetController' @(
        'HitVFX', 'ShadowRenderer', 'IsBroken', 'Sparkles', 'm_artfulDodger', 'Start',
        'Activate', 'HandleActivation', 'ExplodeJoyously', 'DisappearSadly', 'HandleRigidbodyCollision'))) { $native.Add($member) }
    $native.Add('}')
    $native.Add('public partial class PostShootProjectileModifier {')
    foreach ($member in (Members ([IO.File]::ReadAllText((Join-Path $decompiled 'PostShootProjectileModifier.cs'))) 'PostShootProjectileModifier' @(
        'NumberBouncesToSet', 'Start', 'PostProcessProjectile'))) { $native.Add($member) }
    $native.Add('}')
    $native.Add('public partial class ArtfulDodgerCameraManipulator {')
    foreach ($member in (Members ([IO.File]::ReadAllText((Join-Path $decompiled 'ArtfulDodgerCameraManipulator.cs'))) 'ArtfulDodgerCameraManipulator' @(
        'Start', 'ConfigureOnPlacement'))) { $native.Add($member) }
    $native.Add('}')
    $native.Add('namespace HutongGames.PlayMaker.Actions {')
    $native.Add('public partial class SetNpcVisibility {')
    $native.Add((Members ([IO.File]::ReadAllText((Join-Path $decompiled 'HutongGames.PlayMaker.Actions/SetNpcVisibility.cs'))) 'SetNpcVisibility' @('SetVisible')) -join "`n")
    $native.Add('}')
    $native.Add('public partial class SpawnArtfulDodgerGun {')
    $native.Add('public enum Mode { SpecifyPickup, LootTable }')
    $native.Add('public enum SpawnLocation { GiveToPlayer, AtPlayer, AtTalkDoer, OffsetFromPlayer, OffsetFromTalkDoer }')
    $native.Add('}')
    foreach ($class in @('SpawnArtfulDodgerGun', 'ModeSwitchboard', 'SetMode', 'TakeConsumable')) {
        $path = Join-Path $decompiled ('HutongGames.PlayMaker.Actions/' + $class + '.cs')
        $native.Add('public partial class ' + $class + ' {')
        $names = switch ($class) {
            'SetMode' { @('mode', 'jumpToMode', 'OnEnter', 'JumpToState') }
            'SpawnArtfulDodgerGun' { @('mode', 'pickupId', 'numberOfBouncesAllowed', 'numberOfShotsAllowed',
                'lootTable', 'spawnOffset', 'OnEnter') }
            'TakeConsumable' { @('consumableType', 'amount', 'success', 'failure', 'OnEnter') }
            default { @('OnEnter') }
        }
        foreach ($member in (Members ([IO.File]::ReadAllText($path)) $class $names)) {
            $native.Add($member)
        }
        $native.Add('}')
    }
    $native.Add('}')
    $null = Write-Scratch 'NativeMembers.cs' ($native -join "`n")
    $fixtureText = [IO.File]::ReadAllText((Join-Path $output 'NpcWinchesterRecoveryFixture.cs'))
    $null = Write-Scratch 'FixtureTypes.cs' $fixtureText
    $exe = Join-Path $output 'NpcWinchesterRecoveryTests.exe'
    $scratch.Add($exe)
    $scratch.Add([IO.Path]::ChangeExtension($exe, '.pdb'))
    $sources = @('ProductWinchesterCore.cs', 'ProductWinchesterShots.cs', 'ProductPaymentMembers.cs', 'NativeMembers.cs', 'FixtureTypes.cs', 'NpcWinchesterRecoveryTests.cs')
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-', '/debug:full',
        '/r:System.dll', '/r:System.Core.dll', ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')),
        ('/out:"{0}"' -f $exe)) + @($sources | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $compile.WaitForExit()
    $report.compileExit = $compile.ExitCode
    $compileLog = [IO.File]::ReadAllText((Join-Path $output 'compile.log'))
    $report.compilerErrors = [regex]::Matches($compileLog, '\berror CS\d+').Count
    $report.compilerWarnings = [regex]::Matches($compileLog, '\bwarning CS\d+').Count
    if ($compile.ExitCode -ne 0) { $report.status = 'COMPILE_FAILED'; Write-Output $compileLog; throw "Compile failed: $output" }
    Add-Type -Path (Join-Path $core 'Mono.Cecil.dll')
    function Get-Constant($Instruction) {
        if ($Instruction.OpCode.Code.ToString() -eq 'Ldc_I4') { return [int]$Instruction.Operand }
        if ($Instruction.OpCode.Code.ToString() -eq 'Ldc_I4_S') { return [int]$Instruction.Operand }
        if ($Instruction.OpCode.Code.ToString() -match '^Ldc_I4_([0-8])$') { return [int]$Matches[1] }
        if ($Instruction.OpCode.Code.ToString() -eq 'Ldc_I4_M1') { return -1 }
        return $null
    }
    function Get-RewardLayout($Assembly, [string]$StateName, [string]$ScorePattern) {
        $roomType = @($Assembly.MainModule.Types | Where-Object Name -ceq 'ArtfulDodgerRoomController')
        if ($roomType.Count -ne 1) { throw 'Room type not unique.' }
        $iterator = @($roomType[0].NestedTypes | Where-Object { $_.Name -like '*HandleReward*' })
        if ($iterator.Count -ne 1) { throw 'Reward iterator not unique.' }
        $stateField = @($iterator[0].Fields | Where-Object Name -ceq $StateName)
        $scoreField = @($iterator[0].Fields | Where-Object { $_.Name -cmatch $ScorePattern })
        if ($stateField.Count -ne 1 -or $scoreField.Count -ne 1) { throw 'Iterator field contract changed.' }
        $move = @($iterator[0].Methods | Where-Object Name -ceq 'MoveNext')[0]
        $switches = @($move.Body.Instructions | Where-Object { $_.OpCode.Code.ToString() -eq 'Switch' })
        if ($switches.Count -eq 0 -or $switches[0].Operand.Count -ne 4) { throw 'Iterator entry switch no longer has states 0/1/2/3.' }
        $states = [ordered]@{}
        foreach ($instruction in $move.Body.Instructions) {
            if ($instruction.OpCode.Code.ToString() -ne 'Stfld' -or $instruction.Operand.Name -cne $StateName) { continue }
            $number = Get-Constant $instruction.Previous
            if ($null -eq $number -or $number -lt 1) { continue }
            $cursor = $instruction.Previous
            $current = $null
            for ($distance = 0; $distance -lt 20 -and $null -ne $cursor; $distance++) {
                if ($cursor.OpCode.Code.ToString() -eq 'Stfld' -and $cursor.Operand.Name -match '(current|2__current)$') {
                    $current = $cursor.Previous; break
                }
                $cursor = $cursor.Previous
            }
            if ($null -eq $current) { throw "Missing yield value for state $number" }
            $yieldKind = if ($current.OpCode.Code.ToString() -eq 'Ldnull') { 'null' }
                elseif ($current.OpCode.Code.ToString() -eq 'Newobj' -and $current.Operand.DeclaringType.Name -eq 'WaitForSeconds' -and
                    $current.Previous.OpCode.Code.ToString() -eq 'Ldc_R4' -and [float]$current.Previous.Operand -eq 0.25) { 'WaitForSeconds(0.25)' }
                else { throw "Unexpected yield value for state $number" }
            if ($states.Contains([string]$number)) { throw "Duplicate yield state $number" }
            $states[[string]$number] = $yieldKind
        }
        if ($states.Count -ne 3 -or $states['1'] -ne 'WaitForSeconds(0.25)' -or $states['2'] -ne 'null' -or
            $states['3'] -ne 'WaitForSeconds(0.25)') { throw 'Native/csc yield states differ; adaptation forbidden.' }
        return @{ state = $stateField[0]; score = $scoreField[0]; yields = $states; iterator = $iterator[0].FullName }
    }
    $compiled = $null
    $nativeAssembly = $null
    try {
        $compiled = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($exe)
        $nativeAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'))
        $nativeLayout = Get-RewardLayout $nativeAssembly '$PC' '^<numBroken>__0$'
        $compiledLayout = Get-RewardLayout $compiled '<>1__state' '^<numBroken>5__\d+$'
        $waitingFields = @()
        foreach ($assembly in @($nativeAssembly, $compiled)) {
            $gunType = @($assembly.MainModule.Types | Where-Object Name -ceq 'ArtfulDodgerGunController')[0]
            $waitingType = @($gunType.NestedTypes | Where-Object Name -like '*HandleDelayedReward*')
            if ($waitingType.Count -ne 1) { throw 'Waiting iterator is not unique.' }
            $pattern = if ($assembly -eq $nativeAssembly) { '^<elapsed>__0$' } else { '^<elapsed>5__\d+$' }
            $elapsed = @($waitingType[0].Fields | Where-Object { $_.Name -cmatch $pattern })
            if ($elapsed.Count -ne 1 -or $elapsed[0].FieldType.FullName -ne 'System.Single') {
                throw 'Waiting elapsed-field contract changed.'
            }
            $move = @($waitingType[0].Methods | Where-Object Name -ceq 'MoveNext')[0]
            $initializations = @($move.Body.Instructions | Where-Object {
                $_.OpCode.Code.ToString() -eq 'Stfld' -and $_.Operand.Name -ceq $elapsed[0].Name -and
                $_.Previous.OpCode.Code.ToString() -eq 'Ldc_R4' -and [float]$_.Previous.Operand -eq 5
            })
            if ($initializations.Count -ne 1) { throw 'Waiting five-second initialization changed.' }
            $waitingFields += $elapsed[0]
        }
        $report.iteratorAdaptation = [ordered]@{
            nativeIterator = $nativeLayout.iterator
            compiledIterator = $compiledLayout.iterator
            stateFrom = $compiledLayout.state.Name
            stateTo = '$PC'
            scoreFrom = $compiledLayout.score.Name
            scoreTo = '<numBroken>__0'
            waitingFrom = $waitingFields[1].Name
            waitingTo = '<elapsed>__0'
            nativeYields = $nativeLayout.yields
            compiledYields = $compiledLayout.yields
            modifiedBusinessIL = $false
            disposeEquivalent = $false
            runtimeContractExecuted = -not [bool]$CompileOnly
        }
        $compiledLayout.state.Name = '$PC'
        $compiledLayout.score.Name = '<numBroken>__0'
        $waitingFields[1].Name = '<elapsed>__0'
        $adapted = Join-Path $output 'adapted.exe'
        $scratch.Add($adapted)
        $compiled.Write($adapted)
    } finally {
        if ($null -ne $compiled) { $compiled.Dispose() }
        if ($null -ne $nativeAssembly) { $nativeAssembly.Dispose() }
    }
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($adapted)) -ine $output -or
        [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($exe)) -ine $output) { throw 'Adaptation target outside owned output.' }
    Move-Item -LiteralPath $adapted -Destination $exe -Force
    if ($CompileOnly) {
        $report.status = 'COMPILED'
    } else {
    $test = Start-Process -FilePath $exe -ArgumentList @($Case, $PaymentOrder) -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test)
    $test.WaitForExit()
    $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, '(?m)^NPC-WINCHESTER cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw 'Behavior summary missing.' }
    $report.cases = [int]$summary.Groups[1].Value
    $report.checks = [int]$summary.Groups[2].Value
    $report.failures = [int]$summary.Groups[3].Value
    $report.errors = [int]$summary.Groups[4].Value
    $report.status = if ($report.errors -ne 0 -or $test.ExitCode -notin @(0, 1)) { 'ERROR' }
        elseif ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS' } else { 'FAIL' }
    if ($Mutation -ne 'none') {
        $expected = switch ($Mutation) {
            'payment-record-lost' { 'payment-record-created|payment-real-transpiler-created-record' }
            'paid-replay' { 'paid-replay-no-debit' }
            'gun-ammo-lost' { 'playing-ammo-restored-two' }
            'targets-lost' { 'target-identity-motion-visibility-' }
            'target-order-unstable' { 'placed-identity-before-restore|target-identity-motion-visibility-' }
            'reward-repeat' { 'reward-played-final-once|reward-event-exactly-once|reward-ace-and-flag-once' }
            'terminal-reentry' { 'mode-complete-restores-outro|terminal-event-does-not-reenter-' }
            'teleport-replay' { 'mode-complete-disables-teleport-before-entry' }
            'shot-capture-lost' { 'cross-process-waiting-recreates-live-last-projectile' }
            'shot-count-duplicate' { 'shot-three-live-tracked-once|shot-codec-fields-roundtrip' }
            'shot-wait-duplicate' { 'waiting-remaining-preserved-on-restore' }
            'cross-process-wait-skipped' { 'cross-process-waiting-does-not-settle-early' }
            'cross-process-recreate-skipped' { 'cross-process-playing-recreates-both' }
            'wait-both-required' { 'review-wait-destroyed-exits|review-wait-timeout-exits' }
            'last-capture-lost' { 'review-playing-last-captured' }
            'last-binding-lost' { 'review-playing-leave-keeps-live-last' }
            'projectile-start-late' { 'review-start-speed-preserved|review-start-bounces-preserved' }
            'live-state-zeroed' { 'review-live-motion-preserved' }
        }
        $report.status = if ($report.status -eq 'FAIL' -and
            $log -match "(?m)^FAIL [^\r\n]*: ($expected)") { 'NEGATIVE_CONTROL_DETECTED' } else { 'NEGATIVE_CONTROL_INVALID' }
    }
    }
} catch {
    $failure = $_
    if ($report.status -eq 'NOT_RUN') { $report.status = 'ERROR' }
    $report.runnerError = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) { if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" } }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has live consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'Scratch is directory.' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $report.cleanup = 'SCRATCH_REMOVED_EVIDENCE_KEPT'
        $report.retainedEvidence = @('compile.log', 'compile.err.log', 'run.log', 'run.err.log') |
            ForEach-Object { FileState $output $_ } |
            Where-Object { $_.exists }
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    $evidence = ($report.retainedEvidence | ForEach-Object { $_.path }) -join ','
    Write-Output "NPC_WINCHESTER_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup) evidence=$evidence"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -eq 'ERROR') { exit 2 }
if ($report.status -notin @('PASS', 'COMPILED', 'NEGATIVE_CONTROL_DETECTED')) { exit 1 }
