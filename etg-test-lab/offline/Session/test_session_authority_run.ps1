#requires -Version 7.3
# #2481. Inspect only A4 writers; A5 can migrate its disjoint group in either order.
$ErrorActionPreference = 'Stop'
$sourceRoot = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
. (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
$sourceDirs = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in Get-EtgmSourceFile $sourceRoot) { $sourceDirs.Add($file.BaseName, $file.DirectoryName) }
$src = $sourceDirs['EtgMultiplayerSessionAuthorityCore']
$authority = Get-SessionAuthorityProjection $src
# Restart now owns the coordinator; FoyerGate owns its host adapter and the run teardown.
# Keep both in the write scan so neither side can bypass the 16 authority commands.
$units = 'Floors','HostContinuation','ModSessionFloorBridge','Restart','FoyerGate'
$index = New-TestInputIndex -SourceFiles @(
    foreach ($unit in ($units + @('Mod','SessionAuthorityCore','SessionAuthorityAccess'))) {
        $src = $sourceDirs["EtgMultiplayer$unit"]
        Join-Path $src "EtgMultiplayer$unit.cs"
    }
)
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$aliases = 'sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch'
function Method($name) { (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Node }

# Inspect lvalues, including chained assignments and qualified/escaped identifiers.
# Skip other symbols, comments and RHS reads. Count references to the core too, so
# an extra command, MigrationSet or a write via a second alias cannot slip through.
$references = 0
foreach ($tree in $index.Compilation.SyntaxTrees) {
    if (([IO.Path]::GetFileNameWithoutExtension($tree.FilePath) -creplace '^EtgMultiplayer','') -cnotin $units) { continue }
    $model = $index.Compilation.GetSemanticModel($tree)
    foreach ($id in [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]($tree.GetRoot().DescendantNodes())) {
        $name = $id.Identifier.ValueText
        if ($name -ceq 'sessionAuthority') { $references++; continue }
        if ($name -cnotin $aliases) { continue }
        $lhs = $id
        if ($id.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $id.Parent.Name -eq $id) {
            $lhs = $id.Parent
        }
        while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
        $op = $lhs.Parent
        if (($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) -or
            $op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression' -or
            ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out')) {
            $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $id).Symbol
            if (!$symbol -or ($symbol.Kind.ToString() -in 'Property','Field' -and $symbol.ContainingType.ToString() -ceq $owner)) {
                throw "Direct session write: $name at $($id.GetLocation().GetLineSpan())"
            }
        }
    }
}

# Token order covers the callbacks between transitions, not just the final values.
$calls = @{}
function Check-Order($name, [string[]]$steps) {
    $body = (Method $name).Body
    $text = ($body.DescendantTokens() | ForEach-Object Text) -join ''
    $at = 0
    foreach ($step in $steps) {
        $at = $text.IndexOf($step, $at, [StringComparison]::Ordinal)
        if ($at -lt 0) { throw "$name missing or out of order: $step" }
        $at += $step.Length
    }
    if ($name -ceq 'RetireRunForFoyer' -and $text -cmatch 'ClearPeerState|ClearManualPeer|ResetLocalSessionState|wireSessionId=|wireAdmission\.(Leave|BeginHost|TryAcceptClient)\(|(peers|participants|remotePlayers)\.Clear') {
        throw 'Foyer restart must keep wire, bindings and roster'
    }
    $outer = $body
    if ($name -ceq 'BeginHostContinuation') { $outer = ($body.Statements | Where-Object { $_.Kind() -eq 'TryStatement' }).Block }
    if ($name -ceq 'ApplyRecoveryFloor') {
        $epochBlock = ($body.Statements | Where-Object { $_.Kind() -eq 'IfStatement' -and $_.Condition.ToString() -ceq 'newSession' -and $_.Else }).Statement
    }
    $calls[$name] = @(foreach ($stmt in $body.DescendantNodes()) {
        if ($stmt -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) { continue }
        $code = ($stmt.DescendantTokens() | ForEach-Object Text) -join ''
        if (!$code.StartsWith('sessionAuthority.', [StringComparison]::Ordinal)) { continue }
        $scope = $outer
        if ($name -ceq 'ApplyRecoveryFloor' -and $code -cnotlike 'sessionAuthority.PublishClientFloor(*') { $scope = $epochBlock }
        if ($stmt.Parent -ne $scope) { throw "$name changed command branch: $code" }
        $stmt.ToString()
    })
}
Check-Order StartSession @(
    'sessionFloorFollow.AdoptHostSeed(baseSeed);','sessionAuthority.InstallEpoch(NextSessionEpoch(sessionEpoch,unchecked((uint)Environment.TickCount)));',
    'EnsureWireSession();','runIdentityHello.BindGameplayRun(this);','BeginRecoveryBarrier("session-start",1);','TickRecoveryBarrier();',
    'ResetParticipantRun();','ResetFloorDescriptors();','LockOrGetFloorDifficulty(sessionEpoch,1u);',
    'sessionAuthority.ResetHostFloorCounter();','ResetSharedKeysForNewRun();','ResetBlankBossCapForNewRun();',
    'EnsureHostDeathHooks();','sessionAuthority.PublishSessionStart();','lobbyReadiness.EnterSession();',
    'sessionAuthority.ResetLocalFloor();','ResetHeartStorageSession();','DerivedSeed(hostSeed,1)')
