using System;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
#endif

namespace EtgMultiplayer
{
    // Speculation must not advance the host snapshot's sequence or invent an
    // encounter id on the wire. A marked zero means "bind on the host".
    internal static class BlankBossManualPolicy
    {
        internal static BlankBossEncounterState Pending(ref BlankBossEncounterState pending,
            BlankBossEncounterState floor, string group, int cap)
        {
            if (cap <= 0 || string.IsNullOrEmpty(group) || floor.ActiveEncounterId != 0) return null;
            if (pending == null || pending.RunId != floor.RunId || pending.FloorGeneration != floor.FloorGeneration)
                pending = new BlankBossEncounterState(floor.RunId, floor.FloorGeneration);
            pending.BeginOrContinueEncounter(group, cap);
            return pending;
        }

        internal static bool Apply(BlankBossEncounterState floor, ref BlankBossEncounterState pending,
            BlankBossCapPacket packet, Guid playerId)
        {
            int previousId = pending != null && !packet.Active ? floor.CreatePacket(Guid.Empty).EncounterId : 0;
            if (!floor.ApplyHostSnapshot(packet, playerId)) return false;
            if (pending == null) return true;
            // An old inactive baseline can cross the first local input. A new
            // authoritative end retires its uses even if we missed the begin.
            if (!packet.Active && packet.EncounterId == previousId) return true;
            if (packet.Active && pending.RunId == floor.RunId && pending.FloorGeneration == floor.FloorGeneration)
                floor.RecordPlayerUse(playerId, packet.EncounterId, pending.GetPlayerUsedCount(playerId));
            pending = null;
            return true;
        }

        internal static bool CanReplay(BlankBossEncounterState state, bool present, int requested, Guid playerId)
        {
            return present && state != null && state.ActiveEncounterId > 0 && playerId != Guid.Empty
                && (requested == 0 || requested == state.ActiveEncounterId)
                && state.GetRemainingForPlayer(playerId) > 0;
        }

        internal static int? Consume(BlankBossEncounterState state, Guid playerId, bool pending)
        {
            if (!state.ConsumeLocalManualBlank(playerId)) return null;
            return pending ? 0 : state.ActiveEncounterId;
        }

