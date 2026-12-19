#requires -Version 7.3
# M6: C# 5 symbol audit and in-memory projection of the real hooks, recorder and flush.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreType = 'EtgMultiplayerRoomVisibilityCountersCore'
$coreName = "EtgMultiplayer.$coreType"
$queries = 'SuppressedOnPlayerExit','SuppressedOnInvisible','SuppressedUnknownTarget','OccupancyForced'
$commands = 'NoteSuppression','NoteForcedOccupancy','ResetWindow'
$storage = @($queries | ForEach-Object { "roomVis$_" })
$plugin = $index.Compilation.GetTypeByMetadataName($pluginName)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($plugin,@())
$fields = @($members | Where-Object { $_.Kind.ToString() -ceq 'Field' -and !$_.IsImplicitlyDeclared })
$direct = @($fields | Where-Object { !$_.IsStatic })
$diag = Join-Path $root 'src/Diagnostics/EtgMultiplayerRoomVisibilityDiagnostics.cs'
$rooms = Join-Path $root 'src/World/EtgMultiplayerRooms.cs'
$owner = Get-TestMember -Index $index -Id "F:$pluginName.roomVisCounters"
$core = Get-TestMember -Index $index -Id "T:$coreName"
# Scope the delta to M6, independent of other tracks running on the same tree.
$before = @(foreach ($file in $diag,$rooms) {
    $path = [IO.Path]::GetRelativePath($root,$file).Replace('\','/')
    $lines = git --no-optional-locks -C $root show "f505da08:$path"
    if ($LASTEXITCODE) { throw "Missing M6 baseline: $path" }
    @{Path=$file; Text=$lines -join [char]10}
})
$old = New-TestInputIndex -VirtualSource $before
$oldType = $old.Compilation.GetTypeByMetadataName($pluginName)
$oldFields = @([Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($oldType,@()) |
    Where-Object { $_.Kind.ToString() -ceq 'Field' -and !$_.IsImplicitlyDeclared -and !$_.IsStatic })
foreach ($file in $diag,$rooms) {
    $prior = @($oldFields | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $file })
    $current = @($direct | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $file })
    $names = @(foreach ($field in $current) { if ($field.Name -ceq 'roomVisCounters') { $storage } else { $field.Name } })
    $expectedNames=@($prior.Name)
    if ($file -ceq $rooms) {
        $moved='nextTeleporterReconcileLogAt','latestClientRoomSequence','clientRoomClearCycle','roomStateSequence','applyingNetworkRoom','remoteRoomEntryDepth'
        $ledger=Get-TestMember -Index $index -Id 'T:EtgMultiplayer.NetworkRoomApplyLedgerCore'
        $inside=@($ledger.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
        if (($inside.Declaration.Variables.Identifier.ValueText -join ',') -cne ($moved -join ',') -or
            (@($inside | Where-Object { $_.Modifiers.ToString() -cne 'private' }).Count) -or
            (Get-TestMember -Index $index -Id "F:$pluginName.networkRoomLedger").Source -cne 'private readonly NetworkRoomApplyLedgerCore networkRoomLedger = new NetworkRoomApplyLedgerCore();') {throw 'Room ledger storage'}
        $expectedNames=@(foreach($name in $prior.Name){ if($name -ceq 'latestClientRoomSequence'){'networkRoomLedger'} elseif($name -cnotin $moved){$name} })
    }
    if (($names -join ',') -cne ($expectedNames -join ',') -or
        ($file -ceq $diag -and ($prior.Count -ne 6 -or $current.Count -ne 3)) -or
        ($file -ceq $rooms -and ($prior.Count -ne 28 -or $current.Count -ne 23))) { throw "Direct field drift: $file" }
}
if ($owner.Path -cne $diag -or $owner.Source -cne "private readonly $coreType roomVisCounters = new $coreType();" -or
    @($fields | Where-Object { $_.Type.ToString() -ceq $coreName }).Count -ne 1) { throw 'Expected one private readonly owner' }
if ($core.Path -cne (Join-Path $root "src/Diagnostics/$coreType.cs") -or
    $core.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or $core.Node.BaseList -or
    $core.Node.Members.Count -ne 11) { throw 'Standalone counters core shape' }
foreach ($q in $queries) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.roomVis$q"
    $getter = Get-TestMember -Index $index -Id "P:$coreName.$q"
    if ($field.Source -cne "private long roomVis$q;" -or
        ($getter.Node.DescendantTokens().Text -join '') -cne "internallong$q{get{returnroomVis$q;}}") { throw "Storage / pure query: $q" }
}
foreach ($cmd in $commands) {
    $method = Get-TestMember -Index $index -TypeName $coreName -Kind Method -Name $cmd
    $argsText = if ($cmd -ceq 'NoteSuppression') { '(string target)' } else { '()' }
    if ($method.Node.Modifiers.ToString() -cne 'internal' -or $method.Node.ReturnType.ToString() -cne 'void' -or
        $method.Node.ParameterList.ToString() -cne $argsText) { throw "Command signature: $cmd" }
}

