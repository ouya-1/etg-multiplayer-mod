# L1 only. Audit every src tree and emit the real Core/callers into memory (no game binaries).
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$src = (Resolve-Path (Join-Path $PSScriptRoot '../../../src')).Path
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$expected = @{
    'ClearPickupAcquisitions.InvalidateReceipts'=1; 'ClearFloorPickupAcquisitions.InvalidateReceipts'=1
    'PickupAcquisitionCurrent.Matches'=1; 'TryAcquireSharedEquipment.Capture'=1; 'TryAcquireSharedPickup.Capture'=1
}
$seen = @{}; $pieces = @{}; $decl = 0; $back = 0; $types = 0
function Walk($root,$stats,$origin) {
    foreach($t in $root.DescendantTokens()) {
        $name=$t.ValueText
        if($name -cnotin 'pickupAcquisitionGeneration','pickupAcquisitionClock','PickupAcquisitionGenerationCore'){continue}
        $p=$t.Parent
        $cl=$p
        while($null -ne $cl -and $cl.GetType().Name -ne 'ClassDeclarationSyntax'){ $cl=$cl.Parent }
        $isCore=$null -ne $cl -and $cl.Identifier.ValueText -ceq 'PickupAcquisitionGenerationCore'
        if($name -ceq 'pickupAcquisitionGeneration'){
            if(!$isCore){throw "outside backing access ($origin)"}
            $stats.back++; continue
        }
        if($name -ceq 'PickupAcquisitionGenerationCore'){
            if($p.GetType().Name -eq 'ClassDeclarationSyntax' -and $p.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'){$stats.types++;continue}
            $f=$p
            while($null -ne $f -and $f.GetType().Name -ne 'FieldDeclarationSyntax'){$f=$f.Parent}
            if($null -eq $f -or $f.Declaration.Variables[0].Identifier.ValueText -cne 'pickupAcquisitionClock'){throw "extra Core use ($origin)"}
            $stats.types++;continue
        }
        if($p.GetType().Name -eq 'VariableDeclaratorSyntax'){
            $f=$p.Parent.Parent
            $tokens=($f.DescendantTokens().Text -join '')
            if($tokens -cne 'privatereadonlyPickupAcquisitionGenerationCorepickupAcquisitionClock=newPickupAcquisitionGenerationCore();'){throw "bad owner ($origin)"}
            $stats.decl++; continue
        }
        $access=$p.Parent
        if($access.GetType().Name -ne 'MemberAccessExpressionSyntax' -or $access.Expression.SpanStart -ne $p.SpanStart -or $access.Parent.GetType().Name -ne 'InvocationExpressionSyntax'){throw "owner escape/write ($origin)"}
        $m=$access
        while($null -ne $m -and $m.GetType().Name -ne 'MethodDeclarationSyntax'){$m=$m.Parent}
        if($null -eq $m){throw "owner call outside method ($origin)"}
        $k=$m.Identifier.ValueText+'.'+$access.Name.Identifier.ValueText
        if(!$expected.ContainsKey($k)){throw "unexpected site $k ($origin)"}
        $stats.seen[$k]=1+[int]$stats.seen[$k]
    }
}
$stats=@{back=0;decl=0;types=0;seen=$seen}
foreach($file in $files){
    $s=[IO.File]::ReadAllText($file.FullName)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt)
    $root=$tree.GetRoot()
    if($root.ContainsDiagnostics){foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$($file.Name): $d"}}}
    # Bare identifiers and C# Unicode escapes are both covered; the AST decides actual accesses.
    if($s -cnotmatch 'pickupAcquisitionGeneration|pickupAcquisitionClock|PickupAcquisitionGenerationCore|\\[uU]'){continue}
    Walk $root $stats $file.FullName
    if($file.Name -notin 'EtgMultiplayerPickupAcquisition.cs','EtgMultiplayerPickups.cs'){continue}
    foreach($n in $root.DescendantNodes()){
        $kind=$n.GetType().Name
        if($kind -eq 'ClassDeclarationSyntax' -and $n.Identifier.ValueText -cin 'PickupAcquisition','PickupAcquisitionGenerationCore'){$pieces[$n.Identifier.ValueText]=$n.ToString()}
        if($kind -eq 'FieldDeclarationSyntax' -and $n.Declaration.Variables[0].Identifier.ValueText -ceq 'pickupAcquisitionClock'){$pieces.Owner=$n.ToString()}
        if($kind -eq 'MethodDeclarationSyntax' -and $n.Identifier.ValueText -cin 'PickupAcquisitionCurrent','PickupAcquisitionOwned','ClearPickupAcquisitions','ClearFloorPickupAcquisitions','TryAcquireSharedPickup'){$pieces[$n.Identifier.ValueText]=$n.ToString()}
        if($kind -eq 'ObjectCreationExpressionSyntax' -and $n.Type.ToString() -ceq 'PickupAcquisition' -and $null -ne $n.Initializer){$pieces.New=$n.ToString()}
    }
}
if($stats.decl -ne 1 -or $stats.types -ne 3 -or $stats.back -ne 4 -or $pieces.Count -ne 9){throw "owner/shape mismatch: owners=$($stats.decl) typeTokens=$($stats.types) backingTokens=$($stats.back) slices=$($pieces.Count)"}
foreach($k in $expected.Keys){if($seen[$k] -ne 1){throw "missing or repeated $k"}}
$negative=0
foreach($bad in 'pickupAcquisitionGeneration++;','F(out pickupAcquisitionGeneration);','return pickupAcquisitionClock;','pickupAcquisitionClock = null;'){
    $r=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("partial class EtgMultiplayerPlugin { object Bad() { $bad } }",$opt).GetRoot()
    try{Walk $r @{decl=0;types=0;back=0;seen=@{}} 'negative'}catch{if($_.Exception.Message -notmatch 'outside backing|owner escape'){throw};$negative++;continue}
    throw "negative accepted: $bad"
}
$code=@"
using System;
using System.Collections.Generic;
using System.Reflection;
public class EtgMultiplayerPlugin {
    class PickupState { public int kind=1; }
    class PickupObject {} class Gun:PickupObject {} class PlayerItem:PickupObject {} class PassiveItem:PickupObject {}
    class GunInventory { public List<Gun> AllGuns=new List<Gun>(); }
    class PlayerController { public GunInventory inventory=new GunInventory(); public List<PlayerItem> activeItems=new List<PlayerItem>(); public List<PassiveItem> passiveItems=new List<PassiveItem>(); }
    class GameManager { public static bool HasInstance=true; public static GameManager Instance=new GameManager(); public object Dungeon=new object(); }
    static EtgMultiplayerPlugin Instance; bool sessionStarted=true, IsClient; uint sessionEpoch=73; int myFloor=3,hostFloorCounter=4;
    $($pieces.PickupAcquisition)
    $($pieces.PickupAcquisitionGenerationCore)
    $($pieces.Owner)
    class Receipts:Dictionary<PickupState,PickupAcquisition>{
        public Action onClear,onEnumerate;
        public new void Clear(){if(onClear!=null)onClear();base.Clear();}
        public new Dictionary<PickupState,PickupAcquisition>.Enumerator GetEnumerator(){if(onEnumerate!=null)onEnumerate();return base.GetEnumerator();}
    }
    Receipts pickupAcquisitions=new Receipts();
    $($pieces.PickupAcquisitionCurrent)
    $($pieces.PickupAcquisitionOwned)
    $($pieces.ClearPickupAcquisitions)
    $($pieces.ClearFloorPickupAcquisitions)
    $($pieces.TryAcquireSharedPickup)
    PickupAcquisition New(PickupState state,PlayerController player){return $($pieces.New);}
    bool TryAcquireWorldConsumable(PickupState s,PickupObject o,PlayerController p){return false;}
    bool TryAcquireSharedEquipment(PickupState s,PickupObject o,PlayerController p){PickupAcquisition a;return pickupAcquisitions.TryGetValue(s,out a)&&PickupAcquisitionCurrent(a);}
    static int n;
    static void Check(bool b,string msg){if(!b)throw new Exception(msg);n++;}
    public static int Run(){
        var x=new EtgMultiplayerPlugin();var y=new EtgMultiplayerPlugin();Instance=x;
        var p=new PlayerController();var key=new PickupState();var a=x.New(key,p);
        Check(x.pickupAcquisitionClock.Capture()==0&&y.pickupAcquisitionClock.Capture()==0,"uint defaults");
        Check(x.PickupAcquisitionCurrent(a),"fresh"); Instance=y;Check(!x.PickupAcquisitionCurrent(a),"instance");Instance=x;
        x.sessionStarted=false;Check(!x.PickupAcquisitionCurrent(a),"session");x.sessionStarted=true;
        a.epoch++;Check(!x.PickupAcquisitionCurrent(a),"epoch");a.epoch--;
        a.floor++;Check(!x.PickupAcquisitionCurrent(a),"floor");a.floor--;
        a.dungeon=null;Check(!x.PickupAcquisitionCurrent(a),"dungeon identity");a.dungeon=GameManager.Instance.Dungeon;
        var bag=p.inventory;p.inventory=new GunInventory();Check(!x.PickupAcquisitionCurrent(a),"inventory identity");p.inventory=bag;
        x.pickupAcquisitions.Add(key,a);int clears=0,enumerations=0;
        x.pickupAcquisitions.onClear=delegate{clears++;Check(x.pickupAcquisitionClock.Matches(1)&&x.pickupAcquisitions.Count==1,"advance before full clear");};
        x.ClearFloorPickupAcquisitions();Check(clears==1&&x.pickupAcquisitions.Count==0&&x.pickupAcquisitionClock.Matches(1),"non-client exactly once");
        Check(!x.PickupAcquisitionCurrent(a)&&y.pickupAcquisitionClock.Matches(0),"stale and isolated");
        x.IsClient=true; a=x.New(key,p);a.attempted=true;a.consumed=true;x.pickupAcquisitions.Add(key,a);
        for(int i=0;i<3;i++){var k=new PickupState();var e=x.New(k,p);e.attempted=i==2;e.completed=i!=0;x.pickupAcquisitions.Add(k,e);}
        x.pickupAcquisitions.onEnumerate=delegate{enumerations++;Check(x.pickupAcquisitionClock.Matches(2)&&x.pickupAcquisitions.Count==4,"advance before selective scan");};
        x.ClearFloorPickupAcquisitions();Check(enumerations==1&&clears==1&&x.pickupAcquisitions.Count==1&&ReferenceEquals(a,x.pickupAcquisitions[key]),"only attempted and incomplete retained");
        Check(a.generation==1&&!x.PickupAcquisitionCurrent(a),"retention is not revalidation");
        Check(!x.TryAcquireSharedPickup(key,null,new PlayerController()),"wrong player cannot rebind");
        p.inventory=new GunInventory();Check(!x.TryAcquireSharedPickup(key,null,p),"wrong bag cannot rebind");p.inventory=bag;
        a.epoch++;Check(!x.TryAcquireSharedPickup(key,null,p),"wrong epoch cannot rebind");a.epoch--;
        a.busy=true;Check(!x.TryAcquireSharedPickup(key,null,p),"busy cannot rebind");a.busy=false;
        a.consumed=false;Check(!x.TryAcquireSharedPickup(key,null,p),"unconsumed cannot rebind");a.consumed=true;
        a.random=true;Check(!x.TryAcquireSharedPickup(key,null,p),"unowned cannot rebind");a.random=false;
        GameManager.Instance.Dungeon=new object();x.myFloor++;Check(x.TryAcquireSharedPickup(key,null,p)&&a.generation==2&&a.floor==x.myFloor&&ReferenceEquals(a.dungeon,GameManager.Instance.Dungeon),"valid rebind snapshots new identities");
        x.pickupAcquisitions.onClear=null;x.ClearPickupAcquisitions();Check(x.pickupAcquisitionClock.Matches(3)&&x.pickupAcquisitions.Count==0,"full cleanup never resets");
        typeof(PickupAcquisitionGenerationCore).GetField("pickupAcquisitionGeneration",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(x.pickupAcquisitionClock,uint.MaxValue);
        x.ClearPickupAcquisitions();Check(x.pickupAcquisitionClock.Matches(0)&&y.pickupAcquisitionClock.Matches(0),"wrap");
        x.ClearPickupAcquisitions();Check(x.pickupAcquisitionClock.Matches(1)&&y.pickupAcquisitionClock.Matches(0),"post-wrap isolation");
        return n;
    }
}
"@
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$opt)
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOverflowChecks($true)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PickupGeneration_'+[guid]::NewGuid().ToString('N'),$trees,$refs,$options)
$stream=[IO.MemoryStream]::new()
try{
    $result=$comp.Emit($stream)
    if(!$result.Success){throw ($result.Diagnostics -join [Environment]::NewLine)}
    $asm=[Reflection.Assembly]::Load($stream.ToArray())
    $checks=$asm.GetType('EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
}finally{$stream.Dispose()}
Write-Output "PASS W9-11: trees=$($files.Count) owners=1 capture=2 matches=1 invalidate=2 outsideReads=0 outsideWrites=0 refOut=0 escapes=0 negatives=$negative CSharp5Checks=$checks"
