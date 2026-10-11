using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace Dungeonator
{
    public struct IntVector2 { public int x; }
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public RoomArea area = new RoomArea();
        public bool nativeEnemies;
        public bool HasActiveEnemies(ActiveEnemyType type) { return nativeEnemies; }
    }
}
public class PlayerController { public RoomHandler CurrentRoom; }
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
    public DungeonFloorMusicController DungeonMusicController = new DungeonFloorMusicController();
}
public class DungeonFloorMusicController
{
    public int entries, clears;
    public bool throwEntry, throwClear;
    public void NotifyEnteredNewRoom(RoomHandler room)
    {
        if (throwEntry) throw new InvalidOperationException("entry");
        entries++;
        EtgMultiplayer.EtgMultiplayerPlugin.RoomMusicNotifiedPostfix(room);
    }
    public void NotifyCurrentRoomEnemiesCleared()
    {
        if (throwClear) throw new InvalidOperationException("clear");
        clears++;
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true, ready = true;
        private sealed class NetworkRoom { public int enemies; public byte flags; }
        private Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private bool CanCreateEnemyDummies() { return ready; }
        private static int NetworkRoomKey(IntVector2 origin) { return origin.x; }
        private void LogBoth(string message) { }
        private static int checks, failures;
        private static void Check(bool value, string name)
        {
            checks++;
            if (!value) { failures++; Console.WriteLine("FAIL " + name); }
        }
        public static int Main()
        {
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            p.clientRoomMusicHooksReady = true;
            GameManager gm = GameManager.Instance = new GameManager();
            RoomHandler room = gm.PrimaryPlayer.CurrentRoom = new RoomHandler();
            NetworkRoom state = new NetworkRoom { enemies = 2, flags = 1 };
            p.networkRooms[0] = state;
            Check(RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.RoomClear), "authority augments music query");
            Check(!RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.All), "all-enemy query unchanged");
            Check(!room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear), "native gameplay list unchanged");
            p.IsClient = false;
            Check(!RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.RoomClear), "host unchanged");
            p.IsClient = true; p.ready = false;
            Check(!RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.RoomClear), "loading rejected");
            p.ready = true; p.sessionStarted = false;
            Check(!RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.RoomClear), "offline unchanged");
            p.sessionStarted = true; p.clientRoomMusicHooksReady = false;
            Check(!RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.RoomClear), "partial hooks inactive");
            p.clientRoomMusicHooksReady = true;
            RoomHandler other = new RoomHandler();
            Check(!RoomMusicHasEnemies(other, RoomHandler.ActiveEnemyType.RoomClear), "nonlocal room unchanged");
            room.nativeEnemies = true; p.ready = false;
            Check(RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.RoomClear), "native enemies preserved");
            room.nativeEnemies = false; p.ready = true;
            p.networkRooms.Clear();
            Check(!RoomMusicHasEnemies(room, RoomHandler.ActiveEnemyType.RoomClear), "missing snapshot unchanged");
            p.networkRooms[0] = state;
            DungeonFloorMusicController music = gm.DungeonMusicController;
            p.TickClientRoomMusic(room, state);
            Check(music.entries == 1 && p.clientMusicBattle, "late snapshot uses native entry notification");
            for (int i = 0; i < 10; i++) p.TickClientRoomMusic(room, state);
            Check(music.entries == 1 && music.clears == 0, "same snapshot no repeated notifications");
            state.enemies = 0;
            RoomMusicNotifiedPostfix(room);
            Check(p.clientMusicBattle, "empty native notification retains pending clear");
            p.TickClientRoomMusic(room, state);
            Check(music.clears == 0 && p.clientMusicBattle, "empty but sealed waits");
            state.flags = 0;
            RoomMusicNotifiedPostfix(room);
            Check(p.clientMusicBattle, "unsealed native notification cannot consume clear");
            p.TickClientRoomMusic(room, state);
            p.TickClientRoomMusic(room, state);
            Check(music.clears == 1 && !p.clientMusicBattle, "unsealed clear once");
            state.enemies = 1;
            p.TickClientRoomMusic(room, state);
            Check(music.entries == 2 && p.clientMusicBattle, "reinforcement rearms");
            p.ClearClientRoomMusic();
            RoomMusicNotifiedPostfix(room);
            p.TickClientRoomMusic(room, state);
            Check(music.entries == 2, "native entry observation avoids duplicate");
            p.TickClientRoomMusic(room, new NetworkRoom { enemies = 0 });
            Check(p.clientMusicBattle && music.clears == 1, "replaced snapshot cannot clear");
            gm.PrimaryPlayer.CurrentRoom = other;
            state.enemies = 0;
            p.TickClientRoomMusic(room, state);
            Check(music.clears == 1, "remote clear cannot switch local music");
            gm.PrimaryPlayer.CurrentRoom = room;
            p.ClearClientRoomMusic();
            p.TickClientRoomMusic(room, state);
            Check(music.entries == 3 && music.clears == 1, "new floor empty snapshot not a victory");
            state.enemies = 1;
            music.throwEntry = true;
            p.TickClientRoomMusic(room, state);
            Check(!p.clientMusicBattle && p.clientMusicErrorLogged, "failed entry contained and not committed");
            music.throwEntry = false;
            p.TickClientRoomMusic(room, state);
            state.enemies = 0; music.throwClear = true;
            p.TickClientRoomMusic(room, state);
            Check(p.clientMusicBattle, "failed clear not committed");
            music.throwClear = false;
            p.TickClientRoomMusic(room, state);
            Check(music.clears == 2, "failed clear retry succeeds");
            state.enemies = 1;
            RoomMusicNotifiedPostfix(room);
            other.area.basePosition = new IntVector2 { x = 1 };
            NetworkRoom emptyOther = new NetworkRoom();
            p.networkRooms[1] = emptyOther;
            gm.PrimaryPlayer.CurrentRoom = other;
            RoomMusicNotifiedPostfix(other);
            Check(!p.clientMusicBattle && p.clientMusicRoom == other,
                "entry to different empty room drops previous room battle");
            p.TickClientRoomMusic(other, emptyOther);
            Check(music.clears == 2, "previous room battle cannot clear new room");

            var native = typeof(RoomHandler).GetMethod("HasActiveEnemies");
            var call = new CodeInstruction(OpCodes.Callvirt, native);
            Label label = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
            call.labels.Add(label);
            var before = new List<CodeInstruction> { new CodeInstruction(OpCodes.Nop), call, new CodeInstruction(OpCodes.Ret) };
            var after = new List<CodeInstruction>(RoomMusicEnemiesTranspiler(before));
            Check(after.Count == before.Count && after[1].opcode == OpCodes.Call
                && Equals(after[1].operand, typeof(EtgMultiplayerPlugin).GetMethod("RoomMusicHasEnemies")),
                "one call replaced with same stack signature");
            Check(after[1].labels.Contains(label) && before[1].opcode == OpCodes.Callvirt
                && Equals(before[1].operand, native), "labels retained and original instructions untouched");
            bool rejected = false;
            try { RoomMusicEnemiesTranspiler(new CodeInstruction[0]); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "missing native query rejected");
            rejected = false;
            try { RoomMusicEnemiesTranspiler(new CodeInstruction[] { call, call }); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "duplicate native query rejected");
            Console.WriteLine("ROOM-MUSIC checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
