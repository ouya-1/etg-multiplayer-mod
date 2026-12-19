#requires -Version 7.0
# Offline C#5: project the actual row/identity adapter, ranking and cache into memory.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
function Read-Tree([string]$relative) {
    $path = Join-Path $PSScriptRoot "../../../$relative"
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $opts)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "C#5 parse: $relative" }
    $tree.GetRoot()
}
function Member($type,[string]$name) {
    $found = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($found.Count -ne 1) { throw "Expected one $name, found $($found.Count)" }
    $found[0]
}
function Flat($n) { $n.DescendantTokens().Text -join '' }
function Require($n,[string[]]$parts) {
    $code=Flat $n
    foreach($part in $parts) { if(!$code.Contains($part)) { throw "Missing production wiring: $part" } }
}
$root=Read-Tree 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerTeamSettlement.cs'
$ns=$root.Members[0]; $render=Member $ns TeamSettlementRenderer
if ($ns.Members.Count -ne 1 -or $ns.Name.ToString() -cne 'EtgMultiplayer' -or ($render.Modifiers.Text -join ' ') -cne 'internal sealed') {throw 'renderer boundary'}
$score=Member (Read-Tree 'src/Gameplay/Combat/EtgMultiplayerDeathSummaryRegistry.cs').Members[0] EtgMultiplayerPlugin
$display=Member (Read-Tree 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerScoreboard.cs').Members[0] SettlementScoreboard
$port=Member $score TeamPage; $page=Member $render IPage
Require (Member $score DrawTeamSettlement) 'if(view!=null)settlementDisplay.DrawTeam(scoreboardState.teamRenderer,newTeamPage(this,view));'
Require (Member $display DrawTeam) 'renderer.DrawTeamSettlement(page);'
Require (Member $score ScoreboardState) 'internalreadonlyTeamSettlementRendererteamRenderer=newTeamSettlementRenderer();'
Require (Member $render DrawTeamSettlement) @('if(TeamSettlementParticipant(view,view.RowAt(i)))count++;','ComputeSettlementBest(view,count);','if(!TeamSettlementParticipant(view,row))continue;DrawSettlementPlayerCard(view,row,','view.CardDrawn();')
Require (Member $render DrawSettlementPlayerCard) 'boolbest=n<row.NumberCount&&IsBest(n,row.Number(n));'
$cs = @('using System; using System.Collections.Generic; namespace EtgMultiplayer { internal sealed class TeamSettlementRenderer {')
$cs += (Member $render IRow).ToString()
$cs += 'internal interface IPage {'
foreach($n in 'RowCount','RowAt','Identity') { $cs += (Member $page $n).ToString() }
$cs += '}'
foreach($n in 'SettlementHighlightStat','settlementBest','TeamSettlementParticipant','ComputeSettlementBest','IsBest') { $cs += (Member $render $n).ToString() }
$cs += @'
    internal bool Included<T>(T page, IRow row) where T:IPage { return TeamSettlementParticipant(page,row); }
    internal void Measure<T>(T page,int count) where T:IPage { ComputeSettlementBest(page,count); }
    internal bool Highlight(int slot, double value) { return IsBest(slot,value); }
}
public partial class EtgMultiplayerPlugin {
'@
$cs += (Member $score SettlementViewRow).ToString()
$cs += (Member $score RowStatsOf).ToString()
$cs += 'private struct TeamPage : TeamSettlementRenderer.IPage {'
foreach($n in 'game','view','TeamPage','RowCount','RowAt','Identity') { $cs += (Member $port $n).ToString() }
$cs += @'
}
    sealed class SettlementViewModel { public readonly List<SettlementViewRow> rows = new List<SettlementViewRow>(); }
    sealed class PlayerRunStats { public Guid participantId; }
    readonly Dictionary<int,PlayerRunStats> settlementStats=new Dictionary<int,PlayerRunStats>(),runStats=new Dictionary<int,PlayerRunStats>();
    bool settlementFinalized;
    static int checks;
    static void Check(bool ok,string label) { if(!ok) throw new Exception(label); ++checks; }
    static SettlementViewRow Row(int slot,bool present,params double[] values) {
        var row=new SettlementViewRow{slot=slot,present=present}; row.statNumbers.AddRange(values); return row;
    }
    public static string RunW902() {
        var game=new EtgMultiplayerPlugin(); game.settlementFinalized=true;
        var model=new SettlementViewModel(); var p=new TeamPage(game,model);
        var a=Row(0,true,11,5,4,7,2,1); var b=Row(1,false,11,80,8,7,90,0);
        var empty=Row(2,false,999,999,999,999,999,999); var absent=Row(3,false);
        model.rows.Add(a); model.rows.Add(b); model.rows.Add(empty); model.rows.Add(absent); model.rows.Add(null);
        game.settlementStats[1]=new PlayerRunStats{participantId=Guid.NewGuid()};
        game.settlementStats[2]=new PlayerRunStats{participantId=Guid.Empty};
        game.runStats[2]=new PlayerRunStats{participantId=Guid.NewGuid()};
        var x=new TeamSettlementRenderer(); var y=new TeamSettlementRenderer();
        Check(x.Included(p,a),"present with empty identity"); Check(x.Included(p,b),"occupied offline");
        Check(!x.Included(p,empty),"reserved empty; ignore live identity while frozen");
        Check(!x.Included(p,absent) && !x.Included(p,null),"missing stats and null row");
        x.Measure(p,2);
        Check(x.Highlight(0,a.statNumbers[0]) && x.Highlight(0,b.statNumbers[0]),"tie: damage");
        Check(x.Highlight(3,a.statNumbers[3]) && x.Highlight(3,b.statNumbers[3]),"tie: kills");
        Check(!x.Highlight(1,80) && !x.Highlight(4,90),"damage taken and downs excluded");
        Check(x.Highlight(2,8) && !x.Highlight(2,4),"boss damage, empty outlier excluded");
        Check(x.Highlight(5,1) && !x.Highlight(5,0),"revives");
        var other=new SettlementViewModel(); other.rows.Add(Row(0,true,20,1,double.NaN,0,1,-1)); other.rows.Add(Row(1,true,3,2,0,-2,9,0));
        y.Measure(new TeamPage(game,other),2);
        Check(y.Highlight(0,20) && !y.Highlight(0,11) && x.Highlight(0,11),"separate owners");
        Check(!y.Highlight(2,0) && !y.Highlight(3,0) && !y.Highlight(5,0),"nonpositive and unknown");
        x.Measure(p,1); for(int n=0;n<6;n++) Check(!x.Highlight(n,999),"reset/single "+n);
        Check(y.Highlight(0,20),"one reset does not clear another");
        game.settlementFinalized=false;
        Check(x.Included(p,empty) && !x.Included(p,b),"live identity only before freeze");
        return "PASS W9-02: "+checks+" C#5 runtime checks; actual adapter + ranking, no IMGUI or game run";
    }
} }
'@
Add-Type -TypeDefinition ($cs -join "`n") -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunW902()
