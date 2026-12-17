using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class MagazineRackReplayFloorCore
    {
        private readonly Dictionary<int, float> localMagazineRackIds = new Dictionary<int, float>();
        private int replayedMagazineRackFloor = int.MinValue;
        private readonly HashSet<int> replayedMagazineRackIds = new HashSet<int>();

        internal void EnterReplayFloor(int floor)
        {
            if (replayedMagazineRackFloor == floor) return;
            replayedMagazineRackFloor = floor;
            replayedMagazineRackIds.Clear();
        }

        internal void RecordLocalUse(int id, float now)
        {
            PruneLocalMagazineRackIds(now);
            localMagazineRackIds[id] = now;
        }

        internal bool IsLocalEcho(int id, float now)
        {
            PruneLocalMagazineRackIds(now);
            float localAt;
            return localMagazineRackIds.TryGetValue(id, out localAt) && (now - localAt) <= 15f;
        }

        internal bool HasReplayed(int id)
        {
            return replayedMagazineRackIds.Contains(id);
        }

        internal void MarkReplayed(int id)
        {
            replayedMagazineRackIds.Add(id);
        }

        internal void Reset()
        {
            localMagazineRackIds.Clear();
            replayedMagazineRackFloor = int.MinValue;
            replayedMagazineRackIds.Clear();
        }

        private void PruneLocalMagazineRackIds(float now)
        {
            if (localMagazineRackIds.Count == 0) return;
            List<int> expired = null;
            foreach (KeyValuePair<int, float> kv in localMagazineRackIds)
            {
                if (now - kv.Value > 15f)
                {
                    if (expired == null) expired = new List<int>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++) localMagazineRackIds.Remove(expired[i]);
            }
        }
    }
}
