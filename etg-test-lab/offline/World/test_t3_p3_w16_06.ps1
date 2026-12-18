#requires -Version 7
# W16-06: run the actual storage adapter/flow against a byte-array store; no game or save paths.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit($path) {
    $source = [IO.File]::ReadAllText((Join-Path $repo $path))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $opts)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "$path C#5: $($tree.GetDiagnostics())" }
    $tree.GetRoot().Members[0]
}
function Members($type, [string]$names) {
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $found = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        $expected = if ($name -ceq 'CaptureNpcHostTransactions') { 2 } else { 1 }
        if ($found.Count -ne $expected) { throw "Expected $expected $($type.Identifier).$name; got $($found.Count)" }
        foreach ($node in $found) { $node.ToString() }
    }
}
$flow = Unit 'src/World/EtgMultiplayerNpcTradeStorage.cs'
if ($flow.Name.ToString() -cne 'EtgMultiplayer' -or $flow.Members.Count -ne 1 -or
    $flow.Members[0].Identifier.ValueText -cne 'NpcTradeStorageFlow' -or
    $flow.Members[0].Modifiers.ToString() -cne 'internal static' -or
    $flow.Members[0].ToString() -match '\b(EtgMultiplayerPlugin|UnityEngine|GameManager|PlayerController|File|SlotManager)\b') {
    throw 'Storage flow leaks the physical store, game objects or plugin.'
}
$plugin = (Unit 'src/World/EtgMultiplayerNpcGunPayment.cs').Members[0]
if ($plugin.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { throw 'Missing delivery adapter.' }
$exists = @(Members $plugin 'NpcHostJournalExists')
if (($exists[0] -replace '\s','') -cne 'privatestaticboolNpcHostJournalExists(stringpath){returnSystem.IO.File.Exists(path);}') {
    throw 'The physical existence check no longer matches the memory seam.'
}
$adapter = @(
    Members $plugin 'RecoveryKindNpcHost NpcHostJournalFormat npcHostJournalWriting npcJournalRetry npcHostJournalClock npcHostJournalGeneration HostNpcJournalGenerationCore NpcHostJournal'
    Members $plugin 'PersistNpcContributionState NpcHostJournalCurrent NpcHostJournalPath NpcHostJournalWrite PersistNpcHostJournal SameNpcHostPayload ValidateNpcHostJournal ValidateNpcHostSuccessor EncodeNpcHostJournal DecodeNpcHostJournal CaptureNpcHostTransactions TickNpcHostJournal'
    Members $plugin 'npcTradeJournal npcTradeGeneration NpcTradeStorageTailState npcTradeStorageTail npcTradeNativePayments npcTradeRecoveredClaims npcTradeGrantActive npcTradePersistedGeneration'
    Members $plugin 'ValidateNpcTradeEquipment EncodeNpcTradeEquipment DecodeNpcTradeEquipment WriteNpcTradeJournal ReadNpcTradeJournal NpcAuthorityBranch NpcTradeStorageReady AssertNpcTradeInventoryCapture CaptureLocalNpcTrades ValidateNpcTradeAssets'
    Members $plugin 'RestoreNpcTradeCheckpoint RestoreLocalNpcTrades PreparedNpcTradeRestore NpcTradeRestorePort PrepareLocalNpcTrades InstallLocalNpcTrades MergeNpcTradeLocalEvidence EnsureNpcHostTransactions NpcHostReadPort PersistLocalNpcTrades NpcLocalPersistencePort CommitNpcHostTransactions NpcTradeCommitPort CaptureHostNpcTrades RestoreHostNpcTrades ResetNpcTransactions'
    Members (Unit 'src/World/EtgMultiplayerNpcContributions.cs').Members[0] 'NpcDebitEvidence NpcContribution MaxNpcContributions WriteNpcRewardEvidence ReadNpcRewardEvidence ValidateNpcRewardGroups NpcReceiptOperation SameNpcEquipment WriteNpcContributions ReadNpcContributions ValidateNpcContributionInventory'
    Members (Unit 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestConversation.cs').Members[0] 'CrestRecoverySnapshot ValidateCrestRecovery WriteCrestRecovery ReadCrestRecovery'
    Members (Unit 'src/Session/EtgMultiplayerRecoveryState.cs').Members[0] 'MaxRecoveryBytes RequireRecovery'
) -join [Environment]::NewLine
$types = foreach ($file in 'World/NpcTradeLedger','World/EtgMultiplayerNpcTradeJournalManager','World/EtgMultiplayerNpcHostJournal',
    'World/EtgMultiplayerNpcJournalRetryCore','World/EtgMultiplayerNpcTradeDelivery','World/EtgMultiplayerNpcCheckpoint','World/EtgMultiplayerNpcRewardReceipt',
    'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestOffering','Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestRecovery',
    'Networking/EtgMultiplayerCrestOfferingWire') {
    (Unit "src/$file.cs").Members | ForEach-Object ToString
}

# The leaves below stand in only for the store, Unity and adjacent recovery codecs.
# The host envelope body, trade/crest codecs, successor validations and journal are production members.
$fixture = @'
internal class CompatPickupWireMap {}
internal struct Vector2 { public float x,y; public Vector2(float a,float b){ x=a; y=b; } }
internal class PickupObject { public int PickupObjectId; }
internal class Gun : PickupObject {}
internal class DebrisObject { public T[] GetComponentsInChildren<T>(bool all){ return new T[0]; } }
internal static class PickupObjectDatabase {
    internal static int missing=-1;
    internal static PickupObject GetById(int id){ return id==missing ? null : new Gun{PickupObjectId=id}; }
}
internal class PlayerController { public object healthHaver=new object(); }
internal static class Time { public static float unscaledTime=0f; }
public partial class EtgMultiplayerPlugin {
    private sealed class NpcTradeReward { }
    private sealed class LocalDrop { }
    private class GameManager {
        public static readonly GameManager Instance=new GameManager();
        public static Action onNextWorldCheck;
        public static bool HasInstance { get {
            Action cb=onNextWorldCheck; onNextWorldCheck=null; if(cb!=null) cb(); return true;
        } }
        public PlayerController PrimaryPlayer=new PlayerController();
        public object Dungeon=new object(); public bool IsLoadingLevel;
    }
    private class RecoveryInventory {
        public int value;
        public List<RecoveryEquipment> guns=new List<RecoveryEquipment>(), passives=new List<RecoveryEquipment>();
    }
    private class ItemState { public int kind=1, pickupId; public List<int> mergedGunIds=new List<int>(); }
    private class RecoveryEquipment { public ItemState state=new ItemState(); public List<int> mergedGuns=new List<int>(); }
    private class RecoveryPickupRefs {
        public byte[] storedTrades,localTrades; public bool Stamped;
        public int ReadId(int n){return n;} public int WriteId(int n){return n;}
        public static RecoveryPickupRefs WriteHeader(BinaryWriter w){ return new RecoveryPickupRefs(); }
        public static RecoveryPickupRefs ReadHeader(BinaryReader r){ return new RecoveryPickupRefs(); }
    }
    private class NpcGunPayment {}
    private class CheckpointPlayer { public byte[] npcTransactions; }
    private class Floor { public int generation=5; }
    private class HostCheckpoint {
        public Guid incomeBranch; public Floor floor=new Floor(); public byte[] npcTransactions;
        public Dictionary<int,CheckpointPlayer> players=new Dictionary<int,CheckpointPlayer>();
    }
    private class Currency { public Guid incomeBranchAuthority=Id(2); }
    private class Ids { public List<int> seen=new List<int>(); public void ObserveTradePickup(int id){seen.Add(id);} }
    private readonly Currency currencyState=new Currency(); private readonly Ids pickupGrantAndIdentity=new Ids();
    private object currentFloorDescriptor=new object(), npcTradeClaimInFlight;
    private bool IsClient, sessionStarted=true, recoveryRuntimeEnabled=true;
    private bool settlementPending,settlementFinalized,ClientRecoveryBlocked,CheckpointLocalBlocked;
    private string recoveryDirectory="memory"; private Guid participantId=Id(1),branch=Id(2);
    private int hostFloorCounter=4,myFloor=4; private uint sessionEpoch=7;
    private Guid CurrentBranchId(){return branch;} private bool CanUseLocalNpc(PlayerController p){return p!=null;}
    private readonly List<NpcContribution> npcContributions=new List<NpcContribution>();
    private RecoveryInventory inventory=new RecoveryInventory(); private CrestRecoverySnapshot crest=new CrestRecoverySnapshot();
    private static int liveInventory, decodes; private int captures, clients;
    private Exception error;
    private static readonly Dictionary<string,byte[]> disk=new Dictionary<string,byte[]>();
    private static string trace,expectedPath;
    private static Action duringEncode,afterEncode,afterWrite; private static bool failWrite;
    private void ReportNpcInteractionError(Exception e){error=e;}
    private bool PersistClientRecovery(){clients++; return true;}
    private static bool IsFinite(float v){return !float.IsNaN(v) && !float.IsInfinity(v);}
    private RecoveryInventory CaptureCrestRecoveryInventory(PlayerController p,out CrestRecoverySnapshot snap) {
        captures++; snap=crest; return inventory;
    }
    private static RecoveryInventory CaptureRecoveryInventory(PlayerController p){return new RecoveryInventory{value=liveInventory};}
    private List<NpcContribution> CaptureNpcContributions(RecoveryInventory i){return new List<NpcContribution>(npcContributions);}
    private void RestoreNpcContributionRecords(List<NpcContribution> rows){npcContributions.Clear();npcContributions.AddRange(rows);}
    private void RestoreCrestTransactions(CrestRecoverySnapshot c){crest=c;}
    partial void ResetNpcTransactions(); partial void RestoreNpcTradeCheckpoint(CheckpointPlayer p);
    private void ResetNpcTradeRuntime(){}
    private static bool NpcHostJournalExists(string path){ CheckPath(path); trace+="E"; return disk.ContainsKey(path); }
    private static void CheckPath(string path){if(path!=expectedPath)throw new Exception("unexpected memory key: "+path);}
    private static byte[] ReadRecoveryFile(string path,byte kind){
        CheckPath(path); if(kind!=4)throw new Exception("wrong kind"); trace+="R";
        byte[] bytes; return disk.TryGetValue(path,out bytes)?bytes:null;
    }
    private static void WriteRecoveryFile(string path,byte kind,byte[] bytes){
        CheckPath(path); if(kind!=4)throw new Exception("wrong kind"); trace+="W";
        if(failWrite)throw new IOException("simulated write failure");
        disk[path]=(byte[])bytes.Clone(); var cb=afterWrite; afterWrite=null;if(cb!=null)cb();
    }
    private static byte[] EncodeRecoveryInventory(RecoveryInventory i,RecoveryPickupRefs refs=null){
        Action cb=duringEncode;duringEncode=null;if(cb!=null)cb();
        if(afterEncode!=null){ GameManager.onNextWorldCheck=afterEncode;afterEncode=null; }
        return BitConverter.GetBytes(i.value);
    }
    private static RecoveryInventory DecodeRecoveryInventory(byte[] b,RecoveryPickupRefs refs=null){
        decodes++;return new RecoveryInventory{value=BitConverter.ToInt32(b,0)};
    }
    private static void WriteRecoveryEquipment(BinaryWriter w,List<RecoveryEquipment> items,byte kind,RecoveryPickupRefs refs=null){
        w.Write((byte)items.Count);foreach(var e in items)w.Write(e.state.pickupId);
    }
    private static void ReadRecoveryEquipment(BinaryReader r,List<RecoveryEquipment> items,byte kind,int maximum,RecoveryPickupRefs refs=null){
        int n=r.ReadByte();if(n>maximum)throw new InvalidDataException("fixture equipment count");
        for(int i=0;i<n;i++)items.Add(Equip(r.ReadInt32()));
    }
    private static RecoveryEquipment Equip(int id){return new RecoveryEquipment{state=new ItemState{pickupId=id}};}
    private static Guid Id(int n){return new Guid(n,0,0,new byte[8]);}
    private static EtgMultiplayerPlugin Fresh(){
        disk.Clear();trace="";decodes=0;liveInventory=0;duringEncode=afterEncode=afterWrite=null;
        GameManager.onNextWorldCheck=null; GameManager.Instance.IsLoadingLevel=false;failWrite=false;
        PickupObjectDatabase.missing=-1;
        var p=new EtgMultiplayerPlugin();
        expectedPath=Path.Combine("memory","npc-host-"+Id(1).ToString("N")+"-"+Id(2).ToString("N")+"-00000007.bin");
        return p;
    }
    private static int checks,rejections;
    private static void Check(bool ok,string name){if(!ok)throw new Exception(name+"; trace="+trace);checks++;}
    private static void Reject(Action f,string message){
        try{f();}catch(InvalidDataException e){Check(e.Message==message,"wrong rejection: "+e.Message);rejections++;return;}
        throw new Exception("accepted: "+message);
    }
    private static void Denied(EtgMultiplayerPlugin p,string message,string io){
        byte[] old=disk[expectedPath];trace="";p.error=null;
        Check(!p.PersistNpcContributionState(),"unsaved result: "+message);
        Check(p.error!=null && p.error.Message==message && p.npcJournalRetry.IsDirty && !p.npcHostJournalWriting,
            "reported error / dirty / released guard: "+message);
        Check(trace==io && Object.ReferenceEquals(old,disk[expectedPath]),"prior evidence not replaced: "+message);rejections++;
    }
    private static NpcTrade Trade(int n,bool paid) {
        var t=new NpcTrade{id=Id(100+n),host=Id(1),branch=Id(2),participant=Id(1),service=Id(20+n),epoch=7,floor=4,kind=3};
        t.payments.Add(new NpcTradePayment{id=Id(900+n),inventoryIndex=n,authorized=true,equipment=EncodeNpcTradeEquipment(Equip(10+n)),
            stage=paid?NpcTradePaymentStage.Paid:NpcTradePaymentStage.Reserved,
            local=paid?NpcTradeLocalPayment.Paid:NpcTradeLocalPayment.Waiting});
        if(paid){t.result=EncodeNpcTradeEquipment(Equip(40+n));t.pickupId=n+1;t.claim=NpcTradeClaim.Committed;}
        return t;
    }
    private static void Writer(){
        var p=Fresh();Check(RecoveryKindNpcHost==4 && NpcHostJournalFormat==2,"host kind/format");
        p.IsClient=true;Check(p.PersistNpcContributionState() && p.clients==1 && !p.npcJournalRetry.IsDirty &&
            p.npcHostJournalGeneration==0 && trace=="","client never opens host store");p.IsClient=false;
        p.sessionStarted=false;Check(!p.PersistNpcContributionState() && p.captures==0 && trace=="" &&
            p.npcJournalRetry.IsDirty && !p.npcHostJournalWriting,"invalid initial snapshot");p.sessionStarted=true;
        Check(p.PersistNpcContributionState() && trace=="REW" && !p.npcJournalRetry.IsDirty,"first write");
        byte[] good=disk[expectedPath];trace="";
        Check(p.PersistNpcContributionState() && trace=="RE" && decodes==1 && ReferenceEquals(good,disk[expectedPath]) &&
            !p.npcJournalRetry.IsDirty,"equal bytes still decoded and validated; no rewrite");
        disk[expectedPath]=null;Denied(p,"Invalid existing NPC host journal; preserved.","RE");
        var other=new EtgMultiplayerPlugin();
        Check(!ReferenceEquals(p.npcTradeJournal,other.npcTradeJournal) && !ReferenceEquals(p.npcTradeStorageTail,other.npcTradeStorageTail) &&
            !other.npcJournalRetry.IsDirty && other.npcHostJournalGeneration==0,"second plugin has independent journal, scratch and generation");
        var corrupt=new byte[good.Length+1];Array.Copy(good,corrupt,good.Length);corrupt[good.Length]=99;
        disk[expectedPath]=corrupt;Denied(p,"Unexpected NPC host journal suffix.","RE");
        disk[expectedPath]=good;int generation=p.npcHostJournalGeneration;trace="";
        afterEncode=delegate{p.npcHostJournalClock.InvalidateSnapshot();};
        Check(!p.PersistNpcContributionState() && trace=="" && p.npcHostJournalGeneration==generation+2 &&
            p.npcJournalRetry.IsDirty && !p.npcHostJournalWriting,"generation changed after encode: disk untouched");
        duringEncode=delegate{Check(!p.PersistNpcContributionState() && p.npcHostJournalWriting,"reentrant admission");};
        Check(!p.PersistNpcContributionState() && trace=="" && p.npcJournalRetry.IsDirty && !p.npcHostJournalWriting,"outer stale write");
        duringEncode=delegate{p.hostFloorCounter++;};
        Check(!p.PersistNpcContributionState() && trace=="" && p.npcJournalRetry.IsDirty,"native changed floor");
        p.hostFloorCounter--;p.inventory.value++;failWrite=true;
        Denied(p,"simulated write failure","REW");trace="";failWrite=false;p.TickNpcHostJournal(0f);
        Check(trace=="REW" && !p.npcJournalRetry.IsDirty && !p.npcHostJournalWriting,"retry writes before dirty-clear");
    }
    private static void Evidence(){
        var p=Fresh();var trade=Trade(1,true);p.npcTradeJournal.BeginRestore(new List<NpcTrade>{trade});
        var frame=new CrestOfferingFrame{command=CrestOfferingCommand.Commit,operation=Id(80),requester=p.participantId,
            token=Id(81),floor=4,door=2,request=1,epoch=7};
        frame.offerings.Add(p.participantId,frame.token);p.crest.transactions.Add(frame);
        var row=new NpcContribution{id=Id(55),participant=p.participantId,operation=trade.id,epoch=7,originEpoch=5,floor=4,
            inventoryIndex=-1,service=2,debit=NpcDebitEvidence.Removed,equipment=Equip(12),rewardId=35,requestedId=35,
            rewardEvidence=NpcRewardEvidence.Returned,rewardEquipment=Equip(35)};
        p.npcContributions.Add(row); Check(p.PersistNpcContributionState(),"committed fixture write");
        trade.claim=NpcTradeClaim.None;Denied(p,"NPC trade: claim regression","RE");trade.claim=NpcTradeClaim.Committed;
        byte[] reward=trade.result;trade.result=EncodeNpcTradeEquipment(Equip(90));Denied(p,"NPC trade: result replacement","RE");trade.result=reward;
        p.crest.transactions.Clear();Denied(p,"NPC host journal would lose a committed crest offering; preserved.","RE");p.crest.transactions.Add(frame);
        row.rewardEvidence=NpcRewardEvidence.Observed;row.rewardEquipment=null;
        Denied(p,"NPC host journal would lose existing evidence; preserved.","RE");
        row.rewardEvidence=NpcRewardEvidence.Returned;row.rewardEquipment=Equip(35);
        p.npcContributions.Clear();Denied(p,"NPC host journal would lose existing evidence; preserved.","RE");p.npcContributions.Add(row);
        trace="";Check(p.PersistNpcContributionState() && trace=="RE" && !p.npcJournalRetry.IsDirty,"original evidence accepted intact");
        trade.epoch=8;Denied(p,"Foreign NPC transaction authority.","");trade.epoch=7;
        p.inventory.value++;trace="";Check(p.PersistNpcContributionState() && trace=="REW","nonregressing successor can change inventory");
    }
    private static void Restores(){
        var p=Fresh();p.IsClient=true;
        var interrupted=Trade(1,false);interrupted.payments[0].local=NpcTradeLocalPayment.Executing;
        var claimed=Trade(2,true);claimed.localClaim=NpcTradeLocalClaim.Prepared;
        var bytes=NpcTradeCodec.Encode(new List<NpcTrade>{interrupted,claimed});var pre=p.PrepareLocalNpcTrades(bytes);
        Check(pre.trades[0].payments[0].local==NpcTradeLocalPayment.Uncertain && pre.recoveredClaims.SetEquals(new Guid[]{claimed.id}) &&
            p.npcTradeJournal.Count==0 && p.npcTradeRecoveredClaims.Count==0,"prepare only; no second debit");
        p.InstallLocalNpcTrades(pre);
        Check(p.npcTradeJournal.Count==2 && p.npcTradeRecoveredClaims.Contains(claimed.id) && p.npcTradeGeneration==1,"install prepared evidence");
        var stale=NpcTradeCodec.Copy(claimed);stale.localClaim=NpcTradeLocalClaim.None;
        Reject(delegate{MergeNpcTradeLocalEvidence(pre.trades[1],stale);},"NPC local claim evidence regressed.");
        var less=NpcTradeCodec.Copy(interrupted);less.payments[0].local=NpcTradeLocalPayment.Prepared;
        Reject(delegate{MergeNpcTradeLocalEvidence(pre.trades[0],less);},"NPC local payment evidence regressed.");
        var mismatch=NpcTradeCodec.Copy(interrupted);mismatch.payments[0].inventoryIndex++;
        Reject(delegate{MergeNpcTradeLocalEvidence(pre.trades[0],mismatch);},"NPC payment reply changed its receipt.");
        var extra=Trade(3,false).payments[0];extra.authorized=false;
        var next=NpcTradeCodec.Copy(claimed);next.payments.Add(extra);MergeNpcTradeLocalEvidence(pre.trades[1],next);
        Check(!ReferenceEquals(pre.trades[1].payments[1].equipment,extra.equipment) &&
            NpcTradeCodec.Same(pre.trades[1].payments[1].equipment,extra.equipment),"new unreserved receipt detached");
        p.IsClient=false;p.npcTradeJournal.BeginRestore(new List<NpcTrade>{Trade(1,false)});
        var hostView=p.PrepareLocalNpcTrades(NpcTradeCodec.Encode(new List<NpcTrade>{interrupted,Trade(4,false)}));
        Check(hostView.trades.Count==1 && hostView.trades[0].payments[0].local==NpcTradeLocalPayment.Uncertain &&
            p.npcTradeJournal.At(0).payments[0].local==NpcTradeLocalPayment.Waiting,"merge into detached authority; skip harmless orphan");
        Reject(delegate{p.PrepareLocalNpcTrades(bytes);},"NPC checkpoint recipient has no matching host authority.");
        PickupObjectDatabase.missing=11;Reject(delegate{p.PrepareLocalNpcTrades(bytes);},"Missing NPC payment gun asset.");
        PickupObjectDatabase.missing=-1;
        var reserved=Trade(1,false);var unreserved=Trade(2,false);unreserved.payments[0].authorized=false;
        var cp=new HostCheckpoint{npcTransactions=NpcTradeCodec.Encode(new List<NpcTrade>{reserved,unreserved})};
        cp.players.Add(0,new CheckpointPlayer{npcTransactions=(byte[])cp.npcTransactions.Clone()});
        p.sessionEpoch=99;p.branch=Id(98);p.RestoreHostNpcTrades(cp);
        var h=NpcTradeCodec.Decode(cp.npcTransactions);var l=NpcTradeCodec.Decode(cp.players[0].npcTransactions);
        Check(h[0].epoch==99 && h[0].branch==p.branch && cp.incomeBranch==p.branch && l[0].branch==p.branch &&
            l[1].epoch==99 && h[0].payments[0].stage==NpcTradePaymentStage.Uncertain &&
            h[1].payments[0].stage==NpcTradePaymentStage.Cancelled && h[1].payments[0].local==NpcTradeLocalPayment.Cancelled,
            "continuation rebases host/recipient, never retries a reserved debit");
        cp.players[0].npcTransactions=NpcTradeCodec.Encode(new List<NpcTrade>{Trade(9,true)});
        Reject(delegate{p.RestoreHostNpcTrades(cp);},"NPC participant checkpoint is not represented by host authority.");
    }
    private static void Publish(){
        var p=Fresh();var candidate=new List<NpcTrade>{Trade(1,true)};
        Check(p.EnsureNpcHostTransactions(),"clean empty authority loaded");
        failWrite=true;Check(!p.CommitNpcHostTransactions(candidate) && p.npcTradeJournal.Count==0 &&
            !p.npcTradeStorageTail.npcTradeWriting && p.npcTradeStorageTail.npcTradeHostCandidate==null &&
            p.npcJournalRetry.IsDirty && disk.Count==0,"failed write never publishes candidate");
        failWrite=false;afterWrite=delegate{p.npcTradeJournal.RecordChange();};
        Check(!p.CommitNpcHostTransactions(candidate) && disk.Count==1 && p.npcTradeJournal.Count==0 &&
            p.npcTradeStorageTail.npcTradeLoadedBranch==Guid.Empty && p.npcTradeStorageTail.npcTradeLoadedEpoch==0 &&
            p.npcTradeStorageTail.npcTradeHostCandidate==null,"authority changed after durable write; force reread");
        Check(p.EnsureNpcHostTransactions() && p.npcTradeJournal.Count==1 && p.npcTradeJournal.At(0).claim==NpcTradeClaim.Committed &&
            p.pickupGrantAndIdentity.seen[0]==2,"durable evidence consumed, not repaid");
        var bad=p.npcTradeJournal.Snapshot();bad[0].claim=NpcTradeClaim.None;trace="";
        Check(!p.CommitNpcHostTransactions(bad) && trace=="" && p.npcTradeJournal.At(0).claim==NpcTradeClaim.Committed,"reject before candidate publication");
        Check(p.CommitNpcHostTransactions(p.npcTradeJournal.Snapshot()) && p.npcTradePersistedGeneration==p.npcTradeGeneration,
            "nonregressing generation published");
    }
    public static string Run(){
        Writer();Evidence();Restores();Publish();return "checks="+checks+" recordedRejections="+rejections;
    }
'@
$source = @(
    'using System; using System.IO; using System.Collections.Generic; namespace EtgMultiplayer {'
    $flow.Members[0].ToString()
    $types
    $fixture
    $adapter
    '}}'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649'
$result = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"W16-06 PASS C#5 memory writer+recovery: $result; no game or physical saves"
