using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class NativeCorpsePolicy : MonoBehaviour
    {
        public bool allowCorpse;
        public Vector2 direction;
    }

    public partial class EtgMultiplayerPlugin : DemonWallDeathTransport.IHost
    {
        private const byte DeathFlagBlackPhantom = 8;
        private const byte DeathFlagEffectTint = 16;
        private const byte DeathFlagZeroCorpseDirection = 32;
        private static readonly FieldInfo CorpseActiveEffects = AccessTools.Field(typeof(GameActor), "m_activeEffects");

        private void InstallCorpsePresentationHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(AIActor), "ForceDeath", new[] { typeof(Vector2), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeCorpsePolicyPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeCorpsePolicyPostfix"));
        }

        public static void NativeCorpsePolicyPrefix(AIActor __instance, Vector2 finalDamageDirection, bool allowCorpse)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            NativeCorpsePolicy policy = __instance.GetComponent<NativeCorpsePolicy>();
            if (policy == null) policy = __instance.gameObject.AddComponent<NativeCorpsePolicy>();
            policy.allowCorpse = allowCorpse;
            policy.direction = finalDamageDirection;
        }

        public static void NativeCorpsePolicyPostfix(AIActor __instance, bool allowCorpse)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (allowCorpse || plugin == null || !plugin.hosting || plugin.IsClient || __instance == null) return;
            plugin.CaptureFinalizedDeath(__instance.healthHaver);
        }

        private static void CaptureCorpsePresentation(AIActor actor, ref EnemyDeathDescriptor death)
        {
            NativeCorpsePolicy policy = actor.GetComponent<NativeCorpsePolicy>();
            if (actor.IsBlackPhantom && actor.CorpseObject != null && !actor.IsFalling && !actor.StealthDeath
                && (policy == null || policy.allowCorpse) && death.variant != EnemyDeathProfiles.VariantDissolve)
                death.flags |= DeathFlagBlackPhantom;
            Vector2 direction = policy != null ? policy.direction : actor.healthHaver.lastIncurredDamageDirection;
            if (direction == Vector2.zero) death.flags |= DeathFlagZeroCorpseDirection;
            if ((death.tintFlags & EnemyDeathProfiles.TintDeathTint) == 0) return;
            List<GameActorEffect> effects = (List<GameActorEffect>)CorpseActiveEffects.GetValue(actor);
            foreach (GameActorEffect effect in effects)
                if (effect.AppliesDeathTint)
                {
                    death.flags |= DeathFlagEffectTint;
                    break;
                }
        }

        private void PresentBlackPhantomDeath(AIActor actor, EnemyDeathDescriptor? descriptor)
        {
            if (!descriptor.HasValue || (descriptor.Value.flags & DeathFlagBlackPhantom) == 0) return;
            if (GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.LOW
                && GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.VERY_LOW && actor.sprite != null)
            {
                Vector3 minimum = actor.sprite.WorldBottomLeft.ToVector3ZisY();
                Vector3 maximum = actor.sprite.WorldTopRight.ToVector3ZisY();
                Vector3 inset = (maximum - minimum) * .15f;
                minimum += inset;
                maximum -= inset;
                int particles = Mathf.CeilToInt(40f * (maximum.x - minimum.x) * (maximum.y - minimum.y));
                GlobalSparksDoer.DoRandomParticleBurst(particles, minimum, maximum, Vector3.up / 2f,
                    120f, .2f, null, UnityEngine.Random.Range(1f, 1.65f), null,
                    GlobalSparksDoer.SparksType.BLACK_PHANTOM_SMOKE);
            }
            actor.PlayEffectOnActor(ResourceCache.Acquire("Global VFX/VFX_BlackPhantomDeath") as GameObject,
                Vector3.zero, false);
        }

        bool DemonWallDeathTransport.IHost.IsClient { get { return IsClient; } }
        bool DemonWallDeathTransport.IHost.SessionStarted { get { return sessionStarted; } }
        uint DemonWallDeathTransport.IHost.SessionEpoch { get { return sessionEpoch; } }
        System.Guid DemonWallDeathTransport.IHost.WireSessionId { get { return wireSessionId; } }
        int DemonWallDeathTransport.IHost.Floor { get { return myFloor; } }
        byte DemonWallDeathTransport.IHost.Revision { get { return ProtocolRevision; } }
        bool DemonWallDeathTransport.IHost.CanCreateEnemyDummies() { return CanCreateEnemyDummies(); }
        bool DemonWallDeathTransport.IHost.IsEnemyTombstoned(int id) { return IsEnemyTombstoned(id); }
        AIActor DemonWallDeathTransport.IHost.ResolveEnemyResourcePrefab(string identity) { return ResolveEnemyResourcePrefab(identity); }
        void DemonWallDeathTransport.IHost.LogBoth(string message) { LogBoth(message); }

        private static DemonWallDeathTransport.Replica ReadDemonWallReplica(EnemyState state)
        {
            return state == null ? new DemonWallDeathTransport.Replica()
                : new DemonWallDeathTransport.Replica { Identity = state, Floor = state.floor, Actor = state.actor, Net = state.net };
        }

        bool DemonWallDeathTransport.IHost.TryGetReplica(int id, out DemonWallDeathTransport.Replica replica)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            replica = ReadDemonWallReplica(state);
            return found;
        }

        private void HandleDemonWallDeath(byte[] data) { demonWallDeathHostState.Binding.Receive(this, data); }
        private bool TryRetainDemonWallDeath(int id, EnemyState state)
        {
            return demonWallDeathHostState.Binding.TryRetain(this, id, ReadDemonWallReplica(state));
        }
        private void TickDemonWallDeathStreams() { demonWallDeathHostState.Binding.TickStreams(this); }
        private void ClearDemonWallDeathStreams() { demonWallDeathHostState.Binding.ClearStreams(); }

        // Cache census looks up this exact holder and its actual scratch list by name.
        private sealed class DemonWallDeathHostState
        {
            internal readonly List<DemonWallDeathCapture> demonWallSendOrder = new List<DemonWallDeathCapture>(32);
            internal readonly DemonWallDeathBinding<DemonWallDeathCapture> Binding;

            internal DemonWallDeathHostState()
            {
                Binding = new DemonWallDeathBinding<DemonWallDeathCapture>(demonWallSendOrder);
            }
        }

        private readonly DemonWallDeathHostState demonWallDeathHostState = new DemonWallDeathHostState();

        private struct DemonWallDeathSendAdapter : DemonWallDeathHost<DemonWallDeathCapture>.IAdapter
        {
            private readonly EtgMultiplayerPlugin plugin;

            internal DemonWallDeathSendAdapter(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }

            public void CollectPeers(PeerHandle[] slots)
            {
                foreach (var pair in plugin.peers)
                    if (pair.Key.IsValid && pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= 3
                        && pair.Value.lastRx < PeerTimeout)
                        slots[pair.Value.assignedSlot - 1] = pair.Key;
            }

            public DemonWallDeathHost<DemonWallDeathCapture>.Capture ReadCapture(DemonWallDeathCapture capture)
            {
                return new DemonWallDeathHost<DemonWallDeathCapture>.Capture
                {
                    id = capture.id, frame = capture.frame, materialKey = capture.materialKey,
                    sequence = capture.sequence, updatedAt = capture.updatedAt, packet = capture.packet,
                    encodedSequence = capture.encodedSequence, encodedAt = capture.encodedAt,
                    sentSequence = capture.sentSequence, attemptedSequence = capture.attemptedSequence
                };
            }

            public void StorePacket(DemonWallDeathCapture capture, byte[] packet)
            {
                capture.packet = packet;
                if (packet == null) return;
                capture.encodedSequence = capture.sequence;
                capture.encodedAt = capture.updatedAt;
            }

            public void ResetSent(DemonWallDeathCapture capture, int peer) { capture.sentSequence[peer] = 0; }

            public void ResetAttempts(DemonWallDeathCapture capture)
            {
                System.Array.Clear(capture.attemptedSequence, 0, capture.attemptedSequence.Length);
            }

            public SendResult Send(byte[] packet, PeerHandle peer) { return plugin.TrySendWorldPacketToPeer(packet, peer); }
            public void EndCapture(DemonWallDeathCapture capture) { EndDemonWallDeathCapture(capture); }
            public void LogFailure(System.Exception error) { plugin.LogBoth("DemonWall death send failed: " + error); }
        }

        private void TickDemonWallDeathSender()
        {
            demonWallDeathHostState.Binding.TickSender(EnsureDemonWallCaptureScope(), demonWallDeathCaptures, workGovernor,
                ProtocolRevision, new DemonWallDeathSendAdapter(this));
        }

        private void ClearDemonWallDeathSender()
        {
            demonWallDeathHostState.Binding.ClearSender();
        }
    }
}

