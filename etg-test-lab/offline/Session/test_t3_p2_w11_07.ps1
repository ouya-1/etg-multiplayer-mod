#requires -Version 7.0
# Offline only: scan real source; compile the owner, Harmony prefix and reset in memory.
$ErrorActionPreference = 'Stop'
$refs = @((Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File).FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
$refs += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class CrateW1107Audit {
    const string Field="clientEmergencyCrateNextSentAt", Core="EmergencyCrateClientSendGateCore";
    static readonly CSharpParseOptions C5=new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    static MethodDeclarationSyntax Method(SyntaxNode n,string name) {
        return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);
    }
    static FieldDeclarationSyntax Slot(SyntaxNode n,string name) {
        return n.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==name));
    }
    sealed class Counts { public int Outside,Writes,Escapes,Disabled; }
    static Counts Scan(SyntaxNode root, ClassDeclarationSyntax core) {
        var c=new Counts();
        foreach(var t in root.DescendantTokens().Where(t=>t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText==Field)) {
            var n=t.Parent;
            bool outside=core==null || n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()!=core;
            if(outside) ++c.Outside; // Includes stray declarations, reads and unclassified external uses.
            if(!(n is IdentifierNameSyntax)) continue;
            var member=n.Parent as MemberAccessExpressionSyntax;
            if(member!=null && member.Name==n) n=member;
            while(n.Parent is ParenthesizedExpressionSyntax) n=n.Parent;
            var arg=n.Parent as ArgumentSyntax;
            if((arg!=null && arg.RefKindKeyword.RawKind!=0) || n.Parent is RefExpressionSyntax ||
                n.Parent.IsKind(SyntaxKind.AddressOfExpression)) ++c.Escapes;
            var assign=n.Parent as AssignmentExpressionSyntax;
            if(outside && ((assign!=null && assign.Left==n) || n.Parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                n.Parent.IsKind(SyntaxKind.PostIncrementExpression) || n.Parent.IsKind(SyntaxKind.PreDecrementExpression) ||
                n.Parent.IsKind(SyntaxKind.PostDecrementExpression))) ++c.Writes;
        }
        foreach(var trivia in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            if(SyntaxFactory.ParseTokens(trivia.ToString()).Any(t=>t.ValueText==Field)) ++c.Disabled;
        return c;
    }
    public static string Project(string src,string fixture) {
        SyntaxNode env=null,reset=null,combat=null,mastery=null;
        ClassDeclarationSyntax core=null;
        int files=0;
        foreach(string file in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)) {
            ++files;
            var root=CSharpSyntaxTree.ParseText(File.ReadAllText(file),C5,file).GetRoot();
            ClassDeclarationSyntax allowed=null;
            switch(Path.GetFileName(file)) {
            case "EtgMultiplayerEnvMechanisms.cs":
                env=root; core=allowed=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==Core); break;
            case "EtgMultiplayerMasteryWorldReset.cs": reset=root; break;
            case "EtgMultiplayerMasteryHiddenFloor.cs": mastery=root; break;
            case "EtgMultiplayerCombat.cs": combat=root; break;
            }
            var hit=Scan(root,allowed);
            Check(hit.Outside==0 && hit.Writes==0 && hit.Escapes==0 && hit.Disabled==0,
                "illegal field access in "+file+" outside="+hit.Outside+" writes="+hit.Writes+" escapes="+hit.Escapes+" disabled="+hit.Disabled);
        }
        string bad="class Bad { void F(){ other."+Field+"=0f; ++other."+Field+"; M(ref other."+Field+"); M(out "+Field+"); } }";
        var neg=Scan(CSharpSyntaxTree.ParseText(bad,C5).GetRoot(),null);
        Check(neg.Outside==4 && neg.Writes==2 && neg.Escapes==2,"external assignment/increment/ref/out controls not detected");
        var backing=core.Members.OfType<FieldDeclarationSyntax>().Single();
        Check(Flat(backing)=="privatefloat"+Field+";","expected a single private instance float with default zero");
        Check(core.Members.All(m=>m==backing || (m is MethodDeclarationSyntax &&
            new[]{"bool","void"}.Contains(((MethodDeclarationSyntax)m).ReturnType.ToString()) &&
            ((MethodDeclarationSyntax)m).ParameterList.Parameters.All(p=>p.Type.ToString()=="float" && p.Modifiers.Count==0))),
            "mutable return, property or ref parameter on gate");
        var slot=Slot(env,"emergencyCrateSendGate");
        Check(Flat(slot)=="privatereadonly"+Core+"emergencyCrateSendGate=new"+Core+"();","gate must belong to one plugin instance");
        var stmts=Method(mastery,"ClearMasteryAndHiddenFloorState").Body.Statements;
        var mid=stmts.Single(s=>Flat(s)=="MasteryWorldReset.ClearMasteryEmergencyCrate(this);");
        int idx=stmts.IndexOf(mid);
        Check(idx>0 && idx+1<stmts.Count && Flat(stmts[idx-1])=="ClearMasteryStatusState();" &&
            Flat(stmts[idx+1])=="ClearMasteryStatusEnemyState();","mastery reset order changed");
        var adapters=mastery.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m=>m.ExplicitInterfaceSpecifier!=null && m.ExplicitInterfaceSpecifier.Name.ToString()=="IMasteryWorldResetPort")
            .Select(m=>m.Identifier.ValueText=="ResetEmergencyCrateGate" ? m.ToString() : "void IMasteryWorldResetPort."+m.Identifier.Text+"() { throw new System.NotSupportedException(); }");
        var members=new SyntaxNode[]{core,slot,Slot(env,"EmergencyCrateTrapSentinelId"),Slot(env,"SupplyDropTrapAction"),
            Method(combat,"IsFinite"),Method(env,"ClientSpawnEmergencyCratePrefix")};
        Console.WriteLine("Roslyn: src={0}, external refs/direct writes/ref-out=0/0/0, mutable escapes=0; negative controls=4/4",files);
        return fixture.Replace("/*WORLD*/",reset.ToString()).Replace("/*PRODUCT*/",string.Join("\n",members.Select(m=>m.ToString()).Concat(adapters)))
            .Replace("/*RESET TRIPLET*/",string.Join("\n",stmts.Skip(idx-1).Take(3).Select(s=>s.ToString())));
    }
}
'@