Check-Order BeginHostContinuation @(
    'ValidateHostCheckpointAssets(checkpoint);','NextHostContinuationEpoch(checkpoint.epoch,unchecked((uint)Environment.TickCount))',
    'hostCheckpointPath=PersistHostContinuationEpoch(checkpoint,epoch);','ClearPeerState();','ClearManualPeer();',
    'sessionAuthority.InstallEpoch(epoch);','sessionFloorFollow.AdoptHostSeed(checkpoint.hostSeed);','EnsureWireSession();','runIdentityHello.BindGameplayRun(this);',
    'ImportSharedKeyCheckpoint(','ApplyContinuationRunDifficulty(','EnsureHostDeathHooks();','sessionAuthority.RestoreHost();',
    'OnCultistSessionJoinedInFoyer();','sessionAuthority.RestoreHostFloors(checkpoint.floor.generation);',
    'sessionFloorFollow.RestoreCheckpointClocks();','ResetHeartStorageSession();')
Check-Order BeginHostFloor @(
    'FlushRecoveryWrites()','PrepareCoopFloorLoad(floor.generation);','currentFloorDescriptor=floor;',
    'ApplyAuthoritativeFloorDifficulty(floor.difficultyRules);','sessionAuthority.PublishHostFloor(floor.generation);',
    'AdvanceSharedKeysFloor(hostFloorCounter);','ResetBlankBossCapForNewFloor(hostFloorCounter);','BroadcastSessionState();')
Check-Order ApplyRecoveryFloor @(
    'boolnewSession=!sessionStarted||floor.epoch!=sessionEpoch;','BeginBlankFloorNamespace(myFloor,floor.generation);',
    'ReleaseClientCheckpoint();','if(newSession){','ResetClientRecoveryForEpoch(floor.epoch);','ResetSequentialPastQueue(true);',
    'sessionAuthority.AcceptClientEpoch(floor.epoch);','runIdentityHello.BindGameplayRun(this);','ResetSharedKeysForNewRun();',
    'ResetBlankBossCapForNewRun();','ResetIncomeState();','sessionAuthority.ResetLocalFloor();','ResetHeartStorageSession();',
    'sessionFloorFollow.ForgetFollowedFloor();}elseif(floor.generation>myFloor)','PrepareCoopFloorLoad(floor.generation);','currentFloorDescriptor=floor;',
    'BeginClientFloorTiming(floor);','HoldLobbyLoadInput();','sessionAuthority.PublishClientFloor(floor.generation);',
    'AdvanceSharedKeysFloor(myFloor);','ResetBlankBossCapForNewFloor(myFloor);','BeginClientFloorWait(floor);','sessionFloorFollow.OpenDescriptorWindow();')
# Follow the real coordinator's two entry paths through its explicit host port.
# Otherwise the retirement body could be correct but disconnected from both restart paths.
$coordinator = 'EtgMultiplayer.FoyerRestartCoordinator'
$edges = @(
    @($owner, 'RestartToFoyerInternal', '{FoyerRestartCoordinator.Request(foyerRestartState,this,skipRewardAckWait);}'),
    @($coordinator, 'Request', 'p.Broadcast(packet);p.Enter();'),
    @($owner, 'TickFoyerRestart', '{FoyerRestartCoordinator.Tick(foyerRestartState,this);}'),
    @($coordinator, 'Tick', 's.restartFlags.ClearFoyerRequest();p.Enter();'),
    @($owner, "$coordinator.IPort.Enter", '{EnterFoyerRestart();}'),
    @($owner, 'EnterFoyerRestart', 'RetireRunForFoyer();')
)
foreach ($edge in $edges) {
    $node = (Get-TestMember -Index $index -TypeName $edge[0] -Kind Method -Name $edge[1]).Node
    if (!(($node.Body.DescendantTokens().Text -join '').Contains($edge[2]))) { throw "Missing foyer restart edge: $($edge -join ' / ')" }
}
Check-Order RetireRunForFoyer @(
    'ResetFloorDescriptors();','RetireFoyerRecovery();','RetireFoyerLobby();','sessionAuthority.RetireRunFlags();',
    'ResetHeartStorageSession();','sessionAuthority.ClearFloors();','sessionFloorFollow.CancelPendingLoads();')