        internal static bool TakeManual(ref bool armed)
        {
            bool manual = armed;
            armed = false;
            return manual;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private BlankBossEncounterState blankBossCap;
        private BlankBossEncounterState pendingBlankBossCap;
#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private sealed class BlankBossCapTailState
        {
            internal RoomHandler blankBossRoom;
            internal string blankBossGroup;
            internal bool blankBossPhasePending;
            internal bool blankBossPresent;
            internal AIActor blankBossActor;
            internal byte blankBossCapOpcode;
        }

        private readonly BlankBossCapTailState blankBossCapTailState = new BlankBossCapTailState();

        // The high-world router owns opcode allocation. No BBC1 data is ever sent
        // as a naked world message (its first eight bytes are NOT the ETGM header).
        private void ConfigureBlankBossCapRoute(byte opcode)
        {
            blankBossCapTailState.blankBossCapOpcode = opcode;
        }

        private void ResetBlankBossCapForNewRun()
        {
            blankBossCap = pendingBlankBossCap = null;
            blankBossCapTailState.blankBossRoom = null;
            blankBossCapTailState.blankBossGroup = null;
            blankBossCapTailState.blankBossActor = null;
            blankBossCapTailState.blankBossPresent = blankBossCapTailState.blankBossPhasePending = false;
        }

        private void ResetBlankBossCapForNewFloor(int floorGen)
        {
            // Rebinding a client to the same run/floor must not restore spent uses.
            if (blankBossCap != null && blankBossCap.RunId == runId
                && blankBossCap.FloorGeneration == floorGen) return;
            ResetBlankBossCapForNewRun();
            if (runId != Guid.Empty && floorGen >= 0)
                blankBossCap = new BlankBossEncounterState(runId, floorGen);
        }

        private int BlankBossFloorCap()
        {
            return BlankBossCapPolicy.GetPerPlayerBossBlankCap(
                GetActiveFloorDifficultyRules(), GetActiveFloorPlayerCount());
        }

        private bool BlankBossContextAllowed(GameManager gm, bool roomCleared = false)
        {
            if (gm == null || gm.IsFoyer || gm.Dungeon == null || gm.Dungeon.tileIndices == null) return false;
            Dungeon dungeon = gm.Dungeon;
            int floor = (int)dungeon.tileIndices.tilesetId;
            int level = (int)gm.CurrentLevelOverrideState;
            bool pastOrDuel = GameManager.IsGunslingerPast || GameManager.IsCoopPast
                || CoopPastDuelActive() || dungeon.IsEndTimes;
            bool punchout = PunchoutController.IsActive || IsParallelPunchoutActive()
                || (minigameAuthority.IsActive && minigameAuthority.Kind == MinigameKind.Punchout);
            return !dungeon.IsGlitchDungeon && (level == 0 || (level == 3 && floor == 32768))
                && !BlankBossCapPolicy.IsExemptContext(floor, IsBossRushGameMode(), pastOrDuel,
                    gm.InTutorial || dungeon.SetTutorialFlag, punchout, roomCleared);
        }

        private static bool IsLiveBlankBoss(AIActor actor, RoomHandler room, int tileset, bool verifiedFrame = false)
        {
            if (actor == null || (actor.ParentRoom != room && !(verifiedFrame && actor.ParentRoom == null))
                || actor.gameObject == null
                || !actor.gameObject.activeInHierarchy || actor.IsHarmlessEnemy || (actor.IsGone && !room.IsSealed)
                || actor.healthHaver == null || actor.healthHaver.IsDead || actor.healthHaver.IsSubboss)
                return false;
            bool pillars = IsDifficultyKillPillar(actor);
            if (!actor.healthHaver.IsBoss && !pillars) return false;
            BossEnhancementEntry entry;
            return DifficultyBossRegistry.TryGetEntryForEncounter(actor.EnemyGuid, tileset,
                room.area.PrototypeRoomName, pillars, out entry);
        }

        private static bool IsBlankBossMinibossRoom(RoomHandler room)
        {
            return room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                && room.area.PrototypeRoomBossSubcategory == PrototypeDungeonRoom.RoomBossSubCategory.MINI_BOSS;
        }

        private AIActor FindBlankBossInRoom(RoomHandler room, int tileset)
        {
            if (room == null || room.area == null || IsBlankBossMinibossRoom(room)
                || IsNetworkRoomAuthoritativelyCleared(room)) return null;
            // ActiveEnemies.All returns the room's existing list. It also covers
            // child statues whose shared boss bar isn't on an individual actor.
            List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (actors != null)
                for (int i = 0; i < actors.Count; i++)
                    if (IsLiveBlankBoss(actors[i], room, tileset)) return actors[i];
            // Frozen client replicas may be absent from the room list, or have
            // no ParentRoom. Only a fresh frame with a live, registered boss counts.
            if (IsClient)
            {
                if (Time.unscaledTime - bossReceivedAt <= 3f)
                    foreach (BossFrame frame in bossFrames.Values)
                    {
                        EnemyState state;
                        if (frame.room == room.area.basePosition && frame.health > 0f
                            && !IsEnemyTombstoned(frame.id) && !bossChildrenRetirements.ContainsKey(frame.id)
                            && enemyStates.TryGetValue(frame.id, out state) && state != null && state.floor == myFloor
                            && !state.clientTerminal && !state.deathObserved
                            && IsLiveBlankBoss(state.actor, room, tileset, true)) return state.actor;
                    }
                return null;
            }
            // Some formal bosses temporarily leave the room-clear list during attacks.
            if (room.IsSealed)
                foreach (EnemyState state in hostBossCandidates.Values)
                    if (state != null && IsLiveBlankBoss(state.actor, room, tileset)) return state.actor;
            return null;
        }

        private void EndHostBlankBossEncounter()
        {
            if (blankBossCap == null || blankBossCap.ActiveEncounterId == 0) return;
            blankBossCap.EndEncounter();
            blankBossCapTailState.blankBossGroup = null;
            blankBossCapTailState.blankBossActor = null;
            blankBossCapTailState.blankBossRoom = null;
            blankBossCapTailState.blankBossPhasePending = blankBossCapTailState.blankBossPresent = false;
            BroadcastBlankBossCap();
        }

        private void UpdateHostBlankBossCapEncounter()
        {
            if (IsClient || !hosting || !sessionStarted || runId == Guid.Empty || hostFloorCounter <= 0) return;
            ResetBlankBossCapForNewFloor(hostFloorCounter);
            int cap = BlankBossFloorCap();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (cap == 0 || !BlankBossContextAllowed(gm))
            {
                EndHostBlankBossEncounter();
                return;
            }

            int tileset = (int)gm.Dungeon.tileIndices.tilesetId;
            PlayerController local = gm.PrimaryPlayer;
            AIActor boss = FindBlankBossInRoom(local != null ? local.CurrentRoom : null, tileset);
            // A survivor may be playing the fight while the host is a ghost elsewhere.
            if (boss == null)
                foreach (Peer remote in remotePlayers.Values)
                {
                    if (remote == null || remote.floor != hostFloorCounter || !remote.hasPos
                        || Time.unscaledTime - remote.lastPacketTime > 1.5f || IsCoopDown(remote.assignedSlot)) continue;
                    boss = FindBlankBossInRoom(remote.remoteOccupiedRoom ?? remote.netPos.GetAbsoluteRoom(), tileset);
                    if (boss != null) break;
                }

            blankBossCapTailState.blankBossPresent = boss != null;
            if (boss == null)
            {
                // Between Rat/Lich rooms there can be no actors and no sealed
                // room at all. Keep the ledger, not the input restriction.
                if (!blankBossCapTailState.blankBossPhasePending && (blankBossCapTailState.blankBossRoom == null || !blankBossCapTailState.blankBossRoom.IsSealed))
                    EndHostBlankBossEncounter();
                return;
            }

            RoomHandler room = boss.ParentRoom;
            string guid = boss.EnemyGuid;
            if (boss == blankBossCapTailState.blankBossActor && room == blankBossCapTailState.blankBossRoom && guid != "465da2bb086a4a88a803f79fe3a27677") return;
            string group = BlankBossCapPolicy.ResolveEncounterGroupKey(guid, IsDifficultyKillPillar(boss),
                hostFloorCounter, NetworkRoomKey(room.area.basePosition));
            if (group != blankBossCapTailState.blankBossGroup) EndHostBlankBossEncounter();
            bool starting = blankBossCap.ActiveEncounterId == 0;
            blankBossCap.BeginOrContinueEncounter(group, cap);
            blankBossCapTailState.blankBossActor = boss;
            blankBossCapTailState.blankBossRoom = room;
            blankBossCapTailState.blankBossGroup = group;
            blankBossCapTailState.blankBossPresent = true;
            blankBossCapTailState.blankBossPhasePending = guid == "6868795625bd46f3ae3e4377adce288b" // Rat -> mech
                || guid == "cd88c3ce60c442e9aa5b3904d31652bc" // Lich -> Megalich
                || guid == "68a238ed6a82467ea85474c595c49c6e"; // Megalich -> Infinilich
            if (guid == "465da2bb086a4a88a803f79fe3a27677")
            {
                DraGunController dragun = boss.GetComponent<DraGunController>();
                blankBossCapTailState.blankBossPhasePending = dragun != null && dragun.HasConvertedBaby;
            }
            if (starting) BroadcastBlankBossCap();
        }

        private void UpdateBlankBossCapTick()
        {
            if (!IsClient) UpdateHostBlankBossCapEncounter();
        }

        private byte[] BuildBlankBossCapPacket(Guid playerId)
        {
            byte[] data = new byte[8 + BlankBossCapWire.WireByteLength];
            WriteBlankBits(data, 0, Magic);
            data[4] = blankBossCapTailState.blankBossCapOpcode;
            data[7] = ProtocolRevision;
            BlankBossCapWire.Encode(blankBossCap.CreatePacket(playerId)).CopyTo(data, 8);
            return data;
        }

        private void BroadcastBlankBossCap()
        {
            if (blankBossCapTailState.blankBossCapOpcode != 0)
                BroadcastWorldPacket(BuildBlankBossCapPacket(Guid.Empty));
        }

        private void SendBlankBossCapSnapshotToPeer(PeerHandle target)
        {
            Peer peer;
            if (IsClient || !hosting || !sessionStarted || blankBossCapTailState.blankBossCapOpcode == 0
                || !peers.TryGetValue(target, out peer) || peer == null || peer.assignedSlot <= 0
                || peer.participantId == Guid.Empty || runId == Guid.Empty || hostFloorCounter <= 0) return;
            UpdateHostBlankBossCapEncounter();
            SendWorldPacket(BuildBlankBossCapPacket(peer.participantId), target);
        }

        // The central router has authenticated the host and stripped the eight-byte
        // ETGM header. Accept exactly one bounded payload, including nonzero slices.
        private bool TryHandleBlankBossCapPacketFromHost(byte[] data, int offset, int length)
        {
            if (!IsClient || !sessionStarted || participantId == Guid.Empty || runId == Guid.Empty
                || myFloor <= 0 || data == null || length != BlankBossCapWire.WireByteLength
                || offset < 0 || offset > data.Length - length) return false;
            byte[] payload = new byte[length];
            Buffer.BlockCopy(data, offset, payload, 0, length);
            BlankBossCapPacket packet;
            if (!BlankBossCapWire.TryDecode(payload, out packet) || packet.RunId != runId
                || packet.FloorGeneration != myFloor || (packet.Active && packet.PerPlayerCap != BlankBossFloorCap()))
                return false;
            ResetBlankBossCapForNewFloor(myFloor);
            return BlankBossManualPolicy.Apply(blankBossCap, ref pendingBlankBossCap, packet, participantId);
        }

        private bool LocalBlankBossCapActive(PlayerController player, out BlankBossEncounterState state)
        {
            state = null;
            if (!sessionStarted || replayingBlank || participantId == Guid.Empty || runId == Guid.Empty
                || !GameManager.HasInstance
                || !IsLivingLocalRoomOccupant(player) || IsShadowPlayer(player)) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || player != gm.PrimaryPlayer) return false;
            RoomHandler room = player.CurrentRoom;
            if (room == null || room.area == null || IsBlankBossMinibossRoom(room)) return false;
            // Use the frozen floor count, not the number still connected.
            int floorCap = IsClient ? BlankBossFloorCap() : 0;
            if (IsClient)
            {
                if (myFloor <= 0 || floorCap == 0) return false;
                ResetBlankBossCapForNewFloor(myFloor);
            }
            state = blankBossCap;
            if (state == null || state.RunId != runId || state.FloorGeneration != (IsClient ? myFloor : hostFloorCounter)
                || !BlankBossContextAllowed(gm, IsNetworkRoomAuthoritativelyCleared(room))) return false;
            if (!IsClient) return hosting && state.ActiveEncounterId != 0 && blankBossCapTailState.blankBossPresent && room == blankBossCapTailState.blankBossRoom;
            if (state.ActiveEncounterId == 0)
            {
                AIActor boss = FindBlankBossInRoom(room, (int)gm.Dungeon.tileIndices.tilesetId);
                if (boss == null) return false;
                string group = BlankBossCapPolicy.ResolveEncounterGroupKey(boss.EnemyGuid, IsDifficultyKillPillar(boss),
                    myFloor, NetworkRoomKey(room.area.basePosition));
                state = BlankBossManualPolicy.Pending(ref pendingBlankBossCap, blankBossCap, group, floorCap);
                return state != null;
            }
            // An encounter broadcast does not put a teammate in a different room
            // into combat. Frozen replicas use the host's room and boss channels.
            return HasActiveBossFrameInRoom(room)
                || (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                    && (room.IsSealed || IsNetworkRoomSealedOrOccupied(room)))
                || FindBlankBossInRoom(room, (int)gm.Dungeon.tileIndices.tilesetId) != null;
        }

