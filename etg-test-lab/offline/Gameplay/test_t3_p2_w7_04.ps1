#requires -Version 7.0
# #2705: all-source ownership audit and execution of real restart flag call sites, no game DLLs.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W704Audit
{
    const string Name="CoordinatedRestartFlagsCore", File="Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoordinatedRestartFlagsCore.cs";
    const string Plugin="EtgMultiplayerPlugin", BindFile="Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerGate.cs";
    static readonly string[] Targets={"coordinatedRestart","nextFloorRestartsRun","pendingFoyerRestart"};
    static readonly string[] Getters={"IsCoordinatingRestart","NextFloorRestartsRun","FoyerRestartPending"};
    static readonly List<string> Calls=new List<string>();
    static readonly Dictionary<string,MethodDeclarationSyntax> Methods=new Dictionary<string,MethodDeclarationSyntax>();
    public static string Bindings="", Core="", Coordinator="", Diagnostics="", RelayOwner="";
    static readonly string[] PortMembers={"EndAckWait","Enter","TickGunslinger","TickRecovery","ReadyToEnter","Broadcast","Returning","Now"};
    public static int Fields, Properties, Owners, Reads;
    static string Text(SyntaxNode node){return String.Concat(node.DescendantTokens().Select(t=>t.Text));}
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    public static void Scan(string source,string file)
    {
        var root=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        foreach(var d in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Check(!Targets.Any(n=>d.ToString().Contains(n)) && !d.ToString().Contains("restartFlags"),"review conditional target in "+file);
        foreach(var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            if(cls.Identifier.ValueText==Name) {
                Check(file==File && Core.Length==0,"unexpected flag owner"); Core=cls.ToString();
            }
            if(cls.Identifier.ValueText=="FoyerRestartCoordinator") {
                // Compile the real state, port declarations and lifecycle methods under test.
                var port=cls.Members.OfType<InterfaceDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="IPort");
                var used=port.Members.Where(x=>PortMembers.Contains(x is MethodDeclarationSyntax ?
                    ((MethodDeclarationSyntax)x).Identifier.ValueText : ((PropertyDeclarationSyntax)x).Identifier.ValueText));
                Coordinator="internal static class FoyerRestartCoordinator {"+
                    cls.Members.OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="State").ToString()+
                    port.WithMembers(SyntaxFactory.List(used)).ToString()+
                    String.Join("\n",cls.Members.OfType<MethodDeclarationSyntax>().Where(x=>new[]{"Reset","Relay","Tick"}.Contains(x.Identifier.ValueText)))+"}";
            }
            if(cls.Identifier.ValueText=="FoyerGateDiagnosticCadenceCore")Diagnostics=cls.ToString();
            if(cls.Identifier.ValueText=="GunslingerRelayPendingCore")RelayOwner=cls.ToString();
            foreach(var member in cls.Members) {
                var field=member as FieldDeclarationSyntax;
                if(field!=null) foreach(var v in field.Declaration.Variables) {
                    if(Targets.Contains(v.Identifier.ValueText)){
                        Check(file==File && cls.Identifier.ValueText==Name && field.Modifiers.ToString()=="private" &&
                            field.Declaration.Type.ToString()=="bool","outside/non-private storage: "+file);Fields++;
                    }
                    if(cls.Identifier.ValueText==Plugin && (v.Identifier.ValueText=="foyerGateDiagnostics" || v.Identifier.ValueText=="relayAckWait")){
                        Check(field.Modifiers.ToString()=="private readonly","per-plugin state owner lifetime");
                        Bindings+=field.ToString()+"\n";
                    }
                    if(v.Identifier.ValueText=="restartFlags"){
                        Check(cls.Identifier.ValueText=="State" && cls.Parent is ClassDeclarationSyntax &&
                            ((ClassDeclarationSyntax)cls.Parent).Identifier.ValueText=="FoyerRestartCoordinator" &&
                            Text(field)=="internalreadonlyCoordinatedRestartFlagsCorerestartFlags=newCoordinatedRestartFlagsCore();","flag owner lifetime");
                        Owners++;
                    }
                }
                var prop=member as PropertyDeclarationSyntax;
                if(cls.Identifier.ValueText==Plugin) {
                    if(prop!=null && (new[]{"foyerRestartState","restartFlags","gunslingerRelayPending"}.Contains(prop.Identifier.ValueText) ||
                        (prop.ExplicitInterfaceSpecifier!=null && Text(prop.ExplicitInterfaceSpecifier.Name)=="FoyerRestartCoordinator.IPort" && prop.Identifier.ValueText=="ReadyToEnter")))
                        Bindings+=prop.ToString()+"\n";
                    var method=member as MethodDeclarationSyntax;
                    if(method!=null && method.ExplicitInterfaceSpecifier!=null && Text(method.ExplicitInterfaceSpecifier.Name)=="FoyerRestartCoordinator.IPort" &&
                        new[]{"EndAckWait","Enter","TickGunslinger","TickRecovery"}.Contains(method.Identifier.ValueText))
                        Bindings+=method.ToString()+"\n";
                    if(method!=null && new[]{"ResetFoyerRestartSession","TickFoyerRestart","HandleRestartFoyerPacket"}.Contains(method.Identifier.ValueText))
                        Methods[method.Identifier.ValueText]=method;
                }
                if(prop!=null && Targets.Contains(prop.Identifier.ValueText)){
                    int i=Array.IndexOf(Targets,prop.Identifier.ValueText);
                    Check(file==BindFile && cls.Identifier.ValueText==Plugin && Text(prop)=="privatebool"+Targets[i]+"{get{returnrestartFlags."+Getters[i]+";}}","mutable or unbound facade");
                    Bindings+=prop.ToString()+"\n"; Properties++;
                }
            }
        }
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            string n=id.Identifier.ValueText;
            if(n!="restartFlags" && !Targets.Contains(n))continue;
            var cls=id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            SyntaxNode access=id;var mb=id.Parent as MemberAccessExpressionSyntax;
            if(mb!=null && mb.Name==id) access=mb;
            while(access.Parent is ParenthesizedExpressionSyntax)access=access.Parent;
            var p=access.Parent;
            if(n=="restartFlags"){
                var ownerProperty=id.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
                if(p is ReturnStatementSyntax && cls!=null && cls.Identifier.ValueText==Plugin && ownerProperty!=null &&
                    Text(ownerProperty)=="privateCoordinatedRestartFlagsCorerestartFlags{get{returnfoyerRestartState.restartFlags;}}")continue;
                var use=p as MemberAccessExpressionSyntax;
                Check(use!=null && use.Expression==access,"owner escaped: "+file);
                if(Getters.Contains(use.Name.Identifier.ValueText))continue;
                var call=use.Parent as InvocationExpressionSyntax;
                Check(call!=null && call.Expression==use,"unbound command: "+file);
                var m=call.Ancestors().OfType<MethodDeclarationSyntax>().First();
                Calls.Add((cls.Identifier.ValueText=="FoyerRestartCoordinator" ? "FoyerRestartCoordinator." : "")+m.Identifier.ValueText+"."+use.Name.Identifier.ValueText);
                Methods[m.Identifier.ValueText]=m;
                continue;
            }
            var arg=p as ArgumentSyntax;
            Check(!(arg!=null && arg.RefKindKeyword.RawKind!=0) && !(p is RefExpressionSyntax) && !p.IsKind(SyntaxKind.AddressOfExpression),"ref/out escape: "+file);
            if(cls!=null && cls.Identifier.ValueText==Name && file==File)continue;
            var a=p as AssignmentExpressionSyntax;
            Check(!(a!=null && a.Left==access) && !p.IsKind(SyntaxKind.PostIncrementExpression) && !p.IsKind(SyntaxKind.PreIncrementExpression) &&
                !p.IsKind(SyntaxKind.PostDecrementExpression) && !p.IsKind(SyntaxKind.PreDecrementExpression),"external write: "+file);
            if(file!=BindFile && mb!=null && mb.Name==id)Reads++;
        }
    }
    public static string Method(string id){return Methods[id].ToString();}
    // Project the actual enter/try/finally (and relay marker), substituting only the game boundary.
    public static string Scope(string id)
    {
        var ss=Methods[id].Body.Statements; bool relay=id=="TickGunslingerRelay";
        int i=ss.IndexOf(ss.Single(s=>Text(s)==(relay?"restartFlags.MarkRelayNextFloor();":"restartFlags.BeginNativeRestart();")));
        int j=ss.IndexOf(ss.Single(s=>Text(s)=="restartFlags.BeginNativeRestart();"))+1;
        var t=ss[j] as TryStatementSyntax;
        Check(t!=null && t.Finally!=null && Text(t.Block).Contains(".QuickRestart(") && t.Finally.Block.Statements.Count==2 &&
            Text(t.Finally.Block.Statements[0])=="restartFlags.EndNativeRestart();" &&
            Text(t.Finally.Block.Statements[1])==(relay?"manager.TargetQuickRestartLevel=previousTarget;":"gm.TargetQuickRestartLevel=oldTarget;"),"restart scope "+id);
        if(relay)Check(Text(ss[i-1]).Contains("StartSession(true);") && Text(ss[i-1]).EndsWith("finally{gunslingerRelayStarting=false;}"),"relay must mark floor after session startup");
        return String.Join("\n",ss.Skip(i).Take(j-i+1).Select(s=>s.ToString()));
    }
    public static string HostStep()
    {
        var ss=Methods["BeginHostFloor"].Body.Statements; int i=ss.IndexOf(ss.Single(s=>Text(s)=="restartFlags.BeginHostFloor();"));
        Check(Text(ss[i-1])=="ResetLayoutForHostFloor();" && Text(ss[i+1])=="domainRoutes.Cleanup(EtgCleanupReason.FloorTransition);","host reset order");
        return ss[i].ToString();
    }
    public static void Verify()
    {
        string[] expected={"EnterFoyerRestart.BeginNativeRestart","EnterFoyerRestart.EndNativeRestart","InvokeNativeCoopRestart.BeginNativeRestart","InvokeNativeCoopRestart.EndNativeRestart",
            "TickGunslingerRelay.MarkRelayNextFloor","TickGunslingerRelay.BeginNativeRestart","TickGunslingerRelay.EndNativeRestart","BeginHostFloor.BeginHostFloor",
            "FoyerRestartCoordinator.Tick.ClearFoyerRequest","FoyerRestartCoordinator.Reset.ClearFoyerRequest","FoyerRestartCoordinator.Receive.RequestFoyerRestart",
            "ApplyHostGenAuthoritySnapshot.RequestFoyerRestart","TickExplicitFloor.RequestFoyerRestart"};
        Check(Calls.OrderBy(x=>x).SequenceEqual(expected.OrderBy(x=>x)),"unexpected flag command callers");
        Check(Fields==3 && Properties==3 && Owners==1 && Core.Length!=0,"incomplete flag inventory");
        Check(Text(Methods["ResetFoyerRestartSession"].Body)=="{FoyerRestartCoordinator.Reset(foyerRestartState,this);}" &&
            Text(Methods["TickFoyerRestart"].Body)=="{FoyerRestartCoordinator.Tick(foyerRestartState,this);}" &&
            Text(Methods["HandleRestartFoyerPacket"].Body)=="{FoyerRestartCoordinator.Receive(foyerRestartState,this,packet,from);}","coordinator adapters");
        Check(Text(Methods["Reset"]).Contains("{p.EndAckWait();s.enteringFoyerRestart=s.recoveringIntoFoyer=false;s.restartFlags.ClearFoyerRequest();s.foyerRestartSequence=s.appliedFoyerRestartSequence=0;"),"session reset order");
    }
}
'@
foreach ($f in $files) {
    [W704Audit]::Scan([IO.File]::ReadAllText($f.FullName),[IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'))
}
[W704Audit]::Verify()
$negative=0
foreach($case in @(
    @('p.coordinatedRestart=true;','external write:'),
    @('p.nextFloorRestartsRun^=true;','external write:'),
    @('M(ref (p.pendingFoyerRestart));','ref/out escape:'),
    @('M(out p.nextFloorRestartsRun);','ref/out escape:')
)) {
    try { [W704Audit]::Scan("class Bad{void F(){ $($case[0]) }}",'negative.cs') }
    catch { if (!$_.Exception.ToString().Contains($case[1])) { throw }; $negative++ }
}
if($negative -ne 4) { throw 'negative control accepted' }

$model=@'
using System;
using System.Reflection;
namespace EtgMultiplayer {
'@ + [W704Audit]::Core + [W704Audit]::Coordinator + [W704Audit]::Diagnostics + @'
class GameManager {
    internal enum GameMode { NORMAL, SUPERBOSSRUSH }
    internal static GameManager Instance;
    internal static bool HasInstance { get {return Instance!=null;} }
    internal bool IsLoadingLevel; internal int TargetQuickRestartLevel; internal GameMode CurrentGameMode;
    internal Action Observe;
    internal void QuickRestart() { Observe(); }
    internal void QuickRestart(QuickRestartOptions options) { Observe(); }
}
class QuickRestartOptions {internal bool BossRush;}
class FloorDescriptor {internal int bossRushMode;}
static class BossRushRoutes {internal const int Normal=1;}
public class W704Probe : FoyerRestartCoordinator.IPort {
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    int entered;
    void TickGunslingerRelay(){} void TickFoyerRecoveryCharacter(){}
    float FoyerRestartCoordinator.IPort.Now {get{throw new InvalidOperationException("unexpected retry clock");}}
    bool FoyerRestartCoordinator.IPort.Returning {get{throw new InvalidOperationException("unexpected retry state");}}
    void FoyerRestartCoordinator.IPort.Broadcast(byte[] packet){throw new InvalidOperationException("unexpected retry packet");}
    void EnterFoyerRestart(){Check(!pendingFoyerRestart,"consume before entering");entered++;}
'@ + [W704Audit]::RelayOwner + [W704Audit]::Bindings + [W704Audit]::Method('TickFoyerRestart') + [W704Audit]::Method('ResetFoyerRestartSession') +
'void HostFloor(){'+[W704Audit]::HostStep()+'}'+
'void Foyer(GameManager gm){int oldTarget=gm.TargetQuickRestartLevel;'+[W704Audit]::Scope('EnterFoyerRestart')+'}'+
'void Native(GameManager gm, FloorDescriptor destination){int oldTarget=gm.TargetQuickRestartLevel;'+[W704Audit]::Scope('InvokeNativeCoopRestart')+'}'+
'void Relay(GameManager manager, QuickRestartOptions options){'+[W704Audit]::Scope('TickGunslingerRelay')+'}'+ @'
    public static int Run(){
        var x=new W704Probe();var y=new W704Probe();var gm=new GameManager();var a=x.restartFlags;
        var fields=a.GetType().GetFields(BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
        Check(fields.Length==3,"three fields");foreach(var f in fields)Check(f.IsPrivate&&!f.IsStatic&&f.FieldType==typeof(bool),"private instance bool");
        foreach(var m in a.GetType().GetMethods(BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic))
            Check(!m.IsStatic && m.GetParameters().Length==0 && (m.ReturnType==typeof(void)||m.ReturnType==typeof(bool)),"no mutable/ref escape");
        Check(!x.coordinatedRestart && !x.pendingFoyerRestart && !x.nextFloorRestartsRun,"defaults");
        for(int path=0;path<3;path++)for(int fault=0;fault<2;fault++){
            bool observed=false,thrown=false;gm.TargetQuickRestartLevel=47;gm.CurrentGameMode=GameManager.GameMode.SUPERBOSSRUSH;
            gm.Observe=delegate{observed=true;Check(x.coordinatedRestart && gm.TargetQuickRestartLevel==(path==0?0:path==1?47:-1),"native callback scope");Check(x.nextFloorRestartsRun==(path==2),"relay alone marks next floor");if(fault!=0)throw new InvalidOperationException();};
            try{if(path==0)x.Foyer(gm);else if(path==1)x.Native(gm,new FloorDescriptor());else x.Relay(gm,new QuickRestartOptions());}
            catch(InvalidOperationException){thrown=true;}
            Check(observed && thrown==(fault!=0) && !x.coordinatedRestart && gm.TargetQuickRestartLevel==47,"native cleanup on success/throw");
            Check(x.nextFloorRestartsRun==(path==2),"relay marker survives scope");
            x.HostFloor();Check(!x.nextFloorRestartsRun,"host floor clears marker");
        }
        a.RequestFoyerRestart();a.RequestFoyerRestart();
        GameManager.Instance=null;x.TickFoyerRestart();Check(x.entered==0&&x.pendingFoyerRestart,"missing manager defers");
        GameManager.Instance=gm;gm.IsLoadingLevel=true;x.TickFoyerRestart();Check(x.entered==0&&x.pendingFoyerRestart,"loading defers");
        gm.IsLoadingLevel=false;x.TickFoyerRestart();x.TickFoyerRestart();Check(x.entered==1&&!x.pendingFoyerRestart,"coalesced request consumed once");
        a.BeginNativeRestart();a.MarkRelayNextFloor();a.RequestFoyerRestart();x.HostFloor();
        Check(x.coordinatedRestart && x.pendingFoyerRestart && !x.nextFloorRestartsRun,"ordinary floor clears only relay marker");
        a.MarkRelayNextFloor();var s=x.foyerRestartState;x.relayAckWait.BeginAckWait();s.enteringFoyerRestart=s.recoveringIntoFoyer=true;
        s.foyerRestartSequence=s.appliedFoyerRestartSequence=7;s.foyerRestartPacket=new byte[1];s.foyerRestartRemaining=2;s.foyerRestartRetryAt=1f;
        x.ResetFoyerRestartSession();
        Check(x.coordinatedRestart && x.nextFloorRestartsRun && !x.pendingFoyerRestart,"session clears only foyer request");
        Check(!x.gunslingerRelayPending&&!s.enteringFoyerRestart&&!s.recoveringIntoFoyer && s.foyerRestartSequence==0 && s.appliedFoyerRestartSequence==0 && s.foyerRestartPacket==null && s.foyerRestartRemaining==0 && s.foyerRestartRetryAt==-1f,"session cleanup");
        a.RequestFoyerRestart();Check(!y.coordinatedRestart&&!y.nextFloorRestartsRun&&!y.pendingFoyerRestart,"second plugin isolated");
        return checks;
    }
}}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$checks=[EtgMultiplayer.W704Probe]::Run()
"PASS #2705 sources=$($files.Count) privateFields=3 readOnlyFacades=3 externalWrites=0 refOut=0 mutableEscapes=0 commandSites=13 nativeScopes=3 negativeControls=$negative runtimeChecks=$checks (C#5/CoreCLR, in memory)"
