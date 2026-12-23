#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$paths = @{
    Core = 'Session/EtgMultiplayerHostTransportSelectionCore.cs'
    Heart = 'Session/EtgMultiplayerModNetworkHeartbeat.cs'
    Bridge = 'Networking/EtgMultiplayerSteamBridge.cs'
    Authority = 'Session/EtgMultiplayerSessionAuthorityAccess.cs'
    Slots = 'Networking/EtgMultiplayerSteamBackendTransportSlotsCore.cs'
    Composite = 'Networking/EtgMultiplayerHybridTransport.cs'
    Protocol = 'Networking/EtgMultiplayerTransport.cs'
}
$byPath = @{}
foreach ($k in $paths.Keys) { $byPath[[IO.Path]::GetFullPath((Join-Path $src $paths[$k]))] = $k }
$roots = @{}
$targets = 'hybridHostTransport','activeTransportKind'
$needle = '\b(?:hybridHostTransport|activeTransportKind|hostTransportSelection|HostTransportSelectionCore)\b|\\[uU]'
$types = @{ hybridHostTransport='CompositeHostTransport'; activeTransportKind='TransportKind' }
$getters = @{ hybridHostTransport='Hybrid'; activeTransportKind='Kind' }
$fields = @{}; $facades = @{}; $readers = @{}
$counts = @{ Core=0; Owner=0; CoreWrites=0; IdentityPort=0 }
function Tight($n) { ($n.DescendantTokens() | ForEach-Object Text) -join '' }

function Audit($tree) {
    $path = $tree.FilePath
    $area = $byPath[$path]
    $root = $tree.GetRoot()
    foreach ($t in $root.DescendantTrivia()) {
        if ($t.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $t.ToString() -cmatch $needle) {
            throw "Uninspected conditional reference: $path"
        }
    }
    foreach ($n in $root.DescendantNodes()) {
        if ($n -is [ClassDeclarationSyntax] -and $n.Identifier.ValueText -ceq 'HostTransportSelectionCore') {
            if ($area -ne 'Core' -or $n.Parent -isnot [NamespaceDeclarationSyntax] -or $n.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
                $n.Modifiers.ToString() -cne 'internal sealed') { throw "Unexpected core: $path" }
            $counts.Core++
        } elseif ($n -is [FieldDeclarationSyntax]) {
            foreach ($v in $n.Declaration.Variables) {
                $id = $v.Identifier.ValueText
                if ($id -ceq 'hostTransportSelection') {
                    if ($area -eq 'Authority' -and $id -ceq 'hybridHostTransport' -and
                $n.Parent.Identifier.ValueText -ceq 'ParticipantIdentityPort') {
                if ($n.Modifiers.ToString() -cne 'internal' -or (Tight $n.Type) -cne 'EtgMultiplayer.CompositeHostTransport' -or
                    (Tight $n.AccessorList) -cne '{get{returnowner.hybridHostTransport;}}') {
                    throw "Not an exact read-only identity port: $id in $path"
                }
                $counts.IdentityPort++
                continue
            }
            if ($area -ne 'Heart' -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
                        $n.Modifiers.ToString() -cne 'private readonly' -or $n.Declaration.Type.ToString() -cne 'HostTransportSelectionCore' -or
                        (Tight $v.Initializer.Value) -cne 'newHostTransportSelectionCore()') { throw "Not a per-instance owner: $path" }
                    $counts.Owner++
                }
                if ($id -cnotin $targets) { continue }
                if ($area -ne 'Core' -or $n.Parent.Identifier.ValueText -cne 'HostTransportSelectionCore' -or
                    $n.Modifiers.ToString() -cne 'private' -or $n.Declaration.Type.ToString() -cne $types[$id] -or
                    $fields.ContainsKey($id)) { throw "External/duplicate/nonprivate field: $id in $path" }
                $fields[$id] = $true
            }
        } elseif ($n -is [PropertyDeclarationSyntax] -and $n.Identifier.ValueText -cin $targets) {
            $id = $n.Identifier.ValueText
            if ($area -eq 'Authority' -and $id -ceq 'hybridHostTransport' -and
                $n.Parent.Identifier.ValueText -ceq 'ParticipantIdentityPort') {
                if ($n.Modifiers.ToString() -cne 'internal' -or (Tight $n.Type) -cne 'EtgMultiplayer.CompositeHostTransport' -or
                    (Tight $n.AccessorList) -cne '{get{returnowner.hybridHostTransport;}}') {
                    throw "Not an exact read-only identity port: $id in $path"
                }
                $counts.IdentityPort++
                continue
            }
            if ($area -ne 'Heart' -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
                $n.Type.ToString() -cne $types[$id] -or $facades.ContainsKey($id) -or
                (Tight $n.AccessorList) -cne ('{get{returnhostTransportSelection.'+$getters[$id]+';}}')) {
                throw "Not a getter-only forwarding property: $id in $path"
            }
            $facades[$id] = $true
        } elseif ($n -is [IdentifierNameSyntax] -and $n.Identifier.ValueText -cin $targets -and $area -notin 'Core','Heart','Bridge') {
            $readers[$path] = $true
        }

        $escape = $false
        if ($n -is [AssignmentExpressionSyntax]) { $lhs = $n.Left }
        elseif ($n -is [ArgumentSyntax] -and $n.RefKindKeyword.ValueText -cin 'ref','out','in') { $lhs=$n.Expression; $escape=$true }
        elseif ($n -is [RefExpressionSyntax]) { $lhs=$n.Expression; $escape=$true }
        elseif (($n -is [PrefixUnaryExpressionSyntax] -or $n -is [PostfixUnaryExpressionSyntax]) -and $n.OperatorToken.ValueText -cin '++','--','&') {
            $lhs=$n.Operand; $escape=$n.OperatorToken.ValueText -ceq '&'
        } else { continue }
        while ($lhs -is [ParenthesizedExpressionSyntax]) { $lhs = $lhs.Expression }
        if ($lhs -is [IdentifierNameSyntax]) { $id=$lhs.Identifier.ValueText }
        elseif ($lhs -is [MemberAccessExpressionSyntax]) { $id=$lhs.Name.Identifier.ValueText }
        else { continue }
        if ($id -cnotin $targets) { continue }
        $scope = $n.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope=$scope.Parent }
        if ($escape -or $area -ne 'Core' -or $scope.Identifier.ValueText -cne 'HostTransportSelectionCore') {
            throw "Forbidden write/escape: $id at $path line $($tree.GetLineSpan($n.Span).StartLinePosition.Line+1)"
        }
        $counts.CoreWrites++
    }
}

