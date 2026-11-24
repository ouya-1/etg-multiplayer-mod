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
        private readonly List<byte> minigameConnected = new List<byte>();
        private readonly bool[] minigamePressed = new bool[MinigameActionCount];
        private PunchoutController minigamePunchout;
        private PunchoutAIActor minigameOpponent;
        private dfLabel minigameResultLabel;
        private float minigameResultTimer;
        private byte minigameOpponentPhase;
        private int minigameObservedPhase;
        private byte minigameActionSlot;
        private byte minigameActionRound;
        private uint minigameSequence;
        private float minigameStateTimer;
        private bool minigameTerminalSent;
        private MinigameOutcome minigamePendingOutcome;
        private byte minigameTerminalOutcome;
        private byte minigameTerminalWinner;
        private byte minigameTerminalKeys;
        private int[] minigameTerminalRewards;
        private bool minigameHooksInstalled;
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
        private readonly List<tk2dSpriteCollectionData> minigameCollections =
            new List<tk2dSpriteCollectionData>();
        private readonly Dictionary<uint, tk2dSpriteCollectionData> minigameCollectionMap =
            new Dictionary<uint, tk2dSpriteCollectionData>();
        private float minigameCollectionRefresh;
        private bool minigameSourceCollected;
        private GameObject minigameSourcePrefab;

        private void InstallMinigameAuthorityHooks(Harmony harmony)
        {
            if (minigameHooksInstalled) return;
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
            harmony.Patch(teardown, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod("MinigamePunchoutTeardownPostfix")));
            minigameHooksInstalled = true;
        }

        private byte[] ConnectedMinigameSlots()
        {
            minigameConnected.Clear();
            for (byte slot = 0; slot <= MaxPeers; slot++)
                if (CoopSlotConnected(slot)) minigameConnected.Add(slot);
            return minigameConnected.ToArray();
        }

        public static void MinigamePunchoutInitPostfix(PunchoutController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.HandlePunchoutInit(__instance);
        }

        private void HandlePunchoutInit(PunchoutController instance)
        {
            if (IsClient || !hosting || !sessionStarted || instance == null) return;
            byte[] connected = ConnectedMinigameSlots();
            if (connected.Length == 0
                || !minigameAuthority.BeginPunchout(connected, connected.Length, connected[0])) return;
            minigamePunchout = instance;
            minigameOpponent = instance.Opponent;
            minigameObservedPhase = minigameOpponent == null ? -1 : minigameOpponent.Phase;
            minigameOpponentPhase = (byte)(minigameObservedPhase + 1);
            minigameAuthority.ApplyPhase(minigameOpponentPhase);
            minigameTerminalSent = false;
            minigamePendingOutcome = MinigameOutcome.None;
            minigameStateTimer = 0f;
            BroadcastMinigameState(true);
        }

        public static void MinigamePunchoutInputPostfix(PunchoutPlayerController __instance,
            object[] __args, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted
                || plugin.minigameAuthority.Kind != MinigameKind.Punchout) return;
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
            if (IsClient || !hosting || opponent == null || opponent != minigameOpponent
                || minigameAuthority.Kind != MinigameKind.Punchout) return;
            if (opponent.Phase <= minigameObservedPhase) return;
            byte[] connected = ConnectedMinigameSlots();
            if (connected.Length == 0) return;
            if (!minigameAuthority.AdvanceController(connected, connected.Length,
                (byte)(opponent.Phase + 1))) return;
            minigameObservedPhase = opponent.Phase;
            minigameOpponentPhase = minigameAuthority.Phase;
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
            if (plugin == null || plugin.IsClient
                || !plugin.minigameAuthority.IsActive
                || plugin.minigameAuthority.Kind != MinigameKind.Punchout) return;
            if (plugin.minigamePunchout == null) plugin.minigamePunchout = instance;
            if (plugin.minigamePunchout != instance) return;
            if (plugin.minigamePendingOutcome == MinigameOutcome.None)
                plugin.minigamePendingOutcome = outcome;
        }

        public static void MinigamePunchoutTeardownPostfix(PunchoutController __instance)
        {
            MinigameTerminal(__instance);
        }

        private static void MinigameTerminal(PunchoutController instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient
                || !plugin.minigameAuthority.IsActive
                || plugin.minigameAuthority.Kind != MinigameKind.Punchout) return;
            if (plugin.minigamePunchout == null) plugin.minigamePunchout = instance;
            if (plugin.minigamePunchout != instance) return;
            plugin.CapturePunchoutTerminal(plugin.minigamePendingOutcome);
        }

        private void CapturePunchoutTerminal(MinigameOutcome outcome)
        {
            if (minigameTerminalSent) return;
            if (outcome == MinigameOutcome.None) outcome = MinigameOutcome.Aborted;
            byte winner = outcome == MinigameOutcome.PunchoutWin
                ? minigameAuthority.ControllerSlot : (byte)255;
            int[] rewards = null;
            byte keys = 0;
            if (minigamePunchout != null && minigamePunchout.Opponent != null)
            {
                keys = (byte)Math.Min(255, Math.Max(0, minigamePunchout.Opponent.NumKeysDropped));
                List<int> ids = minigamePunchout.Opponent.DroppedRewardIds;
                if (ids != null && ids.Count > 0)
                {
                    rewards = new int[Math.Min(4, ids.Count)];
                    ids.CopyTo(0, rewards, 0, rewards.Length);
                }
            }
            minigameTerminalSent = true;
            byte[] packet = MinigameAuthorityWire.BuildTerminal(++minigameSequence, ProtocolRevision,
                MinigameKind.Punchout, outcome, winner, minigameAuthority.ControllerSlot,
                minigameAuthority.SpectatorMask, keys, rewards);
            BroadcastWorldPacket(packet);
            minigamePunchout = null;
            minigameOpponent = null;
            minigamePendingOutcome = MinigameOutcome.None;
            ClearMinigamePressed();
            minigameStateTimer = 0f;
            minigameAuthority.Clear();
            DestroyPunchoutView();
            UnlockMinigamePlayers();
        }

        private void SendMinigameActions()
        {
            if (!IsClient || mySlot <= 0 || minigameAuthority.Kind != MinigameKind.Punchout
                || !minigameAuthority.IsController(mySlot)) return;
            BraveInput input = BraveInput.GetInstanceForPlayer(0);
            GungeonActions actions = input == null ? null : input.ActiveActions;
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
            SendWorldPacket(MinigameAuthorityWire.BuildAction(++minigameSequence, ProtocolRevision,
                MinigameKind.Punchout, mySlot, mask, minigameAuthority.Round), manualPeer);
        }

        public void TickMinigameAuthority(float dt)
        {
            if (minigameResultLabel != null)
            {
                minigameResultTimer -= dt;
                if (minigameResultTimer <= 0f) ClearMinigameResult();
            }
            if (!sessionStarted || !minigameAuthority.IsActive) return;
            SendMinigameActions();
            if (IsClient) return;
            if (!hosting || minigamePunchout == null)
            {
                if (!minigameTerminalSent)
                    BroadcastWorldPacket(MinigameAuthorityWire.BuildTerminal(++minigameSequence,
                        ProtocolRevision, MinigameKind.Punchout, MinigameOutcome.Aborted,
                        255, minigameAuthority.ControllerSlot, minigameAuthority.SpectatorMask, 0, null));
                ClearMinigameAuthority(true);
                return;
            }
            if (minigameOpponent != null && minigameOpponent.Phase != minigameObservedPhase)
                HandlePunchoutPhase(minigameOpponent);
            if (minigameAuthority.Kind == MinigameKind.Punchout
                && !CoopSlotConnected(minigameAuthority.ControllerSlot))
            {
                byte[] connected = ConnectedMinigameSlots();
                if (connected.Length == 0)
                {
                    BroadcastWorldPacket(MinigameAuthorityWire.BuildTerminal(++minigameSequence,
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
            minigameStateTimer -= dt;
            if (minigameStateTimer > 0f) return;
            minigameStateTimer = 0.033f;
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
            if (minigamePunchout != null && minigamePunchout.Player != null)
            {
                RoomHandler room = minigamePunchout.Player.transform.position.GetAbsoluteRoom();
                if (room != null)
                {
                    roomX = (byte)(room.area.basePosition.x & 0xFF);
                    roomY = (byte)(room.area.basePosition.y & 0xFF);
                    width = (ushort)Math.Max(0, room.area.dimensions.x);
                    height = (ushort)Math.Max(0, room.area.dimensions.y);
                }
            }
            BroadcastWorldPacket(MinigameAuthorityWire.BuildState(++minigameSequence, ProtocolRevision,
                minigameAuthority.Kind, minigameAuthority.Phase, minigameAuthority.ControllerSlot,
                minigameAuthority.SpectatorMask, minigameAuthority.Round, minigameAuthority.ConnectedMask,
                roomX, roomY, width, height, playerHealth, opponentHealth, timer, snapshot));
        }

        private MinigamePunchoutSnapshot SamplePunchoutSnapshot()
        {
            MinigamePunchoutSnapshot snapshot = new MinigamePunchoutSnapshot();
            if (minigamePunchout == null) return snapshot;
            snapshot.Player = SamplePunchoutPart(minigamePunchout.Player);
            snapshot.Opponent = SamplePunchoutPart(minigamePunchout.Opponent);
            if (minigamePunchout.Player != null)
            {
                PunchoutPlayerController player = minigamePunchout.Player;
                snapshot.PlayerId = (byte)Math.Max(0, Math.Min(255, player.PlayerID));
                snapshot.PlayerStars = (byte)Math.Max(0, Math.Min(3, player.Stars));
                snapshot.PlayerVisible = player.gameObject.activeInHierarchy ? (byte)1 : (byte)0;
                snapshot.PlayerHealth = player.Health;
            }
            if (minigamePunchout.Opponent != null)
            {
                snapshot.OpponentPhase = (byte)Math.Max(0, Math.Min(255, minigamePunchout.Opponent.Phase));
                snapshot.OpponentVisible = minigamePunchout.Opponent.gameObject.activeInHierarchy ? (byte)1 : (byte)0;
                snapshot.OpponentHealth = minigamePunchout.Opponent.Health;
            }
            snapshot.Timer = minigamePunchout.Timer;
            int seconds = Math.Max(0, (int)Math.Ceiling(minigamePunchout.Timer));
            int minutes = seconds / 60;
            seconds -= minutes * 60;
            snapshot.TimerMinuteTens = (byte)((minutes / 10) % 10);
            snapshot.TimerMinuteOnes = (byte)(minutes % 10);
            snapshot.TimerSecondTens = (byte)((seconds / 10) % 10);
            snapshot.TimerSecondOnes = (byte)(seconds % 10);
            snapshot.HideUi = Math.Max(0f, Math.Min(1f, minigamePunchout.HideUiAmount));
            snapshot.HideControls = Math.Max(0f, Math.Min(1f, minigamePunchout.HideControlsUiAmount));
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
            if (frame == (byte)MinigameFrame.State)
            {
                ClearMinigameResult();
                ApplyMinigameState(data);
                ApplyPunchoutSnapshot(data);
            }
            else if (frame == (byte)MinigameFrame.Terminal)
            {
                minigameTerminalOutcome = data[16];
                minigameTerminalWinner = data[17];
                minigameTerminalKeys = data[20];
                int count = data[21];
                minigameTerminalRewards = count == 0 ? null : new int[count];
                for (int index = 0; index < count; index++)
                    minigameTerminalRewards[index] = BitConverter.ToInt32(data, 24 + index * 4);
                LogBoth("MINIGAME-TERMINAL outcome=" + minigameTerminalOutcome
                    + " winnerSlot=" + minigameTerminalWinner + " keys=" + minigameTerminalKeys
                    + " rewards=" + (minigameTerminalRewards == null ? 0 : minigameTerminalRewards.Length));
                if (data[12] == (byte)MinigameKind.Punchout
                    && minigameTerminalOutcome != (byte)MinigameOutcome.Aborted
                    && minigameTerminalOutcome != (byte)MinigameOutcome.None)
                {
                    if (GameStatsManager.HasInstance)
                    {
                        GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_BOXING_GLOVE, true);
                        if (minigameTerminalOutcome == (byte)MinigameOutcome.PunchoutWin)
                            GameStatsManager.Instance.SetFlag(GungeonFlags.RESOURCEFUL_RAT_PUNCHOUT_BEATEN, true);
                    }
                    if (minigameTerminalOutcome == (byte)MinigameOutcome.PunchoutWin)
                        PickupObject.RatBeatenAtPunchout = true;
                }
                ClearMinigameAuthority(false);
                ShowMinigameResult();
            }
        }

        public void HandleMinigameAction(byte[] data, int assignedSlot)
        {
            if (!hosting || !MinigameAuthorityWire.Valid(data, ProtocolRevision)) return;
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
                    camera.SetZoomScaleImmediate(1.6f);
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
            if (camera == null) return;
            camera.SetManualControl(false, false);
            camera.LockToRoom = false;
            camera.SetZoomScaleImmediate(1f);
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
            if (minigameCollectionMap.TryGetValue(key, out cached) && cached != null)
                return cached;
            for (int index = 0; index < minigameCollections.Count; index++)
            {
                tk2dSpriteCollectionData candidate = minigameCollections[index];
                if (candidate == null || string.IsNullOrEmpty(candidate.name)) continue;
                uint candidateKey = BossChildrenWire.Key(candidate.name);
                if (!minigameCollectionMap.ContainsKey(candidateKey))
                    minigameCollectionMap[candidateKey] = candidate;
                if (candidateKey == key) return candidate;
            }
            return null;
        }

        private void CacheMinigameCollection(tk2dSpriteCollectionData collection)
        {
            if (collection == null || string.IsNullOrEmpty(collection.name)) return;
            uint key = BossChildrenWire.Key(collection.name);
            if (minigameCollectionMap.ContainsKey(key) && minigameCollectionMap[key] != null) return;
            minigameCollectionMap[key] = collection;
            minigameCollections.Add(collection);
        }

        private tk2dSpriteCollectionData ResolveMinigameCollection(uint key)
        {
            if (key == 0) return null;
            tk2dSpriteCollectionData found = LookupCachedMinigameCollection(key);
            if (found != null) return found;
            CollectMinigameSourceCollections();
            found = LookupCachedMinigameCollection(key);
            if (found != null) return found;
            if (Time.unscaledTime < minigameCollectionRefresh) return null;
            minigameCollectionRefresh = Time.unscaledTime + 1f;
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
            GameObject prefab = minigameSourcePrefab;
            if (prefab == null)
            {
                AIActor rat = EnemyDatabase.GetOrLoadByGuid("4d164ba3f62648809a4a82c90fc22cae");
                MetalGearRatDeathController death = rat == null
                    ? null : rat.GetComponent<MetalGearRatDeathController>();
                if (death != null) minigameSourcePrefab = death.PunchoutMinigamePrefab;
                prefab = minigameSourcePrefab;
            }
            if (prefab == null) return;
            if (minigameSourceCollected && minigameCollections.Count > 0) return;
            tk2dBaseSprite[] sprites = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
            for (int index = 0; index < sprites.Length; index++)
            {
                tk2dBaseSprite sprite = sprites[index];
                if (sprite != null && sprite.Collection != null)
                    CacheMinigameCollection(sprite.Collection);
            }
            minigameSourceCollected = true;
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
                    if (manager.DefaultFont != null && manager.DefaultFont.IsValid)
                    {
                        if (minigameView.timer != null) minigameView.timer.Font = manager.DefaultFont;
                        if (minigameView.phase != null) minigameView.phase.Font = manager.DefaultFont;
                    }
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
            if (manager != null && manager.DefaultFont != null && manager.DefaultFont.IsValid)
                label.Font = manager.DefaultFont;
            return label;
        }

        private PunchoutController PunchoutSource()
        {
            if (minigameSourcePrefab == null) CollectMinigameSourceCollections();
            if (minigameSourcePrefab == null) return null;
            PunchoutController source = minigameSourcePrefab.GetComponent<PunchoutController>();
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
            label.Font = manager.DefaultFont;
            label.AutoSize = true;
            label.TextScale = 1.2f;
            label.RelativePosition = new Vector3(0f, 80f, 0f);
            label.Text = MinigameResultText();
            label.IsVisible = true;
            minigameResultLabel = label;
            minigameResultTimer = 5f;
        }

        private string MinigameResultText()
        {
            string outcome;
            MinigameOutcome terminal = (MinigameOutcome)minigameTerminalOutcome;
            if (terminal == MinigameOutcome.PunchoutWin) outcome = "PUNCHOUT WIN";
            else if (terminal == MinigameOutcome.PunchoutLose) outcome = "PUNCHOUT LOSE";
            else if (terminal == MinigameOutcome.PunchoutEscape) outcome = "PUNCHOUT ESCAPE";
            else outcome = "PUNCHOUT ABORTED";
            string winner = minigameTerminalWinner < MinigameAuthorityWire.MaxSlots
                ? " WINNER SLOT " + minigameTerminalWinner : " WINNER NONE";
            string rewards = minigameTerminalRewards == null || minigameTerminalRewards.Length == 0
                ? " REWARDS 0" : " REWARDS " + minigameTerminalRewards.Length;
            return outcome + winner + " KEYS " + minigameTerminalKeys + rewards;
        }

        private void ClearMinigameResult()
        {
            minigameResultTimer = 0f;
            if (minigameResultLabel != null)
                UnityEngine.Object.Destroy(minigameResultLabel.gameObject);
            minigameResultLabel = null;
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
            minigameCollections.Clear();
            minigameCollectionMap.Clear();
            minigameCollectionRefresh = 0f;
            minigameSourceCollected = false;
            minigameSourcePrefab = null;
        }

        public void ClearMinigameAuthority(bool native)
        {
            minigamePunchout = null;
            minigameOpponent = null;
            DestroyPunchoutView();
            if (native) ClearMinigameResult();
            ClearMinigamePressed();
            minigameActionSlot = 0;
            minigameActionRound = 0;
            minigameStateTimer = 0f;
            minigameTerminalSent = false;
            minigamePendingOutcome = MinigameOutcome.None;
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
    }
}