        private string GetBlankBossCapHudText()
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            BlankBossEncounterState state;
            if (!LocalBlankBossCapActive(player, out state)) return string.Empty;
            return BlankBossEncounterState.FormatHudCapLabel(state.GetRemainingForPlayer(participantId),
                state.PerPlayerCap, UiLanguageIsChinese());
        }
#endif

        // Scope only the player-input call site, never ForceBlank itself. OnUsedPlayerItem
        // can fire unrelated effects BEFORE DoEffect; they don't inherit an armed token.
        private sealed class BlankBossUse
        {
            internal BlankBossEncounterState State;
            internal int Encounter;
            internal PlayerController Player;
            internal ReusableBlankitem Item;
            internal bool Armed;
        }

        [ThreadStatic] private static BlankBossUse blankBossUse;
        private static Action<PlayerController> nativeInputBlank;

#if !ETGM_DIFFICULTY_OFFLINE_TEST
        private void InstallBlankBossCapHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            MethodInfo consume = AccessTools.Method(typeof(PlayerController), "DoConsumableBlank", Type.EmptyTypes);
            nativeInputBlank = (Action<PlayerController>)Delegate.CreateDelegate(typeof(Action<PlayerController>), consume);
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "HandlePlayerInput", Type.EmptyTypes),
                transpiler: new HarmonyMethod(hooks, "BlankBossInputTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "UseItem", Type.EmptyTypes),
                prefix: new HarmonyMethod(hooks, "BlankBossUseItemPrefix"),
                finalizer: new HarmonyMethod(hooks, "BlankBossUseItemFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(ReusableBlankitem), "DoEffect", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "BlankBossItemEffectPrefix"));
        }

        private static IEnumerable<CodeInstruction> BlankBossInputTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo consume = AccessTools.Method(typeof(PlayerController), "DoConsumableBlank", Type.EmptyTypes);
            MethodInfo manual = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BlankBossManualInput");
            int calls = 0;
            foreach (CodeInstruction instruction in instructions)
            {
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                    && Equals(instruction.operand, consume))
                {
                    // Keep labels, exception blocks and the original receiver on the stack.
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = manual;
                    calls++;
                }
                yield return instruction;
            }
            if (calls != 1) throw new InvalidOperationException("Expected one manual DoConsumableBlank input site");
        }
