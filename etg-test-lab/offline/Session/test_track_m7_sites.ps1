#requires -Version 7.0
# #2566: C# 5 source audit plus in-memory routing, lifetime and log probes. No game or network.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourcePath in $index.Sources.Keys) { $byLeaf.Add([IO.Path]::GetFileName($sourcePath), $sourcePath) }
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$type = 'EtgMultiplayerGoopIngressCountersCore'
$coreName = "EtgMultiplayer.$type"
$storage = 'goopChunkDispatchSeen','unwrappedGoopChunkDrops','unwrappedGoopBeginDrops','unwrappedGoopEndDrops'
$queries = 'ChunkDispatchSeen','UnwrappedChunkDrops','UnwrappedBeginDrops','UnwrappedEndDrops'
$commands = 'NoteChunkDispatch','NoteUnwrappedChunkDrop','NoteUnwrappedBeginDrop','NoteUnwrappedEndDrop'
$core = Get-TestMember -Index $index -Id "T:$coreName"
$owner = Get-TestMember -Index $index -Id "F:$plugin.goopIngressCounters"
if ($owner.Path -cne $byLeaf.get_Item('EtgMultiplayerModProtocolIngress.cs') -or
    $owner.Source -cne "private readonly $type goopIngressCounters = new $type();") { throw 'M7 owner' }
if ($core.Path -cne $byLeaf.get_Item("$type.cs") -or
    $core.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or $core.Node.BaseList -or
    $core.Node.Members.Count -ne 12) { throw 'M7 standalone Core: four fields, four commands, four queries only' }
foreach ($i in 0..3) {
    $field,$query,$command = $storage[$i],$queries[$i],$commands[$i]
    $f = Get-TestMember -Index $index -Id "F:$coreName.$field"
    $q = Get-TestMember -Index $index -Id "P:$coreName.$query"
    $cmd = Get-TestMember -Index $index -Id "M:$coreName.$command"
    if ($f.Source -cne "private long $field;" -or
        ($q.Node.DescendantTokens().Text -join ' ') -cne "internal long $query { get { return $field ; } }" -or
        ($cmd.Node.DescendantTokens().Text -join ' ') -cne "internal void $command ( ) { $field ++ ; }") {
        throw "Expected lifetime counter, pure getter and single increment: $field"
    }
}

