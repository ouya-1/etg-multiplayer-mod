#requires -Version 7.0
# Goop ingress lifetime, routing and telemetry. C# 5, in memory; no game or transport.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$routes = 'EtgMultiplayer.ProtocolIngressRoutes'
$port = "$plugin.ProtocolIngressPort"
$flow = 'EtgMultiplayer.DatagramReceiveFlow'
function Node($id) { (Get-TestMember -Index $index -Id $id).Node }
function Method($type,$name) { (Get-TestMember -Index $index -TypeName $type -Kind Method -Name $name).Node }
function Uses($node,[string[]]$names) {
    foreach ($token in $node.DescendantTokens()) { if ($token.ValueText -cin $names) { return $true } }
    return $false
}
$ownerId = "F:$plugin.goopIngressCounters"
$slot = [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId($ownerId,$index.Compilation)[0]
if (!$slot -or $slot.IsStatic -or !$slot.IsReadOnly -or $slot.DeclaredAccessibility -ne 'Private') { throw 'Replaceable or shared counter owner' }
$coreName = $slot.Type.ToString()
$core = Node "T:$coreName"
$owner = Node $ownerId

# Private counter backing state is not a second API. Resolve aliases, escaped
# identifiers and inaccessible candidates, without counting callers or banning homonyms.
function ExternalStorage($comp,$typeName) {
    $state = $comp.GetTypeByMetadataName($typeName)
    $members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($state,@())
    $readouts = 'ChunkDispatchSeen','UnwrappedChunkDrops','UnwrappedBeginDrops','UnwrappedEndDrops'
    foreach ($p in $members) {
        if ($p.Kind -eq 'Property' -and $p.Name -cin $readouts -and $p.SetMethod -and $p.SetMethod.DeclaredAccessibility -ne 'Private') {
            throw "Externally writable counter: $p"
        }
    }
    $fields = @($members | Where-Object { $_.Kind -eq 'Field' -and !$_.IsImplicitlyDeclared -and !$_.IsConst })
    foreach ($f in $fields) {
        if ($f.IsStatic -or $f.DeclaredAccessibility -ne 'Private') { throw "Shared or exposed counter storage: $f" }
    }
    if (!$fields.Count) { return }
    $names = $fields.Name
    $pattern = (@($names | ForEach-Object { [regex]::Escape($_) }) + '\\[uU]') -join '|'
    foreach ($tree in $comp.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch $pattern) { continue }
        $model = $comp.GetSemanticModel($tree)
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.ValueText -cnotin $names -or $t.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $from = $model.GetEnclosingSymbol($t.SpanStart)
            if ([Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($from.ContainingType,$state)) { continue }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$t.Parent)
            foreach ($s in @($info.Symbol) + @($info.CandidateSymbols)) {
                if ($s -and $s.Kind -eq 'Field' -and [Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($s.ContainingType,$state)) {
                    $from.Name; break
                }
            }
        }
    }
}
$control = New-TestInputIndex -VirtualSource @([pscustomobject]@{Path='ownership.cs';Text=@'
class Counters { private long hits; }
class Other { public long hits; }
class Caller {
    void Assign(Counters alias) { alias.hits = 0; }
    void Add(Counters alias) { alias.hits += 1; }
    void Inc(Counters alias) { ++alias.@hits; }
    void Dec(Counters alias) { alias.hits--; }
    void Ref(Counters alias) { R(ref alias.h\u0069ts); }
    void Out(Counters alias) { O(out alias.hits); }
    void R(ref long n) {} void O(out long n) { n = 0; }
    void Noise(Other unrelated) { unrelated.hits++; string s = "hits"; /* alias.hits++; */ }
}
'@})
$bad = @(ExternalStorage $control.Compilation 'Counters')
if (($bad -join ',') -cne 'Assign,Add,Inc,Dec,Ref,Out') { throw "Ownership controls: $bad" }
$outside = @(ExternalStorage $index.Compilation $coreName)
if ($outside.Count) { throw "External counter storage: $outside" }

# Offline isolation concerns these live declarations, not every other type sharing their file.
$guardIds = $ownerId,"T:$routes","T:$port"
$guardFiles = @($guardIds | ForEach-Object { (Get-TestMember -Index $index -Id $_).Path } | Sort-Object -Unique)
$offline = New-TestInputIndex -SourceFiles $guardFiles -Defines 'ETGM_DIFFICULTY_OFFLINE_TEST'
foreach ($id in $guardIds) {
    if ([Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId($id,$offline.Compilation).Length) { throw "Offline ingress leak: $id" }
}

# Keep the real port types, storage, constructors, accessors and observed callbacks.
# An unrelated terminal game callback must not be reached by any probe packet.
$unexpected = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement('throw new InvalidOperationException("unexpected ingress callback");')
function Body($method,$statements) {
    $method.WithBody($method.Body.WithStatements([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::List[Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax]([Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax[]]$statements)))
}
# Resolve just byte constant operands in the original syntax tree. Leave tests,
# returns, allocations and dispatch calls intact; never replace a route with false.
function SourceTree($member) { $index.Compilation.SyntaxTrees | Where-Object FilePath -ceq $member.Path }
function BoundBytes($type,$name) {
    $member = Get-TestMember -Index $index -TypeName $type -Kind Method -Name $name
    $node = $member.Node
    $model = $index.Compilation.GetSemanticModel((SourceTree $member))
    $code = [Text.StringBuilder]::new($node.ToString())
    $operands = $node.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) -and
        $_.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]
    } | Sort-Object SpanStart -Descending
    foreach ($n in $operands) {
        $k = $model.GetConstantValue($n)
        if ($k.HasValue -and $k.Value -is [byte]) {
            $offset = $n.SpanStart - $node.SpanStart
            $null = $code.Remove($offset,$n.Span.Length).Insert($offset,"((byte)$($k.Value))")
        }
    }
    $code.ToString()
}
$goop = 'MsgGoopBaselineBegin','MsgGoopChunk','MsgGoopBaselineEnd'
$ports = @(
    'internal struct ProtocolIngressPort {'
    (Node "T:$port").Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] } | ForEach-Object ToString
    BoundBytes "$plugin+ProtocolIngressPort" TryHandleControl
    foreach ($name in 'TryDownProgressAndActors','TryDownProjectilesAndEconomy') {
        $method = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration((BoundBytes "$plugin+ProtocolIngressPort" $name))
        $source = $method.ToString()
        $branches = $method.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().StartsWith('type ==')
        } | Sort-Object SpanStart -Descending
        foreach ($branch in $branches) {
            if (Uses $branch.Statement @('HandleEnemySnap','HandleGoopBaselineBegin','HandleGoopChunk','HandleGoopBaselineEnd')) { continue }
            $start = $branch.Statement.SpanStart - $method.SpanStart
            $source = $source.Remove($start,$branch.Statement.Span.Length).Insert($start,$unexpected.ToString())
        }
        $source
    }
    '}'
) -join [Environment]::NewLine
$entry = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration((BoundBytes $routes HandleWorldPacket))
# Take the continuous entry prefix in production order, not just the named Goop statements.
$prefix = @(foreach ($s in $entry.Body.Statements) {
    $s
    if (Uses $s @('TryDownProjectilesAndEconomy')) { break }
})
$entry = Body $entry ($prefix + [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement('misses++;'))
$batch = Body (Method $routes HandleStateCoalescedBatch) @($unexpected)
$gates = (Method $plugin RouteClientSession).Body.Statements | Where-Object { Uses $_ @('srcMismatch','DispatchWorldEnvelope','unwrappedWorldDrops') }
$chunk = (Method $plugin HandleGoopChunk).Body.Statements | Where-Object { Uses $_ @('clientGoopBaselinePhase','goopChunkHandlerSeen') }
$delayEntry = foreach ($s in (Method $plugin HandlePacketRange).Body.Statements) {
    if (Uses $s @('return')) { break } # even an early-rejected datagram must consume its delay
    if (Uses $s @('pendingDatagramDelay','currentDatagramQueueDelay')) { $s }
}

$classifier = BoundBytes $plugin IsWorldPayload
function ByteConst($type,$name) {
    $v = [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId("F:$type.$name",$index.Compilation)[0]
    if (!$v.HasConstantValue) { throw "Missing byte constant: $type.$name" }
    "const byte $name = $($v.ConstantValue);"
}
$constants = ($goop + @('MsgGoopBaselineApplied','MsgEnemySnap','MsgCheckpoint','MsgWorldEnvelope','GoopBaselinePhaseInstalling','GoopBaselinePhaseCommitting')) |
    ForEach-Object { ByteConst $plugin $_ }
$wireSource = (SourceTree (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.GoopWire')).GetRoot()

# Pick the observable log fields in *production order*, independent of their neighbors.
$expr = (Method $plugin DescribeGoopBaseline).Body.Statements[-1].Expression
$parts = [Collections.Generic.Stack[object]]::new()
while ($expr.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::AddExpression) { $parts.Push($expr.Right); $expr=$expr.Left }
$parts.Push($expr)
$keep = $false
$log = foreach ($part in $parts) {
    if ($part.Token.ValueText -clike ':*') { $keep = $part.Token.ValueText -cin ':hs',':ds',':uw' }
    if ($keep) { $part.ToString() }
}

$probe = @"
$wireSource
namespace EtgMultiplayer {
    using System;
    using System.Net;
    using System.Text;
    using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProtocolIngressPort;
    $(Node 'T:EtgMultiplayer.GoopBaselineReceiptCore')
    $core
    $(Node 'T:EtgMultiplayer.PeerHandle')
    $(Node 'T:EtgMultiplayer.WireEnvelope')
    $(Node 'T:EtgMultiplayer.WireProtocol')
    $(Node 'T:EtgMultiplayer.ChannelId')
    $(Node 'T:EtgMultiplayer.DeliveryKind')
    $(Node 'T:EtgMultiplayer.TransportLane')
    $(Node 'T:EtgMultiplayer.TransportPolicySource')
    $(Node 'T:EtgMultiplayer.TransportOpcodePolicy')
    $(Node 'T:EtgMultiplayer.EtgMultiplayerTransportPolicy')
    static class WorldEnvelopeReceiver { $(Method 'EtgMultiplayer.WorldEnvelopeReceiver' Accepts) }
    class ProtocolIngressRoutes { internal int misses; $($entry.ToString().Replace('<Port>', '').Replace(' where Port : struct, IPort','')) $($batch.ToString().Replace('<Port>', '').Replace(' where Port : struct, IPort','')) }
    class DatagramReceiveFlow {
        $(Node "T:$flow.PendingDatagramDelayCore")
        $(Node "F:$flow.pendingDatagramDelay")
    }
    public class EtgMultiplayerPlugin {
        $owner
        $(Node "F:$plugin.ingressRoutes")
        $(Node "F:$plugin.receiveFlow")
        $(Node "F:$plugin.currentDatagramQueueDelay")
        $(Node "P:$plugin.pendingDatagramDelay")
        $(Method $plugin HandleWorldPacket)
        $ports
        $($constants -join ' ')
        $classifier
        long unwrappedWorldDrops, hwpChunkEntered, goopChunkHandlerSeen, srcMismatch, srcMismatchChunk;
        int poseDropClientNotHost, envelopeOriginRejects, delegated, passed, begins, ends, handlerCalls;
        readonly PeerHandle manualPeer = new PeerHandle { id = 1 };
        readonly byte[] wireData = { 9 }, ownedInner = { 7 };
        readonly WireEnvelope envelope = new WireEnvelope { Floor = 13 };
        const int batchCount = 5;
        byte[] beginPacket, endPacket, chunkPacket, enemyPacket;
        long hwpStatsEntered;
        bool hosting { get { return !client; } }
        bool client = true, sessionStarted = true;
        uint sessionEpoch = 1;
        byte clientGoopBaselinePhase;
        long dispatchAtRoleCheck;
        bool IsClient { get { dispatchAtRoleCheck = goopIngressCounters.ChunkDispatchSeen; return client; } }
        void PacketStart() { $($delayEntry -join [char]10) }
        void DispatchWorldEnvelope(byte[] data, PeerHandle from, WireEnvelope env, byte[] inner, int count) {
            Check(data == wireData && from.Equals(manualPeer) && env.Floor == 13 && inner == ownedInner && count == 5, "envelope arguments");
            delegated++;
        }
        void Route(byte type, byte innerType, PeerHandle from) { $($gates -join [char]10)
            passed++;
        }
        void Bare(byte type) { Route(type, type, manualPeer); }
        void AcceptFloorDescriptor(byte[] data) { throw new InvalidOperationException("unexpected floor descriptor"); }
        void HandleEnemySnap(byte[] data) { enemyPacket = data; }
        void HandleGoopBaselineBegin(byte[] data) { begins++; beginPacket = data; }
        void HandleGoopBaselineEnd(byte[] data) { ends++; endPacket = data; }
        void HandleGoopChunk(byte[] packet) { handlerCalls++; chunkPacket = packet; $($chunk -join [char]10) }
        bool Dispatch(byte[] data) {
            int before = ingressRoutes.misses;
            HandleWorldPacket(data, manualPeer);
            return before == ingressRoutes.misses;
        }
        string Log() { return $($log -join ' + '); }

        static int checks;
        public static long HotBytes;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        void Counts(long dispatch, long chunks, long begin, long end, long total) {
            var c = goopIngressCounters;
            Check(c.ChunkDispatchSeen == dispatch && c.UnwrappedChunkDrops == chunks &&
                c.UnwrappedBeginDrops == begin && c.UnwrappedEndDrops == end && unwrappedWorldDrops == total, "lifetime counts: " + Log());
            string expected = ":hs" + goopChunkHandlerSeen + ":ds" + dispatch + ":uw" + chunks + "/" + begin + "/" + end + "/" + total;
            Check(Log() == expected && Log() == expected, "log order and non-destructive reads");
        }
        void Hot(byte[] begin, byte[] chunk, byte[] end, int n) {
            for (int i = 0; i < n; i++) {
                Bare(MsgGoopChunk); Bare(MsgGoopBaselineBegin); Bare(MsgGoopBaselineEnd);
                Dispatch(begin); Dispatch(chunk); Dispatch(end);
            }
        }
        void Exercise() {
            var other = new EtgMultiplayerPlugin();
            Check(!ReferenceEquals(goopIngressCounters, other.goopIngressCounters), "isolated owners");
            receiveFlow.pendingDatagramDelay.RecordDeferred(0.625);
            other.PacketStart(); Check(other.currentDatagramQueueDelay == 0, "delay owner");
            PacketStart(); Check(currentDatagramQueueDelay == 0.625, "deferred hand-off");
            PacketStart(); Check(currentDatagramQueueDelay == 0, "consumed delay not reused");
            Counts(0,0,0,0,0);
            var stranger = new PeerHandle { id = 2 };
            Route(MsgGoopChunk, MsgGoopChunk, stranger);
            Route(MsgWorldEnvelope, MsgGoopChunk, stranger);
            Route(MsgWorldEnvelope, MsgEnemySnap, stranger);
            Check(srcMismatch == 3 && srcMismatchChunk == 2 && delegated == 0 && passed == 0, "source gate");
            Route(MsgWorldEnvelope, MsgGoopChunk, manualPeer);
            Check(delegated == 1 && passed == 0, "wrapped hand-off");
            sessionStarted = false; Bare(MsgGoopChunk);
            sessionStarted = true; sessionEpoch = 0; Bare(MsgGoopBaselineEnd);
            Check(passed == 2, "not started / zero epoch");
            Counts(0,0,0,0,0);

            sessionEpoch = 1;
            Bare(MsgCheckpoint); Check(passed == 3, "non-world packet continues");
            Bare(MsgEnemySnap); Bare(MsgGoopBaselineApplied); Counts(0,0,0,0,2);
            Bare(MsgGoopChunk); Counts(0,1,0,0,3);
            Bare(MsgGoopBaselineBegin); Bare(MsgGoopBaselineBegin); Counts(0,1,2,0,5);
            Bare(MsgGoopBaselineEnd); Bare(MsgGoopBaselineEnd); Bare(MsgGoopBaselineEnd);
            Check(passed == 3 && delegated == 1, "unwrapped world stops");
            Counts(0,1,2,3,8);

            byte[] enemy = { 0,0,0,0,MsgEnemySnap };
            Check(Dispatch(enemy) && enemyPacket == enemy && hwpChunkEntered == 0, "earlier family handles its own packet");
            byte[] chunk = { 0,0,0,0,MsgGoopChunk }, begin = { 0,0,0,0,MsgGoopBaselineBegin }, end = { 0,0,0,0,MsgGoopBaselineEnd };
            client = false;
            Check(Dispatch(begin) && Dispatch(end) && Dispatch(chunk) && begins == 0 && ends == 0 &&
                dispatchAtRoleCheck == 1 && hwpChunkEntered == 1 && handlerCalls == 0, "host dispatch only");
            client = true;
            Check(Dispatch(begin) && Dispatch(end) && begins == 1 && ends == 1 && beginPacket == begin && endPacket == end, "client begin/end packets");
            Check(Dispatch(chunk) && dispatchAtRoleCheck == 2 && handlerCalls == 1 && goopChunkHandlerSeen == 1 && chunkPacket == chunk,
                "client dispatch before role check and handler");
            clientGoopBaselinePhase = GoopBaselinePhaseInstalling; Dispatch(chunk);
            clientGoopBaselinePhase = GoopBaselinePhaseCommitting; Dispatch(chunk);
            Check(handlerCalls == 3 && goopChunkHandlerSeen == 1 && hwpChunkEntered == 4, "handler phase guards");
            Counts(4,1,2,3,8);
            Check(Log() == ":hs1:ds4:uw1/2/3/8", "distinct hs, ds, uw");
            sessionStarted = false; sessionEpoch = 0; Bare(MsgGoopChunk);
            sessionStarted = true; sessionEpoch = 2; Bare(MsgGoopChunk);
            Counts(4,2,2,3,9);

            clientGoopBaselinePhase = 0;
            Hot(begin, chunk, end, 2048);
            long start = GC.GetAllocatedBytesForCurrentThread();
            Hot(begin, chunk, end, 10000);
            HotBytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(HotBytes == 0 && hwpChunkEntered == 12052 && goopChunkHandlerSeen == 12049 &&
                begins == 12049 && ends == 12049, "hot bytes or dispatch counts: " + HotBytes);
            Counts(12052,12050,12050,12051,36153);
            other.Counts(0,0,0,0,0);

            var receipts = new GoopBaselineReceiptCore();
            receipts.RecordApplied(new GoopBaselineReceiptCore.AppliedReceipt(0x11223344u, 0x5566, 0x1738495A, 0xB3C4D5E6u, 0xA7));
            var snapshot = receipts.LastApplied.Value;
            receipts.RecordApplied(new GoopBaselineReceiptCore.AppliedReceipt(1, 2, 3, 4, 5)); // Serializing the old snapshot must not read the new state.
            byte[] packet = snapshot.BuildPacket(new byte[GoopWire.BaselineAppliedSize]);
            Check(packet[6] == 0x44 && packet[7] == 0x33 && packet[8] == 0x22 && packet[9] == 0x11, "receipt ID bytes");
            Check(packet[10] == 0x66 && packet[11] == 0x55, "receipt floor bytes");
            Check(packet[12] == 0x5A && packet[13] == 0x49 && packet[14] == 0x38 && packet[15] == 0x17, "receipt cell count bytes");
            Check(packet[16] == 0xE6 && packet[17] == 0xD5 && packet[18] == 0xC4 && packet[19] == 0xB3, "receipt hash bytes");
            Check(packet[5] == 0xA7, "receipt revision byte");
        }
        public static int Run() { new EtgMultiplayerPlugin().Exercise(); return checks; }
    }
}
"@
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5','/optimize+'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS M7 C#5 checks=$checks externalStorage=$($outside.Count) controls=$($bad.Count) hot=10000/$([EtgMultiplayer.EtgMultiplayerPlugin]::HotBytes)B"
