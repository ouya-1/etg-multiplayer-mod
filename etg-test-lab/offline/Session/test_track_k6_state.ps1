#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $repo 'src')
. (Join-Path $PSScriptRoot '../../support/t3/Session/RecoveryHandshake.ps1')
$heartbeat = Get-T3Member ModNetworkHeartbeat TickSend
$port = Get-T3Member SessionAuthorityAccess ParticipantIdentityPort
$probe = @(
    'using System.Collections.Generic; using System.Globalization; using System.Reflection; using PeerHandle = System.Int32;'
    'using Steamworks = EtgMultiplayer.EtgMultiplayerPlugin; using K6Probe = EtgMultiplayer.EtgMultiplayerPlugin;'
    Source PlayerPoseBatchWire
    Source LocalPoseRefsCore
    Source SteamRoomDirectoryVisibilityCore
    'namespace EtgMultiplayer {'
    Get-T3Members SteamDirectory 'SteamRoomVisibility' ''
    'class tk2dBaseSprite { public T GetComponent<T>() { return default(T); } }'
    'class tk2dSpriteAnimator {}'
    'class tk2dSpriteAnimationClip { public string name; }'
    'static class WireProtocol {'
    Get-T3Members Protocol 'Revision BasePacketSize MaxPeers MsgPlayerPoseBatch ScopeFloor Magic CompatibilityRevision
        DatagramBudget EnvelopeSize MaxInnerPayload OriginKey' WireProtocol
    '} static class RoomFootprintWire {'
    Get-T3Members RoomFootprintWire Size RoomFootprintWire
    '} static class PlayerPresentationRuntime {'
    Get-T3Members PlayerPresentation DeathPresentationSize PlayerPresentationRuntime
    '} static class ParticipantIdentityFlow {'
    Get-T3Members Identity 'IdentityTailState NoteContentDeferral TickContentPrewarm ContentPrewarmRetrySeconds ProtocolRevision ReadParticipantId' ParticipantIdentityFlow
    'internal static int prewarms; static uint LocalContentFingerprint(EtgMultiplayerPlugin.ParticipantIdentityPort port) { prewarms++; return port.contentFingerprint; }'
    '} static class EnvelopeCodec {'
    Get-T3Members Protocol ReadGuid EnvelopeCodec
    '}'
@'
    static class Time { public static float unscaledTime, realtimeSinceStartup; }
    class PlayerController {
        public bool IsGhost;
        public object inventory = new object(), carriedConsumables = new object(), healthHaver = new object();
    }
    class DungeonData { public List<int> rooms = new List<int> { 1 }; }
    class Dungeonator {
        public class RoomHandler {}
        public class Dungeon {
            public DungeonData data = new DungeonData();
            public int id = 7;
            public int GetInstanceID() { return id; }
        }
    }
    class GameManager {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance = true, IsBossIntro;
        public PlayerController PrimaryPlayer = new PlayerController();
        public bool IsPaused, IsLoadingLevel, IsFoyer;
        public Dungeonator.Dungeon Dungeon = new Dungeonator.Dungeon();
    }
    class GameUIRoot {
        public static bool HasInstance = true;
        public static GameUIRoot Instance = new GameUIRoot();
        public int shows;
        public bool IsCoreUIVisible() { return true; }
        public void ShowCoreUI(string id) { shows++; }
    }
'@
    'public class EtgMultiplayerPlugin {'
    Get-T3Members Mod 'MaxPeers Magic PacketSize PlayerStatePacketSize'
    Get-T3Members Weapons 'WeaponFooterSize WeaponSecondaryBlockSize'
    Get-T3Members World WorldEnvelopeSize
    Get-T3Members GhostExploration DeathPresentationSize
    Get-T3Members Lifecycle 'LifecycleTailState lifecycleTailState coopWipeVerdictSnapshot TickCoopUiRestore'
    Get-T3Members SessionAuthorityAccess 'identityTailState contentFingerprint NoteContentDeferral TickContentPrewarm
        ContentPrewarmRetrySeconds ProtocolRevision ReadParticipantId'
    'internal struct ParticipantIdentityPort {'
    foreach ($slot in 'owner','ParticipantIdentityPort','identityTailState','contentFingerprint','LogBoth') {
        (Get-T3Node $port $slot).ToString()
    }
    '}'
    'private sealed class ModSessionFloorBridgeTailState {'
    $floor = Get-T3Member ModSessionFloorBridge ModSessionFloorBridgeTailState
    foreach ($slot in 'floorFingerprintLogged','floorFingerprintLastHash','floorFingerprintLines','floorFingerprintRoomCount',
        'floorFingerprintDungeonId','nextFloorFingerprintCheck') { (Get-T3Node $floor $slot).ToString() }
    '}'
    Get-T3Members ModSessionFloorBridge 'modSessionFloorBridgeTailState LogFloorFingerprint'
    Get-T3Members ModNetworkHeartbeat 'ModNetworkHeartbeatTailState modNetworkHeartbeatTailState localPoseRefs'
    'int ClipIndex(tk2dSpriteAnimationClip[] clips, tk2dSpriteAnimationClip current, bool pilotPose) {'
    Get-T3Statements $heartbeat 'if:localPoseRefs.ClipChanged(current, clips) || modNetworkHeartbeatTailState.localPosePilot != pilotPose' 'var:idx'
    'return idx; }'
    Get-T3Members Session 'PeerTimeout ResetRemotePoseState poseBatchScratch ValidatePlayerPoseBatchPacket HandlePlayerPoseBatch PendingRelayPose SessionTailState sessionTailState
        relayPending RelayRemotePose ClearRelayPoses FlushRelayedPlayerPoseBatches'
    Get-T3Members PlayerItemPoof 'PlayerItemPoofDisconnectedCountCore playerItemPoofDisconnects DiscardDisconnectedPlayerItemPoofs'
    $recoveryGate
    'private sealed class ClientRecoveryProgressCore {'
    $progress = Get-T3Member ClientRecoveryProgressCore ClientRecoveryProgressCore
    foreach ($slot in 'clientRecoveryApplied','Applied','AcceptJournalRestore') { (Get-T3Node $progress $slot).ToString() }
    '}'
    Get-T3Members ClientRecoveryProgressCore 'clientRecoveryProgress clientRecoveryApplied'
    Get-T3Members Reconnect 'ReconnectBits MsgRecoveryHandshake RecoveryHandshakeNonceOffset RecoveryHandshakeSize
        ClientRecoveryHandshake RecoveryHandshakeOwnerReady ClientRecoveryHandshakeCurrent SendClientRecoveryHandshake ClientRecoveryHandshakeMatches'
    foreach ($member in (Get-T3Owner Reconnect EtgMultiplayerPlugin).Members) {
        if ($member.Identifier.ValueText -ceq 'ReconnectWrite') { $member.ToString() }
    }
    Get-T3Members Reconnect 'ReconnectTailState reconnectTailState connectionProcessId recoveryRuntimeEnabled recoveryDirectory
        availableClientJournal lastClientJournalBytes clientRecoveryDirty clientRecoveryReloadRequired failedClientRecoveryWrites
        clientRecoveryWrites BuildRecoveryHandshake ReportClientSaveFailure CompleteClientRecoveryWrite RetryFailedClientRecoveryWrite'
    Get-T3Members DemonWallDeathTransport 'DemonWallDeathStream demonWallDeathStreams DemonWallDeathTransportTailState
        demonWallDeathTransportTailState demonWallDeathErrors EnsureDemonWallDeathScope AdvanceDemonWallDeathClock
        DisposeDemonWallDeathView CloseDemonWallDeathStream ClearDemonWallDeathStreams' DemonWallDeathTransport
    'static class MineFlayerTrailTransport {'
    Get-T3Members MineFlayerTrailTransport 'Stream State DisposeStream Hide Retire Clear' MineFlayerTrailTransport
    '} private sealed class EnemyVisualsState {'
    (Get-T3Node (Get-T3Member WeaponNativeVfx EnemyVisualsState) mineFlayerTrails).ToString()
    '}'
    Get-T3Members WeaponNativeVfx visualState
    Get-T3Members FoyerBossRush SteamDirectoryTailState
    Get-T3Members SteamDirectory 'DiscoveryMod directoryRooms steamDirectoryTailState steamDirectoryVisibility DirectoryBusy DirectoryFriends
        DirectoryOnlyCompatible DirectoryNearby DirectoryRefreshSeconds directoryLocations directoryRefreshAt directoryError directoryCompletedAt
        directoryCompletedClock directoryRevision directoryStale EnsureDirectoryCallback RequestSteamDirectory CompleteDirectory FailDirectory
        OnDirectoryData JoinDirectoryRoom ExpireDirectoryJoin TickSteamDirectory CancelSteamDirectory' SteamDirectoryCoordinator
@'
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    class Floor { public string scene; public int seed; }
    Floor currentFloorDescriptor = new Floor();
    bool personalPauseActive, tickSectionAllocEnabled, hostFloorLoading;
    object clientLoadingFloor;
    const int TickAllocSlotCheckpointLayoutHash = 0;
    int hashCalls, logs;
    uint layout = 11;
    void LogBoth(string s) { logs++; }
    static class AccessTools { public static FieldInfo Field(Type type,string name) { return null; } }
    uint CheckpointLayoutHash() { hashCalls++; return layout; }
    long TickSectionBegin(out long start) { start=0; return 0; }
    void TickSectionEnd(int k, long t, long h) {}
    int PoseClipIndexByName(tk2dSpriteAnimationClip[] clips,string name) {
        for (int i=0; i<clips.Length; i++) if (clips[i].name == name) return i;
        return -1;
    }
    void CheckLocal(K6Probe other) {
        Check(coopWipeVerdictSnapshot=="none" && lifecycleTailState.coopDodgeEndRetryUntilFrame==-1,"life sentinels");
        var gm=GameManager.Instance;
        gm.PrimaryPlayer.IsGhost=true; TickCoopUiRestore();
        gm.IsPaused=true; gm.PrimaryPlayer.IsGhost=false; TickCoopUiRestore();
        Check(lifecycleTailState.pendingCoopUiRestore && !other.lifecycleTailState.pendingCoopUiRestore,"deferred UI");
        gm.IsPaused=false; TickCoopUiRestore(); TickCoopUiRestore();
        Check(!lifecycleTailState.pendingCoopUiRestore && GameUIRoot.Instance.shows==1,"restore once");
        Check(identityTailState.contentFingerprintDetail=="not computed","fingerprint sentinel");
        Time.realtimeSinceStartup=2; NoteContentDeferral("client"); NoteContentDeferral("client");
        Check(logs==1 && other.identityTailState.contentDeferralLogTimer==0,"deferral throttle");
        TickContentPrewarm(); TickContentPrewarm();
        Time.realtimeSinceStartup+=ContentPrewarmRetrySeconds; TickContentPrewarm();
        Check(ParticipantIdentityFlow.prewarms==2 && logs==2 && !other.identityTailState.contentPrewarmRan,"prewarm retry");
        identityTailState.contentFingerprintReady=true; Time.realtimeSinceStartup+=2; TickContentPrewarm();
        Check(ParticipantIdentityFlow.prewarms==2,"ready prewarm stops");
        var state=modSessionFloorBridgeTailState;
        Check(state.floorFingerprintLogged==-1,"floor sentinel");
        LogFloorFingerprint(); LogFloorFingerprint();
        Check(state.floorFingerprintLines==1 && hashCalls==1,"floor throttle");
        Time.realtimeSinceStartup+=2; LogFloorFingerprint();
        Check(hashCalls==2 && state.floorFingerprintLines==1,"unchanged layout");
        layout++; gm.Dungeon.data.rooms.Add(2); LogFloorFingerprint();
        Check(state.floorFingerprintLines==2,"room change");
        gm.Dungeon.id++; LogFloorFingerprint();
        Check(state.floorFingerprintLines==1 && other.modSessionFloorBridgeTailState.floorFingerprintLogged==-1,"new dungeon");
        var clip=new tk2dSpriteAnimationClip { name="idle" };
        var clips=new[]{new tk2dSpriteAnimationClip { name="idle" },clip};
        Check(ClipIndex(clips,clip,false)==1 && ClipIndex(clips,clip,true)==0,"pilot mode invalidates index");
        Check(other.modNetworkHeartbeatTailState.localPoseClipIndex==-1 && ClipIndex(null,null,false)==-1,"clip reset/isolation");
    }

    bool IsClient, hosting=true, sessionStarted=true, localSessionLeftNatively;
    int myFloor=1, hostFloorCounter=1, lastFollowedFloor=1, manualPeer=99;
    byte mySlot=1;
    Guid wireSessionId=Guid.NewGuid(), participantId=Guid.NewGuid(), host=Guid.NewGuid(), runId=Guid.NewGuid();
    uint sessionEpoch=1, localOriginBinding=123;
    class Peer {
        public int assignedSlot, handle;
        public uint originBinding, connectionGeneration;
        public Guid participantId;
        public float lastRx;
        public bool transportRecoveryPending, recoveryRequired, contentVerified=true, hasLifeOrbReleasePose;
        public Gate poseGate=new Gate();
    }
    Dictionary<int,Peer> peers=new Dictionary<int,Peer>(), remotePlayers=new Dictionary<int,Peer>();
    int[] poseRxBySlot=new int[4];
    int poseDropClientNotHost, envelopeOriginRejects, poseDropEnvelope, poseDropSlot, poseDropClientOwnSlot, poseDropClientIdentity;
    bool IsCompletePacket(byte[] data) { return data.Length==PlayerStatePacketSize; }
    bool RemoteIdentityAdmitted(int slot,uint binding,Peer p) { return binding==p.originBinding; }
    int appliedPoses;
    void ApplyRemotePose(byte[] data, Peer p, int source,uint binding) {
        Check(data[5]==p.assignedSlot && source==manualPeer && binding==p.originBinding,"admitted sample identity");
        appliedPoses++;
    }
    class Pool { public byte[] Rent(int size) { return new byte[size]; } public void Return(byte[] b) {} }
    Pool poseSendBuffer=new Pool();
    static class EnvelopeCodec {
        public static void WriteInto(byte[] b,byte[] a,byte scope,ushort floor,uint epoch,Guid id,uint binding) {
            Array.Copy(a,0,b,WorldEnvelopeSize,a.Length);
        }
    }
    int sends;
    byte[] last;
    void SendTo(byte[] b,int peer) { sends++; last=b; }
    void TrySendWorldPacketToPeer(byte[] b,int target) {
        Check(ValidatePlayerPoseBatchPacket(b) && b[6]==2,"two-origin batch");
        for(int p=PlayerPoseBatchWire.Header; p<b.Length; p+=PlayerPoseBatchWire.Prefix+PlayerStatePacketSize) {
            int slot=b[p+PlayerPoseBatchWire.Prefix+5];
            Check(slot!=target && PlayerPoseBatchWire.Origin(b,p)==peers[slot].originBinding,"batch source and binding");
        }
        SendTo(b,target);
    }
    class WireSessionKey { public WireSessionKey(Guid id,uint epoch) {} }
    class Gate { public Gate Watermark { get { return this; } } public void Reset(string r,Guid b,WireSessionKey s) {} }
    int poseNamespaceResets;
    List<int> coopSignals=new List<int>(), playerItemPoofSeen=new List<int>(), kickableKickAudioSeen=new List<int>(), playerItemPoofQueue=new List<int>();
    void ClearSuperhotClock() {} void ClearCompanionPetting() {} void ClearPlayerBurnBurst() {} void ClearPlayerCosmic() {}
    void ClearCompatPersistentVisuals() {} void ClearPlayerBattleStandard() {} void ClearPlayerRageFace() {} void ClearPlayerJetpack() {}
    void ClearGunLight() {} void ClearTalkingGun() {} void ClearBlackHolePresentation() {} void ClearInstantSingleVisual() {}
    void ClearCompatProjectileImpactVfx() {} void ResetCompatWorldPointVfxState(bool reset) {} void ResetRemotePoseSpatialState(Peer p) {}
    void CheckRelay(K6Probe other) {
        var s=sessionTailState;
        Check(s.relaySlots.Length==4 && s.relayPackets.Length==5 && s.relaySamples.Length==4 && s.relayOrigins.Length==4,"relay capacity");
        Check(s.relaySlots!=other.sessionTailState.relaySlots && s.relaySamples!=other.sessionTailState.relaySamples
            && s.relayOrigins!=other.sessionTailState.relayOrigins && s.relayPackets!=other.sessionTailState.relayPackets,"separate arrays");
        byte[] pose=new byte[PlayerStatePacketSize];
        Array.Copy(BitConverter.GetBytes(Magic),pose,4); pose[4]=1; pose[22]=1;
        RelayRemotePose(pose,0,1,1); RelayRemotePose(pose,MaxPeers+1,1,1); RelayRemotePose(pose,1,1,0);
        Check(!relayPending,"invalid slot or binding");
        for (int i=1;i<=MaxPeers;i++) {
            peers[i]=new Peer { assignedSlot=i, originBinding=(uint)(10+i) };
            RelayRemotePose(pose,i,i,peers[i].originBinding);
        }
        FlushRelayedPlayerPoseBatches(); FlushRelayedPlayerPoseBatches();
        Check(sends==3 && !relayPending && s.relaySlots[1].Binding==0 && other.sessionTailState.relaySlots[1]==null,"one fan-out");
        other.IsClient=true; other.hosting=false;
        int offset=PlayerPoseBatchWire.Header+PlayerPoseBatchWire.Prefix+5;
        other.mySlot=last[offset];
        byte remote=last[offset+PlayerPoseBatchWire.Prefix+PlayerStatePacketSize];
        other.remotePlayers[remote]=new Peer { assignedSlot=remote };
        other.HandlePlayerPoseBatch(last,1);
        other.HandlePlayerPoseBatch(last,other.manualPeer);
        Check(other.appliedPoses==0 && other.poseDropClientNotHost==1 && other.poseDropClientOwnSlot==1 &&
            other.poseDropClientIdentity==1 && other.envelopeOriginRejects==2,"reject wrong source, own seat and stale binding");
        other.remotePlayers[remote].originBinding=peers[remote].originBinding;
        other.HandlePlayerPoseBatch(last,other.manualPeer);
        Check(other.appliedPoses==1 && other.poseRxBySlot[remote]==2 && other.poseDropClientOwnSlot==2,"admit bound pose only");
        var slot=s.relaySlots[1];
        RelayRemotePose(pose,1,1,11); sessionEpoch++; ResetRemotePoseState("epoch"); FlushRelayedPlayerPoseBatches();
        Check(!relayPending && slot.Binding==0 && sends==3 && poseNamespaceResets==1,"no stale epoch send");
        RelayRemotePose(pose,1,1,11); FlushRelayedPlayerPoseBatches();
        Check(sends==5 && slot==s.relaySlots[1] && last.Length==WorldEnvelopeSize+PlayerStatePacketSize,"slot reuse and single fallback");
    }

    class RecoveryFileWriter {
        public class Write { public string Path; public Exception Error; public bool Done; }
        public byte[] buffer;
        public Write Enqueue(string path,int kind,byte[] data) {
            Check(kind==2,"journal write kind"); buffer=data; return new Write { Path=path };
        }
        public bool IsCompleted(Write w) { return w.Done; }
        public void Wait(Write w) { w.Done=true; }
    }
    RecoveryFileWriter recoveryFileWriter=new RecoveryFileWriter();
    class Currency { public long walletPersistAfterLocalChange; public int currency; }
    Currency currencyState=new Currency();
    class ClientRecoveryJournal {
        public Guid identity,host; public uint epoch; public bool ended;
        public Currency inventory=new Currency();
    }
    int acknowledged;
    void AcknowledgeDurablePickupGrants(ClientRecoveryJournal j) { acknowledged++; }
    Guid ParticipantForSlot(int slot) { return host; }
    class CoopLife { public Guid identity; }
    Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    class HostCheckpoint { public Guid id; public uint epoch,layout; }
    HostCheckpoint clientHostCheckpoint;
    Guid clientHostTransfer;
    K6Probe Instance;
    bool clientRecoveryCompletionActive, clientJournalRestoreActive, clientHostResumeRequired, clientHostResumeApplied, clientHostResumePrepared;
    bool ClientJournalRestoreCommitted(ClientRecoveryJournal j) { return j==availableClientJournal; }
    void CheckRecovery(K6Probe other) {
        IsClient=true; hosting=false; clientRecoveryPath="virtual";
        var r=reconnectTailState;
        Check(r.recoveryHandshakeRejectReason=="" && r.clientRecoveryWrite==null,"recovery sentinels");
        byte[] bytes={ 2,3 };
        var journal=new ClientRecoveryJournal { identity=participantId, epoch=sessionEpoch, host=host };
        r.writingClientJournal=journal; r.writingClientJournalBytes=bytes;
        var write=r.clientRecoveryWrite=recoveryFileWriter.Enqueue(clientRecoveryPath,2,bytes);
        Check(!CompleteClientRecoveryWrite(false) && r.clientRecoveryWrite==write && acknowledged==0,"pending");
        write.Error=new Exception("offline");
        Check(!CompleteClientRecoveryWrite(true) && failedClientRecoveryWrites[clientRecoveryPath]==bytes && clientRecoveryDirty &&
            recoveryError.Contains("write / Exception: offline"),"retain failed bytes and report failure");
        Check(r.clientRecoveryWrite==null && r.writingClientJournal==null && r.writingClientJournalBytes==null && acknowledged==0,"no failed ack");
        Check(!CompleteClientRecoveryWrite(false) && other.CompleteClientRecoveryWrite(false),"failure isolated");
        RetryFailedClientRecoveryWrite(clientRecoveryPath);
        Check(recoveryFileWriter.buffer==bytes && failedClientRecoveryWrites.Count==0 && acknowledged==0 &&
            clientRecoveryReloadRequired && clientRecoveryWrites==1 && recoveryError=="","retry requests reload, not ack");
        r.writingClientJournal=journal; r.writingClientJournalBytes=bytes;
        r.clientRecoveryWrite=recoveryFileWriter.Enqueue(clientRecoveryPath,2,bytes);
        Check(CompleteClientRecoveryWrite(true) && CompleteClientRecoveryWrite(false) && acknowledged==1 &&
            availableClientJournal==journal && !clientRecoveryReloadRequired && lastClientJournalBytes==bytes,"single durable ack");
        Instance=this; coopLives[mySlot]=new CoopLife { identity=participantId };
        clientRecoveryGate.StageJournal(journal); clientRecoveryGate.RequireJournalRecovery(); clientRecoveryProgress.AcceptJournalRestore();
        peers[manualPeer]=remotePlayers[0]=new Peer { handle=manualPeer, participantId=host, originBinding=42 };
        SendClientRecoveryHandshake(); var first=last;
        Check(first.Length==124 && first[4]==0x0D && first[5]==mySlot && first[6]==1 && first[7]==255 &&
            BitConverter.ToUInt32(first,8)==sessionEpoch && BitConverter.ToInt32(first,12)==myFloor &&
            ReadParticipantId(first,16)==connectionProcessId && ClientRecoveryHandshakeMatches(first,manualPeer),"bound handshake");
        SendClientRecoveryHandshake();
        Check(ClientRecoveryHandshakeMatches(first,manualPeer) && !ClientRecoveryHandshakeMatches(last,1),"retry keeps nonce and source");
        sessionEpoch++;
        Check(!ClientRecoveryHandshakeMatches(first,manualPeer),"old epoch invalid");
        SendClientRecoveryHandshake();
        Check(ClientRecoveryHandshakeMatches(last,manualPeer) && !ClientRecoveryHandshakeMatches(first,manualPeer),"new epoch nonce");
        r.writingClientJournal=journal; r.writingClientJournalBytes=bytes;
        r.clientRecoveryWrite=recoveryFileWriter.Enqueue(clientRecoveryPath,2,bytes);
        Check(CompleteClientRecoveryWrite(true) && acknowledged==1,"stale journal completion cannot ack");
    }

    class AIActor {} class Projectile {}
    class IHost {
        readonly K6Probe owner;
        public IHost(K6Probe owner) { this.owner=owner; }
        public bool IsClient { get { return owner.IsClient; } }
        public bool SessionStarted { get { return owner.sessionStarted; } }
        public uint SessionEpoch { get { return owner.sessionEpoch; } }
        public Guid WireSessionId { get { return owner.wireSessionId; } }
        public int Floor { get { return owner.myFloor; } }
    }
    class DemonWallDeathResources {} class MineFlayerTrailResources {}
    class View { public int count; public void Dispose() { count++; } }
    class DemonWallDeathVisual:View {} class MineFlayerTrailVisual:View {}
    class Replay {
        public int retired,cleared;
        public void Retire(uint id) { retired++; }
        public void Clear() { cleared++; }
        public bool Contains(uint id) { return true; }
    }
    class DemonWallDeathReplay:Replay {} class MineFlayerTrailReplay:Replay {}
    static class DemonWallDeathWire { public static bool Finite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); } }
    void CheckStreams(K6Probe other) {
        IsClient=true; hosting=false;
        var d=demonWallDeathTransportTailState;
        var m=visualState.mineFlayerTrails;
        var scope=new IHost(this);
        Check(d.demonWallDeathReplay!=other.demonWallDeathTransportTailState.demonWallDeathReplay &&
            m.Replay!=other.visualState.mineFlayerTrails.Replay,"per-instance replay");
        Check(EnsureDemonWallDeathScope(scope) && d.demonWallDeathEpoch==sessionEpoch,"bind scope");
        Time.unscaledTime=4; Check(AdvanceDemonWallDeathClock(),"advance");
        Time.unscaledTime=3; Check(!AdvanceDemonWallDeathClock(),"reject old clock");
        var view=new DemonWallDeathVisual();
        var stream=new DemonWallDeathStream { View=view, Resources=new DemonWallDeathResources(), Actor=new AIActor(), Drawn=1 };
        demonWallDeathStreams[1]=stream; demonWallDeathErrors=7;
        Check(EnsureDemonWallDeathScope(scope) && view.count==0,"preserve same epoch");
        sessionEpoch++;
        Check(EnsureDemonWallDeathScope(scope) && stream.Closed && stream.Actor==null && stream.Resources==null &&
            stream.Drawn==0 && view.count==1 && d.demonWallDeathReplay.retired==1,"retire once at epoch change");
        Check(d.demonWallDeathClock==0 && demonWallDeathErrors==0 && demonWallDeathStreams.Count==0,"scope cleanup");
        GameManager.Instance.IsLoadingLevel=true;
        Check(!EnsureDemonWallDeathScope(scope) && d.demonWallDeathWorld==null && d.demonWallDeathSession==Guid.Empty &&
            d.demonWallDeathFloor==0 && d.demonWallDeathEpoch==0,"unload");
        GameManager.Instance.IsLoadingLevel=false;
        var a=new MineFlayerTrailVisual(); var b=new MineFlayerTrailVisual();
        m.Streams[1]=new MineFlayerTrailTransport.Stream { View=a };
        m.Streams[2]=new MineFlayerTrailTransport.Stream { View=b };
        m.Removals.Add(2); m.Errors=3;
        m.Resource=new MineFlayerTrailResources();
        MineFlayerTrailTransport.Retire(m,1);
        Check(a.count==1 && b.count==0 && m.Replay.retired==1,"single trail retirement");
        MineFlayerTrailTransport.Clear(m); MineFlayerTrailTransport.Clear(m);
        Check(a.count==1 && b.count==1 && m.Streams.Count==0 && m.Removals.Count==0,"clear twice");
        Check(m.Resource==null && m.Errors==0 && m.Replay.cleared==2 && other.visualState.mineFlayerTrails.Replay.cleared==0,"resource reset/isolation");
    }

    internal class CallResult<T> {
        public Action<T,bool> callback;
        public int cancels;
        public static CallResult<T> Create() { return new CallResult<T>(); }
        public void Set(int token,Action<T,bool> fn) { callback=fn; }
        public void Cancel() { cancels++; }
    }
    internal class Callback<T> {
        public bool unregistered;
        public static Callback<T> Create(Action<T> fn) { return new Callback<T>(); }
        public void Unregister() { unregistered=true; }
    }
    internal struct LobbyMatchList_t { public int m_nLobbiesMatching; }
    internal struct LobbyDataUpdate_t { public ulong m_ulSteamIDLobby; public int m_bSuccess; }
    struct CSteamID { public ulong m_SteamID; public CSteamID(ulong n) { m_SteamID=n; } }
    struct GameID { public int AppID() { return 1; } }
    struct FriendGameInfo_t { public GameID m_gameID; public CSteamID m_steamIDLobby; }
    enum EFriendFlags { k_EFriendFlagImmediate }
    enum ELobbyComparison { k_ELobbyComparisonEqual }
    enum ELobbyDistanceFilter { k_ELobbyDistanceFilterClose,k_ELobbyDistanceFilterWorldwide }
    static class SteamUtils { public static int GetAppID() { return 1; } }
    static class SteamFriends {
        public static int GetFriendCount(EFriendFlags f) { return 0; }
        public static CSteamID GetFriendByIndex(int i, EFriendFlags f) { return new CSteamID(1); }
        public static bool GetFriendGamePlayed(CSteamID id,out FriendGameInfo_t g) { g=new FriendGameInfo_t(); return false; }
    }
    static class SteamMatchmaking {
        public static int RequestLobbyList() { return 1; }
        public static CSteamID GetLobbyByIndex(int i) { return new CSteamID((ulong)(i+1)); }
        public static bool RequestLobbyData(CSteamID id) { return true; }
        public static void AddRequestLobbyListStringFilter(string key,string value,ELobbyComparison comparison) {}
        public static void AddRequestLobbyListFilterSlotsAvailable(int n) {}
        public static void AddRequestLobbyListResultCountFilter(int n) {}
        public static void AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter filter) {}
    }
    internal class SteamRoomListing {
        public bool Joinable=true;
        public static int Compare(SteamRoomListing a,SteamRoomListing b) { return 0; }
    }
    internal class SteamDirectoryLocations { public void BeginQuery(string path) {} }
    class Lobby { public bool SteamEntryAvailable=true; }
    class DirectoryPort {
        public Lobby Lobby=new Lobby();
        public DirectoryPort Disposition { get { return this; } }
        public string Error="";
        public bool accepted;
        public void Install() {}
        public string Availability() { return ""; }
        public string BridgeRoot() { return ""; }
        public string Text(string en,string zh) { return en; }
        public bool Join(string id) { return true; }
        public void DirectoryJoinAccepted(string id) { accepted=true; }
    }
    readonly DirectoryPort port=new DirectoryPort();
    static class Mathf { public static float Min(float x,float y) { return Math.Min(x,y); } }
    SteamRoomListing ReadDirectoryRoom(ulong id) { return new SteamRoomListing(); }
    void CheckDirectory(K6Probe other) {
        var d=steamDirectoryTailState;
        var data=new LobbyMatchList_t { m_nLobbiesMatching=1 };
        Time.unscaledTime=10; RequestSteamDirectory(false);
        var old=d.directoryQuery.callback;
        RequestSteamDirectory(true);
        Check(d.directoryQuery.cancels==1 && DirectoryBusy && d.directoryGeneration==3,"forced restart");
        old(data,false); old(data,true);
        Check(DirectoryBusy && directoryRevision==0 && directoryError=="" && d.directoryIncoming.Count==0,"ignore stale callbacks");
        d.directoryQuery.callback(data,false);
        Check(!DirectoryBusy && directoryRevision==1 && directoryRooms.Count==1 && !directoryStale,"current callback");
        Check(other.steamDirectoryTailState.directoryIncoming.Count==0 && other.steamDirectoryTailState.directoryQuery==null,"directory isolation");
        RequestSteamDirectory(true); old=d.directoryQuery.callback;
        Time.unscaledTime=d.directoryDeadline; TickSteamDirectory();
        Check(!DirectoryBusy && directoryStale && directoryRooms.Count==1 && d.directoryFailureCount==1,"timeout keeps last results");
        old(data,false); RequestSteamDirectory(false);
        Check(directoryRevision==1 && !DirectoryBusy,"late completion ignored and retry throttled");
        Time.unscaledTime=d.directoryNextClick; RequestSteamDirectory(false);
        d.directoryQuery.callback(data,false);
        Check(directoryRevision==2 && !directoryStale && d.directoryFailureCount==0,"successful retry");
        JoinDirectoryRoom("23"); Time.unscaledTime=d.directoryJoinDeadline; TickSteamDirectory();
        OnDirectoryData(new LobbyDataUpdate_t { m_ulSteamIDLobby=23,m_bSuccess=1 });
        Check(directoryJoinTarget=="" && !port.accepted,"expired join callback");
        RequestSteamDirectory(true); old=d.directoryQuery.callback;
        var hook=d.directoryDataUpdate;
        d.directoryPending.Add(7); CancelSteamDirectory(); CancelSteamDirectory(); old(data,false);
        Check(!DirectoryBusy && directoryRevision==2 && d.directoryPending.Count==0 && hook.unregistered
            && d.directoryDataUpdate==null && d.directoryQuery==null,"cancel and late completion");
    }

    public static int Run() {
        var a=new K6Probe();
        var b=new K6Probe();
        a.CheckLocal(b); a.CheckRelay(b); a.CheckRecovery(b); a.CheckStreams(b); a.CheckDirectory(b);
        return checks;
    }
} }
'@
) -join [char]10
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5','/warn:0'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS K6 checks=$checks failures=0 C#5 offline; native=false"
