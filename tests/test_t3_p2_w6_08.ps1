#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opt = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src = (Resolve-Path "$PSScriptRoot/../src").Path
$transfer = 'Session/EtgMultiplayerCheckpointTransfer.cs'
$reconnect = 'Session/EtgMultiplayerReconnect.cs'
$names = 'hostCheckpointBarrier','lastClientCheckpoint'
$parts = @{}
$readers = @{}
function Scan([string]$code, [string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($code,$opt,$path)
    if ($code -cnotmatch 'hostCheckpointBarrier|lastClientCheckpoint|CheckpointBarrierReleaseCore|\\[uU]') { return }
    $r = $tree.GetRoot()
    $core = $null
    if ($path -cin @($transfer,$reconnect)) {
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
        $parts[$path] = $r.Members[0].Members[0]
        if ($path -ceq $transfer) {
            $core = $parts[$path].Members | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CheckpointBarrierReleaseCore' }
            if (!$core -or $core.Modifiers.ToString() -cne 'private sealed') { throw 'missing single writer' }
        }
    }
    foreach ($tr in $r.DescendantTrivia()) {
        if ($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'hostCheckpointBarrier|lastClientCheckpoint|\\[uU]') { throw "unaudited conditional identifier: $path" }
    }
    foreach ($t in $r.DescendantTokens()) {
        $n = $t.Parent
        if ($t.ValueText -cnotin $names -or ($core -and $core.Span.Contains($t.Span))) { continue }
        if ($n -is [PropertyDeclarationSyntax] -and $path -ceq $transfer -and $n.Identifier.ValueText -ceq 'hostCheckpointBarrier' -and $n.AccessorList.Accessors.Count -eq 1 -and $n.AccessorList.Accessors[0].Keyword.ValueText -ceq 'get') { continue }
        if ($n -isnot [IdentifierNameSyntax]) { throw "unexpected declaration: $path $n" }
        foreach ($p in $n.Ancestors()) {
            if (($p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Contains($t.Span)) -or
                ($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -cin 'ref','out','in') -or
                ($p -is [PrefixUnaryExpressionSyntax] -and $p.OperatorToken.Text -cin '++','--','&') -or
                ($p -is [PostfixUnaryExpressionSyntax] -and $p.OperatorToken.Text -cin '++','--') -or $p -is [RefExpressionSyntax]) { throw "external write/ref: $path $p" }
            if ($p -is [StatementSyntax] -or $p -is [MemberDeclarationSyntax]) { break }
        }
        if ($t.ValueText -ceq 'lastClientCheckpoint') { throw "private client ID referenced externally: $path" }
        if ($path -cnotin @($transfer,$reconnect)) { $readers[$path] = 1 + $readers[$path] }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter '*.cs')
foreach ($f in $files) { Scan ([IO.File]::ReadAllText($f.FullName)) ([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')) }
$expectedReaders = 'EtgMultiplayerHostContinuation','EtgMultiplayerPickups','EtgMultiplayerScoreboard','EtgMultiplayerMidRunJoin','EtgMultiplayerHiddenFloorEntries'
$observedReaders = @($readers.Keys | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) })
if (Compare-Object $expectedReaders $observedReaders -CaseSensitive) { throw "external reader set: $observedReaders" }
$negative = 'hostCheckpointBarrier=null;', 'this.hostCheckpointBarrier+=null;', 'M(ref this.hostCheckpointBarrier);', 'M(out lastClientCheckpoint);', '++\u006castClientCheckpoint;'
foreach ($bad in $negative) {
    try { Scan "class Negative{void Bad(){ $bad }}" 'Negative.cs' }
    catch { if ($_.Exception.Message -like 'external write/ref:*') { continue }; throw }
    throw "negative control missed: $bad"
}
function Member($path,$name) {
    $m = @($parts[$path].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($m.Count -ne 1) { throw "$path : expected one $name" }
    $m[0]
}
function Field($name) {
    $m = @($parts[$transfer].Members | Where-Object { $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq $name })
    if ($m.Count -ne 1) { throw "expected field $name" }
    $m[0].ToString()
}
$core = Member $transfer 'CheckpointBarrierReleaseCore'
$fields = @(foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax]) {
        if ($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cnotin 'Guid','HostCheckpointBarrier') { throw "unexpected field $m" }
        $m.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }
    } elseif ($m -is [PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cne 'HostCheckpointBarrier' -or $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') { throw "unexpected exposed state $m" }
    } elseif ($m -is [MethodDeclarationSyntax]) {
        if ($m.ReturnType.ToString() -cnotin 'void','bool' -or $m.ParameterList.ToString() -cmatch '\b(ref|out)\b') { throw "unexpected core escape $m" }
    } else { throw "unexpected core member $m" }
})
if ($fields.Count -ne 2 -or (Compare-Object $names $fields -CaseSensitive)) { throw "incorrect core fields $fields" }
$owner = Field 'checkpointRelease'
if ($owner -cne 'private readonly CheckpointBarrierReleaseCore checkpointRelease = new CheckpointBarrierReleaseCore();') { throw 'core not instance-owned' }
$facade = Member $transfer 'hostCheckpointBarrier'
if ($facade.AccessorList.Accessors[0].Body.Statements[0].Expression.ToString() -cne 'checkpointRelease.HostBarrier') { throw 'incorrect reader facade' }
function Ordered($node,[string[]]$terms) {
    $s=$node.ToString(); $pos=0
    foreach ($term in $terms) { $i=$s.IndexOf($term,$pos,[StringComparison]::Ordinal); if ($i -lt 0) { throw "missing/misordered: $term" }; $pos=$i+$term.Length }
}
Ordered (Member $transfer 'TryBeginHostCheckpoint') @('if (hostCheckpointBarrier != null)','barrier.roster.Add(','checkpointRelease.BeginHostBarrier(barrier);','rescueChannels.Clear();')
Ordered (Member $transfer 'HandleCheckpointPacket') @('checkpointRelease.IsReleasedClientCheckpoint(id)','clientCheckpointBarrier = new ClientCheckpointBarrier')
Ordered (Member $transfer 'CompleteCheckpointBarrier') @('foreach (Peer peer in barrier.roster.Values)','SendTo(','checkpointRelease.ReleaseHostBarrier();','if (!CheckpointLocalBlocked) ReleaseRecoveryProtection();','checkpointLoadBypass = true;','finally { checkpointLoadBypass = false; }')
# Project the contiguous real slot-transition statements only. No file reads or game calls are executed.
$slot = (Member $reconnect 'RefreshRecoverySaveSlot').Body.Statements
$lines = @($slot | ForEach-Object { $_.ToString() })
$first = [Array]::IndexOf($lines,'checkpointHandoff.ResetSlotCheckpoints();')
$last = [Array]::IndexOf($lines,'clientRecoveryGate.DiscardJournal();')
if ($first -lt 0 -or $last -le $first) { throw 'slot projection anchors' }
$fixture = @(
'using System; using System.Collections.Generic; public class CheckpointReleaseProbe {'
$core.ToString()
$owner
$facade.ToString()
(Field 'clientCheckpointBarrier')
(Member $transfer 'CheckpointLocalBlocked').ToString()
(Member $transfer 'ReleaseClientCheckpoint').ToString()
(Member $transfer 'CancelCheckpointTransactions').ToString()
'void ChangeSlot(){'
$lines[$first..$last]
'}'
@'
class Floor { public uint epoch=7; public int generation=8; }
class Peer { public int assignedSlot,handle; public Guid processIdentity; }
class HostCheckpointBarrier { public Floor floor=new Floor(); public Guid id=Guid.NewGuid(); public Dictionary<Guid,Peer> roster=new Dictionary<Guid,Peer>(); }
class ClientCheckpointBarrier { public Guid id; }
const byte CheckpointCancel=8;
Guid participantId=Guid.NewGuid(), token=Guid.NewGuid();
bool recoveryRuntimeEnabled=true, hostContinuationPending, clientHostResumeRequired, ClientRecoveryBlocked, failSend;
List<string> events=new List<string>();
Hooks checkpointHandoff, checkpointNativeRestores, clientRecoveryGate;
class Hooks {
    CheckpointReleaseProbe p; public Hooks(CheckpointReleaseProbe p){ this.p=p; }
    public void DiscardPending(){p.Note("discard");} public void ResetSlotCheckpoints(){p.Note("slot");}
    public void RetireNativeRestores(){p.Note("retire");} public void Clear(){p.Note("clear");} public void DiscardJournal(){p.Note("journal");}
}
CheckpointReleaseProbe(){ checkpointHandoff=checkpointNativeRestores=clientRecoveryGate=new Hooks(this); }
void ResetClientHostContinuation(){Note("continuation");}
void ReleaseRecoveryProtection(){Note("unprotect");}
void Note(string step){ events.Add(step+(hostCheckpointBarrier==null?"-":"H")+(clientCheckpointBarrier==null?"-":"C")+(checkpointRelease.IsReleasedClientCheckpoint(token)?"R":"-")); }
Guid BuildCheckpointPacket(byte kind,byte slot,uint epoch,int floor,Guid id,Guid host,Guid process,object sender,int offset){
    Check(kind==8 && hostCheckpointBarrier!=null && hostCheckpointBarrier.id==id && epoch==7 && floor==8 && host==participantId && hostCheckpointBarrier.roster[process].assignedSlot==slot && sender==null && offset==0,"cancel packet");
    return process;
}
void SendTo(Guid process,int handle){Check(hostCheckpointBarrier.roster[process].handle==handle,"recipient");Note("notify");if(failSend)throw new InvalidOperationException();}
void Start(){
    var host=new HostCheckpointBarrier(); for(int i=1;i<=2;i++){var peer=new Peer{assignedSlot=i,handle=i,processIdentity=Guid.NewGuid()};host.roster.Add(peer.processIdentity,peer);}
    checkpointRelease.BeginHostBarrier(host); Check(Object.ReferenceEquals(host,hostCheckpointBarrier),"published host identity"); clientCheckpointBarrier=new ClientCheckpointBarrier{id=token};
}
static int checks;
static void Check(bool ok,string what){if(!ok)throw new Exception(what);++checks;}
void Trace(string want){var actual=String.Join(",",events);Check(actual==want,want+" != "+actual);events.Clear();}
public static int Run(){
    var a=new CheckpointReleaseProbe(); var b=new CheckpointReleaseProbe();
    Check(a.hostCheckpointBarrier==null && a.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty) && !a.checkpointRelease.IsReleasedClientCheckpoint(a.token),"defaults");
    a.Start();Check(b.hostCheckpointBarrier==null && b.checkpointRelease.IsReleasedClientCheckpoint(Guid.Empty),"host isolation");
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
}}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
$count = [CheckpointReleaseProbe]::Run()
"PASS T3-P2-W6-08: Roslyn files=$($files.Count); fields=2->2 private in 1 core; external writes/ref-out/direct collection returns=0/0/0; external readers=$($readers.Count) sites=$(($readers.Values | Measure-Object -Sum).Sum); negatives=$($negative.Count); C#5 runtime checks=$count"
