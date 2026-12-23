namespace EtgMultiplayer
{
    internal static partial class CompatShotShell
    {
        internal const byte Kind = 3, ChargedArt = 0x20;

        internal const byte FallbackOnly = 0x80;
        internal static byte ForTrailTarget(byte flags, bool fallbackEligible, bool negotiated)
        {
            if ((flags & FallbackOnly) != 0)
                return negotiated ? flags : (byte)(flags & ~(FallbackOnly | 1));
            return negotiated && fallbackEligible && (flags & 0x11) == 0 ? (byte)(flags | FallbackOnly | 1) : flags;
        }

        // For hinted shells keep the old module/variant interpretation in gameplay consumers.
        internal static byte ArtKind(byte kind, ushort template, byte flags)
        {
            if (kind != Kind || template == ushort.MaxValue) return kind;
            return (flags & ChargedArt) != 0 ? (byte)2 : (byte)1;
        }
    }
}