$files = @(Get-ChildItem -LiteralPath $src -File -Force -Recurse -Filter '*.cs')
foreach ($f in $files) {
    $code = [IO.File]::ReadAllText($f.FullName)
    $tree = [CSharpSyntaxTree]::ParseText($code,$parse,$f.FullName)
    $root = $tree.GetRoot()
    if ($root.ContainsDiagnostics -and @($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {
        throw "Could not parse $($f.FullName): $($tree.GetDiagnostics())"
    }
    if ($byPath.ContainsKey($f.FullName)) { $roots[$byPath[$f.FullName]]=$root }
    if ($code -cmatch $needle) { Audit $tree }
}
if ($roots.Count -ne 7 -or $counts.IdentityPort -ne 1 -or $counts.Core -ne 1 -or $counts.Owner -ne 1 -or $fields.Count -ne 2 -or $facades.Count -ne 2) {
    throw 'Missing/duplicate product core, owner, fields, facades or projection inputs'
}
$controls = 'p.activeTransportKind = k;', 'p.hybridHostTransport = null;', '++p.activeTransportKind;',
            'F(ref p.hybridHostTransport);', 'F(out p.activeTransportKind);', 'p.\u0061ctiveTransportKind += 1;'
$neg = 0
foreach ($bad in $controls) {
    try { Audit ([CSharpSyntaxTree]::ParseText("class Other { void M(){ $bad } }",$parse,'negative.cs')) }
    catch { if ($_.Exception.Message -notlike 'Forbidden write/escape:*') { throw }; $neg++; continue }
    throw "Negative was not caught: $bad"
}
$readers.Remove('negative.cs')

function Only($items,[string]$label) {
    $all = @($items)
    if ($all.Count -ne 1 -or $null -eq $all[0]) { throw "Expected one $label, found $($all.Count)" }
    $all[0]
}
function TypeNode([string]$unit,[string]$name) {
    Only @($roots[$unit].DescendantNodes() | Where-Object { $_ -is [BaseTypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name }) "$unit/$name"
}
function Member($type,[string]$name) {
    Only @(foreach ($n in $type.Members) {
        if ($n -is [FieldDeclarationSyntax]) {
            if ($name -cin @($n.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })) { $n }
        } elseif ($n.Identifier.ValueText -ceq $name) { $n }
    }) "$($type.Identifier.ValueText)/$name"
}
function Guard($method,[string]$condition) {
    Only @($method.DescendantNodes() | Where-Object { $_ -is [IfStatementSyntax] -and (Tight $_.Condition) -ceq $condition }) "$($method.Identifier.ValueText)/$condition"
}
function MembersText($type,[string[]]$names) {
    ($names | ForEach-Object { (Member $type $_).ToString() }) -join [Environment]::NewLine
}
$core = TypeNode 'Core' 'HostTransportSelectionCore'
$heart = TypeNode 'Heart' 'EtgMultiplayerPlugin'
$bridge = TypeNode 'Bridge' 'EtgMultiplayerPlugin'
$comp = TypeNode 'Composite' 'CompositeHostTransport'
$state = TypeNode 'Protocol' 'TransportState'
# No other core storage, mutable collection exposure, ref returns or raw kind setters.
foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax]) {
        foreach ($v in $m.Declaration.Variables) { if ($v.Identifier.ValueText -cnotin $targets) { throw "Unexpected core storage: $v" } }
    } elseif ($m -is [PropertyDeclarationSyntax]) {
        $want = @{ Hybrid='hybridHostTransport'; Kind='activeTransportKind' }[$m.Identifier.ValueText]
        if (!$want -or $m.Type.ToString() -cne $types[$want] -or (Tight $m.AccessorList) -cne ('{get{return'+$want+';}}')) { throw "Unsafe core getter: $m" }
    } elseif ($m -is [MethodDeclarationSyntax]) {
        if ($m.ReturnType.ToString() -cnotin 'void','bool') { throw "Unexpected return/escape: $m" }
        foreach ($p in $m.ParameterList.Parameters) {
            if ($p.Modifiers.Count -or $p.Type.ToString() -cnotin 'IHostTransportBinding','ITransport') { throw "Unsafe command argument: $p" }
        }
    } else { throw "Unexpected core member: $m" }
}
# Only the transport-selection portions of native teardown/initialization are projected.
# Use the actual guarded statements and the real binding setter, never substitute a reset.
$start = Guard (Member $heart 'StartListen') '!UsesSteamTransport'
$leave = Member $bridge 'LeaveSteamLobby'
$hostLeave = Guard $leave 'hosting&&activeTransportKind==TransportKind.Hybrid&&udpTransport!=null'
$idle = Guard $leave '!sessionStarted&&!hosting&&!HasManualPeer&&udpTransport!=null&&!listenFailed'
if ($hostLeave.SpanStart -ge $idle.SpanStart) { throw 'Leave branch order' }
$sockets = (Member $bridge 'UninstallSteamSocketsBackend').Body.Statements
if ((Tight $sockets[0]) -cne 'hostTransportSelection.DetachSockets(this,steamSocketsTransport);' -or
    (Tight $sockets[1]) -cne 'stateCoalescer.Clear();' -or (Tight $sockets[2]) -cne 'steamBackendTransportSlots.RetireSockets(steamRoomDisposition);') { throw 'Sockets unbind/coalescer/disposal order' }
