#requires -Version 7.3
# Isolated C#5 projection. All save data is synthetic and stays in MemoryStream.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$traversal = Join-Path $root 'src/Gameplay/ItemsAndOther/Traversal'
$journal = Join-Path $traversal 'EtgMultiplayerCrestRecovery.cs'
$offering = Join-Path $traversal 'EtgMultiplayerCrestOffering.cs'
$wire = Join-Path $root 'src/Networking/EtgMultiplayerCrestOfferingWire.cs'
$bindings = Join-Path $traversal 'EtgMultiplayerCrestBindingCore.cs'
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$inputs = @($journal, $offering, (Join-Path $traversal 'EtgMultiplayerCrestConversation.cs'), $bindings, $wire,
    "$root/src/Session/EtgMultiplayerRecoveryState.cs", "$root/src/Session/EtgMultiplayerRecoveryJournal.cs",
    "$root/src/Session/EtgMultiplayerRecoveryCompletion.cs",
    "$root/src/Session/EtgMultiplayerDifficultyScaling.cs", "$root/src/World/EtgMultiplayerNpcGunPayment.cs")
$index = New-TestInputIndex -SourceFiles $inputs
$core = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CrestRecoveryJournal'
$decls = @($core.Node.GetLocation().SourceTree.GetRoot().Members[0].Members)
if ($core.Path -cne (Resolve-Path $journal).Path -or $core.Node.Modifiers.ToString() -cne 'internal static' -or
    $decls.Count -ne 1 -or $decls[0].Identifier.ValueText -cne 'CrestRecoveryJournal') { throw 'Expected only the namespace-level static journal' }
