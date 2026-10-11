using System;

public class ArkController { }
public class Room
{
    public object nearest;
    public object GetNearestInteractable(int point, float radius, PlayerController player)
    {
        return radius == 1f && player != null && point == player.CenterPosition ? nearest : null;
    }
}
public class PlayerController { public Room CurrentRoom; public int CenterPosition; }
public class GameManager
{
    public enum LevelOverrideState { NONE, END_TIMES }
    public static GameManager Instance;
    public LevelOverrideState CurrentLevelOverrideState;
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}
public partial class EtgMultiplayerPlugin
{
    public static EtgMultiplayerPlugin Instance;
    public bool sessionStarted, IsClient, hosting;
    private int pastDoorRefusals, mySlot;
    private const int PastDoorRefusalLogLimit = 3;
    private int requests;
    private void RequestVictorySettlement() { requests++; }
    private void LogBoth(string text) { }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL " + name);
    }
    public static int Main()
    {
        try { return Run(); }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
    private static int Run()
    {
        ArkController ark = new ArkController();
        PlayerController player = new PlayerController { CurrentRoom = new Room { nearest = ark } };
        GameManager.Instance = new GameManager { PrimaryPlayer = player,
            CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES };
        Check(ArkInteractPrefix(ark, player), "unmodded native flow");
        Instance = new EtgMultiplayerPlugin { hosting = true };
        Check(ArkInteractPrefix(ark, player), "inactive session native flow");
        Instance.sessionStarted = true;
        Check(!ArkInteractPrefix(ark, player) && Instance.requests == 1, "host chest enters settlement without animation");
        Instance.requests = 0;
        Instance.IsClient = true;
        Check(!ArkInteractPrefix(ark, player) && Instance.requests == 0, "client cannot commit victory");
        Instance.IsClient = false;
        player.CurrentRoom.nearest = new ArkController();
        Check(!ArkInteractPrefix(ark, player) && Instance.requests == 0, "unselected chest cannot commit");
        player.CurrentRoom.nearest = ark;
        GameManager.Instance.IsLoadingLevel = true;
        Check(!ArkInteractPrefix(ark, player) && Instance.requests == 0, "loading cannot commit");
        GameManager.Instance.IsLoadingLevel = false;
        Check(!ArkInteractPrefix(ark, null) && Instance.requests == 0, "missing player cannot commit");
        Room room = player.CurrentRoom;
        player.CurrentRoom = null;
        Check(!ArkInteractPrefix(ark, player) && Instance.requests == 0, "missing room cannot commit");
        player.CurrentRoom = room;
        Check(!ArkInteractPrefix(ark, new PlayerController()) && Instance.requests == 0, "foreign player cannot commit");
        Check(!ArkInteractPrefix(null, player) && Instance.requests == 0, "missing chest cannot commit");
        Instance.hosting = false;
        Check(!ArkInteractPrefix(ark, player) && Instance.requests == 0, "nonhost cannot commit");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        Check(ArkInteractPrefix(ark, player), "other host Ark flow unchanged");
        Instance.IsClient = true;
        Check(!ArkInteractPrefix(ark, player), "other client Ark guard retained");
        Console.WriteLine("PASS ARK_SETTLEMENT entry guards (stub, not Unity acceptance)");
        return 0;
    }
}
