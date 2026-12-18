#requires -Version 7
# C#5 product slices with in-memory native/disk seams. No game, sockets or file writes.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $root 'src'))
function Resolve-EtgmSrc([string]$fileName) {
    $hits = $sourceFiles.Where({ $_.Name -ceq $fileName })
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
# Project only exercised owner members; retain their real field state and method bodies.
function CoreSlice($part, $type, $spec) {
    $path = Resolve-EtgmSrc "EtgMultiplayer$part.cs"
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $decl = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
    if ($decl.Count -ne 1) { throw "Expected exactly one $part.$type" }
    if (!$spec) { return $decl[0].ToString() }
    $wanted = $spec.Split(' ')
    $seen = @()
    $parts = foreach ($member in $decl[0].Members) {
        $ids = @($member.Identifier.ValueText) + @($member.Declaration.Variables.Identifier.ValueText)
        $matched = @($wanted | Where-Object { $_ -cin $ids })
        if ($matched.Count) { $seen += $matched; $member.ToString() }
    }
    foreach ($id in $wanted) { if ($id -cnotin $seen) { throw "Missing $type.$id" } }
    "private sealed class $type {" + [Environment]::NewLine + ($parts -join [Environment]::NewLine) + [Environment]::NewLine + '}'
}
$coreSlices = @(
    CoreSlice RecoveryCompletion ClientRecoveryCompletionGateCore
    CoreSlice RecoveryCommit ClientJournalRestoreGuardCore
    CoreSlice TeleporterEye TeleporterPositionTicket
    CoreSlice TeleporterEye DeferredTeleporterJournalPositionCore 'pendingTeleporterJournalPosition Snapshot Cancel DeferCompleted'
    CoreSlice PickupGrantAndIdentityCore PickupGrantAndIdentityCore 'nextDropId NextDropId RestoreDropId'
    CoreSlice CombatReplicationProgressCore CombatReplicationProgressCore 'nextHitSequence HitSequence RestorePublishedHitSequence'
    CoreSlice GunSoulWorld GunSoulOnlineWorldReceiptCore 'gunSoulWorldOnlineStartSequence RestoreJournal'
    CoreSlice Vitals LocalVitalsCheckpointCore 'localVitals Snapshot InstallCheckpointSnapshot'
    CoreSlice IncomeBaselinePersistenceCore IncomeBaselinePersistenceCore 'incomeBaselineId incomeBranchAuthority BaselineId BranchAuthority AdoptAuthoritativeBranch AdoptWalletBaseline'
    CoreSlice ActiveUseLedgerCore ActiveUseLedgerCore 'damageCreditAppliedGeneration damageCreditAppliedSequence activeItemDamageCreditAppliedTotal damageCreditAppliedTotal DamageCreditAppliedGeneration DamageCreditAppliedSequence NativeAppliedTotal DamageCreditAppliedTotal RestoreCredit'
) -join [Environment]::NewLine
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$index = New-TestInputIndex -VirtualSource @(
    @{ Path = 'Signatures.cs'; Text = 'namespace EtgMultiplayer { public struct PeerHandle {} public partial class EtgMultiplayerPlugin { private class HostCheckpoint {} private class ClientRecoveryHandshake {} private class PlayerVitals {} } }' }
    foreach ($part in 'Identity','RecoveryCompletion','RecoveryCommit','HostContinuation') {
        $path = Resolve-EtgmSrc "EtgMultiplayer$part.cs"
        @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
    }
)
function Product($name) { Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name }
$names = 'RecoveryIdentityMatches NextHostContinuationEpoch PersistHostContinuationEpoch OwnsClientRecoveryAcknowledgement ClientRecoveryPublicationCurrent ReleaseCompletedClientRecoveryProtection CompleteClientRecoveryHandshake' -split ' '
$names += 'RestoreClientJournalTransaction InstallClientJournalNative PublishClientJournalInstallation RequireRecoveryManagedInputs RequireClientJournalRestore ClientJournalRestoreCurrent CleanupClientRecoveryStage' -split ' '
$slice = New-TestProjection -Index $index -MemberIds @(
    "F:$owner.clientRecoveryGate"
    "P:$owner.clientRecoveryRequired"
    "P:$owner.pendingClientJournal"
    "P:$owner.clientRecoveryHandshake"
    (Get-TestMember -Index $index -TypeName $owner -Kind NestedType -Name ClientJournalRestore).Id
    foreach ($name in $names) { (Product $name).Id }
)
function InOrder([string]$text,[string[]]$phrases) {
    $at = -1
    foreach ($phrase in $phrases) {
        $at = $text.IndexOf($phrase,$at+1,[StringComparison]::Ordinal)
        if ($at -lt 0) { throw "Missing/out-of-order product handoff: $phrase" }
    }
}
InOrder (Product 'RestoreClientJournalTransaction').Source @('clientJournalRestores.Add(player, restore)','InstallClientJournalNative(restore, appliedInventory)','PublishClientJournalInstallation(restore)')
InOrder (Product 'PublishClientJournalInstallation').Source @(
    'RequireRecoveryManagedInputs(restore)','RestoreNpcGunslingTasks(restore)','RequireRecoveryManagedInputs(restore)',
    'RestoreNpcWinchesterGames(restore)','RequireRecoveryManagedInputs(restore)','InstallNpcContributionRecords(',
    'pendingDrops.Clear()','InstallRecoveryWallet(','currencyState.InstallIncome()','currencyState.incomeBaselinePersistence.AdoptWalletBaseline(restore.wallet)',
    'currencyState.SetWalletRestored(true)','currencyState.incomeBaselinePersistence.AdoptAuthoritativeBranch(restore.snapshot.incomeBranch)','localVitalsCheckpoint.InstallCheckpointSnapshot(restore.vitals)','restore.completed = true','LogBoth(')
InOrder (Product 'BeginHostContinuation').Source @('ValidateHostCheckpointAssets(checkpoint)','checkpoint.DifficultyRules.Equals','PersistHostContinuationEpoch(checkpoint, epoch)','ClearPeerState()','ApplyContinuationRunDifficulty(')
$apply = (Product 'ApplyClientRecoveryCompletion').Source
if ($apply -match 'ClearInputOverride|CurrentInputState\s*=|PreventAllDamage\s*=') { throw 'Staged recovery released native protection early.' }
Write-Host 'PASS journal install/proof and continuation validation/persistence/apply ordering'
$readiness = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerRecoveryReadiness.cs'))
$readiness = $readiness.Substring($readiness.IndexOf('namespace EtgMultiplayer',[StringComparison]::Ordinal))
$fixture = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
using EtgMultiplayerPlugin = Stage5912;

/* RECOVERY GATE */
namespace EtgMultiplayer {
    public struct WireSessionKey {
        public Guid WireSessionId;
        public uint SessionEpoch;
        public WireSessionKey(Guid id, uint epoch) { WireSessionId=id; SessionEpoch=epoch; }
        public bool IsValid { get { return WireSessionId!=Guid.Empty && SessionEpoch!=0; } }
        public static string ShortId(Guid id) { return id.ToString("N").Substring(0,8); }
    }
}
/* READINESS */
public sealed class Stage5912 {
/* PRODUCT */
    enum PlayerInputState { AllInput }
    class Health { public bool PreventAllDamage=true; }
    class PlayerController {
        public int DeathsThisRun=1;
        public List<PickupObject> additionalItems=new List<PickupObject>();
        public Vector2 position;
        public PlayerController transform {get{return this;}}
        public void WarpToPoint(Vector2 v,bool a,bool b){position=v;}
        public PlayerInputState CurrentInputState;
        public Health healthHaver = new Health();
        public bool Locked=true;
        public Action OnClear;
        public void ClearInputOverride(string key) { Locked=false; if(OnClear!=null) OnClear(); }
        public void SetInputOverride(string key) { Locked=true; }
    }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public Dungeonator.DungeonData data=new Dungeonator.DungeonData();
        public GameManager Dungeon {get{return this;}}
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    struct PeerHandle { public int id; }
    class ClientRecoveryHandshake {
        public PlayerController player;
        public GameManager manager;
        public Guid wire, run, participant;
        public uint epoch, binding;
        public byte slot;
        public int floor;
        public PeerHandle connection;
    }
    class ClientRecoveryCompletion {
        public ClientRecoveryHandshake handshake;
        public PlayerController player, coopOwner;
        public Health health;
        public bool started, failed, completed, restoredAlive, nextDowned, coopDamage, recoveryDamage, debug, godMode, nativeDamage;
        public int coopOwnerId, playerId;
    }
    class HostCheckpoint {
        public uint epoch;
        public Floor floor=new Floor();
        public Saved[] players={new Saved()};
        public bool DifficultyMigratedFromLegacy;
    }
    class Floor { public uint epoch; }
    class Saved { public int nativeSaveSlot; }
    class Lobby { public int installs; public void NoteBaselineInstalled(){installs++;} }
    static Stage5912 Instance;
    readonly ClientRecoveryCompletionGateCore clientRecoveryCompletionGate=new ClientRecoveryCompletionGateCore();
    bool sessionStarted=true, IsClient=true, hosting;
    uint sessionEpoch=10, localOriginBinding=9, clientRecoveryCompletedEpoch;
    Guid wireSessionId=Guid.NewGuid(), runId=Guid.NewGuid(), participantId=Guid.NewGuid();
    byte mySlot=1;
    int myFloor=8, applied, saved, errors, proofLogs, writes;
    const string RecoveryInput="etgm-recovery";
    const int ClientRecoveryCompletionCapacity=8, RecoveryHandshakeVitalsOffset=0;
    PeerHandle manualPeer=new PeerHandle {id=1};

    Dictionary<PlayerController,ClientRecoveryCompletion> clientRecoveryCompletions =
        new Dictionary<PlayerController,ClientRecoveryCompletion>();
    Lobby steamLobby=new Lobby();
    bool diskFailure, nativeFailure, protectionSeen;
    Stage5912(){
        Instance=this; GameManager.Instance=new GameManager();
        pickupGrantAndIdentity.RestoreDropId(5); combatProgress.RestorePublishedHitSequence(6);
        localVitalsCheckpoint.InstallCheckpointSnapshot(new PlayerVitals{deaths=1});
        clientRecoveryGate.BindValidatedHandshake(new ClientRecoveryHandshake {
            player=GameManager.Instance.PrimaryPlayer, manager=GameManager.Instance, wire=wireSessionId, run=runId,
            participant=participantId, epoch=sessionEpoch, binding=localOriginBinding, slot=mySlot, floor=myFloor, connection=manualPeer
        });
    }
    static void RequireRecovery(bool valid, string error){ if(!valid) throw new InvalidOperationException(error); }
    bool ClientRecoveryHandshakeCurrent(ClientRecoveryHandshake p) {
        return p!=null && RecoveryIdentityMatches(true,p.slot,p.wire,p.run,p.participant,p.epoch,p.binding)
            && Object.ReferenceEquals(p.manager,GameManager.Instance) && Object.ReferenceEquals(p.player,p.manager.PrimaryPlayer);
    }
    bool ClientRecoveryHandshakeMatches(byte[] packet,PeerHandle source) {
        return source.Equals(manualPeer)&& ClientRecoveryHandshakeCurrent(clientRecoveryHandshake);
    }
    ClientRecoveryCompletion CaptureClientRecoveryCompletion(byte[] packet) {
        var p=clientRecoveryHandshake.player;
        return new ClientRecoveryCompletion {player=p,handshake=clientRecoveryHandshake,health=p.healthHaver,restoredAlive=true,nativeDamage=true};
    }
    void RequireClientRecoveryCompletion(ClientRecoveryCompletion c) {
        RequireRecovery(!c.failed && !c.completed && OwnsClientRecoveryAcknowledgement(c.handshake)
            && c.health.PreventAllDamage==c.nativeDamage,"owner/protection changed");
    }
    object ReadVitalsCoreRecord(byte[] packet,int offset){ return null; }
    void ApplyClientRecoveryCompletion(ClientRecoveryCompletion c,object unused) {
        applied++; protectionSeen=c.player.Locked && c.health.PreventAllDamage; if(nativeFailure)throw new Exception("native");
    }
    void PublishClientRecoveryCompletion(ClientRecoveryCompletion c) {
        RequireClientRecoveryCompletion(c); clientRecoveryGate.ClearRequirement(); RequireRecovery(clientRecoveryGate.TryConsumePublishedHandshake(c.handshake),"publish owner"); c.completed=true;
        clientRecoveryCompletedEpoch=sessionEpoch; clientRecoveryCompletions.Remove(c.player);
    }
    void SetRecoveryError(string error){ errors++; }
    void PersistClientRecovery(){ saved++; }
    void LogBoth(string message){
        if(message.StartsWith("Client recovery acknowledged")) proofLogs++;
        if(message.StartsWith("Client recovery inventory and operation journal restored")) installLogs++;
    }
    // Run the product transaction, publication gates and cleanup; substitute native objects and callbacks.
    class Peer {} class NpcContribution {} class PreparedNpcTradeRestore {} class RecoveryEscrowSnapshot {}
    struct Vector2 {public float x,y;}
    class Mathf {public static int FloorToInt(float x){return (int)x;}}
    class Dungeonator {
        public enum CellType { FLOOR }
        public class DungeonData {
            public CellType type;
            public bool CheckInBoundsAndValid(int x,int y){return false;}
            public DungeonData this[int x,int y]{get{return this;}}
        }
    }
    class PickupObject {}
    class GameObject {
        public bool destroyed;
        public T GetComponent<T>() where T:class {return null;}
    }
    class UnityEngine {public class Object {public static void Destroy(GameObject obj){obj.destroyed=true;}}}
    class PendingDrop {public GameObject root;}
    class PlayerVitals {public int deaths;}
    class WalletApplication {public Guid PendingBaselineId; public int balance;}
    class GunSoul {public uint personalSequence=8;}
    class Shop {public object personal;}
    class RecoveryInventory {public byte flags;}
    class ClientRecoveryJournal {
        public Guid identity, host, damageWire, incomeBranch=Guid.NewGuid();
        public byte slot, damageGeneration=1;
        public uint epoch, hitSequence=55, activeItemUseOrdinal=39, damageSequence=12;
        public float damageApplied=20;
        public int floor, nextDrop=43;
        public Vector2 position; public Shop shop; public RecoveryInventory inventory=new RecoveryInventory(); public object crest;
        public GunSoul gunSoul=new GunSoul(); public uint? gunSoulWorldSequence=30;
        public PlayerVitals vitals=new PlayerVitals{deaths=4};
        public List<int> grants=new List<int>{20}, drops=new List<int>{42};
        public List<int> gunslingTasks=new List<int>{1}, npcWinchesterGames=new List<int>{2};
    }
    const int ClientJournalRestoreCapacity=8;
    Dictionary<PlayerController,ClientJournalRestore> clientJournalRestores=new Dictionary<PlayerController,ClientJournalRestore>();
    readonly ClientJournalRestoreGuardCore clientJournalRestoreGuard=new ClientJournalRestoreGuardCore();
    bool clientJournalRestoreActive {get{return clientJournalRestoreGuard.Active;}}
    bool clientRecoveryInventoryPrepared;
    Stage5912 currencyState { get { return this; } }
    Stage5912 activeEffectsState { get { return this; } }
    /* GATE */
    object clientInventoryPreparation;
    readonly DeferredTeleporterJournalPositionCore deferredTeleporterPosition=new DeferredTeleporterJournalPositionCore();
    readonly IncomeBaselinePersistenceCore incomeBaselinePersistence=new IncomeBaselinePersistenceCore();
    readonly PickupGrantAndIdentityCore pickupGrantAndIdentity=new PickupGrantAndIdentityCore();
    readonly CombatReplicationProgressCore combatProgress=new CombatReplicationProgressCore();
    readonly ActiveUseLedgerCore activeUseLedger=new ActiveUseLedgerCore();
    readonly GunSoulOnlineWorldReceiptCore gunSoulOnlineReceipt=new GunSoulOnlineWorldReceiptCore();
    readonly LocalVitalsCheckpointCore localVitalsCheckpoint=new LocalVitalsCheckpointCore();
    TeleporterPositionTicket pendingTeleporterJournalPosition {get{return deferredTeleporterPosition.Snapshot;}}
    Guid incomeBaselineId {get{return incomeBaselinePersistence.BaselineId;}}
    Guid incomeBranchAuthority {get{return incomeBaselinePersistence.BranchAuthority;}}
    int nextDropId {get{return pickupGrantAndIdentity.NextDropId;}}
    uint nextHitSequence {get{return combatProgress.HitSequence;}}
    byte damageCreditAppliedGeneration {get{return activeUseLedger.DamageCreditAppliedGeneration;}}
    uint damageCreditAppliedSequence {get{return activeUseLedger.DamageCreditAppliedSequence;}}
    float damageCreditAppliedTotal {get{return activeUseLedger.DamageCreditAppliedTotal;}}
    float activeItemDamageCreditAppliedTotal {get{return activeUseLedger.NativeAppliedTotal;}}
    uint gunSoulWorldOnlineStartSequence {get{return (uint)typeof(GunSoulOnlineWorldReceiptCore).GetField(
        "gunSoulWorldOnlineStartSequence",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(gunSoulOnlineReceipt);}}
    Guid host=Guid.NewGuid();
    int npcHostJournalGeneration, npcTradeGeneration, installLogs, nativeInstalls, callbacks;
    uint ordinal, personalSequence;
    WalletApplication wallet=new WalletApplication{balance=7};
    PlayerVitals localVitals {get{return localVitalsCheckpoint.Snapshot;}}
    HashSet<int> completedPickupGrants=new HashSet<int>{10};
    Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
    Action onGunsling, onWinchester;
    Guid ParticipantForSlot(int slot){return host;}
    WalletApplication LocalWallet(){return wallet;}
    bool RecoveryWalletSame(WalletApplication a,WalletApplication b){return a.balance==b.balance;}
    bool RecoveryVitalsSame(PlayerVitals a,PlayerVitals b){return a.deaths==b.deaths;}
    bool RecoveryEscrowSame(PendingDrop d,RecoveryEscrowSnapshot s){return !d.root.destroyed;}
    void InstallRecoveryWallet(WalletApplication a,WalletApplication b){a.balance=b.balance;a.PendingBaselineId=b.PendingBaselineId;}
    ClientJournalRestore CaptureClientJournalRestore(ClientRecoveryJournal j,PlayerController player){
        return new ClientJournalRestore{journal=j,snapshot=j,player=player,wire=wireSessionId,run=runId,participant=participantId,
            binding=localOriginBinding,slot=mySlot,epoch=sessionEpoch,floor=myFloor,wallet=wallet,
            walletBefore=new WalletApplication{balance=wallet.balance},vitalsOwner=localVitals,
            vitalsBefore=new PlayerVitals{deaths=localVitals.deaths},nextDrop=nextDropId,hitSequence=nextHitSequence};
    }
    void PrepareClientJournalCommit(ClientJournalRestore r){
        r.oldGrants.UnionWith(completedPickupGrants); r.vitals=r.snapshot.vitals;
        foreach(var drop in pendingDrops){r.oldDrops.Add(drop.Key,drop.Value);r.drops.Add(drop.Key,drop.Value);r.oldEscrows.Add(drop.Key,new RecoveryEscrowSnapshot());}
        r.walletAfter=new WalletApplication{balance=90,PendingBaselineId=Guid.NewGuid()};
    }
    bool ClientJournalOwnerCurrent(ClientJournalRestore r){return r.player==GameManager.Instance.PrimaryPlayer;}
    bool ClientJournalRestoreIdentified(ClientJournalRestore r){return ClientJournalOwnerCurrent(r)&&
        RecoveryIdentityMatches(true,r.slot,r.wire,r.run,r.participant,r.epoch,r.binding);}
    bool ClientJournalWorldCurrent(ClientJournalRestore r){return myFloor==r.floor;}
    bool ClientJournalPayloadCurrent(ClientJournalRestore r){return true;}
    bool TryRebindClientJournal(ClientRecoveryJournal j){throw new Exception("unexpected rebind");}
    bool ClientJournalRestoreRenewable(ClientJournalRestore r,ClientRecoveryJournal j,PlayerController p){return false;}
    void RenewClientJournalRestore(ClientJournalRestore r,ClientRecoveryJournal j,PlayerController p){throw new Exception();}
    void RequireClientInventoryPreparation(ClientRecoveryJournal j,PlayerController p){throw new Exception();}
    void ApplyRecoveryInventory(PlayerController p,object i,GunSoul g){nativeInstalls++;}
    void RestoreCrestRecovery(object c,PlayerController p){}
    void RestoreNpcShopPersonal(PlayerController p,object o){}
    void StageClientRecoveryDrops(ClientJournalRestore r){
        var root=new GameObject(); r.created.Add(root); r.drops.Add(42,new PendingDrop{root=root});
        r.stagedEscrows.Add(42,new RecoveryEscrowSnapshot());
    }
    void RestoreGunSoulRecoveryAppearance(PlayerController p,GunSoul g){}
    void RestoreNpcShopRecovery(ClientJournalRestore r){}
    static System.Reflection.FieldInfo NpcGiverPicked, NpcGiverRoom;
    static class NpcOxHeldItemRecovery {
        internal static void Restore(PlayerController p, byte flags, List<GameObject> created,
            System.Reflection.FieldInfo picked, System.Reflection.FieldInfo room) {}
    }
    void RestoreNpcJailRecovery(ClientJournalRestore r){} void RestoreNpcOxSources(ClientJournalRestore r){}
    void RestoreGunSoulPersonalSequence(uint n){personalSequence=n;}
    void QueueGunSoulRecoveryWorld(GunSoul g,int f,PlayerController p){}
    void InstallNpcContributionRecords(List<NpcContribution> c){npcHostJournalGeneration++;}
    void InstallLocalNpcTrades(PreparedNpcTradeRestore t){npcTradeGeneration++;}
    void RestoreNpcGunslingTasks(ClientJournalRestore r){callbacks++;if(onGunsling!=null)onGunsling();}
    void RestoreNpcWinchesterGames(ClientJournalRestore r){callbacks++;if(onWinchester!=null)onWinchester();}
    void RestoreActiveItemOrdinal(uint n){ordinal=n;}
    void RetainMountedCrestBindings(PlayerController p){} void CancelNpcShopRecovery(ClientJournalRestore r){}
    void CleanupNpcWinchesterRestore(ClientJournalRestore r){} void CleanupNpcGunslingRestore(ClientJournalRestore r){}
    void JournalCase(int invalidateAt){
        InvalidatePair();
        var player=GameManager.Instance.PrimaryPlayer;
        var oldVitals=localVitals;
        var existing=new PendingDrop{root=new GameObject()}; pendingDrops.Add(3,existing);
        var j=new ClientRecoveryJournal{identity=participantId,host=host,slot=mySlot,epoch=sessionEpoch,floor=myFloor,damageWire=wireSessionId};
        if(invalidateAt==1)onGunsling=delegate{localOriginBinding++;};
        // A grant recorded by the replacement binding is not this attempt's to roll back.
        if(invalidateAt==2)onWinchester=delegate{localOriginBinding++;completedPickupGrants.Add(11);};
        bool failed=false;
        try{RestoreClientJournalTransaction(j);}
        catch(InvalidOperationException ex){if(ex.Message!="Client recovery changed during native restoration.")throw; failed=true;}
        var r=clientJournalRestores[player];
        if(invalidateAt==0){
            RestoreClientJournalTransaction(j);
            Check("journal publishes staged drop, wallet and receipt once",!failed&&r.completed&&!r.failed&&nativeInstalls==1&&
                callbacks==2&&installLogs==1&&pendingDrops[42]==r.drops[42]&&!pendingDrops[42].root.destroyed&&
                wallet.balance==90&&localVitals==j.vitals&&incomeWalletRestored&&incomeBaselineInstalled&&!liveCoinsInstalled&&
                incomeBaselineId==wallet.PendingBaselineId&&incomeBranchAuthority==j.incomeBranch&&
                nextDropId==j.nextDrop&&nextHitSequence==j.hitSequence&&
                completedPickupGrants.SetEquals(j.grants)&&ordinal==39&&personalSequence==8&&gunSoulWorldOnlineStartSequence==30&&
                damageCreditAppliedSequence==12&&pendingTeleporterJournalPosition!=null&&pendingTeleporterJournalPosition.Matches(r));
            return;
        }
        bool refused=false;
        try{RestoreClientJournalTransaction(j);}catch(InvalidOperationException ex){refused=ex.Message=="This native recovery attempt cannot be replayed.";}
        int[] expectedGrants=invalidateAt==1?new int[]{10}:new int[]{10,11};
        Check((invalidateAt==1?"Gunsling":"Winchester")+" binding drift destroys only staged escrow; no pendingDrops or global leak",
            failed&&refused&&r.failed&&!r.completed&&!clientJournalRestoreActive&&callbacks==invalidateAt&&nativeInstalls==1&&
            r.drops[42].root.destroyed&&pendingDrops.Count==1&&pendingDrops[3]==existing&&!existing.root.destroyed&&
            completedPickupGrants.SetEquals(expectedGrants)&&wallet.balance==7&&wallet.PendingBaselineId==Guid.Empty&&
            !incomeWalletRestored&&!incomeBaselineInstalled&&!liveCoinsInstalled&&incomeBaselineId==Guid.Empty&&incomeBranchAuthority==Guid.Empty&&
            nextDropId==5&&nextHitSequence==6&&localVitals==oldVitals&&player.DeathsThisRun==1&&
            npcHostJournalGeneration==0&&npcTradeGeneration==0&&ordinal==0&&personalSequence==0&&gunSoulWorldOnlineStartSequence==0&&
            damageCreditAppliedGeneration==0&&damageCreditAppliedSequence==0&&damageCreditAppliedTotal==0&&
            activeItemDamageCreditAppliedTotal==0&&pendingTeleporterJournalPosition==null&&installLogs==0);
    }
    void RebaseNpcCheckpoint(HostCheckpoint c,uint epoch){}
    string HostCheckpointSlotPath(int slot,bool legacy){ return "fixture"; }
    byte[] EncodeHostCheckpoint(HostCheckpoint c){ return new byte[] {(byte)c.epoch,(byte)c.floor.epoch}; }
    void WriteRecoveryFile(string path,int kind,byte[] bytes){
        writes++; if(diskFailure) throw new Exception("disk");
        if(bytes[0]!=bytes[1] || bytes[0]==0) throw new Exception("wrong disk epoch");
    }
    class Domain : IRecoveryDomainProvider {
        public string Domain { get { return name; } }
        public string name;
        public bool Ready;
        public int Cancelled;
        public Action Probe;
        public bool IsReady(RecoveryBaseline b) { if(Probe!=null)Probe(); return Ready; }
        public void OnRecoveryCancelled(string reason){Cancelled++;}
    }
    static int checks;
    static void Check(string name,bool ok){if(!ok)throw new Exception("FAIL "+name);checks++;Console.WriteLine("PASS "+name);}
    static RecoveryBaseline CatchUp(RecoveryReadiness r,WireSessionKey key,Guid run,Guid branch) {
        r.Bind(key,run,branch,3,6); var b=r.Current; r.BeginStaging(b);
        RequireRecovery(r.BeginInstalling() && r.TryPublish(b),"cannot start fixture"); return b;
    }
    public static void Run() {
        new Stage5912().JournalCase(1);
        new Stage5912().JournalCase(2);
        new Stage5912().JournalCase(0);
        var p=new Stage5912(); var player=GameManager.Instance.PrimaryPlayer; p.nativeFailure=true;
        p.CompleteClientRecoveryHandshake(new byte[1],p.manualPeer);
        p.CompleteClientRecoveryHandshake(new byte[1],p.manualPeer);
        Check("native failure preserves lock, publishes no proof and is not replayed",p.protectionSeen&&p.applied==1&&player.Locked&&
            player.healthHaver.PreventAllDamage&&p.clientRecoveryCompletedEpoch==0&&p.proofLogs==0&&p.saved==0&&p.errors>0);
        p=new Stage5912(); player=GameManager.Instance.PrimaryPlayer;
        player.OnClear=delegate { throw new Exception("unlock failed"); };
        p.CompleteClientRecoveryHandshake(new byte[1],p.manualPeer);
        Check("unlock callback failure reapplies only current protection",player.Locked&&player.healthHaver.PreventAllDamage&&p.proofLogs==0&&p.errors==1);
        p=new Stage5912(); player=GameManager.Instance.PrimaryPlayer; var replacement=new PlayerController {Locked=false};
        player.OnClear=delegate {GameManager.Instance.PrimaryPlayer=replacement;};
        p.CompleteClientRecoveryHandshake(new byte[1],p.manualPeer);
        Check("callback replacement gets neither old protection nor stale proof",!replacement.Locked&&p.proofLogs==0&&p.errors==0&&p.saved==0);
        p=new Stage5912(); player=GameManager.Instance.PrimaryPlayer;
        p.CompleteClientRecoveryHandshake(new byte[1],p.manualPeer); p.CompleteClientRecoveryHandshake(new byte[1],p.manualPeer);
        Check("valid ACK releases after native install and publishes once",p.protectionSeen&&!player.Locked&&p.applied==1&&p.proofLogs==1&&p.saved==1&&p.steamLobby.installs==1);
        var id=Guid.NewGuid(); var run=Guid.NewGuid(); var branch=Guid.NewGuid(); var r=new RecoveryReadiness();
        var b=CatchUp(r,new WireSessionKey(id,10),run,branch);
        Check("unregistered and missing domains block gameplay",!r.Evaluate()&&r.MissingDomains().Contains("unregistered")&&!r.AllowGameplayRequest());
        var m=new Domain {name="inventory"}; r.Register(m); b=CatchUp(r,new WireSessionKey(id,10),run,branch);
        Check("missing provider name and cancellation invalidate old proof",!r.Evaluate()&&r.MissingDomains().Contains("inventory")&&
            !r.AllowGameplayRequest()&&Cancel(r)&&r.MissingDomains().Count==0&&!r.TryPublish(b));
        b=CatchUp(r,new WireSessionKey(id,11),run,branch); m.Ready=true;
        m.Probe=delegate {r.Bind(new WireSessionKey(id,12),run,branch,3,6);};
        Check("cross-epoch callback cannot publish its original baseline",!r.Evaluate()&&!r.TryPublish(b)&&!r.AllowGameplayRequest()&&r.Current.SessionEpoch==12);
        m.Probe=null; CatchUp(r,new WireSessionKey(id,12),run,branch);
        Check("same-baseline domain readiness opens gameplay",r.Evaluate()&&r.AllowGameplayRequest()&&r.Installed.SessionEpoch==12);
        Check("continuation epoch advances and skips zero",NextHostContinuationEpoch(100,99)==101&&NextHostContinuationEpoch(100,120)==120&&
            NextHostContinuationEpoch(uint.MaxValue,uint.MaxValue)==1&&NextHostContinuationEpoch(uint.MaxValue,0)==1);
        var ck=new HostCheckpoint();p.diskFailure=true;bool diskFailed=false;
        try { p.PersistHostContinuationEpoch(ck,11); } catch(Exception e) { diskFailed=e.Message=="disk"; }
        Check("disk failure only changes private candidate, not active epoch",diskFailed&&p.writes==1&&ck.epoch==11&&ck.floor.epoch==11&&p.sessionEpoch==10);
        p.diskFailure=false;
        Check("successful write persists rebased floor and session epoch together",p.PersistHostContinuationEpoch(ck,12)=="fixture"&&p.writes==2&&ck.epoch==12&&ck.floor.epoch==12);
        Check("identity scope rejects role, seat, wire, run, participant, epoch and binding drift",
            p.RecoveryIdentityMatches(true,1,p.wireSessionId,p.runId,p.participantId,10,9)&&
            !p.RecoveryIdentityMatches(false,0,p.wireSessionId,p.runId,p.participantId,10,9)&&
            !p.RecoveryIdentityMatches(true,2,p.wireSessionId,p.runId,p.participantId,10,9)&&
            !p.RecoveryIdentityMatches(true,1,id,p.runId,p.participantId,10,9)&&
            !p.RecoveryIdentityMatches(true,1,p.wireSessionId,run,p.participantId,10,9)&&
            !p.RecoveryIdentityMatches(true,1,p.wireSessionId,p.runId,id,10,9)&&
            !p.RecoveryIdentityMatches(true,1,p.wireSessionId,p.runId,p.participantId,11,9)&&
            !p.RecoveryIdentityMatches(true,1,p.wireSessionId,p.runId,p.participantId,10,8));
        Console.WriteLine("STAGE5_9_12 checks="+checks+" failures=0; C#5; native=false disk=in-memory");
    }
    static bool Cancel(RecoveryReadiness r){r.CancelInstall("test");return !r.HasInstalledBaseline;}
}
'@
$fixture = $fixture.Replace('class Domain :','class FixtureDomain :').Replace('new Domain {','new FixtureDomain {')
$fixture = $fixture.Replace('/* GATE */', (& (Join-Path $PSScriptRoot '../Gameplay/test_v8_r2_income_baseline_gate.ps1') -ProjectionOnly))
$gate = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerClientRecoveryGateCore.cs'))
Add-Type -TypeDefinition ($fixture.Replace('/* RECOVERY GATE */',$gate).Replace('/* PRODUCT */',($coreSlices + [Environment]::NewLine + $slice.Code)).Replace('/* READINESS */',$readiness)) -CompilerOptions '/langversion:5','/nowarn:0649'
[Stage5912]::Run()
