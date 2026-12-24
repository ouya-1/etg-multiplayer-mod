using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerViewport = 0x7B;
        private const int PlayerViewportSize = PlayerPacketRules.ViewportPacketSize;

        private sealed class EnemyViewsState
        {
            internal readonly PoseBufferSlot viewportSend = new PoseBufferSlot(PlayerViewportSize);
            internal uint localViewportSequence;
            internal float viewportSendTimer;
            internal long playerViewportAccepted, remoteEnemyViewportScopes;
            // Every remote participant's last accepted 0x7B camera rectangle (the same
            // freshness gates TryRemoteViewport applies) plus the authority's own gameplay
            // camera.  The host is a player like any other: its own screen is part of the
            // union, so an enemy only the host can see is still published.
            internal readonly ScopeRect[] enemyScopeViewports = new ScopeRect[MaxPeers + 1];
            // This process's own gameplay camera.  On the authority it is part of the published
            // union; on a client it is what decides whether a stale replica is parked.  It is
            // deliberately narrower than the viewport a client reports: with no local player in
            // a live run (menu, foyer, a load in progress) this term contributes nothing, because
            // the awake-room term already covers the local player's room and the trim must not
            // depend on the menu camera being somewhere sensible.
            internal int localViewportFrame = -1;
            internal Rect localViewportBounds;
            internal bool localViewportValid;
        }

        private readonly EnemyViewsState enemyViewsState = new EnemyViewsState();

        private static readonly FieldInfo NativeBehaviorActor = AccessTools.Field(typeof(BasicAttackBehavior), "m_aiActor");

        internal struct PlayerViewport
        {
            public Rect bounds;
            public Guid process;
            public uint epoch, sequence;
            public int floor;
            public float receivedAt;

            public bool Matches(Guid identity, uint currentEpoch, int currentFloor)
            {
                return process != Guid.Empty && process == identity && epoch == currentEpoch && floor == currentFloor;
            }
        }

        private sealed class EnemyViewportScope
        {
            public Rect bounds;
            public SpeculativeRigidbody target;
            public RoomHandler destination;
            public AIActor teleportActor;
            public List<SpeculativeRigidbody> additionalTargets;
            public float minimumDistanceSquared, maximumDistanceSquared;
            public bool hasViewport, redirecting;
        }

        [ThreadStatic]
        private static EnemyViewportScope enemyViewportScope;

        private static void BuildPlayerViewport(byte slot, Guid process, uint sequence, Rect bounds, byte[] packet)
        {
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgPlayerViewport; packet[5] = slot; packet[6] = 0; packet[7] = ProtocolRevision;
            if (EnvelopeCodec.ReadGuid(packet, 8) != process)
                Array.Copy(process.ToByteArray(), 0, packet, 8, 16);
            ProjectileWire.WriteUInt32(packet, 24, sequence);
            ProjectileWire.WriteSingle(packet, 28, bounds.xMin);
            ProjectileWire.WriteSingle(packet, 32, bounds.yMin);
            ProjectileWire.WriteSingle(packet, 36, bounds.xMax);
            ProjectileWire.WriteSingle(packet, 40, bounds.yMax);
        }

        private static bool IsCompletePlayerViewport(byte[] packet)
        {
            return IsCompletePlayerViewportSlice(new PacketSlice(packet));
        }

        private static bool IsCompletePlayerViewportSlice(PacketSlice packet)
        {
            return PlayerPacketRules.IsCompletePlayerViewportSlice(packet, MaxPeers);
        }

        private void TickPlayerViewport(float dt)
        {
            enemyViewsState.viewportSendTimer -= dt;
            // The viewport is advisory camera state: the host uses it to decide
            // which rooms a remote player can see, and it stays meaningful while
            // a floor is loading.  Coupling it to LocalVitalsReady() (settled
            // floor, no pending load, player with a hitbox and a room) made
            // clients report nothing for whole stages - the exploration fixture
            // saw 225 packets in one run and 0 in another - so the gate is now
            // only "is there a gameplay camera in a live session".
            GameManager gm = GameManager.Instance;
            if (enemyViewsState.viewportSendTimer > 0f || !IsClient || mySlot <= 0 || !sessionStarted
                || gm == null || gm.IsFoyer || Camera.main == null || gm.MainCameraController == null) return;
            enemyViewsState.viewportSendTimer = 0.1f;
            Vector2 lower = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay);
            Vector2 upper = BraveUtility.ViewportToWorldpoint(Vector2.one, ViewportType.Gameplay);
            byte[] packet = enemyViewsState.viewportSend.Rent(PlayerViewportSize);
            try
            {
                BuildPlayerViewport(mySlot, connectionProcessId, ++enemyViewsState.localViewportSequence,
                    Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y), packet);
                if (IsCompletePlayerViewport(packet)) SendWorldPacket(packet, manualPeer);
            }
            finally { enemyViewsState.viewportSend.Return(packet); }
        }

        private void HandlePlayerViewport(byte[] packet, Peer peer)
        {
            if (!IsCompletePlayerViewport(packet))
            {
                ViewportRejected("malformed", peer, packet);
                return;
            }
            if (peer.recoveryRequired || peer.hostResumeRequired)
            {
                ViewportRejected(peer.recoveryRequired ? "recovery-pending" : "host-resume-pending", peer, packet);
                return;
            }
            if (packet[5] != peer.assignedSlot)
            {
                ViewportRejected("slot packet=" + packet[5] + " peer=" + peer.assignedSlot, peer, packet);
                return;
            }
            if (ReadParticipantId(packet, 8) != peer.processIdentity)
            {
                ViewportRejected("process-identity mismatch", peer, packet);
                return;
            }
            uint sequence = BitConverter.ToUInt32(packet, 24);
            PlayerViewport previous = peer.viewport;
            if (previous.Matches(peer.processIdentity, sessionEpoch, hostFloorCounter)
                && unchecked((int)(sequence - previous.sequence)) <= 0) return;
            peer.viewport = new PlayerViewport {
                bounds = Rect.MinMaxRect(BitConverter.ToSingle(packet, 28), BitConverter.ToSingle(packet, 32),
                    BitConverter.ToSingle(packet, 36), BitConverter.ToSingle(packet, 40)),
                sequence = sequence, process = peer.processIdentity, epoch = sessionEpoch,
                floor = hostFloorCounter, receivedAt = Time.unscaledTime
            };
            enemyViewsState.playerViewportAccepted++;
        }

        // A rejected viewport report used to be invisible, which made a broken
        // camera-report chain indistinguishable from clients never reporting.
        // Rate-limited so a mismatch storm cannot flood the log.
        private readonly Dictionary<string, float> viewportRejectLogAt = new Dictionary<string, float>();

        private void ViewportRejected(string reason, Peer peer, byte[] packet)
        {
            string channel = "viewport:" + reason;
            float last;
            if (viewportRejectLogAt.TryGetValue(channel, out last) && Time.unscaledTime - last < 5f) return;
            viewportRejectLogAt[channel] = Time.unscaledTime;
            LogBoth("Player viewport rejected (" + reason + "): slot=" + (packet != null && packet.Length > 5 ? packet[5] : 255)
                + " peerSlot=" + (peer != null ? peer.assignedSlot : -1)
                + " peerProcess=" + (peer != null ? peer.processIdentity.ToString() : "-"));
        }

        // Gate diagnostics for reports dropped before the handler runs, so a
        // broken camera-report chain always names its stage instead of failing
        // silently.  Only viewport reports are traced.
        private readonly Dictionary<string, float> viewportGateLogAt = new Dictionary<string, float>();

        private void ViewportGateRejected(string stage, string detail)
        {
            string channel = "viewport-gate:" + stage;
            float last;
            if (viewportGateLogAt.TryGetValue(channel, out last) && Time.unscaledTime - last < 5f) return;
            viewportGateLogAt[channel] = Time.unscaledTime;
            LogBoth("Player viewport dropped at " + stage + " (" + detail + ")");
        }

        private bool TryRemoteViewport(SpeculativeRigidbody target, out Rect bounds)
        {
            bounds = new Rect();
            if (target == null) return false;
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in remoteTargetBodies)
            {
                if (pair.Value != target) continue;
                foreach (Peer peer in peers.Values)
                {
                    if (peer.assignedSlot != pair.Key || peer.lastRx >= PeerTimeout
                        || peer.recoveryRequired || peer.hostResumeRequired) continue;
                    PlayerViewport view = peer.viewport;
                    if (!view.Matches(peer.processIdentity, sessionEpoch, hostFloorCounter)
                        || Time.unscaledTime - view.receivedAt > 1.5f) continue;
                    Rect nearView = view.bounds;
                    nearView.xMin -= 2f; nearView.yMin -= 2f; nearView.xMax += 2f; nearView.yMax += 2f;
                    if (!nearView.Contains(target.UnitCenter)) continue;
                    bounds = view.bounds;
                    return true;
                }
            }
            return false;
        }

        // ---- alive-set convergence (plan V-6 / user ruling #7, 2026-09-20) --------
        // The snapshot set used to be "every tracked enemy on the authority's floor"
        // (Mod.cs:2578), so a visited-but-empty room kept streaming 10 Hz poses for
        // bodies no player could see.  It is now the union of
        //     (1) enemies in an awake room, and
        //     (2) enemies inside some player's gameplay viewport,
        // which is a strict subset of the cross-floor set.  Nothing else changes:
        // placement, poses, terminals and removals still flow for every enemy in it.
        //
        // The boundary cases the caller cannot express on its own live here:
        //   * a floor load or a generation pass never filters (the `loading` term);
        //   * `!sessionStarted` keeps publishing every tracked enemy (the caller's
        //     short circuit, kept exactly as it was);
        //   * an enemy whose floor is not the authority's is never published (the
        //     caller's floor gate, kept exactly as it was);
        //   * anything this predicate cannot resolve answers "send" (fail-open).
        private bool ShouldSyncEnemy(EnemyState state, int viewportCount)
        {
            if (!sessionStarted) return true;
            if (state == null || state.floor != hostFloorCounter) return false;
            return PublishedEnemyScope(state.actor, viewportCount);
        }

        // Gathers the Unity inputs for EnemyScopeConvergence.ShouldSend.  Every failure
        // to read an input is reported as "unresolved", never as a boolean false, so the
        // table's fail-open direction is the only place that decides.
        private bool PublishedEnemyScope(AIActor actor, int viewportCount)
        {
            GameManager gm = GameManager.Instance;
            bool loading = gm == null || gm.IsLoadingLevel || Dungeonator.Dungeon.IsGenerating;
            bool haveTable = gm != null && gm.Dungeon != null && gm.Dungeon.data != null;
            float x = 0f, y = 0f;
            bool pointResolved = false;
            if (actor != null && actor.gameObject != null)
            {
                try
                {
                    SpeculativeRigidbody body = actor.specRigidbody;
                    Vector2 point = body != null ? body.UnitCenter : (Vector2)actor.transform.position;
                    x = point.x; y = point.y;
                    pointResolved = true;
                }
                catch (Exception) { }
            }
            bool roomResolved = false, roomAwake = false, roomVisible = false;
            if (haveTable && pointResolved)
                ResolveScopeRoom(x, y, out roomResolved, out roomAwake, out roomVisible);
            bool inViewport = pointResolved && EnemyScopeConvergence.AnyViewportContains(enemyViewsState.enemyScopeViewports, viewportCount, x, y);
            return EnemyScopeConvergence.ShouldSend(loading, enemyScopeRosterObserved, pointResolved,
                inViewport, roomResolved, roomAwake, roomVisible);
        }

        // Awake = the authority's own roster (occupied rooms and their neighbours - the
        // same set KeepOccupiedRoomActive pins active) or a room the game's camera is
        // showing right now.
        //
        // The native half is `visibility == CURRENT`, NOT `room.hierarchyParent.gameObject
        // .activeSelf`: nothing in this build ever toggles a Room_ object
        // (RoomHandler.SetRoomActive only touches m_roomMotionHandler, and no caller
        // SetActive()s hierarchyParent), so that field reads true for every room and would
        // have silently disabled the whole trim.  `visibility` is the live signal:
        // OnBecameVisible sets CURRENT and OnBecameInvisible clears it, and
        // KeepOccupiedRoomVisible already refuses that clear for a room a remote player
        // occupies - so this term is exactly "shown on some screen right now".
        private void ResolveScopeRoom(float x, float y, out bool resolved, out bool awake, out bool visible)
        {
            resolved = false; awake = false; visible = false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            try
            {
                IntVector2 cell = new Vector2(x, y).ToIntVector2(VectorConversions.Floor);
                if (!gm.Dungeon.data.CheckInBoundsAndValid(cell)) return;
                RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
                if (room == null) return;
                resolved = true;
                awake = awakeNetworkRooms.Contains(room);
                visible = room.visibility == RoomHandler.VisibilityStatus.CURRENT;
            }
            catch (Exception) { }   // unresolved: the table answers "send"
        }

        private int CollectEnemyScopeViewports()
        {
            int count = 0;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                if (peer == null || peer.lastRx >= PeerTimeout || peer.recoveryRequired
                    || peer.hostResumeRequired) continue;
                PlayerViewport view = peer.viewport;
                if (!view.Matches(peer.processIdentity, sessionEpoch, hostFloorCounter)
                    || Time.unscaledTime - view.receivedAt > 1.5f) continue;
                if (count >= enemyViewsState.enemyScopeViewports.Length) break;
                Rect bounds = view.bounds;
                enemyViewsState.enemyScopeViewports[count++] = new ScopeRect(bounds.xMin, bounds.yMin, bounds.xMax, bounds.yMax);
            }
            if (count < enemyViewsState.enemyScopeViewports.Length)
            {
                Rect local;
                if (LocalGameplayViewport(out local))
                    enemyViewsState.enemyScopeViewports[count++] = new ScopeRect(local.xMin, local.yMin, local.xMax, local.yMax);
            }
            return count;
        }

        private bool LocalGameplayViewport(out Rect bounds)
        {
            if (enemyViewsState.localViewportFrame != Time.frameCount)
            {
                enemyViewsState.localViewportFrame = Time.frameCount;
                enemyViewsState.localViewportValid = ReadLocalGameplayViewport(out enemyViewsState.localViewportBounds);
            }
            bounds = enemyViewsState.localViewportBounds;
            return enemyViewsState.localViewportValid;
        }

        private bool ReadLocalGameplayViewport(out Rect bounds)
        {
            bounds = new Rect();
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsFoyer || gm.PrimaryPlayer == null
                    || gm.MainCameraController == null || Camera.main == null) return false;
                Vector2 lower = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay);
                Vector2 upper = BraveUtility.ViewportToWorldpoint(Vector2.one, ViewportType.Gameplay);
                bounds = Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
                return bounds.width >= 1f && bounds.height >= 1f;
            }
            catch (Exception) { return false; }
        }

        // ---- replica scope parking (connected surface ①) --------------------------
        // With the set converged, an enemy no player can see stops receiving poses, and
        // the client's two silence-based reactions used to fight each other over it:
        // TickEnemyRecovery asked for it every 0.25s (the host answers a request for a
        // live enemy with a definition, which refreshed nothing, so the same id was asked
        // again immediately) and after 3s TickEnemyGhosts destroyed the replica, which the
        // next pose then had to rebuild.  A replica whose last pose has gone stale while it
        // is outside this client's own gameplay viewport is parked instead: frozen, never
        // reclaimed and never destroyed.  Any pose that does arrive refreshes its clocks and
        // un-parks it, and walking the local player back up to it re-arms the ordinary
        // revalidation (one request, then the host's answer decides).
        //
        // Parking also keeps the replica's guid alive, which is what lets a late bullet
        // from an out-of-scope owner resolve its template without reviving the owner
        // (EtgMultiplayerProjectiles.CreateRemoteProjectile).
        private const float EnemyReplicaStaleSeconds = 1.2f;   // the stale-reclaim window
        private const float EnemyReplicaParkRadius = 26f;      // used only if the camera is unreadable

        private bool EnemyReplicaParked(EnemyState state, Rect local, bool hasViewport)
        {
            if (!IsClient || state == null) return false;
            if (Time.unscaledTime - state.lastPoseAt <= EnemyReplicaStaleSeconds) return false;
            AIActor actor = state.actor;
            if (actor == null || actor.gameObject == null) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return false;
            Vector2 point;
            try
            {
                point = actor.specRigidbody != null
                    ? actor.specRigidbody.UnitCenter : (Vector2)actor.transform.position;
            }
            catch (Exception) { return false; }
            // The local screen is the honest test: an enemy this client can see may well be
            // mid-packet-loss, so it keeps the ordinary reclaim and the ordinary destroy.
            if (hasViewport)
            {
                ScopeRect screen = new ScopeRect(local.xMin, local.yMin, local.xMax, local.yMax);
                return !screen.Contains(point.x, point.y, EnemyScopeConvergence.ViewportPad);
            }
            // No readable gameplay camera (foyer, transitional frame): fall back to a fixed
            // radius, still well outside a normal gameplay screen.
            Vector2 playerPoint;
            try
            {
                playerPoint = gm.PrimaryPlayer.specRigidbody != null
                    ? gm.PrimaryPlayer.specRigidbody.UnitCenter : (Vector2)gm.PrimaryPlayer.transform.position;
            }
            catch (Exception) { return false; }
            return (point - playerPoint).sqrMagnitude > EnemyReplicaParkRadius * EnemyReplicaParkRadius;
        }

        [ThreadStatic] private static Vector2? remoteRoomEnterCenter;

        // Change only the primary player's measured center in these two native methods.
        // Ordinary or genuinely nested local OnEntered calls do not own the active token.
        public static Vector2 RoomEnterPlayerCenter(Vector2 nativeCenter, AIActor actor)
        {
            EtgMultiplayerPlugin p = Instance;
            return remoteRoomEnterCenter.HasValue && p != null && p.sessionStarted && !p.IsClient
                && p.remoteRoomEntryScope.ShouldSkipPhysics(actor.ParentRoom, GameManager.Instance.PrimaryPlayer)
                ? remoteRoomEnterCenter.Value : nativeCenter;
        }

        public static IEnumerable<CodeInstruction> RoomEnterCenterTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> body = new List<CodeInstruction>(original);
            MethodInfo primary = AccessTools.PropertyGetter(typeof(GameManager), "PrimaryPlayer");
            MethodInfo rigidbody = AccessTools.PropertyGetter(typeof(BraveBehaviour), "specRigidbody");
            MethodInfo center = AccessTools.PropertyGetter(typeof(SpeculativeRigidbody), "UnitCenter");
            int match = -1;
            for (int i = 2; i + 1 < body.Count; i++)
            {
                if (!Equals(body[i].operand, center) || !Equals(body[i - 1].operand, rigidbody)) continue;
                // OnPlayerEntered reads PrimaryPlayer inline; TeleportSomewhere saves its
                // center into the validator closure. Do not replace actor/other-player centers.
                FieldInfo captured = body[i + 1].operand as FieldInfo;
                if (!Equals(body[i - 2].operand, primary)
                    && !(body[i + 1].opcode == OpCodes.Stfld && captured != null
                        && captured.Name == "playerPosition" && captured.DeclaringType.DeclaringType == typeof(AIActor))) continue;
                if (match != -1) throw new InvalidOperationException("Ambiguous AIActor room-entry center");
                match = i;
            }
            if (match < 0) throw new InvalidOperationException("Missing AIActor room-entry center");
            body.InsertRange(match + 1, new CodeInstruction[] { new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, typeof(EtgMultiplayerPlugin).GetMethod("RoomEnterPlayerCenter")) });
            return body;
        }

        private void InstallEnemyViewportHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            foreach (Type behavior in new Type[] { typeof(TeleportBehavior), typeof(SpectreTeleportBehavior),
                typeof(ShelletonRespawnController), typeof(SummonEnemyBehavior) })
                harmony.Patch(AccessTools.Method(behavior,
                    behavior == typeof(ShelletonRespawnController) ? "Reposition"
                        : behavior == typeof(SummonEnemyBehavior) ? "PrepareSpawn" : "DoTeleport"),
                    prefix: new HarmonyMethod(hooks.GetMethod("EnemyViewportPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("EnemyViewportFinalizer")));
            foreach (string method in new string[] { "Update", "Flee" })
                harmony.Patch(AccessTools.Method(typeof(KeybulletFleeBehavior), method),
                    prefix: new HarmonyMethod(hooks.GetMethod("EnemyViewportPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("EnemyViewportFinalizer")));
            harmony.Patch(AccessTools.Method(typeof(KeybulletFleeBehavior), "GetFleePoint"),
                transpiler: new HarmonyMethod(hooks.GetMethod("EnemyTeleportBodyTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(BraveUtility), "ViewportToWorldpoint"),
                prefix: new HarmonyMethod(hooks.GetMethod("EnemyViewportQueryPrefix")));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "GetRandomAvailableCell", new Type[] {
                typeof(IntVector2?), typeof(CellTypes?), typeof(bool), typeof(CellValidator) }),
                prefix: new HarmonyMethod(hooks.GetMethod("EnemyTeleportRoomPrefix")));
            harmony.Patch(AccessTools.Method(typeof(TeleportBehavior), "IsReady"),
                prefix: new HarmonyMethod(hooks.GetMethod("RemoteTeleportReadyPrefix")));
            harmony.Patch(AccessTools.Method(typeof(ShelletonRespawnController), "Reposition"),
                transpiler: new HarmonyMethod(hooks.GetMethod("EnemyTeleportBodyTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(MoveErraticallyBehavior), "Upkeep"),
                postfix: new HarmonyMethod(hooks.GetMethod("ErraticMovementViewportPostfix")));
            HarmonyMethod enterCenter = new HarmonyMethod(hooks.GetMethod("RoomEnterCenterTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "OnPlayerEntered", new Type[] { typeof(PlayerController) }),
                transpiler: enterCenter);
            harmony.Patch(AccessTools.Method(typeof(AIActor), "TeleportSomewhere", new Type[] { typeof(IntVector2?), typeof(bool) }),
                transpiler: enterCenter);
            LogBoth("Remote gameplay viewport and scoped native enemy teleport hooks installed.");
        }

        public static void ErraticMovementViewportPostfix(MoveErraticallyBehavior __instance, bool __runOriginal,
            AIActor ___m_aiActor, ref IntVector2 ___m_cachedCameraBottomLeft, ref IntVector2 ___m_cachedCameraBottomRight)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__runOriginal || !__instance.StayOnScreen || plugin == null || !plugin.hosting
                || !plugin.sessionStarted || ___m_aiActor == null) return;
            Rect bounds;
            if (!plugin.TryRemoteViewport(___m_aiActor.TargetRigidbody, out bounds)) return;
            ___m_cachedCameraBottomLeft = bounds.min.ToIntVector2(VectorConversions.Ceil);
            ___m_cachedCameraBottomRight = bounds.max.ToIntVector2(VectorConversions.Floor) - IntVector2.One;
        }

        public static void EnemyViewportPrefix(object __instance, ref object __state)
        {
            __state = enemyViewportScope;
            enemyViewportScope = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !GameManager.HasInstance || !plugin.LocalVitalsReady()) return;
            ShelletonRespawnController respawn = __instance as ShelletonRespawnController;
            AIActor actor = respawn != null ? respawn.aiActor : (AIActor)NativeBehaviorActor.GetValue(__instance);
            if (actor == null) return;
            plugin.UpdateNetworkEnemyTarget(actor, true);
            SpeculativeRigidbody target = actor.TargetRigidbody;
            TeleportBehavior teleport = __instance as TeleportBehavior;
            Rect bounds;
            bool hasViewport = plugin.TryRemoteViewport(target, out bounds);
            RoomHandler destination = null;
            RoomHandler candidateRoom = actor.ParentRoom;
            if (teleport != null && teleport.AllowCrossRoomTeleportation)
            {
                candidateRoom = GameManager.Instance.BestActivePlayer.CurrentRoom;
                if (hasViewport)
                {
                    destination = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                        target.UnitCenter.ToIntVector2(VectorConversions.Floor));
                    if (destination != null) candidateRoom = destination;
                }
            }
            List<SpeculativeRigidbody> additionalTargets = teleport == null ? null
                : plugin.RemoteTeleportAdditionalPlayers(actor, target, candidateRoom);
            if (!hasViewport && additionalTargets == null) return;
            EnemyViewportScope scope = new EnemyViewportScope { bounds = bounds, target = target,
                destination = destination, hasViewport = hasViewport,
                teleportActor = additionalTargets == null ? null : actor,
                additionalTargets = additionalTargets,
                minimumDistanceSquared = teleport == null || teleport.MinDistanceFromPlayer <= 0f
                    ? 0f : teleport.MinDistanceFromPlayer * teleport.MinDistanceFromPlayer,
                maximumDistanceSquared = teleport == null || teleport.MaxDistanceFromPlayer <= 0f
                    ? 0f : teleport.MaxDistanceFromPlayer * teleport.MaxDistanceFromPlayer };
            enemyViewportScope = scope;
            if (hasViewport) plugin.enemyViewsState.remoteEnemyViewportScopes++;
        }

        private List<SpeculativeRigidbody> RemoteTeleportAdditionalPlayers(AIActor actor,
            SpeculativeRigidbody target, RoomHandler room)
        {
            if (actor == null || target == null || room == null) return null;
            PlayerController nativeTarget = actor.PlayerTarget as PlayerController;
            PlayerController nativeOther = GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
                && nativeTarget != null ? GameManager.Instance.GetOtherPlayer(nativeTarget) : null;
            List<SpeculativeRigidbody> result = null;
            foreach (PlayerController player in GameManager.Instance.AllPlayers)
            {
                if (player == null || player.IsGhost || player.healthHaver == null || !player.healthHaver.IsAlive
                    || player.CurrentRoom != room || player.specRigidbody == null || player.specRigidbody == target
                    || player == nativeOther) continue;
                if (result == null) result = new List<SpeculativeRigidbody>();
                result.Add(player.specRigidbody);
            }
            foreach (KeyValuePair<int, SpeculativeRigidbody> entry in remoteTargetBodies)
            {
                Peer peer;
                if (entry.Value == null || entry.Value == target
                    || !remotePlayers.TryGetValue(entry.Key, out peer) || ResolveRemoteRoom(peer) != room) continue;
                if (result == null) result = new List<SpeculativeRigidbody>();
                result.Add(entry.Value);
            }
            return result;
        }

        private static bool RemoteTeleportCellPasses(EnemyViewportScope scope, IntVector2 cell)
        {
            if (scope.teleportActor == null || scope.additionalTargets == null) return true;
            PixelCollider actorHitbox = scope.teleportActor.specRigidbody.HitboxPixelCollider;
            Vector2 lower = new Vector2(cell.x + 0.5f * (scope.teleportActor.Clearance.x - actorHitbox.UnitWidth), cell.y);
            Vector2 upper = lower + actorHitbox.UnitDimensions;
            foreach (SpeculativeRigidbody target in scope.additionalTargets)
            {
                PixelCollider targetHitbox = target.HitboxPixelCollider;
                float distanceSquared = BraveMathCollege.AABBDistanceSquared(lower, upper,
                    targetHitbox.UnitBottomLeft, targetHitbox.UnitTopRight);
                if (scope.minimumDistanceSquared > 0f && distanceSquared < scope.minimumDistanceSquared) return false;
                if (scope.maximumDistanceSquared > 0f && distanceSquared > scope.maximumDistanceSquared) return false;
            }
            return true;
        }

        public static Exception EnemyViewportFinalizer(Exception __exception, object __state)
        {
            enemyViewportScope = (EnemyViewportScope)__state;
            return __exception;
        }

        public static bool EnemyViewportQueryPrefix(Vector2 __0, ViewportType __1, ref Vector3 __result)
        {
            EnemyViewportScope scope = enemyViewportScope;
            if (scope == null || !scope.hasViewport || __1 != ViewportType.Gameplay) return true;
            __result = new Vector3(scope.bounds.xMin + __0.x * scope.bounds.width,
                scope.bounds.yMin + __0.y * scope.bounds.height, 0f);
            return false;
        }

        public static bool EnemyTeleportRoomPrefix(RoomHandler __instance, IntVector2? __0, CellTypes? __1,
            bool __2, ref CellValidator __3, ref IntVector2? __result)
        {
            EnemyViewportScope scope = enemyViewportScope;
            if (scope == null) return true;
            if (scope.teleportActor != null && scope.additionalTargets != null && !scope.redirecting)
            {
                CellValidator nativeValidator = __3;
                __3 = delegate(IntVector2 cell)
                {
                    return (nativeValidator == null || nativeValidator(cell))
                        && RemoteTeleportCellPasses(scope, cell);
                };
            }
            if (scope.destination == null || scope.destination == __instance) return true;
            scope.redirecting = true;
            try
            {
                __result = scope.destination.GetRandomAvailableCell(__0, __1, __2, __3);
            }
            finally { scope.redirecting = false; }
            return false;
        }

        public static bool RemoteTeleportReadyPrefix(TeleportBehavior __instance, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !GameManager.HasInstance || !plugin.LocalVitalsReady()
                || !__instance.OnlyTeleportIfPlayerUnreachable) return true;
            AIActor actor = (AIActor)NativeBehaviorActor.GetValue(__instance);
            if (actor == null || !plugin.IsRemoteTargetBody(actor.TargetRigidbody) || actor.Path == null
                || !actor.Path.WillReachFinalGoal || actor.GetAbsoluteParentRoom()
                    != GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                        actor.TargetRigidbody.UnitCenter.ToIntVector2(VectorConversions.Floor))) return true;
            __result = false;
            return false;
        }

        public static IEnumerable<CodeInstruction> EnemyTeleportBodyTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo getter = AccessTools.PropertyGetter(typeof(BraveBehaviour), "specRigidbody");
            MethodInfo substitute = typeof(EtgMultiplayerPlugin).GetMethod("EnemyTeleportPlayerBody");
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            int count = 0;
            foreach (CodeInstruction instruction in instructions)
                if (Equals(instruction.operand, getter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = substitute;
                    count++;
                }
            if (count < 2) throw new InvalidOperationException("Unexpected Shelleton player-bounds IL.");
            return instructions;
        }

        public static SpeculativeRigidbody EnemyTeleportPlayerBody(BraveBehaviour owner)
        {
            EnemyViewportScope scope = enemyViewportScope;
            return scope != null && scope.hasViewport && owner is PlayerController ? scope.target : owner.specRigidbody;
        }
    }
}