# A4 and the A6 parent both exercise this exact production reset command.
$rxReset = 'connectionState.SetSinceLastRx(999f);'
Check-Order ResetLocalSessionState @(
    'RetireSessionRecovery();','ClearPeerState();','ClearManualPeer();','wireAdmission.Leave();','ResetIdentityAnnouncements();',
    'sessionAuthority.LeaveSessionFlags();','runIdentityHello.LeaveRun();','OnCultistSessionLeftInFoyer();','ResetHeartStorageSession();',
    'RefreshBossFlagProgressRun();','sessionAuthority.ClearFloors();','sessionFloorFollow.CancelPendingLoads();',
    'sessionAuthority.ReleaseSlot();',$rxReset,'RotateConnectionProcessId("reset-local-session");')
if ($references -ne 16 -or @($calls.Values | ForEach-Object { $_ }).Count -ne 16) { throw "Unexpected authority references: $references" }

# Run the actual command statements, not a copy of their effects. Unity, disk and
# callbacks are not executed here; the source checks above pin their positions.
$fixture = @"
using System;
$($authority.Core)
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    $($authority.Members)
    $(Method NextSessionEpoch)
    $(Method NextHostContinuationEpoch)
    static class Environment { internal const int TickCount = 23; }
    int checks;
    void Expect(bool started, bool host, int hostFloor, byte slot, int localFloor, uint epoch) {
        checks++;
        if (sessionStarted != started || hosting != host || hostFloorCounter != hostFloor ||
            mySlot != slot || myFloor != localFloor || sessionEpoch != epoch)
            throw new Exception("Unexpected run state at snapshot " + checks);
    }
    void Trace() {
        SeedSessionAuthority(false, true, 9, 3, 7, 30);
        $($calls.StartSession[0]) Expect(false, true, 9, 3, 7, 31);
        $($calls.StartSession[1]) Expect(false, true, 0, 3, 7, 31);
        $($calls.StartSession[2]) Expect(true, true, 0, 3, 7, 31);
        $($calls.StartSession[3]) Expect(true, true, 0, 3, 0, 31);
        var floor = new { generation = 5, epoch = 44u };
        $($calls.BeginHostFloor[0]) Expect(true, true, 5, 3, 0, 31);
        SeedSessionAuthority(floor:7);
        $($calls.RetireRunForFoyer[0]) Expect(false, true, 5, 3, 7, 0);
        $($calls.RetireRunForFoyer[1]) Expect(false, true, 0, 3, 0, 0);

        foreach (int generation in new int[] { 1, 6 }) {
            SeedSessionAuthority(false, false, 9, 2, 7, 30);
            var checkpoint = new { floor = new { generation } };
            uint epoch = NextHostContinuationEpoch(uint.MaxValue, 0);
            $($calls.BeginHostContinuation[0]) Expect(false, false, 9, 2, 7, 1);
            $($calls.BeginHostContinuation[1]) Expect(true, true, 9, 2, 7, 1);
            $($calls.BeginHostContinuation[2]) Expect(true, true, generation - 1, 2, 0, 1);
        }
        SeedSessionAuthority(true, true, 9, 3, 7, 30);
        $($calls.ResetLocalSessionState[0]) Expect(false, false, 9, 3, 7, 0);
        $($calls.ResetLocalSessionState[1]) Expect(false, false, 0, 3, 0, 0);
        $($calls.ResetLocalSessionState[2]) Expect(false, false, 0, 0, 0, 0);

        SeedSessionAuthority(false, false, 9, 1, 7, 30);
        $($calls.ApplyRecoveryFloor[0]) Expect(true, false, 9, 1, 7, 44);
        $($calls.ApplyRecoveryFloor[1]) Expect(true, false, 9, 1, 0, 44);
        $($calls.ApplyRecoveryFloor[2]) Expect(true, false, 9, 1, 5, 44);
        floor = new { generation = 6, epoch = 44u };
        $($calls.ApplyRecoveryFloor[2]) Expect(true, false, 9, 1, 6, 44);
        Console.WriteLine("SESSION_AUTHORITY_RUN PASS snapshots=" + checks + " failures=0 C#5 offline; native=false");
    }
    public static void Main() { new EtgMultiplayerPlugin().Trace(); }
} }
"@
$work = Join-Path $env:TEMP ('etgm-authority-run-' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $work 'Run.cs'
$exe = Join-Path $work 'Run.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$null = New-Item -ItemType Directory -Path $work
try {
    [IO.File]::WriteAllText($source, $fixture)
    & $csc /noconfig /nologo /langversion:5 /checked+ /warnaserror+ /target:exe "/out:$exe" $source
    if ($LASTEXITCODE) { throw "Run projection compile exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Run projection exit $LASTEXITCODE" }
    "PASS files=$($units.Count) directWrites=0 commands=$references orderedMethods=$($calls.Count) foyerEdges=$($edges.Count)"
} finally {
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($work)
}