# Check the actual declarators in these partials, not a moving repository total.
function DirectFields($partial) {
    foreach ($m in $partial.Members) {
        if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $m.Modifiers.Text -contains 'static' -or $m.Modifiers.Text -contains 'const') { continue }
        foreach ($v in $m.Declaration.Variables) { "$($m.Modifiers) $($m.Declaration.Type) $v;" }
    }
}
function Method($partial,$name) {
    $hits = @($partial.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1) { throw "Expected one $name" }
    $hits[0]
}
$cases = @(
    @('src/Networking/EtgMultiplayerModProtocolIngress.cs',25,22,'HandleWorldPacket TryDownProjectilesAndEconomy'),
    @('src/Session/EtgMultiplayerSession.cs',20,16,'HandlePacketRange RouteClientSession'),
    @('src/Gameplay/ItemsAndOther/EtgMultiplayerGoopBaseline.cs',252,250,'HandleGoopChunk DescribeGoopBaseline')
)
# A holder name alone does not preserve the types or defaults of the fields it replaces.
$layouts=@{
    'EtgMultiplayer.RosterAnnouncementLedgerCore'=@('private long sessionFullRejections;','private float peerAnnounceTimer;','private uint rosterRevision = 1;','private bool hasRosterRevision;')
    'EtgMultiplayer.SessionAdmissionTransitionsCore'=@('private bool followingHostLoad;')
    "$plugin.HeartbeatIdentityAnnouncementCore"=@('private float identityAnnounceTimer;')
    'EtgMultiplayer.GoopBaselineReceiptCore'=@('private uint hostGoopBaselineId;','private uint clientGoopBaselineNewestId;','private AppliedReceipt? goopBaselineAppliedReceipt;')
}
foreach ($t in $layouts.Keys) {
    $container=(Get-TestMember -Index $index -Id "T:$t").Node
    $actual=@(DirectFields $container)
    foreach ($field in $layouts[$t]) {if ($actual -cnotcontains $field) {throw "Lost $t storage: $field"}}
}
$receipt=Get-TestMember -Index $index -TypeName 'EtgMultiplayer.GoopBaselineReceiptCore+AppliedReceipt' -Kind Method -Name BuildPacket
if (($receipt.Node.Body.DescendantTokens().Text -join '') -cne '{returnGoopWire.BuildBaselineApplied(BaselineId,Floor,cells,AggregateHash,revision);}') {throw 'Receipt no longer carries the complete applied packet'}
$methods = @{}
$counts = foreach ($row in $cases) {
    $relative,$before,$after,$names = $row
    $path = $byLeaf.get_Item([IO.Path]::GetFileName($relative))
    $tree = $index.Compilation.SyntaxTrees | Where-Object FilePath -ceq $path
    $lines = git --no-optional-locks -C $root show --no-ext-diff --no-textconv "f505da08:$relative"
    if ($LASTEXITCODE) { throw "Missing M7 baseline: $relative" }
    $old = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($lines -join [char]10),$tree.Options)
    $prior = $old.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    $current = $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    $a = @(DirectFields $prior)
    $b = @(DirectFields $current)
    $expect = $a
    if ($path -ceq $owner.Path) {
        $opts = $tree.Options.WithPreprocessorSymbols([string[]]@('ETGM_DIFFICULTY_OFFLINE_TEST'))
        $offline = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($tree.ToString(),$opts)
        if ($offline.GetRoot().Members.Count) { throw 'Ingress offline guard' }
        $expect = @($a | Where-Object { $_ -cnotin @('private long unwrappedGoopChunkDrops;',
            'private long unwrappedGoopBeginDrops;','private long unwrappedGoopEndDrops;') } |
            ForEach-Object { $_.Replace('private long goopChunkDispatchSeen;', $owner.Source) })
    }
    if ($relative.EndsWith('/EtgMultiplayerSession.cs')) {
        $expect=@(foreach ($f in $a) {
            switch -CaseSensitive ($f) {
                'private long sessionFullRejections;' {'private readonly RosterAnnouncementLedgerCore rosterAnnouncements = new RosterAnnouncementLedgerCore();'}
                'private bool followingHostLoad;' {'private readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();'}
                'private float peerAnnounceTimer;' {}
                'private float identityAnnounceTimer;' {}
                'private uint rosterRevision = 1;' {}
                'private bool hasRosterRevision;' {}
                default {$f}
            }
        })
    } elseif ($relative.EndsWith('/EtgMultiplayerGoopBaseline.cs')) {
        $expect=@(foreach ($f in $a) {
            if ($f -ceq 'private uint hostGoopBaselineId;') {'private readonly GoopBaselineReceiptCore baselineReceipts = new GoopBaselineReceiptCore();'}
            elseif ($f -cnotin 'private uint clientGoopBaselineNewestId;','private byte[] goopBaselineAppliedReceipt;') {$f}
        })
    }
    if ($a.Count -ne $before -or $b.Count -ne $after -or ($b -join '|') -cne ($expect -join '|')) {
        throw "Direct fields changed: $relative $($a.Count)->$($b.Count)"
    }
    # Verify complete affected methods, not just the arms used by the offline probes.
    foreach ($name in $names.Split(' ')) {
        $original = Method $prior $name
        $methods[$name] = Method $current $name
        $expected = $original.DescendantTokens().Text -join ' '
        if ($name -ceq 'DescribeGoopBaseline') { $oldLog = $original.ToString() }
        foreach ($i in 0..3) {
            if ($name -ceq 'DescribeGoopBaseline') {
                $expected = $expected.Replace($storage[$i],"goopIngressCounters . $($queries[$i])")
            } else {
                $expected = $expected.Replace("$($storage[$i]) ++ ;","goopIngressCounters . $($commands[$i]) ( ) ;")
            }
        }
        if ($name -ceq 'HandlePacketRange') {
            $delay=Get-TestMember -Index $index -TypeName ($plugin+'+PendingDatagramDelayCore') -Kind Method -Name BeginPacket
            if (($delay.Node.DescendantTokens().Text -join ' ') -cne 'internal void BeginPacket ( out double currentDelay ) { currentDelay = pendingDatagramQueueDelay ; pendingDatagramQueueDelay = 0.0 ; }') { throw 'Datagram delay handoff' }
            $expected=$expected.Replace('currentDatagramQueueDelay = pendingDatagramQueueDelay ; pendingDatagramQueueDelay = 0.0 ;','pendingDatagramDelay . BeginPacket ( out currentDatagramQueueDelay ) ;')
        }
        if (($methods[$name].DescendantTokens().Text -join ' ') -cne $expected) { throw "Routing or log drift: $name" }
    }
    "$($a.Count)->$($b.Count)"
}

