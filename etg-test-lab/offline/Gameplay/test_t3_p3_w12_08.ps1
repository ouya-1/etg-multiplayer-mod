#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharing.cs'))
$adapter=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerCurrencyClaims.cs'))
$wire=[IO.File]::ReadAllText((Join-Path $root 'src/Networking/PickupWire.cs'))
foreach($pin in @('internal const byte MsgPickupShare = PickupWire.Share;','internal const byte MsgPickupShareResult = PickupWire.ShareResult;','BuildPickupControl(MsgPickupShare, p.Id(entry))','BuildPickupControl(MsgPickupShareResult, id)','BitConverter.ToInt32(packet, 8)','result[12] = accepted ? (byte)1 : (byte)0','PickupSharingService.WithinRadius((position - p.Position(entry)).sqrMagnitude)','PickupSharingService.Request<T, P>(p, p.Id(entry))','PickupSharingService.Authorize<T, P>(p, id, peer.participantId, peer.assignedSlot)')) {
 if(!$adapter.Contains($pin)){throw "Missing adapter contract: $pin"}
}
$hostAdapter=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerCoinAttract.cs'))
foreach($pin in @('PickupSharingService.ApplyResult<NetPickup, SharingPort>(new SharingPort(this), packet)', 'public int Id(NetPickup e) { return e.netId; }', 'public Vector2 Position(NetPickup e) { return e.position; }')) {
 if(!$hostAdapter.Contains($pin)){throw "Missing host adapter contract: $pin"}
}
if($source.Contains('partial class EtgMultiplayerPlugin') -or $source.Contains('currencyState')){throw 'unexpected owner/coin dependency'}
$fixture=@'
namespace Dungeonator {
 public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SECRET } }
 public class RoomArea { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
 public class Secret { public bool IsOpen; }
 public class RoomHandler { public bool WasEverSecretRoom; public Secret secretRoomManager; public RoomArea area; }
}
public class PlayerController { public Dungeonator.RoomHandler CurrentRoom; }
namespace UnityEngine { public struct Vector2 {
 public float x, y; public float sqrMagnitude { get { return x*x+y*y; } }
 public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2{x=a.x-b.x,y=a.y-b.y};}
}}
namespace EtgMultiplayer {
 internal class Item { public Guid owner; public int id; public bool claimed, pending, claiming; public float x; }
 internal class World {
  public Guid local=Guid.NewGuid(); public bool client=true,settling,ok=true;
  public int sends; public string trace="";
  public readonly Dictionary<int,Item> items=new Dictionary<int,Item>();
  public Dungeonator.RoomHandler room;
 }
 internal struct ShareWorld : PickupSharingService.Port<Item> {
  public World w; public int Id(Item e){return e.id;} public bool Active(Item e){return true;}
  public Vector2 Position(Item e){return new Vector2{x=e.x};} public RoomHandler Room(Vector2 p){return w.room;}
  public bool CanUse(){return w.ok;} public bool Find(int id,out Item e){return w.items.TryGetValue(id,out e);}
  public Guid LocalOwner {get{return w.local;}} public bool Client {get{return w.client;}} public int LocalSlot{get{return 1;}}
  public Guid Owner(Item e){return e.owner;} public bool Claimed(Item e){return e.claimed;} public bool PendingClaim(Item e){return e.claiming;}
  public bool Pending(Item e){return e.pending;} public void SetPending(Item e,bool v){e.pending=v;}
  public bool Reach(int slot,Item e){return PickupSharingService.WithinRadius(e.x*e.x);}
  public void Send(Item e){w.sends++;} public bool HasOutcome(Item e){return false;}
  public void Rainbow(Item e){w.trace+="R";} public void Show(Item e){w.trace+="S";e.owner=Guid.Empty;}
  public void CountAndLog(Item e){w.trace+="L";} public void Publish(Item e){w.trace+="P";}
  public bool Settling{get{return w.settling;}}
 }
 public static class ShareW1208Test {
  static int count; static void Need(bool b,string tag){if(!b)throw new Exception(tag);count++;}
  public static int Run(){
   Need(PickupWire.Share == 0x58 && PickupWire.ShareResult == 0x59,"sharing opcodes");
   var w=new World(); var p=new ShareWorld{w=w}; var e=new Item{owner=w.local,id=7,x=2.5f};w.items.Add(e.id,e);
   Need(PickupSharingService.Request<Item,ShareWorld>(p,7)&&e.pending&&w.sends==1&&e.owner==w.local,"request does not publish");
   Need(PickupSharingService.Request<Item,ShareWorld>(p,7)&&w.sends==1,"repeated request does not resend");
   var packet=new byte[24]; Buffer.BlockCopy(BitConverter.GetBytes(7),0,packet,8,4);
   packet[12]=2;PickupSharingService.ApplyResult<Item,ShareWorld>(p,packet);Need(e.pending&&e.owner==w.local,"bad result ignored");
   packet[12]=0;PickupSharingService.ApplyResult<Item,ShareWorld>(p,packet);Need(!e.pending&&e.owner==w.local,"refusal private");
   Need(!PickupSharingService.Authorize<Item,ShareWorld>(p,7,Guid.NewGuid(),1)&&w.trace=="","wrong owner");
   e.x=2.51f;Need(!PickupSharingService.Request<Item,ShareWorld>(p,7)&&!PickupSharingService.Authorize<Item,ShareWorld>(p,7,w.local,1),"outside 2.5");
   e.x=2.5f;w.settling=true;Need(!PickupSharingService.Authorize<Item,ShareWorld>(p,7,w.local,1),"settling");
   w.settling=false;e.claimed=true;Need(!PickupSharingService.Authorize<Item,ShareWorld>(p,7,w.local,1),"claimed");
   e.claimed=false; Need(PickupSharingService.Authorize<Item,ShareWorld>(p,7,w.local,1)&&w.trace=="RSLP"&&e.owner==Guid.Empty,"host order at exact radius");
   Need(PickupSharingService.Authorize<Item,ShareWorld>(p,7,w.local,1)&&w.trace=="RSLPP","already public only republish");
   e.owner=w.local;e.pending=true;packet[12]=1;PickupSharingService.ApplyResult<Item,ShareWorld>(p,packet);Need(!e.pending&&e.owner==Guid.Empty,"confirmed visibility");
   var a=new RoomHandler();var b=new RoomHandler{WasEverSecretRoom=true,secretRoomManager=new Secret()};
   Need(!PickupSharingService.PickupShareRoomMatch(a,b),"closed secret"); b.secretRoomManager.IsOpen=true;
   Need(PickupSharingService.PickupShareRoomMatch(a,b)&&PickupSharingService.PickupShareRoomMatch(null,b),"open secret and missing room");
   e.owner=w.local;w.room=a;var e2=new Item{owner=w.local,id=2,x=2.5f};w.items.Add(2,e2);
   Need(PickupSharingService.Nearest<Item,ShareWorld>(p,w.items.Values,new PlayerController{CurrentRoom=a},new Vector2())==e2,"stable lower id at equal distance");
   return count;
  }
 }
}
'@
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649,0414' -TypeDefinition (($source,$wire,$fixture) -join [Environment]::NewLine)
"PASS W12-08 C#5 checks=$([EtgMultiplayer.ShareW1208Test]::Run())"
