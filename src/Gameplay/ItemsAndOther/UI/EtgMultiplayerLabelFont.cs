namespace EtgMultiplayer
{
    internal static class LabelFont
    {
        internal static void Apply(dfLabel label, dfFontBase font)
        {
            if (label == null || font == null) return;
            label.Font = font;
            dfFont bitmap = font as dfFont;
            if (bitmap != null) label.Atlas = bitmap.Atlas;
        }
    }
}
