#requires -Version 7.0
# T3-P2-W12-12 / #2772: no game process, assembly file, or compiler scratch output.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$src = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../../src')).FullName
$files = [string[]]@(Get-EtgmSourceFile $src | ForEach-Object FullName)
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($dll in $libs) { Add-Type -Path $dll }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Collections','System.Collections.Immutable','System.Linq')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1212Audit
{
    const string Raw="sharedShrineRoll", Holder="shrineRollContext", Core="ShrineSharedKeyRollContextCore";
    const string Shrine="EtgMultiplayerShrines.cs", Keys="EtgMultiplayerSharedKeys.cs";
    static readonly string[] Operations={"BindForNative","Clear","FinishTransaction","RecordRandomCost","RecordRandomReward"};
    public static int Negatives, FieldWrites;
    static void Need(bool ok,string why){ if(!ok)throw new InvalidOperationException(why); }
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static SyntaxNode Parse(string text,string path){
        var root=CSharpSyntaxTree.ParseText(text,new CSharpParseOptions(LanguageVersion.CSharp5),path).GetRoot();
        var error=root.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);
        Need(error==null,"C# 5 syntax: "+error);
        return root;
    }
    static bool Tracked(SyntaxToken t){return t.IsKind(SyntaxKind.IdentifierToken) &&
        (t.ValueText==Raw || t.ValueText==Holder || t.ValueText==Core);}
    static SyntaxNode WholeName(SyntaxNode n){
        var m=n.Parent as MemberAccessExpressionSyntax;
        if(m!=null && m.Name==n)n=m;
        while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
        return n;
    }
    static string Use(SyntaxNode n){
        var a=n.Parent as ArgumentSyntax;
        if(a!=null && a.RefKindKeyword.RawKind!=0)return a.RefKindKeyword.ValueText;
        var write=n.Parent as AssignmentExpressionSyntax;
        if((write!=null && write.Left==n) || n.Parent.IsKind(SyntaxKind.PreIncrementExpression) ||
           n.Parent.IsKind(SyntaxKind.PreDecrementExpression) || n.Parent.IsKind(SyntaxKind.PostIncrementExpression) ||
           n.Parent.IsKind(SyntaxKind.PostDecrementExpression))return "write";
        return "read";
    }
    static void Audit(SyntaxNode r,string file,List<string> sites){
        foreach(var t in r.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(t.ToString()).Any(Tracked),"inactive owner access");
        foreach(var t in r.DescendantTokens().Where(Tracked)){
            var n=t.Parent; var type=n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            var method=n.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            var field=n.AncestorsAndSelf().OfType<FieldDeclarationSyntax>().FirstOrDefault();
            bool inCore=file==Shrine && type!=null && type.Identifier.ValueText==Core;
            bool ownerField=file==Shrine && type!=null && type.Identifier.ValueText=="EtgMultiplayerPlugin" &&
                field!=null && field.Declaration.Variables.Any(v=>v.Identifier.ValueText==Holder);
            if(t.ValueText==Core){
                Need((inCore && n is ClassDeclarationSyntax) || ownerField,"unexpected core use"); continue;
            }
            if(t.ValueText==Raw){
                var whole=WholeName(n);
                Need(inCore,"external raw "+Use(whole));
                Need(!n.Ancestors().OfType<ArgumentSyntax>().Any(a=>a.RefKindKeyword.RawKind!=0),"storage by reference");
                var member=whole.Parent as MemberAccessExpressionSyntax;
                if(member!=null && member.Expression==whole)
                    Need(new[]{"limit","cost","reward","random"}.Contains(member.Name.Identifier.ValueText),"mutable roll member escape");
                if(Use(whole)=="write"){
                    Need(method!=null && (method.Identifier.ValueText=="BindForNative" || method.Identifier.ValueText=="Clear"),"unexpected raw writer");
                    if(sites!=null)FieldWrites++;
                }
                continue;
            }
            if(ownerField && n is VariableDeclaratorSyntax)continue;
            var expr=WholeName(n);
            var access=expr.Parent as MemberAccessExpressionSyntax;
            Need(access!=null && access.Expression==expr,"holder escape");
            string op=access.Name.Identifier.ValueText;
            var invoke=access.Parent as InvocationExpressionSyntax;
            Need(op=="CurrentLimit" ? Use(access)=="read" :
                Operations.Contains(op) && invoke!=null && invoke.Expression==access,"unexpected holder use");
            Need(method!=null && type!=null && type.Identifier.ValueText=="EtgMultiplayerPlugin","holder outside plugin methods");
            if(sites!=null)sites.Add(file+":"+method.Identifier.ValueText+"/"+op);
        }
    }
    static readonly string[] Hooks={"SharedShrineCheckPrefix","SharedShrineCostPrefix","SharedShrineBenefitPrefix"};
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax plugin,string name){
        return plugin.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);
    }
    // Exercise the real bind, native call and finally from each path without recreating its surrounding game.
    static string NativeBlock(MethodDeclarationSyntax method){
        var guarded=method.DescendantNodes().OfType<TryStatementSyntax>().Single(t=>
            t.Block.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i=>i.Expression.ToString()=="InvokeReservedShrineNative"));
        var siblings=((BlockSyntax)guarded.Parent).Statements; int i0=siblings.IndexOf(guarded);
        Need(i0>0 && Flat(siblings[i0-1])==Holder+".BindForNative(keys);","missing pre-native bind");
        Need(guarded.Finally!=null && Flat(guarded.Finally.Block)=="{"+Holder+".Clear();}","missing native finally clear");
        return siblings[i0-1].ToString()+"\n"+guarded.ToString();
    }
    static void Reject(Action run,string expected){
        try{run();}catch(InvalidOperationException e){if(e.Message==expected){Negatives++;return;}throw;}
        throw new Exception("negative control accepted: "+expected);
    }
    public static Dictionary<string,string> Project(string[] files){
        var p=new Dictionary<string,string>(); var sites=new List<string>(); ClassDeclarationSyntax shrine=null,keys=null;
        foreach(string path in files){
            string file=Path.GetFileName(path); var root=Parse(File.ReadAllText(path),path);
            try{Audit(root,file,sites);}catch(InvalidOperationException ex){throw new Exception(path+": "+ex.Message,ex);}
            if(file==Shrine || file==Keys){
                var plugin=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");
                if(file==Shrine)shrine=plugin;else keys=plugin;
            }
        }
        string[] expected={Shrine+":GateShrineEffect/BindForNative",Shrine+":DecideShrineUse/BindForNative",
            Shrine+":DecideShrineUse/Clear",Shrine+":RunDeferredShrineEffect/BindForNative",Shrine+":RunDeferredShrineEffect/Clear",
            Shrine+":FinishSharedShrineKeys/FinishTransaction",Keys+":ClearSharedKeyFloorState/Clear",
            Shrine+":"+Hooks[0]+"/CurrentLimit",Shrine+":"+Hooks[1]+"/RecordRandomCost",Shrine+":"+Hooks[2]+"/RecordRandomReward"};
        Need(sites.OrderBy(s=>s).SequenceEqual(expected.OrderBy(s=>s)) && FieldWrites==2,"owner sites: "+string.Join(",",sites));
        var core=shrine.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==Core);
        var raw=core.Members.OfType<FieldDeclarationSyntax>().Single(); var holder=shrine.Members.OfType<FieldDeclarationSyntax>()
            .Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Holder));
        Need(core.Modifiers.Any(SyntaxKind.PrivateKeyword) && core.Modifiers.Any(SyntaxKind.SealedKeyword) &&
            Flat(raw)=="privateSharedShrineKeys"+Raw+";" &&
            Flat(holder)=="privatereadonly"+Core+Holder+"=new"+Core+"();","field scope, default, or lifetime");
        var limit=core.Members.OfType<PropertyDeclarationSyntax>().Single();
        var methods=core.Members.OfType<MethodDeclarationSyntax>().ToArray();
        Need(limit.Identifier.ValueText=="CurrentLimit" && Flat(limit.Type)=="int?" &&
            limit.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration) &&
            methods.All(m=>m.ReturnType.ToString()=="void" && !m.Modifiers.Any(SyntaxKind.StaticKeyword) &&
                     m.ParameterList.Parameters.All(a=>a.Modifiers.Count==0)) &&
            methods.Select(m=>m.Identifier.ValueText).OrderBy(s=>s).SequenceEqual(Operations.OrderBy(s=>s)) &&
            core.Members.Count==2+methods.Length,"mutable/context API escape");
        p["owner"]=holder.ToString()+"\n"+core.ToString();
        p["roll"]=shrine.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="SharedShrineKeys").ToString();
        p["methods"]=string.Join("\n",Hooks.Concat(new[]{"GateShrineEffect","FinishSharedShrineKeys"}).Select(s=>Method(shrine,s).ToString()))
            +"\n"+Method(keys,"ClearSharedKeyFloorState").ToString();
        p["host"]=NativeBlock(Method(shrine,"DecideShrineUse")); p["deferred"]=NativeBlock(Method(shrine,"RunDeferredShrineEffect"));
        foreach(string kind in new[]{"write","ref","out","read"}){
            string stmt=kind=="write" ? "p.sharedShrineRoll=null;" : kind=="read" ? "var x=p.sharedShrineRoll;" : "Take("+kind+" p.sharedShrineRoll);";
            Reject(delegate{Audit(Parse("class Other {void F(){"+stmt+"}}","fault"),"Other.cs",null);},"external raw "+kind);
        }
        Reject(delegate{Audit(Parse("class Other {\n#if NEVER\nvoid F(){p.sharedShrineRoll=null;}\n#endif\n}","fault"),"Other.cs",null);},"inactive owner access");
        Reject(delegate{Audit(Parse("class Other {void F(){Take(p.shrineRollContext);}}","fault"),"Other.cs",null);},"holder escape");
        string coreStart="class EtgMultiplayerPlugin { class "+Core+" { void F(){";
        foreach(string kind in new[]{"ref","out"})
            Reject(delegate{Audit(Parse(coreStart+"Take("+kind+" "+Raw+");}}}","fault"),Shrine,null);},"storage by reference");
        Reject(delegate{Audit(Parse(coreStart+"Take("+Raw+".rewards);}}}","fault"),Shrine,null);},"mutable roll member escape");
        Reject(delegate{var r=Parse("class X {void F(){shrineRollContext.BindForNative(keys);try {InvokeReservedShrineNative();} finally {}}}","fault");
            NativeBlock(r.DescendantNodes().OfType<MethodDeclarationSyntax>().Single());},"missing native finally clear");
        return p;
    }
}
'@
$p = [W1212Audit]::Project($files)
$model = @"
using System;
using System.Collections.Generic;
using System.Linq;
namespace W1212 {
public sealed class EtgMultiplayerPlugin {
$($p['owner'])
$($p['roll'])
$($p['methods'])

