#requires -Version 7.0
# Q2 / #2575. C# 5 projections only. No game references, emit, or temporary sources.
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'test_track_h2_session_audio_goop.ps1')
$path='src/Gameplay/ItemsAndOther/EtgMultiplayerPickup'
$names='Highlight','Sources','HighlightScanCore'
$queries='Scans','DebrisSeen','GroundSeen','PedestalSeen','ShopSeen','PedestalHits','ShopHits','ChildGunHits'
$oldPattern='\bpickupHighlight('+($queries -join '|')+')\b'
$owner='private readonly PickupHighlightScanCore pickupHighlightScanCore = new PickupHighlightScanCore();'
function Check-Sites($text,$where){
    if($text -cmatch $oldPattern){throw "Q2 legacy field or proxy: $where"}
    # Every owner occurrence is accounted for by the exact declaration, calls and reads below.
    $expected=switch($where){ Highlight {10} Sources {7} default {0} }
    $types=switch($where){ Highlight {2} HighlightScanCore {1} default {0} }
    if([regex]::Matches($text,'\bpickupHighlightScanCore\b').Count -ne $expected -or
       [regex]::Matches($text,'\bPickupHighlightScanCore\b').Count -ne $types){throw "Q2 external access: $where"}
}
$src=@{}
$all=Get-H2UnitIndex (Join-Path $repo 'src')
$roles=@{}
foreach($name in $names){ $roles[$all.get_Item("EtgMultiplayerPickup$name.cs")]=$name }
foreach($file in $all.Values){
    $t=[IO.File]::ReadAllText($file)
    if($roles.ContainsKey($file)){
        $key=$roles[$file]
        $src[$key]=$t
    }else{
        $key=[IO.Path]::GetRelativePath($repo,$file).Replace('\','/')
    }
    Check-Sites $t $key
}
function Plugin($text){
    $idx=New-TestInputIndex -VirtualSource @(@{Path='check.cs'; Text=$text})
    $types=@($idx.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes().Where({
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    }))
    if($types.Count -ne 1){throw 'Q2 plugin declaration'}
    $types[0]
}
function Direct($node){
    foreach($m in $node.Members){
        if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
           $m.Modifiers.Text -notcontains 'static' -and $m.Modifiers.Text -notcontains 'const'){
            foreach($v in $m.Declaration.Variables){$v.Identifier.ValueText}
        }
    }
}
function Member($node,$name){
    $m=$node.Members.Where({$_.Identifier.ValueText -ceq $name})
    if($m.Count -ne 1){throw "Q2 missing or ambiguous $name"}
    $m[0].ToString()
}
function Check-Core($text){
    $idx=New-TestInputIndex -VirtualSource @(@{Path='core.cs'; Text=$text})
    $root=$idx.Compilation.SyntaxTrees[0].GetRoot()
    $ns=$root.Members[0]
    if($root.Members.Count -ne 1 -or $root.ContainsDirectives -or
       $ns -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
       $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1){throw 'Q2 core shape'}
    $c=$ns.Members[0]
    if($c -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
       $c.Identifier.ValueText -cne 'PickupHighlightScanCore' -or
       ($c.Modifiers.Text -join ' ') -cne 'internal sealed' -or @(Direct $c).Count -ne 8){throw 'Q2 core shape'}
    $methods='BeginScan','SetDebrisCount','AddGroundHits','NoteChildGun','SeePedestal','HitPedestal','SeeShop','HitShop'
    foreach($m in $c.Members){
        switch($m.Kind().ToString()){
            FieldDeclaration {if(($m.Modifiers.Text -join ' ') -cne 'private' -or $m.Declaration.Type.ToString() -cne 'long'){throw 'Q2 private long'}}
            PropertyDeclaration {if($m.Identifier.ValueText -cnotin $queries -or $m.Type.ToString() -cne 'long' -or
                $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get'){throw 'Q2 read-only query'}}
            MethodDeclaration {if($m.Identifier.ValueText -cnotin $methods -or $m.ReturnType.ToString() -cne 'void' -or
                $m.ParameterList.ToString() -match '\b(ref|out)\b'){throw 'Q2 writer API'}}
            default {throw 'Q2 unexpected core member'}
        }
    }
    foreach($n in $queries+$methods){if(!(Member $c $n).StartsWith('public ')){throw "Q2 API $n"}}
    $c
}
$core=Check-Core $src.HighlightScanCore
# Compare executable tokens after ONLY the seven source-site substitutions and scan/log migration.
function Tokens($node){ $node.DescendantTokens().Text -join ' ' }
# Pin every declaration and method body to the pre-extraction file, including all writers.
$corePath='src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupHighlightScanCore.cs'
$preExit=git --no-optional-locks -C $repo show "d8c6f3fe46ab721f47dd7dc696bab1e705dba400:$corePath"
if($LASTEXITCODE){throw 'Missing pre-extraction Q2 core'}
$preExit=$preExit -join [char]10
$nested=(Plugin $preExit).Members[0]
if($nested.Identifier.ValueText -cne $core.Identifier.ValueText -or
   ($nested.Modifiers.Text -join ' ') -cne 'private sealed' -or
   (($nested.Members | ForEach-Object {Tokens $_}) -join '|') -cne
   (($core.Members | ForEach-Object {Tokens $_}) -join '|')){throw 'Q2 pre-extraction core drift'}
function Check-Migration($old,$now,$key){
    $a=Tokens $old
    if($key -eq 'Highlight'){
        $a=$a.Replace('private long pickupHighlightScans , pickupHighlightDebrisSeen ;','private readonly PickupHighlightScanCore pickupHighlightScanCore = new PickupHighlightScanCore ( ) ;')
        $a=$a.Replace('pickupHighlightDebrisSeen = 0 ; pickupHighlightScans ++ ;','pickupHighlightScanCore . BeginScan ( ) ;')
        $a=$a.Replace('pickupHighlightGroundSeen = pickupHighlightPedestalSeen = pickupHighlightShopSeen = 0 ; pickupHighlightPedestalHits = pickupHighlightShopHits = pickupHighlightChildGunHits = 0 ; ','')
        foreach($q in $queries){$a=$a.Replace('+ pickupHighlight'+$q,'+ pickupHighlightScanCore . '+$q)}
    }else{
        $a=$a.Replace('private long pickupHighlightGroundSeen , pickupHighlightPedestalSeen , pickupHighlightShopSeen ; private long pickupHighlightPedestalHits , pickupHighlightShopHits , pickupHighlightChildGunHits ; ','')
        $a=$a.Replace('pickupHighlightDebrisSeen = debris . Count','pickupHighlightScanCore . SetDebrisCount ( debris . Count )')
        $a=$a.Replace('pickupHighlightGroundSeen += hits','pickupHighlightScanCore . AddGroundHits ( hits )')
        $calls=@{ChildGunHits='NoteChildGun'; PedestalSeen='SeePedestal'; PedestalHits='HitPedestal'; ShopSeen='SeeShop'; ShopHits='HitShop'}
        foreach($q in $calls.Keys){$a=$a.Replace("pickupHighlight$q ++","pickupHighlightScanCore . $($calls[$q]) ( )")}
    }
    if($a -cne (Tokens $now)){throw "Q2 scan/filter/dedupe/log drift: $key"}
}
$nodes=@{}; $before=@{}
foreach($k in 'Highlight','Sources'){
    $nodes[$k]=Plugin $src[$k]
    foreach($rev in 'ac2ac2143113a650751ae152c129841ad94aa7e5','e115444077693bc4af056f5dc2097820b7dfb90d'){
        $old=git --no-optional-locks -C $repo show "$($rev):$path$k.cs"
        if($LASTEXITCODE){throw "Missing $rev $k"}
        $before[$k]=Plugin ($old -join [char]10)
        $counts=@{Highlight=@(10,9); Sources=@(7,1)}[$k]
        if(@(Direct $before[$k]).Count -ne $counts[0] -or @(Direct $nodes[$k]).Count -ne $counts[1]){throw "Q2 counts $k"}
        Check-Migration $before[$k] $nodes[$k] $k
    }
}
$h=$nodes.Highlight; $s=$nodes.Sources
$realOwner=$h.Members.Where({$_.ToString() -ceq $owner})
if($realOwner.Count -ne 1){throw 'Q2 readonly owner'}
$negative=0
function Reject($action,$reason){
    try { & $action | Out-Null } catch {if($_.Exception.Message.StartsWith($reason)){$script:negative++;return};throw}
    throw "Q2 missed negative: $reason"
}
foreach($bad in 'pickupHighlightScanCore.shopHits++;','var leak = pickupHighlightScanCore;','F(ref pickupHighlightScanCore.Scans);','F(out pickupHighlightScanCore);'){
    Reject {Check-Sites $bad 'other.cs'} 'Q2 external access'
}
Reject {Check-Sites 'long pickupHighlightScans {get{return 0;}}' 'other.cs'} 'Q2 legacy'
Reject {Check-Core $preExit} 'Q2 core shape'
Reject {Check-Core $src.HighlightScanCore.Replace('internal sealed','public sealed')} 'Q2 core shape'
Reject {Check-Core $src.HighlightScanCore.Replace('private long scans','public long scans')} 'Q2 private long'
Reject {Check-Core $src.HighlightScanCore.Replace('return scans; }','return scans; } set { scans = value; }')} 'Q2 read-only'
Reject {Check-Migration $before.Sources (Plugin $src.Sources.Replace('SeeShop()','HitShop()')) 'Sources'} 'Q2 scan'
Reject {Check-Migration $before.Highlight (Plugin $src.Highlight.Replace('srcGround=','srcShop=')) 'Highlight'} 'Q2 scan'
Reject {Check-Migration $before.Highlight (Plugin $src.Highlight.Replace('pickupHighlightScanCore.BeginScan();','')) 'Highlight'} 'Q2 scan'
# Project the real scan driver, dedupe, sort, log and harness reflection reader.
$readers=foreach($file in 'DropInfoVisualHarness','RealPlayPickupSweep'){
    $idx=New-TestInputIndex -SourceFiles @((Join-Path $PSScriptRoot "$file.cs"))
    $root=$idx.Compilation.SyntaxTrees[0].GetRoot()
    $t=$root.ToString()
    $n=if($file -eq 'DropInfoVisualHarness'){6}else{7}
    if($t -cmatch $oldPattern -or [regex]::Matches($t,'PickupScanReading\(scan, "(' + ($queries -join '|') + ')"\)').Count -ne $n){throw "Q2 harness $file"}
    Member $root.Members[0] 'PickupScanReading'
}
if($readers[0] -cne $readers[1]){throw 'Q2 reader mismatch'}
$code=@'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    class RoomHandler {} struct Vector2 {}
    struct PickupHighlightCandidate { public int instanceId; public float distanceSquared; }
    readonly List<PickupHighlightCandidate> pickupHighlightCandidates=new List<PickupHighlightCandidate>();
    readonly HashSet<int> pickupHighlightSeenIds=new HashSet<int>();
    static readonly Comparison<PickupHighlightCandidate> PickupHighlightCandidateOrder=ComparePickupHighlightCandidates;
    readonly PickupHighlightLocalState pickupHighlightLocalState=new PickupHighlightLocalState();
    const float PickupHighlightRadius=2.5f, PickupHighlightLogInterval=10f;
    bool verboseLogs=true, sessionStarted=true, pickupHighlightManual, empty;
    long pickupHighlightApplied, pickupHighlightCycles;
    object pickupHighlight;
    int pickupHighlightSelection=-1;
    string line;
    void LogBoth(string text) { line=text; }
    void CollectGroundPickupCandidates(Vector2 pos, RoomHandler room, float reach, ref int hits) {
        if(empty) return;
        var c=pickupHighlightScanCore;
        c.SetDebrisCount(9); c.SetDebrisCount(8);
        c.NoteChildGun(); c.NoteChildGun(); c.AddGroundHits(1); c.AddGroundHits(2);
        pickupHighlightCandidates.Add(new PickupHighlightCandidate {instanceId=5,distanceSquared=4});
        pickupHighlightCandidates.Add(new PickupHighlightCandidate {instanceId=5,distanceSquared=3});
        pickupHighlightCandidates.Add(new PickupHighlightCandidate {instanceId=6,distanceSquared=1});
    }
    void CollectRoomPickupCandidates(Vector2 pos, RoomHandler room, float reach, ref int hits) {
        if(empty) return;
        var c=pickupHighlightScanCore;
        c.SeePedestal(); c.SeePedestal(); c.HitPedestal();
        c.SeeShop(); c.SeeShop(); c.SeeShop(); c.HitShop(); c.HitShop();
    }
'@
$code+=@($realOwner[0].ToString(),$readers[0],(Member $h 'PickupHighlightLocalState'),
    (Member $h 'ComparePickupHighlightCandidates'),(Member $s 'DedupePickupHighlightCandidates'),
    (Member $h 'CollectPickupHighlightCandidates'),(Member $h 'EmitPickupHighlightLine')) -join [char]10
$code+=@'
    public static void Run() {
        var p=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var c=p.pickupHighlightScanCore;
        p.EmitPickupHighlightLine(1);
        if(c.Scans!=0 || !p.line.Contains(" scans=0 hitPeak=0 debris=0 ")) throw new Exception("no scan");
        p.CollectPickupHighlightCandidates(new Vector2(), null);
        if(p.pickupHighlightCandidates.Count!=2 || p.pickupHighlightCandidates[0].instanceId!=6 ||
           p.pickupHighlightCandidates[1].distanceSquared!=4) throw new Exception("dedupe");
        string suffix=" debris=8 srcGround=3 srcPedestal=2 srcShop=3 hitPedestal=1 hitShop=2 hitChildGun=2";
        p.EmitPickupHighlightLine(11);
        if(!p.line.EndsWith(" scans=1 hitPeak=2"+suffix)) throw new Exception(p.line);
        p.EmitPickupHighlightLine(21);
        if(!p.line.EndsWith(" scans=1 hitPeak=0"+suffix)) throw new Exception("log reset");
        if(PickupScanReading(c,"GroundSeen")!=3) throw new Exception("reflection");
        try { PickupScanReading(null,"Scans"); throw new Exception("missing owner"); } catch(MissingMemberException) {}
        try { PickupScanReading(c,"Unknown"); throw new Exception("missing query"); } catch(MissingMemberException) {}
        p.empty=true;
        p.CollectPickupHighlightCandidates(new Vector2(), null);
        if(c.Scans!=2 || c.DebrisSeen!=0 || c.GroundSeen!=0 || c.PedestalSeen!=0 || c.ShopSeen!=0 ||
           c.PedestalHits!=0 || c.ShopHits!=0 || c.ChildGunHits!=0 || p.pickupHighlightCandidates.Count!=0 ||
           b.pickupHighlightScanCore.Scans!=0) throw new Exception("empty/reset/isolation");
        p.empty=false;
        p.CollectPickupHighlightCandidates(new Vector2(), null);
        if(c.Scans!=3 || p.pickupHighlightCandidates.Count!=2) throw new Exception("dedupe lifetime");
        for(int i=0;i<128;i++) TickCore(c);
        long start=c.Scans, sum=0;
        long bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++) sum+=TickCore(c);
        bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        if(bytes!=0 || sum!=8192*(start+7)+8192L*8193/2) throw new Exception("core hot-loop bytes="+bytes+" sum="+sum);
    }
    static long TickCore(PickupHighlightScanCore c) {
        c.BeginScan(); c.SetDebrisCount(1); c.AddGroundHits(1); c.NoteChildGun();
        c.SeePedestal(); c.HitPedestal(); c.SeeShop(); c.HitShop();
        return c.Scans+c.DebrisSeen+c.GroundSeen+c.PedestalSeen+c.ShopSeen+c.PedestalHits+c.ShopHits+c.ChildGunHits;
    }
}
}
'@
# Compile the actual namespace-level source alongside the plugin fixture; do not re-nest it.
$code+=[char]10+$src.HighlightScanCore
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
'PASS Q2: namespace EtgMultiplayer internal sealed, pre-extraction member tokens unchanged; 8192 warmed core ticks allocatedBytes=0'
"PASS Q2: Highlight 10->9; Sources 7->1; Core 0 direct; 8 private long; 8 writers/8 getters; $($all.Count) src files; external writes/aliases/ref/out/proxies=0"
"PASS Q2: C#5 scan/no-scan/empty/dedupe/reset/log/isolation; 6+7 harness reads; $negative mutation controls + 2 missing-member controls"
