#requires -Version 7.0
# #2758: compile projected product members in memory. All journal operations are test doubles.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$libs = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object { Join-Path $PSHOME $_ }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W1110Audit {
    const string Field="hostJournalGeneration", Raw="npcHostJournalGeneration", Owner="HostNpcJournalGenerationCore", Holder="npcHostJournalClock";
    const string Tail="npcTradeStorageTail", Backing="hostJournalClock";
    public static int Fields, Stores, Facades, Commands, RecoveryReads;
    public static SyntaxNode Parse(string s) {
        return CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    static bool Tracked(SyntaxToken t) {
        return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText==Field || t.ValueText==Raw || t.ValueText==Holder || t.ValueText==Tail || t.ValueText==Backing);
    }
    public static string Audit(string s,int file,bool count) {
        var r=Parse(s);
        foreach(var tr in r.DescendantTrivia())
            if(tr.IsKind(SyntaxKind.DisabledTextTrivia) && SyntaxFactory.ParseTokens(tr.ToString()).Any(Tracked))
                return "inactive access";
        foreach(var t in r.DescendantTokens().Where(Tracked)) {
            var n=t.Parent;
            var owner=n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            string who=owner==null ? "" : owner.Identifier.ValueText;
            bool storage=file==1 && who=="EtgMultiplayerPlugin";
            bool field=n is VariableDeclaratorSyntax && n.Parent.Parent is FieldDeclarationSyntax;
            var access=n.Parent as MemberAccessExpressionSyntax;
            if(t.ValueText==Tail) {
                if(storage && (field || (access!=null && access.Expression==n))) continue;
                var port=owner as StructDeclarationSyntax;
                var member=access==null ? null : access.Parent as MemberAccessExpressionSyntax;
                string receiver=who=="NpcHostReadPort" ? "owner" : who=="NpcTradeCommitPort" ? "host" : null;
                if(file==1 && port!=null && receiver!=null && port.Parent is ClassDeclarationSyntax &&
                    ((ClassDeclarationSyntax)port.Parent).Identifier.ValueText=="EtgMultiplayerPlugin" &&
                    port.Members.OfType<FieldDeclarationSyntax>().Count(f=>String.Concat(f.DescendantTokens().Select(tk=>tk.Text))==
                        "privatereadonlyEtgMultiplayerPlugin"+receiver+";")==1 &&
                    access!=null && access.Name==n && access.Expression.ToString()==receiver && member!=null && member.Expression==access &&
                    (new[]{"npcTradeLoadedBranch","npcTradeLoadedEpoch","npcTradeWriting",
                         who=="NpcHostReadPort" ? "npcTradeLoading" : "npcTradeHostCandidate"}).Contains(member.Name.Identifier.ValueText))continue;
                return count ? "holder escape ("+t.GetLocation().GetLineSpan()+")" : "holder escape";
            }
            if(t.ValueText==Backing) {
                if(file==1 && who=="NpcTradeStorageTailState" && field) continue;
                var ctor=n.Ancestors().OfType<ConstructorDeclarationSyntax>().FirstOrDefault();
                if(file==1 && who=="NpcTradeStorageTailState" && ctor!=null &&
                    String.Concat(ctor.DescendantTokens().Select(x=>x.Text))=="internalNpcTradeStorageTailState(){hostJournalClock=newHostNpcJournalGenerationCore(Delivery);}")continue;
                var getter=n.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
                if(storage && getter!=null && getter.Identifier.ValueText==Holder && access!=null &&
                    access.Name==n && access.Expression.ToString()==Tail && access.Parent is ReturnStatementSyntax) continue;
                return "holder escape";
            }
            if(t.ValueText==Holder) {
                var clock=n as PropertyDeclarationSyntax;
                if(storage && clock!=null && clock.Type.ToString()==Owner && clock.AccessorList!=null &&
                    clock.AccessorList.Accessors.Count==1 && clock.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) continue;
                if(access!=null && access.Expression==n && ((storage && access.Name.Identifier.ValueText=="Current") ||
                        ((storage || (file==2 && who=="EtgMultiplayerPlugin")) && access.Name.Identifier.ValueText=="InvalidateSnapshot" &&
                        access.Parent is InvocationExpressionSyntax))) {
                    if(count && access.Name.Identifier.ValueText=="InvalidateSnapshot") Commands++;
                    continue;
                }
                return "holder escape";
            }
            bool inside=file==4 && who=="NpcTradeDeliveryCoordinator" && t.ValueText==Field;
            if(n is VariableDeclaratorSyntax) {
                var declared=n.Parent.Parent as FieldDeclarationSyntax;
                if(!inside || declared==null || declared.Modifiers.ToString()!="private" || declared.Declaration.Type.ToString()!="int") return "external storage";
                if(count) Fields++; continue;
            }
            var prop=n as PropertyDeclarationSyntax;
            if(prop!=null) {
                if(file!=1 || who!="EtgMultiplayerPlugin" || prop.Type.ToString()!="int" ||
                    prop.AccessorList.Accessors.Count!=1 || !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))
                    return "writable facade";
                if(count) Facades++; continue;
            }
            foreach(var a in n.AncestorsAndSelf()) {
                var arg=a as ArgumentSyntax;
                if((arg!=null && arg.RefKindKeyword.RawKind!=0) || a is RefExpressionSyntax ||
                        a is MakeRefExpressionSyntax || a.IsKind(SyntaxKind.AddressOfExpression)) return "ref/out escape";
                var assign=a as AssignmentExpressionSyntax;
                if((assign!=null && assign.Left.Span.Contains(t.Span)) ||
                    a.IsKind(SyntaxKind.PreIncrementExpression) || a.IsKind(SyntaxKind.PostIncrementExpression) ||
                    a.IsKind(SyntaxKind.PreDecrementExpression) || a.IsKind(SyntaxKind.PostDecrementExpression)) {
                    if(!inside) return "external write";
                    if(count) Stores++;
                }
            }
            if(count && file==3) RecoveryReads++;
        }
        return null;
    }
    public static string NamespaceType(string s,string name) {
        var ns=Parse(s).DescendantNodes().OfType<NamespaceDeclarationSyntax>().Single(x=>x.Name.ToString()=="EtgMultiplayer");
        return ns.Members.OfType<BaseTypeDeclarationSyntax>().Single(t=>t.Identifier.ValueText==name).ToString();
    }
    public static string Member(string s,string name) {return TypeMember(s,"EtgMultiplayerPlugin",name);}
    public static string TypeMember(string s,string owner,string name) {
        var plugin=Parse(s).DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==owner);
        return plugin.Members.Single(m=>{
            var f=m as FieldDeclarationSyntax; var p=m as PropertyDeclarationSyntax;
            var c=m as TypeDeclarationSyntax; var fn=m as MethodDeclarationSyntax;
            return f!=null && f.Declaration.Variables.Any(x=>x.Identifier.ValueText==name) ||
                p!=null && p.Identifier.ValueText==name || c!=null && c.Identifier.ValueText==name ||
                fn!=null && fn.Identifier.ValueText==name;
        }).ToString();
    }
}
'@
# Journal DTO, writer and read facade are hosted by GunPayment. Delivery owns the clock scalar.
$journalPath = Join-Path $src 'World/EtgMultiplayerNpcGunPayment.cs'
$deliveryPath = Join-Path $src 'World/EtgMultiplayerNpcTradeDelivery.cs'
$contribPath = Join-Path $src 'World/EtgMultiplayerNpcContributions.cs'
$recoveryPath = Join-Path $src 'Session/EtgMultiplayerModSessionFloorBridge.cs'
$files = @(Get-ChildItem $src -File -Recurse -Filter '*.cs')
foreach ($f in $files) {
    $role = if ($f.FullName -eq $journalPath) {1} elseif ($f.FullName -eq $contribPath) {2} elseif ($f.FullName -eq $recoveryPath) {3} elseif ($f.FullName -eq $deliveryPath) {4} else {0}
    $bad = [W1110Audit]::Audit([IO.File]::ReadAllText($f.FullName),$role,$true)
    if ($bad) { throw "$bad in $($f.FullName)" }
}
if ([W1110Audit]::Fields -ne 1 -or [W1110Audit]::Stores -ne 1 -or [W1110Audit]::Facades -ne 1 -or
    [W1110Audit]::Commands -ne 3 -or [W1110Audit]::RecoveryReads -ne 2) { throw 'core/facade/caller inventory' }
