using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using UnityEngine;

// Only native value/object shapes and out-of-scope services are modeled. The catalog, packet,
// inventory, player, journal, host container, stats/vitals and file codecs come from SourceRoot.
namespace UnityEngine {
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public float sqrMagnitude {get{return x*x+y*y;}} public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x && a.y==b.y;} public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);} public override bool Equals(object o){return o is Vector2 && this==(Vector2)o;} public override int GetHashCode(){return x.GetHashCode()^y.GetHashCode();} }
    public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static float Abs(float n){return Math.Abs(n);} }
}
public struct IntVector2 { public int x,y; public IntVector2(int x,int y){this.x=x;this.y=y;} }
public class PickupObject {
    public int PickupObjectId; public string Key;
    public virtual void MidGameSerialize(List<object> data) { }
    public virtual void MidGameDeserialize(List<object> data) { }
}
public partial class Gun : PickupObject { }
public class PassiveItem : PickupObject { } public partial class MetronomeItem : PassiveItem { }
public class PlayerItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class HealthPickup : PickupObject { } public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { } public class NPCCellKeyItem : PickupObject { }
public class SilencerItem : PickupObject { }
public static class PickupObjectDatabase {
#if PR09_HOT
    public static int CountedId=-1, Reads;
#endif
    public static List<PickupObject> Objects;
    public static PickupObject GetById(int id){
#if PR09_HOT
        if(id==CountedId) Reads++;
#endif
        return id>=0 && id<Objects.Count ? Objects[id] : null;}
}
public class PlayMakerFSM { } public class ArtfulDodgerRoomController { } public class Projectile { } public partial class PlayerController { }
public class Coroutine { } public class Chest { } public class GameObject { }
public class ExtraLifeItem : PassiveItem { public GameObject BonfireSynergyBonfire=new GameObject(); }
public class DungeonData { public enum Direction { NORTH } } public class ShopItemController { public enum ShopCurrencyType { COINS,BLANKS } }
public class NpcShopBelloState { public bool betrayed;public string idleAnimation,idleChat,idleChatStopper,purchaseAnimation,purchaseChat,talkAnimation; }
public enum GunslingChallengeType { NO_DAMAGE, DAISUKE_CHALLENGES }
public enum PlayableCharacters { Pilot } public enum ChallengeModeType { None }
public class PlayerStats { public enum StatType { Damage } }
public class StatModifier { public enum ModifyMethod { ADDITIVE } public ModifyMethod modifyType; public PlayerStats.StatType statToBoost; public float amount; public bool isMeatBunBuff; }
public class SaveManager { public enum SaveSlot { A,B,C,D } public static SaveSlot CurrentSaveSlot; }
public class RunData { public bool SpawnAngryToadie; public int[] AgdInjectionRunCounts; }
public class MidGameStaticShopData { public float MainShopkeepStealChance; public int MainShopkeepItemsStolen; public bool EmptyFutureShops,HasDroppedSerJunkan; }
public partial class GameManager { public enum GameMode { NORMAL } }
public enum GungeonFlags { } public enum TrackedStats {
#if PR09_HOT
    Probe
#endif
} public enum TrackedMaximums { } public enum CharacterSpecificGungeonFlags { NONE }
public class GameStats {
    public static int Reads;
    public HashSet<CharacterSpecificGungeonFlags> m_flags=new HashSet<CharacterSpecificGungeonFlags>();
    public float GetStatValue(TrackedStats key){Reads++;return 0;} public float GetMaximumValue(TrackedMaximums key){throw new NotSupportedException();}
    public void SetStat(TrackedStats key,float value){throw new NotSupportedException();} public void SetMax(TrackedMaximums key,float value){throw new NotSupportedException();}
}
namespace EtgMultiplayer {
 public partial class EtgMultiplayerPlugin {
    private static EtgMultiplayerPlugin Instance;
    private sealed class NpcGunPayment { }
    private sealed class NpcJailRecovery { }
    private Guid participantId=Client; private SaveManager.SaveSlot recoverySaveSlot=SaveManager.SaveSlot.C;
    private byte[] bufferedClientJournal,bufferedHostCheckpoint; private ClientRecoveryJournal availableClientJournal; private HostCheckpoint availableHostCheckpoint;
    private string hostCheckpointError,hostCheckpointPath; private string recoveryDirectory=Directory.GetCurrentDirectory(); private float hostCheckpointNoticeUntil;
    private string recoveryError; private bool HasManualPeer {get{return false;}} private int manualPeer;
    private void PrepareClientRecovery(int target){throw new NotSupportedException();} private void LogBoth(string message){}
    private sealed class CoopLife { public Guid identity; public int deaths,revivedDeaths,reviveFloor; public bool downed; }
    private sealed class FloorDescriptor { public uint epoch; public int generation,seed,nextIndex; public string scene; public byte bossRushMode,pastMode,arkReset,shortcutFloor; public bool firstShortcutFloor,rainbow; public byte[] ratSolution; }
    private const string ResourcefulRatScene="tt_resourcefulrat"; private const int RatSolutionBytes=6;
    private static class BossRushRoutes { public static bool ValidDestination(byte mode,int index,string scene){return mode==0 && index==1 && scene=="tt_castle";} }
    private static bool ValidPastRoute(FloorDescriptor f){return f.pastMode==0;} private static bool ValidShortcutRoute(FloorDescriptor f){return f.shortcutFloor==0;}
    private static bool ValidRatSolution(byte[] solution){throw new NotSupportedException();}
    private static bool IsFinite(float n){return !float.IsNaN(n) && !float.IsInfinity(n);}
    private static bool ParseConnectTarget(string s,int port,out IPEndPoint ep){ep=null; return s=="127.0.0.1:7777";}
    private static class SteamJoinTargets { public static bool IsSteamPeerAddress(string ignored){return false;} }
    private static string StatsWireEquipment(string ignored){throw new NotSupportedException("Not a network stats record");}
    private static bool IsCompletePacket(byte[] bytes) {
        WireEnvelope env; string err;
        if (!EnvelopeCodec.TryRead(bytes,bytes.Length,out env,out err)) return false;
        byte[] inner=Inner(bytes);
        return BitConverter.ToUInt32(inner,0)==Magic && inner[4]==MsgPickupDrop && IsCompletePickupStatePacket(inner);
    }
    // No jail input in this suite; its absence byte has no pickup references.
    private static void WriteNpcJailRecovery(BinaryWriter w,NpcJailRecovery s){if(s!=null)throw new NotSupportedException(); w.Write(false);}
    private static NpcJailRecovery ReadNpcJailRecovery(BinaryReader r){if(ReadCheckpointBool(r))throw new NotSupportedException();return null;}