# ValueText catches verbatim and Unicode-escaped identifiers, not comments or literals.
# Allow exactly one receiver, never an alias, mutation of a query, or a method group.
$api = $queries + $commands
$pattern = ($storage + $api + @('roomVisCounters',$coreType,'\\[uU]')) -join '|'
function Get-CounterSites($source) {
    $c = $source.Compilation
    $type = Get-TestMember -Index $source -Id "T:$coreName"
    $holder = Get-TestMember -Index $source -Id "F:$pluginName.roomVisCounters"
    foreach ($tree in $c.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch $pattern) { continue }
        $model = $c.GetSemanticModel($tree)
        $expected = -1
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($tree.FilePath -ceq $type.Path -and $type.Node.Span.Contains($token.Span)) { continue }
            if ($tree.FilePath -ceq $holder.Path -and $holder.Node.Span.Contains($token.Span)) { continue }
            if ($name -cin $storage) { 'external:storage'; continue }
            if ($name -ceq $coreType) { 'external:type'; continue }
            $id = $token.Parent
            if ($name -ceq 'roomVisCounters') {
                $field = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id).Symbol
                $receiver = if ($id.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                                $id.Parent.Name -eq $id) { $id.Parent } else { $id }
                $access = $receiver.Parent
                if (!$field -or $field.Kind.ToString() -cne 'Field' -or $field.ContainingType.ToString() -cne $pluginName -or
                    $field.Type.ToString() -cne $coreName -or $access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                    $access.Expression -ne $receiver -or $access.Name.Identifier.ValueText -cnotin $api) {
                    'external:owner'; continue
                }
                $expected = $access.Name.SpanStart
                continue
            }
            if ($name -cnotin $api -or $id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id).Symbol
            if ($expected -ne $token.SpanStart) {
                if ($symbol -and $symbol.ContainingType.ToString() -ceq $coreName) { 'external:alias' }
                continue
            }
            $use = $id.Parent.Parent
            if ($name -cin $commands) {
                if ($use -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                    $use.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) { 'external:method'; continue }
            } elseif ($use.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::AddExpression) { 'external:query'; continue }
            if (!$symbol -or $symbol.ContainingType.ToString() -cne $coreName) { 'external:binding'; continue }
            $method = [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]($id.Ancestors()) | Select-Object -First 1
            "$($method.Identifier.ValueText):$name"
        }
    }
}
$negative = New-TestInputIndex -VirtualSource @(@{Path='Core.cs';Text=[IO.File]::ReadAllText($core.Path)},@{Path='Bad.cs';Text=@'
using Alias = EtgMultiplayer.EtgMultiplayerRoomVisibilityCountersCore;
namespace EtgMultiplayer {
    class EtgMultiplayerPlugin {
        private readonly Alias roomVisCounters = new Alias();
        void Pass(ref long a, out long b) { b = a; }
        void Bad(Alias alias) {
            alias.roomVisSuppressedOnPlayer\u0045xit = 1;
            (alias.roomVisSuppressedOnInvisible) += 2;
            ++alias.roomVisSuppressedUnknownTarget;
            alias.roomVisOccupancyForced--;
            Pass(ref alias.@roomVisOccupancyForced, out alias.roomVisSuppressedOnInvisible);
            roomVisCounters = alias;
            var escape = roomVisCoun\u0074ers;
            alias.NoteSuppression("PlayerExit");
            roomVisCounters.OccupancyForced++;
            System.Action indirect = roomVisCounters.ResetWindow;
            string ignored = "roomVisCounters"; // roomVisSuppressedUnknownTarget = 3;
        }
    }
}
'@})
$bad = @(Get-CounterSites $negative)
$expectedBad = @('external:type') + @('external:storage')*6 + @('external:owner')*2 + @('external:alias','external:query','external:method')
if (($bad -join ',') -cne ($expectedBad -join ',')) { throw "Scanner controls: $bad" }
$sites = @(Get-CounterSites $index)
$expectedSites = @($queries + 'ResetWindow' | ForEach-Object { "TickRoomVisibilityDiagnostic:$_" }) +
    @('NoteVisibilitySuppressed:NoteSuppression','RemoteRoomOccupancyPostfix:NoteForcedOccupancy')
if (($sites -join ',') -cne ($expectedSites -join ',')) { throw "Unexpected M6 calls: $sites" }

# Project by symbol. Substitute game objects, peer resolution, clock and log sink only.
$projection = foreach ($name in 'RoomVisibilityDiagnosticsEnabled','RoomVisDiagRingLimit','RoomVisibilityDiagnosticsTailState',
        'roomVisTail','roomVisCounters','RoomVisibilityRecordFault','TryRecordRoomVisibility','RecordRoomVisibility',
        'SafeRoomName','TickRoomVisibilityDiagnostic','remotePlayers','occupiedNetworkRooms','KeepOccupiedRoomVisible',
        'NoteVisibilitySuppressed','RemoteRoomOccupancyPostfix') {
    $refs = @($members | Where-Object Name -ceq $name | ForEach-Object DeclaringSyntaxReferences)
    if ($refs.Count -ne 1) { throw "Expected one $name" }
    $node = $refs[0].GetSyntax([Threading.CancellationToken]::None)
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) { $node = $node.Parent.Parent }
    $node.ToString()
}
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
namespace EtgMultiplayer {
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.IEtgDiagnosticsSink').Source)
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.RoomVisibilityDiagnosticReport').Source)
    $($core.Source)
    public class RoomHandler {
        public string GetRoomName() { return "A"; }
        public void PlayerExit() {}
        public void OnBecameInvisible() {}
        public void playerExit() {}
    }
    class PlayerController { public RoomHandler CurrentRoom; }
    class GameManager { public static GameManager Instance; public PlayerController PrimaryPlayer; }
    static class Time { public static float unscaledTime; }
    public class EtgMultiplayerPlugin : IEtgDiagnosticsSink {
        $($projection -join [Environment]::NewLine)
        static EtgMultiplayerPlugin Instance;
        class Peer { public int assignedSlot; public RoomHandler room; }
        RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
        bool IsClient, sessionStarted = true, hosting = true, failLog;
        int attempts;
        readonly List<string> lines = new List<string>();
        void IEtgDiagnosticsSink.LogBoth(string line) { LogBoth(line); }
        void LogBoth(string line) {
            attempts++;
            if (failLog) throw new Exception("log unavailable");
            lines.Add(line);
        }
        string DescribeLocalFootprint() { return "foot"; }
        string DescribeVisibility(RoomHandler room) { return "vis"; }
        string DescribeOcclusionMeasured(PlayerController player) { return "occ"; }

        static int checks;
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
        bool Counts(long exit, long invisible, long unknown, long forced) {
            return roomVisCounters.SuppressedOnPlayerExit == exit && roomVisCounters.SuppressedOnInvisible == invisible
                && roomVisCounters.SuppressedUnknownTarget == unknown && roomVisCounters.OccupancyForced == forced;
        }
        static bool Occupied(RoomHandler room, bool native) {
            RemoteRoomOccupancyPostfix(room, ref native);
            return native;
        }
        // Warm real counter commands, all four reads, reset, and the disabled hook paths.
        long Hot(RoomHandler room, MethodBase exit, int n) {
            long sum = 0;
            for (int i = 0; i < n; i++) {
                if (KeepOccupiedRoomVisible(room, exit) || !Occupied(room, false)) throw new Exception("disabled hooks");
                TickRoomVisibilityDiagnostic();
                roomVisCounters.NoteSuppression("PlayerExit");
                roomVisCounters.NoteSuppression("OnBecameInvisible");
                roomVisCounters.NoteSuppression(null);
                roomVisCounters.NoteForcedOccupancy();
                sum += roomVisCounters.SuppressedOnPlayerExit + roomVisCounters.SuppressedOnInvisible
                    + roomVisCounters.SuppressedUnknownTarget + roomVisCounters.OccupancyForced;
                roomVisCounters.ResetWindow();
            }
            return sum;
        }
        public static int Run() {
            var p = new EtgMultiplayerPlugin();
            var other = new EtgMultiplayerPlugin();
            var room = new RoomHandler();
            var empty = new RoomHandler();
            MethodBase exit = typeof(RoomHandler).GetMethod("PlayerExit");
            MethodBase invisible = typeof(RoomHandler).GetMethod("OnBecameInvisible");
            MethodBase unknown = typeof(RoomHandler).GetMethod("playerExit");
            p.remotePlayers.Add(2, new Peer { assignedSlot=2, room=room });
            p.occupiedNetworkRooms.Add(room);
            Check(p.Counts(0,0,0,0) && !ReferenceEquals(p.roomVisCounters, other.roomVisCounters), "initial / isolated");
            Check(KeepOccupiedRoomVisible(room, exit) && !Occupied(room,false), "no instance");
            Instance = p;
            Check(!KeepOccupiedRoomVisible(room, exit) && Occupied(room,false), "disabled retains native decisions");
            p.TickRoomVisibilityDiagnostic();
            Check(p.Counts(0,0,0,0) && p.roomVisTail.roomVisDiagRing.Count == 0 && p.attempts == 0, "disabled silent");
            p.Hot(room, exit, 2048);
            long start = GC.GetAllocatedBytesForCurrentThread();
            long sum = p.Hot(room, exit, 10000);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(sum == 40000 && bytes == 0, "warmed count / disabled hooks bytes=" + bytes);

            p.RoomVisibilityDiagnosticsEnabled = true;
            p.sessionStarted = false;
            Check(KeepOccupiedRoomVisible(room, exit) && !Occupied(room,false), "no session");
            p.sessionStarted = true;
            p.IsClient = true;
            Check(KeepOccupiedRoomVisible(room, invisible) && !Occupied(room,false), "client");
            p.IsClient = false;
            Check(KeepOccupiedRoomVisible(empty, null) && !Occupied(empty,false), "unoccupied");
            Check(Occupied(room,true) && p.Counts(0,0,0,0) && p.roomVisTail.roomVisDiagRing.Count == 0, "native true not forced");

            int faults = 0;
            bool countedFirst = true;
            RoomVisibilityRecordFault = delegate {
                faults++;
                countedFirst &= p.Counts(1,0,0,faults - 1);
                throw new Exception("recorder unavailable");
            };
            Check(!KeepOccupiedRoomVisible(room, exit) && Occupied(room,false), "record fault preserves both decisions");
            RoomVisibilityRecordFault = null;
            Check(faults == 2 && countedFirst && p.Counts(1,0,0,1) && p.roomVisTail.roomVisDiagRing.Count == 0, "count before record");
            Check(!KeepOccupiedRoomVisible(room, exit) && !KeepOccupiedRoomVisible(room, invisible), "known targets");
            Check(!KeepOccupiedRoomVisible(room, null) && !KeepOccupiedRoomVisible(room, unknown), "null and case-sensitive fallback");
            Check(Occupied(room,false) && Occupied(room,true) && p.Counts(2,1,2,2), "only false to true");
            Check(p.Counts(2,1,2,2) && other.Counts(0,0,0,0), "queries non-destructive, per instance");
            Check(p.roomVisTail.roomVisDiagRing.Count == 5 &&
                p.roomVisTail.roomVisDiagRing[2] == "suppressed on=unknown room=A peerSlot=2" &&
                p.roomVisTail.roomVisDiagRing[4] == "occupancy-forced room=A src=occupiedNetworkRooms", "record formats");

            Time.unscaledTime = 4f;
            p.failLog = true;
            p.TickRoomVisibilityDiagnostic();
            Check(p.attempts == 1 && p.lines.Count == 0 && p.roomVisTail.roomVisDiagNextAt == 6f &&
                p.Counts(2,1,2,2) && p.roomVisTail.roomVisDiagRing.Count == 5, "log failure preserves window");
            p.failLog = false;
            Time.unscaledTime = 5.99f;
            Check(!KeepOccupiedRoomVisible(room, exit), "keep accumulating");
            p.TickRoomVisibilityDiagnostic();
            Check(p.attempts == 1 && p.Counts(3,1,2,2), "before retry boundary");
            Time.unscaledTime = 6f;
            p.TickRoomVisibilityDiagnostic();
            Check(p.attempts == 2 && p.lines.Count == 1 && p.lines[0].Contains(
                "suppressed[PlayerExit=3 OnBecameInvisible=1 unknownTarget=2] occupancyForced=2") &&
                p.lines[0].Contains("ring=6 dropped=0"), "successful retry logs retained samples");
            Check(p.Counts(0,0,0,0) && p.roomVisTail.roomVisDiagRing.Count == 0, "reset only after success");
            Check(!KeepOccupiedRoomVisible(room, invisible), "next window");
            Time.unscaledTime = 8f;
            p.RoomVisibilityDiagnosticsEnabled = false;
            p.TickRoomVisibilityDiagnostic();
            Check(p.attempts == 2 && p.Counts(0,1,0,0), "disabled tick keeps pending window");
            p.RoomVisibilityDiagnosticsEnabled = true;
            p.TickRoomVisibilityDiagnostic();
            Check(p.lines.Count == 2 && p.lines[1].Contains(
                "suppressed[PlayerExit=0 OnBecameInvisible=1 unknownTarget=0] occupancyForced=0") &&
                p.Counts(0,0,0,0) && other.Counts(0,0,0,0), "second window and isolation");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS M6 C#5 sources=$($index.Sources.Count) direct=6->3,28->23 (M6 -3, room ledger -5) sites=$($sites.Count) externalWrites=0 controls=$($bad.Count) runtimeChecks=$checks hot=10000/0B"
