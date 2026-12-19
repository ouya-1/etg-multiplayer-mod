#requires -Version 7
# #2766: audit every product source and run the actual relay/foyer transitions in memory.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public sealed class RelayAudit2766 {
    const string Flag="gunslingerRelayPending", Handle="relayAckWait", Core="GunslingerRelayPendingCore";
    const string Relay="Gameplay/ItemsAndOther/Weapons/EtgMultiplayerGunslingerRelay.cs", Coordinator="Gameplay/ItemsAndOther/Coop/EtgMultiplayerRestart.cs";
    const string Gate="Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerGate.cs";
    const string Boss="Gameplay/Combat/EtgMultiplayerBossFlagProgress.cs";
    static readonly CSharpParseOptions C5=new CSharpParseOptions(LanguageVersion.CSharp5);
    public int Fields, Handles, Facades, InsideWrites, BossReads, ResetDispatches;
    readonly List<string> calls=new List<string>();
    static void Need(bool v,string s){if(!v)throw new Exception(s);}
    static string Tokens(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    public void Scan(string file,string source) {
        var tree=CSharpSyntaxTree.ParseText(source,C5); var root=tree.GetRoot();
        if(file==Relay || file==Gate || file==Coordinator || file==Boss) Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"invalid syntax: "+file);
        foreach(var t in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(t.ToString()).Any(x=>x.ValueText==Flag || x.ValueText==Handle || x.ValueText=="EndAckWait"),"review inactive target: "+file);
        foreach(var token in root.DescendantTokens()) {
            string name=token.ValueText;
            // A call through the new port must not create an extra release path (or escape as a delegate).
            if(name=="EndAckWait" && token.Parent is IdentifierNameSyntax) {
                var ackAccess=token.Parent.Parent as MemberAccessExpressionSyntax;
                if(ackAccess==null || ackAccess.Expression.GetLastToken().ValueText!=Handle) {
                    var ackMethod=token.Parent.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                    Need(file==Coordinator && ackMethod!=null && ackMethod.Identifier.ValueText=="Reset" &&
                        ((TypeDeclarationSyntax)ackMethod.Parent).Identifier.ValueText=="FoyerRestartCoordinator" &&
                        ackMethod.Body.Statements.Count>0 && ackMethod.Body.Statements[0].Span.Contains(token.Span) &&
                        Tokens(ackMethod.Body.Statements[0])=="p.EndAckWait();","unexpected foyer ACK dispatch: "+file);
                    ResetDispatches++;
                }
            }
            if(name!=Flag && name!=Handle)continue;
            var node=token.Parent;
            var type=node.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            string owner=type==null?"":type.Identifier.ValueText;
            string at=file+":"+(token.GetLocation().GetLineSpan().StartLinePosition.Line+1);
            var variable=node as VariableDeclaratorSyntax;
            if(variable!=null) {
                var field=variable.Parent.Parent as FieldDeclarationSyntax;
                Need(field!=null,"unexpected local: "+at);
                if(name==Flag) {
                    Need(file==Relay && owner==Core && Tokens(field)=="privatebool"+Flag+";","outside/nonprivate storage: "+at);Fields++;
                } else {
                    Need(file==Relay && owner=="EtgMultiplayerPlugin" && Tokens(field)=="privatereadonly"+Core+Handle+"=new"+Core+"();","owner binding: "+at);Handles++;
                }
                continue;
            }
            var prop=node as PropertyDeclarationSyntax;
            if(prop!=null) {
                Need(file==Relay && owner=="EtgMultiplayerPlugin" && name==Flag && Tokens(prop)=="privatebool"+Flag+"{get{return"+Handle+".IsPending;}}","writable or unbound facade: "+at);Facades++; continue;
            }
            var id=node as IdentifierNameSyntax; Need(id!=null,"unexpected target: "+at);
            SyntaxNode access=id; var member=id.Parent as MemberAccessExpressionSyntax;
            if(member!=null && member.Name==id) access=member;
            while(access.Parent is ParenthesizedExpressionSyntax) access=access.Parent;
            var p=access.Parent;
            var arg=p as ArgumentSyntax;
            Need(!(arg!=null && arg.RefKindKeyword.RawKind!=0) && !(p is RefExpressionSyntax) && !p.IsKind(SyntaxKind.AddressOfExpression),"ref/out or address escape: "+at);
            if(name==Handle) {
                var use=p as MemberAccessExpressionSyntax;
                Need(use!=null && use.Expression==access,"owner escape: "+at);
                string cmd=use.Name.Identifier.ValueText;
                if(cmd=="IsPending")continue;
                var inv=use.Parent as InvocationExpressionSyntax;
                var method=node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                string caller=method==null?"":(method.ExplicitInterfaceSpecifier==null?"":Tokens(method.ExplicitInterfaceSpecifier))+method.Identifier.ValueText;
                string site=caller+"."+cmd;
                Need(owner=="EtgMultiplayerPlugin" && inv!=null && inv.Expression==use &&
                    ((file==Relay && (site=="QueueGunslingerRelay.BeginAckWait" || site=="TickGunslingerRelay.EndAckWait")) ||
                    (file==Gate && (site=="EnterFoyerRestart.EndAckWait" || site=="FoyerRestartCoordinator.IPort.EndAckWait.EndAckWait"))),"unexpected command: "+at);
                calls.Add(site);continue;
            }
            // Parentheses, qualified names, assignment operators and increment/decrement are lvalues.
            // Also handle a tuple target if later language-mode inputs are offered to this scanner.
            while(p is ArgumentSyntax && p.Parent is TupleExpressionSyntax) {access=p.Parent;p=access.Parent;while(p is ParenthesizedExpressionSyntax){access=p;p=p.Parent;}}
            var a=p as AssignmentExpressionSyntax;
            bool write=(a!=null && a.Left==access) || p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PostIncrementExpression) ||
                p.IsKind(SyntaxKind.PreDecrementExpression) || p.IsKind(SyntaxKind.PostDecrementExpression);
            if(write) {Need(file==Relay && owner==Core,"external write: "+at);InsideWrites++;}
            else if(file==Boss)BossReads++;
        }
    }
    public void Verify() {
        string[] sites={"QueueGunslingerRelay.BeginAckWait","TickGunslingerRelay.EndAckWait","TickGunslingerRelay.EndAckWait","EnterFoyerRestart.EndAckWait","FoyerRestartCoordinator.IPort.EndAckWait.EndAckWait"};
        Need(ResetDispatches==1,"missing or repeated reset port dispatch");
        Need(Fields==1 && Handles==1 && Facades==1 && InsideWrites==2 && BossReads==1,"incomplete storage/facade or missing boss reader");
        Need(calls.OrderBy(x=>x).SequenceEqual(sites.OrderBy(x=>x)),"incorrect relay command callers");
    }
}
'@

