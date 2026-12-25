#requires -Version 7.0
# #2999: compile the production controller, scanner, scan counters, real host adapters and
# display/share selection readers in memory. Stub native observations, not selection or cleanup.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'helpers/GameplayOfflineCompilation.ps1')
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$loot = 'src/Gameplay/ItemsAndOther/Loot'
$ui = 'src/Gameplay/ItemsAndOther/UI'
$hi = "$loot/EtgMultiplayerPickupHighlight.cs"
$ac = "$loot/EtgMultiplayerPickupAcquisition.cs"
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
function ReadNode([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot().Members[0]
}
function Source([string]$path) { [IO.File]::ReadAllText((Get-TestInputPlainItem (Join-Path $repo $path)).FullName) }
function Named($node,[string]$name) {
    $m = @($node.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($m.Count -ne 1) { throw "Expected one $name in $($node.Identifier.ValueText), got $($m.Count)" }
    $m[0]
}
function Tokens($node) { $node.DescendantTokens().Text -join ' ' }

$live = Source $hi
$current = ReadNode $live
$plugin = (ReadNode (Source $ac)).Members[0]
$core = $current.Members[0]
$kept = 'PickupHighlightCandidate','PickupHighlightIncludeCurrency','PickupHighlightMinAlpha','PickupCycleKey','pickupHighlightCandidates'
foreach ($p in 'pickupHighlightSelection','pickupHighlightManual') {
    $property=Named $plugin $p
    if ($property.AccessorList.Accessors.Count -ne 1 -or $property.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "Writable $p" }
}
# A caller must not be able to mutate the candidates by obtaining a collection from the controller.
foreach ($m in $core.Members) {
    if ($m.Modifiers.Text -notcontains 'private' -and ($m.ReturnType,$m.Type,$m.Declaration.Type -join ' ') -cmatch 'List<') { throw 'Mutable list exposed' }
}

$adapters = ($kept + @('pickupHighlightController','PickupHighlights','CycleBlocked','CycleKey','Verbose','SessionStarted',
    'pickupHighlightSelection','pickupHighlightManual','TickPickupHighlight','TryGetSelectedPickupHighlight','NativePickupRoomsMatch') |
    ForEach-Object { (Named $plugin $_).ToString() }) -join [char]10
$claims=(ReadNode (Source 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerCurrencyClaims.cs')).Members[0]
$panel=(ReadNode (Source "$ui/EtgMultiplayerMinimapDockDrop.cs")).Members[0]
$diag=(ReadNode (Source 'src/Diagnostics/EtgMultiplayerRoomVisibilityDiagnostics.cs')).Members[0]
$sharingHost = (ReadNode (Source 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerCoinAttract.cs')).Members[0]
$shareForward = Named $sharingHost 'PrivatePickupToShare'
if ((Tokens $shareForward.Body) -cne '{ return CurrencyClaims . PrivatePickupToShare < NetPickup , SharingPort > ( new SharingPort ( this ) ) ; }') {
    throw 'Detached sharing selection port'
}
$sharePort = Named $sharingHost 'SharingPort'
$availability = Named $sharePort 'CanUse'
if ((Tokens $availability.Body) -cne '{ return global :: EtgMultiplayer . CurrencyClaimCoordinator . CanUsePickupSharing ( Host ) ; }') {
    throw 'Detached sharing availability port'
}
$shareBody = (Named $claims 'PrivatePickupToShare').Body.ToString()
# Close the production generic selector over the offline NetPickup and use the live row
# facade. Availability and automatic nearest remain the same existing native doubles.
$readers = @(
    'private struct SharingPort {'
    foreach($n in 'p','SharingPort','Manual','Selected','LocalOwner','Owner','Claimed','PendingClaim','Active','Position','Room') {
        (Named $sharePort $n).ToString()
    }
    'public bool CanUse(){return p.CanUsePickupSharing();} }'
    ('private NetPickup PrivatePickupToShare() { var p = new SharingPort(this); ' +
        $shareBody.Substring(1).Replace('T entry;', 'NetPickup entry;').Replace('NearestPrivatePickup<T, P>(p)', 'NearestPrivatePickup()'))
    (Named $sharingHost 'PickupShareRoomMatch').ToString()
    (Named $panel 'DropInfoSelectionText').ToString()
    (Named $diag 'LogBoth').ToString()
) -join [char]10
$units = @("$loot/EtgMultiplayerPickupSources.cs","$loot/EtgMultiplayerPickupHighlightScanCore.cs",
    "$loot/EtgMultiplayerSharing.cs",'src/Runtime/EtgPluginContext.cs') | ForEach-Object { Join-Path $repo $_ }
$fixture = @'
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using Dungeonator;
using UnityEngine;
using PickupHighlightCandidate = EtgMultiplayer.EtgMultiplayerPlugin.PickupHighlightCandidate;

namespace HarmonyLib {
    static class AccessTools {
        public static FieldInfo Field(Type t,string name) { return t.GetField(name, BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); }
    }
}
namespace UnityEngine {
    class Object {
        public string name;
        public bool destroyed;
        public int destroys;
        public static void Destroy(Object o) { o.destroys++; o.destroyed=true; }
        public static bool operator ==(Object a,Object b) {
            if (ReferenceEquals(a,null)) return ReferenceEquals(b,null)||b.destroyed;
            if (ReferenceEquals(b,null)) return a.destroyed;
            return ReferenceEquals(a,b);
        }
        public static bool operator !=(Object a,Object b) { return !(a==b); }
        public override bool Equals(object x) { return ReferenceEquals(this,x); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    struct Vector2 {
        public float x,y; public RoomHandler room;
        public static Vector2 zero {get{return new Vector2();}}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator -(Vector2 a,Vector2 b) {return new Vector2{x=a.x-b.x,y=a.y-b.y};}
        public RoomHandler GetAbsoluteRoom(){return room;}
    }
    struct Color {
        public int rgb; public float a;
        public static Color white {get{return new Color{rgb=255,a=1};}}
        public static Color black {get{return new Color{rgb=0,a=1};}}
    }
    class Material : Object {
        public int rgb=77,writes; public float cutoff,alpha=1f;
        public Color GetColor(string k){if(k!="_OverrideColor")throw new Exception(k);return new Color{rgb=rgb,a=alpha};}
        public float GetFloat(string k){if(k!="_LuminanceCutoff")throw new Exception(k);return cutoff;}
        public void SetFloat(string k,float v){if(k!="_LuminanceCutoff")throw new Exception(k);cutoff=v;writes++;}
        public void SetColor(string k,Color v){if(k!="_OverrideColor")throw new Exception(k);rgb=v.rgb;alpha=v.a;writes++;}
    }
    static class Time { public static float unscaledTime; }
    static class Mathf { public static float Sqrt(float x){return (float)Math.Sqrt(x);} }
    enum KeyCode { None, V, K }
    static class Input { public static KeyCode down; public static int reads; public static bool GetKeyDown(KeyCode k){reads++;return down==k;} }
    class GameObject : Object { public bool activeInHierarchy=true; }
    class Renderer { public bool enabled=true; public GameObject gameObject=new GameObject(); }
    class MeshRenderer : Renderer {} class SkinnedMeshRenderer : Renderer {}
    class Transform {
        public int childCount {get{return 0;}}
        public Transform GetChild(int i){throw new IndexOutOfRangeException();}
        public T GetComponent<T>() where T:class {return null;}
        public T[] GetComponentsInChildren<T>(bool includeInactive){return new T[0];}
    }
}
namespace Dungeonator {
    class PrototypeDungeonRoom { public enum RoomCategory {NORMAL,SECRET} }
    class Area {public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;}
    class Secret { public bool IsOpen; }
    class RoomHandler {
        public bool WasEverSecretRoom; public Secret secretRoomManager; public Area area;
        public static readonly List<IPlayerInteractable> unassignedInteractableObjects=new List<IPlayerInteractable>();
        public readonly List<IPlayerInteractable> items=new List<IPlayerInteractable>();
        readonly ReadOnlyCollection<IPlayerInteractable> view;
        public RoomHandler(){view=items.AsReadOnly();}
        public ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables(){return view;}
        public bool IsRegistered(IPlayerInteractable item){return items.Contains(item);}
    }
    class DebugSettings { public bool DISABLE_OUTLINES; }
    class Dungeon { public DebugSettings debugSettings=new DebugSettings(); }
}
class tk2dBaseSprite : UnityEngine.Object {
    public Renderer renderer = new Renderer(); public Color color = Color.white; public Vector2 WorldCenter;
    public Transform transform = new Transform(); public Material outline; public int adds,removes;
}
static class SpriteOutlineManager {
    public static Material GetOutlineMaterial(tk2dBaseSprite s){return s.outline;}
    public static void AddOutlineToSprite(tk2dBaseSprite s,Color c,float z){
        if(s.outline!=null || c.rgb!=255 || z!=0.1f)throw new Exception("bad creation");
        s.outline=new Material();s.adds++;
    }
    public static void RemoveOutlineFromSprite(tk2dBaseSprite s,bool flag){
        if(flag || s.outline==null)throw new Exception("bad removal");
        s.removes++;s.outline=null;
    }
}
interface IPlayerInteractable {float GetOverrideMaxDistance();float GetDistanceToPoint(Vector2 p);}
class Interactable : UnityEngine.Object,IPlayerInteractable {
    public GameObject gameObject=new GameObject(); public int id; public float nativeDistance=2f,maxDistance;
    public int GetInstanceID(){return id;}
    public float GetDistanceToPoint(Vector2 p){return nativeDistance;}
    public float GetOverrideMaxDistance(){return maxDistance;}
}
class PickupObject : Interactable { public tk2dBaseSprite sprite; public Transform transform=new Transform(); public int PickupObjectId {get{return id;}} }
class CurrencyPickup : PickupObject {}
class DebrisObject {
    public bool IsPickupObject=true; public GameObject gameObject=new GameObject(); public Transform transform=new Transform();
    public tk2dBaseSprite sprite; public PickupObject pickup; public int id;
    public int GetInstanceID(){return id;} public T GetComponent<T>() where T:class{return pickup as T;}
}
static class StaticReferenceManager { public static readonly List<DebrisObject> AllDebris=new List<DebrisObject>(); }
class RewardPedestal : Interactable { public bool pickedUp; public PickupObject contents; private tk2dBaseSprite m_itemDisplaySprite; public void Show(tk2dBaseSprite s){m_itemDisplaySprite=s;} }
class ShopItemController : Interactable { public bool Acquired; public PickupObject item; public tk2dBaseSprite sprite; }
enum PlayerInputState {AllInput,FoyerInputOnly,Other}
class PlayerController { public object specRigidbody=new object(); public RoomHandler CurrentRoom; public Vector2 CenterPosition; public bool IsInputOverridden; public PlayerInputState CurrentInputState; }
class GameManager {
    public static GameManager Instance; public static bool HasInstance {get{return Instance!=null;}}
    public Dungeon Dungeon=new Dungeon(); public PlayerController PrimaryPlayer=new PlayerController(); public bool IsLoadingLevel,IsPaused;
}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin __BASES__ {
    __ADAPTERS__
    __READERS__
    bool panelOpen,settlementPending,settlementFinalized,verboseLogs,sessionStarted;
    sealed class Option {public KeyCode Value;}
    Option cfgPickupCycleKey;
    readonly List<string> log=new List<string>();
    void LogBoth(string s){log.Add(s);}
    class NetPickup {public Guid owner;public bool claimed,pendingClaim;public Vector2 position;}
    readonly Guid participantId=Guid.NewGuid();
    readonly Dictionary<RewardPedestal,NetPickup> pedestalPickups=new Dictionary<RewardPedestal,NetPickup>();
    readonly Dictionary<int,NetPickup> netPickupsByObject=new Dictionary<int,NetPickup>();
    readonly NetPickup automatic=new NetPickup(); bool usable=true;
    bool CanUsePickupSharing(){return usable;}
    NetPickup NearestPrivatePickup(){return automatic;}
    static bool PickupPresentationActive(NetPickup entry){return true;}

    static int checks;
    static void Check(bool ok,string label){if(!ok) throw new Exception(label);checks++;}
    static RoomHandler World(){
        StaticReferenceManager.AllDebris.Clear();RoomHandler.unassignedInteractableObjects.Clear();
        GameManager.Instance=new GameManager();
        return GameManager.Instance.PrimaryPlayer.CurrentRoom=new RoomHandler();
    }
    static tk2dBaseSprite Sprite(RoomHandler room,float x){return new tk2dBaseSprite{WorldCenter=new Vector2{x=x,room=room}};}
    static DebrisObject Ground(RoomHandler r,int id,float x,PickupObject item){
        var s=Sprite(r,x);item.id=id+1000;item.sprite=s;
        var d=new DebrisObject{id=id,pickup=item,sprite=s};StaticReferenceManager.AllDebris.Add(d);return d;
    }
    static void Frame(EtgMultiplayerPlugin p,float t,KeyCode key){
        Time.unscaledTime=t;Input.down=key;p.TickPickupHighlight();Input.down=KeyCode.None;
    }
    static bool Selected(EtgMultiplayerPlugin p,int id,int at,bool manual){
        PickupHighlightCandidate c;
        return p.TryGetSelectedPickupHighlight(out c) && c.instanceId==id && p.pickupHighlightSelection==at && p.pickupHighlightManual==manual;
    }
    static void SelectionCases(){
        var r=World();var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();
        var nine=Ground(r,9,1,new PickupObject());var seven=Ground(r,7,1,new PickupObject());
        var edge=Ground(r,11,2.5f,new PickupObject());Ground(r,12,2.501f,new PickupObject());
        Ground(r,13,0,new CurrencyPickup());Ground(new RoomHandler(),14,0,new PickupObject());
        var hidden=Ground(r,15,0,new PickupObject());hidden.sprite.color=new Color{a=0.01f};
        var list=p.pickupHighlightCandidates;
        Check(!ReferenceEquals(list,q.pickupHighlightCandidates) && list.Count==0 && !q.pickupHighlightManual && q.pickupHighlightSelection==-1,"initial isolation");
        __INSTANCE_CHECK__
        Frame(p,0,KeyCode.None);
        Check(Selected(p,7,0,false),"tie by instance ID");
        Check(list.Count==3 && list[1].instanceId==9 && list[2].instanceId==11 && list[2].distanceSquared==6.25f,"radius and filters");
        Check(p.DropInfoSelectionText()=="1/3" && p.PrivatePickupToShare()==p.automatic && seven.sprite.outline!=null,"panel, outline and auto share");
        var e = new NetPickup{position=nine.sprite.WorldCenter,owner=p.participantId};
        p.netPickupsByObject.Add(nine.pickup.GetInstanceID(),e);
        Frame(p,0.001f,KeyCode.V);
        Check(Selected(p,9,1,true) && p.DropInfoSelectionText()=="2/3" && p.PrivatePickupToShare()==e && nine.sprite.outline!=null,"manual selection and share");
        e.pendingClaim=true;Check(p.PrivatePickupToShare()==null,"manual unavailable is not automatic");e.pendingClaim=false;
        nine.sprite.WorldCenter=new Vector2{x=0.25f,room=r};
        Frame(p,0.049f,KeyCode.None);
        Check(Selected(p,9,1,true) && list[0].instanceId==7,"no scan before 0.05");
        Frame(p,0.05f,KeyCode.None);
        Check(Selected(p,9,0,true) && p.DropInfoSelectionText()=="1/3" && p.PrivatePickupToShare()==e,"exact scan deadline: retain manual ID across reorder");
        StaticReferenceManager.AllDebris.Remove(nine);
        Frame(p,0.11f,KeyCode.None);
        Check(Selected(p,7,0,false) && p.PrivatePickupToShare()==p.automatic,"missing manual ID restores nearest");
        Frame(p,0.12f,KeyCode.V);Check(Selected(p,11,1,true),"cycle to edge");
        Frame(p,0.13f,KeyCode.V);Check(Selected(p,7,0,false) && object.ReferenceEquals(p.pickupHighlightCandidates,list),"cycle to zero restores nearest");
        Check(q.pickupHighlightCandidates.Count==0 && q.pickupHighlightSelection==-1,"second plugin still empty");
        int reads=Input.reads;
        p.panelOpen=true;Frame(p,0.131f,KeyCode.V);p.panelOpen=false;
        p.settlementPending=true;Frame(p,0.132f,KeyCode.V);p.settlementPending=false;
        p.settlementFinalized=true;Frame(p,0.133f,KeyCode.V);p.settlementFinalized=false;
        GameManager.Instance.PrimaryPlayer.IsInputOverridden=true;Frame(p,0.134f,KeyCode.V);GameManager.Instance.PrimaryPlayer.IsInputOverridden=false;
        GameManager.Instance.PrimaryPlayer.CurrentInputState=PlayerInputState.Other;Frame(p,0.135f,KeyCode.V);
        Check(reads==Input.reads && Selected(p,7,0,false),"blocked input not polled");
        p.cfgPickupCycleKey=new Option{Value=KeyCode.K};GameManager.Instance.PrimaryPlayer.CurrentInputState=PlayerInputState.FoyerInputOnly;
        Frame(p,0.136f,KeyCode.V);Check(Selected(p,7,0,false),"old binding rejected");
        Frame(p,0.137f,KeyCode.K);Check(Selected(p,11,1,true),"new binding read at use");
        GameManager.Instance.IsPaused=true;var retained=edge.sprite.outline;int writes=retained.writes;
        Frame(p,0.2f,KeyCode.K);PickupHighlightCandidate c;
        Check(list.Count==0 && p.pickupHighlightSelection==-1 && !p.pickupHighlightManual && !p.TryGetSelectedPickupHighlight(out c),"pause empties panel");
        Check(edge.sprite.outline==retained && retained.writes==writes && !retained.destroyed,"pause does not retract outline");
        GameManager.Instance.IsPaused=false;Frame(p,0.21f,KeyCode.None);
        Check(Selected(p,7,0,false),"resume nearest");
    }
    static void MaterialCases(bool existing){
        var r=World();var p=new EtgMultiplayerPlugin();var item=new PickupObject();var source=Ground(r,17,0.5f,item);
        var s=source.sprite;
        if(existing)s.outline=new Material{cutoff=0.37f};
        Frame(p,0,KeyCode.None);var bound=s.outline;
        Check(bound!=null && bound.rgb==255 && bound.cutoff==0 && s.adds==(existing?0:1),"bind original or create once");
        var foreign=new Material{rgb=93,cutoff=0.69f};s.outline=foreign;int before=bound.writes;
        GameManager.Instance.Dungeon.debugSettings.DISABLE_OUTLINES=true;Frame(p,0.01f,KeyCode.None);
        Check(s.outline==foreign && foreign.writes==0 && foreign.destroys==0 && foreign.rgb==93 && foreign.cutoff==0.69f &&
            bound.writes==before && bound.destroys==0 && s.removes==0,"foreign release is read-only");
        Check(Selected(p,17,0,false),"disabling outlines keeps panel target");

        r=World();p=new EtgMultiplayerPlugin();item=new PickupObject{nativeDistance=0.75f};s=Ground(r,18,0.75f,item).sprite;
        if(existing){s.outline=new Material{cutoff=0.44f};RoomHandler.unassignedInteractableObjects.Add(item);}
        else r.items.Add(item);
        Frame(p,0,KeyCode.None);bound=s.outline;before=bound.writes;
        StaticReferenceManager.AllDebris.Clear();Frame(p,0.06f,KeyCode.None);
        Check(s.outline==bound && s.removes==0 && bound.destroys==0 && bound.writes==before && bound.rgb==255,"native-lit is not retracted");
        Check(p.DropInfoSelectionText()=="0/0","no selection after leaving");

        r=World();p=new EtgMultiplayerPlugin();item=new PickupObject{nativeDistance=1f};s=Ground(r,19,1,item).sprite;r.items.Add(item);
        if(existing)s.outline=new Material{rgb=29,alpha=0.625f,cutoff=0.4375f};
        Frame(p,0,KeyCode.None);bound=s.outline;
        StaticReferenceManager.AllDebris.Clear();Frame(p,0.06f,KeyCode.None);Frame(p,0.07f,KeyCode.None);
        if(existing)Check(s.outline==bound && bound.rgb==29 && bound.alpha==0.625f && bound.cutoff==0.4375f && bound.destroys==0 && s.removes==0,
            "borrowed material restores original color and cutoff");
        else Check(s.outline==null && bound.destroys==1 && s.removes==1,"remove only owned once");

        r=World();p=new EtgMultiplayerPlugin();s=Ground(r,20,1,new PickupObject()).sprite;
        if(existing)s.outline=new Material{cutoff=0.75f};
        Frame(p,0,KeyCode.None);bound=s.outline;s.destroyed=true;
        Frame(p,0.01f,KeyCode.None);
        PickupHighlightCandidate gone;
        Check(!p.TryGetSelectedPickupHighlight(out gone) && bound.destroys==(existing?0:1) && s.removes==0,"Unity-null stale sprite destroys only owned material");
    }
    static void BorrowedColorCases(){
        var room=World();var plugin=new EtgMultiplayerPlugin();var item=new PickupObject{nativeDistance=0.5f};
        var sprite=Ground(room,21,0.5f,item).sprite;room.items.Add(item);
        sprite.outline=new Material{rgb=255};Frame(plugin,0,KeyCode.None);
        item.nativeDistance=2f;StaticReferenceManager.AllDebris.Clear();Frame(plugin,0.06f,KeyCode.None);
        Check(sprite.outline.rgb==0,"native temporary white must not stick");
        room=World();plugin=new EtgMultiplayerPlugin();sprite=Ground(room,22,2,new PickupObject()).sprite;
        sprite.outline=new Material{rgb=51,cutoff=0.5f};Frame(plugin,0,KeyCode.None);
        sprite.outline.rgb=97;sprite.outline.cutoff=0.25f;
        StaticReferenceManager.AllDebris.Clear();Frame(plugin,0.06f,KeyCode.None);
        Check(sprite.outline.rgb==97 && sprite.outline.cutoff==0.25f,"later material writer retains control");
        var pooled=sprite.outline;
        pooled.rgb=38;pooled.alpha=0.5f;pooled.cutoff=0.125f;
        var next=Ground(room,24,2,new PickupObject());next.sprite=next.pickup.sprite=sprite;
        Frame(plugin,0.12f,KeyCode.None);
        Check(Selected(plugin,24,0,false) && pooled.rgb==255 && pooled.cutoff==0,"reused sprite binds the next pickup");
        StaticReferenceManager.AllDebris.Clear();Frame(plugin,0.18f,KeyCode.None);
        Check(sprite.outline==pooled && pooled.rgb==38 && pooled.alpha==0.5f && pooled.cutoff==0.125f && pooled.destroys==0,
            "reused outline restores only the new borrower's values");
        foreach(bool changeColor in new[]{true,false})
        foreach(bool changeCutoff in new[]{true,false})
        foreach(bool reassert in new[]{true,false}){
            if(!changeColor && !changeCutoff)continue;
            room=World();plugin=new EtgMultiplayerPlugin();sprite=Ground(room,23,2,new PickupObject()).sprite;
            var borrowed=new Material{rgb=51,alpha=0.75f,cutoff=0.5f};sprite.outline=borrowed;
            Frame(plugin,0,KeyCode.None);
            Check(borrowed.rgb==255 && borrowed.alpha==1 && borrowed.cutoff==0,"borrow before external edit");
            if(changeColor){borrowed.rgb=97;borrowed.alpha=0.375f;}
            if(changeCutoff)borrowed.cutoff=0.25f;
            if(reassert){
                Frame(plugin,0.01f,KeyCode.None);
                Check(borrowed.rgb==255 && borrowed.alpha==1 && borrowed.cutoff==0,"reassert after external edit");
                Frame(plugin,0.02f,KeyCode.None);
            }
            StaticReferenceManager.AllDebris.Clear();Frame(plugin,0.06f,KeyCode.None);
            Check(sprite.outline==borrowed && borrowed.destroys==0 && sprite.removes==0 &&
                borrowed.rgb==(changeColor?97:51) && borrowed.alpha==(changeColor?0.375f:0.75f) &&
                borrowed.cutoff==(changeCutoff?0.25f:0.5f),
                "restore latest external values: color="+changeColor+" cutoff="+changeCutoff+" reassert="+reassert);
        }
    }
    static void ReassertAndPedestal(){
        var r=World();var p=new EtgMultiplayerPlugin();var seed=Ground(r,8,2.5f,new PickupObject());
        var s=Sprite(r,1f);var pedestal=new RewardPedestal{id=3,contents=seed.pickup};pedestal.Show(s);r.items.Add(pedestal);
        var shelf=new ShopItemController{id=10,item=seed.pickup,sprite=Sprite(r,0.5f)};r.items.Add(shelf);
        var e=new NetPickup{position=s.WorldCenter,owner=p.participantId};p.pedestalPickups.Add(pedestal,e);
        Frame(p,0,KeyCode.None);Check(Selected(p,10,0,false),"shared content distinct shop display");
        Frame(p,0.01f,KeyCode.V);
        PickupHighlightCandidate selected;
        Check(p.TryGetSelectedPickupHighlight(out selected) && selected.native==pedestal && selected.pickup==seed.pickup && selected.sprite==s &&
            Selected(p,3,1,true) && p.PrivatePickupToShare()==e && p.DropInfoSelectionText()=="2/3","manual pedestal display and share are same entry");
        var replacement=new Material{rgb=82,cutoff=0.875f};s.outline=replacement;
        Frame(p,0.02f,KeyCode.None);
        Check(replacement.rgb==255 && replacement.cutoff==0 && s.adds==1,"active reassert adopts native replacement");
        GameManager.Instance.Dungeon.debugSettings.DISABLE_OUTLINES=true;Frame(p,0.03f,KeyCode.None);
        Check(s.outline==replacement && s.removes==0 && replacement.destroys==0 && replacement.rgb==82 && replacement.cutoff==0.875f,
            "adopted replacement restored, never removed");
    }
    public static int Main(){
        SelectionCases(); MaterialCases(false); MaterialCases(true); ReassertAndPedestal(); BorrowedColorCases();
        Console.WriteLine("pickup-highlight checks="+checks);return 0;
    }
}
}
'@
$fixture = $fixture.Replace('__READERS__',$readers)
$instance = 'Check(ReferenceEquals(p.PickupHighlights,p.PickupHighlights) && !ReferenceEquals(p.PickupHighlights,q.PickupHighlights),"one controller per plugin");'
$liveFixture = $fixture.Replace('__BASES__',$plugin.BaseList.ToString()).Replace('__ADAPTERS__',$adapters).Replace('__INSTANCE_CHECK__',$instance)
'Candidate:'
Invoke-H2Fixture 'W1412Candidate' $liveFixture ($units + (Join-Path $repo $hi))

# Each mutant is a real change to a single production decision and must fail its intended oracle.
$mutants = @(
    @('PickupHighlightScanInterval = 0.05f','PickupHighlightScanInterval = 0.04f','no scan before 0.05'),
    @('return a.instanceId.CompareTo(b.instanceId);','return b.instanceId.CompareTo(a.instanceId);','tie by instance ID'),
    @('if (current != binding.material)','if (false)','foreign release is read-only'),
    @('&& PickupOutlineNativeLit(binding.native, binding.sprite, position)','&& false','native-lit is not retracted'),
    @('if (restoreColor) binding.material.SetColor','binding.material.SetColor','restore latest external values: color=True cutoff=False reassert=False'),
    @('binding.material.SetFloat("_LuminanceCutoff", binding.savedCutoff);','binding.material.SetFloat("_LuminanceCutoff", 0f);','borrowed material restores original color and cutoff')
)
$n=0
foreach ($m in $mutants) {
    # Anchor at the first non-whitespace on the line to avoid the "else if" during reassertion.
    $pattern=if ($m[2] -ceq 'foreign release is read-only') { '(?m)^(\s*)'+[regex]::Escape($m[0]) } else { [regex]::Escape($m[0]) }
    $replace=if ($m[2] -ceq 'foreign release is read-only') { '$1'+$m[1] } else { $m[1] }
    if ([regex]::Matches($live,$pattern).Count -ne 1) { throw "Mutant must have one site: $($m[2])" }
    $changed=[regex]::Replace($live,$pattern,$replace)
    $body=(ReadNode $changed).ToString()
    try {
        Invoke-H2Fixture ("W1412Mutant"+$n) ($liveFixture+[char]10+$body) $units
        throw "Missed mutant: $($m[2])"
    } catch {
        if ($_.Exception.GetBaseException().Message -cne $m[2]) { throw }
        $n++
    }
}
"PASS pickup highlight: $n mutation controls; Framework references /langversion:5, memory-only production controller + scanner + panel/share readers."
