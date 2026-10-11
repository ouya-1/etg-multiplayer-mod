using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool clientRoomMusicHooksReady;
        private RoomHandler clientMusicRoom;
        private bool clientMusicBattle;
        private bool clientMusicErrorLogged;

        private void InstallRoomMusicHooks(Harmony harmony)
        {
            clientRoomMusicHooksReady = false;
            try
            {
                Type hooks = typeof(EtgMultiplayerPlugin);
                foreach (string name in new string[] { "NotifyEnteredNewRoom", "NotifyRoomSuddenlyHasEnemies" })
                {
                    harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), name),
                        transpiler: new HarmonyMethod(hooks.GetMethod("RoomMusicEnemiesTranspiler")),
                        postfix: new HarmonyMethod(hooks.GetMethod("RoomMusicNotifiedPostfix")));
                }
                clientRoomMusicHooksReady = true;
                LogBoth("Client room music native notification hooks installed.");
            }
            catch (Exception error) { LogBoth("Client room music hooks unavailable: " + error.Message); }
        }

        // Replace only the music controller's query. Gameplay callers, native
        // event ordering, custom music priorities and music timers stay native.
        public static IEnumerable<CodeInstruction> RoomMusicEnemiesTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo native = AccessTools.Method(typeof(RoomHandler), "HasActiveEnemies",
                new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("RoomMusicHasEnemies");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int count = 0;
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                    && native != null && Equals(instruction.operand, native))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                    count++;
                }
                body.Add(instruction);
            }
            if (count != 1 || replacement == null)
                throw new InvalidOperationException("Room music patch: expected exactly one native enemy query");
            return body;
        }

        private bool TryGetClientMusicState(RoomHandler room, out NetworkRoom state)
        {
            state = null;
            if (!clientRoomMusicHooksReady || !IsClient || !sessionStarted || room == null
                || !CanCreateEnemyDummies()) return false;
            GameManager gm = GameManager.Instance;
            if (gm.PrimaryPlayer.CurrentRoom != room || room.area == null) return false;
            return networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state);
        }

        public static bool RoomMusicHasEnemies(RoomHandler room, RoomHandler.ActiveEnemyType type)
        {
            // Preserve native enemies, including any non-mirror local actors.
            if (room.HasActiveEnemies(type)) return true;
            EtgMultiplayerPlugin plugin = Instance;
            NetworkRoom state;
            return type == RoomHandler.ActiveEnemyType.RoomClear && plugin != null
                && plugin.TryGetClientMusicState(room, out state) && state.enemies > 0;
        }

        public static void RoomMusicNotifiedPostfix(RoomHandler __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NetworkRoom state;
            if (plugin == null || !plugin.TryGetClientMusicState(__0, out state)) return;
            // An empty native notification does not deliver the clear event.
            // Keep that edge pending until TickClientRoomMusic delivers it.
            plugin.clientMusicBattle = state.enemies > 0
                || (plugin.clientMusicRoom == __0 && plugin.clientMusicBattle);
            plugin.clientMusicRoom = __0;
        }

        private void TickClientRoomMusic(RoomHandler room, NetworkRoom state)
        {
            NetworkRoom current;
            if (!TryGetClientMusicState(room, out current) || !ReferenceEquals(current, state)) return;
            DungeonFloorMusicController music = GameManager.Instance.DungeonMusicController;
            if (music == null) return;
            bool battle = state.enemies > 0;
            try
            {
                if (clientMusicRoom != room || (!clientMusicBattle && battle))
                {
                    // Also handles a snapshot arriving after native PlayerEnter.
                    // Use the full entry notification so custom/shop/foyer priority
                    // is preserved even when enemies appear after entry.
                    music.NotifyEnteredNewRoom(room);
                    clientMusicRoom = room;
                    clientMusicBattle = battle;
                }
                else if (clientMusicBattle && !battle && (state.flags & 1) == 0)
                {
                    music.NotifyCurrentRoomEnemiesCleared();
                    clientMusicBattle = false;
                }
            }
            catch (Exception error)
            {
                // Audio failure must not interrupt door or room-clear gameplay.
                if (!clientMusicErrorLogged)
                {
                    clientMusicErrorLogged = true;
                    LogBoth("Client room music notification failed: " + error.Message);
                }
            }
        }

        private void ClearClientRoomMusic()
        {
            clientMusicRoom = null;
            clientMusicBattle = false;
            clientMusicErrorLogged = false;
        }
    }
}
