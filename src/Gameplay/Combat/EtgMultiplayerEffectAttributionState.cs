namespace EtgMultiplayer
{
    // Each caller keeps its previous slot on the stack, including nested native callbacks.
    internal sealed class EtgMultiplayerEffectAttributionState
    {
        private int currentSlot = -1;

        internal int CurrentSlot { get { return currentSlot; } }

        internal int BeginScope(int slot)
        {
            int previousSlot = currentSlot;
            currentSlot = slot;
            return previousSlot;
        }

        internal void EndScope(int previousSlot) { currentSlot = previousSlot; }
        internal void Reset() { currentSlot = -1; }
    }
}
