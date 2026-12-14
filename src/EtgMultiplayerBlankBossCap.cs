using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private BlankBossEncounterState blankBossCap;
        private RoomHandler blankBossRoom;
        private string blankBossGroup;
        private bool blankBossPhasePending;
        private bool blankBossPresent;
        private AIActor blankBossActor;
        private byte blankBossCapOpcode;

        // The high-world router owns opcode allocation. No BBC1 data is ever sent
        // as a naked world message (its first eight bytes are NOT the ETGM header).
        private void ConfigureBlankBossCapRoute(byte opcode)
        {
            blankBossCapOpcode = opcode;
        }

        private void ResetBlankBossCapForNewRun()
        {
            blankBossCap = null;
            blankBossRoom = null;
            blankBossGroup = null;
            blankBossActor = null;
            blankBossPresent = blankBossPhasePending = false;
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

        private static bool IsLiveBlankBoss(AIActor actor, RoomHandler room, int tileset)
        {
            if (actor == null || actor.ParentRoom != room || actor.gameObject == null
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
            blankBossGroup = null;
            blankBossActor = null;
            blankBossRoom = null;
            blankBossPhasePending = blankBossPresent = false;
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

            blankBossPresent = boss != null;
            if (boss == null)
            {
                // Between Rat/Lich rooms there can be no actors and no sealed
                // room at all. Keep the ledger, not the input restriction.
                if (!blankBossPhasePending && (blankBossRoom == null || !blankBossRoom.IsSealed))
                    EndHostBlankBossEncounter();
                return;
            }

            RoomHandler room = boss.ParentRoom;
            string guid = boss.EnemyGuid;
            if (boss == blankBossActor && room == blankBossRoom && guid != "465da2bb086a4a88a803f79fe3a27677") return;
            string group = BlankBossCapPolicy.ResolveEncounterGroupKey(guid, IsDifficultyKillPillar(boss),
                hostFloorCounter, NetworkRoomKey(room.area.basePosition));
            if (group != blankBossGroup) EndHostBlankBossEncounter();
            bool starting = blankBossCap.ActiveEncounterId == 0;
            blankBossCap.BeginOrContinueEncounter(group, cap);
            blankBossActor = boss;
            blankBossRoom = room;
            blankBossGroup = group;
            blankBossPresent = true;
            blankBossPhasePending = guid == "6868795625bd46f3ae3e4377adce288b" // Rat -> mech
                || guid == "cd88c3ce60c442e9aa5b3904d31652bc" // Lich -> Megalich
                || guid == "68a238ed6a82467ea85474c595c49c6e"; // Megalich -> Infinilich
            if (guid == "465da2bb086a4a88a803f79fe3a27677")
            {
                DraGunController dragun = boss.GetComponent<DraGunController>();
                blankBossPhasePending = dragun != null && dragun.HasConvertedBaby;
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
            data[4] = blankBossCapOpcode;
            data[7] = ProtocolRevision;
            BlankBossCapWire.Encode(blankBossCap.CreatePacket(playerId)).CopyTo(data, 8);
            return data;
        }

        private void BroadcastBlankBossCap()
        {
            if (blankBossCapOpcode != 0)
                BroadcastWorldPacket(BuildBlankBossCapPacket(Guid.Empty));
        }

        private void SendBlankBossCapSnapshotToPeer(PeerHandle target)
        {
            Peer peer;
            if (IsClient || !hosting || !sessionStarted || blankBossCapOpcode == 0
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
            return blankBossCap.ApplyHostSnapshot(packet, participantId);
        }

        private bool LocalBlankBossCapActive(PlayerController player)
        {
            if (!sessionStarted || replayingBlank || participantId == Guid.Empty || !GameManager.HasInstance
                || !IsLivingLocalRoomOccupant(player) || IsShadowPlayer(player)) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || player != gm.PrimaryPlayer) return false;
            RoomHandler room = player.CurrentRoom;
            if (room == null || room.area == null || IsBlankBossMinibossRoom(room)
                || blankBossCap == null || blankBossCap.RunId != runId
                || blankBossCap.ActiveEncounterId == 0 || blankBossCap.FloorGeneration != (IsClient ? myFloor : hostFloorCounter)
                || !BlankBossContextAllowed(gm, IsNetworkRoomAuthoritativelyCleared(room))) return false;
            if (!IsClient) return hosting && blankBossPresent && room == blankBossRoom;
            // An encounter broadcast does not put a teammate in a different room
            // into combat. Frozen replicas use the host's room and boss channels.
            return HasActiveBossFrameInRoom(room)
                || (room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS
                    && (room.IsSealed || IsNetworkRoomSealedOrOccupied(room)));
        }

        private string GetBlankBossCapHudText()
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (!LocalBlankBossCapActive(player)) return string.Empty;
            return BlankBossEncounterState.FormatHudCapLabel(blankBossCap.GetRemainingForPlayer(participantId),
                blankBossCap.PerPlayerCap, UiLanguageIsChinese());
        }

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
                prefix: new HarmonyMethod(hooks, "BlankBossElderEffectPrefix"));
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

        private bool TryBeginBlankBossUse(PlayerController player, ReusableBlankitem item)
        {
            if (!sessionStarted || replayingBlank || participantId == Guid.Empty) return true;
            if (!IsClient) UpdateHostBlankBossCapEncounter();
            if (!LocalBlankBossCapActive(player)) return true;
            int remaining;
            if (!blankBossCap.CanLocalPlayerUseManualBlank(participantId, false, out remaining))
            {
                ShowLayoutNotice(MenuText("No Boss Blanks left", "本场 Boss 空响次数已用完"), 1.15f);
                return false;
            }
            blankBossUse = new BlankBossUse { State = blankBossCap, Encounter = blankBossCap.ActiveEncounterId,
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
            return item == null || plugin == null || plugin.TryBeginBlankBossUse(__instance, item);
        }

        private static void BlankBossUseItemFinalizer(object __state)
        {
            blankBossUse = __state as BlankBossUse;
        }

        private static void BlankBossElderEffectPrefix(ReusableBlankitem __instance, PlayerController user)
        {
            BlankBossUse use = blankBossUse;
            if (use != null && use.Player == user && use.Item == __instance) use.Armed = true;
        }

        // Called by the existing success observer, not by the input check. No
        // native blank means no spend (e.g. cooldown, unavailable item, zero stock).
        partial void ConsumeBlankBossCapOnSuccess(PlayerController player, ref int encounterId)
        {
            BlankBossUse use = blankBossUse;
            if (use == null || !use.Armed || use.Player != player || use.State != blankBossCap
                || use.Encounter != blankBossCap.ActiveEncounterId) return;
            blankBossUse = null;
            if (blankBossCap.ConsumeLocalManualBlank(participantId)) encounterId = use.Encounter;
        }

        // Only the committed, owner-checked head of the reliable transaction stream
        // reaches this callback. Never trust the slot or any client-supplied Guid.
        partial void ResolveBlankBossCapPlayer(PeerHandle source, int encounterId, ref Guid playerId)
        {
            Peer peer;
            if (IsClient || !hosting || !sessionStarted || blankBossCap == null
                || blankBossCap.RunId != runId || blankBossCap.FloorGeneration != hostFloorCounter
                || encounterId != blankBossCap.ActiveEncounterId || !peers.TryGetValue(source, out peer)) return;
            playerId = peer.participantId;
        }

        partial void RecordHostBlankBossCapUse(Guid playerId)
        {
            if (hosting && !IsClient && sessionStarted && blankBossCap != null && blankBossCap.RunId == runId
                && blankBossCap.FloorGeneration == hostFloorCounter)
                blankBossCap.RecordPlayerUse(playerId, blankBossCap.ActiveEncounterId);
        }
    }
}
