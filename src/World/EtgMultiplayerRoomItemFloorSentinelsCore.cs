namespace EtgMultiplayer
{
    using System.Collections.Generic;

    internal sealed class RoomItemFloorSentinelsCore
    {
        private int remoteYellowChamberFloor = int.MinValue;
        private readonly Dictionary<int, int> yellowChamberAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, HashSet<int>> yellowChamberFirstWaves = new Dictionary<int, HashSet<int>>();
        private int clientAuraFloor = int.MinValue;

        internal bool EnterYellowChamberFloor(int hostFloorCounter)
        {
            if (remoteYellowChamberFloor == hostFloorCounter) return false;
            ResetYellowChamberFloor();
            remoteYellowChamberFloor = hostFloorCounter;
            return true;
        }

        internal bool TryYellowChamberRoom(int room, int slot)
        {
            int attempts;
            yellowChamberAttempts.TryGetValue(room, out attempts);
            int flag = 1 << slot;
            if ((attempts & flag) != 0) return false;
            yellowChamberAttempts[room] = attempts | flag;
            return true;
        }

        internal HashSet<int> BeginYellowChamberWave(int room)
        {
            if (yellowChamberFirstWaves.ContainsKey(room)) return null;
            var actors = new HashSet<int>();
            yellowChamberFirstWaves.Add(room, actors);
            return actors;
        }

        internal bool InYellowChamberWave(int room, int actor)
        {
            HashSet<int> actors;
            return yellowChamberFirstWaves.TryGetValue(room, out actors) && actors.Contains(actor);
        }

        internal bool EnterClientAuraFloor(int myFloor)
        {
            if (clientAuraFloor == myFloor) return false;
            clientAuraFloor = myFloor;
            return true;
        }

        internal void ResetYellowChamberFloor()
        {
            remoteYellowChamberFloor = int.MinValue;
            yellowChamberAttempts.Clear();
            yellowChamberFirstWaves.Clear();
        }

        internal void ResetClientAuraFloor()
        {
            clientAuraFloor = int.MinValue;
        }
    }
}
