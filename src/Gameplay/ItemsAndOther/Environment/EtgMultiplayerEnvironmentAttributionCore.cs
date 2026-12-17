namespace EtgMultiplayer
{
    internal sealed class EnvironmentAttributionCore
    {
        internal struct Snapshot
        {
            internal readonly int Slot;
            internal readonly float ExpiresAt;

            internal Snapshot(int slot, float expiresAt)
            {
                Slot = slot;
                ExpiresAt = expiresAt;
            }
        }

        private Snapshot current = new Snapshot(-1, -1f);

        internal void Set(int slot, float now)
        {
            current = new Snapshot(slot, now + 4f);
        }

        internal Snapshot Capture()
        {
            return current;
        }

        internal void Restore(Snapshot previous)
        {
            current = previous;
        }

        internal int SlotAt(float now)
        {
            if (current.Slot < 0 || now > current.ExpiresAt) return -1;
            return current.Slot;
        }
    }
}