#endif

        private bool TryBeginBlankBossUse(PlayerController player, ReusableBlankitem item)
        {
            if (!sessionStarted || replayingBlank || participantId == Guid.Empty) return true;
            if (!IsClient) UpdateHostBlankBossCapEncounter();
            BlankBossEncounterState state;
            if (!LocalBlankBossCapActive(player, out state)) return true;
            int remaining;
            if (!state.CanLocalPlayerUseManualBlank(participantId, false, out remaining))
            {
                ShowLayoutNotice(MenuText("Normal blank limit reached for this boss", "本场 Boss 普通空响次数已用完"), 1.15f);
                return false;
            }
            blankBossUse = new BlankBossUse { State = state, Encounter = state.ActiveEncounterId,
                Player = player, Item = item, Armed = item == null };
            return true;
        }

        private static void BlankBossManualInput(PlayerController player)
        {
            BlankBossUse previous = blankBossUse;
            blankBossUse = null;
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null && plugin.sessionStarted && player.Blanks > 0
                    && !plugin.TryBeginBlankBossUse(player, null)) return;
                // Retains the native resource check, vibration, cooldown, ghost patch
                // and events. AutoblankVestItem calls ForceConsumableBlank elsewhere.
                nativeInputBlank(player);
            }
            finally { blankBossUse = previous; }
        }

        // UseItem returns void; false from the prefix skips even OnUsedPlayerItem.
        private static bool BlankBossUseItemPrefix(PlayerController __instance, out object __state)
        {
            __state = blankBossUse;
            blankBossUse = null;
            EtgMultiplayerPlugin plugin = Instance;
            ReusableBlankitem item = __instance.CurrentItem as ReusableBlankitem;
            // Leave only Elder Blank's own UseItem -> ForceBlank unmarked.
            // Owning it never exempts the blank key or another item's use.
            const int elderBlankId = 499;
            return item == null || plugin == null || item.PickupObjectId == elderBlankId
                || plugin.TryBeginBlankBossUse(__instance, item);
        }

        private static void BlankBossUseItemFinalizer(object __state)
        {
            blankBossUse = __state as BlankBossUse;
        }

        private static void BlankBossItemEffectPrefix(ReusableBlankitem __instance, PlayerController user)
        {
            BlankBossUse use = blankBossUse;
            if (use != null && use.Player == user && use.Item == __instance) use.Armed = true;
        }

        // Take the one-shot token before MINOR_BLANKABLES can call ForceBlank
        // recursively. The input scope owns the ledger until its finally runs.
        partial void TakeBlankBossUse(PlayerController player, ref bool manual)
        {
            BlankBossUse use = blankBossUse;
            if (!replayingBlank && use != null && use.Player == player)
                manual = BlankBossManualPolicy.TakeManual(ref use.Armed);
        }

        partial void ConsumeBlankBossCapOnSuccess(PlayerController player, ref int? encounterId)
        {
            BlankBossUse use = blankBossUse;
            if (use == null || use.Player != player || use.Encounter != use.State.ActiveEncounterId
                || (use.State != blankBossCap && use.State != pendingBlankBossCap)) return;
            blankBossUse = null;
            encounterId = BlankBossManualPolicy.Consume(use.State, participantId, use.State == pendingBlankBossCap);
        }

