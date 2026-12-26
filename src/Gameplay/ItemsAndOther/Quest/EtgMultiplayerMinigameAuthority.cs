using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string MinigameInput = "etgm-minigame";
        private const int MinigameActionCount = 7;
        private readonly MinigameAuthorityState minigameAuthority = new MinigameAuthorityState();
        private sealed class MinigameRuntimeState
        {
            internal readonly List<byte> minigameConnected = new List<byte>();
            internal PunchoutController minigamePunchout;
            internal PunchoutAIActor minigameOpponent;
            internal dfLabel minigameResultLabel;
            internal float minigameResultTimer;
            internal byte minigameOpponentPhase;
            internal int minigameObservedPhase;
            internal uint minigameSequence;
            internal float minigameStateTimer;
            internal bool minigameTerminalSent;
            internal MinigameOutcome minigamePendingOutcome;
            internal byte minigameTerminalOutcome;
            internal byte minigameTerminalWinner;
            internal byte minigameTerminalKeys;
            internal int[] minigameTerminalRewards;
            internal bool minigameHooksInstalled;
            internal readonly List<tk2dSpriteCollectionData> minigameCollections =
                new List<tk2dSpriteCollectionData>();
            internal readonly Dictionary<uint, tk2dSpriteCollectionData> minigameCollectionMap =
                new Dictionary<uint, tk2dSpriteCollectionData>();
            internal float minigameCollectionRefresh;
            internal bool minigameSourceCollected;
            internal GameObject minigameSourcePrefab;
            internal readonly ParallelPunchoutState parallelPunchoutState = new ParallelPunchoutState();
            internal byte parallelPunchoutSessionCounter;
            internal byte parallelPunchoutStartFlags;
            internal float parallelPunchoutStartResendTimer;
            internal float parallelPunchoutSyncTimer;
            internal bool parallelPunchoutPitfallHeld;
            internal bool parallelPunchoutSpawningOutcome;
            internal bool parallelPunchoutPostFightSpawned;
            internal bool parallelPunchoutClientFinished;
            internal ParallelPunchoutReport parallelPunchoutClientFinalReport;
            internal byte parallelPunchoutSettledSessionId;
            internal bool parallelPunchoutHasLastTerminal;
            internal ParallelPunchoutTerminal parallelPunchoutLastTerminal;
            internal readonly float[] parallelPunchoutTerminalRetryAt = new float[MinigameAuthorityWire.MaxSlots];
            internal ParallelPunchoutStatus parallelPunchoutLastStatus;
            internal dfLabel parallelWaitingLabel;
        }

        private readonly MinigameRuntimeState minigameRuntime = new MinigameRuntimeState();
        private readonly bool[] minigamePressed = new bool[MinigameActionCount];
        private byte minigameActionSlot;
        private byte minigameActionRound;
        private sealed class PunchoutPart
        {
            public GameObject root;
            public tk2dSprite sprite;
            public tk2dSpriteAnimator spriteAnimator;
        }

        private sealed class PunchoutView
        {
            public PunchoutPart player = new PunchoutPart();
            public PunchoutPart opponent = new PunchoutPart();
            public GameObject arena;
            public bool hasAnchor;
            public Vector3 arenaAnchor;
            public Vector3 cameraCenter;
            public bool cameraOwned;
            public bool uiHidden;
            public dfPanel hud;
            public dfSprite playerHealth;
            public dfSprite ratHealth;
            public dfSprite playerPortrait;
            public dfSprite ratPortrait;
            public dfLabel timer;
            public dfLabel phase;
            public dfLabel stars;
            public dfLabel role;
        }

        private PunchoutView minigameView;

        private bool parallelPunchoutMode = true;
        private PunchoutController parallelPunchoutLocal;
        private MinigameOutcome parallelPunchoutPendingOutcome;
        private byte parallelPunchoutActiveSessionId;
        private static readonly MethodInfo PunchoutTeardownMethod =
            AccessTools.Method(typeof(PunchoutController), "TeardownPunchout");
        private const float ParallelPunchoutMaxTotalSeconds = 180f;
        private const float ParallelPunchoutMaxWaitAfterFirstSeconds = 135f;

        private void InstallMinigameAuthorityHooks(Harmony harmony)
        {
            if (minigameRuntime.minigameHooksInstalled) return;
            MethodInfo init = AccessTools.Method(typeof(PunchoutController), "Init");
            MethodInfo pressed = typeof(PunchoutPlayerController).GetMethod("WasPressedRaw",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo winFade = AccessTools.Method(typeof(PunchoutController), "DoWinFade");
            MethodInfo loseFade = AccessTools.Method(typeof(PunchoutController), "DoLoseFade");
            MethodInfo bombFade = AccessTools.Method(typeof(PunchoutController), "DoBombFade");
            MethodInfo teardown = AccessTools.Method(typeof(PunchoutController), "TeardownPunchout");
            if (init == null || pressed == null || winFade == null || loseFade == null
                || bombFade == null || teardown == null)
                throw new MissingMemberException("minigame authority hooks");
            harmony.Patch(init, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutInitPostfix")));
            harmony.Patch(pressed, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutInputPostfix")));
            harmony.Patch(winFade, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutWinPostfix")));
            harmony.Patch(loseFade, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutLosePostfix")));
            harmony.Patch(bombFade, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutEscapePostfix")));
            harmony.Patch(teardown,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutTeardownPrefix")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutTeardownPostfix")));
            MethodInfo placeNpc = AccessTools.Method(typeof(PunchoutController), "PlaceNPC");
            if (placeNpc != null)
                harmony.Patch(placeNpc, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutPlaceNpcPrefix")));
            MethodInfo placeNote = AccessTools.Method(typeof(PunchoutController), "PlaceNote");
            if (placeNote != null)
                harmony.Patch(placeNote, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutPlaceNotePrefix")));
            minigameRuntime.minigameHooksInstalled = true;
            // Optional diagnostics must never break the native minigame hooks.
            try
            {
                InstallPunchoutTraceHooks(harmony);
                punchoutTraceHooksInstalled = true;
            }
            catch (Exception ex)
            {
                WriteFileLog("PUNCHOUT-LOCAL hooks unavailable: " + ex.Message, false);
            }
        }

        public bool IsParallelPunchoutActive()
        {
            return parallelPunchoutActiveSessionId != 0
                || minigameRuntime.parallelPunchoutState.IsActive
                || parallelPunchoutLocal != null
                || minigameRuntime.parallelPunchoutClientFinished;
        }

        public bool IsParallelPunchoutPitfallHeld()
        {
            return minigameRuntime.parallelPunchoutPitfallHeld;
        }

        private byte[] ConnectedMinigameSlots()
        {
            minigameRuntime.minigameConnected.Clear();
            for (byte slot = 0; slot <= MaxPeers; slot++)
                if (CoopSlotConnected(slot)) minigameRuntime.minigameConnected.Add(slot);
            return minigameRuntime.minigameConnected.ToArray();
        }

        public static void MinigamePunchoutInitPostfix(PunchoutController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.HandlePunchoutInit(__instance);
        }

        private void HandlePunchoutInit(PunchoutController instance)
        {
            if (IsClient || !hosting || !sessionStarted || instance == null) return;
            if (parallelPunchoutMode)
            {
                if (ReferenceEquals(instance, parallelPunchoutLocal)) return;
                StartHostParallelPunchout(instance);
                return;
            }
            byte[] connected = ConnectedMinigameSlots();
            if (connected.Length == 0
                || !minigameAuthority.BeginPunchout(connected, connected.Length, connected[0])) return;
            minigameRuntime.minigamePunchout = instance;
            minigameRuntime.minigameOpponent = instance.Opponent;
            minigameRuntime.minigameObservedPhase = minigameRuntime.minigameOpponent == null ? -1 : minigameRuntime.minigameOpponent.Phase;
            minigameRuntime.minigameOpponentPhase = (byte)(minigameRuntime.minigameObservedPhase + 1);
            minigameAuthority.ApplyPhase(minigameRuntime.minigameOpponentPhase);
            minigameRuntime.minigameTerminalSent = false;
            minigameRuntime.minigamePendingOutcome = MinigameOutcome.None;
            minigameRuntime.minigameStateTimer = 0f;
            BroadcastMinigameState(true);
        }

        public static void MinigamePunchoutInputPostfix(PunchoutPlayerController __instance,
            object[] __args, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            if (plugin.parallelPunchoutMode || plugin.parallelPunchoutLocal != null)
            {
                LocalPunchoutTrace trace = plugin.localPunchoutTrace;
                if (trace != null && trace.game != null && ReferenceEquals(__instance, trace.game.Player))
                {
                    trace.EnsureFrame();
                    trace.polls++;
                    if (__result && __args != null && __args.Length > 0 && __args[0] != null)
                    {
                        int index = Convert.ToInt32(__args[0]);
                        if (index >= 0 && index < MinigameActionCount) trace.raw |= 1 << index;
                    }
                }
                return;
            }
            if (plugin.minigameAuthority.Kind != MinigameKind.Punchout) return;
            int action = __args != null && __args.Length > 0 ? Convert.ToInt32(__args[0]) : -1;
            if (action < 0 || action >= MinigameActionCount) return;
            bool pressed = false;
            if (plugin.minigameAuthority.IsController((byte)plugin.mySlot))
                pressed = __result;
            else if (plugin.minigameAuthority.IsController(plugin.minigameActionSlot)
                && plugin.minigameActionRound == plugin.minigameAuthority.Round)
            {
                pressed = plugin.minigamePressed[action];
                if (pressed) plugin.minigamePressed[action] = false;
            }
            __result = pressed;
        }

        private void HandlePunchoutPhase(PunchoutAIActor opponent)
        {
            if (IsClient || !hosting || opponent == null || opponent != minigameRuntime.minigameOpponent
                || minigameAuthority.Kind != MinigameKind.Punchout) return;
            if (opponent.Phase <= minigameRuntime.minigameObservedPhase) return;
            byte[] connected = ConnectedMinigameSlots();
            if (connected.Length == 0) return;
            if (!minigameAuthority.AdvanceController(connected, connected.Length,
                (byte)(opponent.Phase + 1))) return;
            minigameRuntime.minigameObservedPhase = opponent.Phase;
            minigameRuntime.minigameOpponentPhase = minigameAuthority.Phase;
            ClearMinigamePressed();
            minigameActionRound = minigameAuthority.Round;
            BroadcastMinigameState(true);
        }

        public static void MinigamePunchoutWinPostfix(PunchoutController __instance)
        {
            MinigameTerminalPending(MinigameOutcome.PunchoutWin, __instance);
        }

        public static void MinigamePunchoutLosePostfix(PunchoutController __instance)
        {
            MinigameTerminalPending(MinigameOutcome.PunchoutLose, __instance);
        }

        public static void MinigamePunchoutEscapePostfix(PunchoutController __instance)
        {
            MinigameTerminalPending(MinigameOutcome.PunchoutEscape, __instance);
        }

        private static void MinigameTerminalPending(MinigameOutcome outcome, PunchoutController instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (plugin.parallelPunchoutLocal != null && ReferenceEquals(plugin.parallelPunchoutLocal, instance))
            {
                if (plugin.parallelPunchoutPendingOutcome == MinigameOutcome.None)
                    plugin.parallelPunchoutPendingOutcome = outcome;
                return;
            }
            if (plugin.IsClient || !plugin.minigameAuthority.IsActive
                || plugin.minigameAuthority.Kind != MinigameKind.Punchout) return;
            if (plugin.minigameRuntime.minigamePunchout == null) plugin.minigameRuntime.minigamePunchout = instance;
            if (plugin.minigameRuntime.minigamePunchout != instance) return;
            if (plugin.minigameRuntime.minigamePendingOutcome == MinigameOutcome.None)
                plugin.minigameRuntime.minigamePendingOutcome = outcome;
        }

        public static bool MinigamePunchoutPlaceNpcPrefix(PunchoutController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.minigameRuntime.parallelPunchoutSpawningOutcome) return true;
            if (plugin.IsParallelPunchoutActive() && (__instance == null || ReferenceEquals(__instance, plugin.parallelPunchoutLocal)))
                return false;
            return true;
        }

        public static bool MinigamePunchoutPlaceNotePrefix(PunchoutController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.minigameRuntime.parallelPunchoutSpawningOutcome) return true;
            if (plugin.IsParallelPunchoutActive() && (__instance == null || ReferenceEquals(__instance, plugin.parallelPunchoutLocal)))
                return false;
            return true;
        }

        public static void MinigamePunchoutTeardownPrefix(PunchoutController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (plugin.parallelPunchoutLocal != null && ReferenceEquals(plugin.parallelPunchoutLocal, __instance))
                plugin.CaptureParallelLocalTeardown(__instance);
        }

        public static void MinigamePunchoutTeardownPostfix(PunchoutController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.parallelPunchoutLocal != null
                && ReferenceEquals(plugin.parallelPunchoutLocal, __instance))
            {
                plugin.parallelPunchoutLocal = null;
                if (!plugin.IsClient && plugin.hosting && plugin.minigameRuntime.parallelPunchoutState.AllDone)
                    plugin.SettleHostParallelPunchout();
                return;
            }
            MinigameTerminal(__instance);
        }

        private static void MinigameTerminal(PunchoutController instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient
                || !plugin.minigameAuthority.IsActive
                || plugin.minigameAuthority.Kind != MinigameKind.Punchout) return;
            if (plugin.minigameRuntime.minigamePunchout == null) plugin.minigameRuntime.minigamePunchout = instance;
            if (plugin.minigameRuntime.minigamePunchout != instance) return;
            plugin.CapturePunchoutTerminal(plugin.minigameRuntime.minigamePendingOutcome);
        }

        private void CapturePunchoutTerminal(MinigameOutcome outcome)
        {
            if (minigameRuntime.minigameTerminalSent) return;
            if (outcome == MinigameOutcome.None) outcome = MinigameOutcome.Aborted;
            byte winner = outcome == MinigameOutcome.PunchoutWin
                ? minigameAuthority.ControllerSlot : (byte)255;
            int[] rewards = null;
            byte keys = 0;
            if (minigameRuntime.minigamePunchout != null && minigameRuntime.minigamePunchout.Opponent != null)
            {
                keys = (byte)Math.Min(255, Math.Max(0, minigameRuntime.minigamePunchout.Opponent.NumKeysDropped));
                rewards = CopyPunchoutRewards(minigameRuntime.minigamePunchout.Opponent.DroppedRewardIds, 4, true);
            }
            minigameRuntime.minigameTerminalSent = true;
            byte[] packet = MinigameAuthorityWire.BuildTerminal(++minigameRuntime.minigameSequence, ProtocolRevision,
                MinigameKind.Punchout, outcome, winner, minigameAuthority.ControllerSlot,
                minigameAuthority.SpectatorMask, keys, rewards);
            BroadcastWorldPacket(packet);
            minigameRuntime.minigamePunchout = null;
            minigameRuntime.minigameOpponent = null;
            minigameRuntime.minigamePendingOutcome = MinigameOutcome.None;
            ClearMinigamePressed();
            minigameRuntime.minigameStateTimer = 0f;
            minigameAuthority.Clear();
            DestroyPunchoutView();
            UnlockMinigamePlayers();
        }

        private void SendMinigameActions()
        {
            if (!IsClient || mySlot <= 0 || minigameAuthority.Kind != MinigameKind.Punchout
                || !minigameAuthority.IsController(mySlot)) return;
            BraveInput input;
            if (!TryGetBraveInput(0, out input)) return;
            GungeonActions actions = input.ActiveActions;
            if (actions == null) return;
            byte mask = 0;
            if (actions.PunchoutDodgeLeft.WasPressed) mask |= 1 << 0;
            if (actions.PunchoutDodgeRight.WasPressed) mask |= 1 << 1;
            if (actions.PunchoutBlock.WasPressed) mask |= 1 << 2;
            if (actions.PunchoutDuck.WasPressed) mask |= 1 << 3;
            if (actions.PunchoutPunchLeft.WasPressed) mask |= 1 << 4;
            if (actions.PunchoutPunchRight.WasPressed) mask |= 1 << 5;
            if (actions.PunchoutSuper.WasPressed) mask |= 1 << 6;
            if (mask == 0) return;
            SendWorldPacket(MinigameAuthorityWire.BuildAction(++minigameRuntime.minigameSequence, ProtocolRevision,
                MinigameKind.Punchout, mySlot, mask, minigameAuthority.Round), manualPeer);
        }

        public void TickMinigameAuthority(float dt)
        {
            if (minigameRuntime.minigameResultLabel != null)
            {
                minigameRuntime.minigameResultTimer -= dt;
                if (minigameRuntime.minigameResultTimer <= 0f) ClearMinigameResult();
            }
            if (!sessionStarted) return;
            if (parallelPunchoutMode || IsParallelPunchoutActive())
            {
                TickParallelPunchout(dt);
                if (!minigameAuthority.IsActive) return;
            }
            if (!minigameAuthority.IsActive) return;
            SendMinigameActions();
            if (IsClient) return;
            if (!hosting || minigameRuntime.minigamePunchout == null)
            {
                if (!minigameRuntime.minigameTerminalSent)
                    BroadcastWorldPacket(MinigameAuthorityWire.BuildTerminal(++minigameRuntime.minigameSequence,
                        ProtocolRevision, MinigameKind.Punchout, MinigameOutcome.Aborted,
                        255, minigameAuthority.ControllerSlot, minigameAuthority.SpectatorMask, 0, null));
                ClearMinigameAuthority(true);
                return;
            }
            if (minigameRuntime.minigameOpponent != null && minigameRuntime.minigameOpponent.Phase != minigameRuntime.minigameObservedPhase)
                HandlePunchoutPhase(minigameRuntime.minigameOpponent);
            if (minigameAuthority.Kind == MinigameKind.Punchout
                && !CoopSlotConnected(minigameAuthority.ControllerSlot))
            {
                byte[] connected = ConnectedMinigameSlots();
                if (connected.Length == 0)
                {
                    BroadcastWorldPacket(MinigameAuthorityWire.BuildTerminal(++minigameRuntime.minigameSequence,
                        ProtocolRevision, MinigameKind.Punchout, MinigameOutcome.Aborted,
                        255, minigameAuthority.ControllerSlot, minigameAuthority.SpectatorMask, 0, null));
                    ClearMinigameAuthority(true);
                    return;
                }
                if (!minigameAuthority.IsController(connected[0]))
                {
                    ClearMinigamePressed();
                    minigameAuthority.AdvanceTo(connected[0]);
                    minigameActionRound = minigameAuthority.Round;
                    RebuildMinigameSpectatorMask(connected);
                    BroadcastMinigameState(true);
                }
            }
            minigameRuntime.minigameStateTimer -= dt;
            if (minigameRuntime.minigameStateTimer > 0f) return;
            minigameRuntime.minigameStateTimer = 0.033f;
            BroadcastMinigameState(false);
        }

        private void BroadcastMinigameState()
        {
            BroadcastMinigameState(false);
        }

        private void BroadcastMinigameState(bool force)
        {
            if (!sessionStarted || !minigameAuthority.IsActive) return;
            MinigamePunchoutSnapshot snapshot = SamplePunchoutSnapshot();
            if (!force && (snapshot.Player.Collection == 0 || snapshot.Opponent.Collection == 0)) return;
            float playerHealth = snapshot.PlayerHealth;
            float opponentHealth = snapshot.OpponentHealth;
            float timer = snapshot.Timer;
            byte roomX = 0, roomY = 0;
            ushort width = 0, height = 0;
            if (minigameRuntime.minigamePunchout != null && minigameRuntime.minigamePunchout.Player != null)
            {
                RoomHandler room = minigameRuntime.minigamePunchout.Player.transform.position.GetAbsoluteRoom();
                if (room != null)
                {
                    roomX = (byte)(room.area.basePosition.x & 0xFF);
                    roomY = (byte)(room.area.basePosition.y & 0xFF);
                    width = (ushort)Math.Max(0, room.area.dimensions.x);
                    height = (ushort)Math.Max(0, room.area.dimensions.y);
                }
            }
            BroadcastWorldPacket(MinigameAuthorityWire.BuildState(++minigameRuntime.minigameSequence, ProtocolRevision,
                minigameAuthority.Kind, minigameAuthority.Phase, minigameAuthority.ControllerSlot,
                minigameAuthority.SpectatorMask, minigameAuthority.Round, minigameAuthority.ConnectedMask,
                roomX, roomY, width, height, playerHealth, opponentHealth, timer, snapshot));
        }

        private MinigamePunchoutSnapshot SamplePunchoutSnapshot()
        {
            MinigamePunchoutSnapshot snapshot = new MinigamePunchoutSnapshot();
            if (minigameRuntime.minigamePunchout == null) return snapshot;
            snapshot.Player = SamplePunchoutPart(minigameRuntime.minigamePunchout.Player);
            snapshot.Opponent = SamplePunchoutPart(minigameRuntime.minigamePunchout.Opponent);
            if (minigameRuntime.minigamePunchout.Player != null)
            {
                PunchoutPlayerController player = minigameRuntime.minigamePunchout.Player;
                snapshot.PlayerId = (byte)Math.Max(0, Math.Min(255, player.PlayerID));
                snapshot.PlayerStars = (byte)Math.Max(0, Math.Min(3, player.Stars));
                snapshot.PlayerVisible = player.gameObject.activeInHierarchy ? (byte)1 : (byte)0;
                snapshot.PlayerHealth = player.Health;
            }
            if (minigameRuntime.minigamePunchout.Opponent != null)
            {
                snapshot.OpponentPhase = (byte)Math.Max(0, Math.Min(255, minigameRuntime.minigamePunchout.Opponent.Phase));
                snapshot.OpponentVisible = minigameRuntime.minigamePunchout.Opponent.gameObject.activeInHierarchy ? (byte)1 : (byte)0;
                snapshot.OpponentHealth = minigameRuntime.minigamePunchout.Opponent.Health;
            }
            snapshot.Timer = minigameRuntime.minigamePunchout.Timer;
            int seconds = Math.Max(0, (int)Math.Ceiling(minigameRuntime.minigamePunchout.Timer));
            int minutes = seconds / 60;
            seconds -= minutes * 60;
            snapshot.TimerMinuteTens = (byte)((minutes / 10) % 10);
            snapshot.TimerMinuteOnes = (byte)(minutes % 10);
            snapshot.TimerSecondTens = (byte)((seconds / 10) % 10);
            snapshot.TimerSecondOnes = (byte)(seconds % 10);
            snapshot.HideUi = Math.Max(0f, Math.Min(1f, minigameRuntime.minigamePunchout.HideUiAmount));
            snapshot.HideControls = Math.Max(0f, Math.Min(1f, minigameRuntime.minigamePunchout.HideControlsUiAmount));
            snapshot.HudVisible = snapshot.HideUi < 0.99f ? (byte)1 : (byte)0;
            return snapshot;
        }

        private static MinigamePunchoutPart SamplePunchoutPart(PunchoutGameActor actor)
        {
            MinigamePunchoutPart part = new MinigamePunchoutPart();
            if (actor == null || actor.sprite == null || actor.sprite.Collection == null
                || actor.sprite.renderer == null || actor.sprite.spriteId < 0) return part;
            tk2dBaseSprite sprite = actor.sprite;
            part.Collection = BossChildrenWire.Key(sprite.Collection.name);
            part.Sprite = (ushort)Math.Min(ushort.MaxValue, sprite.spriteId);
            part.Flags = (byte)((sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? 1 : 0)
                | (sprite.FlipX ? 2 : 0) | (sprite.FlipY ? 4 : 0));
            Vector3 position = sprite.transform.position;
            Vector3 scale = sprite.transform.lossyScale;
            part.X = position.x;
            part.Y = position.y;
            part.Z = position.z;
            part.Angle = sprite.transform.eulerAngles.z;
            part.ScaleX = scale.x;
            part.ScaleY = scale.y;
            part.Height = sprite.HeightOffGround;
            part.ClipTime = actor.spriteAnimator != null
                ? Math.Max(0f, actor.spriteAnimator.clipTime) : 0f;
            return part;
        }

        public void HandleMinigameAuthority(byte[] data)
        {
            if (!IsClient || !MinigameAuthorityWire.Valid(data, ProtocolRevision)) return;
            byte frame = data[13];
            if (frame == (byte)MinigameFrame.ParallelStart)
            {
                HandleParallelPunchoutStart(data);
                return;
            }
            if (frame == (byte)MinigameFrame.ParallelStatus)
            {
                HandleParallelPunchoutStatus(data);
                return;
            }
            if (frame == (byte)MinigameFrame.ParallelTerminal)
            {
                HandleParallelPunchoutTerminal(data);
                return;
            }
            if (frame == (byte)MinigameFrame.State)
            {
                ClearMinigameResult();
                ApplyMinigameState(data);
                ApplyPunchoutSnapshot(data);
            }
            else if (frame == (byte)MinigameFrame.Terminal)
            {
                int[] rewards = MinigameAuthorityWire.ReadRewards(data, data[21]);
                if (!TryLocalizePunchoutRewards(rewards)) return;
                minigameRuntime.minigameTerminalOutcome = data[16];
                minigameRuntime.minigameTerminalWinner = data[17];
                minigameRuntime.minigameTerminalKeys = data[20];
                minigameRuntime.minigameTerminalRewards = rewards;
                LogBoth("MINIGAME-TERMINAL outcome=" + minigameRuntime.minigameTerminalOutcome
                    + " winnerSlot=" + minigameRuntime.minigameTerminalWinner + " keys=" + minigameRuntime.minigameTerminalKeys
                    + " rewards=" + (minigameRuntime.minigameTerminalRewards == null ? 0 : minigameRuntime.minigameTerminalRewards.Length));
                if (data[12] == (byte)MinigameKind.Punchout
                    && minigameRuntime.minigameTerminalOutcome != (byte)MinigameOutcome.Aborted
                    && minigameRuntime.minigameTerminalOutcome != (byte)MinigameOutcome.None)
                {
                    if (GameStatsManager.HasInstance)
                    {
                        GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_BOXING_GLOVE, true);
                        if (minigameRuntime.minigameTerminalOutcome == (byte)MinigameOutcome.PunchoutWin)
                            GameStatsManager.Instance.SetFlag(GungeonFlags.RESOURCEFUL_RAT_PUNCHOUT_BEATEN, true);
                    }
                    if (minigameRuntime.minigameTerminalOutcome == (byte)MinigameOutcome.PunchoutWin)
                        PickupObject.RatBeatenAtPunchout = true;
                }
                ClearMinigameAuthority(false);
                ShowMinigameResult();
            }
        }

        public void HandleMinigameAction(byte[] data, int assignedSlot)
        {
            if (!hosting || !MinigameAuthorityWire.Valid(data, ProtocolRevision)) return;
            if (data[13] == (byte)MinigameFrame.ParallelReport)
            {
                if (data[17] != assignedSlot) return;
                ParallelPunchoutReport report = MinigameAuthorityWire.ReadParallelReport(data);
                if (!minigameRuntime.parallelPunchoutState.IsActive)
                {
                    if (!sessionStarted || assignedSlot <= 0 || !minigameRuntime.parallelPunchoutHasLastTerminal
                        || report.SessionId != minigameRuntime.parallelPunchoutLastTerminal.SessionId
                        || (minigameRuntime.parallelPunchoutLastTerminal.ParticipantsMask & (1 << assignedSlot)) == 0
                        || Time.unscaledTime < minigameRuntime.parallelPunchoutTerminalRetryAt[assignedSlot]
                        || !TryLocalizePunchoutRewards(report.Rewards)) return;
                    foreach (Peer peer in peers.Values)
                        if (peer.assignedSlot == assignedSlot && !peer.transportRecoveryPending)
                        {
                            minigameRuntime.parallelPunchoutTerminalRetryAt[assignedSlot] = Time.unscaledTime + 0.5f;
                            SendWorldPacket(MinigameAuthorityWire.BuildParallelTerminal(++minigameRuntime.minigameSequence,
                                ProtocolRevision, minigameRuntime.parallelPunchoutLastTerminal), peer.handle);
                            break;
                        }
                    return;
                }
                if (!TryLocalizePunchoutRewards(report.Rewards)) return;
                bool finished = (report.Flags & MinigameAuthorityWire.ReportFlagFinished) != 0;
                bool skipped = (report.Flags & MinigameAuthorityWire.ReportFlagSkipped) != 0;
                if (minigameRuntime.parallelPunchoutState.ApplyReport(report.Slot, report.SessionId, finished, skipped,
                    report.Outcome, report.Phase, report.HealthPct, report.KeysDropped, report.Rewards))
                {
                    BroadcastParallelPunchoutStatus();
                    if (minigameRuntime.parallelPunchoutState.AllDone) SettleHostParallelPunchout();
                }
                return;
            }
            if (data[13] != (byte)MinigameFrame.Action
                || data[16] != assignedSlot
                || !minigameAuthority.AcceptAction(data[16], data[17], data[18])) return;
            minigameActionSlot = data[16];
            byte mask = data[17];
            for (int index = 0; index < MinigameActionCount; index++)
                if ((mask & (1 << index)) != 0) minigamePressed[index] = true;
            minigameActionRound = data[18];
        }

        private void ApplyMinigameState(byte[] data)
        {
            minigameAuthority.Apply((MinigameKind)data[12], data[16], data[17], data[18],
                data[21], data[6]);
            LockMinigameLocalPlayer();
        }

        private void ApplyPunchoutSnapshot(byte[] data)
        {
            if (data[12] != (byte)MinigameKind.Punchout) { DestroyPunchoutView(); return; }
            MinigamePunchoutSnapshot snapshot = MinigameAuthorityWire.ReadSnapshot(data);
            if (minigameView == null)
                minigameView = new PunchoutView();
            if (snapshot.PlayerVisible == 0 && snapshot.OpponentVisible == 0)
            {
                if (minigameView.player.sprite != null)
                    minigameView.player.sprite.renderer.enabled = false;
                if (minigameView.opponent.sprite != null)
                    minigameView.opponent.sprite.renderer.enabled = false;
                if (minigameView.arena != null)
                    minigameView.arena.SetActive(false);
                HideMinigameHud();
                return;
            }
            if (minigameView.player.sprite != null)
                minigameView.player.sprite.renderer.enabled = false;
            if (minigameView.opponent.sprite != null)
                minigameView.opponent.sprite.renderer.enabled = false;
            if (minigameView.player.root != null)
            {
                minigameView.player.root.SetActive(true);
                minigameView.player.root.transform.position = new Vector3(
                    snapshot.Player.X, snapshot.Player.Y, snapshot.Player.Z);
                minigameView.player.root.SetActive(snapshot.PlayerVisible != 0);
            }
            if (minigameView.opponent.root != null)
            {
                minigameView.opponent.root.SetActive(true);
                minigameView.opponent.root.transform.position = new Vector3(
                    snapshot.Opponent.X, snapshot.Opponent.Y, snapshot.Opponent.Z);
                minigameView.opponent.root.SetActive(snapshot.OpponentVisible != 0);
            }
            ResolveMinigamePart(ref minigameView.player, snapshot.Player, "EtgmPunchoutPlayer");
            ResolveMinigamePart(ref minigameView.opponent, snapshot.Opponent, "EtgmPunchoutOpponent");
            ApplyPunchoutArenaAndCamera(snapshot);
            ApplyPunchoutHud(snapshot);
        }

        private void ApplyPunchoutArenaAndCamera(MinigamePunchoutSnapshot snapshot)
        {
            if (minigameView == null) return;
            PunchoutController source = PunchoutSource();
            Vector3 oppPos = new Vector3(snapshot.Opponent.X, snapshot.Opponent.Y, snapshot.Opponent.Z);
            Vector3 playerPos = new Vector3(snapshot.Player.X, snapshot.Player.Y, snapshot.Player.Z);
            Vector3 spriteAnchor = snapshot.OpponentVisible != 0 ? oppPos : playerPos;
            Vector3 estimatedRoot = spriteAnchor - new Vector3(15f, 8.125f, 0f);
            Vector3 arenaCenter = (snapshot.PlayerVisible != 0 && snapshot.OpponentVisible != 0)
                ? new Vector3((playerPos.x + oppPos.x) * 0.5f, (playerPos.y + oppPos.y) * 0.5f, 0f)
                : spriteAnchor;
            Transform arenaSource = null;
            if (source != null)
            {
                Transform oppSource = source.Opponent == null ? null
                    : (source.Opponent.sprite != null ? source.Opponent.sprite.transform : source.Opponent.transform);
                Transform playerSource = source.Player == null ? null
                    : (source.Player.sprite != null ? source.Player.sprite.transform : source.Player.transform);
                Transform anchorSource = snapshot.OpponentVisible != 0
                    ? (oppSource ?? playerSource) : (playerSource ?? oppSource);
                if (anchorSource != null)
                    estimatedRoot = spriteAnchor - (anchorSource.position - source.transform.position);
                arenaCenter = estimatedRoot + new Vector3(15f, 8.125f, 0f);
                arenaSource = source.transform.Find("arena");
            }
            if (arenaSource != null && minigameView.arena == null)
            {
                GameObject arena = UnityEngine.Object.Instantiate(arenaSource.gameObject);
                arena.name = "EtgmPunchoutArena";
                arena.SetActive(true);
                StripNonVisualArenaComponents(arena);
                tk2dBaseSprite[] arenaSprites = arena.GetComponentsInChildren<tk2dBaseSprite>(true);
                for (int index = 0; index < arenaSprites.Length; index++)
                    if (arenaSprites[index] != null) arenaSprites[index].UpdateZDepth();
                minigameView.arena = arena;
                minigameView.hasAnchor = false;
            }
            if (!minigameView.hasAnchor || (spriteAnchor - minigameView.arenaAnchor).sqrMagnitude > 25f
                || (source == null && minigameView.arena == null))
            {
                minigameView.hasAnchor = true;
                minigameView.arenaAnchor = spriteAnchor;
                minigameView.cameraCenter = arenaCenter;
                if (minigameView.arena != null && arenaSource != null)
                    minigameView.arena.transform.position = estimatedRoot
                        + (arenaSource.position - source.transform.position);
            }
            if (minigameView.arena != null) minigameView.arena.SetActive(true);
            SetPunchoutClientUiHidden(true);
            CameraController camera = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.MainCameraController : null;
            if (camera != null)
            {
                camera.OverridePosition = minigameView.cameraCenter;
                if (!minigameView.cameraOwned)
                {
                    camera.SetManualControl(true, false);
                    camera.LockToRoom = true;
                    ApplyZoomLeaseRelative(ZoomLeaseMinigame, camera, 1.6f, 1.6f, true, true);
                    minigameView.cameraOwned = true;
                }
            }
        }

        private static void StripNonVisualArenaComponents(GameObject arena)
        {
            if (arena == null) return;
            Component[] components = arena.GetComponentsInChildren<Component>(true);
            for (int index = 0; index < components.Length; index++)
            {
                Component component = components[index];
                if (component == null || component is Transform || component is Renderer
                    || component is tk2dBaseSprite || component is tk2dSpriteAnimator) continue;
                string typeName = component.GetType().Name;
                if (component is PunchoutController || component is PunchoutGameActor
                    || typeName.Contains("Collider") || typeName.Contains("Rigidbody")
                    || typeName.Contains("SpeculativeRigidbody") || typeName.Contains("Audio")
                    || typeName.Contains("Punchout") || typeName.Contains("AIActor")
                    || typeName.Contains("AIAnimator"))
                    UnityEngine.Object.Destroy(component);
            }
        }

        private void SetPunchoutClientUiHidden(bool hidden)
        {
            if (minigameView == null) return;
            if (hidden)
            {
                if (minigameView.uiHidden) return;
                if (Minimap.HasInstance && Minimap.Instance != null)
                    Minimap.Instance.TemporarilyPreventMinimap = true;
                if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
                {
                    GameUIRoot.Instance.HideCoreUI("etgm-punchout");
                    GameUIRoot.Instance.ToggleLowerPanels(false, false, string.Empty);
                }
                minigameView.uiHidden = true;
                return;
            }
            if (!minigameView.uiHidden) return;
            minigameView.uiHidden = false;
            if (Minimap.HasInstance && Minimap.Instance != null)
                Minimap.Instance.TemporarilyPreventMinimap = false;
            if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
            {
                GameUIRoot.Instance.ShowCoreUI("etgm-punchout");
                GameUIRoot.Instance.ShowCoreUI(string.Empty);
                GameUIRoot.Instance.ToggleLowerPanels(true, false, string.Empty);
            }
        }

        private void ReleasePunchoutCamera()
        {
            if (minigameView == null || !minigameView.cameraOwned) return;
            minigameView.cameraOwned = false;
            CameraController camera = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.MainCameraController : null;
            if (camera != null)
            {
                camera.SetManualControl(false, false);
                camera.LockToRoom = false;
            }
            ReleaseZoomLease(ZoomLeaseMinigame, camera, true, false);
        }

        private void ResolveMinigamePart(ref PunchoutPart view, MinigamePunchoutPart part, string name)
        {
            if (part.Collection == 0) return;
            tk2dSpriteCollectionData collection = ResolveMinigameCollection(part.Collection);
            if (collection == null || collection.spriteDefinitions == null
                || part.Sprite >= collection.spriteDefinitions.Length) return;
            if (view.sprite == null)
            {
                GameObject go = new GameObject(name);
                view.root = go;
                view.sprite = tk2dSprite.AddComponent(go, collection, part.Sprite);
                view.spriteAnimator = go.AddComponent<tk2dSpriteAnimator>();
                view.spriteAnimator.enabled = false;
            }
            ApplyPunchoutPart(ref view, part, collection);
        }

        private static void ApplyPunchoutPart(ref PunchoutPart view, MinigamePunchoutPart part,
            tk2dSpriteCollectionData collection)
        {
            if (view == null || view.sprite == null || collection == null) return;
            if (view.sprite.Collection != collection || view.sprite.spriteId != part.Sprite)
                view.sprite.SetSprite(collection, part.Sprite);
            else view.sprite.SetSprite(part.Sprite);
            view.sprite.renderer.enabled = (part.Flags & 1) != 0;
            view.sprite.FlipX = (part.Flags & 2) != 0;
            view.sprite.FlipY = (part.Flags & 4) != 0;
            view.sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
            view.sprite.transform.rotation = Quaternion.Euler(0f, 0f, part.Angle);
            view.sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1f);
            view.sprite.HeightOffGround = part.Height;
            view.sprite.UpdateZDepth();
            if (view.spriteAnimator != null)
                view.spriteAnimator.clipTime = Math.Max(0f, part.ClipTime);
        }

        private tk2dSpriteCollectionData LookupCachedMinigameCollection(uint key)
        {
            tk2dSpriteCollectionData cached;
            if (minigameRuntime.minigameCollectionMap.TryGetValue(key, out cached) && cached != null)
                return cached;
            for (int index = 0; index < minigameRuntime.minigameCollections.Count; index++)
            {
                tk2dSpriteCollectionData candidate = minigameRuntime.minigameCollections[index];
                if (candidate == null || string.IsNullOrEmpty(candidate.name)) continue;
                uint candidateKey = BossChildrenWire.Key(candidate.name);
                if (!minigameRuntime.minigameCollectionMap.ContainsKey(candidateKey))
                    minigameRuntime.minigameCollectionMap[candidateKey] = candidate;
                if (candidateKey == key) return candidate;
            }
            return null;
        }

        private void CacheMinigameCollection(tk2dSpriteCollectionData collection)
        {
            if (collection == null || string.IsNullOrEmpty(collection.name)) return;
            uint key = BossChildrenWire.Key(collection.name);
            if (minigameRuntime.minigameCollectionMap.ContainsKey(key) && minigameRuntime.minigameCollectionMap[key] != null) return;
            minigameRuntime.minigameCollectionMap[key] = collection;
            minigameRuntime.minigameCollections.Add(collection);
        }

        private tk2dSpriteCollectionData ResolveMinigameCollection(uint key)
        {
            if (key == 0) return null;
            tk2dSpriteCollectionData found = LookupCachedMinigameCollection(key);
            if (found != null) return found;
            CollectMinigameSourceCollections();
            found = LookupCachedMinigameCollection(key);
            if (found != null) return found;
            if (Time.unscaledTime < minigameRuntime.minigameCollectionRefresh) return null;
            minigameRuntime.minigameCollectionRefresh = Time.unscaledTime + 1f;
            UnityEngine.Object[] loaded = Resources.FindObjectsOfTypeAll(typeof(tk2dSpriteCollectionData));
            for (int index = 0; index < loaded.Length; index++)
            {
                tk2dSpriteCollectionData collection = loaded[index] as tk2dSpriteCollectionData;
                if (collection != null && collection.spriteDefinitions != null
                    && !string.IsNullOrEmpty(collection.name))
                    CacheMinigameCollection(collection);
            }
            return LookupCachedMinigameCollection(key);
        }

        private void CollectMinigameSourceCollections()
        {
            GameObject prefab = minigameRuntime.minigameSourcePrefab;
            if (prefab == null)
            {
                AIActor rat = EnemyDatabase.GetOrLoadByGuid("4d164ba3f62648809a4a82c90fc22cae");
                MetalGearRatDeathController death = rat == null
                    ? null : rat.GetComponent<MetalGearRatDeathController>();
                if (death != null) minigameRuntime.minigameSourcePrefab = death.PunchoutMinigamePrefab;
                prefab = minigameRuntime.minigameSourcePrefab;
            }
            if (prefab == null) return;
            if (minigameRuntime.minigameSourceCollected && minigameRuntime.minigameCollections.Count > 0) return;
            tk2dBaseSprite[] sprites = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
            for (int index = 0; index < sprites.Length; index++)
            {
                tk2dBaseSprite sprite = sprites[index];
                if (sprite != null && sprite.Collection != null)
                    CacheMinigameCollection(sprite.Collection);
            }
            minigameRuntime.minigameSourceCollected = true;
        }

        private void ApplyPunchoutHud(MinigamePunchoutSnapshot snapshot)
        {
            if (snapshot.HudVisible == 0)
            {
                HideMinigameHud();
                return;
            }
            if (minigameView == null) minigameView = new PunchoutView();
            if (minigameView.hud == null && GameUIRoot.HasInstance)
            {
                dfGUIManager manager = GameUIRoot.Instance.Manager;
                if (manager != null)
                {
                    PunchoutController source = PunchoutSource();
                    Transform uiRoot = source == null || source.UiPanel == null
                        ? null : source.UiPanel.transform;
                    minigameView.hud = source != null && source.UiPanel != null
                        ? UnityEngine.Object.Instantiate(source.UiPanel.gameObject).GetComponent<dfPanel>()
                        : manager.AddControl<dfPanel>();
                    if (source != null && source.UiPanel != null)
                        minigameView.hud.transform.SetParent(manager.transform, false);
                    minigameView.hud.name = "EtgmPunchoutHud";
                    minigameView.hud.gameObject.SetActive(true);
                    minigameView.hud.IsVisible = false;
                    minigameView.playerHealth = FindPunchoutHudSprite(minigameView.hud, uiRoot,
                        source == null || source.Player == null ? null : source.Player.HealthBarUI,
                        source == null ? null : source.PlayerHealthBarBase);
                    minigameView.ratHealth = FindPunchoutHudSprite(minigameView.hud, uiRoot,
                        source == null || source.Opponent == null ? null : source.Opponent.HealthBarUI,
                        source == null ? null : source.RatHealthBarBase);
                    minigameView.playerPortrait = FindPunchoutHudSprite(minigameView.hud, uiRoot,
                        source == null || source.Player == null ? null : source.Player.PlayerUiSprite);
                    minigameView.ratPortrait = FindPunchoutHudSprite(minigameView.hud, uiRoot,
                        source == null || source.Opponent == null ? null : source.Opponent.RatUiSprite);
                    HidePunchoutHudExtras(minigameView.hud);
                    minigameView.timer = FindPunchoutHudLabel(minigameView.hud, "Timer");
                    minigameView.phase = FindPunchoutHudLabel(minigameView.hud, "Phase");
                    minigameView.stars = CreatePunchoutHudLabel(minigameView.hud, manager, "EtgmPunchoutStars", 32f);
                    minigameView.role = CreatePunchoutHudLabel(minigameView.hud, manager, "EtgmPunchoutRole", 52f);
                }
            }
            if (minigameView.hud == null) return;
            dfGUIManager uiManager = GameUIRoot.HasInstance ? GameUIRoot.Instance.Manager : null;
            if (minigameView.timer == null)
                minigameView.timer = minigameView.hud.AddControl<dfLabel>();
            if (minigameView.phase == null)
                minigameView.phase = minigameView.hud.AddControl<dfLabel>();
            if (minigameView.stars == null)
                minigameView.stars = CreatePunchoutHudLabel(minigameView.hud, uiManager, "EtgmPunchoutStars", 32f);
            if (minigameView.role == null)
                minigameView.role = CreatePunchoutHudLabel(minigameView.hud, uiManager, "EtgmPunchoutRole", 52f);
            minigameView.hud.IsVisible = true;
            float hide = Math.Max(0f, Math.Min(1f, snapshot.HideUi));
            if (minigameView.playerHealth != null)
                minigameView.playerHealth.FillAmount = Math.Max(0f, Math.Min(1f, snapshot.PlayerHealth / 100f));
            if (minigameView.ratHealth != null)
                minigameView.ratHealth.FillAmount = Math.Max(0f, Math.Min(1f, snapshot.OpponentHealth / 100f));
            if (minigameView.playerPortrait != null)
            {
                int playerId = Math.Max(0, Math.Min(6, (int)snapshot.PlayerId));
                string[] playerNames = { "convict", "hunter", "marine", "pilot", "bullet", "robot", "slinger" };
                string playerName = playerNames[playerId];
                string playerSprite = snapshot.PlayerHealth > 66f ? "1" : snapshot.PlayerHealth > 33f ? "2" : "3";
                minigameView.playerPortrait.SpriteName = "punch_player_health_" + playerName + "_00"
                    + playerSprite;
            }
            if (minigameView.ratPortrait != null)
            {
                int phase = Math.Max(0, Math.Min(2, (int)snapshot.OpponentPhase));
                string ratSprite = phase == 0 ? "001" : phase == 1 ? "002" : "003";
                minigameView.ratPortrait.SpriteName = "punch_boss_health_rat_" + ratSprite;
            }
            if (minigameView.ratHealth != null)
            {
                int phase = Math.Max(0, Math.Min(2, (int)snapshot.OpponentPhase));
                minigameView.ratHealth.SpriteName = phase == 0 ? "punch_health_bar_green_001"
                    : phase == 1 ? "punch_health_bar_yellow_001" : "punch_health_bar_001";
            }
            if (minigameView.timer != null)
                minigameView.timer.Text = snapshot.TimerMinuteTens.ToString()
                    + snapshot.TimerMinuteOnes.ToString() + ":"
                    + snapshot.TimerSecondTens.ToString() + snapshot.TimerSecondOnes.ToString();
            if (minigameView.phase != null)
                minigameView.phase.Text = "PHASE " + snapshot.OpponentPhase;
            if (minigameView.stars != null)
            {
                minigameView.stars.IsVisible = true;
                minigameView.stars.Text = "STARS " + snapshot.PlayerStars + "/3";
            }
            if (minigameView.role != null)
            {
                minigameView.role.IsVisible = true;
                int displaySlot = minigameAuthority.ControllerSlot + 1;
                minigameView.role.Text = minigameAuthority.IsController(mySlot)
                    ? "YOUR TURN (P" + displaySlot + ")"
                    : "SPECTATING P" + displaySlot;
            }
            minigameView.hud.RelativePosition = new Vector3(0f, 60f * hide, 0f);
        }

        private static dfLabel CreatePunchoutHudLabel(dfPanel hud, dfGUIManager manager,
            string name, float yOffset)
        {
            dfLabel label = hud.AddControl<dfLabel>();
            label.name = name;
            label.AutoSize = true;
            label.RelativePosition = new Vector3(16f, yOffset, 0f);
            label.IsVisible = true;
            return label;
        }

        private PunchoutController PunchoutSource()
        {
            if (minigameRuntime.minigameSourcePrefab == null) CollectMinigameSourceCollections();
            if (minigameRuntime.minigameSourcePrefab == null) return null;
            PunchoutController source = minigameRuntime.minigameSourcePrefab.GetComponent<PunchoutController>();
            if (source == null || source.UiPanel == null) return null;
            return source;
        }

        private static dfSprite FindPunchoutHudSprite(dfPanel parent, Transform sourceRoot,
            dfSprite sourceSprite, params dfSprite[] alternatives)
        {
            if (parent == null) return null;
            if (sourceSprite == null && (alternatives == null || alternatives.Length == 0)) return null;
            dfSprite[] sprites = parent.GetComponentsInChildren<dfSprite>(true);
            if (sourceSprite != null && sourceRoot != null)
            {
                string path = PathFrom(sourceRoot, sourceSprite.transform);
                if (path != null)
                {
                    for (int index = 0; index < sprites.Length; index++)
                        if (sprites[index] != null
                            && PathFrom(parent.transform, sprites[index].transform) == path)
                            return sprites[index];
                }
            }
            if (sourceSprite != null)
            {
                string sourceName = sourceSprite.transform.name;
                for (int index = 0; index < sprites.Length; index++)
                    if (sprites[index] != null && sprites[index].transform.name == sourceName)
                        return sprites[index];
            }
            for (int index = 0; alternatives != null && index < alternatives.Length; index++)
                if (alternatives[index] != null)
                {
                    string name = alternatives[index].transform.name;
                    for (int spriteIndex = 0; spriteIndex < sprites.Length; spriteIndex++)
                        if (sprites[spriteIndex] != null && sprites[spriteIndex].transform.name == name)
                            return sprites[spriteIndex];
                }
            return null;
        }

        private static string PathFrom(Transform root, Transform child)
        {
            if (root == null || child == null) return null;
            if (child == root) return string.Empty;
            string path = child.name;
            Transform current = child.parent;
            while (current != null && current != root)
            {
                path = current.name + "/" + path;
                current = current.parent;
            }
            return current == root ? path : null;
        }

        private static dfLabel FindPunchoutHudLabel(dfPanel parent, string name)
        {
            dfLabel[] labels = parent.GetComponentsInChildren<dfLabel>(true);
            for (int index = 0; index < labels.Length; index++)
                if (labels[index] != null && labels[index].name == name) return labels[index];
            return null;
        }

        private static void HidePunchoutHudExtras(dfPanel panel)
        {
            if (panel == null) return;
            dfLabel[] labels = panel.GetComponentsInChildren<dfLabel>(true);
            for (int index = 0; index < labels.Length; index++)
                if (labels[index] != null && labels[index].name != "Timer" && labels[index].name != "Phase")
                    labels[index].IsVisible = false;
        }

        private void HideMinigameHud()
        {
            if (minigameView != null && minigameView.hud != null) minigameView.hud.IsVisible = false;
        }

        private void ShowMinigameResult()
        {
            ClearMinigameResult();
            if (!GameUIRoot.HasInstance) return;
            dfGUIManager manager = GameUIRoot.Instance.Manager;
            if (manager == null) return;
            dfLabel label = manager.AddControl<dfLabel>();
            label.name = "EtgmPunchoutResult";
            label.AutoSize = true;
            label.TextScale = 1.2f;
            label.RelativePosition = new Vector3(0f, 80f, 0f);
            label.Text = MinigameResultText();
            label.IsVisible = true;
            minigameRuntime.minigameResultLabel = label;
            minigameRuntime.minigameResultTimer = 5f;
        }

        private string MinigameResultText()
        {
            string outcome;
            MinigameOutcome terminal = (MinigameOutcome)minigameRuntime.minigameTerminalOutcome;
            if (terminal == MinigameOutcome.PunchoutWin) outcome = "PUNCHOUT WIN";
            else if (terminal == MinigameOutcome.PunchoutLose) outcome = "PUNCHOUT LOSE";
            else if (terminal == MinigameOutcome.PunchoutEscape) outcome = "PUNCHOUT ESCAPE";
            else outcome = "PUNCHOUT ABORTED";
            string winner = minigameRuntime.minigameTerminalWinner < MinigameAuthorityWire.MaxSlots
                ? " WINNER SLOT " + minigameRuntime.minigameTerminalWinner : " WINNER NONE";
            string rewards = minigameRuntime.minigameTerminalRewards == null || minigameRuntime.minigameTerminalRewards.Length == 0
                ? " REWARDS 0" : " REWARDS " + minigameRuntime.minigameTerminalRewards.Length;
            return outcome + winner + " KEYS " + minigameRuntime.minigameTerminalKeys + rewards;
        }

        private void ClearMinigameResult()
        {
            minigameRuntime.minigameResultTimer = 0f;
            if (minigameRuntime.minigameResultLabel != null)
                UnityEngine.Object.Destroy(minigameRuntime.minigameResultLabel.gameObject);
            minigameRuntime.minigameResultLabel = null;
        }

        private void DestroyPunchoutView()
        {
            if (minigameView == null) return;
            ReleasePunchoutCamera();
            SetPunchoutClientUiHidden(false);
            if (minigameView.arena != null) UnityEngine.Object.Destroy(minigameView.arena);
            if (minigameView.player.sprite != null) UnityEngine.Object.Destroy(minigameView.player.sprite.gameObject);
            if (minigameView.opponent.sprite != null) UnityEngine.Object.Destroy(minigameView.opponent.sprite.gameObject);
            if (minigameView.hud != null) UnityEngine.Object.Destroy(minigameView.hud.gameObject);
            minigameView = null;
            minigameRuntime.minigameCollections.Clear();
            minigameRuntime.minigameCollectionMap.Clear();
            minigameRuntime.minigameCollectionRefresh = 0f;
            minigameRuntime.minigameSourceCollected = false;
            minigameRuntime.minigameSourcePrefab = null;
        }

        public void ClearMinigameAuthority(bool native)
        {
            minigameRuntime.minigamePunchout = null;
            minigameRuntime.minigameOpponent = null;
            DestroyPunchoutView();
            if (native)
            {
                ClearMinigameResult();
                if (!applicationQuitting && GameManager.HasInstance)
                    ClearParallelPunchoutLocalInstance();
                SetParallelPunchoutPitfallHeld(false);
                ClearParallelPunchoutRuntime(true);
            }
            ClearMinigamePressed();
            minigameActionSlot = 0;
            minigameActionRound = 0;
            minigameRuntime.minigameStateTimer = 0f;
            minigameRuntime.minigameTerminalSent = false;
            minigameRuntime.minigamePendingOutcome = MinigameOutcome.None;
            minigameAuthority.Clear();
            UnlockMinigameLocalPlayer();
            if (native) UnlockMinigamePlayers();
        }

        private void ClearMinigamePressed()
        {
            for (int index = 0; index < minigamePressed.Length; index++)
                minigamePressed[index] = false;
        }

        private void RebuildMinigameSpectatorMask(byte[] connected)
        {
            byte spectators = 0;
            byte actualConnectedMask = 0;
            for (int index = 0; connected != null && index < connected.Length; index++)
            {
                actualConnectedMask |= (byte)(1 << connected[index]);
                if (connected[index] != minigameAuthority.ControllerSlot)
                    spectators |= (byte)(1 << connected[index]);
            }
            minigameAuthority.Apply(minigameAuthority.Kind, minigameAuthority.Phase,
                minigameAuthority.ControllerSlot, spectators, minigameAuthority.Round,
                actualConnectedMask);
        }

        private void LockMinigameLocalPlayer()
        {
            // `GameManager.Instance` 在 manager 已被销毁时会**新建**一个临时 GameManager（`GameManager.cs:359-368`），
            // 其 Awake 会二次初始化 Steam 平台接口 —— 实测 teardown 时 `ClearMinigameAuthority` 走到这里，
            // 两端各抛 `Tried to Initialize the SteamAPI twice in one session!`。用全仓既有的 HasInstance 口径。
            GameManager gameManager = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gameManager == null ? null : gameManager.PrimaryPlayer;
            if (player != null) player.SetInputOverride(MinigameInput);
        }

        private void UnlockMinigameLocalPlayer()
        {
            GameManager gameManager = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gameManager == null ? null : gameManager.PrimaryPlayer;
            if (player != null) player.ClearInputOverride(MinigameInput);
        }

        private void UnlockMinigamePlayers()
        {
            GameManager gameManager = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController[] players = gameManager == null ? null : gameManager.AllPlayers;
            if (players == null) return;
            for (int index = 0; index < players.Length; index++)
                if (players[index] != null) players[index].ClearInputOverride(MinigameInput);
        }

        private byte ConnectedSlotMask()
        {
            byte mask = 0;
            for (byte slot = 0; slot <= MaxPeers; slot++)
                if (CoopSlotConnected(slot)) mask |= (byte)(1 << slot);
            return mask;
        }

        private void StartHostParallelPunchout(PunchoutController instance)
        {
            byte[] connected = ConnectedMinigameSlots();
            if (connected.Length == 0) return;
            if (parallelPunchoutRewardLedger.PendingCount > 0)
            {
                LogBoth("PARALLEL-PUNCHOUT-LOOT-NEW-SESSION: retaining pending settled rewards count="
                    + parallelPunchoutRewardLedger.PendingCount);
                TickPendingParallelPunchoutLoot();
                ClearParallelPunchoutRuntime(false);
            }
            if (++minigameRuntime.parallelPunchoutSessionCounter == 0) minigameRuntime.parallelPunchoutSessionCounter++;
            if (!minigameRuntime.parallelPunchoutState.Begin(minigameRuntime.parallelPunchoutSessionCounter, connected, connected.Length)) return;
            ClearMinigameResult();
            parallelPunchoutActiveSessionId = minigameRuntime.parallelPunchoutState.SessionId;
            minigameRuntime.parallelPunchoutSettledSessionId = 0;
            minigameRuntime.parallelPunchoutHasLastTerminal = false;
            minigameRuntime.parallelPunchoutPostFightSpawned = false;
            minigameRuntime.parallelPunchoutClientFinished = false;
            parallelPunchoutLocal = instance;
            parallelPunchoutPendingOutcome = MinigameOutcome.None;
            minigameRuntime.parallelPunchoutStartFlags = connected.Length > 1 ? MinigameAuthorityWire.StartFlagCoopCultist : (byte)0;
            minigameRuntime.parallelPunchoutStartResendTimer = 1.0f;
            minigameRuntime.parallelPunchoutSyncTimer = 0.5f;
            if (instance.CoopCultist != null)
                instance.CoopCultist.gameObject.SetActive(minigameRuntime.parallelPunchoutStartFlags != 0);
            SetParallelPunchoutPitfallHeld(true);
            BroadcastWorldPacket(MinigameAuthorityWire.BuildParallelStart(++minigameRuntime.minigameSequence,
                ProtocolRevision, parallelPunchoutActiveSessionId,
                minigameRuntime.parallelPunchoutState.ParticipantMask, minigameRuntime.parallelPunchoutStartFlags));
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            if (localDowned || player == null || player.IsGhost
                || (player.healthHaver != null && player.healthHaver.IsDead))
            {
                ClearParallelPunchoutLocalInstance();
                minigameRuntime.parallelPunchoutState.ApplyReport(0, parallelPunchoutActiveSessionId, true, true,
                    MinigameOutcome.Aborted, 0, 0, 0, null);
            }
            else
            {
                BeginLocalPunchoutTrace();
                SampleLocalParallelProgress(0, false, false, MinigameOutcome.None);
            }
            BroadcastParallelPunchoutStatus();
        }

        private void HandleParallelPunchoutStart(byte[] data)
        {
            if (ClientRecoveryBlocked) return;
            byte sessionId, participantsMask, flags;
            MinigameAuthorityWire.ReadParallelStart(data, out sessionId, out participantsMask, out flags);
            if (sessionId == 0 || sessionId == parallelPunchoutActiveSessionId
                || sessionId == minigameRuntime.parallelPunchoutSettledSessionId) return;
            ClearMinigameResult();
            ClearParallelPunchoutLocalInstance();
            parallelPunchoutActiveSessionId = sessionId;
            minigameRuntime.parallelPunchoutStartFlags = flags;
            parallelPunchoutPendingOutcome = MinigameOutcome.None;
            minigameRuntime.parallelPunchoutClientFinished = false;
            minigameRuntime.parallelPunchoutPostFightSpawned = false;
            minigameRuntime.parallelPunchoutSyncTimer = 0.5f;
            SetParallelPunchoutPitfallHeld(true);
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            bool cannotPlay = localDowned || player == null || player.IsGhost
                || (player.healthHaver != null && player.healthHaver.IsDead);
            if (!cannotPlay)
            {
                if (gm.MainCameraController != null)
                {
                    gm.MainCameraController.SetZoomScaleImmediate(LocalZoomBaselineTarget());
                    gm.MainCameraController.LockToRoom = false;
                }
                MetalGearRatRoomController room = UnityEngine.Object.FindObjectOfType<MetalGearRatRoomController>();
                if (room != null)
                {
                    room.TransformToDestroyedRoom();
                    room.EnablePitfalls(false);
                    WarpPlayerAroundRatRoom(player, room.transform.position, mySlot);
                }
                if (minigameRuntime.minigameSourcePrefab == null) CollectMinigameSourceCollections();
                if (minigameRuntime.minigameSourcePrefab != null)
                {
                    GameObject go = UnityEngine.Object.Instantiate(minigameRuntime.minigameSourcePrefab);
                    PunchoutController punchout = go == null ? null : go.GetComponent<PunchoutController>();
                    if (punchout != null)
                    {
                        parallelPunchoutLocal = punchout;
                        punchout.Init();
                        BeginLocalPunchoutTrace();
                        if (punchout.CoopCultist != null)
                            punchout.CoopCultist.gameObject.SetActive((flags & MinigameAuthorityWire.StartFlagCoopCultist) != 0);
                        SendClientParallelProgress(0, 100, 0);
                        return;
                    }
                    if (go != null) UnityEngine.Object.Destroy(go);
                }
            }
            minigameRuntime.parallelPunchoutClientFinished = true;
            minigameRuntime.parallelPunchoutClientFinalReport = new ParallelPunchoutReport
            {
                SessionId = sessionId,
                Slot = (byte)mySlot,
                Flags = (byte)(MinigameAuthorityWire.ReportFlagFinished | MinigameAuthorityWire.ReportFlagSkipped),
                Outcome = MinigameOutcome.Aborted,
                Phase = 0,
                HealthPct = 0,
                KeysDropped = 0,
                Rewards = null,
            };
            SendWorldPacket(MinigameAuthorityWire.BuildParallelReport(++minigameRuntime.minigameSequence,
                ProtocolRevision, minigameRuntime.parallelPunchoutClientFinalReport), manualPeer);
            minigameRuntime.parallelPunchoutSyncTimer = 1.0f;
            UpdateParallelPunchoutWaitingHud(minigameRuntime.parallelPunchoutLastStatus);
        }

        private void HandleParallelPunchoutStatus(byte[] data)
        {
            ParallelPunchoutStatus status = MinigameAuthorityWire.ReadParallelStatus(data);
            if (status.SessionId == 0 || status.SessionId != parallelPunchoutActiveSessionId) return;
            minigameRuntime.parallelPunchoutLastStatus = status;
            if (minigameRuntime.parallelPunchoutClientFinished || parallelPunchoutLocal == null)
                UpdateParallelPunchoutWaitingHud(status);
        }

        private void HandleParallelPunchoutTerminal(byte[] data)
        {
            ParallelPunchoutTerminal terminal = MinigameAuthorityWire.ReadParallelTerminal(data);
            if (terminal.SessionId == 0 || terminal.SessionId == minigameRuntime.parallelPunchoutSettledSessionId
                || !TryLocalizePunchoutRewards(terminal.Rewards)) return;
            minigameRuntime.parallelPunchoutSettledSessionId = terminal.SessionId;
            parallelPunchoutActiveSessionId = 0;
            minigameRuntime.parallelPunchoutClientFinished = false;
            ClearParallelPunchoutLocalInstance();
            SetParallelPunchoutPitfallHeld(false);
            HideParallelWaitingHud();
            ApplyParallelPunchoutTeamOutcome(terminal);
            ShowParallelMinigameResult(terminal);
        }

        private void ClearParallelPunchoutLocalInstance()
        {
            EndLocalPunchoutTrace("clear");
            if (parallelPunchoutLocal == null) return;
            PunchoutController active = parallelPunchoutLocal;
            parallelPunchoutLocal = null;
            try
            {
                if (active.Opponent != null)
                {
                    active.Opponent.NumKeysDropped = 0;
                    if (active.Opponent.DroppedRewardIds != null)
                        active.Opponent.DroppedRewardIds.Clear();
                }
            }
            catch (Exception) { }
            if (PunchoutTeardownMethod != null)
            {
                try
                {
                    PunchoutTeardownMethod.Invoke(active, null);
                    return;
                }
                catch (Exception ex)
                {
                    Exception root = ex.InnerException != null ? ex.InnerException : ex;
                    LogBoth("MINIGAME: parallel punchout teardown fallback: "
                        + root.GetType().Name + ": " + root.Message);
                }
            }
            try { SetPunchoutClientUiHidden(false); } catch (Exception) { }
            try
            {
                if (Minimap.HasInstance && Minimap.Instance != null)
                    Minimap.Instance.TemporarilyPreventMinimap = false;
            }
            catch (Exception) { }
            try
            {
                if (GameUIRoot.HasInstance && GameUIRoot.Instance != null)
                {
                    GameUIRoot.Instance.ShowCoreUI("punchout");
                    GameUIRoot.Instance.ShowCoreUI(string.Empty);
                    GameUIRoot.Instance.ToggleLowerPanels(true, false, string.Empty);
                }
            }
            catch (Exception) { }
            try { ReleasePunchoutCamera(); } catch (Exception) { }
            try
            {
                CameraController cam = GameManager.HasInstance && GameManager.Instance != null
                    ? GameManager.Instance.MainCameraController : null;
                if (cam != null)
                {
                    cam.SetManualControl(false, false);
                    cam.LockToRoom = false;
                    cam.SetZoomScaleImmediate(LocalZoomBaselineTarget());
                }
            }
            catch (Exception) { }
            try
            {
                if (GameManager.HasInstance && GameManager.Instance != null)
                {
                    PlayerController[] players = GameManager.Instance.AllPlayers;
                    if (players != null && players.Length > 0)
                    {
                        for (int i = 0; i < players.Length; i++)
                        {
                            PlayerController player = players[i];
                            if (player == null) continue;
                            try
                            {
                                player.ClearInputOverride("punchout");
                                if (player.healthHaver != null) player.healthHaver.IsVulnerable = true;
                                player.SuppressEffectUpdates = false;
                                player.IsOnFire = false;
                                player.CurrentFireMeterValue = 0f;
                                player.CurrentPoisonMeterValue = 0f;
                            }
                            catch (Exception) { }
                        }
                    }
                    else if (GameManager.Instance.PrimaryPlayer != null)
                    {
                        PlayerController primary = GameManager.Instance.PrimaryPlayer;
                        primary.ClearInputOverride("punchout");
                        if (primary.healthHaver != null) primary.healthHaver.IsVulnerable = true;
                        primary.SuppressEffectUpdates = false;
                        primary.IsOnFire = false;
                        primary.CurrentFireMeterValue = 0f;
                        primary.CurrentPoisonMeterValue = 0f;
                    }
                }
            }
            catch (Exception) { }
            try
            {
                if (GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.DungeonMusicController != null)
                    GameManager.Instance.DungeonMusicController.EndBossMusic();
            }
            catch (Exception) { }
            try
            {
                if (active != null && active.Player != null && active.Player.gameObject != null)
                    BraveTime.ClearMultiplier(active.Player.gameObject);
            }
            catch (Exception) { }
            try
            {
                if (active != null && active.gameObject != null)
                    UnityEngine.Object.Destroy(active.gameObject);
            }
            catch (Exception) { }
        }

        private void CaptureParallelLocalTeardown(PunchoutController instance)
        {
            MinigameOutcome outcome = parallelPunchoutPendingOutcome == MinigameOutcome.None
                ? MinigameOutcome.Aborted : parallelPunchoutPendingOutcome;
            if (localPunchoutTrace != null) EndLocalPunchoutTrace(outcome.ToString());
            byte phase = instance.Opponent != null ? ClampPhase(instance.Opponent.Phase) : (byte)0;
            byte healthPct = instance.Player != null ? ClampHealthPct(instance.Player.Health) : (byte)0;
            byte keys = instance.Opponent != null
                ? (byte)Math.Min(MinigameAuthorityWire.MaxParallelKeys, Math.Max(0, instance.Opponent.NumKeysDropped))
                : (byte)0;
            // The report retry cache holds wire IDs; the host's own slot stays local.
            int[] rewards = instance.Opponent == null ? null : CopyPunchoutRewards(
                instance.Opponent.DroppedRewardIds, MinigameAuthorityWire.MaxParallelRewards, IsClient);
            if (instance.Opponent != null)
            {
                instance.Opponent.NumKeysDropped = 0;
                if (instance.Opponent.DroppedRewardIds != null)
                    instance.Opponent.DroppedRewardIds.Clear();
            }
            parallelPunchoutPendingOutcome = MinigameOutcome.None;
            SetParallelPunchoutPitfallHeld(true);
            if (!IsClient && hosting)
            {
                minigameRuntime.parallelPunchoutState.ApplyReport(0, parallelPunchoutActiveSessionId,
                    true, false, outcome, phase, healthPct, keys, rewards);
                if (minigameRuntime.parallelPunchoutState.AllDone) return;
                BroadcastParallelPunchoutStatus();
                UpdateParallelPunchoutWaitingHud(minigameRuntime.parallelPunchoutLastStatus);
                return;
            }
            minigameRuntime.parallelPunchoutClientFinished = true;
            minigameRuntime.parallelPunchoutClientFinalReport = new ParallelPunchoutReport
            {
                SessionId = parallelPunchoutActiveSessionId,
                Slot = (byte)mySlot,
                Flags = MinigameAuthorityWire.ReportFlagFinished,
                Outcome = outcome,
                Phase = phase,
                HealthPct = healthPct,
                KeysDropped = keys,
                Rewards = rewards,
            };
            SendWorldPacket(MinigameAuthorityWire.BuildParallelReport(++minigameRuntime.minigameSequence,
                ProtocolRevision, minigameRuntime.parallelPunchoutClientFinalReport), manualPeer);
            minigameRuntime.parallelPunchoutSyncTimer = 1.0f;
            UpdateParallelPunchoutWaitingHud(minigameRuntime.parallelPunchoutLastStatus);
        }

        private void TickParallelPunchout(float dt)
        {
            if (IsClient)
            {
                if (parallelPunchoutActiveSessionId == 0) return;
                minigameRuntime.parallelPunchoutSyncTimer -= dt;
                if (minigameRuntime.parallelPunchoutSyncTimer > 0f) return;
                if (minigameRuntime.parallelPunchoutClientFinished)
                {
                    minigameRuntime.parallelPunchoutSyncTimer = 1.0f;
                    SendWorldPacket(MinigameAuthorityWire.BuildParallelReport(++minigameRuntime.minigameSequence,
                        ProtocolRevision, minigameRuntime.parallelPunchoutClientFinalReport), manualPeer);
                    UpdateParallelPunchoutWaitingHud(minigameRuntime.parallelPunchoutLastStatus);
                    return;
                }
                if (parallelPunchoutLocal != null)
                {
                    minigameRuntime.parallelPunchoutSyncTimer = 0.5f;
                    byte phase = parallelPunchoutLocal.Opponent != null
                        ? ClampPhase(parallelPunchoutLocal.Opponent.Phase) : (byte)0;
                    byte healthPct = parallelPunchoutLocal.Player != null
                        ? ClampHealthPct(parallelPunchoutLocal.Player.Health) : (byte)100;
                    byte keys = parallelPunchoutLocal.Opponent != null
                        ? (byte)Math.Min(MinigameAuthorityWire.MaxParallelKeys, Math.Max(0, parallelPunchoutLocal.Opponent.NumKeysDropped))
                        : (byte)0;
                    SendClientParallelProgress(phase, healthPct, keys);
                }
                return;
            }
            if (!hosting) return;
            if (parallelPunchoutRewardLedger.PendingCount > 0) TickPendingParallelPunchoutLoot();
            if (!minigameRuntime.parallelPunchoutState.IsActive) return;
            bool pruned = minigameRuntime.parallelPunchoutState.PruneDisconnected(ConnectedSlotMask());
            bool timedOut = minigameRuntime.parallelPunchoutState.ExpireTimedOut(dt,
                ParallelPunchoutMaxTotalSeconds, ParallelPunchoutMaxWaitAfterFirstSeconds);
            if (!minigameRuntime.parallelPunchoutState.AllReported)
            {
                minigameRuntime.parallelPunchoutStartResendTimer -= dt;
                if (minigameRuntime.parallelPunchoutStartResendTimer <= 0f)
                {
                    minigameRuntime.parallelPunchoutStartResendTimer = 1.0f;
                    BroadcastWorldPacket(MinigameAuthorityWire.BuildParallelStart(++minigameRuntime.minigameSequence,
                        ProtocolRevision, parallelPunchoutActiveSessionId,
                        minigameRuntime.parallelPunchoutState.ParticipantMask, minigameRuntime.parallelPunchoutStartFlags));
                }
            }
            minigameRuntime.parallelPunchoutSyncTimer -= dt;
            if (parallelPunchoutLocal != null && (minigameRuntime.parallelPunchoutSyncTimer <= 0f || pruned || timedOut))
                SampleLocalParallelProgress(0, false, false, MinigameOutcome.None);
            if (minigameRuntime.parallelPunchoutState.AllDone)
            {
                SettleHostParallelPunchout();
                return;
            }
            if (pruned || timedOut || minigameRuntime.parallelPunchoutSyncTimer <= 0f)
            {
                minigameRuntime.parallelPunchoutSyncTimer = 0.5f;
                BroadcastParallelPunchoutStatus();
                if (parallelPunchoutLocal == null) UpdateParallelPunchoutWaitingHud(minigameRuntime.parallelPunchoutLastStatus);
            }
        }

        private void SampleLocalParallelProgress(byte slot, bool finished, bool skipped, MinigameOutcome outcome)
        {
            if (parallelPunchoutLocal == null) return;
            byte phase = parallelPunchoutLocal.Opponent != null
                ? ClampPhase(parallelPunchoutLocal.Opponent.Phase) : (byte)0;
            byte healthPct = parallelPunchoutLocal.Player != null
                ? ClampHealthPct(parallelPunchoutLocal.Player.Health) : (byte)100;
            byte keys = parallelPunchoutLocal.Opponent != null
                ? (byte)Math.Min(MinigameAuthorityWire.MaxParallelKeys, Math.Max(0, parallelPunchoutLocal.Opponent.NumKeysDropped))
                : (byte)0;
            minigameRuntime.parallelPunchoutState.ApplyReport(slot, parallelPunchoutActiveSessionId, finished, skipped,
                outcome, phase, healthPct, keys, null);
        }

        private void SendClientParallelProgress(byte phase, byte healthPct, byte keys)
        {
            ParallelPunchoutReport report = new ParallelPunchoutReport
            {
                SessionId = parallelPunchoutActiveSessionId,
                Slot = (byte)mySlot,
                Phase = phase,
                HealthPct = healthPct,
                KeysDropped = keys,
            };
            SendWorldPacket(MinigameAuthorityWire.BuildParallelReport(++minigameRuntime.minigameSequence,
                ProtocolRevision, report), manualPeer);
        }

        private void BroadcastParallelPunchoutStatus()
        {
            if (!minigameRuntime.parallelPunchoutState.IsActive) return;
            minigameRuntime.parallelPunchoutLastStatus = minigameRuntime.parallelPunchoutState.BuildStatus();
            BroadcastWorldPacket(MinigameAuthorityWire.BuildParallelStatus(++minigameRuntime.minigameSequence,
                ProtocolRevision, minigameRuntime.parallelPunchoutLastStatus));
        }

        private void TickPendingParallelPunchoutLoot()
        {
            if (parallelPunchoutRewardLedger.PendingCount == 0) return;
            if (parallelPunchoutLogDelegate == null)
                parallelPunchoutLogDelegate = LogParallelPunchoutDeferred;
            if (parallelPunchoutDeliverDelegate == null)
                parallelPunchoutDeliverDelegate = DeliverParallelPunchoutEntry;
            parallelPunchoutRewardLedger.AbandonOtherFloors(hostFloorCounter, "floor-exit", parallelPunchoutLogDelegate);
            if (parallelPunchoutRewardLedger.PendingCount == 0) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if ((gm != null && gm.IsPaused) || Time.timeScale <= 0f) return;
            float now = Time.unscaledTime;
            PlayerController activePlayer = gm == null ? null : gm.BestActivePlayer;
            RoomHandler currentRoom = activePlayer == null ? null : activePlayer.CurrentRoom;
            if (currentRoom != null && !ReferenceEquals(currentRoom, parallelPunchoutLastWakeRoom))
            {
                bool changed = parallelPunchoutLastWakeRoom != null;
                parallelPunchoutLastWakeRoom = currentRoom;
                if (changed) parallelPunchoutRewardLedger.WakeAll(now);
            }
            parallelPunchoutRewardLedger.Tick(hostFloorCounter, now,
                parallelPunchoutDeliverDelegate, parallelPunchoutLogDelegate);
        }

        private void LogParallelPunchoutDeferred(string message)
        {
            LogBoth(message);
        }

        private bool DeliverParallelPunchoutEntry(DeferredRewardEntry entry)
        {
            if (entry == null) return true;
            if (entry.floorGeneration != hostFloorCounter) return false;
            RatCollapseDrops collapse = entry.context as RatCollapseDrops;
            if (collapse != null) return TryRedropRatPunchoutEntry(entry, collapse);
            return SpawnParallelPunchoutLootEntry(entry);
        }

        // All delivery paths use the original slots, not a compacted list of pending IDs.
        // A failed handoff leaves just that bit available for the next ledger tick or floor sweep.
        private static bool TryDeliverParallelPunchoutSlots(DeferredRewardEntry entry, Func<int, int, bool> tryHandoff)
        {
            bool complete = true;
            int keyCount = Math.Min((int)entry.teamKeys, MinigameAuthorityWire.MaxParallelKeys);
            for (int k = 0; k < keyCount; k++)
            {
                uint bit = 1u << k;
                if ((entry.deliveredMask & bit) != 0u) continue;
                if (tryHandoff(k, GlobalItemIds.RatKey)) entry.deliveredMask |= bit;
                else complete = false;
            }
            int[] rewards = entry.rewardList;
            int rewardCount = rewards == null ? 0 : Math.Min(rewards.Length, MinigameAuthorityWire.MaxParallelRewards);
            for (int i = 0; i < rewardCount; i++)
            {
                int slot = MinigameAuthorityWire.MaxParallelKeys + i;
                uint bit = 1u << slot;
                if (rewards[i] < 0 || (entry.deliveredMask & bit) != 0u) continue;
                if (tryHandoff(slot, rewards[i])) entry.deliveredMask |= bit;
                else complete = false;
            }
            return complete;
        }

        private void FlushPendingParallelPunchoutLedgerForPitSweep(int floorGen, Func<int, int, bool> tryHandoff)
        {
            parallelPunchoutRewardLedger.ForEachPending(floorGen, delegate(DeferredRewardEntry entry)
            {
                if (TryDeliverParallelPunchoutSlots(entry, tryHandoff))
                    parallelPunchoutRewardLedger.MarkSpawned(entry);
            });
        }

        private void SettleHostParallelPunchout()
        {
            if (!hosting || !minigameRuntime.parallelPunchoutState.IsActive || minigameRuntime.parallelPunchoutState.IsSettled) return;
            ParallelPunchoutTerminal terminal = minigameRuntime.parallelPunchoutState.ComputeTerminal();
            minigameRuntime.parallelPunchoutState.MarkSettled();
            minigameRuntime.parallelPunchoutSettledSessionId = terminal.SessionId;
            parallelPunchoutActiveSessionId = 0;
            minigameRuntime.parallelPunchoutLastTerminal = terminal;
            minigameRuntime.parallelPunchoutLastTerminal.Rewards = CopyPunchoutRewards(terminal.Rewards,
                MinigameAuthorityWire.MaxParallelRewards, true);
            Array.Clear(minigameRuntime.parallelPunchoutTerminalRetryAt, 0, minigameRuntime.parallelPunchoutTerminalRetryAt.Length);
            minigameRuntime.parallelPunchoutHasLastTerminal = true;
            ClearParallelPunchoutLocalInstance();
            SetParallelPunchoutPitfallHeld(false);
            HideParallelWaitingHud();
            ApplyParallelPunchoutTeamOutcome(terminal);
            BroadcastWorldPacket(MinigameAuthorityWire.BuildParallelTerminal(++minigameRuntime.minigameSequence,
                ProtocolRevision, minigameRuntime.parallelPunchoutLastTerminal));
            ShowParallelMinigameResult(terminal);
            LogBoth("PARALLEL-PUNCHOUT-SETTLE outcome=" + (byte)terminal.TeamOutcome
                + " winner=" + terminal.WinnerSlot + " keys=" + terminal.TeamKeys
                + " winMask=" + terminal.WinMask + " rewards="
                + (terminal.Rewards == null ? 0 : terminal.Rewards.Length));
            int keyCount = Math.Min((int)terminal.TeamKeys, MinigameAuthorityWire.MaxParallelKeys);
            int rewardCount = terminal.Rewards == null ? 0 : Math.Min(terminal.Rewards.Length, MinigameAuthorityWire.MaxParallelRewards);
            if (keyCount == 0 && rewardCount == 0) return;
            if (parallelPunchoutLogDelegate == null)
                parallelPunchoutLogDelegate = LogParallelPunchoutDeferred;
            float now = Time.unscaledTime;
            DeferredRewardEntry entry = parallelPunchoutRewardLedger.Enqueue(
                hostFloorCounter, DeferredRewardSourceKind.ParallelPunchout, 0,
                terminal.SessionId, terminal.TeamKeys,
                CopyPunchoutRewards(terminal.Rewards, MinigameAuthorityWire.MaxParallelRewards, false),
                now, null, parallelPunchoutLogDelegate);
            bool spawned = false;
            try
            {
                spawned = SpawnParallelPunchoutLootEntry(entry);
            }
            catch (Exception ex)
            {
                LogBoth("DEFERRED-REWARD-DELIVER-ERROR: kind=" + entry.sourceKind
                    + " floor=" + entry.floorGeneration + " session=" + entry.sessionId
                    + " error=" + ex.Message);
                spawned = false;
            }
            if (spawned)
            {
                parallelPunchoutRewardLedger.MarkSpawned(entry);
            }
            else
            {
                entry.attempts = 1;
                entry.retryAt = now + DeferredRewardLedger.FastRetrySeconds;
                LogBoth("PARALLEL-PUNCHOUT-LOOT-DEFERRED: session=" + terminal.SessionId
                    + " anchor/floor unavailable; retrying in " + DeferredRewardLedger.FastRetrySeconds + "s");
            }
        }

        private const float ParallelPunchoutLootRetrySeconds = DeferredRewardLedger.FastRetrySeconds;
        private readonly Vector2[] parallelPunchoutLootPositions =
            new Vector2[MinigameAuthorityWire.MaxParallelKeys + MinigameAuthorityWire.MaxParallelRewards];
        private readonly DeferredRewardLedger parallelPunchoutRewardLedger = new DeferredRewardLedger();
        private RoomHandler parallelPunchoutLastWakeRoom;
        private Func<DeferredRewardEntry, bool> parallelPunchoutDeliverDelegate;
        private Action<string> parallelPunchoutLogDelegate;
        private bool parallelPunchoutLootPending { get { return parallelPunchoutRewardLedger.PendingCount > 0; } }

        private bool TryResolveParallelPunchoutAnchor(DeferredRewardEntry entry,
            out RoomHandler targetRoom, out Vector3 basePos, out Vector2 fallbackPos)
        {
            targetRoom = null;
            basePos = Vector3.zero;
            fallbackPos = Vector2.zero;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            PlayerController player = gm.BestActivePlayer;
            if (entry != null && entry.hasCachedAnchor && entry.cachedRoom != null)
            {
                targetRoom = entry.cachedRoom;
                basePos = entry.cachedBasePos;
            }
            else
            {
                MetalGearRatRoomController room = UnityEngine.Object.FindObjectOfType<MetalGearRatRoomController>();
                if (room != null)
                {
                    basePos = room.transform.position;
                    targetRoom = basePos.GetAbsoluteRoom();
                }
                else
                {
                    if (player == null) return false;
                    basePos = player.transform.position - new Vector3(22.25f, 14.5f, 0f);
                    targetRoom = player.CurrentRoom;
                }
                if (targetRoom == null) return false;
                if (entry != null)
                {
                    entry.cachedRoom = targetRoom;
                    entry.cachedBasePos = basePos;
                    entry.hasCachedAnchor = true;
                }
            }
            if (targetRoom != null && targetRoom.area != null)
                fallbackPos = new Vector2(targetRoom.area.basePosition.x + targetRoom.area.dimensions.x * 0.5f,
                    targetRoom.area.basePosition.y + targetRoom.area.dimensions.y * 0.5f);
            else if (player != null)
                fallbackPos = (Vector2)player.transform.position;
            else
                fallbackPos = (Vector2)basePos + new Vector2(22.25f, 14.5f);
            return true;
        }

        private static bool ResolveParallelPunchoutDrop(RoomHandler targetRoom, Vector2 requested,
            Vector2 fallbackPos, out Vector2 resolved, ref int fallbackCount)
        {
            if (GroundDropPosition.TryResolve(targetRoom, requested, false, out resolved)) return true;
            DungeonData data = GameManager.Instance.Dungeon.data;
            if (GroundDropPosition.TryResolve(targetRoom, requested, true, out resolved)
                && data[Mathf.FloorToInt(resolved.x), Mathf.FloorToInt(resolved.y)].parentRoom == targetRoom)
                return true;
            if (!GroundDropPosition.TryResolve(targetRoom, fallbackPos, true, out resolved)
                || data[Mathf.FloorToInt(resolved.x), Mathf.FloorToInt(resolved.y)].parentRoom != targetRoom)
                return false;
            fallbackCount++;
            return true;
        }

        private bool SpawnParallelPunchoutLoot(byte teamKeys, int[] rewards)
        {
            DeferredRewardEntry transient = new DeferredRewardEntry();
            transient.floorGeneration = hostFloorCounter;
            transient.sourceKind = DeferredRewardSourceKind.ParallelPunchout;
            transient.teamKeys = teamKeys;
            transient.rewardList = rewards;
            return SpawnParallelPunchoutLootEntry(transient);
        }

        private bool SpawnParallelPunchoutLootEntry(DeferredRewardEntry entry)
        {
            int keyCount = Math.Min((int)entry.teamKeys, MinigameAuthorityWire.MaxParallelKeys);
            int[] rewards = entry.rewardList;
            int rewardCount = rewards == null ? 0 : Math.Min(rewards.Length, MinigameAuthorityWire.MaxParallelRewards);
            if (keyCount == 0 && rewardCount == 0) return true;
            RoomHandler targetRoom;
            Vector3 basePos;
            Vector2 fallbackPos;
            if (!TryResolveParallelPunchoutAnchor(entry, out targetRoom, out basePos, out fallbackPos))
                return false;
            int fallbackCount = 0;
            for (int index = 0; index < keyCount; index++)
            {
                if ((entry.deliveredMask & (1u << index)) != 0u) continue;
                int row = index % 3;
                float horizontal = index < 3 ? (row == 1 ? 13.25f : 14.25f) : (row == 1 ? 31.25f : 30.25f);
                Vector2 requested = (Vector2)basePos + new Vector2(horizontal, 17f - row * 2.5f);
                if (!ResolveParallelPunchoutDrop(targetRoom, requested, fallbackPos,
                    out parallelPunchoutLootPositions[index], ref fallbackCount)) return false;
            }
            for (int index = 0; index < rewardCount; index++)
            {
                int slot = MinigameAuthorityWire.MaxParallelKeys + index;
                if (rewards[index] < 0 || (entry.deliveredMask & (1u << slot)) != 0u) continue;
                int sideCount = (rewardCount + (index % 2 == 0 ? 1 : 0)) / 2;
                double spread = sideCount <= 1 ? 0.0 : -Math.PI / 6.0 + (index / 2) * (Math.PI / 3.0) / (sideCount - 1);
                double angle = (index % 2 == 0 ? 0.0 : Math.PI) + spread;
                Vector2 requested = (Vector2)basePos + new Vector2(22.25f + 11f * (float)Math.Cos(angle),
                    14.5f + 11f * (float)Math.Sin(angle));
                if (!ResolveParallelPunchoutDrop(targetRoom, requested, fallbackPos,
                    out parallelPunchoutLootPositions[slot], ref fallbackCount)) return false;
            }
            if (fallbackCount > 0)
            {
                LogBoth("PARALLEL-PUNCHOUT-LOOT-FALLBACK: " + fallbackCount
                    + " drop(s) fell back to room center/player feet at (" + fallbackPos.x + "," + fallbackPos.y + ")");
            }
            return TryDeliverParallelPunchoutSlots(entry, delegate(int slot, int pickupId)
            {
                PickupObject prefab = PickupObjectDatabase.GetById(pickupId);
                return prefab != null && prefab.gameObject != null
                    && LootEngine.SpawnItem(prefab.gameObject, parallelPunchoutLootPositions[slot], Vector2.zero, 0f) != null;
            });
        }

        private void ApplyParallelPunchoutTeamOutcome(ParallelPunchoutTerminal terminal)
        {
            if (terminal.TeamOutcome != MinigameOutcome.Aborted
                && terminal.TeamOutcome != MinigameOutcome.None)
            {
                if (GameStatsManager.HasInstance)
                {
                    GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_BOXING_GLOVE, true);
                    if (terminal.TeamOutcome == MinigameOutcome.PunchoutWin)
                        GameStatsManager.Instance.SetFlag(GungeonFlags.RESOURCEFUL_RAT_PUNCHOUT_BEATEN, true);
                }
                if (terminal.TeamOutcome == MinigameOutcome.PunchoutWin)
                    PickupObject.RatBeatenAtPunchout = true;
            }
            if (minigameRuntime.parallelPunchoutPostFightSpawned) return;
            PunchoutController source = PunchoutSource();
            if (source == null) return;
            GameObject prefab = null;
            if ((terminal.Flags & MinigameAuthorityWire.TerminalFlagPlaceWonNpc) != 0
                && source.PlayerWonRatNPC != null)
                prefab = source.PlayerWonRatNPC.gameObject;
            else if ((terminal.Flags & MinigameAuthorityWire.TerminalFlagPlaceLostNote) != 0
                && source.PlayerLostNotePrefab != null)
                prefab = source.PlayerLostNotePrefab.gameObject;
            if (prefab == null) return;
            minigameRuntime.parallelPunchoutPostFightSpawned = true;
            minigameRuntime.parallelPunchoutSpawningOutcome = true;
            try { SpawnParallelPunchoutPostFightActor(prefab); }
            finally { minigameRuntime.parallelPunchoutSpawningOutcome = false; }
        }

        private static void SpawnParallelPunchoutPostFightActor(GameObject prefab)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            // A same-floor replay can reach a player who has already left the arena.
            RoomHandler mechRoom = gm.Dungeon.data.rooms.Find(room => room != null && room.hierarchyParent != null
                && room.hierarchyParent.GetComponentInChildren<MetalGearRatRoomController>(true) != null);
            if (mechRoom == null || prefab == null) return;
            bool success = false;
            IntVector2 spot = mechRoom.GetCenteredVisibleClearSpot(3, 3, out success, true);
            if (!success) return;
            spot = spot - mechRoom.area.basePosition + IntVector2.One;
            GameObject spawned = DungeonPlaceableUtility.InstantiateDungeonPlaceable(
                prefab, mechRoom, spot, false);
            if (spawned == null) return;
            IPlayerInteractable[] interfaces = spawned.GetInterfacesInChildren<IPlayerInteractable>();
            for (int index = 0; interfaces != null && index < interfaces.Length; index++)
                mechRoom.RegisterInteractable(interfaces[index]);
        }

        private void SetParallelPunchoutPitfallHeld(bool held)
        {
            if (minigameRuntime.parallelPunchoutPitfallHeld == held)
            {
                if (!held) return;
            }
            minigameRuntime.parallelPunchoutPitfallHeld = held;
            if (applicationQuitting) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.IsLoadingLevel) return;
            MetalGearRatRoomController room = UnityEngine.Object.FindObjectOfType<MetalGearRatRoomController>();
            if (room == null) return;
            if (held)
                room.EnablePitfalls(false);
            else
                room.EnablePitfalls(true);
        }

        private void UpdateParallelPunchoutWaitingHud(ParallelPunchoutStatus status)
        {
            if (!GameUIRoot.HasInstance || GameUIRoot.Instance == null) return;
            dfGUIManager manager = GameUIRoot.Instance.Manager;
            if (manager == null) return;
            if (minigameRuntime.parallelWaitingLabel == null)
            {
                dfLabel label = manager.AddControl<dfLabel>();
                label.name = "EtgmPunchoutWaiting";
                label.AutoSize = true;
                label.TextScale = 1.0f;
                label.RelativePosition = new Vector3(16f, 80f, 0f);
                minigameRuntime.parallelWaitingLabel = label;
            }
            int doneCount = 0;
            int totalCount = 0;
            for (int slot = 0; slot < MinigameAuthorityWire.MaxSlots; slot++)
            {
                if ((status.ParticipantsMask & (1 << slot)) == 0) continue;
                totalCount++;
                if ((status.DoneMask & (1 << slot)) != 0) doneCount++;
            }
            if (totalCount == 0)
            {
                minigameRuntime.parallelWaitingLabel.Text = "WAITING FOR TEAMMATES... BEST KEYS 0/6";
            }
            else
            {
                minigameRuntime.parallelWaitingLabel.Text = "WAITING TEAMMATES " + doneCount + "/" + totalCount
                    + " | BEST KEYS " + status.BestKeys + "/6";
            }
            minigameRuntime.parallelWaitingLabel.IsVisible = true;
        }

        private void HideParallelWaitingHud()
        {
            if (minigameRuntime.parallelWaitingLabel != null)
                UnityEngine.Object.Destroy(minigameRuntime.parallelWaitingLabel.gameObject);
            minigameRuntime.parallelWaitingLabel = null;
        }

        private void ShowParallelMinigameResult(ParallelPunchoutTerminal terminal)
        {
            ClearMinigameResult();
            minigameRuntime.minigameTerminalOutcome = (byte)terminal.TeamOutcome;
            minigameRuntime.minigameTerminalWinner = terminal.WinnerSlot;
            minigameRuntime.minigameTerminalKeys = terminal.TeamKeys;
            minigameRuntime.minigameTerminalRewards = terminal.Rewards;
            if (!GameUIRoot.HasInstance || GameUIRoot.Instance == null) return;
            dfGUIManager manager = GameUIRoot.Instance.Manager;
            if (manager == null) return;
            dfLabel label = manager.AddControl<dfLabel>();
            label.name = "EtgmPunchoutResult";
            label.AutoSize = true;
            label.TextScale = 1.2f;
            label.RelativePosition = new Vector3(0f, 80f, 0f);
            string outcome;
            if (terminal.TeamOutcome == MinigameOutcome.PunchoutWin) outcome = "TEAM WIN";
            else if (terminal.TeamOutcome == MinigameOutcome.PunchoutLose) outcome = "TEAM LOSE";
            else if (terminal.TeamOutcome == MinigameOutcome.PunchoutEscape) outcome = "TEAM ESCAPE";
            else outcome = "TEAM ABORTED";
            int rewardCount = terminal.Rewards == null ? 0 : terminal.Rewards.Length;
            string winner = terminal.WinnerSlot < MinigameAuthorityWire.MaxSlots
                ? " BEST P" + (terminal.WinnerSlot + 1) : " BEST NONE";
            label.Text = outcome + winner + " | KEYS " + terminal.TeamKeys + "/6 | REWARDS " + rewardCount;
            label.IsVisible = true;
            minigameRuntime.minigameResultLabel = label;
            minigameRuntime.minigameResultTimer = 5f;
        }

        private void ReplayParallelPunchoutTo(PeerHandle target)
        {
            if (IsClient || !hosting || !sessionStarted || !parallelPunchoutMode) return;
            if (minigameRuntime.parallelPunchoutState.IsActive)
            {
                SendWorldPacket(MinigameAuthorityWire.BuildParallelStart(++minigameRuntime.minigameSequence,
                    ProtocolRevision, parallelPunchoutActiveSessionId,
                    minigameRuntime.parallelPunchoutState.ParticipantMask, minigameRuntime.parallelPunchoutStartFlags), target);
                SendWorldPacket(MinigameAuthorityWire.BuildParallelStatus(++minigameRuntime.minigameSequence,
                    ProtocolRevision, minigameRuntime.parallelPunchoutState.BuildStatus()), target);
            }
            else if (minigameRuntime.parallelPunchoutHasLastTerminal)
            {
                SendWorldPacket(MinigameAuthorityWire.BuildParallelTerminal(++minigameRuntime.minigameSequence,
                    ProtocolRevision, minigameRuntime.parallelPunchoutLastTerminal), target);
            }
        }

        private void ClearParallelPunchoutRuntime(bool clearFloorTerminal)
        {
            EndLocalPunchoutTrace("reset");
            minigameRuntime.parallelPunchoutState.Reset();
            parallelPunchoutLocal = null;
            parallelPunchoutPendingOutcome = MinigameOutcome.None;
            parallelPunchoutActiveSessionId = 0;
            minigameRuntime.parallelPunchoutStartFlags = 0;
            minigameRuntime.parallelPunchoutStartResendTimer = 0f;
            minigameRuntime.parallelPunchoutSyncTimer = 0f;
            minigameRuntime.parallelPunchoutPitfallHeld = false;
            minigameRuntime.parallelPunchoutSpawningOutcome = false;
            minigameRuntime.parallelPunchoutPostFightSpawned = false;
            minigameRuntime.parallelPunchoutClientFinished = false;
            minigameRuntime.parallelPunchoutClientFinalReport = new ParallelPunchoutReport();
            minigameRuntime.parallelPunchoutLastStatus = new ParallelPunchoutStatus();
            HideParallelWaitingHud();
            if (clearFloorTerminal)
            {
                if (parallelPunchoutLogDelegate == null)
                    parallelPunchoutLogDelegate = LogParallelPunchoutDeferred;
                parallelPunchoutRewardLedger.ClearAll("floor-or-runtime-reset", parallelPunchoutLogDelegate);
                parallelPunchoutLastWakeRoom = null;
                minigameRuntime.parallelPunchoutSettledSessionId = 0;
                minigameRuntime.parallelPunchoutHasLastTerminal = false;
                minigameRuntime.parallelPunchoutLastTerminal = new ParallelPunchoutTerminal();
            }
        }

        private static void WarpPlayerAroundRatRoom(PlayerController player, Vector3 roomOrigin, int slot)
        {
            if (player == null) return;
            float offsetX = slot == 0 ? 17.25f : (slot == 1 ? 27.5f : (slot == 2 ? 20.5f : 24.0f));
            player.WarpToPoint(roomOrigin + new Vector3(offsetX, 14.5f, 0f));
        }

        private static byte ClampPhase(int phase)
        {
            if (phase <= 0) return 0;
            if (phase >= 2) return 2;
            return (byte)phase;
        }

        private static byte ClampHealthPct(float health)
        {
            if (float.IsNaN(health) || health <= 0f) return 0;
            if (health >= 100f) return 100;
            return (byte)Math.Round(health);
        }

        private int[] CopyPunchoutRewards(IList<int> localIds, int limit, bool toWire)
        {
            if (localIds == null || localIds.Count == 0 || (toWire && pickupWireMap == null)) return null;
            int count = Math.Min(limit, localIds.Count);
            int[] result = new int[count];
            int written = 0;
            for (int index = 0; index < count; index++)
            {
                int id = localIds[index];
                if (toWire)
                {
                    id = pickupWireMap.ToWirePickupId(id);
                    if (id < 0) continue; // A drop added after discovery has no network identity.
                }
                result[written++] = id;
            }
            if (written != count) Array.Resize(ref result, written);
            return result;
        }

        // Only the fresh array read from this packet is mutated; publish it after every ID resolves.
        private bool TryLocalizePunchoutRewards(int[] rewards)
        {
            if (rewards == null) return true;
            if (pickupWireMap == null) return false;
            for (int index = 0; index < rewards.Length; index++)
            {
                int localId = pickupWireMap.FromWirePickupId(rewards[index]);
                if (localId < 0) return false;
                rewards[index] = localId;
            }
            return true;
        }
    }
}
