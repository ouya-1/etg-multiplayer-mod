# W14-02: audit all product partials, then execute projected production code (no game or disk assembly).
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$root = Split-Path -Parent $PSScriptRoot
$pickup = 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs'
$core = 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupOutcomeCapacityGateCore.cs'
$session = 'src/Session/EtgMultiplayerSession.cs'
$raw = 'pickupOutcomeCapacityBlocked'
$owner = 'pickupOutcomeCapacityGate'
$type = 'PickupOutcomeCapacityGateCore'
$methods = @{}
$hashes = @{
    CommitHostPickup = 'D68BC49A366D9A9240F92AB28CA1BBC574F186FD395F117C365880CDF31A1789'
    CommitDirectHostPickup = 'A184B03BFDB86D11465377D1F30F8827D32811B593E54262F8D7E37361B01793'
    HasHostPickupCapacity = 'AE41CAD63F6219620E68697B1E7E244C9C92A74EB65C5D3EDA22225545F869E5'
    HandlePickupAck = 'C15EF6D5B79C74BB25EAA8D777C733F9599F9BA0D343A7B85BA641BED4A2680C'
    ResetPickupSession = '6B524B31AC539BD069B8CB2F09325B8DDD9DD1189CCA02D022EA20075A548CB4'
    ReleaseDepartedSeat = 'D691ABEFF3B321D250C4599425685796EB6EA3CCA12978B0A3069F1A85864E92'
}
function Tokens($node) { [string]::Join(' ',[string[]]@($node.DescendantTokens() | ForEach-Object { $_.Text })) }
function Check($ok, [string]$why) { if (-not $ok) { throw $why } }
function Audit($syntax,[string]$path) {
    foreach ($tok in $syntax.DescendantTokens()) {
        $id = $tok.ValueText
        if ($tok.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) {continue}
        if ($id -ceq $raw) {
            $node=$tok.Parent
            while ($null -ne $node -and -not ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax])) {$node=$node.Parent}
            if ($path -cne $core -or $null -eq $node -or $node.Identifier.Text -cne $type) { throw "outside raw: $path" }
            $script:rawCount++
        } elseif ($id -ceq $owner) {
            $p=$tok.Parent
            if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
                Check ($path -ceq $pickup -and (Tokens $p.Parent.Parent) -ceq 'private readonly PickupOutcomeCapacityGateCore pickupOutcomeCapacityGate = new PickupOutcomeCapacityGateCore ( ) ;') 'owner declaration'
                $script:decl=$p.Parent.Parent.ToString()
                $script:ownerDecl++
            } else {
                $access=$p.Parent
                Check (($path -ceq $pickup -or $path -ceq $session) -and $access -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $access.Expression.ToString() -ceq $owner) 'outside owner/escape'
                $api=$access.Name.ToString()
                Check ($api -cin 'IsBlocked','RememberFailedReclaim','InvalidateFailedReclaim') 'unexpected gate access'
                if ($api -ceq 'IsBlocked') {Check ($access.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) 'raw gate read context'}
                else {Check ($access.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $access.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) 'gate call/escape'}
                $script:uses++
            }
        } elseif ($id -ceq $type) {
            Check ($path -ceq $core -or $path -ceq $pickup) 'external Core type'
            $script:typeCount++
        }
    }
}
$rawCount=0; $uses=0; $ownerDecl=0; $typeCount=0; $decl=''; $coreDecl=''; $constants=@()
$files=@(Get-ChildItem -LiteralPath (Join-Path $root src) -Recurse -Filter '*.cs' -File)
Check ($files.Count -gt 0) 'empty source index'
foreach ($f in $files) {
    Check (-not ($f.Attributes -band [IO.FileAttributes]::ReparsePoint)) 'linked source'
    $path=[IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/')
    $source=[IO.File]::ReadAllText($f.FullName)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt,$path)
    $syntax=$tree.GetRoot()
    # A bare identifier, qualified access or escaped C# identifier must hit this sieve.
    if ($source -cmatch 'pickupOutcomeCapacityBlocked|pickupOutcomeCapacityGate|PickupOutcomeCapacityGateCore|\\[uU]|[\p{Cf}]') {
        Audit $syntax $path
    }
    if ($path -cin $core,$pickup,$session) {
        Check (@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count -eq 0) "syntax: $path"
        foreach ($n in $syntax.DescendantNodes()) {
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $hashes.ContainsKey($n.Identifier.Text)) {
                Check (-not $methods.ContainsKey($n.Identifier.Text)) 'duplicate method'
                $methods[$n.Identifier.Text]=$n
            } elseif ($path -ceq $core -and $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $n.Identifier.Text -ceq $type) {
                Check ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $n.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax]) 'Core namespace owner'
                Check (($n.Modifiers.Text -join ' ') -ceq 'internal sealed' -and $n.Members.Count -eq 4) 'Core surface'
                Check ((Tokens $n.Members[0]) -ceq 'private bool pickupOutcomeCapacityBlocked ;') 'default false, private instance field'
                Check ((Tokens $n.Members[1]) -ceq 'internal bool IsBlocked { get { return pickupOutcomeCapacityBlocked ; } }') 'getter only'
                $coreDecl=$source
            } elseif ($path -ceq $pickup -and $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $n.Declaration.Variables[0].Identifier.Text -cin 'PickupSpawnCapacity','PickupOutstandingCapacity') {
                $constants += $n.ToString()
            }
        }
    }
}
Check ($rawCount -eq 4 -and $ownerDecl -eq 1 -and $uses -eq 7 -and $typeCount -eq 3 -and $coreDecl -and $constants.Count -eq 2 -and $methods.Count -eq 6) "inventory raw=$rawCount owner=$ownerDecl sites=$uses types=$typeCount"
# Pin the complete token sequence (including guard order, callbacks, try/finally and packet code)
# of each original method, undoing only this migration's three kinds of gate operation.
foreach ($name in $hashes.Keys) {
    $tokens=(Tokens $methods[$name]).Replace('pickupOutcomeCapacityGate . IsBlocked',$raw).Replace('pickupOutcomeCapacityGate . InvalidateFailedReclaim ( )',"$raw = false").Replace('pickupOutcomeCapacityGate . RememberFailedReclaim ( )',"$raw = true")
    $digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($tokens)))
    Check ($digest -ceq $hashes[$name]) "method order/body: $name"
}
$neg=0
foreach ($bad in 'pickupOutcomeCapacityBlocked = true;','Keep(ref pickupOutcomeCapacityBlocked);','Keep(out pickupOutcomeCapacityBlocked);','Escape(pickupOutcomeCapacityGate);') {
    $caught=$false
    try { Audit ([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Bad {void X(){ $bad }}",$opt).GetRoot()) 'src/bad.cs' }
    catch { if ($_.Exception.Message -match '^outside (raw|owner)') {$caught=$true} else {throw} }
    Check $caught "negative did not fire: $bad"; $neg++
}
# Extract the actual adjacent statements or complete guarded block; hashes above cover their callers.
function Pair([string]$method,[string]$first) {
    $xs=$methods[$method].Body.Statements
    for ($i=0;$i -lt $xs.Count-1;$i++) {
        if ($xs[$i].ToString() -ceq $first) {
            Check ($xs[$i+1].ToString() -ceq 'pickupOutcomeCapacityGate.InvalidateFailedReclaim();') "$method adjacency"
            return ($xs[$i].ToString()+' '+$xs[$i+1].ToString())
        }
    }
    throw "missing statement: $method"
}
$reg1=Pair 'CommitHostPickup' 'pickupOutcomes[entry.netId] = outcome;'
$reg2=Pair 'CommitDirectHostPickup' 'pickupOutcomes[netId] = outcome;'
$teardown=Pair 'ResetPickupSession' 'pickupOutcomes.Clear();'
$depart=@($methods.ReleaseDepartedSeat.Body.Statements|Where-Object {$_.ToString().Contains('pickupOutcomeCapacityGate')})
Check ($depart.Count -eq 1) 'identity guard'
$code=@"
using System;
using System.Collections;
using System.Collections.Generic;
using PeerHandle = System.Int32;
using EtgMultiplayer;
$coreDecl
public class W14PickupGateProjection {
$decl
$($constants -join [Environment]::NewLine)
private bool IsClient;
private Guid participantId = Guid.NewGuid();
private class Peer { public int assignedSlot; public Guid participantId; }
private class PickupOutcome { public HashSet<Guid> beneficiaries=new HashSet<Guid>(), acknowledged=new HashSet<Guid>(); }
private class NetPickup { public int netId; }
private class Rows : IEnumerable<KeyValuePair<int,PickupOutcome>> {
  private Dictionary<int,PickupOutcome> d=new Dictionary<int,PickupOutcome>();
  public int Scans, Removes, CountReads;
  public bool FailRemove;
  public Action OnClear, OnValues, OnSet;
  public int Count { get { CountReads++; return d.Count; } }
  public IEnumerable<PickupOutcome> Values { get { if(OnValues!=null)OnValues();return d.Values; } }
  public PickupOutcome this[int id] {set { if(OnSet!=null)OnSet(); d[id]=value; }}
  public bool TryGetValue(int id,out PickupOutcome row){return d.TryGetValue(id,out row);}
  public bool Remove(int id){Removes++;return !FailRemove && d.Remove(id);}
  public void Clear(){if(OnClear!=null)OnClear();d.Clear();}
  public IEnumerator<KeyValuePair<int,PickupOutcome>> GetEnumerator(){Scans++;return d.GetEnumerator();}
  IEnumerator IEnumerable.GetEnumerator(){return GetEnumerator();}
}
private Rows pickupOutcomes=new Rows();
private Dictionary<int,NetPickup> netPickupsById=new Dictionary<int,NetPickup>();
private Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
$($methods.HasHostPickupCapacity.ToString())
$($methods.HandlePickupAck.ToString())
private void Register(NetPickup entry,PickupOutcome outcome){$reg1}
private void Direct(int netId,PickupOutcome outcome){$reg2}
private void Depart(Guid identity){$($depart[0].ToString())}
private void Tear(){ $teardown }
private bool Blocked {get{return pickupOutcomeCapacityGate.IsBlocked;}}
private static int checks;
private static void C(bool p,string name){if(!p)throw new Exception(name); checks++;}
private static byte[] Packet(int id){byte[] b=new byte[12];Array.Copy(BitConverter.GetBytes(id),0,b,8,4);return b;}
public static int Verify(){
  checks=0; var a=new W14PickupGateProjection();var b=new W14PickupGateProjection();
  C(!a.Blocked && !b.Blocked,"defaults");
  int cap=PickupOutstandingCapacity;
  C(!a.HasHostPickupCapacity(cap+1) && a.Blocked && !b.Blocked && a.pickupOutcomes.Scans==1 && a.pickupOutcomes.Removes==0,"over cap no candidate");
  C(!a.HasHostPickupCapacity(cap+1) && a.pickupOutcomes.Scans==1,"cached overage");
  C(a.HasHostPickupCapacity(cap) && a.Blocked,"room before latch");
  for(int i=0;i<PickupSpawnCapacity;++i)a.netPickupsById[i]=new NetPickup();
  int reads=a.pickupOutcomes.CountReads;
  C(!a.HasHostPickupCapacity(1) && a.pickupOutcomes.CountReads==reads,"generation cap before room");
  a.IsClient=true; C(a.HasHostPickupCapacity(cap+10) && a.pickupOutcomes.CountReads==reads && a.Blocked,"client bypass");
  a.IsClient=false;a.netPickupsById.Clear();
  var entry=new NetPickup{netId=77};var row=new PickupOutcome();Guid remote=Guid.NewGuid();row.beneficiaries.Add(remote);
  a.pickupOutcomes.OnSet=delegate{C(a.Blocked,"registration stores first");};
  a.Register(entry,row);C(!a.Blocked,"host registration opens");
  C(!a.HasHostPickupCapacity(cap) && a.Blocked && a.pickupOutcomes.Removes==0,"unacknowledged cannot reclaim");
  a.Direct(77,row);C(!a.Blocked,"direct registration opens");
  C(!a.HasHostPickupCapacity(cap),"reblock");
  a.HandlePickupAck(Packet(77),11); C(a.Blocked,"unknown peer");
  a.peers[11]=new Peer{assignedSlot=0,participantId=remote};
  a.HandlePickupAck(Packet(77),11); C(a.Blocked,"invalid slot");
  a.peers[11].assignedSlot=1;a.HandlePickupAck(Packet(78),11);C(a.Blocked,"unknown result");
  a.HandlePickupAck(Packet(77),11); C(!a.Blocked && row.acknowledged.Contains(remote),"new ACK opens");
  a.pickupOutcomes.FailRemove=true;
  C(!a.HasHostPickupCapacity(cap) && a.Blocked && a.pickupOutcomes.Removes==1,"remove failure blocks");
  a.HandlePickupAck(Packet(77),11);C(a.Blocked,"duplicate ack retains block");
  a.pickupOutcomes.OnValues=delegate{C(!a.Blocked && row.beneficiaries.Contains(remote) && row.acknowledged.Contains(remote),"unlatch before beneficiary removal");};
  a.Depart(Guid.Empty);C(a.Blocked && row.beneficiaries.Contains(remote),"empty identity no reset");
  a.Depart(remote);C(!a.Blocked && !row.beneficiaries.Contains(remote) && !row.acknowledged.Contains(remote),"departure removes both");
  a.pickupOutcomes.OnValues=null;a.pickupOutcomes.FailRemove=false;
  C(a.HasHostPickupCapacity(cap) && a.pickupOutcomes.Count==0 && !a.Blocked,"successful reclaim");
  var pending=new PickupOutcome();pending.beneficiaries.Add(remote);var own=new PickupOutcome();own.beneficiaries.Add(b.participantId);
  b.Direct(1,pending);b.Direct(2,own);b.Direct(3,new PickupOutcome());
  C(b.HasHostPickupCapacity(cap-1) && b.pickupOutcomes.Removes==2 && b.pickupOutcomes.Count==1 && !b.Blocked,"multiple reclaim preserves pending and ignores own identity");
  for(int i=2;i<=cap;++i)b.Direct(i,pending);
  C(!b.HasHostPickupCapacity(0) && b.Blocked && !a.Blocked,"clamp to one; instances independent");
  bool threw=false;b.pickupOutcomes.OnClear=delegate{throw new InvalidOperationException();};
  try {b.Tear();} catch(InvalidOperationException){threw=true;}
  C(threw && b.Blocked && b.pickupOutcomes.Count==cap,"throwing table clear does not unlatch");
  b.pickupOutcomes.OnClear=delegate{C(b.Blocked,"teardown table before latch");};b.Tear();
  C(!b.Blocked && b.pickupOutcomes.Count==0,"teardown complete");return checks;
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5' -ErrorAction Stop
$checks=[W14PickupGateProjection]::Verify()
Write-Output "PASS W14-02 sources=$($files.Count) immutableOwner=$ownerDecl productionSites=$uses historicalMethods=6 rawOutside=0 rawWritesOutside=0 refOutOutside=0 collectionEscapes=0 negative=$neg CSharp5Runtime=$checks instances=2"
