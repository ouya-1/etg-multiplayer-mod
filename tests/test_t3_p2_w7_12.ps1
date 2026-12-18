# T3-P2-W7-12: all-source boundary audit and executable C#5 projection, entirely in memory.
$ErrorActionPreference='Stop'
try {
    Add-Type -AssemblyName Microsoft.CodeAnalysis
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $paths=@([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator))+@([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@($paths|Sort-Object -Unique|ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
    function Compile([string]$source) {
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse)
        $c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('StatusScope'+[guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$opts)
        $m=[IO.MemoryStream]::new()
        try { $emit=$c.Emit($m);if(!$emit.Success){throw ($emit.Diagnostics -join [Environment]::NewLine)};[Reflection.Assembly]::Load($m.ToArray()) } finally { $m.Dispose() }
    }
    $audit=Compile @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class ScopeAudit {
    const string C="StatusDamageAttributionScopeCore", F="statusDamageScope";
    static void Need(bool b,string s){if(!b)throw new Exception(s);}
    static string T(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static bool Old(SyntaxToken t){return t.IsKind(SyntaxKind.IdentifierToken)&&(t.ValueText=="applyingHealthHitSlot"||t.ValueText=="statusDamageParticipant");}
    static int Leaks(SyntaxNode root,ClassDeclarationSyntax core){
        return root.DescendantTokens().Count(t=>Old(t)&&(core==null||!core.Span.Contains(t.Span)));
    }
    public static string Project(string src,string harness){
        string[] paths={"Gameplay/ItemsAndOther/Items/EtgMultiplayerHealthEffects.cs","Gameplay/ItemsAndOther/Items/EtgMultiplayerFreezeHits.cs","Gameplay/Combat/EtgMultiplayerCombat.cs","Gameplay/Combat/EtgMultiplayerOrbitalsCompanionsDot.cs","Gameplay/ItemsAndOther/Items/EtgMultiplayerStatusDamageAttributionScopeCore.cs"};
        var full=paths.Select(x=>Path.GetFullPath(Path.Combine(src,x))).ToArray();
        var methods=new Dictionary<string,MethodDeclarationSyntax>();
        var uses=new Dictionary<string,int>();
        var po=CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp5);
        ClassDeclarationSyntax core=null,freezeCore=null; FieldDeclarationSyntax field=null,freezeField=null; int files=0,raw=0;
        foreach(string path in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)){
            files++;var tree=CSharpSyntaxTree.ParseText(File.ReadAllText(path),po,path); var root=tree.GetRoot();
            bool target=Array.IndexOf(full,path)>=0;ClassDeclarationSyntax here=null;
            if (target) {
                Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"C#5 syntax: "+path);
                var ns=((CompilationUnitSyntax)root).Members.OfType<NamespaceDeclarationSyntax>().Single(n=>n.Name.ToString()=="EtgMultiplayer");
                if(path==full[4]){
                    core=here=ns.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==C);
                    Need(!root.DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin"),"plugin still declared in core unit");
                } else {
                    var plugin=ns.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");
                    if(path==full[0])field=plugin.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==F));
                    if(path==full[1]){
                        freezeCore=ns.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="FreezeHitAttributionSlotCore");
                        freezeField=plugin.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="freezeHitAttribution"));
                    }
                    foreach(var m in plugin.Members.OfType<MethodDeclarationSyntax>())if(m.DescendantTokens().Any(t=>t.ValueText==F))methods.Add(m.Identifier.ValueText,m);
                }
            }
            Need(Leaks(root,here)==0,"direct external field reference: "+path);
            foreach(var t in root.DescendantTokens().Where(t=>t.IsKind(SyntaxKind.IdentifierToken)&&(t.ValueText==F||t.ValueText==C))){
                if(t.ValueText==C){Need(path==full[0]||path==full[4],"core type escaped");continue;}
                if(t.Parent is VariableDeclaratorSyntax){Need(path==full[0]&&field.Span.Contains(t.Span),"duplicate owner");continue;}
                var use=t.Parent.Ancestors().OfType<MemberAccessExpressionSyntax>().FirstOrDefault(a=>a.Expression.Span.Contains(t.Span));
                Need(target&&use!=null,"owner escaped: "+path);
                string api=use.Name.Identifier.ValueText;
                int old; uses.TryGetValue(api,out old);uses[api]=old+1;
            }
            if(here!=null)raw=here.Members.OfType<MethodDeclarationSyntax>().SelectMany(m=>m.DescendantNodes().OfType<AssignmentExpressionSyntax>()).Count(a=>Old(a.Left.GetLastToken()));
        }
        Need(core!=null&&T(field)=="privatereadonly"+C+F+"=new"+C+"();","single readonly per-instance owner");
        Need(core.Modifiers.ToString()=="internal sealed"&&core.Members.Count==9,"closed core surface");
        var fields=core.Members.OfType<FieldDeclarationSyntax>().Select(T).ToArray();
        Need(fields.Length==2&&fields.Contains("privateintapplyingHealthHitSlot=-1;")&&fields.Contains("privateGuid?statusDamageParticipant;"),"private defaults");
        var props=core.Members.OfType<PropertyDeclarationSyntax>().Select(T).ToArray();
        Need(props.Length==2&&props.Contains("publicintHealthHitSlot{get{returnapplyingHealthHitSlot;}}")&&props.Contains("publicGuid?DamageParticipant{get{returnstatusDamageParticipant;}}"),"only value getters");
        Need(core.Members.OfType<MethodDeclarationSyntax>().All(m=>m.ReturnType.ToString()=="void"&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"commands cannot expose references");
        Need(raw==5&&uses.Count==7&&uses["HealthHitSlot"]==3&&uses["DamageParticipant"]==8&&uses["EnterHealthHit"]==2&&uses["RestoreHealthHit"]==2&&uses["EnterStatusDamage"]==2&&uses["RestoreStatusDamage"]==2&&uses["ResetCombatParticipant"]==1,"command/read counts");
        int neg=Leaks(CSharpSyntaxTree.ParseText("class Bad {void M(){x.applyingHealthHitSlot++; F(ref statusDamageParticipant,out x.applyingHealthHitSlot);}}",po).GetRoot(),null);
        Need(neg==3,"negative control missed reference");
        string poison=T(methods["ApplySackKnightPoisonTrapPrefix"]), replay=T(methods["ApplyRemoteFreezeHits"]), reset=T(methods["ResetCombatSession"]);
        Need(poison.Contains("intprevSlot=__instance.statusDamageScope.HealthHitSlot;__instance.statusDamageScope.EnterHealthHit(slot);try{state.actor.ApplyEffect(poison);}finally{__instance.statusDamageScope.RestoreHealthHit(prevSlot);}"),"poison save/apply/finally restore");
        Need(replay.Contains("intpreviousFreeze=freezeHitAttribution.Current;intpreviousHealth=statusDamageScope.HealthHitSlot;if(action.kind<=2)freezeHitAttribution.EnterSource(slot);elsestatusDamageScope.EnterHealthHit(slot);try{actor.ApplyEffect(effect,action.partial);}finally{freezeHitAttribution.Restore(previousFreeze);statusDamageScope.RestoreHealthHit(previousHealth);}"),"freeze/health branch or finally order");
        Need(reset.Contains("healthEffectOwners.Clear();freezeHitOwners.Clear();statusDamageScope.ResetCombatParticipant();ClearPitSweepSessionState();ResetLocalWeaponSendState();"),"combat reset order");
        string cap=T(methods["CaptureStatusParticipant"]),damage=T(methods["BeforeEnemyDamage"]);
        Need(cap.Contains("if(slot<0){if(statusDamageScope.DamageParticipant.HasValue)returnstatusDamageScope.DamageParticipant.Value;")&&damage.Contains("intslot=statusDamageScope.DamageParticipant.HasValue?-1:nativeOwner.HasValue?nativeOwner.Value")&&damage.Contains("state.participantId=statusDamageScope.DamageParticipant??"),"participant precedes fallbacks");
        string[] hooks={"HealthEffectTickPrefix","HealthEffectTickFinalizer","FreezeHitRemovedPrefix","FreezeHitRemovedFinalizer"};
        Console.WriteLine("Roslyn src={0}; plugin fields 2->1; private Core fields=2; direct assignment sites=5 inside/0 outside; ref/out/escapes=0; getters=11; domain command calls=9; negative controls caught={1}",files,neg);
        var trapBody=methods["ApplySackKnightPoisonTrapPrefix"].DescendantNodes().OfType<BlockSyntax>().Single(b=>b.Statements.Count>0&&T(b.Statements[0]).StartsWith("intprevSlot="));
        var replayBody=methods["ApplyRemoteFreezeHits"].DescendantNodes().OfType<BlockSyntax>().Single(b=>b.Statements.Count>0&&T(b.Statements[0]).StartsWith("intpreviousFreeze="));
        return harness.Replace("/*CORE*/",core.ToString()).Replace("/*OWNER*/",field.ToString())
            .Replace("/*FREEZECORE*/",freezeCore.ToString()).Replace("/*FREEZEOWNER*/",freezeField.ToString())
            .Replace("/*HOOKS*/",String.Join("\n",hooks.Select(h=>methods[h].ToString()))).Replace("/*TRAP*/",trapBody.ToString()).Replace("/*REPLAY*/",replayBody.ToString());
    }
}
'@
    $h=@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
