namespace EtgMultiplayer
{
    // Lifetime diagnostics: session and floor transitions must not clear these counts.
    internal sealed class EtgMultiplayerGoopIngressCountersCore
    {
        private long goopChunkDispatchSeen;
        private long unwrappedGoopChunkDrops;
        private long unwrappedGoopBeginDrops;
        private long unwrappedGoopEndDrops;

        internal long ChunkDispatchSeen { get { return goopChunkDispatchSeen; } }
        internal long UnwrappedChunkDrops { get { return unwrappedGoopChunkDrops; } }
        internal long UnwrappedBeginDrops { get { return unwrappedGoopBeginDrops; } }
        internal long UnwrappedEndDrops { get { return unwrappedGoopEndDrops; } }

        internal void NoteChunkDispatch() { goopChunkDispatchSeen++; }
        internal void NoteUnwrappedChunkDrop() { unwrappedGoopChunkDrops++; }
        internal void NoteUnwrappedBeginDrop() { unwrappedGoopBeginDrops++; }
        internal void NoteUnwrappedEndDrop() { unwrappedGoopEndDrops++; }
    }
}