#if !ETGM_DIFFICULTY_OFFLINE_TEST
        // Check only the causal head, immediately before replay. A marked zero
        // can bind only to this connection's currently occupied, live boss room.
        partial void ResolveBlankBossCapPlayer(PeerHandle source, int requested, ref Guid playerId, ref int encounterId)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            UpdateHostBlankBossCapEncounter();
            Peer peer;
            if (blankBossCap == null || blankBossCap.RunId != runId || blankBossCap.FloorGeneration != hostFloorCounter
                || !peers.TryGetValue(source, out peer) || peer == null || peer.assignedSlot <= 0
                || peer.floor != hostFloorCounter || IsCoopDown(peer.assignedSlot)
                || !BlankBossManualPolicy.CanReplay(blankBossCap, blankBossCapTailState.blankBossPresent, requested, peer.participantId)
                || (peer.remoteOccupiedRoom ?? (peer.hasPos ? peer.netPos.GetAbsoluteRoom() : null)) != blankBossCapTailState.blankBossRoom)
                return;
            playerId = peer.participantId;
            encounterId = blankBossCap.ActiveEncounterId;
        }

        partial void RecordHostBlankBossCapUse(PeerHandle source, Guid playerId, int encounterId, bool pending)
        {
            Peer peer;
            if (!hosting || IsClient || !sessionStarted || blankBossCap == null || blankBossCap.RunId != runId
                || blankBossCap.FloorGeneration != hostFloorCounter || !peers.TryGetValue(source, out peer)
                || peer == null || peer.participantId != playerId) return;
            // A client that missed the opening broadcast can now bind its
            // provisional count to the authoritative id and cumulative usage.
            if (blankBossCap.RecordPlayerUse(playerId, encounterId) && pending && blankBossCapTailState.blankBossCapOpcode != 0)
                SendWorldPacket(BuildBlankBossCapPacket(playerId), source);
        }
#endif
    }
}