$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
$audit = [RelayAudit2766]::new()
foreach ($f in $files) { $audit.Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'), [IO.File]::ReadAllText($f.FullName)) }
$audit.Verify()
$negatives = @(
    @('p.gunslingerRelayPending = true;', 'external write:'),
    @('this.gunslingerRelayPending ^= true;', 'external write:'),
    @('p.gun\u0073lingerRelayPending = false;', 'external write:'),
    @('Take(ref (p.gunslingerRelayPending));', 'ref/out or address escape:'),
    @('Take(out p.@gunslingerRelayPending);', 'ref/out or address escape:'),
    @('var a = p.relayAckWait;', 'owner escape:'),
    @('p.relayAckWait.EndAckWait();', 'unexpected command:'),
    @('((FoyerRestartCoordinator.IPort)p).EndAckWait();', 'unexpected foyer ACK dispatch:'),
    @('System.Action f = ((FoyerRestartCoordinator.IPort)p).EndAckWait;', 'unexpected foyer ACK dispatch:')
)
foreach ($n in $negatives) {
    try { ([RelayAudit2766]::new()).Scan('Injected.cs',"class X { void F(){ $($n[0]) } }") }
    catch { if ($_.Exception.ToString().Contains($n[1])) { continue }; throw }
    throw "Negative control was accepted: $($n[0])"
}

$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Type-From([string]$path,[string]$name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $path)), $options)
    $hits = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1) { throw "$path expected exactly one $name" }; $hits[0]
}
function Member-From($type,[string]$name) {
    $hits = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
    if ($hits.Count -ne 1) { throw "Expected exactly one $name in $($type.Identifier)" }; $hits[0]
}
$relay = Type-From 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerGunslingerRelay.cs' 'EtgMultiplayerPlugin'
$gatePath = 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerGate.cs'
$foyer = Type-From $gatePath 'EtgMultiplayerPlugin'
$cadence = Type-From $gatePath 'FoyerGateDiagnosticCadenceCore'
$coordinator = Type-From 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerRestart.cs' 'FoyerRestartCoordinator'
$port = Member-From $coordinator 'IPort'
if ($coordinator.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or $coordinator.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $coordinator.Modifiers.ToString() -cne 'internal static' -or @($foyer.BaseList.Types | Where-Object { $_.Type.ToString() -ceq 'FoyerRestartCoordinator.IPort' }).Count -ne 1) {
    throw 'Expected the standalone coordinator and the plugin implementing its restart port'
}
$boss = Type-From 'Gameplay/Combat/EtgMultiplayerBossFlagProgress.cs' 'EtgMultiplayerPlugin'
$key = Type-From 'Networking/EtgMultiplayerProtocol.cs' 'WireSessionKey'
$flags = Type-From 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoordinatedRestartFlagsCore.cs' 'CoordinatedRestartFlagsCore'
$rules = Type-From 'Session/EtgMultiplayerDifficultyRules.cs' 'RunDifficultyRules'
$queue = Member-From $relay 'QueueGunslingerRelay'
# These fields have no callback between assignments; check commit order in the real syntax, not a stub.
$tail = @($queue.Body.Statements | Select-Object -Last 5 | ForEach-Object {
    $e=$_.Expression; if ($e -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]) { $e.Left.Name.Identifier.ValueText }
    else { $e.Expression.Name.Identifier.ValueText }
})
if (($tail -join ',') -cne 'RefreshBossFlagProgressRun,gunslingerRelayRun,gunslingerRelayDeadline,gunslingerRelayOptions,BeginAckWait') { throw "Queue publication order: $tail" }
$reset = Member-From $coordinator 'Reset'
if ($reset.Body.Statements[0].Expression.ToString() -cne 'p.EndAckWait()') { throw 'Pending must clear first during session reset' }
$resetBridge = Member-From $foyer 'ResetFoyerRestartSession'
$endBridge = Member-From $foyer 'EndAckWait'
if ($resetBridge.Body.Statements.Count -ne 1 -or $resetBridge.Body.Statements[0].Expression.ToString() -cne 'FoyerRestartCoordinator.Reset(foyerRestartState, this)' -or
    $endBridge.ExplicitInterfaceSpecifier.Name.ToString() -cne 'FoyerRestartCoordinator.IPort' -or $endBridge.Body.Statements.Count -ne 1 -or
    $endBridge.Body.Statements[0].Expression.ToString() -cne 'relayAckWait.EndAckWait()') { throw 'Incorrect foyer reset or ACK forwarding bridge' }
