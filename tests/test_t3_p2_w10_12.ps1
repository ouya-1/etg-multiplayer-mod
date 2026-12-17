#requires -Version 7.0
# T3-P2-W10-12 / #2748. Roslyn and the game-independent fixture run in memory.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$files = @(Get-EtgmSourceFile $src)
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1012Audit {
    const string Raw="sharedKeyNextTx", Holder="sharedKeyTransactionIds", Core="SharedKeyTransactionIdCore";
    static readonly string[] Sites={"BroadcastSharedKeySnapshot","SharedKeyBottleFillPostfix","SharedKeyBottleDrinkPrefix",
        "ReserveSharedKeys","DescribeSharedKeyOrder","FinishSharedShrineKeys","RunDeferredShrineEffect"};
    static readonly List<string> seen=new List<string>();
    public static SyntaxNode Parse(string src,string path) {
        var tree=CSharpSyntaxTree.ParseText(src,new CSharpParseOptions(LanguageVersion.CSharp5),path);
        var bad=tree.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);
        if(bad!=null) throw new Exception(bad.ToString());
        return tree.GetRoot();
    }
    static bool Tracked(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) &&
        (t.ValueText==Raw || t.ValueText==Holder || t.ValueText==Core); }
    public static string Violation(SyntaxNode root,int file,bool record) {
        foreach(var tr in root.DescendantTrivia())
            if(tr.IsKind(SyntaxKind.DisabledTextTrivia) && SyntaxFactory.ParseTokens(tr.ToString()).Any(Tracked))
                return "inactive owner access";
        foreach(var t in root.DescendantTokens().Where(Tracked)) {
            var n=t.Parent; var owner=n.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            if(t.ValueText==Raw) {
                if(file!=1 || owner==null || owner.Identifier.ValueText!=Core ||
                   !(owner.Parent is ClassDeclarationSyntax) || ((ClassDeclarationSyntax)owner.Parent).Identifier.ValueText!="EtgMultiplayerPlugin")
                    return "raw field outside core";
                if(n.AncestorsAndSelf().OfType<ArgumentSyntax>().Any(a=>a.RefKindKeyword.RawKind!=0))
                    return "raw storage escape";
            } else if(t.ValueText==Core) {
                var f=n.AncestorsAndSelf().OfType<FieldDeclarationSyntax>().FirstOrDefault();
                if(file!=1 || (!(n is ClassDeclarationSyntax) && (f==null || !f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Holder))))
                    return "unexpected owner construction or type use";
            } else {
                if(n is VariableDeclaratorSyntax && n.Parent is VariableDeclarationSyntax && n.Parent.Parent is FieldDeclarationSyntax &&
                   file==1 && owner!=null && owner.Identifier.ValueText=="EtgMultiplayerPlugin" &&
                   ((VariableDeclarationSyntax)n.Parent).Type.ToString()==Core) continue;
                // A holder reference can only receive Allocate(), never escape, be reset or be rebound.
                var q=n.Parent as MemberAccessExpressionSyntax;
                if(q!=null && q.Name.Span==n.Span) n=q; // p.sharedKeyTransactionIds
                var member=n.Parent as MemberAccessExpressionSyntax;
                var call=member==null ? null : member.Parent as InvocationExpressionSyntax;
                if(member==null || member.Expression.Span!=n.Span || member.Name.Identifier.ValueText!="Allocate" ||
                   call==null || call.Expression.Span!=member.Span || call.ArgumentList.Arguments.Count!=0) return "holder escape/reset";
                var m=call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                int index=m==null ? -1 : Array.IndexOf(Sites,m.Identifier.ValueText);
                if(index<0 || file!=(index<5?1:2) || owner==null || owner.Identifier.ValueText!="EtgMultiplayerPlugin")
                    return "unexpected allocation site";
                if(record) seen.Add(m.Identifier.ValueText);
            }
        }
        return null;
    }
    public static void CheckSites() {
        if(!seen.OrderBy(s=>s).SequenceEqual(Sites.OrderBy(s=>s))) throw new Exception("allocation sites: "+String.Join(",",seen));
    }
    public static string TypeText(SyntaxNode r,string name) {
        return r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==name).ToString();
    }
    static ClassDeclarationSyntax Plugin(SyntaxNode r) {
        return r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");
    }
    public static string Methods(SyntaxNode r,string[] names) {
        return String.Join("\n",names.Select(s=>Plugin(r).Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==s).ToString()));
    }
    static string Flat(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    public static string ProjectOwner(SyntaxNode r) {
        var plugin=Plugin(r);
        var c=plugin.Members.OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText==Core);
        var f=c.Members.OfType<FieldDeclarationSyntax>().Single(); var raw=f.Declaration.Variables.Single();
        var m=c.Members.OfType<MethodDeclarationSyntax>().Single();
        var holder=plugin.Members.OfType<FieldDeclarationSyntax>().Single(x=>x.Declaration.Variables.Any(v=>v.Identifier.ValueText==Holder));
        if(!c.Modifiers.Any(SyntaxKind.PrivateKeyword) || !c.Modifiers.Any(SyntaxKind.SealedKeyword) || c.Members.Count!=2 ||
           !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
           f.Declaration.Type.ToString()!="long" || raw.Identifier.ValueText!=Raw || Flat(raw.Initializer.Value)!="DateTime.UtcNow.Ticks" ||
           !holder.Modifiers.Any(SyntaxKind.PrivateKeyword) || !holder.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) ||
           holder.Modifiers.Any(SyntaxKind.StaticKeyword) || holder.Declaration.Type.ToString()!=Core ||
           Flat(holder.Declaration.Variables.Single().Initializer.Value)!="new"+Core+"()" ||
           m.Modifiers.Any(SyntaxKind.StaticKeyword) || m.ReturnType.ToString()!="long" || m.ParameterList.Parameters.Count!=0 ||
           m.Identifier.ValueText!="Allocate" || Flat(m.Body)!="{return++"+Raw+";}") throw new Exception("single instance counter/command contract");
        return holder.ToString()+"\n"+c.ToString();
    }
}
'@
$keyPath = [IO.Path]::GetFullPath((Join-Path $src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharedKeys.cs'))
$shrinePath = [IO.Path]::GetFullPath((Join-Path $src 'World/EtgMultiplayerShrines.cs'))
$keys = $shrines = $null
foreach ($f in $files) {
    $root = [W1012Audit]::Parse([IO.File]::ReadAllText($f.FullName),$f.FullName)
    $role = if ($f.FullName -eq $keyPath) { $keys=$root; 1 } elseif ($f.FullName -eq $shrinePath) { $shrines=$root; 2 } else { 0 }
    $violation = [W1012Audit]::Violation($root,$role,$true)
    if ($violation) { throw "$($f.FullName): $violation" }
}
if (!$keys -or !$shrines) { throw 'Missing production keys/shrines source' }
[W1012Audit]::CheckSites()
$negative = 0
function Reject([string]$code,[int]$role,[string]$expected) {
    $actual = [W1012Audit]::Violation([W1012Audit]::Parse($code,'negative.cs'),$role,$false)
    if ($actual -ne $expected) { throw "Expected '$expected', got '$actual': $code" }
    $script:negative++
}
foreach ($s in 'p.sharedKeyNextTx = 7;', '++sharedKeyNextTx;', 'Use(ref p.sharedKeyNextTx);','Use(out sharedKeyNextTx);') {
    Reject "partial class EtgMultiplayerPlugin { void F(){ $s } }" 1 'raw field outside core'
}
Reject 'partial class EtgMultiplayerPlugin { void F(){ var x=sharedKeyTransactionIds; } }' 1 'holder escape/reset'
Reject 'partial class EtgMultiplayerPlugin { void ClearSession(){ sharedKeyTransactionIds.Allocate(); } }' 1 'unexpected allocation site'
Reject 'partial class EtgMultiplayerPlugin { class SharedKeyTransactionIdCore { void F(){ Use(ref sharedKeyNextTx); } } }' 1 'raw storage escape'
Reject @'
class Other {
#if FUTURE_BUILD
    void F(){ p.sharedKeyNextTx++; }
#endif
}
'@ 0 'inactive owner access'

# Whole production allocation methods and lifecycle methods; no hand-written copies of their decisions.
$owner = [W1012Audit]::ProjectOwner($keys)
$keyMethods = [W1012Audit]::Methods($keys,[string[]]@('BroadcastSharedKeySnapshot','SharedKeySnapshot','SharedKeyHostReady',
    'SharedKeyBottleFillPostfix','SharedKeyBottleDrinkPrefix','ReserveSharedKeys','SettleSharedKeys','DescribeSharedKeyOrder',
    'ClearSharedKeyFloorState','ResetSharedKeysForNewRun','AdvanceSharedKeysFloor','ImportSharedKeyCheckpoint'))
$shrineMethods = [W1012Audit]::Methods($shrines,[string[]]@('FinishSharedShrineKeys','RunDeferredShrineEffect'))
$ledger = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharedKeysCore.cs'))
$model = @"
using System.Reflection;
using System.Linq;
using EtgMultiplayerMod;
$ledger
namespace EtgMultiplayer {
$([W1012Audit]::TypeText($keys,'SharedKeySettlement'))
$([W1012Audit]::TypeText($keys,'SharedKeyBottleBook'))
public sealed class EtgMultiplayerPlugin {
$owner
$([W1012Audit]::TypeText($keys,'SharedKeyOrder'))
$([W1012Audit]::TypeText($shrines,'SharedShrineKeys'))
$keyMethods
$shrineMethods

    // Stand-ins only for native objects, transport, and unrelated scene services.
    static EtgMultiplayerPlugin Instance;
    static class Time { internal const float unscaledTime=17f; }
    public sealed class EmptyBottleItem { public enum EmptyBottleContents { NONE, KEY } public EmptyBottleContents Contents; }
    public sealed class PlayerController { public List<EmptyBottleItem> activeItems=new List<EmptyBottleItem>(); public object CurrentGun; }
    sealed class GameManager { internal static bool HasInstance=true; internal static GameManager Instance=new GameManager();
        internal PlayerController PrimaryPlayer=new PlayerController(); }
    sealed class NetPickup { public int netId; public bool claimed; }
    sealed class Local { public readonly SharedKeyBottleBook sharedKeyBottleBook=new SharedKeyBottleBook();
        public readonly Dictionary<EmptyBottleItem,SharedKeyOrder> sharedKeyBottles=new Dictionary<EmptyBottleItem,SharedKeyOrder>();
        public readonly Dictionary<Guid,bool> sharedKeyAvailability=new Dictionary<Guid,bool>();
        public long sharedKeyProbe,sharedKeyProbePending; public float sharedKeyNextSnapshot; }
    readonly Local sharedKeysLocalState=new Local(); readonly SharedKeyLedger sharedKeyLedger=new SharedKeyLedger();
    readonly List<SharedKeyOrder> sharedKeyOrders=new List<SharedKeyOrder>(); readonly List<int> sharedKeyLeases=new List<int>();
    SharedKeyOrder sharedKeyReplaying,queued;
    Guid sharedKeyRun,runId=Guid.NewGuid(),participantId=Guid.NewGuid();
    int sharedKeyFloor,sharedKeyBalance,hostFloorCounter,myFloor=1;
    long sharedKeyVersion; const ushort SharedKeyCheckStock=2;
    bool IsClient,hosting=true,SharedKeysActive=true,HasManualPeer=true,ClientRecoveryBlocked,CheckpointLocalBlocked,castle;
    int collected,castleChecks,infiniteChecks; long atParticipant,atInfinite,atStock,atNative;
    byte[] broadcast;
    RunDifficultyRules GetActiveFloorDifficultyRules(){return new RunDifficultyRules();}
    void ApplySharedKeyMirror(int count,long version){}
    void BroadcastWorldPacket(byte[] b){broadcast=b;}
    bool SharedKeyCastle(){castleChecks++;return castle;}
    void QueueSharedKeyOrder(SharedKeyOrder o){queued=o;}
    void CommitHostPickup(NetPickup p,byte slot){p.claimed=true;}
    static void NoteSharedKeyCollected(){Instance.collected++;}
    Guid ParticipantForSlot(int slot){atParticipant=Cursor;return participantId;}
    bool HostVerifiedInfiniteKey(int slot){infiniteChecks++;atInfinite=Cursor;return false;}
    sealed class ShopItemController { public int ModifiedPrice; }
    sealed class BaseShopController { public int id; }
    sealed class Slot { public ShopItemController item; }
    sealed class NpcShopRuntime { public List<Slot> slots=new List<Slot>(); }
    readonly Dictionary<BaseShopController,NpcShopRuntime> npcShopRuntimes=new Dictionary<BaseShopController,NpcShopRuntime>();
    int EnvironmentId(int unused,BaseShopController s){return s.id;}
    int SharedKeyStockGen(Slot s){atStock=Cursor;return 7;}

    struct ShrineTransactionKey { public int slot,shrineId; }
    readonly Dictionary<ShrineTransactionKey,SharedShrineKeys> sharedKeyShrines=new Dictionary<ShrineTransactionKey,SharedShrineKeys>();
    SharedShrineKeys sharedShrineRoll;
    sealed class Component { public int id; public SharedShrineKeys keys; public void DoShrineEffect(PlayerController p){} }
    sealed class PendingShrineInteraction { public Component shrine; public PlayerController player; public int shrineId; public uint txn;
        public object paymentGun,lease; public byte donationMask; public byte[] sharedKeyReceipt; public ShrineOutcome outcome; public IntVector2 outcomeCell;
        public bool requiresPaymentGun,hostRoll,committed,cancelled,effectStarted,effectDone,failed,expectRelay; }
    enum ShrineOutcome { None } enum ShrineKind { Dice } struct IntVector2 {}
    sealed class ShrineRule { public bool hostExecutes,worldObjectBenefit; }
    static class ShrineRules { internal static ShrineKind Classify(int markers){return ShrineKind.Dice;}
        internal static ShrineRule RuleOf(ShrineKind k){return new ShrineRule();} }
    sealed class Scene { public int shrineEffectsSkipped; public void RecordEffect(){} }
    readonly Scene shrinesState=new Scene(),shrineDispatch=new Scene();
    static class AccessTools { public static MethodInfo Method(Type t,string name,Type[] p){return t.GetMethod(name,p);} }
    bool pendingCurrent=true,nativeSuccess=true,costRefused,dropAfterNative,throwNative;
    bool PendingShrineCurrent(PendingShrineInteraction p){return pendingCurrent;}
    bool ShrineHeldStateCurrent(PendingShrineInteraction p){return true;}
    int ShrineIdOf(Component c){return c.id;} int ShrineMarkersOf(Component c){return 0;}
    bool ShrineLocalGateFailed(Component s,PlayerController p){return false;}
    SharedShrineKeys DescribeSharedShrine(Component c){return c.keys;}
    void RollbackLocalShrine(PendingShrineInteraction p){} void RequestShrineOutcome(PendingShrineInteraction p){}
    void AdvanceDeferredShrineConversation(PendingShrineInteraction p){} void LogBoth(string s){}
    sealed class NativeFault : Exception {}
    bool InvokeReservedShrineNative(Component s,PlayerController p,object lease,bool host,bool world,
        out ShrineOutcome outcome,out IntVector2 cell,out bool denied,byte mask) {
        atNative=Cursor; Check(ReferenceEquals(sharedShrineRoll,s.keys),"native sees roll before receipt allocation");
        if(throwNative) throw new NativeFault();
        if(dropAfterNative) pendingCurrent=false;
        outcome=ShrineOutcome.None; cell=new IntVector2(); denied=costRefused; return nativeSuccess;
    }

    static readonly FieldInfo counter=typeof(SharedKeyTransactionIdCore).GetField("sharedKeyNextTx",BindingFlags.NonPublic|BindingFlags.Instance);
    // Reflection seeds otherwise unreachable numeric boundaries, never product code.
    long Cursor { get { return (long)counter.GetValue(sharedKeyTransactionIds); } }
    long expected;
    void Seed(long n){counter.SetValue(sharedKeyTransactionIds,n);expected=n;}
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    void Step(int issued,string label){expected+=issued; Check(Cursor==expected,label+" (expected "+expected+", got "+Cursor+")");}
    static SharedKeyPacket Decode(byte[] bytes){SharedKeyPacket p;
        if(bytes==null || bytes.Length!=104 || bytes[7]!=255 || !SharedKeyWire.TryDecode(bytes,out p))throw new Exception("104-byte K frame");
        return p;}
    bool Settled(long id,SharedKeyCategory kind){return sharedKeyLedger.ExportCheckpoint().Settled.Any(x=>
        x.TxId==id && x.PlayerId==participantId && x.Category==kind && x.Phase==SharedKeyPhase.Committed);}

    void ProbeAndBottles() {
        Instance=this; castle=true;
        ResetSharedKeysForNewRun(); Step(0,"new run with a nonempty wallet");
        Check(castleChecks==0 && Decode(broadcast).TxId==0,"probe short-circuits on balance");
        sharedKeyLedger.ResetForNewRun(sharedKeyRun,0);
        castle=false; BroadcastSharedKeySnapshot(); Step(0,"not Castle 1");
        IsClient=true; castle=true; BroadcastSharedKeySnapshot(); Step(0,"client cannot probe");
        IsClient=false; BroadcastSharedKeySnapshot(); Step(1,"empty Castle stock poll");
        Check(sharedKeysLocalState.sharedKeyProbe==Cursor && Decode(broadcast).TxId==Cursor && Decode(broadcast).Flags==2,
            "probe and outgoing packet share the same new id");
        castle=false;
        var bottle=new EmptyBottleItem{Contents=EmptyBottleItem.EmptyBottleContents.KEY}; var actor=GameManager.Instance.PrimaryPlayer;
        actor.activeItems.Add(bottle); var entry=new NetPickup{netId=13};
        SharedKeyBottleFillPostfix(bottle,entry,true); Step(0,"host fill retires without credit"); Check(entry.claimed,"host retire");
        IsClient=true; entry=new NetPickup{netId=14};
        SharedKeyBottleFillPostfix(bottle,entry,false); myFloor=0; SharedKeyBottleFillPostfix(bottle,entry,true);
        Step(0,"skipped original and invalid floor"); myFloor=1; SharedKeyBottleFillPostfix(bottle,entry,true); Step(1,"client bottle credit");
        Check(queued.packet.TxId==Cursor && queued.packet.TargetId==SharedKeyBottleBook.Source(1,14),"client order uses source and id");
        var original=queued; queued=null; SharedKeyBottleDrinkPrefix(bottle,actor); Step(0,"client drink reuses fill id");
        Check(queued==original && queued.packet.TxId==Cursor && queued.packet.Flags==SharedKeyBottleBook.Drink,"drink is a replay");
        IsClient=false; hosting=false; SharedKeyBottleDrinkPrefix(bottle,actor); Step(0,"host not ready");
        hosting=true; ClientRecoveryBlocked=true; SharedKeyBottleDrinkPrefix(bottle,actor); Step(0,"recovery gate before ledger");
        ClientRecoveryBlocked=false; Guid who=participantId; participantId=Guid.Empty;
        SharedKeyBottleDrinkPrefix(bottle,actor); Step(1,"refused direct credit consumes id");
        Check(atParticipant==Cursor-1 && sharedKeyLedger.SharedKeyCount==0 && bottle.Contents==EmptyBottleItem.EmptyBottleContents.KEY,
            "participant evaluated before allocation; denied credit has no reward");
        participantId=who; SharedKeyBottleDrinkPrefix(bottle,actor); Step(1,"accepted credit follows rejected id");
        Check(Settled(Cursor,SharedKeyCategory.Direct) && collected==1 && bottle.Contents==EmptyBottleItem.EmptyBottleContents.NONE,
            "real ledger stores the new direct id before bottle clears");
    }
    void ReservationsAndShop() {
        SharedKeyTxOutcome hold;
        hosting=false; Check(!ReserveSharedKeys(0,10,2,SharedKeyCategory.Lock,true,out hold) && hold.TxId==0,"not-ready hold");
        Step(0,"not ready"); hosting=true;
        Check(!ReserveSharedKeys(0,10,2,SharedKeyCategory.Lock,false,out hold),"insufficient keys"); Step(1,"rejected reservation consumes id");
        Check(hold.TxId==Cursor && hold.Reason==SharedKeyReason.InsufficientKeys && atParticipant==Cursor-1 && infiniteChecks==0,
            "reserve argument order; false allowInfinite skips inventory");
        Check(ReserveSharedKeys(0,10,1,SharedKeyCategory.Lock,true,out hold),"payable reservation"); Step(1,"accepted reservation");
        Check(hold.TxId==Cursor && atParticipant==Cursor-1 && atInfinite==Cursor && infiniteChecks==1,
            "participant before id, inventory after, ledger receives issued id");
        SettleSharedKeys(hold,false); Step(0,"cancelled hold never rewinds");
        var view=new ShopItemController{ModifiedPrice=4}; var shop=new BaseShopController(); var buyer=GameManager.Instance.PrimaryPlayer;
        SharedKeyOrder o;
        Check(!DescribeSharedKeyOrder(view,shop,buyer,true,out o),"missing shop");
        var rt=npcShopRuntimes[shop]=new NpcShopRuntime();
        Check(!DescribeSharedKeyOrder(view,shop,buyer,true,out o),"missing shelf");
        rt.slots.Add(new Slot{item=view}); Check(!DescribeSharedKeyOrder(view,shop,buyer,true,out o),"unbound shop");
        Step(0,"no id before shop identity gates");
        shop.id=41; Check(!DescribeSharedKeyOrder(view,shop,buyer,true,out o),"invalid Flynt price"); Step(1,"price refusal keeps its id");
        Check(o.packet.TxId==Cursor && atStock==Cursor,"allocation before stock generation and final price check");
        Check(DescribeSharedKeyOrder(view,shop,buyer,false,out o),"ordinary key shop"); Step(1,"shop credit");
        Check(o.packet.TxId==Cursor && o.packet.Phase==SharedKeyPhase.Credit && o.packet.TargetId==41,"shop credit packet");
        view.ModifiedPrice=2; Check(DescribeSharedKeyOrder(view,shop,buyer,true,out o),"valid Flynt price"); Step(1,"shop reserve");
        Check(o.packet.TxId==Cursor && o.packet.Phase==SharedKeyPhase.Reserve,"Flynt uses the same counter");
    }
    PendingShrineInteraction Pending(bool random) {
        var c=new Component{id=19,keys=new SharedShrineKeys{random=random,reward=2,cost=1}};
        return new PendingShrineInteraction{shrine=c,shrineId=c.id,txn=6,player=GameManager.Instance.PrimaryPlayer};
    }
    void ShrineKeysAndReceipts() {
        var k=new ShrineTransactionKey{slot=0,shrineId=17};
        var s=new SharedShrineKeys{player=participantId,reward=2}; sharedKeyShrines[k]=s; sharedShrineRoll=s;
        FinishSharedShrineKeys(k,false); Step(0,"failed shrine"); Check(sharedShrineRoll==null && !sharedKeyShrines.ContainsKey(k),"failed roll retired");
        s.reward=0; sharedKeyShrines[k]=s; FinishSharedShrineKeys(k,true); Step(0,"zero reward short-circuits");
        Guid who=participantId; participantId=s.player=Guid.Empty; s.reward=2; sharedKeyShrines[k]=s;
        FinishSharedShrineKeys(k,true); Step(1,"ledger denies empty shrine owner, id consumed");
        Check(sharedKeyLedger.SharedKeyCount==1,"refused shrine leaves balance alone");
        participantId=s.player=who; sharedKeyShrines[k]=s; FinishSharedShrineKeys(k,true); Step(1,"successful shrine credit");
        Check(Settled(Cursor,SharedKeyCategory.Direct) && sharedKeyLedger.SharedKeyCount==3,"reward follows denied id");
        Check(ReserveSharedKeys(0,23,2,SharedKeyCategory.Lock,false,out s.hold),"dice hold"); Step(1,"original hold");
        s.cost=1; s.limit=2; s.reward=1; sharedKeyShrines[k]=s; FinishSharedShrineKeys(k,true);
        Step(2,"downsize allocates re-reservation before reward");
        Check(Settled(Cursor-1,SharedKeyCategory.Lock) && Settled(Cursor,SharedKeyCategory.Direct) && sharedKeyLedger.SharedKeyCount==3,
            "resized hold paid before reward");

        nativeSuccess=false; var p=Pending(true); Check(!RunDeferredShrineEffect(p) && p.sharedKeyReceipt==null,"unsuccessful native roll");
        nativeSuccess=true; costRefused=true; p=Pending(true); Check(!RunDeferredShrineEffect(p) && p.sharedKeyReceipt==null,"refused native cost");
        costRefused=false; p=Pending(false); Check(RunDeferredShrineEffect(p) && p.sharedKeyReceipt==null,"nonrandom roll");
        Guid run=sharedKeyRun; sharedKeyRun=Guid.Empty; p=Pending(true);
        Check(RunDeferredShrineEffect(p) && p.sharedKeyReceipt==null,"no run identity"); sharedKeyRun=run;
        Step(0,"receipt admission short-circuits before allocation");
        throwNative=true; bool propagated=false;
        try{RunDeferredShrineEffect(Pending(true));}catch(NativeFault){propagated=true;}
        throwNative=false; Check(propagated && sharedShrineRoll==null,"native exception unwinds roll"); Step(0,"native failed before receipt");
        dropAfterNative=true; p=Pending(true); Check(!RunDeferredShrineEffect(p),"pending removed after native");
        Step(1,"stale pending still keeps already issued receipt id"); var wire=Decode(p.sharedKeyReceipt);
        Check(atNative==Cursor-1 && sharedShrineRoll==null && wire.TxId==Cursor && wire.Draw==6 &&
            wire.TargetId==19 && wire.Amount==3 && wire.Cost==1,"receipt after native/finally and before freshness recheck");
        dropAfterNative=false; pendingCurrent=true; p=Pending(true); Check(RunDeferredShrineEffect(p),"current pending resolves");
        Step(1,"valid receipt uses next id"); Check(Decode(p.sharedKeyReceipt).TxId==Cursor,"no replay of stale receipt id");
    }
    void Transitions() {
        castle=true; AdvanceSharedKeysFloor(2); Step(0,"advance floor");
        Check(sharedKeysLocalState.sharedKeyProbe==0 && Decode(broadcast).FloorGeneration==2 && Decode(broadcast).TxId==0,
            "floor state clears before snapshot, counter survives");
        var saved=sharedKeyLedger.ExportCheckpoint(); runId=Guid.NewGuid(); ResetSharedKeysForNewRun();
        Step(0,"host run reset"); Check(sharedKeyRun==runId && Decode(broadcast).RunId==runId,"new run published");
        ImportSharedKeyCheckpoint(saved); Step(0,"checkpoint restore");
        Check(sharedKeyRun==saved.RunId && sharedKeyFloor==2 && Decode(broadcast).RunId==saved.RunId,"restored run published");
        IsClient=true; ResetSharedKeysForNewRun(); Step(0,"client run reset");
        Check(sharedKeyRun==Guid.Empty && sharedKeysLocalState.sharedKeyProbe==0,"client run/probe cleared independently");
        Check(sharedKeyTransactionIds.Allocate()==expected+1,"first subsequent transaction continues"); Step(1,"no scene/session reseed");
    }
    public static int Run() {
        long before=DateTime.UtcNow.Ticks; var a=new EtgMultiplayerPlugin(); long middle=DateTime.UtcNow.Ticks;
        var b=new EtgMultiplayerPlugin(); long after=DateTime.UtcNow.Ticks;
        Check(before<=a.Cursor && a.Cursor<=middle && middle<=b.Cursor && b.Cursor<=after,"each instance seeded at construction from UTC ticks");
        Check(!ReferenceEquals(a.sharedKeyTransactionIds,b.sharedKeyTransactionIds),"owners are not shared");
        long start=a.Cursor; Check(a.sharedKeyTransactionIds.Allocate()==start+1,"first result is pre-incremented");
        a.Seed(100); b.Seed(400);
        a.ProbeAndBottles(); a.ReservationsAndShop(); a.ShrineKeysAndReceipts(); a.Transitions();
        b.Step(0,"all A operations leave B untouched");
        Check(b.sharedKeyTransactionIds.Allocate()==401,"B retains own sequence"); b.Step(1,"B next id");
        b.Seed(-1); Check(b.sharedKeyTransactionIds.Allocate()==0 && b.sharedKeyTransactionIds.Allocate()==1,"zero is not skipped");
        b.Seed(long.MaxValue); Check(b.sharedKeyTransactionIds.Allocate()==long.MinValue,"original unchecked long wrap");
        a.Step(0,"B and wrap do not touch A"); return checks;
    }
}
public struct RunDifficultyRules { public int EvaluateRewardTier(){return 0;} }
}
"@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/define:ETGM_DIFFICULTY_OFFLINE_TEST','/optimize+','/nowarn:0649,0414,0169'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W10-12 #2748: C#5 in-memory $n/$n checks; Roslyn src=$($files.Count); real allocation sites=7/7; external raw reads/writes/ref/out/mutable escapes=0; negative controls=$negative/$negative; K frame=104 B, wire=255."
