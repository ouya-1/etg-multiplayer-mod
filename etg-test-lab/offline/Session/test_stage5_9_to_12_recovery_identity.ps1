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
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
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
    CoreSlice Income WalletApplication
    CoreSlice Income PersistState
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
    foreach ($part in 'RecoveryCompletion','ModSessionFloorBridge','SessionAuthorityAccess','HostContinuation') {
        $path = Resolve-EtgmSrc "EtgMultiplayer$part.cs"
        @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
    }
)
function Product($name) { Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name }
$names = 'RecoveryIdentityMatches NextHostContinuationEpoch PersistHostContinuationEpoch OwnsClientRecoveryAcknowledgement ClientRecoveryPublicationCurrent ReleaseCompletedClientRecoveryProtection CompleteClientRecoveryHandshake' -split ' '
$names += 'RestoreClientJournalTransaction' -split ' '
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
$commitUnit = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerRecoveryCommit.cs'))).GetRoot()
$commit = ($commitUnit.Members[0].Members.ToFullString() -join [Environment]::NewLine).Replace('internal abstract class RecoveryCommitReceipt','private abstract class RecoveryCommitReceipt').Replace('internal interface IRecoveryCommitHost','private interface IRecoveryCommitHost').Replace('internal sealed class RecoveryCommitCoordinator','private sealed class RecoveryCommitCoordinator')
$identityBody = CoreSlice Identity ParticipantIdentityFlow 'RecoveryIdentityMatches'
$wireView = CoreSlice RecoveryJournal IWire
$identityPort = (CoreSlice SessionAuthorityAccess ParticipantIdentityPort 'owner ParticipantIdentityPort sessionStarted hosting IsClient mySlot wireSessionId runId participantId sessionEpoch localOriginBinding').Replace('sealed class ParticipantIdentityPort','struct ParticipantIdentityPort')
$port = CoreSlice ModSessionFloorBridge RecoveryCommitPort 'CaptureOwner CaptureEscrows OwnerCurrent Identified InstallCurrent CheckManagedInputs CheckInventoryPreparation InventoryPrepared RestoreGunslingIfPresent RestoreWinchesterIfPresent RestoreGunSoul InstallRecords InstallProgress RestoreCredit NotifyInstalled'
$portBody = $port.Substring($port.IndexOf('{') + 1)
$portBody = $portBody.Substring(0,$portBody.LastIndexOf('}'))
InOrder (Product 'BeginHostContinuation').Source @('ValidateHostCheckpointAssets(checkpoint)','checkpoint.DifficultyRules.Equals','PersistHostContinuationEpoch(checkpoint, epoch)','ClearPeerState()','ApplyContinuationRunDifficulty(')
$apply = (Product 'ApplyClientRecoveryCompletion').Source
if ($apply -match 'ClearInputOverride|CurrentInputState\s*=|PreventAllDamage\s*=') { throw 'Staged recovery released native protection early.' }
Write-Host 'PASS recovery protection and continuation validation/persistence/apply ordering'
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
/* COMMIT */
/* IDENTITY */
    static class ClientJournalCodecPolicy { /* WIRE */ }
    enum PlayerInputState { AllInput }
    class Health { public bool PreventAllDamage=true; }
    class PlayerController {
        public int DeathsThisRun=1;
        public object inventory=new object(), carriedConsumables=new object();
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
        public bool IsFoyer, IsLoadingLevel;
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
    class Peer { public PeerHandle handle; public byte assignedSlot; public uint originBinding, connectionGeneration; public Guid participantId; }
    class NpcContribution {} class PreparedNpcTradeRestore {} class RecoveryEscrowSnapshot {}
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
        public PickupObject pickup = new PickupObject();
        public T GetComponent<T>() where T:class {return pickup as T;}
    }
    class UnityEngine {public class Object {public static void Destroy(GameObject obj){obj.destroyed=true;}}}
    class PendingDrop {public GameObject root;}
    class PlayerVitals {public int deaths;}
    class SaveManager {public enum SaveSlot { One }}
    class GunSoul {public uint personalSequence=8;}
    class Shop {public object personal;}
    class RecoveryInventory {public byte flags;}
    class ClientRecoveryJournal : ClientJournalCodecPolicy.IWire {
        public Guid identity {get;set;} public Guid host {get;set;} public Guid damageWire {get;set;}
        public Guid incomeBranch {get;set;} public byte slot {get;set;} public byte damageGeneration {get;set;}
        public SaveManager.SaveSlot nativeSaveSlot {get;set;} public bool ended {get;set;} public string address {get;set;}
        public uint epoch {get;set;} public uint hitSequence {get;set;} public uint activeItemUseOrdinal {get;set;} public uint damageSequence {get;set;}
        public float damageApplied {get;set;} public int floor {get;set;} public int nextDrop {get;set;}
        public ulong incomeCommit {get;set;} public long incomeCumulative {get;set;} public Vector2 position {get;set;}
        public Shop shop; public RecoveryInventory inventory=new RecoveryInventory(); public object crest;
        public GunSoul gunSoul=new GunSoul(); public uint? gunSoulWorldSequence=30;
        public PlayerVitals vitals=new PlayerVitals{deaths=4};
        public List<int> grants=new List<int>{20}, drops=new List<int>{42};
        public List<int> gunslingTasks=new List<int>{1}, npcWinchesterGames=new List<int>{2};
        public ClientRecoveryJournal() { incomeBranch=Guid.NewGuid(); incomeCommit=4; incomeCumulative=90; damageGeneration=1;
            hitSequence=55; activeItemUseOrdinal=39; damageSequence=12; damageApplied=20; nextDrop=43; }
        public ClientRecoveryJournal Freeze() { return (ClientRecoveryJournal)MemberwiseClone(); }
    }
    readonly RecoveryCommitCoordinator<ClientRecoveryJournal,ClientJournalRestore,RecoveryCommitPort> clientJournalRestores
        = new RecoveryCommitCoordinator<ClientRecoveryJournal,ClientJournalRestore,RecoveryCommitPort>();
    bool clientJournalRestoreActive {get{return clientJournalRestores.Guard.Active;}}
    class FloorDescriptor {public int generation=8; public uint epoch=10;}
    readonly FloorDescriptor currentFloorDescriptor=new FloorDescriptor();
    object clientLoadingFloor;
    int lastFollowedFloor=8;
    bool clientHostResumeRequired;
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    bool RemoteIdentityAdmitted(int slot,uint binding,Peer p){return slot==0 && binding==p.originBinding && p.participantId==host;}
    void WaitForIncomeRecoveryWrite(){}
    // In-memory codec seam; the real coordinator checks the returned bytes.
    ClientRecoveryJournal frozenJournal;
    static byte[] EncodeClientJournal(ClientRecoveryJournal j) {
        Instance.frozenJournal=j.Freeze();
        return BitConverter.GetBytes(j.hitSequence);
    }
    static ClientRecoveryJournal DecodeClientJournal(byte[] encoded){return Instance.frozenJournal;}
    static RecoveryEscrowSnapshot CaptureRecoveryEscrow(PendingDrop drop){return new RecoveryEscrowSnapshot();}
    struct RecoveryCommitPort : IRecoveryCommitHost<ClientRecoveryJournal,ClientJournalRestore> {
        readonly Stage5912 plugin;
        public RecoveryCommitPort(Stage5912 plugin){this.plugin=plugin;}
        public int Floor {get{return plugin.myFloor;}}
        public int FollowedFloor {get{return plugin.lastFollowedFloor;}}
        public uint Epoch {get{return plugin.sessionEpoch;}}
        public uint Binding {get{return plugin.localOriginBinding;}}
        public PeerHandle Connection {get{return plugin.manualPeer;}}
        public ClientRecoveryJournal Pending {get{return plugin.pendingClientJournal;}}
        public object Loading {get{return plugin.clientLoadingFloor;}}
        public FloorDescriptor Descriptor {get{return plugin.currentFloorDescriptor;}}
        public bool FloorReady(){return true;}
        public bool MatchesSession(ClientRecoveryJournal j){return j.identity==plugin.participantId &&
            j.host==plugin.host && j.slot==plugin.mySlot && j.epoch==plugin.sessionEpoch;}
        public bool CanRebind(PlayerController player){return false;}
        public bool ReplacementPeers(ClientJournalRestore r,out Peer transport,out Peer identity){throw new Exception("unexpected rebind");}
        public void RestartHandshake(){throw new Exception("unexpected restart");}
        public bool IncomeInstalled {get{return plugin.incomeBaselineInstalled;}}
        public byte[] Encode(ClientRecoveryJournal journal){return EncodeClientJournal(journal);}
        static PlayerVitals CopyVitals(PlayerVitals v){return new PlayerVitals{deaths=v.deaths};}
        static bool VitalsSame(PlayerVitals a,PlayerVitals b){return a.deaths==b.deaths;}
        static bool RecoveryEscrowSame(PendingDrop d,RecoveryEscrowSnapshot s){return !d.root.destroyed;}
        /* PORT */
        public void PrepareNpcRecords(ClientJournalRestore r,ClientRecoveryJournal j){}
        public void ReconcileWallet(WalletApplication wallet){}
        public void PrepareEscrows(ClientJournalRestore r,ClientRecoveryJournal j){
            r.vitals=j.vitals; foreach(var pair in r.oldDrops) r.drops.Add(pair.Key,pair.Value);
        }
        public void CancelPosition(){plugin.deferredTeleporterPosition.Cancel();}
        public void ApplyInventory(PlayerController p,ClientJournalRestore r){plugin.nativeInstalls++;}
        public void RestoreCrest(PlayerController p,ClientJournalRestore r){}
        public void RestoreShopPersonal(PlayerController p,ClientJournalRestore r){}
        public void StageDrops(ClientJournalRestore r){
            var root=new GameObject(); r.player.additionalItems.Add(root.pickup); r.created.Add(root); r.drops.Add(42,new PendingDrop{root=root});
            r.stagedEscrows.Add(42,new RecoveryEscrowSnapshot());
        }
        public void RestoreAppearance(PlayerController p,ClientJournalRestore r){}
        public void RestoreShop(ClientJournalRestore r){}
        public void RestoreFloorNpcs(ClientJournalRestore r){}
        public void RetainCrest(PlayerController p){}
        public void CleanupWinchester(ClientJournalRestore r){}
        public void CleanupGunsling(ClientJournalRestore r){}
        public void CancelShop(ClientJournalRestore r){}
        public void Log(string message){plugin.LogBoth(message);}
    }
    bool clientRecoveryInventoryPrepared;
    Stage5912 currencyState { get { return this; } }
    Stage5912 activeEffectsState { get { return this; } }
    /* GATE */
    object clientInventoryPreparation;
    void RequireClientInventoryPreparation(ClientRecoveryJournal j,PlayerController p){throw new Exception("unexpected prepared inventory");}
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
    WalletApplication wallet=new WalletApplication{InMemoryAppliedEarned=7};
    PlayerVitals localVitals {get{return localVitalsCheckpoint.Snapshot;}}
    HashSet<int> completedPickupGrants=new HashSet<int>{10};
    Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
    Action onGunsling, onWinchester;
    Guid ParticipantForSlot(int slot){return host;}
    WalletApplication LocalWallet(){return wallet;}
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
        player.additionalItems.Add(existing.root.pickup);
        var j=new ClientRecoveryJournal{identity=participantId,host=host,slot=mySlot,epoch=sessionEpoch,floor=myFloor,damageWire=wireSessionId};
        clientRecoveryGate.StageJournal(j);
        peers[manualPeer]=remotePlayers[0]=new Peer {handle=manualPeer, participantId=host, originBinding=20, connectionGeneration=2};
        if(invalidateAt==1)onGunsling=delegate{localOriginBinding++;};
        // A grant recorded by the replacement binding is not this attempt's to roll back.
        if(invalidateAt==2)onWinchester=delegate{localOriginBinding++;completedPickupGrants.Add(11);};
        bool failed=false;
        try{RestoreClientJournalTransaction(j);}
        catch(System.IO.InvalidDataException ex){if(ex.Message!="Client recovery changed during native restoration.")throw; failed=true;}
        ClientJournalRestore r;
        RequireRecovery(clientJournalRestores.TryGetValue(player,out r),"actual coordinator did not register the receipt");
        if(invalidateAt==0){
            RestoreClientJournalTransaction(j);
            Check("journal publishes staged drop, wallet and receipt once",!failed&&r.completed&&!r.failed&&nativeInstalls==1&&
                callbacks==2&&installLogs==1&&pendingDrops[42]==r.drops[42]&&!pendingDrops[42].root.destroyed&&
                player.additionalItems.Contains(existing.root.pickup)&&player.additionalItems.Contains(r.drops[42].root.pickup)&&
                wallet.InMemoryAppliedEarned==90&&wallet.DurableAppliedEarned==90&&localVitals==j.vitals&&incomeWalletRestored&&incomeBaselineInstalled&&!liveCoinsInstalled&&
                incomeBaselineId==wallet.PendingBaselineId&&incomeBranchAuthority==j.incomeBranch&&
                nextDropId==j.nextDrop&&nextHitSequence==j.hitSequence&&
                completedPickupGrants.SetEquals(j.grants)&&ordinal==39&&personalSequence==8&&gunSoulWorldOnlineStartSequence==30&&
                damageCreditAppliedSequence==12&&pendingTeleporterJournalPosition!=null&&pendingTeleporterJournalPosition.Matches(r));
            return;
        }
        bool refused=false;
        try{RestoreClientJournalTransaction(j);}catch(System.IO.InvalidDataException ex){refused=ex.Message=="This native recovery attempt cannot be replayed.";}
        int[] expectedGrants=invalidateAt==1?new int[]{10}:new int[]{10,11};
        Check((invalidateAt==1?"Gunsling":"Winchester")+" binding drift destroys only staged escrow; no pendingDrops or global leak",
            failed&&refused&&r.failed&&!r.completed&&!clientJournalRestoreActive&&callbacks==invalidateAt&&nativeInstalls==1&&
            r.drops[42].root.destroyed&&pendingDrops.Count==1&&pendingDrops[3]==existing&&!existing.root.destroyed&&
            player.additionalItems.Contains(existing.root.pickup)&&!player.additionalItems.Contains(r.drops[42].root.pickup)&&
            completedPickupGrants.SetEquals(expectedGrants)&&wallet.InMemoryAppliedEarned==7&&wallet.PendingBaselineId==Guid.Empty&&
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
$product = ($coreSlices + [Environment]::NewLine + $slice.Code).Replace('EtgMultiplayer.RecoveryCommit','RecoveryCommit').Replace('EtgMultiplayer.ParticipantIdentityFlow','ParticipantIdentityFlow')
$fixture = $fixture.Replace('/* RECOVERY GATE */',$gate).Replace('/* PRODUCT */',$product).Replace('/* READINESS */',$readiness)
$fixture = $fixture.Replace('/* COMMIT */',$commit).Replace('/* IDENTITY */',($identityBody+[Environment]::NewLine+$identityPort))
$fixture = $fixture.Replace('/* WIRE */',$wireView).Replace('/* PORT */',$portBody.Replace('EtgMultiplayer.RecoveryCommit','RecoveryCommit'))
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
[Stage5912]::Run()
