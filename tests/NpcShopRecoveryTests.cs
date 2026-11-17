using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private void TakeOverChestCarry(ChestTeleporterItem item) { }
        partial void InstallNpcShopRecoveryHooks(Harmony harmony);
        private const byte RecoveryKindNpcHost=4;
        private const ushort NpcHostJournalFormat=2;
        private const int ClientJournalRestoreCapacity=8;
        private bool IsClient=true,sessionStarted=true,recoveryRuntimeEnabled=true;
        private bool ClientRecoveryBlocked,CheckpointLocalBlocked,applyingPickupGrant,spawningSharedPickup,localCloneWaiting;
        private bool npcWinchesterRewardAdvancing;
        private bool localGunSoulWaiting;
        private int localGunSoulCursedMaximum;
        private bool clientRecoveryRequired,clientRecoveryApplied,clientRecoveryInventoryPrepared,clientRecoveryArkFactoryReset;
        private bool clientJournalRestoreActive,clientRecoveryCompletionActive,settlementFinalized,localDowned;
        private bool incomeBaselineInstalled,incomeWalletRestored;
        private bool clientHostResumeRequired,clientHostResumePrepared,hostContinuationPending,hostContinuationPrepared,hostSelectingCharacter;
        private Guid participantId=Guid.NewGuid(),fixtureHost=Guid.NewGuid(),wireSessionId=Guid.NewGuid(),runId=Guid.NewGuid();
        private Guid incomeBaselineId,incomeBranchAuthority;
        private uint sessionEpoch=3,nextHitSequence;
        private uint gunSoulCompletedSequence,gunSoulWorldOnlineStartSequence;
        private byte mySlot=1;
        private int myFloor=4,hostFloorCounter=4,lastFollowedFloor=4,nextDropId=1,clientRecoveryWrites,clientRecoveryRestores;
        private int clientHostResumeRestores,hostContinuationRestores,nativeLoads;
        private float clientRecoveryTimer,recoveryHandshakeTimer,hostCheckpointNoticeUntil;
        private object clientLoadingFloor;
        private int manualPeer;
        private string recoveryError="",hostCheckpointError="",clientRecoveryPath="fixture-memory";
        private byte[] disk,lastClientJournalBytes;
        private ClientRecoveryJournal pendingClientJournal,availableClientJournal;
        private ClientJournalRestore pendingTeleporterJournalPosition;
        private ClientInventoryPreparation clientInventoryPreparation;
        private PlayerVitals localVitals=new PlayerVitals { sequence=1,health=3,maximum=3,hitboxSize=new Vector2(1,1) };
        private readonly ShopWorld world;
        private readonly WalletApplication wallet=new WalletApplication();
        private readonly HashSet<int> completedPickupGrants=new HashSet<int>();
        private readonly Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
        private readonly List<object> pendingLocalDrops=new List<object>();
        private readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
        private readonly Dictionary<PlayerController,ClientJournalRestore> clientJournalRestores=new Dictionary<PlayerController,ClientJournalRestore>();
        private readonly Dictionary<PlayerController,CheckpointNativeRestore> checkpointNativeRestores=new Dictionary<PlayerController,CheckpointNativeRestore>();
        private CheckpointNativeRestore activeCheckpointNativeRestore,hostCheckpointNativeRestore,clientCheckpointNativeRestore;
        private HostCheckpoint continuingHostCheckpoint,clientHostCheckpoint;
        private CheckpointNativeContext checkpointGenerationContext;
        private FloorDescriptor currentFloorDescriptor=new FloorDescriptor { generation=4 };
        private bool failAfterShop;
        private sealed class ShrineMeta { }
        private sealed class FloorDescriptor { public int generation,nextIndex;public byte pastMode,arkReset; }
        private sealed class HostCheckpoint
        {
            public Guid id=Guid.NewGuid();public uint layout=1;public FloorDescriptor floor=new FloorDescriptor();
            public CheckpointNativeContext native;public Dictionary<int,CheckpointPlayer> players=new Dictionary<int,CheckpointPlayer>();
        }
        private sealed class CheckpointNativeRestore
        { public PlayerController player;public CheckpointPlayer saved;public HostCheckpoint checkpoint;public bool completed,failed,floorLoadStarted; }
        private sealed class CoopLife { public Guid identity; }
        private sealed class NpcGunPayment { }
        private sealed class PendingDrop { public byte[] packet;public bool rejected; }
        private sealed class WalletApplication
        { public Guid BranchId=Guid.NewGuid(),PendingBaselineId;public uint WalletRevision;public ulong InMemoryAppliedCommit;public long InMemoryAppliedEarned; }
        private sealed class ClientInventoryPreparation
        {
            public PlayerController player;public object inventory,consumables;public ClientRecoveryJournal journal;
            public Guid wire,run,participant,host;public uint epoch;public byte slot;public int floor;public byte[] bytes;public bool completed;
        }
        private sealed class ClientJournalRestore
        {
            public PlayerController player;public ClientRecoveryJournal journal,snapshot;
            public int floor;public bool started,completed,failed,positionPending;public Vector2 positionBeforeRoomReplay;
            public List<GameObject> created=new List<GameObject>();public Dictionary<int,PendingDrop> drops=new Dictionary<int,PendingDrop>();
            public object contributions,trades;public WalletApplication wallet,walletAfter;public PlayerVitals vitals;
        }
        private EtgMultiplayerPlugin()
        {
            world=new ShopWorld();Instance=this;world.manager.PrimaryPlayer.carriedConsumables.Currency=200;
            world.manager.PrimaryPlayer.carriedConsumables.KeyBullets=5;
            world.manager.PrimaryPlayer.Blanks=2;
        }
        private void Activate() { world.Activate();Instance=this; }
        private static bool IsFinite(float value) { return !float.IsNaN(value)&&!float.IsInfinity(value); }
        private Guid ParticipantForSlot(int slot) { return slot==0?fixtureHost:participantId; }
        private string ConnectionText(int peer) { return "127.0.0.1:7777"; }
        private WalletApplication LocalWallet() { return wallet; }
        private void AssertNpcTradeInventoryCapture() { }
        private bool CanUseLocalNpc(PlayerController player) { return player!=null&&player==GameManager.Instance.PrimaryPlayer; }
        private static byte CaptureNpcOxItems(PlayerController player) { return 0; }
        private static int CaptureRecoveryChallengeMode() { return 0; }
        private NpcJailRecovery CaptureNpcJailRecovery(PlayerController player) { return null; }
        private List<NpcContribution> CaptureNpcContributions(RecoveryInventory inventory) { return new List<NpcContribution>(); }
        private byte[] CaptureLocalNpcTrades() { return NpcTradeCodec.Empty(); }
        private int persistCalls;
        private readonly List<NpcShopRecovery> purchaseCaptures = new List<NpcShopRecovery>();
        private void RecordPurchaseCapture()
        {
            persistCalls++;
            purchaseCaptures.Add(CaptureNpcShopRecovery(GameManager.Instance.PrimaryPlayer));
        }
        private sealed class NpcOxProgress { }
        private sealed class NpcGunslingTask { }
        private sealed class NpcWinchesterGame { }
        private sealed class NpcWinchesterShot { }
        private static List<NpcWinchesterGame> CaptureNpcWinchesterGames(PlayerController player)
        {
            return new List<NpcWinchesterGame>();
        }
        private static bool NpcWinchesterRecoveryReady(ClientRecoveryJournal journal) { return true; }
        private static void RestoreNpcWinchesterGames(ClientJournalRestore restore) { }
        private static void CleanupNpcWinchesterRestore(ClientJournalRestore restore) { }
        private static void WriteNpcWinchesterGames(BinaryWriter writer, List<NpcWinchesterGame> games)
        {
            if (games.Count != 0) throw new NotSupportedException("Winchester games are outside the shop fixture.");
            writer.Write(0x574e4332); writer.Write(0);
        }
        private static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcWinchesterGame>();
            if (reader.ReadInt32() != 0x574e4332 || reader.ReadInt32() != 0)
                throw new NotSupportedException("Winchester games are outside the shop fixture.");
            return new List<NpcWinchesterGame>();
        }
        private GunSoulRecovery CaptureGunSoulRecovery(PlayerController player, uint personalSequence)
        {
            return new GunSoulRecovery {
                waiting = localDowned && localGunSoulWaiting,
                pendingCursedMaximum = localGunSoulCursedMaximum,
                hollow = player.IsDarkSoulsHollow,
                cursedMaximum = player.healthHaver.CursedMaximum,
                personalSequence = personalSequence
            };
        }
        private static uint CaptureGunSoulPersonalSequence() { return 0; }
        private static void RestoreGunSoulPersonalSequence(uint sequence) { }
        private static void RestoreGunSoulRecoveryPlayer(PlayerController player, GunSoulRecovery saved) { }
        private static void RestoreGunSoulRecoveryAppearance(PlayerController player, GunSoulRecovery saved) { }
        private NpcOxProgress CaptureNpcOxProgress() { return null; }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress)
        {
            if (progress != null) throw new NotSupportedException("Ox progress is outside the shop fixture");
            writer.Write(0x4f585031); writer.Write(false);
        }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return null;
            if (reader.ReadInt32() != 0x4f585031) throw new InvalidDataException("Unexpected Ox section.");
            if (reader.ReadByte() != 0) throw new NotSupportedException("Ox progress is outside the shop fixture.");
            return null;
        }
        private void PrepareNpcOxRecovery(ClientRecoveryJournal journal)
        { if (journal.ox != null) throw new NotSupportedException("Ox progress is outside the shop fixture"); }
        private static class NpcOxSourceWire { public static bool Valid(NpcOxProgress progress) { return progress == null; } }
        private List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController player) { return new List<NpcGunslingTask>(); }
        private static void WriteNpcGunslingTasks(BinaryWriter writer, List<NpcGunslingTask> tasks)
        {
            if (tasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the shop fixture.");
            writer.Write(0x47534b31); writer.Write(0);
        }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcGunslingTask>();
            if (reader.ReadInt32() != 0x47534b31) throw new InvalidDataException("Unexpected Gunsling section.");
            if (reader.ReadInt32() != 0) throw new NotSupportedException("Gunsling tasks are outside the shop fixture.");
            return new List<NpcGunslingTask>();
        }
        private bool NpcGunslingRecoveryReady(ClientRecoveryJournal journal)
        {
            if (journal.gunslingTasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the shop fixture.");
            return true;
        }
        private void RestoreNpcOxSources(ClientJournalRestore restore)
        { if (restore.snapshot.ox != null) throw new NotSupportedException("Ox progress is outside the shop fixture"); }
        private void RestoreNpcGunslingTasks(ClientJournalRestore restore)
        { if (restore.snapshot.gunslingTasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the shop fixture"); }
        private void CleanupNpcGunslingRestore(ClientJournalRestore restore)
        { if (restore.snapshot.gunslingTasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the shop fixture"); }
        private void TickTeleporterJournalPosition() { }
        private static bool IsCompletePacket(byte[] packet) { throw new NotSupportedException("No escrow packets in shop fixture"); }
        private static Guid ReadParticipantId(byte[] packet,int offset) { throw new NotSupportedException("No escrow packets in shop fixture"); }
        private static PickupState ReadPickupMessage(byte[] packet,out int identity,out Vector2 position) { throw new NotSupportedException("No escrow packets in shop fixture"); }
        private bool CanCreateEnemyDummies() { return !GameManager.Instance.IsLoadingLevel; }
        private bool NativeFloorReady(FloorDescriptor descriptor) { return descriptor!=null&&!GameManager.Instance.IsLoadingLevel&&!Dungeon.IsGenerating; }
        private bool NativePlayerInputReady(PlayerController player) { return player!=null; }
        private static void WriteRecoveryFile(string path,byte kind,byte[] payload)
        {
            Instance.disk=PackRecoveryFile(kind,payload);
            Instance.RecordPurchaseCapture();
        }
        private bool QuarantineInvalidEscrows() { return false; }
        private void SetRecoveryError(string error) { recoveryError=error;Console.WriteLine("PRODUCT_ERROR "+error); }
        private void SetHostCheckpointError(string error) { hostCheckpointError=error;Console.WriteLine("PRODUCT_ERROR "+error); }
        private void LogBoth(string text) { Console.WriteLine("PRODUCT "+text); }
        private void TickNpcHostJournal(float delta) { }
        private void ProtectForRecovery() { }
        private void ReleaseRecoveryProtection() { }
        private void SelectRecoveredCharacter() { }
        private int recoveryHandshakes;
        private readonly List<Vector3> recoveryHandshakePositions=new List<Vector3>();
        private void SendClientRecoveryHandshake()
        { recoveryHandshakes++;recoveryHandshakePositions.Add(GameManager.Instance.PrimaryPlayer.transform.position); }
        private void ValidateClientRecoveryAssets(ClientRecoveryJournal journal) { ValidateRecoveryAssets(journal.inventory); }
        private void RequireClientInventoryPreparation(ClientRecoveryJournal journal,PlayerController player)
        { RequireRecovery(clientInventoryPreparation!=null&&clientInventoryPreparation.journal==journal&&clientInventoryPreparation.player==player,"Fixture preparation ownership"); }
        private bool ClientInventoryPreparationMatches(ClientInventoryPreparation prepared,ClientRecoveryJournal journal,PlayerController player)
        { return prepared.player==player&&prepared.journal==journal; }
        private void ResetArkPlayer(PlayerController player,byte mode) { throw new NotSupportedException("Ark excluded"); }
        private ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal journal,PlayerController player)
        {
            ClientRecoveryJournal snapshot=DecodeClientJournal(EncodeClientJournal(journal));
            RequireRecovery(snapshot!=null,"Real journal snapshot rejected");
            return new ClientJournalRestore { player=player,journal=journal,snapshot=snapshot,floor=myFloor,wallet=wallet,walletAfter=wallet,vitals=snapshot.vitals };
        }
        private bool GunSoulWorldRecoveryReady { get { return true; } }
        private uint? GunSoulWorldRecoveryTopologyCut { get { return null; } }
        private void TickGunSoulWorldRecovery(bool personalReady,bool topologyReady) { }
        private void TickGunSoulRecoveryWorld() { }
        private void QueueGunSoulRecoveryWorld(GunSoulRecovery saved,int savedFloor,PlayerController player) { }
        private readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults=new List<GunSoulResetWire.Frame>();
        private uint drillRoomAppliedSequence;
        private sealed class GunSoulResetWire
        {
            internal sealed class Frame
            {
                public uint sequence;
                public Guid participant;
                public int deaths;
                public byte members=2;
                public short cellX, cellY;
            }
            internal sealed class Step { }
        }
        private bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved,int journalDeaths,int journalFloor,
            uint requestedSequence,Vector3 requestedPosition,out uint appliedSequence)
        {
            appliedSequence=0;
            if(saved==null||journalFloor!=myFloor||requestedSequence<=saved.personalSequence)return true;
            if(!gunSoulRevivalReady)return false;
            appliedSequence=requestedSequence;
            if(gunSoulFixtureRevivedSequence!=requestedSequence)
            {
                gunSoulFixtureRevivedSequence=requestedSequence;
                GameManager.Instance.PrimaryPlayer.transform.position=requestedPosition;
            }
            return true;
        }
        private uint gunSoulFixtureRevivedSequence;
        private bool gunSoulRevivalReady=true;
        private uint clientGunSoulRecoverySequence;
        private void PrepareClientJournalCommit(ClientJournalRestore restore) { ValidateClientJournal(restore.snapshot); }
        private void RequireRecoveryManagedInputs(ClientJournalRestore restore)
        { RequireRecovery(restore.player==GameManager.Instance.PrimaryPlayer,"Fixture native player changed"); }
        private void StageClientRecoveryDrops(ClientJournalRestore restore) { RequireRecovery(restore.snapshot.drops.Count==0,"Escrow stage excluded"); }
        private bool ClientJournalRestoreCurrent(ClientJournalRestore restore) { return restore.floor==myFloor; }
        private bool ClientJournalRestoreRenewable(ClientJournalRestore restore,ClientRecoveryJournal journal,PlayerController player) { return myFloor>restore.floor; }
        private void RenewClientJournalRestore(ClientJournalRestore restore,ClientRecoveryJournal journal,PlayerController player) { restore.floor=myFloor; }
        private bool ClientJournalRestoreCommitted(ClientRecoveryJournal journal)
        { ClientJournalRestore restore;return clientJournalRestores.TryGetValue(GameManager.Instance.PrimaryPlayer,out restore)&&restore.journal==journal&&restore.completed&&!restore.failed; }
        private void RestoreNpcOxItems(ClientJournalRestore restore) { RequireRecovery((restore.snapshot.inventory.flags&0xc0)==0,"Ox excluded"); }
        private void RestoreNpcJailRecovery(ClientJournalRestore restore) { RequireRecovery(restore.snapshot.jail==null,"Jail mount excluded"); }
        private void InstallNpcContributionRecords(object records) { if(failAfterShop) throw new InvalidOperationException("fixture after shop failure"); }
        private void InstallLocalNpcTrades(object records) { }
        private static void InstallRecoveryWallet(WalletApplication target,WalletApplication source) { }
        private int EnvironmentId(byte kind,BaseShopController shop) { return (int)shop.transform.position.x+1; }
        private CheckpointNativeRestore BeginCheckpointNativeRestore(HostCheckpoint checkpoint,byte slot)
        {
            RequireRecovery(activeCheckpointNativeRestore==null&&checkpoint.players.ContainsKey(slot),"Fixture checkpoint owner unavailable");
            CheckpointPlayer saved=checkpoint.players[slot];
            RequireRecovery(saved.identity==participantId&&saved.slot==slot,"Fixture checkpoint owner mismatch");
            CheckpointNativeRestore restore=new CheckpointNativeRestore { player=GameManager.Instance.PrimaryPlayer,saved=saved,checkpoint=checkpoint };
            checkpointNativeRestores[restore.player]=restore;activeCheckpointNativeRestore=restore;return restore;
        }
        private bool CheckpointNativeRestoreMatches(CheckpointNativeRestore restore,bool nativeContext)
        { return restore!=null&&!restore.failed&&restore.player==GameManager.Instance.PrimaryPlayer; }
        private void RequireCheckpointNativeRestore(CheckpointNativeRestore restore,bool nativeContext)
        { RequireRecovery(activeCheckpointNativeRestore==restore&&CheckpointNativeRestoreMatches(restore,nativeContext),"Fixture checkpoint receipt retired"); }
        private string FailCheckpointNativeRestore(CheckpointNativeRestore restore,Exception error) { if(restore!=null)restore.failed=true;return error.Message; }
        private void RestoreNpcCheckpoint(CheckpointPlayer saved) { RequireRecovery(saved.npcContributions.Count==0,"NPC payment mount excluded"); }
        private void ApplyLocalDowning(PlayerController player,bool animate) { throw new NotSupportedException("Downed checkpoint excluded"); }
        private void PrepareCoopFloorLoad(int floor) { }
        private bool SelectCheckpointCharacter(byte character) { throw new NotSupportedException("Character selection excluded"); }
        private void InvokeNativeFloorDestination(FloorDescriptor floor) { nativeLoads++; }
        private uint CheckpointLayoutHash() { return 1; }
        private void ReleaseCheckpointRecoveryProtection(CheckpointNativeRestore restore) { }

        private static int cases,checks,failures,infrastructure;
        private static string currentCase;
        private static bool Check(bool condition,string detail)
        { checks++;if(!condition)failures++;Console.WriteLine((condition?"PASS ":"FAIL ")+currentCase+": "+detail);return condition; }
        private static void Run(string name,Action action)
        { cases++;currentCase=name;try { action(); } catch(Exception error) { infrastructure++;Console.WriteLine("INFRA "+name+": "+error); } }
        public static void ObserveKeySelection() { ShopWorld.Current.nativeCalls.Add("reselect"); }
        public static void ObserveInitialization(PickupObject __0) { ShopWorld.Current.nativeCalls.Add("initialize:"+__0.PickupObjectId); }
        public static void ObservePurchase(ShopItemController item) { ShopWorld.Current.nativeCalls.Add("purchase:"+item.item.PickupObjectId); }
        private static BaseShopController Shop(EtgMultiplayerPlugin plugin,BaseShopController.AdditionalShopType kind,int[] first,int[] second=null,int[] zone=null)
        {
            BaseShopController shop=plugin.world.Shop(kind,first,second,zone);
            plugin.world.FinishLoading();
            GameManager.Instance.PrimaryPlayer.CurrentRoom=shop.GetAbsoluteParentRoom();
            GameManager.Instance.PrimaryPlayer.transform.position=shop.GetAbsoluteParentRoom().origin;
            shop.GetAbsoluteParentRoom().Enter(GameManager.Instance.PrimaryPlayer);
            return shop;
        }
        private static byte[] Save(EtgMultiplayerPlugin plugin)
        {
            RequireRecovery(plugin.PersistClientRecovery()&&plugin.disk!=null,"Actual save failed: "+plugin.recoveryError);
            return (byte[])plugin.disk.Clone();
        }
        private static EtgMultiplayerPlugin Restart(EtgMultiplayerPlugin previous,byte[] disk,BaseShopController.AdditionalShopType kind,int[] first,
            out BaseShopController shop,int[] second=null,int[] zone=null,bool finish=true,bool startFsm=true)
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();plugin.participantId=previous.participantId;plugin.fixtureHost=previous.fixtureHost;
            plugin.pendingClientJournal=DecodeClientJournal(UnpackRecoveryFile(2,disk));
            RequireRecovery(plugin.pendingClientJournal!=null,"Actual current journal decode failed");
            plugin.clientRecoveryRequired=true;plugin.ClientRecoveryBlocked=true;
            shop=plugin.world.Shop(kind,first,second,zone,startFsm:startFsm);
            if(finish) { plugin.world.FinishLoading();plugin.TickClientRecovery(.1f);plugin.world.FlushDestroy(); }
            return plugin;
        }
        private static bool CapturedShop(ClientRecoveryJournal journal)
        { return Check(journal.shop!=null&&journal.shop.shops.Count==1,"journal contains actual purchased shop"); }
        private static void Purchase()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.BLACKSMITH,new[] {101,101},new[] {-1,102},new[] {103,-1});
            ShopItemController bought=ShopWorld.Items(shop)[0];Vector2 anchor=bought.transform.parent.position;
            bought.Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            Check(bought.Acquired&&bought==null&&GameManager.Instance.PrimaryPlayer.passiveItems.Count==1
                &&GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==180,"native purchase grants original item pays once and destroys shelf object");
            NpcShopSlotRuntime boughtSlot=plugin.npcShopRuntimes[shop].slots.Single(slot=>(Vector2)slot.anchor.position==anchor);
            Check(boughtSlot.sign!=null&&(Vector2)boughtSlot.sign.transform.position==anchor&&boughtSlot.sign.transform.parent==shop.transform,
                "native purchased soldout sign keeps shelf world position");
            ClientRecoveryJournal journal=plugin.CaptureClientJournal();if(!CapturedShop(journal))return;
            Check(journal.shop.shops[0].slots.Count==6&&journal.shop.shops[0].slots.Count(slot=>slot.pickup<0)==2,
                "physical empty anchors and subsidiary slots captured");
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.BLACKSMITH,new[] {108,109},out rebuilt,new[] {101,-1},new[] {-1,-1},finish:false);
            restored.world.FinishLoading();
            BaseShopController other=restored.world.Shop(BaseShopController.AdditionalShopType.GOOP,new[] {108,101},coordinate:60);
            restored.world.FinishLoading();restored.TickClientRecovery(.1f);restored.world.FlushDestroy();
            Check(restored.clientRecoveryApplied&&restored.recoveryError=="","actual same-floor transaction commits");
            NpcShopRuntime runtime=restored.npcShopRuntimes[rebuilt];
            NpcShopSlotRuntime retired=runtime.slots.Single(slot=>(Vector2)slot.anchor.position==anchor);
            restored.world.FlushDestroy();
            Check(retired.saved.acquired&&retired.item==null&&retired.sign!=null,"restored purchased anchor is retired");
            Check(retired.sign!=null&&(Vector2)retired.sign.transform.position==anchor&&retired.sign.transform.parent==rebuilt.transform,
                "restored soldout sign keeps shelf world position");
            Check(GameManager.Instance.PrimaryPlayer.passiveItems.Count==1&&GameManager.Instance.PrimaryPlayer.passiveItems[0].PickupObjectId==101
                &&GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==180,"real inventory mount and wallet retain purchased cut");
            Check(runtime.slots.Count(slot=>slot.item!=null&&slot.item.item.PickupObjectId==101)==1,"same pickup on other anchor remains for sale");
            Check(rebuilt.GetAbsoluteParentRoom().zones[0].gameObject.activeSelf&&runtime.zones[0].bodies.All(body=>body.enabled),
                "saved nonempty subsidiary restores visibility and collision after empty regeneration");
            int warps=restored.world.warps,events=restored.world.events.Count;
            restored.RestoreClientJournalTransaction(restored.pendingClientJournal);
            Check(restored.world.warps==warps&&restored.world.events.Count==events&&GameManager.Instance.PrimaryPlayer.passiveItems.Count==1,
                "duplicate transaction does not purchase grant warp or replay events");
            Check(GameManager.Instance.ExtantShopTrackableGuids.OrderBy(value=>value).SequenceEqual(
                new[] {"item-101","item-101","item-101","item-102","item-103","item-108"}),
                "exact stock multiset removes regenerated contribution and preserves other shop");
            Check(ShopWorld.Items(other).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {108,101})
                &&ShopWorld.Items(other).All(item=>item!=null&&!item.Acquired),"other shop stock stays intact");
        }
        private static void PersistentAndCurrency()
        {
            foreach(BaseShopController.AdditionalShopType kind in new[] {BaseShopController.AdditionalShopType.GOOP,BaseShopController.AdditionalShopType.BLANK,
                BaseShopController.AdditionalShopType.KEY,BaseShopController.AdditionalShopType.CURSE,BaseShopController.AdditionalShopType.TRUCK})
            {
                EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,kind,new[] {105});
                ShopItemController item=ShopWorld.Items(shop)[0];if(kind==BaseShopController.AdditionalShopType.BLANK)item.CurrencyType=ShopItemController.ShopCurrencyType.BLANKS;
                int price=item.ModifiedPrice;item.Interact(GameManager.Instance.PrimaryPlayer);item.Interact(GameManager.Instance.PrimaryPlayer);
                Check(!item.Acquired&&item!=null&&GameManager.Instance.PrimaryPlayer.passiveItems.Count==2,"persistent native purchase twice "+kind);
                Check(kind==BaseShopController.AdditionalShopType.KEY?GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets==5-2*price
                    :GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==200-2*price,"native currency branch "+kind);
                byte[] saved=Save(plugin);BaseShopController rebuilt;EtgMultiplayerPlugin restored=Restart(plugin,saved,kind,new[] {101},out rebuilt);
                Check(restored.clientRecoveryApplied&&ShopWorld.Items(rebuilt)[0].item.PickupObjectId==105&&!ShopWorld.Items(rebuilt)[0].Acquired,
                    "persistent shelf stays purchasable after restore "+kind);
                if(kind==BaseShopController.AdditionalShopType.CURSE)
                    Check(GameManager.Instance.PrimaryPlayer.ownerlessStatModifiers.Sum(modifier=>modifier.amount)==5,"curse costs restored without recharging");
                if(kind==BaseShopController.AdditionalShopType.BLANK)Check(GameManager.Instance.PrimaryPlayer.Blanks==4,"native blanks gained once per purchase");
            }
        }
        private static void ActiveOverflow()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(102).gameObject,GameManager.Instance.PrimaryPlayer);
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(103).gameObject,GameManager.Instance.PrimaryPlayer);
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {108});
            ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            Check(GameManager.Instance.PrimaryPlayer.activeItems.Count==2&&GameManager.Instance.PrimaryPlayer.activeItems.Any(item=>item.PickupObjectId==103)
                &&GameManager.Instance.PrimaryPlayer.activeItems.Any(item=>item.PickupObjectId==108),
                "real GetEquippedWith replaces old full-slot active");
            Check(Resources.FindObjectsOfTypeAll<PlayerItem>().Count(item=>item.PickupObjectId==102&&item.GetComponent<DebrisObject>()!=null)==1,
                "real DropActiveItem and Drop create old-item ground object");
            byte[] saved=Save(plugin);BaseShopController rebuilt;EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {102},out rebuilt);
            Check(restored.clientRecoveryApplied&&GameManager.Instance.PrimaryPlayer.activeItems.Count==2
                &&GameManager.Instance.PrimaryPlayer.activeItems.Any(item=>item.PickupObjectId==108),
                "actual active pickup codec and inventory mount preserve purchased active");
        }
        private static void PurchaseSnapshotBoundary()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(102).gameObject,GameManager.Instance.PrimaryPlayer);
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(103).gameObject,GameManager.Instance.PrimaryPlayer);
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {108});
            plugin.persistCalls=0;plugin.purchaseCaptures.Clear();
            ShopItemController bought=ShopWorld.Items(shop)[0];
            int writes=plugin.clientRecoveryWrites;
            bought.Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            Check(plugin.persistCalls==1,"purchase persists exactly once after native grant, charge and stock retire");
            Check(plugin.clientRecoveryWrites==writes+1,
                "purchase writes exactly one recovery file after the automatic drop");
            Check(plugin.purchaseCaptures.Count==1&&plugin.purchaseCaptures[0].shops.Count==1,
                "purchase capture is a complete shop snapshot");
            NpcShopState saved=plugin.purchaseCaptures[0].shops[0];
            Check(saved.slots.Any(slot=>slot.acquired&&slot.pickup==108)
                &&GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==170,
                "persist observes final wallet and sold shelf, not intermediate grant/drop");
            Check(plugin.npcShopPurchasing==0,"purchase scope clears after native Interact returns");
            Check(plugin.persistCalls==1,"automatic active drop inside grant cannot write an earlier journal");
            EtgMultiplayerPlugin failed=new EtgMultiplayerPlugin();
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(102).gameObject,GameManager.Instance.PrimaryPlayer);
            LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(103).gameObject,GameManager.Instance.PrimaryPlayer);
            BaseShopController failShop=Shop(failed,BaseShopController.AdditionalShopType.GOOP,new[] {108});
            failed.failAfterShop=true;failed.persistCalls=0;
            try { ShopWorld.Items(failShop)[0].Interact(GameManager.Instance.PrimaryPlayer); } catch(Exception) { }
            Check(failed.npcShopPurchasing==0,"failed purchase clears scope without retrying");
        }
        private static void Theft(bool forced,bool success)
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {101,102});
            GameManager.Instance.PrimaryPlayer.IsCapableOfStealing=true;plugin.world.randomValue=success?0:1;
            if(!success)AccessTools.PropertySetter(typeof(BaseShopController),"StealChance").Invoke(shop,new object[] {.1f});
            if(forced)ShopWorld.Items(shop)[0].ForceSteal(GameManager.Instance.PrimaryPlayer);else ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);
            plugin.world.FlushDestroy();bool received=forced||success;
            Check(GameManager.Instance.PrimaryPlayer.passiveItems.Count==(received?1:0)&&GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==200,
                "native steal grant and unpaid wallet match outcome");
            Check(GameManager.Instance.PrimaryPlayer.IsThief==received&&GameManager.Instance.PrimaryPlayer.ownerlessStatModifiers.Count==(received?1:0),
                "capture follows native thief and curse tail");
            if(received)Check(shop.StealChance==.1f&&shop.ItemsStolen==1,"non-Bello successful steal lowers chance once");
            if(!success)Check(shop.WasCaughtStealing&&ShopWorld.Items(shop).Where(item=>item!=null).All(item=>item.Locked),"native failure refuses service and locks stock");
            byte[] saved=Save(plugin);BaseShopController rebuilt;EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {103,105},out rebuilt);
            Check(restored.clientRecoveryApplied&&rebuilt.WasCaughtStealing==!success&&GameManager.Instance.PrimaryPlayer.IsThief==received,
                "restored theft outcome matches complete transaction cut");
            Check(!restored.world.events.Contains("caughtStealing")&&!restored.world.events.Contains("stolen"),"restore does not replay stealing events");
            if(!success)
            {
                GameManager.Instance.PrimaryPlayer.CurrentRoom=GameManager.Instance.Dungeon.data.room;ShopWorld.UpdateShop(rebuilt);restored.world.FlushDestroy();
                Check(Convert.ToInt32(NpcShopStateField.GetValue(rebuilt))==5,"native refused shop becomes Gone on ordinary exit");
            }
        }
        private static void RatQuota(int limit)
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();GameManager.Instance.Dungeon.tileIndices.tilesetId=limit==2?GlobalDungeonData.ValidTilesets.CATACOMBGEON:GlobalDungeonData.ValidTilesets.FORGEGEON;
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.RESRAT_SHORTCUT,new[] {101,102,103});
            ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            byte[] saved=Save(plugin);BaseShopController rebuilt;EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.RESRAT_SHORTCUT,new[] {105,101,102},out rebuilt);
            GameManager.Instance.Dungeon.tileIndices.tilesetId=limit==2?GlobalDungeonData.ValidTilesets.CATACOMBGEON:GlobalDungeonData.ValidTilesets.FORGEGEON;
            if(!Check(restored.clientRecoveryApplied,"precondition rat restore commits"))return;
            Check((int)NpcShopPurchased.GetValue(rebuilt)==1,"restored native free quota already includes first purchase");
            List<ShopItemController> live=ShopWorld.Items(rebuilt).Where(item=>item!=null&&!item.Acquired).ToList();
            for(int index=0;index<limit-1;index++)live[index].Interact(GameManager.Instance.PrimaryPlayer);
            restored.world.FlushDestroy();
            Check(ShopWorld.Items(rebuilt).All(item=>item.Acquired)&&GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==200,
                "real final purchase invokes native recursive out-of-stock at floor quota");
            Check(!ShopWorld.Keeper(rebuilt).IsInteractable,"native rat quota locks keeper after final grant");
        }
        private static void RatKey()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();GameStats permanent=new GameStats();permanent.SetStat(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY,100);
            GameStatsManager.Instance.m_characterStats.Add(PlayableCharacters.Pilot,permanent);
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {104});ShopItemController key=ShopWorld.Items(shop)[0];
            key.Interact(GameManager.Instance.PrimaryPlayer);
            Check(!key.Acquired&&GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==0&&GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==300,
                "real insufficient Rat key purchase pays partial total without grant");
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {101},out rebuilt,finish:false);
            GameStats savedPermanent=new GameStats();savedPermanent.SetStat(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY,250);
            GameStatsManager.Instance.m_characterStats.Add(PlayableCharacters.Pilot,savedPermanent);
            restored.world.FinishLoading();restored.TickClientRecovery(.1f);
            Check(GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==300,
                "native total does not double count permanent contribution");
            restored.RestoreClientJournalTransaction(restored.pendingClientJournal);
            Check(GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==300&&ShopWorld.Items(rebuilt)[0].ModifiedPrice==700,
                "duplicate restore does not add installment again");
            GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency=700;ShopWorld.Items(rebuilt)[0].Interact(GameManager.Instance.PrimaryPlayer);
            Check(GameManager.Instance.PrimaryPlayer.passiveItems.Any(item=>item is SpecialKeyItem)&&GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==1000,
                "remaining native payment completes actual key purchase");
        }
        private static void StartGate(bool cancel)
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.NONE,new[] {101,102,106});
            byte[] saved=Save(plugin);BaseShopController rebuilt;EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.NONE,new[] {103,105,106},out rebuilt,finish:false);
            rebuilt.GetAbsoluteParentRoom().root.SetActive(false);
            restored.TickClientRecovery(.1f);
            if(!Check(!restored.clientRecoveryApplied&&restored.world.warps==0&&restored.clientJournalRestores.Count==0&&restored.recoveryError=="",
                "unfinished saved Start prevents transaction and warp"))return;
            rebuilt.GetAbsoluteParentRoom().root.SetActive(true);Dungeon.IsGenerating=true;restored.world.Frame();
            Check(!restored.npcShopRuntimes[rebuilt].started,"first native yield does not mark runtime started");
            if(cancel)
            {
                rebuilt.GetAbsoluteParentRoom().root.SetActive(false);rebuilt.GetAbsoluteParentRoom().root.SetActive(true);
                Dungeon.IsGenerating=false;restored.world.Frame();restored.world.Frame();restored.TickClientRecovery(.1f);
                Check(restored.world.starts[0].cancelled&&!restored.npcShopRuntimes[rebuilt].started&&!restored.clientRecoveryApplied,
                    "conditional interrupted Start stays stopped and gate does not invent completion");
                Console.WriteLine("BOUNDARY conditional room deactivation is not established as reachable during normal loading");
                return;
            }
            restored.world.Frame();restored.TickClientRecovery(.1f);
            Check(!restored.clientRecoveryApplied,"generation wait keeps recovery closed");
            Dungeon.IsGenerating=false;restored.world.Frame();restored.world.Frame();restored.TickClientRecovery(.1f);
            Check(restored.clientRecoveryApplied&&restored.world.warps==1,"normal complete Start enables one recovery transaction");
            Check(BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance==plugin.pendingChance(saved),"saved pending Start does not repeat Bello chance increment");
        }
        private float pendingChance(byte[] saved) { return DecodeClientJournal(UnpackRecoveryFile(2,saved)).shop.personal.stealChance; }
        private static void StateAndPresentation()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.NONE,new[] {101,102,106});
            TalkDoerLite keeper=ShopWorld.Keeper(shop);keeper.spriteAnimator.Play(keeper.spriteAnimator.GetClipByName("idle"),.1f,0,false);
            AccessTools.PropertySetter(typeof(BaseShopController),"State").Invoke(shop,new[] {Enum.ToObject(NpcShopStateField.FieldType,1)});
            keeper.IsTalking=true;keeper.IsTalking=false;keeper.ForceNonInteractable=true;
            byte[] saved=Save(plugin);BaseShopController rebuilt;EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.NONE,new[] {103,105,106},out rebuilt,finish:false);
            TalkDoerLite after=ShopWorld.Keeper(rebuilt);
            after.spriteAnimator.GetClipByName("idle").frames[0].triggerEvent=true;
            restored.world.FinishLoading();restored.TickClientRecovery(.1f);restored.world.FlushDestroy();
            Check(ShopWorld.Items(rebuilt)[0].CurrentPrice==40&&Convert.ToInt32(NpcShopStateField.GetValue(rebuilt))==1,"restore does not re-enter GunDrawn price doubling");
            NpcShopRecovery stored=DecodeClientJournal(UnpackRecoveryFile(2,saved)).shop;
            NpcShopState storedState=stored.shops[0];
            Check(storedState.clip=="idle"&&storedState.bello!=null&&storedState.bello.idleAnimation=="idle"
                &&after.spriteAnimator.CurrentClip!=null&&after.spriteAnimator.CurrentClip.name=="idle"
                &&after.aiAnimator.IsPlaying("idle")&&after.spriteAnimator.CurrentFrame==0
                &&after.spriteAnimator.clipTime==0&&after.spriteAnimator.Playing&&restored.world.animationEvents==0,
                "Bello idle restart suppresses a real first-frame event");
            after.spriteAnimator.SetFrame(2,true);Check(restored.world.animationEvents==1,"later native frame event remains active");
            Check(!after.IsInteractable&&after.ForceNonInteractable&&(float)NpcShopInteractableTimer.GetValue(after)>.0f,"short native talk timer and force lock captured independently");
            BraveTime.DeltaTime=1;after.FixtureUpdate();BraveTime.DeltaTime=.1f;
            Check(after.IsInteractable&&after.ForceNonInteractable,"native timer can finish without clearing force lock");
            int resets=rebuilt.shopkeepFSM.Fsm.resets;rebuilt.shopkeepFSM.FsmVariables.mode.Value="later";
            rebuilt.gameObject.SetActive(false);rebuilt.gameObject.SetActive(true);rebuilt.shopkeepFSM.OnEnable();
            Check(rebuilt.shopkeepFSM.Fsm.resets==resets&&rebuilt.shopkeepFSM.FsmVariables.mode.Value=="later","applied FSM binding does not reset later state on re-enable");
        }
        private static void OrdinaryAnimation()
        {
            foreach(bool playing in new[] {true,false})
            {
                EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
                BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {101});
                tk2dSpriteAnimator animator=ShopWorld.Keeper(shop).spriteAnimator;
                animator.Play(animator.GetClipByName("idle"),.15f,0,false);
                if(!playing)animator.Stop();
                byte[] saved=Save(plugin);BaseShopController rebuilt;
                EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {102},out rebuilt);
                tk2dSpriteAnimator after=ShopWorld.Keeper(rebuilt).spriteAnimator;
                Check(restored.clientRecoveryApplied&&after.CurrentClip.name=="idle"&&after.CurrentFrame==1
                    &&Math.Abs(after.clipTime-1.5f)<.0001f&&after.Playing==playing,
                    "ordinary keeper restores frame clock and playing state "+playing);
                Check(restored.world.animationEvents==0,"ordinary keeper suppresses restored Play and SetFrame events "+playing);
                after.SetFrame(2,true);
                Check(restored.world.animationEvents==1,"ordinary keeper later event remains active "+playing);
            }
        }
        private static void GunSoulHandshake()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {101});
            plugin.localDowned=true;plugin.localGunSoulWaiting=true;
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {102},out rebuilt,finish:false);
            restored.coopLives[restored.mySlot]=new CoopLife {identity=restored.participantId};
            restored.world.FinishLoading();restored.TickClientRecovery(.1f);
            Check(restored.pendingClientJournal.gunSoul.waiting&&restored.clientRecoveryApplied
                &&restored.recoveryHandshakes==1&&restored.clientGunSoulRecoverySequence==0,
                "unselected GunSoul journal reaches handshake without a revival result");
            restored.gunSoulRecoveryResults.Add(new GunSoulResetWire.Frame {participant=restored.participantId,
                deaths=restored.pendingClientJournal.vitals.deaths,sequence=2,cellX=20,cellY=1});
            restored.gunSoulRevivalReady=false;restored.TickClientRecovery(1f);
            Check(restored.recoveryHandshakes==1&&restored.clientGunSoulRecoverySequence==0,
                "selected GunSoul journal waits for helper completion before handshake");
            restored.gunSoulRevivalReady=true;restored.TickClientRecovery(1f);
            Check(restored.recoveryHandshakes==2&&restored.clientGunSoulRecoverySequence==2,
                "selected GunSoul journal advertises completed personal sequence");
        }
        private static void CleanupAfterShop()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {101,102});
            ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {103,105},out rebuilt,finish:false);
            restored.failAfterShop=true;restored.world.FinishLoading();restored.TickClientRecovery(.1f);
            ClientJournalRestore receipt;
            if(!Check(restored.clientJournalRestores.TryGetValue(GameManager.Instance.PrimaryPlayer,out receipt),"precondition transaction reached controlled post-shop failure"))return;
            Check(receipt.failed&&!receipt.completed&&!restored.clientRecoveryApplied&&restored.recoveryError=="Client restore failed: fixture after shop failure",
                "exact injected post-shop error consumes the actual failed transaction");
            Check(receipt.created.Count>0&&restored.npcShopRestored==null&&restored.npcShopRuntimes[rebuilt].pending==null,
                "real cleanup cancels installed shop pending state");
            restored.world.FlushDestroy();
            Check(receipt.created.All(root=>root==null)&&rebuilt.GetAbsoluteParentRoom().interactables.Count==0,
                "real cleanup deregisters and destroys its recreated shelves and signs");
            int warps=restored.world.warps;restored.failAfterShop=false;restored.TickClientRecovery(.1f);
            Check(!restored.clientRecoveryApplied&&restored.world.warps==warps&&restored.clientJournalRestores.Count==1,
                "failed native attempt is not silently replayed");
        }
        private static void DeferredFsm()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {101});
            shop.shopkeepFSM.FsmVariables.mode.Value="savedMode";shop.shopkeepFSM.FsmVariables.talked.Value=true;
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {102},out rebuilt,finish:false);
            restored.world.FinishLoading();rebuilt.GetAbsoluteParentRoom().root.SetActive(false);restored.TickClientRecovery(.1f);
            if(!Check(restored.clientRecoveryApplied,"precondition fully started inactive shop restores"))return;
            NpcShopRestoredFsm binding=rebuilt.shopkeepFSM.GetComponent<NpcShopRestoredFsm>();
            if(!Check(binding!=null&&!binding.applied&&rebuilt.shopkeepFSM.Fsm.resets==0,"inactive FSM defers actual binding without resetting engine"))return;
            ClientRecoveryJournal pending=restored.CaptureClientJournal();
            Check(pending.shop.shops[0].mode=="savedMode"&&pending.shop.shops[0].talked,"capture preserves deferred mode instead of regenerated FSM values");
            rebuilt.GetAbsoluteParentRoom().root.SetActive(true);rebuilt.shopkeepFSM.OnEnable();
            Check(binding.applied&&rebuilt.shopkeepFSM.Fsm.resets==1&&rebuilt.shopkeepFSM.FsmVariables.mode.Value=="savedMode"
                &&rebuilt.shopkeepFSM.FsmVariables.talked.Value,"actual OnEnable hook applies deferred binding once");
            rebuilt.shopkeepFSM.OnEnable();Check(rebuilt.shopkeepFSM.Fsm.resets==1,"duplicate enable does not repeat binding");
        }
        private static void CrossFloor()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.NONE,new[] {101,102,106});
            ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            MidGameStaticShopData personal=BaseShopController.GetStaticShopDataForMidGameSave();personal.MainShopkeepStealChance=.35f;BaseShopController.LoadFromMidGameSave(personal);
            byte[] saved=Save(plugin);
            EtgMultiplayerPlugin restored=new EtgMultiplayerPlugin();restored.participantId=plugin.participantId;restored.fixtureHost=plugin.fixtureHost;
            restored.myFloor=restored.lastFollowedFloor=5;restored.currentFloorDescriptor.generation=5;
            restored.pendingClientJournal=DecodeClientJournal(UnpackRecoveryFile(2,saved));restored.clientRecoveryRequired=true;
            if(!Check(restored.PrepareRecoveryForFloorLoad(),"precondition actual cross-floor preparation succeeds"))return;
            Check(Math.Abs(BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance-.35f)<.0001f
                &&GameManager.Instance.PrimaryPlayer.passiveItems.Count==1,"pre-load restores personal shop cut and real inventory");
            BaseShopController nextShop=Shop(restored,BaseShopController.AdditionalShopType.NONE,new[] {103,105,106});restored.TickClientRecovery(.1f);restored.world.FlushDestroy();
            Check(restored.clientRecoveryApplied&&restored.recoveryError==""&&restored.world.warps==0,"later-floor transaction commits without old-floor warp");
            Check(restored.npcShopRuntimes[nextShop].pending==null&&ShopWorld.Items(nextShop).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {103,105,106})
                &&ShopWorld.Items(nextShop).All(item=>!item.Acquired),"old shelves and free quotas do not replace new-floor stock");
            Check(Math.Abs(BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance-.6f)<.0001f,
                "new-floor original Start adds probability exactly once after pre-load");
        }
        private static CheckpointPlayer Checkpoint(EtgMultiplayerPlugin plugin,float chance,bool newRun=false)
        {
            MidGameStaticShopData shop=BaseShopController.GetStaticShopDataForMidGameSave();shop.MainShopkeepStealChance=chance;BaseShopController.LoadFromMidGameSave(shop);
            return DecodeCheckpointPlayer(EncodeCheckpointPlayer(plugin.CaptureCheckpointPlayer(newRun)));
        }
        private static HostCheckpoint HostInput(CheckpointPlayer saved,float hostChance)
        {
            HostCheckpoint checkpoint=new HostCheckpoint { native=new CheckpointNativeContext { shop=new MidGameStaticShopData { MainShopkeepStealChance=hostChance },run=new RunData() } };
            checkpoint.players.Add(saved.slot,saved);return checkpoint;
        }
        private static void CheckpointPersonal(bool load)
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            GameStatsManager.Instance.AccumulatedBeetleMerchantChance=.6f;GameStatsManager.Instance.AccumulatedUsedBeetleMerchantChance=.4f;
            GameStatsManager.Instance.m_flags.Add(GungeonFlags.SHOP_HAS_MET_BEETLE);
            CheckpointPlayer saved=Checkpoint(plugin,.35f);
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.NONE,new[] {101,102,106});
            ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            GameStatsManager.Instance.AccumulatedBeetleMerchantChance=.9f;GameStatsManager.Instance.m_flags.Add(GungeonFlags.SHOP_BEETLE_ACTIVE);
            ClientRecoveryJournal later=plugin.CaptureClientJournal();
            if(load)
            {
                Guid identity=plugin.participantId,host=plugin.fixtureHost;
                byte[] laterBytes=EncodeClientJournal(later),savedBytes=EncodeCheckpointPlayer(saved);
                plugin=new EtgMultiplayerPlugin();plugin.participantId=identity;plugin.fixtureHost=host;
                later=DecodeClientJournal(laterBytes);saved=DecodeCheckpointPlayer(savedBytes);
                plugin.clientRecoveryRequired=true;
            }
            plugin.pendingClientJournal=later;
            plugin.clientHostCheckpoint=HostInput(saved,.8f);plugin.clientHostResumeRequired=true;
            if(!Check(plugin.PrepareHostContinuationForFloorLoad(load),"precondition real checkpoint prepare succeeds"))return;
            Check(Math.Abs(BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance-(load?.35f:.6f))<.0001f,
                "client restores own checkpoint probability");
            Check(GameStatsManager.Instance.AccumulatedBeetleMerchantChance==.6f&&GameStatsManager.Instance.AccumulatedUsedBeetleMerchantChance==.4f
                &&!GameStatsManager.Instance.m_flags.Contains(GungeonFlags.SHOP_BEETLE_ACTIVE)&&GameStatsManager.Instance.m_flags.Contains(GungeonFlags.SHOP_HAS_MET_BEETLE),
                "checkpoint personal Beetle values override newer journal and host context");
            if(!load)
            {
                plugin.world.FlushDestroy();Check(ShopWorld.Items(shop).All(item=>item!=null&&!item.Acquired),"stay-floor restores actual entry stock");
                float chance=BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance;
                plugin.PrepareHostContinuationForFloorLoad(false);Check(BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance==chance,"same checkpoint prepare does not add another Start increment");
            }
            else
            {
                BaseShopController newShop=Shop(plugin,BaseShopController.AdditionalShopType.NONE,new[] {103,105,106});
                Check(Math.Abs(BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance-.6f)<.0001f
                    &&plugin.npcShopRuntimes[newShop].pending==null&&ShopWorld.Items(newShop).All(item=>!item.Acquired),
                    "fresh-process native Start uses checkpoint personal value and ignores later journal shelves");
            }
        }
        private static void HostPersonal()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();plugin.IsClient=false;plugin.mySlot=0;plugin.fixtureHost=plugin.participantId;
            CheckpointPlayer saved=Checkpoint(plugin,.3f);plugin.continuingHostCheckpoint=HostInput(saved,.9f);plugin.hostContinuationPending=true;
            plugin.TickHostContinuation();
            Check(plugin.hostContinuationPrepared&&plugin.nativeLoads==1&&Math.Abs(BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance-.3f)<.0001f,
                "host actual continuation restores its personal snapshot after context");
            plugin.TickHostContinuation();Check(!plugin.hostContinuationPending&&plugin.nativeLoads==1,"host completion does not repeat personal restore or load");
        }
        private static void NewRunPersonal()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            BaseShopController.LoadFromMidGameSave(new MidGameStaticShopData {MainShopkeepStealChance=.2f,MainShopkeepItemsStolen=3,EmptyFutureShops=true});
            GameManager.Instance.PrimaryPlayer.IsThief=true;
            GameStatsManager.Instance.Session.SetStat(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY,300);
            GameStatsManager.Instance.AccumulatedBeetleMerchantChance=.6f;GameStatsManager.Instance.AccumulatedUsedBeetleMerchantChance=.4f;
            GameStatsManager.Instance.m_flags.Add(GungeonFlags.SHOP_HAS_MET_BEETLE);
            CheckpointPlayer saved=DecodeCheckpointPlayer(EncodeCheckpointPlayer(plugin.CaptureCheckpointPlayer(true)));
            if(!Check(saved!=null&&saved.shop!=null,"precondition real new-run checkpoint player roundtrip"))return;
            Check(saved.shop.stealChance==1&&saved.shop.stolen==0&&!saved.shop.empty&&!saved.shop.thief,
                "new-run capture resets run-local shop history");
            Check(saved.shop.ratKeyPaid==300&&saved.shop.beetleChance==.6f&&saved.shop.beetleUsedChance==.4f&&saved.shop.metBeetle,
                "new-run capture keeps personal Rat payment and Beetle progress");
            Check(GameManager.Instance.PrimaryPlayer.IsThief&&BaseShopController.GetStaticShopDataForMidGameSave().MainShopkeepStealChance==.2f,
                "new-run capture does not mutate current native state");
        }
        private static void GoneRollback(bool initiallyGone)
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();CheckpointPlayer saved=Checkpoint(plugin,.2f);
            if(initiallyGone) { MidGameStaticShopData empty=BaseShopController.GetStaticShopDataForMidGameSave();empty.EmptyFutureShops=true;BaseShopController.LoadFromMidGameSave(empty);saved.shop.empty=true; }
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.NONE,new[] {101,102,106});
            TalkDoerLite keeper=ShopWorld.Keeper(shop);
            for(int repeat=0;repeat<2;repeat++)
            {
                if(!initiallyGone)AccessTools.PropertySetter(typeof(BaseShopController),"State").Invoke(shop,new[] {Enum.ToObject(NpcShopStateField.FieldType,5)});
                plugin.world.FlushDestroy();
                BelloBinding binding=plugin.BindBello(shop);binding.AppliedSequence=8;binding.TeleportCompleted=true;
                plugin.belloReactions[binding.Id]=new BelloReactionFrame { State=BelloShopState.Gone,Sequence=8 };
                plugin.clientHostResumePrepared=false;plugin.clientHostResumeRequired=true;plugin.clientHostCheckpoint=HostInput(saved,.9f);
                if(!Check(plugin.PrepareHostContinuationForFloorLoad(false),"precondition rollback "+repeat))return;
                plugin.world.FlushDestroy();
                if(keeper.ultraFortunesFavor!=null)keeper.ultraFortunesFavor.Start();
                Check(initiallyGone?keeper.ultraFortunesFavor==null:keeper.ultraFortunesFavor!=null&&keeper.specRigidbody.PixelColliders.Count==2,
                    "rollback respects initial shield and does not accumulate colliders "+repeat);
                Check(!plugin.belloReactions.ContainsKey(binding.Id)&&binding.AppliedSequence==0&&!binding.TeleportCompleted,"rollback retires stale Bello reaction "+repeat);
            }
        }
        private static void JournalThenCheckpoint()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();CheckpointPlayer checkpoint=Checkpoint(plugin,.25f);
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.NONE,new[] {101,102,106});
            ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            byte[] disk=Save(plugin);BaseShopController rebuilt;EtgMultiplayerPlugin restored=Restart(plugin,disk,BaseShopController.AdditionalShopType.NONE,new[] {103,105,106},out rebuilt);
            if(!Check(restored.clientRecoveryApplied,"precondition journal restores before later checkpoint"))return;
            restored.clientHostCheckpoint=HostInput(checkpoint,.9f);restored.clientHostResumeRequired=true;
            if(!Check(restored.PrepareHostContinuationForFloorLoad(false),"precondition later checkpoint prepare"))return;
            restored.world.FlushDestroy();
            Check(ShopWorld.Items(rebuilt).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {101,102,106})&&ShopWorld.Items(rebuilt).All(item=>!item.Acquired),
                "journal preserves original entry stock for later stay-floor checkpoint");
        }
        private static void RandomGunInitialization()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns=true;
            BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.RESRAT_SHORTCUT,new[] {107,101,103});
            Check((int)NpcShopPurchased.GetValue(shop)==1&&ShopWorld.Items(shop)[0].Acquired
                &&plugin.world.nativeCalls.Count(value=>value=="purchase:107")==1&&plugin.world.differentiators==3,
                "fresh native random-gun initialization retires gun and consumes one rat quota");
            Check(GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Count==0&&GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency==200,
                "initial ForceOutOfStock neither grants a gun nor charges wallet");
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.RESRAT_SHORTCUT,new[] {107,105,108},out rebuilt,finish:false);
            GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns=true;restored.world.FinishLoading();
            Check((int)NpcShopPurchased.GetValue(rebuilt)==0&&restored.world.differentiators==0
                &&!restored.world.nativeCalls.Any(value=>value.StartsWith("purchase:",StringComparison.Ordinal)),
                "pending native setup suppresses differentiator and rat quota side effects");
            restored.world.nativeCalls.Clear();int beforeDifferentiators=restored.world.differentiators;
            restored.TickClientRecovery(.1f);restored.world.FlushDestroy();
            if(!Check(restored.clientRecoveryApplied&&restored.recoveryError=="","precondition random-gun journal transaction commits"))return;
            Check(restored.world.differentiators==beforeDifferentiators
                &&!restored.world.nativeCalls.Any(value=>value.StartsWith("purchase:",StringComparison.Ordinal)),
                "journal rebuild suppresses differentiator and rat quota side effects");
            Check((int)NpcShopPurchased.GetValue(rebuilt)==1&&ShopWorld.Items(rebuilt)[0].Acquired
                &&ShopWorld.Items(rebuilt)[0]==null&&ShopWorld.Items(rebuilt)[1].item.PickupObjectId==101
                &&ShopWorld.Items(rebuilt)[2].item.PickupObjectId==103&&GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns,
                "restored quota and shelves preserve actual initial gun retirement");
            int calls=restored.world.nativeCalls.Count;restored.RestoreClientJournalTransaction(restored.pendingClientJournal);
            Check(restored.world.nativeCalls.Count==calls&&restored.world.differentiators==beforeDifferentiators
                &&(int)NpcShopPurchased.GetValue(rebuilt)==1,"duplicate restore repeats no native initialization effects");
        }
        private static void BelloFirstEntry()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();CheckpointPlayer checkpoint=Checkpoint(plugin,.25f);
            BaseShopController shop=plugin.world.Shop(BaseShopController.AdditionalShopType.NONE,new[] {101,102});
            shop.shopItems.defaultItemDrops.elements.Add(new WeightedGameObject {gameObject=PickupObjectDatabase.GetById(106).gameObject});
            plugin.world.FinishLoading();
            Check(ShopWorld.Items(shop).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {101,102})
                &&!(bool)NpcShopEntered.GetValue(shop),"initial stock has no key before first room entry");
            plugin.world.nativeCalls.Clear();int differentiators=plugin.world.differentiators;
            PlayerController player=GameManager.Instance.PrimaryPlayer;player.CurrentRoom=shop.GetAbsoluteParentRoom();player.transform.position=player.CurrentRoom.origin;
            player.CurrentRoom.Enter(player);
            Check(plugin.world.nativeCalls.SequenceEqual(new[] {"reselect","initialize:106"})&&plugin.world.differentiators==differentiators+1
                &&ShopWorld.Items(shop).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {106,102}),
                "first entry performs one real key selection then initialization");
            player.CurrentRoom.Enter(player);
            Check(plugin.world.nativeCalls.Count==2,"ordinary repeated entry does not select another key");
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.NONE,new[] {103,105},out rebuilt,finish:false);
            rebuilt.shopItems.defaultItemDrops.elements.Add(new WeightedGameObject {gameObject=PickupObjectDatabase.GetById(106).gameObject});
            restored.world.FinishLoading();restored.world.nativeCalls.Clear();restored.TickClientRecovery(.1f);restored.world.FlushDestroy();
            if(!Check(restored.clientRecoveryApplied&&restored.recoveryError=="","precondition first-entry journal transaction commits"))return;
            Check(restored.world.nativeCalls.SequenceEqual(new[] {"initialize:106","initialize:102","warp"})
                &&ShopWorld.Items(rebuilt).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {106,102}),
                "journal installs selected key before warp without another selection");
            restored.world.nativeCalls.Clear();restored.clientHostCheckpoint=HostInput(checkpoint,.9f);restored.clientHostResumeRequired=true;
            if(!Check(restored.PrepareHostContinuationForFloorLoad(false),"precondition first-entry checkpoint rollback commits"))return;
            restored.world.FlushDestroy();
            Check(restored.world.nativeCalls.SequenceEqual(new[] {"initialize:101","initialize:102"})
                &&ShopWorld.Items(rebuilt).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {101,102}),
                "checkpoint restores pre-entry stock without premature reselection");
            restored.world.nativeCalls.Clear();differentiators=restored.world.differentiators;
            GameManager.Instance.PrimaryPlayer.CurrentRoom.Enter(GameManager.Instance.PrimaryPlayer);
            Check(restored.world.nativeCalls.SequenceEqual(new[] {"reselect","initialize:106"})&&restored.world.differentiators==differentiators+1
                &&ShopWorld.Items(rebuilt).Select(item=>item.item.PickupObjectId).SequenceEqual(new[] {106,102}),
                "first entry after checkpoint reselects exactly once in native order");
            GameManager.Instance.PrimaryPlayer.CurrentRoom.Enter(GameManager.Instance.PrimaryPlayer);
            Check(restored.world.nativeCalls.Count==2,"repeated entry after checkpoint does not repeat selection");
        }
        private static void BelloStateRestore()
        {
            EtgMultiplayerPlugin ordinary=new EtgMultiplayerPlugin();
            BaseShopController plain=Shop(ordinary,BaseShopController.AdditionalShopType.GOOP,new[] {101});
            byte[] plainSaved=Save(ordinary);BaseShopController plainRebuilt;
            EtgMultiplayerPlugin plainRestored=Restart(ordinary,plainSaved,BaseShopController.AdditionalShopType.GOOP,new[] {101},out plainRebuilt);
            Check(plainRestored.clientRecoveryApplied
                &&!plainRebuilt.shopkeepFSM.FsmVariables.bools.ContainsKey("IsBetrayed"),
                "ordinary shop does not take the Bello-only Idlin path");
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();
            BaseShopController shop=plugin.world.Shop(BaseShopController.AdditionalShopType.NONE,new[] {101,102});
            shop.shopItems.defaultItemDrops.elements.Add(new WeightedGameObject {gameObject=PickupObjectDatabase.GetById(106).gameObject});
            plugin.world.FinishLoading();
            GameManager.Instance.PrimaryPlayer.CurrentRoom=shop.GetAbsoluteParentRoom();
            GameManager.Instance.PrimaryPlayer.transform.position=shop.GetAbsoluteParentRoom().origin;
            shop.GetAbsoluteParentRoom().Enter(GameManager.Instance.PrimaryPlayer);
            HutongGames.PlayMaker.FsmVariables variables=shop.shopkeepFSM.FsmVariables;
            variables.FindFsmBool("IsBetrayed").Value=true;
            variables.FindFsmString("IdleAnimName").Value="gun_idle";
            variables.FindFsmString("IdleChatKey").Value="#SHOPKEEP_ANGRY_CHAT";
            variables.FindFsmString("IdleChatStopperKey").Value="#SHOPKEEP_ANGRY_STOP";
            variables.FindFsmString("PurchaseAnimName").Value="gun_talk";
            variables.FindFsmString("PurchaseChatKey").Value="#SHOPKEEP_PURCHASE_ANGRY";
            variables.FindFsmString("TalkAnimName").Value="gun_talk";
            shop.shopkeepFSM.Fsm.SetState("Idlin");
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.NONE,new[] {101,102},out rebuilt,
                startFsm:false);
            rebuilt.shopkeepFSM.Fsm.Started=false;
            restored.world.FinishLoading();
            rebuilt.gameObject.SetActive(false);
            rebuilt.gameObject.SetActive(true);
            rebuilt.shopkeepFSM.Start();rebuilt.shopkeepFSM.OnEnable();restored.world.FlushDestroy();
            HutongGames.PlayMaker.FsmVariables restoredVariables=rebuilt.shopkeepFSM.FsmVariables;
            Check(restored.clientRecoveryApplied&&restoredVariables.FindFsmBool("IsBetrayed").Value
                &&rebuilt.shopkeepFSM.Fsm.state=="Idlin",
                "Bello restore enters actual Idlin and restores IsBetrayed");
            Check(restoredVariables.FindFsmString("IdleAnimName").Value=="gun_idle"
                &&restoredVariables.FindFsmString("IdleChatKey").Value=="#SHOPKEEP_ANGRY_CHAT"
                &&restoredVariables.FindFsmString("IdleChatStopperKey").Value=="#SHOPKEEP_ANGRY_STOP"
                &&restoredVariables.FindFsmString("PurchaseAnimName").Value=="gun_talk"
                &&restoredVariables.FindFsmString("PurchaseChatKey").Value=="#SHOPKEEP_PURCHASE_ANGRY"
                &&restoredVariables.FindFsmString("TalkAnimName").Value=="gun_talk",
                "Bello restore retains all six real strings including gun_idle");
            Check(ShopWorld.Keeper(rebuilt).aiAnimator.IsPlaying("gun_idle")
                &&ShopWorld.Keeper(rebuilt).spriteAnimator.CurrentClip!=null
                &&ShopWorld.Keeper(rebuilt).spriteAnimator.CurrentClip.name=="gun_idle",
                "restored Bello idle uses gun_idle rather than clearing the AI action state");
        }
        private static void UnstartedFsm()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {101});
            shop.shopkeepFSM.FsmVariables.mode.Value="savedBeforeStart";shop.shopkeepFSM.FsmVariables.talked.Value=true;
            byte[] saved=Save(plugin);BaseShopController rebuilt;
            EtgMultiplayerPlugin restored=Restart(plugin,saved,BaseShopController.AdditionalShopType.GOOP,new[] {102},out rebuilt,startFsm:false);
            if(!Check(restored.clientRecoveryApplied&&restored.recoveryError=="","precondition restore completes before FSM Start invocation"))return;
            NpcShopRestoredFsm binding=rebuilt.shopkeepFSM.GetComponent<NpcShopRestoredFsm>();
            if(!Check(binding!=null&&!binding.applied&&!rebuilt.shopkeepFSM.Fsm.Started&&rebuilt.shopkeepFSM.Fsm.resets==0,
                "never-started FSM retains unapplied saved binding"))return;
            rebuilt.shopkeepFSM.OnEnable();
            Check(!binding.applied&&rebuilt.shopkeepFSM.Fsm.resets==0,"OnEnable before Start cannot consume the binding");
            ClientRecoveryJournal journal=restored.CaptureClientJournal();
            Check(journal.shop.shops[0].mode=="savedBeforeStart"&&journal.shop.shops[0].talked,
                "capture retains mode while FSM has never started");
            rebuilt.shopkeepFSM.Start();
            Check(binding.applied&&rebuilt.shopkeepFSM.Fsm.Started&&rebuilt.shopkeepFSM.Fsm.resets==1
                &&rebuilt.shopkeepFSM.FsmVariables.mode.Value=="savedBeforeStart"&&rebuilt.shopkeepFSM.FsmVariables.talked.Value,
                "Start hook consumes the saved binding exactly once");
            rebuilt.shopkeepFSM.FsmVariables.mode.Value="laterNativeMode";rebuilt.gameObject.SetActive(false);
            rebuilt.gameObject.SetActive(true);rebuilt.shopkeepFSM.OnEnable();
            Check(rebuilt.shopkeepFSM.Fsm.resets==1&&rebuilt.shopkeepFSM.FsmVariables.mode.Value=="laterNativeMode",
                "later enable preserves native progress after Start binding");
        }
        private static void GenerationSampling()
        {
            Harmony generation=new Harmony("etgm.tests.shop.generation");
            generation.Patch(AccessTools.Method(typeof(GameStatsManager),"GetFlag",new[] {typeof(GungeonFlags)}),
                prefix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"CheckpointGenerationFlagPrefix"));
            generation.Patch(AccessTools.Method(typeof(GameStatsManager),"GetPlayerStatValue",new[] {typeof(TrackedStats)}),
                prefix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"CheckpointGenerationStatPrefix"));
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();GameStatsManager stats=GameStatsManager.Instance;
            stats.Session.SetStat(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY,200);
            GameStats permanent=new GameStats();permanent.SetStat(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY,100);stats.m_characterStats.Add(PlayableCharacters.Pilot,permanent);
            stats.m_flags.Add(GungeonFlags.SHOP_HAS_MET_BEETLE);stats.AccumulatedBeetleMerchantChance=.6f;stats.AccumulatedUsedBeetleMerchantChance=.4f;
            CheckpointPlayer checkpoint=Checkpoint(plugin,.35f);HostCheckpoint host=HostInput(checkpoint,.8f);
            host.native.generationStats=new GameStats();host.native.generationStats.SetStat(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY,900);
            host.native.flags.Add(GungeonFlags.SHOP_BEETLE_ACTIVE);plugin.ApplyCheckpointNativeContext(host.native);
            if(!Check(!stats.GetFlag(GungeonFlags.SHOP_HAS_MET_BEETLE)&&stats.GetFlag(GungeonFlags.SHOP_BEETLE_ACTIVE)
                &&stats.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==900,
                "precondition real generation hooks expose host flag and stat override"))return;
            ClientRecoveryJournal journal=DecodeClientJournal(EncodeClientJournal(plugin.CaptureClientJournal()));
            CheckpointPlayer sampled=DecodeCheckpointPlayer(EncodeCheckpointPlayer(plugin.CaptureCheckpointPlayer(false)));
            if(!Check(journal!=null&&sampled!=null,"precondition actual generation-window captures decode"))return;
            Check(journal.shop.personal.metBeetle&&sampled.shop.metBeetle&&!journal.shop.personal.beetleActive&&!sampled.shop.beetleActive,
                "checkpoint and journal retain local flags under generation override");
            Check(journal.shop.personal.ratKeyPaid==300&&sampled.shop.ratKeyPaid==300,
                "checkpoint and journal retain local rat total under generation override");
            plugin.clientHostCheckpoint=host;plugin.clientHostResumeRequired=true;
            if(!Check(plugin.PrepareHostContinuationForFloorLoad(true),"precondition personal restore executes while generation overrides remain installed"))return;
            Check(stats.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==900&&stats.Session.GetStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==200
                &&CaptureNpcShopPersonal(GameManager.Instance.PrimaryPlayer).ratKeyPaid==300,
                "personal restore preserves local native stat components under public override");
            Check(stats.m_flags.Contains(GungeonFlags.SHOP_HAS_MET_BEETLE)&&!stats.m_flags.Contains(GungeonFlags.SHOP_BEETLE_ACTIVE)
                &&stats.AccumulatedBeetleMerchantChance==.6f&&stats.AccumulatedUsedBeetleMerchantChance==.4f,
                "personal restore retains local Beetle state rather than host generation flags");
            plugin.checkpointGenerationContext=null;
            Check(stats.GetPlayerStatValue(TrackedStats.AMOUNT_PAID_FOR_RAT_KEY)==300&&stats.GetFlag(GungeonFlags.SHOP_HAS_MET_BEETLE)
                &&!stats.GetFlag(GungeonFlags.SHOP_BEETLE_ACTIVE),"cleared generation context exposes restored local public values");
        }
        private static void Codec()
        {
            EtgMultiplayerPlugin plugin=new EtgMultiplayerPlugin();BaseShopController shop=Shop(plugin,BaseShopController.AdditionalShopType.GOOP,new[] {101});
            PlayerController nativePlayer=GameManager.Instance.PrimaryPlayer;
            Vector2 hitboxOffset=new Vector2(.25f,.5f);
            nativePlayer.specRigidbody.HitboxPixelCollider.UnitCenter=(Vector2)nativePlayer.transform.position+hitboxOffset;
            ShopWorld.Items(shop)[0].Interact(GameManager.Instance.PrimaryPlayer);plugin.world.FlushDestroy();
            ClientRecoveryJournal journal=plugin.CaptureClientJournal();journal.jail=new NpcJailRecovery { held=1 };journal.jail.unlocked.Add(23);
            NpcTrade trade=new NpcTrade { id=Guid.NewGuid(),host=journal.host,branch=Guid.NewGuid(),participant=journal.identity,service=Guid.NewGuid(),epoch=journal.epoch,floor=journal.floor,kind=1 };
            byte[] equipment;
            using(MemoryStream stream=new MemoryStream())using(BinaryWriter writer=new BinaryWriter(stream))
            { WriteRecoveryEquipment(writer,new List<RecoveryEquipment> {new RecoveryEquipment {state=new PickupState {kind=1,pickupId=107}}},1);equipment=stream.ToArray(); }
            trade.payments.Add(new NpcTradePayment {id=Guid.NewGuid(),equipment=equipment,stage=NpcTradePaymentStage.Reserved,local=NpcTradeLocalPayment.Waiting});
            journal.npcTransactions=NpcTradeCodec.Encode(new List<NpcTrade> {trade});
            journal.gunSoul.hollow=true;journal.gunSoul.cursedMaximum=2;journal.gunSoul.personalSequence=7;
            GunSoulPileRecovery pile=new GunSoulPileRecovery {id=1,currency=9,position=new Vector3(20,1,0)};
            pile.passives.Add(new RecoveryEquipment {state=new PickupState {kind=2,pickupId=101}});
            journal.gunSoul.piles.Add(pile);
            journal.gunSoul.bonfiredRooms.Add(new IntVector2(20,0));
            journal.gunSoul.bonfires.Add(new GunSoulBonfireRecovery {pickupId=489,room=new IntVector2(20,0),position=new Vector3(21,1,0)});
            journal.gunSoul.lastBonfire=0;journal.gunSoul.bonfireSequence=3;
            byte[] payload=EncodeClientJournal(journal);ClientRecoveryJournal decoded=DecodeClientJournal(UnpackRecoveryFile(2,PackRecoveryFile(2,payload)));
            if(!Check(decoded!=null,"real complete current journal with nested transaction decodes"))return;
            Check(decoded.inventory.passives.Count==1&&decoded.jail.held==1&&decoded.shop.shops[0].slots[0].acquired&&NpcTradeCodec.Decode(decoded.npcTransactions).Count==1,
                "real inventory vitals jail nested trade and shop coexist");
            Check(decoded.gunSoul!=null&&decoded.gunSoul.hollow&&decoded.gunSoul.cursedMaximum==2
                &&decoded.gunSoul.personalSequence==7&&decoded.gunSoul.piles.Count==1
                &&decoded.gunSoul.piles[0].currency==9&&decoded.gunSoul.piles[0].passives[0].state.pickupId==101
                &&decoded.gunSoul.bonfires.Count==1&&decoded.gunSoul.lastBonfire==0
                &&decoded.shop.shops[0].slots[0].acquired,"real GunSoul codec and nonempty shop journal coexist");
            Check(DecodeClientJournal(payload.Take(payload.Length-1).ToArray())==null&&DecodeClientJournal(payload.Concat(new byte[] {1}).ToArray())==null,
                "real journal rejects truncated suffix");
            byte[] framed=PackRecoveryFile(2,payload);framed[framed.Length-1]^=1;
            Check(UnpackRecoveryFile(2,framed)==null,"existing product integrity check rejects corrupt framing");
            CheckpointPlayer player=plugin.CaptureCheckpointPlayer(false);player.npcTransactions=NpcTradeCodec.Encode(new List<NpcTrade> {trade});
            player.gunSoul=journal.gunSoul;
            CheckpointPlayer restored=DecodeCheckpointPlayer(EncodeCheckpointPlayer(player));
            Check(restored!=null&&restored.slot==plugin.mySlot&&restored.vitals.hitboxOffset==hitboxOffset
                &&restored.vitals.hitboxSize==nativePlayer.specRigidbody.HitboxPixelCollider.UnitDimensions,
                "real checkpoint capture and codec preserve owner and moved collider geometry");
            Check(restored!=null&&restored.shop!=null&&NpcTradeCodec.Decode(restored.npcTransactions).Count==1,"real per-player checkpoint codec preserves shop and legal nested trade");
            Check(restored!=null&&restored.gunSoul!=null&&restored.gunSoul.personalSequence==7
                &&restored.gunSoul.piles[0].currency==9&&restored.gunSoul.bonfireSequence==3
                &&restored.shop!=null,"real GunSoul codec and personal shop checkpoint coexist");
            journal.shop.shops[0].stealChance=float.NaN;Check(DecodeClientJournal(EncodeClientJournal(journal))==null,"shop reader rejects NaN probability");
            journal.shop.shops[0].stealChance=.1f;journal.shop.shops[0].slots.Add(journal.shop.shops[0].slots[0].Copy());
            Check(DecodeClientJournal(EncodeClientJournal(journal))==null,"shop reader rejects duplicate shelf anchor");
        }
        public static int Main(string[] arguments)
        {
            string selected=arguments.Length==0?"All":arguments[0];
            try
            {
                Harmony harmony=new Harmony("etgm.tests.shop.recovery");new EtgMultiplayerPlugin().InstallNpcShopRecoveryHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(BaseShopController),"ReinitializeFirstItemToKey"),prefix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"ObserveKeySelection"));
                harmony.Patch(AccessTools.Method(typeof(ShopItemController),"Initialize",new[] {typeof(PickupObject),typeof(BaseShopController)}),
                    prefix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"ObserveInitialization"));
                harmony.Patch(AccessTools.Method(typeof(BaseShopController),"PurchaseItem"),prefix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"ObservePurchase"));
                if(selected=="All"||selected=="Transactions")
                {
                    Run("purchase",Purchase);Run("persistent",PersistentAndCurrency);Run("active-overflow",ActiveOverflow);
                    Run("purchase-snapshot-boundary",PurchaseSnapshotBoundary);
                    Run("steal-success",()=>Theft(false,true));Run("steal-failed",()=>Theft(false,false));Run("force-steal",()=>Theft(true,false));
                    Run("rat-quota-2",()=>RatQuota(2));Run("rat-quota-3",()=>RatQuota(3));Run("rat-key",RatKey);
                }
                if(selected=="All"||selected=="Lifecycle")
                { Run("start-gate",()=>StartGate(false));Run("conditional-start-interruption",()=>StartGate(true));Run("presentation",StateAndPresentation);Run("ordinary-animation",OrdinaryAnimation);Run("gunsoul-handshake",GunSoulHandshake);Run("cleanup",CleanupAfterShop);Run("deferred-fsm",DeferredFsm); }
                if(selected=="All"||selected=="Checkpoint")
                {
                    Run("checkpoint",()=>CheckpointPersonal(false));Run("checkpoint-new-load",()=>CheckpointPersonal(true));Run("checkpoint-host",HostPersonal);
                    Run("checkpoint-gone",()=>GoneRollback(false));Run("checkpoint-initial-gone",()=>GoneRollback(true));Run("journal-then-checkpoint",JournalThenCheckpoint);
                    Run("cross-floor",CrossFloor);Run("checkpoint-new-run",NewRunPersonal);
                }
                if(selected=="All"||selected=="Codec")Run("codec",Codec);
                if(selected=="All"||selected=="GunSoulPosition")RunGunSoulJournalPositionCases();
                if(selected=="Review"||selected=="Stock")Run("purchase",Purchase);
                if(selected=="Review"||selected=="PurchaseBoundary")Run("purchase-snapshot-boundary",PurchaseSnapshotBoundary);
                if(selected=="All"||selected=="Review"||selected=="RandomGuns")Run("random-gun-initialization",RandomGunInitialization);
                if(selected=="All"||selected=="Review"||selected=="BelloEntry")Run("bello-first-entry",BelloFirstEntry);
                if(selected=="All"||selected=="Review"||selected=="BelloState")Run("bello-state-restore",BelloStateRestore);
                if(selected=="All"||selected=="Review"||selected=="FsmStart")Run("unstarted-fsm",UnstartedFsm);
                if(selected=="All"||selected=="Review"||selected=="GenerationSampling")Run("generation-sampling",GenerationSampling);
            }
            catch(Exception error) { infrastructure++;Console.WriteLine("INFRA setup: "+error); }
            Console.WriteLine("NPC-SHOP-RECOVERY cases="+cases+" checks="+checks+" failures="+failures+" infrastructure="+infrastructure);
            return infrastructure!=0?2:failures!=0?1:0;
        }
    }
    public static class SteamJoinTargets
    { public static bool IsSteamPeerAddress(string value) { throw new NotSupportedException("Fixture journals use actual IP parser, Steam address excluded"); } }
}