/*CORE*/
/*FREEZECORE*/
public partial class EtgMultiplayerPlugin {
    /*OWNER*/
    /*FREEZEOWNER*/
    static EtgMultiplayerPlugin Instance; bool hosting,sessionStarted;
    public class GameActor {public Action during;public void ApplyEffect(object effect,float partial=0){during();}} public class AIActor : GameActor {}
    class HitAction {public int kind;public float partial=1f;}
    class PoisonState {public GameActor actor;}
    static void Trap(EtgMultiplayerPlugin __instance,PoisonState state,int slot,object poison) /*TRAP*/
    void Replay(GameActor actor,HitAction action,int slot,object effect) /*REPLAY*/
    public class RuntimeGameActorEffectData {public GameActor actor;}
    readonly Dictionary<RuntimeGameActorEffectData,Guid> healthEffectOwners=new Dictionary<RuntimeGameActorEffectData,Guid>(),freezeHitOwners=new Dictionary<RuntimeGameActorEffectData,Guid>();
    /*HOOKS*/
    static void Check(bool b,string s){if(!b)throw new Exception(s);}
    public static void Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var s=a.statusDamageScope;
        Check(s.HealthHitSlot==-1&&s.DamageParticipant==null,"defaults");
        int outer=s.HealthHitSlot; s.EnterHealthHit(2);
        try{int inner=s.HealthHitSlot;s.EnterHealthHit(1);try{throw new InvalidOperationException();}finally{s.RestoreHealthHit(inner);}}
        catch(InvalidOperationException){Check(s.HealthHitSlot==2,"exception restore");}
        var innerActor=new AIActor();var outerActor=new AIActor();var state=new PoisonState{actor=outerActor};var effect=new object();
        bool hitHealth=false,hitFreeze=false; a.freezeHitAttribution.EnterSource(3);
        outerActor.during=delegate {
            Check(s.HealthHitSlot==1,"trap owner active during native call");
            innerActor.during=delegate {hitFreeze=true;Check(a.freezeHitAttribution.Current==0&&s.HealthHitSlot==1,"freeze replay does not replace health owner");};
            a.Replay(innerActor,new HitAction{kind=2},0,effect);
            Check(a.freezeHitAttribution.Current==3&&s.HealthHitSlot==1,"freeze replay unwound");
            innerActor.during=delegate {hitHealth=true;Check(s.HealthHitSlot==0&&a.freezeHitAttribution.Current==3,"health replay owner");throw new InvalidOperationException();};
            try {a.Replay(innerActor,new HitAction{kind=3},0,effect);}finally {Check(s.HealthHitSlot==1&&a.freezeHitAttribution.Current==3,"throwing replay restored trap owner");}
        };
        try{Trap(a,state,1,effect);throw new Exception("native exception swallowed");}catch(InvalidOperationException){}
        Check(hitHealth&&hitFreeze&&s.HealthHitSlot==2&&a.freezeHitAttribution.Current==3,"throwing trap restored outer owner");
        Instance=a;a.hosting=a.sessionStarted=true;var actor=new AIActor();var data=new RuntimeGameActorEffectData{actor=actor};var owner=Guid.NewGuid();
        a.healthEffectOwners.Add(data,owner);Guid? saved=null,previous=null;
        HealthEffectTickPrefix(actor,data,ref saved);Check(saved==null&&s.DamageParticipant==owner,"tick acquire");
        FreezeHitRemovedPrefix(data,ref previous);Check(previous==owner&&s.DamageParticipant==Guid.Empty,"unowned thaw is active, not null");
        FreezeHitRemovedFinalizer(previous);Check(s.DamageParticipant==owner,"nested thaw restored nondefault");
        a.freezeHitOwners.Add(data,Guid.NewGuid());Guid thaw=a.freezeHitOwners[data];
        FreezeHitRemovedPrefix(data,ref previous);Check(s.DamageParticipant==thaw&&!a.freezeHitOwners.ContainsKey(data),"one-shot thaw owner");
        a.hosting=false;Guid? skipped=null;HealthEffectTickPrefix(actor,data,ref skipped);Check(skipped==thaw&&s.DamageParticipant==thaw,"guard snapshot");
        HealthEffectTickFinalizer(skipped);FreezeHitRemovedFinalizer(previous);HealthEffectTickFinalizer(saved);Check(s.DamageParticipant==null,"finalizer unwind");
        s.EnterStatusDamage(owner);Check(b.statusDamageScope.HealthHitSlot==-1&&b.statusDamageScope.DamageParticipant==null,"two instances");
        s.ResetCombatParticipant();Check(s.HealthHitSlot==2&&s.DamageParticipant==null,"combat reset changes only participant");
        s.RestoreHealthHit(outer);Check(s.HealthHitSlot==-1,"outer slot restored");
        Console.WriteLine("PASS T3-P2-W7-12: strict C#5 production Core + 4 Harmony hooks + poison/replay blocks; defaults, both replay branches, nested unwind, rejection, unknown owner, exception, reset order, two instances.");
    }
}
}
'@
    $src=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
    $p=$audit.GetType('ScopeAudit')::Project($src,$h)
    $asm=Compile $p
    $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin')::Run()
    exit 0
} catch { [Console]::Error.WriteLine($_.Exception.ToString());exit 1 }