$retireSlots = TypeNode 'Slots' 'SteamBackendTransportSlotsCore'
$retireSockets = Guard (Member $retireSlots 'RetireSockets') 'steamSocketsTransport!=null'
if ((Tight $retireSockets.Statement) -cnotlike '*steamSocketsTransport.Dispose();*steamSocketsTransport=null;*') { throw 'Sockets disposal must remain guarded' }
$legacyOwner = Member $bridge 'UninstallSteamLegacyBackend'
if ((Tight $legacyOwner.Body.Statements[0]) -cne 'if(steamTransport==null)return;' -or
    (Tight $legacyOwner.Body.Statements[2]) -cne 'steamBackendTransportSlots.RetireLegacy(steamRoomDisposition);' -or
    (Tight (Member $bridge 'UninstallSteamBridge').Body) -cnotlike '*UninstallSteamLegacyBackend();*') { throw 'Legacy unbind/disposal order' }
$legacy = Guard $legacyOwner 'ReferenceEquals(activeTransport,steamTransport)'
$faultOuter = Guard (Member $bridge 'TickSteamSocketsFlow') '!hadLobby'
$faultActive = Guard $faultOuter 'activeTransportKind==TransportKind.Steam&&(IsClient||hosting||sessionStarted)'
$fault = Guard $faultActive 'udpTransport!=null&&!listenFailed'

