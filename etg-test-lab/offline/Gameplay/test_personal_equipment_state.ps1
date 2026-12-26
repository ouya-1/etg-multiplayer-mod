#requires -Version 7
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../../..'
$loot=Join-Path $root 'src/Gameplay/ItemsAndOther/Loot'
$source=Get-Content -Raw -LiteralPath (Join-Path $loot 'EtgMultiplayerPickupState.cs')
$syntax=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$owner=$syntax.Members[0].Members[0]
$codec=foreach($member in $owner.Members){
    $member.ToString()
    if($member.Identifier.ValueText -eq 'ApplyPickupState'){break}
}
$wire=Get-Content -Raw -LiteralPath (Join-Path $root 'src/Networking/PickupWire.cs')
$cases=foreach($path in (Join-Path $loot 'EtgMultiplayerPickups.cs'),(Join-Path $loot 'EtgMultiplayerPedestal.cs'),
    (Join-Path $root 'src/World/EtgMultiplayerWorldLoot.cs'),(Join-Path $root 'src/World/EtgMultiplayerChestMimicPassives.cs')){
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $tree.Members[0].Members[0].Members | Where-Object {
        $_.Identifier.ValueText -in 'ObserveLocalDrop','ConvertedPedestalMimicGuard','BossPedestalContentsPostfix','RollPersonalRewardState',
            'ResolvePersonalRewardState','CreatePedestalPickup','HandlePickupClaim','HostPedestalMimicFlagPostfix' -or
        $_.Declaration.Variables.Identifier.ValueText -in 'personalRewardRolls','personalSlotSeenPickups'
    } | ForEach-Object ToString
}
$fixture=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    const int NpcJailKeyId=727, MaxPeers=3;
    static class GlobalItemIds { public const int Spice = 276; }
    static class PersonalLootDedupRules {
        public static bool IsStackableExactCopyPassive(int id){return false;}
        public static bool IsRatChestExactCopyItem(int id){return false;}
    }
    int RollRewardPickupId(PickupState original,int slot,string token,Dictionary<int,int> rolls){return original.pickupId+10;}
    internal class PickupObject {
        public int PickupObjectId;
        public tk2dBaseSprite sprite;
        public bool HasBeenStatProcessed,HasProcessedStatMods,IgnoredByRat,ClearIgnoredByRatFlagOnPickup;
        public string name;
        public int GetInstanceID(){return PickupObjectId;}
        public void MidGameSerialize(List<object> state){}
        public void MidGameDeserialize(List<object> state){}
    }
    class StatModifier {
        public enum ModifyMethod { ADDITIVE, MULTIPLICATIVE }
        public ModifyMethod modifyType;
        public PlayerStats.StatType statToBoost;
        public float amount;
    }
    class PlayerStats {public enum StatType { Curse,Damage }}
    class Gun:PickupObject {
        public StatModifier[] passiveStatModifiers;
        public List<int> DuctTapeMergedGunIDs;
        public bool HasBeenPickedUp,HasEverBeenAcquiredByPlayer,IsMinusOneGun,CanBeSold,CanBeDropped;
        public int ammo,ClipShotsRemaining,ClipCapacity;
    }
    class PassiveItem:PickupObject {bool m_pickedUpThisRun; public StatModifier[] passiveStatModifiers;}
    class PlayerOrbitalItem:PassiveItem {public PlayerOrbital OrbitalPrefab;}
    class PlayerOrbital {public T GetComponent<T>() {throw new Exception("unexpected orbital lookup");}}
    class BabyDragunController {public PickupObject HeadAnimator;}
    internal class tk2dBaseSprite {
        public object Collection;
        public int spriteId;
        public string current;
        public void SetSprite(string name){current=name;}
        public void SetSprite(object collection,int id){throw new Exception("unexpected sprite update");}
    }
    class PlayerItem:PickupObject {
        protected bool m_pickedUpThisRun;
        public StatModifier[] passiveStatModifiers;
        public float CurrentTimeCooldown,CurrentDamageCooldown;
        public int CurrentRoomCooldown,numberOfUses,m_cachedNumberOfUses;
    }
    class EstusFlaskItem:PlayerItem {
        public int numDrinksPerFloor=2, m_remainingDrinksThisFloor;
        public int RemainingDrinks { get { return m_remainingDrinksThisFloor; } }
        public string HasDrinkSprite="full", NoDrinkSprite="empty";
        public EstusFlaskItem(){PickupObjectId=267; sprite=new tk2dBaseSprite();}
        public void Pickup(){
            if(!m_pickedUpThisRun) m_remainingDrinksThisFloor=numDrinksPerFloor;
            m_pickedUpThisRun=true;
        }
    }
    class MetronomeItem:PassiveItem {}
    class EmptyBottleItem:PlayerItem {public enum EmptyBottleContents {NONE,KEY=8} public EmptyBottleContents Contents; public bool ForceAsExtant;}
    struct SharedKeyPacket {public long TargetId,TxId;}
    class BottleState {public readonly Dictionary<EmptyBottleItem,SharedKeyPacket> sharedKeyBottles=new Dictionary<EmptyBottleItem,SharedKeyPacket>();}
    readonly BottleState sharedKeysLocalState=new BottleState();
    class ChestTeleporterItem:PlayerItem {}
    class AmmoPickup:PickupObject {public enum AmmoPickupMode { Full } public AmmoPickupMode mode;}
    class KeyBulletPickup:PickupObject {public int numberKeyBullets;}
    class NPCCellKeyItem:PickupObject {}
    class CurrencyPickup:PickupObject {public int currencyValue;}
    class HealthPickup:PickupObject {public float healAmount;public int armorAmount;}
    class SilencerItem:PickupObject {}
    class PickupObjectDatabase {
        public static Dictionary<int,PickupObject> items=new Dictionary<int,PickupObject>();
        public static PickupObject GetById(int id){return items[id];}
    }
    class CompatPickupWireMap {
        public const int FirstExternal=32768;
        public const byte GroundExternalIdFlag=128, GroundExternalGunLinkFlag=64;
        public int ToWirePickupId(int id,bool gun=false){return id;}
        public int FromWirePickupId(int id,bool gun=false){return id;}
    }
    CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
    class DuctTapeItem {public static void DuctTapeGuns(Gun source,Gun target){throw new Exception();}}
    void TakeOverChestCarry(ChestTeleporterItem item){throw new Exception();}
    static bool IsFinite(float value){return float.IsFinite(value);}
    class Mathf {public static float Max(float left,float right){return Math.Max(left,right);}}
    void LogBoth(string message){}
    internal class RoomHandler {}
    public class RewardPedestal {
        internal PickupObject contents;
        internal bool IsBossRewardPedestal=true,IsMimic,pickedUp;
        internal string name;
        internal RewardPedestal majorBreakable,transform;
        internal Vector2 position;
        internal int GetInstanceID(){return GetHashCode();}
        internal RoomHandler GetAbsoluteParentRoom(){return null;}
        internal int transformations;
        internal void DoMimicTransformation(PickupObject reward){
            Check(reward==contents && IsMimic,"native mimic death reward");
            transformations++;
            HostPedestalMimicFlagPostfix(this);
        }
    }
    internal struct Vector2 {
        public float x,y;
        public Vector2(float left,float top){x=left;y=top;}
    }
    class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public GameManager Dungeon {get{return this;}}
        public bool IsFoyer,IsLoadingLevel;
        public int BossMasteryTokenItemId=467;
    }
    class NetPickup {
        public int netId,pickupObjectId;
        public byte pedestalVariant;
        public PickupState state;
        public Guid owner;
        public RewardPedestal pedestal;
        public PickupObject pickup;
        public bool claimed,rejectLogged;
        public Vector2 position;
    }
    class PersonalLootTemplate {public PickupState state;public string token;public Vector2 position;public bool bossReward;public RewardPedestal pedestal;public byte pedestalVariant;}
    HashSet<RoomHandler> bossRewardRooms=new HashSet<RoomHandler>();
    HashSet<int> convertedBossPedestals=new HashSet<int>(),environmentFrozenIdByInstance=new HashSet<int>();
    bool configuringPedestalView;
    EtgMultiplayerPlugin environmentState,personalLootCounters,pickupGrantAndIdentity,pickupsLocalState;
    int TakePickupNetId(){return 12;}
    int NextSequence(){return 1;}
    byte PedestalVariant(RewardPedestal value){return 1;}
    bool IsReplicaOrConvertedPedestal(RewardPedestal value){return convertedBossPedestals.Contains(value.GetInstanceID());}
    int distributed;
    NetPickup published;
    Dictionary<int,NetPickup> netPickupsById=new Dictionary<int,NetPickup>();
    Dictionary<RewardPedestal,NetPickup> pedestalPickups=new Dictionary<RewardPedestal,NetPickup>();
    class PeerHandle {}
    class Peer {public int assignedSlot=1;public Guid participantId=Guid.NewGuid();}
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    class PickupOutcome {public byte[] packet;}
    Dictionary<int,PickupOutcome> pickupOutcomes=new Dictionary<int,PickupOutcome>();
    bool hosting=true,inReach;
    int rejects,replays;
    const byte MsgPickupReject=1;
    bool ClaimIsInReach(int slot,NetPickup entry){return inReach;}
    void AlignSharedPickup(NetPickup entry){throw new Exception();}
    void TracePedestalClaim(int slot,NetPickup entry,string reason){}
    byte[] BuildPickupControl(byte type,int id){return new byte[]{type};}
    void SendWorldPacket(byte[] packet,PeerHandle source){rejects++;}
    void SendPickupOutcomePacket(byte[] packet,Peer peer){replays++;}
    void CommitHostPickup(NetPickup entry,byte slot){
        Check(entry==published && slot==255,"trap retires without a winner");
        pickupOutcomes.Add(entry.netId,new PickupOutcome());
    }
    enum GungeonFlags { ITEMSPECIFIC_HAS_BEEN_PEDESTAL_MIMICKED }
    class GameStatsManager {
        public static bool HasInstance;
        public static GameStatsManager Instance;
        public bool GetFlag(GungeonFlags flag){return false;}
    }
    static class MasteryHiddenFloorRules {
        public static bool ShouldPublishPedestalMimicUnlockFlag(bool host,bool active,bool unlocked){return unlocked;}
    }
    void PublishBossFlagProgress(int flag,int value){throw new Exception();}
    void PublishPickupDefinition(NetPickup value){published=value;}
    void TryRememberPersonalLootTemplate(PersonalLootTemplate value){}
    void MaterializePersonalLoot(PersonalLootTemplate value,int slot){distributed++;}
    class ArkController {public static bool IsResettingPlayers;}
    class DebrisObject {public bool Static,HasBeenTriggered;public Action OnGrounded;}
    class HeartStorageDropOrigin {public int transaction,epoch,floor;}
    class LocalDrop {public int heartStorageTransaction,epoch,floor;public PickupObject pickup;public DebrisObject debris;}
    Dictionary<int,LocalDrop> pendingLocalDrops=new Dictionary<int,LocalDrop>();
    Dictionary<int,NetPickup> netPickupsByObject=new Dictionary<int,NetPickup>();
    Dictionary<int,HeartStorageDropOrigin> heartStorageDropSources=new Dictionary<int,HeartStorageDropOrigin>();
    enum ClientGameplayReadiness { Ready }
    enum LinkState { Connected }
    LinkState link;
    ClientGameplayReadiness clientGameplayReadiness;
    object clientLoadingFloor;
    int hostFloorCounter,myFloor,mySlot,sessionEpoch,localDropLogCount,localDropsObserved,dropRejectedByGateTotal,dropGateLogCount,followLoadTimer;
    bool sessionStarted=true,IsClient,TransportReady,HasManualPeer,droppingGunSoulIntoPile,spawningSharedPickup,pendingStartSeen;
    bool RegisterNpcPersonalMimicDrop(PickupObject item){return false;}
    bool IsOwnedOrNonGroundPickup(PickupObject item){return false;}
    bool IsOrdinarySharedKey(PickupObject item){return item is KeyBulletPickup;}
    bool CanAdmitLocalPickupDrop(){return true;}
    void TraceNpcRewardOrigin(PickupObject item,string reason,DebrisObject debris){}
    void GroundedLocalDrop(int id,LocalDrop drop){throw new Exception("unexpected grounding");}
    static void Check(bool valid,string label){if(!valid)throw new Exception(label);}
    static PickupObject Equipment(int kind,StatModifier[] stats){
        if(kind==1)return new Gun{PickupObjectId=kind,passiveStatModifiers=stats};
        if(kind==2)return new PassiveItem{PickupObjectId=kind,passiveStatModifiers=stats};
        return new PlayerItem{PickupObjectId=kind,passiveStatModifiers=stats};
    }
    void CheckFlaskTransfer(){
        var prefab=new EstusFlaskItem();
        PickupObjectDatabase.items[267]=prefab;
        var fresh=CapturePickupState(prefab);
        var first=new EstusFlaskItem();
        ApplyPickupState(first,fresh,false);
        first.Pickup();
        ApplyPickupState(first,fresh,true,true);
        Check(first.RemainingDrinks==2 && fresh.extra.Count==0,"fresh flask starts full");

        foreach(int remaining in new[]{1,0,2}){
            var dropped=new EstusFlaskItem {m_remainingDrinksThisFloor=remaining};
            ActivePickedThisRun.SetValue(dropped,true);
            var state=CapturePickupState(dropped);
            var bytes=EncodePickupStateCore(state,pickupWireMap);
            var received=DecodePickupStateCore(bytes,0,bytes.Length,pickupWireMap);
            var remote=new EstusFlaskItem();
            ApplyPickupState(remote,received,false);
            remote.Pickup();
            ApplyPickupState(remote,received,true,true);
            Check(remote.RemainingDrinks==remaining,"remote flask lost remaining drinks: "+remaining+" -> "+remote.RemainingDrinks);
            Check(remote.sprite.current==(remaining==0?remote.NoDrinkSprite:remote.HasDrinkSprite),"flask sprite");
            Check(prefab.RemainingDrinks==0 && dropped.RemainingDrinks==remaining,"transfer mutated source");
        }
        var legacy=CapturePickupState(first);
        legacy.extra.Clear();
        var old=new EstusFlaskItem();
        ApplyPickupState(old,legacy,false);
        old.Pickup();
        Check(old.RemainingDrinks==0,"missing legacy count must not refill a used flask");
        foreach(object invalid in new object[]{-1,3,true}){
            var bad=legacy.CopyForAcquisition();
            bad.extra.Add(invalid);
            var target=new EstusFlaskItem {m_remainingDrinksThisFloor=1};
            ApplyPickupState(target,bad,false);
            Check(target.RemainingDrinks==1 && target.sprite.current==null,"invalid flask count");
        }
    }
    public static void Run(){
        var host=Instance=new EtgMultiplayerPlugin();
        host.environmentState=host.personalLootCounters=host.pickupGrantAndIdentity=host.pickupsLocalState=host;
        host.CheckFlaskTransfer();
        var inherent=new StatModifier{amount=2};
        for(int kind=1;kind<=3;kind++){
            var stock=new[]{inherent};
            var prefab=PickupObjectDatabase.items[kind]=Equipment(kind,stock);
            var item=Equipment(kind,new[]{inherent,new StatModifier{amount=4,statToBoost=PlayerStats.StatType.Damage},new StatModifier{amount=1}});
            var debris=new DebrisObject();
            host.ObserveLocalDrop(item,debris);
            Check(debris.OnGrounded!=null && item.IgnoredByRat && item.ClearIgnoredByRatFlagOnPickup,"already protected in flight");
            var plain=EncodePickupState(CapturePickupState(prefab));
            Check(plain.Length==PickupWire.StateMinimum && DecodePickupState(plain,0,plain.Length).bonusCurse==0,"old checkpoint");
            var state=CapturePickupState(item).CopyForAcquisition();
            byte[] bytes=EncodePickupStateCore(state,host.pickupWireMap);
            var received=DecodePickupStateCore(bytes,0,bytes.Length,host.pickupWireMap);
            Check(received.bonusCurse==1 && !received.pedestalMimic,"additive instance delta");
            var local=Equipment(kind,stock);
            host.ApplyPickupState(local,received,false);
            host.ApplyPickupState(local,received,true,true);
            Check(EquipmentModifiers(local).Length==2 && EquipmentModifiers(local)[0].amount==2 && AppendedCurse(local)==1
                && EquipmentModifiers(prefab).Length==1 && WasPlayerEquipment(local),"one bonus on holder only");
            var otherStats=new[]{new StatModifier{amount=-1}};
            var otherPrefab=Equipment(kind,otherStats);
            otherPrefab.PickupObjectId=kind+10;
            PickupObjectDatabase.items[otherPrefab.PickupObjectId]=otherPrefab;
            var rolled=host.RollPersonalRewardState(state,1,"reward"+kind).CopyForAcquisition();
            var packet=EncodePickupStateCore(rolled,host.pickupWireMap);
            var remote=Equipment(kind,otherStats);
            remote.PickupObjectId=otherPrefab.PickupObjectId;
            host.ApplyPickupState(remote,DecodePickupStateCore(packet,0,packet.Length,host.pickupWireMap),false);
            Check(rolled.pickupId==remote.PickupObjectId && state.pickupId==kind && AppendedCurse(remote)==1
                && EquipmentModifiers(remote)[0].amount==-1 && EquipmentModifiers(otherPrefab).Length==1,"reroll carries bonus only");
            Check(DecodePickupState(bytes,0,bytes.Length-1)==null,"truncated bonus");
            BitConverter.GetBytes(float.NaN).CopyTo(bytes,bytes.Length-4);
            Check(DecodePickupState(bytes,0,bytes.Length)==null,"nonfinite bonus");
        }
        var owned=new Gun{PickupObjectId=40,HasBeenPickedUp=true};
        host.ObserveLocalDrop(owned,new DebrisObject());
        var key=new KeyBulletPickup{PickupObjectId=41};
        host.ObserveLocalDrop(key,new DebrisObject());
        Check(!owned.IgnoredByRat && !key.IgnoredByRat,"no immunity for discarded equipment or shared key");
        var pedestal=new RewardPedestal{contents=PickupObjectDatabase.items[2]};
        pedestal.transform=pedestal;
        Check(ConvertedPedestalMimicGuard(pedestal),"first native roll");
        pedestal.IsMimic=true;
        BossPedestalContentsPostfix(pedestal);
        Check(host.distributed==0 && host.published.owner==Guid.Empty && !ConvertedPedestalMimicGuard(pedestal),"shared trap, no personal copies or repeated roll");
        var trap=EncodePickupState(host.published.state);
        Check(DecodePickupState(trap,0,trap.Length).pedestalMimic,"remote trap");
        trap[trap.Length-5]=2;
        Check(DecodePickupState(trap,0,trap.Length)==null,"malformed trap marker");
        var source=new PeerHandle();
        host.peers.Add(source,new Peer());
        var claim=new byte[12];
        BitConverter.GetBytes(host.published.netId).CopyTo(claim,8);
        host.HandlePickupClaim(claim,source);
        Check(host.rejects==1 && pedestal.transformations==0,"out-of-reach claim does not spawn a mimic");
        host.inReach=true;
        host.HandlePickupClaim(claim,source);
        host.HandlePickupClaim(claim,source);
        Check(pedestal.transformations==1 && host.replays==1 && host.distributed==0,"one transformation, retry replays retirement");
        var ordinary=new RewardPedestal{contents=pedestal.contents,transform=pedestal};
        BossPedestalContentsPostfix(ordinary); BossPedestalContentsPostfix(ordinary);
        Check(host.distributed==4,"native non-mimic personal distribution once");
        var mastery=new RewardPedestal{contents=new PassiveItem{PickupObjectId=467},IsBossRewardPedestal=false,transform=pedestal};
        BossPedestalContentsPostfix(mastery);
        Check(host.distributed==8,"master round still personal");
        var token=CapturePickupState(mastery.contents);
        Check(host.RollPersonalRewardState(token,1,"mastery")==token,"no mastery reroll");
    }
'@
$code=(@($fixture)+$codec+$cases+@('}}',$wire)) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
'PASS personal equipment: airborne rat protection, native pedestal outcomes, flask transfer, curse capture/wire/replay, old state and negatives'