$neg = 0
foreach ($c in @(
    @('this.npcHostJournalGeneration += 1;', 'external write'),
    @('++(@npcHostJournalGeneration);', 'external write'),
    @('F(ref npcHostJournalGeneration);', 'ref/out escape'),
    @('F(out this.npcHostJournalGeneratio\u006e);', 'ref/out escape'),
    @('var alias = npcHostJournalClock;', 'holder escape')
)) {
    if ([W1110Audit]::Audit(('class Foreign { void Bad(){'+$c[0]+'} }'),0,$false) -cne $c[1]) { throw "Missed negative: $($c[0])" }
    $neg++
}
# Even inside the owning partial, neither layer may escape via an alias.
foreach ($s in 'var alias=npcTradeStorageTail;', 'var alias=npcTradeStorageTail.hostJournalClock;') {
    if ([W1110Audit]::Audit(('class EtgMultiplayerPlugin { void Bad(){'+$s+'} }'),1,$false) -cne 'holder escape') { throw "Missed negative: $s" }
    $neg++
}
$j = [IO.File]::ReadAllText($journalPath)
$c = [IO.File]::ReadAllText($contribPath)
function Ordered([string]$body,[string[]]$steps) {
    $body = $body -replace '\s',''; $from=0
    foreach ($s in $steps) {
        $at = $body.IndexOf($s,$from,[StringComparison]::Ordinal)
        if ($at -lt 0) { throw "Missing or misordered step: $s" }; $from=$at+$s.Length
    }
}
Ordered ([W1110Audit]::Member($j,'PersistNpcContributionState')) @('if(IsClient)returnPersistClientRecovery();','npcJournalRetry.MarkDirty();','npcHostJournalClock.InvalidateSnapshot();','returnPersistNpcHostJournal();')
Ordered ([W1110Audit]::Member($c,'InstallNpcContributionRecords')) @('npcContributions.Clear();','npcContributions.AddRange(restored);','npcContributionRoutines.Clear();','npcHostJournalClock.InvalidateSnapshot();')
Ordered ([W1110Audit]::Member($c,'ResetNpcContributions')) @('ResetNpcTransactions();','npcContributions.Clear();','npcContributionRoutines.Clear();','npcJournalRetry.Reset();','npcHostJournalClock.InvalidateSnapshot();')
$flowSource=[IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerNpcTradeStorage.cs'))
$flow=[W1110Audit]::Parse($flowSource).DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NpcTradeStorageFlow' }
$writer=[W1110Audit]::Member($j,'NpcHostJournalWrite')
$flowBody=@($flow.Members | Where-Object { $_.Identifier.ValueText -cin 'IHostWriter','PersistHostJournal','RequireRecovery' } | ForEach-Object {$_.ToString()})
if($flowBody.Count -ne 3){throw 'Incomplete product flow projection'}
Ordered ($flowBody -join ' ') @('intgeneration=writer.Generation;','if(!writer.Current)returnfalse;','writer.CapturePayload();','if(!writer.Current||!NpcHostJournalPolicy.SameGeneration(generation,writer.Generation))returnfalse;','writer.ReadPrevious(outexists);','writer.Write(payload);')
Ordered $writer @('returnowner.npcHostJournalGeneration;','returnowner.NpcHostJournalCurrent(','owner.CaptureCrestRecoveryInventory(','owner.CaptureNpcContributions(','owner.CaptureNpcHostTransactions(','EncodeNpcHostJournal(','owner.NpcHostJournalPath(','ReadRecoveryFile(','WriteRecoveryFile(')
Ordered ([W1110Audit]::Member($j,'PersistNpcHostJournal')) @('if(!NpcTradeStorageFlow.PersistHostJournal(newNpcHostJournalWrite(this)))returnfalse;','npcJournalRetry.MarkSaved();','finally{npcHostJournalWriting=false;}')
# Bridge the real static storage operations to this fixture's per-instance in-memory I/O.
foreach($op in 'EncodeNpcHostJournal','ReadRecoveryFile','DecodeNpcHostJournal','ValidateNpcHostSuccessor','WriteRecoveryFile'){
    $writer=$writer.Replace(($op+'('),('owner.'+$op+'('))
}

Ordered ([IO.File]::ReadAllText($recoveryPath)) @('npcGeneration=plugin.npcHostJournalGeneration,','plugin.npcHostJournalGeneration==restore.npcGeneration')
$members = @(
    $writer
    foreach ($n in @('NpcTradeStorageTailState','npcTradeStorageTail','HostNpcJournalGenerationCore','npcHostJournalClock','npcHostJournalGeneration','npcHostJournalWriting','npcJournalRetry','RecoveryKindNpcHost','NpcHostJournal','PersistNpcContributionState','PersistNpcHostJournal','SameNpcHostPayload')) { [W1110Audit]::Member($j,$n) }
    foreach ($n in @('InstallNpcContributionRecords','ResetNpcContributions')) { [W1110Audit]::Member($c,$n) }
)
$deliverySrc = [IO.File]::ReadAllText($deliveryPath)
$generation = foreach ($n in 'hostJournalGeneration','HostJournalGeneration','InvalidateHostJournalSnapshot') {
    [W1110Audit]::TypeMember($deliverySrc,'NpcTradeDeliveryCoordinator',$n)
}
$retry = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerNpcJournalRetryCore.cs'))
$wire = [IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerCrestOfferingWire.cs'))
$policyTypes = @(
    [W1110Audit]::NamespaceType([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerNpcHostJournal.cs')), 'NpcHostJournalPolicy')
    [W1110Audit]::NamespaceType([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerNpcRewardReceipt.cs')), 'NpcRewardEvidence')
    [W1110Audit]::NamespaceType($wire, 'CrestOfferingCommand')
    [W1110Audit]::NamespaceType($wire, 'CrestOfferingFrame')
)
$code = @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
$retry
namespace EtgMultiplayer {
internal sealed class NpcTradeDeliveryCoordinator {
$($generation -join [Environment]::NewLine)
internal static NpcTradeDeliveryCoordinator WithRewards<TReward,TExport>() { return new NpcTradeDeliveryCoordinator(); }
}
$($policyTypes -join [Environment]::NewLine)
}
namespace W1110 {
internal static class NpcTradeStorageFlow {
$($flowBody -join [Environment]::NewLine)
}
public class EtgMultiplayerPlugin {
$($members -join [Environment]::NewLine)
"@ + @'
    class PlayerController {}
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    class NpcTradeReward {} class LocalDrop {}
    class NpcTrade {} // Only the element type of the unrelated tail-state list is needed here.
    class NpcContribution {} class RecoveryInventory {} class CrestRecoverySnapshot {}
    readonly List<NpcContribution> npcContributions=new List<NpcContribution>();
    readonly List<object> npcContributionRoutines=new List<object>();
    Guid participantId=Guid.NewGuid(), branch=Guid.NewGuid();
    Guid CurrentBranchId(){return branch;}
    uint sessionEpoch=1; int hostFloorCounter=1;
    bool IsClient, current=true;
    int paths,reads,writes,errors,clientSaves,transactions;
    byte[] prior;
    Action capture,encode,reset;
    bool PersistClientRecovery(){clientSaves++;return true;}
    bool NpcHostJournalCurrent(PlayerController p,Guid h,Guid b,uint e,int f){return current;}
    RecoveryInventory CaptureCrestRecoveryInventory(PlayerController p,out CrestRecoverySnapshot crest){
        crest=null; if(capture!=null)capture();return new RecoveryInventory();
    }
    List<NpcContribution> CaptureNpcContributions(RecoveryInventory i){return new List<NpcContribution>(npcContributions);}
    void CaptureNpcHostTransactions(NpcHostJournal j){}
    byte[] EncodeNpcHostJournal(NpcHostJournal j){if(encode!=null)encode();return new byte[]{42};}
    string NpcHostJournalPath(Guid h,Guid b,uint e){paths++;return "in-memory";}
    static bool NpcHostJournalExists(string path){return false;}
    byte[] ReadRecoveryFile(string path,byte k){reads++;return prior;}
    void WriteRecoveryFile(string path,byte k,byte[] data){writes++;prior=data;}
    NpcHostJournal DecodeNpcHostJournal(byte[] data){throw new Exception("unexpected Decode");}
    void ValidateNpcHostSuccessor(NpcHostJournal old,NpcHostJournal next){throw new Exception("unexpected Validate");}
    void RequireRecovery(bool ok,string msg){if(!ok)throw new Exception(msg);}
    void ReportNpcInteractionError(Exception ex){errors++;}
    void ResetNpcTransactions(){transactions++;if(reset!=null)reset();}
    static int checks;
    static void Check(bool ok,string s){if(!ok)throw new Exception(s);checks++;}
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        var core=typeof(HostNpcJournalGenerationCore);
        var flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
        var fs=core.GetFields(flags);var ps=core.GetProperties(flags);var ms=core.GetMethods(flags);
        var delivery=typeof(NpcTradeDeliveryCoordinator);
        var stored=delivery.GetFields(flags);
        Check(core.IsNestedPrivate && core.IsSealed && fs.Length==1 && fs[0].IsPrivate && fs[0].IsInitOnly && !fs[0].IsStatic &&
            fs[0].FieldType==delivery && stored.Length==1 && stored[0].IsPrivate && !stored[0].IsStatic &&
            stored[0].FieldType==typeof(int) && stored[0].Name=="hostJournalGeneration","sole private instance storage");
        var tail=typeof(NpcTradeStorageTailState);
        var holder=typeof(EtgMultiplayerPlugin).GetField("npcTradeStorageTail",flags);
        var backing=tail.GetField("hostJournalClock",flags);
        var clock=typeof(EtgMultiplayerPlugin).GetProperty("npcHostJournalClock",flags);
        var facade=typeof(EtgMultiplayerPlugin).GetProperty("npcHostJournalGeneration",flags);
        Check(holder.IsInitOnly && holder.IsPrivate && !holder.IsStatic && holder.FieldType==tail &&
            tail.IsNestedPrivate && tail.IsSealed && backing.IsInitOnly && backing.IsAssembly && !backing.IsStatic && backing.FieldType==core &&
            clock.CanRead && !clock.CanWrite && clock.PropertyType==core && clock.GetGetMethod(true).IsPrivate && !clock.GetGetMethod(true).IsStatic &&
            facade.CanRead && !facade.CanWrite && facade.PropertyType==typeof(int),"readonly owner and facade");
        Check(ReferenceEquals(a.npcHostJournalClock,a.npcTradeStorageTail.hostJournalClock) &&
            ReferenceEquals(b.npcHostJournalClock,b.npcTradeStorageTail.hostJournalClock),"forward the owned clock");
        Check(ps.Length==1 && ps[0].CanRead && !ps[0].CanWrite && ps[0].PropertyType==typeof(int) &&
            ms.Length==2,"no owner setters/collection escapes");
        foreach(var m in ms) Check(!m.IsStatic && m.GetParameters().Length==0 &&
            (m.ReturnType==typeof(void) || m.ReturnType==typeof(int)),"scalar API");
        Check(a.npcHostJournalGeneration==0 && b.npcHostJournalGeneration==0 &&
            !ReferenceEquals(a.npcHostJournalClock,b.npcHostJournalClock),"defaults and isolation");
        a.IsClient=true;Check(a.PersistNpcContributionState() && a.clientSaves==1 && a.paths==0 &&
            a.npcHostJournalGeneration==0 && !a.npcJournalRetry.IsDirty,"client bypass");a.IsClient=false;
        int observed=-1; bool dirty=false;
        a.capture=delegate {observed=a.npcHostJournalGeneration;dirty=a.npcJournalRetry.IsDirty;};
        Check(a.PersistNpcContributionState() && observed==1 && dirty && a.paths==1 && a.reads==1 && a.writes==1 &&
            !a.npcJournalRetry.IsDirty && !a.npcHostJournalWriting,"dirty then advance then save");a.capture=null;
        Check(a.PersistNpcHostJournal() && a.npcHostJournalGeneration==1 && a.paths==2 && a.writes==1,"equal payload, no advance");
        var rec=new NpcContribution();var installed=new List<NpcContribution>{rec};
        a.npcContributionRoutines.Add(new object());a.npcContributions.Add(new NpcContribution());
        a.InstallNpcContributionRecords(installed);
        Check(a.npcHostJournalGeneration==2 && a.npcContributions.Count==1 && a.npcContributions[0]==rec &&
            a.npcContributionRoutines.Count==0,"installed before invalidation");
        a.npcContributionRoutines.Add(new object());a.npcJournalRetry.MarkDirty();a.npcJournalRetry.TryScheduleRetry(0f);
        a.reset=delegate {Check(a.npcHostJournalGeneration==2 && a.npcContributionRoutines.Count==1 &&
            a.npcContributions[0]==rec && a.npcJournalRetry.IsDirty && a.npcJournalRetry.RetryRemaining>0,"transactions reset first");};
        a.ResetNpcContributions();a.reset=null;
        Check(a.transactions==1 && a.npcHostJournalGeneration==3 && a.npcContributions.Count==0 &&
            a.npcContributionRoutines.Count==0 && !a.npcJournalRetry.IsDirty && a.npcJournalRetry.RetryRemaining==0,"reset then advance");
        a.ResetNpcContributions();Check(a.npcHostJournalGeneration==4 && b.npcHostJournalGeneration==0,"empty reset still advances only owner");
        a.capture=delegate {a.InstallNpcContributionRecords(installed);};
        Check(!a.PersistNpcContributionState() && a.npcHostJournalGeneration==6 && a.paths==2 && a.reads==2 &&
            a.writes==1 && !a.npcHostJournalWriting && a.npcJournalRetry.IsDirty,"install during capture rejects before I/O");a.capture=null;
        a.encode=delegate {a.ResetNpcContributions();};
        Check(!a.PersistNpcContributionState() && a.npcHostJournalGeneration==8 && a.paths==2 && a.reads==2 &&
            a.writes==1 && !a.npcHostJournalWriting && !a.npcJournalRetry.IsDirty,"reset during encode rejects before I/O");
        bool nested=false;a.encode=delegate {nested=!a.PersistNpcContributionState();};
        Check(!a.PersistNpcContributionState() && nested && a.npcHostJournalGeneration==10 && a.paths==2 &&
            a.reads==2 && a.writes==1 && a.npcJournalRetry.IsDirty && !a.npcHostJournalWriting,"reentrant dirty rejects stale generation");
        a.encode=delegate {b.ResetNpcContributions();};
        Check(a.PersistNpcHostJournal() && a.npcHostJournalGeneration==10 && b.npcHostJournalGeneration==1 &&
            a.paths==3 && a.reads==3 && a.writes==1,"other instance does not invalidate capture");
        a.encode=delegate {throw new Exception("encode");};
        Check(!a.PersistNpcContributionState() && a.errors==1 && !a.npcHostJournalWriting && a.paths==3,"finally releases");
        a.encode=null;Check(a.PersistNpcHostJournal() && a.npcHostJournalGeneration==11 && a.paths==4,"retry without advancing");
        return checks;
    }
}}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$checks = [W1110.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W11-10 #2758 src=$($files.Count) pluginFields=0 coreFields=1 coreWrites=1 sites=3 externalWrites=0 refOut=0 mutableEscapes=0 recoveryReads=2 negative=$neg runtime=$checks C#5 in-memory; saveIO=mock"
