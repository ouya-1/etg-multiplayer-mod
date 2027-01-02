#requires -Version 7.0
# #2469: execute the product exit/restart/room-entry methods in memory. No disk
# saves, sockets or game assemblies. Unity, I/O and gameplay services are spies.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../support/t3/Life/Sources.ps1')
# The shared plan owns the source/method inventory. Resolve its legacy field
# requests to the current owner without editing the shared test helper.
$originalIndex = (Get-Command New-TestInputIndex).ScriptBlock
$originalMember = (Get-Command Get-TestMember).ScriptBlock
$originalProjection = (Get-Command New-TestProjection).ScriptBlock
$authorityProjection = Get-LifeAuthority
$lifePlan = & {
    function Get-LifeAuthority { $authorityProjection }
    function New-TestInputIndex($ReferencePath, $VirtualSource) {
        $extra = foreach ($part in 'FoyerGate','CultistSelection','RecoveryCompletion') {
            $path = Get-LifePath $part
            @{ Path=$path; Text=[IO.File]::ReadAllText($path) }
        }
        & $originalIndex -ReferencePath $ReferencePath -VirtualSource ($VirtualSource + $extra)
    }
    function Get-TestMember {
        param($Index,$TypeName,$Kind,$Name,$Id)
        if ($TypeName -ceq $owner -and $Name -ceq 'RestartWrite32') {
            $PSBoundParameters.TypeName = 'EtgMultiplayer.FoyerRestartCoordinator'
        }
        & $originalMember @PSBoundParameters
    }
    function New-TestProjection($Index, $MemberIds) {
        $moved = 'reopenNetworkMenuAfterLeave localSessionLeftNatively coordinatedRestart pendingFoyerRestart pendingStartSeen startLoadTimer followLoadTimer steamJoining teamRoomJoined teamLeaveConfirmUntil clientTeamEntryGranted'.Split(' ')
        $resolved = foreach ($id in $MemberIds) {
            # These fields, the packet union and writer now travel together in the real coordinator below.
            if ($id -cmatch '^F:EtgMultiplayer\.EtgMultiplayerPlugin\.(enteringFoyerRestart|foyerRestartSequence|appliedFoyerRestartSequence|foyerRestartPacket|foyerRestartRemaining|foyerRestartRetryAt|recoveringIntoFoyer|foyerRecoveryCharacter|foyerRecoverySlot|foyerRecoveryHost)$') {
                $null = & $originalMember -Index $Index -Id "F:EtgMultiplayer.FoyerRestartCoordinator.State.$($Matches[1])"
            } elseif ($id -ceq "T:$owner.RestartBytes") {
                $null = & $originalMember -Index $Index -Id 'T:EtgMultiplayer.FoyerRestartCoordinator.RestartBytes'
            } elseif ($id.StartsWith('M:EtgMultiplayer.FoyerRestartCoordinator.RestartWrite32(')) {
                continue
            } elseif ($id -ceq "F:$owner.steamJoinLobbyTarget") { "F:$owner.networkMenuJoinView" }
            elseif ($id.StartsWith("F:$owner.") -and $id.Substring(3+$owner.Length) -cin $moved) {
                'P:' + $id.Substring(2)
            } else { $id }
        }
        $resolved += "P:$owner.foyerRestartState","P:$owner.restartFlags","F:$owner.foyerGateDiagnostics","F:$owner.clientRecoveryGate","P:$owner.pendingClientJournal"
        & $originalProjection -Index $Index -MemberIds $resolved
    }
    . (Join-Path $PSScriptRoot '../../support/t3/Life/ExitCleanup.ps1')
    @{ Product=$product; Authority=$authority }
}
$product,$authority = $lifePlan.Product,$lifePlan.Authority
# Project only exercised owner members; retain their real field state and method bodies.
function CoreSlice($part, $type, $spec) {
    $path = Get-LifePath $part
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $decl = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
    if ($decl.Count -ne 1) { throw "Expected exactly one $part.$type" }
    if (!$spec) { return $decl[0].ToString() }
    $wanted = $spec.Split(' ')
    $seen = @()
    $members = [Collections.Generic.List[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]]::new()
    foreach ($member in $decl[0].Members) {
        $ids = @($member.Identifier.ValueText) + @($member.Declaration.Variables.Identifier.ValueText)
        $matched = @($wanted | Where-Object { $_ -cin $ids })
        if ($matched.Count) { $seen += $matched; $members.Add($member) }
    }
    foreach ($id in $wanted) { if ($id -cnotin $seen) { throw "Missing $type.$id" } }
    $decl[0].WithMembers([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::List[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]($members)).ToString()
}
$cores = @(
    CoreSlice Protocol WireProtocol BasePacketSize
    CoreSlice BossFlagProgress CoopPastRewardExitWaitCore 'coopPastExitWaitRoutine DeferIfPending FinishWait'
    CoreSlice HostCheckpointHandoffCore HostCheckpointHandoffCore 'HostCheckpointHandoffCore finishCapture availableHostCheckpoint activeCheckpointNativeRestore hostContinuationPending ClientHostCheckpoint ContinuingHostCheckpoint DiscardClientCheckpoint RetireSession RetireNativeRestores'
    CoreSlice FloorArrivalHandoffCore FloorArrivalHandoffCore 'hasPendingRoomSeal QueueRoomSeal DiscardRoomSeal TakeRoomSeal'
    CoreSlice GunslingerRelay GunslingerRelayPendingCore
    CoreSlice LobbyPanelInputSessionCore LobbyPanelInputSessionCore
    CoreSlice UdpConnectTarget UdpConnectTarget
    CoreSlice LobbyRules FoyerLobbyRules 'RuleSameCharacter RuleFriendlyGoopDamage DefaultRules'
    CoreSlice FoyerLobby LobbyRuleSnapshotCore 'lobbyRules Rules ApplySnapshot'
    CoreSlice LobbyReadinessCore LobbyReadinessCore 'lobbyDifficultyKnown lobbyDifficulty Difficulty DifficultyKnown ApplyHostEdit ConfirmRestoredRules'
    CoreSlice IncomeBaselinePersistenceCore IncomeBaselinePersistenceCore 'incomePersistAt PersistAt MakePersistDue'
    CoreSlice SessionAdmissionTransitionsCore SessionAdmissionTransitionsCore
    CoreSlice CultistSelection TeamRoomPort 'owner TeamRoomPort LeaveCopies Joined LeaveConfirmUntil BeginLeave InMainMenu Started Hosting IsClient Slot HasSteamLobby HasManualPeer Now GetEnumerator LeavePacket SendLeave NotifyManual ResetSession TeardownSteam ClearSteamJoin ClearNotice ShowClosed'
    CoreSlice FoyerTeamEntryStateCore FoyerTeamEntryStateCore
    CoreSlice SessionFloorFollowStateCore SessionFloorFollowStateCore 'localSessionLeftNatively startLoadTimer LeftNatively StartPending StartDelay FollowDelay SilenceNativeLeave ReleaseNativeLeave WaitForStart ScheduleHostStart TickStartDelay ScheduleFollowRetry TickLegacyFollowDelay CancelPendingLoads'
    CoreSlice WireSessionAdmissionIdentityCore WireSessionAdmissionIdentityCore
    CoreSlice ClientRecoveryProgressCore ClientRecoveryProgressCore 'clientRecoveryApplied clientRecoveryCompletedEpoch Retire'
) -join [Environment]::NewLine

$helloCore = CoreSlice RunIdentityHelloStateCore RunIdentityHelloStateCore
$hostSelector = CoreSlice HostTransportSelectionCore HostTransportSelectionCore 'activeTransportKind Kind SelectUdp'
# Resolve interface dispatch by symbol, independent of namespace/type order or explicit spelling.
$bindings = New-TestInputIndex -SourceFiles @((Get-LifePath HostTransportSelectionCore), (Get-LifePath ModNetworkHeartbeat))
$contract = $bindings.Compilation.GetTypeByMetadataName('EtgMultiplayer.IHostTransportBinding')
$implementation = $bindings.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
$bindingPort = (Get-TestMember -Index $bindings -Id 'T:EtgMultiplayer.IHostTransportBinding').Source
$bindingMembers = foreach ($property in [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($contract,@()) | Where-Object Kind -eq Property) {
    $member = [Microsoft.CodeAnalysis.ITypeSymbol].GetMethod('FindImplementationForInterfaceMember').Invoke($implementation,[object[]]@($property.psobject.BaseObject))
    if (!$member) { throw "No implementation of $property" }
    (Get-TestMember -Index $bindings -Id ([Microsoft.CodeAnalysis.DocumentationCommentId]::CreateDeclarationId($member))).Source
}

$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using EtgMultiplayer;
using EtgMultiplayerPlugin = Stage513;
using PeerHandle = Stage513.PeerHandle;
using Coroutine = System.Collections.IEnumerator;
using TransportKind = Stage513.TransportKind;
using Room = Stage513.TeamRoomPort;
using Peer = Stage513.Peer;

internal interface ITransport { }
/* BINDING_PORT */
/* HOST_SELECTOR */
/* HELLO_CORE */
/* PENDING_LEAVE */

internal sealed class MainMenuFoyerController {}
internal sealed class dfButton {}

public sealed class Stage513 : IHostTransportBinding, FoyerRestartCoordinator.IPort
{
    /* BINDING_MEMBERS */
    /* PRODUCT */

    static Stage513 current;
    static int checks;
    readonly List<string> events = new List<string>();
    void Mark(string e) { events.Add(e); }
    static void Check(bool ok, string name) {
        if (!ok) throw new InvalidOperationException("FAIL " + name);
        checks++;
    }
    void Expect(string name, string expected) {
        string actual = string.Join(" ", events.ToArray());
        Check(expected.Trim() == actual, name + ": expected [" + expected.Trim() + "], got [" + actual + "]");
        events.Clear();
    }

    // The two reset paths deliberately differ: full session retirement drops
    // peers, while a connected foyer return retires recovery AFTER world cleanup.
    const string Recovery = "recovery release ";
    const string World = "chests crest responses locks contributions guns shop games combat enemies floors ";
    const string Reset = Recovery + World + "gate past peers heart reset ";
    const string Local = "release past " + Reset;
    const string FoyerReset = "release " + World + "past " + Recovery;
    const string Sent = "send7 send7 send7 ";
    const string Saved = "flush write ";
    const string LocalMenu = "steam:leave-multiplayer unpause menu:ready";

    readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
    readonly SessionFloorFollowStateCore sessionFloorFollow = new SessionFloorFollowStateCore();
    readonly FoyerTeamEntryStateCore teamEntry = new FoyerTeamEntryStateCore();
    readonly WireSessionAdmissionIdentityCore.State wireAdmission = new WireSessionAdmissionIdentityCore.State();
    readonly RunIdentityHelloStateCore runIdentityHello = new RunIdentityHelloStateCore();
    readonly ClientRecoveryProgressCore clientRecoveryProgress = new ClientRecoveryProgressCore();
    Guid wireSessionId { get { return wireAdmission.WireSessionId; } }
    Guid runId { get { return runIdentityHello.RunId; } }
    readonly Guid fixtureRunId = Guid.NewGuid();
    internal Guid GameplayRunId() { return fixtureRunId; }
    Guid participantId = Guid.NewGuid();
    static class UnityEngine { public static class Mathf { public static float Max(float a, float b) { return Math.Max(a,b); } } }
    bool connectionFromBrowser { get { return networkMenuJoinView.FromBrowser; } }
    string steamJoinLobbyTarget { get { return (string)typeof(NetworkMenuJoinViewCore).GetField("steamJoinLobbyTarget",
        System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(networkMenuJoinView); } }
    readonly FloorArrivalHandoffCore floorArrival = new FloorArrivalHandoffCore();
    readonly GunslingerRelayPendingCore relayAckWait = new GunslingerRelayPendingCore();
    readonly HostTransportSelectionCore hostTransportSelection = new HostTransportSelectionCore();
    readonly CoopPastRewardExitWaitCore coopPastRewardExitWait = new CoopPastRewardExitWaitCore();
    readonly LobbyPanelInputSessionCore lobbyPanelInput = new LobbyPanelInputSessionCore();
    bool gunslingerRelayPending {get{return relayAckWait.IsPending;}}
    bool settlementPending, settlementFinalized;
    bool isActiveAndEnabled = true, SteamHasLobby, steamBridgeInstalled = true, listenFailed;
    bool recoveryRuntimeEnabled = true, NormalLichParadoxReached;
    NetworkMenuView formOrigin;
    string ipField { get { return lobbyPanelInput.Address; } }

    TransportKind activeTransportKind { get { return hostTransportSelection.Kind; } }
    // Seed a fake transport kind without creating a native Steam or UDP connection.
    void SeedTransportKind(TransportKind kind) {
        typeof(HostTransportSelectionCore).GetField("activeTransportKind",
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(hostTransportSelection,kind);
    }
    internal class Peer {
        public PeerHandle handle;
        public int assignedSlot;
        public bool recoveryRequired = true, hostResumeRequired = true;
        public object hostResumeSender = new object();
        public float lastRx;
    }
    Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    Dictionary<Guid,Peer> participants = new Dictionary<Guid,Peer>();
    Peer Add(int id, int slot) {
        var p = new Peer { handle = new PeerHandle { id = id }, assignedSlot = slot };
        peers.Add(p.handle, p);
        if (slot >= 0) participants.Add(Guid.NewGuid(), p);
        return p;
    }
    Stage513(bool host) {
        clientRecoveryGate.RequireJournalRecovery(); clientRecoveryGate.StageJournal(new ClientRecoveryJournal());
        connectionState.SetLinkWithError(LinkState.Connected, "old");
        connectionState.ResetSinceLastRx();
        steamNoticeCore.Show("old", 0f, 9f);
        current = this;
        GameManager.Instance = new GameManager();
        GameManager.IsReturningToBreach = Foyer.DoMainMenu = Dungeonator.Dungeon.IsGenerating = false;
        Time.unscaledTime = 10f; Time.realtimeSinceStartup = 0;
        SeedSessionAuthority(started:true, host:host, epoch:12);
        wireAdmission.BeginHost(Guid.NewGuid()); runIdentityHello.BindGameplayRun(this);
        sessionFloorFollow.WaitForStart(); sessionFloorFollow.ScheduleHostStart(false); sessionFloorFollow.TickStartDelay(1f);
        sessionFloorFollow.ScheduleFollowRetry(); sessionFloorFollow.TickLegacyFollowDelay(.5f);
        var old = Add(7, host ? 1 : 0);
        if (!host) { SetManualPeer(old.handle); SeedSessionAuthority(slot:1); }
        hostTransportSelection.SelectUdp(this); floorArrival.QueueRoomSeal(); relayAckWait.BeginAckWait();
        lobbyReadiness.ApplyHostEdit(new RunDifficultyRules {value=4}); lobbyRuleSnapshot.ApplySnapshot(7);
    }
    struct Vector3 { public float x,y,z; public static Vector3 zero; }
    static class Time { public static float unscaledTime, realtimeSinceStartup; public static int frameCount = 1; }
    static class Foyer { public static bool DoMainMenu; }
    static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
    enum PlayableCharacters { Gunslinger, Eevee }
    enum GungeonFlags { GUNSLINGER_UNLOCKED }
    class PlayerController { public PlayableCharacters characterIdentity; }
    class GameObject { public T GetComponent<T>() where T:new() { return new T(); } }
    class GameStatsManager {
        public static GameStatsManager Instance = new GameStatsManager();
        public bool GetFlag(GungeonFlags f) { return true; }
    }
    static class ResourceCache { public static object Acquire(string name) { return new GameObject(); } }
    class FloorDescriptor { public string scene, customFloorKey; public int shortcutFloor, bossRushMode; public bool firstShortcutFloor; }
    class Floor { public string dungeonSceneName; }
    class QuickRestartOptions { public bool BossRush; }
    static class BossRushRoutes { public const int Normal = 1; }
    class GameManager {
        public static GameManager Instance;
        public static bool IsReturningToBreach;
        public static bool HasInstance { get { return Instance != null; } }
        public static GameObject LastUsedPlayerPrefab;
        public bool IsPaused = true, IsLoadingLevel, IsFoyer, IsLoadingFirstShortcutFloor, failRestart;
        public PlayerController PrimaryPlayer = new PlayerController();
        public int TargetQuickRestartLevel = 8, LastShortcutFloorLoaded;
        public enum GameMode { NORMAL, SHORTCUT }
        public GameMode CurrentGameMode;
        public List<Floor> dungeonFloors = new List<Floor> { new Floor { dungeonSceneName="foyer" }, new Floor { dungeonSceneName="floor" } };
        public void ForceUnpause() { IsPaused = false; current.Mark("unpause"); }
        public void LoadMainMenu() { current.Mark(current.reopenNetworkMenuAfterLeave ? "menu:ready" : "menu"); }
        public void QuickRestart() {
            current.Mark((current.coordinatedRestart ? "quick" : "uncoordinated") + TargetQuickRestartLevel);
            if (failRestart) throw new InvalidOperationException("native restart");
        }
        public void QuickRestart(QuickRestartOptions options) { current.Mark(options.BossRush ? "rush" : "normal"); QuickRestart(); }
    }
    bool failDelete, failCombat, pendingAcks;
    static class SaveManager {
        public static void DeleteCurrentSlotMidGameSave() {
            current.Mark("delete");
            if (current.failDelete) throw new InvalidOperationException("save slot");
        }
    }
    class GameUIRoot {
        public static GameUIRoot Instance;
        public static bool HasInstance { get { return Instance != null; } }
        public GameUIRoot notificationController;
        public void DoCustomNotification(string title,string body,object icon,int id) {}
    }
    IEnumerator routine;
    int scheduled;
    IEnumerator StartCoroutine(IEnumerator r) {
        scheduled++;
        routine = r;
        if (!r.MoveNext()) throw new Exception("Expected an initial yield");
        return r;
    }
    bool HasPendingCoopPastRewardAcks(out int n) { n = pendingAcks ? 1 : 0; return pendingAcks; }
    void LogBoth(string s) {
        if (s.StartsWith("Failed to delete")) Mark("delete-error");
        if (s.StartsWith("Foyer restart teardown failed")) Mark("world-error");
    }

    // FlushRecoveryWrites is the real barrier; only storage callbacks are simulated.
    ClientRecoverySaveResult write = ClientRecoverySaveResult.Durable;
    bool clientRecoveryDirty, incomePersistPending;
    int incomePersistAttempts;
    readonly IncomeBaselinePersistenceCore incomeBaselinePersistence=new IncomeBaselinePersistenceCore();
    float incomePersistAt {get{return incomeBaselinePersistence.PersistAt;}}
    string clientRecoveryPath = "active";
    Dictionary<string,object> failedClientRecoveryWrites = new Dictionary<string,object>();
    object incomeRecoveryWrite;
    byte[] failedIncomeJournalBytes;
    Guid failedIncomeJournalBranch;
    class Wallet { public Guid BranchId; }
    Wallet LocalWallet() { return new Wallet(); }
    void TickRecoveryReceive() { Mark("flush"); }
    void CompleteClientRecoveryWrite(bool wait) {}
    ClientRecoverySaveResult SaveClientRecovery(bool wait, bool offline) {
        Mark(wait && offline ? "write" : "online-write"); return write;
    }
    void RetryFailedClientRecoveryWrite(string path) { Mark("retry"); }
    void TickIncomePersist(float time) {}
    void WaitForIncomeRecoveryWrite() {}

    class Inventory { public byte character = 3; }
    class CheckpointPlayer { public Guid identity, host; public byte slot; public Inventory inventory = new Inventory(); }
    class HostCheckpoint { public Guid host; public Dictionary<int,CheckpointPlayer> players = new Dictionary<int,CheckpointPlayer>(); }
    class CheckpointNativeRestore {}
    readonly HostCheckpointHandoffCore<HostCheckpoint, CheckpointNativeRestore> checkpointHandoff = new HostCheckpointHandoffCore<HostCheckpoint, CheckpointNativeRestore>(null, null);
    HostCheckpoint clientHostCheckpoint {get{return checkpointHandoff.ClientHostCheckpoint;}}
    HostCheckpoint continuingHostCheckpoint {get{return checkpointHandoff.ContinuingHostCheckpoint;}}
    Stage513 currencyState { get { return this; } } class ClientRecoveryJournal : CheckpointPlayer {} class ClientRecoveryHandshake {}
    object crestConversation;
    List<int> stateCoalescer = new List<int>(), personalGunSelectSources = new List<int>(), peerFloorMismatchSince = new List<int>();
    List<int> hostCommittedRecoveryJournals = new List<int>(), checkpointNativeRestores = new List<int>();
    List<int> clientJournalRestores = new List<int>(), clientRecoveryCompletions = new List<int>();
    void ResetClientHostContinuation() { checkpointHandoff.DiscardClientCheckpoint(); Mark("recovery"); }
    void ClearClientInventoryPreparation() {}
    void ReleaseRecoveryProtection() { Mark("release"); }
    void ClearHostChestCarries() { Mark("chests"); }
    void CloseCrestConversation(object c) { Mark("crest"); }
    void TickNpcResponses(bool force) { if(force) Mark("responses"); }
    void TickNpcConversationLocks(bool force) { if(force) Mark("locks"); }
    void ResetNpcContributions() { Mark("contributions"); }
    void ResetNpcGunActions() { Mark("guns"); }
    void ResetNpcShopRecovery() { Mark("shop"); }
    void ResetNpcWinchesterGames() { Mark("games"); }
    void ResetCombatSession() { Mark("combat"); if(failCombat) throw new InvalidOperationException("world"); }
    void ClearEnemies() { Mark("enemies"); }
    void ResetFloorDescriptors() { Mark("floors"); }
    void ClearTimedOutFloorGate() { Mark("gate"); }
    void ResetSequentialPastQueue() { Mark("past"); }
    void ClearPeerState() { Mark("peers"); peers.Clear(); participants.Clear(); }
    static class PastSceneVisual { public static void ClearShaderCache() {} }
    void ResetGoopWireSession() {}
    void ResetIdentityAnnouncements() {}
    void ResetSharedKeysForNewRun() {}
    void ResetBlankBossCapForNewRun() {}
    void OnCultistSessionLeftInFoyer() {}
    void ResetIncomeState() {}
    void RefreshHuntProgressRun() {}
    void RefreshEnemyKillProgressRun() {}
    void RefreshBossFlagProgressRun() {}
    void ResetHeartStorageSession() { Mark(sessionStarted || sessionEpoch != 0 ? "early-heart" : "heart"); }
    void RotateConnectionProcessId(string reason) { Mark("reset"); }
    void DumpFrameSeries() { Mark("dump"); }
    void SetRecoveryError(string error) { Mark("recovery-error"); }

    const int MaxPeers = 3, PeerTimeout = 8, LobbyReconnectHoldSeconds = 30;
    internal struct RunDifficultyRules { public int value; public static RunDifficultyRules CreateNormal(){return new RunDifficultyRules();} }
    readonly LobbyReadinessCore lobbyReadiness = new LobbyReadinessCore();
    readonly LobbyRuleSnapshotCore lobbyRuleSnapshot = new LobbyRuleSnapshotCore();
    RunDifficultyRules lobbyDifficulty {get{return lobbyReadiness.Difficulty;}}
    bool lobbyDifficultyKnown {get{return lobbyReadiness.DifficultyKnown;}}
    bool lobbyReturning;
    uint lobbyEpoch = 2, lobbyRetiredEpoch, lobbyConfigRevision = 6;
    byte lobbyRules {get{return lobbyRuleSnapshot.Rules;}}
    Dictionary<int,float> lobbyHolds = new Dictionary<int,float>();
    void ResetFoyerLobby() {
        Mark(sessionStarted && sessionEpoch != 0 ? "lobby" : "late-lobby");
        lobbyEpoch = 0; lobbyRuleSnapshot.ApplySnapshot(0); lobbyConfigRevision = 0; lobbyReadiness.ApplyHostEdit(new RunDifficultyRules());
    }
    void SetSteamRoomJoinable(bool joinable,string why) { Mark(joinable ? "open" : why); }
    void TickGunslingerRelay() {}
    void TickFoyerRecoveryCharacter() {}
    void ApplyNormalLichParadoxProgress() { Mark("paradox"); }
    byte[] broadcast;
    void BroadcastPacket(byte[] packet) { broadcast = packet; Mark("broadcast"); }
    void SendTo(byte[] p, PeerHandle target) {
        bool valid = p.Length == 24 && BitConverter.ToUInt32(p,0) == 0x4D475445U && p[4] == 0x7E;
        Mark((valid && !localSessionLeftNatively && (hosting || HasManualPeer) ? "send" : "bad") + target.id);
    }
    enum SteamLobbyPhase { Idle, Unavailable, CreatingLobby }
    class Lobby { public SteamLobbyPhase Phase; public string CurrentLobbyId = ""; }
    Lobby steamLobby = new Lobby();
    class Sockets {
        public void FlushFrame() { current.Mark(current.localSessionLeftNatively ? "pump" : "early-pump"); }
    }
    Sockets steamSocketsTransport = new Sockets();
    void LeaveSteamLobby(string reason) {
        bool reset = !sessionStarted && !hosting && !HasManualPeer && wireSessionId == Guid.Empty;
        Mark((reset ? "steam:" : "early-steam:") + reason);
    }
    class Adapter : ITransport { public PeerHandle HandleFor(IPEndPoint ep) { return new PeerHandle { id = ep.Port == 999 ? 0 : ep.Port }; } }
    Adapter udpTransport = new Adapter(); ITransport activeTransport;
    int boundPort;
    string TransportName(TransportKind k) { return k.ToString(); }
    string ConnectionText(PeerHandle h) { return h.ToString(); }
    void PrepareClientRecovery(PeerHandle h) { Mark("prepare" + h.id); }
    void ResetCurrentClientForReconnect() { Mark("reconnect"); }
    class Label { public string Text; }
    object networkMenu = new object();
    Label networkMenuStatus = new Label();
    string MenuText(string english, string chinese) { return english; }
    void SetNetworkMenuView(NetworkMenuView v) { networkMenuView = v; Mark("view:" + v); }
    void CloseNativeNetworkMenu(bool restore) { Mark("close"); }
    void ShowTeamRoom() { Mark("team"); }

    static void Exit()
    {
        var p = new Stage513(true);
        p.Add(8,0); p.Add(9,2).handle = default(PeerHandle);
        p.LeaveMultiplayerToMainMenu();
        p.Expect("pause host: only assigned valid handles", "flush dump " + Sent + Local + "delete " + LocalMenu);
        Check(!p.leavingSession && !p.hosting && p.linkError == "" && p.pendingClientJournal == null, "host fully detached");

        p = new Stage513(false);
        p.failDelete = true;
        p.LeaveMultiplayerToMainMenu();
        p.Expect("delete error is nonfatal", Saved + "dump " + Sent + Local + "delete delete-error " + LocalMenu);

        // Each of the five independent run witnesses owns deletion. Exercise both
        // entry points, including no witnesses, without assuming a live floor.
        foreach (bool remote in new bool[] {false,true}) {
            for (int mask = 0; mask < 32; mask++) {
                p = new Stage513(false);
                p.SeedSessionAuthority(started:(mask & 1) != 0, floor:mask & 8, hostFloor:mask & 16);
                p.settlementPending = (mask & 2) != 0;
                p.settlementFinalized = (mask & 4) != 0;
                if (remote) { p.HandleRemoteLeave(); p.TickRemoteLeave(); }
                else p.LeaveMultiplayerToMainMenu();
                string trace = ((mask & 1) != 0 ? Saved : "flush ") + "dump ";
                trace += remote ? "release " + Reset : Sent + Local;
                if (mask != 0) trace += "delete ";
                trace += remote ? "steam:host-left unpause menu" : LocalMenu;
                p.Expect("save mask " + mask + " remote=" + remote, trace);
            }
        }
        foreach (TransportKind kind in new TransportKind[] {TransportKind.Steam, TransportKind.Hybrid, TransportKind.Udp}) {
            p = new Stage513(false);
            p.SeedTransportKind(kind); p.SteamHasLobby = kind == TransportKind.Udp;
            p.LeaveMultiplayerToMainMenu(); p.LeaveMultiplayerToMainMenu(); p.HandleRemoteLeave();
            p.Expect("notify before deferred pump " + kind, Saved + "dump " + Sent + "pump pump");
            Check(p.leavingSession && p.localSessionLeftNatively && !p.pendingRemoteLeave.Pending && p.scheduled == 1, "deferred reentry");
            p.SeedSessionAuthority(started:false);
            Time.realtimeSinceStartup = .149f;
            Check(p.routine.MoveNext(), "wait before 150ms");
            Time.realtimeSinceStartup = .15f;
            Check(!p.routine.MoveNext() && !p.leavingSession && !p.localSessionLeftNatively, "release at 150ms");
            p.Expect("preserve deletion decision across delay", "pump " + Local + "delete " + LocalMenu);
        }
        p = new Stage513(false);
        p.SeedTransportKind(TransportKind.Steam); p.isActiveAndEnabled = false;
        p.LeaveMultiplayerToMainMenu();
        p.Expect("inactive component cannot defer", Saved + "dump " + Sent + Local + "delete " + LocalMenu);
    }

    static void WriteBarriers()
    {
        for (int i = 0; i < 6; i++) {
            var p = new Stage513(false);
            if (i == 0) p.write = ClientRecoverySaveResult.Failed;
            if (i == 1) p.write = ClientRecoverySaveResult.Pending;
            if (i == 2) p.failedClientRecoveryWrites.Add("active", new object());
            if (i == 3) p.incomePersistPending = true;
            if (i == 4) p.incomeRecoveryWrite = new object();
            if (i == 5) p.failedIncomeJournalBytes = new byte[1];
            p.LeaveMultiplayerToMainMenu();
            p.Expect("blocked write " + i, Saved + (i == 2 ? "retry" : ""));
            Check(!p.leavingSession && !p.reopenNetworkMenuAfterLeave && p.sessionStarted && p.IsClient &&
                p.pendingClientJournal != null && p.peers.Count == 1, "failed write retained session " + i);
        }
        var c = new Stage513(false);
        c.write = ClientRecoverySaveResult.Failed;
        c.HandleRemoteLeave();
        Check(!c.TickRemoteLeave() && c.pendingRemoteLeave.Pending && c.pendingRemoteLeave.RetryAt == 13f && c.sessionStarted, "defer remote leave");
        c.write = ClientRecoverySaveResult.Durable;
        Time.unscaledTime = 12.99f;
        Check(!c.TickRemoteLeave(), "remote backoff");
        c.Expect("no early retry or side effects", Saved);
        Time.unscaledTime = 13f;
        Check(c.TickRemoteLeave() && !c.TickRemoteLeave() && c.reopenNetworkMenuAfterLeave &&
            c.linkError == "Host left the multiplayer session." && c.pendingRemoteLeave.RetryAt == 0, "retry once");
        c.Expect("remote host left: no reply", Saved + "dump release " + Reset + "delete steam:host-left unpause menu");
        foreach (bool reconnecting in new[] { false, true })
        {
            c = new Stage513(false);
            if (reconnecting) c.peers.Clear();
            c.pendingRemoteLeave.Capture(c.wireSessionId, c.sessionEpoch, c.manualPeer, c.peers, "removed");
            c.HandleRemoteLeave();
            GameManager.Instance.IsLoadingLevel = true;
            Check(c.TickRemoteLeave() && c.sessionStarted, "kick while loading waits for scene");
            GameManager.Instance.IsLoadingLevel = false;
            c.write = ClientRecoverySaveResult.Failed;
            Check(c.TickRemoteLeave() && c.pendingRemoteLeave.Pending && c.sessionStarted, "kick blocks reconnect during write failure");
            c.write = ClientRecoverySaveResult.Durable;
            Time.unscaledTime = 13f;
            Check(c.TickRemoteLeave() && !c.TickRemoteLeave() && c.reopenNetworkMenuAfterLeave &&
                c.linkError == "removed", "kick survives duplicate leave and retires once");
            c.Expect("kick preserves save", Saved + Saved + "dump release " + Reset + "steam:host-left unpause menu");
        }
        for (int i = 0; i < 6; i++) {
            c = new Stage513(false);
            c.HandleRemoteLeave(); c.pendingRemoteLeave.DeferUntil(20f);
            if (i == 0) c.wireAdmission.BeginHost(Guid.NewGuid());
            if (i == 1) c.SeedSessionAuthority(epoch:unchecked(c.sessionEpoch + 1));
            if (i == 2) c.SetManualPeer(new PeerHandle { id=8 });
            if (i == 3) c.peers[c.manualPeer] = new Peer { handle=c.manualPeer };
            if (i == 4) c.peers.Clear();
            if (i == 5) c.ClearManualPeer();
            Check(!c.TickRemoteLeave() && !c.pendingRemoteLeave.Pending && c.pendingRemoteLeave.RetryAt == 0 &&
                c.sessionStarted && c.events.Count == 0, "drop stale leave " + i);
        }

        // Native save-and-exit has a different contract: log the failed flush,
        // notify, silence the sender, and wait for loading/generation to finish.
        c = new Stage513(false);
        c.write = ClientRecoverySaveResult.Failed;
        GameManager.IsReturningToBreach = true; GameManager.Instance.IsLoadingLevel = true;
        c.TickNativeSessionExit(); c.TickNativeSessionExit(); c.TickNativeSessionExitTeardown();
        c.Expect("native save exit", Saved + Sent);
        GameManager.Instance.IsLoadingLevel = false; Dungeonator.Dungeon.IsGenerating = true;
        c.TickNativeSessionExitTeardown();
        Check(c.localSessionLeftNatively && c.nativeSessionExitTeardownPending && c.sessionStarted, "native load guard");
        Dungeonator.Dungeon.IsGenerating = false;
        c.TickNativeSessionExitTeardown(); c.TickNativeSessionExitTeardown();
        c.Expect("native exit keeps save and scene", "dump release " + Reset + "steam:native-save-exit");
    }

    static void Rooms()
    {
        var p = new Stage513(false);
        Guid wire = p.wireSessionId;
        p.listenFailed = true;
        var next = UdpConnectTarget.Parse("127.0.0.1:8", 7777);
        var current = UdpConnectTarget.Parse("127.0.0.1", 7);
        Check(!p.BeginClientConnection(next), "listener refusal");
        p.listenFailed = false;
        Check(!p.BeginClientConnection(UdpConnectTarget.Parse("bad host", 7777)) &&
            !p.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:999", 7777)), "invalid address/handle");
        p.steamLobby.Phase = SteamLobbyPhase.CreatingLobby;
        Check(!p.BeginClientConnection(next) && p.wireSessionId == wire && p.manualPeer.id == 7, "pending Steam refusal");
        p.Expect("all entry validation precedes cleanup", "");
        p.steamLobby.Phase = SteamLobbyPhase.Idle;
        Check(p.BeginClientConnection(current) && p.sessionStarted && p.wireSessionId == wire, "same room preserves run");
        p.Expect("same target reconnect", "flush online-write reconnect");
        p.SeedSessionAuthority(started:false);
        Check(p.BeginClientConnection(current) && p.wireSessionId == wire, "same target pre-run");
        p.Expect("pre-run retry", "peers enemies prepare7");

        foreach (bool host in new bool[] {false,true}) {
            p = new Stage513(host);
            p.networkMenuJoinView.SteamJoinAccepted("old");
            Check(p.BeginClientConnection(next) && !p.hosting && !p.sessionStarted &&
                p.manualPeer.id == 8 && p.link == LinkState.Connecting && p.wireSessionId == Guid.Empty &&
                !p.steamJoining && p.steamJoinLobbyTarget == "" && p.steamNoticeCore.Text == "" &&
                p.steamNoticeCore.Until == 0 && !p.reopenNetworkMenuAfterLeave, "replace host=" + host);
            p.Expect("notify old, reset, Steam, then prepare new", Sent + Reset + "steam:replace-session prepare8");
        }
        p = new Stage513(true);
        p.Add(8,0); p.Add(9,2);
        p.LeaveNetworkSession("panel-stop", true);
        p.Expect("panel stop sends assigned seats only", Sent + "send9 send9 send9 " + Reset + "steam:panel-stop");
        p = new Stage513(true);
        p.SeedSessionAuthority(started:false); Foyer.DoMainMenu = true;
        p.LeaveTeamRoom();
        p.Expect("leave needs confirmation", "");
        p.LeaveTeamRoom();
        p.Expect("explicit team leave", Sent + Reset + "steam:team-leave view:Choose");
        p = new Stage513(false);
        p.SeedSessionAuthority(started:false); Foyer.DoMainMenu = true;
        p.HandleRemoteLeave();
        Check(p.TickRemoteLeave() && p.networkMenuStatus.Text == p.linkError && !p.reopenNetworkMenuAfterLeave, "host disband notice");
        p.Expect("host disband does not echo or reload", "flush " + Reset + "steam:team-leave view:Choose");

        for (int i = 0; i < 3; i++) {
            p = new Stage513(false);
            p.networkMenuView = NetworkMenuView.Connecting;
            p.networkMenuJoinView.SteamJoinAccepted("old");
            if (i == 1) p.networkMenuJoinView.MarkDirectoryOrigin(); else p.networkMenuJoinView.DirectJoinAccepted();
            if (i == 2) p.steamLobby.CurrentLobbyId = "joined";
            p.BackFromNetworkMenu(); p.BackFromNetworkMenu();
            p.Expect("cancel join " + i, Sent + Reset + (i == 0 ? "" : "steam:menu-cancel ") +
                (i == 1 ? "view:SteamBrowser" : "view:Join"));
            Check(!p.connectionFromBrowser && !p.steamJoining && p.steamJoinLobbyTarget == "" && p.steamNoticeCore.Text == "old" && p.steamNoticeCore.Until == 9f,
                "cancel clears join only " + i);
        }
        p = new Stage513(true); p.SeedSessionAuthority(started:false, host:false);
        p.StartHostSession("local");
        p.Expect("open room", "peers enemies team");
    }

    static void Restart()
    {
        var p = new Stage513(true);
        Guid wire = p.wireSessionId;
        var seat = p.peers[new PeerHandle { id=7 }];
        p.foyerRestartState.foyerRestartSequence = 255; p.NormalLichParadoxReached = p.SteamHasLobby = true;
        p.SeedSessionAuthority(floor:4, hostFloor:4); p.pendingAcks = true;
        p.RestartToFoyer(); p.RestartToFoyer();
        Check(p.scheduled == 1 && p.sessionStarted && p.events.Count == 0, "one reward wait before broadcast");
        p.pendingAcks = false;
        Check(!p.routine.MoveNext(), "restart resumed after ACK");
        p.Expect("host connected restart", "broadcast " + FoyerReset + "returning lobby heart unpause quick0");
        Check(p.broadcast.Length == 24 && p.broadcast[4] == 0x83 && p.broadcast[6] == 1 &&
            BitConverter.ToUInt32(p.broadcast,8) == 12 && p.foyerRestartState.foyerRestartRemaining == 4, "restart control packet and sequence wrap");
        Check(!p.sessionStarted && p.sessionEpoch == 0 && p.hostFloorCounter == 0 && p.myFloor == 0 &&
            !p.pendingStartSeen && p.followLoadTimer == -1 && p.startLoadTimer == -1 && !p.floorArrival.TakeRoomSeal() &&
            !p.coordinatedRestart && !p.foyerRestartState.enteringFoyerRestart && GameManager.Instance.TargetQuickRestartLevel == 8, "run retired");
        Check(p.hosting && p.wireSessionId == wire && p.peers.Count == 1 && p.participants.Count == 1 &&
            !seat.recoveryRequired && !seat.hostResumeRequired && seat.hostResumeSender == null &&
            p.lobbyReturning && p.lobbyRetiredEpoch == 2 && p.lobbyDifficultyKnown && p.lobbyDifficulty.value == 4 &&
            p.lobbyConfigRevision == 6 && p.lobbyRules == 7, "connected roster and host rules survive");
        Time.unscaledTime += .5f;
        p.TickFoyerRestartRelay();
        p.Expect("restart relay survives", "broadcast");

        var c = new Stage513(false);
        c.HandleRestartFoyerPacket(p.broadcast, new PeerHandle { id=8 });
        c.Expect("reject wrong sender", "");
        GameManager.Instance.IsLoadingLevel = true;
        c.HandleRestartFoyerPacket(p.broadcast,c.manualPeer);
        c.TickFoyerRestart();
        c.Expect("client waits for load", "gate paradox");
        GameManager.Instance.IsLoadingLevel = false;
        c.TickFoyerRestart(); c.HandleRestartFoyerPacket(p.broadcast,c.manualPeer); c.TickFoyerRestart();
        c.Expect("client consumes sequence once", FoyerReset + "lobby heart unpause quick0");
        Check(c.HasManualPeer && c.mySlot == 1 && !c.sessionStarted && !c.pendingFoyerRestart, "client retains binding");

        c = new Stage513(false); c.SeedSessionAuthority(started:false);
        GameManager.Instance.IsFoyer = true; GameManager.Instance.PrimaryPlayer = null;
        c.pendingClientJournal.identity = c.participantId; c.pendingClientJournal.slot = c.mySlot;
        c.HandleRestartFoyerPacket(p.broadcast,c.manualPeer);
        c.Expect("existing foyer: retire only recovery", "gate " + Recovery);
        Check(c.foyerRestartState.recoveringIntoFoyer && c.foyerRestartState.foyerRecoveryCharacter == 3 && c.foyerRestartState.foyerRecoverySlot == 1 &&
            c.pendingClientJournal == null && !c.pendingFoyerRestart, "capture character before clearing journal");

        p = new Stage513(true); p.failCombat = true;
        GameManager.Instance.IsFoyer = true; GameManager.Instance.PrimaryPlayer = null;
        p.RestartToFoyer();
        p.Expect("world error still retires run, existing foyer keeps selector",
            "broadcast release chests crest responses locks contributions guns shop games combat world-error " + Recovery + "lobby heart unpause");

        p = new Stage513(true); p.pendingAcks = true;
        p.LeaveMultiplayerToMainMenu(); p.LeaveMultiplayerToMainMenu();
        Check(p.scheduled == 1 && p.events.Count == 0, "pause shares reward wait");
        Time.unscaledTime += 3f;
        Check(!p.routine.MoveNext(), "reward timeout resumes pause without another wait");
        p.Expect("pause remains disconnect after ACK wait", "flush dump " + Sent + Local + "delete " + LocalMenu);
        p = new Stage513(true); p.pendingAcks = true; p.RestartToFoyer(); p.SeedSessionAuthority(epoch:unchecked(p.sessionEpoch + 1));
        Check(!p.routine.MoveNext() && p.events.Count == 0, "epoch change cancels pending restart");

        p = new Stage513(true);
        p.InvokeNativeCoopRestart(new FloorDescriptor { scene="custom", customFloorKey="custom" });
        p.Expect("custom scene not a native restart", "");
        GameManager.Instance.failRestart = true;
        bool threw = false;
        try { p.InvokeNativeCoopRestart(new FloorDescriptor { scene="floor", bossRushMode=1 }); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && !p.coordinatedRestart && GameManager.Instance.TargetQuickRestartLevel == 8 && p.sessionStarted,
            "native restart failure restores target and guard");
        p.Expect("native restart does not leave room", "rush quick1");
    }

    public static void Run() {
        Check(Revision == 255 &&
            PacketSize == 24 && NativeLeaveSendCount == 3, "protocol and send count");
        Exit(); WriteBarriers(); Rooms(); Restart();
        Console.WriteLine("STAGE5_13 checks=" + checks + " failures=0 wire=" + Revision + " compat=" +
            CompatibilityRevision + " version=" + PluginVersion + " (offline C#5, native=false)");
    }
}
'@
$projected = $cores + [Environment]::NewLine + $product.Code + [Environment]::NewLine + $authority.Members
$restartHost = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Get-LifePath FoyerGate))).GetRoot()
$restartPort = @($restartHost.Members[0].Members.Members | Where-Object { $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'FoyerRestartCoordinator.IPort' })
$projected += [Environment]::NewLine + (($restartPort | ForEach-Object ToString) -join [Environment]::NewLine)
$code = $fixture.Replace('/* BINDING_PORT */', $bindingPort).Replace('/* HOST_SELECTOR */', $hostSelector).Replace('/* HELLO_CORE */', $helloCore).
    Replace('/* BINDING_MEMBERS */', ($bindingMembers -join [Environment]::NewLine)).Replace('/* PRODUCT */', $projected) + [Environment]::NewLine + $authority.Core + [Environment]::NewLine + [IO.File]::ReadAllText((Get-LifePath SteamNoticeCore))
$code = $code.Replace('/* PENDING_LEAVE */', (@(
    CoreSlice SessionLeave PendingRemoteLeave
    CoreSlice Restart FoyerRestartCoordinator
    CoreSlice FoyerGate FoyerGateDiagnosticCadenceCore
    CoreSlice CoordinatedRestartFlagsCore CoordinatedRestartFlagsCore
    CoreSlice ClientRecoveryGateCore ClientRecoveryGateCore
    CoreSlice TeamEntry TeamRoomEntryFlow 'Open Leave LeaveSession Close'
) -join [Environment]::NewLine))
$code += [Environment]::NewLine + [IO.File]::ReadAllText((Get-LifePath ConnectionStateCore))
$code += [Environment]::NewLine + [IO.File]::ReadAllText((Get-LifePath NetworkMenuJoinViewCore))
Add-Type -TypeDefinition $code -CompilerOptions ($product.CompilerOptions + '/nowarn:0649,0414,0169')
[Stage513]::Run()
