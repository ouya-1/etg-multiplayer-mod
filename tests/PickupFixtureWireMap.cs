namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap
    {
        internal const int FirstExternal = 824;
        internal const byte GroundExternalIdFlag = 0x80, GroundExternalGunLinkFlag = 0x40;
        internal ulong CatalogStamp { get { return 0; } }
        internal int ToWirePickupId(int id, bool gunOnly = false) { return id >= 0 && id < FirstExternal ? id : -1; }
        internal int FromWirePickupId(int id, bool gunOnly = false) { return ToWirePickupId(id, gunOnly); }
    }
}
