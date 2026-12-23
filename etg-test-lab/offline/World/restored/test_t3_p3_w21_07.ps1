#requires -Version 7.0
param([switch]$ProductTypecheck,[switch]$IsolateConcurrentTransport)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$exitSource=[IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerNpcTradeDelivery.cs'))
if($exitSource -match '\bpartial\s+class\s+EtgMultiplayerPlugin\b'){throw 'The trade delivery exit still contains a plugin partial.'}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Types($file,[string[]]$names) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root $file)), $opt)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) {throw "C# 5 syntax: $file"}
    foreach ($node in $tree.GetRoot().Members[0].Members) {
        if (!$names -or $node.Identifier.ValueText -cin $names) { $node.ToString() }
    }
}
$parts=@(
  'using System;using System.Collections.Generic;using System.IO;namespace EtgMultiplayer {'
  'internal static class Time { public static float unscaledTime; } internal class PlayerController {} internal class PickupObject {} internal class DebrisObject {} internal sealed partial class CompatPickupWireMap {}'
  Types 'src/World/NpcTradeLedger.cs'
  Types 'src/World/EtgMultiplayerNpcTradeJournalManager.cs'
  Types 'src/World/EtgMultiplayerNpcTradeStorage.cs'
  Types 'src/World/EtgMultiplayerNpcCheckpoint.cs'
  Types 'src/World/EtgMultiplayerNpcHostJournal.cs'
  Types 'src/World/EtgMultiplayerNpcRewardReceipt.cs' @('NpcRewardEvidence')
  Types 'src/Networking/EtgMultiplayerCrestOfferingWire.cs' @('CrestOfferingFrame','CrestOfferingCommand')
  Types 'src/World/EtgMultiplayerNpcTradeDelivery.cs' @('NpcTradeDeliveryCoordinator')
@'
public static class NpcDeliveryFixture {
    struct Port : NpcTradeDeliveryCoordinator.IRestorePort, NpcTradeDeliveryCoordinator.IClaimPort {
        public Guid who, op; public uint epoch; public bool active; public PickupObject registered; public DebrisObject source, landed;
        public Guid Participant { get {return who;} } public Guid Operation { get {return op;} }
        public uint Epoch { get {return epoch;} } public int Floor {get {return 2;}}
        bool NpcTradeDeliveryCoordinator.IRestorePort.Client {get {return true;}}
        bool NpcTradeDeliveryCoordinator.IClaimPort.Client {get {return false;}}
        public bool OriginCurrent {get {return active;}} public bool HasPickup {get {return registered!=null;}}
        public bool HasOwner {get {return true;}} public bool CanUse {get {return true;}}
        public DebrisObject SourceDebris {get {return source;}} public DebrisObject Grounded {get {return landed;}}
        public bool Registered(PickupObject pickup) {return ReferenceEquals(pickup,registered);}
        public void ValidateAssets(NpcTrade trade) {if(trade.id!=op) throw new InvalidDataException();}
    }
    sealed class File {public byte[] bytes;}
    struct Writer : NpcTradeStorageFlow.IHostWriter {
        public File disk; public byte[] next; public int Generation {get{return 3;}} public bool Current {get{return true;}}
        public byte[] CapturePayload(){return next;} public byte[] ReadPrevious(out bool exists){exists=disk.bytes!=null;return disk.bytes;}
        public void ValidatePrevious(byte[] previous){NpcTradeCodec.ValidateSuccessor(NpcTradeCodec.Decode(previous),NpcTradeCodec.Decode(next));}
        public void Write(byte[] bytes){disk.bytes=(byte[])bytes.Clone();}
    }

    sealed class Authority {
        public File disk=new File();
        public List<NpcTrade> candidate;
        public NpcTradeDeliveryCoordinator owner;
        public bool writing, fail, invalidateOnWrite, invalidated;
        public int writes, errors;
    }
    struct CommitPort : NpcTradeDeliveryCoordinator.ICommitPort {
        public Authority a; public Guid host, branch; public uint epoch;
        public bool EnsureLoaded(){return true;} public bool InventoryMismatch{get{return false;}}
        public bool Writing{get{return a.writing;}set{a.writing=value;}}
        public void SetCandidate(List<NpcTrade> next){a.candidate=next;}
        public Guid Participant{get{return host;}} public Guid Branch{get{return branch;}}
        public uint Epoch{get{return epoch;}} public int Floor{get{return 1;}}
        public PlayerController Player{get{return null;}} public object Dungeon{get{return a;}}
        public bool Current(PlayerController p,Guid h,Guid b,uint e,int f){return true;}
        public bool Persist(){
            if(a.fail)return false;
            a.writes++;
            bool ok=NpcTradeStorageFlow.PersistHostJournal(new Writer{disk=a.disk,next=NpcTradeCodec.Encode(a.candidate)});
            if(a.invalidateOnWrite)a.owner.Journal.RecordChange();
            return ok;
        }
        public void InvalidateLoaded(){a.invalidated=true;}
        public void Report(Exception error){a.errors++;}
    }


    sealed class Reward {
        public byte[] bytes;
        public bool valid=true, persist=true, published, routing;
        public bool staleAfterWrite;
        public float retryAt;
        public int binds;
        public object original;
    }
    struct RoutePort : NpcTradeDeliveryCoordinator.IRoutePort<byte[],object> {
        public Reward r; public Guid operation;
        public bool Eligible {get{return !r.published&&!r.routing;}}
        public float RetryAt {get{return r.retryAt;}}
        public void Start(float retry){r.retryAt=retry;r.routing=true;}
        public void Finish(){r.routing=false;}
        public Guid Operation{get{return operation;}}
        public byte[] Validate(NpcTrade trade){return r.valid&&trade!=null?r.bytes:null;}
        public byte[] Encode(byte[] bytes){return (byte[])bytes.Clone();}
        public byte[] EncodeLiveReward(){return r.bytes;}
        public bool Compatible(byte[] bytes){return true;}
        public float PositionX{get{return 1f;}} public float PositionY{get{return 2f;}}
        public bool Persist(){if(r.staleAfterWrite)r.valid=false;return r.persist;}
        public object Find(Guid id){return r.original;}
        public object Bind(NpcTrade trade,byte[] bytes){r.binds++;return r.original=new object();}
        public bool IsOriginal(object value){return ReferenceEquals(r.original,value);}
        public void Publish(NpcTrade trade,object value){r.published=true;}
        public void Report(Exception error){throw error;}
    }

    static void Check(bool yes,string reason){if(!yes)throw new Exception(reason);}
    public static void Run(){
        Port p=new Port{who=Guid.NewGuid(),op=Guid.NewGuid(),epoch=7,active=true,registered=new PickupObject(),source=new DebrisObject()};
        p.landed=p.source;
        Check(NpcTradeDeliveryCoordinator.CanClaim(p,p.registered),"own grounded pickup");
        Check(!NpcTradeDeliveryCoordinator.CanClaim(p,new PickupObject()),"wrong registered pickup");
        p.landed=new DebrisObject();Check(!NpcTradeDeliveryCoordinator.CanClaim(p,p.registered),"wrong debris");
        p.landed=p.source;p.active=false;Check(!NpcTradeDeliveryCoordinator.CanClaim(p,p.registered),"stale origin");p.active=true;
        NpcTrade t=new NpcTrade{id=p.op,host=Guid.NewGuid(),branch=Guid.NewGuid(),participant=p.who,service=Guid.NewGuid(),epoch=p.epoch,floor=1,kind=3};
        Guid id=Guid.NewGuid();t.payments.Add(new NpcTradePayment{id=id,equipment=new byte[]{3},authorized=true,stage=NpcTradePaymentStage.Reserved});
        NpcTradeCodec.MarkPayment(t,id,NpcTradePaymentStage.Paid);NpcTradeCodec.MarkPayment(t,id,NpcTradePaymentStage.Paid);
        Check(t.payments.Count==1,"duplicate debit");NpcTradeCodec.CommitResult(t,42,new byte[]{9,5},1,2);
        NpcTradeCodec.CommitClaim(t,p.who);NpcTradeCodec.CommitClaim(t,p.who);Check(t.claim==NpcTradeClaim.Committed,"duplicate claim");
        byte[] encoded=NpcTradeCodec.Encode(new List<NpcTrade>{t});File disk=new File();
        Writer w=new Writer{disk=disk,next=encoded};Check(NpcTradeStorageFlow.PersistHostJournal(w),"first write");
        w.next=NpcTradeCodec.Encode(new List<NpcTrade>());bool rejected=false;
        try{NpcTradeStorageFlow.PersistHostJournal(w);}catch(InvalidDataException){rejected=true;}
        Check(rejected&&NpcTradeCodec.Same(disk.bytes,encoded),"rollback retains bytes");
        NpcTradeDeliveryCoordinator a=new NpcTradeDeliveryCoordinator(), b=new NpcTradeDeliveryCoordinator();
        HashSet<Guid> recovered=new HashSet<Guid>();p.epoch++;rejected=false;
        try{a.Prepare(p,encoded,recovered);}catch(InvalidDataException){rejected=true;}
        Check(rejected&&a.Journal.Count==0&&a.Journal.Generation==0,"foreign epoch");
        p.epoch--;List<NpcTrade> next=a.Prepare(p,disk.bytes,recovered);Check(a.Journal.Count==0,"prepare only");
        a.Install(next,recovered);Check(NpcTradeCodec.Same(a.Journal.Encode(),encoded)&&b.Journal.Count==0&&b.Journal.Generation==0,"restore bytes and isolation");
        var authority=new Authority{owner=b,fail=true};
        var host=new CommitPort{a=authority,host=t.host,branch=t.branch,epoch=t.epoch};
        Check(!b.Commit(host,next)&&authority.disk.bytes==null&&b.Journal.Count==0&&!authority.writing&&authority.candidate==null,"failed persist rolls back candidate");
        authority.fail=false;
        Check(b.Commit(host,next)&&NpcTradeCodec.Same(authority.disk.bytes,encoded)&&b.PersistedGeneration==b.Journal.Generation,"durable write before publish");
        Check(!b.Commit(host,new List<NpcTrade>())&&authority.errors==1&&authority.writes==1&&NpcTradeCodec.Same(authority.disk.bytes,encoded),"invalid successor cannot touch disk");
        var acknowledgement=b.Journal.Snapshot();NpcTradeCodec.Acknowledge(acknowledgement[0],p.who);
        authority.invalidateOnWrite=true;
        Check(!b.Commit(host,acknowledgement)&&authority.invalidated&&!authority.writing&&authority.candidate==null
            &&b.Journal.At(0).claim==NpcTradeClaim.Committed
            &&NpcTradeCodec.Decode(authority.disk.bytes)[0].claim==NpcTradeClaim.Acknowledged,"raced write forces disk re-read before publish");
        var u=NpcTradeDeliveryCoordinator.WithRewards<Reward,object>();
        var v=NpcTradeDeliveryCoordinator.WithRewards<Reward,object>();
        var native=u.Rewards<Reward,object>();
        var other=v.Rewards<Reward,object>();
        var indexed=new Reward();
        native.ByOperation.Add(t.id,indexed);
        native.ByObject.Add(p.registered,indexed);
        native.DeferredExports.Add(p.registered,new object());
        native.ClaimInFlight=indexed;
        u.InvalidateHostJournalSnapshot();
        Check(u.HostJournalGeneration==1&&v.HostJournalGeneration==0,"durable journal clock belongs to its coordinator");
        Check(ReferenceEquals(native.ByOperation[t.id],native.ByObject[p.registered])
            && other.ByOperation.Count==0&&other.ByObject.Count==0&&other.DeferredExports.Count==0
            && other.ClaimInFlight==null,"reward identity and export are owned once per player");
        native.Reset();
        Check(native.ByOperation.Count==0&&native.ByObject.Count==0&&native.DeferredExports.Count==0
            &&native.ClaimInFlight==null&&native.Materializing==null,"reset drops all indexes and leases");
        var routeService=new NpcTradeDeliveryCoordinator();
        routeService.Journal.BeginRestore(new List<NpcTrade>{NpcTradeCodec.Copy(t)});
        var reward=new Reward{bytes=t.result,staleAfterWrite=true};
        var route=new RoutePort{r=reward,operation=t.id};
        routeService.Route<RoutePort,byte[],object>(route);
        Check(!reward.published&&reward.binds==0&&!reward.routing,"do not bind stale native reward after persist");
        reward.valid=true;reward.staleAfterWrite=false;
        routeService.Route<RoutePort,byte[],object>(route);
        Check(!reward.published,"hold publication until retry");
        Time.unscaledTime=.5f;routeService.Route<RoutePort,byte[],object>(route);
        routeService.Route<RoutePort,byte[],object>(route);
        Check(reward.published&&reward.binds==1&&!reward.routing,"publish the original reward once");


    }
}
}
'@
)
Add-Type -TypeDefinition ($parts -join [Environment]::NewLine) -CompilerOptions '/langversion:5' -IgnoreWarnings
[EtgMultiplayer.NpcDeliveryFixture]::Run()
'PASS: claim provenance, duplicate payment/claim, durable successor rollback, isolated restored bytes and post-write generation race and once-only native publication'

