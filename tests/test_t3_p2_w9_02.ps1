#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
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
            if(name==Persistent){readers.Add(Path.GetFileName(r.SyntaxTree.FilePath));continue;}
            var use=n.Parent as MemberAccessExpressionSyntax;Check(use!=null&&use.Expression==n,"owner escape");
            var caller=id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            var op=use.Name.Identifier.ValueText;
            if(op=="Persistent"){Check(id.Ancestors().OfType<PropertyDeclarationSyntax>().Single().Identifier.ValueText==Persistent,"extra getter");continue;}
            string k=(caller==null?"":caller.Identifier.ValueText)+"/"+op;
            Check(use.Parent is InvocationExpressionSyntax&&new[]{"PrepareGunSoulRecoveryRevival/BeginJournalRevival","PrepareGunSoulRecoveryRevival/ContinueJournalReset","PrepareGunSoulPlayer/BeginSelectedClientRevival","PrepareGunSoulPlayer/ContinueSelectedReset","ClearGunSoulRecoveryRevival/ClearRevival","GunSoulRecoveryResurrectionPostfix/ObserveResurrection"}.Contains(k),"owner bypass "+k);
        }
    }
    public static string Run(string src,out string report){
        var files=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);string gate=null,projection=null;int owners=0,raw=0,views=0;var readers=new List<string>();
        foreach(string path in files){
            var r=Parse(File.ReadAllText(path),path);Scan(r,readers);
            foreach(var f in r.DescendantNodes().OfType<FieldDeclarationSyntax>())foreach(var v in f.Declaration.Variables){
                string n=v.Identifier.ValueText;if(n==Owner){owners++;Check(Flat(f)=="privatereadonly"+Core+Owner+"=new"+Core+"();","owner declaration");}
                if(n==Starting||n==Persistent){raw++;Check(InCore(f)&&Flat(f)=="privateGunSoulRecoveryRevival"+Persistent+","+Starting+";","raw declaration");}
            }
            foreach(var c in r.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(x=>x.Identifier.ValueText==Core)){
                Check(gate==null&&c.Modifiers.Any(SyntaxKind.PrivateKeyword)&&c.Modifiers.Any(SyntaxKind.SealedKeyword),"core type");
                Check(c.Members.OfType<FieldDeclarationSyntax>().Count()==1&&c.Members.OfType<PropertyDeclarationSyntax>().Count()==1,"extra mutable state/view");gate=c.ToFullString();
            }
            foreach(var p in r.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(x=>x.Identifier.ValueText==Persistent||x.Identifier.ValueText==Starting)){
                views++;Check(Flat(p)=="privateGunSoulRecoveryRevival"+Persistent+"{get{return"+Owner+".Persistent;}}","facade shape");
            }
            if(Path.GetFileName(path)=="EtgMultiplayerGunSoulRecovery.cs"){
                var cls=r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin");
                projection=String.Join("\n",cls.Members.Where(x=>x is ClassDeclarationSyntax&&((ClassDeclarationSyntax)x).Identifier.ValueText=="GunSoulRecoveryRevival"||x is MethodDeclarationSyntax&&((MethodDeclarationSyntax)x).Identifier.ValueText=="GunSoulRecoveryRevivalCurrent"||x is FieldDeclarationSyntax&&((FieldDeclarationSyntax)x).Declaration.Variables.Any(v=>v.Identifier.ValueText==Owner)||x is PropertyDeclarationSyntax&&((PropertyDeclarationSyntax)x).Identifier.ValueText==Persistent).Select(x=>x.ToFullString()));
                var prepare=Flat(cls.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="PrepareGunSoulRecoveryRevival"));
                Check(prepare.Contains("||revival.sequence!=requestedSequence)){ClearGunSoulRecoveryRevival();revival=null;}")&&prepare.Contains("if(requestedSequence<=saved.personalSequence)returntrue;"),"sequence admission");
            }
            if(Path.GetFileName(path)=="EtgMultiplayerGunSoulResetOwnershipCore.cs"){
                var prep=Flat(r.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="PrepareGunSoulPlayer"));
                Check(prep.Contains("if(plugin.IsClient){plugin.ClearGunSoulRecoveryRevival();plugin.gunSoulRevivalGate.BeginSelectedClientRevival(player,GameManager.Instance.Dungeon.data,plan.frame.deaths,plugin.myFloor,plugin.sessionEpoch,plan.frame.sequence);}plugin.gunSoulRevivalGate.ContinueSelectedReset(plugin,player);player.CurrentInputState="),"reset role/order");
            }
        }
        Check(owners==1&&raw==2&&views==1&&gate!=null&&projection!=null,"ownership count");
        Check(readers.Contains("EtgMultiplayerGunSoulWorld.cs")&&readers.Contains("EtgMultiplayerGunSoulWorldRecovery.cs"),"outside views");
        string[] bad={"p.gunSoulRecoveryRevival=x;","M(out startingGunSoulRecoveryRevival);","M(ref p.gunSoulRecoveryRevival);","var x=p.gunSoulRevivalGate;"};
        foreach(string b in bad){bool caught=false;try{Scan(Parse("class Bad{void X(){"+b+"}}","negative"),new List<string>());}catch(Exception){caught=true;}Check(caught,b);}
        report="Roslyn src="+files.Length+" outside-direct-writes/ref/out=0 owners=1 fields=2 getter=1 negative="+bad.Length;return projection+"\n"+gate;
    }
}
'@
$report=''
$members=[W902Audit]::Run($src,[ref]$report)
$code=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
class PlayerController { public Action go; public Action<IEnumerator> stop; public void ContinueDarkSoulResetCoop(){go();} public void StopCoroutine(IEnumerator i){stop(i);} }
class DungeonData{} class Dungeon{public DungeonData data;} class GameManager{public static GameManager Instance;public Dungeon Dungeon;public PlayerController PrimaryPlayer;}
struct Vector3{public int x;}
class AccessTools{public static MethodInfo Method(Type t,string n){return t.GetMethod(n);}}
public class EtgMultiplayerPlugin {
    private class GunSoulRecovery{}
    private class GunSoulRecoveryNativeIterator:IEnumerator,IDisposable {
        internal Action end;internal GunSoulRecoveryNativeIterator(EtgMultiplayerPlugin p,GunSoulRecoveryRevival r,IEnumerator n){}
        public object Current{get{return null;}} public bool MoveNext(){return false;}public void Reset(){}public void Dispose(){if(end!=null)end();}
    }
    private bool IsClient,sessionStarted;private uint sessionEpoch;private int myFloor;private PlayerController cookieRevivingPlayer;
'@ + [Environment]::NewLine + $members + [Environment]::NewLine + @'
    static int checks;static void C(bool b){if(!b)throw new Exception("gate check "+(checks+1));checks++;}
    static IEnumerator Observed(EtgMultiplayerPlugin p,PlayerController who){IEnumerator e=null;p.gunSoulRevivalGate.ObserveResurrection(p,who,ref e);return e;}
    public static int Exercise(){
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();var g=p.gunSoulRevivalGate;var a=new PlayerController();var b=new PlayerController();var prior=new PlayerController();
        var d=new DungeonData();var saved=new GunSoulRecovery();C(p.gunSoulRecoveryRevival==null&&q.gunSoulRecoveryRevival==null&&Observed(p,a)==null&&Observed(q,a)==null);
        var r=g.BeginJournalRevival(a,d,saved,7,2,3,4,new Vector3{x=19});C(r==p.gunSoulRecoveryRevival&&r.saved==saved&&r.sequence==4&&r.deaths==7&&r.position.x==19&&q.gunSoulRecoveryRevival==null);
        GameManager.Instance=new GameManager{Dungeon=new Dungeon{data=d},PrimaryPlayer=a};p.sessionStarted=true;p.myFloor=2;p.sessionEpoch=3;C(p.GunSoulRecoveryRevivalCurrent(r));
        p.sessionEpoch++;C(!p.GunSoulRecoveryRevivalCurrent(r));p.sessionEpoch--;p.myFloor++;C(!p.GunSoulRecoveryRevivalCurrent(r));p.myFloor--;GameManager.Instance.PrimaryPlayer=b;C(!p.GunSoulRecoveryRevivalCurrent(r));GameManager.Instance.PrimaryPlayer=a;
        GameManager.Instance.Dungeon.data=new DungeonData();C(!p.GunSoulRecoveryRevivalCurrent(r));GameManager.Instance.Dungeon.data=d;
        g.BeginSelectedClientRevival(b,d,8,2,3,5);var s=g.Persistent;C(s!=r&&s.saved==null&&s.player==b&&s.data==d&&s.floor==2&&s.epoch==3&&s.sequence==5&&s.deaths==8&&!p.GunSoulRecoveryRevivalCurrent(r));
        p.cookieRevivingPlayer=prior;a.go=delegate{
            C(p.cookieRevivingPlayer==a&&Observed(p,b)==null&&Observed(p,a)==r.resurrection&&r.resurrection!=null&&Observed(q,a)==null);
            p.IsClient=true;b.go=delegate{C(p.cookieRevivingPlayer==b&&Observed(p,b)==s.resurrection&&s.resurrection!=null&&Observed(p,a)==null);throw new Exception("nested");};
            bool threw=false;try{g.ContinueSelectedReset(p,b);}catch(TargetInvocationException){threw=true;}C(threw&&p.cookieRevivingPlayer==a&&Observed(p,a)==r.resurrection);
            p.IsClient=false;b.go=delegate{C(p.cookieRevivingPlayer==b&&Observed(p,b)==null&&Observed(p,a)==null&&g.Persistent==s);};g.ContinueSelectedReset(p,b);
            C(p.cookieRevivingPlayer==a&&Observed(p,a)==r.resurrection);};
        g.ContinueJournalReset(p,a,r);C(p.cookieRevivingPlayer==prior&&Observed(p,a)==null&&Observed(p,b)==null&&g.Persistent==s);
        s.landing=new GunSoulRecoveryNativeIterator(p,s,null);string order="";b.stop=delegate(IEnumerator i){order+=i==s.resurrection?"Sr":"Sl";if(i==s.resurrection){C(g.Persistent==null);g.BeginSelectedClientRevival(a,d,9,2,3,6);}};
        s.resurrection.end=delegate{order+="Dr";};s.landing.end=delegate{order+="Dl";};g.ClearRevival();C(order=="SrDrSlDl"&&g.Persistent.sequence==6&&q.gunSoulRecoveryRevival==null);g.ClearRevival();g.ClearRevival();C(g.Persistent==null);return checks;
    }
}
'@
Add-Type -CompilerOptions $opts -TypeDefinition $code
$n=[EtgMultiplayerPlugin]::Exercise()
Write-Output "$report; projected C#5 runtime checks=$n; PASS W9-02"

