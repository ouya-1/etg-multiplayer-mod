#requires -Version 7
# W7-04 / #2907: compare the original private entry points with the real extracted
# rules and adapters. Trade codecs are real; inventory, copy and restore are in-memory seams.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$npcPath = 'src/World/EtgMultiplayerNpcCheckpoint.cs'
$baseline = '6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
$before = @(& git --no-optional-locks -C $repo cat-file blob ($baseline + ':' + $npcPath))
if ($LASTEXITCODE -ne 0) { throw "Missing NPC checkpoint baseline: $baseline" }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join '; ') }
    $ns = $tree.GetRoot().Members[0]
    if ($ns.Name.ToString() -cne 'EtgMultiplayer') { throw 'Wrong production namespace' }
    $ns
}
function ReadUnit([string]$path) { Unit ([IO.File]::ReadAllText((Join-Path $repo $path))) }
$old = (Unit ($before -join [char]10)).Members[0]
$current = ReadUnit $npcPath
if ($current.Members.Count -ne 1 -or $current.Members[0].Identifier.ValueText -cne 'NpcCheckpointTrades' -or
    $current.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'NPC file is not a standalone static domain' }
$flowUnit = ReadUnit 'src/Session/EtgMultiplayerCheckpointTransfer.cs'
$flow = $flowUnit.Members[0]
$transfer = (ReadUnit 'src/World/EtgMultiplayerRoomAdmission.cs').Members[0]
if ($old.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $transfer.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
    $flowUnit.Members.Count -ne 1 -or $flow.Identifier.ValueText -cne 'CheckpointTransferFlow' -or
    $flow.Modifiers.ToString() -cne 'internal static') { throw 'Wrong adapter or flow owner' }
# Keep every original modifier, parameter name/order/type and return type. The moved
# adapter spells the imported Guid as System.Guid and rewraps its parameter list.
function Signature($m) {
    $parameters = ($m.ParameterList.DescendantTokens().Text -join ' ') -creplace '\bSystem \. Guid\b','Guid'
    @($m.Modifiers.ToString(),$m.ReturnType.ToString(),$m.Identifier.ValueText,$parameters) -join ' '
}
function Member($owner, [string]$name) {
    $hit = @($owner.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $name -cin @($_.Declaration.Variables.Identifier.ValueText)
    })
    if ($hit.Count -ne 1) { throw "Expected exactly one $($owner.Identifier).$name, found $($hit.Count)" }
    $hit[0]
}
$bridges = foreach ($m in $old.Members) {
    $same = @($transfer.Members | Where-Object { $_.Identifier.ValueText -ceq $m.Identifier.ValueText })
    if ($same.Count -ne 1 -or (Signature $same[0]) -cne (Signature $m)) { throw "Lost or changed entry: $($m.Identifier)" }
    $same[0].ToString()
}
$ledger = ((ReadUnit 'src/World/NpcTradeLedger.cs').Members | ForEach-Object ToString) -join [char]10