#if !ETGM_DIFFICULTY_OFFLINE_TEST
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly EtgMultiplayer.NetworkPresentationUi networkPresentationUi = new EtgMultiplayer.NetworkPresentationUi();

        private void SyncNetworkPanelInputLock()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController want = panelOpen && gm != null && !gm.IsLoadingLevel ? gm.PrimaryPlayer : null;
            EtgMultiplayer.NetworkPresentationUi.SyncInput(want, ref panelInputLockedPlayer, NetworkPanelInputSource);
        }

        private static bool TryGetBraveInput(int playerIdx, out BraveInput input)
        { return EtgMultiplayer.NetworkPresentationUi.TryGetBraveInput(playerIdx, out input); }

        private static bool TryGetBraveInput(PlayerController player, out BraveInput input)
        { return EtgMultiplayer.NetworkPresentationUi.TryGetBraveInput(player, out input); }

        private void ReleaseNetworkPanelInputLock()
        { EtgMultiplayer.NetworkPresentationUi.ReleaseInput(ref panelInputLockedPlayer, NetworkPanelInputSource); }

        internal bool suppressSystemClock;

        private void DrawSystemClock()
        { networkPresentationUi.DrawSystemClock(new NetworkUiHost(this)); }

        private void DrawSystemClockAboveSeqPast()
        { networkPresentationUi.DrawSystemClockAboveSeqPast(new NetworkUiHost(this)); }

        private bool loggedPlayerStructure { get { return networkPresentationUi.loggedPlayerStructure; } }

        private bool? lastLocalFlip { get { return networkPresentationUi.lastLocalFlip; } }

        private void TickFlipMonitor()
        { networkPresentationUi.TickFlipMonitor(new NetworkUiHost(this)); }

        private const float GhostFloorMismatchGraceSeconds = EtgMultiplayer.NetworkPresentationUi.GhostFloorMismatchGraceSeconds;

        private const float GhostDestroyGraceSeconds = EtgMultiplayer.NetworkPresentationUi.GhostDestroyGraceSeconds;

        private float PeerFloorMismatchSeconds(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer peer, bool sameFloor)
        { return networkPresentationUi.PeerFloorMismatchSeconds(new NetworkUiHost(this), peer, sameFloor); }

        private void TickGhosts(float dt)
        { networkPresentationUi.TickGhosts(new NetworkUiHost(this), dt); }

        internal sealed class GhostCostume
        {
            public tk2dSpriteAnimation baseLibrary;
            public tk2dSpriteAnimation altLibrary;
            public tk2dSpriteAnimation shipCorpseLibrary;
            public bool altApplied;
            public byte overrideApplied;
            public byte character;
        }

        private long costumeSwaps { get { return networkPresentationUi.costumeSwaps; } }

        private long costumeMissing { get { return networkPresentationUi.costumeMissing; } }

        private int PeerSlotForKey(int key)
        { return networkPresentationUi.PeerSlotForKey(new NetworkUiHost(this), key); }

        private bool GhostWantsShip()
        { return networkPresentationUi.GhostWantsShip(new NetworkUiHost(this)); }

        private static string GhostShape(global::UnityEngine.GameObject go)
        { return EtgMultiplayer.NetworkPresentationUi.GhostShape(go); }

        private static string ShipCompare(global::tk2dBaseSprite ghost)
        { return EtgMultiplayer.NetworkPresentationUi.ShipCompare(ghost); }

        private static void DescribeShipSprite(global::System.Text.StringBuilder sb, global::tk2dBaseSprite s)
        { EtgMultiplayer.NetworkPresentationUi.DescribeShipSprite(sb, s); }

        private global::UnityEngine.GameObject MakeGhost(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p)
        { return networkPresentationUi.MakeGhost(new NetworkUiHost(this), p); }

        private global::UnityEngine.GameObject MakeFallbackGhost(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p)
        { return networkPresentationUi.MakeFallbackGhost(new NetworkUiHost(this), p); }

        private global::tk2dSpriteAnimation pilotPoseLibrary { get { return networkPresentationUi.pilotPoseLibrary; } }

        private tk2dSpriteAnimation PilotPoseLibrary { get { return networkPresentationUi.PilotPoseLibrary; } }

        private static global::tk2dSpriteAnimationClip NamedPoseClip(global::tk2dSpriteAnimationClip[] clips, string name)
        { return EtgMultiplayer.NetworkPresentationUi.NamedPoseClip(clips, name); }

        private void DriveGhostAnimation(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, int key, global::UnityEngine.GameObject go)
        { networkPresentationUi.DriveGhostAnimation(new NetworkUiHost(this), p, key, go); }

        private long remoteOverrideColorApplied { get { return networkPresentationUi.remoteOverrideColorApplied; } }

        private long remoteOverrideColorMissing { get { return networkPresentationUi.remoteOverrideColorMissing; } }

        private long remoteOverrideColorChanges { get { return networkPresentationUi.remoteOverrideColorChanges; } }

        private long remoteFlatColorApplied { get { return networkPresentationUi.remoteFlatColorApplied; } }

        private long remoteFlatColorMissing { get { return networkPresentationUi.remoteFlatColorMissing; } }

        private long remoteFlatColorChanges { get { return networkPresentationUi.remoteFlatColorChanges; } }

        private const float GhostFrameNudgeSeconds = EtgMultiplayer.NetworkPresentationUi.GhostFrameNudgeSeconds;

        private long ghostFrameNudges { get { return networkPresentationUi.ghostFrameNudges; } }

        private long ghostFrameWouldRestart { get { return networkPresentationUi.ghostFrameWouldRestart; } }

        private void ApplyRemoteOverrideColor(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, global::tk2dBaseSprite body)
        { networkPresentationUi.ApplyRemoteOverrideColor(new NetworkUiHost(this), p, body); }

        private static void RestoreRemoteGhostFormMaterial(global::EtgMultiplayer.RemotePresentation presentation)
        { EtgMultiplayer.NetworkPresentationUi.RestoreRemoteGhostFormMaterial(presentation); }

        private static global::tk2dSpriteAnimator PrefabBodyAnimator(global::UnityEngine.GameObject prefab)
        { return EtgMultiplayer.NetworkPresentationUi.PrefabBodyAnimator(prefab); }

        private bool ApplyRemoteCostume(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, global::tk2dSpriteAnimator anim)
        { return networkPresentationUi.ApplyRemoteCostume(new NetworkUiHost(this), p, anim); }

        private void ClearGhosts()
        { networkPresentationUi.ClearGhosts(new NetworkUiHost(this)); }

        private void EnforceWindowArrangement()
        { networkPresentationUi.EnforceWindowArrangement(new NetworkUiHost(this)); }

        private bool TryConsumeNetworkPanelEscape()
        { return networkPresentationUi.TryConsumeNetworkPanelEscape(new NetworkUiHost(this)); }

        private void CommitRebindKey(int target, global::UnityEngine.KeyCode pressed)
        { networkPresentationUi.CommitRebindKey(new NetworkUiHost(this), target, pressed); }

        private bool panelDiagnosticsOpen { get { return networkPresentationUi.panelDiagnosticsOpen; } }

        private static bool PanelToggle(bool selected, string label)
        { return EtgMultiplayer.NetworkPresentationUi.PanelToggle(selected, label); }

        private void DrawPanel(int id)
        { networkPresentationUi.DrawPanel(new NetworkUiHost(this), id); }

        internal struct NetworkUiHost
        {
            private readonly EtgMultiplayerPlugin owner;
            internal NetworkUiHost(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal bool OverlayVisible { get { return owner.seqPastOverlayPhase != SeqPastOverlayPhase.Hidden; } }
            internal bool IsDowned(int slot) { CoopLife life; return owner.coopLives.TryGetValue(slot, out life) && life.downed; }

            internal global::BepInEx.Configuration.ConfigFile Config { get { return owner.Config; } }
            internal static void ApplyGhostShipRotation(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, global::tk2dBaseSprite shipSpr, bool isDodgeRolling) { EtgMultiplayerPlugin.ApplyGhostShipRotation(p, shipSpr, isDodgeRolling); }
            internal bool BeginClientConnection(string address) { return owner.BeginClientConnection(address); }
            internal void BeginUnifiedHostSession(string source) { owner.BeginUnifiedHostSession(source); }
            internal int boundPort { get { return owner.boundPort; } set { owner.boundPort = value; } }
            internal static byte[] BuildPlayerStatePacket(byte slot, global::UnityEngine.Vector3 pos, byte flags, byte clipIdx, byte frameIdx, byte sprX, ushort floor, uint seq, uint sourceTick, byte[] buffer = null) { return EtgMultiplayerPlugin.BuildPlayerStatePacket(slot, pos, flags, clipIdx, frameIdx, sprX, floor, seq, sourceTick, buffer); }
            internal void CancelLobbyStart() { owner.CancelLobbyStart(); }
            internal global::BepInEx.Configuration.ConfigEntry<global::UnityEngine.KeyCode> cfgDropInfoToggleKey { get { return owner.cfgDropInfoToggleKey; } set { owner.cfgDropInfoToggleKey = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<bool> cfgHighlightSelf { get { return owner.cfgHighlightSelf; } set { owner.cfgHighlightSelf = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<bool> cfgHighlightTeammates { get { return owner.cfgHighlightTeammates; } set { owner.cfgHighlightTeammates = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<global::UnityEngine.KeyCode> cfgInviteKey { get { return owner.cfgInviteKey; } set { owner.cfgInviteKey = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<global::UnityEngine.KeyCode> cfgPickupCycleKey { get { return owner.cfgPickupCycleKey; } set { owner.cfgPickupCycleKey = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<bool> cfgRemotePlayerArrivalExtrapolation { get { return owner.cfgRemotePlayerArrivalExtrapolation; } set { owner.cfgRemotePlayerArrivalExtrapolation = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<bool> cfgRemotePlayout { get { return owner.cfgRemotePlayout; } set { owner.cfgRemotePlayout = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<float> cfgSendRateHz { get { return owner.cfgSendRateHz; } set { owner.cfgSendRateHz = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<global::UnityEngine.KeyCode> cfgShareKey { get { return owner.cfgShareKey; } set { owner.cfgShareKey = value; } }
            internal global::BepInEx.Configuration.ConfigEntry<global::UnityEngine.KeyCode> cfgToggleKey { get { return owner.cfgToggleKey; } set { owner.cfgToggleKey = value; } }
            internal void ClearEnemies() { owner.ClearEnemies(); }
            internal void ClearGhostCorpses() { owner.ClearGhostCorpses(); }
            internal void ClearGhostMinimapIcons() { owner.ClearGhostMinimapIcons(); }
            internal void ClearGhostShots(int slot = -1) { owner.ClearGhostShots(slot); }
            internal void ClearPeerState() { owner.ClearPeerState(); }
            internal void ClearPlayerCardboardGhosts() { owner.ClearPlayerCardboardGhosts(); }
            internal void ClearPlayerCheeseGhosts() { owner.ClearPlayerCheeseGhosts(); }
            internal void ClearShadowPlayers() { owner.ClearShadowPlayers(); }
            internal global::EtgMultiplayer.CoopRecoveryInteractionCore coopRecoveryInteraction { get { return owner.coopRecoveryInteraction; } }
            internal int CountAssigned() { return owner.CountAssigned(); }
            internal bool DebugGodModeSelected { get { return owner.DebugGodModeSelected; } }
            internal bool DebugModeEnabled { get { return owner.DebugModeEnabled; } }
            internal void DestroyShadowPeer(int slot) { owner.DestroyShadowPeer(slot); }
            internal void DetachPlayerCheeseGhost(int slot) { owner.DetachPlayerCheeseGhost(slot); }
            internal void DisposeAllRemoteGunVisuals(string reason) { owner.DisposeAllRemoteGunVisuals(reason); }
            internal void DrawDepartedSeatReleaseControls() { owner.DrawDepartedSeatReleaseControls(); }
            internal bool DropInfoEnabled { get { return owner.DropInfoEnabled; } }
            internal global::UnityEngine.KeyCode DropInfoToggleKey { get { return owner.DropInfoToggleKey; } }
            internal static global::tk2dBaseSprite FindBodySprite(global::UnityEngine.GameObject ghost) { return EtgMultiplayerPlugin.FindBodySprite(ghost); }
            internal static byte FlagAltCostume { get { return EtgMultiplayerPlugin.FlagAltCostume; } }
            internal static byte FlagFlipX { get { return EtgMultiplayerPlugin.FlagFlipX; } }
            internal static byte FlagPilotPose { get { return EtgMultiplayerPlugin.FlagPilotPose; } }
            internal bool gameOverRequested { get { return owner.gameOverRequested; } set { owner.gameOverRequested = value; } }
            internal global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.GhostBody> ghostBodies { get { return owner.ghostBodies; } }
            internal global::EtgMultiplayer.GhostBody GhostBodyFor(int key, global::UnityEngine.GameObject ghost) { return owner.GhostBodyFor(key, ghost); }
            internal global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EtgMultiplayerPlugin.GhostCostume> ghostCostumes { get { return owner.ghostCostumes; } }
            internal static global::UnityEngine.Color GhostFormColor { get { return EtgMultiplayerPlugin.GhostFormColor; } }
            internal global::System.Collections.Generic.Dictionary<int, byte> ghostIdentity { get { return owner.ghostIdentity; } }
            internal global::System.Collections.Generic.Dictionary<int, global::UnityEngine.GameObject> ghostMinimapIcons { get { return owner.ghostMinimapIcons; } }
            internal float ghostPokeLogAt { get { return owner.ghostPokeLogAt; } set { owner.ghostPokeLogAt = value; } }
            internal global::System.Collections.Generic.Dictionary<int, global::UnityEngine.GameObject> ghosts { get { return owner.ghosts; } }
            internal float ghostShipLogAt { get { return owner.ghostShipLogAt; } set { owner.ghostShipLogAt = value; } }
            internal global::System.Collections.Generic.HashSet<int> ghostShips { get { return owner.ghostShips; } }
            internal bool HasManualPeer { get { return owner.HasManualPeer; } set { owner.HasManualPeer = value; } }
            internal bool HighlightTeammates { get { return owner.HighlightTeammates; } }
            internal bool hostContinuationPending { get { return owner.hostContinuationPending; } }
            internal int hostFloorCounter { get { return owner.hostFloorCounter; } }
            internal bool hosting { get { return owner.hosting; } }
            internal bool HostResumeRosterPending { get { return owner.HostResumeRosterPending; } }
            internal static global::System.IntPtr HWND_BOTTOM { get { return EtgMultiplayerPlugin.HWND_BOTTOM; } }
            internal static global::UnityEngine.Vector3 InterpEntityHistory(global::EtgMultiplayer.PositionSampleHistory history, global::UnityEngine.Vector3 prev, global::UnityEngine.Vector3 net, float lastPacketTime, float interval) { return EtgMultiplayerPlugin.InterpEntityHistory(history, prev, net, lastPacketTime, interval); }
            internal string ipField { get { return owner.ipField; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal global::System.Collections.Generic.Dictionary<int, double> lastFlashDamage { get { return owner.lastFlashDamage; } }
            internal bool lastLocalValid { get { return owner.lastLocalValid; } set { owner.lastLocalValid = value; } }
            internal void LeaveNetworkSession(string reason, bool notifyPeers) { owner.LeaveNetworkSession(reason, notifyPeers); }
            internal global::EtgMultiplayer.LinkState link { get { return owner.link; } }
            internal string linkError { get { return owner.linkError; } }
            internal bool listenFailed { get { return owner.listenFailed; } set { owner.listenFailed = value; } }
            internal bool LobbyAdmissionsClear() { return owner.LobbyAdmissionsClear(); }
            internal bool LobbyCharactersKnown() { return owner.LobbyCharactersKnown(); }
            internal uint lobbyEpoch { get { return owner.lobbyEpoch; } }
            internal byte lobbyFoyerMask { get { return owner.lobbyFoyerMask; } }
            internal byte lobbyMembers { get { return owner.lobbyMembers; } }
            internal global::EtgMultiplayer.LobbyPanelInputSessionCore lobbyPanelInput { get { return owner.lobbyPanelInput; } }
            internal byte lobbyReady { get { return owner.lobbyReady; } }
            internal bool lobbyReadyPending { get { return owner.lobbyReadyPending; } }
            internal bool lobbyReturning { get { return owner.lobbyReturning; } set { owner.lobbyReturning = value; } }
            internal byte lobbyStage { get { return owner.lobbyStage; } }
            internal bool LocalFoyerReady() { return owner.LocalFoyerReady(); }
            internal global::BepInEx.Logging.ManualLogSource Log { get { return owner.Log; } set { owner.Log = value; } }
            internal void LogBoth(string msg) { owner.LogBoth(msg); }
            internal static string MenuText(string english, string chinese) { return EtgMultiplayerPlugin.MenuText(english, chinese); }
            internal global::System.Collections.Generic.Dictionary<int, bool> metalSkinLast { get { return owner.metalSkinLast; } }
            internal global::System.Collections.Generic.Dictionary<int, global::UnityEngine.Shader> metalSkinOriginalShader { get { return owner.metalSkinOriginalShader; } }
            internal static string MultiplayerKeyLabel(int target) { return EtgMultiplayerPlugin.MultiplayerKeyLabel(target); }
            internal int myFloor { get { return owner.myFloor; } }
            internal byte mySlot { get { return owner.mySlot; } }
            internal int nativeRebindTarget { get { return owner.nativeRebindTarget; } set { owner.nativeRebindTarget = value; } }
            internal global::UnityEngine.Vector2 networkPanelScroll { get { return owner.networkPanelScroll; } set { owner.networkPanelScroll = value; } }
            internal void OnSessionStartPressed() { owner.OnSessionStartPressed(); }
            internal static byte OverrideAnimNone { get { return EtgMultiplayerPlugin.OverrideAnimNone; } }
            internal bool panelOpen { get { return owner.panelOpen; } }
            internal bool pastSceneActive { get { return owner.pastSceneActive; } set { owner.pastSceneActive = value; } }
            internal bool pastSceneIsPilot { get { return owner.pastSceneIsPilot; } set { owner.pastSceneIsPilot = value; } }
            internal global::System.Collections.Generic.Dictionary<int, float> peerFloorMismatchSince { get { return owner.peerFloorMismatchSince; } }
            internal static bool PlayablePoseClip(global::tk2dSpriteAnimationClip clip) { return EtgMultiplayerPlugin.PlayablePoseClip(clip); }
            internal long playoutExtrapolatedFrames { get { return owner.playoutExtrapolatedFrames; } set { owner.playoutExtrapolatedFrames = value; } }
            internal long playoutInterpolatedFrames { get { return owner.playoutInterpolatedFrames; } set { owner.playoutInterpolatedFrames = value; } }
            internal long playoutLegacyFrames { get { return owner.playoutLegacyFrames; } set { owner.playoutLegacyFrames = value; } }
            internal static int PoseClipIndexByName(global::tk2dSpriteAnimationClip[] clips, string name) { return EtgMultiplayerPlugin.PoseClipIndexByName(clips, name); }
            internal global::EtgMultiplayer.RemotePresentation PresentationFor(int slot) { return owner.PresentationFor(slot); }
            internal void PruneRemoteGunVisuals() { owner.PruneRemoteGunVisuals(); }
            internal void RefreshKeyConflicts() { owner.RefreshKeyConflicts(); }
            internal void ReleaseAllScarfMesh() { owner.ReleaseAllScarfMesh(); }
            internal void ReleaseMinimapMarkers() { owner.ReleaseMinimapMarkers(); }
            internal void ReleasePresentation(int slot) { owner.ReleasePresentation(slot); }
            internal static int RemoteFlatColorId { get { return EtgMultiplayerPlugin.RemoteFlatColorId; } }
            internal static int RemoteOverrideColorId { get { return EtgMultiplayerPlugin.RemoteOverrideColorId; } }
            internal global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer> remotePlayers { get { return owner.remotePlayers; } }
            internal bool RemotePoseFresh(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p) { return owner.RemotePoseFresh(p); }
            internal global::System.Collections.Generic.Dictionary<int, global::EtgMultiplayer.RemotePresentation> remotePresentations { get { return owner.remotePresentations; } }
            internal static int RemoteSpecialFlagsId { get { return EtgMultiplayerPlugin.RemoteSpecialFlagsId; } }
            internal static global::tk2dSpriteAnimation ResolveOverrideAnimationLibrary(byte kind) { return EtgMultiplayerPlugin.ResolveOverrideAnimationLibrary(kind); }
            internal void RestoreLocalOutline() { owner.RestoreLocalOutline(); }
            internal void RetirePlayerCardboardGhost(int slot) { owner.RetirePlayerCardboardGhost(slot); }
            internal void RetirePlayerCheeseGhost(int slot) { owner.RetirePlayerCheeseGhost(slot); }
            internal void ReturnTeamToLobbyForRuleEdit() { owner.ReturnTeamToLobbyForRuleEdit(); }
            internal global::System.Collections.Generic.List<int> scratchDeadIds { get { return owner.scratchDeadIds; } }
            internal global::System.Collections.Generic.List<int> scratchOrphanGhostIds { get { return owner.scratchOrphanGhostIds; } }
            internal global::EtgMultiplayer.SendResult SendTo(byte[] pkt, global::EtgMultiplayer.PeerHandle to) { return owner.SendTo(pkt, to); }
            internal global::EtgMultiplayer.SessionAuthorityCore sessionAuthority { get { return owner.sessionAuthority; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal void SetDebugGodMode(bool enabled) { owner.SetDebugGodMode(enabled); }
            internal void SetDropInfoPanelEnabled(bool enabled) { owner.SetDropInfoPanelEnabled(enabled); }
            internal void SetOwnLobbyReady(bool desired) { owner.SetOwnLobbyReady(desired); }
            internal bool settlementFinalized { get { return owner.settlementFinalized; } }
            internal bool settlementPending { get { return owner.settlementPending; } }
            internal global::System.Collections.Generic.Dictionary<int, global::UnityEngine.Texture> shipPalettes { get { return owner.shipPalettes; } }
            internal global::System.Collections.Generic.Dictionary<int, global::UnityEngine.Shader> shipShaders { get { return owner.shipShaders; } }
            internal void ShowKeyConflict(int target) { owner.ShowKeyConflict(target); }
            internal static global::UnityEngine.Color SlotColor(int slot) { return EtgMultiplayerPlugin.SlotColor(slot); }
            internal bool SteamHasLobby { get { return owner.SteamHasLobby; } }
            internal bool SteamInviteFromGame() { return owner.SteamInviteFromGame(); }
            internal string SteamRoomSummary() { return owner.SteamRoomSummary(); }
            internal string SteamRosterText() { return owner.SteamRosterText(); }
            internal bool suppressSystemClock { get { return owner.suppressSystemClock; } set { owner.suppressSystemClock = value; } }
            internal void SyncNetworkPanelInputLock() { owner.SyncNetworkPanelInputLock(); }
            internal void TickGhostCorpses() { owner.TickGhostCorpses(); }
            internal void TickMinimapMarkers(float dt) { owner.TickMinimapMarkers(dt); }
            internal int TickPresentation(float dt) { return owner.TickPresentation(dt); }
            internal void TickShadowPlayer(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, global::UnityEngine.GameObject ghost) { owner.TickShadowPlayer(p, ghost); }
            internal bool TryGetLocalPlayerPosition(out global::UnityEngine.Vector3 pos) { return owner.TryGetLocalPlayerPosition(out pos); }
            internal global::EtgMultiplayer.UdpTransport udpTransport { get { return owner.udpTransport; } }
            internal void UpdateRemoteGunVisual(global::EtgMultiplayer.EtgMultiplayerPlugin.Peer peer, global::UnityEngine.GameObject ghost) { owner.UpdateRemoteGunVisual(peer, ghost); }
            internal bool verboseLogs { get { return owner.verboseLogs; } set { owner.verboseLogs = value; } }
            internal global::EtgMultiplayer.VersionBadge versionBadgeTailState { get { return owner.versionBadgeTailState; } }
            internal bool wantWindow { get { return owner.wantWindow; } set { owner.wantWindow = value; } }
            internal bool wantWindowPosition { get { return owner.wantWindowPosition; } set { owner.wantWindowPosition = value; } }
            internal static float WindowForceSeconds { get { return EtgMultiplayerPlugin.WindowForceSeconds; } }
            internal bool windowPlacedLogged { get { return owner.windowPlacedLogged; } set { owner.windowPlacedLogged = value; } }
            internal bool windowPlaceFailLogged { get { return owner.windowPlaceFailLogged; } set { owner.windowPlaceFailLogged = value; } }
            internal int winH { get { return owner.winH; } set { owner.winH = value; } }
            internal int winW { get { return owner.winW; } set { owner.winW = value; } }
            internal int winX { get { return owner.winX; } set { owner.winX = value; } }
            internal int winY { get { return owner.winY; } set { owner.winY = value; } }
            internal byte[] WrapPosePacket(byte[] inner, ushort floor) { return owner.WrapPosePacket(inner, floor); }
        }
    }
}
#endif
