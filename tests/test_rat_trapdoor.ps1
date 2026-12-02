#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$DecompiledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'dirty-not-cleared', 'drop-client-dig', 'skip-client-open', 'local-cluster-origin', 'replayed-explosion-reported', 'skip-journal-resume', 'journal-any-room')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerRatTrapdoor.cs')) { $SourceDirectory = Join-Path $SourceDirectory 'src' }
if (-not $DecompiledDirectory) { $DecompiledDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'Output must be a fresh direct TEMP child.' }
function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $cursor" }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Read-Type([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($types.Count -ne 1) { throw "Native type missing or ambiguous: $Path $Name" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Source member missing or ambiguous: $Name" }
    return $members[0]
}
$nativeMethods = [ordered]@{
    ResourcefulRatMinesHiddenTrapdoor = @('UpdatePlayerPositions', 'CalcAvgRevealedness', 'SoftUpdateRadius', 'UpdateGoopedCells',
        'GraduallyReveal', 'UpdatePlayerDustups', 'LateUpdate', 'OnBlank', 'OnNearbyExplosion', 'Open', 'AssignPitfallRoom',
        'HandleFlaggingCells', 'HandleFlightCollider')
    Dungeon = @('AddRuntimeRoomCluster', 'ConnectClusteredRuntimeRooms')
    InteractableLock = @('Interact')
}
$generated = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dungeonator;
using UnityEngine;
using Object = UnityEngine.Object;
'@
foreach ($name in $nativeMethods.Keys) {
    $relative = if ($name -eq 'Dungeon') { 'Dungeonator/Dungeon.cs' } else { "$name.cs" }
    $native = Read-Type (Join-Path $DecompiledDirectory $relative) $name
    if ($name -eq 'Dungeon') { $generated += "`nnamespace Dungeonator {`n" }
    $generated += "`npublic partial class $name {`n"
    if ($name -eq 'ResourcefulRatMinesHiddenTrapdoor') {
        foreach ($member in $native.Members) {
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $generated += $member.ToString() + "`n" }
        }
    }
    foreach ($method in $nativeMethods[$name]) {
        $members = @($native.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $method })
        if ($members.Count -ne 1) { throw "Native method missing or ambiguous: $name.$method" }
        $generated += '[MethodImpl(MethodImplOptions.NoInlining)] ' + $members[0].ToString() + "`n"
    }
    $generated += "}`n"
    if ($name -eq 'Dungeon') { $generated += "}`n" }
}
$explosionSource = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerPlayerExplosionDamage.cs') 'EtgMultiplayerPlugin'
$generated += "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
foreach ($name in @('PlayerExplosionSource', 'pendingPlayerExplosionSource', 'activePlayerExplosionSource',
    'CapturePlayerExplosionSource', 'PlayerExplosionIteratorPostfix', 'PlayerExplosionSourceCurrent')) {
    $members = @($explosionSource.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $name }
    })
    if ($members.Count -ne 1) { throw "Existing explosion source member missing or ambiguous: $name" }
    $generated += $members[0].ToString() + "`n"
}
$generated += "}}`n"
$eye = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerTeleporterEye.cs') 'EtgMultiplayerPlugin'
$generated += "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
foreach ($name in @('pendingTeleporterJournalPosition', 'TickTeleporterJournalPosition', 'RestoreTeleporterJournalPosition')) {
    $generated += (Read-Member $eye $name).ToString() + "`n"
}
$recovery = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerRecoveryCommit.cs') 'EtgMultiplayerPlugin'
$restoreType = Read-Member $recovery 'ClientJournalRestore'
$restoreFields = @($restoreType.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    @($_.Declaration.Variables | Where-Object {
        $_.Identifier.ValueText -in @('player', 'data', 'snapshot', 'epoch', 'floor', 'completed', 'positionPending', 'positionBeforeRoomReplay')
    }).Count -gt 0
})
$generated += 'private sealed class ClientJournalRestore {' + (($restoreFields | ForEach-Object ToString) -join "`n") + "}`n"
$restore = Read-Member $recovery 'RestoreClientJournalTransaction'
$positionBlocks = @($restore.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'restore.snapshot.floor == restore.floor'
})
if ($positionBlocks.Count -ne 1) { throw 'Journal position block missing or ambiguous.' }
$positionStatements = @($positionBlocks[0].Statement.Statements | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -in @('data', 'x') }).Count -gt 0) -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().StartsWith('data.CheckInBoundsAndValid('))
})
if ($positionStatements.Count -ne 3) { throw 'Journal geometry projection missing or ambiguous.' }
$generated += 'private void FixtureRestoreJournalPosition(ClientJournalRestore restore, PlayerController player) { if (' +
    $positionBlocks[0].Condition.ToString() + ') {' + (($positionStatements | ForEach-Object ToString) -join "`n") + "}}`n"