$snap = $index.Compilation.GetTypeByMetadataName($owner + '+CrestRecoverySnapshot')
if (!$snap -or !$snap.IsSealed -or $snap.DeclaredAccessibility -ne [Microsoft.CodeAnalysis.Accessibility]::Private) {
    throw 'The saved snapshot lost its private nested identity'
}
foreach ($hostType in 'CheckpointPlayer', 'ClientRecoveryJournal', 'NpcHostJournal') {
    $f = Get-TestMember -Index $index -Id "F:$owner.$hostType.crest"
    $type = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetTypeInfo(
        $index.Compilation.GetSemanticModel($f.Node.GetLocation().SourceTree), $f.Node.Declaration.Type).Type
    if (![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($snap,$type)) { throw "$hostType.crest changed type" }
}
$part = (Get-TestMember -Index $index -Id "T:$owner.CrestRecoverySnapshot").Node.Parent
$methods = 'CaptureCrestRecoveryInventory','ValidateCrestRecovery','CaptureCrestRecovery','WriteCrestRecovery',
    'ReadCrestRecovery','RestoreCrestTransactions','RestoreCrestRecovery','RetainMountedCrestBindings','CrestItemToken'
$selected = foreach ($name in $methods) {
    $found = @($part.Members | Where-Object Identifier | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one offering entry $name" }
    $found[0].ToString()
}
$nested = foreach ($name in 'CrestRecoverySnapshot','CrestOfferingTransaction','RecoveryInventory','RecoveryEquipment') {
    (Get-TestMember -Index $index -Id "T:$owner.$name").Source
}
$fields = foreach ($name in 'crestOfferings','crestBindings') { (Get-TestMember -Index $index -Id "F:$owner.$name").Source }
$require = (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name 'RequireRecovery').Source
$coordinator = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CrestOfferingCoordinator'
if ($coordinator.Path -cne (Resolve-Path $offering).Path -or $coordinator.Node.Modifiers.ToString() -cne 'internal static' -or
    $coordinator.Node.Parent.Members.Count -ne 1) { throw 'Expected only the standalone offering coordinator' }
$types = foreach ($name in 'CrestOfferingCommand','CrestOfferingFrame','CrestOfferingWire','EtgMultiplayerCrestBindingCore') {
    (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
}
$fixture = @'
        private sealed class CrestDoorBinding {}
        private sealed class PickupState { public int pickupId; public readonly List<object> extra = new List<object>(); }
        private bool IsClient;
        private uint sessionEpoch;
        private Guid participantId;
        private bool changeDuringCapture;

        private RecoveryInventory CaptureRecoveryInventory(PlayerController p)
        {
            var bag = new RecoveryInventory();
            foreach (var item in p.passiveItems) bag.passives.Add(new RecoveryEquipment {
                state = new PickupState { pickupId = item is CathedralCrestItem ? 305 : 901 } });
            if (changeDuringCapture) p.passiveItems[1] = new CathedralCrestItem();
            return bag;
        }
        private static Guid Id(int n) { return new Guid(n,0,0,new byte[8]); }
        private static CrestOfferingFrame Frame(int op, CrestOfferingCommand command, int owners)
        {
            var f = new CrestOfferingFrame { operation = Id(op), requester = Id(1), token = Id(2), command = command,
                slot = 1, epoch = 7, floor = 3, door = 9, request = 1, x = 1.5f, y = -3.25f };
            for (int i=0;i<owners;i++) f.offerings.Add(Id(1+i*10),Id(2+i*10));
            return f;
        }
        private static int checks, negatives;
        private static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
        private static void Reject(Action action, string expected)
        {
            try { action(); } catch (InvalidDataException ex) {
                Check(ex.Message == expected, "Expected " + expected + ", got " + ex.Message);
                negatives++; return;
            }
            throw new Exception("Invalid input accepted: " + expected);
        }
        private static byte[] Bytes(Action<BinaryWriter> put)
        {
            using (var s = new MemoryStream()) using (var w = new BinaryWriter(s)) {
                put(w); w.Flush(); return s.ToArray();
            }
        }
        private static byte[] Encode(CrestRecoverySnapshot s) { return Bytes(delegate(BinaryWriter w) { WriteCrestRecovery(w,s); }); }
        private static CrestRecoverySnapshot Decode(byte[] bytes)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes,false))) {
                var s=ReadCrestRecovery(r);
                if (r.BaseStream.Position != r.BaseStream.Length) throw new Exception("Trailing unread bytes");
                return s;
            }
        }
        // Build the established suffix independently, also allowing malformed counts, entries and packets.
        private static byte[] Record(int items, Guid[] tokens, int[] positions, int count, params byte[][] packets)
        {
            return Bytes(delegate(BinaryWriter w) {
                w.Write((byte)1); w.Write(items);
                for (int i=0;i<tokens.Length;i++) { w.Write(tokens[i].ToByteArray()); w.Write(positions[i]); }
                w.Write(count); foreach (var packet in packets) { w.Write(packet.Length); w.Write(packet); }
            });
        }
        private static void Bad(byte[] bytes,string message) { Reject(delegate { Decode(bytes); },message); }
        private static void Codec()
        {
            using (var r=new BinaryReader(new MemoryStream(new byte[] {75},false))) {
                r.ReadByte(); Check(ReadCrestRecovery(r)==null && r.BaseStream.Position==1,"legacy EOF after payload");
            }
            using (var r=new BinaryReader(new MemoryStream(new byte[] {0,75},false))) {
                Check(ReadCrestRecovery(r)==null && r.ReadByte()==75,"zero presence consumes exactly one byte");
            }
            Check(Encode(null).Length==1 && Encode(null)[0]==0 && Decode(new byte[0])==null,"old and new absence");
            Check(Encode(new CrestRecoverySnapshot()).Length==9 && Decode(Encode(new CrestRecoverySnapshot()))!=null,"empty is present");
            foreach (byte flag in new byte[] { 2,255 }) Bad(new byte[] {flag},"Invalid crest journal presence.");

            var none=new Guid[0]; var zero=new int[0]; var ids=new Guid[] {Id(4),Id(5)};
            var c=CrestOfferingCommand.Commit; var p=CrestOfferingCommand.Prepare;
            var first=CrestOfferingWire.Build(Frame(31,p,0)); var last=CrestOfferingWire.Build(Frame(32,c,4));
            Check(first.Length==81 && last.Length==209 && first[4]==0x6c && first[5]==1,"unchanged wire and size endpoints");
            var old=Decode(Record(2,ids,new int[]{3,0},2,first,last));
            Check(old.items[ids[0]]==3 && old.items[ids[1]]==0 && old.transactions[0].operation==Id(31)
                && old.transactions[1].operation==Id(32) && old.transactions[1].offerings.Count==4,"old independent fixture");
            using (var r=new BinaryReader(new MemoryStream(Encode(old),false))) {
                Check(r.ReadByte()==1 && r.ReadInt32()==2,"writer presence and count");
                var entries=new Dictionary<Guid,int>();
                for(int i=0;i<2;i++) entries.Add(new Guid(r.ReadBytes(16)),r.ReadInt32());
                Check(entries[ids[0]]==3 && entries[ids[1]]==0 && r.ReadInt32()==2,"writer guid/index and transaction count");
                foreach (var expected in old.transactions) {
                    int n=r.ReadInt32(); CrestOfferingFrame f;
                    Check(n==81+32*expected.offerings.Count && CrestOfferingWire.TryRead(r.ReadBytes(n),out f)
                        && f.command==expected.command && f.operation==expected.operation && f.x==1.5f && f.y==-3.25f,
                        "writer packet and order");
                }
                Check(r.BaseStream.Position==r.BaseStream.Length,"writer added suffix bytes");
            }
            foreach (int n in new int[]{-1,257}) Bad(Record(n,none,zero,0),"Invalid crest inventory count.");
            foreach (int n in new int[]{-1,4097}) Bad(Record(0,none,zero,n),"Invalid crest transaction count.");
            foreach (int i in new int[]{-1,256}) Bad(Record(1,new Guid[]{Id(9)},new int[]{i},0),"Invalid crest inventory token.");
            Bad(Record(1,new Guid[]{Guid.Empty},new int[]{0},0),"Invalid crest inventory token.");
            Bad(Record(2,new Guid[]{Id(1),Id(1)},new int[]{0,1},0),"Invalid crest inventory token.");
            Bad(Record(2,ids,new int[]{7,7},0),"Invalid crest inventory token.");
            foreach(int n in new int[]{80,210}) Bad(Record(0,none,zero,1,new byte[n]),"Invalid crest transaction size.");
            Bad(Record(0,none,zero,2,first,CrestOfferingWire.Build(Frame(31,c,1))),"Invalid crest transaction.");
            Bad(Record(0,none,zero,1,CrestOfferingWire.Build(Frame(31,CrestOfferingCommand.Ack,1))),"Invalid crest transaction.");
            var broken=(byte[])last.Clone(); broken[80]=0;
            Bad(Record(0,none,zero,1,broken),"Invalid crest transaction.");
            var truncated=Record(0,none,zero,1,last); Array.Resize(ref truncated,truncated.Length-1);
            Bad(truncated,"Invalid crest transaction.");

            var max=new CrestRecoverySnapshot();
            for (int i=0;i<256;i++) max.items.Add(Id(100+i),i);
            for (int i=0;i<4096;i++) max.transactions.Add(Frame(1000+i,p,1));
            var full=Decode(Encode(max));
            Check(full.items.Count==256 && full.items[Id(355)]==255 && full.transactions.Count==4096
                && full.transactions[4095].operation==Id(5095),"inclusive inventory and transaction caps");
        }
        private static void Recovery()
        {
            var owner=Id(1); var plugin=new EtgMultiplayerPlugin { participantId=owner,sessionEpoch=7,IsClient=true };
            var player=new PlayerController(); var crest=new CathedralCrestItem(); player.passiveItems.Add(new PassiveItem());
            player.passiveItems.Add(crest);
            Guid token=plugin.CrestItemToken(crest); var prepare=Frame(100,CrestOfferingCommand.Prepare,1);
            prepare.token=token;prepare.offerings[owner]=token;
            var commit=CrestOfferingWire.Copy(prepare,CrestOfferingCommand.Commit);commit.operation=Id(101);
            var cancelled=Frame(102,CrestOfferingCommand.Prepare,1); var unrelated=Frame(103,CrestOfferingCommand.Prepare,0);
            var committed=new CrestOfferingTransaction {frame=commit,committed=true,localApplied=true,localPersisted=true,retryAt=44};
            plugin.crestOfferings.Add(prepare.operation,new CrestOfferingTransaction {frame=prepare});
            plugin.crestOfferings.Add(commit.operation,committed);
            plugin.crestOfferings.Add(cancelled.operation,new CrestOfferingTransaction {frame=cancelled,cancelled=true});
            plugin.crestOfferings.Add(unrelated.operation,new CrestOfferingTransaction {frame=unrelated});
            CrestRecoverySnapshot s; var bag=plugin.CaptureCrestRecoveryInventory(player,out s);
            Check(s.items.Count==1 && s.items[token]==1 && s.transactions.Count==2,"real capture filters");
            var saved=s.transactions.Find(delegate(CrestOfferingFrame f) {return f.operation==commit.operation;});
            Check(saved!=null && !ReferenceEquals(saved,commit) && !ReferenceEquals(saved.offerings,commit.offerings),
                "captured transaction is independent");
            ValidateCrestRecovery(null,null,Guid.Empty,0,0);
            ValidateCrestRecovery(new CrestRecoverySnapshot(),null,Guid.Empty,0,0);
            ValidateCrestRecovery(s,bag,owner,7,3); ValidateCrestRecovery(s,bag,owner,0,0); ValidateCrestRecovery(s,bag,owner,7,4);
            Check(true,"null, legacy and same/past floor accepted");
            string badWorld="Crest transaction does not belong to the saved owner or world.";
            string badItem="Crest token does not belong to the saved inventory.";
            Reject(delegate { ValidateCrestRecovery(s,bag,Id(999),0,0); },badWorld);
            Reject(delegate { ValidateCrestRecovery(s,bag,owner,8,0); },badWorld);
            Reject(delegate { ValidateCrestRecovery(s,bag,owner,0,2); },badWorld);
            foreach (int index in new int[]{0,2}) { s.items[token]=index; Reject(delegate { ValidateCrestRecovery(s,bag,owner,7,3); },badItem); }
            s.items[token]=1; plugin.changeDuringCapture=true;
            Reject(delegate { CrestRecoverySnapshot ignored; plugin.CaptureCrestRecoveryInventory(player,out ignored); },
                "Crest inventory changed during snapshot capture.");
            plugin.changeDuringCapture=false;
            plugin.crestBindings.SetEpoch(7);
            plugin.RestoreCrestTransactions(s);
            Check(ReferenceEquals(plugin.crestOfferings[commit.operation],committed) && committed.localPersisted && committed.retryAt==44,
                "same epoch does not replace a committed operation");
            plugin.sessionEpoch=8; plugin.RestoreCrestTransactions(null);
            Check(plugin.crestOfferings.Count==4 && plugin.crestBindings.HasEpochChanged(8),"null transactions leave epoch unchanged");
            var mounted=new PlayerController(); var replacement=new CathedralCrestItem();
            mounted.passiveItems.Add(new PassiveItem()); mounted.passiveItems.Add(replacement);
            foreach (int index in new int[]{0,2}) {
                s.items[token]=index;
                Reject(delegate { plugin.RestoreCrestRecovery(s,mounted); },"Crest token does not belong to the restored inventory.");
                PassiveItem prior;
                Check(plugin.crestBindings.TryGetItem(token,out prior) && ReferenceEquals(prior,crest)
                    && ReferenceEquals(plugin.crestOfferings[commit.operation],committed)
                    && plugin.crestBindings.HasEpochChanged(8),"invalid restore did not publish partial state");
            }
            s.items[token]=1; plugin.RestoreCrestRecovery(s,mounted);
            var after=plugin.crestOfferings[commit.operation]; var pending=plugin.crestOfferings[prepare.operation];
            Check(plugin.crestOfferings.Count==2 && !ReferenceEquals(committed,after) && after.committed && after.prepared
                && after.frame.epoch==8 && saved.epoch==7 && !ReferenceEquals(after.frame,saved),"epoch replaces old transactions by copy");
            Check(!after.localPersisted && !after.localApplied && after.retryAt==0f && !pending.cancelled && pending.prepared,
                "client resets local flags and keeps prepare");
            PassiveItem item; Check(plugin.crestBindings.TryGetItem(token,out item) && ReferenceEquals(item,replacement),"rebound by saved index");
            var host=new EtgMultiplayerPlugin {participantId=owner,sessionEpoch=12};
            host.RestoreCrestTransactions(s);
            Check(host.crestOfferings[prepare.operation].cancelled && host.crestOfferings[commit.operation].committed
                && host.crestOfferings[commit.operation].frame.epoch==12,"host cancels old prepares only");
            plugin.sessionEpoch=9; plugin.RestoreCrestRecovery(null,mounted);
            Check(plugin.crestOfferings.Count==0 && !plugin.crestBindings.TryGetItem(token,out item)
                && !plugin.crestBindings.HasEpochChanged(9),"new epoch with absent suffix clears old bindings");
        }
        public static string RunCrestRecoveryTests()
        {
            Codec(); Recovery();
            return "checks="+checks+" negatives="+negatives;
        }
'@
$cs = @"
using System;
using System.Collections.Generic;
using System.IO;
namespace EtgMultiplayer {
    $($types -join [Environment]::NewLine)
    $($coordinator.Source)
    $($core.Source)
    class PassiveItem {} sealed class CathedralCrestItem : PassiveItem {}
    sealed class PlayerController { public readonly List<PassiveItem> passiveItems = new List<PassiveItem>(); }
    class StatModifier {}
    public class EtgMultiplayerPlugin {
        $($nested -join [Environment]::NewLine)
        $($fields -join [Environment]::NewLine)
        $($selected -join [Environment]::NewLine)
        $require
        $fixture
    }
}
"@
# Only isolated game state fields may be unassigned in this projection.
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5','/nowarn:0649'
$result = [EtgMultiplayer.EtgMultiplayerPlugin]::RunCrestRecoveryTests()
"PASS T3-P3-W12-09 #2972 C#5 in-memory $result callers=3/3 caps=256/4096 packet=81..209"