$fixture = @(
'using System; using System.Collections.Generic; namespace EtgMultiplayer {'
'using TransportKind = EtgMultiplayer.EtgMultiplayerPlugin.TransportKind;'
(TypeNode 'Core' 'IHostTransportBinding').ToString()
$state.ToString()
'public interface ITransport { TransportState State { get; } }'
'public sealed class CompositeHostTransport : ITransport {'
(MembersText $comp @('udpBackend','steamBackend','CompositeHostTransport','HasUdp','HasSteam','IsBackendAlive','State'))
'}'
$core.ToString()
'internal class Stub : ITransport { public TransportState State { get; set; } }'
'internal sealed class UdpTransport : Stub { }'
'public partial class EtgMultiplayerPlugin : IHostTransportBinding {'
(MembersText $heart @('Udp','ListenFailed','Active'))
(MembersText $heart @('TransportKind','udpTransport','hostTransportSelection','hybridHostTransport','boundReceiveTransport','activeTransport','activeTransportKind','UsesSteamTransport','UsesUdpTransport','TransportReady','UseUdpTransport','UseSteamTransport','UseHybridHostTransport'))
"void AfterListen() { $start }"
"void AfterLeave() { $hostLeave $idle }"
"void DetachSockets() { $($sockets[0]) $($sockets[1]) }"
"void DetachLegacy() { $($legacyOwner.Body.Statements[0]) $legacy }"
"void AfterNoLobbyFault() { $fault }"
@'
    private sealed class UdpSlot { public UdpTransport Current; }
    private readonly UdpSlot sessionUdp = new UdpSlot();
    private enum SteamLobbyPhase { Idle, Unavailable, Busy }
    private sealed class Lobby { public SteamLobbyPhase Phase; }
    private Lobby steamLobby;
    private ITransport chosenSteam, steamSocketsTransport, steamTransport;
    private bool sessionStarted, hosting, HasManualPeer, listenFailed;
    private int installs;
    private void InstallSteamTransport() { installs++; }
    private ITransport SelectedSteamTransportInstance() { return chosenSteam; }
    private static string TransportName(TransportKind k) { return k.ToString(); }
    private void LogBoth(string ignored) { }
    private sealed class Coalescer { public Action Notice; public void Clear() { Notice(); } }
    private sealed class Seen { public string Event; public TransportKind Kind; public ITransport Active; public CompositeHostTransport Hybrid; }
    private readonly List<Seen> seen = new List<Seen>();
    private readonly Coalescer stateCoalescer = new Coalescer();
    private EtgMultiplayerPlugin() { stateCoalescer.Notice = delegate { Observe("coalesce"); }; }
    private void Observe(string tag) {
        seen.Add(new Seen { Event=tag, Kind=activeTransportKind, Active=activeTransport, Hybrid=hybridHostTransport });
    }
    private void ClearDeferredDatagrams() { Observe("receive"); }
    private static int checks;
    private static void Check(bool pass, string label) { if (!pass) throw new Exception(label); checks++; }
    private void At(int i, string tag, TransportKind kind, ITransport active, CompositeHostTransport hybrid) {
        Check(seen.Count>i && seen[i].Event==tag && seen[i].Kind==kind && seen[i].Active==active && seen[i].Hybrid==hybrid,
            "binding order at "+i+" ("+tag+", expected "+kind+")");
    }
    private void StateIs(TransportKind kind, ITransport active, CompositeHostTransport hybrid, string label) {
        Check(activeTransportKind==kind && activeTransport==active && hybridHostTransport==hybrid,label);
    }
    private static EtgMultiplayerPlugin HybridScene() {
        var p=new EtgMultiplayerPlugin();
        p.sessionUdp.Current=new UdpTransport { State=TransportState.Listening };
        p.chosenSteam=new Stub { State=TransportState.Connected }; p.steamSocketsTransport=p.chosenSteam;
        Check(p.UseHybridHostTransport(),"both backends select hybrid");
        Check(p.hybridHostTransport!=null && p.hybridHostTransport.HasUdp && p.hybridHostTransport.HasSteam,"composite has both");
        p.StateIs(TransportKind.Hybrid,p.hybridHostTransport,p.hybridHostTransport,"published hybrid");
        p.At(0,"receive",TransportKind.None,null,p.hybridHostTransport);
        Check(p.TransportReady && p.UsesUdpTransport && p.UsesSteamTransport,"read-only routing flags");
        p.seen.Clear(); return p;
    }
    public static int RunProof() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        a.StateIs(TransportKind.None,null,null,"initial A"); b.StateIs(TransportKind.None,null,null,"initial B");
        Check(!ReferenceEquals(a.hostTransportSelection,b.hostTransportSelection),"per-instance owner");
        a.HasManualPeer=true; Check(!a.UseHybridHostTransport() && a.installs==0,"manual peer prevents install");
        a.HasManualPeer=false; Check(!a.UseHybridHostTransport() && !a.UseUdpTransport() && !a.UseSteamTransport() && a.seen.Count==0,"no backend");
        a.sessionUdp.Current=new UdpTransport { State=TransportState.Listening };
        Check(a.UseHybridHostTransport(),"only UDP"); a.StateIs(TransportKind.Udp,a.udpTransport,null,"single UDP");
        a.At(0,"receive",TransportKind.None,null,null);
        a.seen.Clear(); a.steamLobby=new Lobby { Phase=SteamLobbyPhase.Busy };
        Check(!a.UseUdpTransport(),"busy lobby blocks even UDP fast path");
        a.steamLobby.Phase=SteamLobbyPhase.Idle; a.hosting=true;
        Check(a.UseUdpTransport() && !a.UseSteamTransport() && a.seen.Count==0,"bound fast path / refuse switch");
        a.hosting=false; a.steamLobby.Phase=SteamLobbyPhase.Unavailable;
        a.chosenSteam=new Stub { State=TransportState.Connected };
        Check(a.UseSteamTransport(),"explicit Steam"); a.StateIs(TransportKind.Steam,a.chosenSteam,null,"Steam selected");
        a.At(0,"receive",TransportKind.Udp,a.udpTransport,null); a.seen.Clear();
        a.sessionStarted=true; Check(a.UseSteamTransport() && !a.UseUdpTransport(),"in-run fast path / reject UDP");
        a.AfterListen(); Check(a.seen.Count==0 && a.activeTransport==a.chosenSteam,"successful listen preserves Steam");
        a.sessionStarted=false; a.AfterLeave(); a.StateIs(TransportKind.Udp,a.udpTransport,null,"idle leave restores UDP");
        a.At(0,"coalesce",TransportKind.Steam,a.chosenSteam,null); a.At(1,"receive",TransportKind.Steam,a.chosenSteam,null);
        b.StateIs(TransportKind.None,null,null,"B unchanged through A switch/leave");
        b.sessionUdp.Current=new UdpTransport { State=TransportState.Connected }; b.AfterListen();
        b.StateIs(TransportKind.Udp,b.udpTransport,null,"initial listen selects UDP");

        foreach (TransportState state in new TransportState[] { TransportState.Closed,TransportState.Failed,TransportState.Listening }) {
            var p=new EtgMultiplayerPlugin(); p.sessionUdp.Current=new UdpTransport { State=state }; p.listenFailed=state==TransportState.Listening;
            Check(!p.UseHybridHostTransport() && p.seen.Count==0,"unavailable UDP cannot bind alone "+state);
            p.chosenSteam=new Stub { State=TransportState.Connected };
            Check(p.UseHybridHostTransport(),"Steam with unusable UDP "+state); p.StateIs(TransportKind.Steam,p.chosenSteam,null,"no composite");
        }
        var single=new EtgMultiplayerPlugin(); single.chosenSteam=new Stub { State=TransportState.Connected };
        Check(single.UseHybridHostTransport() && single.UseSteamTransport(),"Steam only, no UDP");
        single.steamSocketsTransport=new Stub(); single.seen.Clear(); single.DetachSockets();
        single.StateIs(TransportKind.Steam,single.chosenSteam,null,"unrelated socket leaves active Steam"); single.At(0,"coalesce",TransportKind.Steam,single.chosenSteam,null);
        single.steamTransport=single.steamSocketsTransport; single.DetachLegacy(); single.StateIs(TransportKind.Steam,single.chosenSteam,null,"unrelated legacy ignored");
        single.steamTransport=single.chosenSteam; single.seen.Clear(); single.DetachLegacy();
        single.At(0,"receive",TransportKind.Steam,single.chosenSteam,null); single.StateIs(TransportKind.None,null,null,"legacy unbound");
        Check(single.UseSteamTransport(),"Steam reselect"); single.steamSocketsTransport=single.chosenSteam; single.seen.Clear(); single.DetachSockets();
        single.At(0,"receive",TransportKind.Steam,single.chosenSteam,null); single.At(1,"coalesce",TransportKind.None,null,null);
        single.StateIs(TransportKind.None,null,null,"matching sockets unbound");

        var h=HybridScene(); var first=h.hybridHostTransport;
        Check(h.UseHybridHostTransport() && h.hybridHostTransport==first && h.seen.Count==0,"live composite reused; no receive clear");
        ((Stub)h.chosenSteam).State=TransportState.Failed; h.chosenSteam=new Stub { State=TransportState.Connected };
        Check(h.UseHybridHostTransport() && h.hybridHostTransport!=first,"replace composite with dead former Steam");
        h.At(0,"receive",TransportKind.Hybrid,first,h.hybridHostTransport);
        var current=h.hybridHostTransport; h.chosenSteam=null;
        Check(h.UseHybridHostTransport(),"lost Steam falls back"); h.StateIs(TransportKind.Udp,h.udpTransport,current,"single selector retains cached composite");
        h.seen.Clear(); h.AfterLeave(); h.StateIs(TransportKind.Udp,h.udpTransport,null,"idle leave retires cached composite");
        h.At(0,"coalesce",TransportKind.Udp,h.udpTransport,current); Check(h.seen.Count==1,"same active transport never re-clears receive");

        for (int mode=0; mode<3; mode++) {
            var p=HybridScene(); var old=p.hybridHostTransport;
            if (mode==1) p.listenFailed=true; if (mode==2) p.sessionUdp.Current=null;
            p.DetachSockets(); var kind=mode==0 ? TransportKind.Udp : TransportKind.None;
            ITransport active=mode==0 ? p.udpTransport : null;
            p.At(0,"receive",TransportKind.Hybrid,old,null); p.At(1,"coalesce",kind,active,null);
            p.StateIs(kind,active,null,"sockets teardown UDP availability "+mode);
        }
        var leave=HybridScene(); var before=leave.hybridHostTransport;
        leave.sessionStarted=true; leave.AfterLeave(); Check(leave.seen.Count==0,"active client session not switched");
        leave.sessionStarted=false; leave.HasManualPeer=true; leave.AfterLeave(); Check(leave.seen.Count==0,"manual target not switched");
        leave.HasManualPeer=false; leave.listenFailed=true; leave.AfterLeave(); Check(leave.seen.Count==0,"idle unavailable UDP not selected");
        leave.hosting=true; leave.AfterLeave(); // Host hybrid historically uses UDP presence, not listenFailed.
        leave.At(0,"coalesce",TransportKind.Hybrid,before,before); leave.At(1,"receive",TransportKind.Hybrid,before,before);
        leave.StateIs(TransportKind.Udp,leave.udpTransport,null,"host leaves hybrid");
        var f=HybridScene(); var retired=f.hybridHostTransport; f.udpTransport.State=TransportState.Failed;
        Check(f.UseHybridHostTransport(),"Steam fallback"); f.StateIs(TransportKind.Steam,f.chosenSteam,retired,"single Steam keeps composite until retirement");
        f.seen.Clear(); f.listenFailed=true; f.AfterNoLobbyFault(); Check(f.seen.Count==0,"fault without usable UDP leaves binding for uninstall");
        f.listenFailed=false; f.AfterNoLobbyFault(); f.At(0,"coalesce",TransportKind.Steam,f.chosenSteam,retired); f.At(1,"receive",TransportKind.Steam,f.chosenSteam,retired);
        f.StateIs(TransportKind.Udp,f.udpTransport,null,"fault recovery publishes UDP then drops composite");
        b.StateIs(TransportKind.Udp,b.udpTransport,null,"independent B still bound");
        return checks;
    }
} }
'@
) -join [Environment]::NewLine

# PS7 Add-Type without -OutputAssembly emits and loads the projected assembly in memory.
Add-Type -TypeDefinition $fixture -CompilerOptions @('/langversion:5')
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::RunProof()
Write-Output "PASS T3-P2-W6-03 RoslynSrc=$($files.Count) core=1 privateFields=2 readonlyFacades=2 outsideReaderFiles=$($readers.Count) coreWrites=$($counts.CoreWrites) externalWrites=0 refOut=0 mutableCollectionEscapes=0 negative=$neg/$($controls.Count) CSharp5Checks=$n"
