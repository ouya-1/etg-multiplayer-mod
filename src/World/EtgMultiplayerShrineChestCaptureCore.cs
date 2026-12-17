namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerShrineChestCaptureCore
    {
        private bool authoringShrineChest;
        private byte authoredShrineChestPrefab;

        internal bool IsAuthoring { get { return authoringShrineChest; } }
        internal byte PrefabKind { get { return authoredShrineChestPrefab; } }

        internal void Begin()
        {
            authoringShrineChest = true;
            authoredShrineChestPrefab = 0;
        }

        internal void CapturePrefab(byte kind)
        {
            authoredShrineChestPrefab = kind;
        }

        // The shrine reads its result after finally, even though capture has ended.
        internal void FinishShrine()
        {
            authoringShrineChest = false;
        }

        // World loot may be nested inside another capture.
        internal void Restore(bool previousAuthoring, byte previousPrefab)
        {
            authoringShrineChest = previousAuthoring;
            authoredShrineChestPrefab = previousPrefab;
        }
    }
}
