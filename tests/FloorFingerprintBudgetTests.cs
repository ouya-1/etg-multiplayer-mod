using System;
using System.Diagnostics;
using System.Reflection;
using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted = true, tickSectionAllocEnabled = true;
        private bool IsClient, hostFloorLoading;
        private int myFloor, hostFloorCounter = 1, hashCalls, logLines;
        private sealed class Descriptor { public string scene; public int seed; }
        private Descriptor currentFloorDescriptor, clientLoadingFloor;
        private const int TickAllocSlotCheckpointLayoutHash = 42;
        private long TickSectionBegin(out long heapStart) { heapStart = 0; hashCalls++; return 0; }
        private void TickSectionEnd(int slot, long start, long heapStart) { }
        private void LogBoth(string message) { logLines++; }
        private static class Time { public static float realtimeSinceStartup; }
        private static class AccessTools
        {
            public static FieldInfo Field(Type owner, string field) { return owner.GetField(field); }
        }

        public static int RunFingerprintBudget(bool baseline)
        {
            var plugin = new EtgMultiplayerPlugin();
            var rooms = GameManager.Instance.Dungeon.data.rooms;
            for (int index = 0; index < 23; index++)
                rooms.Add(Room(index * 20, index + 50, 20, 15, PrototypeDungeonRoom.RoomCategory.NORMAL, "Castle_Normal_Room_" + index));
            var read = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            plugin.LogFloorFingerprint();
            for (int frame = 0; frame < 1200; frame++) plugin.LogFloorFingerprint();
            int hashesBefore = plugin.hashCalls;
            var watch = new Stopwatch();
            long before = read();
            watch.Start();
            for (int frame = 1; frame <= 36000; frame++)
            {
                Time.realtimeSinceStartup = frame / 60f;
                plugin.LogFloorFingerprint();
            }
            watch.Stop();
            long bytes = read() - before;
            int hashes = plugin.hashCalls - hashesBefore;
            Console.WriteLine("frames=36000 rooms=23 hashes={0} allocatedBytes={1} elapsedMs={2:F2}", hashes, bytes, watch.Elapsed.TotalMilliseconds);
            if (plugin.logLines != 1 || (!baseline && (bytes != 0 || hashes != 300))) return 1;
            rooms.RemoveAt(rooms.Count - 1);
            plugin.LogFloorFingerprint();
            if (plugin.logLines != 2) return 2;
            rooms[0].name = "late-room";
            Time.realtimeSinceStartup += 2;
            plugin.LogFloorFingerprint();
            if (plugin.logLines != 3) return 3;
            for (int index = 0; index < 10; index++) { rooms.RemoveAt(rooms.Count - 1); plugin.LogFloorFingerprint(); }
            if (plugin.logLines != 8) return 4;
            if (!baseline)
            {
                GameManager.Instance.Dungeon.id++;
                plugin.LogFloorFingerprint();
                if (plugin.logLines != 9) return 5;
                rooms[0].name = new string('x', 8192);
                CheckpointLayoutHash();
                before = read();
                CheckpointLayoutHash();
                if (read() != before) return 6;
            }
            plugin.hostFloorCounter++;
            plugin.LogFloorFingerprint();
            return plugin.logLines == (baseline ? 9 : 10) ? 0 : 7;
        }
    }
}
