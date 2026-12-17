# W15-02: scan production syntax, never run the game or write build output.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$death = 'Gameplay/Combat/EtgMultiplayerDeathSummary.cs'
$life = 'Session/EtgMultiplayerLifecycle.cs'
$exitFile = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerResultExit.cs'
$log = 'Runtime/EtgMultiplayerModLoggingShutdown.cs'
$names = @('deathSummaryOpenReport','deathSummaryOpening','DeathSummaryOpenReportCore')
$owners = @{'ForceLocalPlayerDownForSettlement'=$death; 'KillLocalPlayerForDeathPage'=$death; 'RequestVictorySettlement'=$life; 'RequestCoopGameOver'=$life; 'ApplyClientCoopPastDuelSettlement'=$exitFile}
$calls = @{'DowningNoPlayer'='ForceLocalPlayerDownForSettlement';'DowningCompleted'='ForceLocalPlayerDownForSettlement';'DowningFailed'='ForceLocalPlayerDownForSettlement';'NativeNoPlayer'='KillLocalPlayerForDeathPage';'NativeMethodMissing'='KillLocalPlayerForDeathPage';'NativeDieCompleted'='KillLocalPlayerForDeathPage';'NativeDieFailed'='KillLocalPlayerForDeathPage';'Victory'='RequestVictorySettlement';'GameOver'='RequestCoopGameOver';'ClientDuel'='ApplyClientCoopPastDuelSettlement'}
function Need($ok,[string]$why) { if (!$ok) { throw $why } }
function Tok($node) { return (($node.DescendantTokens() | ForEach-Object Text) -join '') }
function Anc($node,[type]$type) { while ($null -ne $node -and $node -isnot $type) { $node=$node.Parent }; return $node }
function Ordered($node,[string[]]$parts) {
    $s=Tok $node; $at=0
    foreach ($part in $parts) { $at=$s.IndexOf($part,$at,[StringComparison]::Ordinal); Need ($at -ge 0) "missing/out of order in $($node.Identifier): $part"; $at+=$part.Length }
}
$methodT=[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
$classT=[Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]
$fieldT=[Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
$propT=[Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]
$seen=@{}; $methods=@{}; $nodes=@{}; $reader=0
function Audit($r,[string]$path) {
    foreach ($v in $r.DescendantTrivia()) {
        if ($v.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) { continue }
        foreach ($t in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($v.ToString())) { Need ($names -cnotcontains $t.ValueText) "hidden site in $path" }
    }
    foreach ($t in $r.DescendantTokens()) {
        if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -or $names -cnotcontains $t.ValueText) { continue }
        $n=$t.Parent; $name=$t.ValueText
        if ($name -ceq 'deathSummaryOpenReport') {
            if ($path -ceq $death -and $n -is $propT -and (Tok $n) -ceq 'privatestringdeathSummaryOpenReport{get{returndeathSummaryOpening.Report;}}') { $nodes['getter']=$n; continue }
            Need ($path -ceq $log -and $n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and (Tok $n.Parent) -ceq $name -and $n.Parent.Parent.Parent.Expression.Name.Identifier.ValueText -ceq 'Append') "external legacy access/write/ref/out in $path"
            $script:reader++; continue
        }
        $f=Anc $n $fieldT
        if ($path -ceq $death -and $null -ne $f -and (Tok $f) -ceq 'privatereadonlyDeathSummaryOpenReportCoredeathSummaryOpening=newDeathSummaryOpenReportCore();') { $nodes['field']=$f; continue }
        if ($name -ceq 'DeathSummaryOpenReportCore') {
            Need ($path -ceq $death -and $n -is $classT -and $n.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and (($n.Modifiers | ForEach-Object Text) -join ' ') -ceq 'private sealed') "unexpected Core construction/type escape in $path"
            $nodes['core']=$n; continue
        }
        $prop=Anc $n $propT
        if ($path -ceq $death -and $null -ne $prop -and (Tok $prop) -ceq 'privatestringdeathSummaryOpenReport{get{returndeathSummaryOpening.Report;}}') {continue}
        $m=Anc $n $methodT; $ma=$n.Parent
        Need ($null -ne $m -and $ma -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $ma.Expression -eq $n -and $ma.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $ma.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) "owner write/ref/out/alias or direct backing access in $path"
        $op=$ma.Name.Identifier.ValueText; $method=$m.Identifier.ValueText
        Need ($calls.ContainsKey($op) -and $calls[$op] -ceq $method -and $owners[$method] -ceq $path) "unexpected event $op in $path/$method"
        $seen[$op]=1+[int]$seen[$op]; $methods[$method]=$m
    }
}
$files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
foreach ($f in $files) {
    $s=[IO.File]::ReadAllText($f.FullName)
    $tr=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)
    if (!$s.Contains('deathSummaryOpen') -and !$s.Contains('DeathSummaryOpen') -and !$s.Contains('\u') -and !$s.Contains('\U')) {continue}
    $path=[IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    Need (@($tr.GetDiagnostics() | Where-Object Severity -eq Error).Count -eq 0) "parse error: $path"
    Audit $tr.GetRoot() $path
}
Need ($nodes.Count -eq 3 -and $reader -eq 1 -and $methods.Count -eq 5 -and $seen.Count -eq 10) 'owner / logger / writer-site inventory'
foreach ($op in $calls.Keys) { Need ($seen[$op] -eq 1) "duplicate/reassigned $op" }
$bad=@('deathSummaryOpenReport="x";','Use(ref deathSummaryOpenReport);','Use(out deathSummaryOpenReport);','deathSummaryOpening.report="x";','var leak=deathSummaryOpening;','deathSummaryOpening.GameOver();')
foreach ($b in $bad) { $caught=$false; try { Audit ([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Other{void Bad(){ $b }}",$opts)).GetRoot() 'Wrong.cs' } catch { $caught=$true }; Need $caught "negative accepted: $b" }

Ordered $methods.ForceLocalPlayerDownForSettlement @('try{','if(player==null||player.healthHaver==null){deathSummaryOpening.DowningNoPlayer();returnfalse;}','ForceSetCurrentHealth(0f);','Armor=0f;','coopLifeReplication.BeginSettlementKneel();','ApplyLocalDowning(player,true);','coopLifeReplication.EndSettlementKneel();','deathSummaryOpening.DowningCompleted(localDowned);returnlocalDowned;','catch(Exceptionex){coopLifeReplication.EndSettlementKneel();deathSummaryOpening.DowningFailed(ex);LogBoth(')
Ordered $methods.KillLocalPlayerForDeathPage @('try{','if(gm==null||gm.PrimaryPlayer==null){deathSummaryOpening.NativeNoPlayer();returnfalse;}','ForceSetCurrentHealth(0f);','Armor=0f;','GetMethod("Die",BindingFlags.Instance|BindingFlags.NonPublic);','if(die==null){deathSummaryOpening.NativeMethodMissing();returnfalse;}','die.Invoke(player,newobject[]{Vector2.zero});deathSummaryOpening.NativeDieCompleted();returntrue;','catch(Exceptionex){Exceptioncause=exisTargetInvocationException&&ex.InnerException!=null?ex.InnerException:ex;deathSummaryOpening.NativeDieFailed(ex,cause);LogBoth(')
Ordered $methods.RequestVictorySettlement @('if(victorySettlementRequested)return;','if(settlementStarted&&!nativeVictoryPage)return;','victorySettlementRequested=true;','boolcustomPage=reason==3||!nativeVictoryPage;','settlementDisplay.SelectResultPage(customPage);panelOpen=false;deathSummaryOpening.Victory(reason,nativeVictoryPage);try{','if(customPage){','if(settlementStarted)return;','BeginSettlement(reason);')
Ordered $methods.RequestCoopGameOver @('if(gameOverRequested)return;','if(IsClient){','TryBeginHeroSacrifice()','TryBeginTeamClone()','TryBeginGunSoulReset()','AbortSequentialPastQueue("team-wipe");','gameOverRequested=true;','settlementDisplay.SelectResultPage(true);panelOpen=false;if(personalPauseActive)HandoffPersonalPause();deathSummaryOpening.GameOver();if(!IsClient)BeginSettlement(1);try{')
Ordered $methods.ApplyClientCoopPastDuelSettlement @('if(!SettlementFlowRules.ShouldApplyClientCoopPastDuelSettlement(IsClient,settlementReason))return;settlementDisplay.ReleaseNativePage();deathSummaryOpening.ClientDuel();if(victorySettlementRequested)return;victorySettlementRequested=true;try{')
$core=$nodes.core
Need ($core.Members.Count -eq 12) 'extra field/reset/escape on Core'
foreach($member in $core.Members) {
    if($member -is $fieldT){Need ((Tok $member) -ceq 'privatestringreport="custom";') 'private default';continue}
    if($member -is $propT){Need ((Tok $member) -ceq 'internalstringReport{get{returnreport;}}') 'readonly report';continue}
    Need ($member -is $methodT -and $calls.ContainsKey($member.Identifier.ValueText) -and $member.ReturnType.ToString() -ceq 'void' -and $member.Body.Statements.Count -eq 1 -and (Tok $member.Body).StartsWith('{report=')) 'report only; no alternate storage, control, or reset'
}
$projection=@"
using System;
using System.Reflection;
public class W1502 {
    $($core.ToString())
    $($nodes.field.ToString())
    $($nodes.getter.ToString())
    static int n;
    static void Eq(string actual,string expected) { if(actual!=expected)throw new Exception(expected+" <> "+actual); ++n; }
    public static int Run() {
       var a=new W1502(); var b=new W1502(); var c=a.deathSummaryOpening;
       if(Object.ReferenceEquals(c,b.deathSummaryOpening)) throw new Exception("shared core");
       Eq(a.deathSummaryOpenReport,"custom"); Eq(b.deathSummaryOpenReport,"custom");
       c.DowningNoPlayer();Eq(a.deathSummaryOpenReport,"custom-no-player");
       c.DowningCompleted(false);Eq(a.deathSummaryOpenReport,"custom-not-downed");
       c.DowningCompleted(true);Eq(a.deathSummaryOpenReport,"custom");
       var inner=new InvalidOperationException("cause"); c.DowningFailed(inner);Eq(a.deathSummaryOpenReport,"custom-failed: InvalidOperationException");
       c.NativeNoPlayer();Eq(a.deathSummaryOpenReport,"no-player");
       c.NativeMethodMissing();Eq(a.deathSummaryOpenReport,"no-die-method");
       c.NativeDieCompleted();Eq(a.deathSummaryOpenReport,"die(auto)");
       c.NativeDieFailed(new TargetInvocationException(inner),inner);Eq(a.deathSummaryOpenReport,"die-failed: TargetInvocationException <- InvalidOperationException cause");
       c.NativeDieFailed(inner,inner);Eq(a.deathSummaryOpenReport,"die-failed: InvalidOperationException <- InvalidOperationException cause");
       for(int i=0;i<256;i++)foreach(bool native in new bool[]{false,true}) {
          c.Victory((byte)i,native);Eq(a.deathSummaryOpenReport,i==3?"custom-coop-past-duel":native?"native-victory":"custom-victory"); }
       c.GameOver(); Eq(a.deathSummaryOpenReport,"custom-game-over"); Eq(b.deathSummaryOpenReport,"custom");
       b.deathSummaryOpening.ClientDuel();Eq(b.deathSummaryOpenReport,"custom-coop-past-duel");Eq(a.deathSummaryOpenReport,"custom-game-over");
       return n;
    }
}
"@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5'
$n=[W1502]::Run()
"PASS W15-02 src=$($files.Count) owners=1 transitions=10 callers=5 loggerReads=$reader outsideWrites=0 ref/out=0 mutableEscapes=0 negatives=$($bad.Count) order=5 C#5/in-memory checks=$n"