# Check the actual host adapters against the checkout's existing dependency set,
# without emitting a DLL, launching Unity, or touching the compile response file.
if ($ProductTypecheck) {
    $manifest=Join-Path $root 'build/product-compile.rsp'
    $refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach($line in [IO.File]::ReadAllLines($manifest)) {
        $arg=$line.Trim('"')
        if ($arg.StartsWith('-r:')) {
            $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($arg.Substring(3)))
        } elseif ($arg.EndsWith('.cs')) {
            $relative=[IO.Path]::GetRelativePath($root,$arg).Replace('\','/')
            $source=[IO.File]::ReadAllText($arg)
            if ($IsolateConcurrentTransport -and $relative -in @(
                'src/Networking/EtgMultiplayerModReceivePump.cs',
                'src/Networking/EtgMultiplayerChallengeRoomTransport.cs'
            )) {
                $head=git -C $root show "HEAD:$relative"
                if($LASTEXITCODE){throw "Cannot load baseline for $relative"}
                $source=$head -join [Environment]::NewLine
            }
            $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $opt, $arg))
        }
    }
    $options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
    $product=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('NpcTradeTypecheck', $trees, $refs, $options)
    $errors=@($product.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    if($IsolateConcurrentTransport){'PASS: product source typechecks under C# 5 with concurrent transport inputs at HEAD in memory'}
    else {'PASS: existing product source set typechecks under C# 5'}
}