    // Game-facing doubles and observable collaborators; the hook/finish/reset code above is unmodified.
    static EtgMultiplayerPlugin Instance;
    public class Component {}
    public class PlayerController { public Wallet carriedConsumables; public bool infinite; }
    public class Wallet { public int KeyBullets; }
    public class ShrineCost { public enum CostType { KEY, OTHER } public CostType costType; public int cost; }
    public class ShrineBenefit { public enum BenefitType { KEY, OTHER } public BenefitType benefitType; public float amount; }
    static class Mathf { public static int calls; public static int RoundToInt(float n){calls++;return (int)Math.Round(n,MidpointRounding.ToEven);} }
    static bool IsLocalPlayerHoldingInfiniteKey(PlayerController p){return p.infinite;}
    bool SharedKeysActive=true,IsClient;
    struct ShrineTransactionKey { public int slot,shrineId; }
    struct SharedKeyTxOutcome { public int ReservedCost; }
    enum SharedKeyCategory { Lock } enum SharedKeyReason { Shrine }
    sealed class TxIds { public long Allocate(){return 1;} }
    sealed class Ledger { public bool TryCreditDirect(Guid id,long tx,int amount,SharedKeyReason reason){return true;} }
    readonly Ledger sharedKeyLedger=new Ledger(); readonly TxIds sharedKeyTransactionIds=new TxIds();
    Guid participant=Guid.NewGuid();
    Guid ParticipantForSlot(int slot){return participant;}
    bool ReserveSharedKeys(int slot,long id,int cost,SharedKeyCategory c,bool infinite,out SharedKeyTxOutcome outcome){
        outcome=new SharedKeyTxOutcome{ReservedCost=cost};return true;
    }
    Action<bool> onSettle;
    void SettleSharedKeys(SharedKeyTxOutcome hold,bool spend){if(onSettle!=null)onSettle(spend);}
    void BroadcastSharedKeySnapshot(){}
    sealed class Book : Dictionary<ShrineTransactionKey,SharedShrineKeys> {
        internal Action<string> retired;
        public new bool Remove(ShrineTransactionKey k){bool ok=base.Remove(k);if(retired!=null)retired("remove");return ok;}
        public new void Clear(){base.Clear();if(retired!=null)retired("shrines");}
    }
    readonly Book sharedKeyShrines=new Book();
    sealed class TraceClear { public Action observed; public void Clear(){if(observed!=null)observed();} }
    sealed class Local { internal TraceClear sharedKeyAvailability=new TraceClear(); internal int sharedKeyProbe,sharedKeyProbePending;
        internal object grappleOrder; internal Dictionary<int,long> grappleHits = new Dictionary<int,long>();
        internal float sharedKeyNextSnapshot; }
    readonly TraceClear sharedKeyOrders=new TraceClear(),sharedKeyLeases=new TraceClear();
    readonly Local sharedKeysLocalState=new Local(); object sharedKeyReplaying;
    sealed class Tx { public ShrineTransactionKey request; public PlayerController player; public object lease; public int outcome,cell; }
    sealed class ShrineNativeInvocation { public Tx transaction; public bool costRejected; }
    sealed class Pending { public PlayerController player; public object lease; public byte donationMask; }
    sealed class Rule { public bool worldObjectBenefit; }
    static class ShrineUseLedger { public static ShrineTransactionKey KeyOf(ShrineTransactionKey k){return k;} }
    ShrineNativeInvocation invocation; SharedShrineKeys nextKeys; bool reserve=true;
    bool UseShrineAuthority(Component shrine){return true;}
    bool GateShrineTransaction(Component shrine,PlayerController player,bool hostRoll,out object state){state=invocation;return true;}
    bool BeginSharedShrineKeys(ShrineTransactionKey key,Component shrine,out SharedShrineKeys keys){keys=nextKeys;return reserve;}
    void LogBoth(string s){throw new Exception(s);} void HoldShrineConversation(Component s,object x){}