    private static readonly Guid Host = new Guid("00000000-1000-4000-8000-000000000001"), Client = new Guid("00000000-1000-4000-8000-000000000002"),
        Branch = new Guid("00000000-1000-4000-8000-000000000003"), Operation = new Guid("00000000-1000-4000-8000-000000000004");
    private static int checks, failures;
    private static void Check(bool ok,string label){checks++; if(!ok) failures++;Console.WriteLine((ok?"PASS ":"FAIL ")+label);}
    private static void Install(bool peer,string fault) {
        var catalog=new CompatPickupCatalog(); var db=new List<PickupObject>(new PickupObject[952]);
        // Use the product stock occupancy, not a second hand-maintained vanilla table.
        for(int i=0;i<824;i++)db[i]=new Gun{PickupObjectId=i};
        var stock=CompatPickupWireMap.Build(db,catalog);
        for(int i=0;i<824;i++) if(stock.ToWirePickupId(i)<0) db[i]=null;
        db[119]=new MetronomeItem{PickupObjectId=119};
        if(fault!="stock") {
            for(int i=0;i<8;i++) {
                int at=(peer == (i<4)?940:830)+(i%4);
                string key="fixture:item"+i;
                if(fault=="missing" && i==0)key="fixture:absent";
                PickupObject item=i%4<2 ? (PickupObject)new Gun() : i%4==2 && !(fault=="wrong" && i==2) ? (PickupObject)new ExtraLifeItem() : new PlayerItem();
                item.PickupObjectId=at;item.Key=key;db[at]=item;
                if(!catalog.Register(key,at))throw new InvalidOperationException("fixture registration");
            }
            db[11]=new Gun{PickupObjectId=11,Key="fixture:hole"};catalog.Register("fixture:hole",11);
        }
        PickupObjectDatabase.Objects=db;CompatApi.InstalledPickups=catalog;
        Instance=new EtgMultiplayerPlugin{pickupWireMap=CompatPickupWireMap.Build(db,catalog)};
    }
    private static RecoveryEquipment Item(byte kind,int id) {return new RecoveryEquipment{state=new PickupState{kind=kind,pickupId=id,flags=17,ammo=3}};}
    private static CheckpointPlayer Player(string mode,byte slot) {
        bool ext=mode=="ext"; int gun=ext?830:mode=="hole"?11:0, merge=ext?831:1;
        var inv=new RecoveryInventory{health=3,currency=830,selectedGun=1};
        inv.guns.Add(Item(1,2));var item=Item(1,gun);item.state.extra.Add(830);
        item.state.mergedGunIds.Add(merge);item.mergedGuns.Add(merge);inv.guns.Add(item);
        if(ext){
            var opaque=Item(2,832);opaque.state.extra.AddRange(new object[]{830,831});inv.passives.Add(opaque);
            var metro=Item(2,119);metro.state.extra.AddRange(new object[]{830,831});inv.passives.Add(metro);
            inv.actives.Add(Item(3,833));inv.selectedItem=0;
            // Ground state has a 16-ID prefix; the separate recovery list carries all 32.
            var longMerge=Item(1,830);
            for(int i=0;i<32;i++){int id=i%3==0?1:i%3==1?830:831;longMerge.mergedGuns.Add(id);if(i<16)longMerge.state.mergedGunIds.Add(id);}
            inv.guns.Add(longMerge);
        }
        var p=new CheckpointPlayer{identity=slot==0?Host:Client,slot=slot,nativeSaveSlot=SaveManager.SaveSlot.C,inventory=inv,
            sessionStats=new GameStats(),savedStats=new GameStats(),vitals=new PlayerVitals{sequence=830,health=3,maximum=3,hitboxSize=new Vector2(1,1),equipText=ext?"833,830,2":"2,1"}};
        p.synergies.Add(830);
        if(ext){
            var r=new NpcContribution{id=Guid.NewGuid(),operation=Operation,participant=p.identity,epoch=7,originEpoch=7,floor=1,
                service=1,debit=NpcDebitEvidence.Prepared,inventoryIndex=1,equipment=item,requestedId=831,rewardId=830,rewardEquipment=item,rewardEvidence=NpcRewardEvidence.Returned};
            p.npcContributions.Add(r);
            var trade=new NpcTrade{id=Operation,host=Host,participant=p.identity,branch=Branch,service=Branch,epoch=7,floor=1,kind=3,pickupId=830,
                result=EncodeNpcTradeEquipment(item),proposedResult=EncodeNpcTradeEquipment(item),claim=NpcTradeClaim.Committed};
            trade.payments.Add(new NpcTradePayment{id=r.id,inventoryIndex=1,stage=NpcTradePaymentStage.Paid,local=NpcTradeLocalPayment.Paid,authorized=true,equipment=EncodeNpcTradeEquipment(Item(1,831))});
            p.npcTransactions=NpcTradeCodec.Encode(new[]{trade});
            p.gunSoul=new GunSoulRecovery();var pile=new GunSoulPileRecovery{id=830,currency=831};pile.passives.Add(Item(2,832));p.gunSoul.piles.Add(pile);
            p.gunSoul.bonfiredRooms.Add(new IntVector2(3,4));p.gunSoul.bonfires.Add(new GunSoulBonfireRecovery{pickupId=832,room=new IntVector2(3,4)});p.gunSoul.lastBonfire=0;
        }
        return p;
    }
    private static byte[] Inner(byte[] packet){var inner=new byte[packet.Length-WorldEnvelopeSize];Buffer.BlockCopy(packet,WorldEnvelopeSize,inner,0,inner.Length);return inner;}
    private static byte[] Escrow(CheckpointPlayer p) {
        byte[] inner=BuildPickupMessage(MsgPickupDrop,830,p.inventory.guns[1].state,new Vector2(8,3),Client,1);
        inner[5]=1; return EnvelopeCodec.Write(inner,WireProtocol.ScopeOf(MsgPickupDrop),0,7,Branch,1);
    }
    private static ClientRecoveryJournal Journal(CheckpointPlayer p,bool escrow) {
        var j=new ClientRecoveryJournal{host=Host,identity=Client,slot=1,nativeSaveSlot=p.nativeSaveSlot,epoch=7,floor=1,nextDrop=831,
            address="127.0.0.1:7777",inventory=p.inventory,vitals=p.vitals,incomeBranch=Branch,incomeCommit=832,incomeCumulative=833,gunSoul=p.gunSoul,gunSoulWorldSequence=830};
        j.grants.Add(830);j.npcContributions.AddRange(p.npcContributions);j.npcTransactions=p.npcTransactions;
        if(p.npcContributions.Count!=0){
            j.gunslingTasks.Add(new NpcGunslingTask{source=830,target=831,phase=NpcGunslingPhase.Active,gunPrefab=830,gunIndex=1,groundState=p.inventory.guns[1].state});
            j.shop=new NpcShopRecovery{personal=new NpcShopPersonal()};
            foreach(int id in new[]{832,833}){var s=new NpcShopState();s.slots.Add(new NpcShopSlot{pickup=id,index=0,price=830});(id==832?j.shop.shops:j.shop.initial).Add(s);}
            var chest=new NpcWinchesterChest{contentIds=new List<int>{830,831,0},spewedContents=830};chest.forceContentIds.Add(832);
            chest.ground.Add(new NpcWinchesterChestItem{state=p.inventory.guns[1].state});j.npcWinchesterGames.Add(new NpcWinchesterGame{source=830,phase=NpcWinchesterPhase.Reward,rewardChest=chest});
        }
        if(escrow)j.drops.Add(new RecoveryDrop{operation=830,packet=Escrow(p)});
        return j;
    }
    private static HostCheckpoint Checkpoint(string mode) {
        var h=new HostCheckpoint{id=Branch,host=Host,layout=7,created=123456789,epoch=7,hostSeed=830,incomeBranch=Branch,
            floor=new FloorDescriptor{epoch=7,generation=2,seed=831,nextIndex=1,scene="tt_castle"},
            native=new CheckpointNativeContext{run=new RunData(),shop=new MidGameStaticShopData(),generationStats=new GameStats()}};
        for(byte i=0;i<2;i++){
            var p=Player(i==0?"stock":mode,i);h.players.Add(i,p);
            var s=new PlayerRunStats{participantId=p.identity,kills=830+i};ApplyCardItemsText(s,i==1 && mode=="ext"?"832,831":"2,1");h.stats.Add(i,s);
            if(i==1)h.npcTransactions=p.npcTransactions;
            h.lives.Add(i,new CoopLife{identity=p.identity,deaths=i});
        }return h;
    }
    private static readonly string[] Kinds={"player","host","journal","npc"};
    private static byte[] Save(string kind,string mode,bool escrow) {
        var p=Player(mode,1);
        if(kind=="player")return EncodeCheckpointPlayer(p);
        if(kind=="host")return PackRecoveryFile(1,EncodeHostCheckpoint(Checkpoint(mode)));
        if(kind=="journal")return PackRecoveryFile(2,EncodeClientJournal(Journal(p,escrow)));
        var n=Player(mode,0);
        var j=new NpcHostJournal{host=Host,branch=Branch,epoch=7,floor=1,inventory=n.inventory,records=n.npcContributions,transactions=n.npcTransactions};
        return PackRecoveryFile(RecoveryKindNpcHost,EncodeNpcHostJournal(j));
    }
    private sealed class Loaded {
        public RecoveryInventory inv;public PlayerVitals vitals;public List<NpcContribution> contributions;public GunSoulRecovery soul;
        public HostCheckpoint host;public ClientRecoveryJournal journal;public CheckpointPlayer player;public byte[] trades;
    }
    private static Loaded Load(string kind,byte[] image) {
        // Admit only a complete decoded container, as the real restore caller must do. Native equipment mounting is not simulated.
        try {
            var l=new Loaded();
            if(kind=="player" || kind=="host") {
                if(kind=="player")l.player=DecodeCheckpointPlayer(image);
                else {l.host=DecodeHostCheckpoint(UnpackRecoveryFile(1,image));if(l.host==null)return null;l.player=l.host.players[1];}
                if(l.player==null)return null;l.inv=l.player.inventory;l.vitals=l.player.vitals;l.soul=l.player.gunSoul;l.contributions=l.player.npcContributions;l.trades=l.player.npcTransactions;
            } else if(kind=="journal") {
                var j=DecodeClientJournal(UnpackRecoveryFile(2,image));if(j==null)return null;
                ValidateClientRecoveryAssets(j);l.inv=j.inventory;l.vitals=j.vitals;l.soul=j.gunSoul;l.journal=j;l.contributions=j.npcContributions;l.trades=j.npcTransactions;
            } else {
                var j=DecodeNpcHostJournal(UnpackRecoveryFile(RecoveryKindNpcHost,image));if(j==null)return null;
                l.inv=j.inventory;l.contributions=j.records;l.trades=j.transactions;
            }
            ValidateRecoveryAssets(l.inv);return l;
        }catch(InvalidDataException){return null;}
    }
    private static void CheckSwap(string kind,byte[] image,byte[] drop) {
        var l=Load(kind,image);Check(l!=null,kind+" valid swapped installation admitted"); if(l==null)return;
        var item=l.inv.guns[1];string key=PickupObjectDatabase.GetById(item.state.pickupId).Key;
        Console.WriteLine("RESTORED "+kind+" gun="+item.state.pickupId+" key="+key+" merged="+string.Join(",",item.mergedGuns)+" equip="+(l.vitals==null?"n/a":l.vitals.equipText));
        Check(key=="fixture:item0" && item.state.pickupId==940,kind+" gun resolves stable key not colliding slot");
        Check(item.state.mergedGunIds.SequenceEqual(new[]{941}) && item.mergedGuns.SequenceEqual(new[]{941}),kind+" both duct-tape descriptors");
        Check(l.inv.passives[0].state.pickupId==942 && l.inv.actives[0].state.pickupId==943,kind+" passive and active");
        Check(l.inv.guns[0].state.pickupId==2 && l.inv.selectedGun==1 && l.inv.selectedItem==0 && l.inv.currency==830 && (int)item.state.extra[0]==830,kind+" stock selection wallet and opaque extra unchanged");
        var order=Enumerable.Range(0,32).Select(i=>i%3==0?1:i%3==1?940:941).ToArray();
        Check(l.inv.guns[2].state.mergedGunIds.SequenceEqual(order.Take(16)) && l.inv.guns[2].mergedGuns.SequenceEqual(order),kind+" all 16 inner and 32 outer merged slots in order");
        Check(l.inv.passives[1].state.extra.SequenceEqual(new object[]{940,831}) && l.inv.passives[0].state.extra.SequenceEqual(new object[]{830,831}),kind+" only Metronome native linked gun maps, kill streak and other passive opaque");
        var trade=NpcTradeCodec.Decode(l.trades).Single();var pay=trade.payments.Single();
        Check(DecodeNpcTradeEquipment(pay.equipment).state.pickupId==941 && DecodeNpcTradeEquipment(trade.result).state.pickupId==940 && DecodeNpcTradeEquipment(trade.proposedResult).mergedGuns.Single()==941,kind+" trade payment result and proposal");
        Check(trade.pickupId==830 && trade.id==Operation && trade.host==Host && trade.branch==Branch && pay.inventoryIndex==1 && pay.stage==NpcTradePaymentStage.Paid && trade.claim==NpcTradeClaim.Committed,kind+" trade scene id payment index and authority");
        var r=l.contributions.Single();Check(r.equipment.state.pickupId==940 && r.requestedId==941 && r.rewardId==940 && r.rewardEquipment.state.pickupId==940 && r.operation==Operation && r.inventoryIndex==1,kind+" NPC contribution payment and reward");
        if(l.vitals!=null){Check(l.vitals.equipText=="943,940,2" && l.vitals.sequence==830,kind+" equipment text order and sequence");
            Check(l.soul.piles[0].passives[0].state.pickupId==942 && l.soul.bonfires[0].pickupId==942 && l.soul.piles[0].id==830 && l.soul.piles[0].currency==831 && l.soul.lastBonfire==0,kind+" Gun Soul pile and bonfire, not scene id or currency");}
        if(l.player!=null)Check(l.player.identity==Client && l.player.slot==1 && l.player.nativeSaveSlot==SaveManager.SaveSlot.C && l.player.synergies.SetEquals(new[]{830}),kind+" owner slot and synergy id");
        if(l.host!=null)Check(l.host.stats[1].cardItemsText=="942,941" && l.host.stats[1].cardItems.SequenceEqual(new[]{942,941}) && l.host.stats[0].cardItemsText=="2,1" && l.host.stats[1].kills==831 && l.host.lives[1].deaths==1,kind+" stats card distinct from player and other seat");
        if(l.journal!=null){var j=l.journal;var d=j.drops.Single();int id;Vector2 pos;var got=ReadPickupMessage(Inner(d.packet),out id,out pos);
            var task=j.gunslingTasks.Single();Check(task.gunPrefab==940 && task.groundState.pickupId==940 && task.groundState.mergedGunIds.Single()==941 && task.gunIndex==1 && task.source==830 && task.target==831,kind+" Gunsling gun and ground not index/source/target");
            var shelf=j.shop.shops[0].slots[0];Check(shelf.pickup==942 && j.shop.initial[0].slots[0].pickup==943 && shelf.index==0 && shelf.price==830,kind+" live and initial shelf goods, not price/index");
            var game=j.npcWinchesterGames.Single();var chest=game.rewardChest;Check(chest.contentIds.SequenceEqual(new[]{940,941,0}) && chest.forceContentIds.Single()==942 && chest.ground.Single().state.pickupId==940 && chest.ground[0].state.mergedGunIds.Single()==941 && chest.spewedContents==830 && game.source==830,kind+" Winchester content lists and ground descriptor, not scene id");
            Check(d.packet.SequenceEqual(drop) && got!=null && got.pickupId==940 && got.mergedGunIds.SequenceEqual(new[]{941}),kind+" PR05 escrow unchanged and resolves at resend");
            Check(id==830 && d.operation==830 && !d.rejected && j.nextDrop==831 && j.grants.SetEquals(new[]{830}) && j.incomeCommit==832 && j.incomeCumulative==833 && j.host==Host && j.slot==1,kind+" operation grant cut and host unchanged");}
    }
    private static void CheckTails(string kind,byte[] image) {
        if(kind=="npc")return; // No equipText in the NPC host journal.
        var old=Load(kind,File.ReadAllBytes("notail-"+kind+".fixture"));
        Check(old!=null && old.vitals.equipText=="2" && (old.host==null || old.host.stats[1].cardItemsText=="2"),kind+" actual pre-tail stock writer falls back to its inventory, not fixed text");
        byte tag=kind=="host"?(byte)1:(byte)2;
        var payload=kind=="player"?image:UnpackRecoveryFile(tag,image);
        // An intact disk digest must not mask a missing *entire* tail. For host remove the full
        // slot table, not just its last record. Our IDs are all three digits on both layouts.
        int tail=kind=="host"?1+1+1+"2,1".Length+1+1+"832,831".Length:1+"833,830,2".Length;
        var cut=new byte[payload.Length-tail];Array.Copy(payload,cut,cut.Length);
        Check(Load(kind,kind=="player"?cut:PackRecoveryFile(tag,cut))==null,kind+" stamped payload cannot use legacy fallback on omitted complete tail");
    }
    private static void ColdRecovery() {
        Install(false,"");var a=Instance;a.participantId=Host;
        var host=Checkpoint("ext");byte[] good=PackRecoveryFile(1,EncodeHostCheckpoint(host));
        var other=Checkpoint("ext");other.host=other.players[0].identity=other.lives[0].identity=Guid.NewGuid();other.npcTransactions=new byte[0];other.players[1].npcTransactions=new byte[0];
        byte[] foreign=PackRecoveryFile(1,EncodeHostCheckpoint(other));host.ended=true;byte[] ended=PackRecoveryFile(1,EncodeHostCheckpoint(host));
        File.WriteAllBytes(a.RecoverySlotPath("host",SaveManager.SaveSlot.B),foreign);
        byte[] journal=Save("journal","ext",true), noEscrow=Save("journal","ext",false);
        foreach(string outcome in new[]{"good","ended","foreign","broken","missing"}) {
            Install(true,outcome=="missing"?"missing":"");var b=Instance;var ready=b.pickupWireMap;b.participantId=Host;
            byte[] bytes=outcome=="ended"?ended:outcome=="foreign"?foreign:outcome=="broken"?new byte[]{1,2,3}:good;
            string path=b.RecoverySlotPath("host",SaveManager.SaveSlot.C);File.WriteAllBytes(path,bytes);
            // Cold slot B must not publish its journal; select C while still cold. Remove the
            // on-disk file after buffering so re-reading the slot at map-ready cannot pass.
            b.pickupWireMap=null;SaveManager.CurrentSaveSlot=SaveManager.SaveSlot.B;b.InitializeHostCheckpoint();
            SaveManager.CurrentSaveSlot=SaveManager.SaveSlot.C;b.InitializeHostCheckpoint();
            Check(b.availableHostCheckpoint==null,"host cold B -> C before map/"+outcome);
            File.Delete(path);b.pickupWireMap=ready;
#if PR09
            b.TryLoadBufferedHostCheckpoint();
#endif
            Check(outcome=="good"?b.availableHostCheckpoint!=null && b.availableHostCheckpoint.players[1].inventory.guns[1].state.pickupId==940
                :b.availableHostCheckpoint==null,"host cold slot after map/"+outcome);
        }
        foreach(bool missing in new[]{false,true}){
            Install(true,missing?"missing":"");var b=Instance;var ready=b.pickupWireMap;
            b.bufferedClientJournal=UnpackRecoveryFile(2,missing?noEscrow:journal);b.pickupWireMap=null;b.TryLoadBufferedClientJournal();
            Check(b.availableClientJournal==null && b.bufferedClientJournal!=null,"journal not published cold/"+missing);
            b.pickupWireMap=ready;b.TryLoadBufferedClientJournal();var j=b.availableClientJournal;
            Check(missing?j==null && !string.IsNullOrEmpty(b.recoveryError):j!=null && j.inventory.guns[1].state.pickupId==940 && j.drops.Single().operation==830,
                "journal whole-container publication after map/"+missing);
        }
    }
    private static void JournalEscrowMetronome() {
        Install(false,"");var j=Journal(Player("stock",1),false);
        var state=new PickupState{kind=2,pickupId=119,flags=1};state.extra.AddRange(new object[]{830,830});
        byte[] inner=BuildPickupMessage(MsgPickupDrop,830,state,new Vector2(2,3),Client,1);inner[5]=1;
        byte[] packet=EnvelopeCodec.Write(inner,WireProtocol.ScopeOf(MsgPickupDrop),0,j.epoch,Branch,1);
        j.drops.Add(new RecoveryDrop{operation=830,packet=packet});byte[] file=PackRecoveryFile(2,EncodeClientJournal(j));
        Install(true,"");var read=DecodeClientJournal(UnpackRecoveryFile(2,file));
        Check(read!=null,"metronome CJ durably admitted");if(read==null)return;
        ValidateClientRecoveryAssets(read);var drop=read.drops.Single();var recovered=Inner(drop.packet);int op;Vector2 pos;var gunLink=ReadPickupMessage(recovered,out op,out pos);
        Check(drop.packet.SequenceEqual(packet) && drop.operation==830 && op==830 && read.identity==Client && ReadParticipantId(recovered,24)==Client,"metronome CJ PR05 packet/owner/operation unchanged");
        Check(gunLink!=null && gunLink.pickupId==119 && gunLink.extra.SequenceEqual(new object[]{940,830}),"metronome CJ resend localizes linked gun only, not equal-valued kill count");
    }
    private static int RestoredTradePayment(byte[] bytes,out int ammo) {
        var journal=DecodeClientJournal(bytes);if(journal==null){ammo=-1;return -1;}
        var payment=DecodeNpcTradeEquipment(NpcTradeCodec.Decode(journal.npcTransactions).Single().payments.Single().equipment);
        ammo=payment.state.ammo;return payment.state.pickupId;
    }
    private static void SameArrayTrade() {
        // The journal blob is mutable. Use a real, valid trade ledger and replace only the
        // equipment bytes in it via the same product writer. The surrounding array never changes.
        Install(false,"");var p=Player("ext",1);
        var j=Journal(Player("stock",1),false);j.npcTransactions=p.npcTransactions;
        var source=Instance;
        var initial=EncodeClientJournal(j);byte[] saved=(byte[])j.npcTransactions.Clone();
        var trade=NpcTradeCodec.Decode(saved).Single();var receipt=DecodeNpcTradeEquipment(trade.payments[0].equipment);
        receipt.state.ammo=71;trade.payments[0].equipment=EncodeNpcTradeEquipment(receipt);
        byte[] changed=NpcTradeCodec.Encode(new[]{trade});Buffer.BlockCopy(changed,0,j.npcTransactions,0,changed.Length);
        byte[] update=EncodeClientJournal(j);
        foreach(string fault in new[]{"invalid","wrong-kind"}) {
            if(fault=="invalid")trade.payments[0].equipment=new byte[trade.payments[0].equipment.Length];
            else {receipt.state.pickupId=832;trade.payments[0].equipment=EncodeNpcTradeEquipment(receipt);}
            byte[] bad=NpcTradeCodec.Encode(new[]{trade});Buffer.BlockCopy(bad,0,j.npcTransactions,0,bad.Length);
            bool rejected=false;try{EncodeClientJournal(j);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"same-array "+fault+" payment after successful encode cannot reuse stale cached ledger");
            Buffer.BlockCopy(changed,0,j.npcTransactions,0,changed.Length);
        }
        // Reuse exactly the same local ledger after 830/831 change owners. The canonical table is the
        // same, so a cache keyed only by CatalogStamp (or array identity) would silently reuse A's mapping.
        Install(true,"");var peerMap=Instance.pickupWireMap;Instance=source;source.pickupWireMap=peerMap;
        byte[] reinterpreted=EncodeClientJournal(j); // immediately after switching directories: keep the prior successful cache resident
        int ammo;Check(RestoredTradePayment(initial,out ammo)==941 && ammo==3,"cached payment cold source -> other layout");
        Check(RestoredTradePayment(update,out ammo)==941 && ammo==71,"same-array new ammo reaches receiver");
        Install(false,"");
        Check(RestoredTradePayment(reinterpreted,out ammo)==941 && ammo==71,"reusing ledger with a different installed map changes saved identity");
    }
    private static void MeasureJournal(bool external) {
        Install(false,external?"":"stock");var j=Journal(Player("stock",1),false);
        if(external){j.inventory.guns[1].state.pickupId=830;j.inventory.guns[1].state.mergedGunIds[0]=831;j.inventory.guns[1].mergedGuns[0]=831;j.vitals.equipText="2,830";}
        var counter=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
        Console.WriteLine("CLR="+Environment.Version+" x64="+Environment.Is64BitProcess);
        for(int variant=0;variant<2;variant++) {
            if(variant==1){
                var receipt=EncodeNpcTradeEquipment(j.inventory.guns[1]);
                var trade=new NpcTrade{id=Operation,host=Host,participant=Client,branch=Branch,service=Branch,epoch=7,floor=1,kind=1,pickupId=830,
                    result=receipt,proposedResult=receipt,claim=NpcTradeClaim.None};
                for(int i=0;i<2;i++)trade.payments.Add(new NpcTradePayment{id=Guid.NewGuid(),inventoryIndex=i,authorized=true,stage=NpcTradePaymentStage.Paid,
                    local=NpcTradeLocalPayment.Paid,equipment=EncodeNpcTradeEquipment(j.inventory.guns[i])});
                j.npcTransactions=NpcTradeCodec.Encode(new[]{trade});
            }
            for(int i=0;i<128;i++)EncodeClientJournal(j);
            var sums=new long[3];int size=0;
            for(int block=0;block<sums.Length;block++){
                long start=counter();for(int i=0;i<512;i++)size=EncodeClientJournal(j).Length;
                sums[block]=counter()-start;
            }
            Console.WriteLine("ALLOC encode=ClientJournal layout="+(external?"external":"stock")+" guns=2 unclaimed="+variant+" warm=128 n=512 bytes="+size+" B/call="+
                string.Join(",",sums.Select(s=>(s/512.0).ToString("F2",System.Globalization.CultureInfo.InvariantCulture))));
        }
    }
    public static int Main(string[] args) {
#if METRONOME
        if(args[0]=="write-metro" || args[0]=="check-metro")return MetroRun(args[0]);
#endif
#if PR09_HOT
        if(args[0]=="hot")return HotPaths();
#endif
        if(args[0]=="escrow"){JournalEscrowMetronome();Console.WriteLine("PR09-ESCROW checks="+checks+" failures="+failures);return failures==0?0:1;}
        if(args[0]=="allocate"){MeasureJournal(false);MeasureJournal(true);return 0;}
#if !PR09
        if(args[0]=="write-legacy"){
            Install(false,"stock");var p=Player("stock",1);
            File.WriteAllBytes("notail-player.fixture",PreTailCheckpointPlayer(p));
            File.WriteAllBytes("notail-host.fixture",PackRecoveryFile(1,PreTailHostCheckpoint(Checkpoint("stock"))));
            File.WriteAllBytes("notail-journal.fixture",PackRecoveryFile(2,PreTailClientJournal(Journal(p,false))));
            Install(false,"");File.WriteAllBytes("notail-hole.fixture",PreTailCheckpointPlayer(Player("hole",1)));
            foreach(string mode in new[]{"ext","stock","hole"}){Install(false,mode=="stock"?mode:"");foreach(string kind in Kinds) File.WriteAllBytes(mode+"-"+kind+".fixture",Save(kind,mode,false));}return 0;
        }
#endif
        ColdRecovery();SameArrayTrade();
        foreach(string kind in Kinds){
            Install(false,"");byte[] drop=Escrow(Player("ext",1));byte[] image=Save(kind,"ext",true), noDrop=Save(kind,"ext",false);
            Install(true,"");Check(PickupObjectDatabase.GetById(830).Key=="fixture:item4" && PickupObjectDatabase.GetById(831).Key=="fixture:item5",kind+" both old slots are other valid guns");
            CheckSwap(kind,image,drop);CheckTails(kind,image);
            if(kind!="player")Check(BitConverter.ToUInt16(image,4)==(kind=="host"?18:kind=="journal"?19:3),kind+" stamped outer version");
            Install(false,"stock");Check(Save(kind,"stock",false).SequenceEqual(File.ReadAllBytes("stock-"+kind+".fixture")),kind+" full stock table writes PR08-compatible bytes");
            Install(true,"");
            foreach(string mode in new[]{"ext","hole","stock"}){var l=Load(kind,File.ReadAllBytes(mode+"-"+kind+".fixture"));
                Check(mode=="stock" ? l!=null && l.inv.guns[1].state.pickupId==0 && l.inv.guns[1].mergedGuns.Single()==1 : l==null,kind+" unmarked PR08 "+mode);}
            foreach(string fault in new[]{"missing","wrong"}){Install(true,fault);Check(Load(kind,noDrop)==null,kind+" "+fault+" rejects entire container before publication, without escrow");}
            Install(true,"");Array.Resize(ref image,image.Length-1);Check(Load(kind,image)==null,kind+" truncated input refuses whole record");
        }
        Console.WriteLine("PR09 checks="+checks+" failures="+failures+" nativeUnity=false");return failures==0?0:1;
    }
 }
}
