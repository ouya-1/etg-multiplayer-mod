namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Scans is cumulative. All other readings describe the most recent scan, not the log window.
        private sealed class PickupHighlightScanCore
        {
            private long scans, debrisSeen, groundSeen, pedestalSeen, shopSeen;
            private long pedestalHits, shopHits, childGunHits;

            public long Scans { get { return scans; } }
            public long DebrisSeen { get { return debrisSeen; } }
            public long GroundSeen { get { return groundSeen; } }
            public long PedestalSeen { get { return pedestalSeen; } }
            public long ShopSeen { get { return shopSeen; } }
            public long PedestalHits { get { return pedestalHits; } }
            public long ShopHits { get { return shopHits; } }
            public long ChildGunHits { get { return childGunHits; } }

            public void BeginScan()
            {
                scans++;
                debrisSeen = groundSeen = pedestalSeen = shopSeen = 0;
                pedestalHits = shopHits = childGunHits = 0;
            }

            public void SetDebrisCount(int count) { debrisSeen = count; }
            public void AddGroundHits(int hits) { groundSeen += hits; }
            public void NoteChildGun() { childGunHits++; }
            public void SeePedestal() { pedestalSeen++; }
            public void HitPedestal() { pedestalHits++; }
            public void SeeShop() { shopSeen++; }
            public void HitShop() { shopHits++; }
        }
    }
}
