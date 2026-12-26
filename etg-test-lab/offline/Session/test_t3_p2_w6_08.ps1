#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opt = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$transfer = 'Session/EtgMultiplayerCheckpointTransfer.cs'
$ownerFile = 'World/EtgMultiplayerRoomAdmission.cs'
$reconnect = 'Session/EtgMultiplayerReconnect.cs'
$names = 'hostCheckpointBarrier','lastClientCheckpoint'
$parts = @{}
$readers = @{}
function Scan([string]$code, [string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($code,$opt,$path)
    if ($path -cnotin @($transfer,$ownerFile,$reconnect) -and $code -cnotmatch 'hostCheckpointBarrier|lastClientCheckpoint|CheckpointBarrierReleaseCore|\\[uU]') { return }
    $r = $tree.GetRoot()
    $core = $null
    if ($path -cin @($transfer,$ownerFile,$reconnect)) {
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
        $typeName = if ($path -ceq $transfer) { 'CheckpointTransferFlow' } else { 'EtgMultiplayerPlugin' }
        $types = @($r.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $typeName -and $_.Parent -is [NamespaceDeclarationSyntax] -and $_.Parent.Name.ToString() -ceq 'EtgMultiplayer' })
        if ($types.Count -ne 1) { throw "$path : expected one namespace-level $typeName" }
        $parts[$path] = $types[0]
        if ($path -ceq $transfer -and $types[0].Modifiers.ToString() -cne 'internal static') { throw 'wrong checkpoint flow identity' }
        if ($path -ceq $ownerFile) {
            $cores = @($types[0].Members | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CheckpointBarrierReleaseCore' })
            if ($cores.Count -ne 1 -or $cores[0].Modifiers.ToString() -cne 'private sealed') { throw 'missing single writer' }
            $core = $cores[0]
        }
    }
    foreach ($tr in $r.DescendantTrivia()) {
        if ($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'hostCheckpointBarrier|lastClientCheckpoint|\\[uU]') { throw "unaudited conditional identifier: $path" }
    }
    foreach ($t in $r.DescendantTokens()) {
        $n = $t.Parent
        if ($t.ValueText -cnotin $names -or ($core -and $core.Span.Contains($t.Span))) { continue }
        if ($n -is [PropertyDeclarationSyntax] -and $path -ceq $ownerFile -and $n.Parent.Span.Equals($parts[$path].Span) -and
            $n.Identifier.ValueText -ceq 'hostCheckpointBarrier' -and $n.AccessorList.Accessors.Count -eq 1 -and $n.AccessorList.Accessors[0].Keyword.ValueText -ceq 'get') { continue }
        if ($n -isnot [IdentifierNameSyntax]) { throw "unexpected declaration: $path $n" }
        foreach ($p in $n.Ancestors()) {
            if (($p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Contains($t.Span)) -or
                ($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -cin 'ref','out','in') -or
                ($p -is [PrefixUnaryExpressionSyntax] -and $p.OperatorToken.Text -cin '++','--','&') -or
                ($p -is [PostfixUnaryExpressionSyntax] -and $p.OperatorToken.Text -cin '++','--') -or $p -is [RefExpressionSyntax]) { throw "external write/ref: $path $p" }
            if ($p -is [StatementSyntax] -or $p -is [MemberDeclarationSyntax]) { break }
        }
        if ($t.ValueText -ceq 'lastClientCheckpoint') { throw "private client ID referenced externally: $path" }
        if ($path -cnotin @($ownerFile,$reconnect)) { $readers[$path] = 1 + $readers[$path] }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter '*.cs')
foreach ($f in $files) { Scan ([IO.File]::ReadAllText($f.FullName)) ([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')) }
$expectedReaders = 'EtgMultiplayerHostContinuation','EtgMultiplayerPickups','EtgMultiplayerDeathSummaryRegistry','EtgMultiplayerGhostEquipment','EtgMultiplayerHiddenFloorEntries'
$observedReaders = @($readers.Keys | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) })
if (Compare-Object $expectedReaders $observedReaders -CaseSensitive) { throw "external reader set: $observedReaders" }
$negative = 'hostCheckpointBarrier=null;', 'this.hostCheckpointBarrier+=null;', 'M(ref this.hostCheckpointBarrier);', 'M(out lastClientCheckpoint);', '++\u006castClientCheckpoint;'
foreach ($bad in $negative) {
    try { Scan "class Negative{void Bad(){ $bad }}" 'Negative.cs' }
    catch { if ($_.Exception.Message -like 'external write/ref:*') { continue }; throw }
    throw "negative control missed: $bad"
}
function Child($type,$name) {
    $m = @(foreach ($entry in $type.Members) {
        if ($entry -is [FieldDeclarationSyntax]) {
            if ($entry.Declaration.Variables.Identifier.ValueText -ccontains $name) { $entry }
        } elseif ($entry.Identifier.ValueText -ceq $name) { $entry }
    })
    if ($m.Count -ne 1) { throw "$($type.Identifier.ValueText) : expected one $name" }
    $m[0]
}
function Member($path,$name) { Child $parts[$path] $name }
function Assert-CoreSchema($core) {
    $fields = @(foreach ($m in $core.Members) {
        if ($m -is [FieldDeclarationSyntax]) {
            if ($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cnotin 'System.Guid','HostCheckpointBarrier') {
                $where = $m.GetLocation().GetLineSpan()
                throw "unexpected field at $($where.Path):$($where.StartLinePosition.Line + 1): $m (release core must have exactly two private fields)"
            }
            $m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }
        } elseif ($m -is [PropertyDeclarationSyntax]) {
            if ($m.Type.ToString() -cne 'HostCheckpointBarrier' -or $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') { throw "unexpected exposed state $m" }
        } elseif ($m -is [MethodDeclarationSyntax]) {
            if ($m.ReturnType.ToString() -cnotin 'void','bool' -or $m.ParameterList.ToString() -cmatch '\b(ref|out)\b') { throw "unexpected core escape $m" }
        } else { throw "unexpected core member $m" }
    })
    if ($fields.Count -ne 2 -or (Compare-Object $names $fields -CaseSensitive)) { throw "incorrect core fields $fields" }
}
$core = Member $ownerFile 'CheckpointBarrierReleaseCore'
$owner = (Member $ownerFile 'checkpointRelease').ToString()
if ($owner -cne 'private readonly CheckpointBarrierReleaseCore checkpointRelease = new CheckpointBarrierReleaseCore();') { throw 'core not instance-owned' }
$facade = Member $ownerFile 'hostCheckpointBarrier'
if ($facade.AccessorList.Accessors[0].Body.Statements[0].Expression.ToString() -cne 'checkpointRelease.HostBarrier') { throw 'incorrect reader facade' }
function Ordered($node,[string[]]$terms) {
    $s=$node.ToString(); $pos=0
    foreach ($term in $terms) { $i=$s.IndexOf($term,$pos,[StringComparison]::Ordinal); if ($i -lt 0) { throw "missing/misordered: $term" }; $pos=$i+$term.Length }
}
function OnlyStatement($node,[string]$want) {
    if ($node.Body.Statements.Count -ne 1 -or $node.Body.Statements[0].ToString() -cne $want) { throw "$($node.Identifier) must forward: $want" }
}
OnlyStatement (Member $ownerFile 'TryBeginHostCheckpoint') 'return CheckpointTransferFlow.TryBeginHostCheckpoint(CheckpointPort, floor, next, custom);'
OnlyStatement (Member $ownerFile 'HandleCheckpointPacket') 'CheckpointTransferFlow.HandleCheckpointPacket(CheckpointPort, packet, source);'
OnlyStatement (Member $ownerFile 'CompleteCheckpointBarrier') 'CheckpointTransferFlow.CompleteCheckpointBarrier(CheckpointPort, captured);'
OnlyStatement (Member $ownerFile 'CancelCheckpointTransactions') 'CheckpointTransferFlow.CancelCheckpointTransactions(CheckpointPort);'
OnlyStatement (Member $ownerFile 'ReleaseClientCheckpoint') 'CheckpointTransferFlow.ReleaseClientCheckpoint(CheckpointPort);'
$port = Member $ownerFile 'CheckpointTransferAccess'
OnlyStatement (Child $port 'BeginHost') 'owner.checkpointRelease.BeginHostBarrier((HostCheckpointBarrier)host);'
OnlyStatement (Child $port 'ClearRescues') 'owner.rescueChannels.Clear();'
OnlyStatement (Child $port 'WasReleased') 'return owner.checkpointRelease.IsReleasedClientCheckpoint(id);'
Ordered (Child $port 'LoadBypass') @('get { return owner.checkpointLoadBypass; }','set { owner.checkpointLoadBypass = value; }')
Ordered (Member $transfer 'TryBeginHostCheckpoint') @('if (port.Host != null)','barrier.roster.Add(','port.BeginHost(barrier);','port.ClearRescues();')
Ordered (Member $transfer 'HandleCheckpointPacket') @('port.WasReleased(id)','port.Client = new ClientCheckpointBarrier')
Ordered (Member $transfer 'CompleteCheckpointBarrier') @('foreach (Peer peer in barrier.roster.Values)','SendCheckpointPacket(','port.ReleaseHost();','if (!LocalBlocked(port)) port.Unprotect();','port.LoadBypass = true;','finally { port.LoadBypass = false; }')
Ordered (Member $transfer 'CancelCheckpointTransactions') @('SendCheckpointPacket(','port.ReleaseHost();','port.DiscardPending();','ReleaseClientCheckpoint(port);')
# Project the contiguous real slot-transition statements only. No file reads or game calls are executed.
$slot = (Member $reconnect 'RefreshRecoverySaveSlot').Body.Statements
$lines = @($slot | ForEach-Object { $_.ToString() })
$first = [Array]::IndexOf($lines,'checkpointHandoff.ResetSlotCheckpoints();')
$last = [Array]::IndexOf($lines,'clientRecoveryGate.DiscardJournal();')
if ($first -lt 0 -or $last -le $first) { throw 'slot projection anchors' }
# Project the real flow methods, codec and bridge in their original lexical scopes. Only
# the native records, save callbacks and final packet recipient are test boundaries.
function Read-Type($path,$name) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $path)),$opt,$path)
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($tree.GetRoot().ContainsDiagnostics -or $types.Count -ne 1) { throw "$path : expected one C# 5 $name" }
    $types[0]
}
$wire = Read-Type 'Networking/EtgMultiplayerProtocol.cs' 'WireProtocol'
$deflate = Read-Type 'Session/EtgMultiplayerCheckpointDeflate.cs' 'CheckpointDeflate'
$fixture = @(
'using System; using System.Collections.Generic; using System.Runtime.InteropServices; namespace EtgMultiplayer {'
($parts[$transfer].Parent.Usings | ForEach-Object { $_.ToString() })
'internal static class WireProtocol {'
(Child $wire 'Magic').ToString()
(Child $wire 'Revision').ToString()
'} internal static class CheckpointDeflate {'
(Child $deflate 'HeaderBytes').ToString()
'} internal static class CheckpointTransferFlow {'
$(foreach ($name in 'CheckpointTransferBytes','CheckpointIdentity','sendBuffers','MsgCheckpoint','CheckpointPrepare','CheckpointHeaderSize','HostBarrier','LocalBlocked','BuildCheckpointPacket','SendCheckpointPacket','ReleaseClientCheckpoint','CancelCheckpointTransactions') {
    (Member $transfer $name).ToString()
})
"} public struct PeerHandle { public int id; } public enum SendResult { Sent }"
'public partial class EtgMultiplayerPlugin {'
'internal const int MaxPeers = 3;'
$core.ToString()
$owner
$facade.ToString()
$(foreach ($name in 'HostCheckpointBarrier','ClientCheckpointBarrier','clientCheckpointBarrier','CheckpointPort','CheckpointLocalBlocked','ReleaseClientCheckpoint','CancelCheckpointTransactions') {
    (Member $ownerFile $name).ToString()
})
'internal struct CheckpointTransferAccess {'
$(foreach ($name in 'owner','CheckpointTransferAccess','Host','Client','Enabled','Identity','ContinuationPending','ResumeRequired','RecoveryBlocked','BeginHost','WasReleased','RememberRelease','ReleaseHost','Unprotect','DiscardPending','TrySend') {
    (Child $port $name).ToString()
})
'}'
'void ChangeSlot(){'
$lines[$first..$last]
'}'
@'
internal sealed class FloorDescriptor { public uint epoch=7; public int generation=8; }
internal sealed class Peer { public int assignedSlot; public PeerHandle handle; public Guid processIdentity; }
internal sealed class CheckpointReceiver { }
internal sealed class CheckpointSender { public byte[] bytes,digest; public int rawLength,cursor; }
private sealed class CheckpointPlayer { }
Guid participantId=Guid.NewGuid(), token=Guid.NewGuid();
bool recoveryRuntimeEnabled=true, hostContinuationPending, clientHostResumeRequired, ClientRecoveryBlocked, failSend;
List<string> events=new List<string>();
Hooks checkpointHandoff, checkpointNativeRestores, clientRecoveryGate;
class Hooks {
    EtgMultiplayerPlugin p; public Hooks(EtgMultiplayerPlugin p){ this.p=p; }
    public void DiscardPending(){p.Note("discard");} public void ResetSlotCheckpoints(){p.Note("slot");}
    public void RetireNativeRestores(){p.Note("retire");} public void Clear(){p.Note("clear");} public void DiscardJournal(){p.Note("journal");}
}
EtgMultiplayerPlugin(){ checkpointHandoff=checkpointNativeRestores=clientRecoveryGate=new Hooks(this); }
void ResetClientHostContinuation(){Note("continuation");}
void ReleaseRecoveryProtection(){Note("unprotect");}
void Note(string step){ events.Add(step+(hostCheckpointBarrier==null?"-":"H")+(clientCheckpointBarrier==null?"-":"C")+(checkpointRelease.IsReleasedClientCheckpoint(token)?"R":"-")); }
static Guid ReadId(byte[] packet,int offset){byte[] bytes=new byte[16];Array.Copy(packet,offset,bytes,0,16);return new Guid(bytes);}
SendResult TrySendTo(byte[] packet,PeerHandle handle){
    var process=ReadId(packet,48);
    Check(packet.Length==CheckpointDeflate.HeaderBytes && packet[5]==8 && hostCheckpointBarrier!=null &&
        hostCheckpointBarrier.id==ReadId(packet,16) && BitConverter.ToUInt32(packet,8)==7 && BitConverter.ToInt32(packet,12)==8 &&
        ReadId(packet,32)==participantId && hostCheckpointBarrier.roster[process].assignedSlot==packet[6] &&
        BitConverter.ToInt32(packet,64)==0 && BitConverter.ToInt32(packet,68)==0,"cancel packet");
    Check(hostCheckpointBarrier.roster[process].handle.id==handle.id,"recipient");Note("notify");if(failSend)throw new InvalidOperationException();
    return SendResult.Sent;
}
void Start(){
    var host=new HostCheckpointBarrier {id=Guid.NewGuid(),floor=new FloorDescriptor()};
    for(int i=1;i<=2;i++){var peer=new Peer{assignedSlot=i,handle=new PeerHandle{id=i},processIdentity=Guid.NewGuid()};host.roster.Add(peer.processIdentity,peer);}
    CheckpointPort.BeginHost(host); Check(Object.ReferenceEquals(host,hostCheckpointBarrier),"published host identity"); clientCheckpointBarrier=new ClientCheckpointBarrier{id=token};
}
static int checks;
static void Check(bool ok,string what){if(!ok)throw new Exception(what);++checks;}
void Trace(string want){var actual=String.Join(",",events);Check(actual==want,want+" != "+actual);events.Clear();}
public static int Run(){
    var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
    Check(a.hostCheckpointBarrier==null && a.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty) && !a.checkpointRelease.IsReleasedClientCheckpoint(a.token),"defaults");
    a.Start();Check(b.hostCheckpointBarrier==null && b.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty),"host isolation");
    Check(a.CheckpointLocalBlocked && !b.CheckpointLocalBlocked, "port reads only its owner's barriers");
    a.CancelCheckpointTransactions();a.Trace("notifyHC-,notifyHC-,discard-C-,unprotect--R");
    Check(!a.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty) && a.checkpointRelease.IsReleasedClientCheckpoint(a.token),"remember released ID");
    a.CancelCheckpointTransactions();a.Trace("discard--R,unprotect--R");
    a.ClientRecoveryBlocked=true; a.ReleaseClientCheckpoint();a.Trace("");a.ClientRecoveryBlocked=false;
    Check(b.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty) && !b.checkpointRelease.IsReleasedClientCheckpoint(a.token),"ID isolation");
    b.Start(); b.failSend=true;try{b.CancelCheckpointTransactions();throw new Exception("missing send failure");}catch(InvalidOperationException){}
    b.Trace("notifyHC-");Check(b.hostCheckpointBarrier!=null && b.clientCheckpointBarrier!=null,"send failure precedes clear/discard/release");
    b.ChangeSlot();b.Trace("slotHC-,retire-C-,clear-C-,continuation-C-,unprotect--R,journal---");
    Check(b.hostCheckpointBarrier==null && b.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty) && !b.checkpointRelease.IsReleasedClientCheckpoint(b.token),"slot reset");
    a.ChangeSlot();a.Trace("slot--R,retire--R,clear--R,continuation--R,unprotect--R,journal---");
    Check(a.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty),"old ID cleared without active client"); return checks;
}}}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"Release behavior: C#5 checks=$count; external readers=$($readers.Count); negatives=$($negative.Count). Checking complete release-core field schema."
Assert-CoreSchema $core
"PASS T3-P2-W6-08: Roslyn files=$($files.Count); fields=2->2 private in 1 core; external writes/ref-out/direct collection returns=0/0/0; external readers=$($readers.Count) sites=$(($readers.Values | Measure-Object -Sum).Sum); negatives=$($negative.Count); C#5 runtime checks=$count"
