#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
. "$root/tools/test_input_index.ps1"
$files = 'Session/EtgMultiplayerReconnect.cs','World/EtgMultiplayerFloors.cs','World/EtgMultiplayerHiddenFloorEntry.cs',
    'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs','World/EtgMultiplayerNpcShopRecovery.cs'
$sources = foreach ($file in $files) { @{Path=$file; Text=[IO.File]::ReadAllText("$root/src/$file")} }
$index = New-TestInputIndex -VirtualSource ($sources + @{Path='Game.cs'; Text='class PlayerController {} class RecoveryPickupRefs {} class ShopItemController {} class BaseShopController {}'})
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$members = foreach ($name in 'ClientRecoverySaveResult','LocalDrop','PendingDrop','NpcShopState','NpcShopSlot') {
    (Get-TestMember -Index $index -Id "T:$owner.$name").Source
}
$members += foreach ($name in 'SaveClientRecovery','ReportClientSaveFailure','CompleteClientRecoveryWrite',
    'PersistClientRecovery','RetryFailedClientRecoveryWrite','FlushRecoveryWrites','GroundedLocalDrop','FinishReplacedDrop','SendPendingDrop',
    'ReclaimUnsentDrop','ClientPitInProgress','TickRecoveryFloor','FollowClientPitRespawn','CaptureNpcShopState',
    'WriteNpcShopState','ReadNpcShopState','ReadNpcShopItem','NpcShopItemInitialized') {
    (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name).Source
}
$code = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using EtgMultiplayerPlugin = DropRecovery;
public class DropRecovery {
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){this.x=x;this.y=y;}
        public float sqrMagnitude { get { return x*x+y*y; } }
    }
    public class Transform { public Vector2 position = new Vector2(5,7); public Transform parent; }
    class GameObject {
        public bool activeSelf=true;
        public void SetActive(bool active){activeSelf=active;}
        public DebrisObject AddComponent<T>(){return new DebrisObject{gameObject=this};}
    }
    public class BaseShopController {
        public enum AdditionalShopType { NONE, RESRAT_SHORTCUT=8 }
        public AdditionalShopType baseShopType=AdditionalShopType.RESRAT_SHORTCUT;
        public object shopkeepFSM;
        public class Cat {public bool activeSelf;}
        public Cat cat;
        public Transform transform=new Transform();
        public int ItemsStolen;
        public float StealChance=1f;
        public bool WasCaughtStealing;
    }
    enum BelloShopState { Gone=5 }
    public class ShopItemController {
        public enum ShopCurrencyType { BLANKS=4 }
        public Transform transform=new Transform();
        public ShopItemController item {get{return this;}}
        public int PickupObjectId,CurrentPrice,itemFacing,CurrencyType,FlagToSetOnSteal;
        public int? OverridePrice;
        public bool Acquired,Locked,PrecludeAllDiscounts,SetsFlagOnSteal;
    }
    class DungeonData {public enum Direction { North }}
    enum GungeonFlags { NONE }
    class NpcShopBelloState {public bool betrayed; public string idleAnimation,idleChat,idleChatStopper,purchaseAnimation,purchaseChat,talkAnimation;}
    class NpcShopRuntime {public BaseShopController shop=new BaseShopController();public List<NpcShopSlotRuntime> slots=new List<NpcShopSlotRuntime>();}
    class NpcShopSlotRuntime {
        public Transform anchor;
        public ShopItemController item;
        public NpcShopSlot saved=new NpcShopSlot {pickup=83,index=0,acquired=true,sign=true};
    }
    static DropRecovery Instance;
    bool npcShopRebuilding;
    NpcShopRuntime BindNpcShop(BaseShopController shop){return shop==merchant.shop?merchant:null;}
    Field NpcShopItems=new Field{value=new List<ShopItemController>()};
    class Field {public object value; public object GetValue(object target){return value;}}
    Field NpcShopStateField=new Field{value=0},NpcShopPurchased=new Field{value=1},NpcShopFirstTypeCount=new Field{value=1},
        NpcShopEntered=new Field{value=true},NpcShopFirstTime=new Field{value=false},NpcShopPreventTeleport=new Field{value=false},
        NpcShopHits=new Field{value=0},NpcShopHitTimer=new Field{value=0f},NpcShopTeleportTimer=new Field{value=0f};
    class RecoveryPickupRefs {public int WriteId(int id){return id;} public int ReadId(int id){return id;}}
    static bool IsFinite(float value){return float.IsFinite(value);}
    static void RequireRecovery(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    static void WriteCheckpointString(BinaryWriter writer,string value,int max){writer.Write(value);}
    static string ReadCheckpointString(BinaryReader reader,int max){return reader.ReadString();}
    static bool ReadCheckpointBool(BinaryReader reader){return reader.ReadBoolean();}
    void CaptureNpcShopKeeper(BaseShopController shop,NpcShopState saved){
        if(shop.shopkeepFSM==null)throw new InvalidOperationException("");
        saved.interactable=true;
    }
    NpcShopRuntime merchant=new NpcShopRuntime();
    class RecoveryDrop {public int operation;}
    class ClientRecoveryJournal {
        public Guid identity,host; public uint epoch; public bool ended;
        public State inventory=new State(); public List<RecoveryDrop> drops=new List<RecoveryDrop>();
        public NpcShopState shop;
    }
    class State {
        public bool applyingDamageCredit,incomePersistPending; public int currency,walletPersistAfterLocalChange,incomePersistAttempts,sequence=1;
        public object failedIncomeJournalBytes,incomeRecoveryWrite;public int failedIncomeJournalBranch,BranchId;
        public State incomeBaselinePersistence {get{return this;}}
        public void MakePersistDue(){} public void DeferPersistence(){}
        public FloorDescriptor pendingRecoveryFloor=new FloorDescriptor(); public int pendingRecoveryFloorWire=1,pendingRecoveryFloorPeer=1;
        public PlayerController clientPitRespawn;
        public State clientRecoveryWrite; public ClientRecoveryJournal writingClientJournal; public byte[] writingClientJournalBytes;
        public Exception Error; public string Path;
        public State Enqueue(string path,int kind,byte[] payload){Path=path;return this;}
        public bool IsCompleted(State write){return true;} public void Wait(State write){}
        public int next=1; public void CommitPreparedDrop(){next++;}
    }
    State floorsState=new State(),activeEffectsState=new State(),localVitals=new State(),currencyState=new State(),
        clientRecoveryProgress=new State(),reconnectTailState=new State(),recoveryFileWriter=new State(),pickupGrantAndIdentity=new State();
    class FloorDescriptor {}
    class PlayerController {public bool IsFalling;}
    class GameManager {public static bool HasInstance=true;public static GameManager Instance=new GameManager();public PlayerController PrimaryPlayer=new PlayerController();}
    static class Time {public static float unscaledTime;}
    int wireSessionId=1,manualPeer=1,myFloor=1,lastFollowedFloor=1,mySlot=1,hostFloorCounter=1,npcShopPurchasing,clientRecoveryWrites,loads;
    uint sessionEpoch=3,localOriginBinding=1;
    bool pendingFoyerRestart,clientRecoveryRequired,clientHostResumeRequired,gunSoulWorldRecovering,ClientRecoveryBlocked,applyingRecovery,npcWinchesterRewardAdvancing,
        IsClient=true,sessionStarted=true,recoveryRuntimeEnabled=true,hosting,clientRecoveryDirty,clientRecoveryReloadRequired;
    float sinceLastRx;
    FloorDescriptor currentFloorDescriptor=new FloorDescriptor(),clientLoadingFloor;
    string clientRecoveryPath="client",recoveryError="";
    Guid participantId=Guid.NewGuid(),host=Guid.NewGuid();
    byte[] lastClientJournalBytes;
    ClientRecoveryJournal availableClientJournal;
    Dictionary<string,byte[]> failedClientRecoveryWrites=new Dictionary<string,byte[]>();
    List<string> logs=new List<string>();
    void LogBoth(string message){logs.Add(message);}
    void TickRecoveryReceive(){} void TickIncomePersist(float now){} void WaitForIncomeRecoveryWrite(){}
    State LocalWallet(){return currencyState;}
    void AcknowledgeDurablePickupGrants(ClientRecoveryJournal journal){}
    Guid ParticipantForSlot(int slot){return host;}
    bool CanCreateEnemyDummies(){return !GameManager.Instance.PrimaryPlayer.IsFalling;}
    bool QuarantineInvalidEscrows(){return false;}
    void ApplyRecoveryFloor(FloorDescriptor floor){loads++;}
    bool encodingFailure;
    ClientRecoveryJournal CaptureClientJournal(){
        var result=new ClientRecoveryJournal {epoch=sessionEpoch,identity=participantId,host=host,shop=CaptureNpcShopState(merchant)};
        foreach(int operation in pendingDrops.Keys)result.drops.Add(new RecoveryDrop {operation=operation});
        return result;
    }
    const int MaxRecoveryBytes=1024*1024;
    struct ClientJournalCodecPort {}
    DropRecovery ClientJournalCodecPolicy { get { return this; } }
    byte[] Encode(ClientRecoveryJournal journal,int limit,ClientJournalCodecPort port,byte[] previous){
        if(encodingFailure)throw new InvalidDataException("");
        using(var stream=new MemoryStream()){
            var writer=new BinaryWriter(stream); WriteNpcShopState(writer,journal.shop,null);
            writer.Write(nextDropId); writer.Write(journal.drops.Count);
            var bytes=stream.ToArray();
            return previous!=null && System.Linq.Enumerable.SequenceEqual(previous,bytes) ? previous : bytes;
        }
    }
    class EphemeralObject {public enum EphemeralPriority { Critical }}
    class DebrisObject {public GameObject gameObject; public EphemeralObject.EphemeralPriority Priority;}
    class SpeculativeRigidbody {}
    class PickupObject {public GameObject gameObject=new GameObject();public Transform transform=new Transform();public bool IgnoredByRat,ClearIgnoredByRatFlagOnPickup;}
    class RobotUnlockTelevisionItem:PickupObject {
        public bool PickedUp,ForceAsExtant;public object component;
        public T GetComponent<T>() where T:class {return component as T;}
    }
    static class RoomHandler {public static HashSet<PickupObject> unassignedInteractableObjects=new HashSet<PickupObject>();}
    class PickupState {public int flags=1,pickupId=409; public List<int> extra=new List<int>();}
    Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
    HashSet<PickupState> pickupAcquisitions=new HashSet<PickupState>();
    bool allowPickup=true; int pickups;
    bool TryAcquireSharedPickup(PickupState state,PickupObject pickup,PlayerController player){
        if(!allowPickup)return false;
        pickups++;pickupAcquisitions.Add(state);return true;
    }
    Dictionary<int,LocalDrop> pendingLocalDrops=new Dictionary<int,LocalDrop>();
    static class WireProtocol {public const int MsgWorldEnvelope=1,OffsetOriginBinding=1;}
    static class PickupWireBytes {public static void Write(byte[] packet,int index,ushort floor){packet[index]=(byte)floor;}}
    static class IdentityWireBits {public static void Write(byte[] packet,int index,uint value){packet[index]=(byte)value;}}
    const int MsgPickupDrop=5,HeartStorageDropSource=0;
    int nextDropId {get{return pickupGrantAndIdentity.next;}}
    int localDropsGrounded,detached,sent,registered;
    void MarkClientRecoveryDirty(){clientRecoveryDirty=true;}
    void HandleNpcRewardGrounded(PickupObject pickup,DebrisObject debris,ref bool handled){}
    PickupState CapturePickupState(PickupObject pickup){return new PickupState();}
    void TraceNpcRewardOrigin(PickupObject pickup,string label,DebrisObject debris){}
    void FlushNpcRewardReceipt(PickupObject pickup){}
    bool IsPersonalBossDrop(PickupObject pickup,PickupState state){return false;}
    void RegisterPersonalWorldLoot(PickupObject pickup,PickupState state,bool boss){throw new Exception("ownership");}
    void RegisterOwnedHostPickup(int id,PickupObject pickup,Guid owner){if(owner==participantId)registered++;}
    bool IsOrdinarySharedKey(PickupObject pickup){return false;}
    void DestroyGroundPickup(PickupObject pickup,string reason){throw new Exception("destroy");}
    bool CanAdmitLocalPickupDrop(){return true;} bool IsHeartStorageDrop(PickupState state){return false;}
    void DetachPickupInteraction(PickupObject pickup){detached++;RoomHandler.unassignedInteractableObjects.Remove(pickup);}
    byte[] BuildPickupMessage(int type,int id,PickupState state,Vector2 pos,Guid owner,int slot){return new byte[]{(byte)id,0,0,0,1,0};}
    byte[] WrapRunPacket(byte[] packet){return packet;}
    void SendTo(byte[] packet,int peer){
        Check(availableClientJournal.drops.Exists(value=>value.operation==packet[0]) && packet[5]==myFloor && nextDropId>packet[0],"durable operation before send");
        sent++;
    }
'@
$code += ($members -join "`n") + @'
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    LocalDrop Prepare(){
        var item=new RobotUnlockTelevisionItem();
        var drop=new LocalDrop {pickup=item,epoch=sessionEpoch,floor=myFloor,debris=new DebrisObject {gameObject=item.gameObject}};
        RoomHandler.unassignedInteractableObjects.Add(item);
        pendingLocalDrops.Add(5,drop); return drop;
    }
    void TestShopAndRetry(){
        merchant.slots.Add(new NpcShopSlotRuntime());
        merchant.shop.baseShopType=BaseShopController.AdditionalShopType.NONE;
        var drop=Prepare(); GroundedLocalDrop(5,drop);
        Check(!FlushRecoveryWrites(true,true) && logs.Count==1 && logs[0].Contains("capture / InvalidOperationException") && logs[0].Contains("CaptureNpcShopKeeper"),"first failure stack + leave blocked");
        Check(sent==0 && detached==0 && drop.pickup.gameObject.activeSelf && !pendingDrops[1].durable,"failed capture keeps item visible");
        merchant.shop.baseShopType=BaseShopController.AdditionalShopType.RESRAT_SHORTCUT;
        SendPendingDrop(pendingDrops[1]);
        ReclaimUnsentDrop(1,pendingDrops[1],GameManager.Instance.PrimaryPlayer);
        Check(sent==1 && detached==1 && !drop.pickup.gameObject.activeSelf && pickups==0,"retry hides once, no local double claim");
        Check(FlushRecoveryWrites(true,true) && recoveryError=="","leave after recovery");
        var shop=ReadNpcShopState(new BinaryReader(new MemoryStream(lastClientJournalBytes)),null);
        Check(shop.kind==8 && shop.state==5 && shop.purchased==1 && shop.slots.Count==1 && shop.slots[0].acquired && shop.slots[0].sign && !shop.interactable,"departed merchant and sold shelf roundtrip");
        merchant.shop.shopkeepFSM=new object();
        Check(CaptureNpcShopState(merchant).interactable,"live merchant");
        NpcShopStateField.value=5;
        Check(!CaptureNpcShopState(merchant).interactable,"restored departed merchant stays gone on next save");
    }
    void TestThrow(){
        var drop=Prepare(); var item=(RobotUnlockTelevisionItem)drop.pickup; drop.debris=null;
        item.component=new SpeculativeRigidbody(); item.ForceAsExtant=true; FinishReplacedDrop(5,drop);
        Check(pendingLocalDrops.Count==1 && sent==0,"moving after native grounded");
        item.component=null; encodingFailure=true; FinishReplacedDrop(5,drop);
        Check(sent==0 && pendingLocalDrops.Count==0 && recoveryError.Contains("encode") && RoomHandler.unassignedInteractableObjects.Contains(item),"legal throw keeps interaction on failure");
        Check(item.IgnoredByRat && item.ClearIgnoredByRatFlagOnPickup,"no local theft before retry");
        ReclaimUnsentDrop(1,pendingDrops[1],new PlayerController());
        allowPickup=false;ReclaimUnsentDrop(1,pendingDrops[1],GameManager.Instance.PrimaryPlayer);
        Check(pendingDrops.Count==1 && pickups==0,"foreign and failed pickup cannot cancel");
        allowPickup=true;ReclaimUnsentDrop(1,pendingDrops[1],GameManager.Instance.PrimaryPlayer);
        Check(pendingDrops.Count==0 && clientRecoveryDirty && pickups==1 && pickupAcquisitions.Count==0,"reclaim cancels later retry");
        encodingFailure=false; drop=Prepare();item=(RobotUnlockTelevisionItem)drop.pickup; drop.debris=null;
        item.ForceAsExtant=true; item.component=new DebrisObject(); FinishReplacedDrop(5,drop);
        Check(pendingLocalDrops.Count==0 && sent==0 && localDropsGrounded==1,"native pit debris not shared");
        drop=Prepare();item=(RobotUnlockTelevisionItem)drop.pickup;drop.debris=null;item.ForceAsExtant=true;
        FinishReplacedDrop(5,drop); Check(sent==1 && !item.gameObject.activeSelf,"legal throw exports final pickup");
        IsClient=false;drop=Prepare();GroundedLocalDrop(5,drop);Check(registered==1 && sent==1,"host roll retains owner");
    }
    IEnumerator ReturnFromPit(PlayerController player){player.IsFalling=false;yield return null;}
    void TestWriteFailure(){
        var drop=Prepare(); recoveryFileWriter.Error=new IOException("");GroundedLocalDrop(5,drop);
        Check(failedClientRecoveryWrites[clientRecoveryPath]!=null && sent==0,"write failed before transmission");
        encodingFailure=true;ReclaimUnsentDrop(1,pendingDrops[1],GameManager.Instance.PrimaryPlayer);
        Check(pickups==1 && pendingDrops.Count==0 && failedClientRecoveryWrites[clientRecoveryPath]==null,"reclaim invalidates stale bytes");
        recoveryFileWriter.Error=null;
        Check(!FlushRecoveryWrites(false) && !FlushRecoveryWrites(true),"stale bytes cannot unblock leave");
        encodingFailure=false;
        Check(FlushRecoveryWrites(true) && availableClientJournal.drops.Count==0 && sent==0,"fresh snapshot excludes reclaimed item");
    }
    void TestFloor(){
        var flying=Prepare();TickRecoveryFloor();Check(loads==0,"wait for airborne item");
        pendingLocalDrops.Clear();
        var player=GameManager.Instance.PrimaryPlayer; player.IsFalling=true; TickRecoveryFloor();
        Check(loads==0 && floorsState.pendingRecoveryFloor!=null,"cannot escape via Unavailable");
        var routine=FollowClientPitRespawn(player,ReturnFromPit(player));
        Check(routine.MoveNext() && !player.IsFalling && ClientPitInProgress(player),"return animation still owns old room");
        TickRecoveryFloor();Check(loads==0 && !routine.MoveNext(),"wait for native completion");
        recoveryFileWriter.Error=new IOException(""); TickRecoveryFloor();
        Check(loads==0 && recoveryError.Contains("write / IOException") && failedClientRecoveryWrites.Count==1,"write failure still blocks");
        recoveryFileWriter.Error=null;TickRecoveryFloor();TickRecoveryFloor();
        Check(loads==1 && failedClientRecoveryWrites.Count==0,"consume exactly once after durable retry");
    }
    NpcShopState RoundTripShop(NpcShopState saved){
        using(var stream=new MemoryStream()){
            WriteNpcShopState(new BinaryWriter(stream),saved,null);
            stream.Position=0;
            return ReadNpcShopState(new BinaryReader(stream),null);
        }
    }
    void TestLateShelves(){
        Instance=this;
        merchant.shop.baseShopType=BaseShopController.AdditionalShopType.NONE;
        merchant.shop.shopkeepFSM=new object();
        var controllers=(List<ShopItemController>)NpcShopItems.value;
        controllers.Add(new ShopItemController {PickupObjectId=83,Acquired=true});
        merchant.slots.Add(new NpcShopSlotRuntime());
        var left=new Transform {position=new Vector2(1,0)};
        var right=new Transform {position=new Vector2(2,0)};
        foreach(var anchor in new[]{left,right,new Transform()})
            merchant.slots.Add(new NpcShopSlotRuntime {anchor=anchor,saved=new NpcShopSlot {position=anchor.position}});
        var empty=CaptureNpcShopState(merchant);
        foreach(var anchor in new[]{right,left}){
            var incoming=new ShopItemController {PickupObjectId=83,CurrentPrice=12};
            incoming.transform.parent=anchor;
            NpcShopItemInitialized(incoming,merchant.shop);
            controllers.Add(incoming);
        }
        var initial=RoundTripShop(CaptureNpcShopState(merchant));
        Check(initial.slots[1].index==2 && initial.slots[2].index==1 && initial.slots[1].price==12,"actual controller order, not anchor or pickup id");
        Check(initial.slots[0].sign && initial.slots[0].acquired && initial.slots[3].index==-1 && empty.slots[2].pickup==-1,"sold, empty and previous snapshot preserved");
        controllers[1].PickupObjectId=42;
        NpcShopItemInitialized(controllers[1],merchant.shop);
        var current=RoundTripShop(CaptureNpcShopState(merchant));
        Check(current.slots[2].index==1 && current.slots[2].pickup==42 && initial.slots[2].pickup==83,"in-place replacement");
        current.slots[2].index=2;
        bool rejected=false;
        try { RoundTripShop(current); } catch(InvalidDataException){ rejected=true; }
        Check(rejected,"duplicate shelf must not decode");
        var detached=new ShopItemController {PickupObjectId=88};
        detached.transform.parent=merchant.slots[3].anchor;
        NpcShopItemInitialized(detached,merchant.shop);
        rejected=false;
        try { RoundTripShop(CaptureNpcShopState(merchant)); } catch(InvalidDataException){ rejected=true; }
        Check(rejected,"unlisted controller must not get a guessed index");
        Instance=null;
    }
    public static void Run(){new DropRecovery().TestShopAndRetry();new DropRecovery().TestThrow();new DropRecovery().TestWriteFailure();new DropRecovery().TestFloor();new DropRecovery().TestLateShelves();}
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169'
[DropRecovery]::Run()
'PASS client drop recovery: merchant snapshot, late shelves, capture/encode/write failures, local reclaim, throw/roll/pit, floor handoff (offline)'
