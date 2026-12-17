using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Host only. Slot ownership ends at vacancy/rebind; grants follow a participant for the run.
    internal sealed class EtgMultiplayerMidRunCatchUpState
    {
        private readonly HashSet<int> waiting = new HashSet<int>();
        private readonly HashSet<int> pending = new HashSet<int>();
        private readonly Dictionary<Guid, int> grantedFloor = new Dictionary<Guid, int>();
        private readonly Dictionary<int, Guid> owners = new Dictionary<int, Guid>();
        private Guid runId;

        internal void Reset(Guid run)
        {
            waiting.Clear();
            pending.Clear();
            owners.Clear();
            grantedFloor.Clear();
            runId = run;
        }

        internal void EnsureRun(Guid run)
        {
            if (runId == run) return;
            // An admission can precede the first authoritative run ID.
            if (runId == Guid.Empty)
            {
                grantedFloor.Clear();
                runId = run;
            }
            else Reset(run);
        }

        internal void ClearSlot(int slot)
        {
            waiting.Remove(slot);
            pending.Remove(slot);
            owners.Remove(slot);
        }

        internal void Admit(int slot)
        {
            ClearSlot(slot);
            pending.Add(slot);
        }

        internal void BindOrPrune(int slot, Guid participant)
        {
            Guid owner;
            if (participant == Guid.Empty || (owners.TryGetValue(slot, out owner) && owner != participant))
                ClearSlot(slot);
            else if (owner == Guid.Empty)
                owners[slot] = participant;
        }

        internal void Defer(int slot, Guid participant)
        {
            owners[slot] = participant;
            pending.Add(slot);
        }

        internal bool HasWork { get { return pending.Count != 0 || waiting.Count != 0; } }
        internal bool HasPending { get { return pending.Count != 0; } }
        internal bool HasWaiting { get { return waiting.Count != 0; } }
        internal bool IsPending(int slot) { return pending.Contains(slot); }
        internal bool IsWaiting(int slot) { return waiting.Contains(slot); }
        internal HashSet<int>.Enumerator PendingSlots() { return pending.GetEnumerator(); }
        internal HashSet<int>.Enumerator WaitingSlots() { return waiting.GetEnumerator(); }
        internal void Arrive(int slot) { pending.Remove(slot); }
        internal void BeginWait(int slot) { waiting.Add(slot); }
        internal void EndWait(int slot) { waiting.Remove(slot); }
        internal void ReleaseOwner(int slot) { owners.Remove(slot); }

        internal bool HasGranted(Guid participant, int floor)
        {
            int previous;
            return grantedFloor.TryGetValue(participant, out previous) && previous >= floor;
        }

        internal void RecordGrant(Guid participant, int floor)
        {
            grantedFloor[participant] = floor;
        }
    }
}
