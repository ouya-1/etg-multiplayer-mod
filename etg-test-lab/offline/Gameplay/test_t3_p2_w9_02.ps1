#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
if (Get-ChildItem -LiteralPath $src -Recurse -Force -Attributes ReparsePoint | Select-Object -First 1) { throw 'Unexpected reparse point in src' }
$refs=@([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)+@(Get-ChildItem (Join-Path $PSHOME ref) -Filter '*.dll' | ForEach-Object FullName)
$opts='/langversion:5','/nowarn:1701,1702,0649,0414,0169'
Add-Type -ReferencedAssemblies $refs -CompilerOptions $opts -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W902Audit {
    const string Core="GunSoulRecoveryRevivalGateCore", Owner="gunSoulRevivalGate", Persistent="gunSoulRecoveryRevival", Starting="startingGunSoulRecoveryRevival";
    static void Check(bool x,string s){if(!x)throw new Exception(s);}
    static string Flat(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static SyntaxNode Parse(string s,string path){return CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5),path).GetRoot();}
    static bool InCore(SyntaxNode n){return n.Ancestors().OfType<ClassDeclarationSyntax>().Any(c=>c.Identifier.ValueText==Core);}
    static bool Field(MemberDeclarationSyntax m,string name){var f=m as FieldDeclarationSyntax;return f!=null&&f.Declaration.Variables.Any(v=>v.Identifier.ValueText==name);}
    static bool Prop(MemberDeclarationSyntax m,string name){var p=m as PropertyDeclarationSyntax;return p!=null&&p.Identifier.ValueText==name;}
    static bool Method(MemberDeclarationSyntax m,params string[] names){var f=m as MethodDeclarationSyntax;return f!=null&&names.Contains(f.Identifier.ValueText);}
    static string CookieScope(ClassDeclarationSyntax plugin){
        var lease=plugin.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="FriendshipCookieRevivalLeaseCore");
        var scope=lease.Members.Where(m=>Field(m,"cookieRevivingPlayer")||Prop(m,"Player")||Method(m,"BorrowForGunSoulReset","RestoreAfterGunSoulReset")).ToArray();
        Check(scope.Length==4,"missing cookie borrow/restore projection");
        return lease.WithMembers(SyntaxFactory.List(scope)).ToFullString()+"\n"+plugin.Members.Single(m=>Field(m,"cookieRevivalLease")).ToFullString()+"\n"
            +plugin.Members.Single(m=>Prop(m,"cookieRevivingPlayer")).ToFullString();
    }
    static void Scan(SyntaxNode r,List<string> readers){
        foreach(var id in r.DescendantNodes().OfType<IdentifierNameSyntax>()){
            var name=id.Identifier.ValueText;
            if(InCore(id)||(name!=Persistent&&name!=Starting&&name!=Owner))continue;
            SyntaxNode n=id;
            var m=n.Parent as MemberAccessExpressionSyntax;if(m!=null&&m.Name==n)n=m;
            while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
            var a=n.Parent as AssignmentExpressionSyntax;var arg=n.Parent as ArgumentSyntax;
            Check(!(a!=null&&a.Left==n||arg!=null&&arg.RefKindKeyword.RawKind!=0||n.Parent is PostfixUnaryExpressionSyntax||
                n.Parent is RefExpressionSyntax||n.Parent.IsKind(SyntaxKind.PreIncrementExpression)||n.Parent.IsKind(SyntaxKind.PreDecrementExpression)||n.Parent.IsKind(SyntaxKind.AddressOfExpression)),"outside write/ref/out: "+n.GetLocation().GetLineSpan());
            Check(name!=Starting,"outside starting read");
            if(name==Persistent){
                var method=id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                var type=id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                if(method!=null&&type!=null) readers.Add(Path.GetFileName(r.SyntaxTree.FilePath)+":"+type.Identifier.ValueText+"."+method.Identifier.ValueText);
                continue;
            }
            var use=n.Parent as MemberAccessExpressionSyntax;Check(use!=null&&use.Expression==n,"owner escape");
            var caller=id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            var op=use.Name.Identifier.ValueText;
            if(op=="Persistent"){Check(id.Ancestors().OfType<PropertyDeclarationSyntax>().Single().Identifier.ValueText==Persistent,"extra getter");continue;}
            string k=(caller==null?"":caller.Identifier.ValueText)+"/"+op;
            Check(caller!=null&&Path.GetFileName(r.SyntaxTree.FilePath)=="EtgMultiplayerGunSoulRecovery.cs"&&caller.Parent is ClassDeclarationSyntax&&((ClassDeclarationSyntax)caller.Parent).Identifier.ValueText=="EtgMultiplayerPlugin","owner caller "+k);
            if(op=="Starting"){Check(k=="GunSoulRecoveryResurrectionPostfix/Starting"&&use.Parent is EqualsValueClauseSyntax,"starting scope escaped");continue;}
            Check(use.Parent is InvocationExpressionSyntax&&new[]{"BeginGunSoulRecoveryRevival/Publish","ContinueGunSoulNativeReset/BeginReset","ContinueGunSoulNativeReset/RestoreStarting","ClearGunSoulRecoveryRevival/TakeForRetirement"}.Contains(k),"owner bypass "+k);
        }
    }
    public static string Run(string src,out string report,out string gate){
        var files=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);gate=null;string projection=null,cookie=null;int owners=0,raw=0,views=0;var readers=new List<string>();
        bool onlineFlow=false;
        foreach(string path in files){
            var r=Parse(File.ReadAllText(path),path);Scan(r,readers);
            foreach(var f in r.DescendantNodes().OfType<FieldDeclarationSyntax>())foreach(var v in f.Declaration.Variables){
                string n=v.Identifier.ValueText;if(n==Owner){owners++;string type=Core+"<GunSoulRecoveryRevival>";Check(Flat(f)=="privatereadonly"+type+Owner+"=new"+type+"();","owner declaration");}
                if(n==Starting||n==Persistent){raw++;Check(InCore(f)&&Flat(f)=="privateTRevival"+Persistent+","+Starting+";","raw declaration");}
            }
            foreach(var c in r.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(x=>x.Identifier.ValueText==Core)){
                var ns=c.Parent as NamespaceDeclarationSyntax;
                Check(gate==null&&Path.GetFileName(path)=="EtgMultiplayerGunSoulRecoveryRevivalGateCore.cs"&&ns!=null&&ns.Name.ToString()=="EtgMultiplayer"&&ns.Parent is CompilationUnitSyntax&&ns.Members.Single()==c&&c.Modifiers.ToString()=="internal sealed"&&Flat(c.TypeParameterList)=="<TRevival>"&&Flat(c.ConstraintClauses.Single())=="whereTRevival:class","standalone generic core");
                var getters=c.Members.OfType<PropertyDeclarationSyntax>().Select(Flat).OrderBy(x=>x);
                Check(c.Members.OfType<FieldDeclarationSyntax>().Count()==1&&getters.SequenceEqual(new[]{"internalTRevivalPersistent{get{return"+Persistent+";}}","internalTRevivalStarting{get{return"+Starting+";}}"}),"extra mutable state/view");gate=r.ToFullString();
            }
            foreach(var p in r.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(x=>x.Identifier.ValueText==Persistent||x.Identifier.ValueText==Starting)){
                views++;Check(Flat(p)=="privateGunSoulRecoveryRevival"+Persistent+"{get{return"+Owner+".Persistent;}}","facade shape");
            }
            if(Path.GetFileName(path)=="EtgMultiplayerFriendshipCookie.cs")cookie=CookieScope(r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin"));
            if(Path.GetFileName(path)=="EtgMultiplayerGunSoulRecovery.cs"){
                var cls=r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin");
                var record=cls.Members.OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="GunSoulRecoveryRevival");Check(record.Modifiers.ToString()=="private sealed","revival graph widened");
                var members=cls.Members.Where(x=>x==record||Method(x,"GunSoulRecoveryRevivalCurrent","BeginGunSoulRecoveryRevival","ContinueGunSoulNativeReset","ClearGunSoulRecoveryRevival","GunSoulRecoveryResurrectionPostfix")||Field(x,Owner)||Prop(x,Persistent)).ToArray();
                Check(members.Length==8,"missing production projection");projection=String.Join("\n",members.Select(x=>x.ToFullString()));
                var prepare=Flat(cls.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="PrepareGunSoulRecoveryRevival"));
                Check(prepare.Contains("||revival.sequence!=requestedSequence)){ClearGunSoulRecoveryRevival();revival=null;}")&&prepare.Contains("if(requestedSequence<=saved.personalSequence)returntrue;"),"sequence admission");
                Check(prepare.Contains("revival=BeginGunSoulRecoveryRevival(player,manager.Dungeon.data,journalDeaths,journalFloor,sessionEpoch,requestedSequence,saved,requestedPosition);ProtectForRecovery();")&&prepare.Contains("RestoreCoopStatusLayer(player);ContinueGunSoulNativeReset(player,revival,selectedReset:false);RequireRecovery("),"journal capture/order");
            }
            if(Path.GetFileName(path)=="EtgMultiplayerGunSoulWorld.cs"){
                var plugin=r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin");
                var port=plugin.Members.OfType<StructDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="GunSoulWorldRecoveryPort");
                var binding=plugin.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="TickGunSoulOnlineRecovery");
                var revive=port.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="RevivePlayer");
                Check(Flat(binding.Body)=="{GunSoulWorldRecoveryFlow.TickOnline(newGunSoulWorldRecoveryPort(this));}","online flow forwarding");
                Check(Flat(revive.Body).Contains("if(owner.gunSoulRecoveryRevival!=null&&owner.gunSoulRecoveryRevival.failed){owner.gunSoulWorldState.gunSoulOnlineRevivalFailed=true;returnfalse;}"),"online failed revival view");
            }
            if(Path.GetFileName(path)=="EtgMultiplayerGunSoulWorldRecovery.cs"){
                var ns=((CompilationUnitSyntax)r).Members.OfType<NamespaceDeclarationSyntax>().Single(x=>x.Name.ToString()=="EtgMultiplayer");
                var flow=ns.Members.OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="GunSoulWorldRecoveryFlow");
                var tick=flow.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="TickOnline");
                Check(flow.Modifiers.ToString()=="internal static"&&
                    tick.Body.Statements.Any(s=>Flat(s)=="if(ownResult!=null&&!port.RevivePlayer(player,ownResult))return;"),"online flow must stop on failed revival");
                onlineFlow=true;
            }
            if(Path.GetFileName(path)=="EtgMultiplayerGunSoulResetOwnershipCore.cs"){
                var prep=Flat(r.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="PrepareGunSoulPlayer"));
                Check(prep.Contains("if(host.IsClient){host.ClearRecoveryRevival();host.BeginSelectedRevival(player,plan.frame.deaths,plan.frame.sequence);}host.ContinueSelectedReset(player);player.CurrentInputState="),"reset role/order");
            }
            if(Path.GetFileName(path)=="EtgMultiplayerGunSoulReset.cs"){
                var port=r.DescendantNodes().OfType<StructDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="GunSoulResetHost");
                Func<string,string> body=name=>Flat(port.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText==name).Body);
                Check(body("ClearRecoveryRevival")=="{owner.ClearGunSoulRecoveryRevival();}" &&
                    body("BeginSelectedRevival")=="{owner.BeginGunSoulRecoveryRevival(player,GameManager.Instance.Dungeon.data,deaths,owner.myFloor,owner.sessionEpoch,sequence);}" &&
                    body("ContinueSelectedReset")=="{owner.ContinueGunSoulNativeReset(player,null,selectedReset:true);}","reset role/order port forwarding");
            }
        }
        Check(owners==1&&raw==2&&views==1&&gate!=null&&projection!=null&&cookie!=null,"ownership count");
        Check(readers.Contains("EtgMultiplayerGunSoulWorld.cs:EtgMultiplayerPlugin.GunSoulResetFallSpawn")&&
            readers.Contains("EtgMultiplayerGunSoulWorld.cs:GunSoulWorldRecoveryPort.RevivePlayer")&&onlineFlow,"outside views");
        string[] bad={"p.gunSoulRecoveryRevival=x;","M(out startingGunSoulRecoveryRevival);","M(ref p.gunSoulRecoveryRevival);","var x=p.gunSoulRevivalGate;","var x=p.gunSoulRevivalGate.Starting;","p.gunSoulRevivalGate.RestoreStarting(x);"};
        foreach(string b in bad){bool caught=false;try{Scan(Parse("class Bad{void X(){"+b+"}}","negative"),new List<string>());}catch(Exception){caught=true;}Check(caught,b);}
        report="Roslyn src="+files.Length+" outside-direct-writes/ref/out=0 owners=1 fields=2 facade=1 gateGetters=2 negative="+bad.Length;return projection+"\n"+cookie;
    }
}
'@
$report='';$gate=''
$members=[W902Audit]::Run($src,[ref]$report,[ref]$gate)
$code=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
public class PlayerController { public Action go; public Action<IEnumerator> stop; public void ContinueDarkSoulResetCoop(){go();} public void StopCoroutine(IEnumerator i){stop(i);} }
class DungeonData{} class Dungeon{public DungeonData data;} class GameManager{public static GameManager Instance;public Dungeon Dungeon;public PlayerController PrimaryPlayer;}
struct Vector3{public int x;}
class AccessTools{public static MethodInfo Method(Type t,string n){return t.GetMethod(n);}}
public class EtgMultiplayerPlugin {
    private class GunSoulRecovery{}
    private class GunSoulRecoveryNativeIterator:IEnumerator,IDisposable {
        internal Action end;internal readonly IEnumerator wrapped;internal GunSoulRecoveryNativeIterator(EtgMultiplayerPlugin p,GunSoulRecoveryRevival r,IEnumerator n){wrapped=n;}
        public object Current{get{return null;}} public bool MoveNext(){return false;}public void Reset(){}public void Dispose(){if(end!=null)end();}
    }
    private bool IsClient,sessionStarted;private uint sessionEpoch;private int myFloor;private static EtgMultiplayerPlugin Instance;
'@ + [Environment]::NewLine + $members + [Environment]::NewLine + @'
    static int checks;static void C(bool b){if(!b)throw new Exception("gate check "+(checks+1));checks++;}
    static IEnumerator Observed(EtgMultiplayerPlugin p,PlayerController who,IEnumerator e=null){Instance=p;GunSoulRecoveryResurrectionPostfix(who,ref e);return e;}
    public static int Exercise(){
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();var g=p.gunSoulRevivalGate;var a=new PlayerController();var b=new PlayerController();var prior=new PlayerController();
        var d=new DungeonData();var saved=new GunSoulRecovery();C(p.gunSoulRecoveryRevival==null&&q.gunSoulRecoveryRevival==null&&Observed(p,a)==null&&Observed(q,a)==null);
        IEnumerator original=new object[0].GetEnumerator();C(Observed(null,a,original)==original&&Observed(p,a,original)==original);
        var r=p.BeginGunSoulRecoveryRevival(a,d,7,2,3,4,saved,new Vector3{x=19});C(r==p.gunSoulRecoveryRevival&&r.player==a&&r.data==d&&r.floor==2&&r.epoch==3&&r.saved==saved&&r.sequence==4&&r.deaths==7&&r.position.x==19&&q.gunSoulRecoveryRevival==null);
        GameManager.Instance=new GameManager{Dungeon=new Dungeon{data=d},PrimaryPlayer=a};p.sessionStarted=true;p.myFloor=2;p.sessionEpoch=3;C(p.GunSoulRecoveryRevivalCurrent(r));
        p.sessionEpoch++;C(!p.GunSoulRecoveryRevivalCurrent(r));p.sessionEpoch--;p.myFloor++;C(!p.GunSoulRecoveryRevivalCurrent(r));p.myFloor--;GameManager.Instance.PrimaryPlayer=b;C(!p.GunSoulRecoveryRevivalCurrent(r));GameManager.Instance.PrimaryPlayer=a;
        GameManager.Instance.Dungeon.data=new DungeonData();C(!p.GunSoulRecoveryRevivalCurrent(r));GameManager.Instance.Dungeon.data=d;
        p.BeginGunSoulRecoveryRevival(b,d,8,2,3,5);var s=g.Persistent;C(s!=r&&s.saved==null&&s.player==b&&s.data==d&&s.floor==2&&s.epoch==3&&s.sequence==5&&s.deaths==8&&s.position.x==0&&!p.GunSoulRecoveryRevivalCurrent(r));
        p.cookieRevivalLease.BorrowForGunSoulReset(prior);a.go=delegate{
            C(p.cookieRevivingPlayer==a&&Observed(p,b)==null&&Observed(p,a)==r.resurrection&&r.resurrection!=null&&Observed(q,a)==null);
            C(Observed(p,b,original)==original&&Observed(p,a,original)==r.resurrection&&r.resurrection.wrapped==original);
            p.IsClient=true;b.go=delegate{C(p.cookieRevivingPlayer==b&&Observed(p,b)==s.resurrection&&s.resurrection!=null&&Observed(p,a)==null);throw new Exception("nested");};
            bool threw=false;try{p.ContinueGunSoulNativeReset(b,null,true);}catch(TargetInvocationException){threw=true;}C(threw&&p.cookieRevivingPlayer==a&&Observed(p,a)==r.resurrection);
            p.IsClient=false;b.go=delegate{C(p.cookieRevivingPlayer==b&&Observed(p,b)==null&&Observed(p,a)==null&&g.Persistent==s);};p.ContinueGunSoulNativeReset(b,null,true);
            C(p.cookieRevivingPlayer==a&&Observed(p,a)==r.resurrection);};
        p.ContinueGunSoulNativeReset(a,r,false);C(p.cookieRevivingPlayer==prior&&Observed(p,a)==null&&Observed(p,b)==null&&g.Persistent==s);
        s.landing=new GunSoulRecoveryNativeIterator(p,s,null);string order="";b.stop=delegate(IEnumerator i){order+=i==s.resurrection?"Sr":"Sl";if(i==s.resurrection){C(g.Persistent==null);p.BeginGunSoulRecoveryRevival(a,d,9,2,3,6);}};
        s.resurrection.end=delegate{order+="Dr";};s.landing.end=delegate{order+="Dl";};p.ClearGunSoulRecoveryRevival();C(order=="SrDrSlDl"&&g.Persistent.sequence==6&&q.gunSoulRecoveryRevival==null);p.ClearGunSoulRecoveryRevival();p.ClearGunSoulRecoveryRevival();C(g.Persistent==null);return checks;
    }
}
'@
Add-Type -CompilerOptions $opts -TypeDefinition ($code+[Environment]::NewLine+$gate)
$n=[EtgMultiplayerPlugin]::Exercise()
Write-Output "$report; projected C#5 runtime checks=$n; PASS W9-02"

