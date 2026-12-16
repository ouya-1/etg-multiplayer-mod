#requires -Version 7
# C#5 product slices with in-memory native/disk seams. No game, sockets or file writes.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$index = New-TestInputIndex -VirtualSource @(
    @{ Path = 'Signatures.cs'; Text = 'namespace EtgMultiplayer { public struct PeerHandle {} public partial class EtgMultiplayerPlugin { private class HostCheckpoint {} private class ClientRecoveryHandshake {} private class ClientRecoveryJournal {} private class PlayerVitals {} } }' }
    foreach ($part in 'Identity','RecoveryCompletion','RecoveryCommit','HostContinuation') {
        $path = Join-Path $root "src/EtgMultiplayer$part.cs"
        @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
    }
)
function Product($name) { Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $name }
$names = 'RecoveryIdentityMatches NextHostContinuationEpoch PersistHostContinuationEpoch OwnsClientRecoveryAcknowledgement ClientRecoveryPublicationCurrent ReleaseCompletedClientRecoveryProtection CompleteClientRecoveryHandshake' -split ' '
$slice = New-TestProjection -Index $index -MemberIds @(foreach ($name in $names) { (Product $name).Id })
function InOrder([string]$text,[string[]]$phrases) {
    $at = -1
    foreach ($phrase in $phrases) {
        $at = $text.IndexOf($phrase,$at+1,[StringComparison]::Ordinal)
        if ($at -lt 0) { throw "Missing/out-of-order product handoff: $phrase" }
    }
}
InOrder (Product 'RestoreClientJournalTransaction').Source @('clientJournalRestores.Add(player, restore)','InstallClientJournalNative(restore, appliedInventory)','PublishClientJournalInstallation(restore)')
InOrder (Product 'PublishClientJournalInstallation').Source @('RequireRecoveryManagedInputs(restore)','RestoreNpcGunslingTasks(restore)','RestoreNpcWinchesterGames(restore)','RequireClientJournalRestore(restore)','restore.completed = true','LogBoth(')
InOrder (Product 'BeginHostContinuation').Source @('ValidateHostCheckpointAssets(checkpoint)','checkpoint.DifficultyRules.Equals','PersistHostContinuationEpoch(checkpoint, epoch)','ClearPeerState()','ApplyContinuationRunDifficulty(')
$apply = (Product 'ApplyClientRecoveryCompletion').Source
if ($apply -match 'ClearInputOverride|CurrentInputState\s*=|PreventAllDamage\s*=') { throw 'Staged recovery released native protection early.' }
Write-Host 'PASS journal install/proof and continuation validation/persistence/apply ordering'
$readiness = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerRecoveryReadiness.cs'))
$readiness = $readiness.Substring($readiness.IndexOf('namespace EtgMultiplayer',[StringComparison]::Ordinal))
$fixture = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;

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
    bool sessionStarted=true, IsClient=true, hosting, clientRecoveryCompletionActive;
    uint sessionEpoch=10, localOriginBinding=9, clientRecoveryCompletedEpoch;
    Guid wireSessionId=Guid.NewGuid(), runId=Guid.NewGuid(), participantId=Guid.NewGuid();
    byte mySlot=1;
    int myFloor=8, applied, saved, errors, proofLogs, writes;
    const string RecoveryInput="etgm-recovery";
    const int ClientRecoveryCompletionCapacity=8, RecoveryHandshakeVitalsOffset=0;
    PeerHandle manualPeer=new PeerHandle {id=1};
    ClientRecoveryHandshake clientRecoveryHandshake;
    Dictionary<PlayerController,ClientRecoveryCompletion> clientRecoveryCompletions =
        new Dictionary<PlayerController,ClientRecoveryCompletion>();
    Lobby steamLobby=new Lobby();
    bool diskFailure, nativeFailure, protectionSeen;
    Stage5912(){
        Instance=this; GameManager.Instance=new GameManager();
        clientRecoveryHandshake=new ClientRecoveryHandshake {
            player=GameManager.Instance.PrimaryPlayer, manager=GameManager.Instance, wire=wireSessionId, run=runId,
            participant=participantId, epoch=sessionEpoch, binding=localOriginBinding, slot=mySlot, floor=myFloor, connection=manualPeer
        };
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
        RequireClientRecoveryCompletion(c); c.completed=true; clientRecoveryHandshake=null;
        clientRecoveryCompletedEpoch=sessionEpoch; clientRecoveryCompletions.Remove(c.player);
    }
    void SetRecoveryError(string error){ errors++; }
    void PersistClientRecovery(){ saved++; }
    void LogBoth(string message){ if(message.StartsWith("Client recovery acknowledged")) proofLogs++; }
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
Add-Type -TypeDefinition ($fixture.Replace('/* PRODUCT */',$slice.Code).Replace('/* READINESS */',$readiness)) -CompilerOptions '/langversion:5','/nowarn:0649'
[Stage5912]::Run()
