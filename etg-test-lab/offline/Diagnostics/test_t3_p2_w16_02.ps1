# W16-02: audit the worktree, then execute the real gate and caller projections in memory.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$life = 'Session/EtgMultiplayerLifecycle.cs'
$duel = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerResultExit.cs'
$seq = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs'
$rules = 'Session/EtgMultiplayerSettlementFlowRules.cs'
$name = 'victorySettlementRequested'
$gate = 'victorySettlementGate'
$core = 'VictorySettlementRequestGateCore'
$roots = @{}; $defs = @{}; $ops = @{}; $reads = @{}
function Need($ok, $why) { if (!$ok) { throw $why } }
function Tokens($n) { ($n.DescendantTokens() | ForEach-Object Text) -join '' }
function TypeOwner($n) {
    while ($null -ne $n -and $n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $n=$n.Parent }
    if ($null -ne $n) { $n.Identifier.ValueText }
}
function Audit($tree, [string]$path) {
    $root=$tree.GetRoot()
    foreach ($q in $root.DescendantTrivia()) {
        if ($q.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) {
            foreach ($t in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($q.ToString())) {
                Need ($t.ValueText -cnotin @($name,$gate,$core)) "unaudited disabled reference in $path"
            }
        }
    }
    foreach ($t in $root.DescendantTokens()) {
        $id=$t.ValueText
        if ($id -cnotin @($name,$gate,$core)) {continue}
        $n=$t.Parent; $parent=$n.Parent; $owner=TypeOwner $n
        if ($id -ceq $core) {
            if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) {
                Need ($path -ceq $life -and (TypeOwner $parent) -ceq 'EtgMultiplayerPlugin' -and !$defs.ContainsKey('core')) 'duplicate/wrong gate class'
                $defs.core=$n
            } else {
                $f=$n
                while ($null -ne $f -and $f -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $f=$f.Parent }
                Need ($path -ceq $life -and (Tokens $f) -ceq "privatereadonly$core$gate=new$core();") 'alternate owner construction/escape'
            }
            continue
        }
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
            $f=$n.Parent.Parent
            if ($id -ceq $name) {
                Need ($path -ceq $life -and $owner -ceq $core -and (Tokens $f) -ceq "privatebool$name;" -and !$defs.ContainsKey('backing')) 'not exactly one private instance field'
                $defs.backing=$f
            } else {
                Need ($path -ceq $life -and $owner -ceq 'EtgMultiplayerPlugin' -and (Tokens $f) -ceq "privatereadonly$core$gate=new$core();" -and !$defs.ContainsKey('owner')) 'not a readonly per-instance owner'
                $defs.owner=$f
            }
            continue
        }
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
            Need ($path -ceq $life -and $id -ceq $name -and $owner -ceq 'EtgMultiplayerPlugin' -and (Tokens $n) -ceq "privatebool$name{get{return$gate.Requested;}}" -and !$defs.ContainsKey('getter')) 'facade must be getter-only'
            $defs.getter=$n; continue
        }
        if ($id -ceq $gate) {
            Need ($parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $parent.Expression -eq $n) "gate alias/ref/out in $path"
            $op=$parent.Name.Identifier.ValueText
            if ($op -ceq 'Requested') {
                Need ($path -ceq $life -and $parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]) "unexpected gate read in $path"
            } else {
                Need ($parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $op -cin @('TryRequest','ResetForNextSettlement')) "direct gate access/escape in $path"
                $key="$path/$op"; $ops[$key]=1+[int]$ops[$key]
            }
            continue
        }
        $inside=$path -ceq $life -and $owner -ceq $core
        for ($p=$n.Parent;$null -ne $p -and $p -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax];$p=$p.Parent) {
            if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.RefKindKeyword.RawKind -ne 0) {throw "ref/out escape: $path"}
            if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left.Span.Contains($n.Span)) { Need $inside "external assignment: $path" }
            if (($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.PrefixUnaryExpressionSyntax] -or $p -is [Microsoft.CodeAnalysis.CSharp.Syntax.PostfixUnaryExpressionSyntax]) -and $p.OperatorToken.Text -cin @('++','--','&')) {Need $inside "external mutation/address: $path"}
        }
        if (!$inside) { $reads[$path]=1+[int]$reads[$path] }
    }
}
$files=@(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($f in $files) {
    $s=[IO.File]::ReadAllText($f.FullName)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    $path=[IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    if ($path -ceq $rules) { $roots[$path]=$tree.GetRoot() }
    if (!$s.Contains($name) -and !$s.Contains($gate) -and !$s.Contains($core) -and !$s.Contains('\u') -and !$s.Contains('\U')) { continue }
    Need (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count -eq 0) "parse failure: $path"
    Audit $tree $path
    if ($path -cin @($life,$duel,$seq)) { $roots[$path]=$tree.GetRoot() }
}
Need ($defs.Count -eq 4 -and $ops.Count -eq 4) 'gate definition/command inventory'
foreach ($k in @("$life/TryRequest","$duel/TryRequest","$life/ResetForNextSettlement","$seq/ResetForNextSettlement")) {Need ($ops[$k] -eq 1) "missing/extra command $k"}
$readerFiles=@($reads.Keys | Where-Object {$_ -cne $life})
$expected=@('BossAssembly','PastScene','DeathSummaryRegistry','ResultRestart','ConvictDeathReplay','GuideDeathReplay')
$externalReads=0
foreach ($r in $expected) {
    $matches=@($readerFiles | Where-Object { $_.EndsWith("/EtgMultiplayer$r.cs") })
    Need ($matches.Count -eq 1) "missing reader $r"
    $externalReads += $reads[$matches[0]]
}
Need ($readerFiles.Count -eq 6 -and $externalReads -eq 10) 'external reader inventory'
$bad=@('victorySettlementRequested = true;', 'this.victorySettlementRequested |= false;', 'F(ref victorySettlementRequested);','F(out other.victorySettlementRequested);','var leaked = victorySettlementGate;')
foreach ($b in $bad) {
    $caught=$false
    try { Audit ([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Other{void Bad(){ $b }}",$opts)) 'Other.cs' } catch { $caught=$true }
    Need $caught "negative accepted: $b"
}

function Method($path,$id) {
    $m=@($roots[$path].DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $id})
    Need ($m.Count -eq 1) "missing/ambiguous $id"; $m[0]
}
# Copy adjacent real statements, not a hand-written equivalent of either reset.
function Slice($method,[string[]]$parts) {
    $first=@($method.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and (Tokens $_) -ceq $parts[0]})
    Need ($first.Count -eq 1) "reset start: $($parts[0])"
    $stmts=$first[0].Parent.Statements; $i=$stmts.IndexOf($first[0])
    $out=for ($j=0;$j -lt $parts.Count;$j++) {
        $st=$stmts[$i+$j]; Need ((Tokens $st) -ceq $parts[$j]) "reset order: $($parts[$j])"; $st.ToString()
    }
    $out -join [Environment]::NewLine
}
$request=Method $life 'RequestVictorySettlement'; $apply=Method $duel 'ApplyClientCoopPastDuelSettlement'
$rule=Method $rules 'ShouldApplyClientCoopPastDuelSettlement'
$next=Slice (Method $seq 'AdvanceToNextQueuedPastCR') @('ClearPastScene();','ClearBossDeathView();','ClearCoopPastDuel();','victorySettlementGate.ResetForNextSettlement();','settlementDisplay.BeginNextPast();')
$session=Slice (Method $life 'ResetCoopSession') @('gameOverRequested=false;','victorySettlementGate.ResetForNextSettlement();','coopLifeReplication.EndSettlementKneel();')

$interactionFile=Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopRecoveryInteractionCore.cs'
$interaction=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($interactionFile),$opts).GetRoot().Members[0].Members[0].ToString()
$fixture=@"
using System;
using System.Collections.Generic;
public class W1602 {
    $($defs.core.ToString())
    $($defs.owner.ToString())
    $($defs.getter.ToString())
    $($request.ToString())
    $($apply.ToString())
    static class SettlementFlowRules { $($rule.ToString()) }
    void Next() { $next }
    void ResetSession() { $session }

    readonly List<string> events=new List<string>();
    $interaction
    readonly CoopRecoveryInteractionCore coopRecoveryInteraction = new CoopRecoveryInteractionCore();
    bool panelOpen { get {return coopRecoveryInteraction.PanelOpen;} set {if(value)coopRecoveryInteraction.OpenNetworkPanel();else coopRecoveryInteraction.CloseNetworkPanel();} }
    bool IsClient, settlementPending, settlementFinalized, gameOver;
    byte settlementReason; string failAt;
    const string CoopResultsInput="results";
    W1602 settlementDisplay {get{return this;}} W1602 deathSummaryOpening {get{return this;}}
    W1602 coopLifeReplication {get{return this;}}
    bool gameOverRequested {set {gameOver=value; E("gameOverCleared");}}
    class GameManager {
        public static bool HasInstance {get{return false;}} public static GameManager Instance {get{return null;}}
        public GameManager PrimaryPlayer {get{return this;}} public void ClearInputOverride(string s){} public void PauseRaw(bool b){}
    }
    void E(string op) {
        events.Add(op + (victorySettlementRequested ? "+" : "-"));
        if(op==failAt) throw new InvalidOperationException(op);
    }
    void SelectResultPage(bool custom) {E(custom?"custom":"native");}
    void Victory(byte reason,bool native){E("report");} void ClientDuel(){E("duelReport");}
    void ReleaseNativePage(){E("release");} void OnCustomVictorySettlementCleanup(){E("cleanup");}
    void CaptureSettlementPortraits(){E("portraits");} void CaptureRuntimeWeaponIcons(){E("icons");}
    void FreezeLocalRunControls(){E("freeze");} void BeginSettlement(byte r){E("begin");}
    void AwaitHostPacket(){E("await");} void LogBoth(string s){if(s.Contains("failed:"))E("caught");}
    void ClearPastScene(){E("scene");} void ClearBossDeathView(){E("boss");} void ClearCoopPastDuel(){E("duel");}
    void BeginNextPast(){E("next");} void EndSettlementKneel(){Check(!gameOver,"gameOver order");E("kneel");}
    static int checks;
    static void Check(bool condition,string msg){if(!condition)throw new Exception(msg);++checks;}
    void Trace(string expected){
        string actual=String.Join(" ",events.ToArray()); Check(actual==expected,"expected ["+expected+"] got ["+actual+"]");events.Clear();
    }
    public static int Run(){
        var a=new W1602(); var b=new W1602();
        Check(!a.victorySettlementRequested && !b.victorySettlementRequested && !Object.ReferenceEquals(a.victorySettlementGate,b.victorySettlementGate),"per instance default");
        var bits=new bool[]{false,true};
        foreach(bool pending in bits) foreach(bool final in bits) foreach(bool native in bits)
        foreach(bool client in bits) foreach(byte reason in new byte[]{2,3}){
            var p=new W1602();p.settlementPending=pending;p.settlementFinalized=final;p.IsClient=client;p.panelOpen=true;
            p.RequestVictorySettlement(reason,native);
            bool placeholder=client && reason==2 && !native && pending && !final;
            bool started=(pending||final) && !placeholder, accepted=!started||native, custom=reason==3||!native;
            Check(p.victorySettlementRequested==accepted && p.panelOpen!=accepted,
                "admission client="+client+" pending="+pending+" final="+final+" native="+native+" reason="+reason);
            string path=(custom?"custom+":"native+")+" report+"+(custom?" cleanup+ portraits+ icons+ freeze+":"");
            p.Trace(accepted?path+(started?"":client?" await+":" begin+"):"");
            p.RequestVictorySettlement(reason,native);
            p.Trace("");
            p.RequestVictorySettlement(2,true);
            p.Trace(accepted?"":"native+ report+");
        }
        a.IsClient=true;a.settlementReason=1;a.ApplyClientCoopPastDuelSettlement();a.Trace("");
        a.settlementReason=2;a.ApplyClientCoopPastDuelSettlement();a.Trace("");
        a.IsClient=false;a.settlementReason=3;a.ApplyClientCoopPastDuelSettlement();a.Trace("");
        a.IsClient=true;a.settlementFinalized=true;a.ApplyClientCoopPastDuelSettlement();
        a.Trace("release- duelReport- portraits+ icons+ freeze+");
        a.ApplyClientCoopPastDuelSettlement();a.Trace("release+ duelReport+");
        a.RequestVictorySettlement(2,true);a.Trace("");Check(!b.victorySettlementRequested,"other unchanged");
        b.RequestVictorySettlement();b.Trace("custom+ report+ cleanup+ portraits+ icons+ freeze+ begin+");
        a.Next();a.Trace("scene+ boss+ duel+ next-");Check(!a.victorySettlementRequested && b.victorySettlementRequested,"next reset isolation");
        b.gameOver=true;b.ResetSession();b.Trace("gameOverCleared+ kneel-");Check(!b.victorySettlementRequested,"session reset");
        a.failAt="custom";a.settlementFinalized=false;
        bool threw=false;try{a.RequestVictorySettlement();}catch(InvalidOperationException){threw=true;}
        Check(threw && a.victorySettlementRequested,"page exception must retain claim");a.Trace("custom+");
        a.RequestVictorySettlement();a.Trace("");a.failAt=null;a.ResetSession();a.Trace("gameOverCleared+ kneel-");
        a.failAt="portraits";a.RequestVictorySettlement();a.Trace("custom+ report+ cleanup+ portraits+ caught+");
        a.RequestVictorySettlement();a.Trace("");a.ApplyClientCoopPastDuelSettlement();a.Trace("release+ duelReport+");
        a.Next();a.Trace("scene+ boss+ duel+ next-");
        a.ApplyClientCoopPastDuelSettlement();a.Trace("release- duelReport- portraits+ caught+");
        a.ApplyClientCoopPastDuelSettlement();a.Trace("release+ duelReport+");
        return checks;
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$n=[W1602]::Run()
"PASS W16-02 src=$($files.Count) privateFields=1 externalWrites=0 refOut=0 mutableEscapes=0 readonlyFiles=6 readonlySites=$externalReads commandSites=4 negative=$($bad.Count) C#5/in-memory checks=$n"