    Action native;
    bool InvokeReservedShrineNative(Component shrine,PlayerController player,object lease,bool host,bool world,out int outcome,
        out int cell,out bool costRejected,byte donationMask=0){outcome=cell=0;costRejected=false;native();return true;}
    void Host(SharedShrineKeys keys){
        Component shrine=new Component(); Tx transaction=new Tx(); Rule rule=new Rule(); bool ran,hostRoll=false,costRejected;
        $($p['host'])
    }
    void Deferred(SharedShrineKeys keys){
        Component shrine=new Component(); Pending pending=new Pending(); Rule rule=new Rule(); int outcome,cell; bool success,costRejected;
        $($p['deferred'])
    }

    static int checks;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    static bool Price(ShrineCost price,PlayerController player,bool nativeResult,bool expectOriginal){
        bool answer=nativeResult;
        Check(SharedShrineCheckPrefix(price,player,ref answer)==expectOriginal,"price prefix branch");
        return answer;
    }
    void HooksAndInstances(EtgMultiplayerPlugin other){
        var cost=new ShrineCost{cost=4};var gain=new ShrineBenefit{amount=2.5f};
        var player=new PlayerController{carriedConsumables=new Wallet{KeyBullets=3}};
        Check(shrineRollContext.CurrentLimit==null && other.shrineRollContext.CurrentLimit==null,"both default null");
        Instance=null;
        Check(Price(cost,player,true,true) && SharedShrineCostPrefix(cost) && SharedShrineBenefitPrefix(gain),"no plugin defers");
        Instance=this;SharedKeysActive=false;
        Check(!Price(cost,player,false,true) && SharedShrineCostPrefix(cost) && SharedShrineBenefitPrefix(gain),"disabled defers");
        SharedKeysActive=true;
        Check(!Price(cost,null,true,false) && !Price(cost,new PlayerController(),true,false),"no player/wallet denies");
        Check(!Price(cost,player,true,false),"no roll: wallet too small");
        player.infinite=true;Check(Price(cost,player,false,false),"no roll: infinite key");player.infinite=false;
        cost.cost=3;Check(Price(cost,player,false,false),"no roll: exact local count");
        Check(!SharedShrineCostPrefix(cost) && !SharedShrineBenefitPrefix(gain) && Mathf.calls==0,"no roll ignores capture/rounding");
        shrineRollContext.BindForNative(new SharedShrineKeys{limit=0});player.infinite=true;
        cost.cost=1;Check(!Price(cost,player,true,false),"bound zero limit is distinct from no roll, even with an infinite key");
        cost.cost=0;Check(Price(cost,null,false,false),"zero cost fits a bound zero limit");player.infinite=false;cost.cost=3;
        var fixedKeys=new SharedShrineKeys{cost=8,reward=9,limit=2};
        shrineRollContext.BindForNative(fixedKeys);
        Check(!Price(cost,player,true,false),"host limit overrides sufficient local wallet");
        cost.cost=2;Check(Price(cost,null,false,false),"host positive limit includes equality even without wallet");
        Check(!SharedShrineCostPrefix(cost) && !SharedShrineBenefitPrefix(gain) && fixedKeys.cost==8 && fixedKeys.reward==9 && Mathf.calls==0,
            "fixed roll untouched");
        var random=new SharedShrineKeys{random=true,limit=5};var otherRoll=new SharedShrineKeys{random=true,limit=1,cost=73,reward=74};
        shrineRollContext.BindForNative(random);other.shrineRollContext.BindForNative(otherRoll);IsClient=true;cost.cost=4;
        Check(!Price(cost,player,true,false),"client ignores higher bound limit");player.carriedConsumables.KeyBullets=9;
        cost.cost=6;Check(Price(cost,player,false,false),"client ignores lower bound limit");
        Check(!SharedShrineCostPrefix(cost) && !SharedShrineBenefitPrefix(gain) && random.cost==6 && random.reward==2 && Mathf.calls==1,
            "current random cost and rounded reward on client");
        gain.amount=3.5f;SharedShrineBenefitPrefix(gain);Check(random.reward==4,"round-to-even, overwrite not accumulate");
        gain.amount=-3.2f;cost.cost=-5;SharedShrineCostPrefix(cost);SharedShrineBenefitPrefix(gain);
        Check(random.cost==0 && random.reward==0,"negative cost and reward clamp to zero");
        cost.costType=ShrineCost.CostType.OTHER;gain.benefitType=ShrineBenefit.BenefitType.OTHER;gain.amount=11f;cost.cost=11;
        Check(Price(cost,player,true,true) && SharedShrineCostPrefix(cost) && SharedShrineBenefitPrefix(gain)
            && random.cost==0 && random.reward==0 && Mathf.calls==3,"non-key types defer without captures");
        IsClient=false;shrineRollContext.BindForNative(null);
        Check(shrineRollContext.CurrentLimit==null && other.shrineRollContext.CurrentLimit==1 && otherRoll.cost==73 && otherRoll.reward==74,
            "null replaces context; instances isolated");
        other.shrineRollContext.Clear();
    }
    void GatesAndNative(){
        Instance=this;var shrine=new Component();var player=new PlayerController();object state;
        var previous=new SharedShrineKeys{limit=2};nextKeys=new SharedShrineKeys{limit=3,random=true};
        shrineRollContext.BindForNative(previous);invocation=new ShrineNativeInvocation{transaction=new Tx()};
        reserve=false;
        Check(!GateShrineEffect(shrine,player,out state) && ReferenceEquals(state,invocation) && invocation.costRejected &&
            shrineRollContext.CurrentLimit==2,"rejected reservation does not bind");
        reserve=true;invocation.costRejected=false;
        Check(GateShrineEffect(shrine,player,out state) && !invocation.costRejected && shrineRollContext.CurrentLimit==3,
            "local prefix binds admitted keys before the original");
        shrineRollContext.Clear();SharedKeysActive=false;
        Check(GateShrineEffect(shrine,player,out state) && shrineRollContext.CurrentLimit==null,"disabled local prefix does not bind");
        SharedKeysActive=true;
        foreach(bool host in new[]{true,false})foreach(bool fail in new[]{false,true}){
            var active=new SharedShrineKeys{random=true,limit=17};
            var replacement=new SharedShrineKeys{random=true,limit=23};
            shrineRollContext.BindForNative(previous);
            int calls=0;native=delegate{
                calls++;Check(shrineRollContext.CurrentLimit==17,"native observes bound keys");
                SharedShrineCostPrefix(new ShrineCost{cost=7});
                Check(active.cost==7 && previous.cost==0,"native hook writes only this roll");
                shrineRollContext.BindForNative(replacement);if(fail)throw new ApplicationException("native");
            };
            bool caught=false;try{if(host)Host(active);else Deferred(active);}catch(ApplicationException){caught=true;}
            Check(calls==1 && caught==fail && shrineRollContext.CurrentLimit==null,
                "both native paths: unconditional clear on return and exception");
        }
    }
    void FinishAndFloor(){
        Instance=this;var k=new ShrineTransactionKey{slot=1,shrineId=8};
        var active=new SharedShrineKeys{limit=4,random=true};var old=new SharedShrineKeys{limit=4,random=true};
        shrineRollContext.BindForNative(active);
        FinishSharedShrineKeys(k,false);
        Check(shrineRollContext.CurrentLimit==4,"missing transaction leaves active context");
        sharedKeyShrines[k]=old;int removes=0,settles=0;
        sharedKeyShrines.retired=delegate(string op){
            removes++;Check(op=="remove" && !sharedKeyShrines.ContainsKey(k) && shrineRollContext.CurrentLimit==4,
                "transaction removed before conditional clear");
        };
        onSettle=delegate(bool paid){settles++;Check(!paid && shrineRollContext.CurrentLimit==4,"stale completion keeps current roll");};
        FinishSharedShrineKeys(k,false);
        SharedShrineCostPrefix(new ShrineCost{cost=3});
        Check(active.cost==3 && old.cost==0,"equal-valued but distinct old roll cannot clear the new roll");
        sharedKeyShrines[k]=active;
        onSettle=delegate(bool paid){settles++;Check(!paid && shrineRollContext.CurrentLimit==null,"matching roll cleared before settlement");};
        FinishSharedShrineKeys(k,false);Check(removes==2 && settles==2,"both rejected completions observed");
        active.player=participant;active.hold=new SharedKeyTxOutcome{ReservedCost=active.cost};
        shrineRollContext.BindForNative(active);sharedKeyShrines[k]=active;
        onSettle=delegate(bool paid){settles++;Check(paid && shrineRollContext.CurrentLimit==null,"successful completion cleared before payment");};
        FinishSharedShrineKeys(k,true);Check(removes==3 && settles==3,"successful completion removed and paid once");

        shrineRollContext.BindForNative(active);sharedKeyShrines[k]=active;
        var order=new List<string>();
        sharedKeyOrders.observed=delegate{order.Add("orders");};sharedKeyLeases.observed=delegate{order.Add("leases");};
        sharedKeyShrines.retired=delegate(string op){order.Add(op);Check(op=="shrines" && sharedKeyShrines.Count==0 &&
            shrineRollContext.CurrentLimit==4,"floor empties shrine book before clearing context");};
        sharedKeysLocalState.sharedKeyAvailability.observed=delegate{order.Add("availability");Check(sharedKeyShrines.Count==0 &&
            shrineRollContext.CurrentLimit==null,"availability clears after context");};
        sharedKeysLocalState.sharedKeyProbe=9;sharedKeysLocalState.sharedKeyProbePending=10;
        sharedKeysLocalState.grappleOrder=new object(); sharedKeysLocalState.grappleHits[2]=4;
        sharedKeyReplaying=new object();sharedKeysLocalState.sharedKeyNextSnapshot=13f;
        ClearSharedKeyFloorState();
        Check(sharedKeysLocalState.grappleOrder==null && sharedKeysLocalState.grappleHits.Count==0,"floor must retire pending grapple delivery");
        Check(string.Join(",",order)=="orders,leases,shrines,availability" && sharedKeysLocalState.sharedKeyProbe==0 &&
            sharedKeysLocalState.sharedKeyProbePending==0 && sharedKeyReplaying==null && sharedKeysLocalState.sharedKeyNextSnapshot==0f,
            "remaining original floor reset state and order");
    }
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();a.HooksAndInstances(b);a.GatesAndNative();a.FinishAndFloor();return checks;
    }
}
}
"@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169,0219'
$n = [W1212.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W12-12 #2772: C#5 in-memory=$n/$n; Roslyn src=$($files.Count); owner writes=$([W1212Audit]::FieldWrites); external direct writes/ref/out/mutable escapes=0/0/0/0; integration sites=10/10; negative controls=$([W1212Audit]::Negatives)/$([W1212Audit]::Negatives)."
