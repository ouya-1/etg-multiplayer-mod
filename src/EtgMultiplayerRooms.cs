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
        private const byte MsgRoomState = 0x74;
        private const int RoomRecordSize = 8;
        private static readonly MethodInfo NativeRoomEntered = AccessTools.Method(typeof(RoomHandler), "OnEntered");
        private static readonly MethodInfo NativeRoomExited = AccessTools.Method(typeof(RoomHandler), "OnExited");
        private static readonly FieldInfo NativeTimedWaves = AccessTools.Field(typeof(RoomHandler), "numberOfTimedWavesOnDeck");
        private static readonly FieldInfo NativeRoomTriggerAreas = AccessTools.Field(typeof(RoomHandler), "eventTriggerAreas");
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private readonly Dictionary<int, int> publishedRoomSignatures = new Dictionary<int, int>();
        private readonly Dictionary<int, RoomHandler> observedPlayerRooms = new Dictionary<int, RoomHandler>();
        private readonly Dictionary<int, RoomHandler> activatedPlayerRooms = new Dictionary<int, RoomHandler>();
        private readonly HashSet<RoomHandler> occupiedNetworkRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> awakeNetworkRooms = new HashSet<RoomHandler>();
        // Alive-set convergence (plan V-6 / user ruling #7): the snapshot trim may only
        // trust an empty roster once ObserveNetworkRooms has produced one.  Before the
        // first observation - or while that path is not running - the trim fails open.
        private bool enemyScopeRosterObserved;
        private readonly HashSet<RoomHandler> revealedMapRooms = new HashSet<RoomHandler>();
        // The occupant's own room-clear notification (see ApplyNetworkRooms): the authoritative enemy count
        // last seen for this process's own room, and the rooms whose clear has already been applied.  A room
        // with enemies again re-arms its entry, so a reset room notifies again exactly as the native chain
        // would.
        private readonly Dictionary<int, int> ownRoomClearArmed = new Dictionary<int, int>();
        private readonly HashSet<int> ownRoomClearsApplied = new HashSet<int>();
        // Reusable per-frame scratch (ObserveNetworkRooms runs every frame and
        // used to allocate four collections each time).
        private readonly Dictionary<int, RoomHandler> scratchCurrentRooms = new Dictionary<int, RoomHandler>();
        private readonly HashSet<RoomHandler> scratchEnteredRooms = new HashSet<RoomHandler>();
        private readonly List<RoomHandler> scratchRoomList = new List<RoomHandler>();
        private readonly List<int> scratchRoomSlots = new List<int>();
        private uint roomStateSequence;
        private float roomStateTimer;
        private float roomObservationTimer;
        private bool applyingNetworkRoom;
        private int remoteRoomEntryDepth;
        private long remoteRoomEntries;
        // Why a remote entry was not counted.  The exploration scenario waits on
        // remoteRoomEntries >= 2 and a silent zero is the difference between "the
        // peer never moved" and "we refused to believe it moved".
        private long roomProbeNoPosition;
        private long roomProbeFloorMismatch;
        private long roomProbeStale;
        private long roomProbeCellInvalid;
        private long roomEntryNotLiving;
        private long roomEntryLocalRoom;
        private float roomEntryDiagAt;
        private float clientSealDiagAt;

        private sealed class NetworkRoom
        {
            public IntVector2 origin;
            public byte flags;
            public int enemies;
            public uint sequence;
        }

        private void InstallNetworkRoomHooks(Harmony harmony)
        {
            InstallRoomLightingHooks(harmony);
            InstallRoomMusicHooks(harmony);
            InstallBossWallHooks(harmony);
            Type hooks = typeof(EtgMultiplayerPlugin);
            PatchRoomHook(harmony, "SetRoomActive", "KeepOccupiedRoomActive");
            PatchRoomHook(harmony, "SealRoom", "ClientRoomMutationGuard");
            PatchRoomHook(harmony, "UnsealRoom", "ClientRoomMutationGuard");
            PatchRoomHook(harmony, "OnBecameInvisible", "KeepOccupiedRoomVisible");
            PatchRoomHook(harmony, "PlayerExit", "KeepOccupiedRoomVisible");
            PatchRoomHook(harmony, "WillSealOnEntry", "ClientWillSealOnEntry");
            try
            {
                harmony.Patch(AccessTools.Method(typeof(ObjectVisibilityManager), "ToggleRenderers"),
                    prefix: new HarmonyMethod(hooks.GetMethod("NativeRoomVisibilityEngagementGuard")));
            }
            catch (Exception e) { LogBoth("Room visibility engagement hook failed: " + e.Message); }
            try
            {
                harmony.Patch(typeof(GameManager).GetMethod("IsAnyPlayerInRoom"),
                    postfix: new HarmonyMethod(hooks.GetMethod("RemoteRoomOccupancyPostfix")));
            }
            catch (Exception e) { LogBoth("IsAnyPlayerInRoom hook failed: " + e.Message); }
            try
            {
                harmony.Patch(AccessTools.Method(typeof(RoomHandler), "HandleRoomAction"),
                    prefix: new HarmonyMethod(hooks.GetMethod("RemoteEntrySealGuard")));
            }
            catch (Exception e) { LogBoth("HandleRoomAction hook failed: " + e.Message); }
            try
            {
                // OnEntered is protected: plain GetMethod only sees public
                // members and returns null here.
                MethodInfo entered = AccessTools.Method(typeof(RoomHandler), "OnEntered");
                remoteRoomEntryPhysicsReady = false;
                if (entered != null)
                {
                    HarmonyMethod prefix = new HarmonyMethod(hooks.GetMethod("RemoteRoomEnteredScopePrefix"));
                    prefix.priority = Priority.First;
                    harmony.Patch(entered, prefix: prefix,
                        postfix: new HarmonyMethod(hooks.GetMethod("ClientRoomEnteredPostfix")),
                        transpiler: new HarmonyMethod(hooks.GetMethod("RemoteRoomEnteredPhysicsTranspiler")),
                        finalizer: new HarmonyMethod(hooks.GetMethod("RemoteRoomEnteredScopeFinalizer")),
                        ilmanipulator: null);
                    remoteRoomEntryPhysicsReady = true;
                    LogBoth("Native remote room entry scope/physics isolation installed.");
                }
                else LogBoth("OnEntered hook target missing");
            }
            catch (Exception e) { LogBoth("OnEntered hook failed: " + e.Message); }
            foreach (Type type in new Type[] { typeof(GenericIntroDoer), typeof(GatlingGullIntroDoer) })
            {
                try
                {
                    harmony.Patch(AccessTools.Method(type, "HandlePlayerWalkIn"),
                        prefix: new HarmonyMethod(hooks.GetMethod("RemoteBossWalkInGuard")));
                }
                catch (Exception e) { LogBoth("Intro hook failed for " + type.Name + ": " + e.Message); }
            }
            LogBoth("Per-room authority and remote room activation hooks applied.");
        }

        // R6-P13b (plan 9.4 step 6) was designed to index interactable registrations by
        // patching RoomHandler.RegisterInteractable / DeregisterInteractable.  Measured on
        // this build, Harmony refuses BOTH entry points ("IL Compile Error"), logged as
        //   Interactable registration index patch failed: RegisterInteractable(IPlayerInteractable) -> IL Compile Error
        //   Interactable registration index patch failed: DeregisterInteractable(IPlayerInteractable) -> IL Compile Error
        // so no index can be maintained from them.  The patch attempt and the field counters
        // that measure the walk it was meant to replace are recorded in
        // build/next-round/r6-p13b-interactable-index-20260914/; the detach path therefore
        // keeps the walk and reports its real cost (rooms scanned / rooms avoided).

        private void PatchRoomHook(Harmony harmony, string targetName, string handlerName)
        {
            try
            {
                MethodInfo target = AccessTools.Method(typeof(RoomHandler), targetName);
                MethodInfo handler = typeof(EtgMultiplayerPlugin).GetMethod(handlerName);
                if (target == null || handler == null)
                {
                    LogBoth("Room hook " + targetName + " target missing");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(handler));
            }
            catch (Exception e) { LogBoth("Room hook " + targetName + " failed: " + e.Message); }
        }

        private static int NetworkRoomKey(IntVector2 origin)
        {
            return (origin.x << 16) | (origin.y & 65535);
        }

        // While the host forwards a REMOTE player's room entry (to spawn that
        // room's enemies/reinforcements), the native ON_ENTER_WITH_ENEMIES
        // chain would also seal the room - locking the host out of a room
        // they never entered.  Sealing must only happen for a player who is
        // actually inside; other entry events (waves, music, encounter
        // tracking) still run for the remote entry.
        public static bool RemoteEntrySealGuard(RoomHandler __instance,
            RoomEventTriggerAction action)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsSyntheticRemoteRoomEvent()) return true;
            if (action != RoomEventTriggerAction.SEAL_ROOM) return true;
            GameManager gm = GameManager.Instance;
            PlayerController local = gm == null ? null : gm.PrimaryPlayer;
            if (plugin.IsLivingLocalRoomOccupant(local) && local.CurrentRoom == __instance
                && plugin.ResolveFootprintRoom(SampleRoomFootprint(local), null) == __instance) return true;
            plugin.LogBoth("Remote entry did not seal " + __instance.GetRoomName()
                + " for the local player.");
            return false;  // suppress sealing only; keep the rest of the native event pass
        }

        public static bool ClientRoomMutationGuard()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.applyingNetworkRoom;
        }

        public static void KeepOccupiedRoomActive(RoomHandler __instance, ref bool active)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.awakeNetworkRooms.Contains(__instance))
                active = true;
        }

        public static bool KeepOccupiedRoomVisible(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return true;
            foreach (Peer peer in plugin.remotePlayers.Values)
                if (plugin.ResolveRemoteRoom(peer) == __instance) return false;
            return true;
        }

        public static void RemoteRoomOccupancyPostfix(RoomHandler room, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__result && plugin != null && plugin.sessionStarted && !plugin.IsClient)
                __result = plugin.occupiedNetworkRooms.Contains(room);
        }

        // Clients freeze native AI, so a room's local activeEnemies list is
        // empty even when the host's authoritative state says the room is
        // occupied.  Without this, a client's local player entering a combat
        // room takes the no-enemy path: the room never seals for them even
        // though the host sealed it (the "only the host's entrance closes"
        // bug).  WillSealOnEntry drives both the seal-on-enter events and the
        // HandleRoomProcessing sealed-room branch.
        public static bool ClientWillSealOnEntry(RoomHandler __instance, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.applyingNetworkRoom) return true;
            if (plugin.BossAssemblyHolding(__instance)) { __result = false; return false; }
            NetworkRoom state;
            if (!plugin.networkRooms.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out state))
                return true;  // no authoritative data yet: keep native behavior
            __result = state.enemies > 0;
            return false;
        }

        // OnEntered ran with an empty local activeEnemies list (frozen AI),
        // so native seal-on-entry events never fired for a client's own
        // entrance.  Re-apply the seal directly from the host's authoritative
        // enemy count once entry completes.
        public static void ClientRoomEnteredPostfix(RoomHandler __instance, PlayerController p)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.applyingNetworkRoom || p == null || gm == null || gm.PrimaryPlayer != p) return;
            NetworkRoom state;
            if (plugin.networkRooms.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out state))
                plugin.SealClientEnteredRoom(__instance, state);
        }

        public static bool RemoteBossWalkInGuard(Component __instance)
        {
            if (Instance == null || !Instance.sessionStarted) return true;
            // Boarding already assigned and acknowledged the native landing. Four
            // Pillars owns its intro at room level, not on any individual AIActor.
            return !Instance.IsSyntheticRemoteRoomEvent()
                && !Instance.BossAssemblyOwnsArrival(BossIntroRoom(__instance));
        }

        private RoomHandler ResolveRemoteRoom(Peer peer)
        {
            PlayerVitals vitals;
            if (!playerVitals.TryGetValue(peer.assignedSlot, out vitals) || (vitals.flags & 1) != 0
                || (vitals.health <= 0f && vitals.armor <= 0f))
            {
                peer.remoteOccupiedRoom = null;
                return null;
            }
            if (!peer.hasPos)
            {
                peer.remoteOccupiedRoom = null;
                roomProbeNoPosition++;
                return null;
            }
            // Same convention the combat and lifecycle paths use: the host tracks
            // the floor generation in hostFloorCounter, a client tracks its own in
            // myFloor (hostFloorCounter stays 0 there, so comparing against it
            // rejected every peer on a client).
            int expectedFloor = IsClient ? myFloor : hostFloorCounter;
            if (peer.floor != expectedFloor)
            {
                peer.remoteOccupiedRoom = null;
                roomProbeFloorMismatch++;
                return null;
            }
            if (Time.unscaledTime - peer.lastPacketTime > 1.5f)
            {
                peer.remoteOccupiedRoom = null;
                roomProbeStale++;
                return null;
            }
            if (peer.remoteOccupiedFloor != expectedFloor) peer.remoteOccupiedRoom = null;
            peer.remoteOccupiedFloor = expectedFloor;
            peer.remoteOccupiedRoom = ResolveFootprintRoom(peer.roomFootprint, peer.remoteOccupiedRoom);
            if (peer.remoteOccupiedRoom == null) roomProbeCellInvalid++;
            return peer.remoteOccupiedRoom;
        }

        private void ObserveNetworkRooms()
        {
            GameManager gm = GameManager.Instance;
            occupiedNetworkRooms.Clear();
            awakeNetworkRooms.Clear();
            RoomHandler visibleLocal = gm.PrimaryPlayer.CurrentRoom;
            RoomHandler local = IsLivingLocalRoomOccupant(gm.PrimaryPlayer) ? visibleLocal : null;
            if (local != null) occupiedNetworkRooms.Add(local);
            Dictionary<int, RoomHandler> current = scratchCurrentRooms;
            current.Clear();
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                RoomHandler room = ResolveRemoteRoom(pair.Value);
                if (room == null) continue;
                current[pair.Key] = room;
                occupiedNetworkRooms.Add(room);
            }
            foreach (RoomHandler room in occupiedNetworkRooms)
            {
                awakeNetworkRooms.Add(room);
                foreach (RoomHandler neighbor in room.connectedRooms) awakeNetworkRooms.Add(neighbor);
            }
            // A local corpse can still own the camera, but it is not a living
            // occupant and must not suppress the survivor's entry/exit events.
            if (visibleLocal != null)
            {
                awakeNetworkRooms.Add(visibleLocal);
                foreach (RoomHandler neighbor in visibleLocal.connectedRooms) awakeNetworkRooms.Add(neighbor);
            }
            foreach (RoomHandler room in awakeNetworkRooms) room.SetRoomActive(true);
            // Alive-set convergence: only now is the roster a real answer, so only now may
            // the snapshot trim act on an empty one (see ShouldSyncEnemy).
            enemyScopeRosterObserved = true;
            scratchRoomList.Clear();
            foreach (RoomHandler previous in observedPlayerRooms.Values)
                if (!occupiedNetworkRooms.Contains(previous) && !scratchRoomList.Contains(previous))
                    scratchRoomList.Add(previous);
            for (int i = 0; i < scratchRoomList.Count; i++)
                NativeRoomExited.Invoke(scratchRoomList[i], new object[] { gm.PrimaryPlayer });
            HashSet<RoomHandler> entered = scratchEnteredRooms;
            entered.Clear();
            foreach (KeyValuePair<int, RoomHandler> pair in current)
            {
                RoomHandler previous;
                bool changed = !activatedPlayerRooms.TryGetValue(pair.Key, out previous) || previous != pair.Value;
                PlayerVitals vitals;
                bool living = playerVitals.TryGetValue(pair.Key, out vitals) && (vitals.flags & 1) == 0;
                if (!living) roomEntryNotLiving++;
                else if (pair.Value == local) roomEntryLocalRoom++;
                if (changed && living && pair.Value != local && !BossAssemblyHolding(pair.Value) && entered.Add(pair.Value))
                {
                    // Forward native events, but never retarget local physics,
                    // player room/body/camera-cell, or position to a remote room.
                    InvokeRemoteRoomEntered(pair.Value, gm.PrimaryPlayer);
                    remoteRoomEntries++;
                    LogBoth("Remote slot " + pair.Key + " entered " + pair.Value.GetRoomName());
                }
                else if (remoteRoomEntries == 0 && Time.unscaledTime - roomEntryDiagAt > 2f)
                {
                    roomEntryDiagAt = Time.unscaledTime;
                    LogBoth("room entry diag: slot=" + pair.Key + " changed=" + changed + " living=" + living
                        + " local=" + (pair.Value == local) + " boss=" + BossAssemblyHolding(pair.Value)
                        + " seen=" + entered.Contains(pair.Value) + " tracked=" + activatedPlayerRooms.Count
                        + " probe[noPos=" + roomProbeNoPosition + " floor=" + roomProbeFloorMismatch
                        + " stale=" + roomProbeStale + " cell=" + roomProbeCellInvalid
                        + "] notLiving=" + roomEntryNotLiving + " localRoom=" + roomEntryLocalRoom
                        + " entries=" + remoteRoomEntries);
                }
                if (living && !BossAssemblyHolding(pair.Value))
                {
                    activatedPlayerRooms[pair.Key] = pair.Value;
                    TickRemoteRoomEvents(pair.Key, pair.Value);
                    ActivateRemoteBossZone(pair.Key, pair.Value);
                }
            }
            observedPlayerRooms.Clear();
            foreach (KeyValuePair<int, RoomHandler> pair in current) observedPlayerRooms[pair.Key] = pair.Value;
            scratchRoomSlots.Clear();
            foreach (int slot in activatedPlayerRooms.Keys) scratchRoomSlots.Add(slot);
            for (int i = 0; i < scratchRoomSlots.Count; i++)
                if (!current.ContainsKey(scratchRoomSlots[i])) activatedPlayerRooms.Remove(scratchRoomSlots[i]);
            ReplayDeferredRoomEngagement();
        }

        private void TickRemoteRoomEvents(int slot, RoomHandler room)
        {
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            if (room == local.CurrentRoom && IsLivingLocalRoomOccupant(local)) return;
            SpeculativeRigidbody body;
            List<RoomEventTriggerArea> areas = (List<RoomEventTriggerArea>)NativeRoomTriggerAreas.GetValue(room);
            if (remoteTargetBodies.TryGetValue(slot, out body) && body != null && areas != null)
            {
                IntVector2 cell = body.UnitCenter.ToIntVector2(VectorConversions.Floor);
                for (int i = 0; i < areas.Count; i++)
                    if (areas[i].triggerCells.Contains(cell)) areas[i].Trigger(i);
            }
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null)
                for (int i = enemies.Count - 1; i >= 0; i--)
                    if (enemies[i] == null) enemies.RemoveAt(i);
            if (room.IsSealed && !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                && (int)NativeTimedWaves.GetValue(room) <= 0
                && (room.area.IsProceduralRoom || room.area.runtimePrototypeData.DoesUnsealOnClear()))
            {
                // V-1 遗留③：清场打点。帧序列只有 ms、没有事件时间戳，"清场后是否回落"无法对齐；
                // 这一行让 `frame-events-*.csv` 里出现 `room-clear <房名>`，与帧序列同一时间轴。
                MarkFrameEvent("room-clear " + RoomName(room));
                room.UnsealRoom();
            }
        }

        private void ActivateRemoteBossZone(int slot, RoomHandler room)
        {
            if (room.bossTriggerZones == null || GameManager.Instance.PreventPausing || BossAssemblyHolding(room)) return;
            SpeculativeRigidbody target;
            if (!remoteTargetBodies.TryGetValue(slot, out target) || target == null) return;
            Vector2 position = target.UnitCenter;
            foreach (BossTriggerZone zone in room.bossTriggerZones)
            {
                if (zone == null || zone.HasTriggered || zone.specRigidbody == null) continue;
                Vector2 min = zone.specRigidbody.UnitBottomLeft, max = zone.specRigidbody.UnitTopRight;
                if (position.x < min.x || position.x > max.x || position.y < min.y || position.y > max.y) continue;
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (actor == null || actor.ParentRoom != room) continue;
                    GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                    if (intro == null || intro.triggerType != GenericIntroDoer.TriggerType.BossTriggerZone) continue;
                    ObjectVisibilityManager visibility = intro.GetComponent<ObjectVisibilityManager>();
                    if (visibility != null) visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT);
                    remoteRoomEntryDepth++;
                    try { intro.TriggerSequence(GameManager.Instance.PrimaryPlayer); zone.HasTriggered = true; }
                    finally { remoteRoomEntryDepth--; }
                    break;
                }
            }
        }

        private static int LiveRoomClearEnemies(RoomHandler room)
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            if (enemies == null) return 0;
            int live = 0;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor actor = enemies[i];
                if (actor == null || actor.IsGone || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                live++;
            }
            return live;
        }

        private byte[] BuildRoomStatePacket(List<RoomHandler> rooms, int start, int count, uint sequence)
        {
            byte[] packet = new byte[12 + count * RoomRecordSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgRoomState;
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            for (int i = 0; i < count; i++)
            {
                RoomHandler room = rooms[start + i];
                int offset = 12 + i * RoomRecordSize;
                Array.Copy(BitConverter.GetBytes((short)room.area.basePosition.x), 0, packet, offset, 2);
                Array.Copy(BitConverter.GetBytes((short)room.area.basePosition.y), 0, packet, offset + 2, 2);
                packet[offset + 4] = (byte)((room.IsSealed ? 1 : 0)
                    | (room.visibility != RoomHandler.VisibilityStatus.OBSCURED ? 2 : 0)
                    | (room.HasActiveEnemies(RoomHandler.ActiveEnemyType.All) ? 4 : 0)
                    | BossWallRoomFlag(room));
                // Publish live enemies, not the raw list length: a room unseals
                // natively while its dead-but-not-yet-deregistered actors are still
                // listed, and a client gates its own doors on this number.  With the
                // raw count the occupant of a cleared room could never reopen it.
                int enemies = Math.Min(65535, room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear));
                if (enemies > 0) enemies = Math.Min(65535, LiveRoomClearEnemies(room));
                Array.Copy(BitConverter.GetBytes((ushort)enemies), 0, packet, offset + 6, 2);
            }
            return packet;
        }

        private void PublishNetworkRoom(RoomHandler room)
        {
            if (IsClient || !hosting || !sessionStarted || room == null || !CanCreateEnemyDummies()) return;
            byte[] packet = BuildRoomStatePacket(new List<RoomHandler> { room }, 0, 1, roomStateSequence + 1);
            int key = NetworkRoomKey(room.area.basePosition);
            int signature = packet[16] | (BitConverter.ToUInt16(packet, 18) << 8);
            int previous;
            // Only hook publications are deduped; periodic floor snapshots still repair loss.
            if (publishedRoomSignatures.TryGetValue(key, out previous) && previous == signature) return;
            publishedRoomSignatures[key] = signature;
            roomStateSequence++;
            BroadcastWorldPacket(packet);
        }

        private void HandleRoomState(byte[] packet)
        {
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (sequence == 0) return;
            Dictionary<int, NetworkRoom> incoming = new Dictionary<int, NetworkRoom>();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = 12 + i * RoomRecordSize;
                NetworkRoom room = new NetworkRoom();
                room.origin = new IntVector2(BitConverter.ToInt16(packet, offset), BitConverter.ToInt16(packet, offset + 2));
                room.flags = packet[offset + 4];
                room.enemies = BitConverter.ToUInt16(packet, offset + 6);
                room.sequence = sequence;
                int key = NetworkRoomKey(room.origin);
                if (room.origin.x < 0 || room.origin.y < 0 || (room.flags & ~15) != 0 || incoming.ContainsKey(key)) return;
                incoming[key] = room;
            }
            foreach (KeyValuePair<int, NetworkRoom> pair in incoming)
            {
                NetworkRoom previous;
                if (!networkRooms.TryGetValue(pair.Key, out previous)
                    || unchecked((int)(sequence - previous.sequence)) > 0)
                    networkRooms[pair.Key] = pair.Value;
            }
        }

        // Clients receive the same per-player positions the host does, so they can
        // observe — but must never apply — a teammate entering a room.  Without
        // this the entry counter is host-only, and a client asked to prove it was
        // not locked out by a remote entry has no way to say the entry happened.
        private void ObserveRemoteRoomEntriesOnClient()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return;
            Dictionary<int, RoomHandler> current = scratchCurrentRooms;
            current.Clear();
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                RoomHandler room = ResolveRemoteRoom(pair.Value);
                if (room == null) continue;
                current[pair.Key] = room;
            }
            RoomHandler local = gm.PrimaryPlayer.CurrentRoom;
            foreach (KeyValuePair<int, RoomHandler> pair in current)
            {
                RoomHandler previous;
                bool changed = !activatedPlayerRooms.TryGetValue(pair.Key, out previous) || previous != pair.Value;
                if (!changed) continue;
                PlayerVitals vitals;
                bool living = playerVitals.TryGetValue(pair.Key, out vitals) && (vitals.flags & 1) == 0;
                if (!living || BossAssemblyHolding(pair.Value)) continue;
                activatedPlayerRooms[pair.Key] = pair.Value;
                if (pair.Value == local) continue;
                remoteRoomEntries++;
                LogBoth("Remote slot " + pair.Key + " entered " + pair.Value.GetRoomName()
                    + " (client observation)");
            }
            if (remoteRoomEntries == 0 && Time.unscaledTime - roomEntryDiagAt > 2f)
            {
                roomEntryDiagAt = Time.unscaledTime;
                LogBoth("client room entry diag: tracked=" + activatedPlayerRooms.Count
                    + " remotes=" + remotePlayers.Count
                    + " probe[noPos=" + roomProbeNoPosition + " floor=" + roomProbeFloorMismatch
                    + " stale=" + roomProbeStale + " cell=" + roomProbeCellInvalid
                    + "] notLiving=" + roomEntryNotLiving + " localRoom=" + roomEntryLocalRoom
                    + " entries=" + remoteRoomEntries);
            }
            scratchRoomSlots.Clear();
            foreach (int slot in activatedPlayerRooms.Keys) scratchRoomSlots.Add(slot);
            for (int i = 0; i < scratchRoomSlots.Count; i++)
                if (!current.ContainsKey(scratchRoomSlots[i])) activatedPlayerRooms.Remove(scratchRoomSlots[i]);
        }

        private void TickNetworkRooms(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies()) return;
            if (!IsClient)
            {
                roomObservationTimer -= dt;
                if (roomObservationTimer <= 0f)
                {
                    roomObservationTimer = 0.1f;
                    ObserveNetworkRooms();
                }
                roomStateTimer -= dt;
                if (roomStateTimer <= 0f)
                {
                    roomStateTimer = 0.35f;
                    List<RoomHandler> rooms = GameManager.Instance.Dungeon.data.rooms;
                    uint sequence = ++roomStateSequence;
                    for (int i = 0; i < rooms.Count; i += 128)
                        BroadcastWorldPacket(BuildRoomStatePacket(rooms, i, Math.Min(128, rooms.Count - i), sequence));
                }
                return;
            }
            GameManager gm = GameManager.Instance;
            roomObservationTimer -= dt;
            if (roomObservationTimer <= 0f)
            {
                roomObservationTimer = 0.1f;
                ObserveRemoteRoomEntriesOnClient();
            }
            awakeNetworkRooms.Clear();
            if (gm.PrimaryPlayer.CurrentRoom != null)
            {
                awakeNetworkRooms.Add(gm.PrimaryPlayer.CurrentRoom);
                foreach (RoomHandler neighbor in gm.PrimaryPlayer.CurrentRoom.connectedRooms) awakeNetworkRooms.Add(neighbor);
            }
            applyingNetworkRoom = true;
            try
            {
                foreach (RoomHandler room in gm.Dungeon.data.rooms)
                {
                    NetworkRoom state;
                    if (!networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state)) continue;
                    // Room sealing is a local-player interaction.  The host's
                    // sealed bit is useful as a remote combat summary, but it
                    // must never lock this process's player out of the room.
                    // Only an actually entered local room can be sealed below;
                    // the host's sealed bit alone must never lock us outside.
                    // Keep remote sealed rooms awake for enemy/state work.
                    if ((state.flags & 1) != 0) awakeNetworkRooms.Add(room);
                    // A room any party member has entered is visible on the
                    // host: share the minimap reveal so a teammate's progress
                    // lights up our map too (#5/#6).
                    if ((state.flags & 2) != 0 && !revealedMapRooms.Contains(room))
                    {
                        revealedMapRooms.Add(room);
                        try { Minimap.Instance.RevealMinimapRoom(room, true, true, false); }
                        catch (Exception e) { LogBoth("Remote minimap reveal failed: " + e.Message); }
                    }
                    if (room == gm.PrimaryPlayer.CurrentRoom)
                    {
                        // State can arrive after OnEntered (unknown or zero at
                        // entry). Reconcile the same guarded, idempotent seal.
                        SealClientEnteredRoom(room, state);
                        TickClientRoomMusic(room, state);
                        ReconcileClearedRoomDarkness(room, state.flags, state.enemies);
                        // The client's own seal (from ClientRoomEnteredPostfix)
                        // has no native clear path: frozen dummies never fire
                        // DeregisterEnemy's room-clear chain.  When the host's
                        // authoritative state says the room is unsealed and
                        // empty, release our doors the same way.
                        if (room.IsSealed && (state.flags & 1) == 0 && state.enemies == 0)
                        {
                            room.UnsealRoom();
                            LogBoth("Client unsealed own room " + room.GetRoomName()
                                + " after authoritative clear.");
                        }
                        // The occupant's own room-clear notification, which the same missing chain owes:
                        // natively the room's clear runs `NotifyPlayerRoomCleared` -> this player's
                        // `OnRoomCleared`, which advances every active item's own room cooldown
                        // (`PlayerItem.ClearedRoom`), the run's room counter and every
                        // `OnRoomClearEvent` subscriber.  It is applied once per authoritative clear, and
                        // re-armed when the authoritative state says the room has enemies again (a reset
                        // room), so a client's item cannot be left on a room cooldown the game would have
                        // advanced - the state the fixture measures as
                        // "the client's own item really advanced its room cooldown".
                        int ownRoomKey = NetworkRoomKey(room.area.basePosition);
                        if (state.enemies > 0)
                        {
                            ownRoomClearArmed[ownRoomKey] = state.enemies;
                            ownRoomClearsApplied.Remove(ownRoomKey);
                        }
                        else if ((state.flags & 1) == 0 && state.enemies == 0)
                        {
                            int seen;
                            if (!ownRoomClearArmed.TryGetValue(ownRoomKey, out seen)) seen = 0;
                            if (seen > 0 && ownRoomClearsApplied.Add(ownRoomKey))
                            {
                                try
                                {
                                    gm.PrimaryPlayer.OnRoomCleared();
                                    LogBoth("Client applied the authoritative room clear of "
                                        + room.GetRoomName() + " (native chain owed by the frozen dummies).");
                                }
                                catch (Exception error)
                                {
                                    LogBoth("Client room-clear notification failed: " + error.Message);
                                }
                            }
                        }
                        else if (room.IsSealed && Time.unscaledTime - clientSealDiagAt > 2f)
                        {
                            // The occupant's own doors are released by the host's
                            // authoritative "unsealed and empty" state.  When that
                            // never arrives the room stays locked for the player
                            // standing in it, so say which half disagreed.
                            clientSealDiagAt = Time.unscaledTime;
                            LogBoth("client own-room seal: room=" + room.GetRoomName()
                                + " netSealed=" + ((state.flags & 1) != 0)
                                + " netEnemies=" + state.enemies
                                + " localEnemies=" + room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear)
                                + " localAll=" + room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All));
                        }
                        currentRoomSealed = room.IsSealed;
                        continue;
                    }
                }
                currentRoomSealed = gm.PrimaryPlayer.CurrentRoom != null && gm.PrimaryPlayer.CurrentRoom.IsSealed;
                foreach (RoomHandler room in awakeNetworkRooms) room.SetRoomActive(true);
            }
            finally { applyingNetworkRoom = false; }
            TickBossWalls();
        }

        private void ClearNetworkRooms()
        {
            ClearRoomLightingObservation();
            ClearBossWalls();
            ClearClientRoomMusic();
            networkRooms.Clear();
            publishedRoomSignatures.Clear();
            observedPlayerRooms.Clear();
            activatedPlayerRooms.Clear();
            occupiedNetworkRooms.Clear();
            awakeNetworkRooms.Clear();
            revealedMapRooms.Clear();
            admittedCombatRooms.Clear();
            deferredRoomEngagement.Clear();
            finishedRoomEngagement.Clear();
            foreach (Peer peer in remotePlayers.Values) ResetRemotePoseSpatialState(peer);
            ownRoomClearArmed.Clear();
            ownRoomClearsApplied.Clear();
            roomStateSequence = 0;
            roomStateTimer = roomObservationTimer = 0f;
        }
    }
}