$commitStatements = @($restore.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -eq 'restore.completed = true;') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'restore.positionPending')
})
if ($commitStatements.Count -ne 2) { throw 'Journal successful position installation missing or ambiguous.' }
$generated += 'private void FixtureCommitJournalPosition(ClientJournalRestore restore) {' +
    (($commitStatements | ForEach-Object ToString) -join "`n") + "}}}`n"
$productFiles = @('EtgMultiplayerRatTrapdoor.cs', 'EtgMultiplayerRatTrapdoorState.cs', 'EtgMultiplayerRatTrapdoorWire.cs',
    'EtgMultiplayerScopedNativeIterator.cs', 'EtgMultiplayerPacketSlice.cs')
$mutations = @{
    'dirty-not-cleared' = @('EtgMultiplayerRatTrapdoor.cs', 'RatBlendDirty.SetValue(door, false);', ';', 'FAIL native upload clears dirty so idle digging never reuploads')
    'drop-client-dig' = @('EtgMultiplayerRatTrapdoor.cs', 'binding.Digs[pixel] = amount + __2;', ';', 'FAIL client native movement submits digging rather than only host state')
    'skip-client-open' = @('EtgMultiplayerRatTrapdoorState.cs', 'try { door.Open(); }', 'try { }', 'FAIL authoritative open replays the complete native three-room creation')
    'local-cluster-origin' = @('EtgMultiplayerRatTrapdoorState.cs', 'ratTrapdoorReplay = state;', 'ratTrapdoorReplay = new RatTrapdoorMessage { TargetX = GameManager.Instance.Dungeon.data.Width + 6 };', 'FAIL runtime cluster uses the host origin even with wider client dungeon data')
    'replayed-explosion-reported' = @('EtgMultiplayerRatTrapdoor.cs', 'if (!plugin.PlayerExplosionSourceCurrent(activePlayerExplosionSource)) return false;', ';', 'FAIL replayed host explosion never emits a new trapdoor request')
    'skip-journal-resume' = @('EtgMultiplayerRatTrapdoor.cs', 'plugin.StartCoroutine(plugin.RestoreTeleporterJournalPosition(restore));', ';', 'FAIL rebuilt rat room resumes the actual pending journal position')
    'journal-any-room' = @('EtgMultiplayerRatTrapdoor.cs', '__result.Contains(data[journalCell].parentRoom)', 'true', 'FAIL rat cluster leaves another runtime room journal pending')
}
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$executable = Join-Path $output 'RatTrapdoorTests.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')
$scratch = @($executable) + @($dependencies | ForEach-Object { Join-Path $output $_ })
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1268; negativeControl = $NegativeControl
    sourceDirectory = $SourceDirectory; decompiledDirectory = [IO.Path]::GetFullPath($DecompiledDirectory)
    compileSuccess = $false; testExit = $null; cleanup = 'NOT_RUN'; window = 'NOT_USED'
    expectedFailure = if ($NegativeControl -eq 'none') { $null } else { $mutations[$NegativeControl][3] }
    nativeMethods = $nativeMethods; nativeUnityExecution = $false; realHarmony = $true
    recoveryBoundary = 'The original journal geometry branch and successful pending installation statements are AST projections; complete TickTeleporterJournalPosition and RestoreTeleporterJournalPosition execute unchanged. Tests begin with an owned pending transaction and verify actual warp endpoint, target room, cleared pending reference, persistence endpoint and delayed owner/movement cancellation after real native three-room creation. Transaction admission, inventory, recovery handshake and persistence IO are not executed. Room floor stamping, player warp and coroutine scheduling are explicit endpoints; the 0.25-second yield is inspected and manually resumed. This does not accept complete reconnect or wall-clock timing.'
    explosionBoundary = 'Client reports require the existing PlayerExplosionSourceCurrent(activePlayerExplosionSource). The fixture extracts the actual capture/current/iterator factory methods and compiles ScopedNativeIterator unchanged. A yielding callback endpoint verifies source lifetime and report filtering; full Exploder and Rocket landing are statically traced, not executed by this fixture. Unattributed client callbacks do not add reveal; host native explosions still run normally.'
    boundary = 'Complete listed native methods are extracted at execution, including LateUpdate/SoftUpdateRadius/Open/AddRuntimeRoomCluster/Interact. Only NoInlining attributes are added; Roslyn compiles the native ref locals without rewriting business branches. Product hooks execute through the actual installer. Room array allocation, three authored prototypes and exits, pitfall assignments and native key branches run. Tilemap rendering, room decoration/population, facewall callback, pathfinder, minimap, input, texture upload, coroutine wait and animation are endpoints. Waits are stepped manually, not timed. DoorLock synchronization is outside this fixture; native NORMAL and personal bitten-key consumption are checked separately from state replay. Network is explicit packet delivery: shared ingress/ACK/retry/queue/envelope and real Steam are not executed, so packet loss recovery and floor isolation still require integration checks. Chunk reorder/duplicate and late binding recovery run through the product mirror. Repeated snapshots and delta masks use byte precision for rendering while host reveal threshold retains native floats. No Unity, multi-process play, frame-rate or pixel acceptance.'
}
try {
    foreach ($dependency in $dependencies) { Copy-Item -LiteralPath (Join-Path $GameDirectory "BepInEx/core/$dependency") -Destination $output }
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($generated))
    foreach ($name in $productFiles) {
        $text = [IO.File]::ReadAllText((Join-Path $SourceDirectory $name))
        if ($NegativeControl -ne 'none' -and $name -eq $mutations[$NegativeControl][0]) {
            $before = $mutations[$NegativeControl][1]
            if ([regex]::Matches($text, [regex]::Escape($before)).Count -ne 1) { throw 'Mutation target missing or ambiguous.' }
            $text = $text.Replace($before, $mutations[$NegativeControl][2])
        }
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text))
    }
    foreach ($name in @('RatTrapdoorTests.cs', 'RatTrapdoorNativeStubs.cs')) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($reference in @((Join-Path $framework 'mscorlib.dll'), (Join-Path $framework 'System.dll'),
        (Join-Path $framework 'System.Core.dll'), (Join-Path $output '0Harmony.dll'))) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($reference))
    }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RatTrapdoorTests', $trees, $references, $options)
    $stream = [IO.File]::Create($executable)
    try { $emitted = $compilation.Emit($stream, $null, $null, $null, $null, $null, [Threading.CancellationToken]::None) }
    finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $output 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object ToString))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Native fixture compilation failed; see compile.log.' }
    $lines = [string[]]@(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $output 'test.log'), $lines)
    $lines | Write-Output
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0) { throw 'Native fixture failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $result.expectedFailureMatched = $result.failures.Count -eq 1 -and $result.failures[0] -ceq $result.expectedFailure
        if ($result.testExit -ne 1 -or -not $result.expectedFailureMatched) { throw "Negative control missed expected failure: $($result.expectedFailure)" }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
}
catch { $result.status = 'FAIL'; $result.failure = $_.Exception.Message; throw }
finally {
    try {
        Assert-NoReparseAncestors $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch escaped output.' }
            Assert-NoReparseAncestors $path
            if ((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner)) { throw 'Scratch ownership/type changed.' }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally { $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
}
