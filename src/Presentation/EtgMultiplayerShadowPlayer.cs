using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : PlayerOutlines.IView
    {
        // These two names are also used by lobby and scenario consumers on the plugin instance.
        private string localPlayerName;
        private readonly Dictionary<int, string> playerNames = new Dictionary<int, string>();
        private readonly PlayerNamePresentation.State namePresentation = new PlayerNamePresentation.State();
        private static readonly string[] slotLabels = PlayerNamePresentation.SlotLabels;
        private const byte MsgPlayerName = PlayerNamePresentation.MsgPlayerName;
        private const int PlayerNameMaxBytes = PlayerNamePresentation.PlayerNameMaxBytes;
        private const float DisconnectBannerGrace = PlayerNamePresentation.DisconnectBannerGrace;
        private PlayerNamePresentation.NoticeClickBlockClockCore noticeClickBlockClock { get { return namePresentation.NoticeClock; } }
        private PlayerOutlines playerOutlines { get { return namePresentation.Outlines; } }
        private bool playerNameAnnounced { get { return namePresentation.Announced; } }
        private float playerNameSendTimer { get { return namePresentation.SendTimer; } }

        internal struct PlayerNamePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal PlayerNamePort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const uint PacketMagic = Magic;
            internal const byte Revision = ProtocolRevision;
            internal const int MaxGuestSlots = MaxPeers;
            internal const float Radius = RescueRadius;
            internal int BoundPort { get { return owner.boundPort; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal int ClientSlot { get { return owner.mySlot; } }
            internal int LocalSlot { get { return owner.IsClient ? owner.mySlot : 0; } }
            internal bool SettlementVisible { get { return owner.settlementVisible; } }
            internal bool LocalDowned { get { return owner.localDowned; } }
            internal bool RescueUiBusy { get { return owner.settlementPending || owner.settlementFinalized || owner.panelOpen; } }
            internal bool HighlightSelf { get { return owner.cfgHighlightSelf != null && owner.cfgHighlightSelf.Value; } }
            internal bool Connected { get { return owner.link == LinkState.Connected; } }
            internal void Log(string message) { owner.LogBoth(message); }
            internal void SendToHost(byte[] packet) { owner.SendWorldPacket(packet, owner.manualPeer); }
            internal void Broadcast(byte[] packet) { owner.BroadcastWorldPacket(packet); }
            internal void Relay(byte[] packet) { owner.RelayPlayerName(packet); }
            internal string Name(int slot) { return owner.DisplayName(slot); }
            internal static string Text(string english, string chinese) { return MenuText(english, chinese); }
            internal float Scale() { return owner.HudScale(); }
            internal void Leave() { owner.LeaveMultiplayerToMainMenu(); }
            internal bool IsReserved(int slot) { return owner.ParticipantSlotReserved(slot); }

            internal bool TryHostPeerAge(int slot, out float age)
            {
                foreach (Peer peer in owner.peers.Values)
                    if (peer.assignedSlot == slot) { age = peer.lastRx; return true; }
                age = 0f;
                return false;
            }

            internal bool TryRemotePeerAge(int slot, out float age)
            {
                Peer remote;
                if (owner.remotePlayers.TryGetValue(slot, out remote)) { age = remote.lastRx; return true; }
                age = 0f;
                return false;
            }

            // Keep the private CoopLife binding and its native enumeration order here.
            internal void DrawDownedAnchors(GameManager gm, Vector2 here)
            {
                foreach (KeyValuePair<int, CoopLife> pair in owner.coopLives)
                {
                    if (pair.Key == LocalSlot || !pair.Value.downed) continue;
                    Vector2 there;
                    if (owner.TryCoopAnchor(pair.Key, out there))
                        PlayerNamePresentation.DrawRescueAnchor(this, gm, here, there);
                }
            }

            internal bool TryHintRect(Camera camera, Vector2 there, out Rect hint, out float scale)
            {
                Vector2 screen;
                if (!WorldToHud(camera, there, out screen)) { hint = default(Rect); scale = 0f; return false; }
                Rect hudRect = CameraHudRect(camera);
                scale = owner.HudScale();
                Rect label, progress;
                CoopHudRects(screen, hudRect, scale, out label, out progress, out hint);
                return true;
            }

            internal void BindLocalOutline(PlayerController player, int slot)
            {
                owner.playerOutlines.TickLocalOutline(owner, player, slot, RemoteOverrideColorId);
            }
        }

        private void InitializePlayerName() { PlayerNamePresentation.InitializePlayerName(new PlayerNamePort(this), ref localPlayerName); }
        private static string SanitizePlayerName(string name) { return PlayerNamePresentation.SanitizePlayerName(name); }
        private static string LoadSteamPersonaName() { return PlayerNamePresentation.LoadSteamPersonaName(); }
        private static string[] SplitVdfLine(string line) { return PlayerNamePresentation.SplitVdfLine(line); }
        private static void NamesWrite32(byte[] packet, int offset, uint value) { PlayerNamePresentation.NamesWrite32(packet, offset, value); }
        private byte[] BuildPlayerNamePacket() { return PlayerNamePresentation.BuildPlayerNamePacket(localPlayerName, IsClient ? mySlot : 0); }
        private bool IsCompletePlayerNamePacket(byte[] packet) { return PlayerNamePresentation.IsCompletePlayerNamePacket(packet); }
        private static bool IsCompletePlayerNamePacketSlice(PacketSlice packet) { return PlayerNamePresentation.IsCompletePlayerNamePacketSlice(packet); }
        private void HandlePlayerNamePacket(byte[] packet) { PlayerNamePresentation.HandlePlayerNamePacket(new PlayerNamePort(this), namePresentation, playerNames, packet); }
        private void RelayPlayerName(byte[] packet) { BroadcastWorldPacket(packet); }
        private void TickPlayerName(float dt) { PlayerNamePresentation.TickPlayerName(new PlayerNamePort(this), namePresentation, localPlayerName, dt); }
        private string DisplayName(int slot) { return PlayerNamePresentation.DisplayName(slot, IsClient ? mySlot : 0, localPlayerName, playerNames); }
        private void ClearPlayerNames() { PlayerNamePresentation.ClearPlayerNames(namePresentation, playerNames); }
        private bool SessionOverlayAllowed() { return PlayerNamePresentation.SessionOverlayAllowed(new PlayerNamePort(this)); }
        private void DrawNotices() { PlayerNamePresentation.DrawNotices(new PlayerNamePort(this), noticeClickBlockClock); }
        private string BuildDisconnectBanner(List<int> slots) { return PlayerNamePresentation.BuildDisconnectBanner(new PlayerNamePort(this), slots); }
        private bool WaitingForReconnect(int slot) { return PlayerNamePresentation.WaitingForReconnect(new PlayerNamePort(this), slot); }
        private void DrawRescueHints() { PlayerNamePresentation.DrawRescueHints(new PlayerNamePort(this)); }
        private void DrawCenteredHint(string text, Color color) { PlayerNamePresentation.DrawCenteredHint(new PlayerNamePort(this), text, color); }

        private void SetPlayerHighlights(bool self, bool team)
        {
            if (self == cfgHighlightSelf.Value && team == HighlightTeammates) return;
            if (self != cfgHighlightSelf.Value) cfgHighlightSelf.Value = self;
            if (team != HighlightTeammates) cfgHighlightTeammates.Value = team;
            try { Config.Save(); }
            catch (Exception error) { LogBoth("保存高亮开关失败: " + error.Message); }
        }

        private bool HighlightTeammates
        {
            get { return cfgHighlightTeammates == null || cfgHighlightTeammates.Value; }
        }
        bool PlayerOutlines.IView.HighlightTeammates { get { return HighlightTeammates; } }
        void PlayerOutlines.IView.MarkCold() { playerOutlineColdFrameMarker.Mark(); }
        void PlayerOutlines.IView.LogOutlineError(string message) { LogBoth(message); }

        private void TickLocalOutline() { PlayerNamePresentation.TickLocalOutline(new PlayerNamePort(this)); }
        private void RestoreLocalOutline() { playerOutlines.RestoreLocalOutline(RemoteOverrideColorId); }
        private void EnsureRemoteOutline(int slot, tk2dBaseSprite body, byte character)
        {
            playerOutlines.EnsureRemoteOutline(this, slot, body, character);
        }
        private void ReleaseRemoteOutline(int slot, string reason, bool count) { playerOutlines.ReleaseRemoteOutline(slot, reason, count); }
        private void SetRemoteOutlineVisible(int slot, bool value) { playerOutlines.SetRemoteOutlineVisible(slot, value); }
        private void RecordOutlineCpu(float ms, bool warm) { playerOutlines.RecordOutlineCpu(ms, warm); }

        // FourPlayerScenario and PerfOutlineProbe use these names on the plugin instance.
        private long outlineCreated { get { return playerOutlines.Created; } }
        private int outlineSpritesLive { get { return playerOutlines.Live; } }
        private float[] outlineCpuMs { get { return playerOutlines.Samples; } }
        private int outlineCpuCount { get { return playerOutlines.SampleCount; } }
        private int outlineCpuCursor { get { return playerOutlines.Cursor; } }
        private long outlineFrames { get { return playerOutlines.Frames; } }
        private long outlineColdFrames { get { return playerOutlines.ColdFrames; } }
        private string DescribeOutlines() { return playerOutlines.DescribeOutlines(); }

        private ConfigEntry<bool> cfgShadowPlayerGuns;

        private bool ShadowPlayerGunsEnabled
        {
            get { return cfgShadowPlayerGuns != null && cfgShadowPlayerGuns.Value && !coopPastDuelActive; }
        }

        private const string ShadowPlayerActorName = "EtgShadowPlayer";

        private static readonly HashSet<PlayerController> shadowPlayerSet =
            new HashSet<PlayerController>();
        private static readonly HashSet<Projectile> shadowProjectiles =
            new HashSet<Projectile>();
        private static readonly HashSet<BeamController> shadowBeams =
            new HashSet<BeamController>();
        // Batch 2 (#10): immutable source gun ID locked at shadow beam creation time so gun swaps
        // never misattribute an existing shadow beam in ShadowBeamEffectEnter.
        private static readonly Dictionary<BeamController, int> shadowBeamSourceGunIds =
            new Dictionary<BeamController, int>(16);
        private static readonly List<BeamController> shadowDeadBeamsScratch =
            new List<BeamController>(16);
        private static readonly HashSet<Transform> shadowRootTransforms =
            new HashSet<Transform>();
        private static readonly HashSet<Transform> shadowEntityTransforms =
            new HashSet<Transform>();
        private static int shadowProjectilesCreated;
        private static int shadowBeamsCreated;

        private static readonly FieldInfo BasicBeamReflectedBeamField =
            AccessTools.Field(typeof(BasicBeamController), "m_reflectedBeam");
        private static readonly MethodInfo GunClearBeamsMethod =
            AccessTools.Method(typeof(Gun), "ClearBeams");
        private static readonly MethodInfo ChainLightningClearLinkMethod =
            AccessTools.Method(typeof(ChainLightningModifier), "ClearLink");
        private static readonly List<BeamController> shadowDestroyBeamScratch =
            new List<BeamController>(16);
        private static readonly HashSet<BeamController> shadowDestroyBeamVisited =
            new HashSet<BeamController>();

        private static bool IsDeadShadowProjectile(Projectile p)
        {
            if (p != null) return false;
            if (!ReferenceEquals(p, null)) shadowSplitLeases.Remove(p);
            return true;
        }
        private static bool IsDeadShadowBeam(BeamController b) { return b == null; }
        private static bool IsDeadShadowTransform(Transform t) { return t == null; }

        private static void PruneDeadShadowObjects()
        {
            if (shadowProjectiles.Count > 0) shadowProjectiles.RemoveWhere(IsDeadShadowProjectile);
            if (shadowBeams.Count > 0) shadowBeams.RemoveWhere(IsDeadShadowBeam);
            if (shadowBeamSourceGunIds.Count > 0)
            {
                shadowDeadBeamsScratch.Clear();
                foreach (BeamController b in shadowBeamSourceGunIds.Keys)
                    if (b == null) shadowDeadBeamsScratch.Add(b);
                for (int i = 0; i < shadowDeadBeamsScratch.Count; i++)
                {
                    RestoreShadowPrimaryBeam(shadowDeadBeamsScratch[i]);
                    shadowBeamSourceGunIds.Remove(shadowDeadBeamsScratch[i]);
                }
                shadowDeadBeamsScratch.Clear();
            }
            if (shadowRootTransforms.Count > 0) shadowRootTransforms.RemoveWhere(IsDeadShadowTransform);
            if (shadowEntityTransforms.Count > 0) shadowEntityTransforms.RemoveWhere(IsDeadShadowTransform);
        }

        private static readonly List<UnityEngine.Object> shadowEffectFrames =
            new List<UnityEngine.Object>(16);
        private static bool creatingShadowPlayer;
        private static int shadowActionDepth;
        private static int shadowEffectDepth;

        private static readonly FieldInfo ShadowProjOnDestructionField =
            AccessTools.Field(typeof(Projectile), "OnDestruction");

        private static ExplosionData shadowSilentNoOpExplosion;
        private static readonly List<TrailController> shadowDiscardTrailsScratch =
            new List<TrailController>(8);
        private static readonly List<Renderer> shadowDiscardRenderersScratch =
            new List<Renderer>(8);
        private static bool shadowDiscardActiveShot;

        private sealed class ShadowPeerRig
        {
            public PlayerController pc;
            public GameObject root;
            public byte charIdentity;
            public Gun activeGun;
            public ushort activeGunId = NoRemoteGun;
            public bool wasFiring;
            public ushort lastPrimaryShot, lastSecondaryShot;
            public ushort primaryBeamOperation, secondaryBeamOperation;
            public float primaryBeamRestartNextAt;
            public float primaryBeamRestartBackoff;
            public bool primaryTrickAlternate;
            public Gun secondaryGun;
            public ushort secondaryGunId = NoRemoteGun;
            public bool secondaryWasFiring;
            public float secondaryBeamRestartNextAt;
            public float secondaryBeamRestartBackoff;
            public bool secondaryTrickAlternate;
            public PrimaryInbox primarySource;
            public IntVector2 lastRoomCell;
            public bool hasRoomCell;
            public FleePlayerData fallbackScareFleeData;
            public ushort fallbackScareGunId = NoRemoteGun;
            public bool fallbackScareActive;
        }

        private struct PendingPrimary
        {
            public ushort op;
            public float until;
        }

        private sealed class PrimaryInbox
        {
            public Peer peer;
            public ulong resets;
            public ushort gun = NoRemoteGun, floor, high;
            public byte character;
            public readonly Queue<PendingPrimary> q = new Queue<PendingPrimary>(8);

            public void Trim(float now)
            {
                while (q.Count != 0 && now >= q.Peek().until)
                    q.Dequeue();
            }
        }

        private readonly PrimaryInbox[] primaryInbox = new PrimaryInbox[MaxPeers + 1];

        private void ObservePrimary(Peer p, ushort floor)
        {
            if (p == null) return;
            int s = p.assignedSlot;
            if (s < 0 || s > MaxPeers) return;
            PrimaryInbox b = primaryInbox[s];
            ulong epoch = p.poseGate.Watermark.Resets;
            if (b == null || !ReferenceEquals(b.peer, p)
                || b.resets != epoch || b.character != p.charIdentity
                || b.floor != floor)
            {
                b = new PrimaryInbox
                {
                    peer = p,
                    resets = epoch,
                    floor = floor,
                    character = p.charIdentity
                };
                primaryInbox[s] = b;
            }

            ushort gun = p.remoteGunId;
            if (b.gun != gun) { b.q.Clear(); b.gun = gun; }
            if (!ShadowPlayerGunsEnabled || gun == NoRemoteGun
                || (p.remoteGunState & (16 | 32)) != 0
                || p.remotePhase == PhaseThrownOut
                || floor != (IsClient ? myFloor : hostFloorCounter))
            {
                b.q.Clear();
                return;
            }

            ushort op = p.remoteOperationId;
            if (op == 0 || (p.remoteGunState & ShadowShotBit) == 0)
                return;
            RemoteGunOperation record;
            if (!weaponsState.remoteGunOperations.TryGetValue(s, out record)
                || !ReferenceEquals(record.owner, p)
                || record.originBinding != p.originBinding
                || record.epoch != sessionEpoch || record.wireSession != wireSessionId
                || record.operationId != op) return;
            if (b.high != 0 && unchecked((short)(op - b.high)) <= 0)
                return;

            float now = Time.unscaledTime;
            b.Trim(now);
            b.high = op;
            if (b.q.Count == 8) b.q.Dequeue();
            b.q.Enqueue(new PendingPrimary { op = op, until = now + 0.5f });
        }

        private readonly Dictionary<int, ShadowPeerRig> shadowPeers =
            new Dictionary<int, ShadowPeerRig>();
        private readonly HashSet<int> shadowDriveErrorGunIds = new HashSet<int>();

        // One reference per rendered mesh ID, shared by the standard and generic paths.
        // Low 8 bits: controller type. Next 16: local (not wire) gun ID. High word: peer.
        private readonly Dictionary<ulong, HashSet<uint>> primaryBeamMeshes =
            new Dictionary<ulong, HashSet<uint>>();
        private struct HiddenShadowPrimaryBeam
        {
            public ulong group;
            public Renderer renderer;
            public Renderer impact;
            public ulong impactKey;
        }
        private static readonly Dictionary<BeamController, HiddenShadowPrimaryBeam> hiddenShadowPrimaryBeams =
            new Dictionary<BeamController, HiddenShadowPrimaryBeam>();

        private static ulong PrimaryBeamKey(int slot, int gunId, byte beamType)
        {
            return ((ulong)(uint)slot << 32) | ((uint)gunId << 8) | beamType;
        }

        private void UpdatePrimaryBeamMesh(ref ulong group, int slot, uint meshId, ushort wireGunId,
            byte beamType, byte flags, Renderer renderer)
        {
            const byte required = PlayerMeshFlagPrimaryBeam | CompatBeamMeshWire.FlagVisible;
            ulong next = 0;
            if ((flags & required) == required && beamType != 0 && renderer.enabled
                && renderer.gameObject.activeInHierarchy && renderer.sharedMaterial != null)
            {
                int gunId = FromWireGunId(wireGunId);
                if (gunId != NoRemoteGun) next = PrimaryBeamKey(slot, gunId, beamType);
            }
            if (next == group) return;
            ReleasePrimaryBeamMesh(ref group, meshId);
            if (next == 0) return;
            HashSet<uint> ids;
            if (!primaryBeamMeshes.TryGetValue(next, out ids))
                primaryBeamMeshes.Add(next, ids = new HashSet<uint>());
            group = next;
            if (ids.Add(meshId) && ids.Count == 1) SyncShadowPrimaryBeams(slot);
        }

        private void ReleasePrimaryBeamMesh(ref ulong group, uint meshId)
        {
            if (group == 0) return;
            ulong key = group;
            group = 0;
            HashSet<uint> ids;
            if (primaryBeamMeshes.TryGetValue(key, out ids) && ids.Remove(meshId) && ids.Count == 0)
            {
                primaryBeamMeshes.Remove(key);
                // The native beam may already have left ActiveBeams when its final mesh expires.
                shadowDeadBeamsScratch.Clear();
                foreach (KeyValuePair<BeamController, HiddenShadowPrimaryBeam> pair in hiddenShadowPrimaryBeams)
                    if (pair.Value.group == key) shadowDeadBeamsScratch.Add(pair.Key);
                for (int i = 0; i < shadowDeadBeamsScratch.Count; i++)
                    RestoreShadowPrimaryBeam(shadowDeadBeamsScratch[i]);
                shadowDeadBeamsScratch.Clear();
            }
        }

        private void SyncShadowPrimaryBeams(int slot)
        {
            ShadowPeerRig rig;
            if (primaryBeamMeshes.Count == 0 || !shadowPeers.TryGetValue(slot, out rig) || rig == null) return;
            SyncShadowGunPrimaryBeams(slot, rig.activeGun, 0, rig.primaryBeamOperation);
            SyncShadowGunPrimaryBeams(slot, rig.secondaryGun, 1, rig.secondaryBeamOperation);
        }

        private void SyncShadowGunPrimaryBeams(int slot, Gun gun, byte hand, ushort operation)
        {
            if (gun == null || gun.ActiveBeams == null) return;
            for (int i = 0; i < gun.ActiveBeams.Count; i++)
            {
                ModuleShootData data = gun.ActiveBeams[i];
                BeamController beam = data != null ? data.beam : null;
                byte beamType = PrimaryBeamType(beam);
                if (beam == null || beamType == 0) continue;
                int gunId;
                if (!shadowBeamSourceGunIds.TryGetValue(beam, out gunId) || gunId < 0)
                    gunId = gun.PickupObjectId;
                ulong group = PrimaryBeamKey(slot, gunId, beamType);
                if (!primaryBeamMeshes.ContainsKey(group))
                {
                    RestoreShadowPrimaryBeam(beam);
                    continue;
                }
                tk2dBaseSprite body = ResolveBeamMainSprite(beam);
                Renderer renderer = body != null ? body.renderer : null;
                HiddenShadowPrimaryBeam previous;
                if (hiddenShadowPrimaryBeams.TryGetValue(beam, out previous)
                    && (previous.renderer != renderer || previous.group != group))
                {
                    RestoreShadowPrimaryBeam(beam);
                    previous = default(HiddenShadowPrimaryBeam);
                }
                if (renderer == null || (!renderer.enabled && previous.renderer == null)) continue;
                ulong impactKey = ImpactFor(group, gun, beam, hand, operation);
                tk2dBaseSprite impact = impactKey != 0 ? BeamImpactSprite(beam) : null;
                Renderer next = impact != null ? impact.renderer : null;
                if (previous.impact != null && previous.impact != next) previous.impact.enabled = true;
                if (next != null && (next.enabled || previous.impact == next)) next.enabled = false;
                else next = null;
                hiddenShadowPrimaryBeams[beam] = new HiddenShadowPrimaryBeam { group = group, renderer = renderer, impact = next, impactKey = impactKey };
                renderer.enabled = false;
            }
        }

        private static void RestoreShadowPrimaryBeam(BeamController beam)
        {
            HiddenShadowPrimaryBeam hidden;
            if (!hiddenShadowPrimaryBeams.TryGetValue(beam, out hidden)) return;
            hiddenShadowPrimaryBeams.Remove(beam);
            // Only renderers that were originally enabled were ever registered.
            if (hidden.renderer != null) hidden.renderer.enabled = true;
            if (hidden.impact != null) hidden.impact.enabled = true;
        }

        private static void RestoreShadowGunPrimaryBeams(Gun gun)
        {
            if (hiddenShadowPrimaryBeams.Count == 0 || gun == null || gun.ActiveBeams == null) return;
            for (int i = 0; i < gun.ActiveBeams.Count; i++)
            {
                ModuleShootData data = gun.ActiveBeams[i];
                if (data != null && data.beam != null) RestoreShadowPrimaryBeam(data.beam);
            }
        }

        private static readonly FieldInfo scareEnemiesGunField =
            AccessTools.Field(typeof(ScareEnemiesModifier), "m_gun");
        private static List<AIActor> scareEnemiesScratch = new List<AIActor>();

        private bool TryFindShadowPeerForActor(PlayerController owner, out Peer peer)
        {
            peer = null;
            if (owner == null) return false;
            foreach (KeyValuePair<int, ShadowPeerRig> pair in shadowPeers)
            {
                if (pair.Value == null || !ReferenceEquals(pair.Value.pc, owner)) continue;
                peer = FindPeerBySlot(pair.Key);
                return peer != null;
            }
            return false;
        }

        // JK-47 (and other ScareEnemiesModifier guns): drive remote shadow players' reload fear on Host
        // from their synced reload state (remoteGunState bit 2 / PhaseReload), avoid clobbering another
        // player's FleePlayerData in the same room, and suppress local no-op runs on Client.
        public static bool ShadowScareEnemiesUpdatePrefix(ScareEnemiesModifier __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return false;
            if (__instance == null || __instance.FleeData == null) return false;
            Gun gun = scareEnemiesGunField != null ? scareEnemiesGunField.GetValue(__instance) as Gun : null;
            if (gun == null) gun = __instance.GetComponent<Gun>();
            if (!gun || !gun.CurrentOwner || !gun.CurrentOwner.healthHaver || !(gun.CurrentOwner is PlayerController))
                return false;
            PlayerController owner = (PlayerController)gun.CurrentOwner;
            if (owner.CurrentGun != gun || owner.CurrentRoom == null) return false;

            bool isReloading;
            if (IsShadowPlayer(owner))
            {
                Peer peer;
                isReloading = plugin.TryFindShadowPeerForActor(owner, out peer)
                    && ((peer.remoteGunState & 2) != 0 || peer.remotePhase == PhaseReload);
            }
            else
            {
                isReloading = gun.IsReloading;
            }

            bool active = !__instance.OnlyFearDuringReload || isReloading;
            __instance.FleeData.Player = owner;
            scareEnemiesScratch.Clear();
            owner.CurrentRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All, ref scareEnemiesScratch);
            if (scareEnemiesScratch == null || scareEnemiesScratch.Count == 0) return false;

            float currentAngle = gun.CurrentAngle;
            Vector2 centerPosition = owner.CenterPosition;
            for (int i = 0; i < scareEnemiesScratch.Count; i++)
            {
                AIActor actor = scareEnemiesScratch[i];
                if (actor && actor.healthHaver && actor.IsNormalEnemy && actor.IsWorthShootingAt
                    && !actor.healthHaver.IsBoss && !actor.healthHaver.IsDead && actor.behaviorSpeculator)
                {
                    bool inCone = BraveMathCollege.AbsAngleBetween(currentAngle,
                        BraveMathCollege.Atan2Degrees(actor.CenterPosition - centerPosition)) < __instance.ConeAngle;
                    if (active && inCone)
                        actor.behaviorSpeculator.FleePlayerData = __instance.FleeData;
                    else if (ReferenceEquals(actor.behaviorSpeculator.FleePlayerData, __instance.FleeData))
                        actor.behaviorSpeculator.FleePlayerData = null;
                }
            }
            scareEnemiesScratch.Clear();
            return false;
        }

        internal static bool IsShadowPlayer(GameActor actor)
        {
            PlayerController pc = actor as PlayerController;
            return pc != null && shadowPlayerSet.Contains(pc);
        }

        internal static bool IsShadowProjectile(Projectile p)
        {
            return p != null && shadowProjectiles.Contains(p);
        }

        internal static bool IsShadowBeam(BeamController b)
        {
            return b != null && shadowBeams.Contains(b);
        }

        internal static bool ShadowPlayerSuppressesDamage(HealthHaver health, string sourceName)
        {
            if (shadowActionDepth > 0 || shadowEffectDepth > 0 || sourceName == ShadowPlayerActorName)
                return true;
            return health != null && IsShadowPlayer(health.gameActor);
        }

        private static bool IsShadowAudioEmitter(GameObject emitter)
        {
            if (emitter == null) return false;
            if (shadowRootTransforms.Count == 0 && shadowEntityTransforms.Count == 0) return false;
            Transform cursor = emitter.transform;
            if (cursor == null) return false;
            for (int step = 0; step < 8 && cursor != null; step++)
            {
                if (shadowEntityTransforms.Contains(cursor) || shadowRootTransforms.Contains(cursor)) return true;
                cursor = cursor.parent;
            }
            if (cursor != null)
            {
                Transform root = cursor.root;
                if (root != null && (shadowRootTransforms.Contains(root) || shadowEntityTransforms.Contains(root))) return true;
            }
            return false;
        }

        [HarmonyPriority(Priority.First)]
        public static bool ShadowAudioSuppressPrefix(GameObject __1, ref uint __result)
        {
            if (shadowActionDepth > 0 || shadowEffectDepth > 0 || floorSweepSilentDepth > 0 || IsShadowAudioEmitter(__1))
            {
                __result = 0u;
                return false;
            }
            return true;
        }

        // A remote direct-fire pulse owns just the gun's actual root. Its ordinary
        // SpawnProjModifier children inherit the shooter, not a direct-fire ticket;
        // PlayerShots captures those separately on 0x77. Do not suppress unresolved
        // prefabs, beams (0x79), arbitrary spawn scripts, or a mixed random pool.
        private struct ShadowSplitLease
        {
            public SpawnProjModifier modifier;
            public PlayerController owner;
            public bool collision, air;
        }
        private static readonly Dictionary<Projectile, ShadowSplitLease> shadowSplitLeases =
            new Dictionary<Projectile, ShadowSplitLease>();

        private bool RelayOwnsSplitPrefab(Projectile prefab)
        {
            return prefab != null && prefab.GetType() == typeof(Projectile)
                && prefab.GetComponent<BeamController>() == null
                && ReferenceEquals(ResolvePlayerShotPrefab(DescribePlayerShot(prefab)), prefab);
        }

        private void TakeShadowCollisionSplit(Gun gun, Projectile previous, PlayerController owner)
        {
            Projectile root = gun.LastProjectile;
            if (root == null || ReferenceEquals(previous, root) || !root.enabled
                || !IsShadowPlayer(owner) || root.Owner != owner || gun.CurrentOwner != owner
                || !IsShadowProjectile(root) || root.SpawnedFromOtherPlayerProjectile
                || root.GetComponent<BeamController>() != null || shadowSplitLeases.ContainsKey(root)) return;
            SpawnProjModifier sp = root.GetComponent<SpawnProjModifier>();
            if (sp == null || sp.GetType() != typeof(SpawnProjModifier)
                || (!sp.spawnProjectilesOnCollision && !sp.spawnProjecitlesOnDieInAir)) return;
            if (sp.UsesMultipleCollisionSpawnProjectiles)
            {
                if (sp.collisionSpawnProjectiles == null || sp.collisionSpawnProjectiles.Length == 0) return;
                foreach (Projectile child in sp.collisionSpawnProjectiles)
                    if (!RelayOwnsSplitPrefab(child)) return;
            }
            else if (!RelayOwnsSplitPrefab(sp.projectileToSpawnOnCollision)) return;
            shadowSplitLeases.Add(root, new ShadowSplitLease { modifier = sp, owner = owner,
                collision = sp.spawnProjectilesOnCollision, air = sp.spawnProjecitlesOnDieInAir });
            sp.spawnProjectilesOnCollision = sp.spawnProjecitlesOnDieInAir = false;
        }

        private static void RestoreShadowSplit(Projectile root, GameActor newOwner = null)
        {
            ShadowSplitLease lease;
            if (!shadowSplitLeases.TryGetValue(root, out lease) || ReferenceEquals(lease.owner, newOwner)) return;
            shadowSplitLeases.Remove(root);
            if (lease.modifier == null) return;
            lease.modifier.spawnProjectilesOnCollision = lease.collision;
            lease.modifier.spawnProjecitlesOnDieInAir = lease.air;
        }

        internal static void ForgetShadowProjectile(Projectile p)
        {
            if (p == null) return;
            RestoreShadowSplit(p);
            shadowProjectiles.Remove(p);
            if (p.gameObject != null && p.gameObject.transform != null)
                shadowEntityTransforms.Remove(p.gameObject.transform);
            BeamController beam = p.GetComponent<BeamController>();
            if (beam != null)
            {
                RestoreShadowPrimaryBeam(beam);
                shadowBeams.Remove(beam);
            }
        }

        private void InstallShadowPlayerHooks(Harmony harmony)
        {
            int count = 0;

            MethodInfo pcStart = AccessTools.Method(typeof(PlayerController), "Start");
            if (pcStart != null)
            {
                harmony.Patch(pcStart, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowPlayerStartPrefix")));
                count++;
            }

            MethodInfo allPlayersGet = AccessTools.PropertyGetter(typeof(GameManager), "AllPlayers");
            if (allPlayersGet != null)
            {
                harmony.Patch(allPlayersGet, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowFilterAllPlayers")));
                count++;
            }

            MethodInfo getInput = AccessTools.Method(typeof(BraveInput), "GetInstanceForPlayer",
                new Type[] { typeof(int) });
            if (getInput != null)
            {
                harmony.Patch(getInput, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowInputPrefix")));
                count++;
            }

            MethodInfo pcDestroy = AccessTools.Method(typeof(PlayerController), "OnDestroy");
            if (pcDestroy != null)
            {
                harmony.Patch(pcDestroy, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowPlayerOnDestroyPrefix")));
                count++;
            }

            MethodInfo recalc = AccessTools.Method(typeof(PlayerStats), "RecalculateStats",
                new Type[] { typeof(PlayerController), typeof(bool), typeof(bool) });
            if (recalc == null) recalc = AccessTools.Method(typeof(PlayerStats), "RecalculateStats");
            if (recalc != null)
            {
                harmony.Patch(recalc, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowPlayerRecalculateStatsPrefix")));
                count++;
            }

            MethodInfo projOwnerSet = AccessTools.PropertySetter(typeof(Projectile), "Owner");
            if (projOwnerSet != null)
            {
                harmony.Patch(projOwnerSet, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileOwnerSet")));
                count++;
            }

            // Read the native distance after HandleRange, before the next Move. No per-projectile
            // delegate or timer, and no separate scan of the shadow projectile set.
            MethodInfo handleRange = AccessTools.Method(typeof(Projectile), "HandleRange", Type.EmptyTypes);
            if (handleRange != null)
            {
                harmony.Patch(handleRange, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin), "RetireSpentShadowProjectile"));
                count++;
            }

            MethodInfo onRigid = AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (onRigid != null)
            {
                harmony.Patch(onRigid,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectEnter")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectExit")));
                count++;
            }

            MethodInfo onTile = AccessTools.Method(typeof(Projectile), "OnTileCollision",
                new Type[] { typeof(CollisionData) });
            if (onTile != null)
            {
                harmony.Patch(onTile,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectEnter")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectExit")));
                count++;
            }

            MethodInfo dieInAir = AccessTools.Method(typeof(Projectile), "DieInAir",
                new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            if (dieInAir != null)
            {
                harmony.Patch(dieInAir,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectEnter")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectExit")));
                count++;
            }

            // Batch 2 (#12): dynamically scan all non-abstract BeamController subclasses across
            // loaded assemblies so custom/third-party mod beam controllers get full shadow suppression.
            MethodInfo beamEnter = typeof(ShadowBeamHooks).GetMethod("ShadowBeamEffectEnter");
            MethodInfo beamExit = typeof(ShadowBeamHooks).GetMethod("ShadowBeamEffectExit");
            int beamFailures = 0;
            List<Type> beamControllers = CollectConcreteBeamControllerTypes();
            string[] beamMethods = new string[] {
                "Update", "LateUpdatePosition", "FrameUpdate", "HandleBeamFrame" };
            for (int c = 0; c < beamControllers.Count; c++)
            {
                for (int m = 0; m < beamMethods.Length; m++)
                {
                    try
                    {
                        MethodInfo beamMethod = AccessTools.DeclaredMethod(beamControllers[c], beamMethods[m]);
                        if (beamMethod == null || beamMethod.IsAbstract || beamMethod.ContainsGenericParameters) continue;
                        harmony.Patch(beamMethod,
                            prefix: new HarmonyMethod(beamEnter),
                            finalizer: new HarmonyMethod(beamExit));
                        count++;
                    }
                    catch (Exception error)
                    {
                        if (++beamFailures <= 3)
                            LogCritical("Shadow beam prefix/finalizer failed: " + beamControllers[c].FullName
                                + "." + beamMethods[m] + ": " + error);
                    }
                }
            }
            if (beamFailures > 3) LogCritical("Shadow beam hook failures: " + beamFailures + " (first 3 shown)");

            // Batch 2 (#10): block shadow projectiles from running ChainLightningModifier updates/links
            // (eliminates ghost damage and double-drawn links when 0x79 part=33 is authoritative).
            MethodInfo chainSuppressPrefix = typeof(EtgMultiplayerPlugin).GetMethod("ShadowChainLightningPrefix");
            MethodInfo chainPostRb = AccessTools.Method(typeof(ChainLightningModifier), "PostRigidbodyUpdate");
            if (chainPostRb != null && chainSuppressPrefix != null)
            {
                harmony.Patch(chainPostRb, prefix: new HarmonyMethod(chainSuppressPrefix));
                count++;
            }
            MethodInfo chainUpdateLink = AccessTools.Method(typeof(ChainLightningModifier), "UpdateLinkToProjectile");
            if (chainUpdateLink != null && chainSuppressPrefix != null)
            {
                harmony.Patch(chainUpdateLink, prefix: new HarmonyMethod(chainSuppressPrefix));
                count++;
            }

            MethodInfo scareUpdate = AccessTools.Method(typeof(ScareEnemiesModifier), "Update");
            MethodInfo scarePrefix = typeof(EtgMultiplayerPlugin).GetMethod("ShadowScareEnemiesUpdatePrefix");
            if (scareUpdate != null && scarePrefix != null)
            {
                harmony.Patch(scareUpdate, prefix: new HarmonyMethod(scarePrefix));
                count++;
            }

            MethodInfo contKb = AccessTools.Method(typeof(KnockbackDoer), "ApplyContinuousKnockback",
                new Type[] { typeof(Vector2), typeof(float) });
            if (contKb != null)
            {
                harmony.Patch(contKb, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowKnockbackContinuousPrefix")));
                count++;
            }

            MethodInfo voidPrefix = typeof(EtgMultiplayerPlugin).GetMethod("ShadowEffectVoidPrefix");
            MethodInfo[] kbMethods = typeof(KnockbackDoer).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < kbMethods.Length; i++)
            {
                if (kbMethods[i].Name == "ApplySourcedKnockback"
                    && kbMethods[i].ReturnType == typeof(ActiveKnockbackData))
                {
                    harmony.Patch(kbMethods[i], prefix: new HarmonyMethod(
                        typeof(EtgMultiplayerPlugin).GetMethod("ShadowSourcedKnockbackPrefix")));
                    count++;
                }
                if (kbMethods[i].Name == "ApplyKnockback" && kbMethods[i].ReturnType == typeof(void))
                {
                    harmony.Patch(kbMethods[i], prefix: new HarmonyMethod(voidPrefix));
                    count++;
                }
            }

            MethodInfo minorBreak0 = AccessTools.Method(typeof(MinorBreakable), "Break", Type.EmptyTypes);
            if (minorBreak0 != null) { harmony.Patch(minorBreak0, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo minorBreak1 = AccessTools.Method(typeof(MinorBreakable), "Break", new Type[] { typeof(Vector2) });
            if (minorBreak1 != null) { harmony.Patch(minorBreak1, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo majorDmg = AccessTools.Method(typeof(MajorBreakable), "ApplyDamage");
            if (majorDmg != null) { harmony.Patch(majorDmg, prefix: new HarmonyMethod(voidPrefix)); count++; }

            Type goopMgr = typeof(DeadlyDeadlyGoopManager);
            string[] goopVoidMethods = new string[]
            {
                "TimedAddGoopCircle", "AddGoopCircle", "AddGoopLine", "AddGoopRing",
                "AddGoopRect", "TimedAddGoopLine", "TimedAddGoopRect", "RemoveGoopCircle"
            };
            for (int i = 0; i < goopVoidMethods.Length; i++)
            {
                MethodInfo m = AccessTools.Method(goopMgr, goopVoidMethods[i]);
                if (m != null) { harmony.Patch(m, prefix: new HarmonyMethod(voidPrefix)); count++; }
            }
            MethodInfo goopAddPts = AccessTools.Method(goopMgr, "AddGoopPoints",
                new Type[] { typeof(List<Vector2>), typeof(float), typeof(Vector2), typeof(float) });
            if (goopAddPts != null) { harmony.Patch(goopAddPts, prefix: new HarmonyMethod(voidPrefix)); count++; }
            Type[] goopCircleTypes = new Type[] { typeof(Vector2), typeof(float) };
            string[] goopCircleTransforms = new string[] { "IgniteGoopCircle", "FreezeGoopCircle", "ElectrifyGoopCircle" };
            for (int i = 0; i < goopCircleTransforms.Length; i++)
            {
                MethodInfo m = AccessTools.Method(goopMgr, goopCircleTransforms[i], goopCircleTypes);
                if (m != null) { harmony.Patch(m, prefix: new HarmonyMethod(voidPrefix)); count++; }
            }
            Type[] goopLineTypes = new Type[] { typeof(Vector2), typeof(Vector2), typeof(float) };
            string[] goopLineTransforms = new string[] { "IgniteGoopLine", "FreezeGoopLine", "ElectrifyGoopLine" };
            for (int i = 0; i < goopLineTransforms.Length; i++)
            {
                MethodInfo m = AccessTools.Method(goopMgr, goopLineTransforms[i], goopLineTypes);
                if (m != null) { harmony.Patch(m, prefix: new HarmonyMethod(voidPrefix)); count++; }
            }

            MethodInfo explode = AccessTools.Method(typeof(Exploder), "Explode", new Type[] {
                typeof(Vector3), typeof(ExplosionData), typeof(Vector2), typeof(Action),
                typeof(bool), typeof(CoreDamageTypes), typeof(bool) });
            if (explode != null)
            {
                harmony.Patch(explode, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowExplodePrefix")));
                count++;
            }

            MethodInfo regStat = AccessTools.Method(typeof(GameStatsManager), "RegisterStatChange",
                new Type[] { typeof(TrackedStats), typeof(float) });
            if (regStat != null) { harmony.Patch(regStat, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo singleIncDiff = AccessTools.Method(typeof(GameStatsManager), "SingleIncrementDifferentiator",
                new Type[] { typeof(EncounterTrackable) });
            if (singleIncDiff != null) { harmony.Patch(singleIncDiff, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo setFlag = AccessTools.Method(typeof(GameStatsManager), "SetFlag",
                new Type[] { typeof(GungeonFlags), typeof(bool) });
            if (setFlag != null) { harmony.Patch(setFlag, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo shake1 = AccessTools.Method(typeof(CameraController), "DoScreenShake",
                new Type[] { typeof(ScreenShakeSettings), typeof(Vector2?), typeof(bool) });
            if (shake1 != null) { harmony.Patch(shake1, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo shake2 = AccessTools.Method(typeof(CameraController), "DoScreenShake",
                new Type[] { typeof(float), typeof(float), typeof(float), typeof(float), typeof(Vector2?) });
            if (shake2 != null) { harmony.Patch(shake2, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo contShake = AccessTools.Method(typeof(CameraController), "DoContinuousScreenShake",
                new Type[] { typeof(ScreenShakeSettings), typeof(Component), typeof(bool) });
            if (contShake != null) { harmony.Patch(contShake, prefix: new HarmonyMethod(voidPrefix)); count++; }

            MethodInfo gunShake = AccessTools.Method(typeof(CameraController), "DoGunScreenShake",
                new Type[] { typeof(ScreenShakeSettings), typeof(Vector2), typeof(Vector2?), typeof(PlayerController) });
            if (gunShake != null)
            {
                harmony.Patch(gunShake, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowGunShakePrefix")));
                count++;
            }

            MethodInfo gunReload = AccessTools.Method(typeof(Gun), "Reload", Type.EmptyTypes);
            if (gunReload != null)
            {
                harmony.Patch(gunReload, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowReloadPrefix")));
                count++;
            }

            MethodInfo vibPrefix = typeof(EtgMultiplayerPlugin).GetMethod("ShadowVibrationPrefix");
            MethodInfo[] pcMethods = typeof(PlayerController).GetMethods(
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            for (int i = 0; i < pcMethods.Length; i++)
            {
                string mName = pcMethods[i].Name;
                if (mName != "DoVibration" && mName != "DoScreenShakeVibration" && mName != "DoSustainedVibration") continue;
                harmony.Patch(pcMethods[i], prefix: new HarmonyMethod(vibPrefix));
                count++;
            }

            MethodInfo heroSlash = AccessTools.Method(typeof(Gun), "HandleHeroSwordSlash");
            if (heroSlash != null)
            {
                harmony.Patch(heroSlash, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowHeroSwordSlashPrefix")));
                count++;
            }

            // Batch 2 (#5): silence shadow gun shoot effects, charge-complete poofs, and delayed shell
            // casings (including coroutine frames of HandleSlash) so shadow guns never emit duplicate
            // Blasphemy slash arcs or VFX alongside RemoteGunVisual.
            MethodInfo shootEffects = AccessTools.Method(typeof(Gun), "HandleShootEffects",
                new Type[] { typeof(ProjectileModule) });
            if (shootEffects != null)
            {
                harmony.Patch(shootEffects, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowGunShootEffectsPrefix")));
                count++;
            }
            MethodInfo chargePoof = AccessTools.Method(typeof(Gun), "DoChargeCompletePoof", Type.EmptyTypes);
            if (chargePoof != null)
            {
                harmony.Patch(chargePoof, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowGunShootEffectsPrefix")));
                count++;
            }
            MethodInfo shellDelay = AccessTools.Method(typeof(Gun), "HandleShellCasingFireDelay", Type.EmptyTypes);
            if (shellDelay != null)
            {
                harmony.Patch(shellDelay, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowGunShellCasingDelayPrefix")));
                count++;
            }

            MethodInfo gunBlocked = AccessTools.Method(typeof(Gun), "IsGunBlocked");
            if (gunBlocked != null)
            {
                harmony.Patch(gunBlocked, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowGunBlockedPrefix")));
                count++;
            }

            MethodInfo gunTransform = AccessTools.Method(typeof(Gun), "TransformToTargetGun");
            if (gunTransform != null)
            {
                harmony.Patch(gunTransform,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowGunTransformPrefix")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("LocalGunTransformPostfix")));
                count++;
            }

            MethodInfo gunFinishReload = AccessTools.Method(typeof(Gun), "FinishReload",
                new Type[] { typeof(bool), typeof(bool), typeof(bool) });
            if (gunFinishReload != null)
            {
                harmony.Patch(gunFinishReload,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("LocalGunFinishReloadPostfix")));
                count++;
            }

            MethodInfo inputGuidedMove = AccessTools.Method(typeof(InputGuidedProjectile), "Move");
            if (inputGuidedMove != null)
            {
                harmony.Patch(inputGuidedMove, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowInputGuidedMovePrefix")));
                count++;
            }

            MethodInfo projOnDestroy = AccessTools.Method(typeof(Projectile), "OnDestroy");
            if (projOnDestroy != null)
            {
                harmony.Patch(projOnDestroy,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileEffectEnter")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileOnDestroyExit")));
                count++;
            }

            MethodInfo boreOnDestroy = AccessTools.Method(typeof(CerebralBoreProjectile), "OnDestroy");
            if (boreOnDestroy != null)
            {
                harmony.Patch(boreOnDestroy,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowCerebralBoreOnDestroyPrefix")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ShadowProjectileOnDestroyExit")));
                count++;
            }

            MethodInfo explosiveExplode = AccessTools.Method(typeof(ExplosiveModifier), "Explode");
            if (explosiveExplode != null)
            {
                harmony.Patch(explosiveExplode, prefix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowExplosiveModifierExplodePrefix")));
                count++;
            }

            MethodInfo postEvent = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            if (postEvent != null)
            {
                HarmonyMethod audioSuppress = new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("ShadowAudioSuppressPrefix"));
                audioSuppress.priority = Priority.First;
                harmony.Patch(postEvent, prefix: audioSuppress);
                count++;
            }

            LogBoth("ShadowPlayer hooks installed: count=" + count);
        }

        public static void ShadowFilterAllPlayers(ref PlayerController[] __result, ref PlayerController[] ___m_players)
        {
            if (shadowPlayerSet.Count == 0 || __result == null) return;
            for (int i = 0; i < __result.Length; i++)
            {
                if (!shadowPlayerSet.Contains(__result[i])) continue;
                // Remove only our clones. Native AllPlayers orders a real two-player pair primary first.
                int realCount = 0;
                for (int j = 0; j < __result.Length; j++)
                    if (!shadowPlayerSet.Contains(__result[j])) realCount++;
                PlayerController[] filtered = new PlayerController[realCount];
                int dst = 0;
                for (int j = 0; j < __result.Length; j++)
                    if (!shadowPlayerSet.Contains(__result[j])) filtered[dst++] = __result[j];
                if (filtered.Length == 2 && filtered[1] != null && filtered[1].IsPrimaryPlayer)
                {
                    PlayerController swap = filtered[0];
                    filtered[0] = filtered[1];
                    filtered[1] = swap;
                }
                __result = filtered;
                ___m_players = filtered;
                break;
            }
        }

        public static bool ShadowInputPrefix(int __0, ref BraveInput __result)
        {
            if (__0 < 0 && (shadowPlayerSet.Count > 0 || creatingShadowPlayer))
            {
                __result = null;
                return false;
            }
            return true;
        }

        public static bool ShadowGunShakePrefix(PlayerController __3)
        {
            return ShadowEffectVoidPrefix() && !IsShadowPlayer(__3);
        }

        public static bool ShadowVibrationPrefix(PlayerController __instance)
        {
            return ShadowEffectVoidPrefix() && !IsShadowPlayer(__instance);
        }

        public static bool ShadowReloadPrefix(Gun __instance, ref bool __result)
        {
            if (__instance != null && IsShadowPlayer(__instance.CurrentOwner))
            {
                __result = false;
                return false;
            }
            return true;
        }

        public static bool ShadowInputGuidedMovePrefix(InputGuidedProjectile __instance)
        {
            if (__instance == null || !IsShadowProjectile(__instance)) return true;
            bool canSteer = true;
            if (__instance.dumbfireTime > 0f)
            {
                float timer = __instance.m_dumbfireTimer;
                if (timer < __instance.dumbfireTime)
                {
                    __instance.m_dumbfireTimer = timer + BraveTime.DeltaTime;
                    canSteer = false;
                }
            }
            PlayerController owner = __instance.Owner as PlayerController;
            if (canSteer && owner != null && __instance.specRigidbody != null)
            {
                Vector2 aim = new Vector2(owner.unadjustedAimPoint.x, owner.unadjustedAimPoint.y);
                Vector2 delta = aim - __instance.specRigidbody.UnitCenter;
                if (delta.sqrMagnitude > 0.0001f)
                {
                    float target = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                    float z = __instance.transform.eulerAngles.z;
                    float z2 = Mathf.MoveTowardsAngle(z, target, __instance.trackingSpeed * BraveTime.DeltaTime);
                    __instance.transform.rotation = Quaternion.Euler(0f, 0f, z2);
                }
            }
            if (__instance.specRigidbody != null && __instance.baseData != null)
            {
                __instance.specRigidbody.Velocity = __instance.transform.right * __instance.baseData.speed;
                __instance.LastVelocity = __instance.specRigidbody.Velocity;
            }
            return false;
        }

        public static void ShadowCerebralBoreOnDestroyPrefix(CerebralBoreProjectile __instance)
        {
            if (__instance != null && IsShadowProjectile(__instance))
            {
                DisarmShadowCerebralBore(__instance, true);
                ShadowProjectileEffectEnter(__instance);
            }
        }

        public static void ShadowProjectileOnDestroyExit(Projectile __instance)
        {
            ShadowProjectileEffectExit(__instance);
            ForgetShadowProjectile(__instance);
        }

        public static bool ShadowExplosiveModifierExplodePrefix(ExplosiveModifier __instance)
        {
            if (__instance != null && __instance.projectile != null && IsShadowProjectile(__instance.projectile))
            {
                if (!__instance.doExplosion || !__instance.enabled) return false;
            }
            return true;
        }

        private static List<Type> CollectConcreteBeamControllerTypes()
        {
            List<Type> result = new List<Type>(8);
            HashSet<Type> seen = new HashSet<Type>();
            Type baseType = typeof(BeamController);
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int a = 0; a < assemblies.Length; a++)
            {
                Type[] types;
                try { types = assemblies[a].GetTypes(); }
                catch (ReflectionTypeLoadException rtle) { types = rtle.Types; }
                catch (Exception) { continue; }
                if (types == null) continue;
                for (int t = 0; t < types.Length; t++)
                {
                    Type candidate = types[t];
                    if (candidate == null || candidate.IsAbstract || candidate.IsGenericTypeDefinition) continue;
                    if (!baseType.IsAssignableFrom(candidate)) continue;
                    if (seen.Add(candidate)) result.Add(candidate);
                }
            }
            if (seen.Add(typeof(BasicBeamController))) result.Add(typeof(BasicBeamController));
            if (seen.Add(typeof(RaidenBeamController))) result.Add(typeof(RaidenBeamController));
            if (seen.Add(typeof(ReverseBeamController))) result.Add(typeof(ReverseBeamController));
            return result;
        }

        public static bool ShadowChainLightningPrefix(ChainLightningModifier __instance)
        {
            if (__instance == null) return true;
            Projectile proj = __instance.projectile;
            if (proj == null) return true;
            if (IsShadowProjectile(proj) || IsShadowPlayer(proj.Owner)) return false;
            return true;
        }

        public static bool ShadowHeroSwordSlashPrefix(Gun __instance)
        {
            return __instance == null || !IsShadowPlayer(__instance.CurrentOwner);
        }

        public static bool ShadowGunShootEffectsPrefix(Gun __instance)
        {
            if (shadowActionDepth > 0) return false;
            return __instance == null || !IsShadowPlayer(__instance.CurrentOwner);
        }

        private static System.Collections.IEnumerator EmptyShadowEnumerator()
        {
            yield break;
        }

        public static bool ShadowGunShellCasingDelayPrefix(Gun __instance, ref System.Collections.IEnumerator __result)
        {
            if (shadowActionDepth > 0 || (__instance != null && IsShadowPlayer(__instance.CurrentOwner)))
            {
                __result = EmptyShadowEnumerator();
                return false;
            }
            return true;
        }

        public static bool ShadowGunBlockedPrefix(Gun __instance, ref bool __result)
        {
            if (__instance != null && (shadowActionDepth > 0 || IsShadowPlayer(__instance.CurrentOwner)))
            {
                __result = false;
                return false;
            }
            return true;
        }

        private readonly Dictionary<int, int> transformedGunTargetIds = new Dictionary<int, int>();
        private readonly Dictionary<int, bool> localTrickGunAlternate = new Dictionary<int, bool>();
        private static readonly FieldInfo GunCachedHandednessField =
            AccessTools.Field(typeof(Gun), "m_cachedGunHandedness");
        private static readonly FieldInfo GunCarryPixelOffsetField =
            AccessTools.Field(typeof(Gun), "carryPixelOffset");
        private static readonly FieldInfo GunRawVolleyField =
            AccessTools.Field(typeof(Gun), "rawVolley");
        private static readonly FieldInfo GunModuleDataField =
            AccessTools.Field(typeof(Gun), "m_moduleData");

        public static void LocalGunFinishReloadPostfix(Gun __instance, bool __1)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __1 || !__instance.IsTrickGun) return;
            if (IsShadowPlayer(__instance.CurrentOwner)) return;
            int instId = __instance.GetInstanceID();
            if (plugin.localTrickGunAlternate.Count > 256) plugin.localTrickGunAlternate.Clear();
            bool current = false;
            plugin.localTrickGunAlternate.TryGetValue(instId, out current);
            plugin.localTrickGunAlternate[instId] = !current;
        }

        internal bool IsLocalTrickGunAlternate(Gun gun)
        {
            if (gun == null || !gun.IsTrickGun) return false;
            Gun prefab = PickupObjectDatabase.GetById(gun.PickupObjectId) as Gun;
            if (prefab != null)
            {
                if (GunRawVolleyField != null)
                {
                    ProjectileVolleyData raw = GunRawVolleyField.GetValue(gun) as ProjectileVolleyData;
                    ProjectileVolleyData prefabRaw = GunRawVolleyField.GetValue(prefab) as ProjectileVolleyData;
                    // A single-module form can have a null raw volley; it is still a distinct stock form.
                    if (!ReferenceEquals(prefabRaw, prefab.alternateVolley))
                    {
                        if (ReferenceEquals(raw, prefabRaw)) return false;
                        if (ReferenceEquals(raw, prefab.alternateVolley)) return true;
                    }
                }
                if (!string.IsNullOrEmpty(gun.reloadAnimation)
                    && !string.Equals(prefab.reloadAnimation, prefab.alternateReloadAnimation, StringComparison.Ordinal))
                {
                    if (string.Equals(gun.reloadAnimation, prefab.alternateReloadAnimation, StringComparison.Ordinal))
                        return true;
                    if (string.Equals(gun.reloadAnimation, prefab.reloadAnimation, StringComparison.Ordinal))
                        return false;
                }
                if (!string.IsNullOrEmpty(gun.shootAnimation)
                    && !string.Equals(prefab.shootAnimation, prefab.alternateShootAnimation, StringComparison.Ordinal))
                {
                    if (string.Equals(gun.shootAnimation, prefab.alternateShootAnimation, StringComparison.Ordinal))
                        return true;
                    if (string.Equals(gun.shootAnimation, prefab.shootAnimation, StringComparison.Ordinal))
                        return false;
                }
            }
            bool alt;
            return localTrickGunAlternate.TryGetValue(gun.GetInstanceID(), out alt) && alt;
        }

        private static void ResetOrAddShadowModuleShootData(
            Dictionary<ProjectileModule, ModuleShootData> moduleData, ProjectileModule mod)
        {
            ModuleShootData data;
            if (!moduleData.TryGetValue(mod, out data) || data == null)
            {
                data = new ModuleShootData();
                moduleData[mod] = data;
            }
            data.needsReload = false;
            data.numberShotsFired = 0;
            data.numberShotsFiredThisBurst = 0;
            data.beam = null;
            data.onCooldown = false;
            data.beamKnockbackID = -1;
        }

        private static void EnsureShadowGunModuleData(Gun gun)
        {
            if (gun == null) return;
            Dictionary<ProjectileModule, ModuleShootData> moduleData = gun.RuntimeModuleData;
            if (moduleData == null)
            {
                moduleData = new Dictionary<ProjectileModule, ModuleShootData>();
                if (GunModuleDataField != null)
                    GunModuleDataField.SetValue(gun, moduleData);
            }
            ProjectileVolleyData volley = gun.Volley;
            if (volley != null && volley.projectiles != null)
            {
                for (int i = 0; i < volley.projectiles.Count; i++)
                {
                    ProjectileModule mod = volley.projectiles[i];
                    if (mod == null) continue;
                    ResetOrAddShadowModuleShootData(moduleData, mod);
                }
            }
            else if (gun.singleModule != null)
            {
                ResetOrAddShadowModuleShootData(moduleData, gun.singleModule);
            }
        }

        private static void SwapShadowTrickGunForm(ShadowPeerRig rig, Gun gun, bool wantAlt, ref bool currentAlt, ref bool wasFiring)
        {
            if (gun == null || !gun.IsTrickGun || wantAlt == currentAlt) return;
            RestoreShadowGunPrimaryBeams(gun);
            gun.CeaseAttack(false, null);
            wasFiring = false;
            List<BeamController> activeBeamSnapshot = null;
            List<ModuleShootData> activeBeams = gun.ActiveBeams;
            if (activeBeams != null && activeBeams.Count > 0)
            {
                activeBeamSnapshot = new List<BeamController>(activeBeams.Count);
                for (int i = 0; i < activeBeams.Count; i++)
                {
                    ModuleShootData entry = activeBeams[i];
                    if (entry != null && entry.beam != null)
                        activeBeamSnapshot.Add(entry.beam);
                }
            }
            if (GunClearBeamsMethod != null)
            {
                try { GunClearBeamsMethod.Invoke(gun, null); }
                catch (Exception) { }
            }
            if (activeBeams != null && activeBeams.Count > 0)
                activeBeams.Clear();
            if (activeBeamSnapshot != null)
            {
                for (int i = 0; i < activeBeamSnapshot.Count; i++)
                {
                    BeamController beam = activeBeamSnapshot[i];
                    if (beam != null)
                    {
                        try { beam.DestroyBeam(); }
                        catch (Exception) { }
                        shadowBeams.Remove(beam);
                    }
                }
            }
            if (!string.IsNullOrEmpty(gun.gunSwitchGroup) && !string.IsNullOrEmpty(gun.alternateSwitchGroup))
                BraveUtility.Swap(ref gun.gunSwitchGroup, ref gun.alternateSwitchGroup);
            BraveUtility.Swap(ref gun.reloadAnimation, ref gun.alternateReloadAnimation);
            BraveUtility.Swap(ref gun.shootAnimation, ref gun.alternateShootAnimation);
            if (!string.IsNullOrEmpty(gun.alternateIdleAnimation))
                BraveUtility.Swap(ref gun.idleAnimation, ref gun.alternateIdleAnimation);
            if (GunRawVolleyField != null)
            {
                ProjectileVolleyData oldRaw = GunRawVolleyField.GetValue(gun) as ProjectileVolleyData;
                GunRawVolleyField.SetValue(gun, gun.alternateVolley);
                gun.alternateVolley = oldRaw;
            }
            gun.modifiedVolley = null;
            EnsureShadowGunModuleData(gun);
            gun.ClearReloadData();
            if (rig != null && rig.pc != null)
            {
                if (gun.TrickGunAlternatesHandedness && GunCachedHandednessField != null)
                {
                    if (gun.Handedness == GunHandedness.OneHanded)
                    {
                        GunCachedHandednessField.SetValue(gun, GunHandedness.TwoHanded);
                        if (GunCarryPixelOffsetField != null) GunCarryPixelOffsetField.SetValue(gun, new IntVector2(10, 0));
                    }
                    else if (gun.Handedness == GunHandedness.TwoHanded)
                    {
                        GunCachedHandednessField.SetValue(gun, GunHandedness.OneHanded);
                        if (GunCarryPixelOffsetField != null) GunCarryPixelOffsetField.SetValue(gun, new IntVector2(0, 0));
                    }
                    rig.pc.ProcessHandAttachment();
                }
            }
            currentAlt = wantAlt;
        }

        public static bool ShadowGunTransformPrefix(Gun __instance)
        {
            return __instance == null || !IsShadowPlayer(__instance.CurrentOwner);
        }

        public static void LocalGunTransformPostfix(Gun __instance, Gun targetGun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || IsShadowPlayer(__instance.CurrentOwner)) return;
            int instId = __instance.GetInstanceID();
            plugin.localTrickGunAlternate.Remove(instId);
            if (targetGun == null || targetGun.PickupObjectId <= 0 || targetGun.PickupObjectId == __instance.PickupObjectId)
            {
                plugin.transformedGunTargetIds.Remove(instId);
                return;
            }
            if (plugin.transformedGunTargetIds.Count > 256) plugin.transformedGunTargetIds.Clear();
            plugin.transformedGunTargetIds[instId] = targetGun.PickupObjectId;
        }

        private int EffectiveGunPickupId(Gun gun)
        {
            if (gun == null) return -1;
            int targetId;
            if (transformedGunTargetIds.TryGetValue(gun.GetInstanceID(), out targetId) && targetId > 0)
                return targetId;
            return gun.PickupObjectId;
        }

        public static bool ShadowPlayerStartPrefix(PlayerController __instance)
        {
            if (creatingShadowPlayer || IsShadowPlayer(__instance)) return false;
            return true;
        }

        public static bool ShadowPlayerOnDestroyPrefix(PlayerController __instance)
        {
            return !ReleaseShadowPlayer(__instance);
        }

        private static bool ReleaseShadowPlayer(PlayerController player)
        {
            if (!shadowPlayerSet.Remove(player)) return false;
            if (PassiveItem.ActiveFlagItems != null)
                PassiveItem.ActiveFlagItems.Remove(player);
            if (player.gameObject != null && player.gameObject.transform != null)
                shadowRootTransforms.Remove(player.gameObject.transform);
            return true;
        }

        private static void DestroyShadowRoot(GameObject root, PlayerController player)
        {
            if (root == null) return;
            if (!root.activeInHierarchy && player != null) ReleaseShadowPlayer(player);
            UnityEngine.Object.Destroy(root);
        }

        private static void CopyBaseStatsToShadow(PlayerStats stats)
        {
            if (stats == null || stats.BaseStatValues == null) return;
            List<float> values = stats.StatValues;
            if (values == null)
            {
                values = new List<float>();
                stats.StatValues = values;
            }
            values.Clear();
            for (int i = 0; i < stats.BaseStatValues.Count; i++)
                values.Add(stats.BaseStatValues[i]);
        }

        public static bool ShadowPlayerRecalculateStatsPrefix(PlayerStats __instance, PlayerController __0)
        {
            if (!IsShadowPlayer(__0)) return true;
            CopyBaseStatsToShadow(__instance);
            return false;
        }

        public static void ShadowProjectileOwnerSet(Projectile __instance, GameActor __0)
        {
            if (__instance == null) return;
            if (shadowSplitLeases.Count != 0) RestoreShadowSplit(__instance, __0);
            if (Instance != null && Instance.hosting && !Instance.IsClient
                && Instance.projectilesState.hostProjectileIds.ContainsKey(__instance)) return;
            if (shadowActionDepth > 0 || IsShadowPlayer(__0))
                NeutralizeShadowProjectile(__instance);
            else if (Instance != null && Instance.firedShotSources.Count != 0 &&
                (!(__0 is PlayerController) || __0 != GameManager.Instance.PrimaryPlayer))
                ForgetFiredShot(__instance);
        }

        internal static bool ShadowShotRequiresAuthoritativeRelay(Projectile p)
        {
            if (p == null) return false;
            if (p.GetComponent<BeamController>() != null) return false;
            if (p is InputGuidedProjectile
                || p is RobotechProjectile
                || p is HomingProjectile
                || p is BeeProjectile
                || p is BoomerangProjectile
                || p is CerebralBoreProjectile
                || p is SharkProjectile
                || p is TigerProjectile
                || p is OrbitingSubprojectile
                || p is HelixProjectile
                || p is WaveProjectile
                || p is ConvergeProjectile
                || p is ArcProjectile
                || p is GrenadeProjectile)
                return true;
            if (p.OverrideMotionModule != null) return true;
            if (p.GetComponent<HomingModifier>() != null) return true;
            if (p.GetComponent<LockOnHomingModifier>() != null) return true;
            BounceProjModifier bounce = p.GetComponent<BounceProjModifier>();
            if (bounce != null && (bounce.numberOfBounces > 0 || bounce.chanceToDieOnBounce > 0f)) return true;
            return false;
        }

        internal static bool ShouldDiscardShadowProjectile(bool intrinsicRequiresRelay, bool dynamicAuthoritativeRelayActive)
        {
            return intrinsicRequiresRelay || dynamicAuthoritativeRelayActive;
        }

        // 0x77 has neither a hand nor an operation ID. Never infer either from
        // template/time. Each hand consumes its own positive pose pulse once.
        private static bool TakeShadowShot(byte state, ushort operationId, ref ushort lastShot)
        {
            if ((state & ShadowShotBit) == 0 || operationId == 0
                || (lastShot != 0 && unchecked((short)(operationId - lastShot)) <= 0)) return false;
            lastShot = operationId;
            return true;
        }

        private static ExplosionData MakeSilentNoOpExplosion()
        {
            if (shadowSilentNoOpExplosion == null)
            {
                ExplosionData noop = new ExplosionData();
                noop.useDefaultExplosion = false;
                noop.doDamage = false;
                noop.doForce = false;
                noop.doDestroyProjectiles = false;
                noop.doScreenShake = false;
                noop.doExplosionRing = false;
                noop.playDefaultSFX = false;
                noop.damage = 0f;
                noop.damageToPlayer = 0f;
                noop.breakSecretWalls = false;
                noop.doStickyFriction = false;
                noop.effect = null;
                shadowSilentNoOpExplosion = noop;
            }
            return shadowSilentNoOpExplosion;
        }

        private static void DisarmShadowCerebralBore(CerebralBoreProjectile bore, bool discard)
        {
            if (bore == null) return;
            if (discard)
            {
                bore.explosionData = MakeSilentNoOpExplosion();
                bore.m_hasExploded = true;
                bore.m_targetEnemy = null;
                if (bore.SparksSystem != null)
                    bore.SparksSystem.Stop(true);
            }
            else if (bore.explosionData != null)
            {
                bore.explosionData = MakeVisualOnlyExplosion(bore.explosionData);
            }
        }

        private static void RetireSpentShadowProjectile(Projectile __instance)
        {
            Projectile p = __instance;
            ProjectileData data = p.baseData;
            if (p.SkipDistanceElapsedCheck || data == null || !(data.damping > 0f || data.UsesCustomAccelerationCurve)
                || !IsShadowProjectile(p) || p.GetType() != typeof(Projectile) || !p.enabled
                || p.ManualControl || p.IsBulletScript || p.OverrideMotionModule != null
                || p.PreMoveModifiers != null || p.ModifyVelocity != null
                || p.DestroyMode != Projectile.ProjectileDestroyMode.Destroy
                || !(p.LocalDeltaTime > 0f) || !(data.speed > 0f) || float.IsInfinity(data.range)) return;
            float distance = p.GetElapsedDistance();
            if (!(distance > 0f && distance <= data.range)) return; // unlaunched or already ended natively
            if (data.UsesCustomAccelerationCurve)
            {
                // A zero in the middle can be an intentional pause before acceleration.
                if (data.AccelerationCurve == null || !(data.CustomAccelerationCurveDuration > 0f)
                    || p.ElapsedTime - data.IgnoreAccelCurveTime < data.CustomAccelerationCurveDuration
                    || data.AccelerationCurve.Evaluate(1f) != 0f || p.Speed != 0f) return;
            }
            else
            {
                // Native Move multiplies v by (1 - damping * dt). Its remaining travel is
                // v / damping. Require even the launch-speed decay bound to fit in half a
                // physics pixel: a transient zero or a paused frame is not an end signal.
                double halfPixelSpeed = data.damping / 32.0;
                if (!(p.Speed >= 0f && p.Speed <= halfPixelSpeed) || data.damping * p.LocalDeltaTime > 1f
                    || distance + p.Speed / data.damping > data.range
                    || data.speed * Math.Exp(-data.damping * p.ElapsedTime) > halfPixelSpeed) return;
            }
            // DieInAir(true, ...) still explodes and invokes death VFX and OnDestruction.
            // Run only the Destroy-mode tail: pooled objects cross OnDespawned, unpooled
            // ones are scheduled for destruction by Despawn and must disappear immediately.
            if (!IsShadowPlayer(p.Owner) || p.HasDiedInAir || !p.gameObject.activeSelf) return;
            if (!SpawnManager.Despawn(p.gameObject)) p.gameObject.SetActive(false);
        }

        private static void NeutralizeShadowProjectile(Projectile p)
        {
            if (shadowProjectiles.Add(p)) shadowProjectilesCreated++;
            if (p.gameObject != null && p.gameObject.transform != null)
                shadowEntityTransforms.Add(p.gameObject.transform);
            BeamController beam = p.GetComponent<BeamController>();
            bool discard = beam == null && ShouldDiscardShadowProjectile(
                ShadowShotRequiresAuthoritativeRelay(p), shadowDiscardActiveShot);

            if (p.baseData != null)
            {
                p.baseData.damage = 0f;
                EtgMultiplayerPlugin plugin = Instance;
                if (discard || plugin == null || !plugin.hosting || plugin.IsClient)
                    p.baseData.force = 0f;
                if (discard)
                {
                    p.baseData.speed = 0f;
                    p.baseData.range = 0f;
                }
            }
            p.collidesWithPlayer = false;
            p.pierceMinorBreakables = false;
            p.AppliesPoison = false;
            p.AppliesFire = false;
            p.AppliesFreeze = false;
            p.AppliesStun = false;
            p.AppliesBleed = false;
            p.AppliesCheese = false;
            p.AppliesCharm = false;

            BlackHoleDoer bh = p.GetComponent<BlackHoleDoer>();
            if (bh != null)
            {
                bh.affectsBullets = false;
                bh.destroysBullets = false;
                bh.affectsEnemies = false;
                bh.damageToEnemiesPerSecond = 0f;
                bh.affectsPlayer = false;
                bh.damageToPlayerPerSecond = 0f;
                bh.affectsDebris = false;
                bh.destroysDebris = false;
                if (discard) bh.enabled = false;
            }

            ExplosiveModifier ex = p.GetComponent<ExplosiveModifier>();
            if (ex != null)
            {
                if (discard)
                {
                    ex.doExplosion = false;
                    ex.doDistortionWave = false;
                    ex.enabled = false;
                    ex.explosionData = MakeSilentNoOpExplosion();
                }
                else if (ex.explosionData != null)
                {
                    ex.explosionData = MakeVisualOnlyExplosion(ex.explosionData);
                }
            }

            CerebralBoreProjectile bore = p as CerebralBoreProjectile;
            if (bore != null)
                DisarmShadowCerebralBore(bore, discard);

            // Batch 2 (#10): disarm ChainLightningModifier on shadow projectiles so 0x79 part=33 is
            // the single visual truth and shadow projectiles never inflict ghost chain damage.
            ChainLightningModifier chainMod = p.GetComponent<ChainLightningModifier>();
            if (chainMod != null)
            {
                try
                {
                    if (ChainLightningClearLinkMethod != null)
                        ChainLightningClearLinkMethod.Invoke(chainMod, null);
                }
                catch (Exception) { }
                chainMod.LinkVFXPrefab = null;
                chainMod.damagePerHit = 0f;
                chainMod.maximumLinkDistance = 0f;
                chainMod.enabled = false;
            }

            if (discard)
            {
                SpawnProjModifier spawner = p.GetComponent<SpawnProjModifier>();
                if (spawner != null)
                {
                    spawner.spawnProjectilesInFlight = false;
                    spawner.spawnProjectilesOnCollision = false;
                    spawner.spawnProjecitlesOnDieInAir = false;
                    spawner.spawnCollisionProjectilesOnBounce = false;
                    spawner.enabled = false;
                }
                p.enabled = false;
                p.SuppressHitEffects = true;
                p.collidesWithEnemies = false;
                p.collidesWithProjectiles = false;
                if (ShadowProjOnDestructionField != null)
                    ShadowProjOnDestructionField.SetValue(p, null);
                if (p.specRigidbody != null)
                {
                    p.specRigidbody.Velocity = Vector2.zero;
                    p.specRigidbody.CollideWithOthers = false;
                    p.specRigidbody.CollideWithTileMap = false;
                    p.specRigidbody.enabled = false;
                    if (PhysicsEngine.HasInstance) PhysicsEngine.Instance.Deregister(p.specRigidbody);
                }
                shadowDiscardTrailsScratch.Clear();
                p.GetComponentsInChildren<TrailController>(true, shadowDiscardTrailsScratch);
                for (int i = 0; i < shadowDiscardTrailsScratch.Count; i++)
                    if (shadowDiscardTrailsScratch[i] != null) shadowDiscardTrailsScratch[i].enabled = false;
                shadowDiscardTrailsScratch.Clear();

                shadowDiscardRenderersScratch.Clear();
                p.GetComponentsInChildren<Renderer>(true, shadowDiscardRenderersScratch);
                for (int i = 0; i < shadowDiscardRenderersScratch.Count; i++)
                    if (shadowDiscardRenderersScratch[i] != null) shadowDiscardRenderersScratch[i].enabled = false;
                shadowDiscardRenderersScratch.Clear();

                UnityEngine.Object.Destroy(p.gameObject);
                return;
            }

            if (Instance != null) Instance.ApplyPlayerShotRange(p);

            if (beam != null)
            {
                if (shadowBeams.Add(beam)) shadowBeamsCreated++;
                int lockedGunId = beam.Gun != null ? beam.Gun.PickupObjectId
                    : (p.PossibleSourceGun != null ? p.PossibleSourceGun.PickupObjectId : -1);
                if (!shadowBeamSourceGunIds.ContainsKey(beam))
                    shadowBeamSourceGunIds[beam] = lockedGunId;
                beam.HitsPlayers = false;
                BasicBeamController basic = beam as BasicBeamController;
                if (basic != null) basic.angularKnockback = false;
            }
        }

        private static ExplosionData MakeVisualOnlyExplosion(ExplosionData source)
        {
            ExplosionData copy = new ExplosionData();
            copy.CopyFrom(source);
            copy.doDamage = false;
            copy.doForce = false;
            copy.doDestroyProjectiles = false;
            copy.doScreenShake = false;
            copy.damage = 0f;
            copy.damageToPlayer = 0f;
            copy.breakSecretWalls = false;
            copy.doStickyFriction = false;
            return copy;
        }

        public static void ShadowProjectileEffectEnter(Projectile __instance)
        {
            if (IsShadowProjectile(__instance))
            {
                shadowEffectFrames.Add(__instance);
                shadowEffectDepth++;
            }
        }

        public static void ShadowProjectileEffectExit(Projectile __instance)
        {
            for (int i = shadowEffectFrames.Count - 1; i >= 0; i--)
            {
                if (object.ReferenceEquals(shadowEffectFrames[i], __instance))
                {
                    shadowEffectFrames.RemoveAt(i);
                    if (shadowEffectDepth > 0) shadowEffectDepth--;
                    break;
                }
            }
        }

        private static class ShadowBeamHooks
        {
            public static bool ShadowBeamEffectEnter(BeamController __instance, out bool __state)
            {
                __state = false;
                bool shadowOwned = IsShadowBeam(__instance)
                    || (__instance != null && (IsShadowPlayer(__instance.Owner)
                        || (__instance.Gun != null && IsShadowPlayer(__instance.Gun.CurrentOwner))));
                if (shadowOwned)
                {
                    int beamGunId = -1;
                    if (__instance != null)
                    {
                        shadowBeams.Add(__instance);
                        if (!shadowBeamSourceGunIds.TryGetValue(__instance, out beamGunId))
                        {
                            beamGunId = __instance.Gun != null ? __instance.Gun.PickupObjectId : -1;
                            shadowBeamSourceGunIds[__instance] = beamGunId;
                        }
                    }
                    CompatPickupWireMap map = Instance != null ? Instance.pickupWireMap : null;
                    if (!CompatBeamRelayPolicy.AllowShadowBeamFrameUpdate(map, true, beamGunId))
                        return false;
                    if (shadowEffectDepth == 0)
                    {
                        shadowEffectDepth++;
                        __state = true;
                    }
                }
                return true;
            }

            public static void ShadowBeamEffectExit(bool __state)
            {
                if (__state && shadowEffectDepth > 0)
                    shadowEffectDepth--;
            }
        }

        // Batch 2 (#12): recursively destroy a shadow beam and its m_reflectedBeam chain so
        // Dissipate/Persist beams cannot linger with SelfUpdate=true after gun swap/cease/disconnect.
        private static void ForceDestroyShadowBeamRecursive(BeamController beam)
        {
            if (beam == null || !shadowDestroyBeamVisited.Add(beam)) return;
            RestoreShadowPrimaryBeam(beam);
            BasicBeamController basic = beam as BasicBeamController;
            if (basic != null && BasicBeamReflectedBeamField != null)
            {
                BasicBeamController reflected = BasicBeamReflectedBeamField.GetValue(basic) as BasicBeamController;
                if (reflected != null)
                {
                    BasicBeamReflectedBeamField.SetValue(basic, null);
                    ForceDestroyShadowBeamRecursive(reflected);
                }
            }
            shadowBeams.Remove(beam);
            shadowBeamSourceGunIds.Remove(beam);
            try { beam.DestroyBeam(); }
            catch (Exception)
            {
                try { if (beam.gameObject != null) UnityEngine.Object.Destroy(beam.gameObject); }
                catch (Exception) { }
            }
        }

        private static void ForceDestroyShadowGunBeams(Gun gun)
        {
            if (gun == null) return;
            shadowDestroyBeamScratch.Clear();
            shadowDestroyBeamVisited.Clear();
            List<ModuleShootData> activeBeams = gun.ActiveBeams;
            try
            {
                if (activeBeams != null && activeBeams.Count > 0)
                {
                    for (int i = 0; i < activeBeams.Count; i++)
                    {
                        ModuleShootData data = activeBeams[i];
                        if (data != null && data.beam != null)
                            shadowDestroyBeamScratch.Add(data.beam);
                    }
                }
                for (int i = 0; i < shadowDestroyBeamScratch.Count; i++)
                    ForceDestroyShadowBeamRecursive(shadowDestroyBeamScratch[i]);
            }
            finally
            {
                shadowDestroyBeamScratch.Clear();
                shadowDestroyBeamVisited.Clear();
            }
            try
            {
                if (GunClearBeamsMethod != null) GunClearBeamsMethod.Invoke(gun, null);
                else if (activeBeams != null) activeBeams.Clear();
            }
            catch (Exception) { }
        }

        private static bool HasLiveActiveBeam(Gun gun)
        {
            if (gun == null) return false;
            List<ModuleShootData> activeBeams = gun.ActiveBeams;
            if (activeBeams == null || activeBeams.Count == 0) return false;
            for (int i = 0; i < activeBeams.Count; i++)
            {
                ModuleShootData entry = activeBeams[i];
                if (entry != null && entry.beam != null) return true;
            }
            return false;
        }

        public static bool ShadowEffectVoidPrefix()
        {
            return shadowActionDepth == 0 && shadowEffectDepth == 0;
        }

        public static bool ShadowKnockbackContinuousPrefix(ref int __result)
        {
            if (shadowActionDepth > 0 || shadowEffectDepth > 0)
            {
                __result = -1;
                return false;
            }
            return true;
        }

        public static void ShadowExplodePrefix(ref ExplosionData data)
        {
            if ((shadowActionDepth > 0 || shadowEffectDepth > 0) && data != null)
                data = MakeVisualOnlyExplosion(data);
        }

        private ShadowPeerRig CreateShadowPeerRig(Peer p, GameObject ghost)
        {
            if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null)
                return null;
            GameObject prefab = CompatShadowCharacter.ResolvePrefab(p.charIdentity);
            if (prefab == null) return null;

            GameObject go = null;
            PlayerController pc = null;
            creatingShadowPlayer = true;
            shadowActionDepth++;
            try
            {
                go = UnityEngine.Object.Instantiate(prefab);
                if (go == null) return null;
                pc = go.GetComponent<PlayerController>();
                if (pc == null)
                {
                    UnityEngine.Object.Destroy(go);
                    return null;
                }
                shadowPlayerSet.Add(pc);
                if (go.transform != null) shadowRootTransforms.Add(go.transform);
                pc.enabled = false;
                pc.PlayerIDX = -1; // Never satisfy GameManager.PrimaryPlayer's separate scene lookup.
                go.name = "EtgmShadowPlayer_slot" + p.assignedSlot;
                pc.ActorName = ShadowPlayerActorName;

                AkAudioListener[] listeners = go.GetComponentsInChildren<AkAudioListener>(true);
                for (int i = 0; i < listeners.Length; i++)
                    UnityEngine.Object.Destroy(listeners[i]);

                Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                    renderers[i].enabled = false;

                if (PassiveItem.ActiveFlagItems == null)
                    PassiveItem.ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
                PassiveItem.ActiveFlagItems[pc] = new Dictionary<Type, int>();
                pc.passiveItems = new List<PassiveItem>();
                pc.activeItems = new List<PlayerItem>();
                pc.ActiveExtraSynergies = new List<int>();
                pc.ownerlessStatModifiers = new List<StatModifier>();
                pc.carriedConsumables = new PlayerConsumables();
                pc.carriedConsumables.Initialize();

                CopyBaseStatsToShadow(pc.stats);

                pc.inventory = new GunInventory(pc);
                pc.inventory.maxGuns = 4;

                if (pc.healthHaver != null)
                {
                    pc.healthHaver.SetHealthMaximum(6f);
                    pc.healthHaver.ForceSetCurrentHealth(Mathf.Max(6f, pc.healthHaver.GetMaxHealth()));
                    pc.healthHaver.IsVulnerable = false;
                    pc.healthHaver.PreventAllDamage = true;
                    pc.healthHaver.enabled = false;
                }

                if (pc.specRigidbody != null)
                {
                    pc.specRigidbody.Initialize();
                    pc.specRigidbody.CollideWithOthers = false;
                    pc.specRigidbody.CollideWithTileMap = false;
                    pc.specRigidbody.enabled = false;
                    if (PhysicsEngine.HasInstance) PhysicsEngine.Instance.Deregister(pc.specRigidbody);
                }

                go.transform.position = ghost.transform.position;
                SyncShadowBodyPosition(pc, ghost.transform.position);
            }
            catch
            {
                DestroyShadowRoot(go, pc);
                throw;
            }
            finally
            {
                creatingShadowPlayer = false;
                shadowActionDepth--;
            }

            ShadowPeerRig rig = new ShadowPeerRig();
            rig.pc = pc;
            rig.root = go;
            rig.charIdentity = p.charIdentity;
            return rig;
        }

        private static void SyncShadowBodyPosition(PlayerController pc, Vector3 worldPos)
        {
            if (pc == null || pc.specRigidbody == null) return;
            Position pos = pc.specRigidbody.Position;
            if (pos.UnitX == worldPos.x && pos.UnitY == worldPos.y) return;
            pos.UnitX = worldPos.x;
            pos.UnitY = worldPos.y;
            pc.specRigidbody.m_position = pos;
            pc.specRigidbody.UpdateColliderPositions();
        }

        private void EquipShadowGun(ShadowPeerRig rig, ushort gunId, bool secondary)
        {
            Gun oldGun = secondary ? rig.secondaryGun : rig.activeGun;
            if (oldGun != null)
            {
                shadowActionDepth++;
                try
                {
                    ForceDestroyShadowGunBeams(oldGun);
                    oldGun.CeaseAttack(false, null);
                    if (rig.pc != null && rig.pc.inventory != null)
                    {
                        List<Gun> guns = rig.pc.inventory.m_guns;
                        if (guns != null) guns.Remove(oldGun);
                        Dictionary<Gun, float> stowed = rig.pc.inventory.m_gunStowedTime;
                        if (stowed != null) stowed.Remove(oldGun);
                    }
                    UnityEngine.Object.Destroy(oldGun.gameObject);
                }
                finally { shadowActionDepth--; }
            }
            if (secondary)
            {
                rig.secondaryGun = null;
                rig.secondaryGunId = gunId;
                rig.secondaryWasFiring = false;
                rig.secondaryBeamRestartNextAt = 0f;
                rig.secondaryBeamRestartBackoff = 0.15f;
                rig.secondaryTrickAlternate = false;
                if (rig.pc != null && rig.pc.inventory != null)
                    rig.pc.inventory.m_currentSecondaryGun = null;
            }
            else
            {
                rig.activeGun = null;
                rig.activeGunId = gunId;
                rig.wasFiring = false;
                rig.primaryBeamRestartNextAt = 0f;
                rig.primaryBeamRestartBackoff = 0.15f;
                rig.primaryTrickAlternate = false;
                if (rig.pc != null && rig.pc.inventory != null)
                    rig.pc.inventory.m_currentGun = null;
            }

            if (gunId == NoRemoteGun || rig.pc == null || rig.root == null || pickupWireMap == null) return;
            Gun prefab = pickupWireMap.ShadowGun(gunId);
            if (prefab == null) return;

            shadowActionDepth++;
            try
            {
                GameObject gunGo = UnityEngine.Object.Instantiate(prefab.gameObject);
                if (gunGo == null) return;
                Gun gun = gunGo.GetComponent<Gun>();
                if (gun == null)
                {
                    UnityEngine.Object.Destroy(gunGo);
                    return;
                }
                // Gun.Initialize caches this parent; HandleAimRotation rotates it, not the gun.
                // Use independent pivots so a missing attach point never rotates the whole shadow.
                if (rig.pc.gunAttachPoint == null || rig.pc.gunAttachPoint == rig.root.transform)
                {
                    rig.pc.gunAttachPoint = new GameObject("EtgmShadowGunPivot").transform;
                    rig.pc.gunAttachPoint.parent = rig.root.transform;
                }
                Transform parent = secondary && rig.pc.SecondaryGunPivot != null
                    ? rig.pc.SecondaryGunPivot : rig.pc.gunAttachPoint;
                // Ensure the shadow gun's ancestor chain is active so coroutine-driven attacks
                // (e.g. Blasphemy / HeroSword StartCoroutine(HandleSlash())) actually execute.
                for (Transform t = parent; t != null; t = t.parent)
                {
                    if (t.gameObject != null && !t.gameObject.activeSelf) t.gameObject.SetActive(true);
                    if (t == rig.root.transform) break;
                }
                gunGo.transform.parent = parent;
                gunGo.transform.localPosition = Vector3.zero;
                gunGo.transform.localRotation = Quaternion.identity;
                gun.Initialize(rig.pc);
                gun.HasBeenPickedUp = true;
                gun.LocalInfiniteAmmo = true;
                gun.blankDuringReload = false;
                gun.reflectDuringReload = false;
                gun.lowersAudioWhileFiring = false;
                gun.SuppressLaserSight = true;

                if (rig.pc.inventory != null)
                {
                    List<Gun> guns = rig.pc.inventory.m_guns;
                    if (guns != null) guns.Add(gun);
                    Dictionary<Gun, float> stowed = rig.pc.inventory.m_gunStowedTime;
                    if (stowed != null) stowed[gun] = 0f;
                    if (secondary)
                        rig.pc.inventory.m_currentSecondaryGun = gun;
                    else
                        rig.pc.inventory.m_currentGun = gun;
                }

                // Activate AFTER binding inventory.CurrentGun/CurrentSecondaryGun: Gun.OnEnable()
                // deactivates itself if m_owner.CurrentGun != this (decompiled/Gun.cs:1554-1557).
                if (!gunGo.activeSelf) gunGo.SetActive(true);
                Renderer[] renderers = gunGo.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i] != null) renderers[i].enabled = false;
                // Batch 2 (#5): disable any AfterImageTrailController and TrailRenderer on shadow guns
                // so shadow guns never emit duplicate trail ghosts.
                AfterImageTrailController[] afterImages = gunGo.GetComponentsInChildren<AfterImageTrailController>(true);
                for (int i = 0; i < afterImages.Length; i++)
                {
                    if (afterImages[i] != null)
                    {
                        afterImages[i].spawnShadows = false;
                        afterImages[i].enabled = false;
                    }
                }
                TrailRenderer[] trailRenderers = gunGo.GetComponentsInChildren<TrailRenderer>(true);
                for (int i = 0; i < trailRenderers.Length; i++)
                {
                    if (trailRenderers[i] != null)
                    {
                        trailRenderers[i].Clear();
                        trailRenderers[i].enabled = false;
                    }
                }

                if (secondary)
                {
                    rig.secondaryGun = gun;
                }
                else
                {
                    rig.activeGun = gun;
                }
            }
            finally { shadowActionDepth--; }
        }

        private void DriveShadowGun(int slot, ShadowPeerRig rig, Gun gun, ref bool wasFiring, ref ushort lastShot,
            Vector3 ghostPos, ushort aimQuant, Vector2 handOffset, byte state, byte phase, ushort operationId)
        {
            if (gun == null) return;
            bool isSecondary = rig != null && object.ReferenceEquals(gun, rig.secondaryGun);
            if (rig != null)
            {
                if (isSecondary) rig.secondaryBeamOperation = operationId;
                else rig.primaryBeamOperation = operationId;
            }
            bool prevDiscard = shadowDiscardActiveShot;
            shadowDiscardActiveShot = true;
            shadowActionDepth++;
            try
            {
                float degrees = aimQuant * 360f / 65535f;
                float rad = degrees * Mathf.Deg2Rad;
                RemoteGunVisual visual;
                Dictionary<int, RemoteGunVisual> visuals = isSecondary
                    ? weaponsState.remoteSecondaryGunVisuals : weaponsState.remoteGunVisuals;
                bool mirrored = visuals.TryGetValue(slot, out visual) && visual.drawReady && visual.gunId == gun.PickupObjectId
                    ? visual.mirrored : MirrorGun(gun.sprite != null && gun.sprite.FlipY, degrees);
                if (gun.preventRotation || gun.usesDirectionalIdleAnimations) mirrored = false;
                Vector3 hand = ghostPos + new Vector3(handOffset.x, handOffset.y, 0f);
                if (gun.transform.parent != null)
                    gun.transform.parent.position = hand;
                if (gun.sprite != null && gun.sprite.FlipY != mirrored) gun.HandleSpriteFlip(mirrored);
                // HandleSpriteFlip restores the prefab's local hand offset. Our sample already
                // includes that offset, so the gun must rotate at the sampled world position.
                gun.transform.localPosition = Vector3.zero;
                Vector3 aimPoint = hand + new Vector3(Mathf.Cos(rad) * 100f, Mathf.Sin(rad) * 100f, 0f);
                if (rig != null && rig.pc != null) rig.pc.unadjustedAimPoint = aimPoint;
                gun.HandleAimRotation(aimPoint, false, 1f);
                if (gun.sprite != null && gun.sprite.renderer != null && gun.sprite.renderer.enabled)
                    gun.ToggleRenderers(false);
                if (gun.LaserSight != null && gun.LaserSight.renderer != null && gun.LaserSight.renderer.enabled)
                    gun.LaserSight.renderer.enabled = false;

                bool held = false;
                try
                {
                    if (gun.IsTrickGun && rig != null)
                    {
                        bool wantAlt = (state & 64) != 0;
                        if (isSecondary) SwapShadowTrickGunForm(rig, gun, wantAlt, ref rig.secondaryTrickAlternate, ref wasFiring);
                        else SwapShadowTrickGunForm(rig, gun, wantAlt, ref rig.primaryTrickAlternate, ref wasFiring);
                    }
                    bool isBeamGun = gun.HasShootStyle(ProjectileModule.ShootStyle.Beam);
                    // Held fire drives only continuous beams. Even if a beam gun has
                    // ordinary side modules, those bodies arrive individually via 0x77.
                    held = isBeamGun && phase != PhaseReload
                        && ((state & 1) != 0 || phase == PhaseFire || phase == PhaseCharge || phase == PhaseSlash);
                    bool shot = !isBeamGun && TakeShadowShot(state, operationId, ref lastShot);
                    shadowDiscardActiveShot = !shot;
                    if (held || shot)
                    {
                        gun.LocalInfiniteAmmo = true;
                        gun.ammo = Mathf.Max(gun.ammo, Mathf.Max(gun.AdjustedMaxAmmo, 100));
                        if (gun.RequiresFundsToShoot && rig != null && rig.pc != null && rig.pc.carriedConsumables != null)
                        {
                            int minFunds = Mathf.Max(gun.CurrencyCostPerShot, 100);
                            if (rig.pc.carriedConsumables.Currency < minFunds)
                                rig.pc.carriedConsumables.Currency = minFunds;
                        }
                        if (gun.IsHeroSword && rig != null && rig.pc != null && rig.pc.healthHaver != null)
                        {
                            PlayerVitals vitals;
                            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null && vitals.maximum > 0f)
                            {
                                float maxHp = Mathf.Max(0.5f, vitals.maximum);
                                float curHp = Mathf.Clamp(vitals.health, 0.5f, maxHp);
                                if (Mathf.Abs(rig.pc.healthHaver.GetMaxHealth() - maxHp) > 0.01f)
                                    rig.pc.healthHaver.SetHealthMaximum(maxHp);
                                rig.pc.healthHaver.ForceSetCurrentHealth(curHp);
                            }
                        }
                        if (gun.ClipCapacity > 0 && gun.ClipShotsRemaining <= 1)
                            gun.MoveBulletsIntoClip(gun.ClipCapacity);
                        if (gun.IsReloading) gun.ClearReloadData();
                        if (shot) gun.ClearCooldowns(); // visual rig only; two queued events may arrive together
                        bool hasLiveBeam = isBeamGun && HasLiveActiveBeam(gun);
                        if (hasLiveBeam && rig != null)
                        {
                            if (isSecondary) rig.secondaryBeamRestartBackoff = 0.15f;
                            else rig.primaryBeamRestartBackoff = 0.15f;
                        }
                        float beamNextAt = rig != null
                            ? (isSecondary ? rig.secondaryBeamRestartNextAt : rig.primaryBeamRestartNextAt) : 0f;
                        bool beamRestart = isBeamGun && !hasLiveBeam && !gun.IsFiring
                            && Time.unscaledTime >= beamNextAt;
                        if (!wasFiring || beamRestart)
                        {
                            if (beamRestart && rig != null)
                            {
                                float curBackoff = isSecondary ? rig.secondaryBeamRestartBackoff : rig.primaryBeamRestartBackoff;
                                if (curBackoff < 0.15f) curBackoff = 0.15f;
                                float nextBackoff = Mathf.Min(curBackoff * 2f, 0.60f);
                                if (isSecondary)
                                {
                                    rig.secondaryBeamRestartNextAt = Time.unscaledTime + curBackoff;
                                    rig.secondaryBeamRestartBackoff = nextBackoff;
                                }
                                else
                                {
                                    rig.primaryBeamRestartNextAt = Time.unscaledTime + curBackoff;
                                    rig.primaryBeamRestartBackoff = nextBackoff;
                                }
                            }
                            Projectile previous = shot ? gun.LastProjectile : null;
                            gun.Attack(null, null);
                            if (shot && rig != null) TakeShadowCollisionSplit(gun, previous, rig.pc);
                        }
                        else if (held) gun.ContinueAttack(true, null);
                        wasFiring = true;
                    }
                    if (!held)
                    {
                        if (rig != null)
                        {
                            if (isSecondary) rig.secondaryBeamRestartBackoff = 0.15f;
                            else rig.primaryBeamRestartBackoff = 0.15f;
                        }
                        if (wasFiring)
                        {
                            if (gun.HasShootStyle(ProjectileModule.ShootStyle.Beam))
                                ForceDestroyShadowGunBeams(gun);
                            gun.CeaseAttack(true, null);
                            wasFiring = false;
                        }
                        else if (gun.HasShootStyle(ProjectileModule.ShootStyle.Beam) && HasLiveActiveBeam(gun))
                        {
                            ForceDestroyShadowGunBeams(gun);
                            gun.CeaseAttack(true, null);
                        }
                    }
                    if (gun.sprite != null && gun.sprite.renderer != null && gun.sprite.renderer.enabled)
                        gun.ToggleRenderers(false);
                }
                catch (Exception ex)
                {
                    if (shadowDriveErrorGunIds.Add(gun.PickupObjectId))
                        LogBoth("ShadowPlayer DriveShadowGun failed gunId=" + gun.PickupObjectId + ": " + ex);
                    if (!held) wasFiring = false;
                }
            }
            finally
            {
                shadowActionDepth--;
                shadowDiscardActiveShot = prevDiscard;
            }
        }

        private void TickShadowPlayer(Peer p, GameObject ghost)
        {
            if (!ShadowPlayerGunsEnabled || GhostWantsShip() || p == null || ghost == null)
            {
                if (p != null) DestroyShadowPeer(p.assignedSlot);
                return;
            }
            if ((Time.frameCount & 63) == 0) PruneDeadShadowObjects();
            int slot = p.assignedSlot;
            ShadowPeerRig rig;
            if (!shadowPeers.TryGetValue(slot, out rig) || rig == null || rig.pc == null
                || rig.root == null || rig.charIdentity != p.charIdentity)
            {
                DestroyShadowPeer(slot);
                rig = CreateShadowPeerRig(p, ghost);
                if (rig == null) return;
                shadowPeers[slot] = rig;
            }

            Vector3 ghostPos = ghost.transform.position;
            rig.root.transform.position = ghostPos;
            SyncShadowBodyPosition(rig.pc, ghostPos);
            if (rig.pc.sprite != null) rig.pc.sprite.FlipX = p.presFlip;

            if (GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.data != null)
            {
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(ghostPos.x), Mathf.FloorToInt(ghostPos.y));
                if (!rig.hasRoomCell || cell != rig.lastRoomCell)
                {
                    rig.lastRoomCell = cell;
                    rig.hasRoomCell = true;
                    RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                    rig.pc.m_currentRoom = room;
                }
            }

            RemoteWeaponDescriptor desc = DescriptorFor(slot);
            ushort primaryGunId = p.presGunPlayed ? p.presGunId : p.remoteGunId;
            ushort primaryAim = p.presGunPlayed ? p.presGunAngle : p.remoteGunAngle;
            Vector2 primaryOffset = p.presGunPlayed ? p.presGunOffset : p.remoteGunOffset;
            bool primaryOut = primaryGunId == NoRemoteGun || (p.remoteGunState & (16 | 32)) != 0
                || p.remotePhase == PhaseThrownOut;
            if (primaryOut) primaryGunId = NoRemoteGun;

            if (rig.activeGunId != primaryGunId)
                EquipShadowGun(rig, primaryGunId, false);
            if (rig.activeGun != null)
            {
                if (desc != null && desc.gunId == primaryGunId && primaryOffset.sqrMagnitude < 1e-6f)
                    primaryOffset = desc.handAnchor;
                bool current = primaryGunId == p.remoteGunId && rig.activeGunId == primaryGunId && !primaryOut;
                byte state = current ? (byte)(p.remoteGunState & 0x7f) : (byte)0;
                ushort op = p.remoteOperationId;
                PrimaryInbox b = slot >= 0 && slot <= MaxPeers ? primaryInbox[slot] : null;
                if (current && b != null && ReferenceEquals(b.peer, p)
                    && b.resets == p.poseGate.Watermark.Resets
                    && b.character == p.charIdentity && b.gun == primaryGunId
                    && b.floor == p.floor && b.floor == (IsClient ? myFloor : hostFloorCounter))
                {
                    if (!ReferenceEquals(rig.primarySource, b))
                    {
                        rig.primarySource = b;
                        rig.lastPrimaryShot = 0;
                    }
                    b.Trim(Time.unscaledTime);
                    while (b.q.Count != 0 && b.q.Peek().op == rig.lastPrimaryShot)
                        b.q.Dequeue();
                    if (b.q.Count != 0)
                    {
                        op = b.q.Dequeue().op;
                        state |= ShadowShotBit;
                    }
                }
                DriveShadowGun(slot, rig, rig.activeGun, ref rig.wasFiring, ref rig.lastPrimaryShot,
                    ghostPos, primaryAim, primaryOffset, state,
                    current ? p.remotePhase : PhaseIdle, op);
            }
            TickShadowFallbackScareEnemies(p, rig, primaryGunId, primaryAim, primaryOut);

            ushort secondaryGunId = NoRemoteGun;
            RemoteSecondarySample secSample = default(RemoteSecondarySample);
            bool hasSecSample = weaponsState.remoteSecondarySamples.TryGetValue(slot, out secSample) && secSample.Matches(desc);
            if (hasSecSample) secondaryGunId = desc.secondaryGunId;
            if (rig.secondaryGunId != secondaryGunId)
                EquipShadowGun(rig, secondaryGunId, true);
            if (hasSecSample && rig.secondaryGun != null && rig.secondaryGunId == secondaryGunId)
            {
                Vector2 offset = secSample.offset.sqrMagnitude < 1e-6f && desc != null
                    ? desc.secondaryHandAnchor : secSample.offset;
                DriveShadowGun(slot, rig, rig.secondaryGun, ref rig.secondaryWasFiring, ref rig.lastSecondaryShot,
                    ghostPos, secSample.angle, offset, secSample.state, secSample.phase, secSample.operationId);
            }

            if (rig.pc != null && rig.pc.specRigidbody != null
                && rig.pc.specRigidbody.OnPostRigidbodyMovement != null
                && CompatBeamRelayPolicy.CanDriveShadowPostMovement(pickupWireMap,
                    rig.activeGun != null, rig.activeGunId,
                    rig.secondaryGun != null, rig.secondaryGunId))
            {
                shadowActionDepth++;
                try
                {
                    rig.pc.specRigidbody.OnPostRigidbodyMovement(
                        rig.pc.specRigidbody, Vector2.zero, IntVector2.Zero);
                }
                finally { shadowActionDepth--; }
            }
            // A shadow beam can start after its mesh, including on a replaced gun.
            SyncShadowPrimaryBeams(slot);
        }

        private void DestroyShadowPeer(int slot)
        {
            ShadowPeerRig rig;
            if (!shadowPeers.TryGetValue(slot, out rig)) return;
            shadowPeers.Remove(slot);
            if (rig == null) return;
            shadowActionDepth++;
            try
            {
                if (rig.activeGun != null)
                {
                    ForceDestroyShadowGunBeams(rig.activeGun);
                    try { rig.activeGun.CeaseAttack(false, null); } catch (Exception) { }
                    UnityEngine.Object.Destroy(rig.activeGun.gameObject);
                }
                if (rig.secondaryGun != null)
                {
                    ForceDestroyShadowGunBeams(rig.secondaryGun);
                    try { rig.secondaryGun.CeaseAttack(false, null); } catch (Exception) { }
                    UnityEngine.Object.Destroy(rig.secondaryGun.gameObject);
                }
                ClearShadowFallbackScareEnemies(rig);
                if (rig.pc != null && rig.pc.specRigidbody != null)
                    rig.pc.specRigidbody.OnPostRigidbodyMovement = null;
                DestroyShadowRoot(rig.root, rig.pc);
            }
            finally { shadowActionDepth--; }
        }

        private void ClearShadowFallbackScareEnemies(ShadowPeerRig rig)
        {
            if (rig == null || !rig.fallbackScareActive || rig.fallbackScareFleeData == null) return;
            rig.fallbackScareActive = false;
            RoomHandler room = rig.pc != null ? rig.pc.CurrentRoom : null;
            if (room == null) return;
            scareEnemiesScratch.Clear();
            room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All, ref scareEnemiesScratch);
            if (scareEnemiesScratch != null)
            {
                for (int i = 0; i < scareEnemiesScratch.Count; i++)
                {
                    AIActor actor = scareEnemiesScratch[i];
                    if (actor && actor.behaviorSpeculator
                        && ReferenceEquals(actor.behaviorSpeculator.FleePlayerData, rig.fallbackScareFleeData))
                        actor.behaviorSpeculator.FleePlayerData = null;
                }
                scareEnemiesScratch.Clear();
            }
        }

        // Fallback for ScareEnemiesModifier guns (e.g. JK-47) when stockShadowGuns is unavailable
        // (e.g. COMPAT-SHADOW-PREEMPTED) so rig.activeGun is null on Host.
        private void TickShadowFallbackScareEnemies(Peer p, ShadowPeerRig rig, ushort primaryGunId,
            ushort primaryAim, bool primaryOut)
        {
            if (IsClient || !hosting || p == null || rig == null || rig.pc == null) return;
            if ((rig.activeGun != null && rig.activeGunId == primaryGunId)
                || primaryOut || primaryGunId == NoRemoteGun || !PickupObjectDatabase.HasInstance)
            {
                ClearShadowFallbackScareEnemies(rig);
                return;
            }
            Gun prefabGun = PickupObjectDatabase.GetById(primaryGunId) as Gun;
            ScareEnemiesModifier template = prefabGun != null ? prefabGun.GetComponent<ScareEnemiesModifier>() : null;
            if (template == null || template.FleeData == null || rig.pc.CurrentRoom == null)
            {
                ClearShadowFallbackScareEnemies(rig);
                return;
            }
            if (rig.fallbackScareFleeData == null || rig.fallbackScareGunId != primaryGunId)
            {
                ClearShadowFallbackScareEnemies(rig);
                FleePlayerData data = new FleePlayerData();
                data.Player = rig.pc;
                data.StartDistance = template.FleeData.StartDistance;
                data.DeathDistance = template.FleeData.DeathDistance;
                data.StopDistance = template.FleeData.StopDistance;
                rig.fallbackScareFleeData = data;
                rig.fallbackScareGunId = primaryGunId;
            }
            else
            {
                rig.fallbackScareFleeData.Player = rig.pc;
            }
            bool isReloading = (p.remoteGunState & 2) != 0 || p.remotePhase == PhaseReload;
            bool active = !template.OnlyFearDuringReload || isReloading;
            scareEnemiesScratch.Clear();
            rig.pc.CurrentRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All, ref scareEnemiesScratch);
            if (scareEnemiesScratch == null || scareEnemiesScratch.Count == 0)
            {
                rig.fallbackScareActive = false;
                return;
            }
            float currentAngle = primaryAim * 360f / 65535f;
            Vector2 centerPosition = rig.pc.CenterPosition;
            bool anyScared = false;
            for (int i = 0; i < scareEnemiesScratch.Count; i++)
            {
                AIActor actor = scareEnemiesScratch[i];
                if (actor && actor.healthHaver && actor.IsNormalEnemy && actor.IsWorthShootingAt
                    && !actor.healthHaver.IsBoss && !actor.healthHaver.IsDead && actor.behaviorSpeculator)
                {
                    bool inCone = BraveMathCollege.AbsAngleBetween(currentAngle,
                        BraveMathCollege.Atan2Degrees(actor.CenterPosition - centerPosition)) < template.ConeAngle;
                    if (active && inCone)
                    {
                        actor.behaviorSpeculator.FleePlayerData = rig.fallbackScareFleeData;
                        anyScared = true;
                    }
                    else if (ReferenceEquals(actor.behaviorSpeculator.FleePlayerData, rig.fallbackScareFleeData))
                    {
                        actor.behaviorSpeculator.FleePlayerData = null;
                    }
                }
            }
            scareEnemiesScratch.Clear();
            rig.fallbackScareActive = anyScared;
        }

        private void ClearShadowPlayers()
        {
            foreach (HiddenShadowPrimaryBeam hidden in hiddenShadowPrimaryBeams.Values)
            {
                if (hidden.renderer != null) hidden.renderer.enabled = true;
                if (hidden.impact != null) hidden.impact.enabled = true;
            }
            hiddenShadowPrimaryBeams.Clear();
            Array.Clear(primaryInbox, 0, primaryInbox.Length);
            weaponsState.primaryShot = weaponsState.secondaryShot = default(ShadowShotHand);
            shadowDriveErrorGunIds.Clear();
            if (!sessionStarted)
            {
                localTrickGunAlternate.Clear();
                transformedGunTargetIds.Clear();
            }
            if (shadowPeers.Count == 0 && shadowPlayerSet.Count == 0
                && shadowProjectiles.Count == 0 && shadowBeams.Count == 0
                && shadowRootTransforms.Count == 0 && shadowEntityTransforms.Count == 0
                && shadowEffectFrames.Count == 0 && shadowEffectDepth == 0)
                return;
            List<int> slots = new List<int>(shadowPeers.Keys);
            for (int i = 0; i < slots.Count; i++) DestroyShadowPeer(slots[i]);
            if (shadowBeams.Count > 0)
            {
                shadowDestroyBeamScratch.Clear();
                shadowDestroyBeamVisited.Clear();
                foreach (BeamController orphanBeam in shadowBeams)
                    if (orphanBeam != null) shadowDestroyBeamScratch.Add(orphanBeam);
                for (int i = 0; i < shadowDestroyBeamScratch.Count; i++)
                    ForceDestroyShadowBeamRecursive(shadowDestroyBeamScratch[i]);
                shadowDestroyBeamScratch.Clear();
                shadowDestroyBeamVisited.Clear();
            }
            foreach (Projectile proj in shadowProjectiles)
            {
                RestoreShadowSplit(proj);
                if (proj != null && proj.gameObject != null)
                    UnityEngine.Object.Destroy(proj.gameObject);
            }
            shadowProjectiles.Clear();
            shadowSplitLeases.Clear();
            shadowBeams.Clear();
            shadowBeamSourceGunIds.Clear();
            shadowEntityTransforms.Clear();
            shadowEffectFrames.Clear();
            shadowEffectDepth = 0;
        }
    }
}
