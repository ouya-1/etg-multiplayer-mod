#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$src = Join-Path $root src
if (Get-ChildItem -LiteralPath $src -Recurse -Force -Attributes ReparsePoint | Select-Object -First 1) { throw 'Unexpected source reparse point' }
$files = 'EtgMultiplayerIdentity','EtgMultiplayerModSessionFloorBridge','EtgMultiplayerSession'
$base = '20a8b3f36c84208daa7417491ccf1aa2cc692fee'
$before = @(foreach ($f in $files) {
    $s = git -C $root show ("{0}:src/Session/{1}.cs" -f $base,$f)
    if ($LASTEXITCODE -ne 0) { throw "Missing pinned $f at $base" }
    $s -join [Environment]::NewLine
})
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location) +
    @(Get-ChildItem -LiteralPath (Join-Path $PSHOME ref) -Filter *.dll -File | ForEach-Object FullName)
$opts = '/langversion:5','/nowarn:1701,1702,0649,0414,0169'
Add-Type -ReferencedAssemblies $refs -CompilerOptions $opts -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W802Audit
{
    const string Plugin = "EtgMultiplayerPlugin", Core = "WireSessionAdmissionIdentityCore", Owner = "wireAdmission";
    static readonly string[] Raw = { "wireSessionId", "contentManifestRejections", "protocolMismatchRejects" };
    static readonly string[] Views = { "WireSessionId", "ContentManifestRejections", "ProtocolMismatchRejects" };
    static readonly string[] Ops = { "BeginHost", "TryAcceptClient", "Leave", "RejectContentManifest", "RejectProtocolMismatch" };
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool yes, string why) { if (!yes) throw new Exception(why); }
    static SyntaxNode Parse(string text, string path) { return CSharpSyntaxTree.ParseText(text,C5,path).GetRoot(); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool IsPlugin(FieldDeclarationSyntax f) {
        var p = f.Parent as ClassDeclarationSyntax;
        return p != null && p.Identifier.ValueText == Plugin && !f.Modifiers.Any(SyntaxKind.ConstKeyword) && !f.Modifiers.Any(SyntaxKind.StaticKeyword);
    }
    static int Direct(SyntaxNode r) {
        return r.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(IsPlugin).Sum(f=>f.Declaration.Variables.Count);
    }
    static SyntaxNode Target(IdentifierNameSyntax id) {
        SyntaxNode n=id;
        var m=n.Parent as MemberAccessExpressionSyntax;
        if(m!=null && m.Name==n)n=m;
        while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
        return n;
    }
    static bool Writes(SyntaxNode n) {
        var a=n.Parent as AssignmentExpressionSyntax;
        var arg=n.Parent as ArgumentSyntax;
        var pre=n.Parent as PrefixUnaryExpressionSyntax;
        return (a!=null && a.Left==n) || (arg!=null && arg.RefKindKeyword.RawKind!=0) ||
            n.Parent is PostfixUnaryExpressionSyntax || n.Parent is RefExpressionSyntax ||
            (pre!=null && (pre.IsKind(SyntaxKind.PreIncrementExpression) || pre.IsKind(SyntaxKind.PreDecrementExpression) || pre.IsKind(SyntaxKind.AddressOfExpression)));
    }
    static bool InCore(SyntaxNode n) {return n.Ancestors().OfType<ClassDeclarationSyntax>().Any(c=>c.Identifier.ValueText==Core);}
    static int Scan(SyntaxNode root, bool historical, IDictionary<string,int> calls, ISet<string> readers) {
        int writes=0;
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>()) {
            string name=id.Identifier.ValueText;
            if(InCore(id))continue;
            var n=Target(id);
            if(Raw.Contains(name)) {
                if(Writes(n)) {writes++; Need(historical,"outside write/ref/out "+id.GetLocation().GetLineSpan());}
                else if(name==Raw[0] && id.Ancestors().OfType<ClassDeclarationSyntax>().Any(c=>c.Identifier.ValueText==Plugin))
                    readers.Add(Path.GetFileName(root.SyntaxTree.FilePath));
            }
            if(name!=Owner)continue;
            var m=n.Parent as MemberAccessExpressionSyntax;
            Need(m!=null && m.Expression==n,"owner escape/rebind: "+n);
            string member=m.Name.Identifier.ValueText;
            if(Views.Contains(member)){
                Need(!Writes(m) && m.Ancestors().OfType<PropertyDeclarationSyntax>().Any(p=>Array.IndexOf(Raw,p.Identifier.ValueText)==Array.IndexOf(Views,member)), "non-projection owner read/write: "+m);
            }else{
                Need(Ops.Contains(member) && m.Parent is InvocationExpressionSyntax && ((InvocationExpressionSyntax)m.Parent).Expression==m, "mutator escape: "+m);
                var caller=m.Ancestors().OfType<MethodDeclarationSyntax>().First();
                string key=caller.Identifier.ValueText+"/"+member;
                calls[key]=calls.ContainsKey(key)?calls[key]+1:1;
            }
        }
        return writes;
    }
    static ClassDeclarationSyntax P(SyntaxNode root) {return root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==Plugin);}
    static MethodDeclarationSyntax M(ClassDeclarationSyntax p,string n){return p.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText==n);}
    public static string Run(string src,string[] names,string[] before,out string summary) {
        var paths=Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);
        var docs=new Dictionary<string,SyntaxNode>();
        var calls=new Dictionary<string,int>();var readers=new HashSet<string>();int owners=0,creates=0,cores=0;
        ClassDeclarationSyntax core=null;
        foreach(string path in paths) {
            var r=Parse(File.ReadAllText(path),path);
            if(names.Contains(Path.GetFileNameWithoutExtension(path)))docs.Add(Path.GetFileNameWithoutExtension(path),r);
            var cs=r.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c=>c.Identifier.ValueText==Core);
            foreach(var c in cs){cores++;core=c;Need(c.Modifiers.Any(SyntaxKind.PrivateKeyword)&&c.Modifiers.Any(SyntaxKind.SealedKeyword)&&c.Parent==P(r),"core visibility");}
            foreach(var f in r.DescendantNodes().OfType<FieldDeclarationSyntax>())foreach(var v in f.Declaration.Variables) {
                string n=v.Identifier.ValueText;
                if(Raw.Contains(n))Need(InCore(f),"duplicate raw field: "+n);
                if(n==Owner){owners++;Need(IsPlugin(f)&&Flat(f)=="privatereadonly"+Core+Owner+"=new"+Core+"();","not one readonly instance owner");}
            }
            creates+=r.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Count(x=>Flat(x.Type)==Core);
            Need(Scan(r,false,calls,readers)==0,"production writes");
        }
        Need(owners==1&&cores==1&&creates==1,"owner/class/allocation count");
        Need(core.Members.OfType<FieldDeclarationSyntax>().Select(Flat).SequenceEqual(new[]{
            "privateGuidwireSessionId;","privatelongcontentManifestRejections;","privatelongprotocolMismatchRejects;"}),"private types/defaults");
        var identity=P(docs[names[0]]);var bridge=P(docs[names[1]]);
        string[] ty={"Guid","long","long"};
        for(int i=0;i<Raw.Length;i++) {
            var prop=identity.Members.OfType<PropertyDeclarationSyntax>().Single(v=>v.Identifier.ValueText==Raw[i]);
            var inner=core.Members.OfType<PropertyDeclarationSyntax>().Single(v=>v.Identifier.ValueText==Views[i]);
            Need(Flat(prop)=="private"+ty[i]+Raw[i]+"{get{return"+Owner+"."+Views[i]+";}}","plugin getter "+Raw[i]);
            Need(Flat(inner)=="internal"+ty[i]+Views[i]+"{get{return"+Raw[i]+";}}","core getter "+Views[i]);
        }
        var expected=new[]{"BeginWireSession/BeginHost","AcceptWireSession/TryAcceptClient","ResetLocalSessionState/Leave",
            "HandleParticipantHello/RejectProtocolMismatch","HandleSessionHello/RejectProtocolMismatch",
            "HandleParticipantHello/RejectContentManifest","HandleHostPlayerPacket/RejectContentManifest"};
        Need(calls.Count==expected.Length && expected.All(k=>calls.ContainsKey(k)&&calls[k]==1),"unexpected write call sites: "+string.Join(",",calls.Keys));
        Need(readers.Contains("EtgMultiplayerReconnect.cs")&&readers.Contains("EtgMultiplayerWorld.cs")&&readers.Contains("EtgMultiplayerPlayerShots.cs"),"getter reader coverage");
        int oldWrites=0;var counts=new List<string>();
        for(int i=0;i<names.Length;i++){
            var old=Parse(before[i],"baseline/"+names[i]);oldWrites+=Scan(old,true,new Dictionary<string,int>(),new HashSet<string>());
            counts.Add(names[i]+":"+Direct(old)+"->"+Direct(docs[names[i]]));
            var baseline=P(old);var current=P(docs[names[i]]);
            foreach(var method in new[]{"HandleParticipantHello","HandleSessionHello","HandleHostPlayerPacket","ResetLocalSessionState"}){
                if(!baseline.Members.OfType<MethodDeclarationSyntax>().Any(x=>x.Identifier.ValueText==method))continue;
                string oldShape=Flat(M(baseline,method)).Replace("protocolMismatchRejects++;","wireAdmission.RejectProtocolMismatch();")
                    .Replace("contentManifestRejections++;","wireAdmission.RejectContentManifest();").Replace("wireSessionId=Guid.Empty;","wireAdmission.Leave();");
                Need(Flat(M(current,method))==oldShape,"reject/reset ordering, try/finally or packet behavior changed: "+method);
            }
        }
        Need(oldWrites==8,"pinned pre-refactor writes != 8");
        string[] bad={"wireSessionId=Guid.Empty;","this.contentManifestRejections++;","--protocolMismatchRejects;","M(ref p.wireSessionId);","M(out protocolMismatchRejects);","var a=p.wireAdmission;","p.wireAdmission.Leave=F;"};
        foreach(string code in bad){bool caught=false;try {Scan(Parse("class Rogue{void X(){"+code+"}}","negative"),false,new Dictionary<string,int>(),new HashSet<string>());}catch(Exception){caught=true;}Need(caught,"negative passed: "+code);}
        var leave=M(bridge,"ResetLocalSessionState").Body.Statements;
        int idx=Enumerable.Range(0,leave.Count).Single(i=>Flat(leave[i])=="wireAdmission.Leave();");
        Need(Flat(leave[idx+1])=="ResetGoopWireSession();","clear ID before leave reset");
        var memberNames=new[]{"BeginWireSession","EnsureWireSession","AcceptWireSession"};
        var selected=identity.Members.Where(m=>m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v=>v.Identifier.ValueText==Owner)
            || m is PropertyDeclarationSyntax && Raw.Contains(((PropertyDeclarationSyntax)m).Identifier.ValueText)
            || m is MethodDeclarationSyntax && memberNames.Contains(((MethodDeclarationSyntax)m).Identifier.ValueText));
        summary="src="+paths.Length+"; tracked fields 3->1; outside raw writes/ref/out 8->0; owner escapes=0; plugin reader files="+readers.Count+
            "; pinned negative controls="+bad.Length+"; direct fields "+string.Join(", ",counts);
        return string.Join("\n",selected.Select(x=>x.ToString()))+"\nvoid LeaveSlice(){"+leave[idx]+leave[idx+1]+"}";
    }
}
'@
$summary = ''
$members = [W802Audit]::Run($src,$files,$before,[ref]$summary)
$actualCore = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerWireSessionAdmissionIdentityCore.cs'))
$harness = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    Guid participantId = Guid.NewGuid(), localIncarnationId;
    int boundPort=802; long wireSessionHolders; uint connectionNonce;
    internal static Guid derived; static string material;
    internal static Guid DeriveGuid(string m){material=m;return derived;}
    private static class WireSessionKey {internal static string ShortId(Guid v){return v.ToString("N");}}
    private class Bindings {
        internal EtgMultiplayerPlugin p;
        internal void Clear(){p.Observe("origin");}
    }
    readonly Bindings originBindings = new Bindings();
    public EtgMultiplayerPlugin(){originBindings.p=this;}
    readonly System.Collections.Generic.List<string> log=new System.Collections.Generic.List<string>();
    string failAt;
    void Observe(string phase) {log.Add(phase+":"+wireSessionId.ToString("N"));if(failAt==phase)throw new InvalidOperationException(phase);}
    void ClearGoopState(){Observe("clear");} void ResetGoopWireSession(){Observe("reset");} void LogBoth(string text){Observe("log");}
    static int checks;
    static void Check(bool x,string label) {if(!x)throw new Exception(label);checks++;}
    void Trace(params object[] items) {
        int n=items.Length/2;Check(log.Count==n,"trace count: "+string.Join(",",log.ToArray()));
        for(int i=0;i<n;i++)Check(log[i]==(string)items[i*2]+":"+((Guid)items[i*2+1]).ToString("N"),"trace phase "+i);
        log.Clear();
    }
    void Prime(Guid incarnation,uint nonce){localIncarnationId=incarnation;connectionNonce=nonce;}
    public static int Exercise(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Guid z=Guid.Empty, one=new Guid("11111111-1111-1111-1111-111111111111"), two=new Guid("22222222-2222-2222-2222-222222222222");
        Check(a.wireSessionId==z && a.contentManifestRejections==0 && a.protocolMismatchRejects==0 &&
            b.wireSessionId==z && b.contentManifestRejections==0 && b.protocolMismatchRejects==0 && a.wireAdmission!=b.wireAdmission,"isolated defaults");
        a.wireAdmission.RejectContentManifest();a.wireAdmission.RejectContentManifest();
        Check(a.contentManifestRejections==2 && a.protocolMismatchRejects==0,"content independent");
        a.wireAdmission.RejectProtocolMismatch();
        Check(a.contentManifestRejections==2&&a.protocolMismatchRejects==1&&b.protocolMismatchRejects==0&&b.contentManifestRejections==0,"protocol independent");
        derived=one;a.Prime(two,7);a.EnsureWireSession();a.Trace("reset",z,"origin",one,"log",one);
        Check(a.wireSessionId==one&&a.localIncarnationId==z&&a.connectionNonce==0&&a.wireSessionHolders==1&&
            material.StartsWith("etgm-wire-session|"+a.participantId.ToString("N")+"|802|1|"),"host derivation/binding reset");
        a.EnsureWireSession();a.Trace();Check(a.wireSessionHolders==1,"host ensure idempotent");
        derived=z;a.BeginWireSession();var fallback=a.wireSessionId;Check(fallback!=z,"host empty derivation fallback");
        a.Trace("reset",one,"origin",fallback,"log",fallback);
        Check(!b.AcceptWireSession(z),"first empty refused");b.Trace();
        b.Prime(two,8);Check(b.AcceptWireSession(one),"first client ID");b.Trace("reset",z,"origin",one);
        Check(b.connectionNonce==0&&b.localIncarnationId==z,"first binding cleared");
        b.Prime(two,9);Check(!b.AcceptWireSession(one)&&!b.AcceptWireSession(z)&&b.connectionNonce==9&&b.localIncarnationId==two,"same/empty no mutation");b.Trace();
        foreach(string fail in new[]{"clear","reset"}){
            bool threw=false;b.failAt=fail;try{b.AcceptWireSession(two);}catch(InvalidOperationException){threw=true;}b.failAt=null;
            Check(threw&&b.wireSessionId==one&&b.connectionNonce==9&&b.localIncarnationId==two,"failure before ID install: "+fail);
            if(fail=="clear")b.Trace("clear",one);else b.Trace("clear",one,"reset",one);
        }
        Check(b.AcceptWireSession(two),"changed client ID");b.Trace("clear",one,"reset",one,"origin",two);
        Check(b.wireSessionId==two&&b.connectionNonce==0&&b.localIncarnationId==z&&a.wireSessionId==fallback,"client isolation");
        b.Prime(two,12);b.failAt="origin";bool after=false;try{b.AcceptWireSession(one);}catch(InvalidOperationException){after=true;}b.failAt=null;
        Check(after&&b.wireSessionId==one&&b.connectionNonce==12&&b.localIncarnationId==two,"origin observes installed ID before nonce cleanup");
        b.Trace("clear",two,"reset",two,"origin",one);
        a.LeaveSlice();a.Trace("reset",z);Check(a.wireSessionId==z&&a.contentManifestRejections==2&&a.protocolMismatchRejects==1&&b.wireSessionId==one,"leave clear before reset, cumulative counters");
        derived=two;a.BeginWireSession();a.Trace("reset",z,"origin",two,"log",two);
        Check(a.contentManifestRejections==2&&a.protocolMismatchRejects==1&&b.contentManifestRejections==0&&b.protocolMismatchRejects==0,"reopen retains independent totals");
        return checks;
    }
'@
Add-Type -CompilerOptions $opts -TypeDefinition ($actualCore + [Environment]::NewLine + $harness + [Environment]::NewLine + $members + [Environment]::NewLine + '}}')
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
"PASS T3-P2-W8-02; $summary; C#5 real Core + real host/client and leave slice checks=$n"
