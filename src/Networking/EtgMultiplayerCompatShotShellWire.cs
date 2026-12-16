namespace EtgMultiplayer
{
    internal static partial class CompatShotShell
    {
        internal const byte Kind = 3, ChargedArt = 0x20;

        // For hinted shells keep the old module/variant interpretation in gameplay consumers.
        internal static byte ArtKind(byte kind, ushort template, byte flags)
        {
            if (kind != Kind || template == ushort.MaxValue) return kind;
            return (flags & ChargedArt) != 0 ? (byte)2 : (byte)1;
        }
    }
}
