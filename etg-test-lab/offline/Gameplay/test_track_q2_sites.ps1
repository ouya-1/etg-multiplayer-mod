#requires -Version 7.0
# Q2 / #2575. C# 5 projections only. No game references, emit, or temporary sources.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot 'helpers/GameplayOfflineCompilation.ps1')
$names='Highlight','Sources','HighlightScanCore'
$queries='Scans','DebrisSeen','GroundSeen','PedestalSeen','ShopSeen','PedestalHits','ShopHits','ChildGunHits'
$oldPattern='\bpickupHighlight('+($queries -join '|')+')\b'
$owner='private readonly PickupHighlightScanCore pickupHighlightScanCore = new PickupHighlightScanCore();'
function Check-Sites($text,$where){
    if($text -cmatch $oldPattern){throw "Q2 legacy field or proxy: $where"}
    if($where -notin $names -and $text -match '\bpickupHighlightScanCore\b'){throw "Q2 external access: $where"}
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
function Plugin($text,$type='EtgMultiplayerPlugin'){
    $idx=New-TestInputIndex -VirtualSource @(@{Path='check.cs'; Text=$text})
    $types=@($idx.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes().Where({
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
    }))
    if($types.Count -ne 1){throw 'Q2 plugin declaration'}
    $types[0]
}
function Scanner($text){
    $idx=New-TestInputIndex -VirtualSource @(@{Path='scanner.cs'; Text=$text})
    $root=$idx.Compilation.SyntaxTrees[0].GetRoot()
    $ns=$root.Members[0]
    if($root.Members.Count -ne 1 -or $root.ContainsDiagnostics -or $root.ContainsDirectives -or
       $ns -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
       $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1){throw 'W8 scanner shape'}
    $c=$ns.Members[0]
    if($c -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
       $c.Identifier.ValueText -cne 'NativePickupSourceScanner' -or ($c.Modifiers.Text -join ' ') -cne 'internal sealed' -or
       (@(Direct $c) -join ',') -cne 'pickupHighlightSeenIds'){throw 'W8 scanner shape'}
    $c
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
    (Named $node $name).ToString()
}
function Named($node,$name){
    $m=@($node.Members.Where({$_.Identifier.ValueText -ceq $name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)}))
    if($m.Count -ne 1){throw "Q2 missing or ambiguous $name"}
    $m[0]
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
$null=Check-Core $src.HighlightScanCore
$null=Scanner $src.Sources
$acqText=[IO.File]::ReadAllText($all.get_Item('EtgMultiplayerPickupAcquisition.cs'))
$acq=Plugin $acqText
$h=Plugin $src.Highlight 'PickupHighlightController'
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
Reject {Check-Core $src.HighlightScanCore.Replace('internal sealed','internal partial')} 'Q2 core shape'
Reject {Check-Core $src.HighlightScanCore.Replace('internal sealed','public sealed')} 'Q2 core shape'
Reject {Check-Core $src.HighlightScanCore.Replace('private long scans','public long scans')} 'Q2 private long'
Reject {Check-Core $src.HighlightScanCore.Replace('return scans; }','return scans; } set { scans = value; }')} 'Q2 read-only'
Reject {Scanner $src.Sources.Replace('private readonly HashSet<int> pickupHighlightSeenIds','private static readonly HashSet<int> pickupHighlightSeenIds')} 'W8 scanner shape'
# Project the real scan driver, dedupe, sort, log and harness reflection reader.
$readerFixtures=@()
$readers=foreach($reader in '../../support/restored-companions/DropInfoVisualHarness.cs','../../probes/RealPlayPickupSweep.cs'){
    $file=[IO.Path]::GetFileNameWithoutExtension($reader)
    $idx=New-TestInputIndex -SourceFiles @((Join-Path $PSScriptRoot $reader))
    $root=$idx.Compilation.SyntaxTrees[0].GetRoot()
    $t=$root.ToString()
    $n=if($file -eq 'DropInfoVisualHarness'){6}else{7}
    if($t -cmatch $oldPattern -or [regex]::Matches($t,'PickupScanReading\(scan, "(' + ($queries -join '|') + ')"\)').Count -ne $n){throw "Q2 harness $file"}
    # Exercise the caller's real owner lookup; injecting a counter into PickupScanReading
    # alone cannot detect a reader that still reflects over the wrong object.
    $class=$root.Members[0]
    $scan=@($class.DescendantNodes().Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'scan'}))
    if($scan.Count -ne 1){throw "Q2 reader scan acquisition: $file"}
    $impl=$class
    if($file -ceq 'RealPlayPickupSweep'){
        $common=New-TestInputIndex -SourceFiles @((Join-Path $PSScriptRoot '../../probes/RealPlayProbe.cs'))
        $impl=$common.Compilation.SyntaxTrees[0].GetRoot().Members[0]
        $helpers='Hidden','StateOwner','StateField','Field'
    }else{$helpers='Hidden','AnyMember','Field','FieldObject','Value'}
    $query=Member $class 'PickupScanReading'
    $readerFixtures+=("internal sealed class ${file}Reader { EtgMultiplayerPlugin mod; "+
        "internal ${file}Reader(EtgMultiplayerPlugin p){mod=p;} " +
        (($helpers | ForEach-Object {Member $impl $_}) -join [char]10)+[char]10+$query+
        ' internal long Ground(){'+$scan[0].ToString()+' return PickupScanReading(scan,"GroundSeen");} }')
    $query
}
if($readers[0] -cne $readers[1]){throw 'Q2 reader mismatch'}
# Compile the real scanner, candidate, counters, driver and room policy; only native scene objects are stubbed.
$sharing=Plugin ([IO.File]::ReadAllText($all.get_Item('EtgMultiplayerSharing.cs'))) 'PickupSharingService'
$roomHost=Plugin ([IO.File]::ReadAllText($all.get_Item('EtgMultiplayerCoinAttract.cs')))
$code=$src.Sources+[char]10+@'
namespace HarmonyLib {
    static class AccessTools {
        public static FieldInfo Field(Type type,string name) {
            return type.GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
        }
    }
}
namespace Dungeonator {
    class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SECRET } }
    class Area { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
    class SecretManager { public bool IsOpen; }
    class RoomHandler {
        public bool WasEverSecretRoom; public SecretManager secretRoomManager; public Area area;
        public readonly List<IPlayerInteractable> Items=new List<IPlayerInteractable>();
        readonly ReadOnlyCollection<IPlayerInteractable> view;
        public RoomHandler(){view=Items.AsReadOnly();}
        public ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables(){return view;}
    }
}
namespace UnityEngine {
    struct Vector2 {
        public float x,y; public RoomHandler room;
        public RoomHandler GetAbsoluteRoom(){return room;}
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2{x=a.x-b.x,y=a.y-b.y};}
    }
    class GameObject { public bool activeInHierarchy=true; public string name=""; }
    class Renderer { public bool enabled=true; public GameObject gameObject=new GameObject(); }
    class MeshRenderer:Renderer {} class SkinnedMeshRenderer:Renderer {}
    class Transform {
        public PickupObject pickup; public readonly List<Transform> children=new List<Transform>();
        public tk2dBaseSprite[] sprites=new tk2dBaseSprite[0]; public Renderer[] renderers=new Renderer[0];
        public int childCount {get{return children.Count;}}
        public Transform GetChild(int i){return children[i];}
        public T GetComponent<T>() where T:class{return pickup as T;}
        public void GetComponentsInChildren<T>(bool inactive, List<T> results) where T:class {
            results.Clear();
            if(typeof(T)==typeof(tk2dBaseSprite))results.AddRange((T[])(object)sprites);
            else if(typeof(T)==typeof(Renderer))results.AddRange((T[])(object)renderers);
            else throw new Exception("unclassified child type");
        }
    }
}
struct ColorReading { public float a; }
class tk2dBaseSprite {
    public Renderer renderer=new Renderer(); public ColorReading color=new ColorReading{a=1};
    public Transform transform=new Transform(); public Vector2 WorldCenter;
}
interface IPlayerInteractable {}
class PickupObject:IPlayerInteractable {
    public GameObject gameObject=new GameObject(); public Transform transform=new Transform(); public tk2dBaseSprite sprite;
    public int GetInstanceID(){return 999;}
}
class CurrencyPickup:PickupObject {}
class DebrisObject {
    public bool IsPickupObject=true; public tk2dBaseSprite sprite; public GameObject gameObject=new GameObject();
    public Transform transform=new Transform(); public PickupObject pickup; public int id;
    public T GetComponent<T>() where T:class{return pickup as T;} public int GetInstanceID(){return id;}
}
static class StaticReferenceManager { public static List<DebrisObject> AllDebris=new List<DebrisObject>(); }
class RewardPedestal:IPlayerInteractable {
    public GameObject gameObject=new GameObject(); public int id; public bool pickedUp; public PickupObject contents;
    private tk2dBaseSprite m_itemDisplaySprite; public void Show(tk2dBaseSprite sprite){m_itemDisplaySprite=sprite;}
    public int GetInstanceID(){return id;}
}
class ShopItemController:IPlayerInteractable {
    public GameObject gameObject=new GameObject(); public bool Acquired; public PickupObject item;
    public tk2dBaseSprite sprite; public int id; public int GetInstanceID(){return id;}
}
namespace EtgMultiplayer {
enum KeyCode { V }
interface IEtgDiagnosticsSink { void LogBoth(string text); }
public class EtgMultiplayerPlugin : PickupHighlightController.IHost {
    bool verboseLogs=true, sessionStarted=true,panelOpen,settlementPending,settlementFinalized;
    class Option {public KeyCode Value;} Option cfgPickupCycleKey;
    internal string line;
    void IEtgDiagnosticsSink.LogBoth(string text){line=text;}
    internal PickupHighlightController Probe(){return PickupHighlights;}
    public static void Run(){PickupHighlightController.Run();PickupHighlightController.VerifyReaders();}
'@
$code+=('PickupHighlightCandidate','PickupHighlightIncludeCurrency','PickupHighlightMinAlpha','PickupCycleKey','pickupHighlightCandidates',
    'pickupHighlightController','PickupHighlights','Verbose','SessionStarted','CycleBlocked','CycleKey','NativePickupRoomsMatch' |
    ForEach-Object {Member $acq $_}) -join [char]10
$code+=[char]10+(Member $roomHost 'PickupShareRoomMatch')+"} internal static class PickupSharingService {"
$code+=(Member $sharing 'PickupShareRoomMatch')+[char]10+(Member $sharing 'IsOpenedSecretRoom')+"} internal sealed class PickupHighlightController {"
$code+=('IHost','owner','pickupHighlightCandidates','PickupHighlightController','PickupHighlightRadius','PickupHighlightLogInterval',
    'PickupHighlightCandidateOrder','pickupHighlightLocalState','pickupHighlightSelection','pickupHighlightManual','pickupHighlightApplied',
    'PickupHighlightLocalState','ComparePickupHighlightCandidates','CollectPickupHighlightCandidates','EmitPickupHighlightLine' |
    ForEach-Object {Member $h $_}) -join [char]10
$code+=[char]10+$realOwner[0].ToString()+[char]10+$readers[0]+[char]10+'object pickupHighlight; string line {get{return ((EtgMultiplayerPlugin)owner).line;}}'
$code+=@'
    static tk2dBaseSprite Sprite(RoomHandler room,float x){return new tk2dBaseSprite{WorldCenter=new Vector2{x=x,room=room}};}
    static DebrisObject Ground(int id,RoomHandler room,float x,bool child,PickupObject item) {
        var sprite=Sprite(room,x); item.sprite=sprite;
        var d=new DebrisObject{id=id,sprite=sprite};
        if(child)d.transform.children.Add(new Transform{pickup=item}); else d.pickup=item;
        return d;
    }
    static RewardPedestal Ped(int id,PickupObject item,tk2dBaseSprite shown){
        var p=new RewardPedestal{id=id,contents=item}; p.Show(shown); return p;
    }
    static ShopItemController Shop(int id,PickupObject item,tk2dBaseSprite shown){
        return new ShopItemController{id=id,item=item,sprite=shown};
    }
    static void Populate(RoomHandler room){
        var debris=StaticReferenceManager.AllDebris; debris.Clear(); room.Items.Clear();
        debris.Add(Ground(5,room,2,true,new PickupObject()));
        debris.Add(Ground(5,room,1.5f,true,new PickupObject()));
        var root=Ground(6,room,1,false,new PickupObject()); debris.Add(root);
        debris.Add(null); debris.Add(new DebrisObject{IsPickupObject=false});
        var inactive=Ground(10,room,0,false,new PickupObject()); inactive.gameObject.activeInHierarchy=false; debris.Add(inactive);
        debris.Add(Ground(11,room,0,false,new CurrencyPickup()));
        debris.Add(Ground(12,new RoomHandler(),0,false,new PickupObject()));
        room.Items.Add(Ped(5,root.pickup,Sprite(room,0))); room.Items.Add(Ped(20,root.pickup,Sprite(room,3)));
        room.Items.Add(Shop(5,root.pickup,Sprite(room,0))); room.Items.Add(Shop(6,root.pickup,Sprite(room,0)));
        room.Items.Add(Shop(21,root.pickup,Sprite(room,3)));
    }
    static void Filters(PickupHighlightController p,RoomHandler room) {
        var debris=StaticReferenceManager.AllDebris; debris.Clear(); room.Items.Clear();
        var root=Ground(30,room,2.5f,false,new PickupObject()); debris.Add(root);
        // Three visible sources share one pickup template, never the presentation's ID or sprite.
        var pedestal=Ped(22,root.pickup,Sprite(room,2.5f)); room.Items.Add(pedestal);
        var shop=Shop(11,root.pickup,Sprite(room,2.5f)); room.Items.Add(shop);
        var sold=Shop(88,root.pickup,Sprite(room,0)); sold.Acquired=true; room.Items.Add(sold);
        var taken=Ped(87,root.pickup,Sprite(room,0)); taken.pickedUp=true; room.Items.Add(taken);
        var hidden=Sprite(room,0); hidden.color.a=0.01f; room.Items.Add(Shop(80,root.pickup,hidden));
        room.Items.Add(Ped(81,root.pickup,null)); room.Items.Add(Shop(82,root.pickup,Sprite(null,0)));
        var coin=new CurrencyPickup{sprite=Sprite(room,0)};
        room.Items.Add(Ped(83,coin,Sprite(room,0))); room.Items.Add(Shop(84,coin,Sprite(room,0)));
        var ambiguous=Ground(90,room,0,true,new PickupObject());
        ambiguous.transform.children.Add(new Transform{pickup=new PickupObject{sprite=Sprite(room,0)}});
        debris.Add(ambiguous);
        var closed=new RoomHandler{WasEverSecretRoom=true,secretRoomManager=new SecretManager()};
        debris.Add(Ground(42,closed,1,false,new PickupObject()));
        var mesh=Ground(40,room,0,false,new PickupObject()); mesh.sprite.renderer.enabled=false;
        var r=new MeshRenderer(); r.gameObject.name="Shadow Display"; mesh.transform.renderers=new Renderer[]{r}; debris.Add(mesh);
        p.CollectPickupHighlightCandidates(new Vector2(),room); var l=p.pickupHighlightCandidates; var c=p.pickupHighlightScanCore;
        if(l.Count!=3 || l[0].instanceId!=11 || l[1].instanceId!=22 || l[2].instanceId!=30 ||
           l[0].native!=shop || l[1].native!=pedestal || l[2].pickup!=root.pickup ||
           l[0].sprite!=shop.sprite || c.GroundSeen!=1 || c.PedestalSeen!=2 || c.ShopSeen!=3 ||
           c.PedestalHits!=1 || c.ShopHits!=1 || c.ChildGunHits!=0)throw new Exception("identity/filter/alpha/tie/boundary");
        r.gameObject.name="Visible Body"; closed.secretRoomManager.IsOpen=true;
        p.CollectPickupHighlightCandidates(new Vector2(),room);
        if(l.Count!=5 || l[0].instanceId!=40 || l[1].instanceId!=42 || c.GroundSeen!=3)throw new Exception("mesh/open-secret policy");
        // Warm the actual borrowed-output collector with three ground hits, including a duplicate.
        debris.Clear(); room.Items.Clear();
        debris.Add(Ground(3,room,1,false,new PickupObject())); debris.Add(Ground(3,room,0,false,new PickupObject()));
        debris.Add(Ground(4,room,1,false,new PickupObject()));
        var scanner=p.pickupHighlightLocalState.Sources;
        for(int i=0;i<128;i++){l.Clear();c.BeginScan();scanner.Collect(new Vector2(),room,6.25f,l,c);}
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++){l.Clear();c.BeginScan();scanner.Collect(new Vector2(),room,6.25f,l,c);}
        long used=GC.GetAllocatedBytesForCurrentThread()-before;
        if(used!=0 || l.Count!=2 || l[0].instanceId!=3 || l[0].distanceSquared!=1 || c.GroundSeen!=3)
            throw new Exception("scanner hot-loop bytes="+used);
    }
    public static void Run() {
        var host=new EtgMultiplayerPlugin(); var p=host.Probe(); var b=new EtgMultiplayerPlugin().Probe(); var room=new RoomHandler();
        if(!Object.ReferenceEquals(p,host.Probe()) || Object.ReferenceEquals(p,b))throw new Exception("controller ownership");
        var c=p.pickupHighlightScanCore;
        if(Object.ReferenceEquals(p.pickupHighlightLocalState.Sources,b.pickupHighlightLocalState.Sources))
            throw new Exception("shared scanner");
        var idSet=typeof(NativePickupSourceScanner).GetField("pickupHighlightSeenIds",BindingFlags.Instance|BindingFlags.NonPublic);
        object original=idSet.GetValue(p.pickupHighlightLocalState.Sources);
        if(original==null || Object.ReferenceEquals(original,idSet.GetValue(b.pickupHighlightLocalState.Sources)))throw new Exception("shared ID set");
        p.EmitPickupHighlightLine(1);
        if(c.Scans!=0 || !p.line.Contains(" scans=0 hitPeak=0 debris=0 "))throw new Exception("no scan");
        Populate(room); p.CollectPickupHighlightCandidates(new Vector2(),room);
        if(c.Scans!=1)throw new Exception("scan not started");
        if(c.ShopSeen!=3 || c.ShopHits!=2)throw new Exception("shop visits vs hits");
        if(c.GroundSeen!=3)throw new Exception("foreign room admitted");
        if(p.pickupHighlightCandidates.Exists(entry=>entry.instanceId==999))throw new Exception("template instead of pedestal");
        if(p.pickupHighlightCandidates.Count!=2 || p.pickupHighlightCandidates[0].instanceId!=6 ||
           p.pickupHighlightCandidates[1].distanceSquared!=4)throw new Exception("stable first hit");
        string suffix=" debris=8 srcGround=3 srcPedestal=2 srcShop=3 hitPedestal=1 hitShop=2 hitChildGun=2";
        p.EmitPickupHighlightLine(11);
        if(!p.line.Contains(" srcGround=3 "))throw new Exception("ground log label");
        if(!p.line.EndsWith(" scans=1 hitPeak=2"+suffix))throw new Exception(p.line);
        p.EmitPickupHighlightLine(21);
        if(!p.line.EndsWith(" scans=1 hitPeak=0"+suffix))throw new Exception("log reset");
        if(PickupScanReading(c,"GroundSeen")!=3)throw new Exception("reflection");
        try { PickupScanReading(null,"Scans");throw new Exception("missing owner"); }catch(MissingMemberException) {}
        try { PickupScanReading(c,"Unknown");throw new Exception("missing query"); }catch(MissingMemberException) {}
        StaticReferenceManager.AllDebris.Clear(); room.Items.Clear();
        p.CollectPickupHighlightCandidates(new Vector2(),room);
        if(c.Scans!=2 || c.DebrisSeen!=0 || c.GroundSeen!=0 || c.PedestalSeen!=0 || c.ShopSeen!=0 ||
           c.PedestalHits!=0 || c.ShopHits!=0 || c.ChildGunHits!=0 || p.pickupHighlightCandidates.Count!=0 ||
           b.pickupHighlightScanCore.Scans!=0)throw new Exception("empty/reset/isolation");
        Populate(room); p.CollectPickupHighlightCandidates(new Vector2(),room);
        if(c.Scans!=3 || p.pickupHighlightCandidates.Count!=2 ||
           !Object.ReferenceEquals(original,idSet.GetValue(p.pickupHighlightLocalState.Sources)))throw new Exception("dedupe lifetime");
        c.SetDebrisCount(9); c.SetDebrisCount(8); c.AddGroundHits(1); c.AddGroundHits(2);
        if(c.DebrisSeen!=8 || c.GroundSeen!=6)throw new Exception("replacement vs cumulative readings");
        Filters(p,room);
        for(int i=0;i<128;i++) TickCore(c);
        long start=c.Scans, sum=0;
        long bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++) sum+=TickCore(c);
        bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        if(bytes!=0 || sum!=8192*(start+7)+8192L*8193/2) throw new Exception("core hot-loop bytes="+bytes+" sum="+sum);
    }
    public static void VerifyReaders() {
        var host=new EtgMultiplayerPlugin(); var p=host.Probe(); var room=new RoomHandler();
        Populate(room);p.CollectPickupHighlightCandidates(new Vector2(),room);
        if(new DropInfoVisualHarnessReader(host).Ground()!=3)throw new Exception("DropInfoVisualHarness: wrong reading");
        if(new RealPlayPickupSweepReader(host).Ground()!=3)throw new Exception("RealPlayPickupSweep: wrong reading");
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
$code+=[char]10+$src.HighlightScanCore+[char]10+'namespace EtgMultiplayer {'+($readerFixtures -join [char]10)+'}'
Invoke-H2Fixture 'PickupScan' $code @() -Library
'PASS Q2/W8: real namespace scanner/driver/room policy + native stubs, 8192 warmed ground/dedupe scans allocatedBytes=0; 8192 warmed core ticks allocatedBytes=0'
foreach($mutation in @(
    @('counters.SeeShop();','counters.HitShop();','shop visits vs hits'),
    @('" srcGround="','" srcShop="','ground log label'),
    @('pickupHighlightScanCore.BeginScan();','','scan not started'),
    @('pedestal.GetInstanceID()', 'contents.GetInstanceID()', 'template instead of pedestal'),
    @('if (!pickupHighlightSeenIds.Add(candidate.instanceId)) continue;', 'pickupHighlightSeenIds.Add(candidate.instanceId);','stable first hit'),
    @('return PickupShareRoomMatch(playerRoom, pickupRoom);','return true;','foreign room admitted')
)) {
    if($code.Split([string]$mutation[0],[StringSplitOptions]::None).Count -ne 2){throw "Ambiguous mutation: $($mutation[2])"}
    $changed=$code.Replace($mutation[0],$mutation[1])
    try { Invoke-H2Fixture "PickupScan$negative" $changed @() -Library }
    catch {
        if($_.Exception.GetBaseException().Message -cne $mutation[2]){throw}
        $negative++
        continue
    }
    throw "Missed mutation: $($mutation[2])"
}
"PASS Q2/W8: native source/ID/currency/alpha/room/mesh/child/first-hit/tie, log/reset/isolation; both harness lookups (not launched); $negative mutations + 2 missing-member controls"