$fixture = @'
public partial class EtgMultiplayerPlugin
{
    const uint Epoch = 7, Next = 19;
    const int Destination = 5;
    static Guid Id(int n) { return new Guid(n, 0, 0, new byte[8]); }
    static readonly Guid Host = Id(1), Branch = Id(2), Guest = Id(3);
    class NpcContribution {
        public Guid id; public uint epoch, originEpoch; public int floor;
        public NpcContribution Copy() { return (NpcContribution)MemberwiseClone(); }
    }
    class Inventory { public Exception error; }
    class CrestOfferingFrame { public uint epoch; public int floor; }
    class Crest { public readonly List<CrestOfferingFrame> transactions = new List<CrestOfferingFrame>(); }
    class CheckpointPlayer {
        public Guid identity; public byte slot; public Inventory inventory = new Inventory();
        public readonly List<NpcContribution> npcContributions = new List<NpcContribution>();
        public byte[] npcTransactions; public Crest crest;
    }
    class Floor { public int generation = Destination; public uint epoch = Epoch; }
    class HostCheckpoint {
        public Guid host = Host, incomeBranch = Branch; public uint epoch = Epoch; public Floor floor = new Floor();
        public byte[] npcTransactions; public readonly Dictionary<int,CheckpointPlayer> players = new Dictionary<int,CheckpointPlayer>();
    }
    bool IsClient; byte mySlot; Guid participantId; uint sessionEpoch = Epoch;
    static int copies, failCopy; static string trace;
    static void RequireRecovery(bool ok,string message) { if (!ok) throw new InvalidDataException(message); }
    static void ValidateNpcContributionInventory(List<NpcContribution> records,Guid owner,Inventory inventory) {
        trace += "I"; if (inventory.error != null) throw inventory.error;
    }
    static NpcContribution CopyNpcContribution(NpcContribution source) {
        if (++copies == failCopy) throw new InvalidOperationException("copy seam");
        return source.Copy();
    }
    void RestoreNpcContributionRecords(List<NpcContribution> records) { trace += "C"; }
    partial void RestoreNpcTradeCheckpoint(CheckpointPlayer player) { trace += "T"; }
    static NpcTrade Trade(int n,Guid owner) {
        var t = new NpcTrade { id=Id(100+n),service=Id(200+n),host=Host,branch=Branch,participant=owner,
            epoch=Epoch,floor=Destination-1,kind=3,x=n,y=-n };
        t.payments.Add(new NpcTradePayment { id=Id(300+n),inventoryIndex=n,equipment=new byte[]{9,(byte)n},
            stage=NpcTradePaymentStage.Reserved,local=NpcTradeLocalPayment.Waiting,authorized=true });
        return t;
    }
    static byte[] Bytes(params NpcTrade[] trades) { return NpcTradeCodec.Encode(trades); }
    static CheckpointPlayer Player(Guid owner,byte slot) {
        var p = new CheckpointPlayer { identity=owner,slot=slot };
        p.npcContributions.Add(new NpcContribution { id=Id(400+slot),epoch=Epoch,originEpoch=2,floor=Destination-1 });
        return p;
    }
    static HostCheckpoint World() {
        var c=new HostCheckpoint(); var a=Trade(1,Host); var b=Trade(2,Guest);
        var p=Player(Host,0); var q=Player(Guest,1); p.crest=new Crest();
        p.crest.transactions.Add(new CrestOfferingFrame { epoch=Epoch,floor=3 });
        p.npcTransactions=Bytes(a); q.npcTransactions=Bytes(b); c.npcTransactions=Bytes(a,b);
        c.players.Add(0,p); c.players.Add(1,q); return c;
    }
    static void Pair(NpcTrade host,NpcTrade local) {
        var c=new HostCheckpoint { npcTransactions=host==null ? null : Bytes(host) };
        c.players.Add(0,new CheckpointPlayer { npcTransactions=local==null ? null : Bytes(local) });
        ValidateNpcTradeCheckpoint(c);
    }
    static readonly List<string> checks=new List<string>();
    static void Check(string label,bool ok) {
        if (!ok) throw new Exception("FAIL "+label); checks.Add(label);
    }
    static void Accept(string label,Action act) { act(); Check(label,true); }
    static void Reject<T>(string label,Action act,string message) where T:Exception {
        try { act(); } catch (T e) { Check(label,e.GetType()==typeof(T) && e.Message==message); return; }
        throw new Exception("Unexpected acceptance: "+label);
    }
    const string Context="Invalid NPC checkpoint context.", Snapshot="NPC contribution is outside the checkpoint snapshot.",
        Coherent="NPC host authority is outside the coherent checkpoint.", Missing="Missing NPC checkpoint authority.",
        Reservation="NPC recipient checkpoint has no host reservation.", Payment="NPC recipient checkpoint payment disagrees with the host.",
        Result="NPC recipient checkpoint result disagrees with the host.", RestoreOwner="NPC checkpoint restore has the wrong participant.";
    static void Players() {
        var p=Player(Guest,1); p.npcTransactions=Bytes(Trade(1,Guest));
        Check("matching participant/seat/epoch",NpcCheckpointMatches(p,Guest,1,Epoch,Destination));
        p.inventory.error=new InvalidOperationException("inventory seam");
        Check("unmatched identity or slot short-circuits",!NpcCheckpointMatches(p,Host,1,Epoch,Destination)
            && !NpcCheckpointMatches(p,Guest,2,Epoch,Destination) && !NpcCheckpointMatches(null,Guest,1,Epoch,Destination));
        Reject<InvalidOperationException>("not all validation exceptions are swallowed",
            delegate{NpcCheckpointMatches(p,Guest,1,Epoch,Destination);},"inventory seam");
        p.inventory.error=new InvalidDataException("fixture data");
        Check("invalid data becomes no match",!NpcCheckpointMatches(p,Guest,1,Epoch,Destination));
        foreach(int floor in new int[]{0,-1,65536})
            Reject<InvalidDataException>("floor "+floor,delegate{ValidateNpcCheckpoint(p,Epoch,floor);},Context);
        Reject<InvalidDataException>("zero context epoch",delegate{ValidateNpcCheckpoint(p,0,Destination);},Context);
        Reject<InvalidDataException>("missing player",delegate{ValidateNpcCheckpoint(null,Epoch,Destination);},Context);
        p.inventory.error=null;
        Check("trade cannot belong to destination",!NpcCheckpointMatches(p,Guest,1,Epoch,Destination-1));
        p.npcTransactions=Bytes(Trade(1,Host));
        Reject<InvalidDataException>("recipient binding",delegate{ValidateNpcCheckpoint(p,Epoch,Destination);},"NPC trade: recipient journal binding");
        p.npcTransactions=null; p.npcContributions[0].floor=Destination;
        Reject<InvalidDataException>("contribution destination excluded",delegate{ValidateNpcCheckpoint(p,Epoch,Destination);},Snapshot);
        p.npcContributions[0].floor--; p.npcContributions[0].epoch++;
        Reject<InvalidDataException>("contribution epoch",delegate{ValidateNpcCheckpoint(p,Epoch,Destination);},Snapshot);
        p.npcContributions.Clear();
        Check("empty first and last destinations",NpcCheckpointMatches(p,Guest,1,Epoch,1) && NpcCheckpointMatches(p,Guest,1,Epoch,65535));
    }
    static void TradeCases() {
        var h=Trade(1,Guest); var p=h.payments[0];
        foreach(NpcTradeLocalPayment state in Enum.GetValues(typeof(NpcTradeLocalPayment))) {
            p.local=state;
            Check("harmless "+state,HarmlessUnreservedNpcTrade(h)==(state==NpcTradeLocalPayment.Waiting || state==NpcTradeLocalPayment.Cancelled));
        }
        p.local=NpcTradeLocalPayment.Waiting; h.result=new byte[1]; Check("result not harmless",!HarmlessUnreservedNpcTrade(h));
        h.result=null; h.proposedResult=new byte[1]; Check("proposal not harmless",!HarmlessUnreservedNpcTrade(h));
        h.proposedResult=null; h.claim=NpcTradeClaim.Committed; Check("claim not harmless",!HarmlessUnreservedNpcTrade(h));
        var c=new HostCheckpoint();
        Reject<InvalidDataException>("missing checkpoint",delegate{ValidateNpcTradeCheckpoint(null);},Missing);
        c.floor=null; Reject<InvalidDataException>("missing floor",delegate{ValidateNpcTradeCheckpoint(c);},Missing);
        c=new HostCheckpoint(); h=Trade(1,Guest); c.npcTransactions=Bytes(h);
        c.host=Guest; Reject<InvalidDataException>("authority host",delegate{ValidateNpcTradeCheckpoint(c);},Coherent);
        c.host=Host; c.incomeBranch=Host; Reject<InvalidDataException>("authority branch",delegate{ValidateNpcTradeCheckpoint(c);},Coherent);
        c.incomeBranch=Branch; c.epoch++; Reject<InvalidDataException>("authority epoch",delegate{ValidateNpcTradeCheckpoint(c);},Coherent);
        c.epoch=Epoch; c.floor.generation--; Reject<InvalidDataException>("authority floor",delegate{ValidateNpcTradeCheckpoint(c);},Coherent);
        c.floor.generation=Destination; c.npcTransactions=new byte[]{0,0,0,0};
        Reject<InvalidDataException>("bad journal",delegate{ValidateNpcTradeCheckpoint(c);},"NPC trade: journal format");
        var l=NpcTradeCodec.Copy(h); var q=l.payments[0];
        Accept("empty optional journals",delegate{Pair(null,null);});
        Accept("matching reservations",delegate{Pair(h,l);});
        Accept("missing host harmless waiting",delegate{Pair(null,l);});
        q.local=NpcTradeLocalPayment.Cancelled; Accept("missing host harmless cancelled",delegate{Pair(null,l);});
        q.local=NpcTradeLocalPayment.Prepared; Reject<InvalidDataException>("missing host prepared",delegate{Pair(null,l);},Reservation);
        l.service=Id(700); Reject<InvalidDataException>("rebound prepared identity",delegate{Pair(h,l);},Reservation);
        q.local=NpcTradeLocalPayment.Waiting; Accept("harmless rebound still compares payments",delegate{Pair(h,l);});
        q.equipment[0]++; Reject<InvalidDataException>("rebound with different equipment",delegate{Pair(h,l);},Payment);
        l=NpcTradeCodec.Copy(h); q=l.payments[0]; q.inventoryIndex++;
        Reject<InvalidDataException>("inventory index mismatch",delegate{Pair(h,l);},Payment);
        q.id=Id(701); q.authorized=false; Accept("absent unreserved waiting payment",delegate{Pair(h,l);});
        q.local=NpcTradeLocalPayment.Cancelled; Accept("absent unreserved cancelled payment",delegate{Pair(h,l);});
        q.authorized=true; Reject<InvalidDataException>("missing authorized payment",delegate{Pair(h,l);},Payment);
        h.payments[0].stage=NpcTradePaymentStage.Paid; h.payments[0].local=NpcTradeLocalPayment.Paid;
        h.pickupId=13; h.result=new byte[]{42}; h.claim=NpcTradeClaim.Committed;
        l=NpcTradeCodec.Copy(h); l.claim=NpcTradeClaim.None; Accept("host claim may lead",delegate{Pair(h,l);});
        l.claim=NpcTradeClaim.Acknowledged;
        Reject<InvalidDataException>("local claim may not lead",delegate{Pair(h,l);},"NPC recipient claim precedes its authority.");
        l.claim=h.claim; l.pickupId++;
        Reject<InvalidDataException>("pickup identity mismatch",delegate{Pair(h,l);},Result);
        l.pickupId=h.pickupId; l.result[0]++;
        Reject<InvalidDataException>("result bytes mismatch",delegate{Pair(h,l);},Result);
    }
    static void RebaseAndRestore() {
        var c=World(); var a=c.players[0]; var b=c.players[1]; var first=a.npcContributions[0]; var second=b.npcContributions[0];
        var rosterList=a.npcContributions; var frame=a.crest.transactions[0];
        var auth=c.npcTransactions; var oldA=a.npcTransactions; var oldB=b.npcTransactions;
        Reject<InvalidDataException>("zero rebase precedes access",delegate{RebaseNpcCheckpoint(null,0);},"Invalid NPC continuation epoch.");
        failCopy=copies+2;
        Reject<InvalidOperationException>("late copy failure",delegate{RebaseNpcCheckpoint(c,Next);},"copy seam");
        Check("no partial publication on late failure",copies==failCopy && auth==c.npcTransactions && oldA==a.npcTransactions
            && oldB==b.npcTransactions && rosterList==a.npcContributions && first==a.npcContributions[0] && second==b.npcContributions[0]
            && first.epoch==Epoch && second.epoch==Epoch && frame.epoch==Epoch);
        var expectedA=Trade(1,Host); var expectedB=Trade(2,Guest); expectedA.epoch=expectedB.epoch=Next;
        RebaseNpcCheckpoint(c,Next);
        Check("all authority and recipient bytes rebased",NpcTradeCodec.Same(c.npcTransactions,Bytes(expectedA,expectedB))
            && NpcTradeCodec.Same(a.npcTransactions,Bytes(expectedA)) && NpcTradeCodec.Same(b.npcTransactions,Bytes(expectedB)));
        Check("old journal bytes untouched",NpcTradeCodec.Same(auth,Bytes(Trade(1,Host),Trade(2,Guest)))
            && NpcTradeCodec.Same(oldA,Bytes(Trade(1,Host))) && NpcTradeCodec.Same(oldB,Bytes(Trade(2,Guest))));
        Check("both contribution copies retain origin and leave sources untouched",rosterList==a.npcContributions && first!=a.npcContributions[0]
            && second!=b.npcContributions[0] && first.epoch==Epoch && second.epoch==Epoch && a.npcContributions[0].epoch==Next
            && b.npcContributions[0].epoch==Next && first.id==a.npcContributions[0].id && second.id==b.npcContributions[0].id
            && first.originEpoch==a.npcContributions[0].originEpoch && first.floor==a.npcContributions[0].floor);
        Check("same crest rebased; outer epoch belongs to persistence",frame==a.crest.transactions[0] && frame.epoch==Next
            && frame.floor==3 && b.crest==null && c.epoch==Epoch && c.floor.epoch==Epoch);
        c=new HostCheckpoint(); a=Player(Host,0); a.npcTransactions=new byte[0]; c.players.Add(0,a); RebaseNpcCheckpoint(c,Next);
        Check("null and empty normalize on successful rebase",NpcTradeCodec.Same(c.npcTransactions,Bytes()) && NpcTradeCodec.Same(a.npcTransactions,Bytes()));
        var plugin=new EtgMultiplayerPlugin { participantId=Host, mySlot=3, sessionEpoch=Next };
        trace=""; plugin.RestoreNpcCheckpoint(a); Check("host seat zero: inventory before restores",trace=="ICT");
        plugin.IsClient=true; trace="";
        Reject<InvalidDataException>("wrong client seat",delegate{plugin.RestoreNpcCheckpoint(a);},RestoreOwner);
        plugin.mySlot=0; plugin.participantId=Guest;
        Reject<InvalidDataException>("wrong restore participant",delegate{plugin.RestoreNpcCheckpoint(a);},RestoreOwner);
        plugin.participantId=Host; plugin.sessionEpoch++;
        Reject<InvalidDataException>("wrong restore epoch",delegate{plugin.RestoreNpcCheckpoint(a);},"NPC checkpoint restore has the wrong epoch.");
        Check("no restore on rejected identity, seat or epoch",trace=="");
        plugin.sessionEpoch=Next; a.slot=plugin.mySlot=2; plugin.RestoreNpcCheckpoint(a); Check("client seat restore order",trace=="ICT");
    }
    public static string[] Run() { Players(); TradeCases(); RebaseAndRestore(); return checks.ToArray(); }
}
'@
$usings = 'using System; using System.IO; using System.Collections.Generic;'
# Project just the NPC slice of the real transfer flow and its real record/port
# adapters. Other flow operations touch transport and save files and aren't used here.
$portAlias = @($flowUnit.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Port' })
if ($portAlias.Count -ne 1 -or $portAlias[0].Name.ToString() -cne 'EtgMultiplayer.EtgMultiplayerPlugin.CheckpointTransferAccess') { throw 'Wrong checkpoint port' }
$port = Member $transfer CheckpointTransferAccess
$portParts = foreach ($n in 'owner','CheckpointTransferAccess','Require','Identity','Slot','IsClient','Epoch') { (Member $port $n).ToString() }
$hostParts = foreach ($n in 'CheckpointPort','CheckpointNativeRecords','npcTransferRecords') { (Member $transfer $n).ToString() }
$flowParts = foreach ($n in 'INpcRecords','ValidateNpcCheckpoint','NpcCheckpointMatches','RebaseRoster','ValidateNpcRecipients','ValidateNpcRestore') { (Member $flow $n).ToString() }
$new = @(
    $current.Members[0].ToString()
    "$($flow.Modifiers) class $($flow.Identifier) {"
    $flowParts
    '} public partial class EtgMultiplayerPlugin {'
    $hostParts
    "$($port.Modifiers) struct $($port.Identifier) {"
    $portParts
    '}'
    $bridges
    '}'
) -join [char]10
foreach ($case in @(@('W704Before',$old.ToString()),@('W704After',$new))) {
    $alias = if ($case[0] -ceq 'W704After') { $portAlias[0].ToString().Replace('EtgMultiplayer.', 'W704After.') } else { '' }
    $src = $usings + ' namespace ' + $case[0] + ' { ' + $alias + $ledger + [char]10 + $case[1] + [char]10 + $fixture + ' }'
    Add-Type -TypeDefinition $src -CompilerOptions '/langversion:5'
}
$a = [W704Before.EtgMultiplayerPlugin]::Run()
$b = [W704After.EtgMultiplayerPlugin]::Run()
if ($a.Count -ne $b.Count -or ($a -join '|') -cne ($b -join '|')) { throw 'Baseline/candidate checks differ' }
Write-Output "W7-04 PASS: $($bridges.Count) original signatures; $($a.Count) baseline + $($b.Count) candidate checks; C#5, actual trade codec, offline."
