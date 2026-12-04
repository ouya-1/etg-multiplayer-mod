public enum ContentSource { Base, EXCLUDED }
public class ContentTeaserGun : Gun { }
public class ContentTeaserItem : PlayerItem { }

public static class GlobalItemIds
{
    public const int Spice = 276, UnfinishedGun = 251, FinishedGun = 602;
}

public enum GungeonFlags { ITEMSPECIFIC_AMMONOMICON_COMPLETE }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public bool ammonomiconComplete;
    public bool GetFlag(GungeonFlags flag) { return flag == GungeonFlags.ITEMSPECIFIC_AMMONOMICON_COMPLETE && ammonomiconComplete; }
}
