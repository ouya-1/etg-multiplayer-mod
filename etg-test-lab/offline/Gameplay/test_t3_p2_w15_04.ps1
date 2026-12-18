# W15-04: audit all C# sources; compile the actual owner, snapshot and lazy entry point in memory.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=(Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../..')).FullName
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
Add-Type -CompilerOptions @('/langversion:5','/nowarn:1701,1702') -ReferencedAssemblies @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location,[System.Collections.Immutable.ImmutableArray].Assembly.Location) -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
public static class W1504Syntax {
    public static SyntaxToken[] Hits(SyntaxNode root) {
        var hits=new SyntaxToken[8]; int n=0;
        foreach(var t in root.DescendantTokens()) if(t.ValueText=="runBranchId" || t.ValueText=="gameplayRunBranchIdentity" || t.ValueText=="GameplayRunBranchIdentityCore") {if(n==hits.Length) Array.Resize(ref hits,n*2);hits[n++]=t;}
        Array.Resize(ref hits,n); return hits;
    }
    public static string Flat(SyntaxNode n) {var s=new StringBuilder(); foreach(var t in n.DescendantTokens()) s.Append(t.Text);return s.ToString();}
}
'@
function Check($ok,$msg){if(!$ok){throw $msg}}
function Flat($n){[W1504Syntax]::Flat($n)}
function Syntax($s){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt).GetRoot()}
$b='src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs'
$h='src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs'
$s='src/Session/EtgMultiplayerModSessionFloorBridge.cs'
$f='src/World/EtgMultiplayerFloors.cs'
$q='src/Gameplay/Combat/EtgMultiplayerDeathSummaryRegistry.cs'
$owner='privatereadonlyGameplayRunBranchIdentityCoregameplayRunBranchIdentity=newGameplayRunBranchIdentityCore();'
$getter='privateGuidrunBranchId{get{returngameplayRunBranchIdentity.Snapshot;}}'
$counts=@{}; $pieces=@{}; $methods=@{}
function Audit($tree,$path) {
    foreach($t in [W1504Syntax]::Hits($tree)){
        $n=$t.Parent
        $a=@($n.AncestorsAndSelf())
        $cl=$a | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]} | Select-Object -First 1
        $p=$a | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]} | Select-Object -First 1
        $field=$a | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]} | Select-Object -First 1
        $m=$a | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]} | Select-Object -First 1
        $k=$null
        if($path -ceq $b -and $cl -and $cl.Identifier.ValueText -ceq 'GameplayRunBranchIdentityCore'){
            if($t.ValueText -ceq 'GameplayRunBranchIdentityCore' -and $n -eq $cl){$pieces.core=$cl.ToString();$k='core'}
            elseif($t.ValueText -ceq 'runBranchId'){$k='raw'}
        }elseif($path -ceq $b -and $field -and (Flat $field) -ceq $owner){$pieces.owner=$field.ToString();$k='owner'}
        elseif($path -ceq $b -and $p -and (Flat $p) -ceq $getter){$pieces.getter=$p.ToString();$k='getter'}
        elseif($path -ceq $b -and $m -and (Flat $m) -ceq 'privateGuidCurrentBranchId(){returngameplayRunBranchIdentity.GetOrCreate(this);}'){$pieces.current=$m.ToString();$k='lazy'}
        elseif($path -ceq $q -and $t.ValueText -ceq 'runBranchId' -and (Flat $n.Parent) -ceq 'settlementBranch=runBranchId' -and $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]){$k='score'}
        elseif($t.ValueText -ceq 'gameplayRunBranchIdentity' -and $m){
            if($path -ceq $h -and (Flat $n.Parent.Parent) -ceq 'gameplayRunBranchIdentity.ReplaceForCheckpoint()'){$k='fork'}
            if($path -ceq $s -and $m.Identifier.ValueText -ceq 'StartSession' -and (Flat $n.Parent.Parent) -ceq 'gameplayRunBranchIdentity.Clear()'){$k='host'}
            if($path -ceq $f -and $m.Identifier.ValueText -ceq 'ApplyRecoveryFloor' -and (Flat $n.Parent.Parent) -ceq 'gameplayRunBranchIdentity.Clear()'){
                $ifs=@($a | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]})
                Check ($ifs.Count -ge 2 -and (Flat $ifs[0].Condition) -ceq 'floor.restart' -and (Flat $ifs[1].Condition) -ceq 'newSession') 'wrong restart/epoch guards'
                $k='client'
            }
            if($k){$methods[$k]=Flat $m}
        }
        Check ($null -ne $k) "forbidden branch access/alias/ref/out: $path $($n.ToString())"
        if(!$counts.ContainsKey($k)){$counts[$k]=0};$counts[$k]++
    }
}
$files=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -File -Filter '*.cs' -Recurse)
foreach($file in $files){Audit (Syntax ([IO.File]::ReadAllText($file.FullName))) ([IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/'))}
foreach($key in @('core','lazy','fork','host','client')){Check ($counts[$key] -eq 1) "single $key"}
Check ($counts['owner'] -eq 3 -and $counts['getter'] -eq 2 -and $counts['score'] -eq 2) 'owner/snapshot/scoreboard read counts'
Check ((Flat (Syntax ("class Holder {"+$pieces.core+"}"))).Contains('privateGuidrunBranchId;')) 'private instance default'
Check ($methods.host.Contains('EnsureWireSession();runIdentityHello.BindGameplayRun(this);gameplayRunBranchIdentity.Clear();BeginRecoveryBarrier("session-start",1);TickRecoveryBarrier();')) 'host bind/clear/barrier order'
Check ($methods.client.Contains('sessionAuthority.AcceptClientEpoch(floor.epoch);runIdentityHello.BindGameplayRun(this);ResetSharedKeysForNewRun();ResetBlankBossCapForNewRun();if(floor.restart)gameplayRunBranchIdentity.Clear();if(floor.restart||!floor.resume)ResetIncomeState();')) 'client accept/bind/restart clear/income reset order'
Check ($methods.fork.Contains('ResetHeartStorageSession();GuidcontinuationBranch=gameplayRunBranchIdentity.ReplaceForCheckpoint();AdoptIncomeContinuation(continuationBranch,checkpoint.incomeCommit,checkpoint.incomeCumulative);RestoreHostNpcTrades(checkpoint);')) 'fork before income adoption'
$coreTokens=Flat (Syntax ('class Holder {'+$pieces.core+'}'))
Check ($coreTokens.Contains('runBranchId=Guid.NewGuid();if(runBranchId==Guid.Empty)runBranchId=Guid.NewGuid();returnrunBranchId;')) 'checkpoint new GUID fallback'
$neg=0
foreach($bad in @('runBranchId=Guid.Empty;', 'F(ref runBranchId);','F(out runBranchId);','F(gameplayRunBranchIdentity);','var x=new GameplayRunBranchIdentityCore();','runBranchId=Guid.NewGuid();')){
    $caught=$false
    try{Audit (Syntax ("class EtgMultiplayerPlugin { void Wrong(){"+$bad+"} }")) $(if($bad -ceq 'runBranchId=Guid.NewGuid();'){$q}else{'src/Extra.cs'})}catch{if($_.Exception.Message -notlike 'forbidden branch access*'){throw};$caught=$true}
    Check $caught "negative escaped: $bad";$neg++
}
$prefix=@'
using System;
public class EtgMultiplayerPlugin {
    private Guid participantId;
    private int seed; private uint epoch; private int reads;
    private int sessionSeedCache { get { reads++; return seed; } }
    private uint sessionEpoch { get { reads++; return epoch; } }
    private static Guid derived; private static string material; private static int calls;
    private static Guid DeriveGuid(string s){calls++;material=s;return derived;}
'@
$suffix=@'
    public static int Verify(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Guid p=new Guid("00112233-4455-6677-8899-aabbccddeeff"); a.participantId=p;a.seed=-17;a.epoch=23;
        int n=0; Action<bool> test=delegate(bool ok){if(!ok)throw new Exception("in-memory check "+(n+1));n++;};
        test(a.runBranchId==Guid.Empty && b.runBranchId==Guid.Empty && calls==0 && a.reads==0);
        derived=p;test(a.CurrentBranchId()==p && calls==1 && a.reads==2);
        test(material=="etgm-branch|00112233445566778899aabbccddeeff|-17|23");
        a.seed=91;a.epoch=42;derived=Guid.Empty;
        test(a.CurrentBranchId()==p && a.runBranchId==p && calls==1 && a.reads==2 && b.runBranchId==Guid.Empty);
        Guid fallback=b.CurrentBranchId();test(fallback!=Guid.Empty && calls==2 && b.CurrentBranchId()==fallback && calls==2);
        var fork=a.gameplayRunBranchIdentity.ReplaceForCheckpoint();
        test(fork!=Guid.Empty && fork!=p && a.runBranchId==fork && a.CurrentBranchId()==fork && calls==2);
        test(b.runBranchId==fallback);a.gameplayRunBranchIdentity.Clear();
        test(a.runBranchId==Guid.Empty && calls==2 && a.reads==2 && b.runBranchId==fallback);
        derived=fallback;test(a.CurrentBranchId()==fallback && calls==3 && material.EndsWith("|91|42"));
        return n;
    }
}
'@
$unit=$prefix+" "+$pieces.core+" "+$pieces.owner+" "+$pieces.getter+" "+$pieces.current+" "+$suffix
Add-Type -TypeDefinition $unit -CompilerOptions '/langversion:5'
$checks=[EtgMultiplayerPlugin]::Verify()
"PASS W15-04 src=$($files.Count) owner=1 rawWritesOutside=0 refOutOutside=0 ownerEscapes=0 scoreboardSnapshots=2 negatives=$neg runtimeChecks=$checks instances=2"
