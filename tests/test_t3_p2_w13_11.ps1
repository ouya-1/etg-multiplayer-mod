# Standalone C#5 Roslyn ownership audit and in-memory transaction projection.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $root
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME ($dll+'.dll')))
}
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$paths = @(([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator) +
    @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location))
foreach ($p in ($paths | Sort-Object -Unique)) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p)) }
$source = @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class GuardAudit2783 {
    const string Alias="clientJournalRestoreActive", Owner="clientJournalRestoreGuard", Raw="journalRestoreInProgress", Core="ClientJournalRestoreGuardCore";
    static CSharpParseOptions opt=new CSharpParseOptions(LanguageVersion.CSharp5);
    static string Compact(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static void Need(bool b,string message){if(!b)throw new InvalidOperationException(message);}
    static bool IsWrite(SyntaxNode n){
        foreach(var a in n.Ancestors()){
            var ass=a as AssignmentExpressionSyntax; if(ass!=null && ass.Left.Span.Contains(n.Span))return true;
            var arg=a as ArgumentSyntax; if(arg!=null && arg.RefKindKeyword.RawKind!=0)return true;
            if(a is PostfixUnaryExpressionSyntax || a.IsKind(SyntaxKind.PreIncrementExpression)||a.IsKind(SyntaxKind.PreDecrementExpression))return true;
            if(a is StatementSyntax)break;
        } return false;
    }
    static string[] Audit(SyntaxNode n,string file){
        var records=new List<string>();
        foreach(var t in n.DescendantTokens()){
            string id=t.ValueText;
            if(id!=Alias && id!=Owner && id!=Raw && id!=Core)continue;
            var x=t.Parent; var cls=x.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            var m=x.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            string method=m==null?"":m.Identifier.ValueText;
            if(id==Raw){
                Need(cls!=null && cls.Identifier.ValueText==Core && file=="EtgMultiplayerRecoveryCommit.cs","raw outside Core");
                records.Add("raw");continue;
            }
            if(id==Core){Need(file=="EtgMultiplayerRecoveryCommit.cs","foreign Core reference"); records.Add("core");continue;}
            if(id==Alias){
                var prop=x as PropertyDeclarationSyntax;
                if(prop!=null){
                    Need(Compact(prop)=="privatebool"+Alias+"{get{return"+Owner+".Active;}}","mutable or wrong alias");
                    records.Add("alias");continue;
                }
                Need(x is IdentifierNameSyntax && !IsWrite(x),"raw alias write/ref/out");
                string site=file+":"+method;
                Need((file=="EtgMultiplayerCrestOffering.cs" && new[]{"PrepareLocalCrestOffering","ApplyCrestOffering","TickCrestOfferings"}.Contains(method)) ||
                     (file=="EtgMultiplayerReconnect.cs" && new[]{"RecoveryHandshakeOwnerReady","TickClientRecovery"}.Contains(method)), "unapproved alias read "+site);
                Need(x.Ancestors().OfType<IfStatementSyntax>().Any(a=>a.Condition.Span.Contains(x.Span)),"alias not a condition");
                records.Add(site);continue;
            }
            var v=x as VariableDeclaratorSyntax;
            if(v!=null){
                var fld=v.Ancestors().OfType<FieldDeclarationSyntax>().Single();
                Need(Compact(fld)=="privatereadonly"+Core+Owner+"=new"+Core+"();","owner must be private readonly instance");records.Add("owner");continue;
            }
            var member=x.Parent as MemberAccessExpressionSyntax;
            Need(member!=null && member.Expression==x && !IsWrite(x),"owner write/ref/out/escape");
            string op=member.Name.Identifier.ValueText;
            Need((op=="Active" && x.Ancestors().OfType<PropertyDeclarationSyntax>().Any(a=>a.Identifier.ValueText==Alias))
              || (member.Parent is InvocationExpressionSyntax && ((file=="EtgMultiplayerRecoveryCommit.cs" && method=="RestoreClientJournalTransaction" && (op=="Enter" || op=="Clear")) ||
                   (file=="EtgMultiplayerReconnect.cs" && method=="RefreshRecoverySaveSlot" && op=="Clear"))),"illegal guard operation");
            records.Add("ownerUse");
        } return records.ToArray();
    }
    static string CompileRun(string src,MetadataReference[] refs){
        var tree=CSharpSyntaxTree.ParseText(src,opt);
        var c=CSharpCompilation.Create("GuardProjection2783",new[]{tree},refs,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using(var ms=new MemoryStream()){
            var e=c.Emit(ms);Need(e.Success,String.Join("\n",e.Diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error)));
            return (string)Assembly.Load(ms.ToArray()).GetType("Projection").GetMethod("Run").Invoke(null,null);
        }
    }
    public static string Run(string root,MetadataReference[] refs){
        string[] files=Directory.GetFiles(Path.Combine(root,"src"),"*.cs",SearchOption.AllDirectories);
        var records=new List<string>(); SyntaxNode rc=null,re=null,rs=null;
        foreach(string f in files){
            var tree=CSharpSyntaxTree.ParseText(File.ReadAllText(f),opt,f);
            var n=tree.GetRoot(); string name=Path.GetFileName(f);
            Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"C#5 parse "+f);
            records.AddRange(Audit(n,name));
            if(name=="EtgMultiplayerRecoveryCommit.cs")rc=n;
            if(name=="EtgMultiplayerReconnect.cs")re=n;
            if(name=="EtgMultiplayerRecoveryState.cs")rs=n;
        }
        Need(records.Count(v=>v=="core")==3 && records.Count(v=>v=="raw")==5 && records.Count(v=>v=="alias")==1 && records.Count(v=>v=="owner")==1 && records.Count(v=>v=="ownerUse")==4,"ownership site count");
        Need(records.Count(v=>v.Contains(":"))==5 && records.Where(v=>v.Contains(":")).Distinct().Count()==5,"getter read set");
        foreach(string action in new[]{"clientJournalRestoreActive=true;","F(out clientJournalRestoreActive);","journalRestoreInProgress=false;","F(clientJournalRestoreGuard);"}){
            var bad=CSharpSyntaxTree.ParseText("class X { void TickCrestOfferings(){"+action+"} }",opt).GetRoot();
            bool rejected=false;try{Audit(bad,"EtgMultiplayerCrestOffering.cs");}catch(InvalidOperationException){rejected=true;}Need(rejected,"negative escaped: "+action);
        }
        var core=rc.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t=>t.Identifier.ValueText==Core);
        Need(core.Members.Count==4 && Compact(core.Members[0])=="privatebool"+Raw+";" && Compact(core.Members[1])=="internalboolActive{get{return"+Raw+";}}","core shape/default");
        Need(core.Modifiers.ToString()=="private sealed","Core must be private, sealed and per-instance");
        Need(Compact(core.Members[2])=="internalvoidEnter(){RequireRecovery(!"+Raw+",\"Client journal restoration is already in progress.\");"+Raw+"=true;}"
          && Compact(core.Members[3])=="internalvoidClear(){"+Raw+"=false;}","reject before enter; idempotent clear");
        var owner=rc.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Owner));
        var alias=rc.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(t=>t.Identifier.ValueText==Alias);
        var require=rs.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="RequireRecovery");
        var tx=rc.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="RestoreClientJournalTransaction").Body.Statements;
        Need(tx.Count==3 && Compact(tx[0])==Owner+".Enter();" && Compact(tx[1])=="ClientJournalRestorerestore=null;","enter before try");
        var tr=(TryStatementSyntax)tx[2];Need(tr.Catches.Count==1 && Compact(tr.Finally)=="finally{"+Owner+".Clear();}","finally cleanup");
        Need(Compact(tr.Catches[0])=="catch{if(restore!=null&&!restore.completed){restore.failed=true;if(ClientJournalOwnerCurrent(restore))RetainMountedCrestBindings(restore.player);CleanupNpcWinchesterRestore(restore);CleanupNpcGunslingRestore(restore);CleanupClientRecoveryStage(restore);}throw;}","failure cleanup order");
        var reset=re.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="RefreshRecoverySaveSlot").Body.Statements;
        int i=Enumerable.Range(0,reset.Count).Single(k=>Compact(reset[k])=="clientJournalRestores.Clear();");
        string reset4=String.Join("\n",reset.Skip(i).Take(4));
        Need(String.Concat(reset.Skip(i).Take(4).Select(Compact))=="clientJournalRestores.Clear();clientRecoveryCompletions.Clear();clientRecoveryCompletionActive=false;"+Owner+".Clear();","slot-reset order");
        string body="using System;using System.IO;using System.Collections.Generic;public class Projection{"+core+owner.ToString()+alias+require+
        @"class ClientJournalRestore{public bool completed,failed; public object player;}
          class Record{public Action Check;public void Clear(){Check();}}
          Record clientJournalRestores=new Record(),clientRecoveryCompletions=new Record();bool clientRecoveryCompletionActive;
          string log="""";int scenario;
          static void Check(bool ok){if(!ok)throw new Exception(""guard invariant"");}
          bool ClientJournalOwnerCurrent(ClientJournalRestore r){Check(r.failed && clientJournalRestoreActive);return true;}
          void RetainMountedCrestBindings(object p){Check(clientJournalRestoreActive);log+=""C"";}
          void CleanupNpcWinchesterRestore(ClientJournalRestore r){Check(clientJournalRestoreActive);log+=""W"";if(scenario==4)throw new IOException(""cleanup"");}
          void CleanupNpcGunslingRestore(ClientJournalRestore r){Check(clientJournalRestoreActive);log+=""G"";}
          void CleanupClientRecoveryStage(ClientJournalRestore r){Check(clientJournalRestoreActive);log+=""S"";}
          void Reset(){"+reset4+"}void Tx(int mode){"+tx[0]+tx[1].ToString()+
          @"try{Check(clientJournalRestoreActive);if(mode==1){try{Tx(0);throw new Exception();}catch(InvalidDataException e){Check(e.Message==""Client journal restoration is already in progress."" && clientJournalRestoreActive);}}if(mode==2)return;
              if(mode==5){Reset();Check(!clientJournalRestoreActive&&!clientRecoveryCompletionActive&&log==""JR"");return;}if(mode==3 || mode==4){restore=new ClientJournalRestore();throw new IOException(""body"");}}"+
          tr.Catches[0]+tr.Finally.ToString()+@"}
          public static string Run(){var a=new Projection();var b=new Projection();Check(!a.clientJournalRestoreActive&&!b.clientJournalRestoreActive);
          for(int m=0;m<=5;m++){a.scenario=m;a.log="""";a.clientRecoveryCompletionActive=true;
             a.clientJournalRestores.Check=delegate{Check(a.clientJournalRestoreActive&&a.clientRecoveryCompletionActive);a.log+=""J"";};
             a.clientRecoveryCompletions.Check=delegate{Check(a.clientJournalRestoreActive&&a.clientRecoveryCompletionActive&&a.log==""J"");a.log+=""R"";};
             try{a.Tx(m);Check(m!=3&&m!=4);}catch(IOException e){Check((m==3&&e.Message==""body"")||(m==4&&e.Message==""cleanup""));}
             Check(!a.clientJournalRestoreActive && !b.clientJournalRestoreActive && a.log==(m==3?""CWGS"":m==4?""CW"":m==5?""JR"":""""));Check(m!=5||!a.clientRecoveryCompletionActive);}
          a.clientJournalRestoreGuard.Enter();Check(a.clientJournalRestoreActive&&!b.clientJournalRestoreActive);b.Tx(0);Check(a.clientJournalRestoreActive);a.clientJournalRestoreGuard.Clear();
          return ""C#5 runtime: default, success, rejected reentry, early return, failure cleanup/rethrow, throwing cleanup, slot reset, instance isolation PASS"";}}";
        return CompileRun(body,refs)+"\nRoslyn src="+files.Length+" rawOutside=0 aliasWriteRefOut=0 guardEscapes=0 externalReads=5 (Crest=3 Reconnect=2) negativeControls=4\nPASS W13-11";
    }
}
'@
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt)
$co=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('GuardAudit2783',[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs.ToArray(),$co)
$stream=[IO.MemoryStream]::new()
try {
    $emit=$c.Emit($stream)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $asm=[Reflection.Assembly]::Load($stream.ToArray())
    $asm.GetType('GuardAudit2783').GetMethod('Run').Invoke($null,[object[]]@($root,$refs.ToArray()))
} finally { $stream.Dispose() }
