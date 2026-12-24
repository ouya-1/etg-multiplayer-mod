namespace EtgMultiplayer
{
    using System.Collections.Generic;

    internal sealed class RoomItemFloorSentinelsCore
    {
        private int remoteYellowChamberFloor = int.MinValue;
        private readonly Dictionary<int, int> yellowChamberAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, YellowChamberWave> yellowChamberFirstWaves = new Dictionary<int, YellowChamberWave>();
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

        internal sealed class YellowChamberWave
        {
            internal readonly HashSet<int> Members = new HashSet<int>();
            private HashSet<int> reinforcements;
            internal bool Ready;
            internal bool Ended;
            internal bool Registering { get { return !Ready && !Ended; } }

            internal bool Observe(int actor, bool reinforcement)
            {
                if (reinforcement)
                {
                    if (reinforcements == null) reinforcements = new HashSet<int>();
                    reinforcements.Add(actor);
                    return false;
                }
                if (reinforcements != null && reinforcements.Contains(actor)) return false;
                Members.Add(actor);
                return true;
            }
        }

        internal YellowChamberWave YellowChamberWaveFor(int room)
        {
            YellowChamberWave wave;
            if (!yellowChamberFirstWaves.TryGetValue(room, out wave))
            {
                wave = new YellowChamberWave();
                yellowChamberFirstWaves.Add(room, wave);
            }
            return wave;
        }

        internal void NoteYellowChamberRoomEmpty(int room)
        {
            YellowChamberWave wave;
            if (yellowChamberFirstWaves.TryGetValue(room, out wave) && wave.Members.Count != 0) wave.Ended = true;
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