$fixture = @'
using System;
using System.Reflection;
using EtgMultiplayer;
/*WORLD*/
public class EtgMultiplayerPlugin : IMasteryWorldResetPort {
    /*PRODUCT*/
    struct IntVector2 { public int x,y; }
    enum VectorConversions { Floor }
    struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public IntVector2 ToIntVector2(VectorConversions mode) {
            return new IntVector2 { x=unchecked((int)Math.Floor(x)), y=unchecked((int)Math.Floor(y)) };
        }
    }
    class PlayerController { public Vector2 CenterPosition; }
    class GenericLootTable {}
    static class Time { internal static float unscaledTime; }
    static EtgMultiplayerPlugin Instance;
    bool IsClient=true,sessionStarted=true,sendOK;
    int sends;
    Vector2 sentPos;
    Action duringSend;
    bool SendCustomEnvironmentTrapRequest(int id, Vector2 pos, byte action) {
        Check(id==0x20000 && action==0xBB,"same trap id/action");
        ++sends; sentPos=pos;
        var callback=duringSend; duringSend=null;
        if(callback!=null) callback();
        return sendOK;
    }
    static int checks;
    static void Check(bool ok,string label) { if(!ok) throw new Exception(label); ++checks; }
    float Deadline() {
        return (float)typeof(EmergencyCrateClientSendGateCore).GetField("clientEmergencyCrateNextSentAt",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(emergencyCrateSendGate);
    }
    float beforeReset,afterReset;
    void ClearMasteryStatusState() { beforeReset=Deadline(); }
    void ClearMasteryStatusEnemyState() { afterReset=Deadline(); }
    void OrderedResetProbe() { /*RESET TRIPLET*/ }
    static bool Call(EtgMultiplayerPlugin owner,PlayerController player,float now,out IntVector2 result) {
        Instance=owner; Time.unscaledTime=now;
        result=new IntVector2 { x=1001, y=1002 };
        return ClientSpawnEmergencyCratePrefix(player,null,ref result);
    }
    public static string Run() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var player=new PlayerController(); var p=new Vector2(-3.25f,5.5f); player.CenterPosition=p;
        IntVector2 r;
        Check(a.Deadline()==0f && b.Deadline()==0f && a.emergencyCrateSendGate!=b.emergencyCrateSendGate,"independent zero defaults");
        Check(Call(null,player,100f,out r) && r.x==1001,"no plugin: run original");
        a.IsClient=false; Check(Call(a,player,100f,out r) && r.x==1001,"host: run original");
        a.IsClient=true; a.sessionStarted=false; Check(Call(a,player,100f,out r) && r.y==1002,"no session: run original");
        a.sessionStarted=true; Check(Call(a,null,100f,out r) && r.x==1001 && a.sends==0 && a.Deadline()==0f,"missing player: no reservation");
        foreach(float bad in new[]{float.NaN,float.NegativeInfinity,float.PositiveInfinity}) {
            player.CenterPosition=new Vector2(bad,4f); Check(!Call(a,player,100f,out r) && a.sends==0 && a.Deadline()==0f,"bad x");
            player.CenterPosition=new Vector2(4f,bad); Check(!Call(a,player,100f,out r) && a.sends==0 && a.Deadline()==0f,"bad y");
        }
        player.CenterPosition=p;
        Check(!Call(a,player,-0.001f,out r) && !Call(a,player,float.NaN,out r) && a.sends==0 && a.Deadline()==0f,"below initial threshold or unordered clock");
        a.duringSend=delegate {
            Check(a.Deadline()==3f && a.sends==1,"reservation visible before send returns");
            IntVector2 nested;
            Check(!Call(a,player,0f,out nested) && a.sends==1,"same-time re-entry suppressed before failed send returns");
            player.CenterPosition=new Vector2(6.75f,-0.5f);
        };
        Check(!Call(a,player,0f,out r) && r.x==6 && r.y==-1 && a.sentPos.x==p.x && a.sentPos.y==p.y,"original position sent, final player position returned");
        Check(a.Deadline()==3f && a.sends==1 && b.Deadline()==0f,"failed send does not refund or touch second gate");
        player.CenterPosition=p;
        Check(!Call(a,player,2.9999998f,out r) && a.sends==1 && a.Deadline()==3f,"one float before deadline");
        a.sendOK=true;
        Check(!Call(a,player,3f,out r) && a.sends==2 && a.Deadline()==6f,"equal deadline admits and rearms after success");
        Check(!Call(b,player,10f,out r) && b.sends==1 && b.Deadline()==13f && a.Deadline()==6f,"independent second reservation");
        a.afterReset=-1f; a.OrderedResetProbe();
        Check(a.beforeReset==6f && a.afterReset==0f && a.Deadline()==0f && b.Deadline()==13f,"actual reset between adjacent callers, only target cleared");
        Check(!Call(a,player,0f,out r) && a.sends==3 && a.Deadline()==3f && !Call(b,player,0f,out r) && b.sends==1,"only reset instance immediately rearmed");
        return "PASS T3-P2-W11-07: "+checks+" runtime checks, real C#5 projected core/prefix/reset; Unity/network not run";
    }
}
'@
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$projection = [CrateW1107Audit]::Project($src,$fixture)
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5'
[EtgMultiplayerPlugin]::Run()
