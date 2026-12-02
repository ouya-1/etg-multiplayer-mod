param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$SourceRevision = '',
    [ValidateSet('All', 'client-start-remote-host', 'boss-first-last-knight', 'host-start-late-client',
        'inactive-reset-stale', 'timeout-duplicates', 'admission-boundaries', 'conversation-skip-both-hooks',
        'conversation-readiness-timeout', 'boss-assembly-entry', 'remote-first-speech')][string]$Case = 'All',
    [switch]$IncludeMutations,
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_NO_PROFILE_REQUIRED' }
if ($IncludeMutations -and $Case -ne 'All') { throw 'MUTATIONS_REQUIRE_ALL_CASES' }
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/') } else {
    Join-Path $tempRoot ('etgm-npc-blockner-run-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    [IO.Path]::GetFileName($output) -notlike 'etgm-npc-blockner-run-*') { throw 'OUTPUT_MUST_BE_DEDICATED_TEMP_CHILD' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($cursor = [IO.Path]::GetFullPath($Path); $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_ANCESTOR: $cursor"
        }
    }
}
Assert-NoReparse $output
$revision = ''
$sourceHead = @(& git -C $project rev-parse --verify HEAD)
if ($LASTEXITCODE -ne 0) { throw 'SOURCE_HEAD_MISSING' }
if ($SourceRevision) {
    $resolved = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_MISSING: $SourceRevision" }
    $revision = ($resolved -join '').Trim()
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$fixtures = @('NpcBlocknerFixture.cs', 'NpcBlocknerTests.cs')
foreach ($inputPath in (@($compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($fixtures | ForEach-Object { Join-Path $PSScriptRoot $_ }))) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "INPUT_MISSING: $inputPath" }
}
foreach ($parser in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $parser) }
$sources = @{}
$scratch = [Collections.Generic.List[string]]::new()
$ownedProcesses = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'; sourceDirectory = $project; sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    sourceHead = ($sourceHead -join '').Trim()
    fixtureDirectory = $PSScriptRoot; gameDirectory = $game; decompiledRoot = $nativeRoot; outputDirectory = $output
    selectedCase = $Case; includeMutations = $IncludeMutations.IsPresent; cleanup = 'NOT_RUN'
    cases = [Collections.Generic.List[object]]::new(); mutations = [Collections.Generic.List[object]]::new()
    members = [Collections.Generic.List[object]]::new(); realHarmony = $true; nativeUnity = $false; nativePlayMaker = $false
    window = 'NOT_USED'
    boundaries = @(
        'Whole Blockner partial and wire plus real Environment ledger/admission/queue/ACK/retry members execute.'
        'Complete conversation-lock partial installs alongside the real Blockner hook installer in actual HarmonyX. Native TalkingPlayer/HasPlayerLocked properties and OverridableBool execute; admission and UI rendering are modeled.'
        'Environment receive executes its exact prefix through Blockner; tick executes through the scene-readiness gate, then retains the original gated host queue, snapshot timer and client retry call. Unrelated world ticks are omitted. No fixture step calls retry directly.'
        'The terminal lookup uses the real kind/destroyed/revision fields, not chest objects. Referenced rat/crest wires and chest/hanging constants come from product. Unrelated request/state adapters throw; their gameplay is not tested.'
        'Big Shotgun kind is extracted from product when referenced; request/completion adapters throw if invoked. Unrelated tutorial tick is a no-op. Neither feature is tested here.'
        'Real BossAssembly admission members and the original PlayerEnter Harmony patch execute with native PlayerEnter/GetRoomName. OnEntered room/position assignment, room exits and door geometry are models; boarding/intro/door animation is not executed.'
        'Remote greeting uses the exact NativeRoomEntered.Invoke statement, native OnEntered event block, native TalkDoerLite.Start subscription and full PlayerEnteredRoom. Remote occupancy resolution, entry scope/physics, other OnEntered work and text rendering are substitutes; no physics-ready claim is made.'
        'EnvironmentSceneReady, NativeFloorReady, NativePlayerInputReady, FloorAlreadyStandsHere, IsHostOrClientLoading and ReadinessPolicy execute real product code with native CurrentInputState. Destination identity details beyond the scene name are a boundary substitute.'
        'Complete native Start/StopPathMoving, Ensure, Begin/EndConversation, SpawnEnemies, BecomeHostile, EndHositlity, Room, BecomeGhost, SetMode, SetBoolValue, Wait, Delay, RestartWhenFinished, PreloadBossBar and SetNpcVisibility classes execute under real Harmony.'
        'Native Room reinforcement event/layer, DeregisterEnemy, ProcessRoomEvents, GetComponentsInRoom and full ResetPredefinedRoomLikeDarkSouls execute. FindObjectsOfType excludes inactive objects in the Unity model. Native OnDarkSoulsReset fires before that query; GunSoul room transpiler and network plan replay are not installed.'
        'Native HandleRewards and real BossFlag transpiler/wrapper execute. ForceDeath contains only its exact HandleRewards statement and parent-room deregistration block; corpse/loot/boss VFX and the rest of ForceDeath are not executed.'
        'Named FSM model follows audited ManfredRival transitions and sequential wait. It does not use real PlayMaker runtime; DialogueBox input/timing and ManfredKnightsSpawned SendMessage are explicit substitutes; animation-only actions and the legacy missing SetFsmString target are omitted.'
        'Native editor attributes are removed, methods/accessors marked NoInlining, mixed named arguments reduced to positional calls and OverridableBool.Value rendered as an equivalent C#5 getter.'
        'World routing and enemy definitions use in-memory handoffs; no real envelope/session/Steam/UDP, enemy AI, native damage, UI rendering or saved-run recovery. Unity null/frame-end Destroy and room activation are explicit models.'
        'No case writes Blockner Phase/BossDead/RoomCleared/Rewarded to construct start or success. Missing pre-feature partial is infrastructure ERROR, not baseline behavior red.'
    )
}
function Read-Product([string]$Relative) {
    if ($sources.ContainsKey($Relative)) { return $sources[$Relative] }
    $text = if ($revision) {
        $lines = @(& git -C $project show "${revision}:${Relative}")
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_FILE_MISSING: $Relative" }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $project $Relative)) }
    $sources[$Relative] = $text.Replace("`r`n", "`n")
    return $sources[$Relative]
}
function Parse-Text([string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq 'Error').Count) { throw 'INPUT_SYNTAX_ERROR' }
    return $tree
}
function Members([string]$Relative, [string[]]$Names, [string]$Class = 'EtgMultiplayerPlugin') {
    $tree = Parse-Text (Read-Product $Relative)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
    })
    if ($classes.Count -ne 1) { throw "CLASS_NOT_UNIQUE: $Relative $Class" }
    $pieces = [Collections.Generic.List[string]]::new()
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $Relative $name" }
        if ($seen.Add($nodes[0].SpanStart)) { $pieces.Add($nodes[0].ToString()) }
        $report.members.Add([pscustomobject]@{file=$Relative; member=$name; line=$tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1})
    }
    return $pieces -join "`n"
}
function Native-Node([string]$Relative, [string]$Name, [string]$Kind = 'MethodDeclarationSyntax') {
    $tree = Parse-Text ([IO.File]::ReadAllText((Join-Path $nativeRoot $Relative)))
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_.GetType().Name -ceq $Kind -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "NATIVE_NOT_UNIQUE: $Relative $Name" }
    $report.members.Add([pscustomobject]@{file=$Relative; member=$Name; native=$true; line=$tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1})
    return $nodes[0]
}
function Native-Text($Node) {
    $text = $Node.ToString()
    $attributes = @($Node.DescendantNodesAndSelf() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AttributeListSyntax] })
    foreach ($attribute in ($attributes | Sort-Object SpanStart -Descending)) {
        $text = $text.Remove($attribute.SpanStart - $Node.SpanStart, $attribute.Span.Length)
    }
    $text = $text.Replace("`r`n", "`n")
    return [regex]::Replace($text, '(?m)^(\s*)(public|private|protected)(\s+(?:override\s+|virtual\s+|static\s+)?)([^\r\n]+\([^;\r\n]*\))\s*$',
        '$1[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + "`n" + '$1$2$3$4')
}
function Product-Prefix([string]$Name, [string]$Before, [string]$NewName) {
    $text = Members 'src/EtgMultiplayerEnvironment.cs' @($Name)
    $offset = $text.IndexOf($Before, [StringComparison]::Ordinal)
    if ($offset -lt 0) { throw "PREFIX_END_MISSING: $Name" }
    return $text.Substring(0, $offset).Replace($Name + '(', $NewName + '(') + "`n}"
}
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    if (-not $scratch.Contains($path)) { $scratch.Add($path) }
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Wait-Owned([Diagnostics.Process]$Process) {
    while (-not $Process.WaitForExit(1000)) { }
    $Process.WaitForExit()
    return $Process.ExitCode
}
function Run-Variant([string]$Name, [string]$Npc, [string]$Product, [string]$Native, [string]$Conversation, [string]$SelectedCase = $Case) {
    $null = Write-Scratch 'NpcBlocknerProduct.cs' $Npc
    $null = Write-Scratch 'ProductMembers.cs' $Product
    $null = Write-Scratch 'NativeMembers.cs' $Native
    $null = Write-Scratch 'NpcConversationLocks.cs' $Conversation
    $executable = Join-Path $output ($Name + '.exe'); $scratch.Add($executable)
    $entry = [ordered]@{name=$Name; selectedCase=$SelectedCase; compileExit=$null; testExit=$null; compilerErrors=$null; compilerWarnings=$null;
        cases=$null; checks=$null; failures=$null; errors=$null}
    $report.cases.Add($entry)
    $files = @('NpcBlocknerProduct.cs', 'ProductMembers.cs', 'NativeMembers.cs', 'NpcBlocknerWire.cs',
        'TransactionLedger.cs', 'ReadinessPolicy.cs', 'NpcConversationLocks.cs', 'NpcBlocknerFixture.cs', 'NpcBlocknerTests.cs') + $wireInputs
    $compileArgs = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:EtgMultiplayer.EtgMultiplayerPlugin', '/r:System.dll', '/r:System.Core.dll',
        ('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')), ('/out:"{0}"' -f $executable)) +
        @($files | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
    $compile = Start-Process -FilePath $compiler -ArgumentList $compileArgs -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output "$Name-compile.log") -RedirectStandardError (Join-Path $output "$Name-compile.err.log")
    $ownedProcesses.Add($compile); $entry.compileExit = Wait-Owned $compile
    $compileText = [IO.File]::ReadAllText((Join-Path $output "$Name-compile.log")) + [IO.File]::ReadAllText((Join-Path $output "$Name-compile.err.log"))
    $entry.compilerErrors = [regex]::Matches($compileText, '\berror CS\d+').Count
    $entry.compilerWarnings = [regex]::Matches($compileText, '\bwarning CS\d+').Count
    if ($entry.compileExit -ne 0) { Write-Host $compileText; throw "COMPILE_BLOCKED: $Name $output" }
    $process = Start-Process -FilePath $executable -ArgumentList @($SelectedCase) -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output "$Name.log") -RedirectStandardError (Join-Path $output "$Name.err.log")
    $ownedProcesses.Add($process); $entry.testExit = Wait-Owned $process
    $log = [IO.File]::ReadAllText((Join-Path $output "$Name.log")); Write-Host $log
    $summary = [regex]::Match($log, '(?m)^NPC-BLOCKNER cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw "SUMMARY_MISSING: $Name" }
    $entry.cases = [int]$summary.Groups[1].Value; $entry.checks = [int]$summary.Groups[2].Value
    $entry.failures = [int]$summary.Groups[3].Value; $entry.errors = [int]$summary.Groups[4].Value
    if ($entry.errors -ne 0 -or $entry.testExit -notin @(0, 1)) { throw "RUNTIME_BLOCKED: $Name" }
    return [pscustomobject]@{result=$entry; log=$log}
}
$failure = $null
Write-Output "NPC_BLOCKNER_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    foreach ($dependency in $dependencies) {
        $path = Join-Path $output $dependency; $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $path
    }
    foreach ($fixture in $fixtures) { $null = Write-Scratch $fixture ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $fixture))) }
    $npc = Read-Product 'src/EtgMultiplayerNpcBlockner.cs'
    $conversation = Read-Product 'src/EtgMultiplayerNpcConversationLocks.cs'
    $blocknerWire = Read-Product 'src/EtgMultiplayerNpcBlocknerWire.cs'
    $null = Write-Scratch 'NpcBlocknerWire.cs' $blocknerWire
    $null = Write-Scratch 'TransactionLedger.cs' (Read-Product 'src/EtgMultiplayerTransactionLedger.cs')
    $null = Write-Scratch 'ReadinessPolicy.cs' (Read-Product 'src/EtgMultiplayerReadinessPolicy.cs')
    $environment = Read-Product 'src/EtgMultiplayerEnvironment.cs'
    $wires = [ordered]@{ CrestOfferingFrame='CrestOfferingWire'; CrestDoorWire='CrestWire';
        RatTrapdoorWire='RatTrapdoorWire'; RatMazeWire='RatMazeWire'; RatBossRoomWire='RatBossRoomsWire' }
    $wireInputs = @(foreach ($type in $wires.Keys) {
        if ($environment.Contains($type)) {
            $name = 'EtgMultiplayer' + $wires[$type] + '.cs'
            $null = Write-Scratch $name (Read-Product "src/$name")
            $name
        }
    })
    if ($blocknerWire.Contains('PacketSlice')) {
        $name = 'EtgMultiplayerPacketSlice.cs'
        $null = Write-Scratch $name (Read-Product "src/$name")
        $wireInputs += $name
    }
    $environmentNames = @(
        'MsgEnvironmentState','EnvironmentPacketSize','EnvironmentMinor','EnvironmentMajor','EnvironmentObject','EnvironmentChest',
        'EnvironmentTrap','EnvironmentTableSpawn','EnvironmentDamaged','EnvironmentFlipRequest','EnvironmentTrapRequest',
        'EnvironmentFlipDirectionOffset','environmentStates','ClientEnvironmentRequest','pendingEnvironmentRequests',
        'environmentRequestCounter','EnvironmentRequestRetryInterval','EnvironmentSendRatePerSecond','EnvironmentSendBurst',
        'environmentSendTokens','environmentSendTokenAt','pendingEnvironmentSends','PendingEnvironmentSendsCapacity',
        'environmentSendsPaced','EnvironmentRequestTotalTimeout','environmentRequestRetries','environmentRequestExpired',
        'environmentRequestAcks','environmentRequestUnknown','PendingEnvironmentRequest','HostEnvironmentQueue',
        'pendingHostEnvironmentRequests','pendingHostEnvironmentCount','pendingHostEnvironmentCursor','PendingHostRequestCapacity',
        'PendingHostRequestPerConnection','HostEnvironmentRequestsPerFrame','environmentRequestsDeferred','environmentRequestDuplicates',
        'environmentAcksSent','environmentQueueRejects','environmentTerminalAtAdmission','environmentRequestsStale',
        'MsgEnvironmentAck','EnvironmentAckApplied','EnvironmentAckTerminal','EnvironmentAckUnknown','EnvironmentAckBusy',
        'TickHostEnvironmentRequests','HandleEnvironmentRequest','HostEnvironmentQueueFor','SendEnvironmentAck',
        'IsTerminalEnvironmentRequest','DispatchEnvironmentRequest','RefillEnvironmentSendTokens','RegisterEnvironmentRequest','BuildEnvironmentRequestPacket',
        'TickEnvironmentSends','HandleEnvironmentAck','EnvironmentRequestWait','EnvironmentRequestResend','EnvironmentRequestExpire',
        'ClassifyEnvironmentRequest','TickEnvironmentRequests','EnvironmentSceneReady')
    $product = [Collections.Generic.List[string]]::new()
    $product.Add('using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using UnityEngine; using Dungeonator; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $product.Add('private sealed class EnvironmentState {')
    $product.Add((Members 'src/EtgMultiplayerEnvironment.cs' @('kind','destroyed','revision') 'EnvironmentState'))
    $product.Add('}')
    $product.Add((Members 'src/EtgMultiplayerEnvironment.cs' $environmentNames))
    if ($environment.Contains('EnvironmentHangingRequest')) {
        $product.Add((Members 'src/EtgMultiplayerHangingInteraction.cs' @('EnvironmentHangingRequest')))
    }
    if ($environment.Contains('BossRewardChestPacketSize')) {
        $product.Add((Members 'src/EtgMultiplayerBossRewardChest.cs' @('BossRewardChestPacketSize')))
    }
    if ($environment.Contains('CrestOfferingFrame')) {
        $product.Add((Members 'src/EtgMultiplayerCrestOffering.cs' @('crestOfferings')))
    }
    if ($environment.Contains('BigShotgunEnvironmentKind')) {
        $product.Add((Members 'src/EtgMultiplayerBigShotgun.cs' @('BigShotgunEnvironmentKind')))
    }
    $product.Add((Members 'src/EtgMultiplayerMod.cs' @('Magic','MaxPeers','EnemyIdForActor')))
    $product.Add((Members 'src/EtgMultiplayerIdentity.cs' @('ProtocolRevision')))
    $product.Add((Members 'src/EtgMultiplayerRooms.cs' @('NetworkRoomKey','NativeRoomEntered')))
    $remoteEntry = Parse-Text ('class Scope {' + (Members 'src/EtgMultiplayerRoomEntryScope.cs' @('InvokeRemoteRoomEntered')) + '}')
    $remoteCall = @($remoteEntry.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.ToString() -ceq 'NativeRoomEntered.Invoke(room, new object[] { player });'
    })
    if ($remoteCall.Count -ne 1) { throw 'REMOTE_ROOM_EVENT_CALL_CHANGED' }
    $product.Add('private void FixtureRemoteRoomEntered(RoomHandler room, PlayerController player) { room.FixtureRemoteEntry = true; try {' +
        $remoteCall[0].ToString() + '} finally { room.FixtureRemoteEntry = false; }}')
    $product.Add((Members 'src/EtgMultiplayerBossFlagProgress.cs' @('sharedBossFlags','BossFlagProgressTranspiler','SetSharedBossFlag')))
    $product.Add((Members 'src/EtgMultiplayerFloors.cs' @('FloorAlreadyStandsHere','NativeFloorReady')))
    $product.Add((Members 'src/EtgMultiplayerReconnect.cs' @('NativePlayerInputReady','PlayerHasOnlyInputOverride')))
    $product.Add((Members 'src/EtgMultiplayerLayoutBarrier.cs' @('IsHostOrClientLoading')))
    $product.Add((Members 'src/EtgMultiplayerBossAssembly.cs' @('BossAssembly','bossAssemblies','GetBossAssembly',
        'BossAssemblyHolding','BossRoomEntryPrefix','BossAssemblyDoorPrefix','ClientBossDoorProximityHeld')))
    $bossHooks = Parse-Text ('class Scope {' + (Members 'src/EtgMultiplayerBossAssembly.cs' @('InstallBossAssemblyHooks')) + '}')
    $entryPatch = @($bossHooks.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.ToString().Contains('typeof(RoomHandler).GetMethod("PlayerEnter")')
    })
    if ($entryPatch.Count -ne 1) { throw 'BOSS_ENTRY_PATCH_CHANGED' }
    $product.Add('private void FixtureInstallBossEntry(Harmony harmony) { Type hooks = typeof(EtgMultiplayerPlugin); ' + $entryPatch[0].ToString() + '}')
    $product.Add((Product-Prefix 'HandleEnvironmentState' 'if (packet[25] == EnvironmentSellPit)' 'FixtureEnvironmentReceive'))
    $tickTree = Parse-Text ('class Scope {' + (Members 'src/EtgMultiplayerEnvironment.cs' @('TickEnvironment')) + '}')
    $tickMethod = @($tickTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })[0]
    $worldGate = @($tickMethod.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!sessionStarted || !EnvironmentSceneReady()'
    })
    if ($worldGate.Count -ne 1) { throw 'ENVIRONMENT_TICK_GATE_CHANGED' }
    $environmentTick = $tickMethod.ToString().Substring(0, $worldGate[0].Span.End - $tickMethod.SpanStart).Replace('TickEnvironment(float dt)', 'FixtureEnvironmentTick(float dt = 0.2f)')
    $tickStatements = @($tickMethod.Body.Statements | Where-Object {
        $_.ToString() -ceq 'TickHostEnvironmentRequests();' -or $_.ToString().StartsWith('environmentSnapshotTimer') -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'environmentSnapshotTimer > 0f')
    } | ForEach-Object ToString)
    $clientBranch = @($tickMethod.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'IsClient' -and
        $_.Statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax]
    })
    if ($tickStatements.Count -ne 4 -or $clientBranch.Count -ne 1) { throw 'ENVIRONMENT_TICK_SCOPE_CHANGED' }
    $retryStatements = @($clientBranch[0].Statement.Statements | Where-Object {
        $_.ToString() -ceq 'TickEnvironmentRequests();' -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]
    } | ForEach-Object ToString)
    if ($retryStatements.Count -ne 2) { throw 'CLIENT_RETRY_CALLSITE_CHANGED' }
    $product.Add($environmentTick + "`nenvironmentWorldTicks++; " +
        ($tickStatements -join "`n") + 'if (' + $clientBranch[0].Condition.ToString() + ') {' + ($retryStatements -join "`n") + '}}')
    $clearText = Members 'src/EtgMultiplayerEnvironment.cs' @('ClearEnvironmentState')
    $clearTree = Parse-Text ('class Scope {' + $clearText + '}')
    $clearMethod = @($clearTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })[0]
    $clearStatements = @($clearMethod.Body.Statements | Where-Object {
        $_.ToString() -match '^(ClearNpcBlockner\(\)|pendingEnvironmentRequests\.Clear|pendingHostEnvironmentRequests\.Clear|pendingHostEnvironmentCount =|pendingHostEnvironmentCursor =|environmentRequestCounter =|pendingEnvironmentSends\.Clear)' -or
        $_.ToString().StartsWith('foreach (KeyValuePair<PeerHandle, Peer> kv in peers)')
    } | ForEach-Object ToString)
    if ($clearStatements.Count -ne 8) { throw 'CLEAR_SCOPE_CHANGED' }
    $product.Add('private void FixtureEnvironmentClear() {' + ($clearStatements -join "`n") + '}')
    $product.Add('} public static class WireProtocol {')
    $product.Add((Members 'src/EtgMultiplayerProtocol.cs' @('Magic','Revision') 'WireProtocol'))
    $product.Add('}}')
    $productText = $product -join "`n"
    $native = [Collections.Generic.List[string]]::new()
    $native.Add('using System; using System.Collections.Generic; using Dungeonator; using UnityEngine;')
    foreach ($enum in @('GungeonFlags','TrackedStats','CharacterSpecificGungeonFlags','PlayerInputState')) { $native.Add((Native-Text (Native-Node ($enum + '.cs') $enum 'EnumDeclarationSyntax'))) }
    $native.Add('public partial class PlayerController {')
    $native.Add((Native-Text (Native-Node 'PlayerController.cs' 'CurrentInputState' 'PropertyDeclarationSyntax')))
    $native.Add('}')
    $native.Add((Native-Text (Native-Node 'OverridableBool.cs' 'OverridableBool' 'ClassDeclarationSyntax')).Replace(
        'public bool Value => (m_overrides.Count <= 0) ? BaseValue : (!BaseValue);',
        'public bool Value { get { return (m_overrides.Count <= 0) ? BaseValue : (!BaseValue); } }'))
    $native.Add('public partial class TalkDoerLite {')
    foreach ($property in @('TalkingPlayer','HasPlayerLocked')) {
        $propertyText = Native-Text (Native-Node 'TalkDoerLite.cs' $property 'PropertyDeclarationSyntax')
        $native.Add(($propertyText -replace '\b(get|set)(\s*\{)', '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] $1$2'))
    }
    $native.Add((Native-Text (Native-Node 'TalkDoerLite.cs' 'PlayerEnteredRoom')))
    $talkerStart = Native-Node 'TalkDoerLite.cs' 'Start'
    $roomSubscription = @($talkerStart.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.ToString() -ceq 'm_parentRoom.Entered += PlayerEnteredRoom;'
    })
    if ($roomSubscription.Count -ne 1) { throw 'NATIVE_ROOM_SUBSCRIPTION_CHANGED' }
    $native.Add('public void FixtureSubscribeRoomEntry() {' + $roomSubscription[0].ToString() + '}')
    $native.Add('}')
    $native.Add('namespace HutongGames.PlayMaker.Actions {')
    foreach ($action in @('StartPathMoving','StopPathMoving','EnsurePlayersAreInRoomArea','BeginConversation','EndConversation',
        'SpawnEnemies','BecomeHostile','EndHositlity','Room','BecomeGhost','SetNpcVisibility','SetMode','SetBoolValue',
        'Wait','Delay','RestartWhenFinished','PreloadBossBar','BoolTest')) {
        $native.Add((Native-Text (Native-Node ('HutongGames.PlayMaker.Actions/' + $action + '.cs') $action 'ClassDeclarationSyntax')))
    }
    $native.Add('}')
    $native.Add('public partial class BraveBehaviour {')
    $native.Add((Native-Text (Native-Node 'BraveBehaviour.cs' 'SendPlaymakerEvent'))); $native.Add('}')
    $native.Add((Native-Text (Native-Node 'DwarfEventListener.cs' 'DwarfEventListener' 'ClassDeclarationSyntax')))
    $native.Add('public partial class GameManager {')
    $native.Add((Native-Text (Native-Node 'GameManager.cs' 'BroadcastRoomTalkDoerFsmEvent'))); $native.Add('}')
    $native.Add('namespace Dungeonator { public partial class RoomHandler {')
    foreach ($method in @('TriggerReinforcementLayersOnEvent','TriggerReinforcementLayer','DeregisterEnemy','ProcessRoomEvents','ResetPredefinedRoomLikeDarkSouls','GetComponentsInRoom','PlayerEnter','GetRoomName')) {
        $native.Add((Native-Text (Native-Node 'Dungeonator/RoomHandler.cs' $method)))
    }
    $entered = Native-Node 'Dungeonator/RoomHandler.cs' 'OnEntered'
    $enteredEvent = @($entered.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'this.Entered != null'
    })
    if ($enteredEvent.Count -ne 1) { throw 'NATIVE_ENTERED_EVENT_CHANGED' }
    $native.Add('private void OnEntered(PlayerController p) { PlayerEntries++; if (!FixtureRemoteEntry) {' +
        'p.CurrentRoom = this; p.transform.position = area.UnitBottomLeft + new Vector2(21, 5); }' + $enteredEvent[0].ToString() + '}')
    $native.Add('}} public partial class AIActor {')
    $native.Add((Native-Text (Native-Node 'AIActor.cs' 'HandleRewards')))
    $death = Native-Node 'AIActor.cs' 'ForceDeath'
    $rewardCall = @($death.Body.Statements | Where-Object { $_.ToString() -ceq 'HandleRewards();' })
    $deregister = @($death.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'parentRoom != null' -and
        $_.ToString().Contains('parentRoom.DeregisterEnemy(this);')
    })
    if ($rewardCall.Count -ne 1 -or $deregister.Count -ne 1) { throw 'NATIVE_DEATH_SCOPE_CHANGED' }
    $native.Add('[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] public void ForceDeath(Vector2 finalDamageDirection, bool allowCorpse = true) {' +
        $rewardCall[0].ToString() + $deregister[0].ToString() + '} }')
    $nativeText = ($native -join "`n") -replace '\b(targetVisible|permanent|removeLayer|disableDrops|manualControl):\s*', ''
    $positive = Run-Variant 'candidate' $npc $productText $nativeText $conversation
    $report.status = 'FAIL'
    if ($positive.result.testExit -eq 0 -and $positive.result.failures -eq 0) {
        $mutations = @(
            @{name='skip-host-start'; case='client-start-remote-host'; before='binding.Machine.Fsm.SetState(request.Phase == NpcBlocknerWire.Approach ? "Look Behind You" : "Teleport to Center");';
                after='GC.KeepAlive(binding);'; expected='client reaches authored approach wait'},
            @{name='drop-room-clear'; case='boss-first-last-knight'; before='binding.Machine.Fsm.Event("roomCleared");'; after='GC.KeepAlive(binding);';
                expected='last knight real room clear reaches success with remote host'},
            @{name='lose-terminal-position'; case='boss-first-last-knight'; before=': binding.EndPosition;'; after=': (Vector2)binding.Npc.transform.position;';
                expected='authoritative corpse terminal becomes npc position'},
            @{name='lose-inactive-reset'; case='inactive-reset-stale'; before='binding.PendingReset = true;'; after='binding.PendingReset = false;';
                expected='inactive real reset is replayed after activation'},
            @{name='restart-on-enable'; case='inactive-reset-stale'; before='machine.Fsm.RestartOnEnable = false;'; after='machine.Fsm.RestartOnEnable = true;';
                expected='room activation preserves fight wait without another confirmation'},
            @{name='drop-late-reward'; case='host-start-late-client'; before='if (frame.Rewarded && !GameStatsManager.Instance.GetFlag'; after='if (false && frame.Rewarded && !GameStatsManager.Instance.GetFlag';
                expected='late join receives actual reward flag once'},
            @{name='reapply-success'; case='boss-first-last-knight'; before='if (!changed) return;'; after='if (!changed && frame.Phase != NpcBlocknerWire.Won) return;';
                expected='duplicate success does not replay speech or ghost conversion'},
            @{name='accept-old-state'; case='inactive-reset-stale'; before='unchecked((int)(value.Sequence - previous.Sequence)) <= 0'; after='false';
                expected='older combat snapshot cannot undo retry'},
            @{name='ignore-run-original'; case='conversation-skip-both-hooks'; conversation=$true;
                before='if (!__runOriginal) return false;'; after='GC.KeepAlive(__runOriginal);';
                expected='remote-driven skip leaves host unassociated during delay'},
            @{name='restore-input-gated-npc-tick'; case='conversation-readiness-timeout'; product=$true;
                before='TickNpcBlockner();'; after='if (EnvironmentSceneReady()) TickNpcBlockner();';
                expected='Blockner timeout progresses through native conversation input gate'},
            @{name='drop-room-reset-subscription'; case='inactive-reset-stale';
                before='room.OnDarkSoulsReset += binding.Reset;'; after='GC.KeepAlive(binding.Reset);';
                expected='native room reset callback records inactive NPC without activating it'},
            @{name='restore-blockner-assembly-gate'; case='boss-assembly-entry'; product=$true;
                before='if (room.GetRoomName() == "ManfredsRivalRoom01") return null;'; after='GC.KeepAlive(room);';
                expected='real assembly prefix allows native entry before any Blockner confirmation'},
            @{name='drop-locked-blockner-retry'; case='conversation-readiness-timeout';
                before='if (IsClient) TickEnvironmentRequests(NpcBlocknerWire.EnvironmentKind);'; after='GC.KeepAlive(IsClient);';
                expected='actual environment tick retries dropped first Blockner request during conversation lock'},
            @{name='retry-other-kinds-while-locked'; case='conversation-readiness-timeout'; product=$true;
                before='if (onlyKind != 0 && request.packet[25] != onlyKind) continue;'; after='GC.KeepAlive(onlyKind);';
                expected='locked retry leaves other-kind in-flight requests untouched'},
            @{name='send-other-kinds-while-locked'; case='conversation-readiness-timeout'; product=$true;
                before='if (onlyKind != 0 && packet[25] != onlyKind) { index++; continue; }'; after='GC.KeepAlive(onlyKind);';
                expected='locked retry leaves other-kind paced sends queued'},
            @{name='allow-remote-first-speech'; case='remote-first-speech';
                before='success || state == "First Speech"'; after='success';
                expected='remote first greeting leaves existing host conversation and text untouched'}
        )
        if (-not $IncludeMutations) { $mutations = @() }
        foreach ($mutation in $mutations) {
            $mutationSource = if ($mutation.conversation) { $conversation } elseif ($mutation.product) { $productText } else { $npc }
            $count = [regex]::Matches($mutationSource, [regex]::Escape($mutation.before)).Count
            if ($count -ne 1) { throw "MUTATION_NOT_UNIQUE: $($mutation.name) count=$count" }
            $changed = $mutationSource.Replace($mutation.before, $mutation.after)
            $changedNpc = if ($mutation.conversation -or $mutation.product) { $npc } else { $changed }
            $changedConversation = if ($mutation.conversation) { $changed } else { $conversation }
            $changedProduct = if ($mutation.product) { $changed } else { $productText }
            $result = Run-Variant $mutation.name $changedNpc $changedProduct $nativeText $changedConversation $mutation.case
            $rejected = $result.result.testExit -eq 1 -and $result.result.failures -gt 0 -and
                $result.log.Contains('FAIL: ' + $mutation.expected)
            $report.mutations.Add([pscustomobject]@{name=$mutation.name; rejected=$rejected; expected=$mutation.expected})
            if (-not $rejected) { throw "MUTATION_NOT_BEHAVIORALLY_REJECTED: $($mutation.name)" }
        }
        $report.status = 'PASS'
    }
} catch {
    $failure = $_; $report.status = 'ERROR'; $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $ownedProcesses) { if (-not $process.HasExited) { throw "OWNED_PROCESS_RUNNING: $($process.Id)" } }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'OUTPUT_OUTSIDE_TEMP' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                $item = Get-Item -LiteralPath $path -Force
                if ($item.PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNERSHIP_CHANGED' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'; $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_BLOCKNER_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