$freeze = @((Member-From $boss 'PublishBossFlagProgress').Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('gunslingerRelayPending') })
if ($freeze.Count -ne 1) { throw 'Missing production ACK freeze guard' }
$projected = @(
    foreach ($m in $relay.Members) { if ($m.Identifier.ValueText -cnotin 'InstallGunslingerRelayHooks','GunslingerRelayTranspiler') { $m.ToString() } }
    foreach ($n in 'foyerGateDiagnostics','foyerRestartState','restartFlags','EnterFoyerRestart') { (Member-From $foyer $n).ToString() }
    $resetBridge.ToString()
    $endBridge.ToString()
    foreach ($n in 'pendingGunslingerProgress','NormalLichParadoxProgress') { (Member-From $boss $n).ToString() }
) -join [Environment]::NewLine

# Observable stand-ins for the clock, native manager and unrelated gameplay services only.
# Queue, Tick, both foyer paths, the flag reader and both per-instance cores execute unmodified.
$model = @"
using System;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine { internal static class Time { internal static float unscaledTime; } }
namespace EtgMultiplayer {
$key
$flags
$cadence
internal static class FoyerRestartCoordinator {
    $(Member-From $coordinator 'State')
    internal interface IPort { $(Member-From $port 'EndAckWait') }
    $reset
}
struct RunDifficultyRules { $(Member-From $rules 'PresetId') $(Member-From $rules 'ChallengeMode') }
public struct QuickRestartOptions { public byte ChallengeMode; public int Token; }
enum GungeonFlags { GUNSLINGER_UNLOCKED, BOSSKILLED_LICH, GUNSLINGER_PAST_KILLED }
enum PlayableCharacters { Gunslinger }
class PlayerController { public PlayableCharacters characterIdentity; }
class GameObject { public T GetComponent<T>() where T:new(){return new T();} }
class GameStatsManager { public static GameStatsManager Instance=new GameStatsManager(); public bool GetFlag(GungeonFlags f){return false;} }
static class ResourceCache { public static object Acquire(string name){return new GameObject();} }
public class GameManager {
    public enum GameMode { NORMAL,SUPERBOSSRUSH }
    public static GameManager Instance; public static bool HasInstance { get{return Instance!=null;} }
    internal static GameObject LastUsedPlayerPrefab; internal GameObject PrimaryPlayer;
    internal bool IsLoadingLevel,IsFoyer,IsPaused; internal int TargetQuickRestartLevel=7,Restarts;
    internal GameMode CurrentGameMode=GameMode.SUPERBOSSRUSH; internal Action<QuickRestartOptions> Observe;
    public void QuickRestart(QuickRestartOptions o){Restarts++;if(Observe!=null)Observe(o);}
    public void QuickRestart(){QuickRestart(default(QuickRestartOptions));}
    public void ForceUnpause(){IsPaused=false;}
}
public partial class EtgMultiplayerPlugin : FoyerRestartCoordinator.IPort {
$projected
    void NoteProgress(uint eventId,byte kind,int flag) { $($freeze[0]) }
    static EtgMultiplayerPlugin Instance;
    bool IsClient, hosting=true, sessionStarted=true, failStart;
    Guid wireSessionId=Guid.NewGuid(); uint sessionEpoch=9;
    WireSessionKey bossFlagProgressRun; RunDifficultyRules lockedRunDifficultyRules;
    readonly List<string> events=new List<string>(); static int checks;
    static void Check(bool v,string label){if(!v)throw new Exception("W12-06: "+label);checks++;}
    static QuickRestartOptions O(int token){return new QuickRestartOptions{Token=token,ChallengeMode=2};}
    void Queue(int token){Instance=this;QueueGunslingerRelay(GameManager.Instance,O(token));}
    void Trace(string expected){Check(String.Join(",",events.ToArray())==expected,expected+" got "+String.Join(",",events.ToArray()));events.Clear();}
    void RefreshBossFlagProgressRun(){Check(!gunslingerRelayPending,"capture/refresh must see cleared pending");events.Add(gunslingerRelayStarting?"refresh":"capture");bossFlagProgressRun=new WireSessionKey(wireSessionId,sessionEpoch);}
    void ReleaseRecoveryProtection(){Check(!gunslingerRelayPending && !gunslingerRelayStarting,"clear before releasing protection");events.Add("release");}
    void ClearEnemies(){events.Add("enemies");}
    void ResetNpcContributions(){events.Add("npc");}
    void StartSession(bool fromRelay){
        Check(fromRelay && gunslingerRelayStarting && !gunslingerRelayPending,"starting guard differs from pending");
        Check(gunslingerRelayRules.PresetId==lockedRunDifficultyRules.PresetId && gunslingerRelayRules.ChallengeMode==gunslingerRelayOptions.ChallengeMode,"saved restart rules");
        events.Add("start");Queue(999);Check(!gunslingerRelayPending,"reentrant queue refused during start");
        if(failStart)throw new ApplicationException("start");
    }
    void RetireRunForFoyer(){Check(!gunslingerRelayPending,"clear before foyer teardown");events.Add("retire");}
    void LogBoth(string s){if(s.Contains("ACK timeout")){Check(gunslingerRelayPending,"deadline logged before consuming wait");events.Add("timeout");}}
    public static int Run2766() {
        var flags=BindingFlags.DeclaredOnly|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static|BindingFlags.Instance;
        Type core=typeof(GunslingerRelayPendingCore);
        var storage=core.GetFields(flags);Check(storage.Length==1 && storage[0].IsPrivate && !storage[0].IsStatic && storage[0].FieldType==typeof(bool),"one private instance bit");
        foreach(var method in core.GetMethods(flags))Check(!method.IsStatic && method.GetParameters().Length==0 && (method.ReturnType==typeof(void)||method.ReturnType==typeof(bool)),"no setter, mutable result or by-reference access");
        Check(typeof(EtgMultiplayerPlugin).GetProperty("gunslingerRelayPending",flags).GetSetMethod(true)==null,"read-only compatibility property");
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var gm=GameManager.Instance=new GameManager();
        Check(!a.gunslingerRelayPending && !b.gunslingerRelayPending && !ReferenceEquals(a.relayAckWait,b.relayAckWait),"default and separate owners");
        Instance=null; QueueGunslingerRelay(gm,O(1)); a.sessionStarted=false;a.Queue(2);a.sessionStarted=true;
        Check(gm.Restarts==2 && !a.gunslingerRelayPending,"offline fallback only");
        a.IsClient=true;a.Queue(3);a.IsClient=false;a.hosting=false;a.Queue(4);a.hosting=true;
        a.gunslingerRelayStarting=true;a.Queue(5);a.gunslingerRelayStarting=false;
        Check(!a.gunslingerRelayPending && gm.Restarts==2,"only idle host admits");a.Trace("");
        a.NoteProgress(70,2,0); UnityEngine.Time.unscaledTime=10f;a.Queue(11);
        Check(a.gunslingerRelayPending && !b.gunslingerRelayPending && a.gunslingerRelayRun.Equals(new WireSessionKey(a.wireSessionId,9)) &&
            a.gunslingerRelayDeadline==13f && a.gunslingerRelayOptions.Token==11,"run/time/options captured before pending");a.Trace("capture");
        a.NoteProgress(71,2,0);b.NoteProgress(80,2,0);Check(a.pendingGunslingerProgress.SetEquals(new uint[]{70}) && b.pendingGunslingerProgress.SetEquals(new uint[]{80}),"read-only boss wait set freezes only on queued instance");
        UnityEngine.Time.unscaledTime=11f;a.Queue(22);Check(a.gunslingerRelayOptions.Token==11 && a.gunslingerRelayDeadline==13f,"duplicate ignores replacement options/time");
        // A clear ACK may complete before the deadline. Native restart sees an already consumed wait.
        a.TickGunslingerRelay();Check(a.gunslingerRelayPending,"required ACK still outstanding");a.pendingGunslingerProgress.Remove(70);
        GameManager.Instance=null;a.TickGunslingerRelay();GameManager.Instance=gm;gm.IsLoadingLevel=true;a.TickGunslingerRelay();
        Check(a.gunslingerRelayPending && gm.Restarts==2,"manager absence/loading defer");gm.IsLoadingLevel=false;
        a.lockedRunDifficultyRules.PresetId=3;
        gm.Observe=delegate(QuickRestartOptions o){Check(!a.gunslingerRelayPending && !a.gunslingerRelayStarting && a.restartFlags.IsCoordinatingRestart &&
            gm.TargetQuickRestartLevel==-1 && gm.CurrentGameMode==GameManager.GameMode.NORMAL && o.Token==11,"native restart scope and saved options");a.events.Add("native");};
        a.TickGunslingerRelay();a.TickGunslingerRelay();a.Trace("release,enemies,npc,start,refresh,native");
        Check(!a.gunslingerRelayPending && gm.Restarts==3 && gm.TargetQuickRestartLevel==7 && !a.restartFlags.IsCoordinatingRestart && a.restartFlags.NextFloorRestartsRun,"consumed once; native state restored");gm.Observe=null;
        for(int reason=0;reason<5;reason++){
            var p=new EtgMultiplayerPlugin();p.Queue(31);p.Trace("capture");var saved=p.gunslingerRelayRun;
            if(reason==0)p.sessionStarted=false;else if(reason==1)p.IsClient=true;else if(reason==2)p.hosting=false;else if(reason==3)p.wireSessionId=Guid.NewGuid();else p.sessionEpoch++;
            p.TickGunslingerRelay();p.Trace("");Check(!p.gunslingerRelayPending && !p.gunslingerRelayStarting && gm.Restarts==3 && saved.Equals(p.gunslingerRelayRun),"invalid run clears without release/restart "+reason);
        }
        UnityEngine.Time.unscaledTime=40f; b.Queue(41);b.Trace("capture");UnityEngine.Time.unscaledTime=42.999f;b.TickGunslingerRelay();
        Check(b.gunslingerRelayPending && gm.Restarts==3,"strictly before deadline");UnityEngine.Time.unscaledTime=43f;
        gm.IsLoadingLevel=true;b.TickGunslingerRelay();Check(b.gunslingerRelayPending,"loading defers even at deadline");gm.IsLoadingLevel=false;
        b.TickGunslingerRelay();b.Trace("timeout,release,enemies,npc,start,refresh");Check(!b.gunslingerRelayPending && gm.Restarts==4,"timeout at equality");
        Check(!ReferenceEquals(a.foyerRestartState,b.foyerRestartState) && !ReferenceEquals(a.restartFlags,b.restartFlags),"per-instance foyer state and restart flags");
        a.Queue(51);a.gunslingerRelayStarting=true;a.foyerRestartState.enteringFoyerRestart=a.foyerRestartState.recoveringIntoFoyer=true;a.foyerRestartState.foyerRestartSequence=a.foyerRestartState.appliedFoyerRestartSequence=7;
        a.foyerRestartState.foyerRestartPacket=new byte[1];a.foyerRestartState.foyerRestartRemaining=4;a.foyerRestartState.foyerRestartRetryAt=20f;a.restartFlags.RequestFoyerRestart();b.Queue(52);
        a.ResetFoyerRestartSession();Check(!a.gunslingerRelayPending && a.gunslingerRelayStarting && b.gunslingerRelayPending,"foyer reset clears only own pending, not starting");
        Check(!a.foyerRestartState.enteringFoyerRestart && !a.foyerRestartState.recoveringIntoFoyer && !a.restartFlags.FoyerRestartPending && a.foyerRestartState.foyerRestartSequence==0 && a.foyerRestartState.appliedFoyerRestartSequence==0 && a.foyerRestartState.foyerRestartPacket==null && a.foyerRestartState.foyerRestartRemaining==0 && a.foyerRestartState.foyerRestartRetryAt==-1f,"foyer session reset");a.gunslingerRelayStarting=false;
        b.Trace("capture");GameManager.Instance=null;b.EnterFoyerRestart();Check(b.gunslingerRelayPending,"no foyer manager: no early clear");GameManager.Instance=gm;
        b.gunslingerRelayStarting=true;gm.IsFoyer=true;gm.IsPaused=true;b.EnterFoyerRestart();b.Trace("retire");
        Check(!b.gunslingerRelayPending && b.gunslingerRelayStarting && gm.Restarts==4 && !gm.IsPaused,"reuse existing foyer; independent starting guard");b.gunslingerRelayStarting=false;
        gm.IsFoyer=false;b.Queue(53);gm.Observe=delegate(QuickRestartOptions o){Check(!b.gunslingerRelayPending && b.restartFlags.IsCoordinatingRestart && gm.TargetQuickRestartLevel==0,"native foyer sees no pending");};
        b.EnterFoyerRestart();b.Trace("capture,retire");Check(gm.Restarts==5 && gm.TargetQuickRestartLevel==7 && !b.restartFlags.IsCoordinatingRestart,"native foyer restoration");gm.Observe=null;
        for(int fault=0;fault<2;fault++){
            var p=new EtgMultiplayerPlugin();p.Queue(61);p.failStart=fault==0;int before=gm.Restarts;
            gm.Observe=delegate(QuickRestartOptions o){throw new ApplicationException("native");};string thrown="";
            try{p.TickGunslingerRelay();}catch(ApplicationException e){thrown=e.Message;}
            Check(thrown==(fault==0?"start":"native") && gm.Restarts==before+fault && !p.gunslingerRelayStarting && !p.gunslingerRelayPending &&
                !p.restartFlags.IsCoordinatingRestart && gm.TargetQuickRestartLevel==7,"try/finally restores on "+thrown);
        }
        return checks;
    }
} }
"@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run2766()
"T3-P2-W12-06 PASS src=$($files.Count) pluginFlagFields=0 coreFields=$($audit.Fields) coreWrites=$($audit.InsideWrites) externalWrites=0 ref/out=0 mutableEscapes=0 bossReads=$($audit.BossReads) commands=1+4 negatives=$($negatives.Count) runtimeChecks=$count (offline C#5, in memory)"
