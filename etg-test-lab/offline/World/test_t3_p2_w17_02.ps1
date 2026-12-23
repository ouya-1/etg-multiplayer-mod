#requires -Version 7.0
# #2798: offline C#5 projection; reads src only, emits no files or game assemblies.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) src
$entries = @(Get-ChildItem -LiteralPath $src -Recurse -Force)
if ($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw 'Unexpected linked source path' }
$files = @($entries | Where-Object { !$_.PSIsContainer -and $_.Extension -eq '.cs' })
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1702Audit {
    const string F="localMidRunGhostWaiting", O="midRunGhostWait", C="MidRunGhostWaitFlagCore", P="EtgMultiplayerPlugin";
    const string Mid="Session/EtgMultiplayerMidRunJoin.cs", Host="Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostEquipment.cs", Flow="MidRunJoinFlow", Life="Session/EtgMultiplayerLifecycle.cs", Rec="Session/EtgMultiplayerRecoveryCompletion.cs";
    static readonly CSharpParseOptions Options=new CSharpParseOptions(LanguageVersion.CSharp5);
    static readonly Dictionary<string,MethodDeclarationSyntax> methods=new Dictionary<string,MethodDeclarationSyntax>();
    static readonly List<FieldDeclarationSyntax> constants=new List<FieldDeclarationSyntax>();
    static ClassDeclarationSyntax core, adapter;
    static StructDeclarationSyntax port;
    static FieldDeclarationSyntax owner;
    static PropertyDeclarationSyntax facade;
    static int slots, uses;
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static void Check(bool ok,string why){if(!ok) throw new Exception(why);}
    static bool InCore(TypeDeclarationSyntax t,string file) {
        return file==Mid && t!=null && t.Identifier.ValueText==Flow && t.Parent is NamespaceDeclarationSyntax && ((NamespaceDeclarationSyntax)t.Parent).Name.ToString()=="EtgMultiplayer";
    }
    // Only the storage itself is a write target, not a read inside an index/receiver.
    static bool Slot(ExpressionSyntax e,SyntaxToken tok) {
        while(e is ParenthesizedExpressionSyntax) e=((ParenthesizedExpressionSyntax)e).Expression;
        var m=e as MemberAccessExpressionSyntax; var id=(m==null?e:m.Name) as IdentifierNameSyntax;
        return id!=null && id.Identifier==tok;
    }
    public static void Scan(string file,string source) {
        var tree=CSharpSyntaxTree.ParseText(source,Options,file);
        var root=tree.GetRoot();
        foreach(var tr in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Check(!tr.ToString().Contains(F) && !tr.ToString().Contains(O),"unchecked inactive use: "+file);
        foreach(var tok in root.DescendantTokens().Where(t=>t.ValueText==F || t.ValueText==O)) {
            var n=tok.Parent; var t=n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            string loc=file+":"+(tok.GetLocation().GetLineSpan().StartLinePosition.Line+1);
            if(tok.ValueText==O) {
                if(n is VariableDeclaratorSyntax) {
                    var f=n.Ancestors().OfType<FieldDeclarationSyntax>().Single();
                    Check(file==Host && t.Identifier.ValueText==P && owner==null && Flat(f)=="privatereadonly"+C+O+"=new"+C+"();","owner binding "+loc);
                    owner=f;
                } else {
                    var mem=n.Parent as MemberAccessExpressionSyntax;
                    Check(mem!=null && mem.Expression==n,"owner escapes "+loc);
                    Check(file==Life || file==Rec || (file==Host && (Flat(mem)=="midRunGhostWait.Waiting" || Flat(mem)=="midRunGhostWait.Flow")),"unexpected owner caller "+loc);
                    if(file==Host && Flat(mem)=="midRunGhostWait.Flow")
                        Check(Flat(mem.Ancestors().OfType<PropertyDeclarationSyntax>().Single())=="privateEtgMultiplayer.MidRunJoinFlowMidRunJoin{get{returnmidRunGhostWait.Flow;}}","wrong flow bridge "+loc);
                    uses++;
                }
                continue;
            }
            var path=n.AncestorsAndSelf().ToArray();
            foreach(var a in path) {
                var arg=a as ArgumentSyntax;
                var r=a as RefExpressionSyntax; var pre=a as PrefixUnaryExpressionSyntax;
                Check(!(arg!=null && arg.RefKindKeyword.RawKind!=0 && Slot(arg.Expression,tok)) && !(r!=null && Slot(r.Expression,tok))
                    && !(pre!=null && pre.IsKind(SyntaxKind.AddressOfExpression) && Slot(pre.Operand,tok)),"ref/out escape "+loc);
            }
            if(n is VariableDeclaratorSyntax) {
                var f=n.Ancestors().OfType<FieldDeclarationSyntax>().FirstOrDefault();
                Check(InCore(t,file) && f!=null && Flat(f)=="privatebool"+F+";","field outside core "+loc);
                slots++; continue;
            }
            if(n is PropertyDeclarationSyntax) {
                var prop=(PropertyDeclarationSyntax)n;
                Check(file==Host && t.Identifier.ValueText==P && facade==null && Flat(prop)=="privatebool"+F+"{get{return"+O+".Waiting;}}","facade "+loc);
                facade=prop; continue;
            }
            if(!InCore(t,file)) {
                foreach(var a in path) {
                    var set=a as AssignmentExpressionSyntax;
                    bool update=a.IsKind(SyntaxKind.PreIncrementExpression)||a.IsKind(SyntaxKind.PreDecrementExpression)||a.IsKind(SyntaxKind.PostIncrementExpression)||a.IsKind(SyntaxKind.PostDecrementExpression);
                    var pre=a as PrefixUnaryExpressionSyntax; var post=a as PostfixUnaryExpressionSyntax;
                    Check(!(set!=null && Slot(set.Left,tok)) && !(update && Slot(pre!=null?pre.Operand:post.Operand,tok)),"external write "+loc);
                }
            }
        }
        if(file!=Mid && file!=Host && file!=Life && file!=Rec) return;
        var problem=tree.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error); Check(problem==null,"product parse "+problem);
        if(file==Mid) core=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>InCore(c,file));
        if(file==Host) {
            adapter=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==C && ((ClassDeclarationSyntax)c.Parent).Identifier.ValueText==P);
            port=adapter.Parent.ChildNodes().OfType<StructDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="MidRunJoinPort");
        }
        if(file==Life) constants.AddRange(root.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Where(f=>f.Modifiers.Any(SyntaxKind.ConstKeyword) && f.Declaration.Variables.Any(v=>new[]{"LifeReasonMidRunWait","LifePhaseReviveCommitted","LifePhaseRecovering","LifePhaseAlive"}.Contains(v.Identifier.ValueText))));
        foreach(var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>()) {
            var name=m.Identifier.ValueText;
            if((file==Mid && (name=="ApplyHostDirectedGhostWait" || name=="ResetMidRunJoinState"))
                || (file==Life && (name=="PrepareCoopFloorLoad" || name=="ResetCoopSession")) || (file==Rec && name=="PublishClientRecoveryCompletion"))
                methods.Add(name,m);
        }
    }
    static IfStatementSyntax Branch(string method,string test) {
        return methods[method].DescendantNodes().OfType<IfStatementSyntax>().Single(x=>Flat(x.Condition)==test);
    }
    // Preserve order and the actual caller statements. Mocks stand in only for native side effects.
    static string Pick(BlockSyntax block,params string[] prefixes) {
        var selected=block.Statements.Where(s=>prefixes.Any(p=>Flat(s).StartsWith(p,StringComparison.Ordinal))).ToArray();
        Check(selected.Length==prefixes.Length,"projection missing/duplicate statement: "+string.Join(",",prefixes));
        return string.Join("\n",selected.Select(s=>s.ToString()));
    }
    public static string Project() {
        Check(core!=null && core.Modifiers.ToString()=="internal sealed" && slots==1 && owner!=null && facade!=null && uses==6,"ownership surface/call count");
        Check(adapter!=null && adapter.Modifiers.ToString()=="private sealed"
          && Flat(adapter.Members.OfType<FieldDeclarationSyntax>().Single())=="internalreadonlyEtgMultiplayer.MidRunJoinFlowFlow=newEtgMultiplayer.MidRunJoinFlow();"
          && Flat(adapter.Members.OfType<PropertyDeclarationSyntax>().Single())=="internalboolWaiting{get{returnFlow.Waiting;}}"
          && adapter.Members.OfType<MethodDeclarationSyntax>().Count()==4
          && adapter.Members.OfType<MethodDeclarationSyntax>().All(m=>m.ReturnType.ToString()=="void"&&!m.Modifiers.Any(SyntaxKind.StaticKeyword)&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"mutable return/storage");
        var bridges=port.Members.Select(Flat).ToArray();
        Check(bridges.Contains("internalboolLocalDowned{get{returnowner.localDowned;}}")
          && bridges.Contains("internalintLocalFloor{get{returnowner.myFloor;}}")
          && bridges.Contains("internalvoidSampleGhostSpeed(PlayerControllerplayer){owner.localRecoveryVitals.SampleGhostSpeed(player);}")
          && bridges.Contains("internalvoidRestoreCoopPlayer(boolheal){owner.RestoreCoopPlayer(heal);}")
          && bridges.Contains("internalvoidSetLocalAliveAndClearRecoveryStart(){owner.SetLocalAliveAndClearRecoveryStart();}")
          && new[]{"LifeReasonMidRunWait","LifePhaseReviveCommitted","LifePhaseRecovering","LifePhaseAlive"}.All(n=>bridges.Contains("internalconstbyte"+n+"=EtgMultiplayerPlugin."+n+";")),"wrong host port bindings");
        var wait=core.Members.OfType<PropertyDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="Waiting");
        Check(Flat(wait)=="internalboolWaiting{get{returnlocalMidRunGhostWaiting;}}","wrong flow read");
        var state=core.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==F));
        var transitions=core.Members.OfType<MethodDeclarationSyntax>().Where(m=>new[]{"BeginHostDirectedWait","EndWait","PublishDownedRecovery","ResetJoinState"}.Contains(m.Identifier.ValueText)).ToArray();
        Check(transitions.Length==4 && transitions.All(m=>m.ReturnType.ToString()=="void"&&!m.Modifiers.Any(SyntaxKind.StaticKeyword)&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"mutable flow return/storage");
        var enter=Branch("ApplyHostDirectedGhostWait","!port.LocalDowned&&life.downed&&life.reason==Port.LifeReasonMidRunWait&&life.anchorFloor==port.LocalFloor");
        var leave=Branch("ApplyHostDirectedGhostWait","port.LocalDowned&&(localMidRunGhostWaiting||life.reason==Port.LifeReasonMidRunWait)&&!life.downed&&life.reviveFloor==port.LocalFloor&&(life.phase==Port.LifePhaseReviveCommitted||life.phase==Port.LifePhaseRecovering||life.phase==Port.LifePhaseAlive)");
        var floor=Branch("PrepareCoopFloorLoad",F);
        var cleanup=floor.Ancestors().OfType<InvocationExpressionSyntax>().First();
        Check(Flat(cleanup.Expression)=="RunCleanupStepIsolated" && cleanup.ArgumentList.Arguments[1].ToString()=="\"RestoreFloorPlayer\"","floor cleanup scope");
        var skipFloor=Branch("PrepareCoopFloorLoad","!nextFloor.HasValue");
        Check(skipFloor.SpanStart<floor.SpanStart && Flat(skipFloor.Statement)=="return;","absent floor must not clear wait");
        var recovery=Branch("PublishClientRecoveryCompletion","completion.nextDowned");
        var reset=methods["ResetMidRunJoinState"];
        var preserve=reset.ParameterList.Parameters.Last();
        Check(preserve.Default.Value.ToString()=="false","reset default");
        Check(constants.Count==4,"production phase and reason constants");
        var flow="internal sealed class MidRunJoinFlow{"+state+"\n"+wait+"\n"+string.Join("\n",transitions.Select(m=>m.ToString())).Replace("Port.","")+"}";
        Func<string,string> bind=s=>s.Replace("port.LocalDowned","localDowned").Replace("port.LocalFloor","myFloor").Replace("Port.","")
            .Replace("port.SampleGhostSpeed(","localRecoveryVitals.SampleGhostSpeed(").Replace("port.","")
            .Replace("BeginHostDirectedWait();","midRunGhostWait.BeginHostDirectedWait();").Replace("EndWait();","midRunGhostWait.EndWait();");
        return string.Join("\n",constants.Select(f=>f.ToString()))+"\n"+flow+"\n"+adapter.ToString().Replace("EtgMultiplayer.","")+"\n"+owner+"\n"+facade+"\nvoid Enter(CoopLife life){if("+bind(enter.Condition.ToString())+"){"+
            bind(Pick((BlockSyntax)enter.Statement,"port.SampleGhostSpeed(","BeginHostDirectedWait(","midRunJoinWarpIntent.RetirePending("))+"}}\n"+
            "void Exit(CoopLife life){if("+bind(leave.Condition.ToString())+"){"+bind(Pick((BlockSyntax)leave.Statement,"port.RestoreCoopPlayer(","if(!port.LocalDowned)")).Replace("LocalSlot","mySlot").Replace("Deaths","localVitals.deaths").Replace("LocalFloor","myFloor")+"}}\n"+
            "void Floor(int? nextFloor){"+skipFloor+"\n"+floor+"}\n"+
            "void ResetSession(){"+Pick(methods["ResetCoopSession"].Body,"SetLocalDowned(","SetLocalAliveAndClearRecoveryStart(","midRunGhostWait.EndWait(")+"}\n"+
            "void ResetJoin("+preserve+"){midRunGhostWait."+Pick(reset.Body,"ResetJoinState(")+"}\n"+
            "void Publish(Completion completion){if("+recovery.Condition+"){"+Pick((BlockSyntax)recovery.Statement,"localRecoveryVitals.RestoreGhostSpeed(","midRunGhostWait.PublishDownedRecovery(","coopProtection.PublishDownedRecovery(")+"}else{"+
            Pick((BlockSyntax)recovery.Else.Statement,"midRunGhostWait.EndWait(","coopProtection.ClearIdentity(")+"}}\n";
    }
}
'@
foreach ($f in $files) {
    $rel=[IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    [W1702Audit]::Scan($rel,[IO.File]::ReadAllText($f.FullName))
}
$projection=[W1702Audit]::Project()
[W1702Audit]::Scan('Synthetic.cs','class Other { void Probe(){ flags[this.localMidRunGhostWaiting ? 1 : 0] = false; Try(ref flags[this.localMidRunGhostWaiting ? 1 : 0]); } }')
$neg=0
foreach ($bad in @('this.localMidRunGhostWaiting = true;','this.localMidRunGhostWaiting ^= true;','Try(ref this.localMidRunGhostWaiting);','Try(out this.localMidRunGhostWaiting);')) {
    try { [W1702Audit]::Scan('Synthetic.cs',"class Other { void Probe(){ $bad } }") } catch {
        if ($_.Exception.ToString() -notmatch 'external write|ref/out escape') { throw }
        $neg++
    }
}
if($neg -ne 4){throw "negative controls $neg/4"}
$fixture=@'
using System;
public class W1702Spec {
    class CoopLife { public bool downed; public byte reason; public int anchorFloor,reviveFloor,phase; public float ghostSpeed; }
    class Completion { public bool nextDowned; public CoopLife lifeBefore; public Handshake handshake=new Handshake(); public object player; public int playerId; public bool nextCoopDamage,nextCoopCollisions; public Color nextCoopColor; }
    struct Color {}
    class Handshake { public int floor; }
    class Vitals { public int deaths; }
    readonly Vitals localVitals=new Vitals(); int mySlot=1, myFloor=3;
    bool localDowned, remainDown, throwRestore; float localGhostSpeed; class Player { public int CenterPosition; } Player player=new Player();
    string events=""; readonly Spy midRunJoinWarpIntent,coopProtection,localRecoveryVitals;
    class Spy {
        readonly W1702Spec p; public Spy(W1702Spec p){this.p=p;}
        public void RetirePending(){p.Mark("warp");}
        public void PublishDownedRecovery(object player,int id,bool damage,bool collisions,Color color){p.Mark("publish");}
        public void SampleGhostSpeed(object player){p.localGhostSpeed=p.ComputeLocalGhostSpeed(player);}
        public void RestoreGhostSpeed(float old,object player){p.localGhostSpeed=p.ResolveValidGhostSpeed(old,player);}
        public void ClearIdentity(){p.Mark("identity");}
    }
    W1702Spec(){midRunJoinWarpIntent=coopProtection=localRecoveryVitals=new Spy(this);}
    static int checks;
    static void Need(bool ok,string why){checks++; if(!ok)throw new Exception(why);}
    void Mark(string n){events+=n+(localMidRunGhostWaiting?"1":"0")+";";}
    float ComputeLocalGhostSpeed(object p){Mark("speed");return 2f;}
    float ResolveValidGhostSpeed(float old,object p){Mark("recoverySpeed");return old;}
    void RestoreCoopPlayer(bool heal){Mark(heal?"heal":"noheal");if(throwRestore)throw new InvalidOperationException();localDowned=remainDown;}
    void SetLocalAliveAndClearRecoveryStart(){Mark("alive");}
    void SetLocalDowned(bool v){Mark("down");localDowned=v;}
    void LogBoth(string s){}
    void Expect(bool value,string trace){Need(localMidRunGhostWaiting==value && trace==events,"expected "+value+"/"+trace+" got "+localMidRunGhostWaiting+"/"+events);events="";}
'@ + $projection + @'
    public static int Run(){
        var a=new W1702Spec(); var b=new W1702Spec(); a.Expect(false,""); b.Expect(false,"");
        var life=new CoopLife{downed=true,reason=9,anchorFloor=3,reviveFloor=3};
        for(int mask=0;mask<16;mask++) {
            var p=new W1702Spec(); p.localDowned=(mask&1)!=0; life.downed=(mask&2)==0;
            life.reason=(byte)((mask&4)==0?9:1); life.anchorFloor=(mask&8)==0?3:4;
            p.Enter(life); p.Expect(mask==0,mask==0?"speed0;warp1;":"");
        }
        life.downed=true;life.reason=9;life.anchorFloor=3;
        a.Enter(life); a.Expect(true,"speed0;warp1;"); b.Expect(false,"");
        a.ResetJoin(true);a.Expect(true,"");b.ResetJoin(true);b.Expect(false,"");
        a.ResetJoin();a.Expect(false,"");a.Enter(life);a.Expect(true,"speed0;warp1;");a.ResetJoin(false);a.Expect(false,"");
        for(int phase=0;phase<=LifePhaseRecovering+1;phase++) for(int variant=0;variant<64;variant++) {
            var p=new W1702Spec();bool waiting=(variant&1)!=0;
            if(waiting)p.midRunGhostWait.BeginHostDirectedWait();
            p.localDowned=(variant&2)!=0; p.remainDown=(variant&4)!=0;
            var l=new CoopLife{downed=(variant&8)!=0,reason=(byte)((variant&32)!=0?LifeReasonMidRunWait:1),reviveFloor=(variant&16)!=0?4:3,phase=phase};
            bool eligible=p.localDowned&&(waiting||l.reason==LifeReasonMidRunWait)&&!l.downed&&l.reviveFloor==3&&(phase==LifePhaseAlive||phase==LifePhaseReviveCommitted||phase==LifePhaseRecovering);
            p.Exit(l);string trace=eligible?(waiting?"noheal1;":"noheal0;")+(p.remainDown?"":"alive0;"):"";
            p.Expect(waiting&&(!eligible||p.remainDown),trace);
        }
        var e=new W1702Spec(); e.midRunGhostWait.BeginHostDirectedWait(); e.localDowned=true; e.throwRestore=true;
        try{e.Exit(new CoopLife{phase=LifePhaseAlive,reviveFloor=3});throw new Exception("missing exit restore");}catch(InvalidOperationException){}
        e.Expect(true,"noheal1;");e.Floor(null);e.Expect(true,"");
        try{e.Floor(4);throw new Exception("missing floor restore");}catch(InvalidOperationException){}
        e.Expect(false,"noheal0;");e.throwRestore=false;e.midRunGhostWait.BeginHostDirectedWait();e.Floor(4);e.Expect(false,"noheal0;");
        e.midRunGhostWait.BeginHostDirectedWait();e.Floor(4);e.Expect(false,"");
        e.midRunGhostWait.BeginHostDirectedWait();e.ResetSession();e.Expect(false,"down1;alive1;");
        for(int mask=0;mask<32;mask++){
            var p=new W1702Spec(); bool prior=(mask&16)!=0;if(prior)p.midRunGhostWait.BeginHostDirectedWait();
            var c=new Completion{nextDowned=(mask&1)!=0,lifeBefore=new CoopLife{downed=(mask&2)!=0,reason=(byte)((mask&4)!=0?9:1),anchorFloor=(mask&8)!=0?3:4}};
            c.handshake.floor=3;if(!c.nextDowned)c.lifeBefore=null;
            bool take=(mask&15)==15;p.Publish(c);p.Expect(take,c.nextDowned?("recoverySpeed"+(prior?"1;":"0;")+"publish"+(take?"1;":"0;")):"identity0;");
        }
        b.Expect(false,"");return checks;
    }
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$n=[W1702Spec]::Run()
Write-Output "PASS #2798 T3-P2-W17-02 | src=$($files.Count) privateFields=1 externalWrites=0 ref/out=0 mutableEscapes=0 | negatives=$neg/4 runtime=$n | C#5 in-memory"