# Reject *any* external storage reference, including alias, ref/out and escaped spellings.
# Only the eight verified call/read sites may name the owner or its API elsewhere in src.
$api = $queries + $commands
$watch = $storage + $api + @('goopIngressCounters',$type)
$pattern = ($watch + '\\[uU]') -join '|'
function OutsideCore($trees) {
    foreach ($tree in $trees) {
        if ($tree.ToString() -cnotmatch $pattern) { continue }
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -or
                $token.ValueText -cnotin $watch) { continue }
            if ($tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($token.Span)) { continue }
            if ($tree.FilePath -ceq $owner.Path -and $owner.Node.Span.Contains($token.Span)) { continue }
            if ($token.ValueText -cin $api) {
                $model = $index.Compilation.GetSemanticModel($tree)
                $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$token.Parent).Symbol
                if (!$symbol -or $symbol.ContainingType.ToString() -cne $coreName) { throw "Unbound M7 API: $token" }
            }
            $token.ValueText
        }
    }
}
$controls = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(@'
class Example {
    void Change() {
        alias.goopChunkDispatchSeen = 0; alias.unwrappedGoopChunkDrops += 1;
        ++alias.@unwrappedGoopBeginDrops; alias.unwrappedGoopEndDrops--;
        Pass(ref alias.goopChunkDispatch\u0053een, out alias.unwrappedGoopEndDrops);
        string ignored = "goopChunkDispatchSeen"; // unwrappedGoopChunkDrops++;
    }
}
'@,$tree.Options)
$bad = @(OutsideCore @($controls))
if (($bad -join ',') -cne (($storage + $storage[0] + $storage[3]) -join ',')) { throw "Scanner controls: $bad" }
$outside = @(OutsideCore $index.Compilation.SyntaxTrees)
$expectedNames = $api + @('goopIngressCounters')*8
if (($outside | Sort-Object -CaseSensitive) -join ',' -cne (($expectedNames | Sort-Object -CaseSensitive) -join ',')) {
    throw "External counter access: $outside"
}

# Project actual post-validation branches in source order. Unrelated message handlers
# and the envelope decoder are not part of the probe; observe hand-off, never send data.
function Slice([string]$text,$first,$last) {
    $a = $text.IndexOf($first,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $first" }
    $b = $text.IndexOf($last,$a,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $last" }
    $text.Substring($a,$b-$a)
}
function LogSlice($text) {
    (Slice $text '":hs"' '+ ":pcm"') + (Slice $text '+ ":uw"' '+ ":iv"')
}
$payload = 'MsgGoopChunk','MsgGoopBaselineBegin','MsgGoopBaselineEnd','MsgEnemySnap','MsgGoopBaselineApplied'
$world = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name IsWorldPayload
$terms = @($world.Node.DescendantNodes() | Where-Object {
    $_.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::EqualsExpression -and $_.Right.ToString() -cin $payload
})
if ($terms.Count -ne $payload.Count) { throw 'World payload classification' }
$constants = foreach ($n in ($payload + 'MsgWorldEnvelope' + 'GoopBaselinePhaseInstalling' + 'GoopBaselinePhaseCommitting')) {
    $s = [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId("F:$plugin.$n",$index.Compilation)[0]
    if (!$s.HasConstantValue) { throw "Missing constant $n" }
    "const byte $n = $($s.ConstantValue);"
}
$gates = @($methods.RouteClientSession.Body.Statements | Where-Object {
    $_.Condition -and $_.Condition.ToString() -cin '!manualPeer.Equals(from)','type == MsgWorldEnvelope',
        'IsWorldPayload(type) && sessionStarted && sessionEpoch != 0'
})
if ($gates.Count -ne 3) { throw 'Client routing gates' }
$down = Slice $methods.TryDownProjectilesAndEconomy.ToString() 'if (type == MsgGoopBaselineBegin)' 'else if (type == MsgGoopBaselineApplied)'
$probe = @"
using System;
namespace EtgMultiplayer {
    $($core.Source)
    public class M7Probe {
        $($owner.Source)
        $($constants -join ' ')
        static class WireProtocol { public const byte MsgPlayerPoseBatch = 0x0A; }
        long unwrappedWorldDrops, hwpChunkEntered, goopChunkHandlerSeen, srcMismatch, srcMismatchChunk;
        int poseDropClientNotHost, envelopeOriginRejects, delegated, passed, begins, ends, handlerCalls;
        int manualPeer = 1;
        bool client = true, sessionStarted = true;
        uint sessionEpoch = 1;
        byte clientGoopBaselinePhase;
        long dispatchAtRoleCheck;
        bool IsClient { get { dispatchAtRoleCheck = goopIngressCounters.ChunkDispatchSeen; return client; } }
        bool IsWorldPayload(byte type) { return $($terms -join ' || '); }
        void DispatchWorldEnvelope(byte[] data, int from, int envelope, byte[] inner, int count) { delegated++; }
        void Route(byte type, byte innerType, int from) {
            byte[] wireData = null, ownedInner = null;
            int envelope = 0, batchCount = 0;
            $($gates -join [char]10)
            passed++;
        }
        void Bare(byte type) { Route(type, type, manualPeer); }
        void HandleGoopBaselineBegin(byte[] data) { begins++; }
        void HandleGoopBaselineEnd(byte[] data) { ends++; }
        void HandleGoopChunk(byte[] packet) {
            handlerCalls++;
            $($methods.HandleGoopChunk.Body.Statements[0..1] -join [char]10)
        }
        bool Dispatch(byte[] data) {
            $($methods.HandleWorldPacket.Body.Statements[0])
            byte type = data[4];
            $down
            return false;
        }
        string Log() { return $(LogSlice $methods.DescribeGoopBaseline.ToString()); }
        string OldLog(long goopChunkDispatchSeen, long unwrappedGoopChunkDrops,
                      long unwrappedGoopBeginDrops, long unwrappedGoopEndDrops) { return $(LogSlice $oldLog); }

        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        void Counts(long dispatch, long chunks, long begin, long end, long total) {
            var c = goopIngressCounters;
            Check(c.ChunkDispatchSeen == dispatch && c.UnwrappedChunkDrops == chunks &&
                c.UnwrappedBeginDrops == begin && c.UnwrappedEndDrops == end && unwrappedWorldDrops == total,
                "lifetime counts: " + Log());
            string expected = OldLog(dispatch, chunks, begin, end);
            Check(Log() == expected && Log() == expected, "log order and non-destructive reads");
        }
        void Hot(byte[] chunk, int n) {
            for (int i = 0; i < n; i++) {
                Bare(MsgGoopChunk); Bare(MsgGoopBaselineBegin); Bare(MsgGoopBaselineEnd);
                Dispatch(chunk);
            }
        }
        void Exercise() {
            var other = new M7Probe();
            Check(!ReferenceEquals(goopIngressCounters, other.goopIngressCounters), "isolated owners");
            Counts(0,0,0,0,0);
            Route(MsgGoopChunk, MsgGoopChunk, 2);
            Route(MsgWorldEnvelope, MsgGoopChunk, 2);
            Check(srcMismatch == 2 && srcMismatchChunk == 2 && delegated == 0 && passed == 0, "source gate");
            Route(MsgWorldEnvelope, MsgGoopChunk, 1);
            Check(delegated == 1 && passed == 0, "wrapped hand-off");
            sessionStarted = false; Bare(MsgGoopChunk);
            sessionStarted = true; sessionEpoch = 0; Bare(MsgGoopBaselineEnd);
            Check(passed == 2, "not started / zero epoch");
            Counts(0,0,0,0,0);

            sessionEpoch = 1;
            Bare(MsgEnemySnap); Bare(MsgGoopBaselineApplied);
            Counts(0,0,0,0,2);
            Bare(MsgGoopChunk); Counts(0,1,0,0,3);
            Bare(MsgGoopBaselineBegin); Bare(MsgGoopBaselineBegin); Counts(0,1,2,0,5);
            Bare(MsgGoopBaselineEnd); Bare(MsgGoopBaselineEnd); Bare(MsgGoopBaselineEnd);
            Check(passed == 2 && delegated == 1, "unwrapped world stops");
            Counts(0,1,2,3,8);

            byte[] chunk = { 0,0,0,0,MsgGoopChunk };
            byte[] begin = { 0,0,0,0,MsgGoopBaselineBegin };
            byte[] end = { 0,0,0,0,MsgGoopBaselineEnd };
            client = false;
            Check(Dispatch(begin) && Dispatch(end) && Dispatch(chunk) && begins == 0 && ends == 0 &&
                dispatchAtRoleCheck == 1 && hwpChunkEntered == 1 && handlerCalls == 0, "host dispatch only");
            client = true;
            Check(Dispatch(begin) && Dispatch(end) && begins == 1 && ends == 1, "client begin/end");
            Check(Dispatch(chunk) && dispatchAtRoleCheck == 2 && handlerCalls == 1 && goopChunkHandlerSeen == 1,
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
            Hot(chunk, 2048);
            long start = GC.GetAllocatedBytesForCurrentThread();
            Hot(chunk, 10000);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(bytes == 0 && hwpChunkEntered == 12052 && goopChunkHandlerSeen == 12049, "hot bytes=" + bytes);
            Counts(12052,12050,12050,12051,36153);
            other.Counts(0,0,0,0,0);
        }
        public static int Run() { new M7Probe().Exercise(); return checks; }
    }
}
"@
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5','/optimize+'
$checks = [EtgMultiplayer.M7Probe]::Run()
"PASS M7 C#5 offline sources=$($index.Sources.Count) direct=$($counts -join ',') M7Delta=-3 commands=4 reads=4 externalWrites=0 controls=$($bad.Count) checks=$checks failures=0 hot=10000/0B"
