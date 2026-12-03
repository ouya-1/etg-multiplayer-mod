using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void RepublishLocalDoctorPresentation() { }
        private static EtgMultiplayerPlugin Instance;
        private const int Magic = 123, MaxPeers = 3;
        private const byte MsgFloorDescriptor = 11, MsgFloorReady = 12, MsgRoomSeal = 13;
        private static readonly FieldInfo NativeNextFloor = typeof(GameManager).GetField("nextLevelIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        private bool IsClient, hosting = true, sessionStarted = true, coordinatedRestart, nextFloorRestartsRun;
        private bool pastSceneActive = true, pastSceneApplyingControl, foyerRushFrozen;
        private bool pendingFoyerRestart, enteringFoyerRestart, recoveringIntoFoyer, lobbyReturning;
        private byte foyerRestartSequence, appliedFoyerRestartSequence;
        private byte[] foyerRestartPacket;
        private int foyerRestartRemaining;
        private float foyerRestartRetryAt;
        private const byte MsgRestartFoyer = 0x83;
        private uint sessionEpoch = 42, clientReadyAdvertisedEpoch;
        private Guid runId = Guid.NewGuid(), runBranchId = Guid.NewGuid(), wireSessionId = Guid.NewGuid();
        private int hostSeed = 50, hostFloorCounter = 7, myFloor = 7, lastFollowedFloor = 7, sessionSeedCache;
        private byte lobbyMembers = 3, lobbyLoadMembers, teamCloneSlot, mySlot = 1;
        private float startLoadTimer = -1, followLoadTimer = -1, lobbyLoadDeadline, lobbyLoadStartedAt, floorReadySendTimer;
        private bool pendingStartSeen, hostFloorLoading, followingHostLoad, hasPendingRoomSeal, pendingRoomSealed;
        private bool lobbyGameplayBegun, lobbyGameplayBeginSeen, networkRestartInputHeld, localDowned, clonePreparationPending;
        private bool clientHostResumeRequired, clientHostResumePrepared, clientRecoveryRequired, clientRecoveryApplied, clientRecoveryArkFactoryReset;
        private bool clientFloorWaitFailed, clientFloorNativeWaitStarted, generationAssemblyOpen, nativeReady, authorityReady = true;
        private int clientGenAuthorityWaitStartFloor, clientNativeLoadErrors, clientReadyAdvertisedFloor;
        private float clientFloorWaitStartedAt, clientNativeLoadStartedAt, clientNativeLoadLogAt, clientGenAuthorityWaitStartAt;
        private const float GenAuthorityWaitSeconds = 90f;
        private int floorTimingClientFloor = -1;
        private float floorTimingClientTimerAt = -1, floorTimingClientSnapshotAt = -1, floorTimingClientReadyAt = -1;
        private float floorTimingClientLoadStartAt, floorTimingClientLoadEndAt;
        private long pastDestinations, pastEnterLogged, nativeDescriptorLoads;
        private string linkError;
        private object pendingClientJournal, manualPeer = new object(), continuingHostCheckpoint;
        private bool hostContinuationPending, hostContinuationPrepared;
        private PlayerController networkRestartLockedPlayer;
        private FloorDescriptor currentFloorDescriptor, clientLoadingFloor, clientFloorWait;
        private byte pendingArkReset, clientArkReset;
        private readonly Dictionary<int, int> pendingBossFlagProgress = new Dictionary<int, int>();
        private sealed class Peer
        {
            public int assignedSlot, loadedFloor, lastDropOperation;
            public Guid participantId;
            public bool recoveryRequired, hostResumeRequired;
            public object hostResumeSender;
        }
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<string> events = new List<string>();
        private int fixtureWallet = 80, fixtureNpcRecords = 3;
        private sealed class PlayerRunStats { public int kills; }
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, Guid> statsSlotOwners = new Dictionary<int, Guid>();
        private readonly Dictionary<Guid, uint> statsLastSentRevision = new Dictionary<Guid, uint>();
        private readonly List<int> statsSendScratch = new List<int>();
        private readonly List<PlayerRunStats> statsRecordScratch = new List<PlayerRunStats>();
        private uint nextHitSequence = 19, statsRevision = 31;
        private bool hasReceivedStats = true, statsRetiredDirty = true;
        private float statsTimer = 8f;
        private int statsSnapshotTick = 12, lastStatsSlots = 3, lastStatsHistory = 2;
        private long statsDepartureFlagUpdates = 6;
        private int incomeResets, npcResets, readySends, restartOutcomes, foyerBroadcasts;
        private static class PastSceneWire
        {
            public const byte Outcome = 10;
            public sealed class Frame { public byte Kind; public uint Id; public string Text; public float[] Values; }
        }
        private void PublishPastScene(PastSceneWire.Frame frame, bool control) { restartOutcomes++; }
        private void ReleaseRecoveryProtection() { events.Add("release"); }
        private void ResetRoomCapacityState() { events.Add("capacity"); }
        private void ResetNpcContributions() { events.Add("npc"); npcResets++; fixtureNpcRecords = 0; }
        private void EndHostCheckpoint() { events.Add("start-session"); }
        private void EnsureHostDeathHooks() { }
        private void ClearHostChestCarries() { }
        private object crestConversation;
        private void CloseCrestConversation(object conversation) { }
        private void TickNpcResponses(bool force) { }
        private void TickNpcConversationLocks(bool force) { }
        private void ResetNpcGunActions() { }
        private void ResetNpcShopRecovery() { }
        private void ResetNpcWinchesterGames() { }
        private void ResetSequentialPastQueue() { }
        private void ResetHeartStorageSession() { }
        private void ResetHeartStorageFloor() { }
        private bool FlushRecoveryWrites(bool client = false, bool host = false) { return true; }
        private static void RequireRecovery(bool condition, string reason)
        { if (!condition) throw new InvalidOperationException(reason); }
        private static byte[] CaptureRatSolution() { throw new NotSupportedException("Rat maze is outside the relay fixture."); }
        private FloorDescriptor pendingRecoveryFloor;
        private Guid pendingRecoveryFloorWire;
        private object pendingRecoveryFloorPeer;
        private bool clientHotJoinWarpPending, corpseShadersPrewarmed;
        private int clientHotJoinWarpFloor;
        private void PrewarmCorpseShaders() { corpseShadersPrewarmed = true; }
        private void CapturePreArkLoadoutSnapshot() { }
        private static void ClearStalePlayerSupportingPlatforms(GameManager manager, object removed, bool clearAll) { }
        private void EnsureWireSession() { if (wireSessionId == Guid.Empty) wireSessionId = Guid.NewGuid(); }
        private void BeginRecoveryBarrier(string reason, int floor) { }
        private void TickRecoveryBarrier() { }
        private void ResetIncomeState() { events.Add("income"); incomeResets++; fixtureWallet = 0; }
        private void InstallLocalIncomeBaseline(ulong sequence, long amount) { events.Add("baseline"); }
        private void ResetCoopSession() { }
        private void ClearEnemies() { events.Add("enemies"); }
        private void ResetFloorDescriptors()
        { currentFloorDescriptor = clientLoadingFloor = clientFloorWait = null; lobbyLoadMembers = 0; pendingArkReset = clientArkReset = 0; }
        private void RetireFoyerLobby() { lobbyMembers = 0; }
        private void RetireFoyerRecovery() { }
        private void TickFoyerRecoveryCharacter() { }
        private void BroadcastPacket(byte[] packet) { foyerBroadcasts++; }
        private bool NormalLichParadoxReached { get { return false; } }
        private void LogBoth(string text) { }
        private void LogCritical(string text) { LogBoth(text); }
        private static int DerivedSeed(int seed, int floor) { return seed + floor; }
        private void PrepareCoopFloorLoad(int floor) { }
        private void ResetLayoutForHostFloor() { }
        private void InitializeSeed(int seed) { }
        private void BroadcastSessionState() { }
        private int CountAssigned() { return peers.Count; }
        private void BeginHostFloorTiming(FloorDescriptor floor) { }
        private void BeginClientFloorTiming(FloorDescriptor floor) { }
        private void BeginFloorTransitionTrace(FloorDescriptor floor) { }
        private void TraceFloorTransition(string stage, bool terminal = false) { }
        private void BeginBlankFloorNamespace(int prior, int next) { }
        private void ReleaseClientCheckpoint() { }
        private void ResetClientRecoveryForEpoch(uint epoch) { ResetNpcContributions(); clientRecoveryRequired = false; }
        private void ResetRemotePoseState(string reason) { }
        private object PrepareLocalClone(int floor, byte slot) { return null; }
        private void BeginLocalClone(int floor, byte slot) { StartCoroutine(PrepareLocalClone(floor, slot)); }
        private void StartCoroutine(object routine) { }
        private void HoldLobbyLoadInput() { }
        private void ReleaseLobbyLoadInput() { }
        private void InvalidateRemoteFloorPosition() { }
        private void BeginClientFloorWait(FloorDescriptor floor) { clientFloorWait = floor; }
        private bool ClientFloorWaitMatches() { return true; }
        private bool ClientFloorWaitExpired() { return false; }
        private void FailClientFloorWait() { clientFloorWaitFailed = true; }
        private bool NativeFloorReady(FloorDescriptor floor)
        { return nativeReady && NativeFloorDestinationMatches(floor, GameManager.Instance, GameManager.Instance.GetLevelDefinitionFromName(GameManager.Instance.loadedScene)); }
        private bool FloorAlreadyStandsHere(FloorDescriptor floor) { return NativeFloorReady(floor); }
        private void ReleaseNetworkRestartInput() { networkRestartInputHeld = false; }
        private void LogHostFloorTiming() { }
        private void TickLayoutBarrier() { }
        private void TickLobbyLoadBarrier() { }
        private string NativeGenerationTraceSummary() { return "fixture"; }
        private string NativeFloorReadyBreakdown(FloorDescriptor floor) { return "fixture"; }
        private void LogClientFloorTimingLoadEnd() { }
        private void LogClientFloorTimingReadySent() { }
        private uint LocalLayoutHash() { return 1; }
        private void ConsumeDeferredFloorRequests(int floor, string reason) { }
        private bool ExplicitFloorRecoveryReady() { return NativeFloorReady(currentFloorDescriptor); }
        private bool PrepareHostContinuationForFloorLoad(bool follows) { return true; }
        private bool PrepareRecoveryForFloorLoad() { return true; }
        private bool ClientGenAuthorityReadyForFloor(int floor) { return authorityReady; }
        private bool ClientGenAuthorityPendingForFloor(int floor) { return !authorityReady; }
        private byte[] BuildPacket(byte kind, byte slot, Vector3 position, byte flags = 0) { return new byte[32]; }
        private void HandleRoomSeal(byte[] packet) { }
        private void WriteLayoutHashToFloorReady(byte[] packet) { }
        private void SendTo(byte[] packet, object peer) { readySends++; }
        private static void ResetArkPlayer(PlayerController player, byte reset) { throw new InvalidOperationException("Unexpected Ark action during relay."); }
        private static int checks;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL " + name); Console.WriteLine("PASS " + name); }

        private static PlayerController Fresh(string role, PlayableCharacters character, byte shortcut)
        {
            Instance = role == "absent" ? null : new EtgMultiplayerPlugin {
                IsClient = role == "client", hosting = role == "host", sessionStarted = role != "offline" };
            PlayerController player = new PlayerController(character); player.guns.Clear(); player.guns.Add(999);
            GameManager manager = new GameManager(); GameManager.Instance = manager;
            manager.SeedPlayers(player, new PlayerController(PlayableCharacters.Convict), true);
            GameManager.LastUsedPlayerPrefab = new PlayerController(character).gameObject;
            GameManager.LastUsedCoopPlayerPrefab = new PlayerController(PlayableCharacters.Convict).gameObject;
            manager.CurrentGameMode = shortcut == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT;
            manager.LastShortcutFloorLoaded = shortcut;
            string[] scenes = { "tt_foyer", "tt_castle", "tt5", "tt_mines", "tt_catacombs", "tt_forge", "tt_bullethell" };
            string[] prefabs = { "Base_Foyer", "Base_Castle", "Base_Gungeon", "Base_Mines", "Base_Catacombs", "Base_Forge", "Base_BulletHell" };
            for (int index = 0; index < scenes.Length; index++) manager.dungeonFloors.Add(new GameLevelDefinition { dungeonSceneName = scenes[index], dungeonPrefabPath = prefabs[index] });
            GameManager.IsCoopPast = GameManager.IsGunslingerPast = true;
            GameStatsManager.Instance = new GameStatsManager(); GameStatsManager.Instance.SeedOldSession(character);
            Pixelator.Instance = new Pixelator(); SaveManager.deletes = 0;
            if (Instance != null)
            {
                Peer online = new Peer { assignedSlot = 1, participantId = Guid.NewGuid() };
                Instance.peers.Add(1, online); Instance.participants.Add(online.participantId, online);
                Instance.runStats.Add(1, new PlayerRunStats { kills = 27 });
                Instance.participantHistory.Add(Guid.NewGuid(), new PlayerRunStats { kills = 18 });
                Instance.statsSlotOwners.Add(1, online.participantId); Instance.statsLastSentRevision.Add(online.participantId, 8);
                Instance.statsSendScratch.Add(1); Instance.statsRecordScratch.Add(Instance.runStats[1]);
                GameStatsManager.Instance.onClearedHell = delegate { Instance.pendingBossFlagProgress[1] = 1; };
                manager.onLoad = delegate {
                    if (Instance.hosting && Instance.sessionStarted)
                    { FloorDescriptor floor = Instance.DescribeNativeDestination(null, true); Instance.BeginHostFloor(floor); }
                };
            }
            return player;
        }

        private static void CheckFreshBody(PlayerController oldPlayer, PlayableCharacters expected, string label)
        {
            GameManager manager = GameManager.Instance;
            Check(oldPlayer.gameObject.destroyed && oldPlayer.specRigidbody.PhysicsRegistration == SpeculativeRigidbody.RegistrationState.Unknown
                && manager.playersClearedBeforeLoad && !ReferenceEquals(oldPlayer, manager.PrimaryPlayer)
                && manager.PrimaryPlayer.characterIdentity == expected && manager.PrimaryPlayer.guns.Count == 1
                && manager.PrimaryPlayer.guns[0] == 10, "native clear then fixture loader creates fresh character equipment " + label);
            Check(GameStatsManager.Instance.Session != null && GameStatsManager.Instance.Session.kills == 0
                && GameStatsManager.Instance.Session.time == 0 && GameStatsManager.Instance.SavedSession.kills == 0
                && GameStatsManager.Instance.SessionCharacter == expected,
                "native EndSession BeginNewSession replace run statistics " + label);
            Check(!GameManager.IsCoopPast && !GameManager.IsGunslingerPast && GameStatsManager.Instance.flagWrites == 0
                && !GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED), "relay grants no early unlock or Past mode " + label);
        }

        private static void CheckModStatsReset(string label)
        {
            Check(Instance.runStats.Count == 0 && Instance.participantHistory.Count == 0 && Instance.statsSlotOwners.Count == 0
                && Instance.statsLastSentRevision.Count == 0 && Instance.statsSendScratch.Count == 0 && Instance.statsRecordScratch.Count == 0
                && Instance.nextHitSequence == 0 && Instance.statsRevision == 0 && !Instance.hasReceivedStats && Instance.statsTimer == 0f
                && Instance.statsSnapshotTick == 0 && Instance.lastStatsSlots == -1 && Instance.lastStatsHistory == -1
                && !Instance.statsRetiredDirty && Instance.statsDepartureFlagUpdates == 0,
                "real ResetCombatSession statistics projection clears live history and send state " + label);
        }

        private static void TestRelay()
        {
            for (byte shortcut = 0; shortcut <= 4; shortcut++)
            {
                PlayerController oldPlayer = Fresh("host", PlayableCharacters.Eevee, shortcut);
                GameManager manager = GameManager.Instance; manager.TargetQuickRestartLevel = 0;
                uint oldEpoch = Instance.sessionEpoch; Guid oldRun = Instance.runId, wire = Instance.wireSessionId;
                new InfinilichDeathController().RunRelayProjection();
                Check(Instance.gunslingerRelayPending && manager.loads == 0 && Instance.sessionEpoch == oldEpoch
                    && !oldPlayer.gameObject.destroyed && GameStatsManager.Instance.clearedHell == 1,
                    "native Eevee branch queues relay without restarting " + shortcut);
                QueueGunslingerRelay(manager, new QuickRestartOptions { BossRush = true, GunGame = true, NumMetas = 90 });
                Instance.TickFoyerRestart(); Instance.TickFoyerRestart();
                Check(manager.loads == 0 && Instance.sessionEpoch == oldEpoch && Instance.runId == oldRun
                    && Instance.fixtureWallet == 80 && Instance.fixtureNpcRecords == 3 && Instance.events.Count == 0
                    && Instance.runStats[1].kills == 27 && Instance.participantHistory.Count == 1,
                    "old progress ACK barrier retains epoch wallets NPC and native player " + shortcut);
                Instance.pendingBossFlagProgress.Clear(); manager.IsLoadingLevel = true; Instance.TickFoyerRestart();
                Check(manager.loads == 0 && Instance.gunslingerRelayPending, "native loading gate retains relay " + shortcut);
                manager.IsLoadingLevel = false; Instance.TickFoyerRestart();
                Check(Instance.currentFloorDescriptor != null && Instance.sessionStarted
                    && manager.loads == 1 && Instance.sessionEpoch != oldEpoch && Instance.runId != oldRun
                    && Instance.runBranchId == Guid.Empty && Instance.wireSessionId == wire && !Instance.gunslingerRelayPending
                    && Instance.startLoadTimer == -1f && Instance.currentFloorDescriptor.restart,
                    "relay creates one new run and bypasses duplicate delayed start " + shortcut);
                Check(Instance.currentFloorDescriptor.lobbyMembers == 3 && Instance.lobbyLoadMembers == 3
                    && Instance.participants.Count == 1 && Instance.fixtureWallet == 0
                    && Instance.fixtureNpcRecords == 0 && Instance.incomeResets == 1 && Instance.npcResets == 1
                    && Instance.events.IndexOf("enemies") >= 0 && Instance.events.IndexOf("enemies") < Instance.events.IndexOf("start-session")
                    && Instance.events.IndexOf("npc") < Instance.events.IndexOf("start-session")
                    && Instance.events.IndexOf("start-session") < Instance.events.IndexOf("income"),
                    "two online seats captured and NPC clears before new run " + shortcut);
                CheckModStatsReset("host/" + shortcut);
                Check(manager.loadedScene == manager.dungeonFloors[shortcut + 1].dungeonSceneName
                    && manager.loadedMode == (shortcut == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT)
                    && manager.loadedShortcut == shortcut && manager.loadedFirst == (shortcut != 0)
                    && Instance.currentFloorDescriptor.shortcutFloor == shortcut && Instance.currentFloorDescriptor.firstShortcutFloor == (shortcut != 0)
                    && Instance.currentFloorDescriptor.nextIndex == shortcut + 2 && Instance.currentFloorDescriptor.pastMode == 0
                    && manager.TargetQuickRestartLevel == 0 && !Instance.coordinatedRestart && Instance.restartOutcomes == 0,
                    "native restart destination and descriptor retain shortcut start without outcome replay " + shortcut);
                CheckFreshBody(oldPlayer, PlayableCharacters.Gunslinger, "host/" + shortcut);
                Check(GameStatsManager.Instance.LifetimeKills(PlayableCharacters.Eevee) == 37,
                    "old Eevee session statistics archived once " + shortcut);
                byte[] packet = BuildFloorDescriptor(Instance.currentFloorDescriptor);
                uint relayEpoch = Instance.sessionEpoch; Instance.TickFoyerRestart();
                Check(manager.loads == 1 && Instance.sessionEpoch == relayEpoch && Instance.npcResets == 1,
                    "consumed relay tick never restarts twice " + shortcut);

                foreach (PlayableCharacters character in new[] { PlayableCharacters.Pilot, PlayableCharacters.Robot, PlayableCharacters.Convict })
                {
                    oldPlayer = Fresh("client", character, (byte)(shortcut == 4 ? 1 : 4)); manager = GameManager.Instance;
                    Instance.sessionEpoch = relayEpoch - 1; oldRun = Instance.runId;
                    manager.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
                    PlayerController oldSecondary = manager.SecondaryPlayer;
                    Instance.AcceptFloorDescriptor(packet);
                    Instance.TickRecoveryFloor();
                    Check(Instance.sessionEpoch == relayEpoch && Instance.runId != oldRun && Instance.runBranchId == Guid.Empty
                        && Instance.fixtureWallet == 0 && Instance.fixtureNpcRecords == 0 && manager.loads == 0
                        && Instance.currentFloorDescriptor.restart, "client new epoch resets run and income before loading " + shortcut + "/" + character);
                    CheckModStatsReset("client/" + shortcut + "/" + character);
                    Instance.TickExplicitFloor(0.1f);
                    Check(manager.loads == 1 && manager.loadedScene == manager.dungeonFloors[shortcut + 1].dungeonSceneName
                        && manager.loadedShortcut == shortcut && manager.loadedFirst == (shortcut != 0)
                        && manager.loadedMode == (shortcut == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT)
                        && Instance.restartOutcomes == 0 && !Instance.coordinatedRestart,
                        "client coordinated native restart consumes authoritative route " + shortcut + "/" + character);
                    CheckFreshBody(oldPlayer, character, "client/" + shortcut + "/" + character);
                    Check(oldSecondary.gameObject.destroyed && manager.SecondaryPlayer.characterIdentity == PlayableCharacters.Convict,
                        "native coop clear and retained local prefab preserve secondary character " + character);
                    Instance.nativeReady = true; Instance.TickExplicitFloor(0.1f);
                    Check(Instance.readySends == 1 && Instance.lastFollowedFloor == 1, "client publishes ready after native route match " + character);
                    oldRun = Instance.runId; Instance.fixtureWallet = 19;
                    Instance.AcceptFloorDescriptor(packet); Instance.TickRecoveryFloor(); Instance.TickExplicitFloor(0.1f);
                    Check(manager.loads == 1 && Instance.runId == oldRun && Instance.fixtureWallet == 19 && Instance.incomeResets == 1,
                        "duplicate restart descriptor does not clear new wallet or reload " + character);
                }
            }
        }

        private static void TestEligibilityAndFoyer()
        {
            foreach (PlayableCharacters character in new[] { PlayableCharacters.Eevee, PlayableCharacters.Pilot })
                foreach (bool unlocked in new[] { false, true })
                {
                    Fresh("host", character, 0); GameStatsManager.Instance.SeedUnlock(unlocked);
                    new InfinilichDeathController().RunRelayProjection();
                    Check(Instance.gunslingerRelayPending == (character == PlayableCharacters.Eevee && !unlocked)
                        && GameManager.Instance.loads == 0, "native branch eligibility " + character + "/" + unlocked);
                }
            Fresh("client", PlayableCharacters.Eevee, 0);
            new InfinilichDeathController().RunRelayProjection(); Instance.TickFoyerRestart();
            Check(!Instance.gunslingerRelayPending && GameManager.Instance.loads == 0 && Instance.sessionEpoch == 42
                && Instance.fixtureWallet == 80, "client projected relay call cannot authorize restart");
            Fresh("host", PlayableCharacters.Eevee, 0); Instance.hosting = false;
            QueueGunslingerRelay(GameManager.Instance, new QuickRestartOptions()); Instance.TickFoyerRestart();
            Check(!Instance.gunslingerRelayPending && GameManager.Instance.loads == 0, "nonhosting session cannot queue relay");
            foreach (string role in new[] { "offline", "absent" })
            {
                PlayerController oldPlayer = Fresh(role, PlayableCharacters.Eevee, 0);
                new InfinilichDeathController().RunRelayProjection();
                Check(GameManager.Instance.loads == 1, "offline native branch immediately quick restarts " + role);
                CheckFreshBody(oldPlayer, PlayableCharacters.Gunslinger, role);
            }
            Fresh("host", PlayableCharacters.Eevee, 0); GameManager.Instance.CurrentGameMode = GameManager.GameMode.SUPERBOSSRUSH;
            new InfinilichDeathController().RunRelayProjection(); Instance.pendingBossFlagProgress.Clear(); Instance.TickFoyerRestart();
            Check(GameManager.Instance.loadedMode == GameManager.GameMode.NORMAL && GameManager.Instance.loadedScene == "tt_castle",
                "Super Boss Rush relay normalizes only its restart route");

            PlayerController foyerPlayer = Fresh("host", PlayableCharacters.Pilot, 3);
            Instance.pastSceneActive = false; GameManager.Instance.TargetQuickRestartLevel = 5;
            GameManager.Instance.QuickRestart();
            Check(GameManager.Instance.loads == 1 && GameManager.Instance.loadedScene == "tt_foyer"
                && !Instance.sessionStarted && Instance.sessionEpoch == 0 && Instance.foyerBroadcasts == 1
                && GameManager.Instance.TargetQuickRestartLevel == 5 && !Instance.coordinatedRestart
                && GameManager.Instance.PrimaryPlayer.characterIdentity == PlayableCharacters.Pilot && foyerPlayer.gameObject.destroyed,
                "ordinary quick restart still coordinates return to Foyer preserving local character");
            Fresh("host", PlayableCharacters.Pilot, 4); Instance.StartSession();
            Check(GameManager.Instance.CurrentGameMode == GameManager.GameMode.NORMAL && GameManager.Instance.LastShortcutFloorLoaded == 0
                && !GameManager.Instance.IsLoadingFirstShortcutFloor && Instance.startLoadTimer == 2f && Instance.lobbyLoadMembers == 3,
                "ordinary StartSession retains normal Foyer semantics");
            Fresh("host", PlayableCharacters.Eevee, 0); Instance.participants.Clear();
            Instance.StartSession(true);
            Check(Instance.lobbyLoadMembers == 0, "single reserved seat does not create a team barrier");
            Fresh("host", PlayableCharacters.Eevee, 0);
            Peer offline = new Peer { assignedSlot = 3, participantId = Guid.NewGuid() };
            Instance.participants.Add(offline.participantId, offline);
            Instance.StartSession(true);
            Check(Instance.lobbyLoadMembers == 11 && Instance.participants.Count == 1
                && !Instance.participants.ContainsKey(offline.participantId),
                "offline reservation captured before participant reset only; later barrier shrink is outside fixture");
        }

        private static void TestFoyerCharacter()
        {
            foreach (string role in new[] { "host", "client" })
                foreach (PlayableCharacters character in new[] { PlayableCharacters.Gunslinger, PlayableCharacters.Pilot })
                    foreach (bool unlocked in new[] { false, true })
                    {
                        PlayerController oldPlayer = Fresh(role, character, 0);
                        GameStatsManager.Instance.SeedUnlock(unlocked);
                        GameManager manager = GameManager.Instance;
                        manager.TargetQuickRestartLevel = 5;
                        Guid wire = Instance.wireSessionId;
                        Instance.gunslingerRelayPending = true;
                        if (role == "host") Instance.RestartToFoyer();
                        else { Instance.pendingFoyerRestart = true; Instance.TickFoyerRestart(); }
                        PlayableCharacters expected = character == PlayableCharacters.Gunslinger && !unlocked
                            ? PlayableCharacters.Eevee : character;
                        string label = role + "/" + character + "/unlocked=" + unlocked;
                        Check(manager.loads == 1 && manager.loadedScene == "tt_foyer"
                            && manager.PrimaryPlayer.characterIdentity == expected
                            && GameManager.LastUsedPlayerPrefab.GetComponent<PlayerController>().characterIdentity == expected
                            && oldPlayer.gameObject.destroyed && manager.playersClearedBeforeLoad
                            && manager.PrimaryPlayer.guns.Count == 1 && manager.PrimaryPlayer.guns[0] == 10,
                            "direct coordinated Foyer return rebuilds eligible local character " + label);
                        Check(GameStatsManager.Instance.SessionCharacter == expected && GameStatsManager.Instance.Session.kills == 0
                            && GameStatsManager.Instance.flagWrites == 0 && GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED) == unlocked
                            && !GameManager.IsGunslingerPast && !Instance.gunslingerRelayPending && !Instance.sessionStarted
                            && Instance.sessionEpoch == 0 && Instance.wireSessionId == wire && !Instance.coordinatedRestart
                            && manager.TargetQuickRestartLevel == 5 && Instance.foyerBroadcasts == (role == "host" ? 1 : 0),
                            "Foyer return clears relay without granting unlock or dropping connection " + label);
                        Instance.TickFoyerRestart();
                        Check(manager.loads == 1, "Foyer character return cannot replay pending relay " + label);
                    }
        }

        private static void TestPastGuardAndFailure()
        {
            Fresh("host", PlayableCharacters.Pilot, 0); Instance.coordinatedRestart = true;
            Check(PastSceneRestartPrefix(new QuickRestartOptions()) && Instance.restartOutcomes == 0,
                "coordinated Past restart skips old outcome publication");
            Instance.coordinatedRestart = false;
            Check(PastSceneRestartPrefix(new QuickRestartOptions()) && Instance.restartOutcomes == 1,
                "ordinary host Past restart still publishes outcome");
            Fresh("client", PlayableCharacters.Pilot, 0);
            Check(!PastSceneRestartPrefix(new QuickRestartOptions()), "uncoordinated client Past restart remains denied");
            Instance.coordinatedRestart = true;
            Check(PastSceneRestartPrefix(new QuickRestartOptions()), "coordinated client bypasses Past director suppression");
            Fresh("host", PlayableCharacters.Eevee, 0);
            GameManager.Instance.TargetQuickRestartLevel = 5; GameManager.Instance.throwOnLoad = true;
            new InfinilichDeathController().RunRelayProjection(); Instance.pendingBossFlagProgress.Clear();
            bool failed = false;
            try { Instance.TickFoyerRestart(); } catch (InvalidOperationException) { failed = true; }
            Check(failed && !Instance.coordinatedRestart && GameManager.Instance.TargetQuickRestartLevel == 5
                && !Instance.gunslingerRelayPending, "native loader exception releases coordinated scope and restores target");
        }

        public static int Main()
        {
            try
            {
                Fresh("host", PlayableCharacters.Eevee, 0);
                Instance.InstallRelayFixture(new Harmony("etgm.1054.gunslinger.relay"));
                TestRelay(); TestEligibilityAndFoyer(); TestFoyerCharacter(); TestPastGuardAndFailure();
                Console.WriteLine("GUNSLINGER_RELAY checks=" + checks + " failures=0 boundary=NATIVE_RELAY_PROJECTION_ENGINE_STANDINS");
                return 0;
            }
            catch (Exception error)
            { Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error); return error.Message.StartsWith("FAIL ") ? 1 : 2; }
        }
    }
}
