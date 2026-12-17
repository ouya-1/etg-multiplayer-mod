using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RatMazeInputCore
        {
            // Keep the selected entry live, but only hand out copies of its value.
            private sealed class Entry
            {
                internal RatMazeInput Value;
            }

            private readonly Dictionary<int, Entry> ratMazeInputs = new Dictionary<int, Entry>();
            private readonly Entry hostRatMazeInput = new Entry();
            private Entry ratMazeDecision;
            private int ratMazeDriver = -1;
            private bool ratMazeNativeWarped;

            internal int Driver { get { return ratMazeDriver; } }
            internal bool NativeWarped { get { return ratMazeNativeWarped; } }
            internal bool HasDecision { get { return ratMazeDecision != null; } }
            internal RatMazeInput? Decision
            {
                get { return ratMazeDecision == null ? (RatMazeInput?)null : ratMazeDecision.Value; }
            }

            internal RatMazeInput StoreHost(RoomHandler room, Vector2 center, RatMazeInputFrame frame)
            {
                hostRatMazeInput.Value.Room = room;
                hostRatMazeInput.Value.Center = center;
                hostRatMazeInput.Value.Frame = frame;
                return hostRatMazeInput.Value;
            }

            internal void StoreRemote(RatMazeInputFrame frame, RoomHandler room, Vector2 center, float now)
            {
                Entry entry;
                if (!ratMazeInputs.TryGetValue(frame.Slot, out entry))
                {
                    entry = new Entry();
                    ratMazeInputs[frame.Slot] = entry;
                }
                entry.Value.Frame = frame;
                entry.Value.Room = room;
                entry.Value.Center = center;
                entry.Value.ReceivedAt = now;
            }

            internal bool TryReadRemote(int slot, RatMazeFrame? baseline, float now, out RatMazeInput? input)
            {
                Entry entry;
                input = null;
                if (!ratMazeInputs.TryGetValue(slot, out entry)) return false;
                input = entry.Value;
                return baseline.HasValue && entry.Value.Frame.Sequence == baseline.Value.Sequence
                    && now - entry.Value.ReceivedAt <= 1.5f;
            }

            internal void BeginSelection()
            {
                ClearDecision();
                ClearNativeWarped();
            }

            internal void SelectDriver(int slot)
            {
                ratMazeDriver = slot;
                SetDecisionFromSlot(slot, true);
            }

            // A failed freshness check still supplied an entry via the old out parameter.
            internal void SetDecisionFromSlot(int slot, bool found)
            {
                if (!found) ratMazeDecision = null;
                else if (slot == 0) ratMazeDecision = hostRatMazeInput;
                else ratMazeInputs.TryGetValue(slot, out ratMazeDecision);
            }

            internal void ClearDecision() { ratMazeDecision = null; }
            internal void ReleaseDriver() { ratMazeDriver = -1; }
            internal void MarkNativeWarped() { ratMazeNativeWarped = true; }
            internal void ClearNativeWarped() { ratMazeNativeWarped = false; }

            internal void ClearInputs()
            {
                ratMazeInputs.Clear();
                ReleaseDriver();
                ClearDecision();
            }
        }
    }
}
