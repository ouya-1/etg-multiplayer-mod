using System;
using System.Collections.Generic;
using UnityEngine;

// Only compiled for -TradeAdmission. The selected gun, inventory, talker and service
// are native boundary fixtures. No prefix, UI, drop, grant or native debit runs.
namespace UnityEngine {
    public partial class GameObject {public object native;}
    public static partial class Mathf {public static float Max(float a,float b){return Math.Max(a,b);} }
}
public class Component {public GameObject gameObject=new GameObject();public Transform transform=new Transform();public T GetComponent<T>() where T:class{return gameObject.GetComponent<T>();} }
public partial class Transform {public Transform parent;public GameObject owner;public T GetComponent<T>() where T:class{return owner.GetComponent<T>();} }
public class TalkDoerLite : Component {public PlayerController TalkingPlayer;}
public class WitchCauldronController : Component {} public class GunberMuncherController : Component {}
public class GameUIRoot { public static GameUIRoot Instance=new GameUIRoot(); }
public class FsmStateAction { public GameObject Owner; } public class MunchCurrentGun : FsmStateAction {}
public partial class PlayerController { public Gun CurrentGun; public GunInventory inventory=new GunInventory(); }
public class GunInventory { public List<Gun> AllGuns=new List<Gun>(); }
public partial class PickupObject {public bool PreventSaveSerialization,HasBeenStatProcessed,HasProcessedStatMods;public void MidGameSerialize(List<object> values){} }
public partial class Gun {public bool InfiniteAmmo,HasBeenPickedUp,HasEverBeenAcquiredByPlayer,IsMinusOneGun;public int ammo,ClipShotsRemaining;public List<int> DuctTapeMergedGunIDs=new List<int>();public bool CanActuallyBeDropped(PlayerController p){return true;} }
public partial class PlayerItem {public float CurrentTimeCooldown,CurrentDamageCooldown;public int CurrentRoomCooldown,numberOfUses;}
public class HealthPickup : PickupObject {public float healAmount;public int armorAmount;}
public class AmmoPickup : PickupObject {public int mode;} public class KeyBulletPickup : PickupObject {public int numberKeyBullets;}
public class SilencerItem : PickupObject {} public class NPCCellKeyItem : PickupObject {}

namespace EtgMultiplayer {
    internal static class TradeAdmissionProbe {public static int Main(){return EtgMultiplayerPlugin.CheckTradeAdmission();}}
    public partial class EtgMultiplayerPlugin {
        private sealed class NpcGunAction {public FsmStateAction action;public PlayerController player;public Component owner;public int floor=1;}
        private sealed class NpcGunPayment {} private object npcTradeClaimInFlight;
        private byte[] journal; private Component nativeService; private static bool NpcTradeStorageReady(){return true;}
        private bool PersistNpcContributionState(){throw new NotSupportedException();}
        // Replace the file I/O, not the transaction capture or the application/persistence decisions.
        private bool PersistClientRecovery(){journal=CaptureLocalNpcTrades();saves++;return true;}
        private static bool NpcGunActionCurrent(NpcGunAction action){return true;} private static bool CanUseLocalNpc(PlayerController p){return p!=null;}
        private static bool NpcHasExactGun(GunInventory inventory,Gun gun){return inventory.AllGuns.Contains(gun);}
        private Guid NpcServiceIdentity(Component service,out byte kind,out bool reusable){kind=3;reusable=false;return service==nativeService?Service:Guid.Empty;}
        private Component ResolveNpcService(NpcTrade t){return t.service==Service ? nativeService : null;}
        private bool ValidateNpcReservationNative(NpcTrade request,NpcTradePayment ticket,int slot){throw new NotSupportedException();}
        private bool NpcRemoteInReach(int slot,Vector2 p,float limit,out Peer remote){throw new NotSupportedException();}
        partial void AdmitAuthorizedNpcAction(NpcGunAction entry,ref bool run);

        internal static int CheckTradeAdmission()
        {
            int failed=0;
            foreach(bool merged in new[]{false,true})
            {
                var c=End(false); var player=c.game.PrimaryPlayer;
                var service=new WitchCauldronController(); service.gameObject.native=service;
                var talk=new TalkDoerLite { TalkingPlayer=player }; talk.gameObject.native=talk;
                talk.transform.parent=new Transform{owner=service.gameObject}; c.nativeService=service;
                // 2502 is a real local gun but not a named entry in this endpoint's map.
                var unknown=new Gun{PickupObjectId=2502}; c.items[2502]=unknown;
                var bad=merged ? new Gun{PickupObjectId=7} : unknown;
                if(merged) bad.DuctTapeMergedGunIDs.Add(unknown.PickupObjectId);
                var good=(Gun)c.items[8];player.inventory.AllGuns.Add(bad);player.inventory.AllGuns.Add(good);
                player.CurrentGun=bad;
                bool run=false;var first=new NpcGunAction{action=new FsmStateAction{Owner=talk.gameObject}};
                c.AdmitAuthorizedNpcAction(first,ref run);
                int records=c.npcTrades.Count, writes=c.saves, queued=c.npcTradeOutgoing.Count;
                bool clean=records==0 && writes==0 && queued==0 && c.journal==null && c.npcTradeActions[first].rejected;
                // Even after failure, try a different, legal gun on the SAME service via the same admission entry.
                player.CurrentGun=good;var second=new NpcGunAction{action=new FsmStateAction{Owner=talk.gameObject}};
                c.AdmitAuthorizedNpcAction(second,ref run);c.TickNpcTradeNetwork();
                var admitted=c.npcTradeActions[second];var saved=NpcTradeCodec.DecodeOptional(c.journal);
                var ticket=saved.Count==1 ? saved[0].Payment(admitted.payment) : null;
                bool legal=ticket!=null && saved[0].id==admitted.operation && !admitted.rejected && !admitted.awaitingPriorAuthority
                    && ticket.inventoryIndex==1 && ticket.stage==NpcTradePaymentStage.Reserved && ticket.local==NpcTradeLocalPayment.Waiting
                    && DecodeNpcTradeEquipment(ticket.equipment).state.pickupId==good.PickupObjectId
                    && c.packets.Count==1 && c.packets[0][4]==MsgNpcTradeRequest && c.packets[0][6]==(byte)NpcTradeCommand.Reserve;
                Console.WriteLine((merged?"unknown merged":"unknown primary")+": first records="+records+" journalWrites="+writes
                    +" queued="+queued+"; legal retry newReserveSent="+legal+" awaitingPrior="+admitted.awaitingPriorAuthority);
                if(!clean || !legal) failed++;
            }
            Console.WriteLine("reservation scenarios=2 failed="+failed);return failed==0?0:1;
        }
    }
}
